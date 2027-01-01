using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Role
    {
        Line=0, Scout=1, Medic=2, Engineer=3, Guard=4, Warden=5, Mole=6, Hauler=7, Ambulance=8,
        Workshop=9, AntiArmor=10, Tank=11, IFV=12, AFV=13, Sniper=14, Specialist=15, Mortar=16, Drone=17,
        Badger=18, Sokol=19, Branik=20, Katyusha=21, Himars=22, TOS1A=23, SPG9=24, AFT10=25, Apache=26, BlackHawk=27,
        AirDefense=28
    }
    public enum Condition { Fit, Injured, Exhausted, Unable, Dead }
    public enum Stance { Stand, Crouch, Prone }
    public enum Duty { Waiting, Moving, SeekingShelter, Resting, Assisting, Working, Returning, Recovering, Carrying, Evacuated, Holding, Loading }
    public enum Disposition { Careful, Steady, Resolute, Impulsive, Kind }
    public enum Intent { Move, Hold, Work, Garrison, Mission, Supply, SupplyWait, Tow }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class Profile
    {
        internal static readonly (int xp,string name)[] Grades = { (0,"Pvt"), (12,"LCpl"), (30,"Cpl"), (60,"Sgt") };
        public string Name { get; private set; }
        public readonly string Description;
        internal Role Family { get; }
        internal string Model { get; private set; }
        internal string RivalModel { get; private set; }
        internal string FreeModel { get; private set; }
        string chinaModel,freeName;
        Role? rig;
        bool districtModel,retired;
        (string rival,string free,string china) aircraft;
        string fixedBuild,chinaBuild;

        // A designation belongs to the equipment. Capturing it only changes its owner.
        internal string BuildFor(Faction faction) => faction switch
        {
            Faction.China => chinaBuild ?? fixedBuild ?? chinaModel,
            Faction.Frontier => fixedBuild ?? RivalModel,
            Faction.FreeTowns => fixedBuild ?? (Human || districtModel || Helicopter ? FreeModel : Model),
            Faction.Union => fixedBuild ?? Model
        };
        internal static string AirDefenseName(Faction faction) => InfantryKit.For(faction).AirLauncher.Name;
        internal string NameFor(Faction faction) => !Human ? VehicleLibrary.Reference(BuildFor(faction)).Call :
            Raid ? InfantryKit.RaidTeam(faction).call : AirLauncher ? AirDefenseName(faction) :
            faction==Faction.FreeTowns ? freeName ?? Name : Name;
        internal string CardName(Faction equipment) => Excavates ?
            VehicleLibrary.Reference(BuildFor(equipment)).Analogue : NameFor(equipment);
        internal string RivalName => NameFor(Faction.Frontier);
        // Infantry share a rig and swap uniforms. Vehicles use a complete faction model.
        internal string ModelFor(Faction faction) => Human ? Model : BuildFor(faction);
        internal string SkinFor(Faction faction) => faction switch
        {
            Faction.Frontier => RivalModel,
            Faction.FreeTowns when Human || HasDistrictModel(Family) => FreeModel,
            Faction.China when Human => chinaModel,
            Faction.Union or Faction.FreeTowns or Faction.China => Model
        };
        // The same uniform around the gun team's weapon. See InfantryKit.Heavy.
        string[] heavySkins;
        internal string SkinFor(Faction faction,bool heavy)
        {
            if (!heavy) return SkinFor(faction);
            heavySkins??=new string[MatchRules.FactionCount];
            return heavySkins[(int)faction]??=SkinFor(faction)+"Heavy";
        }
        // A shared skeleton can still have its own uniform and card silhouette.
        (string us,string rival,string china,string free) uniform;
        static (string,string,string,string) National(string name) =>
            (name,National(name,Faction.Frontier),National(name,Faction.China),National(name,Faction.FreeTowns));
        internal static string National(string name,Faction faction) => faction switch
        {
            Faction.Union=>name, Faction.Frontier=>"Rival"+name, Faction.FreeTowns=>"Free"+name, Faction.China=>"China"+name
        };
        static string Key((string us,string rival,string china,string free) set,Faction faction) => faction switch
        {
            Faction.Frontier=>set.rival, Faction.China=>set.china, Faction.FreeTowns=>set.free, Faction.Union=>set.us
        };
        // What it does, in one drawing of Art/UnitKinds.svg: the same in every army, on every card, tile, plate and map.
        internal string Sign { get; private set; }
        internal string IconBuild(Faction equipment) => Key(uniform,equipment) ?? BuildFor(equipment);
        static readonly (string,string,string,string) raidHeavy=National("SpecialistHeavy");
        internal static string RaidSkin(Faction faction,int slot) =>
            Key(InfantryKit.RaidVariant(faction,slot) ? raidHeavy : Roster[(int)Role.Specialist].uniform,faction);
        internal (string skin,bool heavy) UniformFor(Faction faction,Role team,int slot)
        {
            if (AirLauncher) return (IconBuild(faction),false);
            var unit=Find(team);
            if (unit?.Raid==true) return (RaidSkin(faction,slot),false);
            // The Rebels' gun team keeps the RPD, so their rifle squad's RPK has a figure of its own.
            if (faction==Faction.FreeTowns && team==Role.Line && HandWeapon==Weapon.Machinegun) return (LightGunSkin,false);
            bool heavy=InfantryKit.For(faction).Heavy(team,Family,slot);
            return (SkinFor(faction,heavy),heavy);
        }
        internal const string LightGunSkin="FreeGuardLight";
        internal bool SwapsUniform(Faction faction) => Human && SkinFor(faction)!=Model;
        internal string OrderName(Faction faction,bool mounted=false) =>
            mounted ? NameFor(faction)+" + infantry" : OtherKit==null ? NameFor(faction) : $"{NameFor(faction)} · {Guns} MG";
        internal int OrderId { get; private set; }
        internal readonly int RelayRange;
        public readonly int Members, Cost, Personnel, Cargo;
        internal int PersonnelFor(Faction faction)
        {
            var vehicle=VehicleFor(faction);
            if (Helicopter) return vehicle.Airframe.Crew;
            return vehicle?.Crew ?? (vehicle?.Autoloader==true ? Personnel-1 : Personnel);
        }
        // Mechanism and passenger timings in simulation ticks. Estimates at 20 Hz.
        internal int OpenTicks(Faction equipment) => VehicleFor(equipment)?.OpenTicks ?? 16;

        internal int StepTicks => Mathf.Max(6,PassageTicks/4);
        internal int PassageTicks => this==FieldBus ? 20 : OpenBed ? 30 : 16;
        // Benches along both sides behind a tailgate as wide as the bed: two men climb in side by side. Any other door takes one.
        internal bool OpenBed { get; private set; }
        // Until his last hand has left the edge he climbed over. Share of the climb in the recorded movements, `boarding` and
        // `stepping` in Art/motion/work.py: a tailgate 1.02 of 1.5 s, a step or a low door .50 of .9 s.
        internal int SillTicks => Mathf.CeilToInt(PassageTicks*(OpenBed ? 1.02f/1.5f : .50f/.9f));
        // Allow at least .20 s to crouch and .40 s to drop from a low door before the first stride.
        internal int LandingTicks => Mathf.Max(12,PassageTicks/2);
        internal const int RiseTicks=7;
        internal const float AisleSpeed=1.2f;

        internal int SeatsFor(Faction faction) => Lift ? VehicleFor(faction).Airframe.Seats : VehicleFor(faction)?.Seats ?? Seats;
        const int AbramsCost=650,BradleyCost=420,LauncherTeamCost=195;
        const float LauncherTeamSpeed=2.48f;
        // Cost is the fallback when an army has no separate price. Repairs follow the equipment, even after capture.
        (int? us,int? russia,int? china,int? rebels) prices;
        static readonly (int?,int?,int?,int?) LauncherPrices=(220,215,null,165);
        // Tools/Prices.cs supplies one series per roster row. All four quotes use the same pre-trial prices.
        internal static (int? us,int? russia,int? china,int? rebels) Measured(
            (int price,int count,int credit) us,(int price,int count,int credit) russia,
            (int price,int count,int credit) china,(int price,int count,int credit) rebels)
        {
            static double Value((int price,int count,int credit) row) =>
                row.price>0 && row.count>0 && row.credit>0 ? (double)row.credit/row.count :
                throw new System.ArgumentException("Pricing requires four armies with credited losses");
            double value=Value(us)+Value(russia)+Value(china)+Value(rebels);
            int total=us.price+russia.price+china.price+rebels.price;
            int Quote((int price,int count,int credit) row)
            {
                double own=Value(row);
                double price=(total-row.price)/3d*System.Math.Sqrt(3*own/(value-own));
                return System.Math.Abs(price-row.price)>.15*row.price ?
                    10*(int)System.Math.Round(price/10,System.MidpointRounding.AwayFromZero) : row.price;
            }
            return (Quote(us),Quote(russia),Quote(china),Quote(rebels));
        }

        internal int CostFor(Faction faction) => (faction switch
        {
            Faction.Union=>prices.us, Faction.Frontier=>prices.russia, Faction.China=>prices.china, Faction.FreeTowns=>prices.rebels
        }) ?? Cost;
        internal int ReplacementCostFor(Faction faction) => (CostFor(faction)+Members-1)/Members;
        internal static int RepairPrice(int price,int durability) => Mathf.Max(1,Mathf.RoundToInt(.4f*price/durability));
        internal int RepairCostFor(Faction equipment) => RepairPrice(CostFor(equipment),VehicleLibrary.For(this,equipment).Durability);
        public int StockLimit(int members) => Unarmed ? 0 : Human ? members*12 : Cargo;
        // What a new unit brings along. Squads with a rifle or a machine gun carry what they fire in a few minutes.
        int standardStores;
        internal int StoresFor(Faction equipment)
        {
            var vehicle=VehicleFor(equipment);
            return vehicle?.Stores ?? vehicle?.Gun?.Capacity ?? standardStores;
        }
        internal int RoundCost { get; private set; }=1;
        Faction? battery,hunter;
        // Who fields it. Without a list that is everybody, or for a gun and a tank hunter its maker and an army with a build of its own.
        Faction[] armies;
        internal bool Serves(Faction army) => !retired && (armies!=null ? System.Array.IndexOf(armies,army)>=0 :
            (battery ?? hunter) is not Faction maker || maker==army || army==Faction.China && chinaBuild!=null);
        bool rockets;
        internal bool FootMortar { get; private set; }
        internal bool CanScreen { get; private set; }
        internal static bool RocketBattery(Role role) => Find(role)?.rockets==true;
        internal static bool Battery(Role role) => Find(role)?.battery!=null;
        internal static bool Indirect(Role role) => Find(role) is { } p && (p.FootMortar || p.battery.HasValue);
        internal static Faction BatteryFaction(Role role) => Find(role)?.battery ?? throw new System.ArgumentOutOfRangeException(nameof(role));
        internal int RoundCapacityFor(Faction equipment) => FootMortar ? Members*(standardStores/Skirmish.RoundCost) : StoresFor(equipment);
        (float min,float max) reach;
        internal (float min,float max) RangeFor(Faction equipment) => FootMortar ? equipment switch
        {
            Faction.Frontier=>(20,1068), Faction.China=>(70,1175), Faction.FreeTowns=>(25,775),
            Faction.Union=>(Skirmish.MortarMinimum,Skirmish.MortarMaximum)
        } : battery.HasValue ? reach : (reach.min,DirectRange);
        internal float MinRange => RangeFor(Faction.Union).min;
        internal float MaxRange => RangeFor(Faction.Union).max;
        internal int MissionRounds { get; private set; }=Skirmish.EffectRounds;
        int setSeconds,packSeconds=8;
        internal int SetTicks => setSeconds>0 ? setSeconds*Production.TicksPerSecond : Skirmish.LayTicks;
        internal int PackTicks => packSeconds*Production.TicksPerSecond;
        // The launcher a soldier of this team carries on his back over his rifle, and how many rounds he has for it.
        internal LauncherSpec ShoulderFor(Faction equipment,int slot) => Raid ? InfantryKit.For(equipment).RaidShoulder(slot) :
            Human && Member(slot,equipment) is { CarriesLauncher:true } gunner ? InfantryKit.For(equipment).IssuedLauncher(gunner.Family) : null;
        internal int ShoulderLoad(Faction equipment,int slot) => Raid ? InfantryKit.For(equipment).RaidLoad(slot) :
            Human && Member(slot,equipment) is { CarriesLauncher:true } gunner ? gunner.StoresFor(equipment) : 0;
        // One price for one missile, whoever carries it.
        internal int ShoulderCost(Faction equipment,int slot) => ShoulderFor(equipment,slot) is not { } tube ? 0 :
            Roster[(int)(tube.Air ? Role.AirDefense : Role.AntiArmor)].RoundCost;
        internal bool BearsCharge(int slot) => Raid && InfantryKit.BearsCharge(slot);
        // Whether somebody of a team like this one has a launcher for that.
        internal bool ShouldersFor(Faction equipment,VehicleSpec vehicle,bool airborne)
        {
            if (Human)
                for (int slot=0;slot<Members;slot++)
                    if (ShoulderFor(equipment,slot)?.Suits(vehicle,airborne)==true) return true;
            return false;
        }
        internal int BlastFor(Faction equipment) => MainWeapon==Weapon.Cannon ? StoresFor(equipment)/2 : 0;
        public float Speed { get; private set; }
        internal (VehicleSpec union,VehicleSpec frontier,VehicleSpec free,VehicleSpec china) Vehicles { get; private set; }
        public readonly Travel Travel;
        public bool Human => Travel == Travel.Foot;
        internal bool AssaultSquad { get; private set; }
        internal bool CanCapture => AssaultSquad || holdsPost;
        bool holdsPost;
        internal bool EngineeringTools { get; private set; }
        internal bool Excavates { get; private set; }
        internal bool FieldRepairs => EngineeringTools || Excavates;
        internal bool Tows { get; private set; }
        internal bool Medical { get; private set; }
        internal bool Recon { get; private set; }
        internal bool PilotsDrone { get; private set; }
        internal bool Raid { get; private set; }
        internal bool EscortsTown { get; private set; }
        internal bool TakesVehicle { get; private set; }
        internal bool LaysMines { get; private set; }
        internal bool PhoneCrew => EngineeringTools || CanCapture;
        internal Weapon HandWeapon { get; private set; }=Weapon.Rifle;
        internal float InfantryRange { get; private set; }
        internal readonly int Seats;
        // Equipment belongs to the slot even when a replacement fills it or command changes.
        System.Func<int,Faction,Role> members;
        static Role RifleSlot(int slot,Faction _) => slot==5 ? Role.Guard : Role.Line;
        internal Profile Member(int slot,Faction equipment=Faction.Union)
        {
            var duty=members?.Invoke(slot,equipment) ?? Family;
            return duty==Family ? this : Roster[(int)duty];
        }
        internal int RadioSlot { get; private set; }=-1;
        internal string RadioPost { get; private set; }
        // Its name on the net, in the U.S. Army and elsewhere, and one of its men, also among the volunteers.
        (string us,string others) call;
        (string name,string free) job;
        internal string CallFor(Faction army) =>
            army==Faction.Union ? call.us : army!=Faction.FreeTowns || FootMortar ? call.others : null;
        internal string JobFor(Faction army) => (army==Faction.FreeTowns ? job.free : null) ?? job.name ?? NameFor(army);
        // From the order to the first step out of the yard.
        internal int Seconds { get; private set; }
        // The picture strip shows the first sixteen roles in their own order, every later one where its row says.
        string Missing => retired ? null : Seconds==0 ? "time to recruit" : Sign==null ? "sign" :
            Picture==0 && InfantryIndex==0 && !Helicopter && (int)(rig ?? Family)>=16 ? "portrait" :
            standardStores==0 && (battery!=null || CarriesLauncher && Human) ? "opening stores" :
            Human && !Raid && job.name==null ? "word for one of its men" : null;
        internal Vector2 WreckHalf { get; private set; }=new(2.93f,1.21f);
        internal int InfantryIndex { get; private set; }
        internal int Picture { get; private set; }
        internal int Bust { get; private set; }

        internal VehicleSpec VehicleFor(Faction equipment) => Human ? null : VehicleLibrary.For(this,equipment);
        public static bool Armored(Role role,Faction equipment) =>
            Roster[(int)role].VehicleFor(equipment)?.Armored==true;
        internal static bool TankHunter(Role role) => Find(role)?.hunter!=null;
        internal static Faction HunterFaction(Role role) => Find(role)?.hunter ?? Faction.FreeTowns;
        internal bool DirectArmor => Vehicles.union?.Gun!=null && !openGunTeam;
        bool openGunTeam;
        internal bool Helicopter => aircraft.rival!=null;
        internal bool Gunship => Helicopter && Seats==0;
        internal bool Lift => Helicopter && Seats>0;
        internal bool CarriesLauncher => HandWeapon==Weapon.Launcher;
        internal static bool IsLauncher(Role role) => Find(role)?.CarriesLauncher==true;
        // What he fires with the launcher on his back: whoever serves one has the rifle of his army too.
        internal Profile Sidearm => CarriesLauncher ? Roster[(int)Role.Line] : this;
        internal bool AirLauncher { get; private set; }
        internal bool SharedObserver { get; private set; }
        internal bool AntiTankLauncher => CarriesLauncher && !AirLauncher;
        // The tube cannot clear the pack while prone. Indoors the post sets the stance.
        internal bool LauncherDown(Stance? order,bool inside) => AirLauncher && order==Stance.Prone && !inside;
        // Whatever fires bullets can be raised at a low aircraft. A tank gun and an anti-tank missile can't.
        internal bool CanTrackAircraft => GuardsAirspace || Human && !CarriesLauncher;
        // What a commander posts against aircraft. The others only fire at one that comes within their own reach.
        internal bool GuardsAirspace => AirLauncher || MountedGun || tracksAir;
        bool tracksAir;
        internal bool MountedGun => MainWeapon==Weapon.MountedGun;
        internal Weapon MainWeapon { get; private set; }=Weapon.Autocannon;
        internal byte AuxCaliber => (byte)(Helicopter ? 70 : 100);
        internal bool ArmoredSupply => Cargo>0 && DirectArmor;
        internal float DirectRange => Vehicles.union?.Gun?.Range ?? (AntiTankLauncher ? Person.AntiArmorRange :
            AirLauncher ? LauncherSpec.For(Faction.Union,Family).Range : InfantryRange);
        public static int Durability(Role role,Faction equipment=Faction.Union) =>
            Roster[(int)role].VehicleFor(equipment)?.Durability ?? 1;
        public float Eye => Human ? Laws.StandingEye : 2.24f;

        Profile(Role family,string name, string description, Travel travel, int members, int cost, float speed=0, int crew = 0, int cargo = 0, int relay = 0, int seats = 0)
        {
            Family = family;
            Name = name;
            Description = description;
            if (relay>0) Description+=$" Speeds up messages within {relay} m.";
            if (cargo>0) Description+=$" Carries {cargo} ammo.";
            Members = members;
            Personnel = crew > 0 ? crew : members;
            Cargo = cargo;
            Seats = seats;
            RelayRange = relay;
            Cost = cost;
            Travel = travel;
            Speed = travel==Travel.Foot ? speed*1.22f : speed;
        }

        // Lookups also serve order validation, where a wire ID can be out of range.
        internal static Profile Find(Role role) => (uint)role<Roster.Length ? Roster[(int)role] : null;
        internal static bool Retired(Role role) => Find(role)?.retired==true;
        internal static Role Rig(Role role) => Find(role)?.rig ?? role;
        internal static bool HasDistrictModel(Role role) => Find(role) is { } p && (p.Human || p.districtModel);

        // Stable wire order. Art keys match the strips in Art/hud.py and Art/marks.py.
        public static readonly Profile[] Roster =
        {
            new(Role.Line,"Infantry", "Six soldiers who take and hold towns and bases.", Travel.Foot, 6, 180, 2.65f)
                { Sign="rifles", Seconds=16, call=("Squad","Rifles"), job=("Rifleman","Volunteer"),
                  prices=(200,200,200,170), freeName="Volunteers", AssaultSquad=true,
                  TakesVehicle=true, LaysMines=true,
                  InfantryRange=Person.RifleRange, members=RifleSlot, RadioSlot=0, RadioPost="Squad" },
            new(Role.Scout,"Recon team", $"Three scouts who watch one direction up to {Person.ReconRange:0} m and report enemies.", Travel.Foot, 3, 135, 3.37f)
                { Sign="recon", Seconds=18, job=("Scout","Ranger"), rig=Role.Line, Recon=true, InfantryRange=Person.RifleRange },
            new(Role.Medic,"Medics", "Treat nearby wounded soldiers and carry those who cannot walk.", Travel.Foot, 3, 105, 2.72f)
                { Sign="medics", Seconds=9, call=("Medic","Aid"), job=("Medic","Rescue medic"),
                  freeName="Rescue crew", InfantryRange=Person.RifleRange, Medical=true, RadioPost="Medic" },
            new(Role.Engineer,"Combat engineers", "Lay and clear mines, build defences, repair vehicles and salvage wrecks.", Travel.Foot, 3, 160, 2.46f)
                { Sign="engineers", Seconds=18, job=("Engineer",null),
                  rig=Role.Line, EngineeringTools=true, LaysMines=true, TakesVehicle=true, InfantryRange=Person.RifleRange, RadioSlot=0 },
            new(Role.Guard,"Gunners", "Five soldiers who keep the enemy’s heads down.", Travel.Foot, 5, 200, 2.28f)
                { Sign="gunners", Seconds=21, call=("Gunners","Gunners"), job=("Gunner","Town guard"),
                  prices=(210,210,220,190), freeName="Town guard", AssaultSquad=true, HandWeapon=Weapon.Machinegun, TakesVehicle=true,
                  InfantryRange=Person.GunRange, members=(i,_)=>i is 0 or 3 ? Role.Guard : Role.Line, RadioSlot=1, RadioPost="Gunner" },
            new(Role.Warden,"Carrier", "Has a machine gun on the roof. Parked, it hands out ammunition.", Travel.Wheel, 1, 240,crew:2,cargo:120,seats:6)
                { Sign="armedcar", Seconds=32, prices=(140,140,140,140), fixedBuild="FreeWarden", armies=new[]{Faction.FreeTowns}, districtModel=true, OpenBed=true,
                  MainWeapon=Weapon.MountedGun, WreckHalf=new(2.82f,.91f) },
            new(Role.Mole,"Excavator", "Builds everything and digs trenches. Infantry can help.", Travel.Wheel, 1, 150)
                { Sign="excavator", Seconds=18, districtModel=true, Excavates=true, Tows=true, WreckHalf=new(5.07f,1.29f), RadioPost="Truck" },
            new(Role.Hauler,"Supply truck", "Parked, it hands out ammunition. Refills at a base or depot.", Travel.Wheel,1,150,crew:2,cargo:360,seats:12)
                { Sign="truck", Seconds=18, districtModel=true, OpenBed=true, Tows=true, WreckHalf=new(4.7725f,1.46f), RadioPost="Truck" },
            new(Role.Ambulance,"Ambulance", "Treats wounded soldiers around it when parked out of danger.", Travel.Wheel,1,180,crew:3,seats:4)
                { Sign="ambulance", Seconds=16, districtModel=true, WreckHalf=new(3.6715f,1.19f), Medical=true, RadioPost="Medic" },
            new(Role.Workshop,"Workshop", "", Travel.Wheel,1,145,crew:2,seats:4)
                { retired=true },
            new(Role.AntiArmor,"AT team", "One launcher, one gunner and one rifleman. One hit rarely stops a tank and reloading takes long: send two teams against one.", Travel.Foot,3,LauncherTeamCost,LauncherTeamSpeed)
                { Sign="antitank", Seconds=18, call=("AT","AT"), job=("Launcher",null), standardStores=8,
                  prices=LauncherPrices, holdsPost=true, HandWeapon=Weapon.Launcher, RoundCost=6, RadioSlot=2, InfantryIndex=5,
                  members=(i,_)=>i==1 ? Role.Guard : i==2 ? Role.Line : Role.AntiArmor },
            new(Role.Tank,"Tank", "Slow, with heavy armor.", Travel.Wheel,1,580,crew:4)
                { Sign="tank", Seconds=48, prices=(AbramsCost,600,null,350), districtModel=true, MainWeapon=Weapon.Cannon, RoundCost=6,
                  EscortsTown=true, WreckHalf=new(4.13f,2.05f), RadioPost="Tank" },
            new(Role.IFV,"IFV", "Has an autocannon and a machine gun. Parked, it hands out ammunition.", Travel.Wheel,1,390,crew:3,cargo:120,seats:7)
                { Sign="ifv", Seconds=36, prices=(BradleyCost,430,null,210), districtModel=true, tracksAir=true, EscortsTown=true,
                  WreckHalf=new(4,1.635f) },
            new(Role.AFV,"MRAP", "Protected against mines, machine gun on the roof. Parked, it hands out ammunition.", Travel.Wheel,1,280,crew:2,cargo:120,seats:6)
                { Sign="armedcar", Seconds=28, armies=new[]{Faction.Union,Faction.Frontier,Faction.China}, prices=(null,310,270,null), MainWeapon=Weapon.MountedGun, WreckHalf=new(3.2285f,1.604f) },
            new(Role.Sniper,"Marksmen", $"Two soldiers who keep infantry in the open down, up to {Person.SniperRange:0} m away.", Travel.Foot,2,280,1.95f)
                { Sign="marksmen", Seconds=34, call=("Sniper","Sniper"), job=("Marksman",null),
                  prices=(null,270,255,230), holdsPost=true, HandWeapon=Weapon.Marksman, InfantryRange=Person.SniperRange,
                  members=(i,_)=>i==1 ? Role.Line : Role.Sniper, InfantryIndex=6 },
            new(Role.Specialist,InfantryKit.RaidTeam(Faction.Union).call, "Eight elite soldiers with two anti-tank launchers, an anti-air missile and an explosive charge.", Travel.Foot,InfantryKit.RaidSeats,360,3.05f)
                { Sign="raiders", Seconds=43, prices=(null,350,340,310), rig=Role.Line, Raid=true, uniform=National(nameof(Role.Specialist)),
                  AssaultSquad=true, InfantryRange=Person.RifleRange,
                  members=(i,_)=>InfantryKit.RaidMember(i), RadioSlot=0, InfantryIndex=7 },
            new(Role.Mortar,"Mortars", "Fires at reported enemies when it stands still. Press Shell to pick the target yourself.", Travel.Foot,3,270,2.3f)
                { Sign="mortars", Seconds=20, call=("Mortar","Mortar"), job=("Mortar crew",null), standardStores=6*Skirmish.RoundCost,
                  prices=(260,280,280,300), rig=Role.Line, FootMortar=true, uniform=National("MortarTube"),
                  CanScreen=true, InfantryRange=Person.RifleRange, RadioSlot=2,
                  InfantryIndex=8, Picture=40, Bust=41 },
            new(Role.Drone,"Drones", $"Its drone sees everything within {VehicleLibrary.DroneRadius:0} m and can crash into an enemy.", Travel.Foot,2,180,2.8f)
                { Sign="drones", Seconds=18, call=("Drone","Drone"), job=("Drone operator","Surveyor"),
                  PilotsDrone=true, freeName="Survey crew", InfantryRange=Person.RifleRange, InfantryIndex=(int)Role.Scout, Picture=42, Bust=43 },
            new(Role.Badger,"Mortar carrier","Short-range mortar on a vehicle, with a machine gun on the roof.",Travel.Wheel,1,425,crew:4)
                { Sign="mortarcarrier", Seconds=35, standardStores=24, battery=Faction.Union, chinaBuild="ChinaBadger", prices=(null,null,450,null), CanScreen=true,
                  RoundCost=10, reach=(90,440), MissionRounds=4, setSeconds=12, packSeconds=7, WreckHalf=new(3.57f,1.74f), Picture=44 },
            new(Role.Sokol,"Howitzer","Fires three heavy shells at one spot, from far away.",Travel.Wheel,1,545,crew:4)
                { Sign="howitzer", Seconds=44, standardStores=12, battery=Faction.Frontier, chinaBuild="ChinaSokol", prices=(null,null,580,null),
                  RoundCost=20, reach=(230,450), MissionRounds=3, setSeconds=16, WreckHalf=new(4.81f,1.745f), Picture=45 },
            new(Role.Branik,"Rocket pickup","Carries twelve rockets and fires four at a time.",Travel.Wheel,1,490,crew:3)
                { Sign="rockets", Seconds=40, standardStores=12, battery=Faction.FreeTowns, rockets=true, RoundCost=30, reach=(215,435), MissionRounds=4,
                  setSeconds=7, packSeconds=4, WreckHalf=new(2.82f,.91f), Picture=46 },
            new(Role.Katyusha,"Rocket battery","Fires 16 of its 40 rockets over a wide area. Stop it early to save some.",Travel.Wheel,1,760,crew:3)
                { Sign="rockets", Seconds=56, standardStores=40, battery=Faction.Frontier, rockets=true, RoundCost=20, reach=(240,410), MissionRounds=16,
                  setSeconds=18, packSeconds=10, WreckHalf=new(4.7725f,1.46f), Picture=47 },
            new(Role.Himars,"Precision rockets","Two guided rockets hit exactly where you point. Moving targets can get away.",Travel.Wheel,1,825,crew:3)
                { Sign="rockets", Seconds=58, standardStores=6, battery=Faction.Union, rockets=true, RoundCost=75, reach=(260,450), MissionRounds=2,
                  setSeconds=12, packSeconds=6, WreckHalf=new(3.883f,1.219f), Picture=48 },
            new(Role.TOS1A,"Assault rockets","Eight thermobaric rockets that kill behind cover. It has to come close, where anti-tank teams can hit it.",Travel.Wheel,1,695,crew:3)
                { Sign="thermobaric", Seconds=52, standardStores=24, battery=Faction.Frontier, rockets=true, RoundCost=30, reach=(90,210), MissionRounds=8,
                  setSeconds=16, WreckHalf=new(3.7f,1.79f), Picture=49 },
            new(Role.SPG9,"Recoilless gun","Fires at vehicles and infantry when it stands still. The crew sits in the open.",Travel.Wheel,1,265,crew:3)
                { Sign="tankhunter", Seconds=32, hunter=Faction.FreeTowns, openGunTeam=true, fixedBuild="FreeSPG9", MainWeapon=Weapon.Cannon, RoundCost=6,
                  WreckHalf=new(2.82f,.91f), Picture=50 },
            new(Role.AFT10,"Missile carrier","Fires over cover at vehicles another unit can see. That unit has to watch until the missile hits.",Travel.Wheel,1,635,crew:3)
                { Sign="tankhunter", Seconds=48, hunter=Faction.China, fixedBuild="ChinaAFT10", MainWeapon=Weapon.Launcher, SharedObserver=true, RoundCost=6,
                  reach=(2000/VehicleLibrary.RangeScale,0), WreckHalf=new(3.83f,1.6f), Picture=51 },
            new(Role.Apache,"Attack helicopter","Attacks enemies around the place you send it to. Refuels and rearms at a helipad.",Travel.Wheel,1,
                AbramsCost+BradleyCost,crew:2)
                { Sign="gunship", Seconds=48, aircraft=("Ka52","Gazelle","Z10"), WreckHalf=new(7.57f,1.016f), Picture=97 },
            new(Role.BlackHawk,"Transport helicopter","Lands anywhere there is room to pick up and set down soldiers. It needs a helipad only for fuel and repairs.",Travel.Wheel,1,
                BradleyCost,crew:Laws.UH60M.Crew,seats:Laws.UH60M.Seats)
                { Sign="airlift", Seconds=48, aircraft=("Mi8","Huey","Z8L"), Picture=99 },
            new(Role.AirDefense,AirDefenseName(Faction.Union),"Two soldiers with two missiles against helicopters.",
                Travel.Foot,2,LauncherTeamCost,LauncherTeamSpeed)
                { Sign="airdefence", Seconds=18, job=("Launcher",null), standardStores=2,
                  prices=LauncherPrices, rig=Role.AntiArmor, holdsPost=true, HandWeapon=Weapon.Launcher, AirLauncher=true,
                  uniform=National(nameof(Role.AirDefense)), RoundCost=6,
                  members=(i,_)=>i==1 ? Role.Line : Role.AirDefense, RadioSlot=1, InfantryIndex=5, Bust=53 }
        };

        // The command bus shares the truck's cost and crew, but has its own order ID.
        internal static readonly Profile FieldBus=new(Role.Hauler,"Command bus","Parked, it gives units around it better radio contact.",Travel.Wheel,1,
            Roster[(int)Role.Hauler].Cost,crew:Roster[(int)Role.Hauler].Personnel,cargo:90,relay:50,seats:18)
            { Sign="bus", Seconds=Roster[(int)Role.Hauler].Seconds, armies=new[]{Faction.FreeTowns}, Model="FieldBus", fixedBuild="FreeFieldBus", RadioPost="Truck", Tows=true, Picture=29, WreckHalf=new(4.575f,1.59f) };
        // An outpost hires its own courier. It shares the infantry rig, never a combat slot.
        internal static readonly Profile Runner=new(Role.Line,"Runner","Carries ammunition and reports for an outpost",Travel.Foot,1,40,3.15f)
            { Sign="runner", armies=new Faction[0], call=("Squad","Rifles"), job=("Rifleman","Volunteer"), members=RifleSlot, RadioPost="Squad",
              InfantryRange=Person.RifleRange };
        // A forward base, a depot and a helipad each get a truck of their own for their supply road.
        internal static readonly Profile Convoy=new(Role.Hauler,"Convoy truck","Drives supplies from HQ to your other bases.",Travel.Wheel,1,
            Roster[(int)Role.Hauler].Cost,crew:Roster[(int)Role.Hauler].Personnel,cargo:Skirmish.Load,seats:Roster[(int)Role.Hauler].Seats)
            { Sign="truck", armies=new Faction[0], OpenBed=true, RadioPost="Truck", WreckHalf=Roster[(int)Role.Hauler].WreckHalf };
        // Each survivor of a lost vehicle is a separate passenger and returns one member of staff.
        internal static readonly Profile Crewman=new(Role.Line,"Vehicle crew","Unarmed. Send infantry to guide them home or pick them up by truck or helicopter. Enemy infantry can take them prisoner.",Travel.Foot,1,0,3.15f)
            { Sign="runner", armies=new Faction[0], call=("Squad","Rifles"), job=("Crewman","Volunteer"), members=RifleSlot, RadioPost="Squad",
              InfantryRange=Person.RifleRange };
        // They come with a post, a base or a vehicle: never bought, and they take no slot.
        internal bool Attached => Unarmed || this==Convoy;
        // On foot and alone. They neither fight nor work.
        internal bool Unarmed => this==Runner || this==Crewman;
        // What it is to whoever takes it over.
        internal Profile Issue => this==Convoy ? Roster[(int)Family] : this;
        internal static readonly Profile[] SharedOrders, Batteries;
        internal static readonly Profile[] Orders=new Profile[Roster.Length+6];
        internal static readonly Profile LinePair=SwapGun(Role.Line,"LinePair",3);
        internal static readonly Profile GuardSingle=SwapGun(Role.Guard,"GuardSingle",3);
        internal string CardPose { get; private set; }
        internal Profile OtherKit { get; private set; }
        internal int Guns { get; private set; }

        // The two squads price five rifles + one gun and three rifles + two guns.
        // Solve for the swap and round once to the roster's five-supply step.
        static Profile SwapGun(Role family,string pose,int slot)
        {
            var regular=Find(family);
            bool add=regular.Member(slot).Family==Role.Line;
            int Price(Faction army)
            {
                int swap=5*Mathf.RoundToInt((6*Find(Role.Guard).CostFor(army)-5*Find(Role.Line).CostFor(army))/35f);
                return regular.CostFor(army)+(add?swap:-swap);
            }
            var kit=(Profile)regular.MemberwiseClone();
            regular.OtherKit=kit;
            kit.OtherKit=regular;
            kit.CardPose=pose;
            kit.members=(i,army)=>i==slot ? (add?Role.Guard:Role.Line) : regular.members(i,army);
            kit.prices=(Price(Faction.Union),Price(Faction.Frontier),Price(Faction.China),Price(Faction.FreeTowns));
            return kit;
        }

        void BindModels()
        {
            var skeleton=rig ?? Family;
            if (OtherKit!=null)
                for (int i=0;i<Members;i++) if (Member(i).Family==Role.Guard) Guns++;
            CardPose??=Family.ToString();
            Model??=skeleton.ToString();
            RivalModel=National(Model,Faction.Frontier);
            FreeModel=National(Model,Faction.FreeTowns);
            chinaModel=National(Model,Faction.China);
            if (Helicopter) (RivalModel,FreeModel,chinaModel)=aircraft;
            else if (battery is Faction origin)
            {
                fixedBuild=origin==Faction.FreeTowns ? FreeModel : BuildFor(origin);
                Model=RivalModel=FreeModel=fixedBuild;
            }
            else if (fixedBuild!=null && this!=FieldBus) Model=RivalModel=FreeModel=chinaModel=fixedBuild;
            else if (retired) chinaModel=Model;

            if (HandWeapon==Weapon.Machinegun)
                for (int i=0;i<MatchRules.FactionCount;i++) SkinFor((Faction)i,true);
            RadioPost??=Human ? "Team" : "Vehicle";
            if (InfantryIndex==0) InfantryIndex=(int)skeleton;
            if (Picture==0) Picture=(int)skeleton;
            if (Bust==0) Bust=16+InfantryIndex;
        }

        static Profile()
        {
            // IDs 29 and 30 were issued before any later roles. Never slide them on append.
            const int bus=29;
            Orders[bus]=FieldBus;
            Orders[bus+1]=Runner;
            Orders[Roster.Length+2]=Convoy;
            Orders[Roster.Length+3]=Crewman;
            Orders[Roster.Length+4]=LinePair;
            Orders[Roster.Length+5]=GuardSingle;
            for (int i=0;i<Roster.Length;i++)
            {
                if ((int)Roster[i].Family!=i) throw new System.InvalidOperationException($"Roster entry {i} has ID {Roster[i].Family}");
                if (Roster[i].Missing is string gap) throw new System.InvalidOperationException($"{Roster[i].Family} has no {gap}");
                Orders[i<bus ? i : i+2]=Roster[i];
            }
            for (int i=0;i<Orders.Length;i++)
            {
                var profile=Orders[i];
                profile.OrderId=i;
                profile.BindModels();
                // Starting stores for armour read the gun on the resolved chassis.
                if (!profile.Human)
                {
                    profile.Name=profile.NameFor(Faction.Union);
                    profile.Vehicles=VehicleLibrary.Variants(profile);
                    profile.Speed=profile.Vehicles.union.Speed;
                    if (profile.Lift) profile.WreckHalf=new(Laws.UH60M.Length*.5f,profile.Vehicles.union.HalfTrack);
                }
                if (!profile.Unarmed && profile.Human && profile.standardStores==0)
                    profile.standardStores=Person.StartingStores(profile.HandWeapon);
            }
            Batteries=System.Array.FindAll(Roster,p=>p.battery.HasValue);
            SharedOrders=System.Array.FindAll(Roster,p=>!p.Helicopter && p.armies is not { Length:1 } && !p.hunter.HasValue && !p.battery.HasValue);
        }
    }

    // These value records cross the boundary between the world and a command post.
    // They deliberately contain no references to a physical actor or detachment.
    // Relative to the reporting side. No identities or counts across the door.
    internal readonly struct EntryReport
    {
        // Progress: how many per cent of the house the attackers have searched, below zero in the report of those who hold
        // it. Floor: the storey the attackers are out to take, or the lowest the others have not given up.
        internal readonly int Building, At, Progress, Floor;
        // Joined: they are in the house. Holding: the sender is one of those who hold it. Open: the door has been forced or blown.
        internal readonly bool Active, Joined, Holding, Open;

        internal EntryReport(int building,int tick,bool joined,int progress,bool holding=false,bool open=false,int floor=0)
        {
            Active=true;
            Building=building;
            At=tick;
            Joined=joined;
            Progress=progress;
            Holding=holding;
            Open=open;
            Floor=floor;
        }

        internal string Status => !Joined ? Holding ? "Door under attack" : Open ? "At the open door" : "At the door" :
            Holding ? "Enemy in the house" : Floor==0 ? "Clearing the ground floor" : "Clearing upstairs";
        // For a tile or a row too narrow for the whole line.
        internal string Brief => !Joined ? Holding ? "Door attacked" : "At the door" : Holding ? "Enemy inside" : "Clearing";
    }

    // How somebody covers ground outside. Whoever waits, watches over the others or is already in the house stands.
    internal enum Going : byte { Stands, Walks, Runs, Crawls }
    internal enum OwnStep : byte { None, Fire, Look, Trench }

    public readonly struct PersonReport
    {
        public readonly int Key;
        internal readonly string MusterName;
        [LanLocal("Display names and ranks only, never combat experience")]
        readonly Dictionary<int,(string name,int rank,int joined,int face)> identities;
        public string Name => identities!=null && identities.TryGetValue(Key,out var veteran) ? veteran.name : MusterName;
        public readonly Vector2 Position, Facing;
        internal readonly Vector2 Aperture;
        // How far the weapon reaches, and the loaded machine guns of a hull.
        internal readonly float WeaponRange,RakeRange,FlightHeight,FuelKg;
        public readonly Condition Condition;
        public readonly Duty Duty;
        public readonly float Fatigue, Strain;
        public readonly Stance Stance;
        public readonly int Grenades, Ammo, BlastAmmo, Reserve;
        internal readonly PersonalKit Kit;
        internal readonly VehicleCrew Crew;
        internal readonly (Vector2 screen,Vector2 axis,Vector2 gun,float slope,ulong poses,int occupied) Mount;
        internal Vector2 ScreenFacing => Mount.screen;

        internal float OpenArea(VehicleSpec hull,Vector2 at,Vector2 from)
        {
            if (hull==null || Mount.occupied==0) return 0;
            float area=0;
            foreach (var place in hull.OpenSeats)
            {
                if ((Mount.occupied & (1<<place.Seat))==0) continue;
                float height=place.Visible(hull,at,Facing,Mount.axis,Mount.gun,Mount.slope,from,
                    Person.ReadRise(Mount.poses,place.Seat),out _,out _);
                if (height>0) area+=ShotPath.VisibleArea(height);
            }
            return area;
        }
        internal readonly int VehicleRefillCost,VehicleShortage,MachineGunRounds,Missiles,SpareMissiles,AuxRounds;
        public readonly Disposition Temper;
        public readonly int Experience, Injuries, Building;
        internal readonly int Post;
        internal int GradeIndex => Rank(Experience);
        internal static int Rank(int experience)
        {
            int i=0;
            while (i+1<Profile.Grades.Length && experience>=Profile.Grades[i+1].xp) ++i;
            return i;
        }
        // Taking a higher-ranked slot isn't a promotion.
        internal static int ServiceRank(int rank,int joined,int current) => current>joined ? Mathf.Max(rank,current) : rank;
        public string Grade => Profile.Grades[identities!=null && identities.TryGetValue(Key,out var veteran)
            ? ServiceRank(veteran.rank,veteran.joined,GradeIndex) : GradeIndex].name;
        public readonly int At;
        internal readonly int LastSuppression;
        // A packet owns its member array, but sightings can outlive many packets.
        // Keep only immutable observations here, never a link back to the observer.
        readonly Sighting.Snapshot direct, shared;
        public Sighting? Direct => direct?.Value;
        // The marker he has looked for and found nobody at.
        internal readonly (int key,int at)? Empty;
        public Sighting? Shared => shared?.Value;
        internal readonly bool Focused, OutOfReach, Covers, Dashes;
        public int SawAt => direct?.Value.At ?? -1;
        public int HeardAt => shared?.Value.At ?? -1;
        // The newer of what he saw and what he was told, while it is fresh enough to act on.
        internal Sighting? News(int tick) => !Sighting.Recent(SawAt,HeardAt,tick) ? null : HeardAt>SawAt ? Shared : Direct;
        public readonly bool Sheltered, Recovered, Running, Smoking, Pinned;
        // His squad stands by for a man who catches his breath.
        [LanLocal("Shown to the player. Who waits is worked out again every step")] internal readonly bool RestHalt;
        internal readonly bool Aboard;
        internal readonly Labour FieldLabour;
        internal bool Capable => Condition is not (Condition.Dead or Condition.Unable);
        internal bool CarriesStores => !Recovered && Capable;
        internal bool CanFollow => Condition!=Condition.Dead && !Recovered && !Aboard;
        internal bool CanReport => CanFollow && Capable;
        // A wounded member on the ground still has a position of their own.
        // During a carry only the helper supplies a point for field interaction.
        internal bool OnField => CanFollow && Duty!=Duty.Evacuated;
        // Snapshot small, visible distinctions with the roll call. Cards
        // must never poll a person, their helper or a live route for updates.
        internal readonly bool EnRoute, HeldUp, Approaching, Dragging, Transferring, UnderFire, Suppressing, Firing, Reloading, InTrench;
        // Which way rounds are coming in from: 0 for none, otherwise one more than the number Group.Bearing takes.
        internal readonly byte FireFrom;
        // What a crew is doing about it.
        [LanLocal("Shown to the player. The crew's own state is in the fingerprint")] internal readonly Reaction Reaction;
        // On a step of his own near his place, not on the way there.
        internal readonly OwnStep Aside;
        [LanLocal("Shown to the player. His place and speed are in the fingerprint")] internal readonly Going Going;
        [LanLocal("Shown to the player. The search he waits for is in the fingerprint")] internal readonly bool FindingWay;
        // The desk can count down a reported reload, but cannot see a later change in fire orders.
        internal readonly int GunReadyAt;
        internal readonly int PostOrder;
        internal readonly Vector2 TrenchPost;
        internal readonly bool AtTrench;
        // Resting, watching or alert in a trench, as of this roll call.
        internal readonly Vigil Vigil;
        internal readonly byte AidPercent;
        internal readonly int AidSeconds;
        internal readonly bool Unconscious;
        internal readonly string CarePartner;
        internal readonly string IndoorPosition;
        internal readonly EntryReport Entry;

        internal PersonReport(Person p, int tick)
        {
            Key = p.Key;
            At = tick;
            MusterName=p.Name;
            identities=p.Team.Field?.Routes.Game?.BattleEvents.Identities;
            Position = p.Position;
            Facing = p.Facing;
            Aperture = p.Aperture;
            // Of a launcher crew everybody asks how far the launcher reaches.
            WeaponRange = p.Member.CarriesLauncher ? p.ATWeapon.Range : p.Range;
            RakeRange = p.Team.Vehicle!=null ? Skirmish.RakeRange(p) : 0;
            FlightHeight=p.Flight?.Height ?? p.Descent?.Rise ?? 0;
            FuelKg=p.Flight?.Fuel ?? 0;
            Duty = p.Duty;
            RestHalt = p.Team.RestHalt;
            FieldLabour = p.FieldLabour;
            Aboard=p.Aboard;
            Going = p.Going;
            Running = Going==Going.Runs;
            FindingWay=p.FindingWay(tick);
            Smoking = p.OnBreak(tick);
            Condition = p.Health;
            Fatigue = p.Fatigue;
            Strain = p.Strain;
            Pinned = p.Pinned;
            UnderFire = p.UnderFire(tick) && (p.Team.Stats.Human ? Strain>0 : !p.CrewLost);
            FireFrom=p.FireFrom(tick);
            Reaction=p.Reaction.Doing;
            // Include brief actions between radio samples without prolonging the animation.
            LastSuppression=p.LastSuppression;
            Suppressing=p.Mobile && LastSuppression>=0 && tick-LastSuppression<=p.Team.ReportInterval;
            Firing=p.InAction(tick);
            Reloading=p.Reloading(tick);
            GunReadyAt=Profile.Indirect(p.Team.Role) ? p.Team.GunReadyAt : 0;
            Stance = p.Stance;
            Grenades = p.Grenades;
            Kit=p.Kit;
            Crew=p.Crew;
            Mount=default;
            if (p.Team.Vehicle is { } rig)
            {
                Mount.screen=rig.SmokeBanks>0 ? p.ScreenAxis : default;
                if (rig.OpenSeats.Length>0)
                {
                    (Mount.axis,Mount.gun,Mount.slope)=OpenSeat.Aim(p);
                    Mount.poses=p.CrewPositions;
                    foreach (var place in rig.OpenSeats) if (p.CrewPresent(place.Seat)) Mount.occupied|=1<<place.Seat;
                }
            }
            (VehicleRefillCost,VehicleShortage,_)=p.Rearm();
            SpareMissiles=p.SpareMissiles;
            MachineGunRounds=Missiles=AuxRounds=0;
            if (p.Stations!=null)
                for (int i=0;i<p.Stations.Length;i++)
                {
                    int rounds=p.Stations[i].Ammo;
                    switch (p.Team.Vehicle.Secondary[i].Weapon)
                    {
                        case Weapon.MountedGun: MachineGunRounds+=rounds; break;
                        case Weapon.Launcher: Missiles+=rounds; break;
                        case Weapon.Cannon: AuxRounds+=rounds; break;
                    }
                }
            Ammo = p.Ammo;
            BlastAmmo = p.BlastAmmo;
            Reserve = p.Team.Reserve;
            Temper = p.Temper;
            Experience = p.Experience;
            Injuries = p.Injuries;
            direct = p.DirectReport;
            Empty = p.Empty;
            shared = p.SharedReport;
            OutOfReach=tick<p.Team.OutOfReachUntil;
            Covers=tick<p.Team.CoversUntil;
            Dashes=p.Dashes;
            Focused = p.Target!=null && (p.Team.Stats.SharedObserver ? shared : direct)?.Value.Key==p.Target.Key;
            Sheltered = p.Sheltered;
            InTrench=p.InTrench;
            // The guide assigns MarchGoal before the individual hears the order.
            PostOrder=p.HasTeamOrder && p.Team.TrenchOrder==p.LastOrder ? p.LastOrder : -1;
            TrenchPost=PostOrder>=0 ? p.MarchGoal : default;
            AtTrench=p.AtTrench;
            Vigil=p.Vigil;
            Recovered=p.Recovered;
            EnRoute=p.Mobile && (p.TravelPending || Duty is Duty.Moving or Duty.Returning or Duty.SeekingShelter);
            HeldUp=p.HeldUp || p.Velocity==Vector2.zero && p.ArmorAhead(tick);
            Aside=p.Aside;
            Approaching=p.Duty==Duty.Assisting && !p.Helping;
            Dragging=p.Duty==Duty.Carrying && p.Dragging || p.Duty==Duty.Evacuated && p.Helper?.Dragging==true;
            CarePartner=p.CarePartner;
            Unconscious=p.Unconscious;
            AidSeconds=p.BleedingAt(tick) ?
                (p.AidDeadline-p.Bleeding+Production.TicksPerSecond-1)/Production.TicksPerSecond : 0;
            Transferring=!p.Team.Stats.Human && tick<p.Team.TransferUntil && !p.TravelPending && p.Health!=Condition.Dead;
            AidPercent=p.Health is Condition.Injured or Condition.Unable ?
                (byte)Mathf.Clamp((int)(p.Aid*100),0,99) : (byte)0;
            // The dead stay on the floor where they fell, but they hold no house for their squad.
            var house=p.Health==Condition.Dead ? null : p.Building;
            Building = p.Inside && house!=null ? house.Id : -1;
            Post = p.ReportedPost;
            IndoorPosition=house==null ? null : p.IndoorPosition;
            Entry=house?.ReportFor(p,tick) ?? default;
        }
    }

    public readonly struct Sighting
    {
        internal enum Activity : byte { Still, Moving, DugIn, Firing, Engine }
        internal bool ByEar => Action==Activity.Engine;
        internal bool Supersedes(in Sighting old,int now) =>
            Key==old.Key && ByEar!=old.ByEar && Recent(At,-1,now) && Recent(old.At,-1,now) ? !ByEar : At>old.At;
        internal readonly Activity Action;
        [System.Flags] enum State : byte { Evacuating=1, OpenAbove=2 }
        readonly State state;
        internal bool Evacuating => (state&State.Evacuating)!=0;
        internal bool OpenAbove => (state&State.OpenAbove)!=0;
        internal readonly Faction? ObservedEquipment;
        internal readonly float FlightHeight;
        internal bool Airborne => FlightHeight>0;
        internal VehicleSpec Vehicle => Stats.VehicleFor(ObservedEquipment ?? Faction.Union);

        internal float MainReach(bool fixedGun) => Profile.IsLauncher(Shape) ?
            LauncherSpec.For(ObservedEquipment ?? Faction.Union,Shape).Range :
            fixedGun ? Person.FixedGunRange : Vehicle?.Gun?.Range ?? Stats.DirectRange;

        // How far off it can fire on a low aircraft: with its own weapon, or with a machine gun on the roof.
        internal float SkyReach
        {
            get
            {
                float reach=Stats.CanTrackAircraft ? MainReach(false) : 0;
                if (Vehicle is { } hull)
                    foreach (var gun in hull.Secondary)
                        if (gun.CoversAir && gun.CanEngage(false,true)) reach=Mathf.Max(reach,gun.Gun.Range);
                return reach;
            }
        }

        // An unknown fit uses the same class estimate as the contact card.
        // Never look up a live occupant to plan a route.
        internal float Coverage => CoverageIn(1);
        internal float CoverageIn(Battlefield map,int tick) => map.SightLimit(tick,CoverageIn(map.SightShare(tick)));
        internal float CoverageIn(float light)
        {
            var kit=InfantryKit.For(ObservedEquipment ?? Faction.Union);
            var glass=Vehicle?.Optics ?? kit.Instrument(Shape,Post>=0);
            return Mathf.Min(Stats.DirectRange,EstimatedReach(glass,light));
        }
        // From how far it makes out somebody who sneaks past on bent knees.
        internal float FindsCrouched(float light) =>
            EstimatedReach(Vehicle?.Optics ?? InfantryKit.For(ObservedEquipment ?? Faction.Union).Instrument(Shape,Post>=0),light)*Laws.OnKnee;
        // A contact identifies a team type, never a particular slot. Average over its issued kit.
        internal float EstimatedReach(Laws.Optic glass,float light)
        {
            if (!Stats.Human || light>=1 || glass.Thermal) return glass.Reach(light);
            var kit=InfantryKit.For(ObservedEquipment ?? Faction.Union);
            float sum=0;
            for (int i=0;i<Stats.Members;i++) sum+=glass.Reach(light,kit.Night(Stats,i));
            return sum/Stats.Members;
        }
        internal bool Armored => Vehicle?.Armored==true;
        // An open main mount offers the crew as a target when it fires.
        internal bool ClosedArmour => !ByEar && !Airborne && Stats.DirectArmor && Armored && !Vehicle.OpenGun;

        internal bool CanAnswer(Profile member,int ammo,LauncherSpec shoulder,int grenades,Vector2 from) =>
            shoulder?.Suits(Vehicle,Airborne)==true || ammo>0 && Person.DirectWeapon(member.Sidearm,Vehicle,airborne:Airborne) ||
            !Airborne && Shape!=Role.Tank && member.Human && !member.CarriesLauncher && grenades>0 && Person.InThrowRange((Position-from).sqrMagnitude);

        internal sealed class Snapshot
        {
            internal readonly Sighting Value;
            internal Snapshot(Sighting value) => Value=value;
        }

        internal bool Located(int tick) => Laws.ReportChance(this,tick,Laws.MarkerRadius)>.5f;
        // How likely he is still at this place. Only count the part of the uncertainty circle guaranteed to fit around the point.
        internal float ChanceAt(Vector2 at,int tick) => ChanceAt(at,tick,Skirmish.ContestRadius);
        float ChanceAt(Vector2 at,int tick,float within) => Laws.ReportChance(this,tick,within-Vector2.Distance(Position,at));
        internal bool CloseTo(Vector2 at,int tick) => ChanceAt(at,tick)>.5f;
        internal bool CloseTo(Vector2 at,int tick,float within) => ChanceAt(at,tick,within)>.5f;

        internal const int ReportLife=85;
        internal static bool Recent(int sawAt,int heardAt,int tick)
        {
            int latest=Mathf.Max(sawAt,heardAt);
            return latest>=0 && tick-latest<ReportLife;
        }

        public readonly int Key, At;
        // A ground position alone cannot distinguish vertically stacked windows.
        public readonly int Post;
        public readonly string Source;
        public readonly Vector2 Position, Facing;
        public Role Shape => Stats.Family;
        internal readonly int OrderId;
        internal Profile Stats => Profile.Orders[OrderId];

        public Sighting(int key, int at, string source, Vector2 position, Vector2 facing, Role shape)
            : this(key,at,source,position,facing,Profile.Roster[(int)shape]) {}

        // An engine identifies a class, never the model, crew, facing or exact height.
        internal Sighting(Person engine,int at,string source,Vector2 estimate)
            : this(engine.Key,at,source,estimate,Vector2.zero,engine.Flight!=null ? Role.BlackHawk :
                engine.Team.Vehicle.Tracked ? Role.IFV : Role.Hauler) => Action=Activity.Engine;

        // An escort in view does not identify an unseen launcher.
        internal Sighting(Person subject,int at,string source)
            : this(subject.Key,at,source,subject.Position,subject.Facing,
                Profile.IsLauncher(subject.Team.Role) ? subject.Member : subject.Team.Stats,
                subject.ReportedPost,subject.Flight?.Height ?? 0)
        {
            ObservedEquipment=subject.Team.Equipment;
            if (subject.Team.Evacuating) state|=State.Evacuating;
            // Freeze the cover over this post in the report, including the floor above a downstairs guard.
            if (Post>=0 && subject.Building is { CanAdapt:true } room)
            {
                if (subject.OnDeck || (room.FractureCount>0 || !room.RoofRemains) &&
                    (!room.TwoStorey || subject.Lift>=room.RoofLevel-room.Pitch) &&
                    !ShotPath.Crosses(room.SightMap,room,Position.World(room.Foundation+room.Height+1),
                        Position.World(room.Foundation+subject.FloorHeight+Skirmish.PostBodyHeight))) state|=State.OpenAbove;
            }
            Action=subject.Walking || subject.Velocity.sqrMagnitude>.01f ? Activity.Moving :
                subject.InTrench ? Activity.DugIn : subject.InAction(at) ? Activity.Firing : Activity.Still;
        }

        // The same report with the place that was judged from it.
        internal Sighting(in Sighting report,Vector2 at)
        {
            this=report;
            Position=at;
        }

        internal Sighting(in VisibleEnemy enemy,Faction equipment)
            : this(enemy.Key,enemy.SeenAt,"In sight",enemy.Motion.Position,enemy.Motion.Facing,enemy.Stats,
                enemy.Motion.Post,enemy.Motion.FlightHeight) => ObservedEquipment=equipment;

        internal Sighting(int key, int at, string source, Vector2 position, Vector2 facing, Profile stats,int post=-1,float flightHeight=0) : this()
        {
            FlightHeight=flightHeight;
            Post = post;
            Key = key;
            At = at;
            Source = source;
            Position = position;
            Facing = facing;
            OrderId = stats.OrderId;
        }
    }

    // Labels can change without changing dispatch, retry or acknowledgement.
    internal enum OrderReply : byte { Update, Acknowledged, Refused, Unreachable, Short, HeldUp }
    internal enum MovePurpose : byte { Other, Direct, DefendBase, Attack, Board, Unload, Withdraw, Service, Land, Circle }

    // The requested and accepted orders can differ while a message travels.
    // Copy their map details together so a refusal restores the entire assignment.
    internal struct OrderDetails
    {
        public OrderPause Pause;
        public MovePurpose ResumePurpose;
        public bool ResumeRun;
        public Intent? Kind;
        public MovePurpose Purpose;
        public int Escort, OrderedAt;
        // Where the sender saw the unit as he gave the order.
        public Vector2 From;
        // The ticket of the job they were sent to. Zero for any other order.
        public int Work;
        // The place an attack goes in for, and the start line if this is its last run.
        public Vector2 Entry, StepOff;
        public bool Covered;
        // The vehicle they are after, where their side last saw it.
        public Sighting? Quarry;
        // The side of the house the order says to watch. None: as they see fit.
        public Vector2 Toward;
        public bool Approach => StepOff!=default;
        // A helicopter with this order comes down at the end of it.
        internal readonly bool Lands => Kind==Intent.Hold ? Purpose!=MovePurpose.Unload : Kind==Intent.Move && Purpose is MovePurpose.Land or MovePurpose.Board;
        internal readonly bool Attacking(in Sighting seen,int tick) => Entry!=default && seen.CloseTo(Entry,tick);
        // Watch: the street they look out on when they have arrived and nobody is about.
        public string Task, Place, Watch;
        public Vector2[] TrenchPosts;
        public int? Building;
    }

    // The unit on the command map is the last received roll call, not the simulation object.
    public sealed class Group
    {
        [LanLocal("Names on the crew rows")] internal System.Func<int,string> CrewName;
        public readonly int Id, Party, Side;
        public readonly string Call;
        public readonly string Number;
        public Role Role => Stats.Family;
        public readonly Profile Stats;
        internal Faction Equipment;
        internal VehicleSpec Vehicle => Stats.VehicleFor(Equipment);
        internal bool Armored => Vehicle?.Armored==true;
        internal int Durability => Vehicle?.Durability ?? 1;
        internal int RepairCost => Stats.RepairCostFor(Equipment);
        internal Profile Member(int slot) => Stats.Member(slot,Equipment);
        internal NightAid NightSight
        {
            get
            {
                var kit=InfantryKit.For(Equipment);
                var best=NightAid.None;
                for (int i=0;i<Reports.Length;i++)
                {
                    if (!Reports[i].CanReport) continue;
                    var aid=kit.Night(Stats,i);
                    if (aid>best) best=aid;
                }
                return best;
            }
        }
        internal LauncherSpec ATWeapon => Stats.Raid ? InfantryKit.For(Equipment).LightLauncher : LauncherSpec.For(Equipment,Role);
        internal int Seats => Stats.SeatsFor(Equipment);
        // The ramp opens and closes at pickup, then opens once at the stop.
        internal float TransferSeconds(int riders,Force force,Vector2 pickup)
        {
            int open=Stats.OpenTicks(Equipment), ahead=Mathf.Max(0,riders-1);
            int leaving=open+ahead*Stats.StepTicks;
            // Seats fill from the cab. The walk down the bed overlaps the opening and the queue.
            if (Vehicle.Plates.TailgateWalk is { } walk)
                for (int seat=0;seat<riders && seat<walk.Length;seat++)
                    leaving=Mathf.Max(leaving,Vehicle.ToGateTicks(seat)+seat*Stats.StepTicks);
            // Depart can be heard while the ramp shuts. The driver opens up at the stop without another word.
            int depart=Mathf.Max(open,Siltline.Radio.OrderDelay(force,pickup,this));
            return (BoardTicks(riders)+depart+leaving+Stats.PassageTicks)*Skirmish.Step;
        }
        // The door opens and one after the other climbs in.
        internal int BoardTicks(int riders)
        {
            int ahead=Mathf.Max(0,riders-1);
            return Stats.OpenTicks(Equipment)+(Stats.OpenBed ? ahead/2 : ahead)*Stats.SillTicks+Stats.PassageTicks;
        }
        // The driver comes up, takes them aboard and brings them there. As the crow flies it is never too long, and quickly
        // told. Whether they ride is settled by the road he takes. No road is looked for once the ride can't stay under the
        // most it may take: it counts as endless then.
        internal float RideTime(Routes roads,Force force,int riders,Vector2 pickup,Vector2 stop,bool byRoad,float? walkToPickup=null,
            float most=float.PositiveInfinity)
        {
            float Drive(Vector2 from,Vector2 to,bool road) => from==to ? 0 :
                Vehicle.DriveTime(road ? roads.RoadCost(from,to,Vehicle) : roads.Least(from,to,Vehicle));
            float Meet(bool road)
            {
                float meet=Drive(Position,pickup,road);
                return walkToPickup is float walk ? Mathf.Max(walk,meet+Siltline.Radio.OrderDelay(force,Position,this)*Skirmish.Step) : meet;
            }
            float transfer=TransferSeconds(riders,force,pickup), least=Drive(pickup,stop,false), ride=Meet(false)+least+transfer;
            if (!byRoad) return ride;
            if (ride>=most) return float.PositiveInfinity;
            float there=Meet(true);
            return there+least+transfer>=most ? float.PositiveInfinity : there+Drive(pickup,stop,true)+transfer;
        }
        internal int CrewSize => Stats.PersonnelFor(Equipment);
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
        static int LatestReserve(System.ReadOnlySpan<PersonReport> reports)
        {
            int latest=-1,stock=-1;
            foreach (ref readonly var report in reports)
            {
                if (report.At<=latest) continue;
                latest=report.At;
                stock=report.Reserve;
            }
            return stock;
        }

        internal bool UsesSquadAmmo => Stats.Human && !Profile.IsLauncher(Role);
        internal int AmmoCapacity => Vehicle?.MissilesOnly==true ? Vehicle.MissileCapacity : Stats.StoresFor(Equipment);

        // Cargo may be full even when the vehicle itself cannot fire. Only use
        // the roll call available to the recipient, including for the launcher.
        internal (int stock,int capacity) AmmoIn(PersonReport[] reports)
        {
            if (UsesSquadAmmo) return SupplyIn(reports);
            if (reports==null || reports.Length==0 || reports[0].At<0) return (-1,AmmoCapacity);
            ref readonly var lead=ref reports[0];
            if (!lead.CarriesStores) return (-1,0);
            return (Vehicle?.MissilesOnly==true ? lead.Missiles : RoundsOf(reports,0).stock,AmmoCapacity);
        }
        // What a member is counted by: a launcher's gunner by his missiles, everybody else by his rounds.
        internal (int stock,int capacity) RoundsOf(int slot) => RoundsOf(people,slot);
        (int stock,int capacity) RoundsOf(PersonReport[] reports,int slot) =>
            (Member(slot).CarriesLauncher ? reports[slot].BlastAmmo : reports[slot].Ammo,Member(slot).StoresFor(Equipment));
        internal bool LowAmmo
        {
            get
            {
                var (stock,capacity)=ReportedAmmo;
                // A raid team that has fired all its launchers comes back for new ones.
                return LowSupply(stock,capacity) || Stats.Raid && !Shoulders(air:false) && !Shoulders(air:true);
            }
        }
        internal bool ArmedLauncher => Shoulders(air:false);
        // Somebody reports a loaded launcher on his back, for vehicles or for aircraft.
        internal bool Shoulders(bool air)
        {
            if (Stats.Human)
                for (int i=0;i<Reports.Length;i++)
                    if (Reports[i].CanReport && Reports[i].BlastAmmo>0 && Stats.ShoulderFor(Equipment,i)?.Air==air) return true;
            return false;
        }
        internal bool ShortReserve => Stats.Human && ReportedReserve is var stock && stock>=0 && stock*2<Stats.StockLimit(Reports.Length);
        internal bool EmptyAmmo => ReportedAmmo is (0,>0);
        internal bool AwaitsRounds => details.Pause==OrderPause.Supplies && Order==Intent.Garrison;

        // The reserve is shared, even though every member reports a copy.
        internal (int stock,int capacity) ReportedSupply => SupplyIn(people);
        internal int ReportedShortage
        {
            get
            {
                var (stock,capacity)=ReportedSupply;
                if (stock<0) return 0;
                int stores=Stats.Human || Stats.Cargo>0 ? Mathf.Max(0,capacity-stock) : 0;
                return Stats.Human ? stores : stores+people[0].VehicleShortage;
            }
        }
        internal int ReportedRefillCost => !Stats.Human && people is { Length:>0 } && people[0].At>=0 ?
            people[0].VehicleRefillCost : 0;
        internal (int stock,int capacity) SupplyIn(PersonReport[] people)
        {
            if (!Stats.Human)
            {
                if (Stats.Cargo>0) return (LatestReserve(people),Stats.Cargo);
                var rounds=AmmoIn(people);
                int cost=Stats.RoundCost;
                return (rounds.stock<0 ? -1 : rounds.stock*cost,rounds.capacity*cost);
            }
            if (people==null) return (-1,0);
            int stock=LatestReserve(people);
            int capacity=Stats.StockLimit(people.Length);
            for (int i=0;i<people.Length;i++)
            {
                ref readonly var p=ref people[i];
                if (stock>=0 && !p.CarriesStores) continue;
                var member=Member(i);
                int cost=member.Sidearm.RoundCost;
                int shoulder=Stats.ShoulderCost(Equipment,i);
                if (stock>=0) stock+=p.Ammo*cost+p.BlastAmmo*shoulder;
                capacity+=member.Sidearm.StoresFor(Equipment)*cost+Stats.ShoulderLoad(Equipment,i)*shoulder;
            }
            return (stock,capacity);
        }
        internal static bool LowSupply(int stock,int capacity) => stock>=0 && stock*5<capacity;
        internal ServiceRecord[] Service;
        public Vector2 Position { get; internal set; }
        public Vector2 Destination { get; internal set; }
        public int ReportedAt { get; internal set; }
        public int ReceivedAt { get; internal set; }
        public int Acknowledged { get; internal set; }
        public int Issued { get; internal set; }
        public int OrderedAt => details.OrderedAt;
        // When the last message sent reaches the squad. Its answer needs the same way back.
        internal int OrderDue;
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
        public bool Archived(int tick) => Stats==Profile.Runner || Stats==Profile.Crewman && Safe || LostAt>=0 && tick-LostAt>=200;
        public int Present { get; internal set; }
        // How many men's work they do between them.
        internal float Hands => Laws.Hands(Role)*Mathf.Max(1,Present);
        // How tired they are between them, by their last report.
        internal float Tired
        {
            get
            {
                float sum=0;
                int count=0;
                foreach (ref readonly var p in Reports)
                {
                    if (!p.CanReport) continue;
                    sum+=p.Fatigue;
                    ++count;
                }
                return count==0 ? 0 : sum/count;
            }
        }
        public float LinkSeconds => ReportedAt<0 ? 0 : (ReceivedAt-ReportedAt)*Skirmish.Step;
        public bool EnRoute { get; internal set; }
        public bool Safe { get; internal set; }
        public bool FieldStation { get; internal set; }
        public bool SuppliesNearby { get; internal set; }
        public bool Busy { get; internal set; }
        public bool WorkPaused { get; internal set; }
        public bool Contact { get; internal set; }
        // The unit's last line on the radio, and whether it has already called
        // in the fire or the pinning it is under now, so a fight is told once.
        internal int CaptionAt = -100000;
        internal int ArrivalReported;
        // The last round the unit heard coming in close.
        internal int IncomingAt = -100000;
        internal int LastFireReport = -100000;
        internal const int FireQuietTicks=8*Production.TicksPerSecond;
        internal bool RecentFire(int now) => now-LastFireReport<FireQuietTicks;
        internal bool UnderFire, PinnedDown;
        // The one or two sides the squad last reported fire from, as bits for Bearing.
        internal byte FireFrom;
        internal const int Octants=8;
        internal static readonly string[] Compass={ "east","northeast","north","northwest","west","southwest","south","southeast" };
        const int HalfTurn=Octants/2;
        internal static int Octant(Vector2 way) => Mathf.RoundToInt(BattleMath.Atan2(way.y,way.x)*(HalfTurn/Mathf.PI)) & (Octants-1);
        internal static Vector2 Bearing(int octant) => new(BattleMath.Cos(octant*Mathf.PI/HalfTurn),BattleMath.Sin(octant*Mathf.PI/HalfTurn));
        public bool Ready => Commandable && !Stats.Unarmed;
        // The crew of a lost vehicle takes orders too, but nobody plans with it.
        internal bool Commandable => Present > 0 && !Safe && Stats!=Profile.Runner;
        internal bool Surrendered { get; set; }
        // Last received damage report, not the live actor behind a delayed link.
        internal int Hull => Stats.Human || people==null || Dead>0 ? 0 :
            Mathf.Max(0,Durability-people[0].Injuries);
        bool ActiveVehicle => !Stats.Human && Ready;
        internal bool Disabled => ActiveVehicle && people[0].Crew.Disabled;
        internal bool Damaged => ActiveVehicle && (people[0].Injuries>0 || people[0].Crew.Wounds!=0 || people[0].Crew.Disabled);
        internal DroneState FlightState;
        internal int DroneLaunch;
        internal Vector2 ScoutPoint;
        internal bool Scouting => FlightState==DroneState.Scouting;
        internal bool NeedsLaunch => FlightState is DroneState.Grounded or DroneState.Recalling;
        internal bool OnMission { get; set; }
        internal bool ChargeSpent;
        internal Vector2 MissionTarget, MissionAim;
        // While pending this is the request. A reply confirms the actual order,
        // including a refusal that leaves the previous one in effect.
        OrderDetails details;
        internal OrderDetails Details => details;

        // What keeps it waiting, for the card, the log and the map. None of it decides anything.
        [LanLocal("Shown only")] internal Sighting? KeptBy;
        [LanLocal("Shown only")] internal (Group wounded,Sighting? gun)? AidHeld;
        [LanLocal("Shown only")] internal int WaitTold=-CommandPost.FightQuiet;
        // The gun this unit, or the man it would fetch, is kept from.
        internal Sighting? HeldBy => details.Pause is OrderPause.Outgunned or OrderPause.Breaking ? KeptBy : AidHeld?.gun;

        // A halt for a gun names it once it is known which one it was.
        internal string PauseReason
        {
            get
            {
                if (KeptBy is not Sighting gun || details.Pause is not (OrderPause.Outgunned or OrderPause.Breaking)) return details.Pause.Reason();
                bool running=details.Pause==OrderPause.Breaking;
                if (gun.Stats.Helicopter) return running ? "Running for cover from an enemy helicopter" : "Paused, out of sight of an enemy helicopter";
                return gun.Shape==Role.Tank ? running ? "Running for cover from an enemy tank" : "Paused, out of sight of an enemy tank" :
                    running ? "Running for cover from enemy armour" : "Paused, out of sight of enemy armour";
            }
        }

        // Why nobody fetches the wounded, on the card of the casualty and of the medic who waits.
        internal string AidWait
        {
            get
            {
                if (AidHeld is not { } wait) return null;
                var shape=wait.gun?.Shape;
                if (wait.wounded==this) return shape==null ? "Wounded wait, in the enemy's sight" :
                    shape==Role.Tank ? "Wounded wait, enemy tank covers them" : "Wounded wait, enemy armour covers them";
                return Label(shape==null ? "Waiting, enemy sees " : shape==Role.Tank ? "Waiting, enemy tank covers " : "Waiting, enemy armour covers ",
                    wait.wounded.Call);
            }
        }
        internal Intent? Order => details.Kind;
        internal Assignment PendingWork;
        internal (bool run,Vector2 heading)? PendingMove;
        internal StaffRequest Staffing;
        internal SupplyLine Supply;
        Group riding;
        [LanLocal("the number of squads whose Riding names this transport")]
        int passengers;
        internal Group Riding
        {
            get => riding;
            set
            {
                if (riding!=null) --riding.passengers;
                riding=value;
                if (riding!=null) ++riding.passengers;
            }
        }
        internal bool HasPassengers => passengers!=0 || expected.Count!=0;
        internal Skirmish.FieldTrip Trip;
        Group boarding;
        // The transport this squad is on its way into. The crew knows who it waits for.
        internal Group Boarding
        {
            get => boarding;
            set
            {
                if (boarding==value) return;
                boarding?.expected.Remove(this);
                boarding=value;
                value?.expected.Add(this);
            }
        }
        [LanLocal("the squads whose Boarding names this transport")]
        readonly List<Group> expected=new(2);
        internal int SupplyTicket;
        public bool Pending => Issued > Acknowledged;
        internal bool Holding => !Pending && Order==Intent.Hold;
        // Told to by the player, not only waiting for a ride or for passengers.
        internal bool ToldToHold => Holding && Purpose!=MovePurpose.Board;
        internal bool Reserved => Holding || Order==Intent.Tow || Staffing!=null || Supply!=null || Boarding!=null || Riding!=null || Assault!=null || Trip!=null;
        internal bool AllowsDispatch => !Pending && !Reserved && !Disabled;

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
        // The attack this unit is part of, until it is over or somebody gives it another order.
        internal AssaultPlan Assault;
        public string GarrisonName { get; internal set; }
        public string Feedback { get; internal set; }
        // The reasons it has given why the current order can't go on.
        internal readonly List<string> ToldWhy=new();
        public readonly List<Vector2> Course = new List<Vector2>();
        internal int CourseRevision = -1, CourseReview;
        internal float CourseCost;
        // The pieces of it that reported weapons see, for the picture.
        internal readonly List<(Vector2 from,Vector2 to)> CourseFire=new();
        internal void ClearCourse()
        {
            Course.Clear();
            CourseFire.Clear();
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

        internal enum ActivityDetail : byte { Other, Trench, Idle, TrenchBlocked, Contact, HandWork }

        public string Activity => DescribeActivity(out _);
        // What most of those on their way did when they last reported. The rest may be watching over them.
        Going Reported
        {
            get
            {
                System.Span<int> ways=stackalloc int[4];
                foreach (ref readonly var p in Reports) if (p.Capable) ++ways[(int)p.Going];
                return Most(ways);
            }
        }
        internal static Going Most(System.Span<int> ways)
        {
            int going=ways[(int)Going.Walks]+ways[(int)Going.Runs]+ways[(int)Going.Crawls];
            return 2*ways[(int)Going.Runs]>going ? Going.Runs : 2*ways[(int)Going.Crawls]>going ? Going.Crawls :
                going>0 ? Going.Walks : Going.Stands;
        }

        // Who has them in sight passes how they go now. Otherwise their reports tell.
        internal string DescribeActivity(out ActivityDetail detail,bool showCondition=true,Going? seen=null,Section.Stalking stalks=Section.Stalking.None)
        {
            detail=ActivityDetail.Other;
            if (Surrendered) return "Surrendered";
            if (Safe) return "Home";
            if (ReportedAt<0 || people==null) return "No report yet";
            if (!Stats.Human && people[0].Condition==Condition.Unable) return "Abandoned";
            if (Dead==people.Length) return Stats.Human?"No survivors":"Destroyed";
            if (Order==Intent.Tow && !Pending) return Task;
            if (Disabled) return people[0].Crew.Report(Stats);
            if (!Commandable)
            {
                foreach (ref readonly var p in Reports)
                    if (p.Condition==Condition.Unable && p.Duty==Duty.Evacuated) return "Wounded, on the way out";
                return AidWait ?? "Needs aid";
            }
            if (Riding!=null && !Pending) return Label("Aboard ",Riding.Call);
            if (Boarding!=null) return details.Pause==OrderPause.Boarding ? AidWait ?? "Treating a wounded soldier first" : Label("Boarding ",Boarding.Call);
            if (Party>=0 || Stats==Profile.Crewman && Issued==0)
                return Party<0 && !EnRoute ? LastOut.Waiting : "Returning to base";
            if (Supply is { RoadDanger:true }) return Supply.Why;
            if (Pending) return Purpose==MovePurpose.Direct ? Label("Sent to ",Place) : Label("Sent: ",Task);
            if (details.Pause==OrderPause.Supplies && (Stats.DirectArmor || Purpose==MovePurpose.Service && Order!=Intent.Work)) return "Fetching ammunition";
            if (AwaitsRounds) return "Out of ammo, waiting for supplies";
            if (details.Pause==OrderPause.Evading && EnRoute && ActiveVehicle && Vehicle.Burning(people[0].Injuries)) return "On fire, getting away";
            if (EnRoute && details.Pause is OrderPause.None or OrderPause.Regrouping && people[LeaderSlot].RestHalt) return "Resting the wounded";
            if (details.Pause is not (OrderPause.None or OrderPause.Guiding)) return PauseReason;
            if (Entry.Active) return Entry.Status;
            if (Target>=0 && Held==0 && Reply==OrderReply.Short) return "Door blocked";
            if (WorkBlocked) return "Held up";
            if (Busy)
            {
                if (WorkPaused) return "Taking shelter";
                // A late arrival must not speak for the hands already at work.
                if (Order==Intent.Work && Stats.Human)
                    foreach (ref readonly var p in Reports)
                        if (p.Capable && p.Duty==Duty.Working)
                        {
                            detail=ActivityDetail.HandWork;
                            return Task;
                        }
                return EnRoute ? Label("To site ",Place) : Task;
            }
            if (Garrison>=0 && !EnRoute) return Label(Contact ? "Contact at " : "Holding ",GarrisonName);
            if (people[0].Transferring) return "Handing over ammo";
            if (FieldStation) return "Aid and radio post";
            // The first name on the roll is not necessarily the person
            // doing the work. Preserve a rescue even while others move.
            bool resting=false, shelter=false, helping=false, approaching=false, waiting=false;
            int moving=0, firing=0, looking=0, digging=0;
            foreach (ref readonly var p in Reports)
            {
                if (!p.Capable) continue;
                if (p.FieldLabour!=Labour.None) return p.FieldLabour==Labour.Mine ? "Laying mines" : "Clearing mines";
                if (p.Duty==Duty.Working && Stats.FieldRepairs) return Order==Intent.SupplyWait ? Task : "Salvaging";
                if (p.Duty==Duty.Carrying) return p.Dragging ? "Dragging casualty" : "Carrying casualty";
                approaching|=p.Approaching;
                helping|=p.Duty==Duty.Assisting && !p.Approaching;
                shelter|=p.Duty==Duty.SeekingShelter;
                if (p.Duty==Duty.Moving)
                {
                    ++moving;
                    if (p.Aside==OwnStep.Fire) ++firing;
                    else if (p.Aside==OwnStep.Look) ++looking;
                    else if (p.Aside==OwnStep.Trench) ++digging;
                }
                waiting|=p.HeldUp;
                resting |= p.Duty==Duty.Resting;
            }
            if (helping) return "Giving aid";
            if (approaching) return "Going to help";
            if (AidHeld is { } held && held.wounded!=this) return AidWait;
            if (shelter) return "Seeking shelter";
            if (stalks!=Section.Stalking.None) return stalks==Section.Stalking.Closing ? "Creeping up" : "Taking aim";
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
                if (Purpose==MovePurpose.Service) return Task;
                if (Purpose==MovePurpose.Withdraw) return "Retreating";
                if (Purpose==MovePurpose.Circle) return Label("Circling ",Place);
                if (people[LeaderSlot].FindingWay) return "Finding a way";
                if (moving>0 && firing+looking+digging==moving)
                    return looking>0 ? "Moving to see the enemy" : firing>0 ? "Moving to a firing position" : "Taking cover in the trench";
                // Nobody of them is on his feet: say what keeps them, not where they would be going.
                if (resting && moving==0)
                    return PinnedDown ? "Pinned down" : UnderFire ? "Taking cover" : Wounded>0 ? "Resting the wounded" : "Resting";
                // A garrison can report its upgraded building while the last members are still on the way.
                var goal=Garrison>=0 && Garrison==Target ? GarrisonName ?? Place : Place;
                var way=seen ?? Reported;
                if (people[LeaderSlot].Dashes && way==Going.Runs) return "Running, open ground";
                return goal==null ? "Moving" :
                    Label(way==Going.Runs ? "Running to " : way==Going.Crawls ? "Crawling to " : "Moving to ",goal);
            }
            if (expected.Count!=0) return Label("Waiting for ",expected[0].Call);
            if (showCondition && Wounded>0) return AidWait ?? "Injured";
            if (showCondition && Damaged) return people[0].Crew.Wounds!=0 ? people[0].Crew.Report(Stats) : "Damaged";
            if (resting) return "Resting";
            if (people[LeaderSlot].Covers)
            {
                detail=ActivityDetail.Contact;
                return "Covering the enemy's last place";
            }
            if (!Holding && people[LeaderSlot].OutOfReach && !Contact) return "Contact, out of reach";
            if (Contact)
            {
                detail=ActivityDetail.Contact;
                return "In contact";
            }
            if (FlightState==DroneState.Launching) return "Launching";
            if (FlightState==DroneState.Recalling) return "Recalling";
            if (FlightState==DroneState.Diving) return "Diving";
            if (FlightState==DroneState.Refitting) return "Replacing drone";
            if (FlightState==DroneState.Scouting) return Holding ? "Scouting from one place" : "Scouting";
            if (Holding) return Purpose==MovePurpose.Board ? "Picking up a squad" : "Holding";
            if (Feedback==Skirmish.FieldEngineering.Interrupted) return Feedback;
            if (EmptyAmmo) return "Out of ammo";
            if (Supply!=null) return Supply.Why ?? Supply.Status;
            if (Reply==OrderReply.HeldUp) return "Held up";
            if (passengers!=0) return "Soldiers aboard, waiting for orders";
            detail=ActivityDetail.Idle;
            // Their work is over their heads. The tube stays down until something flies.
            return Stats.AirLauncher ? "Watching the sky" : details.Watch!=null ? Label("Watching ",details.Watch) : "Idle";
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
            Party = party;
            ReportedAt = -1;
        }
    }

    // Rectangles turned to a yaw, in the same convention as the models: x across,
    // z deep, the front at -z, rotated clockwise by the yaw seen from above.
    public static class Footprint
    {
        public static Vector2 ToLocal(Vector2 world,Vector2 center,float yaw)
        {
            var d = world-center;
            float c = BattleMath.Cos(yaw*Mathf.Deg2Rad), s = BattleMath.Sin(yaw*Mathf.Deg2Rad);
            return new Vector2(d.x*c-d.y*s,d.x*s+d.y*c);
        }

        public static Vector2 ToWorld(Vector2 local,Vector2 center,float yaw)
        {
            float c = BattleMath.Cos(yaw*Mathf.Deg2Rad), s = BattleMath.Sin(yaw*Mathf.Deg2Rad);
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
        // A helipad is lost at 1.
        internal float DeckDamage;
        // Each hit stays where it landed, in the site's own metres, until somebody has won it back and mended it.
        // On a camp it is only to be seen. It costs the camp nothing.
        internal readonly List<Structure.WallHit> Hits=new();
        internal int Struck; // The tick of the last one.
        internal void Strike(Vector3 at,float load,int tick)
        {
            var hit=new Structure.WallHit { Point=at };
            Structure.WallHit.Add(Hits,ref hit,load,tick);
            Struck=tick;
        }
        // Only real hits bring anything down. A captured site stands as it stood.
        internal bool Broken => DeckDamage>=1;
        internal const int CaptureSeconds=20;
        // Five seconds alone in it, and somebody has stopped the generator. Lamps, stove and radio go with it, and it
        // starts again as late on the way back.
        internal bool Powered => Runs(Capture);
        internal static bool Runs(float capture) => capture<5f/CaptureSeconds;
        internal float CaptureReach => CaptureReachOf(Type);
        // Its own people count for it a little further out.
        internal float GuardReach => CaptureReach+5;
        internal static float CaptureReachOf(Works type) => Mathf.Max(11,Blueprint.Of(type).Radius+4);
        public Structure Host;
        public int Ammo;
        public Works Type;
        public int Side = 1;
        public Vector2 Position;
        public float Yaw;
        internal bool MainYard;
        // Its own truck, when the next one is due after a loss, and whether one has come through since.
        internal Section Truck;
        internal int TruckDue;
        internal bool Opened;
        // A truck bound here was lost to armour or aircraft. Until then no truck follows it: see Stalked.
        internal int HuntedUntil;
        internal bool HasTruck => !MainYard && Type is Works.ForwardBase or Works.Depot or Works.Helipad;
        public bool Linked => Opened && Truck?.Supply?.Blocked!=true;
        public string Name;
        // Taken by the other side; how far a hostile capture has got; whether the
        // other side has seen it yet.
        public bool Lost;
        // Site indices stay valid for orders in transit and old reports.
        internal bool TakenDown;
        internal bool Gone => TakenDown || Host?.Collapsed==true;
        internal int ReportedTo, PendingReports;
        public bool Seen { get=>ReportedTo!=0; set=>ReportedTo=value ? 15 : 0; }
        internal bool Reporting => PendingReports!=0;
        internal bool SeenBy(int side) => !TakenDown && (Side==side || (ReportedTo & (1<<MatchRules.IndexOf(side)))!=0);
        internal bool ReportingTo(int side) => (PendingReports & (1<<MatchRules.IndexOf(side)))!=0;
        internal int Claimant;
        public float Capture;
        public Blueprint Plan => Blueprint.Of(Type);
        // The helipad keeps fuel, ammunition and truck traffic off the landing surface.
        internal Vector2 SupplyPoint => Plan.Pad ? Landing.Bay(Position,Yaw) : Position;
        internal Blueprint SupplyPlan => Plan.Pad ? Blueprint.PadBay : Plan;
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
