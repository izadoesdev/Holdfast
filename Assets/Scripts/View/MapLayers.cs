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
            string name=layer==MapLayer.Control ? (on?"Unpin control":"Keep control visible") :
                (on?"Remove field overlay":"Show supply on the field");
            StationButton(new Rect(r.x,r.yMax-37,r.width,36),name,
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

        void LayerTabs(Rect r)
        {
            float width=r.width/layers.Length;
            for (int i=0;i<layers.Length;i++)
                PanelTab(new Rect(r.x+i*width,r.y,width,r.height),layers[i],Action.MapLayer,i,(int)layer==i,
                    i==0?"District map   M":i==1?"Show reported control and contested ground":"Inspect stores and assign supply trucks",
                    i==0?28:i==1?20:11);
        }

        internal float TerritoryOpacity => play.Minimal || play.InAir || play.Modal || ExpandedMap ||
            play.Mode!=Tool.Select || Pinned==MapLayer.Supply ? 0 : zoomControl;
        internal float GroundOpacity => Shader.GetGlobalFloat(territoryWeight);

        // Ease wheel steps into district view. Jumping back to a unit clears the overlay immediately.
        internal static float ControlFade(float span,float current,float elapsed,bool pinned=false)
        {
            if (pinned) return 1;
            float target=Mathf.SmoothStep(0,1,Mathf.InverseLerp(150,300,span));
            return target==0 ? 0 : Mathf.MoveTowards(current,target,elapsed*10);
        }

        const int Cell=ControlHistory.Cell, BorderLevel=ControlHistory.BorderLevel, SurveyTicks=ControlHistory.SurveyTicks;
        int Across,Down;
        const int InspectReach=60;
        Color32[] fronts;

        ControlHistory commandControl,localControl;
        int lastSurvey;
        readonly ControlTotals controlTotals=new();
        bool territoryDirty;
        int lastControlTick,frontStart;
        float zoomControl, publishedWeight, publishedBlend;
        float FrontBlend(float tick) => Mathf.SmoothStep(0,1,(tick-frontStart)/SurveyTicks);
        static readonly string[] zones={"Unclaimed","Friendly","Enemy","Contested"};
        internal static readonly Color32 territoryFriendly=new(129,229,172,255), territoryEnemy=new(255,144,120,255);
        static readonly Color32[] zoneInk={new(182,174,159,255),territoryFriendly,territoryEnemy,new(244,210,144,255)};
        static readonly int territoryMap=Shader.PropertyToID("_TerritoryMap"), territoryWeight=Shader.PropertyToID("_TerritoryWeight");
        static readonly int territoryBlend=Shader.PropertyToID("_TerritoryBlend");
        Texture2D territory;
        (int tick,int viewer,int seat,int? observer,bool revealed,long flags) control;

        void ResetControl()
        {
            control=default;
            lastControlTick=0;
            zoomControl=0;
            var map=Game.Map;
            Across=map.Width/Cell;
            Down=map.Height/Cell;
            MapFlags();
            bool resize=!territory || territory.width!=Across || territory.height!=Down;
            if (resize)
            {
                if (territory) Destroy(territory);
                territory=null;
                fronts=new Color32[Across*Down];
            }
            else System.Array.Clear(fronts,0,fronts.Length);
            if (resize || Game.Rules.Towns || commandControl==null)
            {
                commandControl=Game.Rules.Towns ? null : new ControlHistory(Across,Down);
                localControl=new ControlHistory(Across,Down,Game.CommandGround??commandControl);
            }
            else
            {
                commandControl.ResetDistrict();
                localControl.ResetDistrict();
            }
            territoryDirty=true;
            controlTotals.Invalidate();
            publishedWeight=0;
            publishedBlend=-1;
            Shader.SetGlobalFloat(territoryWeight,publishedWeight);
            if (!territory)
            {
                territory=new Texture2D(Across,Down,TextureFormat.RGBA32,false,true)
                    { name="Reported control", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear };
                Shader.SetGlobalTexture(territoryMap,territory);
                Shader.SetGlobalVector("_TerritoryOwn",((Color)territoryFriendly).linear);
                Shader.SetGlobalVector("_TerritoryRival",((Color)territoryEnemy).linear);
                Shader.SetGlobalVector("_TerritoryDisputed",((Color)amber).linear);
            }
        }

        // Clamp both ends of a fade before deciding whether the visible field changed.
        internal readonly struct ControlFlag
        {
            internal readonly int Cell, Order;
            readonly int depth;
            readonly bool own, foe;
            internal ControlFlag(int cell,int order,int depth,bool own=false,bool foe=false)
            {
                Cell=cell;
                Order=order;
                this.depth=depth;
                this.own=own;
                this.foe=foe;
            }

            internal ControlFlag For(int owner,bool contested,int viewer) =>
                new(Cell,Order,depth,contested || owner==viewer,contested || owner!=0 && owner!=viewer);

            byte Limit(byte value,bool held) => (byte)(held ? Mathf.Max(value,BorderLevel+depth) :
                Mathf.Min(value,BorderLevel-1-depth));
            internal Color32 Limit(Color32 s) => new(Limit(s.r,own),Limit(s.g,foe),Limit(s.b,own),Limit(s.a,foe));
        }

        readonly List<ControlFlag> publicFlags=new();
        void MapFlags()
        {
            publicFlags.Clear();
            const int reach=Town.SearchRadius+Cell;
            for (int i=0;i<Game.CaptureTowns;i++)
            {
                var town=Game.Towns[i];
                for (int y=Mathf.Max(0,(int)(town.Center.y-reach)/Cell);y<=Mathf.Min(Down-1,(int)(town.Center.y+reach)/Cell);y++)
                for (int x=Mathf.Max(0,(int)(town.Center.x-reach)/Cell);x<=Mathf.Min(Across-1,(int)(town.Center.x+reach)/Cell);x++)
                {
                    var at=new Vector2((x+.5f)*Cell,(y+.5f)*Cell);
                    int block=town.BlockAt(at);
                    if (block<0) continue;
                    var edge=town.Outline(block);
                    float depth=Town.SearchRadius;
                    for (int j=0,k=edge.Count-1;j<edge.Count;k=j++)
                        depth=Mathf.Min(depth,Battlefield.DistanceToLine(at,edge[k],edge[j]));
                    publicFlags.Add(new ControlFlag(y*Across+x,i*Town.BlockCount+block,Mathf.FloorToInt(2*depth)));
                }
            }
            publicFlags.Sort((a,b)=>a.Cell==b.Cell ? a.Order.CompareTo(b.Order) : a.Cell.CompareTo(b.Cell));
        }

        // A flag can force a new survey before the previous frontier has finished moving.
        internal static Color32 NextFront(Color32 old,byte own,byte foe,float blend,bool switched)
        {
            if (switched) return new Color32(own,foe,own,foe);
            if (blend>=1) return new Color32(own,foe,old.r,old.g);
            return new Color32(own,foe,(byte)Mathf.RoundToInt(Mathf.Lerp(old.b,old.r,blend)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(old.a,old.g,blend)));
        }

        bool Current(Group g) => ControlHistory.Current(g,Game.Ticks);
        bool Current(Sighting report) => ControlHistory.Current(report.At,Game.Ticks);

        internal static byte Zone(float own,float foe) => (byte)((own>=BorderLevel-.5f?1:0) | (foe>=BorderLevel-.5f?2:0));
        internal byte ZoneAt(Vector2 p)
        {
            // Match the bilinear texture lookup on either side of a frontier.
            float x=Mathf.Clamp(p.x/Cell-.5f,0,Across-1), y=Mathf.Clamp(p.y/Cell-.5f,0,Down-1);
            int i=(int)y*Across+(int)x, dx=(int)x==Across-1?0:1, dy=(int)y==Down-1?0:Across;
            var a=fronts[i]; var b=fronts[i+dx];
            var c=fronts[i+dy]; var d=fronts[i+dy+dx];
            float u=x-(int)x,v=y-(int)y;
            float Blend(float l,float r,float t,float s) => Mathf.Lerp(Mathf.Lerp(l,r,u),Mathf.Lerp(t,s,u),v);
            float mix=FrontBlend(play.AirTick);
            return Zone(Mathf.Lerp(Blend(a.b,b.b,c.b,d.b),Blend(a.r,b.r,c.r,d.r),mix),
                        Mathf.Lerp(Blend(a.a,b.a,c.a,d.a),Blend(a.g,b.g,c.g,d.g),mix));
        }
        internal bool ContestedAt(Vector2 position) => ZoneAt(position)==3;

        void RefreshFieldControl()
        {
            bool revealed=play.View.RevealEnemies;
            int? observer=revealed || play.SelectedPerson<0 ? null : play.First.Reports[play.SelectedPerson].Key;
            bool reset=Game.Ticks<lastControlTick || control.viewer!=Game.Viewer || control.seat!=play.Lan.LocalSeat;
            lastControlTick=Game.Ticks;
            bool switched=reset || control.revealed!=revealed || control.observer!=observer;
            // Dropping sight clears both ends of the fade, even while paused.
            long flags=0;
            for (int i=0;i<Game.CaptureTowns;i++)
                for (int j=0;j<Town.BlockCount;j++)
                {
                    var block=play.View.Observe(Game.Towns[i]).Block(j);
                    flags=flags*4+(block==null ? 1 : block.Contested ? 3 : Game.Relative(block.Owner)+1);
                }
            bool flagsChanged=control.flags!=flags;
            if (!switched && !flagsChanged && Game.Ticks-control.tick<(play.Paused ? 1 : SurveyTicks)) return;
            control=(Game.Ticks,Game.Viewer,play.Lan.LocalSeat,observer,revealed,flags);

            // A Town Control match already advances every command picture in the simulation.
            bool local=observer.HasValue || revealed;
            if (commandControl!=null)
            {
                Game.SurveyControl(commandControl,Game.Viewer);
                if (reset) commandControl.ClearClaims();
            }
            if (local)
            {
                Game.SurveyControl(localControl,Game.Viewer,play.Picture,revealed);
                if (switched) localControl.ClearClaims();
            }
            var active=local ? localControl : Game.CommandGround??commandControl;
            if (!switched && !flagsChanged && lastSurvey==active.Revision) return;
            lastSurvey=active.Revision;
            if (reset || flagsChanged)
                for (int i=0;i<publicFlags.Count;i++)
                {
                    var flag=publicFlags[i];
                    var block=play.View.Observe(Game.Towns[flag.Order/Town.BlockCount]).Block(flag.Order%Town.BlockCount);
                    publicFlags[i]=flag.For(block?.Owner ?? 0,block?.Contested==true,Game.Viewer);
                }
            bool changed=active.Apply(fronts,FrontBlend(Game.Ticks),switched,publicFlags,flagsChanged);
            frontStart=switched ? Game.Ticks-SurveyTicks : Game.Ticks;
            if (!changed) return;
            controlTotals.Invalidate();
            territoryDirty=true;
        }

        internal void GroundControl()
        {
            // Ground fog follows the same frontier even when the control colors are hidden.
            RefreshFieldControl();
            if (play.Paused) frontStart=Game.Ticks-SurveyTicks;
            zoomControl=ControlFade(play.Rig.Span,zoomControl,Time.unscaledDeltaTime,Pinned==MapLayer.Control);
            float weight=TerritoryOpacity;
            if (weight!=publishedWeight)
            {
                Shader.SetGlobalFloat(territoryWeight,weight);
                publishedWeight=weight;
            }
            if (territoryDirty)
            {
                territory.SetPixels32(fronts);
                territory.Apply(false);
                territoryDirty=false;
            }
            float blend=FrontBlend(play.AirTick);
            if (blend!=publishedBlend)
            {
                Shader.SetGlobalFloat(territoryBlend,blend);
                publishedBlend=blend;
            }
        }

        void ControlOverlay()
        {
            // Negative U selects the same survey in Ink without touching the
            // portrait atlas or spending one canvas quad per row of cells.
            Paint(chart,Fade(Color.white,ExpandedMap?1:TerritoryOpacity),DistrictSource(-2));
        }

        void ControlMarkers(Rect space)
        {
            if (Game.Towns.Count>0) TownMarkers(space,true);
            for (int a=0;a<Game.Armies.Count;a++)
            {
                bool own=a==0;
                var army=own?Game.Own:RivalAt(a-1);
                for (int i=0;i<army.Sites.Count;i++)
                {
                    var site=army.Sites[i];
                    if (!Game.ControlNode(army,i,Game.Viewer,play.View.RevealEnemies)) continue;
                    int id=own?i:EnemySiteId(army,i);
                    Marker(MapPoint(site.Position),own?site.Name:RivalSiteName(site,i),null,Glyph(site.Type),
                        OwnerTint(army.Side),own?Action.LocateBase:Action.Enemy,id,space,(own?SiteKey:EnemySiteKey)|id,true);
                }
            }
            foreach (var g in Units)
                if (Current(g))
                {
                    var p=MapPoint(g.Position);
                    if (!chart.Contains(p)) continue;
                    Dot(p,9,ink); Dot(p,5,territoryFriendly);
                    if ((mouse-p).sqrMagnitude<64) hint=g.Call;
                }
            foreach (var report in play.Picture.Values)
                if (Current(report))
                {
                    var p=MapPoint(report.Position);
                    if (!chart.Contains(p)) continue;
                    Dot(p,11,ink); Dot(p,8,ContactTint(report.Key,territoryEnemy),true);
                    ChartContactHint(p,report.Key);
                }
        }

        // A linear fade can cross a side's threshold only if the two ends disagree.
        internal sealed class ControlTotals
        {
            readonly int[] settled=new int[4], totals=new int[4];
            readonly List<Color32> changing=new();
            float last=-1;

            internal void Invalidate() => last=-1;

            internal int[] Count(Color32[] fronts,float blend)
            {
                if (blend==last || last>=0 && changing.Count==0) return totals;
                if (last<0)
                {
                    System.Array.Clear(settled,0,settled.Length);
                    changing.Clear();
                    foreach (var s in fronts)
                    {
                        int zone=Zone(s.r,s.g);
                        if (Zone(s.b,s.a)==zone) settled[zone]++;
                        else changing.Add(s);
                    }
                }
                settled.CopyTo(totals,0);
                foreach (var s in changing) totals[Zone(Mathf.Lerp(s.b,s.r,blend),Mathf.Lerp(s.a,s.g,blend))]++;
                last=blend;
                return totals;
            }
        }

        void MapTowns(Rect area,float top,float bottom,Action action)
        {
            float pitch=Mathf.Min(48,(bottom-top)/Game.Towns.Count);
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                var row=new Rect(area.x,top+i*pitch,area.width,pitch);
                bool hot=Hitbox(row,action,id:i);
                if (hot) hint=TownHint(town);
                if (hot || hover==(Action.TownLabel,i)) Paint(row,fieldHover);
                TownDiamond(i,new Vector2(row.x+12,row.center.y),11);
                Text(town.Name,row.x+30,row.center.y,16,white,Type.Heavy,max:122);
                if (Game.Rules.Towns && town.Owner==0 && !town.Contested && play.View.Observe(town).Claim==null)
                    TownProgress(town,row.xMax-90,row.center.y-3,84,6);
                else
                {
                    Text(TownStatus(town),row.xMax-4,row.center.y,14,TownTint(town),Type.Heavy,Align.Right,max:152);
                    TownProgress(town,row.x,row.yMax-2,row.width,2);
                }
            }
        }

        void LayerPanel(Rect r)
        {
            if (layer==MapLayer.Supply) { RoutePanel(r); return; }
            // Only this panel needs area shares. It can open on a cached field while paused.
            var totals=controlTotals.Count(fronts,FrontBlend(play.AirTick));
            bool controlRevealed=control.revealed;
            Text("Map control",r.x+4,r.y+21,24,white,Type.Heavy);
            Text(controlRevealed?"Live enemy positions and friendly reports":
                Game.Rules.Towns?"Dashes mark streets outside your view":"Reported control holds until contested",r.x+4,r.y+47,16,quiet);
            float x=r.x;
            int total=0,rounded=0;
            for (int i=1;i<=4;i++)
            {
                int k=i%4;
                float fraction=(float)totals[k]/fronts.Length;
                float y=r.y+104+(i-1)/2*30;
                float left=r.x+(i-1)%2*(r.width*.5f+4);
                Block(x,r.y+74,r.width*fraction,12,zoneInk[k]);
                x+=r.width*fraction;
                Block(left+3,y-5,9,10,zoneInk[k]);
                Text(zones[k],left+20,y,16,paper,Type.Heavy,max:r.width*.5f-83);
                total+=totals[k];
                // A contested town alone is less than 1% of this district.
                // Never print zero beside a visible patch of occupied ground.
                int cumulative=Mathf.RoundToInt(1000f*total/fronts.Length);
                int tenths=cumulative-rounded;
                string share=tenths==0 && totals[k]>0?"<0.1%":
                    Join(Number(tenths/10),".",Number(tenths%10),"%");
                Code(share,left+r.width*.5f-7,y,zoneInk[k],16,Align.Right);
                rounded=cumulative;
            }
            var point=InspectionPoint;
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
            string block=null, status=zones[zone];
            for (int t=0;t<Game.Towns.Count && Game.Rules.Mode!=BattleMode.Holdout;t++)
            {
                var town=Game.Towns[t];
                int i=town.BlockAt(point);
                if (i<0 || Game.IsGate(town) && i is not (1 or 2)) continue;
                if (!Game.IsGate(town) && play.View.Observe(town).Block(i)==null) status="Unobserved";
                if (ZoomedDistrict) block=BlockCaption(town,i);
                break;
            }
            float top=r.y+158;
            Paint(new Rect(r.x,top,r.width,73),slate);
            Block(r.x,top,3,73,zoneInk[zone]);
            Text(Join(GridName(point),"  /  ",status),r.x+12,top+16,17,zoneInk[zone],Type.Heavy);
            Text(Phrase("Within {0} m",InspectReach),r.xMax-10,top+16,14,quiet,align:Align.Right);
            Text(Join(own==1?"1 friendly group":Phrase("{0} friendly groups",own),
                controlRevealed ? (foe==1?"   /   1 enemy":Phrase("   /   {0} enemies",foe)) :
                foe==1?"   /   1 enemy report":Phrase("   /   {0} enemy reports",foe)),
                r.x+12,top+38,15,paper);
            string age=controlRevealed?"Fog of war off":latest>=0?ReportLabel(latest):null;
            if (block!=null)
                Text(block,r.x+12,top+58,15,focusGold,Type.Heavy,max:r.width-(age==null ? 18 : 112));
            if (age!=null) Text(age,r.xMax-10,top+58,14,quiet,align:Align.Right);
            float y0=top+97;
            if (Game.Towns.Count>0)
            {
                Text(Game.Rules.Towns ? "Town blocks" : "Objectives",r.x+4,y0,18,paper,Type.Heavy);
                Text("Click to locate",r.xMax-4,y0,14,quiet,align:Align.Right);
                MapTowns(r,y0+16,r.yMax-47,Action.TownLabel);
                DistrictLocator(r,y0+16+Game.Towns.Count*48,r.yMax-47);
            }
            else
            {
                Text(Phrase("Bases and reports from the last {0}s",ControlHistory.ReportLife/Production.TicksPerSecond),r.x+4,y0,15,quiet);
                DistrictLocator(r,y0+16,r.yMax-47);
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

    internal sealed partial class ControlHistory
    {
        // Unchanged reports keep the same claim. A frontier can still be
        // partway through its fade when a different part of the map changes.
        internal bool Apply(Color32[] fronts=null,float blend=1,bool switched=false,
            List<FieldHud.ControlFlag> flags=null,bool flagsChanged=false)
        {
            if ((flagsChanged || switched) && flags!=null)
                foreach (var flag in flags) Mark(flag.Cell,refresh,refreshRows);
            bool changed=false;
            int next=0, count=flags?.Count??0;
            for (int y=0;y<down;y++)
            {
                if (!refreshRows[y] && !switched) continue;
                refreshRows[y]=false;
                int row=y*across;
                for (int k=0;k<runs;k++)
                {
                    int run=y*runs+k;
                    if (!refresh[run] && !(switched && touched[run])) continue;
                    touched[run]=true;
                    refresh[run]=false;
                    if (fronts==null) continue;
                    int first=row+k*Run;
                    int end=Mathf.Min(first+Run,row+across);
                    while (next<count && flags[next].Cell<first) ++next;
                    for (int i=first;i<end;i++)
                    {
                        var (own,foe)=At(i);
                        ref var f=ref fronts[i];
                        var value=FieldHud.NextFront(f,own,foe,blend,switched);
                        while (next<count && flags[next].Cell==i) value=flags[next++].Limit(value);
                        if (f.r!=value.r || f.g!=value.g || f.b!=value.b || f.a!=value.a)
                        {
                            f=value;
                            changed=true;
                        }
                        if (f.r!=f.b || f.g!=f.a) refreshRows[y]=refresh[run]=true;
                    }
                }
            }
            return changed;
        }
    }
}
