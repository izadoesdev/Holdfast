using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        // A drag from the district overview returns to field zoom on press.
        // Keep its map under the pointer until the gesture ends.
        internal bool DraggingMap => draggingMap;
    }

    public sealed partial class FieldHud
    {
        readonly List<Rect> reserved=new List<Rect>(80);
        readonly List<(Rect rect,string title,string status,(int first,int count) rows,string number,int icon,Color32 tint,Action action,int id,float alpha,HostLine? host)> labels=new(48);
        readonly HashSet<int> labeledHosts=new();
        readonly Vector2[] footprint=new Vector2[10], clipping=new Vector2[10];
        static readonly string[] columns={"A","B","C","D","E","F","G","H"};
        string GridName(Vector2 p) => Game.Map.Size.Grid(p);

        Rect district;
        float zoomWidth;
        Vector2 zoomAnchor;
        internal bool DistrictOpen => ExpandedMap && !SupplyOpen;
        internal bool ZoomedDistrict => DistrictOpen && district.width>0;
        Rect DistrictWindow => ZoomedDistrict ? district : new Rect(0,0,Game.Map.Width,Game.Map.Height);

        internal void FitDistrict()
        {
            district=default;
            zoomWidth=0;
        }

        void SetDistrict(Vector2 center,float width)
        {
            if (width>=Game.Map.Width) { district=default; return; }
            var extent=Game.Map.Size.Center*2;
            var size=extent*(width/Game.Map.Width);
            district=new Rect(Vector2.Max(Vector2.zero,Vector2.Min(center-size*.5f,extent-size)),size);
        }

        internal void SteerDistrict(CameraInput input,float dt,Vector2 drag,bool press)
        {
            // Resolve a tap against the street visible on the last rendered frame.
            if (press || input.Grab) { zoomWidth=0; return; }
            if (chart.width<=0 || dt<=0) return;
            var window=DistrictWindow;
            if (drag!=Vector2.zero || input.Pan!=Vector2.zero)
            {
                zoomWidth=0;
                float speed=window.height*play.Rig.PanSpeed*(input.Fast?play.Rig.ShiftBoost:1);
                SetDistrict(window.center+input.Pan.normalized*(speed*dt)-drag*(window.width/(chart.width*Scale)),window.width);
                window=DistrictWindow;
            }
            if (input.Wheel!=0 || input.KeyZoom!=0)
            {
                float step=.25f*Mathf.Clamp(input.Wheel,-3,3)+2.4f*dt*input.KeyZoom;
                float width=zoomWidth>0 ? zoomWidth : window.width;
                zoomWidth=Mathf.Clamp(width*Mathf.Exp(-step*play.Rig.ZoomSpeed),Game.Map.Width/8f,Game.Map.Width);
                zoomAnchor=input.Wheel!=0 && !play.Prefs.Anchor.Enabled ? ToMap(input.WheelAt ?? input.Pointer) : window.center;
            }
            if (zoomWidth<=0) return;
            float next=play.MenuMotion ? Mathf.Lerp(window.width,zoomWidth,1-Mathf.Exp(-24*dt)) : zoomWidth;
            if (Mathf.Abs(next-zoomWidth)<.02f) next=zoomWidth;
            SetDistrict(zoomAnchor+(window.center-zoomAnchor)*(next/window.width),next);
            if (next==zoomWidth) zoomWidth=0;
        }

        Vector2 MapPoint(Vector2 p)
        {
            var window=DistrictWindow;
            return new Vector2(chart.x+(p.x-window.x)*chart.width/window.width,
                               chart.yMax-(p.y-window.y)*chart.height/window.height);
        }

        string ChartTitle => play.SelectedPerson>=0?"LOCAL VIEW":Upper(Game.Map.Layout.Name);

        District? boundDistrict;
        void BindDistrict(District id)
        {
            if (id==boundDistrict) return;
            printMaterial.SetTexture("_District",Resources.Load<Texture2D>(Vale.SurveyPath(id)+"District"));
            boundDistrict=id;
        }

        // Previews show the survey without carrying fog from the match behind the menu.
        void PreviewSurvey(Rect box,Color32 tint,District id)
        {
            BindDistrict(id);
            Paint(box,tint,new Rect(-6*sheetWidth,0,sheetWidth,SheetHeight));
        }

        // The -4 and -2 UV bands share the same north-up crop for terrain, sight and control.
        Rect DistrictSource(int band)
        {
            var window=DistrictWindow;
            return new Rect((band+window.x/Game.Map.Width)*sheetWidth,(1-window.yMax/Game.Map.Height)*SheetHeight,
                window.width/Game.Map.Width*sheetWidth,window.height/Game.Map.Height*SheetHeight);
        }

        void DistrictTerrain(Rect box)
        {
            BindDistrict(Game.Map.Layout.Id);
            Paint(box,white,DistrictSource(-4));
        }

        Rect mapInset;
        Vector2 InspectionPoint => chart.Contains(mouse) ? ToMap(play.Pointer) :
            ZoomedDistrict ? district.center : play.Rig.Focus;

        // Both locators use the full survey, even when the main map is cropped.
        Rect Locator(Rect inset,Rect window)
        {
            BindDistrict(Game.Map.Layout.Id);
            Paint(inset,white,new Rect(-4*sheetWidth,0,sheetWidth,SheetHeight));
            Paint(inset,Fade(ink,.26f));
            float scale=inset.width/Game.Map.Width;
            var area=new Rect(inset.x+window.x*scale,inset.yMax-window.yMax*scale,
                window.width*scale,window.height*scale);
            area.min=Vector2.Max(area.min,inset.min);
            area.max=Vector2.Min(area.max,inset.max);
            Paint(area,Fade(amber,.15f));
            return area;
        }

        void DistrictLocator(Rect panel,float top,float bottom)
        {
            if (!ZoomedDistrict) return;
            float height=Mathf.Min(panel.width*.8f,bottom-top-20);
            if (height<84) return;
            float width=height*1.25f;
            mapInset=new Rect(panel.center.x-width*.5f,top+12,width,height);
            bool hot=Hitbox(mapInset,Action.MapInset,"Click to move the map here");
            var area=Locator(mapInset,district);
            float scale=width/Game.Map.Width;
            Vector2 Point(Vector2 p) => new(mapInset.x+p.x*scale,mapInset.yMax-p.y*scale);
            foreach (var town in Game.Towns) Dot(Point(town.Center),6,TownTint(town));
            foreach (var g in play.Selection)
                if (OnMap(g))
                {
                    var p=Point(g.Position);
                    Dot(p,8,ink);
                    Dot(p,5,ice);
                }
            Border(Grow(area,1),ink,2);
            Border(area,focusGold,Mathf.Max(1.6f,1/Scale));
            Border(Grow(mapInset,1),hot?paper:steel);
        }

        internal void CenterDistrict(Vector2 pointer)
        {
            if (!ZoomedDistrict || mapInset.width<=0) return;
            var p=Rect.PointToNormalized(mapInset,ToHud(pointer));
            zoomWidth=0;
            SetDistrict(new Vector2(p.x*Game.Map.Width,(1-p.y)*Game.Map.Height),district.width);
        }

        void ChartStroke(Vector2 a,Vector2 b,float width,Color32 tint)
        {
            if (SpanIn(chart,a,b,out var start,out var end)) Stroke(start,end,width,tint);
        }

        void ChartRing(Vector2 center,float radius,Color32 tint,bool dashed=false) =>
            SupportRing(chart,true,center,radius,tint,dashed);

        static readonly Color32 radioBlue=new(168,199,255,255);

        // The tower network carries orders. Stock telemetry uses a separate,
        // much longer fixed link and can also travel by runner.
        internal (Site mast,bool linked) NearestMast(Vector2 point)
        {
            Site nearest=null;
            float best=float.PositiveInfinity;
            foreach (var site in Game.Sites)
            {
                if (site.Lost || site.Type is not (Works.ForwardBase or Works.Relay)) continue;
                float d=(site.Position-point).sqrMagnitude;
                if (d>=best) continue;
                best=d;
                nearest=site;
            }
            return (nearest,best<Skirmish.RadioReach*Skirmish.RadioReach);
        }

        bool InStockRange(Vector2 point) => NearestMast(point).linked;

        int VehicleRange(Group group,out bool active)
        {
            active=false;
            if (!group.Ready || group.ReportedAt<0) return 0;
            if (group.FieldStation) { active=true; return Game.Own.TruckReach; }
            int range=group.Stats.RelayRange;
            if (range==0) return 0;
            var vehicle=Game.Sections(Game.Viewer)[group.Id].Leader;
            active=vehicle.Mobile && !vehicle.Team.Safe && !vehicle.Team.Isolated &&
                (group.Stats!=Profile.FieldBus || vehicle.BusDeployed);
            return range;
        }

        bool CoveredByRadio(Vector2 point)
        {
            if (Game.RadioOverride(Game.Viewer,point) is bool linked) return linked;
            foreach (var site in Game.Sites)
            {
                int range=Game.Own.RadioReach(site);
                if (!site.Lost && range>0 && (site.Position-point).sqrMagnitude<range*range) return true;
            }
            foreach (var g in Units)
            {
                int range=VehicleRange(g,out bool active);
                if (active && (g.Position-point).sqrMagnitude<range*range) return true;
            }
            return false;
        }

        void RadioRings(bool map)
        {
            if (!RadioRange || play.Mode!=Tool.Select) return;
            var bounds=map?chart:new Rect(0,HeaderBottom,w-Side,h-HeaderBottom);
            void Ring(Vector2 point,int radius,bool active)
            {
                float limit=radius+play.Rig.Span*w/h*1.5f;
                if (!map && (point-play.Rig.Focus).sqrMagnitude>limit*limit) return;
                SupportRing(bounds,map,point,radius,radioBlue,!active);
                if (!active) return;
                for (int i=0;i<4;i++)
                {
                    Vector2 axis=i==0?Vector2.right:i==1?Vector2.up:i==2?Vector2.left:Vector2.down;
                    var anchor=point+axis*radius;
                    if (!Game.Map.Size.Inside(anchor)) continue;
                    var p=SupportScreen(anchor,map);
                    var tick=(p-SupportScreen(point,map)).normalized*(map?3:5);
                    if (SpanIn(bounds,p-tick,p+tick,out var a,out var b)) Trace(a,b,radioBlue,2);
                }
            }
            // Force.RadioReach returns zero until a forward base is linked.
            const int linkedBase=52;
            foreach (var site in Game.Sites)
            {
                if (site.Lost || site.Type is not (Works.Relay or Works.ForwardBase)) continue;
                int reach=Game.Own.RadioReach(site);
                Ring(site.Position,reach>0?reach:linkedBase,reach>0);
            }
            foreach (var job in Game.WorksInProgress)
                if (job.Type is Works.ForwardBase or Works.Relay)
                    Ring(job.Start,job.Type==Works.Relay?Game.Own.RelayReach:linkedBase,false);
            foreach (var g in Units)
            {
                int reach=VehicleRange(g,out bool active);
                if (reach>0) Ring(g.Position,reach,active);
            }
        }

        void ConstructionAreas()
        {
            foreach (var site in Game.Sites)
                if (!site.Lost && Skirmish.BaseReach(site)>0) ChartRing(site.Position,Skirmish.BaseReach(site),calm);
            if (!play.Plan.NeedsBase)
                foreach (var group in Units)
                    if (Current(group)) ChartRing(group.Position,Skirmish.PresenceReach,calm);
            if (!play.OverHud)
            {
                var p=MapPoint(play.BuildPoint);
                if (!chart.Contains(p)) return;
                Dot(p,13,ink);
                Dot(p,9,play.Invalid==null?calm:accent);
            }
        }

        // The rail, map and order cards share both edges of the command bar.
        const int InsetWidth=DockWidth-6-50;
        Rect InsetFrame => new(w-DockWidth,DrawerTop+6,DockWidth-6,6+InsetWidth*(float)Game.Map.Height/Game.Map.Width);
        Rect FieldInset => new(InsetFrame.xMax-3-InsetWidth,InsetFrame.y+3,InsetWidth,InsetFrame.height-6);

        void MeasureFieldInset()
        {
            bool survey=play.Mode==Tool.Select;
            if (OpenPanel!=Action.Ground || play.House!=null || !survey && !play.PickingPoint) return;
            chart=FieldInset;
            fieldPanels.Add(InsetFrame);
        }

        void MeasureChart()
        {
            if (SupplyOpen) { MeasureSupply(); return; }
            float top=MapHeader+36;
            float big=Mathf.Min(w-Side-28,(h-top-38)/.8f);
            chart=new Rect((w-Side-big)*.5f,top+(h-top-38-big*.8f)*.5f,big,big*.8f);
        }

        void CloseMap(Rect r) => StationButton(r,"×   Esc",Action.Chart,0,paper,"Return to the field   M or Esc");

        void ChartHeader()
        {
            var frame=new Rect(chart.x-7,chart.y-35,chart.width+14,chart.height+42);
            var tabs=new Rect(frame.center.x-138,frame.y+2,276,31);
            var overview=new Rect(frame.xMax-132,frame.y+3,34,29);
            PanelPlate(frame,fieldTint);
            Icon(28,frame.x+12,frame.y+9,17,quiet);
            Text(ChartTitle,frame.x+36,tabs.center.y,15,white,Type.Heavy,max:tabs.x-frame.x-46);
            LayerTabs(tabs);
            ToolIcon(overview,18,Action.Overview,ZoomedDistrict?"Fit whole map   `":"Zoom to district   `");
            CloseMap(new Rect(frame.xMax-94,frame.y+3,88,29));

            // A measured length, independent of the window and HUD scale.
            float scale=chart.width/DistrictWindow.width;
            float space=Mathf.Min(72,overview.x-tabs.xMax-12)/scale;
            int metres=space>=50?50:space>=20?20:space>=10?10:5;
            float length=metres*scale;
            float x=(tabs.xMax+overview.x-length)*.5f,y=frame.y+26;
            Text(Metres(metres),x+length*.5f,y-12,14,paper,Type.Heavy,Align.Center);
            Block(x,y,length,1.5f,quiet);
            Block(x,y-4,1.5f,4,quiet);
            Block(x+length-1.5f,y-4,1.5f,4,quiet);
        }

        void ChartGrid()
        {
            // Leave the small survey uninterrupted. On the district chart
            // the two margins read the pointer, or the view when off the map.
            const int rows=6;
            var origin=MapPoint(new Vector2(0,Game.Map.Height));
            var extent=MapPoint(new Vector2(Game.Map.Width,0))-origin;
            float dx=extent.x/columns.Length,dy=extent.y/rows;
            var reference=chart.Contains(mouse) ? mouse : ZoomedDistrict ? chart.center : MapPoint(play.Rig.Focus);
            int column=Mathf.FloorToInt((reference.x-origin.x)/dx);
            int row=Mathf.FloorToInt((reference.y-origin.y)/dy);
            var line=Fade(paper,.28f);
            float pixel=1/Scale;
            Shade(new Rect(chart.x,chart.y,chart.width,36),ground,Fade(ground,0),true);
            Shade(new Rect(chart.x,chart.y,36,chart.height),ground,Fade(ground,0));
            for (int i=0;i<columns.Length;i++)
            {
                float x=origin.x+i*dx;
                if (i>0 && x>=chart.x+4 && x<=chart.xMax-4)
                {
                    Block(x,chart.y,pixel,7,line);
                    Block(x,chart.yMax-7,pixel,7,line);
                    for (int j=1;j<rows;j++)
                    {
                        float y=origin.y+j*dy;
                        if (y<chart.y+4 || y>chart.yMax-4) continue;
                        Block(x-4,y,8,pixel,line);
                        Block(x,y-4,pixel,8,line);
                    }
                }
                float left=Mathf.Max(x,chart.x),right=Mathf.Min(x+dx,chart.xMax);
                if (right-left>=38) Text(columns[i],(left+right)*.5f,chart.y+11,15,i==column?amber:paper,Type.Heavy,Align.Center);
            }
            for (int i=0;i<rows;i++)
            {
                float y=origin.y+i*dy;
                if (i>0 && y>=chart.y && y<chart.yMax)
                {
                    Block(chart.x,y,7,pixel,line);
                    Block(chart.xMax-7,y,7,pixel,line);
                }
                float top=Mathf.Max(y,chart.y),bottom=Mathf.Min(y+dy,chart.yMax);
                if (bottom-top>=38) Text(Number(i+1),chart.x+11,(top+bottom)*.5f,15,i==row?amber:paper,Type.Heavy,Align.Center);
            }
        }

        // Interleave site indices across rivals, skipping our own slot. In a duel the ID is the site index.
        int RivalCount => Game.Armies.Count-1;
        Force RivalAt(int slot) => Game.Armies[slot<MatchRules.IndexOf(Game.Viewer) ? slot : slot+1];
        static int RivalSlot(int side,int viewer)
        {
            int slot=MatchRules.IndexOf(side);
            return slot<MatchRules.IndexOf(viewer) ? slot : slot-1;
        }
        internal int EnemySiteId(Force enemy,int index) => index*RivalCount+RivalSlot(enemy.Side,Game.Viewer);
        internal Site EnemySite(int id) => RivalAt(id%RivalCount).Sites[id/RivalCount];

        string RivalSiteName(Site site,int index) => Game.Rules.TeamCount>2 && index!=0
            ? Join(MatchRules.TeamName(site.Side)," / ",site.Name) : site.Name;

        void ChartContactHint(Vector2 p,int key)
        {
            if (Game.Rules.TeamCount<=2 || (p-mouse).sqrMagnitude>=36 || !play.View.InSight.Contains(key)) return;
            int side=Game.ContactSide(key);
            if (side!=0) hint=MatchRules.TeamName(side);
        }

        Rect ChartInterior => new(chart.x+24,chart.y+24,chart.width-26,chart.height-26);

        void StreetDetail()
        {
            if (hover.action!=Action.Map || !chart.Contains(mouse) || chart.width/DistrictWindow.width<=1.8f) return;
            var b=Game.Map.StructureAt(ToMap(play.Pointer),0);
            if (b==null || !ShowChartBuilding(b)) return;
            var last=MapPoint(b.Corner(3));
            for (int i=0;i<4;i++)
            {
                var next=MapPoint(b.Corner(i));
                if (SpanIn(chart,last,next,out var a,out var end)) Trace(a,end,focusGold,2);
                last=next;
            }
            var step=MapPoint(b.Door);
            if (SpanIn(chart,MapPoint(b.Doorway),step,out var from,out var to)) Trace(from,to,focusGold,2);
            if (Grow(chart,-5).Contains(step))
            {
                Dot(step,9,ink);
                Dot(step,5,focusGold);
            }
            hint=Join(b.Name,"  /  ",StructureStatus(b,Known(b)));
        }

        void Map()
        {
            if (SupplyOpen) { SupplyChart(); return; }
            if (ExpandedMap) ChartHeader();
            // Register after fieldHits so the map wins over counters below it.
            Hitbox(chart,Action.Map);
            DistrictTerrain(chart);
            if (ExpandedMap ? layer==MapLayer.Control : FieldLayer==MapLayer.Control || TerritoryOpacity>0)
                ControlOverlay();
            if (ZoomedDistrict) StreetDetail();
            if (ExpandedMap) ChartGrid();
            if (ExpandedMap && layer==MapLayer.Field) RadioRings(true);
            if (FieldLayer==MapLayer.Supply)
                foreach (var group in Units)
                    if (Game.SupplyFor(group) is SupplyLine line)
                        RouteStroke(line.Source.Position,line.Destination?.Position??line.Target.Position,line.Destination?.Priority==Urgency.Paused?quiet:amber);
            if (play.Mode==Tool.Build) ConstructionAreas();
            if (ExpandedMap && layer==MapLayer.Control && chart.Contains(mouse))
            {
                float radius=InspectReach*chart.width/DistrictWindow.width;
                if (radius<120) ChartRing(ToMap(play.Pointer),InspectReach,Fade(white,.78f),true);
                else
                {
                    // At street scale mark the sampled perimeter without crossing every road.
                    for (int i=0;i<16;i++)
                    {
                        float angle=i*(Mathf.PI/8);
                        var direction=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                        var p=mouse+direction*radius;
                        var half=Vector2.Perpendicular(direction)*6;
                        ChartStroke(p-half,p+half,2,Fade(white,.72f));
                    }
                }
            }
            if (ExpandedMap) Viewport();
            var north=chart.min+new Vector2(11,11);
            if (!ExpandedMap) Dot(north,17,Fade(ink,.84f));
            Icon(24,north.x-6,north.y-6,12,white);
            // The inset draws inside a reserved field panel. Its labels only
            // compete with other inset labels, then field tooltips resume.
            if (ExpandedMap) ClearReservations();
            else insetStart=reserved.Count;
            var inside=ChartInterior;
            if (ExpandedMap && layer!=MapLayer.Field)
            {
                ControlMarkers(inside);
                PaintLabels();
                return;
            }
            foreach(var cut in Game.Map.Cuts) ChartStroke(MapPoint(cut.a),MapPoint(cut.b),ExpandedMap?4:1.8f,ink);
            foreach(var line in Game.Map.Defences)
                ChartStroke(MapPoint(line.a),MapPoint(line.b),ExpandedMap?3:1.4f,line.type==Works.Wire?Fade(paper,.8f):line.type==Works.TankTraps?quiet:amber);
            HudPhone();
            foreach (var lane in Game.Passages)
                if (lane.side==Game.Viewer) ChartStroke(MapPoint(lane.at-lane.along*3),MapPoint(lane.at+lane.along*3),ExpandedMap?4:2,calm);
            foreach(var b in Buildings)
            {
                // The survey already shows the district's roofs. Mark new
                // structures and reported changes of control above that ink.
                if (!ShowChartBuilding(b) || b.BuiltBy==0 && !Occupied(b)) continue;
                var known=Known(b);
                var p=MapPoint(b.Center);
                if (!chart.Contains(p)) continue;
                float size=ExpandedMap?7:4.5f;
                Paint(new Rect(p.x-size*.5f-1,p.y-size*.5f-1,size+2,size+2),ink);
                var tint=known.entry.Active?amber:known.side>0?territoryFriendly:known.side<0?territoryEnemy:quiet;
                Paint(new Rect(p.x-size*.5f,p.y-size*.5f,size,size),tint);
            }
            var depot=Game.Own.Depot;
            for(int i=0;i<Game.Sites.Count;++i)
            {
                var site=Game.Sites[i];
                if (!play.View.ShowsSite(site)) continue;
                if (!site.Lost && site.Run is SupplyRun run) DrawDelivery(site,run);
                var p=MapPoint(site.Position);
                if (!chart.Contains(p)) continue;
                bool muster=site.Type==Works.ForwardBase && !site.Lost;
                var color=site.Type==Works.Clinic?calm:site==depot?amber:territoryFriendly;
                var badge=ChartSite(p,site,site.Lost,color);
                if (!site.Lost && site.Run is {Idle:false} trip && Game.Own.SupplyRoot!=null &&
                    (FieldLayer==MapLayer.Supply || badge.Contains(mouse)))
                    MapPath(trip.Road,1.35f,trip.Linked?calm:amber);
                if (!site.Lost && site.Node && Site.LowSupply(Game.ReportedStores(site),site.Goal))
                    Block(badge.x,badge.yMax-3,badge.width,3,focusGold);
                if(muster)
                {
                    bool hot=Hitbox(badge,Action.Base,null,i);
                    if (hot) hint=Join(site.Name,"  /  ",StockReport(site),BaseHint(i));
                }
                else if (!site.Lost && site.Type==Works.Outpost)
                    Hitbox(badge,Action.Outpost,"Manage automatic outpost teams",i);
                else if (!site.Lost && site.Type==Works.Clinic)
                    Hitbox(badge,Action.Care,"View patients and request medics",i);
                else if (Hitbox(badge,Action.LocateBase,null,i))
                    hint=site.Lost ? Join(site.Name," (lost)") : site.Node ? Join(site.Name,"  /  ",StockReport(site)) : site.Name;
            }
            // Enemy buildings use the same visibility as the field.
            for (int r=0;r<RivalCount;r++)
            {
                var enemy=RivalAt(r);
                if (play.View.RevealEnemies) RivalTraffic(enemy);
                for (int i=0;i<enemy.Sites.Count;i++)
                {
                    var site=enemy.Sites[i];
                    if (!play.View.ShowsSite(site)) continue;
                    var p=MapPoint(site.Position);
                    if (!chart.Contains(p)) continue;
                    bool taken=play.View.RivalSiteTaken(enemy,i);
                    var badge=ChartSite(p,site,taken,OwnerTint(enemy.Side));
                    if (Hitbox(badge,Action.Enemy,null,EnemySiteId(enemy,i)))
                        hint=Join("Enemy ",RivalSiteName(site,i),taken?" (taken)":Join(" / ",SiteAction(site)));
                }
            }
            foreach(var job in Game.WorksInProgress)
            {
                if(job.Line) MapPath(job.Path,ExpandedMap?2.6f:1.3f,amber,job.Type==Works.Trench?job.Dug:0);
                else if (DistrictWindow.Contains(job.Start)) Dot(MapPoint(job.Start),ExpandedMap?9:6,amber,true);
            }
            if (Game.Inbound.OnMap) Vehicle(MapPoint(Game.Inbound.Position),null);
            if(Game.HasRally && DistrictWindow.Contains(Game.Rally))
            {
                var p=MapPoint(Game.Rally);
                Icon(20,p.x-1,p.y-14,15,amber);
            }
            foreach (var flag in Game.OwnDesk.WhiteFlags)
            {
                var at=MapPoint(flag.point);
                if (!chart.Contains(at)) continue;
                Dot(at,18,ink);
                Icon(20,at.x-7,at.y-7,14,white);
                if ((at-mouse).sqrMagnitude<81) hint="Enemy surrendered";
            }
            foreach(var g in Units)
            {
                if (!OnMap(g)) continue;
                bool picked=CounterPicked(g.Id);
                bool inspect=ExpandedMap && hover==(Action.Group,g.Id);
                Vector2 p=MapPoint(g.Position);
                if (g.ActiveOrder && (picked || inspect))
                {
                    var last=p;
                    foreach(var point in g.Course)
                    {
                        Vector2 q=MapPoint(point);
                        if (SpanIn(chart,last,q,out var start,out var end))
                        {
                            Stroke(start,end,3,shadow);
                            Stroke(start,end,1.65f,g.Pending?amber:friendlyMark);
                        }
                        last=q;
                    }
                    if (!ExpandedMap && g.Course.Count>0) Dot(last,9,white,true);
                }
                if (picked && !ShowSupport(g) && Profile.Indirect(g.Role) && Game.MissionPoint(g) is Vector2 target)
                {
                    var mark=MapPoint(target);
                    ChartStroke(p,mark,3,shadow);
                    ChartStroke(p,mark,1.5f,amber);
                    if (chart.Contains(mark)) TargetMark(mark,amber,14);
                }
                if (g.Role==Role.Drone && !(picked && ShowSupport(g)) && (picked || ExpandedMap) && Game.DronePose(g,1,out var drone))
                {
                    var air=MapPoint(drone.Ground());
                    if (picked && g.Scouting) ChartRing(drone.Ground(),VehicleLibrary.DroneRadius,Fade(ice,.8f));
                    if (picked) ChartStroke(p,air,1,Fade(ice,.52f));
                    if (chart.Contains(air) && (picked || (air-p).sqrMagnitude>144))
                    {
                        Dot(air,15,ink);
                        Icon(Insignia(g),air.x-6,air.y-6,12,g.Scouting?ice:amber);
                        if (ExpandedMap) reserved.Add(new Rect(air.x-8,air.y-8,16,16));
                    }
                }
                if (!chart.Contains(p)) continue;
                var tint=g.Party>=0?amber:picked || inspect?white:territoryFriendly;
                float size=picked || inspect?10:ExpandedMap?7:5;
                if (g.Stats.Human)
                {
                    Dot(p,size+3,ink);
                    Dot(p,size,tint);
                }
                else
                {
                    var vehicle=new Rect(p.x-size*.5f,p.y-size*.5f,size,size);
                    Paint(Grow(vehicle,1.5f),ink);
                    Paint(vehicle,tint);
                }
                if (!ExpandedMap) continue;
                if (picked || inspect) Dot(p,16,focusGold,true);
                var rect=new Rect(p.x-8,p.y-8,16,16);
                reserved.Add(rect);
                if (Hitbox(rect,Action.Group,null,g.Id)) hint=OrderInfo(g);
            }
            foreach(var contact in play.Picture.Values)
            {
                if (!play.View.ContactPoint(contact,out var point,out bool live)) continue;
                Vector2 p=MapPoint(point);
                if (!chart.Contains(p)) continue;
                Dot(p,11,ink);
                Dot(p,8,ContactTint(contact.Key,territoryEnemy),!live && Game.Ticks-contact.At>130);
                ChartContactHint(p,contact.Key);
            }
            foreach (var mark in memberMarks)
            {
                var p=MapPoint(mark.point.Ground());
                if (!chart.Contains(p)) continue;
                if (!mark.apart)
                {
                    // At sidebar scale the tight formation is already a single dot.
                    if (!ExpandedMap) continue;
                    Dot(p,6,ink);
                    Dot(p,4,white);
                    continue;
                }
                float size=ExpandedMap?13:9;
                p.x=Mathf.Clamp(p.x,chart.x+size/2,chart.xMax-size/2);
                p.y=Mathf.Clamp(p.y,chart.y+size/2,chart.yMax-size/2);
                DetachedMark(p,size,mark.picked);
                if (ExpandedMap) reserved.Add(new Rect(p.x-7,p.y-7,14,14));
                if ((p-mouse).sqrMagnitude<49) MemberHint(mark.group,mark.index);
            }
            // At inset scale the home badge can cover the entire view.
            if (!ExpandedMap) Viewport();
            SupportOverlay(true);
            if (DistrictOpen) HudCapture();
            if (play.Mode==Tool.Select) OrderedTarget(true);
            if (Game.Towns.Count>0) TownMarkers(inside,true);
            if (!ExpandedMap)
            {
                reserved.RemoveRange(insetStart,reserved.Count-insetStart);
                insetStart=-1;
                return;
            }
            // The roster keeps stacked units selectable. Only one call sign needs a leader line.
            Group focus=play.First;
            foreach (var g in Units)
            {
                if (!OnMap(g)) continue;
                bool inspect=hover==(Action.Group,g.Id);
                if (inspect) focus=g;
                if ((inspect || CounterPicked(g.Id)) && g.ActiveOrder && g.Course.Count>0)
                    Destination(MapPoint(g.Course[g.Course.Count-1]),g,chart,CounterPicked(g.Id));
            }
            if (focus!=null && OnMap(focus))
                Marker(MapPoint(focus.Position),focus.Call,null,Insignia(focus),white,Action.Group,focus.Id,inside,ChartKey|focus.Id,true);
            PaintLabels();
        }

        void DrawDelivery(Site site,SupplyRun run)
        {
            var vehicle=MapPoint(run.Position);
            if (!chart.Contains(vehicle)) return;
            Vehicle(vehicle,run);
            if ((vehicle-mouse).sqrMagnitude<81)
                hint=Join(site.Name,"  /  ",FreightLabel(site),run.Loaded && run.Cargo>0 && run.State!=Freight.Unloading ?
                    Phrase("  /  {0} stores on board",run.Cargo) : null);
        }

        Rect ChartSite(Vector2 p,Site site,bool lost,Color32 tint)
        {
            var badge=new Rect(p.x-8,p.y-8,16,16);
            reserved.Add(badge);
            Paint(badge,Fade(ink,.9f));
            Icon(lost?15:Glyph(site.Type),p.x-7,p.y-7,14,lost?quiet:tint);
            return badge;
        }

        void TargetMark(Vector2 center,Color32 tint,float diameter)
        {
            Dot(center,diameter+3,ink,true);
            Dot(center,diameter,tint,true);
            Dot(center,4,tint);
        }

        void MapPath(List<Vector2> path,float width,Color32 tint,float skip=0)
        {
            for (int i=1;i<path.Count;i++)
            {
                var a=path[i-1];
                var b=path[i];
                if (skip>0)
                {
                    float length=Vector2.Distance(a,b);
                    if (skip>=length) { skip-=length; continue; }
                    a=Vector2.Lerp(a,b,skip/length);
                    skip=0;
                }
                ChartStroke(MapPoint(a),MapPoint(b),width,tint);
            }
        }

        string StockReport(Site site)
        {
            int stores=Game.ReportedStores(site);
            if (site==Game.Sites[0]) return Phrase("{0} stores",stores);
            if (stores<0) return "Stock not reported";
            return Join(Pair(stores,site.Goal)," stores  /  ",ReportLabel(site.ReportedAt));
        }

        (string status,Color32 tint) SiteLabel(Site site,bool supply)
        {
            if (site.Lost) return (site.Capture>0 && site.Capture<1 ?
                Phrase("{0}% reclaimed",Mathf.Min(99,Mathf.RoundToInt((1-site.Capture)*100))) : "Lost",accent);
            if (site.Capture>0) return (Phrase("{0}% overrun",Mathf.Min(99,Mathf.RoundToInt(site.Capture*100))),accent);
            if (!site.Node) return (null,site.Type==Works.Clinic?calm:ice);
            bool home=site==Game.Sites[0];
            if (home && !supply) return (null,ice);
            int stock=Game.ReportedStores(site);
            string status=home?Phrase("{0} stores",stock):
                Join(stock<0?"Awaiting report":Pair(stock,site.Goal),stock<0?null:" stores",
                    site.Priority==Urgency.Paused?" / paused":null,Game.RadioCut(site)?" / radio cut":null);
            if (stock<0 || site.Priority==Urgency.Paused) return (status,quiet);
            bool low=Site.LowSupply(stock,site.Goal);
            return (status,supply ? (low?accent:calm) : (low?amber:ice));
        }

        string InboundName => Phrase("Truck {0}",Game.Inbound.Truck);
        Color32 InboundTint => Game.Sites[0].Lost ? quiet : Game.Inbound.Blocked ? accent : amber;
        string InboundLabel() => DeliveryTiming.hold ?? (Game.Inbound.State==Freight.Homebound ?
            Game.Inbound.Activity : Join(Game.Inbound.Activity,Phrase(" / {0}s",Game.Inbound.Remaining)));

        string FreightLabel(Site site)
        {
            var run=site.Run;
            if (Game.Own.SupplyRoot==null) return run.Wrecked ? "Truck lost / No active FOB" : "No active FOB";
            if (run.Wrecked) return run.ReplacementRemaining>0 ?
                Phrase("Lost / replace in {0}s",(run.ReplacementRemaining+19)/20) : "Awaiting clear bay";
            if (run.WaitingForClearance) return "Waiting for mine clearance";
            if (run.Idle) return run.Reason ?? "Waiting for work";
            if (run.TurnedBack && run.State!=Freight.Blocked)
                return run.Fighting && run.Reason!=null ? run.Reason : "Road blocked / returning";
            return run.State switch
            {
                Freight.Outbound=>Join("To ",run.Destination?.Name ?? site.Name),
                Freight.Loading=>run.Cargo>0 ? Phrase("Loading {0} stores",run.Cargo) : "Loading",
                Freight.Unloading=>run.Cargo>0 ? Phrase("Unloading {0} stores",run.Cargo) : "Unloading",
                Freight.Homebound=>run.Source!=null ? Join("Back to ",run.Source.Name) : "Homebound",
                _=>run.Loaded ? "Blocked / loaded" : "Road blocked"
            };
        }

        string WorkLabel(Assignment job)
        {
            if (!job.Stalled)
            {
                if (!job.Excavating) return Game.ExcavatorStatus(job);
                string percent=Join(Percent(Mathf.Min(.99f,job.Progress)),Phrase("  ·  ~{0}s",Game.WorkSeconds(job)));
                if (job.Sappers!=null) return Join(percent,Phrase(" · {0} digging",job.Helpers));
                return job.Helpers>0 ? Join(percent,Phrase(" · {0} helping",job.Helpers)) : percent;
            }
            string reason=job.Contested ? "Contested" : job.Building!=null ? "Move closer" : "Base offline";
            return Join(reason,Phrase(" · Cancels in {0}s",Mathf.CeilToInt((job.CancelAt-Game.Ticks)*Skirmish.Step)));
        }

        // A bright cab gives the heading; a hollow bed marks an empty return.
        // The map stays north up even when the distant field rotates.
        void RivalTraffic(Force enemy)
        {
            void Truck(Vector2 position,SupplyRun run)
            {
                var p=SupplyOpen ? OnSupplyMap(position) : MapPoint(position);
                if (!SupplyOpen || Grow(NetworkBounds,-7).Contains(p)) Vehicle(p,run,rival:enemy);
            }
            var arrival=enemy.Inbound;
            if (arrival.OnMap) Truck(arrival.Position,null);
            foreach (var site in enemy.Sites)
                if (site.Run!=null && !site.Lost && play.View.ShowsSite(site)) Truck(site.Run.Position,site.Run);
        }

        void Vehicle(Vector2 p,SupplyRun run,bool field=false,Force rival=null)
        {
            if (!field && ZoomedDistrict && !chart.Contains(p)) return;
            if (run?.Wrecked==true)
            {
                Dot(p,10,ink);
                Stroke(p-new Vector2(3,3),p+new Vector2(3,3),2,accent);
                Stroke(p-new Vector2(3,-3),p+new Vector2(3,-3),2,accent);
                return;
            }
            var owner=rival ?? Game.Own;
            var face=run?.Facing ?? owner.Inbound.Direction;
            var along=field ? new Vector2(Vector2.Dot(face,play.Rig.Right),-Vector2.Dot(face,play.Rig.North)) :
                new Vector2(face.x,-face.y);
            // The main convoy follows the delivery clock and has no site run.
            bool waiting=run==null ? owner.Sites[0].Lost : run.Idle || owner.SupplyRoot==null;
            var tint=rival!=null ? OpponentTint(rival.Side,Game.Viewer,accent) : run==null ? InboundTint :
                waiting ? quiet : run.State==Freight.Blocked ? accent : amber;
            if (rival==null && !field && run==null && (p-mouse).sqrMagnitude<81)
                hint=Join(InboundName," / ",InboundLabel());
            if (rival!=null && Game.Rules.TeamCount>2 && (p-mouse).sqrMagnitude<81)
                hint=MatchRules.TeamName(rival.Side);
            Stroke(p-along*5,p+along*5,7,ink);
            Stroke(p-along*4,p+along*4,5,tint);
            if (!(run?.Loaded ?? owner.Inbound.Loaded)) Stroke(p-along*3,p+along,3,ink);
            Stroke(p+along*2,p+along*4,3,waiting?ink:paper);
        }

        void Viewport()
        {
            // Clip the rotated footprint to the district. Clamping individual
            // corners would move the visible crossings when panning off a bank.
            var input=footprint;
            var output=clipping;
            var field=FieldViewport;
            input[0]=MapPoint(play.Rig.ViewCorner(field.min));
            input[1]=MapPoint(play.Rig.ViewCorner(new Vector2(field.xMax,field.yMin)));
            input[2]=MapPoint(play.Rig.ViewCorner(field.max));
            input[3]=MapPoint(play.Rig.ViewCorner(new Vector2(field.xMin,field.yMax)));
            var front=(input[2]+input[3])*.5f;
            // Keep the outline at overview zoom without whitening the entire district.
            float coverage=(input[1]-input[0]).magnitude*(input[3]-input[0]).magnitude/(chart.width*chart.height);
            float fill=.045f*Mathf.Clamp01(1-2*coverage);
            int count=4;
            for (int edge=0;edge<4;edge++)
            {
                int axis=edge%2;
                float bound=edge<2 ? chart.min[axis] : chart.max[axis];
                var a=input[count-1];
                int n=0;
                for(int i=0;i<count;i++)
                {
                    var b=input[i];
                    bool from=edge<2 ? a[axis]>=bound : a[axis]<=bound;
                    bool to=edge<2 ? b[axis]>=bound : b[axis]<=bound;
                    if (from!=to) output[n++]=Vector2.Lerp(a,b,(bound-a[axis])/(b[axis]-a[axis]));
                    if (to) output[n++]=b;
                    a=b;
                }
                if (n<3) return;
                count=n;
                (input,output)=(output,input);
            }
            float weight=Mathf.Max(1.6f,1/Scale);
            for(int i=0;i<count;i++)
            {
                var a=input[i];
                var b=input[(i+1)%count];
                if (fill>0 && i>0 && i<count-1) Quad(input[0],a,b,b,Fade(white,fill),default);
                if (ZoomedDistrict) Stroke(a,b,weight,Fade(white,.42f));
                else Trace(a,b,white,weight);
            }
            // Only the real top edge carries the heading, never a clipped bank.
            float size=ExpandedMap ? 9 : 6;
            var forward=play.Rig.North;
            var direction=new Vector2(forward.x,-forward.y);
            if (Grow(chart,-size-3).Contains(front)) ArrowHead(front+direction*size,direction,white,size);
        }

        // The HUD has already measured this draw's drawer. Point marks need
        // an exposed anchor. Lines still need both untrimmed endpoints.
        Rect FieldArea => new Rect(0,0,w-Side,h);
        bool OnField(Vector2 p)
        {
            if (!Grow(FieldArea,-2).Contains(p)) return false;
            foreach (var panel in fieldPanels) if (panel.Contains(p)) return false;
            return true;
        }
        bool Project(Vector3 pos,out Vector2 screen) => Place(pos,out screen) && OnField(screen);

        readonly List<Rect> fieldPanels=new(8);
        readonly Dictionary<(int x,int y),int> reservedCells=new(128);
        readonly List<(Rect box,int next)> reservedEntries=new(256);
        int indexedRects,insetStart=-1;

        void ClearReservations()
        {
            reserved.Clear();
            reservedCells.Clear();
            reservedEntries.Clear();
            indexedRects=0;
            insetStart=-1;
        }

        bool Clear(Rect box,bool panelsOnly=false)
        {
            if (panelsOnly || insetStart>=0 || reserved.Count<=24)
            {
                var obstacles=panelsOnly ? fieldPanels : reserved;
                int first=panelsOnly || insetStart<0 ? 0 : insetStart;
                for (int i=first;i<obstacles.Count;i++) if (obstacles[i].Overlaps(box)) return false;
                return true;
            }

            // Markers append during placement. Index only new reservations.
            const int cell=80;
            while (indexedRects<reserved.Count)
            {
                var r=reserved[indexedRects++];
                for (int y=(int)r.y/cell;y<=(int)r.yMax/cell;y++)
                for (int x=(int)r.x/cell;x<=(int)r.xMax/cell;x++)
                {
                    reservedCells.TryGetValue((x,y),out int head);
                    reservedEntries.Add((r,head));
                    reservedCells[(x,y)]=reservedEntries.Count;
                }
            }
            for (int y=(int)box.y/cell;y<=(int)box.yMax/cell;y++)
            for (int x=(int)box.x/cell;x<=(int)box.xMax/cell;x++)
            {
                if (!reservedCells.TryGetValue((x,y),out int head)) continue;
                while (head!=0)
                {
                    var entry=reservedEntries[head-1];
                    if (entry.box.Overlaps(box)) return false;
                    head=entry.next;
                }
            }
            return true;
        }

        // Match the destination to the same numbered unit in the roster. A
        // grid square alone is ambiguous when several units share a sector.
        void Destination(Vector2 point,Group g,Rect bounds,bool picked)
        {
            if (ZoomedDistrict && !bounds.Contains(point)) return;
            var tint=g.Pending ? amber : picked ? white : calm;
            for (int i=0;i<=8;i++)
            {
                float angle=i*Mathf.PI/4;
                var pin=i==0 ? point : point+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*32;
                var r=new Rect(pin.x-12,pin.y-12,24,24);
                if (!bounds.Contains(r.min) || !bounds.Contains(r.max) || !Clear(r)) continue;
                if (i!=0) Stroke(point,pin,1.35f,tint);
                reserved.Add(r);
                Dot(pin,23,ink);
                Dot(pin,22,tint,true);
                Text(g.Number,pin.x,pin.y,14,white,Type.Heavy,Align.Center);
                if (r.Contains(mouse)) hint=OrderInfo(g);
                return;
            }
            Dot(point,9,tint,true);
        }

        static bool ClipAxis(float start,float step,float limit,ref float first,ref float last,float pad=4)
        {
            if (step==0) return start>=-pad && start<=limit+pad;
            float a=(-pad-start)/step, b=(limit+pad-start)/step;
            first=Mathf.Max(first,Mathf.Min(a,b));
            last=Mathf.Min(last,Mathf.Max(a,b));
            return first<=last;
        }

        bool OnMap(Group g) => !g.Safe && g.Riding==null && g.ReportedAt>=0 && !g.Archived(Game.Ticks);
        internal bool CanMark(Group g) => OnMap(g) && g.Id<play.View.VisibleGroups;
        internal bool ShowWideOrder(Group g) => play.Hovered==g || g.Pending || Game.Ticks-g.OrderedAt<60;

        void WideOrder(Group g,Rect bounds,bool picked)
        {
            if (!FieldMarks.HasRoute(g)) return;
            bool focused=picked || play.Hovered==g;
            var tint=g.Pending?amber:focused?white:calm;
            Place(play.View.Anchor(g),out var a);
            var field=FieldArea;
            field.yMin=roster.yMax;
            bool visible=false;
            foreach (var point in g.Course)
            {
                visible=Place(point.World(Game.Map.Elevation(point)),out var b);
                if (SpanIn(field,a,b,out var from,out var to))
                {
                    var delta=to-from;
                    float length=delta.magnitude;
                    if (length>Vector2.kEpsilon && float.IsFinite(length))
                    {
                        var step=delta/length;
                        Stroke(from,to,focused?4.6f:3.7f,shadow);
                        // Keep the dash phase anchored to the unclipped course.
                        float start=-Mathf.Repeat(Vector2.Dot(from-a,step),15);
                        for (float d=start;vertexCount<MaxVertices && d<length;d+=15)
                        {
                            if (d+10>0) Stroke(from+Mathf.Max(d,0)*step,from+Mathf.Min(d+10,length)*step,focused?2.7f:2,tint);
                        }
                    }
                }
                a=b;
            }
            if (visible && OnField(a)) Destination(a,g,bounds,picked);
        }

        // A label keeps the place it had last frame while that place is clear
        // and moves only when truly blocked, easing there; it returns home
        // (above its point) once home has been clear for a moment. Labels are
        // keyed by kind and id so the place survives from frame to frame.
        struct Slot { public int Index, Frame, Hops, Preferred; public Vector2 Offset, Velocity, Target, Attach; public float Home, Obstructed; public bool Placed, Drawn; }
        readonly Dictionary<int,Slot> slots=new Dictionary<int,Slot>(256);
        readonly List<int> expiredSlots=new(256);
        void TrimSlots()
        {
            if (slots.Count<256 || (labelFrame&31)!=0) return;
            expiredSlots.Clear();
            foreach (var pair in slots)
                if (pair.Value.Frame<labelFrame-1) expiredSlots.Add(pair.Key);
            foreach (int key in expiredSlots) slots.Remove(key);
        }
        const int GroupKey=1<<16, ChartKey=2<<16, SiteKey=3<<16, SupplyKey=4<<16, EnemySiteKey=5<<16, ConvoyKey=6<<16,
            RallyKey=7<<16, StructureKey=8<<16, JobKey=int.MinValue;

        Rect Candidate(int attempt,Vector2 point,float length,float height,float rise,Rect bounds)
        {
            int row=attempt/4;
            int sign=attempt%2==0 ? 1 : -1;
            int side=attempt%4<2 ? 1 : -1;
            float cx=point.x + (attempt==0?0:side*(length*.5f+12+(row/5)*length));
            float cy=attempt==0 ? point.y-rise-height*.5f : point.y + sign*(21+height*.5f+(row%5)*(height+5));
            return new Rect(Mathf.Clamp(cx-length/2,bounds.x,bounds.xMax-length),
                Mathf.Clamp(cy-height/2,bounds.y,bounds.yMax-height),length,height);
        }

        const float BadgeWidth=26, LabelHitAlpha=.5f, MarkerWidth=190;
        const float ReportHeight=39, ReportStep=16, ReportPadding=14;
        float MarkerTextSize => ExpandedMap ? Mathf.Clamp(9/Scale,14,16) : 14;

        // Keep the complete report for hover. Break the field copy between facts,
        // never inside a count such as "8/12 held". Cache only reports that wrap.
        readonly List<(int start,int length)> reportBreaks=new(64);
        readonly Dictionary<(string,float),((int first,int count) rows,float width)> reportRows=new();
        ((int first,int count) rows,float width) ReportRows(string text,float size)
        {
            if (reportRows.TryGetValue((text,size),out var layout)) return layout;
            System.ReadOnlySpan<char> source=text;
            int first=reportBreaks.Count;
            int start=0,split=-1;
            for (int i=1;i<=text.Length;i++)
            {
                if (i<text.Length && text[i]!=',' && !(text[i]=='/' && text[i-1]==' ')) continue;
                if (split>start && SpanLength(source.Slice(start,i-start),size)>MarkerWidth-ReportPadding)
                {
                    int end=split;
                    while (end>start && char.IsWhiteSpace(text[end-1])) --end;
                    reportBreaks.Add((start,end-start));
                    start=split+1;
                    while (start<i && text[start]==' ') ++start;
                }
                split=i;
            }
            reportBreaks.Add((start,text.Length-start));
            float width=0;
            for (int i=first;i<reportBreaks.Count;i++)
            {
                var row=reportBreaks[i];
                width=Mathf.Max(width,SpanLength(source.Slice(row.start,row.length),size));
            }
            layout=((first,reportBreaks.Count-first),width);
            reportRows.Add((text,size),layout);
            return layout;
        }

        bool Marker(Vector2 point,string title,string status,int icon,Color32 tint,Action action,int id,
                    Rect bounds,int key,bool onChart=false,float rise=16,float alpha=1,HostLine? host=null,bool buildingReport=false,
                    Assignment line=null)
        {
            if (alpha<=.01f || onChart && ZoomedDistrict && !chart.Contains(point)) return false;
            string number=action==Action.Unit || (action==Action.Group && onChart) ? Game.OwnGroups[id].Number : null;
            bool tall=status!=null;
            float offset=number!=null?22:0;
            // Wide enough for the longer line, so text keeps its size.
            float minimum=tall?111:92;
            float size=MarkerTextSize;
            (int first,int count) rows=default;
            float report=tall ? Length(status,size) : 0;
            // Keep near fits on one line, including the compact "No report" badge.
            if ((buildingReport || host!=null) && report>MarkerWidth) (rows,report)=ReportRows(status,size);
            // Keep quiet units and sites identifiable without a repeated nameplate.
            bool badge=!onChart && !tall && FieldLayer==MapLayer.Field &&
                (action==Action.Unit && !CounterPicked(id) ||
                 action is Action.Base or Action.Care or Action.Outpost);
            float length=badge ? BadgeWidth : Mathf.Clamp(Mathf.Max(Length(title,size,Type.Heavy)+33,report+16)+offset,minimum,MarkerWidth);
            float height=tall?ReportHeight:24;
            if (rows.count>1) height+=(rows.count-1)*ReportStep;
            slots.TryGetValue(key,out var slot);
            bool fresh=slot.Frame<labelFrame-1 || !slot.Placed;
            if (line!=null)
            {
                // Follow the advancing face without gliding the label across a bend.
                if (fresh) slot.Index=1;
                if (!LineLabel(line.Path,line.Plan,point,bounds,length,height,ref slot.Index,out var box))
                {
                    slots.Remove(key);
                    Dot(point,10,ink);
                    Dot(point,6,tint);
                    return false;
                }
                slot.Placed=true;
                slot.Frame=labelFrame;
                reserved.Add(Grow(box,3));
                QueueLabel(box);
                return true;
            }
            int chosen=-1;
            // Stay while the place is clear; a small overlap at the edge is tolerated.
            var current=Candidate(slot.Index,point,length,height,rise,bounds);
            // Keep moving labels in place behind panels. A visible flag needs
            // a clickable name even when a radio report covers its old slot.
            bool covered=!fresh && !onChart && !Clear(current,panelsOnly:true);
            if (covered && action!=Action.TownLabel)
            {
                slot.Frame=labelFrame;
                slot.Drawn=false;
                slots[key]=slot;
                return false;
            }
            fresh|=covered;
            bool again=!fresh && slot.Frame==labelFrame;
            bool clear=!fresh && Clear(Grow(current,-6));
            if (clear || fresh) slot.Obstructed=0;
            else if (!again) slot.Obstructed+=frameDt;
            if (again || (!fresh && (clear || slot.Obstructed<.15f && Clear(Grow(current,-10))))) chosen=slot.Index;
            else if (!fresh)
            {
                // Blocked: the free place nearest to where the label is now.
                var now=point+slot.Offset;
                float best=float.MaxValue;
                for(int attempt=0;attempt<52;attempt++)
                {
                    int penalty=attempt*2;
                    if (penalty>=best) break;
                    var candidate=Candidate(attempt,point,length,height,rise,bounds);
                    float cost=(candidate.center-now).magnitude+penalty;
                    // A margin, so the new place is not lost again a moment later.
                    if (cost<best && Clear(Grow(candidate,action==Action.Unit?22:12))) { best=cost; chosen=attempt; }
                }
            }
            // A longer building report must not turn a site that fits into a dot.
            while (chosen<0)
            {
                for(int attempt=0;attempt<52;attempt++)
                {
                    var candidate=attempt==slot.Index ? current : Candidate(attempt,point,length,height,rise,bounds);
                    if (Clear(Grow(candidate,1))) { chosen=attempt; break; }
                }
                if (chosen>=0) break;
                if (height>ReportHeight)
                {
                    // Preserve the original two hit regions in a tight gap. The
                    // complete building report is still available on hover.
                    height=ReportHeight;
                }
                else if (host!=null && length>minimum) length=minimum;
                else break;
                current=Candidate(slot.Index,point,length,height,rise,bounds);
            }
            opacity=alpha;
            if(chosen<0)
            {
                Dot(point,10,ink);
                Dot(point,6,tint);
                opacity=1;
                slot.Frame=labelFrame;
                slot.Placed=slot.Drawn=false;
                slots[key]=slot;
                return false;
            }
            // Back towards the point once a nearer place has stayed clear: after
            // 1.2 s for a label beside its unit, after a quarter second for one
            // left far out (pushed there while the view was moving).
            if (fresh || chosen!=slot.Index) slot.Home=slot.Obstructed=0;
            if (chosen>0 && !again && !fresh && chosen==slot.Index && clear)
            {
                int better=-1;
                for(int attempt=0;attempt<chosen && better<0;attempt++)
                    if (Clear(Grow(Candidate(attempt,point,length,height,rise,bounds),action==Action.Unit?22:8))) better=attempt;
                if (better>=0)
                {
                    if (better!=slot.Preferred) slot.Home=0;
                    slot.Preferred=better;
                    slot.Home+=frameDt;
                    bool moving=action==Action.Unit && Game.OwnGroups[id].EnRoute;
                    if (moving) slot.Home=0;
                    else if (slot.Home>(chosen>=8?.25f:1.2f)) { chosen=better; slot.Home=0; }
                }
                else slot.Home=0;
            }
            if (chosen==0) slot.Home=0;
            var r=chosen==slot.Index ? current : Candidate(chosen,point,length,height,rise,bounds);
            reserved.Add(new Rect(r.x-3,r.y-2,r.width+6,r.height+4));
            var target=r.center-point;
            if (fresh) { slot.Offset=target; slot.Velocity=Vector2.zero; }
            else
            {
                // In the same place the label follows its place exactly (a new
                // size, the lift above heads, the screen edge); only a change of
                // place glides.
                if (chosen==slot.Index) slot.Offset+=target-slot.Target;
                else if (!again) ++slot.Hops;
                if (frameDt>0) slot.Offset=Vector2.SmoothDamp(slot.Offset,target,ref slot.Velocity,Glide,GlideSpeed,frameDt);
            }
            if ((slot.Offset-target).sqrMagnitude<.0025f && slot.Velocity.sqrMagnitude<.01f) { slot.Offset=target; slot.Velocity=Vector2.zero; }
            slot.Index=chosen;
            slot.Placed=true;
            slot.Target=target;
            slot.Frame=labelFrame;
            var c=point+slot.Offset;
            r=new Rect(c.x-length*.5f,c.y-height*.5f,length,height);
            if (action!=Action.Unit) r=Snap(r);
            // The destination can be clear while the gliding rectangle is
            // still behind a newly opened panel. Don't draw or register it.
            if (onChart ? ZoomedDistrict && (!chart.Contains(r.min) || !chart.Contains(r.max)) : !Clear(r,panelsOnly:true))
            {
                slot.Drawn=false;
                slots[key]=slot;
                opacity=1;
                return false;
            }
            QueueLabel(r);
            return true;

            void QueueLabel(Rect box)
            {
                slot.Drawn=true;
                slot.Attach=new Vector2(Mathf.Clamp(point.x,box.x,box.xMax),Mathf.Clamp(point.y,box.y,box.yMax));
                slots[key]=slot;
                var end=new Vector2(Mathf.Clamp(point.x,box.x+6,box.xMax-6),slot.Attach.y);
                Stroke(point,end,2.8f,shadow);
                Stroke(point,end,1.1f,tint);
                Dot(point,7,ink);
                Dot(point,4,tint);
                opacity=1;
                labels.Add((box,title,status,rows,number,icon,tint,action,id,alpha,host));
            }
        }

        void PaintLabels()
        {
            // All connector lines go down first so none can cross a unit name.
            foreach (var label in labels) PaintLabel(label.rect,label.title,label.status,label.rows,label.number,
                label.icon,label.tint,label.action,label.id,label.alpha,label.host);
            labels.Clear();
            // Pending labels refer to these offsets until their last row is painted.
            if (reportRows.Count>=CacheLimit)
            {
                reportRows.Clear();
                reportBreaks.Clear();
            }
            opacity=1;
        }

        bool LabelHit(Rect r,Action action,int id) => opacity>=LabelHitAlpha && action!=Action.Block && Hitbox(r,action,null,id);

        static string BaseHint(int id) => id==0 ? "  /  Click to inspect HQ or upgrade the convoy" :
            "  /  Click to inspect this base or order a supply truck";
        string SiteAction(Site site) => Game.Protected(site) ? "Protected headquarters" :
            "Right-click with combat infantry to capture. Support can contest.";

        void PaintLabel(Rect r,string title,string status,(int first,int count) rows,string number,int icon,Color32 tint,Action action,int id,float alpha,HostLine? host)
        {
            opacity=alpha;
            // When both orders are available the name targets the site and
            // the report underneath targets the building.
            var target=r;
            bool over=false;
            if (host is HostLine line && action==Action.Enemy)
            {
                target.height=20;
                over=LabelHit(new Rect(r.x,target.yMax,r.width,r.height-target.height),Action.Structure,line.Id);
                if (over) hint=StructureHint(Game.Structures[line.Id]);
            }
            over|=LabelHit(target,action,id);
            if (over && action==Action.Base) hint=Join(StockReport(Game.Sites[id]),BaseHint(id));
            else if (over && action==Action.Outpost)
            {
                var post=Game.Sites[id];
                hint=Join(title," / ",StockReport(post),RunnerStatus(post) is string info ?
                    Join(" / ",info) : post.Courier==null ? " / Hire a runner or request teams" : " / Runner ready");
            }
            else if (over && action==Action.Enemy && target.Contains(mouse)) hint=SiteAction(EnemySite(id));
            else if (over && action is Action.WorkSite or Action.PlanWatch)
                hint=play.CanHelp ? WorkHint : action==Action.PlanWatch ?
                    "Change the teams requested for this outpost" : "Click to inspect work, find the crew or cancel";
            else if (over && action==Action.Care) hint=CareInfo(Game.Sites[id]);
            else if (over && action==Action.SupplySite) hint=StockReport(Game.Sites[id]);
            else if (over && action==Action.SupplyUnit) hint=UnitStores(Game.OwnGroups[id]);
            else if (over && action==Action.Unit && FieldLayer==MapLayer.Supply && StockLimit(Game.OwnGroups[id])>0)
                hint=UnitStores(Game.OwnGroups[id]);
            else if (over && action==Action.Unit) hint=Join(OrderInfo(Game.OwnGroups[id]),"  /  Double-click: all of this kind on screen");
            else if (over && action==Action.Group) hint=Join(OrderInfo(Game.OwnGroups[id]),"  /  Click twice to focus");
            else if (over && action==Action.Structure) hint=StructureHint(Game.Structures[id]);
            else if (over && action==Action.TownLabel) hint=TownHint(Game.Towns[id]);
            if (r.width==BadgeWidth)
            {
                if (over) hint=hint==null ? title : Join(title,"   /   ",hint);
                Paint(r,over?raised:Fade(ink,.86f));
                Icon(icon,r.x+4,r.y+3,18,tint);
                return;
            }
            Paint(r,over?raised:Fade(ink,.9f));
            float offset=number==null?0:22, size=MarkerTextSize;
            if (ExpandedMap && action==Action.TownLabel)
            {
                TownDiamond(id,new Vector2(r.x+12,r.center.y),10);
                TownProgress(Game.Towns[id],r.x,r.yMax-2,r.width,2);
            }
            else Icon(icon,r.x+6+offset,r.y+5,14,tint);
            if (number!=null) Text(number,r.x+14,r.center.y,size,tint,Type.Heavy,Align.Center);
            Text(title,r.x+25+offset,r.y+12,size,white,Type.Heavy,max:r.width-29-offset);
            if (status==null) return;
            bool compact=rows.count>1 && r.height==ReportHeight;
            if (compact && over && action is Action.Structure or Action.Care)
                hint=hint==null ? status : Join(status,"  /  ",hint);
            int count=compact ? 1 : Mathf.Max(1,rows.count);
            Debug.Assert(rows.first+rows.count<=reportBreaks.Count);
            for (int i=0;i<count;i++)
            {
                System.ReadOnlySpan<char> row=status;
                if (rows.count>0)
                {
                    var part=reportBreaks[rows.first+i];
                    row=row.Slice(part.start,part.length);
                }
                TextSpan(row,r.x+8+offset,r.y+29+i*ReportStep,size,host?.Tint??tint,Type.Book,Align.Left,0,r.width-ReportPadding-offset);
            }
        }

        int labelFrame;

        void MemberHint(Group group,int index)
        {
            ref readonly var person=ref group.Reports[index];
            hint=Join(group.Call," / ",person.Name,person.Condition==Condition.Unable?" / Needs aid":" / Separated");
        }

        void DetachedMark(Vector2 p,float size,bool picked)
        {
            Dot(p,size,ink);
            Dot(p,size-2,amber,true);
            Dot(p,size*.4f,picked?white:friendlyMark);
        }

        readonly Vector2[] bearings=new Vector2[12];
        int bearingCount;

        // Intersect a ray from the camera centre with the HUD edge.
        // Shrink it to the near face of any panel in the way.
        void Bearing(Vector2 target,Group group,int index)
        {
            if (bearingCount>=bearings.Length) return;
            var centre=new Vector2(w*.5f,h*.5f);
            var dir=(target-centre).normalized;
            if (dir==Vector2.zero) return;
            float distance=Mathf.Min((centre.x-18)/Mathf.Max(.001f,Mathf.Abs(dir.x)),
                                     (centre.y-18)/Mathf.Max(.001f,Mathf.Abs(dir.y)));
            foreach (var panel in fieldPanels)
            {
                var start=centre-panel.min+Vector2.one*14;
                float enter=0,exit=distance;
                if (ClipAxis(start.x,dir.x,panel.width+28,ref enter,ref exit) &&
                    ClipAxis(start.y,dir.y,panel.height+28,ref enter,ref exit) && enter>0)
                    distance=enter;
            }
            var at=centre+dir*distance;
            for (int i=0;i<bearingCount;i++) if ((bearings[i]-at).sqrMagnitude<28*28) return;
            bearings[bearingCount++]=at;
            reserved.Add(new Rect(at.x-14,at.y-14,28,28));
            Dot(at,24,ink);
            var tip=at+dir*6;
            var wing=Vector2.Perpendicular(dir)*6;
            Stroke(at-dir*3+wing,tip,3,amber);
            Stroke(at-dir*3-wing,tip,3,amber);
            if ((at-mouse).sqrMagnitude<144) MemberHint(group,index);
        }

        void FieldMembers(Rect bounds,float bodyHalfWidth)
        {
            bearingCount=0;
            foreach (var mark in memberMarks)
            {
                var g=mark.group;
                bool focus=play.First==g && play.SelectedPerson==mark.index;
                float height=g.Reports[mark.index].Condition==Condition.Unable ? .55f : 1.92f;
                // Constant screen clearance even when a person is only a pixel tall.
                bool front=Place(mark.point+Vector3.up*height,out var at);
                at.y-=6;
                var area=new Rect(at.x-7,at.y-7,14,14);
                if (!front || !bounds.Contains(at) || !Clear(area,panelsOnly:true))
                {
                    if (mark.picked && mark.apart) Bearing(at,g,mark.index);
                    continue;
                }
                if (mark.apart)
                {
                    DetachedMark(at,mark.picked?17:13,mark.picked);
                    if ((at-mouse).sqrMagnitude<81) MemberHint(g,mark.index);
                }
                else
                {
                    float size=focus?13:Mathf.Lerp(9,6,wideness);
                    Dot(at,size,ink);
                    Dot(at,size-3,focus?amber:white);
                }
                // A label that clears the dot can still hide the soldier below it.
                if (mark.picked && bodyHalfWidth>0 && Place(mark.point,out var foot))
                    area=Rect.MinMaxRect(at.x-bodyHalfWidth,area.yMin,at.x+bodyHalfWidth,Mathf.Max(area.yMax,foot.y));
                reserved.Add(area);
            }
        }

        struct HostLine
        {
            public int Id;
            public string Status;
            public Color32 Tint;
        }

        bool OwnService(Site site) => site!=null && site.Side==Game.Viewer && !site.Lost;

        // A hidden conversion leaves the district roof visible, but an outpost is itself the site.
        bool ShowChartBuilding(Structure b) => !b.Collapsed &&
            (b.BuiltBy==0 || b.Service==null || play.View.ShowsSite(b.Service));

        bool StructureLabel(Structure b,out Vector2 top,out HostLine line)
        {
            line=default;
            top=default;
            var crew=b.BuiltBy==Game.Viewer ? Game.CrewStatus(b) : null;
            if (crew==null && b.Fortification==0 && !b.Damaged && !Occupied(b) &&
                play.HoveredStructure!=b && !play.OpenRoofs.Contains(b.Id)) return false;
            if (!Roof(b,out top)) return false;
            var known=Known(b);
            line.Id=b.Id;
            line.Status=crew ?? StructureStatus(b,known);
            line.Tint=crew!=null||known.entry.Active?amber:known.side>0?friendlyMark:known.side<0?accent:quiet;
            return true;
        }

        void ReserveFieldPanels(bool convert)
        {
            fieldPanels.Add(roster);
            if (quickRoster.width>0) fieldPanels.Add(quickRoster);
            fieldPanels.Add(fieldControls);
            MeasureFieldInset();
            if (Station!=null) fieldPanels.Add(stationPanel);
            if (card.width>0) fieldPanels.Add(card);
            if (ShowsTraining && (play.Training.Active || play.Training.Finished)) fieldPanels.Add(TrainingBounds);
            fieldPanels.Add(new Rect(objectiveBounds.x,0,objectiveBounds.width,TrafficTop));
            if (ticker.width>0) fieldPanels.Add(ticker);
            if (alertRail.width>0) fieldPanels.Add(alertRail);
            if (play.House!=null)
            {
                houseBox=MeasureHouse(convert);
                fieldPanels.Add(houseBox);
            }
            reserved.AddRange(fieldPanels);
            if (play.Mode==Tool.Select && play.Message!=null && play.House==null)
                reserved.Add(TagBox(play.Message,ToastAt,16,FeedbackArea));
        }

        void FieldLabels()
        {
            float wide=wideness, near=1-wide;
            var bounds=new Rect(6,6,w-14,h-12);
            ReserveCounters();
            SupportOverlay(false);
            foreach (var team in play.Selection)
            {
                if (ShowSupport(team)) continue;
                if (team.Role==Role.Drone && Game.DronePose(team,1,out var aircraft) &&
                    Project(aircraft,out var air) && bounds.Contains(air))
                {
                    Dot(air,24,Fade(ink,.7f),true);
                    Dot(air,22,team.Scouting ? ice : amber,true);
                    reserved.Add(new Rect(air.x-13,air.y-13,26,26));
                }
                if (!Profile.Indirect(team.Role) || !(Game.MissionPoint(team) is Vector2 target)) continue;
                if (!Project(target.World(Game.Map.Natural(target)+.2f),out var spot) || !bounds.Contains(spot)) continue;
                TargetMark(spot,amber,24);
                reserved.Add(new Rect(spot.x-14,spot.y-14,28,28));
            }
            float closeness=near*Mathf.InverseLerp(10,13,play.Rig.Span);
            FieldMembers(bounds,closeness>.01f ? Mathf.Max(7,.42f*h/play.Rig.Span) : 0);
            if (wide>0)
            {
                // Buildings can't move, labels can: badges claim their place first.
                // Only buildings worth a glance from afar: held, enemy, fortified,
                // damaged, or under the cursor.
                opacity=wide;
                foreach (var b in Buildings)
                {
                    if (!ShowChartBuilding(b) || OwnService(b.Service)) continue;
                    bool focus=play.HoveredStructure==b || play.OpenRoofs.Contains(b.Id);
                    if (!focus && b.Fortification==0 && !b.Damaged && !Occupied(b)) continue;
                    if (!Roof(b,out var top)) continue;
                    var known=Known(b);
                    Badge(top,b,known.side,known.held);
                }
                opacity=1;
            }
            // Unit labels up close, fading out as the counters fade in.
            if (closeness>.01f)
                for(int pass=0;pass<2;pass++)
                for(int k=0;k<shownCount;k++)
                {
                    var g=Game.OwnGroups[shown[k]];
                    ref var track=ref tracks[g.Id];
                    bool selected=track.Picked;
                    if (selected != (pass==0)) continue;
                    var p=track.Label;
                    if(!track.LabelVisible || !OnField(p)) continue;
                    var color=selected && !g.Pending && g.Wounded==0?white:UnitTint(g);
                    bool inspect=selected || play.Hovered==g;
                    bool problem=inspect && OrderProblem(g);
                    if (problem) color=accent;
                    string detail=g.Pending || problem || g.Wounded>0 || g.ActiveOrder && inspect ?
                        TaskLine(g,150,out _) : null;
                    if (FieldLayer==MapLayer.Supply && g.Reports is { Length:>0 } && StockLimit(g)>0)
                    {
                        color=StoreTint(g);
                        detail=Game.SupplyFor(g) is SupplyLine service?Join(service.Status," / ",UnitStores(g)):UnitStores(g);
                    }
                    float rise=Mathf.Max(16,tracks[g.Id].Rise*h/Mathf.Max(1,play.Rig.Span)+(selected?19:12));
                    Marker(p,g.Call,detail,Insignia(g),color,Action.Unit,g.Id,bounds,GroupKey|g.Id,rise:rise,alpha:closeness);
                }
            if (Game.Towns.Count>0)
            {
                TownMarkers(bounds,false);
                TownBounds();
            }
            if (wide>0)
            {
                // Routes from afar only for the units the player is looking at,
                // and for a moment after an order.
                opacity=wide;
                foreach (var g in Units)
                {
                    if (CanMark(g) && !CounterPicked(g.Id) && ShowWideOrder(g)) WideOrder(g,bounds,false);
                }
                foreach (var g in play.Selection) WideOrder(g,bounds,true);
                opacity=1;
            }
            float district=Mathf.Max(wide,Mathf.InverseLerp(41,37,play.Rig.Span));
            labeledHosts.Clear();
            void SiteMarker(Site site,int i,Vector2 p,string status,Color32 tint,Action action,float alpha,bool buildingReport=false)
            {
                int key=(action==Action.Enemy?EnemySiteKey:SiteKey)|i;
                int id=action==Action.Structure?site.Host.Id:i;
                string title=site.Name;
                var building=OwnService(site)?null:site.Host;
                HostLine? host=null;
                // The roof badge takes the building click as soon as it reaches the hit threshold.
                if (wide<LabelHitAlpha && building!=null && StructureLabel(building,out _,out var line))
                {
                    host=line;
                    title=Join(title," / ",status);
                    status=line.Status;
                    if (action==Action.Block || alpha<LabelHitAlpha)
                    {
                        action=Action.Structure;
                        id=line.Id;
                    }
                    alpha=Mathf.Max(alpha,near);
                }
                // A placed site already names its building. A dot or a blocked label leaves the roof available.
                if (Marker(p,title,status,Glyph(site.Type),tint,action,id,bounds,key,alpha:alpha,host:host,buildingReport:buildingReport) && building!=null)
                    labeledHosts.Add(building.Id);
            }
            for(int i=0;i<Game.Sites.Count;++i)
            {
                var site=Game.Sites[i];
                if (!play.View.ShowsSite(site)) continue;
                var type=site.Type;
                float alpha=type==Works.ForwardBase || site.Host!=null?1:district;
                if(alpha>.01f && Project(site.Position.World(Game.Map.Natural(site.Position)+(site.Host?.Height??4.23f)),out var p))
                {
                    var (status,tint)=SiteLabel(site,FieldLayer==MapLayer.Supply);
                    var action=site.Lost ? Action.Block : type switch
                    {
                        Works.ForwardBase=>Action.Base, Works.Outpost=>Action.Outpost,
                        Works.Clinic=>Action.Care, _=>Action.Block
                    };
                    if (action==Action.Care && status==null)
                    {
                        var ward=Game.Medbay(site);
                        status=Join(Phrase("{0} m care",Game.Own.CareReach(site)),
                            ward.Treating>0?Phrase(" / {0} in care",ward.Treating):" / Ready",
                            ward.Requested?" / ":null,ward.Requested?ward.Status:null);
                    }
                    bool buildingReport=false;
                    if (!site.Lost && site.Host!=null && type!=Works.Outpost)
                    {
                        var held=Known(site.Host);
                        buildingReport=held.held>0 || site.Host.Damaged || site.Host.Fortification>0;
                        if (buildingReport)
                            status=Join(status,status!=null?"  /  ":null,StructureStatus(site.Host,held));
                        if (action==Action.Block) action=Action.Structure;
                    }
                    if (action==Action.Outpost && site.Capture<=0)
                    {
                        int held=Known(site.Host).held;
                        string crew=Game.CrewStatus(site.Host) ?? Join(Pair(held,site.Host.Capacity)," inside");
                        status=Join(crew," / ",status);
                    }
                    SiteMarker(site,i,p,site==Station ? null : status,tint,action,alpha,buildingReport);
                }
                if (site.Run==null || site.Lost || !Project(site.Run.Position.World(Game.Map.Natural(site.Run.Position)+2),out var car)) continue;
                if (near>.01f)
                {
                    var tint=site.Run.Wrecked || site.Run.State==Freight.Blocked ? accent : site.Run.Idle ? quiet : amber;
                    Marker(car,"Supply",FreightLabel(site),9,tint,Action.Block,0,bounds,SupplyKey|i,alpha:near);
                }
                if (wide>.01f) { opacity=wide; Vehicle(car,site.Run,true); opacity=1; }
            }
            for(int r=0;r<RivalCount;++r)
            {
                var enemy=RivalAt(r);
                for(int i=0;i<enemy.Sites.Count;++i)
                {
                    var site=enemy.Sites[i];
                    if (!play.View.ShowsSite(site)) continue;
                    float alpha=site.Type==Works.ForwardBase?1:district;
                    bool taken=play.View.RivalSiteTaken(enemy,i);
                    float capture=play.View.SiteCapture(site);
                    string status=taken?"Taken":capture>0?Phrase("{0}% taken",Mathf.Min(99,Mathf.RoundToInt(capture*100))):null;
                    if (Game.Rules.TeamCount>2)
                        status=Join(MatchRules.TeamName(enemy.Side),status==null?null:" / ",status);
                    else status??=Game.Protected(site) ? "Protected" : play.HasCombatInfantry ? "Capture" :
                        play.HasInfantry ? "Contest" : "Enemy";
                    if(alpha>.01f && Project(site.Position.World(Game.Map.Natural(site.Position)+4.23f),out var p))
                        SiteMarker(site,EnemySiteId(enemy,i),p,status,capture>0||taken?calm:OpponentTint(enemy.Side,Game.Viewer,accent),Action.Enemy,alpha);
                }
            }
            if(Game.Inbound.OnMap && Project(Game.Inbound.Position.World(Game.Map.Natural(Game.Inbound.Position)+3.7f),out var dock))
            {
                if (near>.01f) Marker(dock,InboundName,InboundLabel(),9,InboundTint,Action.Block,0,bounds,ConvoyKey,alpha:near);
                if (wide>.01f) { opacity=wide; Vehicle(dock,null,true); opacity=1; }
            }
            if(Game.HasRally && Project(Game.Rally.World(Game.Map.Elevation(Game.Rally)),out var rally))
                Marker(rally,"Rally point","G to clear",20,amber,Action.Block,0,bounds,RallyKey);
            foreach (var flag in Game.OwnDesk.WhiteFlags)
                if (Project(flag.point.World(Game.Map.Elevation(flag.point)+1.8f),out var at))
                    Marker(at,"Enemy surrendered",null,20,white,Action.Block,0,bounds,~flag.key,
                        alpha:Mathf.Clamp01((flag.until-Game.Ticks)*Skirmish.Step));
            if (near>.01f)
                foreach(var b in Buildings)
                {
                    if (!ShowChartBuilding(b) || OwnService(b.Service)) continue;
                    var entry=Known(b).entry;
                    if (entry.Active) DoorMeter(b,entry,bounds,near);
                    if (b.Service!=null && labeledHosts.Contains(b.Id)) continue;
                    if (!StructureLabel(b,out var top,out var line)) continue;
                    var namedSite=b.Service is Site site && play.View.ShowsSite(site) ? site : null;
                    int icon=namedSite!=null ? Glyph(namedSite.Type) : 30;
                    Marker(top,namedSite?.Name ?? b.Name,line.Status,icon,line.Tint,Action.Structure,b.Id,bounds,StructureKey|b.Id,alpha:near,buildingReport:true);
                }
            foreach(var job in Game.WorksInProgress)
            {
                var focus=job.Focus;
                bool inspect=play.HoveredWork==job;
                if (!Project(focus.World(Game.Map.Natural(focus)+(job.Line ? .1f : 1.8f)),out var at))
                {
                    if (!inspect || !job.Line) continue;
                    at=mouse;
                }
                string title=inspect && job.Line ? Join(job.Label,"  /  ",WorkLabel(job)) : job.Label;
                string status=!inspect ? WorkLabel(job) : job.Line && job.CancellationRefund==0 ? "Delete to cancel" :
                    Phrase("Del cancels / {0} supplies back",job.CancellationRefund);
                Marker(at,title,status,
                    Glyph(job.Type),amber,job.Type==Works.Outpost ? Action.PlanWatch : Action.WorkSite,job.Ticket,
                    bounds,JobKey|job.Ticket,line:job.Line ? job : null);
            }
            foreach (var g in Units)
            {
                if (!CanMark(g)) continue;
                if (near>.01f && g.ActiveOrder && g.Course.Count>0 && CounterPicked(g.Id))
                {
                    var p=g.Course[g.Course.Count-1];
                    if(Project(p.World(Game.Map.Elevation(p)),out var flag))
                    {
                        opacity=near;
                        Dot(flag,14,ink);
                        Dot(flag,10,g.Pending?amber:ice,true);
                        var tag=new Rect(flag.x-24,flag.y+10,48,17);
                        if(Clear(tag))
                        {
                            Tag(GridName(p),tag.center,white,12);
                        }
                        opacity=1;
                    }
                }
                // Only the person picked on the unit card is named in the field.
                // The wounded and those helping them are the unit's business,
                // shown on its counter and card: medics and mates see to them
                // without orders, so a label over each in a fight is just noise.
                if (play.First!=g || play.SelectedPerson<0 || play.SelectedPerson>=g.Reports.Length) continue;
                ref readonly var picked=ref g.Reports[play.SelectedPerson];
                if (picked.Condition==Condition.Dead || picked.Recovered || picked.Duty==Duty.Evacuated) continue;
                if (Project(play.View.Member(g,play.SelectedPerson)+Vector3.up*2.56f,out var named)) Tag(PersonName(picked),named,ice,14);
            }
            if (near>.01f)
            {
                opacity=near;
                foreach(var contact in play.Picture.Values)
                {
                    // An enemy in plain view needs no last-seen tag.
                    if (play.View.InSight.Contains(contact.Key)) continue;
                    int age=Game.Ticks-contact.At;
                    if(!Project(contact.Position.World(Game.Map.Elevation(contact.Position)+2.86f),out var q)) continue;
                    var tag=Snap(new Rect(q.x-34,q.y-19,68,20));
                    if(!Clear(tag)) continue;
                    reserved.Add(tag);
                    Paint(tag,ink);
                    Icon(age<130?Insignia(contact.Shape):22,tag.x+3,tag.y+3,14,accent);
                    Code(Phrase("? {0}s",Mathf.Max(1,Mathf.RoundToInt(age*Skirmish.Step))),tag.x+21,tag.y+10,paper,11);
                    if(tag.Contains(mouse)) hint=Join(ContactName(contact)," / ",contact.Source,Join(" / Last seen at ",Clock(contact.At)));
                }
                opacity=1;
            }
            PaintLabels();
            // Enemy reports first, so the company's own counters stay whole on top.
            EnemyCounters();
            Counters();
            if (!play.Boxing) return;
            var origin=ToHud(play.DragStart);
            var start=Vector2.Min(origin,mouse);
            var endBox=Vector2.Max(origin,mouse);
            var box=Rect.MinMaxRect(start.x,start.y,endBox.x,endBox.y);
            Paint(box,Fade(ice,.18f));
            Border(box,ink);
            Border(new Rect(box.x+1,box.y+1,box.width-2,box.height-2),ice);
        }

        // The map, badges and close labels use the same reports. Rebuild
        // once per draw: inspecting a person can change Picture mid-tick.
        (int side,int held,int age,EntryReport entry)[] garrisons=new (int,int,int,EntryReport)[64];
        void ReadGarrisons()
        {
            if (Buildings.Count>garrisons.Length)
                System.Array.Resize(ref garrisons,Mathf.NextPowerOfTwo(Buildings.Count));
            System.Array.Clear(garrisons,0,Buildings.Count);
            foreach (var g in Units)
            {
                if (!OnMap(g)) continue;
                var entry=g.Entry;
                if (g.Ready && entry.Active && entry.Building<Buildings.Count && entry.At>=garrisons[entry.Building].entry.At)
                    garrisons[entry.Building].entry=entry;
                if (g.Garrison<0 || g.Garrison>=Buildings.Count || g.Held<=0) continue;
                ref var report=ref garrisons[g.Garrison];
                report.side=1;
                report.held+=g.Held;
            }
            if (play.Picture.Count==0) return;
            if (play.View.RevealEnemies)
            {
                foreach (var enemy in play.View.EnemyPoses)
                {
                    int id=enemy.Motion.Building;
                    if (id<0 || garrisons[id].side>0 || !play.Picture.ContainsKey(enemy.Key)) continue;
                    garrisons[id].side=-1;
                    ++garrisons[id].held;
                }
                return;
            }
            foreach (var c in play.Picture.Values)
            {
                int age=Game.Ticks-c.At;
                foreach (var b in Game.Map.ShotCandidates(c.Position,c.Position))
                {
                    ref var report=ref garrisons[b.Id];
                    if (b.Collapsed || report.side>0 || report.side<0 && age>=report.age) continue;
                    if (b.Contains(c.Position,.5f)) report=(-1,0,age,report.entry);
                }
            }
        }
        bool Occupied(Structure b) => garrisons[b.Id].side!=0 || garrisons[b.Id].entry.Active;

        // Read by the player checks: where a unit's close-up label was drawn.
        // The point where the label meets its leader line, in screen pixels.
        internal bool UnitLabel(int id,out Vector2 attach,out int hops,out bool gliding)
        {
            bool found=slots.TryGetValue(GroupKey|id,out var slot) && slot.Frame==labelFrame && slot.Drawn;
            attach=slot.Attach*Scale;
            gliding=slot.Offset!=slot.Target;
            hops=slot.Hops;
            return found;
        }

        bool Roof(Structure b,out Vector2 top) =>
            Project(b.Center.World(Game.Map.Natural(b.Center)+b.Height),out top);

        // With fog on, only roll calls and sightings establish occupancy.
        (int side,int held,int age,EntryReport entry) Known(Structure b) => garrisons[b.Id];

        readonly Dictionary<int,((int,int,int,int,int,int) key,string text)> structureLines=new();
        string StructureStatus(Structure b,(int side,int held,int age,EntryReport entry) known)
        {
            if (known.entry.Active) return EntryLine(known.entry);
            // A blank on the radio map is not evidence of an empty building.
            // Keep the age of the actual observation, even on the first second.
            int seconds=known.age/20;
            int remaining=b.Stage>0 ? Mathf.RoundToInt(b.Integrity*100) : -1;
            var key=(known.side,known.held,b.Capacity,b.Fortification,remaining,seconds);
            if (structureLines.TryGetValue(b.Id,out var line) && line.key==key) return line.text;
            string state=known.side>0 ? known.held>b.Capacity ? $"Leaving damaged rooms / {b.Capacity} posts" : $"{known.held}/{b.Capacity} held" :
                known.side<0 && known.held>0 ? $"{known.held} inside / Enemy" :
                known.side<0 ? seconds==0 ? "Enemy seen <1s ago" : $"Enemy seen {seconds}s ago" : $"No report / {b.Capacity} posts";
            string works=b.Fortification==Structure.Fortified ? ", bunker" : b.Fortification==1 ? ", sandbags" : "";
            string text=state+works+(remaining>=0 ? $", {remaining}% left" : "");
            structureLines[b.Id]=(key,text);
            return text;
        }

        // Anchor the balance to the opening even when the roof is off screen.
        // Keep the people underneath visible and leave their hit tests alone.
        void DoorMeter(Structure b,EntryReport entry,Rect bounds,float alpha)
        {
            if (!Project(b.Doorway.World(Game.Map.Natural(b.Center)+b.Floor+b.DoorHeight),out var p)) return;
            var bar=new Rect(p.x-27,p.y-12,54,10);
            if (!bounds.Contains(bar.min) || !bounds.Contains(bar.max) || !Clear(bar)) return;
            reserved.Add(bar);
            Paint(bar,Fade(ink,alpha));
            Block(p.x-24,bar.y+3,23,4,Fade(accent,alpha));
            Block(p.x+1,bar.y+3,23,4,Fade(friendlyMark,alpha));
            float x=p.x+.23f*entry.Progress;
            Block(x-2,bar.y,4,10,Fade(ink,alpha));
            Block(x-1,bar.y+1,2,8,Fade(entry.Joined?white:amber,alpha));
            if (bar.Contains(mouse)) hint=StructureHint(b);
        }

        // A compact chart mark for the distant view: holder colour, people
        // inside, one pip per level of fortification and a bar for damage.
        void Badge(Vector2 p,Structure b,int side,int held)
        {
            var entry=Known(b).entry;
            var tint=entry.Active?amber:side>0?friendlyMark:side<0?accent:quiet;
            float width=side==0 && !entry.Active?22:36;
            var r=new Rect(p.x-width*.5f,p.y-10,width,19);
            if (!Clear(r)) { Dot(p,8,ink); Dot(p,5,tint); return; }
            reserved.Add(r);
            bool over=LabelHit(r,Action.Structure,b.Id);
            if (over) hint=StructureHint(b);
            Paint(r,over?raised:Fade(ink,side==0?.72f:1));
            Block(r.x,r.y,2,r.height,tint);
            Icon(30,r.x+4,r.y+2,14,tint);
            if (entry.Active || side!=0) Code(entry.Active || held==0?"!":Number(held),r.x+27,r.y+9,white,11,Align.Center);
            if (entry.Active && entry.Progress!=0)
                Block(r.x+2,r.y,(r.width-2)*Mathf.Abs(entry.Progress)*.01f,2,entry.Progress>0?friendlyMark:accent);
            for (int i=0;i<b.Fortification;i++) Block(r.x+4+i*7,r.yMax-4,5,2,amber);
            if (b.Damaged) Block(r.x+2,r.yMax-1,(r.width-2)*b.Integrity,1,accent);
        }

        // Only count places reported by our own squads. An unseen building can be occupied.
        internal (int free,int outside)? ReportedRoom(Structure b)
        {
            var known=Known(b);
            if (known.entry.Active || known.side<=0) return null;
            int incoming=0;
            foreach (var g in play.Selection)
                if (g.Stats.Human && Game.CanOrder(g))
                    incoming+=Mathf.Max(0,g.Present-(g.Garrison==b.Id ? g.Held : 0));
            int free=Mathf.Max(0,b.Capacity-known.held);
            return (free,Mathf.Max(0,incoming-free));
        }

        string EntryPreview(Structure b)
        {
            if (ReportedRoom(b) is not { } room)
            {
                var known=Known(b);
                if (known.entry.Active) return EntryLine(known.entry);
                return known.side<0 ? "Enemy reported · entry may be contested" : "Occupancy unknown · approach the door";
            }
            string places=room.free switch { 0=>"Full", 1=>"1 open post", _=>Phrase("{0} open posts",room.free) };
            return room.outside>0 ? Join(places,Phrase(" · {0} take cover outside",room.outside)) : places;
        }

        string StructureHint(Structure b)
        {
            string act=play.First==null ? "Click for building orders" :
                play.HasInfantry ? Join(EntryPreview(b)," / Right-click to hold / Click for orders") : "Right-click to move to door / Click for orders";
            if (play.HoveredWork?.Building==b)
                act=Join(WorkLabel(play.HoveredWork)," / Del cancels");
            else if (b.Fortification<Structure.Fortified || b.Damaged)
                act=Join(act," / Alt-right-click to ",b.Model=="MGNest" ? b.Integrity>=1 ? "upgrade" : "repair" : b.Damaged?"repair":"fortify",
                    Phrase(" ({0} supplies)",b.Model=="MGNest" && b.Integrity>=1 ? Blueprint.Of(Works.Bunker).ConversionCost : Structure.Price));
            string floor=!b.TwoStorey || b.Collapsed ? "" :
                play.View.LookingDownstairs(b) ? " / Ground · V upstairs" :
                play.View.LookingAtRoof(b) ? " / Rooftop · V downstairs" :
                b.RoofAccess ? " / Upstairs · V rooftop" : " / Upstairs · V downstairs";
            return Join(b.Name,floor," / ",Join(StructureStatus(b,Known(b))," / ",act));
        }

        Rect houseBox;
        internal bool OnHouse(Vector2 screen) => houseBox.Contains(ToHud(screen));

        internal string CareInfo(Site site) => site.Capture>0 ? "Treatment paused while under attack" :
            Join(Phrase("Treats wounded within {0} m out of fire. ",Game.Own.CareReach(site)),
                 "Open the medbay to request a medic team.");

        static readonly Works[] conversions={Works.Clinic,Works.Depot,Works.Relay,Works.Bunkhouse};

        (float top,float bottom) PanelClearance(float x,float width,float gap)
        {
            float top=BarHeight+gap, bottom=h-gap;
            foreach (var panel in fieldPanels)
            {
                if (x>=panel.xMax+gap || x+width+gap<=panel.x) continue;
                if (panel.yMax>=h) bottom=Mathf.Min(bottom,panel.y-gap);
                else top=Mathf.Max(top,panel.yMax+gap);
            }
            return (top,bottom);
        }

        Rect MeasureHouse(bool convert)
        {
            const float width=290, gap=8;
            var cursor=ToHud(play.HousePointer);
            float height=convert ? 176+48*conversions.Length :
                168+(HouseService(play.House) ? 53 : 0)+(RepairNest(play.House) ? 53 : 0);
            // Use the opening click, never the moving pointer. Try either side
            // of it, then the open lanes beside and above the selection.
            // Leave the gun and its projected sector visible beside the upgrade choice.
            float pad=play.House.HasFixedGun ? Mathf.Clamp((w-Side-width)*.16f,10,144) : 10;
            for (int i=0;i<4;i++)
            {
                float x=i switch { 0=>cursor.x+pad, 1=>cursor.x-width-pad, 2=>card.xMax+gap, _=>gap };
                if (i<2 && (x<gap || x+width>w-Side-gap) && pad>10) continue;
                x=Mathf.Clamp(x,gap,w-Side-width-gap);
                var (top,bottom)=PanelClearance(x,width,gap);
                if (bottom-top>=height) return new Rect(x,Mathf.Clamp(cursor.y-30,top,bottom-height),width,height);
            }
            // The tallest support card leaves a shorter lane on compact HUDs.
            return new Rect(gap,BarHeight+gap,width,card.y-BarHeight-2*gap);
        }

        bool RepairNest(Structure b) => b.Model=="MGNest" && b.Integrity<1 && play.HouseWork(b)==null;

        bool HouseService(Structure b) => b.BuiltBy==Game.Viewer && Game.NeedsCrew(b) ||
            OwnService(b.Service) && b.Service.Type==Works.Depot;

        void HouseOrders(Structure b,Assignment job,bool convert)
        {
            var box=houseBox;
            PanelPlate(box,fieldTint);
            float x=box.x+12,y=box.y;
            Text(b.Name,x,y+19,18,white,Type.Heavy,max:226);
            ToolIcon(new Rect(box.xMax-36,y+5,28,26),15,Action.DismissHouse,"Close   Esc");
            Text(StructureStatus(b,Known(b)),x,y+41,14,quiet,max:266);
            bool pit=b.Model=="MGNest";
            string error=job!=null ? null : pit ? Game.AdaptError(b,Works.Bunker) : Game.FortifyError(b);
            void Row(float top,string title,string note,Action action,bool enabled,int id=0)
            {
                var rect=new Rect(x,top,266,47);
                bool hot=Hitbox(rect,enabled?action:Action.Block,id:id);
                bool entry=action==Action.Reinforce && enabled;
                if (hot && enabled || entry) Paint(rect,hot ? fieldHover : commandBand);
                if (entry) Block(rect.x,rect.y,3,rect.height,calm);
                else Block(rect.x,rect.y,rect.width,Hairline,fieldRule);
                Text(title,x+10,top+14,16,entry?calm:enabled?paper:quiet,Type.Mono,max:246);
                Text(note,x+10,top+33,14,enabled?ice:quiet,max:246);
            }
            bool infantry=play.HasInfantry;
            Row(y+54,"Hold building",infantry?EntryPreview(b):"Select infantry first",Action.Reinforce,infantry);
            if (job!=null)
            {
                Row(y+107,job.Label,Join(WorkLabel(job),"  /  Manage"),Action.WorkSite,true,job.Ticket);
                Block(x,y+152,266*job.Progress,2,calm);
            }
            else if (pit)
            {
                var plan=Blueprint.Of(Works.Bunker);
                Row(y+107,"Upgrade to bunker",error ?? Join(Phrase("{0} supplies · ",plan.ConversionCost),
                    BuildTime(Works.Bunker,0,b.Center,b,true)," · 5 posts · Narrow arc"),Action.Adapt,error==null,(int)Works.Bunker);
                if (RepairNest(b))
                {
                    string repair=Game.FortifyError(b);
                    Row(y+160,"Repair nest",repair ?? Phrase("{0} supplies · Keep wide arc",Structure.Price),
                        Action.Fortify,repair==null);
                    y+=53;
                }
            }
            else Row(y+107,b.Damaged?"Repair and fortify":"Fortify",
                error ?? Join(Phrase("{0} supplies",Structure.Price),"  ·  ",BuildTime(Works.Fortify,0,b.Center)),Action.Fortify,error==null);
            if (!convert && HouseService(b))
            {
                if (b.Service is { Type:Works.Depot } depot)
                    Row(y+160,depot.Priority==Urgency.Paused ? "Resume road":"Pause road",StockReport(depot),
                        Action.Route,true,Game.Sites.IndexOf(depot));
                else Row(y+160,"Request crew","Send an available squad to staff this gun",Action.Man,true,b.Id);
            }
            if (!convert) return;
            float pitch=(box.height-176)/conversions.Length;
            for (int i=0;i<conversions.Length;++i)
            {
                Works type=conversions[i];
                var plan=Blueprint.Of(type);
                var r=new Rect(x,y+164+i*pitch,266,pitch-3);
                string problem=Game.AdaptError(b,type);
                bool hot=Hitbox(r,problem==null?Action.Adapt:Action.Block,problem??plan.Description,(int)type);
                if (hot) Paint(r,fieldHover);
                Block(r.x,r.y,r.width,Hairline,fieldRule);
                Text(Join("Adapt · ",plan.Service),x+9,r.y+13,15,paper,Type.Mono,max:143);
                Text(Phrase("{0} supplies + 1",plan.ConversionCost),r.xMax-25,r.y+13,13,problem==null?amber:accent,align:Align.Right);
                Icon(12,r.xMax-22,r.y+5,15,ice);
                string use=type switch
                {
                    Works.Clinic=>Phrase("Treats nearby wounded within {0} m",Game.Own.MedbayReach),
                    Works.Depot=>Game.Own.Faction==Faction.Union ? "Restocks, boosts building, adds 1 slot" : "Receives trucks and restocks nearby units",
                    Works.Relay=>Phrase("Faster messages within {0} m",Game.Own.RelayReach),
                    _=>Join(Phrase("Unit capacity   {0}",Game.Own.Slots),Phrase(" → {0}",Game.Own.Slots+Game.Own.SiteSlots(type)))
                };
                Text(problem??use,x+9,r.y+31,14,problem!=null?accent:quiet,max:248);
            }
        }

        Rect FeedbackArea => Station!=null ? BesideStation : FieldArea;

        Rect TagBox(string text,Vector2 position,int size,Rect area)
        {
            float width=Mathf.Min(area.width-12,Length(text,size,Type.Heavy)+18);
            float x=Mathf.Clamp(position.x,area.xMin+width*.5f+6,area.xMax-width*.5f-6);
            return new Rect(x-width*.5f,position.y-size*.82f,width,size*1.66f);
        }

        void Tag(string text,Vector2 position,Color32 color,int size,bool hover=false,Rect? bounds=null)
        {
            bool fieldTip=hover && !ExpandedMap && play.Mode==Tool.Select;
            bool mapTip=hover && ExpandedMap;
            var area=bounds ?? (fieldTip ? FeedbackArea : FieldArea);
            var r=TagBox(text,position,size,area);
            float width=r.width;
            position.x=r.center.x;
            float ceiling=6, floor=h-6;
            if (fieldTip || mapTip)
            {
                if (mapTip)
                {
                    var inside=SupplyOpen ? NetworkBounds : ChartInterior;
                    (ceiling,floor)=(inside.y,inside.yMax);
                    if (r.y<ceiling) r.y=mouse.y+r.height;
                }
                else (ceiling,floor)=PanelClearance(r.x,width,4);
                r.y=Mathf.Clamp(r.y,ceiling,floor-r.height);
                position.y=r.y+size*.82f;
            }
            if ((fieldTip || mapTip) && mouse.x<w-Side && !Clear(r))
            {
                // Try the other side of the cursor before covering the label
                // being inspected. Match the final, edge-clamped text width.
                for (int i=0;i<5;i++)
                {
                    float y=mouse.y+(i%2==0?1:-1)*(38+30*((i+1)/2));
                    var next=r;
                    next.y=y-size*.82f;
                    if (next.y<ceiling || next.yMax>floor || !Clear(next)) continue;
                    r=next;
                    position.y=y;
                    break;
                }
            }
            Debug.Assert(!fieldTip || Clear(r,panelsOnly:true),"Field tooltip overlaps a control");
            Debug.Assert(!mapTip || r.y>=chart.y && r.yMax<=chart.yMax,"Map tooltip overlaps the controls");
            Paint(r,play.Modal?ink:glass);
            Text(text,position.x,position.y,size,color,Type.Heavy,Align.Center,max:width-18);
        }

        void Tooltip(string text)
        {
            if (Station!=null && stationPanel.Contains(mouse))
            {
                Tag(text,new Vector2(BesideStation.center.x,h-40),paper,15,bounds:BesideStation);
                return;
            }
            if (!ExpandedMap && play.Mode==Tool.Select && play.Rig.Span<64 &&
                play.HoveredStructure is { CanAdapt:true, Collapsed:false })
            {
                Toast(text,15);
                return;
            }
            float y=mouse.y<107?mouse.y+38:mouse.y-32;
            if (!ExpandedMap && play.Mode!=Tool.Select)
            {
                // Never cover the live price or a selection control while comparing cards.
                y=Mathf.Min(y,PlacementY(out _)-34);
            }
            Tag(text,new Vector2(mouse.x,y),paper,15,true);
        }

        // Messages sit centred over the field, above the unit card.
        Vector2 ToastAt => new((w-Side)*.5f,card.width>0?card.y-26:h-40);
        void Toast(string text,int size=16) => Tag(text,ToastAt,paper,size,bounds:FeedbackArea);

        internal string PlacementReason(string error)
        {
            if (error==Skirmish.NearEnemy)
                return Phrase("Keep {0} m from reported enemies",(int)(play.Plan.Defence?Skirmish.DefenceStandoff:Skirmish.BuildingStandoff));
            if (error!=Skirmish.OutsideArea) return error;
            if (play.Plan.Line) return Phrase("Keep the entire line inside a base area or within {0} m of your units",(int)Skirmish.PresenceReach);
            var near=Game.NearestArea(play.Plan,play.BuildPoint);
            if (near.name==null) return play.Plan.NeedsBase?"Build a forward base first":"Bring a unit here first";
            return Join(play.Plan.NeedsBase?"Needs a base  /  ":"Needs a base or unit  /  ",
                Phrase("Move {0} m closer to ",near.gap),near.name,Phrase("  ({0} m reach)",(int)near.radius));
        }

        // Only the idle drawer has no target. Once a drag starts the order
        // belongs to its starting point, including a rejected house.
        bool QuoteConversion => play.Conversion!=null || play.OverHud && !play.Dragging &&
            play.Plan.CanRefit && BuildQuote(play.Plan) is ({ Shortage:true },{ Success:true });

        internal string PlacementPrice(int length)
        {
            var plan=play.Plan;
            if (QuoteConversion) return Phrase(plan.ConversionStaff==0 ? "{0} supplies" : "{0} supplies  ·  1 person",plan.ConversionCost);
            if (plan.Type==Works.Trench) return "No supplies needed";
            if (plan.Line) return length>0 ? Phrase("{0} supplies",Skirmish.Price(plan.Type,length)) :
                Phrase("{0} supplies/m",Skirmish.Price(plan.Type,1));
            string price=play.AccessLength>0 ?
                Phrase("{0} supplies total",plan.Cost+Skirmish.Price(Works.Trench,play.AccessLength)) :
                Phrase("{0} supplies",plan.Cost);
            return plan.Staff==0 ? price : Join(price,"  ·  ",PeopleCount(plan.Staff));
        }

        string BuildTime(Works type,float length,Vector2 at,Structure conversion=null,bool compact=false)
        {
            int seconds=Game.BuildSeconds(type,length,type==Works.Trench ? play.Sappers : null,at,conversion!=null);
            return Phrase(compact ? "~{0} s" : "~{0} s on site",seconds);
        }

        bool PlacementBlocked => !play.OverHud && play.Invalid!=null && !(play.Linking && play.PreviewLength==0);

        internal (string action,string help) PlacementGuide(int length)
        {
            const string undo="Right-click or Backspace undoes one point";
            const string turn="Drag to face  ·  Q/E or Shift-scroll turns  ·  R 90°";
            var plan=play.Plan;
            if (play.OverHud && play.Dragging)
                return ("Return to the field to finish","Releasing over a panel cancels this drag");
            var (buildCheck,conversion)=BuildQuote(plan);
            if (buildCheck.Shortage && conversion is OrderCheck fit)
            {
                if (plan.Type==Works.Bunker && play.Conversion==null)
                    return (Join(buildCheck.Error," for a new bunker"),fit.Success ? ConversionPrice(plan) : Join("To upgrade · ",fit.Error));
                if (play.OverHud && fit.Success) return ("Click a house to convert it",Join("New build · ",buildCheck.Error));
                if (play.Conversion==null)
                    return (Join(buildCheck.Error," for a new building"),!fit.Success ?
                        Join("To convert a house · ",fit.Error) : play.Dragging ?
                        "Release, then click a house to convert it" : ConversionPrice(plan));
                if (PlacementBlocked) return (play.Invalid,plan.Type==Works.Bunker ? "Point at a clear MG nest" : fit.Success ?
                    "Choose another house" : Join("New build · ",buildCheck.Error));
            }
            else if (!buildCheck.Success)
                return (buildCheck.Error,!buildCheck.Shortage ? "Choose another blueprint" :
                    play.Paused ? (play.Lan.Guest ? "Space calls a vote to resume" : "Space resumes deliveries") :
                    DeliveryTiming.hold ?? Phrase("Next delivery in {0}s",Game.Inbound.Remaining));
            if (PlacementBlocked)
            {
                string reason=PlacementReason(play.Invalid);
                if (play.NearbyPlot is Vector2 plot)
                    return (reason,Phrase("Click green site {0} m away  ·  Hold C to preview",
                        Mathf.CeilToInt(Vector2.Distance(plot,play.BuildPoint))));
                if (play.Conversion!=null) return (reason,plan.Type==Works.Bunker ?
                    "Choose another nest or hold V for free placement" : "Choose another house or build on open ground");
                if (play.Linking) return (reason,undo);
                if (plan.Line && plan.Cost>0 && Skirmish.Price(plan.Type,length)>Game.Supplies)
                    return (reason,Phrase("Current supplies cover up to {0} m",(int)Game.Supplies/plan.Cost));
                if (plan.Line && length>0) return (reason,"Adjust the endpoint or choose another starting point");
                if (plan.Adaptable) return (reason,"Find open ground inside a base ring or convert a house");
                return (reason,plan.NeedsBase ? "Build inside a base ring  ·  Try Find open ground" :
                    Phrase("Build near a base or within {0} m of a unit",(int)Skirmish.PresenceReach));
            }

            string Label(TrenchEnd end) => end.Planned ? Join("Planned ",end.Name) : end.Name ?? "Ground";
            if (plan.Line)
            {
                if (plan.Type!=Works.Trench)
                {
                    if (play.Linking)
                        return (play.Dragging ? "Release to build  ·  Hold V for free placement" :
                            "Click to finish  ·  C pins a corner  ·  Hold V for free placement",undo);
                    return (play.Dragging ? "Release to build" : "Drag or click both ends  ·  C pins a corner",
                        "V for free placement  ·  Shift to repeat");
                }
                if (play.Sappers!=null)
                    return (play.Dragging ? "Release to extend by hand" : "Drag from cover or click the end",
                        "Your squad digs from the trench floor");
                string action=play.DiggingIn ? "Click to dig in or drag a trench" : play.Linking ? "Click to finish or drag from here" :
                    "Drag a trench or click both ends";
                if (play.Dragging)
                    return (length>0 ? "Release to dig" : action,play.DiggingIn ? "Hold Shift to dig again" : "Hold Shift to continue from this end");
                if (play.Linking) return (play.Shape==TrenchShape.Drawn ? "Click to finish  ·  V pins a corner" : action,undo);
                return (action,play.Shape==TrenchShape.Drawn && !play.DiggingIn ?
                    "V pins a corner  ·  Shift to repeat" : "Join a trench, outpost or forward base");
            }

            if (plan.Type==Works.Bunker && play.Conversion!=null)
                return (play.Dragging ? "Release to upgrade" : "Click to upgrade the MG nest","Keeps crew and facing · Narrower firing arc");
            if (play.Conversion!=null)
                return (Join(play.Dragging ? "Release to convert " : "Click to convert ",play.Conversion.Name," to ",plan.Service),
                    "Hold Shift to keep placing");
            string build=play.OverHud ? "Choose a site on the field" : play.Dragging ? "Release to build" : "Click to build";
            if (play.UsingPlot) build=Join(build,"  ·  Fits here");
            if (play.AccessLength>0)
                return (Join(build,Phrase("  ·  {0} m trench to ",play.AccessLength),Label(play.To)),"Hold V for the building only");
            if (play.UsingPlot) return (build,play.FitNearby || play.Dragging || (play.BuildPoint-play.WorldMouse).sqrMagnitude<1 ?
                "Hold V for free placement" : "Release C to return");
            if (play.From.Attached) return (Join(build,"  ·  Connects to ",Label(play.From)),"Hold V for free placement");
            string help=play.Fitted ? "Hold V for free placement" : turn;
            if (plan.Type==Works.Bunker && !play.Dragging)
                return (Phrase("Build here or upgrade an MG nest for {0}",plan.ConversionCost),help);
            if (plan.Adaptable && !play.Dragging)
                return (Phrase("Click to build · Convert house {0} supplies + 1 person",plan.ConversionCost),help);
            if (!play.OverHud && plan.Type is (Works.ForwardBase or Works.Outpost))
            {
                if (play.FreePlacement) return (Join(build," without a trench"),help);
                return (Join(build,Phrase("  ·  No clear link within {0} m",Skirmish.AccessLimit)),play.Fitted ? Join("T to dig manually  ·  ",help) :
                    "T digs  ·  Drag, Q/E or Shift-scroll turns  ·  R 90°");
            }
            return (build,help);
        }

        void DirectionArrow(Vector2 origin,Vector2 direction,Color32 tint,float length)
        {
            var tip=origin+direction*length;
            var wing=Vector2.Perpendicular(direction)*10;
            for (int pass=0;pass<2;pass++)
            {
                var color=pass==0?ink:tint;
                float width=pass==0?8:4;
                Stroke(origin,tip,width,color);
                Stroke(tip-direction*14+wing,tip,width,color);
                Stroke(tip-direction*14-wing,tip,width,color);
            }
        }

        void MoveArrow()
        {
            if (play.AimHeading==Vector2.zero) return;
            var p=play.AimPoint;
            float y=Game.Map.Natural(p)+.2f;
            Place(p.World(y),out var a);
            Place((p+play.AimHeading).World(y),out var b);
            DirectionArrow(a,(b-a).normalized,amber,68);
        }

        float PlacementY(out Rect strip)
        {
            strip=default;
            if (play.Mode!=Tool.Build) return card.width>0 ? card.y-26 : h-40;
            float width=Mathf.Min(play.Plan.Line && play.Construction!=Works.Trench ? 580 : 714,w-Side-24);
            strip=new Rect((w-Side-width)*.5f,h-(play.Prefs.Stats.Enabled ? 94 : 70),width,58);
            return strip.y;
        }

        void BuildStrip(Rect box,int length,string quote)
        {
            TopPlate(box);
            Hitbox(box,Action.Block);
            Block(box.x+4,box.y,box.width-8,2,PlacementBlocked ? accent : keyline);
            Portrait(Art(play.Construction).picture,box.x+6,box.y+6,46);
            float right=box.xMax-48;
            CommandIcon(new Rect(right,box.y+7,44,44),15,Action.Back,play.BuildPending ?
                "Leave placement. The order has already been sent." : play.Linking ?
                "Esc cancels placement. Right-click removes one point." : "Esc or right-click cancels placement");
            void Button(string name,Action command,float width,string tip,bool active=false)
            {
                right-=width;
                OrderLink(new Rect(right,box.y+7,width,44),name,command,tip,active);
            }
            if (!play.BuildPending)
            {
                if (play.Sappers==null) Button("Repeat",Action.RepeatBuild,68,"Keep placing after each order or hold Shift",play.RepeatBuild);
                if (play.Plan.Line && play.Linking)
                    Button("Undo",Action.UndoPoint,54,"Remove the last point   Right-click or Backspace");
                if (play.Construction==Works.Trench && !play.DiggingIn)
                {
                    void Shape(TrenchShape shape,string tip,float first,float last)
                    {
                        right-=46;
                        var cell=new Rect(right,box.y+7,46,44);
                        bool hot=Hitbox(cell,Action.TrenchShape,tip,(int)shape);
                        if (hot) Paint(cell,raised);
                        bool active=play.Shape==shape;
                        var tint=active?amber:paper;
                        var c=cell.center;
                        var a=c+new Vector2(-5,first);
                        var b=c+new Vector2(5,last);
                        Stroke(c+Vector2.left*15,a,3,tint);
                        Stroke(a,b,3,tint);
                        Stroke(b,c+Vector2.right*15,3,tint);
                        if (active) Block(cell.x+4,cell.yMax-2,38,2,amber);
                    }
                    Shape(TrenchShape.Zigzag,"Zigzag   /   Bend along the route",-7,7);
                    Shape(TrenchShape.Straight,"Straight   /   Join the endpoints directly",0,0);
                    Shape(TrenchShape.Drawn,"As drawn   /   Follow your stroke or pin corners with V",-7,-7);
                }
                else if (!play.Plan.Line)
                {
                    Button("Fit nearby",Action.FitNearby,82,"Click the green site or hold C to preview",play.FitNearby);
                    if (!PlanningWatch)
                    {
                        right-=48;
                        CommandIcon(new Rect(right,box.y+7,48,44),18,Action.FindGround,"Find open ground near a base");
                    }
                }
            }
            var (action,help)=PlacementGuide(length);
            if (play.BuildPending) (action,help)=(WaitingForHost,"Your order has been sent");
            else if (quote!=null) help=quote;
            else if (!play.Dragging && !PlacementBlocked && play.PriorityMessage && play.Message!=null)
                help=play.Message;
            Text(action,box.x+60,box.y+18,17,PlacementBlocked?accent:white,Type.Heavy,max:right-box.x-66);
            Text(help,box.x+60,box.y+40,15,ice,max:right-box.x-66);
        }

        // The pointer can be far from a snapped end. Keep the whole projected
        // ribbon clear, including short bends and long legs between samples.
        readonly List<Vector2> screenLine=new(64);
        // Default to the upper right for the price and lower left for work in progress.
        static readonly Vector2[] labelSides={ new(1,-1),new(-1,1),Vector2.up,Vector2.down,
            Vector2.right,Vector2.left,new(1,1),new(-1,-1) };
        int cursorSide;

        bool LineLabel(List<Vector2> path,Blueprint plan,Vector2 point,Rect bounds,float width,float height,
            ref int preferred,out Rect box)
        {
            screenLine.Clear();
            if (path!=null)
                foreach (var p in path)
                {
                    Place(p.World(Game.Map.Natural(p)+.1f),out var at);
                    screenLine.Add(at);
                }
            float radius=path==null ? 0 : plan.Radius*h/play.Rig.Span+6;
            float gap=Mathf.Max(28,radius+8);
            // Keep the full slot across frames. When it becomes blocked, move
            // to the nearest clear slot rather than flipping across the cut.
            box=default;
            Vector2 anchor=default;
            float best=float.PositiveInfinity;
            int chosen=-1;
            for (int attempt=-1;attempt<labelSides.Length*4;attempt++)
            {
                if (attempt==preferred) continue;
                int index=attempt<0 ? preferred : attempt;
                int direction=index%labelSides.Length, row=index/labelSides.Length;
                var side=labelSides[direction];
                float distance=gap+row*(height+12);
                float x=point.x+side.x*(distance+width*.5f)-width*.5f;
                float y=point.y+side.y*(distance+height*.5f)-height*.5f;
                var candidate=Snap(new Rect(Mathf.Clamp(x,bounds.x,bounds.xMax-width),
                    Mathf.Clamp(y,bounds.y,bounds.yMax-height),width,height));
                if (attempt<0) anchor=candidate.center;
                float travel=(candidate.center-anchor).sqrMagnitude;
                if (travel>=best || Grow(candidate,22).Contains(point) || !Clear(Grow(candidate,3))) continue;
                var margin=Grow(candidate,radius);
                int i=screenLine.Count-1;
                while (i>0 && !SpanIn(margin,screenLine[i-1],screenLine[i],out _,out _)) i--;
                if (i>0) continue;
                chosen=index;
                best=travel;
                box=candidate;
                if (travel==0) break;
            }
            if (chosen<0) return false;
            preferred=chosen;
            return true;
        }

        string DraftLink(Blueprint plan)
        {
            if (PlacementBlocked && !play.UsingPlot && play.NearbyPlot.HasValue) return "Fits nearby  ·  Hold C to preview";
            string Name(TrenchEnd end) => end.Planned ? Join("Planned ",end.Name) : end.Name;
            if (play.AccessLength>0)
                return Join(Phrase("{0} m trench to ",play.AccessLength),Name(play.To),
                    Phrase("  ·  ~{0} s",Game.DirectBuildSeconds(Works.Trench,play.AccessLength)));
            if (play.UsingPlot) return "Fits here";
            if (play.From.Attached || play.To.Attached)
            {
                if (plan.Type is Works.Bunker or Works.MGNest) return Join("Rear attached  ·  ",Name(play.From));
                if (play.From.Attached && play.To.Attached) return Join(Name(play.From),"  /  ",Name(play.To));
                return Join("Linked to ",Name(play.From.Attached ? play.From : play.To));
            }
            if (plan.Line && plan.Type!=Works.Trench && !play.FreePlacement && (play.BuildPoint-play.WorldMouse).sqrMagnitude>.01f)
                return "Aligned  ·  Hold V to place freely";
            if (play.Fitted && !play.Dragging) return "Fitted  ·  Hold V to place freely";
            return null;
        }

        string BuildCursor(float bottom,int length,Color32 color)
        {
            var plan=play.Plan;
            string title=plan.Name;
            if (plan.Line && length>0)
            {
                // The bill rounds up by metre. Keep a 2.8 m draft distinct from 3 m.
                int tenths=Mathf.FloorToInt(play.PreviewMetres*10);
                title=length<=10 ? Join(Number(tenths/10),".",Phrase("{0} m",tenths%10)) : Phrase("{0} m",length);
            }
            else if (play.Conversion!=null) title=plan.Type==Works.Bunker ? "Bunker upgrade" : Join("Adapt · ",plan.Service);
            else if (!plan.Line)
            {
                int bearing=Mathf.RoundToInt(Mathf.Repeat(play.BuildYaw+(play.Front<0 ? 180 : 0),360))%360;
                title=Join(title,Phrase("  {0}°",bearing));
            }
            if (!plan.Line || length>0)
            {
                var at=play.PreviewRoute is { Count:>0 } route ? route[0] : play.Conversion?.Center ?? play.BuildPoint;
                string time=BuildTime(plan.Type,play.PreviewMetres,at,play.Conversion,compact:true);
                title=Join(title,play.Sappers!=null && plan.Type==Works.Trench ? "  ·  Sap " : "  ·  ",time);
            }
            string price=plan.Type==Works.Trench ? "Free" : PlacementPrice(length);
            string link=DraftLink(plan);
            string detail=PlacementBlocked ? PlacementReason(play.Invalid) : plan.Type switch
            {
                Works.ForwardBase when Game.Own.NetworkTier==0 => "All squads gain radios. Share sightings beyond 20 m.",
                Works.ForwardBase when Game.Own.NetworkTier==1 => "Faster orders and reports across the company.",
                Works.Relay => Phrase("Faster messages within {0} m",Game.Own.RelayReach),
                Works.Clinic => Phrase("Care within {0} m when out of fire",Game.Own.MedbayReach),
                Works.Depot => Join(Phrase("{0} stores  ·  Bulk resupply ",plan.StockGoal),Phrase("{0} m",Game.Own.ResupplyReach)),
                Works.Outpost => Phrase("{0} stores  ·  12 posts  ·  First aid",plan.StockGoal),
                Works.ForwardBase => Join(Phrase("Resupply {0} m",Game.Own.ResupplyReach),
                    Phrase("  ·  Infantry ammo {0} m",Skirmish.InfantryReach)),
                Works.Bunker or Works.MGNest => Phrase(plan.Type==Works.Bunker ? "5 posts · Roofed · Narrow arc · {0} m" :
                    "3 posts · Open · Wide arc · {0} m",(int)Person.RangeAgainstInfantry(Role.Line,true)),
                _ => null
            };
            float badge=Length(price,15,Type.Heavy)+16;
            float width=Mathf.Min(440,Mathf.Max(Length(title,17,Type.Heavy)+badge+26,
                Mathf.Max(Length(link,15,Type.Heavy),Length(detail,15))+24));
            float height=36+(link!=null ? 21 : 0)+(detail!=null ? 21 : 0);
            bool training=ShowsTraining && (play.Training.Active || play.Training.Finished);
            reserved.Add(fieldControls);
            if (training) reserved.Add(TrainingBounds);
            if (Station!=null) reserved.Add(stationPanel);
            var bounds=Rect.MinMaxRect(8,objectiveBounds.yMax+VoteSpace+6,w-Side-8,bottom-8);
            var path=plan.Line ? play.PreviewRoute : play.AccessLength>0 ? play.AccessRoute : null;
            // A close-up draft can fill the field. Put the quote in the strip then.
            var line=play.AccessLength>0 ? Blueprint.Of(Works.Trench) : plan;
            if (!LineLabel(path,line,mouse,bounds,width,height,ref cursorSide,out var pill))
                return Join(title,"  ·  ",price);
            Debug.Assert(!pill.Contains(mouse) && pill.yMax<bottom && Clear(pill),"Draft quote overlaps a control");
            TopPlate(pill);
            Block(pill.x,pill.y+3,3,pill.height-6,color);
            float x=pill.x+12,y=pill.y+18;
            Text(title,x,y,17,white,Type.Heavy,max:width-badge-26);
            Block(pill.xMax-badge-6,pill.y+6,badge,24,slate);
            Text(price,pill.xMax-badge*.5f-6,y,15,focusGold,Type.Heavy,Align.Center);
            if (link!=null) Text(link,x,y+21,15,calm,Type.Heavy,max:width-24);
            if (detail!=null) Text(detail,x,pill.yMax-18,15,PlacementBlocked ? accent : ice,max:width-24);
            return null;
        }

        static readonly Vector2[] demoOffsets={ new(-6,14),new(3,14),new(-15,7),new(-16,0),new(-9,18),new(2,18) };
        readonly List<Vector2> demoDrag=new(2),demoRoute=new(8);
        (int frame,int tick,TrenchShape shape) demoAt=(-2,-1,default);
        float demoStart;

        bool DemoDragValid()
        {
            if (Game.GroundAt(Works.Trench,demoDrag[0])!=null ||
                Game.PlanLine(Game.Own,Works.Trench,demoDrag,out _,out var from,out var to,demoRoute,shape:play.Shape)!=null ||
                from.Attached || to.Attached) return false;
            foreach (var p in demoRoute)
                if (!play.View.ShowsBlast(p.World(Game.Map.Elevation(p)+1))) return false;
            return true;
        }

        void TrenchDemo(float bottom)
        {
            var home=Game.Sites[0];
            if (home.Lost || home.Capture>0 || Game.BuildError(Works.Trench)!=null ||
                play.Rig.Gliding || play.Rig.Steered || play.Rig.ManuallyZoomed) return;
            var area=Grow(Rect.MinMaxRect(0,Mathf.Max(TrainingBounds.yMax,ticker.yMax),w-Side,bottom),-16);
            bool OnGround(Vector2 p,out Vector2 at) => Project(p.World(Game.Map.Elevation(p)),out at) && area.Contains(at);

            // Pick once on entry. Recheck only that stroke as the battle changes.
            bool pick=Time.frameCount>demoAt.frame+1 || demoAt.shape!=play.Shape;
            bool check=pick || Game.Ticks!=demoAt.tick;
            demoAt=(Time.frameCount,Game.Ticks,play.Shape);
            if (pick)
            {
                demoStart=Time.unscaledTime;
                foreach (var offset in demoOffsets)
                {
                    var center=home.Position+play.Rig.Right*offset.x+play.Rig.North*offset.y;
                    FieldGame.DigPath(center,play.Rig.Right,demoDrag);
                    if (OnGround(demoDrag[0],out _) && OnGround(demoDrag[1],out _) && DemoDragValid()) break;
                    demoDrag.Clear();
                }
            }
            else if (check && demoDrag.Count>0 && !DemoDragValid()) demoDrag.Clear();
            if (demoDrag.Count==0 || !OnGround(demoDrag[0],out var a) || !OnGround(demoDrag[1],out var b) ||
                (b-a).sqrMagnitude<48*48) return;

            // Show the hand's straight motion. The real preview owns the bends and verdict.
            float phase=Mathf.Repeat(Time.unscaledTime-demoStart,2.4f);
            float t=play.MenuMotion ? Mathf.SmoothStep(0,1,(phase-.3f)/1.4f) : 1;
            if (!OnGround(Vector2.Lerp(demoDrag[0],demoDrag[1],t),out var tip)) return;
            if (!play.OverHud && Battlefield.DistanceToLine(mouse,a,b)<22)
            {
                if (PlacementBlocked) return;
                opacity=.32f;
            }
            Trace(a,b,Fade(paper,.55f),1.5f);
            Trace(a,tip,amber,2.5f);
            ArrowHead(b,(b-a).normalized,amber,12);
            Dot(a,17,ink);
            Dot(a,15,amber,true);
            Dot(tip,12,ink);
            Dot(tip,8,white);
            opacity=1;
        }

        void Placement()
        {
            if (play.PickingPoint)
            {
                bool onMap=chart.Contains(mouse);
                if (onMap) hint=null;
                bool hit=onMap || !ExpandedMap && !play.OverHud;
                var tint=amber;
                string reach="Pick on the field or map  /  Esc cancels";
                if (play.Mode==Tool.FieldPoint && hit)
                {
                    var point=play.MissionPoint;
                    var op=play.FieldChoice;
                    var error=Game.FieldOrder(play.First,op,point,false);
                    bool risk=op==FieldOp.Trigger && Game.MineDanger(play.First,point);
                    tint=error!=null || risk ? accent : ice;
                    reach=Join(FieldLabel(op),"  /  ",error ?? (risk ? "Friendlies nearby  /  Click to trigger" : "Click to confirm  /  Esc cancels"));
                    TargetMark(SupportScreen(point,onMap),tint,18);
                    float radius=op switch
                    {
                        FieldOp.Jam=>Skirmish.JamRadius,
                        FieldOp.Illuminate=>Skirmish.LightRadius,
                        FieldOp.AP or FieldOp.AT or FieldOp.IED or FieldOp.Alarm or FieldOp.Decoy=>Skirmish.MineRadius,
                        _=>0
                    };
                    if (radius>0 && (!onMap || ExpandedMap))
                        SupportRing(onMap ? chart : new Rect(0,0,w-Side,h),onMap,point,radius,tint,true);
                }
                else if (play.Mode==Tool.DroneStrike && hit)
                {
                    int key=DiveTarget(out var aim);
                    var error=Game.DiveError(play.First,key,out bool danger);
                    tint=error!=null || danger ? accent : amber;
                    reach=error ?? (danger ? "Friendlies nearby  /  Click to dive" : "Click to dive  /  Drone will be lost");
                    if (key>=0)
                    {
                        var spot=SupportScreen(aim,onMap);
                        bool mini=onMap && !ExpandedMap;
                        float radius=mini ? 8 : 16;
                        Brackets(new Rect(spot.x-radius,spot.y-radius,2*radius,2*radius),danger || error!=null ? accent : white);
                        if (error==null && !mini)
                            SupportRing(onMap ? chart : new Rect(0,0,w-Side,h),onMap,aim,BlastCharge.Rocket.FragmentRadius,tint,true);
                    }
                }
                else if (play.Mode==Tool.Patrol && hit)
                {
                    var team=Game.Sections(Game.Viewer)[play.First.Id];
                    var point=play.MissionPoint;
                    var error=Game.PatrolError(play.First,point);
                    tint=error!=null ? accent : ice;
                    var order=error ?? (play.ShiftHeld ? "Click to hover" : "Click to orbit  /  Shift to hover");
                    reach=Join(Metres(Vector2.Distance(team.Position,point)),"  /  ",order);
                }
                else if (hit)
                {
                    var g=play.First;
                    var point=play.MissionPoint;
                    string error=play.MissionError(point);
                    tint=MissionTint(error);
                    TargetMark(SupportScreen(point,onMap),tint,Profile.RocketBattery(g.Role) && (!onMap || ExpandedMap) ? 10 : 24);
                    string order=error ?? (play.MissionSmoke ? "Click for smoke" :
                        Game.MissionDanger(g,point) ? "Friendlies nearby  /  Click to fire" :
                        g.Stats.CanScreen ? "Click to fire  /  Shift for smoke" : "Click to fire");
                    reach=Join(Metres(Vector2.Distance(g.Position,point)),"  /  ",order,Join("  /  ",MissionReach(g.Stats)));
                }
                Tag(reach,new Vector2((w-Side)*.5f,ExpandedMap?h-22:card.width>0?card.y-26:h-40),tint,16);
                return;
            }
            float row=PlacementY(out var palette);
            if (play.Mode==Tool.Rally)
            {
                string problem=play.OverHud ? null : play.Invalid;
                Tag(Join(problem ?? "Click where new units should go","    [Esc] Cancel"),new Vector2((w-Side)*.5f,row),problem==null ? amber : paper,16);
                return;
            }
            var plan=play.Plan;
            int length=play.OverHud ? 0 : play.PreviewLength;
            bool invalid=PlacementBlocked;
            var color=invalid?new Color32(255,85,76,255):new Color32(93,247,150,255);
            if (!plan.Line && !play.OverHud && play.Conversion==null)
            {
                var center=play.BuildPoint;
                var front=Footprint.ToWorld(new Vector2(0,play.Front*plan.Depth*.5f),center,play.BuildYaw);
                float y=Game.Map.Natural(center)+.35f;
                Place(center.World(y),out var a);
                Place(front.World(y),out var b);
                // A valid gun already has a terrain-following outline. Keep refusals visible over roofs.
                if (invalid || plan.Type is not (Works.MGNest or Works.Bunker))
                {
                    Vector2 Corner(int i) => plan.Type==Works.Outpost ? Skirmish.PostRingPoint(center,play.BuildYaw,i) :
                        Footprint.ToWorld(new Vector2((i==1 || i==2 ? .5f:-.5f)*plan.Width,(i>=2 ? .5f:-.5f)*plan.Depth),center,play.BuildYaw);
                    int sides=plan.Type==Works.Outpost?Skirmish.PostRingSides:4;
                    var previous=Corner(sides-1);
                    bool visible=Place(previous.World(Game.Map.Natural(previous)+.3f),out var last);
                    for (int i=0;i<sides;i++)
                    {
                        var next=Corner(i);
                        bool seen=Place(next.World(Game.Map.Natural(next)+.3f),out var q);
                        if (visible && seen && SpanIn(FieldArea,last,q,out var start,out var end))
                        {
                            Stroke(start,end,5,shadow);
                            Stroke(start,end,2.8f,color);
                        }
                        visible=seen;
                        last=q;
                    }
                    DirectionArrow(b,(b-a).normalized,color,42);
                }
                reserved.Add(Rect.MinMaxRect(Mathf.Min(a.x,b.x)-14,Mathf.Min(a.y,b.y)-14,
                    Mathf.Max(a.x,b.x)+14,Mathf.Max(a.y,b.y)+14));
                if (invalid && play.NearbyPlot is Vector2 plot && Project(plot.World(Game.Map.Natural(plot)+.4f),out var projected))
                {
                    float x=Mathf.Clamp(projected.x,32,w-Side-32);
                    float top=objectiveBounds.yMax+VoteSpace;
                    if (x+16>fieldControls.x) top=Mathf.Max(top,fieldControls.yMax);
                    if (ShowsTraining && (play.Training.Active || play.Training.Finished) && x-16<TrainingBounds.xMax)
                        top=Mathf.Max(top,TrainingBounds.yMax);
                    var candidate=new Vector2(x,Mathf.Clamp(projected.y,top+18,palette.y-18));
                    if ((candidate-mouse).sqrMagnitude>56*56)
                    {
                        if ((candidate-projected).sqrMagnitude>36) DirectionArrow(candidate,(projected-candidate).normalized,calm,21);
                        reserved.Add(new Rect(candidate.x-16,candidate.y-16,32,32));
                        Dot(candidate,27,ink);
                        Dot(candidate,26,calm,true);
                        Text("C",candidate.x,candidate.y,16,calm,Type.Heavy,Align.Center);
                    }
                }
            }
            if (plan.Type==Works.Trench && play.Training.LearningBuild && !play.Dragging && !play.Linking)
                TrenchDemo(palette.y);
            string quote=!play.OverHud && !play.BuildPending ? BuildCursor(palette.y,length,color) : null;
            BuildStrip(palette,length,quote);
        }
    }
}
