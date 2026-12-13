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
        public bool HasNews(int tick) => (Seen.HasValue && tick - Seen.Value.At < 85)
                                        || (Heard.HasValue && tick - Heard.Value.At < 85);

        readonly List<Vector2> steps = new List<Vector2>();
        int cursor, plannedAt;
        Vector2 destination;
        Person patient;

        public Person(string name, Section team, Vector2 at, int key, int slot)
        {
            Name = name;
            Team = team;
            ReportName = team.Stats.Human ? $"{team.Call} · {name}" : team.Call;
            Key = key;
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
            LastOrder = number;
            Goal = at;
            if (Relocate(at)) return true;
            if (!Mobile || patient != null || Health == Condition.Exhausted) return true;
            return Route(map, Goal, Team.Party >= 0 ? Duty.Returning : Duty.Moving);
        }

        bool Route(Battlefield map, Vector2 point, Duty next)
        {
            cursor = 0;
            destination = point;
            plannedAt = map.Routes.Revision;
            if ((Position-point).sqrMagnitude < .02f)
            {
                steps.Clear();
                Duty = next;
                return true;
            }
            if (!Borrow(map.Routes,point) && !map.Routes.Plan(Position,point,Team.Stats.Travel,steps))
            {
                Duty = Duty.Waiting;
                return false;
            }
            Duty = next;
            return true;
        }

        // Join the leader's planned path where it is in sight and leave it where the
        // own end point is, instead of searching the whole district again. A platoon
        // order costs one search, not twelve, and the column follows one road.
        bool Borrow(Routes nav, Vector2 point)
        {
            var guide = Team.Leader;
            if (guide == this || guide.LastOrder != LastOrder || !guide.Walking || Team.Stats.Travel != Travel.Foot ||
                (point-guide.destination).sqrMagnitude > 15*15 || !nav.Free(Position,Travel.Foot) ||
                !nav.Nearest(point,Travel.Foot,out var end,3)) return false;
            var path = guide.steps;
            int entry = -1, exit = -1;
            for (int i = Mathf.Min(path.Count-1,guide.cursor+3); i >= guide.cursor && entry < 0; --i)
                if (nav.OpenSegment(Position,path[i],Travel.Foot)) entry = i;
            for (int i = path.Count-1; i >= entry && entry >= 0 && exit < 0; --i)
                if (nav.OpenSegment(path[i],end,Travel.Foot)) exit = i;
            if (exit < 0) return false;
            steps.Clear();
            for (int i = entry; i <= exit; ++i) steps.Add(path[i]);
            if ((steps[steps.Count-1]-end).sqrMagnitude > .0001f) steps.Add(end);
            return true;
        }

        public void See(Sighting report)
        {
            Seen = report;
            if (Team.Stats.Human && !Walking && (report.Position-Position).sqrMagnitude > .001f)
                Facing = (report.Position-Position).normalized;
        }

        public void Hear(Sighting report)
        {
            if (!Heard.HasValue || Heard.Value.At < report.At) Heard = report;
        }

        public void Assist(Battlefield map, Person other)
        {
            if (other == null || other == this || other.Helper != null || patient != null || other.Health == Condition.Dead ||
                !other.Team.Stats.Human || (Walking && Duty == Duty.Moving && Team.Role != Role.Medic) ||
                !Mobile || Health != Condition.Fit || Team.Work != null || Pinned ||
                Duty == Duty.SeekingShelter || !Team.Stats.Human || Inside || other.Inside) return;
            if (!Route(map,other.Position,Duty.Assisting)) return;
            patient = other;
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
        }

        bool AidStep(Battlefield map,int tick)
        {
            if (patient.Team.Safe || patient.Health == Condition.Dead || patient.Health == Condition.Fit || patient.Health == Condition.Exhausted ||
                (patient.Position-Position).sqrMagnitude > 23*23)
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
                patient.Position = map.Routes.Free(trailing,Travel.Foot) ? trailing : Position;
                patient.Facing = Facing;
                if (!Walking)
                {
                    patient.Duty = Duty.Recovering;
                    Duty = Duty.Assisting;
                }
                return true;
            }
            if ((patient.Position-Position).sqrMagnitude < 2.38f)
            {
                steps.Clear();
                Velocity = Vector2.zero;
                if (patient.Health == Condition.Unable && patient.Aid == 0)
                {
                    var refuge = map.Sheltered(patient.Position) ? patient.Position : map.Shelter(patient.Position,patient.Key);
                    if ((refuge-Position).sqrMagnitude > 4 && Route(map,refuge,Duty.Carrying))
                    {
                        patient.Aid = .001f;
                        patient.Duty = Duty.Evacuated;
                        Dragging = Strain > .1f || HasNews(tick) || patient.HasNews(tick);
                        return true;
                    }
                }
                if ((patient.Position-Position).sqrMagnitude > .016f) Facing = (patient.Position-Position).normalized;
                patient.ReceiveAid(Skirmish.Step/(Team.Role == Role.Medic ? 4 : 8));
                return true;
            }
            if (tick%14 == Key%14 && !Route(map,patient.Position,Duty.Assisting))
            {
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

        void ConditionStep(Battlefield map, int tick)
        {
            Strain = Mathf.Max(0,Strain-.18f*Skirmish.Step);
            Fatigue = Mathf.Clamp01(Fatigue + Skirmish.Step * (Walking ? .0063f : -.029f));
            if (Health == Condition.Fit && Fatigue > .91f) Health = Condition.Exhausted;
            if (Health == Condition.Exhausted && Fatigue < .5f) Health = Condition.Fit;
            React(map,tick);
            if (Health == Condition.Exhausted && !Inside && patient == null &&
                Duty != Duty.Resting && Duty != Duty.SeekingShelter && tick >= RestUntil)
            {
                Route(map,map.Shelter(Position,Key),Duty.SeekingShelter);
                RestUntil = tick + 100 + Key%56;
            }
        }

        public void Step(Battlefield map, int tick)
        {
            if (!Mobile)
            {
                if (Health == Condition.Unable && Team.Stats.Human && !Team.Safe &&
                    Aid == lastAid && Duty != Duty.Evacuated && ++Bleeding >= 1800)
                    Die();
                lastAid = Aid;
                return;
            }
            if (Team.Stats.Human) ConditionStep(map,tick);
            if (tick < DiveUntil) { DiveStep(map,tick); return; }
            if (Pinned && !Withdrawing && !Inside) { Velocity = Vector2.zero; return; }
            if (Inside) { Indoors(map); return; }
            if (Helper != null && (Helper.Position-Position).sqrMagnitude < 2.45f && Health == Condition.Injured)
            {
                Velocity = Vector2.zero;
                Duty = Duty.Resting;
                return;
            }
            if (patient != null && AidStep(map,tick)) return;
            if (Duty == Duty.Resting && tick >= RestUntil && Fatigue < .9f)
            {
                RestUntil = tick + 72;
                Route(map,Goal,Team.Party >= 0 ? Duty.Returning : Duty.Moving);
            }
            TravelStep(map,tick);
            if (Building != null && !Walking && patient == null && Duty != Duty.Resting) Approach(map,tick);
        }
    }

    internal sealed class Section
    {
        public int Id;
        public readonly int Side, Party;
        public readonly Role Role;
        public readonly Person[] People;
        public readonly PersonReport[] LocalReports;
        public readonly string Call;
        public Profile Stats => Profile.Roster[(int)Role];
        public Vector2 Destination;
        public int LastOrder, Radio, NextReport, FreeChannel, DropReady;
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
            Call = call;
            Party = party;
            Isolated = party >= 0;
            Radio = role == Role.Scout || Stats.Travel == Travel.Air ? 1 : 0;
            Destination = at;
            People = new Person[party >= 0 ? 3 : Stats.Members];
            LocalReports = new PersonReport[People.Length];
            string[] names = { "Vale", "Ives", "Harper", "Moss", "Kim", "Meyer", "Cole", "Ali",
                "Reed", "Chen", "Rahim", "Lowe", "Silva", "Quinn", "Bauer", "Bell", "Park", "Gray",
                "Osei", "Hart", "Santos", "Yuen", "Lin", "Price", "Diaz", "Morgan", "Flynn", "Ray",
                "Wells","Mira","Arden","Luca","Vega","Paik","Wong","Omar","Lind","Boone","Casey","Zhang",
                "Roland","Salim","Chase","Burke","Parkes","Kato","Nash","Wood","Khan","Tate","Long","Cruz" };
            for (int i = 0; i < People.Length; ++i)
            {
                map.Routes.Nearest(at+Slot(i,new Vector2(side,.19f)),Stats.Travel,out var point);
                int key = firstKey+i;
                People[i] = new Person(Stats.Human ? names[key % names.Length] : call,this,point,key,i);
            }
            if (party >= 0) People[1].Health = Condition.Injured;
            for (int i=0; i<People.Length; ++i) LocalReports[i] = new PersonReport(People[i],0);
        }

        // Irregular arrival area, reseeded for each order. A platoon is one
        // selectable group but its members don't march in a rigid triangle.
        public Vector2 Slot(int i,Vector2 heading,int order=0)
        {
            if (i == 0) return Vector2.zero;
            if (heading.sqrMagnitude < .001f) heading = Vector2.right*Side;
            var forward = heading.normalized;
            float phase = Id*1.83f+order*.876f+i*2.39996f;
            float radius = Mathf.Sqrt(i+.17f)*(1.42f+.15f*Mathf.Cos(phase*1.4f));
            return (forward*(Mathf.Cos(phase)*.82f) + Vector2.Perpendicular(forward)*(Mathf.Sin(phase)*1.17f))*radius;
        }
    }
}
