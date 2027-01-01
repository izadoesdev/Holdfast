using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // From the report back to a place of the battle, and to the minutes around what happened there.
    internal sealed class Review
    {
        // The look begins so many seconds before it and rests so many after. The battle runs so many times faster than it did.
        const int Before=60, After=10, Pace=8, Second=Production.TicksPerSecond;
        // What happened at a tick stays marked for as long as the look goes on after it.
        internal float Fresh(int tick) => Tick<tick ? 0 : Mathf.Clamp01(1-(Tick-tick)/(After*Second));

        // The handover it is about, or none where nothing turned the battle.
        internal readonly int Which;
        internal readonly Vector2 At;
        internal readonly int Moment;
        internal readonly Skirmish Battle;
        // The moment on show, and the one it stops at.
        internal float Tick { get; private set; }
        float until;
        internal bool Playing { get; private set; }
        // The lens is on its way back to the camp.
        internal bool Over;

        // What the film calls the place and what happened there, for a moment that is no handover.
        internal readonly (string place,string line)? Told;

        internal Review(int which,Vector2 at,int moment,Skirmish battle,bool playing,(string,string)? told=null)
        {
            Told=told;
            (Which,At,Moment,Battle)=(which,at,moment,battle);
            if (playing) Rewind();
            else Tick=until=moment;
        }

        void Rewind() => (Tick,until,Playing)=(Mathf.Max(0,Moment-Before*Second),Mathf.Min(Battle.Ticks,Moment+After*Second),true);

        internal void Toggle()
        {
            if (Playing) Playing=false;
            else if (Tick<until) Playing=true;
            else Rewind();
        }

        internal void Seek(int tick) => (Tick,until,Playing)=(Mathf.Clamp(tick,0,Battle.Ticks),Battle.Ticks,false);

        internal void Run(float seconds)
        {
            if (!Playing) return;
            Tick=Mathf.Min(until,Tick+seconds*Pace*Second);
            Playing=Tick<until;
        }
    }

    public sealed partial class FieldGame
    {
        internal Review Review { get; private set; }
        // The lens has arrived over the field, and the player steers it there.
        internal bool Reviewing => Menu==Panel.Report && (OnCourse && !Filming || Review is { Over:false } && way<=0);

        void LookBack(int which)
        {
            if (Report==null) return;
            var battle=film?.Record ?? Game;
            if (CanWatch && battle.Winner==0) { WatchTurn(which); return; }
            if (which==BattleReport.ByFight && Report.Fight is { } fight)
            {
                var spot=fight.dearest.At;
                LookAt(new Review(-1,spot,fight.tick,battle,MenuMotion,(BattleFilm.PlaceName(battle,spot),"The fight that turned it")));
                return;
            }
            var town=Game.Map.Layout.towns[Report.Town];
            var (at,moment)=which<0 ? (new Vector2(town.x,town.y),battle.Ticks) : (Report.Handovers[which].At,Report.Handovers[which].Tick);
            LookAt(new Review(which,at,moment,battle,MenuMotion));
        }

        void LookAt(Review review)
        {
            var at=review.At;
            Review=review;
            hurry=!MenuMotion;
            Rig.Halt();
            // A town fills the picture above the course of the battle.
            var view=hud.ReviewFrame;
            float span=2*Town.SearchRadius/view.height;
            if (way<1) { Rig.Locate(at,view,zoom:span); return; }
            // The lens is with the camp, so where it comes out over the field can change unseen.
            Rig.Restore(at,span,Rig.Bearing);
            Rig.Locate(at,view,immediate:true);
        }

        void EndReview()
        {
            Review.Over=true;
            hurry=!MenuMotion;
            Rig.Halt();
        }
    }

    // The report steps aside for the field. The course of the battle stays where it is, and its white line now stands at
    // the moment on show.
    public sealed partial class FieldHud
    {
        internal Rect ReviewFrame => Rect.MinMaxRect(0,1-ReviewTop/h,1,1);
        float ReviewHeight => Mathf.Max(CourseHeight,2*DeskPad+3*(SignSize.y+Gap)+PlayHeight);
        float ReviewTop => h-Edge-ReviewHeight;
        // By day the ground steps back behind the signs by this much. At night it is dark enough by itself.
        const float Veiling=.4f;

        (Review review,string place,string line) account;
        // What stands in the corner of the picture.
        Rect words;
        (int own,int known,int hidden) around;
        readonly List<(Section team,Trace trace,Vector2 at)> stood=new();
        readonly List<Rect> plated=new();

        void Reviewed(Review review)
        {
            if (account.review!=review) account=Account(review);
            float size=Tall(Letters.Title),below=Edge+size+22;
            words=new Rect(0,0,Edge+Mathf.Max(Length(account.place,Letters.Title,Type.Heavy),Length(account.line,Letters.Head)),below+Tall(Letters.Head)*.5f);
            Dusk(0,0,640,270,.7f);
            Minute(review);
            Text(account.place,Edge,Edge+size*.5f,Letters.Title,white,Type.Heavy);
            Text(account.line,Edge,below,Letters.Head,white);

            float width=DeskAcross;
            var desk=new Rect(w-Edge-width,ReviewTop,width,ReviewHeight);
            PanelPlate(desk,FieldHud.desk);
            // The signs in the picture, by what headquarters knew of them, and how many there are of each.
            float y=desk.y+DeskPad;
            string ours=Game.Rules.Pairs ? "on your side" : "yours";
            Row(around.own,ours,ours,friendlyMark,rim);
            Row(around.known,"enemy on your map","enemies on your map",enemyMark,rim);
            Row(around.hidden,"enemy not on your map","enemies not on your map",Fade(enemyMark,.5f),enemyMark);
            var press=new Rect(desk.x+DeskPad,desk.yMax-DeskPad-PlayHeight,(width-2*DeskPad-Gap)*.5f,PlayHeight);
            Button(press,review.Playing ? waysBack[0] : "Play",Action.Pause,key:play.Prefs.Keys.Label(Action.Pause));
            press.x=press.xMax+Gap;
            Button(press,waysBack[1],Action.Back,true,key:"Enter");
            CoursePlate();

            void Row(int count,string one,string many,Color32 face,Color32 edge)
            {
                var size=SignSize;
                float column=size.x+28,x=desk.x+DeskPad,middle=y+PlateHeight*.5f*SignUnit;
                Badge(new Rect(x,y,size.x,size.y),Profile.Roster[(int)Role.Line].Sign,null,face,edge);
                if (play.Reviewing) Text(Number(count),x+column,middle,Letters.Body,white,Type.Heavy,Align.Right);
                Text(count==1 ? one : many,x+column+Gap,middle,Letters.Body,white);
                y+=size.y+Gap;
            }
        }

        // What the page calls the place, and what happened there.
        (Review,string,string) Account(Review review)
        {
            if (review.Told is { } told) return (review,told.place,told.line);
            if (review.Which<0) return (review,Vale.Title(Game.Map.Layout.Id),Join("The end at ",Moment(review.Battle.Ticks)));
            var change=report.Handovers[review.Which];
            bool gained=change.Owner!=0;
            string story=change.What switch
            {
                Skirmish.Stake.Group => change.Owner>0 ? "It got home at " : "It was lost at ",
                Skirmish.Stake.Base => Join(Open(change.Owner),change.Owner==change.Side ? " retook it at " : " took it at "),
                Skirmish.Stake.Town when !Game.Rules.Towns => gained ? "The route opened at " : "The route was cut at ",
                _ => Join(Open(gained ? change.Owner : change.Before),gained ? " took it at " : " lost it at ")
            };
            return (review,PlaceOf(change),Join(story,Moment(change.Tick)));
        }

        // Who held the place at the moment on show, and since when.
        (int side,int tick) HeldAt(Review review)
        {
            if (review.Which<0) return (0,int.MinValue);
            var about=report.Handovers[review.Which];
            var held=(about.Side,int.MinValue);
            foreach (var change in review.Battle.Changes)
            {
                if (change.Tick>review.Tick) break;
                if ((change.What,change.Side,change.Index)==(about.What,about.Side,about.Index)) held=(change.Owner,change.Tick);
            }
            return held;
        }

        // The edge of the place in the colour of whoever held it. It flares up when that changes.
        void Reach(Review review)
        {
            var (side,since)=HeldAt(review);
            var tint=OwnerTint(side);
            float flare=review.Fresh(since);
            // An exit is one street of its town and has an edge of its own. Everything else is as wide as a town.
            var street=review.Which>=0 && report.Handovers[review.Which] is { What: Skirmish.Stake.Exit } exit ? Game.EastGate.Outline(exit.Index) : null;
            int spokes=street?.Count ?? 96;
            System.Span<Vector2> rim=stackalloc Vector2[spokes],inner=stackalloc Vector2[spokes];
            for (int i=0;i<spokes;i++)
            {
                var edge=street?[i] ?? review.At+RingOffset(i*24f/spokes).normalized*Town.SearchRadius;
                Foot(edge,out rim[i]);
                Foot(Vector2.Lerp(review.At,edge,.7f),out inner[i]);
            }
            for (int i=0,next=1;i<spokes && flare>0;i++,next=(i+1)%spokes)
                Fall(rim[i],rim[next],inner[next],inner[i],Fade(tint,.2f*flare));
            Stroke(rim,5+3*flare,Fade(ink,.6f),true);
            Stroke(rim,3+3*flare,tint,true);
        }

        bool Foot(Vector2 ground,out Vector2 at) => Place(ground.World(Game.Map.Elevation(ground)),out at);
        // The picture ends at the panels, and where a sign on this spot would reach behind the words in the corner.
        bool Spot(Vector2 ground,out Vector2 at) => Foot(ground,out at) && new Rect(0,0,w,ReviewTop).Contains(at) &&
            (at.x-SignSize.x*.5f>words.xMax || at.y-SignSize.y>words.yMax);
        // And so does a line that leaves it.
        bool Leaves(Vector2 from,ref Vector2 to)
        {
            if (to.y<=ReviewTop) return false;
            to=Vector2.Lerp(from,to,(ReviewTop-from.y)/(to.y-from.y));
            return true;
        }

        // The field at one moment: who stood where, who of the enemy was on the map, and who hit whom. Drawn once the lens is there.
        void Minute(Review review)
        {
            if (!play.Reviewing) return;
            stood.Clear();
            around=default;
            var battle=review.Battle;
            foreach (var force in battle.Armies)
                foreach (var team in battle.Teams(force.Side))
                {
                    if (!battle.TraceAt(team,review.Tick,out var trace) || !Spot(trace.At,out var at)) continue;
                    stood.Add((team,trace,at));
                    if (Game.Relative(force.Side)==1) ++around.own;
                    else if (trace.KnownTo(Game.Viewer)) ++around.known;
                    else ++around.hidden;
                }
            // A single deed has no ground that changes hands.
            if (review.Which>=0 || review.Told==null) Reach(review);
            foreach (var (team,_,at) in stood) Trail(battle,team,review.Tick,at);
            Hits(battle,review.Tick);
            // The nearest keep their places. A sign that would cover one of them goes above it.
            stood.Sort(static (a,b) => b.at.y.CompareTo(a.at.y));
            plated.Clear();
            foreach (var (team,trace,at) in stood) Mark(team,trace,at);
        }

        // The dark edge first, then the line.
        static readonly bool[] lineLayers={ true,false };

        // Where it came from within the last half minute, fainter the further back.
        void Trail(Skirmish battle,Section team,float tick,Vector2 at)
        {
            const int steps=15;
            var tint=OwnerTint(team.Side);
            foreach (bool shade in lineLayers)
            {
                var to=at;
                for (int i=1;i<=steps && battle.TraceAt(team,tick-i*Skirmish.TraceTicks,out var before) && Foot(before.At,out var from);i++)
                {
                    if ((from-to).sqrMagnitude<1) continue;
                    float left=1-i/(steps+1f);
                    bool gone=Leaves(to,ref from);
                    Stroke(from,to,shade ? 3.6f : 2,shade ? Fade(ink,.6f*left) : Fade(tint,left));
                    if (gone) break;
                    to=from;
                }
            }
        }

        // A hit shows for a moment, with the line it came along.
        void Hits(Skirmish battle,float tick)
        {
            const float lasting=6*Production.TicksPerSecond;
            var hits=report.Hits;
            int low=0,high=hits.Count;
            while (low<high)
            {
                int middle=(low+high)/2;
                if (hits[middle].Tick<tick-lasting) low=middle+1;
                else high=middle;
            }
            for (;low<hits.Count && hits[low].Tick<=tick;low++)
            {
                var hit=hits[low];
                // A hull that was destroyed stood there until just before.
                if (!battle.TraceAt(battle.Teams(hit.On.side)[hit.On.unit],hit.Tick-1,out var on) || !Spot(on.At,out var to)) continue;
                float left=1-(tick-hit.Tick)/lasting;
                if (hit.By.unit>=0 && battle.TraceAt(battle.Teams(hit.By.side)[hit.By.unit],hit.Tick,out var by) && Foot(by.At,out var from))
                {
                    Leaves(to,ref from);
                    Stroke(from,to,3.6f,Fade(ink,.6f*left));
                    Stroke(from,to,2,Fade(OwnerTint(hit.By.side),left));
                }
                Sign(hit.Hull ? "burst" : "dead",to,hit.Hull ? Signs.Large : Signs.Small,Fade(white,left));
            }
        }

        void Mark(Section team,in Trace trace,Vector2 at)
        {
            bool own=Game.Relative(team.Side)==1,hidden=!own && !trace.KnownTo(Game.Viewer);
            var plate=CounterBody(at-Vector2.up*SignSize.y*.5f);
            plated.Add(plate=Snap(Above(plate,plated)));
            var tint=OwnerTint(team.Side);
            // An enemy nobody had reported is only an outline.
            bool squad=team.Stats.Human;
            Badge(plate,team.Stats.Sign,squad ? Number(trace.Fit) : null,hidden ? Fade(tint,.6f) : tint,hidden ? tint : rim,
                whole:squad ? (float)trace.Fit/Mathf.Max(1,team.People.Length) : 1);
            if (hover.action==Action.Ground && plate.Contains(mouse))
                hint=team.Stats.Human ? Join(own ? team.Call : team.Stats.OrderName(team.Equipment)," · ",Phrase("{0} fit",trace.Fit)) :
                    own ? team.Call : team.Stats.OrderName(team.Equipment);
        }

        internal static Rect Above(Rect sign,List<Rect> placed)
        {
            for (int i=0;i<placed.Count;i++)
            {
                // Only ever upwards. A sign right above another can round back across its edge.
                float y=placed[i].y-sign.height;
                if (y<sign.y && placed[i].Overlaps(sign)) (sign.y,i)=(y,-1);
            }
            return sign;
        }

        float ReplayWidth(string text) => Length(text,Letters.Body,Type.Heavy)+24;

        void SeekProgress()
        {
            var track=new Rect(Edge,h-Edge-ControlHeight,w-Edge*2,ControlHeight);
            PanelPlate(track,desk);
            int goal=play.SeekGoal;
            Text(Join("Finding ",Moment(goal)),track.x+Gap,track.center.y,Letters.Body,paper);
            if (play.ShowProgress) Block(track.x,track.yMax-3,(track.width-120)*play.SeekTick/Mathf.Max(1,goal),3,friendlyMark);
            Button(new Rect(track.xMax-120,track.y,120,track.height),"Cancel",Action.Back,true,key:"Esc");
        }

        void Playback()
        {
            float x=Edge,y=h-Edge-ControlHeight,right=w-Edge;
            var strip=new Rect(x,y-44,right-x,44+ControlHeight);
            PanelPlate(strip,desk);
            hours=new Rect(x+16,strip.y+4,strip.width-32,36);
            float axis=hours.center.y;
            float At(int tick)=>hours.x+hours.width*tick/Mathf.Max(1,report.End);
            int current=play.Scrubbing ? TickAt(play.Pointer) : play.Seeking ? play.SeekGoal : Game.Ticks;
            Block(hours.x,axis-1,hours.width,2,steel);
            Block(hours.x,axis-1,At(current)-hours.x,2,friendlyMark);
            Hitbox(hours,Action.Moment,Moment(TickAt(play.Pointer)));
            // The exact time stays on the axis. The list also reaches coincident events.
            for (int i=0;i<report.Marks.Count;i++)
            {
                var mark=report.Marks[i];
                var point=new Vector2(At(mark.tick),axis+(mark.lost ? 8 : -8));
                var tint=mark.side==0 ? paper : OwnerTint(mark.side);
                if (mark.lost)
                {
                    Stroke(point-new Vector2(4,4),point+new Vector2(4,4),2,tint);
                    Stroke(point-new Vector2(-4,4),point+new Vector2(-4,4),2,tint);
                }
                else Dot(point,10,tint);
                if (Hitbox(new Rect(point.x-7,point.y-8,14,16),Action.ReplayMark,EventName(i),i)) Border(new Rect(point.x-7,point.y-7,14,14),white);
            }
            Dot(new Vector2(At(current),axis),12,white);
            if (play.Seeking && !play.OnCourse) { SeekProgress(); return; }
            if (play.ShowProgress) Block(hours.x,hours.yMax,hours.width*play.SeekTick/Mathf.Max(1,play.SeekGoal),3,friendlyMark);
            float button=ReplayWidth("Restart"),rates=Mathf.Max(212,Tall(Letters.Body)*13);
            Button(new Rect(x,y,button,ControlHeight),play.Paused ? current==report.End ? "Restart" : "Play" : "Pause",Action.Pause);
            x+=button+Gap;
            RateOptions(new Rect(x,y,rates,ControlHeight));
            x+=rates+Gap;
            Rect Last(float width)
            {
                right-=width+Gap;
                return new Rect(right+Gap,y,width,ControlHeight);
            }
            Button(Last(ReplayWidth("Report")),play.Seeking ? "Cancel" : "Report",Action.Back,true);
            Button(Last(ReplayWidth("Both sides")),play.BothSides ? "Both sides" : "My view",Action.ReplayView);
            if (!play.WarReplay)
                Button(Last(ReplayWidth("Fight from here")),"Fight from here",play.CanFight ? Action.FightFromHere : Action.Block);
            if (report.Marks.Count>0) ReplayEvents(Last(ReplayWidth("Losses & towns")));
            Text(Join(Moment(current)," / ",Moment(report.End)),(x+right)/2,y+ControlHeight/2,Letters.Body,white,Type.Heavy,Align.Center,max:right-x);
        }

        string EventName(int id)
        {
            var mark=report.Marks[id];
            if (mark.lost)
            {
                return Join(mark.name," lost · ",mark.cause ?? "Cause unknown");
            }
            string owner=mark.side==0 ? "Neutral" : mark.side==Game.Viewer ? "You" : Game.Rules.ArmyName(mark.side);
            return Join(mark.name," · ",owner);
        }

        void ReplayEvents(Rect button)
        {
            bool open=play.ReplayPage>=0;
            string title=button.width>=ReplayWidth("Losses & towns") ? "Losses & towns" : "Events";
            Button(button,open ? "Hide list" : title,Action.ReplayList,id:open ? -1 : 0);
            if (open) ReplayList(button);
        }

        void ReplayList(Rect button)
        {
            int count=report.Marks.Count;
            float pitch=ControlHeight,foot=button.y-(play.OnCourse ? 48 : Gap);
            float top=play.OnCourse ? Edge : Edge+Tall(Letters.Title)+50+Tall(Letters.Head);
            int lines=Mathf.Min(count,Mathf.Clamp((int)((foot-top)/pitch)-1,1,8));
            int start=Mathf.Min(play.ReplayPage,(count-1)/lines*lines);
            float width=Mathf.Min(w-2*Edge,Mathf.Max(520,Tall(Letters.Body)*36));
            var box=new Rect(Mathf.Max(Edge,button.xMax-width),foot-lines*pitch,width,lines*pitch);
            if (count>lines) { box.y-=pitch; box.height+=pitch; }
            PanelPlate(box,desk);
            for (int row=0;row<lines && row+start<count;row++)
            {
                int id=start+row;
                var mark=report.Marks[id];
                var cell=new Rect(box.x,box.y+pitch*row,box.width,pitch);
                if (MenuHit(cell,Action.ReplayMark,id,EventName(id))) Paint(cell,raised);
                Text(Moment(mark.tick),cell.x+Gap,cell.center.y,Letters.Body,muted);
                float inset=Length(Moment(report.End),Letters.Body)+3*Gap;
                Text(EventName(id),cell.x+inset,cell.center.y,Letters.Body,mark.side==0 ? paper : OwnerTint(mark.side),Type.Heavy,max:cell.width-inset-Gap);
            }
            if (count<=lines) return;
            var prev=new Rect(box.x,box.yMax-pitch,box.width/3,pitch);
            Button(prev,"Earlier",start==0 ? Action.Block : Action.ReplayList,id:Mathf.Max(0,start-lines));
            Text(Join(Number(start+1),"–",Number(Mathf.Min(start+lines,count)),Join(" / ",Number(count))),box.center.x,prev.center.y,Letters.Body,muted,align:Align.Center);
            prev.x=box.xMax-prev.width;
            Button(prev,"Later",start+lines>=count ? Action.Block : Action.ReplayList,id:start+lines);
        }
    }
}
