using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class ShelterChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        public static void Run()
        {
            var vale=Vale.Load();
            vale.props=Array.Empty<Vale.Prop>();
            Array.Clear(vale.levels,0,vale.levels.Length);
            var map=new Battlefield(vale);
            var start=new Vector2(25.5f,213.5f);
            var goal=start+Vector2.right*18;
            Person Walker(int id,Vector2 at)
            {
                var p=new Section(id,1,Role.Sniper,"Check",goal,-1,map,id*20).Leader;
                p.Previous=p.Position=p.Goal=at;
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
            var watch=Walker(3,lane);
            watch.Suppress(lane+Vector2.right*24,.15f,1);
            watch.Step(map,1);
            Require(watch.Duty==Duty.SeekingShelter && watch.Destination.x>lane.x &&
                watch.Destination.x<front.x,$"Unexpected refuge {watch.Destination}, {watch.Duty}");
            for (int t=2;t<=55;t++) watch.Step(map,t);
            Require(watch.Sheltered && watch.Duty==Duty.Resting,"Did not settle at screened edge");
            watch.Suppress(lane-Vector2.right*24,.15f,56);
            for (int t=56;t<=80;t++) watch.Step(map,t);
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

            var middle=origin-Vector2.right*2;
            map.Fence(Works.Sandbags,middle-Vector2.up*4,middle+Vector2.up*4);
            var opposite=Walker(8,middle-Vector2.right*2);
            ExpectRefuge(scout,map.Routes.WallSlot(middle,origin));
            ExpectRefuge(opposite,map.Routes.WallSlot(middle,opposite.Position));

            // A fresh cut opens a gap between a neighbour and a claimed
            // destination. Neither whole-metre sample fits a third person.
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
            for (int t=8;t<=60;t++)
            {
                incoming.Step(map,t);
                waiting.Step(map,t);
            }
            Require(waiting.InTrench && waiting.Position==gap && incoming.Position==farEnd,
                "The two walkers did not settle in their own places");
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
            // Watch an exposed soldier through an extended burst and then a real change of flank.
            for (int sample=0;sample<7;sample++)
            {
                var at=new Vector2(120,120+sample*40);
                var p=Walker(14+sample,at);
                var onRight=at+Vector2.right*26;
                var onLeft=at-Vector2.right*26;
                p.Facing=Vector2.right;
                if (sample<3)
                    foreach (int sign in new[]{-1,1})
                    {
                        var wall=at+Vector2.right*(sign*5);
                        map.Fence(Works.Sandbags,wall-Vector2.up*5,wall+Vector2.up*5);
                    }
                if (sample==4) p.Strain=.72f;
                if (sample==5 || sample==6) Require(p.Accept(map,at+Vector2.up*30,1),"Opening march failed");
                int changes=0,poses=0,starts=0,flips=0;
                float turn=0,walked=0;
                string trace="";
                for (int t=1;t<=240;t++)
                {
                    p.Previous=p.Position;
                    var old=p.Destination;
                    var facing=p.Facing;
                    var pose=p.Stance;
                    bool pinned=p.Pinned, moving=p.Velocity.sqrMagnitude>.01f;
                    if ((t-1)%3==0)
                    {
                        var from=sample switch {
                            0 or 4 => onRight,
                            2 or 5 => onRight+Vector2.up*((t%2==1 ? 1 : -1)*3),
                            _ => t%2==1 || t>180 ? onRight : onLeft
                        };
                        p.Suppress(from,sample==4 ? .0365f : .15f,t);
                    }
                    p.Step(map,t);
                    if (p.Destination!=old) changes++;
                    if (pose!=p.Stance) poses++;
                    if (moving!=(p.Velocity.sqrMagnitude>.01f)) starts++;
                    if (pinned!=p.Pinned) flips++;
                    turn+=Vector2.Angle(facing,p.Facing);
                    walked+=Vector2.Distance(p.Previous,p.Position);
                    if (t%60==0) trace+=$" [{t} at {p.Position-at} to {p.Destination-at} {p.Duty} shelter {p.Sheltered} angle {turn:F1}°]";
                }
                Debug.Log($"INCOMING {sample}: destinations {changes}, stances {poses}, stop/start {starts}, pin changes {flips}, total turn {turn:F1}, distance {walked:F1} m{trace}");
            }
            var sentry=Walker(21,new Vector2(160,120));
            var post=sentry.Position;
            map.Excavate(post-Vector2.up*4,post+Vector2.up*4);
            sentry.Step(map,1);
            sentry.Strain=.68f;
            int rises=0,postures=0,startsLow=0;
            for (int t=2;t<=241;t++)
            {
                bool pinned=sentry.Pinned;
                var stance=sentry.Stance;
                if ((t-2)%6==0) sentry.Suppress(post+Vector2.right*20,.14f,t);
                sentry.Step(map,t);
                if (pinned!=sentry.Pinned) rises++;
                if (stance!=sentry.Stance) postures++;
                if (sentry.FlinchTick==t) startsLow++;
            }
            Debug.Log($"BANK STRAIN {sentry.Strain} {sentry.Duty} in trench {sentry.InTrench}, pin changes {rises} postures {postures} flinches {startsLow}");
            WatchGround(vale);
            Debug.Log("Shelter checks passed");
        }

        static void WatchGround(Vale flat)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var scout=game.StageCheck(1,Role.Sniper,new Vector2(150.5f,165.5f)).Leader;
            for (int i=0;i<8;i++) game.Tick();
            Require(map.Cuts.Count==0 && scout.Vigil==Vigil.None,"Watch on undug ground");
            var at=scout.Position;
            map.Excavate(at-Vector2.up,at+Vector2.up);
            for (int i=0;i<8;i++) game.Tick();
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
            for (int i=0;i<8;i++) game.Tick();
            var pose=game.FriendlyMotion(game.Groups[scout.Team.Id],scout.Slot,1);
            Require(pose.Vigil==Vigil.Watching && pose.DisplayFacing==scout.Outlook &&
                Clear(at+pose.DisplayFacing*Person.WatchRange),
                "Watch kept facing ground that was no longer visible");
        }
    }
}
