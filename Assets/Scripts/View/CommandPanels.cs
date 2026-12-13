using UnityEngine;

namespace Siltline
{
    // The command HUD: one sidebar on the right with the company, stock, chart
    // and everything that can be built or recruited; the unit roster at the top
    // left; the selected unit's card at the bottom left. Field labels keep clear of all three.
    public sealed partial class FieldHud
    {
        public const float Side = 296;
        // Number keys pick sidebar cards while Z (build) or R (recruit) has them raised.
        public bool Keys;
        public int Tab;
        static readonly Works[] baseCards = { Works.ForwardBase, Works.Barracks, Works.MotorPool, Works.Helipad, Works.Clinic };
        static readonly Works[] defenceCards = { Works.Trench, Works.Sandbags, Works.Wire, Works.TankTraps, Works.MGNest, Works.Watchtower, Works.Bunker };
        static readonly Role[] infantryCards = { Role.Line, Role.Scout, Role.Medic, Role.Engineer, Role.Guard };
        static readonly Role[] vehicleCards = { Role.Warden, Role.Mole, Role.Kite, Role.Kestrel };
        static readonly string[] tabNames = { "BASE", "DEFENCE", "INFANTRY", "VEHICLES" };
        static readonly string[] tabHelp = { "Buildings   Z", "Defences   Z twice", "Infantry   R", "Vehicles   R twice" };
        static readonly string[] teamNames = { "ALPHA", "BRAVO", "CHARLIE" };
        Rect roster, card, ticker;

        int CardCount => Tab switch
        {
            0 => baseCards.Length, 1 => defenceCards.Length, 2 => infantryCards.Length, _ => vehicleCards.Length
        };

        public void Press(int i)
        {
            if (i < 0 || i >= CardCount) return;
            if (Tab <= 1) play.Act(Action.Blueprint,(int)(Tab == 0 ? baseCards[i] : defenceCards[i]));
            else play.Act(Action.Buy,(int)(Tab == 2 ? infantryCards[i] : vehicleCards[i]));
        }

        // Slots in the Print sheet's portrait block (see Art/hud.py PORTRAITS).
        static int Picture(Works type) => type switch
        {
            Works.Trench => 14, Works.ForwardBase => 18, Works.Clinic => 16, Works.Barracks => 19,
            Works.MotorPool => 20, Works.Helipad => 21, Works.Watchtower => 22, Works.Bunker => 23,
            Works.MGNest => 24, Works.Sandbags => 25, Works.Wire => 26, Works.TankTraps => 27, _ => 29
        };

        public static int Glyph(Works type) => type switch
        {
            Works.ForwardBase => 10, Works.Clinic => 2, Works.Barracks => 32, Works.MotorPool => 33,
            Works.Helipad => 34, Works.Watchtower => 35, Works.Bunker => 36, Works.MGNest => 37,
            Works.Sandbags => 38, Works.Wire => 39, Works.TankTraps => 40, Works.Trench => 41, _ => 3
        };

        static string Brief(Role role) => role switch
        {
            Role.Line => "12 people, one order",
            Role.Scout => "Fast, sees far",
            Role.Medic => "Recovers casualties",
            Role.Engineer => "Builds and fortifies",
            Role.Guard => "Steady, heavier kit",
            Role.Warden => "Armored transport",
            Role.Mole => "Digs trenches",
            Role.Kite => "Aerial reports",
            _ => "Flies in a relief team"
        };

        Color32 UnitTint(Group g) => !g.Ready || g.Wounded>0 ? accent :
            g.Party>=0 || g.Pending || g.Contact ? amber : g.ActiveOrder ? calm : unitBlue;

