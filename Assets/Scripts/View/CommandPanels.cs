using System.Collections.Generic;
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
        readonly struct Choice
        {
            public readonly Action Command;
            public readonly int Id;
            public Choice(Works type) => (Command,Id)=(Action.Blueprint,(int)type);
            public Choice(Role role,Action command=Action.Buy) => (Command,Id)=(command,(int)role);
        }
        static readonly (string name,float width,string help,Choice[] cards)[] tabs =
        {
            ("BASE",42,"Buildings   Z",new Choice[] {
                new(Works.ForwardBase),new(Works.Outpost),new(Works.Research),new(Works.Clinic),
                new(Works.Depot),new(Works.Relay),new(Works.Bunkhouse) }),
            ("DEFENCE",62,"Defences   Z twice",new Choice[] {
                new(Works.Trench),new(Works.Sandbags),new(Works.Wire),new(Works.TankTraps),new(Works.MGNest),new(Works.Bunker) }),
            ("INF",34,"Infantry squads and specialist teams   R",new Choice[] {
                new(Role.Line),new(Role.Scout),new(Role.Medic),new(Role.Engineer),new(Role.Guard),
                new(Role.AntiArmor),new(Role.Mortar),new(Role.Sniper),new(Role.Specialist),new(Role.Drone) }),
            ("GROUND",61,"Ground vehicles   R twice",new Choice[] {
                new(Role.Tank),new(Role.IFV),new(Role.AFV),new(Role.Warden),new(Role.Mole) }),
            ("SUPPORT",61,"Support vehicles and convoy trucks   R three times",new Choice[] {
                new(Role.Hauler),new(Role.Ambulance),new(Role.Workshop),new(Role.Hauler,Action.Fleet) })
        };
        Choice[] Cards => tabs[Tab].cards;
        static readonly string[] teamNames = { "ALPHA", "BRAVO" };
        internal bool ResearchOpen;
        int lastEarned, award;
        float awardUntil;
        static readonly string rewardHelp=$"Enemy losses earn {ResearchNode.PersonPoints} RP per person, {ResearchNode.VehiclePoints} per vehicle.";
        internal Site Outpost;
        internal bool DetailsOpen => ResearchOpen || Outpost!=null;
        static readonly Role[] postTeams={Role.Scout,Role.Guard,Role.Medic,Role.Sniper,Role.AntiArmor,Role.Specialist};
        readonly Dictionary<Site,int> busy = new();
        readonly List<int> lanes = new();
        readonly List<List<int>> orders = new();
        readonly Dictionary<(Role,bool),(Production first,int count,bool waiting)> queued = new();
        Rect roster, card, ticker, objectiveBounds;
        const int RosterPitch=26, PageBar=30;
        int rosterStart, rosterRows;
        Group rosterFocus;
        Skirmish rosterGame;

        internal static int RowsThatFit(float bottom,int count)
        {
            int rows=Mathf.FloorToInt((bottom-18)/RosterPitch);
            return Mathf.Max(1,count<=rows ? rows : Mathf.FloorToInt((bottom-18-PageBar)/RosterPitch));
        }

        internal void PageRoster(int direction)
        {
            rosterStart+=direction*rosterRows;
            SetVerticesDirty();
        }

        public void Press(int i)
        {
            if ((uint)i >= Cards.Length) return;
            var choice=Cards[i];
            play.Act(choice.Command,choice.Id);
        }

        // Art/hud.py packs unit portraits by Role, then busts in the same
        // infantry order as the individual faces. Icons have their own slots.
        static int Insignia(Role role) => role switch
        {
            Role.Hauler=>9, Role.Ambulance=>45, Role.Workshop=>46, Role.AntiArmor=>43,
            Role.Tank=>47, Role.IFV=>48, Role.AFV=>49, Role.Sniper=>50, Role.Specialist=>51, Role.Drone=>53, Role.Mortar=>52, _=>(int)role
        };
        static int InfantryIndex(Role role) => role switch
        {
            Role.AntiArmor=>5, Role.Sniper=>6, Role.Specialist=>7, Role.Drone=>(int)Role.Scout, Role.Mortar=>8, _=>(int)role
        };
        // The mortar team came after the building portraits filled their rows,
        // so its team portrait and bust sit after them.
        static int Picture(Role role) => role==Role.Drone ? 42 : role==Role.Mortar ? 40 : (int)role;
        static int Bust(Role role) => role==Role.Drone ? 43 : role==Role.Mortar ? 41 : 16+InfantryIndex(role);

        static (int picture,int icon) Art(Works type) => type switch
        {
            Works.Trench=>(24,41), Works.ForwardBase=>(25,10), Works.Clinic=>(26,2), Works.Research=>(38,27),
            Works.Depot=>(36,11), Works.Relay=>(37,27), Works.Bunkhouse=>(38,30),
            Works.Bunker=>(31,36), Works.Outpost=>(31,10), Works.MGNest=>(32,37), Works.Sandbags=>(33,38),
            Works.Wire=>(34,39), Works.TankTraps=>(35,40), _=>(27,3)
        };
        public static int Glyph(Works type) => Art(type).icon;

        Color32 UnitTint(Group g) => !g.Ready || g.Wounded>0 ? accent :
            g.Party>=0 || g.Pending || g.Contact || g.Damaged ? amber : g.ActiveOrder ? calm : unitBlue;

        // Rebuild from queue order, including while paused: cancelling a head
        // promotes the next order before the simulation updates its Waiting flag.
        float ProductionRows(float x)
        {
            var jobs=Game.Company.Queue;
            busy.Clear();
            lanes.Clear();
            queued.Clear();
            for (int i=0;i<jobs.Count;i++)
            {
                var job=jobs[i];
                if (!busy.TryGetValue(job.Source,out int lane))
                {
                    lane=lanes.Count;
                    busy.Add(job.Source,lane);
                    lanes.Add(-1);
                    if (lane==orders.Count) orders.Add(new());
                    orders[lane].Clear();
                }
                orders[lane].Add(i);
                if (job.Outpost!=Outpost) continue;
                var key=(job.Role,job.Fleet);
                queued.TryGetValue(key,out var entry);
                if (entry.first==null || !job.Waiting && entry.waiting)
                    (entry.first,entry.waiting)=(job,job.Waiting);
                ++entry.count;
                queued[key]=entry;
            }
            var active=Outpost?.Parent ?? Game.Company.Depot;
            for (int i=0;i<Game.Sites.Count;i++)
            {
                var site=Game.Sites[i];
                if (busy.TryGetValue(site,out int lane)) lanes[lane]=i;
                else if (site==active && !site.Lost) lanes.Add(i);
            }
            // Reserve enough space for five compact rows on the longer tabs.
            const int start=150;
            float room=h-start-72-92-(Cards.Length>8?274:250)-56;
            int rowsAvailable=Mathf.Max(1,Mathf.FloorToInt((room+.01f)/22));
            int columns=Mathf.Max(1,(lanes.Count+rowsAvailable-1)/rowsAvailable);
            float width=(Side-22)/columns;
            for (int rowIndex=0;rowIndex<lanes.Count;rowIndex++)
            {
                int siteIndex=lanes[rowIndex];
                if (siteIndex<0) continue;
                var source=Game.Sites[siteIndex];
                var row=new Rect(x+12+(rowIndex%columns)*width,start+(rowIndex/columns)*22,width-2,20);
                bool hot=Hitbox(row,Action.LocateBase,null,siteIndex);
                Paint(row,hot?raised:slate);
                float label=columns==1?84:row.width*.46f;
                Text(source.Name,row.x+5,row.center.y,12,paper,Type.Heavy,max:label-8);
                if (rowIndex>=busy.Count)
                {
                    if (hot) hint=Join("Locate ",source.Name);
                    Text("READY",row.xMax-6,row.center.y,11,calm,Type.Mono,Align.Right,max:row.width-label-6);
                    continue;
                }
                var indices=orders[rowIndex];
                int first=indices[0],depth=indices.Count;
                var job=jobs[first];
                bool blocked=job.Left<=0;
                if (hot)
                {
                    string status=blocked ? BlockReason(job) : "Click to locate";
                    string route=job.Outpost==null ? source.Name : Join(source.Name," to ",job.Outpost.Name);
                    hint=Join(route," / ",job.Name,Join(Phrase(" / {0} ordered / ",depth),status));
                }
                float progress=blocked ? Mathf.Clamp01(job.RefundIn(Game.Ticks)/(float)Production.RefundSeconds) :
                    Mathf.Clamp01(1-job.Left/(float)job.DurationTicks);
                Block(row.x+2,row.yMax-2,(row.width-4)*progress,2,blocked?accent:calm);
                if (columns==1)
                {
                    Text(job.Name,row.x+label,row.center.y,12,white,max:110-20*(depth-1));
                    for (int slot=1;slot<depth;slot++)
                    {
                        int j=indices[slot];
                        var next=jobs[j];
                        var waiting=new Rect(row.xMax-76-20*(depth-slot),row.y,20,20);
                        bool hover=Hitbox(waiting,Action.CancelProduction,null,j);
                        if (hover) hint=RefundHint(next,true);
                        Icon(hover?15:next.Fleet?11:Insignia(next.Role),waiting.x+3,waiting.y+3,14,hover?accent:quiet);
                    }
                }
                Text(blocked?BlockClock(job):Phrase("{0}s",job.Seconds),row.xMax-24,row.center.y,10,
                    blocked?accent:amber,Type.Mono,Align.Right,max:columns==1?50:row.width-label-24);
                var cancel=new Rect(row.xMax-20,row.y,20,20);
                bool over=Hitbox(cancel,Action.CancelProduction,null,first);
                if (over) hint=RefundHint(job,false);
                Icon(15,cancel.x+3,cancel.y+3,14,over?accent:paper);
            }
            return start+22*((lanes.Count+columns-1)/columns);
        }

        string BlockClock(Production job)
        {
            int left=job.RefundIn(Game.Ticks);
            if (left<0) return "BLOCKED";
            return Phrase(Game.Count>=Game.Slots ? "FULL {0}s" : "EXIT {0}s",left);
        }

        string BlockReason(Production job)
        {
            string reason=Game.Count>=Game.Slots ? "Need another unit slot" : "Clear space at exit";
            int left=job.RefundIn(Game.Ticks);
            return left<0 ? reason : Join(reason,Phrase(" / Refund in {0}s if still blocked",left));
        }

        string RefundHint(Production job,bool waiting)
        {
            var label=waiting?Join("Cancel waiting ",job.Name):Join("Cancel ",job.Name," at ",job.Source.Name);
            return Join(label,Phrase(" / Refund {0} supplies, ",job.Cost),Phrase("{0} people",job.Staff));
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
            var depot=Game.Company.Depot;
            if (Hitbox(head,Action.LocateBase,null,Game.Sites.IndexOf(depot)))
            {
                Paint(head,raised);
                hint=Join(depot.Name,"  /  ",StockReport(depot),"  /  Click to locate");
            }
            Icon(10,x+14,15,25,amber);
            Text(Upper(depot.Name),x+48,22,19,white,Type.Heavy,spacing:.9f,max:156);
            NetworkLabel(Game.NetworkTier,x+48,42,ice);
            int stores=Game.ReportedStores(depot);
            Code(stores<0?"-- AMMO":Phrase("{0} AMMO",stores),x+153,42,stores<0?quiet:ice,10);
            int used=Game.Count+Game.Company.Reserved;
            int slots=Game.Slots;
            Code(Pair(used,slots),x+Side-14,22,used>=slots?accent:paper,14,Align.Right);
            int dead=Game.Headquarters.Fatalities;
            Code(dead>0?Phrase("{0} KIA",dead):"UNITS",x+Side-14,42,dead>0?accent:quiet,10,Align.Right);
            Block(x+12,56,Side-24,1,steel);

            Stock(new Rect(x+12,62,86,48),11,"SUPPLIES",Number((int)Game.Supplies),amber,
                Phrase(deliveryHelp,Game.Inbound.Interval));
            Stock(new Rect(x+102,62,82,48),12,"PEOPLE",Number(Game.Personnel),ice,
                Phrase("Each truck brings {0} people.",DeliverySchedule.Recruits));
            var clock = new Rect(x+188,62,Side-200,48);
            var inbound=Game.Inbound;
            bool offline=Game.Sites[0].Lost;
            if (Hitbox(clock,Action.LocateBase,null,0))
                hint=offline ? "Main FOB lost / Delivery clock stopped" :
                    Join(Phrase("Fleet {0}/4",inbound.Fleet),Phrase(" / Next delivery in {0}s",inbound.Remaining),
                        Phrase(" / Then every {0}s",inbound.Interval)," / Add trucks under SUPPORT");
            string leg=offline || !inbound.Visible ? Phrase("FLEET {0}/4",inbound.Fleet) :
                inbound.State==Freight.Unloading ? "UNLOADING" : inbound.State==Freight.Homebound ? "RETURNING" : "INBOUND";
            Code(leg,clock.x+4,clock.y+11,!offline && inbound.Visible?ice:quiet,10);
            Code(offline?"OFFLINE":Minutes(inbound.Remaining),clock.x+4,clock.y+31,offline?accent:amber,18);
            Block(clock.x+4,clock.yMax-4,clock.width-8,2,Fade(steel,1.6f));
            Block(clock.x+4,clock.yMax-4,(clock.width-8)*inbound.CycleProgress,2,offline?quiet:amber);
            Block(x+12,114,Side-24,1,steel);

            if (Outpost!=null && (Outpost.Lost || Outpost.Host.Collapsed)) Outpost=null;
            var research=new Rect(x+12,119,Side-24,27);
            bool hover=Hitbox(research,Action.Research,"Research tree   U   /   Earn RP from enemy losses");
            Paint(research,ResearchOpen || hover?raised:slate);
            Icon(27,research.x+7,research.y+5,17,ResearchOpen?amber:ice);
            Text(ResearchOpen?"Close research":"Research",research.x+31,research.center.y,15,white,Type.Heavy);
            int earned=Game.Company.EarnedPoints;
            if (earned!=lastEarned)
            {
                int gain=earned-lastEarned;
                award=gain<=0 ? 0 : Time.unscaledTime<awardUntil ? award+gain : gain;
                lastEarned=earned;
                awardUntil=Time.unscaledTime+2.5f;
            }
            if (award>0 && Time.unscaledTime<awardUntil)
                Code(Phrase("+{0}",award),research.x+150,research.center.y,calm,13);
            else Code("U",research.x+150,research.center.y,quiet,11);
            Code(Phrase("{0} RP",Game.Company.ResearchPoints),research.xMax-9,research.center.y,amber,14,Align.Right);

            // The chart shrinks on short windows to keep every card reachable.
            int rows = DetailsOpen ? 4 : Mathf.Max(4,(Cards.Length+1)/2);
            float top = ProductionRows(x);
            float mapW = Side-24, mapH = mapW*.8f;
            float room = h-top-72-56-(rows*80+(rows-1)*6);
            if (mapH > room)
            {
                mapH = Mathf.Max(92,room);
                mapW = mapH/.8f;
            }
            Icon(28,x+14,top+4,15,ice);
            Code(ChartTitle,x+36,top+12,paper,11);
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
            for (int i=0;i<tabs.Length;i++)
            {
                var r = new Rect(tabX,y,tabs[i].width,28);
                tabX += r.width+3;
                bool on = Tab==i && !DetailsOpen;
                bool over = Hitbox(r,Action.Tab,tabs[i].help,i);
                Paint(r,on?raised:over?slate:Fade(slate,.55f));
                if (on) Block(r.x,r.yMax-2,r.width,2,Keys?amber:paper);
                Text(tabs[i].name,r.center.x,r.center.y,11,on?white:quiet,Type.Heavy,Align.Center,.2f,r.width-4);
            }
            y += 34;

            var area = new Rect(x+12,y,Side-24,h-56-y);
            if (ResearchOpen) ResearchTree(area);
            else if (Outpost!=null) PostOrders(area,used>=slots);
            else ShowCards(area,rows,used>=slots);

            float fy = h-46;
            Block(x+12,fy-6,Side-24,1,steel);
            var pause=new Rect(x+12,fy,38,34);
            if (play.Paused)
            {
                // Tooltips and placement take over the message line. Leave a
                // visible resume control even while planning a chain of work.
                bool over=Hitbox(pause,Action.Pause,"Resume   Space");
                Paint(pause,over?paper:amber);
                Icon(13,pause.center.x-7,fy+3,14,ink);
                Text("PAUSED",pause.center.x,fy+25,9,ink,Type.Heavy,Align.Center,max:34);
            }
            else ToolIcon(pause,14,Action.Pause,"Pause   Space");
            var speed=new Rect(pause.xMax+4,fy,32,34);
            for (int rate=0;rate<=4;rate++)
            {
                string label=rate==0?"0.5x":Phrase("{0}x",rate);
                bool active=play.MatchSpeed==(rate==0?.5f:rate);
                bool over=Hitbox(speed,Action.Speed,null,rate==0?FieldGame.HalfSpeed:rate);
                if (over) hint=Join(play.Paused?"Set resume speed to ":"Play at ",label,
                    Phrase("   /   Period (.) toggles 1x and {0}x",play.Prefs.Fast.Value));
                Paint(new Rect(speed.x,fy,speed.width-1,34),active?amber:over?raised:slate);
                Code(label,speed.center.x,speed.center.y,active?ink:paper,rate==0?11:13,Align.Center);
                speed.x+=speed.width;
                speed.width=24;
            }
            ToolIcon(new Rect(x+186,fy,32,34),26,Action.Traffic,"Radio log   L");
            ToolIcon(new Rect(x+219,fy,32,34),31,Action.Menu,"Match menu   /   Settings   Esc   /   Field guide   F1");
            var op = new Rect(x+252,fy,32,34);
            bool overOp = Hitbox(op,Action.Enemy,Join("Enemy FOB: ",Game.Rival.Sites[0].Name,"   O"));
            Paint(op,overOp?raised:slate);
            Icon(10,op.x+7,op.y+8,18,accent);
        }

        void ShowCards(Rect area,int rows,bool full)
        {
            const float gap = 6;
            float cw = (area.width-gap)*.5f;
            float ch = Mathf.Clamp((area.height-gap*(rows-1))/rows,50,124);
            // Share scans across cards, never across HUD updates (even when paused).
            if (Cards[0].Command==Action.Blueprint)
            {
                System.Array.Clear(buildCounts,0,buildCounts.Length);
                foreach (var job in Game.WorksInProgress) ++buildCounts[(int)job.Type];
            }
            for (int i=0;i<Cards.Length;i++)
            {
                var c = new Rect(area.x+(i%2)*(cw+gap),area.y+(i/2)*(ch+gap),cw,ch);
                var choice=Cards[i];
                bool over=Hitbox(c,choice.Command,null,choice.Id);
                if (choice.Command==Action.Blueprint) BuildCard(c,(Works)choice.Id,i,over);
                else RecruitCard(c,(Role)choice.Id,i,full,choice.Command==Action.Fleet,over);
            }
        }

        void ResearchTree(Rect area)
        {
            var f=Game.Company;
            bool lab=f.HasLab;
            bool build=!lab && !BuildingLab();
            var head=new Rect(area.x,area.y,area.width,47);
            if (build)
            {
                var plan=Blueprint.Of(Works.Research);
                bool hot=Hitbox(head,Action.Blueprint,Game.BuildError(Works.Research) ?? plan.Description,(int)Works.Research);
                Paint(head,hot?raised:slate);
                Text("Build research lab",head.x+9,head.y+13,15,amber,Type.Heavy);
                Code(Join(Number(plan.Cost)," SUP / ",Number(plan.Staff)," PPL"),head.xMax-8,head.y+13,ice,10,Align.Right);
            }
            else
                Text(lab?"Company research":"Lab under construction",head.x+6,head.y+13,16,lab?white:amber,Type.Heavy);
            Text(rewardHelp,head.x+6,head.y+34,13,quiet,max:area.width-12);

            const float link=18;
            float width=(area.width-link)*.5f;
            float pitch=Mathf.Min(118,(area.height-48)/3);
            int branch=-1;
            foreach (var node in ResearchNode.Tree)
            {
                bool child=node.Requires.HasValue;
                if (!child) ++branch;
                var state=f.Status(node);
                bool learned=state==StudyState.Learned;
                bool available=state!=StudyState.Locked;
                bool ready=state==StudyState.Ready;
                var rect=new Rect(area.x+(child?width+link:0),area.y+54+branch*pitch,width,pitch-6);
                if (child)
                {
                    var end=new Vector2(rect.x-3,rect.center.y);
                    var tint=available?calm:quiet;
                    Stroke(end+Vector2.left*(link-3),end,1.5f,tint);
                    Stroke(end+new Vector2(-5,-4),end,1.5f,tint);
                    Stroke(end+new Vector2(-5,4),end,1.5f,tint);
                }
                bool over=Hitbox(rect,Action.Study,null,(int)node.Id);
                if (over)
                    hint=Join(node.Benefit,"  /  ",f.StudyError(node.Id) ?? Phrase("Spend {0} research points",node.Cost));
                Paint(rect,over?raised:slate);
                Color32 tintNode=learned?calm:ready?amber:quiet;
                Block(rect.x,rect.y,3,rect.height,tintNode);
                float mid=rect.center.y;
                if (rect.height>84)
                {
                    int icon=node.Unlock.HasValue ? Insignia(node.Unlock.Value) :
                        node.Id==Tech.Logistics ? Insignia(Role.Hauler) : node.Id==Tech.Recovery ? Insignia(Role.Medic) : Glyph(Works.Trench);
                    Icon(icon,rect.x+8,rect.y+7,19,tintNode);
                    mid+=10;
                }
                Text(node.Name,rect.x+9,mid-19,15,available?white:quiet,Type.Heavy,max:width-14);
                Text(node.Benefit,rect.x+9,mid,13,available?paper:quiet,max:width-14);
                Code(learned?"LEARNED":Phrase("{0} RP",node.Cost),rect.x+9,mid+20,tintNode,11);
                if (!available) Code("LOCKED",rect.xMax-6,mid+20,quiet,10,Align.Right);
                if (ready || over) Border(rect,tintNode);
            }

            bool BuildingLab()
            {
                foreach (var job in Game.WorksInProgress) if (job.Type==Works.Research) return true;
                return false;
            }
        }

        void PostOrders(Rect area,bool full)
        {
            var post=Outpost;
            int id=Game.Sites.IndexOf(post);
            Text(post.Name,area.x+4,area.y+12,17,white,Type.Heavy,max:148);
            Code(Phrase("{0} FREE",Game.PostVacancies(Game.Company,post)),area.xMax-6,area.y+12,ice,12,Align.Right);
            var road=new Rect(area.x,area.y+26,area.width,26);
            bool hot=Hitbox(road,Action.Route,"Change the priority of supply deliveries",id);
            Paint(road,hot?raised:slate);
            Text(post.Parent==null?"No supply FOB":Join("From ",post.Parent.Name),road.x+7,road.center.y,14,paper,Type.Heavy,max:140);
            Code(post.Priority==Urgency.Normal?"ROAD NORMAL":post.Priority==Urgency.High?"ROAD HIGH":"ROAD PAUSED",
                road.xMax-7,road.center.y,hot?amber:ice,11,Align.Right);
            Text("Reinforcements walk here and take up posts.",area.x+4,area.y+67,13,quiet,max:area.width-8);
            float width=(area.width-6)*.5f, pitch=(area.height-79)/3;
            for (int i=0;i<postTeams.Length;i++)
            {
                var rect=new Rect(area.x+(i%2)*(width+6),area.y+80+i/2*pitch,width,pitch-6);
                var role=postTeams[i];
                bool over=Hitbox(rect,Action.Buy,null,(int)role);
                RecruitCard(rect,role,i,full,false,over);
            }
        }

        static readonly string deliveryHelp=$"{DeliverySchedule.Stores} supplies and {DeliverySchedule.Recruits} people every {{0}}s after the first truck";
        void Stock(Rect r,int icon,string label,string value,Color32 tint,string help)
        {
            if (Hitbox(r,Action.Block,help)) Paint(r,raised);
            Icon(icon,r.x+3,r.y+21,17,tint);
            Code(label,r.x+4,r.y+11,quiet,10);
            Code(value,r.x+25,r.y+31,white,18);
        }

        readonly int[] buildCounts=new int[Blueprint.Catalog.Length];

        // Ask the simulation for the wording only when its inputs change.
        // The forward-base limit also depends on lost and unfinished posts.
        readonly ((int supplies,int people)? key,string error)[] buildChecks=new ((int,int)?,string)[Blueprint.Catalog.Length];
        readonly ((int supplies,int people,bool full,Site source,int depth,int fleet,bool lost,bool ordered,bool locked,Site post,int places) key,string error,bool valid)[] recruitChecks=
            new ((int,int,bool,Site,int,int,bool,bool,bool,Site,int),string,bool)[Profile.Roster.Length+1];

        void BuildCard(Rect c,Works type,int index,bool over)
        {
            var plan = Blueprint.Of(type);
            ref var check=ref buildChecks[(int)type];
            var key=((int)Game.Supplies,Game.Personnel);
            if (check.key!=key || type==Works.ForwardBase && Game.Supplies>=plan.Cost && Game.Personnel>=plan.Staff)
                check=(key,Game.BuildError(type,play.First));
            bool convert=plan.Adaptable && Game.Supplies>=plan.ConversionCost && Game.Personnel>0;
            string error = convert ? null : check.error;
            bool active = play.Mode==Tool.Build && play.Construction==type;
            if (over)
            {
                hint=plan.Adaptable ? Join(plan.Description,Phrase("  /  Convert: {0} supplies + 1 person",plan.ConversionCost)) :
                    Join(plan.Name,"  /  ",plan.Description);
                if (error!=null) hint=Join(hint,"  /  ",error);
            }
            int building=buildCounts[(int)type];
            Card(c,Art(type).picture,plan.Name,plan.Cost==0?"FREE":plan.Line?Phrase("{0}/m",plan.Cost):Number(plan.Cost),plan.Staff,error,
                over,active,index,building>0?Phrase("{0} BUILDING",building):plan.Adaptable?"ADAPT":"",
                annex:type==Works.Research ? Art(Works.Relay).picture : -1);
        }

        void RecruitCard(Rect c,Role role,int index,bool full,bool fleet,bool over)
        {
            var unit = Profile.Roster[(int)role];
            var f=Game.Company;
            var source=f.ProductionSite(out int depth,fleet,Outpost);
            var requirement=ResearchNode.RequiredFor(role);
            bool locked=requirement!=null && !f.Learned(requirement.Id);
            int places=Outpost==null ? 0 : Game.PostVacancies(f,Outpost);
            queued.TryGetValue((role,fleet),out var entry);
            var (first,n,waiting)=entry;
            var key=((int)Game.Supplies,Game.Personnel,full,source,depth,Game.Inbound.Fleet,source?.Lost!=false,n>0,locked,Outpost,places);
            ref var check=ref recruitChecks[fleet?Profile.Roster.Length:(int)role];
            if (!check.valid || check.key!=key)
                check=(key,fleet?Game.FleetError():Game.RecruitError(role,Outpost),true);
            string error=check.error;
            int seconds=fleet?Production.ConvoySeconds:f.DispatchSeconds(role);
            int price=fleet?Game.FleetPrice:unit.Cost;
            bool complete=fleet && Game.Inbound.Fleet>=4;
            if (over)
            {
                string purpose=fleet?"Convoy truck / Shortens the next delivery cycle":unit.Description;
                hint=complete?Phrase("Fleet complete / {0}s deliveries",Game.Inbound.Interval):
                    first!=null && first.Left<=0?Join(first.Name," / ",BlockReason(first)," / Right-click cancels last"):
                    Join(purpose,"  /  ",n>0?"Right-click cancels last":error??Join(Number(seconds),"s at ",source?.Name));
            }
            string note=complete?Phrase("{0}s CYCLE",Game.Inbound.Interval):first==null?Phrase("{0}s",seconds):waiting?Phrase("{0} waiting",n):
                first.Left<=0?BlockClock(first):Phrase("{0}s left",first.Seconds);
            string need=locked?"RESEARCH":n>0?null:Outpost!=null && places<unit.Members?"SPACE":full && !fleet?"UNIT SLOTS":null;
            if (over && locked) hint=Join(error,"  /  Click to view research");
            Card(c,Picture(role),fleet?"Convoy truck":unit.Name,complete?"MAX":Number(price),
                complete?0:fleet?3:unit.Personnel,error,over,n>0,index,note,need);
        }

        // A sidebar card: the rendered model, its name, the price in supplies and
        // people, and why it can't be had right now.
        void Card(Rect c,int picture,string name,string cost,int staff,string error,bool over,bool active,int index,string note,string need=null,int annex=-1)
        {
            bool locked = need!=null;
            Paint(c,over?raised:slate);
            var well = new Rect(c.x+3,c.y+3,c.width-6,c.height-35);
            Paint(well,Fade(ink,.5f));
            float size = Mathf.Min(well.width,well.height*1.22f);
            float opacity=locked?.28f:error!=null?.6f:1;
            float top=well.center.y-size*.5f+2;
            if (annex>=0) Portrait(annex,well.center.x-size*.24f,top,size,opacity);
            Portrait(picture,well.center.x-size*(annex>=0?.76f:.5f),top,size,opacity);
            if (locked)
            {
                var band = new Rect(well.x,well.center.y-10,well.width,20);
                Paint(band,Fade(ink,.86f));
                Text(Join("NEEDS ",need),band.xMax-4,band.center.y,10,accent,Type.Mono,Align.Right,max:band.width-26);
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
        readonly List<Group> rosterUnits=new();
        bool squadControls, digControls;
        // Keep the follow caption below the town progress bars and above incoming messages.
        float FollowSpace => play.Following ? 32 : 0;
        float TrafficTop => (Game.Rules.Towns?92:74)+FollowSpace;
        float TrafficPitch => Mathf.Min(27,((card.width>0?card.y:h)-TrafficTop-96)/10);
        void Measure()
        {
            rosterUnits.Clear();
            foreach (var g in Units) if (g.Party<0 && !g.Archived(Game.Ticks)) rosterUnits.Add(g);
            int count = rosterUnits.Count;
            var first = play.First;
            card = default;
            if (first==null)
            {
                if (ShowOpening) card = new Rect(0,h-94,472,94);
            }
            else
            {
                squadControls=digControls=false;
                foreach (var g in play.Selection)
                {
                    if (!Game.CanOrder(g)) continue;
                    squadControls |= g.Stats.Human;
                    digControls |= Blueprint.Of(Works.Trench).CanBuild(g.Role);
                }
                float ph = (play.Selection.Count>6 ? 166 : 138) + (digControls ? 34 : 0);
                card = new Rect(0,h-ph-18,Mathf.Min(610,w-Side-36)+20,ph+18);
            }
            // Leave a full line for feedback between the last row and card.
            float bottom=(card.width>0?card.y:h)-48;
            int rows=RowsThatFit(bottom,count);
            if (rosterGame!=Game) { rosterGame=Game; rosterStart=0; rosterFocus=null; }
            if (first!=null && (first!=rosterFocus || rows!=rosterRows))
            {
                int index=rosterUnits.IndexOf(first);
                if (index>=0) rosterStart=index;
            }
            rosterFocus=first;
            rosterRows=rows;
            rosterStart=Mathf.Clamp(rosterStart,0,Mathf.Max(0,count-1))/rows*rows;
            int visible=Mathf.Min(count-rosterStart,rows);
            roster = play.Prefs.Roster.Enabled && visible>0 ?
                new Rect(0,0,252,18+visible*RosterPitch+(count>rows?PageBar:0)) : default;
            float cx = Mathf.Max(472,(w-Side)*.5f);
            objectiveBounds=new Rect(cx-220,0,440,TrafficTop);
            ticker = Dispatches ? new Rect(w-Side-410,0,410,TrafficTop+55+Mathf.Min(10,Game.Headquarters.Log.Count)*TrafficPitch) :
                new Rect(cx-220,0,440,TrafficTop+(play.Prefs.Radio.Enabled?32:0));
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
            float y=12;
            if (rosterUnits.Count>rosterRows)
            {
                var bar=new Rect(12,y,228,PageBar-3);
                PanelPlate(bar,ink);
                Code(Join("UNITS  ",Pair(1+rosterStart/rosterRows,1+(rosterUnits.Count-1)/rosterRows)),
                    bar.center.x,bar.center.y,paper,12,Align.Center);
                void Page(int direction,bool enabled)
                {
                    var button=new Rect(direction<0?bar.x:bar.xMax-56,bar.y,56,bar.height);
                    if (enabled && Hitbox(button,Action.RosterPage,null,direction)) Paint(button,raised);
                    Code(direction<0?"PREV":"NEXT",button.center.x,button.center.y,enabled?amber:steel,11,Align.Center);
                }
                Page(-1,rosterStart>0);
                Page(1,rosterStart+rosterRows<rosterUnits.Count);
                y+=PageBar;
            }
            for (int i=rosterStart;i<rosterUnits.Count && i<rosterStart+rosterRows;i++)
            {
                var g=rosterUnits[i];
                bool active = play.Selection.Contains(g);
                var row = new Rect(12,y,228,RosterPitch-3);
                bool over = Hitbox(row,Action.Group,null,g.Id);
                if (over) hint = Join(OrderInfo(g),"  /  Click again to locate");
                var tint = UnitTint(g);
                Paint(row,active?new Color32(43,66,74,248):over?raised:Fade(ink,.9f));
                Block(row.x,row.y,active?4:2,row.height,tint);
                Code(g.Number,row.x+15,row.center.y,tint,12,Align.Center);
                Icon(Insignia(g.Role),row.x+27,row.center.y-7,14,active?white:paper);
                Text(g.Call,row.x+47,row.center.y,14,white,Type.Heavy,max:76);
                string warning=g.Pending || !g.Ready || g.Wounded>0 ? null : StockAlert(g);
                if (warning!=null || g.Activity!="Idle")
                    Text(warning??g.Activity,row.xMax-8,row.center.y,13,warning!=null?amber:g.ActiveOrder||g.Wounded>0||g.Damaged?tint:quiet,align:Align.Right,max:96);
                y+=RosterPitch;
            }
        }

        // Age since observation, including transit time. Receipt does not
        // make an old roll call current again.
        int ReportAge(int at) => Mathf.Max(0,(Game.Ticks-at)/20);
        string ReportLabel(int at) => at<0 ? "NO REPORT" :
            ReportAge(at)==0 ? "REPORT <1s" : Phrase("REPORT {0}s AGO",ReportAge(at));

        string OrderInfo(Group g)
        {
            string state=g.Activity;
            if (g.Pending)
            {
                int wait=ReportAge(g.OrderedAt);
                state=Join(state,wait==0 ? "  /  Awaiting reply" : Phrase("  /  Awaiting reply for {0}s",wait));
            }
            else if (g.Issued>0 && g.Feedback!=null && !g.Feedback.StartsWith("Copy:",System.StringComparison.Ordinal))
                state=Join(state,"  /  Last reply: ",g.Feedback);
            string age=ReportLabel(g.ReportedAt);
            if (g.ReportedAt>=0 && g.ReceivedAt-g.ReportedAt>=20)
                age=Join(age,Phrase(" ({0}s in transit)",(g.ReceivedAt-g.ReportedAt)/20));
            return Join(Join(g.Call,"  /  ",g.Stats.Name),"  /  ",state,Join("  /  ",age));
        }

        string PersonName(in PersonReport p) => Join(p.Grade," ",p.Name);

        internal static string Status(in PersonReport p) => p.Condition==Condition.Dead ? p.Recovered?"Returned":"KIA" :
            p.Duty==Duty.Evacuated ? p.Dragging?"Dragged":"Carried" : p.Condition==Condition.Unable ? "Down" :
            p.Transferring ? "Transfer" : p.HeldUp ? "Held up" :
            p.Smoking ? "On break" :
            p.Duty switch
            {
                Duty.Carrying => p.Dragging?"Dragging":"Carrying", Duty.Assisting => p.Approaching?"To aid":"Helping",
                Duty.SeekingShelter => "To cover",
                Duty.Working => "Working", Duty.Holding => "At post", Duty.Resting => "Resting",
                Duty.Moving => p.Stance==Stance.Prone ? "Crawling" : p.Running ? "Running" :
                    p.Stance==Stance.Crouch ? "Low move" : p.Condition==Condition.Injured ? "Limping" : "Moving",
                Duty.Recovering => "Recovery", Duty.Returning => "Returning",
                _ => p.Condition==Condition.Injured ? "Hurt" : p.Condition==Condition.Exhausted ? "Winded" :
                    p.Stance==Stance.Prone ? "Prone" : p.Stance==Stance.Crouch ? "Crouched" : p.Sheltered ? "In cover" : "Ready"
            };

        Color32 StatusTint(in PersonReport p) => p.Recovered ? quiet : p.Condition is Condition.Unable or Condition.Dead ? accent :
            p.Condition is Condition.Injured or Condition.Exhausted || p.HeldUp ||
                p.Duty is Duty.SeekingShelter or Duty.Carrying or Duty.Assisting ? amber : calm;

        static readonly string[] temperNames=System.Enum.GetNames(typeof(Disposition));

        string PersonLine(in PersonReport p)
        {
            if (p.Condition==Condition.Dead)
                return p.Recovered ? "KIA  /  Recovered" : p.Duty==Duty.Evacuated ? "KIA  /  Being returned" : "KIA";
            var activity=Status(p);
            if (p.Condition==Condition.Unable) return Join(activity,"  /  Unable to move without help");
            string health=p.Condition==Condition.Exhausted ? "Exhausted" : p.Condition==Condition.Injured ? "Injured" : "Fit";
            if (p.HeldUp) activity="Waiting for a route";
            return Join(activity,"  /  ",temperNames[(int)p.Temper],Join("  /  ",health,Phrase("  /  Ammo {0}",p.Ammo)));
        }

        string Posture(in PersonReport p)
        {
            if (p.Condition==Condition.Dead) return null;
            if (p.Condition==Condition.Unable) return Phrase("Aid {0}%",p.AidPercent);
            if (p.AidPercent>0) return Phrase("Recovery {0}%",p.AidPercent);
            string pose=p.Stance==Stance.Prone ? "Prone" : p.Stance==Stance.Crouch ? "Crouched" : "Upright";
            return p.Building>=0 ? Join(pose," / inside") : p.Sheltered ? Join(pose," / cover") : pose;
        }

        void Selection()
        {
            if (card.width==0) return;
            var g = play.First;
            var r = new Rect(12,card.y+6,card.width-20,card.height-18);
            if (g==null) { Opening(r); return; }
            PanelPlate(r,ink);
            if (digControls)
            {
                var key=new Rect(r.x+8,r.yMax-34,(r.width-62)/7,27);
                void Order(string label,Action action,string tip,bool selected=false,int id=0)
                {
                    bool hot=Hitbox(key,action,tip,id);
                    Paint(key,selected?amber:hot?raised:action==Action.Posture?slate:raised);
                    Text(label,key.center.x,key.center.y,14,selected?ink:white,Type.Heavy,Align.Center,max:key.width-6);
                    key.x+=key.width+5;
                }
                Order("Dig in",Action.DigIn,"Click a spot or drag a trench. Shift queues the work.",play.DiggingIn);
                if (squadControls)
                {
                    Stance? stance=null;
                    bool first=true,mixed=false;
                    foreach (var unit in play.Selection)
                    {
                        if (!unit.Stats.Human || !Game.CanOrder(unit)) continue;
                        var current=Game.Posture(unit);
                        mixed |= !first && current!=stance;
                        first=false;
                        stance=current;
                    }
                    key.x+=8;
                    Order("Auto",Action.Posture,"Let each person choose their stance",!mixed && stance==null,-1);
                    Order("Stand",Action.Posture,"Stay upright when free to move",!mixed && stance==Stance.Stand,(int)Stance.Stand);
                    Order("Crouch",Action.Posture,"Stay crouched and move slowly",!mixed && stance==Stance.Crouch,(int)Stance.Crouch);
                    Order("Prone",Action.Posture,"Lie down and crawl where space allows",!mixed && stance==Stance.Prone,(int)Stance.Prone);
                    key.x+=8;
                    Order("Regroup",Action.Regroup,"Regroup selected squads   C");
                    Order("Locate",Action.LocateStray,"Find the farthest member   J");
                }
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
            Portrait(g.Stats.Human?Bust(g.Role):(int)g.Role,frame.x,frame.y,100);
            int strength=Profile.Durability(g.Role);
            if (strength==1)
                Block(frame.x,frame.yMax-3,frame.width,3,g.Wounded>0 || g.Dead>0?accent:unitBlue);
            else
            {
                float pitch=(frame.width+2)/strength;
                for (int i=0;i<strength;i++)
                    Block(frame.x+i*pitch,frame.yMax-4,pitch-2,4,i<g.Hull ? g.Damaged?amber:unitBlue : ink);
            }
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
            if (strength>1)
            {
                Code(Join("HULL ",Pair(g.Hull,strength)),end,r.y+45,g.Dead>0?accent:g.Damaged?amber:quiet,11,Align.Right);
                end-=68;
            }
            if (g.Stats.Human && (g.Dead>0 || g.Wounded>0))
            {
                Code(Phrase("{0} KIA",g.Dead),end,r.y+45,g.Dead>0?accent:quiet,11,Align.Right);
                Code(Phrase("{0} HURT",g.Wounded),end-52,r.y+45,g.Wounded>0?accent:quiet,11,Align.Right);
                end-=116;
            }
            if (queued>0)
            {
                Code(Phrase("+{0} QUEUED",queued),end,r.y+45,amber,10,Align.Right);
                end-=78;
            }
            var job=Game.CurrentWork(g);
            string activity=job==null ? g.Activity : Join(job.Label,"  /  ",WorkLabel(job));
            if (Hitbox(new Rect(left,r.y+34,cx-left-8,22),Action.Block,null)) hint=OrderInfo(g);
            string stamp=!g.Pending ? ReportLabel(g.ReportedAt) :
                ReportAge(g.OrderedAt)==0 ? "AWAITING REPLY" : Phrase("WAITING {0}s",ReportAge(g.OrderedAt));
            float stampWidth=Length(stamp,10,Type.Mono,.22f)+10;
            if (end-left-stampWidth>102)
            {
                Code(stamp,end,r.y+45,g.Pending?amber:quiet,10,Align.Right);
                end-=stampWidth;
            }
            if (job!=null)
            {
                Block(left,r.y+55,cx-left-10,2,steel);
                Block(left,r.y+55,(cx-left-10)*job.Progress,2,job.ResumeAt>Game.Ticks?amber:calm);
            }
            float span=end-left;
            bool place=g.ActiveOrder && g.Party<0 && !g.EnRoute && g.Place!=null && !(g.Pending && g.Task=="Move");
            float used=place?Mathf.Min(span*.65f,Length(activity,15)):span;
            Text(activity,left,r.y+45,15,g.Pending?amber:g.Wounded>0?accent:ice,max:used);
            if (place) Text(g.Place,left+used+8,r.y+45,14,quiet,max:span-used-8);
            if (Game.CanOrder(g)) ToolIcon(new Rect(cx,r.y+8,36,30),19,Action.Halt,"Hold   X");
            ToolIcon(new Rect(cx,r.y+42,36,30),18,Action.Frame,"Focus   F");
            ToolIcon(new Rect(cx,r.y+76,36,30),1,Action.Inspect,"Follow a person   I");
            var area = new Rect(left,r.y+58,cx-left-10,r.yMax-r.y-64);
            if (g.Stats.Human) Squad(area,g);
            else
            {
                Text(g.Pending ? g.Stats.Description : g.Feedback ?? g.Stats.Description,left,r.y+70,14,quiet,max:area.width);
                var crew = g.People[0];
                Code(Upper(crew.Grade),left,r.y+92,quiet,10);
                Code(Upper(crew.Name),left+36,r.y+92,white,10);
                Code(g.Dead>0?"LOST":Upper(Status(crew)),left+184,r.y+92,StatusTint(crew),10);
            }
        }

        // Fire teams of the selected unit: rank, name and what each one is doing.
        void Squad(Rect area,Group g)
        {
            int n = g.People.Length;
            int teams = n>=6 ? 2 : 1;
            int per = (n+teams-1)/teams;
            float colW = (area.width-(teams-1)*6)/teams;
            float rowH = Mathf.Clamp((area.height-12)/per,15,22);
            int fit = 0, hurt = 0;
            for (int t=0;t<teams;t++)
            {
                float cx = area.x+t*(colW+6);
                if (teams>1) Code(teamNames[t],cx+1,area.y+5,quiet,9);
                for (int j=0;j<per;j++)
                {
                    int i = t*per+j;
                    if (i>=n) break;
                    ref readonly var p = ref g.People[i];
                    if (p.Condition==Condition.Fit) ++fit;
                    else if (p.Condition is Condition.Injured or Condition.Unable) ++hurt;
                    var cell = new Rect(cx,area.y+(teams>1?11:0)+j*rowH,colW,rowH-2);
                    bool hot = Hitbox(cell,Action.Person,null,i);
                    if (hot)
                    {
                        var pose=Posture(p);
                        var info=pose==null ? PersonLine(p) : Join(PersonLine(p),"  /  ",pose);
                        hint=Join(PersonName(p),"  /  ",info,Join("  /  ",ReportLabel(p.At)));
                    }
                    var tint = StatusTint(p);
                    Paint(cell,hot||play.SelectedPerson==i?raised:slate);
                    Block(cell.x,cell.y,2,cell.height,tint);
                    if (p.Condition==Condition.Unable || p.AidPercent>0)
                        Block(cell.x,cell.yMax-2,cell.width*p.AidPercent*.01f,2,calm);
                    else if (p.Condition!=Condition.Dead)
                        Block(cell.x,cell.yMax-2,cell.width*p.Ammo/Person.Pouch,2,p.Ammo<12?amber:ice);
                    Code(Upper(p.Grade),cell.x+6,cell.center.y,quiet,9);
                    Text(p.Name,cell.x+(colW>150?40:36),cell.center.y,12,white,Type.Heavy,max:colW-(colW>150?96:84));
                    Text(Status(p),cell.xMax-4,cell.center.y,11,tint,align:Align.Right,max:52);
                }
            }
            if (teams==1 && area.height>per*rowH+16)
                Code(Phrase("{0} FIT",fit),area.x,area.yMax-4,hurt>0?accent:quiet,10);
        }

        (int seen,int heard) sensesKey;
        string sensesLine;
        void Soldier(Rect r,Group g,int index)
        {
            ref readonly var p = ref g.People[index];
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Paint(frame,slate);
            // Art/bake.py packs the heads in people.LIVERY order. Use the
            // reported identity, just like the name and rank on this card.
            int slot=InfantryIndex(g.Role)*12+FieldView.Individual.Head(p.Key);
            Paint(frame,Color.white,new Rect(4+slot%16*128,3204+slot/16*128,120,120));
            Block(frame.x,frame.yMax-3,frame.width,3,StatusTint(p));
            Hitbox(frame,Action.Frame,"Back to the unit   F");
            float left = r.x+120;
            Text(Upper(p.Grade),left,r.y+22,20,white,Type.Heavy,spacing:.6f,max:54);
            Text(Upper(p.Name),left+60,r.y+22,20,white,Type.Heavy,spacing:.6f,max:176);
            Text(g.Call,left+250,r.y+23,14,quiet,max:94);
            Text(g.Stats.Name,left+352,r.y+23,14,quiet,max:120);
            Text(PersonLine(p),left,r.y+46,15,StatusTint(p),max:r.xMax-left-130);
            Code(ReportLabel(p.At),r.xMax-16,r.y+46,quiet,10,Align.Right);
            // Rank ladder and experience toward the next grade.
            int grade = p.GradeIndex;
            var grades=Profile.Grades;
            for (int i=0;i<grades.Length;i++)
            {
                var step = new Rect(left+i*58,r.y+62,54,18);
                Paint(step,i==grade?raised:Fade(slate,.7f));
                if (i<=grade) Block(step.x,step.yMax-2,step.width,2,i==grade?amber:Fade(amber,.45f));
                Code(Upper(grades[i].name),step.center.x,step.center.y,i==grade?white:quiet,10,Align.Center);
            }
            float share = Mathf.InverseLerp(grades[grade].xp,grade+1<grades.Length?grades[grade+1].xp:100,p.Experience);
            Code(Phrase("{0} XP",p.Experience),left+240,r.y+71,amber,11);
            Block(left,r.y+86,230,3,Fade(steel,1.4f));
            Block(left,r.y+86,230*share,3,amber);
            if (p.Condition==Condition.Unable)
            {
                Code("AID RECEIVED",left,r.y+101,quiet,10);
                Block(left+90,r.y+99,256,4,Fade(steel,1.4f));
                Block(left+90,r.y+99,256*p.AidPercent*.01f,4,calm);
            }
            else if (p.Condition!=Condition.Dead)
            {
                Code("FATIGUE",left,r.y+101,quiet,10);
                Block(left+62,r.y+99,120,4,Fade(steel,1.4f));
                Block(left+62,r.y+99,120*Mathf.Clamp01(p.Fatigue),4,p.Fatigue>.7f?accent:ice);
                Code("STRAIN",left+196,r.y+101,quiet,10);
                Block(left+246,r.y+99,100,4,Fade(steel,1.4f));
                Block(left+246,r.y+99,100*Mathf.Clamp01(p.Strain),4,p.Strain>.6f?accent:amber);
            }
            if (r.width>492) Text(Posture(p),r.xMax-14,r.y+101,12,ice,align:Align.Right,max:r.width-488);
            var senses=(p.SawAt/20,p.HeardAt/20);
            if (p.SawAt<0) senses.Item1=-1;
            if (p.HeardAt<0) senses.Item2=-1;
            if (sensesLine==null || sensesKey!=senses)
            {
                sensesKey=senses;
                sensesLine=$"SEEN {(p.SawAt<0?"--":Clock(p.SawAt))}    HEARD {(p.HeardAt<0?"--":Clock(p.HeardAt))}    F  BACK";
            }
            Code(sensesLine,left,r.yMax-14,quiet,10);
            if (g.Service!=null && g.Service[index].Key==p.Key) Record(r,g.Service[index]);
        }

        string MilestoneText(in ServiceEntry e) => e.What switch
        {
            Milestone.Joined=>"Joined unit",
            Milestone.Replaced=>Join("Replaced ",e.Who),
            Milestone.Working=>"Started work",
            Milestone.Aided=>Join("Aided ",e.Who),
            Milestone.Carried=>Join("Carried ",e.Who),
            Milestone.ReceivedAid=>Join("Aid from ",e.Who),
            Milestone.Evacuated=>Join("Moved by ",e.Who),
            Milestone.Wounded=>"Wounded",
            Milestone.Down=>"Went down",
            Milestone.Mobile=>"Back on feet",
            Milestone.Returned=>"Back on duty",
            Milestone.Promoted=>Join("Promoted to ",e.Who),
            Milestone.Lost=>"Killed in action",
            Milestone.Recovered=>"Brought home",
            Milestone.Home=>"Reached safety",
            _=>null
        };

        void Record(Rect r,in ServiceRecord history)
        {
            var area=new Rect(r.x+120,r.y+58,r.width-130,32);
            bool over=Hitbox(area,Action.Block);
            if (r.width>512)
            {
                over|=Hitbox(new Rect(r.xMax-148,r.yMax-24,138,20),Action.Block);
                Text(MilestoneText(history.Latest),r.xMax-14,r.y+71,13,over?white:ice,
                    align:Align.Right,max:r.width-440);
                Code(Phrase("LOG  /  {0} M REPORTED",Mathf.RoundToInt(history.Metres)),
                    r.xMax-14,r.yMax-14,over?white:quiet,10,Align.Right);
            }
            if (!over) return;
            string line=Entry(history.Latest);
            if (history.Previous.What!=Milestone.None) line=Join(Entry(history.Previous),"  /  ",line);
            if (history.Earlier.What!=Milestone.None) line=Join(Entry(history.Earlier),"  /  ",line);
            hint=line;

            string Entry(in ServiceEntry e) => Join(Clock(e.At),"  ",MilestoneText(e));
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
                if (over) hint=OrderInfo(g);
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

        bool ShowOpening => play.Prefs.Tips.Enabled && Game.Count<=(Game.Rules.Towns?4:3) && Game.Seconds<240 && play.Mode==Tool.Select && !ExpandedMap;

        // First minutes: what to do, in the corner where unit cards appear later.
        void Opening(Rect r)
        {
            PanelPlate(r,ink,false);
            Block(r.x,r.y,3,r.height,amber);
            if (Game.Rules.Towns)
            {
                Text("Select scouts, then right-click a town.",r.x+16,r.y+17,16,paper,Type.Heavy);
                Text(Phrase("Hold the circle for {0}s. Contested towns stop scoring.",Town.Seconds),r.x+16,r.y+39,14,quiet);
                Text(Phrase("Empty towns go neutral after {0}s.",Town.Grace),r.x+16,r.y+59,14,quiet);
                return;
            }
            Text("Select a squad and right-click to move.",r.x+16,r.y+22,16,paper,Type.Heavy);
            Text("Build with infantry   Z     /     Recruit   R     /     Map   M",r.x+16,r.y+51,14,quiet);
        }

        // The battle at a glance: both sides' FOBs, and how far any of them is from
        // falling. Click a side to look at its main FOB.
        void Objective()
        {
            float cx = Mathf.Max(472,(w-Side)*.5f);
            if (Game.Rules.Towns) { TownBoard(cx); return; }
            var r = new Rect(cx-200,12,400,54);
            PanelPlate(r,ink);
            Block(r.x,r.y,r.width,2,Game.Winner!=0?amber:steel);
            int left=(Game.Rules.Deadline-Game.Ticks+19)/20;
            bool both=play.Prefs.Clock.Enabled && Game.Rules.Deadline>0;
            Text(Game.Rules.Objective,r.x+12,r.y+40,14,paper,Type.Heavy,max:both?244:309);
            string timer=Game.Rules.Deadline>0?Minutes(left):"OPEN";
            if (play.Prefs.Clock.Enabled)
            {
                int seconds=Game.Ticks/20;
                string elapsed=seconds<3600?Minutes(seconds):Phrase("{0}m",seconds/60);
                if (Game.Rules.Deadline==0) timer=elapsed;
                else Code(elapsed,r.xMax-79,r.y+40,quiet,12,Align.Right);
            }
            Code(timer,r.xMax-12,r.y+40,left<=60 && left>0?accent:amber,13,Align.Right);
            for (int i=0;i<2;i++)
            {
                var f = i==0?Game.Company:Game.Rival;
                var cell = new Rect(r.x+6+i*196,r.y+4,192,24);
                bool over = Hitbox(cell,i==0?Action.LocateBase:Action.Enemy,i==0?
                    Game.Rules.Mode==BattleMode.Holdout?"Losing Alder ends the battle.":"Lose every FOB and you lose.":
                    Game.Rules.Mode==BattleMode.Breakthrough?"Take Thorn before the deadline.":"Take every enemy FOB to win.",0);
                if (over) Paint(cell,raised);
                var tint = i==0?unitBlue:accent;
                Icon(10,cell.x+6,cell.y+4,16,tint);
                Text(i==0?"YOUR FOBS":"ENEMY FOBS",cell.x+28,cell.y+12,13,paper,Type.Heavy);
                int held = 0;
                float danger = 0;
                for (int j=0;j<f.Sites.Count;j++)
                {
                    var site=f.Sites[j];
                    if (site.Type!=Works.ForwardBase || (i==0 ? site.Lost : !site.Seen || Game.ReportedTaken(j))) continue;
                    ++held;
                    danger = Mathf.Max(danger,site.Capture);
                }
                string state = danger>0 ? Phrase(i==0?"{0}% overrun":"{0}% taken",Mathf.RoundToInt(danger*100)) :
                    Number(held);
                Code(state,cell.xMax-6,cell.y+12,danger>0?(i==0?accent:calm):tint,danger>0?10:14,Align.Right);
                if (danger>0)
                {
                    Block(cell.x+128,cell.y+22,58,2,steel);
                    Block(cell.x+128,cell.y+22,58*danger,2,i==0?accent:calm);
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
                float pitch=TrafficPitch;
                var box = new Rect(w-Side-404,TrafficTop,392,55+count*pitch);
                PanelPlate(box,ink);
                Code("FIELD TRAFFIC",box.x+16,box.y+21,ice);
                ToolIcon(new Rect(box.xMax-80,box.y+6,30,30),play.Muted?17:16,Action.Sound,play.Muted?"Sound off":"Sound on");
                ToolIcon(new Rect(box.xMax-44,box.y+6,30,30),15,Action.Traffic,"Close   L");
                for (int i=0;i<count;++i)
                {
                    var item = log[i];
                    Code(Clock(item.At),box.x+16,box.y+49+i*pitch,quiet,11);
                    Text(item.Text,box.x+92,box.y+49+i*pitch,15,item.Urgent?amber:paper,max:284);
                }
                return;
            }
            float y = TrafficTop;
            for (int i=0;i<Mathf.Min(2,log.Count);i++)
            {
                var item = log[i];
                if (item.At==0 || Game.Ticks-item.At>112) continue;
                float k = Mathf.Clamp01((112-Game.Ticks+item.At)/20f);
                float size = Mathf.Min(ticker.width,Length(item.Text,15)+48);
                var r = new Rect(ticker.center.x-size*.5f,y,size,28);
                Hitbox(r,Action.Traffic,"Open dispatches   L");
                Paint(r,Fade(ink,k*.92f));
                Icon(27,r.x+8,r.y+6,16,Fade(item.Urgent?amber:ice,k));
                Text(item.Text,r.x+30,r.y+14,15,Fade(paper,k),max:size-38);
                break;
            }
        }
    }
}
