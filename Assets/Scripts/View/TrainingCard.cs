using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        // The lane below the resource counters stays clear of the score,
        // radio traffic, orders drawer and selection even on the compact HUD.
        void TrainingCard()
        {
            var training=play.Training;
            if (!training.Available || play.Minimal || play.Modal || ExpandedMap || ResearchOpen || play.House!=null) return;
            if (training.Finished)
            {
                var line=new Rect(12,BarHeight+12,354,40);
                PanelPlate(line,ink);
                Text("Training complete. Keep playing.",line.x+14,line.center.y,18,calm,Type.Heavy);
                return;
            }
            if (!training.Active) return;
            var box=new Rect(12,BarHeight+12,354,132);
            int step=training.Current;
            PanelPlate(box,ink);
            Block(box.x,box.y,3,box.height,amber);
            float x=box.x+14,y=box.y;
            Text(training.Title(step),x,y+21,20,white,Type.Heavy,max:209);
            Code(Join("TRAINING  ",Pair(step+1,training.Count)),box.xMax-13,y+22,amber,12,Align.Right);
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
                Text(training.Detail(i),x+246,cy,17,current?white:quiet,max:box.width-580);
                string status=skipped ? "Skipped" : training.Complete(i) ? "Done" :
                    current ? training.Progress(i) ?? "Next" : null;
                Text(status,box.xMax-15,cy,16,color,Type.Heavy,Align.Right,max:302);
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