        void Sidebar()
        {
            float x = w-Side;
            var panel = new Rect(x,0,Side,h);
            Paint(panel,ink);
            Block(x,0,1,h,steel);
            Hitbox(panel,Action.Block);

            var head = new Rect(x+1,0,Side-1,56);
            if (Hitbox(head,Action.LocateBase,"Show "+Game.DepotName+"   Home",Game.DeploymentBase)) Paint(head,raised);
            Icon(10,x+14,15,25,amber);
            Text(Upper(Game.DepotName),x+48,22,19,white,Type.Heavy,spacing:.9f,max:156);
            Code("NET  "+Upper(Skirmish.RadioName(Game.NetworkTier)),x+48,42,ice,10);
            Code(Pair(Game.Count,Game.Slots),x+Side-14,22,Game.Count>=Game.Slots?accent:paper,14,Align.Right);
            Code("UNITS",x+Side-14,42,quiet,10,Align.Right);
            Block(x+12,56,Side-24,1,steel);

            Stock(new Rect(x+12,62,86,48),11,"SUPPLIES",Number((int)Game.Supplies),amber,
                "Supplies pay for units and buildings. Trucks bring 90 every 45 s.");
            Stock(new Rect(x+102,62,82,48),12,"PEOPLE",Number(Game.Personnel),ice,
                "People join the company with each truck, 12 at a time.");
            var clock = new Rect(x+188,62,Side-200,48);
            Hitbox(clock,Action.LocateBase,"Next delivery at "+Game.Company.Sites[0].Name,0);
            Code("NEXT TRUCK",clock.x+4,clock.y+11,quiet,10);
            Code(Minutes(Game.Inbound.Remaining),clock.x+4,clock.y+31,amber,18);
            float due = 1-Mathf.Clamp01(Game.Inbound.Remaining/(float)(Game.Inbound.Deliveries==0 ? DeliverySchedule.First : DeliverySchedule.Period));
            Block(clock.x+4,clock.yMax-4,clock.width-8,2,Fade(steel,1.6f));
            Block(clock.x+4,clock.yMax-4,(clock.width-8)*due,2,amber);
            Block(x+12,114,Side-24,1,steel);

            // The chart. It shrinks on short windows so four rows of cards still fit.
            float top = 120;
            float mapW = Side-24, mapH = mapW*.8f;
            float room = h-top-26-40-58-(4*80+18);
            if (mapH > room)
            {
                mapH = Mathf.Max(92,room);
                mapW = mapH/.8f;
            }
            Icon(28,x+14,top+4,15,ice);
            Code(play.SelectedPerson>=0?"LOCAL VIEW":"ALDER REACH",x+36,top+12,paper,11);
            ToolIcon(new Rect(x+Side-84,top,34,24),18,Action.Overview,"Whole district   `");
            var toggle = new Rect(x+Side-46,top,34,24);
            bool hot = Hitbox(toggle,Action.Chart,"Large map   M");
            if (hot) Paint(toggle,raised);
            Code("+ M",toggle.center.x,toggle.center.y,hot?amber:paper,11,Align.Center);
            var slot = new Rect(x+12+(Side-24-mapW)*.5f,top+26,mapW,mapH);
            if (ExpandedMap)
            {
                Paint(slot,slate);
                Text("Large map open",slot.center.x,slot.center.y-9,15,quiet,Type.Heavy,Align.Center);
                Code("M  TO CLOSE",slot.center.x,slot.center.y+13,amber,11,Align.Center);
                Hitbox(slot,Action.Chart);
            }
            else chart = slot;

            float y = slot.yMax+12;
            float tw = (Side-24)/4f;
            for (int i=0;i<4;i++)
            {
                var r = new Rect(x+12+i*tw,y,tw-3,28);
                bool on = Tab==i;
                bool over = Hitbox(r,Action.Tab,tabHelp[i],i);
                Paint(r,on?raised:over?slate:Fade(slate,.55f));
                if (on) Block(r.x,r.yMax-2,r.width,2,Keys?amber:paper);
                Text(tabNames[i],r.center.x,r.center.y,12,on?white:quiet,Type.Heavy,Align.Center,.5f,r.width-6);
            }
            y += 34;

            var area = new Rect(x+12,y,Side-24,h-56-y);
            const float gap = 6;
            float cw = (area.width-gap)*.5f;
            float ch = Mathf.Clamp((area.height-gap*3)/4,58,124);
            for (int i=0;i<CardCount;i++)
            {
                var c = new Rect(area.x+(i%2)*(cw+gap),area.y+(i/2)*(ch+gap),cw,ch);
                if (Tab<=1) BuildCard(c,Tab==0?baseCards[i]:defenceCards[i],i);
                else RecruitCard(c,Tab==2?infantryCards[i]:vehicleCards[i],i);
            }

            float fy = h-46;
            Block(x+12,fy-6,Side-24,1,steel);
            ToolIcon(new Rect(x+12,fy,38,34),play.Paused?13:14,Action.Pause,"Pause or resume   Space");
            var speed = new Rect(x+53,fy,38,34);
            if (Hitbox(speed,Action.Speed,"Normal or 4x speed")) Paint(speed,raised);
            Code(play.Fast?"4x":"1x",speed.center.x,speed.center.y,play.Fast?amber:paper,14,Align.Center);
            ToolIcon(new Rect(x+94,fy,38,34),26,Action.Traffic,"Radio log   L");
            ToolIcon(new Rect(x+135,fy,38,34),31,Action.Guide,"Field guide and settings   F1");
            var op = new Rect(x+178,fy,Side-190,34);
            bool overOp = Hitbox(op,Action.Enemy,"Look at the enemy's main FOB   O");
            Paint(op,overOp?raised:slate);
            Icon(10,op.x+8,op.y+9,16,accent);
            Text(Upper(Game.Rival.Sites[0].Name),op.x+30,op.center.y,13,paper,Type.Heavy,spacing:.6f,max:op.width-36);
        }

