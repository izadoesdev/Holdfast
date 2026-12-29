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
            string name=layer==MapLayer.Control ? (on?"Take it off the ground":"Show it on the ground too") :
                (on?"Take it off the ground":"Show it on the ground too");
            StationButton(new Rect(r.x,r.yMax-37,r.width,36),name,
                Action.PinLayer,on?0:(int)layer,on?white:paper,"Closes the map and draws this over the ground");
        }

        static readonly string[] layers={"Map","Control","Supply"};
        internal void ShowLayer(MapLayer next)
        {
            if (layer==next && ExpandedMap) return;
            layer=next;
            ResetSupply();
            if (next==MapLayer.Supply) OpenSupply();
        }

        // What the large map shows, beside the land: its pictures above, the ways in and out below.
        internal Rect MapBar
        {
            get
            {
                float pictures=0;
                foreach (string name in layers) pictures+=BarWord(name);
                float ways=BarWord("Whole map")+BarWord("Details")+BarWord("Close")+KeySpace(Shortcut(Action.Chart));
                float width=Mathf.Max(pictures,ways)+2*Gap;
                return new Rect(w-Edge-width,Mathf.Max(RailTop,column.Numbers.yMax+Gap),width,2*ControlHeight);
            }
        }
        float BarWord(string word) => Mathf.Ceil(Length(word,Letters.Body,Type.Heavy))+2*Gap;

        // Everything that stands on the open map without belonging to the land. The shade along the edges of
        // the screen lies under it.
        void MapControls()
        {
            if (SupplyOpen) SupplyHead();
            else
            {
                ChartCompass();
                if (Survey && ZoomedDistrict) DistrictLocator(LocatorBounds);
                if (Survey && layer==MapLayer.Control) ControlLegend();
            }
            MapTabs();
        }

        void MapTabs()
        {
            var bar=MapBar;
            Hitbox(bar,Action.Block);
            PanelPlate(bar,smoke);
            var pictures=new Rect(bar.x+Gap,bar.y,bar.width-2*Gap,ControlHeight);
            bool plain=!DistrictDetails && !DistrictRadio;
            float third=pictures.width/layers.Length;
            for (int i=0;i<layers.Length;i++)
                LineTab(new Rect(pictures.x+i*third,pictures.y,third,pictures.height),layers[i],Action.MapLayer,i,plain && (int)layer==i,
                    i==0?"The ground and everyone seen on it":i==1?"Who holds which ground":"Check ammunition and send supply trucks");
            var ways=new Rect(pictures.x,pictures.yMax,pictures.width,ControlHeight);
            Block(ways.x,ways.y,ways.width,Hairline,fieldRule);
            var close=ways;
            close.xMin=ways.xMax-BarWord("Close")-KeySpace(Shortcut(Action.Chart));
            bool over=Hitbox(close,Action.Chart,"Return to the field");
            if (over) Paint(close,Fade(friendlyMark,.1f));
            KeyCaption(close,"Close",Shortcut(Action.Chart),Letters.Body,over?white:paper);
            if (!play.Watching)
            {
                ways.width=BarWord("Details");
                LineTab(ways,"Details",Action.ChartInfo,0,DistrictDetails,"What to win, your bases, radio and the ground you point at");
                ways.x=ways.xMax;
            }
            if (!ZoomedDistrict) return;
            ways.width=BarWord("Whole map");
            LineTab(ways,"Whole map",Action.Overview,0,false,"Show the whole map",Shortcut(Action.Overview));
        }

        void LineTab(Rect r,string name,Action action,int id,bool on,string help=null,string key=null)
        {
            bool hot=Hitbox(r,action,help,id,key);
            if (hot) Paint(r,Fade(friendlyMark,.1f));
            if (on) Block(r.x+Gap,r.yMax-3,r.width-2*Gap,3,friendlyMark);
            Text(name,r.center.x,r.center.y,Letters.Body,on?friendlyMark:hot?white:paper,Type.Heavy,Align.Center,max:r.width-4);
        }

        // Who holds which ground is coloured in the field only while the player pins it.
        internal float TerritoryOpacity => play.Minimal || play.InAir || play.Modal || LowView || ExpandedMap ||
            play.Mode!=Tool.Select || Pinned!=MapLayer.Control ? 0 : 1;
        internal float GroundOpacity => Shader.GetGlobalFloat(territoryWeight);

        const int Square=ControlHistory.Cell, BorderLevel=ControlHistory.BorderLevel, SurveyTicks=ControlHistory.SurveyTicks;
        const int InspectReach=60;
        // Our picture of who holds which ground, one man's view or the open one, and the one on screen.
        ControlHistory commandControl, localControl, surveyed;
        int lastSurvey, lastControlTick;
        float publishedWeight;
        (int tick,int viewer,int seat,int? observer,bool revealed) control;
        static readonly string[] zones={"Unclaimed","Friendly","Enemy","Contested"};
        // The inks of the land itself, so the figures and the map beside them agree.
        static Color32 ZoneInk(int zone) => zone switch { 1 => friendlyMark, 2 => enemyMark, 3 => contested, _ => new(182,174,159,255) };
        static readonly int territoryWeight=Shader.PropertyToID("_TerritoryWeight");

        void ResetControl()
        {
            control=default;
            lastControlTick=0;
            publishedWeight=0;
            Shader.SetGlobalFloat(territoryWeight,0);
            int across=Game.Map.Width/Square, down=Game.Map.Height/Square;
            // A Town Control match keeps every army's picture itself.
            commandControl=Game.Rules.Towns ? null : new ControlHistory(across,down);
            localControl=new ControlHistory(across,down);
            surveyed=Game.CommandGround??commandControl;
            ResetFront();
        }

        bool Current(Group g) => ControlHistory.Current(g,Game.Ticks);
        bool Current(Sighting report) => ControlHistory.Current(report.At,Game.Ticks);

        // What our army knows about a block of a town: who held it when somebody last saw it, and when that was.
        // Everything the map says about a street comes from here.
        (int holder,int seen) KnownBlock(int index,int block)
        {
            var town=play.View.Observe(Game.Towns[index]);
            var last=town.Last(block);
            var (state,seen)=town.Block(block) is { } live ? (live,Game.Ticks) : (last.State,last.At);
            return state==null ? (FrontLine.Nobody,-1) : (state.Contested ? FrontLine.Fought :
                Game.Relative(state.Owner) switch { 1=>FrontLine.We, -1=>FrontLine.They, _=>FrontLine.Nobody },seen);
        }

        internal static byte Zone(float own,float foe) => (byte)((own>=BorderLevel-.5f?1:0) | (foe>=BorderLevel-.5f?2:0));
        internal byte ZoneAt(Vector2 p)
        {
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                int block=town.BlockAt(p);
                if (town.IsGoal(block)) return (byte)KnownBlock(i,block).holder;
            }
            // Between four cells the strengths run evenly, so this agrees with the front on the map.
            int across=Game.Map.Width/Square, down=Game.Map.Height/Square;
            float x=Mathf.Clamp(p.x/Square-.5f,0,across-1), y=Mathf.Clamp(p.y/Square-.5f,0,down-1);
            int cell=(int)y*across+(int)x, dx=(int)x==across-1?0:1, dy=(int)y==down-1?0:across;
            var a=surveyed.At(cell); var b=surveyed.At(cell+dx);
            var c=surveyed.At(cell+dy); var d=surveyed.At(cell+dy+dx);
            float Blend(float l,float r,float t,float s) => Mathf.Lerp(Mathf.Lerp(l,r,x-(int)x),Mathf.Lerp(t,s,x-(int)x),y-(int)y);
            return Zone(Blend(a.own,b.own,c.own,d.own),Blend(a.foe,b.foe,c.foe,d.foe));
        }
        internal bool ContestedAt(Vector2 position) => ZoneAt(position)==FrontLine.Fought;

        void RefreshFieldControl()
        {
            bool revealed=play.View.RevealEnemies;
            int? observer=revealed || play.SelectedPerson<0 ? null : play.First.Reports[play.SelectedPerson].Key;
            bool reset=Game.Ticks<lastControlTick || control.viewer!=Game.Viewer || control.seat!=play.Lan.LocalSeat;
            lastControlTick=Game.Ticks;
            // Another viewer sees his own picture at once, even while paused.
            bool switched=reset || control.revealed!=revealed || control.observer!=observer;
            frontFresh|=switched;
            bool news=NoteBlocks();
            if (!switched && !news && Game.Ticks-control.tick<(play.Paused ? 1 : SurveyTicks)) return;
            control=(Game.Ticks,Game.Viewer,play.Lan.LocalSeat,observer,revealed);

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
            surveyed=local ? localControl : Game.CommandGround??commandControl;
            if (!switched && !news && lastSurvey==surveyed.Revision) return;
            lastSurvey=surveyed.Revision;
            frontDue=true;
        }

        internal void GroundControl()
        {
            // The haze on the ground follows the same front even when its colours are hidden.
            long started=Timings.Now;
            RefreshFieldControl();
            MoveFront();
            Timings.Lap(Timings.Part.Front,started);
            float weight=TerritoryOpacity;
            if (weight==publishedWeight) return;
            Shader.SetGlobalFloat(territoryWeight,weight);
            publishedWeight=weight;
        }

        // The way a unit is on, for whatever shows it. Only the ways asked for since the last picture are followed: the search
        // for one takes a while in a city under fire, and most are never looked at.
        readonly List<Group> ways=new(), lastWays=new();
        internal List<Vector2> Way(Group g)
        {
            if (!ways.Contains(g)) ways.Add(g);
            return g.Course;
        }

        internal void FollowWays()
        {
            foreach (var g in play.Selection) Way(g);
            if (play.Hovered is { } hovered) Way(hovered);
            // A way nobody has followed for a while may lead back.
            foreach (var g in ways) if (!lastWays.Contains(g)) g.ClearCourse();
            Game.UpdateCourses(ways);
            lastWays.Clear();
            lastWays.AddRange(ways);
            ways.Clear();
        }

        void MapTowns(Rect area,float top,float bottom,Action action)
        {
            float pitch=Mathf.Min(48,(bottom-top)/Game.Towns.Count);
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                var row=new Rect(area.x,top+i*pitch,area.width,pitch);
                bool hot=Hitbox(row,action,id:i);
                if (hot) hint=TownHint(town,labeled:true);
                if (hot || hover==(Action.TownLabel,i)) Paint(row,fieldHover);
                TownDiamond(i,new Vector2(row.x+12,row.center.y),Signs.Middle);
                Text(town.Name,row.x+30,row.center.y,Letters.Body,white,Type.Heavy,max:122);
                Text(TownStatus(town,compact:true),row.xMax-4,row.center.y,Letters.Body,TownTint(town),Type.Heavy,Align.Right,max:152);
                TownProgress(town,row.x,row.yMax-2,row.width);
            }
        }

        // The foot of the large map on the right, above its tabs and keys.
        float MapFoot => play.Watching ? h-Edge : TabRow.y-Gap;
        float LegendPitch => Tall(Letters.Body)+9;
        Rect LegendBounds
        {
            get
            {
                float word=0;
                foreach (string name in zones) word=Mathf.Max(word,Length(name,Letters.Body,Type.Heavy));
                float width=2*(word+Length("100%",Letters.Body,Type.Heavy)+22+3*Gap)+Gap, height=2*LegendPitch+ControlHeight+Gap;
                return new Rect(w-Edge-width,MapFoot-height,width,height);
            }
        }
        // Zoomed in, the whole district stands small above the legend and moves the view.
        Rect LocatorBounds
        {
            get
            {
                float foot=layer==MapLayer.Control ? LegendBounds.y-Gap : MapFoot;
                return new Rect(w-Edge-CornerWidth,foot-CornerWidth*.8f,CornerWidth,CornerWidth*.8f);
            }
        }

        // The key to the colours is the balance of the land as well.
        void ControlLegend()
        {
            var box=LegendBounds;
            bool over=Hitbox(box,Action.Block);
            if (over) hint=control.revealed ? "Enemies as they are now, your units as last reported" :
                Game.Rules.Towns ? "Dashed streets are out of your sight" : "Ground stays with an army until another comes";
            PanelPlate(box,smoke);
            int cells=Mathf.Max(1,shares[0]+shares[1]+shares[2]+shares[3]), total=0, given=0;
            float column=(box.width-Gap)*.5f;
            for (int i=0;i<zones.Length;i++)
            {
                int zone=(i+1)%zones.Length;
                float x=box.x+Gap+i%2*column, y=box.y+Gap*.5f+(i/2+.5f)*LegendPitch;
                ZoneSwatch(new Rect(x,y-7,14,14),zone);
                Text(zones[zone],x+22,y,Letters.Body,paper,Type.Heavy);
                total+=shares[zone];
                int percent=Mathf.RoundToInt(100f*total/cells)-given;
                given+=percent;
                Text(percent==0 && shares[zone]>0 ? "<1%" : Phrase("{0}%",percent),x+column-2*Gap,y,Letters.Body,white,Type.Heavy,Align.Right);
            }
            PinButton(new Rect(box.x+Gap,box.y,box.width-2*Gap,box.height-Gap*.5f));
        }

        void ZoneSwatch(Rect r,int zone)
        {
            var ink=ZoneInk(zone);
            Paint(r,Fade(ink,zone==FrontLine.Fought ? .3f : .75f));
            if (zone==FrontLine.Fought)
                for (int k=0;k<2;k++) Stroke(new Vector2(r.x+1,r.yMax-1-k*6),new Vector2(r.xMax-1-k*6,r.y+1),2,ink);
            Border(r,ink,Hairline);
        }

        // What we know of the ground under the pointer.
        void ControlReading()
        {
            if (hint!=null || !chart.Contains(mouse) || hover.action!=Action.Map) return;
            var point=ToMap(play.Pointer);
            string status=zones[ZoneAt(point)], block=null;
            for (int t=0;t<Game.Towns.Count && !Game.Rules.Contest.Pickup;t++)
            {
                var town=Game.Towns[t];
                int i=town.BlockAt(point);
                if (!town.IsGoal(i)) continue;
                if (ZoomedDistrict) { block=BlockCaption(town,i); status=null; }
                else if (play.View.Observe(town).Block(i)==null) status="Unobserved";
                break;
            }
            int own=0,foe=0,latest=-1;
            foreach (var g in Units) if (Current(g) && Near(g.Position)) ++own;
            foreach (var report in play.Picture.Values)
            {
                if (!Current(report) || !Near(report.Position)) continue;
                ++foe;
                latest=Mathf.Max(latest,report.At);
            }
            hint=Join(GridName(point),"  ·  ",Join(status,block));
            if (own+foe==0) return;
            hint=Join(hint,Phrase("  ·  Within {0} m: ",InspectReach),
                Join(own==0 ? null : Phrase("{0} of ours",own),own>0 && foe>0 ? ", " : null,
                    foe==0 ? null : Phrase(foe==1 ? "{0} enemy" : "{0} enemies",foe)));
            if (latest>=0 && !control.revealed) hint=Join(hint,"  ·  ",ReportLabel(latest));

            bool Near(Vector2 p) => (p-point).sqrMagnitude<InspectReach*InspectReach;
        }

        // The towns of the large map and of the field from high up: the letter in its holder's shape on the spot, its name beside it.
        float TownLetter => Cell(Signs.Middle)*.5f;
        Rect TownFrame => OverGround ? SignFrame : ChartInterior;
        bool ChartsTown(int i,out Vector2 p)
        {
            p=Spot(Game.Towns[i].Center);
            return Grow(TownFrame,-TownLetter).Contains(p) && Sees(p);
        }

        void ReserveTowns()
        {
            for (int i=0;i<Game.Towns.Count;i++)
                if (ChartsTown(i,out var p)) reserved.Add(TownSpot(p));
        }
        Rect TownSpot(Vector2 p) => new(p.x-TownLetter-2,p.y-TownLetter-2,2*TownLetter+4,2*TownLetter+4);

        void ChartTown(int i)
        {
            var town=Game.Towns[i];
            if (!ChartsTown(i,out var p)) return;
            bool looked=hover==(Action.TownLabel,i) || hover==(Action.Town,i);
            if (!OverGround && (town.Gate || layer==MapLayer.Control || play.Mode==Tool.OuterStreets || town.Contested || looked ||
                chart.Contains(mouse) && (p-mouse).sqrMagnitude<60*60))
                DrawBlocks(town,true);
            // Whose it is the shape says. Words only where something is under way.
            string status=MarkerStatus(town);
            if (status==OwnerName(town.Owner)) status=null;
            float line=Tall(Letters.Body), high=line*(status==null?1.2f:2.3f);
            float wide=Mathf.Max(Length(town.Name,Letters.Body,Type.Heavy),status==null?0:Length(status,Letters.Body,Type.Heavy))+4;
            float off=TownLetter+7;
            var name=new Rect(p.x+off,p.y-line*.6f,wide,high);
            if (!Free(name))
                foreach (var other in new[]{ new Rect(p.x-off-wide,name.y,wide,high),new Rect(p.x-wide*.5f,p.y+off,wide,high),
                    new Rect(p.x-wide*.5f,p.y-off-high,wide,high) })
                    if (Free(other)) { name=other; break; }
            bool Free(Rect r) => TownFrame.Contains(r.min) && TownFrame.Contains(r.max) && Clear(r);
            var spot=TownSpot(p);
            bool hot=Hitbox(spot,Action.TownLabel,id:i);
            if (Free(name) || looked)
            {
                reserved.Add(name);
                hot|=Hitbox(name,Action.TownLabel,id:i);
                var align=name.xMax<p.x ? Align.Right : name.x>p.x ? Align.Left : Align.Center;
                float x=align==Align.Right ? name.xMax-2 : align==Align.Left ? name.x+2 : name.center.x;
                // Painted land is dark enough for a shade. Sunlit ground needs a plate.
                if (OverGround) Paint(new Rect(name.x-3,name.y,name.width+6,name.height),Fade(ink,.78f));
                else Glow(name.center,wide*.5f+14,high*.5f+10,Fade(ink,.72f));
                Text(town.Name,x,name.y+line*.6f,Letters.Body,hot||looked?friendlyMark:white,Type.Heavy,align);
                if (status!=null) Text(status,x,name.y+line*1.7f,Letters.Body,TownTint(town),Type.Heavy,align);
            }
            TownDiamond(i,p,Signs.Middle);
            InterceptMark(i,p);
            if (hot) hint=TownHint(town,labeled:true);
        }

        // Home says when the next load comes in.
        void HomeLabel(Rect badge)
        {
            var (hold,_)=DeliveryTiming;
            string load=hold ?? Join("+",Number(Game.Own.NextSupplies),Join(" in ",TimeLabel.Seconds(Game.Inbound.Remaining)));
            float first=Length("HQ",Letters.Body,Type.Heavy)+Gap, wide=first+Length(load,Letters.Body,Type.Heavy)+2*Gap, high=Tall(Letters.Body)+8;
            var r=new Rect(badge.xMax+4,badge.center.y-high*.5f,wide,high);
            if (!chart.Contains(r.max) || !Clear(r)) return;
            reserved.Add(r);
            Plate(r,smoke,rim);
            Text("HQ",r.x+Gap,r.center.y,Letters.Body,white,Type.Heavy);
            Text(load,r.x+Gap+first,r.center.y,Letters.Body,hold==null?friendlyMark:white,Type.Heavy);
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
