using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void Button(Rect box,string text,Action action,bool emphasis = false)
        {
            bool hot=Hitbox(box,action);
            Paint(box,emphasis ? hot ? white : amber : hot ? raised : slate);
            Text(text,box.center.x,box.center.y,16,emphasis?ink:paper,Type.Heavy,Align.Center,max:box.width-13);
        }

        void Modal()
        {
            Paint(new Rect(0,0,w,h),new Color32(5,10,15,163));
            Hitbox(new Rect(0,0,w,h),Action.Block);
            if (Game.Winner!=0) { AfterAction(); return; }
            if (play.Menu==Panel.Confirm)
            {
                var ask=new Rect(w/2-211,h/2-108,422,216);
                PanelPlate(ask,ink);
                Text("Restart at FOB Alder?",w/2,h/2-58,30,paper,Type.Heavy,Align.Center);
                Text("Your current base and units will be lost.",w/2,h/2-14,19,quiet,align:Align.Center);
                Button(new Rect(w/2-180,h/2+33,170,44),"Cancel",Action.Back);
                Button(new Rect(w/2+10,h/2+33,170,44),"Restart",Action.Confirm,true);
                return;
            }
            var r=new Rect((w-920)/2,(h-572)/2,920,572);
            PanelPlate(r,ink);
            Block(r.x,r.y,r.width,3,amber);
            Code("COMMAND   /   01",r.x+27,r.y+27,amber);
            Text("Field guide",r.x+26,r.y+60,32,white,Type.Heavy);
            ToolIcon(new Rect(r.xMax-59,r.y+20,37,37),15,Action.Back,"Close");
            Guide(r);
        }

        void AfterAction()
        {
            bool win=Game.Winner>0;
            var r=new Rect(w/2-468,h/2-258,936,516);
            PanelPlate(r,ink);
            Code(Join("AFTER ACTION  /  ",Clock(Game.Ticks)),r.x+35,r.y+37,quiet);
            Text(win?"All enemy FOBs taken":"Every FOB is lost",r.x+32,r.y+87,39,win?paper:accent,Type.Heavy);
            for (int i=0; i<2; i++)
            {
                int held=(i==0?Game.Company:Game.Rival).Bases;
                var desk=i==0?Game.Headquarters:Game.ResidentDesk;
                int wounded=0;
                foreach (var group in desk.Units)
                    if (group.Stats.Human && !group.Safe) wounded+=group.Wounded;
                Text(i==0?"Company":"Resident force",r.x+680,r.y+53+i*29,17,quiet);
                Code(Phrase("{0} FOBS LEFT",held),r.xMax-30,r.y+53+i*29,held>0?calm:accent,12,Align.Right);
                float right=r.x+34+451*i+410;
                Code(Phrase("{0} HURT",wounded),right-80,r.y+166,wounded>0?amber:quiet,12,Align.Right);
                Code(Phrase("{0} KIA",desk.Fatalities),right,r.y+166,desk.Fatalities>0?accent:quiet,12,Align.Right);
            }
            Block(r.x+30,r.y+132,r.width-60,1,steel);
            Block(r.center.x,r.y+152,1,246,steel);
            for (int side=0;side<2;++side)
            {
                float x=r.x+34+451*side;
                Code(side==0?"COMPANY":"RESIDENT FORCE",x,r.y+166,side==0?ice:accent,14);
                var log = side==0 ? Game.Headquarters.Log : Game.ResidentLog;
                int count=Mathf.Min(7,log.Count);
                for (int i=0;i<count;++i)
                {
                    var item=log[count-i-1];
                    Code(Clock(item.At),x,r.y+203+i*29,quiet);
                    Text(item.Text,x+82,r.y+203+i*29,17,item.Urgent?amber:paper,max:328);
                }
            }
            Button(new Rect(r.center.x-111,r.yMax-76,222,46),"New battle    [Enter]",Action.Confirm,true);
        }

        static readonly string engineerHelp=$"Engineers: Alt/Option + right-click to fortify ({Structure.Price} supplies).";
        void Guide(Rect r)
        {
            float x=r.x+29,y=r.y;
            Paint(new Rect(x,y+101,274,219),paper,new Rect(1040,640,640,512));
            for (int i=0;i<2;i++)
            {
                var f=i==0?Game.Company:Game.Rival;
                var p=f.Sites[0].Position;
                var center=new Vector2(x+274*p.x/Battlefield.Width,y+320-219*p.y/Battlefield.Height);
                Dot(center,22,f.Side>0?unitBlue:accent);
                Icon(10,center.x-7,center.y-7,14,ink);
            }
            Text("Take every enemy FOB. Keep at least one.",x+305,y+116,25,paper,Type.Heavy,max:550);
            Text("Hold an undefended FOB with infantry for 20 seconds to take it.",x+305,y+158,17,quiet,max:550);
            Text("AIR/LOG: add convoy trucks for faster deliveries. G sets or clears a rally point.",x+305,y+181,17,quiet,max:550);
            Text("Right-click a recruit card to cancel its last order for a refund.",x+305,y+204,17,quiet,max:550);
            Text("Placing a building: Q/E turn 15 degrees, R turns 90, or drag to face.",x+305,y+227,17,ice,max:550);
            Text("Double-click a unit to select its kind. Right-click to move or hold a house.",x+305,y+249,17,quiet,max:550);
            Text(engineerHelp,x+305,y+271,17,ice,max:550);
            Text("Right-click a site to help. Shift-right-click queues help, even on houses.",x+305,y+293,17,quiet,max:550);
            Text("C regroups mobile squads outside buildings. J finds the farthest member.",x+305,y+315,17,ice,max:550);
            Text("GROUND: the motor pool builds heavy tanks, IFVs and AFVs. Park IFVs to restock infantry. AFVs relay messages on the move.",x,y+331,13,ice,max:r.width-58);
            Block(x,y+340,r.width-58,1,steel);
            GuideRow(x,y+367,"WASD / Wheel","Pan / zoom","I / F","Inspect / focus","T + drag","Draw a trench");
            GuideRow(x,y+396,"Q / E","Rotate view / building","1-9 / Tab","Unit / all available","Delete","Cancel planned work");
            GuideRow(x,y+425,"M / L","Map / radio log","Z / ZZ","Base / defence","R / RR / RRR","Inf / ground / air-log");
            GuideRow(x,y+454,"Space / X","Pause / hold","1-9, 0","Pick a raised card","F1 / F2","Guide / toggle HUD");
            Text("Shift-right-click open ground or the map to run. Infantry tire faster. Right-click again for normal pace.",x,y+481,16,ice,max:r.width-58);
            Button(new Rect(x,y+503,152,43),"Restart",Action.Restart);
            Button(new Rect(x+166,y+503,129,43),play.Muted?"Sound off":"Sound on",Action.Sound);
            Button(new Rect(r.xMax-214,y+503,184,43),"Resume",Action.Back,true);
        }

        void GuideRow(float x,float y,string key,string label,string key2,string label2,string key3,string label3)
        {
            Code(key,x,y,amber,12); Text(label,x+114,y,16,white,max:180);
            Code(key2,x+306,y,amber,12); Text(label2,x+405,y,16,white,max:190);
            Code(key3,x+607,y,amber,12); Text(label3,x+699,y,16,white,max:163);
        }
    }
}
