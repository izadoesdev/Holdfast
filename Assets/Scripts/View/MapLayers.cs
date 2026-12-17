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

        const int Cell=4;
        int Across,Down;
        const int ReportLife=30*Production.TicksPerSecond, InspectReach=60, BorderLevel=128, SurveyTicks=5;
        Color32[] fronts;
        byte[] crossingCost;

        internal sealed class ControlHistory
        {
            // Each sweep reads its preceding cell and three cells in the preceding row.
            // Revisit short runs in that order until their outputs stop changing.
            const int Run=8;
            readonly int across, down, runs;
            readonly bool[] dirty, refresh, touched;
            readonly bool[] dirtyRows, refreshRows;
            readonly (byte own,byte foe)[] sources, forward;
            readonly (byte own,byte foe)[] claims;
            internal readonly (byte own,byte foe)[] Strength;
            List<(int cell,int strength)> previous=new(256);

            internal ControlHistory(int width,int height,ControlHistory sharedField=null)
            {
                across=width;
                down=height;
                runs=(width+Run-1)/Run;
                dirty=new bool[runs*height];
                refresh=new bool[dirty.Length];
                dirtyRows=new bool[height];
                refreshRows=new bool[height];
                // Both histories can leave pixels to replace on a switch. Share only coverage.
                touched=sharedField?.touched??new bool[dirty.Length];
                sources=new (byte,byte)[width*height];
                forward=new (byte,byte)[sources.Length];
                Strength=new (byte,byte)[sources.Length];
                claims=new (byte,byte)[sources.Length];
            }

            internal void ClearClaims() => System.Array.Clear(claims,0,claims.Length);

            internal void ResetDistrict()
            {
                ClearClaims();
                System.Array.Clear(touched,0,touched.Length);
                System.Array.Clear(refresh,0,refresh.Length);
                System.Array.Clear(refreshRows,0,refreshRows.Length);
                System.Array.Clear(forward,0,forward.Length);
                System.Array.Clear(Strength,0,Strength.Length);
                foreach (var (cell,_) in previous) sources[cell]=default;
                previous.Clear();
            }

            void Mark(int cell,bool[] pending,bool[] rows)
            {
                int y=cell/across;
                rows[y]=true;
                pending[y*runs+cell%across/Run]=true;
            }

            internal bool Survey(byte[] cost,ref List<(int cell,int strength)> seeds)
            {
                // A moving report affects its old and new cells. Reordering can
                // mark extra runs, but a stationary source needn't start a sweep.
                bool changed=false;
                int count=Mathf.Max(previous.Count,seeds.Count);
                for (int i=0;i<count;i++)
                {
                    if (i<previous.Count && i<seeds.Count && previous[i]==seeds[i]) continue;
                    if (i<previous.Count) Mark(previous[i].cell,dirty,dirtyRows);
                    if (i<seeds.Count) Mark(seeds[i].cell,dirty,dirtyRows);
                    changed=true;
                }
                if (!changed) return false;
                // Several reports can share a cell. Keep the strongest remaining one.
                foreach (var (cell,_) in previous) sources[cell]=default;
                foreach (var (cell,strength) in seeds)
                {
                    ref var s=ref sources[cell];
                    if (strength>0) s.own=(byte)Mathf.Max(s.own,strength);
                    else s.foe=(byte)Mathf.Max(s.foe,-strength);
                }
                (seeds,previous)=(previous,seeds);
                Spread(1,cost,sources,forward);
                Spread(-1,cost,forward,Strength);
                return true;
            }

            void Spread(int direction,byte[] cost,(byte own,byte foe)[] input,(byte own,byte foe)[] output)
            {
                int rowStep=direction*across;
                for (int y=direction>0?0:down-1;(uint)y<down;y+=direction)
                {
                    if (!dirtyRows[y]) continue;
                    dirtyRows[y]=false;
                    for (int k=direction>0?0:runs-1;(uint)k<runs;k+=direction)
                    {
                        int run=y*runs+k;
                        if (!dirty[run]) continue;
                        bool changed=false;
                        int left=k*Run, right=Mathf.Min(left+Run,across);
                        for (int x=direction>0?left:right-1;x>=left && x<right;x+=direction)
                        {
                            int i=y*across+x, step=cost[i];
                            if (step==255) continue;
                            bool side=(uint)(x-direction)<across;
                            var a=side ? output[i-direction] : default;
                            int r=a.own, g=a.foe;
                            if ((uint)(y-direction)<down)
                            {
                                int prev=i-rowStep;
                                var b=output[prev];
                                var c=side ? output[prev-direction] : default;
                                var d=(uint)(x+direction)<across ? output[prev+direction] : default;
                                int extra=(step*2+2)/5;
                                r=Mathf.Max(Mathf.Max(r,b.own),Mathf.Max(c.own,d.own)-extra);
                                g=Mathf.Max(Mathf.Max(g,b.foe),Mathf.Max(c.foe,d.foe)-extra);
                            }
                            var next=((byte)Mathf.Max(input[i].own,r-step),(byte)Mathf.Max(input[i].foe,g-step));
                            if (next==output[i]) continue;
                            output[i]=next;
                            changed=true;
                        }
                        // Changed forward values are the reverse sweep's input.
                        dirty[run]=changed && direction>0;
                        if (!changed) continue;
                        if (direction>0) dirtyRows[y]=true;
                        else refreshRows[y]=refresh[run]=true;
                        if ((uint)(k+direction)<runs) dirty[run+direction]=true;
                        if ((uint)(y+direction)>=down) continue;
                        dirtyRows[y+direction]=true;
                        for (int j=Mathf.Max(0,k-1);j<=Mathf.Min(k+1,runs-1);j++)
                            dirty[(y+direction)*runs+j]=true;
                    }
                }
            }

            // Unchanged reports keep the same claim. A frontier can still be
            // partway through its fade when a different part of the map changes.
            internal bool Apply(Color32[] fronts=null,float blend=1,bool switched=false,
                List<ControlFlag> flags=null,bool flagsChanged=false)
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
                        int first=row+k*Run;
                        int end=Mathf.Min(first+Run,row+across);
                        while (next<count && flags[next].Cell<first) ++next;
                        for (int i=first;i<end;i++)
                        {
                            var (own,foe)=HoldGround(ref claims[i],Strength[i].own,Strength[i].foe);
                            if (fronts==null) continue;
                            ref var f=ref fronts[i];
                            var value=NextFront(f,own,foe,blend,switched);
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
        ControlHistory commandControl,localControl;
        List<(int cell,int strength)> seeds=new(256);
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
        (int tick,int viewer,int seat,int? observer,bool revealed,int flags) control;

        // Crossing costs use only the published district,
        // never pathfinding obstacles, live traffic or unseen construction.
        void ResetControl()
        {
            control=default;
            lastControlTick=0;
            zoomControl=0;
            var map=Game.Map;
            gridNames.Clear();
            Across=map.Width/Cell;
            Down=map.Height/Cell;
            MapFlags();
            if (!territory || territory.width!=Across || territory.height!=Down)
            {
                if (territory) Destroy(territory);
                territory=null;
                crossingCost=new byte[Across*Down];
                fronts=new Color32[crossingCost.Length];
                commandControl=new ControlHistory(Across,Down);
                localControl=new ControlHistory(Across,Down,commandControl);
            }
            else
            {
                System.Array.Clear(fronts,0,fronts.Length);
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
            for (int y=0;y<Down;y++)
            for (int x=0;x<Across;x++)
            {
                var p=new Vector2((x+.5f)*Cell,(y+.5f)*Cell);
                float rise=Mathf.Abs(map.Bed(p+Vector2.right*2)-map.Bed(p-Vector2.right*2))+
                    Mathf.Abs(map.Bed(p+Vector2.up*2)-map.Bed(p-Vector2.up*2));
                crossingCost[y*Across+x]=(byte)(map.Bridge(p) ? 3 : map.Shore(p)<0 ? 255 :
                    map.OnRoad(p) ? 3 : 5+Mathf.Min(6,Mathf.RoundToInt(rise*3)));
            }
            foreach (var prop in map.Layout.props)
                if (Battlefield.Tree(prop.model) && map.Size.Inside(prop.Point))
                {
                    ref byte cost=ref crossingCost[CellAt(prop.Point)];
                    if (cost>=5 && cost<9) cost+=2;
                }
        }

        int CellAt(Vector2 p) => Mathf.Clamp((int)p.y/Cell,0,Down-1)*Across+Mathf.Clamp((int)p.x/Cell,0,Across-1);

        // Report strength falls by two units per metre at the source. Seed
        // the surrounding centres so motion within a cell moves the frontier.
        void Presence(Vector2 at,float reach,bool friendly)
        {
            if (reach<=0) return;
            int left=Mathf.FloorToInt(at.x/Cell-.5f), bottom=Mathf.FloorToInt(at.y/Cell-.5f);
            for (int y=Mathf.Max(0,bottom);y<=Mathf.Min(Down-1,bottom+1);y++)
            for (int x=Mathf.Max(0,left);x<=Mathf.Min(Across-1,left+1);x++)
            {
                int cell=y*Across+x;
                if (crossingCost[cell]==255) continue;
                var delta=new Vector2((x+.5f)*Cell,(y+.5f)*Cell)-at;
                int strength=BorderLevel+Mathf.RoundToInt(2*(reach-delta.magnitude));
                seeds.Add((cell,friendly ? strength : -strength));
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
            if (!Game.Rules.Towns) return;
            const int reach=Town.Radius+Cell;
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                for (int y=Mathf.Max(0,(int)(town.Center.y-reach)/Cell);y<=Mathf.Min(Down-1,(int)(town.Center.y+reach)/Cell);y++)
                for (int x=Mathf.Max(0,(int)(town.Center.x-reach)/Cell);x<=Mathf.Min(Across-1,(int)(town.Center.x+reach)/Cell);x++)
                {
                    float distance=(new Vector2((x+.5f)*Cell,(y+.5f)*Cell)-town.Center).magnitude;
                    if (distance>reach) continue;
                    int depth=Mathf.FloorToInt(2*(Town.Radius-distance));
                    publicFlags.Add(new ControlFlag(y*Across+x,i,depth));
                }
            }
            publicFlags.Sort((a,b)=>a.Cell==b.Cell ? a.Order.CompareTo(b.Order) : a.Cell.CompareTo(b.Cell));
        }

        // Only a live overlap is contested. Keep the last uncontested field,
        // including its sub-cell edge, but never feed it back into Spread.
        internal static (byte own,byte foe) HoldGround(ref (byte own,byte foe) claim,byte own,byte foe)
        {
            if (own>=BorderLevel && foe>=BorderLevel) return (own,foe);
            if ((own>=BorderLevel && claim.foe>=BorderLevel) || (foe>=BorderLevel && claim.own>=BorderLevel))
                claim=default;
            if (own>claim.own) claim.own=own;
            if (foe>claim.foe) claim.foe=foe;
            // Between two old claims neither bilinear sampling nor a handover may invent a contest.
            const int neutral=BorderLevel-1;
            if (claim.own+claim.foe>2*neutral)
            {
                if (claim.own>claim.foe) claim.foe=(byte)Mathf.Max(0,2*neutral-claim.own);
                else claim.own=(byte)Mathf.Max(0,2*neutral-claim.foe);
            }
            return claim;
        }

        // A flag can force a new survey before the previous frontier has finished moving.
        internal static Color32 NextFront(Color32 old,byte own,byte foe,float blend,bool switched)
        {
            if (switched) return new Color32(own,foe,own,foe);
            if (blend>=1) return new Color32(own,foe,old.r,old.g);
            return new Color32(own,foe,(byte)Mathf.RoundToInt(Mathf.Lerp(old.b,old.r,blend)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(old.a,old.g,blend)));
        }

        bool Current(int tick) => tick>=0 && (uint)(Game.Ticks-tick)<=ReportLife;
        bool Current(Group g) => g.LostAt<0 && OnMap(g) && Current(g.ReportedAt);
        bool Current(Sighting report) => Current(report.At);

        bool RivalNode(Force enemy,int index,bool command)
        {
            var site=enemy.Sites[index];
            if (!site.Node) return false;
            return command ? FieldView.ShowsSite(site,Game.Viewer,false) && !Game.ReportedTaken(enemy,index) :
                play.View.ShowsSite(site) && !play.View.RivalSiteTaken(enemy,index);
        }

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
            // Public claims can change immediately before the player pauses.
            int flags=0;
            if (Game.Rules.Towns)
                for (int i=0;i<Game.Towns.Count;i++)
                {
                    var town=Game.Towns[i];
                    flags=flags*4+(town.Contested ? 3 : Game.Relative(town.Owner)+1);
                }
            bool flagsChanged=control.flags!=flags;
            if (!switched && !flagsChanged && Game.Ticks-control.tick<(play.Paused ? 1 : SurveyTicks)) return;
            control=(Game.Ticks,Game.Viewer,play.Lan.LocalSeat,observer,revealed,flags);

            // Reports keep arriving at headquarters while the player follows a person or turns fog off.
            bool local=observer.HasValue || revealed;
            // Only a new district changes crossing costs. Replace old sources through
            // Survey and forget the departing observer's claims even for identical reports.
            if (reset) commandControl.ClearClaims();
            if (local && switched) localControl.ClearClaims();
            if (local && SurveyGround(commandControl,reset)) commandControl.Apply(switched:reset);

            var active=local ? localControl : commandControl;
            if (!SurveyGround(active,switched || flagsChanged)) return;
            if (reset || flagsChanged)
                for (int i=0;i<publicFlags.Count;i++)
                {
                    var flag=publicFlags[i];
                    var town=Game.Towns[flag.Order];
                    publicFlags[i]=flag.For(town.Owner,town.Contested,Game.Viewer);
                }
            bool changed=active.Apply(fronts,FrontBlend(Game.Ticks),switched,publicFlags,flagsChanged);
            frontStart=switched ? Game.Ticks-SurveyTicks : Game.Ticks;
            if (!changed) return;
            controlTotals.Invalidate();
            territoryDirty=true;
        }

        bool SurveyGround(ControlHistory history,bool force)
        {
            bool local=history==localControl;
            var reports=local ? play.Picture : Game.OwnDesk.Contacts;
            seeds.Clear();
            foreach (var site in Game.Sites)
                if (site.Node && !site.Lost) Presence(site.Position,Skirmish.BaseReach(site),true);
            for (int r=0;r<RivalCount;r++)
            {
                var enemy=RivalAt(r);
                for (int i=0;i<enemy.Sites.Count;i++)
                {
                    if (!RivalNode(enemy,i,command:!local)) continue;
                    var site=enemy.Sites[i];
                    Presence(site.Position,Skirmish.BaseReach(site),false);
                }
            }
            foreach (var g in Units)
                if (Current(g)) Presence(g.Position,Skirmish.PresenceReach,true);
            foreach (var report in reports.Values)
                if (Current(report)) Presence(report.Position,Skirmish.PresenceReach,false);
            if (Game.Rules.Towns)
                for (int i=0;i<Game.Towns.Count;i++)
                {
                    var town=Game.Towns[i];
                    if (town.Owner!=0 && !town.Contested)
                        Presence(town.Center,Town.Radius+Skirmish.PresenceReach,town.Owner==Game.Viewer);
                }
            return history.Survey(crossingCost,ref seeds) || force;
        }

        internal void GroundControl()
        {
            // Record the journey even at close zoom. Upload only for a visible survey.
            RefreshFieldControl();
            if (play.Paused) frontStart=Game.Ticks-SurveyTicks;
            zoomControl=ControlFade(play.Rig.Span,zoomControl,Time.unscaledDeltaTime,Pinned==MapLayer.Control);
            float weight=TerritoryOpacity;
            if (weight!=publishedWeight)
            {
                Shader.SetGlobalFloat(territoryWeight,weight);
                publishedWeight=weight;
            }
            if (weight==0 && !(ExpandedMap && layer==MapLayer.Control)) return;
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
            Paint(chart,Fade(Color.white,ExpandedMap?1:TerritoryOpacity),new Rect(-2*sheetWidth,0,sheetWidth,SheetHeight));
        }

        void ControlMarkers(Rect space)
        {
            if (Game.Rules.Towns) TownMarkers(space,true);
            for (int a=0;a<Game.Armies.Count;a++)
            {
                bool own=a==0;
                var army=own?Game.Own:RivalAt(a-1);
                for (int i=0;i<army.Sites.Count;i++)
                {
                    var site=army.Sites[i];
                    if (own ? !site.Node || site.Lost : !RivalNode(army,i,command:false)) continue;
                    int id=own?i:EnemySiteId(army,i);
                    Marker(MapPoint(site.Position),own?site.Name:RivalSiteName(site,i),null,Glyph(site.Type),
                        OwnerTint(army.Side),own?Action.LocateBase:Action.Enemy,id,space,(own?SiteKey:EnemySiteKey)|id,true);
                }
            }
            foreach (var g in Units)
                if (Current(g))
                {
                    var p=MapPoint(g.Position);
                    Dot(p,9,ink); Dot(p,5,territoryFriendly);
                    if ((mouse-p).sqrMagnitude<64) hint=g.Call;
                }
            foreach (var report in play.Picture.Values)
                if (Current(report))
                {
                    var p=MapPoint(report.Position);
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
                if (blend==last) return totals;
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

        void LayerPanel(Rect r)
        {
            if (layer==MapLayer.Supply) { RoutePanel(r); return; }
            // Only this panel needs area shares. It can open on a cached field while paused.
            var totals=controlTotals.Count(fronts,FrontBlend(play.AirTick));
            bool controlRevealed=control.revealed;
            Text("Map control",r.x+4,r.y+21,24,white,Type.Heavy);
            Text(controlRevealed?"Live enemy positions and friendly reports":"Reported control holds until contested",r.x+4,r.y+47,16,quiet);
            float x=r.x;
            int total=0,rounded=0;
            for (int i=1;i<=4;i++)
            {
                int k=i%4;
                float fraction=(float)totals[k]/fronts.Length;
                float y=r.y+104+(i-1)*34;
                Block(x,r.y+74,r.width*fraction,12,zoneInk[k]);
                x+=r.width*fraction;
                Block(r.x+6,y-6,12,12,zoneInk[k]);
                Text(zones[k],r.x+30,y,18,paper,Type.Heavy);
                total+=totals[k];
                // A contested town alone is less than 1% of this district.
                // Never print zero beside a visible patch of occupied ground.
                int cumulative=Mathf.RoundToInt(1000f*total/fronts.Length);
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
            Text(Join(GridName(point),"  /  ",zones[zone]),r.x+12,top+16,17,zoneInk[zone],Type.Heavy);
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
                    bool bell=BellButton(ref b,i);
                    if (Hitbox(b,Action.TownLabel,TownHint(town),i)) Paint(b,raised);
                    var tint=TownTint(town);
                    TownDiamond(i,new Vector2(r.x+10,b.center.y),10);
                    Text(town.Name,r.x+25,b.center.y,15,paper,Type.Heavy,max:125);
                    if (!bell) Text(TownStatus(town),r.xMax-4,b.center.y,14,tint,Type.Heavy,Align.Right,max:155);
                    TownProgress(town,r.x,b.yMax-2,r.width,2);
                }
            }
            else
            {
                Text("Reading control",r.x+4,y0,18,paper,Type.Heavy);
                Text("Bases and unit reports show presence.",r.x+4,y0+30,15,quiet);
                Text("Amber marks overlap. Clear ground is neutral.",r.x+4,y0+53,15,quiet);
                Text(Phrase("Control uses the last {0} s of reports.",ReportLife/Production.TicksPerSecond),r.x+4,y0+76,15,quiet);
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
