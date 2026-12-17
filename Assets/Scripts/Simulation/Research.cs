using System.Collections.Generic;
using UnityEngine;
using StructureType = Siltline.Works;

namespace Siltline
{
    public enum Tech
    {
        Guards, AntiArmor, Mortars, CrewTraining, Muster, Reserves, Standby, Conditioning, Pacing,
        Carriers, AFV, IFV, HeavyTransport, Tanks, Motorization, Interchange, MobileRelay, FieldStores,
        Snipers, Drones, QuickLaunch, Recall, Sweep, FlightCrews, Rangers, Patrol, Fieldcraft,
        Engineers, Earthworks, Excavation, PlantHire, Workshops, Prefab, ToolCarts, Apprentices, PublicWorks,
        Logistics, Freight, Volunteers, Pallets, Handling, Fleet, Cargo, Distribution, TruckReach,
        Triage, Recovery, Clinics, Convalescence, Ambulances, Replacements, Reception, FirstAid, Paramedics,
        Rest, ShelteredRest, Rotation, SteadyHands, Mentors, Cadre, ReliefTraining, LocalRecruiting, Drill,
        Signals, Survey, Ledgers, Couriers, Channels, Relay, BaseRadio, Briefings, RollCalls,
        Sandbags, Barriers, Shoring, Conversions, Shelters, HandTools, CrewTools, Surveyors, PowerTools,
        Scheduling, Staging, Warehouse, Contracts, Quarters, Annex, Ward, Transport, Dispensary,
        Reaper
    }
    internal enum StudyState { Ready, Learned, NeedsLab, Locked, Short, Studying, Busy, Unavailable }