        void Stock(Rect r,int icon,string label,string value,Color32 tint,string help)
        {
            if (Hitbox(r,Action.Block,help)) Paint(r,raised);
            Icon(icon,r.x+3,r.y+21,17,tint);
            Code(label,r.x+4,r.y+11,quiet,10);
            Code(value,r.x+25,r.y+31,white,18);
        }

        void BuildCard(Rect c,Works type,int index)
        {
            var plan = Blueprint.Of(type);
            string error = Game.BuildError(type,play.First);
            bool active = play.Mode==Tool.Build && play.Construction==type;
            bool over = Hitbox(c,Action.Blueprint,null,(int)type);
            if (over) hint = plan.Name+"  /  "+plan.Description+(error!=null?"  /  "+error:"");
            int building = 0;
            foreach (var job in Game.WorksInProgress) if (job.Type==type) ++building;
            Card(c,Picture(type),plan.Name,plan.Line?Phrase("{0}/m",plan.Cost):Number(plan.Cost),
                plan.Staff,error,over,active,index,building>0?Phrase("{0} BUILDING",building):null);
        }

        void RecruitCard(Rect c,Role role,int index)
        {
            var unit = Profile.Roster[(int)role];
            string error = Game.RecruitError(role);
            bool over = Hitbox(c,Action.Buy,null,(int)role);
            if (over) hint = unit.Name+"  /  "+unit.Description+"  /  "+(error ?? "Click to recruit at "+Game.MusterName(role));
            Card(c,(int)role,unit.Name,Number(unit.Cost),unit.Personnel,error,over,false,index,null);
        }

