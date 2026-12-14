using UnityEngine;

namespace Siltline
{
    public enum Tech
    {
        Guards, AntiArmor, Mortars, Muster, Reserves,
        Carriers, AFV, IFV, Tanks, Motorization,
        Snipers, Drones, QuickLaunch, Signals, Survey,
        Engineers, Earthworks, Excavation, Workshops, Prefab,
        Logistics, Freight, Volunteers, Handling, Fleet,
        Triage, Recovery, Clinics, Ambulances, Replacements
    }
    internal enum StudyState { Ready, Learned, NeedsLab, Locked, Short }

    // Each track is in reading order. The parent, not a position in the grid,
    // determines which path a unit needs and what a commander saves for.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class ResearchNode
    {
        public const int PersonPoints=1, VehiclePoints=3, LabSeconds=60;
        internal const int ConstructionBonus=25, CareBonus=35, DispatchDiscount=20, MusterDiscount=15,
            ArmorDiscount=20, ExtraSlots=2, ExtraStores=20, ExtraRecruits=1, FleetDiscount=40,
            RadioBonus=60, DigBonus=35, PrefabBonus=40, ClinicBonus=4, MedicDiscount=30;
        public readonly Tech Id;
        public readonly Tech? Requires;
        public readonly string Branch, Name, Benefit;
        public readonly int Cost;
        public readonly Role Subject;
        public readonly Role? Unlock;

        ResearchNode(string branch,Tech id,string name,int cost,Tech? requires,Role subject,string benefit=null)
        {
            Branch=branch;
            Id=id;
            Name=name;
            Cost=cost;
            Requires=requires;
            Subject=subject;
            if (benefit==null) Unlock=subject;
            Benefit=benefit ?? (subject switch
            {
                Role.IFV => "Unlock Badger and Bradley",
                Role.AFV => "Unlock Swift and Marten",
                _ => "Unlock "+Profile.Roster[(int)subject].Name
            });
        }

        public static readonly ResearchNode[] Tree =
        {
            new("Infantry",Tech.Guards,"Heavy infantry",1,null,Role.Guard),
            new("Infantry",Tech.AntiArmor,"Anti-armor",2,Tech.Guards,Role.AntiArmor),
            new("Infantry",Tech.Mortars,"Mortars",3,Tech.AntiArmor,Role.Mortar),
            new("Infantry",Tech.Muster,"Rapid muster",2,Tech.Guards,Role.Line,$"−{MusterDiscount}% infantry wait"),
            new("Infantry",Tech.Reserves,"Reserves",3,Tech.Muster,Role.Line,$"+{ExtraSlots} unit slots"),

            new("Armor",Tech.Carriers,"Carriers",1,null,Role.Warden),
            new("Armor",Tech.AFV,"Relay vehicles",2,Tech.Carriers,Role.AFV),
            new("Armor",Tech.IFV,"Tracked IFVs",3,Tech.AFV,Role.IFV),
            new("Armor",Tech.Tanks,"Heavy armor",5,Tech.IFV,Role.Tank),
            new("Armor",Tech.Motorization,"Motorization",3,Tech.AFV,Role.Warden,$"−{ArmorDiscount}% armor wait"),

            new("Recon",Tech.Snipers,"Snipers",2,null,Role.Sniper),
            new("Recon",Tech.Drones,"Aerial scouting",3,Tech.Snipers,Role.Drone),
            new("Recon",Tech.QuickLaunch,"Quick launch",2,Tech.Drones,Role.Drone,"2× drone launch speed"),
            new("Recon",Tech.Signals,"Signals",2,Tech.Snipers,Role.Scout,$"+{RadioBonus} m outpost radio"),
            new("Recon",Tech.Survey,"Stock reports",2,Tech.Signals,Role.Scout,"2× outpost reports"),

            new("Engineering",Tech.Engineers,"Field engineering",2,null,Role.Specialist),
            new("Engineering",Tech.Earthworks,"Construction",3,Tech.Engineers,Role.Engineer,$"+{ConstructionBonus}% work rate"),
            new("Engineering",Tech.Excavation,"Excavation",2,Tech.Earthworks,Role.Mole,$"+{DigBonus}% trench speed"),
            new("Engineering",Tech.Workshops,"Workshops",2,Tech.Engineers,Role.Workshop),
            new("Engineering",Tech.Prefab,"Prefab kits",3,Tech.Workshops,Role.Engineer,$"+{PrefabBonus}% FOB & post work"),

            new("Logistics",Tech.Logistics,"Dispatch",3,null,Role.Hauler,$"−{DispatchDiscount}% unit wait"),
            new("Logistics",Tech.Freight,"Bulk freight",3,Tech.Logistics,Role.Hauler,$"+{ExtraStores} supplies per truck"),
            new("Logistics",Tech.Volunteers,"Volunteers",2,Tech.Freight,Role.Line,$"+{ExtraRecruits} person per truck"),
            new("Logistics",Tech.Handling,"Stock handling",2,Tech.Logistics,Role.Hauler,"2× resupply speed"),
            new("Logistics",Tech.Fleet,"Fleet contracts",2,Tech.Handling,Role.Hauler,$"−{FleetDiscount} convoy cost"),

            new("Medical",Tech.Triage,"Triage",1,null,Role.Medic,$"−{MedicDiscount}% medic wait"),
            new("Medical",Tech.Recovery,"Recovery",3,Tech.Triage,Role.Medic,$"+{CareBonus}% base care"),
            new("Medical",Tech.Clinics,"Outpatient care",2,Tech.Recovery,Role.Medic,$"+{ClinicBonus} m clinic reach"),
            new("Medical",Tech.Ambulances,"Ambulances",2,Tech.Triage,Role.Ambulance),
            new("Medical",Tech.Replacements,"Relief crews",3,Tech.Ambulances,Role.Medic,"Half replacement time")
        };

        static readonly ResearchNode[] byRole=new ResearchNode[Profile.Roster.Length];
        static ResearchNode()
        {
            foreach (var node in Tree)
                if (node.Unlock is Role role) byRole[(int)role]=node;
        }

        public static ResearchNode For(Tech tech) => Tree[(int)tech];
        public static ResearchNode RequiredFor(Role role) => byRole[(int)role];
    }

