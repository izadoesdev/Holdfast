using UnityEngine;

namespace Siltline
{
    // The right column: the numbers, the small map, one row of picture tabs, and under the open one its tiles.
    public sealed partial class FieldHud
    {
        const string WithSquad="+ Infantry";

        // Where the pieces of the column stand. All depends on the window alone, so nothing moves while a page opens.
        internal readonly struct Column
        {
            // The longest page has twelve tiles, the last place of a low window holds the base and the flag.
            public const int Across=3, Rows=4;
            public readonly Rect Numbers,Map,Tabs;
            public readonly Vector2 Tile;
            // Too low for the map above the tiles: the tabs stand under the numbers, and the tiles cover the map while a page is open.
            public readonly bool Folds;
            readonly float gap,foot,row;

            public Column(Vector2 screen,float unit,float scale)
            {
                float width=Points(unit,304,268), x=screen.x-Edge-width, bottom=screen.y-Edge;
                float gutter=gap=Points(unit,4,4), tall=Points(unit,100,68);
                Numbers=new Rect(x,Edge,width,Points(unit,52,36));
                var tabs=new Rect(x,Numbers.yMax+gap,width,Points(unit,44,36));
                var map=new Rect(x,tabs.y,width,(width-2*CornerPad)*.8f+2*CornerPad);
                float Room(float top) => (bottom-top-gutter)/Rows-gutter;
                row=foot=Mathf.Max(36,32/scale);
                Folds=Room(map.yMax+tabs.height+2*gap+2*foot)<tall*.8f;
                if (Folds) { map.y=tabs.yMax+gap; foot=0; }
                else tabs.y=map.yMax+gap;
                (Tabs,Map)=(tabs,map);
                Tile=new Vector2((width-(Across+1)*gap)/Across,Mathf.Min(tall,Room(tabs.yMax+gap+2*foot)));
            }

            // Where there is no foot, the base and the flag take the last place of the last row.
            int Down(int tiles) => Mathf.Min(Rows,((Folds?tiles+1:tiles)+Across-1)/Across);
            public Rect Page(int tiles,bool kit=false) => new(Tabs.x,Tabs.yMax+gap,Tabs.width,Down(tiles)*(Tile.y+gap)+gap+foot+(kit?foot:0));
            // With a head, the row for the base and the way out stands above the tiles instead of under them.
            public Rect Slot(int index,bool head=false) => new(Tabs.x+gap+index%Across*(Tile.x+gap),Tabs.yMax+2*gap+(head?foot:0)+index/Across*(Tile.y+gap),Tile.x,Tile.y);
            public Rect Head => Folds ? new(Tabs.x-gap-Tabs.width,Tabs.y,Tabs.width,row) : new(Tabs.x+gap,Tabs.yMax+gap,Tabs.width-2*gap,row);
            public Rect Foot(int tiles,bool kit=false) => Folds ? Slot(Across*Down(tiles)-1) : new(Tabs.x+gap,Page(tiles,kit).yMax-foot,Tabs.width-2*gap,foot);
            public Rect Kits(int tiles,int index,bool head=false) => Folds ? new(Tabs.x-gap-Tabs.width,Slot(index).y,Tabs.width,row) :
                new(Tabs.x+gap,Page(tiles,true).yMax-(head?row:2*row),Tabs.width-2*gap,row);
        }

        internal Column column;
        internal Site DisplayedMuster { get; private set; }

        // The page of Air and support ends with the aircraft that circles. Neither it nor a squad in its carrier can be set down.
        int Tiles => Cards.Length+(Staging ? 0 : (SquadCard(Cards)<0?0:1)+(Tab==SupportTab?1:0));
        static int SquadCard(Choice[] cards) => System.Array.FindIndex(cards,
            static c=>c.Command==Action.Buy && Profile.Orders[c.Id].Family==Role.IFV);

