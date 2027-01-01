using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // The battle is over. The page answers in the order a player asks: did I win, why, and by how much.
    // The strip below shows when it was decided. What the place looks like now is left to the lens.
    public sealed partial class FieldHud
    {
        static readonly (string label,System.Func<BattleReport.Army,int> of,bool together)[] tallies=
        {
            ("Towns held",army=>army.Towns,true), ("Soldiers lost",army=>army.Lost,false),
            ("Vehicles lost",army=>army.Vehicles,false), ("Side or rear kills",army=>army.Flanked,false), ("Deliveries",army=>army.Trucks,false)
        };

        const string BestSoldier="Best soldier", BestVehicle="Best vehicle";
        static readonly string[] rowNames=tallies.Select(tally => tally.label).Append(BestSoldier).Append(BestVehicle).ToArray();
        // The buttons of the page, and those over the field.
        static readonly string[] waysOn={ "Main menu","New battle","Play again" }, waysBack={ "Pause","Back to the report" };

        BattleReport report;
        // Settled with the report: the sentence, who led each army, the parties from first to last by points,
        // and the order their lines are drawn in: the winner's on top, mine next below it.
        (string first,string second) verdict;
        string[] leaders;
        string opponentPlan,resultLine,outcome,fallen,wrecks,heading,turnPlace;
        int[] standing,lineOrder;
        readonly List<float> places=new();
        readonly Dictionary<(int,int),string> baseNames=new();

        void AfterAction()
        {
            if (report!=play.Report)
            {
                (report,verdict,leaders,standing,lineOrder)=(play.Report,default,null,null,null);
                if (report!=null)
                {
                    baseNames.Clear();
                    foreach (var change in report.Handovers)
                        if (change.What==Skirmish.Stake.Base) baseNames[(change.Side,change.Index)]=Game.Of(change.Side).Sites[change.Index].Name;
                    leaders=report.Armies.Select(Leader).ToArray();
                    var opponent=report.Armies.Where(a=>a.Leader!=null && Game.Rules.Hostile(Game.Viewer,a.Side))
                        .OrderByDescending(a=>a.Party==report.Winner).FirstOrDefault();
                    opponentPlan=opponent?.Plan;
                    var parties=report.Parties;
                    standing=Enumerable.Range(0,parties.Length).OrderByDescending(i=>Game.Score(parties[i]))
                        .ThenByDescending(i=>parties[i]==report.Winner).ToArray();
                    lineOrder=standing.Reverse().OrderBy(i=>parties[i]==report.Winner ? 2 : Game.Relative(parties[i])).ToArray();
                    verdict=Verdict();
                    ShowReport(0);
                    DescribeResult();
                    MusterRoll();
                }
            }
            if (play.Filming) { FilmPage(); return; }
            if (play.OnCourse || play.Seeking) { Playback(); return; }
            // Over the field the ground steps back behind the signs that tell of the battle.
            if (play.Review!=null) Paint(new Rect(0,0,w,h),Fade(ink,Veiling*Landscape.DaylightFactor*play.Aloft));
            if (play.Review is { Over:false } review) { Reviewed(review); return; }

            if (report==null) { Button(new Rect(Edge,Edge,200,PlayHeight),"Main menu",Action.Main,true); return; }
            if (ReportPage==0) { SummaryPage(); return; }
            if (ReportPage>0) { FullRoll(); return; }

            float width=DeskAcross,foot=PlayHeight+2*DeskPad;
            float table=TableHeight(h-2*Edge-foot-DeskPad);
            var panel=new Rect(w-Edge-width,h-Edge-foot-table,width,foot+table);
            Plate(panel,desk,rim);
            Standings(new Rect(panel.x+DeskPad,panel.y+DeskPad,width-2*DeskPad,table-DeskPad));
            Button(new Rect(panel.x+DeskPad,panel.yMax-DeskPad-PlayHeight,width-2*DeskPad,PlayHeight),"Back to the report",Action.ReportPage,true);
            Dusk(0,0,640,270,.7f);
            float room=panel.x-Edge-Gap;
            Text(verdict.first,Edge,Edge+20,Letters.Head,white,max:room);
            Text(verdict.second,Edge,Edge+52,Letters.Head,white,max:room);
            if (opponentPlan!=null) WrappedCopy(opponentPlan,room,Edge,Edge+80,paper,parts:true);
            CoursePlate();
            Decided();
        }

        // Zero is the film, negative is the table, positive pages are the roll.
        internal int ReportPage { get; private set; }
        internal void ShowReport(int page)
        {
            ReportPage=page;
            play.ReplayPage=-1;
            ResetMenuFocus();
        }

        void DescribeResult()
        {
            var map=Game.Map.Layout.Id;
            var label=play.WarBattle && play.War.Stage>0 && play.War.LastMap==map ? $"Battle {play.War.Stage} of {ShortWar.Stages.Count}" : Game.Rules.Contest.Title;
            heading=$"{Vale.Title(map)}    /    {label}".ToUpperInvariant();
            turnPlace=report.Fight is { } fight ? BattleFilm.PlaceName(Game,fight.dearest.At) :
                report.Turn<0 ? Vale.Title(map) : PlaceOf(report.Handovers[report.Turn]);
            var own=report.Armies.First(a=>a.Side==Game.Viewer);
            fallen=$"{own.Lost} fallen";
            wrecks=own.Vehicles==1 ? "1 vehicle lost" : $"{own.Vehicles} vehicles lost";
            var winner=report.Armies.First(a=>a.Party==report.Winner);
            outcome=resultLine=verdict.first;
            if (!Game.Rules.Towns || Game.Result==Ending.GaveUp) return;
            resultLine=$"{Number(winner.Score.Value)} points, {winner.Towns} of {Game.Towns.Count} towns";
            string who=!Game.Rules.Pairs && winner.Side!=Game.Viewer && winner.Leader!=null ? winner.Leader : Open(report.Winner);
            outcome=report.Sealed && report.Handovers[report.Turn].Owner==report.Winner
                ? $"{who} took {PlaceOf(report.Handovers[report.Turn])} with {Number(winner.Score.Value)} points."
                : $"{who} won with {resultLine}.";
        }

        bool SmallEnd => w<1080*bodyTall/ReadingBody || h<640*bodyTall/ReadingBody;
        internal Rect EndFrame => Rect.MinMaxRect(.05f,(SmallEnd ? 248 : 404)*bodyTall/ReadingBody/h,.95f,.92f);

        void SummaryPage()
        {
            bool won=Game.Relative(report.Winner)==1,war=play.WarBattle,lan=play.Lan.Active;
            var accent=won ? friendlyMark : enemyMark;
            float u=bodyTall/ReadingBody;
            bool small=SmallEnd;
            float edge=(small ? 20 : 52)*u,top=(small ? 26 : 46)*u,row=(small ? 40 : 52)*u;
            float foot=h-(small ? 16 : 40)*u-row,band=foot-(small ? 10 : 20)*u;
            float people=band-(small ? 76 : 120)*u,title=people-(small ? 54 : 88)*u;
            float baseline=title-(small ? 34 : 44)*u;
            var clear=Fade(dusk,0);
            Shade(new Rect(0,0,w,top*3),Fade(dusk,.82f),clear,true);
            Shade(new Rect(0,baseline-row*3,w,people-baseline+row*3),clear,Fade(dusk,.87f),true);
            Shade(new Rect(0,people,w,h-people),Fade(dusk,.87f),Fade(dusk,.94f),true);
            Dusk(edge+row*2,title,12*row,4*row,.62f);

            string map=Vale.Title(Game.Map.Layout.Id);
            void Link(string label,float x,float y,Action action,int id=0)
            {
                float width=Length(label,Letters.Body,Type.Heavy);
                if (MenuHit(new Rect(x-Gap,y-row/2,width+2*Gap,row),action,id))
                    Block(x,y+bodyTall*.8f,width,Hairline,white);
                Text(label,x,y,Letters.Body,paper,Type.Heavy);
            }
            if (!lan) Link(waysOn[0],w-edge-Length(waysOn[0],Letters.Body,Type.Heavy),top,Action.Main);
            string trouble=play.ReplayError ?? (play.Veterans?.Summary=="Veteran roster could not be saved" ? play.Veterans.Summary : null);
            if (trouble!=null)
            {
                Dusk(edge,top+row,w*.78f,row*1.5f);
                Text(trouble,edge,top+row,Letters.Body,white,Type.Heavy,max:w-2*edge);
            }

            Text(heading,edge,top,Letters.Small,white,Type.Heavy,spacing:u);
            int turn=report.TurnId;
            float filmWidth=(small ? 172 : 204)*u;
            var watch=new Rect(w-edge-filmWidth,title+(small ? 6 : 10)*u,filmWidth,row);
            float room=watch.x-edge*2;
            var link=new Rect(edge,baseline-bodyTall,room,people-baseline+bodyTall);
            bool hot=MenuHit(link,Action.Review,turn,report.Turned==null ? "Watch the end" : "Turning point");
            Text(won ? "VICTORY" : "DEFEAT",edge,baseline,Letters.Body,accent,Type.Heavy,spacing:u);
            float beside=edge+(won ? 98 : 88)*u;
            Block(beside,baseline,28*u,Hairline,accent);
            Text(Moment(report.End),beside+40*u,baseline,Letters.Small,white,Type.Heavy,spacing:u);
            Text(turnPlace,edge,title,Letters.Title,hot ? accent : white,Type.Heavy,max:room);
            Text(outcome,edge,title+(small ? 32 : 42)*u,Letters.Body,white,max:room);
            FilmOffer(watch);

            float nav=foot+row/2;
            Link("Battle details",edge,nav,Action.ReportPage,-1);
            if (roll.Count+fallenRows.Count>0) Link("Full roll",edge+row*3.2f,nav,Action.ReportPage,1);
            if (!lan && !war) Link(waysOn[1],edge+row*5.5f,nav,Action.Setup);
            float width=(small ? 182 : 244)*u;
            var next=new Rect(w-edge-width,foot,width,row);
            if (war) Button(next,play.War.Finished ? "War result" : "Next battle",Action.War,true);
            else Button(next,lan ? waysOn[0] : waysOn[2],lan ? Action.Main : Action.Confirm,true,key:"Enter");

            if (play.MenuMotion && play.MenuTime<3 && play.ReplayPage<0) return;
            Block(edge,people,w-2*edge,Hairline,fieldRule);
            Block(edge,band,w-2*edge,Hairline,fieldRule);
            bool empty=deeds.Count==0,list=play.CanWatch && report.Marks.Count>0,open=play.ReplayPage>=0;
            float widthLost=empty ? row*8 : (small ? 184 : 264)*u;
            var losses=new Rect(empty ? edge : w-edge-widthLost,people,widthLost,band-people);
            // The number of the fallen leads to them by face and name, the rest of the block to everything that was lost.
            var rest=losses;
            if (fallenRows.Count>0)
            {
                var dead=losses;
                if (empty) dead.width*=.6f;
                else dead.height=losses.height*.5f+(small ? 9 : 12)*u;
                if (empty) rest.xMin=dead.xMax;
                else rest.yMin=dead.yMax;
                if (MenuHit(dead,Action.ReportPage,1,"The fallen")) Paint(dead,fieldHover);
            }
            if (MenuHit(rest,list ? Action.ReplayList : Action.ReportPage,list && !open ? 0 : -1,list ? "Losses & towns" : "Battle details"))
                Paint(rest,fieldHover);
            string label=open ? "HIDE LIST" : "YOUR LOSSES";
            float y=losses.center.y;
            if (empty) Text(Join(label,"    ",Join(fallen,"   ·   ",wrecks)),edge,y,Letters.Body,paper,Type.Heavy);
            else
            {
                Deeds(new Rect(edge,people,losses.x-edge,band-people),small,u);
                float x=losses.x+row*.5f,dy=(small ? 18 : 23)*u;
                Block(losses.x,people+dy,Hairline,band-people-2*dy,fieldRule);
                Text(label,x,y-dy,Letters.Small,plain,Type.Heavy,spacing:u);
                Text(fallen,x,y,small ? Letters.Body : Letters.Head,white,Type.Heavy);
                Text(wrecks,x,y+dy,Letters.Body,plain);
            }
            if (list && open)
            {
                watch.y-=2*bodyTall; // Leave the film's chapter marks clear.
                ReplayList(watch);
            }
        }

        // A small window keeps its type readable, so there the words of the table and the buttons ask for more than usual.
        float NameRoom => Mathf.Max(RowName,Mathf.Ceil(Mathf.Max(Widest(rowNames,Letters.Body,Type.Book),Length(Game.Rules.Contest.ScoreName,Letters.Body))));
        float DeskAcross
        {
            get
            {
                int armies=report?.Armies.Length ?? 2;
                float beside=2*DeskPad+NameRoom+Gap,usual=armies>2 ? 124 : (DeskWidth-2*DeskPad-RowName-Gap)/armies;
                float page=w-2*Edge-Gap,column=usual;
                if (report!=null)
                {
                    // The course keeps two fifths of the page, and the room its title needs.
                    float most=(Mathf.Min(page*.6f,page-CourseTitleRoom)-beside)/armies,whole=ColumnRoom(true);
                    column=Mathf.Max(column,Mathf.Min(most,whole>most ? ColumnRoom(false) : whole));
                }
                return Mathf.Max(beside+armies*column,Mathf.Max(Abreast(waysOn),Abreast(waysBack)));
            }
        }

        float ColumnRoom(bool numbered) => Gap+2*ColumnPad+
            report.Armies.Max(army => Mathf.Max(WordRoom(army.Soldier,numbered),WordRoom(army.Vehicle,numbered)));

        // The shortest a record can be told: the last word of the name, the squad with or without its number, and each deed.
        float WordRoom(BattleReport.Record record,bool numbered)
        {
            if (record==null) return 0;
            string name=record.Actor.Name ?? record.Actor.Model,squad=record.Actor.Call;
            float widest=Mathf.Max(Widest(record.Deeds,Letters.Body,Type.Book),SpanLength(System.MemoryExtensions.AsSpan(name,name.LastIndexOf(' ')+1),Letters.Body,Type.Heavy));
            if (record.Actor.Name!=null)
                widest=Mathf.Max(widest,Length(numbered ? squad : Kind(squad),Letters.Body));
            return Mathf.Ceil(widest)+1;
        }
        // What kind of squad it was says more than its number.
        static string Kind(string squad) => char.IsDigit(squad[^1]) && squad.LastIndexOf(' ') is int number && number>0 ? squad.Substring(0,number) : squad;
        float Abreast(string[] buttons) => 2*DeskPad-Gap+buttons.Length*(Gap+Mathf.Ceil(Widest(buttons,Letters.Body,Type.Heavy))+12);
        float Widest(string[] texts,Letters size,Type type)
        {
            float widest=0;
            foreach (string text in texts) widest=Mathf.Max(widest,Length(text,size,type));
            return widest;
        }

        // Points need room for their curves, everything else that changed hands for one row. Without either only the mode is left.
        float CourseHeight => Game.Rules.Towns ? 226 : report?.Handovers.Count>0 ? 114 : ControlHeight;

        // One army each, or two that stand together.
        int PartySize => report.Armies.Length/report.Parties.Length;
        // The flags of a party stand at the end of its line.
        const float FlagWidth=22, FlagGap=4;
        float FlagRoom => Gap+(FlagWidth+FlagGap)*PartySize;

        string CourseTitle
        {
            get
            {
                string mode=Join(Vale.Title(Game.Map.Layout.Id)," · ",Game.Rules.Contest.Title);
                return Game.Rules.Towns ? Join(mode," · ",WonWith) : report.Handovers.Count>0 ? mode : Join(mode," · ",Moment(report.End));
            }
        }
        float CourseTitleRoom => Length(CourseTitle,Letters.Body)+DeskPad+Gap;

        // The course of the battle lies at the foot of the page, on the report and over the field.
        void CoursePlate()
        {
            bool points=Game.Rules.Towns,moved=report.Handovers.Count>0;
            float across=points || moved ? w-2*Edge-DeskAcross-Gap : CourseTitleRoom;
            var course=new Rect(Edge,h-Edge-CourseHeight,across,CourseHeight);
            PanelPlate(course,desk);
            Text(CourseTitle,course.x+DeskPad,course.y+ControlHeight/2,Letters.Body,muted,max:course.width-DeskPad-Gap+1);
            if (points || moved)
                Course(new Rect(course.x+DeskPad+Gap,course.yMax-74-(points ? 104 : 0),course.width-2*DeskPad-Gap-FlagRoom,points ? 104 : 0));
        }

        // What a battle for points was won with: the lead and the most towns.
        string WonWith => Join("won with ",Number(report.Armies[MatchRules.IndexOf(report.Winner)*PartySize].Towns)," of ",Phrase("{0} towns",Game.Towns.Count));

        // On the plate a shade is a colour of its own. Laid on thinly it would come out too bright.
        static Color32 Tone(Color32 tint,float share) => Color32.Lerp(ink,tint,share);

        string Moment(int tick) => TownTime(tick/Production.TicksPerSecond);

        // Where it was decided, with the sign the town had in the battle. It leads there.
        const float DecidedHeight=40;
        void Decided()
        {
            const float side=DecidedHeight,sign=16;
            float x=Edge,y=h-Edge-CourseHeight-Gap-side;
            if (play.ReplayError!=null) { Text(play.ReplayError,x,y+side/2,Letters.Body,enemyMark); return; }
            if (play.CanWatch)
            {
                float right=w-Edge-DeskAcross-Gap;
                int buttons=report.Marks.Count>0 ? 3 : 2;
                float cell=(right-x-(buttons-1)*Gap)/buttons;
                Rect Key(int i)=>new(x+i*(cell+Gap),y,cell,side);
                Button(Key(0),cell>=ReplayWidth("Watch battle") ? "Watch battle" : "Replay",Action.WatchBattle);
                string title=report.Turned==null ? "Watch the end" : "Turning point";
                Button(Key(1),cell>=ReplayWidth(title) ? title : report.Turned==null ? "End" : "Turn",Action.Review,id:report.TurnId);
                if (buttons==3) ReplayEvents(Key(2));
                return;
            }
            float letter=report.Turn>=0 && Game.Rules.Towns ? side : 0;
            bool ended=report.Turned is not { } turned || turned.tick==report.End;
            string action=ended ? "Watch the end" : "Watch how it turned";
            float link=Length(action,Letters.Body,Type.Heavy)+sign+Gap+24;
            float room=w-2*Edge-DeskAcross-Gap-letter-link-12;
            var tag=new Rect(x,y,letter+12+Mathf.Min(room,Length(turnPlace,Letters.Body,Type.Heavy))+link,side);
            PanelPlate(tag,desk);
            bool hot=Hitbox(tag,Action.Review,Join(action," · ",turnPlace),report.TurnId);
            if (hot) Paint(tag,raised);
            if (letter>0) TownSign(report.Town,new Vector2(x+side*.5f,y+side*.5f),Signs.Middle,report.Winner,play.ViewerAlliance);
            Text(turnPlace,x+letter+12,tag.center.y,Letters.Body,white,Type.Heavy,max:room);
            float start=tag.xMax-link+12;
            Sign("play",new Vector2(start+sign*.5f,tag.center.y),Signs.Middle,hot ? white : friendlyMark);
            Text(action,start+sign+Gap,tag.center.y,Letters.Body,hot ? white : friendlyMark,Type.Heavy);
        }

        // A pair acts as one, whichever of the two armies it was.
        string Who(int side) => Game.Relative(side)==1 ? Game.Rules.Pairs ? "your side" : "you" :
            Game.Rules.Parties>2 ? ArmyInSentence(Game.Rules,side) : "the enemy";

        string Open(int side) => Skirmish.Contest.Open(Who(side));

        (string,string) Verdict() => Game.Result==Ending.GaveUp ? (Join(Open(Game.Viewer)," gave up at ",Moment(report.End))+".",null) :
            Game.Rules.Contest.Story(Game,report,Who,Moment);

        // What changed hands, for the mouse.
        string Told(in BattleReport.Handover change)
        {
            bool gained=change.Owner!=0;
            return Join(PlaceOf(change),change.What switch
            {
                Skirmish.Stake.Exit => gained ? ", taken " : ", neutral ",
                Skirmish.Stake.Group => change.Owner>0 ? ", home " : ", lost ",
                Skirmish.Stake.Base => change.Owner==change.Side ? ", retaken " : Game.Relative(change.Side)==1 ? ", lost " : ", taken ",
                _ => Game.Rules.Towns ? gained ? ", taken " : ", lost " : gained ? ", route open " : ", route cut "
            },Moment(change.Tick));
        }

        string PlaceOf(in BattleReport.Handover change) => change.What switch
        {
            Skirmish.Stake.Exit => Game.EastGate.BlockName(change.Index),
            Skirmish.Stake.Group => Phrase("Group {0}",change.Index),
            Skirmish.Stake.Base => baseNames[(change.Side,change.Index)],
            _ => Game.Towns[change.Index].Name
        };

        string Leader(BattleReport.Army army)
        {
            int side=army.Side;
            if (side==Game.Viewer) return "You";
            if (play.Lan.Active)
            {
                var players=play.Lan.Seats.Where(seat=>seat.Side==side && !string.IsNullOrEmpty(seat.Name)).Select(seat=>seat.Name);
                if (players.Any()) return string.Join(", ",players);
            }
            return army.Leader ?? (Game.Rules.TeamCount==2 ? "Enemy" : Game.Rules.ArmyName(side));
        }

        // One table with a column for each army, the winner's lighter than the rest. Its pictures take what the lines leave.
        // A pair shares one block, and what it has together stands there once.
        const float TableHead=92, TallyRow=32, ColumnPad=Gap;
        float DeedRow => Mathf.Max(21,Tall(Letters.Body)+2);
        int FirstTally => Game.Rules.Towns ? 0 : 1;
        float bestSize;
        static int Lines(IEnumerable<BattleReport.Record> best,bool soldier=false) => best.Max(record=>record?.Deeds.Length+(soldier ? 2 : 1) ?? 0);

        // A battle in which nobody stood out leaves the row away.
        float TableHeight(float room)
        {
            // A soldier has one more line, for the squad.
            int men=Lines(report.Armies.Select(army=>army.Soldier),true),crews=Lines(report.Armies.Select(army=>army.Vehicle));
            int rows=(men>0 ? 1 : 0)+(crews>0 ? 1 : 0);
            float lines=TableHead+(tallies.Length-FirstTally)*TallyRow+(men+crews)*DeedRow+rows*2*Gap+Gap;
            bestSize=rows==0 ? 0 : Mathf.Clamp((room-lines)/rows,20,72);
            return DeskPad+lines+rows*bestSize;
        }

        void Standings(Rect table)
        {
            var armies=report.Armies;
            float nameRoom=NameRoom,left=table.x+nameRoom+Gap,pitch=(table.xMax-left+Gap)/armies.Length,inner=pitch-Gap-2*ColumnPad;
            float Column(int i) => left+i*pitch+ColumnPad;
            int size=PartySize;
            bool Partner(int i) => i%size!=0;
            for (int i=0;i<armies.Length;i++)
            {
                var army=armies[i];
                float x=Column(i);
                if (!Partner(i))
                {
                    bool won=army.Party==report.Winner;
                    var block=new Rect(x-ColumnPad,table.y,size*pitch-Gap,table.height);
                    Paint(block,Fade(white,won?.09f:.035f));
                    if (won) Block(block.x,block.y,block.width,2,OwnerTint(army.Side));
                }
                ArmyFlag(Game.Rules.FactionFor(army.Side),x,table.y+21,24);
                SeatName(leaders[i],x+32,table.y+21,inner-32,white);
                if (army.Plan!=null && new Rect(x,table.y,inner,42).Contains(mouse)) hint=army.Plan;
                if (Game.Rules.Towns && Partner(i)) continue;
                if (army.Score is int score)
                {
                    string value=Game.Rules.Contest.ScoreWord(score) ?? Number(score);
                    Text(value,x,table.y+58,Letters.Head,OwnerTint(army.Side),Type.Heavy);
                }
                else Text("–",x,table.y+60,Letters.Body,muted);
            }
            Text(Game.Rules.Contest.ScoreName,table.x,table.y+60,Letters.Body,muted,max:nameRoom);

            float y=table.y+TableHead;
            for (int row=FirstTally;row<tallies.Length;row++,y+=TallyRow)
            {
                Block(table.x,y,table.width,Hairline,Fade(fieldRule,.45f));
                Text(tallies[row].label,table.x,y+TallyRow*.5f,Letters.Body,muted,max:nameRoom);
                for (int i=0;i<armies.Length;i++)
                    if (!tallies[row].together || !Partner(i))
                        Text(Number(tallies[row].of(armies[i])),Column(i),y+TallyRow*.5f,Letters.Body,white,Type.Heavy);
            }
            Block(table.x,y,table.width,Hairline,Fade(fieldRule,.45f));
            y+=Gap;
            Best(BestSoldier,army=>army.Soldier,true);
            Best(BestVehicle,army=>army.Vehicle,false);

            void Best(string label,System.Func<BattleReport.Army,BattleReport.Record> of,bool soldier)
            {
                int lines=Lines(armies.Select(of),soldier);
                if (lines==0) return;
                Text(label,table.x,y+Gap+9,Letters.Body,muted,max:nameRoom);
                for (int i=0;i<armies.Length;i++)
                {
                    float x=Column(i),line=y+Gap+bestSize+DeedRow*.5f+2;
                    if (of(armies[i]) is not { } record) { Text("–",x,y+Gap+bestSize*.5f,Letters.Body,muted); continue; }
                    var actor=record.Actor;
                    var frame=new Rect(x,y+Gap,soldier?bestSize:inner,bestSize);
                    if (soldier) SoldierPicture(frame,actor.Equipment,(play.Film?.Record ?? Game).BattleEvents.Face(actor.Key),actor.Role,actor.Slot);
                    else Vehicle(frame,actor);
                    SeatName(Narrow(soldier ? actor.Name : actor.Model,Type.Heavy),x,line,inner,white);
                    string squad=soldier && Length(actor.Call,Letters.Body)>inner ? Kind(actor.Call) : actor.Call;
                    if (soldier) Text(Narrow(squad,Type.Book),x,line+=DeedRow,Letters.Body,muted,max:inner);
                    foreach (var deed in record.Deeds) Text(deed,x,line+=DeedRow,Letters.Body,paper,max:inner);
                    string more=record.Destroyed>0 ? Join("Destroyed  ",record.Targets) : null;
                    if (squad!=actor.Call) more=more==null ? actor.Call : Join(actor.Call," · ",more);
                    if (more!=null) Hitbox(frame,Action.Block,more);
                }
                y+=2*Gap+bestSize+lines*DeedRow;
            }
            // A narrow column keeps the last word: the surname, or what a weapon is called.
            string Narrow(string name,Type type) => Length(name,Letters.Body,type)>inner ? name.Substring(name.LastIndexOf(' ')+1) : name;
        }

        void Vehicle(Rect frame,BattleActor actor)
        {
            int slot=Picture(Profile.Roster[(int)actor.Role.Value]);
            Plate(frame,tileFace,tileRim);
            TilePicture(PortraitIndex(slot,actor.Equipment),Grow(frame,-2));
        }

        // The hours of the battle as they lie on the page, for the pointer that drags along them.
        Rect hours;
        internal int TickAt(Vector2 pointer) => Mathf.RoundToInt(Mathf.Clamp01((ToHud(pointer).x-hours.x)/hours.width)*report.End);

        // Everything that changed hands, under the curves of a battle for points. A white line stands where the battle turned,
        // or at the moment the field shows.
        void Course(Rect plot)
        {
            hours=plot;
            var review=play.Review is { Over:false } ? play.Review : null;
            int turn=report.Turned?.tick ?? 0;
            float X(float tick) => plot.x+plot.width*tick/Mathf.Max(1,report.End);
            if (review!=null) Hitbox(Rect.MinMaxRect(plot.x-Gap,plot.y-Gap,plot.xMax+Gap,plot.yMax+62),Action.Moment);
            // Nothing comes after a town that ended the battle, so the points have all of their colour then.
            if (Game.Rules.Towns) Race(plot,report.Sealed ? 0 : turn);
            Block(plot.x,plot.yMax,plot.width,Hairline,steel);
            if (report.Turned!=null && !Game.Rules.Towns) Block(X(turn),plot.yMax-1.5f,plot.xMax-X(turn),3,OwnerTint(report.Winner));
            bool marked=review!=null || report.Turned!=null;
            float mark=review?.Tick ?? turn;
            // Thinner than a pixel, a line falls between two of them and is gone.
            float thin=Mathf.Max(1.2f,Hairline);
            if (marked) Block(X(mark)-thin*.5f,plot.y,thin,plot.height+29,white);
            if (review!=null) Dot(new Vector2(X(mark),plot.y),13,white);

            // One sign for each handover, a town's in the shape of whoever gained it, and hollow where nobody did. Each leads to its place.
            const float press=34;
            float size=Mathf.Max(22,Tall(Letters.Body)+2);
            float row=plot.yMax+20;
            places.Clear();
            foreach (var change in report.Handovers) places.Add(X(change.Tick));
            float pitch=Mathf.Min(press,(plot.width+20)/Mathf.Max(1,places.Count));
            Spread(places,pitch,plot.x+size*.5f,plot.xMax+20);
            for (int i=0;i<places.Count;i++)
            {
                var change=report.Handovers[i];
                bool taken=change.Owner!=0;
                var owner=OwnerTint(taken ? change.Owner : change.Before);
                bool town=change.What==Skirmish.Stake.Town;
                var chip=new Rect(places[i]-size*.5f,row-size*.5f,size,size);
                var foot=new Vector2(X(change.Tick),plot.yMax+2);
                Stroke(stackalloc[] { foot+Vector2.down*5,foot,new Vector2(places[i],chip.y) },thin,owner);
                if (town) TownSign(change.Index,chip.center,Signs.Middle,change.Owner,play.ViewerAlliance);
                else
                {
                    Paint(chip,taken ? owner : ink);
                    if (!taken) Border(chip,owner,1.3f);
                    Sign(change.What switch { Skirmish.Stake.Exit=>"rally", Skirmish.Stake.Group=>"truck", _=>"hq" },chip.center,Signs.Small,taken ? ink : owner);
                }
                var action=review==null && play.CanWatch ? Action.ReplayTurn : Action.Review;
                bool hot=Hitbox(new Rect(places[i]-pitch*.5f,row-press*.5f,pitch,press),action,Join(Told(change)," · Click to see it"),i);
                if (hot || review?.Which==i) Border(Grow(chip,town ? 6 : 2),white,1.3f);
            }

            float axis=plot.yMax+50;
            // In the last second the white line stands at the end, and its time is said once.
            bool last=marked && mark>report.End-Production.TicksPerSecond;
            Text(Moment(0),plot.x,axis,Letters.Body,muted);
            Text(Moment(report.End),plot.xMax,axis,Letters.Body,last ? white : muted,last ? Type.Heavy : Type.Book,Align.Center);
            if (!marked || last) return;
            string now=Moment((int)mark);
            float reach=Length(now,Letters.Body,Type.Heavy)*.5f+Gap;
            Text(now,Mathf.Clamp(X(mark),plot.x+Length(Moment(0),Letters.Body)+reach,plot.xMax-Length(Moment(report.End),Letters.Body)*.5f-reach),
                axis,Letters.Body,white,Type.Heavy,Align.Center);
        }

        // How the points ran.
        void Race(Rect plot,int turn)
        {
            var curve=report.Curve;
            var parties=report.Parties;
            var final=curve[^1].scores;
            int winner=MatchRules.IndexOf(report.Winner),most=Mathf.Max(Game.Rules.TownTarget,final[standing[0]]);
            float end=Mathf.Max(1,report.End);
            float X(float tick) => plot.x+plot.width*tick/end;
            float Y(float score) => plot.yMax-plot.height*score/most;

            // The battle went on past the goal while nobody in front held the most towns.
            int goal=Game.Rules.TownTarget;
            if (most>goal+goal/20)
            {
                Block(plot.x,Y(goal),plot.width,Hairline,Fade(fieldRule,.45f));
                // Under its line, where the battle was young and the curves are still low.
                Text(Number(goal),plot.x,Y(goal)+Tall(Letters.Body)*.5f+2,Letters.Body,muted);
            }

            // The winner's lead from the turn on, over whoever was next.
            const int slices=120;
            int leg=1;
            (float own,float next) Lead(float tick)
            {
                while (leg<curve.Count-1 && curve[leg].tick<tick) ++leg;
                var (from,to)=(curve[leg-1],curve[leg]);
                float share=Mathf.InverseLerp(from.tick,to.tick,tick),next=0;
                for (int i=0;i<parties.Length;i++)
                    if (i!=winner) next=Mathf.Max(next,Mathf.Lerp(from.scores[i],to.scores[i],share));
                float own=Mathf.Lerp(from.scores[winner],to.scores[winner],share);
                return (Mathf.Max(own,next),next);
            }
            var tint=OwnerTint(report.Winner);
            float at=turn;
            var before=Lead(at);
            for (int i=1;i<=slices;i++)
            {
                float then=Mathf.Lerp(turn,end,i/(float)slices);
                var after=Lead(then);
                Quad(new Vector2(X(at),Y(before.own)),new Vector2(X(then),Y(after.own)),new Vector2(X(then),Y(after.next)),
                    new Vector2(X(at),Y(before.next)),Tone(tint,Mathf.Lerp(.1f,.34f,i/(float)slices)),default);
                (at,before)=(then,after);
            }

            // What came before the turn steps back, as far as the palest colour still stands 3 to 1 against the page.
            System.Span<Vector2> line=stackalloc Vector2[curve.Count];
            int bend=0;
            while (bend<curve.Count-1 && curve[bend+1].tick<=turn) ++bend;
            foreach (int i in lineOrder)
            {
                var own=OwnerTint(parties[i]);
                for (int k=0;k<curve.Count;k++) line[k]=new(X(curve[k].tick),Y(curve[k].scores[i]));
                Stroke(line[..(bend+1)],2.2f,Tone(own,.55f));
                Stroke(line[bend..],2.2f,own);
                Dot(new Vector2(plot.xMax,Y(final[i])),6.4f,own);
            }
            places.Clear();
            foreach (int i in standing) places.Add(Y(final[i]));
            Spread(places,FlagWidth*2/3+FlagGap,plot.y-8,plot.yMax);
            for (int i=0;i<places.Count;i++) PartyFlags(Game.Rules,parties[standing[i]],plot.xMax+10,places[i],FlagWidth);
        }

        static readonly List<(float sum,int count)> groups=new();

        // Moves neighbours apart that stand too close, each group around its own middle, and keeps all of them in the room.
        internal static void Spread(List<float> at,float pitch,float least,float most)
        {
            groups.Clear();
            for (int i=0;i<at.Count;i++)
            {
                // Without the room they take up themselves, neighbours may meet but not pass each other.
                float sum=at[i]-i*pitch;
                int count=1;
                while (groups.Count>0 && groups[^1].sum*count>=sum*groups[^1].count)
                {
                    sum+=groups[^1].sum;
                    count+=groups[^1].count;
                    groups.RemoveAt(groups.Count-1);
                }
                groups.Add((sum,count));
            }
            int next=0;
            foreach (var (sum,count) in groups)
                for (int last=next+count;next<last;next++)
                    at[next]=Mathf.Clamp(sum/count,least,most-(at.Count-1)*pitch)+next*pitch;
        }
    }
}
