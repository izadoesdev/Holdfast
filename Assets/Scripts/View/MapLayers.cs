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
            if (layer==next && ExpandedMap) return;
            layer=next;
            ResetSupply();
            if (next==MapLayer.Supply) OpenSupply();
        }

        void LayerTabs(Rect r,bool mini=false)
        {
            float third=r.width/3;
            for (int i=0;i<layers.Length;i++)
            {
                var b=new Rect(r.x+i*third,r.y,third,r.height);
                bool pinned=mini && !ExpandedMap && i!=0 && (int)Pinned==i;
                if (pinned)
                {
                    b.width-=29;
                    ToolIcon(new Rect(b.xMax,b.y,29,b.height),15,Action.PinLayer,"Remove field overlay");
                }
                PanelTab(b,mini && i==0?"Map   M":layers[i],mini && i==0?Action.Chart:Action.MapLayer,i,
                    pinned || ExpandedMap && (int)layer==i,i==0?"District map   M":
                    i==1?"Show reported control and contested ground":"Inspect stores and assign supply trucks");
            }
        }

        // Reconstruct influence solely from reports. Flag areas override the estimate
        // with the game's public capture result, including an unclaimed flag.
        const int Cell=3, Across=(Battlefield.Width+Cell-1)/Cell, Down=(Battlefield.Height+Cell-1)/Cell;
        const int ReportLife=600,InspectReach=60;
        readonly byte[] influence=new byte[Across*Down];
        readonly int[] totals=new int[4];
        static readonly string[] zones={"Unclaimed","Friendly","Enemy","Contested"};
        static readonly Color32[] zoneInk={new(137,132,122,255),new(248,240,207,255),new(242,140,112,255),new(236,193,114,255)};
        internal static readonly Color32[] washes={new(32,30,27,153),new(223,212,169,148),new(184,67,52,163),new(222,149,49,201)};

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
        bool Current(Sighting report) => Game.Ticks-report.At<=ReportLife;

        internal const int ZoneStep=Cell;
        internal byte ZoneAt(Vector2 p) => influence[Mathf.Clamp((int)p.y/Cell,0,Down-1)*Across+
            Mathf.Clamp((int)p.x/Cell,0,Across-1)];
        internal bool ContestedAt(Vector2 position) => ZoneAt(position)==3;

        (Skirmish game,int tick,int? observer,bool revealed) control;
        internal void RefreshFieldControl()
        {
            // Paused inspection can change the reporting person without a tick.
            // Otherwise reread every five ticks, or at once after a rewind.
            bool revealed=play.View.RevealEnemies;
            int? observer=revealed || play.SelectedPerson<0 ? null : play.First.Reports[play.SelectedPerson].Key;
            if (control.game==Game && control.revealed==revealed && control.observer==observer &&
                (uint)(Game.Ticks-control.tick)<5) return;
            control=(Game,Game.Ticks,observer,revealed);
            System.Array.Clear(influence,0,influence.Length);
            System.Array.Clear(totals,0,totals.Length);
            foreach (var site in Game.Sites)
                if (site.Node && !site.Lost) Influence(site.Position,Skirmish.BaseReach(site),1);
            for (int i=0;i<Game.Foe.Sites.Count;i++)
            {
                var site=Game.Foe.Sites[i];
                if (site.Node && play.View.ShowsSite(site) && !play.View.RivalSiteTaken(i)) Influence(site.Position,Skirmish.BaseReach(site),2);
            }
            foreach (var g in Units)
                if (Current(g)) Influence(g.Position,Skirmish.PresenceReach,1);
            foreach (var report in play.Picture.Values)
                if (Current(report)) Influence(report.Position,Skirmish.PresenceReach,2);
            if (Game.Rules.Towns)
                foreach (var town in Game.Towns)
                    Influence(town.Center,Town.Radius,(byte)(town.Contested?3:town.Owner==Game.Viewer?1:town.Owner!=0?2:0),true);
            foreach (byte zone in influence) totals[zone]++;
        }

        void ControlOverlay()
        {
            RefreshFieldControl();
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
                var sites=side==0?Game.Sites:Game.Foe.Sites;
                for (int i=0;i<sites.Count;i++)
                {
                    var site=sites[i];
                    if (!site.Node || (side==0 ? site.Lost : !play.View.ShowsSite(site) || play.View.RivalSiteTaken(i))) continue;
                    Marker(MapPoint(site.Position),site.Name,null,Glyph(site.Type),side==0?friendlyMark:accent,
                        side==0?Action.LocateBase:Action.Enemy,i,space,(side==0?SiteKey:EnemySiteKey)|i,true);
                }
            }
            foreach (var g in Units)
                if (Current(g))
                {
                    var p=MapPoint(g.Position);
                    Dot(p,9,ink); Dot(p,5,friendlyMark);
                    if ((mouse-p).sqrMagnitude<64) hint=g.Call;
                }
            foreach (var report in play.Picture.Values)
                if (Current(report))
                {
                    var p=MapPoint(report.Position);
                    Dot(p,11,ink); Dot(p,8,accent,true);
                }
        }

        void LayerPanel(Rect r)
        {
            if (layer==MapLayer.Supply) { RoutePanel(r); return; }
            RefreshFieldControl();
            bool controlRevealed=control.revealed;
            Text("Map control",r.x+4,r.y+21,24,white,Type.Heavy);
            Text(controlRevealed?"Live enemy positions and friendly reports":"Estimated from the latest reports",r.x+4,r.y+47,16,quiet);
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
                if (Current(report) && (report.Position-point).sqrMagnitude<radius*radius)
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
                controlRevealed ? (foe==1?"   /   1 enemy":Phrase("   /   {0} enemies",foe)) :
                foe==1?"   /   1 enemy report":Phrase("   /   {0} enemy reports",foe)),
                r.x+12,top+38,15,paper);
            Text(controlRevealed?"Fog of war off":latest>=0?Join("Last enemy report  /  ",ReportLabel(latest)):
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
                    Dot(new Vector2(r.x+10,b.center.y),9,tint,ring:town.Owner==0);
                    Text(town.Name,r.x+25,b.center.y,15,paper,Type.Heavy,max:125);
                    Text(TownStatus(town),r.xMax-4,b.center.y,14,tint,Type.Heavy,Align.Right,max:155);
                    TownProgress(town,r.x,b.yMax-2,r.width,2);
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

    }
}