    // The tree supplies prerequisites, costs, times and numeric bonuses to both
    // companies and the HUD. Display order is independent of the technology ID.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class ResearchNode
    {
        public const int PersonPoints=1, VehiclePoints=3, LabSeconds=75;
        public readonly Tech Id;
        public readonly Tech? Requires;
        public readonly string Branch, Name, Benefit;
        readonly string freeBenefit;
        internal string BenefitFor(Faction faction) => faction==Faction.FreeTowns ? freeBenefit : Benefit;
        public readonly int Cost, Seconds, Amount;
        public readonly Role Subject;
        public readonly Role? Unlock;

        ResearchNode(string branch,Tech id,string name,int cost,int seconds,Tech? requires,Role subject,
            string benefit=null,int amount=0)
        {
            Branch=branch;
            Id=id;
            Name=name;
            Cost=cost;
            Seconds=seconds;
            Requires=requires;
            Subject=subject;
            Amount=amount;
            if (benefit==null) Unlock=subject;
            Benefit=benefit==null ? "Unlock "+Profile.Roster[(int)subject].OrderName(Faction.Union) :
                amount==0 ? benefit : string.Format(benefit,amount);
            freeBenefit=Unlock.HasValue ? "Unlock "+Profile.Roster[(int)subject].OrderName(Faction.FreeTowns) :
                id==Tech.Fieldcraft ? $"+{amount} XP for survey crews" : Benefit;
        }

        public static readonly ResearchNode[] Tree =
        {
            new("Infantry",Tech.Guards,"Heavy infantry",1,35,null,Role.Guard),
            // With banked RP the two opening studies match Carriers in cost and time.
            new("Infantry",Tech.AntiArmor,"Anti-armor",2,40,Tech.Guards,Role.AntiArmor),
            new("Infantry",Tech.Mortars,"Mortars",4,95,Tech.AntiArmor,Role.Mortar),
            new("Infantry",Tech.CrewTraining,"Team drills",3,70,Tech.Mortars,Role.Guard,"+{0} XP for support teams",8),
            new("Infantry",Tech.Muster,"Rapid muster",3,65,Tech.Guards,Role.Line,"−{0}% infantry wait",15),
            new("Infantry",Tech.Reserves,"Reserves",4,90,Tech.Muster,Role.Line,"+{0} unit slots",2),
            new("Infantry",Tech.Standby,"Ready squads",3,75,Tech.Reserves,Role.Line,"−{0}s rifle squad wait",3),
            new("Infantry",Tech.Conditioning,"Conditioning",2,50,Tech.Guards,Role.Line,"−{0}% walking fatigue",15),
            new("Infantry",Tech.Pacing,"Endurance",3,80,Tech.Conditioning,Role.Line,"−{0}% running fatigue",15),

            new("Armor",Tech.Carriers,"Carriers",3,75,null,Role.Warden),
            new("Armor",Tech.AFV,"Relay vehicles",3,80,Tech.Carriers,Role.AFV),
            new("Armor",Tech.IFV,"Tracked IFVs",4,110,Tech.AFV,Role.IFV),
            new("Armor",Tech.HeavyTransport,"Heavy haul",4,130,Tech.IFV,Role.Hauler,"−{0}% utility costs",15),
            new("Armor",Tech.Tanks,"Heavy armor",7,180,Tech.HeavyTransport,Role.Tank),
            new("Armor",Tech.Motorization,"Motorization",4,90,Tech.Carriers,Role.Warden,"−{0}% armor wait",20),
            new("Armor",Tech.Interchange,"Shared parts",5,115,Tech.Motorization,Role.Tank,"−{0}% armor costs",12),
            new("Armor",Tech.MobileRelay,"Mobile relay",3,70,Tech.AFV,Role.AFV,"+{0} m vehicle relay",15),
            new("Armor",Tech.FieldStores,"Field stores",3,85,Tech.MobileRelay,Role.IFV,"+{0} m IFV resupply",6),

            new("Recon",Tech.Snipers,"Snipers",3,75,null,Role.Sniper),
            new("Recon",Tech.Drones,"Aerial scouting",4,90,Tech.Snipers,Role.Drone),
            new("Recon",Tech.QuickLaunch,"Quick launch",2,55,Tech.Drones,Role.Drone,"{0}× drone launch speed",2),
            new("Recon",Tech.Recall,"Quick recall",2,55,Tech.QuickLaunch,Role.Drone,"{0}× drone recall speed",2),
            new("Recon",Tech.Sweep,"Survey flights",4,105,Tech.Drones,Role.Drone,"{0}× drone reports",2),
            new("Recon",Tech.FlightCrews,"Flight crews",3,75,Tech.Sweep,Role.Drone,"−{0}% drone team wait",25),
            new("Recon",Tech.Reaper,Sortie.Name,6,150,Tech.Sweep,Role.Drone,
                $"{Sortie.Seconds}s · 1 strike · {Sortie.Price} supplies"),
            new("Recon",Tech.Rangers,"Field kits",2,55,Tech.Snipers,Role.Sniper,"−{0} marksmen supplies",10),
            new("Recon",Tech.Patrol,"Rapid muster",2,60,Tech.Rangers,Role.Sniper,"−{0}% marksmen wait",25),
            new("Recon",Tech.Fieldcraft,"Fieldcraft",3,85,Tech.Patrol,Role.Sniper,"+{0} XP for marksmen & drones",8),

            new("Engineering",Tech.Engineers,"Field engineering",3,65,null,Role.Engineer,"+{0}% engineer defence work",35),
            new("Engineering",Tech.Earthworks,"Construction",4,90,Tech.Engineers,Role.Engineer,"+{0}% work rate",25),
            new("Engineering",Tech.Excavation,"Excavation",3,70,Tech.Earthworks,Role.Mole,"+{0}% trench speed",35),
            new("Engineering",Tech.PlantHire,"Plant hire",3,65,Tech.Excavation,Role.Mole,"−{0}% excavator wait",30),
            new("Engineering",Tech.Workshops,"Workshops",3,75,Tech.Engineers,Role.Workshop),
            new("Engineering",Tech.Prefab,"Prefab kits",4,90,Tech.Workshops,Role.Engineer,"+{0}% FOB & post work",40),
            new("Engineering",Tech.ToolCarts,"Tool carts",3,75,Tech.Prefab,Role.Workshop,"+{0} m workshop reach",6),
            new("Engineering",Tech.Apprentices,"Apprentices",2,55,Tech.Engineers,Role.Engineer,"+{0} XP for builders",8),
            new("Engineering",Tech.PublicWorks,"Public works",3,70,Tech.Apprentices,Role.Engineer,"+{0}% service builds",30),

            new("Logistics",Tech.Logistics,"Dispatch",3,65,null,Role.Hauler,"−{0}% unit wait",20),
            new("Logistics",Tech.Freight,"Bulk freight",4,85,Tech.Logistics,Role.Hauler,"+{0} supplies per truck",20),
            new("Logistics",Tech.Volunteers,"Volunteers",5,130,Tech.Freight,Role.Line,"+{0} person per truck",1),
            new("Logistics",Tech.Pallets,"Extra pallets",3,75,Tech.Volunteers,Role.Hauler,"+{0} stores per truck",90),
            new("Logistics",Tech.Handling,"Stock handling",3,70,Tech.Logistics,Role.Hauler,"{0}× resupply speed",2),
            new("Logistics",Tech.Fleet,"Fleet contracts",4,90,Tech.Handling,Role.Hauler,"−{0} convoy cost",40),
            new("Logistics",Tech.Cargo,"Road freight",3,75,Tech.Fleet,Role.Hauler,"+{0} road truck load",30),
            new("Logistics",Tech.Distribution,"Distribution",3,65,Tech.Logistics,Role.Hauler,"+{0} m site resupply",5),
            new("Logistics",Tech.TruckReach,"Field delivery",3,70,Tech.Distribution,Role.Hauler,"+{0} m truck resupply",5),

            new("Medical",Tech.Triage,"Triage",2,45,null,Role.Medic,"−{0}% medic wait",30),
            new("Medical",Tech.Recovery,"Recovery",3,75,Tech.Triage,Role.Medic,"+{0}% base care",35),
            new("Medical",Tech.Clinics,"Outpatient care",3,75,Tech.Recovery,Role.Medic,"+{0} m clinic reach",4),
            new("Medical",Tech.Convalescence,"Convalescence",3,70,Tech.Clinics,Role.Medic,"−{0} pts fatigue after care",10),
            new("Medical",Tech.Ambulances,"Ambulances",3,75,Tech.Triage,Role.Ambulance),
            new("Medical",Tech.Replacements,"Relief crews",4,85,Tech.Ambulances,Role.Medic,"Half replacement time"),
            new("Medical",Tech.Reception,"Reception",2,55,Tech.Replacements,Role.Line,"+{0} m replacement reach",5),
            new("Medical",Tech.FirstAid,"First aid",2,55,Tech.Triage,Role.Line,"+{0}% buddy aid",25),
            new("Medical",Tech.Paramedics,"Paramedics",3,65,Tech.FirstAid,Role.Medic,"+{0}% medic aid",25),

            new("Personnel",Tech.Rest,"Rest rotations",2,55,null,Role.Line,"+{0}% fatigue recovery",25),
            new("Personnel",Tech.ShelteredRest,"Rest quarters",2,60,Tech.Rest,Role.Line,"+{0}% rest in shelter",25),
            new("Personnel",Tech.Rotation,"Shift change",3,75,Tech.ShelteredRest,Role.Line,"Resume at {0}% fatigue",60),
            new("Personnel",Tech.SteadyHands,"Resilience",4,90,Tech.Rotation,Role.Medic,"+{0}% stress relief at rest",10),
            new("Personnel",Tech.Mentors,"Mentors",2,60,Tech.Rest,Role.Medic,"+{0} XP per assist",8),
            new("Personnel",Tech.Cadre,"Reserve cadre",3,80,Tech.Mentors,Role.Line,"−{0}% replacement cost",20),
            new("Personnel",Tech.ReliefTraining,"Induction",4,90,Tech.Cadre,Role.Line,"Replacements start at {0} XP",12),
            new("Personnel",Tech.LocalRecruiting,"Local recruiting",3,70,Tech.Rest,Role.Line,"−{0} rifle squad supplies",10),
            new("Personnel",Tech.Drill,"Basic training",3,80,Tech.LocalRecruiting,Role.Line,"+{0} XP for rifle squads",8),

            new("Signals",Tech.Signals,"Signals",2,50,null,Role.AFV,"+{0} m outpost radio",60),
            new("Signals",Tech.Survey,"Stock reports",2,55,Tech.Signals,Role.AFV,"{0}× outpost reports",2),
            new("Signals",Tech.Ledgers,"Inventory",2,60,Tech.Survey,Role.Hauler,"{0}× FOB & depot reports",2),
            new("Signals",Tech.Couriers,"Priority traffic",3,70,Tech.Ledgers,Role.AFV,"Half stock report delay"),
            new("Signals",Tech.Channels,"Radio operators",3,80,Tech.Signals,Role.AFV,"−{0}% radio delay",15),
            new("Signals",Tech.Relay,"Relay masts",3,70,Tech.Channels,Role.AFV,"+{0} m station range",20),
            new("Signals",Tech.BaseRadio,"FOB network",3,80,Tech.Relay,Role.AFV,"+{0} m base radio",15),
            new("Signals",Tech.Briefings,"Briefings",2,50,Tech.Signals,Role.Line,"−{0}% local order lag",30),
            new("Signals",Tech.RollCalls,"Roll calls",3,70,Tech.Briefings,Role.Line,"−{0}% squad report lag",30),

            new("Fieldworks",Tech.Sandbags,"Bagging crews",1,35,null,Role.Engineer,"+{0}% wall work",30),
            new("Fieldworks",Tech.Barriers,"Barrier kits",2,55,Tech.Sandbags,Role.Engineer,"+{0}% obstacle work",35),
            new("Fieldworks",Tech.Shoring,"Shoring",3,70,Tech.Barriers,Role.Engineer,"+{0}% fortifying",40),
            new("Fieldworks",Tech.Conversions,"Refitting",3,75,Tech.Shoring,Role.Engineer,"+{0}% conversions",35),
            new("Fieldworks",Tech.Shelters,"Shelter frames",2,60,Tech.Sandbags,Role.Engineer,"+{0}% bunkhouse work",30),
            new("Fieldworks",Tech.HandTools,"Hand tools",3,70,Tech.Shelters,Role.Line,"+{0}% digging by hand",25),
            new("Fieldworks",Tech.CrewTools,"Reserve tools",3,80,Tech.HandTools,Role.Line,"+{0}% untrained builders",20),
            new("Fieldworks",Tech.Surveyors,"Site survey",2,55,Tech.Sandbags,Role.Mole,"+{0}% site leveling",35),
            new("Fieldworks",Tech.PowerTools,"Power tools",4,90,Tech.Surveyors,Role.Workshop,"+{0} pts workshop bonus",15),

            new("Bases",Tech.Scheduling,"Scheduling",2,60,null,Role.Engineer,"+{0} order per FOB",1),
            new("Bases",Tech.Staging,"Convoy staging",3,75,Tech.Scheduling,Role.Hauler,"−{0}s convoy wait",10),
            new("Bases",Tech.Warehouse,"Warehouses",3,70,Tech.Staging,Role.Hauler,"+{0} main stock limit",600),
            new("Bases",Tech.Contracts,"Freight rebates",4,95,Tech.Warehouse,Role.Hauler,"+{0}% FOB road income",25),
            new("Bases",Tech.Quarters,"Extra bunks",3,80,Tech.Scheduling,Role.Line,"+{0} slot per bunkhouse",1),
            new("Bases",Tech.Annex,"Base annex",4,90,Tech.Quarters,Role.Engineer,"+{0} slot per forward FOB",1),
            new("Bases",Tech.Ward,"Field wards",3,75,Tech.Annex,Role.Medic,"+{0} m FOB & post care",4),
            new("Bases",Tech.Transport,"Ambulance bays",2,60,Tech.Scheduling,Role.Ambulance,"+{0} m ambulance reach",5),
            new("Bases",Tech.Dispensary,"Aid stations",3,80,Tech.Transport,Role.Medic,"+{0}% outpost care",25)
        };

        static readonly ResearchNode[] byRole=new ResearchNode[Profile.Roster.Length], byId=new ResearchNode[Tree.Length];
        static ResearchNode()
        {
            foreach (var node in Tree)
            {
                byId[(int)node.Id]=node;
                if (node.Unlock is Role role) byRole[(int)role]=node;
            }
        }

        public static ResearchNode For(Tech tech) => byId[(int)tech];
        public static ResearchNode RequiredFor(Role role) => byRole[(int)role];
    }

