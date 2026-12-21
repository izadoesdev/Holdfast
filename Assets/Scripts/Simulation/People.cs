using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The presentation of a fatal injury is stable across view changes.
    public enum LostLimb : byte { None, LeftArm, RightArm, LeftLeg, RightLeg }

    // Load and Special are the independent shape channels on both skins.
    // An empty flask stays on the hip. A used dressing or smoke leaves it.
    internal enum FieldLoad : byte { Full, NoPack, NoBelt, NoVest }
    internal enum Special : byte { None, Smoke, Dressing, Thermos, MapCase, Rope }

    internal readonly struct PersonalKit
    {
        internal const int CrewPackGroups=3;
        internal readonly byte? CrewPackGroup;
        public readonly FieldLoad Load;
        public readonly Special Issued;
        public readonly bool Spent;
        public Special Carried => Spent && Issued!=Special.Thermos ? Special.None : Issued;

        internal PersonalKit(FieldLoad load,Special issued,bool spent=false,byte? crewPackGroup=null)
        {
            CrewPackGroup=crewPackGroup;
            Load=load;
            Issued=issued;
            Spent=spent;
        }

        internal PersonalKit AfterUse() => new(Load,Issued,true,CrewPackGroup);

        internal static uint MixKey(uint key)
        {
            uint bits=unchecked(key+0x9e3779b9u);
            bits=unchecked((bits^(bits>>16))*0x7feb352du);
            bits=unchecked((bits^(bits>>15))*0x846ca68bu);
            return bits^(bits>>16);
        }

        internal static PersonalKit Issue(Role role,int key,int slot,int count)
        {
            if (!Profile.Roster[(int)role].Human) return default;
            // Keep role equipment such as the medic's bag with its wearer.
            uint choice=MixKey(unchecked((uint)key^0xc2b2ae35u))%100;
            var load=choice switch
            {
                <3 => FieldLoad.NoVest,
                <9 => FieldLoad.NoBelt,
                <24 when role is Role.Line or Role.Guard or Role.Sniper => FieldLoad.NoPack,
                _ => FieldLoad.Full
            };
            // Consecutive recruit keys share a rotation. Spread the extras
            // across a fresh squad, including one smoke carrier. Replacements
            // draw from their new identity without reshuffling survivors.
            uint draw=MixKey(unchecked((uint)(key-slot)+0xa511e9b3u));
            int index=(slot+(int)(draw%(uint)count))%count;
            var item=index switch
            {
                0 => Special.Smoke,
                5 => Special.None,
                _ => (Special)((int)Special.Dressing+((index-1+(int)(draw>>16))%4))
            };
            // Only this crew has a distinct pack silhouette for each roster slot.
            byte? group=role==Role.Mortar ? (byte)(slot%CrewPackGroups) : null;
            return new PersonalKit(load,item,crewPackGroup:group);
        }
    }

    internal sealed partial class Person
    {
        public readonly string Name, ReportName;
        public readonly int Key;
        public readonly int Slot;
        internal readonly Role MemberRole;
        public readonly Disposition Temper;
        internal PersonalKit Kit { get; private set; }
        public int Experience, Injuries;
        public Person Helper { get; private set; }
        public readonly Section Team;
        public Vector2 Position, Facing, Goal;
        // Looks are much more frequent than roll calls. Only freeze the look
        // that actually goes on the radio, once until the next observation.
        Sighting? seen;
        Sighting.Snapshot directReport;
        public Sighting? Seen
        {
            get => seen;
            set { seen=value; directReport=null; }
        }
        internal Sighting.Snapshot DirectReport =>
            seen.HasValue ? directReport ??= new Sighting.Snapshot(seen.Value) : null;
        internal Sighting.Snapshot SharedReport { get; private set; }
        public Sighting? Heard
        {
            get => SharedReport?.Value;
            set => SharedReport=value.HasValue ? new Sighting.Snapshot(value.Value) : null;
        }
        public Condition Health;
        // Presentation only. A timed transition without a push is not a direct hit.
        internal int InjuryTick = -1;
        internal bool HeadImpact, InjuryIndoors;
        public LostLimb LimbLoss { get; private set; }
        internal Vector2 ImpactDirection;
        internal BlastImpulse Blast;

        void SetInjuryCue(int tick = -1, Vector2 direction = default, bool head = false)
        {
            InjuryTick = tick;
            HeadImpact = head;
            InjuryIndoors = tick>=0 && Inside;
            LimbLoss = LostLimb.None;
            ImpactDirection = direction.normalized;
            Blast = default;
        }
        public Duty Duty;
        public float Fatigue, Aid;
        float strain;
        bool pinned;
        public float Strain
        {
            get => strain;
            set
            {
                // A short lull between rounds shouldn't stand a pinned soldier back up.
                strain=value;
                pinned=value>=(pinned ? .6f : .7f);
            }
        }
        public bool Pinned => pinned && Mobile;
        public bool Sheltered;
        internal bool InTrench;
        public int RestUntil, NextBroadcast, NextCheck, LastOrder;
        internal bool Aboard => Team.Riding!=null && Health!=Condition.Dead;
        public bool Mobile => Health != Condition.Unable && Health != Condition.Dead && !Team.Safe && Team.Riding==null;
        internal bool BreakingContact => Team.Accepted.Purpose==MovePurpose.Withdraw && Walking && OrderedRun;
        internal bool CanSetPosture => Mobile && !BreakingContact && !Inside && !pinned && patient==null && Helper==null &&
            Duty is Duty.Waiting or Duty.Moving or Duty.Returning or Duty.Holding;
        public bool Walking => cursor < steps.Count;
        internal bool OnBreak(int tick) => Team.Smoker==this && Mobile && Health==Condition.Fit &&
            Stance==Stance.Stand && tick-Team.SmokeStart<Section.SmokeDuration && QuietAt(tick);
        bool Undisturbed(int tick) => !Inside && Building==null && Target==null &&
            !Stalled && !Pinned && !Team.Overwatch && Team.Work==null && tick>=Team.TransferUntil &&
            Helper==null && patient==null &&
            !UnderFire(tick) && !HasNews(tick) && tick>=DiveUntil && tick>=ThrowUntil &&
            tick>=FireUntil && tick>=LookUntil;
        internal bool QuietAt(int tick) => Duty==Duty.Waiting && !Walking &&
            Velocity.sqrMagnitude<.01f && Undisturbed(tick);
        internal bool FreeToWatch(int tick) => Mobile && !InTrench && !Sheltered &&
            Stance!=Stance.Prone && !Ducked && Team.Smoker!=this &&
            (Walking ? Duty==Duty.Moving && OnMarch && !Delayed && Undisturbed(tick) : QuietAt(tick));
        internal int AidDeadline => Mathf.Max(440,950-120*Injuries+Key%80);
        // Where the current route ends, and how many waypoints are left on it.
        internal Vector2 Destination => destination;
        internal int StepsLeft => steps.Count-cursor;
        public bool HasNews(int tick) => (seen.HasValue || SharedReport!=null) &&
            Sighting.Recent(seen?.At ?? -1,SharedReport?.Value.At ?? -1,tick);
        Sighting? RecentReport(int tick) => !HasNews(tick) ? null :
            SharedReport!=null && (!seen.HasValue || SharedReport.Value.At>seen.Value.At) ? SharedReport.Value : seen;

        readonly List<Vector2> steps = new List<Vector2>();
        int cursor, plannedAt;
        // Orders can change while the map is processing an earlier request.
        int pendingOrder, footRequest;
        bool pendingFoot, startingOrder;
        Vector2 footStart, footEnd;
        Duty footDuty;
        bool yardTail;
        Vector2 destination;
        Person patient;
        internal Person Passenger => Duty==Duty.Carrying ? patient : null;
        // A roll call can name the other person once they make contact.
        // An assigned or approaching helper is not a recorded intervention.
        internal bool Helping => Duty==Duty.Carrying || Duty==Duty.Assisting && tending;
        internal string CarePartner => Helping ? patient?.Name : Helper?.Helping==true ? Helper.Name : null;
        public bool Recovered { get; private set; }
        internal (Site Site,Vector2 Point)? ReturnTo { get; private set; }
        public bool ReturningPatient => ReturnTo.HasValue;
        List<(Person Patient,int Injuries,int Retry)> deferredAid;
        int aidProgressAt, settledInjury=-1;
        bool NeedsPickup => Health==Condition.Unable && settledInjury!=Injuries;
        float aidDistance;
        bool tending, resumeAfterAid, needsInjuryRest;
        int interruptedOrder = -1, settleOrder = -1, committedUntil;
        int exposedSince=-1;
        int lastClearAdvance;
        Vector2 lastBreakDanger;
        float nextBreakRange;

        float Composure => (Temper switch
        {
            Disposition.Careful => .32f,
            Disposition.Kind => .39f,
            Disposition.Resolute => .54f,
            Disposition.Impulsive => .49f,
            _ => .44f
        }) + .0015f*Mathf.Min(Experience,60);

        float RestThreshold => Composure - .12f*Fatigue - (Health == Condition.Injured ? .14f : 0);
        internal bool Shaken => Health is Condition.Injured or Condition.Exhausted || Strain>=RestThreshold;
        internal bool InCare => patient!=null || Helper!=null || Duty==Duty.Evacuated;

        public Person(string name, Section team, Vector2 at, int key, int slot)
        {
            Name = name;
            Team = team;
            ReportName = team.Stats.Human ? $"{team.Call} · {name}" : team.Call;
            Key = key;
            PersonalPace = .81f + .059f*((key*11)%7);
            Slot = slot;
            var member=team.Stats.Member(slot);
            MemberRole=member.Family;
            Ammo=member.PersonalStores;
            BlastAmmo=member.BlastCapacity;
            Kit=PersonalKit.Issue(MemberRole,key,slot,team.People.Length);
            Temper = (Disposition)((key*3 + Mathf.Max(0,team.Id))%5);
            Experience = slot == 0 ? 38 + key%19 : 4+key*11%25;
            Previous = Position = Goal = destination = at;
            Facing = MusterFacing(team.Stats,team.Id,key);
            NextCheck = key%6;
            if (team.Stats!=Profile.Runner && team.Role is Role.Line or Role.Guard) Grenades=2;
            NextThrow = 34 + key*17%73;
        }

        void Spend(int tick)
        {
            Kit=Kit.AfterUse();
            Team.NextReport=Mathf.Min(Team.NextReport,tick+1);
        }

        // Local initiative on a move or a rescue. A stationary observer
        // keeps the smoke in their pocket, even when under pressure.
        void SmokeCover(Battlefield map,int tick)
        {
            if (!UnderFire(tick) || Sheltered || Inside || Building!=null || Team.Isolated ||
                Team.Work!=null || Team.Garrison!=null || tick<DiveUntil || tick<ThrowUntil || tick<FireUntil) return;
            bool helping=Duty==Duty.Assisting && patient is { Health: Condition.Injured or Condition.Unable };
            bool travelling=Walking && Duty is Duty.Moving or Duty.Returning &&
                (BreakingContact || Health==Condition.Injured || Strain>=.6f);
            if (!helping && !travelling) return;
            foreach (var cloud in map.Smoke)
                if ((cloud.Center(tick).Ground()-Position).sqrMagnitude<36) return;
            Spend(tick);
            map.AddSmoke(Position.World(map.PhysicalHeight(Position)),tick,Team.Side);
        }

        public bool Accept(Battlefield map, Vector2 at, int number)
        {
            if (number < LastOrder) return false;
            if (number==LastOrder && at==Goal && (Duty==Duty.SeekingShelter || Duty==Duty.Resting)) return true;
            if (number > LastOrder)
            {
                if (!Team.Stats.Human) face=Vector2.zero;
                retries = nextRegroup = catchUpUntil = 0;
                exposedSince=-1;
                nextBreakRange=0;
                committedUntil=nextCover=0;
                steadyTicks=pauseUntil=moveUntil=fallBackAt=0;
                if (Team.Stats.Human) FireUntil=0;
                regrouped = false;
                if (patient!=null)
                {
                    // Finish a carry or hands-on treatment before a march.
                    // A halt, reassignment or recall on approach still releases.
                    bool finish=tending && Team.MarchOrder==number ||
                        Duty==Duty.Carrying && (at-Position).sqrMagnitude>=.02f;
                    if (!finish || Team.Work!=null) Release();
                    else if (pendingFoot) pendingOrder=number;
                }
                if (Health==Condition.Injured && Helper?.Duty==Duty.Assisting &&
                    (at-Position).sqrMagnitude>16 && !InAidReach(map,Helper.Position,Position)) Helper.Release();
            }
            LastOrder = number;
            Goal = at;
            if (Relocate(at)) return true;
            if (!Mobile || patient!=null) return true;
            // Changing or cancelling the destination doesn't end treatment or recovery.
            if (Helper!=null && (Duty==Duty.Resting || Helper.tending) ||
                Duty==Duty.Resting && needsInjuryRest && (TrenchDuty || HoldHere))
            {
                StopAidRoute();
                Duty=Duty.Resting;
                if (Team.MarchOrder==number) interruptedOrder=number;
                return true;
            }
            if (Health == Condition.Exhausted && (Duty == Duty.Resting || Duty == Duty.SeekingShelter) &&
                Team.Party < 0 && (alarmUntil == 0 || Vector2.Dot(Goal-Position,danger-Position) >= 0)) return true;
            bool accepted=Route(map, Goal, Team.Party >= 0 ? Duty.Returning : Duty.Moving);
            startingOrder=pendingFoot;
            return accepted;
        }

        internal void EndApproach(Battlefield map)
        {
            // A trip may end between the leader's acceptance and local delivery.
            LastOrder=Team.LastOrder;
            if (Inside)
            {
                // Finish leaving the old building without starting the next leg.
                after=null;
                if (exiting) Goal=Building.Door;
                return;
            }
            if (Walking && Duty==Duty.Moving && Team.Stats.Travel==Travel.Wheel)
            {
                Accept(map,BrakePoint(map.Routes),LastOrder);
                return;
            }
            StopApproach();
        }

        internal void StandDown(int tick)
        {
            StopApproach(retiring:true);
            DropContact(tick);
            Seen=Heard=null;
        }

        void StopApproach(bool retiring=false)
        {
            Abandon();
            Goal=Position;
            if (!retiring && (patient!=null || !Mobile || Duty is Duty.Resting or Duty.SeekingShelter)) return;
            steps.Clear();
            pendingFoot=startingOrder=Short=Stalled=false;
            destination=Position;
            Velocity=Vector2.zero;
            if (Mobile) Duty=Duty.Waiting;
        }

        static bool RescueLeg(Duty duty) => duty is Duty.Assisting or Duty.Carrying;

        internal bool Sapping => Team.Work is Assignment job && (job.LeadHand==this || job.SecondHand==this);

        bool ExactFootStop(Vector2 point,Duty next) =>
            RescueLeg(next) || next==Duty.Moving && point==Goal && (OwnPost || Sapping);

        void BlockedFootStop(Vector2 point,Duty next)
        {
            steps.Clear();
            // A rescuer can release the claim or treat here. A posted walker waits and retries.
            if (RescueLeg(next)) { Short=true; return; }
            destination=point;
            heldDuty=next;
            Duty=Duty.Waiting;
            Stalled=true;
        }

        bool Route(Battlefield map, Vector2 point, Duty next, bool replanning=false,List<Vector2> refugePath=null)
        {
            if (pendingFoot && pendingOrder==LastOrder && footDuty==next && point==destination && Walking)
                return true;
            bool rescue=RescueLeg(next);
            bool restart=rescue && next==Duty && Walking && (point==destination || next==Duty.Carrying);
            bool protectedRescue=restart && trenchRoute;
            // A changed route can be much longer. A congestion retry alone
            // must not restart the progress deadline.
            if (restart && !replanning) aidDistance=float.PositiveInfinity;
            resumeAfterAid=false;
            reversePoint=null;
            cursor = 0;
            laneTick=0;
            tailCursor = -1;
            pendingFoot=false;
            startingOrder=false;
            // A jammed walker's replacement route doesn't count as progress.
            if (!replanning) { stall = 0; bestGap = float.MaxValue; }
            destination = point;
            // Replanning a fallback leg does not make it the ordered station.
            Short = next==Duty.Moving && point!=Goal && OnMarch;
            Stalled = false;
            var mode = Team.Stats.Travel;
            plannedAt = map.Routes.RevisionOf(mode);
            bool arrived=rescue ? Position.Equals(point) : (Position-point).sqrMagnitude<.02f;
            if (arrived && (!ExactFootStop(point,next) || map.Routes.Free(point,mode)))
            {
                steps.Clear();
                Duty = next;
                return true;
            }
            if (mode==Travel.Foot)
            {
                if (UseTrenchRoute(map,point,next)) return !Short;
                // A closed bend must stop a protected rescue before it leaves cover.
                if (protectedRescue)
                {
                    steps.Clear();
                    Short=true;
                    return false;
                }
                if (refugePath!=null)
                {
                    // Refuge already searched this detour to measure its length.
                    steps.Clear();
                    steps.AddRange(refugePath);
                    Duty=next;
                    return true;
                }
                if (!replanning && Borrow(map.Routes,point,next))
                {
                    Duty=next;
                    return true;
                }
                return FootRoute(map,point,next);
            }
            if (Team.Supply is { BaySite:Site site, Bay:Vector2 bay } && bay==point)
            {
                // A failed approach must let the dispatcher retry another bay.
                steps.Clear();
                Duty=next;
                return SupplyRun.BayRoute(map.Routes,Position,site,bay,steps);
            }
            if (!map.Routes.Plan(Position,point,mode,steps))
            {
                if (next==Duty.SeekingShelter)
                {
                    steps.Clear();
                    Duty=Duty.Resting;
                    return false;
                }
                // Beyond water, wire or tank traps: go as near as the ground allows
                // and say so, rather than refusing or walking in circles.
                if (!map.Routes.NearestReachable(Position,point,mode,out var near) || !map.Routes.Plan(Position,near,mode,steps))
                {
                    steps.Clear();
                    Duty = Duty.Waiting;
                    if (next==Duty.Moving && OnMarch) Short=true;
                    return false;
                }
                Short |= (near-point).sqrMagnitude > 6.25f;
                destination = near;
            }
            Duty = next;
            return true;
        }

        bool FootRoute(Battlefield map,Vector2 point,Duty next)
        {
            var nav=map.Routes;
            // A post can close during radio delivery, before the walker reaches the cut.
            bool exact=ExactFootStop(point,next);
            if (exact) footEnd=point;
            else if (!nav.Nearest(Position,Travel.Foot,out var start) ||
                !nav.Nearest(point,Travel.Foot,out footEnd) || !nav.Reachable(start,footEnd,Travel.Foot))
            {
                if (next==Duty.SeekingShelter || !nav.NearestReachable(Position,point,Travel.Foot,out footEnd))
                {
                    steps.Clear();
                    Duty=next==Duty.SeekingShelter ? Duty.Resting : Duty.Waiting;
                    Short|=next==Duty.Moving && OnMarch;
                    return false;
                }
                Short|=(footEnd-point).sqrMagnitude>6.25f;
                destination=footEnd;
            }
            Duty=next;
            footStart=Position;
            yardTail=false;
            if (next==Duty.Moving && YardTail(map,footEnd,out var entry))
            {
                yardTail=true;
                footEnd=entry;
            }
            bool? found=nav.PlanFoot(footStart,footEnd,steps,false);
            if (found==false && exact)
            {
                BlockedFootStop(point,next);
                return !Short;
            }
            if (found==true && yardTail) steps.AddRange(bypass);
            if (found.HasValue) return found.Value;
            // Walking stays true for work, aid and garrison arrival checks.
            steps.Clear();
            steps.Add(Position);
            pendingOrder=LastOrder;
            pendingFoot=true;
            footDuty=next;
            nav.Enqueue(this,++footRequest,map);
            face=(footEnd-Position).normalized;
            Velocity=Vector2.zero;
            return true;
        }

        // A pending search owns one placeholder. Rest, aid or a new order
        // can cancel it before either the first stride or queue completion.
        bool AwaitingFootRoute()
        {
            if (!pendingFoot) return false;
            if (cursor==0 && steps.Count==1)
            {
                if (Mobile && pendingOrder==LastOrder && Duty==footDuty) return true;
                steps.Clear();
            }
            pendingFoot=false;
            return false;
        }

        internal bool ResumeFoot(Battlefield map,int request,int tick)
        {
            if (request!=footRequest || !AwaitingFootRoute()) return true;
            var nav=map.Routes;
            pendingFoot=false;
            steps.Clear();
            // The queue drains before AidStep can notice a newly blocked entrance.
            if (Passenger is { } carried && InAidReach(map,Position,carried.Position) && RedirectCare(map,tick)) return true;
            // The leader may have finished while this follower was queued.
            int revision=nav.RevisionOf(Travel.Foot);
            if (plannedAt==revision && Borrow(nav,destination,Duty)) return true;
            bool resume=plannedAt==revision &&
                (Position==footStart || nav.OpenSegment(Position,footStart,Travel.Foot));
            if (!resume)
            {
                footStart=Position;
                footEnd=destination;
                yardTail=false;
                plannedAt=revision;
            }
            bool? found=nav.PlanFoot(footStart,footEnd,steps,true,resume);
            if (!found.HasValue)
            {
                pendingFoot=true;
                steps.Add(Position);
                return false;
            }
            if (!found.Value)
            {
                if (patient!=null && RescueLeg(Duty))
                {
                    FailedRescueLeg(map,tick);
                    return true;
                }
                heldDuty=Duty;
                stalledAt=tick;
                Stalled=true;
                Duty=Duty.Waiting;
            }
            else
            {
                if (Position!=footStart && !nav.OpenSegment(Position,steps[0],Travel.Foot))
                    steps.Insert(0,footStart);
                if (yardTail) steps.AddRange(bypass);
            }
            return true;
        }

        // A station behind a main yard's blocked footprint can make the
        // cross-map search fan out over thousands of near-equal cells. Solve
        // that last turn locally and use the coarse guide for the long leg.
        bool YardTail(Battlefield map,Vector2 point,out Vector2 entry)
        {
            entry=default;
            var home=map.Layout.home;
            if ((point-home).sqrMagnitude>144) home=map.Size.Mirror(home);
            if ((point-home).sqrMagnitude>144 || (Position-home).sqrMagnitude<80*80) return false;
            var nav=map.Routes;
            const Travel foot=Travel.Foot;
            if (!nav.Nearest(home+(Position-home).normalized*11,foot,out entry,4) ||
                nav.OpenSegment(entry,point,foot) || !nav.Reachable(entry,point,foot) || !nav.Reachable(Position,entry,foot)) return false;
            bypass ??= new(12);
            if (!nav.TryFootDetour(entry,point,bypass)) return false;
            float length=0;
            var from=entry;
            foreach (var leg in bypass) { length+=Vector2.Distance(from,leg); from=leg; }
            return length<=38;
        }

        // Share difficult legs, not the guide's final parking spot.
        bool Borrow(Routes nav,Vector2 point,Duty next)
        {
            if (next==Duty.SeekingShelter || Team.Stats.Travel!=Travel.Foot || (Team.People[0]==this && Mobile)) return false;
            var guide = Team.Leader;
            bool exact=ExactFootStop(point,next);
            if (!nav.Free(Position,Travel.Foot) || exact && !nav.Free(point,Travel.Foot)) return false;
            bool marching=OnMarch;
            Vector2? blockedEnd=null;
            if (BorrowFrom(nav,point,guide,exact,marching,ref blockedEnd)) return true;
            if (marching)
                foreach (var peer in Team.People)
                    if (peer!=guide && peer!=this && peer.OnMarch &&
                        BorrowFrom(nav,point,peer,exact,true,ref blockedEnd)) return true;
            return false;
        }

        bool BorrowFrom(Routes nav,Vector2 point,Person guide,bool exact,bool marching,ref Vector2? blockedEnd)
        {
            if (guide == this || guide.LastOrder != LastOrder || guide.pendingFoot || !guide.Walking ||
                guide.plannedAt!=nav.RevisionOf(Travel.Foot) ||
                (point-guide.destination).sqrMagnitude > 15*15) return false;
            var end=point;
            if (!exact && !nav.Nearest(point,Travel.Foot,out end,point==guide.destination ? 12 : 3)) return false;
            // Different guides can resolve the same stop. Test that straight lane only once.
            if (marching && (!blockedEnd.HasValue || !blockedEnd.Value.Equals(end)))
            {
                if (nav.Cruise(Position,end,Travel.Foot))
                {
                    steps.Clear();
                    steps.Add(end);
                    return true;
                }
                blockedEnd=end;
            }
            var path = guide.steps;
            int entry = -1, exit = -1;
            for (int i = Mathf.Min(path.Count-1,guide.cursor+3); i >= guide.cursor && entry < 0; --i)
                if (nav.OpenSegment(Position,path[i],Travel.Foot)) entry = i;
            // Around a tight corner followers can see the guide but not
            // its next bend. Use that short connector rather than launching
            // another cross-valley search for each radio recipient.
            bool joinGuide=entry<0 && marching && guide.plannedAt==plannedAt &&
                (guide.Position-Position).sqrMagnitude<12*12 &&
                nav.OpenSegment(Position,guide.Position,Travel.Foot) &&
                nav.OpenSegment(guide.Position,path[guide.cursor],Travel.Foot);
            if (joinGuide) entry=guide.cursor;
            for (int k=0; entry>=0 && entry+k<path.Count && exit<0; ++k)
            {
                int i=marching ? entry+k : path.Count-1-k;
                if (nav.OpenSegment(path[i],end,Travel.Foot)) exit = i;
            }
            if (exit < 0) return false;
            // A short move can have two good ways round a wall. Keep a
            // shared route across the map, but let the other wing search
            // locally if borrowing this bend pulls it across the formation.
            if (marching && (end-Position).sqrMagnitude<24*24 && guide.RouteLeft<32)
                for (int i=entry;i<=exit;i++)
                    if (Battlefield.DistanceToLine(path[i],Position,end)>3) return false;
            steps.Clear();
            int capacity = exit-entry+(joinGuide?3:2);
            if (steps.Capacity < capacity) steps.Capacity = Mathf.Max(capacity,Mathf.Max(4,steps.Capacity*2));
            if (joinGuide) steps.Add(guide.Position);
            for (int i = entry; i <= exit; ++i) steps.Add(path[i]);
            var last=steps[steps.Count-1];
            if (exact ? !last.Equals(end) : (last-end).sqrMagnitude>.0001f) steps.Add(end);
            return true;
        }

        public void See(Sighting report)
        {
            if (Profile.Armored(report.Shape)) NoteArmor(report.Position,report.At);
            Seen = report;
            if (!Team.Stats.Human && Team.ArrivalOrder==LastOrder) return;
            face = Vector2.zero;
            if (!Team.Stats.Human || Walking) return;
            var direction=report.Position-Position;
            if (direction.sqrMagnitude>.001f) face=direction.normalized;
        }

        public void Hear(Sighting report) => Hear(new Sighting.Snapshot(report));

        internal void Hear(Sighting.Snapshot broadcast)
        {
            var report=broadcast.Value;
            if (Profile.Armored(report.Shape)) NoteArmor(report.Position,report.At);
            if (SharedReport==null || SharedReport.Value.At < report.At) SharedReport=broadcast;
        }

        internal bool HasTeamOrder => LastOrder==Team.LastOrder;
        // A trench order without a free post stops this member at delivery, just like Hold.
        bool HoldHere => HasTeamOrder && (Team.Holding || Team.TrenchOrder==LastOrder && MarchGoal==default);
        internal bool HoldingStation => LastOrder>0 && HasTeamOrder && Team.MarchOrder!=LastOrder;
        const float AidReachSquared=2.38f;
        internal static bool InAidReach(Battlefield map,Vector2 helper,Vector2 casualty) =>
            InAidReach(map,helper,casualty,(casualty-helper).sqrMagnitude);

        static bool InAidReach(Battlefield map,Vector2 helper,Vector2 casualty,float gapSquared) =>
            gapSquared<AidReachSquared && map.Routes.OpenSegment(helper,casualty,Travel.Foot) &&
            (map.CutWeight(helper)<Battlefield.TrenchFloor || map.CutWeight(casualty)<Battlefield.TrenchFloor ||
                TrenchWalk.OnFloor(map,helper,casualty));

        internal bool AvailableForAid(int tick) =>
            Team.Stats.Human && Team.Stats!=Profile.Runner && Team.Party<0 && Team.Work==null && Team.Garrison==null &&
            Building==null && !Inside && patient==null && Helper==null && Health==Condition.Fit &&
            Mobile && HasTeamOrder && tick>=DiveUntil && !Stalled && !resumeAfterAid &&
            (Duty==Duty.Waiting || (Team.Role==Role.Medic && Duty==Duty.Moving)) &&
            (Team.Role==Role.Medic || (!pinned && Fatigue<.85f && Strain<RestThreshold));

        // Lower is better. Only rank friendly candidates from the existing
        // observation pass; the caller still checks sight before committing.
        internal float AidCost(Person other,float gap,int tick)
        {
            if (gap>=256 || other.Helper!=null || other.Inside || other.Recovered || other.Aboard || other.Team.Safe ||
                !other.Team.Stats.Human || AidDeferred(other,tick))
                return float.PositiveInfinity;

            bool medic=Team.Role==Role.Medic;
            bool holding=HoldingStation;
            if (holding && gap>=AidReachSquared) return float.PositiveInfinity;
            // Don't peel off a march for routine care or chase someone
            // walking away. A medic can still intercept an urgent case.
            if (Walking && (other.Health!=Condition.Unable ||
                Vector2.Dot(other.Position-Position,Goal-Position)<0))
                return float.PositiveInfinity;
            bool own=other.Team==Team;
            switch (other.Health)
            {
                case Condition.Unable:
                    if (!medic && !own && Temper!=Disposition.Kind && other.Team.Party<0) return float.PositiveInfinity;
                    if (!medic && gap>64 && (Team.Role==Role.Guard || Temper==Disposition.Careful))
                        return float.PositiveInfinity;
                    break;
                case Condition.Injured:
                    if (other.Duty==Duty.SeekingShelter || other.Building!=null || other.Team.Work!=null ||
                        !medic && (!own || Temper!=Disposition.Kind || gap>36))
                        return float.PositiveInfinity;
                    if (other.Walking && (gap>16 || other.UnderFire(tick) || other.HasNews(tick)) ||
                        !medic && (UnderFire(tick) || HasNews(tick)))
                        return float.PositiveInfinity;
                    break;
                case Condition.Dead:
                    return medic && !holding && gap<144 && !UnderFire(tick) ? 1024+gap : float.PositiveInfinity;
                default:
                    return float.PositiveInfinity;
            }
            // Keep the rest of a non-medical section on its assignment.
            if (!medic)
                foreach (var member in Team.People)
                    if (member.patient!=null) return float.PositiveInfinity;
            if (other.Health==Condition.Injured) return 512+gap;
            int left=other.AidDeadline-other.Bleeding;
            return gap+(own ? 0 : 24)-Mathf.Max(0,300-left)*1.5f;
        }

        (Site Site,Vector2 Point)? Evacuation(Battlefield map,Person other) =>
            Team.Role==Role.Medic && !HoldingStation && Team.Company!=null
                ? Skirmish.CareDestination(map,Team.Company,other.Position) : null;

        public void Assist(Battlefield map, Person other,Vector2? returnTo=null,int tick=0)
        {
            if (other == null || other == this || other.Helper != null || patient != null || other.Recovered || other.Aboard ||
                other.Health is Condition.Fit or Condition.Exhausted || other.Team.Safe ||
                Building!=null || Team.Garrison!=null || Helper!=null ||
                AidDeferred(other,tick) ||
                (other.Health==Condition.Dead && Team.Role!=Role.Medic) ||
                !other.Team.Stats.Human || (Walking && Duty == Duty.Moving && Team.Role != Role.Medic) ||
                !Mobile || Health != Condition.Fit || Team.Work != null || (Pinned && Team.Role != Role.Medic) ||
                Duty == Duty.SeekingShelter || Duty == Duty.Resting || !Team.Stats.Human || Inside || other.Inside) return;
            if (Team.Role != Role.Medic && (Strain >= RestThreshold || Fatigue >= .85f)) return;
            (Site Site,Vector2 Point)? handoff=null;
            if (!other.Mobile)
            {
                if (returnTo is Vector2 point) handoff=(null,point);
                else if (other.NeedsPickup || other.Health==Condition.Dead) handoff=Evacuation(map,other);
            }
            bool contact=InAidReach(map,Position,other.Position);
            if ((!contact && (HoldingStation || !map.Routes.Reachable(Position,other.Position,Travel.Foot))) ||
                (other.Health==Condition.Dead && (!handoff.HasValue ||
                    returnTo.HasValue && !map.Routes.Reachable(other.Position,returnTo.Value,Travel.Foot))))
            {
                DeferAid(other,tick);
                return;
            }
            if (!Route(map,contact ? Position : other.Position,Duty.Assisting) || Short)
            {
                DeferAid(other,tick);
                Route(map,Goal,Duty.Moving);
                return;
            }
            patient = other;
            aidProgressAt=tick;
            aidDistance=float.PositiveInfinity;
            ReturnTo=handoff;
            patient.Helper = this;
        }

        static bool RetryPending(in (Person Patient,int Injuries,int Retry) entry,int tick) =>
            tick<entry.Retry && entry.Patient.Injuries==entry.Injuries && !entry.Patient.Recovered;

        // Two blocked patients must not alternate forever ahead of a reachable one.
        bool AidDeferred(Person other,int tick)
        {
            if (deferredAid==null) return false;
            for (int i=deferredAid.Count-1;i>=0;i--)
            {
                var entry=deferredAid[i];
                if (!RetryPending(entry,tick)) deferredAid.RemoveAt(i);
                else if (entry.Patient==other) return true;
            }
            return false;
        }

        void DeferAid(Person other,int tick)
        {
            deferredAid??=new();
            deferredAid.Add((other,other.Injuries,tick+160));
            if (patient==other) Release();
        }

        void FailedRescueLeg(Battlefield map,int tick)
        {
            // A blocked evacuation needn't interrupt care at the pickup point.
            if (Duty==Duty.Carrying && patient.Health==Condition.Unable && InAidReach(map,Position,patient.Position)) EndCarry();
            else DeferAid(patient,tick);
        }

        bool StartCarry(Battlefield map,Vector2 point,int tick,List<Vector2> refugePath=null)
        {
            if (!Route(map,point,Duty.Carrying,refugePath:refugePath) || Short) return false;
            patient.Duty=Duty.Evacuated;
            patient.Blast=default;
            aidDistance=float.PositiveInfinity;
            aidProgressAt=tick;
            Dragging=!ReturningPatient && (Strain>.1f || HasNews(tick) || patient.HasNews(tick));
            return true;
        }

        // The ward may still be open when construction seals its chosen entrance.
        bool RedirectCare(Battlefield map,int tick,bool pickup=false)
        {
            if (ReturnTo is not { } care || care.Site==null) return false;
            var nav=map.Routes;
            bool checkRoute=pickup || plannedAt!=nav.RevisionOf(Travel.Foot);
            if (Skirmish.ServiceOpen(care.Site) && (!checkRoute ||
                nav.Reachable(patient.Position,care.Point,Travel.Foot))) return false;
            ReturnTo=Skirmish.CareDestination(map,Team.Company,patient.Position);
            if (Duty!=Duty.Carrying) return false;
            if (ReturnTo is { } alternate && StartCarry(map,alternate.Point,tick)) return true;
            FailedRescueLeg(map,tick);
            if (patient==null) Route(map,Goal,Duty.Moving);
            return true;
        }

        void StopAidRoute()
        {
            Dragging=pendingFoot=startingOrder=Stalled=Short=false;
            steps.Clear();
            cursor=0;
            Velocity=Vector2.zero;
        }

        void EndCarry()
        {
            ReturnTo=null;
            // Care can restore mobility before pickup. Keep the approach in that case.
            if (patient.Duty!=Duty.Evacuated) return;
            // A relief helper inherits this drop-off, never a prior injury's.
            if (patient.Health==Condition.Unable) patient.settledInjury=patient.Injuries;
            StopAidRoute();
            Duty=Duty.Assisting;
            patient.Duty=Duty.Recovering;
        }

        void Release()
        {
            if (patient == null) return;
            if (patient.Duty == Duty.Evacuated) patient.Duty = Duty.Recovering;
            if (Duty == Duty.Assisting || Duty == Duty.Carrying)
            {
                // Release can also come from the patient (loss or recall),
                // outside this walker's turn and without a map to plan on.
                resumeAfterAid=true;
                Duty = Duty.Waiting;
                StopAidRoute();
            }
            patient.Helper = null;
            patient = null;
            ReturnTo=null;
            tending=false;
        }

        bool AidStep(Battlefield map,int tick)
        {
            // A new bank or wall can split a pair even while the route ahead stays open.
            var delta=patient.Position-Position;
            float gap=delta.sqrMagnitude;
            bool together=InAidReach(map,Position,patient.Position,gap);
            if (Duty==Duty.Carrying && !together)
            {
                DeferAid(patient,tick);
                return true;
            }
            if (Team.Work!=null || Team.Garrison!=null || Building!=null || patient.Inside ||
                patient.Building!=null || HoldingStation && !together)
            {
                Release();
                if (Building==null && Team.Garrison==null && Team.Work==null) Route(map,Goal,Duty.Moving);
                return false;
            }
            // Being carried does not count as progress along a blocked route.
            bool contact=Duty!=Duty.Carrying && together;
            if (contact) aidProgressAt=tick;
            else if (Walking && !pendingFoot)
            {
                float distance=Remaining();
                if (distance<aidDistance-.5f) { aidDistance=distance; aidProgressAt=tick; }
            }
            if (!pendingFoot && !contact && (tick-aidProgressAt>240 || Short || Stalled))
            {
                FailedRescueLeg(map,tick);
                if (patient==null) Route(map,Goal,Duty.Moving);
                return patient!=null;
            }
            // A wrap can lead away from a stationary patient for several bends.
            // The progress check above follows the remaining walk, not this gap.
            bool approaching=Duty==Duty.Assisting && Walking && (patient.Position-destination).sqrMagnitude<=1;
            if (patient.Team.Safe || patient.Health == Condition.Fit || patient.Health == Condition.Exhausted ||
                gap>23*23 && !approaching)
            {
                Release();
                Route(map,Goal,Team.Party >= 0 ? Duty.Returning : Duty.Moving);
                return false;
            }
            if (RedirectCare(map,tick,contact)) return true;
            if (!ReturningPatient && patient.Health==Condition.Dead)
            {
                DeferAid(patient,tick);
                Route(map,Goal,Duty.Moving);
                return true;
            }
            if (Duty == Duty.Carrying)
            {
                var before=Position;
                TravelStep(map,tick);
                if (Short || Stalled)
                {
                    FailedRescueLeg(map,tick);
                    return true;
                }
                if (Walking && Position==before) return true;
                var trailing = Position-Facing*.89f;
                // A narrow entrance can leave only the carrier inside care or cover.
                if (!Walking && (ReturnTo?.Site is Site ward
                    ? !Skirmish.InCareRange(Team.Company,ward,trailing,out _)
                    : !ReturningPatient && map.CutWeight(Position)>=Battlefield.TrenchFloor &&
                        map.CutWeight(trailing)<Battlefield.TrenchFloor)) trailing=Position;
                // The passenger can enter from the bank. Once on the floor,
                // keep both the trailing offset and the swept step inside it.
                bool Clear(Vector2 from,Vector2 to) => trenchRoute && map.CutWeight(from)>=Battlefield.TrenchFloor
                    ? TrenchWalk.Open(map,from,to) : map.Routes.OpenSegment(from,to,Travel.Foot);
                bool paired=trenchRoute ? Clear(Position,trailing) : InAidReach(map,Position,trailing);
                if (paired && Clear(patient.Position,trailing)) patient.Position=trailing;
                else if (Clear(patient.Position,Position)) patient.Position=Position;
                else if (Clear(patient.Position,before) && Clear(Position,before)) patient.Position=before;
                else
                {
                    FailedRescueLeg(map,tick);
                    return true;
                }
                patient.Facing = Facing;
                if (!Walking)
                {
                    if (ReturnTo is { } care && patient.Health==Condition.Dead)
                    {
                        patient.Recovered=Duty==Duty.Carrying && !Short && !Stalled &&
                            (patient.Position-care.Point).sqrMagnitude<16 &&
                            (care.Site==null || Skirmish.InCareRange(Team.Company,care.Site,patient.Position,out _));
                        if (patient.Recovered)
                        {
                            patient.SetInjuryCue();
                            Release();
                        }
                        else DeferAid(patient,tick);
                        Route(map,Goal,Duty.Moving);
                        return true;
                    }
                    EndCarry();
                }
                return true;
            }
            if (contact)
            {
                Velocity=Vector2.zero;
                bool pickup=patient.NeedsPickup && !HoldingStation && patient.Aid==0;
                if (pickup && !ReturningPatient) ReturnTo=Evacuation(map,patient);
                if (ReturnTo is { } handoff)
                {
                    if (StartCarry(map,handoff.Point,tick)) return true;
                    ReturnTo=null;
                    if (patient.Health==Condition.Dead)
                    {
                        DeferAid(patient,tick);
                        Route(map,Goal,Duty.Moving);
                        return true;
                    }
                }
                if (pickup && (!map.RefugeGround(patient.Position,out _,out bool onFloor,Team.Side) ||
                    !CoveredHere(map,patient.Position,tick,onFloor)))
                {
                    var refuge=map.Refuge(this,tick,out var path);
                    if (refuge!=Position && StartCarry(map,refuge,tick,path)) return true;
                }
                // Either carry route can fail immediately and leave us helping here.
                StopAidRoute();
                Duty=Duty.Assisting;
                tending=true;
                if (gap > .016f) TurnOnFoot(delta);
                // A downed patient misses nearby impacts. Keep the helper's
                // remaining pressure at contact, never restart it on recovery.
                patient.RestUntil=Mathf.Max(patient.RestUntil,pressureUntil);
                if (!Skirmish.BeginFieldAid(patient,tick)) return true;
                // A failed first leg can go straight to treatment without a drop-off.
                if (patient.NeedsPickup) patient.settledInjury=patient.Injuries;
                bool medic=Team.Role==Role.Medic;
                float amount=Skirmish.Step/(medic ? 4 : 8);
                if (Kit.Carried==Special.Dressing && patient.Aid<.8f)
                {
                    Spend(tick);
                    amount+=.2f;
                }
                var treated=patient;
                treated.ReceiveAid(amount);
                if (treated.Health==Condition.Fit) Experience+=16;
                return patient!=null;
            }
            if (tick%14 == Key%14 && !approaching)
            {
                // A nearby walker can return to the rendezvous. Keep the
                // existing progress deadline without routing into a wall.
                if (!Walking && patient.Mobile && gap<16 &&
                    !map.Routes.Reachable(Position,patient.Position,Travel.Foot)) return false;
                if (!Route(map,patient.Position,Duty.Assisting) || Short)
                {
                    DeferAid(patient,tick);
                    Route(map,Goal,Duty.Moving);
                }
            }
            return false;
        }

        public void ReceiveAid(float amount)
        {
            if (!Team.Stats.Human || (Health != Condition.Injured && Health != Condition.Unable)) return;
            Aid += amount;
            if (Aid < 1) return;
            Health = Health == Condition.Unable ? Condition.Injured : Condition.Fit;
            SetInjuryCue();
            Bleeding = 0;
            Aid = 0;
            Fatigue = .2f;
            if (Health==Condition.Injured) Helper?.EndCarry();
            else Helper?.Release();
            Duty = !Inside ? Duty.Resting : AtPost ? Duty.Holding : Duty.Moving;
            // A walking casualty may have rested before the final dose.
            needsInjuryRest=!Inside;
            if (Inside) nextResponse=0;
            else
            {
                // The helper can finish after the patient's turn.
                RestAfterInjury(TreatedAt);
                if (Health==Condition.Injured || Team.OrderedStance==Stance.Prone) Stance=Stance.Prone;
            }
            NextCheck=0;
            StopAidRoute();
        }

        void RestAfterInjury(int tick)
        {
            // A sighting alone mustn't keep a soldier resting after pressure lifts.
            if (OnMarch || HoldHere) interruptedOrder=LastOrder;
            RestUntil=Mathf.Max(RestUntil,pressureUntil);
            if (Helper!=null || tick>=0 && (tick<RestUntil || UnderFire(tick))) Stance=Stance.Prone;
        }

        (int routes,int cuts,int cleared)? missedRefuge;
        int surveyedHoles;

        bool SeekRefuge(Battlefield map,int tick)
        {
            var refuge=map.Refuge(this,tick,out var detour);
            // Throttle failed searches, not a response to losing good cover.
            if (refuge==Position || !Route(map,refuge,Duty.SeekingShelter,refugePath:detour))
            {
                missedRefuge=map.RefugeTerrain;
                surveyedHoles=map.KnownCraters(Team.Side).Holes.Count;
                nextCover=tick+(tick<pressureUntil ? 20+Key%9 : 50+Key%17);
                return false;
            }
            missedRefuge=null;
            nextCover=tick+6;
            exposedSince=-1;
            if (!Pinned && tick>=lowUntil) Stance=Stance.Crouch;
            return true;
        }

        // Measure progress toward the order. A detour or a retreat cannot earn another stop.
        const float AmbushSeparation=25;
        void RecordBreak(int tick)
        {
            interruptedOrder=LastOrder;
            lastBreakDanger=danger;
            nextBreakRange=tick<alarmUntil ? (Goal-Position).magnitude-AmbushSeparation : 0;
        }

        // Only fresh fire or armour after a lull can interrupt again, and only for real cover.
        bool NewAmbush(int tick) => tick-lastClearAdvance<=ContactMemory &&
            tick>=committedUntil+8*Production.TicksPerSecond && (tick<pressureUntil || ArmorAlert(tick)) &&
            nextBreakRange>0 && (Goal-Position).sqrMagnitude<=nextBreakRange*nextBreakRange &&
            (danger-lastBreakDanger).sqrMagnitude>=AmbushSeparation*AmbushSeparation &&
            !InPassage && !pendingFoot && !Short && Team.RunOrder!=LastOrder && OnMarch && !TrenchDuty;

        internal void WitnessCasualty(Battlefield map,Vector2 at,int tick)
        {
            // Check for aid on the next real scan. The casualty supplies a
            // danger point, never a contact or the unseen shooter's position.
            NextCheck=Mathf.Min(NextCheck,tick+1);
            if (!UnderFire(tick)) Suppress(at,0,tick);
            if (!Walking || Duty!=Duty.Moving || !OnMarch || Team.Role==Role.Medic ||
                TrenchDuty || CommittedRun || InPassage || pendingFoot || tick<DiveUntil ||
                interruptedOrder==LastOrder || tick<committedUntil) return;
            var next=steps[cursor];
            if (Vector2.Dot(next-Position,at-Position)>0 && Battlefield.DistanceToLine(at,Position,next)<4)
                BreakAdvance(map,tick,at);
        }

        void BreakAdvance(Battlefield map,int tick,Vector2 threat)
        {
            RecordBreak(tick);
            if (!Sheltered && SeekRefuge(map,tick)) return;
            if (!Sheltered)
            {
                // No reachable screen. Try a short step back and to either
                // side, not a new long-range route or a made-up cover point.
                var away=(Position-threat).normalized;
                var side=Vector2.Perpendicular(away)*((Key&1)==0 ? 2 : -2);
                var back=Position+away*3;
                for (int i=0;i<3;i++)
                {
                    var point=back+(i==0 ? side : i==1 ? -side : Vector2.zero);
                    if (!map.Routes.Free(point,Travel.Foot) || map.Rail(point) ||
                        !map.Routes.OpenSegment(Position,point,Travel.Foot) || !map.RoomFor(this,point)) continue;
                    if (Route(map,point,Duty.SeekingShelter))
                    {
                        nextCover=tick+160;
                        return;
                    }
                }
            }
            steps.Clear();
            pendingFoot=false;
            Velocity=Vector2.zero;
            Duty=Duty.Resting;
            RestUntil=tick+60;
        }

        void ConditionStep(Battlefield map, int tick)
        {
            bool resting=Duty==Duty.Resting, walking=Walking;
            if (Strain>0) Strain=Mathf.Max(0,Strain-.18f*Skirmish.Step);
            if (Duty==Duty.Working && Sapping) Fatigue=Mathf.Min(1,Fatigue+.014f*Skirmish.Step);
            // A reserved route can include long pauses for traffic or handovers.
            else if (!walking || Velocity.sqrMagnitude<.01f)
            {
                if (Fatigue>0) Fatigue=Mathf.Max(0,Fatigue-Skirmish.Step*.029f);
            }
            else
            {
                float effort=Running ? .037f : .0063f;
                Fatigue=Mathf.Min(1,Fatigue+Skirmish.Step*effort);
            }
            if (Health == Condition.Fit && Fatigue > .91f) Health = Condition.Exhausted;
            if (Health == Condition.Exhausted && Fatigue < .5f) Health = Condition.Fit;
            if (resting && !Kit.Spent && Kit.Carried==Special.Thermos && Fatigue>.7f && !UnderFire(tick) && !walking)
            {
                Spend(tick);
                Fatigue-=.15f;
            }
            bool ready=tick>=nextCover;
            bool alert=React(map,tick);
            bool recovering=resting && !Inside && (Helper!=null || needsInjuryRest);
            if (recovering) RestAfterInjury(tick);
            if (!alert || Sheltered) exposedSince=-1;
            else if (exposedSince<0) exposedSince=tick;
            if (Inside || patient != null || Helper != null || tick < DiveUntil ||
                Building != null || Team.Party >= 0) return;
            if (Launcher && !recovering && !Pinned && Team.Work==null && !InPassage && !pendingFoot &&
                Duty is Duty.Waiting or Duty.Moving or Duty.Resting && tick>=ThrowUntil)
            {
                if (tick==fallBackAt && !Sheltered && !HoldingStation && !TrenchDuty && LastOrder==Team.LastOrder)
                {
                    // A kneeling marcher still has a route, even with zero velocity.
                    bool idle=Duty==Duty.Waiting || resting && Goal==Position;
                    if (idle && !TravelPending && !Short && !resumeAfterAid) settleOrder=LastOrder;
                    BreakAdvance(map,tick,armorAt);
                    return;
                }
                if (tick<fallBackAt || CanShoot && Ammo>0 && tick+KneelTicks>=NextRound && !MovingAway(tick))
                {
                    Stance=Stance.Crouch;
                    return;
                }
            }
            bool review=(tick+Key)%6==0;
            if (Duty==Duty.SeekingShelter)
            {
                bool valid=review && ready
                    ? map.RefugeGround(destination,out _,out bool onFloor,Team.Side) && CoveredHere(map,destination,tick,onFloor)
                    : map.Routes.Free(destination,Travel.Foot);
                if (!valid || review && walking && !map.RoomFor(this,destination,reserved:true))
                {
                    if (SeekRefuge(map,tick)) return;
                    steps.Clear();
                    Velocity=Vector2.zero;
                    Duty=Duty.Resting;
                    RestUntil=Mathf.Max(RestUntil,tick+50);
                }
                return;
            }
            // A changed landscape can end a failed search's cooldown, never
            // the commitment to a resumed order.
            bool CanSearch() => ready || review && tick>=committedUntil && alert && !Sheltered &&
                missedRefuge is { } miss && map.RefugeChanged(Position,miss,Team.Side,surveyedHoles);
            // Stagger sight-only reactions, including a change of direction
            // after settling. Direct pressure still gets an immediate response.
            bool MoveNow() => tick<pressureUntil || exposedSince<0 || tick-exposedSince>=3+Key%6 || ArmorAlert(tick);
            if (resting)
            {
                // RoomFor reserves new slots. Once settled, let body separation
                // handle close neighbours without vacating a good position.
                if (!Sheltered && (alert || Strain>=RestThreshold) && !AtTrench && CanSearch() && MoveNow())
                    SeekRefuge(map,tick);
                // A sighting alone must not indefinitely suspend a march.
                // Stay put through actual pressure unless working or redirected.
                if (Sheltered && Team.Work==null && (tick<pressureUntil || alert && interruptedOrder!=LastOrder))
                    RestUntil=Mathf.Max(RestUntil,tick+1);
                return;
            }
            bool underFire=UnderFire(tick);
            if (underFire && Withdrawing(tick)) return;
            if (!underFire && nextBreakRange>0 && tick-alarmUntil>=ContactMemory &&
                Duty==Duty.Moving && walking) lastClearAdvance=tick;
            // A fit runner commits to the crossing. Pressure can still break their nerve.
            if (alert && (CommittedRun ||
                tick>=pressureUntil && (HoldingStation || Serving || Covering) && !Shaken)) return;
            if (review && ready && Duty==Duty.Moving && walking && Team.Work==null && ArmorAlert(tick) &&
                !HoldingStation && !InPassage && !pendingFoot && interruptedOrder!=LastOrder && tick>=committedUntil &&
                (Goal-Position).sqrMagnitude>9 && Vector2.Dot(Goal-Position,armorAt-Position)>0)
            {
                BreakAdvance(map,tick,armorAt);
                return;
            }

            // Injury and exhaustion share one condition slot. A wounded walker
            // still needs a physical break, without losing their injury.
            bool spent = Health == Condition.Exhausted || Fatigue > .91f;
            bool hurt = Health == Condition.Injured && needsInjuryRest;
            // Take a quiet break before exhaustion on long open legs.
            // Never search for a refuge just because the walk was long.
            bool quiet=!alert && !underFire && (spent || Fatigue>(Temper==Disposition.Careful ? .81f : .87f) &&
                walking && Duty==Duty.Moving && !InPassage && !Short && tick>=committedUntil &&
                OnMarch && (Goal-Position).sqrMagnitude>225) && !HasNews(tick);
            if (quiet) spent=true;
            if (!spent)
            {
                if (Team.Work!=null)
                {
                    if (Team.Work.Building!=null || !hurt && !Pinned && (!underFire || tick<committedUntil)) return;
                }
                else if (Duty != Duty.Moving && Duty != Duty.Waiting) return;
                // Pinning and injury still override a commitment to move.
                if (!hurt && !Pinned && (tick < committedUntil || Strain < RestThreshold ||
                    (walking && interruptedOrder == LastOrder)))
                {
                    if (exposedSince>=0 && Team.Work==null && CanSearch())
                    {
                        if (!walking)
                        {
                            if (MoveNow()) SeekRefuge(map,tick);
                        }
                        else if ((!Covering || tick<pressureUntil) && tick>=committedUntil &&
                            (interruptedOrder!=LastOrder || NewAmbush(tick)) &&
                            tick-exposedSince>=(tick<pressureUntil ? 3+Key%4 : 12+Key%9) &&
                            (Goal-Position).sqrMagnitude>25 &&
                            SeekRefuge(map,tick)) RecordBreak(tick);
                    }
                    return;
                }
            }
            if (walking && !quiet) RecordBreak(tick);
            needsInjuryRest=false;
            RestUntil = tick + Mathf.RoundToInt(105-100*Composure) + Key%19 + (hurt ? 42 : 0);
            if (!AtTrench && !Sheltered && (!spent || hurt || !quiet) && SeekRefuge(map,tick)) return;
            steps.Clear();
            Velocity = Vector2.zero;
            Duty = Duty.Resting;
        }

        public void Step(Battlefield map, int tick)
        {
            if (Walking && !Team.Overwatch && OnMarch) Team.PrepareMarch(map.Routes,tick);
            else Marching=false;
            // On the way to, or waiting outside, a building that has come down.
            if (Building != null && Building.Collapsed && !Inside) StopApproach();
            if (!Mobile)
            {
                if (Health == Condition.Unable && Team.Stats.Human && !Team.Safe &&
                    Aid == lastAid && Duty != Duty.Evacuated && ++Bleeding >= AidDeadline)
                {
                    Die(map);
                    SetInjuryCue(tick);
                }
                lastAid = Aid;
                return;
            }
            if (Team.Stats.Human)
            {
                if (Kit.Carried==Special.Smoke) SmokeCover(map,tick);
                ConditionStep(map,tick);
                rushing=false;
                // A stance is a standing preference, independent of the route.
                // Resume after aid, building work, forced dives or entering rooms.
                if (Team.OrderedStance is Stance order && tick>=DiveUntil &&
                    (CanSetPosture || order==Stance.Prone && Duty==Duty.Resting && !Inside))
                    Stance=order;
            }
            tending=false;
            if (tick < DiveUntil) { DiveStep(map,tick); return; }
            // Pinned down, except a medic crawling to a casualty.
            if (Pinned && Duty!=Duty.SeekingShelter && !Withdrawing(tick) && !Inside &&
                (patient == null || Team.Role != Role.Medic))
            {
                if (tick<alarmUntil && patient==null) TurnOnFoot(danger-Position);
                if (patient!=null && tick-aidProgressAt>100)
                    DeferAid(patient,tick);
                Velocity = Vector2.zero;
                return;
            }
            if (Inside) { Indoors(map,tick); return; }
            if (Helper != null && Health == Condition.Injured && Duty!=Duty.SeekingShelter &&
                Building==null && Team.Work==null && Helper.Duty==Duty.Assisting)
            {
                // Let the helper close the last few metres instead of
                // dragging the rendezvous further along the route every tick.
                float gap=(Helper.Position-Position).sqrMagnitude;
                if ((gap<AidReachSquared || gap<16 && !UnderFire(tick) && !HasNews(tick)) &&
                    map.Routes.OpenSegment(Position,Helper.Position,Travel.Foot))
                {
                    StopAidRoute();
                    Duty = Duty.Resting;
                    return;
                }
            }
            if (patient != null && AidStep(map,tick)) return;
            if (resumeAfterAid && Duty==Duty.Waiting)
            {
                resumeAfterAid=false;
                if (HasTeamOrder && !HoldingStation && Team.Work==null &&
                    Team.Garrison==null && Building==null && Goal!=Position)
                    Route(map,Goal,Team.Party>=0 ? Duty.Returning : Duty.Moving);
            }
            if (Duty == Duty.Resting && Helper==null && tick >= RestUntil && Health != Condition.Exhausted &&
                Fatigue < (Health == Condition.Injured ? .48f : .62f) &&
                (Building != null || Team.Party >= 0 || Strain < RestThreshold*.55f))
            {
                // Use the spot actually reached, even if the first refuge was taken.
                if (settleOrder==LastOrder || needsInjuryRest && HoldHere) Goal=Position;
                settleOrder=-1;
                needsInjuryRest=false;
                committedUntil = tick + 100 + Key%41;
                nextCover = Mathf.Max(nextCover,committedUntil);
                Route(map,Goal,Team.Party >= 0 ? Duty.Returning : Duty.Moving);
            }
            if ((tick+Key)%40==0 && tick>=nextRegroup && OnMarch &&
                !UnderFire(tick) && (TrenchDuty || !HasNews(tick)) && HullGap>=36 && !Team.Overwatch)
                Regroup(map,tick);
            TravelStep(map,tick);
            if (Health==Condition.Injured && Walking && Duty is Duty.Moving or Duty.Returning)
            {
                // Use the same end of the step as the shot height and roll call at a trench lip.
                UpdateCover(map,tick);
                if (!Sheltered && !pendingFoot && !InPassage && !Ducked && Stance==Stance.Crouch &&
                    Team.OrderedStance==null && Undisturbed(tick)) Stance=Stance.Stand;
            }
            if (Building != null && !Walking && patient == null && Duty != Duty.Resting) Approach(map,tick);
        }
    }

    internal enum MarchGround { Direct, Road, Cover }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed partial class Section
    {
        internal Stance? OrderedStance;
        public float Spacing;
        public int NextAreaEvent;
        public int Id;
        public readonly int Side, Party;
        public readonly Role Role;
        public readonly Person[] People;
        public readonly PersonReport[] LocalReports;
        public readonly string Call;
        public readonly Profile Stats;
        internal readonly VehicleSpec Vehicle;
        internal float Speed => Vehicle?.Speed ?? Stats.Speed;
        public Vector2 Destination;
        // The way the last move order pointed, for keeping station on the march
        // and facing on arrival; zero for work and holds.
        public Vector2 Heading;
        public int ArrivalOrder=-1;
        internal int MarchOrder=-1, RunOrder=-1, TrenchOrder=-1;
        // Refusing a replacement acknowledges receipt without changing the
        // serial used by members, routes and the active assignment.
        internal int LastReceived;
        public int LastOrder, Radio, NextReport, FreeChannel;
        internal int ReportInterval => 16-Radio*2;
        // Which half of the section covers and when to hand over.
        internal int Bound, NextBound;
        internal Person Relief;
        internal bool Overwatch, Wiped;
        internal MarchGround PreferredGround;
        internal int NextGroundCheck, CautiousUntil;
        public Assignment Work;
        // The order that has actually reached the team. Each member still
        // learns about it through the local message for LastOrder.
        internal OrderDetails Accepted;
        internal Section Riding;
        internal bool Holding => Accepted.Kind==Intent.Hold;
        // Delivery, local receipt and the reply to headquarters happen separately.
        internal bool AwaitingOrder(Group record) => LastReceived!=record.Issued;
        internal bool MembersInTransit
        {
            get
            {
                foreach (var p in People)
                    if (p.Mobile && (!p.HasTeamOrder || p.TravelPending)) return true;
                return false;
            }
        }

        public Structure Garrison;
        public bool Safe, Isolated;
        internal bool Surrendered;
        internal int EntryLostUntil, BreakingSince=-1;
        public string Response { get; private set; }
        internal OrderReply Reply { get; private set; }
        internal void Respond(string message,OrderReply reply=OrderReply.Update)
        {
            Response=message;
            Reply=reply;
        }
        public Vector2 Position => Leader.Position;

        // Keep the same tail guard through small changes in marching order.
        internal Person RearWatch { get; private set; }
        internal int WatchStart { get; private set; }
        int watchOrder, nextWatch;
        internal void WatchStep(int tick)
        {
            if (People.Length<2 || Party>=0 || Work!=null || Garrison!=null || Overwatch ||
                Heading==Vector2.zero || LastOrder!=MarchOrder || LastOrder==ArrivalOrder ||
                LastOrder==TrenchOrder || tick<TransferUntil)
            {
                RearWatch=null;
                return;
            }
            bool changed=watchOrder!=LastOrder;
            if (!changed && tick<nextWatch && (RearWatch==null || RearWatch!=Leader && RearWatch.FreeToWatch(tick))) return;
            watchOrder=LastOrder;
            nextWatch=tick+12+Id%5;
            var guide=Leader;
            Person choice=null;
            float best=float.NegativeInfinity;
            foreach (var p in People)
            {
                if (p==guide || p.LastOrder!=LastOrder || !p.FreeToWatch(tick)) continue;
                var offset=guide.Position-p.Position;
                if (offset.sqrMagnitude>24*24) continue;
                float depth=Vector2.Dot(offset,Heading);
                if (!changed && p==RearWatch) depth+=1.1f;
                if (depth<=best) continue;
                choice=p;
                best=depth;
            }
            if (!changed && choice==RearWatch) return;
            RearWatch=choice;
            WatchStart=tick;
        }

        // Ambient only: never change duty, route, fatigue or the shared RNG.
        // One volunteer per quiet spell, rotating on longer stops.
        internal Person Smoker { get; private set; }
        internal int SmokeStart { get; private set; }
        internal const int SmokeDuration=360;
        int quietTicks, breakOrder, nextSmoker, nextBreak;
        internal void BreakStep(int tick,bool quiet)
        {
            if (!quiet || breakOrder!=LastOrder)
            {
                breakOrder=LastOrder;
                quietTicks=0;
                Smoker=null;
                return;
            }
            if (Smoker!=null)
            {
                if (Smoker.OnBreak(tick)) return;
                Smoker=null;
                quietTicks=0;
                return;
            }
            if (++quietTicks<600+(People[0].Key*73)%481 || tick<nextBreak) return;
            quietTicks=0;
            for (int i=0;i<People.Length;i++)
            {
                var p=People[(Id+nextSmoker++)%People.Length];
                if (!p.Mobile || p.Health!=Condition.Fit || p.Stance!=Stance.Stand || !p.QuietAt(tick)) continue;
                Smoker=p;
                SmokeStart=tick;
                nextBreak=tick+SmokeDuration+1800+KeyDelay(p.Key);
                break;
            }

            static int KeyDelay(int key) => (key*97)%900;
        }

        Person escort, companion;
        int nextEscort;

        // One volunteer checks their pace for an injured walker. Both keep
        // their own routes and stations; never follow across a wall or wait
        // in a bottleneck. Keep a viable pairing instead of swapping each tick.
        internal void PaceEscort(Routes nav,int tick)
        {
            if (Overwatch || MarchOrder!=LastOrder || Work!=null || Garrison!=null)
            {
                escort=companion=null;
                return;
            }
            if (escort!=null && (!CanPair(escort,tick) || !CanPair(companion,tick) ||
                escort.Health!=Condition.Fit || companion.Health!=Condition.Injured ||
                (escort.Position-companion.Position).sqrMagnitude>196))
                escort=companion=null;
            bool alreadyPaired=escort!=null;
            if (!alreadyPaired && tick>=nextEscort)
            {
                nextEscort=tick+32+Id%9;
                float best=float.PositiveInfinity;
                Person guide=null;
                foreach (var slow in People)
                {
                    if (slow.Health!=Condition.Injured || !CanPair(slow,tick)) continue;
                    guide??=Leader;
                    foreach (var peer in People)
                    {
                        if (peer.Health!=Condition.Fit || peer.Fatigue>.8f || !CanPair(peer,tick)) continue;
                        float gap=(slow.Position-peer.Position).sqrMagnitude;
                        if (gap>(Role==Role.Guard ? 144 : 100) ||
                            Vector2.Dot(slow.Leg,peer.Leg)<.8f) continue;
                        float cost=gap+(peer==guide ? 25 : 0)+peer.Fatigue*12-
                            (peer.Temper==Disposition.Kind ? 20 : peer.Temper==Disposition.Steady ? 8 : 0);
                        if (cost>=best || !nav.OpenSegment(peer.Position,slow.Position,Travel.Foot)) continue;
                        best=cost;
                        escort=peer;
                        companion=slow;
                    }
                }
            }
            if (escort==null || escort.InPassage || companion.InPassage ||
                Vector2.Dot(escort.Leg,companion.Leg)<.8f) return;
            float ahead=Vector2.Dot(escort.Position-companion.Position,companion.Leg);
            // A newly selected pair already passed this exact segment test above.
            if (ahead>1.5f && (!alreadyPaired || nav.OpenSegment(escort.Position,companion.Position,Travel.Foot)))
                escort.Headway=Mathf.Min(escort.Headway,Mathf.Lerp(1,.51f,Mathf.InverseLerp(1.5f,5,ahead)));
        }

        static bool CanPair(Person p,int tick) => p.Walking && p.Duty==Duty.Moving && p.OnMarch &&
            !p.Short && !p.Delayed && !p.UnderFire(tick) && !p.HasNews(tick) && tick>=p.DiveUntil &&
            (p.Goal-p.Position).sqrMagnitude>49;

        public Person Leader => ActingLeader is { Mobile:true } or { Aboard:true } ? ActingLeader : FirstMobile;

        Person FirstMobile
        {
            get
            {
                foreach (var p in People) if (p.Mobile || p.Aboard) return p;
                return People[0];
            }
        }

        public Section(int id, int side, Role role, string call, Vector2 at, int party,
                       Battlefield map, int firstKey)
            : this(id,side,Profile.Roster[(int)role],call,at,party,map,firstKey) {}

        internal Section(int id, int side, Profile stats, string call, Vector2 at, int party,
                         Battlefield map, int firstKey, Production order=null, Faction faction=Faction.Union, int tick=0)
        {
            Id = id;
            Side = side;
            Role = stats.Family;
            Stats = stats;
            if (!stats.Human) Vehicle=VehicleLibrary.For(stats,faction);
            Call = call;
            Party = party;
            Isolated = party >= 0;
            Destination = at;
            People = new Person[party >= 0 ? 3 : Stats.Members];
            LocalReports = new PersonReport[People.Length];
            for (int i = 0; i < People.Length; ++i)
            {
                Vector2 point;
                if (order!=null) point=order.Start(i);
                else
                {
                    var offset=Slot(i,new Vector2(System.Math.Sign(side),.19f));
                    map.Routes.Nearest(at+offset,Stats.Travel,out point);
                    if (i>0 && Stats.Human) point=Muster(map.Routes,i,point,offset);
                }
                int key = firstKey+i;
                People[i] = new Person(Stats.Human ? Surname(key) : call,this,point,key,i);
                if (order!=null) People[i].Facing=Heading=order.Front;
            }
            if (party >= 0) People[1].Health = Condition.Injured;
            Reserve=Capacity;
            if (Stats.Human) map.Residents.Add(this);
            for (int i=0; i<People.Length; ++i) LocalReports[i] = new PersonReport(People[i],tick);
        }

        // A nearby slot can be across a solid wall. Rotate the offset around
        // the first member until the new member fits on the same side.
        Vector2 Muster(Routes routes,int count,Vector2 point,Vector2 offset)
        {
            var origin=People[0].Position;
            float spacing=routes.ByWall(origin) ? Battlefield.SlotGapSquared : 1;
            var fallback=origin;
            float best=0;
            for (int i=0;i<12;i++)
            {
                if (i!=0)
                {
                    float angle=((i+1)/2)*(i%2==0 ? -1 : 1)*Mathf.PI/6;
                    point=origin+offset*Mathf.Cos(angle)+Vector2.Perpendicular(offset)*Mathf.Sin(angle);
                }
                point=routes.WallSlot(point,origin);
                if (!routes.OpenSegment(origin,point,Travel.Foot)) continue;
                float gap=float.MaxValue;
                for (int j=0;j<count;j++) gap=Mathf.Min(gap,(People[j].Position-point).sqrMagnitude);
                if (gap>=spacing) return point;
                if (gap>best) { fallback=point; best=gap; }
            }
            return fallback;
        }

        static readonly string[] names = { "Vale", "Ives", "Harper", "Moss", "Kim", "Meyer", "Cole", "Ali",
            "Reed", "Chen", "Rahim", "Lowe", "Silva", "Quinn", "Bauer", "Bell", "Park", "Gray",
            "Osei", "Hart", "Santos", "Yuen", "Lin", "Price", "Diaz", "Morgan", "Flynn", "Ray",
            "Wells","Mira","Arden","Luca","Vega","Paik","Wong","Omar","Lind","Boone","Casey","Zhang",
            "Roland","Salim","Chase","Burke","Parkes","Kato","Nash","Wood","Khan","Tate","Long","Cruz" };
        internal static string Surname(int key) => names[key % names.Length];

        // Initial muster and non-march offsets.
        public Vector2 Slot(int i,Vector2 heading,int order=0)
        {
            if (i == 0) return Vector2.zero;
            if (heading.sqrMagnitude < .001f) heading = Vector2.right*System.Math.Sign(Side);
            var forward = heading.normalized;
            float phase = Id*1.83f+order*.876f+i*2.39996f;
            float radius = Mathf.Sqrt(i+.17f)*(1.42f+.15f*Mathf.Cos(phase*1.4f))*(1+.48f*Spacing);
            return (forward*(Mathf.Cos(phase)*.82f) + Vector2.Perpendicular(forward)*(Mathf.Sin(phase)*1.17f))*radius;
        }
    }
}