        // Beside a site's own report the column has no map. On the large map the tabs stand over its keys, on
        // the same side, where they don't cover the own base.
        bool TabsHigh => Clinic!=null || InspectedJob!=null;
        internal Rect TabRow => ExpandedMap ? new Rect(Survey?column.Tabs.x:Edge,(Survey?SurveyKeys.y-Gap:h-(SupplyOpen?SurveyBottom+Gap:Edge))-column.Tabs.height,column.Tabs.width,column.Tabs.height) :
            TabsHigh ? new Rect(column.Tabs.x,column.Numbers.yMax+Gap,column.Tabs.width,column.Tabs.height) : column.Tabs;

        // Money for two squads, nobody on order and nothing being built, for half a minute: the number and the pages that spend it light up.
        const int IdleSeconds=30;
        int busyAt;
        bool Idle => Game.Ticks-busyAt>IdleSeconds*Production.TicksPerSecond;

        void NumbersPlate(Rect plate)
        {
            var f=Game.Own;
            var (price,staff,_)=f.RecruitOffer(Profile.Find(Role.Line),false);
            if (play.Watching || play.Training.Active || Game.Rules.Contest.Sandbox || f.Queue.Count+f.Works.Count>0 || Game.Ticks<busyAt ||
                Game.Supplies<2*price || Game.Personnel<2*staff) busyAt=Game.Ticks;
            var (hold,clock)=DeliveryTiming;
            bool units=play.Prefs.Roster.Enabled;
            Plate(plate,smoke,rim);
            // The tiles cover the map of a low window. Its sign brings it back.
            float first=0;
            if (column.Folds && ColumnOpen && !ExpandedMap)
            {
                first=plate.height;
                var map=new Rect(plate.x,plate.y,first,plate.height);
                Sign("chart",map.center,Signs.Middle,Hitbox(map,Action.Back,"Back to the map")?white:plain);
            }
            float cell=(plate.width-first)/4;
            bool Read(int n,Action action,string value,Color32 tint,string word,int id=0)
            {
                var box=new Rect(plate.x+first+n*cell,plate.y,cell,plate.height);
                if (LowView || play.Mode!=Tool.Select && action is not (Action.ToggleRoster or Action.LocateBase)) action=Action.Block;
                bool hot=Hitbox(box,action,id:id), open=action==Action.ToggleRoster && OpenPanel==action;
                Text(value,box.center.x,box.y+box.height*.36f,Letters.Head,tint,align:Align.Center);
                Text(Upper(word),box.center.x,box.yMax-box.height*.23f,Letters.Small,hot && action!=Action.Block?white:muted,align:Align.Center,max:cell-4);
                if (first>0 || n>0) Block(box.x,box.y+Gap,Hairline,box.height-2*Gap,rim);
                if (open) Underline(box);
                return hot;
            }
            float perMinute=60f/Mathf.Max(1,Game.Inbound.Interval);
            if (Read(0,Action.MapLayer,Number((int)Game.Supplies),Idle ? friendlyMark : white,"Supply",(int)MapLayer.Supply))
                hint=Join(Phrase("+{0} supplies a minute",Mathf.RoundToInt(f.NextSupplies*perMinute))," · Next truck brings ",Join(NextLoadText," · Click for the supply map"));
            if (Read(1,Action.Recruit,Number(Game.Personnel),white,"People"))
                hint=Join(Phrase("+{0} recruits a minute",Mathf.RoundToInt(f.NextRecruits*perMinute))," · Next truck brings ",Join(Number(f.NextRecruits),Phrase(" · Beds for {0}",f.Beds)));
            if (Read(2,units?Action.ToggleRoster:Action.LocateBase,Number(f.Count),white,"Units"))
                hint=Join(Phrase("{0} units in the field",f.Count),Phrase(" · {0} on order",f.Reserved),units?" · Click for the list":" · Click to go to the base");
            if (Read(3,Action.Delivery,hold==null?clock:"Held",white,"Convoy"))
                hint=Join(hold ?? Join("Next convoy · ",NextLoadText,Join(" · then another after ",TimeLabel.Seconds(Game.Inbound.FollowingGap))),
                    Game.Sites[0].Lost ? null : " · Click for the convoy");
            unitsButton=new Rect(plate.x+first+2*cell,plate.y,cell,plate.height);
        }

