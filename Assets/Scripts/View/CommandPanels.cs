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
        static readonly Works[] baseCards = { Works.ForwardBase, Works.Barracks, Works.MotorPool, Works.Helipad, Works.Clinic, Works.Depot, Works.Relay, Works.Bunkhouse, Works.Lookout, Works.FieldSchool };
        static readonly Works[] defenceCards = { Works.Trench, Works.Sandbags, Works.Wire, Works.TankTraps, Works.MGNest, Works.Watchtower, Works.Bunker };
        static readonly Role[] infantryCards = { Role.Line, Role.Scout, Role.Medic, Role.Engineer, Role.Guard, Role.AntiArmor, Role.AirGuard, Role.Sniper, Role.Specialist };
        static readonly Role[] groundCards = { Role.Tank, Role.IFV, Role.AFV, Role.Warden, Role.Mole };
        static readonly Role[] supportCards = { Role.Kite, Role.Kestrel, Role.Hauler, Role.Ambulance, Role.Workshop };
        const int SupportTab = 4;
        Role[] RecruitCards => Tab switch { 2=>infantryCards, 3=>groundCards, _=>supportCards };
        bool FleetCard(int i) => Tab==SupportTab && i==supportCards.Length;
        static int ArtSlot(Role role) => role switch { Role.Hauler=>17, Role.Ambulance=>31, Role.Workshop=>32,
            Role.Sniper=>1,Role.Specialist=>3,
            Role.AntiArmor=>33,Role.AirGuard=>34,Role.Tank=>38,Role.IFV=>39,Role.AFV=>40,_=>(int)role };
        static int Bust(Role role) => role==Role.AntiArmor?35:role==Role.AirGuard?36:9+ArtSlot(role);
        static int Insignia(Role role) => role switch
        {
            Role.AntiArmor=>43,Role.AirGuard=>44,Role.Ambulance=>45,Role.Workshop=>46,
            Role.Sniper=>1,Role.Specialist=>3,
            Role.Tank=>47,Role.IFV=>48,Role.AFV=>49,_=>(int)role
        };
        static readonly string[] tabNames = { "BASE", "DEFENCE", "INF", "GROUND", "AIR/LOG" };
        static readonly float[] tabWidths = { 42, 62, 34, 61, 61 };
        static readonly string[] tabHelp = { "Buildings   Z", "Defences   Z twice", "Infantry / AT and MANPADS teams   R",
            "Ground vehicles / Tank, IFV, AFV, carrier and excavator   R twice", "Aviation and logistics / Aircraft, support vehicles and convoy trucks" };
        static readonly string[] teamNames = { "ALPHA", "BRAVO", "CHARLIE" };
        static readonly string[] grades = { "PVT", "LCPL", "CPL", "SGT" };
        static readonly int[] gradeAt = { 0, 12, 30, 60, 100 };
        readonly System.Collections.Generic.List<Site> lanes = new System.Collections.Generic.List<Site>();
        Rect roster, card, ticker;
        float rosterPitch;

        int CardCount => Tab switch
        {
            0 => baseCards.Length, 1 => defenceCards.Length, _ => RecruitCards.Length+(Tab==SupportTab?1:0)
        };

        public void Press(int i)
        {
            if (i < 0 || i >= CardCount) return;
            if (FleetCard(i)) play.Act(Action.Fleet);
            else if (Tab <= 1) play.Act(Action.Blueprint,(int)(Tab == 0 ? baseCards[i] : defenceCards[i]));
            else play.Act(Action.Buy,(int)RecruitCards[i]);
        }

        // Slots in the Print sheet's portrait block (see Art/hud.py PORTRAITS).
        static int Picture(Works type) => type switch
        {
            Works.Trench => 14, Works.ForwardBase => 18, Works.Clinic => 16, Works.Barracks => 19,
            Works.Depot=>15, Works.Relay=>28, Works.Bunkhouse=>37,
            Works.Lookout=>22, Works.FieldSchool=>37,
            Works.MotorPool => 20, Works.Helipad => 21, Works.Watchtower => 22, Works.Bunker => 23,
            Works.MGNest => 24, Works.Sandbags => 25, Works.Wire => 26, Works.TankTraps => 27, _ => 29
        };

        public static int Glyph(Works type) => type switch
        {
            Works.ForwardBase => 10, Works.Clinic => 2, Works.Barracks => 32, Works.MotorPool => 33,
            Works.Depot=>11, Works.Relay=>27, Works.Bunkhouse=>30,
            Works.Lookout=>35, Works.FieldSchool=>3,
            Works.Helipad => 34, Works.Watchtower => 35, Works.Bunker => 36, Works.MGNest => 37,
            Works.Sandbags => 38, Works.Wire => 39, Works.TankTraps => 40, Works.Trench => 41, _ => 3
        };

        static string Brief(Role role) => role switch
        {
            Role.Line => "6 people, one order",
            Role.Sniper => "Extended reach",
            Role.Specialist => "Fast field defences",
            Role.Scout => "Fast, sees far",
            Role.Medic => "Recovers casualties",
            Role.Engineer => "Builds and fortifies",
            Role.Guard => "Steady, heavier kit",
            Role.Warden => "Armored transport",
            Role.Tank => "Heavy armor",
            Role.IFV => "Infantry supply",
            Role.AFV => "Mobile relay",
            Role.Mole => "Digs trenches",
            Role.Kite => "Aerial reports",
            Role.Hauler => "Mobile supply",
            Role.Ambulance => "Mobile aid",
            Role.Workshop => "Construction support",
            Role.AntiArmor => "AT team",
            Role.AirGuard => "MANPADS team",
            _ => "Flies in a relief team"
        };

        Color32 UnitTint(Group g) => !g.Ready || g.Wounded>0 ? accent :
            g.Party>=0 || g.Pending || g.Contact ? amber : g.ActiveOrder ? calm : unitBlue;

        // Keep older queues visible even after the muster point changes.
        float ProductionRows(float x)
        {
            var jobs=Game.Company.Queue;
            lanes.Clear();
            foreach (var job in jobs)
                if (!lanes.Contains(job.Source)) lanes.Add(job.Source);
            foreach (var site in Game.Sites)
            {
                if (site.Lost || lanes.Contains(site)) continue;
                if (site.Type==Works.ForwardBase ? site==Game.Company.Depot :
                    (site.Type is Works.Barracks or Works.MotorPool or Works.Helipad or Works.Lookout or Works.FieldSchool) && Game.Producer(site.Type)==site)
                    lanes.Add(site);
            }
            // Reserve enough space for five compact rows on the longer tabs.
            float room=h-118-72-92-(CardCount>8?274:250)-56;
            int rowsAvailable=Mathf.Max(1,Mathf.FloorToInt((room+.01f)/22));
            int columns=Mathf.Max(1,(lanes.Count+rowsAvailable-1)/rowsAvailable);
            float width=(Side-22)/columns;
            for (int i=0;i<lanes.Count;i++)
            {
                var source=lanes[i];
                var row=new Rect(x+12+(i%columns)*width,118+(i/columns)*22,width-2,20);
                int first=-1, depth=0;
                for (int j=0;j<jobs.Count;j++)
                    if (jobs[j].Source==source) { if (first<0) first=j; ++depth; }
                bool hot=Hitbox(row,Action.LocateBase,null,Game.Sites.IndexOf(source));
                Paint(row,hot?raised:slate);
                float label=columns==1?84:row.width*.46f;
                Text(source.Name,row.x+5,row.center.y,12,paper,Type.Heavy,max:label-8);
                if (first<0)
                {
                    if (hot) hint="Locate "+source.Name;
                    Text("READY",row.xMax-6,row.center.y,11,calm,Type.Mono,Align.Right,max:row.width-label-6);
                    continue;
                }
                var job=jobs[first];
                bool blocked=job.Left<=0;
                if (hot) hint=$"{source.Name} / {job.Name} / {depth} ordered / "+
                    (blocked?(Game.Count>=Game.Slots?"Need unit slots":"Clear space at exit"):"Click to locate");
                if (columns==1)
                {
                    Text(job.Name,row.x+label,row.center.y,12,white,max:110-20*(depth-1));
                    int slot=0;
                    for (int j=first+1;j<jobs.Count;j++)
                    {
                        var next=jobs[j];
                        if (next.Source!=source) continue;
                        var waiting=new Rect(row.xMax-76-20*(depth-1-slot),row.y,20,20);
                        ++slot;
                        bool hover=Hitbox(waiting,Action.CancelProduction,null,j);
                        if (hover) hint=$"Cancel waiting {next.Name} / Refund {next.Cost} supplies, {next.Staff} people";
                        Icon(hover?15:next.Fleet?11:Insignia(next.Role),waiting.x+3,waiting.y+3,14,hover?accent:quiet);
                    }
                }
                Text(blocked?"BLOCKED":Phrase("{0}s",job.Seconds),row.xMax-24,row.center.y,10,
                    blocked?accent:amber,Type.Mono,Align.Right,max:columns==1?50:row.width-label-24);
                var cancel=new Rect(row.xMax-20,row.y,20,20);
                bool over=Hitbox(cancel,Action.CancelProduction,null,first);
                if (over) hint=$"Cancel {job.Name} at {source.Name} / Refund {job.Cost} supplies, {job.Staff} people";
                Icon(15,cancel.x+3,cancel.y+3,14,over?accent:paper);
            }
            return 118+22*((lanes.Count+columns-1)/columns);
        }

        void NetworkLabel(int tier,float x,float y,Color32 tint)
        {
            Code("NET",x,y,tint,10);
            Code(Upper(Skirmish.RadioName(tier)),x+30,y,tint,10);
        }

        void Sidebar()
        {
            float x = w-Side;
            var panel = new Rect(x,0,Side,h);
            Paint(panel,ink);
            Block(x,0,1,h,steel);
            Hitbox(panel,Action.Block);

            var head = new Rect(x+1,0,Side-1,56);
            if (Hitbox(head,Action.LocateBase,"Show active base",Game.DeploymentBase)) Paint(head,raised);
            Icon(10,x+14,15,25,amber);
            Text(Upper(Game.DepotName),x+48,22,19,white,Type.Heavy,spacing:.9f,max:156);
            NetworkLabel(Game.NetworkTier,x+48,42,ice);
            Code(Phrase("{0} AMMO",Game.Company.Depot.Ammo),x+153,42,ice,10);
            int used=Game.Count+Game.Company.Reserved;
            int slots=Game.Slots;
            Code(Pair(used,slots),x+Side-14,22,used>=slots?accent:paper,14,Align.Right);
            int dead=Game.Headquarters.Fatalities;
            Code(dead>0?Phrase("{0} KIA",dead):"UNITS",x+Side-14,42,dead>0?accent:quiet,10,Align.Right);
            Block(x+12,56,Side-24,1,steel);

            Stock(new Rect(x+12,62,86,48),11,"SUPPLIES",Number((int)Game.Supplies),amber,
                Phrase("90 supplies and 12 people every {0}s after the first truck",Game.Inbound.Interval));
            Stock(new Rect(x+102,62,82,48),12,"PEOPLE",Number(Game.Personnel),ice,
                "People join the company with each truck, 12 at a time.");
            var clock = new Rect(x+188,62,Side-200,48);
            Hitbox(clock,Action.LocateBase,Phrase("Main FOB / {0}s delivery cycle / Add trucks under AIR/LOG",Game.Inbound.Interval),0);
            Code(Phrase("FLEET {0}/4",Game.Inbound.Fleet),clock.x+4,clock.y+11,quiet,10);
            Code(Game.Sites[0].Lost?"OFFLINE":Minutes(Game.Inbound.Remaining),clock.x+4,clock.y+31,amber,18);
            float due = 1-Mathf.Clamp01(Game.Inbound.Remaining/(float)(Game.Inbound.Deliveries==0 ? DeliverySchedule.First : Game.Inbound.Interval));
            Block(clock.x+4,clock.yMax-4,clock.width-8,2,Fade(steel,1.6f));
            Block(clock.x+4,clock.yMax-4,(clock.width-8)*due,2,amber);
            Block(x+12,114,Side-24,1,steel);

            // The chart shrinks on short windows to keep every card reachable.
            int rows = Mathf.Max(4,(CardCount+1)/2);
            float top = ProductionRows(x);
            float mapW = Side-24, mapH = mapW*.8f;
            float room = h-top-72-56-(rows*80+(rows-1)*6);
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
            float tabX = x+12;
            for (int i=0;i<tabNames.Length;i++)
            {
                var r = new Rect(tabX,y,tabWidths[i],28);
                tabX += r.width+3;
                bool on = Tab==i;
                bool over = Hitbox(r,Action.Tab,tabHelp[i],i);
                Paint(r,on?raised:over?slate:Fade(slate,.55f));
                if (on) Block(r.x,r.yMax-2,r.width,2,Keys?amber:paper);
                Text(tabNames[i],r.center.x,r.center.y,11,on?white:quiet,Type.Heavy,Align.Center,.2f,r.width-4);
            }
            y += 34;

            var area = new Rect(x+12,y,Side-24,h-56-y);
            const float gap = 6;
            float cw = (area.width-gap)*.5f;
            float ch = Mathf.Clamp((area.height-gap*(rows-1))/rows,50,124);
            // Share scans across cards, never across HUD updates (even when paused).
            if (Tab<=1)
            {
                System.Array.Clear(buildCounts,0,buildCounts.Length);
                foreach (var job in Game.WorksInProgress) ++buildCounts[(int)job.Type];
            }
            else System.Array.Clear(muster,0,muster.Length);
            for (int i=0;i<CardCount;i++)
            {
                var c = new Rect(area.x+(i%2)*(cw+gap),area.y+(i/2)*(ch+gap),cw,ch);
                if (Tab<=1) BuildCard(c,Tab==0?baseCards[i]:defenceCards[i],i);
                else if (FleetCard(i)) RecruitCard(c,Role.Hauler,i,used>=slots,true);
                else RecruitCard(c,RecruitCards[i],i,used>=slots);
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

        readonly int[] buildCounts=new int[Blueprint.Catalog.Length];
        readonly (Site source,int depth,bool checkedSite)[] muster=new (Site,int,bool)[Blueprint.Catalog.Length];
        (Works type,string error) buildHintKey;
        string buildHint;

        // Ask the simulation for the wording only when its inputs change.
        // The forward-base limit also depends on lost and unfinished posts.
        readonly (Works type,int supplies,int people,string error,bool valid)[] buildChecks=new (Works,int,int,string,bool)[Blueprint.Catalog.Length];
        readonly (Role role,int supplies,int people,bool full,Site source,int depth,string error,bool valid)[] recruitChecks=
            new (Role,int,int,bool,Site,int,string,bool)[Profile.Roster.Length];

        void BuildCard(Rect c,Works type,int index)
        {
            var plan = Blueprint.Of(type);
            ref var check=ref buildChecks[index];
            int supplies=(int)Game.Supplies;
            if (!check.valid || check.type!=type || check.supplies!=supplies || check.people!=Game.Personnel ||
                (type==Works.ForwardBase && supplies>=plan.Cost && Game.Personnel>=plan.Staff))
                check=(type,supplies,Game.Personnel,Game.BuildError(type,play.First),true);
            string error = check.error;
            bool active = play.Mode==Tool.Build && play.Construction==type;
            bool over = Hitbox(c,Action.Blueprint,null,(int)type);
            if (over)
            {
                if (buildHint==null || buildHintKey!=(type,error))
                {
                    buildHintKey=(type,error);
                    buildHint=plan.Adaptable ? $"{plan.Description}  /  Convert: {plan.ConversionCost} supplies + 1 person" :
                        plan.Name+"  /  "+plan.Description+(error!=null?"  /  "+error:"");
                }
                hint=buildHint;
            }
            int building=buildCounts[(int)type];
            Card(c,Picture(type),plan.Name,plan.Line?Phrase("{0}/m",plan.Cost):Number(plan.Cost),
                plan.Staff,plan.Adaptable && Game.Supplies>=plan.ConversionCost && Game.Personnel>0?null:error,
                over,active,index,building>0?Phrase("{0} BUILDING",building):plan.Adaptable?"ADAPT":"");
        }

        void RecruitCard(Rect c,Role role,int index,bool full,bool fleet=false)
        {
            var unit = Profile.Roster[(int)role];
            string error;
            if (fleet) error=Game.FleetError();
            else
            {
                ref var check=ref recruitChecks[index];
                int supplies=(int)Game.Supplies;
                var trains=Blueprint.Trains(role);
                ref var lane=ref muster[(int)trains];
                if (!lane.checkedSite)
                {
                    lane.source=Game.Company.ProductionSite(trains,out lane.depth);
                    lane.checkedSite=true;
                }
                if (!check.valid || check.role!=role || check.supplies!=supplies || check.people!=Game.Personnel ||
                    check.full!=full || check.source!=lane.source || check.depth!=lane.depth)
                    check=(role,supplies,Game.Personnel,full,lane.source,lane.depth,Game.RecruitError(role),true);
                error=check.error;
            }
            bool over = Hitbox(c,fleet?Action.Fleet:Action.Buy,null,(int)role);
            int seconds=fleet?30:Skirmish.Duration(role);
            int n=0;
            Production first=null;
            foreach (var item in Game.Company.Queue)
                if (item.Role==role && item.Fleet==fleet) { first??=item; ++n; }
            bool complete=fleet && Game.Inbound.Fleet>=4;
            if (over)
            {
                string purpose=fleet?complete?"Fleet complete / 28s deliveries":
                    $"{Game.FleetPrice} supplies, 3 people / 30s at motor pool / Next cycle: {(Game.Inbound.Fleet==1?36:Game.Inbound.Fleet==2?31:28)}s":unit.Description;
                hint=complete?purpose:purpose+"  /  "+(n>0?"Right-click cancels last":error??(fleet?"Order truck":$"{seconds}s at {Game.MusterName(role)}"));
            }
            string note=complete?"28s CYCLE":first==null?Phrase("{0}s",seconds):first.Waiting?Phrase("{0} waiting",n):
                first.Left<=0?"BLOCKED":Phrase("{0}s left",first.Seconds);
            Card(c,ArtSlot(role),fleet?"Convoy truck":unit.Name,complete?"MAX":Number(fleet?Game.FleetPrice:unit.Cost),
                complete?0:fleet?3:unit.Personnel,error,over,n>0,index,note);
        }

        // A sidebar card: the rendered model, its name, the price in supplies and
        // people, and why it can't be had right now.
        void Card(Rect c,int picture,string name,string cost,int staff,string error,bool over,bool active,int index,string note)
        {
            bool locked = error!=null && error.StartsWith("Build",System.StringComparison.Ordinal);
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
                string need=error switch
                {
                    "Build a barracks first"=>"NEEDS BARRACKS",
                    "Build a motor pool first"=>"NEEDS MOTOR POOL",
                    "Build a helipad first"=>"NEEDS HELIPAD",
                    "Build a lookout first"=>"NEEDS LOOKOUT",
                    "Build a field school first"=>"NEEDS FIELD SCHOOL",
                    _=>"NEEDS UNIT SLOTS"
                };
                Text(need,band.xMax-4,band.center.y,10,accent,Type.Mono,Align.Right,max:band.width-26);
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
            if (Keys && index<10)
            {
                var key = new Rect(c.x+5,c.y+5,17,17);
                Paint(key,ink);
                Code(Number((index+1)%10),key.center.x,key.center.y,amber,11,Align.Center);
            }
        }

        // Where the panels will be this frame, before anything is drawn.
        void Measure()
        {
            int count = 0;
            foreach (var g in Units) if (g.Party<0 && !g.Archived(Game.Ticks)) ++count;
            rosterPitch = Mathf.Clamp((h-240)/Mathf.Max(1,count),20,29);
            roster = new Rect(0,0,252,18+count*rosterPitch);
            var first = play.First;
            card = default;
            if (first==null)
            {
                if (Game.Count<=3 && Game.Seconds<240 && play.Mode==Tool.Select && !ExpandedMap) card = new Rect(0,h-128,472,128);
            }
            else
            {
                float ph = SelectionHeight;
                card = new Rect(0,h-ph-18,Mathf.Min(610,w-Side-36)+20,ph+18);
            }
            float cx = Mathf.Max(472,(w-Side)*.5f);
            ticker = Dispatches ? new Rect(w-Side-410,0,410,60+Mathf.Min(10,Game.Headquarters.Log.Count)*27) :
                new Rect(cx-220,0,440,130);
        }

        void ToolIcon(Rect rect,int icon,Action action,string help)
        {
            bool hot=Hitbox(rect,action,help);
            if(hot) Paint(rect,raised);
            Icon(icon,rect.center.x-9,rect.center.y-9,18,hot?amber:paper);
        }

        static int StockLimit(Group g) => g.Stats.StockLimit(g.People.Length);

        static string StockAlert(Group g)
        {
            if (g.People==null || g.People.Length==0 || !g.Ready || StockLimit(g)==0) return null;
            if (g.People[0].Reserve==0) return g.Stats.Cargo>0?"Empty":"No reserve";
            return g.People[0].Reserve<=StockLimit(g)/4?"Low stock":null;
        }

        // Every unit, top left. The number matches its field label and destination pin.
        void Roster()
        {
            float pitch = rosterPitch;
            int slot = 0;
            foreach (var g in Units)
            {
                if (g.Party>=0 || g.Archived(Game.Ticks)) continue;
                bool active = play.Selection.Contains(g);
                var row = new Rect(12,12+slot*pitch,228,pitch-3);
                bool over = Hitbox(row,Action.Group,null,g.Id);
                if (over) hint = g.Stats.Name+"  /  "+g.Activity+"  /  Click again to locate";
                var tint = UnitTint(g);
                Paint(row,active?new Color32(43,66,74,248):over?raised:Fade(ink,.9f));
                Block(row.x,row.y,active?4:2,row.height,tint);
                Code(g.Number,row.x+15,row.center.y,tint,12,Align.Center);
                Icon(Insignia(g.Role),row.x+27,row.center.y-7,14,active?white:paper);
                Text(g.Call,row.x+47,row.center.y,14,white,Type.Heavy,max:76);
                string warning=StockAlert(g);
                Text(warning??g.Activity,row.xMax-8,row.center.y,13,warning!=null?amber:g.ActiveOrder||g.Wounded>0?tint:quiet,align:Align.Right,max:96);
                ++slot;
            }
        }

        static string Rank(in PersonReport p) => p.Grade switch { "Sgt" => "SGT", "Cpl" => "CPL", "LCpl" => "LCPL", _ => "PVT" };

        // Age since observation, including transit time. Receipt does not
        // make an old roll call current again.
        int ReportAge(int at) => Mathf.Max(0,(Game.Ticks-at)/20);
        string ReportLabel(int at) => at<0 ? "NO REPORT" :
            Phrase("REPORT {0}s AGO",ReportAge(at));

        (string grade,string name) personKey;
        string personName;
        string PersonName(in PersonReport p)
        {
            var key=(p.Grade,p.Name);
            if (personKey!=key)
            {
                personKey=key;
                personName=p.Grade+" "+p.Name;
            }
            return personName;
        }

        string Status(in PersonReport p) => p.Condition==Condition.Dead ? p.Recovered?"Returned":"KIA" :
            p.Duty==Duty.Evacuated ? "Carried" : p.Condition==Condition.Unable ? "Down" :
            p.Duty switch
            {
                Duty.Carrying => "Carrying", Duty.Assisting => "Helping", Duty.SeekingShelter => "To cover",
                Duty.Working => "Working", Duty.Holding => "At post", Duty.Resting => "Resting",
                Duty.Moving => "Moving", Duty.Recovering => "Recovering", Duty.Evacuated => "Evacuated",
                Duty.Returning => "Returning",
                _ => p.Condition==Condition.Injured ? "Hurt" : p.Sheltered ? "In cover" : "Ready"
            };

        Color32 StatusTint(in PersonReport p) => p.Condition is Condition.Unable or Condition.Dead ? accent :
            p.Condition==Condition.Injured ? amber :
            p.Duty==Duty.SeekingShelter || p.Duty==Duty.Carrying || p.Duty==Duty.Assisting ? amber :
            p.Condition==Condition.Exhausted ? quiet : calm;

        bool SquadControls
        {
            get
            {
                foreach (var g in play.Selection)
                    if (g.Stats.Human && Game.CanOrder(g)) return true;
                return false;
            }
        }
        float SelectionHeight => (play.Selection.Count>6 ? 166 : 138) + (SquadControls ? 34 : 0);

        void Selection()
        {
            var g = play.First;
            card = default;
            if (g==null)
            {
                if (Game.Count<=3 && Game.Seconds<240 && play.Mode==Tool.Select && !ExpandedMap) Opening();
                return;
            }
            float pw = Mathf.Min(610,w-Side-36), ph = SelectionHeight;
            var r = new Rect(12,h-ph-12,pw,ph);
            card = new Rect(0,r.y-6,r.xMax+8,h-r.y+6);
            PanelPlate(r,ink);
            if (SquadControls)
            {
                float half=(r.width-22)*.5f;
                Button(new Rect(r.x+8,r.yMax-34,half,27),"Regroup   C",Action.Regroup);
                Button(new Rect(r.x+14+half,r.yMax-34,half,27),"Find farthest   J",Action.LocateStray);
                r.height-=34;
            }
            if (play.Selection.Count>1) { Several(r); return; }
            if (play.SelectedPerson>=0 && g.Stats.Human) { Soldier(r,g,play.SelectedPerson); return; }
            Unit(r,g);
        }

        void Unit(Rect r,Group g)
        {
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Paint(frame,slate);
            Portrait(g.Stats.Human?Bust(g.Role):ArtSlot(g.Role),frame.x,frame.y,100);
            Block(frame.x,frame.yMax-3,frame.width,3,g.Wounded>0?accent:unitBlue);
            Hitbox(frame,Action.Frame,"Focus   F");
            NetworkLabel(g.Radio,frame.x+2,frame.yMax+13,quiet);
            float left = r.x+120;
            var badge = new Rect(left,r.y+11,22,22);
            Paint(badge,UnitTint(g));
            Text(g.Number,badge.center.x,badge.center.y,14,ink,Type.Heavy,Align.Center);
            string call = Upper(g.Call);
            Text(call,left+30,r.y+22,19,white,Type.Heavy,spacing:.6f);
            float nameX=left+38+Length(call,19,Type.Heavy,.6f);
            float cx = r.xMax-44;
            int capacity=StockLimit(g);
            Text(g.Stats.Name,nameX,r.y+23,14,quiet,max:cx-nameX-(capacity>0?122:10));
            if (capacity>0)
            {
                string alert=StockAlert(g);
                var stock=new Rect(cx-118,r.y+11,110,22);
                Hitbox(stock,Action.Block,g.Stats.Cargo>0?"Park at a stocked FOB or depot to reload":"Resupply at a stocked FOB, depot, parked truck or IFV");
                Text(alert??"Reserve",stock.x,stock.center.y,12,alert==null?quiet:amber,max:55);
                Code(Pair(g.People[0].Reserve,capacity),stock.xMax,stock.center.y,alert==null?ice:amber,10,Align.Right);
            }
            int queued = Game.Queued(g);
            float end=cx-8;
            if (g.Stats.Human && (g.Dead>0 || g.Wounded>0))
            {
                Code(Phrase("{0} KIA",g.Dead),end,r.y+45,g.Dead>0?accent:quiet,11,Align.Right);
                Code(Phrase("{0} HURT",g.Wounded),end-52,r.y+45,g.Wounded>0?accent:quiet,11,Align.Right);
                end-=116;
                string report=ReportLabel(g.ReportedAt);
                Code(report,end,r.y+45,quiet,10,Align.Right);
                end-=Length(report,10,Type.Mono,.22f)+10;
            }
            if (queued>0)
            {
                Code(Phrase("+{0} QUEUED",queued),end,r.y+45,amber,10,Align.Right);
                end-=78;
            }
            string activity=g.Activity;
            float span=end-left;
            bool place=g.ActiveOrder && g.Party<0 && !g.EnRoute && g.Place!=null;
            float used=place?Mathf.Min(span*.65f,Length(activity,15)):span;
            Text(activity,left,r.y+45,15,g.Pending?amber:g.Wounded>0?accent:ice,max:used);
            if (place) Text(g.Place,left+used+8,r.y+45,14,quiet,max:span-used-8);
            if (g.Party<0) ToolIcon(new Rect(cx,r.y+8,36,30),19,Action.Halt,"Hold   X");
            ToolIcon(new Rect(cx,r.y+42,36,30),18,Action.Frame,"Focus   F");
            if (g.Role==Role.Kestrel) ToolIcon(new Rect(cx,r.y+76,36,30),25,Action.Drop,"Airlift   V");
            else ToolIcon(new Rect(cx,r.y+76,36,30),1,Action.Inspect,"Follow a person   I");
            var area = new Rect(left,r.y+58,cx-left-10,r.yMax-r.y-64);
            if (g.Stats.Human) Squad(area,g);
            else
            {
                Text(g.Feedback ?? g.Stats.Description,left,r.y+70,14,quiet,max:area.width);
                var crew = g.People[0];
                Code(Rank(crew),left,r.y+92,quiet,10);
                Code(Upper(crew.Name),left+36,r.y+92,white,10);
                Code(Upper(Status(crew)),left+184,r.y+92,StatusTint(crew),10);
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
                else if (p.Condition is Condition.Injured or Condition.Unable) ++hurt;
            }
            for (int t=0;t<teams;t++)
            {
                float cx = area.x+t*(colW+6);
                if (teams>1) Code(teamNames[t],cx+1,area.y+5,quiet,9);
                for (int j=0;j<per;j++)
                {
                    int i = t*per+j;
                    if (i>=n) break;
                    ref readonly var p = ref g.People[i];
                    var cell = new Rect(cx,area.y+(teams>1?11:0)+j*rowH,colW,rowH-2);
                    bool hot = Hitbox(cell,Action.Person,null,i);
                    if (hot) hint = $"{p.Grade} {p.Name}  /  {p.Temper}  /  {Status(p)}  /  {p.Condition}  /  {p.Ammo} ammo  /  {ReportLabel(p.At)}";
                    var tint = StatusTint(p);
                    Paint(cell,hot||play.SelectedPerson==i?raised:slate);
                    Block(cell.x,cell.y,2,cell.height,tint);
                    Block(cell.x,cell.yMax-2,cell.width*p.Ammo/Person.Pouch,2,p.Ammo<12?amber:ice);
                    Code(Rank(p),cell.x+6,cell.center.y,quiet,9);
                    Text(p.Name,cell.x+(colW>150?40:36),cell.center.y,12,white,Type.Heavy,max:colW-(colW>150?96:84));
                    Text(Status(p),cell.xMax-4,cell.center.y,11,tint,align:Align.Right,max:52);
                }
            }
            if (teams==1 && area.height>per*rowH+16)
                Code(Phrase("{0} FIT",fit),area.x,area.yMax-4,hurt>0?accent:quiet,10);
        }

        (string status,Disposition temper,Condition condition,int ammo) detailKey;
        (int seen,int heard) sensesKey;
        string detailLine,sensesLine;
        void Soldier(Rect r,Group g,int index)
        {
            ref readonly var p = ref g.People[index];
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Paint(frame,slate);
            Portrait(Bust(g.Role),frame.x,frame.y,100);
            Block(frame.x,frame.yMax-3,frame.width,3,StatusTint(p));
            Hitbox(frame,Action.Frame,"Back to the unit   F");
            float left = r.x+120;
            Text(Rank(p),left,r.y+22,20,white,Type.Heavy,spacing:.6f,max:54);
            Text(Upper(p.Name),left+60,r.y+22,20,white,Type.Heavy,spacing:.6f,max:176);
            Text(g.Call,left+250,r.y+23,14,quiet,max:94);
            Text(g.Stats.Name,left+352,r.y+23,14,quiet,max:120);
            var detail=(Status(p),p.Temper,p.Condition,p.Ammo);
            if (detailKey!=detail)
            {
                detailKey=detail;
                detailLine=$"{detailKey.status}  /  {p.Temper}  /  {p.Condition}  /  Ammo {p.Ammo}";
            }
            Text(detailLine,left,r.y+46,15,StatusTint(p),max:r.xMax-left-130);
            Code(ReportLabel(p.At),r.xMax-16,r.y+46,quiet,10,Align.Right);
            // Rank ladder and experience toward the next grade.
            int grade = p.Experience>=60 ? 3 : p.Experience>=30 ? 2 : p.Experience>=12 ? 1 : 0;
            for (int i=0;i<4;i++)
            {
                var step = new Rect(left+i*58,r.y+62,54,18);
                Paint(step,i==grade?raised:Fade(slate,.7f));
                if (i<=grade) Block(step.x,step.yMax-2,step.width,2,i==grade?amber:Fade(amber,.45f));
                Code(grades[i],step.center.x,step.center.y,i==grade?white:quiet,10,Align.Center);
            }
            float share = Mathf.InverseLerp(gradeAt[grade],gradeAt[grade+1],p.Experience);
            Code(Phrase("{0} XP",p.Experience),left+240,r.y+71,amber,11);
            Block(left,r.y+86,230,3,Fade(steel,1.4f));
            Block(left,r.y+86,230*share,3,amber);
            Code("FATIGUE",left,r.y+101,quiet,10);
            Block(left+62,r.y+99,120,4,Fade(steel,1.4f));
            Block(left+62,r.y+99,120*Mathf.Clamp01(p.Fatigue),4,p.Fatigue>.7f?accent:ice);
            Code("STRAIN",left+196,r.y+101,quiet,10);
            Block(left+246,r.y+99,100,4,Fade(steel,1.4f));
            Block(left+246,r.y+99,100*Mathf.Clamp01(p.Strain),4,p.Strain>.6f?accent:amber);
            var senses=(p.SawAt/20,p.HeardAt/20);
            if (p.SawAt<0) senses.Item1=-1;
            if (p.HeardAt<0) senses.Item2=-1;
            if (sensesLine==null || sensesKey!=senses)
            {
                sensesKey=senses;
                sensesLine=$"SEEN {(p.SawAt<0?"--":Clock(p.SawAt))}    HEARD {(p.HeardAt<0?"--":Clock(p.HeardAt))}    F  BACK";
            }
            Code(sensesLine,left,r.yMax-14,quiet,10);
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
                bool over = Hitbox(cell,Action.Group,null,g.Id);
                if (over) hint=g.Stats.Name+"  /  "+g.Activity;
                Paint(cell,over?raised:slate);
                Block(cell.x,cell.y,2,cell.height,UnitTint(g));
                Code(g.Number,cell.x+12,cell.center.y,UnitTint(g),11,Align.Center);
                Icon(Insignia(g.Role),cell.x+22,cell.center.y-7,14,paper);
                Text(g.Call,cell.x+41,cell.center.y,13,white,Type.Heavy,max:70);
                string alert=StockAlert(g);
                Text(alert??g.Activity,cell.xMax-5,cell.center.y,12,alert==null?quiet:amber,align:Align.Right,max:cw-120);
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
            Text("BUILD YOUR BASE, THEN TAKE THEIRS",r.x+16,r.y+20,16,amber,Type.Heavy,spacing:.8f,max:260);
            Text(status,r.xMax-14,r.y+20,14,paper,align:Align.Right,max:150);
            Text("Pick a building on the right; the crew walks over and builds it. Any unit can build.",r.x+16,r.y+46,14,paper,max:r.width-30);
            Text("The resident force is building at FOB Thorn in the east and will come for you.",r.x+16,r.y+67,14,quiet,max:r.width-30);
            Text("Lookout trains sniper pairs. Field school trains specialists.",r.x+16,r.y+88,14,quiet,max:r.width-30);
        }

        // The battle at a glance: both sides' FOBs, and how far any of them is from
        // falling. Click a side to look at its main FOB.
        void Objective()
        {
            float cx = Mathf.Max(472,(w-Side)*.5f);
            var r = new Rect(cx-200,12,400,46);
            ticker = new Rect(cx-200,64,400,0);
            PanelPlate(r,ink);
            Block(r.x,r.y,r.width,2,Game.Winner!=0?amber:steel);
            for (int i=0;i<2;i++)
            {
                var f = i==0?Game.Company:Game.Rival;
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
                string state = danger>0 ? Phrase(i==0?"{0}% overrun":"{0}% taken",Mathf.RoundToInt(danger*100)) :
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