        // A sidebar card: the rendered model, its name, the price in supplies and
        // people, and why it can't be had right now.
        void Card(Rect c,int picture,string name,string cost,int staff,string error,bool over,bool active,int index,string note)
        {
            bool locked = error!=null && error.StartsWith("Build");
            bool short_ = error!=null && !locked;
            Paint(c,over?raised:slate);
            var well = new Rect(c.x+3,c.y+3,c.width-6,c.height-35);
            Paint(well,Fade(ink,.5f));
            float size = Mathf.Min(well.width,well.height*1.22f);
            Portrait(picture,well.center.x-size*.5f,well.center.y-size*.5f+2,size,locked?.28f:short_?.6f:1);
            if (locked)
            {
                var band = new Rect(well.x,well.center.y-10,well.width,20);
                Paint(band,Fade(ink,.86f));
                Code(Upper(error.Replace("Build a ","Needs ").Replace(" first","")),band.center.x,band.center.y,accent,10,Align.Center);
            }
            else if (note!=null) Code(note,well.xMax-5,well.y+9,amber,9,Align.Right);
            Text(name,c.x+7,c.yMax-23,14,locked?quiet:white,Type.Heavy,max:c.width-14);
            bool cash = error==null || !error.Contains("suppl");
            Icon(11,c.x+6,c.yMax-15,12,cash?amber:accent);
            Code(cost,c.x+21,c.yMax-9,cash?amber:accent,11);
            if (staff>0)
            {
                bool people = error==null || !(error.Contains("personnel") || error.Contains("people"));
                Icon(12,c.x+64,c.yMax-15,12,people?ice:accent);
                Code(Number(staff),c.x+79,c.yMax-9,people?ice:accent,11);
            }
            if (active) Border(c,amber,2);
            else if (over) Border(c,Fade(paper,.5f));
            if (Keys && index<9)
            {
                var key = new Rect(c.x+5,c.y+5,17,17);
                Paint(key,ink);
                Code(Number(index+1),key.center.x,key.center.y,amber,11,Align.Center);
            }
        }

        // Where the panels will be this frame, before anything is drawn.
        void Measure()
        {
            int count = 0;
            foreach (var g in Game.Groups) if (g.Party<0) ++count;
            float pitch = Mathf.Clamp((h-240)/Mathf.Max(1,count),20,29);
            roster = new Rect(0,0,252,18+count*pitch);
            var first = play.First;
            card = default;
            if (first==null)
            {
                if (Game.Count<=3 && Game.Seconds<240 && play.Mode==Tool.Select && !ExpandedMap) card = new Rect(0,h-128,472,128);
            }
            else
            {
                float ph = first.Stats.Human && first.People.Length>6 ? 166 : 138;
                card = new Rect(0,h-ph-18,Mathf.Min(610,w-Side-36)+20,ph+18);
            }
            float cx = (w-Side)*.5f;
            ticker = Dispatches ? new Rect(w-Side-410,0,410,60+Mathf.Min(10,Game.Headquarters.Log.Count)*27) :
                new Rect(cx-220,0,440,130);
        }

        void ToolIcon(Rect rect,int icon,Action action,string help)
        {
            bool hot=Hitbox(rect,action,help);
            if(hot) Paint(rect,raised);
            Icon(icon,rect.center.x-9,rect.center.y-9,18,hot?amber:paper);
        }

        // Every unit, top left. The number matches its field label and destination pin.
        void Roster()
        {
            int count = 0;
            foreach (var g in Game.Groups) if (g.Party<0) ++count;
            float pitch = Mathf.Clamp((h-240)/Mathf.Max(1,count),20,29);
            int slot = 0;
            foreach (var g in Game.Groups)
            {
                if (g.Party>=0) continue;
                bool active = play.Selection.Contains(g);
                var row = new Rect(12,12+slot*pitch,228,pitch-3);
                bool over = Hitbox(row,Action.Group,null,g.Id);
                if (over) hint = g.Stats.Name+"  /  "+g.Activity+"  /  Click again to locate";
                var tint = UnitTint(g);
                Paint(row,active?new Color32(43,66,74,248):over?raised:Fade(ink,.9f));
                Block(row.x,row.y,active?4:2,row.height,tint);
                Code(g.Number,row.x+15,row.center.y,tint,12,Align.Center);
                Icon((int)g.Role,row.x+27,row.center.y-7,14,active?white:paper);
                Text(g.Call,row.x+47,row.center.y,14,white,Type.Heavy,max:76);
                Text(g.Activity,row.xMax-8,row.center.y,13,g.ActiveOrder||g.Wounded>0?tint:quiet,align:Align.Right,max:96);
                ++slot;
            }
            roster = new Rect(0,0,252,18+slot*pitch);
        }