        // Base, Defence, Infantry, Vehicles, Support. End on the right edge at either scale.
        internal Rect TabCell(Rect row,int index)
        {
            float EdgeAt(int i) => i switch
            {
                0=>0, 1=>Points(44,36), 2=>Points(104,92), 3=>Points(168,148), 4=>Points(236,208), _=>row.width
            };
            float left=EdgeAt(index);
            return new Rect(row.x+left,row.y,EdgeAt(index+1)-left,row.height);
        }

        void PageTabs(Rect row)
        {
            Plate(row,smoke,rim);
            for (int i=0;i<tabs.Length;i++)
            {
                var cell=TabCell(row,i);
                bool open=OrdersOpen && i==Tab;
                bool hot=Hitbox(cell,Action.Tab,open?"Close":tabs[i].help,i,open?"Esc":Shortcut(i<2?Action.Build:Action.Recruit));
                var tint=open || hot ? white : Idle && i is InfantryTab or InfantryTab+1 ? friendlyMark : plain;
                if (i>0) Block(cell.x,cell.y+Gap,Hairline,cell.height-2*Gap,rim);
                Sign(tabs[i].icon,new Vector2(cell.center.x,cell.y+cell.height*.36f),Signs.Middle,tint);
                Text(tabs[i].title,cell.center.x,cell.yMax-cell.height*.22f,Letters.Small,tint,align:Align.Center,max:cell.width-2);
                if (open) Underline(cell);
            }
        }

        internal const int InfantryTab=2;
        int kitSlot;
        bool kitOpen;

        string KitKey(Profile unit) => $"Recruit.{dealt}.{unit.Family}";

        void ReadKits()
        {
            kitSlot=0;
            kitOpen=false;
            var infantry=recruitCards[InfantryTab];
            for (int i=0;i<infantry.Length;i++)
            {
                var model=Profile.Orders[infantry[i].Id];
                if (model.OtherKit!=null && SavedOptions.Read(KitKey(model),model.Guns)==model.OtherKit.Guns)
                    infantry[i]=new Choice(model.OtherKit);
            }
        }

        // A gun count opens its row. Either price sets the card without placing an order.
        internal void SelectKit(int id)
        {
            if (Tab!=InfantryTab) return;
            if (id<0)
            {
                int index=~id;
                kitOpen=index!=kitSlot || !kitOpen;
                kitSlot=index;
                return;
            }
            var model=Profile.Orders[id];
            if (model.OtherKit==null || Cards[kitSlot].Id!=model.OtherKit.OrderId) { kitOpen=false; return; }
            Cards[kitSlot]=new Choice(model);
            kitOpen=false;
            SavedOptions.Write(KitKey(model),model.Guns);
            SavedOptions.Save();
            if (Staging && play.Mode==Tool.Stage && play.StageUnit==model.OtherKit) play.Act(Action.StageUnit,id);
        }

        // A low window has it beside the column, over the field.
        bool KitBeside => OrdersOpen && Tab==InfantryTab && column.Folds && kitOpen;

        void KitRow(Rect row)
        {
            var model=Profile.Orders[Cards[kitSlot].Id];
            var army=dealt;
            if (column.Folds) Plate(row,smoke,rim);
            else Block(row.x,row.y,row.width,Hairline,rim);
            Hitbox(row,Action.Block);
            float wide=row.width/2;
            for (int i=1;i<=2;i++)
            {
                var option=model.Guns==i ? model : model.OtherKit;
                var cell=new Rect(row.x+(i-1)*wide,row.y,wide,row.height);
                bool hot=Hitbox(cell,Action.Kit,null,option.OrderId);
                if (hot && play.Prefs.Hints.Enabled) hint=Join(SquadWeapons(option,army),i==1?" · Take ground":" · Suppress infantry");
                var tint=hot || option==model ? white : plain;
                if (i==2) Block(cell.x,cell.y+Gap,Hairline,cell.height-2*Gap,rim);
                Text(i==1?"1 machine gun":"2 machine guns",cell.x+Gap,cell.center.y,Letters.Small,tint);
                if (option==model) Underline(cell);
                if (Staging) continue;
                string cost=Number(option.CostFor(army));
                float mark=Cell(Signs.Small), x=cell.xMax-Gap-Length(cost,Letters.Small);
                Sign("box",new Vector2(x-mark*.5f-1,cell.center.y),Signs.Small,tint);
                Text(cost,x,cell.center.y,Letters.Small,tint);
            }
        }

