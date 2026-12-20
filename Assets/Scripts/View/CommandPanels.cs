using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        // One destination owns the drawer. Site inspections and placement
        // derive their title from the active tool instead of a second toggle.
        const int DockWidth=336, BarHeight=52, OrderTop=44, DrawerTop=92;
        Action page;
        Group detailGroup;
        internal Action OpenPanel => Clinic!=null ? Action.Care : Outpost!=null || WatchJob!=null ? Action.Outpost :
            Station!=null ? Action.Base : InspectedJob!=null ? Action.WorkSite :
            PlanningWatch ? Action.Build : page;
        public bool ExpandedMap => page==Action.Chart;
        public bool Dispatches => page==Action.Traffic;
        bool CanFold => !play.Modal && !ExpandedMap && !DetailsOpen &&
            (play.Mode!=Tool.Build || play.DiggingIn);
        bool companyHidden => Station!=null || OpenPanel is Action.Ground or Action.ToggleScore;
        float Side => companyHidden ? 0 : DockWidth;
        public int Tab;
        public bool Keys => !play.Minimal && play.Mode!=Tool.Build &&
            OpenPanel is Action.Build or Action.Recruit or Action.Support;
        internal bool UnitDetails => detailGroup!=null;
        internal void ToggleUnit() => detailGroup=detailGroup==null ? play.First : null;

        // The HUD outlives a match. A single old station can retain its entire supply network.
        internal void ClearBattle()
        {
            ResetSupply();
            stops.Clear();
            fleet.Clear();
            shuttles.Clear();
            offers.Clear();
            markCount=0;
            System.Array.Clear(supplyMarks,0,supplyMarks.Length);
            truckOrder=null;
            Station=Clinic=truckBase=dockedStation=DisplayedCare=DisplayedMuster=null;
            InspectedJob=null;
            busy.Clear();
            queued.Clear();
            supplyOrders=default;
            waitingOnStock.Clear();
            drawnPause=null;
            drawnUnit=detailGroup=rosterFocus=null;
            rosterStart=0;
            rosterUnits.Clear();
            ClearTracking();
        }

        internal void ResetPanels()
        {
            ResetControl();
            RadioRange=false;
            for (int tab=2;tab<tabs.Length;tab++)
                recruitCards[tab]=System.Array.FindAll(tabs[tab].cards,c=>Game.Own.Offers(Profile.Orders[c.Id]));
        }

        internal void ShowPanel(Action action)
        {
            page=action;
            SetVerticesDirty();
        }

        internal const int SupportTab=4;
        internal void ShowOrders(int tab)
        {
            Tab=tab;
            ShowPanel(tab<2 ? Action.Build : tab==SupportTab ? Action.Support : Action.Recruit);
        }

        Rect Drawer => new(w-DockWidth,DrawerTop,DockWidth,h-DrawerTop);
        internal bool OverDrawer(Vector2 pointer) => Drawer.Contains(ToHud(pointer));

        internal void SetCollapsed(bool fold)
        {
            Fold();
            if (!fold) ShowOrders(Tab);
        }

        internal void LeaveMap()
        {
            if (ExpandedMap) Fold();
        }

        readonly struct Choice
        {
            public readonly Action Command;
            public readonly int Id;
            public Choice(Works type) => (Command,Id)=(Action.Blueprint,(int)type);
            public Choice(Role role) => (Command,Id)=(Action.Buy,(int)role);
            public Choice(Profile model) => (Command,Id)=(Action.Buy,model.OrderId);
        }
        static readonly (string title,int icon,string help,Choice[] cards)[] tabs =
        {
            ("Base",Insignia(Role.Mole),"Base buildings   /   Z cycles construction",new Choice[] {
                new(Works.ForwardBase),new(Works.Outpost),new(Works.Bunkhouse),new(Works.Clinic),new(Works.Depot),new(Works.Relay) }),
            ("Defence",Insignia(Role.Guard),"Field defences   /   Z cycles construction",new Choice[] {
                new(Works.Trench),new(Works.Sandbags),new(Works.Wire),new(Works.TankTraps),new(Works.MGNest),new(Works.Bunker) }),
            ("Infantry",Insignia(Role.Line),"Infantry and support teams   /   R cycles orders",new Choice[] {
                new(Role.Line),new(Role.Medic),new(Role.Guard),
                new(Role.AntiArmor),new(Role.Mortar),new(Role.Sniper),
                new(Role.Drone),new(Role.Engineer),new(Role.Scout) }),
            ("Vehicles",Insignia(Role.Tank),"Ground vehicles   /   R cycles orders",new Choice[] {
                new(Role.Tank),new(Role.IFV),new(Role.AFV),new(Role.Warden),new(Role.Mole),
                new(Role.Badger),new(Role.Sokol),new(Role.Branik),new(Role.Katyusha) }),
            ("Support",Insignia(Role.Hauler),"Trucks, ambulances and Reaper Drone   /   Y",new Choice[] {
                new(Role.Hauler),new(Role.Ambulance),new(Profile.FieldBus) })
        };
        bool TurnsBuilding => play.Mode==Tool.Build && !play.Plan.Line;
        readonly Choice[][] recruitCards=new Choice[tabs.Length][];
        Choice[] Cards => Tab<2 ? tabs[Tab].cards : recruitCards[Tab];
        internal void ShowBlueprint(Works type)
        {
            for (int i=0;i<2;i++)
                foreach (var card in tabs[i].cards)
                    if (card.Id==(int)type) { Tab=i; return; }
        }

        static readonly string[] teamNames = { "ALPHA", "BRAVO" };
        internal Site Station,Clinic;
        internal Site Outpost => Station?.Type==Works.Outpost ? Station : null;
        internal Assignment InspectedJob;
        internal Assignment WatchJob => InspectedJob?.Type==Works.Outpost ? InspectedJob : null;
        internal bool DetailsOpen => Station!=null || InspectedJob!=null || Clinic!=null;
        bool PlanningWatch => play.Mode==Tool.Build && play.Construction==Works.Outpost;
        readonly Dictionary<Site,int> busy = new();
        readonly Dictionary<string,string> compactBaseNames = new();
        readonly List<List<int>> orders = new();
        readonly Dictionary<(Profile,bool),(Production first,int count,Production last)> queued = new();
        (Production first,int count,Production last) supplyOrders;
        Rect roster, quickRoster, card, ticker, objectiveBounds;
        const int RosterPitch=40, PageBar=30;
        int rosterStart, rosterRows;
        Group rosterFocus;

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
            // Role strip in Art/marks.py order.
            Role.Line=>80, Role.Engineer=>81, Role.Guard=>82, Role.Warden=>83, Role.Ambulance=>84,
            Role.AntiArmor=>86, Role.Tank=>87, Role.IFV=>88, Role.AFV=>89, Role.Sniper=>90, Role.Specialist=>91,
            _ when Profile.Indirect(role)=>92, Role.Drone=>93, Role.Medic=>94, Role.Mole=>95, Role.Hauler=>96, _=>(int)role
        };
        static int Insignia(Group group) => group.Stats==Profile.FieldBus ? Glyph(Works.Relay) : Insignia(group.Role);
        static int InfantryIndex(Role role) => role switch
        {
            Role.AntiArmor=>5, Role.Sniper=>6, Role.Specialist=>7, Role.Drone=>(int)Role.Scout, Role.Mortar=>8,
            _=>(int)Profile.Rig(role)
        };
        const int BatteryPortrait=44; // Art/hud.py BATTERIES follows the four mounted roles.
        static int Picture(Role role) => role switch
        {
            Role.Drone=>42, Role.Mortar=>40,
            _ when Profile.Battery(role)=>BatteryPortrait+(role-Role.Badger), _=>(int)Profile.Rig(role)
        };
        internal static int Picture(Profile unit) => unit.Human ? Bust(unit.Family) :
            unit==Profile.FieldBus ? 29 : Picture(unit.Family);
        static int Bust(Role role) => role==Role.Drone ? 43 : role==Role.Mortar ? 41 : 16+InfantryIndex(role);

        static (int picture,int icon) Art(Works type) => type switch
        {
            Works.Trench=>(24,41), Works.ForwardBase=>(25,10), Works.Clinic=>(26,2),
            Works.Depot=>(36,11), Works.Relay=>(37,27), Works.Bunkhouse=>(38,8),
            Works.Bunker=>(31,36), Works.Outpost=>(31,7), Works.MGNest=>(32,37), Works.Sandbags=>(33,38),
            Works.Wire=>(34,39), Works.TankTraps=>(35,40), _=>(27,3)
        };
        public static int Glyph(Works type) => Art(type).icon;

        Color32 UnitTint(Group g) => !g.Ready || g.Wounded>0 ? accent :
            g.Party>=0 || g.Pending || g.Contact || g.Damaged ? amber : g.ActiveOrder ? calm : friendlyMark;


        // Bind refunds to tickets and draw in site order so
        // promoting a waiting order doesn't swap the positions of two FOBs.
        internal int RefundFor(int id,bool fleet) =>
            queued.TryGetValue((Profile.Orders[id],fleet),out var entry) ? entry.last.Ticket : 0;
        internal int SupplyRefund => supplyOrders.last?.Ticket ?? 0;

        internal void ReadProduction()
        {
            var jobs=Game.Own.Queue;
            busy.Clear();
            queued.Clear();
            supplyOrders=default;
            for (int i=0;i<jobs.Count;i++)
            {
                var job=jobs[i];
                // A supply order belongs on the receiving FOB, even while queued at home.
                if (Station?.Type==Works.ForwardBase && job.Destination==Station)
                {
                    supplyOrders.first??=job;
                    ++supplyOrders.count;
                    supplyOrders.last=job;
                }
                if (Station!=null && job.Source!=Station) continue;
                if (!busy.TryGetValue(job.Source,out int lane))
                {
                    lane=busy.Count;
                    busy.Add(job.Source,lane);
                    if (lane==orders.Count) orders.Add(new());
                    orders[lane].Clear();
                }
                orders[lane].Add(i);
                // Cancelling automatic staffing also ends the site's request.
                // Only the matching queue ticket should do that, never a unit card.
                if (job.Destination!=null || job.Request!=null) continue;
                var key=(job.Stats,job.Fleet);
                queued.TryGetValue(key,out var entry);
                entry.first??=job;
                ++entry.count;
                entry.last=job;
                queued[key]=entry;
            }
        }

        string BaseLabel(Site source)
        {
            const string prefix="FOB ";
            if (!source.Name.StartsWith(prefix,System.StringComparison.Ordinal)) return source.Name;
            if (!compactBaseNames.TryGetValue(source.Name,out var name))
                Store(compactBaseNames,source.Name,name=source.Name.Substring(prefix.Length));
            return name;
        }

        internal readonly struct ProductionRow
        {
            public readonly Rect Row,Label,Cancel;
            public readonly bool Paired;
            public readonly int WaitingSlots;
            const int MinPitch=24, Button=20;

            // Recapture restores the same base. Keep its place unless building
            // replacements has left more historical sites than the panel fits.
            public static int Count(Rect area,Force force,out bool showLost)
            {
                int established=force.Built+1;
                showLost=(established+1)/2*MinPitch<=area.height;
                return showLost?established:force.Bases;
            }

            public ProductionRow(Rect area,int bases,int index)
            {
                // The drawer grows upward for the first three FOBs, then pairs rows.
                // Anchor to its fixed bottom so a new base never moves a refund.
                int rows=Mathf.Max(Mathf.FloorToInt(area.height/MinPitch),(bases+1)/2);
                int line=index%rows;
                Paired=line+rows<bases;
                float pitch=area.height/rows;
                float width=(area.width-2)/2;
                Row=new Rect(area.x+index/rows*(width+2),area.yMax-(line+1)*pitch+2,
                    Paired?width:area.width,pitch-2);
                float room=width-Button-2;
                WaitingSlots=Mathf.Clamp(Mathf.FloorToInt((room-50)/Button),0,Production.QueueLimit-1);
                Label=new Rect(Row.x,Row.y,room-Button*WaitingSlots,Row.height);
                Cancel=new Rect(Row.x+room,Row.y,Button+2,Row.height);
            }

            public Rect Waiting(int slot) => new(Label.xMax+Button*(slot-1),Row.y,Button,Row.height);
        }

        void ProductionRows(Rect area)
        {
            var jobs=Game.Own.Queue;
            Block(area.x,area.y-3,area.width,Hairline,fieldRule);
            int bases=ProductionRow.Count(area,Game.Own,out bool showLost);
            int index=0;
            for (int siteIndex=0;siteIndex<Game.Sites.Count;siteIndex++)
            {
                var source=Game.Sites[siteIndex];
                if (source.Type!=Works.ForwardBase || source.Lost && !showLost) continue;
                var layout=new ProductionRow(area,bases,index++);
                var row=layout.Row;
                var label=layout.Label;
                bool paired=layout.Paired;
                bool hot=Hitbox(label,Action.LocateBase,null,siteIndex);
                if (!paired) hot|=Hitbox(Rect.MinMaxRect(layout.Cancel.xMax,row.y,row.xMax,row.yMax),
                    Action.LocateBase,null,siteIndex);
                bool muster=!source.Lost && source==Game.Own.Depot;
                string name=BaseLabel(source);
                float bar=paired?4:2;
                float center=row.center.y-2;
                if (hot) Paint(row,fieldHover);
                if (paired) Block(row.xMax,row.y,Hairline,row.height,fieldRule);
                if (muster) Block(row.x,row.y,3,row.height,amber);
                if (source.Lost || !busy.TryGetValue(source,out int lane))
                {
                    if (hot) hint=Join(source.Name,source.Lost?" / Lost / Click to locate":
                        muster?" / New units deploy here / Click to locate":" / Idle / Click to locate");
                    Text(name,row.x+6,center,15,muster?amber:quiet,Type.Mono,max:label.width-9);
                    Text(source.Lost?"Lost":"Idle",row.xMax-7,center,14,source.Lost?accent:quiet,align:Align.Right);
                    continue;
                }
                var indices=orders[lane];
                int depth=indices.Count;
                var job=jobs[indices[0]];
                bool blocked=job.Left<=0;
                string clock=job.UnderAttack ? "Raid" : blocked ? BlockClock(job) : Phrase("{0}s",job.Seconds);
                if (hot)
                {
                    string status=job.UnderAttack ? "Drive enemies away to resume recruitment" :
                        blocked ? BlockReason(job) : "Click to locate";
                    if (paired && !blocked && !job.UnderAttack) status=Join(clock," left / ",status);
                    string route=JobRoute(job);
                    hint=Join(route," / ",job.Name,Join(Phrase(" / {0} ordered / ",depth),status));
                }
                float progress=blocked ? Mathf.Clamp01(job.RefundIn(Game.Ticks)/(float)Production.RefundSeconds) : job.Progress;
                if (paired) Block(row.x+2,row.yMax-bar,row.width-4,bar,steel);
                Block(row.x+2,row.yMax-bar,(row.width-4)*progress,bar,blocked?accent:calm);
                Text(name,row.x+6,center,15,paired && blocked?accent:muster?amber:paper,Type.Mono,
                    max:label.width-9);
                if (!paired)
                {
                    float left=layout.Cancel.xMax+6;
                    Text(job.Name,left,center,15,white,max:row.xMax-left-(blocked?62:40));
                    Text(clock,row.xMax-3,center,14,blocked?accent:amber,Type.Mono,Align.Right,max:blocked?56:34);
                }
                for (int slot=1;slot<depth && slot<=layout.WaitingSlots;slot++)
                {
                    // The count refunds just the newest ticket, like right-clicking a card.
                    bool stack=slot==layout.WaitingSlots && slot<depth-1;
                    var next=jobs[indices[stack?depth-1:slot]];
                    var waiting=layout.Waiting(slot);
                    bool hover=Hitbox(waiting,Action.CancelProduction,null,next.Ticket);
                    if (hover) hint=Join(stack?"Last in queue / ":null,RefundHint(next,true));
                    if (stack && !hover)
                        Text(Phrase("+{0}",depth-slot),waiting.center.x,center,14,amber,Type.Heavy,Align.Center,max:waiting.width);
                    else Icon(hover?15:OrderIcon(next),waiting.center.x-10,row.center.y-10,20,hover?accent:quiet);
                }
                var cancel=layout.Cancel;
                bool over=Hitbox(cancel,Action.CancelProduction,null,job.Ticket);
                if (over) hint=RefundHint(job,false);
                // Paired rows have no room for the active unit's name. Show its
                // role in the refund target, like the waiting tickets beside it.
                Icon(paired && !over?OrderIcon(job):15,cancel.center.x-10,row.center.y-10,20,
                    over?accent:paired?amber:paper);
            }
        }

        static int OrderIcon(Production job) => job.Fleet?11:job.Stats==Profile.FieldBus?Glyph(Works.Relay):Insignia(job.Role);

        string JobRoute(Production job)
        {
            if (job.Destination!=null) return Join(job.Source.Name," to ",job.Destination.Name);
            if (job.Request!=null)
                foreach (var site in Game.Sites)
                    if (site.Type==Works.Clinic && Game.Medbay(site).Order==job)
                        return Join(job.Source.Name," to ",site.Name);
            return job.Source.Name;
        }

        string BlockClock(Production job)
        {
            int left=job.RefundIn(Game.Ticks);
            if (left<0) return "BLOCKED";
            return Phrase(job.NeedsSlot ? "FULL {0}s" : "EXIT {0}s",left);
        }

        string BlockReason(Production job)
        {
            string reason=job.NeedsSlot ? "Build a bunkhouse for more unit slots" : "Move units away from the base exit";
            int left=job.RefundIn(Game.Ticks);
            return left<0 ? reason : Join(reason,Phrase(" / Refund in {0}s if still blocked",left));
        }

        string RefundAmount(Production job)
        {
            // Later upgrades drop one price tier, so the total credit equals the last price.
            if (job.Fleet && queued.TryGetValue((job.Stats,true),out var upgrades)) job=upgrades.last;
            return Join(Phrase("{0} supplies, ",job.Cost),PeopleCount(job.Staff));
        }

        string RefundHint(Production job,bool waiting)
        {
            var label=Join(waiting?"Cancel waiting ":"Cancel ",job.Name," at ",JobRoute(job));
            return Join(label," / Refund ",RefundAmount(job),job.Request!=null?" / Ends staffing request":null);
        }

        void NetworkLabel(int tier,float x,float y,Color32 tint)
        {
            for (int i=0;i<3;i++) Block(x+5*i,y+5-i*3,3,4+i*3,i<=tier?tint:steel);
            Text(Skirmish.RadioName(tier),x+20,y+1,14,tint,Type.Heavy,max:77);
        }

        Rect fieldControls;
        float ObjectiveCenter => w*.5f;

        // Reconcile site changes before computing drawer width, label reservations
        // and hit targets. All three must describe the same panel this frame.
        void RefreshPanel()
        {
            if (page==Action.ToggleRoster && !play.Prefs.Roster.Enabled) page=Action.Ground;
            if (InspectedJob!=null && !Game.WorksInProgress.Contains(InspectedJob))
            {
                // Follow an open outpost plan into service as construction completes.
                if (WatchJob!=null)
                    foreach (var site in Game.Sites)
                        if (!site.Lost && site.Type==Works.Outpost && site.Position==WatchJob.Start) Station=site;
                InspectedJob=null;
            }
            if (Station!=null && !StationAvailable) Station=null;
            if (Clinic!=null && (Clinic.Lost || Clinic.Host?.Collapsed==true)) Clinic=null;
        }

        static readonly Color32 fieldTint=new(17,29,31,254);
        static readonly Color32 fieldHover=new(49,71,72,255);
        static readonly Color32 fieldRule=new(63,82,81,255);
        static readonly Color32 commandBand=new(29,47,49,255);
        float Hairline => 1/Scale;

        void TopPlate(Rect r,bool hot=false)
        {
            Paint(r,hot?fieldHover:fieldTint);
            Block(r.x,r.y,r.width,Hairline,fieldRule);
        }

        void CommandState(Rect cell,bool hot,bool active)
        {
            if (hot) Paint(Grow(cell,-2),fieldHover);
            if (active) Block(cell.x+6,cell.yMax-3,cell.width-12,2,amber);
        }

        void CommandIcon(Rect cell,int icon,Action action,string help,bool active=false,string value=null)
        {
            bool hot=Hitbox(cell,action,help);
            CommandState(cell,hot,active);
            float x=cell.center.x-(value==null ? 0 : (Length(value,15,Type.Mono)+5)*.5f);
            Icon(icon,x-10,cell.center.y-10,20,active?amber:hot?white:paper);
            if (value!=null) Text(value,x+15,cell.center.y,15,white,Type.Mono,max:cell.xMax-x-18);
        }

        void FieldBar()
        {
            float x=w-DockWidth;
            Hitbox(roster,Action.Block);
            var clock=new Rect(8,8,DockWidth-8,BarHeight-8);
            TopPlate(clock);
            Block(clock.x+48,clock.y+10,Hairline,clock.height-20,fieldRule);
            Block(clock.xMax-48,clock.y+10,Hairline,clock.height-20,fieldRule);
            Playback(new Rect(clock.x,clock.y,clock.width-48,clock.height));
            CommandIcon(new Rect(clock.xMax-48,clock.y,48,clock.height),31,Action.Menu,
                play.Lan.Active?"Local menu   Esc":"Pause menu   Esc");
            QuickRoster(quickRoster);
            if (page==Action.ToggleScore) Objective();
            else ScoreSummary(ObjectiveCenter);

            // All five destinations stay put, including while the order grid is closed.
            var dock=new Rect(x,8,DockWidth-6,DrawerTop-8);
            TopPlate(dock);
            Hitbox(dock,Action.Block);
            ResourcesBar(x);
            Block(x,OrderTop-Hairline,dock.width,Hairline,fieldRule);
            float width=dock.width/tabs.Length;
            for (int i=0;i<tabs.Length;i++)
                OrderTab(new Rect(x+i*width,OrderTop,width,DrawerTop-OrderTop),i);
            if (companyHidden && chart.width==0 && !Dispatches && FieldLayer!=MapLayer.Field)
            {
                var pin=new Rect(x+1,DrawerTop,DockWidth-1,36);
                StationButton(pin,FieldLayer==MapLayer.Supply?"Remove supply overlay":"Unpin control",
                    Action.PinLayer,0,ice);
            }
        }

        void OrderTab(Rect cell,int index)
        {
            var tab=tabs[index];
            bool open=Keys && Tab==index;
            var air=Game.Own.Air;
            bool flight=index==SupportTab && air.Active;
            bool ready=flight && air.OnStation(Game.Ticks);
            string help=ready ? "Reaper Drone on station   /   Y opens the view" :
                flight ? "Reaper Drone en route" : TurnsBuilding && index is 2 or 3 ? "R turns the building" : tab.help;
            var tint=TabFace(cell,Action.Tab,index,open,open ? "Close   Esc" : help);
            if (ready && !open) tint=focusGold;
            float x=cell.center.x;
            if (flight)
                Text(FlightTime(ready?air.Remaining(Game.Ticks):air.UntilReady(Game.Ticks)),x,cell.y+15,
                    17,tint,Type.Mono,Align.Center);
            else Icon(tab.icon,x-12,cell.y+3,24,tint);
            Text(tab.title,x,cell.yMax-11,15,tint,Type.Mono,Align.Center,max:cell.width-4);
        }

        void ResourcesBar(float left)
        {
            var f=Game.Own;
            int used=f.Count+f.Reserved,slots=f.Slots;
            bool full=used>=slots;
            const int height=OrderTop-8;
            bool Stock(int start,int size,int icon,string value,Color32 tint,Action action,int id=0)
            {
                var r=new Rect(left+start,8,size,height);
                if (play.Mode!=Tool.Select && action is not (Action.ToggleRoster or Action.LocateBase)) action=Action.Block;
                bool hot=Hitbox(r,action,id:id);
                CommandState(r,hot && action!=Action.Block,action==Action.ToggleRoster && OpenPanel==action);
                if (start>0) Block(r.x,r.y+10,Hairline,r.height-20,fieldRule);
                float x=r.center.x-(20+Mathf.Min(size-26,Length(value,16,Type.Mono)))*.5f;
                Icon(icon,x,r.center.y-8,16,icon==11?focusGold:ice);
                Text(value,x+20,r.center.y,16,tint,Type.Mono,max:size-26);
                return hot;
            }
            if (Stock(0,66,11,Number((int)Game.Supplies),white,Action.MapLayer,(int)MapLayer.Supply))
                hint=Phrase("Supply map   /   Next load +{0} supplies",f.NextSupplies);
            if (Stock(66,50,12,Number(Game.Personnel),white,Action.Recruit))
                hint=Join(Phrase("Infantry   /   Next load +{0}",f.NextRecruits),Phrase("   /   Supplies only at {0} in reserve",DeliverySchedule.Reserve));
            bool units=play.Prefs.Roster.Enabled;
            if (Stock(116,70,units?0:10,Pair(used,slots),full?alertText:white,units?Action.ToggleRoster:Action.LocateBase))
                hint=Join(units?"Units   /   ":"Find base   /   ",Phrase("{0} in the field",f.Count),Phrase("   /   {0} in training",f.Reserved),
                    full ? Phrase("   /   Bunkhouse +{0} slots",f.SiteSlots(Works.Bunkhouse)) : Phrase("   /   {0} killed",Game.OwnDesk.Fatalities));
            if (OpenPanel!=Action.ToggleRoster)
            {
                Block(left+124,OrderTop-4,54,2,steel);
                Block(left+124,OrderTop-4,54*Mathf.Clamp01((float)used/Mathf.Max(1,slots)),2,full?accent:ice);
            }
            var (hold,clock)=DeliveryTiming;
            if (Stock(186,72,9,clock,hold==null?white:alertText,Action.Delivery))
            {
                string load=hold ?? Join("Next load · ",OrderCost(f.NextSupplies,f.NextRecruits),
                    Phrase(" / Then every {0}s",Game.Inbound.Interval));
                hint=Join("Delivery   /   ",load,Game.Sites[0].Lost ? null : "   /   Click for convoy orders at HQ");
            }
            Block(left+258,12,Hairline,height-8,fieldRule);
            CommandIcon(new Rect(left+258,8,36,height),28,Action.Chart,"Map   M   /   District, control and supply",ExpandedMap);
            CommandIcon(new Rect(left+294,8,36,height),27,Action.Traffic,"Radio   L   /   Next alert   N   /   Return   Shift+N",Dispatches);
        }

        string PauseHint => !play.Lan.Active ? (play.Paused ? "Resume   Space" : "Pause   Space") :
            play.Paused && play.Lan.Hosting ? "Space resumes for everyone" :
            play.Lan.VotingOnPause ? (play.Lan.MyVote==0 ? "Space votes yes" : "Vote recorded") :
            play.Lan.VoteId!=0 ? "Finish the speed vote first" :
            play.Paused ? "Space starts a vote to resume" : "Space starts a vote to pause";

        string SpeedLabel(int step) => step==0 ? "0.5x" : Phrase("{0}x",step);

        string SpeedHint(int step)
        {
            string rate=SpeedLabel(step);
            if (play.Lan.Guest)
            {
                if (step==play.SpeedStep) return Join("Current speed   ",rate);
                if (play.Lan.VoteId==0) return Join("Call a vote for ",rate,play.Paused ? " on resume" : "");
                if (play.Lan.VotingOnPause || (int)play.Lan.ProposedRate!=step) return "Finish the current vote first";
                return play.Lan.MyVote==0 ? Join("Vote yes for ",rate) : "Vote recorded";
            }
            return Join(play.Paused ? "Set resume speed to " : "Play at ",rate);
        }

        void Playback(Rect bar)
        {
            bool paused=play.Paused;
            CommandIcon(new Rect(bar.x,bar.y,48,bar.height),paused?13:14,Action.Pause,PauseHint,paused);
            var track=new Rect(bar.x+48,bar.y,bar.width-48,bar.height);
            float pitch=track.width/(FieldGame.MaxSpeed+1);
            for (int step=0;step<=FieldGame.MaxSpeed;step++)
            {
                var cell=new Rect(track.x+step*pitch,track.y,pitch,track.height);
                string rate=SpeedLabel(step);
                bool active=step==play.SpeedStep;
                bool over=Hitbox(cell,Action.Speed,null,FieldGame.SpeedChoice(step));
                if (over)
                    hint=Join(SpeedHint(step),play.Lan.Guest ? "   /   [ ] propose speed" : "   /   [ ] change speed",
                        Phrase(play.Lan.Guest ? "   /   Period proposes 1x or {0}x" : "   /   Period toggles 1x and {0}x",play.Prefs.Fast.Value));
                CommandState(cell,over,active);
                Text(rate,cell.center.x,cell.center.y,15,active?focusGold:over?white:quiet,
                    Type.Mono,Align.Center,max:pitch-3);
            }
        }

        void DrawerHeading(Rect r,string title)
        {
            Block(r.x,r.y+10,3,r.height-20,amber);
            Text(title,r.x+12,r.center.y,20,white,Type.Mono,max:r.width-112);
            if (!ExpandedMap) ToolIcon(new Rect(r.xMax-44,r.y,44,r.height),15,Action.Back,"Return to the field   Esc");
        }

        void Sidebar()
        {
            var panel=Drawer;
            float x=panel.x;
            if (OpenPanel==Action.FieldOrders)
            {
                chart=FieldInset;
                InsetControls();
                FieldDrawer(Rect.MinMaxRect(InsetFrame.x,InsetFrame.yMax+6,InsetFrame.xMax,panel.yMax-8));
                return;
            }
            if (!PlanningWatch && OpenPanel is Action.Build or Action.Recruit or Action.Support)
            {
                OrderDrawer(panel);
                return;
            }
            Shade(new Rect(x-10,panel.y,10,panel.height),Fade(ink,0),shadow);
            PanelPlate(panel,fieldTint);
            var body=new Rect(x+12,panel.y+6,DockWidth-24,panel.height-16);
            if (Dispatches) { ReportHistory(body); return; }
            if (ExpandedMap && layer!=MapLayer.Field)
            {
                LayerPanel(body);
                return;
            }
            if (page==Action.ToggleRoster)
            {
                DrawerHeading(new Rect(body.x,body.y,body.width,46),"Units");
                Roster();
                return;
            }
            if (ExpandedMap)
            {
                DrawerHeading(new Rect(body.x,body.y,body.width,46),"District map");
                body.yMin+=48;
                DistrictMap(body);
                return;
            }

            if (PlanningWatch)
            {
                PostOrders(body);
                return;
            }
            float wide=Mathf.Clamp(160+(h-676)*.24f,160,196);
            float depth=wide*.8f;
            bool care=Clinic!=null;
            var links=new Rect(body.x,care ? body.yMax-36 : body.y+depth+4,body.width,36);
            if (care) body.yMax=links.y-6;
            if (!care || body.height>=560)
            {
                DrawerMap(body,care?body.yMax-depth:body.y,wide);
                if (care) body.yMax=chart.y-10;
                else body.yMin=links.yMax+6;
            }
            TextLink(new Rect(links.x,links.y,96,links.height),"Rival   O",Action.Enemy,play.NextRival,paper,RivalBaseHint);
            for (int i=1;i<layers.Length;i++)
            {
                var button=new Rect(links.x+100+(i-1)*108,links.y,104,links.height);
                if (FieldLayer==(MapLayer)i)
                    TextLink(button,Join("Unpin ",layers[i]),Action.PinLayer,0,amber);
                else TextLink(button,layers[i],Action.MapLayer,i,paper,i==1?
                    "Show reported control and contested ground":"Inspect stores and assign supply trucks");
            }
            if (care) MedbayOrders(body);
            else if (OpenPanel==Action.WorkSite) WorkOrders(body,InspectedJob);
            else PostOrders(body);
        }

        // The map stays under the same pointer when switching between the field and orders.
        void InsetControls()
        {
            var rail=InsetFrame;
            PanelPlate(rail,fieldTint);
            rail.xMax=chart.x;
            var depot=Game.Own.Depot;
            var baseHint=Join(depot.Name,"  /  ",StockReport(depot),Join("  /  ",Skirmish.RadioName(Game.NetworkTier)));
            MapKey(0,30,Action.LocateBase,Game.Sites.IndexOf(depot),baseHint,ice);
            MapKey(1,18,Action.Enemy,play.NextRival,RivalBaseHint,accent);
            MapKey(2,20,Action.MapLayer,(int)MapLayer.Control,"Control   /   Show contested ground",paper);
            MapKey(3,11,Action.MapLayer,(int)MapLayer.Supply,"Supply   /   Inspect stores and send trucks",paper);

            void MapKey(int index,int icon,Action action,int id,string help,Color32 tint)
            {
                float pitch=rail.height/4;
                var r=new Rect(rail.x,rail.y+index*pitch,rail.width,pitch);
                bool pinned=action==Action.MapLayer && (int)FieldLayer==id;
                bool hot=pinned ? Hitbox(r,Action.PinLayer,Join("Unpin ",layers[id])) : Hitbox(r,action,help,id);
                if (index>0) Block(r.x+10,r.y,r.width-20,Hairline,fieldRule);
                CommandState(r,hot,pinned);
                Icon(icon,r.center.x-10,r.center.y-10,20,pinned||hot?amber:tint);
            }
        }

        void OrderDrawer(Rect panel)
        {
            chart=FieldInset;
            InsetControls();
            ReadProduction();
            var body=Rect.MinMaxRect(InsetFrame.x,InsetFrame.yMax+6,InsetFrame.xMax,panel.yMax-8);
            // Make space before the first purchase so clicking again queues the same unit.
            int lanes=Mathf.Clamp(Game.Own.Built+1,1,3);
            float queueHeight=lanes*26;
            body.yMax-=queueHeight+12;
            var grid=new OrderGrid(body,Cards.Length,Tab==SupportTab);
            bool queue=Game.Own.Queue.Count>0 || lanes>1 || Game.Sites[0].Lost;
            ShowCards(grid,Game.Count+Game.Own.Reserved>=Game.Slots);
            if (queue)
            {
                // Keep refund targets stationary when the next tab has fewer cards.
                var rows=new Rect(body.x+4,body.yMax+9,body.width-8,queueHeight);
                PanelPlate(Grow(rows,4),fieldTint);
                ProductionRows(rows);
            }
        }

        void DrawerMap(Rect body,float top,float width)
        {
            chart=new Rect(body.x,top,width,width*.8f);
            BaseReport(new Rect(chart.xMax+8,chart.y,body.xMax-chart.xMax-8,chart.height));
        }

        Color32 TabFace(Rect cell,Action action,int id,bool selected,string help)
        {
            bool hot=Hitbox(cell,action,help,id);
            if (selected || hot) Paint(cell,selected?focusGold:fieldHover);
            return selected ? ink : hot ? white : paper;
        }

        void PanelTab(Rect r,string label,Action action,int id,bool selected,string help=null,int icon=-1)
        {
            var tint=TabFace(r,action,id,selected,help);
            float x=r.center.x,width=r.width-7;
            if (icon>=0 && Length(label,16,Type.Mono)+22<=width)
            {
                Icon(icon,x-(Length(label,16,Type.Mono)+22)*.5f,r.center.y-9,18,tint);
                x+=11;
                width-=22;
            }
            Text(label,x,r.center.y,16,tint,Type.Mono,Align.Center,max:width);
        }

        (string hold,string clock) DeliveryTiming => Game.Sites[0].Lost ? ("Main FOB lost","OFFLINE") :
            Game.Inbound.Blocked ? ("Convoy blocked","BLOCKED") : (null,Minutes(Game.Inbound.Remaining));

        void BaseReport(Rect r)
        {
            var depot=Game.Own.Depot;
            var (hold,time)=DeliveryTiming;
            var head=new Rect(r.x,r.y,r.width,r.height*.57f);
            if (Hitbox(head,Action.LocateBase,null,Game.Sites.IndexOf(depot)))
            {
                Paint(head,raised);
                hint=Join(Join(depot.Name," / ",StockReport(depot)),Phrase(" / {0} queued",Game.Own.QueueDepth(depot)),
                    depot==Game.Sites[0]?Join(" / ",hold??Phrase("Delivery in {0}s",Game.Inbound.Remaining)):null);
            }
            Text(depot.Name,r.x+8,head.y+15,17,white,Type.Heavy,max:r.width-16);
            NetworkLabel(Game.NetworkTier,r.x+8,head.center.y,ice);
            int stores=Game.ReportedStores(depot);
            Code(stores<0?"-- AMMO":Phrase("{0} AMMO",stores),r.x+8,head.yMax-14,quiet,11);
            if (Game.OwnDesk.Fatalities>0)
                Code(Phrase("{0} KIA",Game.OwnDesk.Fatalities),r.xMax-6,head.yMax-14,accent,10,Align.Right);
            var inbound=Game.Inbound;
            var clock=new Rect(r.x,head.yMax+3,r.width,r.yMax-head.yMax-3);
            string fleetSize=Join("Convoy ",Pair(inbound.Fleet,DeliverySchedule.FleetLimit));
            if (Hitbox(clock,Action.Delivery))
            {
                Paint(clock,raised);
                hint=hold!=null ? Join(hold," / Delivery clock stopped") :
                    Join(fleetSize,Phrase(" / Next delivery in {0}s",inbound.Remaining),
                        Phrase(" / Then every {0}s / ",inbound.Interval),
                        Game.FleetError() ?? "Choose Upgrade convoy at HQ for faster deliveries");
            }
            string leg=hold!=null || !inbound.Visible ? fleetSize :
                inbound.State==Freight.Unloading ? "Unloading" : inbound.State==Freight.Homebound ? "Returning" : "Inbound";
            Text(leg,r.x+8,clock.center.y-10,15,quiet,max:r.width-16);
            Code(time,r.x+8,clock.center.y+9,hold!=null?accent:white,17);
            Block(r.x,r.yMax-3,r.width,3,steel);
            Block(r.x,r.yMax-3,r.width*inbound.CycleProgress,3,hold!=null?quiet:ice);
        }

        void DistrictMap(Rect area)
        {
            if (chart.Contains(mouse) || ZoomedDistrict)
            {
                var point=InspectionPoint;
                Code(GridName(point),area.x+4,area.y+16,focusGold,17);
                Text(Join("Elevation ",Metres(Game.Map.Natural(point))),area.x+48,area.y+16,16,paper);
                if (play.First is Group unit && OnMap(unit))
                    Text(Join("Range ",Metres(Vector2.Distance(unit.Position,point))),area.xMax-4,area.y+16,16,ice,align:Align.Right);
            }
            else Text(Objective(Game.Rules,Game.Map.Layout),area.x+4,area.y+16,17,paper,Type.Heavy,max:area.width-8);
            var home=new Rect(area.x,area.y+40,area.width*.5f-2,40);
            StationButton(home,"Your base   Home",Action.LocateBase,0,ice);
            StationButton(new Rect(home.xMax+4,home.y,home.width,home.height),"Rival base   O",Action.Enemy,play.NextRival,paper,RivalBaseHint);
            RadioSwitch(new Rect(area.x,home.yMax+5,area.width,32));
            float y=home.yMax+48;
            bool support=play.First!=null && ShowSupport(play.First);
            if (play.Prefs.Roster.Enabled && rosterUnits.Count>0 && !play.PickingPoint)
            {
                float remaining=area.yMax-y-Game.Towns.Count*35-(play.First==null ? 0 : support ? 152 : 44);
                int rows=Mathf.Min((rosterUnits.Count+UnitColumns-1)/UnitColumns,(int)(remaining-10)/UnitHeight);
                if (rows>0)
                {
                    QuickRoster(new Rect(area.center.x-UnitColumns*UnitWidth*.5f,y,UnitColumns*UnitWidth,rows*UnitHeight));
                    y+=rows*UnitHeight+10;
                }
            }
            if (play.First is Group g)
            {
                Text(play.Selection.Count==1?g.Call:Phrase("{0} units selected",play.Selection.Count),
                    area.x+4,y+18,18,white,Type.Heavy,max:area.width-104);
                StationButton(new Rect(area.xMax-90,y,90,36),"Focus   F",Action.Frame,0,paper);
                y+=44;
                if (support)
                {
                    var slot=new Rect(area.x,y,area.width,100);
                    Paint(slot,glassInset);
                    SupportLegend(slot,g);
                    y=slot.yMax+8;
                }
            }
            if (Game.Towns.Count>0) MapTowns(area,y,area.yMax,Action.Town);
            DistrictLocator(area,y+Game.Towns.Count*48,area.yMax);
        }

        internal readonly struct OrderGrid
        {
            public const int Columns=3;
            readonly Rect area;
            readonly float pitch;
            readonly int count;
            public readonly Rect Flight;

            public OrderGrid(Rect area,int count,bool flight)
            {
                int rows=(count+Columns-1)/Columns;
                float height=flight ? Mathf.Clamp(area.height*.25f,64,100) : 0;
                pitch=Mathf.Min((area.height-(flight?height+4:0))/rows,104);
                this.area=area;
                this.count=count;
                float end=area.y+rows*pitch;
                Flight=flight ? new Rect(area.x,end+4,area.width,height) : default;
            }

            public Rect Slot(int index)
            {
                int row=index/Columns;
                float width=area.width/Mathf.Min(count,Columns);
                float x=area.x+index%Columns*width;
                // One remaining unit gets the full row, like the Reaper in Support.
                float right=index==count-1 ? area.xMax : x+width;
                return Rect.MinMaxRect(x,area.y+row*pitch,right,Mathf.Min(area.yMax,area.y+(row+1)*pitch));
            }
        }

        internal Site DisplayedMuster { get; private set; }

        void ShowCards(OrderGrid grid,bool full)
        {
            DisplayedMuster=Game.Own.Depot;
            bool plans=Cards[0].Command==Action.Blueprint;
            if (grid.Flight.height>0)
            {
                TopPlate(grid.Flight);
                SupportOrders(grid.Flight);
            }
            // Share scans across cards, never across HUD updates (even when paused).
            if (plans)
            {
                System.Array.Clear(buildCounts,0,buildCounts.Length);
                foreach (var job in Game.WorksInProgress) ++buildCounts[(int)job.Type];
            }
            for (int i=0;i<Cards.Length;i++)
            {
                var c=grid.Slot(i);
                var choice=Cards[i];
                bool over=Hitbox(c,choice.Command,null,choice.Id);
                if (plans) BuildCard(c,(Works)choice.Id,i,over);
                else RecruitCard(c,Profile.Orders[choice.Id],i,full,over);
            }
        }

        readonly int[] buildCounts=new int[Blueprint.Catalog.Length];

        // Ask the simulation for the wording only when its inputs change.
        // A lost or replaced excavator can change availability without a price change.
        readonly ((int supplies,int people,bool needsExcavator)? key,OrderCheck result,OrderCheck? conversion)[] buildChecks=
            new ((int,int,bool)?,OrderCheck,OrderCheck?)[Blueprint.Catalog.Length];
        readonly ((int supplies,int people,bool full,Site source,int depth,int fleet,bool ordered,bool paused)? key,OrderCheck result)[] recruitChecks=
            new ((int,int,bool,Site,int,int,bool,bool)?,OrderCheck)[Profile.Orders.Length+2];

        internal (OrderCheck result,OrderCheck? conversion) BuildQuote(Blueprint plan)
        {
            var type=plan.Type;
            if (type==Works.Trench) return (Game.CheckBuild(Game.Own,type,Game.CanSap(play.Sappers)),null);
            ref var check=ref buildChecks[(int)type];
            var key=((int)Game.Supplies,Game.Personnel,Game.ReplacesExcavator(Game.Own,Role.Mole,dispatch:true));
            if (check.key!=key || type==Works.ForwardBase && Game.Supplies>=plan.Cost && Game.Personnel>=plan.Staff)
                check=(key,Game.CheckBuild(Game.Own,type),plan.CanRefit ? OrderCheck.Cost(Game.Own,plan.ConversionCost,plan.ConversionStaff) : null);
            return (check.result,check.conversion);
        }

        string ConversionPrice(Blueprint plan) => plan.Type==Works.Bunker ?
            Phrase("Upgrade an MG nest · {0} supplies",plan.ConversionCost) : Phrase("Click a house to convert · {0} supplies, 1 person",plan.ConversionCost);

        void BuildCard(Rect c,Works type,int index,bool over)
        {
            var plan=Blueprint.Of(type);
            var (result,conversion)=BuildQuote(plan);
            bool convertOnly=result.Shortage && conversion is { Success:true };
            bool blocked=!result.Success && !convertOnly;
            if (over && play.Prefs.Hints.Enabled)
            {
                string description=plan.Description;
                int slots=Game.Own.SiteSlots(type);
                string detail=plan.Line ? "Drag a line" : Phrase("~{0}s on site",Game.DirectBuildSeconds(type));
                if (slots>0) detail=Join(detail,Phrase(slots==1?" · +{0} slot":" · +{0} slots",slots));
                string action=plan.Line ? "Choose, then drag on the field" :
                    type==Works.Outpost ? "Click ground to build. Staffing is optional." :
                    plan.NeedsBase ? "Place inside a base ring" : "Place near your units";
                string extra=null;
                if (type is Works.Depot or Works.Outpost)
                    description=Join(Phrase("{0} stores. ",plan.StockGoal),description);
                if (conversion is OrderCheck fit)
                {
                    extra=type==Works.Bunker || fit.Success && !blocked ? ConversionPrice(plan) :
                        Join("Convert house · ",OrderCost(plan.ConversionCost,1),fit.Success?null:" · ",fit.Error);
                    if (convertOnly) action=Join("New build · ",result.Error);
                }
                if (Game.Own.Faction==Faction.Union && type is Works.Outpost or Works.ForwardBase or Works.Depot)
                {
                    string bonus=Join(Phrase("Stocked, uncontested · +{0}% work",Game.Own.WorkshopPercent),
                        Phrase(" within {0} m except trenches",Game.Own.ResupplyReach));
                    if (extra==null) extra=bonus;
                    else description=Join(description," ",bonus);
                }
                if (type==Works.ForwardBase && Game.Own.NetworkTier<2)
                    action=Game.Own.NetworkTier==0 ? "All squads share sightings beyond 20 m" : "Faster orders and reports";
                if (blocked) action=plan.CanRefit ? Join("Preview only · ",result.Error," to build") : result.Error;
                OrderHelp(plan.Name,detail,description,action,extra,blocked || convertOnly);
            }
            string cost=plan.Cost==0?"Free":plan.Line?Phrase("{0}/m",plan.Cost):Number(plan.Cost);
            bool active=buildCounts[(int)type]>0 || play.Mode==Tool.Build && play.Construction==type;
            bool upgrade=type==Works.Bunker && play.Conversion?.Model=="MGNest";
            Card(c,OrderArt(Art(type).picture),upgrade?"Upgrade":plan.Name,upgrade?Number(plan.ConversionCost):cost,
                plan.Staff,upgrade ? conversion.Value.Missing : result.Missing,over,active,index,blocked,ring:type==Works.Outpost);
        }

        internal string UnitDescription(Profile unit)
        {
            if (unit.Family==Role.Sniper) return Join(PairRoles(unit),". ",unit.Description);
            if (Game.Own.FreeTowns && unit.Family==Role.Guard) return "Two town guards and three volunteers.";
            if (Game.Own.FreeTowns && unit.Family==Role.AntiArmor) return "One launcher, one town guard and one volunteer.";
            if (unit.Family==Role.Hauler && Game.Own.Faction==Faction.Frontier)
                return Phrase("Park off road with stores and no delivery job for aid and radio within {0} m.",Game.Own.TruckReach);
            return unit.Description;
        }

        string ConvoyHint()
        {
            var inbound=Game.Inbound;
            return Join(Phrase("Speeds up main base deliveries from every {0}s",inbound.Interval),
                Phrase(" to every {0}s. The next arrival stays on schedule.",inbound.UpgradedInterval));
        }

        // Training can ask before the drawer is drawn, or from the guide with it closed.
        internal (OrderCheck result,Site source,int depth,int price,int staff,bool complete) RecruitQuote(
            Profile unit,bool? full=null,bool fleet=false,bool ordered=false,Site supplyTo=null)
        {
            var role=unit.Family;
            var f=Game.Own;
            var source=f.ProductionSite(out int depth,fleet,supplyTo);
            int price=fleet?Game.FleetPrice:unit.Cost;
            int planned=fleet?f.PlannedFleet:0;
            var key=((int)Game.Supplies,Game.Personnel,full ?? f.Count+f.Reserved>=f.Slots,
                source,depth,planned,ordered,supplyTo?.Priority==Urgency.Paused);
            ref var check=ref recruitChecks[supplyTo!=null?Profile.Orders.Length+1:fleet?Profile.Orders.Length:unit.OrderId];
            if (check.key!=key) check=(key,Game.CheckRecruit(f,role,fleet,supplyTo,out _));
            bool complete=fleet && planned>=DeliverySchedule.FleetLimit;
            return (check.result,source,depth,price,complete?0:fleet?Production.ConvoyStaff:unit.Personnel,complete);
        }

        void RecruitCard(Rect c,Profile unit,int index,bool full,bool over)
        {
            var role=unit.Family;
            var f=Game.Own;
            string name=f.UnitName(unit);
            queued.TryGetValue((unit,false),out var entry);
            var last=entry.last;
            bool replacement=full && Game.ReplacesExcavator(f,role);
            if (replacement) full=false;
            var (check,source,depth,price,staff,_)=RecruitQuote(unit,full);
            bool blocked=!check.Success;
            if (over && play.Prefs.Hints.Enabled)
            {
                string schedule=Join(Phrase("{0}s prep",Skirmish.Duration(role)),source==null?null:" at ",source?.Name);
                string description=UnitDescription(unit);
                if (Profile.Battery(role)) description=Join(description," ",MissionReach(unit));
                if (unit.Seats>0) description=Join(Phrase("{0} passenger seats. ",unit.Seats),description);
                string action=check.Error ?? (depth>0 ? Phrase("Click to queue · #{0}",depth+1) : "Click to order");
                string extra=last!=null ? Join("Right-click to cancel last order at ",BaseLabel(last.Source)," · ",RefundAmount(last)) :
                    replacement ? "One replacement allowed at capacity" : "Uses 1 unit slot";
                if (last==null && !replacement && !Profile.Indirect(role) && role!=Role.Drone && unit.DirectRange>0)
                    extra=Join(extra," · Range ",Metres(unit.DirectRange));
                OrderHelp(name,schedule,description,action,extra,blocked);
            }
            // The card quotes the next click. Existing work keeps its own clock,
            // price and refund ticket in the base row, even after a muster change.
            var art=unit.Human ? TeamArt(role) : OrderArt(Picture(unit));
            Card(c,art,role==Role.Engineer?"Engineers":name,Number(price),staff,check.Missing,over,last!=null,index,blocked);
            // These two cards share the infantry silhouette.
            if (role is Role.Engineer or Role.Scout)
                Icon(Insignia(role),c.xMax-23,c.y+5,18,blocked?quiet:focusGold);
        }

        WrappedLine orderDescription;
        void OrderHelp(string name,string detail,string description,string action,string extra,bool blocked)
        {
            // A shared reading position keeps long descriptions off the order targets.
            float top=Mathf.Max(DrawerTop+12,Mathf.Max(TrafficTop,ticker.yMax+4));
            const float width=388;
            var (helpFirst,helpSecond)=orderDescription.Fit(this,description,width);
            float divider=helpSecond==null ? 62 : 81;
            var box=new Rect(w-DockWidth-width-44,top,width+32,divider+(extra==null?34:54));
            TopPlate(box);
            float left=box.x+16,right=box.xMax-16;
            Text(name,left,box.y+19,19,white,Type.Heavy,max:202);
            Text(detail,right,box.y+19,15,quiet,align:Align.Right,max:width-210);
            Text(helpFirst,left,box.y+43,15,paper,max:width);
            Text(helpSecond,left,box.y+62,15,paper,max:width);
            Block(left,top+divider,width,Hairline,fieldRule);
            Text(action,left,top+divider+16,16,blocked?accent:focusGold,Type.Mono,max:width);
            Text(extra,left,top+divider+36,14,quiet,max:width);
        }

        void Card(Rect c,Rect picture,string name,string cost,int staff,MissingResource missing,
            bool over,bool active,int index,bool blocked,bool ring=false)
        {
            TopPlate(c,over);
            if (index%OrderGrid.Columns!=0) Block(c.x,c.y+6,Hairline,c.height-12,fieldRule);
            if (active || over) Block(c.x+5,c.y,c.width-10,2,amber);
            // The unit and price must be identifiable before hovering, even with shared portraits.
            bool wide=c.width>200;
            var art=wide ? new Rect(c.x+24,c.y+6,90,c.height-12) :
                new Rect(c.x+12,c.y+5,c.width-24,c.height-44);
            float prior=opacity;
            if (blocked) opacity*=.62f;
            if (ring) RingPortrait(art.center,Mathf.Min(art.width,art.height*1.25f));
            else OrderPortrait(picture,art);
            opacity=prior;
            if (wide)
            {
                if (Keys) Code(Number(index+1),c.x+10,c.y+12,focusGold,14,Align.Center);
                float left=art.xMax+14;
                Text(name,left,c.center.y-10,17,blocked?quiet:white,Type.Heavy,max:c.xMax-left-6);
                OrderPrice(left,c.center.y+10,cost,staff,missing,left+78);
                return;
            }
            if (Keys && index<9) Code(Number(index+1),c.x+11,c.y+13,over||active?focusGold:ice,14,Align.Center);
            Text(name,c.center.x,c.yMax-30,16,over||active?focusGold:blocked?quiet:white,
                Type.Mono,Align.Center,max:c.width-8);
            OrderPrice(c.x+10,c.yMax-12,cost,staff,missing,c.xMax-10);
        }

        Rect TeamArt(Role role)
        {
            int cell=9*(Game.Own.Faction==Faction.China ? 0 : (int)Game.Own.Faction)+InfantryIndex(role);
            return new Rect(1032+cell%6*168,layout.iconTop+4+cell/6*104,160,96);
        }

        Rect OrderArt(int picture)
        {
            // The atlas is square. Only discard transparent margins shared by
            // every faction variant, keeping the cutout at its original aspect.
            var src=PortraitSource(picture);
            int margin=picture switch
            {
                6 or 11 or 34=>52,
                31 or 36=>48,
                5 or 26=>44,
                7 or 32=>40,
                12 or 38=>34,
                24 or 45 or 46=>28,
                8 or 29=>24,
                25 or 35 or 44 or 47=>20,
                33=>16,
                _=>0
            };
            src.y+=margin;
            src.height-=2*margin;
            return src;
        }

        void OrderPortrait(Rect src,Rect box)
        {
            float scale=Mathf.Min(box.width/src.width,box.height/src.height);
            var image=new Rect(Vector2.zero,src.size*scale);
            image.center=box.center+new Vector2(0,3);
            Paint(image,shadow,src);
            image.center=box.center;
            Paint(image,Color.white,src);
        }

        void OrderPrice(float x,float y,string cost,int staff,MissingResource missing,float right=0)
        {
            const int size=15, gap=2;
            bool low=missing==MissingResource.Supplies;
            if (cost!="Free" && cost!="Max")
            {
                Icon(11,x,y-size*.5f,size,low?accent:focusGold);
                x+=size+gap;
            }
            Text(cost,x,y,size,low?alertText:paper,Type.Mono);
            if (staff==0) return;
            low=missing==MissingResource.Personnel;
            Icon(12,right-Length(Number(staff),size,Type.Mono)-gap-size,y-size*.5f,size,low?accent:ice);
            Text(Number(staff),right,y,size,low?alertText:paper,Type.Mono,Align.Right);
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
            Block(center.x,center.y-size*.34f,size*.2f,size*.1f,friendlyMark);
        }

        // Where the panels will be this frame, before anything is drawn.
        readonly List<Group> rosterUnits=new();
        // Keep the follow caption below the town progress bars and above incoming messages.
        float FollowSpace => play.Following ? 32 : 0;
        float TrafficTop => objectiveBounds.yMax+VoteSpace+FollowSpace;
        bool PersonCard => play.SelectedPerson>=0 && play.Selection.Count==1 && play.First.Stats.Human;
        bool ShortCard => !PersonCard && detailGroup==null;
        const float MemberHeight=46;
        bool ShowMembers => (ShortCard || PersonCard) && play.Selection.Count==1 &&
            play.First.Stats.Human && play.First.Reports.Length>0;
        const int RosterTop=DrawerTop+54;
        void Measure()
        {
            rosterUnits.Clear();
            foreach (var g in Units) if (g.Party<0 && !g.Archived(Game.Ticks)) rosterUnits.Add(g);
            int count = rosterUnits.Count;
            var first = play.First;
            if (page==Action.FieldOrders && !play.CanFieldOrder) Fold();
            if (first!=detailGroup) detailGroup=null;
            roster=new Rect(0,0,w,BarHeight);
            fieldControls=new Rect(w-DockWidth,BarHeight,DockWidth,
                companyHidden?DrawerTop-BarHeight+(!Dispatches && FieldLayer!=MapLayer.Field?36:0):h-BarHeight);
            card = default;
            fireOrder=null;
            DisplayedCare=null;
            if (Station!=null) MeasureStation();
            else if (first!=null && play.Mode!=Tool.Build) MeasureSelection(first);
            dockedStation=Station;
            int rows=Mathf.Max(1,Mathf.FloorToInt((h-RosterTop-12-PageBar)/RosterPitch));
            if (first!=null && (first!=rosterFocus || rows!=rosterRows))
            {
                int index=rosterUnits.IndexOf(first);
                if (index>=0) rosterStart=index;
            }
            rosterFocus=first;
            rosterRows=rows;
            rosterStart=Mathf.Clamp(rosterStart,0,Mathf.Max(0,count-1))/rows*rows;
            float objectiveHeight=page==Action.ToggleScore ? Game.Rules.Towns?148:112+ExtraObjectiveRow : HeaderBottom;
            objectiveBounds=new Rect(ObjectiveCenter-ScoreWidth*.5f,0,ScoreWidth,objectiveHeight);
            quickRoster=default;
            if (play.Prefs.Roster.Enabled && count>0 && play.Mode==Tool.Select && play.House==null &&
                !UnitDetails && OpenPanel is (Action.Ground or Action.Recruit or Action.Build or Action.Support or Action.FieldOrders) &&
                !play.Training.Active && !play.Training.Finished)
            {
                // Leave one report visible even when the roster overflows.
                float bottom=card.width>0 ? card.y : h-48;
                int available=Mathf.FloorToInt((bottom-BarHeight-10-52)/UnitHeight);
                int lines=Mathf.Min(Mathf.Min(available,2),(count+UnitColumns-1)/UnitColumns);
                if (lines>0) quickRoster=new Rect(8,BarHeight+6,Mathf.Min(count,UnitColumns)*UnitWidth,lines*UnitHeight);
            }
            MeasureMessages();
        }

        void ToolIcon(Rect rect,int icon,Action action,string help)
        {
            bool hot=Hitbox(rect,action,help);
            if (hot) Paint(Grow(rect,-2),fieldHover);
            Icon(icon,rect.center.x-9,rect.center.y-9,18,hot?amber:paper);
        }

        static int StockLimit(Group g) => g.ReportedSupply.capacity;

        const string TankPolicy="Auto picks Punch for vehicles and Blast for people. When one runs out, it uses the other.";

        static bool ReportsAmmo(Group g) => g!=null && g.Ready && !g.Pending && g.ReportedAt>=0 &&
            g.Reports is { Length:>0 } && g.Reports[0].At>=0 &&
            (g.Role==Role.AntiArmor || !g.Stats.Human && g.Stats.PersonalStores>0);

        string AmmoReadout(Group g)
        {
            if (!ReportsAmmo(g)) return null;
            ref readonly var lead=ref g.Reports[0];
            if (g.Role==Role.AntiArmor && (lead.Recovered || lead.Condition is Condition.Dead or Condition.Unable))
                return "Launcher unavailable";
            if (g.Role==Role.Tank)
                return Join("Punch ",Number(lead.Ammo-lead.BlastAmmo),"   Blast ",Number(lead.BlastAmmo));
            return Join(g.Role==Role.AntiArmor?"Launcher ":"Rounds ",Pair(lead.Ammo,g.Stats.Member(0).PersonalStores));
        }

        static string AmmoAlert(int stock,int capacity) => capacity>0 && stock==0 ? "Out of ammo" :
            Group.LowSupply(stock,capacity) ? "Low ammo" : null;

        static string StockAlert(Group g)
        {
            if (!g.Ready || g.Pending || g.ReportedAt<0) return null;
            if (ReportsAmmo(g))
            {
                var rounds=g.ReportedAmmo;
                if (AmmoAlert(rounds.stock,rounds.capacity) is string alert) return alert;
            }
            var (stock,capacity)=g.ReportedSupply;
            if (capacity==0 || stock<0) return null;
            if (stock==0) return g.Stats.Human?"Out of ammo":"Empty";
            return Group.LowSupply(stock,capacity)?"Low stock":null;
        }

        // Only the first nine roster numbers are keys. Z and R temporarily
        // assign those keys to the sidebar instead.
        bool UnitKey(Group g) => !Keys && g.Number is { Length:1 };

        void UnitBadge(Group g,Rect badge,bool active)
        {
            bool key=UnitKey(g);
            if (key) Border(badge,active?amber:fieldRule,Hairline);
            Code(g.Number,badge.center.x,badge.center.y,active?focusGold:key?white:quiet,14,Align.Center);
        }

        // A call like "Tank 01" still needs the model name on a Frontier card.
        string RoleLabel(Group g)
        {
            string name=g.Stats.NameFor(Game.Own.Faction);
            return g.Call.StartsWith(name,System.StringComparison.Ordinal) &&
                (g.Call.Length==name.Length || g.Call[name.Length]==' ') ? null : name;
        }

        const int UnitColumns=6, UnitWidth=54, UnitHeight=36;

        bool RosterHit(Rect row,Group g)
        {
            if (!Hitbox(row,Action.Group,null,g.Id)) return false;
            hint=g.Riding!=null ? Join(g.Call,"  /  Click to select ",g.Riding.Call) :
                Join(OrderInfo(g),UnitKey(g) ? Join("  /  Press ",g.Number," to select") : "",
                "  /  Click again to locate");
            if (VeteranLeader(g)) hint=Join(hint,VeteranRadio);
            return true;
        }

        void QuickRoster(Rect strip)
        {
            int capacity=UnitColumns*((int)strip.height/UnitHeight);
            for (int i=0;i<capacity && i<rosterUnits.Count;i++)
            {
                var cell=new Rect(strip.x+i%UnitColumns*UnitWidth,strip.y+i/UnitColumns*UnitHeight,UnitWidth,UnitHeight);
                // Match the ink behind the field counters and end each strip after its last unit.
                if (i%UnitColumns==0)
                {
                    float width=Mathf.Min(UnitColumns,rosterUnits.Count-i)*UnitWidth;
                    Block(cell.x,cell.y,width,cell.height,fieldTint);
                    Block(cell.x,cell.y,width,Hairline,fieldRule);
                }
                else Block(cell.x,cell.y+7,Hairline,cell.height-14,fieldRule);
                if (i==capacity-1 && rosterUnits.Count>capacity)
                {
                    if (Hitbox(cell,Action.ToggleRoster,"All units")) Paint(Grow(cell,-2),fieldHover);
                    Code(Phrase("+{0}",rosterUnits.Count-i),cell.center.x,cell.center.y,ice,14,Align.Center);
                    break;
                }
                var g=rosterUnits[i];
                bool picked=play.Selection.Contains(g);
                bool hot=RosterHit(cell,g);
                var badge=new Rect(cell.x+18,cell.y+4,CounterWidth,CounterHeight);
                if (hot) Paint(Grow(cell,-2),fieldHover);
                if (picked) Block(cell.x+4,cell.yMax-3,cell.width-8,2,amber);
                Code(g.Number,cell.x+10,cell.center.y,picked?focusGold:UnitKey(g)?white:quiet,13,Align.Center);
                Counter(g,badge,picked,hot);
            }
        }

        // The roster shares the order drawer. Selection stays in the field,
        // so selecting a specialist never steals rows or moves the page buttons.
        void Roster()
        {
            float x=w-DockWidth+12, y=RosterTop;
            const float width=DockWidth-24;
            if (rosterUnits.Count==0)
            {
                Text("No units in the field",x+4,y+20,18,paper,Type.Heavy);
                StationButton(new Rect(x+4,y+44,width-8,42),"Open Infantry   [R]",Action.Tab,2,ice,
                    "See available squads, supplies and personnel costs.");
                return;
            }
            if (rosterUnits.Count>rosterRows)
            {
                var bar=new Rect(x,h-12-PageBar,width,PageBar-3);
                Hitbox(bar,Action.Block);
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
            }
            for (int i=rosterStart;i<rosterUnits.Count && i<rosterStart+rosterRows;i++)
            {
                var g=rosterUnits[i];
                bool active = play.Selection.Contains(g);
                var row = new Rect(x,y,width,RosterPitch);
                bool over=RosterHit(row,g);
                var tint = UnitTint(g);
                if (active || over) Paint(row,fieldHover);
                if (active) Block(row.x,row.y,3,row.height,amber);
                Block(row.x,row.y,row.width,Hairline,fieldRule);
                UnitBadge(g,new Rect(row.x+9,row.center.y-11,22,22),active);
                Icon(Insignia(g),row.x+38,row.center.y-12,24,tint);
                float space=row.width-76;
                float nameWidth=space;
                if (g.Stats.Seats>0 && g.Ready)
                {
                    string seats=Game.Evacuating(g) ? "Evacuees aboard" :
                        SeatLabel(Game.SeatsUsed(g),g.Stats.Seats,Game.SeatsReserved(g));
                    Text(seats,row.xMax-7,row.y+11,13,ice,align:Align.Right);
                    nameWidth-=Length(seats,13)+8;
                }
                Text(g.Call,row.x+69,row.y+11,16,active?focusGold:white,Type.Mono,max:nameWidth);
                TaskSummary(g,row.x+69,row.y+28,space,14);
                y+=RosterPitch;
            }
        }

        // Age since observation, including transit time. Receipt does not
        // make an old roll call current again.
        int ReportAge(int at) => Mathf.Max(0,(Game.Ticks-at)/20);
        string ReportLabel(int at) => at<0 ? "NO REPORT" :
            ReportAge(at)==0 ? "REPORT <1s" : Phrase("REPORT {0}s AGO",ReportAge(at));

        static bool OrderProblem(Group g) => !g.Pending && g.Ready && !g.Safe && g.Issued>0 && g.Feedback!=null &&
            g.Reply is OrderReply.Refused or OrderReply.Unreachable or OrderReply.Short or OrderReply.HeldUp;

        // The selected unit's task as the player reads it everywhere: an order
        // still on the radio, or one the unit could not carry out, needs attention.
        // The reply note is dropped rather than shrinking the line where it does not fit.
        internal string TaskLine(Group g,float width,out bool waiting,float size=15)
        {
            if (g.Riding!=null || g.Boarding!=null)
            {
                waiting=g.Pending;
                return Activity(g);
            }
            waiting=true;
            if (g.Pending)
            {
                string task=Activity(g);
                string line=Join(task,"  /  Awaiting reply");
                return Length(line,size)<=width ? line : task;
            }
            if (OrderProblem(g))
                return g.Reply==OrderReply.HeldUp && g.Trench.posted>0 ? Activity(g) : g.Feedback;
            waiting=false;
            return Activity(g);
        }

        // Compact cards share one line for the reply, supply warning and task.
        // The expanded card has its own supply readout.
        void TaskSummary(Group g,float x,float y,float width,float size,Align align=Align.Left,string rounds=null)
        {
            string task=TaskLine(g,width,out bool waiting,size);
            bool passenger=g.Riding!=null || g.Boarding!=null;
            string alert=waiting || passenger || g.Wounded>0 ? null : StockAlert(g);
            var tint=OrderProblem(g) ? accent : waiting || alert!=null ? focusGold : g.ActiveOrder || g.Wounded>0 || g.Damaged ? UnitTint(g) : quiet;
            Text(waiting || passenger ? task : alert??rounds??task,x,y,size,tint,align:align,max:width);
        }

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
            string title=RoleLabel(g) is string name ? Join(g.Call,"  /  ",name) : g.Call;
            if (Profile.Indirect(g.Role)) title=Join(title,"  /  ",MissionReach(g.Stats));
            else if (g.Role==Role.Drone) title=Join(title,"  /  ",DroneReach);
            else if (g.Role==Role.Sniper && SpecialistStatus(g)==null)
                title=Join(title,"  /  ",Metres(Game.Sections(Game.Viewer)[g.Id].People[0].Range));
            return Join(title,"  /  ",state,Join("  /  ",age));
        }

        string PersonName(in PersonReport p) => Join(p.Grade," ",p.Name);

        // A replacement takes the job of the slot, even when another member leads.
        internal string MemberJob(Profile member)
        {
            bool free=Game.Own.FreeTowns;
            return member.Family switch
            {
                Role.Line => free ? "Volunteer" : "Rifleman",
                Role.Scout => free ? "Ranger" : "Scout",
                Role.Engineer => "Engineer",
                Role.Medic => free ? "Rescue medic" : "Medic",
                Role.Guard => free ? "Town guard" : "Gunner",
                Role.Sniper => "Marksman",
                Role.Specialist => "Specialist",
                Role.Drone => free ? "Surveyor" : "Drone operator",
                Role.Mortar => "Mortar crew", Role.AntiArmor => "Launcher",
                _ => member.NameFor(Game.Own.Faction)
            };
        }

        string PairRoles(Profile unit) => Join(MemberJob(unit.Member(0))," + ",MemberJob(unit.Member(1)));

        internal static string Status(in PersonReport p,bool showReady=true) => p.Condition==Condition.Dead ? p.Recovered?"Returned":"KIA" :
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
                Duty.Returning when p.Condition!=Condition.Injured => "Returning",
                Duty.Moving or Duty.Returning => p.Stance==Stance.Prone ? "Crawling" : p.Running ? "Running" :
                    p.Stance==Stance.Crouch ? "Low move" : p.Condition==Condition.Injured ? "Limping" : "Moving",
                Duty.Recovering => "Recovery",
                _ => p.Condition==Condition.Injured ? "Hurt" : p.Condition==Condition.Exhausted ? "Winded" :
                    p.InTrench ? p.Vigil switch { Vigil.Watching=>"On watch", Vigil.Alert=>"Alert", Vigil.Resting=>"Resting", _=>"In trench" } : p.Stance==Stance.Prone ? "Prone" : p.Stance==Stance.Crouch ? "Crouched" : p.Sheltered ? "In cover" : showReady ? "Ready" : null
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
                FieldLoad.NoVest=>Game.Own.FreeTowns ? "No jacket" : "No vest", _=>"Full kit"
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

        const float OrderHeight=38;
        bool squadControls;
        (bool hold,bool suppress,Sighting? target)? fireOrder;
        bool mixedFire;
        int orderableUnits, awaitingReplies;
        int seats,passengers,inboundSeats;
        int? stanceChoice; // Auto is -1, a mixed selection has no highlighted choice.
        // A marked target or mixed selection needs its own status line.
        bool FireRow => fireOrder is { } order &&
            (!squadControls || mixedFire || order.target.HasValue || order.suppress);

        void MeasureSelection(Group first)
        {
            if (PersonCard)
            {
                // Anchor the same member strip to the bottom. The portrait
                // replaces the whole command deck, including support orders.
                card=new Rect(0,h-198-MemberHeight,630,198+MemberHeight);
                return;
            }
            bool summary=ShortCard;
            orderableUnits=awaitingReplies=0;
            seats=passengers=inboundSeats=0;
            squadControls=false;
            mixedFire=false;
            foreach (var unit in play.Selection)
            {
                if (!Game.CanOrder(unit)) continue;
                ++orderableUnits;
                if (unit.Stats.Seats>0 && !Game.Evacuating(unit))
                {
                    seats+=unit.Stats.Seats;
                    passengers+=Game.SeatsUsed(unit);
                    inboundSeats+=Game.SeatsReserved(unit);
                }
                if (unit.Pending) ++awaitingReplies;
                // A single battery has its pause control beside the mission.
                if (!mixedFire && (play.Selection.Count==1 ? Game.CanDirectFire(unit) : Game.CanControlFire(unit)))
                {
                    var team=Game.Sections(Game.Viewer)[unit.Id];
                    if (fireOrder is { } firstOrder)
                        mixedFire=firstOrder.hold!=team.HoldFire || firstOrder.suppress!=team.SuppressionOrdered ||
                            firstOrder.target?.Key!=team.ForcedTarget?.Key;
                    else fireOrder=(team.HoldFire,team.SuppressionOrdered,team.ForcedTarget);
                }
                if (!unit.Stats.Human) continue;
                if (!squadControls || stanceChoice.HasValue)
                {
                    int choice=Game.Posture(unit) is Stance stance ? (int)stance : -1;
                    if (!squadControls) stanceChoice=choice;
                    else if (stanceChoice!=choice) stanceChoice=null;
                }
                squadControls=true;
            }

            bool support=ShowSupport(first);
            float fullWidth=Mathf.Min(610,w-Side-36)+20;
            float width,height;
            if (summary)
            {
                width=fullWidth;
                height=68+(play.Selection.Count==1?RadioHeight:0);
            }
            else
            {
                bool singleSquad=play.Selection.Count==1 && first.Stats.Human;
                width=fullWidth;
                height=18+(play.Selection.Count>6 ? 166 : singleSquad ? 160 : 138);
            }
            if (squadControls) height+=OrderHeight;
            if (QuickOrders) height+=QuickHeight;
            if (ShowMembers) height+=MemberHeight;
            if (support) height+=SupportHeight;
            if (seats>0) height+=OrderHeight;
            if (FireRow) height+=OrderHeight;
            card=new Rect(0,h-height,width,height);
        }

        void Selection()
        {
            if (card.width==0) return;
            var g = play.First;
            var r = new Rect(12,card.y+6,card.width-20,card.height-18);
            Hitbox(r,Action.Block);
            TopPlate(r);
            if (ShowMembers)
            {
                r.height-=MemberHeight;
                Members(new Rect(r.x,r.yMax,r.width,MemberHeight),g);
            }
            if (PersonCard)
            {
                Soldier(r,g,play.SelectedPerson);
                return;
            }
            // Grow upwards so the original card and support controls stay put.
            if (seats>0)
            {
                PassengerOrders(new Rect(r.x,r.y,r.width,OrderHeight));
                r.yMin+=OrderHeight;
            }
            if (FireRow && fireOrder is { } order)
            {
                FireOrders(new Rect(r.x,r.y,r.width,OrderHeight),order.hold,order.suppress,order.target);
                r.yMin+=OrderHeight;
            }
            if (squadControls)
            {
                var row=new Rect(r.x,r.y,r.width,OrderHeight);
                SquadOrders(row);
                r.yMin+=OrderHeight;
            }
            if (QuickOrders)
            {
                SquadActions(new Rect(r.x,r.y,r.width,QuickHeight),g);
                r.yMin+=QuickHeight;
            }
            if (ShortCard) { SelectionSummary(r,g); return; }
            Block(r.x,r.y,r.width,Hairline,fieldRule);
            if (ShowSupport(g))
            {
                r.height-=SupportHeight;
                Support(new Rect(r.x+8,r.yMax,r.width-16,SupportHeight-6),g);
            }
            var key=new Rect(r.xMax-85,r.y+4,77,32);
            TextLink(key,"Close",Action.ToggleUnit,0,quiet,"Hide unit details");
            if (play.Selection.Count>1) Several(r,key);
            else Unit(r,g,key);
        }

        string SeatLabel(int used,int capacity,int inbound) =>
            Join("Seats ",Pair(used,capacity),inbound>0 ? Phrase("  ·  {0} boarding",inbound) : null);

        string BoardHint(Group vehicle)
        {
            if (Game.Evacuating(vehicle)) return Join(vehicle.Call,"  /  Return the evacuees to FOB Alder first.");
            if (vehicle.Stats.Seats==0) return Join(vehicle.Call,"  /  Crew only. Right-click to move here.");
            var (fit,total,error)=play.BoardSquads(vehicle,issue:false);
            string action=fit==0 ? error : fit==total ? "Right-click to board" :
                Join("Right-click to board ",Pair(fit,total)," squads");
            return Join(action,"  /  ",vehicle.Call,
                Join("  /  ",SeatLabel(Game.SeatsUsed(vehicle),vehicle.Stats.Seats,Game.SeatsReserved(vehicle))));
        }

        void PassengerOrders(Rect row)
        {
            Block(row.x,row.yMax-Hairline,row.width,Hairline,fieldRule);
            var label=SeatLabel(passengers,seats,inboundSeats);
            Text(label,row.x+12,row.center.y,15,ice,Type.Heavy);
            row.xMin+=Length(label,15,Type.Heavy)+26;
            if (passengers>0)
            {
                var button=new Rect(row.xMax-144,row.y,144,row.height);
                Paint(button,slate);
                OrderLink(button,"Unload",Action.Unload,"Stop and unload all passengers   Shift+U",false);
                row.xMax=button.x-8;
            }
            string detail=null;
            if (passengers+inboundSeats>0 && play.Selection.Count==1)
            {
                foreach (var squad in Units)
                {
                    bool aboard=squad.Riding==play.First;
                    if (!aboard && squad.Boarding!=play.First) continue;
                    detail=Join(detail,detail==null?null:"  /  ",aboard?"Aboard ":"Boarding ",squad.Call);
                }
            }
            if (detail!=null)
            {
                Hitbox(row,Action.Block,detail);
                Text(detail,row.x,row.center.y,14,paper,max:row.width);
            }
        }

        void FireOrders(Rect row,bool hold,bool suppress,Sighting? target)
        {
            bool picking=play.Mode==Tool.ForceTarget;
            bool shared=!mixedFire && !picking;
            Block(row.x,row.yMax-Hairline,row.width,Hairline,fieldRule);
            var key=FireControls(row,hold,shared && !hold && target.HasValue);
            string state=picking ? "Pick an enemy" : mixedFire ? "Mixed orders" : hold ? null :
                suppress ? "Suppressing" : "Automatic";
            if (shared && target is Sighting seen)
            {
                string reason=seen.At<Game.Ticks ? "Last seen" : play.Selection.Count==1 ?
                    FireStatus(play.First,seen.Key,seen.Stats,seen.Position) : "Target set";
                string detail=Join(ContactName(seen),"  /  ",reason);
                state=Length(detail,14,Type.Heavy)<=row.xMax-key.xMax-16 ? detail : reason;
                if (Hitbox(new Rect(key.xMax,row.y,row.xMax-key.xMax,row.height),Action.Block,detail)) hint=detail;
            }
            Text(state,key.xMax+10,row.center.y,14,picking || mixedFire ? amber : ice,Type.Heavy,max:row.xMax-key.xMax-16);
        }

        Rect FireControls(Rect row,bool hold,bool marked)
        {
            var aim=new Rect(row.x,row.y,play.CanAim() ? 44 : 0,row.height);
            if (aim.width>0)
                CommandIcon(aim,18,Action.ForceTarget,"Force target   P   /   Click a visible enemy",marked || play.Mode==Tool.ForceTarget);
            var key=new Rect(aim.xMax,row.y,88,row.height);
            if (!hold || mixedFire)
                OrderLink(key,"Hold fire",Action.HoldFire,"Hold fire without stopping movement   /",false);
            if (hold || mixedFire || marked || fireOrder?.suppress==true)
            {
                if (!hold || mixedFire) key.x+=key.width;
                OrderLink(key,hold && !mixedFire ? "Holding fire" : "Fire at will",Action.FireAtWill,
                    "Fire at will   /   Resume automatic fire and clear the target   Shift+P",hold && !mixedFire);
            }
            return key;
        }

        void OrderLink(Rect r,string label,Action action,string tip,bool active)
        {
            CommandState(r,Hitbox(r,action,tip),active);
            Text(label,r.center.x,r.center.y,15,active?focusGold:white,Type.Mono,Align.Center,max:r.width-8);
        }

        void SquadOrders(Rect row)
        {
            if (!FireRow && fireOrder is { } order)
                row.xMin=FireControls(row,order.hold,false).xMax+4;
            var key=new Rect(row.x,row.y,46,row.height);
            Block(key.x,key.y+8,Hairline,key.height-16,fieldRule);
            bool sap=play.SelectedSappers!=null;
            CommandIcon(key,Glyph(Works.Trench),Action.DigIn,sap ? "Extend   /   Drag from the trench to dig by hand" :
                "Dig in   /   Click for a short trench or drag to draw one",play.DiggingIn);
            key.x+=key.width;
            CommandIcon(key,4,Action.OccupyTrench,"Occupy   /   Click a trench to take cover",play.Mode==Tool.Occupy);
            key.x+=key.width;
            if (Game.SuppressionOrdered(play.Selection) is bool active)
                CommandIcon(key,Insignia(Role.Guard),Action.Suppress,active ? "Return to automatic suppression" :
                    "Suppress   /   Fire more often at reduced accuracy",active);
            key.x+=key.width;
            CommandIcon(key,1,Action.Regroup,"Regroup selected squads   C");
            key.x+=key.width;
            CommandIcon(key,24,Action.LocateStray,"Locate the farthest member   J");
            row.xMin=key.xMax+4;
            Block(row.x,row.y+8,Hairline,row.height-16,fieldRule);
            var choice=new Rect(row.x,row.y,row.width/4,row.height);
            void Option(string label,int id,string tip)
            {
                bool hot=Hitbox(choice,Action.Posture,tip,id);
                bool selected=stanceChoice==id;
                CommandState(choice,hot,selected);
                Text(label,choice.center.x,choice.center.y,15,selected?focusGold:hot?white:quiet,
                    Type.Mono,Align.Center,max:choice.width-6);
                choice.x+=choice.width;
            }
            Option("Auto",-1,"Let each person choose their stance");
            Option("Stand",(int)Stance.Stand,"Stay upright when free to move");
            Option("Crouch",(int)Stance.Crouch,"Stay crouched and move slowly");
            Option("Prone",(int)Stance.Prone,"Lie down and crawl where space allows");
        }

        const float SupportHeight=48;
        bool ShowSupport(Group g) => play.Selection.Count==1 && play.SelectedPerson<0 &&
            Game.CanOrder(g) && (Profile.Indirect(g.Role) || g.Role is Role.Drone or Role.Sniper or Role.AntiArmor);

        string EntryLine(EntryReport entry) => entry.Progress==0 ? entry.Status :
            Join(entry.Status,Phrase(" / {0}%",Mathf.Abs(entry.Progress)));

        string Activity(Group g)
        {
            if (Game.Evacuating(g)) return Phrase("Group {0} aboard / Return to Alder",Game.EvacuationLoad);
            var label=g.DescribeActivity(out var detail);
            if (g.Riding!=null || g.Boarding!=null) return label;
            if (g.Entry.Active && !g.Pending && g.Ready) return EntryLine(g.Entry);
            if (detail==Group.ActivityDetail.TrenchBlocked)
                return Join(Pair(g.Trench.posted,g.Present)," at posts / Held up");
            if (detail==Group.ActivityDetail.Trench)
            {
                var (posted,unassigned,watch,alert,_)=g.Trench;
                string count=Pair(posted,g.Present);
                bool settled=posted==g.Present;
                string place=settled?" in trench":" at trench posts";
                if (alert) return Join(count,place," / Alert");
                if (unassigned>0)
                    return Join(count,Phrase(" arrived, {0} unassigned",unassigned));
                if (watch>0)
                    return Join(count,settled?place:" at posts",Phrase(" / {0} on watch",watch));
                return Join(count,place,settled?" / Resting":null);
            }
            if (!Profile.Indirect(g.Role) || g.Pending || !g.Ready || g.Busy || g.Safe || g.Garrison>=0) return label;
            var team=Game.Sections(Game.Viewer)[g.Id];
            if (team.PackUntil>Game.Ticks) return "Packing up";
            // The crew moving to its individual stations can leave a stale
            // travel report on the desk while the team is already set up.
            if (team.LaidAt<0 || detail!=Group.ActivityDetail.Idle && !g.EnRoute) return label;
            if (Game.Ticks<team.LaidAt) return "Setting up";
            if (team.HoldFire) return "Holding fire";
            if (team.ForcedTarget.HasValue) return "Rifles";
            if (team.Mission!=null) return team.Mission.Smoke ? "Laying smoke" : team.Mission.Ordered ? "Fire mission" : "Auto fire";
            if (Game.MissionDisplay(g).lastImpact>0) return "In flight";
            if (Profile.Battery(g.Role) && team.NextMortar>Game.Ticks) return "Reloading";
            return team.AvailableRounds>0 ? "Ready" : "Out of rounds";
        }

        void Support(Rect r,Group g)
        {
            var team=Game.Sections(Game.Viewer)[g.Id];
            string state,detail,label,tip;
            Action action;
            var report=SupportReport(g);
            var fire=Game.MissionDisplay(g);
            bool indirect=Profile.Indirect(g.Role);
            bool locate=indirect ? fire.point.HasValue : report.HasValue;
            if (g.Role==Role.Drone && g.Scouting)
            {
                if (ShortCard) Paint(r,glass);
                var strike=new Rect(r.xMax-100,r.y+5,94,r.height-10);
                var patrol=new Rect(strike.x-96,strike.y,92,strike.height);
                var find=new Rect(patrol.x-48,patrol.y,44,patrol.height);
                bool aiming=play.Mode==Tool.DroneStrike;
                bool overStrike=Hitbox(strike,Action.DroneStrike,aiming ? "Cancel dive   Esc" :
                    Phrase("One-way explosive dive  /  Replacement in {0}s",Skirmish.DroneRefit/Production.TicksPerSecond));
                Paint(strike,overStrike ? white : aiming ? ice : Game.Supplies<Skirmish.DivePrice ? quiet : amber);
                if (aiming) Text("Cancel",strike.center.x,strike.center.y,16,ink,Type.Heavy,Align.Center);
                else
                {
                    Text("Dive",strike.x+8,strike.center.y,16,ink,Type.Heavy);
                    Icon(11,strike.x+45,strike.center.y-9,18,ink);
                    Text(Number(Skirmish.DivePrice),strike.xMax-8,strike.center.y,15,ink,Type.Heavy,Align.Right);
                }
                bool picking=play.Mode==Tool.Patrol;
                bool point=Hitbox(patrol,Action.Patrol,"Set patrol   U  /  Click to orbit  /  Shift-click to hover");
                Paint(patrol,point ? white : picking ? ice : paper);
                Text(picking ? "Cancel" : "Set patrol",patrol.center.x,patrol.center.y,16,ink,Type.Heavy,Align.Center);
                ToolIcon(find,Insignia(g),Action.FindDrone,Join("Find drone   /   ",DroneReach));
                var readout=Rect.MinMaxRect(r.x+8,r.y,find.x-6,r.yMax);
                bool jump=Hitbox(readout,locate && !aiming ? Action.FindReport : Action.MapLayer,
                    locate && !aiming ? "Find last report" : "Open patrol map");
                string task=team.DroneTask==Patrol.Hover ? "Hover" : "Orbit";
                if (team.DroneTask!=Patrol.Local && (team.DronePoint-Game.PatrolPoint(team)).sqrMagnitude>1) task="En route";
                state=Join(task,readout.width>230 ? Join("  /  ",DroneReach) : null,Phrase("  /  {0} in view",droneContacts.Count));
                detail=aiming ? Join(Phrase("{0} supplies",Skirmish.DivePrice),
                    Phrase("  /  {0}s refit",Skirmish.DroneRefit/Production.TicksPerSecond)) :
                    report is Sighting last ? ReportDetail(last) : "No radio report yet";
                Text(state,readout.x,r.y+13,15,ice,Type.Heavy,max:readout.width);
                Text(detail,readout.x,r.y+31,14,jump ? amber : paper,max:readout.width);
                return;
            }
            if (g.Role==Role.Drone)
            {
                state=g.FlightState switch
                {
                    DroneState.Launching => "Drone launching",
                    DroneState.Recalling => "Drone returning to team",
                    DroneState.Diving => team.DroneTarget<0 ? "Diving on last sighting" : "Diving on target",
                    DroneState.Refitting => Phrase("New drone in {0}s",SecondsUntil(team.DroneUntil)),
                    _ when g.Busy => "Grounded  /  Team working",
                    _ when !team.Leader.Mobile => "Grounded  /  Operator unavailable",
                    _ when team.Garrison!=null && !team.CanScout(Game.Ticks) => "Grounded  /  Need a roof or ring operator",
                    _ when g.EnRoute => "Grounded  /  Waiting for the team to stop",
                    _ => "Grounded  /  Awaiting launch"
                };
                if (g.FlightState is not (DroneState.Diving or DroneState.Refitting)) state=Join(state,"  /  ",DroneReach);
                detail=g.FlightState==DroneState.Diving ? GridName(team.PatrolCenter) :
                    g.FlightState!=DroneState.Refitting && report is Sighting seen ? ReportDetail(seen) :
                    "Stop outdoors or hold a roof or outpost ring.";
                bool airborne=Game.DronePose(g,1,out _);
                bool stop=!airborne && g.EnRoute && !g.Busy && !g.Posted;
                label=airborne ? "Find drone" : stop ? "Stop here" : "Find team";
                action=airborne ? Action.FindDrone : stop ? Action.Halt : Action.Frame;
                tip=airborne ? Join("Center on the drone. On patrol, the solid circle shows its ",DroneReach,".") :
                    Join(stop ? "Halt the team here to start scouting" : "Center on the team","  /  ",DroneReach);
            }
            else if (g.Role is Role.Sniper or Role.AntiArmor)
            {
                var issue=SpecialistStatus(g);
                string status=report.HasValue ? "Last reported target" : "No reported target";
                if (team.ForcedTarget is Sighting priority)
                {
                    status=report.HasValue ? "Target reported" : "Target set";
                    detail=Join(issue==null && EscortsOnly(team,priority.Stats) ? "Launcher targets vehicles only" : "Target",
                        "  /  ",ContactName(priority));
                }
                else detail=report is Sighting focus ? ReportDetail(focus) : issue!=null ? "Select a team member for details." :
                    g.Role==Role.Sniper ? PairRoles(g.Stats) : "Right-click a visible vehicle to target it.";
                state=Join(issue ?? AmmoReadout(g) ?? g.Stats.NameFor(Game.Own.Faction),
                    issue==null ? Join("  /  ",Metres(g.Reports[0].WeaponRange)," reach") : "", "  /  ",status);
                action=locate ? Action.FindReport : issue==null ? Action.MapLayer : Action.Frame;
                label=locate ? "Find report" : issue==null ? "Show range" : "Find team";
                tip=locate ? "Go to the last reported target position" : issue==null ? "Show range on the map" : "Center on the team";
                if (g.Role==Role.Sniper && issue==null) tip=Join(tip,"  /  ",Metres(g.Reports[0].WeaponRange));
            }
            else
            {
                bool picking=play.Mode==Tool.AimMission;
                bool battery=Profile.Battery(g.Role);
                var mission=team.Mission;
                int rounds=team.AvailableRounds;
                bool sending=team.SendingMission(g) && mission?.Serial!=g.Issued;
                bool packing=team.PackUntil>Game.Ticks;
                state=sending ? "Sending order" :
                    packing ? Phrase("Packing up  /  {0}s",SecondsUntil(team.PackUntil)) :
                    team.Garrison!=null && team.LaidAt<0 ? "Inside  /  Move the team outdoors" :
                    team.Work!=null ? "Team working" :
                    team.LaidAt>Game.Ticks ? Phrase("Setting up  /  {0}s",SecondsUntil(team.LaidAt)) :
                    mission?.Spotting>=0 ? Phrase("Waiting for impact  /  {0}s",SecondsUntil(mission.Spotting)) :
                    fire.lastImpact>0 ? Phrase("Last impact in {0}s",SecondsUntil(fire.lastImpact)) :
                    !battery && team.LaidAt<0 ? "Sets up when the team stops" :
                    team.HoldFire ? "Holding fire" :
                    team.ForcedTarget.HasValue ? "Crew targeting with rifles" :
                    rounds==0 ? "Out of rounds" :
                    g.Holding && mission==null ? "Automatic orders paused" :
                    battery && team.NextMortar>Game.Ticks && team.VolleySpent==g.Stats.MissionRounds ?
                        Phrase("Reloading  /  {0}s",SecondsUntil(team.NextMortar)) :
                    mission?.Effect==true ? Phrase("Firing  /  {0} left in mission",mission.Rounds) :
                    mission!=null ? "Aiming" :
                    battery ? team.LaidAt<0 ? "Sets up on order" : "Ready" :
                    team.NextMortar>Game.Ticks ? Phrase("Ready  /  Next report check in {0}s",SecondsUntil(team.NextMortar)) :
                    "Ready  /  Checking reports";
                string reach=MissionReach(g.Stats);
                state=Join(state,rounds==1 ? "  /  1 round" : Phrase("  /  {0} rounds",rounds));
                if (!battery) state=Join(state,"  /  ",reach);
                detail=fire.point is Vector2 at ?
                    Join(MissionLabel(g,team,fire.ordered),GridName(at),
                        Phrase("  /  {0} m",Mathf.RoundToInt(Vector2.Distance(at,g.Position))),
                        battery ? Join("  /  ",reach) :
                        fire.lastImpact>0 ? packing ? Phrase("  /  Impact in {0}s",SecondsUntil(fire.lastImpact)) : null : "  /  X to hold") :
                    rounds==0 ? "Resupply at a depot or supply truck." :
                    battery ? Join(reach,g.Role==Role.Branik ? "  /  Two rocket pairs" : Phrase("  /  {0} per salvo",g.Stats.MissionRounds)) :
                    g.Holding ? "Move or pick a target to resume." :
                    CoversDistrict(g) ? "All ground outside the red ring is in range." :
                    "Red dashes mark the inner limit. Gold marks the outer limit.";
                action=Action.AimMission;
                label=picking ? "Cancel" : "Pick target";
                tip=picking ? "Cancel targeting   Esc" : Join("Pick on the field or map  /  ",reach,
                    "  /  Alt + right-click",g.Stats.CanScreen ? "  /  Hold Shift for smoke" : null);
                if (battery && !picking)
                    tip=Join(tip,Phrase("  /  Set up {0}s",Mathf.CeilToInt(g.Stats.SetTicks*Skirmish.Step)),
                        Phrase("  /  Pack {0}s",Mathf.CeilToInt(g.Stats.PackTicks*Skirmish.Step)));
            }
            if (ShortCard) Paint(r,glass);
            var key=new Rect(r.xMax-116,r.y+5,110,r.height-10);
            bool empty=indirect && team.AvailableRounds==0 && play.Mode!=Tool.AimMission;
            bool hot=!empty && Hitbox(key,action,tip);
            Paint(key,empty?quiet:hot?white:amber);
            Text(label,key.center.x,key.center.y,15,ink,Type.Heavy,Align.Center,max:key.width-6);
            if (indirect || g.Role==Role.Drone && locate)
            {
                key.x-=100;
                key.width=94;
                string help=!locate ? "Open the field map" : indirect ? "Center on this order" : "Center on the latest drone report";
                bool over=Hitbox(key,locate ? Action.FindReport : Action.MapLayer,Join(help,"  /  ",indirect ? MissionReach(g.Stats) : DroneReach));
                Paint(key,over?white:ice);
                string link=indirect ? (locate?"Find target":"Show range") : "Find report";
                Text(link,key.center.x,key.center.y,15,ink,Type.Heavy,Align.Center);
                if (Profile.Battery(g.Role))
                {
                    key.x-=94;
                    key.width=88;
                    if (team.HoldFire)
                        OrderLink(key,"Resume",Action.FireAtWill,"Resume fire   Shift+P",true);
                    else
                        OrderLink(key,"Hold fire",Action.HoldFire,"Pause fire   /   Rounds in flight still land",false);
                }
            }
            float width=key.x-r.x-16;
            Text(state,r.x+8,r.y+12,15,ice,Type.Heavy,max:width);
            Text(detail,r.x+8,r.y+30,14,paper,max:width);
        }

        string RivalBaseHint => Join("Enemy FOB  /  ",ArmyLabel(Game.Rules,RivalAt(play.NextRival).Side));

        string ContactName(Sighting seen)
        {
            int side=Game.ContactSide(seen.Key);
            if (side==0) return "Enemy contact";
            string unit=seen.Stats.NameFor(Game.Of(side).Faction);
            return Join(unit,"  /  ",ArmyLabel(Game.Rules,side));
        }

        string ReportDetail(Sighting seen) => Join(ContactName(seen),"  /  ",GridName(seen.Position),
            Phrase("  /  Reported {0}s ago",ReportAge(seen.At)));

        int SecondsUntil(int tick) => (tick-Game.Ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond;

        // The selected gun and its visible rack update on launch. Dispatch still uses the radio report.
        internal (int stock,int capacity) SelectedSupply(Group g) =>
            g.Side==Game.Viewer && g.Ready && Profile.Battery(g.Role) ?
                (Game.Sections(g.Side)[g.Id].AvailableRounds,g.Stats.PersonalStores) : VisibleSupply(g);

        void UnitStock(Rect stock,Group g,int stores,int capacity)
        {
            string alert=Profile.Battery(g.Role) ? AmmoAlert(stores,capacity) : StockAlert(g);
            bool recipient=Game.CanSupplyGroup(g);
            DisplayedDispatch=false;
            var (label,state,help)=recipient ? TruckAction(null,g) : ("Routes",null,"Manage supply trucks and cargo in Supply");
            bool over=recipient ? Hitbox(stock,Action.SupplyGroup,help,g.Id) :
                Hitbox(stock,Action.MapLayer,help,(int)MapLayer.Supply);
            bool tall=stock.height>=36;
            if (over) Paint(stock,fieldHover);
            Block(stock.x,stock.y+4,Hairline,stock.height-8,fieldRule);
            Block(stock.xMax,stock.y+4,Hairline,stock.height-8,fieldRule);
            var tint=alert==null?ice:focusGold;
            float top=tall?stock.y+11:stock.center.y;
            Icon(Insignia(Role.Hauler),stock.x+4,top-9,18,DisplayedDispatch?focusGold:tint);
            Text(state==null?label:Join(label," · ",state),stock.x+25,top,14,paper,Type.Mono,max:stock.width-(tall?30:88));
            Text(stores<0?"No report":Pair(stores,capacity),stock.xMax-6,tall?stock.yMax-13:top,
                tall?14:12,tint,Type.Mono,Align.Right,max:tall?86:57);
            if (tall)
            {
                Text(alert??(g.Stats.Cargo>0?"Cargo":"Ammo"),stock.x+7,stock.yMax-13,14,tint,max:stock.width-100);
                if (stores>=0)
                {
                    Block(stock.x+7,stock.yMax-3,stock.width-14,2,fieldRule);
                    Block(stock.x+7,stock.yMax-3,(stock.width-14)*Mathf.Clamp01((float)stores/capacity),2,tint);
                }
            }
        }

        string VeteranRadio => Phrase("  /  Veteran leader · {0}% less radio delay",Radio.VeteranReduction);

        static bool Veteran(in PersonReport p) => p.Condition!=Condition.Dead && p.Experience>=ServiceRecord.VeteranXP;

        static bool VeteranLeader(Group g) => g.Ready && (uint)g.LeaderSlot<g.Reports.Length &&
            g.Reports[g.LeaderSlot].CanReport && Veteran(g.Reports[g.LeaderSlot]);

        // A sergeant's three stripes sit on the portrait, clear of the health bar.
        void Chevrons(Rect frame)
        {
            float size=frame.width>=80 ? 1.5f : 1;
            var peak=new Vector2(frame.xMax-8*size,frame.y+3*size);
            Shade(new Rect(frame.xMax-16*size,frame.y,16*size,17*size),slate,ink,true);
            for (int i=0;i<3;i++)
            {
                var left=peak+new Vector2(-6,3)*size;
                var right=peak+new Vector2(6,3)*size;
                var hem=Vector2.up*(2*size);
                Quad(left,peak,peak+hem,left+hem,focusGold,default);
                Quad(peak,right,right+hem,peak+hem,amber,default);
                peak.y+=4*size;
            }
        }

        void Unit(Rect r,Group g,Rect key)
        {
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Portrait(Picture(g.Stats),frame.x,frame.y,100);
            if (VeteranLeader(g)) Chevrons(frame);
            int strength=Profile.Durability(g.Role);
            if (strength==1)
                Block(frame.x,frame.yMax-3,frame.width,3,g.Wounded>0 || g.Dead>0?accent:friendlyMark);
            else
            {
                float pitch=(frame.width+2)/strength;
                for (int i=0;i<strength;i++)
                    Block(frame.x+i*pitch,frame.yMax-4,pitch-2,4,i<g.Hull ? g.Damaged?amber:friendlyMark : ink);
            }
            if (Hitbox(frame,Action.Frame,"Focus   F"))
            {
                if (!g.Stats.Human) hint=Join("Focus   F   /   ",UnitDescription(g.Stats),
                    Phrase("  /  Crew {0} XP",g.Reports[0].Experience));
                else if (g.Ready) hint=Join(hint,"  /  Shared contacts and field work earn XP");
                if (VeteranLeader(g)) hint=Join(hint,VeteranRadio);
            }
            NetworkLabel(g.Radio,frame.x+2,frame.yMax+13,quiet);
            float left = r.x+120;
            UnitBadge(g,new Rect(left,r.y+11,22,22),true);
            string call = Upper(g.Call);
            float cx = key.x;
            var (stores,capacity)=SelectedSupply(g);
            float nameEnd=cx-(capacity>0?198:10);
            Text(call,left+30,r.y+22,19,white,Type.Heavy,spacing:.6f,max:nameEnd-left-30);
            float nameX=left+38+Length(call,19,Type.Heavy,.6f);
            if (RoleLabel(g) is string name && nameEnd-nameX>=Length(name,12))
                Text(name,nameX,r.y+23,14,quiet,max:nameEnd-nameX);
            if (capacity>0) UnitStock(new Rect(cx-190,r.y+6,184,27),g,stores,capacity);
            float end=cx-8;
            if (strength>1)
            {
                string hull=Join("HULL ",Pair(g.Hull,strength));
                Code(hull,end,r.y+45,g.Dead>0?accent:g.Damaged?amber:quiet,11,Align.Right);
                end-=Length(hull,11,Type.Mono,.22f)+12;
            }
            if (g.Stats.Human && (g.Dead>0 || g.Wounded>0))
            {
                Code(Phrase("{0} KIA",g.Dead),end,r.y+45,g.Dead>0?accent:quiet,11,Align.Right);
                Code(Phrase("{0} HURT",g.Wounded),end-52,r.y+45,g.Wounded>0?accent:quiet,11,Align.Right);
                end-=116;
            }
            if (Hitbox(new Rect(left,r.y+34,cx-left-8,22),Action.Block,null)) hint=OrderInfo(g);
            // The task line says an order awaits a reply; the stamp keeps how long.
            string stamp=g.Pending ? MessageTime(g) : ReportLabel(g.ReportedAt);
            float stampWidth=stamp==null ? 0 : Length(stamp,10,Type.Mono,.22f)+10;
            if (stamp!=null && end-left-stampWidth>102)
            {
                Code(stamp,end,r.y+45,g.Pending?amber:quiet,10,Align.Right);
                end-=stampWidth;
            }
            float span=end-left;
            string activity=TaskLine(g,span,out bool waiting);
            bool place=!waiting && g.TrenchPosts==null && g.ActiveOrder && g.Party<0 && !g.EnRoute && g.Place!=null;
            float used=place?Mathf.Min(span*.65f,Length(activity,15)):span;
            Text(activity,left,r.y+45,15,waiting?amber:g.Wounded>0?accent:ice,max:used);
            if (place) Text(g.Place,left+used+8,r.y+45,14,quiet,max:span-used-8);
            key.y=key.yMax;
            key.height=(r.yMax-6-key.y)/3;
            if (orderableUnits>0) TextLink(key,"Hold   X",Action.Halt,0,paper,
                Game.SupplyFor(g)!=null ? "Stop and end the supply route   X" :
                g.Role==Role.Drone ? Join("Hold here and patrol when stationary   X  /  ",DroneReach) : "Hold until reassigned   X");
            key.y+=key.height;
            TextLink(key,"Focus   F",Action.Frame,0,paper);
            int follow=g.FollowSlot();
            key.y+=key.height;
            if (follow>=0)
                TextLink(key,"Follow   I",Action.Inspect,follow,paper,"Follow a person   I");
            var area = new Rect(left,r.y+58,cx-left-10,r.yMax-r.y-64);
            if (g.Stats.Human) Squad(area,g);
            else
            {
                string info=Game.SupplyFor(g) is SupplyLine line ?
                    Join(Join(line.Source.Name," to ",line.Destination?.Name??line.Target.Call)," / ",line.Status) :
                    Game.CanHaul(g) && !g.ActiveOrder && Game.Own.Faction==Faction.Frontier ?
                        g.FieldStation ? Phrase("Aid and radio active within {0} m",Game.Own.TruckReach) :
                        stores>0 ? "Park off road for first aid and radio." : "Load supplies for first aid and radio." :
                    Game.CanHaul(g) && !g.ActiveOrder ? "Right-click a group or outpost to keep it supplied." :
                    waiting || g.Feedback==activity ? null : g.Feedback;
                Text(info,left,r.y+70,14,quiet,max:area.width);
                CrewLine(new Rect(left,r.y+81,area.width,22),g);
                if (!Profile.Battery(g.Role) && AmmoReadout(g) is string ammo)
                {
                    if (g.Role==Role.Tank) ammo=Join(ammo,"   /   Auto");
                    Text(ammo,left,r.y+115,15,g.EmptyAmmo || g.LowAmmo?focusGold:ice,Type.Heavy,max:area.width);
                    if (Hitbox(new Rect(left,r.y+104,area.width,22),Action.Block))
                        hint=g.Role==Role.Tank ? TankPolicy : UnitStores(g);
                }
            }
        }

        void CrewLine(Rect row,Group g)
        {
            if (g.Side!=Game.Viewer || !g.HasReports) return;
            ref readonly var report=ref g.Reports[0];
            var crew=report.Crew;
            int size=g.Stats.Personnel, fit=report.CanReport ? size-crew.Wounded : 0;
            float y=row.center.y;
            Code(Upper(report.Grade),row.x,y,quiet,10);
            Code(Join("CREW ",Pair(fit,size)),row.x+36,y,fit<size ? accent : white,10);
            Code(report.CanReport ? Upper(Status(report)) : "LOST",row.xMax,y,StatusTint(report),10,Align.Right);
            if (!report.CanReport) return;
            float pitch=Mathf.Min(70,(row.width-160)/size);
            for (int i=0;i<size;i++)
            {
                float x=row.x+104+i*pitch;
                string station=VehicleCrew.Station(g.Role,i);
                bool hurt=crew.Hurt(i);
                Text(hurt ? Join(station," hurt") : station,x,y,13,hurt ? accent : ice,
                    hurt ? Type.Heavy : Type.Book,max:pitch-5);
                if (Hitbox(new Rect(x,row.y,pitch,row.height),Action.Block))
                {
                    string effect=i==0 ? "Slower driving" : i==1 && g.Stats.DirectArmor ?
                        "Slower aim and reload, lower accuracy" : "Slower reload";
                    hint=hurt ? Join(station," hurt  /  ",effect,"  /  Park for repairs to treat the crew") :
                        Join(station," fit  /  ",ReportLabel(report.At));
                }
            }
        }

        void PersonHint(Group g,int i)
        {
            ref readonly var p=ref g.Reports[i];
            var pose=Posture(p);
            var info=pose==null ? PersonLine(p) : Join(PersonLine(p),"  /  ",pose);
            var who=Join(PersonName(p),Phrase(" · {0} XP",p.Experience),"  /  ",MemberJob(g.Stats.Member(i)));
            hint=Join(who,"  /  ",info,Join("  /  ",KitLine(p),"  /  ",ReportLabel(p.At)));
            if (p.LastSuppression>=0) hint=Join(hint,"  /  Last suppressive fire ",Clock(p.LastSuppression));
        }

        void FacePortrait(Rect frame,Group g,int index)
        {
            ref readonly var p=ref g.Reports[index];
            // Art/bake.py packs the heads in people.LIVERY order. Use the
            // reported identity, just like the name and rank on this card.
            var member=g.Stats.Member(index);
            // Free Towns marksmen use the original scout faces, mortars the guards.
            var role=member.Family;
            int row=InfantryIndex(role);
            if (Game.Own.FreeTowns)
            {
                if (!Profile.HasDistrictModel(role)) row=role==Role.Sniper ? (int)Role.Scout : (int)Role.Guard;
                row=layout.freeHeads[row];
            }
            int slot=row*12+FieldView.Individual.Head(p.Key);
            Paint(frame,Color.white,new Rect(4+slot%16*128,layout.musterTop+4+slot/16*128,120,120));
            if (Veteran(p)) Chevrons(frame);
        }

        void MemberGauge(Group g,int i,float x,float y)
        {
            ref readonly var p=ref g.Reports[i];
            if (p.Condition==Condition.Dead || p.At<0) return;
            bool aid=p.Condition==Condition.Unable || p.AidPercent>0;
            int limit=g.Stats.Member(i).PersonalStores;
            if (!aid && limit<=0) return;
            float share=aid?p.AidPercent*.01f:(float)p.Ammo/limit;
            var tint=aid?calm:Group.LowSupply(p.Ammo,limit)?amber:ice;
            Block(x,y,28,2,fieldRule);
            Block(x,y,28*Mathf.Clamp01(share),2,tint);
        }

        // Keep the same slots under the pointer when switching between personal reports.
        void Members(Rect row,Group g)
        {
            Block(row.x,row.y,row.width,Hairline,fieldRule);
            float width=row.width/g.Reports.Length;
            for (int i=0;i<g.Reports.Length;i++)
            {
                ref readonly var p=ref g.Reports[i];
                var cell=new Rect(row.x+i*width,row.y,width,row.height);
                bool hot=Hitbox(cell,Action.Person,null,i);
                bool active=play.SelectedPerson==i;
                if (i>0) Block(cell.x,cell.y+8,Hairline,cell.height-16,fieldRule);
                CommandState(cell,hot || play.Hovered==g && play.HoveredMember==i,active);
                if (hot) PersonHint(g,i);
                FacePortrait(new Rect(cell.x+4,cell.y+4,38,38),g,i);
                Text(p.Name,cell.x+44,cell.y+15,15,active?focusGold:white,Type.Mono,max:width-48);
                // Idle soldiers show their reserves. An activity or casualty takes priority.
                var status=Status(p,showReady:!play.Prefs.Hints.Enabled);
                if (status==null) MemberGauge(g,i,cell.x+44,cell.y+30);
                else Text(status,cell.x+44,cell.y+31,13,StatusTint(p),max:width-48);
            }
        }

        // Fire teams of the selected unit: rank, name and what each one is doing.
        void Squad(Rect area,Group g)
        {
            int n = g.Reports.Length;
            int teams = n>=6 ? 2 : 1;
            int per = (n+teams-1)/teams;
            const float gap=18;
            float colW = (area.width-(teams-1)*gap)/teams;
            float header=teams>1?14:0;
            float rowH = Mathf.Min((area.height-header)/per,26);
            int fit = 0, hurt = 0;
            for (int t=0;t<teams;t++)
            {
                float cx = area.x+t*(colW+gap);
                if (teams>1) Code(teamNames[t],cx+1,area.y+6,quiet,10);
                for (int j=0;j<per;j++)
                {
                    int i = t*per+j;
                    if (i>=n) break;
                    ref readonly var p = ref g.Reports[i];
                    if (p.Condition==Condition.Fit) ++fit;
                    else if (p.Condition is Condition.Injured or Condition.Unable) ++hurt;
                    var cell = new Rect(cx,area.y+header+j*rowH,colW,rowH-1);
                    bool hot = Hitbox(cell,Action.Person,null,i);
                    if (hot)
                    {
                        Paint(cell,raised);
                        PersonHint(g,i);
                    }
                    // Keep each gauge with its rank so it doesn't underline the whole team.
                    MemberGauge(g,i,cell.x+2,cell.yMax-3);
                    Code(Upper(p.Grade),cell.x+2,cell.center.y-2,Veteran(p)?focusGold:quiet,10);
                    Text(p.Name,cell.x+38,cell.center.y,14,white,Type.Heavy,max:colW-118);
                    Text(Status(p),cell.xMax-4,cell.center.y,13,StatusTint(p),align:Align.Right,max:72);
                }
            }
            if (teams==1 && area.height>per*rowH+16)
                Code(Phrase("{0} FIT",fit),area.x,area.yMax-4,hurt>0?accent:quiet,10);
        }

        (int seen,int heard) sensesKey;
        string sensesLine;
        void Soldier(Rect r,Group g,int index)
        {
            ref readonly var p = ref g.Reports[index];
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Shade(frame,raised,slate,true);
            var member=g.Stats.Member(index);
            FacePortrait(frame,g,index);
            Block(frame.x,frame.yMax-3,frame.width,3,StatusTint(p));
            if (p.CanFollow && !play.Following)
            {
                if (Hitbox(frame,Action.Inspect,"Follow this soldier   I",index)) Border(frame,amber);
                StationButton(new Rect(frame.x,frame.yMax+4,frame.width,28),"Follow   I",Action.Inspect,index,ice);
            }
            else Text(play.Following?"Following":"Cannot follow",frame.center.x,frame.yMax+18,14,quiet,align:Align.Center);
            StationButton(new Rect(frame.x,frame.yMax+36,frame.width,29),"Back to squad   F",Action.Frame,0,paper);
            float left = r.x+120;
            Text(Upper(p.Grade),left,r.y+22,20,Veteran(p)?focusGold:white,Type.Heavy,spacing:.6f,max:54);
            Text(Upper(p.Name),left+60,r.y+22,20,white,Type.Heavy,spacing:.6f,max:156);
            float callX=left+230,jobX=callX+138;
            Text(g.Call,callX,r.y+23,14,quiet,max:jobX-callX-10);
            Text(MemberJob(member),r.xMax-14,r.y+23,14,quiet,align:Align.Right,max:r.xMax-14-jobX);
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
            int next=grade+1<grades.Length ? grades[grade+1].xp : Person.FieldExperienceLimit;
            float share = Mathf.InverseLerp(grades[grade].xp,next,p.Experience);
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
                sensesLine=Join("SEEN ",p.SawAt<0?"--":Clock(p.SawAt),"    HEARD ",p.HeardAt<0?"--":Clock(p.HeardAt));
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

        void Several(Rect r,Rect key)
        {
            Text(Phrase("{0} UNITS SELECTED",play.Selection.Count),r.x+14,r.y+22,18,white,Type.Heavy,spacing:.5f);
            Text("Right-click for a shared destination  /  Shift-click to adjust",r.x+14,r.y+44,14,quiet,max:r.width-172);
            float cw = (r.width-30)/2;
            for (int i=0;i<play.Selection.Count && i<8;i++)
            {
                var g = play.Selection[i];
                var cell = new Rect(r.x+12+(i%2)*(cw+6),r.y+58+(i/2)*22,cw,20);
                if (Hitbox(cell,Action.Group,null,g.Id))
                {
                    Paint(cell,raised);
                    hint=OrderInfo(g);
                }
                Code(g.Number,cell.x+12,cell.center.y,UnitTint(g),11,Align.Center);
                Icon(Insignia(g),cell.x+22,cell.center.y-7,14,paper);
                Text(g.Call,cell.x+41,cell.center.y,13,white,Type.Heavy,max:70);
                TaskSummary(g,cell.xMax-5,cell.center.y,cw-120,12,Align.Right);
            }
            key.x-=key.width;
            TextLink(key,"Focus   F",Action.Frame,0,paper);
            key.x-=key.width;
            TextLink(key,"Hold   X",Action.Halt,0,paper);
        }

        const int RadioHeight=34;
        internal bool RadioRange;
        internal Site DisplayedCare { get; private set; }

        string MessageTime(Group g)
        {
            if (!g.Pending && g.ReportedAt<0) return "Awaiting first report";
            if (OrderProblem(g)) return g.Reply switch
            {
                OrderReply.HeldUp=>"Held up", OrderReply.Short=>"Stopped short",
                OrderReply.Unreachable=>"Unreachable", _=>"Refused"
            };
            if (!g.Pending && g.Issued>0 && g.Reply==OrderReply.Acknowledged) return "Acknowledged";
            int ticks=g.Pending?Game.Ticks-g.OrderedAt:g.ReceivedAt-g.ReportedAt;
            int tenths=Mathf.Max(0,(ticks*10+Production.TicksPerSecond/2)/Production.TicksPerSecond);
            return Join(g.Pending?"Waiting ":"Delay ",Number(tenths/10),".",Phrase("{0}s",tenths%10));
        }

        void RadioSwitch(Rect r)
        {
            CommandIcon(r,27,Action.RadioRange,RadioRange ? "Hide radio range" :
                "Show radio range   /   Broken rings need a link or parked bus",RadioRange,"Radio range");
        }

        void SquadRadio(Rect row,Group g)
        {
            Block(row.x,row.y,row.width,Hairline,fieldRule);
            var toggle=new Rect(row.xMax-136,row.y+1,136,row.height-2);
            RadioSwitch(toggle);
            float right=toggle.x-5;
            if (g.Stats.Human && g.Wounded>0 && Clinic==null && Game.CanOrder(g))
            {
                float distance=float.PositiveInfinity;
                foreach (var site in Game.Sites)
                {
                    if (site.Type!=Works.Clinic || site.Lost || site.Capture>0 || site.Host?.Collapsed==true) continue;
                    float d=(site.Position-g.Position).sqrMagnitude;
                    if (d>=distance) continue;
                    distance=d;
                    DisplayedCare=site;
                }
                right-=142;
                var care=new Rect(right,row.y+1,138,row.height-2);
                if (DisplayedCare is Site bay)
                {
                    bool inside=Skirmish.InCareRange(Game.Own,bay,g.Position,out _);
                    StationButton(care,inside?"In care range":"Send to medbay",inside?Action.Care:Action.SendToCare,
                        inside?Game.Sites.IndexOf(bay):g.Id,inside?calm:focusGold,inside?"Inspect the medbay":
                        Join("Move the whole squad to ",bay.Name,". Those unable to walk need a carrier."));
                }
                else StationButton(care,"Build medbay   H",Action.Blueprint,(int)Works.Clinic,focusGold,
                    "No available medbay. Choose a site for construction.");
            }
            if (play.CanFieldOrder && !QuickOrders)
            {
                right-=106;
                StationButton(new Rect(right,row.y+1,102,row.height-2),"Orders   K",Action.FieldOrders,0,focusGold,
                    "Field orders for the selected unit   K");
            }
            var signal=new Rect(row.x,row.y,right-row.x,row.height);
            bool hot=Hitbox(signal,Action.Block);
            if (hot && play.Prefs.Hints.Enabled)
            {
                string leader="No leader report";
                if ((uint)g.LeaderSlot<g.Reports.Length)
                {
                    ref readonly var p=ref g.Reports[g.LeaderSlot];
                    leader=Join(Phrase("Leader strain {0}%",Mathf.RoundToInt(100*p.Strain)),
                        Phrase(" · fatigue {0}%",Mathf.RoundToInt(100*p.Fatigue)),p.Condition==Condition.Injured?" · injured":"");
                }
                hint=Join(Phrase("Tier {0} · ",g.Radio),g.Radio>0?"Squad-wide sightings":"Sightings shared under 20 m",
                    CoveredByRadio(g.Position)?" · In range · ":" · Outside range · ",leader);
                if (VeteranLeader(g)) hint=Join(hint,VeteranRadio);
            }
            NetworkLabel(g.Radio,row.x+10,row.center.y,radioBlue);
            bool showAge=signal.width>=330;
            var reply=OrderProblem(g) ? accent : g.Pending ? focusGold : g.Reply==OrderReply.Acknowledged ? calm : paper;
            if (signal.width>145) Text(MessageTime(g),row.x+117,row.center.y,14,reply,Type.Mono,max:signal.width-(showAge?209:124));
            if (showAge) Text(ReportLabel(g.ReportedAt),right-6,row.center.y,12,quiet,Type.Mono,Align.Right,max:84);
        }

        void SelectionSummary(Rect r,Group g)
        {
            bool single=play.Selection.Count==1;
            bool support=ShowSupport(g);
            if (support)
            {
                r.height-=SupportHeight;
                Support(new Rect(r.x,r.yMax+4,r.width,SupportHeight-4),g);
            }
            if (single)
            {
                r.height-=RadioHeight;
                SquadRadio(new Rect(r.x,r.yMax,r.width,RadioHeight),g);
            }
            Block(r.x,r.y,r.width,Hairline,fieldRule);
            var hold=new Rect(r.xMax-82,r.y+6,76,r.height-12);
            var name=new Rect(r.x,r.y,hold.x-4-r.x,r.height);
            if (single)
            {
                var (stores,capacity)=SelectedSupply(g);
                if (capacity>0)
                {
                    name.xMax-=190;
                    UnitStock(new Rect(name.xMax+3,r.y+3,184,r.height-6),g,stores,capacity);
                }
            }
            const string help="Show unit details and supplies";
            var detail=name;
            if (!single) detail.yMin+=26;
            bool over=Hitbox(detail,Action.ToggleUnit,help);
            if (!single) over|=Hitbox(new Rect(name.xMax-60,name.y,60,26),Action.ToggleUnit,help);
            if (over) Paint(Grow(name,-2),fieldHover);
            Text("Details",name.xMax-7,name.y+15,14,over?white:focusGold,Type.Mono,Align.Right);
            name.width-=60;
            if (single)
            {
                Portrait(Picture(g.Stats),r.x+3,r.center.y-21,42);
                if (VeteranLeader(g)) Chevrons(new Rect(r.x+3,r.center.y-21,42,42));
                Block(r.x,r.y+4,3,r.height-8,UnitTint(g));
                string health=g.Stats.Human ?
                    Join(g.Wounded>0?Phrase("{0} hurt  ",g.Wounded):"",g.Dead>0?Phrase("{0} KIA",g.Dead):"") :
                    Join("Hull ",Pair(g.Hull,Profile.Durability(g.Role)));
                if (!g.Stats.Human && g.Ready && g.Reports[0].Crew.Wounds!=0)
                    health=Join(health,"   Crew ",Pair(g.Stats.Personnel-g.Reports[0].Crew.Wounded,g.Stats.Personnel));
                float healthWidth=Length(health,14,Type.Heavy);
                float span=name.width-60-healthWidth;
                Text(g.Call,r.x+48,r.y+15,19,white,Type.Heavy,max:span);
                float callWidth=Length(g.Call,19,Type.Heavy)+10;
                if (g.Stats.Human && RoleLabel(g) is string role && Length(role,14)<=span-callWidth)
                    Text(role,r.x+48+callWidth,r.y+16,14,ice);
                Text(health,name.xMax-4,r.y+15,14,g.Damaged || g.Wounded>0 || g.Dead>0?accent:quiet,Type.Heavy,Align.Right);
                string rounds=!support && g.Wounded==0?AmmoReadout(g):null;
                if (over && rounds!=null) hint=Join(help,"  /  ",g.Role==Role.Tank?Join(rounds," / ",TankPolicy):UnitStores(g));
                if (over && VeteranLeader(g)) hint=Join(hint,VeteranRadio);
                TaskSummary(g,r.x+48,r.y+35,name.width-56,15,rounds:rounds);
            }
            else
            {
                // These are roster IDs, even when the number keys belong to orders.
                int count=play.Selection.Count;
                float x=name.x+8;
                for (int i=0;i<count;i++)
                {
                    var unit=play.Selection[i];
                    string id=unit.Number==null ? null : Join("#",unit.Number);
                    float end=x+20+(id==null?0:2+Length(id,15,Type.Heavy));
                    int left=count-i-1;
                    float reserve=left==0?0:8+Length(Phrase("+{0}",left),15,Type.Heavy);
                    if (end+reserve>name.xMax-8)
                    {
                        Text(Phrase("+{0}",count-i),x,name.y+15,15,paper,Type.Heavy);
                        break;
                    }
                    var pick=new Rect(x-4,name.y,end-x+8,26);
                    if (Hitbox(pick,Action.Group,null,unit.Id))
                    {
                        Paint(pick,raised);
                        hint=Join(unit.Call,"  /  Click to select  /  Shift-click to remove");
                    }
                    Icon(Insignia(unit),x,name.y+5,20,UnitTint(unit));
                    Text(id,x+22,name.y+15,15,white,Type.Heavy);
                    x=end+8;
                }
                string state=awaitingReplies>0 ? Phrase("{0} awaiting reply",awaitingReplies) :
                    orderableUnits==count ? "Ready for orders" : Phrase("{0} can take orders",orderableUnits);
                Text(Join(Phrase("{0} units",count),"  ·  ",state),name.x+8,name.y+36,15,
                    awaitingReplies>0?amber:ice,max:name.width-16);
            }
            if (orderableUnits>0) CommandIcon(hold,19,Action.Halt,
                single && Game.SupplyFor(g)!=null ? "Stop and end the supply route   X" : "Hold position   X",value:"Hold");
        }

        Force ScoreArmy(int slot) => slot==0 ? Game.Own : RivalAt(slot-1);

        float ScoreWidth => Mathf.Min(Game.Rules.Towns || Game.Rules.Deadline>0 || page==Action.ToggleScore ? 620 : 392,w-2*DockWidth-12);
        bool TownShortcuts => Game.Rules.Towns && (!ExpandedMap || SupplyOpen);
        float HeaderBottom => BarHeight+(TownShortcuts?34:4);
        static readonly string[] shortFoundry={"Works","Park","Square","Rail","Heights"};
        static readonly string[] shortTowns={"Wells","Quarry","Market","Kilns","Gate"};

        void ArmyScores(Rect score,bool hot)
        {
            int count=Game.Armies.Count;
            System.Span<int> rates=stackalloc int[count];
            Game.TownForecast(rates,play.View.RevealEnemies);
            float wing=(score.width-80)*.5f;
            for (int i=0;i<count;i++)
            {
                var army=ScoreArmy(i);
                float height=count>2 ? score.height*.5f : score.height;
                var cell=new Rect(i%2==0?score.x+6:score.xMax-wing+6,score.y+i/2*height,wing-12,height);
                var tint=OwnerTint(army.Side);
                float cy=cell.center.y;
                string name=i==0?"You":MatchRules.TeamName(army.Side);
                string rate=Phrase("+{0}/s",rates[MatchRules.IndexOf(army.Side)]);
                if (count>2)
                {
                    ArmyFlag(army.Faction,cell.x,cy,18);
                    Text(name,cell.x+23,cy,14,tint,Type.Heavy,max:cell.width-99);
                    Text(Number(Game.Score(army.Side)),cell.xMax-34,cy,16,white,Type.Heavy,Align.Right,max:40);
                    Text(rate,cell.xMax,cy,13,tint,Type.Heavy,Align.Right,max:30);
                }
                else
                {
                    ArmyFlag(army.Faction,cell.x,cy,20);
                    Text(name,cell.x+24,cy-9,14,tint,Type.Heavy,max:cell.width-25);
                    Text(Number(Game.Score(army.Side)),cell.x+24,cy+9,19,white,Type.Heavy,max:cell.width-62);
                    Text(rate,cell.xMax,cy+9,15,tint,Type.Heavy,Align.Right,max:36);
                }
                if (hot && cell.Contains(mouse)) hint=Join(ArmyLabel(Game.Rules,army.Side),"  /  ",hint);
            }
            Text("Goal",score.center.x,20,14,quiet,Type.Heavy,Align.Center);
            Text(Join(Number(Game.Rules.TownTarget),"  v"),score.center.x,39,17,focusGold,Type.Heavy,Align.Center);
            if (!TownShortcuts) return;
            float width=ScoreWidth/Game.Towns.Count;
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                var cell=new Rect(score.x+i*width,BarHeight+2,width-2,30);
                bool hover=Hitbox(cell,play.Mode==Tool.Select?Action.Town:Action.Block,null,i);
                if (hover) hint=TownHint(town);
                Paint(cell,hover?fieldHover:fieldTint);
                TownDiamond(i,new Vector2(cell.x+14,cell.y+13),10);
                Text(width>=115?town.Name:(Game.Map.Layout.Id==District.Foundry?shortFoundry:shortTowns)[i],cell.x+28,cell.y+13,15,town.Contested?focusGold:paper,Type.Mono,max:width-34);
                TownProgress(town,cell.x+3,cell.yMax-4,cell.width-6,3);
            }
        }

        void ScoreSummary(float cx)
        {
            var rules=Game.Rules;
            var bar=new Rect(cx-ScoreWidth*.5f,0,ScoreWidth,BarHeight-1);
            bool hot=Hitbox(bar,Action.ToggleScore,"Show objective details");
            bool timed=rules.Deadline>0;
            bool elapsed=play.Prefs.Clock.Enabled;
            bool clock=timed || elapsed || play.Prefs.Lighting.Value==VideoSettings.Cycle;
            var score=new Rect(bar.x,8,bar.width-(clock?100:0),BarHeight-8);
            TopPlate(new Rect(bar.x,score.y,bar.width,score.height),hot);
            float mid=score.center.x;
            string details=null;
            if (rules.Towns)
            {
                if (hot) hint=Join(Objective(rules,Game.Map.Layout),"   /   Show objective details");
                ArmyScores(score,hot);
            }
            else
            {
                string task;
                if (timed)
                {
                    task=MissionOrder();
                    details=MissionStatus();
                }
                else
                {
                    bool lost=Game.Sites[0].Lost;
                    task=lost ? "Retake headquarters" : Game.Sites[0].Capture>0 ? "Defend headquarters" :
                        rules.TeamCount>2 ? "Be the last army in command" : "Seize the rival headquarters";
                    details=lost ? Phrase("RESERVE  {0}s",Game.Own.CommandLeft(Game.Ticks)) :
                        Game.Sites[0].Capture>0 ? Phrase("{0}% OVERRUN",Mathf.RoundToInt(Game.Sites[0].Capture*100)) : null;
                }
                if (hot) hint=ObjectiveDetail(rules,Game.Map.Layout);
                if (details==null)
                {
                    Icon(20,score.x+14,score.center.y-10,20,amber);
                    Text(task,mid+12,score.center.y,17,white,Type.Mono,Align.Center,max:score.width-54);
                }
                else
                {
                    Text(task,mid,21,15,white,Type.Heavy,Align.Center,max:score.width-24);
                    Text(details,mid,40,14,ice,Type.Heavy,Align.Center,max:score.width-12);
                }
            }
            if (clock)
            {
                var timer=new Rect(score.xMax+6,score.y,94,score.height);
                Block(timer.x-3,timer.y+10,Hairline,timer.height-20,fieldRule);
                int seconds=timed?(rules.Deadline-Game.Ticks+19)/20:Game.Ticks/20;
                string time=timed || elapsed ? TownTime(Mathf.Max(0,seconds)) : Clock(showSeconds:false);
                if (timed || elapsed)
                {
                    Text(time,timer.center.x,21,19,timed && seconds<=60?alertText:white,Type.Mono,Align.Center,max:82);
                    Text(timed?"TIME LEFT":"ELAPSED",timer.center.x,40,13,ice,Type.Heavy,Align.Center,.45f);
                }
                else
                {
                    if (hot && timer.Contains(mouse)) hint="Local time";
                    Icon(23,timer.x+9,timer.center.y-9,18,ice);
                    Text(time,timer.xMax-9,timer.center.y,18,white,Type.Mono,Align.Right,max:54);
                }
            }
        }

        string MissionOrder()
        {
            if (Game.Rules.Mode==BattleMode.Breakthrough)
            {
                if (Game.Viewer!=1) return Game.RouteOpen ? Join("Cut the route or hold ",Game.EastGate.Name) : "Deny Alder a foothold";
                return Game.RouteOpen ? Join("Get two squads across ",Game.EastGate.Name," on foot") : Join("Take a block in ",Town.RouteNames(Game.Map.Layout));
            }
            if (Game.Viewer!=1) return Join("Intercept trucks from ",Game.Wells.Name);
            if (Game.EvacuationTruck>=0) return Join("Return ",Game.OwnGroups[Game.EvacuationTruck].Call," to Alder");
            return Game.EvacuationDelivered ? Join("Hold ",Game.Wells.Name," for the next pickup") : Join(Game.Wells.Name,"  ·  Stop a truck with no passengers and station infantry");
        }

        string MissionStatus()
        {
            if (Game.Rules.Mode==BattleMode.Breakthrough)
                return Join(Game.RouteOpen ? "ROUTE OPEN" : "ROUTE CLOSED",Phrase("   ·   {0}/2 ACROSS",Mathf.Min(2,Game.AcrossGate)));
            string home=Phrase("{0}/2 HOME",Game.Evacuated);
            if (Game.Viewer==1 && Game.EvacuationLoad>0)
                return Join(home,Phrase("   ·   GROUP {0} ABOARD   ·   ",Game.EvacuationLoad),TownTime(Game.EvacuationLeft));
            return Join(home,Game.EvacuationDelivered ? "   ·   NEXT IN   " :
                Phrase("   ·   PICKUP {0}   ",Game.EvacuationRun),TownTime(Game.EvacuationLeft));
        }

        int ExtraObjectiveRow => Game.Rules.Deadline>0 || Game.Armies.Count>2 ? 24 : 0;

        // Expanded objectives keep the score in place and expose map targets.
        void Objective()
        {
            float cx=ObjectiveCenter;
            var close=new Rect(cx-22,objectiveBounds.yMax-40,44,34);
            TopPlate(close);
            CommandIcon(close,15,Action.Back,"Return to the field   Esc");
            if (Game.Rules.Towns) { TownBoard(cx); return; }
            var r = new Rect(cx-200,12,400,54+ExtraObjectiveRow);
            Hitbox(r,Action.Block);
            bool hot=CanFold && Hitbox(r,Action.ToggleScore,"Hide objective details");
            TopPlate(r,hot);
            int left=(Game.Rules.Deadline-Game.Ticks+19)/20;
            bool both=play.Prefs.Clock.Enabled && Game.Rules.Deadline>0;
            float y=r.yMax-14;
            Text(Game.Rules.Deadline>0 ? MissionStatus() : Objective(Game.Rules,Game.Map.Layout),
                r.x+12,y,14,paper,Type.Heavy,max:both?244:309);
            string timer=Game.Rules.Deadline>0?Minutes(left):"OPEN";
            if (play.Prefs.Clock.Enabled)
            {
                int seconds=Game.Ticks/20;
                string elapsed=seconds<3600?Minutes(seconds):Phrase("{0}m",seconds/60);
                if (Game.Rules.Deadline==0) timer=elapsed;
                else Code(elapsed,r.xMax-79,y,quiet,12,Align.Right);
            }
            Code(timer,r.xMax-12,y,left<=60 && left>0?alertText:focusGold,13,Align.Right);
            if (Game.Rules.Deadline>0)
            {
                Text(MissionOrder(),r.center.x,r.y+39,15,white,Type.Heavy,Align.Center,max:r.width-24);
                bool evacuation=Game.Rules.Mode==BattleMode.Holdout;
                int count=evacuation ? 2 : Game.Towns.Count;
                float width=(r.width-12)/count;
                for (int i=0;i<count;i++)
                {
                    var cell=new Rect(r.x+6+i*width,r.y+4,width,24);
                    bool home=evacuation && i==1;
                    var town=home ? null : Game.Towns[i];
                    var action=home ? Game.Viewer==1 ? Action.LocateBase : Action.Enemy : Action.Town;
                    string tip=!home ? TownHint(town) : Game.Viewer==1 ?
                        "Right-click to return the loaded truck to Alder." : "Intercept the truck before it reaches Alder.";
                    if (Hitbox(cell,action,tip,home ? 0 : i))
                        Paint(cell,Fade(paper,.12f));
                    Text(home ? "FOB Alder" : town.Name,cell.center.x,cell.center.y,14,home ? OwnerTint(1) :
                        Game.IsGate(town) || evacuation ? amber : town.RouteHeld ? OwnerTint(1) : paper,
                        Type.Heavy,Align.Center,max:cell.width-6);
                    if (!home) TownProgress(town,cell.x+5,cell.yMax-2,cell.width-10,2);
                }
                return;
            }
            for (int i=0;i<Game.Armies.Count;i++)
            {
                var f=ScoreArmy(i);
                bool ours=f==Game.Own;
                var cell=new Rect(r.x+6+i%2*196,r.y+4+i/2*24,192,24);
                if (Hitbox(cell,ours?Action.LocateBase:Action.Enemy,id:ours?0:EnemySiteId(f,0)))
                {
                    Paint(cell,Fade(paper,.12f));
                    string rule=ours ? ObjectiveDetail(Game.Rules,Game.Map.Layout) : SiteAction(f.Sites[0]);
                    hint=Join(ours?"You  /  ":"Reported FOBs  /  ",ArmyLabel(Game.Rules,f.Side),"  /  ",rule);
                }
                var tint=ExtraObjectiveRow>0 ? OwnerTint(f.Side) : ours?friendlyMark:accent;
                Icon(10,cell.x+6,cell.y+4,16,tint);
                string label=ExtraObjectiveRow>0 || play.Lan.Active ? Join(Upper(MatchRules.TeamName(f.Side))," FOBS") :
                    ours?"YOUR FOBS":"ENEMY FOBS";
                Text(label,cell.x+28,cell.y+12,13,paper,Type.Heavy,max:96);
                int held = 0;
                float danger = 0;
                for (int j=0;j<f.Sites.Count;j++)
                {
                    var site=f.Sites[j];
                    if (site.Type!=Works.ForwardBase || !play.View.ShowsSite(site)) continue;
                    if (ours ? site.Lost : play.View.RivalSiteTaken(f,j)) continue;
                    ++held;
                    danger = Mathf.Max(danger,play.View.SiteCapture(site));
                }
                string state=ours && f.Sites[0].Lost ? Phrase("{0}s left",f.CommandLeft(Game.Ticks)) :
                    danger>0 ? Phrase(ours?"{0}% overrun":"{0}% taken",Mathf.RoundToInt(danger*100)) : Number(held);
                Code(state,cell.xMax-6,cell.y+12,danger>0?(ours?accent:calm):tint,danger>0?10:14,Align.Right);
                if (danger>0)
                {
                    Block(cell.x+128,cell.y+22,58,2,steel);
                    Block(cell.x+128,cell.y+22,58*danger,2,ours?accent:calm);
                }
            }
        }

        readonly List<Dispatch> history=new(24), alerts=new(24);
        static readonly string[] reportFilters={"All","Alerts","Losses"};
        static readonly Color32 critical=new(255,136,125,255), caution=new(255,180,92,255), information=new(129,218,218,255);
        int reportFilter,radioAnchor,radioFirst,radioRows;
        float radioWheel;
        Rect alertRail;
        const int AlertLife=112;

        // Dispatch has a serial and urgency but no category. Restrict the text
        // adapter to the exact formats produced by CommandPost and Orders.
        static bool Loss(string text) => text.EndsWith(" killed",System.StringComparison.Ordinal) ||
            text.EndsWith(" destroyed",System.StringComparison.Ordinal) || text.EndsWith(" lost",System.StringComparison.Ordinal) ||
            text.EndsWith(" / Surrendered",System.StringComparison.Ordinal);
        static bool Echo(string text) => text.EndsWith(" / Copy",System.StringComparison.Ordinal) ||
            text.Contains(" / Copy: ") || text.EndsWith(" / In position",System.StringComparison.Ordinal);
        readonly Dictionary<string,string> corrected=new();
        internal string ReportText(Dispatch item)
        {
            if (!item.Text.EndsWith(" / 1 need assistance",System.StringComparison.Ordinal)) return item.Text;
            if (!corrected.TryGetValue(item.Text,out var text))
                Store(corrected,item.Text,text=item.Text.Replace(" / 1 need assistance"," / 1 needs assistance"));
            return text;
        }

        internal void FilterReports(int index)
        {
            reportFilter=index;
            radioFirst=radioAnchor=0;
            radioWheel=0;
            SetVerticesDirty();
        }

        internal void ScrollReports(float wheel)
        {
            radioWheel-=wheel;
            int steps=(int)radioWheel;
            if (steps==0) return;
            radioWheel-=steps;
            SeekReports(radioFirst+steps);
        }

        internal void SeekReports(int first)
        {
            radioFirst=Mathf.Clamp(first,0,Mathf.Max(0,history.Count-radioRows));
            radioAnchor=radioFirst==0 ? 0 : history[radioFirst].Serial;
            SetVerticesDirty();
        }

        // Keep the row the player is reading still when a new dispatch arrives.
        void ReportHistory(Rect body)
        {
            DrawerHeading(new Rect(body.x,body.y,body.width,44),"Radio history");
            for (int i=0;i<reportFilters.Length;i++)
            {
                var tab=new Rect(body.x+105*i,body.y+45,102,32);
                PanelTab(tab,reportFilters[i],Action.ReportFilter,i,reportFilter==i);
            }
            history.Clear();
            foreach (var item in Game.OwnDesk.Log)
            {
                if (Echo(item.Text) || reportFilter==1 && !item.Urgent || reportFilter==2 && !Loss(item.Text)) continue;
                var prev=history.Count>0 ? history[history.Count-1] : default;
                if (history.Count>0 && item.ObservedAt==prev.ObservedAt &&
                    item.Position==prev.Position && item.Text==prev.Text && item.Urgent==prev.Urgent) continue;
                history.Add(item);
            }
            float y=body.y+85;
            radioRows=Mathf.Max(1,Mathf.FloorToInt((body.yMax-42-y)/52));
            int end=Mathf.Max(0,history.Count-radioRows);
            radioFirst=0;
            if (radioAnchor!=0)
            {
                while (radioFirst<end && history[radioFirst].Serial>radioAnchor) ++radioFirst;
                if (radioFirst==0) radioAnchor=0;
            }
            if (history.Count==0) Text(reportFilter==2?"No losses reported":reportFilter==1?"No recent alerts":"No reports yet",body.x+8,y+22,17,quiet);
            for (int i=0;i<radioRows && radioFirst+i<history.Count;i++)
            {
                var item=history[radioFirst+i];
                ReportCard(new Rect(body.x,y+i*52,body.width-(end>0?18:0),48),item,
                    Loss(item.Text)?critical:item.Urgent?caution:information);
            }
            if (end>0)
            {
                float x=body.xMax-12, length=radioRows*52-4;
                Block(x,y,8,length,slate);
                float size=length*radioRows/history.Count;
                Block(x,y+(length-size)*radioFirst/end,8,size,focusGold);
                float step=length/(end+1);
                for (int i=0;i<=end;i++) Hitbox(new Rect(x-4,y+i*step,16,step),Action.ReportScroll,id:i);
            }
            if (alerts.Count>0) StationButton(new Rect(body.x,body.yMax-32,144,32),"Next alert   N",Action.NextAlert,0,focusGold);
            if (play.CanReturn) StationButton(new Rect(body.xMax-160,body.yMax-32,160,32),"Return   Shift+N",Action.ReturnView,0,ice);
        }

        internal string ReportAge(Dispatch item)
        {
            int seconds=ReportAge(item.ObservedAt);
            return seconds==0 ? "Now" : seconds<60 ? Phrase("{0}s ago",seconds) : Phrase("{0}m ago",seconds/60);
        }

        void ReportCard(Rect r,Dispatch item,Color32 tint,bool alert=false)
        {
            bool locate=item.Position.HasValue && play.CanVisit;
            string text=ReportText(item);
            bool hot=Hitbox(r,locate?Action.VisitReport:Action.Block,null,item.Serial);
            if (hot && locate) hint=Join("Go to reported location  ·  ",text);
            if (hot && locate) Paint(r,fieldHover);
            else if (alert) Paint(r,fieldTint);
            Block(r.x,r.y+5,2,r.height-10,tint);
            Icon(locate?28:26,r.x+11,r.y+7,15,tint);
            Text(locate?GridName(item.Position.Value):"No location",r.x+31,r.y+14,14,tint,Type.Heavy);
            Text(ReportAge(item),r.xMax-10,r.y+14,14,quiet,align:Align.Right);
            Text(text,r.x+11,r.y+33,16,paper,Type.Mono,max:r.width-21);
        }

        // A negative serial identifies a live condition independently of its
        // place in the rail. Never navigate to a simulation transform.
        void Problem(int id,string name,string problem,Vector2 point,int at)
        {
            foreach (var row in alerts)
                if (row.Serial<0) break;
                else if (row.Position==point && row.Text.StartsWith(name,System.StringComparison.Ordinal)) return;
            alerts.Add(new Dispatch(Game.Ticks,Join(name,"  ·  ",problem),true,-id-1,point,at));
        }

        void MeasureMessages()
        {
            alerts.Clear();
            alertRail=ticker=default;
            if (ExpandedMap || play.Mode==Tool.Build) return;
            foreach (var item in Game.OwnDesk.Log)
            {
                if (!item.Urgent || !item.Position.HasValue || Game.Ticks-item.At>=AlertLife) continue;
                bool repeated=false;
                foreach (var row in alerts)
                    if (row.Position==item.Position && row.Text==item.Text) { repeated=true; break; }
                if (!repeated) alerts.Add(item);
            }
            for (int i=0;i<Game.Sites.Count;i++)
            {
                var site=Game.Sites[i];
                if (site.Lost) continue;
                bool cut=Game.RadioCut(site);
                if (cut) waitingOnStock[site]=Game.Ticks;
                else if (waitingOnStock.TryGetValue(site,out int lastCut) && site.ReportedAt>lastCut) waitingOnStock.Remove(site);
                if (site.Capture>0) Problem(i*4,site.Name,"Under attack",site.Position,Game.Ticks);
                else if (cut) Problem(i*4+1,site.Name,"Stock radio cut",site.Position,Game.Ticks);
            }
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                if (town.Contested && town.Owner==Game.Viewer) Problem(i*4+2,town.Name,"Contested",town.Center,Game.Ticks);
            }
            foreach (var g in rosterUnits)
            {
                if (g.ReportedAt<0 || g.Safe || g.LostAt>=0) continue;
                string issue=g.Wounded>0 ? Phrase("{0} wounded",g.Wounded) : g.PinnedDown ? "Pinned down" :
                    g.Ready && g.EmptyAmmo ? "Out of ammo" : !g.Pending && (g.WorkBlocked || g.Reply is OrderReply.Unreachable or OrderReply.Short) ? "Route blocked" : null;
                if (issue!=null) Problem(g.Id*4+3,g.Call,issue,g.Position,g.ReportedAt);
            }
            if (play.Mode==Tool.Select && play.House==null && !DetailsOpen && alerts.Count>0)
            {
                float top=ShowsTraining && (play.Training.Active || play.Training.Finished) ? TrainingBounds.yMax+6 : BarHeight+8;
                float bottom=card.width>0 ? card.y : h-48;
                top=Mathf.Max(top,quickRoster.yMax+4);
                int count=Mathf.Clamp((int)((bottom-top)/52),0,Mathf.Min(4,alerts.Count));
                if (count>0) alertRail=new Rect(12,top,324,count*52-4);
            }
            var net=play.Voices;
            if (!play.Prefs.Radio.Enabled || net?.Caption==null) return;
            float width=objectiveBounds.width;
            var (first,second)=spoken.Fit(this,net.Caption,width-38);
            float wide=Mathf.Max(Length(first,15),second==null?0:Length(second,15));
            float size=Mathf.Min(width,Mathf.Max(wide,Length(net.Speaker,10,Type.Mono)+40)+48);
            ticker=new Rect(ObjectiveCenter-size*.5f,TrafficTop,size,second==null?48:66);
        }

        internal Dispatch Alert(int serial,int previous,int first,out int head)
        {
            head=alerts.Count==0?0:alerts[0].Serial;
            if (serial>0)
            {
                foreach (var item in Game.OwnDesk.Log) if (item.Serial==serial) return item;
            }
            else if (serial<0)
            {
                foreach (var item in alerts) if (item.Serial==serial) return item;
            }
            else if (alerts.Count>0)
            {
                if (first==head)
                    for (int i=0;i<alerts.Count-1;i++) if (alerts[i].Serial==previous) return alerts[i+1];
                return alerts[0];
            }
            return default;
        }

        void Messages()
        {
            for (int i=0;i*52<alertRail.height;i++)
            {
                var item=alerts[i];
                var tint=Loss(item.Text) || item.Text.Contains("Under attack") ? critical :
                    item.Serial<0 || item.Text.Contains("assistance") || item.Text.Contains("Pinned down") ? caution : information;
                ReportCard(new Rect(alertRail.x,alertRail.y+i*52,alertRail.width,48),item,tint,alert:true);
            }
            if (ticker.width==0) return;
            var net=play.Voices;
            var (first,second)=spoken.Lines;
            var r=ticker;
            Group speaker=null;
            foreach (var g in Units)
                if (g.Call==net.Speaker && g.ReportedAt>=0) { speaker=g; break; }
            if (speaker!=null && play.CanVisit) Hitbox(r,Action.Speaker,"Go to the speaker's last report",speaker.Id);
            else Hitbox(r,Action.Traffic,"Open Radio   L");
            TopPlate(r);
            Icon(27,r.x+8,r.y+6,16,net.Urgent?focusGold:ice);
            Code(Upper(net.Speaker),r.x+30,r.y+14,net.Urgent?focusGold:ice,10);
            Text(first,r.x+30,r.y+32,15,paper,max:r.width-38);
            if (second!=null) Text(second,r.x+30,r.y+50,15,paper,max:r.width-38);
        }

        WrappedLine spoken;

        internal struct WrappedLine
        {
            string source;
            float width;
            (string first,string second) lines;
            internal (string first,string second) Lines => lines;

            internal (string first,string second) Fit(FieldHud hud,string text,float available)
            {
                if (ReferenceEquals(source,text) && width==available) return lines;
                source=text;
                width=available;
                lines=hud.SplitLine(text,available);
                return lines;
            }
        }

        // Balance the printed widths so neither line shrinks if both can fit.
        (string first,string second) SplitLine(string text,float width)
        {
            float total=Length(text,48);
            if (total*(15f/48)<=width) return (text,null);
            var face=widths[(int)Type.Book];
            float middle=(total-face[0])*.5f,left=0,nearest=float.PositiveInfinity;
            int best=-1;
            for (int i=0;i<text.Length;i++)
            {
                if (text[i]==' ' && Mathf.Abs(left-middle)<nearest)
                {
                    nearest=Mathf.Abs(left-middle);
                    best=i;
                }
                left+=face[Index(text[i])];
            }
            return best<0 ? (text,null) : (text.Substring(0,best),text.Substring(best+1));
        }
    }
}
