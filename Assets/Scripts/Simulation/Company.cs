using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Role { Line, Scout, Medic, Engineer, Guard, Warden, Mole, Kite, Kestrel }
    public enum Works { Trench, ForwardBase, Clinic, Fortify }
    public enum Condition { Fit, Injured, Exhausted, Unable }
    public enum Duty { Waiting, Moving, SeekingShelter, Resting, Assisting, Working, Returning, Recovering, Carrying, Evacuated, Holding }
    public enum Disposition { Careful, Steady, Resolute, Impulsive, Kind }
    public enum Intent { Move, Wait, Work, Airlift, Garrison }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class Profile
    {
        public readonly string Name, Description;
        public readonly int Members, Cost, Personnel;
        public readonly float Speed;
        public readonly Travel Travel;
        public bool Human => Travel == Travel.Foot;
        public float Eye => Travel == Travel.Air ? 8 : Human ? 1.59f : 2.24f;

        Profile(string name, string description, Travel travel, int members, int cost, float speed, int crew = 0)
        {
            Name = name;
            Description = description;
            Members = members;
            Personnel = crew > 0 ? crew : members;
            Cost = cost;
            Travel = travel;
            Speed = speed;
        }

        public static readonly Profile[] Roster =
        {
            new Profile("Light platoon", "Twelve people under a single order.", Travel.Foot, 12, 100, 2.65f),
            new Profile("Scouts", "Small, mobile team.", Travel.Foot, 3, 50, 3.37f),
            new Profile("Medics", "Leave formation to assist people in distress.", Travel.Foot, 3, 65, 2.72f),
            new Profile("Engineers", "Build a forward base or a clinic.", Travel.Foot, 4, 55, 2.46f),
            new Profile("Guard", "Steady on long assignments. Carries heavier kit.", Travel.Foot, 5, 90, 2.28f),
            new Profile("Armored carrier", "Fast ground liaison. Must drive around excavations.", Travel.Wheel, 1, 140, 7.7f, 2),
            new Profile("Excavator", "Drag a line to commission new earthworks.", Travel.Wheel, 1, 105, 3.35f),
            new Profile("Quadrotor", "An airborne observer. Sends dated reports to command.", Travel.Air, 1, 55, 9.5f),
            new Profile("Tiltrotor", "Place a platoon from reserve at its location.", Travel.Air, 1, 155, 13.2f, 3)
        };
    }

    // These value records cross the boundary between the world and a command post.
    // They deliberately contain no references to a physical actor or detachment.
    public readonly struct PersonReport
    {
        public readonly string Name;
        public readonly Vector2 Position, Facing;
        public readonly Condition Condition;
        public readonly Duty Duty;
        public readonly float Fatigue, Strain;
        public readonly Disposition Temper;
        public readonly int Experience, Injuries, Building;
        public string Grade => Experience >= 60 ? "Sgt" : Experience >= 30 ? "Cpl" : Experience >= 12 ? "LCpl" : "Pvt";
        public readonly int At;
        public readonly Sighting? Direct, Shared;
        public int SawAt => Direct?.At ?? -1;
        public int HeardAt => Shared?.At ?? -1;
        public readonly bool Sheltered;

        internal PersonReport(Person p, int tick)
        {
            At = tick;
            Name = p.Name;
            Position = p.Position;
            Facing = p.Facing;
            Duty = p.Duty;
            Condition = p.Health;
            Fatigue = p.Fatigue;
            Strain = p.Strain;
            Temper = p.Temper;
            Experience = p.Experience;
            Injuries = p.Injuries;
            Direct = p.Seen;
            Shared = p.Heard;
            Sheltered = p.Sheltered;
            Building = p.Inside ? p.Building.Id : -1;
        }
    }

    public readonly struct Sighting
    {
        public readonly int Key, At;
        public readonly string Source;
        public readonly Vector2 Position, Facing;
        public readonly Role Shape;

        public Sighting(int key, int at, string source, Vector2 position, Vector2 facing, Role shape)
        {
            Key = key;
            At = at;
            Source = source;
            Position = position;
            Facing = facing;
            Shape = shape;
        }
    }

    // The unit on the command map is the last received roll call, not the simulation object.
    public sealed class Group
    {
        public readonly int Id, Party;
        public readonly string Call;
        public readonly string Number;
        public readonly Role Role;
        public Profile Stats => Profile.Roster[(int)Role];
        public PersonReport[] People { get; internal set; }
        public Vector2 Position { get; internal set; }
        public Vector2 Destination { get; internal set; }
        public int ReportedAt { get; internal set; }
        public int ReceivedAt { get; internal set; }
        public int Acknowledged { get; internal set; }
        public int Issued { get; internal set; }
        public int OrderedAt { get; internal set; }
        public int Radio { get; internal set; }
        public int Wounded { get; internal set; }
        public int Present { get; internal set; }
        public float LinkSeconds { get; internal set; }
        public bool EnRoute { get; internal set; }
        public bool Safe { get; internal set; }
        public bool Busy { get; internal set; }
        public bool Contact { get; internal set; }
        public bool Ready => Present > 0 && !Safe;
        public bool Pending => Issued > Acknowledged;
        public string Task { get; internal set; }
        // The building this unit last reported holding, and how many are inside.
        public int Garrison { get; internal set; } = -1;
        // The building this unit was last ordered to hold, until another order.
        public int Target { get; internal set; } = -1;
        public int Held { get; internal set; }
        public string GarrisonName { get; internal set; }
        public string Feedback { get; internal set; }
        public readonly List<Vector2> Course = new List<Vector2>();
        internal int CourseRevision = -1;
        public string Place { get; internal set; }
        public bool ActiveOrder => Pending || EnRoute || Busy;
        // Rebuilt only when a report arrives or an order is issued or acknowledged.
        public string Activity
        {
            get
            {
                if (activityKey != (ReportedAt,Issued,Acknowledged,Garrison))
                {
                    activityKey = (ReportedAt,Issued,Acknowledged,Garrison);
                    activity = Describe();
                }
                return activity;
            }
        }
        string activity;
        (int,int,int,int) activityKey = (-2,0,0,0);

        string Describe()
        {
            {
                if (Safe) return "Home";
                if (!Ready) return "Needs aid";
                if (Party>=0) return "Returning to FOB";
                if (Pending) return Task=="Move" ? "Sent to "+Place : "Sent: "+Task;
                if (Busy) return EnRoute ? "To site "+Place : Task;
                if (Garrison >= 0 && !EnRoute) return (Contact ? "Under fire in " : "Holding ")+GarrisonName;
                if (EnRoute && People[0].Duty==Duty.Moving) return "Moving to "+Place;
                foreach (var p in People)
                {
                    if (p.Duty==Duty.Carrying) return "Moving casualty";
                    if (p.Duty==Duty.Assisting) return "Helping";
                    if (p.Duty==Duty.SeekingShelter) return "Seeking shelter";
                }
                if (EnRoute) return "Moving to "+Place;
                if (Wounded>0) return "Injured";
                foreach (var p in People) if (p.Duty==Duty.Resting) return "Resting";
                return Contact ? "In contact" : "Idle";
            }
        }
        internal Group(int id, string call, Role role, int party, int rosterNumber)
        {
            Id = id;
            Call = call;
            Number = rosterNumber>0 ? rosterNumber.ToString() : null;
            Role = role;
            Party = party;
            ReportedAt = -1;
        }
    }

    public sealed class Assignment
    {
        public Works Type;
        public Vector2 Start, End;
        public int Paid, Staff, Done, Length, Workers;
        public float Elapsed, Reach;
        public Structure Building;
        public float Progress => Type == Works.Trench ? (float)Done / Length : Mathf.Min(1, Elapsed / 12);
    }

    public sealed class Site
    {
        public Works Type;
        public Vector2 Position;
        public SupplyRun Run;
        public string Name;
    }

    public sealed class SearchSite
    {
        public readonly string Name;
        public readonly Vector2 Position;
        public Group Party { get; internal set; }
        public bool Home => Party != null && Party.Safe;
        public bool NeedsAid => Party != null && !Home && Party.Present < Party.People.Length;
        public string State => Home ? "HOME" : Party == null ? "MISSING" : NeedsAid ? "NEEDS AID" : "RETURNING";

        public SearchSite(string name, Vector2 position)
        {
            Name = name;
            Position = position;
        }
    }
}