        void OrderPage(Rect page)
        {
            DisplayedMuster=Game.Own.Depot;
            ReadProduction();
            Plate(page,smoke,rim);
            Hitbox(page,Action.Block);
            if (Staging) { StagePage(); return; }
            // A full page of a low window has no place for it: the tab and Esc close it.
            if (!column.Folds || Tiles<Column.Across*Column.Rows) Sources(column.Foot(Tiles,Tab==InfantryTab));
            // Share scans across cards, never across HUD updates (even when paused).
            bool plans=Tab<2;
            if (plans)
            {
                System.Array.Clear(buildCounts,0,buildCounts.Length);
                foreach (var job in Game.WorksInProgress) ++buildCounts[(int)job.Type];
            }
            airThreat=!plans && GunshipReported(Game.OwnDesk,Game.Ticks);
            int squad=SquadCard(Cards);
            for (int i=0;i<Cards.Length;i++)
            {
                var slot=column.Slot(squad>=0 && i>squad ? i+1 : i);
                if (Cards[i].Command==Action.FieldPick) { FieldCard(slot,Skirmish.FieldJob.Of((FieldOp)Cards[i].Id),i); continue; }
                if (plans) { BuildCard(slot,(Works)Cards[i].Id,i); continue; }
                var unit=Profile.Orders[Cards[i].Id];
                RecruitCard(slot,unit,i);
                // The carrier's squad has the place after its own tile.
                if (i==squad) RecruitCard(column.Slot(i+1),unit,i,mounted:true);
            }
            if (Tab==InfantryTab && (!column.Folds || KitBeside)) KitRow(column.Kits(Tiles,kitSlot));
            if (Tab==SupportTab) AircraftTile(column.Slot(Tiles-1));
        }

        // Where new units come from, the orders that belong to no tile, the rally point and the way out.
        void Sources(Rect foot)
        {
            float side=Mathf.Max(36,32/Scale);
            // One line under the tiles, or two in the last place of a low window.
            bool two=foot.height>=2*side;
            var row=new Rect(foot.x,foot.yMax-side,foot.width,side);
            var head=two ? new Rect(foot.x,foot.y,foot.width,foot.height-side) : row;
            float right=row.xMax;
            void Key(string icon,Action action,string help,string key,bool lit)
            {
                var cell=new Rect(right-=side,row.y,side,side);
                bool hot=Hitbox(cell,action,help,shortcut:key);
                Sign(icon,cell.center,Signs.Small,hot || lit ? white : plain);
            }
            Key("close",Action.Back,"Close","Esc",false);
            Key("rally",Action.Rally,Game.HasRally?"Remove rally point":"Set rally point",Shortcut(Action.Rally),Game.HasRally);
            const int most=3;
            int others=0;
            foreach (var job in Game.Own.Queue) if (Apart(job)) ++others;
            int drawn=0;
            foreach (var job in Game.Own.Queue)
            {
                if (!Apart(job) || drawn==most) continue;
                bool stack=++drawn==most && others>most;
                right-=side;
                WaitingRefund(job,new Rect(right,row.y,side,side),stack?others-most+1:0);
            }
            if (DisplayedMuster is not { } here || !Musters(here)) return;
            int at=Game.Sites.IndexOf(here), next=at;
            do next=(next+1)%Game.Sites.Count; while (next!=at && !(Musters(Game.Sites[next]) && Game.CanSupplyTo(next)));
            float mark=Cell(Signs.Small), room=(two ? head.xMax : right)-head.x-side;
            var name=new Rect(head.x,head.y,Mathf.Min(room,mark+Length(BaseLabel(here),Letters.Small)+16),head.height);
            bool over=Hitbox(name,Action.LocateBase,Join(here.Name," · New units start here · Click to go there"),at);
            var tint=over ? white : plain;
            // In the narrowest column the name stands alone.
            float sign=mark+4;
            if (Length(BaseLabel(here),Letters.Small)>name.width-sign-8) sign=0;
            else Sign("hq",new Vector2(name.x+4+mark*.5f,name.center.y),Signs.Small,tint);
            Text(BaseLabel(here),name.x+4+sign,name.center.y,Letters.Small,tint,max:name.width-sign-8);
            var other=new Rect(name.xMax,head.y,side,head.height);
            bool only=next==at;
            bool turn=Hitbox(other,only || StationPending ? Action.Block : Action.Muster,null,next);
            if (turn) hint=only ? "You have no other base to send units from" : StationPending ? WaitingForHost :
                Join("Send new units out from ",Game.Sites[next].Name,Game.HasRally?" · Removes the rally point":null," · Units already ordered stay where they are");
            Sign("back",other.center,Signs.Small,only ? muted : turn ? white : plain,mirrored:true);

            // A truck on its way to a base, or a man for a clinic, has no tile of its own.
            bool Apart(Production job)
            {
                if (job.Fleet || job.Destination!=null || job.Request!=null) return true;
                // A queued kit still needs its refund button after the player switches the card.
                if (job.Stats.OtherKit is { } other)
                    foreach (var card in recruitCards[InfantryTab]) if (card.Id==other.OrderId) return true;
                return false;
            }
            static bool Musters(Site site) => site.Plan.Base && !site.Lost;
        }

