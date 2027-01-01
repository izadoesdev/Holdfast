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

    // A stream belongs to one actor, commander or planned path. Never share one between shooters.
    internal static class Dice
    {
        internal static uint Next(ref uint state)
        {
            if (state==0) state=0x5e71b9;
            state^=state<<13; state^=state>>17; state^=state<<5;
            return state;
        }

        internal static float Roll(ref uint state) => (Next(ref state)&0xffffff)/16777216f;
        // Between -1 and 1, for a wave.
        internal static float Signed(ref uint state) => unchecked((int)Next(ref state))*(1f/2147483648f);
    }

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

        internal static PersonalKit Issue(Role role,int turn,int slot,int count,int radioSlot=-1)
        {
            var profile=Profile.Roster[(int)role];
            if (!profile.Human) return default;
            // Keep role equipment such as the medic's bag and the marksman's small pack with its wearer.
            uint choice=MixKey(unchecked((uint)turn^0xc2b2ae35u))%100;
            var load=choice switch
            {
                <3 => FieldLoad.NoVest,
                <9 => FieldLoad.NoBelt,
                <24 when role is Role.Line or Role.Guard => FieldLoad.NoPack,
                _ => FieldLoad.Full
            };
            // Consecutive squad slots share a rotation. Spread the extras
            // across a fresh squad, including one smoke carrier. Replacements
            // draw from their new identity without reshuffling survivors.
            uint draw=MixKey(unchecked((uint)(turn-slot)+0xa511e9b3u));
            int index=(slot+(int)(draw%(uint)count))%count;
            var item=index switch
            {
                0 => Special.Smoke,
                5 => Special.None,
                _ => (Special)((int)Special.Dressing+((index-1+(int)(draw>>16))%4))
            };
            // A mortar crew carries barrel, plate and ammunition by slot. The last group is
            // the pack with the long aerial, so other riflemen share the first two.
            byte? group=profile.FootMortar ? (byte)(slot%CrewPackGroups) :
                Profile.Rig(role)==Role.Line ? (byte)(slot==radioSlot ? 2u : choice&1) : null;
            return new PersonalKit(load,item,crewPackGroup:group);
        }
    }

    internal sealed partial class Person
    {
        public readonly string Name, ReportName;
        public readonly int Key; // Lookup only. ScanTurn and CombatTiming are independent of spawn order.
        public readonly int Slot;
        internal int ScanTurn => Team.ScanStart+Slot;
        internal readonly int CombatTiming;
        internal int SearchCount { get; private set; }

        // Preview the next search, or replay the current one, without spending a combat roll.
        internal float SearchQuantile()
        {
            uint observer=PersonalKit.MixKey((uint)ScanTurn);
            int serial=SearchCount+(Target==null ? 1 : 0);
            uint draw=PersonalKit.MixKey(unchecked(observer+(uint)serial));
            return ((draw&0xffff)+.5f)/65536;
        }

        internal uint DrawState;
        internal float Roll() => Dice.Roll(ref DrawState);
        internal readonly Profile Member;
        internal Role MemberRole => Member.Family;
        public readonly Disposition Temper;
        internal PersonalKit Kit { get; private set; }
        public int Experience, Injuries;
        public Person Helper { get; private set; }
        public readonly Section Team;
        public Vector2 Goal;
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
        // The old marker beside him whose place he sees empty. It goes out with his next report.
        internal (int key,int at)? Empty;
        internal Sighting.Snapshot SharedReport { get; private set; }
        public Sighting? Heard
        {
            get => SharedReport?.Value;
            set => SharedReport=value.HasValue ? new Sighting.Snapshot(value.Value) : null;
        }
        public Condition Health;
        // When he was last hit, until he is dressed. A timed transition without a push is not a direct hit.
        internal int InjuryTick = -1;
        internal bool InjuryIndoors;
        // Presentation only.
        internal bool HeadImpact;
        public LostLimb LimbLoss { get; private set; }
        internal Vector2 ImpactDirection;
        internal BlastImpulse Blast;

        internal void SetInjuryCue(int tick = -1, Vector2 direction = default, bool head = false)
        {
            InjuryTick = tick;
            Crawled=false;
            crawlTo=null;
            Tied=0;
            HeadImpact = head;
            InjuryIndoors = tick>=0 && Inside;
            LimbLoss = LostLimb.None;
            ImpactDirection = direction.normalized;
            Blast = default;
        }
        public Duty Duty;
        public float Aid;
        // His own work towards stopping the bleeding. It doesn't get him up.
        internal float Tied;
        float fatigue;
        internal float FastFatigue;
        public float Fatigue
        {
            get => fatigue;
            set
            {
                FastFatigue=value<fatigue ? FastFatigue*(value/fatigue) : FastFatigue+Laws.FastShare*(value-fatigue);
                fatigue=value;
            }
        }
        float strain;
        bool pinned;
        public float Strain
        {
            get => strain;
            set
            {
                strain=value;
                pinned=Laws.HeldDown(value,pinned);
                if (pinned) InterruptDraw(lower:true);
            }
        }
        public bool Pinned => pinned && Mobile;
        public bool Sheltered;
        internal bool InTrench;
        public int RestUntil, NextBroadcast, NextCheck, LastOrder;
        public bool Mobile => Health != Condition.Unable && Health != Condition.Dead && !Team.Safe && !Aboard;
        // From where he is to the two ends of his centre line. On his feet both are the same place.
        internal (Vector2 head,Vector2 feet) Line => Stance==Stance.Prone || !Mobile
            ? (Facing*(Skirmish.ProneFront-RoadUser.Shoulder),Facing*(RoadUser.Shoulder-Skirmish.ProneRear)) : default;
        // A rider is exposed at the sill, but his position already names the landing below.
        internal bool Grounded => !Aboard && Descent==null && !Airborne;
        internal bool BreakingContact => Team.Accepted.Purpose==MovePurpose.Withdraw && Walking && OrderedRun;
        internal bool Unhindered => Mobile && !Climbing && !BreakingContact && !Inside && !pinned && !PairedForAid;
        internal bool CanSetPosture => Unhindered &&
            Duty is Duty.Waiting or Duty.Moving or Duty.Returning or Duty.Holding;
        public bool Walking => cursor < steps.Count;
        internal bool CanSmoke(int tick) => Mobile && Health==Condition.Fit && Stance==Stance.Stand && QuietAt(tick);
        internal bool OnBreak(int tick) => Team.Smoker==this && tick-Team.SmokeStart<Section.SmokeDuration && CanSmoke(tick);
        bool Undisturbed(int tick) => !Inside && !Housed && Target==null &&
            !Stalled && !Pinned && !Team.Overwatch && Team.Work==null && tick>=Team.TransferUntil && !PairedForAid &&
            !UnderFire(tick) && !HasNews(tick) && tick>=DiveUntil && tick>=ThrowUntil &&
            tick>=FireUntil && tick>=LookUntil;
        internal bool InContact(int tick) => Mobile && (Target!=null || UnderFire(tick) || HasNews(tick) || Pinned ||
            Answering(tick).HasValue || ArmorAlert(tick) || tick<warnedUntil || tick<GrenadeCoverUntil ||
            tick<FireUntil || tick<DiveUntil || tick<ThrowUntil || tick-LastImpact<FireGestureTicks);
        internal bool QuietAt(int tick) => Duty==Duty.Waiting && !Walking &&
            Velocity.sqrMagnitude<.01f && Undisturbed(tick);
        internal bool FreeToWatch(int tick) => Mobile && !InTrench && !Sheltered &&
            Stance!=Stance.Prone && !Ducked && Team.Smoker!=this &&
            (Walking ? Duty==Duty.Moving && OnMarch && !Delayed && Undisturbed(tick) : QuietAt(tick));
        internal Laws.Wound WoundSite => Laws.WoundSite(unchecked((int)Team.Luck)+Slot,Injuries);
        internal int AidDeadline => Laws.LossTicks(WoundSite,Laws.FatalLoss);
        bool Downed => Health==Condition.Unable && Team.Stats.Human;
        internal bool Unconscious => Downed && Bleeding>=Laws.LossTicks(WoundSite,Laws.UnresponsiveLoss);
        internal bool BleedingAt(int tick) => Downed && !Team.Safe && Tied<1 &&
            (Aid==0 || TreatedAt<tick-1 || TreatedAt<PressureAt);
        // The time left to reach him in. None runs once he has stopped it himself: then anybody may set out, however far.
        internal int AidLeft => Tied<1 ? AidDeadline-Bleeding : int.MaxValue;
        // Where the current route ends, and how many waypoints are left on it.
        internal Vector2 Destination => destination;
        internal int StepsLeft => steps.Count-cursor;
        public bool HasNews(int tick) => (seen.HasValue || SharedReport!=null) &&
            Sighting.Recent(seen?.At ?? -1,SharedReport?.Value.At ?? -1,tick);
        internal Sighting? RecentReport(int tick) => HasNews(tick) ? LastReport : null;
        // However old it is.
        internal Sighting? LastReport => SharedReport!=null && (!seen.HasValue || SharedReport.Value.At>seen.Value.At) ? SharedReport.Value : seen;

        int plannedAt;
        // What he reckons the rest of his road costs him under known fire, and whether it leads round any.
        float reckoned, detourWalk;
        bool wary;
        // Orders can change while the map is processing an earlier request.
        int pendingOrder, footRequest;
        bool pendingFoot, startingOrder;
        internal bool AwaitingRoad => pendingFoot;
        // When he began to wait for it. Past a second his squad says so.
        int pendingSince;
        internal bool FindingWay(int tick) => pendingFoot && tick-pendingSince>=Production.TicksPerSecond;
        Vector2 footStart, footEnd;
        Duty footDuty;
        bool yardTail;
        internal Vector2 destination;
        internal Person patient;
        internal const float CarryReach=.89f;
        const float CarryStep=3.6f*Skirmish.Step;
        internal const int LiftTicks=30;
        internal int liftSince=-1;
        Vector2 liftSpot;
        internal Person Passenger => Duty==Duty.Carrying ? patient : null;
        internal float Pickup(int tick,float fraction)
        {
            var carrier=Duty==Duty.Evacuated ? Helper : this;
            return carrier?.Passenger==null || carrier.liftSince<0 || tick<carrier.liftSince ? -1 :
                Mathf.Clamp01((tick-carrier.liftSince-1+fraction)/(carrier.Rescues ? PullTicks : LiftTicks));
        }
        // A roll call can name the other person once they make contact.
        // An assigned or approaching helper is not a recorded intervention.
        internal bool Helping => Duty==Duty.Carrying || Duty==Duty.Assisting && tending;
        internal string CarePartner => Helping ? patient?.Name : Helper?.Helping==true ? Helper.Name : null;
        public bool Recovered { get; internal set; }
        internal (Site Site,Vector2 Point)? ReturnTo { get; private set; }
        public bool ReturningPatient => ReturnTo.HasValue;
        List<(Person Patient,int Injuries,int Retry)> deferredAid;
        int aidProgressAt, settledInjury=-1;
        bool NeedsPickup => Health==Condition.Unable && settledInjury!=Injuries;
        float aidDistance;
        bool tending, resumeAfterAid, needsInjuryRest, cramped;
        int interruptedOrder = -1, settleOrder = -1, committedUntil;
        int exposedSince=-1;
        int lastClearAdvance;
        Vector2 lastBreakDanger;
        float nextBreakRange;

        float Composure => Laws.Composure(Temper,Experience);
        float RestThreshold => Laws.RestThreshold(Composure,Fatigue,Health==Condition.Injured);
        bool NeedsShelter => Strain>=RestThreshold;
        internal bool UnderPressure => Mobile && Strain>=Laws.Pressure;
        internal bool Shaken => Health is Condition.Injured or Condition.Exhausted || NeedsShelter;
        bool IsMedic => Team.Stats.Human && Team.Stats.Medical;
        bool PairedForAid => patient!=null || Helper!=null;
        internal bool InCare => PairedForAid || Duty==Duty.Evacuated;
        internal bool HasPatient => patient!=null;
        // He tends and carries nobody, and nobody tends him. What an act needs besides stands with the act.
        // Whether he is busy firing or throwing is HandsFree.
        internal bool HandsEmpty => Mobile && !Pinned && !Climbing && !Helping && Helper==null;

        public Person(string name, Section team, Vector2 at, int key, int slot, int replacement=0)
        {
            Name = name;
            Team = team;
            ReportName = team.Stats.Human ? $"{team.Call} · {name}" : team.Call;
            Key = key;
            // Traits follow the squad's own number and the place in it. The key counts through both armies,
            // so drawing them from it gave one side the quicker walkers and the steadier leader every match.
            int mark=slot+7*Mathf.Max(0,team.Id);
            // Strides differ within a squad, yet all squads of a size cover ground alike, and so do two trucks.
            PersonalPace = team.Stats.Human ? .987f+.059f*((slot*3+3)%7-3) : 1;
            Slot = slot;
            CombatTiming=unchecked((ushort)PersonalKit.MixKey((uint)ScanTurn));
            DrawState=PersonalKit.MixKey(unchecked(team.Luck+(uint)(slot+replacement*team.People.Length)));
            Member=team.Stats.Member(slot,team.Equipment);
            Ammo=LoadLimit;
            BlastAmmo=Member.BlastFor(team.Equipment)+team.Stats.ShoulderLoad(team.Equipment,slot);
            if (Member.CarriesLauncher) (Sling,DrawTicks)=(BlastAmmo/2,LauncherSpec.UnslingTicks);
            Kit=PersonalKit.Issue(MemberRole,ScanTurn+replacement*team.People.Length,slot,team.People.Length,team.Stats.RadioSlot);
            Temper = (Disposition)((slot*3 + Mathf.Max(0,team.Id))%5);
            // Sergeants all of them. Field replacements still arrive as recruits.
            Experience = team.Role==Role.Specialist ? Profile.Grades[3].xp :
                slot == 0 ? 38 + mark%19 : 4+mark*11%25;
            Previous = Position = Goal = destination = at;
            Facing = MusterFacing(team.Stats,team.Id,ScanTurn);
            if (team.Vehicle!=null) FitStations();
            if (team.Stats.Helicopter) Flight=new FlightState(team.Vehicle.Airframe);
            NextCheck = ScanTurn%ScanInterval;
            Grenades=GrenadeLoad;
            NextThrow = 34 + CombatTiming*17%73;
        }

        void Spend(int tick)
        {
            Kit=Kit.AfterUse();
            Team.NextReport=Mathf.Min(Team.NextReport,tick+1);
        }

        // Set down beside him for a rest.
        internal void DropPack() => Kit=new PersonalKit(FieldLoad.NoPack,Kit.Issued,Kit.Spent,Kit.CrewPackGroup);

        // Local initiative on a move or a rescue. A stationary observer
        // keeps the smoke in their pocket, even when under pressure.
        void SmokeCover(Battlefield map,int tick)
        {
            if (!UnderFire(tick) || Sheltered || Inside || Building!=null || Team.Isolated ||
                Team.Work!=null || Team.Garrison!=null || tick<DiveUntil || tick<ThrowUntil || tick<FireUntil) return;
            bool helping=Duty==Duty.Assisting && patient is { Health: Condition.Injured or Condition.Unable };
            bool travelling=Walking && Duty is Duty.Moving or Duty.Returning &&
                (BreakingContact || Health==Condition.Injured || NeedsShelter);
            if (!helping && !travelling) return;
            foreach (var cloud in map.Smoke)
                if ((cloud.Center(tick).Ground()-Position).sqrMagnitude<36) return;
            Spend(tick);
            map.AddSmoke(Position.World(map.PhysicalHeight(Position)),tick,Team.Side);
        }

        public bool Accept(Battlefield map, Vector2 at, int number,List<Vector2> column=null)
        {
            if (number < LastOrder) return false;
            if (number==LastOrder && at==Goal && BlockedHere(map.Routes.Tick)) return false;
            if (number==LastOrder && at==Goal && (Duty==Duty.SeekingShelter || Duty==Duty.Resting)) return true;
            if (number > LastOrder)
            {
                localHome=null;
                if (Loading!=Tube.Ready) InterruptLoad(map);
                if (!Team.Stats.Human) face=Vector2.zero;
                retries = nextRegroup = catchUpUntil = 0;
                exposedSince=-1;
                nextBreakRange=0;
                committedUntil=nextCover=0;
                shutCover=null;
                steadyTicks=pauseUntil=moveUntil=fallBackAt=0;
                if (Team.Stats.Human) FireUntil=0;
                regrouped = false;
                bool boarding=Team.Accepted.Purpose==MovePurpose.Board;
                if (patient!=null)
                {
                    // Finish a carry, hands-on treatment or the way to a man of his own squad before a march or boarding.
                    // Another halt or other work still releases on the way, and so does any order on the way to a stranger.
                    // A man out of a lost vehicle, alone and unarmed, lets go of his mate at once.
                    bool finish=(Duty!=Duty.Carrying || LeftHull==null) && ((tending || patient.Team==Team) && (Team.MarchOrder==number || boarding) ||
                        Duty==Duty.Carrying && (boarding || (at-Position).sqrMagnitude>=.02f));
                    if (!SentTo(patient) && (!finish || Team.Work!=null)) Release();
                    else if (pendingFoot) pendingOrder=number;
                }
                if (Health==Condition.Injured && !boarding && Helper?.Duty==Duty.Assisting &&
                    (at-Position).sqrMagnitude>16 && !Helper.tending) Helper.Release();
            }
            LastOrder = number;
            wayShut=-1;
            Goal = Asked = at;
            if (Flight!=null)
            {
                // Word to unload on the way there doesn't start a new leg.
                bool leg=at!=destination || at==Position;
                destination=at;
                Duty=at==Position ? Duty.Waiting : Duty.Moving;
                if (leg) Flight.Departure=Laws.Departure(Vector2.Distance(Position,at),Velocity.magnitude);
                Flight.Land=Team.Accepted.Lands;
                Flight.Home=false;
                return true;
            }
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
            // A repeated march can keep the road he is already walking, including a detour round fire.
            if (column==null && Duty==Duty.Moving && Walking && destination==Goal && !Short && !Stalled && OrdinaryMarch)
            {
                if (pendingFoot) pendingOrder=number;
                return true;
            }
            // Plot the new road immediately, keeping the bend under way until we know where it must come out.
            bool bending=Turning && !retracing && Unbound && !Docking && !Rearward && Team.RunOrder!=number;
            bool accepted=Route(map,Goal,MoveDuty,prepared:column,bending:bending);
            if (bending && (!accepted || !Walking || Docking || !turn.Join(map.Routes,this,Tracked ? rolled : wheels.Rolled))) EndTurn();
            startingOrder=pendingFoot;
            return accepted;
        }

        internal bool OutOfAttack => Team.Accepted.Approach && Health==Condition.Injured;

        internal void EndApproach(Battlefield map)
        {
            // A trip may end between the leader's acceptance and local delivery.
            LastOrder=Team.LastOrder;
            if (Inside)
            {
                // Finish leaving the old building without starting the next leg.
                after=null;
                if (exiting || leaving) Goal=Entrance;
                return;
            }
            if (Walking && Duty==Duty.Moving && Team.Stats.Travel==Travel.Wheel)
            {
                // The bearing was for the place he no longer goes to. Where he comes to a halt he stays as he is.
                Team.ArrivalOrder=-1;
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
            localHome=null;
            Goal=Position;
            if (!retiring && (patient!=null || !Mobile || Duty is Duty.Resting or Duty.SeekingShelter)) return;
            steps.Clear();
            cursor=0;
            pendingFoot=startingOrder=Short=Stalled=false;
            destination=Position;
            Velocity=Vector2.zero;
            if (Mobile) Duty=Duty.Waiting;
        }

        // So close that he takes no other step.
        internal bool StandsAt(Vector2 point) => (Position-point).sqrMagnitude<.02f;

        static bool FootErrand(Duty duty) => duty is Duty.Assisting or Duty.Carrying or Duty.Loading;

        internal bool Digging => Team.Stats.Human && Team.Work is { Type:Works.Trench };

        bool ExactFootStop(Vector2 point,Duty next) =>
            FootErrand(next) || next==Duty.Moving && point==Goal && (OwnPost || Digging || RepairPoint.HasValue);

        bool FarFromMarch => HasMarch && MarchGoal!=default && (MarchGoal-Position).sqrMagnitude>Laws.Square(Skirmish.OpenInterval);
        bool OrdinaryMarch => Team.Stats.Human && OnMarch && !OnLocalStep && !AtTransport && !ExactFootStop(Goal,Duty.Moving);

        void BlockedFootStop(Vector2 point,Duty next)
        {
            steps.Clear();
            // A short errand can end here. A posted walker waits and retries.
            if (FootErrand(next)) { Short=true; return; }
            destination=point;
            heldDuty=next;
            Duty=Duty.Waiting;
            Stalled=true;
        }

        (Vector2 place,OwnStep why)? localHome;
        internal bool OnLocalStep => localHome.HasValue;
        internal OwnStep Aside => localHome is not { } home || RepairPoint.HasValue ? OwnStep.None : home.why;

        // Where he belongs for now. Whoever is stopped on the way belongs where he stands.
        internal Vector2 Place => Short ? Position : Team.Destination;

        // Nobody waits for him where he stands, and no order keeps him there.
        bool FreeToStep(int tick) => !OnLocalStep && CanStepAside(tick) && Grounded && !HoldHere && !InCare &&
            Team.Party<0 && Team.PausedFor==OrderPause.None && Team.Garrison==null &&
            Team.Mission==null && !Team.PendingAssignment.HasValue && !Team.Expects(tick);

        internal bool TakeLocalStep(Battlefield map,Vector2 at,int tick,OwnStep why=OwnStep.Fire,List<Vector2> detour=null,float reach=0)
        {
            if (!FreeToStep(tick) ||
                (at-Place).sqrMagnitude>Laws.Square(Mathf.Max(reach,Skirmish.LocalReach)) || StandsAt(at) ||
                detour==null && !map.Routes.OpenSegment(Position,at,Team.Stats.Travel)) return false;
            if (map.Routes.Game is { } game && (game.StaysAtVehicle(Team) || Team.AwaitingOrder(game.Desk(Team.Side).Units[Team.Id]) ||
                !game.KeepsBlock(Place,at,this))) return false;
            if (Driver!=null ? !map.Routes.ParkingRoom(at,(at-Position).normalized,Driver.Half,Position,true)
                : !map.RoomFor(this,at,reserved:true)) return false;
            localHome=(Goal,why);
            Goal=at;
            if (Route(map,at,Duty.Moving,prepared:detour) && !Short) return true;
            ReturnFromStep(map);
            return false;
        }

        // What he went to look at is no longer there.
        internal void TurnBack(Battlefield map)
        {
            if (Walking && Aside==OwnStep.Look) ReturnFromStep(map);
        }

        void ReturnFromStep(Battlefield map)
        {
            Goal=localHome.Value.place;
            localHome=null;
            Rejoin(map);
        }

        bool Route(Battlefield map, Vector2 point, Duty next, bool replanning=false,List<Vector2> prepared=null,bool trying=false,bool bending=false,Routes.TrackFit fitted=null)
        {
            if (Climbing)
            {
                // An order in mid-air starts at the far foot of the wall.
                destination=point;
                Duty=next;
                cursor=0;
                steps.Clear();
                return true;
            }
            if (pendingFoot && pendingOrder==LastOrder && footDuty==next && point==destination && Walking)
                return true;
            // A new departure cannot inherit the last stride of a completed walk.
            if (!Walking && Team.Stats.Human) Velocity=Vector2.zero;
            WallLink=default;
            bool errand=FootErrand(next);
            bool restart=errand && next!=Duty.Loading && next==Duty && Walking && (point==destination || next==Duty.Carrying);
            bool protectedRescue=restart && trenchRoute;
            // A changed route can be much longer. A congestion retry alone
            // must not restart the progress deadline.
            if (restart && !replanning) aidDistance=float.PositiveInfinity;
            resumeAfterAid=false;
            reversePoint=rearward=null;
            weighGear=leadIn=0;
            // Redirecting a bypass doesn't make the same narrow street fit.
            var shut=turn.Closed;
            bool redirect=!replanning && !trying && Walking && detourFound && shut is { Count:>0 } &&
                plannedAt==map.Routes.RevisionOf(Travel.Wheel) &&
                (shut[^1].at-Position).sqrMagnitude<=Routes.DetourRange*Routes.DetourRange;
            if (!replanning && !trying) turn.SetOut(redirect);
            if (!trying && !bending) EndTurn();
            cursor = 0;
            laneTick=0;
            tailCursor = -1;
            shortestRoute=-1;
            pendingFoot=false;
            startingOrder=false;
            destination = point;
            // Replanning a fallback leg does not make it the ordered station.
            Short = next==Duty.Moving && point!=Goal && OnMarch;
            Stalled = false;
            var mode = Team.Stats.Travel;
            plannedAt = map.Routes.RevisionOf(mode);
            reckoned=detourWalk=0;
            wary=false;
            ++footRequest;
            bool arrived=errand ? Position.Equals(point) : StandsAt(point);
            // A step short is close enough on a march, unless it would leave him outside cover.
            if (!arrived && next==Duty.Moving && point==Goal && (point-Position).sqrMagnitude<AtPostSquared && OrdinaryMarch &&
                (!map.Sheltered(point) || map.Sheltered(Position)) && map.Routes.OpenSegment(Position,point,mode))
                arrived=true;
            if (arrived && (!ExactFootStop(point,next) || map.Routes.Free(point,mode)))
            {
                steps.Clear();
                Duty = next;
                return true;
            }
            if (mode==Travel.Foot)
            {
                detourFound=false;
                if (UseTrenchRoute(map,point,next)) return !Short;
                // A closed bend must stop a protected rescue before it leaves cover.
                if (protectedRescue)
                {
                    steps.Clear();
                    Short=true;
                    return false;
                }
            }
            if (prepared!=null)
            {
                // Refuge and column planning have already checked each leg.
                steps.Clear();
                steps.AddRange(prepared);
                if (fitted!=null) ApplyStop(fitted.Stop);
                else if (mode==Travel.Wheel && !Docking) FitHull(map.Routes);
                Duty=next;
                return true;
            }
            if (mode==Travel.Foot)
            {
                // A pickup can itself fill the gap in a fence. Plan round the
                // parked hull at dispatch, before the file commits to that gap.
                if (Team.Accepted.Purpose==MovePurpose.Board && next==Duty.Moving && !replanning)
                    foreach (var hull in map.Routes.Traffic)
                        if (hull.Parked && hull.BlocksWalk(Position,point) &&
                            map.Routes.Around(Position,point,hull.At,hull.Facing,mode,steps))
                        {
                            Duty=next;
                            return true;
                        }
                if (CanClimb && next is Duty.Moving or Duty.Returning && Team.Accepted.Purpose!=MovePurpose.Board)
                    WallLink=map.Routes.FootCrossing(this,Position,point);
                if (WallLink.Wall!=null && Fears(point)?.Quiet(Position,point)==false) WallLink=default;
                if (WallLink.Wall==null && !replanning && Borrow(map.Routes,point,next))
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
                if (!BayApproach.Route(map.Routes,Position,site,bay,steps,Team.Vehicle)) return false;
                // Keep both the run into the reserved turn and the reverse leg out of lane fitting.
                if (steps.Count>2)
                {
                    var turnIn=steps[^2];
                    steps.RemoveRange(steps.Count-2,2);
                    map.Routes.KeepRight(map,Position,steps,Routes.WreckSize(Team).y);
                    FitHull(map.Routes,fitStop:false);
                    steps.Add(turnIn);
                    steps.Add(bay);
                }
                SetOff(map);
                return true;
            }
            // Leave the line of fire directly when open ground allows. A road bend can lead back to the gun.
            if (Team.Supply is { RoadDanger:true } && map.Routes.Cruise(Position,point,avoidTrench:true))
            {
                steps.Clear();
                steps.Add(point);
            }
            else if ((redirect=redirect && map.Routes.Around(Position,point,shut[^1].at,shut[^1].axis,mode,steps,driver:Driver,closed:shut)) ||
                map.Routes.Plan(Position,point,mode,steps,false,null,Driver))
            {
                // A way round a place he didn't fit past stands: going round the wrecks alone could lead him back into it.
                if (mode==Travel.Wheel && !redirect) map.Routes.RoundWrecks(Position,point,steps,Driver);
                map.Routes.KeepRight(map,Position,steps,Routes.WreckSize(Team).y);
            }
            else
            {
                // Beyond water, wire or tank traps, go as near as the ground allows. A drive the player ordered there keeps
                // the order until the way opens.
                bool ordered=next==Duty.Moving && Team.Destination==point && Team.Accepted.Kind==Intent.Move;
                if (next==Duty.SeekingShelter || !map.Routes.NearestReachable(Position,point,mode,out var near,ordered ? map.Routes.WholeMap : 48) ||
                    !map.Routes.Plan(Position,near,mode,steps,false,null,Driver))
                {
                    if (ordered) ShutOut(map.Routes,Position);
                    return RouteFailed(next);
                }
                Short |= (near-point).sqrMagnitude > 6.25f;
                if (ordered) Team.Destination=near;
                if (ordered && (near-Asked).sqrMagnitude>6.25f) ShutOut(map.Routes,near);
                destination = near;
            }
            FitHull(map.Routes);
            Duty = next;
            SetOff(map);
            return true;
        }

        // The reported weapons that count on the way there, or on the rest of his road, if any do.
        // At the door of a house that is fought for he is past the point of going round its guns. On the way to a wounded man
        // what his squad has seen counts as well, as it did when he weighed that way.
        internal KnownFire Fears(Vector2 to,bool road=false,bool wary=false) => Building is { Contested:true } house && house.BesideDoor(Position) ? null :
            Team.Company?.Known?.For(Team.Stats,Team.Equipment,Injuries,Crew.CabHits,Team.Accepted,Position,to,road ? steps : null,cursor,Team.Id,Team.Stealth,
                Duty==Duty.Assisting ? Team : null,wary);

        // The grid fits a truck. Give this hull its own room along the way and at the end of it. An ordered place that hasn't
        // got it moves, for the player too.
        void FitHull(Routes nav,bool fitStop=true)
        {
            var size=Routes.WreckSize(Team);
            nav.Widen(Position,steps,size.y,Tracked);
            if (fitStop) FitPlace(nav);
            if (Tracked) nav.Sweep(Position,steps,size,new Laws.GroundPace(Hull,GroundLoad),Fears(destination));
            else nav.Iron(Position,steps,size.y);
            if (fitStop) LeadIn(nav);
        }

        // The last waypoints of his road, on the curve that brings him in the way he is to stand.
        int leadIn;
        // Which way that is, where it matters. A machine starts a line from a hull that lies along it (FaceWork).
        Vector2 Bearing => destination!=Goal || LastOrder!=Team.LastOrder ? default : Team.ArrivalOrder==LastOrder ? Team.Heading :
            Team.Work is { Line:true, Metres:0 } line ? (line.Along(1)-line.Along(0)).normalized : default;

        // A crew with a gun and somebody to answer. That comes before how the hull will stand.
        bool Answers(int tick) => Team.Stats.DirectRange>0 && (Target!=null || UnderFire(tick));

        // On wheels nobody turns where he stands. He leaves his road early enough to come round on his lock and stops facing right,
        // over whichever hand is shorter. Without the room for that he turns after he has stopped.
        void LeadIn(Routes nav)
        {
            const float part=20*Mathf.Deg2Rad;
            leadIn=0;
            if (Tracked || Docking || steps.Count==0 || Answers(nav.Tick) || Bearing is var way && way==default) return;
            var last=steps.Count==1 ? Position : steps[^2];
            if (Team.ArrivalOrder!=LastOrder) way=AlongLine(Team.Work,steps[^1]-last);
            if (BattleMath.Angle(steps[^1]-last,way)<5) return;
            // The fixed axle rolls round the centre abreast of it. The middle of the hull, which the road is drawn for, goes round wider
            // and points out of the circle, so it is the axle that has to come off it facing right.
            float bend=Axles.Radius*1.3f, radius=Mathf.Sqrt(bend*bend+Axles.Rear*Axles.Rear), best=float.MaxValue;
            // Straight at the end while the rack unwinds, and twice as far as the axle is behind him: what the hull still points
            // beside its way falls by e over each such length, to a seventh.
            var foot=steps[^1]-way*(Axles.LockSpeed*Axles.MaxRack/WheelSteer.RackRate+2*Axles.Rear);
            var (from,hand,sweep)=(0,0,0f);
            for (int side=-1;side<=1;side+=2)
            {
                var centre=Centre(side);
                var course=Vector2.Perpendicular(foot-centre)*side;
                float rest=0;
                for (int i=steps.Count-2;i>=-1 && rest<40;i--)
                {
                    var at=i<0 ? Position : steps[i];
                    if (i<steps.Count-2) rest+=(steps[i+1]-at).magnitude;
                    float far=(centre-at).magnitude;
                    if (far<=radius) continue;
                    // Straight from there to where that way touches the circle, and round it to the end.
                    float straight=Mathf.Sqrt(far*far-radius*radius);
                    var touch=at+Rotate(centre-at,-side*BattleMath.Asin(radius/far)*Mathf.Rad2Deg)*straight;
                    float round=BattleMath.SignedAngle(touch-at,course)*side*Mathf.Deg2Rad;
                    if (round<0) round+=2*Mathf.PI;
                    // From where he stands he sets off the way he points, or he would be turning already.
                    if (round>1.5f*Mathf.PI || i<0 && Vector2.Dot(touch-at,Facing)<0) continue;
                    float length=straight+round*radius-rest;
                    if (length>=best || !Open(at,centre,round,side)) continue;
                    (best,from,hand,sweep)=(length,i+1,side,round);
                }
            }
            if (hand==0) return;
            var middle=Centre(hand);
            var goal=steps[^1];
            steps.RemoveRange(from,steps.Count-from);
            leadIn=Mathf.CeilToInt(sweep/part)+1;
            for (int i=leadIn-1;i>=0;i--) steps.Add(On(middle,sweep,hand,i));
            steps.Add(goal);

            Vector2 Centre(int side) => foot-way*Axles.Rear+Vector2.Perpendicular(way)*side*bend;

            // The point that many parts of the curve before its end.
            Vector2 On(Vector2 centre,float round,int side,int before) =>
                centre+Rotate(foot-centre,-side*Mathf.Min(round,before*part)*Mathf.Rad2Deg)*radius;

            bool Open(Vector2 at,Vector2 centre,float round,int side)
            {
                for (int i=Mathf.CeilToInt(round/part);i>=0;i--)
                {
                    var next=On(centre,round,side,i);
                    if (!nav.Cruise(at,next,avoidTrench:true)) return false;
                    at=next;
                }
                return nav.Cruise(at,steps[^1],avoidTrench:true);
            }
        }

        // The place he was given, before it moved to where his hull fits.
        internal Vector2 Asked;
        void FitPlace(Routes nav) => ApplyStop(FitPlace(nav,steps));

        (Vector2 at,Vector2 heading)? FitPlace(Routes nav,List<Vector2> path)
        {
            if (Team.Destination!=destination || Team.Accepted.Kind!=Intent.Move) return null;
            bool ordered=Team.ArrivalOrder==LastOrder;
            // Whoever comes to pick somebody up drives right up to him.
            var at=nav.Fit(Routes.WreckSize(Team),Axles,Position,Facing,path,Asked,
                ordered ? Team.Heading : default,out var arrival,unit:Team.Accepted.Purpose==MovePurpose.Board || Team.Bridging ? null : Team);
            return (at,ordered ? Team.Heading : arrival);
        }

        void ApplyStop((Vector2 at,Vector2 heading)? stop)
        {
            if (stop is not { } place) return;
            destination=Goal=Team.Destination=place.at;
            Team.Heading=place.heading;
        }

        // Which layout of the ground shut a driver out of the place he was given, or -1.
        int wayShut=-1;

        void ShutOut(Routes nav,Vector2 end)
        {
            wayShut=nav.RevisionOf(Team.Stats.Travel);
            if (Team.Leader!=this || Team.Reply is not (OrderReply.Acknowledged or OrderReply.Short)) return;
            float by=(Asked-end).magnitude;
            Team.RespondShort(by,$"Stopping {by:F0} m short: no way through");
            Team.NextReport=nav.Tick;
        }

        // The ground has changed since he was shut out. With the way open again he drives on by himself.
        bool WayOpens(Battlefield map)
        {
            var nav=map.Routes;
            if (wayShut<0 || Duty!=Duty.Waiting || Stalled || wayShut==nav.RevisionOf(Team.Stats.Travel) || !nav.Spare ||
                !HasTeamOrder || Team.Accepted.Kind!=Intent.Move || AtAsked) return false;
            wayShut=nav.RevisionOf(Team.Stats.Travel);
            if (!nav.Reachable(Position,Asked,Team.Stats.Travel)) return false;
            Goal=Team.Destination=Asked;
            if (!Route(map,Asked,Duty.Moving)) return false;
            Team.Respond("Way open, moving on",OrderReply.Acknowledged);
            Team.NextReport=nav.Tick;
            return true;
        }

        bool RouteFailed(Duty next)
        {
            steps.Clear();
            Duty=next==Duty.SeekingShelter ? Duty.Resting : Duty.Waiting;
            Short|=next==Duty.Moving && OnMarch;
            if (Short && next==Duty.Moving) ReportShort("way blocked",Team.Field.Routes.Tick);
            return false;
        }

        bool FootRoute(Battlefield map,Vector2 point,Duty next)
        {
            var nav=map.Routes;
            // A post can close during radio delivery, before the walker reaches the cut.
            bool exact=ExactFootStop(point,next);
            if (exact || WallLink.Wall!=null) footEnd=point;
            else if (!nav.Nearest(Position,Travel.Foot,out var start) ||
                !nav.Nearest(point,Travel.Foot,out footEnd) || !nav.Reachable(start,footEnd,Travel.Foot))
            {
                bool ordered=next==Duty.Moving && point==Goal && Team.Accepted.Kind==Intent.Move;
                if (next==Duty.SeekingShelter || !nav.NearestReachable(Position,point,Travel.Foot,out footEnd,ordered ? nav.WholeMap : 48))
                    return RouteFailed(next);
                Short|=(footEnd-point).sqrMagnitude>6.25f;
                destination=footEnd;
            }
            Duty=next;
            footStart=Position;
            yardTail=false;
            if (WallLink.Wall==null && next==Duty.Moving && YardTail(map,footEnd,out var entry))
            {
                yardTail=true;
                footEnd=entry;
            }
            bool? found=nav.PlanFoot(footStart,footEnd,steps,false,walker:this,fire:Fears(footEnd));
            wary=found==true && nav.RoundFire;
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
            pendingSince=nav.Tick;
            footDuty=next;
            nav.Enqueue(this,++footRequest,map);
            face=Vector2.zero;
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
            if (request!=footRequest) return true;
            if (!pendingFoot) return ResumeRound(map);
            if (!AwaitingFootRoute()) return true;
            var nav=map.Routes;
            pendingFoot=false;
            steps.Clear();
            // The queue drains before AidStep can notice a newly blocked entrance.
            if (Passenger is { } carried && InAidReach(map,Position,carried.Position) && RedirectCare(map,tick)) return true;
            // The leader may have finished while this follower was queued.
            int revision=nav.RevisionOf(Travel.Foot);
            if (WallLink.Wall==null && plannedAt==revision && Borrow(nav,destination,Duty)) return true;
            bool resume=plannedAt==revision &&
                (Position==footStart || nav.OpenSegment(Position,footStart,Travel.Foot));
            if (!resume)
            {
                WallLink=default;
                footStart=Position;
                footEnd=destination;
                yardTail=false;
                plannedAt=revision;
            }
            bool? found=nav.PlanFoot(footStart,footEnd,steps,true,resume,this,Fears(footEnd));
            wary=found==true && nav.RoundFire;
            if (!found.HasValue)
            {
                pendingFoot=true;
                steps.Add(Position);
                return false;
            }
            if (!found.Value)
            {
                if (patient!=null && FootErrand(Duty))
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

        // Drivers, and men who have been held up, set off on the shortest road at once.
        void SetOff(Battlefield map)
        {
            if (!Walking) return;
            reckoned=Ride();
            Heed(map);
        }

        // Where known fire has made his road dearer, he keeps to it while he asks for one round that fire. He turns onto
        // the new one if it's worth it.
        void Heed(Battlefield map)
        {
            // Supply checks the road at each dispatch review and stops if there is no safe detour.
            if (Team.Supply is { } line && (line.RoadDanger || line.Stage!=SupplyStage.Waiting)) return;
            var fire=Fears(destination,road:true);
            float cost=fire?.Way(Position,steps,cursor) ?? Ride();
            var nav=map.Routes;
            if (wary && Team.Stats.Human && Duty==Duty.Moving && StepsLeft>1 && !FollowingTrench &&
                runnerCut==null && WallLink.Wall==null && nav.Tick>=detourAt && nav.Tick>=closedUntil &&
                KnownFire.StraightWalk(nav,Position,steps[^1],fire,cost) &&
                nav.ParkedClear(Position,steps[^1],Travel.Foot) && !map.HotAhead(Position,steps[^1],out _))
            {
                cursor=steps.Count-1;
                tailCursor=-1;
                wary=false;
                ++footRequest;
                reckoned=Ride();
                return;
            }
            // A borrowed walk may already be exposed at the first review.
            if (reckoned==0 && !wary && fire!=null && Team.Stats.Human) reckoned=Ride();
            if (KnownFire.Worse(ref reckoned,cost)) nav.Enqueue(this,++footRequest,map,underWay:true);
        }

        // The dispatcher checks a delivery before the truck enters fire. Keep the turn into the bay.
        internal bool SupplyRoad(Battlefield map,KnownFire fire)
        {
            if (!Walking || Team.Accepted.Kind!=Intent.Supply || fire.Quiet(Position,steps,cursor)) return true;
            return Bypass(map.Routes,fire,queued:false)==true && fire.Quiet(Position,bypass,0) &&
                Route(map,destination,Duty,replanning:true,prepared:bypass);
        }

        bool? Bypass(Routes nav,KnownFire fire,bool queued)
        {
            // The last leg into a bay stays as it is.
            int last=steps.Count-(Docking ? 2 : 1);
            if (cursor>last || !queued && fire.Exposed(steps[last])) return false;
            var mode=Team.Stats.Travel;
            // Under way he turns off where he could stop, not where he was when he began to look.
            if (!queued || !nav.Reviewing) footStart=mode==Travel.Foot ? Position :
                TurnSearch.Ahead(Position,steps,cursor,Routes.StoppingDistance(Velocity.magnitude,VehicleLibrary.ServiceBrake));
            bypass ??= new(12);
            bool? found=nav.PlanRound(footStart,steps[last],mode,bypass,fire,Driver,queued);
            if (found!=true) return found;
            if (mode==Travel.Wheel && Vector2.Dot(footStart-Position,Driver?.TravelAxis ?? Facing)>.5f) bypass.Insert(0,footStart);
            if (!nav.OpenSegment(Position,bypass[0],mode,tracked:Tracked)) return false;
            if (last+1<steps.Count) bypass.Add(steps[last+1]);
            // The way he has may lead round somebody who lies on this one.
            return Driver?.ShutByFallen(Position,bypass)!=true;
        }

        bool ResumeRound(Battlefield map)
        {
            // A detour to the destination must not replace the reverse leg out of fire.
            if (!Mobile || !Walking || Fears(destination) is not { } fire) return true;
            // His turn came while he was backing out. Nothing has been answered, so he asks again.
            if (retracing || Driver?.ReverseStop!=null) { reckoned=Ride(); return true; }
            var nav=map.Routes;
            var mode=Team.Stats.Travel;
            var fit=nav.Fitting;
            if (fit==null)
            {
                bool? found=Bypass(nav,fire,queued:true);
                if (found!=true) return found.HasValue;
            }
            else
            {
                if (Driver==null || fit.Revision!=nav.RevisionOf(mode) || Docking) return true;
                if (!nav.Sweep(fit.Start,fit.Line,Routes.WreckSize(Team),new Laws.GroundPace(Hull,GroundLoad),fire,fit)) return false;
                // He kept driving while we fitted the bends. Check the join and price it again from here.
                if (!nav.OpenSegment(Position,fit.Line[0],mode,tracked:Tracked) || Driver.ShutByFallen(Position,fit.Line)) return true;
            }
            var path=fit?.Line ?? bypass;
            // Each change must earn back the extra walk spent going round fire. Braking loses
            // the part of the stopping distance that does not carry him along the new leg.
            float walked=detourWalk, change=0;
            if (mode==Travel.Foot && wary)
            {
                float along=Vector2.Dot(Velocity.normalized,(path[0]-Position).normalized);
                change=walked+Laws.FootStopDistance(Velocity.magnitude)*(1-along);
            }
            // A driver who would have to come round for it loses the time that takes.
            bool back=mode==Travel.Wheel && Rearward;
            if (mode==Travel.Wheel)
            {
                float Round(Vector2 to) => TurnRoad(back ? Position-to : to-Position);
                change=Mathf.Max(0,Round(path[0])-Round(steps[cursor]));
            }
            float dearer=fire.Way(Position,steps,cursor)-KnownFire.Dearer*fire.Way(Position,path,0)-change;
            if (dearer<=0) return true;
            // Nor does he go to and fro for it, unless the way he has is worse than doing that here.
            if (mode==Travel.Wheel && dearer<=TurnSearch.ToAndFro*fire.Pace((int)Position.x,(int)Position.y,0,0)*.01f &&
                !RollsOnto(nav,path,0)) return true;
            if (fit==null && Driver is { Tracked:true } && !Docking && Routes.LongDetour(path.Count))
            {
                fit=nav.Fitting=new Routes.TrackFit { Start=Position,Revision=nav.RevisionOf(mode) };
                fit.Line.AddRange(path);
                nav.Widen(Position,fit.Line,Routes.WreckSize(Team).y,true);
                fit.Stop=FitPlace(nav,fit.Line);
                return false;
            }
            Route(map,destination,Duty,replanning:mode==Travel.Wheel,prepared:path,fitted:fit);
            if (back && Walking) rearward=steps[^1];
            wary=true;
            detourWalk=walked;
            // Review the file when its leader turns. A safe road need not be started again.
            if (this==Team.Leader)
                foreach (var man in Team.People)
                    if (man!=this && man.Walking && man.Duty==Duty && man.LastOrder==LastOrder && !man.pendingFoot)
                        man.Heed(map);
            return true;
        }

        // A station behind a main yard's blocked footprint can make the
        // cross-map search fan out over thousands of near-equal cells. Solve
        // that last turn locally and use the coarse guide for the long leg.
        bool YardTail(Battlefield map,Vector2 point,out Vector2 entry)
        {
            entry=default;
            var layout=map.Layout;
            var home=layout.homes[layout.NearestYard(point)];
            if ((point-home).sqrMagnitude>144 || (Position-home).sqrMagnitude<80*80) return false;
            var nav=map.Routes;
            const Travel foot=Travel.Foot;
            if (!nav.Nearest(home+(Position-home).normalized*11,foot,out entry,4) ||
                nav.OpenSegment(entry,point,foot) || !nav.Reachable(entry,point,foot) || !nav.Reachable(Position,entry,foot)) return false;
            bypass ??= new(12);
            return nav.TryFootDetour(entry,point,bypass) && Routes.WalkLength(entry,bypass)<=38;
        }

        // Share difficult legs, not the guide's final parking spot.
        bool Borrow(Routes nav,Vector2 point,Duty next)
        {
            if (next==Duty.SeekingShelter || Team.Stats.Travel!=Travel.Foot || (Team.People[0]==this && Mobile)) return false;
            var guide = Team.Leader;
            bool exact=ExactFootStop(point,next);
            if (!nav.Free(Position,Travel.Foot) || exact && !nav.Free(point,Travel.Foot)) return false;
            bool marching=OnMarch;
            (int radius,Vector2 end)? blockedEnd=null;
            var fire=Fears(point);
            if (BorrowFrom(nav,point,guide,exact,marching,ref blockedEnd,fire)) return true;
            if (marching)
                foreach (var peer in Team.People)
                    if (peer!=guide && peer!=this && peer.OnMarch &&
                        BorrowFrom(nav,point,peer,exact,true,ref blockedEnd,fire)) return true;
            return false;
        }

        bool BorrowFrom(Routes nav,Vector2 point,Person guide,bool exact,bool marching,ref (int radius,Vector2 end)? blockedEnd,
            KnownFire fire)
        {
            // The guide goes round the fire. Nobody leaves his road where that would lead into it.
            bool Quiet(Vector2 from,Vector2 to) => fire==null || fire.Quiet(from,to);
            if (guide == this || guide.WallLink.Wall!=null || guide.LastOrder != LastOrder || guide.pendingFoot || !guide.Walking ||
                guide.plannedAt!=nav.RevisionOf(Travel.Foot) ||
                (point-guide.destination).sqrMagnitude > 15*15) return false;
            // The point and grid are fixed while trying peers. Only the search radius can change.
            int radius=exact ? 0 : point==guide.destination ? 12 : 3;
            var end=point;
            if (blockedEnd.HasValue && blockedEnd.Value.radius==radius) end=blockedEnd.Value.end;
            else if (!exact && !nav.Nearest(point,Travel.Foot,out end,radius)) return false;
            if (marching && (!blockedEnd.HasValue || !blockedEnd.Value.end.Equals(end)))
            {
                if (nav.Cruise(Position,end,Travel.Foot) && Quiet(Position,end))
                {
                    wary=false;
                    steps.Clear();
                    steps.Add(end);
                    return true;
                }
                blockedEnd=(radius,end);
            }
            var path = guide.steps;
            int entry = -1, exit = -1;
            for (int i = Mathf.Min(path.Count-1,guide.cursor+3); i >= guide.cursor && entry < 0; --i)
                if (nav.OpenSegment(Position,path[i],Travel.Foot) && Quiet(Position,path[i])) entry = i;
            // Around a tight corner followers can see the guide but not
            // its next bend. Use that short connector rather than launching
            // another cross-valley search for each radio recipient.
            bool joinGuide=entry<0 && marching && guide.plannedAt==plannedAt &&
                (guide.Position-Position).sqrMagnitude<12*12 &&
                nav.OpenSegment(Position,guide.Position,Travel.Foot) && Quiet(Position,guide.Position) &&
                nav.OpenSegment(guide.Position,path[guide.cursor],Travel.Foot);
            if (joinGuide) entry=guide.cursor;
            for (int k=0; entry>=0 && entry+k<path.Count && exit<0; ++k)
            {
                int i=marching ? entry+k : path.Count-1-k;
                if (nav.OpenSegment(path[i],end,Travel.Foot) && Quiet(path[i],end)) exit = i;
            }
            if (exit < 0) return false;
            // A sprint out of cover can start at either end of the wall.
            // Don't send the far wing back across the whole squad to join.
            if (marching && Sheltered && Team.Advancing && (path[entry]-Position).sqrMagnitude>36)
            {
                var forward=(end-Position).normalized;
                var side=Vector2.Perpendicular(forward);
                var turn=path[entry]-Position;
                var other=Position-side*Mathf.Sign(Vector2.Dot(turn,side))*5;
                if (Vector2.Dot(turn,forward)<3 && nav.OpenSegment(Position,other,Travel.Foot) &&
                    nav.OpenSegment(other,other+forward*4,Travel.Foot)) return false;
            }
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
            wary=guide.wary;
            // Joining a guide who is already past the fire can cost more than walking over to him.
            return fire==null || fire.Way(Position,steps,0)<=KnownFire.Dearer*(
                fire.Way(guide.Position,path,guide.cursor)+(guide.Position-Position).magnitude);
        }

        public void See(Sighting report)
        {
            NoteVehicle(report);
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
            NoteVehicle(report);
            if (SharedReport==null || report.Supersedes(SharedReport.Value,report.At)) SharedReport=broadcast;
        }

        internal bool HasTeamOrder => LastOrder==Team.LastOrder;
        // A trench order without a free post stops this member at delivery, just like Hold.
        Duty MoveDuty => Team.Party>=0 ? Duty.Returning : Duty.Moving;
        bool HoldHere => HasTeamOrder && (Team.Holding && Team.PausedFor==OrderPause.None || Team.TrenchOrder==LastOrder && MarchGoal==default);
        // Whoever has no order, after a ride or finished work, holds nothing. Neither does he whom the house has no room for.
        internal bool HoldingStation => LastOrder>0 && Team.Accepted.Kind!=null && (Building==null || Housed) &&
            (HasTeamOrder && Team.MarchOrder!=LastOrder || HoldHere);
        const float AidReachSquared=2.38f;
        internal static bool InAidReach(Battlefield map,Vector2 helper,Vector2 casualty) =>
            InAidReach(map,helper,casualty,(casualty-helper).sqrMagnitude);

        static bool InAidReach(Battlefield map,Vector2 helper,Vector2 casualty,float gapSquared) =>
            gapSquared<AidReachSquared && map.Routes.OpenSegment(helper,casualty,Travel.Foot) &&
            (map.CutWeight(helper)<Battlefield.TrenchFloor || map.CutWeight(casualty)<Battlefield.TrenchFloor ||
                TrenchWalk.OnFloor(map,helper,casualty));

        // May he leave what he is doing for a wounded man? This is the only list of reasons, for the squad that sends
        // a helper and for whoever looks around. Nobody goes while he is shot at himself. A medic goes tired and out of
        // a charge as well, anybody else has to be fit for it and keeps going.
        internal bool AvailableForAid(int tick)
        {
            if (!AbleToHelp(tick) || Team.Work!=null || SeekingEntry && Post>=0 && !Inside || !Inside && resumeAfterAid ||
                Duty is not (Duty.Waiting or Duty.Moving or Duty.Holding or Duty.Resting)) return false;
            // Leave a rifle on its target or answering fire. A free squadmate can go instead.
            return !UnderFire(tick) && (IsMedic || !(Ammo>0 && CanShoot) && Fatigue<.85f &&
                !(Duty==Duty.Moving && (Team.RunOrder==LastOrder || Team.Accepted.Approach)));
        }

        // Whether he is in a state to go to anybody at all, by his own choice or when he is sent.
        internal bool AbleToHelp(int tick) => Team.Stats.Human && !(Team.Stats.Unarmed && LeftHull==null) && Team.Party<0 &&
            Health is not Condition.Exhausted && Mobile && Grounded && !AtTransport && HasTeamOrder && tick>=DiveUntil && !Stalled &&
            !PairedForAid && (!Inside || Staying && !Building.Contested && HandsFree(tick));

        // Sent to him by name, he doesn't weigh the way, his post or his work.
        bool SentTo(Person other) => other!=null && Team.Fetch==other;

        // Somebody in a house goes to a man outside or to one who lies in the same house. For one in another house, or on the doorstep
        // of his own, he has to be out in the street first.
        internal bool CanGoTo(Person other) => !Inside || !other.Inside || other.Building==Building && other.Staying;

        // How long it takes him to get there and to be done with him.
        internal float TimeToHelp(Person other) => Laws.AidSeconds(other.WoundSite,other.Health,IsMedic)+
            TimeToAid(other,(other.PlaceFor(this)-Position).sqrMagnitude,out _);

        // Whether a gun he or his side knows of can hit somebody kneeling there, or the one that last fired at him.
        bool InSights(Vector2 at) => Known(at,at)?.Reaches(at)!=null || UnseenGun() is { } gun && SeenFrom(gun,at);

        // Where a squad on its way to him stops, to cover the one who goes on: far enough off not to lie on top of him, near enough to
        // shout, and out of sight of the guns on him. If they see all of that road, as far off as one man goes by himself.
        internal Vector2 StopShort(Vector2 from)
        {
            var nav=Team.Field.Routes;
            var place=Inside ? Entrance : Position;
            var road=nav.KeptRoad;
            if (!nav.Plan(from,place,Travel.Foot,road,false,Known(from,place))) return place;
            float length=Routes.WalkLength(from,road), near=Skirmish.LocalReach/2;
            for (float back=near;back<length;back+=KnownFire.Grain)
                if (Routes.PointAlong(from,road,length-back) is var at && !InSights(at)) return at;
            return Routes.PointAlong(from,road,Mathf.Max(0,length-Skirmish.LocalReach));
        }

        // Where an ambulance stops beside him: within its reach, clear of him, with room for it and if possible out of sight of those guns.
        // If it stands like that already, it stays.
        internal Vector2? BesideFor(Person truck,System.Predicate<Vector2> watched=null)
        {
            watched??=InSights;
            var nav=Team.Field.Routes;
            float room=Routes.WreckSize(truck.Team).magnitude;
            bool Clear(Vector2 at) => (at-Position).sqrMagnitude>=36 && nav.Open(at,room);
            if ((truck.Position-Position).sqrMagnitude<=Laws.Square(Skirmish.AmbulanceReach-1) && !watched(truck.Position)) return truck.Position;
            foreach (bool hidden in new[]{true,false})
                if (nav.NearestReachable(truck.Position,Position,Travel.Wheel,out var at,Skirmish.AmbulanceReach-1,p=>Clear(p) && !(hidden && watched(p)))) return at;
            return null;
        }

        internal float TimeToAid(Person other,float gap,out Vector2 start)
        {
            float toExit=0;
            start=Position;
            if (Inside)
            {
                if (other.Inside && CanGoTo(other)) return Mathf.Max(0,Along(other).far-CarryReach)/IndoorPace;
                // Use the actual exit, including the brink of a bunker or a post's own way out of rubble.
                System.Span<int> route=stackalloc int[Building.LongestCourse];
                int n=Out(route);
                var from=Tread;
                foreach (int mark in route[..n])
                {
                    var to=Building.StopAt(mark);
                    toExit+=Structure.Between(from,to)/IndoorPace;
                    from=to;
                }
                start=from.Ground();
                gap=(start-(other.Inside ? other.Entrance : other.Position)).sqrMagnitude;
            }
            // AidStep checks the open segment and trench floor again before either hand can reach.
            return toExit+Mathf.Max(0,Mathf.Sqrt(gap)-Mathf.Sqrt(AidReachSquared))/FreePace;
        }

        // Where a helper goes for him: to him, or to the door through which he pulls him out if he can't get in.
        internal Vector2 PlaceFor(Person helper) => Inside && !(helper.Inside && helper.CanGoTo(this)) ? Entrance : Position;

        // The part of what he can save that it costs to go to him, from none up to one, when it isn't worth it. The side and
        // his own squad know where the enemy is. A gun nobody has made out counts by its rounds: where one came in t seconds ago,
        // the next is due after as long again, unless smoke, a wall or a trench hides the way and the place from there.
        // Whoever is hit before he is done saves nobody. Whoever leaves a house for him goes the same
        // way back to his window. Without a road he runs straight.
        float AidRisk(Person other,Vector2 start,float walk,int tick,List<Vector2> road=null)
        {
            if (Inside && other.Inside) return 0;
            var place=other.PlaceFor(this);
            bool covered=Inside || Sheltered, down=other.Health==Condition.Unable;
            float gap=(place-Position).sqrMagnitude;
            float seconds=Laws.AidSeconds(other.WoundSite,other.Health,IsMedic);
            var fire=Known(start,place);
            float hits=0, open=0, ways=Inside ? 2 : 1, length=0;
            // From afar three looks along the straight way will do. The road itself is looked at as finely as the map of danger is.
            int looks=3;
            if (road!=null)
            {
                length=Routes.WalkLength(start,road);
                walk=length/FreePace;
                looks=Mathf.Max(looks,(int)(length/KnownFire.Grain));
            }
            if (covered || gap>=AidReachSquared)
            {
                // Nobody leaves for a place that a gun they know of can hit now.
                if (fire?.Reaches(place)!=null) return 1;
                (Vector2 At,float Eye)? gun=null;
                int last=-1;
                Note(other.Team);
                if (other.Team!=Team) Note(Team);
                void Note(Section squad)
                {
                    foreach (var mate in squad.People)
                    {
                        int shot=Mathf.Max(mate.shotTick,Mathf.Max(mate.LastImpact,mate.InjuryIndoors ? -1 : mate.InjuryTick));
                        // A burst nobody saw fired came down where it went off.
                        bool line=shot==mate.shotTick;
                        (Vector2 At,float Eye) from=line ? mate.shotFrom : (mate.danger,1.6f);
                        if (shot<=last || from.At==default) continue;
                        bool seen=SeenFrom(from,place);
                        float share=0;
                        for (int i=1;i<=looks;i++)
                        {
                            float part=i/(looks+1f);
                            if (SeenFrom(from,road==null ? Vector2.Lerp(start,place,part) : Routes.PointAlong(start,road,length*part))) share+=1f/looks;
                        }
                        if (!seen && share==0) continue;
                        (last,open)=(shot,share);
                        if (seen && line) gun??=from;
                    }
                }
                // With a gun on him he is fetched out of its sight, never treated there.
                if (gun is { } at)
                {
                    if (HoldHere || !down || (tick+other.ScanTurn)%14!=0 ||
                        Team.Field.CoverBy(place,Team.Side,at.At,HiddenFrom(at)) is not { } cover) return 1;
                    seconds=LiftTicks*Skirmish.Step+Vector2.Distance(place,cover)/(FreePace*CarryPace);
                }
                // Out of its sight only the way counts.
                else seconds=0;
                if (last>=0) hits=(open*walk*ways+seconds)/(Mathf.Max(1,tick-last)*Skirmish.Step);
            }
            return Weigh(other,start,place,fire,hits,seconds,covered,road);
        }

        // The same for the player before he sends him, by nothing but what headquarters has been told: a gun nobody has reported stays
        // out of it, whomever it has hit.
        internal float KnownRisk(Person other,Vector2 start,Vector2 place,KnownFire fire,List<Vector2> road)
        {
            bool covered=Inside || Sheltered, away=covered || (place-Position).sqrMagnitude>=AidReachSquared;
            if (away && fire.Reaches(place,shown:true)!=null) return 1;
            // A man fetches him out of what little is left of their sight. A vehicle stands there until he is done.
            bool stays=!away || Team.Vehicle!=null;
            return Weigh(other,start,place,fire,0,stays ? Laws.AidSeconds(other.WoundSite,other.Health,IsMedic) : 0,covered,road);
        }

        float Weigh(Person other,Vector2 start,Vector2 place,KnownFire fire,float hits,float seconds,bool covered,List<Vector2> road)
        {
            // A dressing can wait for a safe place, so for that the whole danger counts, not only what is worse than here.
            hits=Mathf.Max(hits,fire?.Hits(start,place,seconds,covered || other.Mobile,Team.People.Length,Inside ? 2 : 1,road) ?? 0);
            // Untreated, a fallen man is lost, and a walking wounded man goes down at the next hit. Whoever is hit out there lies
            // there like him.
            float saved=(other.Health==Condition.Unable ? 1 : Laws.LostPerHit)*BattleMath.Exp(-hits);
            return Mathf.Min(1,hits/saved);
        }

        System.Predicate<Vector2> HiddenFrom((Vector2 At,float Eye) gun) => p=>!SeenFrom(gun,p);
        System.Predicate<Vector2> CrawlCover(Battlefield map,(Vector2 At,float Eye) gun) =>
            p=>!SeenFrom(gun,p) && map.Routes.OpenSegment(Position,p,Travel.Foot);

        // Whether somebody kneeling there would be in front of that gun. A low wall stops a rifle, not a cannon that looks over it.
        internal bool SeenFrom((Vector2 At,float Eye) gun,Vector2 at) =>
            Team.Field.ClearSight(gun.At,gun.Eye,at,Skirmish.BodyHeight(Team.Field,at,true,Stance.Crouch));

        // Where the last round at him came from, as long as he lies in front of it.
        internal (Vector2 At,float Eye)? UnseenGun() => shotTick>=0 && SeenFrom(shotFrom,Position) ? shotFrom : null;

        internal KnownFire Known(Vector2 from,Vector2 to) => Team.Company?.Known?.For(Team.Stats,Team.Equipment,0,0,default,from,to,squad:Team);

        internal bool OnWayTo(Person other) => Inside!=other.Inside || !Inside && !Dragging && (other.Position-Position).sqrMagnitude>=AidReachSquared;

        internal bool TooDear(Person other,int tick)
        {
            var place=other.PlaceFor(this);
            float walk=TimeToAid(other,(place-Position).sqrMagnitude,out var start);
            if (Inside && Known(start,place)?.Reaches(place)!=null) return true;
            // The way back out of a gun's sight is looked at anew every .7 seconds.
            return (tick+other.ScanTurn)%14==0 && AidRisk(other,start,walk,tick,RoadTo(other,start,place))>=1;
        }

        // The road he would leave his cover for, or null if he is out in the open already or needn't go outside.
        List<Vector2> RoadTo(Person other,Vector2 start,Vector2 place)
        {
            if (Inside ? other.Inside : !Sheltered) return null;
            var nav=Team.Field.Routes;
            var road=nav.KeptRoad;
            if (!nav.Plan(start,place,Travel.Foot,road,false,Known(start,place))) road.Add(place);
            return road;
        }

        // Whom to help is settled by how far off they are. Before he leaves cover he looks at the road he would really have to run, there and
        // back. As long as that costs more than it saves, or somebody is in his way to the door, he stays and looks again every .7 seconds.
        internal void SetOutFor(Battlefield map,Person other,int tick)
        {
            var place=other.PlaceFor(this);
            float walk=TimeToAid(other,(place-Position).sqrMagnitude,out var start);
            var road=RoadTo(other,start,place);
            if (road==null || AidRisk(other,start,walk,tick,road)<1) Assist(map,other,tick:tick);
            if (road!=null && patient!=other) DeferAid(other,tick,14);
        }

        internal bool DressingWaits(Person other,int tick) => !IsMedic && (InContact(tick) || other.InContact(tick));

        // Whoever can still stop an enemy on foot fights first when that one, at a run, would be on him before he is done. A medic
        // leaves that to the rifles.
        bool FightsFirst(Person other,float walk,int tick) => !IsMedic && Ammo>0 && RecentReport(tick) is { ByEar:false } foe && foe.Stats.Human &&
            (foe.Position-Position).sqrMagnitude<Laws.Square((walk+Laws.AidSeconds(other.WoundSite,other.Health,false))*(foe.Stats.Speed+RunBonus));

        // Lower is better. The fallen come first, the bleeding ones before the rest, then the walking wounded. A squad knows where its own men are, and
        // whoever is in the same house as he is counts as one of them. Whoever looks around still checks sight before
        // committing. A fallen man in a house can also be pulled out through the door by one of his squad.
        internal float AidCost(Person other,float gap,int tick)
        {
            if (other.Inside && !Inside) gap=(other.Entrance-Position).sqrMagnitude;
            bool own=other.Team==Team || LeftHull!=null && other.LeftHull==LeftHull || Inside && other.Inside, near=gap<AidReachSquared, down=other.Health==Condition.Unable;
            if (other.PairedForAid || other.Recovered || other.Scrapped || !other.Grounded || other.Team.Safe || !other.Team.Stats.Human ||
                other.Inside && other.Health==Condition.Dead ||
                (!other.Inside ? other.Building!=null && other.Mobile : Inside ? other.Building!=Building || !other.Staying :
                    !own || !down || other.Building.Contested) ||
                AidDeferred(other,tick) || !near && (HoldHere || !own && HoldingStation)) return float.PositiveInfinity;
            // His own order comes before a stranger, and so does the block his squad holds. Further off than a shout carries,
            // the man has people of his own who are nearer.
            if (!own && (gap>Laws.Square(Skirmish.LocalReach) || Walking && !(IsMedic && down) ||
                Team.Field.Routes.Game?.KeepsBlock(Team.Destination,other.Position,this)==false)) return float.PositiveInfinity;
            if (other.Health==Condition.Dead)
                return IsMedic && !HoldingStation && gap<144 ? 1024+gap : float.PositiveInfinity;
            // Riflemen keep watch until both are out of contact, even at neighbouring windows.
            if (!down && (other.Health!=Condition.Injured || Walking || other.Duty==Duty.SeekingShelter ||
                !IsMedic && (!own || OnMarch) || DressingWaits(other,tick) ||
                other.Walking && (gap>16 || other.UnderFire(tick)))) return float.PositiveInfinity;
            float walk=TimeToAid(other,gap,out var start);
            float cost=!down ? 512+walk : other.Tied<1 ? Laws.RescueCost(other.AidLeft,walk,IsMedic) : 384+walk;
            if (float.IsInfinity(cost)) return cost;
            if (FightsFirst(other,walk,tick)) return float.PositiveInfinity;
            float risk=AidRisk(other,start,walk,tick);
            return risk<1 ? cost/(1-risk) : float.PositiveInfinity;
        }

        bool CanPickUp(Person other) => other.NeedsPickup && !HoldingStation && other.Aid==0;

        (Site Site,Vector2 Point)? Evacuation(Battlefield map,Person other)
        {
            if (!IsMedic || HoldingStation || Team.Company==null) return null;
            var care=Skirmish.CareDestination(map,Team.Company,other.Position);
            return care is { } ward && Skirmish.NearPlace(Team.Destination,ward.Point) ? care : null;
        }

        // Where a fallen man is dragging himself, until somebody has hold of him.
        Vector2? crawlTo;
        internal bool Crawled { get; private set; }

        // Hit in an arm or a leg he doesn't wait under the gun. Once the burst has passed he crawls behind the nearest thing that
        // hides him, if he gets there before he loses consciousness.
        void CrawlAway(Battlefield map,int tick)
        {
            Velocity=default;
            if (WoundSite==Laws.Wound.Junction || Unconscious || !Grounded || Duty==Duty.Evacuated || Helper?.Helping==true)
            {
                crawlTo=null;
                return;
            }
            if (Inside) crawlTo=null;
            float pace=FreePace*CrawlPace*Laws.WoundedPace;
            if (crawlTo==null)
            {
                if ((tick-Mathf.Max(InjuryTick,LastImpact))*Skirmish.Step<Laws.RefreshSeconds) return;
                // Out of it and alone, he ties off the wound himself until somebody comes. Where he hasn't crawled he only stops
                // the bleeding and lies there: whoever cleared the place doesn't find him behind them again.
                if (Crawled && !Inside) Dress(this,tick);
                else if (Tied<1) Tied+=Skirmish.Step/Laws.AidSeconds(WoundSite,Condition.Unable,false,true);
                if (Inside || !Downed || (tick+ScanTurn)%14!=0 ||
                    (Known(Position,Position)?.Reaches(Position) ?? UnseenGun()) is not { } gun ||
                    map.CoverBy(Position,Team.Side,gun.At,CrawlCover(map,gun)) is not { } cover ||
                    Vector2.Distance(Position,cover)>pace*Skirmish.Step*(Laws.LossTicks(WoundSite,Laws.UnresponsiveLoss)-Bleeding)) return;
                crawlTo=cover;
            }
            var next=Vector2.MoveTowards(Position,crawlTo.Value,pace*Skirmish.Step);
            if (!ClearStep(Position,next,map.Routes) || !map.StepClear(this,next)) { crawlTo=null; return; }
            Velocity=(next-Position)/Skirmish.Step;
            Stance=Stance.Prone;
            Crawled=true;
            Position=next;
            TurnOnFoot(Velocity);
            if (Position==crawlTo) crawlTo=null;
        }

        // Go and see to him. Whether he may and whom he goes to has been settled (AvailableForAid, AidCost).
        public void Assist(Battlefield map, Person other,Vector2? returnTo=null,int tick=0)
        {
            if (!Grounded || !other.Grounded) return;
            if (Inside) { AssistInside(other,tick); return; }
            (Site Site,Vector2 Point)? handoff=null;
            if (!other.Mobile)
            {
                if (returnTo is Vector2 point) handoff=(null,point);
                else if (other.NeedsPickup || other.Health==Condition.Dead) handoff=Evacuation(map,other);
            }
            var place=other.PlaceFor(this);
            bool contact=InAidReach(map,Position,place);
            if ((!contact && !map.Routes.Reachable(Position,place,Travel.Foot)) ||
                (other.Health==Condition.Dead && (!handoff.HasValue ||
                    returnTo.HasValue && !map.Routes.Reachable(other.Position,returnTo.Value,Travel.Foot))))
            {
                DeferAid(other,tick);
                return;
            }
            if (!ReachPatient(map,other,contact ? Position : place,tick)) return;
            patient = other;
            aidProgressAt=tick;
            aidDistance=float.PositiveInfinity;
            ReturnTo=handoff;
            patient.Helper = this;
        }

        static bool RetryPending(in (Person Patient,int Injuries,int Retry) entry,int tick) =>
            tick<entry.Retry && entry.Patient.Injuries==entry.Injuries && !entry.Patient.Recovered;

        // Two blocked patients must not alternate forever ahead of a reachable one.
        internal bool AidDeferred(Person other,int tick)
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

        bool ReachPatient(Battlefield map,Person other,Vector2 at,int tick)
        {
            if (Route(map,at,Duty.Assisting) && !Short) return true;
            DeferAid(other,tick);
            Rejoin(map);
            return false;
        }

        // A break in the fire needn't send the same rifleman straight back. A new wound cancels the wait.
        internal void DeferAid(Person other,int tick,int wait=160)
        {
            deferredAid??=new();
            deferredAid.Add((other,other.Injuries,tick+wait));
            if (patient==other) Release();
        }

        void FailedRescueLeg(Battlefield map,int tick)
        {
            // A blocked evacuation needn't interrupt care at the pickup point.
            if (Duty==Duty.Carrying && patient.Health==Condition.Unable && InAidReach(map,Position,patient.Position)) EndCarry();
            else DeferAid(patient,tick);
        }

        bool GoingToCover => Dragging && ReturnTo is { } care && destination!=care.Point;

        bool CoveredPatient(Battlefield map,int tick) =>
            map.RefugeGround(patient.Position,out _,out bool floor,Team.Side) && CoveredHere(map,patient.Position,tick,floor);

        // A station is the final handoff. While exposed, use the same short drag as a squadmate.
        bool CarryToCover(Battlefield map,int tick,bool underFire,(Vector2 At,float Eye)? gun=null)
        {
            var refuge=map.Refuge(this,tick,out var path,pickup:true,gun:gun);
            // A station that is no further than the cover is where he goes.
            if (ReturnTo is { } care && (care.Point-Position).sqrMagnitude<=(refuge-Position).sqrMagnitude) return false;
            if (refuge==Position) return false;
            // Where he was shot nobody kneels down to bandage him, however long the way.
            if (gun.HasValue) return StartCarry(map,refuge,tick,true,path);
            if (!Skirmish.NearPlace(Team.Destination,refuge)) return false;
            // Out in the open either way. A drag that takes longer than the whole treatment only leaves him there longer.
            float way=path!=null ? Routes.WalkLength(Position,path) : Vector2.Distance(Position,refuge);
            return LiftTicks*Skirmish.Step+way/(FreePace*CarryPace)<Laws.CareSeconds(patient.WoundSite,IsMedic) &&
                StartCarry(map,refuge,tick,underFire,path);
        }

        // He goes on bleeding on the way, so the way and the first pressure at its end have to fit into the blood he has left.
        bool LastsTheWay() => patient.Health!=Condition.Unable || float.IsFinite(Laws.RescueCost(patient.AidLeft,
            LiftTicks*Skirmish.Step+(Walking ? Remaining()/(FreePace*CarryPace) : 0),IsMedic));

        bool StartCarry(Battlefield map,Vector2 point,int tick,bool drag,List<Vector2> refugePath=null)
        {
            if (!Route(map,point,Duty.Carrying,prepared:refugePath) || Short || !LastsTheWay()) return false;
            if (patient.Duty!=Duty.Evacuated || Dragging && !drag)
            {
                liftSince=-1;
                liftSpot=LiftSpot(map,Walking && !pendingFoot ? steps[cursor] : point);
            }
            patient.Duty=Duty.Evacuated;
            patient.Blast=default;
            aidDistance=float.PositiveInfinity;
            aidProgressAt=tick;
            Dragging=drag;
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
            bool keepLeg=GoingToCover;
            ReturnTo=Evacuation(map,patient);
            if (Duty!=Duty.Carrying || keepLeg) return false;
            if (ReturnTo is { } alternate && StartCarry(map,alternate.Point,tick,Dragging)) return true;
            FailedRescueLeg(map,tick);
            return true;
        }

        void StopAidRoute()
        {
            liftSince=-1;
            Dragging=pendingFoot=startingOrder=Stalled=Short=false;
            steps.Clear();
            cursor=0;
            Velocity=Vector2.zero;
        }

        void EndCarry(bool atCover=false)
        {
            if (!atCover) ReturnTo=null;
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
                Duty = Inside ? Duty.Holding : Duty.Waiting;
                StopAidRoute();
            }
            if (Rescues)
            {
                // Let go halfway, he slides out and lies at the door.
                LeftHull.Rescuer=null;
                patient.Position=liftSpot;
            }
            patient.Helper = null;
            patient = null;
            ReturnTo=null;
            tending=false;
        }

        // Commit to one shoulder before circling the patient. Choosing again
        // from the next cell can reverse the turn on every step.
        Vector2 LiftSpot(Battlefield map,Vector2 exit)
        {
            var at=patient.Position;
            var forward=(exit-at).normalized;
            for (int i=0;i<16;i++)
            {
                var spot=at+Rotate(forward,Production.Spread(i)*22.5f)*CarryReach;
                if (InAidReach(map,spot,at) && ClearStep(Position,spot,map.Routes) &&
                    KeepsTrench(map,spot) && map.StepClear(this,spot)) return spot;
            }
            return Position;
        }

        // A prone body can block the arc even when the shoulder itself is free.
        internal void YieldAtPickup(Vector2 at)
        {
            if (liftSince<0 && Vector2.Dot(at-Position,Velocity)<0) liftSpot=at;
        }

        bool LiftPatient(Battlefield map,int tick)
        {
            if (liftSince>=0 && tick-liftSince>=LiftTicks) return false;
            if (pendingFoot) return true;
            var at=patient.Position;
            var forward=((Walking ? steps[cursor] : destination)-at).normalized;
            if (liftSince<0)
            {
                var radial=Position-at;
                var spot=liftSpot;
                if (radial.sqrMagnitude>.04f && Vector2.Dot(radial.normalized,spot-at)<CarryReach*.5f)
                {
                    var angle=BattleMath.SignedAngle(radial,spot-at);
                    spot=at+Rotate(radial.normalized,Mathf.Sign(angle)*45)*CarryReach;
                }
                // If the bank or another man cuts off the arc, lift on this side.
                var next=Vector2.MoveTowards(Position,spot,CarryStep);
                if ((liftSpot-Position).sqrMagnitude>=.0025f && InAidReach(map,next,at) &&
                    ClearStep(Position,next,map.Routes) && KeepsTrench(map,next) && map.StepClear(this,spot))
                {
                    Velocity=(next-Position)/Skirmish.Step;
                    Position=next;
                    TurnOnFoot(Velocity);
                    return true;
                }
                liftSince=tick;
            }
            Velocity=default;
            Stance=Stance.Crouch;
            TurnOnFoot(tick-liftSince<LiftTicks/2 ? at-Position : forward);
            return true;
        }

        // Hands on, outdoors and in a house alike.
        void Tend(int tick)
        {
            Duty=Duty.Assisting;
            tending=true;
            var delta=patient.Position-Position;
            if (delta.sqrMagnitude > .016f) TurnOnFoot(delta);
            // A downed patient misses nearby impacts. Keep the helper's
            // remaining pressure at contact, never restart it on recovery.
            patient.RestUntil=Mathf.Max(patient.RestUntil,pressureUntil);
            Dress(patient,tick);
            // Credit the work already in hand this tick before breaking off to answer fire.
            if (patient?.Health==Condition.Injured && DressingWaits(patient,tick)) DeferAid(patient,tick);
        }

        void Dress(Person treated,int tick)
        {
            bool self=treated==this, medical=!self && IsMedic;
            if (!Skirmish.BeginFieldAid(treated,tick,medical)) return;
            if (treated.NeedsPickup) treated.settledInjury=treated.Injuries;
            float amount=Skirmish.Step/Laws.AidSeconds(treated.WoundSite,treated.Health,medical,self);
            if (!self && !medical && treated.Health==Condition.Injured && treated.Aid==0 && Kit.Carried==Special.Dressing)
            {
                Spend(tick);
                amount+=Laws.DressingCredit;
            }
            treated.ReceiveAid(amount,this,tick);
            if (treated.Health!=Condition.Fit) return;
            if (self) Spend(tick);
            else Experience+=16;
        }

        bool AidStep(Battlefield map,int tick)
        {
            // A new bank or wall can split a pair even while the route ahead stays open.
            var place=patient.PlaceFor(this);
            float gap=(place-Position).sqrMagnitude;
            bool together=InAidReach(map,Position,place,gap);
            if (Duty==Duty.Carrying && !together)
            {
                DeferAid(patient,tick);
                return true;
            }
            // On Hold he can only give hands-on care. Somebody on his way into a house needn't be followed at all.
            bool sent=SentTo(patient);
            if (Team.Work!=null && !sent || (patient.Inside ? patient.Mobile || patient.Building.Contested : !together && patient.Building!=null) ||
                !together && !sent && (HoldHere || HoldingStation && patient.Team!=Team))
            {
                Release();
                return false;
            }
            // Being carried does not count as progress along a blocked route.
            bool contact=Duty!=Duty.Carrying && together;
            if (contact && patient.Inside)
            {
                patient.Eject(map,tick);
                return true;
            }
            if (contact) aidProgressAt=tick;
            else if (Walking && !pendingFoot)
            {
                float distance=Remaining();
                if (distance<aidDistance-.5f) { aidDistance=distance; aidProgressAt=tick; }
            }
            if (!pendingFoot && !contact && (tick-aidProgressAt>240 || Short || Stalled))
            {
                FailedRescueLeg(map,tick);
                return patient!=null;
            }
            bool approaching=Duty==Duty.Assisting && Walking && (place-destination).sqrMagnitude<=1;
            if (patient.Team.Safe || patient.Health is Condition.Fit or Condition.Exhausted)
            {
                Release();
                return false;
            }
            if (RedirectCare(map,tick,contact)) return true;
            if (!ReturningPatient && patient.Health==Condition.Dead)
            {
                DeferAid(patient,tick);
                return true;
            }
            bool fire=UnderFire(tick) || patient.UnderFire(tick);
            if (Duty == Duty.Carrying)
            {
                if (ReturnTo is { } station && patient.NeedsPickup && fire!=Dragging)
                {
                    if (fire && !CoveredPatient(map,tick))
                    {
                        if (CarryToCover(map,tick,true)) return true;
                        Dragging=true; // No refuge within reach. Stay low on the way to care.
                    }
                    else if (!fire && !StartCarry(map,station.Point,tick,false))
                    {
                        FailedRescueLeg(map,tick);
                        return true;
                    }
                }
                if (!LastsTheWay())
                {
                    EndCarry(); // The way takes longer than he thought. Dress him here.
                    return true;
                }
                if (LiftPatient(map,tick)) return true;
                var before=Position;
                if (Walking) TravelStep(map,tick);
                if (Short || Stalled)
                {
                    FailedRescueLeg(map,tick);
                    return true;
                }
                if (Walking && Position==before) return true;
                var trailing = Position-Facing*CarryReach;
                // At a narrow entrance the patient can still be on the bank. Once
                // both are sheltered, leave him there even if the carrier turns.
                if (!Walking)
                {
                    var here=patient.Position;
                    bool shortOfCover=!GoingToCover && ReturnTo?.Site is Site ward
                        ? !Skirmish.InCareRange(Team.Company,ward,here,out _)
                        : (!ReturningPatient || GoingToCover) && map.RefugeGround(Position,out _,out bool floor,Team.Side) &&
                            (!map.RefugeGround(here,out _,out bool behind,Team.Side) || floor && !behind ||
                             !CoveredHere(map,here,tick,behind));
                    trailing=shortOfCover ? Position : here;
                }
                // The passenger can enter from the bank. Once on the floor,
                // keep both the trailing offset and the swept step inside it.
                bool Clear(Vector2 from,Vector2 to) => trenchRoute && map.CutWeight(from)>=Battlefield.TrenchFloor
                    ? TrenchWalk.Open(map,from,to) : map.Routes.OpenSegment(from,to,Travel.Foot);
                bool paired=trenchRoute ? Clear(Position,trailing) : InAidReach(map,Position,trailing);
                if (!paired || !Clear(patient.Position,trailing))
                {
                    if (Clear(patient.Position,Position)) trailing=Position;
                    else if (Clear(patient.Position,before) && Clear(Position,before)) trailing=before;
                    else
                    {
                        FailedRescueLeg(map,tick);
                        return true;
                    }
                }
                // A sharp turn or a narrow set-down must not swing the patient
                // through a whole body length in one simulation step.
                patient.Position=Vector2.MoveTowards(patient.Position,trailing,CarryStep);
                patient.Facing = Facing;
                if (!Walking && patient.Position==trailing)
                {
                    bool delivered=ReturnTo is { } care && Duty==Duty.Carrying && !Short && !Stalled &&
                        (patient.Position-care.Point).sqrMagnitude<16 &&
                        (care.Site==null || Skirmish.InCareRange(Team.Company,care.Site,patient.Position,out _));
                    if (ReturningPatient && patient.Health==Condition.Dead)
                    {
                        patient.Recovered=delivered;
                        if (patient.Recovered)
                        {
                            patient.SetInjuryCue();
                            Release();
                        }
                        else DeferAid(patient,tick);
                        return true;
                    }
                    if (delivered) patient.SavedBy(this,tick,BattleCause.Evacuation);
                    EndCarry(atCover:GoingToCover && !delivered);
                }
                return true;
            }
            if (contact)
            {
                Velocity=Vector2.zero;
                if (!HoldHere && !patient.Inside && patient.Health!=Condition.Dead && (!tending || tick%14==ScanTurn%14))
                {
                    var on=Known(patient.Position,patient.Position)?.Reaches(patient.Position);
                    if ((on ?? patient.UnseenGun()) is { } gun)
                    {
                        if (!patient.Mobile && CarryToCover(map,tick,true,gun)) return true;
                        // Sent to him, he sees to him where he lies. Turning back only makes the next one run the same way.
                        if (on.HasValue && !sent)
                        {
                            DeferAid(patient,tick);
                            return true;
                        }
                    }
                }
                bool pickup=CanPickUp(patient);
                if (pickup && !ReturningPatient) ReturnTo=Evacuation(map,patient);
                bool exposed=pickup && !CoveredPatient(map,tick);
                if (exposed && (fire || !ReturningPatient) && CarryToCover(map,tick,fire)) return true;
                if (ReturnTo is { } handoff)
                {
                    if (StartCarry(map,handoff.Point,tick,fire && exposed)) return true;
                    ReturnTo=null;
                    if (patient.Health==Condition.Dead)
                    {
                        DeferAid(patient,tick);
                        return true;
                    }
                    if (exposed && !fire && CarryToCover(map,tick,false)) return true;
                }
                // Either carry route can fail immediately and leave us helping here.
                StopAidRoute();
                Tend(tick);
                return patient!=null;
            }
            if (tick%14 == ScanTurn%14 && !approaching)
            {
                // A nearby walker can return to the rendezvous. Keep the
                // existing progress deadline without routing into a wall.
                if (!Walking && patient.Mobile && gap<16 &&
                    !map.Routes.Reachable(Position,place,Travel.Foot)) return false;
                ReachPatient(map,patient,place,tick);
            }
            return false;
        }

        public void ReceiveAid(float amount,Person provider=null,int tick=-1)
        {
            if (!Team.Stats.Human || !Grounded || provider is { Grounded:false } ||
                (Health != Condition.Injured && Health != Condition.Unable)) return;
            Aid += amount;
            if (Aid < 1) return;
            SavedBy(provider,tick,BattleCause.Treatment);
            woundedBy=default;
            if (Health==Condition.Unable) Fatigue=Mathf.Max(Fatigue,Laws.BloodLoss(WoundSite,Bleeding));
            Health = Health == Condition.Unable ? Condition.Injured : Condition.Fit;
            SetInjuryCue();
            Bleeding = 0;
            Aid = 0;
            if (Health==Condition.Injured) Helper?.EndCarry();
            // Out of danger, he waits for his dressing while his comrade fights.
            if (Health==Condition.Fit || Helper?.DressingWaits(this,tick)==true) Helper?.Release();
            Duty = !Inside ? Duty.Resting : AtPost ? Duty.Holding : Duty.Moving;
            // A walking casualty may have rested before the final dose.
            needsInjuryRest=!Inside;
            if (Inside) nextResponse=0;
            else
            {
                // The helper can finish after the patient's turn.
                RestAfterInjury();
                Stance=Stance.Prone;
            }
            NextCheck=0;
            StopAidRoute();
        }

        // Resting after a wound. `React` decides how he does it, for it knows his cover and the fire on him.
        bool Recovering => Duty==Duty.Resting && !Inside && (Helper!=null || needsInjuryRest);

        void RestAfterInjury()
        {
            // A sighting alone mustn't keep a soldier resting after pressure lifts.
            if (OnMarch || HoldHere) interruptedOrder=LastOrder;
            RestUntil=Mathf.Max(RestUntil,pressureUntil);
        }

        (int routes,int cuts,int cleared)? missedRefuge;
        int surveyedHoles;
        // Where he gave up on cover he couldn't get to. Until the ground changes he stays and fights from here.
        Vector2? shutCover;

        internal void GiveUpCover(Battlefield map)
        {
            shutCover=Position;
            missedRefuge=map.RefugeTerrain;
            surveyedHoles=map.KnownCraters(Team.Side).Holes.Count;
        }

        bool CoverShut(Battlefield map) => shutCover is { } at && (at-Position).sqrMagnitude<=AtPostSquared && !map.TooHot(Position) &&
            missedRefuge is { } miss && !map.RefugeChanged(Position,miss,Team.Side,surveyedHoles);

        internal bool CanSeeFrom(Battlefield map,Vector2 at,Sighting report,int tick) =>
            (at-report.Position).sqrMagnitude<=RangeSquaredTo(report.Vehicle,report.Airborne) && new Look(this,tick,at).Covers(map,report);

        internal bool InReachOf(in Sighting gun,Vector2? at=null) => !gun.ByEar && FiringPlatform(gun.Stats,gun.Airborne) &&
            DirectWeapon(gun.Stats,null) && Look.InReach((gun.Position-(at ?? Position)).sqrMagnitude,
                gun.Vehicle?.ArmedRange ?? gun.Stats.DirectRange);

        // Compare seconds exposed on the whole run with the same burst spent flat here.
        bool CanDash(Battlefield map,int tick,Vector2 first,float length)
        {
            if (tick>=pressureUntil || RecentReport(tick) is not Sighting gun || !InReachOf(gun) ||
                Vector2.Dot(gun.Position-Position,danger-Position)<=0 || map.TooHot(Position) || !RoomToLie(map.Routes,Position)) return true;
            float seconds=Skirmish.Step*(PressureMemory*Laws.ExposedShare(Stance.Prone,false)-Rising(tick));
            float speed=Mathf.Max(0,Vector2.Dot(Velocity,(first-Position).normalized));
            return length<=Laws.Escape(seconds,speed,EscapePace(tick));
        }

        // In a bare field open the interval between neighbours before going flat.
        Vector2 SpreadOut(Battlefield map)
        {
            var point=Position;
            float gap=Skirmish.FightingInterval;
            foreach (var mate in Team.People)
            {
                if (mate==this || !mate.Mobile || mate.Inside) continue;
                var away=Position-mate.Position;
                if (away.sqrMagnitude>=gap*gap) continue;
                gap=away.magnitude;
                point=mate.Position+away.normalized*Skirmish.FightingInterval;
            }
            return point!=Position && map.Routes.OpenSegment(Position,point,Travel.Foot) &&
                !map.Rail(point) && !map.TooHot(point,true) && map.RoomFor(this,point,reserved:true) ? point : Position;
        }

        // The order he had and the flight of the drone he went to hide from. He goes once for each and stays there.
        (int order,int flight) hidden;

        // From a scout drone he gets out of its view, or at least up against a wall, and makes that his place.
        internal void HideFrom(Battlefield map,Vector2 eye,float height,(int flight,int since) heard,bool lookout,int tick)
        {
            int flight=heard.flight, late=tick-heard.since-ReactionTicks-(lookout ? ContactInterval : 0);
            if (late<0 || late>0 && (tick+ScanTurn)%ScanInterval!=0 || hidden==(LastOrder,flight) || Target!=null || UnderFire(tick) || !FreeToStep(tick) ||
                map.Sheltered(Position) || BelowAircraft(map,Position,eye,height) ||
                map.Routes.Game is { } game && (game.StaysAtVehicle(Team) || Team.AwaitingOrder(game.Desk(Team.Side).Units[Team.Id]))) return;
            hidden=(LastOrder,flight);
            if (SeekRefuge(map,tick,(eye,height)) || !map.NearBarrier(Position) && SeekRefuge(map,tick)) settleOrder=LastOrder;
        }

        bool SeekRefuge(Battlefield map,int tick,(Vector2 at,float height)? above=null)
        {
            if (CoverShut(map)) return false;
            shutCover=null;
            var refuge=map.Refuge(this,tick,out var detour,above:above,others:Known(Position,Position));
            // Rounds on him come before a gun that hasn't found him yet.
            if (refuge==Position && tick<pressureUntil) refuge=map.Refuge(this,tick,out detour,above:above);
            bool spread=refuge==Position && Duty==Duty.Waiting && !TrenchDuty && tick>=pressureUntil && AirThreat(tick).HasValue;
            if (spread) refuge=SpreadOut(map);
            // Throttle failed searches, not a response to losing good cover.
            if (refuge==Position || !Route(map,refuge,Duty.SeekingShelter,prepared:detour))
            {
                missedRefuge=map.RefugeTerrain;
                surveyedHoles=map.KnownCraters(Team.Side).Holes.Count;
                nextCover=tick+(tick<pressureUntil ? 20+ScanTurn%9 : 50+ScanTurn%17);
                return false;
            }
            missedRefuge=null;
            nextCover=spread ? alarmUntil : tick+6;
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
            if (!MarchingToGoal || IsMedic ||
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
                // A launcher never goes behind a comrade: no round gets past them from there. Squeezing by moves them half a pace.
                var away=(Position-threat).normalized;
                var side=Vector2.Perpendicular(away)*((ScanTurn&1)==0 ? 2 : -2);
                var back=Position+away*3;
                for (int i=0;i<3;i++)
                {
                    var point=back+(i==0 ? side : i==1 ? -side : Vector2.zero);
                    if (!map.Routes.Free(point,Travel.Foot) || map.Rail(point) ||
                        !map.Routes.OpenSegment(Position,point,Travel.Foot) || !map.RoomFor(this,point) ||
                        Launcher && System.Array.Exists(Team.People,p=>p!=this && !p.Inside && p.Health!=Condition.Dead &&
                            Battlefield.DistanceToLine(p.Position,point,threat)<2*Skirmish.BodyGap)) continue;
                    if (CanDash(map,tick,point,(point-Position).magnitude) && Route(map,point,Duty.SeekingShelter))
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

        // Told to fire at somebody who is in view and within reach, he does that before he looks for cover.
        bool FiresFirst(int tick) => DirectedTarget is { Stats:{ Human:true } } mark && tick-mark.At<ContactMemory &&
            (mark.Position-Position).sqrMagnitude<=RangeSquaredTo(null,false);

        void ConditionStep(Battlefield map, int tick)
        {
            bool resting=Duty==Duty.Resting, walking=Walking;
            // The hours for digging already count the breaks, so it tires a man without stopping him.
            if (Duty==Duty.Working && Digging) Fatigue=Mathf.Max(Fatigue,Mathf.Min(.9f,Fatigue+.014f*Skirmish.Step));
            else Laws.FootEffort(walking ? Velocity.magnitude : 0,ref fatigue,ref FastFatigue);
            if (Health == Condition.Fit && Fatigue > .91f) Health = Condition.Exhausted;
            if (Health == Condition.Exhausted && Fatigue < .5f) Health = Condition.Fit;
            if (resting && !Kit.Spent && Kit.Carried==Special.Thermos && Fatigue>.7f && !UnderFire(tick) && !walking)
            {
                Spend(tick);
                Fatigue-=.15f;
            }
            if (TakingTube || BringingTube) return;
            bool ready=tick>=nextCover;
            bool alert=React(map,tick);
            alert|=Team.Guard.HasValue && (!walking || Duty==Duty.SeekingShelter);
            bool recovering=Recovering;
            if (recovering) RestAfterInjury();
            // Whoever is hit looks for cover for as long as his squad reports anybody. On the way only fire on him stops him.
            bool wary=alert || Health==Condition.Injured && !walking && HasNews(tick);
            if (!wary || Sheltered) exposedSince=-1;
            else if (exposedSince<0) exposedSince=tick;
            if (Inside || patient!=null || Helper!=null || tick<DiveUntil || HoldHere) return;
            bool review=(tick+ScanTurn)%6==0;
            // A fire can reach a previously safe post. Let a man already leaving finish his walk.
            if (review && Team.Work==null && !AtTransport && map.TooHot(Position) &&
                (!walking || map.TooHot(destination)) && SeekRefuge(map,tick))
            {
                if (map.TooHot(Goal)) settleOrder=LastOrder;
                return;
            }
            if (Housed || Team.Party>=0) return;
            // Clear the aperture before choosing a firing position or looking for cover.
            if (AtTransport && (AtRamp || !Pinned && !recovering) && Duty is Duty.Moving or Duty.Waiting) return;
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
                if (Dares && TakesShot(tick)) return;
            }
            if (Duty==Duty.SeekingShelter)
            {
                bool valid=review && ready && !map.TooHot(Position)
                    ? map.RefugeGround(destination,out _,out bool onFloor,Team.Side) && CoveredHere(map,destination,tick,onFloor)
                    : map.Routes.Free(destination,Travel.Foot);
                // An optional move to cover must not keep a man up against a blocked step.
                bool blocked=Stall>=60 && !WaitingForTraffic && Headway>=.6f;
                if (blocked || !valid || review && walking && !map.RoomFor(this,destination,reserved:true))
                {
                    if (blocked) GiveUpCover(map);
                    else if (SeekRefuge(map,tick)) return;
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
            bool MoveNow() => tick<pressureUntil || exposedSince<0 || tick-exposedSince>=3+ScanTurn%6 || ArmorAlert(tick) || AirThreat(tick).HasValue;
            bool Calm() => !alert && !HasNews(tick) && !Answering(tick).HasValue;
            // A distant refuge is temporary. Consume the return before asking for a route, even if blocked.
            if (Duty==Duty.Waiting && settleOrder==LastOrder && Goal==Position && FarFromMarch &&
                !OnLocalStep && !AtTransport && !Team.Holding && Team.PausedFor==OrderPause.None &&
                Calm() && !map.TooHot(MarchGoal))
            {
                settleOrder=-1;
                Goal=MarchGoal;
                Rejoin(map);
                return;
            }
            if (resting)
            {
                // RoomFor reserves new slots. Once settled, let body separation
                // handle close neighbours without vacating a good position.
                if (!Sheltered && (alert || NeedsShelter) && !AtTrench && CanSearch() && MoveNow())
                    SeekRefuge(map,tick);
                // Keep the screen while the gun is in sight. Only actual fire can delay a march.
                // Until all is calm nobody leaves good cover who is hit, whose half covers the other or who is about where the
                // squad is going to stand: there it is as good as his place. A trench is better, he goes on into that.
                bool calm=Calm();
                // Cover no further from his place than the next man stands is his place. He has arrived, and stays in it.
                if (Sheltered && !calm && OrdinaryMarch && !ResumeCrossing && (Goal-Position).sqrMagnitude<=Laws.Square(Skirmish.OpenInterval)) settleOrder=LastOrder;
                // Whoever made this spot his place has nowhere to wait for.
                if ((Sheltered || AirThreat(tick).HasValue) && settleOrder!=LastOrder && (Goal-Position).sqrMagnitude>=AtPostSquared && Team.Work==null && !ResumeCrossing &&
                    (tick<pressureUntil ||
                        !calm && (Health==Condition.Injured || CoverHalf || !TrenchDuty && Skirmish.NearPlace(Goal,Position)) ||
                        interruptedOrder!=LastOrder && !MarchPaused && !Team.Accepted.Approach &&
                        (alert || Seen is Sighting gun && tick-gun.At<ContactMemory && InReachOf(gun))))
                    RestUntil=Mathf.Max(RestUntil,tick+1);
                return;
            }
            bool underFire=UnderFire(tick);
            // Behind the wall they ran to he lies still, unless somebody else fires at him there.
            if (underFire && Withdrawing(tick) || Team.PausedFor==OrderPause.Breaking && Duty is Duty.Moving or Duty.Waiting || InRefuge && !Pinned && Health==Condition.Fit && tick>=pressureUntil) return;
            if (!underFire && nextBreakRange>0 && tick-alarmUntil>=ContactMemory &&
                Duty==Duty.Moving && walking) lastClearAdvance=tick;
            // A fit runner commits to the crossing. Pressure can still break their nerve.
            if (alert && (CommittedRun || Crossing ||
                tick>=pressureUntil && (HoldingStation || Serving || Covering || OnLocalStep || FiresFirst(tick)) && !Shaken)) return;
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
            bool quiet=!alert && !underFire && (spent || Fatigue>(Temper==Disposition.Careful ? .81f : Laws.BreakAt) &&
                walking && (!OrderedRun || Velocity!=Vector2.zero) && Duty==Duty.Moving && !InPassage && !Short && tick>=committedUntil &&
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
                if (!hurt && !Pinned && (tick < committedUntil || !NeedsShelter ||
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
                            tick-exposedSince>=(tick<pressureUntil ? 3+ScanTurn%4 : 12+ScanTurn%9) &&
                            (Goal-Position).sqrMagnitude>25 &&
                            SeekRefuge(map,tick)) RecordBreak(tick);
                    }
                    return;
                }
            }
            if (walking && !quiet) RecordBreak(tick);
            needsInjuryRest=false;
            RestUntil = tick + Mathf.RoundToInt(105-100*Composure) + ScanTurn%19 + (hurt ? 42 : 0);
            if (!AtTrench && !Sheltered && (!spent || hurt || !quiet) && SeekRefuge(map,tick)) return;
            steps.Clear();
            Velocity = Vector2.zero;
            Duty = Duty.Resting;
        }

        // Back to the others: into the house they hold, or on to his own goal.
        void Rejoin(Battlefield map)
        {
            if (Building==null && HasTeamOrder && Team.Garrison!=null)
            {
                Duty=Duty.Waiting;
                if (Hold(map,Team.Garrison,LastOrder)) return;
            }
            // Up at the parapet he is at his post. Walking back to its middle first would cost him his target.
            if (InTrench && Building==null && (Position-Goal).sqrMagnitude<AtPostSquared)
            {
                StopHere();
                Duty=Duty.Waiting;
                return;
            }
            // Nobody gets up to lie down again two body lengths further on, unless a post in a trench waits for him there.
            if (Building==null && !OnMarch && !OwnPost && (Position-Goal).sqrMagnitude<Laws.Square(2*BodyReach))
            {
                Goal=Position;
                StopHere();
                Duty=Duty.Waiting;
                return;
            }
            Route(map,Goal,MoveDuty);
        }

        internal void Bleed(Battlefield map,int tick)
        {
            if (!BleedingAt(tick) || ++Bleeding<AidDeadline) return;
            Die(map,tick);
            SetInjuryCue(tick);
        }

        public void Step(Battlefield map, int tick)
        {
            if (Climbing) { ClimbStep(map,tick); return; }
            if (OnVehicleStep(tick) || Team.Gate>0)
            {
                Velocity=Vector2.zero;
                if (PassageStart>0)
                {
                    Position=Vector2.MoveTowards(Position,Doorway,.14f);
                    TurnOnFoot(Carrier.Position-Position);
                }
                return;
            }
            if (OnLocalStep && !RepairPoint.HasValue && Mobile && HasTeamOrder && !InCare && !Walking && Duty==Duty.Waiting &&
                (Short || Stalled || (localHome.Value.why==OwnStep.Trench ? map.CutWeight(Position)<Battlefield.TrenchFloor :
                    Target==null && !HasNews(tick) && !UnderFire(tick))))
                ReturnFromStep(map);
            if (Walking && OnMarch) Team.PrepareMarch(map,tick);
            else Marching=false;
            // On the way to, or waiting outside, a building with nothing left to hold.
            if (Building is { Holdable:false } && !Inside) StopApproach();
            // It wears off whoever is down as well. He doesn't come round under fire that stopped long ago.
            if (Strain>0) Strain=Laws.RecoverStrain(Strain,Skirmish.Step);
            if (!Mobile)
            {
                // Whoever falls on the doorstep or is told to go and can't is brought out to the door, unless somebody
                // is seeing to him already. From there the usual rescue rules apply.
                if (Inside && !Staying && Helper==null) Eject(map,tick);
                else if (Inside && DrawnAside) Walk(tick,out _);
                else if (Downed) CrawlAway(map,tick);
                Bleed(map,tick);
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
                    (CanSetPosture || order==Stance.Prone && Duty==Duty.Resting && !Inside)) Take(order,tick);
            }
            tending=false;
            if (PullStep(map,tick)) return;
            if (tick < DiveUntil) { DiveStep(map,tick); return; }
            // Pinned down, except a medic crawling to a casualty and whoever has the cover of his own house ahead.
            if (Pinned && Duty!=Duty.SeekingShelter && !CrawlsIn && !Withdrawing(tick) && !AtRamp && (!Inside || patient!=null) &&
                (patient == null || !IsMedic))
            {
                if (tick<alarmUntil && patient==null) LookTo(danger-Position,tick);
                if (SentTo(patient)) aidProgressAt=tick; // He waits there for it to let up. Nobody else gets through it either.
                else if (patient!=null && tick-aidProgressAt>100)
                    DeferAid(patient,tick);
                Velocity = Vector2.zero;
                gait=0;
                return;
            }
            if (Health==Condition.Injured && Kit.Carried==Special.Dressing &&
                Duty is Duty.Resting or Duty.Waiting && !Walking && Undisturbed(tick))
                Dress(this,tick);
            if (ServeTube(tick)) return;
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
                if (Team.Work==null && !Housed && (Goal!=Position || Team.Garrison!=null)) Rejoin(map);
            }
            if (Duty == Duty.Resting && Helper==null && tick >= RestUntil && Health != Condition.Exhausted &&
                Fatigue < (Health == Condition.Injured ? .48f : Laws.BreakOver) &&
                (Building != null || Team.Party >= 0 || !UnderPressure))
            {
                // Use the spot actually reached, even if the first refuge was taken.
                // Whoever the house has no room for waits here as well as anywhere beside it, and has no way to go on with.
                bool waits=Building!=null && !Housed;
                if (settleOrder==LastOrder || needsInjuryRest && HoldHere || waits) Goal=Position;
                if (settleOrder!=LastOrder || !FarFromMarch) settleOrder=-1;
                needsInjuryRest=false;
                if (!waits)
                {
                    committedUntil = tick + 100 + ScanTurn%41;
                    nextCover = Mathf.Max(nextCover,committedUntil);
                }
                Rejoin(map);
            }
            bool stranded=Short && !Walking && Duty==Duty.Waiting && (OnMarch || Building!=null && HasTeamOrder);
            // A nearby shot raises the alarm even when the straggler can still follow the order.
            bool rejoin=stranded && OnMarch && !Pinned && Team.PausedFor is OrderPause.None or OrderPause.Regrouping;
            if (tick>=nextRegroup && (stranded ||
                (tick+ScanTurn)%40==0 && HullGap>=36 && OnMarch && (TrenchDuty || !HasNews(tick)) && !Team.Overwatch) &&
                (rejoin || !UnderFire(tick)))
                Regroup(map,tick);
            if (Building!=null && Walking && patient==null && ((tick+ScanTurn)&3)==0) FormUp(map);
            TravelStep(map,tick);
            if (Health==Condition.Injured && Walking && Duty is Duty.Moving or Duty.Returning)
            {
                // Use the same end of the step as the shot height and roll call at a trench lip.
                UpdateCover(map,tick);
                if (!Sheltered && !pendingFoot && !Ducked && !Sneaking(tick) && Stance==Stance.Crouch &&
                    Team.OrderedStance==null && Undisturbed(tick)) Stance=Stance.Stand;
            }
            if (Building!=null && patient==null && Duty!=Duty.Resting && (!Walking || ComingIn(map)) &&
                !(Housed && BlockedHere(tick) && !AtDoor(map))) Approach(map,tick);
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
        internal readonly int Alliance;
        internal bool Hostile(Section other) => Alliance!=other.Alliance;
        internal bool Hostile(int side) => Alliance!=Field.Layout.Alliance(side);
        internal readonly Battlefield Field;
        internal readonly uint SquadSeed;
        internal int ScanStart => unchecked((ushort)SquadSeed);
        internal static uint Seed(int matchSeed,int id) =>
            PersonalKit.MixKey(unchecked(PersonalKit.MixKey((uint)matchSeed)+(uint)id));
        // Opposing squads with the same number take their turns alike, but what they draw is their own. It follows the
        // place of the yard, so it stays the same whoever is player one.
        internal readonly uint Luck;
        public Role Role => Stats.Family;
        public readonly Person[] People;
        public readonly PersonReport[] LocalReports;
        public readonly string Call;
        public readonly Profile Stats;
        internal VehicleSpec Vehicle { get; private set; }
        internal bool Armored => Vehicle?.Armored==true;
        internal int Durability => Vehicle?.Durability ?? 1;
        internal int RepairCost => Stats.RepairCostFor(Equipment);
        internal int EquipmentSide { get; set; }
        internal float Speed => Vehicle?.Speed ?? Stats.Speed;
        public Vector2 Destination;
        internal Vector2? CrewReturn;
        // Nobody else of the squad steps out for a clear shot before then.
        internal int NextStep;
        internal int OutOfReachUntil;
        // So long somebody has the place in his sights where an enemy was reported, and nobody there to fire at.
        internal int CoversUntil;
        // The order they gave themselves to get a shot, and where they had been sent. Its front is theirs and not the player's.
        internal int ShotOrder=-1;
        internal Vector2 SentTo;
        internal Vector2 OrderedPlace => ShotOrder==LastOrder ? SentTo : Destination;

        internal bool Worn
        {
            get
            {
                int lost=0;
                foreach (var p in People) if (p.Health is not (Condition.Fit or Condition.Exhausted)) ++lost;
                return Stats.Human && Laws.Worn(lost,People.Length);
            }
        }

        // Next member on foot, or next point around a hull, for this contact.
        internal int WatchNext,WatchKey;
        // The way the last move order pointed, for keeping station on the march
        // and facing on arrival; zero for work and holds.
        public Vector2 Heading;
        // Where they look when they have arrived and nobody is reported. Zero: wherever the march was going.
        internal Vector2 Lookout;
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
        // When the squad reached a door it could not use. Zero once aboard or sent elsewhere.
        internal int DoorBlocked;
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
        string response;
        public string Response => SideThreat is Role threat && Reply is (OrderReply.Update or OrderReply.Acknowledged)
            ? threat==Role.AntiArmor || Profile.TankHunter(threat)
                ? "Waiting for launcher in side street" : "Waiting for armour in side street"
            : response;
        internal OrderReply Reply { get; private set; }
        internal void Respond(string message,OrderReply reply=OrderReply.Update)
        {
            response=message;
            SideThreat=null;
            Reply=reply;
        }
        // How far short the last such word put them.
        internal float ShortBy;
        internal void RespondShort(float by,string message)
        {
            ShortBy=by;
            Respond(message,OrderReply.Short);
        }
        internal bool GoingIn
        {
            get
            {
                if (Accepted.Kind==Intent.Garrison && Garrison!=null)
                    foreach (var p in People)
                        if (p.Inside && p.HasTeamOrder && p.Building==Garrison) return true;
                return false;
            }
        }
        // Once they are clearly nearer than that, or men are in the house after all, it is no longer so. Trying again alone isn't enough.
        internal void TakeBackShort(int tick)
        {
            if (Reply!=OrderReply.Short || !Leader.HasTeamOrder) return;
            var wanted=Accepted.Kind==Intent.Move ? Leader.Asked : Leader.Goal;
            if (!GoingIn && !(Leader.Walking && !Leader.OnLocalStep && (wanted-Position).magnitude<ShortBy-Skirmish.OpenInterval/2)) return;
            Respond(Accepted.Task,OrderReply.Acknowledged);
            NextReport=tick;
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
            if (++quietTicks<600+(People[0].ScanTurn*73)%481 || tick<nextBreak) return;
            quietTicks=0;
            for (int i=0;i<People.Length;i++)
            {
                var p=People[(Id+nextSmoker++)%People.Length];
                if (!p.CanSmoke(tick)) continue;
                Smoker=p;
                SmokeStart=tick;
                nextBreak=tick+SmokeDuration+1800+(p.ScanTurn*97)%900;
                break;
            }

        }

        // A stranger leaves a wounded man to his own squad when one of them is nearer and may go.
        internal bool HasNearer(Person wounded,float cost,int tick)
        {
            foreach (var mate in People)
                if (mate!=wounded && mate.AvailableForAid(tick) && mate.AidCost(wounded,(wounded.Position-mate.Position).sqrMagnitude,tick)<=cost) return true;
            return false;
        }

        // Where the fire came from that one of them was hit in. Until he has been seen to, whoever has nothing else to do watches
        // that way from cover.
        internal Vector2? Guard { get; private set; }

        void StandGuard(int tick)
        {
            (Vector2 From,int At) last=(default,tick-CommandPost.FightQuiet);
            foreach (var p in People) if (p.LastFire.At>last.At) last=p.LastFire;
            bool fight=last.At>tick-CommandPost.FightQuiet;
            // An attack comes first. And once the fight is over they keep down only while somebody is with him, not for one nobody can get to.
            bool tended=false;
            foreach (var p in People) tended|=p.Helper!=null || fight && p.Health==Condition.Unable;
            if (ForcedTarget.HasValue || SuppressArea.HasValue || Fetch==null && !tended)
            {
                Guard=null;
                return;
            }
            foreach (var p in People) if (p.ShotFrom(tick) is Vector2 from) { Guard=from; return; }
            if (Fetch?.UnseenGun() is { } gun) { Guard=gun.At; return; }
            if (fight) Guard??=last.From;
        }

        // The wounded man the player has sent them to, of whatever squad, and the order he came with. A newer order ends it.
        internal Person Fetch { get; private set; }
        int fetchOrder;
        Condition fetchState;
        internal void GoFetch(Person wounded,int serial) => (Fetch,fetchOrder,fetchState)=(wounded,serial,wounded?.Health ?? default);
        // The order that walked them to him, and what it broke off.
        internal int FetchWalk;
        internal PassengerDeparture FetchBack;

        // The one who is done with him soonest goes, as soon as he could call to him or the squad has got as near as it is to. The rest stay and
        // cover. If he is stopped, he or another one goes again.
        void SendOne(int tick)
        {
            if (Fetch==null)
            {
                if (FetchBack!=null && !System.Array.Exists(People,static p=>p.HasPatient)) Field.Routes.Game.GoBack(this);
                return;
            }
            // Once he is better than he was, they see to him like to anybody else.
            if (Fetch.Health is not (Condition.Unable or Condition.Injured) || Fetch.Health<fetchState ||
                Fetch.Team.Safe || Fetch.Recovered || Fetch.Aboard)
            {
                GoFetch(null,0);
                return;
            }
            fetchState=Fetch.Health;
            if (Fetch.Helper==null) Soonest(Fetch,tick,setOut:true)?.Assist(Field,Fetch,tick:tick);
        }

        // Who of them goes to him: whoever is done with him first of all who can, or of all who can set out now.
        internal Person Soonest(Person wounded,int tick,bool setOut=false)
        {
            Person best=null;
            float least=float.PositiveInfinity;
            foreach (var mate in People)
            {
                if (mate==wounded || !mate.AbleToHelp(tick) || setOut && (!mate.CanGoTo(wounded) || mate.Pinned || mate.AidDeferred(wounded,tick) ||
                    wounded.Health==Condition.Injured && mate.DressingWaits(wounded,tick) ||
                    (mate.Position-wounded.Position).sqrMagnitude>Laws.Square(Skirmish.LocalReach) && (LastReceived<fetchOrder || mate.TravelPending))) continue;
                float time=mate.TimeToHelp(wounded)+Spared(mate);
                if (time<least) (least,best)=(time,mate);
            }
            return best;
        }

        // The leader goes last, because the squad is where he is, and a wounded man only when nobody fit can.
        static int Spared(Person mate) => mate==mate.Team.Leader ? 4096 : mate.Health==Condition.Injured ? 2048 : 0;

        // A squad sees to its own people first, whatever it is ordered to do, one after the other or several at once. The
        // nearest who may go does, a wounded man only when nobody fit can, the leader last, because the squad is where its
        // leader is. The others carry on and the two follow. In a house, whoever of another squad is in there helps too.
        internal void HelpOwn(int tick)
        {
            SendOne(tick);
            StandGuard(tick);
            Person helper=null, wounded=null;
            float best=float.PositiveInfinity;
            bool hit=false;
            foreach (var p in People) hit|=p.InjuryTick>=tick-1;
            foreach (var p in People)
            {
                if (p.Health is not (Condition.Unable or Condition.Injured)) continue;
                if (p.Helper!=null)
                {
                    // Whoever has set out goes through with it. He stays in while the way is too dangerous, and out there he turns
                    // back for that only when somebody is hit or he is shot at himself, not for every new report.
                    if (p.Health==Condition.Injured && !p.Helper.Helping && p.Helper.DressingWaits(p,tick))
                        p.Helper.DeferAid(p,tick);
                    else if (p.Helper.Team.Fetch!=p && (hit || p.Helper.Inside || p.Helper.UnderFire(tick)) && p.Helper.OnWayTo(p) && p.Helper.TooDear(p,tick))
                        p.EndRecovery();
                    continue;
                }
                foreach (var mate in People) Ask(mate,p);
                if (p.Inside)
                    foreach (var other in p.Building.Holders)
                        if (other is { Inside:true } && other.Team!=this && !other.Team.Hostile(this)) Ask(other,p);
            }
            helper?.SetOutFor(Field,wounded,tick);

            void Ask(Person mate,Person p)
            {
                if (mate==p || !mate.AvailableForAid(tick)) return;
                float cost=mate.AidCost(p,(p.Position-mate.Position).sqrMagnitude,tick)+Spared(mate);
                if (cost>=best) return;
                best=cost;
                helper=mate;
                wounded=p;
            }
        }

        [LanLocal("Formation and escort pace are recomputed before anyone steps.")]
        (Person Escort, Person Companion, Vector2 Stride) escortStride;
        [LanLocal("Pace of the slowest marcher this step.")]
        float marchLimit=float.PositiveInfinity;
        // The squad stands by for a man who catches his breath. On a run only the one man with him does.
        [LanLocal("Who waits for whom is worked out again before anyone steps.")]
        internal bool RestHalt;
        [LanLocal("Who waits for whom is worked out again before anyone steps.")]
        internal Person RestMate;

        // Snapshot before anybody steps. In quiet the slowest stride sets the
        // pace. On contact only the nearest fit partner stays alongside.
        internal void PaceEscort(Routes nav,int tick)
        {
            escortStride=default;
            RestHalt=false;
            RestMate=null;
            marchLimit=GroupLimit;
            if (MarchOrder!=LastOrder || Work!=null || Garrison!=null) return;
            bool wounded=false, contact=Overwatch;
            foreach (var p in People)
            {
                contact|=p.Mobile && p.UnderFire(tick);
                wounded|=p.Health==Condition.Injured && (p.InFile(tick) || p.MarchPaused);
            }
            if (!wounded) return;

            float best=float.PositiveInfinity;
            Person escort=null, companion=null, spent=null;
            foreach (var slow in People)
            {
                // A wounded marcher catching his breath has no stride until he can set off again.
                if (!contact && slow.Health==Condition.Injured && slow.MarchPaused) spent=slow;
                if (!slow.InFile(tick)) continue;
                if (!contact) marchLimit=Mathf.Min(marchLimit,slow.Stride(nav,tick));
                if (slow.Health!=Condition.Injured || !CanPair(slow)) continue;
                foreach (var peer in People)
                {
                    if (peer.Health!=Condition.Fit || peer.Fatigue>.8f || !peer.InFile(tick) || !CanPair(peer) || contact && peer.InPassage) continue;
                    float gap=(slow.Position-peer.Position).sqrMagnitude;
                    if (gap>(Role==Role.Guard ? 144 : 100) || Vector2.Dot(slow.Leg,peer.Leg)<.8f) continue;
                    float cost=contact ? gap : gap+(peer==Leader ? 25 : 0)+peer.Fatigue*12-
                        (peer.Temper==Disposition.Kind ? 20 : peer.Temper==Disposition.Steady ? 8 : 0);
                    if (cost>=best || !nav.OpenSegment(peer.Position,slow.Position,Travel.Foot)) continue;
                    best=cost;
                    (escort,companion)=(peer,slow);
                }
            }
            if (spent!=null)
            {
                // Told to run, the fit get on and only the nearest of them stays with him.
                if (RunOrder!=LastOrder) (RestHalt,marchLimit)=(true,0);
                else
                    foreach (var p in People)
                        if (p.Health==Condition.Fit && p.InFile(tick) &&
                            (RestMate==null || (p.Position-spent.Position).sqrMagnitude<(RestMate.Position-spent.Position).sqrMagnitude))
                            RestMate=p;
            }
            if (escort==null || escort.InPassage || companion.InPassage) return;
            Vector2 gapToMan=escort.Position-companion.Position;
            float ahead=Vector2.Dot(gapToMan,companion.Leg);
            if (contact)
            {
                var side=Vector2.Perpendicular(companion.Leg);
                float lateral=Vector2.Dot(side,gapToMan);
                float forward=Mathf.Max(0,companion.Stride(nav,tick)-ahead);
                escortStride=(escort,companion,companion.Leg*forward+side*(Mathf.Sign(lateral)*2-lateral));
            }
            else if (ahead>1.5f)
            {
                float ratio=companion.Stride(nav,tick)/escort.Stride(nav,tick);
                escort.Headway=Mathf.Min(escort.Headway,Mathf.Lerp(1,ratio,Mathf.InverseLerp(1.5f,5,ahead)));
            }
        }

        static bool CanPair(Person p) => (p.Goal-p.Position).sqrMagnitude>49;

        internal Vector2? Alongside(Person walker) =>
            escortStride.Escort is { } escort && walker==escort ? escortStride.Stride : null;

        public Person Leader => ActingLeader is { Mobile:true } ? ActingLeader : FirstMobile;

        Person FirstMobile
        {
            get
            {
                foreach (var p in People) if (p.Mobile) return p;
                foreach (var p in People) if (p.Aboard && p.Health!=Condition.Dead) return p;
                return People[0];
            }
        }

        public Section(int id, int side, Role role, string call, Vector2 at, int party,
                       Battlefield map, int firstKey)
            : this(id,side,Profile.Roster[(int)role],call,at,party,map,firstKey) {}

        internal Section(int id, int side, Profile stats, string call, Vector2 at, int party,
                         Battlefield map, int firstKey, Production order=null, Faction faction=Faction.Union, int tick=0,
                         int matchSeed=0,Vector2 yardFront=default,string name=null)
        {
            Id = id;
            // Give opposing squads the same turns regardless of creation order.
            // Consecutive slots spread the looks, a separate draw varies each man's reactions.
            SquadSeed=Seed(matchSeed,id);
            Field=map;
            Side = side;
            Luck=PersonalKit.MixKey(unchecked(Skirmish.Lot(matchSeed,Skirmish.Home(map.Layout,side))+(uint)id));
            Alliance=map.Layout.Alliance(side);
            Stats = stats;
            if (Stats.PilotsDrone) Drone=new Skirmish.ScoutDrone();
            Equipment=faction;
            EquipmentSide=side;
            if (!stats.Human)
            {
                Vehicle=VehicleLibrary.For(stats,faction);
                // Already in memory, unless a scenario stages something the army can't order.
                Vehicle.LoadPlates();
            }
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
                    var offset=yardFront==default ? Slot(i,new Vector2(1,.19f)*map.Size.Ahead(Skirmish.Home(map.Layout,side))) :
                        (Vector2.Perpendicular(yardFront)*Production.Spread(i%3)-yardFront*(i/3))*Production.RankGap;
                    map.Routes.Nearest(at+offset,Stats.Travel,out point);
                    if (i>0 && Stats.Human) point=Muster(map.Routes,i,point,offset);
                }
                int key = firstKey+i;
                var veteran=order is { Paid:true } && i<order.Staff ? order.Force.TakeCrew(key) : null;
                People[i] = new Person(Stats.Human ? veteran?.Name ?? name ?? Surname(faction,ScanStart+i) : call,this,point,key,i);
                if (veteran!=null) People[i].Experience=veteran.Experience;
                if (order!=null) People[i].Facing=Heading=order.Front;
                if (yardFront!=default) People[i].PreviousFacing=People[i].Facing=yardFront;
            }
            if (party >= 0) People[1].Health = Condition.Injured;
            // A base's own truck loads before its first trip like before any other.
            Reserve=Stats==Profile.Convoy ? 0 : Capacity;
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
                    point=origin+offset*BattleMath.Cos(angle)+Vector2.Perpendicular(offset)*BattleMath.Sin(angle);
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

        // What the people of each army are called, in the order of Faction. A squad takes the next ones in a row,
        // so no neighbours look alike. Every name fits under a portrait.
        static readonly string[][] names=System.Array.ConvertAll(new[]
        {
            "Miller,Watson,Ortiz,Coleman,Adams,Russo,Santos,Price,Torres,Bryant,Bennett,Mitchell,Wright,Lopez,"+
                "Carter,Hill,Kim,Sullivan,Turner,Rivera,Becker,Murphy,Banks,Wood,Clark,Flores,Patel,Allen,Johnson,"+
                "Scott,Howard,Diaz,Baker,Williams,Cooper,Kowalski,Lee,Evans,Martinez,Young,Jackson,Hughes,Begay,"+
                "Ramirez,Collins,Walker,Nguyen,Peterson,Booker,Morales,Kelly,Schultz,Harris,Jenkins,Cruz,Reed,Tran,"+
                "Nelson,Brown,Garcia,Foster",
            "Ivanov,Ondar,Zaitsev,Morozov,Gusev,Fedorov,Dzagoev,Polyakov,Komarov,Safin,Sokolov,Tarasov,Yakovlev,"+
                "Orlov,Belyaev,Nikolaev,Dorzhiev,Gasanov,Petrov,Kiselev,Antonov,Sharipov,Sorokin,Ilyin,Frolov,"+
                "Matveev,Novikov,Omarov,Borisov,Kozlov,Titov,Dashiev,Smirnov,Galiev,Andreev,Popov,Nikitin,Musaev,"+
                "Egorov,Kovalev,Belov,Lebedev,Sergeev,Dmitriev,Filippov,Galimov,Tsyrenov,Isaev,Sidorov,Korolev,"+
                "Pavlov,Alekseev,Baranov,Makarov,Davydov,Grigoriev,Volkov,Tedeev,Nuriev,Kuzmin,Semenov",
            "Haddad,Bondar,Dlamini,Virtanen,Tanaka,Mansour,Quintero,Fraser,Krasniqi,Rezaei,Okafor,Byrne,Popescu,"+
                "Demir,Laurent,Acosta,Singh,Beridze,Mensah,Karimi,Romano,Nowak,Hamdan,Doyle,Venter,Ospina,Trabelsi,"+
                "Sargsyan,Moreau,Gurung,Boateng,Kaya,Hansen,Dimitrov,Visser,Rojas,Qureshi,Osman,Navarro,Mazur,Choi,"+
                "Benali,Krause,Diallo,Horvat,Rahimi,Vargas,Ferreira,Khoury,Melnyk,Tesfaye,Lindqvist,Bautista,Darwish,"+
                "Nazarov,Pappas,Mwangi,Fuentes,Rashid,Koval,Gagnon",
            "Wang Lei,Xu Kai,Chen Bo,Yang Fan,Zhou Li,Zhang Yi,Tang Hui,Han Xu,Liu Jie,Lin Dong,Guo Bin,Feng Tao,"+
                "Wang Bo,Du Feng,Cai Lin,Zhu Fei,Zhang Li,Huang Yi,Xiao Jun,Pan Rui,Li Heng,Yu Xin,Liu Bin,Wu Gang,"+
                "Chen Yu,Sun Fei,Zeng Bo,Wang Jie,Zhao Lei,Deng Li,Hu Kai,Ye Hao,Liu Wei,Li Jian,Tian Yu,Xie Fan,"+
                "Jiang Bo,Wang Qi,Zhang Le,Zheng Di,Dong Bin,Yuan Kai,Cao Lei,Li Ming,Zhou Jie,Luo Yi,Liang Xu,"+
                "Ma Hui,Huang Li,Wu Di,Peng Fei,Xu Bin,Chen Kai,Yang Bo,Zhao Le,Zhang Qi,Liu Yang,Song Jie,He Ping,"+
                "Li Chao,Gao Fei"
        },list=>list.Split(','));
        internal static string Surname(Faction army,int turn) => names[(int)army][turn%names[(int)army].Length];

        // Initial muster and non-march offsets.
        public Vector2 Slot(int i,Vector2 heading,int order=0)
        {
            if (i == 0) return Vector2.zero;
            if (heading.sqrMagnitude < .001f) heading = Vector2.right*Company.Ahead;
            var forward = heading.normalized;
            float phase = Id*1.83f+order*.876f+i*2.39996f;
            float radius = Mathf.Sqrt(i+.17f)*(1.42f+.15f*BattleMath.Cos(phase*1.4f))*(1+.48f*Spacing);
            return (forward*(BattleMath.Cos(phase)*.82f) + Vector2.Perpendicular(forward)*(BattleMath.Sin(phase)*1.17f))*radius;
        }
    }
}
