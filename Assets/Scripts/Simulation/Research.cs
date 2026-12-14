using UnityEngine;

namespace Siltline
{
    public enum Tech { Snipers, Drones, Engineers, Earthworks, Logistics, Recovery }
    internal enum StudyState { Ready, Learned, NeedsLab, Locked, Short }

    // The field guide, tree, purchase checks and commander all use the same branches.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class ResearchNode
    {
        internal const int PersonPoints=1, VehiclePoints=3;
        internal const int ConstructionBonus=25, CareBonus=35, DispatchDiscount=20;
        public readonly Tech Id;
        public readonly Tech? Requires;
        public readonly string Name, Benefit;
        public readonly int Cost;
        public readonly Role? Unlock;

        ResearchNode(Tech id,string name,string benefit,int cost,Tech? requires=null,Role? unlock=null)
        {
            Id=id;
            Name=name;
            Benefit=benefit;
            Cost=cost;
            Requires=requires;
            Unlock=unlock;
        }

        public static readonly ResearchNode[] Tree =
        {
            new(Tech.Snipers,"Snipers","Unlock sniper pairs",2,unlock:Role.Sniper),
            new(Tech.Drones,"Aerial scouting","Unlock drone teams",3,Tech.Snipers,Role.Drone),
            new(Tech.Engineers,"Field engineering","Unlock specialists",2,unlock:Role.Specialist),
            new(Tech.Earthworks,"Construction",$"+{ConstructionBonus}% work rate",3,Tech.Engineers),
            new(Tech.Logistics,"Dispatch",$"{DispatchDiscount}% less wait",3),
            new(Tech.Recovery,"Recovery",$"+{CareBonus}% base care",3,Tech.Logistics)
        };
        public static ResearchNode For(Tech tech) => Tree[(int)tech];

        public static ResearchNode RequiredFor(Role role)
        {
            foreach (var study in Tree) if (study.Unlock==role) return study;
            return null;
        }
    }

    public sealed partial class Force
    {
        public int ResearchPoints { get; internal set; }
        public int EarnedPoints { get; private set; }
        int learned;
        public bool Learned(Tech tech) => (learned & (1<<(int)tech))!=0;
        public bool HasLab => Producer(Siltline.Works.Research)!=null;
        internal float WorkRate => Learned(Tech.Earthworks) ? 1+ResearchNode.ConstructionBonus/100f : 1;
        internal float CareRate => Learned(Tech.Recovery) ? 1+ResearchNode.CareBonus/100f : 1;

        public int DispatchSeconds(Role role)
        {
            int seconds=Skirmish.Duration(role);
            return Learned(Tech.Logistics) ? Mathf.RoundToInt(seconds*(100-ResearchNode.DispatchDiscount)/100f) : seconds;
        }

        internal void CreditLoss(Role role)
        {
            int award=Profile.Roster[(int)role].Human ? ResearchNode.PersonPoints : ResearchNode.VehiclePoints;
            EarnedPoints+=award;
            ResearchPoints+=award;
        }

        // A lab is needed to learn, never to keep using a completed skill.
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
                StudyState.Locked => "Research "+ResearchNode.For(item.Requires.Value).Name+" first",
                StudyState.NeedsLab => "Build or retake a research lab",
                StudyState.Short => $"Need {item.Cost-ResearchPoints} more RP",
                _ => null
            };
        }

        internal string Study(Tech tech)
        {
            string error=StudyError(tech);
            if (error!=null) return error;
            ResearchPoints-=ResearchNode.For(tech).Cost;
            learned|=1<<(int)tech;
            return null;
        }

        public string ResearchError(Role role)
        {
            var study=ResearchNode.RequiredFor(role);
            return study==null || Learned(study.Id) ? null : "Research "+study.Name+" first";
        }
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
