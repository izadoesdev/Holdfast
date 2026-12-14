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
        }

        readonly List<StudyPath> disciplines=new();

        void ResearchTree()
        {
            if (disciplines.Count==0)
                foreach (var study in ResearchNode.Tree)
                    if (!study.Requires.HasValue) disciplines.Add(new StudyPath(study));
            var field=new Rect(0,0,w-Side,h);
            Shade(field,new Color32(8,18,24,232),new Color32(7,16,21,247),true);
            Hitbox(field,Action.Research,id:-1);
            float width=Mathf.Min(1060,field.width-48);
            float height=Mathf.Min(694,h-112);
            var page=new Rect(field.center.x-width/2,(h+78-height)/2,width,height);
            Hitbox(page,Action.Block);

            var force=Game.Company;
            RiverMark(page.x,page.y+7);
            Text("Research",page.x+62,page.y+24,44,white,Type.Heavy);
            Text(rewardHelp,page.x,page.y+64,17,paper,max:width-544);
            var lab=new Rect(page.xMax-514,page.y+6,306,62);
            ResearchLab(lab,force.HasLab);
            float end=page.xMax-70;
            Code(Phrase("{0} RP",force.ResearchPoints),end,page.y+24,amber,28,Align.Right);
            Text("Available",end,page.y+57,17,paper,align:Align.Right);
            var close=new Rect(page.xMax-44,page.y+5,44,44);
            ToolIcon(close,15,Action.Research,"Close research   U or Esc");
            Border(close,steel);
            Code("ESC",close.center.x,page.y+64,quiet,11,Align.Center);

            var active=disciplines[0];
            float pitch=(width+5)/disciplines.Count;
            var tab=new Rect(page.x,page.y+92,pitch-5,58);
            foreach (var branch in disciplines)
            {
                bool on=branch.Node.Branch==(discipline ?? disciplines[0].Node.Branch);
                if (on) active=branch;
                BranchTab(tab,branch,on);
                tab.x+=pitch;
            }

            if (ResearchFocus is Tech target && force.Learned(target)) ResearchFocus=null;
            Tech? next=ResearchFocus is Tech goal ? force.NextStudy(goal) : null;
            var tree=new Rect(page.x,tab.yMax+26,width,height-230);
            float gap=active.Columns>3?30:42;
            float column=(tree.width+gap)/active.Columns;
            float row=(tree.height+22)/active.Rows;
            DrawPath(active,tree.x,tree.y,column,row,gap,next);

            float y=page.yMax-18;
            Block(page.x,y-21,width,1,steel);
            bool paused=play.Paused;
            Icon(paused?14:13,page.x,y-8,16,paused?amber:ice);
            Text(paused?"Paused":"Battle in progress",page.x+23,y,16,paused?amber:paper,Type.Heavy);
            string feedback=play.Message;
            if (next is Tech step)
                feedback=Join(ResearchNode.For(ResearchFocus.Value).Name,"   /   Next study   ",ResearchNode.For(step).Name);
            Text(feedback ?? (paused?"Space to resume":"Space to pause"),page.xMax,y,16,
                feedback==null?quiet:paper,align:Align.Right,max:page.width-180);
        }

        void BranchTab(Rect r,StudyPath branch,bool on)
        {
            var node=branch.Node;
            var f=Game.Company;
            int done=0;
            bool ready=false;
            foreach (var item in ResearchNode.Tree)
            {
                if (item.Branch!=node.Branch) continue;
                if (f.Learned(item.Id)) ++done;
                else if (f.Status(item)==StudyState.Ready) ready=true;
            }
            bool hot=Hitbox(r,Action.ResearchBranch,id:(int)node.Id);
            Paint(r,on||hot?raised:slate);
            var color=on?amber:hot?white:paper;
            Icon(Insignia(node.Subject),r.x+10,r.y+9,21,color);
            Text(node.Branch,r.x+37,r.y+19,18,color,Type.Heavy,max:r.width-43);
            Code(Pair(done,branch.Count),r.x+11,r.y+41,done==branch.Count?calm:quiet,12);
            if (ready) Text("Ready",r.xMax-11,r.y+41,14,amber,Type.Heavy,Align.Right);
            if (on) Block(r.x,r.yMax-3,r.width,3,amber);
        }

        void DrawPath(StudyPath path,float x,float y,float column,float row,float gap,Tech? next)
        {
            var box=new Rect(x,y+(path.Rows-1)*row/2,column-gap,row-22);
            float top=y;
            foreach (var child in path.Children)
            {
                float to=top+(child.Rows*row-22)/2;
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
            bool build=!lab && job==null;
            var plan=Blueprint.Of(Works.Research);
            bool hot=build && Hitbox(r,Action.Blueprint,id:(int)Works.Research);
            if (hot) hint=Game.BuildError(Works.Research) ?? plan.Description;
            Shade(r,raised,slate);
            Border(r,build?amber:steel);
            Portrait(Art(Works.Research).picture,r.x+3,r.y+1,60);
            Portrait(Art(Works.Relay).picture,r.x+32,r.y+1,60);
            float left=r.x+89;
            Text(build?"Build research lab":plan.Name,left,r.y+19,20,white,Type.Heavy);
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
            bool locked=state==StudyState.Locked;
            bool hot=Hitbox(r,Action.Study,id:(int)study.Id);
            var tone=learned?calm:ready?amber:locked?quiet:ice;
            bool compact=r.width<246;
            float stripHeight=compact?32:38;
            var strip=new Rect(r.x,r.yMax-stripHeight,r.width,stripHeight);
            var art=new Rect(r.x,r.y,r.width,r.height-stripHeight);
            Shade(art,hot?raised:slate,locked?slate:raised);
            float size=Mathf.Min(art.height,art.width*(compact?.62f:.45f));
            var subject=study.Subject;
            bool person=Profile.Roster[(int)subject].Human;
            int picture=person?Bust(subject):Picture(subject);
            float x=art.xMax-size;
            for (int i=1;i<6;++i)
            {
                Block(x+size*i/6,art.y,1,art.height,Fade(steel,.23f));
                Block(x,art.y+art.height*i/6,size,1,Fade(steel,.23f));
            }
            float top=compact ? art.y-4 : person?art.yMax-size:art.center.y-size/2;
            Portrait(picture,x,top,size,locked && !hot?.72f:1);
            float left=r.x+(compact?10:14);
            float cy=compact ? art.yMax-34 : art.center.y+4;
            float room=compact ? r.width-20 : x-left+4;
            if (compact)
                Shade(new Rect(r.x,art.yMax-70,r.width,70),Fade(ink,0),ink,true);
            Icon(Insignia(subject),left,compact?art.y+10:cy-45,25,tone);
            Text(study.Name,left,cy,compact?20:23,white,Type.Heavy,max:room);
            Text(study.Benefit,left,cy+(compact?21:27),17,locked?quiet:paper,max:room);
            var bar=ready ? hot?white:amber : learned ? new Color32(29,64,54,255) : ink;
            Paint(strip,bar);
            float y=strip.center.y;
            string label=state switch
            {
                StudyState.Learned => "Researched",
                StudyState.Ready => "Research",
                StudyState.Locked => compact?"Locked":Join("Requires ",ResearchNode.For(study.Requires.Value).Name),
                StudyState.NeedsLab => "Lab required",
                _ => Phrase("Need {0} more RP",study.Cost-f.ResearchPoints)
            };
            if (learned)
            {
                var check=new Vector2(left+6,y+5);
                Stroke(check+new Vector2(-6,-6),check,3,tone);
                Stroke(check,check+new Vector2(11,-11),3,tone);
                left+=26;
            }
            else
            {
                if (locked) { Padlock(left,y,quiet); left+=21; }
                Code(Phrase("{0} RP",study.Cost),r.xMax-11,y,ready?ink:paper,compact?14:16,Align.Right);
            }
            Text(label,left,y,locked?15:17,ready?ink:tone,Type.Heavy,max:r.xMax-left-(learned?10:compact?54:64));
            Border(r,hot?white:focus?ice:ready||learned?tone:steel,focus||hot?2:1);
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
