using System;
using System.IO;
using System.Linq;
using static Siltline.CheckStage;
using Lesson=Siltline.Commander.Lesson;

namespace Siltline.Editor
{
    internal static class ShortWarChecks
    {
        static Skirmish Open(ShortWar war,bool regroup,out VeteranRoster roster) =>
            war.Continue(regroup).Build(Vale.Load(ShortWar.Stages[war.Stage]),war.PrepareNextRules(),war.Seed,null,out roster);

        internal static string Run()
        {
            string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path=Path.Combine(dir,"ShortWar.json");
                foreach (string broken in new[]{"", "{", "null", "{}", "{\"Version\":0}", "{\"Version\":1,\"Wins\":[true]}"})
                {
                    File.WriteAllText(path,broken);
                    Require(!new ShortWar(path).Active,"accepted an incomplete checkpoint");
                }
                var war=new ShortWar(path);
                var rules=new MatchRules(BattleMode.TownControl);
                Require(war.Start(rules,17),"cannot overwrite a broken checkpoint");
                war=new ShortWar(path);
                string before=File.ReadAllText(path);
                Require(war.Active && war.Stage==0 && war.Learned==Lesson.None,"Foundry not saved");
                var first=Open(war,false,out var roll);
                string name=first.Resident.Name;
                var squad=first.Teams(1)[0];
                var hero=squad.Leader;
                hero.Wound(false,0);
                squad.People[1].ResolveInjury(first.Map,true,0,0);
                first.Teams(-1)[0].Leader.ResolveInjury(first.Map,true,0,0,source:new HitSource(hero,BattleCause.Gunfire));
                var truck=first.Teams(1).Single(t=>t.Role==Role.Hauler).Leader;
                truck.Wound(false,0,truck.Team.Durability);
                first.AbandonVehicle(first.Teams(1).Single(t=>t.Role==Role.Mole).Leader);
                var carrier=first.Teams(1).Single(t=>t.Role==Role.IFV);
                var enemy=first.Teams(-1).Single(t=>t.Role==Role.IFV);
                carrier.InheritVehicle(enemy);
                carrier.Leader.Wound(false,0,damage:2,track:true);
                carrier.Leader.Crew.Wound(1);
                carrier.Leader.Crew.Drive=HullPart.LeftTrack;
                enemy.Leader.Injuries=1;
                Require(first.Map.Layout.Id==District.Foundry && !war.RecordResult(first,roll) &&
                    File.ReadAllText(path)==before && new ShortWar(path).Stage==0,"mid-battle exit moved the checkpoint");
                first.DeclareWinner(-1);
                Require(war.RecordResult(first,roll) && !war.RecordResult(first,roll),"loss counted twice");
                war=new ShortWar(path);
                Require(war.Active && war.Stage==1,"invalid checkpoint "+File.ReadAllText(path).Substring(0,100));
                Require(war.Roster.Ready.Any(v=>v.PortraitKey==hero.Key && v.Slot==hero.Slot && v.Name==hero.Name) &&
                    war.Roster.Memorial.Any(v=>v.PortraitKey==squad.People[1].Key && v.Slot==1),"portrait missing after reload");
                Require(!war.Won(0) && war.EnemyLeader==name && war.Learned==Lesson.Infantry &&
                    war.Wounded==1 && war.DamagedVehicles==1 && war.RepairPoints==carrier.Leader.RepairPoints &&
                    war.Roster.Memorial.Any(v=>v.FellAt=="Foundry") && war.Vehicles(false).SequenceEqual(new[]{Role.IFV}) &&
                    war.Vehicles(true).SequenceEqual(new[]{Role.Hauler,Role.Mole,Role.IFV}),
                    $"saved {war.EnemyLeader}, {war.Learned}, wounded {war.Wounded}, repairs {war.RepairPoints}, memorial {war.Roster.Memorial.Count}, "+
                    $"ours {string.Join(",",war.Vehicles(false))} theirs {string.Join(",",war.Vehicles(true))}");
                string checkpoint=File.ReadAllText(path);
                var next=Open(war,false,out var secondRoll);
                var ordinary=new Skirmish(next.Map.Layout,rules,war.Seed);
                var peer=new Skirmish(next.Map.Layout,rules,war.Seed);
                Require(ordinary.LanFingerprint()==peer.LanFingerprint() && ordinary.Resident.Learned==Lesson.None &&
                    !war.RecordResult(ordinary,secondRoll),"normal match inherited the war");
                foreach (int side in new[]{1,-1})
                {
                    var arrivals=next.Teams(side).Skip(ordinary.Teams(side).Count).ToArray();
                    Require(arrivals.Select(t=>(t.Role,t.Equipment)).SequenceEqual(war.Fleet(side<0)) &&
                        arrivals.All(t=>(t.Position-next.Of(side).Yard).magnitude<(t.Position-next.Of(-side).Yard).magnitude),
                        "returning fleet at the wrong yard");
                }
                var back=next.Teams(1)[^1].Leader;
                var soldier=next.Teams(1)[0].Leader;
                Require(next.Map.Layout.Id==District.RedSalt && next.Resident.Name==name &&
                    back.Team.EquipmentSide==-1 && back.Team.Equipment==enemy.Equipment &&
                    next.Towns.All(t=>t.Owner==0) && back.Injuries==carrier.Leader.Injuries && back.Crew.Wounds==carrier.Leader.Crew.Wounds && back.Crew.TrackBroken &&
                    next.Teams(-1)[^1].Leader.Injuries==1 && secondRoll.At(soldier.Key)?.Name==hero.Name &&
                    soldier.Health==Condition.Injured && secondRoll.At(soldier.Key).Kills==1,"push on changed damage or careers");
                var rested=Open(war,true,out var restedRoll);
                var recovered=rested.Teams(1)[0].Leader;
                Require(rested.Teams(1)[^1].Leader.RepairPoints==0 && rested.Teams(-1)[^1].Leader.Injuries==1 &&
                    restedRoll.At(recovered.Key)?.Name==hero.Name && recovered.Health==Condition.Fit &&
                    rested.Teams(-1).Count==next.Teams(-1).Count && File.ReadAllText(path)==checkpoint,"regroup changed the save or gave free units");
                CheckTown(rested);
                Replay(Path.Combine(dir,"film.silt"),rested,war.Continue(true));
                next.DeclareWinner(-1);
                Require(war.RecordResult(next,secondRoll) && war.Stage==2 && !war.Won(1),"two losses ended the war");
                var last=Open(war,true,out var lastRoll);
                Require(last.Map.Layout.Id==District.Fallujah && last.Resident.Name==name && last.Resident.Learned==Lesson.None,
                    "wrong final battle or stale lesson");
                CheckTown(last);
                last.DeclareWinner(1);
                Require(war.RecordResult(last,lastRoll),"final result lost");
                war=new ShortWar(path);
                Require(war.Finished && !war.Active && war.Won(2) && !war.Won(1) && !war.Won(0) &&
                    war.Abandon() && !File.Exists(path) && !File.Exists(path+".bak") && !war.Active,"final comeback or abandon failed");
                Require(war.Start(rules,17) && war.Start(rules,18),"cannot start over");
                File.WriteAllText(path,"");
                war=new ShortWar(path);
                Require(war.Active && war.Seed==17 && war.Problem!=null && war.Abandon() && !new ShortWar(path).Active,
                    "a damaged war did not come back from the copy before it");
                ChosenYard(path,rules);
                return name+" lost Fallujah after winning twice. Custom yard survived. "+Lessons(path,rules);
            }
            finally { Directory.Delete(dir,true); }
        }

