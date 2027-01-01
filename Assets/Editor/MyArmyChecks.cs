using System;
using System.IO;
using System.Linq;
using static Siltline.CheckStage;
using Habit=Siltline.Commander.Habit;

namespace Siltline.Editor
{
    internal static class MyArmyChecks
    {
        static (int,int) Worth(Skirmish game,Force f)
        {
            int supplies=(int)f.Supplies,people=f.Personnel;
            foreach (var team in game.Teams(f.Side))
            {
                supplies+=team.Stats.CostFor(team.Equipment);
                people+=team.Stats.PersonnelFor(team.Equipment);
            }
            return (supplies,people);
        }

        static void Check(Skirmish game,Force f,MyArmy yard)
        {
            Require(game.Teams(f.Side).Select(t=>t.Stats).SequenceEqual(yard.InYard) &&
                game.Teams(f.Side).All(t=>t.Equipment==f.Faction && f.Offers(t.Stats)) &&
                Worth(game,f)==yard.Budget && (f.Supplies,f.Personnel)==yard.LeftToSpend,
                $"{f.Faction} {yard.Name}: units, issue or change");
        }

        // In an ordinary battle each commander opens with his own support, worth no more than the standard pieces.
        static void Openings(Vale land)
        {
            foreach (Difficulty level in Enum.GetValues(typeof(Difficulty)))
            {
                var rules=new MatchRules(BattleMode.TownControl,rival:level);
                var seen=new System.Collections.Generic.Dictionary<Habit,string>();
                var standard=Skirmish.Contest.OpeningYard(rules,land,-1,0).Select(Profile.Find).ToArray();
                for (int seed=0;seen.Count<4;seed++)
                {
                    var game=new Skirmish(land,rules,seed);
                    var style=game.Resident.Style;
                    if (seen.ContainsKey(style)) continue;
                    var units=game.Sections(-1).Where(t=>!t.Stats.Attached).Select(t=>t.Stats).ToArray();
                    seen.Add(style,string.Join(",",units.Select(u=>u.OrderId)));
                    int Price(Profile unit) => game.Rival.RecruitOffer(unit).cost;
                    int extra=units.Where(u=>u!=Profile.Find(Role.Line)).Sum(Price);
                    int pieces=standard.Sum(Price);
                    Require(units.Count(u=>u==Profile.Find(Role.Line))==rules.OpeningSquads(-1) && units.Contains(Profile.Find(Role.Hauler)) &&
                        extra<=pieces && game.Rival.Personnel>=0 && game.Rival.Supplies==rules.Supplies+pieces-extra,
                        $"{level} {style} opened with {string.Join(",",units.Select(u=>u.OrderName(game.Rival.Faction)))} for {extra} of {pieces}");
                }
                Require(level==Difficulty.Easy || seen.Values.Distinct().Count()==4,$"{level}: two commanders open alike");
            }
        }

