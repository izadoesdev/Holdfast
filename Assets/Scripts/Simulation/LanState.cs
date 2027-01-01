using System.Runtime.CompilerServices;
using UnityEngine;

namespace Siltline
{
    // The editor changes every field on a live example. The player uses only the typed comparison.
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct,Inherited=false)]
    internal sealed class LanStateAttribute : System.Attribute { }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.AttributeUsage(System.AttributeTargets.Field)]
    internal sealed class LanLocalAttribute : System.Attribute
    {
        internal readonly string Reason;
        internal LanLocalAttribute(string reason) => Reason=reason;
    }

    [LanState]
    public sealed partial class Commander
    {
        // Read the decision stream without drawing the next number.
        internal uint DecisionState => luck;

        internal void ConstructionState(ref Skirmish.LanHash h)
        {
            int tick=h.Tick;
            h.Add(trenches.Count); foreach (var cut in trenches) h.Exact(cut);
            h.Add(approachDug); h.Add(homePost); h.Until(buildRetry); h.Until(nextExpansion);
            h.Until(retryConstruction); h.Add(failedBuilds); h.Until(plotUntil);
            if (retryArmourExit>tick) { h.Add(retryArmourExit); h.Add(own.Sites.IndexOf(blockedArmourExit)); }
            foreach (int due in purchaseAfter) h.Until(due);
            h.Add(saving);
            foreach (var view in views) h.Until(view.FortifyAfter);
            foreach (var plan in Blueprint.Catalog)
                if (failedPlots.TryGetValue(plan.Type,out var failed) && failed.until>tick)
                {
                    h.Add((int)plan.Type); h.Exact(failed.at); h.Add(failed.until);
                }
        }

        internal void ReportState(ref Skirmish.LanHash h)
        {
            h.Contact(fireRequest);
            h.Contact(traffic); h.Add(scoutAt); h.Exact(lastScout);
            h.Add(picture.Contacts.Count);
            foreach (var report in picture.Contacts.Values) h.Contact(report);
            h.Add(gunships.Count); foreach (var seen in gunships.Values) h.Contact(seen);
            h.Add(hulls.Count); foreach (var seen in hulls.Values) h.Contact(seen);
        }

        // Trips, gathered attacks and what the staff remember choose the next
        // orders long before a unit on the field moves differently.
        internal void PlanningState(ref Skirmish.LanHash h)
        {
            int tick=h.Tick;
            ReportState(ref h);
            h.Add(picture.OutpostRevision); h.Until(nextService); h.Add(nextFare);
            h.Add(luck); h.Add(rival); h.Add(Secured); foreach (var stop in stops) h.Add(stop); foreach (var side in flanks) h.Add(side);
            h.Add(objective); h.Add(objectiveKey); h.Add(stopRetries); h.Add(nextVisit); h.Add(assembly);
            h.Add((int)Style); h.Add(OpeningTown);
            attack.State(ref h);
            h.Until(nextDiversion); h.Add(ForecastLeft); h.Add(Lead); h.Add(evacuationDriver?.Id ?? -1);
            h.Point(intercept);
            h.Add(current); h.Add(met); h.Add(Operations.Count);
            foreach (var op in Operations)
            {
                h.Add(op.Start); h.Add(op.End); h.Add(op.Key); h.Add((int)op.Kind); h.Add(op.Objective);
                h.Add(op.Axis); h.Add(op.Failed); h.Add(op.Committed); h.Add(op.Left);
            }
            foreach (var (key,retry) in failures)
                if (retry+1800>tick) { h.Add(key); h.Add(retry); }
            h.Add(picture.Scars.Count);
            foreach (var scar in picture.Scars) h.Contact(scar);
            h.Add(bled.Count);
            foreach (var (town,side,at) in bled) { h.Add(town); h.Add(side); h.Add(at); }
            // Fold by stable building id, independent of insertion order.
            uint avoided=0,visited=0;
            foreach (var pair in avoidBuildings)
                if (pair.Value>tick)
                {
                    var entry=Skirmish.LanHash.Start;
                    entry.Add(pair.Key); entry.Add(pair.Value);
                    avoided=unchecked(avoided+entry.Value);
                }
            foreach (int id in visitedStructures)
            {
                var entry=Skirmish.LanHash.Start;
                entry.Add(id);
                visited=unchecked(visited+entry.Value);
            }
            h.Add(avoided); h.Add(visited);
            h.Add(musterBy); h.Add(Frontier); h.Until(nextClaim);
            h.Add(trips.Count);
            foreach (var trip in trips)
            {
                h.Add(trip.Who.Id);
                if (trip is Lift lift)
                {
                    h.Add((int)lift.Leg); h.Add(lift.Town); h.Add(lift.Since); h.Add(lift.Late);
                    h.Add(lift.Meet); h.Add(lift.Drop); h.Add(lift.Via); h.Add(lift.Missed.Count);
                    foreach (var point in lift.Missed) h.Add(point);
                    h.Add(lift.Raid?.at ?? default); h.Add(lift.Raid?.house ?? -1); h.Add(lift.Riders.Count);
                    foreach (var (squad,block) in lift.Riders) { h.Add(squad.Id); h.Add(block); }
                }
                else if (trip is Run run)
                {
                    h.Add((int)run.For.Kind); h.Add(run.For.Team); h.Add(run.For.At);
                    h.Add(run.Origin); h.Add(run.Serial);
                    h.Add(run.Progress); h.Add(run.Issued); h.Add(run.Distance); h.Add(run.TransferAt); h.Add(run.ShutAt);
                    if (run.For.Kind is Service.Freight or Service.Reload && run.TransferAt>=0) { h.Add(run.Gap); h.Add(run.Rounds); }
                }
            }
            foreach (var g in desk.Units)
            {
                int id=g.Id;
                var n=Notes(g);
                h.Add(Committed(id)); h.Add(attack.Committed.Contains(id)); h.Add(n.LightDuty);
                h.Add(guards.IndexOf(g));
                h.Add(n.Halted ?? -1); h.Until(n.AfootUntil); h.Add(n.Losses); h.Add(n.Lain);
                h.Add(n.Unrelieved ?? -1); h.Add(n.Overrunning ?? -1);
                // Presence still keeps a section out of service until the next review.
                var rest=n.Recovering ?? default;
                h.Add(n.Recovering.HasValue ? Mathf.Max(tick,rest.until) : -1); h.Add(rest.at);
                h.Add(n.Elsewhere ?? -1); h.Until(n.TurnedUntil);
                h.Add(n.Supplier?.Id ?? -1);
                if (n.ClearAt!=0) h.Add(n.ClearAt);
                if (n.Headway.heard!=0) { h.Add(n.Headway.at); h.Add(n.Headway.tried); h.Add(n.Headway.heard); }
                if (n.Repair is { } visit)
                {
                    h.Add(visit.hull); h.Add(visit.gap); h.Add(visit.progress); h.Add(visit.serial); h.Until(visit.retry);
                }
                // Even an expired post counts as an assignment for an idle battery.
                if (n.Post is { } post) { h.Add(post.point); h.Until(post.until); }
                if (attack.Axis.TryGetValue(id,out var way)) h.Add(way);
                if (attack.Sent.TryGetValue(id,out var destination)) h.Add(destination);
                if (attack.Goals.TryGetValue(id,out var target)) h.Add(target);
                if (attack.Drives.TryGetValue(id,out var drive)) { h.Add(drive.to); h.Add(drive.left); }
                if (n.Last is { } task)
                {
                    h.Add(task.tick); h.Add(task.serial); h.Add(task.building); h.Add(task.point);
                    h.Add(task.response); h.Add(task.town); h.Add(task.block); h.Add(task.waiting);
                    h.Add(task.remaining); h.Add(task.progressAt);
                }
                // A failed trip is remembered even when it is idle or has another one.
                if (n.Failed.until>tick) { h.Add(n.Failed.until); h.Add(n.Failed.team); h.Add(n.Failed.at); }
            }
        }
    }

    internal enum RadioEvent { Surrender, Site, Order, Mission, Local, Loss, Drone }

    [LanState]
    internal sealed partial class Radio
    {
        // Sample queued snapshots in send order. Advance uses that order to
        // break ties. Never invoke a callback or read a newer observation.
        internal uint PendingFingerprint(bool exact=false)
        {
            var h=new Skirmish.LanHash(0,exact);
            h.Add(messages.Count);
            foreach (var entry in messages)
            {
                h.Add(entry.Due);
                h.Add(entry.Callback!=null);
                if (entry.Callback!=null)
                {
                    h.Add(entry.CallbackHash);
                    if (entry.Local.recipient!=null) { h.Add(entry.Local.recipient.Key); h.Add(entry.Local.serial); }
                    continue;
                }
                h.Add(entry.Contact!=null);
                if (entry.Contact!=null)
                {
                    h.Contact(entry.Contact.Value);
                    h.Add(entry.Team);
                    h.Add(entry.Observer?.Key ?? -1);
                    if (entry.Observer!=null)
                    {
                        h.Add(entry.Spotter);
                        if (!entry.Spotter) h.Add(entry.Supported);
                    }
                    continue;
                }
                h.Add(entry.Team!=null);
                if (entry.Team!=null)
                {
                    h.Add(entry.Team); h.Add(entry.Slot); h.Status(entry.Status);
                    continue;
                }
                ref readonly var call=ref entry.Packet;
                h.Add(call.Id); h.Add(call.Number); h.Add(call.At); h.Add(call.LeaderSlot);
                if (call.Riding>=0) h.Add(call.Riding);
                h.Order(call.Accepted); h.Add((int)call.Reply);
                h.Add(call.Safe); h.Add(call.Surrendered); h.Add(call.Working); h.Add(call.Paused);
                h.Add(call.OnMission); h.Add(call.MissionTarget); h.Add(call.MissionAim);
                if (call.ChargeSpent) h.Add(true);
                h.Entry(call.Entry);
                h.Add(call.FieldStation); h.Add(call.SuppliesNearby); h.Add(call.AtPoint); h.Add(call.Destination);
                h.MemberReports(call.People);
            }
            return h.Value;
        }
    }

    [LanState]
    internal sealed partial class RoadUser
    {
        internal void TrafficState(ref Skirmish.LanHash h)
        {
            LaneState(ref h);
            h.Add(Still); h.Add(OwnsStreet); h.Add(Queues(h.Tick)); h.Point(ReverseStop); h.Point(over);
            h.Add(Side); h.Add(Turn); h.Add(PersistentId); h.Add(At); h.Add(anchor); h.Add(WaitingForBank);
            h.Add(failedYield); h.Add(shoving); h.Add(Wedged); h.Add(queued); h.Add(YieldingTo); h.Add(Behind);
            h.Until(retry); h.Until(passAfter); h.Add(yieldUntil); h.Add(divergingSince);
            h.Exact(shoulder); h.Exact(lane); h.Exact(turn);
            h.Add(requested); h.Add(streetRevision); h.Add(entered); h.Add(parkedInStreet);
            h.Add(pinchLeg); h.Add(pinchEnd); h.Add(entrance); h.Add(mouth); h.Add(entrySample);
            h.Add(street.Count);
            foreach (var strip in street) h.Add(strip);
            h.Add(approach.Count);
            foreach (var strip in approach) h.Add(strip);
            // The next step extends the wait only for the same person.
            if (HeldBy!=null || WaitedFor!=null)
            {
                h.Add(HeldBy?.Key ?? -1); h.Add(WaitedFor?.Key ?? -1); h.Add(HeldFor);
            }
            if (h.Tick-letAt<=2) h.Add(letAt);
        }
    }

    [LanState]
    internal sealed partial class Person
    {
        internal uint ReactionFingerprint(int tick,bool exact=false)
        {
            var h=new Skirmish.LanHash(tick,exact);
            h.Add(ScanTurn); h.Add(CombatTiming); h.Add(SearchCount);
            h.Add(pinned);
            // Sight, the halt to fire and the following movement window are independent.
            h.Until(readyAt); h.Until(pauseUntil); h.Until(moveUntil); h.Add(strodeAt);
            h.Until(nextCover); h.Until(lowUntil); h.Until(retry);
            h.Add(FieldObserver); h.Add(Short); h.Add(CrewSeat); h.Add(Lands); h.Add(LeftHull?.Key ?? -1);
            if (tick<ThrowUntil) h.Add(ThrowInterrupted);
            if (tick<armorUntil) { h.Add(armorUntil); h.Add(armorAt); }
            if (Raking is Vector3 aim) h.Add(aim);
            if (ShotDown is { } fall) { h.Add(fall.at); h.Add(fall.speed); h.Add(fall.since); }
            h.Add(PressureAt); h.Add(TreatedAt); h.Add(exposedSince);
            if (missedRefuge is { } miss) { h.Add(miss.routes); h.Add(miss.cuts); h.Add(miss.cleared); h.Add(surveyedHoles); }
            if (shutCover is Vector2 shut) h.Add(shut);
            h.Add(postOrder); h.Add(TrenchRun); h.Add(relievedAt);
            if (watchUntil>0 && tick<watchUntil+Handover) h.Add(watchUntil);
            if (tick<standDownAt) { h.Until(standToAt); h.Add(standDownAt); h.Add(alertFace); }
            if (runnerCut is { } link) { h.Add(link.entry); h.Add(link.exit); }
            if (triedTrench!=default) { h.Add(triedTrench.cuts); h.Add(triedTrench.foot); }
            if (pendingFoot)
            {
                h.Add(pendingOrder); h.Add(footRequest); h.Add(startingOrder);
                h.Add(footStart); h.Add(footEnd); h.Add((int)footDuty); h.Add(yardTail); h.Add(pendingSince);
            }
            if (Walking)
            {
                h.Add(roundEdge);
                h.Add(plannedAt); h.Add(MarchOffset); h.Until(catchUpUntil);
                for (int i=cursor;i<steps.Count;i++) h.Add(steps[i]);
            }
            if (passing!=null) { h.Add(passing.Side); h.Add(passing.PersistentId); h.Add(passAxis); }
            if (dismissedCall>=0 && tick-dismissedCall<=14) h.Add(dismissedCall);
            if (!Team.Stats.Human)
            {
                Driver?.TrafficState(ref h);
                h.Add(Previous); wheels.State(ref h); h.Point(reversePoint); h.Point(rearward); h.Until(weighGear); h.Add(leadIn); h.Exact(Asked); h.Add(wayShut);
                turn.State(ref h); h.Until(turnRetry); h.Add(rolled); h.Add(boxed); h.Add(slipped); h.Add(pressed);
                h.Add(retracing); h.Add(retraced); h.Add(retreat); h.Add(trackStroke); h.Add(trackEnd.at); h.Add(trackEnd.facing); h.Add(trackCount);
                for (int i=0;i<trackCount;i++) { h.Add(tracks[i].at); h.Add(tracks[i].facing); }
            }
            h.Add(Stall);
            if (tick<closedUntil) { h.Add(closedUntil); h.Exact(closedStep); }
            h.Until(overUntil);
            if (ClearingDoor!=null) h.Add(ClearingDoor.Id);
            if (Stall>0)
            {
                h.Exact(progressGoal);
                h.Add(System.BitConverter.SingleToInt32Bits(closestGoal));
                h.Add(System.BitConverter.SingleToInt32Bits(shortestRoute));
            }
            if (Stalled) { h.Add(stalledAt); h.Add((int)heldDuty); }
            h.Add(retries);
            h.Add(reckoned); h.Add(wary);
            if (wary) h.Add(System.BitConverter.SingleToInt32Bits(detourWalk));
            if (tick<nextReplan) h.Add(nextReplan);
            if (tick<nextRegroup) h.Add(nextRegroup);
            if (regrouped) h.Add(regrouped);
            if (tick<nextBypass) h.Add(nextBypass);
            if (tick<independentUntil) h.Add(independentUntil);
            // Even after expiry a previous detour changes which corners may be cut.
            h.Add(jammed);
            h.Add(detourAt);
            h.Add(detourTried>=0);
            h.Add(detourFound);
            if (Tracked) h.Add(Turn);
            if (SlowedUntil>tick) h.Add(SlowedUntil);
            if (Team.RiskField!=0 && Slot==0) { h.Add(Team.RiskOrder); h.Add(Team.RiskField); }
            // A passenger door stays closed through a pivot, even at zero speed.
            if (Team.Stats.Seats>0)
            {
                h.Add(face);
                h.Until(Team.Awaited+1);
                if (Team.Gate!=0 || Team.NextPass>tick || !Team.SillsClear(tick))
                { h.Add(Team.Gate); h.Until(Team.NextPass); Team.HashSills(ref h); }
            }
            if (WallLink.Wall!=null || Climbing)
            {
                h.Add(WallLink.Wall?.Id ?? -1); h.Add(WallLink.From); h.Add(WallLink.To);
                h.Add(ClimbStart); h.Add(ClimbTicks);
                if (Heap!=null) h.Add(Heap.Id);
            }
            if (Carrier!=null)
            {
                h.Add(Carrier); h.Add(Seat); h.Add(Aboard); h.Add(PassageStart); h.Add(Doorway);
            }
            Descent?.State(ref h,Team.DropRoof!=null);
            if (Slot==0 && Team.PickupMove!=0) h.Add(Team.PickupMove);
            if (Slot==0 && (Team.Pickup!=null || Team.Dismounting || Team.DoorBlocked!=0))
            {
                h.Add(Team.Pickup); h.Add(Team.DoorBlocked);
                if (Team.DropRoof!=null) h.Add(Team.DropRoof.Id);
                if (Team.Landings!=null)
                {
                    h.Add(Team.UnloadStart);
                    foreach (var at in Team.Landings) h.Add(at);
                }
            }
            if (stepBack.HasValue) h.Add(stepBack.Value);
            if (localHome is { } home) { h.Add(home.place); h.Add((byte)home.why); }
            h.Add(Outlook); h.Add((int)Vigil);
            h.Add(Team.GotOut); h.Add(settleOrder==LastOrder); h.Add(hidden.order); h.Add(hidden.flight);
            if (interruptedOrder==LastOrder)
            {
                h.Add(interruptedOrder); h.Add(committedUntil);
                if (nextBreakRange>0)
                {
                    h.Add(nextBreakRange); h.Add(lastBreakDanger); h.Add(lastClearAdvance);
                }
            }
            if (tick<glanceUntil) h.Add(glanceUntil);
            if (tick<sillUntil) h.Add(sillUntil);
            h.Add(GunAtWindow);
            if (relief>=0) { h.Add(relief); h.Add(reliefOrder); }
            if (Inside)
            {
                HashCourse(ref h);
                h.Add(nextResponse); h.Add(nextWatch); h.Add(face);
                if (tick<warnedUntil) { h.Add(warnedUntil); h.Add(warning); }
            }
            h.Add(LastImpact); h.Add(danger); h.Add(dangerFell); h.Add(shotTick);
            if (shotTick>=0) { h.Add(shotFrom.At); h.Exact(shotFrom.Eye); }
            h.Add(Crawled); h.Add(crawlTo.HasValue);
            if (crawlTo is { } cover) h.Add(cover);
            if (tick<alarmUntil)
            {
                h.Add(alarmUntil); h.Until(pressureUntil); h.Until(washedUntil); h.Until(bearingUntil);
            }
            return h.Value;
        }

        // A drop-off can precede the first aid credit. Only active retries affect
        // the next assignment, even if nobody has pruned the list yet.
        internal uint AidFingerprint(int tick,bool exact=false)
        {
            var h=new Skirmish.LanHash(0,exact);
            h.Add(NeedsPickup);
            h.Add(needsInjuryRest); h.Add(cramped);
            h.Add(resumeAfterAid);
            h.Add(patient?.Key ?? -1);
            if (patient!=null)
            {
                if (Duty==Duty.Carrying)
                {
                    h.Add(liftSince);
                    if (liftSince<0 || Rescues) h.Exact(liftSpot);
                }
                h.Add(tending);
                h.Add(aidProgressAt);
                h.Add(float.IsPositiveInfinity(aidDistance) ? -1f : aidDistance);
            }
            if (deferredAid!=null)
                foreach (var entry in deferredAid)
                    if (RetryPending(entry,tick))
                    {
                        h.Add(entry.Patient.Key);
                        h.Add(entry.Retry);
                    }
            return h.Value;
        }
    }

    internal sealed partial class PassengerStop
    {
        internal void State(ref Skirmish.LanHash h)
        {
            h.Add(Order); h.Add(Point); h.Add(Onward ?? default); h.Add(Quiet); h.Add(Passing); h.Add(Stays); h.Add(Riders.Count);
            foreach (var (group,order) in Riders) { h.Add(group.Id); h.Add(order); }
        }
    }

    internal sealed partial class PassengerDeparture
    {
        internal void State(ref Skirmish.LanHash h)
        {
            h.Add(Point); h.Add(Onward ?? default); h.Add(Carries); h.Add(Passing); h.Add(Arrival); h.Add(Entry); h.Add(Reverse);
            h.Add((int)Purpose); h.Add(Escort); h.Add(RiskField);
            h.Add(House?.Id ?? -1); h.Add(Run); h.Add(Riders.Count);
            foreach (var (group,order,walk) in Riders) { h.Add(group.Id); h.Add(order); h.Add(walk); }
            h.Add(Lent); h.Add(Standing); h.Add(Stop!=null); Stop?.State(ref h);
        }
    }

    [LanState]
    internal sealed partial class Section
    {
        internal void WatchState(ref Skirmish.LanHash h)
        {
            h.Add(RearWatch?.Key ?? -1); h.Add(watchOrder); h.Until(nextWatch);
            h.Add(Guard.HasValue); if (Guard is Vector2 from) h.Add(from);
            h.Add(Fetch?.Key ?? -1); if (Fetch!=null) { h.Add(fetchOrder); h.Add((int)fetchState); }
            h.Add(FetchWalk); h.Add(FetchBack!=null); FetchBack?.State(ref h);
            h.Add(Smoker?.Key ?? -1); h.Add(SmokeStart); h.Add(quietTicks);
            h.Add(breakOrder); h.Add(nextSmoker); h.Until(nextBreak);
            h.Add(Relief?.Key ?? -1); h.Add((int)PreferredGround); h.Until(NextGroundCheck);
            // A past alarm still tells the column it came under fire on this approach.
            h.Until(CautiousUntil); h.Add(CautiousUntil>Accepted.OrderedAt); h.Add((int)Reply);
            h.Add(movedFrom); h.Add(movedAt); h.Add(roadOrder); h.Add(roadWhole); Answer.State(ref h); h.Add(Overheard.flight); h.Add(Overheard.since); h.Add(GunNear); h.Add(ShortBy);
            if (h.Tick<nextCall.Due) h.Warning(previousCall);
            h.Warning(nextCall);
        }
    }

    [LanState]
    public sealed partial class Structure
    {
        internal void Occupants(ref Skirmish.LanHash h)
        {
            h.Add(LastStage); h.Add(lostMask);
            if (Service!=null) { h.Add(Service.Side); h.Add((int)Service.Type); }
            if (!Walled) return;
            h.Add(doorBlown);
            HashEntry(ref h); HashPosts(ref h);
        }
    }

    [LanState]
    public sealed partial class Skirmish
    {
        // Compare at the same completed tick. StateHash uses exact float bits for local replays.
        // Keep the wire value independent of frame sampling, captions and route caches.
        internal uint LanFingerprint() => BattleState(false).Value;

        LanHash BattleState(bool exact)
        {
            var h=new LanHash(Ticks,exact);
            h.Add(Ticks); h.Add((int)Result); h.Add((int)Map.Layout.Id); h.Add(Map.Routes.ImpactHash);
            Map.Routes.QueueState(ref h);
            if (Map.Size.Width!=FieldSize.Standard.Width || Map.Size.Height!=FieldSize.Standard.Height)
            {
                h.Add(Map.Size.Width);
                h.Add(Map.Size.Height);
            }
            h.Add((int)Rules.Mode); h.Add((int)Rules.Rival); h.Add(Rules.Minutes); h.Add((int)Rules.Sky);
            h.Add(Rules.Supplies); h.Add(Rules.TownTarget); h.Add(Rules.Versus); h.Add(Rules.Pairs); h.Add(Rules.Guided); h.Add((int)Rules.AlderFaction);
            h.Add(residentActive); h.Add(companyAI!=null);
            h.Add(MatchSeed);
            h.Add(Rules.PreviousOpening); h.Add((int)Started);
            h.Add(LastCommandTick); h.Add(replacementKey);
            h.Add(Rules.TeamCount); h.Add(Rules.AiMask); h.Add(Winner);
            for (int i=0;i<sides.Length;i++)
            {
                var f=sides[i];
                h.Add((int)f.Faction); h.Add(radios[i].PendingFingerprint(exact));
                if (i<2) continue;
                h.Add(extraPlanners[i]!=null);
            }
            ObjectiveState(ref h);
            Mines.State(ref h);

            foreach (var f in sides)
            {
                h.Economy(f);
                var planner=Planner(f);
                planner?.ConstructionState(ref h);
                planner?.PlanningState(ref h);
                h.Add(f.Support!=null);
                f.Support?.PlanningState(ref h);
                var desk=Desk(f.Side);
                h.Reports(desk);
                h.Remembered(f.Heavy);
                foreach (var s in Teams(f.Side)) h.Unit(f,s,desk.Units[s.Id]);
            }
            h.Add(people.Count);
            foreach (var p in people)
            {
                h.Member(p,Ticks);
                foreach (var force in sides)
                {
                    if (force.Side==p.Team.Side) continue;
                    ref var sight=ref p.SightFor(force.Side);
                    sight.State(ref h);
                    if (p.Team.Surrendered) h.Add(Desk(force.Side).Surrendered(p.Key));
                }
            }

            SupplyNetwork.State(ref h);
            Wards.State(ref h);

            h.Add(SupplyNetwork.nextStockReport); h.Add(lastTerrain);
            h.Add(transporting); h.Add(ropes.Count);
            foreach (var passenger in ropes) h.Add(passenger.Key);
            h.Add(Interference.coolingCount); h.Add(Interference.coolingUntil); h.Add(earliestImpact); h.Add(checkedShells);
            h.Add(crewCursor); h.Add(Map.Structures.Count);
            foreach (var b in Map.Structures)
            {
                h.Add(b.Id); h.Add(b.BuiltBy); h.Add(b.Side); h.Add(b.Inside); h.Add(b.Fortification);
                if (b.BuiltBy!=0) { h.Add(b.Center); h.Add(b.Yaw); }
                h.Add(b.Integrity); h.Add(b.Embers); h.Add(b.PendingDamage); h.Add(b.BreakOrigin); h.Until(b.DoorFreeAt);
                h.Add(b.FractureCount);
                for (int i=0;i<b.FractureCount;i++)
                {
                    var scar=b.Fracture(i);
                    h.Add(scar.Point); h.Add((int)scar.Face); h.Add(scar.Wear); h.Add(scar.Opened);
                }
                // Rounding can hide a change of floor plan or which side of a doorway broke.
                h.Add(b.Stage);
                if (b.HasFixedGun) { h.Add(b.Model=="Bunker"); h.Add(b.GunReadyAt); h.Add(b.GunBurst); h.Add(b.GunBelt); }
                h.Add(b.PostLostAt?.Length ?? 0);
                if (b.PostLostAt!=null)
                    foreach (int lost in b.PostLostAt) h.Add(lost);
                if (b.Rubble) h.Add(b.Door);
                if (b.CrewWork) { h.Add(b.LinkedEntrance); h.Add(b.OwnPassage); h.Add(b.Door); h.Add(b.DoorLift); }
                b.Occupants(ref h);
                if (!Crewed(b)) continue;
                // A new work may still be waiting for its first crew review.
                crews.TryGetValue(b,out var crew);
                h.Add(crew?.Team);
                h.Add(crew?.Watch?.Count ?? 0);
                if (crew?.Watch!=null)
                    foreach (var request in crew.Watch) h.Staff(request);
            }
            Map.State(ref h);
            foreach (var change in Map.Cleared)
                if (Battlefield.Goods(change.prop)!=null) { h.Exact(change.prop.Point); h.Add(change.flat); }

            HashFlights(ref h);
            h.Add(live.Count);
            foreach (var flight in live)
            {
                h.Add(flight.round.Side); h.Add(flight.round.Tick); h.Add(flight.round.Landing);
                h.Add(flight.building?.Id ?? -1);
                h.Add(flight.round.At(flight.round.Lands));
                if (flight.building!=null)
                {
                    h.Add(flight.round.SupportStage);
                    h.Add(flight.round.At(Ticks)); h.Add(flight.round.SpeedAt(Ticks));
                }
            }
            h.Add(inbound.Count);
            foreach (var flight in inbound)
            {
                var round=shells[flight.index];
                h.Add(round.Side); h.Add(round.Tick); h.Add(round.Explosion); h.Add(round.Landing); h.Add(round.Adjusting);
                h.Add((int)round.Source); h.Add(round.Smoke);
                if (round.TubeIndex>=0) h.Add(round.TubeIndex);
                h.Add(flight.crew); h.Add(flight.crew.Mission==flight.mission);
            }
            // Replay diagnostics include picture history. A peer can have a different view.
            if (exact) { h.Add(Map.Routes.Revision); h.Add(shots.Count); h.Add(shells.Count); }
            return h;
        }

        void ObjectiveState(ref LanHash h)
        {
            Towing.State(ref h);
            HashBridge(ref h);
            Decks.State(ref h);
            Phones.State(ref h);
            Interference.State(ref h);
            Light.State(ref h);
            Canisters.State(ref h);
            Deployed.State(ref h);
            Salvage.State(ref h);
            CraterWatch.State(ref h);
            Engineering.State(ref h);
            HashCrew(ref h);
            HashCapture(ref h);
            HashRecon(ref h);
            HashSuppress(ref h);
            HashAssaults(ref h);
            foreach (var driver in vehicles)
                if (driver.Team.Drop is { } drop) { h.Add(driver.Key); drop.State(ref h); }
            HashFire(ref h);
            h.Add((int)Rules.Mode);
            Rules.Contest.Compare(this,ref h);
            foreach (var town in towns)
                for (int i=0;i<Town.BlockCount;i++)
                {
                    var block=town.Block(i);
                    h.Add(block.Owner); h.Add(block.Claimant); h.Add(block.Claim); h.Add(block.Contested);
                    h.Add(block.Scoring); h.Add(block.VacantSeconds); h.Add(block.GraceUsed); h.Add(block.Abandoned);
                    // A look is the street as it was hashed back then, so its time stands for it.
                    foreach (var force in sides)
                    {
                        var known=town.Known(force.Side);
                        h.Add(known.Seen[i].At); h.Add(known.Sent[i].At); h.Add(known.Heard[i].At); h.Add(known.Lookouts[i]?.Key ?? -1);
                    }
                }
        }

        void HashFlights(ref LanHash h)
        {
            // Only pending impacts can still change play. The view also retains
            // expired rounds and annotates them with what each observer saw.
            h.Add(travelling.Count);
            foreach (var flight in travelling) flight.State(ref h);
        }

        // FNV-style word mixing in a stack value. Round world coordinates to
        // 1/32 m and keep finer precision for fractional progress and health.
        internal struct LanHash
        {
            internal ulong Full;
            public readonly uint Value => unchecked((uint)Full);
            internal readonly int Tick;
            readonly bool exact;
            readonly ulong prime;
            public static LanHash Start => new LanHash(0);
            internal LanHash(int tick,bool exact=false)
            {
                Tick=tick;
                this.exact=exact;
                Full=exact ? 14695981039346656037ul : 2166136261u;
                prime=exact ? 1099511628211ul : 16777619u;
            }
            internal LanHash(RadioEvent kind)
            {
                this=Start;
                Add((int)kind);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Add(uint v) => Full=unchecked((Full^v)*prime);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Add(int v) => Add(unchecked((uint)v));
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Add(bool v) => Add(v ? 1 : 0);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal void Until(int due) => Add(exact || due>Tick ? due : 0);
            internal void Add(RoadUser driver)
            {
                Add(driver!=null);
                if (driver!=null) { Add(driver.Side); Add(driver.PersistentId); }
            }
            internal void Add(in Routes.Strip strip)
            {
                Exact(strip.Center); Exact(strip.Axis); Exact(strip.Half); Add((int)strip.Kind);
            }
            internal void Add(Section team)
            {
                Add(team?.Side ?? 0);
                Add(team?.Id ?? -1);
            }
            public void Add(in Magazine feed)
            {
                Add(feed.Loaded); Add(feed.ReloadUntil); Add(feed.ReloadCapacity); Add((int)feed.Mode); Add(feed.Fired); Add(feed.BarrelLoad);
            }
            public void FireControl(Person p)
            {
                if (p.HeldWeapons!=0) Add(p.HeldWeapons);
                Add(p.NextRound); Add(p.Burst); Add(p.FireUntil); Until(p.HeldUntil); Add(p.MaskedSince); Until(p.RevealUntil); Until(p.KneelingUntil); Until(p.BearsAt); Until(p.VolleyUntil); Until(p.UpAt); Add(p.LastSuppression); Add(p.LossTold); Add(p.SuppressiveBurst);
                Add((int)p.Change.From); Add((int)p.Change.To); Add(p.Change.Since);
                if (p.Change.Pivot.Total>0)
                {
                    Add(p.Change.Pivot.Rise); Add(p.Change.Pivot.Turn); Add(p.Change.Pivot.Drop);
                    Add(System.BitConverter.SingleToInt32Bits(p.Change.Pivot.Degrees));
                }
                if (p.Team.Vehicle?.Gun!=null) { Add(p.Turret); Add((int)p.Gaze); Exact(p.WatchBearing); Until(p.WatchUntil); }
                Add(p.PersonalFeed); Add(p.PostBelt); Add(p.AimTicks); Add(p.DrawTicks);
                if (p.RifleSince>=0) Add(p.RifleSince);
                if (p.ServesLauncher || p.HasTube) { Add(p.LauncherCalled); Until(p.SlungAt); Add(p.FallBackAt); Add((int)p.Loading); Add(p.Sling); Add(p.Primed); }
                if (p.Launcher || p.ThrowUntil>Tick) Exact(p.ShotFacing);
                if (p.Stations==null) return;
                Add(p.RakeWindow); Add(p.SpareMissiles); Add(p.LoadingMissile);
                foreach (var gun in p.Stations)
                {
                    Add(gun.Ammo); Add(gun.Ready); Add(gun.FiredAt); Add(gun.Burst); Add(gun.BarrelLoad); Add(gun.AimTicks); Add(gun.Window); Add(gun.Target?.Key ?? -1);
                    Exact(gun.Facing); Add(gun.Slope); Add(gun.Turn); Add(gun.Lift);
                }
            }
            void Add(in GunDrive drive) { Add(drive.Speed); Exact(drive.Mark); Add(drive.Locked); }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal static int Rounded(float value)
            {
                // In [2^23, 2^24] adjacent floats are integers. Addition rounds ties to even.
                const float middle=3*(1<<22);
                if (value>=-(1<<22) && value<=1<<22)
                    return System.BitConverter.SingleToInt32Bits(middle+value)-System.BitConverter.SingleToInt32Bits(middle);
                return Mathf.RoundToInt(value);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Add(float v) => Add(exact ? System.BitConverter.SingleToInt32Bits(v) : Rounded(v*1024));
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Add(Vector2 v)
            {
                if (exact) { Exact(v); return; }
                Add(Rounded(v.x*32)); Add(Rounded(v.y*32));
            }
            public void Add(Vector3 v)
            {
                Add(v.Ground());
                Add(exact ? System.BitConverter.SingleToInt32Bits(v.y) : Rounded(v.y*32));
            }
            internal void Exact(Vector2 point)
            {
                Add(System.BitConverter.SingleToInt32Bits(point.x));
                Add(System.BitConverter.SingleToInt32Bits(point.y));
            }
            internal void Exact(double v)
            {
                long bits=System.BitConverter.DoubleToInt64Bits(v);
                Add((uint)bits); Add((uint)(bits>>32));
            }
            internal void Point(Vector2? v) { Add(v.HasValue); if (v.HasValue) Add(v.Value); }
            internal void SiteRef(Force f,Site site) => Add(site==null ? -1 : f.Sites.IndexOf(site));
            void JobRef(Force f,Assignment job) => Add(job==null ? -1 : f.Works.IndexOf(job));

            public void Staff(StaffRequest request)
            {
                Add(request!=null);
                if (request==null) return;
                Add((int)request.Role); Add(request.Due); Add(request.Team);
                Add(request.Training!=null); Add(request.Cancelled);
            }

            public void Economy(Force f)
            {
                Add(f.Side); Add(f.LastTicket); Add(f.Supplies); Add(f.Personnel); Add(f.Reserved); Add(f.Count); Add(f.Built);
                f.Air.State(ref this);
                foreach (int serial in f.Serials) Add(serial);
                Add(f.DeploymentBase); Point(f.Rally);
                Add(f.Inbound.Fleet); Add(f.Inbound.Deliveries); Add(f.Inbound.UnloadLeft); Add((int)f.Inbound.State);
                var load=f.Inbound.NextLoad(f);
                Add(load.recruits); Add(load.supplies);

                Add(f.Queue.Count);
                foreach (var job in f.Queue)
                {
                    Add(job.Ticket); Add(job.Stats.OrderId); Add(job.Left); Add(job.Cost); Add(job.Staff); Add(job.Paid); Add(job.Fleet);
                    Add(job.Waiting); Add(job.BlockedSince); Add(job.Gate); Add(job.Request!=null);
                    SiteRef(f,job.Source); SiteRef(f,job.Destination); JobRef(f,job.Pad);
                    Add((int?)job.Arrival ?? -1); Exact(job.MoveTo); Add(job.Enter?.Id ?? -1); Add(job.HoldFire); Add(job.Reinforcement);
                }
                Add(f.Works.Count);
                foreach (var w in f.Works)
                {
                    Add(w.Ticket); Add((int)w.Type); Exact(w.Start); Exact(w.End); Add(System.BitConverter.SingleToInt32Bits(w.Yaw)); Add(w.Building?.Id ?? -1);
                    Add(w.Side); Add(w.BuildersSent); Add(w.Paid); Add(w.Staff); Add(w.Dug); Add(w.LastWorkTick);
                    Add(w.Builders); Add(w.Laid); Add(w.Length);
                    Add(w.Faces.Count);
                    foreach (var face in w.Faces)
                    {
                        Exact(face.From); Exact(face.To); Exact(face.Open); Add(face.Layer); Exact(face.Share);
                        Add(face.Hand?.Key ?? -1); Add(face.Contested); Until(face.RetryAt);
                    }
                    Add(w.Spits.Count);
                    foreach (var (from,to,cut) in w.Spits) { Exact(from); Exact(to); Add(cut); }
                    Exact(w.Completed);
                    Add(w.Contested); Add(w.Funded); Add(w.ForAircraft); Add(w.ResumeAt); Add(w.RetryAt); Add(w.RoadWatched); Add(w.Fronted); Add(w.Tried.Count); foreach (var stood in w.Tried) Point(stood); JobRef(f,w.AccessFor); SiteRef(f,w.Front);
                    Add(w.Path.Count);
                    foreach (var point in w.Path) Exact(point);
                    if (w.Type==Works.Outpost)
                        foreach (var role in WatchRoles) Add(w.Watch.Has(role));
                    JobRef(f,w.Access);
                }
                Add(f.Sites.Count);
                foreach (var site in f.Sites)
                {
                    Add((int)site.Type); Add(site.Side); Add(site.Position); Add(site.Yaw); Add(site.Host?.Id ?? -1);
                    Add(site.MainYard); Add(site.Truck?.Id ?? -1); Until(site.TruckDue); Add(site.Opened); Add(site.RunnerCarry); Until(site.HuntedUntil);
                    Add(site.Lost); Add(site.TakenDown); Add(site.Claimant); Add(site.Capture); Add(site.ReportedTo); Add(site.PendingReports); Add(site.Ammo);
                    Add(System.BitConverter.SingleToInt32Bits(site.DeckDamage));
                    Add(site.Struck);
                    Add(site.Hits.Count);
                    foreach (var hit in site.Hits)
                    {
                        Add(hit.Point.Ground()); Add(System.BitConverter.SingleToInt32Bits(hit.Point.y));
                        Add(System.BitConverter.SingleToInt32Bits(hit.Wear));
                    }
                    Add(site.Reported); Add(site.ReportedAt); Until(site.JamUntil); Until(site.NextReport);
                    Add((int)site.Priority); Add(site.Target); SiteRef(f,site.Parent);
                    Add(site.RunnerStores); Add(site.Courier?.Key ?? -1);
                }
            }

            internal void Contact(Sighting? value)
            {
                Add(value.HasValue);
                if (value is not Sighting report) return;
                Add(report.Key); Add(report.At); Add(report.Position); Add(report.Facing); Add(report.OrderId); Add(report.Post);
                Add((int)report.Action);
                if (report.Stats.Helicopter) Add(System.BitConverter.SingleToInt32Bits(report.FlightHeight)); // Airborne is height above zero.
                Add(report.Evacuating); Add(report.OpenAbove);
                if (report.ObservedEquipment is Faction equipment) Add((int)equipment);
            }

            // The commander acts on the last delivered roll call even when
            // the live squad has since moved, stood up or been resupplied.
            internal void MemberReports(System.ReadOnlySpan<PersonReport> members)
            {
                Add(members.Length);
                foreach (ref readonly var report in members) Status(report);
            }

            void Nobody((int key,int at)? empty)
            {
                if (empty is var (key,at)) { Add(key); Add(at); }
            }

            internal void Status(in PersonReport report)
            {
                Add(report.Key); Add(report.At); Add((int)report.Condition); Add(report.Experience);
                report.Crew.HashRelief(ref this);
                if (report.Crew.Wounds!=0) Add((int)report.Crew.Wounds);
                if (report.Crew.CabHits!=0 || report.Crew.Disabled) { Add(report.Crew.CabHits); Add((int)report.Crew.Drive); }
                Add(report.Crew.SmokeSpent); Add(report.Crew.NextSmoke);
                if (report.ScreenFacing!=default) Add(report.ScreenFacing);
                if (report.Mount.occupied!=0)
                {
                    var seat=report.Mount;
                    Add(seat.occupied); Add((int)seat.poses); Add((int)(seat.poses>>32));
                    Exact(seat.axis); Exact(seat.gun); Add(System.BitConverter.SingleToInt32Bits(seat.slope));
                }
                Add(report.Crew.InterceptorsSpent); Add(report.Crew.NextIntercept); Add(report.Crew.FlaresSpent);
                if (report.FuelKg>0 || report.FlightHeight>0) Exact(new Vector2(report.FlightHeight,report.FuelKg));
                Add(report.VehicleRefillCost); Add(report.MachineGunRounds); Add(report.Missiles); Add(report.SpareMissiles); Add(report.AuxRounds);
                if (report.GunReadyAt!=0) Add(report.GunReadyAt);
                Add(report.Recovered);
                if (report.Condition==Condition.Unable) { Add(report.AidSeconds); Add(report.Unconscious); }
                if (report.Aboard) Add(true);
                if (report.Aside!=OwnStep.None) Add((int)report.Aside);
                Add((int)report.Duty); Add(report.CarePartner!=null); Add(report.Position);
                Add(report.Aperture); Add(report.WeaponRange); Add(report.RakeRange);
                Add(report.Building); Add(report.Post); Add(report.EnRoute); Contact(report.Direct); Contact(report.Shared); Nobody(report.Empty);
                Add((int)report.Stance); Add(report.Strain); Add(report.Pinned); Add(report.UnderFire); Add(report.FireFrom);
                Add(report.OutOfReach); Add(report.Covers); Add(report.Dashes); Add(report.Firing); Add(report.Sheltered); Add(report.InTrench);
                Add(report.Ammo); Add(report.BlastAmmo); Add(report.Reserve);
                if (report.PostOrder>=0)
                {
                    Add(report.PostOrder); Add(report.TrenchPost); Add(report.AtTrench); Add(report.HeldUp);
                }
            }

            internal void Remembered(HeavyWeapons heavy)
            {
                Remembered(heavy.All);
                Remembered(heavy.Parked);
            }

            void Remembered(System.Collections.Generic.List<Threat> list)
            {
                Add(list.Count);
                foreach (var t in list)
                {
                    Contact(t.Report);
                    Add(t.Key); Add(t.At); Add(t.Since); Add(t.Seen); Add(t.Watched);
                    Add(t.Armour); Add(t.Tank); Add(t.Site); Add(t.Moved); Add(t.Reach);
                }
            }

            public void Reports(CommandPost desk) => desk.State(ref this,new LanHash(0,exact));

            internal void Order(in OrderDetails order)
            {
                if (order.Pause!=OrderPause.None)
                {
                    Add(-15); Add((int)order.Pause); Add((int)order.ResumePurpose); Add(order.ResumeRun);
                }
                Add(order.Kind.HasValue ? (int)order.Kind.Value : -1); Add((int)order.Purpose);
                if (order.Escort!=0) { Add(-12); Add(order.Escort); }
                // Tasks the rules ask about. The others are wording.
                if (order.Task==Commander.TakeVehicle) Add(-16);
                if (order.Task==Commander.OutOfSight) Add(-18);
                if (order.Entry!=default) { Add(-14); Exact(order.StepOff); Exact(order.Entry); Add(order.Covered); }
                if (order.Quarry.HasValue) { Add(-17); Contact(order.Quarry); }
                if (order.Toward!=default) { Add(-18); Exact(order.Toward); }
                Add(order.OrderedAt); Exact(order.From); Add(order.Work); Add(order.Building ?? -1); Posts(order.TrenchPosts);
            }

            void Posts(Vector2[] posts)
            {
                Add(posts?.Length ?? -1);
                if (posts!=null) foreach (var point in posts) Add(point);
            }

            internal void Entry(in EntryReport report)
            {
                if (!report.Active) return;
                Add(report.Building); Add(report.At); Add(report.Progress);
                Add(report.Joined); Add(report.Holding); Add(report.Open); Add(report.Floor);
            }

            internal void Warning(in TrafficCall call)
            {
                if (call.Over(Tick)) return;
                Add(call.Driver.Side); Add(call.Driver.PersistentId); Add(call.Sender); Add(call.Sent); Add(call.Due); Add(call.OnNet); Add(call.Origin);
                Add(call.Sample.At); Add(call.Sample.Axis); Add(call.Sample.Half); Add(call.Sample.Speed);
            }

            public void Unit(Force f,Section s,Group g)
            {
                Add(s); Add(s.Stats.OrderId); Add(s.Party); Add(s.Wiped); Add(s.Safe); Add(s.Isolated);
                Add(s.Surrendered); Add(s.BreakingSince); Until(s.EntryLostUntil); Add(s.Reserve); Add(s.Loot); Add(s.LootHome); Until(s.TransferUntil);
                foreach (var leg in s.Legs) leg.State(ref this);
                s.Departure?.State(ref this);
                Add(g.Issued); Add(g.Acknowledged); Add(g.ReportedAt); Add(g.Position); Add(g.Destination);
                Add(g.Garrison); Add(g.Present); Add(g.Dead); Add(g.Busy); Add(g.EnRoute); Add((int)g.Reply);
                Add(g.OnMission); Add(g.MissionTarget); Add(g.MissionAim);
                if (s.Role==Role.Specialist) Add(g.ChargeSpent);
                if (s.Riding!=null || g.Riding!=null || g.Boarding!=null)
                {
                    Add(s.Riding); Add(g.Riding?.Id ?? -1); Add(g.Boarding?.Id ?? -1); Add(s.DoorBlocked);
                }
                Add((int)g.Equipment); Add(g.Wounded); Add(g.Safe); Add(g.Surrendered); Add(g.LostAt);
                Add(g.FieldStation); Add(g.SuppliesNearby); Add(g.WorkPaused); Add(g.FireFrom);
                Add(g.Radio); Until(g.OrderDue); Entry(g.Entry);
                Staff(g.Staffing); Add(g.Supply!=null); Add(g.Assault!=null);
                Add(g.Trip!=null); g.Trip?.State(ref this); Add(g.ToldWhy.Count);
                Add(g.Contact); Add(g.UnderFire); Add(g.PinnedDown); Add(g.LastFireReport);
                Order(g.Details); Order(s.Accepted);
                JobRef(f,g.PendingWork); JobRef(f,s.Work);
                // A drive or march that is broken off is taken up again from this, also long after it was heard.
                if (g.PendingMove is { } move)
                {
                    Add(true); Add(move.run); Add(move.heading);
                }
                else Add(false);
                if (s.SideThreat is Role threat) { Add(-13); Add((int)threat); }
                Add(s.LastOrder); Add(s.LastReceived); Until(s.NextReport); Until(s.FreeChannel); Add(s.Radio);
                Until(s.OutOfReachUntil); Until(s.CoversUntil); Until(s.NextStep); Add(s.ShotOrder); Exact(s.SentTo); Add(s.DashLeft); Add(s.RunInOrder); Add(s.RunInAll);
                Add(s.WatchNext);
                if (s.WatchNext!=0) Add(s.WatchKey);
                if (s.CrewReturn is Vector2 place) Add(place);
                foreach (var member in s.People) Add(member.Key);
                Add(s.Destination); Add(s.Heading); Add(s.Lookout); Add(s.ArrivalOrder); Add(s.MarchOrder); Add(s.RunOrder); Add(s.TrenchOrder);
                if (s.MarchOrder==s.LastOrder)
                {
                    Add(s.StepOff); Add((int)s.Screen); Add(s.OpenWedge);
                    if (s.Street.Next!=0)
                    {
                        ref var street=ref s.Street;
                        Add(street.Next); Add(street.Centre); Add(street.Axis); Add(street.Half);
                        Add(street.Near); Add(street.Far); Add(street.OpenAt); Add(street.Looked);
                        Add(street.CheckSide); Add(street.DangerUntil);
                        if (street.DangerUntil>0) Add((int)street.Danger);
                    }
                    Add(s.BrokenApproach.HasValue);
                    if (s.BrokenApproach is Vector2 abandoned) Add(abandoned);
                }
                Add(s.OrderedStance.HasValue ? (int)s.OrderedStance.Value : -1); Add(s.SuppressionOrdered); Add((int)s.Tempo);
                Add((int)s.Stalks); Add(s.StalkOver);
                Add(s.Lying); Add(s.LyingClosest); Add(s.SightsUntil);
                Add(s.HoldFire); Add(s.StayLow); Until(s.OpenBy); if (s.OpenBy>Tick) Add(s.Opener?.Key ?? -1); Add(s.FireEnds); Contact(s.ForcedTarget);
                if (s.ForcedTarget.HasValue) Add(s.Pursuing);
                if (s.OnReturn is { } saved)
                {
                    Add((int?)saved.stance ?? -1); Add((int)saved.tempo); Add(saved.hold); Add(saved.suppress);
                    Contact(saved.target); Add(saved.pursue);
                    if (saved.area is { } area) area.Hash(ref this);
                }
                if (s.Role==Role.Specialist) Add(s.ChargeSpent);
                Add(s.Overwatch); Add(s.Bound); Add(s.NextBound); Until(s.NextAreaEvent); Add(s.Spacing); Add(s.Garrison?.Id ?? -1);
                Add(g.LeaderSlot); Add(s.ActingLeader?.Key ?? -1); Add(s.HandoverTicks);
                Add(g.Held);
                if (g.SupersededPosts is { Count: >0 })
                    foreach (var request in g.SupersededPosts)
                    {
                        Add(request.order); Add(request.replacedAt); Posts(request.posts);
                    }
                if (g.TrenchPosts!=null || g.ReportedPosts!=null)
                {
                    if (g.Pending) Posts(g.ReportedPosts);
                    Add(g.Trench.pending);
                }
                MemberReports(g.Reports); MemberReports(s.LocalReports);
                s.WatchState(ref this);
                if (s.BridgeWork!=null) Add(s.BridgeWork.Ticket);
                Add(s.PurchaseTicket); Point(s.ExitRally); SiteRef(f,s.ExitPost);
                Add(s.VacancyKey); Add(s.ReplacementDue); Add(s.RecruitKey); Add(s.Meeting); Add(s.ArrivalFacing);
                if (s.Role==Role.Drone) s.Drone.State(ref this,g,true);
                if (s.Role==Role.Hauler)
                {
                    var line=s.Supply;
                    Add(g.SupplyTicket); Add(line!=null);
                    if (line==null) return;
                    SiteRef(f,line.Source); SiteRef(f,line.Destination); Add(line.Target?.Id ?? -1);
                    Add(line.Convoy); Add(line.Once); Add(line.Done); Add(line.TookOver); Add((int)line.Stage); Add(line.Delivered); Add(line.Loading); Add(line.RetryAt); Point(line.Bay);
                    // A different wait at the same stop can release the reserved bay.
                    Add((int)line.Wait);
                    Point(line.Apron); Add(line.BayAt); Add(line.Balked.Count); foreach (var bay in line.Balked) Add(bay); Add((int)line.BayLeg);
                    SiteRef(f,line.WaitSite); Add(line.WaitGroup?.Id ?? -1); Add(line.ClearAt); Point(line.Anchor);
                }
                if (!Profile.Indirect(s.Role)) return;
                Until(s.PackUntil); Add(s.VolleySpent); Until(s.VolleyReset); Add(s.MountFacing);
                Add(s.LaidAt); Add(s.Baseplate); Add(s.Lay); Until(s.NextMortar); Add(s.MissionOrder);
                Add(s.OrderedPoint); Point(s.PendingAssignment);
                // A finished mission still aims the next salvo at the same ground.
                Add(s.Registered!=null);
                if (s.Registered is { } last) { Add(last==s.Mission); Add(last.Target); Add(last.Offset); Add(last.Adjusted); }
                var mission=s.Mission;
                Add(mission!=null);
                if (mission==null) return;
                Add(mission.Target); Add(mission.Offset); Add(mission.Effect); Add(mission.Ordered); Add(mission.Smoke); Add(mission.Serial);
                Add(mission.Rounds); Add(mission.Adjusted); Add(mission.Lost); Add(mission.Spotting);
            }

            public void Member(Person p,int tick)
            {
                Add(p.Key); Add(p.DrawState); Add(p.Team); Add(p.Slot); Add(p.LastOrder);
                Add(p.Position); Add(p.Facing); Add(p.Velocity); Add(p.Goal); Add(p.Destination);
                if (p.AtGunControls)
                {
                    Add(p.ControlUntil); Add(p.GunContact); Exact(p.Controls); Exact(p.GunPoint);
                    Add(p.GunHeight); Add(p.DriveOrder); Add(p.Driving); Add(p.Trigger);
                }
                if (p.BelowDeck) Add(p.BelowDeck);
                if (p.Flight!=null) Exact(p.PreviousFacing);
                p.Flight?.State(ref this);
                if (p.RepairPoint is Vector2 contact) Exact(contact);
                if (p.Mine!=null) Add(p.Mine.Id);
                if (!p.Team.Stats.Human) Add(p.Backing);
                Add(p.StepsLeft); Add(p.FollowingTrench); Add(p.Stalled); Add(p.MarchGoal);
                Add(p.Building?.Id ?? -1); Add(p.Inside); Add(p.Post);
                Add((int)p.Health); Add((int)p.Duty); Add((int)p.Stance); Add(p.Injuries); Add(p.Bleeding);
                Add(p.Strain); Add(p.Fatigue); Add(p.FastFatigue); Add(p.Aid); Add(p.Tied); Add(p.Experience); Add(p.NextFieldExperience); Until(p.RestUntil); Add(p.Recovered);
                if (p.DamageTick==tick) Exact(p.ImpactDirection);
                Add(p.Helper?.Key ?? -1); Add(p.ReturningPatient); Add(p.Dragging); Add(p.Scrapped); Exact(p.Salvaged); Add(p.Repairer); Add(p.Prepared); Add(p.LastRepair); Add(p.RepairSize);
                Exact(p.HookAnchor); Exact(p.HookOrigin); Add(p.HookTicks); Add(p.DamageTick); Add(p.InjuryTick); Add(p.InjuryIndoors);
                Add(p.ReactionFingerprint(tick,exact));
                Add(p.AidFingerprint(tick,exact));
                if (p.ReturnTo is { } care)
                {
                    SiteRef(p.Team.Company,care.Site);
                    Add(care.Point);
                }
                Add(p.Target?.Key ?? -1); Until(p.LookUntil); Add(p.LookFacing); Add(p.TurretFacing);
                if (tick<p.ThreatUntil) { Add(p.ThreatenedKey); Add(p.ThreatUntil); }
                Add(p.PendingArmorDamage);
                Contact(p.Seen); Contact(p.Heard); Nobody(p.Empty);
                Until(p.NextCheck); Until(p.NextBroadcast); Add(p.Sheltered); Add(p.InTrench); Add(p.Ducked); Add(p.Exposed); Add(p.GrenadeCoverUntil);
                Add(p.MortarFireUntil); Add(p.ThrowUntil); Add(p.DiveUntil); Until(p.NextThrow);
                FireControl(p);
                if (tick<p.DiveUntil) { Add(p.DiveGoal); Add(p.DropBy); Add((int)p.Evade.From); Add(p.Evade.Since); Add(p.Evade.Way); }
                Add(p.Ammo); Add(p.BlastAmmo); Add(p.Grenades); Add((int)p.Kit.Load); Add((int)p.Kit.Issued); Add(p.Kit.Spent);
                Add((int)p.Posting); Add((int)p.Errand); Add(p.ErrandStock); Add(p.ErrandAt); Add(p.Carry);
                if (p.Errand!=RunnerLeg.None) Add(p.ErrandOrder);
                if (p.Posting==PostDuty.None && p.Errand==RunnerLeg.None) return;
                SiteRef(p.Team.Company,p.PostedAt); SiteRef(p.Team.Company,p.ErrandTo);
            }
        }
    }
}
