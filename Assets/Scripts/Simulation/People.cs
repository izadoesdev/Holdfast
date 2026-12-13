using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        public readonly string Name, ReportName;
        public readonly int Key;
        public readonly int Slot;
        public readonly Disposition Temper;
        public int Experience, Injuries;
        public Person Helper { get; private set; }
        public readonly Section Team;
        public Vector2 Position, Facing, Goal;
        public Sighting? Seen, Heard;
        public Condition Health;
        public Duty Duty;
        public float Strain, Fatigue, Aid;
        public bool Sheltered;
        public int RestUntil, NextBroadcast, NextCheck, LastOrder;
        public bool Mobile => Health != Condition.Unable && Health != Condition.Dead && !Team.Safe;
        public bool Walking => cursor < steps.Count;
        internal int AidDeadline => Mathf.Max(440,950-120*Injuries+Key%80);
        // Where the current route ends, and how many waypoints are left on it.
        internal Vector2 Destination => destination;
        internal int StepsLeft => steps.Count-cursor;
        public bool HasNews(int tick) => (Seen.HasValue && tick - Seen.Value.At < 85)
                                        || (Heard.HasValue && tick - Heard.Value.At < 85);

        readonly List<Vector2> steps = new List<Vector2>();
        int cursor, plannedAt;
        Vector2 destination;
        Person patient;
        public bool Recovered { get; private set; }
        public bool ReturningPatient { get; private set; }
        Vector2 carePoint;
        Person unreachable;
        int retryAid, aidProgressAt;
        float aidDistance;
        bool delivered;
        int interruptedOrder = -1, restedInjuries, committedUntil;
        bool settledForAlert;

        float Composure => (Temper switch
        {
            Disposition.Careful => .32f,
            Disposition.Kind => .39f,
            Disposition.Resolute => .54f,
            Disposition.Impulsive => .49f,
            _ => .44f
        }) + .0015f*Mathf.Min(Experience,60);

        float RestThreshold => Composure - .12f*Fatigue - (Health == Condition.Injured ? .14f : 0);

        public Person(string name, Section team, Vector2 at, int key, int slot)
        {
            Name = name;
            Team = team;
            ReportName = team.Stats.Human ? $"{team.Call} · {name}" : team.Call;
            Key = key;
            PersonalPace = .81f + .059f*((key*11)%7);
            Slot = slot;
            Temper = (Disposition)((key*3 + Mathf.Max(0,team.Id))%5);
            Experience = slot == 0 ? 38 + key%19 : 4+key*11%25;
            Previous = Position = Goal = destination = at;
            float angle = team.Stats.Human ? key*2.37f : team.Id*1.81f;
            Facing = new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            NextCheck = key%6;
            Grenades = team.Role switch { Role.Line or Role.Guard => 2, Role.Scout => 1, _ => 0 };
            NextThrow = 34 + key*17%73;
        }

        public bool Accept(Battlefield map, Vector2 at, int number)
        {
            if (number < LastOrder) return false;
            if (number==LastOrder && at==Goal && (Duty==Duty.SeekingShelter || Duty==Duty.Resting)) return true;
            if (number > LastOrder)
            {
                retries = nextRegroup = catchUpUntil = 0;
                regrouped = false;
            }
            LastOrder = number;
            Goal = at;
            if (Relocate(at)) return true;
            if (!Mobile || patient != null) return true;
            if (Health == Condition.Exhausted && (Duty == Duty.Resting || Duty == Duty.SeekingShelter) &&
                Team.Party < 0 && (alarmUntil == 0 || Vector2.Dot(Goal-Position,danger-Position) >= 0)) return true;
            return Route(map, Goal, Team.Party >= 0 ? Duty.Returning : Duty.Moving);
        }

        bool Route(Battlefield map, Vector2 point, Duty next, bool replanning=false)
        {
            cursor = 0;
            tailCursor = -1;
            // A jammed walker's replacement route doesn't count as progress.
            if (!replanning) { stall = 0; bestGap = float.MaxValue; }
            destination = point;
            // Replanning a fallback leg does not make it the ordered station.
            Short = next==Duty.Moving && point!=Goal && OnMarch;
            Stalled = false;
            var mode = Team.Stats.Travel;
            plannedAt = map.Routes.RevisionOf(mode);
            if ((Position-point).sqrMagnitude < .02f)
            {
                steps.Clear();
                Duty = next;
                return true;
            }
            if ((next==Duty.SeekingShelter || replanning || !Borrow(map.Routes,point)) && !map.Routes.Plan(Position,point,mode,steps))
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

        // Share difficult legs, not the guide's final parking spot.
        bool Borrow(Routes nav, Vector2 point)
        {
            if (Team.Stats.Travel != Travel.Foot || (Team.People[0] == this && Mobile)) return false;
            var guide = Team.Leader;
            if (guide == this || guide.LastOrder != LastOrder || !guide.Walking ||
                (point-guide.destination).sqrMagnitude > 15*15 || !nav.Free(Position,Travel.Foot) ||
                !nav.Nearest(point,Travel.Foot,out var end,3)) return false;
            var path = guide.steps;
            bool marching=OnMarch;
            if (marching && nav.Cruise(Position,end,Travel.Foot))
            {
                steps.Clear();
                steps.Add(end);
                return true;
            }
            int entry = -1, exit = -1;
            for (int i = Mathf.Min(path.Count-1,guide.cursor+3); i >= guide.cursor && entry < 0; --i)
                if (nav.OpenSegment(Position,path[i],Travel.Foot)) entry = i;
            for (int k=0; entry>=0 && entry+k<path.Count && exit<0; ++k)
            {
                int i=marching ? entry+k : path.Count-1-k;
                if (nav.OpenSegment(path[i],end,Travel.Foot)) exit = i;
            }
            if (exit < 0) return false;
            steps.Clear();
            int capacity = exit-entry+2; // Include room for the optional endpoint.
            if (steps.Capacity < capacity) steps.Capacity = Mathf.Max(capacity,Mathf.Max(4,steps.Capacity*2));
            for (int i = entry; i <= exit; ++i) steps.Add(path[i]);
            if ((steps[steps.Count-1]-end).sqrMagnitude > .0001f) steps.Add(end);
            return true;
        }

        public void See(Sighting report)
        {
            Seen = report;
            face = Vector2.zero;
            if (Team.Stats.Human && !Walking && (report.Position-Position).sqrMagnitude > .001f)
                Facing = (report.Position-Position).normalized;
        }

        public void Hear(Sighting report)
        {
            if (!Heard.HasValue || Heard.Value.At < report.At) Heard = report;
        }

        public void Assist(Battlefield map, Person other,Vector2? returnTo=null,int tick=0)
        {
            if (other == null || other == this || other.Helper != null || patient != null || other.Recovered ||
                (unreachable==other && tick<retryAid) ||
                (other.Health==Condition.Dead && (!returnTo.HasValue || Team.Role!=Role.Medic)) ||
                !other.Team.Stats.Human || (Walking && Duty == Duty.Moving && Team.Role != Role.Medic) ||
                !Mobile || Health != Condition.Fit || Team.Work != null || (Pinned && Team.Role != Role.Medic) ||
                Duty == Duty.SeekingShelter || Duty == Duty.Resting || !Team.Stats.Human || Inside || other.Inside) return;
            if (Team.Role != Role.Medic && (Strain >= RestThreshold || Fatigue >= .85f)) return;
            if (!map.Routes.Reachable(Position,other.Position,Travel.Foot) ||
                (other.Health==Condition.Dead && !map.Routes.Reachable(other.Position,returnTo.Value,Travel.Foot)))
            {
                unreachable=other;
                retryAid=tick+160;
                return;
            }
            if (!Route(map,other.Position,Duty.Assisting) || Short)
            {
                unreachable=other;
                retryAid=tick+160;
                Route(map,Goal,Duty.Moving);
                return;
            }
            patient = other;
            delivered=false;
            aidProgressAt=tick;
            aidDistance=float.PositiveInfinity;
            ReturningPatient=returnTo.HasValue;
            carePoint=returnTo.GetValueOrDefault();
            patient.Helper = this;
        }

        void Release()
        {
            if (patient == null) return;
            if (patient.Duty == Duty.Evacuated) patient.Duty = Duty.Recovering;
            if (Duty == Duty.Assisting || Duty == Duty.Carrying)
            {
                Duty = Duty.Waiting;
                steps.Clear();
            }
            patient.Helper = null;
            patient = null;
            ReturningPatient=false;
        }

        bool AidStep(Battlefield map,int tick)
        {
            if (Walking)
            {
                float distance=Remaining();
                if (distance<aidDistance-.5f) { aidDistance=distance; aidProgressAt=tick; }
                if (tick-aidProgressAt>240 || Short || Stalled)
                {
                    unreachable=patient;
                    retryAid=tick+160;
                    Release();
                    Route(map,Goal,Duty.Moving);
                    return false;
                }
            }
            var delta=patient.Position-Position;
            float gap=delta.sqrMagnitude;
            if (patient.Team.Safe || (patient.Health == Condition.Dead && !ReturningPatient) || patient.Health == Condition.Fit || patient.Health == Condition.Exhausted ||
                gap > 23*23)
            {
                if (patient.Health == Condition.Fit) Experience += 16;
                Release();
                Route(map,Goal,Team.Party >= 0 ? Duty.Returning : Duty.Moving);
                return false;
            }
            if (Duty == Duty.Carrying)
            {
                TravelStep(map,tick);
                var trailing = Position-Facing*.89f;
                patient.Position = map.Routes.OpenSegment(Position,trailing,Travel.Foot) ? trailing : Position;
                patient.Facing = Facing;
                if (!Walking)
                {
                    if (ReturningPatient && patient.Health==Condition.Dead)
                    {
                        patient.Recovered=(Position-carePoint).sqrMagnitude<16;
                        if (!patient.Recovered) { unreachable=patient; retryAid=tick+160; }
                        Release();
                        Route(map,Goal,Duty.Moving);
                        return true;
                    }
                    delivered=true;
                    ReturningPatient=false;
                    patient.Duty = Duty.Recovering;
                    Duty = Duty.Assisting;
                }
                return true;
            }
            if (gap < 2.38f)
            {
                steps.Clear();
                Velocity = Vector2.zero;
                if (ReturningPatient)
                {
                    if (Route(map,carePoint,Duty.Carrying) && !Short)
                    {
                        patient.Duty=Duty.Evacuated;
                        aidDistance=float.PositiveInfinity;
                        aidProgressAt=tick;
                        Dragging=false;
                        return true;
                    }
                    ReturningPatient=false;
                    if (patient.Health==Condition.Dead)
                    {
                        unreachable=patient;
                        retryAid=tick+160;
                        Release();
                        Route(map,Goal,Duty.Moving);
                        return true;
                    }
                    steps.Clear();
                    Duty=Duty.Assisting;
                }
                if (!delivered && patient.Health == Condition.Unable && patient.Aid == 0)
                {
                    var refuge = map.Sheltered(patient.Position) ? patient.Position : map.Shelter(patient.Position,patient.Key);
                    if ((refuge-Position).sqrMagnitude > 4 && Route(map,refuge,Duty.Carrying))
                    {
                        patient.Aid = .001f;
                        aidDistance=float.PositiveInfinity;
                        aidProgressAt=tick;
                        patient.Duty = Duty.Evacuated;
                        Dragging = Strain > .1f || HasNews(tick) || patient.HasNews(tick);
                        return true;
                    }
                }
                if (gap > .016f) Facing = delta.normalized;
                patient.ReceiveAid(Skirmish.Step/(Team.Role == Role.Medic ? 4 : 8));
                return true;
            }
            if (tick%14 == Key%14 && (!Route(map,patient.Position,Duty.Assisting) || Short))
            {
                unreachable=patient;
                retryAid=tick+160;
                Release();
                Route(map,Goal,Duty.Moving);
            }
            return false;
        }

        public void ReceiveAid(float amount)
        {
            if (!Team.Stats.Human || (Health != Condition.Injured && Health != Condition.Unable)) return;
            Aid += amount;
            if (Aid < 1) return;
            Health = Health == Condition.Unable ? Condition.Injured : Condition.Fit;
            Bleeding = 0;
            Aid = Strain = 0;
            Fatigue = .2f;
            Duty = Duty.Resting;
            RestUntil = 0;
            steps.Clear();
        }

        bool SeekRefuge(Battlefield map,int tick)
        {
            nextCover=tick+50+Key%17;
            var refuge=map.Refuge(this);
            if (refuge==Position || !Route(map,refuge,Duty.SeekingShelter)) return false;
            settledForAlert=true;
            if (!Pinned) Stance=Stance.Crouch;
            return true;
        }

        void ConditionStep(Battlefield map, int tick)
        {
            Strain = Mathf.Max(0,Strain-.18f*Skirmish.Step);
            Fatigue = Mathf.Clamp01(Fatigue + Skirmish.Step * (Walking ? .0063f : -.029f));
            if (Health == Condition.Fit && Fatigue > .91f) Health = Condition.Exhausted;
            if (Health == Condition.Exhausted && Fatigue < .5f) Health = Condition.Fit;
            bool resting = Duty == Duty.Resting;
            int deadline = RestUntil;
            // Keep posture updates, but make one local choice below instead of
            // starting a second route around the team's original destination.
            bool ready=tick>=nextCover;
            nextCover=Mathf.Max(nextCover,tick+1);
            React(map,tick);
            if (resting) RestUntil=deadline;
            bool alert=tick<alarmUntil || Strain>=.3f;
            if (!alert) settledForAlert=false;
            if (Inside || patient != null || Helper != null || tick < DiveUntil ||
                Building != null || Team.Party >= 0) return;
            if (Duty==Duty.SeekingShelter)
            {
                if (!map.Routes.Free(destination,Travel.Foot) ||
                    ((tick+Key)%12==0 && !map.RoomFor(this,destination)))
                {
                    if (SeekRefuge(map,tick)) return;
                    steps.Clear();
                    Velocity=Vector2.zero;
                    Duty=Duty.Resting;
                    RestUntil=Mathf.Max(RestUntil,tick+50);
                }
                return;
            }
            if (resting)
            {
                if (ready && Strain>=RestThreshold)
                {
                    nextCover=tick+50+Key%17;
                    if (!map.AtEdge(Position) || !map.RoomFor(this,Position)) SeekRefuge(map,tick);
                }
                return;
            }
            if (alarmUntil > 0 && UnderFire(tick) && Withdrawing) return;

            // Injury and exhaustion share one condition slot. A wounded walker
            // still needs a physical break, without losing their injury.
            bool spent = Health == Condition.Exhausted || Fatigue > .91f;
            bool hurt = Health == Condition.Injured && Injuries > restedInjuries;
            if (!spent)
            {
                if (Team.Work!=null)
                {
                    if (Team.Work.Building!=null || !hurt && !Pinned && (!UnderFire(tick) || tick<committedUntil)) return;
                }
                else if (Duty != Duty.Moving && Duty != Duty.Waiting) return;
                // Ordinary strain can interrupt a journey once. Severe strain
                // can interrupt again even after an earlier recovery.
                if (!hurt && !Pinned && (tick < committedUntil || Strain < RestThreshold ||
                    (Walking && interruptedOrder == LastOrder)))
                {
                    if (alert && ready && !settledForAlert && !Sheltered && !Walking && Team.Work==null)
                        SeekRefuge(map,tick);
                    return;
                }
            }
            if (Walking) interruptedOrder = LastOrder;
            restedInjuries = Injuries;
            RestUntil = tick + Mathf.RoundToInt(105-100*Composure) + Key%19 + (hurt ? 42 : 0);
            if ((!Sheltered || !map.RoomFor(this,Position)) && SeekRefuge(map,tick)) return;
            steps.Clear();
            Velocity = Vector2.zero;
            Duty = Duty.Resting;
        }

        public void Step(Battlefield map, int tick)
        {
            if (Walking && OnMarch) Team.PrepareMarch(map.Routes,tick);
            else Marching=false;
            // On the way to, or waiting outside, a building that has come down.
            if (Building != null && Building.Collapsed && !Inside) Abandon();
            if (!Mobile)
            {
                if (Health == Condition.Unable && Team.Stats.Human && !Team.Safe &&
                    Aid == lastAid && Duty != Duty.Evacuated && ++Bleeding >= AidDeadline)
                    Die(map);
                lastAid = Aid;
                return;
            }
            if (Team.Stats.Human) ConditionStep(map,tick);
            if (tick < DiveUntil) { DiveStep(map,tick); return; }
            // Pinned down, except a medic crawling to a casualty.
            if (Pinned && Duty!=Duty.SeekingShelter && !Withdrawing && !Inside &&
                (patient == null || Team.Role != Role.Medic)) { Velocity = Vector2.zero; return; }
            if (Inside) { Indoors(map); return; }
            if (Helper != null && (Helper.Position-Position).sqrMagnitude < 2.45f && Health == Condition.Injured)
            {
                steps.Clear();
                Velocity = Vector2.zero;
                Duty = Duty.Resting;
                return;
            }
            if (patient != null && AidStep(map,tick)) return;
            if (Duty == Duty.Resting && tick >= RestUntil && Health != Condition.Exhausted &&
                Fatigue < (Health == Condition.Injured ? .48f : .62f) &&
                (Building != null || Team.Party >= 0 || Strain < RestThreshold*.55f))
            {
                restedInjuries = Injuries;
                committedUntil = tick + 100 + Key%41;
                nextCover = Mathf.Max(nextCover,committedUntil);
                Route(map,Goal,Team.Party >= 0 ? Duty.Returning : Duty.Moving);
            }
            if ((tick+Key)%40==0 && tick>=nextRegroup && OnMarch &&
                !UnderFire(tick) && !HasNews(tick) && HullGap>=36 && !Team.Overwatch)
                Regroup(map,tick);
            TravelStep(map,tick);
            if (Building != null && !Walking && patient == null && Duty != Duty.Resting) Approach(map,tick);
        }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed partial class Section
    {
        public float Spacing;
        public int NextAreaEvent;
        public int Id;
        public readonly int Side, Party;
        public readonly Role Role;
        public readonly Person[] People;
        public readonly PersonReport[] LocalReports;
        public readonly string Call;
        public readonly Profile Stats;
        public Vector2 Destination;
        // The way the last move order pointed, for keeping station on the march
        // and facing on arrival; zero for work and holds.
        public Vector2 Heading;
        internal int MarchOrder=-1;
        public int LastOrder, Radio, NextReport, FreeChannel, DropReady;
        // How far the furthest member trails its station behind the leader, and
        // which half of the section covers while the other moves under fire.
        internal float Straggle;
        internal int Bound;
        internal bool Overwatch, Wiped;
        public Assignment Work;
        // Jobs to take up after this one; whether idle builders pick up planned work by themselves.
        public readonly List<Assignment> Queue = new List<Assignment>();
        // The last job this unit could not reach, so it isn't sent straight back.
        internal Assignment Stuck;
        internal int StuckAt;
        public bool Standby = true;
        public Structure Garrison;
        public bool Safe, Isolated;
        public string Response;
        public Vector2 Position => Leader.Position;

        public Person Leader
        {
            get
            {
                foreach (var p in People) if (p.Mobile) return p;
                return People[0];
            }
        }

        public Section(int id, int side, Role role, string call, Vector2 at, int party,
                       Battlefield map, int firstKey)
        {
            Id = id;
            Side = side;
            Role = role;
            Stats = Profile.Roster[(int)role];
            Call = call;
            Party = party;
            Isolated = party >= 0;
            Radio = role == Role.Scout || Stats.Travel == Travel.Air ? 1 : 0;
            Destination = at;
            People = new Person[party >= 0 ? 3 : Stats.Members];
            LocalReports = new PersonReport[People.Length];
            for (int i = 0; i < People.Length; ++i)
            {
                map.Routes.Nearest(at+Slot(i,new Vector2(side,.19f)),Stats.Travel,out var point);
                int key = firstKey+i;
                People[i] = new Person(Stats.Human ? Surname(key) : call,this,point,key,i);
            }
            if (party >= 0) People[1].Health = Condition.Injured;
            Reserve=Capacity;
            if (Stats.Human) map.Residents.Add(this);
            for (int i=0; i<People.Length; ++i) LocalReports[i] = new PersonReport(People[i],0);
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
            if (heading.sqrMagnitude < .001f) heading = Vector2.right*Side;
            var forward = heading.normalized;
            float phase = Id*1.83f+order*.876f+i*2.39996f;
            float radius = Mathf.Sqrt(i+.17f)*(1.42f+.15f*Mathf.Cos(phase*1.4f))*(1+.48f*Spacing);
            return (forward*(Mathf.Cos(phase)*.82f) + Vector2.Perpendicular(forward)*(Mathf.Sin(phase)*1.17f))*radius;
        }
    }
}
