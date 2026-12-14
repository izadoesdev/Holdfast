using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum MapLayer { Field, Control, Supply }

    public sealed partial class FieldHud
    {
        MapLayer layer;
        internal MapLayer Pinned { get; private set; }
        internal MapLayer FieldLayer => ExpandedMap || play.Mode!=Tool.Select || play.Modal ? MapLayer.Field : Pinned;

        internal void PinLayer(MapLayer next)
        {
            Pinned=next;
            Fold();
        }

        void PinButton(Rect r)
        {
            bool on=Pinned==layer;
            StationButton(new Rect(r.x,r.yMax-37,r.width,36),on?"Remove field overlay":
                layer==MapLayer.Control?"Show control on the field":"Show supply on the field",
                Action.PinLayer,on?0:(int)layer,on?amber:ice,"Close the map and toggle the live ground overlay");
        }

        static readonly string[] layers={"Map","Control","Supply"};
        internal void ShowLayer(MapLayer next)
        {
            layer=next;
            truck=null;
            pickup=null;
            deliverySite=null;
            deliveryGroup=null;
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
                bool pinned=mini && !ExpandedMap && i!=0 && (int)Pinned==i;
                bool on=pinned || ExpandedMap && (int)layer==i;
                bool hot=Hitbox(b,pinned?Action.PinLayer:mini && i==0?Action.Chart:Action.MapLayer,pinned?"Remove field overlay":i==0?"District map   M":
                    i==1?"Show reported control and contested ground":"Inspect stores and assign supply trucks",pinned?0:i);
                if (hot || on) Paint(b,hot?raised:slate);
                if (on) Block(b.x,b.yMax-2,b.width,2,amber);
                Text(mini && i==0 ? ExpandedMap?"Close":"Map M":layers[i],b.center.x,b.center.y,
                    mini?13:16,on?amber:hot?white:paper,Type.Heavy,Align.Center,max:third-4);
            }
        }

        // Reconstruct influence solely from reports. Flag areas override the estimate
        // with the game's public capture result, including an unclaimed flag.
        const int Cell=3, Across=(Battlefield.Width+Cell-1)/Cell, Down=(Battlefield.Height+Cell-1)/Cell;
        const int ReportLife=600,InspectReach=60;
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

        internal const int ZoneStep=Cell;
        internal byte ZoneAt(Vector2 p) => influence[Mathf.Clamp((int)p.y/Cell,0,Down-1)*Across+
            Mathf.Clamp((int)p.x/Cell,0,Across-1)];
        internal bool ContestedAt(Vector2 position) => ZoneAt(position)==3;

        int controlTick=-1;
        Skirmish controlGame;
        internal void RefreshFieldControl()
        {
            if (controlGame!=Game || Game.Ticks-controlTick>=5) ReadControl();
        }

        void ReadControl()
        {
            controlTick=Game.Ticks;
            controlGame=Game;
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
                float y=r.y+104+(i-1)*34;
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
                Block(r.x,y+16,r.width,1,steel);
            }
            var point=chart.Contains(mouse)?ToMap(play.Pointer):play.Rig.Focus;
            int zone=ZoneAt(point);
            int own=0,foe=0,latest=-1;
            const float radius=InspectReach;
            foreach (var g in Units)
                if (Current(g) && (g.Position-point).sqrMagnitude<radius*radius) own++;
            foreach (var report in play.Picture.Values)
                if (Game.Ticks-report.At<=ReportLife && (report.Position-point).sqrMagnitude<radius*radius)
                {
                    ++foe;
                    latest=Mathf.Max(latest,report.At);
                }
            float top=r.y+236;
            Paint(new Rect(r.x,top,r.width,73),slate);
            Block(r.x,top,3,73,zoneInk[zone]);
            int col=Mathf.Clamp((int)(point.x*8/Battlefield.Width),0,7);
            int row=Mathf.Clamp((int)((Battlefield.Height-point.y)*6/Battlefield.Height),0,5);
            Text(Join(columns[col],Number(row+1),"  /  ",zones[zone]),r.x+12,top+16,17,zoneInk[zone],Type.Heavy);
            Text(Phrase("Within {0} m",InspectReach),r.xMax-10,top+16,14,quiet,align:Align.Right);
            Text(Join(own==1?"1 friendly group":Phrase("{0} friendly groups",own),
                foe==1?"   /   1 enemy report":Phrase("   /   {0} enemy reports",foe)),
                r.x+12,top+38,15,paper);
            Text(latest>=0?Join("Last enemy report  /  ",ReportLabel(latest)):
                "Move over the map to inspect another area.",r.x+12,top+58,14,quiet,max:r.width-18);
            float y0=top+97;
            if (Game.Rules.Towns)
            {
                Text("Town flags",r.x+4,y0,18,paper,Type.Heavy);
                Text("Click to locate",r.xMax-4,y0,14,quiet,align:Align.Right);
                float pitch=Mathf.Min(49,(r.yMax-63-y0)/Game.Towns.Count);
                for (int i=0;i<Game.Towns.Count;i++)
                {
                    var town=Game.Towns[i];
                    var b=new Rect(r.x,y0+16+pitch*i,r.width,pitch);
                    if (Hitbox(b,Action.TownLabel,TownHint(town),i)) Paint(b,raised);
                    var tint=town.Contested?amber:OwnerTint(town.Owner);
                    Dot(new Vector2(r.x+10,b.center.y),9,tint);
                    Text(town.Name,r.x+25,b.center.y,15,paper,Type.Heavy,max:125);
                    Text(TownStatus(town),r.xMax-4,b.center.y,14,tint,Type.Heavy,Align.Right,max:155);
                    Block(r.x,b.yMax-2,r.width,2,steel);
                    if (town.Claim!=0)
                        Block(r.x,b.yMax-2,r.width*town.Progress,2,OwnerTint(town.Claim));
                }
            }
            else
            {
                Text("Reading control",r.x+4,y0,18,paper,Type.Heavy);
                Text("Bases and unit reports show presence.",r.x+4,y0+30,15,quiet);
                Text("Amber marks overlap. Grey is unclaimed.",r.x+4,y0+53,15,quiet);
                Text(Phrase("Reports expire after {0} seconds.",ReportLife/20),r.x+4,y0+76,15,quiet);
                Text("Click the map to center your view.",r.x+4,y0+109,15,ice);
            }
            PinButton(r);
        }

        Group truck;
        Site pickup,deliverySite;
        Group deliveryGroup;
        bool Previewing => deliverySite!=null || deliveryGroup!=null;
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

        bool IdleTruck(Group g) => Game.CanHaul(g) && Game.SupplyFor(g)==null && !g.ActiveOrder;

        internal void SuggestDelivery(Site site,Group group)
        {
            if (site!=null ? !Game.CanSupplyTo(site) : !Game.CanSupplyGroup(group))
            { routeNotice="This destination is no longer available."; return; }
            deliverySite=site;
            deliveryGroup=group;
            var at=site?.Position??group.Position;
            float best=float.PositiveInfinity;
            pickup=null;
            foreach (var origin in Game.Sites)
            {
                if (origin==site || !Game.CanSupplyFrom(origin)) continue;
                // Prefer usable stock, then the closest pickup to the recipient.
                float d=Vector2.Distance(origin.Position,at);
                if (Game.ReportedSurplus(origin)==0) d+=Battlefield.Width+Battlefield.Height;
                if (d<best) { best=d; pickup=origin; }
            }
            best=float.PositiveInfinity;
            truck=null;
            foreach (var g in Units)
            {
                if (!IdleTruck(g)) continue;
                bool loaded=g.People is { Length:>0 } && g.People[0].Reserve>0;
                float d=Vector2.Distance(g.Position,loaded || pickup==null?at:pickup.Position);
                if (!loaded && pickup!=null) d+=Vector2.Distance(pickup.Position,at);
                if (d<best) { best=d; truck=g; }
            }
            routeStep=Trucks;
            routePage=0;
            routeNotice=null;
        }

        // Negative ids select a site, non-negative ids select a group.
        int shortage;
        string MostUrgent()
        {
            float lowest=float.PositiveInfinity;
            string label=null;
            for (int i=0;i<Game.Sites.Count;i++)
            {
                var site=Game.Sites[i];
                if (!Game.CanSupplyTo(site) || site.Priority==Urgency.Paused || site.Goal<=0) continue;
                int stock=Game.ReportedStores(site);
                if (stock<0 || stock*4>site.Goal || stock>=lowest*site.Goal) continue;
                lowest=(float)stock/site.Goal;
                shortage=~i;
                label=site.Name;
            }
            foreach (var g in Units)
            {
                if (!Current(g) || !Game.CanSupplyGroup(g) || g.People is not { Length:>0 }) continue;
                int cap=StockLimit(g), stock=g.People[0].Reserve;
                if (cap<=0 || stock*4>cap || stock>=lowest*cap) continue;
                lowest=(float)stock/cap;
                shortage=g.Id;
                label=g.Call;
            }
            return label==null?null:Join(label,Phrase("   /   {0}% left",Mathf.RoundToInt(lowest*100)));
        }

        void Dispatch(Site site,Group group)
        {
            routeNotice=Game.AssignSupply(truck,pickup,site,group);
            if (routeNotice!=null) return;
            deliverySite=null;
            deliveryGroup=null;
            routeStep=Trucks;
        }

        internal void RouteAction(Action action,int id)
        {
            routeNotice=null;
            if (action==Action.SupplyPage) { routePage=Mathf.Max(0,routePage+id); return; }
            routePage=0;
            if (action==Action.PauseSupply)
            {
                if (Game.SupplyFor(truck) is SupplyLine active) Game.PauseSupply(truck,!active.Paused);
                return;
            }
            if (action==Action.QuickSupply)
            {
                if (!Previewing)
                    SuggestDelivery(id<0?Game.Sites[~id]:null,id>=0?Game.Groups[id]:null);
                else if (!IdleTruck(truck))
                    routeNotice="Truck is busy. Choose another truck.";
                else Dispatch(deliverySite,deliveryGroup);
                return;
            }
            if (action==Action.SupplyStep)
            {
                if (id==3) { Fold(); Tab=4; return; }
                if (id==Destinations) { deliverySite=null; deliveryGroup=null; }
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
                if (Previewing && IdleTruck(unit))
                {
                    truck=unit;
                    routeStep=Trucks;
                    routeNotice=null;
                }
                else if (Game.CanHaul(unit))
                {
                    deliverySite=null;
                    deliveryGroup=null;
                    SelectTruck(unit);
                }
                else routeNotice="Truck unavailable. Choose another truck.";
                return;
            }
            if (site!=null && routeStep==Origins)
            {
                if (!Game.CanSupplyFrom(site)) { routeNotice="Load at a forward base or depot."; return; }
                if (site==deliverySite) { routeNotice="Choose a different pickup site."; return; }
                pickup=site;
                routeStep=truck==null || Previewing?Trucks:Destinations;
                return;
            }
            if (truck==null || routeStep==Trucks) { SuggestDelivery(site,unit); return; }
            if (pickup==null) { routeNotice="Choose a pickup site first."; routeStep=Origins; return; }
            Dispatch(site,unit);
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
                    RouteStroke(line.Source.Position,line.Target?.Position ?? line.Destination.Position,line.Paused?quiet:amber);
                    if (g.ActiveOrder) MapPath(g.Course,2.4f,white);
                }
            if (Previewing && pickup!=null)
            {
                var end=deliverySite?.Position??deliveryGroup.Position;
                RouteStroke(pickup.Position,end,ice);
                Dot(MapPoint(end),28,ice,true);
                Dot(MapPoint(pickup.Position),24,ice,true);
                if (truck!=null) Dot(MapPoint(truck.Position),26,amber,true);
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

        void FlowMeter(Rect r,string name,int stock,int capacity,Color32 tint)
        {
            Text(name,r.x+4,r.y+11,15,paper,Type.Heavy,max:r.width-115);
            Text(stock<0?"No report":stock>capacity?Phrase("{0} stores",stock):Pair(stock,capacity),r.xMax-5,r.y+11,14,stock<0?quiet:tint,Type.Heavy,Align.Right);
            Block(r.x+4,r.y+25,r.width-8,5,steel);
            if (stock>0 && capacity>0)
                Block(r.x+4,r.y+25,(r.width-8)*Mathf.Min(1,(float)stock/capacity),5,tint);
        }

        // The three locations stay together while the truck travels. All bars
        // use the latest reported inventory, including the truck's own load.
        void RouteMonitor(Rect space,SupplyLine line)
        {
            if (space.height<80) return;
            var site=deliverySite??line?.Destination;
            var unit=deliveryGroup??line?.Target;
            var from=Previewing?pickup:line?.Source;
            if (from==null || site==null && unit==null || truck==null) return;
            int remaining=unit?.People is { Length:>0 }?unit.People[0].Reserve:site==null?-1:Game.ReportedStores(site);
            int target=site?.Goal??(unit.People is { Length:>0 }?StockLimit(unit):0);
            float x=space.x,y=space.y;
            Text("Reported stock",x+4,y+13,17,paper,Type.Heavy);
            if (site!=null && site!=Game.Sites[0])
                StationButton(new Rect(space.xMax-144,y-2,144,29),
                    site.Priority==Urgency.Paused?"Resume road":site.Priority==Urgency.High?"Road  /  High":"Road  /  Normal",
                    Action.Route,Game.Sites.IndexOf(site),site.Priority==Urgency.Paused?amber:ice,"Change automatic road priority");
            y+=34;
            if (space.height>=154)
            {
                FlowMeter(new Rect(x,y,space.width,36),from.Name,Game.ReportedStores(from),from.Goal,calm);
                y+=39;
                FlowMeter(new Rect(x,y,space.width,36),truck.Call,truck.People is { Length:>0 }?truck.People[0].Reserve:-1,
                    truck.Stats.Cargo,amber);
                y+=39;
            }
            FlowMeter(new Rect(x,y,space.width,36),site?.Name??unit.Call,remaining,target,remaining*4<=target?accent:ice);
            if (space.yMax-y<69) return;
            string detail=remaining<0?"Awaiting destination report":remaining>=target?"Stocked. The truck waits for demand.":
                Phrase("Short by {0} stores",target-remaining);
            Text(detail,x+4,y+53,15,quiet,max:space.width-8);
            if (space.yMax-y>=95)
                Text(site==null?"The shuttle follows the latest group report.":"The truck repeats the trip until stocked.",
                    x+4,y+76,14,quiet,max:space.width-8);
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
            if (Previewing && (deliverySite!=null?!Game.CanSupplyTo(deliverySite):!Game.CanSupplyGroup(deliveryGroup)))
            {
                deliverySite=null;
                deliveryGroup=null;
                routeNotice="Destination no longer available.";
            }
            Text("Supply lines",x+4,y+20,22,white,Type.Heavy);
            if (line!=null)
            {
                StationButton(new Rect(r.xMax-155,y+2,78,34),line.Paused?"Resume":"Pause",Action.PauseSupply,0,
                    line.Paused?calm:ice,"Keep the truck, its load and its assigned route");
                var stop=new Rect(r.xMax-73,y+2,73,34);
                Paint(stop,Hitbox(stop,Action.CancelSupply,"Detach this truck and stop here")?raised:slate);
                Text("Detach",stop.center.x,stop.center.y,15,accent,Type.Heavy,Align.Center);
            }
            string notice=routeNotice;
            if (notice==null && Previewing)
                notice=pickup==null?"No other pickup site available.":truck==null?"No idle truck. Choose one or order in Support.":
                    deliverySite?.Priority==Urgency.Paused?"Road paused. Resume deliveries at the site.":
                    Game.ReportedSurplus(pickup)==0?"No surplus reported. Truck may wait for stock.":
                    "Suggested shuttle  /  Dispatch to confirm";
            Text(notice??(line!=null?Join(line.Status,Phrase("   /   {0} delivered",line.Delivered)):
                "Green links are automatic. Add trucks here."),
                x+4,y+49,15,notice==null?quiet:amber,max:r.width-8);
            for (int i=0;i<3;i++)
            {
                var step=new Rect(x,y+69+i*41,r.width,38);
                bool hot=Hitbox(step,Action.SupplyStep,null,i);
                bool on=routeStep==i;
                Paint(step,hot || on?raised:slate);
                if (on) Block(x,step.y,3,step.height,amber);
                Text(i==0?"Truck":i==1?"Load at":"Deliver to",x+12,step.center.y,15,on?amber:quiet,Type.Heavy);
                string value=i==0?truck?.Call:i==1?pickup?.Name:deliverySite?.Name??deliveryGroup?.Call??line?.Destination?.Name??line?.Target?.Call;
                Text(value??(i==0?"Select a truck":i==1?"FOB or depot":"Site or group"),
                    r.xMax-11,step.center.y,16,value==null?quiet:white,Type.Heavy,Align.Right,max:r.width-112);
            }

            var prompt=new Rect(x,y+198,r.width,35);
            if (Previewing)
            {
                if (truck!=null && pickup!=null)
                    StationButton(prompt,Phrase("Dispatch truck   /   {0} cargo capacity",truck.Stats.Cargo),Action.QuickSupply,0,calm,
                        "Run repeated deliveries until detached or given a manual order");
                else if (pickup==null) StationButton(prompt,"Choose a pickup site",Action.SupplyStep,Origins,amber);
                else StationButton(prompt,"Find trucks in Support",Action.SupplyStep,3,amber);
            }
            else if (line!=null)
            {
                Text(UnitStores(truck),x+5,prompt.center.y,15,amber,Type.Heavy);
                Text(Join("Pickup  /  ",StockReport(line.Source)),r.xMax-4,prompt.center.y,14,ice,align:Align.Right,max:185);
            }
            else if (routeStep==Trucks && MostUrgent() is string low)
                StationButton(prompt,Join("Supply  /  ",low),Action.QuickSupply,shortage,accent,"Preview an idle truck for the lowest reported stock");
            else
                Text("Click a site or group for a suggested route.",x+4,prompt.center.y,15,ice,max:r.width-8);
            y+=39;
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
            float reserve=routeStep==Trucks && (Previewing || line!=null)?84:0;
            int rows=Mathf.Max(1,Mathf.FloorToInt((r.height-380-reserve)/46));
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
                if (routeStep==Trucks && !Previewing)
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
                    unit.ActiveOrder?"On orders":"Available":ReportLabel(unit.ReportedAt);
                Text(status,x+34,cy+10,13,quiet,max:r.width-40);
                Block(x,row.yMax,r.width,1,steel);
            }
            if (routeStep==Trucks && routeRows.Count>0 && (Previewing || line!=null))
            {
                float end=y+249+Mathf.Min(rows,routeRows.Count-routePage*rows)*46;
                RouteMonitor(new Rect(x,end,r.width,r.yMax-102-end),line);
            }
            Text(routeStep==Trucks?"Select a truck to assign or edit its line.":routeStep==Origins?"Choose a base to collect stores from.":
                truck==null?"Pick a truck to supply one of these groups.":"Click a destination to start the shuttle.",
                x+4,r.yMax-79,15,ice,max:r.width-8);
            Text("Manual orders detach trucks. Red means low stock.",x+4,r.yMax-56,14,quiet,max:r.width-8);
            PinButton(r);
        }
    }
}