    public sealed partial class Force
    {
        public int ResearchPoints { get; internal set; }
        public int EarnedPoints { get; private set; }
        public int CompletedStudies { get; private set; }
        internal readonly ResearchNode[] StudyOptions;
        internal bool Offers(Tech tech)
        {
            if ((uint)tech>=ResearchNode.Tree.Length) return false;
            if (!FreeTowns) return true;
            if (ResearchNode.For(tech).Unlock is Role role) return Offers(role);
            // The pickup uses Shared parts and the command bus uses Mobile relay.
            return tech is not (Tech.Reaper or Tech.Rangers or Tech.Patrol or Tech.FieldStores or
                Tech.ToolCarts or Tech.PowerTools or Tech.Transport);
        }

        internal Tech? Prerequisite(ResearchNode study)
        {
            if (!FreeTowns) return study.Requires;
            // Keep useful upgrades on the nearest available step of their branch.
            if (study.Id==Tech.Fieldcraft) return Tech.Drones;
            var parent=study.Requires;
            while (parent is Tech tech && !Offers(tech)) parent=ResearchNode.For(tech).Requires;
            return parent;
        }

        internal bool ResearchComplete => CompletedStudies==StudyOptions.Length;
        public int SpentPoints => EarnedPoints-ResearchPoints;
        internal int LabTicks { get; private set; }
        public int LabSecondsLeft => ResearchNode.LabSeconds-LabTicks/Production.TicksPerSecond;
        public ResearchNode ActiveStudy { get; private set; }
        internal int StudyTicket { get; private set; }
        // Save the actual choices separately from the steps they require.
        // Removing a goal leaves shared prerequisites in place for other goals.
        readonly List<ResearchNode> goals=new(), studies=new();
        internal IReadOnlyList<ResearchNode> ResearchGoals => goals;
        public IReadOnlyList<ResearchNode> PlannedStudies => studies;
        public bool AutoResearch { get; private set; }
        public bool StudyQueuePaused { get; private set; }
        ResearchNode automatic;
        public ResearchNode NextProject => studies.Count>0 ? studies[0] : automatic;
        internal int StudyTicksLeft { get; private set; }
        public int StudySecondsLeft => (StudyTicksLeft+Production.TicksPerSecond-1)/Production.TicksPerSecond;
        public float StudyProgress => ActiveStudy==null ? 0 :
            1-(float)StudyTicksLeft/(ActiveStudy.Seconds*Production.TicksPerSecond);
        readonly bool[] learned=new bool[ResearchNode.Tree.Length];
        public bool Learned(Tech tech) => learned[(int)tech];
        internal int Bonus(Tech tech) => Learned(tech) ? ResearchNode.For(tech).Amount : 0;

