using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        readonly List<Rect> reserved=new List<Rect>(80);
        readonly List<(Rect rect,string title,string status,string number,int icon,Color32 tint,Action action,int id)> labels=new(48);
        readonly Color32 landLine=new Color32(240,236,218,48);
        readonly Color32 unitBlue=new Color32(101,208,248,255);
        readonly Vector2[] footprint=new Vector2[10], clipping=new Vector2[10];
        Vector2 MapPoint(Vector2 p) => new Vector2(chart.x+p.x/Battlefield.Width*chart.width,
                                                    chart.yMax-p.y/Battlefield.Height*chart.height);

        // The chart: in its sidebar slot (set by Sidebar), or large over the field on M.
        void Map()
        {
            if (ExpandedMap)
            {
                float big=Mathf.Min(w-Side-70,(h-120)/.8f);
                var frame=new Rect((w-Side-big-14)*.5f,(h-big*.8f-42)*.5f,big+14,big*.8f+42);
                chart=new Rect(frame.x+7,frame.y+35,big,big*.8f);
                PanelPlate(frame,ink);
                Icon(28,frame.x+11,frame.y+9,17,ice);
                Code(play.SelectedPerson>=0?"LOCAL VIEW":"ALDER REACH",frame.x+35,frame.y+17,paper,12);
                Text("Click to center    /    Right-click to send selected units",frame.x+164,frame.y+17,15,quiet,max:big-254);
                ToolIcon(new Rect(frame.xMax-81,frame.y+4,34,27),18,Action.Overview,"Zoom to district   `");
                var toggle=new Rect(frame.xMax-43,frame.y+4,37,27);
                bool hot=Hitbox(toggle,Action.Chart,"Close map   M");
                Code("- M",toggle.center.x,toggle.center.y,hot?amber:paper,12,Align.Center);
            }
            float wide=chart.width;
            Hitbox(chart,Action.Map);
            Paint(chart,white,new Rect(1040,640,640,512));
            if (ExpandedMap)
            {
                Block(chart.x,chart.y,chart.width,22,Fade(ink,.65f));
                Block(chart.x,chart.y+22,22,chart.height-22,Fade(ink,.65f));
            }
            for(int i=0;i<8;i++)
            {
                float x=chart.x+i*wide/8;
                if(i>0) Block(x,chart.y,1,chart.height,landLine);
                if (ExpandedMap) Code(((char)('A'+i)).ToString(),x+wide/16,chart.y+11,paper,12,Align.Center);
            }
            for(int i=0;i<6;i++)
            {
                float y=chart.y+i*chart.height/6;
                if(i>0) Block(chart.x,y,wide,1,landLine);
                if (ExpandedMap) Code((i+1).ToString(),chart.x+11,y+chart.height/12,paper,12,Align.Center);
            }
            Border(chart,steel);
            Viewport();
            var north=new Vector2(chart.xMax-14,chart.y+15);
            Dot(north,21,ink);
            Icon(24,north.x-6,north.y-7,12,white);
            reserved.Clear();
            foreach(var cut in Game.Map.Cuts) Stroke(MapPoint(cut.a),MapPoint(cut.b),ExpandedMap?4:1.8f,ink);
            foreach(var line in Game.Map.Defences)
                Stroke(MapPoint(line.a),MapPoint(line.b),ExpandedMap?3:1.4f,line.type==Works.Wire?Fade(paper,.8f):line.type==Works.TankTraps?quiet:amber);
            foreach(var b in Game.Structures)
            {
                if (b.Collapsed) continue;
                var known=Known(b);
                var p=MapPoint(b.Center);
                float size=ExpandedMap?7:4.5f;
                Paint(new Rect(p.x-size*.5f-1,p.y-size*.5f-1,size+2,size+2),ink);
                Paint(new Rect(p.x-size*.5f,p.y-size*.5f,size,size),known.side>0?unitBlue:known.side<0?accent:Fade(paper,.6f));
            }
            for(int i=0;i<Game.Sites.Count;++i)
            {
                var site=Game.Sites[i];
                bool muster=site.Type==Works.ForwardBase && !site.Lost;
                var p=MapPoint(site.Position);
                var badge=new Rect(p.x-8,p.y-8,16,16);
                reserved.Add(badge);
                Paint(badge,ink);
                var color=site.Lost?quiet:site.Type==Works.Clinic?calm:i==Game.DeploymentBase?amber:unitBlue;
                Border(badge,color);
                Icon(site.Lost?15:Glyph(site.Type),p.x-6,p.y-6,12,color);
                if(muster) Hitbox(badge,Action.Base,"Muster here and clear the rally point",i);
                else Hitbox(badge,Action.LocateBase,site.Name+(site.Lost?" (lost)":""),i);
                var run=site.Run;
                if (run==null || site.Lost) continue;
                for(int j=1;j<run.Road.Count;j++)
                    Stroke(MapPoint(run.Road[j-1]),MapPoint(run.Road[j]),1.35f,run.Linked?calm:amber);
                Vehicle(MapPoint(run.Position));
            }
            // Enemy buildings show once someone has seen them; FOB Thorn is known from the start.
            foreach(var site in Game.Rival.Sites)
            {
                if(!site.Seen) continue;
                var p=MapPoint(site.Position);
                var badge=new Rect(p.x-8,p.y-8,16,16);
                reserved.Add(badge);
                Paint(badge,ink);
                var color=site.Lost?quiet:accent;
                Border(badge,color);
                Icon(site.Lost?15:Glyph(site.Type),p.x-6,p.y-6,12,color);
                Hitbox(badge,Action.Enemy,"Enemy "+site.Name+(site.Lost?" (taken)":""),0);
            }
            foreach(var job in Game.WorksInProgress)
            {
                if(job.Line) for(int j=1;j<job.Path.Count;j++) Stroke(MapPoint(job.Path[j-1]),MapPoint(job.Path[j]),ExpandedMap?2.6f:1.3f,amber);
                else Dot(MapPoint(job.Start),ExpandedMap?9:6,amber,true);
            }
            if(Game.Inbound.Visible) Vehicle(MapPoint(Game.Inbound.Position));
            if(Game.HasRally)
            {
                var p=MapPoint(Game.Rally);
                Icon(20,p.x-1,p.y-14,15,amber);
            }
            foreach(var g in Game.Groups)
            {
                if(g.Safe || g.ReportedAt<0) continue;
                bool picked=play.Selection.Contains(g);
                Vector2 p=MapPoint(g.Position);
                if(g.ActiveOrder && (picked || ExpandedMap))
                {
                    var last=p;
                    foreach(var point in g.Course)
                    {
                        Vector2 q=MapPoint(point);
                        Stroke(last,q,3,shadow);
                        Stroke(last,q,1.65f,g.Pending?amber:unitBlue);
                        last=q;
                    }
                    if (!ExpandedMap && g.Course.Count>0) Dot(last,9,white,true);
                }
                float size=picked?9:6;
                Dot(p,size+3,ink);
                Dot(p,size,g.Party>=0?amber:picked?white:unitBlue);
                if (!ExpandedMap) continue;
                var rect=new Rect(p.x-8,p.y-8,16,16);
                reserved.Add(rect);
                Hitbox(rect,Action.Group,g.Call+" / "+g.Activity,g.Id);
            }
            foreach(var contact in play.Picture.Values)
            {
                Vector2 p=MapPoint(contact.Position);
                Dot(p,11,ink);
                Dot(p,8,accent,Game.Ticks-contact.At>130 && !play.View.InSight.Contains(contact.Key));
            }
            if(!ExpandedMap) return;
            var inside=new Rect(chart.x+24,chart.y+24,chart.width-26,chart.height-26);
            foreach(var g in Game.Groups)
                if(!g.Safe && g.ActiveOrder && g.Course.Count>0)
                    Destination(MapPoint(g.Course[g.Course.Count-1]),g,chart);
            foreach(var g in Game.Groups)
            {
                if(g.Safe || g.ReportedAt<0) continue;
                var p=MapPoint(g.Position);
                Marker(p,g.Call,g.Activity,(int)g.Role,play.Selection.Contains(g)?white:UnitTint(g),Action.Group,g.Id,inside,true);
            }
            PaintLabels();
        }

        void Vehicle(Vector2 p)
        {
            var r=new Rect(p.x-5,p.y-3,10,7);
            Paint(r,amber);
            Border(r,ink);
        }

        void Viewport()
        {
            // Clip the rotated footprint to the district. Clamping individual
            // corners would move the visible crossings when panning off a bank.
            var input=footprint;
            var output=clipping;
            input[0]=MapPoint(play.Rig.ViewCorner(Vector2.zero));
            input[1]=MapPoint(play.Rig.ViewCorner(Vector2.right));
            input[2]=MapPoint(play.Rig.ViewCorner(Vector2.one));
            input[3]=MapPoint(play.Rig.ViewCorner(Vector2.up));
            int count=4;
            for (int edge=0;edge<4;edge++)
            {
                int axis=edge%2;
                float bound=edge<2 ? chart.min[axis] : chart.max[axis];
                var a=input[count-1];
                int n=0;
                for(int i=0;i<count;i++)
                {
                    var b=input[i];
                    bool from=edge<2 ? a[axis]>=bound : a[axis]<=bound;
                    bool to=edge<2 ? b[axis]>=bound : b[axis]<=bound;
                    if (from!=to) output[n++]=Vector2.Lerp(a,b,(bound-a[axis])/(b[axis]-a[axis]));
                    if (to) output[n++]=b;
                    a=b;
                }
                if (n<3) return;
                count=n;
                (input,output)=(output,input);
            }
            for(int i=0;i<count;i++)
            {
                var a=input[i];
                var b=input[(i+1)%count];
                if (i>0 && i<count-1) Quad(input[0],a,b,b,Fade(white,.055f),default);
                Stroke(a,b,3.2f,shadow);
                Stroke(a,b,1.4f,white);
            }
        }

        bool Project(Vector3 pos,out Vector2 screen)
        {
            Vector3 p=play.Rig.Lens.WorldToScreenPoint(pos);
            screen=ToHud(p);
            return p.z>0 && screen.x>=2 && screen.x<w-2 && screen.y>=2 && screen.y<h-2;
        }

        bool Clear(Rect r)
        {
            for(int i=0;i<reserved.Count;i++) if (reserved[i].Overlaps(r)) return false;
            return true;
        }

        // Match the destination to the same numbered unit in the roster. A
        // grid square alone is ambiguous when several units share a sector.
        void Destination(Vector2 point,Group g,Rect bounds)
        {
            var tint=g.Pending ? amber : play.Selection.Contains(g) ? white : calm;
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
                Text(g.Number,pin.x,pin.y,14,white,Type.Heavy,Align.Center);
                if (r.Contains(mouse)) hint=g.Call+" / "+g.Activity;
                return;
            }
            Dot(point,9,tint,true);
        }

        void WideOrder(Group g,Rect bounds)
        {
            if (g.Course.Count==0 || (!g.Pending && !g.EnRoute)) return;
            bool focused=play.Selection.Contains(g) || play.Hovered==g;
            var tint=g.Pending?amber:focused?white:calm;
            Project(play.View.Anchor(g),out var a);
            bool visible=false;
            foreach (var point in g.Course)
            {
                visible=Project(point.World(Game.Map.Elevation(point)),out var b);
                if (Mathf.Max(a.x,b.x)>0 && Mathf.Min(a.x,b.x)<w && Mathf.Max(a.y,b.y)>0 && Mathf.Min(a.y,b.y)<h)
                {
                    float length=(b-a).magnitude;
                    var step=(b-a).normalized;
                    Stroke(a,b,focused?4.6f:3.7f,shadow);
                    for (float d=0;d<length;d+=15)
                        Stroke(a+d*step,a+Mathf.Min(d+10,length)*step,focused?2.7f:2,tint);
                }
                a=b;
            }
            if (visible) Destination(a,g,bounds);
        }

        // Search the nearest free label row, rather than hiding one unit when
        // two unit centres project to the same spot on a distant view.
        void Marker(Vector2 point,string title,string status,int icon,Color32 tint,Action action,int id,
                    Rect bounds,bool onChart=false,float rise=16)
        {
            string number=action==Action.Group && (play.Rig.Wide || onChart) ? Game.Groups[id].Number : null;
            bool tall=status!=null;
            float offset=number!=null?22:0;
            // Wide enough for the longer line, so text keeps its size.
            float length=Mathf.Clamp(Mathf.Max(Length(title,14,Type.Heavy)+33,Length(status,14)+16)+offset,tall?111:92,190);
            float height=tall?39:24;
            Rect r=default;
            bool found=false;
            for(int attempt=0;attempt<52;attempt++)
            {
                int row=attempt/4;
                int sign=attempt%2==0 ? 1 : -1;
                int side=attempt%4<2 ? 1 : -1;
                float cx=point.x + (attempt==0?0:side*(length*.5f+12+(row/5)*length));
                float cy=point.y + sign*(21+height*.5f+(row%5)*(height+5));
                if(attempt==0)cy=point.y-rise-height*.5f;
                r=new Rect(Mathf.Clamp(cx-length/2,bounds.x,bounds.xMax-length),
                    Mathf.Clamp(cy-height/2,bounds.y,bounds.yMax-height),length,height);
                if (!Clear(r)) continue;
                found=true;
                break;
            }
            if(!found)
            {
                Dot(point,10,ink);
                Dot(point,6,tint);
                return;
            }
            reserved.Add(new Rect(r.x-3,r.y-2,r.width+6,r.height+4));
            var end=new Vector2(Mathf.Clamp(point.x,r.x+6,r.xMax-6),Mathf.Clamp(point.y,r.y,r.yMax));
            Stroke(point,end,2.8f,shadow);
            Stroke(point,end,1.1f,tint);
            Dot(point,7,ink);
            Dot(point,4,tint);
            labels.Add((r,title,status,number,icon,tint,action,id));
        }

        void PaintLabels()
        {
            // All connector lines go down first so none can cross a unit name.
            foreach (var label in labels) PaintLabel(label.rect,label.title,label.status,label.number,
                label.icon,label.tint,label.action,label.id);
            labels.Clear();
        }

        void PaintLabel(Rect r,string title,string status,string number,int icon,Color32 tint,Action action,int id)
        {
            bool over=action!=Action.Block && Hitbox(r,action,null,id);
            if (over && action==Action.Base) hint="Muster at "+title+" and clear the rally point";
            else if (over && action==Action.Group) hint=title+" / "+Game.Groups[id].Activity+" / Click twice to focus";
            else if (over && action==Action.Structure) hint=StructureHint(Game.Structures[id]);
            Paint(r,over?raised:ink);
            float offset=number==null?0:22;
            if (number!=null)
            {
                Block(r.x+4,r.y+4,20,r.height-8,tint);
                Text(number,r.x+14,r.center.y,15,ink,Type.Heavy,Align.Center);
            }
            else Block(r.x,r.y,2,r.height,tint);
            Icon(icon,r.x+6+offset,r.y+5,14,tint);
            Text(title,r.x+25+offset,r.y+12,14,white,Type.Heavy,max:r.width-29-offset);
            if(status!=null) Text(status,r.x+8+offset,r.y+29,14,tint,max:r.width-14-offset);
        }

        void FieldLabels()
        {
            reserved.Clear();
            reserved.Add(roster);
            reserved.Add(new Rect(w-Side-8,0,Side+8,h));
            if (card.width>0) reserved.Add(card);
            reserved.Add(ticker);
            bool wide=play.Rig.Wide;
            var bounds=new Rect(6,6,w-Side-14,h-12);
            if (wide)
            {
                // Buildings can't move, labels can: badges claim their place first.
                foreach (var b in Game.Structures)
                {
                    if (b.Collapsed || !Roof(b,out var top)) continue;
                    var known=Known(b);
                    Badge(top,b,known.side,known.held);
                }
                foreach (var g in Game.Groups)
                {
                    if (g.ReportedAt<0 || g.Safe || g.Id>=play.View.VisibleGroups) continue;
                    if (Project(play.View.Anchor(g),out var p)) reserved.Add(new Rect(p.x-7,p.y-7,14,14));
                    if (!play.Selection.Contains(g)) WideOrder(g,bounds);
                }
                foreach (var g in play.Selection) WideOrder(g,bounds);
            }
            for(int pass=0;pass<2;pass++)
            foreach(var g in Game.Groups)
            {
                if (g.ReportedAt<0 || g.Safe || g.Id>=play.View.VisibleGroups) continue;
                bool selected=play.Selection.Contains(g);
                if (selected != (pass==0)) continue;
                if (play.Rig.Span<12) continue;
                Vector3 anchor=play.View.Anchor(g)+Vector3.up*(g.Role==Role.Mole && !wide?2.6f:1.1f);
                if(!Project(anchor,out var p)) continue;
                var color=selected && !g.Pending && g.Wounded==0?white:UnitTint(g);
                string detail=wide || g.ActiveOrder || g.Wounded>0 ? g.Activity:null;
                float rise=16;
                if (!wide && g.Stats.Human)
                    for(int i=0;i<g.People.Length;++i)
                    {
                        if (!Project(play.View.Member(g,i)+Vector3.up*1.92f,out var head)) continue;
                        if (Mathf.Abs(head.x-p.x)<76 && p.y-head.y<132)
                            rise=Mathf.Max(rise,p.y-head.y+12);
                    }
                Marker(p,g.Call,detail,(int)g.Role,color,Action.Group,g.Id,bounds,rise:rise);
            }
            for(int i=0;i<Game.Sites.Count;++i)
            {
                var site=Game.Sites[i];
                var type=site.Type;
                string status=site.Lost?"Lost":site.Capture>0?Percent(site.Capture).Replace("done","overrun"):null;
                if((wide || type==Works.ForwardBase || play.Rig.Span<40) && Project(site.Position.World(Game.Map.Natural(site.Position)+4.23f),out var p))
                    Marker(p,site.Name,status,Glyph(type),site.Lost||site.Capture>0?accent:type==Works.Clinic?calm:ice,
                        type==Works.ForwardBase&&!site.Lost?Action.Base:Action.Block,i,bounds);
                if (site.Run!=null && !site.Lost && Project(site.Run.Position.World(Game.Map.Natural(site.Run.Position)+2),out var car))
                    Marker(car,"Supply",site.Run.State switch
                    {
                        Freight.Outbound => "To "+site.Name,
                        Freight.Loading => "Loading", Freight.Unloading => "Unloading", Freight.Homebound => "Homebound", _ => "Blocked"
                    },9,amber,Action.Block,0,bounds);
            }
            foreach(var site in Game.Rival.Sites)
            {
                if(!site.Seen || (!wide && site.Type!=Works.ForwardBase && play.Rig.Span>=40)) continue;
                string status=site.Lost?"Taken":site.Capture>0?Percent(site.Capture).Replace("done","taken"):"Enemy";
                if(Project(site.Position.World(Game.Map.Natural(site.Position)+4.23f),out var p))
                    Marker(p,site.Name,status,Glyph(site.Type),site.Capture>0||site.Lost?calm:accent,Action.Enemy,0,bounds);
            }
            if(Game.Inbound.Visible && Project(Game.Inbound.Position.World(3.7f),out var dock))
                Marker(dock,"Convoy",Game.Inbound.Activity,9,amber,Action.Block,0,bounds);
            if(Game.HasRally && Project(Game.Rally.World(Game.Map.Elevation(Game.Rally)),out var rally))
                Marker(rally,"Rally point","G to clear",20,amber,Action.Block,0,bounds);
            if (!wide)
                foreach(var b in Game.Structures)
                {
                    if (b.Collapsed || !Roof(b,out var top)) continue;
                    var known=Known(b);
                    bool focus=play.OpenRoofs.Contains(b.Id) || play.HoveredStructure==b;
                    if (focus || known.side!=0 || b.Fortification>0 || b.Damaged)
                        Marker(top,b.Name,StructureStatus(b,known),30,known.side>0?unitBlue:known.side<0?accent:quiet,Action.Structure,b.Id,bounds);
                }
            foreach(var job in Game.WorksInProgress)
            {
                if(!Project(job.Focus.World(Game.Map.Natural(job.Focus)+1.8f),out var at)) continue;
                Marker(at,job.Plan.Name,job.Workers>0?Percent(job.Progress):job.Progress>0?"Waiting, "+Percent(job.Progress):"Waiting for builders",
                    Glyph(job.Type),amber,Action.Block,0,bounds);
            }
            foreach (var g in Game.Groups)
            {
                if(g.ReportedAt<0 || g.Safe || g.Id>=play.View.VisibleGroups) continue;
                if (!wide && g.ActiveOrder && g.Course.Count>0 && play.Selection.Contains(g))
                {
                    var p=g.Course[g.Course.Count-1];
                    if(Project(p.World(Game.Map.Elevation(p)),out var flag))
                    {
                        Dot(flag,14,ink);
                        Dot(flag,10,g.Pending?amber:ice,true);
                        var tag=new Rect(flag.x-24,flag.y+10,48,17);
                        if(Clear(tag)) Tag(Skirmish.Grid(p),tag.center,white,12);
                    }
                }
                if (wide && g.Wounded==0) continue;
                for(int i=0;i<g.People.Length;i++)
                {
                    var p=g.People[i];
                    if(!Project(play.View.Member(g,i)+Vector3.up*2.56f,out var at)) continue;
                    if (p.Condition==Condition.Unable)
                    {
                        Marker(at,p.Name,"Needs aid",2,accent,Action.Casualty,Casualties.Count,bounds);
                        Casualties.Add((g,i,p.Position));
                    }
                    else if (play.SelectedPerson==i && play.First==g) Tag(p.Grade+" "+p.Name,at,ice,14);
                    else if (!wide && (p.Duty==Duty.Carrying || p.Duty==Duty.Assisting || p.Duty==Duty.SeekingShelter))
                    {
                        var r=new Rect(at.x-50,at.y-16,100,32);
                        if (!Clear(r)) continue;
                        reserved.Add(r);
                        Tag(p.Duty==Duty.Carrying?"I've got you.":p.Duty==Duty.Assisting?"On my way.":"Moving!",at,paper,14);
                    }
                }
            }
            foreach(var contact in play.Picture.Values)
            {
                // An enemy in plain view needs no last-seen tag.
                if (play.View.InSight.Contains(contact.Key)) continue;
                int age=Game.Ticks-contact.At;
                float lift=Profile.Roster[(int)contact.Shape].Travel==Travel.Air?7.4f:2.86f;
                if(!Project(contact.Position.World(Game.Map.Elevation(contact.Position)+lift),out var q)) continue;
                if (wide)
                {
                    Dot(q,11,ink);
                    Dot(q,8,accent,age>=130);
                }
                var tag=new Rect(q.x-34,q.y-19,68,20);
                if(!Clear(tag)) continue;
                reserved.Add(tag);
                Paint(tag,ink);
                Icon(age<130?(int)contact.Shape:22,tag.x+3,tag.y+3,14,accent);
                Code(Phrase("? {0}s",Mathf.Max(1,Mathf.RoundToInt(age*Skirmish.Step))),tag.x+21,tag.y+10,paper,11);
                if(tag.Contains(mouse)) hint=$"{contact.Source} / Last seen at {Clock(contact.At)}";
            }
            PaintLabels();
            if (!play.Boxing) return;
            var origin=ToHud(play.DragStart);
            var start=Vector2.Min(origin,mouse);
            var endBox=Vector2.Max(origin,mouse);
            var box=Rect.MinMaxRect(start.x,start.y,endBox.x,endBox.y);
            Paint(box,Fade(ice,.18f));
            Border(box,ink);
            Border(new Rect(box.x+1,box.y+1,box.width-2,box.height-2),ice);
        }

        bool Roof(Structure b,out Vector2 top) =>
            Project(b.Center.World(Game.Map.Natural(b.Center)+b.Height),out top);

        // What the command post knows about who is in a building: its own
        // garrisons from roll calls, the other side's only from sightings.
        (int side,int held,int age) Known(Structure b)
        {
            int held=0;
            foreach (var g in Game.Groups)
                if (g.Garrison==b.Id && !g.Safe && g.ReportedAt>=0) held+=g.Held;
            if (held>0) return (1,held,0);
            int age=int.MaxValue;
            foreach (var c in play.Picture.Values)
                if (b.Contains(c.Position,.5f)) age=Mathf.Min(age,Game.Ticks-c.At);
            return age<int.MaxValue ? (-1,0,age) : (0,0,0);
        }

        readonly Dictionary<int,(int key,string text)> structureLines=new Dictionary<int,(int,string)>();
        string StructureStatus(Structure b,(int side,int held,int age) known)
        {
            int seconds=Mathf.RoundToInt(known.age*Skirmish.Step/5)*5;
            int key=((((known.side+1)*64+known.held)*4+b.Fortification)*21+Mathf.RoundToInt(b.Integrity*20))*200+Mathf.Min(seconds,199);
            if (structureLines.TryGetValue(b.Id,out var line) && line.key==key) return line.text;
            string state=known.side>0 ? $"{known.held}/{b.Capacity} held" : known.side<0 ? $"Enemy, {Mathf.Max(5,seconds)}s ago" : $"Empty, {b.Capacity} posts";
            string works=b.Fortification==Structure.Fortified ? ", bunker" : b.Fortification==1 ? ", sandbags" : "";
            string text=state+works+(b.Damaged ? $", {Mathf.RoundToInt(b.Integrity*100)}% left" : "");
            structureLines[b.Id]=(key,text);
            return text;
        }

        // A compact chart mark for the distant view: holder colour, people
        // inside, one pip per level of fortification and a bar for damage.
        void Badge(Vector2 p,Structure b,int side,int held)
        {
            var tint=side>0?unitBlue:side<0?accent:quiet;
            float width=side==0?22:36;
            var r=new Rect(p.x-width*.5f,p.y-10,width,19);
            if (!Clear(r)) { Dot(p,8,ink); Dot(p,5,tint); return; }
            reserved.Add(r);
            bool over=Hitbox(r,Action.Structure,null,b.Id);
            if (over) hint=b.Name+" / "+StructureStatus(b,Known(b));
            Paint(r,over?raised:Fade(ink,side==0?.72f:1));
            Block(r.x,r.y,2,r.height,tint);
            Icon(30,r.x+4,r.y+2,14,tint);
            if (side!=0) Code(side>0?Number(held):"!",r.x+27,r.y+9,white,11,Align.Center);
            for (int i=0;i<b.Fortification;i++) Block(r.x+4+i*7,r.yMax-4,5,2,amber);
            if (b.Damaged) Block(r.x+2,r.yMax-1,(r.width-2)*b.Integrity,1,accent);
        }

        string StructureHint(Structure b)
        {
            var g=play.First;
            string act=g==null ? "Select infantry, then right-click to hold" :
                g.Role==Role.Engineer && (b.Fortification<Structure.Fortified || b.Damaged) ?
                    (b.Damaged ? "Right-click to repair and fortify" : "Right-click to fortify")+$" / {Structure.Price} supplies" :
                "Right-click to hold";
            return b.Name+" / "+StructureStatus(b,Known(b))+" / "+act;
        }

        void Tag(string text,Vector2 position,Color32 color,int size)
        {
            float width=Length(text,size,Type.Heavy)+18;
            var r=new Rect(position.x-width*.5f,position.y-size*.82f,width,size*1.66f);
            Paint(r,ink);
            Text(text,position.x,position.y,size,color,Type.Heavy,Align.Center);
        }

        void Tooltip(string text)
        {
            float length=Length(text,15,Type.Heavy)+24;
            Tag(text,new Vector2(Mathf.Clamp(mouse.x,length*.5f+6,w-length*.5f-6),mouse.y<107?mouse.y+38:mouse.y-32),paper,15);
        }

        // Messages sit centred over the field, above the unit card.
        void Toast(string text) => Tag(text,new Vector2((w-Side)*.5f,card.width>0?card.y-26:h-40),paper,16);

        void Placement()
        {
            var plan=play.Plan;
            string text=play.Mode==Tool.Rally?"Place rally marker":
                plan.Line?"Drag to lay "+plan.Name.ToLowerInvariant():"Place "+plan.Name.ToLowerInvariant();
            Color32 tint=amber;
            if (!play.OverHud && (play.Mode!=Tool.Build || !plan.Line || play.Dragging))
            {
                if (play.Invalid!=null) { text=play.Invalid; tint=accent; }
                else if(play.Mode==Tool.Build && plan.Line)
                {
                    int length=Mathf.CeilToInt(Vector2.Distance(play.WorldMouse,play.DigFrom));
                    text=$"{length} m   /   {Skirmish.Price(play.Construction,length)} supplies";
                }
                else if (play.Mode==Tool.Build)
                    text+=$"   /   {plan.Cost} supplies"+(plan.Staff>0?$"   {plan.Staff} people":"");
            }
            Tag(text+"    [Esc]",new Vector2((w-Side)*.5f,card.width>0?card.y-26:h-40),tint,16);
        }
    }
}
