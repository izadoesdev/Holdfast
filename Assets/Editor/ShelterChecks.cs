using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class ShelterChecks
    {

        public static void Run()
        {
            var vale=CheckTerrain.Flat();
            var map=new Battlefield(vale);
            var start=new Vector2(25.5f,213.5f);
            var goal=start+Vector2.right*18;
            Person Walker(int id,Vector2 at,int side=1)
            {
                var p=new Section(id,side,Role.Sniper,"Check",goal,-1,map,id*20).Leader;
                p.Team.Destination=p.Previous=p.Position=p.Goal=at;
                return p;
            }

            var a=Walker(0,start);
            var b=Walker(1,start+Vector2.up*2);
            Require(a.Accept(map,goal,1),"Opening route failed");
            a.Step(map,1);
            Require(a.Position.x>start.x && a.Duty==Duty.Moving,"Calm walker interrupted");
            a.Strain=1;
            a.Step(map,2);
            Require(a.Duty==Duty.Resting && !a.Walking,"No shelter: continued old route");

            var center=start-Vector2.right*5;
            map.Excavate(center-Vector2.up*7,center+Vector2.up*7);
            var occupant=Walker(2,center+Vector2.right);
            for (int t=3;t<=75;++t)
            {
                a.Strain=1;
                a.Step(map,t);
            }
            Require(a.Duty==Duty.SeekingShelter && a.Position.x<start.x,"No movement under sustained strain");
            var first=a.Destination;
            Require(a.Accept(map,goal,1) && a.Destination==first,"Repeated order erased refuge");
            b.Strain=1;
            b.Step(map,75);
            var second=b.Destination;
            Require(b.Duty==Duty.SeekingShelter && (first-second).sqrMagnitude>=1.96f,"Duplicate claim");
            foreach (var point in new[]{first,second})
                Require(map.Sheltered(point) && (point-occupant.Position).sqrMagnitude>=1.96f &&
                    map.Routes.Reachable(start,point,Travel.Foot),"Unavailable shelter");
            for (int t=76;t<=215;++t)
            {
                a.Strain=b.Strain=1;
                a.Step(map,t);
                b.Step(map,t);
                Require(a.Destination==first && b.Destination==second,"Unnecessary refuge switch");
            }
            Require(a.Duty==Duty.Resting && b.Duty==Duty.Resting &&
                map.Sheltered(a.Position) && map.Sheltered(b.Position),"Did not settle");
            var revised=start+Vector2.down*8;
            for (int t=216;t<=650;++t)
            {
                if (t==295) Require(b.Accept(map,revised,2),"Fresh order refused");
                a.Step(map,t);
                b.Step(map,t);
                if (t==295) Require(b.Duty==Duty.Moving && b.Destination==revised,"Fresh order lost");
            }
            Require((a.Position-goal).sqrMagnitude<.1f && (b.Position-revised).sqrMagnitude<.1f,
                "Recovery lost the original or revised order");
            // Both strips are tagged as shelter. The nearer one is behind
            // the walker; the farther one actually screens the alert.
            var lane=start+Vector2.up*24;
            var rear=lane-Vector2.right*4;
            var front=lane+Vector2.right*5;
            foreach (var wall in new[]{rear,front})
                map.Fence(Works.Sandbags,wall-Vector2.up*5,wall+Vector2.up*5);
            var exposed=Walker(18,lane+Vector2.up*3);
            var gun=lane+Vector2.right*95;
            exposed.See(new Sighting(40,1,"Gunner",gun,Vector2.left,Role.Guard));
            exposed.Suppress(gun,.15f,1);
            // Down in the first tenth of a second, then on his belly or in a rush behind the sandbags before the next burst is over.
            for (int t=1;t<=2;t++) exposed.Step(map,t);
            Require(exposed.Stance==Stance.Prone,"Ran across a gunner's fire");
            for (int t=3;t<=Person.PressureMemory;t++) exposed.Step(map,t);
            Require(exposed.Sheltered,"Stayed in a gunner's fire beside cover");
            var watch=Walker(3,lane);
            watch.Suppress(lane+Vector2.right*24,.15f,1);
            watch.Step(map,1);
            Require(watch.Duty==Duty.SeekingShelter && watch.Destination.x>lane.x &&
                watch.Destination.x<front.x,$"Unexpected refuge {watch.Destination}, {watch.Duty}");
            for (int t=2;t<=55;t++) watch.Step(map,t);
            Require(watch.Sheltered && watch.Duty==Duty.Resting,"Did not settle at screened edge");
            var screen=watch.Position;
            for (int t=56;t<=200;t++)
            {
                watch.See(new Sighting(40,t,"Gunner",gun,Vector2.left,Role.Guard));
                watch.Step(map,t);
                Require(watch.Position==screen,"Left the screen in sight of the gunner");
            }
            watch.Suppress(lane-Vector2.right*24,.15f,201);
            for (int t=201;t<=225;t++) watch.Step(map,t);
            Require(watch.Destination.x>rear.x && watch.Destination.x<lane.x &&
                map.Routes.OpenSegment(watch.Position,watch.Destination,Travel.Foot),
                $"Ignored accessible cover after alert reversed: {watch.Destination}, {watch.Duty}");
            var march=Walker(4,lane+Vector2.down*3-Vector2.right*2);
            var station=march.Position+Vector2.right*18;
            Require(march.Accept(map,station,1),"March refused");
            march.Suppress(station,.1f,1);
            march.Step(map,1);
            Require(march.Duty==Duty.Moving,"Single alert immediately discarded route");
            for (int t=2;t<=25;t++) march.Step(map,t);
            Require(march.Duty==Duty.SeekingShelter && march.Goal==station,
                $"No sustained exposure response: {march.Duty} at {march.Position}");
            for (int t=26;t<=400;t++) march.Step(map,t);
            Require(!march.Walking && (march.Position-station).sqrMagnitude<.01f,"Lost original march");
            // A short contact on this side of a barrier has no intervening
            // screen, even if the ordinary probe would reach the other side.
            var edge=front-Vector2.right;
            Require(!Person.Screens(map,edge,edge+Vector2.right*.25f) &&
                Person.Screens(map,edge,edge+Vector2.right*3),"screen behind both actors");
            // An unseen man can move. Only the last observed direction survives loss of contact.
            var lookout=Walker(19,start);
            var foe=Walker(20,start+Vector2.right*20,-1);
            lookout.See(new Sighting(foe,1,"Watch"));
            lookout.Acquire(foe,1);
            lookout.DropContact(2);
            foe.Position+=Vector2.up*20;
            var watchPose=new Motion(lookout,1,2,forView:true);
            Require(watchPose.Aiming && watchPose.ActionFacing==Vector2.right && !lookout.CanShoot && !watchPose.Firing,
                "Lost the bearing or tracked a target out of sight");
            Require(!new Motion(lookout,1,1+Sighting.ReportLife,forView:true).Aiming,"Kept aiming at a stale report");
            var back=Walker(5,start+Vector2.up*3);
            back.Facing=Vector2.right;
            var seen=Walker(6,back.Position+Vector2.right*16);
            back.Acquire(seen,1);
            back.Suppress(seen.Position,.2f,1);
            bool ran=false;
            for (int t=1;t<=60;t++)
            {
                back.Acquire(seen,t);
                back.Step(map,t);
                ran|=back.Running;
            }
            Require(ran && back.InTrench,"retained contact stopped a dash to the trench floor");
            // The outermost obstacles are in bounds. Stepping beyond the
            // survey must never count the map boundary itself as shelter.
            var corner=new Vector2(1.5f,1.5f);
            var outer=corner-Vector2.right;
            CheckCorner(corner,outer);
            CheckCorner(FieldSize.Standard.Mirror(corner),FieldSize.Standard.Mirror(outer));

            void CheckCorner(Vector2 point,Vector2 obstacle)
            {
                Require(!map.NearBarrier(point),"open corner counted as a barrier");
                map.Routes.Scenery(obstacle,.1f,Travel.Foot,false);
                Require(map.NearBarrier(point) && !map.NearBarrier(obstacle),"missed the last obstacle or crossed the map edge");
                map.Routes.Scenery(obstacle,.1f,Travel.Foot,true);
                Require(!map.NearBarrier(point),"cleared obstacle still counted as a barrier");
            }
            // Each search sees the same tick, including the empty search
            // before each change. The cut alone does not alter foot routes.
            var origin=start+Vector2.down*40;
            var scout=Walker(7,origin);
            var slot=origin+Vector2.right*3;
            var tree=slot+Vector2.right;
            void ExpectRefuge(Person walker,Vector2 expected)
            {
                var found=map.Refuge(walker,1,out var detour);
                Require(found==expected && detour==null,$"Expected direct refuge {expected}, got {found}");
            }
            ExpectRefuge(scout,origin);
            map.Routes.Scenery(tree,.1f,Travel.Foot,false);
            ExpectRefuge(scout,slot);
            map.Routes.Scenery(tree,.1f,Travel.Foot,true);
            ExpectRefuge(scout,origin);
            map.Excavate(slot-Vector2.up*3,slot+Vector2.up*3);
            ExpectRefuge(scout,slot);

            // A walker outside the search can reserve a nearby slot, then change orders in the same tick.
            var distant=Walker(13,slot+Vector2.up*16);
            Require(distant.Accept(map,slot,1) && distant.Walking &&
                !map.RoomFor(scout,slot,reserved:true) && !map.RoomFor(scout,distant.Position) &&
                map.RoomFor(scout,distant.Position,reserved:true),"Moving and reserved slots disagreed");
            var alternate=map.Refuge(scout,1,out _);
            Require(alternate!=origin && map.RoomFor(scout,alternate) &&
                (alternate-slot).sqrMagnitude>=Battlefield.SlotGapSquared,
                "A distant walker's destination was missed");
            Require(distant.Accept(map,distant.Position+Vector2.up,2),"Could not redirect the incoming walker");
            ExpectRefuge(scout,slot);

            var rival=Walker(14,slot+Vector2.down*16,-1);
            Require(rival.Accept(map,slot,1) && rival.Walking && map.RoomFor(scout,slot,reserved:true),
                "An opposing order reserved our cover");
            ExpectRefuge(scout,slot);
            for (int t=1;rival.Walking && t<=200;t++) rival.Step(map,t);
            Require(!rival.Walking && !map.RoomFor(scout,slot,reserved:true) && map.Refuge(scout,1,out _)!=slot,
                "An opponent already in the trench did not occupy it");

            var middle=origin-Vector2.right*2;
            map.Fence(Works.Sandbags,middle-Vector2.up*4,middle+Vector2.up*4);
            var opposite=Walker(8,middle-Vector2.right*2);
            ExpectRefuge(scout,map.Routes.WallSlot(middle,origin));
            ExpectRefuge(opposite,map.Routes.WallSlot(middle,opposite.Position));

            // The first open cell beside this wall is 1.7 m out, beyond the bags.
            var approach=start+Vector2.right*50;
            var bags=approach+Vector2.right*9.7f;
            map.Fence(Works.Sandbags,bags-Vector2.up*5,bags+Vector2.up*5);
            var runner=Walker(16,approach);
            var close=bags-Vector2.right*.95f;
            ExpectRefuge(runner,close);
            var guard=Walker(17,close);
            var other=map.Refuge(runner,1,out _);
            Require(map.AtBags(other) && (other-close).sqrMagnitude>=Battlefield.SlotGapSquared,
                "Failed to find a free slot beside the guard");
            guard.Position=guard.Goal=approach+Vector2.up*8;
            // The outer cell is just in range. Its wall slot is another 75 cm away.
            runner.Position=runner.Goal=approach-Vector2.right*3.75f;
            ExpectRefuge(runner,close);

            // The only vacancy is at the far end. Keep a screened man down, but
            // allow the same route for someone collecting a wounded comrade.
            var strip=start+Vector2.right*90;
            map.Fence(Works.Sandbags,strip-Vector2.up*10,strip+Vector2.up*10);
            var screened=Walker(30,strip-Vector2.right*.95f);
            for (int j=-3;j<=3;j++)
                if (j!=0) Walker(34+j,screened.Position+Vector2.up*(j*1.8f));
            screened.Suppress(strip+Vector2.right*24,.15f,1);
            ExpectRefuge(screened,screened.Position);
            Require((map.Refuge(screened,1,out _,pickup:true)-screened.Position).sqrMagnitude>36,
                "No distant vacancy for the casualty");

            // A fresh cut opens a gap between a neighbour and a claimed
            // destination. Neither whole-metre sample fits a third person.
            map=new Battlefield(vale);
            var waiting=Walker(9,start+Vector2.up*56);
            var end=waiting.Position+new Vector2(6,-1);
            var farEnd=end+Vector2.up*3;
            var neighbour=Walker(10,end);
            var incoming=Walker(11,end+Vector2.up*8);
            Require(incoming.Accept(map,farEnd,1) && incoming.Walking,"Far end not claimed");
            waiting.Suppress(waiting.Position+Vector2.right*24,.15f,1);
            waiting.Step(map,1);
            Require(!waiting.Walking,"Found shelter on bare ground");
            map.Excavate(end,farEnd);
            for (int t=2;t<=7;t++) waiting.Step(map,t);
            var gap=waiting.Destination;
            Require(waiting.Duty==Duty.SeekingShelter && map.Sheltered(gap,out bool floor) && floor &&
                (gap-neighbour.Position).sqrMagnitude>=Battlefield.SlotGapSquared &&
                (gap-incoming.Destination).sqrMagnitude>=Battlefield.SlotGapSquared &&
                map.Routes.OpenSegment(waiting.Position,gap,Travel.Foot),
                $"Missed the newly dug space between neighbours: {waiting.Duty} at {gap}");
            // Five metres at an ordinary walking pace, with a second to spare.
            for (int t=8;t<=80;t++)
            {
                incoming.Step(map,t);
                waiting.Step(map,t);
            }
            Require(waiting.InTrench && waiting.Position==gap && incoming.Position==farEnd,
                $"The two walkers did not settle in their own places: {waiting.Duty} at {waiting.Position} for {gap}, "+
                $"{incoming.Duty} at {incoming.Position} for {farEnd}");
            var next=end-Vector2.right*9;
            Require(waiting.Accept(map,next,1) && waiting.Duty==Duty.Moving &&
                waiting.Destination==next,"A fresh order did not replace the gap claim");

            // Without a directional alert, the direction check alone stays
            // true even when the tree at the destination has been cleared.
            var shaken=Walker(12,start+Vector2.down*72);
            var trunk=shaken.Position+Vector2.right*7;
            map.Routes.Scenery(trunk,.1f,Travel.Foot,false);
            shaken.Strain=1;
            shaken.Step(map,1);
            Require(shaken.Duty==Duty.SeekingShelter && map.NearBarrier(shaken.Destination),"Missed tree");
            map.Routes.Scenery(trunk,.1f,Travel.Foot,true);
            var cut=shaken.Position+Vector2.up*5;
            map.Excavate(cut-Vector2.right,cut+Vector2.right);
            for (int t=2;t<=12;t++) shaken.Step(map,t);
            Require(shaken.Duty==Duty.SeekingShelter && map.Sheltered(shaken.Destination,out floor) && floor,
                "Kept walking to a cleared tree instead of the new floor");
            // Adjacent guns and crossfire must not turn a short dash into a shuttle run.
            var crossing=new Vector2(120,160);
            foreach (int sign in new[]{-1,1})
            {
                var wall=crossing+Vector2.right*(sign*5);
                map.Fence(Works.Sandbags,wall-Vector2.up*5,wall+Vector2.up*5);
            }
            var rifle=Walker(15,crossing);
            rifle.Facing=Vector2.right;
            var right=crossing+Vector2.right*26;
            var left=crossing-Vector2.right*26;
            float turn=0;
            rifle.Suppress(right,.15f,1);
            rifle.Step(map,1);
            var refuge=rifle.Destination;
            for (int t=2;t<=180;t++)
            {
                if (t%3==1) rifle.Suppress(t%6==1 ? right+Vector2.up*(t%12==1 ? 3 : -3) : left,.15f,t);
                var before=rifle.Facing;
                rifle.Step(map,t);
                turn+=Vector2.Angle(before,rifle.Facing);
                Require(rifle.Destination==refuge,$"Abandoned cover at tick {t} under crossfire");
            }
            Require(rifle.Sheltered && rifle.Pinned && rifle.Position==refuge && refuge.x>crossing.x && turn<45,
                $"Unsettled at the bags: {rifle.Position}, {rifle.Duty}, {turn:F1} degrees of travel");
            for (int t=181;t<=210;t++)
            {
                if (t%3==1) rifle.Suppress(left,.15f,t);
                rifle.Step(map,t);
            }
            Require(rifle.Duty==Duty.SeekingShelter && rifle.Destination.x<crossing.x,
                "Held the old bearing after fire shifted to the opposite flank");

            // A near miss every six ticks almost balances recovery on the trench floor.
            var post=new Vector2(160,120);
            var sentry=Walker(21,post);
            map.Excavate(post-Vector2.up*4,post+Vector2.up*4);
            sentry.Step(map,1);
            sentry.Strain=.68f;
            for (int t=2;t<=241;t++)
            {
                if ((t-2)%6==0) sentry.Suppress(post+Vector2.right*20,.14f,t);
                sentry.Step(map,t);
                Require(sentry.Pinned && sentry.Stance==Stance.Prone && sentry.FlinchTick==2 &&
                    new Motion(sentry,1,t).Ducked,
                    $"Repeated reaction at {t}: strain {sentry.Strain:F3}, {sentry.Stance}, flinch {sentry.FlinchTick}");
            }
            for (int t=242;t<=280;t++) sentry.Step(map,t);
            Require(!sentry.Pinned && sentry.Stance==Stance.Crouch && sentry.Position==post &&
                !new Motion(sentry,1,280).Ducked,
                "Failed to recover in place after the barrage");
            sentry.Suppress(post+Vector2.right*20,.15f,281);
            Require(sentry.FlinchTick==281,"Missed a fresh burst after the lull");

            WatchGround(vale);
            UnreportedArmour(vale);
            HeldMedic(vale);
            foreach (int side in new[]{ 1,-1 }) foreach (bool full in new[]{ false,true }) TankDrivesUp(vale,side,full);
            foreach (int side in new[]{ 1,-1 }) foreach (bool retreat in new[]{ false,true }) RunsAsTold(vale,side,retreat);
            foreach (int side in new[]{ 1,-1 }) IntoTheHouse(vale,side);
            foreach (int side in new[]{ 1,-1 }) StormWithoutRounds(vale,side);
            foreach (int side in new[]{ 1,-1 }) foreach (bool faced in new[]{ false,true }) TakesTheStreet(side,faced);
            foreach (int side in new[]{ 1,-1 }) foreach (var ahead in new[]{ Vector2.right,Vector2.up,new Vector2(.7071f,.7071f) }) ShareTheStreet(side,ahead);
            Debug.Log("Shelter checks passed");
        }

        // Told to take a held house, a squad with a round left goes at once. Without one they wait where nobody in it can see them
        // until a truck has come to them, and then storm it on the same order.
        static void StormWithoutRounds(Vale flat,int side)
        {
            const int second=Production.TicksPerSecond;
            foreach (bool falls in new[]{ false,true })
            foreach (bool dry in new[]{ false,true })
            {
                string who=$"the squad of side {side} {(dry ? "without a round" : "with one round")}";
                var game=flat.Duel();
                foreach (int each in new[]{ 1,-1 }) foreach (var team in game.Teams(each)) team.Isolated=true;
                var at=new Vector2(150.5f,165.5f);
                var house=game.Map.Raise(at+Vector2.right*70,at+Vector2.right*55);
                game.Map.Raise(at+Vector2.right*12,at);
                var guards=game.StageQuiet(-side,Role.Line,house.Door+Vector2.left*3);
                game.Desk(-side).Units[guards.Id].Busy=false;
                guards.HoldFire=true;
                Require(game.Garrison(game.Desk(-side).Units[guards.Id],house) && game.AdvanceUntil(60*second,()=>Array.TrueForAll(guards.People,p=>p.Inside)),"nobody took the house");
                var squad=game.StageCheck(side,Role.Line,at);
                foreach (var p in squad.People) { p.Ammo=p.BlastAmmo=p.Grenades=0; p.PersonalFeed.Loaded=0; }
                squad.Reserve=0;
                if (!dry) squad.Leader.Ammo=1;
                foreach (var p in guards.People) game.Desk(side).Contacts[p.Key]=new Sighting(p,game.Ticks,"Scout");
                Require(game.Garrison(game.Desk(side).Units[squad.Id],house),"no order for "+who);
                int order=squad.LastOrder;
                Require(game.AdvanceUntil(10*second,()=>squad.LastOrder!=order),who+" never heard the order");
                order=squad.LastOrder;
                game.AdvanceTicks(2*second);
                Require(squad.AwaitsRounds==dry,$"{who}: {squad.PausedFor}");
                if (!dry) continue;
                game.AdvanceTicks(20*second);
                foreach (var p in squad.People)
                    Require(p.Mobile && !p.Walking && !house.Reaches(game.Map,p.Position),$"{who}: number {p.Slot} waits in view of the house");
                if (falls)
                {
                    // The order ends with the house, for whoever waits as for whoever is at the door.
                    game.Collapse(house);
                    game.Tick();
                    Require(squad.PausedFor==OrderPause.None && squad.Accepted.Building==null,$"{who} waits before a heap: {squad.PausedFor}");
                    continue;
                }
                var truck=game.StageCheck(side,Role.Hauler,squad.Position+Vector2.left*9);
                Require(game.AdvanceUntil(60*second,()=>!squad.AwaitsRounds) && truck.Reserve<truck.Capacity,who+" went on waiting beside the truck");
                Require(squad.LastOrder==order && squad.Garrison==house && Array.TrueForAll(squad.People,p=>p.Ammo>0),who+" lost the order or left without rounds");
                foreach (var p in guards.People) { p.Eject(game.Map,game.Ticks); p.Health=Condition.Dead; }
                house.Census();
                Require(game.AdvanceUntil(90*second,()=>squad.Leader.AtPost && house.Side==side),who+" never took the house");
            }
        }

        static void UnreportedArmour(Vale flat)
        {
            var game=flat.Duel();
            var squad=game.StageCheck(1,Role.Sniper,new Vector2(150,165));
            while ((game.Ticks+squad.Id)%Person.ScanInterval!=0) game.Tick();
            var scout=squad.Leader;
            var post=scout.Position+Vector2.right*40;
            squad.StepOff=scout.Position;
            squad.BrokenApproach=post;
            squad.Accepted=new OrderDetails { Kind=Intent.Move, Purpose=MovePurpose.Withdraw,
                ResumePurpose=MovePurpose.Direct, Pause=OrderPause.Outgunned };
            scout.See(new Sighting(9001,game.Ticks,"Tank",post,Vector2.left,Role.Tank));
            game.HideFromArmour(squad);
            Require(squad.PausedFor==OrderPause.Outgunned,"resumed into the tank before the first report reached the radio");
            scout.Seen=null;
            game.HideFromArmour(squad);
            Require(squad.PausedFor==OrderPause.None && squad.Destination==post,"lost the march after the tank left");
        }

        // A casualty the tank has in sight waits. His card and the medic's say why, and the log says it once.
        static void HeldMedic(Vale flat)
        {
            const int second=Production.TicksPerSecond;
            var game=flat.Duel();
            foreach (int each in new[]{ 1,-1 }) foreach (var team in game.Teams(each)) team.Isolated=true;
            var at=new Vector2(150.5f,165.5f);
            var desk=game.Desk(1);
            var squad=game.StageCheck(1,Role.Line,at);
            var medic=game.StageCheck(1,Role.Medic,at+Vector2.left*40);
            var tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*90);
            tank.HoldFire=true;
            tank.Leader.Facing=tank.Leader.TurretFacing=Vector2.left;
            squad.People[1].Wound(true,game.Ticks,99);
            Require(game.AdvanceUntil(60*second,()=>desk.Units[squad.Id].AidWait!=null),"nobody said why the casualty was left");
            var waiting=desk.Units[medic.Id];
            Require(waiting.AidWait!=null && waiting.AidWait.EndsWith(desk.Units[squad.Id].Call),"the medic's card gave no reason: "+waiting.AidWait);
            game.AdvanceUntil(10*second,()=>false);
            string told=desk.Units[squad.Id].Call+" / Wounded wait";
            int lines=0;
            foreach (var line in desk.History) if (line.Kind==DeskUpdate.HoldingBack && line.Text.StartsWith(told)) ++lines;
            Require(lines==1,"the wait was logged "+lines+" times");
        }

        // It comes down the road beside their house and drives on round it. They run once it sees them, say they are out of its sight only
        // when they are, and stay away from the road while it drives about there. When the house is full they run behind it, and on round it.
        static void TankDrivesUp(Vale flat,int side,bool full)
        {
            const int second=Production.TicksPerSecond;
            string who=$"the squad of side {side} beside a {(full ? "full" : "free")} house";
            var game=flat.Duel();
            // The opening squads of side 1 have this place in range from their yard.
            foreach (int each in new[]{ 1,-1 }) foreach (var team in game.Teams(each)) team.Isolated=true;
            var at=new Vector2(150.5f,165.5f);
            var house=game.Map.Raise(at+Vector2.up*9,at);
            // The tank parks behind a second house. From an open stop it still covers their march.
            game.Map.Raise(at+new Vector2(84,84),at);
            int Room() => Array.FindAll(house.Holders,p=>p==null).Length;
            if (full)
            {
                foreach (int beside in new[]{ -2,2 })
                {
                    var tenants=game.Desk(side).Units[game.StageQuiet(side,Role.Line,house.Door+Vector2.right*beside).Id];
                    tenants.Busy=false;
                    Require(game.Garrison(tenants,house),"nobody moved into the house");
                }
                game.AdvanceUntil(40*second,()=>Room()<6 && game.Teams(side).TrueForAll(t=>t.Garrison!=house || Array.TrueForAll(t.People,p=>p.Inside)));
            }
            var squad=game.StageCheck(side,Role.Line,at);
            Require(full==Room()<squad.People.Length,$"room for {Room()} in the house");
            var goal=at+Vector2.left*40;
            Require(game.Move(game.Desk(side).Units[squad.Id],goal),"no way for "+who);
            var tank=game.StageCheck(-side,Role.Tank,at+new Vector2(80,-6));
            tank.HoldFire=true;
            tank.Leader.Facing=tank.Leader.TurretFacing=Vector2.left;
            void Drive(Vector2 to) => Require(game.Move(game.Desk(-side).Units[tank.Id],at+to,run:true),"no road for the tank");
            Drive(new Vector2(-6,-6));
            int seen=-1, ran=-1, hidden=-1, back=-1, open=0;
            for (int i=0;i<90*second && back<0;i++)
            {
                if (i==20*second) Drive(new Vector2(-14,24));
                if (i==35*second)
                {
                    Drive(new Vector2(90,90));
                    // A lookout on the far side can report that the tank has gone behind the wall.
                    var scout=game.StageQuiet(side,Role.Scout,at+new Vector2(115,90));
                    game.Stop(game.Desk(side).Units[scout.Id]);
                }
                game.Tick();
                var look=new Look(tank.Leader,game.Ticks,true);
                bool any=Array.Exists(squad.People,p=>p.Mobile && !p.Inside && look.Sees(game.Map,p,false));
                if (any && seen<0) seen=game.Ticks;
                if (ran<0 && squad.PausedFor==OrderPause.Breaking) ran=game.Ticks;
                bool safe=squad.PausedFor==OrderPause.Outgunned;
                if (safe && hidden<0)
                {
                    hidden=game.Ticks;
                    Require(game.Desk(side).Units[squad.Id].KeptBy is { Shape:Role.Tank },who+" never learnt which gun held them");
                }
                open=safe && any ? open+1 : 0;
                Require(open<2*second,who+" called themselves out of sight and lay in front of the tank");
                if (ran>=0 && !squad.Hiding) back=game.Ticks;
            }
            Require(seen>=0 && ran>=0 && ran-seen<5*second,$"{who} ran {(ran-seen)/(float)second} s after it saw them");
            Require(hidden>=0 && hidden-ran<15*second,$"{who} took {(hidden-ran)/(float)second} s to get out of its sight");
            float gap=Vector2.Distance(tank.Position,squad.Position);
            Require(back<0 ? full : gap>Town.SearchRadius && squad.Destination==goal,$"{who} went back at {back/second} s with the tank {gap:F0} m away");
        }

        // A squad beside a house with a tank looking at it is told to run or to retreat. The house is no excuse to stop on the way.
        static void RunsAsTold(Vale flat,int side,bool retreat)
        {
            const int second=Production.TicksPerSecond;
            string who=$"the squad of side {side} told to {(retreat ? "retreat" : "run")}";
            var game=flat.Duel();
            foreach (int each in new[]{ 1,-1 }) foreach (var team in game.Teams(each)) team.Isolated=true;
            var at=new Vector2(150.5f,165.5f);
            game.Map.Raise(at+Vector2.up*9,at);
            var squad=game.StageCheck(side,Role.Line,at);
            var tank=game.StageCheck(-side,Role.Tank,at+new Vector2(80,-6));
            tank.HoldFire=true;
            tank.Leader.Facing=tank.Leader.TurretFacing=Vector2.left;
            game.Desk(side).Contacts[tank.Leader.Key]=new Sighting(tank.Leader,game.Ticks,"Scout");
            var record=game.Desk(side).Units[squad.Id];
            int before=squad.LastOrder;
            string refused=retreat ? game.Withdraw(record) :
                game.Move(record,at+Vector2.left*40,run:true) ? null : "no way";
            Require(refused==null,$"no order for {who}: {refused}");
            Require(game.AdvanceUntil(10*second,()=>squad.LastOrder!=before),who+" never heard the order");
            var goal=squad.Destination;
            Require(game.AdvanceUntil(60*second,()=>
            {
                Require(!squad.Hiding && squad.Destination==goal,who+" broke for cover of their own");
                return Array.TrueForAll(squad.People,p=>!p.Mobile || !p.TravelPending);
            }) && (squad.Position-goal).sqrMagnitude<64,who+" never got there");
        }

        // Ordered into a house while a tank fires past their ears. Nobody lies down, crawls or looks for cover of his own on the way.
        static void IntoTheHouse(Vale flat,int side)
        {
            var game=flat.Duel();
            foreach (int each in new[]{ 1,-1 }) foreach (var team in game.Teams(each)) team.Isolated=true;
            var at=new Vector2(150.5f,165.5f);
            var house=game.Map.Raise(at+Vector2.up*39,at+Vector2.up*30);
            var squad=game.StageCheck(side,Role.Line,at);
            var tank=game.StageCheck(-side,Role.Tank,at+new Vector2(80,-6));
            tank.HoldFire=true;
            tank.Leader.Facing=tank.Leader.TurretFacing=Vector2.left;
            Require(game.Garrison(game.Desk(side).Units[squad.Id],house),"no way into the house");
            // To his feet, and then no slower than he walks when nobody fires.
            float rise=Posture.ChangeTicks(Stance.Prone,Stance.Stand)*Skirmish.Step, walk=0;
            int heard=-1;
            game.AdvanceUntil(60*Production.TicksPerSecond,()=>
            {
                foreach (var p in squad.People)
                    if (!p.Inside && (game.Ticks+p.Slot)%5==0) p.Suppress(tank.Position,.3f,game.Ticks);
                if (heard<0 && Array.TrueForAll(squad.People,p=>p.SeekingEntry))
                {
                    heard=game.Ticks;
                    foreach (var p in squad.People) walk=Mathf.Max(walk,rise+Vector2.Distance(p.Position,house.Door)/p.ReliefPace(Condition.Fit,1));
                }
                return Array.TrueForAll(squad.People,p=>p.Inside);
            });
            float took=(game.Ticks-heard)*Skirmish.Step;
            int inside=Array.FindAll(squad.People,p=>p.Inside).Length;
            Require(heard>=0 && inside==squad.People.Length && took<walk,
                $"under fire {inside} of side {side} were in the house after {took:F1} s, a walk of {walk:F1} s");
        }

        // Three squads and an infantry carrier sent to one street all go to that street, not behind its houses. Each squad has at least four
        // men behind something, and the carrier stands where its gun looks down the street or past a house.
        static void ShareTheStreet(int side,Vector2 front)
        {
            var at=new Vector2(150.5f,165.5f);
            var game=Street(at).Duel();
            var map=game.Map;
            var units=new List<Group>();
            foreach (var role in new[]{ Role.Line,Role.Line,Role.Line,Role.IFV })
                units.Add(game.Desk(side).Units[game.StageCheck(side,role,at+new Vector2(-45,8*units.Count-12)).Id]);
            game.AdvanceTicks(2);
            var places=new List<MovePlace>();
            game.MovePlaces(units,at,front,places);
            foreach (var p in places)
            {
                Require(p.Refusal==null && (map.Routes.OpenSegment(at,p.Point,Travel.Foot) || map.ClearView(at,Laws.StandingEye,p.Point,1)),
                    $"side {side}, front {front}: {p.Unit.Call} was sent to {p.Point}, not to the street at {at} ({p.Refusal ?? "behind its houses"})");
                if (p.Unit.Stats.Human)
                    Require(p.Places.Count(q=>q.Kind!=PlaceKind.Open)>=4,$"side {side}, front {front}: {p.Unit.Call} has {p.Places.Count(q=>q.Kind!=PlaceKind.Open)} men behind something");
                else
                    Require(map.ClearView(p.Point,p.Unit.Stats.Eye,p.Point+p.Facing*40,1.3f),$"side {side}, front {front}: the carrier at {p.Point} looks at a wall, {p.Facing}");
            }
        }

        // Two houses on either side of a street that runs from left to right.
        static Vale Street(Vector2 at)
        {
            var layout=CheckTerrain.Flat();
            var props=new List<Vale.Prop>();
            foreach (int along in new[]{ -12,12 }) foreach (int across in new[]{ -14,14 })
                props.Add(new Vale.Prop { model="Slab",x=at.x+along,z=at.y+across,yaw=across<0 ? 0 : 180,size=1,radius=9 });
            layout.props=props.ToArray();
            return layout;
        }

        // Sent to the middle of a street at least four of them end behind something on it, no further off than it is wide. The leader stays in the
        // middle only where the player drew a front.
        static void TakesTheStreet(int side,bool faced)
        {
            var at=new Vector2(150.5f,165.5f);
            var game=Street(at).Duel();
            foreach (int each in new[]{ 1,-1 }) foreach (var team in game.Teams(each)) team.HoldFire=true;
            var map=game.Map;
            float width=map.StreetWidth(at);
            Require(width>0 && map.StreetWidth(at+Vector2.left*70)==0,$"the street is {width} m wide and the field beside it no field");
            var squad=game.StageCheck(side,Role.Line,at+Vector2.left*45);
            Require(game.Move(game.Desk(side).Units[squad.Id],at,arrival:faced ? Vector2.right : default),"no way into the street");
            Require(game.AdvanceUntil(90*Production.TicksPerSecond,()=>Vector2.Distance(squad.Leader.Position,at)<=width && !squad.MembersInTransit),"never got there");
            int covered=0;
            float far=0;
            foreach (var p in squad.People)
            {
                if (map.RefugeGround(p.Position,out _,out _,side)) covered++;
                far=Mathf.Max(far,Vector2.Distance(p.Position,at));
            }
            Require(covered>=4 && far<=width+1 &&
                (faced ? Vector2.Distance(squad.Leader.Position,at)<1 : map.RefugeGround(squad.Leader.Position,out _,out _,side)),
                $"side {side}, front drawn {faced}: {covered} behind something, the farthest {far:F1} m off on a street {width:F0} m wide, "+
                $"leader {Vector2.Distance(squad.Leader.Position,at):F1} m off");
        }

        static void WatchGround(Vale flat)
        {
            var game=flat.Duel();
            var map=game.Map;
            var scout=game.StageCheck(1,Role.Sniper,new Vector2(150.5f,165.5f)).Leader;
            game.AdvanceTicks(8);
            Require(map.Cuts.Count==0 && scout.Vigil==Vigil.None,"Watch on undug ground");
            var at=scout.Position;
            map.Excavate(at-Vector2.up,at+Vector2.up);
            game.AdvanceTicks(8);
            var far=at+scout.Outlook*Person.WatchRange;
            bool Clear(Vector2 point) => map.ClearView(at,scout.Team.Stats.Eye,point,1);
            Require(scout.Vigil==Vigil.Watching && Clear(far),"Missing initial outlook");

            map.Routes.Block(at+Vector2.right*5,1,Travel.Wheel);
            Require(scout.Surveyed(map),"Wheel obstruction discarded an unchanged view");

            // Lower the far end of the view while the same watch is on duty.
            int revision=map.Routes.Revision;
            int cuts=map.Cuts.Count;
            map.Excavate(far-Vector2.up,far+Vector2.up);
            Require(map.Routes.Revision==revision && !Clear(far),"Cut did not change just the view");
            Require(FieldMarks.RingGroundUnchanged(map,cuts,at,1,.2f) &&
                !FieldMarks.RingGroundUnchanged(map,0,at,1,.2f) &&
                !FieldMarks.RingGroundUnchanged(map,cuts,far,1,.2f),"Ring missed a new cut or revisited an old one");
            var grazing=far+Vector2.right*(Landscape.CutReach+1.2f);
            Require(FieldMarks.RingGroundUnchanged(map,cuts,grazing,1,.2f) &&
                !FieldMarks.RingGroundUnchanged(map,cuts,grazing,1,.5f),"Wide ring missed the middle of a grazing cut");
            game.AdvanceTicks(8);
            var pose=game.FriendlyMotion(game.Groups[scout.Team.Id],scout.Slot,1);
            Require(pose.Vigil==Vigil.Watching && pose.DisplayFacing==scout.Outlook &&
                Clear(at+pose.DisplayFacing*Person.WatchRange),
                "Watch kept facing ground that was no longer visible");

            var post=scout.Goal;
            int tick=game.Ticks;
            const int settle=2*Production.TicksPerSecond;
            void StepTo(float side)
            {
                for (int i=0;i<settle;i++)
                {
                    scout.Previous=scout.Position;
                    scout.Step(map,++tick);
                    Require((scout.Position-scout.Previous).magnitude<=scout.FootStride+.001f &&
                        scout.Goal==post && scout.InTrench && !scout.Walking,"left the post to change banks");
                }
                var expected=at+Vector2.right*(side*(Battlefield.TrenchFloorRadius-Skirmish.BodyGap/2));
                Require(Vector2.Distance(scout.Position,expected)<.01f,$"watch at {scout.Position}, expected {expected}");
            }
            scout.FaceWatch(Vector2.right);
            StepTo(1);
            // He changes his magazine where he is, with head and rifle below the lip.
            scout.PersonalFeed.ReloadUntil=tick+settle+1;
            StepTo(1);
            float lip=map.Natural(at)+TrenchBanks.LipRise, floor=scout.SightGround(map,scout.Position);
            Require(scout.Reloading(tick) && floor+scout.EyeHeight(map,tick,target:true)<lip &&
                floor+Skirmish.AimHeight(map,scout,tick,out _)<lip,"Head or rifle over the lip while he reloads");
            scout.FaceWatch(Vector2.left);
            StepTo(-1);
            scout.SetVigil(Vigil.Resting,tick);
            StepTo(0);
        }
    }
}