        public bool HasLab
        {
            get
            {
                if (OpenCountry) return !Sites[0].Lost;
                foreach (var site in Sites)
                    if (site.Type==Siltline.Works.Research && !site.Lost) return true;
                return false;
            }
        }

        public Tech NextStudy(Tech target)
        {
            while (Prerequisite(ResearchNode.For(target)) is Tech parent && !Learned(parent)) target=parent;
            return target;
        }

        internal int StudyIndex(ResearchNode item) => studies.IndexOf(item);

        // Cost of the new steps only. Previously queued steps keep their slots.
        internal int AdditionalCost(ResearchNode item)
        {
            int cost=0;
            while (item!=ActiveStudy && !Learned(item.Id) && !studies.Contains(item))
            {
                cost+=item.Cost;
                if (Prerequisite(item) is not Tech parent) break;
                item=ResearchNode.For(parent);
            }
            return cost;
        }

        // Estimate the full wait from now, including any earlier choices and
        // the points earned during them. Do not count a shared step twice.
        internal (int Cost,int Work,int Elapsed) StudyPlan(Tech target)
        {
            if (!Offers(target) || Learned(target)) return default;
            int cost=0,work=StudySecondsLeft,elapsed=work;
            if (ActiveStudy?.Id==target) return (cost,work,elapsed);
            void Add(ResearchNode item)
            {
                cost+=item.Cost;
                work+=item.Seconds;
                int funded=(cost-ResearchPoints)*ResearchNode.LabSeconds-LabTicks/Production.TicksPerSecond;
                elapsed=Mathf.Max(elapsed,funded)+item.Seconds;
            }
            foreach (var step in studies)
            {
                Add(step);
                if (step.Id==target) return (cost,work,elapsed);
            }
            void Follow(ResearchNode node)
            {
                if (node==ActiveStudy || Learned(node.Id) || studies.Contains(node)) return;
                if (Prerequisite(node) is Tech parent) Follow(ResearchNode.For(parent));
                Add(node);
            }
            Follow(ResearchNode.For(target));
            return (cost,work,elapsed);
        }