        internal static bool GunshipReported(CommandPost desk,int tick)
        {
            foreach (var seen in desk.Contacts.Values)
                if (seen.Airborne && seen.Stats.Gunship && desk.IsContact(seen,tick)) return true;
            return false;
        }

        // The enemy flies: whoever can bring him down stands out on the page.
        bool airThreat;

        // The answer to the last press on a card, given in the frame of the press.
        (Action command,int id,bool ok,float at,Vector2 hand) answer;
        internal void Answer(Action command,int id,bool ok) => answer=(command,id,ok,FilmTime.Now,mouse);

        // The ticket comes up under the hand that has just bought. Until that hand moves, a second click buys a second one.
        bool Buying(Production job)
        {
            if ((mouse-answer.hand).sqrMagnitude>=Laws.Square(play.Prefs.Drag.Value/Scale)) answer.hand=Vector2.positiveInfinity;
            return answer.ok && answer.id==job.Stats.OrderId && answer.command==(job.Mounted?Action.BuyMounted:Action.Buy) && answer.hand.x<w;
        }

        readonly int[] buildCounts=new int[Blueprint.Catalog.Length];

        // What the team is for, the same word in every army. Its weapon is in the hover card.
        internal static string CardName(Profile unit,string name) => unit switch
        {
            { Family:Role.Engineer } => "Engineers",
            { AirLauncher:true } => "Air defence",
            _ => name
        };

        void BuildCard(Rect r,Works type,int index)
        {
            var plan=Blueprint.Of(type);
            var (result,conversion)=BuildQuote(plan);
            bool over=Hitbox(r,Action.Blueprint,null,(int)type);
            if (over && play.Prefs.Hints.Enabled) BuildHelp(plan,result,conversion,index);
            bool active=buildCounts[(int)type]>0 || play.Mode==Tool.Build && play.Construction==type;
            bool upgrade=plan.UpgradeOf!=null && play.Conversion?.Nest==true;
            int price=upgrade?plan.ConversionCost:plan.Cost, staff=upgrade?plan.ConversionStaff:plan.Staff;
            string name=upgrade?"Upgrade":plan.Name;
            var art=TileFace(r,Action.Blueprint,(int)type,over,active);
            if (plan.Ring) RingPortrait(art.center,Mathf.Min(art.width,art.height*1.25f));
            else TilePicture(PortraitIndex(plan.Picture,null),art,NameLift(r,name));
            TileWords(r,name,price==0?"FREE":plan.Line?Phrase("{0}/m",price):Price(price),price>Game.Supplies,staff,plan.Icon);
        }