        internal static string Run()
        {
            Require(LanLink.CleanName("José Müller Ян")=="Jose Muller --","An accented name lost its letters");
            var land=Vale.Load(District.Foundry);
            Openings(Vale.Load(District.RedSalt));
            var rules=new MatchRules(BattleMode.TownControl);
            var line=Profile.Find(Role.Line);
            var truck=Profile.Find(Role.Hauler);
            var habits=new[]{Habit.Haddad,Habit.Voss,Habit.Nadir,Habit.Vale};
            foreach (Faction nation in Enum.GetValues(typeof(Faction)))
            {
                var setup=rules.With(alderFaction:nation);
                var standard=new Skirmish(land,setup,17);
                var presets=MyArmy.ReadyPresets(nation,rules,land);
                Require(presets.Select(a=>a.Name).SequenceEqual(new[]{"Flank","Armour","Raid","Dig in"}),"missing preset");
                for (int i=0;i<presets.Length;i++)
                {
                    var yard=presets[i];
                    Require(yard.CanStart && yard.Budget==Worth(standard,standard.Company) && yard.InYard.Any(p=>p.CanCapture),
                        "wrong opening worth "+nation);
                    var game=ShortWar.Opening.Battle(yard,setup,land).Build(land,setup,i,standard.StartingGround,out _);
                    Check(game,game.Company,yard);
                    var enemy=MyArmy.EnemyYard(game.Resident.Style,game.Rival.Faction,setup,land);
                    Require(enemy.Name==presets[Array.IndexOf(habits,game.Resident.Style)].Name && enemy.Budget==yard.Budget,
                        "commander used the wrong habit or budget");
                    Check(game,game.Rival,enemy);
                    game.Tick();
                }
                var empty=new MyArmy(nation,setup,land);
                var cards=FieldHud.ArmyOffers(empty).SelectMany(row=>row).ToArray();
                Require(empty.Offers.All(p=>cards.Contains(p) || cards.Contains(p.OtherKit)),"missing shop unit for "+nation);
                foreach (var card in empty.Offers)
                {
                    var (cost,staff,_)=standard.Company.RecruitOffer(card);
                    Require(empty.Add(card) && empty.LeftToSpend==(empty.Budget.supplies-cost,empty.Budget.recruits-staff) &&
                        empty.Remove(0) && empty.LeftToSpend==empty.Budget,"incorrect bill or refund "+card.Name);
                }
                Require(!empty.Add(Profile.Runner) && !empty.Add(line,truck) && !empty.Remove(-1),"accepted an invalid order");
                while (empty.Add(truck)) {}
                var fleet=ShortWar.Opening.Battle(empty,setup,land).Build(land,setup,17,standard.StartingGround,out _);
                Check(fleet,fleet.Company,empty);
                Require(fleet.Company.Count>0 && fleet.Teams(1).All(t=>t.Stats==truck) &&
                    fleet.Purchase(fleet.Company,line).Success && fleet.Company.Queue.Single().Paid,"trucks stranded without soldiers");
            }

            var dozen=new MyArmy(rules.AlderFaction,rules,land);
            Require(dozen.Add(line),"cannot put infantry in yard");
            for (int i=0;i<11;i++) Require(dozen.Add(i<5 ? Profile.Find(Role.Medic) : truck),"cannot fill yard");
            var desk=new ArmyDesk(YardVisit.Solo,rules,land,dozen);
            Require(desk.Stacks.SequenceEqual(new[]{(0,1),(1,5),(6,6)}),"stacked units lost their count or order");
            desk.Choose(1);
            Require(desk.Yard.Remove(0),"could not edit preset");
            desk.Refresh();
            Require(desk.Changed,"edited army still shown as stock");
            desk.Choose(1);
            Require(!desk.Changed && desk.Yard.InYard.SequenceEqual(desk.Presets[1].InYard),"preset did not restore its units");
            Require(desk.Yard.Remove(0),"could not edit preset again");
            var held=new ArmyDesk(YardVisit.Solo,rules,land,draft:desk.Yard.Snapshot(),drafted:1);
            Require(held.Preset==1 && held.Yard.InYard.SequenceEqual(desk.Yard.InYard),"a draft left with Back did not reopen");
            string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
            try
            {
                var army=new MyArmy(rules.AlderFaction,rules,land) { Name="Fifth Company" };
                Require(army.Add(line) && army.Add(line,line.OtherKit) && army.Save(file),"kit selection or save failed");
                var saved=MyArmy.Load(rules,land,file);
                Require(saved?.Name==army.Name && saved.InYard.SequenceEqual(new[]{line,Profile.LinePair}) &&
                    saved.LeftToSpend==army.LeftToSpend && MyArmy.Load(rules.With(alderFaction:Faction.China),land,file)==null,
                    "name, kit or faction lost");
                Require(ShortWar.Opening.Battle(null,rules,land)==null &&
                    ShortWar.Opening.Battle(saved,rules.With(versus:true),land)==null,"unpicked or network yard overridden");
                var opening=ShortWar.Opening.Battle(saved,rules,land);
                saved.Remove(1);
                var match=opening.Build(land,rules,17,null,out _);
                Check(match,match.Company,army);
                var again=opening.Build(land,rules,17,match.StartingGround,out _);
                Require(match.StateHash()==again.StateHash() && match.LanFingerprint()==again.LanFingerprint(),"opening drift");
                Require(army.Remove(1) && army.Add(line),"cannot change kit");
                var different=ShortWar.Opening.Battle(army,rules,land).Build(land,rules,17,match.StartingGround,out _);
                different.Company.Supplies=match.Company.Supplies;
                Require(match.LanFingerprint()!=different.LanFingerprint() && match.StateHash()!=different.StateHash(),"kit absent from fingerprint");
                ShortWarChecks.Replay(file,match,opening);
                var fleet=new MyArmy(rules.AlderFaction,rules,land);
                Require(fleet.Add(line),"cannot put infantry in yard");
                while (fleet.Add(truck)) {}
                Require(fleet.Save(file),"could not save the fleet");
                var poorer=rules.With(supplies:rules.Supplies/2);
                var fitted=MyArmy.Load(poorer,land,file);
                Require(fitted!=null && fitted.LeftOut>0 && fitted.CanStart && fitted.InYard.Count==fleet.InYard.Count-fitted.LeftOut &&
                    ShortWar.Opening.Battle(fitted,poorer,land)!=null,"an army over budget did not open with what fits");
                var cut=new ArmyDesk(YardVisit.Solo,poorer,land,draft:fleet.Snapshot());
                Require(cut.Keeps && cut.Error!=null,"a cut army would be written over the saved one, or says nothing");
                Require(cut.Yard.Remove(0),"could not edit the cut army");
                cut.Refresh();
                Require(!cut.Keeps && cut.Error==null,"an edited army is not saved");
                Require(army.Save(file),"could not save over the fleet");
                File.WriteAllText(file,"{");
                Require(MyArmy.Load(rules,land,file,out var damaged,out _)?.InYard.SequenceEqual(fleet.InYard)==true && damaged!=null,
                    "a damaged army did not come back from the one saved before it");
                File.Delete(file+".bak");
                foreach (var bad in new[]{"", "null", "{", "{}", "{\"Version\":0,\"Faction\":0,\"Name\":\"x\",\"Orders\":[]}",
                    "{\"Version\":1,\"Faction\":0,\"Name\":\"x\",\"Orders\":[-1]}"})
                {
                    File.WriteAllText(file,bad);
                    Require(MyArmy.Load(rules,land,file)==null,"accepted an invalid army");
                }
            }
            finally { foreach (var end in new[]{"",".bak",".damaged"}) File.Delete(file+end); }

            foreach (var setup in new[]{rules.With(mode:BattleMode.Conquest),rules.With(mode:BattleMode.Breakthrough),
                rules.With(mode:BattleMode.Holdout),rules.Armies(4,14,true),rules.With(rival:Difficulty.Easy,supplies:0)})
            {
                var map=Vale.Load();
                var normal=new Skirmish(map,setup,17);
                var yard=new MyArmy(setup.AlderFaction,setup,map);
                Require(yard.Budget==Worth(normal,normal.Company),"wrong worth in "+setup.Mode);
                var game=ShortWar.Opening.Battle(yard,setup,map).Build(map,setup,17,normal.StartingGround,out _);
                Check(game,game.Company,yard);
                foreach (var f in game.Armies) Require(Worth(game,f)==yard.Budget,"unequal opening "+setup.Mode);
                game.Tick();
                Require(game.Purchase(game.Company,line).Success && game.Company.Queue.Single().Paid,"empty opening cannot recruit");
            }
            return "16 yards, national offers, kits, refunds, trucks, empty armies, commanders, solo film and fingerprints";
        }
    }
}
