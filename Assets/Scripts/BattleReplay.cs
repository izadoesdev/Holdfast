using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Siltline
{
    // Until a seek succeeds only the worker touches this match. The camera keeps
    // looking at the old one, so cancelling never has to reconstruct anything.
    internal sealed class BattleReplay
    {
        readonly BattleResume saved;
        LanSession orders;
        internal Skirmish Match { get; private set; }
        internal bool Finished { get; private set; }
        internal volatile int Through;
        internal volatile bool Cancelled;
        internal readonly int Target;
        internal readonly long Requested=Timings.Wall;
        internal readonly Vector2? Focus;
        internal readonly bool Play;

        internal BattleReplay(BattleResume saved,int tick,Vector2? focus=null,bool play=false)
        {
            this.saved=saved;
            Target=Mathf.Clamp(tick,0,saved.Tick);
            Focus=focus;
            Play=play;
        }

        internal bool Rebuild(Vale land,BattleReplay previous=null,Battlefield ground=null)
        {
            if (Cancelled) return false;
            // Only a detached match may move. Its order queue and hash checks travel with it.
            if (previous?.saved==saved && previous.Match!=null && previous.Through<=Target)
            {
                Match=previous.Match;
                orders=previous.orders;
                Through=previous.Through;
                Finished=previous.Finished;
            }
            else
            {
                Match=saved.War?.Build(land,saved.Rules,saved.Seed,ground,out _) ?? new Skirmish(land,saved.Rules,saved.Seed,ground);
                orders=new LanSession();
                orders.Replay(saved,Match);
            }
            do
            {
                // A newer request can continue from this checked tick.
                if (Cancelled) break;
                if (!Advance(Target-Through)) return false;
            } while (Through<Target || Target==saved.Tick && !Finished);
            return true;
        }

        // The battle where this replay stands, ready to be fought on.
        internal BattleResume Branch(Vector2 focus,float span,float bearing)
        {
            var branch=orders.Branch(focus,span,bearing);
            branch.War=saved.War;
            return branch;
        }

        internal bool Advance(int ticks)
        {
            if (Finished) return true;
            orders.Advance(0,replaySteps:ticks);
            Through=Match.Ticks;
            try { Finished=orders.CaughtUp(saved,finished:true); }
            catch (System.IO.InvalidDataException) { return false; }
            return true;
        }
    }

    public sealed partial class FieldGame
    {
        BattleResume recorded;
        BattleReplay showing,building,worker;
        Task<bool> seek;
        bool bothSides=true;
        internal bool BothSides => bothSides;
        internal bool OnCourse => showing!=null;
        internal bool Seeking => building!=null;
        internal bool Scrubbing => draggedMoment && (OnCourse || Seeking);
        internal int SeekTick => building?.Through ?? Game.Ticks;
        internal int SeekGoal => building?.Target ?? 0;
        internal bool ShowProgress => Seeking && !Scrubbing && Timings.Wall-building.Requested>=500_000_000;
        internal string ReplayError { get; private set; }
        internal int ReplayPage=-1;
        internal bool CanWatch => recorded!=null && ReplayError==null;
        internal bool HasLastBattle => lastBattle?.Open!=null && loading==null;

        void CloseReplay()
        {
            if (building!=null) building.Cancelled=true;
            if (worker!=null) worker.Cancelled=true;
            StopFilm();
            (film,cutting)=(null,null);
            draggedMoment=false;
            showing=building=worker=null;
            recorded=null;
            ReplayPage=-1;
            ReplayError=null;
            bothSides=true;
        }

        void LeaveCourse()
        {
            StopFilm();
            draggedMoment=false;
            ReplayPage=-1;
            if (Seeking)
            {
                building.Cancelled=true;
                building=null;
                if (AtTitle) recorded=null;
                return;
            }
            showing=null;
            Minimal=false;
            way=MenuTime=aftermath=remainder=0;
            soloPaused=false;
            soloSpeed=1;
            Rig.Halt();
            hud.ResetMenuFocus();
        }

        // Any moment of a finished solo battle can be taken over while somebody there can still fight. A Short War
        // battle has had its say in the war.
        internal bool WarReplay => recorded?.War is { Solo:false };
        internal bool CanFight => OnCourse && !Seeking && !Filming && !Lan.Active && !WarReplay &&
            Game.Winner==0 && !Game.Own.Beaten;

        // The finished battle, its result and the saves stay as they are.
        void FightFromHere()
        {
            if (!CanFight) return;
            soloPaused=true;
            Resume(showing.Branch(Rig.Focus,Rig.Span,Rig.Bearing));
        }

        void SwitchView()
        {
            bothSides=!bothSides;
            if (OnCourse) View.RevealEnemies=bothSides;
        }

        void ToggleReplay()
        {
            if (Seeking) LeaveCourse();
            if (showing.Finished) WatchBattle();
            else soloPaused=!soloPaused;
        }

        void WatchBattle()
        {
            if (Menu==Panel.Main && HasLastBattle)
            {
                // Rebuild the report first when it wasn't this session's battle.
                recorded=lastBattle.Open;
                BeginSeek(recorded.Tick,null,false);
            }
            else if (Menu==Panel.Report && CanWatch) BeginSeek(0,null,true);
        }

        void WatchTurn(int which)
        {
            if (which==BattleReport.ByFight && Report.Fight is { } fight) BeforeEvent(fight.tick,fight.dearest.At);
            else if (which>=0)
            {
                var change=Report.Handovers[which];
                BeforeEvent(change.Tick,change.At);
            }
            else
            {
                var town=Game.Map.Layout.towns[Report.Town];
                BeforeEvent(Report.End,new Vector2(town.x,town.y));
            }
        }

        void WatchMark(int index)
        {
            var mark=Report.Marks[index];
            BeforeEvent(mark.tick,mark.at);
        }

        void BeforeEvent(int tick,Vector2 at) => BeginSeek(tick-10*Production.TicksPerSecond,at,true);

        void SeekCourse(int tick)
        {
            if (!OnCourse && !Seeking) { Review?.Seek(tick); return; }
            if (draggedMoment)
            {
                if (building!=null) building.Cancelled=true;
                return;
            }
            if (OnCourse && tick==Game.Ticks)
            {
                if (Seeking) LeaveCourse();
                soloPaused=true;
                return;
            }
            BeginSeek(tick,null,false);
        }

        void BeginSeek(int tick,Vector2? at,bool play)
        {
            if (building!=null) building.Cancelled=true;
            // What the film has prepared stops where it is, and whatever lies further on goes on from there.
            if (worker!=null) worker.Cancelled=true;
            ReplayPage=-1;
            ReplayError=null;
            building=new BattleReplay(recorded,tick,at,play);
        }

        // A battle is laid out beside the drawing thread. Only that one can load, so it first resolves every Unity
        // resource the rules read. A saved match opened from the title may use armies the camp hasn't loaded yet.
        static void Fetch(MatchRules rules)
        {
            for (int i=0;i<rules.TeamCount;i++)
            {
                var army=rules.FactionFor(MatchRules.SideAt(i));
                Architecture.ServiceCover("Command",army);
                Emplacement.Exit(army);
                foreach (var unit in Profile.Orders)
                    if (!unit.Human && unit.Serves(army)) VehicleLibrary.For(unit,army).LoadPlates();
            }
        }

        static Task<Skirmish> Raise(Vale land,MatchRules rules,int seed,Battlefield ground,ShortWar.Opening opening)
        {
            Fetch(rules);
            return Beside(()=>opening==null ? new Skirmish(land,rules,seed,ground) :
                opening.Build(land,rules,seed,ground,out opening.Veterans));
        }

        // Works something out while the pictures go on. The web has only the one thread.
        internal static Task<T> Beside<T>(System.Func<T> work) =>
#if UNITY_WEBGL && !UNITY_EDITOR
            Task.FromResult(work());
#else
            Task.Run(work);
#endif

        void ReplayFailed()
        {
            if (OnCourse) LeaveCourse();
            StopFilm();
            ReplayError="Replay stopped. The battle no longer matches the recording.";
            if (AtTitle) recorded=null;
        }

        void FinishSeek()
        {
            // One running job and one replaceable request. Never queue a chain of obsolete jumps.
            if (seek is { IsCompleted:false }) return;
            if (seek!=null)
            {
                if (seek.IsFaulted) Debug.LogException(seek.Exception);
                bool ok=seek.Status==TaskStatus.RanToCompletion && seek.Result;
                seek=null;
                if (!ok && worker==building && Seeking && !building.Cancelled)
                {
                    worker=building=null;
                    ReplayFailed();
                    return;
                }
                if (!ok) worker=null;
            }
            if (!Seeking || draggedMoment) return;
            if (building.Cancelled) { building=null; return; }
            var result=building;
            if (worker!=result)
            {
                var previous=worker;
                var land=layout?.Id==recorded.Map ? layout : Vale.Load(recorded.Map);
                Fetch(recorded.Rules);
                worker=result;
                var ground=film?.Record?.StartingGround;
                seek=Task.Run(()=>result.Rebuild(land,previous,ground));
                return;
            }
            worker=building=null;
            bool opening=AtTitle;
            district=recorded.Map;
            loading=PresentReplay(result,opening).GetEnumerator();
            hud.SetOut(recorded.Rules,false,false);
            SetRoot(Panel.Loading);
            AudioListener.pause=true;
        }

        IEnumerable<object> PresentReplay(BattleReplay result,bool opening)
        {
            var focus=Rig.Focus;
            float span=Rig.Span,bearing=Rig.Bearing,speed=soloSpeed;
            bool watching=OnCourse;
            var previous=showing;
            Review=null;
            showing=null;
            foreach (var frame in BuildBattle(recorded.Rules,null,rebuilt:result.Match)) yield return frame;
            // A battle opened from the title was decided long ago: its page is not held back.
            if (opening) { Conclude(); holdLeft=0; yield break; }
            if (film?.Record is {} fought) Game.BattleEvents.NameAfter(fought.BattleEvents);
            SetRoot(Panel.Report);
            // BuildBattle has removed the old view, audio and report listeners.
            if (previous!=null)
            {
                previous.Match.Fault=null;
                worker=previous;
            }
            showing=result;
            way=closingAir=0;
            soloPaused=!result.Play || result.Finished;
            soloSpeed=watching ? speed : 1;
            View.RevealEnemies=Filming || bothSides;
            Minimal=true;
            Rig.EndCampShot();
            if (result.Focus is Vector2 place) Rig.Center(place,fieldZoom:true);
            else if (watching) Rig.Restore(focus,span,bearing);
            SetPhase(Game.Seconds);
        }

        (float,bool,long) ReplayClock(float dt,int through=int.MaxValue)
        {
            long start=Timings.Cpu;
            bool stop=soloPaused || Seeking || Scrubbing || dt==0;
            float elapsed=stop ? 0 : dt*MatchSpeed;
            remainder+=elapsed;
            int before=Game.Ticks;
            if (!stop && remainder>=Skirmish.Step)
            {
                if (!showing.Advance(Mathf.Min((int)(remainder/Skirmish.Step),through-before)))
                {
                    ReplayFailed();
                    return (0,true,start);
                }
                remainder=Mathf.Clamp(remainder-(Game.Ticks-before)*Skirmish.Step,0,Skirmish.Step);
                if (showing.Finished) { soloPaused=true; remainder=0; }
            }
            StepsThisFrame=Game.Ticks-before;
            SetPhase(Game.Seconds+remainder);
            return (elapsed,stop,start);
        }
    }
}
