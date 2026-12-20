using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Role
    {
        Line=0, Scout=1, Medic=2, Engineer=3, Guard=4, Warden=5, Mole=6, Hauler=7, Ambulance=8,
        Workshop=9, AntiArmor=10, Tank=11, IFV=12, AFV=13, Sniper=14, Specialist=15, Mortar=16, Drone=17,
        Badger=18, Sokol=19, Branik=20, Katyusha=21
    }
    public enum Works { Trench, ForwardBase, Clinic, Fortify, Bunker, MGNest, Sandbags, Wire, TankTraps, Depot, Relay, Bunkhouse, Outpost }
    public enum Condition { Fit, Injured, Exhausted, Unable, Dead }
    public enum Stance { Stand, Crouch, Prone }
    public enum Duty { Waiting, Moving, SeekingShelter, Resting, Assisting, Working, Returning, Recovering, Carrying, Evacuated, Holding }
    public enum Disposition { Careful, Steady, Resolute, Impulsive, Kind }
    public enum Intent { Move, Hold, Work, Garrison, Mission, Supply, SupplyWait }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class Profile
    {
        internal static readonly (int xp,string name)[] Grades = { (0,"Pvt"), (12,"LCpl"), (30,"Cpl"), (60,"Sgt") };
        public readonly string Name, Description;
        internal Role Family { get; private set; }
        internal string Model { get; private set; }
        internal string RivalModel { get; private set; }
        internal string FreeModel { get; private set; }
        internal string NameFor(bool freeTowns) => !freeTowns || this==Runner ? Name : Family switch
        {
            Role.Line => "Volunteers", Role.Medic => "Rescue crew",
            Role.Guard => "Town guard", Role.Drone => "Survey crew",
            Role.Warden => "Dorna Utility", Role.Mole => "Dorel Excavator",
            Role.Hauler when this!=FieldBus => "Branik Flatbed",
            _ => Name
        };
        internal string RivalName => Family switch
        {
            Role.Warden => "Zubr carrier",
            Role.IFV => "Veles IFV",
            Role.AFV => "Sova MRAP",
            Role.Tank => "Grom heavy tank",
            Role.Hauler => "Kedr supply truck",
            Role.Ambulance => "Lipa ambulance", Role.Mole => "Krot excavator",
            _ => Name
        };
        // Infantry share a rig and swap uniforms. Vehicles use a complete faction model.
        internal string ModelFor(Faction faction) => Battery(Family) ? RivalModel : Human ? Model : SkinFor(faction);
        internal string SkinFor(Faction faction) => faction switch
        {
            Faction.Frontier => RivalModel,
            Faction.FreeTowns when HasDistrictModel(Family) => FreeModel,
            _ => Model
        };
        internal bool SwapsUniform(Faction faction) => Human && SkinFor(faction)!=Model;
        internal string NameFor(Faction faction) => faction==Faction.Frontier ? RivalName : NameFor(faction==Faction.FreeTowns);
        // Orders and calls use the job. The unit details retain the district model.
        internal string OrderName(Faction faction) => Human ? NameFor(faction) : Family switch
        {
            Role.Hauler when this==FieldBus => "Command bus",
            Role.AFV => "MRAP",
            Role.IFV => "Infantry support",
            Role.Warden when faction==Faction.FreeTowns => "Utility pickup",
            _ => Name
        };
        internal int OrderId { get; private set; }
        internal readonly int RelayRange;
        public readonly int Members, Cost, Personnel, Cargo;
        internal int ReplacementCost => (Cost+Members-1)/Members;
        internal int RepairCost => Mathf.Max(1,Mathf.RoundToInt(.4f*Cost/Durability(Family)));
        public int StockLimit(int members) => this==Runner ? 0 : Human ? members*12 : Cargo;
        internal int PersonalStores { get; private set; }
        internal int RoundCost => Family switch
        {
            Role.Badger=>10, Role.Sokol or Role.Katyusha=>20, Role.Branik=>30, Role.Tank or Role.AntiArmor=>6, _=>1
        };
        internal static bool RocketBattery(Role role) => role is Role.Branik or Role.Katyusha;
        internal static bool Battery(Role role) => role is Role.Badger or Role.Sokol || RocketBattery(role);
        internal static bool Indirect(Role role) => role==Role.Mortar || Battery(role);
        internal static Faction BatteryFaction(Role role) => role switch
        {
            Role.Badger=>Faction.Union, Role.Sokol or Role.Katyusha=>Faction.Frontier,
            Role.Branik=>Faction.FreeTowns, _=>throw new System.ArgumentOutOfRangeException(nameof(role))
        };
        internal bool CanScreen => Family is Role.Badger or Role.Mortar;
        internal float MinRange => Family switch
        {
            Role.Badger=>90, Role.Sokol=>230, Role.Branik=>215, Role.Katyusha=>240, _=>Skirmish.MortarMinimum
        };
        internal float MaxRange => Family switch
        {
            Role.Badger=>440, Role.Sokol=>450, Role.Branik=>435, Role.Katyusha=>410, _=>Skirmish.MortarMaximum
        };
        internal int MissionRounds => Family switch
        {
            Role.Badger or Role.Branik=>4, Role.Sokol=>3, Role.Katyusha=>16, _=>Skirmish.EffectRounds
        };
        internal int SetTicks => Family switch
        {
            Role.Branik=>7*Production.TicksPerSecond, Role.Badger=>12*Production.TicksPerSecond,
            Role.Sokol=>16*Production.TicksPerSecond, Role.Katyusha=>18*Production.TicksPerSecond,
            _=>Skirmish.LayTicks
        };
        internal int PackTicks => (Family switch { Role.Branik=>4, Role.Badger=>7, Role.Katyusha=>10, _=>8 })*Production.TicksPerSecond;
        internal int BlastCapacity => Family==Role.Tank ? PersonalStores/2 : 0;
        public float Speed { get; private set; }
        internal (VehicleSpec union,VehicleSpec frontier,VehicleSpec free) Vehicles { get; private set; }
        public readonly Travel Travel;
        public bool Human => Travel == Travel.Foot;
        internal bool CanCapture => this!=Runner && Family is Role.Line or Role.Guard or Role.AntiArmor or Role.Sniper;
        // Passenger places are separate from the permanent vehicle crew.
        internal readonly int Seats;
        // The section owns orders and reports. Equipment belongs to the slot,
        // including when a replacement fills it or someone else takes command.
        internal Profile Member(int slot) => Family switch
        {
            Role.AntiArmor when slot==1 => Roster[(int)Role.Guard],
            Role.AntiArmor when slot==2 => Roster[(int)Role.Line],
            Role.Guard when slot!=0 && slot!=3 => Roster[(int)Role.Line],
            Role.Sniper when slot==1 => Roster[(int)Role.Line],
            _ => this
        };

        public static bool Armored(Role role) => role is Role.Warden or Role.Tank or Role.IFV or Role.AFV or Role.Badger;
        internal bool DirectArmor => Armored(Family) && !Battery(Family);
        internal bool MountedGun => Family is Role.Warden or Role.AFV;
        internal bool ArmoredSupply => Cargo>0 && DirectArmor;
        // The primary weapon before taking a post. Shared chassis variants have the same reach.
        internal float DirectRange => DirectArmor ? Vehicles.union.Gun.Range :
            Family==Role.AntiArmor ? Person.AntiArmorRange : Person.RangeAgainstInfantry(Family);
        public static int Durability(Role role) => VehicleLibrary.Durability(role);
        public float Eye => Human ? 1.59f : 2.24f;

        Profile(string name, string description, Travel travel, int members, int cost, float speed=0, int crew = 0, int cargo = 0, int relay = 0, int seats = 0)
        {
            Name = name;
            Description = description;
            if (relay>0) Description+=$" Speeds messages within {relay} m.";
            if (cargo>0) Description+=$" Carries {cargo} stores.";
            if (travel == Travel.Foot && members > 6) throw new System.ArgumentOutOfRangeException(nameof(members));
            Members = members;
            Personnel = crew > 0 ? crew : members;
            Cargo = cargo;
            Seats = seats;
            RelayRange = relay;
            Cost = cost;
            Travel = travel;
            Speed = travel==Travel.Foot ? speed*1.22f : speed;
        }

        // Retain model, portrait, radio and order IDs across roster changes.
        internal static bool Retired(Role role) => role is Role.Specialist or Role.Workshop;
        // Shared rifle art does not change a soldier's job or weapon range.
        internal static Role Rig(Role role) => role is Role.Engineer or Role.Scout ? Role.Line : role;
        // The rest of the roster uses the standard rig with Free Towns paint.
        internal static bool HasDistrictModel(Role role) => Rig(role) is Role.Line or Role.Medic or Role.Guard or
            Role.AntiArmor or Role.Drone or Role.Warden or Role.Mole or Role.Hauler;

        public static readonly Profile[] Roster =
        {
            new Profile("Infantry", "Six soldiers move together, capture bases and hold town blocks.", Travel.Foot, 6, 180, 2.65f),
            new Profile("Recon team", $"Observe a sector up to {Person.ReconRange:0} m away and report contacts.", Travel.Foot, 3, 135, 3.37f),
            new Profile("Medics", "Treat nearby wounded soldiers and carry those who cannot walk.", Travel.Foot, 3, 105, 2.72f),
            new Profile("Combat engineers", "Lay and clear mines, build defences, repair vehicles and salvage wrecks.", Travel.Foot, 3, 160, 2.46f),
            new Profile("Gunners", "Two gunners and three riflemen.", Travel.Foot, 5, 200, 2.28f),
            new Profile("Carrier", "Roof MG. Park to resupply.", Travel.Wheel, 1, 240,crew:2,cargo:120,seats:6),
            new Profile("Excavator", "Builds every structure and digs trenches. Order infantry to help at the work site.", Travel.Wheel, 1, 150),
            new Profile("Supply truck", "Park to resupply units. Refill at stocked bases or depots.", Travel.Wheel,1,150,crew:2,cargo:360,seats:12),
            new Profile("Ambulance", "Park to treat nearby casualties out of danger.", Travel.Wheel,1,180,crew:3,seats:4),
            new Profile("Workshop", "", Travel.Wheel,1,145,crew:2,seats:4),
            new Profile("AT team", "One launcher, one gunner and one rifleman.", Travel.Foot,3,195,2.48f),
            new Profile("Tank", "Slow, heavy armor. Cannot claim a base alone.", Travel.Wheel,1,580,crew:4),
            new Profile("Badger IFV", "Autocannon. Park to resupply.", Travel.Wheel,1,390,crew:3,cargo:120,seats:8),
            new Profile("Swift MRAP", "Blast floor and roof MG. Park to resupply.", Travel.Wheel,1,280,crew:2,cargo:120,seats:6),
            new Profile("Marksmen", $"Pins exposed infantry out to {Person.SniperRange:0} m.", Travel.Foot,2,280,1.95f),
            new Profile("Specialists", "", Travel.Foot,4,105,3.05f),
            // A 60 mm mortar and about twenty rounds between three: slower than riflemen.
            new Profile("Mortars", $"Halts to fire on enemies reported {Skirmish.MortarMinimum:0} to {Skirmish.MortarMaximum:0} m off. Alt/Option + right-click: fire mission.", Travel.Foot,3,270,2.3f),
            new Profile("Drones", $"Scouts a {VehicleLibrary.DroneRadius:0} m radius. Can dive on enemies.", Travel.Foot,2,180,2.8f),
            new Profile("Badger M81","Short-range tracked mortar. Fires smoke twice as fast as HE, then packs automatically.",Travel.Wheel,1,425,crew:4),
            new Profile("Sokol 122","Truck howitzer. Fires three shells at one position.",Travel.Wheel,1,545,crew:5),
            new Profile("Branik Four","Rocket flatbed. Fires two pairs across a road.",Travel.Wheel,1,490,crew:3),
            new Profile("Katyusha","Sweep a wide area with 16 rockets. Stop early to save rounds.",Travel.Wheel,1,760,crew:6)
        };

        // The command bus shares the truck's cost and crew, but has its own order ID after the stable role IDs.
        internal static readonly Profile FieldBus=new("Branik Command","Park to extend radio coverage for nearby units.",Travel.Wheel,1,
            Roster[(int)Role.Hauler].Cost,crew:Roster[(int)Role.Hauler].Personnel,cargo:90,relay:50,seats:18) { Family=Role.Hauler, Model="FieldBus" };
        // An outpost hires its own courier. It shares the infantry rig, never a combat slot.
        internal static readonly Profile Runner=new("Runner","Outpost supplies and reports",Travel.Foot,1,40,3.15f)
            { Family=Role.Line, Model="Line" };
        internal static readonly Profile[] SharedOrders, Batteries;
        internal static readonly Profile[] Orders=new Profile[Roster.Length+2];

        static Profile()
        {
            Roster.CopyTo(Orders,0);
            Orders[Roster.Length]=FieldBus;
            Orders[Roster.Length+1]=Runner;
            for (int i=0;i<Orders.Length;i++)
            {
                var profile=Orders[i];
                profile.OrderId=i;
                if (i<Roster.Length)
                {
                    profile.Family=(Role)i;
                    profile.Model=profile.Family switch
                    {
                        Role.Badger=>"IFV", Role.Sokol or Role.Branik or Role.Katyusha=>"Hauler", _=>Rig(profile.Family).ToString()
                    };
                }
                bool battery=Battery(profile.Family);
                if (battery)
                    profile.RivalModel=profile.FreeModel=profile.Family switch
                    {
                        Role.Sokol or Role.Katyusha=>"RivalHauler", Role.Branik=>"FreeHauler", _=>profile.Model
                    };
                else
                {
                    profile.RivalModel="Rival"+profile.Model;
                    profile.FreeModel="Free"+profile.Model;
                }
                // Starting stores for armour read the gun on the resolved chassis.
                if (!profile.Human)
                {
                    profile.Vehicles=VehicleLibrary.Variants(profile);
                    profile.Speed=profile.Vehicles.union.Speed;
                }
                if (profile!=Runner && (profile.Human || Armored(profile.Family) || battery))
                    profile.PersonalStores=Person.StartingStores(profile.Family);
            }
            Batteries=System.Array.FindAll(Roster,p=>Battery(p.Family));
            SharedOrders=System.Array.FindAll(Roster,p=>!Battery(p.Family));
        }
    }

    // Lines follow a dragged path. Earthworks take time even when supplies are free.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class Blueprint
    {
        public readonly Works Type;
        public readonly string Name, Model, Description;
        public readonly bool Defence, Line;
        // Supplies (per metre for lines), personnel taken from the pool.
        public readonly int Cost, Staff;
        // Work units per site, or per metre for a line.
        public readonly float Work;
        // Footprint across and deep before the yaw; for lines, the strip they occupy.
        public readonly float Width, Depth;
        // The model is authored at Width/Scale by Depth/Scale and drawn squeezed
        // across the ground only, so walls, sandbags and decks keep a soldier's
        // proportions while the footprint stays compact.
        public readonly float Scale;
        public readonly int Slots;
        internal readonly int StockGoal;
        public float Radius { get; }
        // Capture, regrouping and resupply use the unscaled footprint.
        public float Yard { get; }
        readonly string freeModel;
        public bool Placeable => Type != Works.Fortify;
        public bool ProvidesCare => Type is Works.ForwardBase or Works.Clinic or Works.Outpost;
        public bool Adaptable => Type is Works.Clinic or Works.Depot or Works.Relay or Works.Bunkhouse;
        internal bool CanRefit => Adaptable || Type==Works.Bunker;
        public int ConversionCost => Type==Works.Bunker ? Cost-Of(Works.MGNest).Cost : (Cost+1)/2;
        internal int ConversionStaff => Type==Works.Bunker ? 0 : 1;
        internal float ConversionWork => Type==Works.Bunker ? Work-Of(Works.MGNest).Work : Work*.55f;
        public string Service => Type==Works.Clinic ? "Medbay" : Name;
        internal readonly string ConversionLabel;
        public bool Garrison => Type == Works.Bunker || Type == Works.MGNest || Type == Works.Outpost;

        Blueprint(Works type, string name, string model, string description, bool defence,
                  int cost, int staff, float work, float width, float depth, bool line = false, int slots = 0, float scale = 1, int stockGoal = 0)
        {
            Type = type;
            Name = name;
            Model = model;
            if (model is "Command" or "Clinic" or "Depot" or "Bunkhouse" or "Relay") freeModel="Free"+model;
            Description = description;
            if (Adaptable) ConversionLabel="Fit out "+Service;
            Defence = defence;
            Cost = cost;
            Staff = staff;
            Work = work;
            Scale = scale;
            Width = width*scale;
            Depth = depth*scale;
            Line = line;
            Radius=Line ? Width*.5f : .5f*Mathf.Sqrt(Width*Width+Depth*Depth);
            Yard=Radius/Scale;
            Slots = slots;
            StockGoal = stockGoal;
        }

        public static Blueprint Of(Works type) => Catalog[(int)type];

        static readonly Dictionary<string,Blueprint> models;
        static Blueprint()
        {
            models=new(Catalog.Length,System.StringComparer.Ordinal);
            foreach (var plan in Catalog) models.TryAdd(plan.Model,plan);
        }

        internal static string ModelFor(string name,Faction faction) =>
            faction==Faction.FreeTowns && name!=null && models.TryGetValue(name,out var plan) ? plan.freeModel ?? name : name;

        public static float ModelScale(string model) =>
            model!=null && models.TryGetValue(model,out var plan) ? plan.Scale : 1;

        public bool NeedsBase => !Line && !Defence && Type != Works.ForwardBase;

        internal float RequiredWork(float length) => Line ? Work*Mathf.Max(1,length) : Work;
        internal int DirectRate => Type==Works.Trench ? 10 : 4;

        public static readonly Blueprint[] Catalog =
        {
            new Blueprint(Works.Trench, "Trench", "Cut", "Drag a line for your excavator to dig. Trenches cost no supplies.",
                true, 0, 0, 5, 3.3f, 0, line: true),
            new Blueprint(Works.ForwardBase, "Forward base", "Command",
                "Choose this base for new units. Adds a supply road and improves radio coverage.",
                false, 300, 4, 120, 12, 10, slots: 4, scale: .8f, stockGoal: 720),
            new Blueprint(Works.Clinic, "Medbay", "Clinic", "Treats wounded soldiers out of danger. Request medics to bring them here.",
                false, 110, 2, 72, 9, 7, scale: .78f),
            new Blueprint(Works.Fortify, "Fortify", "Frame", "Reinforce a building with sandbags.",
                true, Structure.Price, 0, 48, 0, 0),
            new Blueprint(Works.Bunker, "Bunker", "Bunker", "Five posts under cover. The central slit narrows the gun’s arc.",
                true, 140, 0, 96, 5, 4, scale: .8f),
            new Blueprint(Works.MGNest, "MG nest", "MGNest", "Three open posts with a wide firing arc. Upgrade in place to add a roof.",
                true, 80, 0, 40, 3.5f, 3.5f, scale: .8f),
            new Blueprint(Works.Sandbags, "Sandbag wall", "Sandbags", "Cover on both sides. People and vehicles go around the ends.",
                true, 4, 0, 3.2f, 2, 0, line: true),
            new Blueprint(Works.Wire, "Wire", "Wire", "Concertina wire stops people on foot. Vehicles roll over it.",
                true, 2, 0, 1.6f, 1.6f, 0, line: true),
            new Blueprint(Works.TankTraps, "Tank traps", "TankTraps", "Steel hedgehogs stop vehicles. People walk through.",
                true, 6, 0, 2.4f, 2.4f, 0, line: true),
            new Blueprint(Works.Depot,"Supply depot","Depot","Bulk ammunition storage. Supply trucks refill here.",
                false,130,2,84,10,8,stockGoal:480),
            new Blueprint(Works.Relay,"Radio station","Relay","Speeds up orders and reports for nearby units.",
                false,95,1,64,6,5,scale:.7f),
            new Blueprint(Works.Bunkhouse,"Bunkhouse","Bunkhouse","Increases the number of units you can recruit.",
                false,120,2,76,9,6,slots:4,scale:.78f),
            new Blueprint(Works.Outpost,"Outpost","Outpost","Twelve trench positions, first aid and a supply point. Order crews separately.",
                true,135,0,90,11,11,slots:1,stockGoal:240),
        };
    }

    // These value records cross the boundary between the world and a command post.
    // They deliberately contain no references to a physical actor or detachment.
    // Relative to the reporting side. No identities or counts across the door.
    internal readonly struct EntryReport
    {
        internal readonly int Building, At, Progress;
        internal readonly bool Active, Joined;

        internal EntryReport(int building,int tick,bool joined,int progress)
        {
            Active=true;
            Building=building;
            At=tick;
            Joined=joined;
            Progress=progress;
        }

        internal string Status => !Joined ? "Entrance contested" : Progress switch
        {
            >0 => "Winning at door", <0 => "Losing at door", _ => "Door contested"
        };
    }

    public readonly struct PersonReport
    {
        public readonly int Key;
        public readonly string Name;
        public readonly Vector2 Position, Facing;
        internal readonly Vector2 Aperture;
        internal readonly float WeaponRange;
        public readonly Condition Condition;
        public readonly Duty Duty;
        public readonly float Fatigue, Strain;
        public float Suppression => Strain;
        public readonly Stance Stance;
        public readonly int Grenades, Ammo, BlastAmmo, Reserve;
        internal readonly PersonalKit Kit;
        internal readonly VehicleCrew Crew;
        public readonly Disposition Temper;
        public readonly int Experience, Injuries, Building;
        internal readonly int Post;
        internal int GradeIndex
        {
            get
            {
                int i=0;
                while (i+1<Profile.Grades.Length && Experience>=Profile.Grades[i+1].xp) ++i;
                return i;
            }
        }
        public string Grade => Profile.Grades[GradeIndex].name;
        public readonly int At;
        internal readonly int LastSuppression;
        // A packet owns its member array, but sightings can outlive many packets.
        // Keep only immutable observations here, never a link back to the observer.
        readonly Sighting.Snapshot direct, shared;
        public Sighting? Direct => direct?.Value;
        public Sighting? Shared => shared?.Value;
        internal readonly bool Focused;
        public int SawAt => direct?.Value.At ?? -1;
        public int HeardAt => shared?.Value.At ?? -1;
        public readonly bool Sheltered, Recovered, Running, Smoking, Pinned;
        internal readonly bool Aboard;
        internal bool CanFollow => Condition!=Condition.Dead && !Recovered && !Aboard;
        internal bool CanReport => CanFollow && Condition!=Condition.Unable;
        // A wounded member on the ground still has a position of their own.
        // During a carry only the helper supplies a point for field interaction.
        internal bool OnField => CanFollow && Duty!=Duty.Evacuated;
        // Snapshot small, visible distinctions with the roll call. Cards
        // must never poll a person, their helper or a live route for updates.
        internal readonly bool EnRoute, HeldUp, Approaching, Dragging, Transferring, UnderFire, Suppressing, InTrench;
        internal readonly int PostOrder;
        internal readonly Vector2 TrenchPost;
        internal readonly bool AtTrench;
        // Resting, watching or alert in a trench, as of this roll call.
        internal readonly Vigil Vigil;
        internal readonly byte AidPercent;
        internal readonly string CarePartner;
        internal readonly string IndoorPosition;
        internal readonly EntryReport Entry;

        internal PersonReport(Person p, int tick)
        {
            Key = p.Key;
            At = tick;
            Name = p.Name;
            Position = p.Position;
            Facing = p.Facing;
            Aperture = p.Aperture;
            WeaponRange = p.Range;
            Duty = p.Duty;
            Aboard=p.Aboard;
            Running = p.Running;
            Smoking = p.OnBreak(tick);
            Condition = p.Health;
            Fatigue = p.Fatigue;
            Strain = p.Strain;
            Pinned = p.Pinned;
            UnderFire = p.UnderFire(tick) && Strain>0;
            // Include brief actions between radio samples without prolonging the animation.
            LastSuppression=p.LastSuppression;
            Suppressing=p.Mobile && LastSuppression>=0 && tick-LastSuppression<=p.Team.ReportInterval;
            Stance = p.Stance;
            Grenades = p.Grenades;
            Kit=p.Kit;
            Crew=p.Crew;
            Ammo = p.Ammo;
            BlastAmmo = p.BlastAmmo;
            Reserve = p.Team.Reserve;
            Temper = p.Temper;
            Experience = p.Experience;
            Injuries = p.Injuries;
            direct = p.DirectReport;
            Focused = p.Target!=null && direct?.Value.Key==p.Target.Key;
            shared = p.SharedReport;
            Sheltered = p.Sheltered;
            InTrench=p.InTrench;
            // The guide assigns MarchGoal before the individual hears the order.
            PostOrder=p.HasTeamOrder && p.Team.TrenchOrder==p.LastOrder ? p.LastOrder : -1;
            TrenchPost=PostOrder>=0 ? p.MarchGoal : default;
            AtTrench=p.AtTrench;
            Vigil=p.Vigil;
            Recovered=p.Recovered;
            EnRoute=p.Mobile && (p.TravelPending || Duty is Duty.Moving or Duty.Returning or Duty.SeekingShelter);
            HeldUp=p.HeldUp;
            Approaching=p.Duty==Duty.Assisting && !p.Helping;
            Dragging=p.Duty==Duty.Carrying && p.Dragging || p.Duty==Duty.Evacuated && p.Helper?.Dragging==true;
            CarePartner=p.CarePartner;
            Transferring=!p.Team.Stats.Human && tick<p.Team.TransferUntil && !p.TravelPending && p.Health!=Condition.Dead;
            AidPercent=p.Health is Condition.Injured or Condition.Unable ?
                (byte)Mathf.Clamp((int)(p.Aid*100),0,99) : (byte)0;
            Building = p.Inside ? p.Building.Id : -1;
            Post = p.ReportedPost;
            IndoorPosition=p.IndoorPosition;
            Entry=p.Building?.ReportFor(p,tick) ?? default;
        }
    }

    public readonly struct Sighting
    {
        internal sealed class Snapshot
        {
            internal readonly Sighting Value;
            internal Snapshot(Sighting value) => Value=value;
        }

        internal bool CloseTo(Vector2 at) => (Position-at).sqrMagnitude<60*60;

        internal static bool Recent(int sawAt,int heardAt,int tick)
        {
            int latest=Mathf.Max(sawAt,heardAt);
            return latest>=0 && tick-latest<85;
        }

        public readonly int Key, At;
        // A ground position alone cannot distinguish vertically stacked windows.
        public readonly int Post;
        public readonly string Source;
        public readonly Vector2 Position, Facing;
        public Role Shape => Stats.Family;
        readonly int orderId;
        internal Profile Stats => Profile.Orders[orderId];

        public Sighting(int key, int at, string source, Vector2 position, Vector2 facing, Role shape)
            : this(key,at,source,position,facing,Profile.Roster[(int)shape]) {}

        internal Sighting(Person subject,int at,string source)
            : this(subject.Key,at,source,subject.Position,subject.Facing,subject.Team.Stats,subject.ReportedPost) {}

        internal Sighting(int key, int at, string source, Vector2 position, Vector2 facing, Profile stats,int post=-1)
        {
            Post = post;
            Key = key;
            At = at;
            Source = source;
            Position = position;
            Facing = facing;
            orderId = stats.OrderId;
        }
    }

    // Labels can change without changing dispatch, retry or acknowledgement.
    internal enum OrderReply : byte { Update, Acknowledged, Refused, Unreachable, Short, HeldUp }
    internal enum MovePurpose : byte { Other, Direct, DefendBase, Attack, Board, Unload, Withdraw }

    // The requested and accepted orders can differ while a message travels.
    // Copy their map details together so a refusal restores the entire assignment.
    internal struct OrderDetails
    {
        public Intent? Kind;
        public MovePurpose Purpose;
        public int OrderedAt;
        public string Task, Place;
        public Vector2[] TrenchPosts;
        public int? Building;
    }

    // The unit on the command map is the last received roll call, not the simulation object.
    public sealed class Group
    {
        public readonly int Id, Party, Side;
        public readonly string Call;
        public readonly string Number;
        public readonly Role Role;
        public readonly Profile Stats;
        // Only the radio transfers sole ownership. Reading the public array
        // publishes it permanently, even if a caller keeps it for just one tick.
        PersonReport[] people;
        bool privateReports;
        internal readonly Stack<PersonReport[]> SpareReports = new();
        public PersonReport[] People
        {
            get { privateReports=false; return people; }
            internal set => SetReports(value,false);
        }

        // Member observations may be older than the roll call that names the leader.
        internal int LeaderSlot;
        internal int FollowSlot(int after=-1)
        {
            if (people==null) return -1;
            int start=after<0 ? LeaderSlot : after+1;
            for (int i=0;i<people.Length;i++)
            {
                int slot=(start+i)%people.Length;
                if (people[slot].CanFollow) return slot;
            }
            return -1;
        }

        internal bool HasReports => people!=null;
        // Internal readers only need the current frame. A span cannot escape
        // into a card or queued message. Retain People to keep a snapshot.
        internal System.ReadOnlySpan<PersonReport> Reports => people;
        internal (int stock,int capacity) ReportedAmmo => AmmoIn(people);

        internal void SetReports(PersonReport[] next,bool fromRadio)
        {
            if (privateReports) SpareReports.Push(people);
            people=next;
            privateReports=fromRadio;
        }

        // Every member reports the shared reserve. A casualty can leave the
        // first slot with an older report than the rest of the group.
        internal int ReportedReserve => LatestReserve(people);
        static int LatestReserve(PersonReport[] people)
        {
            if (people==null) return -1;
            int latest=-1,stock=-1;
            for (int i=0;i<people.Length;i++)
            {
                ref readonly var report=ref people[i];
                if (report.At<=latest) continue;
                latest=report.At;
                stock=report.Reserve;
            }
            return stock;
        }

        // Cargo may be full even when the vehicle itself cannot fire. Only use
        // the roll call available to the recipient, including for the launcher.
        internal (int stock,int capacity) AmmoIn(PersonReport[] reports)
        {
            if (Stats.Human && Role!=Role.AntiArmor) return SupplyIn(reports);
            if (reports==null || reports.Length==0 || reports[0].At<0) return (-1,Stats.PersonalStores);
            ref readonly var lead=ref reports[0];
            if (lead.Recovered || lead.Condition is Condition.Dead or Condition.Unable) return (-1,0);
            return (lead.Ammo,Stats.PersonalStores);
        }
        internal bool LowAmmo
        {
            get
            {
                var (stock,capacity)=AmmoIn(people);
                return LowSupply(stock,capacity);
            }
        }
        internal bool ArmedLauncher => Role==Role.AntiArmor && AmmoIn(people).stock>0;
        internal bool EmptyAmmo
        {
            get
            {
                var (stock,capacity)=AmmoIn(people);
                return capacity>0 && stock==0;
            }
        }

        // The reserve is shared, even though every member reports a copy.
        internal (int stock,int capacity) ReportedSupply => SupplyIn(people);
        internal (int stock,int capacity) SupplyIn(PersonReport[] people)
        {
            int stock=LatestReserve(people);
            if (!Stats.Human)
            {
                if (Stats.Cargo>0) return (stock,Stats.Cargo);
                var rounds=AmmoIn(people);
                return (rounds.stock<0 ? -1 : rounds.stock*Stats.RoundCost,rounds.capacity*Stats.RoundCost);
            }
            if (people==null) return (-1,0);
            int capacity=Stats.StockLimit(people.Length);
            for (int i=0;i<people.Length;i++)
            {
                ref readonly var p=ref people[i];
                if (stock>=0 && (p.Recovered || p.Condition is Condition.Dead or Condition.Unable)) continue;
                var member=Stats.Member(i);
                if (stock>=0) stock+=p.Ammo*member.RoundCost;
                capacity+=member.PersonalStores*member.RoundCost;
            }
            return (stock,capacity);
        }
        internal static bool LowSupply(int stock,int capacity) => stock>=0 && stock*5<capacity;
        internal ServiceRecord[] Service;
        public Vector2 Position { get; internal set; }
        public Vector2 Destination { get; private set; }
        public int ReportedAt { get; internal set; }
        public int ReceivedAt { get; internal set; }
        public int Acknowledged { get; internal set; }
        public int Issued { get; internal set; }
        public int OrderedAt { get => details.OrderedAt; internal set => details.OrderedAt=value; }
        public int Radio { get; internal set; }
        public int Wounded { get; internal set; }
        // Dead counts current vacancies. Fallen retains each identity across musters.
        public int Dead { get; internal set; }
        readonly List<PersonReport> fallen = new();
        public IReadOnlyList<PersonReport> Fallen => fallen;

        internal bool RecordDeath(PersonReport report)
        {
            for (int i=fallen.Count-1;i>=0;--i)
                if (fallen[i].Key==report.Key)
                {
                    if (report.Recovered && !fallen[i].Recovered) fallen[i]=report;
                    return false;
                }
            fallen.Add(report);
            return true;
        }

        // The medic's receipt changes neither the last unit fix nor the loss count.
        internal void ConfirmRecovery(in PersonReport report)
        {
            if (LostAt<0 || !report.Recovered) return;
            for (int i=0;i<people.Length;i++)
            {
                if (people[i].Key!=report.Key || people[i].Recovered) continue;
                // Leave previously published roll calls intact.
                if (!privateReports) SetReports((PersonReport[])people.Clone(),true);
                people[i]=report;
                if (Service!=null) Service[i].Receive(report,report.At,false);
                RecordDeath(report);
                return;
            }
        }

        public int LostAt { get; internal set; }=-1;
        public bool Archived(int tick) => Stats==Profile.Runner || LostAt>=0 && tick-LostAt>=200;
        public int Present { get; internal set; }
        public float LinkSeconds { get; internal set; }
        public bool EnRoute { get; internal set; }
        public bool Safe { get; internal set; }
        public bool FieldStation { get; internal set; }
        public bool Busy { get; internal set; }
        public bool WorkPaused { get; internal set; }
        public bool Contact { get; internal set; }
        // The unit's last line on the radio, and whether it has already called
        // in the fire or the pinning it is under now, so a fight is told once.
        internal int CaptionAt = -100000;
        internal int LastFireReport = -100000;
        internal bool RecentFire(int now) => now-LastFireReport<160;
        internal bool UnderFire, PinnedDown;
        public bool Ready => Present > 0 && !Safe && Stats!=Profile.Runner;
        internal bool Surrendered { get; set; }
        // Last received damage report, not the live actor behind a delayed link.
        internal int Hull => Stats.Human || people==null || Dead>0 ? 0 :
            Mathf.Max(0,Profile.Durability(Role)-people[0].Injuries);
        internal bool Damaged => !Stats.Human && Ready && people[0].Injuries>0;
        internal DroneState FlightState;
        internal int DroneLaunch;
        internal bool Scouting => FlightState==DroneState.Scouting;
        internal bool OnMission { get; set; }
        internal Vector2 MissionTarget, MissionAim;
        // While pending this is the request. A reply confirms the actual order,
        // including a refusal that leaves the previous one in effect.
        OrderDetails details;
        internal OrderDetails Details => details;
        internal Intent? Order => details.Kind;
        internal Assignment PendingWork;
        internal (bool run,Vector2 heading)? PendingMove;
        internal StaffRequest Staffing;
        internal SupplyLine Supply;
        internal Group Boarding, Riding;
        internal int SupplyTicket;
        public bool Pending => Issued > Acknowledged;
        internal bool Holding => !Pending && Order==Intent.Hold;
        internal bool Reserved => Holding || Staffing!=null || Supply!=null || Boarding!=null || Riding!=null;
        internal bool AllowsDispatch => !Pending && !Reserved;

        public string Task => details.Task;
        internal MovePurpose Purpose => details.Purpose;
        internal OrderReply Reply { get; set; }
        public string Place { get => details.Place; internal set => details.Place=value; }
        internal Vector2[] TrenchPosts => details.TrenchPosts;
        internal Vector2[] ReportedPosts;
        internal Queue<(int order,int replacedAt,Vector2[] posts)> SupersededPosts;
        internal (int posted,int unassigned,int watch,bool alert,bool pending) Trench;
        internal bool Posted => Garrison>=0 || Target>=0 || TrenchPosts!=null;
        // The building this unit last reported holding, and how many are inside.
        public int Garrison { get; internal set; } = -1;
        // The building this unit was last ordered to hold, until another order.
        public int Target => details.Building ?? -1;
        public int Held { get; internal set; }
        internal EntryReport Entry { get; set; }
        public string GarrisonName { get; internal set; }
        public string Feedback { get; internal set; }
        public readonly List<Vector2> Course = new List<Vector2>();
        internal int CourseRevision = -1;
        internal void ClearCourse()
        {
            Course.Clear();
            CourseRevision=-1;
        }

        internal void ApplyOrder(OrderDetails order,Vector2 destination)
        {
            if (Pending || Destination!=destination || TrenchPosts!=order.TrenchPosts) ClearCourse();
            PendingMove=null;
            details=order;
            Destination=destination;
        }

        public bool ActiveOrder => Pending || EnRoute || Busy;
        internal bool WorkBlocked => Busy && !WorkPaused && Reply==OrderReply.HeldUp;
        // A cancellation can change the activity without advancing the report clock.
        // Cache only the joined text, never the decision about which state to show.
        string prefix, subject, activity;
        string Label(string verb,string target)
        {
            if (prefix!=verb || subject!=target)
                (prefix,subject,activity)=(verb,target,verb+target);
            return activity;
        }

        internal enum ActivityDetail : byte { Other, Trench, Idle, TrenchBlocked }

        public string Activity => DescribeActivity(out _);
        internal string DescribeActivity(out ActivityDetail detail)
        {
            detail=ActivityDetail.Other;
            if (Surrendered) return "Surrendered";
            if (Safe) return "Home";
            if (ReportedAt<0 || people==null) return "Awaiting report";
            if (!Stats.Human && people[0].Condition==Condition.Unable) return "Abandoned";
            if (Dead==people.Length) return Stats.Human?"No survivors":"Destroyed";
            if (!Ready)
            {
                for (int i=0;i<people.Length;i++)
                    if (people[i].Condition==Condition.Unable && people[i].Duty==Duty.Evacuated) return "Wounded in transit";
                return "Needs aid";
            }
            if (Riding!=null) return Label("Aboard ",Riding.Call);
            if (Boarding!=null) return Label("Boarding ",Boarding.Call);
            if (Party>=0) return "Returning to FOB";
            if (Pending) return Purpose==MovePurpose.Direct ? Label("Sent to ",Place) : Label("Sent: ",Task);
            if (Entry.Active) return Entry.Status;
            if (WorkBlocked) return "Held up";
            if (Busy) return WorkPaused ? "Taking shelter" : EnRoute ? Label("To site ",Place) : Task;
            if (Garrison>=0 && !EnRoute) return Label(Contact ? "Contact at " : "Holding ",GarrisonName);
            if (people[0].Transferring) return "Transferring stores";
            if (FieldStation) return "Field station / aid and radio";
            // The first name on the roll is not necessarily the person
            // doing the work. Preserve a rescue even while others move.
            bool resting=false, shelter=false, helping=false, approaching=false, waiting=false;
            int moving=0, running=0, crawling=0;
            for (int i=0;i<people.Length;i++)
            {
                ref readonly var p=ref people[i];
                if (p.Condition is Condition.Dead or Condition.Unable) continue;
                if (p.Duty==Duty.Working && Skirmish.CanSalvage(Role)) return "Salvaging";
                if (p.Duty==Duty.Carrying) return p.Dragging ? "Dragging casualty" : "Carrying casualty";
                if (p.Duty==Duty.Assisting)
                {
                    approaching|=p.Approaching;
                    helping|=!p.Approaching;
                }
                shelter|=p.Duty==Duty.SeekingShelter;
                if (p.Duty==Duty.Moving)
                {
                    ++moving;
                    if (p.Stance==Stance.Prone) ++crawling;
                    else if (p.Running) ++running;
                }
                waiting|=p.HeldUp;
                resting |= p.Duty==Duty.Resting;
            }
            if (helping) return "Giving aid";
            if (approaching) return "Going to help";
            if (shelter) return "Seeking shelter";
            if (waiting && TrenchPosts!=null) detail=ActivityDetail.TrenchBlocked;
            if (waiting && (people[LeaderSlot].HeldUp || moving==0)) return "Held up";
            if (TrenchPosts!=null && !waiting)
            {
                detail=ActivityDetail.Trench;
                return Trench.posted==Present ? "Holding trench" :
                    Trench.unassigned>0 ? "Trench post needed" : "Taking trench positions";
            }
            if (EnRoute)
            {
                if (Purpose==MovePurpose.Withdraw) return "Breaking contact";
                // A garrison can report its upgraded building while the last members are still on the way.
                var goal=Garrison>=0 && Garrison==Target ? GarrisonName ?? Place : Place;
                return goal==null ? "Moving" :
                    Label(running*2>moving ? "Running to " : crawling*2>moving ? "Crawling to " : "Moving to ",goal);
            }
            if (Wounded>0) return "Injured";
            if (Damaged) return "Damaged";
            if (resting) return "Resting";
            if (Contact) return "In contact";
            if (FlightState==DroneState.Launching) return "Launching";
            if (FlightState==DroneState.Recalling) return "Recalling";
            if (FlightState==DroneState.Diving) return "Diving";
            if (FlightState==DroneState.Refitting) return "Replacing drone";
            if (FlightState==DroneState.Scouting) return Holding ? "Holding / Scouting" : "Scouting";
            if (Holding) return "Holding";
            detail=ActivityDetail.Idle;
            return "Idle";
        }

        internal Group(int id, string call, Role role, int party, int rosterNumber)
            : this(id,call,Profile.Roster[(int)role],party,rosterNumber) {}

        internal Group(int id, string call, Profile stats, int party, int rosterNumber, int side=1)
        {
            Side = side;
            Id = id;
            Call = call;
            Number = rosterNumber>0 ? rosterNumber.ToString() : null;
            Stats = stats;
            Role = stats.Family;
            Party = party;
            ReportedAt = -1;
        }
    }

    // The resolved preview is the ordered path, including each corner.
    public sealed class Assignment
    {
        internal int Ticket;
        public Works Type;
        public PostRoster Watch { get; internal set; } = PostRoster.Empty;
        public int Side = 1;
        public Vector2 Start, End;
        public readonly List<Vector2> Path = new List<Vector2>();
        public int Paid, Staff, Dug;
        public bool Contested { get; internal set; }
        public bool Stalled => StalledSince>=0;
        internal int CancelAt => StalledSince+Production.RefundSeconds*Production.TicksPerSecond;
        internal int ResumeAt, StalledSince=-1;
        // A sap detail holds its watch assignment while up to two members dig.
        internal Section Sappers;
        internal Person LeadHand, SecondHand;
        internal int RetryAt;
        public bool Excavating { get; internal set; }
        public int Helpers { get; internal set; }
        internal double Completed;
        public float Done { get => (float)Completed; set => Completed=value; }
        public float Length, Yaw;
        public Structure Building;
        public bool Conversion => Building!=null && Plan.Adaptable;
        internal bool Hardening => Type==Works.Bunker && Building!=null;
        public string Label => Hardening ? "Bunker upgrade" : Conversion ? Plan.ConversionLabel : Plan.Name;
        internal int LastWorkTick=-1;
        public Blueprint Plan => Blueprint.Of(Type);
        public bool Line => Plan.Line;
        public float Total => Conversion || Hardening ? Plan.ConversionWork : Plan.RequiredWork(Length);
        public float Progress => Mathf.Min(1, Done / Total);
        // Cancelling the site includes unfinished automatic access. Cancelling
        // just the access leaves the independently buildable site in place.
        internal Assignment Access, AccessFor;
        public int CancellationRefund => Mathf.FloorToInt(Paid*(1-Progress))+(Access?.CancellationRefund ?? 0);
        // How far along the line the work has got, and its advancing face.
        public float Metres => Length>=1 && Line ? Mathf.Min(Length,Done/Plan.Work) : Line ? Progress*Length : 0;
        // Visible sandbags and their collision advance in the same half-metre increments.
        internal float Laid;
        public float VisibleMetres => Type==Works.Sandbags ? Laid : Metres;
        public Vector2 Focus => Line ? Along(Metres+.5f) : Start;

        public Vector2 Along(float metres)
        {
            for (int i = 1; i < Path.Count; ++i)
            {
                float leg = (Path[i]-Path[i-1]).magnitude;
                if (metres <= leg) return Vector2.Lerp(Path[i-1],Path[i],leg > 0 ? metres/leg : 0);
                metres -= leg;
            }
            return Path.Count > 0 ? Path[Path.Count-1] : Start;
        }

        // Distance from a point to the work: the line, or the building's footprint.
        public float Away(Vector2 p,float skip=0)
        {
            if (Line)
            {
                float best = float.MaxValue;
                for (int i=1;i<Path.Count;i++)
                {
                    var a=Path[i-1];
                    if (skip>0)
                    {
                        float leg=Vector2.Distance(a,Path[i]);
                        if (skip>=leg) { skip-=leg; continue; }
                        a=Vector2.Lerp(a,Path[i],skip/leg);
                        skip=0;
                    }
                    best=Mathf.Min(best,Battlefield.DistanceToLine(p,a,Path[i]));
                }
                return best;
            }
            if (Building!=null && !Hardening || Plan.Width <= 0) return (p-Start).magnitude;
            var local = Footprint.ToLocal(p,Start,Yaw);
            float dx = Mathf.Max(0,Mathf.Abs(local.x)-Plan.Width*.5f), dz = Mathf.Max(0,Mathf.Abs(local.y)-Plan.Depth*.5f);
            return Mathf.Sqrt(dx*dx+dz*dz);
        }

        internal static float PathLength(List<Vector2> path)
        {
            float length=0;
            for (int i=1;i<path.Count;i++) length+=(path[i]-path[i-1]).magnitude;
            return length;
        }

        public void Measure()
        {
            Length = PathLength(Path);
            if (Path.Count > 0) { Start = Path[0]; End = Path[Path.Count-1]; }
        }
    }

    // Rectangles turned to a yaw, in the same convention as the models: x across,
    // z deep, the front at -z, rotated clockwise by the yaw seen from above.
    public static class Footprint
    {
        public static Vector2 ToLocal(Vector2 world,Vector2 center,float yaw)
        {
            var d = world-center;
            float c = Mathf.Cos(yaw*Mathf.Deg2Rad), s = Mathf.Sin(yaw*Mathf.Deg2Rad);
            return new Vector2(d.x*c-d.y*s,d.x*s+d.y*c);
        }

        public static Vector2 ToWorld(Vector2 local,Vector2 center,float yaw)
        {
            float c = Mathf.Cos(yaw*Mathf.Deg2Rad), s = Mathf.Sin(yaw*Mathf.Deg2Rad);
            return center+new Vector2(local.x*c+local.y*s,-local.x*s+local.y*c);
        }

        // Separating-axis test for two rectangles, with a gap kept between them.
        public static bool Overlap(Vector2 a,float aYaw,float aw,float ad,Vector2 b,float bYaw,float bw,float bd,float gap)
        {
            aw += gap; ad += gap; bw += gap; bd += gap;
            var ax=ToWorld(Vector2.right,Vector2.zero,aYaw);
            var ay=Vector2.Perpendicular(ax);
            var bx=ToWorld(Vector2.right,Vector2.zero,bYaw);
            var by=Vector2.Perpendicular(bx);
            bool Intersects(Vector2 axis)
            {
                float ra = aw*.5f*Mathf.Abs(Vector2.Dot(ax,axis))+ad*.5f*Mathf.Abs(Vector2.Dot(ay,axis));
                float rb = bw*.5f*Mathf.Abs(Vector2.Dot(bx,axis))+bd*.5f*Mathf.Abs(Vector2.Dot(by,axis));
                return Mathf.Abs(Vector2.Dot(b-a,axis)) <= ra+rb;
            }
            return Intersects(ax) && Intersects(ay) && Intersects(bx) && Intersects(by);
        }
    }

    public sealed class Site
    {
        internal int CoverIndex=-1;
        internal Vector3 RuinScale => new(Plan.Width/5.8f,.55f,Plan.Depth/5.8f);
        internal const int CaptureSeconds=20;
        internal float CaptureReach => Mathf.Max(11,Plan.Yard+4);
        public Structure Host;
        public int Ammo;
        public Works Type;
        public int Side = 1;
        public Vector2 Position;
        public float Yaw;
        public SupplyRun Run;
        internal bool MainYard, AwaitingTruck;
        public string Name;
        // Taken by the other side; how far a hostile capture has got; whether the
        // other side has seen it yet.
        public bool Lost;
        internal int ReportedTo, PendingReports;
        public bool Seen { get=>ReportedTo!=0; set=>ReportedTo=value ? 15 : 0; }
        internal bool Reporting => PendingReports!=0;
        internal bool SeenBy(int side) => Side==side || (ReportedTo & (1<<MatchRules.IndexOf(side)))!=0;
        internal bool ReportingTo(int side) => (PendingReports & (1<<MatchRules.IndexOf(side)))!=0;
        internal int Claimant;
        public float Capture;
        public Blueprint Plan => Blueprint.Of(Type);
        // Supply road, stock goal and parent supplying this site.
        public Urgency Priority;
        public int Target = -1;
        public Site Parent { get; internal set; }
        public int Stock => Ammo;
        public int Goal => Target>=0 ? Target : Plan.StockGoal;
        internal static bool LowSupply(int stock,int goal) => goal>0 && stock>=0 && stock<=goal/4;
        public bool Node => Plan.StockGoal>0;
        // What this side's command post last heard of the stock here, and when.
        public int Reported { get; internal set; } = -1;
        public int ReportedAt { get; internal set; } = -1;
        // Outposts: radio cut until this tick (jammed or the mast hit).
        internal int JamUntil;
        internal int NextReport;
        internal Person Courier;
        // Only loads in hand count toward deliveries.
        internal (int fetching,int returning,int carry,Site source,string problem) Runners;
        public int RunnerCarry => Runners.carry;
        public int RunnerStores { get; internal set; }
    }

    public enum Urgency { Normal, Paused }
}
