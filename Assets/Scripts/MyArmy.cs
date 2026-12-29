using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Habit=Siltline.Commander.Habit;

namespace Siltline
{
    internal sealed class MyArmy
    {
        // Order IDs distinguish the two gun kits and the command bus from a plain truck.
        [JsonObject(ItemRequired=Required.Always)]
        internal sealed class Plan
        {
            public int Version;
            public string Name;
            public Faction Faction;
            public int[] Orders;
            internal bool Valid => Version==1 && !string.IsNullOrWhiteSpace(Name) &&
                (uint)Faction<MatchRules.FactionCount && Orders!=null &&
                Orders.All(i=>(uint)i<Profile.Orders.Length && Profile.Orders[i].Serves(Faction));

            internal MyArmy Open(MatchRules rules,Vale land,ShortWar.Opening carry=null)
            {
                if (!Valid || Faction!=rules.AlderFaction || !Solo(rules)) return null;
                var army=new MyArmy(Faction,rules,land,carry) { Name=Name };
                foreach (int order in Orders) if (!army.Append(Profile.Orders[order])) return null;
                return army.CanStart ? army : null;
            }
        }

        internal static bool Solo(MatchRules rules) => !rules.Contest.Sandbox && rules.AiMask==(1<<rules.TeamCount)-2;
        readonly List<Profile> units=new();
        readonly Force shop;
        internal readonly (int supplies,int recruits) Budget;
        internal (int supplies,int recruits) LeftToSpend { get; private set; }
        internal IReadOnlyList<Profile> InYard => units;
        internal readonly int Returning;
        internal Faction Faction => shop.Faction;
        internal string Name;
        internal IEnumerable<Profile> Offers => Profile.Orders.Where(shop.Offers);
        internal MyArmy(Faction faction,MatchRules rules,Vale land=null,ShortWar.Opening carry=null,bool resupply=false)
        {
            shop=new Force(1,default,"HQ",0,faction);
            Name=MatchRules.FactionName(faction)+" army";
            Budget=(rules.Supplies,rules.OpeningRecruits);
            if (carry==null && !resupply)
            {
                // Price the player's actual opening once. Every opposing army gets that same purse.
                foreach (var role in Skirmish.Contest.OpeningYard(rules,land??Vale.Load(),rules.OpeningSquads(1)))
                {
                    var unit=Profile.Find(role);
                    Budget=(Budget.supplies+unit.CostFor(rules.AlderFaction),Budget.recruits+unit.PersonnelFor(rules.AlderFaction));
                }
            }
            else if (carry!=null)
            {
                units.AddRange(carry.Squads.Select(s=>s.Model));
                units.AddRange(carry.Ours.Select(v=>v.Model));
                Returning=units.Count;
            }
            LeftToSpend=Budget;
        }

        // A player with no capture squad must still be able to order one at once.
        internal bool CanStart => units.Exists(p=>p.CanCapture) ||
            LeftToSpend.supplies>=shop.UnitCost(Role.Line) && LeftToSpend.recruits>=shop.UnitPersonnel(Role.Line);

        bool Append(Profile unit)
        {
            if (unit==null || !shop.Offers(unit)) return false;
            var (cost,staff,_)=shop.RecruitOffer(unit);
            if (cost>LeftToSpend.supplies || staff>LeftToSpend.recruits) return false;
            LeftToSpend=(LeftToSpend.supplies-cost,LeftToSpend.recruits-staff);
            units.Add(unit);
            return true;
        }

        internal bool Add(Profile offer,Profile kit=null)
        {
            if (offer==null || kit!=null && kit!=offer && kit!=offer.OtherKit || !Append(kit??offer)) return false;
            if (CanStart) return true;
            Remove(units.Count-1);
            return false;
        }

        internal bool Remove(int index)
        {
            if (index<Returning || index>=units.Count) return false;
            var (cost,staff,_)=shop.RecruitOffer(units[index]);
            LeftToSpend=(LeftToSpend.supplies+cost,LeftToSpend.recruits+staff);
            units.RemoveAt(index);
            return true;
        }

        static readonly Habit[] styles={Habit.Haddad,Habit.Voss,Habit.Nadir,Habit.Vale};
        internal static MyArmy[] ReadyPresets(Faction faction,MatchRules rules,Vale land=null)
        {
            land??=Vale.Load();
            var setup=rules.WithFaction(1,faction);
            return Array.ConvertAll(styles,h=>EnemyYard(h,faction,setup,land));
        }

        internal static MyArmy EnemyYard(Habit habit,Faction faction,MatchRules rules,Vale land=null,bool resupply=false)
        {
            var army=new MyArmy(faction,rules,land,resupply:resupply);
            var line=Profile.Find(Role.Line);
            var guard=Profile.Find(Role.Guard);
            var truck=Profile.Find(Role.Hauler);
            var transport=Profile.Find(army.shop.LightTransport);
            var (name,orders)=habit switch
            {
                Habit.Voss=>("Armour",new[]{line,Profile.Find(Role.Tank),Profile.Find(Role.IFV),guard,truck,Profile.Find(Role.Engineer)}),
                Habit.Haddad=>("Flank",new[]{line,Profile.Find(Role.Scout),transport,Profile.LinePair,truck,Profile.Find(Role.IFV),Profile.Find(Role.AntiArmor)}),
                Habit.Nadir=>("Raid",new[]{Profile.Find(Role.Specialist),Profile.Find(Role.Scout),transport,Profile.GuardSingle,truck,Profile.Find(Role.Sniper)}),
                _=>("Dig in",new[]{guard,Profile.Find(Role.Mole),Profile.Find(Role.Engineer),Profile.LinePair,Profile.Find(Role.Mortar),Profile.Find(Role.AntiArmor),truck})
            };
            army.Name=name;
            foreach (var unit in orders) army.Add(unit);
            return army;
        }

        internal Plan Snapshot() => new() { Version=1,Faction=Faction,Name=string.IsNullOrWhiteSpace(Name) ? "My army" : Name.Trim(),
            Orders=units.Skip(Returning).Select(p=>p.OrderId).ToArray() };

        static string FileName(Faction faction) => SavedOptions.File($"MyArmy-{faction}.json");
        internal bool Save(string path=null)
        {
            path??=FileName(Faction);
            if (!CanStart || path==null) return false;
            try { VeteranRoster.Write(path,JsonConvert.SerializeObject(Snapshot())); return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
        }

        internal static MyArmy Load(MatchRules rules,Vale land=null,string path=null)
        {
            path??=FileName(rules.AlderFaction);
            if (!File.Exists(path)) return null;
            try { return JsonConvert.DeserializeObject<Plan>(File.ReadAllText(path))?.Open(rules,land); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
        }

        internal void Deploy(Skirmish game,Force f,Town held)
        {
            f.Supplies=LeftToSpend.supplies;
            f.Personnel=LeftToSpend.recruits;
            int block=0;
            for (int i=Returning;i<units.Count;i++)
            {
                var model=units[i];
                var post=model.Human && block<Town.FrontBlocks ? held?.BlockCenter(block++) : null;
                game.Muster(f,model,post);
            }
        }
    }
}
