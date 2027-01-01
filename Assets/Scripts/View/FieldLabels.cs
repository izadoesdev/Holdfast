using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal readonly List<Rect> reserved=new List<Rect>(80);
        // At close zoom a projected hull or open floor can fill the entire field.
        readonly HashSet<int> groundFootprints=new();
        int bodyStart;
        void ReserveFootprint(Rect area)
        {
            groundFootprints.Add(reserved.Count);
            reserved.Add(area);
        }
        readonly List<(Rect rect,string title,string status,(int first,int count) rows,string number,string icon,Color32 tint,Action action,int id,float alpha,HostLine? host)> labels=new(48);
        readonly HashSet<int> labeledHosts=new();
        (Rect box,string text,float forecast) houseTip;
        struct Corners { public Vector2 Near, Left, Right; public float Height; }
        readonly List<(Structure house,Rect floor,Corners corners)> openHouses=new(4);

        // The HUD has already measured this draw's drawer. Point marks need
        // an exposed anchor. Lines still need both untrimmed endpoints.
        Rect FieldArea => new Rect(0,0,w-Side,h);
        internal bool OnField(Vector2 p)
        {
            if (!Grow(FieldArea,-2).Contains(p)) return false;
            foreach (var panel in fieldPanels) if (panel.Contains(p)) return false;
            return true;
        }
        bool Project(Vector3 pos,out Vector2 screen) => Place(pos,out screen) && OnField(screen);

        readonly List<Rect> fieldPanels=new(8);
        // The first entry of each cell of the screen. An entry names a claimed place by its number, so whatever moves only
        // adds the cells it comes into: what counts is always where the place is now.
        const int ReserveCell=80;
        int[] reservedCells=System.Array.Empty<int>();
        int reservedAcross,reservedDown;
        readonly List<(int place,int next)> reservedEntries=new(256);
        int indexedRects,insetStart=-1;

        void ClearReservationIndex()
        {
            indexedRects=0;
            reservedEntries.Clear();
            (reservedAcross,reservedDown)=((int)w/ReserveCell+1,(int)h/ReserveCell+1);
            if (reservedCells.Length<reservedAcross*reservedDown) reservedCells=new int[reservedAcross*reservedDown];
            else System.Array.Clear(reservedCells,0,reservedCells.Length);
        }

        // Beyond the screen everything lies in its outermost cells. However large a place is, it takes no more cells than the
        // screen has, and two that overlap still share one.
        (int left,int top,int right,int bottom) ReservedCells(Rect r)
        {
            static int At(float at,int count) => at>0 ? at<count*ReserveCell ? (int)(at/ReserveCell) : count-1 : 0;
            return (At(r.x,reservedAcross),At(r.y,reservedDown),At(r.xMax,reservedAcross),At(r.yMax,reservedDown));
        }

        void IndexReservation(int place)
        {
            var (left,top,right,bottom)=ReservedCells(reserved[place]);
            for (int y=top;y<=bottom;y++)
            for (int x=left;x<=right;x++)
            {
                ref int head=ref reservedCells[y*reservedAcross+x];
                reservedEntries.Add((place,head));
                head=reservedEntries.Count;
            }
        }

        internal void ClearReservations()
        {
            reserved.Clear();
            groundFootprints.Clear();
            bodyStart=-1;
            openHouses.Clear();
            houseTip=default;
            ClearReservationIndex();
            fixedMarks=0;
            insetStart=-1;
            if (ExpandedMap && helpArea.width>0) reserved.Add(helpArea);
        }

        internal bool Clear(Rect box,bool panelsOnly=false)
        {
            if (panelsOnly || insetStart>=0 || reserved.Count<=24)
            {
                var obstacles=panelsOnly ? fieldPanels : reserved;
                int first=panelsOnly || insetStart<0 ? 0 : insetStart;
                for (int i=first;i<obstacles.Count;i++) if (obstacles[i].Overlaps(box)) return false;
                return true;
            }

            // Markers append during placement. Index only new reservations.
            while (indexedRects<reserved.Count) IndexReservation(indexedRects++);
            var (left,top,right,bottom)=ReservedCells(box);
            for (int y=top;y<=bottom;y++)
            for (int x=left;x<=right;x++)
                for (int head=reservedCells[y*reservedAcross+x];head!=0;head=reservedEntries[head-1].next)
                    if (reserved[reservedEntries[head-1].place].Overlaps(box)) return false;
            return true;
        }

        // Match the destination to the same numbered unit in the roster. A
        // grid square alone is ambiguous when several units share a sector.
        void Destination(Vector2 point,Group g,Rect bounds,bool picked)
        {
            if (ZoomedDistrict && !bounds.Contains(point)) return;
            var tint=g.Pending ? white : picked ? white : friendlyMark;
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
                Text(g.Number,pin.x,pin.y,Letters.Body,white,Type.Heavy,Align.Center);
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

        bool OnMap(Group g) => !play.Watching && !g.Safe && g.Riding==null && g.ReportedAt>=0 && !g.Archived(Game.Ticks);
        internal bool CanMark(Group g) => OnMap(g) && g.Id<play.View.VisibleGroups;

        // A label keeps the place it had last frame while that place is clear
        // and moves only when truly blocked, easing there; it returns home
        // (above its point) once home has been clear for a moment. Labels are
        // keyed by kind and id so the place survives from frame to frame.
        struct Slot { public int Index, Frame, Preferred; public Vector2 Offset, Velocity, Target, Attach; public float Width, Home, Obstructed; public bool Placed, Drawn; }
        readonly Dictionary<int,Slot> slots=new Dictionary<int,Slot>(256);
        readonly List<int> expiredSlots=new(256);
        void TrimSlots()
        {
            if ((labelFrame&31)!=0) return;
            if (enemySeats.Count>128)
            {
                expiredSlots.Clear();
                foreach (var pair in enemySeats)
                    if (plateTime-pair.Value.Seen>1) expiredSlots.Add(pair.Key);
                foreach (int key in expiredSlots) enemySeats.Remove(key);
            }
            if (slots.Count<256) return;
            expiredSlots.Clear();
            foreach (var pair in slots)
                if (pair.Value.Frame<labelFrame-1) expiredSlots.Add(pair.Key);
            foreach (int key in expiredSlots) slots.Remove(key);
        }
        const int ChartKey=2<<16, SiteKey=3<<16, EnemySiteKey=5<<16, ConvoyKey=6<<16,
            RallyKey=7<<16, PostKey=9<<16, StructureKey=8<<16, JobKey=int.MinValue;

        Rect Candidate(int attempt,Vector2 point,float length,float height,float rise,Rect bounds)
        {
            int row=attempt/4;
            int sign=attempt%2==0 ? 1 : -1;
            int side=attempt%4<2 ? 1 : -1;
            float cx=point.x + (attempt==0?0:side*(length*.5f+12+(row/5)*length));
            // Negative rise hangs a plate below an exposed building corner.
            float cy=attempt==0 ? point.y-rise-(rise<0 ? -height : height)*.5f :
                point.y+sign*(21+height*.5f+(row%5)*(height+5));
            return new Rect(Mathf.Clamp(cx-length/2,bounds.x,bounds.xMax-length),
                Mathf.Clamp(cy-height/2,bounds.y,bounds.yMax-height),length,height);
        }

        const float BadgeWidth=26, LabelHitAlpha=.5f, ReportTextWidth=200;
        const float ReportPadding=14;
        // The wrap cache, baselines and hit areas must all use the displayed type size.
        float ReportStep => Mathf.Max(16,Tall(Letters.Small)+Hairline);
        float TitleCenter => 4+ReportStep*.5f;
        float TitleLeft => Cell(Signs.Small)+9;

        // Break between facts, never inside a count. Cache only reports that wrap.
        readonly List<(int start,int length)> reportBreaks=new(64);
        readonly Dictionary<string,((int first,int count) rows,float width)> reportRows=new();
        ((int first,int count) rows,float width) ReportRows(string text)
        {
            if (reportRows.TryGetValue(text,out var layout)) return layout;
            System.ReadOnlySpan<char> source=text;
            int first=reportBreaks.Count;
            int start=0,split=-1;
            for (int i=1;i<=text.Length;i++)
            {
                if (i<text.Length && !(text[i] is '/' or '·' && text[i-1]==' ')) continue;
                if (split>start && SpanLength(source.Slice(start,i-start),Letters.Small)>ReportTextWidth)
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
                width=Mathf.Max(width,SpanLength(source.Slice(row.start,row.length),Letters.Small));
            }
            layout=((first,reportBreaks.Count-first),width);
            reportRows.Add(text,layout);
            return layout;
        }

        bool Marker(Vector2 point,string title,string status,string icon,Color32 tint,Action action,int id,
                    Rect bounds,int key,bool onChart=false,float rise=16,float alpha=1,HostLine? host=null,
                    Assignment line=null,Corners? corners=null)
        {
            if (alpha<=.01f || onChart && ZoomedDistrict && !chart.Contains(point)) return false;
            string number=action==Action.Unit || (action==Action.Group && onChart) ? Game.OwnGroups[id].Number : null;
            bool tall=status!=null;
            float offset=number!=null?22:0;
            // Wide enough for the longer line, so text keeps its size.
            float minimum=tall?84:72;
            const Letters size=Letters.Small;
            (int first,int count) rows=default;
            float report=tall ? Length(status,size) : 0;
            // Keep near fits on one line, including the compact "No report" badge.
            if (report>ReportTextWidth) (rows,report)=ReportRows(status);
            // Keep quiet units and sites identifiable without a repeated nameplate.
            bool badge=!onChart && !tall && FieldLayer==MapLayer.Field &&
                (action==Action.Unit && !CounterPicked(id) ||
                 action is Action.Base or Action.Care or Action.Outpost or Action.Depot);
            // A town's letter stands beside both lines on the map, and an icon only beside the name.
            bool mapTown=onChart && action==Action.TownLabel;
            float inset=mapTown ? 33 : 16;
            float length=badge ? BadgeWidth : Mathf.Max(minimum,Mathf.Max(Length(title,size)+TitleLeft+8,report+inset)+offset);
            float height=badge ? 24 : 2*TitleCenter;
            if (tall) height+=Mathf.Max(1,rows.count)*ReportStep-1;
            if (!onChart && action==Action.TownLabel && MissedAt(id) is { } missed)
            {
                length=Mathf.Max(length,MissedWidth(missed));
                height+=missed.Lines.Count*MissedStep;
            }
            // The forecast is part of the report even with control hints turned off.
            float forecast=0;
            if (!onChart && play.House==null && plannedAttack?.House is { } stormHouse && stormNote!=null &&
                (action==Action.Structure && id==stormHouse.Id || host?.Id==stormHouse.Id))
            {
                length=Mathf.Max(length,Mathf.Max(ReportTextWidth,12*Tall(size))+16);
                forecast=WrappedCopy(stormNote,length-16,size:size,pitch:ReportStep);
                height+=forecast;
            }
            // Resolve the house and its action together, before other signs take the space below it.
            string instruction=null;
            float reportWidth=length;
            if (FieldHelp && !play.Watching && !onChart && alpha>=LabelHitAlpha && play.Mode==Tool.Select && play.Prefs.Hints.Enabled &&
                play.Message==null && play.House==null && !play.Aiming && !play.Dragging &&
                play.HoveredStructure is { } house && (action==Action.Structure && id==house.Id || host?.Id==house.Id) &&
                (play.Hovered==null || play.Hovered.Garrison==house.Id))
            {
                instruction=StructureHint(house);
                length=Mathf.Max(length,Mathf.Ceil(Length(instruction,size))+16);
                height+=ReportStep;
            }
            slots.TryGetValue(key,out var slot);
            bool fresh=slot.Frame<labelFrame-1 || !slot.Placed;
            if (corners is { } wall)
            {
                rise=-16;
                if (CornerLabel(wall,bounds,length,height,out point,out var plate))
                {
                    Debug.Assert(!CoversCutaway(plate) && (Nearest(plate,point)-point).sqrMagnitude<=17*17,
                        "House label must sit just outside its corner");
                    slot=new Slot { Frame=labelFrame };
                    reserved.Add(Grow(plate,3));
                    QueueLabel(plate);
                    return true;
                }
            }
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
            // A changing capture clock must not pull the name across the street.
            // The first four slots touch the crossing. Give the space back if a unit needs it.
            bool adjacentTown=mapTown && slot.Index<4;
            if (adjacentTown && !fresh && slot.Width>length &&
                Clear(Candidate(slot.Index,point,slot.Width,height,rise,bounds))) length=slot.Width;
            var current=Candidate(slot.Index,point,length,height,rise,bounds);
            // A label that was over the roof must clear the cutaway on the first frame.
            if (!onChart && (CoversCutaway(current) || rise<0 && slot.Target.y<=0))
            {
                fresh=true;
                slot.Index=0;
                current=Candidate(0,point,length,height,rise,bounds);
            }
            // Keep moving labels in place behind panels. A visible flag needs
            // a clickable name even when a radio report covers its old slot.
            bool covered=!fresh && !onChart && !Clear(current,panelsOnly:true);
            if (covered && action!=Action.TownLabel && instruction==null)
            {
                slot.Frame=labelFrame;
                slot.Drawn=false;
                slots[key]=slot;
                return false;
            }
            fresh|=covered;
            bool again=!fresh && slot.Frame==labelFrame;
            bool fieldTown=action==Action.TownLabel && !onChart;
            bool building=!onChart && (action==Action.Structure || host!=null);
            bool flexible=!fieldTown && !building && instruction==null;
            bool clear=!fresh && Clear(Grow(current,flexible?-6:1));
            if (clear || fresh) slot.Obstructed=0;
            else if (!again) slot.Obstructed+=frameDt;
            if (again || (!fresh && (clear || flexible && slot.Obstructed<.15f && Clear(Grow(current,-10))))) chosen=slot.Index;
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
            // Give up the extra action hint before the house report.
            while (chosen<0)
            {
                for(int attempt=0;attempt<52;attempt++)
                {
                    var candidate=attempt==slot.Index ? current : Candidate(attempt,point,length,height,rise,bounds);
                    if (Clear(Grow(candidate,1))) { chosen=attempt; break; }
                }
                if (chosen>=0 || instruction==null) break;
                instruction=null;
                length=reportWidth;
                height-=ReportStep;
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
            if (chosen>0 && !adjacentTown && !again && !fresh && chosen==slot.Index && clear)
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
            if (adjacentTown && clear) Debug.Assert(chosen==slot.Index);
            if (chosen==0) slot.Home=0;
            var r=chosen==slot.Index ? current : Candidate(chosen,point,length,height,rise,bounds);
            var destination=Grow(r,3);
            var target=r.center-point;
            if (fresh || rise<0) { slot.Offset=target; slot.Velocity=Vector2.zero; }
            else
            {
                // In the same place the label follows its place exactly (a new
                // size, the lift above heads, the screen edge); only a change of
                // place glides.
                if (chosen==slot.Index) slot.Offset+=target-slot.Target;
                if (frameDt>0) slot.Offset=Vector2.SmoothDamp(slot.Offset,target,ref slot.Velocity,Glide,GlideSpeed,frameDt);
            }
            if ((slot.Offset-target).sqrMagnitude<.0025f && slot.Velocity.sqrMagnitude<.01f) { slot.Offset=target; slot.Velocity=Vector2.zero; }
            slot.Width=length;
            slot.Index=chosen;
            slot.Placed=true;
            slot.Target=target;
            slot.Frame=labelFrame;
            var c=point+slot.Offset;
            r=new Rect(c.x-length*.5f,c.y-height*.5f,length,height);
            // A glide between free slots must not run the text through a town letter or a moving unit.
            if (fieldTown && r.Overlaps(TownPin(point)) || building && slot.Offset!=target && !Clear(r))
            {
                r.center=point+target;
                slot.Offset=target;
                slot.Velocity=Vector2.zero;
            }
            reserved.Add(destination);
            if (action!=Action.Unit) r=Snap(r);
            // The destination can be clear while the gliding rectangle is
            // still behind a newly opened panel. Don't draw or register it.
            if (onChart ? helpArea.Overlaps(r) || TrainingVisible && TrainingBounds.Overlaps(r) ||
                ZoomedDistrict && (!chart.Contains(r.min) || !chart.Contains(r.max)) : !Clear(r,panelsOnly:true) || CoversCutaway(r))
            {
                slot.Drawn=false;
                slots[key]=slot;
                opacity=1;
                return false;
            }
            // A tooltip also has to clear the visible label while it glides to its reserved slot.
            if (slot.Offset!=target) reserved.Add(r);
            QueueLabel(r);
            return true;

            void QueueLabel(Rect box)
            {
                slot.Drawn=true;
                slot.Attach=Nearest(box,point);
                slots[key]=slot;
                var end=new Vector2(Mathf.Clamp(point.x,box.x+6,box.xMax-6),slot.Attach.y);
                Stroke(point,end,2.8f,shadow);
                Stroke(point,end,1.1f,tint);
                Dot(point,7,ink);
                Dot(point,4,tint);
                opacity=1;
                if (instruction!=null || forecast>0) houseTip=(box,instruction,forecast);
                labels.Add((box,title,status,rows,number,icon,tint,action,id,alpha,host));
            }
        }

        void PaintLabels()
        {
            // All connector lines go down first so none can cross a unit name.
            Frame.Each(this,labels.Count,static (h,i) =>
            {
                var label=h.labels[i];
                h.PaintLabel(label.rect,label.title,label.status,label.rows,label.number,
                    label.icon,label.tint,label.action,label.id,label.alpha,label.host);
            },static (h,i) => (h.labels[i].title,h.labels[i].rect.position));
            opacity=1;
            if (houseTip.forecast>0)
            {
                var box=houseTip.box;
                float bottom=box.yMax-2-(houseTip.text==null?0:ReportStep);
                float used=WrappedCopy(stormNote,box.width-16,box.x+8,bottom-houseTip.forecast,paper,Letters.Small,ReportStep);
                Debug.Assert(used<=houseTip.forecast,"Forecast overlaps the house action");
            }
            if (houseTip.text!=null)
            {
                var box=houseTip.box;
                Debug.Assert(box.height>=2*TitleCenter+ReportStep && Length(houseTip.text,Letters.Small)<=box.width-15,
                    "House action needs a separate line inside the plate");
                Text(houseTip.text,box.x+8,box.yMax-2-ReportStep*.5f,Letters.Small,paper);
            }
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

        const string EmptyPost="Empty · Send crew";
        readonly List<(Structure house,FieldEquipment post)> crewTargets=new();

        internal (Structure house,FieldEquipment post)? CrewTarget(int id)
        {
            if ((uint)id>=crewTargets.Count) return null;
            var (house,post)=crewTargets[id];
            if (house!=null ? house.BuiltBy==Game.Viewer && Game.Unmanned(house) :
                post.Side==Game.Viewer && Game.Deployed.All.Contains(post) && Game.Unmanned(post)) return (house,post);
            return null;
        }

        void CrewButton(Rect rect,Structure house,FieldEquipment post=null)
        {
            int id=crewTargets.Count;
            crewTargets.Add((house,post));
            if (!Hitbox(rect,Action.SendCrew,null,id)) return;
            var squad=house!=null ? Game.CrewFor(house,Game.Viewer) : Game.CrewFor(post,Game.Viewer);
            hint=squad==null ? "No squad is free" : Join("Click to send ",squad.Call);
        }

        static string BaseHint(int id) => id==0 ? " · Click to open HQ and its convoy" :
            " · Click to open this base or order a supply truck";
        string SiteAction(Site site) => play.Watching || Game.Relative(site.Side)==1 ? "Go to base" : Game.Protected(site) ? "HQ can't be taken in this mode" :
            "Right-click with armed units to capture.";

        void PaintLabel(Rect r,string title,string status,(int first,int count) rows,string number,string icon,Color32 tint,Action action,int id,float alpha,HostLine? host)
        {
            opacity=alpha;
            // When both orders are available the name targets the site and
            // the report underneath targets the building.
            var target=r;
            bool over=false;
            if (host is { Empty:true } empty && alpha>=LabelHitAlpha)
            {
                target.height=empty.Post==null ? TitleCenter+ReportStep*.5f : 0;
                CrewButton(new Rect(r.x,target.yMax,r.width,empty.Post==null ? ReportStep+3 : r.height),empty.Post==null ? Game.Structures[empty.Id] : null,empty.Post);
            }
            if (host is HostLine line && action==Action.Enemy)
            {
                target.height=TitleCenter+ReportStep*.5f;
                over=LabelHit(new Rect(r.x,target.yMax,r.width,r.height-target.height),Action.Structure,line.Id);
                if (over) hint=StructureHint(Game.Structures[line.Id]);
            }
            // The name of a house with our men in it opens its floors. The report under it stands for the men.
            bool opens=false;
            if (action==Action.Structure && status!=null && alpha>=LabelHitAlpha && !play.Watching && Known(Game.Structures[id]) is var known && known.held>0 && FriendlyHouse(known))
            {
                var name=new Rect(r.x,r.y,r.width,TitleCenter+ReportStep*.5f);
                opens=LabelHit(name,Action.HousePlan,id);
                target.yMin=name.yMax;
                if (opens) hint="Click to look at the floors";
            }
            var missed=action==Action.TownLabel && !ExpandedMap ? MissedAt(id) : null;
            if (missed!=null) target.height-=missed.Lines.Count*MissedStep;
            over|=LabelHit(target,action,id);
            if (over && action==Action.Base) hint=Join(StockReport(Game.Sites[id]),BaseHint(id));
            else if (over && action==Action.Depot) hint=Join(StockReport(Game.Sites[id])," · Inspect depot");
            else if (over && action==Action.Outpost)
            {
                var post=Game.Sites[id];
                hint=Join(title," · ",StockReport(post),RunnerStatus(post) is string info ?
                    Join(" · ",info) : post.Courier==null ? " · Click to hire a runner or request teams" : " · Runner ready");
            }
            else if (over && action==Action.Enemy && target.Contains(mouse)) hint=SiteAction(EnemySite(id));
            else if (over && action is Action.WorkSite or Action.PlanWatch)
                hint=WorkHint(Game.Own.WorkByTicket(id)) ?? (action==Action.PlanWatch ?
                    "Choose which teams this outpost gets" : "Click to see the work, find the crew or cancel");
            else if (over && action==Action.Care)
                hint=Game.Sites[id].Plan.Medical ? CareInfo(Game.Sites[id]) : Game.Sites[id].Plan.Description;
            else if (over && action==Action.SupplySite) hint=StockReport(Game.Sites[id]);
            else if (over && action==Action.SupplyUnit) hint=UnitStores(Game.OwnGroups[id]);
            else if (over && action==Action.Unit && FieldLayer==MapLayer.Supply && Game.OwnGroups[id].ReportedSupply.capacity>0)
                hint=UnitStores(Game.OwnGroups[id]);
            else if (over && action==Action.Unit) hint=Join(OrderInfo(Game.OwnGroups[id])," · Double-click: all of this kind on screen",ReachHint);
            else if (over && action==Action.Group) hint=Join(OrderInfo(Game.OwnGroups[id])," · Click twice to go there");
            else if (over && action==Action.Structure) hint=StructureHint(Game.Structures[id]);
            else if (over && action==Action.TownLabel) hint=TownHint(Game.Towns[id],labeled:true);
            void PaintIcon(Vector2 at)
            {
                Sign(action==Action.Group ? Game.OwnGroups[id].Stats.Sign : icon,at,Signs.Small,tint);
                // When a unit occupies the pin, the town letter and its mark move to the label.
                if (action==Action.TownLabel && title!=Game.Towns[id].Name) InterceptMark(id,at,label:true);
            }
            if (r.width==BadgeWidth)
            {
                if (over) hint=hint==null ? title : Join(title," · ",hint);
                Plate(r,over?smokeHot:smoke,rim);
                PaintIcon(r.center);
                return;
            }
            Plate(r,over?smokeHot:smoke,rim);
            if (opens) Paint(new Rect(r.x+1,r.y+1,r.width-2,TitleCenter+ReportStep*.5f-1),fieldHover);
            if (missed!=null) PaintMissed(r,missed);
            const Letters size=Letters.Small;
            float offset=number==null?0:22, beside=0;
            if (ExpandedMap && action==Action.TownLabel)
            {
                TownDiamond(id,new Vector2(r.x+12,r.center.y),Signs.Middle);
                TownProgress(Game.Towns[id],r.x,r.yMax-2,r.width);
                beside=17;
            }
            else PaintIcon(new Vector2(r.x+5+Cell(Signs.Small)*.5f+offset,r.y+TitleCenter));
            if (number!=null) Text(number,r.x+14,r.center.y,size,tint,align:Align.Center);
            Text(title,r.x+TitleLeft+offset,r.y+TitleCenter,size,white,max:r.width-TitleLeft-4-offset);
            if (status==null) return;
            int count=Mathf.Max(1,rows.count);
            Debug.Assert(rows.first+rows.count<=reportBreaks.Count);
            for (int i=0;i<count;i++)
            {
                System.ReadOnlySpan<char> row=status;
                if (rows.count>0)
                {
                    var part=reportBreaks[rows.first+i];
                    row=row.Slice(part.start,part.length);
                }
                Debug.Assert(SpanLength(row,size)<=r.width-ReportPadding-offset-beside,"Report spills out of its plate");
                TextSpan(row,r.x+8+offset+beside,r.y+TitleCenter+1+(i+1)*ReportStep,size,host?.Tint??tint,Type.Book,Align.Left,0,float.PositiveInfinity);
            }
        }

        int labelFrame;

        void MemberHint(Group group,int index)
        {
            ref readonly var person=ref group.Reports[index];
            hint=Join(group.Call," · ",person.Name,person.Condition==Condition.Unable?" · Needs aid":" · Separated");
        }

        readonly Rect[] bearings=new Rect[12+1]; // separated men and the nearest objective
        int bearingCount;

        float messageOffset;
        (int frame,Vector2 at,Vector2 edge) objectivePin;
        bool PinVisible => objectivePin.frame>0 && objectivePin.frame>=labelFrame-1;

        // If a call opens under the badge, slide it in from the left as the badge clears it.
        void PlaceMessages()
        {
            var messages=alertRail.width>0 ? alertRail : ticker;
            if (messages.width<=0 || !PinVisible)
            {
                messageOffset=0;
                return;
            }
            if (ticker.width>0) messages.yMax=ticker.yMax;
            float step=GlideSpeed*frameDt;
            messageOffset=Mathf.MoveTowards(messageOffset,0,step);
            var area=Grow(messages,ControlHeight+Gap/2);
            if (area.Contains(objectivePin.at) && !Mathf.Approximately(objectivePin.at.y,area.yMax))
            {
                var ray=(objectivePin.at-new Vector2(w*.5f,h*.5f)).normalized;
                messageOffset=Mathf.Max(messageOffset,area.xMax-objectivePin.at.x-step*Mathf.Abs(ray.x));
            }
            if (ticker.width>0) ticker.x-=messageOffset;
            if (alertRail.width>0) alertRail.x-=messageOffset;
        }

        static float BeforePanel(Rect panel,Vector2 centre,Vector2 dir,float pad,float distance)
        {
            var start=centre-panel.min;
            float enter=0,exit=distance;
            return ClipAxis(start.x,dir.x,panel.width,ref enter,ref exit,pad) &&
                   ClipAxis(start.y,dir.y,panel.height,ref enter,ref exit,pad) && enter>0 ? enter : distance;
        }

        // Keep the unobstructed bearing separate so only radio clearance glides.
        bool EdgeBearing(Vector2 target,out Vector2 at,out Vector2 dir,bool objective=false)
        {
            var centre=new Vector2(w*.5f,h*.5f);
            at=default;
            dir=(target-centre).normalized;
            if (dir==Vector2.zero || bearingCount>=bearings.Length) return false;
            float radius=objective ? ControlHeight : 14;
            float pad=radius+Gap/2;
            float across=dir.x>0 ? FieldArea.xMax-centre.x : centre.x;
            float vertical=centre.y;
            if (objective && dir.y<0) vertical-=TrafficTop;
            float distance=Mathf.Min((across-pad)/Mathf.Max(.001f,Mathf.Abs(dir.x)),
                                     (vertical-pad)/Mathf.Max(.001f,Mathf.Abs(dir.y)));
            if (distance<=0) return false;
            float radio=distance;
            foreach (var panel in fieldPanels)
            {
                if (objective && (panel==ticker || panel==alertRail))
                    radio=BeforePanel(panel,centre,dir,pad,radio);
                else distance=BeforePanel(panel,centre,dir,pad,distance);
            }
            var edge=centre+dir*distance;
            at=radio<distance ? centre+dir*radio : edge;
            if (objective)
            {
                // Ease around a call, but never carry a pin across a camera cut.
                if (PinVisible && (objectivePin.edge-edge).sqrMagnitude<radius*radius &&
                    (radio<distance || objectivePin.at!=objectivePin.edge))
                {
                    var next=Vector2.MoveTowards(objectivePin.at,at,GlideSpeed*frameDt);
                    if (Clear(Grow(new Rect(next,Vector2.zero),radius),panelsOnly:true)) at=next;
                }
                dir=(target-at).normalized;
            }
            var box=new Rect(at.x-radius,at.y-radius,2*radius,2*radius);
            for (int i=0;i<bearingCount;i++)
            {
                float gap=radius+bearings[i].width*.5f;
                if ((bearings[i].center-at).sqrMagnitude<gap*gap) return false;
            }
            if (!Clear(box,panelsOnly:true)) return false;
            if (objective) objectivePin=(labelFrame,at,edge);
            bearings[bearingCount++]=box;
            reserved.Add(box);
            return true;
        }

        void Bearing(Vector2 target,Group group,int index)
        {
            if (!EdgeBearing(target,out var at,out var dir)) return;
            Dot(at,24,ink);
            var tip=at+dir*6;
            var wing=Vector2.Perpendicular(dir)*6;
            Stroke(at-dir*3+wing,tip,3,white);
            Stroke(at-dir*3-wing,tip,3,white);
            if ((at-mouse).sqrMagnitude<144) MemberHint(group,index);
        }

        readonly List<(Vector3 at,float alpha,int side)> contacts=new(64);

        // The near bank hides the floor under a man in a trench. His mark goes round what shows of him, level with the ground.
        Vector3 MarkPoint(Vector3 foot)
        {
            var at=foot.Ground();
            if (Game.Map.CutWeight(at)>0) foot.y=Mathf.Max(foot.y,Game.Map.Natural(at));
            return foot;
        }

        // Allies share roll calls, not orders. Never give their ids to our selection or roster.
        void AllySigns(bool map)
        {
            if (Game.OwnDesk.Ally is not { } ally) return;
            foreach (var g in ally.Units)
            {
                if (!OnMap(g) || g.LostAt>=0) continue;
                if (map && !ExpandedMap)
                {
                    CornerFriend(g);
                    continue;
                }
                Vector2 at;
                if (map) at=MapPoint(g.Position);
                else
                {
                    if (!Project(g.Position.World(Game.Map.Elevation(g.Position)+2),out at)) continue;
                    at.y-=SignSize.y*(1-signDepth);
                }
                var box=CounterBody(at);
                if (SeenFromAbove) box=FitMapGrid(at,box.width,box.height,SignFrame,box.width*1.5f);
                var bounds=map ? chart : LabelArea;
                if (!bounds.Contains(box.min) || !bounds.Contains(box.max) || !Clear(box)) continue;
                reserved.Add(box);
                Badge(box,g.Stats.Sign,SignCount(g,1),friendlyMark,rim,box.Contains(mouse));
                if (box.Contains(mouse)) hint=Join("Ally · ",Game.Rules.ArmyName(g.Side)," · ",g.Call);
            }
        }

        // Where a friend points, and the squads a friend has just ordered, with who did it.
        void FriendSigns(bool map)
        {
            if (!play.Lan.Active) return;
            float now=FilmTime.Now;
            for (int seat=0;seat<play.Points.Length;seat++)
                if (now<play.Points[seat].until) FriendSign(map,play.Points[seat].at,seat,30);
            foreach (var (unit,seat,until) in play.FriendOrders)
                if (now<until && OnMap(unit) && unit.LostAt<0) FriendSign(map,unit.Position,seat,44,FieldGame.UnitRise(unit));
        }

        void FriendSign(bool map,Vector2 place,int seat,float size,float rise=0)
        {
            Vector2 at;
            if (map)
            {
                at=MapPoint(place);
                if (!chart.Contains(at)) return;
                if (!ExpandedMap) size*=.5f;
            }
            else if (!Project(place.World(Game.Map.Elevation(place)+rise+.2f),out at)) return;
            Dot(at,size,mateMark,ring:true);
            Dot(at,size*.2f,mateMark);
            // The small map has no room for a name, and nobody needs their own.
            if ((!map || ExpandedMap) && seat!=play.Lan.LocalSeat && play.Lan.Seats[seat].Name is { } name)
                Tag(name,new Vector2(at.x,at.y-size*.5f-8),mateMark,Letters.Small);
        }

        void ContactIcons()
        {
            if (signDepth<1) play.View.ShownContacts(contacts,play.OpenRoofs);
            else contacts.Clear();
            foreach (var (foot,shown,side) in contacts)
            {
                if (!Project(MarkPoint(foot),out var at)) continue;
                // From above the sign over them takes over from the marks at their feet.
                float alpha=shown*(1-signDepth);
                float metres=h/play.Rig.SpanAt(foot);
                float half=Mathf.Max(6,metres*.72f);
                if (!fromAbove) reserved.Add(new Rect(at.x-half,at.y-2*metres-3,2*half,2*metres+8));
                if (Game.Relative(side)>0)
                {
                    Dot(at,Cell(Signs.Small),Fade(friendlyMark,alpha),true,Mathf.Abs(play.Rig.Lens.transform.forward.y));
                    continue;
                }
                var tint=OwnerTint(side);
                Marked("theirfoot",at,Fade(tint,alpha));
            }
            // The tail of EnemyPoses can contain a fading last sighting or a remembered wreck.
            var poses=play.View.EnemyPoses;
            for (int i=0;i<play.View.InSight.Count;i++)
            {
                var enemy=poses[i];
                if (!enemy.LauncherWarning || enemy.SeenAt!=Game.Ticks ||
                    !play.View.TargetBounds(enemy.Key,out var body,out var box) ||
                    !Project(body.TransformPoint(box.center+Vector3.up*box.extents.y),out var head)) continue;
                var at=head+Vector2.down*18;
                reserved.Add(new Rect(at.x-16,at.y-16,32,32));
                Sign("antitank",at,Signs.Large,ink);
                Sign("antitank",at,Signs.Large,white);
                Stroke(at+new Vector2(-6,10),at+Vector2.up*15,3,white);
                Stroke(at+new Vector2(6,10),at+Vector2.up*15,3,white);
            }
        }

        internal bool BehindHouse(Vector3 foot,Vector3 eye,int building=-1,int post=-1)
        {
            var a=foot.Ground();
            var b=eye.Ground();
            float rise=eye.y-foot.y;
            if (rise<=0) return false;
            foreach (var house in Game.Map.ShotCandidates(a,b))
            {
                if (!ShowChartBuilding(house) || play.OpenRoofs.Contains(house.Id) ||
                    house.Id==building && house.IsRoof(post)) continue;
                // Beyond the ridge height this ray cannot meet the building.
                var top=house.SightMap==Game.Map ? Vector2.Lerp(a,b,(house.Foundation+house.Height-foot.y)/rise) : b;
                var near=Battlefield.NearestOnLine(house.Center,a,top);
                if ((house.Center-near).sqrMagnitude>ShotPath.PoseRadiusSquared(house)) continue;
                if (ShotPath.Crosses(Game.Map,house,eye,foot)) return true;
            }
            return false;
        }

        void FieldMembers(Rect bounds,float bodyHalfWidth)
        {
            var lens=play.Rig.Lens.transform;
            var forward=lens.forward;
            var camera=lens.position;
            float aspect=Mathf.Abs(forward.y);
            float near=1-signDepth;
            if (near<=0) return;
            foreach (var mark in memberMarks)
            {
                var g=mark.group;
                ref readonly var person=ref g.Reports[mark.index];
                if ((uint)person.Building<Buildings.Count && play.OpenRoofs.Contains(person.Building))
                {
                    var house=Buildings[person.Building];
                    if (house.HasPort(person.Post) && house.Level(person.Post)!=play.View.InspectedLevel(house)) continue;
                }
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
                if ((!mark.apart || mark.picked) && Place(MarkPoint(mark.point),out var basePoint))
                {
                    float size=Mathf.Clamp(FieldView.Radius(g)*h/play.Rig.SpanAt(mark.point),Mathf.Lerp(18,9,wideness),32);
                    var tint=focus?friendlyMark:white;
                    // Each orthographic ray starts on the camera plane, not at the lens centre.
                    var eye=play.Rig.Lens.orthographic ? mark.point+forward*Vector3.Dot(camera-mark.point,forward) : camera;
                    if (BehindHouse(mark.point,eye,person.Building,person.Post)) Dot(basePoint,size,Fade(tint,.4f*near),true,aspect);
                    else
                    {
                        Dot(basePoint+Vector2.up/Scale,size,Fade(ink,near),true,aspect);
                        Dot(basePoint,size,Fade(tint,near),true,aspect);
                    }
                }
                if (mark.apart && (at-mouse).sqrMagnitude<81) MemberHint(g,mark.index);
                // A label that clears the dot can still hide the soldier below it.
                if (mark.picked && bodyHalfWidth>0 && Place(mark.point,out var foot))
                    area=Rect.MinMaxRect(at.x-bodyHalfWidth,area.yMin,at.x+bodyHalfWidth,Mathf.Max(area.yMax,foot.y));
                if (!fromAbove) reserved.Add(area);
            }
        }

        struct HostLine
        {
            public int Id;
            public string Status;
            public Color32 Tint;
            public bool Empty;
            // A lookout has no building of its own.
            public FieldEquipment Post;
        }

        // An own post with nobody in it says so at every height, and who is coming from the moment he is sent.
        string AwaitedCrew(Structure b) => b.BuiltBy!=Game.Viewer || !Game.Unmanned(b) ? null :
            Game.CrewComing(b) is { } team ? Join(team.Call," on the way") : OfferCrew(b) ? EmptyPost : null;
        bool OfferCrew(Structure b) => !play.Watching && play.Mode==Tool.Select && b.BuiltBy==Game.Viewer &&
            Game.Unmanned(b) && Game.CrewComing(b)==null;

        bool OwnService(Site site) => site!=null && site.Side==Game.Viewer && !site.Lost;

        // A hidden conversion leaves the district roof visible, but an outpost is itself the site.
        bool ShowChartBuilding(Structure b) => b.Holdable &&
            (b.BuiltBy==0 || b.Service==null || play.View.ShowsSite(b.Service));

        bool StructureLabel(Structure b,out Vector2 top,out HostLine line,Vector2? edge=null)
        {
            line=default;
            top=default;
            line.Empty=OfferCrew(b);
            var crew=AwaitedCrew(b) ?? (b.BuiltBy==Game.Viewer ? Game.CrewStatus(b) : null);
            if (crew==null && b.Fortification==0 && !b.Damaged && (!Occupied(b) || Signed(b)) &&
                play.HoveredStructure!=b && !play.OpenRoofs.Contains(b.Id)) return false;
            if (edge.HasValue) top=edge.Value;
            else if (!Roof(b,out top)) return false;
            var known=Known(b);
            line.Id=b.Id;
            line.Status=crew ?? StructureStatus(b,known);
            line.Tint=crew!=null || known.entry.Active ? white : BuildingTint(b,known.side);
            if (crew==null && openings.Count>0 && openings[0].house==b && b==play.HoveredStructure)
            {
                line.Status=OpeningStatus(openings[0].free);
                line.Tint=wayIn?.UnderFire.Count>0 ? enemyMark : white;
            }
            return true;
        }

        void ReserveFieldPanels(bool convert)
        {
            var time=TimePlate;
            if (!CornerMap) time.width+=46;
            if (helpArea.width>0) fieldPanels.Add(helpArea);
            fieldPanels.Add(time);
            if (ReturnPlate.width>0) fieldPanels.Add(ReturnPlate);
            if (PauseInBar) fieldPanels.Add(PausePlate);
            if (speedsOpen) fieldPanels.Add(SpeedChoices);
            if (!play.Watching)
            {
                fieldPanels.Add(StoresPlate);
                if (!LowView) fieldPanels.Add(TabRow);
                if (LayersOpen && CornerMap) fieldPanels.Add(LayerBox);
            }
            if (quickRoster.width>0) fieldPanels.Add(quickRoster);
            if (!companyHidden || FieldLayer!=MapLayer.Field) fieldPanels.Add(fieldControls);
            if (KitBeside) fieldPanels.Add(column.Kits(Tiles,kitSlot));
            if (Staging && column.Folds) fieldPanels.Add(column.Head);
            if (CornerMap) fieldPanels.Add(InsetFrame);
            if (Station!=null) fieldPanels.Add(stationPanel);
            if (card.width>0)
            {
                fieldPanels.Add(panel);
                if (card!=panel) fieldPanels.Add(card);
                if (orderRow.width>0) fieldPanels.Add(orderRow);
                if (offerCell.width>0) fieldPanels.Add(offerCell);
            }
            if (TrainingVisible) fieldPanels.Add(TrainingBounds);
            if (cueBox.width>0 && moments.Count==0) fieldPanels.Add(cueBox);
            fieldPanels.Add(new Rect(objectiveBounds.x,0,objectiveBounds.width,TrafficTop));
            PlaceMessages();
            if (ticker.width>0) fieldPanels.Add(ticker);
            if (alertRail.width>0) fieldPanels.Add(alertRail);
            if (play.House!=null)
            {
                houseBox=MeasureHouse(convert);
                fieldPanels.Add(houseBox);
            }
            // On the open map a sign says where something is, so it stays.
            if (moments.Count>0 && !ExpandedMap && !play.Aiming) fieldPanels.Add(momentBox=MomentBox(moments[0]));
            reserved.AddRange(fieldPanels);
            if (play.Mode==Tool.Select && play.Message!=null && play.House==null)
                reserved.Add(TagBox(play.Message,ToastAt,Letters.Head,FeedbackArea));
        }

        // A nearer house can hide the foot of the open one. Check both ends
        // before hanging its name there, then try the two outside corners.
        bool CornerLabel(Corners wall,Rect bounds,float width,float height,out Vector2 anchor,out Rect plate)
        {
            bool Hidden(Vector2 p)
            {
                var ray=play.Rig.ScreenRay(new Vector2(p.x,h-p.y)*Scale);
                return BehindHouse(ray.GetPoint((wall.Height-ray.origin.y)/ray.direction.y),ray.origin);
            }
            // Even if the usual slots are full, keep the stem on a visible corner.
            Vector2? first=null;
            for (int i=0;i<3;i++)
            {
                anchor=i==0 ? wall.Near : i==1 ? wall.Right : wall.Left;
                if (!OnField(anchor) || Hidden(anchor)) continue;
                first??=anchor;
                float x=anchor.x+(i==0 ? -width/2 : i==1 ? 14 : -14-width);
                plate=Snap(new Rect(x,anchor.y+(i==0 ? 16 : 0),width,height));
                if (bounds.Contains(plate.min) && bounds.Contains(plate.max) &&
                    Clear(Grow(plate,3)) && !Hidden(plate.center)) return true;
            }
            anchor=first??wall.Near;
            plate=default;
            return false;
        }

        bool HouseMarker(Structure b,Rect bounds,Corners? corners=null)
        {
            if (Known(b).folded) return false;
            if (!StructureLabel(b,out var top,out var line,corners?.Near)) return false;
            var namedSite=b.Service is Site site && play.View.ShowsSite(site) ? site : null;
            string icon=namedSite!=null ? namedSite.Plan.Icon : "house";
            return Marker(top,namedSite?.Name ?? b.Name,line.Status,icon,line.Tint,Action.Structure,b.Id,bounds,StructureKey|b.Id,
                corners:corners,host:line.Empty ? line : null);
        }

        void ReserveOpenHouses(Rect bounds)
        {
            if (fromAbove) return;
            foreach (int id in play.OpenRoofs)
            {
                var b=Buildings[id];
                if (!ShowChartBuilding(b)) continue;
                float ceiling=b.Foundation+b.Deck(play.View.InspectedLevel(b))+Structure.Upstairs;
                var lo=Vector2.positiveInfinity;
                var hi=Vector2.negativeInfinity;
                var corners=new Corners { Height=b.Foundation };
                // A selected squad's house can stand anywhere. One that reaches behind the lens is out of the picture, and has
                // no place on the screen.
                bool ahead=true;
                for (int i=0;i<4;i++)
                {
                    var corner=b.Corner(i);
                    ahead&=Place(corner.World(b.Foundation),out var foot) & Place(corner.World(ceiling),out var top);
                    if (i==0 || foot.y>corners.Near.y) corners.Near=foot;
                    if (i==0 || foot.x>corners.Right.x) corners.Right=foot;
                    if (i==0 || foot.x<corners.Left.x) corners.Left=foot;
                    lo=Vector2.Min(lo,top);
                    hi=Vector2.Max(hi,foot);
                }
                var floor=Grow(Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y),4);
                if (!ahead || !bounds.Overlaps(floor)) continue;
                ReserveFootprint(floor);
                openHouses.Add((b,floor,corners));
            }
        }

        // Reserve the floors first, then the actual positions of moving units.
        // A house caption can use a different corner while a tank passes.
        void NameOpenHouses(Rect bounds,float near)
        {
            if (near<LabelHitAlpha) return;
            foreach (var (house,floor,corners) in openHouses)
            {
                if (house==play.House) continue;
                var entry=Known(house).entry;
                if (entry.Active) DoorMeter(house,entry,bounds,near,floor.yMax);
                if (house.Service!=null) continue;
                labeledHosts.Add(house.Id);
                if (!HouseMarker(house,bounds,corners)) continue;
                var label=labels[^1].rect;
                Debug.Assert(!CoversCutaway(label),"Building label obscures an open floor");
            }
        }

        void BesideLabels()
        {
            if (orderRow.width>0) reserved.Add(orderRow);
            if (offerCell.width>0) reserved.Add(offerCell);
            if (ticker.width>0) reserved.Add(ticker);
            var area=Rect.MinMaxRect(Edge,Edge+ControlHeight+Gap,w-Edge,h-Edge);
            if (card.width>0) reserved.Add(card);
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                if (!Place(town.Center.World(Game.Map.Elevation(town.Center)),out var p)) continue;
                var pin=TownPin(p);
                if (!area.Contains(pin.min) || !area.Contains(pin.max) || !Clear(pin)) continue;
                reserved.Add(pin);
                TownDiamond(i,p,Signs.Middle,TownTint(town));
                InterceptMark(i,p);
            }

            var pick=play.FollowPick;
            string name;
            if (pick.group is { } unit)
            {
                if (play.Following && unit==play.First && pick.member==play.SelectedPerson) return;
                name=unit.Stats.Human ? PersonName(unit.Reports[pick.member]) : unit.Call;
            }
            else if (pick.enemy is int key)
            {
                // Display refreshes the visible list between picking and painting.
                name=null;
                var poses=play.View.EnemyPoses;
                for (int i=0;i<poses.Count;i++)
                    if (poses[i].Key==key) { name=TargetName(poses[i]); break; }
            }
            else name=play.AtControls ? null : pick.site?.Name ?? pick.house?.Name;
            if (name!=null) Tag(name,mouse+Vector2.down*32,white,Letters.Body,true,area);
        }

        Rect LabelArea => new(6,6,w-14,h-12);
        (string text,Vector2 at)? entrance;

        // The field from high up. What stands where is settled by the same rules as on the open map.
        void FieldFromAbove()
        {
            Draw(static h => h.OrderedTarget(false));
            Draw(static h => h.ContactIcons());
            entrance=null;
            Draw(static h => h.entrance=h.AttackOverlay());
            Draw(static h => h.ReserveTowns());
            Frame.Each(this,Game.Map.Defences.Count,static (h,i) => h.DefenceDot(i));
            Draw(static h => h.GroundSigns());
            Draw(static h => h.LayOutSigns());
            Draw(static h => h.AllySigns(false));
            Draw(static h => h.GroupArrivals());
            Draw(static h => h.SupportOverlay(false));
            Frame.Each(this,play.Selection.Count,static (h,i) => h.SupportMark(h.play.Selection[i]),static (h,i) => Frame.Of(h.play.Selection[i]));
            bearingCount=0;
            if (Game.Towns.Count>0 && !play.Watching) Draw(static h => h.ObjectiveBearing());
            Draw(static h => h.FieldMembers(h.LabelArea,0));
            if (Game.Towns.Count>0 && ShowTownBounds) Draw(static h => h.TownBounds());
            Draw(static h => h.TownNames());
            Draw(static h => h.ContactClocks());
            Draw(static h => h.EnemyCounters());
            Draw(static h => h.PaintLabels());
            if (entrance.HasValue) Tag(entrance.Value.text,entrance.Value.at,paper,Letters.Body);
            Draw(static h => h.Counters());
            if (play.Boxing) SelectionBox();
        }

        void FieldLabels()
        {
            rollBox=default;
            if (fromAbove) { FieldFromAbove(); return; }
            bodyStart=reserved.Count;
            reserved.AddRange(bodies);
            Draw(static h => h.HouseAims());
            Draw(static h => h.OrderedTarget(false));
            Draw(static h => h.ContactIcons());
            labeledHosts.Clear();
            entrance=null;
            Draw(static h => h.entrance=h.AttackOverlay());
            fixedMarks=reserved.Count;
            Draw(static h => h.ReserveOpenHouses(h.LabelArea));
            Draw(static h => h.HouseSigns());
            Draw(static h => h.ReserveCounters());
            Draw(static h => h.AllySigns(false));
            Draw(static h => h.NameOpenHouses(h.LabelArea,1-h.wideness));
            Draw(static h => h.GroupArrivals());
            Draw(static h => h.SupportOverlay(false));
            Frame.Each(this,play.Selection.Count,static (h,i) => h.SupportMark(h.play.Selection[i]),static (h,i) => Frame.Of(h.play.Selection[i]));
            bearingCount=0;
            if (Game.Towns.Count>0 && !play.Watching) Draw(static h => h.ObjectiveBearing());
            Draw(static h => h.FieldMembers(h.LabelArea,h.wideness<.99f ? Mathf.Max(7,.42f*h.h/h.play.Rig.Span) : 0));
            // Buildings can't move, labels can: badges claim their place first.
            if (wideness>0) Frame.Each(this,notedHouses.Count,static (h,i) => h.HouseBadge(h.Buildings[h.notedHouses[i]]),static (h,i) => Frame.Of(h.Buildings[h.notedHouses[i]]));
            if (Game.Towns.Count>0)
            {
                Draw(static h => h.TownMarkers());
                if (ShowTownBounds) Draw(static h => h.TownBounds());
            }
            Frame.Each(this,Game.Sites.Count,static (h,i) => h.OwnSiteMark(i),static (h,i) => Frame.Of(h.Game.Sites[i]));
            for(int r=0;r<RivalCount;++r)
            {
                var enemy=RivalAt(r);
                Frame.Each((h:this,enemy),enemy.Sites.Count,static (x,i) => x.h.RivalSiteMark(x.enemy,i),static (x,i) => Frame.Of(x.enemy.Sites[i]));
            }
            Draw(static h => h.ConvoyMark());
            Draw(static h => h.RallyMark());
            Frame.Each(this,Game.OwnDesk.WhiteFlags.Count,static (h,i) => h.WhiteFlag(i));
            Frame.Each(this,notedHouses.Count,static (h,i) => h.HouseLabel(h.Buildings[h.notedHouses[i]]),static (h,i) => Frame.Of(h.Buildings[h.notedHouses[i]]));
            Frame.Each(this,Game.WorksInProgress.Count,static (h,i) => h.WorkMark(h.Game.WorksInProgress[i]),static (h,i) => Frame.Of(h.Game.WorksInProgress[i]));
            Draw(static h => h.EnemyCounters());
            Draw(static h => h.PickedName());
            Frame.Each(this,Game.Map.Defences.Count,static (h,i) => h.DefenceMark(i));
            Draw(static h => h.PaintLabels());
            if (entrance.HasValue) Tag(entrance.Value.text,entrance.Value.at,paper,Letters.Body);
            Draw(static h => h.Counters());
            if (play.Boxing) SelectionBox();
        }

        void SupportMark(Group team)
        {
            if (ShowSupport(team)) return;
            if (team.Role==Role.Drone && team.Id!=play.LensDrone && Game.DronePose(team,play.View.tickFraction,out var aircraft))
                DroneBadge(aircraft,LabelArea,false,team.Scouting ? paper : white);
            if (!Profile.Indirect(team.Role) || !(Game.MissionPoint(team) is Vector2 target)) return;
            if (!Project(target.World(Game.Map.Natural(target)+.2f),out var spot) || !LabelArea.Contains(spot)) return;
            TargetMark(spot,white,24);
            reserved.Add(new Rect(spot.x-14,spot.y-14,28,28));
        }

        // Only buildings worth a glance from afar: held, enemy, fortified,
        // damaged, or under the cursor.
        void HouseBadge(Structure b)
        {
            if (!ShowChartBuilding(b) || OwnService(b.Service) || play.House==b || Known(b).folded || AwaitedCrew(b)!=null) return;
            bool focus=play.HoveredStructure==b || play.OpenRoofs.Contains(b.Id);
            if (!focus && b.Fortification==0 && !b.Damaged && (!Occupied(b) || Signed(b))) return;
            if (!Roof(b,out var top) || CoversCutaway(new Rect(top.x-18,top.y-10,36,19))) return;
            opacity=wideness;
            Badge(top,b);
            opacity=1;
        }

        void SiteMarker(Site site,int i,Vector2 p,string status,Color32 tint,Action action,float alpha)
        {
            int key=(action==Action.Enemy?EnemySiteKey:SiteKey)|i;
            int id=action==Action.Structure?site.Host.Id:i;
            string title=site.Name;
            var building=OwnService(site)?null:site.Host;
            HostLine? host=null;
            if (action==Action.Outpost && site!=Station && site.Capture<=0 && OfferCrew(site.Host))
            {
                host=new HostLine { Id=site.Host.Id, Empty=true, Tint=white };
                status=EmptyPost;
            }
            // The roof badge takes the building click as soon as it reaches the hit threshold.
            if (wideness<LabelHitAlpha && building!=null && StructureLabel(building,out _,out var line))
            {
                host=line;
                title=Join(title," · ",status);
                status=line.Status;
                if (action==Action.Block || alpha<LabelHitAlpha)
                {
                    action=Action.Structure;
                    id=line.Id;
                }
                alpha=Mathf.Max(alpha,1-wideness);
            }
            // A placed site already names its building. A dot or a blocked label leaves the roof available.
            Corners? corners=null;
            foreach (var room in openHouses)
                if (room.house==site.Host) { corners=room.corners; p=room.corners.Near; break; }
            if (Marker(p,title,status,site.Plan.Icon,tint,action,id,LabelArea,key,corners:corners,alpha:alpha,host:host) && building!=null)
                labeledHosts.Add(building.Id);
        }

        // Yards and outposts without a house fade in as the camera comes down to them.
        float SiteAlpha(Site site) => site.Plan.Base ? 1 :
            Mathf.Max(wideness,Mathf.InverseLerp(41,37,play.Rig.Span));

        void OwnSiteMark(int i)
        {
            var site=Game.Sites[i];
            if (!play.View.ShowsSite(site)) return;
            var type=site.Type;
            bool returning=site.Plan.Pad && play.Selection.Count==1 && Game.Helicopters.ReturnPad(play.First,site.Position)==site;
            float alpha=site.Host!=null || returning?1:SiteAlpha(site);
            if(alpha>.01f && Project(site.Position.World(Game.Map.Natural(site.Position)+(site.Host?.Height??4.23f)),out var p))
            {
                var (status,tint)=SiteLabel(site,FieldLayer==MapLayer.Supply);
                if (returning) status="Right-click to return";
                var action=site.Lost ? Action.Block : type switch
                {
                    Works.ForwardBase=>Action.Base, Works.Outpost=>Action.Outpost,
                    Works.Depot when site.Host==null=>Action.Depot,
                    _ when site.Plan.Pad=>Action.LocateBase, Works.Clinic=>Action.Care,
                    _ when PlainService(site)=>Action.Care, _=>Action.Block
                };
                if (action==Action.Care && site.Plan.Medical && status==null)
                {
                    var ward=Game.Wards.Of(site);
                    status=ward.Treating>0?Phrase("{0} in care",ward.Treating):ward.Requested?ward.Status:"Ready";
                }
                if (!site.Lost && site.Host!=null && !Blueprint.Of(type).Ring)
                {
                    var held=Known(site.Host);
                    if (held.held>0 || site.Host.Damaged || site.Host.Fortification>0)
                        status=action==Action.Care && !site.Host.Damaged && !held.entry.Active ?
                            Join(status," · ",Number(held.held),Phrase(" of {0}",site.Host.Capacity)):
                            Join(status,status!=null?" · ":null,StructureStatus(site.Host,held));
                    if (action==Action.Block) action=Action.Structure;
                }
                if (action==Action.Outpost && site.Capture<=0)
                {
                    int held=Known(site.Host).held;
                    string crew=Game.CrewStatus(site.Host) ?? Join(Pair(held,site.Host.Capacity)," inside");
                    status=status==null?crew:Join(crew," · ",status);
                }
                SiteMarker(site,i,p,site==Station ? null : status,tint,action,alpha);
            }
        }

        // A name from close up, the sign of a truck from afar.
        void TruckMark(Vector2 at,string title,string status,Color32 tint,int key)
        {
            float near=1-wideness;
            if (near>.01f) Marker(at,title,status,"supply",tint,Action.Block,0,LabelArea,key,alpha:near);
            if (wideness<=.01f) return;
            opacity=wideness;
            Vehicle(at,true);
            opacity=1;
        }

        void RivalSiteMark(Force enemy,int i)
        {
            var site=enemy.Sites[i];
            if (!play.View.ShowsSite(site)) return;
            float alpha=SiteAlpha(site);
            bool taken=play.View.RivalSiteTaken(enemy,i);
            float capture=play.View.SiteCapture(site);
            string status=taken?"Taken":capture>0?Phrase("{0}% taken",Mathf.Min(99,Mathf.RoundToInt(capture*100))):null;
            if (Game.Rules.TeamCount>2)
            {
                if (i!=0) status=Join(Game.Rules.ArmyName(enemy.Side),status==null?null:" · ",status);
            }
            else status??=Game.Protected(site) ? "Protected" : play.HasGuards ? "Capture" : "Enemy";
            if(alpha>.01f && Project(site.Position.World(Game.Map.Natural(site.Position)+4.23f),out var p))
                SiteMarker(site,EnemySiteId(enemy,i),p,status,capture>0||taken?friendlyMark:OwnerTint(enemy.Side),Action.Enemy,alpha);
        }

        void ConvoyMark()
        {
            if(Game.Inbound.OnMap && Project(Game.Inbound.Position.World(Game.Map.Natural(Game.Inbound.Position)+3.7f),out var dock))
                TruckMark(dock,InboundName,InboundLabel(),InboundTint,ConvoyKey);
        }

        void RallyMark()
        {
            if(Game.HasRally && Project(Game.Rally.World(Game.Map.Elevation(Game.Rally)),out var rally))
                Marker(rally,"Rally point","Click to clear","rally",white,Action.Rally,0,LabelArea,RallyKey);
        }

        void WhiteFlag(int i)
        {
            var flag=Game.OwnDesk.WhiteFlags[i];
            if (Project(flag.point.World(Game.Map.Elevation(flag.point)+1.8f),out var at))
                Marker(at,"Enemy surrendered",null,"flag",white,Action.Block,0,LabelArea,~flag.key,
                    alpha:Mathf.Clamp01((flag.until-Game.Ticks)*Skirmish.Step));
        }

        void HouseLabel(Structure b)
        {
            if (!ShowChartBuilding(b) || OwnService(b.Service) || play.House==b) return;
            if (1-wideness<LabelHitAlpha && AwaitedCrew(b)==null) return;
            var entry=Known(b).entry;
            if (entry.Active && !play.OpenRoofs.Contains(b.Id)) DoorMeter(b,entry,LabelArea,1-wideness);
            if (!labeledHosts.Contains(b.Id)) HouseMarker(b,LabelArea);
        }

        void WorkMark(Assignment job)
        {
            var focus=job.Focus;
            bool inspect=play.HoveredWork==job;
            if (!Project(focus.World(Game.Map.Natural(focus)+(job.Line ? .1f : 1.8f)),out var at))
            {
                if (!inspect || !job.Line) return;
                at=mouse;
            }
            string status=WorkLabel(job);
            if (inspect) status=Join(status," · ",job.CancellationRefund==0 ? "Delete to cancel" :
                Phrase(Awaiting(job)!=null ? "Del cancels both · {0} supplies back" : "Del cancels · {0} supplies back",job.CancellationRefund));
            Marker(at,job.Name,status,
                job.Plan.Icon,white,job.Plan.Ring ? Action.PlanWatch : Action.WorkSite,job.Ticket,
                LabelArea,JobKey|job.Ticket,line:job.Line ? job : null);
        }

        // Only the person picked on the unit card is named in the field.
        // The wounded and those helping them are the unit's business,
        // shown on its counter and card: medics and mates see to them
        // without orders, so a label over each in a fight is just noise.
        void PickedName()
        {
            if (play.First is not Group g || !CanMark(g) || !g.Stats.Human ||
                play.SelectedPerson<0 || play.SelectedPerson>=g.Reports.Length) return;
            ref readonly var picked=ref g.Reports[play.SelectedPerson];
            if (picked.Condition==Condition.Dead || picked.Recovered || picked.Duty==Duty.Evacuated) return;
            if (Project(play.View.Member(g,play.SelectedPerson)+Vector3.up*2.56f,out var named)) Tag(play.Veterans?.Biography(picked.Key) ?? PersonName(picked),named,paper,Letters.Body);
        }

        void DefenceMark(int i)
        {
            var line=Game.Map.Defences[i];
            if (!KnownBuilder(line.side,Game.Viewer,play.View.RevealEnemies)) return;
            var middle=(line.a+line.b)*.5f;
            if (!Project(middle.World(Game.Map.Natural(middle)+1.4f),out var mark)) return;
            var badge=new Rect(mark.x-10,mark.y-10,20,20);
            if (!Clear(badge)) return;
            reserved.Add(badge);
            Dot(mark,18,ink);
            Sign(Blueprint.Of(line.type).Icon,mark,Signs.Small,OwnerTint(line.side));
            if (badge.Contains(mouse)) hint=Join(Blueprint.Of(line.type).Name," · ",OwnerName(line.side));
        }

        void SelectionBox()
        {
            var origin=ToHud(play.DragStart);
            var start=Vector2.Min(origin,mouse);
            var endBox=Vector2.Max(origin,mouse);
            var box=Rect.MinMaxRect(start.x,start.y,endBox.x,endBox.y);
            Paint(box,Fade(paper,.18f));
            Border(box,ink);
            Border(new Rect(box.x+1,box.y+1,box.width-2,box.height-2),paper);
        }
    }
}
