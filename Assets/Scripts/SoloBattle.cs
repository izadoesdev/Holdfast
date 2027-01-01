using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        BattleFile battleFile,lastBattle,warBattle,playBattle;
        LanSession solo;
        bool pauseOnArrival;
        int nextSave;
        internal BattleResume OpenBattle => battleFile?.Open;
        // A war battle is kept beside the single one, and goes on only while the war still stands where it was saved.
        internal BattleResume WarSaved => War.Active && warBattle?.Open is { War: { Solo:false } } saved && saved.Seed==War.Seed ? saved : null;
        // A battle taken over from a replay has no file: it must not take the place of one that does. Nor does the playground, which
        // is kept in a file of its own.
        BattleFile Autosave => solo?.Branched==true ? null : WarBattle ? warBattle : Game?.Rules.Contest.Sandbox==true ? playBattle : battleFile;
        // A saved battle already passed this build's checks. Dismissing an offer doesn't change its version.
        internal BattleResume BattleAtRisk => (OpenBattle ?? WarSaved) is BattleResume saved &&
            Updates?.Version is string offered && !Lan.SameVersion(offered) ? saved : null;
        internal string BattleProblem => battleFile?.Problem ?? warBattle?.Problem ?? playBattle?.Problem ?? War.Problem;
        // Leaving this battle for the title loses nothing.
        internal bool BattleKept => Autosave is { Failed:false } && solo!=null;
        internal string ContinueProgress { get; private set; }
        internal float ContinueFraction { get; private set; }

        Receipt SoloOrder(BattleOrder order) => solo?.SoloOrder(order) ?? order.Apply(Game);

        void BeginSolo()
        {
            bool sandbox=Game.Rules.Contest.Sandbox;
            soloPaused=pauseOnArrival || Prefs.StartPaused.Enabled || sandbox;
            if (sandbox) PickStageArmy(BattleOrder.StageId(1,Game.Own.Faction));
            bool resume=pauseOnArrival;
            pauseOnArrival=false;
            if (WarBattle)
            {
                veterans=warOpening.Veterans;
                // A continued battle goes on with the recording its replay filled.
                if (resume) return;
                solo=new LanSession();
                solo.Record(Game);
                nextSave=0;
                return;
            }
            if (!resume) veterans=Training.Guided ? null : VeteranRoster.Open(Game);
            if (veterans?.Problem is string damaged) Notify(damaged);
            if (resume || Training.Guided) return;

            // Even where there is no save file, Reset needs a recording of the opening.
            // A storm goes over any army, one of the player's own as well.
            bool extras=StartChoice==BattleStart.Storm || warOpening==null && StartChoice!=BattleStart.Standard;
            if (sandbox || extras && battleFile!=null)
            {
                solo=new LanSession();
                solo.Record(Game);
                nextSave=0;
            }
            if (extras)
            {
                var result=SoloOrder(new(Request.StartArmies,value:(int)StartChoice));
                if (!result.Ok) Result(result,null);
            }
        }

        void OnEnable() => KeepBattles(SavedOptions.File("OpenBattle.silt"));

        internal void KeepBattles(string path)
        {
            if (path==null) return;
            battleFile=new BattleFile(path,Lan);
            lastBattle=new BattleFile(System.IO.Path.ChangeExtension(path,"last.silt"),Lan);
            warBattle=new BattleFile(System.IO.Path.ChangeExtension(path,"war.silt"),Lan);
            playBattle=new BattleFile(System.IO.Path.ChangeExtension(path,"playground.silt"),Lan);
            // A playground that no longer opens is dropped without a word: the title's line would read as the open battle's.
            if (playBattle.Problem!=null) playBattle.Forget();
            StartCoroutine(KeepBattle());
        }

        // A new battle usually starts with the camp on the title. Take its first checked
        // frame while the land is loading, but leave the open file alone until deployment.
        System.Collections.IEnumerator KeepBattle()
        {
            while (Game==null || Rig==null) yield return null;
            var camp=Game;
            var opening=new LanSession();
            opening.Record(camp);
            var first=Moment(opening);
            bool told=false;
            while (isActiveAndEnabled)
            {
                yield return null;
                if (solo!=null) veterans?.Muster(Game);
                // Said once for as long as writing fails.
                if (Autosave is not { Failed:true }) told=false;
                else if (solo!=null && !told) { Notify(BattleFile.Unwritten); told=true; }
                if (solo!=null && Game.Own.Beaten && Autosave?.Open!=null) Autosave.Forget();
                if (solo!=null && (loading!=null || Root!=Panel.Field || Game.Winner!=0))
                    EndRecording();
                if (loading!=null || Root!=Panel.Field || Lan.Stage!=LanStage.Idle || Training.Guided ||
                    Game.Winner!=0 || Game.Own.Beaten)
                {
                    if (Game!=camp) { camp=null; opening=null; first=null; }
                    continue;
                }
                if (solo==null)
                {
                    if (Game==camp)
                    {
                        solo=opening;
                        Autosave.Write(first);
                    }
                    else
                    {
                        solo=new LanSession();
                        solo.Record(Game);
                        Autosave.Write(Moment(solo));
                    }
                    camp=null; opening=null; first=null;
                    nextSave=LanSession.MinuteTicks;
                }
                if (Game.Ticks>=nextSave)
                {
                    Autosave?.Write(Moment(solo));
                    nextSave+=LanSession.MinuteTicks;
                }
            }
        }

        BattleResume Moment(LanSession desk)
        {
            var save=desk.Capture(Rig.Focus,Rig.Span,Rig.Bearing,remainder,Selection,controlGroups);
            save.War=warOpening;
            return save;
        }

        void EndRecording()
        {
            if (solo.Branched)
            {
                // Its report can still watch it. The last battle, the veterans and the saved battle stay as they were.
                if (Game.Winner!=0)
                {
                    remainder=0;
                    recorded=Moment(solo);
                }
                solo.Dispose();
                solo=null;
                return;
            }
            if (WarBattle)
            {
                if (Game.Winner!=0)
                {
                    remainder=0;
                    // A result that didn't save leaves the last autosave, so the end can be fought again.
                    if (War.RecordResult(Game,veterans)) warBattle?.Forget();
                    else Notify("Could not save the war.");
                    recorded=Moment(solo);
                    lastBattle?.Write(recorded);
                }
                else Shelve(warBattle);
                solo.Dispose();
                solo=null;
                return;
            }
            if (Game.Winner!=0 && lastBattle!=null)
            {
                // A final tick can leave whole steps of the frame unused. There is nothing to resume.
                remainder=0;
                veterans?.Finish(Game);
                lastBattle.Write(Moment(solo));
                recorded=lastBattle.Open;
            }
            if (Game.Winner!=0) battleFile?.Forget();
            else Shelve(Autosave);
            solo.Dispose();
            solo=null;
        }

        // An unfinished battle is kept to continue, unless the army is lost or Restart was confirmed.
        void Shelve(BattleFile file)
        {
            if (Game.Own.Beaten || loading!=null && dialogs.Contains(Panel.Confirm)) file?.Forget();
            else file?.Write(Moment(solo));
        }

        void OnApplicationQuit()
        {
            if (solo!=null) EndRecording();
            battleFile?.Flush();
            lastBattle?.Flush();
            warBattle?.Flush();
            playBattle?.Flush();
        }

        internal void ContinueBattle()
        {
            if (Menu==Panel.Main && OpenBattle is BattleResume saved) Resume(saved);
        }

        // The playground goes on as it was left. Another land, army, enemy, difficulty or start begins a new one.
        BattleResume KeptPlayground()
        {
            int chosen=1+(int)StartChoice+8*((int)Setup.Rival+4*(ComputerNation(1)+1+8*((int)Setup.AlderFaction+8*(int)district)));
            if (playBattle?.Open is { } kept && SavedOptions.Read("Playground",0)==chosen) return kept;
            SavedOptions.Write("Playground",chosen);
            return null;
        }

        void Resume(BattleResume saved)
        {
            var camp=loading;
            loading=null;
            district=saved.Map;
            // A camp at tick zero can share the land, but never the random opening.
            SetRoot(Panel.Loading);
            Load(saved.Rules,Panel.Field,opening:saved.War);
            Progress(saved,0);
            loading=Continue(camp,loading,saved).GetEnumerator();
        }

        void Progress(BattleResume saved,int ticks)
        {
            ContinueFraction=saved.Tick==0 ? 1 : (float)ticks/saved.Tick;
            ContinueProgress=$"Minute {ticks/LanSession.MinuteTicks} of {saved.Minute}";
        }

        // A continued battle is played again from its own seed, and a film fights the same match every time.
        internal static int? ReplaySeed;

        bool CancelContinue => Keyboard.current?.escapeKey.wasPressedThisFrame==true ||
            Mouse.current is { } mouse && mouse.leftButton.wasPressedThisFrame && hud.BackFromLoad(mouse.position.ReadValue());

        IEnumerable<object> Continue(IEnumerator<object> camp,IEnumerator<object> build,BattleResume saved)
        {
            using (build)
            {
                using (camp)
                    while (!CancelContinue && camp?.MoveNext()==true) yield return null;
                bool replayed=false;
                var replay=new LanSession { Branched=saved.Branched };
                while (!CancelContinue)
                {
                    bool more;
                    try
                    {
                        ReplaySeed=saved.Seed;
                        more=build.MoveNext();
                    }
                    finally { ReplaySeed=null; }
                    if (!more)
                    {
                        if (!replayed) break;
                        Rig.Restore(saved.Focus,saved.Span,saved.Bearing);
                        ClearControlGroups();
                        for (int i=0;i<saved.Groups.Length;i++)
                        {
                            if (saved.Groups[i].Length==0) continue;
                            var list=i==0 ? Selection : controlGroups[i-1]=new List<Group>();
                            foreach (int id in saved.Groups[i]) list.Add(Game.OwnGroups[id]);
                        }
                        remainder=saved.Remainder;
                        SetPhase(Game.Seconds+remainder);
                        solo=replay;
                        nextSave=Game.Ticks-Game.Ticks%LanSession.MinuteTicks+LanSession.MinuteTicks;
                        // Restart and Play again give the opening this battle had.
                        StartChoice=Game.Started;
                        pauseOnArrival=true;
                        ContinueProgress=null;
                        yield break;
                    }
                    if (!replayed && Game!=null && View==null)
                    {
                        // Run while the builder has a simulation but no view, voices or report listeners.
                        Game.OwnDesk.Notice-=Notify;
                        // Careers are not written a second time for a battle fought again.
                        veterans=saved.Branched ? null : WarBattle ? warOpening.Veterans : VeteranRoster.Open(Game);
                        replay.Replay(saved,Game);
                        while (!CancelContinue)
                        {
                            if (!AdvanceReplay(replay,saved,out replayed))
                            {
                                if (!saved.Branched) Autosave?.Discard();
                                break;
                            }
                            Progress(saved,Game.Ticks);
                            if (replayed) break;
                            yield return null;
                        }
                        if (!replayed) break;
                        Game.OwnDesk.Notice+=Notify;
                    }
                    yield return null;
                }
            }
            ContinueProgress=null;
            loading=null;
            Load(Setup,Panel.Main);
            yield return null;
        }

        static bool AdvanceReplay(LanSession replay,BattleResume saved,out bool done)
        {
            done=false;
            try
            {
                replay.Advance(0,1d/(Application.targetFrameRate>0 ? Application.targetFrameRate : 60),int.MaxValue);
                done=replay.CaughtUp(saved);
                return true;
            }
            catch (System.IO.InvalidDataException) { return false; }
        }
    }
}
