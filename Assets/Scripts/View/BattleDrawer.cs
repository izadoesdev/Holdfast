using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        // One destination owns the drawer. Site inspections and placement
        // derive their title from the active tool instead of a second toggle.
        internal float DrawerWidth => Mathf.Max(column.Tabs.width,304);
        internal float DrawerTop => ExpandedMap ? StoresPlate.yMax+Gap : TabRow.yMax+Gap;
        Action page;
        Group detailGroup;
        internal Action OpenPanel => Clinic!=null ? Action.Care : Outpost!=null || WatchJob!=null ? Action.Outpost :
            Station!=null ? Action.Base : InspectedJob!=null ? Action.WorkSite :
            PlanningWatch ? Action.Build : page;
        public bool ExpandedMap => page==Action.Chart;
        internal bool DistrictRadio;
        public bool Dispatches => page==Action.Traffic || DistrictRadio;
        internal bool ScoreOpen;
        bool companyHidden => Station!=null || OpenPanel==Action.Ground;
        internal bool DistrictDetails;
        internal bool Survey => DistrictOpen && !DistrictDetails && !DistrictRadio;
        internal float Side => LowView || companyHidden || Survey || OrdersOpen ? 0 : w-Drawer.x;
        public int Tab;
        // A new battle begins with the teams in sight, where the window has room for them beside the map.
        // Until he turns to that page the numbers still call his groups.
        internal bool OpenAtStart;
        bool untouched;
        public bool Keys => !untouched && !play.Minimal && !LowView && play.Mode!=Tool.Build &&
            OpenPanel is Action.Build or Action.Recruit or Action.Support;

        internal void ShowPanel(Action action,bool redraw=true)
        {
            page=action;
            untouched=false;
            if (redraw) SetVerticesDirty();
        }

        internal const int SupportTab=4;
        internal void ShowOrders(int tab,bool redraw=true)
        {
            // A category key and a number key can arrive before the next draw.
            DisplayedMuster=Game.Own.Depot;
            Tab=tab;
            kitOpen=false;
            ShowPanel(tab<2 ? Action.Build : tab==SupportTab ? Action.Support : Action.Recruit,redraw);
        }

        // Under the corner map where a panel still has room there, otherwise beside it.
        internal Rect Drawer
        {
            get
            {
                if (OpenPanel==Action.FieldOrders && moreBounds.width>0) return moreBounds;
                var room=DrawerRoom;
                // The list of units ends under its last line.
                if (page==Action.ToggleRoster) room.height=Mathf.Min(room.height,rosterPage.Tall(rosterUnits.Count));
                return room;
            }
        }

        Rect DrawerRoom
        {
            get
            {
                const float least=300;
                float bottom=h-Edge;
                float below=Mathf.Max(InsetFrame.yMax,TabRow.yMax)+Gap;
                bool beside=CornerMap && bottom-below<least;
                float right=beside ? InsetFrame.x-Gap : w-Edge;
                return Rect.MinMaxRect(right-DrawerWidth,ExpandedMap ? MapBar.yMax+Gap : CornerMap && !beside ? below : DrawerTop,right,bottom);
            }
        }
        internal bool OrdersOpen => !PlanningWatch && OpenPanel is Action.Build or Action.Recruit or Action.Support;
        // A page that covers the map of a low window.
        bool ColumnOpen => OrdersOpen || OpenPanel==Action.FieldOrders;
        internal Rect orderBounds;
        internal bool OverDrawer(Vector2 pointer) => !LowView && (OrdersOpen?orderBounds:Drawer).Contains(ToHud(pointer));

        internal void LeaveMap()
        {
            if (ExpandedMap) Fold();
        }

        public void Fold()
        {
            ShowPanel(Action.Ground,redraw:false);
            DistrictDetails=DistrictRadio=ScoreOpen=LayersOpen=false;
            FitDistrict();
            if (radioAnchor!=0 || reportFilter!=0 || radioWheel!=0) FilterReports(0);
            Station=Clinic=null;
            InspectedJob=null;
            ShowLayer(MapLayer.Field);
            SetVerticesDirty();
        }

        // Reconcile site changes before computing drawer width, label reservations
        // and hit targets. All three must describe the same panel this frame.
        void RefreshPanel()
        {
            if (OpenAtStart)
            {
                OpenAtStart=false;
                // The playground begins with choosing units, so there the numbers choose too.
                bool setup=Game.Rules.Contest.Sandbox;
                if ((setup || !column.Folds) && !play.Watching && OpenPanel==Action.Ground)
                {
                    ShowOrders(InfantryTab,redraw:false);
                    untouched=!setup;
                }
            }
            if (dealt!=Dealer) DealCards();
            if (page==Action.ToggleRoster && !play.Prefs.Roster.Enabled ||
                page==Action.FieldOrders && !play.CanOpenFieldOrders)
                ShowPanel(Action.Ground,redraw:false);
            if (InspectedJob!=null && !Game.WorksInProgress.Contains(InspectedJob))
            {
                // Follow an open outpost plan into service as construction completes.
                if (WatchJob!=null)
                    foreach (var site in Game.Sites)
                        if (!site.Lost && site.Plan.Ring && site.Position==WatchJob.Start) Station=site;
                InspectedJob=null;
            }
            if (Station!=null && !StationAvailable) Station=null;
            if (Clinic!=null && (Clinic.Lost || Clinic.Host?.Collapsed==true)) Clinic=null;
        }

        const int DrawerTitle=48,DrawerPaddingTop=6;
        Rect DrawerBody(string title=null)
        {
            var panel=Drawer;
            PanelPlate(panel,smoke);
            var body=new Rect(panel.x+12,panel.y+DrawerPaddingTop,panel.width-24,panel.height-16);
            if (title==null) return body;
            DrawerHeading(body,title);
            body.yMin+=DrawerTitle;
            return body;
        }

        void DrawerHeading(Rect r,string title)
        {
            r.height=DrawerTitle-2;
            Text(title,r.x,r.center.y,Letters.Head,white,max:r.width-100);
            if (!ExpandedMap) ToolIcon(new Rect(r.xMax-44,r.y,44,r.height),"close",Action.Back,"Return to the field");
        }

        void Sidebar()
        {
            if (OpenPanel==Action.FieldOrders)
            {
                if (moreBounds.width>0) MorePage(moreBounds);
            }
            else if (OrdersOpen) OrderPage(orderBounds);
            else if (Dispatches) ReportHistory(DrawerBody());
            else if (SupplyOpen) RoutePanel(DrawerBody());
            else if (page==Action.ToggleRoster) rosterPage.Draw(this,DrawerBody("Units"));
            else if (ExpandedMap) DistrictPanel.Draw(this,DrawerBody("Map"));
            else if (PlanningWatch) PostOrders(DrawerBody());
            else SiteDrawer(DrawerBody());
        }

        void SiteDrawer(Rect body)
        {
            float wide=Mathf.Clamp(160+(h-676)*.24f,160,196);
            float depth=wide*.8f;
            bool care=Clinic!=null;
            var links=new Rect(body.x,care ? body.yMax-36 : body.y+depth+4,body.width,36);
            if (care) body.yMax=links.y-6;
            DrawerMap(body,care?body.yMax-depth:body.y,wide);
            if (care) body.yMax=chart.y-10;
            else body.yMin=links.yMax+6;
            TextLink(new Rect(links.x,links.y,96,links.height),"Enemy",Action.Enemy,play.NextRival,paper,RivalBaseHint,key:Shortcut(Action.Enemy));
            for (int i=1;i<layers.Length;i++)
            {
                var button=new Rect(links.x+100+(i-1)*108,links.y,104,links.height);
                if (FieldLayer==(MapLayer)i)
                    TextLink(button,Join("Unpin ",layers[i]),Action.PinLayer,0,white);
                else TextLink(button,layers[i],Action.MapLayer,i,paper,i==1?
                    "Show who holds which ground":"Check ammunition and send supply trucks");
            }
            if (care) { if (Clinic.Plan.Medical) MedbayOrders(body); else ServiceOrders(body); }
            else if (OpenPanel==Action.WorkSite) WorkOrders(body,InspectedJob);
            else PostOrders(body);
        }
    }
}
