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
        float finishedUntil;
        Step Lesson => (Step)Current;
        bool Towns => play.AtTitle || play.Game.Rules.Towns;

        internal bool Available => play.Lan.Stage==LanStage.Idle;
        internal bool Active => running && Available;
        internal bool Finished => finishedUntil>0 && Available && Time.unscaledTime<finishedUntil;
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

        internal void End()
        {
            running=false;
            finishedUntil=0;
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
                finishedUntil=Time.unscaledTime+5;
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
            Step.Select => "Click a blue unit or press Tab to select all.",
            Step.Move => "Right-click open ground to move there.",
            Step.Recruit => "Press R for Infantry, then 1 for a squad.",
            Step.Build => "Press T and drag a short trench near your base.",
            Step.Research => "Press U, then click a study or turn on Auto.",
            Step.Reports => "Press L to open the radio log.",
            Step.Capture => Towns ? "Select infantry, press M and right-click a flag." :
                "Select infantry, press M and right-click a base.",
            _ => null
        };

        internal string Progress(int step)
        {
            if (step!=Current || !Active) return null;
            var game=play.Game;
            return Lesson switch
            {
                Step.Look => panned ? "Pan done. Zoom next." : zoomed ? "Zoom done. Pan next." : "Home returns to base",
                Step.Select => play.First==null ? "No units selected" : "Change your selection",
                Step.Move => play.First==null ? "Select a unit first" : "Ready to move",
                Step.Recruit => RecruitProgress(game),
                Step.Build => play.Mode==Tool.Build ? "Place the order when the preview is green." : "Z also opens Build",
                Step.Research => game.Company.HasLab ? "Lab ready" : game.Company.OpenCountry ?
                    "Retake your main base to run studies." : "Queue now. Build a lab with Z to begin.",
                Step.Reports => play.Display.Dispatches ? "Close and reopen with L" : "N visits an urgent report",
                Step.Capture => play.Paused ? "Press Space to resume capture" : countText,
                _ => null
            };
        }

        int delivery=-1;
        string deliveryText;
        string RecruitProgress(Skirmish game)
        {
            if (game.Count+game.Company.Reserved>=game.Slots) return "Build a forward base to add unit slots.";
            if (game.Personnel>=DeliverySchedule.FirstRecruits && game.Supplies>=game.Company.UnitCost(Role.Line))
                return play.Display.Keys && play.Display.Tab==2 ? "Press 1 to queue the squad." : "Personnel and supplies ready";
            if (play.Paused) return "Press Space to resume";
            if (delivery!=game.Inbound.Remaining)
            {
                delivery=game.Inbound.Remaining;
                deliveryText=$"Next delivery in {delivery}s";
            }
            return deliveryText;
        }

        bool panned,zoomed,logOpen;
        Vector2 focus;
        float span;
        int first,selected,held;
        string countText;

        void BeginStep()
        {
            switch (Lesson)
            {
                case Step.Look:
                    focus=play.Rig.Focus;
                    span=play.Rig.Span;
                    panned=zoomed=false;
                    break;
                case Step.Select:
                    first=play.First?.Id ?? -1;
                    selected=play.Selection.Count;
                    break;
                case Step.Reports: logOpen=play.Display.Dispatches; break;
                case Step.Capture: SetHeld(Held()); break;
            }
        }

        int Held()
        {
            var game=play.Game;
            int n=0;
            if (Towns)
            {
                for (int i=0;i<game.Towns.Count;i++) if (game.Towns[i].Owner>0) ++n;
            }
            else
            {
                for (int i=0;i<game.Rival.Sites.Count;i++)
                    if (game.Rival.Sites[i].Type==Works.ForwardBase && play.View.RivalSiteTaken(i)) ++n;
            }
            return n;
        }

        void SetHeld(int n)
        {
            held=n;
            countText=Towns ? $"{n} / {play.Game.Towns.Count} flags held" : $"{n} enemy bases taken";
        }

        internal void Update()
        {
            if (!Active || play.Menu!=Panel.Field) return;
            switch (Lesson)
            {
                case Step.Look:
                    var rig=play.Rig;
                    panned|=rig.Steered && rig.Focus!=focus;
                    zoomed|=!Mathf.Approximately(rig.Span,span);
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
                    int now=Held();
                    if (now>held) Advance();
                    else if (now!=held) SetHeld(now);
                    break;
            }
        }

        internal void VisitedReport()
        {
            if (Active && Lesson==Step.Reports) Advance();
        }

        internal void Accepted(in BattleOrder order)
        {
            var game=play.Game;
            var force=game.Company;
            bool done=Lesson switch
            {
                Step.Move => order.Kind==Request.Move && order.Unit.Order==Intent.Move && play.Selection.Contains(order.Unit),
                Step.Recruit => order.Kind==Request.Recruit && force.Queue.Count>0 && force.Queue[^1].Ticket==force.LastTicket,
                Step.Build => order.Kind is Request.Commission or Request.Convert && game.WorksInProgress.Count>0,
                Step.Research => order.Kind==Request.Study && (force.ActiveStudy!=null || force.PlannedStudies.Count>0)
                    || order.Kind==Request.Auto && force.AutoResearch,
                _ => false
            };
            if (done) Advance();
        }
    }
}
