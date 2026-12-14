using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum MapLayer { Field, Control, Supply }

    public sealed partial class FieldHud
    {
        MapLayer layer;
        static readonly string[] layers={"Map","Control","Supply"};
        internal void ShowLayer(MapLayer next)
        {
            layer=next;
            truck=null;
            pickup=null;
            routeNotice=null;
            routeStep=routePage=0;
            if (next==MapLayer.Supply && Game.CanHaul(play.First)) SelectTruck(play.First);
        }

        void LayerTabs(Rect r,bool mini=false)
        {
            float third=r.width/3;
            for (int i=0;i<layers.Length;i++)
            {
                var b=new Rect(r.x+i*third,r.y,third,r.height);
                bool on=ExpandedMap && (int)layer==i;
                bool hot=Hitbox(b,mini && i==0?Action.Chart:Action.MapLayer,i==0?"District map   M":
                    i==1?"Show reported control and contested ground":"Inspect stores and assign supply trucks",i);
                if (hot || on) Paint(b,hot?raised:slate);
                if (on) Block(b.x,b.yMax-2,b.width,2,amber);
                Text(mini && i==0 ? ExpandedMap?"Close":"Map M":layers[i],b.center.x,b.center.y,
                    mini?13:16,on?amber:hot?white:paper,Type.Heavy,Align.Center,max:third-4);
            }
        }

        // Reconstruct influence solely from reports. Flag areas override the estimate
        // with the game's public capture result, including an unclaimed flag.
        const int Cell=3, Across=(Battlefield.Width+Cell-1)/Cell, Down=(Battlefield.Height+Cell-1)/Cell;
        const int ReportLife=600;
        readonly byte[] influence=new byte[Across*Down];
        readonly int[] totals=new int[4];
        static readonly string[] zones={"Unclaimed","Friendly","Enemy","Contested"};
        static readonly Color32[] zoneInk={new(119,136,139,255),new(87,198,248,255),new(255,119,101,255),new(255,193,79,255)};
        static readonly Color32[] washes={new(22,32,35,153),new(18,140,202,162),new(204,60,55,163),new(242,161,35,201)};

        void Influence(Vector2 at,float radius,byte side,bool flag=false)
        {
            int x0=Mathf.Max(0,(int)((at.x-radius)/Cell)), x1=Mathf.Min(Across-1,(int)((at.x+radius)/Cell));
            int y0=Mathf.Max(0,(int)((at.y-radius)/Cell)), y1=Mathf.Min(Down-1,(int)((at.y+radius)/Cell));
            for (int y=y0;y<=y1;y++)
            for (int x=x0;x<=x1;x++)
            {
                float dx=(x+.5f)*Cell-at.x, dy=(y+.5f)*Cell-at.y;
                if (dx*dx+dy*dy>radius*radius) continue;
                ref byte cell=ref influence[y*Across+x];
                cell=flag?side:(byte)(cell|side);
            }
        }

        bool Current(Group g) => g.ReportedAt>=0 && g.LostAt<0 && !g.Safe && Game.Ticks-g.ReportedAt<=ReportLife;

        internal bool ContestedAt(Vector2 position) =>
            influence[(int)position.y/Cell*Across+(int)position.x/Cell]==3;

        void ReadControl()
        {
            System.Array.Clear(influence,0,influence.Length);
            System.Array.Clear(totals,0,totals.Length);
            foreach (var site in Game.Sites)
                if (site.Node && !site.Lost) Influence(site.Position,Skirmish.BaseReach(site),1);
            for (int i=0;i<Game.Rival.Sites.Count;i++)
            {
                var site=Game.Rival.Sites[i];
                if (site.Seen && site.Node && !Game.ReportedTaken(i)) Influence(site.Position,Skirmish.BaseReach(site),2);
            }
            foreach (var g in Units)
                if (Current(g)) Influence(g.Position,Skirmish.PresenceReach,1);
            foreach (var report in play.Picture.Values)
                if (Game.Ticks-report.At<=ReportLife) Influence(report.Position,Skirmish.PresenceReach,2);
            if (Game.Rules.Towns)
                foreach (var town in Game.Towns)
                    Influence(town.Center,Town.Radius,(byte)(town.Contested?3:town.Owner>0?1:town.Owner<0?2:0),true);
            foreach (byte zone in influence) totals[zone]++;
        }

        void ControlOverlay()
        {
            // Merge equal neighbours into one strip. Most rows take only a few quads.
            float dx=chart.width*Cell/Battlefield.Width, dy=chart.height*Cell/Battlefield.Height;
            for (int y=0;y<Down;y++)
            {
                int row=y*Across;
                float top=Mathf.Max(chart.y,chart.yMax-(y+1)*dy);
                for (int x=0;x<Across;)
                {
                    byte zone=influence[row+x];
                    int end=x+1;
                    while (end<Across && influence[row+end]==zone) ++end;
                    float left=chart.x+x*dx, right=Mathf.Min(chart.xMax,chart.x+end*dx);
                    Block(left,top,right-left,chart.yMax-y*dy-top,washes[zone]);
                    if (zone==3)
                        for (float p=left+dy*(y%3);p+dy<=right;p+=dy*3)
                            Stroke(new Vector2(p,top+dy),new Vector2(p+dy,top),1.5f,Fade(ink,.6f));
                    x=end;
                }
            }
        }

        void ControlMarkers(Rect space)
        {
            if (Game.Rules.Towns) TownMarkers(space,true);
            for (int side=0;side<2;side++)
            {
                var sites=side==0?Game.Sites:Game.Rival.Sites;
                for (int i=0;i<sites.Count;i++)
                {
                    var site=sites[i];
                    if (!site.Node || (side==0 ? site.Lost : !site.Seen || Game.ReportedTaken(i))) continue;
                    Marker(MapPoint(site.Position),site.Name,null,Glyph(site.Type),side==0?unitBlue:accent,
                        side==0?Action.LocateBase:Action.Enemy,i,space,(side==0?SiteKey:EnemySiteKey)|i,true);
                }
            }
            foreach (var g in Units)
                if (Current(g))
                {
                    var p=MapPoint(g.Position);
                    Dot(p,9,ink); Dot(p,5,unitBlue);
                    if ((mouse-p).sqrMagnitude<64) hint=g.Call;
                }
            foreach (var report in play.Picture.Values)
                if (Game.Ticks-report.At<=ReportLife)
                {
                    var p=MapPoint(report.Position);
                    Dot(p,11,ink); Dot(p,8,accent,true);
                }
        }

        void LayerPanel(Rect r)
        {
            if (layer==MapLayer.Supply) { RoutePanel(r); return; }
            ReadControl();
            Text("Map control",r.x+4,r.y+21,24,white,Type.Heavy);
            Text("Estimated from the latest reports",r.x+4,r.y+47,16,quiet);
            float x=r.x;
            int total=0,rounded=0;
            for (int i=1;i<=4;i++)
            {
                int k=i%4;
                float fraction=(float)totals[k]/influence.Length;
                float y=r.y+119+(i-1)*48;
                Block(x,r.y+74,r.width*fraction,12,zoneInk[k]);
                x+=r.width*fraction;
                Block(r.x+6,y-6,12,12,zoneInk[k]);
                Text(zones[k],r.x+30,y,18,paper,Type.Heavy);
                total+=totals[k];
                // A contested town alone is less than 1% of this district.
                // Never print zero beside a visible patch of occupied ground.
                int cumulative=Mathf.RoundToInt(1000f*total/influence.Length);
                int tenths=cumulative-rounded;
                string share=tenths==0 && totals[k]>0?"<0.1%":
                    Join(Number(tenths/10),".",Number(tenths%10),"%");
                Code(share,r.xMax-5,y,zoneInk[k],18,Align.Right);
                rounded=cumulative;
                Block(r.x,y+22,r.width,1,steel);
            }
            Text("How to read this map",r.x+4,r.y+324,18,paper,Type.Heavy);
            string Note(int line) => line switch
            {
                0=>"Bases and recent unit reports mark control.",
                1=>"Amber means both sides have a presence.",
                2=>"Grey means neither side has reported control.",
                3=>Phrase("Unit reports fade after {0} seconds.",ReportLife/20),
                _=>Game.Rules.Towns?"Town flags show actual capture status.":"This estimate does not change the score."
            };
            for (int i=0;i<5;i++) Text(Note(i),r.x+4,r.y+354+i*23,15,quiet,max:r.width-8);
            Text("Click the map to center the camera.",r.x+4,r.yMax-22,15,ice);
        }

        Group truck;
        Site pickup;
        int routeStep,routePage;
        string routeNotice;
        const int Trucks=0, Origins=1, Destinations=2;
        readonly List<(Group unit,Site site,int id)> routeRows=new(48);

        string UnitStores(Group g) => g.People==null || g.People.Length==0 ? "Awaiting report" :
            Join(Pair(g.People[0].Reserve,StockLimit(g)),g.Role==Role.Hauler?" cargo":" stores");
        Color32 StoreTint(Group g) => g==truck ? amber : g.People==null || g.People.Length==0 ? quiet :
            g.People[0].Reserve*4<=StockLimit(g)?accent:g.Role==Role.Hauler?calm:ice;

        void SelectTruck(Group next)
        {
            truck=next;
            pickup=Game.SupplyFor(truck)?.Source ?? pickup ?? Game.Company.Depot;
            if (!Game.CanSupplyFrom(pickup)) pickup=null;
            routeStep=pickup==null?Origins:Destinations;
            routePage=0;
        }

        internal void RouteAction(Action action,int id)
        {
            routeNotice=null;
            if (action==Action.SupplyPage) { routePage=Mathf.Max(0,routePage+id); return; }
            routePage=0;
            if (action==Action.SupplyStep)
            {
                if (id==3) { Fold(); Tab=4; return; }
                routeStep=id;
                return;
            }
            if (action==Action.CancelSupply)
            {
                Game.CancelSupply(truck);
                routeNotice="Truck detached. Cargo stays on board.";
                routeStep=Trucks;
                truck=null;
                pickup=null;
                return;
            }
            Group unit=action==Action.SupplyUnit?Game.Groups[id]:null;
            Site site=action==Action.SupplySite?Game.Sites[id]:null;
            if (unit?.Role==Role.Hauler)
            {
                if (Game.CanHaul(unit)) SelectTruck(unit);
                else routeNotice="Truck unavailable. Choose another truck.";
                return;
            }
            if (site!=null && (routeStep==Origins || truck==null && routeStep==Trucks))
            {
                if (!Game.CanSupplyFrom(site)) { routeNotice="Load at a forward base or depot."; return; }
                pickup=site;
                routeStep=truck==null?Trucks:Destinations;
                return;
            }
            if (truck==null) { routeNotice="Select a truck to start a supply line."; routeStep=Trucks; return; }
            if (pickup==null) { routeNotice="Choose a pickup site first."; routeStep=Origins; return; }
            routeNotice=Game.AssignSupply(truck,pickup,site,unit);
            if (routeNotice==null) routeStep=Trucks;
        }

        void SupplyMarkers(Rect bounds)
        {
            foreach (var site in Game.Sites)
            {
                if (!Game.CanSupplyTo(site)) continue;
                var color=site.Priority==Urgency.Paused?quiet:site.Run?.State==Freight.Blocked?accent:calm;
                if (site.Parent!=null && !site.Parent.Lost)
                    RouteStroke(site.Parent.Position,site.Position,color);
                if (site.Run!=null && !site.Run.Idle)
                {
                    MapPath(site.Run.Road,2.5f,color);
                    Vehicle(MapPoint(site.Run.Position),site.Run);
                }
            }
            foreach (var g in Units)
                if (g.Role==Role.Hauler && Game.SupplyFor(g) is SupplyLine line)
                {
                    RouteStroke(line.Source.Position,line.Target?.Position ?? line.Destination.Position,amber);
                    if (g.ActiveOrder) MapPath(g.Course,2.4f,white);
                }
            if (Game.Inbound.OnMap) Vehicle(MapPoint(Game.Inbound.Position),null);
            for (int i=0;i<Game.Sites.Count;i++)
            {
                var site=Game.Sites[i];
                if (!Game.CanSupplyTo(site)) continue;
                var pos=MapPoint(site.Position);
                int stores=Game.ReportedStores(site);
                var tint=site.Priority==Urgency.Paused || stores<0 ? quiet : stores*4<=site.Goal ? accent : site==pickup ? amber : calm;
                Dot(pos,14,tint);
                string stock=stores<0?"Awaiting report":site==Game.Sites[0]?StockReport(site):
                    Join(Pair(stores,site.Goal),site.Priority==Urgency.Paused?" paused":" stores");
                Marker(pos,site.Name,stock,Glyph(site.Type),tint,Action.SupplySite,i,bounds,SiteKey|i,true);
            }
            for (int pass=0;pass<2;pass++)
            foreach (var g in Units)
            {
                bool hauler=g.Role==Role.Hauler;
                if (hauler!=(pass==0) || g.ReportedAt<0 || g.LostAt>=0 || g.Safe || g.People==null || StockLimit(g)<=0) continue;
                var p=MapPoint(g.Position);
                var color=StoreTint(g);
                Dot(p,hauler?14:9,ink); Dot(p,hauler?9:5,color);
                if (Hitbox(new Rect(p.x-7,p.y-7,14,14),Action.SupplyUnit,null,g.Id))
                    hint=Join(g.Call,"  /  ",UnitStores(g));
                string detail=Game.SupplyFor(g)?.Status;
                Marker(p,g.Call,detail??UnitStores(g),Insignia(g.Role),color,Action.SupplyUnit,g.Id,bounds,ChartKey|g.Id,true);
            }
        }

        void RouteStroke(Vector2 from,Vector2 to,Color32 color)
        {
            var a=MapPoint(from);
            var b=MapPoint(to);
            float span=(b-a).magnitude;
            if (span<1) return;
            var dir=(b-a)/span;
            var side=Vector2.Perpendicular(dir);
            Stroke(a,b,5,shadow);
            Stroke(a,b,2,color);
            for (float t=18;t<span;t+=34)
            {
                var p=a+dir*t;
                Stroke(p,p-dir*5+side*4,2,color);
                Stroke(p,p-dir*5-side*4,2,color);
            }
        }

        void RoutePanel(Rect r)
        {
            if (truck!=null && !Game.CanHaul(truck))
            {
                truck=null;
                routeStep=Trucks;
                routeNotice="Truck unavailable. Choose another truck.";
            }
            if (!Game.CanSupplyFrom(pickup)) pickup=null;
            var line=Game.SupplyFor(truck);
            float x=r.x,y=r.y;
            Text("Supply lines",x+4,y+20,23,white,Type.Heavy);
            if (line!=null)
            {
                var stop=new Rect(r.xMax-89,y+2,89,34);
                Paint(stop,Hitbox(stop,Action.CancelSupply,"Detach this truck and stop here")?raised:slate);
                Text("Detach",stop.center.x,stop.center.y,15,accent,Type.Heavy,Align.Center);
            }
            Text(routeNotice??(line!=null?Join(line.Status,Phrase("   /   {0} delivered",line.Delivered)):
                "Green links are automatic. Add trucks here."),
                x+4,y+49,15,routeNotice==null?quiet:amber,max:r.width-8);
            for (int i=0;i<3;i++)
            {
                var step=new Rect(x,y+69+i*41,r.width,38);
                bool hot=Hitbox(step,Action.SupplyStep,null,i);
                bool on=routeStep==i;
                Paint(step,hot || on?raised:slate);
                if (on) Block(x,step.y,3,step.height,amber);
                Text(i==0?"Truck":i==1?"Load at":"Deliver to",x+12,step.center.y,15,on?amber:quiet,Type.Heavy);
                string value=i==0?truck?.Call:i==1?pickup?.Name:line?.Destination?.Name??line?.Target?.Call;
                Text(value??(i==0?"Select a truck":i==1?"FOB or depot":"Site or group"),
                    r.xMax-11,step.center.y,16,value==null?quiet:white,Type.Heavy,Align.Right,max:r.width-112);
            }

            routeRows.Clear();
            if (routeStep!=Trucks)
            {
                for (int i=0;i<Game.Sites.Count;i++)
                {
                    var site=Game.Sites[i];
                    if (routeStep==Origins?Game.CanSupplyFrom(site):Game.CanSupplyTo(site) && site!=pickup)
                        routeRows.Add((null,site,i));
                }
            }
            if (routeStep!=Origins)
                foreach (var g in Units)
                    if (routeStep==Trucks?Game.CanHaul(g):Game.CanSupplyGroup(g))
                        routeRows.Add((g,null,g.Id));
            string title=routeStep==Trucks?"Supply trucks":routeStep==Origins?"Pickup sites":"Delivery points";
            Text(title,x+4,y+218,18,white,Type.Heavy);
            int rows=Mathf.Max(1,Mathf.FloorToInt((r.height-301)/46));
            int pages=Mathf.Max(1,(routeRows.Count+rows-1)/rows);
            routePage=Mathf.Min(routePage,pages-1);
            if (pages>1)
            {
                Code(Pair(routePage+1,pages),r.xMax-56,y+218,quiet,14,Align.Center);
                for (int i=-1;i<=1;i+=2)
                {
                    var b=new Rect(r.xMax-72+i*40,y+201,32,33);
                    bool enabled=routePage+i>=0 && routePage+i<pages;
                    Paint(b,enabled && Hitbox(b,Action.SupplyPage,null,i)?raised:slate);
                    Text(i<0?"<":">",b.center.x,b.center.y,18,enabled?paper:quiet,Type.Heavy,Align.Center);
                }
            }
            if (routeRows.Count==0)
            {
                Text(routeStep==Trucks?"No available supply truck":routeStep==Origins?"No active pickup site":"No eligible destinations",
                    r.center.x,y+273,17,quiet,Type.Heavy,Align.Center);
                if (routeStep==Trucks)
                {
                    var b=new Rect(x+21,y+295,r.width-42,41);
                    Paint(b,Hitbox(b,Action.SupplyStep,"Open Support",3)?raised:slate);
                    Text("Find trucks in Support",b.center.x,b.center.y,16,amber,Type.Heavy,Align.Center);
                }
            }
            for (int i=0;i<rows && i+rows*routePage<routeRows.Count;i++)
            {
                var (unit,site,id)=routeRows[i+rows*routePage];
                var row=new Rect(x,y+238+i*46,r.width,45);
                bool hot=Hitbox(row,unit==null?Action.SupplySite:Action.SupplyUnit,null,id);
                bool selected=unit!=null?unit==truck || unit==line?.Target:site==pickup || site==line?.Destination;
                if (hot || selected) Paint(row,hot?raised:slate);
                float cy=row.center.y;
                var tint=unit==null?calm:StoreTint(unit);
                Icon(unit==null?Glyph(site.Type):Insignia(unit.Role),x+6,cy-10,20,tint);
                Text(unit?.Call??site.Name,x+34,cy-8,16,paper,Type.Heavy,max:147);
                string stock=unit!=null?UnitStores(unit):Game.ReportedStores(site)<0?"No report":
                    site==Game.Sites[0]?StockReport(site):Join(Pair(Game.ReportedStores(site),site.Goal)," stores");
                Text(stock,r.xMax-7,cy-8,14,tint,align:Align.Right,max:117);
                string status=unit==null?site.Priority==Urgency.Paused?"Deliveries paused":site.Run==null?
                    site.Parent?.Name??"Main supply site":FreightLabel(site):routeStep==Trucks?
                    Game.SupplyFor(unit) is SupplyLine current ? Join(current.Status,"  /  ",current.Destination?.Name??current.Target.Call) :
                    "Available":ReportLabel(unit.ReportedAt);
                Text(status,x+34,cy+10,13,quiet,max:r.width-40);
                Block(x,row.yMax,r.width,1,steel);
            }
            Text(routeStep==Trucks?"Select a truck to assign or edit its line.":routeStep==Origins?"Choose a base to collect stores from.":
                truck==null?"Pick a truck to supply one of these groups.":"Click a destination to start the shuttle.",
                x+4,r.yMax-37,15,ice,max:r.width-8);
            Text("Manual orders detach trucks. Red means low stock.",x+4,r.yMax-14,14,quiet,max:r.width-8);
        }
    }
}