        public bool CanRecruit(Role role) => Offers(role) &&
            (ResearchNode.RequiredFor(role) is not ResearchNode study || Learned(study.Id));
        public int DeliveryStores => DeliverySchedule.Stores+Bonus(Tech.Freight);
        public int DeliveryRecruits => DeliverySchedule.Recruits+Bonus(Tech.Volunteers);
        public int NextRecruits => VolunteersDue+(NextAid?.Recruits ?? 0)+(Inbound.Deliveries==0
            ? DeliverySchedule.FirstRecruits+Bonus(Tech.Volunteers) : DeliveryRecruits);
        public int QueueLimit => Production.QueueLimit+Bonus(Tech.Scheduling);
        public int ConvoySeconds => Production.ConvoySeconds-Bonus(Tech.Staging);
        internal int ResupplyReach => 20+Bonus(Tech.Distribution);
        internal int TruckReach => 15+Bonus(Tech.TruckReach);
        internal int IfvReach => 15+Bonus(Tech.FieldStores);
        internal int RoadLoad => Skirmish.Load+Bonus(Tech.Cargo);
        internal int WorkshopPercent => 35+Bonus(Tech.PowerTools);
        internal float WorkshopRate => 1+WorkshopPercent/100f;
        internal float CareRate => 1+Bonus(Tech.Recovery)/100f;

