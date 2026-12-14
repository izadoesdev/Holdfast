using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        // The lab feeds one column per discipline. Follow the actual prerequisite
        // when placing a second study, even if the catalogue order changes.
        void ResearchTree()
        {
            var field=new Rect(0,0,w-Side,h);
            Shade(field,new Color32(8,18,24,204),new Color32(8,17,22,239),true);
            Hitbox(field,Action.Research,id:-1);
            float width=Mathf.Min(1020,field.width-60);
            float height=Mathf.Min(668,h-112);
            var page=new Rect(field.center.x-width/2,(h+78-height)/2,width,height);
            Hitbox(page,Action.Block);

            var force=Game.Company;
            int roots=0,complete=0;
            foreach (var study in ResearchNode.Tree)
            {
                if (!study.Requires.HasValue) ++roots;
                if (force.Learned(study.Id)) ++complete;
            }
            RiverMark(page.x,page.y+8);
            Text("Research",page.x+62,page.y+24,45,white,Type.Heavy);
            Text(rewardHelp,page.x,page.y+64,17,paper);
            float end=page.xMax-72;
            Code(Phrase("{0} RP",force.ResearchPoints),end,page.y+25,amber,29,Align.Right);
            Text("Available",end,page.y+60,16,quiet,align:Align.Right);
            Block(end-132,page.y+11,1,56,steel);
            Code(Pair(complete,ResearchNode.Tree.Length),end-155,page.y+25,paper,22,Align.Right);
            Text("Researched",end-155,page.y+60,16,quiet,align:Align.Right);
            var close=new Rect(page.xMax-44,page.y+7,44,44);
            ToolIcon(close,15,Action.Research,"Close research   U or Esc");
            Border(close,steel);
            Code("ESC",close.center.x,page.y+65,quiet,11,Align.Center);

            bool lab=force.HasLab;
            var root=new Rect(page.center.x-171,page.y+92,342,62);
            ResearchLab(root,lab);
            const float gap=20, link=42;
            float step=(width+gap)/roots;
            float cardHeight=(height-154-2*link-46)/2;
            float split=root.yMax+link*.45f;
            var branch=lab ? ice : quiet;
            Block(root.center.x-1,root.yMax,2,split-root.yMax,branch);
            Block(root.center.x-step*(roots-1)/2,split-1,step*(roots-1),2,branch);
            Dot(new Vector2(root.center.x,split),7,branch);
            int column=0;
            Tech? focus=ResearchFocus;
            if (focus is Tech target)
            {
                if (force.Learned(target)) ResearchFocus=focus=null;
                else if (ResearchNode.For(target).Requires is Tech need && !force.Learned(need)) focus=need;
            }
            foreach (var study in ResearchNode.Tree)
            {
                if (study.Requires.HasValue) continue;
                var box=new Rect(page.x+step*column++,root.yMax+link,step-gap,cardHeight);
                StudyLink(box,split,branch);
                StudyCard(box,study,focus==study.Id);
                foreach (var next in ResearchNode.Tree)
                {
                    if (next.Requires!=study.Id) continue;
                    box.y+=cardHeight+link;
                    StudyLink(box,box.y-link,force.Learned(study.Id)?calm:steel);
                    StudyCard(box,next,focus==next.Id);
                }
            }

            float y=page.yMax-18;
            bool paused=play.Paused;
            Icon(paused?14:13,page.x,y-8,16,paused?amber:ice);
            Text(paused?"Paused":"Battle in progress",page.x+23,y,16,paused?amber:paper,Type.Heavy);
            Text(play.Message ?? (paused?"Space to resume":"Space to pause"),page.xMax,y,16,
                play.Message==null?quiet:paper,align:Align.Right,max:page.width-180);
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
            float left=r.x+99;
            Text(build?"Build research lab":plan.Name,left,r.y+19,20,white,Type.Heavy);
            if (build)
            {
                Icon(11,left,r.y+36,15,amber);
                Text(Phrase("{0} supplies",plan.Cost),left+19,r.y+44,15,paper);
                Icon(12,left+105,r.y+36,15,ice);
                Text(Phrase("{0} people",plan.Staff),left+124,r.y+44,15,paper);
                var button=new Rect(r.xMax-47,r.y,47,r.height);
                Paint(button,hot?white:amber);
                Text("+",button.center.x,button.center.y,32,ink,Type.Heavy,Align.Center);
            }
            else
            {
                var state=lab?calm:amber;
                Dot(new Vector2(left+5,r.y+44),8,state);
                Text(lab?"Operational":WorkLabel(job),left+18,r.y+44,16,state,max:r.width-130);
                if (!lab) Block(r.x,r.yMax-3,r.width*job.Progress,3,state);
            }
        }

        void StudyLink(Rect box,float from,Color32 color)
        {
            float x=box.center.x;
            Block(x-1,from,2,box.y-from-4,color);
            var point=new Vector2(x,box.y-3);
            Stroke(point+new Vector2(-6,-6),point,2,color);
            Stroke(point+new Vector2(6,-6),point,2,color);
        }

        void StudyCard(Rect r,ResearchNode study,bool focus)
        {
            var f=Game.Company;
            var state=f.Status(study);
            bool learned=state==StudyState.Learned, ready=state==StudyState.Ready;
            bool locked=state==StudyState.Locked;
            bool hot=Hitbox(r,Action.Study,id:(int)study.Id);
            var tone=learned?calm:ready?amber:locked?quiet:ice;
            var strip=new Rect(r.x,r.yMax-38,r.width,38);
            var art=new Rect(r.x,r.y,r.width,r.height-strip.height);
            Shade(art,hot?raised:slate,locked?slate:raised);
            float size=Mathf.Min(art.height,art.width*.45f);
            var subject=study.Unlock ?? (study.Id==Tech.Earthworks?Role.Mole:study.Id==Tech.Recovery?Role.Ambulance:Role.Hauler);
            bool person=study.Unlock.HasValue;
            int picture=person?Bust(subject):Picture(subject);
            float x=art.xMax-size;
            // Survey grid behind the same models the player will see in the field.
            for (int i=1;i<6;++i)
            {
                Block(x+size*i/6,art.y,1,art.height,Fade(steel,.32f));
                Block(x,art.y+art.height*i/6,size,1,Fade(steel,.32f));
            }
            Portrait(picture,x,person?art.yMax-size:art.center.y-size/2,size,locked && !hot?.62f:1);
            float left=r.x+15, room=x-left+6;
            float cy=art.center.y;
            Icon(Insignia(subject),left,cy-39,25,tone);
            Text(study.Name,left,cy+5,23,white,Type.Heavy,max:room);
            Text(study.Benefit,left,cy+31,17,locked?quiet:paper,max:room);
            var bar=ready ? hot?white:amber : learned ? new Color32(29,64,54,255) : ink;
            Paint(strip,bar);
            float y=strip.center.y;
            string label=state switch
            {
                StudyState.Learned => "Researched",
                StudyState.Ready => "Research",
                StudyState.Locked => Join("Requires ",ResearchNode.For(study.Requires.Value).Name),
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
                Code(Phrase("{0} RP",study.Cost),r.xMax-14,y,ready?ink:paper,16,Align.Right);
            }
            Text(label,left,y,locked?15:17,ready?ink:tone,Type.Heavy,max:r.xMax-left-68);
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