        // What a squad lays by hand. The nearest who can do it goes, so nobody has to be selected first.
        void FieldCard(Rect r,Skirmish.FieldJob job,int index)
        {
            var order=FieldGame.OrderRow.Of(Action.FieldPick,(int)job.Op);
            var crew=play.CrewFor(job.Op,play.WorldMouse);
            int price=job.Price(Game.Own.Faction);
            bool over=Hitbox(r,Action.FieldPick,null,(int)job.Op);
            if (over && play.Prefs.Hints.Enabled)
                OrderHelp(job.Name,null,job.Help,crew==null ? play.FieldOrderBlock((int)job.Op) : crew==play.First ?
                    Join("Click the ground and ",crew.Call," does it") : "Click the ground and the nearest free squad does it",null,crew==null,key:OrderKey(index));
            var art=TileFace(r,Action.FieldPick,(int)job.Op,over,false);
            TilePicture(PortraitIndex(FieldPicture(job.Op),null),art,NameLift(r,job.Name));
            TileWords(r,job.Name,Price(price),price>Game.Supplies,0,order.Icon);
        }

        void RecruitCard(Rect r,Profile unit,int index,bool mounted=false)
        {
            var command=mounted?Action.BuyMounted:Action.Buy;
            var (_,_,_,price,staff)=RecruitQuote(unit,mounted:mounted);
            bool over=Hitbox(r,command,null,unit.OrderId);
            if (over && play.Prefs.Hints.Enabled) RecruitHelp(unit,index,mounted);
            UnitTile(r,unit,index,command,over,play.Craft==unit || airThreat && !mounted && Targets.Of(unit,dealt).Air==Effect.Full,Price(price),price>Game.Supplies,staff);
            // Its helipad has to be placed first.
            if (NeedsPad(unit)) Sign(Blueprint.Of(Works.Helipad).Icon,new Vector2(r.xMax-3-Cell(Signs.Small)*.5f,r.y+3+Cell(Signs.Small)*1.5f),Signs.Small,plain);
            var (first,count,last)=ManualOrders(unit,mounted:mounted);
            if (first!=null) TileTicket(r,first,count,last);
        }

        void UnitTile(Rect r,Profile unit,int index,Action command,bool over,bool active,string cost,bool dear=false,int staff=0)
        {
            bool mounted=command==Action.BuyMounted;
            string name=CardName(unit,unit.NameFor(dealt));
            if (mounted) name=Join(name," ",WithSquad);
            var art=TileFace(r,command,unit.OrderId,over,active);
            CardArt(art,unit,mounted,dealt,NameLift(r,name));
            TileWords(r,name,cost,dear,staff,unit.Sign);
            if (unit.OtherKit!=null)
            {
                // The arrow under the sign opens the choice at the foot of the page.
                float mark=Cell(Signs.Small), width=Mathf.Max(32/Scale,mark+6);
                var switcher=new Rect(r.xMax-width,r.y,width,Mathf.Max(32/Scale,2*mark+4));
                bool lit=Hitbox(switcher,Action.Kit,"One or two machine guns",~index) || index==kitSlot && (!column.Folds || kitOpen);
                Sign("down",new Vector2(r.xMax-3-mark*.5f,r.y+2+mark*1.5f),Signs.Small,lit?friendlyMark:plain);
            }
        }

        // The dark tile, lit by the hand, by the press and by what is under way. Returns the room for the picture.
        Rect TileFace(Rect r,Action command,int id,bool over,bool active)
        {
            float since=answer.command==command && answer.id==id ? FilmTime.Now-answer.at : float.PositiveInfinity;
            const float hold=.32f;
            float fresh=since<hold ? 1-since/hold : 0;
            Plate(r,over?tileHot:tileFace,active?rimLit:over?rim:tileRim);
            if (fresh>0) Paint(Grow(r,-1),Fade(white,.22f*fresh*fresh));
            float line=Tall(Letters.Small);
            var art=Rect.MinMaxRect(r.x+2,r.y+line*1.7f,r.xMax-2,r.yMax-line*1.5f);
            if (fresh>0 && !answer.ok) art.x+=Mathf.Sin(since*62)*4*fresh;
            return over ? Grow(art,2) : art;
        }

