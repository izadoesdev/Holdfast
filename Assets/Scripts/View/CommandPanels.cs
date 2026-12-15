using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The company, roster and unit details open independently. Reserve only
    // the space in use this frame for both field labels and pointer input.
    public sealed partial class FieldHud
    {
        // Map and order tools borrow the full panel while open. Returning
        // to the field restores the player's preferred width.
        bool collapsed=true;
        bool rosterOpen, scoreOpen;
        Group detailGroup;
        internal void ResetPanels()
        {
            collapsed=true;
            rosterOpen=scoreOpen=false;
            detailGroup=null;
        }
        internal void ToggleRoster() => rosterOpen=!rosterOpen;
        internal void ToggleScore() => scoreOpen=!scoreOpen;
        internal void ToggleUnit() => detailGroup=detailGroup==null ? play.First : null;
        // A field interaction must keep the same world point under the
        // pointer. Only a construction plan needs the catalogue to stay open.
        bool CanFold => !play.Modal && !ExpandedMap && !DetailsOpen &&
            (play.Mode!=Tool.Build || play.DiggingIn);
        bool companyHidden;
        internal void ToggleSidebar() => SetCollapsed(!companyHidden);
        internal void SetCollapsed(bool fold)
        {
            collapsed=fold;
            if (fold) Keys=false;
            SetVerticesDirty();
        }
        float Side => companyHidden ? 0 : 336;
        // Z and R show a number beside each available order.
        public bool Keys;
        public int Tab;
        readonly struct Choice
        {
            public readonly Action Command;
            public readonly int Id;
            public Choice(Works type) => (Command,Id)=(Action.Blueprint,(int)type);
            public Choice(Role role,Action command=Action.Buy) => (Command,Id)=(command,(int)role);
            public Choice(Profile model) => (Command,Id)=(Action.Buy,model.OrderId);
        }
        static readonly (string name,float width,string help,Choice[] cards)[] tabs =
        {
            ("Base",46,"Buildings   Z",new Choice[] {
                new(Works.ForwardBase),new(Works.Outpost),new(Works.Research),new(Works.Clinic) }),
            ("Defence",69,"Defences   Z twice",new Choice[] {
                new(Works.Trench),new(Works.Sandbags),new(Works.Wire),new(Works.TankTraps) }),
            ("Infantry",66,"Infantry and support teams   R",new Choice[] {
                new(Role.Line),new(Role.Medic),new(Role.Engineer),new(Role.Guard),
                new(Role.AntiArmor),new(Role.Mortar),new(Role.Sniper),new(Role.Drone) }),
            ("Ground",61,"Ground vehicles   R twice",new Choice[] {
                new(Role.Tank),new(Role.IFV),new(Role.AFV),new(Role.Warden),new(Role.Mole) }),
            ("Support",70,"Support vehicles and convoy trucks   R three times",new Choice[] {
                new(Role.Hauler),new(Role.Ambulance),new(Role.Workshop),new(Role.Hauler,Action.Fleet) })
        };
        static readonly Choice[] fieldBase=System.Array.FindAll(tabs[0].cards,c=>c.Id!=(int)Works.Research);
        Choice[] Cards => Tab==0 && Game.Company.OpenCountry ? fieldBase : tabs[Tab].cards;
        internal void ShowBlueprint(Works type)
        {
            for (int i=0;i<2;i++)
                foreach (var card in tabs[i].cards)
                    if (card.Id==(int)type) { Tab=i; return; }
        }

        static readonly string[] teamNames = { "ALPHA", "BRAVO" };
        int lastEarned, award;
        float awardUntil;
        internal Site Outpost,Clinic;
        internal Assignment WatchJob;
        internal bool DetailsOpen => ResearchOpen || Outpost!=null || WatchJob!=null || Clinic!=null;
        bool PlanningWatch => play.Mode==Tool.Build && play.Construction==Works.Outpost;
        readonly Dictionary<Site,int> busy = new();
        readonly List<int> lanes = new();
        readonly List<List<int>> orders = new();
        readonly Dictionary<(Profile,bool),(Production first,int count,bool waiting)> queued = new();
        Rect roster, card, ticker, objectiveBounds;
        const int RosterPitch=40, PageBar=30;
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

        // The shortcut and the row resolve the same current model. Changing
        // the selection never alters a vehicle already in the queue.
        readonly int[] variants=new int[Profile.Models.Length];
        internal void NextModel(int family)
        {
            variants[family]=(variants[family]+1)%Profile.Models[family].Length;
            SetVerticesDirty();
        }

        Choice SelectedCard(int index)
        {
            var row=Cards[index];
            return row.Command==Action.Buy ? new Choice(Profile.Models[row.Id][variants[row.Id]]) : row;
        }

        public void Press(int i)
        {
            if ((uint)i >= Cards.Length) return;
            var choice=SelectedCard(i);
            play.Act(choice.Command,choice.Id);
        }

        // Art/hud.py packs unit portraits by Role, then busts in the same
        // infantry order as the individual faces. Icons have their own slots.
        static int Insignia(Role role) => role switch
        {
            // Role strip in Art/marks.py order.
            Role.Line=>80, Role.Engineer=>81, Role.Guard=>82, Role.Warden=>83, Role.Ambulance=>84, Role.Workshop=>85,
            Role.AntiArmor=>86, Role.Tank=>87, Role.IFV=>88, Role.AFV=>89, Role.Sniper=>90, Role.Specialist=>91,
            Role.Mortar=>92, Role.Drone=>93, Role.Medic=>94, Role.Mole=>95, Role.Hauler=>96, _=>(int)role
        };
        static int InfantryIndex(Role role) => role switch
        {
            Role.AntiArmor=>5, Role.Sniper=>6, Role.Specialist=>7, Role.Drone=>(int)Role.Scout, Role.Mortar=>8, _=>(int)role
        };
        // The mortar team came after the building portraits filled their rows,
        // so its team portrait and bust sit after them.
        static int Picture(Role role) => role==Role.Drone ? 42 : role==Role.Mortar ? 40 : (int)role;
        static int Picture(Profile unit) => unit.Human ? Bust(unit.Family) :
            unit.OrderId<Profile.Roster.Length ? Picture(unit.Family) : 44+unit.OrderId-Profile.Roster.Length;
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
        float ProductionRows(float x,float top,float bottom)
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
                var key=(job.Stats,job.Fleet);
                queued.TryGetValue(key,out var entry);
                if (entry.first==null || !job.Waiting && entry.waiting)
                    (entry.first,entry.waiting)=(job,job.Waiting);
                ++entry.count;
                queued[key]=entry;
            }
            if (lanes.Count==0) return bottom;
            for (int i=0;i<Game.Sites.Count;i++)
                if (busy.TryGetValue(Game.Sites[i],out int lane)) lanes[lane]=i;
            // Share a line between FOBs only on short displays. The longest
            // list must still have a usable target for every order.
            float room=bottom-top-26*tabs[2].cards.Length;
            int rowsAvailable=Mathf.Max(1,Mathf.FloorToInt(room/24));
            int columns=1+(lanes.Count-1)/rowsAvailable;
            int rows=(lanes.Count+columns-1)/columns;
            float pitch=Mathf.Clamp(room/rows,24,34);
            float width=(Side-22)/columns;
            float start=bottom-pitch*rows;
            for (int rowIndex=0;rowIndex<lanes.Count;rowIndex++)
            {
                int siteIndex=lanes[rowIndex];
                if (siteIndex<0) continue;
                var source=Game.Sites[siteIndex];
                var row=new Rect(x+12+(rowIndex%columns)*width,start+(rowIndex/columns)*pitch+2,width-2,pitch-2);
                bool hot=Hitbox(row,Action.LocateBase,null,siteIndex);
                Paint(row,hot?raised:slate);
                float label=columns==1?84:row.width*.46f;
                Text(source.Name,row.x+7,row.center.y,14,paper,Type.Heavy,max:label-8);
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
                    Text(job.Name,row.x+label,row.center.y,14,white,max:row.width-label-82-22*(depth-1));
                    for (int slot=1;slot<depth;slot++)
                    {
                        int j=indices[slot];
                        var next=jobs[j];
                        var waiting=new Rect(row.xMax-80-22*(depth-slot),row.y,22,row.height);
                        bool hover=Hitbox(waiting,Action.CancelProduction,null,j);
                        if (hover) hint=RefundHint(next,true);
                        Icon(hover?15:next.Fleet?11:Insignia(next.Role),waiting.x+3,waiting.center.y-8,16,hover?accent:quiet);
                    }
                }
                Text(blocked?BlockClock(job):Phrase("{0}s",job.Seconds),row.xMax-27,row.center.y,12,
                    blocked?accent:amber,Type.Mono,Align.Right,max:columns==1?52:row.width-label-27);
                var cancel=new Rect(row.xMax-24,row.y,24,row.height);
                bool over=Hitbox(cancel,Action.CancelProduction,null,first);
                if (over) hint=RefundHint(job,false);
                Icon(15,cancel.x+4,cancel.center.y-8,16,over?accent:paper);
            }
            return start;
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

        // The field has no dock or camera inset until a tool needs one.
        Rect fieldControls;
        void FieldLink(Rect r,string label,Action action,string help,bool active=false)
        {
            bool hot=Hitbox(r,action,help);
            if (hot) Paint(r,raised);
            Text(label,r.center.x,r.center.y,16,active?amber:hot?white:paper,Type.Heavy,Align.Center,max:r.width-8);
        }

        void FieldBar()
        {
            var bar=fieldControls;
            Paint(bar,Fade(ink,.92f));
            float x=bar.x;
            if (Pinned!=MapLayer.Field)
            {
                FieldLink(new Rect(x,bar.y,60,bar.height),"Unpin",Action.PinLayer,"Remove the field overlay",true);
                x+=60;
            }
            FieldLink(new Rect(x,bar.y,58,bar.height),"Map",Action.Chart,"District map   M");
            FieldLink(new Rect(x+58,bar.y,90,bar.height),"Company",Action.ToggleSidebar,
                "Build   Z    /    Recruit   R    /    Research   U    /    Supplies and speed");
            var pause=new Rect(x+148,bar.y,64,bar.height);
            bool hot=Hitbox(pause,Action.Pause,play.Lan.Active?"Space pauses or resumes for both players":play.Paused?"Resume   Space":"Pause   Space    /    [ ] change speed");
            if (hot) Paint(pause,raised);
            Block(pause.x,pause.y+8,1,pause.height-16,steel);
            var tint=play.Paused?amber:paper;
            Icon(play.Paused?13:14,pause.x+8,pause.center.y-8,16,tint);
            Text(play.SpeedStep==0?"0.5x":Phrase("{0}x",play.SpeedStep),pause.x+41,pause.center.y,15,tint,Type.Heavy,Align.Center);
        }

        void Sidebar()
        {
            if (companyHidden) { FieldBar(); return; }
            float x = w-Side;
            var panel = new Rect(x,0,Side,h);
            Paint(panel,ground);
            Shade(new Rect(x-12,0,12,h),Fade(ink,0),shadow);
            Block(x,0,1,h,steel);
            Hitbox(panel,Action.Block);

            if (WatchJob!=null && !Game.WorksInProgress.Contains(WatchJob))
            {
                // Follow an open plan into service as construction completes.
                foreach (var site in Game.Sites)
                    if (!site.Lost && site.Type==Works.Outpost && site.Position==WatchJob.Start) Outpost=site;
                WatchJob=null;
            }
            if (Outpost!=null && (Outpost.Lost || Outpost.Host.Collapsed)) Outpost=null;
            if (Clinic!=null && (Clinic.Lost || Clinic.Host?.Collapsed==true)) Clinic=null;
            int used=Game.Count+Game.Company.Reserved;
            CompanyHeader(x,used);
            var playback=new Rect(x+12,h-54,Side-24,44);
            Playback(playback);
            if (ExpandedMap && layer!=MapLayer.Field)
            {
                LayerPanel(new Rect(x+12,64,Side-24,playback.y-74));
                return;
            }
            // Only a window resize moves the chart. Orders, tabs and research
            // all share the space below it.
            float mapWidth=Mathf.Clamp(168+(h-676)*.24f,168,208);
            var map=new Rect(x+12,62,mapWidth,mapWidth*.8f);
            DistrictMap(map);
            StockColumn(new Rect(map.xMax+13,map.y,w-map.xMax-25,map.height));
            float y=map.yMax+42;
            if (Outpost!=null || WatchJob!=null || PlanningWatch || Clinic!=null)
            {
                var service=new Rect(x+12,y,Side-24,playback.y-y-8);
                if (Clinic!=null) MedbayOrders(service);
                else PostOrders(service);
                return;
            }
            ResearchButton(new Rect(x+12,y,Side-112,40));
            var radio=new Rect(w-96,y,84,40);
            bool overRadio=Hitbox(radio,Action.Traffic,"Radio log   L   /   Next alert   N   /   Return   Shift+N");
            ControlFace(radio,overRadio,Dispatches);
            KeyCap("L",radio.x+8,y+10,20);
            Text("Radio",radio.x+34,y+20,17,Dispatches?ink:white,Type.Heavy);
            // Keep the five destinations in place when a locked order opens
            // research. Returning to production never requires a second click.
            y+=48;
            float split=x+12+tabs[0].width+tabs[1].width;
            OrderHeading(new Rect(x+12,y,split-x-12,23),"Build","Z",Action.Build,Keys && Tab<2);
            OrderHeading(new Rect(split,y,w-12-split,23),"Recruit",play.Mode==Tool.Build && !play.Plan.Line?"":"R",Action.Recruit,Keys && Tab>=2);
            Block(split-1,y+3,1,51,steel);
            float tabX=x+12;
            for (int i=0;i<tabs.Length;i++)
            {
                var r=new Rect(tabX,y+23,tabs[i].width,33);
                tabX+=r.width;
                PanelTab(r,tabs[i].name,Action.Tab,i,Tab==i && !ResearchOpen,tabs[i].help);
            }
            y+=60;
            float bottom=ProductionRows(x,y,playback.y-10);
            var area=new Rect(x+12,y,Side-24,bottom-y);
            if (ResearchOpen) ResearchBranches(area);
            else ShowCards(area,used>=Game.Slots);
        }

        void OrderHeading(Rect r,string name,string key,Action action,bool active)
        {
            bool hot=Hitbox(r,action,Join("Cycle ",name," tabs and show number keys"));
            if (hot) Paint(r,raised);
            Text(name,r.x+6,r.center.y,14,hot?white:quiet,Type.Heavy);
            Code(key,r.xMax-8,r.center.y,active?amber:quiet,12,Align.Right);
        }

        void PanelTab(Rect r,string label,Action action,int id,bool selected,string help=null)
        {
            bool hot=Hitbox(r,action,help,id);
            ControlFace(new Rect(r.x+1,r.y,r.width-2,r.height-2),hot,selected);
            Text(label,r.center.x,r.center.y-1,16,selected?ink:hot?white:paper,Type.Heavy,Align.Center,max:r.width-7);
        }

        void CompanyHeader(float x,int used)
        {
            var menu=new Rect(x+1,0,56,54);
            if (CanFold) FieldLink(menu,"Close",Action.ToggleSidebar,"Close company panel");
            else FieldLink(menu,"Menu",Action.Menu,play.Lan.Active?"Local menu   Esc":"Pause menu   Esc");
            var head=new Rect(menu.xMax,0,w-menu.xMax,54);
            var depot=Game.Company.Depot;
            bool hot=Hitbox(head,Action.LocateBase,null,Game.Sites.IndexOf(depot));
            if (hot)
            {
                int orders=0;
                foreach (var job in Game.Company.Queue) if (job.Source==depot) ++orders;
                hint=Join(Join(depot.Name," / ",StockReport(depot)),Phrase(" / {0} queued",orders),
                    depot==Game.Sites[0]?Phrase(" / Truck in {0}s",Game.Inbound.Remaining):null);
            }
            Shade(head,hot?raised:slate,ink);
            Block(head.x,6,1,head.height-12,steel);
            bool cycle=play.Prefs.Lighting.Value==VideoSettings.Cycle;
            Text(depot.Name,x+66,18,22,white,Type.Heavy,max:cycle?118:170);
            if (cycle)
            {
                float hour=VideoSettings.Hour(play.Phase);
                bool moon=hour<6 || hour>=18;
                var tint=moon?ice:amber;
                var disc=new Vector2(x+195,18);
                Dot(disc,10,tint);
                if (moon) Dot(disc+new Vector2(3,-2),9,hot?raised:slate);
                Code(Minutes((int)(hour*60)),x+253,18,tint,15,Align.Right);
            }
            NetworkLabel(Game.NetworkTier,x+66,40,ice);
            int stores=Game.ReportedStores(depot);
            Code(stores<0?"-- AMMO":Phrase("{0} AMMO",stores),x+158,40,stores<0?quiet:ice,10);
            Code(Pair(used,Game.Slots),w-14,18,used>=Game.Slots?accent:paper,17,Align.Right);
            int dead=Game.Headquarters.Fatalities;
            Code(dead>0?Phrase("{0} KIA",dead):"UNITS",w-14,40,dead>0?accent:quiet,11,Align.Right);
        }

        void DistrictMap(Rect slot)
        {
            if (ExpandedMap)
            {
                if (layer==MapLayer.Field && play.First is Group g && ShowSupport(g))
                {
                    Paint(slot,slate);
                    SupportLegend(slot,g);
                    Hitbox(slot,Action.Chart,"Return to the field   M");
                }
                else
                {
                    float pitch=(slot.height-10)/3;
                    StationButton(new Rect(slot.x,slot.y,slot.width,pitch),"Back to field   M",Action.Chart,0,amber);
                    StationButton(new Rect(slot.x,slot.y+pitch+5,slot.width,pitch),"Your base   Home",Action.LocateBase,0,ice);
                    StationButton(new Rect(slot.x,slot.y+2*pitch+10,slot.width,pitch),"Rival base   O",Action.Enemy,0,paper);
                }
                Text(Objective(Game.Rules,Game.Map.Layout),slot.x+4,slot.yMax+20,16,paper,Type.Heavy,max:Side-32);
                return;
            }
            chart=slot;
            var bar=new Rect(slot.x,slot.yMax+4,Side-24,34);
            var enemy=new Rect(bar.x,bar.y,34,bar.height);
            if (Hitbox(enemy,Action.Enemy,Join("Enemy FOB  /  ",Game.Rival.Sites[0].Name,"   O"))) Paint(enemy,raised);
            Icon(10,enemy.x+8,enemy.y+8,18,accent);
            LayerTabs(new Rect(enemy.xMax,bar.y,bar.width-enemy.width,bar.height),true);
        }

        void StockColumn(Rect r)
        {
            float row=r.height/3;
            Stock(new Rect(r.x,r.y,r.width,row),11,"Supplies",Number((int)Game.Supplies),amber,
                Join(Phrase("{0} supplies and ",Game.Company.DeliveryStores),Phrase("{0} people every ",Game.Company.DeliveryRecruits),
                    Phrase("{0}s after the first truck",Game.Inbound.Interval)));
            Stock(new Rect(r.x,r.y+row,r.width,row),12,"People",Number(Game.Personnel),ice,
                Join(Phrase("Next truck brings {0} people",Game.Company.NextRecruits),
                    Phrase(" / Then {0} per truck",Game.Company.DeliveryRecruits)," / Shared by buildings, units and replacements"));
            var clock=new Rect(r.x,r.y+2*row,r.width,row);
            var inbound=Game.Inbound;
            bool offline=Game.Sites[0].Lost;
            bool hot=Hitbox(clock,Action.LocateBase,null,0);
            Shade(clock,hot?raised:slate,ink);
            if (hot)
                hint=offline ? "Main FOB lost / Delivery clock stopped" :
                    Join(Phrase("Fleet {0}/4",inbound.Fleet),Phrase(" / Next delivery in {0}s",inbound.Remaining),
                        Phrase(" / Then every {0}s",inbound.Interval)," / Add trucks under Support");
            string leg=offline || !inbound.Visible ? Phrase("Fleet {0}/4",inbound.Fleet) :
                inbound.State==Freight.Unloading ? "Unloading" : inbound.State==Freight.Homebound ? "Returning" : "Inbound";
            Text(leg,r.x+7,clock.center.y-11,15,!offline && inbound.Visible?ice:quiet,max:r.width-12);
            Code(offline?"OFFLINE":Minutes(inbound.Remaining),r.x+7,clock.center.y+8,offline?accent:amber,18);
            Block(r.x,r.yMax-3,r.width,3,steel);
            Block(r.x,r.yMax-3,r.width*inbound.CycleProgress,3,offline?quiet:amber);
        }

        void Stock(Rect r,int icon,string label,string value,Color32 tint,string help)
        {
            bool hot=Hitbox(r,Action.Block,help);
            Shade(new Rect(r.x,r.y,r.width,r.height-3),hot?raised:slate,ink);
            Icon(icon,r.x+6,r.center.y-20,17,tint);
            Text(label,r.x+28,r.center.y-12,15,quiet,max:r.width-31);
            Code(value,r.x+7,r.center.y+8,white,20);
        }

        void ResearchButton(Rect r)
        {
            var f=Game.Company;
            var study=ResearchOpen ? null : f.ActiveStudy??f.NextProject;
            string help=f.AutoResearch ? "Auto on   /   Cheapest studies follow your queue" :
                f.StudyQueuePaused ? "Queue paused   /   Resume in research" : "Choose studies or enable auto research";
            bool hot=Hitbox(r,Action.Research,ResearchOpen?"Close research   U":Join("Research   U   /   ",help));
            Shade(r,hot?raised:slate,ResearchOpen?raised:slate);
            if (ResearchOpen || hot) Block(r.x,r.y,4,r.height,amber);
            KeyCap("U",r.x+10,r.y+10,20);
            float y=study==null ? r.center.y : r.y+11;
            Text(ResearchOpen?"Close research":"Research",r.x+40,y,18,white,Type.Heavy);
            int earned=f.EarnedPoints;
            if (earned!=lastEarned)
            {
                int gain=earned-lastEarned;
                award=gain<=0 ? 0 : Time.unscaledTime<awardUntil ? award+gain : gain;
                lastEarned=earned;
                awardUntil=Time.unscaledTime+2.5f;
            }
            if (ResearchOpen) return;
            if (award>0 && Time.unscaledTime<awardUntil)
                Text(Phrase("+{0}",award),r.x+117,y,14,calm,Type.Heavy,max:31);
            Text(Phrase("{0} RP",f.ResearchPoints),r.xMax-10,y,17,amber,Type.Mono,Align.Right,max:60);
            if (study!=null)
            {
                bool lab=f.HasLab;
                var color=!lab || play.Paused || f.ActiveStudy==null ? amber : ice;
                string status=f.StudyQueuePaused ? "Paused" : !lab ? "No lab" :
                    f.ActiveStudy!=null ? Minutes(f.StudySecondsLeft) :
                    study.Cost>f.ResearchPoints ? Phrase("-{0} RP",study.Cost-f.ResearchPoints) : "Next";
                Text(study.Name,r.x+40,r.y+28,15,paper,max:r.width-108);
                Text(status,r.xMax-10,r.y+28,14,color,Type.Mono,Align.Right);
                Block(r.x,r.yMax-3,r.width*f.StudyProgress,3,color);
            }
        }

        void Playback(Rect bar)
        {
            bool paused=play.Paused;
            var pause=new Rect(bar.x,bar.y,84,bar.height);
            bool hot=Hitbox(pause,Action.Pause,play.Lan.Active?"Space pauses or resumes for both players":paused?"Resume   Space":"Pause   Space");
            ControlFace(pause,hot,paused);
            var tint=paused?ink:white;
            Icon(paused?13:14,pause.x+7,pause.center.y-10,20,tint);
            Text(paused?"Resume":"Pause",pause.x+30,pause.center.y,17,tint,Type.Heavy,max:pause.width-36);

            // One continuous scale. While paused, mark the resume speed
            // without making a second button look like the active command.
            var track=new Rect(pause.xMax+8,bar.y,bar.width-pause.width-8,bar.height);
            Paint(track,slate);
            float pitch=track.width/(FieldGame.MaxSpeed+1);
            for (int step=0;step<=FieldGame.MaxSpeed;step++)
            {
                var cell=new Rect(track.x+step*pitch,track.y,pitch,track.height);
                string rate=step==0?"0.5x":Phrase("{0}x",step);
                bool active=step==play.SpeedStep;
                bool over=Hitbox(cell,Action.Speed,null,FieldGame.SpeedChoice(step));
                if (over)
                    hint=Join(paused?"Set resume speed to ":"Play at ",rate,"   /   [ ] change speed",
                        Phrase("   /   Period toggles 1x and {0}x",play.Prefs.Fast.Value));
                if (active && !paused) Paint(cell,over?white:amber);
                else
                {
                    if (over || active) Paint(cell,raised);
                    if (active) Block(cell.x,cell.yMax-4,cell.width,4,amber);
                    else if (step>0 && step-1!=play.SpeedStep)
                        Block(cell.x,cell.y+12,1,cell.height-24,steel);
                }
                var color=active ? paused?amber:ink : over?white:paper;
                Text(rate,cell.center.x,cell.center.y,step==0?18:21,color,Type.Heavy,Align.Center);
            }
        }

        // Keep the same column count when the first queue appears so a
        // second click still lands in the same column. Vehicle rows need
        // the full width for the model selector.
        internal readonly struct OrderGrid
        {
            readonly Rect area;
            readonly int columns;
            readonly float pitch;
            public readonly float Bottom;

            public OrderGrid(Rect area,int count,bool vehicles)
            {
                this.area=area;
                columns=vehicles?1:2;
                int rows=(count+columns-1)/columns;
                pitch=Mathf.Min(area.height/rows,vehicles?96:168);
                Bottom=area.y+rows*pitch;
            }

            public Rect Slot(int index) => new Rect(area.x+index%columns*area.width/columns,
                area.y+(index/columns)*pitch,area.width/columns,pitch);
        }

        void ShowCards(Rect area,bool full)
        {
            bool plans=Cards[0].Command==Action.Blueprint;
            bool placing=plans && play.Mode==Tool.Build;
            float room=plans ? (placing?90:62) : 0;
            area.height-=room;
            var grid=new OrderGrid(area,Cards.Length,Tab>=3);
            Works? focus=placing?play.Construction:null;
            // Share scans across cards, never across HUD updates (even when paused).
            if (plans)
            {
                System.Array.Clear(buildCounts,0,buildCounts.Length);
                foreach (var job in Game.WorksInProgress) ++buildCounts[(int)job.Type];
            }
            for (int i=0;i<Cards.Length;i++)
            {
                var c=grid.Slot(i);
                var choice=SelectedCard(i);
                if (choice.Command==Action.Buy && Profile.Models[Cards[i].Id] is { Length: >1 } models)
                {
                    int family=Cards[i].Id, current=variants[family];
                    var next=models[(current+1)%models.Length];
                    float height=Mathf.Min(36,c.height-4);
                    StationButton(new Rect(c.xMax-48,c.center.y-height*.5f,48,height),
                        Join(Pair(current+1,models.Length)," >"),Action.NextModel,family,ice,
                        Join("Switch to ",next.Name,"  /  ",next.Description));
                    c.width-=50;
                }
                bool over=Hitbox(c,choice.Command,null,choice.Id);
                if (plans)
                {
                    if (over) focus=(Works)choice.Id;
                    BuildCard(c,(Works)choice.Id,i,over);
                }
                else RecruitCard(c,Profile.Orders[choice.Id],i,full,choice.Command==Action.Fleet,over);
            }
            if (!plans) return;
            float y=grid.Bottom+3;
            var (first,second)=focus switch
            {
                Works.Clinic => ("Treats nearby wounded once out of fire.", "Open a medbay to order medics for evacuation."),
                Works.Outpost => ("Starts empty. Pick teams before or after building.",
                    "The linked FOB pays for each requested team."),
                Works.ForwardBase => ("Dispatch units here and extend your build area.", "Supply trucks run here from the main FOB."),
                Works.Research => ("Earn research points while the lab stands.", "Open Research to unlock new units and skills."),
                _ when Tab==1 => ("Drag a line to build. Hold Shift to chain orders.", "Snap trenches to the ports on buildings and lines."),
                _ => ("Select a house for a cheaper conversion.", "Add a depot, radio station, bunkhouse or medbay.")
            };
            Text(first,area.x+6,y+14,14,paper,Type.Heavy,max:area.width-12);
            Text(second,area.x+6,y+33,14,quiet,max:area.width-12);
            if (!placing) return;
            var button=new Rect(area.x,y+48,area.width,31);
            bool hot=Hitbox(button,Action.FindGround,"Locate open ground without placing an order");
            Paint(button,hot?raised:slate);
            Icon(18,button.x+8,button.y+7,17,calm);
            Text(play.Plan.NeedsBase ? "Find open ground near a base" : "Find open ground near our forces",
                button.x+34,button.center.y,15,hot?white:ice,Type.Heavy);
        }

        readonly int[] buildCounts=new int[Blueprint.Catalog.Length];

        // Ask the simulation for the wording only when its inputs change.
        // The forward-base limit also depends on lost and unfinished posts.
        readonly ((int supplies,int people)? key,OrderCheck result)[] buildChecks=new ((int,int)?,OrderCheck)[Blueprint.Catalog.Length];
        readonly ((int supplies,int people,bool full,Site source,int depth,int limit,int fleet,int price,bool lost,bool ordered,Tech? need,Site post,int places) key,OrderCheck result,bool valid)[] recruitChecks=
            new ((int,int,bool,Site,int,int,int,int,bool,bool,Tech?,Site,int),OrderCheck,bool)[Profile.Orders.Length+1];

        void BuildCard(Rect c,Works type,int index,bool over)
        {
            var plan = Blueprint.Of(type);
            ref var check=ref buildChecks[(int)type];
            var key=((int)Game.Supplies,Game.Personnel);
            if (check.key!=key || type==Works.ForwardBase && Game.Supplies>=plan.Cost && Game.Personnel>=plan.Staff)
                check=(key,Game.CheckBuild(Game.Company,type));
            bool convert=plan.Adaptable && Game.Supplies>=plan.ConversionCost && Game.Personnel>0;
            var result=convert ? default : check.result;
            bool active = play.Mode==Tool.Build && play.Construction==type;
            int slots=Game.Company.SiteSlots(type);
            if (over)
            {
                string description=type is Works.Bunkhouse or Works.ForwardBase ?
                    Join(plan.Description,Phrase("  /  +{0} unit slots",slots)) : plan.Description;
                hint=plan.Adaptable ? Join(description,Phrase("  /  Convert: {0} supplies + 1 person",plan.ConversionCost)) :
                    Join(plan.Name,"  /  ",description);
                if (!result.Success) hint=Join(hint,"  /  ",result.Error);
            }
            int building=buildCounts[(int)type];
            string note=building>0?Phrase("{0} in progress",building):
                type==Works.Research?Phrase("+1 RP every {0}s",ResearchNode.LabSeconds):
                type==Works.Clinic?Phrase("Treats within {0} m",Game.Company.MedbayReach):
                type==Works.Outpost?Phrase("{0} seats / assign teams",PostRoster.Capacity):
                type==Works.ForwardBase?Phrase("Supply +{0} slots",slots):
                type==Works.Trench?"Joins nearby posts":type==Works.Wire?"Stops infantry":
                type==Works.TankTraps?"Stops vehicles":"Cover for infantry";
            Card(c,Art(type).picture,plan.Name,plan.Cost==0?"FREE":plan.Line?Phrase("{0}/m",plan.Cost):Number(plan.Cost),plan.Staff,result.Missing,
                over,active,index,note,
                annex:type==Works.Research ? Art(Works.Relay).picture : -1,ring:type==Works.Outpost);
        }

        string UnitDescription(Profile unit)
        {
            string description=unit.Description;
            return unit.Family==Role.Workshop ? Join(Phrase("+{0}% construction speed. ",Game.Company.WorkshopPercent),description) : description;
        }

        void RecruitCard(Rect c,Profile unit,int index,bool full,bool fleet,bool over)
        {
            var role=unit.Family;
            var f=Game.Company;
            var source=f.ProductionSite(out int depth,fleet,Outpost);
            Tech? next=f.CanRecruit(role)?null:f.NextStudy(ResearchNode.RequiredFor(role).Id);
            int places=Outpost==null ? 0 : Game.PostVacancies(f,Outpost);
            queued.TryGetValue((unit,fleet),out var entry);
            var (first,n,waiting)=entry;
            int price=fleet?Game.FleetPrice:f.UnitCost(role);
            var key=((int)Game.Supplies,Game.Personnel,full,source,depth,f.QueueLimit,Game.Inbound.Fleet,price,source?.Lost!=false,n>0,next,Outpost,places);
            ref var check=ref recruitChecks[fleet?Profile.Orders.Length:unit.OrderId];
            if (!check.valid || check.key!=key)
                check=(key,Game.CheckRecruit(f,fleet?Role.Hauler:role,fleet,fleet?null:Outpost,out _),true);
            string error=check.result.Error;
            int seconds=fleet?f.ConvoySeconds:f.DispatchSeconds(role);
            bool complete=fleet && Game.Inbound.Fleet>=4;
            if (over)
            {
                string purpose=fleet?"Convoy truck / Shortens the next delivery cycle":UnitDescription(unit);
                hint=complete?Phrase("Fleet complete / {0}s deliveries",Game.Inbound.Interval):
                    first!=null && first.Left<=0?Join(first.Name," / ",BlockReason(first)," / Right-click cancels last"):
                    Join(purpose,"  /  ",n>0?"Right-click cancels last":error??Join(Number(seconds),"s at ",source?.Name));
            }
            string note=complete?Phrase("{0}s cycle",Game.Inbound.Interval):first==null?Phrase("{0}s",seconds):waiting?Phrase("{0} waiting",n):
                first.Left<=0?BlockClock(first):Phrase("{0}s left",first.Seconds);
            if (next.HasValue)
            {
                var step=ResearchNode.For(next.Value);
                int at=f.StudyIndex(step);
                note=f.ActiveStudy?.Id==next ? Join(!f.HasLab || play.Paused?"Paused ":"Studying ",Minutes(f.StudySecondsLeft))
                    : at>=0 ? Phrase("Queued {0}",at+1) : step.Name;
                if (over) hint=Join(error,"  /  Click to view research");
            }
            else if (n==0 && !fleet)
            {
                if (Outpost!=null && places<unit.Members) note="No space";
                else if (full) note="No unit slots";
            }
            Card(c,Picture(unit),fleet?"More deliveries":unit.Name,complete?"MAX":Number(price),
                complete?0:fleet?3:unit.Personnel,check.result.Missing,over,n>0,index,note,next.HasValue,bust:unit.Human);
        }

        void Card(Rect c,int picture,string name,string cost,int staff,MissingResource missing,bool over,bool active,int index,string note,
            bool locked=false,int annex=-1,bool bust=false,bool ring=false)
        {
            bool tile=c.width<200;
            bool tall=tile && c.height>=92;
            var face=new Rect(c.x+2,c.y+2,c.width-4,c.height-4);
            Shade(face,over?raised:active?slate:Fade(slate,.72f),over?slate:ink,true);
            Block(face.x,face.y,face.width,1,over?white:steel);
            if (active) Block(face.x,face.y,3,face.height,amber);

            // Large tiles put prices beside the illustration. On a short
            // screen move them below the caption to keep all orders visible.
            float art=tile ? tall?83:Mathf.Min(48,face.height-18) : 68;
            float artHeight=face.height-(tile?tall?41:18:0);
            float cy=face.y+artHeight/2;
            float size=Mathf.Min(art*(annex>=0?.64f:1),artHeight*(bust?.96f:1));
            float x=face.x+3+(art-size)/2;
            float top=cy-size*.5f;
            float alpha=locked && !over?.58f:1;
            if (annex>=0) Portrait(annex,x+size*.24f,top,size,alpha);
            if (ring) RingPortrait(new Vector2(x+size*.5f,cy),size);
            else Portrait(picture,annex>=0?x-size*.24f:x,top,size,alpha);
            if (Keys && index<10) KeyCap(Number((index+1)%10),face.x+1,face.y+1,17);

            float left=face.x+(tall?9:art+7);
            float right=face.xMax-(tile?5:102);
            float mid=tall?face.yMax-22:cy;
            bool slim=artHeight<36 && !tall;
            Text(name,left,mid-(slim?7:9),slim?15:18,locked&&!over?quiet:white,Type.Heavy,max:right-left);
            float line=mid+(slim?7:10);
            if (locked) { Padlock(left,line,ice); left+=18; }
            Text(note,left,line,slim?12:14,locked?ice:active?amber:quiet,max:right-left);

            float price=tile ? tall?face.xMax-59:face.x+9 : right+4;
            float y=tall ? cy-(staff>0?10:0) : tile?face.yMax-9:cy;
            bool cash=missing!=MissingResource.Supplies;
            Icon(11,price,y-8,16,cash?amber:accent);
            Code(cost,price+19,y,cash?paper:accent,14);
            if (staff>0)
            {
                bool people=missing!=MissingResource.Personnel;
                if (tall) y+=21;
                else price+=tile?78:59;
                Icon(12,price,y-8,16,people?ice:accent);
                Code(Number(staff),price+18,y,people?paper:accent,14);
            }
        }

        // An overhead miniature of the same earth bank, open entrances and
        // mast as the field model. The rectangular bunker art is retired here.
        void RingPortrait(Vector2 center,float size)
        {
            var edge=new Color32(191,168,124,255);
            var shade=new Color32(93,75,55,255);
            var floor=new Color32(48,41,35,255);
            Vector2 At(float angle,float distance) => center+
                new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)*.62f)*size*distance;
            for (int i=0;i<Skirmish.PostRingSides;i++)
            {
                float step=2*Mathf.PI/Skirmish.PostRingSides;
                float t=step*i+.15f;
                Stroke(At(t,.34f),At(t+step,.34f),size*.14f,floor);
                Stroke(At(t,.23f),At(t+step,.23f),size*.044f,shade);
                if (i%6==0) continue;
                var a=At(t,.42f);
                var b=At(t+.92f*step,.42f);
                Stroke(a,b,size*.077f,shade);
                var up=Vector2.up*size*.039f;
                Stroke(a-up,b-up,size*.057f,edge);
            }
            Stroke(center,center-Vector2.up*size*.34f,2,paper);
            Block(center.x,center.y-size*.34f,size*.2f,size*.1f,unitBlue);
        }

        void KeyCap(string label,float x,float y,float size=19)
        {
            var key=new Rect(x,y,size,size);
            Paint(key,paper);
            Block(key.x,key.yMax-2,key.width,2,quiet);
            Code(label,key.center.x,key.center.y-1,ground,12,Align.Center);
        }

        // Where the panels will be this frame, before anything is drawn.
        readonly List<Group> rosterUnits=new();
        bool squadControls, digControls;
        // Keep the follow caption below the town progress bars and above incoming messages.
        float FollowSpace => play.Following ? 32 : 0;
        bool ShortScore => CanFold && !scoreOpen;
        float TrafficTop => (ShortScore?54:Game.Rules.Towns?110:74)+FollowSpace;
        bool ShortCard => play.SelectedPerson<0 && detailGroup==null;
        const int RosterTop=54;
        void Measure()
        {
            rosterUnits.Clear();
            foreach (var g in Units) if (g.Party<0 && !g.Archived(Game.Ticks)) rosterUnits.Add(g);
            int count = rosterUnits.Count;
            var first = play.First;
            if (first!=detailGroup) detailGroup=null;
            float controlsWidth=212+(Pinned!=MapLayer.Field?60:0);
            fieldControls=companyHidden ? new Rect(w-controlsWidth-12,12,controlsWidth,34) : default;
            card = default;
            if (first!=null && ShortCard)
            {
                bool specialist=ShowSupport(first);
                float height=68+(specialist?SupportHeight:0);
                card=new Rect(0,h-height,specialist?604:368,height);
            }
            else if (first!=null)
            {
                squadControls=digControls=false;
                foreach (var g in play.Selection)
                {
                    if (!Game.CanOrder(g)) continue;
                    squadControls |= g.Stats.Human;
                    digControls |= Blueprint.Of(Works.Trench).CanBuild(g.Role);
                }
                bool singleSquad=play.Selection.Count==1 && first.Stats.Human;
                float ph=play.Selection.Count>6 ? 166 : singleSquad ? 160 : 138;
                if (digControls) ph+=34;
                if (singleSquad && play.SelectedPerson>=0) ph+=20;
                if (ShowSupport(first)) ph+=SupportHeight;
                card = new Rect(0,h-ph-18,Mathf.Min(610,w-Side-72)+56,ph+18);
            }
            // Leave a full line for feedback between the last row and card.
            float bottom=(card.width>0?card.y:h)-48;
            int rows=RowsThatFit(bottom-(RosterTop-12),count);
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
            bool open=rosterOpen && play.Prefs.Roster.Enabled && visible>0;
            roster=new Rect(0,0,open?252:216,RosterTop+(open?6+visible*RosterPitch+(count>rows?PageBar:0):0));
            float cx = Mathf.Max(472,(w-Side)*.5f);
            objectiveBounds=new Rect(cx-220,0,440,TrafficTop);
            if (Dispatches) MeasureRadio(bottom);
            ticker = Dispatches ? new Rect(radioBox.x-6,0,radioBox.width+18,radioBox.yMax) :
                new Rect(cx-220,0,440,TrafficTop+(play.Prefs.Radio.Enabled?(play.Voices?.Caption!=null?70:32):0));
        }

        void ToolIcon(Rect rect,int icon,Action action,string help)
        {
            bool hot=Hitbox(rect,action,help);
            if(hot) Paint(rect,raised);
            Icon(icon,rect.center.x-9,rect.center.y-9,18,hot?amber:paper);
        }

        static int StockLimit(Group g) => g.ReportedSupply.capacity;

        static string StockAlert(Group g)
        {
            if (!g.Ready) return null;
            var (stock,capacity)=g.ReportedSupply;
            if (capacity==0) return null;
            if (stock==0) return g.Stats.Human?"Out of ammo":"Empty";
            return Group.LowSupply(stock,capacity)?"Low stock":null;
        }

        // Only the first nine roster numbers are keys. Z and R temporarily
        // assign those keys to the sidebar instead.
        bool UnitKey(Group g) => !Keys && g.Number is { Length:1 };

        void UnitBadge(Group g,Rect badge,bool active)
        {
            if (UnitKey(g)) KeyCap(g.Number,badge.x,badge.y,badge.width);
            else
            {
                var tint=UnitTint(g);
                Paint(badge,active?tint:slate);
                Code(g.Number,badge.center.x,badge.center.y,active?ink:tint,13,Align.Center);
            }
        }

        static bool NamedByRole(Group g) => g.Call.StartsWith(g.Stats.Name,System.StringComparison.Ordinal) &&
            (g.Call.Length==g.Stats.Name.Length || g.Call[g.Stats.Name.Length]==' ');

        // Every unit, top left. The number matches its field label and destination pin.
        void Roster()
        {
            bool enabled=play.Prefs.Roster.Enabled && rosterUnits.Count>0;
            float x=12;
            if (CanFold)
            {
                var menu=new Rect(x,12,60,34);
                Paint(menu,Fade(ink,.92f));
                FieldLink(menu,"Menu",Action.Menu,play.Lan.Active?"Local menu   Esc":"Pause menu   Esc");
                x+=menu.width;
            }
            if (enabled)
            {
                var toggle=new Rect(x,12,86,34);
                Paint(toggle,Fade(ink,.92f));
                FieldLink(toggle,Phrase("Units  {0}",rosterUnits.Count),Action.ToggleRoster,
                    rosterOpen?"Hide unit list":"Show unit list   /   Number keys select units",rosterOpen);
                x+=toggle.width;
            }
            if (companyHidden)
            {
                var radio=new Rect(x,12,54,34);
                Paint(radio,Fade(ink,.92f));
                FieldLink(radio,"Radio",Action.Traffic,"Radio log   L   /   Next alert   N",Dispatches);
            }
            if (!enabled || !rosterOpen) return;
            float y=RosterTop;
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
                var row = new Rect(12,y,228,RosterPitch);
                bool over = Hitbox(row,Action.Group,null,g.Id);
                if (over) hint = Join(OrderInfo(g),UnitKey(g) ? Join("  /  Press ",g.Number," to select") : "",
                    "  /  Click again to locate");
                var tint = UnitTint(g);
                Shade(row,active||over?raised:slate,active?slate:Fade(ink,.95f));
                if (active) Block(row.x,row.y,3,row.height,amber);
                Block(row.x,row.y,228,1,Fade(steel,.65f));
                UnitBadge(g,new Rect(row.x+9,row.center.y-11,22,22),active);
                Icon(Insignia(g.Role),row.x+38,row.center.y-12,24,tint);
                string warning=g.Pending || !g.Ready || g.Wounded>0 ? null : StockAlert(g);
                var activity=warning??Activity(g);
                float space=row.width-76;
                Text(g.Call,row.x+69,row.y+11,16,active?amber:white,Type.Heavy,max:space);
                Text(activity,row.x+69,row.y+28,14,warning!=null?amber:g.ActiveOrder||g.Wounded>0||g.Damaged?tint:quiet,max:space);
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
            string state=Activity(g);
            if (g.Pending)
            {
                int wait=ReportAge(g.OrderedAt);
                state=Join(state,wait==0 ? "  /  Awaiting reply" : Phrase("  /  Awaiting reply for {0}s",wait));
            }
            else
            {
                if (g.Holding) state=Join(state,"  /  Hold until reassigned");
                if (g.Issued>0 && g.Feedback!=null && g.Reply!=OrderReply.Acknowledged)
                    state=Join(state,"  /  Last reply: ",g.Feedback);
            }
            string age=ReportLabel(g.ReportedAt);
            if (g.ReportedAt>=0 && g.ReceivedAt-g.ReportedAt>=20)
                age=Join(age,Phrase(" ({0}s in transit)",(g.ReceivedAt-g.ReportedAt)/20));
            string title=NamedByRole(g) ? g.Call : Join(g.Call,"  /  ",g.Stats.Name);
            return Join(title,"  /  ",state,Join("  /  ",age));
        }

        string PersonName(in PersonReport p) => Join(p.Grade," ",p.Name);

        internal static string Status(in PersonReport p) => p.Condition==Condition.Dead ? p.Recovered?"Returned":"KIA" :
            p.Duty==Duty.Evacuated ? p.Dragging?"Dragged":"Carried" : p.Condition==Condition.Unable ? "Down" :
            p.Transferring ? "Transfer" : p.HeldUp ? "Held up" :
            p.Pinned ? "Pinned" : p.Suppressing ? "Suppressing" : p.Smoking ? "On break" :
            p.Entry.Active && p.Building<0 ? "At door" :
            p.IndoorPosition!=null && p.Duty is Duty.Moving or Duty.Holding ? p.IndoorPosition :
            p.Duty switch
            {
                Duty.Carrying => p.Dragging?"Dragging":"Carrying", Duty.Assisting => p.Approaching?"To aid":"Helping",
                Duty.SeekingShelter => "To cover",
                Duty.Working => "Working", Duty.Holding => "At post", Duty.Resting => "Resting",
                Duty.Moving => p.Stance==Stance.Prone ? "Crawling" : p.Running ? "Running" :
                    p.Stance==Stance.Crouch ? "Low move" : p.Condition==Condition.Injured ? "Limping" : "Moving",
                Duty.Recovering => "Recovery", Duty.Returning => "Returning",
                _ => p.Condition==Condition.Injured ? "Hurt" : p.Condition==Condition.Exhausted ? "Winded" :
                    p.InTrench ? p.Vigil switch { Vigil.Watching=>"On watch", Vigil.Alert=>"Alert", Vigil.Resting=>"Resting", _=>"In trench" } : p.Stance==Stance.Prone ? "Prone" : p.Stance==Stance.Crouch ? "Crouched" : p.Sheltered ? "In cover" : "Ready"
            };

        Color32 StatusTint(in PersonReport p) => p.Recovered ? quiet : p.Condition is Condition.Unable or Condition.Dead ? accent :
            p.Condition is Condition.Injured or Condition.Exhausted || p.HeldUp || p.Pinned || p.Entry.Active ||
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

        string KitLine(in PersonReport p)
        {
            string gear=p.Kit.Load switch
            {
                FieldLoad.NoPack=>"No rucksack", FieldLoad.NoBelt=>"No belt",
                FieldLoad.NoVest=>"No vest", _=>"Full kit"
            };
            string item=p.Kit.Issued switch
            {
                Special.Smoke=>p.Kit.Spent ? "Smoke grenade used" : "Smoke grenade",
                Special.Dressing=>p.Kit.Spent ? "Dressing used" : "Field dressing",
                Special.Thermos=>p.Kit.Spent ? "Empty thermos" : "Thermos",
                Special.MapCase=>"Map case", Special.Rope=>"Rope", _=>null
            };
            return item==null ? gear : Join(gear,"  /  ",item);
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
            if (ShortCard) { SelectionSummary(r,g); return; }
            r.width-=36;
            if (play.SelectedPerson<0)
                StationButton(new Rect(r.xMax+2,r.y,34,34),"X",Action.ToggleUnit,0,paper,"Hide unit details");
            PanelPlate(r,ink);
            Block(r.x,r.y,106,3,amber);
            if (digControls)
            {
                var suppression=Game.SuppressionOrdered(play.Selection);
                float width=suppression.HasValue ? (r.width-72)/9 : (r.width-67)/8;
                var key=new Rect(r.x+8,r.yMax-34,width,27);
                void Order(string label,Action action,string tip,bool selected=false,int id=0)
                {
                    bool hot=Hitbox(key,action,tip,id);
                    ControlFace(key,hot,selected);
                    Text(label,key.center.x,key.center.y,14,selected?ink:white,Type.Heavy,Align.Center,max:key.width-6);
                    key.x+=key.width+5;
                }
                Order("Dig in",Action.DigIn,"Click or drag to dig. Right-click a finished trench to occupy it.",play.DiggingIn);
                if (squadControls)
                {
                    Order("Occupy",Action.OccupyTrench,"Click a trench to take cover. Auto stance shares watch with nearby squads.",play.Mode==Tool.Occupy);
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
                    if (suppression.HasValue) key.width-=3;
                    Order("Auto",Action.Posture,"Let each person choose their stance",!mixed && stance==null,-1);
                    Order("Stand",Action.Posture,"Stay upright when free to move",!mixed && stance==Stance.Stand,(int)Stance.Stand);
                    Order("Crouch",Action.Posture,"Stay crouched and move slowly",!mixed && stance==Stance.Crouch,(int)Stance.Crouch);
                    Order("Prone",Action.Posture,"Lie down and crawl where space allows",!mixed && stance==Stance.Prone,(int)Stance.Prone);
                    key.x+=8;
                    if (suppression is bool active)
                    {
                        key.width=width+12;
                        Order("Suppress",Action.Suppress,active ? "Return to automatic suppression" :
                            "Squads decide automatically. Click to have everyone suppress at reduced accuracy.",active);
                        key.width=width;
                    }
                    Order("Regroup",Action.Regroup,"Regroup selected squads   C");
                    Order("Locate",Action.LocateStray,"Find the farthest member   J");
                }
                r.height-=34;
            }
            if (play.Selection.Count>1) { Several(r); return; }
            if (play.SelectedPerson>=0 && g.Stats.Human) { Soldier(r,g,play.SelectedPerson); return; }
            if (ShowSupport(g))
            {
                r.height-=SupportHeight;
                Support(new Rect(r.x+8,r.yMax,r.width-16,SupportHeight-6),g);
            }
            Unit(r,g);
        }

        const float SupportHeight=48;
        bool ShowSupport(Group g) => play.Selection.Count==1 && play.SelectedPerson<0 &&
            Game.CanOrder(g) && g.Role is Role.Drone or Role.Mortar or Role.Sniper or Role.AntiArmor;

        string EntryLine(EntryReport entry) => entry.Progress==0 ? entry.Status :
            Join(entry.Status,Phrase(" / {0}%",Mathf.Abs(entry.Progress)));

        string Activity(Group g)
        {
            var label=g.DescribeActivity(out var detail);
            if (g.Entry.Active && !g.Pending && g.Ready) return EntryLine(g.Entry);
            if (detail==Group.ActivityDetail.Trench)
            {
                int inside=0,watch=0,alert=0;
                for (int i=0;i<g.People.Length;i++)
                {
                    ref readonly var person=ref g.People[i];
                    if (!person.InTrench || person.Condition is Condition.Dead or Condition.Unable) continue;
                    ++inside;
                    if (person.Vigil==Vigil.Watching) ++watch;
                    if (person.Vigil==Vigil.Alert) ++alert;
                }
                return Join(Pair(inside,g.Present)," in trench",alert>0?" / Alert":watch>0?Phrase(" / {0} on watch",watch):
                    inside<g.Present?" / Entering":" / Resting");
            }
            if (g.Role!=Role.Mortar || g.Pending || !g.Ready || g.Busy || g.Safe || g.Garrison>=0) return label;
            var team=Game.Sections(1)[g.Id];
            // The crew moving to its individual stations can leave a stale
            // travel report on the desk while the team is already set up.
            if (team.LaidAt<0 || detail!=Group.ActivityDetail.Idle && !g.EnRoute) return label;
            if (Game.Ticks<team.LaidAt) return "Setting up";
            if (team.Mission!=null) return team.Mission.Ordered ? "Fire mission" : "Auto fire";
            return team.AvailableRounds>0 ? "Ready" : "Out of rounds";
        }

        void Support(Rect r,Group g)
        {
            var team=Game.Sections(1)[g.Id];
            string state,detail,label,tip;
            Action action;
            var report=SupportReport(g);
            bool locate=g.Role==Role.Mortar ? Game.MissionPoint(g).HasValue : report.HasValue;
            if (g.Role==Role.Drone)
            {
                state=g.FlightState switch
                {
                    DroneState.Scouting => "Scouting  /  No recent reports",
                    DroneState.Launching => "Drone launching",
                    DroneState.Recalling => "Drone returning to team",
                    _ when g.Garrison>=0 || g.Posted => "Grounded  /  Move the team into the open",
                    _ when g.Busy => "Grounded  /  Team working",
                    _ when !team.Leader.Mobile => "Grounded  /  Operator unavailable",
                    _ => "Grounded  /  Waiting for the team to stop"
                };
                if (g.Scouting)
                    state=Join("Orbiting ",GridName(g.Position),"  /  ",droneContacts.Count==0 ? "Nothing in view" :
                        Phrase("{0} in view",droneContacts.Count));
                if (g.Scouting && report.HasValue) state=Join(state,"  /  Dashes show patrol");
                detail=report is Sighting seen ? ReportDetail(seen) :
                    g.Scouting ? "Dashes show the patrol. Blue rings mark current contacts." :
                    "Patrols around the team when it stops outdoors.";
                bool airborne=Game.DronePose(g,1,out _);
                bool stop=!airborne && g.EnRoute && !g.Busy && !g.Posted;
                label=airborne ? "Find drone" : stop ? "Stop here" : "Find team";
                action=airborne ? Action.FindDrone : stop ? Action.Halt : Action.Frame;
                tip=airborne ? "Center the camera on the drone. The blue circle on the map shows its scouting area." :
                    stop ? "Halt the team here to start scouting" : "Center the camera on the team";
            }
            else if (g.Role is Role.Sniper or Role.AntiArmor)
            {
                var issue=SpecialistStatus(g);
                state=Join(issue ?? g.Stats.Name,
                    issue==null ? Phrase("  /  {0} m reach",Mathf.RoundToInt(team.People[0].Range)) : "",
                    report.HasValue ? "  /  Last reported target" : "  /  No reported target");
                detail=report is Sighting focus ? ReportDetail(focus) : issue!=null ? "Select a team member for details." :
                    g.Role==Role.Sniper ? "One marksman and one rifleman." : "The launcher targets armor. The others cover the team.";
                action=locate ? Action.FindReport : issue==null ? Action.MapLayer : Action.Frame;
                label=locate ? "Find report" : issue==null ? "Show range" : "Find team";
                tip=locate ? "Go to the last reported target position" : issue==null ? "Show range on the map" : "Center on the team";
            }
            else
            {
                bool picking=play.Mode==Tool.AimMission;
                var mission=team.Mission;
                int rounds=team.AvailableRounds;
                bool sending=team.SendingMission(g);
                state=sending ? "Sending order" :
                    team.Garrison!=null && team.LaidAt<0 ? "Inside  /  Move the team outdoors" :
                    team.Work!=null ? "Team working" :
                    team.LaidAt<0 ? "Sets up when the team stops" :
                    team.LaidAt>Game.Ticks ? Phrase("Setting up  /  {0}s",SecondsUntil(team.LaidAt)) :
                    mission?.Spotting>=0 ? Phrase("Waiting for impact  /  {0}s",SecondsUntil(mission.Spotting)) :
                    rounds==0 ? "Out of rounds" :
                    g.Holding ? "Automatic orders paused" :
                    mission?.Effect==true ? Phrase("Firing  /  {0} left in mission",mission.Rounds) :
                    mission!=null ? "Aiming" :
                    team.NextMortar>Game.Ticks ? Phrase("Ready  /  Next report check in {0}s",SecondsUntil(team.NextMortar)) :
                    "Ready  /  Checking reports";
                state=Join(state,rounds==1 ? "  /  1 round" : Phrase("  /  {0} rounds",rounds),"  /  ",missionReach);
                detail=Game.MissionPoint(g) is Vector2 at ?
                    Join(sending || mission.Ordered ? "Your target  " : "Auto target  ",GridName(at),
                        Phrase("  /  {0} m",Mathf.RoundToInt(Vector2.Distance(at,g.Position))),"  /  X to hold") :
                    rounds==0 ? "Resupply at a depot or supply truck." :
                    g.Holding ? "Move or pick a target to resume." :
                    "Red dashes mark the inner limit. Gold marks the outer limit.";
                action=Action.AimMission;
                label=picking ? "Cancel" : "Pick target";
                tip=picking ? "Cancel targeting   Esc" : "Click ground or map to stop here and assign a target. Shortcut  Alt + right-click.";
            }
            Paint(r,slate);
            var key=new Rect(r.xMax-116,r.y+5,110,r.height-10);
            bool empty=g.Role==Role.Mortar && team.AvailableRounds==0 && play.Mode!=Tool.AimMission;
            bool hot=!empty && Hitbox(key,action,tip);
            Paint(key,empty?quiet:hot?white:amber);
            Text(label,key.center.x,key.center.y,15,ink,Type.Heavy,Align.Center,max:key.width-6);
            if (g.Role==Role.Mortar || g.Role==Role.Drone && (locate || g.Scouting))
            {
                key.x-=100;
                key.width=94;
                bool target=g.Role==Role.Mortar;
                bool over=Hitbox(key,locate ? Action.FindReport : Action.MapLayer,
                    !locate ? "Open the field map" : target ? "Center on this order" : "Center on the latest drone report");
                Paint(key,over?white:ice);
                string link=target ? (locate?"Find target":"Show range") : (locate?"Find report":"Patrol map");
                Text(link,key.center.x,key.center.y,15,ink,Type.Heavy,Align.Center);
            }
            float width=key.x-r.x-16;
            Text(state,r.x+8,r.y+12,15,ice,Type.Heavy,max:width);
            Text(detail,r.x+8,r.y+30,14,paper,max:width);
        }

        string ReportDetail(Sighting seen) => Join(seen.Stats.RivalName,"  /  ",GridName(seen.Position),
            Phrase("  /  Reported {0}s ago",ReportAge(seen.At)));

        int SecondsUntil(int tick) => (tick-Game.Ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond;

        void Unit(Rect r,Group g)
        {
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Shade(frame,raised,slate,true);
            Portrait(Picture(g.Stats),frame.x,frame.y,100);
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
            UnitBadge(g,new Rect(left,r.y+11,22,22),true);
            string call = Upper(g.Call);
            float cx = r.xMax-85;
            var (stores,capacity)=g.ReportedSupply;
            float nameEnd=cx-(capacity>0?146:10);
            Text(call,left+30,r.y+22,19,white,Type.Heavy,spacing:.6f,max:nameEnd-left-30);
            float nameX=left+38+Length(call,19,Type.Heavy,.6f);
            if (!NamedByRole(g) && nameEnd-nameX>=Length(g.Stats.Name,12))
                Text(g.Stats.Name,nameX,r.y+23,14,quiet,max:nameEnd-nameX);
            if (capacity>0)
            {
                string alert=StockAlert(g);
                var stock=new Rect(cx-138,r.y+9,130,26);
                bool recipient=Game.CanSupplyGroup(g);
                var (label,help)=recipient ? TruckAction(null,g) : ("Routes","Manage field trucks and cargo in Supply");
                bool over=recipient ? Hitbox(stock,Action.SupplyGroup,help,g.Id) :
                    Hitbox(stock,Action.MapLayer,help,(int)MapLayer.Supply);
                ControlFace(stock,over);
                Text(label,stock.x+5,stock.center.y,13,alert==null?paper:amber,max:67);
                Code(stores<0?"?":Pair(stores,capacity),stock.xMax-4,stock.center.y,alert==null?ice:amber,10,Align.Right);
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
            string activity=job==null || g.WorkBlocked ? Activity(g) : Join(job.Label,"  /  ",WorkLabel(job));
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
            bool place=g.TrenchPosts==null && g.ActiveOrder && g.Party<0 && !g.EnRoute && g.Place!=null && !(g.Pending && g.Purpose==MovePurpose.Direct);
            float used=place?Mathf.Min(span*.65f,Length(activity,15)):span;
            Text(activity,left,r.y+45,15,g.Pending?amber:g.Wounded>0?accent:ice,max:used);
            if (place) Text(g.Place,left+used+8,r.y+45,14,quiet,max:span-used-8);
            if (Game.CanOrder(g)) StationButton(new Rect(cx,r.y+8,77,34),"Hold   X",Action.Halt,0,paper,
                Game.SupplyFor(g)!=null ? "Stop and end the supply route   X" :
                g.Role==Role.Drone ? "Hold here and patrol when stationary   X" : "Hold until reassigned   X");
            StationButton(new Rect(cx,r.y+47,77,34),"Focus   F",Action.Frame,0,paper);
            StationButton(new Rect(cx,r.y+86,77,34),"Follow   I",Action.Inspect,0,paper,"Follow a person   I");
            var area = new Rect(left,r.y+58,cx-left-10,r.yMax-r.y-64);
            if (g.Stats.Human) Squad(area,g);
            else
            {
                string info=Game.SupplyFor(g) is SupplyLine line ?
                    Join(Join(line.Source.Name," to ",line.Destination?.Name??line.Target.Call)," / ",line.Status) :
                    Game.CanHaul(g) && !g.ActiveOrder ? "Right-click a group or outpost to keep it supplied." :
                    g.Pending ? UnitDescription(g.Stats) : g.Feedback ?? UnitDescription(g.Stats);
                Text(info,left,r.y+70,14,quiet,max:area.width);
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
                        hint=Join(PersonName(p),"  /  ",info,Join("  /  ",KitLine(p),"  /  ",ReportLabel(p.At)));
                        if (p.LastSuppression>=0) hint=Join(hint,"  /  Last suppressive fire ",Clock(p.LastSuppression));
                    }
                    var tint = StatusTint(p);
                    Paint(cell,hot||play.SelectedPerson==i?raised:slate);
                    Block(cell.x,cell.y,2,cell.height,tint);
                    if (p.Condition==Condition.Unable || p.AidPercent>0)
                        Block(cell.x,cell.yMax-2,cell.width*p.AidPercent*.01f,2,calm);
                    else if (p.Condition!=Condition.Dead && g.Stats.Human)
                    {
                        int limit=g.Stats.Member(i).PersonalStores;
                        Block(cell.x,cell.yMax-2,cell.width*p.Ammo/limit,2,Group.LowSupply(p.Ammo,limit)?amber:ice);
                    }
                    Code(Upper(p.Grade),cell.x+6,cell.center.y,quiet,9);
                    Text(p.Name,cell.x+(colW>150?40:36),cell.center.y,13,white,Type.Heavy,max:colW-(colW>150?96:84));
                    Text(Status(p),cell.xMax-4,cell.center.y,12,tint,align:Align.Right,max:52);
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
            Shade(frame,raised,slate,true);
            // Art/bake.py packs the heads in people.LIVERY order. Use the
            // reported identity, just like the name and rank on this card.
            var member=g.Stats.Member(index);
            int slot=InfantryIndex(member.Family)*12+FieldView.Individual.Head(p.Key);
            Paint(frame,Color.white,new Rect(4+slot%16*128,3204+slot/16*128,120,120));
            Block(frame.x,frame.yMax-3,frame.width,3,StatusTint(p));
            Hitbox(frame,Action.Frame,"Back to the unit   F");
            StationButton(new Rect(frame.x,frame.yMax+5,frame.width,34),"Unit   F",Action.Frame,0,paper,"Back to the unit   F");
            float left = r.x+120;
            Text(Upper(p.Grade),left,r.y+22,20,white,Type.Heavy,spacing:.6f,max:54);
            Text(Upper(p.Name),left+60,r.y+22,20,white,Type.Heavy,spacing:.6f,max:176);
            Text(g.Call,left+250,r.y+23,14,quiet,max:94);
            string job=member.Family switch
            {
                Role.AntiArmor => "Launcher", Role.Guard => "Gunner", Role.Sniper => "Marksman",
                Role.Line => "Rifleman", _ => member.Name
            };
            Text(job,left+352,r.y+23,14,quiet,max:120);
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
            Text(KitLine(p),left,r.y+122,13,p.Kit.Carried==Special.Smoke?ice:paper,max:r.xMax-left-14);
            var senses=(p.SawAt/20,p.HeardAt/20);
            if (p.SawAt<0) senses.Item1=-1;
            if (p.HeardAt<0) senses.Item2=-1;
            if (sensesLine==null || sensesKey!=senses)
            {
                sensesKey=senses;
                sensesLine=$"SEEN {(p.SawAt<0?"--":Clock(p.SawAt))}    HEARD {(p.HeardAt<0?"--":Clock(p.HeardAt))}";
            }
            Code(sensesLine,left,r.yMax-14,quiet,10);
            if (p.LastSuppression>=0)
            {
                float x=left+Length(sensesLine,10,Type.Mono,.22f)+12;
                float end=r.xMax-(r.width>512 && g.Service!=null ? 156 : 14);
                string last=Join("SUPPRESS ",Clock(p.LastSuppression));
                if (x+Length(last,10,Type.Mono,.22f)<=end) Code(last,x,r.yMax-14,ice,10);
            }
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
            Text("Right-click for a shared destination  /  Shift-click to adjust",r.x+14,r.y+44,14,quiet,max:r.width-172);
            float cw = (r.width-30)/2;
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
                Text(alert??Activity(g),cell.xMax-5,cell.center.y,12,alert==null?quiet:amber,align:Align.Right,max:cw-120);
            }
            StationButton(new Rect(r.xMax-152,r.y+8,68,34),"Hold   X",Action.Halt,0,paper);
            StationButton(new Rect(r.xMax-78,r.y+8,70,34),"Focus   F",Action.Frame,0,paper);
        }

        void SelectionSummary(Rect r,Group g)
        {
            bool single=play.Selection.Count==1;
            if (ShowSupport(g))
            {
                r.height-=SupportHeight;
                Support(new Rect(r.x,r.yMax+4,r.width,SupportHeight-4),g);
            }
            Paint(r,ink);
            bool over=Hitbox(r,Action.ToggleUnit,"Show people, supplies and orders");
            Icon(Insignia(g.Role),r.x+10,r.center.y-11,22,UnitTint(g));
            string alert=single && g.Ready && !g.Pending && g.Wounded==0 ? StockAlert(g) : null;
            Text(single?g.Call:Phrase("{0} units",play.Selection.Count),r.x+42,r.y+15,17,white,Type.Heavy,max:r.width-192);
            Text(single?alert??Activity(g):"Group selected",r.x+42,r.y+34,14,alert!=null?amber:single && g.Wounded>0?accent:quiet,max:r.width-192);
            if (!single || Game.CanOrder(g))
                FieldLink(new Rect(r.xMax-142,r.y+6,62,38),"Hold",Action.Halt,"Hold   X");
            Block(r.xMax-80,r.y+10,1,30,steel);
            Text("Details",r.xMax-40,r.center.y,16,over?white:ice,Type.Heavy,Align.Center);
        }

        void ScoreSummary(float cx)
        {
            var rules=Game.Rules;
            var bar=new Rect(cx-159,12,318,34);
            Paint(bar,Hitbox(bar,Action.ToggleScore,"Show objective details")?raised:Fade(ink,.92f));
            if (rules.Towns)
            {
                Text("You",bar.x+9,bar.center.y,14,ice,Type.Heavy);
                Text("Rival",bar.xMax-9,bar.center.y,14,accent,Type.Heavy,Align.Right);
                Code(Number(Game.CompanyScore),cx-79,bar.center.y,ice,16,Align.Right);
                Text(Phrase("First to {0}",rules.TownTarget),cx,bar.center.y,16,paper,Type.Heavy,Align.Center);
                Code(Number(Game.RivalScore),cx+79,bar.center.y,accent,16);
            }
            else
            {
                bool timed=rules.Deadline>0;
                bool clock=timed || play.Prefs.Clock.Enabled;
                Text(Objective(rules,Game.Map.Layout),bar.x+12,bar.center.y,16,paper,Type.Heavy,max:bar.width-(clock?90:24));
                if (clock)
                {
                    int seconds=timed?(rules.Deadline-Game.Ticks+19)/20:Game.Ticks/20;
                    Code(TownTime(Mathf.Max(0,seconds)),bar.xMax-12,bar.center.y,timed && seconds<=60?accent:quiet,13,Align.Right);
                }
            }
        }

        // The battle at a glance: both sides' FOBs, and how far any of them is from
        // falling. Click a side to look at its main FOB.
        void Objective()
        {
            float cx = ResearchOpen ? (w-Side)*.5f : Mathf.Max(472,(w-Side)*.5f);
            if (ShortScore) { ScoreSummary(cx); return; }
            if (Game.Rules.Towns) { TownBoard(cx); return; }
            var r = new Rect(cx-200,12,400,54);
            PanelPlate(r,ink);
            if (CanFold) Hitbox(r,Action.ToggleScore,"Hide objective details");
            Block(r.x,r.y,r.width,2,Game.Winner!=0?amber:steel);
            int left=(Game.Rules.Deadline-Game.Ticks+19)/20;
            bool both=play.Prefs.Clock.Enabled && Game.Rules.Deadline>0;
            Text(Objective(Game.Rules,Game.Map.Layout),r.x+12,r.y+40,14,paper,Type.Heavy,max:both?244:309);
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
                ControlFace(cell,over);
                var tint = i==0?unitBlue:accent;
                Icon(10,cell.x+6,cell.y+4,16,tint);
                Text(i==0?"YOUR FOBS":"ENEMY FOBS",cell.x+28,cell.y+12,13,paper,Type.Heavy);
                int held = 0;
                float danger = 0;
                for (int j=0;j<f.Sites.Count;j++)
                {
                    var site=f.Sites[j];
                    if (site.Type!=Works.ForwardBase || (i==0 ? site.Lost : !play.View.ShowsRivalSite(j) || play.View.RivalSiteTaken(j))) continue;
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

        const int RadioPitch=28;
        Rect radioBox;
        int radioAnchor,radioFirst,radioRows;
        readonly List<(Dispatch item,int count)> reports=new();

        // The first page follows new arrivals. Keep an older page on the
        // same reports as the net continues to receive traffic.
        internal void PageRadio(int direction)
        {
            int first=radioFirst+direction*radioRows;
            if (first>=reports.Count) return;
            radioAnchor=first<=0 ? 0 : reports[first].item.Serial;
            SetVerticesDirty();
        }

        void MeasureRadio(float bottom)
        {
            CollectReports(Game.Headquarters.Log);
            radioFirst=0;
            if (radioAnchor!=0)
            {
                while (radioFirst<reports.Count && reports[radioFirst].item.Serial>radioAnchor) ++radioFirst;
                if (radioFirst==reports.Count) { radioFirst=0; radioAnchor=0; }
            }
            radioRows=Mathf.Clamp(Mathf.FloorToInt((bottom-TrafficTop-84)/RadioPitch),1,10);
            int drawn=Mathf.Clamp(reports.Count-radioFirst,1,radioRows);
            radioBox=new Rect(w-Side-528,TrafficTop,516,84+drawn*RadioPitch);
        }

        // Live and final logs group only identical observations. Keep the
        // newest serial clickable when a duplicate arrives in the same tick.
        void CollectReports(IReadOnlyList<Dispatch> log)
        {
            reports.Clear();
            for (int i=0;i<log.Count;)
            {
                var item=log[i++];
                int count=1;
                while (i<log.Count && log[i].At==item.At && log[i].Text==item.Text && log[i].Urgent==item.Urgent &&
                       log[i].Position==item.Position && log[i].ObservedAt==item.ObservedAt)
                {
                    ++i;
                    ++count;
                }
                reports.Add((item,count));
            }
        }

        internal string ReportAge(Dispatch item)
        {
            int seconds=Mathf.Max(0,Game.Ticks-item.ObservedAt)/20;
            return seconds==0 ? "Now" : seconds<60 ? Phrase("{0}s ago",seconds) : Phrase("{0}m ago",seconds/60);
        }

        void RadioRows(IReadOnlyList<Dispatch> log,float x,float y,float width,float pitch,int rows,bool live=false)
        {
            if (!live) CollectReports(log);
            if (log.Count==0) Text("No reports yet",x,y,15,quiet);
            for (int i=live?radioFirst:0;i<reports.Count && rows>0;++i,--rows)
            {
                var (item,count)=reports[i];
                var row=new Rect(x-5,y-pitch*.5f,width+10,pitch);
                bool locate=live && item.Position.HasValue;
                if (live)
                {
                    bool hot=locate && Hitbox(row,Action.VisitReport,null,item.Serial);
                    if (hot)
                    {
                        Paint(row,raised);
                        hint=Join(item.Text,"   /   ",ReportAge(item),"   /   Show reported location");
                    }
                    else if (i%2==0) Paint(row,Fade(slate,.45f));
                    if (item.Urgent) Block(row.x,y-8,3,16,amber);
                    if (locate) Text("Show",x+width-3,y,14,hot?white:ice,Type.Heavy,Align.Right);
                }
                float right=width-(locate ? 48 : 0);
                Code(live?ReportAge(item):Clock(item.At),x+3,y,quiet,12);
                Text(item.Text,x+76,y,16,item.Urgent?amber:paper,max:right-76-(count>1?38:0));
                if (count>1) Code(Phrase("x{0}",count),x+right,y,ice,12,Align.Right);
                y+=pitch;
            }
        }

        // Fresh radio traffic under the objective; the whole log on L.
        void Traffic()
        {
            var log = Game.Headquarters.Log;
            if (Dispatches)
            {
                var box=radioBox;
                PanelPlate(box,ink);
                Icon(26,box.x+13,box.y+10,21,amber);
                Text("Radio log",box.x+43,box.y+20,21,white,Type.Heavy);
                StationButton(new Rect(box.xMax-193,box.y+5,98,30),play.Muted?"Unmute all":"Mute all",Action.Sound,0,play.Muted?amber:quiet);
                StationButton(new Rect(box.xMax-90,box.y+5,80,30),"Close   L",Action.Traffic,0,paper);
                RadioRows(log,box.x+16,box.y+54,box.width-32,RadioPitch,radioRows,true);
                float bottom=box.yMax-36;
                bool alert=false;
                foreach (var row in reports)
                    if (row.item.Urgent && row.item.Position.HasValue) { alert=true; break; }
                if (alert) StationButton(new Rect(box.x+10,bottom,114,29),"Next alert   N",Action.NextAlert,0,amber,
                    "Visit the latest urgent report. Press N again for earlier alerts.");
                else Text("No alerts",box.x+16,bottom+14,14,quiet);
                if (play.CanReturn) StationButton(new Rect(box.x+130,bottom,128,29),"Return   Shift+N",Action.ReturnView,0,ice,
                    "Go back to your previous view and zoom");
                if (radioFirst>0) StationButton(new Rect(box.xMax-234,bottom,74,29),"Newer",Action.RadioPage,-1,paper);
                string range=reports.Count==0?"":Join(Number(radioFirst+1),"-",Pair(Mathf.Min(radioFirst+radioRows,reports.Count),reports.Count));
                Code(range,box.xMax-122,bottom+14,quiet,12,Align.Center);
                if (radioFirst+radioRows<reports.Count)
                    StationButton(new Rect(box.xMax-84,bottom,74,29),"Older",Action.RadioPage,1,paper);
                return;
            }
            float y = TrafficTop;
            // Whoever is talking on the net, word for word, while they talk.
            var net = play.Voices;
            if (net?.Caption!=null)
            {
                if (!ReferenceEquals(net.Caption,spokenText)) Wrap(net.Caption,ticker.width-38);
                bool two = spokenSecond!=null;
                float wide = Mathf.Max(Length(spokenFirst,15),two?Length(spokenSecond,15):0);
                float size = Mathf.Min(ticker.width,Mathf.Max(wide,Length(net.Speaker,10,Type.Mono)+40)+48);
                var r = new Rect(ticker.center.x-size*.5f,y,size,two?66:48);
                Hitbox(r,Action.Traffic,"Open radio log   L   /   Next alert   N");
                Paint(r,Fade(ink,.92f));
                Icon(27,r.x+8,r.y+6,16,net.Urgent?amber:ice);
                Code(Upper(net.Speaker),r.x+30,r.y+14,net.Urgent?amber:ice,10);
                Text(spokenFirst,r.x+30,r.y+32,15,paper,max:size-38);
                if (two) Text(spokenSecond,r.x+30,r.y+50,15,paper,max:size-38);
                return;
            }
            for (int i=0;i<Mathf.Min(2,log.Count);i++)
            {
                var item = log[i];
                if (item.At==0 || Game.Ticks-item.At>112 || companyHidden && !item.Urgent) continue;
                float k = Mathf.Clamp01((112-Game.Ticks+item.At)/20f);
                float size = Mathf.Min(ticker.width,Length(item.Text,15)+48);
                var r = new Rect(ticker.center.x-size*.5f,y,size,28);
                if (item.Position.HasValue && play.CanVisit)
                    Hitbox(r,Action.VisitReport,Join("Show reported location   /   ",ReportAge(item),"   /   Radio log   L"),item.Serial);
                else Hitbox(r,Action.Traffic,"Open radio log   L");
                Paint(r,Fade(ink,k*.92f));
                Icon(27,r.x+8,r.y+6,16,Fade(item.Urgent?amber:ice,k));
                Text(item.Text,r.x+30,r.y+14,15,Fade(paper,k),max:size-38);
                break;
            }
        }

        string spokenText, spokenFirst, spokenSecond;

        // A caption on one line, or two split at the space nearest the middle.
        void Wrap(string text,float width)
        {
            spokenText = spokenFirst = text;
            spokenSecond = null;
            if (Length(text,15)<=width) return;
            int best=-1;
            for (int i=0;i<text.Length;i++)
                if (text[i]==' ' && (best<0 || Mathf.Abs(i-text.Length/2)<Mathf.Abs(best-text.Length/2))) best=i;
            if (best<0) return;
            spokenFirst = text.Substring(0,best);
            spokenSecond = text.Substring(best+1);
        }
    }
}
