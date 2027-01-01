using System;
using System.IO;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class VeteranRosterChecks
    {
        internal static string Run()
        {
            string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Remuster(Path.Combine(dir,"remuster.json"),false);
                Remuster(Path.Combine(dir,"replacement.json"),true);
                Previewed(Path.Combine(dir,"preview.json"));
                Damaged(Path.Combine(dir,"damaged.json"));
                return Tour(dir);
            }
            finally { Directory.Delete(dir,true); }
        }

        static Person Wreck(Skirmish game,Role role,Vector2 point)
        {
            var hull=game.StageCheck(1,role,point,"Flight").Leader;
            hull.Experience=ServiceRecord.VeteranXP;
            for (int i=1;i<hull.Team.CrewSize;i++) hull.WoundCrew(i,game.Ticks,default);
            hull.Flight?.SetLevel(1,0);
            hull.Wound(false,game.Ticks,hull.Team.Durability);
            return hull;
        }

        static void Remuster(string path,bool replace)
        {
            var game=CheckTerrain.Flat().Duel();
            var roster=new VeteranRoster(game,path);
            var at=Vector2.MoveTowards(game.Company.Yard,game.Map.Size.Center,180);
            var squad=game.StageCheck(1,Role.Line,game.Company.Yard+Vector2.right*12,"Oak");
            var hull=Wreck(game,Role.BlackHawk,at);
            game.AdvanceSeconds(20);
            var pilot=game.Teams(1).Single(s=>s.Leader.LeftHull==hull).Leader;
            game.StageCheck(1,Role.Line,pilot.Position+Vector2.up*4);
            Require(game.Wait(()=>game.Company.ReturnedCrew.Contains(pilot),150),"pilot never made it back");
            roster.Muster(game);
            var lost=squad.People[1];
            if (replace) lost.ResolveInjury(game.Map,true,0,game.Ticks);
            else Require(game.Enqueue(Role.Line)==null,"second squad refused");
            Require(game.Wait(()=>game.Company.ReturnedCrew.Count==0,120),"pilot never mustered");
            if (!replace) squad=game.Teams(1)[^1];
            Require(squad.People[replace ? 1 : 0].Name==pilot.Name,"pilot did not take the new slot");
            game.DeclareWinner(1);
            Require(roster.Finish(game),"remuster result lost");
            if (replace) Require(roster.FileRoll.Memorial.Any(v=>v.Call==squad.Call && v.Name==lost.Name),"replacement erased a casualty");
            var saved=roster.FileRoll.Ready.Single(v=>v.RescuedAt!=null);
            Require(saved.Name==pilot.Name && saved.Call==squad.Call && saved.Battles==1 && saved.Role==Role.Line,
                "rescued pilot counted twice or left in the wreck");
        }

        // What My army shows is who the battle then seats, unit by unit.
        static void Previewed(string path)
        {
            var land=Vale.Load(District.RedSalt);
            var rules=new MatchRules(BattleMode.TownControl,supplies:2000);
            var presets=MyArmy.ReadyPresets(rules.AlderFaction,rules,land);
            Skirmish Fight(MyArmy army) => ShortWar.Opening.Battle(army,rules,land).Build(land,rules,3,null,out _);
            var before=Fight(presets[1]);
            var first=new VeteranRoster(before,path);
            before.DeclareWinner(1);
            Require(first.Finish(before),"no roll to preview");
            foreach (var army in presets)
            {
                var shown=VeteranRoster.Preview(VeteranRoster.Read(path),army);
                var game=Fight(army);
                var roster=new VeteranRoster(game,path);
                var seated=game.Teams(1).Select(t=>string.Join(",",Enumerable.Range(0,t.Stats.Human ? t.People.Length : t.CrewSize)
                    .Select(i=>(t.Stats.Human ? roster.At(t.People[i].Key) : roster.At(t.Leader.Key,i))?.Name).Where(n=>n!=null)));
                Require(seated.SequenceEqual(shown.Select(men=>string.Join(",",men.Select(v=>v.Name)))),
                    army.Name+": the preview and the muster seat different veterans");
            }
        }

        // A roll that no longer reads gives way to the one before it, and one that won't open is left alone.
        static void Damaged(string path)
        {
            var game=CheckTerrain.Flat().Duel();
            static string Roll(string name) => "{\"Ready\":[{\"Name\":\""+name+"\",\"Call\":\"Oak\"}],\"Memorial\":[],\"Missing\":[]}";
            VeteranRoster.Write(path,Roll("Ada"));
            VeteranRoster.Write(path,Roll("Bea"));
            // Stopped between the two renames: the new roll still lies beside the one before.
            File.Move(path,path+".tmp");
            Require(VeteranRoster.Read(path).Ready.Single().Name=="Bea" && File.Exists(path) && !File.Exists(path+".tmp"),
                "a roll whose write stopped halfway was lost");
            File.WriteAllText(path,"");
            var back=new VeteranRoster(game,path);
            Require(back.Problem!=null && back.FileRoll.Ready.Single().Name=="Ada" && File.ReadAllText(path+".damaged")=="" &&
                File.ReadAllText(path)==Roll("Ada"),"the roll before did not come back");
            VeteranRoster held;
            using (new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)) held=new VeteranRoster(game,path);
            game.DeclareWinner(1);
            Require(held.Problem!=null && !held.Finish(game) && File.ReadAllText(path)==Roll("Ada"),
                "a roll that wouldn't open was written over");
            File.WriteAllText(path,"{");
            File.WriteAllText(path+".bak","{");
            var lost=new VeteranRoster(game,path);
            Require(lost.Problem!=null && lost.FileRoll.Ready.Count==0 && !File.Exists(path) && File.ReadAllText(path+".damaged")=="{",
                "two damaged rolls went without a word, or were not kept");
            VeteranRoster.Write(path,Roll("Cleo"));
            VeteranRoster.Write(path,Roll("Dina"));
            new VeteranRoster(game,path).Clear();
            Require(!File.Exists(path) && !File.Exists(path+".bak"),"a cleared roll left a copy to come back from");
        }

        static string Tour(string dir)
        {
            string path=Path.Combine(dir,VeteranRoster.FileName(Faction.Union));
            string other=Path.Combine(dir,VeteranRoster.FileName(Faction.Frontier));
            var first=CheckTerrain.Flat().Duel();
            Require(VeteranRoster.Open(first)==null,"a versus game opened the player roster");
            foreach (string bad in new[]{"","{","null","{\"Ready\":[null]}","{\"Ready\":[{\"Name\":\"A\",\"Call\":\"B\",\"Rank\":123}]}"})
            {
                File.WriteAllText(path,bad);
                var empty=new VeteranRoster(first,path);
                Require(empty.FileRoll.Ready.Count==0 && !empty.Finish(first) && !File.Exists(path) &&
                    File.ReadAllText(path+".damaged")==bad,"unfinished battle wrote a roster, or lost the damaged one");
            }
            var tour=new VeteranRoster(first,path);
            var home=first.Company.Yard;
            var at=Vector2.MoveTowards(home,first.Map.Size.Center,180);
            var far=Vector2.MoveTowards(first.Rival.Yard,first.Map.Size.Center,180);
            var flight=Wreck(first,Role.BlackHawk,at);
            var truck=Wreck(first,Role.IFV,far);
            first.AdvanceSeconds(20);
            Section Crew(Person hull) => first.Teams(1).Single(s=>s.Leader.LeftHull==hull);
            var pilot=Crew(flight);
            var pow=Crew(truck);
            first.StageCheck(1,Role.Line,pilot.Position+Vector2.up*4);
            first.StageCheck(-1,Role.Line,pow.Position+Vector2.up*4);
            Require(first.Wait(()=>pilot.Safe && pow.Surrendered,150) && first.Company.ReturnedCrew.Contains(pilot.Leader),
                $"pilot home {pilot.Safe}, prisoner {pow.Surrendered}");
            var line=first.StageCheck(1,Role.Line,home,"Pine");
            var hero=line.People[0];
            hero.Experience=ServiceRecord.VeteranXP;
            hero.ResolveInjury(first.Map,false,1,first.Ticks);
            var victim=first.StageCheck(-1,Role.Line,far).Leader;
            victim.ResolveInjury(first.Map,true,0,first.Ticks,source:new HitSource(hero,BattleCause.Gunfire));
            var lost=line.People[1];
            lost.ResolveInjury(first.Map,true,0,first.Ticks);
            first.DeclareWinner(1);
            Require(tour.Finish(first) && !tour.Finish(first),"result not saved exactly once");
            long bytes=new FileInfo(path).Length;
            var saved=File.ReadAllText(path);
            File.WriteAllText(other,saved);
            var a=new Skirmish(CheckTerrain.Flat(),InTheYard(),13);
            var b=new Skirmish(CheckTerrain.Flat(),InTheYard(),13);
            var next=new VeteranRoster(a,path);
            var roll=next.FileRoll;
            Require(roll.Memorial.Any(v=>v.Name==lost.Name && v.Call==line.Call && v.Battles==1 && v.FellAt!=null) &&
                !roll.Ready.Any(v=>v.Name==lost.Name && v.Call==line.Call) &&
                roll.Missing.Any(v=>v.Name==pow.Leader.Name && v.Call==pow.Call) &&
                !roll.Memorial.Any(v=>v.Name==pow.Leader.Name && v.Call==pow.Call),"KIA and POW mixed");
            void Same()
            {
                Require(a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),"identity changed battle at "+a.Ticks);
            }
            Same();
            var unit=a.StageCheck(1,Role.Line,home,"Pine");
            var virgin=b.StageCheck(1,Role.Line,home,"Pine");
            var rotor=a.StageCheck(1,Role.BlackHawk,at,"Flight");
            b.StageCheck(1,Role.BlackHawk,at,"Flight");
            next.Muster(a);
            Same();
            var returning=next.At(unit.Leader.Key);
            int face=returning.PortraitKey;
            Require(face==hero.Key && a.BattleEvents.Face(unit.Leader.Key)==face,"the veteran came back with another face");
            var rescued=next.At(rotor.Leader.Key,0);
            var report=a.Groups[unit.Id].Reports[0];
            Require(returning is { Battles:1,Kills:1,Wounds:1 } && returning.Name==hero.Name &&
                report.Name==hero.Name && report.Grade==Profile.Grades[^1].name && report.Experience==virgin.Leader.Experience &&
                unit.Leader.Name==virgin.Leader.Name && report.Experience<ServiceRecord.VeteranXP,"lost veteran or changed experience");
            Require(rescued is { Battles:1 } && rescued.Name==pilot.Leader.Name && rescued.RescuedAt==Vale.Title(first.Map.Layout.Id)
                && rescued.Rank==PersonReport.Rank(pilot.Leader.Experience),"rescued pilot not seated");
            string before=returning.Bio;
            string sample=before+" / "+rescued.Bio;
            a.AdvanceTicks(120,()=> { b.Tick(); Same(); });
            a.DeclareWinner(-1);
            b.DeclareWinner(-1);
            Require(next.Finish(a),"second result failed");
            Same();
            Require(next.Served.Ready.All(next.FileRoll.Ready.Contains) &&
                next.Served.Ready.Any(v=>v==returning && v.PortraitKey==face && v.Battles==2 && v.Bio!=before) &&
                !next.Served.Memorial.Any(next.FileRoll.Ready.Contains),"the report mixed reserves, casualties and returning soldiers");
            var third=new VeteranRoster(CheckTerrain.Flat().Duel(),path);
            Require(third.FileRoll.Ready.Any(v=>v.Name==hero.Name && v.Call==line.Call && v.Battles==2 && v.Kills==1 && v.PortraitKey==face) &&
                third.FileRoll.Ready.Any(v=>v.Name==rescued.Name && v.Battles==2 && v.RescuedAt!=null),"lost first tour on defeat");
            Directory.CreateDirectory(other+".tmp");
            Require(!new VeteranRoster(b,other).Finish(b) && File.ReadAllText(other)==saved,"write failure damaged the previous roll");
            Directory.Delete(other+".tmp");
            third.Clear();
            Require(!File.Exists(path) && File.ReadAllText(other)==saved && new VeteranRoster(first,path).FileRoll.Ready.Count==0,"reset crossed factions");
            return $"{sample} / {bytes} bytes / 120 identical ticks, KIA, POW, reset";
        }
    }
}
