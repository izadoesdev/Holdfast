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
            Text(play.Menu==Panel.Operation?"Low Water":"Field guide",r.x+26,r.y+60,32,white,Type.Heavy);
            ToolIcon(new Rect(r.xMax-59,r.y+20,37,37),15,Action.Back,"Close");
            Guide(r);
        }

        void AfterAction()
        {
            bool win=Game.Winner>0;
            var r=new Rect(w/2-468,h/2-258,936,516);
            PanelPlate(r,ink);
            Code("AFTER ACTION  /  "+Clock(Game.Ticks),r.x+35,r.y+37,quiet);
            Text(win?"Everyone made it home":"The road has closed",r.x+32,r.y+87,39,win?paper:accent,Type.Heavy);
            for (int i=0; i<2; i++)
            {
                var site=Game.Search[i];
                Text(site.Name,r.x+708,r.y+53+i*29,17,quiet);
                Code(site.State,r.xMax-30,r.y+53+i*29,site.Home?calm:amber,12,Align.Right);
            }
            Block(r.x+30,r.y+132,r.width-60,1,steel);
            Block(r.center.x,r.y+152,1,246,steel);
            for (int side=0;side<2;++side)
            {
                float x=r.x+34+451*side;
                Code(side==0?"RELIEF COMPANY":"RESIDENT COMMAND",x,r.y+166,side==0?ice:accent,14);
                var log = side==0 ? Game.Headquarters.Log : Game.ResidentLog;
                int count=Mathf.Min(7,log.Count);
                for (int i=0;i<count;++i)
                {
                    var item=log[count-i-1];
                    Code(Clock(item.At),x,r.y+203+i*29,quiet);
                    Text(item.Text,x+82,r.y+203+i*29,17,item.Urgent?amber:paper,max:328);
                }
            }
            Button(new Rect(r.center.x-111,r.yMax-76,222,46),"New operation    [Enter]",Action.Confirm,true);
        }

        void Guide(Rect r)
        {
            float x=r.x+29,y=r.y;
            Paint(new Rect(x,y+101,274,219),paper,new Rect(1040,640,640,512));
            bool mission=Game.Started || play.Menu==Panel.Operation;
            for (int i=0;mission && i<2;i++)
            {
                var p=Game.Search[i].Position;
                var center=new Vector2(x+274*p.x/Battlefield.Width,y+320-219*p.y/Battlefield.Height);
                Dot(center,26,amber);
                Text(i==0?"A":"B",center.x,center.y,16,ink,Type.Heavy,Align.Center);
            }
            Text(mission?"Bring two parties home in nine minutes.":"Build your base by hand.",x+305,y+116,25,paper,Type.Heavy);
            Text(mission?"Launching starts the clock and activates resident forces.":"Engineers walk to each site and build it. More of them, sooner done.",x+305,y+158,17,quiet);
            Text(mission?"Order a ground unit to Orchard and Sawmill.":"Barracks train platoons. The motor pool builds vehicles. The helipad flies.",x+305,y+181,17,quiet);
            Text(mission?"Each party walks home when found. Send help to anyone left behind.":"Trucks unload 90 supplies and 12 people at FOB Alder every 45 s.",x+305,y+204,17,quiet);
            Text(mission?"Your units wait for orders.":"Nothing deploys unless you order it.",x+305,y+246,17,ice);
            Text("Click a unit to select. Right-click to move. Click again to locate.",x+305,y+269,17,quiet);
            Text("Right-click a house, bunker or tower to hold it. Engineers sandbag it.",x+305,y+292,17,quiet);
            Block(x,y+340,r.width-58,1,steel);
            GuideRow(x,y+367,"WASD / Wheel","Pan / zoom","I / F","Inspect / focus","T + drag","Dig trench");
            GuideRow(x,y+396,"Q / E","Rotate","1-9 / Tab","Select unit / all","B / H","FOB / clinic");
            GuideRow(x,y+425,"M / L","Map / radio log","Z, then 1-7","Build keys","R, then 1-5","Recruit keys");
            GuideRow(x,y+454,"Space / X","Pause / hold","F2","Toggle HUD","Cmd-click","Move on Mac");
            if(play.Menu==Panel.Operation)
            {
                Button(new Rect(x,y+503,172,43),"Keep building",Action.Back);
                Button(new Rect(r.xMax-240,y+503,210,43),"Launch operation",Action.StartOperation,true);
            }
            else
            {
                Button(new Rect(x,y+503,152,43),"Restart",Action.Restart);
                Button(new Rect(x+166,y+503,129,43),play.Muted?"Sound off":"Sound on",Action.Sound);
                Button(new Rect(r.xMax-214,y+503,184,43),"Resume",Action.Back,true);
            }
        }

        void GuideRow(float x,float y,string key,string label,string key2,string label2,string key3,string label3)
        {
            Code(key,x,y,amber,12); Text(label,x+114,y,16,white);
            Code(key2,x+306,y,amber,12); Text(label2,x+405,y,16,white);
            Code(key3,x+607,y,amber,12); Text(label3,x+699,y,16,white);
        }
    }
}
