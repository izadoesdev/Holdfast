using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal string OpeningTip => Game.Rules.Towns ? Game.Map.Layout.OpenCountry ?
            "Select infantry, then right-click a flag." : "Select infantry, then right-click a town." :
            "Select a squad and right-click to move.";

        internal bool ShowsTraining => !play.Minimal && !play.Modal && !play.Away && play.House==null &&
            !ResearchOpen && (!ExpandedMap || play.Training.ShowOnMap && !SupplyOpen);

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

        Rect TrainingBounds => new(12,BarHeight+12,354,play.Training.Finished?40:132);

        // The lane below the resource counters stays clear of the score,
        // radio traffic, orders drawer and selection even on the compact HUD.
        void TrainingCard()
        {
            var training=play.Training;
            if (!ShowsTraining) return;
            if (training.Finished)
            {
                var line=ExpandedMap ? new Rect(12,0,354,32) : TrainingBounds;
                PanelPlate(line,ink);
                Text(training.Confirmation,line.x+14,line.center.y,18,calm,Type.Heavy);
                return;
            }
            if (!training.Active) return;
            int step=training.Current;
            string label=Join("TRAINING  ",Pair(step+1,training.Count));
            if (ExpandedMap)
            {
                // MeasureChart leaves at least 39 px above the layer controls.
                var strip=new Rect(12,0,w-Side-24,32);
                PanelPlate(strip,ink);
                Code(label,strip.x+14,strip.center.y,amber);
                float column=(strip.width-160)*.5f;
                Text(training.Detail(step),strip.x+132,strip.center.y,16,paper,max:column);
                Text(training.Progress(step),strip.xMax-14,strip.center.y,15,ice,align:Align.Right,max:column);
                return;
            }
            var box=TrainingBounds;
            PanelPlate(box,ink);
            Block(box.x,box.y,3,box.height,amber);
            float x=box.x+14,y=box.y;
            Text(training.Title(step),x,y+21,20,white,Type.Heavy,max:209);
            Code(label,box.xMax-13,y+22,amber,12,Align.Right);
            Text(training.Detail(step),x,y+49,16,paper,max:box.width-26);
            Text(training.Progress(step),x,y+73,15,ice,max:box.width-26);
            StationButton(new Rect(x,y+91,132,30),"Skip step",Action.Training,2,paper);
            StationButton(new Rect(x+139,y+91,185,30),"End training",Action.Training,3,quiet);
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
            Text(done?"Replay starts the checklist over.":"Skip any step or end training and resume later.",
                x,bottom+25,18,quiet,max:box.width-470);
            var primary=new Rect(box.xMax-230,bottom,230,50);
            if (done) Button(primary,"Replay training",Action.Training,true,1);
            else
            {
                Button(primary,training.Active || training.Completed>0?"Resume training":"Start training",Action.Training,true);
                if (training.Completed>0)
                    Button(new Rect(primary.x-212,bottom,198,50),"Replay from start",Action.Training,id:1);
            }
        }
    }
}