        internal int MedbayReach => 16+Bonus(Tech.Clinics);
        internal int CareReach(Site site) => site.Type==Siltline.Works.Clinic ? MedbayReach :
            (site==Sites[0] ? 19 : 16)+Bonus(Tech.Ward);

        internal int RelayReach => 65+Bonus(Tech.Relay);

        internal int RadioReach(Site site)
        {
            if (site.Type==Siltline.Works.Relay) return RelayReach;
            if (site.Type!=Siltline.Works.ForwardBase) return 0;
            if (site==Sites[0]) return 40+Bonus(Tech.BaseRadio);
            return site.Run?.Linked==true ? 52+Bonus(Tech.BaseRadio) : 0;
        }

        internal float WorkRate(Works type,Role role=Role.Engineer,bool conversion=false)
        {
            int bonus=Bonus(Tech.Earthworks);
            if (role==Role.Engineer && Blueprint.Of(type).Defence) bonus+=Bonus(Tech.Engineers);
            bonus+=type switch
            {
                StructureType.Trench => Bonus(Tech.Excavation)+(role==Role.Mole ? 0 : Bonus(Tech.HandTools)),
                StructureType.ForwardBase or StructureType.Outpost => Bonus(Tech.Prefab),
                StructureType.Clinic or StructureType.Depot or StructureType.Bunkhouse or StructureType.Relay => Bonus(Tech.PublicWorks),
                StructureType.Sandbags => Bonus(Tech.Sandbags),
                StructureType.Wire or StructureType.TankTraps => Bonus(Tech.Barriers),
                StructureType.Fortify => Bonus(Tech.Shoring),
                _ => 0
            };
            if (type is StructureType.Bunker or StructureType.MGNest || (conversion && type==StructureType.Bunkhouse))
                bonus+=Bonus(Tech.Shelters);
            if (conversion) bonus+=Bonus(Tech.Conversions)+(FreeTowns ? 25 : 0);
            if (role==Role.Mole && type!=StructureType.Trench) bonus+=Bonus(Tech.Surveyors);
            if (role is not (Role.Engineer or Role.Specialist or Role.Mole)) bonus+=Bonus(Tech.CrewTools);
            return 1+bonus/100f;
        }

        public int UnitCost(Role role)
        {
            int cost=Profile.Roster[(int)role].Cost;
            if (role==Role.Line) return cost-Bonus(Tech.LocalRecruiting);
            if (role==Role.Sniper) return cost-Bonus(Tech.Rangers);
            if (Profile.Roster[(int)role].Human) return cost;
            int discount=Bonus(Profile.Armored(role) ? Tech.Interchange : Tech.HeavyTransport);
            return Mathf.RoundToInt(cost*(100-discount)/100f);
        }

        internal int RecruitExperience(Role role) => role switch
        {
            Role.Line => Bonus(Tech.Drill),
            Role.Guard or Role.AntiArmor or Role.Mortar => Bonus(Tech.CrewTraining),
            Role.Engineer or Role.Specialist => Bonus(Tech.Apprentices),
            Role.Drone or Role.Sniper => Bonus(Tech.Fieldcraft),
            _ => 0
        };

        public int DispatchSeconds(Role role)
        {
            int discount=Bonus(Tech.Logistics);
            if (Profile.Roster[(int)role].Human) discount+=Bonus(Tech.Muster);
            if (Profile.Armored(role)) discount+=Bonus(Tech.Motorization);
            discount+=role switch
            {
                Role.Medic => Bonus(Tech.Triage),
                Role.Sniper => Bonus(Tech.Patrol),
                Role.Drone => Bonus(Tech.FlightCrews),
                Role.Mole => Bonus(Tech.PlantHire),
                _ => 0
            };
            int seconds=Mathf.RoundToInt(Skirmish.Duration(role)*(100-discount)/100f);
            return role==Role.Line ? seconds-Bonus(Tech.Standby) : seconds;
        }

