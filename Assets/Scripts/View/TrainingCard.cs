using UnityEngine;
using Lesson = Siltline.Training.Step;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal string OpeningTip => Game.Rules.Towns ? Game.Map.Layout.OpenCountry ?
            "Select infantry, then right-click a flag." : "Select infantry, then right-click a town." :
            "Select a squad and right-click to move.";

        internal bool ShowsTraining => !play.Minimal && !play.Modal && !play.Away && play.House==null &&
            !ResearchOpen && !SupplyOpen;

        internal string RecruitDetail()
        {
            var unit=Profile.Orders[(int)Role.Line];
            var quote=RecruitQuote(unit);
            return Join(Game.Own.UnitName(unit)," · ",OrderCost(quote.price,quote.staff)," · 1 slot");
        }

        internal string RecruitProgress()
        {
            var unit=Profile.Orders[(int)Role.Line];
            var quote=RecruitQuote(unit);
            var check=quote.result;
            if (check.Shortage)
            {
                int gain=check.Missing==MissingResource.Personnel?Game.Own.NextRecruits:Game.Own.NextStores;
                string arrival=Game.Sites[0].Lost?"Retake main FOB":play.Paused?"Space to resume":
                    DeliveryTiming.hold ?? Join(Phrase("+{0} in ",gain),Minutes(Game.Inbound.Remaining));
                return Join(check.Error," · ",arrival);
            }
            if (!check.Success) return check.Error;
            if (play.Mode==Tool.Build) return "Press Esc to cancel placement.";
            if (OpenPanel==Action.Support) return "Click Recruit for Infantry.";
            if (OpenPanel!=Action.Recruit) return "Press R for Recruit · Infantry.";
            if (Cards[0].Id!=(int)Role.Line) return "Choose Infantry under the map.";
            string name=Game.Own.UnitName(unit);
            string order=Join("Press 1 to queue ",name);
            return Game.Personnel==quote.staff ? Join(order," · Uses all people") : order;
        }

        Rect TrainingBounds => new(12,BarHeight+12,354,play.Training.Finished?48:156);

        // Reuse the real, visible control. These corner marks never claim a click.
        bool GuideMark(Action action,int id=0)
        {
            for (int i=hits.Count-1;i>=0;i--)
            {
                var hit=hits[i];
                if (action==Action.TownLabel && !ExpandedMap && i>=fieldHits) continue;
                if (hit.action!=action || hit.id!=id || HitIndex(hit.rect.center,true)!=i) continue;
                var box=Grow(hit.rect,3);
                for (int corner=0;corner<4;corner++)
                {
                    float x=(corner&1)==0 ? box.x : box.xMax;
                    float y=(corner&2)==0 ? box.y : box.yMax;
                    float dx=(corner&1)==0 ? 1 : -1,dy=(corner&2)==0 ? 1 : -1;
                    var tip=new Vector2(x,y);
                    var across=new Vector2(x+dx*9,y);
                    var down=new Vector2(x,y+dy*9);
                    Stroke(tip,across,5,ink);
                    Stroke(tip,down,5,ink);
                    Stroke(tip,across,3,amber);
                    Stroke(tip,down,3,amber);
                }
                return true;
            }
            return false;
        }

        // The button can navigate, equip a tool or pause. Only the player's
        // own selection, orders and their actual results can finish a lesson.
        (string task,string hint,string button,Action action,int id) LessonPrompt()
        {
            var training=play.Training;
            var lesson=training.Lesson;
            string clock=play.Paused ? "Resume   Space" : "Pause   Space";
            var status=training.Progress(training.Current);
            if (play.Mode!=Tool.Select && lesson is Lesson.Select or Lesson.Move or Lesson.Capture)
                return ("Return to unit orders.",status,"Cancel tool",Action.Back,0);
            if (ExpandedMap && lesson is not (Lesson.Move or Lesson.Capture))
                return (training.Title(training.Current),"Press M to return to the field.","Close map",Action.Chart,0);

            switch (lesson)
            {
                case Lesson.Look:
                    string goal=Game.Rules.Towns ? "Lead your infantry to a flag." : "Lead your infantry to a rival base.";
                    return (training.Panned ? "Scroll over the field or press + / −." :
                        training.Zoomed ? "Hold W, A, S or D to pan." : goal,
                        play.Paused ? "Give orders now. Space restarts the clock." : "Pause at any time to plan your orders.",
                        clock,Action.Pause,0);
                case Lesson.Recruit:
                    var quote=RecruitQuote(Profile.Orders[(int)Role.Line]);
                    bool infantry=OpenPanel==Action.Recruit && Tab==2;
                    if (quote.result.Shortage && play.Paused)
                    {
                        GuideMark(Action.Pause);
                        return ("Resume to let the delivery arrive.",status,clock,Action.Pause,0);
                    }
                    if (!infantry)
                    {
                        bool open=OpenPanel==Action.Recruit;
                        if (open) GuideMark(Action.Tab,2);
                        else GuideMark(Action.Recruit);
                        return (open ? "Choose the Infantry tab." : "Open Recruit to add more infantry.",
                            status,"Open infantry",Action.Tab,2);
                    }
                    if (quote.result.Success) GuideMark(Action.Buy,(int)Role.Line);
                    return (RecruitDetail(),status,clock,Action.Pause,0);
                case Lesson.Build:
                    if (play.Mode==Tool.Build && play.Construction==Works.Trench)
                    {
                        bool drawing=play.Dragging || play.Linking;
                        string action=play.Linking ? "Click the far end of the trench." : play.Dragging ?
                            "Draw a short line across open ground." : "Drag on clear ground near your base.";
                        string cue=drawing && play.Invalid!=null ? play.Invalid : play.Linking ?
                            "Backspace clears the first point." : drawing ? status : "Follow the example or choose your own line.";
                        return (action,cue,"Find base",Action.LocateBase,0);
                    }
                    if (OpenPanel!=Action.Build) GuideMark(Action.Build);
                    else if (Tab!=1) GuideMark(Action.Tab,1);
                    else GuideMark(Action.Blueprint,(int)Works.Trench);
                    return ("Press T or choose Build → Defence → Trench.",
                        "A trench gives infantry cover for no supplies.","Plan trench   T",Action.Trench,0);
                case Lesson.Research:
                    if (Game.Own.ResearchComplete)
                        return ("Choose Skip step to keep going.",status,clock,Action.Pause,0);
                    GuideMark(Action.Research);
                    return ("Open Research and choose a study.",status,"Research   U",Action.Research,0);
                case Lesson.Reports:
                    GuideMark(Action.Traffic);
                    return ("Open Radio to check your orders.",status,"Open radio   L",Action.Traffic,0);
            }

            return OrderPrompt(status);
        }

        (string task,string hint,string button,Action action,int id) OrderPrompt(string status)
        {
            var training=play.Training;
            var lesson=training.Lesson;
            bool take=lesson==Lesson.Capture;
            bool choose=lesson==Lesson.Select || !training.HasUnit;
            if (!choose && !take && (!Game.Rules.Towns || play.VehiclesOnly))
                return ("Right-click open ground to move.",play.VehiclesOnly && Game.Rules.Towns ?
                    "Vehicles can move but cannot take flags." : status,"Find selection",Action.Frame,0);

            if (Game.Rules.Towns && lesson!=Lesson.Select)
            {
                var (index,moving)=training.Flag();
                if (index>=0)
                {
                    var town=Game.Towns[index];
                    bool claiming=take && town.Claimant==Game.Viewer && !town.Receding;
                    if (claiming || moving!=null || !choose)
                    {
                        bool marked=GuideMark(Action.TownLabel,index);
                        string task=claiming ? Join("Hold ",town.Name," with infantry.") :
                            moving!=null ? Join(moving.Call," → ",town.Name) :
                            marked || ExpandedMap ? Join("Right-click ",town.Name," to move there.") : Join("Open Map to find ",town.Name,".");
                        string tip=town.Contested ? "Contested. Reinforce or try a free flag." :
                            claiming ? Join(TownState(town),"   ·   Keep infantry inside the circle.") :
                            moving!=null ? moving.Pending ? "Order sent. Wait for the radio reply." : "En route. Keep infantry there on arrival." :
                            town.Owner!=0 ? "Clear the rival flag, then hold it for 20s." : "Hold the circle for 20s to earn 1 point/s.";
                        if (play.Paused && (claiming || moving!=null))
                        {
                            GuideMark(Action.Pause);
                            return (task,"Press Space to let the battle continue.","Resume   Space",Action.Pause,0);
                        }
                        // Right-clicking a real town sends a move order. Help only frames it.
                        if (claiming || moving!=null || marked || ExpandedMap)
                            return (task,tip,claiming || moving!=null ? "Watch flag" : "View flag",Action.Training,Training.ViewObjective);
                        GuideMark(Action.Chart);
                        return (task,tip,"Open map   M",Action.Chart,0);
                    }
                }
                else if (!choose) return ("Right-click open ground to move.",status,"Find selection",Action.Frame,0);
            }
            if (choose)
            {
                var squad=training.SuggestedSquad();
                if (squad==null)
                    return ("Recruit infantry to take ground.","Look for a squad with people available.","Open infantry",Action.Tab,2);
                if (lesson==Lesson.Select && play.First==squad && play.Selection.Count==1)
                    return ("Click empty ground, then pick a unit.",status,"Find squad",Action.Training,Training.FindSquad);
                bool marked=GuideMark(ExpandedMap ? Action.Group : Action.Unit,squad.Id);
                string tip=take && play.VehiclesOnly ? "Only infantry can hold the objective." :
                    marked ? "Click the gold-marked badge to select." : "Find squad brings its badge into view.";
                return (Join("Select ",squad.Call,"."),tip,"Find squad",Action.Training,Training.FindSquad);
            }
            return ("Right-click the rival base with infantry.",play.Paused ? status : "Hold it without opposition for 20 seconds.",
                "Find rival base",Action.Training,Training.ViewObjective);
        }

        void TrainingCard()
        {
            var training=play.Training;
            if (!ShowsTraining || !(training.Active || training.Finished)) return;
            var box=ExpandedMap ? new Rect(12,0,w-Side-24,32) : TrainingBounds;
            PanelPlate(box,ink);
            float x=box.x+14,y=box.y;
            if (training.Finished)
            {
                Block(box.x,y,3,box.height,calm);
                Text(training.Confirmation,x,box.center.y,17,calm,Type.Heavy,max:box.width-28);
                return;
            }
            int step=training.Current;
            var cue=LessonPrompt();
            string count=Pair(step+1,training.Count);
            if (ExpandedMap)
            {
                // The header leaves 39 px above the layer controls.
                Code(count,x,box.center.y,amber,14);
                float width=(box.width-226)*.5f;
                Text(cue.task,x+47,box.center.y,17,white,Type.Heavy,max:width);
                Text(cue.hint,x+57+width,box.center.y,16,ice,max:width);
                StationButton(new Rect(box.xMax-136,y+2,130,28),cue.button,cue.action,cue.id,amber);
                return;
            }

            Block(box.x,y,3,box.height,amber);
            Text(training.Title(step),x,y+23,22,white,Type.Heavy,max:209);
            Code(Join("TRAINING  ",count),box.xMax-14,y+23,amber,13,Align.Right);
            float span=box.width-28;
            float segment=(span+4)/training.Count;
            for (int i=0;i<training.Count;i++)
                Block(x+i*segment,y+43,segment-4,4,i==step ? amber : training.Skipped(i) ? quiet : training.Complete(i) ? calm : steel);

            Text(cue.task,x,y+67,18,white,Type.Heavy,max:span);
            if (training.Lesson==Lesson.Look)
            {
                void Key(float left,string keys,string verb,bool done)
                {
                    Paint(new Rect(left,y+84,85,24),done?calm:slate);
                    Text(keys,left+42,y+96,15,done?ink:amber,Type.Heavy,Align.Center);
                    Text(done?"Done":verb,left+94,y+96,16,done?calm:paper,Type.Heavy);
                }
                Key(x,"W A S D","Pan",training.Panned);
                Key(x+159,"Wheel   + / −","Zoom",training.Zoomed);
            }
            else Text(cue.hint,x,y+95,16,ice,max:span);
            var help=new Rect(x,y+116,142,30);
            bool hot=Hitbox(help,cue.action,training.Lesson==Lesson.Look ? cue.hint : null,cue.id);
            Paint(help,hot?white:amber);
            Text(cue.button,help.center.x,help.center.y,16,ink,Type.Heavy,Align.Center,max:help.width-10);
            TextLink(new Rect(help.xMax+4,help.y,78,30),"Skip step",Action.Training,2,paper,"Retry skipped steps from F1 → Training");
            TextLink(new Rect(help.xMax+82,help.y,102,30),"End training",Action.Training,3,quiet,"Keep your progress for later");
        }

        internal void TrainingPage(Rect box)
        {
            var training=play.Training;
            bool done=training.Current==training.Count;
            float x=box.x,y=box.y;
            string summary=!training.Available ? Training.SoloOnly : play.AtTitle ?
                "Start a solo Town Control battle against an Easy rival." : "Train in this battle under its current rules.";
            Text(summary,x,y+15,20,paper,Type.Heavy,max:box.width-190);
            Code(Join(Pair(training.Completed,training.Count),"   STEPS"),box.xMax,y+15,amber,15,Align.Right);

            const float statusWidth=328;
            float pitch=(box.height-111)/training.Count;
            for (int i=0;i<training.Count;i++)
            {
                var row=new Rect(x,y+42+i*pitch,box.width,pitch-2);
                bool current=i==training.Current;
                bool skipped=training.Skipped(i);
                if (current) Paint(row,slate);
                else Block(x,row.y,box.width,1,steel);
                var color=current ? amber : training.Complete(i) && !skipped ? calm : quiet;
                float cy=row.center.y;
                if (current) Block(x,row.y,3,row.height,amber);
                Code(Number(i+1),x+17,cy,color,15);
                Text(training.Title(i),x+48,cy,19,current?white:paper,Type.Heavy,max:188);
                Text(training.Detail(i),x+246,cy,17,current?white:quiet,max:box.width-278-statusWidth);
                string status=skipped ? "Skipped" : training.Complete(i) ? "Done" :
                    current ? training.Progress(i) ?? "Next" : null;
                Text(status,box.xMax-15,cy,16,color,Type.Heavy,Align.Right,max:statusWidth);
            }
            if (!training.Available) return;
            float bottom=box.yMax-50;
            Text(done && training.HasSkipped ? "Retry keeps the steps you finished." : done ? "Replay starts all eight steps again." : "You can end training and resume later.",
                x,bottom+25,18,quiet,max:box.width-470);
            var primary=new Rect(box.xMax-230,bottom,230,50);
            if (done)
            {
                Button(primary,"Replay training",Action.Training,!training.HasSkipped,1);
                if (training.HasSkipped)
                    Button(new Rect(primary.x-212,bottom,198,50),"Retry skipped",Action.Training,true,Training.RetrySkipped);
            }
            else
            {
                Button(primary,training.Active || training.Completed>0?"Resume training":"Start training",Action.Training,true);
                if (training.Completed>0)
                    Button(new Rect(primary.x-212,bottom,198,50),"Replay from start",Action.Training,id:1);
            }
        }
    }
}
