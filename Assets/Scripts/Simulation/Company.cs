using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Role { Line, Scout, Medic, Engineer, Guard, Warden, Mole, Kite, Kestrel }
    public enum Works { Trench, ForwardBase, Clinic, Fortify, Barracks, MotorPool, Helipad, Watchtower, Bunker, MGNest, Sandbags, Wire, TankTraps }
    public enum Condition { Fit, Injured, Exhausted, Unable, Dead }
    public enum Stance { Stand, Crouch, Prone }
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

    // Everything the company can build by hand. Engineers walk to the site and
    // work; the more of them on site, the sooner it stands. Lines are laid
    // along a dragged path and priced per metre. Production buildings decide
    // where each kind of unit musters and whether it can be recruited at all.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class Blueprint
    {
        public readonly Works Type;
        public readonly string Name, Model, Description;
        public readonly bool Defence, Line;
        public readonly Role Builder;
        // Supplies (per metre for lines), personnel taken from the pool.
        public readonly int Cost, Staff;
        // Seconds of a full crew's work (per metre for lines).
        public readonly float Seconds;
        // Footprint radius: placement clearance, blocked ground and work ring.
        public readonly float Radius;
        public readonly int Slots;
        public bool Placeable => Type != Works.Fortify;
        public bool Garrison => Type == Works.Watchtower || Type == Works.Bunker || Type == Works.MGNest;

        Blueprint(Works type, string name, string model, string description, bool defence, Role builder,
                  int cost, int staff, float seconds, float radius, bool line = false, int slots = 0)
        {
            Type = type;
            Name = name;
            Model = model;
            Description = description;
            Defence = defence;
            Builder = builder;
            Cost = cost;
            Staff = staff;
            Seconds = seconds;
            Radius = radius;
            Line = line;
            Slots = slots;
        }

        public static Blueprint Of(Works type) => Catalog[(int)type];

        // The building that trains each role. FOB Alder always counts as a forward base.
        public static Works Trains(Role role) => role switch
        {
            Role.Line or Role.Guard => Works.Barracks,
            Role.Warden or Role.Mole => Works.MotorPool,
            Role.Kite or Role.Kestrel => Works.Helipad,
            _ => Works.ForwardBase
        };

        public static readonly Blueprint[] Catalog =
        {
            new Blueprint(Works.Trench, "Trench", "Cut", "An excavator digs a fighting trench. Cover for anyone inside.",
                true, Role.Mole, 2, 0, 1, 1.65f, line: true),
            new Blueprint(Works.ForwardBase, "Forward base", "Command",
                "Musters engineers, scouts and medics. Three more unit slots, its own supply road and better comms.",
                false, Role.Engineer, 125, 4, 30, 6.7f, slots: 3),
            new Blueprint(Works.Clinic, "Clinic", "Clinic", "Casualties nearby recover far faster.",
                false, Role.Engineer, 65, 2, 18, 3.75f),
            new Blueprint(Works.Fortify, "Fortify", "Frame", "Sandbag and shore a building.",
                true, Role.Engineer, Structure.Price, 0, 12, 0),
            new Blueprint(Works.Barracks, "Barracks", "Barracks", "Trains light platoons and guards. Two more unit slots.",
                false, Role.Engineer, 90, 2, 26, 5.6f, slots: 2),
            new Blueprint(Works.MotorPool, "Motor pool", "MotorPool", "Builds armored carriers and excavators.",
                false, Role.Engineer, 110, 2, 30, 6.6f, slots: 1),
            new Blueprint(Works.Helipad, "Helipad", "Helipad", "Launches quadrotors and the tiltrotor.",
                false, Role.Engineer, 100, 2, 24, 7.8f, slots: 1),
            new Blueprint(Works.Watchtower, "Watchtower", "Watchtower", "Four people on top see over hedges and walls.",
                true, Role.Engineer, 45, 0, 16, 2.1f),
            new Blueprint(Works.Bunker, "Bunker", "Bunker", "A roofed, dug-in post for five. Very hard to break.",
                true, Role.Engineer, 70, 0, 24, 3),
            new Blueprint(Works.MGNest, "MG nest", "MGNest", "A sandbagged gun pit for a crew of three.",
                true, Role.Engineer, 35, 0, 10, 2),
            new Blueprint(Works.Sandbags, "Sandbag wall", "Sandbags", "Waist-high cover. People vault it; vehicles can't cross.",
                true, Role.Engineer, 2, 0, .8f, 1, line: true),
            new Blueprint(Works.Wire, "Wire", "Wire", "Concertina wire stops people on foot. Vehicles roll over it.",
                true, Role.Engineer, 1, 0, .4f, .8f, line: true),
            new Blueprint(Works.TankTraps, "Tank traps", "TankTraps", "Steel hedgehogs stop vehicles. People walk through.",
                true, Role.Engineer, 3, 0, .6f, 1.2f, line: true),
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
        public float Suppression => Strain;
        public readonly Stance Stance;
        public readonly int Grenades;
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
            Stance = p.Stance;
            Grenades = p.Grenades;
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
        public float Elapsed, Reach, Yaw;
        public Structure Building;
        public Blueprint Plan => Blueprint.Of(Type);
        public bool Line => Plan.Line;
        public float Seconds => Plan.Line ? Plan.Seconds*Mathf.Max(1,Length) : Plan.Seconds;
        public float Progress => Type == Works.Trench ? (float)Done / Length : Mathf.Min(1, Elapsed / Seconds);
        // Where the crew works now: the site, or the next metre of a line.
        public Vector2 Focus => Line && Length > 0 ? Vector2.Lerp(Start, End, Mathf.Min(1,(Done+.5f)/Length)) : Start;
    }

    public sealed class Site
    {
        public Works Type;
        public Vector2 Position;
        public float Yaw;
        public SupplyRun Run;
        public string Name;
        public Blueprint Plan => Blueprint.Of(Type);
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