        static void ChosenYard(string path,MatchRules rules)
        {
            var war=new ShortWar(path);
            var yard=new MyArmy(rules.AlderFaction,rules,Vale.Load(ShortWar.Stages[0]));
            Require(yard.Add(Profile.LinePair) && yard.Add(Profile.Find(Role.IFV)) && war.Start(rules,17,yard),"custom war start");
            war=new ShortWar(path);
            var first=Open(war,false,out var roster);
            Require(first.Company.Count==2 && first.Teams(1)[0].Stats==Profile.LinePair,"opening replaced the yard");
            var people=first.Teams(1)[0].People;
            people[0].ResolveInjury(first.Map,true,0,0);
            people[1].Wound(false,0);
            first.Teams(1)[1].Leader.Wound(false,0,damage:2,track:true);
            first.DeclareWinner(1);
            Require(war.RecordResult(first,roster),"could not save the yard");
            war=new ShortWar(path);
            var next=war.Yard();
            Require(next!=null && next.InYard.SequenceEqual(yard.InYard) && !next.Remove(0) && !next.Remove(1) &&
                next.LeftToSpend==(rules.Supplies,rules.OpeningRecruits),"survivors refunded or charged again");
            var truck=Profile.Find(Role.Hauler);
            Require(next.Add(truck) && next.Remove(2) && next.Add(truck),"cannot change reinforcements");
            var opening=war.Continue(false,next);
            var push=opening.Build(Vale.Load(ShortWar.Stages[1]),rules,war.Seed,null,out var second);
            var squad=push.Teams(1)[0];
            Require(push.Teams(1).Select(t=>t.Stats).SequenceEqual(next.InYard) &&
                (push.Company.Supplies,push.Company.Personnel)==next.LeftToSpend &&
                squad.People[0].Health==Condition.Dead && squad.People[1].Health==Condition.Injured &&
                second.At(squad.People[1].Key)?.Name==people[1].Name && push.Teams(1)[1].Leader.RepairPoints>0,
                "push on lost the wound, vacant seat, veteran, damage or stores");
            var regroup=Open(war,true,out var rest);
            Require(regroup.Company.Count==2 && regroup.Company.Supplies==rules.Supplies &&
                regroup.Company.Personnel==rules.OpeningRecruits && regroup.Teams(1)[1].Leader.RepairPoints==0 &&
                regroup.Teams(1)[0].People[0].Health==Condition.Dead && regroup.Teams(1)[0].People[1].Health==Condition.Fit &&
                rest.At(regroup.Teams(1)[0].People[1].Key)?.Name==people[1].Name,"regroup replaced casualties or lost veterans");
            CheckTown(regroup);
            regroup.AdvanceSeconds(2);
            regroup.DeclareWinner(-1);
            Require(regroup.Score(-1)>0 && !BattleReport.Kept(regroup.Changes,0).Any(c=>c.What==Skirmish.Stake.Town),
                "the opening garrison must score without capturing its own town");
            Replay(Path.ChangeExtension(path,"silt"),push,opening);
            push.DeclareWinner(1);
            Require(war.RecordResult(push,second) && war.Roster.Memorial.Count==1,"a previous loss was counted again");
        }