        // How far a picture stands above the foot of its room, so that a name in two lines doesn't lie on it.
        float NameLift(Rect r,string name) => NameBreak(Upper(name),r.width-8)<0 ? 0 : Tall(Letters.Small)*1.1f;

        // Four figures and a crew fit beside the sign only without the comma.
        string Price(int supplies) => Phrase("{0:0}",supplies);

        void TileWords(Rect r,string name,string cost,bool dear,int staff,string sign,int? people=null)
        {
            float mark=Cell(Signs.Small), y=r.y+2+mark*.5f, x=r.x+3, line=Tall(Letters.Small);
            void Figure(string icon,string value,bool low) => x=TileFigure(x,y,icon,value,low);
            if (cost=="FREE") { Text(cost,x+2,y,Letters.Small,white); x+=Length(cost,Letters.Small)+4; }
            else if (cost!=null) Figure("box",cost,dear);
            Shade(new Rect(r.x+1,r.yMax-line*2.2f,r.width-2,line*2.2f-Corner),Fade(ink,0),Fade(ink,.6f),true);
            if (staff>0) Figure("people",Number(staff),staff>(people??Game.Personnel));
            Sign(sign,new Vector2(r.xMax-3-mark*.5f,y),Signs.Small,plain);
            Name(name,r.center.x,r.yMax-4,white,r.width-8);
        }

        float TileFigure(float x,float y,string icon,string value,bool low)
        {
            float mark=Cell(Signs.Small);
            Sign(icon,new Vector2(x+mark*.5f,y),Signs.Small,low?shortfall:plain);
            Text(value,x+=mark+1,y,Letters.Small,low?shortfall:white);
            return x+Length(value,Letters.Small)+2;
        }

        void TileCost(Rect r,string cost,bool dear) => TileFigure(r.x+3,r.y+2+Cell(Signs.Small)*.5f,"box",cost,dear);

        // The open tab, the open list, the order that is on.
        void Underline(Rect cell) => Block(cell.x+6,cell.yMax-3,cell.width-12,2,friendlyMark);

        // Under way: a thin line at the foot, where the next one goes, the time with the number ordered, and a cross that takes
        // the last one back. A click on the rest chooses the place, for one after the other.
        void TileTicket(Rect r,Production first,int count,Production last)
        {
            Block(r.x+Corner,r.yMax-3,(r.width-2*Corner)*Mathf.Clamp01(ProductionProgress(first)),2,white);
            var send=last;
            foreach (var job in Game.Own.Queue)
                if (job.Stats==first.Stats && job.Mounted==first.Mounted && job.CanDirect && job.Arrival==null) { send=job; break; }
            string clock=ProductionClock(first), text=count>1 ? Join(Phrase("{0}× ",count),clock) : clock;
            float mark=Cell(Signs.Small), tall=Mathf.Max(Cell(Signs.Middle),32/Scale), place=ArrivalIcon(first)==null ? 0 : mark+8;
            float said=Length(text,Letters.Small,Type.Heavy)+10+tall;
            // Where it goes is said by the hand on it too. How many and how long is not.
            if (place+said>r.width-6) place=0;
            float wide=Mathf.Min(place+said,r.width-6);
            var chip=new Rect(r.x+3,r.center.y-tall*.5f+4,wide,tall);
            var go=new Rect(chip.x,chip.y,wide-tall,tall);
            var cross=new Rect(go.xMax,chip.y,tall,tall);
            bool live=!Buying(last), sends=live && Hitbox(go,Action.SendArrival,ArrivalHint(send),send.Ticket),
                drops=live && Hitbox(cross,Action.CancelProduction,RefundHint(last),last.Ticket);
            // The one bought last still wants a place.
            bool next=send==Game.Own.Queue[^1] && send.CanDirect && send.Arrival==null && !Game.HasRally;
            Plate(chip,smoke,sends || drops || next ? rimLit : rim);
            if (sends || drops) Paint(Grow(sends ? go : cross,-1),smokeHot);
            if (place>0) ArrivalSign(first,new Vector2(go.x+5+mark*.5f,go.center.y));
            Text(text,go.x+5+place,go.center.y,Letters.Small,white,Type.Heavy,max:go.width-place-5);
            Sign("close",cross.center,Signs.Small,drops ? white : muted);
        }