        // One lab clock and one project per company. A captured lab stops
        // both clocks until a lab is held again, including partial seconds.
        internal ResearchNode AdvanceResearch()
        {
            if (!HasLab) return null;
            if (++LabTicks==ResearchNode.LabSeconds*Production.TicksPerSecond)
            {
                LabTicks=0;
                Credit(1);
            }
            if (ActiveStudy==null)
            {
                if (NextProject!=null) StartNextStudy();
                return null;
            }
            if (--StudyTicksLeft>0) return null;
            var finished=ActiveStudy;
            learned[(int)finished.Id]=true;
            ++CompletedStudies;
            ClearActiveStudy();
            StartNextStudy();
            return finished;
        }

        internal void CreditLoss(Role role) =>
            Credit(Profile.Roster[(int)role].Human ? ResearchNode.PersonPoints : ResearchNode.VehiclePoints);

        void Credit(int award)
        {
            EarnedPoints+=award;
            ResearchPoints+=award;
        }

        internal StudyState Status(ResearchNode item)
        {
            if (!Offers(item.Id)) return StudyState.Unavailable;
            if (Learned(item.Id)) return StudyState.Learned;
            if (item==ActiveStudy) return StudyState.Studying;
            if (Prerequisite(item) is Tech parent && !Learned(parent)) return StudyState.Locked;
            if (!HasLab) return StudyState.NeedsLab;
            if (ActiveStudy!=null) return StudyState.Busy;
            return ResearchPoints<item.Cost ? StudyState.Short : StudyState.Ready;
        }

        public string StudyError(Tech tech)
        {
            if ((uint)tech>=ResearchNode.Tree.Length) return "Unknown research";
            var item=ResearchNode.For(tech);
            return Status(item) switch
            {
                StudyState.Unavailable => "Research unavailable for this faction",
                StudyState.Learned => "Already researched",
                StudyState.Studying => HasLab ? "Already in progress" : "Research paused",
                StudyState.Busy => "Finish or cancel "+ActiveStudy.Name+" first",
                StudyState.Locked => "Research "+ResearchNode.For(NextStudy(tech)).Name+" first",
                StudyState.NeedsLab => OpenCountry ? "Retake the main FOB to resume research" : "Build or retake a research lab",
                StudyState.Short => $"Need {item.Cost-ResearchPoints} more RP",
                _ when NextProject!=null => "Research queue in use",
                _ => null
            };
        }

        internal string Study(Tech tech)
        {
            string error=StudyError(tech);
            if (error!=null) return error;
            StartStudy(ResearchNode.For(tech));
            return null;
        }

        void StartStudy(ResearchNode item)
        {
            ActiveStudy=item;
            StudyTicket=++LastTicket;
            ResearchPoints-=ActiveStudy.Cost;
            StudyTicksLeft=ActiveStudy.Seconds*Production.TicksPerSecond;
        }

        void ClearActiveStudy()
        {
            ActiveStudy=null;
            StudyTicket=StudyTicksLeft=0;
        }

        // The catalogue breaks equal cost and duration ties. Pick only once
        // while waiting for points, rather than rescanning on every tick.
        ResearchNode AutoChoice()
        {
            ResearchNode best=null;
            foreach (var item in StudyOptions)
            {
                if (Learned(item.Id) || Prerequisite(item) is Tech parent && !Learned(parent)) continue;
                if (best==null || item.Cost<best.Cost || item.Cost==best.Cost && item.Seconds<best.Seconds)
                    best=item;
            }
            return best;
        }

        void StartNextStudy()
        {
            if (ActiveStudy!=null || StudyQueuePaused) return;
            if (studies.Count==0 && AutoResearch)
            {
                automatic??=AutoChoice();
                if (automatic==null) AutoResearch=false;
            }
            var item=NextProject;
            if (item==null || item.Cost>ResearchPoints || !HasLab) return;
            if (studies.Count!=0)
            {
                studies.RemoveAt(0);
                goals.Remove(item);
            }
            automatic=null;
            StartStudy(item);
        }

        void AppendPath(ResearchNode item)
        {
            if (item==ActiveStudy || Learned(item.Id) || studies.Contains(item)) return;
            if (Prerequisite(item) is Tech parent) AppendPath(ResearchNode.For(parent));
            studies.Add(item);
        }

        internal string PlanStudy(Tech tech)
        {
            if (!Offers(tech)) return StudyError(tech);
            var item=ResearchNode.For(tech);
            if (Learned(tech) || item==ActiveStudy) return StudyError(tech);
            if (studies.Contains(item)) return "Already queued";
            goals.Add(item);
            AppendPath(item);
            automatic=null;
            StartNextStudy();
            return null;
        }