        static string Rank(PersonReport p) => p.Grade switch { "Sgt" => "SGT", "Cpl" => "CPL", "LCpl" => "LCPL", _ => "PVT" };

        string Status(PersonReport p) => p.Condition==Condition.Unable ? "Down" :
            p.Duty switch
            {
                Duty.Carrying => "Carrying", Duty.Assisting => "Helping", Duty.SeekingShelter => "To cover",
                Duty.Working => "Working", Duty.Holding => "At post", Duty.Resting => "Resting",
                Duty.Moving => "Moving", Duty.Recovering => "Recovering", Duty.Evacuated => "Evacuated",
                Duty.Returning => "Returning",
                _ => p.Condition==Condition.Injured ? "Hurt" : p.Sheltered ? "In cover" : "Ready"
            };

        Color32 StatusTint(PersonReport p) => p.Condition==Condition.Unable ? accent :
            p.Condition==Condition.Injured ? amber :
            p.Duty==Duty.SeekingShelter || p.Duty==Duty.Carrying || p.Duty==Duty.Assisting ? amber :
            p.Condition==Condition.Exhausted ? quiet : calm;

        void Selection()
        {
            var g = play.First;
            card = default;
            if (g==null)
            {
                if (Game.Count<=3 && Game.Seconds<240 && play.Mode==Tool.Select && !ExpandedMap) Opening();
                return;
            }
            bool platoon = g.Stats.Human && g.People.Length>6;
            float pw = Mathf.Min(610,w-Side-36), ph = platoon ? 166 : 138;
            var r = new Rect(12,h-ph-12,pw,ph);
            card = new Rect(0,r.y-6,r.xMax+8,h-r.y+6);
            PanelPlate(r,ink);
            if (play.Selection.Count>1) { Several(r); return; }
            if (play.SelectedPerson>=0 && g.Stats.Human) { Soldier(r,g,play.SelectedPerson); return; }
            Unit(r,g);
        }

        void Unit(Rect r,Group g)
        {
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Paint(frame,slate);
            Portrait(g.Stats.Human?9+(int)g.Role:(int)g.Role,frame.x,frame.y,100);
            Block(frame.x,frame.yMax-3,frame.width,3,g.Wounded>0?accent:unitBlue);
            Hitbox(frame,Action.Frame,"Focus   F");
            Code("NET  "+Upper(Skirmish.RadioName(g.Radio)),frame.x+2,frame.yMax+13,quiet,10);
            float left = r.x+120;
            var badge = new Rect(left,r.y+11,22,22);
            Paint(badge,UnitTint(g));
            Text(g.Number,badge.center.x,badge.center.y,14,ink,Type.Heavy,Align.Center);
            string call = Upper(g.Call);
            Text(call,left+30,r.y+22,19,white,Type.Heavy,spacing:.6f);
            Text(g.Stats.Name,left+38+Length(call,19,Type.Heavy,.6f),r.y+23,14,quiet,max:150);
            int queued = Game.Queued(g);
            string detail = g.Activity+(g.ActiveOrder && g.Party<0 && !g.EnRoute && g.Place!=null?"  /  "+g.Place:"")+
                (queued>0?Phrase("  /  {0} more queued",queued):"");
            Text(detail,left,r.y+45,15,g.Pending?amber:g.Wounded>0?accent:ice,max:r.xMax-left-56);
            float cx = r.xMax-44;
            if (g.Party<0) ToolIcon(new Rect(cx,r.y+8,36,30),19,Action.Halt,"Hold   X");
            ToolIcon(new Rect(cx,r.y+42,36,30),18,Action.Frame,"Focus   F");
            if (g.Role==Role.Kestrel) ToolIcon(new Rect(cx,r.y+76,36,30),25,Action.Drop,"Airlift   V");
            else ToolIcon(new Rect(cx,r.y+76,36,30),1,Action.Person,"Inspect a person   I");
            var area = new Rect(left,r.y+58,cx-left-10,r.yMax-r.y-64);
            if (g.Stats.Human) Squad(area,g);
            else
            {
                Text(g.Feedback ?? g.Stats.Description,left,r.y+70,14,quiet,max:area.width);
                var crew = g.People[0];
                Code(Upper(crew.Grade)+"  "+Upper(crew.Name)+"  /  "+Upper(Status(crew)),left,r.y+92,StatusTint(crew),10);
            }
        }

