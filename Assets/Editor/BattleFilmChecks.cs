using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    // The film of a whole battle that was really fought and recorded: what it chose, where it stands, and that one pass
    // through the recording is enough.
    internal static class BattleFilmChecks
    {
        internal static void Run() { GiveUp(); TakeOver(); Shoot(District.RedSalt,101); }
        internal static void RunFoundry() => Shoot(District.Foundry,101);

        // A solo battle given up is a defeat that the report can tell and the recording reaches again.
        static void GiveUp()
        {
            var land=Vale.Load(District.RedSalt);
            foreach (var mode in new[] { BattleMode.Conquest,BattleMode.Holdout,BattleMode.Breakthrough,BattleMode.TownControl })
            {
                var game=new Skirmish(land,new MatchRules(mode,aiMask:2),17);
                var desk=new LanSession();
                desk.Record(game);
                for (int i=0;i<200;i++) game.Tick();
                Require(desk.SoloOrder(new BattleOrder(Request.Concede)).Ok && game.Winner==-1 && game.Result==Ending.GaveUp,
                    $"{mode}: giving up is no defeat");
                Require(!desk.SoloOrder(new BattleOrder(Request.Concede)).Ok,$"{mode}: a battle was given up twice");
                var report=new BattleReport(game);
                Require(report.Winner==-1 && report.End==200,$"{mode}: the report of a battle given up");
                var pass=new BattleReplay(desk.Capture(default,42,0,0,null,new List<Group>[9]),200);
                Require(pass.Rebuild(land),$"{mode}: the recording could not be played");
                while (!pass.Finished) Require(pass.Advance(256),$"{mode}: the recording drifted");
                Require(pass.Match.Ticks==game.Ticks && pass.Match.Result==game.Result && pass.Match.StateHash()==game.StateHash(),
                    $"{mode}: the replay of a battle given up ended elsewhere");
            }
        }

        // A finished battle taken over from its replay is that battle at that moment. It goes on the same way while
        // nothing new is ordered, and another way once something is.
        static void TakeOver()
        {
            var land=Vale.Load(District.RedSalt);
            var rules=new MatchRules(BattleMode.TownControl,aiMask:2);
            int second=Production.TicksPerSecond;
            var game=new Skirmish(land,rules,17);
            var desk=new LanSession();
            desk.Record(game);
            var at=new[] { 30*second,100*second,170*second };
            var ordered=new[] { 0,60*second,150*second };
            var seen=new Dictionary<int,uint>();
            while (game.Ticks<=200*second)
            {
                if (at.Contains(game.Ticks) || ordered.Contains(game.Ticks)) seen[game.Ticks]=game.LanFingerprint();
                if (ordered.Contains(game.Ticks))
                    Require(desk.SoloOrder(new BattleOrder(Request.Move,game.OwnGroups[0])
                        { Point=game.Towns[System.Array.IndexOf(ordered,game.Ticks)%game.Towns.Count].Center }).Ok,"no order to record");
                game.Tick();
            }
            Require(desk.SoloOrder(new BattleOrder(Request.Concede)).Ok,"the battle to take over did not end");
            var save=desk.Capture(default,42,0,0,null,new List<Group>[9]);

            for (int i=-1;i<at.Length;i++)
            {
                int tick=i<0 ? 0 : at[i];
                var replay=new BattleReplay(save,tick);
                Require(replay.Rebuild(land),"the recording could not be played");
                var branch=replay.Branch(default,42,0);
                Require(branch.Branched && branch.Tick==tick,"the battle to fight on starts at another moment");
                (Skirmish,LanSession) Fight()
                {
                    var match=new Skirmish(land,branch.Rules,branch.Seed);
                    var fresh=new LanSession { Branched=true };
                    fresh.Replay(branch,match);
                    for (int step=0;step<1000 && !fresh.CaughtUp(branch);step++) fresh.Advance(0,1,int.MaxValue);
                    Require(match.Ticks==tick && match.LanFingerprint()==replay.Match.LanFingerprint(),$"taken over at {tick}: another battle");
                    return (match,fresh);
                }
                var (same,desk2)=Fight();
                Require(desk2.Opening(default,42,0).Branched,"a reset would write a battle taken over down");
                if (i<0) continue;
                Require(same.LanFingerprint()==seen[tick],$"taken over at {tick}: not the battle that was fought");
                var (other,hand)=Fight();
                Require(hand.SoloOrder(new BattleOrder(Request.Move,other.OwnGroups[1]) { Point=other.Own.Yard }).Ok,"no new order");
                // Up to the first moment at which something else had been ordered.
                int until=ordered.FirstOrDefault(t=>t>tick);
                if (until==0) until=tick+10*second;
                while (same.Ticks<until) { same.Tick(); other.Tick(); }
                Require(!seen.TryGetValue(until,out uint then) || same.LanFingerprint()==then,
                    $"taken over at {tick}: left to itself the battle went another way");
                Require(other.LanFingerprint()!=same.LanFingerprint(),$"taken over at {tick}: a new order changed nothing");
            }
        }

        static void Shoot(District where,int seed)
        {
            void Say(string text) => System.Console.WriteLine($"FILM {where} {seed}: {text}");
            var land=Vale.Load(where);
            var game=new Skirmish(land,new MatchRules(BattleMode.TownControl,townTarget:Town.Short,aiMask:3),seed);
            var desk=new LanSession();
            desk.Record(game);
            while (game.Winner==0 && game.Ticks<60*60*Production.TicksPerSecond) game.Tick();
            Require(game.Winner!=0,"The battle never ended");
            var save=desk.Capture(default,42,0,0,null,new List<Group>[9]);

            ulong state=game.StateHash();
            var report=new BattleReport(game);
            var watch=Stopwatch.StartNew();
            var film=new BattleFilm(game,report);
            Say($"{game.Seconds/60:F1} min, cut in {watch.Elapsed.TotalMilliseconds:F0} ms");
            Require(game.StateHash()==state,"Cutting the film changed the battle");
            Chosen(film,game,report);
            Play(film,save,land,state,Say);
        }

        static void Chosen(BattleFilm film,Skirmish game,BattleReport report)
        {
            Require(film.Clips.Count==BattleFilm.Takes,$"{film.Clips.Count} takes");
            float length=BattleFilm.Seconds(film.Clips.Count);
            Require(length is >=45 and <=60,$"The film lasts {length} s");
            Require(film.Clips.Single(clip=>clip.Turning).Which==report.Turn,"Wrong turning point");
            Require(film.Clips.Any(clip=>clip.Human && !clip.Turning && game.Sections(1).Any(s=>clip.Line.Contains(", "+s.Call+",") || clip.Line.Contains(", "+s.Call+" "))),
                "The human moment isn't about one of our own, named with his squad");
            for (int i=0;i<film.Clips.Count;i++)
            {
                var clip=film.Clips[i];
                Require(i==0 || clip.From>=film.Clips[i-1].To && clip.Tick>film.Clips[i-1].Tick,$"Take {i} is out of order");
                Require(clip.From>=0 && clip.Tick>=clip.From && clip.Tick<=clip.To && clip.To<=report.End,$"Take {i} misses its moment");
                Require(!string.IsNullOrEmpty(clip.Line) && !clip.Line.Contains('\n') && !string.IsNullOrEmpty(clip.Place),$"Take {i} has no line");
                // Everything it shows stands in the report or the service record.
                Require(clip.Which>=0 ? report.Handovers[clip.Which].Tick==clip.Tick :
                    clip.Tick==report.End || game.BattleEvents.Any(e=>e.Tick==clip.Tick && clip.Line.Contains(e.Victim.Name)),$"Take {i} is not in the record");
            }
        }

        // The same steps as on the page: fast to each take, the lens a few places at a time, then the take.
        static void Play(BattleFilm film,BattleResume save,Vale land,ulong state,System.Action<string> say)
        {
            const int leap=256;
            var pass=new BattleReplay(save,film.Clips[0].From);
            Require(pass.Rebuild(land,ground:film.Record.StartingGround),"The recording could not be played");
            var match=pass.Match;
            int through=match.Ticks,ticks=match.Ticks;
            double slowest=0;
            Require(match.Ticks==film.Clips[0].From,"The prepared pass is not at the first take");
            film.Start();
            Require(film.Running && film.Now==film.Clips[0] && film.Cover(match.Ticks)==1,"The film did not start behind its card");
            // Stop on the first card and click ahead. The field has no traces yet, but Review must have all of them.
            film.Stop();
            Require(match.Winner==0 && match.Ticks<film.Clips[^1].Tick,"The early stop did not precede the last clip");
            for (int id=0;id<film.Clips.Count;id++)
            {
                var clip=film.Clips[id];
                var row=FieldGame.OrderRow.Of(Action.FilmClip,id);
                Require(row.Does!=null && row.Slot<0,"Missing mouse action for clip "+id);
                var review=film.ReviewAt(id);
                Require(review!=null && review.Tick==clip.Tick && review.At==clip.At && review.Which==clip.Which &&
                    !review.Playing && review.Told==(clip.Place,clip.Line),"Wrong review for clip "+id);
                var battle=review.Battle;
                Require(battle.Winner!=0 && battle.People.Any(p=>battle.TraceAt(p.Team,review.Tick,out _)),"Review lost the finished traces");
                review.Seek(save.Tick);
                Require(review.Tick==save.Tick && match.Ticks==ticks,"Review stopped at the replay cursor or moved it");
            }
            Require(film.ReviewAt(-1)==null && film.ReviewAt(film.Clips.Count)==null,"An invalid clip opened a review");
            say("early stop: all five clip actions open paused Review with finished traces");
            film.Start();
            bool Step(int most)
            {
                var watch=Stopwatch.StartNew();
                Require(pass.Advance(most),"The recording drifted");
                slowest=System.Math.Max(slowest,watch.Elapsed.TotalMilliseconds);
                Require(pass.Match==match && match.Ticks>=through && match.Ticks-ticks<=most,"The recording went back or too far at once");
                through=ticks=match.Ticks;
                return true;
            }
            float shown=0;
            while (film.Now is { } clip)
            {
                while (match.Ticks<clip.From) Step(Mathf.Min(leap,clip.From-match.Ticks));
                int looks=1;
                while (!clip.Settle(match,16)) ++looks;
                Stands(clip,match);
                say($"take {film.On+1} at {clip.Tick/Production.TicksPerSecond/60}:{clip.Tick/Production.TicksPerSecond%60:00} {(clip.Turning ? "[turning point] " : clip.Human ? "[human] " : "")}{clip.Place} | {clip.Line} | {clip.Men} | "+
                    $"lens {Vector3.Distance(clip.Eye,clip.Aim):F0} m off, {clip.Eye.y-match.Map.PhysicalHeight(clip.Eye.Ground()):F2} m up, found in {looks} pictures");
                Require(film.Cover(clip.From)==1 && film.Cover(clip.Tick)==0,"The card hides the moment");
                while (match.Ticks<clip.To) Step(1);
                shown+=(clip.To-clip.From)/(float)Production.TicksPerSecond-BattleFilm.SoundFirst;
                film.Next();
            }
            Require(Mathf.Abs(shown-BattleFilm.Takes*BattleFilm.Shown)<.01f,$"{shown} s of battle");
            // Only the check runs the unseen tail, so a bad recording cannot pass on a partial state.
            while (!pass.Finished) Step(leap);
            Require(match.Ticks==save.Tick && match.StateHash()==state,"The film did not end where the battle did");
            film.Stop();
            Require(!film.Running && film.Now==null,"The film did not stop");
            // Left half way and opened again, it begins at the beginning.
            film.Start();
            Require(film.On==0 && film.Stood==0,"The film did not begin again");
            film.Stop();
            say($"one pass over {match.Ticks} ticks, {BattleFilm.Seconds(film.Clips.Count)} s, longest step {slowest:F1} ms");
        }

        static void Stands(BattleFilm.Clip clip,Skirmish match)
        {
            var map=match.Map;
            Require(!clip.Aloft,$"No place on the ground for {clip.Line}");
            var at=clip.Eye.Ground();
            Require(Mathf.Abs(clip.Eye.y-map.PhysicalHeight(at)-Laws.StandingEye)<.01f && map.Size.Inside(at),"The lens is not at a man's eyes");
            Require(map.ShotCandidates(at,at).All(house=>house.Cleared || house.Rubble || !house.Contains(at)),"The lens is in a wall");
            Require(map.SurveyGeometry(at,clip.Eye.y,clip.Aim.Ground(),clip.Aim.y,null),"Something stands before the lens");
            Require(!string.IsNullOrEmpty(clip.Men),$"Nobody is named in {clip.Line}");
            var names=clip.Men.Substring(clip.Men.IndexOf(": ")+2).Split(", ");
            var known=match.People.Select(p=>p.Name).ToHashSet();
            Require(names.All(known.Contains),"A name nobody bears: "+clip.Men);
        }
    }
}