        // The aircraft on its way: the time, which sends it home, or opens its picture once it is there.
        void TileOrder(Rect r,string clock,float progress,Action command,int id,string help)
        {
            Block(r.x+Corner,r.yMax-3,(r.width-2*Corner)*Mathf.Clamp01(progress),2,white);
            float tall=Mathf.Max(Cell(Signs.Middle),32/Scale), wide=Mathf.Max(Length(clock,Letters.Small,Type.Heavy)+10,tall);
            var chip=new Rect(r.xMax-wide-3,r.center.y-tall*.5f+4,wide,tall);
            bool over=Hitbox(chip,command,help,id);
            Plate(chip,over?smokeHot:smoke,over?rimLit:rim);
            if (over && command!=Action.AirView) Sign("close",chip.center,Signs.Small,white);
            else Text(clock,chip.center.x,chip.center.y,Letters.Small,white,Type.Heavy,Align.Center);
        }

        // Height to width of a team's picture (Art/hud.py SQUAD_SIZE).
        const float TeamShape=.6f;

        void CardArt(Rect box,Profile unit,bool mounted,Faction army,float lift=0)
        {
            if (unit.Human || unit.Helicopter) { TeamArt(unit,box,army); return; }
            int picture=PortraitIndex(Picture(unit),army);
            if (!mounted) { TilePicture(picture,box,lift); return; }
            // The vehicle with the men it brings in front of it.
            box.yMax-=lift;
            TilePicture(picture,new Rect(box.x,box.y,box.width*.8f,box.height*.86f));
            var men=new Rect(0,0,box.width*.62f,box.height*.62f);
            men.position=box.max-men.size;
            TeamArt(Profile.Find(Role.Line),men,army);
        }

        // The room in which every picture of a tab has the same scale (Art/TileScales.csv).
        static float TileRoom(Rect box) => Mathf.Min(box.width,box.height*92/62f);

        // The whole team as it stands on the sheet of Art/hud.py teams(), its feet on the lower edge of the box.
        void TeamArt(Profile unit,Rect box,Faction army)
        {
            int cell=(int)army*layout.teams.Length+System.Array.IndexOf(layout.teams,unit.CardPose);
            var self=layout.teamBoxes[cell];
            float width=(float)sheetWidth/layout.teamColumns, height=(float)SheetHeight/layout.teamRows;
            float wide=layout.teamSpans[cell]*TileRoom(box), tall=wide*TeamShape*self.w/self.z;
            // Rotor blades end where the frame does.
            float seen=Mathf.Min(wide,box.width), share=seen/wide;
            Paint(new Rect(box.center.x-seen*.5f,box.yMax-tall,seen,tall),Color.white,
                new Rect((cell%layout.teamColumns+self.x+self.z*(1-share)*.5f)*width-256*sheetWidth,(cell/layout.teamColumns+self.y)*height,self.z*share*width,self.w*height));
        }

        // A picture without a scale of its own fills the frame.
        // It keeps its size above a longer name while there is headroom.
        void TilePicture(int picture,Rect box,float lift=0)
        {
            var at=layout.portraits[picture];
            float wide=layout.spans[picture]*TileRoom(box);
            if (wide==0) wide=Mathf.Min(box.width,box.height*at.z/at.w);
            float tall=wide*at.w/at.z, fit=Mathf.Min(1,(box.height-lift)/tall);
            (wide,tall)=(wide*fit,tall*fit);
            Paint(new Rect(box.center.x-wide*.5f,box.yMax-lift-tall,wide,tall),Color.white,new Rect(at.x,at.y,at.z,at.w));
        }
    }
}