        // Fire teams of the selected unit: rank, name and what each one is doing.
        void Squad(Rect area,Group g)
        {
            int n = g.People.Length;
            int teams = n>=9 ? 3 : n>=6 ? 2 : 1;
            int per = Mathf.CeilToInt(n/(float)teams);
            float colW = (area.width-(teams-1)*6)/teams;
            float rowH = Mathf.Clamp((area.height-12)/per,15,22);
            int fit = 0, hurt = 0;
            foreach (var p in g.People)
            {
                if (p.Condition==Condition.Fit) ++fit;
                else if (p.Condition!=Condition.Exhausted) ++hurt;
            }
            for (int t=0;t<teams;t++)
            {
                float cx = area.x+t*(colW+6);
                if (teams>1) Code(teamNames[t],cx+1,area.y+5,quiet,9);
                for (int j=0;j<per;j++)
                {
                    int i = t*per+j;
                    if (i>=n) break;
                    var p = g.People[i];
                    var cell = new Rect(cx,area.y+(teams>1?11:0)+j*rowH,colW,rowH-2);
                    bool hot = Hitbox(cell,Action.Person,null,i);
                    if (hot) hint = $"{p.Grade} {p.Name}  /  {p.Temper}  /  {Status(p)}  /  {p.Condition}  /  {p.Fatigue:P0} tired";
                    var tint = StatusTint(p);
                    Paint(cell,hot||play.SelectedPerson==i?raised:slate);
                    Block(cell.x,cell.y,2,cell.height,tint);
                    Code(Rank(p),cell.x+6,cell.center.y,quiet,9);
                    Text(p.Name,cell.x+(colW>150?40:36),cell.center.y,12,white,Type.Heavy,max:colW-(colW>150?96:84));
                    Text(Status(p),cell.xMax-4,cell.center.y,11,tint,align:Align.Right,max:52);
                }
            }
            if (teams==1 && area.height>per*rowH+16)
                Code(Phrase("{0} FIT",fit)+(hurt>0?"   "+Phrase("{0} HURT",hurt):""),area.x,area.yMax-4,hurt>0?accent:quiet,10);
        }

        void Soldier(Rect r,Group g,int index)
        {
            var p = g.People[index];
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Paint(frame,slate);
            Portrait(9+(int)g.Role,frame.x,frame.y,100);
            Block(frame.x,frame.yMax-3,frame.width,3,StatusTint(p));
            Hitbox(frame,Action.Frame,"Back to the unit   F");
            float left = r.x+120;
            string title = Upper(p.Grade+" "+p.Name);
            Text(title,left,r.y+22,20,white,Type.Heavy,spacing:.6f);
            Text(g.Call+"  /  "+g.Stats.Name,left+12+Length(title,20,Type.Heavy,.6f),r.y+23,14,quiet,max:200);
            Text(Status(p)+"  /  "+p.Temper+"  /  "+p.Condition,left,r.y+46,15,StatusTint(p),max:r.xMax-left-16);
            // Rank ladder and experience toward the next grade.
            string[] grades = { "PVT", "LCPL", "CPL", "SGT" };
            int[] at = { 0, 12, 30, 60, 100 };
            int grade = p.Experience>=60 ? 3 : p.Experience>=30 ? 2 : p.Experience>=12 ? 1 : 0;
            for (int i=0;i<4;i++)
            {
                var step = new Rect(left+i*58,r.y+62,54,18);
                Paint(step,i==grade?raised:Fade(slate,.7f));
                if (i<=grade) Block(step.x,step.yMax-2,step.width,2,i==grade?amber:Fade(amber,.45f));
                Code(grades[i],step.center.x,step.center.y,i==grade?white:quiet,10,Align.Center);
            }
            float share = Mathf.InverseLerp(at[grade],at[grade+1],p.Experience);
            Code(Phrase("{0} XP",p.Experience),left+240,r.y+71,amber,11);
            Block(left,r.y+86,230,3,Fade(steel,1.4f));
            Block(left,r.y+86,230*share,3,amber);
            Code("FATIGUE",left,r.y+101,quiet,10);
            Block(left+62,r.y+99,120,4,Fade(steel,1.4f));
            Block(left+62,r.y+99,120*Mathf.Clamp01(p.Fatigue),4,p.Fatigue>.7f?accent:ice);
            Code("STRAIN",left+196,r.y+101,quiet,10);
            Block(left+246,r.y+99,100,4,Fade(steel,1.4f));
            Block(left+246,r.y+99,100*Mathf.Clamp01(p.Strain),4,p.Strain>.6f?accent:amber);
            Code($"SEEN {(p.SawAt<0?"--":Clock(p.SawAt))}    HEARD {(p.HeardAt<0?"--":Clock(p.HeardAt))}    F  BACK",left,r.yMax-14,quiet,10);
        }

