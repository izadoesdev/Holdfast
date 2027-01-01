using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        readonly Vector2[] footprint=new Vector2[10], clipping=new Vector2[10];

        // Work sites and clinics embed the map beside their base report.
        bool CornerMap => !ExpandedMap && !TabsHigh && !(ColumnOpen && column.Folds);
        internal const float CornerPad=4;
        float CornerWidth => ExpandedMap ? 232 : column.Map.width-2*CornerPad;
        // Riding along the way ahead comes first: where the map would take a third of the picture it is a fifth.
        Rect InsetFrame
        {
            get
            {
                var frame=column.Map;
                if (!LowView || !column.Folds) return frame;
                float width=w*.2f, height=frame.height*width/frame.width;
                return new Rect(frame.xMax-width,StoresPlate.yMax+Gap,width,height);
            }
        }
        Rect FieldInset => Grow(InsetFrame,-CornerPad);
        float MapTool => Mathf.Max(Points(32,28),32/Scale);
        // The far corner from the north mark. Side by side, or one above the other
        // where they would cover a town, and higher where an army has its headquarters in that corner.
        Rect MapTools
        {
            get
            {
                float size=MapTool, foot=chart.yMax;
                int count=play.Watching?1:2;
                var tools=new Rect(chart.xMax-count*size,foot-size,count*size,size);
                var layout=Game.Map.Layout;
                bool Covers(Vector2 point,float radius) => new Rect(MapPoint(point)-Vector2.one*radius,2*radius*Vector2.one).Overlaps(tools);
                bool free=true;
                foreach (var town in Game.Towns) free&=!Covers(town.Center,11);
                for (int i=0;i<layout.Armies;i++) free&=!Covers(layout.homes[i],SiteSign*.5f);
                if (free) return tools;
                tools=new Rect(chart.xMax-size,foot-count*size,size,count*size);
                for (int i=0;i<layout.Armies;i++)
                    if (Covers(layout.homes[i],SiteSign*.5f)) tools.y=MapPoint(layout.homes[i]).y-SiteSign*.5f-CornerPad-tools.height;
                return tools;
            }
        }

        // Towns are landmarks. Reserve their true positions before placing the mobile signs.
        // On the corner map the letters and the bases stay where they are, and units keep this far from them.
        const float Anchored=4;

        Rect ReserveLetter(Vector2 center)
        {
            var badge=new Rect(MapPoint(center)-Vector2.one*14,Vector2.one*28);
            reserved.Add(Grow(badge,Anchored));
            cornerTargets.Add((badge,center));
            return badge;
        }

        void CornerLetters()
        {
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                var badge=ReserveLetter(town.Center);
                TownDiamond(i,badge.center,Signs.Middle);
                InterceptMark(i,badge.center);
                if (Hitbox(badge,Action.TownLabel,id:i)) hint=TownHint(town);
            }
        }

        // On the corner map a mark stands beside a letter or a base's sign, and at the edge of the land it is whole.
        readonly List<(Rect badge,Vector2 point)> cornerTargets=new();
        Rect CornerPlace(Vector2 point,float width,float height)
        {
            var center=MapPoint(point);
            var badge=FitMapGrid(center,width,height,chart,24);
            if (!Clear(badge))
            {
                // The usual neighbouring positions are full. Use the nearest empty slot in the inset.
                float best=float.PositiveInfinity;
                for (float y=chart.y;y<=chart.yMax-height;y+=height*.5f)
                    for (float x=chart.x;x<=chart.xMax-width;x+=width*.5f)
                    {
                        var slot=new Rect(x,y,width,height);
                        float distance=(slot.center-center).sqrMagnitude;
                        if (distance>=best || !Clear(slot)) continue;
                        best=distance;
                        badge=slot;
                    }
            }
            reserved.Add(badge);
            cornerTargets.Add((badge,point));
            return badge;
        }

        // Resolve clicks in paint order. Dragging and zooming use the unmodified terrain projection.
        internal Vector2 MapTarget(Vector2 screen)
        {
            var p=ToHud(screen);
            for (int i=cornerTargets.Count-1;i>=0;i--)
                if (cornerTargets[i].badge.Contains(p)) return cornerTargets[i].point;
            return ToMap(screen);
        }

        // The land already shows the district's roofs. Only what was built and what somebody holds gets a mark.
        bool MarkedBuilding(Structure b) => ShowChartBuilding(b) && (b.BuiltBy!=0 || Occupied(b));

        Rect ViewArrow => new(chart.min,Vector2.one*(Cell(Signs.Small)+Gap));

        // The way from the arrow's middle to the pointer.
        internal float ArrowBearing(Vector2 screen)
        {
            var way=ToHud(screen)-ViewArrow.center;
            return Mathf.Atan2(way.x,-way.y)*Mathf.Rad2Deg;
        }

        // One thing after the other through the frame's guard. What can't be drawn is missing alone.
        void DistrictMarks()
        {
            Viewport();
            if (ExpandedMap && layer==MapLayer.Field) Draw(static h => h.RadioRings(true));
            if (FieldLayer==MapLayer.Supply)
                Frame.Each(this,Units.Count,static (h,i) => h.MapSupply(h.Units[i]),static (h,i) => Frame.Of(h.Units[i]));
            if (play.Mode==Tool.Build) Draw(static h => h.MapDraft());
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
            if (!ExpandedMap && !LowView)
            {
                // It points where the view looks. North is up on this map.
                bool turn=Hitbox(ViewArrow,Action.FaceNorth,"Drag to turn the view · Click for north");
                Marked("north",ViewArrow.center,turn?white:plain,play.Rig.Bearing);
            }
            // The inset draws inside a reserved field panel. Its labels only
            // compete with other inset labels, then field tooltips resume.
            if (ExpandedMap)
            {
                ClearReservations();
                if (!play.Watching)
                {
                    if (LayersOpen && Survey) reserved.Add(LayerBox);
                    reserved.Add(StoresPlate);
                    reserved.Add(TabRow);
                }
                reserved.Add(Grow(TimePlate,4));
                if (speedsOpen) reserved.Add(SpeedChoices);
                reserved.Add(MapBar);
                reserved.Add(objectiveBounds);
                if (TrainingVisible) reserved.Add(Grow(TrainingBounds,8));
                if (Survey)
                {
                    if (!play.Watching) reserved.Add(SurveyKeys);
                    if (quickRoster.width>0) reserved.Add(quickRoster);
                    if (PlatesShown) reserved.Add(card);
                    if (layer==MapLayer.Control) reserved.Add(LegendBounds);
                    if (ZoomedDistrict) reserved.Add(LocatorBounds);
                }
                else reserved.Add(Drawer);
                if (alertRail.width>0) reserved.Add(alertRail);
                if (DistrictRadio && play.First!=null) reserved.Add(RadioLinkBounds);
                ChartGrid();
            }
            else
            {
                insetStart=reserved.Count;
                reserved.Add(ViewArrow);
                reserved.Add(MapTools);
                cornerUnits.Clear();
            }
            // A dug trench is a dark cut between two light banks, never wider than it is.
            float dug=Mathf.Max(ExpandedMap?1.8f:1,1.4f*chart.width/DistrictWindow.width), bank=dug+(ExpandedMap?2.2f:1.4f);
            foreach (var cut in Game.Map.Cuts) ChartStroke(MapPoint(cut.a),MapPoint(cut.b),bank,Fade(paper,.5f));
            foreach (var cut in Game.Map.Cuts) ChartStroke(MapPoint(cut.a),MapPoint(cut.b),dug,ink);
            foreach(var line in Game.Map.Defences)
            {
                ChartStroke(MapPoint(line.a),MapPoint(line.b),(ExpandedMap?3:1.4f)*(line.type==Works.Barrier?1.7f:1),line.type==Works.Wire?Fade(paper,.8f):line.type==Works.TankTraps?muted:white);
            }
            Frame.Each(this,Game.Map.Defences.Count,static (h,i) => h.DefenceDot(i));
            Draw(static h => h.HudPhone());
            foreach (var lane in Game.Engineering.Passages)
                if (lane.side==Game.Viewer) ChartStroke(MapPoint(lane.at-lane.along*3),MapPoint(lane.at+lane.along*3),ExpandedMap?4:2,friendlyMark);
            if (play.Mode==Tool.Select) Draw(static h => h.OrderedTarget(true));
            Draw(static h => h.GroundSigns());
            Frame.Each(this,Units.Count,static (h,i) => h.MapUnit(h.Units[i]),static (h,i) => Frame.Of(h.Units[i]));
            if (ExpandedMap)
            {
                ReserveTowns();
                Draw(static h => h.LayOutSigns());
            }
            else foreach (var contact in play.Picture.Values) Frame.Part((h:this,contact),static x => x.h.MapContact(x.contact));
            Draw(static h => h.AllySigns(true));
            if (!ExpandedMap) Frame.Each(this,cornerUnits.Count,static (h,i) => h.DrawCornerUnit(h.cornerUnits[i]));
            Draw(static h => h.SupportOverlay(true));
            if (DistrictOpen && !play.Watching) Draw(static h => h.HudCapture());
            if (!ExpandedMap)
            {
                Draw(static h => h.FriendSigns(true));
                reserved.RemoveRange(insetStart,reserved.Count-insetStart);
                insetStart=-1;
                return;
            }
            Draw(static h => h.TownNames());
            Draw(static h => h.ContactClocks());
            if (homeBadge.width>0) Draw(static h => h.HomeLabel(h.homeBadge));
            Draw(static h => h.MapOrders());
            // Draw the unit faces over street leaders and detached-member marks.
            Draw(static h => h.EnemyCounters());
            Draw(static h => h.Counters());
            Draw(static h => h.PaintLabels());
            Draw(static h => h.FriendSigns(true));
        }

        // What stands still, on the maps and in the field from high up: buildings, bases, works and the marks of an order.
        void GroundSigns()
        {
            Frame.Each(this,notedHouses.Count,static (h,i) => h.MapBuilding(h.Buildings[h.notedHouses[i]]),static (h,i) => Frame.Of(h.Buildings[h.notedHouses[i]]));
            if (!Large) Draw(static h => h.CornerLetters());
            Draw(static h => h.MapSites());
            Frame.Each(this,RivalCount,static (h,r) => h.MapRival(h.RivalAt(r)));
            var jobs=Game.WorksInProgress;
            Frame.Each((h:this,jobs),jobs.Count,static (x,i) => x.h.MapWork(x.jobs[i]),static (x,i) => Frame.Of(x.jobs[i]));
            if (Game.HasRally && Spot(Game.Rally) is var rally && Sees(rally)) Marked("rally",rally,white);
            foreach (var flag in Game.OwnDesk.WhiteFlags)
            {
                var at=Spot(flag.point);
                if (!Sees(at)) continue;
                Marked("flag",at,white);
                if ((at-mouse).sqrMagnitude<81) hint="Enemy surrendered";
            }
        }

        void DefenceDot(int i)
        {
            var line=Game.Map.Defences[i];
            if (!KnownBuilder(line.side,Game.Viewer,play.View.RevealEnemies)) return;
            var middle=Spot((line.a+line.b)*.5f);
            if (!(OverGround ? Sees(middle) : Grow(chart,ExpandedMap?-4:-2).Contains(middle))) return;
            Dot(middle,Large?8:4,ink);
            Dot(middle,Large?5:2,OwnerTint(line.side));
            if (Large && (middle-mouse).sqrMagnitude<36)
                hint=Join(Blueprint.Of(line.type).Name," · ",OwnerName(line.side));
        }

        void LayOutSigns()
        {
            LayOutUnits();
            LayOutContacts();
            // The lines to their places lie under every sign.
            Frame.Each(this,shownCount,static (h,i) => h.DrawStem(h.shown[i]),static (h,i) => Frame.Of(h.Units[h.shown[i]]));
        }

        void TownNames() =>
            Frame.Each(this,Game.Towns.Count,static (h,i) => h.ChartTown(i),static (h,i) => (h.Game.Towns[i].Name,h.Game.Towns[i].Center));

        void MapSupply(Group g)
        {
            if (Game.SupplyFor(g) is SupplyLine line)
                RouteStroke(line.Source.Position,line.Destination?.Position??line.Target.Position,line.Destination?.Priority==Urgency.Paused?muted:white);
        }

        void MapBuilding(Structure b)
        {
            if (!MarkedBuilding(b)) return;
            var known=Known(b);
            var p=Spot(b.Center);
            if (!Sees(p)) return;
            float size=Large?7:4.5f;
            Paint(new Rect(p.x-size*.5f-1,p.y-size*.5f-1,size+2,size+2),ink);
            var tint=known.entry.Active ? white : BuildingTint(b,known.side);
            if (b.CrewWork) ChartPlot(b.Row,b.Center,b.Yaw,size,tint);
            Paint(new Rect(p.x-size*.5f,p.y-size*.5f,size,size),tint);
        }

        Rect homeBadge;
        void MapSites()
        {
            homeBadge=default;
            LayOutSites(Game.Sites);
            Frame.Each(this,siteSigns.Count,static (h,k) => h.MapSite(h.siteSigns[k]),static (h,k) => Frame.Of(h.Game.Sites[h.siteSigns[k].index]));
            if (Game.Inbound.OnMap) Vehicle(Spot(Game.Inbound.Position));
        }

        void MapSite((int index,Rect badge) sign)
        {
            var (i,badge)=sign;
            var site=Game.Sites[i];
            ChartSite(badge,site,site.Lost,site==Game.Own.Depot?white:friendlyMark);
            if (Large && i==0 && !site.Lost) homeBadge=badge;
            if (!OverGround && !site.Lost && site.Truck is { Supply: { Convoy:true } } truck && Units[truck.Id] is { EnRoute:true } driver &&
                (FieldLayer==MapLayer.Supply || badge.Contains(mouse)))
                MapPath(Way(driver),1.35f,site.Linked?friendlyMark:white);
            if (!site.Lost && site.Node && Site.LowSupply(Game.ReportedStores(site),site.Goal))
                Block(badge.x,badge.yMax-3,badge.width,3,white);
            var (action,text)=site.Lost ? (Action.LocateBase,null) : site.Plan switch
            {
                { Base:true }=>(Action.Base,null),
                { Type:Works.Depot }=>(Action.Depot,null),
                { Ring:true }=>(Action.Outpost,"Choose which teams it gets by itself"),
                { Medical:true }=>(Action.Care,"See the wounded and request medics"),
                _ when PlainService(site)=>(Action.Care,site.Plan.Description),
                _=>(Action.LocateBase,(string)null)
            };
            if (Hitbox(badge,action,text,i) && text==null)
                hint=site.Lost ? Join(site.Name," (lost)") : !site.Node ? site.Name :
                    Join(site.Name," · ",StockReport(site),action==Action.Base && ExpandedMap ? BaseHint(i) : null);
        }

        // Enemy buildings use the same visibility as the field.
        void MapRival(Force enemy)
        {
            LayOutSites(enemy.Sites);
            Frame.Each((h:this,enemy),siteSigns.Count,static (x,k) => x.h.MapRivalSite(x.enemy,x.h.siteSigns[k]),
                static (x,k) => Frame.Of(x.enemy.Sites[x.h.siteSigns[k].index]));
            if (play.View.RevealEnemies) RivalTraffic(enemy);
        }

        void MapRivalSite(Force enemy,(int index,Rect badge) sign)
        {
            var (i,badge)=sign;
            var site=enemy.Sites[i];
            bool taken=play.View.RivalSiteTaken(enemy,i);
            ChartSite(badge,site,taken,OwnerTint(enemy.Side));
            if (Hitbox(badge,Action.Enemy,null,EnemySiteId(enemy,i)))
                hint=Join(Game.Relative(site.Side)==1?"Allied ":"Enemy ",RivalSiteName(site,i),taken?" (taken)":Join(" · ",SiteAction(site)));
        }

        void MapWork(Assignment job)
        {
            // The ground itself shows a line being dug.
            if (OverGround) { }
            else if (job.Line && job.Faces.Count>0)
                foreach (var face in job.Faces) MapPath(job.Path,ExpandedMap?2.6f:1.3f,white,face.Open,face.To);
            else if (job.Line) MapPath(job.Path,ExpandedMap?2.6f:1.3f,white);
            var p=Spot(job.Line ? job.Focus : job.Start);
            if (!Sees(p)) return;
            if (!Large) { if (!job.Line) Dot(p,6,white,true); return; }
            var badge=SignAt(p,Vector2.one*SiteSign);
            if (!Clear(badge)) { Dot(p,9,friendlyMark,true); return; }
            reserved.Add(badge);
            // Half there: it is being built.
            Marked(job.Plan.Icon,p,Fade(friendlyMark,.6f));
            if (Hitbox(badge,job.Plan.Ring ? Action.PlanWatch : Action.WorkSite,null,job.Ticket))
                hint=Join(job.Name," · ",WorkLabel(job),Join(" · ",WorkHint(job)));
        }

        // Its route, what it fires at and its drone. Collect the corner signs before placing any of them.
        void MapUnit(Group g)
        {
            if (!OnMap(g)) return;
            bool picked=CounterPicked(g.Id);
            bool inspect=hover==(Action.Group,g.Id);
            Vector2 p=MapPoint(g.Position);
            if (g.ActiveOrder && (picked || inspect))
            {
                var last=p;
                var way=Way(g);
                foreach(var point in way)
                {
                    Vector2 q=MapPoint(point);
                    if (SpanIn(chart,last,q,out var start,out var end))
                    {
                        Stroke(start,end,3,shadow);
                        Stroke(start,end,1.65f,g.Pending?white:friendlyMark);
                    }
                    last=q;
                }
                if (!ExpandedMap && way.Count>0 && chart.Contains(last)) Dot(last,9,white,true);
            }
            if (picked && !ShowSupport(g) && Profile.Indirect(g.Role) && Game.MissionPoint(g) is Vector2 target)
            {
                var mark=MapPoint(target);
                ChartStroke(p,mark,3,shadow);
                ChartStroke(p,mark,1.5f,white);
                if (chart.Contains(mark)) TargetMark(mark,white,14);
            }
            if (g.Role==Role.Drone && !(picked && ShowSupport(g)) && (picked || ExpandedMap) && Game.DronePose(g,play.View.tickFraction,out var drone))
            {
                var air=MapPoint(drone.Ground());
                if (picked && g.Scouting) ChartRing(drone.Ground(),VehicleLibrary.DroneRadius,Fade(paper,.8f));
                if (picked) ChartStroke(p,air,1,Fade(paper,.52f));
                if (chart.Contains(air) && (picked || (air-p).sqrMagnitude>144))
                {
                    Marked(g.Stats.Sign,air,friendlyMark);
                    if (ExpandedMap) reserved.Add(SignAt(air,Vector2.one*SiteSign));
                }
            }
            if (ExpandedMap || !chart.Contains(p)) return;
            CornerFriend(g,picked || Lit(g));
        }

        internal static byte MapFire(Group g,int now) =>
            g.LostAt<0 && g.ReportedAt>=0 && now-g.ReportedAt<Group.FireQuietTicks ? g.FireFrom : (byte)0;

        struct CornerUnit
        {
            public Vector2 Point,At;
            public Group Unit;
            public int Side,Key,Count,Fire;
            public bool Picked,Incoming,Seen,Heard;
            public string Warning;
            // What stands here, and with it the dearest of the other arm: men beside vehicles, or vehicles beside men.
            public Profile Type,Beside;
        }
        readonly List<CornerUnit> cornerUnits=new();

        void CornerFriend(Group g,bool picked=false)
        {
            var mark=new CornerUnit { Point=g.Position,Unit=g,Type=g.Stats,Side=g.Side,Picked=picked,Fire=MapFire(g,Game.Ticks) };
            if (g.Side==Game.Viewer)
            {
                ref var track=ref tracks[g.Id];
                mark.Incoming=track.Incoming || g.UnderFire;
                mark.Warning=track.Heard;
            }
            GatherCorner(mark);
        }

        void MapContact(in Sighting contact)
        {
            if (!play.View.ContactMark(contact,out var point,out bool live,out bool held)) return;
            int side=Game.ContactSide(contact.Key);
            GatherCorner(new CornerUnit { Point=point,Key=contact.Key,Side=side,Type=side==0 ? null : contact.Stats,
                Seen=live || held,Heard=contact.ByEar && !live && !held });
        }

        // One location per side. The picture and the click both belong to the same representative.
        void GatherCorner(CornerUnit mark)
        {
            mark.At=MapPoint(mark.Point);
            if (!chart.Contains(mark.At)) return;
            mark.Count=1;
            for (int i=0;i<cornerUnits.Count;i++)
            {
                var other=cornerUnits[i];
                if (other.Side!=mark.Side || other.Heard!=mark.Heard) continue;
                var gap=other.At-mark.At;
                // Whoever would lie under the widest plate of another shares it. The selected have one of their own.
                if (Mathf.Abs(gap.x)>=2*Cell(Signs.Small) || Mathf.Abs(gap.y)>=Cell(Signs.Small) || other.Picked!=mark.Picked) continue;
                bool takes=mark.Seen && !other.Seen;
                var leader=takes ? mark : other;
                leader.Beside=null;
                Meet(takes ? other.Type : mark.Type);
                Meet(other.Beside);
                void Meet(Profile type)
                {
                    if (type==null || leader.Type==null || type.Human==leader.Type.Human) return;
                    var army=Game.Own.Faction;
                    if (leader.Beside==null || type.CostFor(army)>leader.Beside.CostFor(army)) leader.Beside=type;
                }
                leader.Count=other.Count+1;
                leader.Fire=other.Fire|mark.Fire;
                leader.Incoming=other.Incoming || mark.Incoming;
                leader.Warning=other.Warning ?? mark.Warning;
                cornerUnits[i]=leader;
                return;
            }
            cornerUnits.Add(mark);
        }

        void DrawCornerUnit(CornerUnit mark)
        {
            var unit=mark.Unit;
            bool enemy=unit==null;
            var report=enemy ? play.Picture[mark.Key] : default;
            float cell=Cell(Signs.Small);
            string count=mark.Count>1 ? Number(mark.Count) : null;
            float words=count==null ? 0 : Length(count,Letters.Small,Type.Heavy)+2, wide=mark.Beside==null ? cell : 2*cell;
            var badge=CornerPlace(mark.Point,wide+words,cell);
            var p=new Vector2(badge.x+cell*.5f,badge.center.y);
            bool warning=mark.Incoming || mark.Fire!=0 || mark.Warning!=null;
            var tint=enemy ? ContactTint(report,enemyMark,mark.Seen) : mark.Picked ? white : friendlyMark;
            if (enemy ? !mark.Seen : mark.Side!=Game.Viewer) tint=Fade(tint,.65f);
            if (mark.Heard) HeardContact(p,report,false);
            else if (!enemy || mark.Side!=0) Marked((enemy ? report.Stats : unit.Stats).Sign,p,tint);
            else Marked("question",p,tint);
            if (mark.Beside!=null) Marked(mark.Beside.Sign,p+Vector2.right*cell,tint);
            if (count!=null)
            {
                shadowed=true;
                Text(count,badge.x+wide+1,p.y,Letters.Small,tint,Type.Heavy);
                shadowed=false;
            }
            if (mark.Picked || warning) Border(Grow(badge,1),warning ? enemyMark : white,Hairline);
            if (enemy) ChartContactHint(p,mark.Key);
            else if (badge.Contains(mouse) && mark.Warning!=null) hint=mark.Warning;
            // Incoming alone reports no direction. Never infer one from an enemy position.
            for (int i=0,mask=mark.Fire;mask!=0;mask>>=1,i++)
            {
                if ((mask&1)==0) continue;
                var dir=MapBearing(i);
                var tip=p+dir*(cell*.5f+3);
                var (a,b)=ArrowBase(tip,dir);
                ClippedLine(chart,a,tip,enemyMark,1.5f);
                ClippedLine(chart,b,tip,enemyMark,1.5f);
            }
        }

        void MapOrders()
        {
            // The roster keeps stacked units selectable. Only one call sign needs a leader line.
            Group focus=play.First;
            foreach (var g in Units)
            {
                if (!OnMap(g)) continue;
                bool inspect=hover==(Action.Group,g.Id);
                if (inspect) focus=g;
                if ((inspect || CounterPicked(g.Id)) && g.ActiveOrder && Way(g) is { Count: >0 } way)
                    Destination(MapPoint(way[^1]),g,chart,CounterPicked(g.Id));
            }
            if (focus!=null && !CounterPicked(focus.Id) && OnMap(focus))
                Marker(MapPoint(focus.Position),focus.Call,focus.Pending || OrderProblem(focus) ? MessageTime(focus) : null,
                    null,white,Action.Group,focus.Id,ChartInterior,ChartKey|focus.Id,true);
        }

        Rect MapSignFrame
        {
            get
            {
                var land=LandPlate;
                return Grow(Rect.MinMaxRect(Mathf.Max(chart.x,land.x),Mathf.Max(chart.y,land.y),
                    Mathf.Min(chart.xMax,land.xMax),Mathf.Min(chart.yMax,land.yMax)),-3);
            }
        }

        Rect FitMapGrid(Vector2 centre,float width,float height,Rect frame,float limit=float.PositiveInfinity)
        {
            Rect At(Vector2 p) => new Rect(Mathf.Clamp(p.x-width/2,frame.x,frame.xMax-width),
                Mathf.Clamp(p.y-height/2,frame.y,frame.yMax-height),width,height);
            var origin=At(centre);
            if (Clear(origin)) return origin;
            var best=origin;
            float distance=float.PositiveInfinity;
            void Try(Vector2 p)
            {
                var r=At(p);
                float d=(r.center-centre).sqrMagnitude;
                if (d>=distance || d>limit*limit || !Clear(r)) return;
                distance=d;
                best=r;
            }
            foreach (var obstacle in reserved)
            {
                if (!obstacle.Overlaps(origin)) continue;
                Try(new Vector2(centre.x,obstacle.y-height/2-3));
                Try(new Vector2(centre.x,obstacle.yMax+height/2+3));
                Try(new Vector2(obstacle.x-width/2-3,centre.y));
                Try(new Vector2(obstacle.xMax+width/2+3,centre.y));
            }
            if (float.IsInfinity(distance))
            {
                if (float.IsInfinity(limit))
                    for (int i=1;i<20;i++) Try(Candidate(i,centre,width,height,0,frame).center);
                else
                    for (int j=1;j<=3 && float.IsInfinity(distance);j++)
                        for (int i=1;i<=12;i++) Try(centre+supportCircle[i*12]*(j*limit/3));
            }
            return best;
        }

        // The buildings of one side whose signs have room on the map. A yard's stand closer together than the signs
        // are wide: there the base stands for them, and for the trucks among them, until the map is near enough.
        readonly List<(int index,Rect badge)> siteSigns=new();
        float SiteSign => Cell(Signs.Small);
        void LayOutSites(List<Site> sites)
        {
            siteSigns.Clear();
            for (int pass=0;pass<2;pass++)
                for (int i=0;i<sites.Count;i++)
                {
                    if ((sites[i].Plan.Base)!=(pass==0) || !play.View.ShowsSite(sites[i])) continue;
                    var p=Spot(sites[i].Position);
                    if (!Sees(p)) continue;
                    var badge=SignAt(p,Vector2.one*SiteSign);
                    if (!Large && !Clear(badge)) badge=FitMapGrid(p,SiteSign,SiteSign,chart,24);
                    if (!OnSiteSign(badge)) siteSigns.Add((i,badge));
                }
        }

        bool OnSiteSign(Rect sign)
        {
            foreach (var (_,badge) in siteSigns) if (Grow(badge,2).Overlaps(sign)) return true;
            return false;
        }

        // At street zoom the plot can extend beyond the readable map sign.
        void ChartPlot(Blueprint plan,Vector2 center,float yaw,float sign,Color32 tint)
        {
            if (OverGround || plan.Ring || plan.Pad) return;
            float scale=chart.width/(SupplyOpen ? supplyWindow.width : DistrictWindow.width);
            if (plan.Radius*scale<=sign*.5f) return;
            var p=SupplyOpen ? OnSupplyMap(center) : MapPoint(center);
            var axis=Footprint.ToWorld(Vector2.right,Vector2.zero,-yaw)*scale;
            var x=axis*plan.Edge(1);
            var y=Vector2.Perpendicular(axis)*plan.Edge(0);
            ChartStroke(p-x-y,p+x-y,1,tint);
            ChartStroke(p+x-y,p+x+y,1,tint);
            ChartStroke(p+x+y,p-x+y,1,tint);
            ChartStroke(p-x+y,p-x-y,1,tint);
        }

        void ChartSite(Rect badge,Site site,bool lost,Color32 tint)
        {
            if (site.Host==null) ChartPlot(site.Plan,site.Position,site.Yaw,badge.width,lost?muted:tint);
            if (!Large) cornerTargets.Add((badge,site.Position));
            if (!SupplyOpen) reserved.Add(Large ? badge : Grow(badge,Anchored));
            Marked(lost?"close":site.Plan.Icon,badge.center,lost?muted:tint);
        }

        // A sign without a plate, with a dark line around it that keeps it readable on any land.
        void Marked(string sign,Vector2 at,Color32 tint,float turn=0)
        {
            float line=Mathf.Max(1,1/Scale);
            var edge=Fade(ink,tint.a/255f);
            Sign(sign,at+new Vector2(-line,-line),Signs.Small,edge,turn:turn);
            Sign(sign,at+new Vector2(line,-line),Signs.Small,edge,turn:turn);
            Sign(sign,at+new Vector2(-line,line),Signs.Small,edge,turn:turn);
            Sign(sign,at+new Vector2(line,line),Signs.Small,edge,turn:turn);
            Sign(sign,at,Signs.Small,tint,turn:turn);
        }

        void TargetMark(Vector2 center,Color32 tint,float diameter)
        {
            Dot(center,diameter+3,ink,true);
            Dot(center,diameter,tint,true);
            Dot(center,4,tint);
        }

        void MapPath(List<Vector2> path,float width,Color32 tint,float skip=0,float until=float.MaxValue)
        {
            for (int i=1;i<path.Count;i++)
            {
                var a=path[i-1];
                var b=path[i];
                float length=Vector2.Distance(a,b);
                if (skip>=until) return;
                float end=until;
                until-=length;
                if (skip>0)
                {
                    if (skip>=length) { skip-=length; continue; }
                    a=Vector2.Lerp(a,b,skip/length);
                    skip=0;
                }
                ChartStroke(MapPoint(a),MapPoint(end<length ? Vector2.Lerp(path[i-1],b,end/length) : b),width,tint);
            }
        }

        string StockReport(Site site)
        {
            int stores=Game.ReportedStores(site);
            if (site==Game.Sites[0]) return Phrase("{0} ammo",stores);
            if (stores<0) return "Nobody has reported what is left";
            return Join(Pair(stores,site.Goal)," ammo · ",ReportLabel(site.ReportedAt));
        }

        (string status,Color32 tint) SiteLabel(Site site,bool supply)
        {
            if (site.Lost) return (site.Capture>0 && site.Capture<1 ?
                Phrase("{0}% reclaimed",Mathf.Min(99,Mathf.RoundToInt((1-site.Capture)*100))) : "Lost",enemyMark);
            if (site.Capture>0) return (Phrase("{0}% overrun",Mathf.Min(99,Mathf.RoundToInt(site.Capture*100))),enemyMark);
            if (!site.Node) return (null,friendlyMark);
            bool home=site==Game.Sites[0];
            if (home && !supply) return (null,friendlyMark);
            int stock=Game.ReportedStores(site);
            string status=home?Phrase("{0} ammo",stock):
                Join(stock<0?"No report yet":Pair(stock,site.Goal),stock<0?null:" ammo",
                    site.Priority==Urgency.Paused?" · paused":null,Game.RadioCut(site)?" · radio cut":null);
            if (stock<0 || site.Priority==Urgency.Paused) return (status,muted);
            bool low=Site.LowSupply(stock,site.Goal);
            return (status,low ? supply?enemyMark:white : friendlyMark);
        }

        string ConvoyName(int truck) => Phrase("Convoy {0}",truck);
        string InboundName => ConvoyName(Game.Inbound.Truck);
        Color32 InboundTint => Game.Sites[0].Lost ? muted : Game.Inbound.Blocked ? enemyMark : white;
        string InboundLabel() => DeliveryTiming.hold ?? (Game.Inbound.State==Freight.Homebound ?
            Game.Inbound.Activity : Join(Game.Inbound.Activity," · ",TimeLabel.Seconds(Game.Inbound.Remaining)));

        string WorkHint(Assignment job)
        {
            var error=Game.HelpError(job,play.Selection);
            if (error!=null) return error==Skirmish.AlreadyAssigned ? "Click to see the work or find the crew" : null;
            return Join("Click to see the work · Right-click to help",WorkSaving(job));
        }

        string WorkSaving(Assignment job)
        {
            if (job.Stalled || play.Selection.Count!=1 || !play.First.Stats.Human) return null;
            int saved=(Game.WorkEta(job)-Game.WorkEta(job,play.First)) ?? 0;
            return saved>0 ? Join(" · Save ~",ReportStamp(saved)) : null;
        }

        internal string WorkLabel(Assignment job,float width=float.PositiveInfinity)
        {
            if (job.Excavating && !job.Stalled)
            {
                string percent=Join(WorkShare(job),"  ·  ~",ReportStamp(Game.WorkEta(job).Value));
                return job.Helpers>0 ? Join(percent,Phrase(job.Type==Works.Trench ? " · {0} digging" : " · {0} working",job.Helpers)) : percent;
            }
            string status=job.Contested ? "Contested" :
                job.Stalled ? Join(Game.Own.Short(job.Paid,job.Staff)," · ",TimeLabel.Seconds(Game.Own.PaidIn(job))) : Game.ExcavatorStatus(job);
            if (job.Progress<=0) return status;
            string line=Unfinished(job,null,status);
            if (Length(line,Letters.Body,Type.Heavy)<=width) return line;
            line=Unfinished(job,null,null);
            return Length(line,Letters.Body,Type.Heavy)<=width ? line : WorkShare(job);
        }

        void RivalTraffic(Force enemy)
        {
            if (!enemy.Inbound.OnMap) return;
            var p=SupplyOpen ? OnSupplyMap(enemy.Inbound.Position) : Spot(enemy.Inbound.Position);
            if (!SupplyOpen || Grow(NetworkBounds,-7).Contains(p)) Vehicle(p,rival:enemy);
        }

        // The scheduled delivery looks like the trucks of the units. Going back empty it is paler. In a yard the base stands for it.
        void Vehicle(Vector2 p,bool field=false,Force rival=null)
        {
            if (!field && ZoomedDistrict && !chart.Contains(p)) return;
            var size=Vector2.one*Cell(Signs.Small);
            // It comes in over the edge of the land with its sign whole.
            if (OverGround && !Sees(p)) return;
            if (!field && !OverGround && chart.Contains(p))
                p=Vector2.Max(chart.min+size*.5f,Vector2.Min(chart.max-size*.5f,p));
            var sign=new Rect(p-size*.5f,size);
            if (!field && !SupplyOpen && OnSiteSign(sign)) return;
            var owner=rival ?? Game.Own;
            var tint=rival==null ? InboundTint : Game.Relative(rival.Side)==1 ? friendlyMark : OpponentTint(rival.Side,Game.Viewer,enemyMark);
            if (!owner.Inbound.Loaded) tint=Fade(tint,.6f);
            Marked(Profile.Roster[(int)Role.Hauler].Sign,p,tint);
            if (!sign.Contains(mouse)) return;
            if (rival==null && !field) hint=Join(InboundName," · ",InboundLabel());
            if (rival!=null && Game.Rules.TeamCount>2) hint=Game.Rules.ArmyName(rival.Side);
        }

        void Viewport()
        {
            // Clip the rotated footprint to the district. Clamping individual
            // corners would move the visible crossings when panning off a bank.
            var land=LandPlate;
            var input=footprint;
            var output=clipping;
            var field=FieldViewport;
            input[0]=MapPoint(play.Rig.ViewCorner(field.min));
            input[1]=MapPoint(play.Rig.ViewCorner(new Vector2(field.xMax,field.yMin)));
            input[2]=MapPoint(play.Rig.ViewCorner(field.max));
            input[3]=MapPoint(play.Rig.ViewCorner(new Vector2(field.xMin,field.yMax)));
            // Close to the ground the camera sees less than the marks cover. From there on the frame only says where.
            var middle=(input[0]+input[2])*.5f;
            float narrow=Mathf.Min((input[1]-input[0]).magnitude,(input[3]-input[0]).magnitude);
            float grow=Mathf.Max(1,(ExpandedMap?40:19)/Mathf.Max(.1f,narrow));
            for (int i=0;i<4;i++) input[i]=middle+(input[i]-middle)*grow;
            var front=(input[2]+input[3])*.5f;
            // Keep the outline at overview zoom without whitening the entire district.
            float coverage=(input[1]-input[0]).magnitude*(input[3]-input[0]).magnitude/(chart.width*chart.height);
            float fill=.045f*Mathf.Clamp01(1-2*coverage);
            int count=4;
            for (int edge=0;edge<4;edge++)
            {
                int axis=edge%2;
                float bound=edge<2 ? Mathf.Max(chart.min[axis],land.min[axis]) : Mathf.Min(chart.max[axis],land.max[axis]);
                var a=input[count-1];
                int n=0;
                for(int i=0;i<count;i++)
                {
                    var b=input[i];
                    bool from=edge<2 ? a[axis]>=bound : a[axis]<=bound;
                    bool to=edge<2 ? b[axis]>=bound : b[axis]<=bound;
                    // A corner on the boundary is already emitted by the inside test.
                    if (from!=to && a[axis]!=bound && b[axis]!=bound)
                        output[n++]=Vector2.Lerp(a,b,(bound-a[axis])/(b[axis]-a[axis]));
                    if (to) output[n++]=b;
                    a=b;
                }
                if (n<3) return;
                count=n;
                (input,output)=(output,input);
            }
            Debug.Assert(count<=8,"Clipping a four-sided view to the map produced extra corners");
            var outline=new System.ReadOnlySpan<Vector2>(input,0,count);
            float weight=Mathf.Max(1.1f,1/Scale);
            // On our bright ground a white line needs a little shade beside it.
            Stroke(outline,weight+1.6f,Fade(ink,ZoomedDistrict?.2f:.38f),closed:true);
            if (fill>0)
                for (int i=2;i<count;i++) Quad(input[0],input[i-1],input[i],input[i],Fade(white,fill),default);
            Stroke(outline,weight,Fade(white,ZoomedDistrict?.5f:.92f),closed:true);
            // Only the real top edge carries the heading, never a clipped bank.
            float size=ExpandedMap ? 7 : 4.5f;
            if (!Grow(chart,-size-3).Contains(front)) return;
            var forward=play.Rig.North;
            var direction=new Vector2(forward.x,-forward.y);
            void Point(float reach,Color32 tint)
            {
                var side=Vector2.Perpendicular(direction)*reach;
                Quad(front+direction*reach,front+side,front-side,front-side,tint,default);
            }
            Point(size+2,Fade(ink,.55f));
            Point(size,white);
        }
    }
}
