using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void Mission()
        {
            Rect head=new Rect(18,18,235,54);
            PanelPlate(head,ink);
            Hitbox(head,Action.LocateBase,"Locate the active muster base",Game.DeploymentBase);
            Block(18,18,3,54,amber);
            Icon(10,31,32,24,amber);
            Text(Upper(Game.DepotName),64,35,19,white,Type.Heavy,spacing:.95f);
            Text(Game.NetworkTier==0?"Network: Voice":Game.NetworkTier==1?"Network: Buffered":"Network: Data link",64,55,14,ice);
            Code(Pair(Game.Count,Game.Slots),239,36,quiet,13,Align.Right);
            if (!Game.Started) return;
            PanelPlate(new Rect(263,18,298,54),ink);
            for(int i=0;i<2;i++)
            {
                var site=Game.Search[i];
                var r=new Rect(269+i*145,22,142,46);
                if(Hitbox(r,Action.Search,"Click to locate. Right-click to send selected units.",i)) Paint(r,raised);
                var tint=site.Home?calm:site.NeedsAid?accent:site.Party==null?amber:ice;
                Code(i==0?"A":"B",r.x+9,44,tint,16);
                Text(site.Name,r.x+29,34,16,paper,Type.Heavy);
                Code(site.State,r.x+29,55,tint,11);
            }
        }

        float RowPitch => Mathf.Min(34,(h-297)/Game.Count);

        Color32 UnitTint(Group g) => !g.Ready || g.Wounded>0 ? accent :
            g.Party>=0 || g.Pending || g.Contact ? amber : g.ActiveOrder ? calm : unitBlue;

        void SectionStrip()
        {
            int slot=0;
            foreach(var g in Game.Groups)
            {
                if(g.Party>=0) continue;
                bool active=play.Selection.Contains(g);
                var row=new Rect(18,78+slot*RowPitch,235,RowPitch-2);
                bool over=Hitbox(row,Action.Group,null,g.Id);
                if(over) hint=g.Stats.Name+" / "+g.Activity+" / Click again to locate";
                var tint=UnitTint(g);
                Paint(row,active?new Color32(38,77,94,247):over?raised:Fade(ink,.97f));
                float line=row.center.y;
                Block(row.x,row.y,active?4:2,row.height,tint);
                Code(g.Number,33,line,tint,13,Align.Center);
                Icon((int)g.Role,47,line-8,16,tint);
                Text(g.Call,69,line,15,white,Type.Heavy,max:80);
                Text(g.Activity,240,line,14,g.ActiveOrder?tint:quiet,align:Align.Right,max:90);
                ++slot;
            }
        }

        void TimeAndTraffic()
        {
            float x=w-525;
            PanelPlate(new Rect(x,18,507,54),ink);
            Icon(11,x+13,33,22,amber);
            Code("SUPPLIES",x+44,33,quiet,11);
            Code(Number((int)Game.Supplies),x+44,54,white,16);
            Icon(12,x+123,33,22,ice);
            Code("PERSONNEL",x+155,33,quiet,11);
            Code(Number(Game.Personnel),x+155,54,white,16);
            Block(x+247,27,1,36,steel);
            int left=Mathf.CeilToInt(Skirmish.Limit-Game.MissionTime);
            Code(Game.Started?"TIME LEFT":"NEXT TRUCK",x+263,33,quiet,11);
            Code(Minutes(Game.Started?left:Game.Inbound.Remaining),x+263,54,Game.Started&&left<90?accent:amber,16);
            Hitbox(new Rect(x+6,22,330,42),Action.Block,"Deliveries bring 90 supplies and 12 personnel every 45 seconds.");
            ToolIcon(new Rect(x+349,28,33,33),play.Paused?13:14,Action.Pause,"Pause or resume   Space");
            var speed=new Rect(x+385,28,33,33);
            if(Hitbox(speed,Action.Speed,"Toggle 4x speed")) Paint(speed,raised);
            Code(play.Fast?"4x":"1x",speed.center.x,44,play.Fast?amber:white,14,Align.Center);
            ToolIcon(new Rect(x+421,28,33,33),26,Action.Traffic,"Radio log   L");
            ToolIcon(new Rect(x+457,28,33,33),31,Action.Guide,"Controls and settings   F1");
            var log=Game.Headquarters.Log;
            if(Dispatches)
            {
                int count=Mathf.Min(9,log.Count);
                var box=new Rect(w-389,78,371,55+count*27);
                PanelPlate(box,ink);
                Code("FIELD TRAFFIC",box.x+16,box.y+21,ice);
                ToolIcon(new Rect(box.xMax-44,box.y+6,30,30),play.Muted?17:16,Action.Sound,"Radio sounds");
                for(int i=0;i<count;++i)
                {
                    var item=log[i];
                    Code(Clock(item.At),box.x+16,box.y+49+i*27,quiet,11);
                    Text(item.Text,box.x+92,box.y+49+i*27,15,item.Urgent?amber:paper,max:262);
                }
                return;
            }
            float dx=w-339;
            var strip=new Rect(dx,78,321,30);
            Paint(strip,Fade(ink,.96f));
            string arrival=Game.Inbound.State==Freight.Unloading?"Unloading":Game.Started?Phrase("Truck in {0}s",Game.Inbound.Remaining):"Incoming";
            Text(arrival,dx+13,93,15,amber,Type.Heavy);
            Text("+90 supplies   /   +12 personnel",w-31,93,15,paper,align:Align.Right);
            Hitbox(strip,Action.LocateBase,"Show unloading yard at FOB Alder");
            for(int i=0;i<Mathf.Min(2,log.Count);i++)
            {
                var item=log[i];
                if(item.At==0 || Game.Ticks-item.At>112) continue;
                float k=Mathf.Clamp01((112-Game.Ticks+item.At)/20f);
                float size=Length(item.Text,15)+48;
                float y=115+i*31;
                Block(w-18-size,y,size,28,Fade(ink,k*.92f));
                Icon(27,w-10-size,y+6,16,Fade(item.Urgent?amber:ice,k));
                Text(item.Text,w-30,y+14,15,Fade(paper,k),align:Align.Right);
            }
        }

        void ToolIcon(Rect rect,int icon,Action action,string help)
        {
            bool hot=Hitbox(rect,action,help);
            if(hot) Paint(rect,raised);
            Icon(icon,rect.center.x-9,rect.center.y-9,18,hot?amber:paper);
        }

        void Selection()
        {
            var g=play.First;
            if (g==null)
            {
                if(Game.Count==3 && !Game.Started && play.Mode==Tool.Select && !ExpandedMap)
                {
                    var info=new Rect(w/2-182,h-67,364,49);
                    PanelPlate(info,ink,false);
                    Text(Game.Inbound.Deliveries==0?"Waiting for the first delivery":Game.Personnel>0?"Personnel ready at "+Game.DepotName:"Waiting for personnel",
                        info.center.x,info.y+15,16,white,Type.Heavy,Align.Center);
                    Text("T   Dig trench     B   Build FOB     R   Recruit     Right-click a house to hold it",info.center.x,info.y+34,14,quiet,align:Align.Center,max:350);
                }
                return;
            }
            float x=w/2-282,y=h-128;
            PanelPlate(new Rect(x,y,564,110),ink);
            bool inspect=play.SelectedPerson>=0;
            var focus=g.People[inspect?play.SelectedPerson:0];
            bool person=inspect&&g.Stats.Human;
            var frame=new Rect(x+7,y+7,96,96);
            Paint(frame,slate);
            Portrait(g.Stats.Human?9+(int)g.Role:(int)g.Role,frame.x,frame.y,96);
            Block(frame.x,frame.yMax-3,96,3,g.Wounded>0?accent:ice);
            Hitbox(frame,Action.Frame,"Focus   F");
            float left=x+118;
            if(play.Selection.Count>1)
            {
                Text(Phrase("{0} units selected",play.Selection.Count),left,y+31,22,white,Type.Heavy);
                Text("Right-click for a shared destination",left,y+61,16,ice);
                Text("Shift-click to adjust the group",left,y+85,14,quiet);
                Button(new Rect(x+419,y+14,128,36),"Focus   F",Action.Frame);
                Button(new Rect(x+419,y+59,128,36),"Hold   X",Action.Halt);
                return;
            }
            string title=person?focus.Grade+" "+focus.Name:g.Call;
            Text(title,left,y+22,22,white,Type.Heavy,max:152);
            Text(person?focus.Temper.ToString():g.Stats.Name,left+Mathf.Min(152,Length(title,22,Type.Heavy))+11,y+24,14,quiet,max:137);
            string detail=g.Activity+(g.ActiveOrder && g.Party<0 && !g.EnRoute?" / "+g.Place:"");
            Text(person?$"{focus.Duty}   {focus.Condition}   {focus.Experience} XP":detail,left,y+45,15,g.Pending?amber:ice,max:290);
            if(g.Stats.Human)
            {
                int columns=Mathf.Min(6,g.People.Length);
                float pitch=302f/columns;
                for(int i=0;i<g.People.Length;i++)
                {
                    var p=g.People[i];
                    var cell=new Rect(left+i%columns*pitch,y+59+i/columns*22,pitch-3,g.People.Length>6?20:35);
                    bool hot=Hitbox(cell,Action.Person,null,i);
                    if(hot) hint=$"{p.Grade} {p.Name} / {p.Temper} / {p.Duty} / {p.Condition} / {p.Fatigue:P0} tired";
                    Paint(cell,hot||play.SelectedPerson==i?raised:slate);
                    Block(cell.x,cell.yMax-2,cell.width,2,p.Condition==Condition.Fit?ice:accent);
                    Text(p.Name,cell.center.x,cell.center.y-1,13,white,Type.Heavy,Align.Center,max:cell.width-4);
                }
            }
            else Text(g.Feedback??g.Stats.Description,left,y+77,15,quiet,max:287);
            float mx=x+443;
            Block(mx-13,y+12,1,83,steel);
            Icon(27,mx,y+17,18,ice);
            Text(Skirmish.RadioName(g.Radio),mx+25,y+24,14,paper,Type.Heavy);
            Code("COMPANY NET",mx,y+46,quiet,11);
            Hitbox(new Rect(mx,y+6,112,49),Action.Block,"Comms improve for all units as you add FOBs.");
            ToolIcon(new Rect(mx-3,y+64,34,32),18,Action.Frame,"Focus   F");
            if(g.Party<0) ToolIcon(new Rect(mx+32,y+64,34,32),19,Action.Halt,"Hold   X");
            if(g.Role==Role.Kestrel) ToolIcon(new Rect(mx+67,y+64,34,32),25,Action.Drop,"Airlift   V");
            else ToolIcon(new Rect(mx+67,y+64,34,32),1,Action.Person,"Inspect   I");
            if (inspect)
                Tag($"Seen {(focus.SawAt<0?"none":Clock(focus.SawAt))}    /    Heard {(focus.HeardAt<0?"none":Clock(focus.HeardAt))}    /    F to return",
                    new Vector2(w/2,y-20),paper,14);
        }

        void Commands()
        {
            float x=w-249,y=h-106;
            PanelPlate(new Rect(x,y,231,88),ink);
            var build=new Rect(x+7,y+7,107,43);
            var recruit=new Rect(x+118,y+7,106,43);
            bool b=Hitbox(build,Action.Build,"Engineering work   Z");
            bool r=Hitbox(recruit,Action.Recruit,"Spend supplies and personnel   R");
            Paint(build,b||Building?raised:slate);
            Paint(recruit,r?white:amber);
            Icon(3,x+17,y+18,20,paper);
            Text("Build",x+44,y+28,18,paper,Type.Heavy);
            Icon(12,x+128,y+18,20,ink);
            Text("Recruit",x+155,y+28,17,ink,Type.Heavy);
            bool over=Hitbox(new Rect(x+6,y+52,218,30),Game.Started?Action.Guide:Action.Operation,
                Game.Started?"Operation briefing":"Optional mission. Build freely until you launch it.");
            Icon(29,x+16,y+59,17,quiet);
            Text(Game.Started?"Briefing":"Operations",x+42,y+68,15,over?amber:paper,Type.Heavy);
            Code(Game.Started?"F1":"O",x+198,y+68,quiet);
            if(!Building) return;
            PanelPlate(new Rect(x-65,y-242,296,234),ink);
            Code("BUILD",x-52,y-221,quiet);
            ToolIcon(new Rect(x+192,y-236,28,28),15,Action.Build,"Close");
            BuildRow(x-59,y-199,14,"Trench","2/m   T",Action.Trench);
            BuildRow(x-59,y-148,18,"New FOB","125 / 4   B",Action.ForwardBase);
            BuildRow(x-59,y-97,16,"Clinic","65 / 2   H",Action.Clinic);
            Button(new Rect(x-59,y-45,283,27),Game.HasRally?"Clear rally at "+Skirmish.Grid(Game.Rally)+"   G":"Set a rally point   G",Action.Rally);
        }

        void BuildRow(float x,float y,int model,string label,string price,Action action)
        {
            var row=new Rect(x,y,283,46);
            bool hot=Hitbox(row,action,action==Action.ForwardBase?"125 supplies and 4 people. Adds capacity, a new muster base and company comms.":
                action==Action.Clinic?"65 supplies and 2 people. Restores nearby casualties.":"2 supplies per metre. Select either idle digger.");
            Paint(row,hot?raised:slate);
            Portrait(model,x+6,y,46);
            Text(label,x+61,y+23,17,white,Type.Heavy);
            Code(price,row.xMax-12,y+23,amber,13,Align.Right);
        }
    }
}