        void Several(Rect r)
        {
            Text(Phrase("{0} UNITS SELECTED",play.Selection.Count),r.x+14,r.y+22,18,white,Type.Heavy,spacing:.5f);
            Text("Right-click for a shared destination  /  Shift-click to adjust",r.x+14,r.y+44,14,quiet,max:r.width-80);
            float cw = (r.width-72)/2;
            for (int i=0;i<play.Selection.Count && i<8;i++)
            {
                var g = play.Selection[i];
                var cell = new Rect(r.x+12+(i%2)*(cw+6),r.y+58+(i/2)*22,cw,20);
                bool over = Hitbox(cell,Action.Group,g.Stats.Name+"  /  "+g.Activity,g.Id);
                Paint(cell,over?raised:slate);
                Block(cell.x,cell.y,2,cell.height,UnitTint(g));
                Code(g.Number,cell.x+12,cell.center.y,UnitTint(g),11,Align.Center);
                Icon((int)g.Role,cell.x+22,cell.center.y-7,14,paper);
                Text(g.Call,cell.x+41,cell.center.y,13,white,Type.Heavy,max:70);
                Text(g.Activity,cell.xMax-5,cell.center.y,12,quiet,align:Align.Right,max:cw-120);
            }
            float cx = r.xMax-44;
            ToolIcon(new Rect(cx,r.y+8,36,30),19,Action.Halt,"Hold   X");
            ToolIcon(new Rect(cx,r.y+42,36,30),18,Action.Frame,"Focus   F");
        }

        // First minutes: what to do, in the corner where unit cards appear later.
        void Opening()
        {
            var r = new Rect(12,h-122,452,110);
            card = new Rect(0,r.y-6,r.xMax+8,h-r.y+6);
            PanelPlate(r,ink,false);
            Block(r.x,r.y,3,r.height,amber);
            string status = Game.Inbound.Deliveries==0 ? Phrase("First truck in {0}s",Game.Inbound.Remaining) :
                Game.Personnel>0 ? "Supplies and people ready" : "Waiting for people";
            Text("BUILD YOUR BASE, THEN TAKE THEIRS",r.x+16,r.y+20,16,amber,Type.Heavy,spacing:.8f);
            Text(status,r.xMax-14,r.y+20,14,paper,align:Align.Right);
            Text("Pick a building on the right; the crew walks over and builds it. Any unit can build.",r.x+16,r.y+46,14,paper,max:r.width-30);
            Text("The resident force is building at FOB Thorn in the east and will come for you.",r.x+16,r.y+67,14,quiet,max:r.width-30);
            Text("Barracks train platoons. T draws a zigzag trench. Shift queues work.",r.x+16,r.y+88,14,quiet,max:r.width-30);
        }