    public sealed partial class Force
    {
        public int ResearchPoints { get; internal set; }
        public int EarnedPoints { get; private set; }
        internal int LabTicks { get; private set; }
        public int LabSecondsLeft => ResearchNode.LabSeconds-LabTicks/Production.TicksPerSecond;
        ulong learned;
        public bool Learned(Tech tech) => (learned & (1UL<<(int)tech))!=0;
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
            while (ResearchNode.For(target).Requires is Tech parent && !Learned(parent)) target=parent;
            return target;
        }

        public bool CanRecruit(Role role) => ResearchNode.RequiredFor(role) is not ResearchNode study || Learned(study.Id);
        public int DeliveryStores => DeliverySchedule.Stores+(Learned(Tech.Freight) ? ResearchNode.ExtraStores : 0);
        int VolunteerBonus => Learned(Tech.Volunteers) ? ResearchNode.ExtraRecruits : 0;
        public int DeliveryRecruits => DeliverySchedule.Recruits+VolunteerBonus;
        public int NextRecruits => Inbound.Deliveries==0 ? DeliverySchedule.FirstRecruits+VolunteerBonus : DeliveryRecruits;
        internal float CareRate => Learned(Tech.Recovery) ? 1+ResearchNode.CareBonus/100f : 1;

        internal int CareReach(Site site) => site==Sites[0] ? 19 :
            site.Type==Siltline.Works.Clinic && Learned(Tech.Clinics) ? 16+ResearchNode.ClinicBonus : 16;

        internal float WorkRate(Works type)
        {
            int bonus=Learned(Tech.Earthworks) ? ResearchNode.ConstructionBonus : 0;
            if (type==Siltline.Works.Trench && Learned(Tech.Excavation)) bonus+=ResearchNode.DigBonus;
            if (type is Siltline.Works.ForwardBase or Siltline.Works.Outpost && Learned(Tech.Prefab)) bonus+=ResearchNode.PrefabBonus;
            return 1+bonus/100f;
        }

        public int DispatchSeconds(Role role)
        {
            int discount=Learned(Tech.Logistics) ? ResearchNode.DispatchDiscount : 0;
            if (Profile.Roster[(int)role].Human && Learned(Tech.Muster)) discount+=ResearchNode.MusterDiscount;
            if (Profile.Armored(role) && Learned(Tech.Motorization)) discount+=ResearchNode.ArmorDiscount;
            if (role==Role.Medic && Learned(Tech.Triage)) discount+=ResearchNode.MedicDiscount;
            return Mathf.RoundToInt(Skirmish.Duration(role)*(100-discount)/100f);
        }

        // The clock belongs to the company. Additional labs provide redundancy,
        // and losing the last lab pauses even a partially earned point.
        internal void AdvanceResearch()
        {
            if (!HasLab || ++LabTicks<ResearchNode.LabSeconds*Production.TicksPerSecond) return;
            LabTicks=0;
            Credit(1);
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
            if (Learned(item.Id)) return StudyState.Learned;
            if (item.Requires is Tech parent && !Learned(parent)) return StudyState.Locked;
            if (!HasLab) return StudyState.NeedsLab;
            return ResearchPoints<item.Cost ? StudyState.Short : StudyState.Ready;
        }

        public string StudyError(Tech tech)
        {
            if ((uint)tech>=ResearchNode.Tree.Length) return "Unknown research";
            var item=ResearchNode.For(tech);
            return Status(item) switch
            {
                StudyState.Learned => "Already researched",
                StudyState.Locked => "Research "+ResearchNode.For(NextStudy(tech)).Name+" first",
                StudyState.NeedsLab => OpenCountry ? "Retake the main FOB to resume research" : "Build or retake a research lab",
                StudyState.Short => $"Need {item.Cost-ResearchPoints} more RP",
                _ => null
            };
        }

        internal string Study(Tech tech)
        {
            string error=StudyError(tech);
            if (error!=null) return error;
            ResearchPoints-=ResearchNode.For(tech).Cost;
            learned|=1UL<<(int)tech;
            return null;
        }

        public string ResearchError(Role role) => CanRecruit(role) ? null :
            "Research "+ResearchNode.For(NextStudy(ResearchNode.RequiredFor(role).Id)).Name+" first";
    }

    public sealed partial class Skirmish
    {
        public string Research(Tech tech)
        {
            if (Winner!=0) return "Battle over";
            string error=Company.Study(tech);
            if (error==null) Headquarters.LogAt(Ticks,"Research complete / "+ResearchNode.For(tech).Name);
            return error;
        }
    }
}
