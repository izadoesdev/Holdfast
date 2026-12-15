using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal bool ResearchOpen;
        internal Tech? ResearchFocus;
        string discipline;
        static readonly string rewardHelp=$"Enemy losses earn {ResearchNode.PersonPoints} RP per person and {ResearchNode.VehiclePoints} per vehicle.";

        internal void SelectResearch(ResearchNode study,bool follow=false)
        {
            discipline=study.Branch;
            ResearchFocus=follow ? study.Id : null;
        }

        // Each leaf gets a lane. Its ancestors sit halfway between their
        // outermost children. Compute the geometry once from the catalogue.
        sealed class StudyPath
        {
            internal readonly ResearchNode Node;
            internal readonly List<StudyPath> Children=new();
            internal readonly int Columns=1, Rows, Count=1;

            internal StudyPath(ResearchNode node)
            {
                Node=node;
                foreach (var study in ResearchNode.Tree)
                {
                    if (study.Requires!=node.Id) continue;
                    var path=new StudyPath(study);
                    Children.Add(path);
                    Columns=Mathf.Max(Columns,1+path.Columns);
                    Rows+=path.Rows;
                    Count+=path.Count;
                }
                if (Rows==0) Rows=1;
            }

            // Everything below an unfinished prerequisite is locked.
            internal void Tally(Force f,ref int done,ref int ready)
            {
                var status=f.Status(Node);
                if (status==StudyState.Ready) ++ready;
                if (status!=StudyState.Learned) return;
                ++done;
                foreach (var child in Children) child.Tally(f,ref done,ref ready);
            }
        }

        readonly List<StudyPath> disciplines=new();

        void ResearchTree()
        {
            if (disciplines.Count==0)
                foreach (var study in ResearchNode.Tree)
                    if (!study.Requires.HasValue) disciplines.Add(new StudyPath(study));
            var field=new Rect(0,0,w-Side,h);
            Shade(field,new Color32(8,18,24,244),new Color32(7,16,21,249),true);
            Hitbox(field,Action.Research,id:-1);
            float width=Mathf.Min(1180,field.width-40);
            float height=Mathf.Min(768,h-104);
            var page=new Rect(field.center.x-width/2,(h+78-height)/2,width,height);
            Hitbox(page,Action.Block);

            var force=Game.Company;
            RiverMark(page.x,page.y+7);
            Text("Research",page.x+62,page.y+24,44,white,Type.Heavy);
            Text(rewardHelp,page.x,page.y+64,17,paper,max:width-508);
            var lab=new Rect(page.xMax-492,page.y+6,306,62);
            ResearchLab(lab,force.HasLab);
            float end=page.xMax-70;
            Code(Phrase("{0} RP",force.ResearchPoints),end,page.y+24,amber,28,Align.Right);
            Text("Available",end,page.y+57,17,paper,align:Align.Right);
            var close=new Rect(page.xMax-44,page.y+5,44,44);
            ToolIcon(close,15,Action.Research,"Close research   U or Esc");
            Border(close,steel);
            Code("ESC",close.center.x,page.y+64,quiet,11,Align.Center);

            var active=disciplines[0];
            discipline??=active.Node.Branch;
            foreach (var branch in disciplines)
                if (branch.Node.Branch==discipline) active=branch;
            float titleY=page.y+110;
            Icon(Insignia(active.Node.Subject),page.x,titleY-14,28,amber);
            Text(discipline,page.x+39,titleY,26,white,Type.Heavy);
            float rule=page.x+50+Length(discipline,26,Type.Heavy);
            if (ResearchFocus is Tech target && force.Learned(target)) ResearchFocus=null;
            Tech? next=ResearchFocus is Tech goal ? force.NextStudy(goal) : null;
            if (force.ActiveStudy is ResearchNode running)
            {
                var job=new Rect(page.xMax-482,titleY-21,482,42);
                Block(rule,titleY,job.x-rule-16,1,steel);
                StudyProgress(job,running);
            }
            else if (ResearchFocus is Tech desired)
            {
                // Selecting a locked unit shows the price and time of the
                // whole remaining path, including any intermediate studies.
                var unlock=ResearchNode.For(desired);
                var plan=force.StudyPlan(desired);
                var route=Join(unlock.Name,Phrase("   /   {0} RP   /   ",plan.Cost),Minutes(plan.Work)," study");
                if (plan.Elapsed>plan.Work)
                    route=Join(route,"   /   ",Minutes(plan.Elapsed),force.HasLab?" with lab income":" from lab opening");
                Text(route,page.xMax,titleY,18,ice,Type.Heavy,Align.Right,max:page.xMax-rule-10);
            }
            else Block(rule,titleY,page.xMax-rule,1,steel);

            var tree=new Rect(page.x,page.y+146,width,height-196);
            float gap=Mathf.Clamp(tree.width/active.Columns*.115f,17,34);
            float column=(tree.width+gap)/active.Columns;
            float row=(tree.height+14)/active.Rows;
            DrawPath(active,tree.x,tree.y,column,row,gap,next);

            float y=page.yMax-18;
            Block(page.x,y-21,width,1,steel);
            bool paused=play.Paused;
            Icon(paused?14:13,page.x,y-8,16,paused?amber:ice);
            Text(paused?"Paused":"Battle in progress",page.x+23,y,16,paused?amber:paper,Type.Heavy);
            string feedback=play.Message;
            if (feedback==null && next is Tech upcoming && force.ActiveStudy?.Id!=upcoming)
                feedback=upcoming==ResearchFocus ? Join("Next study   ",ResearchNode.For(upcoming).Name) :
                    Join(ResearchNode.For(ResearchFocus.Value).Name,"   /   Next study   ",ResearchNode.For(upcoming).Name);
            Text(feedback ?? (paused?"Space to resume":"Space to pause"),page.xMax,y,16,
                feedback==null?quiet:paper,align:Align.Right,max:page.width-180);
        }

        void StudyProgress(Rect r,ResearchNode job)
        {
            var f=Game.Company;
            bool paused=play.Paused || !f.HasLab;
            var color=paused?amber:ice;
            var cancel=new Rect(r.xMax-148,r.y,148,r.height);
            bool hot=Hitbox(cancel,Action.CancelResearch,"Cancel this study and recover all research points");
            Shade(cancel,hot?raised:slate,slate);
            Border(cancel,hot?accent:steel);
            Icon(15,cancel.x+9,cancel.center.y-9,18,hot?accent:quiet);
            Text(Phrase("Cancel   +{0} RP",job.Cost),cancel.x+34,cancel.center.y,16,hot?white:paper,Type.Heavy,max:cancel.width-41);

            float right=cancel.x-18;
            string status=!f.HasLab ? "Lab offline" : paused ? "Paused" : "Studying";
            Text(status,r.x,r.center.y-4,16,color,Type.Heavy,max:82);
            Text(job.Name,r.x+90,r.center.y-4,18,white,Type.Heavy,max:right-r.x-156);
            Code(Minutes(f.StudySecondsLeft),right,r.center.y-4,color,17,Align.Right);
            Block(r.x,r.yMax-6,right-r.x,4,steel);
            Block(r.x,r.yMax-6,(right-r.x)*f.StudyProgress,4,color);
        }

        void ResearchBranches(Rect area)
        {
            var f=Game.Company;
            float pitch=area.height/disciplines.Count;
            bool compact=pitch<43;
            var r=new Rect(area.x,area.y,area.width,pitch);
            foreach (var branch in disciplines)
            {
                var node=branch.Node;
                int done=0, ready=0;
                branch.Tally(f,ref done,ref ready);
                bool on=node.Branch==discipline;
                bool hot=Hitbox(r,Action.ResearchBranch,id:(int)node.Id);
                var color=on?amber:hot?white:paper;
                if (hot || on) Shade(r,hot?raised:slate,ink);
                if (on) Block(r.x,r.y,3,r.height,amber);
                Block(r.x,r.yMax-1,r.width,1,Fade(steel,.5f));
                float y=r.center.y;
                float size=Mathf.Clamp(pitch-7,18,30);
                Icon(Insignia(node.Subject),r.x+23-size/2,y-size/2,size,color);
                float left=r.x+46;
                float start=compact?r.x+165:left;
                float dx=(r.xMax-75-start)/branch.Count;
                Text(node.Branch,left,compact?y:y-7,compact?17:19,color,Type.Heavy,max:compact?start-left-6:r.width-121);
                for (int i=0;i<branch.Count;i++)
                    Block(start+i*dx,compact?y-2:y+8,dx-2,4,i<done?calm:steel);
                if (f.ActiveStudy?.Branch==node.Branch)
                    Code(Minutes(f.StudySecondsLeft),r.xMax-10,y,ice,15,Align.Right);
                else if (ready>0) Text(Phrase("{0} ready",ready),r.xMax-10,y,16,amber,Type.Heavy,Align.Right);
                else Code(Pair(done,branch.Count),r.xMax-10,y,done==branch.Count?calm:quiet,14,Align.Right);
                r.y+=pitch;
            }
        }

        void DrawPath(StudyPath path,float x,float y,float column,float row,float gap,Tech? next)
        {
            var box=new Rect(x,y+(path.Rows-1)*row/2,column-gap,row-14);
            float top=y;
            foreach (var child in path.Children)
            {
                float to=top+(child.Rows*row-14)/2;
                var line=Game.Company.Learned(path.Node.Id)?calm:quiet;
                float mid=box.xMax+gap/2;
                Block(box.xMax,box.center.y-1,gap/2+1,2,line);
                Block(mid-1,Mathf.Min(box.center.y,to),2,Mathf.Abs(to-box.center.y),line);
                Block(mid-1,to-1,gap/2-2,2,line);
                var point=new Vector2(x+column-3,to);
                Stroke(point+new Vector2(-6,5),point,2,line);
                Stroke(point+new Vector2(-6,-5),point,2,line);
                DrawPath(child,x+column,top,column,row,gap,next);
                top+=child.Rows*row;
            }
            StudyCard(box,path.Node,next==path.Node.Id);
        }

        void ResearchLab(Rect r,bool lab)
        {
            Assignment job=null;
            if (!lab)
                foreach (var work in Game.WorksInProgress)
                    if (work.Type==Works.Research) { job=work; break; }
            bool fieldLab=Game.Company.OpenCountry;
            bool build=!fieldLab && !lab && job==null;
            var plan=Blueprint.Of(Works.Research);
            bool hot=build && Hitbox(r,Action.Blueprint,id:(int)Works.Research);
            if (hot) hint=Game.BuildError(Works.Research) ?? plan.Description;
            Shade(r,raised,slate);
            Border(r,build?amber:steel);
            Portrait(Art(Works.Research).picture,r.x+3,r.y+1,60);
            Portrait(Art(Works.Relay).picture,r.x+32,r.y+1,60);
            float left=r.x+89;
            Text(fieldLab?"Main FOB research":build?"Build research lab":plan.Name,left,r.y+19,20,white,Type.Heavy);
            if (build)
            {
                Icon(11,left,r.y+36,15,amber);
                Text(Phrase("{0} supplies",plan.Cost),left+19,r.y+44,15,paper);
                Icon(12,left+90,r.y+36,15,ice);
                Text(Phrase("{0} people",plan.Staff),left+109,r.y+44,15,paper);
                var button=new Rect(r.xMax-47,r.y,47,r.height);
                Paint(button,hot?white:amber);
                Text("+",button.center.x,button.center.y,32,ink,Type.Heavy,Align.Center);
            }
            else if (fieldLab && !lab) Text("Paused until FOB retaken",left,r.y+44,15,amber,max:r.width-96);
            else
            {
                var state=lab?calm:amber;
                Dot(new Vector2(left+5,r.y+44),8,state);
                int seconds=Game.Company.LabSecondsLeft;
                Text(lab?Phrase("+1 RP in {0}s",seconds):WorkLabel(job),left+18,r.y+44,16,state,max:r.width-130);
                float progress=lab ? 1-seconds/(float)ResearchNode.LabSeconds : job.Progress;
                Block(r.x,r.yMax-3,r.width*progress,3,state);
            }
        }

        void StudyCard(Rect r,ResearchNode study,bool focus)
        {
            var f=Game.Company;
            var state=f.Status(study);
            bool learned=state==StudyState.Learned, ready=state==StudyState.Ready;
            bool locked=state==StudyState.Locked, running=state==StudyState.Studying;
            bool hot=Hitbox(r,Action.Study,id:(int)study.Id);
            bool paused=running && (!f.HasLab || play.Paused);
            var tone=learned?calm:ready||paused?amber:locked?quiet:ice;
            if (hot && locked)
                hint=Join("Requires ",ResearchNode.For(study.Requires.Value).Name,"   /   Click to highlight the next study");
            bool compact=r.width<195 || r.height<138;
            float stripHeight=compact?28:34;
            var strip=new Rect(r.x,r.yMax-stripHeight,r.width,stripHeight);
            var art=new Rect(r.x,r.y,r.width,r.height-stripHeight);
            Shade(art,hot?raised:slate,locked?slate:raised);
            float size=Mathf.Min(art.height,art.width*.57f);
            var subject=study.Subject;
            bool person=Profile.Roster[(int)subject].Human;
            int picture=study.Id switch
            {
                Tech.Reserves or Tech.ShelteredRest or Tech.Quarters=>Art(Works.Bunkhouse).picture,
                Tech.Signals or Tech.Relay=>Art(Works.Relay).picture,
                Tech.Survey or Tech.Dispensary or Tech.Distribution=>Art(Works.Outpost).picture,
                Tech.Ledgers or Tech.Handling or Tech.Warehouse or Tech.Pallets=>Art(Works.Depot).picture,
                Tech.Prefab or Tech.Recovery or Tech.BaseRadio or Tech.Scheduling or Tech.Annex=>Art(Works.ForwardBase).picture,
                Tech.Clinics or Tech.Ward or Tech.PublicWorks=>Art(Works.Clinic).picture,
                Tech.Sandbags=>Art(Works.Sandbags).picture,
                Tech.Barriers=>Art(Works.Wire).picture,
                Tech.Shoring=>Art(Works.Fortify).picture,
                Tech.Shelters=>Art(Works.Bunker).picture,
                Tech.HandTools=>Art(Works.Trench).picture,
                Tech.QuickLaunch or Tech.Sweep or Tech.Replacements or Tech.Drill or Tech.Standby or Tech.Patrol
                    or Tech.Apprentices or Tech.FirstAid or Tech.RollCalls or Tech.ReliefTraining=>Picture(subject),
                _=>person?Bust(subject):Picture(subject)
            };
            float x=art.xMax-size;
            for (int i=1;i<6;++i)
            {
                Block(x+size*i/6,art.y,1,art.height,Fade(steel,.23f));
                Block(x,art.y+art.height*i/6,size,1,Fade(steel,.23f));
            }
            Portrait(picture,x,art.y,size,locked && !hot?.72f:1);
            float inset=compact?9:12;
            float left=r.x+inset;
            float room=r.width-2*inset;
            float fade=Mathf.Min(art.height,compact?66:78);
            Shade(new Rect(r.x,art.yMax-fade,r.width,fade),Fade(ink,0),ink,true);
            float icon=compact?19:23;
            Icon(Insignia(subject),left,art.y+8,icon,tone);
            if (!learned)
            {
                var duration=Minutes(running?f.StudySecondsLeft:study.Seconds);
                Code(duration,left+icon+5,art.y+8+icon/2,running?ice:paper,compact?13:15);
            }
            Text(study.Name,left,art.yMax-(compact?34:40),compact?18:21,white,Type.Heavy,max:room);
            Text(study.Benefit,left,art.yMax-(compact?13:15),compact?15:17,locked?quiet:paper,max:room);
            var bar=ready ? hot?white:amber : learned ? new Color32(29,64,54,255) : ink;
            Paint(strip,bar);
            float y=strip.center.y;
            string label=state switch
            {
                StudyState.Learned => "Researched",
                StudyState.Ready => "Research",
                StudyState.Studying => paused?"Paused":"Studying",
                StudyState.Busy => "Lab busy",
                StudyState.Locked => "Locked",
                StudyState.NeedsLab => Game.Company.OpenCountry ? "Retake FOB" : "Lab required",
                _ => Phrase("Need {0} more",study.Cost-f.ResearchPoints)
            };
            if (learned)
            {
                var check=new Vector2(left+6,y+5);
                Stroke(check+new Vector2(-6,-6),check,3,tone);
                Stroke(check,check+new Vector2(11,-11),3,tone);
                left+=26;
            }
            else if (running)
            {
                Text(Percent(f.StudyProgress),r.xMax-inset,y,compact?13:15,ice,align:Align.Right);
                Block(r.x,r.yMax-3,r.width*f.StudyProgress,3,tone);
            }
            else
            {
                if (locked) { Padlock(left,y,quiet); left+=17; }
                Code(Phrase("{0} RP",study.Cost),r.xMax-inset,y,ready?ink:paper,compact?14:16,Align.Right);
            }
            Text(label,left,y,compact?15:17,ready?ink:tone,Type.Heavy,max:r.xMax-left-(learned?10:running?76:compact?54:64));
            Border(r,hot?white:focus?ice:ready||learned||running?tone:steel,focus||hot||running?2:1);
            if (focus)
            {
                Block(r.x-4,r.y-4,32,4,ice);
                Block(r.x-4,r.y-4,4,32,ice);
                Block(r.xMax-28,r.yMax,32,4,ice);
                Block(r.xMax,r.yMax-28,4,32,ice);
            }
        }

        void Padlock(float x,float y,Color32 tint)
        {
            Border(new Rect(x+2,y-7,8,9),tint,2);
            Block(x,y-2,12,9,tint);
            Block(x+5,y+1,2,4,ink);
        }
    }
}
