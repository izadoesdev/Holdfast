using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal bool ResearchOpen;
        internal Tech? ResearchFocus;
        internal ResearchNode DisplayedStudy { get; private set; }
        const int StudyPageInset=46;
        (int index,Tech? goal) studyAnchor;
        int studyFirst,studySlots=1;
        string discipline;
        Rect? hoveredStudy;
        static readonly string rewardHelp=$"Enemy losses earn {ResearchNode.PersonPoints} RP per person and {ResearchNode.VehiclePoints} per vehicle.";

        internal void SelectResearch(ResearchNode study,bool follow=false)
        {
            discipline=study.Branch;
            ResearchFocus=follow ? study.Id : null;
        }

        internal void OpenStudies()
        {
            studyAnchor=default;
            var f=Game.Own;
            if ((f.ActiveStudy??f.NextProject) is ResearchNode item) SelectResearch(item,true);
        }

        internal void ShowStudy(ResearchNode item,bool first=false)
        {
            SelectResearch(item,true);
            // A LAN guest waits on the last page until the host confirms the goal.
            studyAnchor=first ? (0,null) : (int.MaxValue,item.Id);
        }

        internal void PageStudies(int step) => studyAnchor=(studyFirst+step*studySlots,null);

        internal (int first,int slots) StudyWindow(float span,int count)
        {
            // Keep the remove and priority targets fixed when paging becomes necessary.
            const int cardWidth=225;
            studySlots=Mathf.Max(1,Mathf.FloorToInt((span-2*StudyPageInset)/cardWidth));
            // Starting a prerequisite shifts the remaining studies one slot left.
            if (studyAnchor.goal is Tech goal)
            {
                var study=ResearchNode.For(goal);
                int index=Game.Own.StudyIndex(study);
                if (index>=0) studyAnchor.index=index;
                else if (Game.Own.ActiveStudy==study || Game.Own.Learned(goal)) studyAnchor=default;
                else if (studyAnchor.index!=int.MaxValue) studyAnchor.goal=null;
            }
            studyFirst=Mathf.Clamp(studyAnchor.index,0,Mathf.Max(0,count-1))/studySlots*studySlots;
            return (studyFirst,studySlots);
        }

        // Each leaf gets a lane. Its ancestors sit halfway between their
        // outermost children. Compute the geometry once from the catalogue.
        sealed class StudyPath
        {
            internal readonly ResearchNode Node;
            internal readonly List<StudyPath> Children=new();
            internal readonly int Columns=1, Rows, Count=1;

            internal StudyPath(ResearchNode node,Force force)
            {
                Node=node;
                foreach (var study in force.StudyOptions)
                {
                    if (force.Prerequisite(study)!=node.Id) continue;
                    var path=new StudyPath(study,force);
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
                if (status==StudyState.Ready && f.PlannedStudies.Count==0) ++ready;
                if (status!=StudyState.Learned) return;
                ++done;
                foreach (var child in Children) child.Tally(f,ref done,ref ready);
            }
        }

        readonly List<StudyPath> disciplines=new();

        Profile StudySubject(ResearchNode study)
        {
            var role=study.Subject;
            if (!Game.Own.FreeTowns) return Profile.Roster[(int)role];
            return role switch
            {
                Role.AFV => Profile.FieldBus,
                Role.Tank => Profile.Roster[(int)Role.Warden],
                Role.Sniper => Profile.Roster[(int)Role.Drone],
                _ => Profile.Roster[(int)role]
            };
        }

        void ResearchTree()
        {
            var force=Game.Own;
            if (disciplines.Count==0)
                foreach (var study in force.StudyOptions)
                    if (!force.Prerequisite(study).HasValue) disciplines.Add(new StudyPath(study,force));
            var field=new Rect(0,0,w-Side,h);
            Shade(field,new Color32(8,18,24,244),new Color32(7,16,21,249),true);
            Hitbox(field,Action.Research,id:-1);
            float width=Mathf.Min(1180,field.width-40);
            float top=objectiveBounds.yMax;
            float height=Mathf.Min(830,h-top-10);
            var page=new Rect(field.center.x-width/2,(h+top-10-height)/2,width,height);
            Hitbox(page,Action.Block);

            var active=disciplines[0];
            discipline??=active.Node.Branch;
            foreach (var branch in disciplines)
                if (branch.Node.Branch==discipline) active=branch;
            var lab=new Rect(page.xMax-476,page.y+2,306,62);
            Icon(Insignia(StudySubject(active.Node).Family),page.x,page.y+6,30,amber);
            Text(Join(discipline," research"),page.x+40,page.y+21,30,white,Type.Heavy,max:lab.x-page.x-56);
            bool learning=play.Training.LearningResearch, accepted=play.Training.ResearchQueued;
            if (learning || accepted)
            {
                string cue=accepted ? "Step complete   ·   U to return to the field" :
                    force.ResearchComplete ? "Press U, then choose Skip step." : "Training   ·   You can queue without a lab.";
                Text(cue,page.x,page.y+52,17,accepted?calm:amber,Type.Heavy,max:lab.x-page.x-12);
            }
            else Text(rewardHelp,page.x,page.y+52,16,paper,max:lab.x-page.x-12);
            ResearchLab(lab,force.HasLab);
            float end=page.xMax-70;
            Text(Phrase("{0} RP",force.ResearchPoints),end,page.y+24,28,amber,Type.Mono,Align.Right,.22f,max:end-lab.xMax-6);
            Text("Available",end,page.y+57,17,paper,align:Align.Right);
            var close=new Rect(page.xMax-44,page.y+5,44,44);
            ToolIcon(close,15,Action.Research,"Close research   U or Esc");
            Border(close,accepted?calm:steel,accepted?2:1);
            Code(accepted?"U":"ESC",close.center.x,page.y+64,accepted?calm:quiet,accepted?14:11,Align.Center);

            if (ResearchFocus is Tech target && force.Learned(target)) ResearchFocus=null;
            ResearchNode suggestion=null;
            if (learning && force.PlannedStudies.Count==0)
            {
                var first=ResearchFocus is Tech focus ? ResearchNode.For(focus) : active.Node;
                if (!force.Learned(first.Id) && first!=force.ActiveStudy) suggestion=first;
            }
            ResearchPlan(new Rect(page.x,page.y+74,width,98),force,suggestion);
            var tree=new Rect(page.x,page.y+186,width,height-232);
            float gap=Mathf.Clamp(tree.width/active.Columns*.115f,17,34);
            float column=(tree.width+gap)/active.Columns;
            float row=(tree.height+14)/active.Rows;
            hoveredStudy=null;
            DrawPath(active,tree.x,tree.y,column,row,gap,ResearchFocus??suggestion?.Id);

            float y=page.yMax-18;
            Block(page.x,y-21,width,1,steel);
            bool paused=play.Paused;
            Icon(paused?14:13,page.x,y-8,16,paused?amber:ice);
            Text(paused?"Paused":"Battle in progress",page.x+23,y,16,paused?amber:paper,Type.Heavy);
            string feedback=play.Message ?? (ResearchFocus is Tech desired ? StudyForecast(force,desired) :
                "Choose a goal to add its required studies. RP is spent only when each study starts.");
            Text(feedback,page.xMax,y,16,paper,align:Align.Right,max:page.width-168);
        }

        string StudyForecast(Force f,Tech desired)
        {
            var plan=f.StudyPlan(desired);
            var label=Join("Total to ",ResearchNode.For(desired).Name,Phrase("   /   {0} RP   /   ",plan.Cost),TownTime(plan.Work));
            label=Join(label," work");
            if (plan.Elapsed==plan.Work) return label;
            return Join(label,"   /   ",TownTime(plan.Elapsed),f.HasLab?" with lab income":" from lab opening");
        }

        internal string StudyWait(Force f)
        {
            if (f.ActiveStudy!=null)
                return !f.HasLab ? f.OpenCountry ? "Retake FOB" : "Lab offline" : play.Paused ? "Paused" : null;
            if (f.StudyQueuePaused) return "Queue paused";
            if (!f.HasLab) return f.OpenCountry ? "Retake FOB" : "Lab needed";
            if (f.NextProject is ResearchNode next && next.Cost>f.ResearchPoints)
                return Phrase("Need {0} RP",next.Cost-f.ResearchPoints);
            return null;
        }

        void ResearchPlan(Rect box,Force f,ResearchNode suggestion)
        {
            PanelPlate(box,ink);
            var job=new Rect(box.x+10,box.y+5,Mathf.Min(600,box.width-292),40);
            DisplayedStudy=f.ActiveStudy;
            if (DisplayedStudy!=null) StudyProgress(job,DisplayedStudy);
            else if (f.NextProject is ResearchNode next)
            {
                int missing=Mathf.Max(0,next.Cost-f.ResearchPoints);
                Text(StudyWait(f)??"Ready",job.x+2,job.center.y,17,amber,Type.Heavy,max:119);
                Text(next.Name,job.x+132,job.center.y,19,white,Type.Heavy,max:job.width-272);
                if (f.StudyQueuePaused)
                    StationButton(new Rect(job.xMax-134,job.y,134,40),"Resume queue",Action.ResumeStudies,0,amber);
                else if (f.HasLab && missing>0)
                    Text(Join(TownTime(f.LabSecondsLeft+(missing-1)*ResearchNode.LabSeconds)," to fund"),
                        job.xMax,job.center.y,16,paper,Type.Heavy,Align.Right);
            }
            else
            {
                bool done=f.ResearchComplete;
                string status=done?"Research complete":StudyWait(f)??"Lab idle";
                float x=job.x+2;
                Text(status,x,job.center.y,18,done?calm:paper,Type.Heavy,max:job.xMax-x);
                if (!done)
                {
                    x+=Length(status,18,Type.Heavy)+12;
                    Text(play.Training.LearningResearch ? "Studies need a lab and RP. Auto can pick for you." :
                        "Select a study or use Auto.",x,job.center.y,17,paper,max:job.xMax-x);
                }
            }

            float right=box.xMax-10;
            var toggle=new Rect(right-98,box.y+5,98,40);
            Text("Auto picks lowest RP",toggle.x-12,toggle.center.y-9,15,paper,Type.Heavy,Align.Right);
            Text("after your queue",toggle.x-12,toggle.center.y+9,15,quiet,align:Align.Right);
            bool hot=Hitbox(toggle,Action.AutoResearch,"Your choices go first. Auto then picks the cheapest study, shortest first on ties.");
            Paint(toggle,f.AutoResearch?amber:hot?raised:slate);
            Text(f.AutoResearch?"Auto on":"Auto off",toggle.center.x,toggle.center.y,17,f.AutoResearch?ink:white,Type.Heavy,Align.Center);
            Border(toggle,hot?white:f.AutoResearch?amber:steel);
            Block(box.x+10,box.y+49,box.width-20,1,steel);
            var row=new Rect(job.x,box.y+54,box.width-20,39);
            var list=f.PlannedStudies;
            Text("Queue",row.x+2,row.y+10,17,white,Type.Heavy);
            Code(Number(list.Count),row.x+61,row.y+10,ice,14);
            if (list.Count==0)
            {
                Text("Empty",row.x+2,row.y+28,14,quiet);
                if (suggestion!=null)
                    Text(Join("Click ",suggestion.Name," to queue it.   On completion   →   ",suggestion.BenefitFor(f.Faction)),
                        row.x+95,row.center.y,18,ice,Type.Heavy,max:row.width-95);
                else if (!play.Training.ResearchQueued && (!play.Training.LearningResearch || !f.ResearchComplete))
                    Text("Pick any study. Its prerequisites will be added first.",row.x+95,row.center.y,16,paper);
                return;
            }
            Text(f.StudyQueuePaused || !f.HasLab ? "On resume" : "Est. finish",row.x+2,row.y+28,14,quiet,max:82);
            StationButton(new Rect(right-67,row.y,67,row.height),"Clear",Action.ClearStudies,0,paper,
                "Clear waiting studies and turn off auto. Current work continues.");
            float left=row.x+90;
            float span=right-75-left;
            var (first,slots)=StudyWindow(span,list.Count);
            if (first>0) StationButton(new Rect(left,row.y,38,row.height),"<",Action.StudyPage,-1,ice,"Previous studies");
            if (first+slots<list.Count) StationButton(new Rect(left+span-38,row.y,38,row.height),">",Action.StudyPage,1,ice,"Later studies");
            left+=StudyPageInset;
            float pitch=(span-2*StudyPageInset)/slots;
            bool compact=Scale<1;
            for (int i=0;i<slots && first+i<list.Count;i++)
            {
                var step=list[first+i];
                var r=new Rect(left+pitch*i,row.y,pitch-6,row.height);
                var remove=new Rect(r.xMax-34,r.y,34,r.height);
                bool move=f.CanPrioritize(step);
                var priority=new Rect(r.x+2,r.y+2,57,r.height-4);
                float labelX=priority.xMax+6;
                var body=Rect.MinMaxRect(move ? priority.xMax : r.x,r.y,remove.x,r.yMax);
                bool over=Hitbox(body,Action.ShowStudy,id:(int)step.Id);
                if (over) hint=Join("Show in tree   /   ",StudyForecast(f,step.Id),"   /   ",step.BenefitFor(f.Faction));
                bool cut=Hitbox(remove,Action.RemoveStudy,Join("Remove ",step.Name," and goals that require it"),(int)step.Id);
                Paint(r,over?raised:slate);
                if (first+i==0) Block(r.x,r.y,3,r.height,ice);
                if (move)
                {
                    bool priorityHot=Hitbox(priority,Action.PrioritizeStudy,
                        "Move this study and its prerequisites to the front. Current research continues.",(int)step.Id);
                    ControlFace(priority,priorityHot);
                    Text("Do first",priority.center.x,r.y+28,15,priorityHot?white:ice,Type.Heavy,Align.Center,max:priority.width-10);
                }
                Code(Number(first+i+1),priority.center.x,move?r.y+11:r.center.y,ice,14,Align.Center);
                float room=remove.x-labelX-2;
                Text(step.Name,labelX,r.y+11,16,white,Type.Heavy,max:room);
                Text(Join(Phrase(compact?"{0} RP / ":"{0} RP  /  ",step.Cost),TownTime(f.StudyPlan(step.Id).Elapsed)),
                    labelX,r.y+29,compact?16:14,paper,compact?Type.Heavy:Type.Book,max:room);
                if (cut) Paint(remove,raised);
                Icon(15,remove.center.x-8,remove.center.y-8,16,cut?accent:paper);
            }
        }

        void StudyProgress(Rect r,ResearchNode job)
        {
            var f=Game.Own;
            string wait=StudyWait(f);
            var color=wait!=null?amber:ice;
            var cancel=new Rect(r.xMax-148,r.y,148,r.height);
            bool hot=Hitbox(cancel,Action.CancelResearch,"Refund RP, drop dependent goals, pause the queue and turn off auto",f.StudyTicket);
            ControlFace(cancel,hot);
            Border(cancel,hot?accent:steel);
            Icon(15,cancel.x+9,cancel.center.y-9,18,hot?accent:quiet);
            Text(Phrase("Cancel   +{0} RP",job.Cost),cancel.x+34,cancel.center.y,16,hot?white:paper,Type.Heavy,max:cancel.width-41);

            float right=cancel.x-18;
            Text(wait??"Studying",r.x,r.center.y-4,16,color,Type.Heavy,max:82);
            Text(job.Name,r.x+90,r.center.y-4,18,white,Type.Heavy,max:right-r.x-156);
            Code(Minutes(f.StudySecondsLeft),right,r.center.y-4,color,17,Align.Right);
            Block(r.x,r.yMax-6,right-r.x,4,steel);
            Block(r.x,r.yMax-6,(right-r.x)*f.StudyProgress,4,color);
        }

        void ResearchBranches(Rect area)
        {
            var f=Game.Own;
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
                var face=new Rect(r.x,r.y+1,r.width,r.height-2);
                ControlFace(face,hot);
                if (on) Block(face.x,face.y,4,face.height,amber);
                float y=r.center.y;
                float size=Mathf.Clamp(pitch-7,18,30);
                Icon(Insignia(StudySubject(node).Family),r.x+23-size/2,y-size/2,size,color);
                float left=r.x+46;
                float start=compact?r.x+165:left;
                float dx=(r.xMax-75-start)/branch.Count;
                Text(node.Branch,left,compact?y:y-7,compact?17:19,color,Type.Heavy,max:compact?start-left-6:r.width-121);
                for (int i=0;i<branch.Count;i++)
                    Block(start+i*dx,compact?y-2:y+8,dx-2,4,i<done?calm:steel);
                if (f.ActiveStudy?.Branch==node.Branch)
                    Code(Minutes(f.StudySecondsLeft),r.xMax-10,y,StudyWait(f)!=null?amber:ice,15,Align.Right);
                else if (f.NextProject?.Branch==node.Branch)
                    Text("Next",r.xMax-10,y,16,ice,Type.Heavy,Align.Right);
                else if (ready>0) Text(Phrase("{0} ready",ready),r.xMax-10,y,16,amber,Type.Heavy,Align.Right);
                else Code(Pair(done,branch.Count),r.xMax-10,y,done==branch.Count?calm:quiet,14,Align.Right);
                r.y+=pitch;
            }
        }

        void DrawPath(StudyPath path,float x,float y,float column,float row,float gap,Tech? focus)
        {
            var box=new Rect(x,y+(path.Rows-1)*row/2,column-gap,row-14);
            float top=y;
            foreach (var child in path.Children)
            {
                float to=top+(child.Rows*row-14)/2;
                var line=Game.Own.Learned(path.Node.Id)?calm:quiet;
                float mid=box.xMax+gap/2;
                Block(box.xMax,box.center.y-1,gap/2+1,2,line);
                Block(mid-1,Mathf.Min(box.center.y,to),2,Mathf.Abs(to-box.center.y),line);
                Block(mid-1,to-1,gap/2-2,2,line);
                var point=new Vector2(x+column-3,to);
                Stroke(point+new Vector2(-6,5),point,2,line);
                Stroke(point+new Vector2(-6,-5),point,2,line);
                DrawPath(child,x+column,top,column,row,gap,focus);
                top+=child.Rows*row;
            }
            StudyCard(box,path.Node,focus==path.Node.Id);
        }

        void ResearchLab(Rect r,bool lab)
        {
            Assignment job=null;
            if (!lab)
                foreach (var work in Game.WorksInProgress)
                    if (work.Type==Works.Research) { job=work; break; }
            bool fieldLab=Game.Own.OpenCountry;
            bool build=!fieldLab && !lab && job==null;
            var plan=Blueprint.Of(Works.Research);
            var check=build ? BuildQuote(plan).result : default;
            bool hot=build && Hitbox(r,Action.Blueprint,id:(int)Works.Research);
            if (hot) hint=check.Error ?? plan.Description;
            Shade(r,raised,slate);
            Border(r,!build?steel:check.Success?amber:accent);
            Portrait(Art(Works.Research).picture,r.x+3,r.y+1,60);
            Portrait(Art(Works.Relay).picture,r.x+32,r.y+1,60);
            float left=r.x+89;
            var button=new Rect(r.xMax-47,r.y,47,r.height);
            float span=(build?button.x:r.xMax)-left;
            Text(fieldLab?"Main FOB research":build?"Build research lab":plan.Name,left,r.y+19,20,white,Type.Heavy,max:span-8);
            if (build)
            {
                float column=span/2;
                void Cost(float x,int icon,int amount,Color32 tint,MissingResource resource)
                {
                    bool shortfall=check.Missing==resource;
                    Icon(icon,x,r.y+36,16,shortfall?accent:tint);
                    Text(Number(amount),x+20,r.y+44,16,shortfall?accent:paper,Type.Heavy,max:column-20-8);
                }
                Cost(left,11,plan.Cost,amber,MissingResource.Supplies);
                Cost(left+column,12,plan.Staff,ice,MissingResource.Personnel);
                ControlFace(button,hot,check.Success);
                Text(check.Success?"+":"!",button.center.x,button.center.y,32,check.Success?ink:accent,Type.Heavy,Align.Center);
            }
            else if (fieldLab && !lab) Text("Paused until FOB retaken",left,r.y+44,15,amber,max:r.width-96);
            else
            {
                var state=lab?calm:amber;
                Dot(new Vector2(left+5,r.y+44),8,state);
                int seconds=Game.Own.LabSecondsLeft;
                Text(lab?Phrase("+1 RP in {0}s",seconds):WorkLabel(job),left+18,r.y+44,16,state,max:r.width-130);
                float progress=lab ? 1-seconds/(float)ResearchNode.LabSeconds : job.Progress;
                Block(r.x,r.yMax-3,r.width*progress,3,state);
            }
        }

        void StudyCard(Rect r,ResearchNode study,bool focus)
        {
            var f=Game.Own;
            var state=f.Status(study);
            int index=f.StudyIndex(study);
            bool queued=index>=0, learned=state==StudyState.Learned;
            bool ready=state==StudyState.Ready && f.PlannedStudies.Count==0;
            bool locked=state==StudyState.Locked, running=state==StudyState.Studying;
            int price=queued ? study.Cost : f.AdditionalCost(study);
            bool hot=Hitbox(r,Action.Study,id:(int)study.Id);
            string wait=running ? StudyWait(f) : null;
            var tone=learned?calm:ready||wait!=null?amber:ice;
            if (hot)
            {
                hoveredStudy=r;
                string benefit=study.BenefitFor(f.Faction);
                hint=learned || running ? benefit : queued ? Join("Show in queue   /   ",benefit) :
                    Join(StudyForecast(f,study.Id),"   /   ",benefit);
            }
            bool compact=r.width<195 || r.height<138;
            bool shortCard=r.height<101;
            float stripHeight=shortCard?24:compact?28:34;
            var strip=new Rect(r.x,r.yMax-stripHeight,r.width,stripHeight);
            var art=new Rect(r.x,r.y,r.width,r.height-stripHeight);
            Shade(art,hot?raised:slate,locked?slate:raised);
            float titleY=art.yMax-(shortCard?31:compact?34:40);
            // A reduced HUD can fit a full-size card in a narrow window.
            float pictureHeight=compact || Scale<1 ? titleY-art.y-12 : art.height;
            float size=Mathf.Min(pictureHeight,art.width*.57f);
            var subject=StudySubject(study);
            int picture=study.Id switch
            {
                Tech.Reserves or Tech.ShelteredRest or Tech.Quarters or Tech.Shelters=>Art(Works.Bunkhouse).picture,
                Tech.Signals or Tech.Relay=>Art(Works.Relay).picture,
                Tech.Survey or Tech.Dispensary or Tech.Distribution=>Art(Works.Outpost).picture,
                Tech.Ledgers or Tech.Handling or Tech.Warehouse or Tech.Pallets=>Art(Works.Depot).picture,
                Tech.Prefab or Tech.Recovery or Tech.BaseRadio or Tech.Scheduling or Tech.Annex=>Art(Works.ForwardBase).picture,
                Tech.Clinics or Tech.Ward or Tech.PublicWorks=>Art(Works.Clinic).picture,
                Tech.Sandbags=>Art(Works.Sandbags).picture,
                Tech.Barriers=>Art(Works.Wire).picture,
                Tech.Shoring=>Art(Works.Fortify).picture,
                Tech.HandTools=>Art(Works.Trench).picture,
                Tech.QuickLaunch or Tech.Sweep or Tech.Replacements or Tech.Drill or Tech.Standby or Tech.Patrol
                    or Tech.Apprentices or Tech.FirstAid or Tech.RollCalls or Tech.ReliefTraining=>Picture(subject.Family),
                _=>Picture(subject)
            };
            float x=art.xMax-size;
            for (int i=1;i<6;++i)
            {
                Block(x+size*i/6,art.y,1,pictureHeight,Fade(steel,.23f));
                Block(x,art.y+pictureHeight*i/6,size,1,Fade(steel,.23f));
            }
            bool reaper=study.Id==Tech.Reaper;
            if (reaper) ReaperArt(new Vector2(x+size*.5f,art.y+pictureHeight*.4f),size/130,locked && !hot);
            else Portrait(picture,x,art.y,size,locked && !hot?.72f:1);
            float inset=compact?9:12;
            float left=r.x+inset;
            float room=r.width-2*inset;
            float fade=Mathf.Min(art.height,compact?66:78);
            Shade(new Rect(r.x,art.yMax-fade,r.width,fade),Fade(ink,0),ink,true);
            float icon=shortCard?15:compact?19:23;
            float iconY=art.y+(shortCard?4:8);
            if (reaper) Wings(new Vector2(left+icon*.5f,iconY+icon*.5f),icon,tone);
            else Icon(Insignia(subject.Family),left,iconY,icon,tone);
            if (!learned)
            {
                var duration=Minutes(running?f.StudySecondsLeft:study.Seconds);
                Code(duration,left+icon+5,iconY+icon/2,running?tone:paper,compact?13:15);
            }
            if (locked && !queued)
            {
                Block(r.xMax-22,art.y+2,18,18,ink);
                Padlock(r.xMax-19,art.y+11,amber);
            }
            Text(study.Name,left,titleY,compact?18:21,white,Type.Heavy,max:room);
            Text(study.BenefitFor(Game.Own.Faction),left,art.yMax-(shortCard?11:compact?13:15),compact?15:17,paper,max:room);
            var bar=ready ? hot?white:amber : learned ? new Color32(29,64,54,255) : queued ? slate : ink;
            Paint(strip,bar);
            float y=strip.center.y;
            string label=learned?"Researched":running?wait??"Studying":
                queued?Phrase("Queued {0}",index+1):ready?"Start":price>study.Cost?"Queue path":"Queue";
            float reserve=compact?54:64;
            if (learned)
            {
                var check=new Vector2(left+6,y+5);
                Stroke(check+new Vector2(-6,-6),check,3,tone);
                Stroke(check,check+new Vector2(11,-11),3,tone);
                left+=26;
                reserve=10;
            }
            else if (running)
            {
                float share=Mathf.Min(.99f,f.StudyProgress);
                string progress=compact ? Phrase("{0}%",Mathf.RoundToInt(100*share)) : Percent(share);
                Text(progress,r.xMax-inset,y,compact?13:15,tone,align:Align.Right);
                reserve=compact?44:76;
                Block(r.x,r.yMax-3,r.width*f.StudyProgress,3,tone);
            }
            else
            {
                Code(Phrase("{0} RP",price),r.xMax-inset,y,ready?ink:state==StudyState.Short?accent:paper,compact?14:16,Align.Right);
            }
            Text(label,left,y,compact?15:17,ready?ink:tone,Type.Heavy,max:r.xMax-left-reserve);
            Border(r,hot?white:focus?ice:ready||learned||running||queued?tone:steel,focus||hot||running?2:1);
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
