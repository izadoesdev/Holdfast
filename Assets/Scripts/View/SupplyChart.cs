using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        Rect supplyWindow;
        float supplyZoom=1;
        Vector2 panStart,panCenter;
        bool panning;
        readonly List<(SupplyPoint stop,Rect box)> stockLabels=new(32);

        // A separate window onto the existing district chart. Keep it steady
        // while reports change so the player can click a moving truck.
        void SetSupplyZoom(Vector2 center,float zoom)
        {
            supplyZoom=Mathf.Clamp(zoom,1,14);
            float width=Battlefield.Width/supplyZoom,height=Battlefield.Height/supplyZoom;
            supplyWindow=new Rect(Mathf.Clamp(center.x-width*.5f,0,Battlefield.Width-width),
                Mathf.Clamp(center.y-height*.5f,0,Battlefield.Height-height),width,height);
        }

        void FitNetwork(bool selected=false)
        {
            var min=new Vector2(Battlefield.Width,Battlefield.Height);
            var max=Vector2.zero;
            void Include(Vector2 p) { min=Vector2.Min(min,p); max=Vector2.Max(max,p); }
            if (selected && destination.Valid)
            {
                Include(destination.Position);
                if (truck!=null) Include(truck.Position);
                if (pickup!=null) Include(pickup.Position);
            }
            else
            {
                foreach (var stop in stops) Include(stop.Position);
                foreach (var stop in fleet) Include(stop.Position);
            }
            var extent=max-min;
            float width=Mathf.Max(62,Mathf.Max(extent.x,extent.y*1.25f)*1.42f+28);
            SetSupplyZoom((min+max)*.5f,extent.x<0?1:Battlefield.Width/width);
        }

        internal void ZoomSupply(Vector2 screen,float steps)
        {
            var anchor=ToMap(screen);
            float next=Mathf.Clamp(supplyZoom*Mathf.Pow(1.32f,steps),1,14);
            SetSupplyZoom(anchor+(supplyWindow.center-anchor)*(supplyZoom/next),next);
        }

        internal void StartMapDrag(Vector2 screen)
        {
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

        // Over a local area the printed district survey is enlarged by up to
        // 14x. Trace the actual road mask at metre resolution over the print.
        readonly List<(Vector2 a,Vector2 b)> roadEdges=new(512);
        Battlefield roadMap;
        Rect roadWindow;

        void RoadEdges()
        {
            if (roadWindow!=supplyWindow || roadMap!=Game.Map)
            {
                roadEdges.Clear();
                roadMap=Game.Map;
                roadWindow=supplyWindow;
                for (int y=Mathf.FloorToInt(supplyWindow.y)-1;y<supplyWindow.yMax;y++)
                {
                    var p=new Vector2(Mathf.Floor(supplyWindow.x)-.5f,y+.5f);
                    bool a=roadMap.OnRoad(p), d=roadMap.OnRoad(p+Vector2.up);
                    for (;p.x<supplyWindow.xMax;p.x++)
                    {
                        bool b=roadMap.OnRoad(p+Vector2.right), c=roadMap.OnRoad(p+Vector2.one);
                        if (a!=b || b!=c || c!=d)
                        {
                            // Join cell-edge crossings. Keep diagonal corners separate.
                            var left=p+new Vector2(0,.5f); var right=left+Vector2.right;
                            var low=p+new Vector2(.5f,0); var high=low+Vector2.up;
                            if (a!=b) roadEdges.Add((low,a!=d?left:b!=c?right:high));
                            if (c!=d && (a!=d || b!=c)) roadEdges.Add((high,b!=c?right:left));
                            if (a==b && c==d) roadEdges.Add((left,right));
                        }
                        a=b; d=c;
                    }
                }
            }
            foreach (var edge in roadEdges)
            {
                var a=OnSupplyMap(edge.a); var b=OnSupplyMap(edge.b);
                if (ClipSegment(chart,ref a,ref b)) Stroke(a,b,1.4f,Fade(paper,.37f));
            }
        }

        void SupplyTerrain()
        {
            var art=SurveyArt(Game.Map.Layout);
            float x=art.width/Battlefield.Width,y=art.height/Battlefield.Height;
            Paint(chart,new Color32(95,135,172,255),new Rect(art.x+supplyWindow.x*x,art.y+(Battlefield.Height-supplyWindow.yMax)*y,
                supplyWindow.width*x,supplyWindow.height*y));
            Paint(chart,new Color32(6,24,36,146));
            if (supplyZoom>=4) RoadEdges();
            if (Game.Map.Layout.Id==District.Frostmill)
            {
                foreach (var street in Vale.Streets)
                {
                    var a=Vector2.Max(OnSupplyMap(new Vector2(street.x,street.yMax)),chart.min);
                    var b=Vector2.Min(OnSupplyMap(new Vector2(street.xMax,street.y)),chart.max);
                    if (a.x<b.x && a.y<b.y) Paint(Rect.MinMaxRect(a.x,a.y,b.x,b.y),Fade(ink,.74f));
                }
                for (int i=0;i<Battlefield.Width;i+=10)
                {
                    var a=OnSupplyMap(new Vector2(i,Vale.Railway(i).z));
                    var b=OnSupplyMap(new Vector2(i+10,Vale.Railway(i+10).z));
                    if (ClipSegment(chart,ref a,ref b)) Stroke(a,b,2,ink);
                }
            }
            if (supplyZoom>1.5f)
                foreach (var building in Buildings)
                {
                    if (building.Collapsed || building.BuiltBy!=0) continue;
                    var a=OnSupplyMap(building.Corner(0)); var b=OnSupplyMap(building.Corner(1));
                    var c=OnSupplyMap(building.Corner(2)); var d=OnSupplyMap(building.Corner(3));
                    if (!chart.Contains(a) || !chart.Contains(b) || !chart.Contains(c) || !chart.Contains(d)) continue;
                    Quad(a,b,c,d,Fade(ink,.74f),default);
                    Stroke(a,b,2,Fade(quiet,.6f));
                    Stroke(b,c,1,steel); Stroke(c,d,1,steel); Stroke(d,a,1,steel);
                }
            // The fine grid and scale use actual metres at every zoom level.
            int step=supplyZoom>=6?10:supplyZoom>=3?20:supplyZoom>=1.5f?40:80;
            var grid=Fade(ice,.11f);
            for (int i=0;i<=Battlefield.Width;i+=step)
            {
                var p=OnSupplyMap(new Vector2(i,i));
                if (p.x>=chart.x && p.x<chart.xMax) Block(p.x,chart.y,1,chart.height,grid);
                if (p.y>=chart.y && p.y<chart.yMax) Block(chart.x,p.y,chart.width,1,grid);
            }
            float scale=chart.width*step/supplyWindow.width;
            var strip=new Rect(chart.x,chart.yMax-38,chart.width,38);
            Hitbox(strip,Action.Block);
            Paint(strip,ink);
            float cy=strip.center.y;
            float left=strip.x+16;
            Dot(new Vector2(left,cy),10,accent);
            Text("Low stock",left+12,cy,15,paper,Type.Heavy);
            Block(left+103,cy-1,25,3,calm);
            Text("Automatic",left+136,cy,15,paper,Type.Heavy);
            for (int i=0;i<3;i++) Block(left+233+i*10,cy-1,6,3,amber);
            Text("Truck route",left+267,cy,15,paper,Type.Heavy);
            float start=strip.xMax-scale-18;
            Code(Phrase("{0} m",step),start-10,cy,quiet,13,Align.Right);
            Block(start,cy,scale,2,quiet);
            Block(start,cy-5,2,7,quiet); Block(start+scale-2,cy-5,2,7,quiet);
            Hitbox(new Rect(left+357,strip.y,147,strip.height),Action.Block,
                Join(Phrase("Stocked sites refill nearby groups within {0} m.",Skirmish.DepotReach),
                    Phrase(" Parked trucks supply infantry within {0} m.",Skirmish.TruckReach)));
            Dot(new Vector2(left+377,cy),16,ice,true);
            Text("Local supply",left+391,cy,15,paper,Type.Heavy);
            if (start-left>726) Text("Scroll to zoom    Drag to pan",left+510,cy,14,quiet);
            Border(chart,steel);
        }

        Rect NetworkBounds => new Rect(chart.x+4,chart.y+4,chart.width-8,chart.height-46);

        void RouteSegment(Vector2 from,Vector2 to,Color32 tint,bool manual,bool active=false,bool parallel=false)
        {
            var a=OnSupplyMap(from);
            var b=OnSupplyMap(to);
            if (parallel)
            {
                var offset=Vector2.Perpendicular((b-a).normalized)*9;
                a+=offset;
                b+=offset;
            }
            if (!ClipSegment(NetworkBounds,ref a,ref b)) return;
            float distance=(b-a).magnitude;
            if (distance<1) return;
            var along=(b-a)/distance;
            var side=Vector2.Perpendicular(along);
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

        void TruckCourse(List<Vector2> path,Color32 color)
        {
            for (int i=1;i<path.Count;i++)
            {
                var a=OnSupplyMap(path[i-1]);
                var b=OnSupplyMap(path[i]);
                if (ClipSegment(NetworkBounds,ref a,ref b)) Stroke(a,b,2.5f,color);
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

        void SitePlan(Site site)
        {
            float scale=chart.width/supplyWindow.width;
            if (scale<5) return;
            var center=OnSupplyMap(site.Position);
            var size=new Vector2(site.Plan.Width,site.Plan.Depth)*scale;
            var tint=Fade(calm,.36f);
            if (site.Type==Works.Outpost)
            {
                float radius=size.x*.48f;
                var last=center+Vector2.right*radius;
                for (int i=1;i<=Skirmish.PostRingSides;i++)
                {
                    float angle=i*(Mathf.PI*2/Skirmish.PostRingSides);
                    var p=center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                    if (i%6!=1 && NetworkBounds.Contains(last) && NetworkBounds.Contains(p))
                        Stroke(last,p,Mathf.Min(6,radius*.16f),tint);
                    last=p;
                }
                return;
            }
            for (int i=0;i<4;i++)
            {
                var local=new Vector2((i==1 || i==2?.5f:-.5f)*site.Plan.Width,(i>=2?.5f:-.5f)*site.Plan.Depth);
                footprint[i]=OnSupplyMap(Footprint.ToWorld(local,site.Position,site.Yaw));
            }
            for (int i=0;i<4;i++)
            {
                var a=footprint[i]; var b=footprint[(i+1)%4];
                if (ClipSegment(NetworkBounds,ref a,ref b)) Stroke(a,b,2,tint);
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
                float scale=width/Battlefield.Width;
                var area=new Rect(inset.x+supplyWindow.x*scale,inset.yMax-supplyWindow.yMax*scale,
                    supplyWindow.width*scale,supplyWindow.height*scale);
                Paint(area,Fade(amber,.23f));
                Border(area,amber,2);
                Text("District",frame.x+8,frame.yMax-14,14,paper,Type.Heavy);
                Code(GridName(supplyWindow.center),frame.xMax-8,frame.yMax-14,amber,13,Align.Right);
                Border(frame,hot?amber:steel);
                reserved.Add(frame);
                break;
            }
        }

        bool SupplyAnchor(SupplyPoint point,Rect bounds,out Vector2 p)
        {
            p=OnSupplyMap(point.Position);
            if (!supplyWindow.Contains(point.Position)) return false;
            p=Vector2.Min(bounds.max,Vector2.Max(bounds.min,p));
            return true;
        }

        void SupplyChart()
        {
            SupplyTerrain();
            reserved.Clear();
            stockLabels.Clear();
            var bounds=Grow(NetworkBounds,-19);
            foreach (var stop in stops)
            {
                if (stop.Site==null) continue;
                if (stop.Stock>0) SupplyRange(stop.Position,Skirmish.DepotReach);
                SitePlan(stop.Site);
            }
            foreach (var vehicle in fleet)
                if (vehicle.Stock>0 && IdleTruck(vehicle.Group)) SupplyRange(vehicle.Position,Skirmish.TruckReach);
            // Roads and their actual runs are independent of field trucks.
            foreach (var point in stops)
            {
                var site=point.Site;
                if (site?.Parent is not { Lost:false } parent) continue;
                if (hasRoadTruck)
                    RouteSegment(parent.Position,site.Position,point.Paused?quiet:point.Interrupted?accent:calm,false);
            }
            foreach (var owner in Game.Sites)
            {
                if (owner.Lost || owner.Run is not { Idle:false } run) continue;
                TruckCourse(run.Road,run.State==Freight.Blocked?accent:calm);
                var at=OnSupplyMap(run.Position);
                if (!bounds.Contains(at)) continue;
                if (run.Destination!=null && !run.Wrecked)
                {
                    var badge=new Rect(at.x-13,at.y-13,26,26);
                    var tint=run.State==Freight.Blocked?accent:calm;
                    Dot(at,26,ink);
                    Dot(at,25,tint,true);
                    Icon(9,at.x-8,at.y-8,16,tint);
                    reserved.Add(badge);
                    if (Hitbox(badge,Action.SupplySite,null,Game.Sites.IndexOf(run.Destination)))
                        hint=Join("Automatic truck  /  ",FreightLabel(owner),Phrase("  /  {0} stores",run.Cargo));
                }
                else Vehicle(at,run);
            }
            if (Game.Inbound.OnMap && !Game.Sites[0].Lost)
            {
                var p=OnSupplyMap(Game.Inbound.Position);
                if (bounds.Contains(p)) Vehicle(p,null);
            }
            foreach (var route in shuttles)
            {
                var to=route.Destination?.Position??route.Target.Position;
                bool paused=route.Paused || route.Destination?.Priority==Urgency.Paused;
                RouteSegment(route.Source.Position,to,paused?quiet:amber,true,!paused && route.Truck==truck && route.Truck.EnRoute,
                    hasRoadTruck && route.Destination?.Parent==route.Source);
                if (route.Truck.ActiveOrder) TruckCourse(route.Truck.Course,white);
                else if (!paused && route.Truck==truck)
                    RouteSegment(route.Truck.Position,route.Loading?route.Source.Position:to,ice,true);
            }
            if (DraftReady)
            {
                // Show the full shuttle and where the truck joins it on its first trip.
                RouteSegment(pickup.Position,destination.Position,amber,true,true,hasRoadTruck && destination.Site?.Parent==pickup);
                var next=Skirmish.PickupFirst(truck.ReportedReserve,truck.Stats.Cargo,truck.Position,pickup)?
                    pickup.Position:destination.Position;
                if ((truck.Position-next).sqrMagnitude>1) RouteSegment(truck.Position,next,ice,true);
            }
            foreach (var stop in stops) SupplyPin(stop,bounds);
            foreach (var vehicle in fleet) SupplyPin(vehicle,bounds);
            SupplyLocator();
            // Give the selected trip first claim on clear label space.
            if (destination.Valid) SupplyTag(destination,bounds);
            foreach (var vehicle in fleet) if (vehicle.Group==truck) SupplyTag(vehicle,bounds);
            foreach (var stop in stops) if (stop.Site!=null && stop.Site==pickup && !stop.Same(destination)) SupplyTag(stop,bounds);
            foreach (var stop in stops)
                if (!stop.Same(destination) && (stop.Site==null || stop.Site!=pickup) && (stop.Site!=null || stop.Low || stop.Service!=null))
                    SupplyTag(stop,bounds);
            foreach (var vehicle in fleet) if (vehicle.Group!=truck) SupplyTag(vehicle,bounds);
            foreach (var stop in stops)
                if (!stop.Same(destination) && stop.Site==null && !stop.Low && stop.Service==null && supplyZoom>=3) SupplyTag(stop,bounds);
            foreach (var (stop,box) in stockLabels)
            {
                bool hot=Hitbox(box,stop.Command,null,stop.Id);
                if (hot) hint=SupplyHint(stop);
                Paint(box,hot?raised:ink);
                if (stop.Same(destination)) Border(box,amber,1.5f);
                Text(stop.Name,box.x+9,box.y+13,15,white,Type.Heavy,max:box.width-16);
                Text(stop.Truck?ServiceText(stop):StockText(stop),box.x+9,box.y+31,14,PointTint(stop),Type.Heavy,max:box.width-16);
                StockBar(new Rect(box.x+8,box.yMax-7,box.width-16,3),stop);
            }
        }

        string SupplyHint(SupplyPoint point)
        {
            string stock=point.Site!=null?StockReport(point.Site):UnitStores(point.Group);
            return Join(point.Name,"  /  ",stock,Join("  /  ",ServiceText(point)));
        }

        void SupplyPin(SupplyPoint point,Rect bounds)
        {
            if (!SupplyAnchor(point,bounds,out var p)) return;
            bool focus=point.Same(destination);
            float size=focus?38:point.Site!=null || point.Truck?33:24;
            var tint=PointTint(point);
            if (focus)
            {
                Dot(p,size+17,Fade(amber,.16f));
                Dot(p,size+9,amber,true);
            }
            Dot(p,size,ink);
            Dot(p,size-2,tint,true);
            Icon(point.Icon,p.x-size*.29f,p.y-size*.29f,size*.58f,tint);
            var rect=new Rect(p.x-size*.5f,p.y-size*.5f,size,size);
            reserved.Add(rect);
            if (Hitbox(rect,point.Command,null,point.Id)) hint=SupplyHint(point);
        }

        void SupplyTag(SupplyPoint point,Rect bounds)
        {
            if (!SupplyAnchor(point,bounds,out var at)) return;
            float width=point.Truck?164:Mathf.Max(115,Length(point.Name,15,Type.Heavy)+20);
            const float height=49;
            for (int i=0;i<20;i++)
            {
                int side=(i%2==0)==(at.x<chart.center.x)?-1:1;
                float offset=(i/2+1)/2*((i/2)%2==0?1:-1)*(height+6);
                var box=new Rect(at.x+(side>0?29:-width-29),at.y+offset-height*.5f,width,height);
                box.x=Mathf.Clamp(box.x,bounds.x,bounds.xMax-width);
                box.y=Mathf.Clamp(box.y,bounds.y,bounds.yMax-height);
                if (!Clear(Grow(box,5))) continue;
                var edge=new Vector2(Mathf.Clamp(at.x,box.x,box.xMax),Mathf.Clamp(at.y,box.y,box.yMax));
                var from=Vector2.MoveTowards(at,edge,18);
                Stroke(from,edge,3,ink);
                Stroke(from,edge,1.3f,PointTint(point));
                stockLabels.Add((point,box));
                reserved.Add(box);
                break;
            }
        }
    }
}
