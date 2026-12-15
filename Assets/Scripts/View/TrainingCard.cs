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
            if (play.Minimal || play.Modal || ExpandedMap || ResearchOpen || !training.Available) return;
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
            float width=box.width*.38f;
            float row=box.height/training.Count;
            for (int i=0;i<training.Count;i++)
            {
                var r=new Rect(box.x,box.y+row*i,width,row-2);
                bool current=i==training.Current;
                if (current) Paint(r,slate);
                var color=current ? amber : training.Complete(i) ? calm : quiet;
                float cy=r.center.y;
                Code(Number(i+1),r.x+14,cy,color,15);
                Text(training.Title(i),r.x+46,cy,19,current?white:paper,Type.Heavy,max:width-150);
                string status=training.Skipped(i) ? "SKIPPED" : training.Complete(i) ? "DONE" : current ? "NEXT" : null;
                Code(status,r.xMax-15,cy,color,13,Align.Right);
            }
            float x=box.x+width+40,y=box.y;
            float space=box.xMax-x;
            Block(x-20,y,1,box.height,steel);
            Code(Join(Pair(training.Completed,training.Count),"   STEPS"),x,y+21,amber,14);
            Text(done?"Training complete":training.Title(training.Current),x,y+67,30,white,Type.Heavy,max:space);
            if (!done)
            {
                Text(training.Detail(training.Current),x,y+109,20,paper,max:space);
                Text(training.Progress(training.Current),x,y+141,18,ice,max:space);
            }
            if (!training.Available)
            {
                Text(Training.SoloOnly,x,box.yMax-35,19,quiet,max:space);
                return;
            }
            Text(play.AtTitle?"Start a solo Town Control battle against an Easy rival.":
                "Train in this battle under its current rules.",x,box.yMax-110,18,paper,max:space);
            Text("Skip any step or end training and resume later.",x,box.yMax-84,17,quiet,max:space);
            var primary=new Rect(x,box.yMax-52,space*.53f,50);
            if (done) Button(primary,"Replay training",Action.Training,true,1);
            else
            {
                Button(primary,training.Active || training.Completed>0?"Resume training":"Start training",Action.Training,true);
                if (training.Completed>0)
                    Button(new Rect(primary.xMax+16,primary.y,space-primary.width-16,50),"Replay from start",Action.Training,id:1);
            }
        }
    }
}
