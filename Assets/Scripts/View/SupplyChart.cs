using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        Rect supplyWindow;
        float supplyZoom=1;
        Vector2 panStart,panCenter;
        bool panning,tracking,allLabels,showCoverage=true;
        Group dragTruck;
        Vector2 truckPress;
        bool draggingTruck;
        SupplyPoint dropTarget;
        Vector2? selectedStop;
        struct SupplyMark
        {
            public SupplyPoint Point;
            public TruckReport Report;
            public Vector2 Anchor;
            public Rect Pin;
            public int Stack,Count,Waiting;
            public bool Open;
            public bool Grouped => Count>3 && !Open;
        }
        SupplyMark[] supplyMarks=new SupplyMark[64];
        int markCount;
        readonly Dictionary<(int x,int y),int> parkedTrucks=new(16);
        readonly List<(int index,Rect box)> stockLabels=new(32);

        const float SurveyTop=48,SurveyBottom=44;
        Rect MapSpace => new Rect(0,SurveyTop,w-Side,h-SurveyTop-SurveyBottom);
        float DistrictScale => Mathf.Min(MapSpace.width/Game.Map.Width,MapSpace.height/Game.Map.Height);

        // A metre must have exactly the same size on both axes, even on
        // ultrawide displays. Letterbox only when an entire axis is visible.
        void SetSupplyZoom(Vector2 center,float zoom)
        {
            supplyZoom=Mathf.Clamp(zoom,1,19);
            float scale=DistrictScale*supplyZoom;
            var size=Vector2.Min(new Vector2(Game.Map.Width,Game.Map.Height),MapSpace.size/scale);
            // A truck leaving the edge of the district must stay under the
            // tracking reticle. Only manual panning stops at the map boundary.
            var origin=center-size*.5f;
            if (!tracking)
                origin=Vector2.Max(Vector2.zero,Vector2.Min(origin,new Vector2(Game.Map.Width,Game.Map.Height)-size));
            supplyWindow=new Rect(origin,size);
        }

        void MeasureSupply()
        {
            SetSupplyZoom(supplyWindow.center,supplyZoom);
            var size=supplyWindow.size*(DistrictScale*supplyZoom);
            chart=new Rect(MapSpace.center-size*.5f,size);
        }

        internal void SteerSupply(CameraInput input,float dt)
        {
            if (dragTruck!=null) return;
            if (input.Wheel!=0) ZoomSupply(input.Pointer,Mathf.Clamp(input.Wheel,-1,1));
            if (input.Pan==Vector2.zero && input.KeyZoom==0) return;
            tracking=false;
            float speed=supplyWindow.height*play.Rig.PanSpeed*(input.Fast?play.Rig.ShiftBoost:1);
            SetSupplyZoom(supplyWindow.center+input.Pan.normalized*(speed*dt),
                supplyZoom*Mathf.Exp(2.4f*input.KeyZoom*play.Rig.ZoomSpeed*dt));
        }

        // Keep the pin over the drawn vehicle while its stock is still the
        // last reported amount. The view samples the same motion this frame.
        Vector2 TruckPosition(Group g) => g.ReportedAt>=0 && play.View!=null && g.Id<play.View.VisibleGroups?
            play.View.Member(g,0).Ground():g.Position;

        internal void PrepareSupplyShot(float fraction)
        {
            // The canvas can still have last frame's dimensions until its layout pass.
            MeasureScreen(play.Rig.Lens.pixelRect.size,BattleScale);
            if (MapSpace.width<=0 || MapSpace.height<=0) return;
            if (tracking && Game.CanHaul(truck) && truck.ReportedAt>=0)
                SetSupplyZoom(Game.FriendlyMotion(truck,0,fraction).Position,Mathf.Max(supplyZoom,9));
            MeasureSupply();
            float metres=supplyWindow.width/chart.width;
            var offset=new Vector2(w*.5f-chart.center.x,chart.center.y-h*.5f)*metres;
            play.Rig.SurveyShot(supplyWindow.center+offset,h*metres);
        }

        void FitNetwork(bool selected=false,bool onlyIfOutside=false)
        {
            var min=new Vector2(Game.Map.Width,Game.Map.Height);
            var max=Vector2.zero;
            void Include(Vector2 p) { min=Vector2.Min(min,p); max=Vector2.Max(max,p); }
            if (selected && destination.Valid)
            {
                Include(destination.Position);
                Include(Skirmish.SupplyHalt(destination.Site,destination.Group));
                if (truck!=null) Include(truck.Position);
                if (Pickup is Site source) Include(source.Position);
                if (Operating?.Bay is Vector2 bay) Include(bay);
                if (onlyIfOutside && supplyWindow.Contains(min) && supplyWindow.Contains(max)) return;
            }
            else
            {
                foreach (var stop in stops) Include(stop.Position);
                foreach (var stop in fleet) Include(stop.Position);
            }
            var extent=max-min;
            float scale=Mathf.Min(MapSpace.width/Mathf.Max(56,extent.x*1.32f+24),
                MapSpace.height/Mathf.Max(42,extent.y*1.30f+17));
            SetSupplyZoom((min+max)*.5f,extent.x<0?1:scale/DistrictScale);
        }

        void ZoomSupply(Vector2 screen,float steps)
        {
            tracking=false;
            var anchor=ToMap(screen);
            float next=Mathf.Clamp(supplyZoom*Mathf.Pow(1.32f,steps),1,19);
            SetSupplyZoom(anchor+(supplyWindow.center-anchor)*(supplyZoom/next),next);
        }

        internal void StartMapDrag(Vector2 screen)
        {
            tracking=false;
            panStart=screen;
            panCenter=supplyWindow.center;
            panning=false;
        }

        internal bool DragSupply(Vector2 screen,bool released)
        {
            var delta=screen-panStart;
            if (delta.sqrMagnitude>16) panning=true;
            if (panning)
                SetSupplyZoom(panCenter-delta*(supplyWindow.width/(Scale*chart.width)),supplyZoom);
            return released && !panning;
        }

        internal void StartTruckDrag(Group vehicle)
        {
            dragTruck=vehicle;
            truckPress=ToHud(play.Pointer);
        }

        internal void CancelTruckDrag()
        {
            dragTruck=null;
            draggingTruck=false;
            dropTarget=default;
        }

        internal bool UpdateTruckDrag(Action action,int id,bool held,bool released,bool cancel)
        {
            if (dragTruck==null) return false;
            if (cancel || !held && !released || !Game.CanHaul(dragTruck)) { CancelTruckDrag(); return true; }
            if ((ToHud(play.Pointer)-truckPress).sqrMagnitude>36) draggingTruck=true;
            if (draggingTruck)
            {
                dropTarget=action switch
                {
                    Action.SupplySite => FindStop(Game.Sites[id],null),
                    Action.SupplyUnit => FindStop(null,Game.OwnGroups[id]),
                    _ => default
                };
            }
            if (!released) return true;
            if (!draggingTruck) RouteAction(Action.SupplyUnit,dragTruck.Id);
            else if (dropTarget.Valid && (Game.SupplyFor(dragTruck)!=null || IdleTruck(dragTruck)))
            {
                // Release only edits the draft. An active line keeps running
                // through a drag, including when the pointer misses its target.
                tracking=false;
                routeNotice=null;
                InspectTruck(dragTruck);
                editing=Game.SupplyFor(dragTruck);
                InspectStop(dropTarget,true);
                routeStep=Destinations;
                routePage=0;
                FitNetwork(true,onlyIfOutside:true);
            }
            else if (dropTarget.Valid) routeNotice="Truck busy. Its current orders are unchanged.";
            CancelTruckDrag();
            return true;
        }

        void DrawTruckDrag()
        {
            bool busy=Game.SupplyFor(dragTruck)==null && !IdleTruck(dragTruck);
            var tint=busy?accent:dropTarget.Valid?calm:amber;
            var a=OnSupplyMap(TruckPosition(dragTruck));
            var b=dropTarget.Valid?OnSupplyMap(dropTarget.Position):mouse;
            if (ClipSegment(NetworkBounds,ref a,ref b))
            {
                Stroke(a,b,7,Fade(ink,.85f));
                Stroke(a,b,3,tint);
                if (dropTarget.Valid) Dot(b,58,tint,true);
            }
            var prompt=busy?Report(dragTruck).Why:dropTarget.Valid?Join("Preview delivery to ",dropTarget.Name):"Drop on a site or group";
            float width=Length(prompt,16,Type.Heavy)+28;
            var box=new Rect(Mathf.Clamp(mouse.x-width*.5f,chart.x+5,chart.xMax-width-5),
                Mathf.Clamp(mouse.y-71,chart.y+6,chart.yMax-44),width,36);
            Paint(box,ink);
            Border(box,tint);
            Text(prompt,box.center.x,box.center.y,16,tint,Type.Heavy,Align.Center);
            hint=null;
        }

        void SupplyZoomButtons(Rect r)
        {
            StationButton(new Rect(r.x,r.y,28,r.height),"-",Action.SupplyZoom,-1,paper,"Zoom out");
            StationButton(new Rect(r.x+31,r.y,r.width-62,r.height),"Fit network",Action.SupplyZoom,0,ice,"Show every reported site and group");
            StationButton(new Rect(r.xMax-28,r.y,28,r.height),"+",Action.SupplyZoom,1,paper,"Zoom in");
        }

        Vector2 OnSupplyMap(Vector2 p) => new(chart.x+(p.x-supplyWindow.x)*chart.width/supplyWindow.width,
            chart.yMax-(p.y-supplyWindow.y)*chart.height/supplyWindow.height);

        static bool ClipSegment(Rect r,ref Vector2 a,ref Vector2 b)
        {
            for (int edge=0;edge<4;edge++)
            {
                int axis=edge%2;
                float bound=edge<2?r.min[axis]:r.max[axis];
                bool first=edge<2?a[axis]<bound:a[axis]>bound;
                bool last=edge<2?b[axis]<bound:b[axis]>bound;
                if (first && last) return false;
                if (first==last) continue;
                var p=Vector2.Lerp(a,b,(bound-a[axis])/(b[axis]-a[axis]));
                if (first) a=p; else b=p;
            }
            return true;
        }

        void SupplyTerrain()
        {
            var area=MapSpace;
            Block(0,0,area.width,SurveyTop,ink);
            Icon(28,16,14,19,ice);
            Code(ChartTitle,44,24,paper,14);
            LayerTabs(new Rect(area.center.x-156,4,312,40));
            SupplyZoomButtons(new Rect(area.xMax-254,7,150,34));
            CloseMap(new Rect(area.xMax-98,7,88,34));
            if (chart.x>.1f)
            {
                Block(0,area.y,chart.x,area.height,ink);
                Block(chart.xMax,area.y,chart.x,area.height,ink);
            }
            if (chart.y-area.y>.1f)
            {
                Block(0,area.y,area.width,chart.y-area.y,ink);
                Block(0,chart.yMax,area.width,chart.y-area.y,ink);
            }
            Hitbox(chart,Action.Map);
            Paint(chart,Fade(ground,.27f));
            // The fine grid and scale use actual metres at every zoom level.
            int step=supplyZoom>=6?10:supplyZoom>=3?20:supplyZoom>=1.5f?40:80;
            var grid=Fade(ice,.11f);
            for (int i=0;i<=Game.Map.Width;i+=step)
            {
                var p=OnSupplyMap(new Vector2(i,i));
                if (p.x>=chart.x && p.x<chart.xMax) Block(p.x,chart.y,1,chart.height,grid);
                if (p.y>=chart.y && p.y<chart.yMax) Block(chart.x,p.y,chart.width,1,grid);
            }
            float scale=chart.width*step/supplyWindow.width;
            var strip=new Rect(0,area.yMax,area.width,SurveyBottom);
            Hitbox(strip,Action.Block);
            Paint(strip,ink);
            float cy=strip.center.y;
            Dot(new Vector2(19,cy),10,accent);
            Text("Low stock",31,cy,15,paper,Type.Heavy);
            Block(122,cy-1,23,3,calm);
            Text("Automatic",153,cy,15,paper,Type.Heavy);
            for (int i=0;i<3;i++) Block(249+i*10,cy-1,6,3,amber);
            Text("Truck",283,cy,15,paper,Type.Heavy);
            for (int i=0;i<3;i++) Block(350+i*10,cy-2,6,4,ice);
            Text("Selected",384,cy,15,paper,Type.Heavy);
            ViewToggle(new Rect(476,cy-15,110,30),1,"Coverage",showCoverage,
                Join(Phrase("Sites supply within {0} m",Game.Own.ResupplyReach),
                    Phrase(", parked trucks {0} m",Game.Own.TruckReach),Phrase(", parked IFVs {0} m.",Game.Own.IfvReach)));
            ViewToggle(new Rect(594,cy-15,108,30),0,"All labels",allLabels,"Show names and reserves for healthy groups too");
            float room=strip.width>=980 && fleet.Count>0?920:774;
            while (scale+room>strip.width && step%2==0) { step/=2; scale*=.5f; }
            float start=strip.xMax-scale-18;
            Code(Phrase("{0} m",step),start-10,cy,quiet,13,Align.Right);
            Block(start,cy,scale,2,quiet);
            Block(start,cy-5,2,7,quiet); Block(start+scale-2,cy-5,2,7,quiet);
            if (start>884 && fleet.Count>0) Text("Drag truck to plan",719,cy,14,quiet);
        }

        void ViewToggle(Rect r,int id,string title,bool on,string help)
        {
            bool over=Hitbox(r,Action.SupplyView,help,id);
            Paint(r,over?raised:on?slate:ink);
            if (!on) Border(r,steel);
            var p=new Vector2(r.x+15,r.center.y);
            Dot(p,12,on?ice:quiet,!on);
            Text(title,r.x+28,r.center.y,15,on?white:quiet,Type.Heavy);
        }

        Rect NetworkBounds => Grow(chart,-4);

        // Reserve lanes in HUD pixels, after projection and clipping. Sample
        // across the long axis so opposite trips and partial shared stretches
        // meet in the same cells, regardless of where their waypoints fall.
        internal const float RouteGap=11;
        readonly Dictionary<(int heading,int slice,int strip),(float low,float high)> supplyLanes=new(256);
        readonly List<(Vector2 a,Vector2 b)> selectedLeg=new(16);

        Vector2 ParallelOffset(Vector2 a,Vector2 b,Vector2 along)
        {
            int axis=Mathf.Abs(along.x)>=Mathf.Abs(along.y)?0:1;
            float slope=along[1-axis]/along[axis];
            int heading=axis*16+Mathf.RoundToInt(slope*4);
            float gap=RouteGap/Mathf.Abs(along[axis]);
            int first=Mathf.CeilToInt(Mathf.Min(a[axis],b[axis])/RouteGap);
            int last=Mathf.Max(first,Mathf.FloorToInt(Mathf.Max(a[axis],b[axis])/RouteGap));
            float Across(int i) => a[1-axis]+(i*RouteGap-a[axis])*slope;
            float low=0,high=0;
            for (int i=first;i<=last;i++)
            {
                float cross=Across(i);
                int strip=Mathf.FloorToInt(cross/(2*RouteGap));
                for (int s=strip-1;s<=strip+1;s++)
                {
                    if (!supplyLanes.TryGetValue((heading,i,s),out var lane) ||
                        lane.high+gap<=cross || lane.low-gap>=cross) continue;
                    low=Mathf.Min(low,lane.low-cross-gap);
                    high=Mathf.Max(high,lane.high-cross+gap);
                }
            }
            // Fill the nearer side, alternating for coincident trips. Roads
            // claim space first, then trucks in the roster's stable id order.
            var normal=Vector2.Perpendicular(along);
            var step=normal*normal[1-axis];
            float shift=high<=-low?high:low;
            if (!NetworkBounds.Contains((a+b)*.5f+step*shift)) shift=shift==high?low:high;
            for (int i=first;i<=last;i++)
            {
                float cross=Across(i);
                var key=(heading,i,Mathf.FloorToInt(cross/(2*RouteGap)));
                float at=cross+shift;
                supplyLanes[key]=supplyLanes.TryGetValue(key,out var lane)?
                    (Mathf.Min(lane.low,at),Mathf.Max(lane.high,at)):(at,at);
            }
            return step*shift;
        }

        void RouteSegment(Vector2 from,Vector2 to,Color32 tint,bool manual,bool active=false)
        {
            var a=OnSupplyMap(from);
            var b=OnSupplyMap(to);
            if (!ClipSegment(NetworkBounds,ref a,ref b)) return;
            float distance=(b-a).magnitude;
            if (distance<1) return;
            var along=(b-a)/distance;
            var side=Vector2.Perpendicular(along);
            var offset=ParallelOffset(a,b,along);
            if (offset!=Vector2.zero)
            {
                // Bring separated strokes back to the actual turns and bays.
                var join=along*Mathf.Min(14,distance*.23f);
                var start=a+offset+join;
                var end=b+offset-join;
                if (!ClipSegment(NetworkBounds,ref start,ref end)) return;
                Stroke(a,start,3,tint);
                Stroke(end,b,3,tint);
                a=start;
                b=end;
                distance=(b-a).magnitude;
            }
            if (active) selectedLeg.Add((a,b));
            Stroke(a,b,active?9:6,Fade(ink,.8f));
            if (manual)
            {
                for (float i=0;i<distance;i+=19)
                    Stroke(a+along*i,a+along*Mathf.Min(i+12,distance),active?4:3,tint);
            }
            else Stroke(a,b,3,tint);
            for (float d=20+(active?Game.Ticks%54:0);d<distance-12;d+=54)
            {
                var p=a+along*d;
                Stroke(p-along*7+side*5,p,3,tint);
                Stroke(p-along*7-side*5,p,3,tint);
            }
        }

        void SupplyBay(Vector2? bay,Color32 color)
        {
            if (bay==null) return;
            var p=OnSupplyMap(bay.Value);
            if (!NetworkBounds.Contains(p)) return;
            Dot(p,13,ink);
            Dot(p,10,color,true);
        }

        // A course can still describe the previous order when a new leg
        // arrives. Keep its bends only when it leads to the reported stop.
        void TruckCourse(Vector2 from,Vector2 stop,List<Vector2> path,Color32 color,bool manual,bool active)
        {
            if (path is { Count:>0 } && (path[^1]-stop).sqrMagnitude<4)
            {
                // The automatic road includes the starting position.
                for (int i=manual?0:1;i<path.Count-1;i++)
                {
                    RouteSegment(from,path[i],color,manual,active);
                    from=path[i];
                }
            }
            RouteSegment(from,stop,color,manual,active);
        }

        bool PreviewTrip => DraftReady && !draggingTruck;
        bool ShowTerminals => destination.Valid && !destination.Paused && Pickup!=null &&
            (PreviewTrip || Operating is { Stage:not SupplyStage.Waiting });

        void SupplyRoutes()
        {
            supplyLanes.Clear();
            selectedLeg.Clear();
            selectedStop=null;
            bool preview=PreviewTrip;
            // Only the selected trip gets a quiet reference between terminals.
            // It has no arrows: the truck's current leg owns the direction.
            if (ShowTerminals)
            {
                var a=OnSupplyMap(Pickup.Position);
                var b=OnSupplyMap(destination.Position);
                if (ClipSegment(NetworkBounds,ref a,ref b)) Stroke(a,b,2,Fade(ice,.32f));
            }
            if (hasRoadTruck)
                foreach (var point in stops)
                {
                    if (point.Site?.Parent is not { Lost:false } parent) continue;
                    if (point.Road is { Moving:true } run && run.Source==parent) continue;
                    RouteSegment(parent.Position,point.Position,point.Paused?quiet:point.Interrupted?accent:calm,false);
                }
            foreach (var owner in Game.Sites)
            {
                if (!hasRoadTruck || owner.Lost || owner.Run is not { Idle:false, Wrecked:false } run) continue;
                var color=InterruptedRoad(run)?accent:calm;
                if (run.Moving) TruckCourse(run.Position,run.Bay??run.LegEnd,run.Road,color,false,false);
                SupplyBay(run.Bay,color);
            }
            foreach (var vehicle in fleet)
            {
                var g=vehicle.Group;
                if (g.ReportedAt<0 || draggingTruck && g==dragTruck) continue;
                bool selected=g==truck, draft=selected && preview;
                // Only an unconfirmed trip needs an estimate. Never probe for
                // a free bay here: that would consult traffic and expire leases.
                var next=draft ? Draft.next : Report(g).NextStop;
                if (next is not Vector2 stop) continue;
                var color=selected?ice:amber;
                if (selected) selectedStop=stop;
                TruckCourse(TruckPosition(g),stop,!draft && g.ActiveOrder?g.Course:null,color,true,selected);
                if (!draft) SupplyBay(vehicle.Service?.Bay,color);
            }
        }

        void SupplyRange(Vector2 position,float range)
        {
            var center=OnSupplyMap(position);
            float radius=range*chart.width/supplyWindow.width;
            var rect=new Rect(center.x-radius,center.y-radius,2*radius,2*radius);
            if (!NetworkBounds.Overlaps(rect)) return;
            // Keep the coverage wash continuous even at a clipped map edge.
            int count=radius>115?96:48;
            var bounds=NetworkBounds;
            var top=Vector2.Min(bounds.max,Vector2.Max(bounds.min,center+Vector2.right*radius));
            var bottom=top;
            for (int i=1;i<=count/2;i++)
            {
                float angle=i*(2*Mathf.PI/count);
                float x=center.x+Mathf.Cos(angle)*radius, dy=Mathf.Sin(angle)*radius;
                var a=Vector2.Min(bounds.max,Vector2.Max(bounds.min,new Vector2(x,center.y-dy)));
                var b=Vector2.Min(bounds.max,Vector2.Max(bounds.min,new Vector2(x,center.y+dy)));
                if (top.x>a.x) Quad(a,top,bottom,b,Fade(ice,.045f),default);
                top=a; bottom=b;
            }
            var last=center+Vector2.right*radius;
            for (int i=1;i<=count;i++)
            {
                float angle=i*(2*Mathf.PI/count);
                var p=center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                var a=last; var b=p;
                if (i%3!=0 && ClipSegment(NetworkBounds,ref a,ref b)) Stroke(a,b,1.7f,Fade(ice,.48f));
                last=p;
            }
        }

        void SupplyLocator()
        {
            if (supplyZoom<=2) return;
            float width=chart.width>800?154:116;
            var frame=new Rect(0,0,width+10,width*.8f+34);
            for (int i=0;i<4;i++)
            {
                frame.x=i%2==0?chart.x+12:chart.xMax-frame.width-12;
                frame.y=i<2?chart.y+12:NetworkBounds.yMax-frame.height-9;
                if (!Clear(Grow(frame,10))) continue;
                bool hot=Hitbox(frame,Action.SupplyZoom,"View the whole district",3);
                Paint(frame,ink);
                var inset=new Rect(frame.x+5,frame.y+5,width,width*.8f);
                Survey(inset,Game.Map.Layout);
                Paint(inset,Fade(ink,.43f));
                float scale=width/Game.Map.Width;
                var area=new Rect(inset.x+supplyWindow.x*scale,inset.yMax-supplyWindow.yMax*scale,
                    supplyWindow.width*scale,supplyWindow.height*scale);
                area.min=Vector2.Max(area.min,inset.min);
                area.max=Vector2.Min(area.max,inset.max);
                Paint(area,Fade(amber,.15f));
                Vector2 Point(Vector2 p) => new(inset.x+p.x*scale,inset.yMax-p.y*scale);
                if (destination.Valid)
                {
                    var end=Point(destination.Position);
                    if (ShowTerminals) Stroke(Point(Pickup.Position),end,1.4f,Fade(ice,.32f));
                    if (truck!=null)
                    {
                        var vehicle=Point(TruckPosition(truck));
                        if (selectedStop is Vector2 next) Stroke(vehicle,Point(next),1.2f,ice);
                        Dot(vehicle,6,ink); Dot(vehicle,4,ice);
                    }
                    Dot(end,8,ink);
                    Dot(end,6,amber);
                }
                Border(area,amber,1.5f);
                Text("District",frame.x+8,frame.yMax-14,14,paper,Type.Heavy);
                // Give GridName one key per district square, not a new string
                // for every sub-metre movement of a tracked truck.
                var center=supplyWindow.center;
                float dx=(float)Game.Map.Width/columns.Length,dy=Game.Map.Height/6f;
                var square=new Vector2((Mathf.Floor(center.x/dx)+.5f)*dx,(Mathf.Floor(center.y/dy)+.5f)*dy);
                Code(GridName(square),frame.xMax-8,frame.yMax-14,amber,13,Align.Right);
                Border(frame,hot?amber:steel);
                reserved.Add(frame);
                break;
            }
        }

        bool SupplyAnchor(SupplyPoint point,Rect bounds,out Vector2 p)
        {
            var at=point.Truck?TruckPosition(point.Group):point.Position;
            p=OnSupplyMap(at);
            if (!supplyWindow.Contains(at)) return false;
            p=Vector2.Min(bounds.max,Vector2.Max(bounds.min,p));
            return true;
        }

        void SupplyChart()
        {
            SupplyTerrain();
            reserved.Clear();
            var bounds=Grow(NetworkBounds,-19);
            if (play.View?.RevealEnemies==true)
            {
                foreach (var enemy in play.Picture.Values)
                {
                    var p=OnSupplyMap(enemy.Position);
                    if (bounds.Contains(p)) Dot(p,6,accent);
                }
                RivalTraffic();
                foreach (var site in Game.Foe.Sites)
                {
                    var p=OnSupplyMap(site.Position);
                    if (!site.Lost && bounds.Contains(p)) Icon(Glyph(site.Type),p.x-7,p.y-7,14,accent);
                }
            }
            if (showCoverage)
            {
                foreach (var stop in stops)
                    if (stop.Site!=null && stop.Stock>0) SupplyRange(stop.Position,Game.Own.ResupplyReach);
                    else if (stop.Group is { Role:Role.IFV, ActiveOrder:false } && stop.Stock>0) SupplyRange(stop.Position,Game.Own.IfvReach);
                foreach (var vehicle in fleet)
                    if (vehicle.Stock>0 && IdleTruck(vehicle.Group)) SupplyRange(TruckPosition(vehicle.Group),Game.Own.TruckReach);
            }
            SupplyRoutes();
            foreach (var owner in Game.Sites)
            {
                if (Game.Sites[0].Lost || owner.Lost || owner.Run is not { Idle:false } run) continue;
                var at=OnSupplyMap(run.Position);
                if (!bounds.Contains(at)) continue;
                if (run.Destination!=null && !run.Wrecked)
                {
                    var badge=new Rect(at.x-13,at.y-13,26,26);
                    var tint=InterruptedRoad(run)?accent:calm;
                    Dot(at,26,ink);
                    Dot(at,25,tint,true);
                    Icon(9,at.x-8,at.y-8,16,tint);
                    if (run.Destination==destination.Site && run.InboundCargo)
                    {
                        var label=new Rect(at.x-36,at.y-44,72,26);
                        if (bounds.Contains(label.min) && bounds.Contains(label.max) && Clear(label))
                        {
                            Paint(label,ink);
                            Text(Phrase("+{0}",run.Cargo),label.center.x,label.center.y,16,tint,Type.Heavy,Align.Center);
                            reserved.Add(label);
                            Hitbox(label,Action.SupplySite,Join("Inbound to ",run.Destination.Name),Game.Sites.IndexOf(run.Destination));
                        }
                    }
                    reserved.Add(badge);
                    if (Hitbox(badge,Action.SupplySite,null,Game.Sites.IndexOf(run.Destination)))
                        hint=Join("Automatic truck  /  ",FreightLabel(owner),Phrase("  /  {0} stores",run.Cargo));
                }
                else Vehicle(at,run);
            }
            if (Game.Inbound.OnMap && !Game.Sites[0].Lost)
            {
                var p=OnSupplyMap(Game.Inbound.Position);
                if (bounds.Contains(p))
                {
                    reserved.Add(new Rect(p.x-9,p.y-9,18,18));
                    Vehicle(p,null);
                }
            }
            SupplyMarkers(bounds);
            if (draggingTruck) DrawTruckDrag();
        }

        // Small networks use the HUD's normal rectangle checks. Index the
        // same reservations by neighbourhood once a district gets crowded.
        readonly Dictionary<(int x,int y),int> stockCells=new(128);
        readonly List<(Rect box,int next)> stockEntries=new(256);
        int indexedStock;

        bool SupplyClear(Rect box)
        {
            if (reserved.Count<=24) return Clear(box);
            const int cell=80;
            while (indexedStock<reserved.Count)
            {
                var r=reserved[indexedStock++];
                for (int y=(int)r.y/cell;y<=(int)r.yMax/cell;y++)
                for (int x=(int)r.x/cell;x<=(int)r.xMax/cell;x++)
                {
                    stockCells.TryGetValue((x,y),out int head);
                    stockEntries.Add((r,head));
                    stockCells[(x,y)]=stockEntries.Count;
                }
            }
            for (int y=(int)box.y/cell;y<=(int)box.yMax/cell;y++)
            for (int x=(int)box.x/cell;x<=(int)box.xMax/cell;x++)
            {
                if (!stockCells.TryGetValue((x,y),out int head)) continue;
                while (head!=0)
                {
                    var entry=stockEntries[head-1];
                    if (entry.box.Overlaps(box)) return false;
                    head=entry.next;
                }
            }
            return true;
        }

        void AddSupplyMark(SupplyPoint point,Rect bounds,SupplyPoint hover)
        {
            if (point.Group is { ReportedAt:<0 } || !SupplyAnchor(point,bounds,out var at)) return;
            int index=markCount++;
            if (index==supplyMarks.Length) System.Array.Resize(ref supplyMarks,index*2);
            ref var mark=ref supplyMarks[index];
            mark=new SupplyMark { Point=point, Anchor=at, Stack=index };
            if (!point.Truck) return;
            mark.Report=Report(point.Group);
            if (point.Group.EnRoute) return;
            // Cluster only parked trucks close enough to share a pin here.
            // Look across cell edges so panning cannot split a parked fleet.
            const int span=50;
            int x=(int)at.x/span,y=(int)at.y/span;
            for (int i=-1;i<=1 && mark.Stack==index;i++)
            for (int j=-1;j<=1;j++)
            {
                if (!parkedTrucks.TryGetValue((x+i,y+j),out int other)) continue;
                var d=supplyMarks[other].Anchor-at;
                if (Mathf.Abs(d.x)>=span || Mathf.Abs(d.y)>=span) continue;
                mark.Stack=other;
                break;
            }
            if (mark.Stack==index) parkedTrucks[(x,y)]=index;
            ref var stack=ref supplyMarks[mark.Stack];
            stack.Count++;
            if (mark.Report.Waiting) stack.Waiting++;
            stack.Open|=point.Group==truck || point.Same(hover);
        }

        bool Focused(SupplyPoint point) => point.Same(destination) || point.Truck && point.Group==truck;

        void SupplyMarkers(Rect bounds)
        {
            // Keep the label under the pointer when it grows a reason row or
            // opens a stack. A small gutter lets the pointer cross between rows.
            SupplyPoint hover=default;
            Rect prior=default;
            foreach (var (index,box) in stockLabels)
            {
                if (!Grow(box,4).Contains(mouse)) continue;
                ref var mark=ref supplyMarks[index];
                if (!SupplyAnchor(mark.Point,bounds,out var at)) continue;
                prior=box;
                prior.position+=at-mark.Anchor;
                if (!Grow(prior,4).Contains(mouse)) { prior=default; continue; }
                hover=mark.Point;
                break;
            }
            if (!hover.Valid)
                for (int i=0;i<markCount;i++)
                    if (supplyMarks[i].Pin.Contains(mouse)) { hover=supplyMarks[i].Point; break; }

            markCount=indexedStock=0;
            stockCells.Clear();
            stockEntries.Clear();
            stockLabels.Clear();
            parkedTrucks.Clear();
            foreach (var point in stops) if (point.Site!=null) AddSupplyMark(point,bounds,hover);
            foreach (var point in fleet) AddSupplyMark(point,bounds,hover);
            foreach (var point in stops) if (point.Site==null) AddSupplyMark(point,bounds,hover);

            // Keep buildings at their real positions first. A displaced marker
            // gets a short leader back to its actual ground position.
            for (int i=0;i<markCount;i++)
            {
                ref var mark=ref supplyMarks[i];
                if (i!=mark.Stack && supplyMarks[mark.Stack].Grouped) continue;
                PlaceSupplyPin(ref mark,bounds,prior);
                if (mark.Pin.Contains(mouse)) { hover=mark.Point; prior=default; }
            }
            if (tracking && truck!=null && selectedStop is Vector2 next) NextStopGuide(bounds,next);
            SupplyLocator();

            // Reserve in reading order and paint back to front. Both hit tests
            // and the draw order leave the hovered and selected items on top.
            for (int pass=0;pass<5;pass++)
            for (int i=0;i<markCount;i++)
            {
                ref var mark=ref supplyMarks[i];
                if (mark.Pin.width==0) continue;
                var point=mark.Point;
                bool hot=point.Same(hover);
                int priority=hot?0:Focused(point)?1:point.Site!=null?2:
                    point.Truck || point.Low || point.Service!=null?3:4;
                if (priority!=pass || pass==4 && !allLabels && !draggingTruck) continue;
                SupplyTag(i,bounds,hot,prior);
            }
            for (int pass=2;pass>=0;pass--)
            for (int i=0;i<markCount;i++)
            {
                ref var mark=ref supplyMarks[i];
                if (mark.Pin.width==0) continue;
                bool hot=mark.Point.Same(hover);
                if (pass==(hot?0:Focused(mark.Point)?1:2)) SupplyPin(mark,hot);
            }
            for (int i=stockLabels.Count-1;i>=0;i--)
            {
                var (index,box)=stockLabels[i];
                ref var mark=ref supplyMarks[index];
                DrawSupplyTag(mark,box,mark.Point.Same(hover));
            }
        }

        string StackSummary(in SupplyMark mark) => Join(Phrase("{0} trucks",mark.Count),Phrase(" · {0} waiting",mark.Waiting));
        string TruckCaption(TruckReport report) => Join(report.State," · ",CargoText(report));
        Color32 MarkTint(in SupplyMark mark) => !mark.Point.Truck?PointTint(mark.Point):mark.Report.Waiting?amber:ice;

        void DrawSupplyTag(in SupplyMark mark,Rect box,bool hover)
        {
            var stop=mark.Point;
            bool hot=Hitbox(box,stop.Command,null,stop.Id);
            Paint(box,hot?raised:Fade(ink,.96f));
            if (mark.Grouped)
            {
                var summary=StackSummary(mark);
                if (hot) hint=summary;
                Icon(9,box.x+8,box.center.y-10,20,amber);
                Text(summary,box.x+33,box.center.y,16,paper,Type.Heavy,max:box.width-39);
                return;
            }
            if (hot) hint=SupplyHint(stop);
            var tint=MarkTint(mark);
            Block(box.x,box.y,3,box.height,Focused(stop)?amber:tint);
            Text(stop.Name,box.x+11,box.y+14,17,white,Type.Heavy,max:box.width-(stop.Truck?36:18));
            if (stop.Truck)
                for (int i=0;i<6;i++) Block(box.xMax-16+i%2*5,box.y+8+i/2*5,2.5f,2.5f,quiet);
            string detail=stop.Truck?TruckCaption(mark.Report):
                stop.Inbound>0?Join(StockText(stop),Phrase("   +{0}",stop.Inbound)):StockText(stop);
            Text(detail,box.x+11,box.y+34,15,tint,Type.Heavy,max:box.width-18);
            if (stop.Truck && (stop.Group==truck || hover))
                Text(mark.Report.Why,box.x+11,box.y+54,15,paper,Type.Heavy,max:box.width-18);
            StockBar(new Rect(box.x+11,box.yMax-7,box.width-20,3),stop);
        }

        void NextStopGuide(Rect bounds,Vector2 next)
        {
            if (supplyWindow.Contains(next)) return;
            var position=TruckPosition(truck);
            var a=OnSupplyMap(position);
            var b=OnSupplyMap(next);
            foreach (var leg in selectedLeg)
            {
                if (!bounds.Contains(leg.a) || bounds.Contains(leg.b)) continue;
                (a,b)=leg;
                break;
            }
            if (!ClipSegment(bounds,ref a,ref b)) return;
            var direction=(b-a).normalized;
            var report=Report(truck);
            var heading=Join(PreviewTrip?"Preview":report.State," · ",Phrase("{0} m",Mathf.RoundToInt(Vector2.Distance(position,next))));
            string why=!PreviewTrip ? report.Why : next==draftPickup.Position ?
                Join("Pickup at ",draftPickup.Name) : Join("To ",destination.Name);
            float width=Mathf.Max(168,Mathf.Max(Length(heading,17,Type.Heavy),Length(why,16,Type.Heavy))+54);
            var panel=new Rect(Mathf.Clamp(b.x-width*.5f,bounds.x,bounds.xMax-width),
                Mathf.Clamp(b.y-31,bounds.y,bounds.yMax-62),width,62);
            var edge=panel.position;
            bool vertical=b.x<=bounds.x+1 || b.x>=bounds.xMax-1;
            for (int i=0;!SupplyClear(Grow(panel,4));i++)
            {
                if (i>=6) return;
                int step=(1+i/2)*(i%2==0?1:-1);
                if (vertical) panel.y=Mathf.Clamp(edge.y+step*68,bounds.y,bounds.yMax-panel.height);
                else panel.x=Mathf.Clamp(edge.x+step*(width+6),bounds.x,bounds.xMax-width);
            }
            bool hot=Hitbox(panel,Action.SupplyZoom,"View the whole trip",2);
            Paint(panel,hot?raised:ink);
            Border(panel,ice);
            var tip=new Vector2(panel.x+22,panel.center.y)+direction*9;
            var side=Vector2.Perpendicular(direction)*7;
            Stroke(tip-direction*12-side,tip,3,ice);
            Stroke(tip-direction*12+side,tip,3,ice);
            Text(heading,panel.x+42,panel.y+18,17,white,Type.Heavy);
            Text(why,panel.x+42,panel.y+42,16,ice,Type.Heavy);
            reserved.Add(panel);
        }

        string TruckHint(Group driver,TruckReport report) =>
            Join(driver.Call,"  /  ",TruckCaption(report),Join("  /  ",report.Why));

        string SupplyHint(SupplyPoint point)
        {
            if (point.Truck) return TruckHint(point.Group,Report(point.Group));
            string stock=point.Site!=null?StockReport(point.Site):UnitStores(point.Group);
            string service=ServiceText(point);
            if (point.Same(destination) && DraftReady)
                service=Draft.wait ?? (pickedTruck ? TruckSummary(truck) : service);
            else if (!point.Paused && NeedsTruck(point))
            {
                var source=Game.SupplyPickup(point.Site,point.Group);
                if (source==null) service=NoPickup;
                else if (Game.SupplyTruck(source,point.Site,point.Group) is Group driver)
                    service=Shipment(point.Site,point.Group,source,driver).wait ?? service;
                else service=NoFreeTruck;
            }
            return Join(point.Name,"  /  ",stock,Join("  /  ",service));
        }

        void PlaceSupplyPin(ref SupplyMark mark,Rect bounds,Rect hoveredTag)
        {
            var point=mark.Point;
            var at=mark.Anchor;
            float size=Focused(point)?38:point.Site!=null || point.Truck?33:24;
            bool close=point.Truck && !mark.Grouped && chart.width/supplyWindow.width>=9 &&
                Grow(NetworkBounds,-29).Contains(at);
            for (int slot=close?-1:0;slot<33;slot++)
            {
                float width=slot<0?56:size;
                var p=at;
                if (slot>0)
                {
                    float angle=(slot-1)*Mathf.PI/4;
                    p+=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(55*(1+(slot-1)/8));
                    if (!bounds.Contains(p)) continue;
                }
                var box=new Rect(p.x-width*.5f,p.y-width*.5f,width,width);
                // Opening a stack creates more pins. Keep the expanded
                // label under the pointer instead of parking a pin on it.
                if (slot>0 && hoveredTag.width>0 && Grow(box,7).Overlaps(hoveredTag)) continue;
                if (!SupplyClear(Grow(box,7))) continue;
                mark.Pin=box;
                reserved.Add(box);
                if (slot>0)
                {
                    Stroke(at,p,3,ink);
                    Stroke(at,p,1.4f,MarkTint(mark));
                }
                return;
            }
        }

        void SupplyPin(in SupplyMark mark,bool hot)
        {
            var point=mark.Point;
            var p=mark.Pin.center;
            bool focus=Focused(point);
            float size=mark.Pin.width;
            bool close=size==56;
            var tint=MarkTint(mark);
            if (!close && (focus || hot))
            {
                Dot(p,size+17,Fade(amber,.16f));
                Dot(p,size+9,hot?white:amber,true);
            }
            if (close)
            {
                // Leave the vehicle, its load and its animation visible.
                for (int i=0;i<4;i++)
                {
                    var sign=new Vector2(i%2==0?1:-1,i<2?-1:1);
                    var corner=p+sign*(size*.5f);
                    var x=corner-Vector2.right*(sign.x*10);
                    var y=corner-Vector2.up*(sign.y*10);
                    Stroke(x,corner,5,ink); Stroke(y,corner,5,ink);
                    Stroke(x,corner,2.5f,tint); Stroke(y,corner,2.5f,tint);
                }
            }
            else
            {
                Dot(p,size,ink);
                Dot(p,size-2,tint,true);
                if (mark.Grouped) Text(Number(mark.Count),p.x,p.y,17,tint,Type.Heavy,Align.Center);
                else Icon(point.Icon,p.x-size*.29f,p.y-size*.29f,size*.58f,tint);
            }
            if (point.Group!=null && !point.Truck && !focus && !point.Low && !allLabels)
            {
                Block(p.x-12,p.y+13,24,5,ink);
                StockBar(new Rect(p.x-11,p.y+14,22,3),point);
            }
            if (Hitbox(Grow(mark.Pin,4),point.Command,null,point.Id))
                hint=mark.Grouped?StackSummary(mark):SupplyHint(point);
        }

        void SupplyTag(int index,Rect bounds,bool hot,Rect prior)
        {
            ref var mark=ref supplyMarks[index];
            var point=mark.Point;
            var at=mark.Pin.center;
            bool details=point.Truck && !mark.Grouped && (point.Group==truck || hot);
            float width=mark.Grouped?190:point.Truck?158:Mathf.Max(125,Length(point.Name,17,Type.Heavy)+24);
            if (point.Truck && !mark.Grouped) width=Mathf.Max(width,Length(TruckCaption(mark.Report),15,Type.Heavy)+22);
            if (details) width=Mathf.Max(width,Length(mark.Report.Why,15,Type.Heavy)+22);
            float height=mark.Grouped?36:details?74:54;
            float pad=point.Site==null?point.Truck?54:32:Mathf.Clamp(point.Site.Plan.Radius*chart.width/supplyWindow.width+11,32,121);
            var origin=at;
            if (point.Truck && supplyMarks[mark.Stack].Count>1)
            {
                origin=supplyMarks[mark.Stack].Anchor;
                pad=85;
            }
            // Try a shared stack beside a parking area, then a wider fan near
            // the map edge. Leave the selected course clear whenever possible.
            int start=hot && prior.width>0?-5:0;
            int end=point.Truck || point.Site!=null || hot || Focused(point)?72:24;
            for (int i=start;i<end;i++)
            {
                var box=new Rect(0,0,width,height);
                if (i==-5) box.center=prior.center;
                else if (i<0)
                {
                    box.x=i%2==0?prior.x:prior.xMax-width;
                    box.y=i< -2?prior.y:prior.yMax-height;
                }
                else
                {
                    int side=(i%2==0)==(origin.x<chart.center.x)?-1:1;
                    int row=i%18/2;
                    float offset=(row+1)/2*(row%2==0?1:-1)*(height+7);
                    float gap=i<36?pad:i<54?30:pad+width+8;
                    box.x=origin.x+(side>0?gap:-width-gap);
                    box.y=origin.y+offset-height*.5f;
                }
                box.x=Mathf.Clamp(box.x,bounds.x,bounds.xMax-width);
                box.y=Mathf.Clamp(box.y,bounds.y,bounds.yMax-height);
                if (i<0 && !Grow(box,4).Contains(mouse)) continue;
                var test=Grow(box,6);
                if (!SupplyClear(test)) continue;
                if (i>=0 && i<18)
                {
                    bool crosses=false;
                    foreach (var leg in selectedLeg)
                    {
                        var (a,b)=leg;
                        if (ClipSegment(test,ref a,ref b)) { crosses=true; break; }
                    }
                    if (crosses) continue;
                }
                var edge=new Vector2(Mathf.Clamp(at.x,box.x,box.xMax),Mathf.Clamp(at.y,box.y,box.yMax));
                var from=Vector2.MoveTowards(at,edge,mark.Pin.width*.5f);
                Stroke(from,edge,3,ink);
                Stroke(from,edge,1.3f,MarkTint(mark));
                stockLabels.Add((index,box));
                reserved.Add(box);
                return;
            }
        }