        internal static void Replay(string path,Skirmish game,ShortWar.Opening opening)
        {
            using var desk=new LanSession();
            desk.Record(game);
            game.AdvanceSeconds(6);
            int tick=game.Ticks;
            ulong state=game.StateHash();
            game.AdvanceSeconds(1);
            var save=desk.Capture(default,42,0,0,null,new System.Collections.Generic.List<Group>[9]);
            save.War=opening;
            var file=new BattleFile(path,desk);
            file.Write(save);
            file.Flush();
            var loaded=new BattleFile(path,desk);
            loaded.Flush();
            Require(loaded.Open?.War!=null,"film lost the opening");
            var replay=new BattleReplay(loaded.Open,tick);
            // A continued war battle records its result only if rules and seed come back as they were.
            Require(replay.Rebuild(game.Map.Layout) && replay.Match.StateHash()==state &&
                replay.Match.Rules.Equals(game.Rules) && replay.Match.MatchSeed==game.MatchSeed,
                "the film changed the opening");
            File.WriteAllText(path,"damaged");
            var lost=new BattleFile(path,desk);
            lost.Flush();
            Require(lost.Open==null && lost.Problem!=null && !File.Exists(path),"a damaged save went without a word");
            string folder=path+".away";
            var unwritten=new BattleFile(Path.Combine(folder,"battle.silt"),desk);
            unwritten.Write(save);
            unwritten.Flush();
            Require(unwritten.Failed && unwritten.Problem==BattleFile.Unwritten,"a failed save went without a word");
            Directory.CreateDirectory(folder);
            unwritten.Write(save);
            unwritten.Flush();
            Require(!unwritten.Failed && unwritten.Problem==null,"a later good save kept the warning");
            Directory.Delete(folder,true);
        }

        static void CheckTown(Skirmish game)
        {
            var town=game.Towns.Single(t=>t.Owner==-1);
            Require(Enumerable.Range(0,Town.BlockCount).Any(i=>game.Map.TrenchHere(town.BlockCenter(i))) &&
                game.Teams(-1).Any(t=>t.Stats.Human && town.Contains(t.Position)),town.Name+" has no patrol or trench");
        }