        bool Needs(ResearchNode goal,Tech step)
        {
            while (goal.Id!=step)
            {
                if (Prerequisite(goal) is not Tech parent) return false;
                goal=ResearchNode.For(parent);
            }
            return true;
        }

        internal bool CanPrioritize(ResearchNode item)
        {
            int index=StudyIndex(item);
            for (int i=0;i<index;i++)
                if (!Needs(item,studies[i].Id)) return true;
            return false;
        }

        void RebuildStudies()
        {
            studies.Clear();
            foreach (var goal in goals) AppendPath(goal);
        }

        internal string PrioritizeStudy(Tech tech)
        {
            if ((uint)tech>=ResearchNode.Tree.Length) return "Unknown research";
            var item=ResearchNode.For(tech);
            if (StudyIndex(item)<0) return "Study is no longer queued";
            if (!CanPrioritize(item)) return "Already first after prerequisites";
            // Choosing a prerequisite explicitly keeps it even if the player
            // later removes the original goal. Shared steps still run once.
            goals.Remove(item);
            goals.Insert(0,item);
            RebuildStudies();
            StartNextStudy();
            return null;
        }

        internal void RemoveStudy(Tech tech)
        {
            var head=NextProject;
            for (int i=goals.Count-1;i>=0;i--)
                if (Needs(goals[i],tech)) goals.RemoveAt(i);
            RebuildStudies();
            // Removing the front of an idle queue must not spend its savings.
            if (ActiveStudy==null && head!=NextProject)
            {
                AutoResearch=false;
                StudyQueuePaused=studies.Count>0;
            }
        }

        internal void ClearStudies()
        {
            goals.Clear();
            studies.Clear();
            automatic=null;
            StudyQueuePaused=AutoResearch=false;
        }

        internal void SetAutoResearch(bool enabled)
        {
            AutoResearch=enabled;
            automatic=null;
            if (enabled) StartNextStudy();
        }

        internal void ResumeStudies()
        {
            StudyQueuePaused=false;
            StartNextStudy();
        }

        internal void CancelStudy()
        {
            RemoveStudy(ActiveStudy.Id);
            SetAutoResearch(false);
            StudyQueuePaused=studies.Count>0;
            ResearchPoints+=ActiveStudy.Cost;
            ClearActiveStudy();
        }

        public string ResearchError(Role role) => !Offers(role) ? "Unit unavailable for this faction" : CanRecruit(role) ? null :
            "Research "+ResearchNode.For(NextStudy(ResearchNode.RequiredFor(role).Id)).Name+" first";
    }

    public sealed partial class Skirmish
    {
        public string Research(Tech tech)
        {
            if (Winner!=0) return "Battle over";
            return Company.Study(tech);
        }

        public string PlanResearch(Tech tech,int side=1) => Winner!=0 ? "Battle over" : Of(side).PlanStudy(tech);

        public string PrioritizeStudy(Tech tech,int side=1) =>
            Winner!=0 ? "Battle over" : Of(side).PrioritizeStudy(tech);

        public string RemoveStudy(Tech tech,int side=1)
        {
            if (Winner!=0) return "Battle over";
            if ((uint)tech>=ResearchNode.Tree.Length || Of(side).StudyIndex(ResearchNode.For(tech))<0)
                return "Study is no longer queued";
            Of(side).RemoveStudy(tech);
            return null;
        }

        public string ClearStudies(int side=1)
        {
            if (Winner!=0) return "Battle over";
            Of(side).ClearStudies();
            return null;
        }

        public string SetAutoResearch(bool enabled,int side=1)
        {
            if (Winner!=0) return "Battle over";
            if (enabled && Of(side).ResearchComplete) return "All research completed";
            Of(side).SetAutoResearch(enabled);
            return null;
        }

        public string ResumeStudies(int side=1)
        {
            if (Winner!=0) return "Battle over";
            if (!Of(side).StudyQueuePaused) return "Queue is not paused";
            Of(side).ResumeStudies();
            return null;
        }

        public string CancelResearch(int side=1)
        {
            if (Winner!=0) return "Battle over";
            var active=Of(side).ActiveStudy;
            if (active==null) return "No research in progress";
            Of(side).CancelStudy();
            Desk(side).LogAt(Ticks,$"{active.Name} cancelled / {active.Cost} RP returned");
            return null;
        }
    }
}