#if UNITY_EDITOR
        // Exercise the same projection, lettering, reservations and hit areas
        // without a camera, renderer or a running FieldGame.
        internal void BindSupplyCheck(FieldGame field)
        {
            play=field;
            var data=JsonUtility.FromJson<Metrics>(Resources.Load<TextAsset>("Field/Widths").text);
            widths=new[] { data.book,data.heavy,data.numbers };
            page=Action.Chart;
            layer=MapLayer.Supply;
        }

        internal TruckReport CheckTruck(Group group) => Report(group);

        internal (BattleOrder? purchase,Production order,string wait) CheckTruckOrder()
        {
            ReadNetwork();
            return (TruckPurchase,truckOrder,truckWait);
        }

        internal int CheckSupplyOffer(Site site)
        {
            ReadNetwork();
            InspectStop(FindStop(site,null));
            var choice=StopChoice(destination,true,out _);
            return choice.Command==Action.SendSupply ? choice.Id : -1;
        }

        internal (Vector2? next,string wait,string row,string hint,string help) CheckDraft()
        {
            if (!DraftReady) return default;
            var draft=Draft;
            var action=StopChoice(destination,false,out string row);
            return (draft.next,draft.wait,row,SupplyHint(destination),action.Help);
        }

        internal (bool field,bool overlay,bool board) CheckLowStock(Site site)
        {
            ReadNetwork();
            return (SiteLabel(site,false).tint.Equals(amber),SiteLabel(site,true).tint.Equals(accent),
                FindStop(site,null).Low);
        }

        internal (Rect area,Vector2? stop,List<(Vector2 a,Vector2 b)> leg) PreviewSupply(
            Vector2 resolution,Group focus=null,Vector2 pointer=default)
        {
            rectTransform.sizeDelta=resolution;
            MeasureScreen(resolution,battleScale:null);
            vertexCount=0;
            hits.Clear();
            mouse=pointer;
            ResetSupply();
            ReadNetwork();
            if (focus!=null) InspectTruck(focus);
            FitNetwork();
            MeasureSupply();
            SupplyChart();
            return (chart,selectedStop,selectedLeg);
        }

        internal IEnumerable<(Group group,Site site,Rect pin,Rect tag,int trucks,int waiting)> SupplyCheckLabels()
        {
            foreach (var (index,box) in stockLabels)
            {
                var mark=supplyMarks[index];
                yield return (mark.Point.Group,mark.Point.Site,mark.Pin,box,mark.Grouped?mark.Count:1,mark.Waiting);
            }
        }
#endif
    }
}
