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
            BeginStep();
        }

        internal void End(bool victory=false)
        {
            running=false;
            confirmationLeft=0;
            if (!victory || !Available) BattleResult=null;
        }

        internal void Skip()
        {
            if (Active) Advance(true);
        }

        void Advance(bool skipped=false)
        {
            // The lower bits record progress, the upper bits distinguish skips.
            Save(mask | 1<<Current | (skipped ? 1<<(Current+16) : 0));
            if (Current<Count) BeginStep();
            else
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
            Step.Select => "Click a friendly unit or press Tab for all.",
            Step.Move => "Right-click open ground to move there.",
            Step.Recruit => (step==Current && Active ? play.Display.RecruitDetail() : null) ??
                "Queue a squad from Recruit's Infantry tab.",
            Step.Build => play.Mode==Tool.Build && play.Construction==Works.Trench ?
                "Drag a short trench near your base." : "Press T and drag a short trench near your base.",
            Step.Research => "Press U. Pick a study or Auto. U to close.",
            Step.Reports => "Press L to open the radio log.",
            Step.Capture => Towns ? "Select infantry and right-click a flag name." :
                "Select infantry and right-click an enemy base.",
            _ => null
        };

        internal string Progress(int step)
        {
            if (step!=Current || !Active) return null;
            var force=play.Game.Own;
            return Lesson switch
            {
                Step.Look => panned ? "Pan done. Zoom next." : zoomed ? "Zoom done. Pan next." : "Home returns to base",
                Step.Select => play.First==null ? "No units selected" : "Change your selection",
                Step.Move => play.First==null ? "Select a unit first" : "Ready to move",
                Step.Recruit => play.Display.RecruitProgress(),
                Step.Build => play.Mode==Tool.Build ? "Place the order when the preview is green." :
                    "Z opens Build. You can also fortify a house.",
                Step.Research => force.HasLab ? "Lab ready" : force.OpenCountry ?
                    "Retake your main base to run studies." : "Queue now. Build a lab with Z to begin.",
                Step.Reports => play.Display.Dispatches ? "Close and reopen with L" : "N visits an urgent report",
                Step.Capture => CaptureProgress(),
                _ => null
            };
        }

        string CaptureProgress()
        {
            if (play.Paused) return "Press Space to resume capture.";
            if (play.VehiclesOnly) return "Vehicles alone can't capture. Add infantry.";
            if (!play.Display.ExpandedMap) return "Press M to open the map.";
            return Towns ? "Keep infantry there until you hold the flag." : "Keep infantry there until the base is taken.";
        }

        bool panned,zoomed,logOpen;
        Vector2 focus;
        int first,selected;

        void BeginStep()
        {
            switch (Lesson)
            {
                case Step.Look:
                    focus=play.Rig.Focus;
                    panned=zoomed=false;
                    break;
                case Step.Select:
                    first=play.First?.Id ?? -1;
                    selected=play.Selection.Count;
                    break;
                case Step.Reports: logOpen=play.Display.Dispatches; break;
            }
        }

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
            switch (Lesson)
            {
                case Step.Look:
                    var rig=play.Rig;
                    panned|=rig.Steered && rig.Focus!=focus;
                    zoomed|=rig.ManuallyZoomed;
                    focus=rig.Focus;
                    if (panned && zoomed) Advance();
                    break;
                case Step.Select:
                    if (play.First==null) first=-1;
                    else if (first!=play.First.Id || selected!=play.Selection.Count) Advance();
                    break;
                case Step.Reports:
                    if (!logOpen && play.Display.Dispatches) Advance();
                    logOpen=play.Display.Dispatches;
                    break;
                case Step.Capture:
                    if (HoldsObjective()) Advance();
                    break;
            }
        }

        internal void VisitedReport()
        {
            if (Active && Lesson==Step.Reports) Advance();
        }

        internal void Accepted(in BattleOrder order)
        {
            var force=play.Game.Own;
            bool done=Lesson switch
            {
                Step.Move => order.Kind==Request.Move && order.Unit.Order==Intent.Move && play.Selection.Contains(order.Unit),
                Step.Recruit => order.Kind==Request.Recruit,
                Step.Build => order.Kind is Request.Commission or Request.Convert or Request.Fortify,
                Step.Research => order.Kind==Request.Study && (force.ActiveStudy!=null || force.PlannedStudies.Count>0)
                    || order.Kind==Request.Auto && force.AutoResearch,
                _ => false
            };
            if (done) Advance();
        }
    }
}
