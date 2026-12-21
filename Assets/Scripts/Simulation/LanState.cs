using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        // Read the decision stream without drawing the next number.
        internal uint DecisionState => luck;

        internal void ConstructionState(ref Skirmish.LanHash h)
        {
            h.Add(step); h.Add(attempts); h.Add(buildRetry); h.Add(nextExpansion);
            h.Add(retryConstruction); h.Add(failedBuilds);
            foreach (int due in fortifyAfter) h.Add(due);
            h.Add(failedPlots.Count);
            foreach (var plan in Blueprint.Catalog)
                if (failedPlots.TryGetValue(plan.Type,out var failed))
                {
                    h.Add((int)plan.Type); h.Exact(failed.at); h.Add(failed.until);
                }
        }
    }

    internal enum RadioEvent { Surrender, Site, Order, Mission, Local }

    internal sealed partial class Radio
    {
        // Sample queued snapshots in send order. Advance uses that order to
        // break ties. Never invoke a callback or read a newer observation.
        internal uint PendingFingerprint()
        {
            var h=Skirmish.LanHash.Start;
            h.Add(messages.Count);
            foreach (var entry in messages)
            {
                h.Add(entry.Due);
                h.Add(entry.Callback!=null);
                if (entry.Callback!=null)
                {
                    h.Add(entry.CallbackHash);
                    continue;
                }
                h.Add(entry.Contact!=null);
                if (entry.Contact!=null)
                {
                    h.Contact(entry.Contact.Value);
                    h.Add(entry.Team?.Id ?? -1);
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
                    h.Add(entry.Team.Id); h.Add(entry.Slot); h.Status(entry.Status);
                    continue;
                }
                ref readonly var call=ref entry.Packet;
                h.Add(call.Id); h.Add(call.Number); h.Add(call.At); h.Add(call.LeaderSlot);
                if (call.Riding>=0) h.Add(call.Riding);
                h.Order(call.Accepted); h.Add((int)call.Reply);
                h.Add(call.Safe); h.Add(call.Surrendered); h.Add(call.Working); h.Add(call.Paused);
                h.Add(call.OnMission); h.Add(call.MissionTarget); h.Add(call.MissionAim);
                h.Add(call.FieldStation); h.Add(call.AtPoint); h.Add(call.Destination);
                h.Add(Skirmish.LanHash.MemberReports(call.People));
            }
            return h.Value;
        }
    }

    internal sealed partial class Person
    {
        internal uint ReactionFingerprint(int tick)
        {
            var h=Skirmish.LanHash.Start;
            h.Add(pinned);
            if (SlowedUntil>tick) h.Add(SlowedUntil);
            if (Team.RiskField!=0 && Slot==0) { h.Add(Team.RiskOrder); h.Add(Team.RiskField); }
            // A passenger door stays closed through a pivot, even at zero speed.
            if (Team.Stats.Seats>0) h.Add(face);
            h.Add(Outlook); h.Add((int)Vigil);
            if (interruptedOrder==LastOrder)
            {
                h.Add(interruptedOrder); h.Add(settleOrder==LastOrder); h.Add(committedUntil);
                if (nextBreakRange>0)
                {
                    h.Add(nextBreakRange); h.Add(lastBreakDanger); h.Add(lastClearAdvance);
                }
            }
            if (tick<glanceUntil) h.Add(glanceUntil);
            if (relief>=0) { h.Add(relief); h.Add(reliefOrder); h.Add(changingSill); }
            if (Inside)
            {
                h.Add(nextResponse); h.Add(nextWatch);
                if (tick<sillUntil) h.Add(sillUntil);
                if (tick<shiftAfter) h.Add(shiftAfter);
                if (tick<warnedUntil) { h.Add(warnedUntil); h.Add(warning); }
                if (tick-LastImpact<=37) h.Add(LastImpact);
            }
            if (tick<alarmUntil)
            {
                h.Add(alarmUntil); h.Add(pressureUntil); h.Add(bearingUntil); h.Add(danger);
            }
            return h.Value;
        }

        // A drop-off can precede the first aid credit. Only active retries affect
        // the next assignment, even if nobody has pruned the list yet.
        internal uint AidFingerprint(int tick)
        {
            var h=Skirmish.LanHash.Start;
            h.Add(NeedsPickup);
            h.Add(needsInjuryRest);
            h.Add(resumeAfterAid);
            h.Add(patient?.Key ?? -1);
            if (patient!=null)
            {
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

    public sealed partial class Skirmish
    {
        // Compare at the same completed tick. StateHash uses exact float bits for local replays.
        // Keep the wire value independent of frame sampling, captions and route caches.
        internal uint LanFingerprint()
        {
            var h=LanHash.Start;
            h.Add(Ticks); h.Add((int)Result); h.Add((int)Map.Layout.Id); h.Add(Map.Routes.ImpactHash);
            h.Add((int)Rules.Mode); h.Add((int)Rules.Rival); h.Add(Rules.Minutes);
            h.Add(Rules.Supplies); h.Add(Rules.TownTarget); h.Add(Rules.Versus); h.Add((int)Rules.AlderFaction);
            h.Add(residentActive); h.Add(companyAI!=null);
            if (companyAI!=null)
            {
                h.Add(companyAI.DecisionState); h.Add((int)companyAI.Chosen);
                h.Add(companyAI.Phase); h.Add(companyAI.Secured); h.Add(companyAI.Mark);
            }
            h.Add(seed); h.Add(resident.DecisionState); h.Add((int)resident.Chosen);
            h.Add(resident.Phase); h.Add(resident.Secured); h.Add(resident.Mark);
            h.Add(LastCommandTick); h.Add(replacementKey);
            h.Add(Rules.TeamCount); h.Add(Rules.AiMask); h.Add(Winner);
            for (int i=0;i<sides.Length;i++)
            {
                var f=sides[i];
                h.Add((int)f.Faction); h.Add(radios[i].PendingFingerprint());
                if (i<2) continue;
                var ai=extraPlanners[i];
                h.Add(ai!=null);
                if (ai==null) continue;
                h.Add(ai.DecisionState); h.Add((int)ai.Chosen); h.Add(ai.Phase); h.Add(ai.Secured); h.Add(ai.Mark);
            }
            ObjectiveState(ref h);
            MineState(ref h);

            foreach (var f in sides)
            {
                h.Economy(f);
                Planner(f)?.ConstructionState(ref h);
                var desk=Desk(f.Side);
                h.Reports(desk);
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
                    h.Add(sight.LiveWitness?.Key ?? -1);
                    h.Add(sight.NextLook);
                }
            }

            h.Add(stockReports.Count);
            foreach (var report in stockReports)
            {
                h.Add(report.site.Side); h.Add(Of(report.site.Side).Sites.IndexOf(report.site));
                h.Add(report.stock); h.Add(report.at); h.Add(report.due);
            }
            h.Add(medbays.Count);
            foreach (var ward in medbays)
            {
                h.Add(ward.Site.Side); h.Add(Of(ward.Site.Side).Sites.IndexOf(ward.Site));
                h.Add(ward.Treating); h.Staff(ward.Request);
            }

            h.Add(crewCursor); h.Add(Map.Structures.Count);
            foreach (var b in Map.Structures)
            {
                h.Add(b.Id); h.Add(b.BuiltBy); h.Add(b.Side); h.Add(b.Inside); h.Add(b.Fortification);
                if (b.BuiltBy!=0) { h.Add(b.Center); h.Add(b.Yaw); }
                h.Add(b.Integrity); h.Add(b.PendingDamage); h.Add(b.BreakOrigin); h.Add(b.DoorFreeAt);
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
                if (b.CrewWork) { h.Add(b.LinkedEntrance); h.Add(b.Door); h.Add(b.DoorLift); }
                if (b.CanAdapt) h.Add(b.DoorRemains);
                if (!Crewed(b)) continue;
                // A HUD query can materialize the default crew record.
                crews.TryGetValue(b,out var crew);
                h.Add(crew?.Auto ?? true); h.Add(crew?.Team?.Id ?? -1);
                h.Add(crew?.Watch?.Count ?? 0);
                if (crew?.Watch!=null)
                    foreach (var request in crew.Watch) h.Staff(request);
            }
            h.Add(Map.Cuts.Count);
            foreach (var cut in Map.Cuts) { h.Exact(cut.a); h.Exact(cut.b); h.Add(cut.front); }
            h.Add(Map.Defences.Count);
            foreach (var line in Map.Defences)
            {
                h.Add((int)line.type); h.Add(line.side); h.Add(line.a); h.Add(line.b);
            }
            h.Add(Map.Smoke.Count);
            foreach (var cloud in Map.Smoke) { h.Add(cloud.Tick); h.Add(cloud.Side); h.Add(cloud.Origin); }

            // Only pending impacts can still change play. The view also retains
            // expired rounds and annotates them with what each observer saw.
            h.Add(travelling.Count);
            foreach (var flight in travelling)
            {
                var shot=flight.shot;
                h.Add(shot.Side); h.Add(shot.LandingTick); h.Add((int)shot.Weapon); h.Add(shot.Hit); h.Add(shot.BlastRound);
                h.Add((int)shot.Strike); h.Add(shot.ArmorDamage); h.Add(flight.head);
                h.Add(shot.Tick); h.Add(shot.Restart); h.Add(shot.Progress);
                h.Add(flight.aim); h.Add((int)flight.intended); h.Add(flight.time); h.Add(flight.range);
                h.Add(flight.window?.Id ?? -1);
                h.Add(shot.Muzzle); h.Add(shot.Impact); h.Add(flight.wall?.Id ?? -1);
                h.Add(shot.ImpactNormal); h.Add(shot.Bend); h.Add((int)shot.Material);
                h.Add(flight.shooter?.Key ?? -1); h.Add(flight.target.Key); h.Add(flight.recipient.Key);
            }
            h.Add(live.Count);
            foreach (var flight in live)
            {
                h.Add(flight.round.Side); h.Add(flight.round.Tick); h.Add(flight.round.Landing);
                h.Add(flight.building?.Id ?? -1);
            }
            h.Add(inbound.Count);
            foreach (var flight in inbound)
            {
                var round=shells[flight.index];
                h.Add(round.Side); h.Add(round.Tick); h.Add(round.Explosion); h.Add(round.Landing); h.Add(round.Adjusting);
                h.Add((int)round.Source); h.Add(round.Smoke);
                h.Add(flight.crew.Id); h.Add(flight.crew.Mission==flight.mission);
            }
            return h.Value;
        }

        void ObjectiveState(ref LanHash h)
        {
            HashTow(ref h);
            HashBridge(ref h);
            HashTemporary(ref h);
            HashPhone(ref h);
            HashEw(ref h);
            HashLight(ref h);
            HashSmoke(ref h);
            HashEquipment(ref h);
            HashSalvage(ref h);
            HashCraters(ref h);
            HashEngineering(ref h);
            HashCrew(ref h);
            HashCapture(ref h);
            HashRecon(ref h);
            HashSuppress(ref h);
            HashFire(ref h);
            h.Add((int)Rules.Mode);
            if (Rules.Mode==BattleMode.Conquest)
            {
                foreach (var force in sides) h.Add(force.OverrunAt);
                return;
            }
            if (Rules.Mode==BattleMode.Holdout)
            {
                h.Add(EvacuationRun); h.Add(EvacuationTruck); h.Add(Evacuated);
                h.Add(EvacuationLoad); h.Add(EvacuationDelivered);
                return;
            }
            if (Rules.Towns)
            {
                foreach (var force in sides) h.Add(Score(force.Side));
                foreach (var field in ground) h.Add(field.ClaimHash);
                foreach (var town in towns) h.Add(town.FriendlyGround);
            }
            else h.Add(AcrossGate);
            foreach (var town in towns)
                for (int i=0;i<Town.BlockCount;i++)
                {
                    var block=town.Block(i);
                    h.Add(block.Owner); h.Add(block.Claimant); h.Add(block.Claim); h.Add(block.Contested);
                    h.Add(block.Scoring); h.Add(block.VacantSeconds); h.Add(block.GraceUsed); h.Add(block.Abandoned);
                }
        }

        // FNV-style word mixing in a stack value. Round world coordinates to
        // 1/32 m and keep finer precision for fractional progress and health.
        internal struct LanHash
        {
            public uint Value;
            public static LanHash Start => new LanHash { Value=2166136261u };
            internal LanHash(RadioEvent kind)
            {
                this=Start;
                Add((int)kind);
            }
            public void Add(uint v) => Value=unchecked((Value^v)*16777619u);
            public void Add(int v) => Add(unchecked((uint)v));
            public void Add(bool v) => Add(v ? 1 : 0);
            public void Add(in Magazine feed)
            {
                Add(feed.Loaded); Add(feed.ReloadUntil); Add((int)feed.Mode); Add(feed.Fired);
            }
            public void FireControl(Person p)
            {
                Add(p.NextRound); Add(p.Burst); Add(p.FireUntil); Add(p.RevealUntil); Add(p.KneelingUntil); Add(p.LastSuppression); Add(p.SuppressiveBurst);
                Add(p.PersonalFeed); Add(p.PostBelt); Add(p.AimTicks);
            }
            public void Add(float v) => Add(Mathf.RoundToInt(v*1024));
            public void Add(Vector2 v) { Add(Mathf.RoundToInt(v.x*32)); Add(Mathf.RoundToInt(v.y*32)); }
            public void Add(Vector3 v) { Add(v.Ground()); Add(Mathf.RoundToInt(v.y*32)); }
            internal void Exact(Vector2 point)
            {
                Add(System.BitConverter.SingleToInt32Bits(point.x));
                Add(System.BitConverter.SingleToInt32Bits(point.y));
            }
            internal void Point(Vector2? v) { Add(v.HasValue); if (v.HasValue) Add(v.Value); }
            void SiteRef(Force f,Site site) => Add(site==null ? -1 : f.Sites.IndexOf(site));
            void JobRef(Force f,Assignment job) => Add(job==null ? -1 : f.Works.IndexOf(job));

            internal void SupplyRoute(Force f,SupplyRun run)
            {
                SiteRef(f,run.Source); SiteRef(f,run.Destination); SiteRef(f,run.Origin);
                // Routing compares the active pickup with the original pad.
                Exact(run.Base); Exact(run.Home);
            }

            public void Staff(StaffRequest request)
            {
                Add(request!=null);
                if (request==null) return;
                Add((int)request.Role); Add(request.Due); Add(request.Team?.Id ?? -1);
                Add(request.Training!=null); Add(request.Cancelled);
            }

            public void Economy(Force f)
            {
                Add(f.Side); Add(f.LastTicket); Add(f.Supplies); Add(f.Personnel); Add(f.Reserved); Add(f.Count); Add(f.Built);
                Add(f.Air.Ticket); Add(f.Air.End); Add(f.Air.ReadyAt); Add(f.Air.Station);
                Add((int)f.Air.Strike); Add(f.Air.Contact); Add(f.Air.Impact);
                foreach (int serial in f.Serials) Add(serial);
                Add(f.DeploymentBase); Add(f.HasRally);
                if (f.HasRally) Add(f.Rally);
                Add(f.Inbound.Fleet); Add(f.Inbound.Deliveries); Add(f.Inbound.UnloadLeft); Add((int)f.Inbound.State); Add(f.NextRecruits);

                Add(f.Queue.Count);
                foreach (var job in f.Queue)
                {
                    Add(job.Ticket); Add(job.Stats.OrderId); Add(job.Left); Add(job.Cost); Add(job.Staff); Add(job.Fleet);
                    Add(job.Waiting); Add(job.BlockedSince); Add(job.Gate); Add(job.Request!=null);
                    SiteRef(f,job.Source); SiteRef(f,job.Destination);
                }
                Add(f.Works.Count);
                foreach (var w in f.Works)
                {
                    Add(w.Ticket); Add((int)w.Type); Exact(w.Start); Exact(w.End); Add(System.BitConverter.SingleToInt32Bits(w.Yaw)); Add(w.Building?.Id ?? -1);
                    Add(w.Paid); Add(w.Staff); Add(w.Dug); Add(w.LastWorkTick);
                    Add(w.Sappers?.Id ?? -1); Add(w.LeadHand?.Key ?? -1); Add(w.SecondHand?.Key ?? -1); Add(w.Laid); Add(w.Length);
                    long work=System.BitConverter.DoubleToInt64Bits(w.Completed);
                    Add((uint)work); Add((uint)(work>>32));
                    Add(w.Contested); Add(w.StalledSince); Add(w.ResumeAt); Add(w.RetryAt); JobRef(f,w.AccessFor);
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
                    Add(site.Lost); Add(site.Claimant); Add(site.Capture); Add(site.ReportedTo); Add(site.PendingReports); Add(site.Ammo);
                    Add(site.Reported); Add(site.ReportedAt); Add(site.JamUntil); Add(site.NextReport);
                    Add((int)site.Priority); Add(site.Target); SiteRef(f,site.Parent);
                    Add(site.RunnerStores); Add(site.Courier?.Key ?? -1);
                    var run=site.Run;
                    Add(run!=null);
                    if (run==null) continue;
                    Add((int)run.State); Add(run.Position); Add(run.Facing); Add(run.Cargo); Add(run.Deliveries);
                    Add(run.Linked); Add(run.Idle); Add(run.Decided); Add(run.TurnedBack); Add(run.ReplacementRemaining);
                    SupplyRoute(f,run); Point(run.Bay); Add(run.HandlingLeft);
                    // The remembered obstruction and commitment change the next turn.
                    var detour=run.Detour;
                    Point(detour.center); Add(detour.ticks);
                    if (detour.ticks>0) Add(detour.start);
                }
            }

            internal void Contact(Sighting? value)
            {
                Add(value.HasValue);
                if (value is not Sighting report) return;
                Add(report.Key); Add(report.At); Add(report.Position); Add(report.Facing); Add(report.OrderId); Add(report.Post);
            }

            // The commander acts on the last delivered roll call even when
            // the live squad has since moved, stood up or been resupplied.
            internal static uint MemberReports(System.ReadOnlySpan<PersonReport> members)
            {
                var h=Start;
                h.Add(members.Length);
                foreach (ref readonly var report in members) h.Status(report);
                return h.Value;
            }

            internal void Status(in PersonReport report)
            {
                Add(report.Key); Add(report.At); Add((int)report.Condition); Add(report.Experience);
                if (report.Crew.Wounds!=0) Add((int)report.Crew.Wounds);
                Add(report.Recovered);
                if (report.Aboard) Add(true);
                Add((int)report.Duty); Add(report.CarePartner!=null); Add(report.Position);
                Add(report.Aperture); Add(report.WeaponRange);
                Add(report.Building); Add(report.Post); Add(report.EnRoute); Contact(report.Direct); Contact(report.Shared);
                Add((int)report.Stance); Add(report.Strain); Add(report.Pinned); Add(report.UnderFire);
                Add(report.Ammo); Add(report.Reserve);
                if (report.PostOrder>=0)
                {
                    Add(report.PostOrder); Add(report.TrenchPost); Add(report.AtTrench); Add(report.HeldUp);
                }
            }

            public void Reports(CommandPost desk)
            {
                Add(desk.Fatalities); Add(desk.ReviewPending); Add(desk.ReactionDue); Add(desk.Units.Count); Add(desk.PendingDroneReports.Count);
                // Fold entries independently so dictionary iteration order is immaterial.
                uint contacts=0, bases=0, sites=0;
                foreach (var pair in desk.Contacts)
                {
                    var entry=Start;
                    entry.Contact(pair.Value);
                    contacts=unchecked(contacts+entry.Value);
                }
                foreach (var pair in desk.KnownBases)
                {
                    var entry=Start;
                    entry.Add(pair.Key); entry.Add(pair.Value);
                    bases=unchecked(bases+entry.Value);
                }
                // Economy hashes the fixed site centres. The last report can still differ.
                foreach (var pair in desk.SiteUpdates)
                {
                    var entry=Start;
                    entry.Add(pair.Key); entry.Add(pair.Value.observed); entry.Add(pair.Value.taken);
                    sites=unchecked(sites+entry.Value);
                }
                Add(desk.Contacts.Count); Add(contacts); Add(desk.KnownBases.Count); Add(bases);
                Add(desk.OutpostRevision); Add(desk.SiteUpdates.Count); Add(sites);
            }

            internal void Order(in OrderDetails order)
            {
                Add(order.Kind.HasValue ? (int)order.Kind.Value : -1); Add((int)order.Purpose);
                Add(order.OrderedAt); Add(order.Building ?? -1); Posts(order.TrenchPosts);
            }

            void Posts(Vector2[] posts)
            {
                Add(posts?.Length ?? -1);
                if (posts!=null) foreach (var point in posts) Add(point);
            }

            public void Drone(Section s,Group g)
            {
                Add((int)g.FlightState); Add(g.DroneLaunch); Add(s.Flight); Add(s.DronePoint); Add((int)s.DroneTask);
                if (s.DroneTask is Patrol.Orbit or Patrol.Hover || g.FlightState==DroneState.Diving) Add(s.PatrolCenter);
                if (g.FlightState is DroneState.Diving or DroneState.Refitting)
                { Add(s.DroneTarget); Add(s.DroneUntil); }
            }

            public void Unit(Force f,Section s,Group g)
            {
                Add(s.Id); Add(s.Stats.OrderId); Add(s.Party); Add(s.Wiped); Add(s.Safe); Add(s.Isolated);
                Add(s.Surrendered); Add(s.BreakingSince); Add(s.EntryLostUntil); Add(s.Reserve); Add(s.TransferUntil);
                Add(g.Issued); Add(g.Acknowledged); Add(g.ReportedAt); Add(g.Position); Add(g.Destination);
                Add(g.Garrison); Add(g.Present); Add(g.Dead); Add(g.Busy); Add(g.EnRoute); Add((int)g.Reply);
                Add(g.OnMission); Add(g.MissionTarget); Add(g.MissionAim);
                if (s.Riding!=null || g.Riding!=null || g.Boarding!=null)
                {
                    Add(s.Riding?.Id ?? -1); Add(g.Riding?.Id ?? -1); Add(g.Boarding?.Id ?? -1);
                }
                Add(g.Contact); Add(g.UnderFire); Add(g.PinnedDown); Add(g.LastFireReport);
                Order(g.Details); Order(s.Accepted);
                JobRef(f,g.PendingWork); JobRef(f,s.Work);
                if (s.AwaitingOrder(g) && g.PendingMove is { } move)
                {
                    Add(true); Add(move.run); Add(move.heading);
                }
                else Add(false);
                Add(s.LastOrder); Add(s.LastReceived); Add(s.NextReport); Add(s.FreeChannel); Add(s.Radio);
                Add(s.Destination); Add(s.Heading); Add(s.ArrivalOrder); Add(s.MarchOrder); Add(s.RunOrder); Add(s.TrenchOrder);
                Add(s.OrderedStance.HasValue ? (int)s.OrderedStance.Value : -1); Add(s.SuppressionOrdered); Add(s.Stealth);
                Add(s.HoldFire); Contact(s.ForcedTarget);
                Add(s.Overwatch); Add(s.Bound); Add(s.NextBound); Add(s.NextAreaEvent); Add(s.Spacing); Add(s.Garrison?.Id ?? -1);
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
                Add(MemberReports(g.Reports));
                Point(s.ExitRally); SiteRef(f,s.ExitPost); SiteRef(f,s.Replacement.Base);
                if (s.Replacement.Base!=null)
                {
                    Add(s.Replacement.Key); Add(s.Replacement.Order); Add(s.ReplacementDue);
                }
                if (s.Role==Role.Drone) Drone(s,g);
                if (s.Role==Role.Hauler)
                {
                    var line=s.Supply;
                    Add(g.SupplyTicket); Add(line!=null);
                    if (line==null) return;
                    SiteRef(f,line.Source); SiteRef(f,line.Destination); Add(line.Target?.Id ?? -1);
                    Add((int)line.Stage); Add(line.Delivered); Add(line.Loading); Add(line.RetryAt); Point(line.Bay);
                    // A different wait at the same stop can release the reserved bay.
                    Add((int)line.Wait);
                    SiteRef(f,line.WaitSite); Add(line.WaitGroup?.Id ?? -1); Add(line.ClearAt); Point(line.Anchor);
                }
                if (!Profile.Indirect(s.Role)) return;
                Add(s.PackUntil); Add(s.VolleySpent); Add(s.VolleyReset); Add(s.MountFacing);
                Add(s.LaidAt); Add(s.Baseplate); Add(s.Lay); Add(s.NextMortar); Add(s.MissionOrder); Add(s.ResumeOnMission);
                Add(s.OrderedPoint); Point(s.PendingAssignment);
                var mission=s.Mission;
                Add(mission!=null);
                if (mission==null) return;
                Add(mission.Target); Add(mission.Offset); Add(mission.Effect); Add(mission.Ordered); Add(mission.Smoke); Add(mission.Serial);
                Add(mission.Rounds); Add(mission.Adjusted); Add(mission.Lost); Add(mission.Spotting);
            }

            public void Member(Person p,int tick)
            {
                Add(p.Key); Add(p.Team.Side); Add(p.Team.Id); Add(p.Slot); Add(p.LastOrder);
                Add(p.Position); Add(p.Facing); Add(p.Velocity); Add(p.Goal); Add(p.Destination);
                if (!p.Team.Stats.Human) Add(p.Backing);
                Add(p.StepsLeft); Add(p.FollowingTrench); Add(p.Stalled); Add(p.MarchGoal);
                Add(p.Building?.Id ?? -1); Add(p.Inside); Add(p.Post);
                Add((int)p.Health); Add((int)p.Duty); Add((int)p.Stance); Add(p.Injuries); Add(p.Bleeding);
                Add(p.Strain); Add(p.Fatigue); Add(p.Aid); Add(p.Experience); Add(p.NextFieldExperience); Add(p.RestUntil); Add(p.Recovered);
                Add(p.Helper?.Key ?? -1); Add(p.ReturningPatient); Add(p.Dragging); Add(p.Scrapped); Add(p.DamageTick);
                Add(p.ReactionFingerprint(tick));
                Add(p.AidFingerprint(tick));
                if (p.ReturnTo is { } care)
                {
                    SiteRef(p.Team.Company,care.Site);
                    Add(care.Point);
                }
                Add(p.Target?.Key ?? -1); Add(p.LookUntil); Add(p.LookFacing); Add(p.TurretFacing);
                Add(p.ThreatenedKey); Add(p.ThreatUntil); Add(p.PendingArmorDamage);
                Contact(p.Seen); Contact(p.Heard);
                Add(p.NextCheck); Add(p.NextBroadcast); Add(p.Sheltered); Add(p.InTrench); Add(p.Ducked); Add(p.Exposed); Add(p.GrenadeCoverUntil);
                Add(p.MortarFireUntil); Add(p.ThrowUntil); Add(p.DiveUntil); Add(p.NextThrow);
                FireControl(p);
                if (tick<p.DiveUntil) Add(p.DiveGoal);
                Add(p.Ammo); Add(p.BlastAmmo); Add(p.Grenades); Add((int)p.Kit.Issued); Add(p.Kit.Spent);
                Add((int)p.Posting); Add((int)p.Errand); Add(p.ErrandStock); Add(p.ErrandAt); Add(p.Carry);
                if (p.Errand!=RunnerLeg.None) Add(p.ErrandOrder);
                if (p.Posting==PostDuty.None && p.Errand==RunnerLeg.None) return;
                SiteRef(p.Team.Company,p.PostedAt); SiteRef(p.Team.Company,p.ErrandTo);
            }
        }
    }
}