        static string Lessons(string path,MatchRules rules)
        {
            string text="";
            foreach (var (arm,cause,lesson,counter) in new[]{
                (Role.Line,BattleCause.Drone,Lesson.Air,Role.AirDefense),
                (Role.IFV,BattleCause.Gunfire,Lesson.Armour,Role.AntiArmor),
                (Role.Line,BattleCause.Mortar,Lesson.Artillery,Role.Specialist),
                (Role.Line,BattleCause.Gunfire,Lesson.Infantry,Role.Guard)})
            {
                var war=new ShortWar(path);
                Require(war.Start(rules,17),"new war failed");
                var game=Open(war,false,out var roll);
                var targets=game.Teams(-1)[0].People;
                var actor=game.Teams(1).First(t=>t.Role==arm).Leader;
                targets[0].ResolveInjury(game.Map,true,0,0,source:new HitSource(actor,lesson==Lesson.Air ? BattleCause.Gunfire : BattleCause.Drone));
                foreach (var victim in targets.Skip(1).Take(2))
                    victim.ResolveInjury(game.Map,true,0,0,source:new HitSource(actor,cause));
                game.DeclareWinner(1);
                Require(war.RecordResult(game,roll),"lesson result missing");
                war=new ShortWar(path);
                var next=Open(war,false,out _);
                var ai=next.Resident;
                var army=next.Rival;
                Require(ai.Learned==lesson && next.OwnDesk.Log.Any(d=>d.Text==war.LessonLine) &&
                    war.LessonLine.Contains(ai.Name.Split(' ')[1]) && war.LessonLine.Contains("Foundry") && war.Expect!=null,
                    "missing or wrong opening lesson "+lesson);
                var offer=army.RecruitOffer(counter);
                var stocks=(army.Supplies,army.Personnel,army.Draft);
                float Bid(Role role) => ai.PurchaseBid(role,1,army.RecruitOffer(role),0);
                float lean=Bid(counter),line=Bid(Role.Line);
                ai.Learned=Lesson.None;
                float normal=Bid(counter);
                Require(normal>0 && lean==normal*1.25f && Bid(Role.Line)==line && offer==army.RecruitOffer(counter) &&
                    stocks==(army.Supplies,army.Personnel,army.Draft),"changed price, income or unrelated bid");
                ai.Learned=lesson;
                Require(next.Wait(()=>next.Teams(-1).Any(t=>t.Role==counter),180),"no early "+counter);
                text+=$"{lesson} → {counter} at {next.Seconds:F1}s ({normal:F6} → {lean:F6}). ";
            }
            return text;
        }

        // Run separately for a full account. Both commanders issue orders through their normal desks.
        internal static void Play()
        {
            string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
            try
            {
                var war=new ShortWar(path);
                Require(war.Start(new MatchRules(BattleMode.TownControl),17),"could not start");
                while (war.Active)
                {
                    bool regroup=war.Stage==2;
                    var game=Open(war,regroup,out var roll);
                    string Fleet(bool enemy) => string.Join(", ",(enemy ? war.Continue(false).Theirs : war.Continue(false).Ours)
                        .Select(v=>v.Model.NameFor(v.Equipment)+" ("+v.Points+")"));
                    Console.WriteLine($"{war.NextMapName}: {war.EnemyLeader}, seed {war.Seed}. "+
                        (war.Stage==0 ? "Opening." : regroup ? "Regroup." : "Push on.")+
                        $" {war.LessonLine} {war.Expect} Ours [{Fleet(false)}], theirs [{Fleet(true)}], {war.Wounded} lightly wounded.");
                    foreach (var town in game.Towns.Where(t=>t.Owner!=0)) Console.WriteLine($"{town.Name} held by {town.Owner}.");
                    game.EnableDuel();
                    int count=game.Teams(-1).Count;
                    while (game.Winner==0)
                    {
                        game.Tick();
                        roll.Muster(game);
                        for (;count<game.Teams(-1).Count;count++)
                        {
                            var unit=game.Teams(-1)[count];
                            if (!unit.Stats.Attached && (game.Seconds<=180 || unit.Role==Commander.Counter(war.Learned)))
                                Console.WriteLine($"At {game.Seconds:F1}s {unit.Call} ({unit.Role}) joined.");
                        }
                        if (game.Ticks%(1200*5)==0) Console.WriteLine($"{game.Ticks/1200} min {game.CompanyScore} / {game.RivalScore}");
                    }
                    Require(war.RecordResult(game,roll),"result not recorded");
                    Console.WriteLine($"{game.Ticks} ticks, {game.CompanyScore} / {game.RivalScore}, winner {game.Winner}. "+
                        $"Back {roll.Served.Ready.Count}, fallen {roll.Served.Memorial.Count}, missing {roll.Served.Missing.Count}. "+
                        $"Surviving vehicles {war.CarriedVehicles} / {war.EnemyVehicles}. Repairs {war.RepairPoints}. Light wounds {war.Wounded}.");
                    war=new ShortWar(path);
                    Require(war.Stage>0,"reload lost a battle");
                }
                Require(war.Finished,"war ended early");
            }
            finally { File.Delete(path); }
        }
    }
}
