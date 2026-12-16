using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Local guidance only. A lesson observes the same field and command
    // receipts as the player, and never submits an order of its own.
    internal sealed class Training
    {
        enum Step { Look, Select, Move, Recruit, Build, Research, Reports, Capture, Done }
        const string Key="TrainingSteps";
        internal const string SoloOnly="Training is available in solo battles only.";
        readonly FieldGame play;
        int mask;
        bool running;
        float confirmationLeft;
        Step Lesson => (Step)Current;
        bool Towns => play.AtTitle || play.Game.Rules.Towns;

        internal bool Available => play.Lan.Stage==LanStage.Idle;
        internal bool Active => running && Available;
        internal bool Finished => confirmationLeft>0 && Available;
        internal string Confirmation => CompletionText(keepPlaying:true);
        internal string BattleResult { get; private set; }
        string CompletionText(bool keepPlaying) => mask>>16!=0 ? "Training ended with skipped steps." :
            keepPlaying ? "Training complete. Keep playing." : "Training complete.";
        internal bool ShowOnMap => Lesson is Step.Capture or Step.Done;
        internal int Count => (int)Step.Done;
        internal int Completed { get; private set; }
        internal int Current { get; private set; }
        internal bool Complete(int step) => (mask & 1<<step)!=0;
        internal bool Skipped(int step) => (mask & 1<<(step+16))!=0;

        internal Training(FieldGame play)
        {
            this.play=play;
            Read(SavedOptions.Read(Key,0));
        }

        void Read(int value)
        {
            mask=value;
            Completed=0;
            Current=Count;
            for (int i=0;i<Count;i++)
                if (Complete(i)) ++Completed;
                else if (Current==Count) Current=i;
        }

        void Save(int value)
        {
            Read(value);
            SavedOptions.Write(Key,mask);
            SavedOptions.Save();
        }

        internal void Clear()
        {
            End();
            Save(0);
        }

        internal void Start()
        {
            if (Active || !Available || Current==Count) return;
            running=true;
            focus=play.Rig.Focus;
            panned=zoomed=false;
            if (!Complete((int)Step.Select)) preselected.UnionWith(play.Selection);
        }

        internal void End(bool victory=false)
        {
            running=false;
            preselected.Clear();
            confirmationLeft=0;
            if (!victory || !Available) BattleResult=null;
        }

        internal void Skip()
        {
            if (Active) FinishStep(Lesson,skipped:true);
        }

        void FinishStep(Step step,bool skipped=false)
        {
            // Credit early actions once. Read keeps the first unfinished step current.
            int index=(int)step;
            if (Complete(index)) return;
            // The lower bits record progress, the upper bits distinguish skips.
            int prior=Current;
            Save(mask | 1<<index | (skipped ? 1<<(index+16) : 0));
            Debug.Assert(Complete(index) && (index==prior ? Current>prior : Current==prior),
                "Completing a later lesson must leave the first unfinished lesson active.");
            if (Current==Count)
            {
                running=false;
                BattleResult=CompletionText(keepPlaying:false);
                confirmationLeft=5;
            }
        }

        internal string Title(int step) => (Step)step switch
        {
            Step.Look => "Look around",
            Step.Select => "Select a unit",
            Step.Move => "Move your selection",
            Step.Recruit => "Recruit a squad",
            Step.Build => "Start construction",
            Step.Research => "Plan research",
            Step.Reports => "Read the radio log",
            Step.Capture => Towns ? "Take a flag" : "Take a base",
            _ => null
        };

        internal string Detail(int step) => (Step)step switch
        {
            Step.Look => "Pan with WASD. Zoom with the wheel or +/-.",
            Step.Select when Active && step==Current && play.First!=null => play.Selection.Count>1 ?
                "Click one unit to select it alone." : "Click empty ground, then select a unit.",
            Step.Select => "Click a friendly unit or press Tab for all.",
            Step.Move => "Right-click open ground to move there.",
            Step.Recruit => (step==Current && Active ? play.Display.RecruitDetail() : null) ??
                "Queue a squad from Recruit's Infantry tab.",
            Step.Build => play.Mode!=Tool.Build ? "Press T. Drag a short trench near your base." :
                play.Construction==Works.Trench ? "Drag a short trench near your base." : "Place this plan or press T for a trench.",
            Step.Research when Active && step==Current && play.Game.Own.ResearchComplete =>
                "Skip this step or resume in a new battle.",
            Step.Research => "Press U. Pick a study or Auto. U to close.",
            Step.Reports => "Press L to open the radio log.",
            Step.Capture => Towns ? "Select infantry and right-click a flag name." :
                "Select infantry and right-click an enemy base.",
            _ => null
        };

        internal string Progress(int step)
        {
            if (step!=Current || !Active) return null;
            if (play.Menu==Panel.Guide && play.Display.ExpandedMap && !ShowOnMap)
                return "Press M to close the map after resuming.";
            if (play.Mode!=Tool.Select && Lesson is Step.Select or Step.Move or Step.Capture)
                return "Press Esc to cancel the current tool.";
            var force=play.Game.Own;
            return Lesson switch
            {
                Step.Look => panned ? "Pan done. Zoom next." : zoomed ? "Zoom done. Pan next." : "Home returns to base",
                Step.Select => play.First==null ? "No units selected" : "Change your selection",
                Step.Move => play.Selection.Exists(play.Game.CanOrder) ? "Ready to move" : "Press Tab to select available units.",
                Step.Recruit => play.Display.RecruitProgress(),
                Step.Build => play.Mode==Tool.Build ? "Place the order when the preview is green." :
                    "Z opens Build. You can also fortify a house.",
                Step.Research when force.ResearchComplete => "All studies complete in this battle.",
                Step.Research => force.HasLab ? "Lab ready" : force.OpenCountry ?
                    "Retake your main base to run studies." : "Queue now. Build a lab with Z to begin.",
                Step.Reports => play.CanVisit ? "N visits an urgent report" : "Show opens a report's location.",
                Step.Capture => CaptureProgress(),
                _ => null
            };
        }

        string CaptureProgress()
        {
            if (play.Paused) return "Press Space to resume capture.";
            if (!play.Selection.Exists(g=>g.Stats.Human && play.Game.CanOrder(g)))
            {
                if (play.Display.ExpandedMap) return "Press M to close the map and select infantry.";
                return play.VehiclesOnly ? "Vehicles alone can't capture. Add infantry." : "Select available infantry first.";
            }
            if (!play.Display.ExpandedMap) return "Press M to open the map.";
            return Towns ? "Keep infantry there until you hold the flag." : "Keep infantry there until the base is taken.";
        }

        bool panned,zoomed;
        Vector2 focus;
        readonly HashSet<Group> preselected=new();

        // Removal by the field is not a selection made by the player.
        internal void SelectionPruned(Group group) => preselected.Remove(group);

        bool HoldsObjective()
        {
            var game=play.Game;
            if (Towns)
            {
                for (int i=0;i<game.Towns.Count;i++)
                    if (game.Towns[i].Owner==game.Viewer) return true;
            }
            else
            {
                var sites=game.Foe.Sites;
                for (int i=0;i<sites.Count;i++)
                    if (sites[i].Type==Works.ForwardBase && play.View.ShowsSite(sites[i]) && play.View.RivalSiteTaken(i))
                        return true;
            }
            return false;
        }

        internal void Update()
        {
            if (Finished && play.Display.ShowsTraining) confirmationLeft-=Time.unscaledDeltaTime;
            if (!Active || play.Menu!=Panel.Field || play.Game.Winner==-play.Game.Viewer) return;
            if (play.Display.Dispatches) FinishStep(Step.Reports);
            if (!Complete((int)Step.Select))
            {
                if (play.First==null) preselected.Clear();
                else if (!preselected.SetEquals(play.Selection)) FinishStep(Step.Select);
            }
            if (Lesson==Step.Look)
            {
                var rig=play.Rig;
                panned|=rig.Steered && rig.Focus!=focus;
                zoomed|=rig.ManuallyZoomed;
                focus=rig.Focus;
                if (panned && zoomed) FinishStep(Step.Look);
            }
            if (Lesson==Step.Capture && HoldsObjective()) FinishStep(Step.Capture);
        }

        internal void VisitedReport()
        {
            if (Active) FinishStep(Step.Reports);
        }

        internal void Accepted(in BattleOrder order)
        {
            var force=play.Game.Own;
            switch (order.Kind)
            {
                case Request.Move when order.Unit.Order==Intent.Move && play.Selection.Contains(order.Unit):
                    FinishStep(Step.Move);
                    break;
                case Request.Recruit: FinishStep(Step.Recruit); break;
                case Request.Commission or Request.Convert or Request.Fortify: FinishStep(Step.Build); break;
                case Request.Study when force.ActiveStudy!=null || force.PlannedStudies.Count>0:
                case Request.Auto when force.AutoResearch:
                    FinishStep(Step.Research);
                    break;
            }
        }
    }
}
