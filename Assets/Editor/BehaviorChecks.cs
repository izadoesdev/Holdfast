using System;
using System.Linq;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class BehaviorChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Behavior: "+message);
        }

        internal static void Run()
        {
            var flat=CheckTerrain.Flat();
            LauncherPair();
            var start=new Vector2(25.5f,157.5f);
            Gestures(flat,start);
            FieldWatch(flat);
            NearbyWarning(flat);
            WitnessedCasualty(flat,start);
            FriendlyLanes(flat,start);
            StrayRounds(flat,start);
            CloseLanes(flat,start);
            ShellsAmongFriends(flat,start);
            InterceptedFire(flat,start);
            MissedTank(flat,start);
            VehicleMisses();
            RifleCrossing(flat,start,false);
            RifleCrossing(flat,start,true);
            CloseCover(flat,start);
            SharedTarget(flat,start);
            OwnCover();
            OrderedLobs(flat,start);
            OverTheWall(flat,start);
            RifleOverBags(flat,start);
            ClearBody(flat);
            Contacts(flat,start);
            FireOrders(flat,start);
            AttackOnMarch();
            ApproachTarget(flat,start);
            ReportedLane();
            WordOnItsWay(flat,start);
            ExposedCrew(flat,start);
            SightBoundary(flat,start);
            SightOverCover(flat,start);
            SupportRoles(flat,start);
            SupportOrders(flat);
            MortarCrews(flat);
            GunsUnderFire(flat);
            SupportSafety(flat);
            DronePosts(flat);
            SuppressionVolunteers(flat,start);
            SuppressiveFire(flat,start);
            MovingFire(flat,start);
            CloseMarch(flat,start);
            InfantryBursts(flat,start);
            FireDiscipline(flat,start);
            SustainedFire(flat,start);
            OwnLuck(new Battlefield(flat));
            RifleReactions(flat);
            RifleStrings(flat,start);
            RiflePause(flat,start);
            TeamRoles(flat,start);
            ShotContacts(flat,start);
            RoofOpening(flat);
            FlatRoofs(flat,start);
            BunkerContact(flat,start);
            NestContact(flat,start);
            RuinContact(flat,start);
            SlopedWorks();
            LowCover(flat,start);
            TrenchParapets(flat,start);
            ObstructedFire(flat,start);
            FlightTiming(flat,start);
            Ricochets(flat,start);
            ShellImpacts(flat,start);
            ShellSurfaces(flat);
            ShellCover(flat,start);
            TimberBlast(flat,start);
            ShellSeam(flat,start);
            BankCorner(flat,start);
            TrenchBlast(flat,start);
            ScatterClearance(flat,start);
            ShellWindow(flat,"Farm");
            ShellWindow(flat,"Barn");
            ShellWindow(flat,"Barn",boarded:true);
            ShellWindow(flat,"PostOffice",boarded:true);
            ShellWindow(flat,"Bunker");
            ShellWindow(flat,"MGNest");
            ThrowLaw(flat,start);
            GrenadeCover(flat);
            FallingGrenade(flat);
            GrenadeHull(flat,start);
            GrenadeWarnings(flat,start);
            GrenadeWitness(flat,start);
            CoincidentThrows(flat,start);
            CoincidentFalls(flat,start);
            InterruptedThrow(flat);
            CommittedShell(flat);
            HullBlast(flat,start);
            MortarHull(flat,start);
            MortarEave(flat,start);
            MortarWitness(flat,start);
            HullScreen(flat,start);
            HullCorner(flat,start);
            BlastWitness(flat,start);
            BlastRecovery(flat,start);
            DiveSpace(flat,start);
            Evading(flat,start);
            Priorities(flat,start);
            GunTruck();
            OpenGround(flat,start);
            HoldGround(flat,start);
            ArmorCrossing(flat,start);
            MultiAmbushInterrupt(flat,start);
            Displacement(flat,start);
            Triage(flat,start);
            Volunteers(flat,start);
            OwnManFirst(flat,start);
            TrenchCare(flat,start);
            TrenchTraffic(flat,start);
            LiftFromGround(flat,start);
            InterruptedPickup(flat,start);
            RescueUnderFire(flat,start);
            Rendezvous(flat,start);
            SharedCare(flat);
            MobilityDuringRescue(flat,start);
            ClosedCare(flat);
            TrenchDiversion(flat);
            QueuedCarry(flat);
            Escort(flat,start);
            Endurance();
            Recovery(flat,start);
        }

        internal static string Encounters()
        {
            var flat=CheckTerrain.Flat();
            var at=new Vector2(25.5f,213.5f);
            MarchingContact(flat,at);
            return PoseDraws(flat,at)+"; "+CloseResponses(flat,at)+"; "+CoverArrivals(flat,at);
        }

        static void MarchingContact(Vale flat,Vector2 at)
        {
            // Bring the rifle up against the same kind of target after a period of movement.
            foreach (int distance in new[]{30,95})
            {
                var game=new Skirmish(flat);
                var team=game.StageCheck(1,Role.Line,at-Vector2.up*6);
                team.People.HoldShots();
                var p=team.Leader;
                StartLeg(game.Map,p,at);
                p.Facing=Vector2.up;
                p.NextRound=28;
                var target=game.StageCheck(-1,Role.Hauler,at+Vector2.up*distance).Leader;
                int ammo=p.Ammo;
                int deadline=Search(p,target)+80;
                while (game.Ticks<deadline && p.Ammo==ammo) game.Tick();
                int aim=p.AimTicks, fired=game.Ticks;
                var from=p.Position;
                Check(p.Target==target && p.Ammo<ammo && p.Walking && from.y>at.y+1,"missing shot on the march");
                game.AdvanceTicks(45);
                Debug.Log($"MARCH at {distance} m fired at tick {fired}, steady {aim} ticks, resumed {p.Position.y-from.y:F2} m");
                Check(distance==30 ? aim<Person.ContactInterval : aim>=Person.ContactInterval,
                    $"marching rifle took {aim} steady ticks at {distance} m");
                Check(p.Goal==p.MarchGoal && p.Position.y>from.y+1,"shooting cancelled the march");
            }

            MarchPast(flat,at,Role.Hauler);
            MarchPast(flat,at,Role.Warden);
        }

        static void MarchPast(Vale flat,Vector2 at,Role role)
        {
            // The same road and distance, with or without a gun on the truck.
            var match=flat.Duel(thorn:Faction.FreeTowns);
            var line=match.StageCheck(1,Role.Line,at);
            var truck=match.StageQuiet(-1,role,at+Vector2.up*95).Leader;
            foreach (var p in line.People)
            {
                StartLeg(match.Map,p,at+Vector2.right*(p.Slot*2));
                p.Facing=Vector2.up;
                p.NextRound=90;
            }
            while (!line.Overwatch && match.Ticks<20) match.Tick();
            Check(line.People.Any(p=>p.Seen?.Key==truck.Key),$"marchers never saw the {role}");
            if (role==Role.Hauler)
            {
                Check(!line.Overwatch,"the unarmed supply truck slowed the march to bounds");
                return;
            }
            Check(line.Overwatch,"no covering group on first contact");

            // Count the gap between the two halves actually aiming, not the order to switch.
            int swap=line.NextBound, old=line.Bound, gaps=0, moving=0;
            while (match.Ticks<swap+Person.ContactInterval)
            {
                match.Tick();
                if (match.Ticks<swap-Person.ContactInterval) continue;
                bool aimed=false,advanced=false;
                foreach (var p in line.People)
                {
                    aimed|=p.Target==truck && p.AimTicks>0 && p.Ammo>0;
                    advanced|=p.Position.y>p.Previous.y+.01f;
                }
                if (!aimed) ++gaps;
                if (advanced) ++moving;
            }
            Debug.Log($"MARCH handover at {swap}, {gaps} ticks without aim, {moving} advancing");
            Check(line.Overwatch && line.Bound!=old && moving>0 && gaps==0,"handover stalled or left the line unwatched");
            line.People.HoldShots();
            int next=line.NextBound;
            while (match.Ticks<next && line.Relief==null) match.Tick();
            Check(line.Relief!=null,"no incoming rifle to stand down on the next handover");
            line.DirectFire(match.Ticks,hold:true);
            match.Tick();
            Check(line.Relief==null && Array.TrueForAll(line.People,p=>p.Target==null),"held rifles kept covering a contact");
        }

        static string PoseDraws(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var line=new Section(0,1,Role.Line,"Blue",at,-1,game.Map,20);
            var other=new Section(0,-1,Role.Line,"Red",at+Vector2.right*5,-1,game.Map,50);
            const int trials=1024;
            int reversed=0;
            int Hits(float gap,bool moving=false,bool settled=true,Vector2 velocity=default)
            {
                int hits=0;
                uint aim=line.People[1].DrawState;
                for (int i=0;i<trials;i++)
                {
                    var actor=new Person("Blue",line,at,21,1) { Experience=0, DrawState=aim };
                    var subject=new Person("Red",other,at+Vector2.right*gap,51,1);
                    actor.Acquire(subject,0);
                    if (settled && !moving)
                        for (int tick=1;tick<=40;tick++) { actor.Acquire(subject,tick); actor.ReadyToFire(tick); }
                    subject.Velocity=velocity;
                    if (moving)
                    {
                        actor.Velocity=Vector2.up*line.Stats.Speed;
                        subject.Accept(game.Map,subject.Position+Vector2.up*8,1);
                        subject.Velocity=Vector2.up*other.Stats.Speed;
                    }
                    var shot=game.StageShot(actor,subject);
                    aim=actor.DrawState;
                    if (shot.Hit) hits++;
                    if (shot.Impact.x<=shot.Muzzle.x) reversed++;
                }
                return hits;
            }
            int adjacent=Hits(.5f), near=Hits(5), moving=Hits(5,true), medium=Hits(30), distant=Hits(65);
            int first=Hits(200/Person.FootScale), second=Hits(300/Person.FootScale), limit=Hits(Person.RifleRange);
            Check(first>trials*.12f && first<trials*.22f && second>trials*.06f && second<trials*.14f &&
                medium>first && first>second && second>limit && limit>0,
                $"aimed rifle hits of {trials}: 50m {first}, 75m {second}, limit {limit}");
            int snap=Hits(30,settled:false), crossing=Hits(30,velocity:Vector2.up*4), closing=Hits(30,velocity:Vector2.left*4);
            Check(snap<medium/2 && crossing<closing && closing>medium*.8f,
                $"30m aimed {medium}, snap {snap}, crossing {crossing}, closing {closing}");
            line.SuppressionOrdered=true;
            Check(Hits(5)==near,"ordered suppression swept away from a visible contact");
            Check(adjacent>near && near>trials/2 && near<trials*9/10 && near>moving && moving>trials/3 &&
                moving>medium && medium>distant && distant>0 && reversed==0,$"pose draws {adjacent}, {near}, {moving}, {medium}, {distant}, reversed {reversed}");
            return $"line hits of {trials} adjacent {adjacent}, near {near}, moving {moving}, 30 {medium}, 65 {distant}, 50 {first}, 75 {second}, {Person.RifleRange} {limit}, snap {snap}, crossing {crossing}, closing {closing}, reversed {reversed}";
        }

        static string CloseResponses(Vale flat,Vector2 at)
        {
            // Vary the arrival phase relative to the ordinary per-person scan.
            // Let each soldier answer in turn. Otherwise the first can kill the last one's target.
            int first=0, latest=0, returned=0, expected=0;
            for (int delay=0;delay<6;delay++)
            for (int slot=0;slot<Profile.Find(Role.Line).Members;slot++)
            {
                var match=new Skirmish(flat);
                var squad=match.StageCheck(1,Role.Line,at);
                match.AdvanceTicks(12+delay);
                var guests=match.StageCheck(-1,Role.Line,at+Vector2.right*5);
                for (int i=0;i<squad.People.Length;i++)
                {
                    var a=squad.People[i];
                    var b=guests.People[i];
                    a.Position=a.Previous=a.Goal=at+Vector2.up*i*2;
                    b.Position=b.Previous=b.Goal=a.Position+Vector2.right*5;
                    b.HoldShots();
                    b.Grenades=0;
                }
                int start=match.Ticks;
                ++expected;
                var actor=squad.People[slot];
                squad.People.HoldShots(actor);
                int ready=Mathf.Max(Search(actor,guests.People[slot],start),Mathf.Max(Person.RiseTicks,
                    Posture.TurnTicks(actor.Stance,Vector2.SignedAngle(actor.Facing,Vector2.right))));
                while (actor.FireUntil<=start && match.Ticks<start+ready+24) match.Tick();
                if (actor.FireUntil<=start) continue;
                int elapsed=match.Ticks-start;
                if (slot==0) first+=elapsed;
                latest=Math.Max(latest,elapsed-ready);
                returned++;
            }
            Check(returned==expected && latest<=5,$"close responses {returned}/{expected}, latest {latest} ticks after he could aim");
            return $"first leader mean {first/6f:F2} ticks, last response {latest} after he could aim, returned {returned}";
        }

        static string CoverArrivals(Vale flat,Vector2 at)
        {
            int departures=0, arrived=0, floor=0;
            for (int i=0;i<12;i++)
            {
                var map=new Battlefield(flat);
                var a=new Section(0,1,Role.Line,"Blue",at,-1,map,20+i*7).Leader;
                a.Previous=a.Position=a.Goal=at;
                var trench=at+Vector2.right*6;
                map.Excavate(trench-Vector2.up*7,trench+Vector2.up*7);
                Check(a.Accept(map,at+Vector2.right*21,1),"fixture move rejected");
                a.Suppress(at+Vector2.right*26,.15f,1);
                bool left=false;
                // One near miss doesn't hold him there. Judge the place once he stops in it.
                for (int t=1;t<=80 && !(left && a.Sheltered && !a.Walking);t++)
                {
                    a.Step(map,t);
                    left|=a.Duty==Duty.SeekingShelter && t<=10;
                }
                if (left) departures++;
                if (a.Sheltered) arrived++;
                if (map.Sheltered(a.Position,out bool onFloor) && onFloor) floor++;
            }
            Check(departures==12 && arrived==12 && floor==12,$"cover response {departures}, arrived {arrived}, floor {floor}");
            return $"early cover {departures}/12, sheltered {arrived}, floor {floor}";
        }

        static void Gestures(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var subject=new Section(0,-1,Role.Line,"Subject",at,-1,map,0).Leader;
            foreach (var role in new[]{ Role.Line,Role.Tank })
            {
                var actor=new Section(1,1,role,"Observer",at,-1,map,20).Leader;
                subject.Position=actor.Position+Vector2.right*6;
                actor.Acquire(subject,100);
                subject.Position=actor.Position+Vector2.left*6;
                var view=new Motion(actor,1,101);
                Check(view.Aiming && !view.Firing && view.ActionFacing==Vector2.right,
                    role+" did not start a turn on sighting, or followed an unobserved change");
                actor.Acquire(subject,102);
                Check(new Motion(actor,1,102).ActionFacing==Vector2.left,role+" ignored a fresh sighting");
                Check(!new Motion(actor,1,102+Person.ContactInterval).Aiming,role+" attention never expired");
                actor.ShotFacing=Vector2.up;
                actor.FireUntil=120;
                actor.Acquire(null,115);
                Check(new Motion(actor,1,116).ActionFacing==Vector2.up &&
                    new Motion(actor,1,120).ActionFacing==Vector2.zero,role+" gesture changed after losing sight");
            }
        }

        static void NearbyWarning(Vale flat)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var at=flat.home+Vector2.one*170;
            var caller=game.StageCheck(1,Role.Line,at).Leader;
            var squad=game.StageCheck(1,Role.Line,at+Vector2.up*14);
            var neighbour=squad.Leader;
            var far=game.StageCheck(1,Role.Line,at+Vector2.up*28).Leader;
            squad.HoldFire=true;
            game.AdvanceTicks(70);
            var bearing=neighbour.Position-neighbour.Facing*30;
            int sent=game.Ticks;
            caller.See(new Sighting(91,sent,"Observer",bearing,Vector2.down,Role.Line));
            game.RadioFor(1).Share(caller,caller.DirectReport,false);
            Check(neighbour.Heard==null,"warning outran the original call");
            game.AdvanceTicks(40);
            Check(neighbour.Heard?.Key==91 && neighbour.Heard?.At==sent && neighbour.Seen==null &&
                neighbour.Target==null && squad.HoldFire && Vector2.Dot(neighbour.Facing,(bearing-neighbour.Position).normalized)>.95f,
                $"nearby lookout failed to check a call {neighbour.Heard?.Key} at {neighbour.Facing}");
            Check(far.Heard==null && squad.People[1].Heard==null,"local warning chained or turned the entire section");
            game.AdvanceTicks(100);
            Check(!neighbour.HasNews(game.Ticks) && Vector2.Dot(neighbour.Facing,neighbour.Outlook)>.99f,
                "expired call kept a lookout off their lane");

            // A gun beside the listener masks the shout, but not a personal receiver.
            var listener=caller.Team.People[1];
            var net=game.RadioFor(1);
            listener.FireUntil=game.Ticks+100;
            for (int i=0;i<3;i++)
            {
                caller.Team.Radio=i==1 ? 1 : 0;
                if (i==2) listener.FireUntil=game.Ticks;
                caller.See(new Sighting(92+i,game.Ticks,"Observer",bearing,Vector2.down,Role.Line));
                net.Share(caller,caller.DirectReport,false);
                game.AdvanceTicks(24);
                Check(listener.Heard?.Key==(i==0 ? 91 : 92+i),"a local call ignored noise, radio or recovery");
            }
        }

        static void WitnessedCasualty(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var patrol=game.StageCheck(1,Role.Sniper,at);
            var walker=patrol.Leader;
            var patient=patrol.People[1];
            StartLeg(game.Map,walker,at);
            var goal=walker.Goal;
            var point=at+new Vector2(2,8);
            patient.Position=patient.Previous=patient.Goal=point;
            var medics=game.StageCheck(1,Role.Medic,point+Vector2.right*8);
            var medic=medics.Leader;
            var hidden=medics.People[1];
            var far=medics.People[2];
            medic.Position=medic.Previous=medic.Goal=point+Vector2.right*8;
            hidden.Position=hidden.Previous=hidden.Goal=point+Vector2.left*10;
            far.Position=far.Previous=far.Goal=point+Vector2.up*28;
            foreach (var p in medics.People) p.NextCheck=100;
            game.Map.AddSmoke((point+Vector2.left*5).World(0),-60);
            game.Map.AdvanceSmoke(0);
            var impact=point.World(1.38f);
            game.Impact(new Shot(impact+Vector3.left*22,impact,-1,0,true,false,Weapon.Rifle,Strike.Person),
                patient,null,false);
            game.StepDanger();
            Check(walker.Duty==Duty.SeekingShelter && walker.Goal==goal && walker.Destination.y<at.y &&
                walker.Seen==null && walker.Heard==null && walker.Target==null,
                "a witnessed hit gave away its source or did not interrupt the exposed crossing");
            Check(medic.UnderFire(0) && medic.NextCheck==1 && !hidden.UnderFire(0) && !far.UnderFire(0) &&
                hidden.NextCheck==100 && far.NextCheck==100,"casualty warning passed smoke or skipped the local medic");
            // He waits out the fire like anybody else, then goes.
            bool early=false;
            while (patient.Helper==null && game.Ticks<500) { bool fire=medic.UnderFire(game.Ticks+1); game.Tick(); early|=fire && patient.Helper==medic; }
            Check(patient.Helper==medic && medic.Duty==Duty.Assisting && !early,"witness set out under fire or did not check for a reachable casualty");
            while (game.Ticks<500 && (walker.Position-goal).sqrMagnitude>.1f) game.Tick();
            Check(!walker.UnderFire(game.Ticks) && walker.Goal==goal && (walker.Position-goal).sqrMagnitude<=.1f,"a lull failed to release the march");
            // Pressing and packing a bad wound takes him longer, or he carries the man to a doctor. He never leaves him.
            while (patient.Health!=Condition.Fit && game.Ticks<4000)
            {
                game.Tick();
                Check(patient.Health==Condition.Fit || patient.Helper==medic,"the medic abandoned treatment");
            }
            Check(patient.Health==Condition.Fit,"the medic never got him back on his feet");
        }

        static void ClearBody(Vale flat)
        {
            var at=new Vector2(325.5f,420.5f);
            const float gap=7.49f;
            var rear=at-Vector2.right*gap;
            foreach (var cover in new[]{"open","beside","behind","across","along","window"})
            {
                var game=flat.Duel();
                var map=game.Map;
                var rifle=game.StageCheck(1,Role.Line,rear).Leader;
                var man=game.StageCheck(-1,Role.Line,at).Leader;
                rifle.Put(rear);
                man.Put(at);
                man.Stance=Stance.Crouch;
                man.Change=new(man.Stance);
                man.Sheltered=true;
                if (cover is "beside" or "behind")
                {
                    var edge=at-Vector2.right;
                    map.Fence(Works.Sandbags,edge+Vector2.up*(cover=="beside" ? .85f : -6),edge+Vector2.up*6);
                    Check(Person.Screens(map,at,rear),"bag wall missed the walking probe");
                }
                if (cover is "across" or "along")
                {
                    var axis=cover=="along" ? Vector2.right : Vector2.up;
                    map.Excavate(at-axis*12,at+axis*12);
                    man.InTrench=true;
                }
                if (cover=="window")
                {
                    var house=map.Raise(at,at+Vector2.down*14);
                    man.Put(house.Door);
                    Check(man.Hold(map,house,1),"unavailable window");
                    for (int i=1;i<=700 && !man.AtPost;i++) man.Step(map,i);
                    Check(man.AtPost && !house.IsRoof(man.Post),"missed the sill");
                }
                float Area() => game.ShotPattern(rifle,man,gap,Weapon.Rifle,0,default).Area;
                var head=ShotPath.BodyArea(man,man.Stance,0,Vector2.right,true);
                if (cover is "open" or "beside" or "along")
                    Check(Area()==ShotPath.FrontArea(Stance.Crouch),$"{cover} hid a clear torso");
                else if (cover=="window")
                {
                    Check(Area()==head,"window exposed a screened chest");
                    man.Exposed=true;
                    Check(Area()>head && Area()<=ShotPath.ExposedChest,"window lost protection while firing");
                }
                else
                {
                    Check(Area()<ShotPath.ExposedChest,$"{cover} exposed a screened torso");
                    man.Exposed=true;
                    Check(Area()>0 && Area()<ShotPath.ExposedChest,$"{cover} lost protection while firing");
                }
            }
            CrestExposure(flat,at);
        }

        static void CrestExposure(Vale flat,Vector2 at)
        {
            foreach (var cover in new[]{Works.Sandbags,Works.Barrier,Works.Trench})
            foreach (float offset in cover==Works.Trench ? new[]{0f} : new[]{.8f,1.25f})
            {
                var game=flat.Duel();
                var map=game.Map;
                var rifle=game.StageCheck(1,Role.Line,at-Vector2.right*10).Leader;
                var man=game.StageCheck(-1,Role.Line,at).Leader;
                man.Put(at);
                man.Facing=Vector2.left;
                man.Change=new(man.Stance=Stance.Stand);
                var distances=new[]{5f,10f,25f,50f,100f};
                var open=distances.ToDictionary(d=>d,d=>
                {
                    rifle.Put(at-Vector2.right*d);
                    return game.ShotPattern(rifle,man,d,Weapon.Rifle,0,default);
                });
                man.Sheltered=true;
                bool trench=cover==Works.Trench;
                var edge=at-Vector2.right*offset;
                if (trench)
                {
                    map.Excavate(edge-Vector2.up*12,edge+Vector2.up*12);
                    man.InTrench=true;
                }
                else map.Fence(cover,edge-Vector2.up*6,edge+Vector2.up*6);
                foreach (float distance in distances)
                {
                    rifle.Put(at-Vector2.right*distance);
                    Laws.Pattern Shot(float y) => game.ShotPattern(rifle,man,distance,Weapon.Rifle,0,default,
                        muzzle:rifle.Position.World(y));
                    float crown=man.SightGround(map,at)+Skirmish.AimHeight(map,man,0,out _)+ShotPath.ChestToCrown;
                    var full=open[distance];
                    Laws.Pattern last=default;
                    for (int i=0;i<=32;i++)
                    {
                        float y=.5f+i*distance/8;
                        var shot=Shot(y);
                        Check(shot.Area<=full.Area && shot.Chance<=full.Chance &&
                            (i==0 || shot.Area>=last.Area && shot.Chance>=last.Chance),
                            $"{cover} at {distance} m, muzzle {y} m gave {shot.Area} m² and chance {shot.Chance}");
                        last=shot;
                        if (trench)
                        {
                            // Bracket the cut and its individual sacks independently with centimetre-spaced shots.
                            for (int cm=1;cm<=100;cm++)
                            {
                                float depth=cm*.01f;
                                bool clear=ShotPath.First(map,rifle.Position.World(y),at.World(crown-depth)).ReachedAim;
                                Check(clear ? shot.Area>=ShotPath.VisibleArea(depth-.001f) : shot.Area<=ShotPath.VisibleArea(depth),
                                    $"trench lip at {distance} m disagreed at {depth} m below the crown");
                            }
                            continue;
                        }
                        float top=Battlefield.WallHeight(cover);
                        float face=offset+(y>=top ? -1 : 1)*Battlefield.WallHalfWidth(cover);
                        float cut=top+(top-y)*face/(distance-face);
                        float expected=ShotPath.VisibleArea(Mathf.Clamp(crown-cut,0,Skirmish.TorsoHeight(true,man.Stance)+ShotPath.ChestToCrown));
                        Check(Mathf.Abs(shot.Area-expected)<.001f,$"{cover} at {distance} m showed {shot.Area} instead of {expected}");
                    }
                }
                foreach (var pose in new[]{Stance.Crouch,Stance.Prone,Stance.Crouch})
                {
                    int tick=man.Change.End+1;
                    var from=man.Stance;
                    man.Stance=pose;
                    man.Settle(tick);
                    int ready=tick+Posture.ChangeTicks(from,pose);
                    Check(!man.Steady(ready-1) && man.Steady(ready),$"{cover} skipped {from} to {pose}");
                }
            }
        }

        static void RifleOverBags(Vale flat,Vector2 at)
        {
            var game=flat.Encounter(versus:true);
            var rifles=game.StageCheck(1,Role.Line,at);
            var defenders=game.StageCheck(-1,Role.Line,at+Vector2.right*5);
            var rifle=rifles.Leader;
            var mark=defenders.Leader;
            defenders.HoldFire=true;
            // A member in the bore would rightly stop the shot even after the target stands up.
            foreach (var p in rifles.People)
            {
                var opposite=defenders.People[p.Slot];
                var point=at+Vector2.up*(p.Slot*2);
                p.Position=p.Previous=p.Goal=point;
                opposite.Position=opposite.Previous=opposite.Goal=point+Vector2.right*5;
                if (p!=rifle) p.HoldShots();
            }
            // Leave room for the prone body. At the lip he has to crouch to clear the bags.
            var bags=mark.Position-Vector2.right*1.4f;
            game.Map.Fence(Works.Sandbags,bags-Vector2.up*6,bags+Vector2.up*6);
            // Give the shooter his own cover so he cannot run around the end of the target's bags.
            var rest=at+Vector2.right*.8f;
            game.Map.Fence(Works.Sandbags,rest-Vector2.up*6,rest+Vector2.up*6);
            rifles.OrderedStance=rifle.Stance=Stance.Stand;
            defenders.OrderedStance=mark.Stance=Stance.Prone;
            mark.Change=new(Stance.Prone);
            rifles.DirectFire(0,new Sighting(mark,0,rifle.ReportName));
            rifle.Grenades=0;
            rifle.Facing=Vector2.right;
            int stock=rifle.Ammo;
            for (int i=0;i<100;i++)
            {
                // He would get up for a comrade who needs him.
                foreach (var p in defenders.People) if (p!=mark) p.Health=Condition.Fit;
                game.Tick();
                Check(mark.Stance==Stance.Prone,"the target could not lie flat behind the bags");
            }
            Check(rifle.Ammo==stock && mark.Injuries==0,"rifle shot at a body entirely below the bags");
            Check((rifle.Position-at).sqrMagnitude<.1f && (mark.Position-at-Vector2.right*5).sqrMagnitude<.1f,
                "the two ends of the sandbag lane moved");
            defenders.OrderedStance=Stance.Stand;
            for (int i=0;i<80 && rifle.Ammo==stock;i++) game.Tick();
            Check(rifle.Ammo<stock,"rifle failed to reacquire a man rising above cover");
        }

        // A short miss can cross a standing ally well outside the centre line.
        static void RifleCrossing(Vale flat,Vector2 at,bool sameSquad)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true),47093+65537*51);
            game.StageEncounter(1);
            var rifles=game.StageCheck(1,Role.Line,at);
            var gun=rifles.Leader;
            var runners=sameSquad ? rifles : game.StageCheck(1,Role.Line,at+new Vector2(40,12));
            var mate=runners.People[1];
            var guards=game.StageCheck(-1,Role.Guard,at+Vector2.right*55);
            guards.HoldFire=true;
            rifles.OrderedStance=runners.OrderedStance=guards.OrderedStance=Stance.Stand;
            foreach (var p in game.People)
                if (p!=gun && p.Team.Side==1) p.HoldShots();
            gun.Position=gun.Previous=gun.Goal=at;
            var mark=guards.Leader;
            mark.Position=mark.Previous=mark.Goal=at+Vector2.right*55;
            rifles.DirectFire(0,new Sighting(mark,0,gun.ReportName));
            bool resumed=false;
            for (int i=0;i<240 && !resumed;i++)
            {
                bool clear=i>=160;
                mate.Position=mate.Previous=mate.Goal=at+new Vector2(40,clear ? 8 : 1.45f);
                mate.Stance=Stance.Stand;
                game.Tick();
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side!=1 || shot.Shooter!=rifles.Id || shot.Slot!=gun.Slot) continue;
                    Check(shot.StruckSide!=1,$"Rifle miss hit a visible ally at tick {game.Ticks}, same squad {sameSquad}");
                    resumed=clear;
                }
            }
            Check(resumed && mate.Injuries==0,$"Rifle failed to resume safely, same squad {sameSquad}");
        }

        static void CloseCover(Vale flat,Vector2 at)
        {
            var game=flat.Encounter();
            var squad=game.StageCheck(1,Role.Line,at);
            var thrower=squad.Leader;
            var mate=squad.People.First(p=>p!=thrower);
            var point=at+Vector2.right*3;
            foreach (var p in squad.People) p.Position=p.Goal=p.Previous=at-Vector2.right*p.Slot;
            thrower.NextThrow=game.Ticks;
            int stock=thrower.Grenades;
            Check(!game.TryLob(thrower,point),"short throw without a screen");
            var edge=at+Vector2.right*1.5f;
            game.Map.Fence(Works.Sandbags,edge-Vector2.up*5,edge+Vector2.up*5);
            mate.Position=point+Vector2.up;
            Check(!game.TryLob(thrower,point) && thrower.Grenades==stock && game.AllGrenades.Count==0,
                "short throw exposed a friend across the wall");
            mate.Position=at+Vector2.up;
            Check(game.TryLob(thrower,point) && thrower.Grenades==stock-1 &&
                game.AllGrenades.Single().Landing.x>edge.x,"short throw failed to clear the wall after the friend returned");
        }

        // Two keep a pinned man down. The others take his neighbour, who still fires, though he is farther off.
        static void SharedTarget(Vale flat,Vector2 at)
        {
            var game=flat.Encounter();
            var squad=game.StageCheck(1,Role.Line,at).People;
            var foes=game.StageCheck(-1,Role.Line,at+Vector2.right*40).People;
            var (down,active)=(foes[0],foes[1]);
            down.Strain=1;
            float Down(Person p) => p.TargetScore(down,30*30,game.Ticks);
            float Active(Person p) => p.TargetScore(active,60*60,game.Ticks);
            Check(down.Pinned && !active.Pinned,"the staged man isn't pinned");
            foreach (var p in squad) p.Acquire(down,game.Ticks);
            Check(Active(squad[0])<Down(squad[0]) && Down(squad[0])<float.MaxValue,"the whole squad stayed on one pinned man");
            for (int i=2;i<squad.Length;i++) squad[i].Acquire(active,game.Ticks);
            Check(Down(squad[0])<Active(squad[0]) && Down(squad[1])<Active(squad[1]),"nobody kept the pinned man down");
            Check(Active(squad[2])<Down(squad[2]),"a third man went back to him");
            down.Strain=0;
            Check(!down.Pinned && Down(squad[2])<Active(squad[2]),"he was still left to two after he got up");
        }

        // Kneeling behind a stone wall with enemies in the house beyond. The eye clears the wall, the rifle doesn't everywhere.
        static void OwnCover()
        {
            var game=Vale.Load(District.Foundry).Encounter();
            var at=new Vector2(628.39f,521.73f);
            var house=game.Map.Structures[575];
            var guards=game.StageCheck(-1,Role.Line,house.Door);
            foreach (var p in guards.People) Check(p.Hold(game.Map,house,1),"a guard could not enter");
            Check(game.AdvanceUntil(900,() => guards.People.All(p => p.AtPost)),"the guards did not reach their windows");
            var squad=game.StageCheck(1,Role.Line,at);
            squad.OrderedStance=Stance.Crouch;
            foreach (var p in squad.People) p.Facing=(house.Center-at).normalized;
            squad.Leader.Put(at);
            int fired=0,spent=0;
            game.AdvanceTicks(400,() =>
            {
                foreach (var p in game.People) (p.Health,p.Injuries,p.Strain)=(Condition.Fit,0,0);
                foreach (var shot in game.AllShots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side!=1 || shot.Weapon==Weapon.Launcher) continue;
                    ++fired;
                    if ((shot.Impact-shot.Muzzle).sqrMagnitude<=1.5f*1.5f) ++spent;
                }
            });
            Check(fired>0 && spent==0,$"{spent} of {fired} rounds went into the wall the squad kneels behind");
        }

        static void OverTheWall(Vale flat,Vector2 start)
        {
            var map=new Battlefield(flat);
            var mid=start+Vector2.up*5;
            var end=start+Vector2.up*10;
            map.Fence(Works.Sandbags,mid-Vector2.right*16,mid+Vector2.right*16);
            var p=new Section(1,1,Role.Line,"Cross",start,-1,map,100).Leader;
            p.Position=p.Previous=start;
            bool crossed=false;
            Check(p.Accept(map,end,1),"refused a route across bags");
            for (int tick=1;tick<=200 && p.Walking;tick++)
            {
                map.Routes.NewTick(tick);
                p.Previous=p.Position;
                p.Step(map,tick);
                p.Cover(tick);
                if (!p.Climbing) continue;
                Check(!p.WeaponAvailable && !p.CanHandleSmoke && !p.GrenadeReady(tick) && !p.Sheltered &&
                    !p.Ducked && p.Exposed,"a climber fought or hid during the crossing");
                if (tick-p.ClimbStart!=p.ClimbTicks/2) continue;
                crossed=true;
                p.Dive(map,start,tick+40,tick);
                float up=p.ClimbRise, chest=Skirmish.TorsoHeight(true,Stance.Stand)+up;
                var aim=p.Position.World(map.PhysicalHeight(p.Position)+chest);
                Check(p.DiveUntil<=tick && up>1 && Mathf.Abs(p.EyeHeight(map)-p.Team.Stats.Eye-up)<.001f &&
                    Mathf.Abs(Skirmish.AimHeight(map,p,tick,out _)-chest)<.001f &&
                    ShotPath.Remaining(map,start.World(aim.y),aim,false,0,0,target:p,checkTarget:true).Contact==p,
                    "the climber ducked or his chest remained behind the bags");
            }
            Check(crossed && p.Position==end && p.WeaponAvailable && p.ClimbRise==0 &&
                p.EyeHeight(map)==p.Team.Stats.Eye,"the rifle or sight did not settle on landing");
        }

        static void OrderedLobs(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var squad=game.StageCheck(1,Role.Line,at);
            var first=squad.People[0];
            var second=squad.People[1];
            var mate=squad.People[2];
            var mark=at+Vector2.right*16;
            first.Position=at;
            second.Position=at+Vector2.up;
            first.NextThrow=game.Ticks+1;
            second.NextThrow=game.Ticks;
            int stock=second.Grenades;
            Check(!game.TryLob(first,mark) && game.TryLob(first,mark,ordered:true),
                "the ordered throw waited for individual initiative");
            mate.Position=mark;
            Check(!game.TryLob(second,mark,ordered:true) && second.Grenades==stock,
                "the second throw ignored a friend at the mark");
            mate.Position=at;
            Check(!game.TryLob(second,mark) && game.TryLob(second,mark,ordered:true) &&
                game.AllGrenades.Count==2 && game.AllGrenades[0].Explosion==game.AllGrenades[1].Explosion &&
                second.Grenades==stock-1,"the squad could not throw together after the mark cleared");
        }

        static void InterceptedFire(Vale flat,Vector2 at)
        {
            foreach (var role in new[]{Role.Line,Role.Tank})
            {
                var game=new Skirmish(flat);
                var gun=game.StageCheck(1,role,at).Leader;
                var target=game.StageCheck(-1,role,at+Vector2.right*24).Leader;
                var witness=game.StageCheck(-1,role,at+Vector2.right*8).Leader;
                gun.Position=at;
                target.Position=at+Vector2.right*24;
                witness.Position=at+Vector2.right*8;
                foreach (var p in game.People)
                    if (p!=gun && p!=target && p!=witness) p.Position+=Vector2.up*20;
                witness.NextCheck=target.NextCheck=CheckStage.Never;
                game.IndexPeople();
                var shot=game.StageShot(gun,target);
                Check(role==Role.Line ? shot.Strike==Strike.Person && witness.Injuries>0 :
                    shot.StruckVehicle==witness.Key && witness.NextCheck==game.Ticks+1 && target.NextCheck==CheckStage.Never,
                    $"{role} interception failed at {shot.Impact}, {shot.Strike}, checks {witness.NextCheck}/{target.NextCheck}");
                Check(gun.Threatens(witness,game.Ticks) && !gun.Threatens(target,game.Ticks),
                    $"{role} hit in front of the intended target lost sight of its attacker");
            }
        }

        static void MissedTank(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns));
            var gun=game.StageCheck(1,Role.AntiArmor,at).Leader;
            var tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*70).Leader;
            for (int i=0;i<64;i++)
            {
                gun.ThreatenedKey=-1;
                tank.NextCheck=CheckStage.Never;
                var shot=game.StageShot(gun,tank);
                if (shot.Strike!=Strike.Pass || shot.Impact.x<tank.Position.x) continue;
                Check(shot.Weapon==Weapon.Launcher && new Look(tank,game.Ticks).Sees(game.Map,gun),
                    "missing visible launcher");
                Check(!gun.Threatens(tank,game.Ticks) && tank.NextCheck==CheckStage.Never,
                    "a missile past a tank alerted the crew at launch");
                return;
            }
            throw new InvalidOperationException("No missile passed the tank");
        }

        static string VehicleMisses()
        {
            // Radcliffe (2008), slide 6. Keep the fit to a tenth of a percentage point.
            foreach (var (metres,expected) in new[]{ (100,.500f),(200,.178f),(300,.084f),(400,.048f),(500,.031f),(600,.022f) })
            {
                float distance=metres/Person.FootScale;
                float chance=Laws.StationaryChance(Weapon.Rifle,distance,Stance.Stand);
                Check(Mathf.Abs(chance-expected)<.0005f && Laws.StationaryChance(Weapon.Rifle,distance,Stance.Prone)<chance,
                    $"rifle reference at {metres} m gave {chance:P2}");
            }
            // Angular kick vanishes at contact and is independent of the visible patch.
            float Kick(Weapon weapon,float distance,float area) => Laws.Variance(weapon,distance,1,area:area)-
                Laws.Variance(weapon,distance,area:area);
            float head=ShotPath.ExposedChest, full=ShotPath.StandingArea;
            Check(Mathf.Abs(Kick(Weapon.MountedGun,400/VehicleLibrary.RangeScale,full)-
                Kick(Weapon.Machinegun,400/Person.FootScale,full))<.00001f,
                "mounted and foot belts used different angular climb at 400 m");
            Check(Mathf.Abs(new Laws.Pattern(Laws.Variance(Weapon.Rifle,0,area:head),head).MissChance-BattleMath.Exp(-2))<.00001f,
                "close aim did not follow the visible disk");
            foreach (var weapon in new[]{Weapon.Rifle,Weapon.Machinegun})
            {
                float kick=Kick(weapon,25,head);
                Check(Kick(weapon,0,head)==0 && Kick(weapon,0,full)==0 && kick>0 &&
                    Mathf.Abs(Kick(weapon,50,full)-4*kick)<.00001f,
                    $"{weapon} burst spread did not scale with distance");
            }
            var pattern=new Laws.Pattern(.5f,Mathf.PI);
            foreach (float q in new[]{0f,.25f,.5f,.99f})
            {
                var miss=pattern.Miss(q,q);
                float outside=BattleMath.Exp(-miss.sqrMagnitude);
                Check(miss.sqrMagnitude>=.99999f && Mathf.Abs(outside-(1-pattern.Chance)*(1-q))<.00001f,
                    "miss and hit came from different distributions");
            }
            var field=CheckTerrain.Flat();
            for (int z=240;z<=260;z++)
            for (int x=200;x<=600;x++) field.levels[z*(field.Size.Width+1)+x]=checked((short)(12*(z-250)));
            int models=0,hits=0,wide=0,shorts=0,over=0;
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var rules=new MatchRules(BattleMode.Conquest,alderFaction:faction,thornFaction:faction);
                var game=new Skirmish(field,rules,903);
                var at=new Vector2(430,250);
                var park=at+Vector2.up*80;
                var cannon=game.StageCheck(1,Role.IFV,park).Leader;
                var launcher=game.StageCheck(1,Role.AntiArmor,park).Leader;
                cannon.Facing=cannon.TurretFacing=launcher.Facing=Vector2.right;
                foreach (var profile in Profile.Orders)
                {
                    if (profile.Human || !game.Rival.Offers(profile)) continue;
                    var target=game.StageCheck(-1,profile,at).Leader;
                    var plates=target.Team.Vehicle.Plates;
                    ++models;
                    foreach (int range in new[]{14,42,180})
                    for (int bearing=0;bearing<360;bearing+=45)
                    {
                        target.Position=range==42 ? at : new Vector2(430,180);
                        target.Facing=Person.Rotate(Vector2.right,bearing);
                        target.TurretFacing=Person.Rotate(target.Facing,61);
                        var bed=target.PhysicalBed(game.Map);
                        Check(range!=42 || bed.Slope.sqrMagnitude>.001f,"missing incline");
                        // Independently bound every plate by its four roof corners in world space.
                        var corners=new System.Collections.Generic.List<Vector3>();
                        void Roof(Bounds part,Vector2 center,Vector2 axis)
                        {
                            for (int i=0;i<4;i++)
                            {
                                var point=center+axis*((i&1)==0 ? part.min.x : part.max.x)+
                                    Vector2.Perpendicular(axis)*(i<2 ? part.min.z : part.max.z);
                                corners.Add(point.World(bed.Height+part.max.y+Vector2.Dot(point-target.Position,bed.Slope)));
                            }
                        }
                        foreach (var part in plates.Fixed) Roof(part,target.Position,target.Facing);
                        if (target.Payload>0) Roof(plates.Cargo,target.Position,target.Facing);
                        if (plates.Turret.size.y>0) Roof(plates.Turret,target.Position+target.Facing*plates.Pivot.x+
                            Vector2.Perpendicular(target.Facing)*plates.Pivot.y,target.TurretAxis);
                        float front=corners.Min(c=>c.x),rear=corners.Max(c=>c.x),top=corners.Max(c=>c.y);
                        for (int i=0;i<64;i++)
                        {
                            var gun=i<32 ? cannon : launcher;
                            (i<32 ? launcher : cannon).Position=park;
                            gun.Position=target.Position-Vector2.right*range;
                            // All draw a pause. Guided rounds draw their fuse only on plate contact.
                            uint state=gun.DrawState;
                            Dice.Roll(ref state);
                            bool guided=gun==launcher && launcher.ATWeapon.Guided;
                            bool hit=guided || Dice.Roll(ref state)<game.VehicleEngagementChance(gun,target,range);
                            if (!hit) { Dice.Roll(ref state); Dice.Roll(ref state); }
                            var shot=game.StageShot(gun,target);
                            Check(gun.DrawState==state && shot.Hit==hit && !shot.Dud,
                                $"{shot.Weapon} against {target.Team.Vehicle.Model} at {range} m, {bearing}° changed a hit or the next roll");
                            if (hit)
                            {
                                Check(shot.Strike==Strike.Armor && shot.StruckVehicle==target.Key,"lost plate contact");
                                ++hits;
                                continue;
                            }
                            if (shot.Impact.x<=front-2 && shot.Strike==Strike.Ground) { ++shorts; continue; }
                            var side=Vector2.Perpendicular((shot.Impact-shot.Muzzle).Ground().normalized);
                            if (side.y*(shot.Impact.z-target.Position.y)<0) side=-side;
                            if (corners.All(c=>Vector2.Dot((shot.Muzzle-c).Ground(),side)>=.5f)) { ++wide; continue; }
                            float Height(float x)
                            {
                                float t=(x-shot.Muzzle.x)/(shot.Impact.x-shot.Muzzle.x);
                                return ShotPath.At(shot.Muzzle,shot.Impact,shot.Bend,gun.Launcher ? ShotPath.Clock(t) : t).y;
                            }
                            Check(shot.Impact.x>=rear+5 && Mathf.Min(Height(front),Height(rear))>=top+.5f,
                                $"{target.Team.Vehicle.Model} at {range} m, {bearing}°: miss crossed the vehicle from {shot.Muzzle} to {shot.Impact}");
                            Check(shot.Strike!=Strike.Pass || shot.Impact.y>game.Map.CollisionFloor(shot.Impact.Ground()),
                                "a diving missile reached the ground without detonating");
                            ++over;
                        }
                    }
                    target.Position=park;
                }
            }
            Check(hits>0 && wide>0 && shorts>0 && over>0,"missing hit or miss direction");
            return $"{models} models, {hits} hits, {wide} wide, {shorts} short, {over} over";
        }

        static void FriendlyLanes(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var pair=game.StageCheck(1,Role.Sniper,at);
            var gun=pair.Leader;
            var mate=pair.People[1];
            var targets=game.StageCheck(-1,Role.Sniper,at+Vector2.right*40);
            var near=targets.Leader;
            var flank=targets.People[1];
            gun.Position=gun.Previous=gun.Goal=at;
            mate.Position=mate.Previous=mate.Goal=at+Vector2.right*12;
            near.Position=near.Previous=near.Goal=at+Vector2.right*40;
            flank.Position=flank.Previous=flank.Goal=at+new Vector2(68,30);
            targets.HoldFire=true;
            mate.HoldShots();
            game.Observe(gun);
            Check(gun.Target==flank,"a friendly in the preferred lane prevented taking the open flank");
            pair.DirectFire(0,new Sighting(near,0,gun.ReportName));
            game.Observe(gun);
            var origin=at.World(1.38f);
            var center=near.Position.World(1.38f);
            var open=flank.Position;
            Check(pair.ForcedTarget?.Key==near.Key && gun.Target==flank && gun.Seen?.Key==flank.Key &&
                ShotPath.Remaining(game.Map,origin,center,false,0,0,game,gun,near,true).Contact==mate &&
                ShotPath.Remaining(game.Map,origin,open.World(1.38f),false,0,0,game,gun,flank,true).Contact==flank,
                "a blocked fire order lost the mark or failed to take the clear flank");
            // Both enemies now stand behind the same friendly. Only the sighting should remain.
            flank.Position=flank.Previous=flank.Goal=at+Vector2.right*68;
            game.IndexPeople();
            game.Observe(gun);
            Check(gun.Seen?.Key==near.Key && gun.Target==null,"a fire order shot through an ally or erased the sighting");
            flank.Position=flank.Previous=flank.Goal=open;
            game.IndexPeople();
            mate.Position+=Vector2.up*.68f;
            Check(game.FriendlyInLane(gun,origin,center) &&
                ShotPath.Remaining(game.Map,origin,center,false,0,0,game,gun,near,true).Contact==near,
                "the gunner ignored dispersion or a clear committed shot struck an enlarged body");
            mate.Position-=Vector2.up*.68f;
            mate.Stance=Stance.Prone;
            game.Observe(gun);
            Check(gun.Target==near,"a prone ally blocked a clear shot overhead");
            mate.Facing=Vector2.right;
            mate.Position+=Vector2.up*.45f;
            var low=at.World(.37f);
            var lowAim=near.Position.World(.37f);
            Check(game.FriendlyInLane(gun,low,lowAim) &&
                ShotPath.Remaining(game.Map,low,lowAim,false,0,0,game,gun,near).Contact==null,
                "a low rifle ignored a prone ally beside the lane or hit an enlarged body");
            mate.Position-=Vector2.up*.45f;
            // From behind, the boots are separated and extend past the torso.
            Person Behind(float offset) => ShotPath.Remaining(game.Map,(at+Vector2.up*offset).World(.14f),
                (mate.Position-Vector2.right*.6f+Vector2.up*offset).World(.14f),false,0,0,game,gun,near).Contact;
            Check(Behind(.17f)==mate && Behind(0)==null,"a prone leg was missed or the gap between the boots was solid");
            var from=at.World(1.38f);
            var aim=near.Position.World(1.38f);
            mate.Stance=Stance.Stand;
            Check(game.FriendlyInLane(gun,from,aim) && !game.FriendlyInLane(gun,from,aim,true) &&
                ShotPath.Remaining(game.Map,from,aim,false,.5f,0,game,gun,near,true).Contact==near,
                "launcher arc or an already flown segment used a flat firing lane");
            var mounted=new Section(99,1,Role.AFV,"Escort",at,-1,game.Map,900).Leader;
            mounted.Position=at;
            mounted.Facing=Vector2.right;
            mate.Stance=Stance.Crouch;
            mate.Velocity=Vector2.right*4;
            Check(game.FriendlyInLane(mounted,at.World(1.89f),near.Position.World(1.89f)) &&
                !game.FriendlyInLane(mounted,at.World(2.5f),near.Position.World(2.5f)),
                "mounted gun ignored a rising runner or blocked a clear high lane");
            mate.Stance=Stance.Stand;
            mate.Velocity=Vector2.zero;
            game.Map.AddSmoke((at+Vector2.right*6).World(0),-60);
            game.Map.AdvanceSmoke(0);
            Check(!game.FriendlyInLane(gun,from,aim) &&
                ShotPath.Remaining(game.Map,from,aim,false,0,0,game,gun,near,true).Contact==mate,
                "smoke disclosed a hidden ally or made the shot pass through them");
            // Force the shot, bypassing the live fire-control decision. The round for a comrade stays in the barrel,
            // whether he stands before the muzzle or smoke hides one of another squad.
            mate.Position=at+Vector2.right*1.6f;
            int stock=gun.Ammo;
            CheckLuck.Next(gun,.05f,.05f); // Well aimed. A wild round can pass him by.
            game.StageShot(gun,near);
            mate.Position=at-Vector2.right*5;
            var hidden=game.StageCheck(1,Role.Sniper,at+Vector2.right*8).Leader;
            hidden.Position=hidden.Previous=hidden.Goal=at+Vector2.right*8;
            game.IndexPeople();
            CheckLuck.Next(gun,.05f,.05f);
            game.StageShot(gun,near);
            Check(gun.Ammo==stock && mate.Injuries==0 && hidden.Injuries==0 && gun.ThreatenedKey<0,"fired into a comrade");
            // With him out of the way it goes.
            hidden.Position=hidden.Previous=hidden.Goal=at+Vector2.up*8;
            game.IndexPeople();
            game.StageShot(gun,near);
            Check(gun.Ammo==stock-1 && hidden.Injuries==0,"held fire with nobody in the way");

            // A round that passes over a ducking target can still catch a later crossing.
            // Stage both listeners before the tick indexes the formation.
            game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            targets=game.StageCheck(-1,Role.Sniper,at+Vector2.right*40);
            targets.HoldFire=true;
            near=targets.Leader;
            flank=targets.People[1];
            flank.Position=flank.Previous=flank.Goal=near.Position+Vector2.up*1.5f;
            game.Tick();
            near.Stance=flank.Stance=Stance.Stand;
            var high=near.Position.World(2);
            game.Impact(new Shot(from,high,1,game.Ticks,false,true,Weapon.Rifle,Strike.Pass),near,null,false);
            Check(flank.Strain>0 && flank.Injuries==0 && near.Injuries==0,$"near pass bystander strain {flank.Strain}, injuries {flank.Injuries}/{near.Injuries}");
            float strain=flank.Strain, direct=near.Strain;
            game.Impact(new Shot(from,high+Vector3.up*9,1,game.Ticks,false,true,Weapon.Rifle,Strike.Pass),near,null,false);
            Check(flank.Strain==strain,"a distant flyover suppressed a bystander");
            game.Impact(new Shot(from,high+Vector3.up*9,1,game.Ticks,false,true,Weapon.Rifle,Strike.Pass),near,null,false,FireMode.Suppress);
            Check(flank.Strain==strain && near.Strain==direct,"a distant flyover suppressed a bystander or its intended target");
            near.Strain=0;
            game.Impact(new Shot(from,high,1,game.Ticks,false,true,Weapon.Machinegun,Strike.Pass),near,null,false,FireMode.Suppress);
            Check(near.Strain==direct && direct>strain,"the same miss changed with the gun or order");
            // Hold position and posture fixed, starting with that first pass.
            void Gap(int ticks)
            {
                for (int i=0;i<ticks;i++) near.Strain=Laws.RecoverStrain(near.Strain,Skirmish.Step);
            }
            void Pass() => game.Impact(new Shot(from,high,1,game.Ticks,false,true,Weapon.Rifle,Strike.Pass),near,null,false);
            for (int i=2;i<=4;i++)
            {
                Gap(Production.TicksPerSecond);
                Pass();
                Check(near.Pinned==(i==4),"wrong onset at one close pass per second");
            }
            Gap(3*Production.TicksPerSecond);
            Check(near.Pinned,"rose before the first sustaining pass");
            Pass();
            Gap(3*Production.TicksPerSecond);
            Check(near.Pinned,"rose between sustaining passes");
            Gap(1);
            Check(!near.Pinned,"stayed down after fire ceased");
            Gap(4*Production.TicksPerSecond);
            Check(near.Strain==0,"strain survived full recovery");

            game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var crew=game.StageCheck(1,Role.Warden,at);
            var crossing=game.StageCheck(1,Role.Sniper,at+new Vector2(60,8));
            var exposed=crossing.Leader;
            targets=game.StageCheck(-1,Role.Sniper,aim.Ground());
            crew.HoldFire=crossing.HoldFire=targets.HoldFire=true;
            crossing.OrderedStance=Stance.Stand;
            targets.OrderedStance=Stance.Prone;
            near=targets.Leader;
            near.Position=near.Previous=near.Goal=aim.Ground();
            foreach (var p in targets.People) p.Change=new(p.Stance=Stance.Prone);
            game.StageFlight(new Shot(from,aim,1,0,true,true,Weapon.MountedGun,Strike.Person,shooter:crew.Id),near);
            game.Tick();
            exposed.Position=exposed.Previous=exposed.Goal=at+Vector2.right*60;
            while (game.Ticks<game.Shots[0].LandingTick && game.Ticks<Shot.MaxFlight) game.Tick();
            var landed=game.Shots[0];
            Check(landed.Strike==Strike.Person && landed.StruckSide==1 && landed.Impact.x>aim.x &&
                near.Injuries==0 && exposed.Injuries==1 && exposed.InjuryTick==landed.LandingTick,
                "a crossing ally escaped an overshoot or took damage before contact");

            // A carrier's misses land metres to either side of its target. It waits for anyone on their feet
            // that close to the line, and fires once they are clear of it.
            game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var carrier=game.StageCheck(1,Role.IFV,at).Leader;
            var escort=game.StageCheck(1,Role.Sniper,at+Vector2.right*20);
            game.StageCheck(-1,Role.Hauler,at+Vector2.right*60);
            carrier.Facing=Vector2.right;
            // On Hold it can't step out of the escort's way, so every distance is measured from one place.
            game.Stop(game.Desk(1).Units[carrier.Team.Id]);
            escort.HoldFire=true;
            escort.OrderedStance=Stance.Stand;
            int Rounds(float offset,float along=20)
            {
                int fired=0;
                for (int i=0;i<160;i++)
                {
                    foreach (var p in escort.People)
                    {
                        p.Position=p.Previous=p.Goal=at+new Vector2(along,offset+p.Slot*12);
                        p.Stance=Stance.Stand;
                    }
                    game.Tick();
                    foreach (var round in game.Shots)
                        if (round.Tick==game.Ticks && round.Side==1 && round.Weapon==Weapon.Autocannon) ++fired;
                }
                return fired;
            }
            Check(Rounds(4,62)==0,"a burst could strike the escort just behind the truck");
            int risky=Rounds(1.2f), safe=Rounds(6);
            Check(risky==0 && safe>0,$"carrier fired {risky} rounds past a comrade 1.2 m off the line and {safe} at 6 m");
        }

        // Our own squad stands six metres beside the man a tank aims at. For him alone the crew keeps its shell back. With
        // his whole squad round him, or ours farther off, the same shell is worth it.
        static void ShellsAmongFriends(Vale flat,Vector2 at)
        {
            (int shells,int belt) Fire(int around,float away,int squads=1,bool belts=false)
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var tank=game.StageCheck(1,Role.Tank,at).Leader;
                var ours=new Section[squads];
                for (int i=0;i<squads;i++) ours[i]=game.StageCheck(1,Role.Line,at+Vector2.right*60);
                var theirs=game.StageCheck(-1,Role.Line,at+Vector2.right*60);
                var man=theirs.Leader;
                tank.Facing=Vector2.right;
                if (!belts) CheckStage.Silence(tank,main:false);
                foreach (var p in game.People)
                    if (p!=tank) { p.HoldShots(); p.Grenades=0; }
                (int shells,int belt) fired=default;
                for (int i=0;i<200 && man.Mobile;i++)
                {
                    for (int k=0;k<squads;k++)
                        foreach (var p in ours[k].People) p.Position=p.Previous=p.Goal=at+new Vector2(58+p.Slot,away+k);
                    foreach (var p in theirs.People) p.Position=p.Previous=p.Goal=at+(p.Slot<around ? new Vector2(60,-p.Slot) : new Vector2(260,-60));
                    game.Map.Smoke.Clear(); // A squad under shells screens itself.
                    game.Tick();
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=1) continue;
                        if (shot.BlastRound) ++fired.shells;
                        else if (shot.Weapon==Weapon.MountedGun) ++fired.belt;
                    }
                    Check(!man.Mobile || i<40 || tank.Target?.Team==theirs,"a tank lost sight of the man beside our own people");
                }
                return fired;
            }
            var alone=Fire(1,6);
            Check(alone.shells==0,$"a tank fired {alone.shells} shells at one man with our own squad six metres beside him");
            Check(Fire(1,60).shells>0,"a tank kept its shell back from a man with nobody of ours near him");
            Check(Fire(6,6).shells>0,"a tank kept its shell back from a whole squad beside our own");
            // This close the machine gun could hit them as well. Two squads farther out only the shell still can.
            var held=Fire(1,14,squads:2,belts:true);
            Check(held.shells==0 && held.belt>0,$"the machine gun fell silent with the main gun: {held.shells} shells, {held.belt} rounds from the belt");
        }

        // The gunner's line is clear, but a round that strays would strike one of ours. It stays in the barrel and costs nothing.
        static void StrayRounds(Vale flat,Vector2 at)
        {
            foreach (var role in new[]{Role.IFV,Role.Tank,Role.AFV})
            {
                var game=new Skirmish(flat);
                var gun=game.StageCheck(1,role,at).Leader;
                var target=game.StageCheck(-1,Role.Line,at+Vector2.right*40).Leader;
                var beside=game.StageCheck(1,Role.Line,at+Vector2.right*30).People;
                foreach (var p in target.Team.People) if (p!=target) p.Position=at-Vector2.right*(20+2*p.Slot);
                gun.Facing=gun.TurretFacing=Vector2.right;
                gun.Target=target;
                int kept=0, fired=0;
                void Volley(bool near)
                {
                    foreach (var p in beside) p.Position=p.Previous=at+new Vector2(26+2*p.Slot,near ? p.Slot%2==0 ? .5f : -.5f : 30);
                    game.IndexPeople();
                    for (int i=0;i<200;i++)
                    {
                        gun.Ammo=9;
                        gun.NextRound=0;
                        int burst=gun.Burst;
                        float worn=gun.PersonalFeed.BarrelLoad;
                        var shot=game.StageShot(gun,target);
                        if (shot.Muzzle!=default)
                        {
                            Check(gun.Ammo==8 && (shot.Strike!=Strike.Person || beside.All(p=>(p.Position-shot.Impact.Ground()).magnitude>.6f)),
                                $"{role} fired into his own men");
                            ++fired;
                            continue;
                        }
                        Check(near && gun.Ammo==9 && gun.Burst==burst && gun.PersonalFeed.BarrelLoad==worn && gun.NextRound==game.Ticks+5,
                            $"{role} paid for a round he kept, or kept one with nobody near");
                        ++kept;
                    }
                }
                Volley(true);
                Check(kept>0,$"{role} never held a round with six men beside the line");
                fired=0;
                Volley(false);
                Check(fired==200,$"{role} kept rounds with everybody 30 m away");
            }
        }

        static void CloseLanes(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var pair=game.StageCheck(1,Role.Sniper,at);
            var target=game.StageCheck(-1,Role.Sniper,at);
            target.HoldFire=true;
            target.People[1].Health=Condition.Dead;
            var enemy=target.Leader;
            void Place(Person p,Vector2 delta)
            {
                p.Position=p.Previous=p.Goal=at+delta;
                p.Change=new(p.Stance=Stance.Crouch);
                p.Facing=delta.x>0 ? Vector2.left : Vector2.right;
            }
            Place(enemy,new(.73f,.03f));
            Place(pair.Leader,new(-.06f,-.01f));
            Place(pair.People[1],new(1.47f,-.25f));
            foreach (var p in pair.People)
            {
                game.Observe(p);
                Check(p.Target==enemy,"a comrade beyond arm's reach kept both rifles silent");
            }
            Place(pair.Leader,new(-2,0));
            game.Observe(pair.Leader);
            Check(pair.Leader.Target==enemy,"a comrade behind the target blocked a longer approach");
            Place(pair.People[1],new(-.06f,-.01f));
            game.Observe(pair.Leader);
            Check(pair.Leader.Target==null,"a comrade between muzzle and target did not stop the shot");
        }

        static void FieldWatch(Vale flat)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,teamCount:4));
            Section Deploy(int side,Vector2 origin)
            {
                var team=game.StageCheck(side,Role.Line,origin);
                foreach (var p in team.People)
                {
                    p.Position=p.Previous=p.Goal=origin+Vector2.right*(1.6f*p.Slot);
                    p.Facing=(team.Company.Yard-origin).normalized;
                    p.NextRound=p.NextThrow=int.MaxValue;
                }
                return team;
            }

            var at=flat.home+Vector2.one*160;
            var a=Deploy(1,at);
            var b=Deploy(1,at+Vector2.up*16);
            var north=Deploy(2,Skirmish.Home(flat,2)+Vector2.down*160);
            game.AdvanceTicks(100);
            var front=a.Leader.Facing;
            var flank=b.Leader.Facing;
            Check(Vector2.Dot(front,flank)<.85f && Vector2.Dot(front,Vector2.one.normalized)>.8f &&
                north.Leader.Facing.y<-.6f,"nearby guides duplicated an approach or watched the wrong base");
            foreach (var squad in new[]{a,b})
                Check(Array.TrueForAll(squad.People,p=>Vector2.Dot(p.Facing,(p.Position-squad.Company.Yard).normalized)>-.45f) &&
                    Array.Exists(squad.People,p=>Vector2.Dot(p.Facing,squad.Leader.Facing)<.3f),
                    "idle rifles left a flank unwatched or aimed home "+string.Join(" ",Array.ConvertAll(squad.People,
                        p=>$"{p.Slot} {p.Facing}/{p.Outlook} rear={squad.RearWatch==p} {p.Duty} quiet={p.QuietGuard(game.Ticks)}")));
            var blocked=north.Leader.Facing;
            game.Map.BlockSite(north.Position+blocked*12,2,8);
            game.AdvanceTicks(64);
            Check(Vector2.Dot(blocked,north.Leader.Facing)<.85f && game.Map.ClearView(north.Position,
                north.Stats.Eye,north.Position+north.Leader.Facing*Person.WatchRange,1),"guard kept watching a new wall");
            Check(Vector2.Dot(front,a.Leader.Facing)>.99f && Vector2.Dot(flank,b.Leader.Facing)>.99f,
                "neighbouring squads kept exchanging lanes");

            foreach (var squad in new[]{a,b})
                game.Map.Excavate(squad.Position-Vector2.right*2,squad.Position+Vector2.right*10);
            game.AdvanceTicks(80);
            Person Guard(Section squad) => Array.Find(squad.People,p=>p.Vigil==Vigil.Watching);
            var guard=Guard(a);
            var other=Guard(b);
            Check(guard!=null && other!=null && guard.TrenchRun!=other.TrenchRun &&
                Vector2.Dot(guard.Facing,other.Facing)<.85f && Vector2.Dot(guard.Facing,guard.Outlook)>.99f &&
                Array.Exists(a.People,p=>p.Vigil==Vigil.Resting),"parallel trenches lost their shared fields of watch");

            // The sentry has to turn and see for themselves before returning fire.
            // It stands off the line of the trench, where no comrade is in the way of the shot.
            var truck=game.StageCheck(-1,Role.Hauler,guard.Position-Vector2.one.normalized*36).Leader;
            Check(!new Look(guard,game.Ticks).Sees(game.Map,truck),"watch granted rear sight");
            guard.Suppress(truck.Position,.04f,game.Ticks);
            game.AdvanceTicks(40);
            Check(guard.Target==truck && Vector2.Dot(guard.Facing,(truck.Position-guard.Position).normalized)>.95f,
                "rear fire failed to interrupt trench watch");
            // Nobody is left in it to climb out and be a threat of his own.
            truck.Team.CrewOut=true;
            truck.Wound(true,game.Ticks,100);
            game.AdvanceTicks(300);
            Check(Guard(a) is Person fresh && fresh.Target==null && Vector2.Dot(fresh.Facing,Vector2.one.normalized)>.45f,
                "cleared rear threat held the trench facing home");

            foreach (var army in game.Armies)
            {
                var away=(game.Map.Size.Center-army.Yard).normalized;
                var beyond=game.Map.Size.Center+away*100;
                var half=Vector2.Perpendicular(away)*4;
                foreach (int sign in new[]{1,-1})
                {
                    var mid=beyond+away*(sign*10);
                    game.Map.Excavate(mid-half*sign,mid+half*sign,army.Side);
                    var cut=game.Map.Cuts[^1];
                    var bank=game.Map.Banks.Batches[^1].Cuts[^1];
                    Check(bank.Run.Front==cut.front && Vector2.Dot(Vector2.Perpendicular(cut.b-cut.a)*cut.front,away)>0 &&
                        Vector2.Dot(game.Map.Outward(army.Side,mid),away)>0,"backwards bank beyond midfield for "+army.Side);
                }
            }
        }

        static void ExposedCrew(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true,thornFaction:Faction.Union));
            var line=game.StageCheck(1,Role.Line,at);
            var rifle=line.Leader;
            foreach (var p in line.People)
            {
                p.Grenades=0;
                p.Facing=p==rifle ? Vector2.left : Vector2.right;
                if (p!=rifle) CheckStage.Silence(p);
            }
            // Outside the close alarm the loader can safely come back up.
            var tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*80).Leader;
            var far=game.StageCheck(-1,Role.Tank,at+Vector2.right*350).Leader;
            tank.Team.HoldFire=far.Team.HoldFire=true;
            var selection=new System.Collections.Generic.List<Group>{game.Groups[line.Id]};
            var from=line.Leader.Aperture;
            Check(!new Look(rifle,game.Ticks).Sees(game.Map,tank),"the rifle already saw the ordered hatch behind him");
            Check(game.ObservedCrew(tank.Key,from) && !game.ObservedCrew(far.Key,from) &&
                line.Leader.CanFireAt(tank) && game.DirectFire(selection,tank.Key,false,out int accepted,out _)==null &&
                accepted==1,"rifles missed a visible loader or observed a hidden one");
            tank.ShelterCrewUntil=40;
            for (int t=1;t<=12;t++) tank.AdvanceCrew(t);
            Check(!game.ObservedCrew(tank.Key,from) && !line.Leader.CanFireAt(tank) &&
                game.DirectFire(selection,tank.Key,false,out _,out var said)==null && said==Section.NoWeaponForIt && line.Watching,
                "a closed hatch still offered a rifle target, or nobody watched it");
            int ammo=rifle.Ammo;
            while (game.Ticks<38) game.Tick();
            Check(rifle.Ammo==ammo && rifle.DirectedTarget?.Key==tank.Key && Vector2.Dot(rifle.Facing,Vector2.right)>.9f,
                "a rifle ignored the ordered bearing or shot through the closed hatch");
            while (game.Ticks<180 && rifle.FireUntil<=game.Ticks) game.Tick();
            Check(rifle.FireUntil>game.Ticks && rifle.Target==tank,"rifle failed to engage when the ordered loader reappeared");
        }

        // Told to pull back, a squad fires at its mark until it hears that. A mark it was given in the meantime stays.
        static void WordOnItsWay(Vale flat,Vector2 at)
        {
            foreach (bool newer in new[]{false,true})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var squad=game.StageCheck(1,Role.Line,at);
                var enemy=game.StageCheck(-1,Role.Guard,at+Vector2.right*60);
                foreach (var team in new[]{squad,enemy})
                    foreach (var member in team.People) member.NextRound=member.NextThrow=int.MaxValue;
                game.Tick();
                var unit=game.Groups[squad.Id];
                var target=new BattleOrder(Request.ForceTarget,value:enemy.Leader.Key){Teams=new System.Collections.Generic.List<Group>{unit}};
                Check(target.Apply(game).Ok && game.Withdraw(unit)==null && squad.AwaitingOrder(unit),"no order on its way");
                game.Tick();
                Check(squad.AwaitingOrder(unit) && squad.ForcedTarget.HasValue,"dropped its mark before the word to pull back had arrived");
                if (newer) Check(target.Apply(game).Ok,"a new mark was refused");
                for (int i=0;i<100 && squad.AwaitingOrder(unit);i++) game.Tick();
                Check(!squad.AwaitingOrder(unit) && squad.ForcedTarget.HasValue==newer,
                    newer ? "an older order took away a newer mark" : "kept its mark after the word to pull back");
            }
        }

        static void AttackOnMarch()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=new Vector2(190,290);
            var (team,unit)=game.Stage(1,Role.Line,at);
            team.HoldFire=true;
            var enemy=game.StageQuiet(-1,Role.Line,at+Vector2.right*23);
            Check(game.Move(unit,at+Vector2.up*50),"march refused");
            game.AdvanceSeconds(3);
            int march=unit.Issued;
            var order=new BattleOrder(Request.ForceTarget,value:enemy.Leader.Key){Teams=new(){unit}};
            Check(order.Apply(game).Ok && game.Wait(()=>team.People.Any(p=>p.OnMarch && p.Target?.Team==enemy &&
                p.FireUntil>game.Ticks),5) && unit.Issued==march,"marched past a direct fire order or lost the route");
        }

        static void ReportedLane()
        {
            var game=CheckTerrain.Flat().Duel(Faction.FreeTowns,Faction.Frontier);
            var at=game.Map.Size.Center;
            var (gun,unit)=game.Stage(1,Role.SPG9,at);
            var target=game.StageQuiet(-1,Role.IFV,at+Vector2.right*80).Leader;
            Check(game.ClearLaneFor(unit,target.Key)==null,"unreported vehicle gave a firing lane");
            game.OwnDesk.Receive(new Sighting(target,game.Ticks,"Patrol"),game.Ticks);
            Check(game.ClearLaneFor(unit,target.Key)==at,"a clear shot sent the gun away");
            game.Map.Raise(at+Vector2.right*24,at);
            var before=game.LanFingerprint();
            var lane=game.ClearLaneFor(unit,target.Key);
            Check(lane.HasValue && lane.Value!=at && game.Map.Routes.Reachable(at,lane.Value,Travel.Wheel) &&
                game.LanFingerprint()==before,"no reachable firing lane round the house, or looking changed the battle");
            target.Put(at-Vector2.right*50);
            Check(game.ClearLaneFor(unit,target.Key)==lane,"lane followed an unreported move");
            target.Put(at+Vector2.right*80);
            gun.Leader.Put(lane.Value);
            gun.Leader.Facing=(target.Position-lane.Value).normalized;
            Check(game.Wait(()=>gun.Leader.FireUntil>game.Ticks && gun.Leader.Target==target,15),
                "the gun could not fire from its previewed lane");
        }

        static void ApproachTarget(Vale flat,Vector2 at)
        {
            Skirmish game;
            // He lies down on their way there. Riflemen, who reach farther than they make out a man lying down, go on until they do.
            foreach (var role in new[]{Role.Scout,Role.Line})
            {
                game=flat.Duel();
                // The opening squads would have him before they arrive.
                foreach (var other in game.Teams(1)) other.HoldFire=true;
                var (team,unit)=game.Stage(1,role,at);
                var (held,guard)=game.Stage(1,role,at+Vector2.up*12);
                var enemy=game.StageQuiet(-1,Role.Line,at+Vector2.right*(team.Leader.Range+2*Skirmish.LocalReach));
                game.StageQuiet(1,Role.Line,enemy.Position+Vector2.up*18);
                game.Stop(guard);
                var mark=enemy.Leader;
                var order=new BattleOrder(Request.ForceTarget,value:mark.Key){Teams=new(){unit}};
                int prior=unit.Issued;
                Check(order.Apply(game).Directed==1 && team.ForcedTarget?.Key==mark.Key && unit.Issued==prior &&
                    !team.MembersInTransit,"focus turned into a march towards a distant mark");
                order.Flag=true;
                order.Teams=new(){guard};
                int serial=guard.Issued;
                Check(order.Apply(game).Error=="Holding position · No clear shot" && guard.Issued==serial &&
                    !held.ForcedTarget.HasValue,"a blocked fire order displaced Hold");
                order.Teams.Add(unit);
                Check(order.Apply(game).Directed==1 && unit.Order==Intent.Move && team.ForcedTarget?.Key==mark.Key,
                    "a distant enemy seen by a neighbour did not bring them into range");
                Check(game.AdvanceUntil(60*Production.TicksPerSecond,()=>team.People.Any(p=>p.Target==mark && p.FireUntil>game.Ticks)) &&
                    held.Holding && guard.Issued==serial && !held.MembersInTransit,"ordered to attack, they never fired or a held unit moved");
            }

            game=flat.Duel();
            var (pair,anti)=game.Stage(1,Role.AntiArmor,at);
            var truck=game.StageQuiet(-1,Role.Hauler,at+Vector2.right*60).Leader;
            var foot=game.StageQuiet(-1,Role.Line,at+new Vector2(30,18));
            pair.People.HoldShots();
            Check(game.DirectFire(new(){anti},truck.Key,false,out _,out _)==null &&
                game.AdvanceUntil(Person.ContactMemory,()=>pair.Leader.Target==truck &&
                    pair.People.Skip(1).Any(p=>p.Target?.Team==foot)),"the escort ignored infantry while the launcher aimed");
        }

        static void FireOrders(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var squad=game.StageCheck(1,Role.Line,at);
            var truck=game.StageCheck(1,Role.Hauler,at+Vector2.up*12);
            var close=game.StageCheck(-1,Role.Line,at+Vector2.right*16);
            var far=game.StageCheck(-1,Role.Guard,at+new Vector2(48,12));
            foreach (var team in new[]{squad,close,far})
                foreach (var member in team.People) member.NextRound=member.NextThrow=int.MaxValue;
            var unit=game.Groups[squad.Id];
            var selection=new System.Collections.Generic.List<Group>{unit,game.Groups[truck.Id]};
            var actor=squad.Leader;
            actor.NextCheck=0;
            game.Tick();
            Check(actor.Target?.Team==close,"missing initial close threat");
            int serial=unit.Issued;
            var order=new BattleOrder(Request.ForceTarget,value:far.Leader.Key){Teams=selection};
            var result=order.Apply(game);
            Check(result.Ok && result.Directed==1 && actor.Target==null && truck.ForcedTarget==null,
                "focus moved a support truck, kept the old lock or granted immediate sight");
            game.Tick();
            Check(actor.Target==far.Leader && unit.Issued==serial && !actor.ShouldSuppress(far.Leader,game.Ticks),
                "nearby infantry displaced an explicit target");
            var silence=new BattleOrder(Request.HoldFire){Teams=selection};
            Check(silence.Apply(game).Directed==1 && squad.HoldFire && actor.Target==null,"hold fire refused");
            int ammo=actor.Ammo;
            actor.NextRound=0;
            game.AdvanceTicks(32);
            Check(actor.Ammo==ammo && actor.Target==null && actor.Seen.HasValue,"hold fire shot or stopped observation");
            actor.HoldShots();
            Check(order.Apply(game).Ok && !squad.HoldFire,"targeting did not release hold fire");
            game.Tick();
            Check(actor.Target==far.Leader,"lost the designated soldier on release");
            far.Isolated=true;
            game.Tick();
            Check(actor.Target==null && squad.ForcedTarget.HasValue,"fired on memory or switched immediately");
            for (int i=0;i<Person.ContactInterval && actor.Target==null;i++) game.Tick();
            Check(actor.Target?.Team==close && squad.ForcedTarget?.Key==far.Leader.Key,"waited for the mark to expire before defending");
            far.Isolated=false;
            for (int i=0;i<Person.ContactInterval && actor.Target!=far.Leader;i++) game.Tick();
            Check(actor.Target==far.Leader,"kept firing at the fallback when the mark returned");
            far.Isolated=true;
            for (int i=0;i<100 && squad.ForcedTarget.HasValue;i++) game.Tick();
            game.Tick();
            Check(!squad.ForcedTarget.HasValue && actor.Target?.Team==close,"did not resume after losing contact");
            Check(silence.Apply(game).Ok && game.ToggleSuppression(selection)==true &&
                !squad.HoldFire && squad.SuppressionOrdered && unit.Issued==serial,"suppress left weapons silent");
            far.Isolated=false;
            game.Tick();
            Check(order.Apply(game).Ok && !squad.SuppressionOrdered,"targeting did not end suppression");
            // Only he fires. The switch to suppression had let the others shoot again.
            foreach (var member in squad.People) member.NextRound=member.NextThrow=int.MaxValue;
            actor.NextRound=0;
            var chosen=far.Leader;
            // The squad's load can top him up on the tick of his shot. That shot may fell the man it was meant for.
            int search=Search(actor,chosen,game.Ticks);
            for (int i=0;i<search+36+actor.ProneAimTicks && actor.FireUntil<=game.Ticks;i++) game.Tick();
            Check(actor.FireUntil>game.Ticks && (actor.Target==chosen || !chosen.Mobile),"did not fire on the selected soldier");

            var crew=game.StageCheck(1,Role.Mortar,at+Vector2.up*6);
            crew.LaidAt=game.Ticks;
            crew.Mission=new FireMission { Target=at+Vector2.right*120, Ordered=true };
            var gunner=crew.Leader;
            gunner.Acquire(close.Leader,game.Ticks);
            Check(gunner.Serving && !gunner.CanShoot,"crew broke off a fire mission without orders");
            var crewOrder=new BattleOrder(Request.ForceTarget,value:close.Leader.Key){Teams=new(){game.Groups[crew.Id]}};
            Check(crewOrder.Apply(game).Ok && !crew.CanFireMortar && gunner.CanShoot,
                "direct order failed to switch the crew from tube to rifle");
            crew.DirectFire(game.Ticks);
            Check(crew.CanFireMortar && crew.Mission!=null && !gunner.CanShoot,"crew lost the original mission");
        }

        static void Contacts(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var actor=game.StageCheck(1,Role.Guard,at).Leader;
            var hidden=game.StageCheck(-1,Role.Line,at+Vector2.right*20);
            var visible=game.StageCheck(-1,Role.Line,at+Vector2.up*37);
            game.StageCheck(-1,Role.Tank,at+Vector2.right*24);
            game.StageCheck(-1,Role.IFV,at+new Vector2(19,36));
            game.Map.BlockSite(at+Vector2.right*10,5,8);
            actor.NextCheck=0;
            game.Tick();
            Check(actor.Target?.Team==visible,"hidden candidates masked an exposed contact");
            Check(actor.ArmorAlert(game.Ticks),"missed a visible vehicle while watching another contact");

            var contact=actor.Target;
            actor.Facing=Vector2.down;
            actor.FireUntil=10;
            actor.ShotFacing=actor.LookFacing;
            // A stationary sight line needs a settled posture at both ends.
            actor.Change=new(actor.Stance);
            contact.Change=new(contact.Stance);
            contact.Position+=Vector2.right*4;
            actor.Track(game.Map,2);
            var pose=new Motion(actor,1,2);
            Check(actor.Target==contact && pose.Firing &&
                Vector2.Angle(pose.ActionFacing,contact.Position-actor.Position)<.1f,
                "lost sight or kept stale aim while turning during a burst");
            var unknown=hidden.Leader;
            unknown.Position=contact.Position;
            Check(!new Look(actor,2).Sees(game.Map,unknown),"tracking granted rear vision for new contacts");
            int traces=game.Map.SightTraces;
            for (int t=3;t<=22;t++) actor.Track(game.Map,t);
            Check(actor.Target==contact && game.Map.SightTraces==traces,
                "kept tracing unchanged terrain between stationary actors");
            contact.Position+=Vector2.right*.05f;
            actor.Track(game.Map,23);
            Check(game.Map.SightTraces==traces+1,"movement within a cell reused the old sight line");
            game.Map.BlockSite((actor.Position+contact.Position)*.5f,4,8);
            actor.Track(game.Map,24);
            Check(actor.Target==null && actor.NextCheck==25,"kept tracking through cover");

            // A section cooldown can end a rifleman's grenade opportunity
            // while the vehicle is still in plain view.
            var patrol=new Skirmish(flat);
            var rifle=patrol.StageCheck(1,Role.Line,at).Leader;
            var tank=patrol.StageCheck(-1,Role.Tank,at+Vector2.right*16).Leader;
            CheckStage.Silence(rifle);
            CheckStage.Silence(tank);
            rifle.Acquire(tank,0);
            rifle.NextThrow=rifle.NextCheck=0;
            rifle.Team.NextAreaEvent=2;
            patrol.Tick();
            Check(rifle.Target==null && rifle.Seen?.Key==tank.Key && rifle.ArmorAlert(patrol.Ticks),
                "losing a grenade opportunity also lost the vehicle report");
            rifle.NextCheck=0;
            patrol.Tick();
            Check(rifle.Target==tank,"did not reacquire armor after the section cooldown");

            var close=new Skirmish(flat);
            var friends=close.StageCheck(1,Role.Line,at);
            var guests=close.StageCheck(-1,Role.Line,at+Vector2.right);
            friends.Leader.Position=at;
            guests.Leader.Position=at+Vector2.right;
            guests.People[1].Position=friends.People[1].Position=at+Vector2.up;
            close.StageShot(friends.Leader,guests.Leader);
            Check(guests.People[1].Strain>0 && friends.People[1].Strain==0,
                "a nearby teammate reacted to friendly fire as a hostile contact");
        }

        static void SightOverCover(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var a=new Section(0,1,Role.Line,"Near",at,-1,map,0).Leader;
            var b=new Section(0,-1,Role.Line,"Far",at,-1,map,160).Leader;
            a.Position=a.Previous=at;
            b.Position=b.Previous=at+Vector2.right*40;
            a.Facing=Vector2.right;
            b.Facing=Vector2.left;
            void Sight(bool visible,string why)
            {
                Check(new Look(a,100).Sees(map,b)==visible,why+" looking out");
                Check(new Look(b,100,true).Sees(map,a)==visible,why+" looking in");
            }
            a.Stance=Stance.Prone;
            Sight(true,"prone on flat ground");
            var lip=at+Vector2.right*4;
            map.Fence(Works.Sandbags,lip-Vector2.up*5,lip+Vector2.up*5);
            Sight(false,"prone behind sandbags");
            a.Stance=Stance.Stand;
            Sight(true,"standing behind sandbags");
            a.Stance=Stance.Prone;
            a.Change=new(Stance.Stand) { To=Stance.Prone, Since=100 };
            Sight(true,"just starting to go down");
            a.Change.Since-=Posture.ChangeTicks(Stance.Stand,Stance.Prone);
            Sight(false,"settled behind sandbags again");
            a.Change=default;
            a.Position=a.Previous=lip-Vector2.right*.8f;
            a.Stance=Stance.Crouch;
            Sight(true,"rifle at its sandbag rest");

            a.Position=a.Previous=at+Vector2.up*24;
            b.Position=b.Previous=a.Position+Vector2.right*40;
            for (int i=-6;i<6;i++) map.Excavate(a.Position+Vector2.up*i,a.Position+Vector2.up*(i+1),1);
            a.InTrench=true;
            a.SetVigil(Vigil.Resting,1);
            Sight(false,"resting below the trench bank");
            a.SetVigil(Vigil.Watching,2);
            Sight(true,"watching over the bank");
        }

        static void SightBoundary(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var observer=new Section(0,1,Role.Line,"Observer",at,-1,map,0).Leader;
            var subject=new Section(0,-1,Role.Line,"Subject",at,-1,map,160).Leader;
            observer.Position=at;
            observer.Facing=Vector2.up;
            subject.Position=at+Vector2.up*(observer.Sight*.9f);
            subject.Stance=Stance.Crouch;
            Check(!new Look(observer,100).Sees(map,subject) && !new Look(observer,100,true).Sees(map,subject),
                "the camera or the soldier resolved a crouching man near the standing limit");
            subject.Position=at+Vector2.up*(observer.Sight-1);
            subject.Stance=Stance.Stand;
            Check(new Look(observer,100).Sees(map,subject),"standing contact at the sight boundary");
            var delta=subject.Position-at;
            subject.Velocity=Vector2.up*3;
            // Six observers, because the quickest finds either of them at once.
            int Search()
            {
                int sum=0;
                foreach (var eye in observer.Team.People) sum+=Laws.SearchTicks(eye,subject,delta,100);
                return sum;
            }
            int radial=Search();
            subject.Velocity=Vector2.right*3;
            Check(Search()<radial,"a crossing target gave no motion cue");
            subject.Velocity=default;
            observer.See(new Sighting(subject.Key,100,"Observer",subject.Position,Vector2.down,Role.Line));
            subject.Position+=Vector2.up*2;
            Check(new Look(observer,101).Sees(map,subject) && !new Look(observer,101,true).Sees(map,subject),
                "lost a known contact or gave new contacts the retention margin");
            subject.SightAt(0).Witness=observer;
            Check(new Look(observer,101,true).Sees(map,subject) &&
                !new Look(observer,100+Person.ContactMemory).Sees(map,subject),"personal memory never expired");
            map.BlockSite((observer.Position+subject.Position)*.5f,4,8);
            Check(!new Look(observer,102).Sees(map,subject) && !new Look(observer,102,true).Sees(map,subject),
                "retained a live contact through a wall");

            // A later squad looking from the flank must not evict the first pair's wall.
            int wall=Person.SightBlocker(observer,subject).Cell;
            var flank=new Section(1,1,Role.Line,"Flank",subject.Position+Vector2.right*20,-1,map,128).Leader;
            Check(new Look(flank,102,true).Sees(map,subject) && wall!=0 &&
                Person.SightBlocker(subject,observer).Cell==wall,"a clear flank displaced another pair's cover");

            // A hidden service blocks combat immediately. Its shadow only joins
            // the presentation survey after the site report arrives.
            var site=new Site { Side=-1, Type=Works.ForwardBase, Position=at+Vector2.up*20, Yaw=17 };
            var point=at+Vector2.up*40;
            var look=new Look(observer,103,true);
            var hidden=new Battlefield.SurveyMask(map);
            var rival=new Force(-1,map.Opposite,"Rival",0);
            rival.Sites.Add(site);
            var forces=new[]{rival};
            map.BlockRect(site.Position,site.Yaw,site.Plan.Width,site.Plan.Depth,footprint:true);
            map.AddService(site,rival.Faction);
            int traces=map.SightTraces,revision=map.SightRevision;
            hidden.Refresh(forces,1);
            Check(look.Sees(map,point,subject.Team.Stats.Eye,survey:hidden),"unreported base cast a sight shadow");
            site.Seen=true;
            hidden.Refresh(forces,1);
            Check(!look.Sees(map,point,subject.Team.Stats.Eye,survey:hidden) &&
                map.SightTraces==traces && map.SightRevision==revision && subject.SightAt(0).Witness==observer,
                "reported base stayed transparent or the survey changed live sight");
            Check(!look.Sees(map,point,subject.Team.Stats.Eye),"survey removed a combat obstruction");

            var bags=new Assignment { Type=Works.Sandbags, Side=-1, Laid=4 };
            bags.Path.Add(at);
            bags.Path.Add(at+Vector2.right*8);
            rival.AddWork(bags);
            hidden.Refresh(forces,1);
            map.BlockLine(Works.Sandbags,at,at+Vector2.right*bags.Laid);
            var near=at+Vector2.right-Vector2.up;
            var far=near+Vector2.up*2;
            Check(map.ClearSight(near,.5f,far,.5f,survey:hidden) && !map.ClearSight(near,.5f,far,.5f) &&
                !hidden.Unpublished(at+Vector2.right*6),"a private wall cast a shadow or lost physical cover");
            rival.Works.Remove(bags);
            Check(hidden.Refresh(forces,1) && !map.ClearSight(far,.5f,near,.5f,survey:hidden),
                "published part of a cancelled wall stayed hidden");
        }

        static void SupportRoles(Vale flat,Vector2 at)
        {
            var encounter=new Skirmish(flat);
            var specialist=encounter.StageCheck(-1,Role.AntiArmor,at).People[0];
            // The riflemen can disable the open crew before the specialist has a shot.
            foreach (var other in specialist.Team.People)
                if (other!=specialist) CheckStage.Silence(other);
            // Its gun could pin him before he finishes kneeling.
            CheckStage.Silence(encounter.StageCheck(1,Role.Warden,at-Vector2.right*17).Leader);
            bool responded=false;
            for (int i=0;i<80 && !responded;i++)
            {
                encounter.Tick();
                foreach (var shot in encounter.Shots)
                    if (shot.Side<0 && shot.Weapon==Weapon.Launcher && shot.Shooter==specialist.Key &&
                        shot.Slot==specialist.Slot) responded=true;
            }
            Check(responded,"rival specialist did not respond to the vehicle");

            var game=new Skirmish(flat);
            var team=game.StageCheck(-1,Role.Mortar,at);
            game.AdvanceTicks(Skirmish.LayTicks+20);
            Check(team.Mission==null,"automatic mission without a report");
            var point=at+Vector2.up*190;
            // The scout keeps the squad in view. A target nobody reports any more is not worth the rounds.
            void Watched()
            {
                if (game.Ticks%Production.TicksPerSecond==0)
                    game.ResidentDesk.Receive(new Sighting(9001,game.Ticks,"Scout",point,Vector2.down,Role.Line),game.Ticks);
                game.Tick();
            }
            for (int i=0;i<300 && team.Mission==null;i++) Watched();
            Check(team.Mission is { Ordered:false } && team.Mission.Target==point,"rival ignored a valid team report");
            for (int i=0;i<600 && game.Shells.Count==0;i++) Watched();
            var group=game.ResidentDesk.Units[team.Id];
            Check(game.Shells.Count>0 && group.OnMission && !group.Pending,
                $"automatic mission interrupted: {group.Task} {group.Feedback}, active={group.OnMission}, setup={team.LaidAt}, at {team.Position}");

            var gunner=Array.Find(team.People,p=>p.Mobile);
            Emplacement Tube() => game.AllEmplacements.Find(e=>e.Position==team.Baseplate);
            int fired=Tube().Fired;
            Check(Tube().Laid && fired==game.Shells[0].Tick+Person.FireGestureTicks &&
                !new Motion(gunner,1,game.Ticks).Firing,"tube launch fired a rifle or lost recoil");

            var observer=game.StageCheck(1,Role.Line,gunner.Position+Vector2.up*10).Leader;
            observer.Facing=Vector2.down;
            observer.Position=gunner.Position+Vector2.up*(observer.Sight*.85f);
            gunner.Stance=Stance.Crouch;
            gunner.Velocity=Vector2.zero;
            Check(new Look(observer,fired+39).Sees(game.Map,gunner) && !new Look(observer,fired+40).Sees(game.Map,gunner),
                "mortar report failed to expose the gunner briefly");
            observer.Position=observer.Previous=gunner.Position+Vector2.up*10;
            observer.Team.People.HoldShots();
            team.People.HoldShots(gunner);
            team.DirectFire(game.Ticks,new Sighting(observer,game.Ticks,gunner.ReportName));
            int search=Search(gunner,observer,game.Ticks);
            for (int i=0;i<search+24 && gunner.FireUntil==0;i++) game.Tick();
            Check(new Motion(gunner,1,game.Ticks).Firing && Tube().Fired==fired && game.Shells.Count==1,
                "direct fire triggered another tube kick or lost the rifle gesture");
            gunner.Health=Condition.Unable;
            game.Tick();
            Check(Tube().Fired==fired,"switching gunners changed the tube launch time");
        }

        static void MortarReports(Skirmish game,Section crew,Section spare)
        {
            var reports=game.Headquarters.Contacts;
            var cluster=new Vector2(150,240);
            var first=new Vector2(2*crew.Baseplate.x-cluster.x,cluster.y);
            var corner=cluster-Vector2.one*.25f;
            void Report(int key,Vector2 at,int age=0,Role role=Role.Line) =>
                reports[key]=new Sighting(key,game.Ticks-age,"Scout",at,Vector2.down,role);
            void Expect(Vector2 at,string reason) =>
                Check(game.MortarTarget(crew,out var target) && target==at,$"mortar reports: {reason}, got {target}, expected {at}");
            var truck=new Section(0,-1,Role.Hauler,"Truck",first,-1,game.Map,9010).Leader;
            reports[truck.Key]=new Sighting(truck,game.Ticks,"Listener",first);
            Check(!game.MortarTarget(crew,out _),"a mortar took an engine sound as a firing point");
            reports[truck.Key]=new Sighting(truck,game.Ticks,"Lookout");
            Expect(first,"missed the same truck once seen");
            reports.Remove(truck.Key);
            Report(9010,first);
            Report(9011,cluster);
            Report(9012,cluster-Vector2.right*15);
            Report(9013,cluster,role:Role.Medic);
            Report(9014,cluster,role:Role.Tank);
            Expect(first,"tie order, exclusions or exact 15 m boundary changed");
            Report(9012,corner,399);
            Expect(cluster,"missed a neighbor across both cell boundaries");
            spare.PendingAssignment=cluster;
            Expect(first,"duplicate automatic assignment");
            spare.PendingAssignment=null;
            var original=spare.Leader.Position;
            spare.Leader.Position=cluster;
            Expect(first,"danger-close group acquired");
            spare.Leader.Position=original;
            Report(9012,corner,400);
            Expect(cluster,"a report abruptly stopped supporting its neighbor at 20 seconds");
            Report(9012,corner,401);
            Expect(cluster,"a report abruptly stopped supporting its neighbor after 20 seconds");
            int age=401;
            while (reports[9012].Located(game.Ticks)) Report(9012,corner,++age);
            Expect(first,"expired report kept boosting a cell");
            var near=crew.Baseplate+Vector2.up*(crew.Stats.RangeFor(crew.Equipment).max-21);
            Report(9011,near,1);
            Report(9012,near+Vector2.up*2);
            Expect(near,"an out-of-range neighbor stopped supporting an in-range aim point");
            for (int key=9010;key<=9014;key++) reports.Remove(key);
        }

        static void MortarCrews(Vale flat)
        {
            // The whole crew rests together. Laying the tube here would replace
            // the march with three short walks to its firing stations.
            var march=new Skirmish(flat);
            var startPoint=new Vector2(145,155);
            var goal=startPoint+Vector2.right*65;
            var tired=march.StageCheck(1,Role.Mortar,startPoint);
            march.Tick();
            Check(march.Move(march.Groups[tired.Id],goal,arrival:Vector2.right),"mortar march refused");
            for (int i=0;i<300 && tired.Position.x<startPoint.x+12;i++) march.Tick();
            Check(tired.Leader.Walking && tired.LaidAt<0,"crew never stepped off");
            foreach (var man in tired.People) man.Fatigue=.96f;
            march.AdvanceTicks(40);
            Check(tired.Leader.Duty==Duty.Resting && tired.MembersInTransit && tired.LaidAt<0 &&
                (tired.Leader.Goal-goal).sqrMagnitude<1,"resting crew lost its destination");
            // Recover from .96 to .50 before timing the rest of the walk and setup.
            Check(march.Wait(()=>tired.People.All(p=>p.Health==Condition.Fit),180),"exhausted mortar crew never recovered");
            for (int i=0;i<1200+Skirmish.LayTicks && (tired.LaidAt<0 || march.Ticks<tired.LaidAt);i++) march.Tick();
            Check(tired.LaidAt>=0 && march.Ticks>=tired.LaidAt && (tired.Baseplate-goal).sqrMagnitude<4,
                "resting crew failed to set up at the ordered place");
            Check(tired.Lay==Vector2.right && tired.Leader.Goal==goal &&
                (tired.Position-goal).sqrMagnitude<.25f,"first setup moved the gunner off his post");

            // A blocked tube position must fall back to the unobstructed side.
            var corner=march.StageCheck(1,Role.Mortar,startPoint+Vector2.up*20);
            corner.Heading=Vector2.left;
            corner.ArrivalOrder=corner.LastOrder;
            corner.Leader.Facing=Vector2.right;
            var blocked=corner.Position+new Vector2(-.8f,.5f);
            var cell=new Vector2(Mathf.FloorToInt(blocked.x)+.5f,Mathf.FloorToInt(blocked.y)+.5f);
            march.Map.Routes.Block(cell,.3f,Travel.Foot);
            march.Tick();
            Check(corner.LaidAt>0 && march.Map.Routes.Free(corner.Baseplate,Travel.Foot) &&
                (corner.Baseplate-blocked).sqrMagnitude>1,"first setup placed the tube inside an obstacle");

            var trench=flat.Encounter(versus:true);
            var bay=flat.Size.Center;
            trench.Map.Dig(bay-Vector2.up*16,bay+Vector2.up*16,side:1);
            var (team,unit)=trench.Stage(1,Role.Mortar,bay-Vector2.right*26);
            var selection=new System.Collections.Generic.List<Group>{unit};
            var posts=new System.Collections.Generic.List<Vector2>();
            trench.Tick();
            Check(trench.PlanOccupation(selection,bay,posts)==team.People.Length &&
                trench.OccupyTrench(selection,posts,false),"mortar trench order refused");
            Check(trench.Wait(()=>team.People.All(p=>p.AtTrench) && team.LaidAt>=0 && trench.Ticks>=team.LaidAt,60) &&
                TrenchWalk.OnFloor(trench.Map,team.Position,team.Baseplate),"mortar setup lost its trench posts");
            var plate=team.Baseplate;
            int stock=team.AvailableRounds;
            Check(trench.FireMission(unit,bay+Vector2.Perpendicular(team.Lay)*300)==null &&
                trench.Wait(()=>team.AvailableRounds<stock,60) && team.Baseplate==plate &&
                team.People.All(p=>p.InTrench && posts.Contains(p.Position)),"traverse pulled the crew out of the trench");
            Check(trench.Move(unit,bay-Vector2.right*26) && trench.Wait(()=>team.LaidAt<0,10) &&
                trench.Wait(()=>team.LaidAt>=0 && team.People.All(p=>!p.InTrench),60),"mortar never packed and moved on");

            // Use the tube whose minimum reaches beyond the friendly safety circle.
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Faction.China));
            // The oldest report below must have been observed after the match began.
            game.AdvanceTicks(400);
            Section Ready(int side,Vector2 at)
            {
                var crew=game.StageCheck(side,Role.Mortar,at);
                crew.Baseplate=at;
                crew.LaidAt=0;
                crew.Lay=Vector2.up*side;
                return crew;
            }
            void Report(int side,int key,Vector2 at,int age=0) =>
                game.Desk(side).Receive(new Sighting(key,game.Ticks-age,"Scout",at,Vector2.down,Role.Line),game.Ticks);

            var start=new Vector2(80.5f,50.5f);
            var first=Ready(1,start);
            var second=Ready(1,start-Vector2.up*20);
            var third=Ready(1,start+new Vector2(12,-20));
            var rival=Ready(-1,flat.Size.Mirror(start));
            // The tightest cluster is below the first tube's minimum range.
            var close=start+Vector2.up*(first.Stats.RangeFor(first.Equipment).min-5);
            var pair=start+Vector2.up*190;
            var single=pair+Vector2.right*60;
            Report(1,9101,close);
            Report(1,9102,close+Vector2.right);
            Report(1,9103,close+Vector2.left);
            Report(1,9104,pair);
            Report(1,9105,pair+Vector2.up,399);
            Report(1,9106,single);
            Report(-1,9101,flat.Size.Mirror(single));
            game.Tick();
            Check(first.PendingAssignment==pair && second.PendingAssignment==close &&
                third.PendingAssignment==single && rival.PendingAssignment==flat.Size.Mirror(single),
                $"mortar reports lost range, tie order, reservations or side isolation: {first.PendingAssignment}, {second.PendingAssignment}, {third.PendingAssignment}, {rival.PendingAssignment}");
            var later=Ready(-1,flat.Size.Mirror(start+Vector2.right*16));
            Report(-1,9101,flat.Size.Mirror(pair));
            game.Tick();
            Check(later.PendingAssignment==flat.Size.Mirror(pair),"the next mortar pass kept a moved report in its old cell");
        }

        static void GunsUnderFire(Vale flat)
        {
            foreach (var role in new[]{Role.Mortar,Role.Badger})
            {
                var game=flat.Encounter(versus:true);
                var at=flat.Size.Center;
                var (crew,group)=game.Stage(1,role,at);
                var target=at+Vector2.right*300;
                var enemy=game.StageCheck(-1,Role.Mortar,target);
                game.AdvanceTicks(40);
                if (crew.LaidAt<0) crew.Baseplate=crew.Position;
                game.Headquarters.Contacts[enemy.Leader.Key]=new Sighting(enemy.Leader,game.Ticks,"Scout");
                Check(game.MortarTarget(crew,out var mark) && mark==enemy.Position,role+" ignored a lone fresh report");
                game.Headquarters.Contacts.Remove(enemy.Leader.Key);
                Vector2 origin;
                void Land(Section source)
                {
                    game.QueueShell(source,new FireMission { Effect=true },source.Position.World(1),
                        origin+Vector2.up*(Skirmish.DangerClose-1),2,true,true);
                    game.AdvanceTicks(2);
                }
                game.Stop(group);
                Check(game.Wait(()=>group.Holding && crew.Holding && !crew.MembersInTransit,15),role+" did not accept Hold");
                origin=crew.Position;
                var post=crew.Baseplate;
                Land(enemy);
                game.AdvanceTicks(crew.Stats.PackTicks+Production.TicksPerSecond);
                Check(crew.Holding && crew.Position==origin && crew.Baseplate==post && crew.Mission==null,
                    $"{role} ignored Hold under fire, moved {(crew.Position-origin).magnitude}");
                Check(game.FireMission(group,target)==null && game.Wait(()=>crew.LaidAt>=0 && crew.Mission!=null,10),
                    role+" never began setting up");
                var mission=crew.Mission;
                origin=crew.Position;
                Land(crew);
                Check(crew.LaidAt>=0,role+" packed after friendly fire");
                game.QueueShell(crew,new FireMission { Effect=true },origin.World(1),target,5,true,true);
                Land(enemy);
                Check(crew.LaidAt>=0,role+" packed with a round still in flight");
                game.AdvanceTicks(3);
                Land(enemy);
                Check(crew.LaidAt<0 && crew.PackUntil==game.Ticks+crew.Stats.PackTicks && crew.Mission==mission,
                    role+" lost the mission or skipped packing under fire");
                game.AdvanceTicks(crew.Stats.PackTicks-1);
                Check(crew.Position==origin && crew.LaidAt<0,role+" left or set up before packing finished");
                Check(game.Wait(()=>crew.LaidAt>=0,90) && (crew.Position-origin).magnitude>25 && crew.Mission==mission &&
                    crew.LaidAt>=game.Ticks+crew.Stats.SetTicks,role+" failed to set up again with the same mission");
                int stock=crew.AvailableRounds;
                Check(game.Wait(()=>crew.AvailableRounds<stock,60),role+" did not resume fire");
            }
        }

        static void SupportOrders(Vale flat)
        {
            var game=new Skirmish(flat);
            var at=new Vector2(80.5f,50.5f);
            var point=at+Vector2.up*214;
            var a=game.StageCheck(1,Role.Mortar,at);
            var b=game.StageCheck(1,Role.Mortar,at+Vector2.right*8);
            game.AdvanceTicks(Skirmish.LayTicks-10);
            MortarReports(game,a,b);
            game.Headquarters.Receive(new Sighting(9001,game.Ticks,"Test",point,Vector2.down,Role.Line),game.Ticks);
            game.AdvanceTicks(150);
            Check((a.Mission!=null) != (b.Mission!=null),"one automatic report must get one assignment");
            var assigned=a.Mission!=null?a:b;
            var spare=assigned==a?b:a;
            var group=game.Groups[spare.Id];
            spare.Reserve=0;
            foreach (var p in spare.People) p.Ammo=0;
            int serial=group.Issued;
            Check(game.FireMission(group,point)!=null && group.Issued==serial && !group.Pending,
                "empty team accepted a job");
            spare.Leader.Ammo=spare.Stats.StoresFor(spare.Equipment);
            Check(game.FireMission(group,point)==null && game.MissionPoint(group)==point,
                "resupplied team could not override automatic assignment");
            game.AdvanceTicks(120);
            Check(spare.Mission is { Ordered:true },"manual assignment lost");
            game.Stop(group);
            game.AdvanceTicks(150);
            Check(!group.Pending && game.MissionPoint(group)==null,"acknowledged hold kept an old job");
            Check(game.FireMission(group,point)==null,"new job refused after hold");
            game.Stop(group);
            game.AdvanceTicks(150);
            Check(!group.Pending && game.MissionPoint(group)==null,"late reply revived a cancelled job");
            game.Headquarters.Receive(new Sighting(9002,game.Ticks,"Test",point+Vector2.right*60,Vector2.down,Role.Line),game.Ticks);
            game.AdvanceTicks(160);
            Check(spare.Holding && spare.Mission==null && !spare.PendingAssignment.HasValue,
                "automatic assignment bypassed hold");
            int held=spare.LastOrder;
            spare.DirectFire(game.Ticks,hold:true);
            Check(game.FireMission(group,point)==null,"held team refused a new assignment");
            foreach (var p in spare.People) p.Ammo=0;
            game.AdvanceTicks(160);
            Check(group.Holding && spare.Holding && spare.HoldFire && game.MissionPoint(group)==null &&
                group.Acknowledged==group.Issued && spare.LastOrder==held &&
                Array.TrueForAll(spare.People,p=>!p.Mobile || p.HoldingStation),
                "failed replacement lost the previous hold");
            spare.Leader.Ammo=spare.Stats.StoresFor(spare.Equipment);
            var replacement=point+Vector2.right*40;
            Check(game.FireMission(group,point)==null && game.FireMission(group,replacement)==null,
                "could not replace pending order");
            game.AdvanceTicks(160);
            Check(!group.Pending && !spare.Holding && !spare.HoldFire && spare.Mission?.Target==replacement,
                "accepted replacement lost to an earlier hold or reply");

            // The laid tube is already pointing at the old target and due to fire.
            spare.DirectFire(game.Ticks,hold:true);
            var prior=spare.Mission;
            prior.Offset=Vector2.zero;
            prior.Spotting=-1;
            prior.Effect=true;
            prior.Rounds=3;
            spare.Lay=(prior.Target-spare.Baseplate).normalized;
            spare.NextMortar=game.Ticks;
            spare.Leader.Ammo=spare.Stats.StoresFor(spare.Equipment);
            Check(game.FireMission(group,point)==null && spare.HoldFire,"dispatch released a held salvo");
            spare.DirectFire(game.Ticks);
            game.AdvanceTicks(1);
            Check(spare.Mission==prior && prior.Rounds==3,"old salvo fired during delivery");
            spare.DirectFire(game.Ticks,hold:true);
            game.AdvanceTicks(120);
            Check(spare.Mission?.Target==point && spare.HoldFire && prior.Rounds==3,
                "mission delivery overrode a newer hold or discharged at the old point");
        }

        static void GroundPatrol()
        {
            var game=CheckTerrain.Flat().Duel(seed:17);
            var (team,unit)=game.Stage(1,Role.Drone,new Vector2(211,211));
            var watch=team.Position+Vector2.right*90;
            Check(game.Move(unit,team.Position+Vector2.up*70) &&
                game.Wait(()=>unit.FlightState==DroneState.Grounded && team.Leader.Velocity.sqrMagnitude>1,30),"no marching drone crew");
            var order=new BattleOrder(Request.Patrol,unit){Point=watch,Ticket=unit.Issued};
            var refused=order;
            refused.Point=new Vector2(-1,211);
            Check(!refused.Apply(game).Ok && unit.Issued==order.Ticket,"an unreachable patrol stopped the crew");
            var result=order.Apply(game);
            Check(result.Ok && game.Wait(()=>unit.Scouting && team.DroneTask==Patrol.Orbit && team.PatrolCenter==watch &&
                team.DronePoint==game.PatrolPoint(team),30),
                "one patrol order did not stop, launch and fly: "+result.Error);

            Check(game.Move(unit,team.Position+Vector2.up*70) &&
                game.Wait(()=>unit.FlightState==DroneState.Recalling,30),"march did not recall the scout");
            var next=team.Position+Vector2.left*60;
            var again=new BattleOrder(Request.Patrol,unit){Point=next,Ticket=unit.Issued};
            Check(again.Apply(game).Ok && team.DroneTask==Patrol.Returning &&
                game.Wait(()=>unit.FlightState==DroneState.Grounded,30) &&
                game.Wait(()=>unit.Scouting && team.DroneTask==Patrol.Orbit && team.PatrolCenter==next &&
                    team.DronePoint==game.PatrolPoint(team),30),"the patrol given during recall did not fly after landing");

            var far=team.Position+Vector2.right*(VehicleLibrary.DroneLink+20);
            Check(new BattleOrder(Request.Patrol,unit){Point=far,Ticket=unit.Issued}.Apply(game).Ok &&
                game.Wait(()=>unit.Scouting && team.DroneTask==Patrol.Orbit && team.PatrolCenter==far,180) &&
                Vector2.Distance(team.Position,far)<=VehicleLibrary.DroneLink,"the crew did not move up for a patrol beyond its radio");
        }

        // A break in the flight does not lose the place it was given. A new order to the crew does.
        static void DroneReturns(Vale flat)
        {
            var game=new Skirmish(flat);
            var pilots=game.StageCheck(1,Role.Drone,new Vector2(211,211));
            var unit=game.Groups[pilots.Id];
            for (int i=0;i<300 && !unit.Scouting;i++) game.Tick();
            var place=pilots.Position+Vector2.right*90;
            game.Desk(1).Receive(new Sighting(9001,game.Ticks,"Scout",place,Vector2.left,Role.Tank),game.Ticks);
            Check(game.SetPatrol(unit,place,true)==null,"drone patrol refused");
            game.AdvanceSeconds(15);
            Check(pilots.DroneTask==Patrol.Hover && pilots.PatrolCenter==place && pilots.DronePoint==place,
                "Player hover moved off the ordered tank mark");
            pilots.Drone.DroneTask=Patrol.Returning;
            for (int i=0;i<900 && pilots.Flight>0;i++) game.Tick();
            Check(pilots.Flight==0,"drone did not land");
            for (int i=0;i<900 && pilots.DronePoint!=place;i++) game.Tick();
            Check(pilots.DroneTask==Patrol.Hover && pilots.DronePoint==place,"drone forgot its place after landing");
            Check(game.Move(unit,pilots.Position+Vector2.up*12),"drone crew refused to move");
            game.AdvanceSeconds(60);
            Check(unit.Scouting && pilots.DroneTask==Patrol.Local,"drone kept an old place after a new order");
        }

        static void DronePosts(Vale flat)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var house=new Structure(game.Structures.Count,"PostOffice",null,new Vector2(210,211),31,5,map.Routes,map.Yard);
            map.Structures.Add(house);
            // Fill the lower watches first so the survey crew gets a terrace post.
            var watch=game.StageCheck(1,Role.Line,house.Center+Vector2.left*25).People;
            SeatCrew(map,house,watch[0],watch[1]);
            Launch(house);
            var center=house.Center+Vector2.right*60;
            game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=center,End=center });
            Launch(map.Structures[^1]);

            var patrol=new Skirmish(flat);
            var pilots=patrol.StageCheck(1,Role.Drone,new Vector2(211,211));
            var unit=patrol.Groups[pilots.Id];
            for (int i=0;i<300 && !unit.Scouting;i++) patrol.Tick();
            var desk=patrol.Desk(1);
            var tank=patrol.StageCheck(-1,Role.Tank,pilots.Position+Vector2.right*95).Leader;
            tank.Team.HoldFire=true;
            var watchPoint=tank.Position-Vector2.right*VehicleLibrary.DroneOrbit;
            var road=pilots.Position+Vector2.up*90;
            patrol.EnableDuel();
            var report=new Sighting(tank,patrol.Ticks,"Scout");
            desk.Receive(report,patrol.Ticks);
            Review(Patrol.Hover,watchPoint);
            desk.Contacts.Remove(report.Key);
            desk.Receive(new Sighting(9002,patrol.Ticks,"Scout",road,Vector2.down,Role.Line),patrol.Ticks);
            Review(Patrol.Orbit,road);
            desk.Receive(report,patrol.Ticks);
            Review(Patrol.Hover,watchPoint);
            Check(patrol.Wait(()=>pilots.DronePoint==watchPoint,10) &&
                patrol.PatrolError(unit,watchPoint,planned:true)==null && patrol.DroneSees(pilots,tank),
                "Scout failed to reach the near-side hover and see the tank over a live link");
            Check(patrol.Wait(()=>pilots.DroneTask==Patrol.Orbit && pilots.DronePoint!=watchPoint,2) &&
                patrol.DroneSees(pilots,tank),"The scout parked after its first look or lost what it was watching");
            GroundPatrol();
            DroneReturns(flat);

            void Review(Patrol task,Vector2 point)
            {
                patrol.ScoutAhead(patrol.CompanyAI,pilots,unit);
                Check(pilots.DroneTask==task && pilots.PatrolCenter==point,
                    $"Drone patrol expected {task} at {point}, got {pilots.DroneTask} at {pilots.PatrolCenter}");
            }

            void Launch(Structure post)
            {
                var team=game.StageCheck(1,Role.Drone,post.Door);
                var group=game.Groups[team.Id];
                Check(game.Garrison(group,post),"drone crew refused "+post.Model);
                // One after the other up the stairs, and a while to get it into the air.
                float furthest=Vector2.Distance(post.Door,post.Doorway)+Enumerable.Range(0,post.Holders.Length).Max(i=>post.Far(0,post.Mark(i)));
                int ticks=200+team.People.Sum(p=>BuildingChecks.WalkTicks(p,furthest));
                for (int i=0;i<ticks && (group.FlightState!=DroneState.Launching || team.Garrison!=post);i++) game.Tick();
                Check(group.FlightState==DroneState.Launching && team.Garrison==post &&
                    Array.Exists(team.People,p=>p.AtPost && p.Position==team.Drone.PreviousDronePoint &&
                        (post!=house || post.IsRoof(p.Post))) &&
                    game.DronePose(group,1,out var pose) && pose.y>map.Natural(post.Center)+post.Floor+
                    (post==house ? house.RoofLevel : 0),"drone did not lift off the occupied "+post.Model);
                foreach (var p in team.People)
                    if (post!=house || post.IsRoof(p.Post)) p.DiveUntil=game.Ticks+1;
                Check(!team.CanScout(game.Ticks),"a covered or indoor operator launched a drone");
            }
        }

        static void SupportSafety(Vale flat)
        {
            var game=new Skirmish(flat);
            var at=new Vector2(80.5f,50.5f);
            var point=at+Vector2.up*214;
            var crew=game.StageCheck(1,Role.Mortar,at);
            var drone=game.StageCheck(1,Role.Drone,at+Vector2.right*20);
            game.AdvanceTicks(Skirmish.LayTicks);
            var group=game.Groups[drone.Id];
            Check(group.Scouting,"idle operators did not start scouting");
            drone.Leader.Strain=1;
            game.AdvanceTicks(1);
            Check(group.Scouting,"one operator could not keep scouting");
            foreach (var p in drone.People) p.Strain=1;
            game.AdvanceTicks(1);
            Check(!group.Scouting,"scouting continued with every operator pinned");
            foreach (var p in drone.People) p.Strain=0;
            // Recover from the forced rest, then allow the normal launch animation.
            int rested=game.Ticks;
            foreach (var p in drone.People) rested=Mathf.Max(rested,p.RestUntil);
            game.AdvanceTicks(rested-game.Ticks+Mathf.CeilToInt(VehicleLibrary.DroneClimbSeconds*Production.TicksPerSecond)+2);
            Check(group.Scouting,$"recovered operators did not resume scouting: {drone.Leader.Duty}, flight {drone.Flight}");

            var desk=game.Headquarters;
            int stock=crew.AvailableRounds;
            desk.Receive(new Sighting(9101,game.Ticks,"Scout",point,Vector2.down,Role.Medic),game.Ticks);
            desk.Receive(new Sighting(9102,game.Ticks,"Scout",point,Vector2.down,Role.Ambulance),game.Ticks);
            game.AdvanceTicks(150);
            Check(crew.Mission==null && !crew.PendingAssignment.HasValue && crew.AvailableRounds==stock,
                "medical reports alone triggered automatic support");
        }

        static int Search(Person eye,Person target,int tick=0) =>
            Laws.SearchTicks(eye,target,target.Aperture-eye.Aperture,tick);

        static void SuppressionVolunteers(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var members=game.StageCheck(1,Role.Line,at).People;
            var contact=game.StageCheck(-1,Role.Line,at+Vector2.right*18).Leader;
            var steady=Array.Find(members,p=>p.Temper==Disposition.Steady);
            var resolute=Array.Find(members,p=>p.Temper==Disposition.Resolute);
            var pressured=Array.Find(members,p=>p!=steady && p!=resolute);
            pressured.Suppress(contact.Position,1,0);
            steady.Experience=resolute.Experience;
            steady.Acquire(contact,0);
            resolute.Acquire(contact,0);
            int search=Mathf.Max(Search(steady,contact),
                Search(resolute,contact));
            int ready=search+50;
            Check(steady.Ready(ready) && resolute.Ready(ready),"volunteers still searching");
            Check(!steady.ShouldSuppress(contact,ready) && resolute.ShouldSuppress(contact,ready),
                "equally ready volunteers ignored composure");
            resolute.Velocity=Vector2.up;
            Check(steady.ShouldSuppress(contact,ready),"moving volunteer prevented covering fire");
            resolute.Velocity=Vector2.zero;
            contact.Ducked=true;
            Check(!resolute.ReadyToFire(ready),"volunteer fired at a hidden target");
            contact.Ducked=false;
            resolute.LastSuppression=search;
            Check(steady.ShouldSuppress(contact,ready) && !resolute.ShouldSuppress(contact,ready),
                "recent volunteer never handed over");
            resolute.Fatigue=1;
            resolute.Health=Condition.Exhausted;
            Check(steady.ShouldSuppress(contact,search+160) && !resolute.ShouldSuppress(contact,search+160),
                "exhausted volunteer blocked a handover");
            pressured.Wound(true,search+161);
            Check(!pressured.Pinned && !new PersonReport(pressured,search+161).Pinned,
                "incapacitated member still counted as pinned");
        }

        static void SuppressiveFire(Vale flat,Vector2 at)
        {
            foreach (int gap in new[]{5,10,20,50,100})
            {
                (float chance,float strain,Shot shot) Fire(bool volunteer)
                {
                    var game=flat.Duel();
                    var gun=game.StageCheck(1,Role.Guard,at).Leader;
                    var target=game.StageCheck(-1,Role.Line,at+Vector2.right*gap).Leader;
                    foreach (var p in game.People)
                        if (p!=gun && p!=target) p.Put(p.Position+Vector2.up*20);
                    gun.Put(at);
                    target.Put(at+Vector2.right*gap);
                    game.IndexPeople();
                    if (volunteer) gun.Team.People[1].Suppress(target.Position,1,game.Ticks);
                    Check(new Look(gun,game.Ticks).Sees(game.Map,target) && gun.ShouldSuppress(target,game.Ticks)==volunteer,
                        "wrong volunteer or no visible target");
                    var pattern=game.ShotPattern(gun,target,gap,Weapon.Machinegun,0,default);
                    var shot=game.StageShot(gun,target);
                    Check(gun.SuppressiveBurst==volunteer && shot.Weapon==Weapon.Machinegun,"lost the volunteer's burst");
                    return (pattern.Chance,target.Strain,shot);
                }
                var normal=Fire(false);
                var cover=Fire(true);
                Check(cover.chance>=normal.chance && cover.shot.Impact==normal.shot.Impact &&
                    cover.shot.Hit==normal.shot.Hit && cover.strain>=normal.strain,
                    $"covering fire lost aim or pressure at {gap} m");
            }

            void Automatic(int side,Role role)
            {
                var match=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                // Mirror both ends of the lane. Reversing the shot alone clamps the
                // target to the map edge and puts some members inside grenade range.
                var origin=side>0 ? at : flat.Size.Mirror(at);
                var team=match.StageCheck(side,role,origin);
                var contact=match.StageCheck(-side,Role.Line,origin+Vector2.right*side*42);
                var pressured=team.Leader;
                Check(Mathf.Approximately(Vector2.Distance(pressured.Position,contact.Position),42),
                    $"{role} suppression lane moved from {origin} to {pressured.Position} against {contact.Position}");
                contact.DirectFire(match.Ticks,hold:true);
                pressured.Suppress(contact.Position,1,match.Ticks);
                bool automatic=false, normal=false, resumed=false, reported=false;
                // The volunteer's final round can fall just after the leader collected his report.
                for (int t=0;t<160+3*Production.TicksPerSecond;t++)
                {
                    match.Tick();
                    if (side>0)
                        foreach (var report in match.Groups[team.Id].People)
                            reported|=report.LastSuppression>=0 && report.LastSuppression<=report.At && !report.Suppressing;
                    int supporting=0;
                    foreach (var p in team.People)
                    {
                        if (p.Suppressing(match.Ticks))
                        {
                            ++supporting;
                            Check(p.PersonalFeed.Mode==FireMode.Suppress,"volunteer fired at ordinary cadence");
                            automatic|=FieldHud.Status(new PersonReport(p,match.Ticks))=="Covering";
                        }
                        else if (p.FireUntil==match.Ticks+Person.FireGestureTicks)
                        {
                            if (pressured.Strain>0) normal=true;
                            else resumed=true;
                        }
                    }
                    Check(supporting<=1 && !team.SuppressionOrdered,"automatic response took over the squad");
                    // Let a burst already in progress finish as strain subsides.
                    Check(pressured.Mobile,$"{role} lost the pressured leader at tick {match.Ticks}");
                    if (pressured.Strain==0) Check(supporting==0,
                        $"{role} automatic suppression continued after recovery at tick {match.Ticks}");
                }
                if (side>0) Check(reported,"completed suppression missing from the delayed roll call");
                Check(automatic && normal && resumed,$"{role} automatic {automatic}, ordinary fire {normal}, resumed {resumed}, enemies left {Array.FindAll(contact.People,p=>p.Mobile).Length}");
            }
            Automatic(1,Role.Line);
            Automatic(-1,Role.Guard);

            // Whether four seconds pin anybody is luck. What each round does to those it passes is not, nor is how many go out
            // and how wide they are spread.
            const int span=80;
            int pins=0, fired=0, owed=0, near=0, sent=0;
            float close=0, chance=0;
            for (int seed=1;seed<=32;seed++) if (Ordered(seed)) ++pins;
            Check(pins>0,"suppression pinned nobody in 32 matches");
            Check(fired>=owed,$"the squads fired {fired} rounds in four seconds, their clocks give at least {owed}");
            // The men stand close together, so a round meant for one often passes another nearer.
            Check(near>=close-3*Mathf.Sqrt(chance),
                $"{near} of {sent} suppressing rounds went within {Laws.PassRadius} m of a contact, their spread gives {close:F1}");

            bool Ordered(int seed)
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest),seed);
                var squad=game.StageCheck(1,Role.Line,at);
                var crew=game.StageCheck(1,Role.Guard,at+Vector2.up*120);
                var medic=game.StageCheck(1,Role.Medic,at+Vector2.up*130);
                var selection=new System.Collections.Generic.List<Group> { game.Groups[medic.Id] };
                Check(game.ToggleSuppression(selection)==null &&
                    new BattleOrder(Request.Suppress){Teams=selection}.Apply(game).Error=="Select infantry able to suppress",
                    "medics offered suppressive fire or got no explanation");
                selection.Add(game.Groups[squad.Id]);
                Check(game.SuppressionOrdered(selection)==false && game.ToggleSuppression(selection)==true,
                    "squad did not switch from automatic decisions");
                selection.Add(game.Groups[crew.Id]);
                Check(game.ToggleSuppression(selection)==true && squad.SuppressionOrdered && crew.SuppressionOrdered && !medic.SuppressionOrdered,
                    "mixed selection toggled the wrong teams");

                var contacts=game.StageCheck(-1,Role.Line,at+Vector2.right*14);
                contacts.People.HoldShots();
                // What the law gives each round, with the kick of those before it in the string.
                game.SmallArmsSample+=Spread;
                void Spread(Section target,Laws.Pattern pattern,bool _)
                {
                    float share=1-Mathf.Pow(pattern.MissChance,Mathf.PI*Laws.Square(Laws.PassRadius)/pattern.Area);
                    close+=share;
                    chance+=share*(1-share);
                }
                // Four seconds of suppression against a squad already found.
                foreach (var p in squad.People)
                {
                    var known=contacts.People[p.Slot];
                    p.See(known,game.Ticks);
                    p.Acquire(known,game.Ticks);
                }
                int grenades=squad.Leader.Grenades;
                bool spent=false;
                bool pinned=false;
                var tracked=new int[squad.People.Length];
                var stock=Array.ConvertAll(squad.People,p=>p.Ammo);
                for (int i=0;i<span;i++)
                {
                    var before=Array.ConvertAll(contacts.People,p=>(strain:p.Strain,pinned:p.Pinned,stance:p.Shape(game.Ticks),middle:Middle(p)));
                    game.Tick();
                    spent|=squad.Leader.FireUntil>game.Ticks;
                    foreach (var p in squad.People)
                        if (p.Ammo<stock[p.Slot] && p.Target?.Mobile==true) ++tracked[p.Slot];
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=1) continue;
                        ++sent;
                        if (shot.Shooter==squad.Id) ++fired;
                        // Along its line, wherever it met the ground.
                        var line=(shot.Impact-shot.Muzzle).normalized*100;
                        if (shot.Hit || Array.Exists(before,p=>Laws.MissSquared(shot.Muzzle,line,line.sqrMagnitude,
                            p.middle,out _)<Laws.Square(Laws.PassRadius))) ++near;
                    }
                    foreach (var p in contacts.People)
                    {
                        // What the rounds of this tick give him, and nothing else. Whoever is hit goes down between two of them.
                        if (!p.Mobile) continue;
                        var was=before[p.Slot];
                        var least=Felt(was,p,(a,b)=>Mathf.Min(a,b));
                        var most=Felt(was,p,(a,b)=>Mathf.Max(a,b));
                        Check(p.Strain>=least.strain-.001f && p.Strain<=most.strain+.001f && (p.Pinned ? most.pinned : !least.pinned),
                            $"match {seed}, tick {i}: contact {p.Slot} went from a strain of {was.strain:F3} to {p.Strain:F3}, {(p.Pinned ? "" : "not ")}pinned. The rounds that passed him give {least.strain:F3} to {most.strain:F3}");
                        if (p.Pinned && FieldHud.Status(new PersonReport(p,game.Ticks))=="Pinned") pinned=true;
                    }
                }
                game.SmallArmsSample-=Spread;
                // A hit can end a burst. Only charge the clock while there is a live target.
                foreach (var p in squad.People)
                {
                    if (tracked[p.Slot]==0) continue;
                    var clock=FireClock.For(p.MemberRole==Role.Guard ? FireClass.Squad : FireClass.Rifle,FireMode.Suppress,roll:0);
                    int time=Mathf.Max(0,tracked[p.Slot]-Person.ContactInterval), period=clock.Period(clock.Burst);
                    owed+=clock.Burst*(time/period)+Mathf.Min(clock.Burst,1+time%period*2*(clock.Burst-1)/period);
                }
                Check(spent && squad.Leader.Grenades==grenades,"the leader left the suppression to his squad or threw a grenade");
                Check(game.ToggleSuppression(selection)==false && !squad.SuppressionOrdered && !crew.SuppressionOrdered,
                    "automatic decisions did not resume");
                // Returning to automatic fire leaves the distant guard in range too.
                Check(game.DirectFire(selection,null,true,out int held,out _)==null && held==selection.Count,
                    "mixed selection did not hold fire");
                // Nor may the opening squads nearby keep them down.
                foreach (var other in game.Teams(1)) if (other!=squad && other!=crew) other.DirectFire(game.Ticks,hold:true);
                for (int i=0;i<130;i++)
                {
                    game.Tick();
                    foreach (var shot in game.Shots)
                        Check(shot.Tick!=game.Ticks || shot.Side!=1 || shot.Shooter!=squad.Id && shot.Shooter!=crew.Id,
                            "suppressing team fired after Hold fire");
                }
                foreach (var p in contacts.People) Check(!p.Pinned,"contact stayed pinned after fire stopped");
                return pinned;

                (float strain,bool pinned) Felt((float strain,bool pinned,Stance stance,Vector3 middle) was,Person p,Func<float,float,float> pick)
                {
                    float strain=Laws.RecoverStrain(was.strain,Skirmish.Step);
                    bool held=Laws.HeldDown(strain,was.pinned);
                    var middle=Middle(p);
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=squad.Side) continue;
                        var line=shot.Impact-shot.Muzzle;
                        float Dose(Vector3 at,Stance stance) => Laws.PassStrain(Mathf.Sqrt(Laws.MissSquared(shot.Muzzle,line,
                            Mathf.Max(.0001f,line.sqrMagnitude),at,out _)),held)*Laws.ExposedShare(stance,false);
                        strain=Laws.AddStrain(strain,pick(Dose(was.middle,was.stance),Dose(middle,p.Shape(game.Ticks))),held);
                        held=Laws.HeldDown(strain,held);
                    }
                    return (strain,held);
                }

                // A round is felt by how near it comes to the middle of the body.
                Vector3 Middle(Person p)
                {
                    var middle=p.Position.World(game.Map.Elevation(p.Position)+Skirmish.AimHeight(game.Map,p,game.Ticks,out var stance));
                    return middle+(stance==Stance.Prone ? (p.Facing*.4f).World(.04f) : Vector3.up*.235f);
                }
            }
        }

        static void InfantryBursts(Vale flat,Vector2 at)
        {
            const int trials=16384; // Quarter the sampling error of the 1,024-contact run.
            var game=new Skirmish(flat);
            var other=new Section(0,-1,Role.Line,"Red",at+Vector2.right*5,-1,game.Map,50);
            // The target stays upright for this entire burst. One severe hit or two hits
            // of any kind stop him. Track only the two ways to remain on his feet.
            (double hit,double stopped) Expected(Person actor,Person subject,float gap,Weapon weapon)
            {
                int count=Person.AimedString(actor.Team.Role,actor.MemberRole,gap).Burst;
                int aim=Mathf.Max(actor.AimTicks,actor.MinimumAim);
                float optic=weapon==Weapon.Rifle ? actor.Issue.AimPower : 1;
                float area=ShotPath.BodyArea(subject,subject.Stance,game.Ticks,Vector2.right,false);
                var round=actor.PersonalWeapon.Round;
                var point=Vector3.zero;
                float severe=subject.Issue.Plates && !subject.DirectHitCue(game.Ticks,ref point) ? round.Plated : round.Bare;
                double untouched=1, wounded=0;
                for (int n=0;n<count;n++)
                {
                    float variance=Laws.Variance(weapon,gap,n,aimTicks:aim,optic:optic,area:area);
                    double hit=new Laws.Pattern(variance,area).Chance;
                    wounded=wounded*(1-hit)+untouched*hit*(1-severe);
                    untouched*=1-hit;
                }
                return (1-untouched,1-untouched-wounded);
            }

            int OpeningBurst(Role role,Weapon weapon,float gap,int wait=0)
            {
                var team=new Section(0,1,role,"Blue",at,-1,game.Map,20);
                int touched=0, stopped=0;
                (double hit,double stopped) expected=default;
                // Reset health and the firing clock, but keep drawing from both streams.
                uint aim=team.Leader.DrawState, wounds=other.People[1].DrawState;
                for (int i=0;i<trials;i++)
                {
                    var actor=new Person("Blue",team,at,20,0) { Experience=0, DrawState=aim };
                    var subject=new Person("Red",other,at+Vector2.right*gap,51,1) { DrawState=wounds };
                    if (role==Role.Sniper)
                    {
                        actor.Facing=Vector2.right;
                        for (int tick=0;tick<wait;tick++) { actor.Acquire(subject,tick); actor.ReadyToFire(tick); }
                        Check(actor.AimTicks==wait,"marksman spent part of the aim time turning");
                    }
                    if (i==0) expected=Expected(actor,subject,gap,weapon);
                    do game.StageShot(actor,subject);
                    while (actor.Burst>0 && subject.Mobile);
                    aim=actor.DrawState;
                    wounds=subject.DrawState;
                    if (subject.Injuries>0) touched++;
                    if (!subject.Mobile) stopped++;
                }
                void Compare(int actual,double chance,string outcome) =>
                    Check(Math.Abs(actual-trials*chance)<=3*Math.Sqrt(trials*chance*(1-chance)),
                        $"{role} at {gap} m after {wait} ticks {outcome} {actual}/{trials}, expected {chance:P3}");
                Compare(touched,expected.hit,"hit");
                Compare(stopped,expected.stopped,"stopped");
                return touched;
            }

            int line=OpeningBurst(Role.Line,Weapon.Rifle,48);
            OpeningBurst(Role.Guard,Weapon.Machinegun,5);
            int snap=OpeningBurst(Role.Sniper,Weapon.Marksman,80);
            int marksman=OpeningBurst(Role.Sniper,Weapon.Marksman,80,Laws.SettledAim);
            Check(snap<marksman,$"marksman hit {snap} at once, {marksman} after aiming");
            Check(line>trials/25 && line<trials/8 && marksman>trials/5 && marksman<trials/3,
                $"opening contact hits in {trials} bursts: line {line}, marksman {marksman}");
        }

        // What one soldier draws tells nothing about the draws of the man opposite, nor about any in the next match.
        static void OwnLuck(Battlefield map)
        {
            const int matches=200, squads=4;
            Section Squad(int match,int side,int id) =>
                new Section(id,side,Profile.Roster[(int)Role.Line],"Luck",map.Size.Center,-1,map,0,matchSeed:match);
            void Unrelated(string whom,Func<int,int,(Section a,Section b)> pair)
            {
                double sum=0,left=0,right=0;
                int n=0;
                for (int match=0;match<matches;match++)
                for (int id=0;id<squads;id++)
                {
                    var (a,b)=pair(match,id);
                    foreach (var p in a.People)
                    for (int recruit=0;recruit<2;recruit++)
                    {
                        double x=new Person("A",a,p.Position,0,p.Slot,recruit).Roll()-.5, y=new Person("B",b,p.Position,0,p.Slot,recruit).Roll()-.5;
                        sum+=x*y; left+=x*x; right+=y*y;
                        n++;
                    }
                }
                // Independent draws scatter round zero by one over the root of their number.
                double shared=sum/Math.Sqrt(left*right);
                Check(Math.Abs(shared)<4/Math.Sqrt(n),$"{whom} share their luck: correlation {shared:F3} over {n} pairs of first draws");
            }
            Unrelated("opposing squads with the same number",(match,id)=>(Squad(match,1,id),Squad(match,-1,id)));
            Unrelated("neighbouring matches",(match,id)=>(Squad(match,1,id+1),Squad(match+1,1,id)));
            Unrelated("neighbouring squads",(match,id)=>(Squad(match,1,id),Squad(match,1,id+1)));
        }

        static void RifleReactions(Vale flat)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true,
                alderFaction:Faction.Union,thornFaction:Faction.Union),seed:17);
            var front=(game.Map.Size.Center-game.Company.Yard).normalized;
            foreach (var team in game.Teams(1))
            foreach (var p in team.People)
            {
                var q=game.Teams(-1)[team.Id].People[p.Slot];
                Check(p.Key!=q.Key && p.ScanTurn==q.ScanTurn && p.CombatTiming==q.CombatTiming && p.DrawState!=q.DrawState &&
                    p.NextCheck==q.NextCheck && Radio.Reaction(p,p.Slot,1)==Radio.Reaction(q,q.Slot,1),
                    team.Role+" opening schedule depends on creation order, or its luck is shared with the squad opposite");
                if (team.Stats.Human)
                {
                    Check(p.Facing.Equals(front) && q.Facing.Equals(-front),"opening ranks must face out from mirrored yards");
                    Check(p.Kit.Carried==q.Kit.Carried && p.Kit.Load==q.Kit.Load,"personal kit depends on creation order");
                }
            }
            var west=game.Teams(1)[0].People;
            var east=game.Teams(-1)[0].People;
            float sum=0,squares=0;
            const int orders=128;
            for (int serial=1;serial<=orders;serial++)
            {
                int arrivals=0;
                foreach (var p in west)
                {
                    uint draw=p.DrawState;
                    int lag=Radio.Reaction(p,p.Slot,serial);
                    Check(draw==p.DrawState && lag==Radio.Reaction(east[p.Slot],p.Slot,serial),
                        "order preview spent a combat draw or changed between seats");
                    if (p!=p.Team.Leader) arrivals|=1<<lag;
                    float seconds=lag*Skirmish.Step;
                    sum+=seconds;
                    squares+=seconds*seconds;
                }
                Check((arrivals & (arrivals-1))!=0,"an entire squad reacted together");
            }
            float average=sum/(west.Length*orders);
            float spread=Mathf.Sqrt(squares/(west.Length*orders)-average*average);
            Check(Mathf.Abs(average-.62723f)<Skirmish.Step && Mathf.Abs(spread-.19934f)<.02f,
                $"response to a spoken order took {average:F3} s with spread {spread:F3} s");
            int turns=0;
            foreach (var a in west)
            {
                var b=east[a.Slot];
                int turn=a.NextTurn(0);
                Check(turn==b.NextTurn(0) && (turns & (1<<turn))==0,"unequal or bunched opening scans");
                turns|=1<<turn;
                int other=(a.Slot+1)%west.Length;
                Check(a.TargetScore(east[other],60*60,0)==b.TargetScore(west[other],60*60,0),
                    "target preference depends on which army was created first");
                a.Sheltered=b.Sheltered=true;
                a.Stance=b.Stance=Stance.Crouch;
                a.NextRound=b.NextRound=100;
                for (int tick=1;tick<=10;tick++)
                {
                    float pressure=.05f+tick*.005f;
                    a.Suppress(b.Position,pressure,tick);
                    b.Suppress(a.Position,pressure,tick);
                    Check(a.LastImpact==b.LastImpact,"one starting army flinched at a weaker near miss");
                }
                for (int tick=10;tick<=56;tick++)
                    Check(new Motion(a,0,tick).Ducked==new Motion(b,0,tick).Ducked,
                        "one starting army stayed down longer after equal fire");
            }
            var hash=game.StateHash();
            var wire=game.LanFingerprint();
            uint own=west[0].DrawState;
            float first=west[0].Roll();
            Check(hash!=game.StateHash() && wire!=game.LanFingerprint(),"a spent combat draw went unrecorded");
            west[1].Roll();
            east[0].Roll();
            Check(Dice.Roll(ref own)==first && Dice.Roll(ref own)==west[0].Roll(),
                "another rifleman took the next shot's draw");

            game.StageEncounter(0);
            var center=new Vector2(210,211);
            var left=game.StageCheck(1,Role.Line,center-Vector2.right*30).Leader;
            var right=game.StageCheck(-1,Role.Line,center+Vector2.right*30).Leader;
            foreach (var p in new[]{left,right})
            {
                p.Position=p.Goal=p.Previous=center-Vector2.right*p.Team.Side*3;
                p.Target=p==left ? right : left;
                p.NextRound=p.NextCheck=0;
                p.NextThrow=200;
                // Pause, hit, severity and fate. Both first rounds are lethal, and nobody else fires.
                CheckLuck.Next(p,.02f,.02f,.02f,.02f);
                foreach (var other in p.Team.People) if (other!=p) other.NextRound=other.NextThrow=int.MaxValue;
            }
            game.Tick();
            Check(left.Health==Condition.Dead && right.Health==Condition.Dead,
                $"the first casualty lost a shot due on the same tick {left.Health} {right.Health} {left.Ammo} {right.Ammo} {left.WoundSite} {right.WoundSite} {left.NextRound} {right.NextRound} {left.Injuries} {right.Injuries} {left.NextCheck} {right.NextCheck} {left.Issue.Plates}");
        }

        // Riflemen on an area order fire a string, then watch. While the order is fresh they do it at the pace of bursts.
        static void RifleStrings(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            FireClock Strings(bool steady)
            {
                var squad=game.StageCheck(1,Role.Line,at);
                squad.SuppressArea=new AreaFire { steady=steady };
                var p=squad.Leader;
                p.Sheltered=true;
                var clock=FireClock.For(FireClass.Rifle,FireMode.Suppress,steady);
                int stock=p.Ammo, fired=0;
                for (int i=0;i<9;i++)
                {
                    int start=p.NextRound, tick, rounds=0;
                    do
                    {
                        tick=p.NextRound;
                        p.AdvanceReload(tick);
                        Check(p.Ready(tick) && p.SpendRound(),"rifle string outran the magazine");
                        p.Cycle(tick,55,.5f,null,true,out _);
                        ++rounds;
                    }
                    while (p.Burst>0);
                    fired+=rounds;
                    bool empty=p.PersonalFeed.Loaded==0;
                    Check(rounds==clock.Burst || empty && rounds<clock.Burst,"rifle changed the size of the sweep");
                    Check(tick-start<=Laws.RefreshSeconds*Production.TicksPerSecond && p.NextRound-tick>=tick-start &&
                        (empty || p.NextRound-start==clock.Period(rounds)),"rifle failed to alternate fire and observation");
                }
                Check(p.Ammo==stock-fired,"sustained rifle fire lost rounds");
                return clock;
            }
            Check(Strings(steady:false).Rate>Strings(steady:true).Rate,"rifles don't slow down when an area order settles");
        }

        static void RiflePause(Vale flat,Vector2 at)
        {
            var game=flat.Encounter(versus:true);
            var team=game.StageCheck(1,Role.Line,at);
            var rifle=team.Leader;
            var watch=game.StageCheck(-1,Role.Line,at+Vector2.right*60).Leader;
            var bags=at+Vector2.right*.8f;
            game.Map.Fence(Works.Sandbags,bags-Vector2.up*6,bags+Vector2.up*6);
            var sentry=team.People[2];
            sentry.Position=sentry.Previous=sentry.Goal=at+Vector2.up*4;
            sentry.Sheltered=true;
            sentry.Stance=Stance.Crouch;
            sentry.Suppress(at+Vector2.right*60,.1f,1);
            float screened=sentry.Strain;
            sentry.Suppress(at-Vector2.right*60,.1f,2);
            Check(screened>0 && sentry.Strain-screened>2*screened && sentry.Sheltered,
                "a remembered sandbag protected the open side or was forgotten under crossfire");
            // A single rifle shot or a belt burst has no string pause to wake the shooter.
            foreach (var p in new[]{team.People[1],team.People.Last()})
            {
                p.Position=p.Previous=p.Goal=at+Vector2.up*(p.SquadGunner ? 2 : -2);
                p.Sheltered=true;
                p.Stance=Stance.Crouch;
                if (p.SquadGunner) p.Hear(new Sighting(watch,0,rifle.ReportName));
                else p.See(watch,0);
                bool raised=false;
                for (int tick=1;tick<=Person.ContactMemory;tick++)
                {
                    p.Cover(tick);
                    if (Skirmish.BodyStance(game.Map,p,tick)==Stance.Stand)
                    {
                        raised=true;
                        float eye=p.EyeHeight(game.Map)-Battlefield.BagHeight;
                        Check(eye>0 && eye<.1f,"lookout raised his shoulders over the bags");
                    }
                    Check(!p.ReadyToFire(tick),"a report alone authorized a shot");
                }
                Check(raised,"a crouched shooter never checked the reported lane");
                for (int tick=100;tick<100+Person.ContactMemory;tick++)
                {
                    p.Cover(tick);
                    Check(!p.Exposed,"a stale report exposed the shooter");
                }
            }
            rifle.Position=rifle.Previous=rifle.Goal=at;
            rifle.Sheltered=true;
            rifle.Facing=Vector2.right;
            watch.Facing=Vector2.left;
            // Bursts on a fresh order follow each other too fast to get down in between.
            team.SuppressArea=new AreaFire { at=watch.Position, steady=true };
            int Sweep()
            {
                // This fixture advances the feed directly, without the step that brings the rifle back up.
                rifle.Stance=Stance.Crouch;
                do
                {
                    int tick=rifle.NextRound;
                    rifle.AdvanceReload(tick);
                    Check(rifle.SpendRound(),"rifle failed to fire a sweep");
                    rifle.Cycle(tick,60,.5f,null,true,out _);
                    float bore=Skirmish.AimHeight(game.Map,rifle,tick,out _);
                    Check(bore>Battlefield.BagHeight && bore<Battlefield.BagHeight+.13f &&
                        ShotPath.First(game.Map,at.World(bore),watch.Position.World(.37f)).Passed,
                        "rested rifle did not clear the bags");
                } while (rifle.Burst>0);
                int low=rifle.FireUntil;
                rifle.Cover(low);
                Check(rifle.Ducked && rifle.Stance==Stance.Prone && !rifle.ReadyToFire(low) &&
                    !new Look(watch,low).Sees(game.Map,rifle),"paused rifle remained visible over the bags");
                return low;
            }
            Sweep();
            rifle.Step(game.Map,rifle.NextRound-7);
            rifle.Cover(rifle.NextRound-7);
            Check(!rifle.Ducked && rifle.Exposed && new Look(watch,rifle.NextRound-7).Sees(game.Map,rifle),
                "rifle failed to look over the bags after resting");
            int pause=Sweep();
            watch.Position=at+Vector2.right*20;
            team.People[1].See(watch,pause+1);
            rifle.Cover(pause+1);
            Check(!rifle.Ducked && rifle.Ready(pause+1),"close contact failed to break a rifle pause");

            pause=Sweep();
            var runner=team.People[2];
            team.LastOrder=team.MarchOrder=team.RunOrder=1;
            runner.MarchGoal=runner.Position+Vector2.up*14;
            Check(runner.Accept(game.Map,runner.MarchGoal,1),"runner could not start");
            for (int i=1;i<30 && !runner.Running;i++) runner.Step(game.Map,pause+i);
            rifle.Cover(pause+30);
            Check(runner.Running && !rifle.Ducked && rifle.NextRound==pause+30,
                "rifleman stayed down while a squadmate ran");
        }

        static void SustainedFire(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var target=game.StageCheck(-1,Role.Line,at+Vector2.right*35).Leader;
            // Fire at an area opens fast. Once that is over, and on a target that is no longer new, a gun makes its load last.
            void Measure(Role role,int slot,int rounds,int service,bool area=false,bool steady=false)
            {
                var team=game.StageCheck(1,role,at);
                var p=team.People[slot];
                p.Ammo=rounds+200;
                p.NextRound=Skirmish.SearchedInVain; // by then the target is no longer new to him
                float rate=team.Vehicle?.Gun?.Sustained(35) ?? Person.Sustained(role,p.MemberRole,slot,team.Equipment,35);
                if (steady) team.SuppressArea=new AreaFire { at=target.Position, steady=true };
                if (area)
                    rate=FireClock.For(role==Role.Line ? FireClass.Squad : FireClass.Medium,FireMode.Suppress,steady)
                        .Sustained(p.PersonalWeapon.Feed(p.Ammo),p.PersonalWeapon.Rpm);
                for (int i=1;i<=rounds;i++)
                {
                    int tick=p.NextRound;
                    p.AdvanceReload(tick);
                    Check(p.Ready(tick) && p.SpendRound(),"sustained fire stalled");
                    p.Cycle(tick,35,.5f,target,area,out _);
                    if (service==0 || i%100!=0) continue;
                    var change=p.Reloading((float)tick);
                    Check(change.belt && change.span==(i%service==0 ? 10 : 7) && !p.Ready(p.PersonalFeed.ReloadUntil-1),
                        $"{role} missed a belt or barrel change at round {i}");
                }
                Check(Mathf.Approximately(rate,rounds/((p.NextRound-Skirmish.SearchedInVain)*Skirmish.Step)),
                    $"{role} expected {rate*60:F2} rpm, fired {rounds} rounds in {p.NextRound-Skirmish.SearchedInVain} ticks");
            }
            Measure(Role.Line,5,500,500,area:true,steady:true);
            Measure(Role.Line,5,200,200,area:true);
            Measure(Role.Line,5,500,500);
            Measure(Role.Guard,0,1000,1000,area:true,steady:true);
            Measure(Role.Guard,0,400,400,area:true);
            Measure(Role.Guard,0,1000,1000);
            Measure(Role.Sniper,0,20,0);
            Measure(Role.AFV,0,60,0);

            foreach (Faction nation in Enum.GetValues(typeof(Faction)))
            {
                var field=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:nation));
                var gunner=field.StageCheck(1,Role.IFV,at).Leader;
                var gun=gunner.Team.Vehicle.Gun;
                var mark=field.StageCheck(-1,Role.Line,at+Vector2.right*30).Leader;
                foreach (int distance in new[]{30,100,200})
                {
                    mark.Position=gunner.Position+Vector2.right*distance;
                    int ticks=0;
                    for (int i=0;i<gun.Burst;i++)
                    {
                        var shot=field.StageShot(gunner,mark);
                        Check(ticks*FireClock.TickMs+shot.OffsetMs==i*60000/gun.Rpm,
                            $"{nation} autocannon round {i+1} lost its cyclic time");
                        ticks+=gunner.NextRound-field.Ticks;
                    }
                    int flight=new Shot(Vector3.zero,Vector3.right*distance,1,0,false,true,Weapon.Autocannon,Strike.Pass).FlightTicks;
                    int elapsed=(gun.Burst-1)*60000/gun.Rpm/FireClock.TickMs;
                    Check(gunner.Burst==0 && ticks-elapsed==flight+Laws.MessageTicks(2)+gun.SettleTicks &&
                        Mathf.Approximately(gun.Sustained(distance),gun.Burst/(ticks*Skirmish.Step)),
                        $"{nation} autocannon at {distance} m took {ticks} ticks per burst");
                }
            }
        }

        static void FireDiscipline(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var squad=game.StageCheck(1,Role.Line,at);
            var target=game.StageCheck(-1,Role.Line,at+Vector2.right*25).Leader;
            var steady=Array.Find(squad.People,p=>p.Temper==Disposition.Steady);
            var careful=Array.Find(squad.People,p=>p.Temper==Disposition.Careful);
            var impulsive=Array.Find(squad.People,p=>p.Temper==Disposition.Impulsive);
            var opponent=target.Team.People[1];
            FireMode Reply(int tick)
            {
                var man=new Person("Reply",squad,at,30,steady.Slot);
                return man.Cycle(tick,25,.5f,opponent,false,out _);
            }
            opponent.Cover(1);
            opponent.FireUntil=8;
            Check(Reply(1)==FireMode.Measured,"a simultaneous shot changed the answering burst");
            opponent.Cover(2);
            Check(Reply(2)==FireMode.Rapid,"the next step missed the firing cue");

            FireMode Fire(Person p,int tick,float range)
            {
                p.AdvanceReload(tick);
                Check(p.Ready(tick) && p.SpendRound(),"failed to pay for a scheduled round");
                return p.Cycle(tick,range,.5f,target,p.ShouldSuppress(target,tick),out _);
            }

            target.Velocity=Vector2.up;
            Check(Fire(steady,0,25)==FireMode.Rapid && steady.Burst==3 && steady.NextRound==5 &&
                Fire(careful,0,25)==FireMode.Measured && careful.Burst==1,"moving contact ignored temperament");
            target.Velocity=default;
            var watch=new Person("Watch",steady.Team,at,25,0);
            Check(Fire(watch,0,Person.RifleRange*.8f)==FireMode.Single && watch.Burst==0,
                "rifleman fired a burst at a distant point target");
            steady.Acquire(target,2);
            int found=2+Laws.SearchTicks(steady,target,target.Aperture-steady.Aperture,2);
            steady.Experience=Profile.Grades[2].xp;
            target.Sheltered=true;
            Check(Fire(steady,Mathf.Max(steady.NextRound+10,found),35)==FireMode.Single && steady.Burst==0,
                "experienced rifleman rushed a covered target");
            target.Sheltered=false;
            steady.Ammo=Person.Refill;
            Check(Fire(steady,steady.NextRound,10)==FireMode.Single,"last reserve spent in a rush");

            int load=impulsive.Ammo;
            int rounds=Magazine.Size(Role.Line,false).capacity;
            float previous=1;
            for (int i=0;i<rounds;i++)
            {
                Check(Fire(impulsive,i*2,19)==FireMode.Dump,"panic burst lost its rhythm");
                float accuracy=impulsive.PersonalFeed.Accuracy;
                Check(i<3 ? accuracy==1 : accuracy<previous,"dump recoil failed to build");
                previous=accuracy;
            }
            int due=impulsive.PersonalFeed.ReloadUntil;
            Check(impulsive.Ammo==load-rounds && impulsive.Burst==0 && due>2*rounds &&
                !impulsive.Ready(due-1),"empty rifle skipped a change");
            Check(Fire(impulsive,impulsive.NextRound,50)==FireMode.Measured && impulsive.PersonalFeed.Accuracy==1,
                "distant shots inherited dump recoil");

            var shaken=Array.Find(squad.People,p=>p.Temper==Disposition.Resolute);
            shaken.Strain=.45f;
            for (int i=0;i<6;i++) Check(Fire(shaken,i*2,22)==FireMode.Dump,"missed pressure before pinning");
            shaken.AdvanceReload(shaken.FireUntil);
            Check(shaken.Burst==0 && shaken.PersonalFeed.ReloadUntil==0 && shaken.PersonalFeed.Loaded==rounds-6 &&
                !shaken.Ready(shaken.FireUntil) && shaken.Ammo==load-6 &&
                Fire(shaken,shaken.NextRound,50)==FireMode.Measured && shaken.PersonalFeed.Accuracy==1,
                "interrupted rush bypassed recovery or lost unfired ammunition");

            // A 75 ms cycle alternates between one and two ticks.
            var belt=game.StageCheck(1,Role.Line,at).People[5];
            for (int i=0;i<6;i++)
            {
                int tick=belt.NextRound;
                Check(belt.SpendRound(),"empty squad gun");
                belt.Cycle(tick,55,.5f,null,true,out byte offset);
                Check(tick*50+offset==i*75,"M250 lost time within its burst");
            }
            var mg=game.StageCheck(1,Role.Guard,at).Leader;
            target.Velocity=Vector2.up;
            Check(Fire(mg,0,50)==FireMode.Measured && mg.Burst==11,"somebody breaking cover did not draw the longest burst");
            mg.Team.SuppressionOrdered=true;
            Check(Fire(mg,mg.NextRound,50)==FireMode.Suppress && mg.Burst>7,"suppress order did not extend the burst");
            var marksman=game.StageCheck(1,Role.Sniper,at).Leader;
            Check(Fire(marksman,0,10)==FireMode.FollowUp && marksman.Burst==1 &&
                marksman.NextRound>Person.BurstInterval,"missing measured close follow-up");
        }

        static void CloseMarch(Vale flat,Vector2 at)
        {
            int Rounds(bool march,int distance,int seed,bool live,ref int rifleTicks)
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest),seed);
                game.StageEncounter(0);
                var line=game.StageCheck(1,Role.Line,at);
                foreach (var p in line.People)
                {
                    var from=at+Vector2.right*(2*p.Slot);
                    if (march) StartLeg(game.Map,p,from);
                    else p.Position=p.Previous=p.Goal=from;
                    p.Facing=Vector2.up;
                    p.Grenades=0;
                }
                game.AdvanceTicks(30);
                var enemy=game.StageCheck(-1,Role.Medic,line.Position+Vector2.right*5+Vector2.up*distance);
                foreach (var p in enemy.People) p.Grenades=0;
                // Moving targets are spotted sooner. Measure halts to fire before casualties can thin either line.
                if (!live) enemy.People.HoldShots();
                int rounds=0;
                for (int i=0;i<10*Production.TicksPerSecond;i++)
                {
                    // Count the opportunity at the start of the tick, including the last exchange.
                    bool engaged=!live || Array.Exists(enemy.People,p=>p.Mobile);
                    if (live && engaged)
                        foreach (var p in line.People)
                            if (p.Mobile && p.Member.HandWeapon==Weapon.Rifle) ++rifleTicks;
                    game.Tick();
                    if (!engaged) continue;
                    foreach (var shot in game.AllShots)
                        if (shot.Tick==game.Ticks && shot.Side==line.Side && shot.Weapon==Weapon.Rifle) ++rounds;
                }
                return rounds;
            }

            // A section bounds by halves. Across approaches at least the covering half should answer.
            foreach (bool live in new[]{false,true})
            {
                int moving=0,standing=0,movingTicks=0,standingTicks=0;
                for (int seed=0;seed<16;seed++)
                foreach (int distance in new[]{7,12,16,20})
                {
                    moving+=Rounds(true,distance,seed,live,ref movingTicks);
                    standing+=Rounds(false,distance,seed,live,ref standingTicks);
                }
                if (!live)
                    Check(standing>0 && moving*2>=standing,$"close rifle fire on the march {moving}, stationary {standing}");
                else
                {
                    double marchRate=moving*Production.TicksPerSecond/(double)movingTicks;
                    double standRate=standing*Production.TicksPerSecond/(double)standingTicks;
                    Check(movingTicks>0 && standingTicks>0 && standRate>0 && marchRate*2>=standRate,
                        $"under fire, rounds per mobile rifleman-second on the march {marchRate:F3}, stationary {standRate:F3}");
                }
            }
        }

        static void MovingFire(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Sniper,at);
            var actor=team.Leader;
            StartLeg(game.Map,actor,at);
            actor.Facing=Vector2.up;
            team.RunOrder=team.LastOrder;
            // Beyond the partner’s rifle range so the contact survives the run.
            game.StageCheck(-1,Role.Hauler,at+Vector2.up*(Person.RifleRange+18));
            game.AdvanceTicks(20);
            Check(actor.Target!=null && actor.Position.y>at.y+1 && actor.FireUntil==0,
                "run order stopped for a shot or ignored the contact");
            team.RunOrder=-1;
            int settled=0, search=Search(actor,actor.Target,game.Ticks);
            for (int i=0;i<search+80 && actor.FireUntil==0;i++)
            {
                game.Tick();
                var motion=new Motion(actor,1,game.Ticks);
                settled=motion.Speed<.22f && motion.Aiming ? settled+1 : 0;
            }
            Check(actor.FireUntil>0 && settled>=6 && actor.Walking,
                $"marksman failed to stop and aim on the march ({settled} still ticks)");
            var paused=actor.Position;
            game.AdvanceTicks(38);
            Check(actor.Position.y>paused.y+1 && actor.Goal==actor.MarchGoal,"firing lost the route");

            foreach (Faction faction in Enum.GetValues(typeof(Faction))) MarchingLauncher(flat,at,faction);

            LocalLauncher(flat,at,Role.Tank);
            LocalLauncher(flat,at,Role.IFV);
        }

        static void LocalLauncher(Vale flat,Vector2 at,Role target)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.AntiArmor,at-Vector2.up*5);
            var actor=team.People[0];
            StartLeg(game.Map,actor,at);
            var goal=actor.Goal;
            actor.MarchGoal+=Vector2.right*4; // A local leg, short of the formation's destination.
            actor.Facing=Vector2.up;
            var vehicle=game.StageCheck(-1,target,at+Vector2.up*55).Leader;
            CheckStage.Silence(vehicle);
            team.Accepted.Purpose=MovePurpose.Withdraw;
            // His load sets his pace, but he may not slow to a halt for a shot.
            for (int i=0;i<16;i++)
            {
                float speed=actor.Velocity.y;
                game.Tick();
                Check(!actor.OnMarch && actor.Duty==Duty.Moving && actor.AimTicks==0 && (actor.Velocity.y>speed || actor.Velocity.y>1),
                    "a vehicle interrupted a local withdrawal");
            }
            Check(actor.Target==vehicle,"the withdrawing launcher missed the vehicle");
            team.Accepted.Purpose=MovePurpose.Other;
            int search=Search(actor,vehicle,game.Ticks);
            for (int i=0;i<search+100 && actor.FireUntil==0;i++) game.Tick();
            Check(actor.FireUntil>game.Ticks && actor.Target==vehicle && actor.Walking && actor.Goal==goal,
                "a local launcher did not stop for a clear vehicle or lost its route");
        }

        static void LauncherPair()
        {
            var sand=Vale.Load(District.RedSalt);
            Array.Clear(sand.levels,0,sand.levels.Length);
            sand.props=Array.Empty<Vale.Prop>();
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            foreach (var role in new[]{ Role.AirDefense, Role.AntiArmor })
            foreach (var pose in new[]{ Stance.Stand,Stance.Crouch,Stance.Prone })
            {
                var game=new Skirmish(sand,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:army));
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var team=game.StageCheck(1,role,at);
                var gun=team.People[0];
                if (gun.Member.LauncherDown(pose,false)) continue;
                var loader=team.People[^1];
                loader.Position=loader.Previous=loader.Goal=at+Vector2.up*5;
                gun.Facing=gun.PreviousFacing=Vector2.right;
                game.SetPosture(game.Groups[team.Id],pose);
                for (int i=0;i<2;i++)
                {
                    var target=game.StageCheck(-1,role==Role.AirDefense ? Role.BlackHawk : Role.Tank,
                        at+Vector2.right*70+Vector2.up*(24*i));
                    target.HoldFire=true;
                    if (target.Vehicle?.SmokeBanks>0) target.Leader.Crew.SmokeSpent=target.Vehicle.SmokeBanks; // Behind smoke there is no second shot.
                    target.Leader.Flight?.SetLevel(Laws.LowHeight,0);
                }
                int first=0,second=0;
                bool transferred=false;
                string label=$"{army} {role} {pose}";
                while (game.Ticks<1200 && second==0)
                {
                    game.Tick();
                    foreach (var shot in game.AllShots)
                    {
                        if (shot.Tick!=game.Ticks) continue;
                        if (shot.Shooter!=team.Id || shot.Slot!=gun.Slot || shot.Weapon!=Weapon.Launcher) continue;
                        if (first==0) first=shot.Tick;
                        else second=shot.Tick;
                    }
                    if (!gun.Paired)
                    {
                        Check(!gun.TakingTube || !gun.Reloading(game.Ticks),label+" began loading before contact");
                        continue;
                    }
                    Check(gun.Stance==pose && loader.Stance==pose && gun.InReach(game.Map,loader.Position) &&
                        gun.Steady(game.Ticks) && loader.Steady(game.Ticks) && !loader.Walking &&
                        Vector2.Dot(loader.Facing,gun.LoaderFacing)>.9999f,$"{label} out of reach at {game.Ticks}");
                    if (transferred || gun.Loading!=Person.Tube.Received) continue;
                    transferred=true;
                    var mate=new Motion(loader,1,game.Ticks,forView:true,friendly:true);
                    var hidden=new Motion(loader,1,game.Ticks,forView:true);
                    var receiver=new Motion(gun,1,game.Ticks,forView:true,friendly:true);
                    Check(receiver.AssistedReload && mate.AssistedReload && !hidden.AssistedReload && !hidden.CarriesTube &&
                        Vector2.Dot(receiver.DisplayFacing,mate.DisplayFacing)<-.9999f &&
                        receiver.ReloadAge>=receiver.ReloadSpan*.5f && receiver.ReloadSpan>0 &&
                        (role!=Role.AirDefense || !mate.CarriesTube),$"{label} tube ownership at handover");
                }
                Check(transferred && first>0 && second>first,$"{label} no exchange between shots {first} and {second}");
            }
            InterruptedLoad(sand);
            LoaderGround(sand);
            LauncherOrRifle(sand);
            var watch=new Skirmish(CheckTerrain.Flat());
            var house=watch.Structures[0];
            var crew=watch.StageCheck(1,Role.AntiArmor,house.Door);
            crew.LastOrder=1;
            foreach (var man in crew.People)
                Check(man.Hold(watch.Map,house,1),"loader denied a post");
            var sentry=crew.People[0];
            for (int i=0;i<800 && !(sentry.AtPost && sentry.Loader.AtPost);i++) watch.Tick();
            Check(sentry.AtPost && sentry.Loader.AtPost,"launcher did not enter");
            sentry.BlastAmmo--;
            sentry.Launched(watch.Ticks,house.Door);
            int carried=sentry.Sling;
            for (int i=0;i<sentry.ATWeapon.ReloadTicks && sentry.Loading!=Person.Tube.Solo;i++) watch.Tick();
            Check(sentry.Loading==Person.Tube.Solo && sentry.Sling==carried,"reached through the house for another man's tube");
        }

        static void LoaderGround(Vale sand)
        {
            foreach (bool blocked in new[]{false,true})
            {
                var game=sand.Encounter();
                var at=game.Map.Size.Center+Vector2.one*.5f;
                var team=game.StageCheck(1,Role.AirDefense,at);
                var gun=team.People[0];
                var mate=gun.Loader;
                gun.Position=gun.Previous=gun.Goal=at;
                gun.Facing=gun.ShotFacing=Vector2.right;
                mate.Position=mate.Previous=mate.Goal=at+Vector2.up*4;
                team.LastOrder=gun.LastOrder=mate.LastOrder=1;
                if (blocked)
                    game.Map.Fence(Works.Sandbags,at+Vector2.up*.5f-Vector2.right*4,at+Vector2.up*.5f+Vector2.right*4);
                else game.Map.Excavate(at-Vector2.up*5,at+Vector2.up*5);
                gun.BlastAmmo--;
                gun.Launched(game.Ticks,at+Vector2.right*80);
                for (int i=0;i<gun.ATWeapon.ReloadTicks && !gun.Paired;i++) game.Tick();
                if (!blocked)
                {
                    Check(gun.Paired && gun.InReach(game.Map,mate.Position) && mate.InTrench,
                        $"loader failed to join on the trench floor ({gun.Loading}, {gun.Position}, {mate.Position})");
                    continue;
                }
                Check(gun.Loading==Person.Tube.Unavailable && gun.Sling==1 && !gun.Ready(game.Ticks),
                    $"took a tube through sandbags ({gun.Loading}, {gun.Position}, {mate.Position})");
                var truck=game.StageCheck(1,Role.Hauler,at-Vector2.up*7);
                truck.Reserve=team.Stats.RoundCost;
                for (int i=0;i<2*gun.ATWeapon.ReloadTicks && !gun.Ready(game.Ticks);i++) game.Tick();
                Check(gun.Ready(game.Ticks) && gun.Sling==1 && gun.BlastAmmo==2 && truck.Reserve==0,
                    $"failed to reload a delivered tube ({gun.Loading}, {gun.BlastAmmo}, {gun.Sling})");
            }
        }

        // Whoever serves a launcher has the rifle of his army too. He takes the one that is for what he knows to be near,
        // needs the time for it that the raid team needs, and doesn't change back and forth.
        static void LauncherOrRifle(Vale flat)
        {
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            foreach (var role in new[]{ Role.AirDefense, Role.AntiArmor })
            foreach (int side in new[]{ 1,-1 })
            {
                var game=new Skirmish(flat,side>0 ? new MatchRules(BattleMode.Conquest,versus:true,alderFaction:army) :
                    new MatchRules(BattleMode.Conquest,versus:true,thornFaction:army));
                game.StageEncounter(0);
                string label=$"{army} {role} of side {side}: ";
                var at=game.Map.Size.Center;
                var team=game.StageCheck(side,role,at);
                var gun=team.People[0];
                team.Reserve=0;
                team.People.HoldShots(gun);
                int missiles=gun.BlastAmmo, rounds=gun.Ammo, changes=0;
                bool held=gun.LauncherInHand;
                bool Until(int ticks,Func<bool> done) => game.AdvanceUntil(ticks,done,()=>
                {
                    if (gun.LauncherInHand==held) return;
                    held=!held;
                    ++changes;
                });
                Check(held && missiles>0 && rounds==Profile.Roster[(int)Role.Line].StoresFor(army),label+"came without his launcher or his rifle");
                Until(200,()=>false);
                Check(held && changes==0,label+"put his launcher away with nobody about");

                var foot=game.StageCheck(-side,Role.Line,at+Vector2.right*(30*side));
                foreach (var man in foot.People) CheckStage.Silence(man);
                Check(Until(400,()=>gun.Ammo<rounds),label+"never fired his rifle at infantry");
                Until(300,()=>!foot.People.Any(p=>p.Mobile));
                Check(!held && changes==1 && gun.BlastAmmo==missiles && gun.Ammo<rounds,
                    $"{label}{changes} changes of weapon for one squad, {gun.BlastAmmo} of {missiles} missiles left");

                var vehicle=game.StageCheck(-side,role==Role.AirDefense ? Role.BlackHawk : Role.Tank,at+Vector2.right*(70*side)+Vector2.up*20);
                vehicle.HoldFire=true;
                CheckStage.Silence(vehicle.Leader);
                vehicle.Leader.Flight?.SetLevel(Laws.LowHeight,0);
                int known=game.Ticks;
                Check(Until(400,()=>gun.LauncherInHand) && game.Ticks-known>=LauncherSpec.UnslingTicks,
                    $"{label}had his launcher up after {game.Ticks-known} ticks");
                Check(Until(400,()=>gun.BlastAmmo<missiles) && changes==2,$"{label}no missile, or {changes} changes of weapon on the way to it");

                gun.BlastAmmo=0;
                Until(600,()=>!gun.LauncherInHand && game.Ticks>=gun.NextRound);
                Check(!held && changes==3,label+"kept an empty launcher in his hands");
                Until(200,()=>false);
                Check(!held && changes==3,label+"took up an empty launcher");
            }
        }

        static void InterruptedLoad(Vale sand)
        {
            foreach (var role in new[]{Role.AirDefense,Role.AntiArmor})
            foreach (var stop in new[]{ Person.Tube.Approaching,Person.Tube.Paired,Person.Tube.Received })
            {
                var game=sand.Encounter();
                var at=game.Map.Size.Center;
                var team=game.StageCheck(1,role,at);
                var gun=team.People[0];
                var mate=gun.Loader;
                gun.Facing=gun.ShotFacing=Vector2.right;
                mate.Position=mate.Previous=mate.Goal=at-Vector2.up*5;
                gun.BlastAmmo--;
                gun.Launched(game.Ticks,at+Vector2.right*80);
                int stock=gun.Sling;
                for (int i=0;i<2*gun.ATWeapon.ReloadTicks && gun.Loading!=stop;i++) game.Tick();
                Check(gun.Loading==stop,$"{role} never reached {stop}, found {gun.Loading}");
                int held=stop==Person.Tube.Received ? stock-1 : stock;
                if (stop==Person.Tube.Approaching)
                {
                    // For a wounded man he would leave the tube alone and go.
                    mate.Health=Condition.Dead;
                    game.Tick();
                    Check(gun.Sling==held && !gun.TakingTube && (role==Role.AirDefense ?
                        gun.Loading==Person.Tube.Unavailable && !gun.Ready(game.Ticks+2000) :
                        gun.Loading==Person.Tube.Solo && gun.NextRound-game.Ticks>gun.ATWeapon.ReloadTicks),
                        $"{role} reached for the fallen man's tube");
                    continue;
                }
                Check(gun.Accept(game.Map,at+Vector2.right*10,gun.LastOrder+1) && !mate.BringingTube &&
                    gun.Sling==held && !gun.ChangingTube,$"{role} changed hands on cancellation during {stop}");
            }
        }

        static void MarchingLauncher(Vale flat,Vector2 at,Faction faction)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:faction));
            // StartLeg moves only the launcher. Keep the stationary escorts out of its braking lane.
            var team=game.StageCheck(1,Role.AntiArmor,at-Vector2.up*5);
            var actor=team.People[0];
            StartLeg(game.Map,actor,at);
            actor.Facing=Vector2.up;
            team.RunOrder=team.LastOrder;
            var ifv=game.StageCheck(-1,Role.IFV,at+Vector2.up*55).Leader;
            CheckStage.Silence(ifv);
            game.AdvanceTicks(16);
            Check(actor.Target==ifv && actor.FireUntil==0 && actor.Duty==Duty.Moving && actor.Running && actor.Position.y>at.y+1,
                "seeing an IFV interrupted a sprint or fired on the run");
            team.RunOrder=-1;
            actor.NextRound=game.Ticks+12;
            game.AdvanceTicks(12);
            Check(actor.Walking && actor.Velocity.sqrMagnitude<.04f && actor.Stance==Stance.Crouch && actor.FireUntil==0,
                $"launcher missed the kneeling interval or fired before settling ({actor.Duty}, {actor.Stance}, " +
                $"{actor.Velocity.magnitude:F2} m/s, firing until {actor.FireUntil})");
            // He settles while he gets down on his knee, but the round waits until he is there.
            int aim=actor.AimTicks, latest=Search(actor,ifv)+actor.ATWeapon.SettleTicks+Posture.ChangeTicks(Stance.Stand,Stance.Crouch);
            for (;actor.FireUntil==0 && aim<latest;aim++)
            {
                Check(actor.AimTicks==aim && actor.Walking && actor.Goal==actor.MarchGoal &&
                    actor.Target==ifv && actor.Velocity.sqrMagnitude<.04f && actor.Stance==Stance.Crouch,
                    $"{faction} interrupted its first aim at tick {game.Ticks}");
                game.Tick();
            }
            Check(aim>=actor.ATWeapon.SettleTicks,$"{faction} fired early after {aim} ticks");
            Check(actor.FireUntil>game.Ticks && actor.Target==ifv && actor.Walking && actor.Goal==actor.MarchGoal,
                "launcher failed to stop for an IFV or lost its route");
            Check(actor.NextRound==game.Ticks+actor.ATWeapon.ReloadTicks,
                $"{faction} did not start its reload on the launch tick");
            var fallback=RecoverLauncher(game,actor);
            Check(actor.Walking && actor.Destination==actor.MarchGoal && actor.Position.y>fallback.y+1,
                "launcher abandoned its onward march after firing");
            actor.Suppress(ifv.Position,1,game.Ticks);
            game.Tick();
            Check(actor.Pinned && actor.Duty==Duty.Resting,"an earlier launch prevented pinning on the same march");
            game.AdvanceTicks(120);
            Check(!actor.Pinned && actor.Walking,"launcher stayed down after pin recovery");
            // A careful man finishes his way to cover first.
            for (int i=0;i<200 && actor.Destination!=actor.MarchGoal;i++) game.Tick();
            Check(!actor.Pinned && actor.Walking && actor.Destination==actor.MarchGoal,
                "launcher lost its onward march after pin recovery");
        }

        static Vector2 RecoverLauncher(Skirmish game,Person launcher)
        {
            // Isolate the recovery from a second shot at a surviving vehicle.
            launcher.HoldShots();
            for (int i=0;i<100 && launcher.Duty!=Duty.Resting;i++) game.Tick();
            Check(launcher.Duty==Duty.Resting,"launcher never took cover after firing");
            var fallback=launcher.Position;
            for (int i=0;i<160 && launcher.Duty==Duty.Resting;i++) game.Tick();
            Check(game.Ticks>=launcher.RestUntil && launcher.Duty!=Duty.Resting,"launcher never recovered");
            game.AdvanceTicks(40);
            return fallback;
        }

        static void TeamRoles(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            // Leave the tank to the staged team. Keep other fire out of this lane.
            foreach (var team in game.Teams(1)) team.HoldFire=true;
            var squad=game.StageCheck(1,Role.AntiArmor,at);
            var target=game.StageCheck(-1,Role.Tank,at+Vector2.right*42).Leader;
            CheckStage.Silence(target);
            var launcher=squad.People[0];
            int kneeling=0, launches=0;
            bool withdrew=false;
            for (int i=0;i<75;i++)
            {
                game.Tick();
                var pose=new Motion(launcher,1,game.Ticks);
                if (pose.Aiming && pose.Stance==Stance.Crouch && !pose.Firing) kneeling++;
                foreach (var shot in game.Shots)
                {
                    if (shot.Side<0 || shot.Tick!=game.Ticks) continue;
                    Check(shot.Weapon==Weapon.Launcher && kneeling>=8 && pose.Firing && pose.Speed<.22f,
                        "team fired at armor before the launcher settled");
                    var first=FieldEffects.RocketPoint(shot,.25f);
                    var last=FieldEffects.RocketPoint(shot,.75f);
                    Check(FieldEffects.RocketPoint(shot,0)==shot.Muzzle && FieldEffects.RocketPoint(shot,1)==shot.Impact &&
                        first.y>Mathf.Lerp(shot.Muzzle.y,shot.Impact.y,.25f) &&
                        Vector3.Distance(first,shot.Muzzle)<Vector3.Distance(last,shot.Impact),
                        "visible flight must lift clear, accelerate and meet its impact");
                    Check(new Motion(squad.People[1],0,game.Ticks).FlinchAge==0,
                        "nearby escort ignored the launch");
                    var trench=at+Vector2.up*6;
                    game.Map.Excavate(trench-Vector2.right*5,trench+Vector2.right*5);
                    launches++;
                }
                withdrew|=launches>0 && launcher.Duty==Duty.SeekingShelter && pose.Speed>.2f;
            }
            Check(launches==1 && withdrew && squad.People[1].Ammo==squad.People[1].LoadLimit &&
                squad.People[2].Ammo==squad.People[2].LoadLimit,$"AT launches {launches}, withdrew {withdrew}");

            var fallback=RecoverLauncher(game,launcher);
            Check(launcher.Duty==Duty.Waiting && !launcher.Walking && launcher.InTrench &&
                (launcher.Goal-fallback).sqrMagnitude<.25f && (launcher.Position-at).sqrMagnitude>9,
                "idle launcher walked back to the exposed firing point");
            squad.LastOrder=squad.MarchOrder=squad.RunOrder=1;
            launcher.MarchGoal=at;
            Check(launcher.Accept(game.Map,at,1) && launcher.Walking,"launcher refused a new move after recovery");
            for (int i=0;i<100 && launcher.Walking;i++) game.Tick();
            Check(!launcher.Walking && (launcher.Position-at).sqrMagnitude<.1f,"launcher ignored the ordered return");

            launcher.Wound(true,game.Ticks);
            Check(squad.Leader!=launcher && squad.Leader.TargetScore(target,42*42,game.Ticks)==float.MaxValue,
                "changing leaders created a spare launcher");

            foreach (var role in new[]{Role.IFV,Role.Hauler,Role.Ambulance})
            {
                game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                squad=game.StageCheck(1,Role.AntiArmor,at);
                launcher=squad.People[0];
                // The IFV reveal can put the launch on a supply tick, refilling the rocket before inspection.
                squad.Reserve=0;
                // Leave the soft vehicle alive until the launcher has fired.
                squad.People[1].HoldShots();
                squad.People[2].HoldShots();
                target=game.StageCheck(-1,role,at+Vector2.right*(role==Role.IFV ? 42 : 16)).Leader;
                CheckStage.Silence(target);
                if (role==Role.IFV)
                {
                    var truck=game.StageCheck(-1,Role.Hauler,at+new Vector2(16,6)).Leader;
                    target.Team.Isolated=true;
                    // His two mates must lie before he can fire past them.
                    for (int i=0;i<12+Posture.ChangeTicks(Stance.Stand,Stance.Prone);i++) game.Tick();
                    Check(launcher.Target==truck,"hidden IFV displaced a visible truck");
                    target.Team.Isolated=false;
                    launcher.NextCheck=game.Ticks+1;
                }
                int ammo=launcher.BlastAmmo;
                bool fired=false;
                int deadline=12+Posture.ChangeTicks(Stance.Stand,Stance.Prone)+launcher.ATWeapon.SettleTicks;
                for (int i=0;i<deadline && !fired;i++)
                {
                    game.Tick();
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=1 || shot.Shooter!=squad.Id || shot.Slot!=launcher.Slot) continue;
                        var pose=new Motion(launcher,1,game.Ticks);
                        Check(i+1>=launcher.ATWeapon.SettleTicks && launcher.Target==target && shot.Weapon==Weapon.Launcher && pose.Firing &&
                            pose.Stance==Stance.Crouch && pose.Speed<.22f && launcher.BlastAmmo==ammo-1,
                            $"launcher fired at the wrong vehicle or before settling against {role}");
                        fired=true;
                    }
                }
                Check(fired && launcher.ThrowUntil==0,$"no automatic rocket against {role}");
            }

            // Down under fire he stays down until it lets up. Then he comes up once, for his shot.
            game=new Skirmish(flat);
            squad=game.StageCheck(1,Role.AntiArmor,at);
            launcher=squad.People[0];
            squad.People[1].HoldShots();
            squad.People[2].HoldShots();
            target=game.StageCheck(-1,Role.IFV,at+Vector2.right*42).Leader;
            CheckStage.Silence(target);
            for (int i=0;i<60 && launcher.Target!=target;i++) game.Tick();
            launcher.Change=new(launcher.Stance=Stance.Prone);
            launcher.Strain=Laws.Pressure*1.5f;
            int rises=0, loaded=launcher.BlastAmmo;
            for (int i=0;i<200 && launcher.BlastAmmo==loaded;i++)
            {
                bool lying=launcher.Stance==Stance.Prone;
                game.Tick();
                if (!lying || launcher.Stance==Stance.Prone) continue;
                Check(!launcher.UnderPressure,"a launcher man got up for his shot while still under fire");
                ++rises;
            }
            Check(rises==1 && launcher.BlastAmmo<loaded,$"a launcher man under fire got up {rises} times and fired {loaded-launcher.BlastAmmo} rockets");

            // Beside a wall there is room to lie one way and none another. Shot at from here and from there he doesn't go down and up again.
            var foundry=Vale.Load(District.Foundry);
            int tight=0;
            for (int index=0;index<12;index++)
            {
                // A battle of his own for each man: after some minutes the enemy's column is at the wall and he fights it.
                game=new Skirmish(foundry,CheckStage.InTheYard());
                var house=game.Structures.Where(b => !b.Collapsed).ElementAt(index);
                var along=(house.Corner(1)-house.Corner(0)).normalized;
                var off=Vector2.Perpendicular(along);
                if (Vector2.Dot(off,house.Center-house.Corner(0))>0) off=-off;
                var spot=(house.Corner(0)+house.Corner(1))*.5f;
                for (int i=0;i<20 && !game.Map.Routes.OpenSegment(spot,spot+off,Travel.Foot);i++) spot+=off*.1f;
                if (!game.Map.Routes.OpenSegment(spot,spot+off,Travel.Foot)) continue;
                squad=game.StageCheck(1,Role.Line,spot);
                var man=squad.People[0];
                man.Position=man.Previous=man.Goal=spot;
                foreach (var p in squad.People) { p.HoldShots(); p.Facing=p.PreviousFacing=along; }
                game.Transmit(squad,Intent.Hold,spot,"Hold");
                int drops=0;
                for (int i=0;i<800;i++)
                {
                    if (i%80==0) man.Suppress(spot+(i%160==0 ? along : off)*60,.05f,game.Ticks);
                    var before=man.Stance;
                    game.Tick();
                    if (before!=Stance.Prone && man.Stance==Stance.Prone) ++drops;
                }
                if ((man.Position-spot).sqrMagnitude>1) continue;
                Check(drops<=1,$"a man at the wall of {house.Model} lay down {drops} times in 40 s");
                ++tight;
            }
            Check(tight>=4,$"only {tight} men stayed at their wall");

            game=new Skirmish(flat);
            squad=game.StageCheck(1,Role.AntiArmor,at);
            var escort=game.StageCheck(-1,Role.Line,at+Vector2.right*28);
            escort.People.HoldShots();
            bool gun=false,rifle=false;
            // A masked escort finishes going down before he gets a knee under him to fire.
            int search=Mathf.Max(Search(squad.People[1],escort.Leader),Search(squad.People[2],escort.Leader));
            int coverBy=search+50;
            for (int i=0;i<coverBy;i++)
            {
                game.Tick();
                if (squad.People[1].Change.From==Stance.Prone && squad.People[1].Stance==Stance.Crouch)
                    coverBy=search+50+Posture.ChangeTicks(Stance.Prone,Stance.Crouch);
                foreach (var shot in game.Shots)
                    if (shot.Side>0)
                    {
                        gun|=shot.Weapon==Weapon.Machinegun;
                        rifle|=shot.Weapon==Weapon.Rifle;
                    }
            }
            Check(gun && rifle && squad.People[0].BlastAmmo==squad.Stats.ShoulderLoad(squad.Equipment,0),$"AT escorts did not cover the launcher, MG {gun}, rifle {rifle}, missiles {squad.People[0].BlastAmmo}");
        }

        static ShotPath SameShot(Battlefield map,Vector3 from,Vector3 to,bool rocket=false)
        {
            var found=ShotPath.First(map,from,to,rocket);
            var all=ShotPath.First(map,from,to,rocket,map.Structures);
            Check(found.Wall==all.Wall && found.Point.Equals(all.Point) && found.Normal.Equals(all.Normal) &&
                found.Bend.Equals(all.Bend) && found.Anchored==all.Anchored,
                $"{map.Layout.Id} shot candidates changed contact {from} -> {to}, rocket {rocket}");
            return found;
        }

        // On Red Salt a shot stops at the deck, the parapet and the stair head, and at nothing above them.
        static void FlatRoofs(Vale flat,Vector2 at)
        {
            foreach (var (model,roof) in ShotPath.FlatRoofs)
            {
                if (!Structure.DesertHouses.Contains(model)) continue;
                var map=new Battlefield(flat);
                // Some addresses have a walkable terrace instead, which other checks cover.
                Structure house;
                do house=new Structure(map.Structures.Count,model,"House",at+=Vector2.right*.1f,37,4,map.Routes,desert:true);
                while (house.HasTerrace);
                map.Structures.Add(house);
                map.Silhouette(house);
                float deck=map.Natural(at)+(house.Plan?.top ?? (house.TwoStorey ? 5.75f : 3.4285f))+ShotPath.FlatDeck;
                Structure Along(float x,float rise) => SameShot(map,house.ToWorld(new Vector2(x,-12)).World(deck+rise),
                    house.ToWorld(new Vector2(x,12)).World(deck+rise)).Wall;
                Check(Mathf.Abs(roof.lost.xMax-house.Half.x)<.001f && Mathf.Abs(roof.lost.yMin+house.Half.y)<.001f,
                    model+" lost roof corner ends short of the walls");
                float clear=roof.lost.center.x, whole=-house.Half.x*.5f;
                Check(Along(clear,ShotPath.FlatParapet-.05f)==house && Along(whole,ShotPath.FlatParapet-.05f)==house,
                    model+" let a shot through its parapet");
                foreach (float x in new[]{clear,whole})
                {
                    bool stairs=x>roof.low.x && x<roof.high.x;
                    Check(Along(x,ShotPath.FlatParapet+.05f)==(stairs ? house : null),
                        model+(stairs ? " let a shot through its stair head" : " stopped a shot in the air above its flat roof"));
                }
                var down=house.ToWorld(roof.lost.center);
                Check(SameShot(map,down.World(deck+6),down.World(deck-.1f)).Wall==house,model+" has no deck");
                house.Integrity=.49f;
                Check(house.Damaged && house.RoofRemains && SameShot(map,down.World(deck+6),down.World(deck-.1f)).Wall==null,
                    model+" kept the deck over its lost corner");
            }
        }

        internal static void ShotCandidates(Battlefield map)
        {
            foreach (var b in map.Structures)
            {
                var start=b.ToWorld(new Vector2(-28,-19));
                var end=b.ToWorld(new Vector2(28,19));
                var a=start.World(map.Natural(start)+1.4f);
                var z=end.World(map.Natural(end)+1.4f);
                SameShot(map,a,z);
                SameShot(map,z+Vector3.up*3,a+Vector3.up*3,true);
            }
        }

        static void ShotContacts(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var house=new Structure(map.Structures.Count,"Farm","House",at,37,4,map.Routes);
            map.Structures.Add(house);
            map.Silhouette(house);
            Vector3 P(float x,float z,float y=1.8f) => house.ToWorld(new Vector2(x,z)).World(y);
            void Sight(Vector3 a,Vector3 b,bool clear)
            {
                Check(map.ClearSight(a.Ground(),a.y,b.Ground(),b.y)==clear &&
                    map.ClearSight(b.Ground(),b.y,a.Ground(),a.y)==clear &&
                    map.ClearViewAt(b.Ground(),b.y,a.Ground(),a.y)==clear && map.ClearWalls(a,b)==clear &&
                    ShotPath.Crosses(map,house,a,b)!=clear,"sight and fire disagreed at stage "+house.Stage);
            }
            Sight(P(-5,0,6.45f),P(5,0,6.45f),false);
            Sight(P(-5,-2.65f,6.45f),P(5,-2.65f,6.45f),true);
            Sight(P(0,-8),P(0,-2.5f),false);
            ShotPath Front(float y) => SameShot(map,P(1,-4,y),P(1,-2.75f,y));
            var timber=Front(3.175f);
            Check(timber.Wall==house && timber.Material==CoverMaterial.Timber && (timber.Point-P(1,-2.93f,3.175f)).magnitude<.001f &&
                Vector3.Dot(timber.Normal,(P(1,-4,3.175f)-timber.Point).normalized)>.999f &&
                (Front(3.07f).Point-P(1,-2.85f,3.07f)).magnitude<.001f &&
                (Front(3.26f).Point-P(1,-2.85f,3.26f)).magnitude<.001f,
                "floor timber buried the impact or extended onto adjacent plaster");
            // This diagonal clips only the timber return. It misses the masonry underneath.
            var front=P(2.5f,-3.25f,3.175f);
            var flank=P(3.15f,-2.6f,3.175f);
            Sight(front,flank,false);
            Check((SameShot(map,front,flank).Point-P(2.82f,-2.93f,3.175f)).magnitude<.001f &&
                (SameShot(map,flank,front).Point-P(2.925f,-2.825f,3.175f)).magnitude<.001f,
                "a glancing shot missed the front or side of the timber return");
            Check(SameShot(map,P(-25,0),P(9,0)).Wall==house,"missing first house before construction");
            // A reverse query over the same cells must leave the live traversal intact.
            foreach (var room in map.ShotCandidates(P(-25,0).Ground(),P(9,0).Ground()))
                if (room==house) Check(SameShot(map,P(9,0),P(-25,0)).Wall==house,"reverse trace lost the house");
            var barn=new Structure(map.Structures.Count,"Barn","Barn",house.ToWorld(new Vector2(-14,-.8f)),37,5,map.Routes);
            map.Structures.Add(barn);
            Check(SameShot(map,P(-25,0),P(9,0)).Wall==barn,"the cached rectangle missed new construction");
            bool Stops(Vector3 a,Vector3 b) => ShotPath.Crosses(map,house,a,b);
            Check(!Stops(P(-5,-2.65f,6.45f),P(5,-2.65f,6.45f)) &&
                Stops(P(-5,0,6.45f),P(5,0,6.45f)),"a gable lost its peak or blocked beside the roof");
            var incline=SameShot(map,P(1,-5,6.4f),P(1,0,6.4f));
            Check(incline.Wall==house && incline.Normal.y>.85f && incline.Normal.y<.95f &&
                house.ToLocal(incline.Point.Ground()).y is >-1.8f and <-1.5f,"shot missed the inclined front roof");
            var descending=SameShot(map,P(2.3f,-2,9),P(2.3f,-2,5),true);
            Check(descending.Wall==house && descending.Point.y is >6.1f and <6.4f &&
                (ShotPath.At(P(2.3f,-2,9),P(2.3f,-2,5),ShotPath.Arc(Vector3.down*4),descending.Time)-
                    descending.Point).magnitude<.001f,"rocket crossed a slope on its chord");
            Check(Stops(P(1,-10),P(1,-2)) && !Stops(P(1,-10),P(1,-3)),"wall missed or extended past the endpoint");
            Check(!Stops(P(1.947f,-10),P(1.947f,-2.5f)) && !Stops(P(1.947f,-2.5f),P(1.947f,-10)) &&
                Stops(P(1.947f,-10,.99f),P(1.947f,-2.5f,.99f)),"window or sill blocked the wrong ray");
            var street=P(1.947f,-10).Ground();
            var hint=default(Battlefield.SightHint);
            bool Through(float y)
            {
                var end=P(1.947f,-2.25f,y);
                bool clear=!Stops(street.World(y),end);
                Check(map.ClearGroundSight(street,y,0,end.Ground(),y,0,ref hint)==clear,
                    "Moving sight disagreed with a live shot through the same window");
                return clear;
            }
            float standing=Skirmish.BodyHeight(null,street,true,Stance.Stand);
            CoverMaterial Surface(float y) => ShotPath.First(map,street.World(y),P(1.947f,-2.25f,y)).Material;
            Check(Surface(.99f)==CoverMaterial.Stone,"sill lost masonry contact");
            Check(Through(standing) &&
                !Through(Skirmish.BodyHeight(map,street,true,Stance.Crouch)) &&
                Through(Skirmish.BodyHeight(map,street,false,Stance.Crouch)),"reported heights missed the bare sill");
            house.Fortification=1;
            Check(!Through(standing) && Through(1.8f) && Surface(standing)==CoverMaterial.None,
                "sandbags missed the sill, sealed the window or reflected like masonry");
            house.Fortification=Structure.Fortified;
            Check(!Through(1.8f) && Through(1.64f) && Surface(1.8f)==CoverMaterial.None,
                "window boards missed the firing slit or reflected like masonry");
            house.Fortification=0;
            Check(Through(standing),"removed boards still screened the window");
            Check(!Stops(P(1.6f,-10,4.7f),P(1.6f,-2.5f,4.7f)) && Stops(P(0,-10,4.7f),P(0,-2.5f,4.7f)) &&
                Stops(P(1.6f,-2,4.7f),P(1.6f,-2)),"upper sash, plaster or floor missing");
            var near=SameShot(map,P(-25,0),P(9,0));
            var through=SameShot(map,P(-25,.8f),P(9,.8f));
            Check(near.Wall==barn && through.Wall==house &&
                (through.Point-P(-house.Half.x,.8f)).magnitude<.001f,"did not take the first solid across two houses");
            var shell=new Shot(P(-25,0),near.Point,1,0,false,true,Weapon.Cannon,Strike.Wall,path:near);
            var tip=P(-24,1);
            var launch=FieldView.Departure(shell,P(-23,1),ref tip);
            Check((launch-P(-23,0)).magnitude<.001f && (tip-P(-24,0)).magnitude<.001f,
                "turning barrel moved the tracer or muzzle flash through a corner");
            tip=P(-14,0);
            Check(FieldView.Departure(shell,tip,ref tip)==shell.Muzzle && tip==shell.Muzzle,
                "barrel protruding past a wall fired from its far side");
            house.Integrity=.74f;
            Check(Stops(P(2.3f,-8,4.5f),P(2.3f,-2.5f,4.5f)),"chip removed a wall early");
            Check(Stops(P(0,-8),P(0,-2.5f)),"distant chip removed the front door");
            house.BreakOrigin=house.Doorway;
            Check(!Stops(P(0,-8),P(0,-2.5f)),"lost door still stopped a shot");
            Sight(P(0,-8),P(0,-2.5f),true);
            house.Integrity=.49f;
            Sight(front,flank,true);
            Check(SameShot(map,front,flank).Passed && Front(3.175f).Point.Equals(timber.Point),
                "the breach retained a broken beam or removed its surviving span");
            Sight(P(2.3f,-8,4.5f),P(2.3f,-2.5f,4.5f),true);
            Sight(P(1,-8),P(1,-2.5f),false);
            Sight(P(1,0,9),P(1,0,5),false);
            Check(!Stops(P(2.3f,-2,9),P(2.3f,-2,5)) && Stops(P(2.3f,2,9),P(2.3f,2,5)),
                "torn front roof blocked an opening or lost the rear pitch");
            Check(!Stops(P(2.3f,-8,4.5f),P(2.3f,-2.5f,4.5f)) && Stops(P(1,-8),P(1,-2.5f)),
                "broken corner or surviving jamb disagreed with damaged shell");
            Check(Stops(P(1,0,9),P(1,0,5)),"damage dropped the roof early");
            house.Integrity=.24f;
            Sight(P(-5,0,6.45f),P(5,0,6.45f),true);
            Sight(P(1,0,9),P(1,0,5),true);
            Sight(P(1,-8),P(1,-2.5f),false);
            Check(!Stops(P(1,0,9),P(1,0,5)) && Stops(P(1,-8),P(1,-2.5f)),
                "roof loss kept a ceiling or removed a standing wall");
            house.Integrity=0;
            // Over the heap a shot is free, even where a stump of the wall stands out of it. Through the heap it is not.
            float heap=house.Heap.Top, above=heap+1.4f;
            Check(SameShot(map,P(1,-8,above),P(1,8,above)).Wall==null &&
                SameShot(map,P(1,-8,.7f*heap),P(1,8,.7f*heap)).Wall==house,
                "collapse left a tall wall or lost rubble");
            var cleared=ShotPath.Remaining(map,P(9,0,above),P(-25,0,2.2f),true,.1f,0);
            Check(cleared.Wall==barn,"rocket stopped at a collapsed house");
            house.Integrity=1;
            Sight(front,flank,false);
            Sight(P(-5,0,6.45f),P(5,0,6.45f),false);
            Sight(P(0,-8),P(0,-2.5f),false);
            var past=ShotPath.Remaining(map,P(9,0,above),P(-25,0,2.2f),true,.55f,0);
            Check(past.Wall==barn && past.Point.Equals(cleared.Point) && past.Bend.Equals(cleared.Bend),
                "repaired wall behind a rocket changed its remaining arc");
            Check(Stops(P(2.3f,-8,4.5f),P(2.3f,-2.5f,4.5f)),"repair did not restore plaster");
            var arcStart=P(-14,-20,4);
            var arcEnd=P(-14,20,4);
            Check(SameShot(map,arcStart,arcEnd).Wall==barn && SameShot(map,arcStart,arcEnd,true).Wall==null &&
                ShotPath.Crosses(map,barn,arcStart,arcEnd) && !ShotPath.Crosses(map,barn,arcStart,arcEnd,true),
                "rocket hit the obstacle under its arc");
            // At half flight the rocket has covered .41 of the horizontal leg.
            var start=new Vector3(16.4f,1,at.y+35);
            var end=start-Vector3.right*40;
            var exit=ShotPath.First(map,start,end,true);
            Check(exit.Outside && exit.Passed && Mathf.Abs(exit.Point.x)<.01f && Mathf.Abs(exit.Point.y-2.65f)<.01f,
                "rocket left the map on its chord");
            var full=new Shot(start,end,1,0,false,true,Weapon.Launcher,Strike.Pass);
            var cut=new Shot(start,exit.Point,1,0,false,true,Weapon.Launcher,Strike.Pass,path:exit);
            var posed=start+Vector3.forward;
            tip=posed;
            Check(FieldView.Departure(full,posed,ref tip)==posed && tip==posed &&
                FieldView.Departure(cut,posed,ref tip)==start && tip==start,"rocket departed off its clear path");
            var history=new (int Stamp,Vector3 Point)[Shot.RetentionTicks+1];
            history[0]=(1,posed);
            var unseen=new Shot(start,end,1,0,false,false,Weapon.Launcher,Strike.Pass);
            Check(FieldView.RecordedLaunch(full,null,history)==posed && FieldView.RecordedLaunch(cut,null,history)==start &&
                FieldView.RecordedLaunch(unseen,null,history)==start,"lost sight moved the rocket or exposed an unseen launch");
            history[0]=(history.Length+1,posed);
            Check(FieldView.RecordedLaunch(full,null,history)==start,"rocket took another round's departure");
            Check((FieldEffects.RocketPoint(full,.25f)-FieldEffects.RocketPoint(cut,.5f)).magnitude<.01f,
                "rocket regained lift after clipping");
            ShotPath Descend(Vector3 origin) => ShotPath.First(map,origin,origin+Vector3.right*40-Vector3.up*2,true);
            var landing=Descend(start+Vector3.forward*5);
            Check(!landing.Passed && landing.Ground && Mathf.Abs(landing.Point.y)<.01f &&
                landing.Point.x>start.x+30,"missed rocket landed before descending");

            void Apertures(string model)
            {
                var room=new Structure(0,model,model,at,113,4,map.Routes);
                for (int level=0;level<=Structure.Fortified;level++)
                for (int i=0;i<room.Holders.Length;i++)
                {
                    if (!room.HasPort(i)) continue;
                    room.Fortification=level;
                    float y=map.SightBase(room.Port(i),room)+room.Floor+room.Storey(i)+room.PortHeight(i);
                    var port=room.Port(i).World(y);
                    var normal=room.Facing(i).World(0);
                    var inRoom=room.PortOrigin(i).World(y);
                    var outside=port+normal*5;
                    Check(!ShotPath.Crosses(map,room,inRoom,outside) && !ShotPath.Crosses(map,room,outside,inRoom),
                        $"{model} post {i} blocked at fortification {level}");
                }
            }
            foreach (var plan in Architecture.Plans.buildings) Apertures(plan.name);
            foreach (var model in new[]{"Farm","Mill","Barn","Hangar","Bunker","MGNest","Outpost"})
                Apertures(model);
        }

        static void RoofOpening(Vale flat)
        {
            var map=new Battlefield(flat);
            foreach (var (model,x,z) in new[]{
                ("Inn",Architecture.Find("Inn").x+.12f,-3.81f),("Chapel",2.5f,-2.5f),("Lodge",Architecture.Find("Lodge").x-.96f,-2.2f),("Bakery",2.05f,-1.95f),
                ("Drapers",Architecture.Find("Drapers").x-.18f,-2.68f),("TownHall",3.2f,-2.86f),("Schoolhouse",2.5f,-2.75f),("Creamery",1.7f,-1.65f),
                ("LoomWorks",2.86f,-4.8f),("GoodsHall",2.34f,-4.35f),("Smithy",2.7f,-2.3f)})
            {
                int id=map.Structures.Count;
                var b=new Structure(id,model,model,new Vector2(45+id*16,48),113,4,map.Routes);
                map.Structures.Add(b);
                var point=b.ToWorld(new Vector2(x,z));
                var start=point.World(b.Plan.top+4);
                var end=point.World(b.Plan.top+.04f);
                var hit=SameShot(map,start,end);
                var toss=ShotPath.Toss(map,start,end,Vector3.up*14);
                Check(hit.Wall==b && hit.Normal.y>0 && toss.Wall==b && (hit.Point-toss.Point).magnitude<.001f &&
                    ShotPath.Crosses(map,b,start,end,true),
                    "descending shot and throw disagreed at the rotated roof edge on "+model);
                if (model=="Inn")
                {
                    var outside=b.ToWorld(new Vector2(x+.4f,z));
                    Check(!b.Contains(point) && !SameShot(map,outside.World(start.y),outside.World(end.y)).Blocked,
                        "overhanging eave stopped shots beyond the gallery");
                }
                b.Integrity=.42f;
                Check(!SameShot(map,start,end).Blocked && !ShotPath.Crosses(map,b,start,end,true),
                    "roof sealed the torn corner on "+model);
                b.Integrity=1;
                Check(SameShot(map,start,end).Point.Equals(hit.Point),"repair did not restore the roof on "+model);
            }
            foreach (var model in new[]{"PostOffice","Farm"})
            {
                var room=new Structure(3,model,model,new Vector2(45,48),113,4,map.Routes);
                Check(room.HasTerrace,"expected a residential or commercial terrace");
                float deck=room.Floor+room.RoofLevel;
                Vector3 P(float x,float y) => room.ToWorld(new Vector2(x,.85f)).World(deck+y);
                var above=P(-.26f,1);
                var below=P(-.26f,-.55f);
                foreach (float integrity in new[]{1f,.42f,.18f})
                {
                    room.Integrity=integrity;
                    Check(!ShotPath.Crosses(map,room,above,below) && !ShotPath.Crosses(map,room,below,above) &&
                        ShotPath.Crosses(map,room,P(.26f,1),P(.26f,-.55f)),"stairwell sealed or mirrored on "+model);
                    var stairs=ShotPath.Toss(map,above,P(-.26f,-2),Vector3.up*14,new(){room});
                    Check(stairs.Wall==room && stairs.Material==CoverMaterial.Stone && stairs.Normal==Vector3.up && stairs.Point.y<below.y,
                        "throw stopped on an empty hatch or passed the stairs on "+model);
                }
            }
        }

        static int SeatCrew(Battlefield map,Structure room,params Person[] crew)
        {
            int tick=0;
            foreach (var p in crew)
            {
                p.Position=p.Previous=room.Door;
                Check(p.Hold(map,room,1),"crew refused "+room.Model);
                for (int i=0;i<500 && !p.AtPost;i++) p.Step(map,++tick);
                Check(p.AtPost,"crew did not reach "+room.Model);
            }
            return tick;
        }

        static void BunkerContact(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var bunker=new Structure(map.Structures.Count,"Bunker","Post",at,37,4,map.Routes,at-Vector2.up*10);
            map.Structures.Add(bunker);
            Vector3 P(float x,float z) => bunker.ToWorld(new Vector2(x,z)).World(.78f);
            foreach (float x in new[]{-1.05f,0,1.05f,.52f})
            {
                var hit=ShotPath.First(map,P(x,8),P(x,0));
                float depth=x==.52f ? 1.795f : 1.68f;
                // The back wall is tested first. A jamb must still win the nearer impact.
                Check(ShotPath.Crosses(map,bunker,P(x,8),P(x,1.74f))==(x==.52f) &&
                    hit.Wall==bunker && hit.Normal.y==0 && (hit.Point-P(x,depth)).sqrMagnitude<.000001f,
                    "bunker slit lost its recess or opened through the wall");
            }
            var a=P(0,10);
            var b=P(0,0);
            var bend=Vector3.up*14;
            var toss=ShotPath.Toss(map,a,b,bend);
            Check(toss.Wall==bunker && toss.Normal==Vector3.up && Mathf.Abs(toss.Point.y-1.3f)<.001f &&
                (ShotPath.At(a,toss.Point,toss.Bend,.5f)-ShotPath.At(a,b,bend,toss.Time*.5f)).sqrMagnitude<.000001f,
                "descending grenade used the rocket clock or gained a second lift");

            var crew=game.StageCheck(1,Role.AntiArmor,bunker.Door).People;
            int tick=SeatCrew(map,bunker,crew[0],crew[1]);
            var visitor=game.StageCheck(-1,Role.Line,P(0,30).Ground()).Leader;
            visitor.Position=P(0,30).Ground();
            var tank=game.StageCheck(-1,Role.Tank,P(0,36).Ground()).Leader;
            tank.Position=P(0,36).Ground();
            var truck=game.StageCheck(1,Role.Hauler,P(0,17).Ground()).Leader;
            truck.Facing=(P(1,0).Ground()-at).normalized;
            // Its last axle crosses the gun's line. Ahead of the wheels a low shot passes under the frame.
            truck.Position=P(0,17).Ground()+truck.Facing*(AxleLayout.For(truck.Team.Stats).Rear+.7f);
            var gun=new Look(crew[1],tick);
            var launcher=new Look(crew[0],tick);
            Check(gun.Spot(map,visitor,visitor.Aperture,out bool held,game) && held &&
                launcher.Spot(map,tank,tank.Aperture,out bool blocked,game) && !blocked,
                "the bunker shot missed a crossing plate or the rocket lost its arc");
            truck.Position=P(0,5).Ground();
            Check(launcher.Spot(map,tank,tank.Aperture,out blocked,game) && blocked,"the launcher ignored a plate before the arc rose");
            truck.Position+=truck.Facing*3.5f;
            var aim=visitor.Position.World(Skirmish.BodyHeight(map,visitor));
            Check(!new Look(crew[1],tick,true).Sees(map,truck) && gun.Spot(map,visitor,visitor.Aperture,out held,game) && !held &&
                ShotPath.Crosses(map,truck,bunker.PortOrigin(1).World(.78f),aim,out _),
                "an unseen corner changed the crew's aim or stopped being solid");
            truck.Position+=truck.Facing*5;
            Check(gun.Spot(map,visitor,visitor.Aperture,out held,game) && !held && launcher.Spot(map,tank,tank.Aperture,out blocked,game) && !blocked,
                "the bunker kept a departed hull across both openings");

            // The top and bottom of the slit mask separate strips of a nearby body.
            var muzzle=P(0,1.70f);
            var mark=P(0,2).Ground();
            visitor.Put(mark);
            visitor.Facing=(muzzle.Ground()-mark).normalized;
            visitor.Change=new(visitor.Stance=Stance.Stand);
            float crown=Skirmish.TorsoHeight(true,Stance.Stand)+ShotPath.ChestToCrown;
            float spread=.10f*(2-1.70f)/(ShotPath.BunkerFace-1.70f);
            float expected=ShotPath.VisibleArea(crown-muzzle.y+spread)-ShotPath.VisibleArea(crown-muzzle.y-spread);
            float area=ShotPath.ShelteredArea(map,visitor,muzzle,-visitor.Facing,visitor.Stance,0,ShotPath.StandingArea);
            Check(Mathf.Abs(area-expected)<.001f,"bunker slit lost its opening or exposed the whole man");
        }

        static void NestContact(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var nest=new Structure(map.Structures.Count,"MGNest","Gun",at,37,2,map.Routes,at-Vector2.up*10);
            map.Structures.Add(nest);
            map.Silhouette(nest);
            Vector3 Rim(float z,float y=.65f) => nest.ToWorld(new Vector2(0,z)).World(y);
            var front=SameShot(map,Rim(4),Rim(0));
            // At the mitre the two chord faces meet one projected half-bag beyond the centreline.
            float face=ShotPath.NestRadius+Battlefield.BagHalfWidth/Mathf.Cos(ShotPath.NestTurn*.5f);
            Check(front.Wall==nest && Mathf.Abs(nest.ToLocal(front.Point.Ground()).y-face)<.001f &&
                !map.ClearSight(at,.65f,Rim(4).Ground(),.65f) && SameShot(map,Rim(4,1.2f),Rim(0,1.2f)).Passed,
                "the front bags left a seam or blocked a shot above the rim");
            Check(SameShot(map,Rim(-4),Rim(0)).Passed && SameShot(map,Rim(0),Rim(-4)).Passed &&
                map.ClearSight(Rim(-4).Ground(),.65f,at,.65f) && map.ClearSight(at,.65f,Rim(-4).Ground(),.65f),
                "the open rear or interior of the rotated nest stopped sight or fire");
            var gun=game.StageCheck(1,Role.Guard,nest.Door-Vector2.up*5).Leader;
            Check(gun.Hold(map,nest,1),"gunner refused the nest");
            for (int tick=1;tick<=400 && !gun.AtPost;tick++) gun.Step(map,tick);
            Check(gun.OnGun && gun.Post==0,"guard never reached the central gun");
            var target=game.StageCheck(-1,Role.Line,nest.ToWorld(new Vector2(10,18))).Leader;
            var tip=nest.NestMuzzle.World(map.Natural(at)+nest.PortHeight(gun.Post));
            var shot=game.StageShot(gun,target);
            var flash=tip;
            Check(shot.Weapon==Weapon.Machinegun && shot.Muzzle==tip && FieldView.Departure(shot,tip,ref flash)==tip &&
                flash==tip,"diagonal nest fire left the barrel");
            var port=nest.PortOrigin(gun.Post);
            var plate=(port+tip.Ground())*.5f;
            var truck=game.StageCheck(-1,Role.Hauler,at+Vector2.up*8).Leader;
            truck.Facing=(tip.Ground()-port).normalized;
            truck.Position=plate-truck.Facing*truck.Team.Vehicle.Plates.Hull.min.x;
            var blocked=game.StageShot(gun,target);
            Check(blocked.Muzzle.Ground()==port && blocked.Strike==Strike.Armor &&
                (blocked.Impact.Ground()-plate).sqrMagnitude<.000001f,"fixed barrel skipped a plate between the aperture and tip");
            truck.Wound(false,game.Ticks);
            truck.Scrapped=true;
            Check(game.StageShot(gun,target).Muzzle==tip,"clearing a plate did not restore the fixed barrel");
        }

        static void RuinContact(Vale flat,Vector2 at)
        {
            foreach (var model in new[]{"Farm","Tenement","Bunker","MGNest"})
            {
                var map=new Battlefield(flat);
                var b=new Structure(map.Structures.Count,model,"House",at,113,4,map.Routes);
                map.Structures.Add(b);
                map.Silhouette(b);
                float ground=map.Natural(at), reach=b.Half.y+3;
                bool Stops(float y,float x)
                {
                    var from=b.ToWorld(new Vector2(x,-reach)).World(ground+y);
                    var to=b.ToWorld(new Vector2(x,reach)).World(ground+y);
                    var hit=SameShot(map,from,to);
                    Check(hit.Blocked!=map.ClearSight(from.Ground(),from.y,to.Ground(),to.y) && (!hit.Blocked || hit.Wall==b),
                        $"a shot and a look disagree about {model} at {y} m");
                    return hit.Blocked;
                }
                bool house=b.Shell!=null;
                float high=b.WallHeight*(house ? .6f : 1)-.05f;
                Check(!house || Stops(high,.3f),model+" lost its upper wall");
                b.Integrity=0;
                Check(!Stops(high,.3f),model+" still stops a shot at the height of its upper wall after it fell");
                int low=0;
                for (int i=-5;i<=5;i++) if (Stops(.12f,b.Half.x*i/6)) low++;
                Check(low>=8,$"only {low} of 11 low shots are stopped by the wreck of {model}");
            }
        }

        static void SlopedWorks()
        {
            var slope=CheckTerrain.Open();
            for (int z=135;z<=145;z++)
            for (int x=20;x<=40;x++)
                slope.levels[z*(FieldSize.Standard.Width+1)+x]=checked((short)(200+25*(z-140)));
            var game=new Skirmish(slope);
            var map=game.Map;
            var bunker=new Structure(map.Structures.Count,"Bunker","Post",new Vector2(25,140),37,4,map.Routes);
            map.Structures.Add(bunker);
            var nest=new Structure(map.Structures.Count,"MGNest","Gun",new Vector2(35,140),217,2,map.Routes,new Vector2(35,150));
            map.Structures.Add(nest);
            Vector3 Eye(Structure room,int post)
            {
                var port=room.PortOrigin(post);
                return port.World(map.SightBase(port,room)+room.Floor+room.PortHeight(post));
            }
            var slit=Eye(bunker,1);
            var hit=ShotPath.First(map,slit,bunker.Center.World(slit.y));
            Check(hit.Wall==bunker && Mathf.Abs(bunker.ToLocal(hit.Point.Ground()).y-
                ShotPath.BunkerBack)<.001f,"uphill bunker sight hit the lip of the slit");
            var gun=Eye(nest,0);
            var tip=nest.NestMuzzle.World(map.Natural(nest.Center)+nest.PortHeight(0));
            var low=gun.Ground().World(map.SightBase(gun.Ground(),null)+nest.PortHeight(0));
            Check(ShotPath.Crosses(map,nest,low,tip) && gun.y==tip.y && !ShotPath.Crosses(map,nest,gun,tip),
                "downhill sight sank the gun into the nest wall or raised the ground outside");

            var crew=game.StageCheck(1,Role.Guard,nest.Door).People;
            var flank=crew[1];
            var launcher=game.StageCheck(1,Role.AntiArmor,nest.Door).Leader;
            int tick=SeatCrew(map,nest,crew[0],flank,launcher);
            // The flank guard sees over the bags but the shared barrel points into them.
            var side=Eye(nest,1);
            var visitor=game.StageCheck(-1,Role.Line,nest.Door).Leader;
            // Keep the same bearing and clearance in model space as the full-size rim.
            visitor.Position=nest.ToWorld(new Vector2(-2.5f,-.5f));
            visitor.Stance=Stance.Prone;
            Vector3 Body() => visitor.Position.World(map.SightBase(visitor.Position,null)+Skirmish.BodyHeight(map,visitor));
            var prone=Body();
            CheckLuck.Next(flank,.05f,.05f); // A well aimed round.
            var rim=game.StageShot(flank,visitor);
            Check(!ShotPath.Crosses(map,nest,side,prone) && rim.Muzzle==tip && rim.WallId==nest.Id &&
                rim.Strike==Strike.Wall && !rim.Hit && visitor.Injuries==0,"flank sight bypassed the fixed gun's rim");
            visitor.Stance=Stance.Stand;
            var raised=Body();
            Check(ShotPath.First(map,rim.Muzzle,raised).Passed,"standing above the rim failed to clear the fixed gun");

            // Only the diagonal from seat 1 to the barrel crosses this corner.
            var truck=game.StageCheck(-1,Role.Hauler,nest.Door).Leader;
            // The rearmost part of the truck at the barrel's height.
            float level=tip.y-map.Natural(nest.Center);
            var bed=truck.Team.Vehicle.Plates.Fixed.Where(plate=>plate.min.y<level && plate.max.y>level)
                .OrderBy(plate=>plate.min.x).ThenByDescending(plate=>plate.max.z).First();
            truck.Facing=(nest.ToWorld(Vector2.left)-nest.Center).normalized;
            var corner=nest.ToWorld(new Vector2(-.5f+bed.min.x,1+bed.max.z));
            truck.Position=corner+truck.Facing;
            visitor.Position=nest.ToWorld(new Vector2(0,4));
            flank.Acquire(visitor,tick);
            int reload=flank.NextRound=tick+9, ammo=flank.Ammo;
            flank.Track(map,++tick,game);
            Check(flank.Target==visitor,"a clear flank lost its target during reload");
            truck.Position=corner;
            flank.Track(map,++tick,game);
            Check(flank.Target==null && flank.Seen?.Key==visitor.Key && flank.NextRound==reload && flank.Ammo==ammo &&
                new Look(flank,tick).Spot(map,visitor,visitor.Aperture,out bool held,game) && held &&
                new Look(flank,tick,true).Sees(map,visitor),"a plate kept the lock or erased the report during reload");
            flank.Acquire(truck,tick);
            flank.Track(map,++tick,game);
            Check(flank.Target==truck,"the crossing truck screened itself on a switch");
            truck.Position=corner+truck.Facing;
            flank.Acquire(visitor,tick);
            flank.Track(map,++tick,game);
            Check(flank.Target==visitor && flank.NextRound==reload && flank.Ammo==ammo,
                "the flank stayed blocked or skipped its reload after the truck cleared the gun");
            // A chassis can still enter between the last observation and discharge.
            truck.Position=corner;
            var blocked=game.StageShot(flank,visitor);
            var flash=tip;
            Check(blocked.Muzzle==side && blocked.Strike==Strike.Armor && blocked.Hit &&
                blocked.StruckSide==truck.Team.Side && truck.Mobile && truck.Crew.CabHits==1 && visitor.Injuries==0 &&
                Mathf.Abs(nest.ToLocal(blocked.Impact.Ground()).y-1)<.001f &&
                FieldView.Departure(blocked,tip,ref flash)==side && flash==side,
                "the committed round missed the unarmoured truck or carried through to the visitor");
            // Now aim at the same truck in the same pose. One rifle-calibre round does not stop it.
            var aimed=game.StageShot(flank,truck);
            Check(aimed.Muzzle==side && aimed.Strike==Strike.Armor && aimed.Impact==blocked.Impact &&
                game.StageShot(crew[0],visitor).Muzzle==tip,
                "the corner moved or blocked another seat when the gunner changed targets");
            var tank=game.StageCheck(-1,Role.Tank,nest.ToWorld(new Vector2(4,14))).Leader;
            var rocket=game.StageShot(launcher,tank);
            flash=tip;
            Check(rocket.Weapon==Weapon.Launcher && rocket.Muzzle==Eye(nest,2) && rocket.Bend!=default &&
                FieldView.Departure(rocket,tip,ref flash)==rocket.Muzzle && flash==rocket.Muzzle,
                "the side launcher or its flash moved to the shared gun");
            truck.Position=corner+truck.Facing;
            Check(game.StageShot(flank,visitor).Muzzle==tip,"a departing plate still blocked the shared barrel");

            var at=bunker.ToWorld(Vector2.up);
            var roof=ShotPath.First(map,at.World(map.Natural(at)+5),at.World(map.Elevation(at)));
            Check(roof.Wall==bunker && game.ShellLanding(at,out var surface,launch:true)==roof.Point && surface==bunker &&
                game.Detonate(at)==roof.Point && bunker.PendingDamage>0,
                "bunker burst followed the flue or slope instead of the roof");
            var seat=nest.ToWorld(Vector2.up*.6f);
            Check(game.ShellLanding(seat,out var open).y==map.Natural(nest.Center) && open==nest,
                "an open gun position caught a round above its level deck");
            var nestFront=nest.ToWorld(Vector2.up*ShotPath.NestRadius);
            var bags=game.ShellLanding(nestFront,out var works,launch:true);
            Check(works==nest && bags.y>map.Natural(nest.Center)+1 && game.Detonate(nestFront)==bags && nest.PendingDamage>0,
                "the nest rim sank to the deck or lost the impact");
            bunker.Integrity=0;
            bunker.PendingDamage=0;
            Check(game.Detonate(at).y<roof.Point.y && bunker.PendingDamage==0,
                "the next burst hit a collapsed bunker roof");
        }

        static void LowCover(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var rifle=game.StageCheck(1,Role.Line,at).Leader;
            var target=game.StageCheck(-1,Role.Line,at+Vector2.right*18).Leader;
            rifle.Position=at;
            target.Position=at+Vector2.right*18;
            target.Stance=Stance.Prone;
            var center=at+Vector2.right*9;
            var near=center-Vector2.right*.25f;
            var far=center+Vector2.right*.25f;
            Check(map.ClearSight(at,1.59f,far,.12f) && float.IsNegativeInfinity(map.WallTop(center)) &&
                float.IsNegativeInfinity(map.WallTop(Vector2.left)),"an empty cell reported overhead cover");
            // A shell can burst a step beyond the edge of the map, higher or lower than the ground it rakes.
            foreach (var (inside,way) in new[]{ (new Vector2(at.x,1),Vector2.down),(new Vector2(1,at.y),Vector2.left),
                (new Vector2(at.x,map.Size.Height-1),Vector2.up),(new Vector2(map.Size.Width-1,at.y),Vector2.right) })
            {
                var beyond=inside+2*way;
                Check(map.ClearWalls(inside.World(1),beyond.World(2)) && map.ClearWalls(beyond.World(1),inside.World(2)),
                    "a wall stood beyond the edge of the map");
            }
            map.Fence(Works.Sandbags,center-Vector2.up*4,center+Vector2.up*4);
            float ceiling=map.WallTop(center);
            Check(ceiling>Battlefield.BagHeight &&
                ShotPath.First(map,center.World(ceiling),center.World(.1f)) is { Ground:true, Material:CoverMaterial.Sandbag } &&
                ShotPath.First(map,near.World(ceiling),near.World(.1f)).Passed,
                "the vertical query missed sandbags or filled their whole cell");
            Check(map.ClearSight(at,1.59f,near,.12f) && map.ClearSight(near,.12f,at,1.59f) &&
                !map.ClearSight(at,1.59f,far,.12f) && !map.ClearSight(far,.12f,at,1.59f),
                "the sandbag sight cell hid a grenade on the near side or exposed the far side");
            var from=at.World(Skirmish.BodyHeight(map,rifle));
            var low=target.Position.World(Skirmish.BodyHeight(map,target));
            // Every round has its own dice. Whatever comes in low ends in the bags and leaves the man behind them alone.
            int stopped=0;
            for (int i=0;i<64;i++)
            {
                float strain=target.Strain;
                var shot=game.StageShot(rifle,target);
                bool bags=Mathf.Abs(shot.Impact.x-center.x+.228f)<.001f;
                Check(target.Injuries==0 && (!bags || !shot.Hit && shot.Strike==Strike.Ground &&
                    shot.ImpactNormal==Vector3.left && target.Strain==strain),
                    "a low shot passed through sandbags or pinned a distant target");
                if (bags) ++stopped;
            }
            Check(map.ClearSight(at,1.59f,target.Position,1.59f) && stopped>24,
                $"only {stopped} of 64 rounds at a prone man met the sandbags before him");
            target.Stance=Stance.Stand;
            var raised=target.Position.World(Skirmish.BodyHeight(map,target));
            Check(ShotPath.First(map,from,low).Ground && !ShotPath.First(map,from,raised).Blocked &&
                !ShotPath.First(map,from,low,true).Blocked && !ShotPath.Toss(map,from,low,Vector3.up*14).Blocked,
                "sandbags failed to clear a raised sight line or an arc");
            map.Excavate(at-Vector2.up*3,at+Vector2.up*3);
            var boards=SameShot(map,at.World(1),at.World(-1.2f));
            Check(boards.Ground && Mathf.Abs(boards.Point.y-map.ImpactFloor(at))<.001f &&
                SameShot(map,at.World(1),at.World(Battlefield.BoardLevel+.01f)).Passed &&
                map.ImpactFloor(at+Vector2.right)==map.Elevation(at+Vector2.right),
                "a descending round missed the boards or met a raised bank");
            var lip=ShotPath.First(map,at.World(map.Elevation(at)+.6f),raised);
            Check(lip.Ground && lip.Point.x>at.x && lip.Point.x<at.x+2 &&
                Mathf.Abs(lip.Point.y-map.Elevation(lip.Point.Ground()))<.01f,"a round skipped the trench bank");

            rifle.Previous=rifle.Position=at;
            rifle.Facing=Vector2.up;
            rifle.Stance=Stance.Crouch;
            rifle.LookUntil=rifle.FireUntil=0;
            float Height() => map.Elevation(at)+Skirmish.BodyHeight(map,rifle,game.Ticks);
            bool Clips() => ShotPath.Remaining(map,(at-Vector2.up).World(.29f),(at+Vector2.up).World(.29f),
                false,0,0,game,target:rifle,checkTarget:true).Contact==rifle;
            Check(Mathf.Abs(Height()-Battlefield.BoardLevel-1.02f)<.001f && !Clips() &&
                map.BoardLift(at+Vector2.right)==0,"duckboards raised a resting rifle or the bank");
            rifle.FireUntil=game.Ticks+2;
            Check(Mathf.Abs(Height()-Battlefield.BoardLevel-1.38f)<.001f && Clips(),
                "the raised trench watch did not meet the arriving round");
            rifle.Stance=Stance.Prone;
            Check(Mathf.Abs(Height()-Battlefield.BoardLevel-.37f)<.001f && !Clips(),
                "the prior firing gesture held a prone rifle above the boards");

            var joint=at+new Vector2(42,14);
            var axis=new Vector2(.6f,.8f);
            var across=Vector2.Perpendicular(axis);
            map.BlockLine(Works.Sandbags,joint-axis*32,joint);
            Vector3 P(float along,float offset) => (joint+axis*along+across*offset).World(1);
            var a=P(.3f,-4);
            var b=P(.3f,4);
            Check(ShotPath.First(map,a,b).Passed,"an unfinished wall blocked its future extension");
            map.BlockLine(Works.Sandbags,joint,joint+axis*.6f);
            var front=ShotPath.First(map,a,b);
            var back=ShotPath.First(map,b,a);
            Check(front.Ground && back.Ground && (front.Point-P(.3f,-.228f)).sqrMagnitude<.000001f &&
                (back.Point-P(.3f,.228f)).sqrMagnitude<.000001f && ShotPath.First(map,a,b,true).Passed &&
                ShotPath.First(map,P(2.45f,-1),P(2.45f,1)).Anchored,
                "the last rotated segment lost a face, the barrel margin or overhead clearance");
            var clear=P(.62f,-4);
            var end=P(.62f,4);
            Check(!map.ClearSight(a.Ground(),1,b.Ground(),1) && map.ClearSight(clear.Ground(),1,end.Ground(),1),
                "sight and fire disagreed at the end of a rotated wall");
            map.BlockRect(joint,0,4,4);
            Check(!map.ClearSight(clear.Ground(),1,end.Ground(),1) && map.ClearWalls(clear,end) && !map.ClearWalls(a,b) &&
                map.ClearWalls(clear-Vector3.up*2,end-Vector3.up*2),"dust treated a sight obstacle or terrain as masonry");
        }

        static void TrenchParapets(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            for (int i=0;i<28;i++) map.Excavate(at+Vector2.right*i,at+Vector2.right*(i+1));
            // Find an actual staggered upper course, away from the end caps.
            TrenchBanks.Sack upper=default;
            foreach (var batch in map.Banks.Batches)
            foreach (var cut in batch.Cuts)
            foreach (var bag in cut.Bags)
                if (bag.At.x>at.x+3 && bag.At.x<at.x+25 && bag.At.y>upper.At.y) upper=bag;
            Check(upper.At.y>.31f,"the long trench had no stacked parapet");
            var outward=Vector2.up*Mathf.Sign(upper.At.z-at.y);
            var a=upper.At-outward.World(0)*.6f;
            var b=upper.At+outward.World(0)*.6f;
            bool Sees(Vector3 p,Vector3 q) => map.ClearSight(p.Ground(),p.y-map.Elevation(p.Ground()),
                q.Ground(),q.y-map.Elevation(q.Ground()));
            var hit=SameShot(map,a,b);
            Check(hit.Ground && hit.Normal.y==0 && !Sees(a,b) && !Sees(b,a) && !map.ClearWalls(a,b) &&
                SameShot(map,a+Vector3.up,b+Vector3.up).Passed &&
                ShotPath.Toss(map,a,b,Vector3.up*14).Passed,"parapet lost its upper course or stopped a clear arc");
            var foot=new Vector2(upper.At.x,at.y);
            map.Excavate(foot,foot+outward*5);
            Check(SameShot(map,a,b).Passed && Sees(a,b) && Sees(b,a) && map.ClearWalls(a,b),
                "a new junction left an invisible parapet or stale sight result");

            // One course straddles two sight tiles. Only its right cell overlaps the next bank.
            var stack=new TrenchBanks.Cut();
            var neighbor=new TrenchBanks.Cut();
            TrenchBanks.Sack Course(float y,float x=64) => new(new Vector3(x,y,160.5f),Vector2.right,.27f,0,.065f,.15f,0);
            var left=new Vector2(63.88f,160.5f);
            var right=new Vector2(64.12f,160.5f);
            bool Lane(Vector2 through,float y,bool clear)
            {
                var p=(through-Vector2.up).World(y);
                var q=(through+Vector2.up).World(y);
                return Sees(p,q)==clear && Sees(q,p)==clear && map.ClearWalls(p,q)==clear;
            }
            map.SetBank(stack,new(){Course(.29f),Course(.44f)});
            map.SetBank(neighbor,new(){Course(.32f,64.5f)});
            Check(Lane(left,.44f,false) && Lane(right,.44f,false),"a stacked course missed one side of a sight tile");
            map.SetBank(stack,new(){Course(.29f)});
            Check(Lane(left,.44f,true) && Lane(right,.44f,true) && Lane(right,.29f,false) &&
                Mathf.Abs(map.WallTop(left)-.356f)<.0001f && Mathf.Abs(map.WallTop(right)-.386f)<.0001f,
                "lowering one course left its old top or lost the overlapping bank");
            map.SetBank(stack,new(){Course(.29f,63.7f)});
            Check(Lane(left,.29f,false) && Lane(right,.29f,true),"a shortened course closed the junction");
            map.SetBank(stack,new(){Course(.29f),Course(.44f)});
            Check(Lane(left,.44f,false) && Lane(right,.44f,false),"restoring the upper course left a clear tile");
            map.SetBank(stack,new());
            Check(float.IsNegativeInfinity(map.WallTop(left)) && Lane(right,.29f,true) && Lane(new Vector2(64.5f,160.5f),.32f,false),
                "opening the junction retained an old wall or erased the neighboring bank");
            map.SetBank(neighbor,new());
            Check(float.IsNegativeInfinity(map.WallTop(right)),"a retired bank left a duplicate in the shared cell");

            var center=at+Vector2.right*120;
            const float yaw=37;
            game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=center,End=center,Yaw=yaw });
            var ring=map.Structures[^1];
            Vector2 Post(int i) => Skirmish.PostRingPoint(center,yaw,i);
            Check(ring.Capacity==Skirmish.PostRingSides/2,"the ring lost an occupied firing position");
            for (int i=0;i<ring.Capacity;i++)
            {
                var seat=ring.PortOrigin(i);
                var outside=seat+ring.Facing(i)*20;
                float height=Skirmish.BodyHeight(map,outside,true,Stance.Stand);
                var rifle=seat.World(map.SightBase(seat,ring)+ring.PortHeight(i));
                var target=outside.World(map.Elevation(outside)+height);
                Check(Look.Through(map,ring,i,outside,height) &&
                    map.ClearSight(outside,height,seat,ring.PortHeight(i),null,ring) &&
                    SameShot(map,rifle,target).Passed && SameShot(map,target,rifle).Passed,
                    $"outpost bags sealed the raised firing lane at seat {i}");
            }
            var crew=game.StageCheck(1,Role.Line,ring.Door).People;
            var guard=crew[1];
            int tick=SeatCrew(map,ring,crew[0],guard);
            // The rest of the squad still stands at the door. Nobody shoots past them.
            foreach (var p in crew) if (!p.AtPost) p.Put(center-ring.Facing(guard.Post)*30);
            var origin=ring.PortOrigin(guard.Post);
            var approach=origin+ring.Facing(guard.Post)*20;
            var visitor=game.StageCheck(-1,Role.Line,approach).Leader;
            visitor.Position=approach;
            visitor.Facing=-ring.Facing(guard.Post);
            visitor.Stance=Stance.Stand;
            Check(new Look(guard,tick).Sees(map,visitor) && new Look(visitor,tick).Sees(map,guard),
                "the occupied ring notch was visible in only one direction");
            var muzzle=game.StageShot(guard,visitor).Muzzle;
            Check((muzzle.Ground()-origin).sqrMagnitude<.000001f &&
                Mathf.Abs(muzzle.y-map.ImpactFloor(origin)-ring.PortHeight(guard.Post))<.001f,
                "outpost fire skipped the physical notch or lifted the guard off the boards");
            var chord=Post(3)-Post(2);
            var rim=Vector2.Perpendicular(chord).normalized;
            var point=(Post(2)+Post(3))*.5f-chord*(.25f*(1+1.39f/Skirmish.PostRadius))+rim*1.39f;
            var top=ShotPath.Toss(map,point.World(4),point.World(.1f),Vector3.up*14);
            Check(top.Ground && Mathf.Abs(top.Point.y-map.DugHeight(point)-.437f)<.001f &&
                map.WallTop(point)>top.Point.y && top.Normal==Vector3.up,
                "a falling round missed the third course on a rotated outpost");
            var shoulder=top.Point-Vector3.up*.06f;
            var inner=Post(3).World(map.ImpactFloor(Post(3))+ring.PortHeight(guard.Post));
            var outer=shoulder+(shoulder-inner)*.5f;
            Check(SameShot(map,inner,outer).Ground && SameShot(map,outer,inner).Ground &&
                !Sees(inner,outer) && !Sees(outer,inner),"the firing notch opened the adjoining third course");
            var gap=Post(6);
            var axis=(gap-center).normalized;
            Check(SameShot(map,gap.World(.32f),(gap+axis*2.5f).World(.32f)).Passed,
                "the ring closed the landing between bagged arcs");
        }

        static void ObstructedFire(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var wall=new Structure(map.Structures.Count,"Farm","House",at,0,4,map.Routes,at+Vector2.down*15);
            map.Structures.Add(wall);
            Vector2 Site(float z) => wall.ToWorld(new Vector2(1,z));
            var target=game.StageCheck(-1,Role.Line,Site(22)).Leader;
            target.Position=Site(22);
            var rifle=game.StageCheck(1,Role.Line,Site(-5)).Leader;
            rifle.Position=Site(-5);
            var round=game.StageShot(rifle,target);
            float damage=wall.PendingDamage;
            Check(round.Strike==Strike.Wall && damage>0 &&
                (round.Impact.Ground()-wall.BreakOrigin).sqrMagnitude<.0001f,"rifle scar and contact disagreed");
            rifle.Team.SuppressionOrdered=true;
            var burst=game.StageShot(rifle,target);
            Check(burst.Strike==Strike.Wall && !burst.Hit && burst.WallId==wall.Id &&
                target.Strain==0 && target.Injuries==0 && wall.PendingDamage==damage,
                "covering fire pinned a distant target or changed structural damage");
            var tank=game.StageCheck(-1,Role.Tank,Site(26)).Leader;
            tank.Position=Site(26);
            var supply=new Section(0,-1,Role.Hauler,"Supply",tank.Position,-1,map,50);
            supply.Reserve=supply.Capacity;
            tank.Ammo=0;
            Check(!tank.CanReceiveFrom(supply.Leader,0) && tank.SupplyReady==Person.HandoverTicks,"handover failed to start");
            foreach (var role in new[]{Role.Tank,Role.IFV})
            {
                var vehicle=game.StageCheck(1,role,Site(-8)).Leader;
                vehicle.Position=Site(-5);
                for (int i=0;i<8;i++)
                {
                    var shot=game.StageShot(vehicle,tank);
                    // Level with an IFV's gun, a timber course stands 8 cm proud of the stone front.
                    float face=wall.Half.y+(shot.Material==CoverMaterial.Timber ? .08f : 0);
                    Check(shot.Strike==Strike.Wall && shot.WallId==wall.Id && !shot.Hit && shot.StruckVehicle<0 &&
                        Mathf.Abs(wall.ToLocal(shot.Impact.Ground()).y+face)<.001f &&
                        shot.ImpactNormal.z<-.99f && tank.PendingArmorDamage==0,
                        $"interception reserved a hull hit or missed the front: {shot.Strike} {shot.Material} at {wall.ToLocal(shot.Impact.Ground())}, {shot.Impact.y:F2} m up");
                }
                Check(tank.UnsafeUntil==0 && tank.ShelterCrewUntil==0 &&
                    !tank.CanReceiveFrom(supply.Leader,1) && tank.SupplyReady==Person.HandoverTicks,
                    "blocked fire interrupted a protected crew");
                vehicle.Position+=Vector2.right*12;
            }
            var guard=game.StageCheck(-1,Role.Guard,wall.Door+Vector2.down*12).Leader;
            Check(guard.Hold(map,wall,1),"guard could not enter");
            for (int t=1;t<=400 && !guard.AtPost;t++) guard.Step(map,t);
            Check(guard.AtPost,"guard did not reach an opening");
            rifle.Position=wall.Port(guard.Post)+wall.Facing(guard.Post)*16;
            var outgoing=game.StageShot(guard,rifle);
            Check(outgoing.Strike!=Strike.Wall && outgoing.Anchored &&
                !ShotPath.Crosses(map,wall,outgoing.Impact,outgoing.Muzzle),"occupied window blocked one direction");
            var flanker=rifle.Team.People[1];
            flanker.Position=wall.ToWorld(new Vector2(0,wall.Half.y+.35f));
            var rear=game.StageShot(flanker,guard);
            Check(rear.Strike==Strike.Wall && !rear.Hit && rear.WallId==wall.Id &&
                rear.ImpactNormal.z>.99f,"a barrel at the rear wall skipped past the facade");
            flanker.Position=wall.Port(guard.Post)+wall.Facing(guard.Post)*.7f;
            flanker.Stance=Stance.Prone;
            var raised=game.StageShot(flanker,guard);
            Check(raised.Muzzle.y>map.Elevation(flanker.Position)+Skirmish.BodyHeight(map,flanker) &&
                !ShotPath.Crosses(map,wall,raised.Muzzle,outgoing.Muzzle),
                "raising the rifle into the occupied window lost a clear angle over the sill");
        }

        static void FlightTiming(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var squad=game.StageCheck(1,Role.AntiArmor,at);
            var launcher=squad.Leader;
            var tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*40).Leader;
            CheckStage.Silence(tank);
            int ready=Search(launcher,tank)+Person.ContactInterval+
                Posture.ChangeTicks(Stance.Stand,Stance.Crouch)+launcher.ATWeapon.SettleTicks;
            for (int i=0;i<ready && launcher.FireUntil==0;i++) game.Tick();
            Check(launcher.FireUntil>game.Ticks,"missing launch before redirect");
            var here=launcher.Position;
            squad.LastOrder=1;
            Check(launcher.Accept(game.Map,here,1),"hold after launch rejected");
            game.AdvanceTicks(16);
            Check((launcher.Position-here).sqrMagnitude<.1f && launcher.Duty!=Duty.SeekingShelter,
                "automatic fallback overrode a newer hold");

            game=new Skirmish(flat);
            var source=game.StageCheck(1,Role.Tank,at).Leader;
            tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*28).Leader;
            CheckStage.Silence(source);
            CheckStage.Silence(tank);
            // Trophy has its own check. These rockets have to reach the plate.
            source.Crew.InterceptorsSpent=VehicleCrew.TrophyLoad;
            Shot shot=default;
            for (int i=0;i<64 && !shot.Hit;i++) shot=game.StageShot(source,tank);
            Check(shot.Hit && shot.LandingTick>game.Ticks+2,"missing in-flight hit");
            Check(tank.UnsafeUntil==0 && tank.ShelterCrewUntil==0,"the crew reacted before the shot arrived");
            var posed=new Shot(shot,shot.Muzzle+Vector3.right*4,shot.Impact-Vector3.right*4);
            Check(shot.Vehicle==source.Team.Id && shot.StruckVehicle==tank.Key &&
                posed.LandingTick==shot.LandingTick && posed.BlastRound==shot.BlastRound,
                "mesh correction changed the flight or lost the struck vehicle");
            while (game.Ticks<shot.LandingTick-1) game.Tick();
            Check(tank.Injuries==0 && tank.PendingArmorDamage==shot.ArmorDamage,"hit did not stay pending until arrival");
            game.Tick();
            Check(tank.Injuries==8 && tank.DamageTick==shot.LandingTick && tank.PendingArmorDamage==0,
                "hit did not resolve on arrival");
            Check(tank.UnsafeUntil==game.Ticks+Person.QuietTicks,"a plate hit left the crew free to reload");
            Check(tank.ImpactWeapon==shot.Weapon && tank.ImpactDirection.x>.9f,"missing directional impact cue");

            source.Facing=Vector2.right;
            source.TurretFacing=Vector2.up;
            var slow=game.StageHullHit(source,Weapon.Launcher,Vector2.up);
            // An autocannon only gets through at the back.
            var fast=game.StageHullHit(source,Weapon.Autocannon,Vector2.left);
            Check(source.PendingArmorDamage==slow.ArmorDamage+fast.ArmorDamage,"staged flights skipped the reservation");
            while (game.Ticks<fast.LandingTick) game.Tick();
            Check(source.PendingArmorDamage==10 && source.Injuries==1,"turret facing changed a side hit or spent both reservations");
            while (game.Ticks<slow.LandingTick) game.Tick();
            Check(source.PendingArmorDamage==0 && source.Injuries==11,"side hit left a damage debt");

            source.Facing=Vector2.up;
            var inbound=game.StageHullHit(source,Weapon.Launcher,Vector2.up);
            while (game.Ticks<inbound.Tick+1) game.Tick();
            Check(source.PendingArmorDamage==7 && !source.LethalHitPending,"front armor lost its protection");
            source.Facing=Vector2.down;
            while (game.Ticks<inbound.LandingTick-1) game.Tick();
            Check(source.PendingArmorDamage==13 && source.LethalHitPending && source.Injuries==11,
                "turning away did not transfer the pending hit to the rear");
            game.Tick();
            Check(source.Health==Condition.Dead && source.PendingArmorDamage==0 && source.DamageTick==game.Ticks,
                "rear rocket failed to finish the tank on contact");

            foreach (var role in new[]{Role.Sokol,Role.IFV,Role.AFV})
            {
                var duel=new Skirmish(flat);
                var light=duel.StageCheck(1,role,at).Leader;
                light.Facing=Vector2.up;
                var rocket=duel.StageHullHit(light,Weapon.Launcher,Vector2.up);
                duel.Tick();
                Check(light.PendingArmorDamage==7 && !light.LethalHitPending,role+" lost frontal protection");
                light.Facing=Vector2.right;
                while (duel.Ticks<rocket.LandingTick-1) duel.Tick();
                Check(light.LethalHitPending && light.Injuries==0,role+" failed to reserve an exposed side hit");
                duel.Tick();
                Check(light.Health==Condition.Dead && light.PendingArmorDamage==0,role+" failed to settle a side hit");
            }

            var rebels=new Skirmish(flat,new MatchRules(BattleMode.Conquest,thornFaction:Faction.FreeTowns));
            var mrap=rebels.StageCheck(1,Role.AFV,at).Leader;
            mrap.Facing=Vector2.up;
            CheckStage.Silence(mrap);
            var operatorAT=rebels.StageCheck(-1,Role.AntiArmor,at+Vector2.right*26).Leader;
            for (int round=1;round<=2;round++)
            {
                Shot rocket=default;
                for (int attempt=0;attempt<64 && !rocket.Hit;attempt++) rocket=rebels.StageShot(operatorAT,mrap);
                Check(rocket.Hit && rocket.Launcher==LauncherSpec.RPG7,"Rebel AT team failed to hit with its RPG-7");
                while (rebels.Ticks<=rocket.LandingTick) rebels.Tick();
                Check(round==1 ? mrap.Health!=Condition.Dead && mrap.Team.Durability-mrap.Injuries==2 :
                    mrap.Health==Condition.Dead,$"MRAP after RPG-7 hit {round}: {mrap.Health}, {mrap.Injuries} damage");
            }

            // Check each one-man launcher against both flanks and the rear.
            foreach (var role in new[]{Role.Sokol,Role.IFV,Role.AFV})
            foreach (var tube in new[]{LauncherSpec.RPG7,LauncherSpec.AT4,LauncherSpec.RPG26,LauncherSpec.PF89})
            foreach (var from in new[]{Vector2.right,Vector2.left,Vector2.down})
            {
                var duel=new Skirmish(flat);
                var hull=duel.StageCheck(1,role,at).Leader;
                hull.Facing=Vector2.up;
                for (int round=1;round<=2;round++)
                {
                    var hit=duel.StageHullHit(hull,Weapon.Launcher,from,tube);
                    while (duel.Ticks<=hit.LandingTick) duel.Tick();
                    // A battery's crew may leave a badly hit hull. It still stands and can be taken.
                    Check((hull.Health==Condition.Dead)==(round==2) && (round==2 || hull.Injuries>0 && (hull.Crew.Wounded==1 || hull.Crew.TrackBroken)),
                        $"{role} after round {round} of {tube.Name} from {from}: {hull.Injuries} of {hull.Team.Durability}, {hull.Crew.Wounded} hurt, {hull.Crew.Drive}");
                    if (!hull.Mobile) break;
                }
            }

            ChangingCover(flat,at);
            TurningHull(flat,at);
            CommittedFire(flat,at);
            DivingTarget(flat,at);
            ActorContacts(flat,at);
            NearbyVehicles(flat,at);
            InterveningHull(flat,at);
            HiddenPlate(flat,at);
            LauncherImpacts(flat,at);
        }

        static void HiddenPlate(Vale flat,Vector2 at)
        {
            Skirmish game;
            Person gun,tank,truck;
            Shot shot;
            // Every gunner has his own dice. Take the first whose round the truck really stands in the way of.
            int stage=0;
            do
            {
                game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                game.StageEncounter(stage);
                gun=game.StageCheck(1,Role.Tank,at).Leader;
                tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*60).Leader;
                truck=game.StageCheck(-1,Role.Hauler,at+Vector2.right*35).Leader;
                foreach (var hull in new[]{gun,tank,truck}) CheckStage.Silence(hull);
                gun.Previous=gun.Position=at;
                tank.Previous=tank.Position=at+Vector2.right*60;
                truck.Previous=truck.Position=at+Vector2.right*35;
                truck.Facing=truck.PreviousFacing=Vector2.up;
                foreach (var team in game.Sections(1)) team.Isolated=true;
                shot=game.StageShot(gun,tank);
            }
            while (shot.StruckVehicle!=truck.Key && ++stage<8);
            void Hidden()
            {
                var cue=game.Shots[0];
                Check(cue.Seen && cue.Strike==Strike.Pass && !cue.Hit && cue.StruckVehicle<0 &&
                    cue.ImpactNormal==default && cue.Impact!=shot.Impact &&
                    !new FieldEffects.FrameEvents(0,0,shot.LandingTick,shot.LandingTick).Impact(cue),
                    "unseen plate disclosed an impact");
            }
            Check(shot.StruckVehicle==truck.Key && shot.LandingTick>2,"missing physical interception");
            Hidden();
            gun.Team.Isolated=false;
            game.Tick();
            Check(game.Shots[0].StruckVehicle==truck.Key,"sight did not restore the incoming plate");
            gun.Team.Isolated=true;
            while (game.Ticks<shot.LandingTick) game.Tick();
            Hidden();
            game.Viewer=-1;
            Check(game.Shots[0].StruckVehicle==truck.Team.Id && truck.DamageTick==game.Ticks &&
                tank.Injuries==0 && truck.PendingArmorDamage==0,"masking changed damage or the defender's cue");
        }

        static void ActorContacts(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,teamCount:3));
            var map=game.Map;
            var forward=new Vector2(.8f,.6f);
            var left=Vector2.Perpendicular(forward);
            Vector3 P(float x,float y,float z) => (at+forward*x+left*z).World(y);
            ShotPath Fire(Person p,Vector3 a,Vector3 b,float after=0) =>
                ShotPath.Remaining(map,a,b,false,after,0,target:p,checkTarget:true);
            bool Across(Person p,float x,float y) => Fire(p,P(x,y,-4),P(x,y,4)).Contact==p;
            var rifle=game.StageCheck(1,Role.Line,at).Leader;
            rifle.Position=at;
            rifle.Facing=forward;
            bool Front(float y,float z) => Fire(rifle,P(2,y,z),P(-2,y,z)).Contact==rifle;
            Check(Front(1.62f,0) && !Front(1.62f,.26f) && Front(1.38f,.26f) && !Front(.3f,0) && Front(.3f,.14f),
                "a shot beside the helmet or between boots hit flesh, or missed the shoulder or shin");
            rifle.Stance=Stance.Crouch;
            Check(!Front(1.45f,0) && Front(1.25f,0) && Across(rifle,-.36f,.15f),
                "kneeling left a standing head or lost the folded leg");
            rifle.Stance=Stance.Prone;
            Check(Across(rifle,.4f,.49f) && !Across(rifle,-.8f,.45f) && Across(rifle,-.8f,.17f),
                "prone head and boots presented the same height");

            foreach (var army in game.Armies)
            foreach (var profile in Profile.Orders)
            {
                if (profile.Human || !army.Offers(profile)) continue;
                var p=game.StageCheck(army.Side,profile,at).Leader;
                p.Position=at;
                p.Facing=forward;
                var from=P(12,2.1f,6);
                var aim=Skirmish.HullPoint(map,p,from,at.World(2.1f));
                Check(p.Team.Vehicle.Plates!=null && Fire(p,from,aim).Contact==p &&
                    ShotPath.Crosses(map,p,from,aim,out _,true),p.Team.Vehicle.Model+" lost an oblique direct hit");
                if (profile.Family==Role.Hauler && profile!=Profile.FieldBus)
                {
                    Check(Across(p,2.736f,.3f) && !Across(p,0,.3f) && Across(p,-2,2.35f),
                        "wheels filled the axle gap or the loaded bed was empty");
                    p.Team.Reserve=0;
                    Check(!Across(p,-2,2.35f) && Across(p,-2,1.3f),"an empty bed retained cargo or lost its side");
                    p.Team.Reserve=1;
                    Check(Across(p,-2,2.35f),"reloading left a hole in the freight");
                    p.Wound(false,game.Ticks);
                    Check(!Across(p,-2,2.35f) && Across(p,-2,1.3f),"a wreck retained freight or lost its chassis");
                }
                if (p.Team.Vehicle.Model!="Tank") continue;
                // Just under the fitted turret's roof, and just behind its front plate.
                var plates=p.Team.Vehicle.Plates;
                float roof=plates.Turret.max.y-.18f, nose=plates.Pivot.x+plates.Turret.max.x-.11f;
                var hit=Fire(p,P(4,roof,-1),P(-4,roof,1));
                Check(hit.Contact==p && hit.Normal==forward.World(0) && Across(p,nose,roof) &&
                    Fire(p,P(4,roof,-1),P(-4,roof,1),.85f).Passed,"turret missed the oblique entry or hit behind the shell");
                p.TurretFacing=left;
                Check(!Across(p,nose,roof) && Across(p,0,roof),"turning the turret left its front plate behind");
            }
        }

        static void NearbyVehicles(Vale flat,Vector2 at)
        {
            var pass=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var parked=pass.StageCheck(-1,Role.Hauler,at+Vector2.right*30).Leader;
            parked.Position=parked.Previous=at+Vector2.right*30;
            parked.Facing=Vector2.right;
            var muzzle=(at+Vector2.up*2.5f).World(1.5f);
            var round=new Shot(muzzle,muzzle+Vector3.right*120,1,0,false,true,Weapon.MountedGun,Strike.Pass);
            pass.StageFlight(round,null);
            pass.Tick();
            Check(parked.UnsafeUntil==0,"the crew heard a round before it passed");
            pass.Tick();
            Check(parked.UnsafeUntil==pass.Ticks+Person.QuietTicks && parked.ShelterCrewUntil==parked.UnsafeUntil &&
                parked.Crew.CabHits==0 && pass.Ticks<round.LandingTick,"a close pass failed to interrupt the crew in flight");
            var game=new Skirmish(flat);
            var edge=game.StageCheck(-1,Role.Hauler,at+Vector2.right*22).Leader;
            var far=game.StageCheck(1,Role.Tank,at+Vector2.right*60).Leader;
            var plates=edge.Team.Vehicle.Plates;
            var axis=-plates.Envelope.min.Ground();
            edge.Facing=new Vector2(axis.x,-axis.y).normalized;
            edge.Position=at+new Vector2(24.5f,10);
            var corner=edge.Position-Vector2.right*(axis.magnitude-.02f);
            var candidates=game.ShotHulls(at,corner);
            Check(candidates.Contains(edge) && !candidates.Contains(far),"missed a rotated chassis corner or included a remote tank");
            var diagonal=at+new Vector2(30,30);
            Check(game.ShotHulls(at,diagonal).Contains(edge) && !game.ShotHulls(at,diagonal,alongShot:true).Contains(edge) &&
                game.ShotHulls(corner,at,alongShot:true).Contains(edge) &&
                game.ShotHulls(edge.Position,edge.Position,alongShot:true).Contains(edge),
                "shot corridor lost a rotated or vertical contact or clipped a blast");
            edge.Wound(false,game.Ticks);
            Check(game.ShotHulls(corner,at).Contains(edge),"fresh wreck vanished from the reverse query");
            var cab=edge.Position+edge.Facing*plates.Hull.center.x;
            var start=cab.World(4);
            var end=cab.World(.1f);
            ShotPath Drop() => ShotPath.Toss(game.Map,start,end,default,hulls:game.ShotHulls(edge.Position,edge.Position));
            var hit=Drop();
            Check(hit.Contact==edge && hit.Normal==Vector3.up && hit.Point.y>2,"falling grenade missed a wreck roof");
            edge.Scrapped=true;
            Check(!game.ShotHulls(at,corner).Contains(edge) && Drop().Passed,"scrapped wreck stayed solid within a tick");
        }

        static void InterveningHull(Vale flat,Vector2 at)
        {
            at-=Vector2.right*14;
            foreach (var (wreck,clear,unload) in new[]{(false,false,false),(true,false,false),
                (false,true,false),(true,true,false),(false,true,true)})
            {
                var game=flat.Encounter(versus:true);
                var gun=game.StageCheck(1,Role.Tank,at).Leader;
                var tank=game.StageCheck(-1,unload ? Role.AFV : Role.Tank,at+Vector2.right*42).Leader;
                var truck=game.StageCheck(1,Role.Hauler,at+Vector2.right*20).Leader;
                foreach (var hull in new[]{gun,tank,truck}) CheckStage.Silence(hull);
                gun.Previous=gun.Position=at;
                truck.Previous=truck.Position=at+Vector2.right*20+(unload ? Vector2.up*2 : default);
                if (unload) truck.Facing=truck.PreviousFacing=Vector2.up;
                tank.Previous=tank.Position=at+Vector2.right*42;
                var from=(at+Vector2.right*2).World(2.1f);
                var aim=Skirmish.HullPoint(game.Map,tank,from,tank.Position.World(2.1f));
                if (wreck) truck.Wound(false,game.Ticks);
                var rocket=ShotPath.Remaining(game.Map,from,aim,true,0,0,game,gun,tank);
                Check(!rocket.Hull,"a rocket clearing the intervening truck hit its chassis");
                // Price the clear lane against the intended plate. The intervening truck has its own armour.
                var plate=ShotPath.Remaining(game.Map,from,aim,false,0,0,target:tank,checkTarget:true);
                var shot=new Shot(from,aim,1,game.Ticks,true,true,Weapon.Cannon,Strike.Armor,
                    shooter:gun.Team.Id,struckVehicle:tank.Key,path:plate,caliber:gun.Team.Vehicle.MainCaliber);
                Check(plate.Contact==tank && shot.ArmorDamage>0,"missing direct hit in the unblocked lane");
                game.StageFlight(shot,tank);
                game.Tick();
                var stopped=game.Shots[0];
                Check(stopped.Strike==Strike.Armor && stopped.StruckSide==1 &&
                    stopped.StruckVehicle==truck.Team.Id && stopped.ImpactNormal==Vector3.left &&
                    stopped.LandingTick<shot.LandingTick && tank.PendingArmorDamage==0 &&
                    truck.PendingArmorDamage==stopped.ArmorDamage && stopped.ArmorDamage>0,
                    "interception failed to transfer the hit to the incoming face");
                game.Viewer=-1;
                Check(game.Shots[0].StruckVehicle==truck.Key,"defender mistook the intervening truck for a friendly unit");
                if (clear)
                {
                    if (unload) truck.Team.Reserve=0;
                    else if (wreck) truck.Scrapped=true;
                    else truck.Position+=Vector2.up*8;
                    game.Tick();
                    var reopened=game.Shots[0];
                    float flown=stopped.Fraction(1)*Vector3.Distance(from,stopped.Impact);
                    float resumed=reopened.Progress*Vector3.Distance(from,reopened.Impact);
                    Check(truck.PendingArmorDamage==0 && tank.PendingArmorDamage==shot.ArmorDamage &&
                        reopened.LandingTick==shot.LandingTick && reopened.StruckVehicle==tank.Team.Id &&
                        reopened.Strike==Strike.Armor && reopened.StruckSide==tank.Team.Side &&
                        reopened.Restart==1 && Mathf.Abs(resumed-flown)<.001f,
                        $"clearing a plate did not reopen the original line (wreck={wreck}, unload={unload}, tank={tank.Position}, " +
                        $"{reopened.Strike} side={reopened.StruckSide} vehicle={reopened.StruckVehicle}/{tank.Team.Id}, " +
                        $"restart={reopened.Restart} flown={resumed:F4}/{flown:F4}m landing={reopened.LandingTick}/{shot.LandingTick}, " +
                        $"pending truck={truck.PendingArmorDamage} tank={tank.PendingArmorDamage}/{shot.ArmorDamage})");
                }
                while (game.Ticks<game.Shots[0].LandingTick) game.Tick();
                Check(tank.PendingArmorDamage==0 && truck.PendingArmorDamage==0 &&
                    tank.Injuries==(clear ? shot.ArmorDamage : 0) && truck.DamageTick==(wreck ? 0 : clear ? -1 : game.Ticks),
                    "intervening truck lost, duplicated or redirected the final damage");
            }
        }

        static void DivingTarget(Vale flat,Vector2 at)
        {
            foreach (bool dive in new[]{false,true})
            {
                var game=flat.Encounter();
                var map=game.Map;
                var ruin=new Structure(map.Structures.Count,"Farm","House",at+Vector2.right*103,0,4,map.Routes);
                map.Structures.Add(ruin);
                var squad=game.StageCheck(-1,Role.Sniper,at+Vector2.right*90);
                var target=squad.Leader;
                target.Previous=target.Position=at+Vector2.right*90;
                squad.People[1].Position=target.Position-Vector2.up*8;
                squad.People.HoldShots();
                var aim=target.Position.World(Skirmish.BodyHeight(map,target));
                var shot=new Shot(at.World(2.1f),aim,1,game.Ticks,true,true,Weapon.Cannon,Strike.Person);
                game.StageFlight(shot,target);
                // Lose every witness after launch. Physics still follows the original ray.
                foreach (var team in game.Sections(1)) team.Isolated=true;
                // Already running, he leaves the line of fire before it gets there.
                if (dive)
                {
                    target.Velocity=Vector2.up*4;
                    target.Dive(map,target.Position-Vector2.up,game.Ticks+60,game.Ticks);
                }
                else target.Position+=Vector2.up*.12f;
                while (game.Ticks<game.AllShots[0].LandingTick) game.Tick();
                var landed=game.AllShots[0];
                Check(Mathf.Abs(landed.Impact.z-aim.z)<.001f && landed.Muzzle==shot.Muzzle,"shell followed a moving soldier");
                if (dive)
                    Check(target.Position.y>aim.z+Person.DiveGap && target.Injuries==0 && !landed.Hit &&
                        landed.WallId==ruin.Id && landed.Impact.x>aim.x,"a clear dive did not pass the shell on to the house behind");
                else Check(landed.Strike==Strike.Person && target.Injuries==1 && target.InjuryTick==shot.LandingTick &&
                    game.Shots[0].DepartureOnly && !game.Shots[0].Hit,
                    "an overlapping shoulder escaped, delayed the strike or exposed an unseen hit");
            }
        }

        static void CommittedFire(Vale flat,Vector2 at)
        {
            foreach (var role in new[]{Role.Tank,Role.IFV,Role.AntiArmor})
            {
                var game=flat.Encounter(versus:true);
                var team=game.StageCheck(1,role,at);
                var gun=team.Leader;
                var tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*54).Leader;
                var other=game.StageCheck(-1,Role.IFV,at+new Vector2(26,18)).Leader;
                CheckStage.Silence(game.StageCheck(1,Role.Hauler,at+Vector2.up*12).Leader);
                foreach (var p in team.People) p.NextRound=p.NextThrow=int.MaxValue;
                CheckStage.Silence(tank);
                CheckStage.Silence(other);
                // A seeker follows a crew that backs away, so this one has lost a track.
                game.StageStop(tank.Team);
                // An autocannon only gets through at the back.
                if (role==Role.IFV) tank.Facing=tank.PreviousFacing=Vector2.right;
                gun.Acquire(tank,game.Ticks);
                gun.NextCheck=int.MaxValue;
                CheckLuck.Next(gun,.05f,.05f); // A good loader, a good aim and a live fuse.
                var shot=game.StageShot(gun,tank);
                int index=game.Shots.Count-1;
                Check(shot.Hit && shot.ArmorDamage>0 && shot.FlightTicks>3,role+" missing committed hit");
                game.Tick();
                var order=new BattleOrder(Request.ForceTarget,value:other.Key){Teams=new(){game.Groups[team.Id]}};
                Check(gun.Target==tank && order.Apply(game).Ok,role+" could not redirect fire");
                game.Tick();
                Check(gun.Target==other && other.PendingArmorDamage==0,role+" redirected the round or lost the new target");
                var hold=new BattleOrder(Request.HoldFire){Teams=order.Teams};
                Check(hold.Apply(game).Ok && gun.Target==null,role+" did not hold fire");
                while (game.Ticks<shot.LandingTick-1) game.Tick();
                Check(tank.PendingArmorDamage==shot.ArmorDamage && tank.Injuries==0,role+" cancelled a round on hold");
                gun.Wound(true,game.Ticks,damage:gun.Team.Durability);
                game.Tick();
                var landed=game.Shots[index];
                Check(!gun.Mobile && tank.DamageTick==shot.LandingTick && tank.Injuries==shot.ArmorDamage &&
                    tank.PendingArmorDamage==0 && other.PendingArmorDamage==0 && other.Injuries==0,
                    role+" lost or transferred damage when the gun fell silent");
                Check(landed.StruckVehicle==tank.Key && landed.ImpactNormal==(gun.Seeker ? Vector3.up : Vector3.left) &&
                    landed.Muzzle==shot.Muzzle && (landed.Impact-shot.Impact).sqrMagnitude<.000001f &&
                    (landed.Bend-shot.Bend).sqrMagnitude<.000001f && landed.LandingTick==shot.LandingTick,
                    role+" changed the launch, trajectory or struck plate");
                game.Viewer=-1;
                var incoming=game.Shots[index];
                Check(incoming.Shooter==gun.Key && incoming.StruckVehicle==tank.Team.Id &&
                    incoming.Impact==landed.Impact && incoming.ImpactNormal==landed.ImpactNormal &&
                    new FieldEffects.FrameEvents(game.Ticks-1,game.Ticks-1,game.Ticks,game.Ticks).Impact(incoming),
                    role+" dropped the defending player's impact");
            }
        }

        static void KineticRicochets(Vale flat,Vector2 at)
        {
            // A tilted plane with normal (0,1,1) swaps and negates y and z.
            var n=new Vector3(0,1,1).normalized;
            var ray=new Vector3(3,-1,0).normalized;
            Check(Laws.Glance(ray,n,out var exit)>0 && (exit-new Vector3(ray.x,0,-ray.y)).sqrMagnitude<1e-10f &&
                Laws.Glance(new Vector3(1,-1,0).normalized,Vector3.up,out _)==0 &&
                Laws.Glance(-n,n,out _)==0 && Laws.Glance(exit,n,out _)==0,"kinetic reflection or forward limit");

            var game=flat.Encounter();
            var tank=game.StageCheck(1,Role.Tank,at).Leader;
            CheckStage.Silence(tank);
            foreach (byte bore in new byte[]{23,25,30,115,120,125})
            {
                var (from,to)=game.GrazeLane(tank.Team.Vehicle.Plates,at,tank.Facing,1);
                int index=game.Shots.Count;
                game.StageFlight(new Shot(from,to,-1,game.Ticks+1,true,true,bore<=30 ? Weapon.Autocannon : Weapon.Cannon,
                    Strike.Armor,struckVehicle:tank.Team.Id,caliber:bore),tank);
                do game.Tick(); while (game.Ticks<game.Shots[index].LandingTick);
                var hit=game.Shots[index];
                var leg=hit.Deflection.normalized;
                var incident=hit.ImpactTangent.normalized;
                Check(hit.Kinetic && hit.Deflected && !hit.Hit && hit.Charge==null && tank.Injuries==0 && tank.PendingArmorDamage==0 &&
                    Vector3.Dot(leg,incident)>0 && Mathf.Abs(Vector3.Dot(leg+incident,hit.ImpactNormal))<.001f &&
                    new Shot(hit).Deflection==default,$"{bore} mm graze, leg {hit.Deflection:F3}, damage {tank.Injuries}");
            }

            // Send a round off a tilted top plate. Effects must receive one metal strike on the landing tick.
            var lip=at.World(game.Map.Natural(at)+tank.Team.Vehicle.Plates.Envelope.max.y);
            var slope=new ShotPath { Contact=tank,Normal=n,Point=lip,HitPart=HullPart.Turret };
            Shot Round(Weapon weapon,byte bore,bool blast=false) => new(lip+exit*20,lip,-1,game.Ticks,true,true,
                weapon,Strike.Armor,blastRound:blast,struckVehicle:tank.Team.Id,path:slope,caliber:bore);
            var cue=game.Impact(Round(Weapon.Autocannon,30),tank,null,false);
            int tick=cue.LandingTick;
            Check(cue.Deflected && cue.Strike==Strike.Armor && cue.ImpactNormal==n && cue.StruckVehicle==tank.Team.Id &&
                Vector3.Dot(cue.Deflection.normalized,-ray)>.999f &&
                new FieldEffects.FrameEvents(tick-1,tick-1,tick,tick).Impact(cue) &&
                !new FieldEffects.FrameEvents(tick,tick,tick+1,tick+1).Impact(cue),"lost or repeated the tilted plate spark");

            Check(Round(Weapon.Autocannon,30,true) is { Kinetic:false,ArmorDamage:1 } &&
                Round(Weapon.Cannon,100) is { Kinetic:false,ArmorDamage:2 } &&
                Round(Weapon.Cannon,120,true) is { Kinetic:false,ArmorDamage:2 } &&
                !Round(Weapon.Cannon,73).Kinetic && !Round(Weapon.Cannon,0).Kinetic &&
                !Round(Weapon.Autocannon,0).Kinetic && !Round(Weapon.Launcher,125).Kinetic,
                "a shell, launcher or missing bore was treated as a penetrator");

            // A slightly steeper dart clears the same side plate while still travelling forward.
            var side=Vector2.Perpendicular(tank.Facing).World(0);
            var point=at.World(1);
            var path=new ShotPath { Contact=tank,Normal=side,Point=point };
            var dart=new Shot(point+side*2.5f+tank.Facing.World(0)*20,point,-1,game.Ticks,true,true,
                Weapon.Cannon,Strike.Armor,path:path,caliber:120);
            Check(dart.ArmorDamage>0 && !game.Impact(dart,tank,null,false).Deflected &&
                tank.Injuries==dart.ArmorDamage,"a penetrating dart skipped its damage");
        }

        static void Ricochets(Vale flat,Vector2 at)
        {
            KineticRicochets(flat,at);
            var game=flat.Encounter();
            var tank=game.StageCheck(1,Role.Tank,at).Leader;
            CheckStage.Silence(tank);
            // Let the rocket reach the plate instead of Trophy.
            tank.Crew.InterceptorsSpent=VehicleCrew.TrophyLoad;
            foreach (var weapon in new[]{Weapon.MountedGun,Weapon.Cannon,Weapon.Launcher,Weapon.Autocannon})
            {
                int index=game.Shots.Count;
                game.StageGraze(tank,weapon,1);
                do game.Tick(); while (game.Ticks<game.Shots[index].LandingTick);
                var hit=game.Shots[index];
                bool burst=weapon==Weapon.Autocannon;
                Check(hit.Strike==Strike.Armor && hit.Deflected!=burst && hit.Hit==burst &&
                    tank.PendingArmorDamage==0 && tank.Injuries==(burst ? 1 : 0),
                    $"{weapon} graze, {hit.Strike} normal {hit.ImpactNormal:F2} leg {hit.Deflection:F2}, injuries {tank.Injuries}");
                if (burst) continue;
                Check(Vector3.Dot(hit.Deflection,hit.ImpactNormal)>0 && Vector3.Dot(hit.Deflection,hit.ImpactTangent)>0 &&
                    new Shot(hit).Deflection==default,"reflected through the plate, backwards or exposed an unseen trajectory");
            }

            var point=(at+Vector2.right*10).World(.57f);
            Shot Skip(Weapon weapon,CoverMaterial material,float angle=.04f)
            {
                var from=point-new Vector3(angle,0,1)*12;
                var path=new ShotPath { Normal=Vector3.left,Material=material };
                return game.Impact(new Shot(from,point,1,game.Ticks,false,true,weapon,Strike.Ground,path:path),tank,null,false);
            }
            foreach (var weapon in new[]{Weapon.Rifle,Weapon.Marksman,Weapon.Machinegun,Weapon.MountedGun})
            {
                var steel=Skip(weapon,CoverMaterial.Metal);
                var stone=Skip(weapon,CoverMaterial.Stone);
                Check(steel.Deflection.z>stone.Deflection.z && stone.Deflection.z>0 &&
                    !Skip(weapon,CoverMaterial.Metal,1).Deflected && !Skip(weapon,CoverMaterial.Timber).Deflected &&
                    !Skip(weapon,CoverMaterial.Fabric).Deflected && !Skip(weapon,CoverMaterial.None).Deflected,
                    weapon+" failed to distinguish a hard graze from a square hit or soft cover");
            }
            var bags=point.Ground()+Vector2.up*2;
            game.Map.Fence(Works.Sandbags,bags-Vector2.right*2,bags+Vector2.right*2);
            var stopped=Skip(Weapon.Rifle,CoverMaterial.Metal);
            Check(stopped.DeflectionStopped && Mathf.Abs(stopped.Deflection.z-2+Battlefield.BagHalfWidth)<.01f,
                "the spent round passed through the next cover");

            // A friendly soldier crosses the outgoing path. A second soldier
            // immediately behind must be safe, even from a solid tank round.
            var cross=new Skirmish(flat);
            var target=cross.StageCheck(1,Role.Tank,at).Leader;
            cross.StageGraze(target,Weapon.Cannon,1);
            var shot=cross.Shots[0];
            var contact=ShotPath.Remaining(cross.Map,shot.Muzzle,shot.Impact,false,0,0,cross);
            var line=cross.StageCheck(-1,Role.Line,at+Vector2.up*12);
            for (int i=0;i<2;i++)
            {
                var p=line.People[i];
                p.Facing=Vector2.up;
                p.Position=contact.Point.Ground()+Vector2.right*(2+i)+Vector2.up*.12f;
                p.Stance=Stance.Stand;
            }
            // The incoming trace indexed this tick before the crossing squad was placed.
            cross.IndexPeople();
            var gun=cross.StageCheck(-1,Role.Tank,shot.Muzzle.Ground()).Leader;
            var skip=cross.Impact(new Shot(shot.Muzzle,contact.Point,-1,1,true,true,Weapon.Cannon,
                Strike.Armor,path:contact),target,null,false,shooter:gun);
            Check(cross.BattleEvents.Count==1 && cross.BattleEvents[0].Actor.Key==gun.Key &&
                cross.BattleEvents[0].Victim.Key==line.People[0].Key && cross.BattleEvents[0].Weapon==Weapon.Cannon,
                "Deflection lost credit for the friendly hit");
            Check(skip.DeflectionStopped && line.People[0].Injuries==1 && line.People[1].Injuries==0 &&
                target.Injuries==0,$"friendly crossing did not stop the deflection at the first body {contact.Point:F2} {skip.Deflection:F2}");
        }

        static void LauncherImpacts(Vale flat,Vector2 at)
        {
            foreach (var profile in Profile.Orders)
            {
                if (Profile.Retired(profile.Family) || profile.Human || profile.VehicleFor(Faction.Frontier).Armored) continue;
                var game=flat.Encounter();
                var crew=game.StageCheck(1,Role.AntiArmor,at);
                crew.People.HoldShots();
                var vehicle=game.StageCheck(-1,profile,at+Vector2.right*38).Leader;
                Shot shot=default;
                for (int i=0;i<64 && !shot.Hit;i++) shot=game.StageShot(crew.Leader,vehicle);
                Check(shot.Weapon==Weapon.Launcher && shot.Strike==Strike.Armor && vehicle.LethalHitPending &&
                    vehicle.PendingArmorDamage==shot.ArmorDamage,profile.Name+" missing launcher reservation");
                int index=game.Shots.Count-1;
                if (profile==Profile.FieldBus) vehicle.Position-=Vector2.right;
                while (game.Ticks<shot.LandingTick-1) game.Tick();
                Check(vehicle.Mobile && vehicle.Injuries==0,profile.Name+" lost before contact");
                CheckLuck.Next(crew.Leader,.05f); // Now and then a fuse fails.
                if (profile==Profile.FieldBus)
                    Check(game.Shots[index].Impact.x<shot.Impact.x-.5f && game.Shots[index].LandingTick==shot.LandingTick,
                        "approaching bus took the rocket inside its former front plate");
                game.Tick();
                Check(vehicle.Health==Condition.Dead && vehicle.PendingArmorDamage==0 &&
                    vehicle.DamageTick==shot.LandingTick && vehicle.ImpactWeapon==Weapon.Launcher,
                    profile.Name+" failed to resolve a launcher hit");
                var state=game.StateHash();
                game.Impact(shot,vehicle,null,false);
                Check(game.StateHash()==state,profile.Name+" wreck consumed an injury roll or a second loss");
                var kill=game.BattleEvents.Single(e=>e.Kind==BattleOutcome.VehicleDestroyed && e.Victim.Key==vehicle.Key);
                Check(kill.Tick==shot.LandingTick && kill.Actor.Key==crew.People[shot.Slot].Key &&
                    kill.Weapon==Weapon.Launcher,profile.Name+" lost the launcher crew in flight");
            }

            foreach (bool scrapped in new[]{false,true})
            {
                var game=flat.Encounter();
                var bus=game.StageCheck(1,Profile.FieldBus,at+Vector2.right*38).Leader;
                var shot=game.StageHullHit(bus,Weapon.Launcher,Vector2.left);
                while (game.Ticks<shot.LandingTick-1) game.Tick();
                if (scrapped)
                {
                    bus.Wound(false,game.Ticks);
                    bus.Scrapped=true;
                }
                else bus.Position+=Vector2.up*9;
                int damage=bus.DamageTick;
                game.Tick();
                var miss=game.Shots[0];
                Check(!miss.Hit && miss.Strike==Strike.Ground && miss.Impact.x>shot.Impact.x &&
                    miss.StruckVehicle<0 && bus.PendingArmorDamage==0,"departed bus retained a launcher hit");
                while (game.Ticks<miss.LandingTick) game.Tick();
                Check(bus.DamageTick==damage && bus.PendingArmorDamage==0,"rocket damaged a moved or scrapped bus");
            }
        }

        static void TurningHull(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var farm=new Structure(map.Structures.Count,"Farm","House",at,0,4,map.Routes);
            map.Structures.Add(farm);
            // This lane crosses the door, misses the stairs and exits a rear breach.
            Vector2 Lane(float z) => farm.ToWorld(new Vector2(.2f,z));
            var tank=game.StageCheck(-1,Role.Tank,Lane(19)).Leader;
            CheckStage.Silence(game.StageCheck(1,Role.Hauler,Lane(19)+Vector2.right*12).Leader);
            CheckStage.Silence(tank);
            tank.Position=Lane(19);
            tank.Facing=new Vector2(.37f,-.929f).normalized;
            var muzzle=Lane(-27).World(1.9f);
            var aim=Skirmish.HullPoint(map,tank,muzzle,tank.Position.World(1.9f));
            // Reserve the oblique bow strike that a clear doorway would allow.
            var plate=new ShotPath { Contact=tank, Point=aim, Normal=tank.Facing.World(0) };
            var shot=new Shot(muzzle,aim,1,game.Ticks,true,true,Weapon.Cannon,Strike.Armor,
                struckVehicle:tank.Key,path:plate,caliber:120);
            Check(shot.ArmorDamage>0,"the clear bow shot could not penetrate");
            game.StageFlight(shot,tank);
            game.Tick();
            var blocked=game.Shots[0];
            Check(blocked.WallId==farm.Id && tank.PendingArmorDamage==0,"closed farm did not protect the hull");
            while (game.Ticks<blocked.LandingTick-1) game.Tick();
            farm.Integrity=.49f;
            game.Tick();
            var inbound=game.Shots[0];
            Check(inbound.Strike==Strike.Armor && inbound.LandingTick==game.Ticks+1 &&
                tank.PendingArmorDamage==shot.ArmorDamage && tank.Injuries==0,"breach did not restore one pending hit");

            // Reversing while turning leaves the original ray on the front plate.
            // A new line to the hull centre would enter the side instead.
            tank.Facing=new Vector2(.405f,-.914f).normalized;
            tank.Position-=tank.Facing*.26f;
            game.Tick();
            var landed=game.Shots[0];
            var offset=landed.Impact.Ground()-tank.Position;
            Check(landed.LandingTick==inbound.LandingTick && tank.DamageTick==landed.LandingTick &&
                tank.PendingArmorDamage==0 && tank.Injuries==shot.ArmorDamage && farm.PendingDamage==0,
                "reversing hull delayed, lost or doubled the hit");
            Check(landed.Anchored && landed.WallId<0 && landed.StruckVehicle==tank.Key &&
                Mathf.Abs(landed.Impact.x-muzzle.x)<.001f && landed.Impact.z>aim.z &&
                Mathf.Abs(Vector2.Dot(offset,tank.Facing)-tank.Team.Vehicle.Plates.Hull.max.x)<.001f &&
                landed.ImpactNormal==tank.Facing.World(0),"turning hull steered the shell or changed the struck face");
            game.Viewer=-1;
            var other=game.Shots[0];
            Check(other.StruckVehicle==tank.Team.Id && other.Impact==landed.Impact &&
                other.ImpactNormal==landed.ImpactNormal,"defender received a different hull strike");
        }

        static void ChangingCover(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var tank=game.StageCheck(-1,Role.Tank,at+Vector2.up*54).Leader;
            CheckStage.Silence(game.StageCheck(1,Role.Hauler,at+new Vector2(12,54)).Leader);
            CheckStage.Silence(tank);
            tank.Position=at+Vector2.up*54;
            tank.Facing=Vector2.down;
            // Level with the hull. A falling line would meet the ground before the second house.
            var muzzle=at.World(1.5f);
            var aim=Skirmish.HullPoint(game.Map,tank,muzzle,tank.Position.World(1.5f));
            var rocket=new Shot(muzzle,aim,1,game.Ticks,true,true,Weapon.Launcher,Strike.Armor,struckVehicle:tank.Key);
            game.StageFlight(rocket,tank);
            game.Tick();
            var map=game.Map;
            Structure AddWall(float offset)
            {
                var room=new Structure(map.Structures.Count,"Farm","House",at+Vector2.right+Vector2.up*offset,0,4,map.Routes);
                map.Structures.Add(room);
                return room;
            }
            var first=AddWall(22);
            var second=AddWall(65);
            game.Tick();
            var blocked=game.Shots[0];
            Check(blocked.WallId==first.Id && blocked.Strike==Strike.Wall && !blocked.Hit &&
                tank.PendingArmorDamage==0,"new masonry did not cancel the approaching hull hit");
            var tip=FieldEffects.RocketPoint(blocked,blocked.Fraction(game.Ticks));
            first.Integrity=0;
            game.Tick();
            var clear=game.Shots[0];
            Check(clear.Strike==Strike.Armor && clear.StruckVehicle==tank.Key && clear.WallId<0 &&
                tank.PendingArmorDamage==rocket.ArmorDamage &&
                (FieldEffects.RocketPoint(clear,clear.Fraction(game.Ticks-1))-tip).sqrMagnitude<.00001f,
                "collapse lost the original rocket trajectory or reserved the hit twice");
            game.Viewer=-1;
            Check(game.Shots[0].StruckVehicle==tank.Team.Id,"defender received an enemy vehicle handle");
            tank.Position+=Vector2.right*10;
            tank.Previous=tank.Position;
            game.Tick();
            var final=game.Shots[0];
            Check(final.Strike==Strike.Wall && final.WallId==second.Id && final.StruckVehicle<0 && !final.Hit &&
                final.ImpactNormal.z<-.99f && tank.PendingArmorDamage==0,"vacated hull stopped the continuing rocket");
            game.Viewer=1;
            Check(game.Shots[0].Impact==final.Impact && game.Shots[0].LandingTick==final.LandingTick &&
                game.Shots[0].WallId==second.Id,"viewers saw different landings");
            int lands=final.LandingTick;
            var edge=new FieldEffects.FrameEvents(lands-1,lands-.5f,lands-1,lands);
            var published=new FieldEffects.FrameEvents(lands-1,lands,lands,lands);
            var repeat=new FieldEffects.FrameEvents(lands,lands,lands,lands+.5f);
            Check(!edge.Impact(final) && published.Impact(final) && !repeat.Impact(final),
                "fractional playback emitted an unconfirmed impact or repeated its sound");
            while (game.Ticks<final.LandingTick) game.Tick();
            Check(first.PendingDamage==0 && tank.Injuries==0 && tank.PendingArmorDamage==0 &&
                (second.BreakOrigin-final.Impact.Ground()).sqrMagnitude<.00001f,"impact missed the second house");
        }

        static void ShellImpacts(Vale flat,Vector2 at)
        {
            foreach (var weapon in new[]{Weapon.Cannon,Weapon.Autocannon})
            {
                var game=new Skirmish(flat);
                var squad=game.StageCheck(-1,Role.Line,at).People;
                var friendly=game.StageCheck(1,Role.Line,at).Leader;
                var point=at.World(game.Map.Elevation(at));
                var muzzle=point+Vector3.left*20+Vector3.up*2;
                var target=squad[0];
                target.Position=target.Previous=at+Vector2.right;
                friendly.Position=friendly.Previous=at-Vector2.right;
                var far=squad[1];
                far.Position=far.Previous=at+Vector2.up*60;
                bool tank=weapon==Weapon.Cannon;
                var miss=new Shot(muzzle,point,1,game.Ticks,false,true,weapon,Strike.Ground,blastRound:tank);
                game.Impact(miss,target,null,false);
                foreach (var p in new[]{target,friendly})
                {
                    var motion=new Motion(p,1,game.Ticks);
                    Check(p.Strain>0 && (motion.Diving || !p.Mobile) &&
                        (!tank || motion.InjuryTick==game.Ticks),weapon+" close miss left exposed infantry untouched");
                }
                Check(far.Strain==0 && far.Injuries==0,weapon+" blast followed the squad beyond the impact");

                game=new Skirmish(flat);
                target=game.StageCheck(-1,Role.Line,at).Leader;
                target.Previous=target.Position=at;
                var hit=new Shot(muzzle,point+Vector3.up,1,game.Ticks,true,true,weapon,Strike.Person,blastRound:tank);
                game.Impact(hit,target,null,false);
                Check(target.Injuries==1 && target.InjuryTick==game.Ticks &&
                    (tank ? !target.Mobile : target.Strain==0),weapon+" direct hit was skipped or also took splash");
            }
        }

        static void ShellSurfaces(Vale flat)
        {
            RoofBreach(flat);
            var game=new Skirmish(flat);
            var house=game.Structures[0];
            house.Desert=false; // This one needs a pitched roof.
            var at=house.ToWorld(Vector2.right);
            var corner=house.ToWorld(new Vector2(2.3f,-2));
            var pitch=game.ShellLanding(corner,out _);
            var lip=house.ToWorld(new Vector2(2.3f,-house.Half.y-.15f));
            var eave=game.ShellLanding(lip,out var overhang);
            Check(!house.Contains(lip) && overhang==house && eave.y<pitch.y && pitch.y<game.ShellLanding(at,out _).y,
                "incoming mortar ignored the slope or missed the projecting eave");
            house.Integrity=.251f;
            var gap=game.ShellLanding(corner,out var exposed);
            Check(exposed==house && Mathf.Abs(gap.y-game.Map.Natural(at)-house.Floor-Structure.Upstairs)<.01f &&
                game.ShellLanding(lip,out var clear).y==game.Map.Elevation(lip) && clear==null,
                "the broken corner still caught a round above the room or street");
            var roof=game.Detonate(at);
            var round=new Shell(roof+Vector3.left*90,roof,1,1,300,true,false,true,17);
            Check(house.RoofRemains && house.PendingDamage>0,"roof disappeared before structural damage propagated");
            game.Tick();
            var upper=game.Detonate(at);
            float ground=game.Map.Natural(at);
            var tread=game.ShellLanding(house.Center,out var hall);
            Check(!house.RoofRemains && roof.y>upper.y &&
                Mathf.Approximately(upper.y,ground+house.Floor+Structure.Upstairs) &&
                hall==house && tread.y<upper.y && tread.y>ground+house.Floor,
                "missing roof hid the exposed stair or the surviving floor");
            var next=round.Seen(true,upper);
            Check(next.At(next.Explosion)==upper,"following shell still burst on the missing roof");
            house.Integrity=0;
            house.PendingDamage=0;
            var rubble=game.ShellLanding(at,out var collapsed);
            var burst=round.Seen(true,rubble);
            Check(collapsed==null && rubble.y>game.Map.Elevation(at) && rubble.y<tread.y &&
                game.Detonate(at)==rubble && house.PendingDamage==0 && burst.At(round.Explosion)==rubble &&
                burst.AudioId==round.AudioId && burst.Explosion==round.Explosion,
                "collapse lost the rubble contact, repeated damage or separated burst and sound");
            house.Integrity=1;
            Check(game.ShellLanding(at,out _)==roof && game.ShellLanding(corner,out _)==pitch,
                "restored roof no longer intercepted a round");

            var terrace=new Structure(game.Structures.Count,"PostOffice",null,new Vector2(210,211),31,5,
                game.Map.Routes,game.Map.Yard);
            game.Map.Structures.Add(terrace);
            var deck=game.ShellLanding(terrace.ToWorld(new Vector2(.26f,.85f)),out _);
            var step=game.ShellLanding(terrace.ToWorld(new Vector2(-.26f,.85f)),out var stairs);
            Check(stairs==terrace && step.y<deck.y-.55f && step.y>deck.y-Structure.Upstairs,
                "mortar sealed the open hatch or fell through the flight of stairs");

            var ruin=new Structure(game.Structures.Count,"Farm","Rubble",new Vector2(25.5f,157.5f),113,4,game.Map.Routes,fallen:true);
            game.Map.Structures.Add(ruin);
            game.Map.Silhouette(ruin);
            int top=0;
            for (int i=0;i<ruin.Fallen.Length;i+=6)
                if (ruin.Fallen[i+4]>ruin.Fallen[top+4]) top=i;
            var peak=ruin.ToWorld(new Vector2(ruin.Fallen[top]+ruin.Fallen[top+3],ruin.Fallen[top+2]+ruin.Fallen[top+5])*.5f);
            var stump=game.ShellLanding(peak,out var wall,launch:true);
            Check(wall==null && Mathf.Abs(stump.y-game.Map.Natural(ruin.Center)-ruin.Fallen[top+4])<.01f && game.Detonate(peak)==stump,
                "overhead burst missed the highest wall of a fallen house");
        }

        static void RoofBreach(Vale flat)
        {
            var game=new Skirmish(flat);
            var house=game.Structures[0];
            house.Desert=false;
            var squad=game.StageCheck(1,Role.Line,house.Door);
            foreach (var p in squad.People)
            {
                p.Position=p.Previous=house.Door;
                Check(p.Hold(game.Map,house,1),"no place for the roof check");
                for (int t=1;t<=600 && !p.AtPost;t++) p.Step(game.Map,t);
                Check(p.AtPost,"roof check guard never reached his room");
            }
            var upstairs=squad.People.Where(p=>p.Lift==Structure.Upstairs).ToArray();
            var below=squad.People.First(p=>p.Lift==0);
            var near=upstairs[0];
            var far=upstairs[1];
            var at=house.ToWorld(new Vector2(1.45f,.1f));
            near.Position=near.Previous=below.Position=below.Previous=at;
            far.Position=far.Previous=house.ToWorld(new Vector2(-1.4f,.1f));
            game.IndexPeople();
            var charge=BlastCharge.Mortar;
            var impact=game.ShellLanding(at,out var roof);
            var shares=new System.Collections.Generic.List<(Person who,float share)>();
            float Chance(Person man) => shares.Single(item=>item.who==man).share;
            void Exposure(Vector3 point)
            {
                shares.Clear();
                game.Explode(charge,point,house,reached:shares);
            }
            Exposure(impact);
            Check(roof==house && Chance(near)==0,"sound roof passed a burst");
            var hash=game.LanFingerprint();
            var before=new Sighting(near,game.Ticks,"Window");
            shares.Clear();
            game.Explode(charge,impact,house,reached:shares,previewHit:true);
            float expected=Chance(near);
            Check(house.FractureCount==0 && game.LanFingerprint()==hash && Chance(far)==0 && Chance(below)==0,
                "forecast damaged the house or exposed the next room");
            house.StrikeWall(impact,charge.Breach,game.Ticks);
            Check(house.FractureCount==1 && house.Fracture(0).OnRoof && house.Fracture(0).Opened &&
                game.LanFingerprint()!=hash,"missing roof contact or shared state");
            Exposure(impact);
            var after=new Sighting(near,game.Ticks,"Window");
            var hidden=Skirmish.LanHash.Start;
            var visible=hidden;
            hidden.Contact(before);
            visible.Contact(after);
            Check(Chance(near)==expected && !before.OpenAbove && after.OpenAbove && hidden.Value!=visible.Value &&
                !new Sighting(below,game.Ticks,"Window").OpenAbove,"forecast, contact and reported opening disagreed");
            Check(Chance(near)>0 && Chance(far)==0 && Chance(below)==0,
                $"roof exposure under opening {Chance(near)}, across wall {Chance(far)}, downstairs {Chance(below)}");
            CheckLuck.Next(near,Chance(near)/2);
            var sound=game.ShellLanding(far.Position,out _);
            Exposure(sound);
            Check(Chance(far)==0,"one opening stripped the rest of the roof");
            house.Integrity=1;
            Check(game.Detonate(at)==impact && near.Injuries==1 && far.Injuries==0 && below.Injuries==0,
                "the first burst did not use its own opening");
            var next=game.Detonate(at);
            Check(Mathf.Abs(next.y-house.Foundation-house.Floor-Structure.Upstairs)<.001f && house.FractureCount==1 &&
                house.Fracture(0).Wear==charge.Breach,"a hit on the floor hit the roof twice");
            house.Integrity=1;
            Check(house.FractureCount==0 && game.ShellLanding(at,out _)==impact,"repair left a hole in the roof");

            var edge=house.ToWorld(new Vector2(1,-house.Half.y+.1f));
            var eave=game.Detonate(edge);
            var jamb=game.ShellLanding(edge,out _);
            Check(house.FractureCount==1 && house.Fracture(0).OnRoof && !house.LostWindows &&
                jamb.y<eave.y && Mathf.Abs(jamb.y-house.Foundation-house.Eaves)<.001f,
                $"a roof hit at the eaves left {jamb.y} below {eave.y}, expected the wall at {house.Foundation+house.Eaves}");

            // Compare wear with a wall of the same house, including both levels of reinforcement.
            for (int level=1;level<=Structure.Fortified;level++)
            {
                house.Integrity=1;
                house.Fortification=level;
                var wall=house.ToWorld(new Vector2(0,house.Half.y)).World(house.Foundation+house.Floor+1);
                do
                {
                    Check(game.ShellLanding(at,out _)==impact,"the roof opened before the wall");
                    game.Damage(house,charge.Breach,wall);
                    game.Damage(house,charge.Breach,impact);
                    Check(house.FractureCount==2 && !house.Fracture(0).OnRoof && house.Fracture(1).OnRoof &&
                        house.Fracture(1).Wear==house.Fracture(0).Wear && house.Fracture(0).Wear>0 &&
                        house.Fracture(1).Opened==house.Fracture(0).Opened,"fortified roof and wall took different wear");
                } while (!house.Fracture(0).Opened);
                Check(game.ShellLanding(at,out _)==next,"fortified roof did not open with the wall");
            }

            // A terrace slab and the solid courses over a dome have to open all the way through.
            foreach (string model in new[]{"Tenement","GrandBazaar"})
            {
                var scene=new Skirmish(flat);
                var block=new Structure(scene.Structures.Count,model,null,new Vector2(210,211),31,5,scene.Map.Routes,scene.Map.Yard);
                scene.Map.Structures.Add(block);
                scene.Map.Silhouette(block);
                var center=block.ToWorld(new Vector2(.35f,.1f));
                var first=scene.Detonate(center);
                var second=scene.ShellLanding(center,out var floor);
                Check(block.FractureCount==1 && block.Fracture(0).OnRoof && floor==block &&
                    second.y<block.Foundation+block.Eaves && second.y<first.y,
                    $"{model} roof {first.y}, second {second.y}, eaves {block.Foundation+block.Eaves}, hits {block.FractureCount}, contact {floor?.Model}");
            }
        }

        static void ShellCover(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var house=game.Structures[0];
            var wall=house.ToWorld(new Vector2(1,-house.Half.y));
            var outward=(house.ToWorld(Vector2.down)-house.Center).normalized;
            var near=game.StageCheck(1,Role.Line,wall+outward*6).Leader;
            var behind=game.StageCheck(-1,Role.Line,wall-outward*10).Leader;
            near.Previous=near.Position=wall+outward;
            behind.Previous=behind.Position=wall-outward*(2*house.Half.y+1);
            var point=wall.World(game.Map.Natural(house.Center)+1);
            var muzzle=point+outward.World(0)*15;
            var high=new Shot(muzzle,point+Vector3.up*5,1,game.Ticks,false,true,Weapon.Autocannon,Strike.Wall,wallId:house.Id);
            game.Impact(high,behind,house,false);
            Check(near.Strain==0 && near.Injuries==0,"high autocannon burst struck infantry far below");
            var hit=new Shot(muzzle,point,1,game.Ticks,false,true,Weapon.Cannon,Strike.Wall,wallId:house.Id,blastRound:true);
            CheckLuck.Next(near,.05f);
            CheckLuck.Next(behind,.05f);
            game.Impact(hit,behind,house,false);
            Check(near.Injuries==1 && behind.Injuries==0 && behind.DiveUntil<=game.Ticks &&
                behind.Strain>0 && behind.Strain<near.Strain,"a facade protected its exposed face or passed fragments through");

            game=new Skirmish(flat);
            var guard=game.StageCheck(-1,Role.Line,at).Leader;
            guard.Position=guard.Previous=at;
            game.Map.Excavate(at-Vector2.up*5,at+Vector2.up*5);
            CheckLuck.Next(guard,.05f);
            game.Detonate(at+Vector2.right*4);
            Check(guard.Mobile && guard.Injuries==0 && guard.DiveUntil<=game.Ticks && guard.Strain>0,
                "trench failed to screen fragments or erased pressure");
            game.Detonate(at-Vector2.up*3);
            Check(!guard.Mobile || guard.DiveUntil>game.Ticks,"bomb on the trench floor was screened by its own bank");

            game=new Skirmish(flat);
            var line=game.StageCheck(-1,Role.Line,at).People;
            var bags=at+Vector2.up;
            var before=game.ShellLanding(bags,out _,launch:true);
            game.Map.Fence(Works.Sandbags,bags-Vector2.right*5,bags+Vector2.right*5);
            var edge=bags+Vector2.up*(Battlefield.BagHalfWidth+.05f);
            Check(Mathf.Abs(game.ShellLanding(bags,out var wallHit).y-before.y-Battlefield.BagHeight)<.001f &&
                wallHit==null && game.ShellLanding(edge,out _).y==game.Map.Elevation(edge),
                "new sandbags buried an incoming round or caught it beyond the face");
            near=line[0];
            behind=line[1];
            near.Previous=near.Position=at;
            behind.Previous=behind.Position=at+Vector2.up*2+Vector2.right*.6f;
            near.Sheltered=behind.Sheltered=true;
            near.Stance=behind.Stance=Stance.Crouch;
            point=(at-Vector2.up*3).World(game.Map.Elevation(at)+.8f);
            var rear=new Shot(point-Vector3.forward*20,point,1,0,false,true,Weapon.Cannon,Strike.Ground,blastRound:true);
            CheckLuck.Next(near,.05f);
            CheckLuck.Next(behind,.05f);
            game.Impact(rear,near,null,false);
            Check(near.Injuries==1 && behind.Injuries==0 && behind.Strain>0 && behind.DiveUntil==0,
                "sandbags protected their exposed side or failed to shield the far side");
            // Reverse the approach. The previously screened soldier is below the new contact.
            muzzle=(bags+Vector2.up*2).World(before.y+1);
            var face=ShotPath.First(game.Map,muzzle,at.World(muzzle.y));
            Check(face.Ground && face.Normal.z>.99f,"missing the incoming sandbag face");
            var strike=new Shot(muzzle,face.Point,1,0,false,true,Weapon.Cannon,Strike.Ground,blastRound:true);
            CheckLuck.Next(behind,.05f);
            game.Impact(strike,near,null,false);
            Check(behind.Injuries==1,"the struck face screened the soldier on the incoming side");
        }

        static void TimberBlast(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var house=new Structure(map.Structures.Count,"Farm","House",at,37,4,map.Routes);
            map.Structures.Add(house);
            map.Silhouette(house);
            Vector3 P(float x,float z) => house.ToWorld(new Vector2(x,z)).World(3.175f);
            var line=game.StageCheck(-1,Role.Line,at+Vector2.up*12).People;
            var open=line[0];
            var flank=line[1];
            var behind=line[2];
            open.Previous=open.Position=P(2.82f,-4.2f).Ground();
            // Clear the surviving lintel on the second shot while staying behind the intact timber.
            flank.Previous=flank.Position=P(4.5f,-2.45f).Ground();
            behind.Previous=behind.Position=P(-3.9f,-1.2f).Ground();
            open.Stance=flank.Stance=behind.Stance=Stance.Stand;

            void Fire(Vector3 from,Vector3 to,Vector3 expected)
            {
                var path=ShotPath.First(map,from,to);
                Check(path.Wall==house && (path.Point-expected).magnitude<.001f,"missing floor timber contact");
                var reverse=ShotPath.First(map,flank.Position.World(.8f),path.Point);
                bool clear=(reverse.Point-path.Point).magnitude<.001f;
                Check(clear==house.Damaged,"only the breach should give the flank a clear line to the burst");
                var shot=new Shot(from,path.Point,1,game.Ticks,false,true,Weapon.Cannon,Strike.Wall,
                    wallId:house.Id,blastRound:true,path:path);
                game.Impact(shot,flank,house,false);
            }

            // The flank ray exits the underside of the timber before reaching the plaster.
            var muzzle=P(2.5f,-3.25f);
            var aim=P(3.15f,-2.6f);
            Fire(muzzle,aim,P(2.82f,-2.93f));
            Check(open.Injuries==1 && flank.Strain>0 && flank.Strain<open.Strain && flank.Injuries==0 &&
                flank.DiveUntil==0 && behind.Strain>0 && behind.Injuries==0 && behind.DiveUntil==0,
                "a timber strike missed the exposed side or passed fragments around the corner");

            float pressure=behind.Strain;
            house.Integrity=.49f;
            Check(ShotPath.First(map,muzzle,aim).Passed,"a missing timber still caught the glancing shell");
            // A shot along the gap now strikes the exposed end of the remaining beam.
            Fire(P(4,-2.9f),P(1,-2.9f),P(1.55f,-2.9f));
            Check(flank.Injuries==1 && behind.Strain>pressure && behind.Strain<flank.Strain &&
                behind.Injuries==0 && behind.DiveUntil==0,
                "the breach still screened the flank or exposed the retained wall");
        }

        static void ShellSeam(Vale flat,Vector2 at)
        {
            var joint=at+Vector2.up-Vector2.right;
            (Skirmish game,Person near,Person behind) Joint()
            {
                var game=new Skirmish(flat);
                var line=game.StageCheck(-1,Role.Line,at).People;
                game.Map.Fence(Works.Sandbags,joint-Vector2.right*4,joint+Vector2.right*4);
                var corner=joint+Vector2.right*Battlefield.BagHalfWidth;
                game.Map.Fence(Works.Sandbags,corner,corner+Vector2.up*2);
                line[0].Previous=line[0].Position=joint+new Vector2(-1,1);
                line[1].Previous=line[1].Position=joint+Vector2.one;
                foreach (var person in new[]{line[0],line[1]})
                {
                    person.Sheltered=true;
                    person.Stance=Stance.Crouch;
                }
                return (game,line[0],line[1]);
            }
            var (game,near,behind)=Joint();

            // The last centimetre of the top course still lies between the burst and both torsos.
            var lip=joint+Vector2.up*Battlefield.BagHalfWidth;
            CheckLuck.Next(near,.05f);
            CheckLuck.Next(behind,.05f);
            var top=game.Detonate(lip-Vector2.up*.01f);
            Check(Mathf.Abs(top.y-game.Map.Natural(joint)-Battlefield.BagHeight)<.001f &&
                near.Strain>0 && behind.Strain>0 && near.Injuries==0 && behind.Injuries==0 &&
                near.DiveUntil==0 && behind.DiveUntil==0,"a descending burst cleared the lip at a bag joint");

            // That burst opened the wall, so skim the face of a whole one into the corner.
            // Only the soldier behind the return is screened.
            (game,near,behind)=Joint();
            var center=lip.World(game.Map.Natural(joint)+1);
            var tangent=new Vector3(3,0,-.001f);
            var muzzle=center-tangent;
            var face=ShotPath.First(game.Map,muzzle,center+tangent);
            Check(face.Ground && face.Normal.z>.99f,"the grazing round missed the front of the joint");
            float pressure=behind.Strain;
            var shot=new Shot(muzzle,face.Point,1,0,false,true,Weapon.Cannon,Strike.Ground,blastRound:true,path:face);
            CheckLuck.Next(near,.05f);
            CheckLuck.Next(behind,.05f);
            game.Impact(shot,near,null,false);
            Check(near.Injuries==1 && behind.Strain>pressure && behind.Injuries==0 && behind.DiveUntil==0,
                "a grazing burst screened the open side or passed through the adjoining bags");
        }

        static void BankCorner(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            for (int i=0;i<28;i++) map.Excavate(at+Vector2.right*i,at+Vector2.right*(i+1));
            TrenchBanks.Sack upper=default;
            foreach (var batch in map.Banks.Batches)
            foreach (var cut in batch.Cuts)
            foreach (var bag in cut.Bags)
                if (bag.At.y>.31f && Mathf.Abs(bag.Tilt)>Mathf.Abs(upper.Tilt)) upper=bag;
            Check(upper.Tilt!=0,"missing a sloped upper course");
            var aim=upper.At.Ground();
            var outward=Vector2.up*Mathf.Sign(aim.y-at.y);
            var from=aim+outward*8;
            var thrower=game.StageCheck(1,Role.Line,from).Leader;
            thrower.Previous=thrower.Position=from;
            var line=game.StageCheck(-1,Role.Line,aim).People;
            var near=line[0];
            var behind=line[1];
            var hit=ShotPath.Toss(map,aim.World(upper.At.y+1),aim.World(map.Natural(aim)),default);
            var downhill=hit.Point+hit.Normal*Grenade.Radius;
            // A return alongside catches just the downhill offset of a grenade that touches the bag.
            float shift=downhill.x-aim.x;
            var side=Vector2.right*Mathf.Sign(shift);
            var corner=aim+side*(Battlefield.BagHalfWidth+Mathf.Abs(shift)*.5f);
            map.Fence(Works.Sandbags,corner-outward,corner+outward);
            near.Previous=near.Position=aim+outward-side*.65f;
            behind.Previous=behind.Position=aim+outward+side*.85f;
            Check(shift!=0 && !map.ClearWalls(downhill,downhill),"the return missed the offset");
            for (int i=-6;i<=6;i++)
            {
                var thrown=game.GrenadeFlight(thrower,near,aim+side*(i*.05f),out var inside);
                var touch=thrown.At(thrown.Lands);
                Check(map.ClearWalls(touch,touch) && map.ClearWalls(thrown.Landing,thrown.Landing) &&
                    thrown.Landing.y>=map.CollisionFloor(thrown.Landing.Ground())+Grenade.Radius-.001f && inside==null,
                    $"the return swallowed the grenade on the bank, {i}");
            }
            var top=aim.World(upper.At.y+upper.Rise+Grenade.Radius);
            var round=new Grenade(top,top,1,game.Ticks);
            game.Scatter(round,null);
            Check((near.DiveUntil>game.Ticks || near.FlinchTick==game.Ticks) && behind.DiveUntil==0 &&
                behind.FlinchTick<0,"the grenade warning reached the wrong side of the bank");
            game.Blast(round,null);
            Check(near.Strain>behind.Strain && behind.Strain>0 &&
                behind.Injuries==0 && behind.DiveUntil==0,"the bank screened the open side or leaked through the return");

            thrower.Previous=thrower.Position=aim+outward*2-side*.5f;
            float pressure=behind.Strain;
            var burst=game.Detonate(aim);
            Check(Mathf.Abs(burst.y-upper.At.y-upper.Rise)<.001f && (!thrower.Mobile || thrower.DiveUntil>game.Ticks) &&
                behind.Strain>pressure && behind.Injuries==0 && behind.DiveUntil==0,"a mortar crossed the bank corner");
        }

        static void TrenchBlast(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            map.Excavate(at,at+Vector2.up*8);
            var guard=game.StageCheck(-1,Role.Line,at).Leader;
            guard.Previous=guard.Position=at;
            guard.Stance=Stance.Crouch;
            guard.FireUntil=guard.LookUntil=0;
            var thrower=guard.Team.People[1];
            thrower.Previous=thrower.Position=at+Vector2.up*5;
            var grenade=game.GrenadeFlight(thrower,guard,at,out _);
            float deck=map.Natural(at)+Battlefield.BoardLevel;
            Check(Mathf.Abs(game.ShellLanding(at,out _).y-deck)<.001f && (grenade.Landing.Ground()-at).sqrMagnitude<.8f*.8f &&
                Mathf.Abs(grenade.Landing.y-deck-Grenade.Radius)<.001f && FieldEffects.GroundPoint(map,at).y>deck,
                "the mortar, grenade or scorch mark sank beneath the duckboards");

            // Across the rounded end, outside fragment reach, only the raised rifle clears the bank.
            var point=(at-Vector2.up*3.65f).World(map.Natural(at)+.29f);
            var shell=new Shot(point-Vector3.forward*12,point,1,game.Ticks,false,true,Weapon.Autocannon,Strike.Ground);
            float Pressure()
            {
                float before=guard.Strain;
                game.Impact(shell,guard,null,false);
                return guard.Strain-before;
            }
            float low=Pressure();
            guard.FireUntil=game.Ticks+2;
            float high=Pressure();
            guard.Stance=Stance.Prone;
            float prone=Pressure();
            Check(low>0 && high>low*2 && prone>0 && prone<low && guard.Injuries==0,
                "the bank failed to screen a resting or prone guard, or screened a raised rifle");

            var outside=point;
            Check(game.FragmentCover(guard,null,outside)==Skirmish.BlastPath.Lip &&
                game.FragmentCover(guard,null,grenade.Landing)==Skirmish.BlastPath.SameBay,
                "trench lip and clear floor chord gave the same protection");
            var center=at+Vector2.right*18;
            game.Complete(new Assignment { Type=Works.Outpost,Side=-1,Start=center,End=center });
            var ring=game.Structures[^1];
            guard.Position=guard.Previous=ring.Door;
            Check(guard.Hold(map,ring,1),"could not reserve a ring post");
            for (int t=1;t<=400 && !guard.AtPost;t++) guard.Step(map,t);
            var opposite=2*center-guard.Position;
            Check(guard.AtPost && map.CutWeight(opposite)>=Battlefield.TrenchFloor &&
                game.FragmentCover(guard,ring,outside)==Skirmish.BlastPath.Lip &&
                game.FragmentCover(guard,ring,opposite.World(map.ImpactFloor(opposite)))==Skirmish.BlastPath.Lip &&
                game.FragmentCover(guard,ring,guard.Position.World(map.ImpactFloor(guard.Position)))==Skirmish.BlastPath.SameBay,
                "ring guard lost floor protection, or fragments cut across the undug island");
            // The enemy has the post by the time he climbs out. It is no house, but he asks the same question on his way.
            guard.LeaveRoom(map);
            for (int t=401;t<=800 && guard.Building!=null;t++) { ring.Side=-1; guard.Step(map,t); }
            Check(guard.Building==null && !guard.Inside,"stayed in an enemy post he was told to leave");
        }

        static void ScatterClearance(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var thrower=game.StageCheck(1,Role.Line,at).Leader;
            var guard=game.StageCheck(-1,Role.Line,at+Vector2.right*18).Leader;
            guard.Sheltered=true;
            var friends=game.StageCheck(1,Role.Line,guard.Position).People;
            // Clear at aim, unsafe in every scatter direction.
            for (int i=0;i<friends.Length;i++)
            {
                float angle=i*Mathf.PI*2/friends.Length;
                friends[i].Position=guard.Aperture+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*5.05f;
            }
            int stock=thrower.Grenades, next=thrower.Team.NextAreaEvent;
            Check(!game.TryThrow(thrower,guard) && game.AllGrenades.Count==0 &&
                thrower.Grenades==stock && thrower.Team.NextAreaEvent==next,"unsafe scatter committed a grenade");
            foreach (var friend in friends) friend.Position=at;
            Check(game.TryThrow(thrower,guard) && game.AllGrenades.Count==1 && thrower.Grenades==stock-1,
                "safe throw stayed blocked after friendlies withdrew");

            var map=game.Map;
            var house=new Structure(game.Structures.Count,"PostOffice",null,at+Vector2.right*80,31,5,map.Routes,map.Yard);
            map.Structures.Add(house);
            var lookout=game.StageCheck(1,Role.Sniper,at).Leader;
            SeatCrew(map,house,lookout);
            var face=house.Facing(lookout.Post);
            var enemy=game.StageCheck(-1,Role.Line,lookout.Position+face*4).Leader;
            enemy.Position=lookout.Position+face*4;
            enemy.Sheltered=true;
            var squad=game.StageCheck(1,Role.Line,enemy.Position+face*18);
            var mate=squad.People[1];
            mate.Position=enemy.Position;
            Check(house.IsRoof(lookout.Post) && !game.TryThrow(squad.Leader,enemy),
                "a same-floor friendly did not veto the throw");
            mate.Position=squad.Position;
            Check(game.TryThrow(squad.Leader,enemy) && game.AllGrenades[^1].Landing.y<lookout.FloorHeight,
                "a friendly on the terrace blocked a throw at street level");

            var lip=at+Vector2.up*45;
            var trench=lip+Vector2.right*1.5f;
            map.Excavate(trench-Vector2.up*5,trench+Vector2.up*5);
            guard.Position=lip;
            thrower.Position=lip-Vector2.right*18;
            friends[0].Position=trench;
            stock=thrower.Grenades;
            next=thrower.Team.NextAreaEvent;
            Check(map.Elevation(lip)-map.Elevation(trench)>Structure.Upstairs*.5f &&
                !game.TryThrow(thrower,guard) && thrower.Grenades==stock && thrower.Team.NextAreaEvent==next,
                "a friendly just below the lip was inside fragment reach");
            friends[0].Position=at;
            Check(game.TryThrow(thrower,guard) && thrower.Grenades==stock-1,
                "clearing the trench did not free the throw");
        }

        static void ShellWindow(Vale flat,string model,bool boarded=false)
        {
            var game=new Skirmish(flat);
            var map=game.Map;
            var house=model=="Farm" ? game.Structures[0] :
                new Structure(game.Structures.Count,model,null,new Vector2(210,211),31,5,map.Routes,map.Yard);
            if (model!="Farm") map.Structures.Add(house);
            if (boarded) house.Fortification=Structure.Fortified;
            var guard=game.StageCheck(-1,Role.Line,house.Door).Leader;
            guard.Position=guard.Previous=house.Door;
            Check(guard.Hold(game.Map,house,1),"window guard could not reserve a place");
            for (int t=1;t<=400 && !guard.AtPost;t++) guard.Step(game.Map,t);
            Check(guard.AtPost,"window guard did not arrive");
            if (house.CrewWork)
            {
                game.Detonate(guard.Position);
                Check(guard.Strain>0 && (model=="Bunker" ? guard.Injuries==0 && guard.DiveUntil==0 : guard.Injuries==1),
                    model+" ignored its overhead cover during a mortar burst");
                if (model=="Bunker")
                {
                    guard.ResolveInjury(map,false,1,1,Vector2.right,blast:true);
                    guard.ReceiveAid(1);
                    Check(guard.Mobile && !guard.InjuryIndoors && guard.InjuryTick<0,"aid retained an indoor hit");
                    guard.ResolveInjury(map,true,0,2,Vector2.right,blast:true);
                    var loss=new Motion(guard,1,2);
                    // Whoever dies inside stays where he fell.
                    Check(loss.Dead && loss.Indoors && loss.InjuryIndoors && loss.InjuryTick==2 &&
                        loss.ImpactDirection==Vector2.right,"a man killed indoors was put outside or lost the fall direction");
                }
                return;
            }
            var face=house.Facing(guard.Post);
            var port=house.Port(guard.Post);
            float floor=game.Map.Natural(house.Center)+guard.FloorHeight;
            var muzzle=(port+face*12).World(floor+1.3f);
            if (model=="Farm")
            {
                var round=new Shot(muzzle,port.World(floor+.35f),1,0,false,true,Weapon.Autocannon,Strike.Wall,caliber:25);
                (float,float) Wear(FireMode mode)
                {
                    var battle=new Skirmish(flat);
                    var wall=battle.Structures[0];
                    battle.Impact(round,null,wall,false,mode);
                    return (wall.PendingDamage,wall.Fracture(0).Wear);
                }
                var aimed=Wear(FireMode.Measured);
                Check(aimed.Item1>0 && aimed==Wear(FireMode.Suppress),"area order changed autocannon wall contact");
            }
            var sill=new Shot(muzzle,port.World(floor+.35f),1,0,false,true,Weapon.Cannon,Strike.Wall,wallId:house.Id,blastRound:true);
            game.Impact(sill,guard,house,false);
            Check(guard.Strain>0 && guard.Injuries==0 && guard.DiveUntil==0,"fragments passed through the sill");
            if (model=="Farm")
            {
                Check(house.WindowLost(guard.Post) && !house.Available(guard.Post),"shell left the broken post assignable");
                var other=house.ToLocal(guard.Position);
                other.x=-other.x;
                var across=house.ToWorld(other).World(floor+1.3f);
                var partition=new Shot(across+Vector3.up,across,1,0,false,true,Weapon.Cannon,Strike.Wall,wallId:house.Id,blastRound:true);
                game.Impact(partition,guard,house,false);
                Check(guard.Injuries==0 && guard.DiveUntil==0,"fragments crossed an intact partition on the same floor");
            }
            var outside=(port+face*.65f).World(floor+house.PortHeight(guard.Post));
            var low=new Shot(muzzle,(port+face*.12f).World(floor+.1f),1,0,false,true,Weapon.Cannon,Strike.Ground,blastRound:true);
            game.Impact(low,guard,null,false);
            Check(guard.Injuries==0 && guard.DiveUntil==0,model+" failed to stop a low exterior burst");
            var exposed=new Shot(muzzle,outside,1,0,false,true,Weapon.Cannon,Strike.Ground,blastRound:true);
            // That much at his window pins him. He looks out again once it no longer presses him.
            guard.Strain=.5f;
            int peek=1, eased=10+Mathf.CeilToInt(Laws.PressedSeconds(1)*Production.TicksPerSecond);
            do guard.Cover(peek++); while (!guard.Exposed && peek<=eased);
            Check(guard.Exposed && !guard.Ducked,model+" lookout never rose after the first burst");
            game.Impact(exposed,guard,null,false);
            Check(guard.Injuries==1,$"{model} opening shielded its exposed guard at {guard.Post}, "+
                $"stance {guard.Stance}, strain {guard.Strain}, injury {guard.Injuries}, holes {house.FractureCount}");
        }

        // Worked out by hand from v² = g(h + √(h² + d²)) for the slowest throw, and sin 2a = gd/v² for the two at full speed.
        static void ThrowLaw(Vale flat,Vector2 at)
        {
            void Case(string name,float d,float h,float loft,float speed,float angle,float seconds)
            {
                var v=Laws.Throw(new Vector3(3,1,4),new Vector3(3,1+h,4+d),17.5f,loft);
                float time=d/v.z, up=Mathf.Atan2(v.y,v.z)*Mathf.Rad2Deg;
                Check(v.x==0 && Mathf.Abs(v.magnitude-speed)<.01f && Mathf.Abs(up-angle)<.05f && Mathf.Abs(time-seconds)<.002f &&
                    Mathf.Abs(v.y*time-.5f*Shell.Gravity*time*time-h)<.01f,
                    $"{name}: {v.magnitude:F2} m/s at {up:F1} degrees for {time:F2} s");
            }
            Case("25 m on level ground",25,0,0,15.660f,45,2.258f);
            Case("10 m away and 5 m up",10,5,0,12.599f,58.28f,1.510f);
            Case("flat through a window",10,0,-1,17.5f,9.34f,.579f);
            Case("steep over a wall",10,0,1,17.5f,80.66f,3.520f);
            var far=Laws.Throw(default,new Vector3(0,0,50),17.5f);
            Check(Mathf.Abs(far.magnitude-17.5f)<.01f && 2*far.y*far.z/Shell.Gravity is >30 and <=31.22f,"threw further than anybody can");

            // Nothing gains energy on the way, and on grass it slows by 0.6 g once it rolls.
            var game=new Skirmish(flat);
            var thrower=game.StageCheck(1,Role.Line,at).Leader;
            thrower.Previous=thrower.Position=at;
            foreach (float d in new[]{3f,8,16,24,28})
            {
                var aim=at+Vector2.right*d;
                var round=game.GrenadeFlight(thrower,null,aim,out _);
                float last=float.PositiveInfinity;
                for (float t=round.Release;t<=round.Explosion;t+=.1f)
                {
                    float energy=.5f*round.SpeedAt(t).sqrMagnitude+Shell.Gravity*round.At(t).y;
                    Check(energy<=last+.02f,$"a throw over {d} m gained energy after {(t-round.Release)*Skirmish.Step:F2} s");
                    last=energy;
                }
                float before=round.Still-2;
                Check((round.Landing.Ground()-aim).magnitude<.8f && round.Still<round.Explosion &&
                    round.Explosion==round.Tick+Grenade.WindUp+Mathf.RoundToInt(Laws.FuseSeconds/Skirmish.Step) &&
                    Mathf.Abs(round.SpeedAt(before).magnitude-Laws.FootingAt(game.Map,aim).Roll*Shell.Gravity*2*Skirmish.Step)<.02f,
                    $"a throw over {d} m came to rest {(round.Landing.Ground()-aim).magnitude:F2} m off, or stopped short");
            }
        }

        static void GrenadeCover(Vale flat)
        {
            foreach (bool bunker in new[]{true,false})
            {
                var game=new Skirmish(flat);
                var map=game.Map;
                var house=game.Structures[0];
                if (bunker)
                {
                    // The front wall and the ground just beyond it occupy the same sight cell.
                    var site=new Vector2(210.5f,211.4f);
                    game.Complete(new Assignment { Type=Works.Bunker,Side=-1,Start=site,End=site });
                    house=game.Structures[^1];
                }
                var squad=game.StageCheck(-1,Role.Line,house.Door).People;
                var guard=squad[0];
                guard.Position=guard.Previous=house.Door;
                Check(guard.Hold(map,house,1),"could not reserve grenade target");
                for (int i=1;i<=400 && !guard.AtPost;i++) guard.Step(map,i);
                Check(guard.AtPost && (!bunker || guard.Post==1),"guard missed the opening");
                var face=house.Facing(guard.Post);
                var from=guard.Aperture+face*16;
                var thrower=game.StageCheck(1,Role.Line,from).Leader;
                thrower.Position=thrower.Previous=from;
                var low=guard.Aperture-face*(bunker ? 2 : .9f);
                var stop=game.GrenadeFlight(thrower,guard,low,out var room);
                void Whole(Grenade thrown)
                {
                    for (float t=thrown.Release;t<thrown.Explosion;t+=.1f)
                        Check(!ShotPath.Crosses(map,house,thrown.At(t),thrown.At(t+.1f)),
                            $"{house.Model}: a grenade passed through solid cover after {(t-thrown.Release)*Skirmish.Step:F2} s");
                }
                Whole(stop);
                Check((!bunker || room==null) &&
                    Battlefield.DistanceToLine(stop.At((stop.Release+stop.Lands)*.5f).Ground(),from,low)<.001f &&
                    (stop.At(stop.Still)-stop.Landing).sqrMagnitude<.00001f && stop.At(stop.Explosion)==stop.Landing,
                    house.Model+" bent the throw, moved the grenade once it lay still or lost its room");
                // One lying right at the foot of that wall.
                float ground=map.CollisionFloor(house.Port(guard.Post)+face*2)+Grenade.Radius;
                var foot=ShotPath.First(map,(house.Port(guard.Post)+face*2).World(ground),low.World(ground));
                Check(foot.Wall==house,house.Model+" has no wall below its opening");
                var lying=foot.Point+foot.Normal*Grenade.Radius;
                stop=new Grenade(lying,lying,1,game.Ticks);
                room=null;
                var outside=squad[2];
                outside.Previous=outside.Position=stop.Landing.Ground()+face*1.1f;
                game.Scatter(stop,room);
                Check(guard.GrenadeCoverUntil==0 && (outside.DiveUntil>game.Ticks || outside.FlinchTick==game.Ticks) &&
                    outside.Injuries==0 && outside.Strain==0,"warning crossed the sill or missed the exposed side");
                game.Blast(stop,room);
                Check(guard.Strain>0 && guard.Injuries==0 && guard.DiveUntil==0,"a low burst reached through the sill");
                Check(!outside.Mobile || outside.DiveUntil>game.Ticks,"the same wall shielded the exposed side");

                var high=guard.Aperture-face*(bunker ? 2.8f : 2.1f);
                var open=game.GrenadeFlight(thrower,guard,high,out room);
                Whole(open);
                if (bunker)
                {
                    Check(room==null,"grenade passed through the back of a recessed gun slit");
                    // One that lies in the slit.
                    var slit=house.ToLocal(house.Port(guard.Post));
                    slit.y=(ShotPath.BunkerBack+ShotPath.BunkerFace)*.5f;
                    var ledge=house.ToWorld(slit).World(map.Natural(house.Center)+.68f+Grenade.Radius);
                    open=new Grenade(ledge,ledge,1,game.Ticks);
                }
                else
                {
                    Check(room==house && house.Contains(open.Landing.Ground()) &&
                        Mathf.Abs(open.Landing.y-map.SightBase(high,house)-guard.FloorHeight-Grenade.Radius)<.01f,
                        $"a clear window rejected the grenade, {open.Landing.y-map.SightBase(high,house)-guard.FloorHeight:F2} m above the floor");
                    game.Scatter(open,room);
                    Check(guard.Ducked && guard.DiveUntil==0,"a grenade inside the room did not warn its guard");
                }
                game.Blast(open,room);
                Check(!guard.Mobile || guard.DiveUntil>game.Ticks,"an exposed guard ignored a burst at the opening");
            }
        }

        static void FallingGrenade(Vale flat)
        {
            foreach (var (witness,airborne) in new[]{(false,false),(true,false),(false,true)})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var map=game.Map;
                var house=new Structure(game.Structures.Count,"PostOffice",null,new Vector2(210,211),31,5,
                    map.Routes,map.Yard);
                map.Structures.Add(house);
                var guard=game.StageCheck(-1,Role.Sniper,house.Door).Leader;
                guard.Previous=guard.Position=house.Door;
                Check(guard.Hold(map,house,1),"missing terrace lookout");
                for (int i=1;!guard.AtPost && i<=600;i++) guard.Step(map,i);
                Check(guard.AtPost && house.IsRoof(guard.Post),"lookout missed the terrace");
                var at=house.ToWorld(new Vector2(.26f,.85f));
                var from=house.ToWorld(new Vector2(-.26f,-12));
                var thrower=game.StageCheck(1,Role.Line,from).Leader;
                thrower.Previous=thrower.Position=from;
                foreach (var team in game.Teams(-1)) team.Isolated=true;
                game.LaunchGrenade(thrower,guard,at);
                var round=game.Grenades[0];
                game.People.HoldShots();
                game.Viewer=-1;
                int lands=round.Lands-round.Tick, still=Mathf.CeilToInt(round.Still)-round.Tick;
                Check(still<Grenade.Life,"no time left to pull the terrace away");
                int collapse=airborne ? lands-5 : still+1;
                for (int i=1;i<=still+1;i++)
                {
                    if (i==collapse) { house.Integrity=.002f; house.PendingDamage=.004f; }
                    if (i==lands) guard.Team.Isolated=!witness;
                    if (i==lands && witness) guard.FireUntil=i+1; // Up at his post, not down between two looks.
                    game.Tick();
                    if (airborne && i==collapse)
                        Check(FieldEffects.GrenadePoint(round,i,out var before) &&
                            FieldEffects.GrenadePoint(game.AllGrenades[0],i,out var after) &&
                            (before-after).sqrMagnitude<.000001f,"losing the deck moved the grenade in flight");
                    if (airborne && i==lands)
                        Check(FieldEffects.GrenadePoint(game.AllGrenades[0],i,out var point) && point.y<round.At(i).y &&
                            game.AllGrenades[0].Lands>round.Lands,"a grenade landed on a vanished terrace");
                }
                Check(game.Grenades.Count==(witness ? 1 : 0) && (round.Landing.Ground()-at).sqrMagnitude<1 &&
                    round.Landing.y>guard.FloorHeight,"throw missed the deck or revealed a hidden launch");
                int fell=game.Ticks;
                var lower=game.AllGrenades[0];
                Check(house.Collapsed && !guard.Inside && lower.Explosion==round.Explosion &&
                    lower.At(round.Explosion)==lower.Landing,"collapse changed the fuse or kept the lookout inside");
                if (!airborne) Check((lower.At(fell)-round.Landing).sqrMagnitude<.000001f &&
                    FieldEffects.GrenadePoint(lower,fell+3.5f,out var mid) &&
                    Mathf.Abs(mid.y-round.Landing.y+.5f*Shell.Gravity*Laws.Square(3.5f*Skirmish.Step))<.001f &&
                    mid.y>lower.Landing.y && lower.At(round.Explosion)==lower.Landing,
                    "collapse left a floating grenade, teleported it to rubble or restarted the fuse");
                guard.Team.Isolated=true;
                for (int i=fell+1;i<round.Explosion;i++) game.Tick();
                // This arrival is in pressure range only after the drop.
                var near=at+Vector2.right*6.4f;
                var arrival=game.StageCheck(1,Role.Guard,near).Leader;
                arrival.Goal=arrival.Previous=arrival.Position=near;
                game.Tick();
                var torso=arrival.Position.World(map.Elevation(arrival.Position)+(arrival.Stance==Stance.Prone ? .37f : .8f));
                Check(Vector3.Distance(torso,round.Landing)>BlastCharge.Grenade.PressureRadius &&
                    Vector3.Distance(torso,lower.Landing)<BlastCharge.Grenade.PressureRadius &&
                    arrival.Strain>0 && game.Grenades.Count==(witness ? 1 : 0) &&
                    game.UnseenBursts==(witness ? 0 : 1),"wrong burst height, duplicate report or hidden blast leak");
                if (witness)
                {
                    var seen=game.Grenades[0];
                    Check(seen.Side==0 && seen.ThrowerKey==-1 && seen.From==lower.At(lower.Lands) &&
                        !seen.Shown(lower.Lands-1) &&
                        seen.Landing==lower.Landing && seen.Explosion==game.Ticks,"fall revealed the thrower or lost the burst");
                }
                game.Viewer=1;
                float pressure=arrival.Strain;
                game.Tick();
                Check(game.Grenades.Count==1 && game.Grenades[0].From==round.From &&
                    game.Grenades[0].Landing==lower.Landing && game.AllGrenades.Count==1 && arrival.Strain<=pressure,
                    "collapse duplicated the blast or changed the thrower's record");
            }
        }

        // The outer face of a vehicle's side at one distance ahead of its centre and one height.
        static float Side(Person hull,float along,float height)
        {
            float side=0;
            foreach (var plate in hull.Team.Vehicle.Plates.Fixed)
                if (plate.min.x<=along && plate.max.x>=along && plate.min.y<=height && plate.max.y>=height)
                    side=Mathf.Max(side,plate.max.z);
            return side;
        }

        static float FrontAxle(Person hull) => hull.Team.Vehicle.Axles.Wheelbase-hull.Team.Vehicle.Axles.Rear;

        static void GrenadeHull(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var aim=at+Vector2.up*1.5f;
            var target=game.StageCheck(-1,Role.Line,at).Leader;
            target.Previous=target.Position=at;
            var thrower=game.StageCheck(1,Role.Line,aim+Vector2.up*16).Leader;
            thrower.Position=thrower.Previous=aim+Vector2.up*16;
            var hull=game.StageCheck(-1,Role.AFV,aim).Leader;
            // The rear wheels close the gap under the hull, whose side stands over them.
            float rear=hull.Team.Vehicle.Axles.Rear;
            hull.Previous=hull.Position=aim+Vector2.up*.4f+Vector2.right*rear;
            hull.Facing=Vector2.right;
            var face=aim+Vector2.up*(.4f+Side(hull,-rear,.5f));
            // Over it or up against it from any distance, never through it.
            Grenade Past(string what)
            {
                Grenade thrown=default;
                for (int d=4;d<=16;d+=3)
                {
                    thrower.Position=thrower.Previous=aim+Vector2.up*d;
                    thrown=game.GrenadeFlight(thrower,target,aim,out var inside);
                    for (float t=thrown.Release;t<thrown.Explosion;t+=.1f)
                        Check(inside==null && !ShotPath.Crosses(game.Map,hull,thrown.At(t),thrown.At(t+.1f),out _),
                            $"a grenade from {d} m passed through the side of {what} after {(t-thrown.Release)*Skirmish.Step:F2} s");
                    Check(thrown.Landing.y<game.Map.Elevation(thrown.Landing.Ground())+.2f || thrown.Still>=thrown.Explosion,
                        "a grenade hung on the armor");
                }
                return thrown;
            }
            Past("an intervening vehicle");
            var near=(face+Vector2.up*(Grenade.Radius+.02f)).World(game.Map.CollisionFloor(face)+Grenade.Radius);
            var live=new Grenade(near,near,1,game.Ticks);
            game.Scatter(live,null);
            Check(target.DiveUntil==0 && target.FlinchTick<0 && hull.Injuries==0,"a grenade warning ignored armor or caused damage");
            game.Blast(live,null);
            Check(hull.Injuries==1 && target.Injuries==0 && target.Strain>0,"grenade missed the hull or bypassed its cover");
            hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
            var wreck=Past("a fresh wreck");
            var rest=wreck.Landing;
            hull.Scrapped=true;
            var clear=game.GrenadeFlight(thrower,target,aim,out _);
            Check((clear.Landing.Ground()-aim).sqrMagnitude<.8f*.8f && wreck.At(wreck.Explosion)==rest,
                "scrapping a wreck blocked the next throw or moved the committed grenade");
            game.Blast(clear,null);
            Check(!target.Mobile || target.DiveUntil>game.Ticks,"the scrapped hull still screened the next burst");
        }

        static void GrenadeWarnings(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var line=game.StageCheck(1,Role.Line,at+Vector2.right*12).People;
            line[0].Position=at+Vector2.up*4.35f;
            line[1].Position=at-Vector2.up*4.55f;
            Grenade Land(Vector3 p) => new(p,p,1,game.Ticks-Grenade.WindUp);
            var round=Land(at.World(game.Map.Elevation(at)+.12f));
            game.Map.AddSmoke(round.Landing+Vector3.forward*2,-60);
            game.Map.AdvanceSmoke(game.Ticks);
            game.Scatter(round,null);
            Check(!new Look(line[0],game.Ticks,true).Sees(game.Map,at,.12f) &&
                line[0].DiveUntil==0 && line[0].FlinchTick<0,"a soldier dived at a grenade hidden by smoke");
            game.Map.AdvanceSmoke(SmokeCloud.Lifetime);
            game.Scatter(round,null);
            Check(line[0].DiveUntil>game.Ticks && line[1].DiveUntil==0 && line[1].FlinchTick<0,
                "grenade warning missed the outer fragment band or reached past it");
            game.Map.AddSmoke(round.Landing+Vector3.forward*2,-60);
            game.Map.AdvanceSmoke(game.Ticks);
            game.Blast(round,null);
            Check(line[0].Strain>0,"smoke stopped blast pressure");

            foreach (bool roof in new[]{false,true})
            {
                game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var map=game.Map;
                var house=roof ? new Structure(game.Structures.Count,"PostOffice",null,new Vector2(210,211),31,5,
                    map.Routes,map.Yard) : game.Structures[0];
                if (roof) map.Structures.Add(house);
                var guard=game.StageCheck(-1,roof ? Role.Sniper : Role.Line,house.Door).Leader;
                guard.Previous=guard.Position=house.Door;
                Check(guard.Hold(map,house,1),"missing grenade lookout");
                int tick=0;
                while (!guard.AtPost && tick<600) guard.Step(map,++tick);
                Check(guard.AtPost && house.IsRoof(guard.Post)==roof,"grenade lookout missed its floor");
                var face=house.Facing(guard.Post);
                float floor=map.Natural(house.Center)+guard.FloorHeight;
                if (roof)
                {
                    var hatch=house.ToWorld(new Vector2(-.26f,.85f));
                    var solid=house.ToWorld(new Vector2(.26f,.85f));
                    Grenade Drop(Vector2 over)
                    {
                        var above=over.World(floor+1);
                        var room=house;
                        var dropped=game.Fly(new Grenade(above,above,1,game.Ticks),above,default,0,ref room);
                        for (float t=dropped.Release;t<dropped.Explosion;t+=.1f)
                            Check(!ShotPath.Crosses(map,house,dropped.At(t),dropped.At(t+.1f)),"a grenade fell through a floor");
                        var under=ShotPath.First(map,dropped.Landing,dropped.Landing+Vector3.down);
                        Check(room==house && dropped.Still<dropped.Explosion && dropped.At(dropped.Explosion)==dropped.Landing &&
                            !under.Passed && Mathf.Abs(dropped.Landing.y-under.Point.y-Grenade.Radius)<.01f,
                            $"a grenade came to rest {dropped.Landing.y-under.Point.y:F2} m above what is under it");
                        return dropped;
                    }
                    Check(Drop(solid).Landing.Ground()==solid && Drop(solid).Landing.y>floor && Drop(hatch).Landing.y<floor-.5f,
                        "a grenade hovered over the hatch or fell through the intact deck");
                }
                var visible=roof ? Land((guard.Position-face).World(floor+.12f)) :
                    Land((house.Port(guard.Post)+face*.65f).World(floor+house.PortHeight(guard.Post)));
                game.Scatter(visible,roof ? house : null);
                Check(guard.Ducked && guard.DiveUntil==0 && guard.Injuries==0,"window or terrace warning missed");
                if (roof) continue;
                guard.Cover(visible.Explosion+1);
                var visitor=BuildingChecks.Visit(map,house,game.StageCheck(1,Role.Line,house.Door).Leader);
                Check(house.Besiege(visitor,map,tick) && guard.TakeStand(0,-1),"nobody came down to the door");
                while (!guard.Planted && tick<800) guard.Step(map,++tick);
                Check(guard.Position==house.Doorway && !guard.Ducked,"guard never got to the door");
                var doorway=house.Doorway;
                var outside=doorway+(doorway-house.Center).normalized*1.65f;
                var first=Land(doorway.World(map.Natural(house.Center)+guard.FloorHeight+.12f));
                Check(game.SeenBlast(first.Landing,-1,house),"the doorway guard could not see the grenade at their feet");
                game.Scatter(first,house);
                Check(guard.Ducked && guard.GrenadeCoverUntil==first.Explosion+1 &&
                    !game.SeenBlast(first.Landing,-1,house),"missed the first warning or saw through the closed door");
                game.Tick();
                var second=Land(outside.World(map.Elevation(outside)+.12f));
                game.Scatter(second,null);
                Check(guard.GrenadeCoverUntil==first.Explosion+1,"closed door extended the warning");
                house.BreakOrigin=doorway;
                house.Integrity=.6f;
                game.Scatter(second,null);
                guard.Cover(second.Explosion);
                Check(guard.Ducked && guard.GrenadeCoverUntil==second.Explosion+1 && guard.DiveUntil==0,
                    "the first fuse ended cover after a second throw through the breach");
            }
        }

        static void GrenadeWitness(Vale flat,Vector2 at)
        {
            foreach (int side in new[]{1,-1})
            foreach (var moment in new[]{"throw","landing","burst","never"})
            {
                int seen=moment=="throw" ? 0 : -1;
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                foreach (var team in game.Teams(-side)) team.Isolated=true;
                var thrower=game.StageCheck(side,Role.Line,at).Leader;
                var guard=game.StageCheck(-side,Role.Line,at+Vector2.right*18).Leader;
                thrower.Team.People.HoldShots();
                guard.Team.People.HoldShots();
                guard.Team.Isolated=seen!=0;
                guard.Sheltered=true;
                game.Viewer=side;
                Check(game.TryThrow(thrower,guard) && game.Grenades.Count==1,"missing committed throw");
                var round=game.Grenades[0];
                if (moment=="landing") seen=round.Lands-round.Tick;
                if (moment=="burst") seen=Grenade.Life;
                float release=round.Tick+.4f*Grenade.Gesture;
                var pose=new Motion(thrower,0,game.Ticks);
                Check(pose.Throwing && (release-(pose.ActionUntil-Grenade.Gesture))/Grenade.Gesture==.4f &&
                    !FieldEffects.GrenadePoint(round,release-.25f,out _) &&
                    FieldEffects.GrenadePoint(round,release,out var start) && start==round.From &&
                    FieldEffects.GrenadePoint(round,release+5,out var mid) &&
                    (mid-start-round.SpeedAt(release)*.25f+Vector3.up*(.5f*Shell.Gravity*.0625f)).sqrMagnitude<.00001f &&
                    FieldEffects.GrenadePoint(round,round.Still,out var end) && (end-round.Landing).sqrMagnitude<.00001f,
                    "grenade left before the raised hand or missed its arc and landing after a frame skip");
                game.Viewer=-side;
                bool lost=seen==0 && side<0;
                for (int t=1;t<=Grenade.Life-(lost ? Grenade.WindUp-3 : 0);t++)
                {
                    if (t==seen) guard.Team.Isolated=false;
                    if (lost && t==2) guard.Team.Isolated=true;
                    if (lost && t==4) thrower.ResolveInjury(game.Map,true,0,game.Ticks);
                    if (lost && t==6) guard.Team.Isolated=false;
                    if (t==round.Lands-round.Tick)
                        guard.Goal=guard.Position=guard.Previous=round.Landing.Ground()+Vector2.up;
                    game.Tick();
                    bool visible=seen>=0 && t>=seen;
                    Check(game.Grenades.Count==(visible ? 1 : 0) &&
                        game.UnseenBursts==(seen<0 && t==Grenade.Life ? 1 : 0),
                        "grenade leaked, disappeared or reported the burst twice");
                    if (moment=="landing" && seen==t)
                        Check(guard.DiveUntil>game.Ticks || guard.FlinchTick==game.Ticks,
                            "witness did not react at landing");
                }
                if (seen<0) continue;
                var viewed=game.Grenades[0];
                if (lost)
                    Check(viewed.Release==round.Tick+3 && game.AllGrenades[0].Release==round.Tick+3,
                        "a grenade that left the hand early flew another way for those who had seen the throw");
                Check(viewed.Explosion==game.AllGrenades[0].Explosion && viewed.Landing==round.Landing &&
                    (seen==0 ? viewed.Side==side && viewed.From==round.From :
                        viewed.Side==0 && viewed.ThrowerKey==-1 && viewed.From==round.At(round.Lands) &&
                        !FieldEffects.GrenadePoint(viewed,round.Lands-1,out _) && FieldEffects.GrenadePoint(viewed,round.Lands,out _)),
                    "seeing the landing exposed the thrower or restarted the fuse");
            }
        }

        static void CoincidentThrows(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var first=game.StageCheck(1,Role.Line,at).Leader;
            var second=game.StageCheck(1,Role.Line,at).Leader;
            var guard=game.StageCheck(-1,Role.Line,at+Vector2.right*18).Leader;
            game.People.HoldShots();
            first.Previous=first.Position=second.Previous=second.Position=at;
            first.Stance=second.Stance=Stance.Crouch;
            guard.Sheltered=true;
            // Both throws hit the end of the wall at release, well short of the intended target.
            game.Map.Fence(Works.Sandbags,at,at+Vector2.right*4);
            game.Viewer=-1;
            Check(!game.TryThrow(first,guard) && game.AllGrenades.Count==0,
                "sandbags bounced a live grenade back onto its own squad");
            // Exercise replay identity with two coincident events the safety check now rejects.
            game.LaunchGrenade(first,guard,guard.Aperture);
            game.LaunchGrenade(second,guard,guard.Aperture);
            Check(game.Grenades.Count==2 &&
                game.Grenades[0].From==game.Grenades[1].From && game.Grenades[0].Landing==game.Grenades[1].Landing,
                "missing simultaneous throws against the same face");
            var seen=game.Grenades;
            int tick=seen[0].Tick, release=seen[0].Release;
            first.Team.Isolated=true;
            game.Tick();
            Check(seen[0].Release==release && seen[1].Release==release && game.AllGrenades[0].Release==release,
                "losing one thrower released a grenade");
            first.ResolveInjury(game.Map,true,0,game.Ticks);
            game.Tick();
            game.Viewer=1;
            Check(seen[0].Release==tick+1 && seen[1].Release==release &&
                game.Grenades[0].Release==tick+1 && game.Grenades[1].Release==release &&
                game.AllGrenades[0].Release==tick+1 && game.AllGrenades[1].Release==release,
                "a casualty interrupted the other throw, or his grenade flew another way for somebody");
        }

        static void CoincidentFalls(Vale flat,Vector2 start)
        {
            foreach (bool known in new[]{false,true})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var map=game.Map;
                // An unrelated throw expires from all three lists just before the collapse correction.
                var old=game.StageCheck(1,Role.Line,start).Leader;
                var target=game.StageCheck(-1,Role.Line,start+Vector2.right*12).Leader;
                game.LaunchGrenade(old,target,start+Vector2.right*10);
                old.Team.Isolated=target.Team.Isolated=true;
                var all=game.AllGrenades;
                var own=game.Grenades;
                game.Viewer=-1;
                var seen=game.Grenades;
                Check(seen.Count==1 && seen[0].Side==1,"missing earlier witnessed grenade");
                int expires=all[0].Explosion+Grenade.RetentionTicks;

                var nest=new Structure(game.Structures.Count,"MGNest",null,new Vector2(210,211),0,5,map.Routes,map.Yard);
                map.Structures.Add(nest);
                var guard=game.StageCheck(-1,Role.Line,nest.Door).Leader;
                guard.Previous=guard.Position=nest.Door;
                Check(guard.Hold(map,nest,1),"missing nest guard");
                for (int i=1;!guard.AtPost && i<=400;i++) guard.Step(map,i);
                Check(guard.AtPost,"guard did not reach the nest");
                foreach (var team in game.Teams(-1)) team.Isolated=true;
                // The open rear gives a witness outside the warning radius a view of both landings.
                var witness=game.StageCheck(-1,Role.Line,nest.Center-Vector2.up*7);
                var from=nest.Center-Vector2.up*16;
                var first=game.StageCheck(1,Role.Line,from).Leader;
                var other=game.StageCheck(1,Role.Line,from).Leader;
                first.Previous=first.Position=other.Previous=other.Position=from;
                var at=nest.Center-Vector2.up*.6f;
                witness.Isolated=true;
                // The two leave the hand early, after one and three ticks. The earlier throw expires on the tick after both have landed.
                var trial=game.GrenadeFlight(first,guard,at,out _);
                int air=trial.Lands-trial.Release, flight=3+air, launch=expires-flight;
                while (game.Ticks<launch) game.Tick();
                witness.Isolated=!known;
                first.Previous=first.Position=other.Previous=other.Position=from;
                game.LaunchGrenade(first,guard,at);
                witness.Isolated=true;
                game.LaunchGrenade(other,guard,at);
                Check(seen.Count==(known ? 2 : 1) && all.Count==3 && all[1].Landing.Equals(all[2].Landing),
                    "missing coincident throws into the nest");
                int release=all[2].Release;
                game.People.HoldShots();
                for (int i=1;i<flight;i++)
                {
                    game.Tick();
                    if (i==1) first.ResolveInjury(map,true,0,game.Ticks);
                    if (i==3) other.ResolveInjury(map,true,0,game.Ticks);
                    if (i==air) witness.Isolated=false;
                }
                game.Tick();
                Check(seen.Count==3 && own.Count==3 && all.Count==3 &&
                    all[1].Release==launch+1 && all[2].Release==launch+3 && all[2].Lands==game.Ticks,
                    "missing landing witnesses or interrupted the wrong throw");
                var landing=all[1].Landing;
                nest.Integrity=.002f;
                nest.PendingDamage=.004f;
                game.Tick();
                Check(nest.Collapsed && seen.Count==2 && own.Count==2 && all.Count==2,"rubble reused a landing record after expiry");
                Check(seen.All(g=>all.Exists(real=>real.Same(g) && real.Landing==g.Landing && real.Release==g.Release)) &&
                    seen[1].Side==0 && (known ? seen[0].ThrowerKey==first.Key : seen[0].Side==0) &&
                    own[0].ThrowerKey==first.Key && own[1].ThrowerKey==other.Key &&
                    own[0].Release==launch+1 && own[1].Release==launch+3 &&
                    all[0].Release==own[0].Release && all[1].Release==own[1].Release,
                    "collapse disclosed a thrower or retimed an interrupted release");
                while (game.Ticks<=all[1].Explosion) game.Tick();
                Check(seen.Count==2 && own.Count==2 && all.Count==2 && game.UnseenBursts==0,
                    "collapse published a burst twice");
            }
        }

        static void InterruptedThrow(Vale flat)
        {
            foreach (var (fatal,collapse) in new[]{(false,false),(true,false),(false,true)})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var house=game.Structures[0];
                var p=game.StageCheck(1,Role.Line,house.Door).Leader;
                p.Position=p.Previous=house.Door;
                Check(p.Hold(game.Map,house,1),"missing thrower at window");
                for (int i=1;!p.AtPost && i<=400;i++) p.Step(game.Map,i);
                Check(p.AtPost,"thrower did not reach the window");
                var target=game.StageCheck(-1,Role.Line,p.Aperture+house.Facing(p.Post)*16).Leader;
                foreach (var team in game.Teams(-1)) team.Isolated=true;
                target.Sheltered=true;
                int stock=p.Grenades;
                Check(game.TryThrow(p,target),"window throw rejected");
                var original=game.Grenades[0];
                game.Tick();
                Check(new Motion(p,0,game.Ticks).Throwing,"throw ended before interruption");
                if (collapse) { house.Integrity=.002f; house.PendingDamage=.004f; }
                else if (fatal) p.ResolveInjury(game.Map,true,0,game.Ticks);
                else p.DuckForGrenade(game.Ticks,game.Ticks+5);
                game.Tick();
                var shown=game.Grenades[0];
                Check((!collapse || house.Collapsed && p.Mobile && !p.Inside) &&
                    !new Motion(p,0,game.Ticks).Throwing && shown.Release<original.Release &&
                    shown.From==original.From && FieldEffects.GrenadePoint(shown,game.Ticks,out var point) &&
                    point!=original.From && !FieldEffects.GrenadePoint(original,game.Ticks,out _),
                    "grenade waited for a hand that left the window");
                while (game.Ticks<shown.Explosion) game.Tick();
                Check(p.Grenades==stock-1 && game.Grenades.Count==1 && game.AllGrenades.Count==1 &&
                    game.Grenades[0].Release==shown.Release && shown.Explosion==game.Ticks &&
                    shown.Landing==original.Landing && shown.At(shown.Explosion)==original.Landing,
                    "interruption or recovery duplicated the throw or moved its landing");
                game.Viewer=-1;
                Check(game.Grenades.Count==0 && game.UnseenBursts==1,"unseen interruption exposed a grenade");
            }
        }

        static void CommittedShell(Vale flat)
        {
            foreach (bool hold in new[]{true,false})
            foreach (bool breach in new[]{false,true})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var house=game.Structures[0];
                var outside=(house.Doorway-house.Center).normalized;
                var at=house.Doorway+outside*1.65f;
                var gun=game.StageCheck(1,Role.Tank,at+outside*18).Leader;
                var next=game.StageCheck(-1,Role.AFV,gun.Position+Vector2.right*10).Leader;
                var shelter=house.Center-outside*(house.Half.y+1);
                var squad=game.StageCheck(-1,Role.Line,shelter).People;
                gun.HoldShots();
                next.HoldShots();
                foreach (var p in squad) p.NextRound=p.NextThrow=int.MaxValue;
                var original=squad[0];
                var guard=squad[1];
                original.Previous=original.Position=at;
                guard.Position=guard.Previous=house.Door;
                Check(guard.Hold(game.Map,house,1),"could not reserve a guard post");
                int tick=0;
                while (!guard.AtPost && tick<400) guard.Step(game.Map,++tick);
                Check(guard.AtPost,"door guard did not reach the window");
                var point=at.World(game.Map.Elevation(at)+.08f);
                var shot=new Shot(gun.Position.World(game.Map.Elevation(gun.Position)+2.1f),point,1,game.Ticks,
                    false,true,Weapon.Cannon,Strike.Ground,shooter:gun.Team.Id,blastRound:true);
                // The shell leaves when he has just as far to go as it takes him to stop until it lands.
                int steps=shot.FlightTicks-1;
                float left=Laws.BrakeStep*Skirmish.Step*steps*(steps+1)/2;
                var visitor=BuildingChecks.Visit(game.Map,house,game.StageCheck(1,Role.Line,shelter).Leader);
                foreach (var p in visitor.Team.People) { p.HoldShots(); p.Grenades=0; }
                Check(house.Besiege(visitor,game.Map,tick) && guard.TakeStand(0,-1),"nobody came down to the door");
                // Beside the door, out of the way of the shell.
                visitor.Position=visitor.Previous=house.Door+Vector2.Perpendicular(outside)*3;
                while ((guard.Position-house.Doorway).magnitude>left && tick<800) guard.Step(game.Map,++tick);
                Check(guard.Fighting && !guard.Planted,"guard did not approach the door");
                gun.Acquire(original,game.Ticks);
                game.StageFlight(shot,original);
                game.Tick();
                var order=new BattleOrder(hold ? Request.HoldFire : Request.ForceTarget,value:next.Key)
                    { Teams=new(){game.Groups[gun.Team.Id]} };
                Check(order.Apply(game).Ok && (hold ? gun.Team.HoldFire : gun.Team.ForcedTarget?.Key==next.Key),
                    "fire order did not change during flight");
                original.Previous=original.Position=shelter;
                for (int i=2;i<shot.FlightTicks;i++) game.Tick();
                Check(guard.Position==house.Doorway && guard.Injuries==0,"door was not reoccupied before the burst");
                if (breach) { house.BreakOrigin=house.Doorway; house.Integrity=.6f; }
                CheckLuck.Next(guard,.05f);
                game.Tick();
                Check(game.Shots[0].Impact==point && game.Shots[0].LandingTick==shot.LandingTick &&
                    original.Injuries==0 && next.Injuries==0 && guard.Strain>0,
                    $"committed shell followed a target or lost the burst on a fire order: hit {game.Shots[0].Impact} for {point} at {game.Shots[0].LandingTick} for {shot.LandingTick}, " +
                    $"injuries {original.Injuries} {next.Injuries}, strain {guard.Strain}, guard {house.ToLocal(guard.Position)} fighting {guard.Fighting}, breach {breach}, hold {hold}");
                if (breach)
                    Check(guard.InjuryTick==shot.LandingTick && guard.InjuryIndoors &&
                        Vector2.Dot(guard.ImpactDirection,-outside)>.99f &&
                        (!guard.Mobile || guard.DiveUntil>game.Ticks && guard.DiveGoal==guard.Position),
                        "breached door protected its new guard or pushed them through the room");
                else Check(guard.Injuries==0 && guard.DiveUntil==0,"fragments passed through a closed door");
            }
        }

        static void HullBlast(Vale flat,Vector2 at)
        {
            foreach (var role in new[]{Role.Tank,Role.AFV,Role.Hauler,Role.IFV,Role.Warden})
            {
                // Only the Rebels' T-62 still runs its tracks outside the hull, without skirts.
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,
                    thornFaction:role==Role.Tank ? Faction.FreeTowns : Faction.Frontier));
                game.StageEncounter(0);
                var hull=game.StageCheck(-1,role,at).Leader;
                bool moved=role==Role.Warden;
                hull.Facing=moved ? Vector2.up : Vector2.right;
                CheckStage.Silence(hull);
                var squad=game.StageCheck(1,Role.Line,at-Vector2.right*12).People;
                squad.HoldShots();
                game.Tick();
                var half=Routes.WreckSize(role);
                var ground=hull.Position.World(game.Map.Elevation(hull.Position));
                var face=hull.Position+Vector2.up*Side(hull,0,1.4f);
                var point=face.World(game.Map.Elevation(face)+1.4f);
                var exposed=moved ? ground.Ground()-Vector2.right : face+Vector2.up+Vector2.right;
                float prone=ground.y+Skirmish.TorsoHeight(true,Stance.Prone);
                if (role==Role.Tank)
                {
                    // The track screens a high hull burst. Strike its outer face for the exposed case.
                    var fragment=ShotPath.Remaining(game.Map,point+Vector3.forward*.01f,exposed.World(prone),
                        false,0,0,target:hull,checkTarget:true);
                    Check(fragment.Contact==hull && fragment.Normal==Vector3.up,"a high side burst cleared the projecting track");
                    point.y=ground.y+1;
                }
                // Closing by a quarter metre crosses the duration rounding boundary.
                var muzzle=point+Vector3.forward*20.1f;
                if (moved)
                {
                    // Aim through the front plate toward the ground beneath the vehicle.
                    muzzle=ground+Vector3.forward*18+Vector3.up*5.4f;
                    point=Vector3.Lerp(ground,muzzle,half.x/18);
                }
                int index=game.Shots.Count;
                var hit=new Shot(muzzle,point,1,game.Ticks,true,true,Weapon.Cannon,Strike.Armor,
                    blastRound:true,struckVehicle:hull.Key);
                game.StageFlight(hit,hull);
                for (int i=1;i<hit.FlightTicks;i++)
                {
                    game.Tick();
                    if (i==1 && role==Role.Hauler) hull.Position+=Vector2.up*.25f;
                }
                Check(hull.PendingArmorDamage==hit.ArmorDamage && hull.Injuries==0,"early hull damage or missing reservation");
                int before=game.Ticks;
                bool wreck=role==Role.IFV;
                if (wreck) hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                // Move the pickup outside the blast as well as off the ray. Fragments can wreck it now.
                if (moved) hull.Position+=Vector2.right*Skirmish.VehicleBlastRange(hull.Team.Armored);
                var near=squad[0];
                var behind=squad[1];
                near.Previous=near.Position=exposed;
                behind.Previous=behind.Position=hull.Position+(moved ? Vector2.right : Vector2.down)*(half.y+1);
                if (moved)
                {
                    // A ground burst passes between the axles until the rear tyre crosses the ray.
                    Check(!ShotPath.Crosses(game.Map,hull,ground,behind.Position.World(prone),out _),
                        "the empty space between the Warden's axles stopped a low fragment");
                    hull.Position+=hull.Facing*hull.Team.Vehicle.Axles.Rear;
                }
                for (int i=0;i<Shot.MaxFlight && game.Ticks<game.Shots[index].LandingTick;i++) game.Tick();
                var landed=game.Shots[index];
                Check(game.Ticks==landed.LandingTick && hull.PendingArmorDamage==0,role+" failed to settle the arriving round");
                if (role==Role.Hauler)
                    Check(landed.Anchored && landed.LandingTick==hit.LandingTick &&
                        (landed.Impact-point-Vector3.forward*.25f).sqrMagnitude<.0001f,
                        "an approaching hull left the burst inside or changed the arrival tick");
                if (moved)
                    Check(landed.Strike==Strike.Ground && !landed.Hit && landed.StruckVehicle<0 &&
                        (landed.Impact-ground).sqrMagnitude<.001f && hull.Injuries==0,"blast followed the departing vehicle");
                else if (wreck) Check(hull.DamageTick==before,"a second shell killed the wreck again");
                else Check(hull.Injuries==(hull.Team.Armored ? hit.ArmorDamage : 1) && hull.DamageTick==game.Ticks &&
                    hull.ImpactWeapon==Weapon.Cannon,role+" repeated the hull damage or lost the direct hit");
                Check(near.InjuryTick==landed.LandingTick &&
                    Vector2.Dot(near.ImpactDirection,(near.Position-landed.Impact.Ground()).normalized)>.999f,
                    role+" screened the exposed soldier or pushed them toward the burst");
                Check(behind.Injuries==0 && behind.DiveUntil<=game.Ticks &&
                    behind.Strain>0 && behind.Strain<near.Strain,role+" failed to screen fragments while transmitting pressure");
            }
        }

        static void MortarHull(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var hull=game.StageCheck(-1,Role.AFV,at).Leader;
            hull.Position=hull.Previous=at;
            hull.Facing=Vector2.right;
            var half=Routes.WreckSize(hull.Team.Role);
            var edge=at+Vector2.up*(hull.Team.Vehicle.Plates.Hull.max.z-.001f);
            var forecast=game.ShellLanding(edge,out _,launch:true);
            var squad=game.StageCheck(1,Role.Line,at+Vector2.right*12).People;
            var exposed=squad[0];
            var shielded=squad[1];
            exposed.Position=exposed.Previous=at+Vector2.up*(half.y+1.8f);
            shielded.Position=shielded.Previous=at-Vector2.up*(half.y+1.8f);
            var burst=game.Detonate(edge);
            Check(forecast.y==game.Map.Elevation(edge) && burst.y>forecast.y+1 && burst.Ground()==edge &&
                (!exposed.Mobile || exposed.DiveUntil>game.Ticks) && shielded.DiveUntil==0 &&
                shielded.Injuries==0 && shielded.Strain>0 && hull.Injuries<=1,
                "mortar forecast tracked a hull, burst under it or exposed the wrong side");
            hull.Position+=Vector2.right*(half.x+1);
            Check(game.ShellLanding(edge,out _)==forecast,"departed hull kept catching a descending shell");
            hull.Position=at;
            hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
            Check(game.ShellLanding(edge,out _)==burst,"standing wreck lost its roof");
            hull.Scrapped=true;
            Check(game.ShellLanding(edge,out _)==forecast,"salvaged wreck caught a new shell");
        }

        static void MortarEave(Vale flat,Vector2 at)
        {
            foreach (int side in new[]{1,-1})
            foreach (var (breakRoof,salvage,witness) in new[]{(false,false,false),(true,false,false),
                (true,false,true),(true,true,false)})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var house=game.Structures[0];
                house.Desert=false; // Only a pitched roof has an eave.
                var point=house.ToWorld(new Vector2(2.3f,-house.Half.y-.15f));
                var outside=(house.ToWorld(Vector2.down)-house.Center).normalized;
                var crew=game.StageCheck(side,Role.Mortar,at);
                foreach (var team in game.Teams(side)) team.Isolated=true;
                foreach (var team in game.Teams(-side)) team.Isolated=true;
                // Park on a free wheel cell past the corner with the front plate under the eave.
                var along=Vector2.Perpendicular(outside);
                var hull=game.StageCheck(-side,Role.AFV,point+outside*1.1f-along*1.5f).Leader;
                hull.Previous=hull.Position=point+outside*1.1f-along*(hull.Team.Vehicle.Plates.Hull.max.x-.3f);
                hull.Facing=along;
                CheckStage.Silence(hull);
                if (witness)
                    foreach (var p in game.StageCheck(side,Role.Line,point+outside*15).People)
                        p.HoldShots();
                var round=game.QueueShell(crew,new FireMission { Effect=true },at.World(1),point,2,side>0,side<0);
                game.Tick();
                Check(round.Explosion==game.Ticks+1 && !game.Shells[0].Burst && house.PendingDamage==0,
                    "mortar published a stacked contact before arrival");
                Check(ShotPath.Crosses(game.Map,hull,round.Landing,point.World(game.Map.Elevation(point)+1.5f),out _),
                    "the parked vehicle moved clear of the eave before impact");
                if (breakRoof) house.Integrity=.42f;
                if (salvage)
                {
                    hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                    hull.Scrapped=true;
                }
                game.Tick();
                game.Viewer=side;
                var fired=game.Shells[0];
                game.Viewer=-side;
                var received=game.Shells[0];
                float ground=game.Map.Elevation(point);
                Check(fired.Burst && fired.Launch && !received.Launch && fired.Explosion==game.Ticks &&
                    received.Explosion==fired.Explosion && received.AudioId==fired.AudioId &&
                    fired.Landing.Ground()==point && (salvage ? !received.Burst && received.Landing==default :
                        received.Landing.Ground()==point),
                    "stacked surface changed the fuse, launch witness or sound identity");
                if (!breakRoof)
                    Check(received.Burst && fired.Landing==received.Landing && fired.Landing==round.Landing &&
                        house.PendingDamage>0 && hull.Injuries==0,"a hull stole the overhanging eave hit");
                else
                    Check(house.PendingDamage==0 && (salvage ? fired.Landing.y==ground :
                        received.Burst && received.Landing.y>ground+1 && hull.Injuries<=1) &&
                        (witness ? fired.Landing==received.Landing : fired.Landing.y==ground),
                        "the burst revealed a hidden vehicle or followed a removed roof or wreck");
            }
        }

        static void MortarWitness(Vale flat,Vector2 at)
        {
            foreach (int side in new[]{1,-1})
            foreach (bool forward in new[]{true,false})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
                var house=game.Structures[0];
                var outside=(house.Doorway-house.Center).normalized;
                var impact=house.Center+outside*(house.Half.y+2);
                var behind=house.Center-outside*(house.Half.y+2);
                var crew=game.StageCheck(side,forward ? Role.Mortar : Role.Sokol,at);
                foreach (var team in game.Teams(-side)) team.Isolated=true;
                var guards=game.StageCheck(-side,Role.Line,behind);
                game.Viewer=-side;
                if (!forward) game.StageCheck(-side,Role.Line,game.Foe.Yard);
                for (int i=0;i<2;i++)
                {
                    foreach (var p in guards.People)
                    {
                        p.HoldShots();
                        p.Previous=p.Position=p.Goal=i==0 ? behind : impact+outside*8;
                    }
                    var round=game.QueueShell(crew,new FireMission { Effect=true },at.World(1),impact,2,false,false);
                    game.Tick();
                    var heard=game.Shells[i];
                    Check(game.LastShellContact!=game.Ticks,"The warning counted as an impact");
                    Check(!heard.Burst && heard.Muzzle==default && heard.Landing==default && !heard.HeardClose,
                        "an incoming warning gave away the tube or intended impact");
                    game.Tick();
                    var reported=game.Shells[i];
                    Check((game.LastShellContact==game.Ticks)==(forward || i==1),
                        "Only a visible impact or one heard at the front should end the lull");
                    Check(reported.AudioId==round.AudioId && reported.Muzzle==default,
                        "the mortar report exposed the tube or changed sound identity");
                    if (i==0)
                        Check(!reported.Burst && reported.Landing==default && reported.HeardClose,
                            "a nearby hidden burst disclosed its position");
                    else
                    {
                        // The patrol has walked into sight of the first shell hole.
                        var bed=game.Map.SurveyFloor(impact,-side);
                        Check(reported.Burst && reported.Landing.Ground()==impact && !reported.HeardClose &&
                            Mathf.Abs(reported.Landing.y-bed)<.005f && bed<round.Landing.y,
                            $"clear follow-up missed the surveyed floor on side {side}, burst {reported.Burst} at {reported.Landing}, floor {bed}, launch {round.Landing}");
                    }
                }
                game.Viewer=side;
                game.QueueShell(crew,new FireMission { Effect=true },at.World(1),impact,2,false,false);
                game.Tick();
                game.Tick();
                Check(game.LastShellContact!=game.Ticks,"An impact from the player's own gun ended the lull");
            }
        }

        static void HullScreen(Vale flat,Vector2 at)
        {
            foreach (bool aimAtHull in new[]{true,false})
            foreach (var (scrap,shift,rise) in new[]{(true,0,0f),(false,5,0f),(false,0,5f)})
            {
                var game=new Skirmish(flat);
                var hull=game.StageCheck(aimAtHull ? -1 : 1,Role.AFV,at).Leader;
                hull.Facing=Vector2.right;
                // Low fragments strike the front tyre. High ones skim the engine deck at the bow.
                hull.Position=at-hull.Facing*(rise>0 ? hull.Team.Vehicle.Plates.Fixed.Max(p=>p.max.x)-.3f : FrontAxle(hull));
                var guard=game.StageCheck(aimAtHull ? 1 : -1,Role.Line,at-Vector2.up*8).Leader;
                guard.Previous=guard.Position=at-Vector2.up*3.2f;
                var point=(at+Vector2.up*1.8f).World(game.Map.Elevation(at));
                var muzzle=point-Vector3.forward*18+Vector3.up*2;
                if (scrap) hull.Wound(false,game.Ticks,damage:Profile.Durability(Role.AFV));
                if (!aimAtHull && shift>0)
                {
                    game.Blast(new Grenade(point,point,1,game.Ticks-Grenade.Life),null);
                    Check(hull.Injuries==1,"a vehicle screened its own grenade damage");
                    game.Detonate(point.Ground());
                    Check(guard.Strain>0 && guard.Injuries==0 && guard.DiveUntil==0,"a mortar burst ignored intervening armor");
                }
                // The descending path just clips the deck before clearing it on the next shot.
                var first=rise>0 ? point+Vector3.up*2.4f : point;
                void Miss(Vector3 end) => game.Impact(new Shot(muzzle,end,1,game.Ticks,false,true,Weapon.Cannon,
                    Strike.Ground,blastRound:true),aimAtHull ? hull : guard,null,false);
                Miss(first);
                Check(guard.Strain>0 && guard.Injuries==0 && guard.DiveUntil==0,"fragments passed through a hull");
                hull.Scrapped=scrap;
                hull.Position+=Vector2.right*shift;
                Miss(point+Vector3.up*rise);
                Check(!guard.Mobile || guard.DiveUntil>game.Ticks,"a clear path over or past a hull still blocked the blast");
            }
        }

        static void HullCorner(Vale flat,Vector2 at)
        {
            var game=flat.Encounter();
            var hull=game.StageCheck(-1,Role.AFV,at).Leader;
            hull.Previous=hull.Position=at;
            hull.Facing=new Vector2(.8f,.6f);
            CheckStage.Silence(hull);
            var squad=game.StageCheck(1,Role.Line,at+Vector2.right*12).People;
            squad.HoldShots();
            // The foremost plate a metre up, where the shell arrives.
            var body=hull.Team.Vehicle.Plates.Fixed.Where(plate=>plate.min.y<1 && plate.max.y>1)
                .OrderByDescending(plate=>plate.max.x).First();
            var edge=at+hull.Facing*body.max.x+Vector2.Perpendicular(hull.Facing)*(body.min.z+.28f);
            var bags=edge+Vector2.up*3;
            game.Map.Fence(Works.Sandbags,bags-Vector2.right*2,bags+Vector2.right*4);
            var point=edge.World(game.Map.Elevation(edge)+1);
            var hit=new Shot(point+Vector3.right*18,point,1,game.Ticks,true,true,Weapon.Cannon,Strike.Armor,
                blastRound:true,struckVehicle:hull.Key);
            game.StageFlight(hit,hull);
            game.Tick();
            const float advance=.12f;
            hull.Position+=hull.Facing*advance;
            for (int i=2;i<hit.FlightTicks;i++) game.Tick();
            // The slanted plate advances along the shot line as it passes the bags.
            var contact=edge+Vector2.right*(advance/hull.Facing.x);
            var open=squad[0];
            var pinned=squad[1];
            open.Previous=open.Position=contact+new Vector2(1.2f,-.85f);
            pinned.Previous=pinned.Position=contact+Vector2.up*2;
            squad[2].Previous=squad[2].Position=contact+Vector2.up*4;
            squad[3].Previous=squad[3].Position=contact-Vector2.up*1.85f;
            // Cancel any run for cover before measuring displacement from the start of the impact tick.
            int hold=++open.Team.LastOrder;
            foreach (var p in squad)
                Check(p.Accept(game.Map,p.Position,hold),$"slot {p.Slot} could not hold at {p.Position}");
            game.Tick();
            var landed=game.Shots[0];
            Check(landed.Strike==Strike.Armor && landed.StruckVehicle==hull.Key && landed.LandingTick==game.Ticks &&
                (landed.Impact.Ground()-contact).sqrMagnitude<.0001f && landed.ImpactNormal==hull.Facing.World(0),
                $"expected hull {hull.Key} at {contact:F4} facing {hull.Facing:F4} on tick {game.Ticks}, " +
                $"got {landed.Strike} {landed.StruckVehicle} at {landed.Impact:F4} normal {landed.ImpactNormal:F4} on {landed.LandingTick}");
            Vector2 Push(Person p) => (p.Mobile ? p.DiveGoal : p.Position)-p.Previous;
            string State(Person p) => $"slot {p.Slot} {p.Health} {p.Stance} {p.Duty} {p.Previous:F4} to {p.Position:F4}, " +
                $"injuries {p.Injuries} at {p.InjuryTick}/{landed.LandingTick}, strain {p.Strain:F3}, " +
                $"direction {p.ImpactDirection:F4}, dive to {p.DiveGoal:F4} until {p.DiveUntil}";
            float radial=Vector2.Dot(Push(open).normalized,(open.Previous-contact).normalized);
            Check(open.InjuryTick==landed.LandingTick && radial>.999f,
                $"oblique blast at {landed.Impact:F4} missed or pushed off axis, push {Push(open):F4}, dot {radial:F5}, {State(open)}");
            // He may already be crawling along the bags. What counts is that he isn't thrown into them.
            Check(pinned.InjuryTick==landed.LandingTick && pinned.ImpactDirection.y>.99f && Push(pinned).y<=0,
                $"sandbags shielded their exposed side or allowed a fall through the wall, {State(pinned)}");
            bool Screened(Person p) => p.Injuries==0 && p.DiveUntil==0 && p.Strain>0 && p.Strain<open.Strain;
            Check(Screened(squad[2]),$"sandbag cover vs open strain {open.Strain:F3}, {State(squad[2])}");
            Check(Screened(squad[3]),$"hull cover vs open strain {open.Strain:F3}, {State(squad[3])}");
        }

        static void BlastWitness(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            foreach (var team in game.Teams(1)) team.Isolated=true;
            var observer=game.StageCheck(1,Role.Tank,at).Leader;
            observer.Position=at;
            var bags=at+Vector2.right*3;
            game.Map.Fence(Works.Sandbags,bags-Vector2.up*5,bags+Vector2.up*5);
            var point=at+Vector2.right*4;
            var high=point.World(game.Map.Elevation(point)+2.1f);
            Check(!game.SeenBlast(high-Vector3.up*2,1) && game.SeenBlast(high,1),
                "burst visibility ignored the height of the impact above the bags");
            observer.Team.Isolated=true;
            Check(!game.SeenBlast(high,1) && !game.AirSeesPoint(high),"burst remained visible without a witness");
        }

        static void BlastRecovery(Vale flat,Vector2 at)
        {
            var game=flat.Encounter();
            var squad=game.StageCheck(1,Role.Line,at);
            var active=squad.People[0];
            var blocked=squad.People[1];
            for (int i=0;i<squad.People.Length;i++)
                squad.People[i].Previous=squad.People[i].Position=at+Vector2.up*(i*4);
            game.Map.BlockRect(blocked.Position+Vector2.right*1.1f,0,.5f,2);
            var start=active.Position;
            var stop=blocked.Position;
            foreach (var p in new[]{active,blocked})
            {
                p.Burst=2;
                p.FireUntil=game.Ticks+5;
                p.KnockDown(game.Map,Vector2.right,1.6f,game.Ticks,game);
                Check(!p.Ready(game.Ticks) && p.Stance==Stance.Prone && p.Burst==0 &&
                    p.FireUntil<=game.Ticks && p.NextRound>p.DiveUntil,"unfinished action during knockdown");
            }
            Check(active.DiveGoal.x>start.x && blocked.DiveGoal==stop,"impact ignored a wall or blocked clear ground");
            var until=active.DiveUntil;
            Check(until>game.Ticks && until<100,"invalid stagger duration");
            while (game.Ticks+1<until)
            {
                game.Tick();
                Check(!active.Ready(game.Ticks) && blocked.Position==stop,"moved through wall or recovered early");
            }
            Check(active.Position.x>start.x && active.Position==active.DiveGoal,"did not move with the impact");
            int recoverBy=until+Person.ScanInterval+Posture.ChangeTicks(Stance.Prone,Stance.Stand);
            while (game.Ticks<recoverBy && (!active.Ready(game.Ticks) || !blocked.Ready(game.Ticks))) game.Tick();
            Check(active.Ready(game.Ticks) && blocked.Ready(game.Ticks),"stuck after knockdown");
        }

        // What somebody does with the time left, by how he stands: nobody slides.
        static void Evading(Vale flat,Vector2 at)
        {
            foreach (var stance in new[]{Stance.Stand,Stance.Crouch,Stance.Prone})
            foreach (int left in new[]{Skirmish.IncomingReactionTicks,50})
            foreach (bool wall in new[]{false,true})
            {
                var game=new Skirmish(flat);
                var squad=game.StageCheck(1,Role.Line,at);
                var man=squad.Leader;
                foreach (var p in squad.People) p.Previous=p.Position=p.Goal=at-Vector2.right*(6+2*p.Slot);
                man.Previous=man.Position=man.Goal=at;
                (man.Stance,man.Change)=(stance,new(stance));
                squad.OrderedStance=stance;
                man.Facing=man.PreviousFacing=Vector2.up;
                // It lies ahead of him. Something solid stands ahead and to his right, too far over to cover him where he is.
                var danger=at+Vector2.up*5;
                if (wall) game.Map.Fence(Works.Sandbags,at+new Vector2(1.6f,1.4f),at+new Vector2(4.3f,1.4f));
                string who=$"{stance} with {left} ticks left{(wall ? " beside a wall" : "")}";
                int start=game.Ticks, burst=start+left, up=Posture.ChangeTicks(stance,Stance.Stand);
                bool runs=stance!=Stance.Prone && left==50, rolls=stance==Stance.Prone && left==50 && wall;
                float pace=man.EscapePace(start), chest=Skirmish.TorsoHeight(true,stance);
                Check(!man.CoveredFrom(game.Map,danger,at),$"{who} is covered before he moves");
                man.Dive(game.Map,danger,burst,start,game);
                int drop=man.DropBy;
                float shown=0;
                for (int t=start+1;t<=burst;t++)
                {
                    game.Tick();
                    float step=(man.Position-man.Previous).magnitude, now=man.Chest(man.Shape(t),t);
                    pace=Mathf.Max(pace,man.EscapePace(t));
                    Check(step<=Mathf.Max(pace,Laws.RollReach/(Laws.RollTicks*Skirmish.Step))*Skirmish.Step+.001f &&
                        Mathf.Abs(step-man.Velocity.magnitude*Skirmish.Step)<.002f,$"{who} slid {step:F2} m in a tick");
                    if (runs && t<=start+up) Check(step==0,$"{who} ran before he was up, tick {t-start} of {up}");
                    Check(chest-now<.2f,$"{who} fell {chest-now:F2} m in a tick");
                    chest=now;
                    var pose=new Motion(man,1,t);
                    if (t<drop && man.DropBy>0) Check(man.Stance==Stance.Stand && !pose.Diving && pose.Evade.Total==0,$"{who} went down on the run, tick {t-start} of {drop-start}");
                    if (pose.Evade.Total>0)
                    {
                        Check(pose.Diving && pose.Evade.From==(runs ? Stance.Stand : stance) && pose.Evade.Elapsed>shown && pose.Evade.Elapsed<=pose.Evade.Total,
                            $"{who} shows {pose.Evade.From} {pose.Evade.Elapsed}/{pose.Evade.Total}");
                        shown=pose.Evade.Elapsed;
                    }
                }
                float moved=(man.Position-at).magnitude;
                Check(!man.Mobile || man.Stance==Stance.Prone && (left<Posture.FlatTicks(stance) || man.Change.Share(burst)==1 || chest<.4f),
                    $"{who} was still up at the burst");
                Check(runs ? moved>1 && moved<=Laws.Escape((left-up-Posture.FlatTicks(Stance.Stand))*Skirmish.Step,0,pace)+.05f :
                    rolls ? Mathf.Abs(moved-Laws.RollReach)<.01f && Vector2.Dot(man.Facing,Vector2.up)>.99f &&
                        man.CoveredFrom(game.Map,danger,man.Position) : moved<.01f,$"{who} moved {moved:F2} m");
            }
        }

        static void DiveSpace(Vale flat,Vector2 at)
        {
            foreach (bool incoming in new[]{false,true})
            {
                var game=new Skirmish(flat);
                var diver=game.StageCheck(1,Role.Line,at+Vector2.up*12).Leader;
                var other=game.StageCheck(incoming ? -1 : 1,Role.Line,at-Vector2.up*12).Leader;
                diver.Previous=diver.Position=at;
                // Cross the x=24 sector edge. The second squad either stands there or runs in from the side.
                int burst=game.Ticks+40;
                diver.Dive(game.Map,at+Vector2.right,burst,game.Ticks,game);
                float reach=at.x-diver.DiveGoal.x;
                Check(reach is >1 and <6 && diver.DropBy==burst-Posture.FlatTicks(Stance.Stand) && diver.Stance==Stance.Stand,
                    $"nobody in the way and he only runs {reach:F1} m");
                var goal=at-Vector2.right*reach;
                diver.DiveUntil=game.Ticks;
                other.Previous=other.Position=incoming ? goal+Vector2.up*reach : goal;
                if (incoming)
                {
                    other.Dive(game.Map,other.Position+Vector2.up,burst,game.Ticks,game);
                    Check((other.DiveGoal-goal).sqrMagnitude<.01f,"second squad missed the shared landing");
                    Check(new Person.DivePath(diver,goal,game.Ticks).BlockedBy(other) &&
                        !new Person.DivePath(diver,goal,other.DiveUntil).BlockedBy(other) &&
                        new Person.DivePath(diver,other.Position,game.Ticks).BlockedBy(other),
                        "a distant body hid a live landing, a goal outlived its dive or a moving body was ignored");
                }
                else
                {
                    foreach (var front in new[]{goal,at+Vector2.one*2,at})
                    {
                        var path=new Person.DivePath(diver,front,game.Ticks);
                        foreach (var offset in new[]{Vector2.up,Vector2.left,Vector2.one})
                        foreach (float margin in new[]{-.0005f,0,.0005f,2f})
                        {
                            other.Position=front+offset*(Person.DiveGap+margin);
                            bool blocks=Battlefield.DistanceToLine(other.Position,at,front)<Person.DiveGap;
                            Check(path.BlockedBy(other)==blocks,"dive bounds changed exact shoulder clearance");
                        }
                    }
                    other.Position=goal;
                }
                diver.Dive(game.Map,at+Vector2.right,burst,game.Ticks,game);
                Check(diver.DiveUntil>game.Ticks && (diver.DiveGoal-goal).sqrMagnitude>1,
                    "diver overlapped a different squad or ignored a clear alternative");
                diver.KnockDown(game.Map,Vector2.left,reach,game.Ticks,game);
                Check(diver.DiveGoal==at,"blast pushed a soldier through another squad");
                other.Position=goal+Vector2.up*5;
                int later=diver.DiveUntil+Posture.ChangeTicks(Stance.Stand,Stance.Prone);
                (diver.Stance,diver.Change)=(Stance.Stand,new(Stance.Stand));
                diver.Dive(game.Map,at+Vector2.right,later+40,later,game);
                Check((diver.DiveGoal-goal).sqrMagnitude<.01f,"vacated landing remained reserved");
            }
        }

        static void GunTruck()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,thornFaction:Faction.FreeTowns));
            game.StageEncounter(0);
            var at=game.Map.Size.Center;
            var gun=game.StageCheck(1,Role.IFV,at).Leader;
            var truck=game.StageCheck(-1,Role.Warden,at+Vector2.right*11).Leader;
            var escort=game.StageCheck(-1,Role.Line,at+Vector2.up*40);
            foreach (var man in escort.People) CheckStage.Silence(man);
            gun.TurretFacing=gun.Facing;
            Check(!truck.CanFireAt(gun) && gun.CanFireAt(truck),"mounted gun could penetrate a closed IFV or its cannon could not answer");
            int aim=Mathf.Max(gun.Team.Vehicle.Gun.SettleTicks,Laws.SearchTicks(gun,truck,truck.Position-gun.Position,game.Ticks));
            int ammo=gun.Ammo;
            Check(game.AdvanceUntil(Person.ScanInterval+aim,()=>gun.Ammo<ammo) && gun.Target==truck,
                "the IFV did not fire on the close technical after scanning and settling");
        }

        static void Priorities(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            Person Unit(Role role,int side=1) => new Section(0,side,role,"Sample",at,-1,map,0).Leader;
            var rifle=Unit(Role.Line);
            var tank=Unit(Role.Tank,-1);
            var anti=Unit(Role.AntiArmor);
            var sniper=Unit(Role.Sniper);
            var guard=Unit(Role.Guard,-1);
            var rivalRifle=Unit(Role.Line,-1);
            var ifv=Unit(Role.IFV);
            var open=new Section(1,-1,ifv.Team.Stats,"Open",at,-1,map,10,faction:Faction.FreeTowns).Leader;
            Check(new Sighting(ifv,100,"Scout").ClosedArmour && !new Sighting(open,100,"Scout").ClosedArmour,
                "a gunner in an open mount received the protection of a closed turret");
            foreach (var role in new[]{Role.Warden,Role.SPG9,Role.Branik,Role.Katyusha,Role.Himars,Role.Sokol})
            {
                var attacker=Unit(role,-1);
                attacker.ThreatenedKey=ifv.Key;
                attacker.ThreatUntil=100+Person.ContactMemory;
                Check(ifv.TargetScore(attacker,70*70,100)<ifv.TargetScore(rivalRifle,25,100),$"ignored a firing {role}");
            }
            foreach (var role in new[]{Role.Hauler,Role.Ambulance,Role.Mole,Role.BlackHawk,Role.Medic})
                Check(ifv.TargetScore(Unit(role,-1),25,100)==4*(ifv.RangeSquared+1)+25,$"{role} lost fallback priority");
            var transport=Unit(Role.BlackHawk,-1);
            transport.Flight.SetLevel(10,0);
            Check(ifv.TargetScore(transport,25,100)==ifv.RangeSquared+1+25,"airborne transport lost priority over ground support");
            Check(anti.TargetScore(Unit(Role.IFV),25,100)==float.MaxValue,"launcher accepted a friendly IFV");
            Check(anti.TargetScore(tank,70*70,100)<anti.TargetScore(rivalRifle,5*5,100),"ignored armor");
            Check(sniper.TargetScore(guard,40*40,100)<sniper.TargetScore(rivalRifle,35*35,100),"ignored gunner");
            sniper.Velocity=Vector2.right*2;
            Check(guard.TargetScore(sniper,30*30,100)<guard.TargetScore(rifle,30*30,100),"ignored crossing contact");
            rifle.Facing=Vector2.right;
            tank.Position=rifle.Position+Vector2.right*15;
            rifle.NextThrow=101;
            Check(rifle.TargetScore(tank,225,100)<float.MaxValue,"a grenade cooldown hid an exposed gunner");
            tank.ShelterCrewUntil=120;
            for (int t=81;t<=100;t++) tank.AdvanceCrew(t);
            Check(rifle.TargetScore(tank,225,100)==float.MaxValue,"selected armor during personal cooldown");
            rifle.Acquire(tank,101);
            rifle.Track(map,101);
            Check(rifle.Target==tank,"acquisition restarted a ready grenade cooldown");
            var infantry=new Section(1,-1,Role.Line,"Contact",at,-1,map,20).Leader;
            foreach (var member in anti.Team.People)
            {
                float reach=Person.RangeAgainstInfantry(member.Member.Sidearm.Family);
                bool Rifle(float squared) => member.TargetScore(infantry,squared,100)<float.MaxValue;
                Check(reach>0 && !member.LauncherFor(infantry) && Rifle(reach*reach) && !Rifle(reach*reach+1),
                    "reported covering weapon disagreed with the launcher team at the range limit");
                member.LauncherCalled=true;
                Check(Rifle(25)!=member.Member.CarriesLauncher,"launcher left a reported tank for infantry");
                member.LauncherCalled=false;
            }
            rifle.Team.NextAreaEvent=120;
            rifle.Track(map,102);
            Check(rifle.Target==null && rifle.TargetScore(tank,225,103)==float.MaxValue,
                "section cooldown left a rifleman focused on armor");
            float steady=rifle.MovementAccuracy();
            rifle.Velocity=Vector2.right*.6f;
            float shuffle=rifle.MovementAccuracy();
            rifle.Velocity=Vector2.right*rifle.Team.Stats.Speed;
            float walk=rifle.MovementAccuracy();
            rifle.Velocity=Vector2.right*6;
            Check(steady>shuffle && shuffle>walk && walk>rifle.MovementAccuracy(),"flat movement accuracy");
        }

        static void Triage(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Medic,at);
            var medic=team.Leader;
            var patients=game.StageCheck(1,Role.Line,at+Vector2.up*6).People;
            // One observer on this tick; the actual sector and visibility
            // pass must prefer a nearly expired case over two nearer people.
            foreach (var p in team.People) p.NextCheck=20;
            foreach (var p in patients) p.NextCheck=20;
            // Their own are too spent to see to them.
            foreach (var p in patients) (p.Health,p.Fatigue)=(Condition.Injured,.9f);
            medic.NextCheck=0;
            patients[0].Position=at+Vector2.up*2;
            patients[0].Health=Condition.Injured;
            patients[1].Position=at+Vector2.up*4;
            patients[1].Health=Condition.Unable;
            var urgent=patients[2];
            urgent.Position=at+Vector2.up*9;
            urgent.Health=Condition.Unable;
            urgent.Bleeding=urgent.AidDeadline-80;
            game.Tick();
            Check(urgent.Helper==medic && medic.Duty==Duty.Assisting && patients[1].Helper==null,
                "medic ignored urgent visible case");
            team.LastOrder=1;
            medic.Accept(game.Map,medic.Position,1);
            Check(urgent.Helper==null && !medic.Walking && !medic.ReturningPatient,
                "stop retained the reservation");
            medic.Step(game.Map,2);
            Check(float.IsFinite(medic.AidCost(urgent,81,3)),"a waiting medic left a dying man alone");
            team.Accepted.Kind=Intent.Hold;
            Check(float.IsPositiveInfinity(medic.AidCost(urgent,81,3)),"hold permitted a distant pickup");
            // Two blocked candidates must not take turns winning every scan.
            var map=new Battlefield(flat);
            var helper=new Section(3,1,Role.Medic,"Local",at,-1,map,90).Leader;
            for (int x=0;x<map.Size.Width;x++) map.Routes.Block(new Vector2(x+.5f,164.5f),.51f,Travel.Foot);
            helper.Assist(map,urgent,null,10);
            uint oneRetry=helper.AidFingerprint(10);
            var second=patients[0];
            second.Position=urgent.Position+Vector2.right;
            helper.Assist(map,second,tick:11);
            Check(urgent.Helper==null && second.Helper==null && float.IsPositiveInfinity(helper.AidCost(urgent,81,12)) &&
                float.IsPositiveInfinity(helper.AidCost(second,82,12)) && float.IsFinite(helper.AidCost(patients[1],16,12)),
                "failed approach did not back off per patient");
            Check(helper.AidFingerprint(12)!=oneRetry,"a second blocked patient disappeared from the checksum");
            second.Wound(true,13);
            Check(helper.AidFingerprint(13)==oneRetry,"a new injury kept the old deferral in the checksum");
            Check(float.IsFinite(helper.AidCost(second,82,13)) && float.IsFinite(helper.AidCost(urgent,81,171)),
                "deferral hid a new injury or outlived the failed approach");

            // The nearest reachable point is the helper's own cell after the
            // patient moves across the blocked row. No walking leg times out.
            var hurt=helper.Team.People[1];
            hurt.Health=Condition.Injured;
            hurt.Position=helper.Position=helper.Goal=at+Vector2.up*6;
            helper.Assist(map,hurt,tick:180);
            hurt.Position+=Vector2.up*2;
            for (int tick=181;tick<=420;tick++) helper.Step(map,tick);
            Check(hurt.Helper==helper && !helper.Walking && hurt.Aid==0 &&
                helper.CarePartner==null && hurt.CarePartner==null,"blocked approach counted as treatment");
            helper.Step(map,421);
            Check(hurt.Helper==null && !helper.InCare && float.IsPositiveInfinity(helper.AidCost(hurt,4,422)) &&
                float.IsFinite(helper.AidCost(hurt,4,581)),"stopped helper kept the patient or missed retry");
            var relief=helper.Team.People[2];
            relief.Position=hurt.Position;
            relief.Assist(map,hurt,tick:422);
            relief.Step(map,422);
            Check(hurt.Helper==relief && hurt.Aid>0 && relief.CarePartner==hurt.Name && hurt.CarePartner==relief.Name,
                "available helper could not take over");
        }

        static void Volunteers(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Guard,at);
            var hurt=team.People[1];
            hurt.Position=at+Vector2.up*3;
            hurt.Health=Condition.Injured;
            foreach (var p in team.People) p.NextCheck=0;
            game.Tick();
            var first=hurt.Helper;
            Check(first?.Team==team && first!=team.Leader,"nobody offered routine aid");
            var second=team.People.First(p=>p!=hurt && p!=first && p!=team.Leader);
            var steady=team.People.First(p=>p!=hurt && p!=first && p!=second);
            second.Health=Condition.Unable;
            Check(steady.AvailableForAid(2),"a second man waited until the first was dressed");
            var enemy=game.StageCheck(-1,Role.Line,at+Vector2.up*90).Leader;
            steady.Acquire(enemy,2);
            Check(steady.CanShoot && !steady.AvailableForAid(2),"a rifleman left his target for a dressing");
            steady.Acquire(null,3);
            first.Wound(true);
            Check(hurt.Helper==null && steady.AvailableForAid(3) && float.IsFinite(steady.AidCost(second,9,3)),
                "loss of helper left a stale claim");
            var stranger=game.StageCheck(1,Role.Line,at+Vector2.up*10).Leader;
            stranger.Health=Condition.Unable;
            Check(steady.AidCost(second,100,3)<=steady.AidCost(stranger,100,3) && float.IsFinite(steady.AidCost(stranger,100,3)),
                "a gun crew left its own man or a neighbour lying ten metres away");
        }

        // Whoever is out of the fire sees to his own man first, whatever the squad is ordered to do. One goes, the
        // others carry on, and both follow them afterwards.
        static void OwnManFirst(Vale flat,Vector2 at)
        {
            (Skirmish game,Section team,Group group) Squad(Vale land,Role role=Role.Line)
            {
                var game=land.Encounter();
                var team=game.StageCheck(1,role,at);
                return (game,team,game.Groups[team.Id]);
            }
            bool Until(Skirmish game,int seconds,Func<bool> done)
            {
                game.AdvanceUntil(seconds*Production.TicksPerSecond,done);
                return done();
            }
            int Away(Section team) => team.People.Count(p=>p.Duty is Duty.Assisting or Duty.Carrying);
            Person Last(Section team) => team.People.Where(p=>p!=team.Leader).OrderBy(p=>p.Position.y).First();

            // On the march the last man goes down. The squad doesn't stop, and it isn't the leader who turns back.
            var goal=at+Vector2.up*60;
            {
                var (game,team,group)=Squad(flat);
                Check(game.Move(group,goal) && Until(game,20,()=>team.Leader.Position.y>at.y+12),"the squad never set out");
                var fallen=Last(team);
                fallen.Wound(true,game.Ticks);
                float reached=team.Leader.Position.y;
                Check(Until(game,3,()=>fallen.Helper!=null),"a squad marched on and left its own man to die");
                var helper=fallen.Helper;
                Check(helper.Team==team && helper!=team.Leader,"the leader dropped out although others were free");
                Check(Until(game,40,()=>fallen.Health==Condition.Fit),"the helper never got him back on his feet");
                Check(team.Leader.Position.y>reached+15,"the march waited for the rescue");
                Check(Until(game,90,()=>!team.MembersInTransit) && (helper.Position-helper.MarchGoal).magnitude<1 &&
                    (fallen.Position-fallen.MarchGoal).magnitude<1,"the two never followed the others");
            }

            // Hold keeps the squad in place. Releasing it restores rescue and return.
            foreach (var role in new[]{Role.Line,Role.Guard})
            {
                var (game,team,group)=Squad(flat,role);
                game.Stop(group);
                Check(Until(game,10,()=>team.Holding && !team.MembersInTransit),"the squad never held");
                var fallen=team.People[2];
                fallen.Position=fallen.Previous=at+Vector2.up*14;
                fallen.Wound(true,game.Ticks);
                Check(!Until(game,2,()=>fallen.Helper!=null || Away(team)!=0),"a helper left Hold");
                Check(game.Move(group,at) && Until(game,5,()=>fallen.Helper!=null),"no rescue after releasing Hold");
                var helper=fallen.Helper;
                var place=helper.Goal;
                Check(Until(game,40,()=>fallen.Health==Condition.Fit) && Away(team)==0,"rescue after Hold failed");
                Check(Until(game,20,()=>!helper.Walking) && (helper.Position-place).magnitude<.5f,"the helper never went back to his place");
            }

            // Any new order, whether the helper is still on his way or already at work: the squad obeys at once, the wounded
            // man keeps his help, and both follow.
            var farm=CheckTerrain.Flat();
            var lot=new Vector2((int)at.x+24,(int)at.y+10);
            farm.props=new[]{new Vale.Prop {model="Farm",x=lot.x,z=lot.y,size=1,radius=3.6f}};
            foreach (bool there in new[]{false,true})
            foreach (int order in new[]{0,1,2})
            {
                var (game,team,group)=Squad(farm);
                var house=game.Map.StructureAt(lot);
                string what=(order==0 ? "a hold" : order==1 ? "a march" : "a house")+(there ? " during treatment" : " on his way");
                var fallen=team.People[^1];
                fallen.Position=fallen.Previous=at+Vector2.down*16;
                fallen.Wound(true,game.Ticks);
                Check(Until(game,20,()=>fallen.Helper!=null && (!there || fallen.Helper.Helping)),"no helper before "+what);
                var helper=fallen.Helper;
                if (order==0) game.Stop(group);
                else Check(order==1 ? game.Move(group,goal) : game.Garrison(group,house),"refused "+what);
                Check(Until(game,5,()=>team.LastOrder==group.Issued && helper.LastOrder==team.LastOrder),"never heard "+what);
                if (order==0 && !Person.InAidReach(game.Map,helper.Position,fallen.Position))
                {
                    Check(!Until(game,2,()=>helper.Walking || fallen.Helper!=null),"Hold did not cancel the approach");
                    Check(game.Move(group,at) && Until(game,5,()=>fallen.Helper!=null),"no rescue after cancelling Hold");
                }
                Check(Until(game,1,()=>fallen.Helper!=null) && Away(team)==1,what+" took the help away from him");
                helper=fallen.Helper;
                if (order==1) Check(Until(game,4,()=>team.Leader.Walking),"the rescue held up "+what);
                Check(Until(game,32+CheckLuck.CareTicks(fallen,false)/Production.TicksPerSecond,()=>fallen.Health==Condition.Fit),what+" cost the wounded man his life");
                Check(order switch
                {
                    0 => Until(game,20,()=>!helper.Walking),
                    1 => Until(game,120,()=>!team.MembersInTransit) && (fallen.Position-fallen.MarchGoal).magnitude<1 && (helper.Position-helper.MarchGoal).magnitude<1,
                    _ => Until(game,90,()=>fallen.Inside && helper.Inside && !team.MembersInTransit)
                },"the two never followed "+what);
            }

            // Not under fire, and nobody drops out of a charge. As soon as it is over, one goes back.
            {
                var (game,team,group)=Squad(flat);
                var fallen=team.People[2];
                fallen.Position=fallen.Previous=at+Vector2.up*9;
                fallen.Wound(true,game.Ticks);
                foreach (var p in team.People) p.Suppress(at+Vector2.up*60,.1f,game.Ticks);
                while (Array.Exists(team.People,p=>p.Mobile && p.UnderFire(game.Ticks+1)))
                {
                    game.Tick();
                    Check(Away(team)==0 || !fallen.Helper.UnderFire(game.Ticks),"somebody ran out while he was under fire");
                }
                Check(Until(game,2,()=>fallen.Helper!=null),"nobody went once the fire had lifted");
            }
            {
                var (game,team,group)=Squad(flat);
                goal=at+Vector2.up*34;
                Check(game.Move(group,goal,run:true) && Until(game,20,()=>team.Leader.Position.y>at.y+8 && Skirmish.NearPlace(goal,Last(team).Position)),"the charge never came within rescue range");
                var fallen=Last(team);
                fallen.Wound(true,game.Ticks);
                var gone=new System.Collections.Generic.HashSet<Person>();
                while (team.Leader.Walking)
                {
                    game.Tick();
                    // Whoever has reached his own place has finished his charge.
                    foreach (var p in team.People)
                        Check(p.Duty!=Duty.Assisting || !gone.Add(p) || (p.Position-p.MarchGoal).magnitude<1,"somebody dropped out of a charge");
                }
                Check(Until(game,4,()=>fallen.Helper!=null),"nobody went back after the charge");
            }

            // Nobody sets out for a man he can't reach alive.
            {
                var (game,team,group)=Squad(flat);
                var fallen=team.People[2];
                fallen.Position=fallen.Previous=at+Vector2.up*40;
                fallen.Wound(true,game.Ticks);
                var rescuer=team.People[1];
                fallen.Bleeding=fallen.AidDeadline-8*Production.TicksPerSecond;
                Check(game.Move(group,goal) && Until(game,5,()=>rescuer.Walking),"no march for rescue deadline check");
                float gap=(fallen.Position-team.People[1].Position).sqrMagnitude;
                Check(float.IsPositiveInfinity(team.People[1].AidCost(fallen,gap,game.Ticks)),"set out for a man forty metres off with eight seconds left");
                fallen.Bleeding=0;
                Check(float.IsFinite(team.People[1].AidCost(fallen,gap,game.Ticks)),"left a man who could have been reached in time");
            }
        }

        static void TrenchCare(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            map.Excavate(at-Vector2.up*7,at+Vector2.up*7);
            var team=new Section(0,1,Role.Line,"Watch",at,-1,map,0);
            team.TrenchPaths=new TrenchWalk();
            var patient=team.Leader;
            var helper=team.People[1];
            patient.Position=patient.Previous=at;
            helper.Position=helper.Goal=at-Vector2.up;
            var goal=at+Vector2.up*4;
            team.LastOrder=team.MarchOrder=team.TrenchOrder=1;
            patient.MarchGoal=goal;
            patient.Accept(map,goal,1);
            patient.Suppress(at+Vector2.right*20,.2f,1);
            patient.Wound(true,1);
            helper.Assist(map,patient,tick:1);
            Check(patient.Helper==helper,"missing volunteer at the trench");
            for (int t=2;t<=110;t++)
            {
                helper.Strain=1;
                helper.Step(map,t);
                patient.Step(map,t);
            }
            Check(patient.Helper==null && !helper.InCare,"pinned volunteer prevented relief at the patient");

            var medic=new Section(1,1,Role.Medic,"Relief",at+Vector2.up,-1,map,40).Leader;
            medic.Assist(map,patient,tick:111);
            // The fright of being hit has long worn off. These rounds came over while he is being dressed.
            patient.Strain=.2f;
            patient.ReceiveAid(.999f);
            patient.Step(map,111);
            medic.Step(map,111);
            Check(patient.Health==Condition.Injured && patient.Stance==Stance.Prone && patient.Strain>0,
                "stabilization raised the patient or erased pressure before the next step");
            patient.Step(map,112);
            Check(patient.InTrench && patient.Sheltered && patient.Stance==Stance.Prone && !patient.Walking,
                "treatment lifted the patient out of cover");
            // Both people receive a new post while the second stage of care is active.
            var corner=at-Vector2.up*2;
            goal=corner+Vector2.left*3;
            map.Excavate(corner,goal+Vector2.left);
            team.LastOrder=team.MarchOrder=team.TrenchOrder=2;
            patient.MarchGoal=goal;
            medic.Team.LastOrder=medic.Team.MarchOrder=1;
            medic.MarchGoal=medic.Position+Vector2.up*.75f;
            Check(patient.Accept(map,goal,2) && medic.Accept(map,medic.MarchGoal,1) &&
                patient.Helper==medic && patient.Duty==Duty.Resting && patient.Goal==goal && !patient.Walking && !medic.Walking,
                "a new post started a route during treatment");
            medic.Suppress(at+Vector2.right*20,.2f,112);
            patient.ReceiveAid(.999f);
            medic.Step(map,112);
            Check(patient.Helper==null && !medic.InCare && medic.Destination==medic.MarchGoal,
                "completed aid retained the claim or lost the helper's nearby post");
            medic.Step(map,113);
            patient.Step(map,113);
            Check(patient.Health==Condition.Fit && patient.Helper==null && patient.Stance==Stance.Prone &&
                patient.Position==at && !patient.Walking,"discharge resumed the march under pressure");
            int release=patient.RestUntil;
            team.LastOrder=team.MarchOrder=team.TrenchOrder=3;
            // The roll call missed this casualty. All the posts are taken.
            patient.MarchGoal=default;
            Check(release>114 && patient.Accept(map,at,3) && patient.Goal==at && patient.Duty==Duty.Resting,
                "missing a trench post ended recovery");
            patient.Suppress(at+Vector2.right*20,.2f,114);
            patient.Step(map,114);
            Check(patient.RestUntil>release && patient.Position==at && patient.Stance==Stance.Prone,
                "fresh fire failed to keep the unassigned patient low");
            release=patient.RestUntil;
            team.LastOrder=team.MarchOrder=team.TrenchOrder=4;
            patient.MarchGoal=goal=corner+Vector2.left*3.5f;
            Check(patient.Accept(map,goal,4) && patient.Goal==goal &&
                patient.Duty==Duty.Resting && !patient.Walking,"a later post cut short recovery");
            int next=115;
            for (;next<=220 && !patient.Walking;next++)
            {
                if (next==release) team.OrderedStance=Stance.Prone;
                patient.See(new Sighting(90,next,"Contact",at+Vector2.right*20,Vector2.left,Role.Line));
                patient.Step(map,next);
                if (next<release) Check(patient.Position==at && !patient.Walking && patient.Stance==Stance.Prone,
                    "a changed post lifted the patient before incoming fire eased");
            }
            Check(patient.FollowingTrench && patient.Destination==goal && patient.Stance==Stance.Prone,
                "recovery lost the trench order or stood up to resume it");
            for (;next<=460 && !patient.AtTrench;next++)
            {
                patient.Previous=patient.Position;
                patient.CheckPassage(map.Routes);
                patient.Step(map,next);
                Check(TrenchWalk.OnFloor(map,patient.Previous,patient.Position) && patient.Stance==Stance.Prone,
                    "recovered walker cut across the bank or lost the prone order");
            }
            Check(patient.AtTrench && patient.Position==goal,"patient did not reach the replacement post");

            // The bank counts as rough cover, but is not the floor.
            var cut=at+Vector2.right*12;
            map.Excavate(cut-Vector2.up*5,cut+Vector2.up*5);
            var fallen=team.People[2];
            var carrier=team.People[3];
            fallen.Position=cut+Vector2.right;
            carrier.Position=carrier.Goal=fallen.Position+Vector2.right;
            fallen.Wound(true,next);
            uint beforePickup=fallen.AidFingerprint(next);
            carrier.Assist(map,fallen,tick:next);
            carrier.Step(map,next);
            Check(fallen.Duty==Duty.Evacuated && fallen.Aid==0,"treated on the bank or credited aid at pickup");
            var refuge=carrier.Destination;
            for (int t=next+1;t<=next+100 && carrier.Walking;t++)
            {
                // KeepsTrench checks the whole step from the previous tick.
                carrier.Previous=carrier.Position;
                carrier.CheckPassage(map.Routes);
                carrier.Step(map,t);
            }
            Check(!carrier.Walking && carrier.Position==refuge,
                $"carrier stopped at {carrier.Position} before reaching {refuge}");
            Check(fallen.Duty==Duty.Recovering,$"patient remained {fallen.Duty} after arrival");
            Check(map.CutWeight(fallen.Position)>=Battlefield.TrenchFloor,
                $"carrier reached {refuge} but left the patient on the bank at {fallen.Position}");
            Check(fallen.Aid==0 && fallen.AidFingerprint(next)!=beforePickup,
                "a completed drop-off looked like a fresh pickup before treatment");

            // A walking wound can start its own rest before the helper arrives.
            var squad=new Section(2,1,Role.AntiArmor,"Screen",at,-1,map,60);
            var launcher=squad.Leader;
            var partner=squad.People[1];
            launcher.Position=launcher.Goal=at;
            partner.Position=partner.Goal=at+Vector2.up;
            launcher.Wound(false,1);
            launcher.Step(map,1);
            Check(launcher.Duty==Duty.Resting,"walking casualty skipped the first rest");
            partner.Assist(map,launcher,tick:2);
            partner.Suppress(at+Vector2.right*20,.2f,2);
            launcher.Aid=.999f;
            partner.Step(map,2);
            Check(launcher.Health==Condition.Fit && launcher.Stance==Stance.Prone,"late treatment raised a resting casualty");
            launcher.Target=new Section(3,-1,Role.Tank,"Tank",at+Vector2.right*40,-1,map,80).Leader;
            launcher.Step(map,3);
            Check(launcher.CanShoot && launcher.Stance==Stance.Prone,"aiming overrode recovery under fire");
        }

        static void TrenchTraffic(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var pickup=at-Vector2.up*4;
            var handoff=at+Vector2.up*2.5f;
            map.Excavate(pickup-Vector2.up,handoff+Vector2.up);
            var team=new Section(0,1,Role.Medic,"Relief",pickup,-1,map,0);
            var medic=team.Leader;
            var patient=team.People[1];
            medic.Position=medic.Goal=patient.Position=pickup;
            patient.Health=Condition.Unable;
            medic.Assist(map,patient,handoff);
            medic.Step(map,1);
            Check(medic.FollowingTrench && medic.Passenger==patient,"missing protected carry");

            var truck=new RoadUser(new Section(1,1,Role.Hauler,"Truck",at,-1,map,20).Leader);
            truck.Begin(at,Vector2.right,false,at,0);
            var nav=map.Routes;
            nav.Traffic.Add(truck);
            nav.Walkers.Build(nav.Traffic);
            for (int tick=2;tick<=360 && medic.Passenger!=null;tick++)
            {
                if (tick==181)
                {
                    nav.Traffic.Clear();
                    nav.Walkers.Build(nav.Traffic);
                }
                medic.Previous=medic.Position;
                medic.ShareRoad(map,tick,medic.CheckPassage(nav));
                medic.Step(map,tick);
                if (tick==60) Check(medic.Pickup(tick,1)==1,"blocked carrier still circling the patient");
                Check(TrenchWalk.OnFloor(map,medic.Previous,medic.Position) &&
                    map.CutWeight(patient.Position)>=Battlefield.TrenchFloor,"carry left the trench to pass a truck");
                if (tick<=180) Check(medic.FollowingTrench && medic.Passenger==patient &&
                    medic.Position.y<=at.y-RoadUser.HalfWidth,"parked truck caused a crossing or early drop");
            }
            Check(medic.Position==handoff && patient.Duty==Duty.Recovering,"carry did not resume after the truck left");

            // A way around the obstruction exists only over the bank.
            var relief=new Section(2,1,Role.Medic,"Relief",pickup,-1,map,40);
            var far=relief.Leader;
            var near=relief.People[1];
            var fallen=new Section(3,1,Role.Line,"Line",pickup,-1,map,60).Leader;
            far.Position=far.Previous=far.Goal=handoff;
            near.Position=near.Previous=near.Goal=pickup;
            fallen.Position=fallen.Previous=pickup;
            fallen.Wound(true,361);
            nav.Scenery(at,1,Travel.Foot,false);
            nav.NewTick(362);
            Check(nav.Reachable(handoff,pickup,Travel.Foot) && !nav.OpenSegment(handoff,pickup,Travel.Foot),
                "expected an open-ground detour around the closed trench");
            far.Assist(map,fallen,tick:362);
            Check(fallen.Helper==null && !far.Walking && !far.InCare,
                "a blocked approach kept the patient from a closer helper");
            near.Assist(map,fallen,handoff,362);
            near.Step(map,362);
            Check(fallen.Helper==near && fallen.Aid>0 && fallen.Position==pickup && !near.Walking &&
                !near.ReturningPatient,"a blocked evacuation displaced the patient or delayed treatment");
            near.Wound(true,363);
            nav.Scenery(at,1,Travel.Foot,true);
            nav.NewTick(522);
            far.Assist(map,fallen,tick:522);
            Check(fallen.Helper==far && far.FollowingTrench,"relief missed the reopened trench after retry");
        }

        static void LiftFromGround(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var crew=new Section(0,1,Role.Medic,"Pickup",at,-1,map,0).People;
            var medic=crew[0];
            var patient=crew[1];
            var exit=at+Vector2.right*8;
            // Within reach, but on the wrong side. The first carry step used to move the patient 2.38 m.
            medic.Position=medic.Goal=at-Vector2.right*1.5f;
            medic.Facing=Vector2.right;
            patient.Position=at;
            patient.Wound(true,1);
            medic.Assist(map,patient,exit,1);
            int lift=0;
            for (int tick=2;tick<240;tick++)
            {
                map.Routes.NewTick(tick);
                medic.Previous=medic.Position;
                patient.Previous=patient.Position;
                medic.Step(map,tick);
                patient.Step(map,tick);
                Check((medic.Position-medic.Previous).sqrMagnitude<=.35f*.35f &&
                    (patient.Position-patient.Previous).sqrMagnitude<=.35f*.35f,"rescue jumped a stride");
                var helper=new Motion(medic,1,tick,forView:true);
                var load=new Motion(patient,1,tick,forView:true);
                Check(helper.Pickup==load.Pickup,"helper and casualty lifted at different times");
                if (helper.Pickup<0 && lift!=0) break;
                if (helper.Pickup>=0 && lift==0)
                {
                    lift=tick;
                    Check(medic.Position.x>at.x+.8f && helper.Pickup==0 && helper.Helping && load.Shouldered,
                        "wrong shoulder");
                }
                if (helper.Pickup<1)
                    Check(patient.Position==at && (lift==0 || medic.Stance==Stance.Crouch),"moved before lifting");
                else Check(lift>0 && tick-lift>=30,"lift finished early");
            }
            Check(lift>0 && patient.Duty==Duty.Recovering && (patient.Position-exit).sqrMagnitude<1,
                "did not set casualty down at care");
        }

        enum Rescue { Fire, Quiet, Beside, Open, Interrupted, Squadmate, OnRoute, Behind }

        static void RescueUnderFire(Vale flat,Vector2 at)
        {
            foreach (Rescue scene in Enum.GetValues(typeof(Rescue)))
            {
                var game=flat.Encounter();
                var map=game.Map;
                var door=at+Vector2.right*32;
                game.Complete(new Assignment { Type=Works.Clinic, Side=1, Start=door, End=door });
                bool medic=scene!=Rescue.Squadmate;
                var team=game.StageCheck(1,medic ? Role.Medic : Role.Line,at);
                var helper=team.Leader;
                var patient=team.People[1];
                helper.Position=helper.Previous=helper.Goal=at;
                patient.Position=patient.Previous=at-Vector2.right;
                patient.Wound(true,0);
                var cover=at+Vector2.right*(scene==Rescue.Beside ? 2 : 6);
                if (scene!=Rescue.Open) map.Excavate(cover-Vector2.up*3,cover+Vector2.up*3);
                if (scene==Rescue.Behind)
                {
                    var near=at-Vector2.right*4;
                    map.Excavate(near-Vector2.up*3,near+Vector2.up*3);
                }
                helper.Assist(map,patient);
                var station=helper.ReturnTo;
                Check(medic ? station?.Site==game.Company.Sites[1] : !station.HasValue,$"{scene} wrong station");
                int stops=0;
                bool dragged=false,carried=false;
                for (int tick=1;tick<=900;tick++)
                {
                    map.Routes.NewTick(tick);
                    helper.Previous=helper.Position;
                    patient.Previous=patient.Position;
                    bool shot=scene switch
                    {
                        Rescue.Quiet => false,
                        Rescue.Open => tick==1,
                        Rescue.OnRoute => tick>=41,
                        _ => true
                    };
                    if (shot && tick%Production.TicksPerSecond==1)
                        helper.Suppress(scene==Rescue.Behind ? door : at+Vector2.up*40,Laws.PassStrain(1,helper.Pinned),tick);
                    helper.CheckPassage(map.Routes);
                    helper.Step(map,tick);
                    Check(patient.Helper==helper,$"{scene} lost patient");
                    if (helper.Passenger==patient)
                    {
                        Check(helper.ReturnTo==station,$"{scene} lost station");
                        var pose=new Motion(patient,1,tick,forView:true);
                        Check(pose.BeingDragged==(pose.Pickup>=0 && helper.Dragging) &&
                            pose.Shouldered==(pose.Pickup>=0 && !helper.Dragging),
                            $"{scene} patient and helper disagree");
                        if (helper.Dragging)
                        {
                            dragged=true;
                            if (scene==Rescue.Behind) Check(helper.Destination.x<at.x,"dragged towards fire past nearer cover");
                            Check(scene!=Rescue.Quiet && stops==0 && (scene==Rescue.Open ?
                                helper.Destination==station.Value.Point : map.CutWeight(helper.Destination)>=Battlefield.TrenchFloor),
                                $"{scene} dragged to {helper.Destination}");
                            if (scene==Rescue.Interrupted && patient.Position.x>at.x)
                            {
                                var here=patient.Position;
                                helper.Wound(true,tick);
                                Check(patient.Position==here && patient.Helper==null && patient.Duty==Duty.Recovering &&
                                    !helper.Dragging && !helper.ReturningPatient && !helper.Walking,"hit helper kept the claim");
                                break;
                            }
                        }
                        else
                        {
                            carried=true;
                            Check(medic && helper.Destination==station.Value.Point &&
                                (scene==Rescue.Quiet || scene==Rescue.OnRoute && !dragged || stops==1 ||
                                scene==Rescue.Open && !helper.UnderFire(tick)),$"{scene} carried while exposed at {tick}");
                        }
                        continue;
                    }
                    if (helper.ReturningPatient)
                    {
                        Check(++stops==1 && helper.ReturnTo==station && patient.Duty==Duty.Recovering &&
                            patient.Aid==0 && map.CutWeight(patient.Position)>=Battlefield.TrenchFloor,
                            $"{scene} bad stop at cover");
                        continue;
                    }
                    Check(patient.Duty==Duty.Recovering && (medic ?
                        (patient.Position-station.Value.Point).sqrMagnitude<16 && carried &&
                        game.BattleEvents.Count(e=>e.Kind==BattleOutcome.Saved)==1 :
                        map.CutWeight(patient.Position)>=Battlefield.TrenchFloor),$"{scene} failed delivery");
                    break;
                }
                Check(!helper.ReturningPatient && !helper.Dragging && dragged==(scene!=Rescue.Quiet) &&
                    stops==(scene is Rescue.Fire or Rescue.Beside or Rescue.OnRoute or Rescue.Behind ? 1 : 0),
                    $"{scene} incomplete rescue at {helper.Position}, {stops} stops");
            }
        }

        static void InterruptedPickup(Vale flat,Vector2 at)
        {
            var game=flat.Encounter();
            var map=game.Map;
            var crew=game.StageCheck(1,Role.Medic,at).People;
            var carrier=crew[0];
            var patient=crew[1];
            var relief=crew[2];
            var pickup=at+Vector2.up*1.5f;
            carrier.Position=carrier.Goal=at;
            patient.Position=pickup;
            patient.Wound(true);
            relief.Position=relief.Goal=at+Vector2.up*.35f;
            carrier.Assist(map,patient,at+Vector2.right*8);
            game.Tick();
            Check(carrier.Passenger==patient && carrier.Position==at && relief.Position.y>at.y+.35f,
                "crowding broke contact at pickup");

            // The way ahead stays open, but two new cuts separate the pair.
            map.Excavate(at-Vector2.up*.5f,at-Vector2.up*4);
            map.Excavate(pickup+Vector2.up*.5f,pickup+Vector2.up*4);
            Check(map.Routes.OpenSegment(at,carrier.Destination,Travel.Foot) && map.Routes.OpenSegment(at,pickup,Travel.Foot) &&
                map.CutWeight(at)>=Battlefield.TrenchFloor && map.CutWeight(pickup)>=Battlefield.TrenchFloor &&
                !TrenchWalk.OnFloor(map,at,pickup),
                "expected a bank behind the carrier");
            uint before=patient.AidFingerprint(2);
            carrier.Step(map,2);
            Check(!carrier.InCare && !carrier.Walking && patient.Helper==null &&
                patient.Duty==Duty.Recovering && patient.Position==pickup && patient.AidFingerprint(2)==before,
                "carry pulled a patient across a new bank or retained the claim");
            map.Excavate(at,pickup);
            relief.Assist(map,patient,at-Vector2.up*3,3);
            relief.Step(map,3);
            Check(relief.Passenger==patient && relief.FollowingTrench,"relief missed the joined trench");
            int tick=3;
            while (tick<90 && relief.Pickup(tick,1)<.5f)
            {
                map.Routes.NewTick(++tick);
                relief.Previous=relief.Position;
                relief.Step(map,tick);
            }
            Check(relief.Pickup(tick,1)==.5f && patient.Position==pickup,"relief moved the patient before lifting");
            relief.Wound(true,tick);
            Check(patient.Helper==null && patient.Duty==Duty.Recovering && patient.Position==pickup &&
                relief.Pickup(tick,1)<0 && patient.Pickup(tick,1)<0,"a wounded helper held on to the casualty");
        }

        static void StartLeg(Battlefield map,Person p,Vector2 at)
        {
            p.Position=p.Previous=at;
            p.Team.MarchOrder=p.Team.LastOrder=1;
            p.MarchGoal=at+Vector2.up*32;
            Check(p.Accept(map,p.MarchGoal,1) && p.Walking,"missing test route");
            p.CheckPassage(map.Routes);
        }

        // The handover itself has no grace period. At every tick compare
        // progress with a free start from the same incoming speed.
        static int Rush(Battlefield map,Person p,int tick,float distance=0,float speed=0,Person cover=null)
        {
            var start=p.Position;
            float v=p.Velocity.magnitude, metres=0, projection=1;
            for (int i=0;i<2*Production.TicksPerSecond;i++)
            {
                p.Previous=p.Position;
                p.Step(map,++tick);
                cover?.Step(map,tick);
                float top=p.FreePace;
                v=Laws.FootVelocity(Vector2.up*v,Vector2.up*top,top).y;
                metres+=v*Skirmish.Step;
                // A clear crossing can take a diagonal towards a screened lane.
                if (i==0 && p.Team.RunOrder==p.Team.LastOrder) projection=(p.Position-start).normalized.y;
                Check(projection>0 && (p.Position-start).magnitude>=.95f*metres && p.Position.y-start.y>=.95f*metres*projection,
                    $"slow start at tick {tick}, advanced {p.Position.y-start.y:F3} m of {metres*projection:F3}");
                if (metres*projection>distance && v>speed) return tick;
            }
            throw new InvalidOperationException("rush never reached its reference speed or distance");
        }

        static void OpenGround(Vale flat,Vector2 at)
        {
            OrderedCrossing(flat,at);
            HurtInCover(flat,at);
            CoverAtHisPlace(flat,at);
            var map=new Battlefield(flat);
            var team=new Section(0,-1,Role.Line,"Crossing",at,-1,map,0);
            var runner=team.Leader;
            var guard=team.People[1];
            StartLeg(map,runner,at);
            StartLeg(map,guard,at+Vector2.right*3);
            runner.Fatigue=guard.Fatigue=.2f;
            team.Overwatch=true;
            team.Bound=guard.Slot%2;
            runner.Facing=guard.Facing=Vector2.up;
            var rear=at-Vector2.up*20;
            runner.Suppress(rear,.11f,1);
            guard.Suppress(at+Vector2.up*24,.11f,1);
            runner.See(new Sighting(66,1,"Scout",at+Vector2.up*30,Vector2.down,Role.Line));
            int turn=0;
            while (turn<35 && (turn<17 || runner.Facing.y<0))
            {
                runner.Previous=runner.Position;
                runner.Step(map,++turn);
                guard.Step(map,turn);
                if (turn==17)
                    Check(runner.Facing.y<-.8f && runner.Position.y>at.y+1 && !runner.Running && runner.Target==null,
                        "lost the rear alert, sprinted backwards or acquired an unseen contact");
            }
            int handover=Rush(map,runner,turn,speed:3.8f,cover:guard);
            var pose=new Motion(runner,1,handover);
            Check(pose.Facing.y>.8f && pose.Stance==Stance.Stand && pose.Speed>3.8f &&
                runner.Running && runner.Fatigue>guard.Fatigue,
                $"exposed walker did not accelerate: {pose.Stance}, {pose.Speed:F2}");
            Check(guard.Position.y==at.y && guard.Stance!=Stance.Stand,"covering member rushed too");
            guard.CheckPassage(map.Routes);
            Check(!guard.Delayed && !guard.InPassage && guard.Fatigue<.2f,
                $"covering counted as a jam or a march: delayed={guard.Delayed}, fatigue={guard.Fatigue:F3}");
            team.Bound=runner.Slot%2;
            Rush(map,guard,handover,distance:2);
            // Rush lets a slight diagonal cost him a twentieth.
            Check(guard.Running && guard.Position.y>at.y+.95f*2,"covering member missed the handover");
            team.OrderedStance=Stance.Crouch;
            runner.Step(map,handover+1);
            Check(runner.Stance==Stance.Crouch && !runner.Running,"dash ignored explicit crouch");
            team.OrderedStance=null;
            team.Overwatch=false;
            for (int t=handover+2;t<=75;t++) runner.Step(map,t);
            Check(!runner.Running && runner.Walking && runner.Destination==runner.Goal,
                "short dash persisted after danger or cost the march order");
            team.Bound=guard.Slot%2;
            team.Overwatch=true;
            runner.See(new Sighting(66,76,"Scout",at+Vector2.up*100,Vector2.down,Role.Line));
            for (int t=76;t<=95;t++) runner.Step(map,t);
            Check(runner.Walking && !runner.Running,"distant report forced a sprint");
            team.RunOrder=team.LastOrder;
            for (int t=96;t<=105;t++) runner.Step(map,t);
            Check(runner.Running,"handovers cancelled a requested run");

            var game=new Skirmish(flat);
            var squad=game.StageCheck(1,Role.Line,at);
            foreach (var p in squad.People) StartLeg(game.Map,p,p.Position);
            var watcher=squad.People[1];
            var contact=game.StageCheck(-1,Role.Line,at+Vector2.up*30).Leader;
            watcher.See(new Sighting(contact.Key,0,"Scout",contact.Position,Vector2.down,Role.Line));
            watcher.Acquire(contact,0);
            // Before the others look up and see it too.
            squad.ChooseTurns(game);
            Check(squad.Overwatch && squad.Bound==watcher.Slot%2,"lost the only observer on handover");
            squad.Leader.Accept(game.Map,squad.Leader.Position,1);
            game.Tick();
            Check(squad.Overwatch,"a resting leader halted both mobile groups");
            StartLeg(game.Map,squad.Leader,squad.Leader.Position);
            foreach (var p in squad.People)
                if (p.Slot%2!=squad.Leader.Slot%2) p.Accept(game.Map,p.Position,1);
            game.Tick();
            Check(!squad.Overwatch && squad.Leader.Walking,"waited for a half that had already arrived");
        }

        static void OrderedCrossing(Vale flat,Vector2 at)
        {
            foreach (bool pin in new[]{false,true})
            {
                var map=new Battlefield(flat);
                map.Excavate(at+new Vector2(5,-2),at+new Vector2(5,10));
                var p=new Section(0,1,Role.Line,"Crossing",at,-1,map,0).Leader;
                StartLeg(map,p,at);
                p.Team.RunOrder=p.Team.LastOrder;
                var threat=at+new Vector2(20,55);
                p.See(new Sighting(77,1,"Contact",threat,Vector2.left,Role.IFV));
                p.Suppress(threat,.15f,1);
                int crossed=Rush(map,p,0,distance:2);
                Check(p.Duty==Duty.Moving && p.Running && p.Position.y>at.y+2 && p.Destination==p.MarchGoal,
                    $"crossing from {at} to {p.MarchGoal} at {p.Position}, {p.Duty} {p.Stance}, "+
                    $"running {p.Running}, speed {p.Velocity.magnitude:F2}, heading to {p.Destination}");
                if (pin) p.Suppress(threat,1,crossed+1);
                else
                {
                    p.Team.MarchOrder=p.Team.LastOrder=2;
                    p.Team.RunOrder=-1;
                    Check(p.Accept(map,p.MarchGoal,2),"could not change run to move");
                }
                bool tookCover=false;
                for (int t=crossed+1;t<=600;t++)
                {
                    p.Previous=p.Position;
                    p.Step(map,t);
                    tookCover|=p.Duty==Duty.Resting && p.InTrench;
                    if (!p.TravelPending && p.Duty==Duty.Waiting) break;
                }
                Check(tookCover && !p.Pinned && !p.TravelPending && (p.Position-p.MarchGoal).sqrMagnitude<.1f,
                    $"runner failed to take cover and resume after {(pin ? "pin" : "move")} at {p.Position}, {p.Duty}, covered {tookCover}");
            }
        }

        // A man who was hit on the march keeps the trench for as long as his squad reports somebody, and goes on afterwards.
        static void HurtInCover(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            map.Excavate(at+new Vector2(5,-2),at+new Vector2(5,10));
            var p=new Section(0,1,Role.Line,"Hurt",at,-1,map,0).Leader;
            StartLeg(map,p,at);
            var threat=at+new Vector2(20,55);
            const int reported=40*Production.TicksPerSecond;
            int covered=-1;
            for (int t=1;t<=reported+60*Production.TicksPerSecond;t++)
            {
                map.Routes.NewTick(t);
                if (t<reported && t%40==1) p.Hear(new Sighting(77,t,"Contact",threat,Vector2.left,Role.Line));
                if (t is 5 or 7) p.Suppress(threat,.15f,t);
                if (t==9) p.Health=Condition.Injured;
                p.Previous=p.Position;
                p.Step(map,t);
                if (covered<0 && p.InTrench && p.Duty==Duty.Resting) covered=t;
                Check(covered<0 || t>=reported || p.Sheltered && !p.Walking,$"hit, he left his cover after {t-covered} ticks with the enemy still reported");
                if (t>reported && !p.TravelPending && p.Duty==Duty.Waiting) break;
            }
            Check(covered>0 && !p.TravelPending && (p.Position-p.MarchGoal).sqrMagnitude<.1f,
                $"hit, he took cover at {covered} and ended at {p.Position} on the way to {p.MarchGoal}, {p.Duty}");
        }

        // Cover beside his place is his place. He has arrived in it, and never runs to and fro between the two.
        static void CoverAtHisPlace(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            map.Excavate(at+new Vector2(5,26),at+new Vector2(5,38));
            var p=new Section(0,1,Role.Line,"Arrived",at,-1,map,0).Leader;
            StartLeg(map,p,at);
            var threat=at+new Vector2(20,87);
            int covered=-1;
            for (int t=1;t<=180*Production.TicksPerSecond;t++)
            {
                map.Routes.NewTick(t);
                // Fired at twice, with a quiet minute between.
                int second=t/Production.TicksPerSecond;
                if (second is >=30 and <60 or >=120 and <150)
                {
                    if (t%40==1) p.Hear(new Sighting(77,t,"Contact",threat,Vector2.left,Role.Line));
                    if (t%(90*Production.TicksPerSecond)==30*Production.TicksPerSecond+2) p.Suppress(threat,.15f,t);
                }
                p.Previous=p.Position;
                p.Step(map,t);
                if (covered<0 && p.InTrench && p.Duty==Duty.Resting) covered=t;
                // The order ends with his first look round from the cover.
                Check(covered<0 || p.InTrench && (t==covered || !p.TravelPending),
                    $"in cover {(p.Position-p.MarchGoal).magnitude:F1} m from his place, he was {(p.InTrench ? "still on his way" : "off again")} after {t-covered} ticks, {p.Duty}");
            }
            Check(covered>0,$"never took the cover beside his place, {p.Duty} at {p.Position}");
        }

        static void HoldGround(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var trench=at+Vector2.right*6;
            map.Excavate(trench-Vector2.up*7,trench+Vector2.up*7);
            var squad=new Section(0,1,Role.Line,"Watch",at,-1,map,0);
            var a=squad.Leader;
            var peer=squad.People[1];
            var contact=at+Vector2.right*26;
            a.Suppress(contact,.15f,1);
            a.Step(map,1);
            var slot=a.Destination;
            Check(a.Duty==Duty.SeekingShelter && a.Walking,"no immediate move out of the open");
            peer.Position=peer.Previous=slot-Vector2.up;
            Check(peer.Accept(map,slot+Vector2.up*5,1),"crossing route refused");
            for (int t=2;t<=65;t++)
            {
                peer.Step(map,t);
                a.Step(map,t);
                Check(a.Destination==slot,"passing walker displaced an existing claim");
            }
            Check(a.Sheltered && !a.Walking,"never settled");
            Check(peer.Accept(map,slot+Vector2.up,2),"neighbour route refused");
            for (int t=66;t<=240;t++)
            {
                if (t==66 || t==99) a.Suppress(contact,.15f,t);
                peer.Step(map,t);
                a.Step(map,t);
                Check(!a.Walking && a.Position==slot,"abandoned cover for a neighbour or old spawn point");
            }
            Check(a.Duty==Duty.Waiting && a.Goal==slot,"idle position never settled after contact");

            // Only a man with an order has a station to hold.
            squad.Accepted.Kind=Intent.Move;
            squad.LastOrder=3;
            Check(a.Accept(map,at,3),"new order lost after shelter");
            for (int t=241;t<=315;t++) a.Step(map,t);
            Check(!a.Walking && a.Position==at,"did not leave cover on command");
            for (int t=316;t<=340;t++)
            {
                a.See(new Sighting(66,t,"Scout",contact,Vector2.left,Role.Line));
                a.Step(map,t);
                Check(a.Position==at && !a.Walking,"a sighting moved a stationary post");
            }
            a.Suppress(contact,.15f,341);
            a.Step(map,341);
            Check(a.Duty==Duty.SeekingShelter && a.Goal==at,"ignored fresh pressure or lost station");

            // Already displaced when a drone sends him into the trench. The original march still owns his place.
            foreach (var (hold,far) in new[]{(false,true),(true,true),(false,false)})
            {
                var unit=new Section(0,1,Role.Line,"Return",at,-1,map,0);
                var man=unit.Leader;
                unit.Accepted.Kind=Intent.Move;
                unit.MarchOrder=unit.LastOrder=1;
                Check(man.Accept(map,man.Position,1),"station refused");
                man.MarchGoal=far ? at-Vector2.right*Skirmish.OpenInterval : at;
                man.Step(map,1);
                int tick=2;
                while (tick<60 && !man.Walking) man.HideFrom(map,contact,50,(1,1),false,tick++);
                Check(man.Duty==Duty.SeekingShelter,"no refuge from drone");
                var refuge=man.Destination;
                if (hold) unit.Accepted.Kind=Intent.Hold;
                int starts=0;
                for (;tick<600;tick++)
                {
                    bool returning=man.Duty==Duty.Moving;
                    man.Step(map,tick);
                    if (!returning && man.Duty==Duty.Moving) starts++;
                }
                bool returns=far && !hold;
                Check(!man.Walking && starts==(returns ? 1 : 0) && man.StandsAt(returns ? man.MarchGoal : refuge),
                    $"return after shelter, hold {hold}, starts {starts}, at {man.Position}, refuge {refuge}, post {man.MarchGoal}");
            }
        }

        // Longer than the way takes flat on the ground, which is how he goes while the armour is in sight.
        static int CrawlTicks(Person p,float metres) =>
            Mathf.CeilToInt(metres/(p.Team.Stats.Speed*Person.CrawlPace)*Production.TicksPerSecond);

        static void ArmorCrossing(Vale flat,Vector2 at)
        {
            var obstacle=at+Vector2.up*20;
            foreach (bool occupied in new[]{true,false})
            {
                var map=new Battlefield(flat);
                var p=new Section(0,-1,Role.Line,"Crossing",at,-1,map,0).Leader;
                var goal=occupied ? obstacle : at+Vector2.up*44;
                p.Team.LastOrder=p.Team.MarchOrder=1;
                p.MarchGoal=goal;
                Check(p.Accept(map,goal,1),"armor crossing refused");
                p.Team.Overwatch=true;
                p.Team.Bound=1;
                int searches=map.Routes.Searches;
                var beside=obstacle+Vector2.right*14;
                int seen=occupied ? 500 : CrawlTicks(p,Vector2.Distance(at,beside)+Vector2.Distance(beside,goal));
                for (int t=1;t<=seen;t++)
                {
                    p.Previous=p.Position;
                    if (t%10==1) p.See(new Sighting(77,t,"Contact",obstacle,Vector2.down,Role.Tank));
                    p.Step(map,t);
                    Check((p.Position-obstacle).sqrMagnitude>=8*8 && p.Goal==goal && !p.Stalled,
                        $"walked into known vehicle or lost route at {t}, {p.Position}");
                }
                Check(map.Routes.Searches-searches<6,"repeated route searches around a parked vehicle");
                if (occupied)
                {
                    Check(p.Walking && p.Velocity.sqrMagnitude<.01f && p.Facing.y>.7f,
                        "failed to stop short of occupied destination");
                    p.Team.Overwatch=false;
                    for (int t=501;t<=750;t++) p.Step(map,t);
                }
                Check(!p.Walking && (p.Position-goal).sqrMagnitude<.1f,
                    $"failed to {(occupied ? "resume" : "go around")} at {p.Position}");
            }
        }

        static void MultiAmbushInterrupt(Vale flat,Vector2 at)
        {
            var first=at+new Vector2(8,30);
            var second=at+new Vector2(-6,90);
            var goal=at+Vector2.up*120;
            var tank=at+new Vector2(28,105);
            foreach (var (sustained,flank) in new[]{(true,false),(false,false),(false,true)})
            {
                var map=new Battlefield(flat);
                map.Excavate(first-Vector2.up*4,first+Vector2.up*4);
                map.Excavate(second-Vector2.up*4,second+Vector2.up*4);
                var p=new Section(0,1,Role.Line,"Advance",at,-1,map,0).Leader;
                p.Team.LastOrder=p.Team.MarchOrder=1;
                p.MarchGoal=goal;
                Check(p.Accept(map,goal,1),"long advance refused");
                bool seen=false, fired=false;
                int stops=0;
                for (int t=1;t<=CrawlTicks(p,Vector2.Distance(at,goal));t++)
                {
                    map.Routes.NewTick(t);
                    p.Previous=p.Position;
                    p.CheckPassage(map.Routes);
                    // A single vehicle keeping pace changes position without breaking contact.
                    if (p.Position.y>=first.y && (!seen || sustained && t%10==0))
                    {
                        var contact=sustained ? p.Position+new Vector2(28,75) : tank;
                        p.See(new Sighting(77,t,"Contact",contact,Vector2.left,Role.Tank));
                        seen=true;
                    }
                    if (!sustained && !fired && p.Position.y>=second.y)
                    {
                        p.Suppress(flank ? second+new Vector2(-14,20) : tank,.15f,t);
                        fired=true;
                    }
                    var prior=p.Duty;
                    p.Step(map,t);
                    Check(p.Goal==goal && !p.Stalled && !p.Pinned,"ambush lost the march or forced a stop");
                    if (p.Duty==Duty.Resting && prior!=Duty.Resting)
                    {
                        var refuge=stops++==0 ? first : second;
                        Check(p.InTrench && (p.Position-refuge).sqrMagnitude<36,"stopped outside the expected trench");
                    }
                    if (!p.TravelPending && p.Duty==Duty.Waiting) break;
                }
                Check(stops==(flank ? 2 : 1) && !p.TravelPending && (p.Position-goal).sqrMagnitude<.1f,
                    $"advance (sustained={sustained}, flank={flank}) took {stops} breaks and ended at {p.Position}");
            }
        }

        static void Displacement(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var house=new Structure(0,"Farm","House",at,0,4,map.Routes,at+Vector2.down*15);
            var p=new Section(0,-1,Role.Guard,"Watch",house.Door+Vector2.down*15,-1,map,0).Leader;
            int tick=0;
            void ReachPost()
            {
                for (int i=0;i<400 && !p.AtPost;i++) p.Step(map,++tick);
                Check(p.AtPost,"never reached the window");
            }
            Check(p.Hold(map,house,1) && p.Walking,"entry refused");
            int lost=p.Post, searches=map.Routes.Searches;
            house.BreakOrigin=house.Post(lost);
            house.Integrity=.74f;
            p.LosePost(map,tick);
            Check(p.Post>=0 && house.Available(p.Post) && house.Holders[lost]==null &&
                p.Walking && map.Routes.Searches==searches,"lost reservation discarded a good approach");
            ReachPost();
            house.BreakOrigin=house.Post(p.Post);
            house.Integrity=.49f;
            Check(!house.Available(p.Post),"damage missed the occupied room");
            lost=p.Post;
            p.LosePost(map,tick);
            Check(p.Accept(map,p.Position,2) && p.Hold(map,house,3),"halt or repeat hold refused");
            for (int i=0;i<300 && p.Post==lost;i++) p.Step(map,++tick);
            ReachPost();
            Check(p.Inside && house.Available(p.Post) && house.Holders[lost]==null,"a lost room cleared the whole house");

            // The next room goes as well, and the rest of the house is taken.
            var others=new Section(1,-1,Role.Line,"Others",at+Vector2.down*40,-1,map,20).Leader;
            house.BreakOrigin=house.Post(p.Post);
            house.Integrity=.24f;
            Check(!house.Available(p.Post),"damage missed the second room");
            for (int i=0;i<house.Holders.Length;i++) house.Holders[i]??=others;
            p.LosePost(map,tick);
            Check(p.Accept(map,p.Position,4) && p.Hold(map,house,5),"halt or repeat hold refused");
            var threat=house.Door+Vector2.right*25;
            for (int i=0;i<300 && p.Inside;i++)
            {
                p.Hear(new Sighting(90,tick,"Watch",threat,Vector2.left,Role.Line));
                p.Step(map,++tick);
            }
            Check(!p.Inside && p.Post<0 && p.Walking && p.Goal.x<house.Door.x &&
                p.NextCheck==tick+1 && p.Target==null,"left a lost post into danger or skipped fresh observation");
            for (int i=0;i<12;i++) p.Step(map,++tick);
            Check(p.Facing.x>.8f && p.Position.x<house.Door.x,"walked away still facing down the hall");
            for (int i=0;i<house.Holders.Length;i++) house.Release(others,i);
            Check(p.Hold(map,house,6),"reentry refused");
            ReachPost();
            var order=house.Door+Vector2.down*15;
            Check(p.Accept(map,order,7),"evacuation refused");
            p.Step(map,++tick);
            house.Integrity=0;
            p.Eject(map,tick);
            Check(!p.Inside && p.Building==null && p.Walking && p.Goal==order && p.Lift==0,
                "collapse cancelled the newer move");
            for (int i=0;i<400 && p.Walking;i++) p.Step(map,++tick);
            Check((p.Position-order).sqrMagnitude<.1f,"never finished the interrupted move");

            var blocked=new Structure(1,"Farm","Blocked",at+Vector2.right*25,0,4,map.Routes,order);
            map.Routes.Block(blocked.Door,3,Travel.Foot);
            Check(!p.Hold(map,blocked,8) && p.Building==null && !p.Walking &&
                Array.TrueForAll(blocked.Holders,h=>h==null),"kept trying a sealed doorway");
        }

        static void Rendezvous(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var patient=new Section(0,1,Role.Line,"Walker",at,-1,map,30).Leader;
            var medic=new Section(1,1,Role.Medic,"Support",at-Vector2.up*3,-1,map,40).Leader;
            StartLeg(map,patient,at);
            patient.Health=Condition.Injured;
            medic.Assist(map,patient);
            int care=Mathf.CeilToInt(Laws.AidSeconds(patient.WoundSite,Condition.Injured,true)/Skirmish.Step);
            for (int t=1;t<=care+100;t++)
            {
                patient.Step(map,t);
                medic.Step(map,t);
                if (t==10) Check(patient.Position==at && patient.Duty==Duty.Resting,
                    "walker led the approaching helper away");
            }
            Check(patient.Health==Condition.Fit && patient.Helper==null && patient.Walking &&
                patient.Position.y>at.y && patient.Destination==patient.MarchGoal &&
                medic.Duty==Duty.Waiting && (medic.Position-medic.Goal).sqrMagnitude<.1f,
                "treatment did not return both walkers to their orders");
            patient.Health=Condition.Injured;
            medic.Assist(map,patient,null,181);
            for (int t=181;t<=205;t++) medic.Step(map,t);
            Check(patient.Helper==medic && (medic.Position-medic.Goal).sqrMagnitude>1,
                "second approach did not start");
            patient.Team.LastOrder=patient.Team.MarchOrder=2;
            patient.MarchGoal=at+Vector2.right*15;
            patient.Accept(map,patient.MarchGoal,2);
            medic.Step(map,206);
            Check(patient.Helper==null && patient.Destination==patient.MarchGoal &&
                medic.Walking && medic.Destination==medic.Goal,"recall stranded the helper");
        }

        static void SharedCare(Vale flat)
        {
            foreach (bool helperFirst in new[]{true,false})
            {
                var game=flat.Encounter();
                var at=game.Company.Yard+new Vector2(9,-12);
                var team=helperFirst ? game.StageCheck(1,Role.Line,at+Vector2.right*6) : null;
                var patient=game.StageCheck(1,Role.Line,at).Leader;
                team??=game.StageCheck(1,Role.Line,at+Vector2.right*6);
                var helper=Array.Find(team.People,p=>p.Kit.Carried==Special.Dressing);
                helper.Position=helper.Goal=at+Vector2.right;
                patient.Wound(true);
                patient.Aid=.999f;
                helper.Assist(game.Map,patient);
                game.Tick();
                Check(patient.Health==Condition.Injured && patient.Aid==0 && patient.Helper==helper,
                    "helper and base advanced two stages in one tick");
                var clinic=new Site { Type=Works.Clinic, Side=1, Position=at+Vector2.down*9 };
                game.Company.Sites.Add(clinic);
                game.Tick();
                float dose=Skirmish.Step/Laws.AidSeconds(patient.WoundSite,Condition.Injured,true);
                Check(patient.Medbay==game.Wards.Of(clinic) && Mathf.Abs(patient.Aid-dose)<.00001f && !helper.Kit.Spent,"overlapping aid displaced the clinic or spent a dressing");

                // Finish field treatment under fire with the helper at the patient's feet.
                var spot=patient.Position;
                game.Map.Excavate(spot-Vector2.right*3,spot+Vector2.right*3);
                helper.Position=helper.Goal=spot+Vector2.right;
                patient.Facing=Vector2.left;
                patient.Suppress(spot+Vector2.left*20,.2f,game.Ticks);
                patient.Aid=.999f;
                game.Tick();
                Check(patient.Health==Condition.Fit && patient.Helper==null && patient.Duty==Duty.Resting,
                    "field treatment did not release the patient under pressure");
                Check(patient.Stance==Stance.Prone && (patient.Position-helper.Position).sqrMagnitude>1,
                    "crowding lifted the patient or prevented separation");
                team.OrderedStance=Stance.Prone;
                helper.Facing=Vector2.right;
                int free=Mathf.Max(game.Ticks+1,helper.Change.End);
                while (game.Ticks<free) game.Tick();
                Check(helper.Stance==Stance.Prone && patient.Stance==Stance.Prone,
                    "crowding cancelled the helper's prone order after release");

                int release=patient.RestUntil;
                var group=game.Groups[patient.Team.Id];
                game.Stop(group);
                while (patient.LastOrder<group.Issued && game.Ticks<release && game.Winner==0) game.Tick();
                Check(patient.Team.Holding && patient.LastOrder==group.Issued && game.Ticks<release &&
                    patient.Duty==Duty.Resting && !patient.Walking && patient.Stance==Stance.Prone,
                    "hold lifted a recovering soldier");
                // Leave room for the helper after the order reaches the patient.
                patient.Position+=Vector2.left*.5f;
                for (int tick=game.Ticks+1;tick<=release;tick++)
                {
                    patient.See(new Sighting(90,tick,"Contact",spot+Vector2.left*20,Vector2.right,Role.Line));
                    game.Tick();
                }
                Check(patient.Duty==Duty.Waiting && !patient.Walking && patient.Goal==patient.Previous,
                    "sightings prolonged recovery or the patient walked back into the helper");
            }
        }

        static void MobilityDuringRescue(Vale flat,Vector2 at)
        {
            foreach (bool approaching in new[]{true,false})
            {
                var game=flat.Encounter();
                var clinic=at-Vector2.right*13;
                game.Complete(new Assignment { Type=Works.Clinic, Side=1, Start=clinic, End=clinic });
                var team=game.StageCheck(1,Role.Medic,at);
                var medic=team.Leader;
                var patient=team.People[1];
                var goal=at+Vector2.up*12;
                patient.Position=at+Vector2.up*(approaching ? 3 : 1);
                patient.Wound(true);
                patient.Accept(game.Map,goal,patient.LastOrder);
                // Clinic care restores mobility on the second tick, on either side of pickup.
                patient.ReceiveAid(1-1.5f*Skirmish.Step/Laws.AidSeconds(patient.WoundSite,patient.Health,true));
                medic.Assist(game.Map,patient,tick:game.Ticks);
                game.Tick();
                var ward=patient.Medbay;
                Check(patient.Helper==medic && medic.ReturningPatient && medic.Walking &&
                    medic.Duty==(approaching ? Duty.Assisting : Duty.Carrying) &&
                    patient.Health==Condition.Unable && ward!=null && ward.Site.Position==clinic,
                    "clinic did not overlap the rescue");
                game.Tick();
                Check(patient.Health==Condition.Injured && patient.Helper==medic && patient.Duty==Duty.Resting &&
                    !patient.Walking && !medic.ReturningPatient && medic.Duty==Duty.Assisting &&
                    medic.TravelPending==approaching,"mobility left a stale pickup or carry");

                // The same helper must finish locally even if the clinic closes.
                ward.Site.Capture=.9f;
                var here=patient.Position;
                int care=Mathf.CeilToInt(Laws.AidSeconds(patient.WoundSite,Condition.Injured,true)/Skirmish.Step)+40;
                for (int i=0;i<care && patient.Helper!=null;i++)
                {
                    // It stays closed for as long as the dressing takes.
                    ward.Site.Capture=.9f;
                    game.Tick();
                    if (patient.Health==Condition.Injured)
                        Check(patient.Helper==medic && patient.Position==here && medic.Duty==Duty.Assisting,
                            "mobile patient was carried away or abandoned");
                }
                Check(patient.Health==Condition.Fit && patient.Helper==null && !medic.InCare &&
                    patient.Walking && patient.Destination==goal,"patient did not resume the original order");
                Check(ward.Treating==0 && ward.Recovered==0,"closed clinic claimed the helper's recovery");
            }
        }

        static void ClosedCare(Vale flat)
        {
            foreach (int side in new[]{1,-1})
            foreach (var condition in new[]{Condition.Unable,Condition.Dead})
            {
                var game=flat.Encounter();
                var force=game.Of(side);
                var at=force.Yard+Vector2.right*(56*side);
                game.Complete(new Assignment { Type=Works.Clinic, Side=side, Start=at, End=at });
                var clinic=force.Sites[1];
                var start=at-Vector2.right*(20*side);
                var medic=game.StageCheck(side,Role.Medic,start).Leader;
                var patient=game.StageCheck(side,Role.Line,start).Leader;
                patient.Health=condition;
                medic.Assist(game.Map,patient);
                Check(medic.ReturnTo?.Site==clinic,"missing clinic at pickup");
                var entrance=medic.ReturnTo.Value.Point;
                // Seal the door on either side of pickup, leaving the ward open.
                if (side<0)
                {
                    medic.Step(game.Map,0);
                    Check(medic.Passenger==patient && medic.Destination==entrance,"carry never started");
                }
                game.Map.Routes.Scenery(entrance,1,Travel.Foot,false);
                medic.Step(game.Map,1);
                Check(medic.Passenger==patient && medic.ReturnTo is { } changed && changed.Site==clinic &&
                    changed.Point!=entrance && medic.Destination==changed.Point && patient.Position==start &&
                    game.Map.Routes.Reachable(start,changed.Point,Travel.Foot) &&
                    Skirmish.InCareRange(force,clinic,changed.Point,out _),"sealed entrance ended the clinic trip");
                game.Map.Routes.Scenery(entrance,1,Travel.Foot,true);
                clinic.Capture=.5f;
                medic.Step(game.Map,2);
                Check(patient.Helper==medic && medic.Duty==Duty.Carrying && medic.ReturnTo is { } diverted &&
                    diverted.Site==force.Sites[0] && diverted.Point==medic.Destination,"closed clinic kept the carry");
                force.Sites[0].Lost=true;
                medic.Step(game.Map,3);
                medic.Step(game.Map,4);
                Check(!medic.ReturningPatient && !patient.Recovered && patient.Duty==Duty.Recovering,
                    "closed base received the carry");
                if (condition==Condition.Unable)
                {
                    Check(patient.Helper==medic && patient.Aid>0 && !medic.Walking,"lost on-site treatment");
                    patient.ReceiveAid(1);
                    clinic.Capture=0;
                    // The entrance is blocked. Only the edge of the ward remains accessible.
                    game.Map.Routes.Block(at+Vector2.right*(2*side),17,Travel.Foot);
                    patient.ResolveInjury(game.Map,false,1,5);
                    medic.Step(game.Map,5);
                    Check(patient.Health==Condition.Unable && patient.Helper==medic && patient.Aid==0 &&
                        patient.Duty==Duty.Evacuated && medic.ReturnTo is { } reopened && reopened.Site==clinic &&
                        game.Map.Routes.Reachable(start,reopened.Point,Travel.Foot) &&
                        Vector2.Distance(reopened.Point,at)<force.CareReach(clinic),
                        "the same helper repeated field care instead of evacuating a new injury");
                    for (int t=6;t<=180 && patient.Duty==Duty.Evacuated;t++)
                    {
                        game.Map.Routes.NewTick(t);
                        medic.Step(game.Map,t);
                    }
                    Check(patient.Duty==Duty.Recovering && Vector2.Distance(patient.Position,at)<force.CareReach(clinic),
                        "only the carrier reached the reopened clinic");
                }
                else
                    Check(patient.Helper==null && !medic.InCare,"unavailable return retained the pair");
            }
        }

        static void TrenchDiversion(Vale flat)
        {
            var game=new Skirmish(flat);
            var start=game.Company.Yard+Vector2.right*36;
            var clinic=new Site { Type=Works.Clinic, Side=1, Position=start+Vector2.right*20 };
            game.Company.Sites.Add(clinic);
            var medic=game.StageCheck(1,Role.Medic,start).Leader;
            var patient=game.StageCheck(1,Role.Line,start).Leader;
            patient.Wound(true,1);
            medic.Assist(game.Map,patient,tick:1);
            Check(medic.ReturnTo?.Site==clinic,"missing trench clinic");
            game.Map.Excavate(start,medic.ReturnTo.Value.Point);
            medic.Step(game.Map,1);
            Check(medic.Passenger==patient && medic.FollowingTrench,"missing covered route to clinic");
            clinic.Capture=.5f;
            medic.Step(game.Map,2);
            medic.Step(game.Map,3);
            Check(patient.Helper==medic && patient.Aid>0 && patient.Position==start &&
                !medic.ReturningPatient && !medic.Walking,"diversion pulled a protected carry out toward the FOB");
        }

        enum CarryChange { Hold, Move, Wall, Bank, Entrance }

        static void QueuedCarry(Vale flat)
        {
            foreach (CarryChange change in Enum.GetValues(typeof(CarryChange)))
            {
                var game=flat.Encounter();
                var nav=game.Map.Routes;
                var at=game.Company.Yard+new Vector2(32.5f,.5f);
                var care=at+Vector2.right*10;
                var move=at+Vector2.up*14;
                if (change==CarryChange.Entrance)
                {
                    var ward=at+Vector2.right*20;
                    game.Complete(new Assignment { Type=Works.Clinic, Side=1, Start=ward, End=ward });
                }
                // Keep the walker queued through radio delivery while the medic
                // has a way around the near end of the same wall, too long to be looked at past the queue.
                const int halfWall=320;
                nav.Wall(at+new Vector2(5,-30),at+new Vector2(5,2*halfWall));
                var detour=at+Vector2.up*halfWall;
                var walker=game.StageCheck(1,Role.Line,detour).Leader;
                Check(walker.Position==detour,$"detour start moved from {detour} to {walker.Position}");
                // Each to a place of his own, far enough apart that none borrows the other's road: one steered walk no
                // longer lasts until the radio has spoken.
                foreach (var man in walker.Team.People)
                    Check(man.Accept(game.Map,walker.Position+Vector2.right*(10+20*man.Slot),man.LastOrder),"detour refused");

                var team=game.StageCheck(1,Role.Medic,at);
                var group=game.Groups[team.Id];
                var medic=team.Leader;
                var patient=team.People[1];
                // A downed body extends behind its facing. Keep the medic beside it on release.
                patient.Position=at+Vector2.up;
                patient.Health=Condition.Unable;
                medic.Assist(game.Map,patient,change==CarryChange.Entrance ? null : care);
                if (change==CarryChange.Entrance)
                {
                    Check(medic.ReturnTo?.Site==game.Company.Sites[1],"missing queued clinic");
                    care=medic.ReturnTo.Value.Point;
                }
                game.Tick();
                Check(nav.FootSpent==nav.WalkSlice && !nav.OpenSegment(at,care,Travel.Foot) &&
                    medic.Duty==Duty.Carrying && medic.StepsLeft==1 && medic.Destination==care &&
                    patient.Helper==medic && patient.Duty==Duty.Evacuated,"carry never queued");

                if (change==CarryChange.Entrance)
                {
                    nav.Scenery(care,1,Travel.Foot,false);
                    // Drain without stepping the medic. The queued leg itself must divert.
                    for (int t=2;t<=60 && medic.Destination==care;t++) nav.NewTick(t);
                    Check(medic.Passenger==patient && medic.ReturnTo is { } alternate &&
                        alternate.Site==game.Company.Sites[1] && alternate.Point!=care &&
                        alternate.Point==medic.Destination && nav.Reachable(at,alternate.Point,Travel.Foot),
                        "a blocked queued entrance ended an available clinic trip");
                    continue;
                }
                if (change is CarryChange.Wall or CarryChange.Bank)
                {
                    // Close the detour while the carry is still queued.
                    var pickup=patient.Position;
                    float wall=at.x+5;
                    nav.Wall(new Vector2(wall,0),new Vector2(wall,FieldSize.Standard.Height));
                    if (change==CarryChange.Bank)
                    {
                        // Two short cuts leave a bank across an otherwise clear one-metre step.
                        game.Map.Excavate(at-Vector2.up*.5f,at-Vector2.up*4);
                        game.Map.Excavate(pickup+Vector2.up*.5f,pickup+Vector2.up*4);
                        Check(nav.OpenSegment(at,pickup,Travel.Foot) && !TrenchWalk.OnFloor(game.Map,at,pickup) &&
                            game.Map.CutWeight(at)>=Battlefield.TrenchFloor && game.Map.CutWeight(pickup)>=Battlefield.TrenchFloor,
                            "missing bank between helper and patient");
                        uint before=patient.AidFingerprint(game.Ticks);
                        // Drain the queue before the next section can send a replacement.
                        for (int t=game.Ticks+1;t<=60 && medic.Walking;t++) nav.NewTick(t);
                        Check(patient.Helper==null && patient.Duty==Duty.Recovering && patient.Position==pickup &&
                            patient.AidFingerprint(game.Ticks)==before,"failed carry settled a pickup across a bank");
                        continue;
                    }
                    while (patient.Duty==Duty.Evacuated && game.Ticks<60) game.Tick();
                    game.Tick();
                    Check(patient.Helper==medic && patient.Aid>0 && medic.Duty==Duty.Assisting &&
                        !medic.ReturningPatient && !medic.Walking && patient.Position==pickup,
                        "blocked evacuation moved the patient or abandoned local care");
                    float progress=patient.Aid;
                    medic.Wound(true,game.Ticks);
                    var relief=team.People[2];
                    relief.Position=patient.Position;
                    relief.Assist(game.Map,patient,tick:game.Ticks+1);
                    relief.Step(game.Map,game.Ticks+1);
                    Check(patient.Helper==relief && patient.Aid>progress && relief.Duty==Duty.Assisting &&
                        !relief.ReturningPatient,"relief repeated a failed pickup instead of continuing care");
                    continue;
                }
                if (change==CarryChange.Hold) game.Stop(group);
                else Check(game.Move(group,move),"move refused during carry");
                while (team.LastOrder==0 && game.Ticks<60) game.Tick();
                Check(team.LastOrder>0 && medic.LastOrder==group.Issued && nav.FootSpent==nav.WalkSlice,
                    $"{change} missed the queued carry at tick {game.Ticks}, team {team.LastOrder}, " +
                    $"medic {medic.LastOrder}/{group.Issued}, foot search {nav.FootSpent}/{nav.WalkSlice}");
                if (change==CarryChange.Hold)
                {
                    // The halt ends the trip, not the care: he is put down and seen to on the spot.
                    var put=patient.Position;
                    Check(patient.Duty==Duty.Recovering && medic.Duty!=Duty.Carrying &&
                        !medic.Walking && !medic.ReturningPatient,"halt kept the carry");
                    while (nav.FootSpent==nav.WalkSlice && game.Ticks<60) game.Tick();
                    Check(nav.FootSpent<nav.WalkSlice,"walk queue did not drain after halt");
                    Check(!medic.Walking && !medic.ReturningPatient && medic.Position==at,"cancelled carry restarted");
                    for (int left=CheckLuck.CareTicks(patient,true)+20;patient.Health!=Condition.Fit && left>0;left--) game.Tick();
                    Check(patient.Health==Condition.Fit && patient.Position==put && medic.Position==at,"the halt cost him his care");
                    continue;
                }

                Check(medic.Walking && medic.Destination==care && medic.Goal==move && medic.ReturningPatient &&
                    patient.Helper==medic && patient.Duty==Duty.Evacuated,"move discarded the pending carry");
                while (patient.Duty==Duty.Evacuated && game.Ticks<2000) game.Tick();
                Check(patient.Duty==Duty.Recovering && medic.Position==care && (patient.Position-care).sqrMagnitude<1,
                    "delivered away from care");
                // Time for the walk.
                for (int left=CheckLuck.CareTicks(patient,true)+2000;(medic.InCare || medic.TravelPending) && left>0;left--) game.Tick();
                Check(patient.Health==Condition.Fit && patient.Helper==null && !medic.TravelPending &&
                    medic.Destination==move && (medic.Position-move).sqrMagnitude<.01f,
                    "did not resume the new move after care");
            }
        }

        static void Escort(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var team=new Section(0,1,Role.Guard,"Escort",at,-1,map,0);
            var slow=team.Leader;
            var kind=Array.Find(team.People,p=>p.Temper==Disposition.Kind);
            var peer=Array.Find(team.People,p=>p.Temper==Disposition.Impulsive);
            StartLeg(map,slow,at);
            StartLeg(map,kind,at+new Vector2(2,5));
            StartLeg(map,peer,at+new Vector2(-2,4));
            slow.Health=Condition.Injured;
            team.PaceEscort(map.Routes,1);
            Check(kind.Headway<.6f && peer.Headway==1 && kind.Destination==kind.Goal,
                "expected one volunteer to pace the injured walker");
            kind.Headway=1;
            kind.InPassage=true;
            team.PaceEscort(map.Routes,2);
            Check(kind.Headway==1 && peer.Headway==1,"escort obstructed passage");
            kind.InPassage=false;
            slow.ReceiveAid(1);
            team.PaceEscort(map.Routes,3);
            Check(kind.Headway==1 && peer.Headway==1,"recovery did not release escort");
        }

        static void Endurance()
        {
            float fatigue=0, fast=0;
            void Travel(float pace,int seconds)
            {
                for (int i=0;i<seconds*Production.TicksPerSecond;i++)
                    Laws.FootEffort(pace,ref fatigue,ref fast);
            }
            Check(Mathf.Abs(Laws.CriticalSpeed(18.63f)-3.11f)<.01f,"loaded critical speed");
            Travel(2.85f,180);
            Check(fatigue<.0001f,"sustainable pace drained the reserve");
            Travel(5.43f,70);
            Check(fatigue is >.90f and <.91f,"running did not spend the excess distance");
            Travel(5.43f,10);
            Check(fatigue==1,"a full run missed exhaustion");
            Travel(0,30);
            Check(fatigue is >.70f and <.72f,"first recovery after running");
            Travel(0,90);
            Check(fatigue is >.56f and <.58f,"slow recovery after running");
            Travel(0,180);
            Check(fatigue is >.41f and <.44f,"recovery after five minutes");
            float before=fatigue;
            Travel(2,30);
            Check(fatigue<before && fatigue>before*.96f,"easy walking reset the slow recovery");

            foreach (var role in Profile.Roster)
            {
                if (!role.Human) continue;
                foreach (float spent in new[] { 0f,.4f,.85f })
                foreach (float way in new[] { 0f,40f,300f,1000f })
                {
                    float time=Laws.MarchTime(role.Speed,way,spent);
                    Check(Mathf.Abs(Laws.MarchReach(role.Speed,time,spent)-way)<.01f,"march forecast for "+role.Family);
                }
            }
        }

        static void Recovery(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var team=new Section(0,1,Role.Line,"Rest",at,-1,map,0);
            var careful=Array.Find(team.People,p=>p.Temper==Disposition.Careful && p.Kit.Carried!=Special.Thermos);
            var resolute=Array.Find(team.People,p=>p.Temper==Disposition.Resolute);
            StartLeg(map,careful,at);
            StartLeg(map,resolute,at+Vector2.right*3);
            careful.Fatigue=resolute.Fatigue=.83f;
            careful.Step(map,1);
            resolute.Step(map,1);
            Check(careful.Duty==Duty.Resting && careful.Position==at && resolute.Walking,
                "quiet rest did not reflect temperament");
            for (int t=2;t<=210;t++) careful.Step(map,t);
            Check(!careful.Walking && careful.Fatigue>Laws.BreakOver,"brief stop restored a full march");
            for (int t=211;t<=25*Production.TicksPerSecond;t++) careful.Step(map,t);
            Check(careful.Walking && careful.Destination==careful.Goal && careful.Position.y>at.y,
                "rest did not resume the same order");
        }
    }
}
