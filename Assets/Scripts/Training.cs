using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Local guidance only. A lesson observes the same field and command
    // receipts as the player, and never submits an order of its own.
    internal sealed class Training
    {
        internal enum Step { Look, Select, Move, Recruit, Build, Reports, Capture, Done }
        internal const int FindSquad=4, RetrySkipped=5, ViewObjective=6;
        const string Key="TrainingSteps";
        internal const string SoloOnly="Training is available in solo battles only.";
        readonly FieldGame play;
        int mask;
        bool running;
        float confirmationLeft;
        internal Step Lesson => (Step)Current;
        bool Towns => play.AtTitle || play.Game.Rules.Towns;

        internal bool Available => play.Lan.Stage==LanStage.Idle;
        internal bool Active => running && Available;
        internal bool Finished => confirmationLeft>0 && Available;
        internal string Confirmation => HasSkipped ? "Skipped steps saved. Retry from F1 → Training." :
            Towns ? "Training complete. Hold towns to score." : "Training complete. Keep playing.";
        internal string BattleResult { get; private set; }
        internal bool HasSkipped => mask>>16!=0;
        internal bool LearningBuild => Active && Lesson==Step.Build;
        internal int Count => (int)Step.Done;
        internal int Completed { get; private set; }
        internal int Current { get; private set; }
        // Leave a gap so old saves keep the same bits for radio and capture.
        const int RetiredStep=5;
        static int Bit(int step) => 1<<(step<RetiredStep ? step : step+1);
        internal bool Complete(int step) => (mask & Bit(step))!=0;
        internal bool Skipped(int step) => (mask & (Bit(step)<<16))!=0;

        internal Training(FieldGame play)
        {
            this.play=play;
            Read(SavedOptions.Read(Key,0) & ~((1<<RetiredStep) | (1<<(RetiredStep+16))));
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

        internal void Clear(bool skippedOnly=false)
        {
            End();
            Save(skippedOnly ? mask & ~(mask>>16) & 0xffff : 0);
        }

        internal void Start()
        {
            if (running || !Available || Current==Count) return;
            running=true;
            focus=play.Rig.Focus;
            Panned=Zoomed=false;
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
            int bit=Bit(index);
            Save(mask | bit | (skipped ? bit<<16 : 0));
            Debug.Assert(Complete(index) && (index==prior ? Current>prior : Current==prior),
                "Completing a later lesson must leave the first unfinished lesson active.");
            if (Current==Count)
            {
                running=false;
                BattleResult=HasSkipped ? "Training ended with skipped steps." : "Training complete.";
                confirmationLeft=5;
            }
        }

        internal string Title(int step) => (Step)step switch
        {
            Step.Look => "Move the camera",
            Step.Select => "Pick a squad",
            Step.Move => "Give a move order",
            Step.Recruit => "Recruit a squad",
            Step.Build => "Draw a trench",
            Step.Reports => "Check the radio",
            Step.Capture => Towns ? "Control a town" : play.Game.Rules.Mode switch
            {
                BattleMode.Breakthrough=>"Open a route",
                BattleMode.Holdout=>"Bring a group home",
                _=>"Take headquarters"
            },
            _ => null
        };

        internal string Detail(int step) => (Step)step switch
        {
            Step.Look => "Pan with WASD. Zoom with the wheel or + / −.",
            Step.Select => "Click a squad badge or open the stacked Units icon.",
            Step.Move => Towns ? "Right-click a town beside the score." : "Right-click open ground near your squad.",
            Step.Recruit => "Press R for Infantry, then 1 for a squad.",
            Step.Build => "Press T and drag near your base. Release on green.",
            Step.Reports => "Press L to open Radio.",
            Step.Capture => Towns ? Town.CaptureRule :
                play.Game.Rules.ObjectiveFor(play.Game.Viewer,play.Game.Map.Layout),
            _ => null
        };

        internal string Progress(int step)
        {
            if (step!=Current || !Active) return null;
            if (play.Display.ExpandedMap && Lesson==Step.Look)
                return "Press M to return to the field.";
            if (play.Mode!=Tool.Select && Lesson is Step.Select or Step.Move or Step.Capture)
                return "Press Esc to cancel the current tool.";
            return Lesson switch
            {
                Step.Look => Panned ? "Pan complete. Zoom next." : Zoomed ? "Zoom complete. Pan next." : "Home returns to base.",
                Step.Select => HasUnit ? "You can click the same squad again." : "Combat infantry can take and hold ground.",
                Step.Move => HasUnit ? "The dotted line shows your order." : "Select an available unit first.",
                Step.Recruit => play.Display.RecruitProgress(),
                Step.Build => play.Mode==Tool.Build && play.Construction==Works.Trench ?
                    "Drag on clear ground. Esc cancels." : "Your excavator digs it for free.",
                Step.Reports => "Click a report with a grid reference to go there.",
                Step.Capture => play.Paused ? "Space resumes the battle." : "Support can defend. Combat infantry capture.",
                _ => null
            };
        }

        internal bool HasUnit
        {
            get
            {
                foreach (var unit in play.Selection)
                    if (play.Game.CanOrder(unit) && (Lesson==Step.Move || unit.Stats.Human)) return true;
                return false;
            }
        }

        // Choose from the player's roster. A later roll call can remove the suggestion.
        internal Group SuggestedSquad()
        {
            Group available=null;
            int target=Lesson==Step.Capture && Towns ? Flag().index : -1;
            foreach (var unit in play.Game.OwnDesk.Units)
            {
                if (!unit.Stats.Human || unit.ReportedAt<0 || !play.Game.CanOrder(unit)) continue;
                if (target>=0 && Committed(unit,play.Game.Towns[target])) continue;
                if (unit.Role==Role.Line && !unit.Busy) return unit;
                if (available==null || available.Busy && !unit.Busy) available=unit;
            }
            return available;
        }

        internal static bool Committed(Group unit,Town town) => unit.Stats.Human && unit.Ready &&
            unit.Riding==null && town.Contains(unit.Pending || unit.EnRoute ? unit.Destination : unit.Position);

        // Follow a player's actual destination before suggesting an unclaimed town.
        // Only public capture state and friendly order receipts are visible here.
        internal bool Claiming(Town town) =>
            Lesson==Step.Capture && !town.Contested && play.View.Observe(town).Claim is { Receding:false } claim &&
            claim.Claimant==play.Game.Viewer;

        internal (int index,Group moving) Flag()
        {
            var game=play.Game;
            var towns=game.Towns;
            int best=-1;
            Group moving=null;
            for (int i=0;i<towns.Count;i++)
            {
                var town=towns[i];
                if (town.Owner==game.Viewer) continue;
                if (Lesson==Step.Capture)
                {
                    if (Claiming(town) || play.View.Observe(town).Held(game.Viewer)>0) return (i,null);
                    if (moving!=null) continue;
                    foreach (var unit in game.OwnDesk.Units)
                        if (unit.Stats.Human && game.CanOrder(unit) && unit.Order==Intent.Move &&
                            (unit.Pending || unit.EnRoute) && town.Contains(unit.Destination))
                        {
                            moving=unit;
                            best=i;
                            break;
                        }
                }
                if (moving!=null) continue;
                if (best<0 || !town.Contested && towns[best].Contested ||
                    town.Contested==towns[best].Contested && town.Owner==0 && towns[best].Owner!=0) best=i;
            }
            return (best,moving);
        }

        internal bool Panned { get; private set; }
        internal bool Zoomed { get; private set; }
        Vector2 focus;
        readonly HashSet<Group> preselected=new();

        // A deliberate tap can pick the same squad we started with.
        internal void Picked(Group group)
        {
            if (Active && HasUnit) preselected.Remove(group);
        }

        // Boarding replaces the selected passengers with their transport.
        internal void SelectionPruned(Group group)
        {
            if (preselected.Remove(group) && group.Riding is Group vehicle && play.Game.CanOrder(vehicle))
                preselected.Add(vehicle);
        }

        bool SelectionChanged()
        {
            // Selection holds each squad once, regardless of selection order.
            if (preselected.Count!=play.Selection.Count) return true;
            foreach (var unit in play.Selection)
                if (!preselected.Contains(unit)) return true;
            return false;
        }

        bool HoldsObjective()
        {
            var game=play.Game;
            if (game.Rules.Mode==BattleMode.Holdout) return game.Evacuated>0;
            if (game.Rules.Mode==BattleMode.Breakthrough) return game.RouteOpen;
            if (!Towns) return play.View.RivalSiteTaken(0);
            var towns=game.Towns;
            for (int i=0;i<towns.Count;i++) if (towns[i].Income==game.Viewer) return true;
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
                else if (SelectionChanged() && HasUnit) FinishStep(Step.Select);
            }
            if (Lesson==Step.Look)
            {
                var rig=play.Rig;
                Panned|=rig.Steered && rig.Focus!=focus;
                Zoomed|=rig.ManuallyZoomed;
                focus=rig.Focus;
                if (Panned && Zoomed) FinishStep(Step.Look);
            }
            if (Lesson==Step.Capture && HoldsObjective()) FinishStep(Step.Capture);
        }

        internal void VisitedReport()
        {
            if (Active) FinishStep(Step.Reports);
        }

        // Regroup also issues Move requests. Only a destination chosen by the player counts.
        internal void Moved()
        {
            if (Active) FinishStep(Step.Move);
        }

        internal void Accepted(in BattleOrder order)
        {
            switch (order.Kind)
            {
                case Request.Recruit when order.Value==(int)Role.Line: FinishStep(Step.Recruit); break;
                case Request.Commission when order.Value==(int)Works.Trench: FinishStep(Step.Build); break;
            }
        }
    }
}