        // The battle at a glance: both sides' FOBs, and how far any of them is from
        // falling. Click a side to look at its main FOB.
        void Objective()
        {
            float cx = (w-Side)*.5f;
            var r = new Rect(cx-200,12,400,46);
            ticker = new Rect(cx-200,64,400,0);
            PanelPlate(r,ink);
            Block(r.x,r.y,r.width,2,Game.Winner!=0?amber:steel);
            Force[] sides = { Game.Company, Game.Rival };
            for (int i=0;i<2;i++)
            {
                var f = sides[i];
                var cell = new Rect(r.x+6+i*196,r.y+6,192,36);
                bool over = Hitbox(cell,i==0?Action.LocateBase:Action.Enemy,i==0?"Your FOBs. Lose them all and you lose.":
                    "The resident force's FOBs. Take them all to win: stand in one with nobody defending it.",0);
                if (over) Paint(cell,raised);
                var tint = i==0?unitBlue:accent;
                Icon(10,cell.x+6,cell.y+9,18,tint);
                Text(i==0?"YOUR FOBS":"ENEMY FOBS",cell.x+30,cell.y+12,13,paper,Type.Heavy,spacing:.5f);
                int known = 0, held = 0;
                float danger = 0;
                foreach (var site in f.Sites)
                {
                    if (site.Type!=Works.ForwardBase || (i==1 && !site.Seen)) continue;
                    ++known;
                    if (!site.Lost) ++held;
                    if (!site.Lost) danger = Mathf.Max(danger,site.Capture);
                }
                string state = danger>0 ? (i==0 ? Percent(danger).Replace("done","overrun") : Percent(danger).Replace("done","taken")) :
                    Phrase(i==0?"{0} HELD":"{0} STANDING",held);
                Code(state,cell.x+30,cell.y+28,danger>0?(i==0?accent:calm):quiet,10);
                if (danger>0)
                {
                    Block(cell.x+128,cell.y+26,58,4,Fade(steel,1.6f));
                    Block(cell.x+128,cell.y+26,58*danger,4,i==0?accent:calm);
                }
            }
        }

        // Fresh radio traffic under the objective; the whole log on L.
        void Traffic()
        {
            var log = Game.Headquarters.Log;
            if (Dispatches)
            {
                int count = Mathf.Min(10,log.Count);
                var box = new Rect(w-Side-404,12,392,55+count*27);
                PanelPlate(box,ink);
                Code("FIELD TRAFFIC",box.x+16,box.y+21,ice);
                ToolIcon(new Rect(box.xMax-80,box.y+6,30,30),play.Muted?17:16,Action.Sound,"Radio sounds");
                ToolIcon(new Rect(box.xMax-44,box.y+6,30,30),15,Action.Traffic,"Close   L");
                for (int i=0;i<count;++i)
                {
                    var item = log[i];
                    Code(Clock(item.At),box.x+16,box.y+49+i*27,quiet,11);
                    Text(item.Text,box.x+92,box.y+49+i*27,15,item.Urgent?amber:paper,max:284);
                }
                ticker = new Rect(ticker.x,ticker.y,0,0);
                return;
            }
            float y = 64;
            float height = 0;
            for (int i=0;i<Mathf.Min(2,log.Count);i++)
            {
                var item = log[i];
                if (item.At==0 || Game.Ticks-item.At>112) continue;
                float k = Mathf.Clamp01((112-Game.Ticks+item.At)/20f);
                float size = Length(item.Text,15)+48;
                var r = new Rect(ticker.center.x-size*.5f,y+height,size,28);
                Paint(r,Fade(ink,k*.92f));
                Icon(27,r.x+8,r.y+6,16,Fade(item.Urgent?amber:ice,k));
                Text(item.Text,r.x+30,r.y+14,15,Fade(paper,k));
                height += 31;
            }
            ticker = new Rect(ticker.center.x-220,0,440,y+height+4);
        }
    }
}
