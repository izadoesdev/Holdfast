using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        // Who was picked for the job. Without one, the nearest who can do it goes.
        Group fieldUnit;
        internal FieldOp FieldChoice { get; private set; }
        internal bool PlacingBridge => Mode==Tool.FieldPoint && FieldChoice==FieldOp.Bridge;
        internal bool PlacingRecon => Mode==Tool.FieldPoint && FieldChoice==FieldOp.Recon;
        internal Group FieldCrew => fieldUnit ?? CrewFor(FieldChoice,MissionPoint);
        internal bool CanFieldOrder => Selection.Count==1 && SelectedPerson<0 && Game.CanOrder(First) &&
            FieldHud.HasFieldOrders(Game,First);

        internal bool InfantryOnFoot
        {
            get
            {
                foreach (var unit in Selection)
                    if (unit.Stats.Human && unit.Riding==null && Game.CanDirect(unit)) return true;
                return false;
            }
        }

        // A mixed selection can change posture together, but cannot aim a point order together.
        internal bool CanOpenFieldOrders => (SelectedPerson<0 || Following) && InfantryOnFoot || CanFieldOrder && hud.HasFieldWork(First);

        // From the selection, or for what stands on the build pages from the whole army. Whoever is free goes first.
        internal Group CrewFor(FieldOp op,Vector2 at)
        {
            var crew=Nearest(Selection);
            return crew!=null || !FieldHud.OnBuildPage(op) ? crew : Nearest(Game.OwnGroups);

            Group Nearest(IReadOnlyList<Group> units)
            {
                Group best=null;
                (bool busy,float far) least=(true,float.PositiveInfinity);
                foreach (var g in units)
                {
                    if (!Game.CanOrder(g) || !Game.OffersField(g,op)) continue;
                    var cost=(g.Busy || g.EnRoute || g.UnderFire || g.Garrison>=0 || Game.Mines.Working(g) || Game.Engineering.Working(g) ||
                        Game.Deployed.Working(g),(g.Position-at).sqrMagnitude);
                    if (cost.CompareTo(least)<0) (best,least)=(g,cost);
                }
                return best;
            }
        }

        internal string FieldOrderBlock(int id)
        {
            if (CrewFor((FieldOp)id,WorldMouse)!=null) return null;
            if (FieldHud.OnBuildPage((FieldOp)id)) return "Needs a squad or engineers on foot";
            // Riding or a lost crew: name what is in the way.
            foreach (var g in Selection) if (Game.UnitError(g) is string why) return why;
            return "This unit cannot carry out that order";
        }

        internal const string WithdrawalSent=Receipt.WithdrawalSent;

        void StayLow()
        {
            var order=Order(new(Request.StayLow){Teams=Selection.FindAll(g=>Game.CanOrder(g) && g.Stats.Helicopter)});
            if (!order.Pending) Result(order.Error,order.Confirmation+order.Detail);
        }

        // Pressed once more, the men decide again.
        void SetTempo(Tempo tempo)
        {
            var infantry=Selection.FindAll(g=>Game.CanOrder(g) && g.Stats.Human);
            if (infantry.Count==0) { Result("Select infantry on foot",null); return; }
            if (infantry.TrueForAll(g=>Game.TempoOf(g)==tempo)) tempo=Tempo.Auto;
            Result(Order(new(Request.Tempo,value:(int)tempo){Teams=infantry}),null);
        }

        void Retreat()
        {
            OrderBatch withdrawals=null;
            int sent=0;
            string error=null;
            foreach (var unit in Selection)
            {
                if (!Game.CanOrder(unit)) continue;
                var receipt=Order(new(Request.Withdraw,unit),ref withdrawals);
                if (receipt.Ok) sent++;
                else error=receipt.Error;
            }
            if (sent==0) { Result(error ?? "Nobody here can take an order",null); return; }
            Cancel();
            if (withdrawals!=null)
            {
                AwaitBatch(withdrawals,withdrawals.Remaining,error,"order");
                withdrawals.Resolved+=answer=> { if (answer.Ok && error==null) messageValid=WithdrawalPending; };
                return;
            }
            string told=Selection.TrueForAll(static g=>g.Stats.Helicopter) ? Receipt.FlyingHome : WithdrawalSent;
            Result(null,error==null ? told : $"{told}  /  {sent} units  /  {error}");
            messageValid=WithdrawalPending;
        }

        bool WithdrawalPending() => Selection.Exists(static g=>g.Pending);

        void PlaceFieldOrder(Vector2 point) => PlaceFieldOrder(FieldCrew,FieldChoice,point);

        void AcceptFieldOffer(int id)
        {
            if (Mode!=Tool.Select || TargetPending || !CanFieldOrder || hud.TakeFieldOffer(id) is not { } job) return;
            if (First!=job.Crew || !Game.StillOffered(job)) { Notify(BattleOrder.Stale); return; }
            PlaceFieldOrder(job.Crew,job.Op,job.At);
        }

        void PlaceFieldOrder(Group crew,FieldOp op,Vector2 point)
        {
            if (crew==null) { Cancel(); return; }
            var error=Game.FieldOrder(crew,op,point,false);
            if (error!=null) { Result(error,null); return; }
            var receipt=Order(new(Request.Field,crew,(int)op){Point=point,Ticket=Game.FieldTicket(crew,op,point)});
            if (receipt.Pending) { AwaitTarget(receipt.Reply,point); return; }
            if (receipt.Ok) { Cancel(); Mark(point); }
            Result(receipt.Error,$"{(crew==First ? null : crew.Call+"  /  ")}{Skirmish.FieldJob.Of(op).Name}  /  {Game.Location(point)}");
        }
    }

    public sealed partial class FieldHud
    {
        Skirmish.FieldOffer? offer;
        Group checkedCrew;
        int checkAt,offerId;
        float showUntil;

        partial void ReadFieldOffer(Group g,ref bool reserve,ref bool offered)
        {
            reserve=Game.CanSuggest(g);
            if (!reserve || play.Mode!=Tool.Select || !play.CanFieldOrder || play.TargetPending || play.Minimal) return;

            // Keep one reported opportunity long enough to point at, even at 4x. Never move it under the pointer.
            if (checkedCrew!=g || Game.Ticks>=checkAt)
            {
                checkedCrew=g;
                checkAt=Game.Ticks+Production.TicksPerSecond;
                if (offer is not { } old || old.Crew!=g || FilmTime.Now>=showUntil && hover!=(Action.FieldOffer,offerId) ||
                    !Game.StillOffered(old))
                {
                    offer=hover==(Action.FieldOffer,offerId) ? null : Game.SuggestField(g);
                    if (offer.HasValue)
                    {
                        ++offerId;
                        showUntil=FilmTime.Now+Sighting.ReportLife*Skirmish.Step;
                    }
                }
            }
            offered=offer is { } job && job.Crew==g && job.Issued==g.Issued;
        }

        internal Skirmish.FieldOffer? TakeFieldOffer(int id)
        {
            if (id!=offerId) return null;
            var job=offer;
            offer=null;
            return job;
        }

        partial void FieldOfferCell(Rect cell)
        {
            if (offer is not { } job) return;
            var order=FieldGame.OrderRow.Of(Action.FieldPick,(int)job.Op);
            bool over=Hitbox(cell,Action.FieldOffer,id:offerId);
            if (over) Plate(Grow(cell,-2),smokeHot,rim);
            string word=job.Op switch
            {
                FieldOp.Camouflage=>"Net", FieldOp.Roadblock=>"Block", FieldOp.Phone=>"Phone",
                FieldOp.Bridge=>"Bridge", _=>order.Name
            };
            OrderCell(cell,order.Icon,word,null,over ? white : plain);
            if (!over) return;

            var at=job.At;
            var view=ExpandedMap ? ChartInterior : FieldArea;
            void LineAcross(Vector2 a,Vector2 b) => GroundLine(view,ExpandedMap,a,b,friendlyMark,3);
            if (job.Op==FieldOp.Bridge && Game.Decks.Site(at) is BridgeSpan span) LineAcross(span.A,span.B);
            else if (job.Op==FieldOp.Phone) LineAcross(job.Crew.Position,at);
            else if (job.Op==FieldOp.Roadblock)
            {
                var front=Game.Deployed.Begun(job.Crew.Side,at)?.Front ??
                    Game.Deployed.Facing(Game.Sections(job.Crew.Side)[job.Crew.Id],at,job.Op);
                var half=Vector2.Perpendicular(front)*FieldEquipment.Reach;
                LineAcross(at-half,at+half);
            }
            else if (job.Op is FieldOp.Jam or FieldOp.Camouflage)
                SupportRing(view,ExpandedMap,at,job.Op==FieldOp.Jam ? Skirmish.JamRadius : FieldEquipment.Reach,friendlyMark,true);
            var center=SupportScreen(at,ExpandedMap);
            if (view.Contains(center)) TargetMark(center,friendlyMark,20);
            if (!ExpandedMap && chart.width>0) TargetMark(MapPoint(at),friendlyMark,12);
            int seconds=Game.FieldTime(job.Crew,job.Op,at);
            string cost=job.Price==0 ? null : Phrase(job.Price<0 ? " · +{0} supplies" : " · {0} supplies",Mathf.Abs(job.Price));
            SquadTip(cell,Upper(order.Name),null,order.Help,Join(Game.Location(at)," · ",TimeLabel.Seconds(seconds),cost));
        }

        static readonly string infantrySmokeHelp=
            $"Throw smoke up to {Skirmish.SmokeRange} m away. It hides you for {SmokeCloud.Lifetime/(float)Production.TicksPerSecond:0.##} seconds.";
        string VehicleSmokeHelp(Group g) => Join("Fire smoke 6–",Metres(Skirmish.SmokeRange),
            Skirmish.HullSmoke(g.Role)?" ahead of the hull.":" ahead of the turret.",
            " Neither side can see through it. Refills near supplies.");
        static readonly string raidHelp=$"Soldier 2 puts a charge on a parked enemy vehicle or a depot within {Skirmish.DemolitionReach} m. It goes off after {Skirmish.DemolitionSeconds} seconds. It also opens a held door. Get a new one at a truck or depot.";

        internal static bool QuickOrder(FieldOp op) => op is FieldOp.Smoke or FieldOp.SuppressArea or FieldOp.Jam;

        internal static bool HasFieldOrders(Skirmish game,Group g)
        {
            foreach (var job in Skirmish.FieldJob.All)
                if (job.Offers(game,g)) return true;
            return false;
        }

        // What stands in the ground for good is on the build pages, whoever is selected. The number is its picture.
        static int FieldPicture(FieldOp op) => op switch
        {
            FieldOp.Roadblock=>55, FieldOp.Observation=>56, FieldOp.Camouflage=>57, FieldOp.AP=>58, FieldOp.AT=>59, _=>0
        };
        internal static bool OnBuildPage(FieldOp op) => FieldPicture(op)>0;

        // The rest of the orders: how the selection moves and fights, and what one unit can do at a place.
        readonly List<(Action action,int id,string help,string lack,bool on)> manners=new(), jobs=new();
        Rect moreBounds;
        float moreTile;

        internal bool HasFieldWork(Group g)
        {
            foreach (var job in Skirmish.FieldJob.All) if (Useful(job,g)) return true;
            return false;
        }

        // Keep the grenade in More when Patrol or smoke rounds take its place in the row.
        bool Useful(Skirmish.FieldJob job,Group g) => job.Offers(Game,g) && !OnBuildPage(job.Op) &&
            (QuickOrder(job.Op) ? job.Op==FieldOp.Smoke && play.SmokeKey.action!=Action.FieldPick : HasPlace(job.Op,g));

        // Whether there is anything to do it to, as far as this side knows.
        bool HasPlace(FieldOp op,Group unit)
        {
            switch (op)
            {
                case FieldOp.Illuminate: return Skirmish.Illumination.LightHours(Game.Map.Layout.Id,Game.Ticks);
                case FieldOp.Clear: return Game.Own.MarkedFields.Count>0;
                case FieldOp.Trigger: return Game.Own.MarkedFields.Exists(static f=>f.Kind==FieldOp.IED && f.Armed && f.Burst==0) &&
                    Game.Own.MarkedFields.Exists(f=>f.Side==Game.Own.Side && f.Kind==FieldOp.IED);
                case FieldOp.Demolish when !unit.Stats.Raid: return Game.Map.Bridges.Exists(static b=>b.Open);
                case FieldOp.Bridge: return Game.Map.Bridges.Exists(static b=>!b.Open);
                case FieldOp.Recover: case FieldOp.Repair: foreach (var g in Game.OwnGroups) if (g!=unit && !g.Stats.Human && g.Damaged) return true;
                    return false;
                case FieldOp.Capture: case FieldOp.Salvage:
                    foreach (var wreck in Game.Picture(Game.Viewer).Wrecks) if (wreck.Motion.Dead==(op==FieldOp.Salvage)) return true;
                    return false;
                default: return true;
            }
        }

        // Two of its own to stretch the line between.
        bool PhoneEnds()
        {
            int ends=0;
            foreach (var site in Game.Own.Sites) if (site.Host==null && new Skirmish.PhoneEnd(site).Live(Game.Viewer)) ends++;
            foreach (var house in Game.Map.Structures) if (new Skirmish.PhoneEnd(house).Live(Game.Viewer)) ends++;
            return ends>1;
        }

        void ReadMore(Group g)
        {
            manners.Clear();
            jobs.Clear();
            void Manner(Action action,string help=null,bool on=false,int id=0) => manners.Add((action,id,help ?? FieldGame.OrderRow.Of(action,id).Help,null,on));
            bool foot=selectionInfo.Infantry;
            if (Game.SuppressionOrdered(play.Selection) is bool rapid)
                Manner(Action.Suppress,rapid?"Return to normal fire.":"Fire faster at the enemies they see. Accuracy drops.",rapid);
            if (foot && Game.Rules.Towns) Manner(Action.OuterStreets,on:play.Mode==Tool.OuterStreets);
            if (!SeveralSelected && g.FollowSlot() is >=0 and var leader)
                Manner(Action.Inspect,g.Stats.Human?"The camera walks with the squad leader.":null,play.Following,leader);
            if (!play.CanFieldOrder) return;
            foreach (var job in Skirmish.FieldJob.All)
            {
                if (!Useful(job,g)) continue;
                string help=job.Help, lack=null;
                if (job.Op==FieldOp.Demolish && g.Stats.Raid) (help,lack)=g.ChargeSpent ? (Skirmish.ChargeUsed,"No charge") : (raidHelp,null);
                else if (job.Op==FieldOp.Phone && !PhoneEnds()) (help,lack)=("Build a forward base, an outpost or a radio relay first. The line runs between two of them.","Needs 2 bases");
                (job.Op==FieldOp.Smoke ? manners : jobs).Add((Action.FieldPick,(int)job.Op,help,lack,false));
            }
        }

        float MoreHead => Mathf.Max(Tall(Letters.Small)*1.7f,32/Scale);
        float MoreTitle => Tall(Letters.Small)*1.7f;
        float MoreSwitch => Points(40,28);
        float MoreHelp => Tall(Letters.Small)*2.6f;
        static int TileRows(int tiles) => (tiles+Column.Across-1)/Column.Across;

        // One under the other in the column. A low window has the second beside the first, and both end above the orders of the row.
        void MeasureMore(Group g)
        {
            moreBounds=default;
            if (OpenPanel!=Action.FieldOrders || g==null) return;
            ReadMore(g);
            float gap=column.Slot(0).x-column.Tabs.x, top=TabRow.yMax+gap, wide=column.Tabs.width;
            float stances=selectionInfo.Infantry ? 2*(MoreSwitch+gap) : 0;
            float bottom=h-Edge-(column.Folds?OrderTall+gap:0), room=bottom-top-gap-MoreHead-MoreHelp;
            int upper=TileRows(manners.Count), lower=TileRows(jobs.Count);
            // A sign needs less room than a picture.
            float full=column.Tile.y*.76f;
            float Fit(float height,int rows) => rows==0 ? full : height/rows-gap;
            float single=Fit(room-stances-(upper>0 && lower>0?MoreTitle:0),upper+lower);
            bool two=column.Folds && jobs.Count>0 && single<full;
            moreTile=Mathf.Min(full,two ? Mathf.Min(Fit(room-stances,upper),Fit(room,lower)) : single);
            float pitch=moreTile+gap;
            float height=two ? Mathf.Max(stances+upper*pitch,lower*pitch) : stances+(upper+lower)*pitch+(upper>0 && lower>0?MoreTitle:0);
            moreBounds=new Rect(column.Tabs.x-(two?wide+gap:0),top,wide+(two?wide+gap:0),MoreHead+height+MoreHelp+gap);
        }

        void MorePage(Rect page)
        {
            Plate(page,smoke,rim);
            Hitbox(page,Action.Block);
            float gap=column.Slot(0).x-column.Tabs.x, wide=column.Tabs.width, y=page.y+MoreHead;
            bool two=page.width>wide+1;
            var close=new Rect(page.xMax-MoreHead,page.y,MoreHead,MoreHead);
            ToolIcon(close,"close",Action.Back,"Close");
            string help=null;
            void Heading(string text,float x,float middle) => Text(Upper(text),x+gap+2,middle,Letters.Small,muted);
            float Tiles(List<(Action action,int id,string help,string lack,bool on)> tiles,float x,float top)
            {
                for (int i=0;i<tiles.Count;i++)
                {
                    var slot=new Rect(x+gap+i%Column.Across*(column.Tile.x+gap),top+i/Column.Across*(moreTile+gap),column.Tile.x,moreTile);
                    if (MoreTile(slot,tiles[i])) help=tiles[i].help;
                }
                return top+TileRows(tiles.Count)*(moreTile+gap);
            }
            const string ways="Move and fight", places="Work at a place";
            Heading(manners.Count>0 || selectionInfo.Infantry ? ways : places,page.x,page.y+MoreHead*.5f);
            if (selectionInfo.Infantry)
            {
                const string tempo="Pace", posture="Stance";
                float named=2+Mathf.Max(Length(Upper(tempo),Letters.Small),Length(Upper(posture),Letters.Small))+gap;
                string Choice(string name,Action action,int first,int last,int? on)
                {
                    Heading(name,page.x,y+MoreSwitch*.5f);
                    string said=Switch(new Rect(page.x+gap+named,y,wide-2*gap-named,MoreSwitch),action,first,last,on);
                    y+=MoreSwitch+gap;
                    return said;
                }
                string pace=Choice(tempo,Action.Tempo,0,(int)Tempo.Quiet,selectionInfo.Tempo), stance=Choice(posture,Action.Posture,-1,(int)Stance.Prone,selectionInfo.Stance);
                help=pace ?? stance ?? (selectionInfo.Tempo is int chosen ? FieldGame.OrderRow.Of(Action.Tempo,chosen).Help : null);
            }
            y=Tiles(manners,page.x,y);
            if (two)
            {
                Heading(places,page.x+wide+gap,page.y+MoreHead*.5f);
                Tiles(jobs,page.x+wide+gap,page.y+MoreHead);
            }
            else if (jobs.Count>0)
            {
                if (manners.Count>0) { Heading(places,page.x,y+MoreTitle*.5f); y+=MoreTitle; }
                Tiles(jobs,page.x,y);
            }
            // What the tile under the mouse does, always at the same place.
            if (help!=null) WrappedCopy(help,page.width-4*gap,page.x+2*gap,page.yMax-MoreHelp-gap*.5f,paper,Letters.Small,Tall(Letters.Small)*1.2f);
        }

        // One of several, in one plate. Says what the one under the mouse means.
        string Switch(Rect row,Action action,int first,int last,int? chosen)
        {
            Plate(row,tileFace,tileRim);
            string said=null;
            // Each as wide as its word, with the same room around all of them.
            float sign=Cell(Signs.Small), room=row.width, x=row.x;
            float Wide(int id) => sign+3+Length(Upper(FieldGame.OrderRow.Of(action,id).Name),Letters.Small);
            for (int id=first;id<=last;id++) room-=Wide(id);
            room/=last-first+1;
            for (int id=first;id<=last;id++)
            {
                var order=FieldGame.OrderRow.Of(action,id);
                var box=new Rect(x,row.y,Wide(id)+room,row.height);
                x=box.xMax;
                bool on=chosen==id, over=Hitbox(box,action,id:id);
                if (over) { Plate(Grow(box,-2),tileHot,rim); said=order.Help; }
                if (on) Underline(box);
                if (id>first) Block(box.x,box.y+Gap,Hairline,box.height-2*Gap,rim);
                FlashKey(box,action,id);
                var tint=on || over ? white : plain;
                Sign(order.Icon,new Vector2(box.x+(room+sign)*.5f,box.center.y),Signs.Small,tint);
                Text(Upper(order.Name),box.x+room*.5f+sign+3,box.center.y,Letters.Small,tint);
            }
            return said;
        }

        // The tile of the build pages with the sign of the order in the place of a picture. A reason takes the place of the price.
        bool MoreTile(Rect r,(Action action,int id,string help,string lack,bool on) tile)
        {
            var order=FieldGame.OrderRow.Of(tile.action,tile.action==Action.Inspect ? 0 : tile.id);
            bool over=Hitbox(r,tile.lack==null ? tile.action : Action.Block,id:tile.lack==null ? tile.id : ~tile.id), field=tile.action==Action.FieldPick;
            TileFace(r,tile.action,tile.id,over && tile.lack==null,tile.on);
            FlashKey(r,tile.action,tile.id);
            int cost=!field || tile.lack!=null || tile.id==(int)FieldOp.Demolish && play.First.Stats.Raid ? 0 :
                Skirmish.FieldJob.Of((FieldOp)tile.id).Price(Game.Own.Faction);
            float line=Tall(Letters.Small);
            var tint=tile.lack!=null ? Fade(plain,.45f) : over || tile.on ? white : plain;
            string name=field && tile.id==(int)FieldOp.Smoke ? "Smoke grenade" : order.Name;
            float above=Cell(Signs.Small), under=line*1.1f+4;
            Sign(order.Icon,new Vector2(r.center.x,r.y+(above+r.height-under-NameLift(r,name))*.5f),
                r.height-above-under>Cell(Signs.Large)?Signs.Large:Signs.Middle,tint);
            if (tile.lack!=null) Text(tile.lack,r.center.x,r.y+2+line*.6f,Letters.Small,paper,align:Align.Center,max:r.width-4);
            else if (cost!=0) TileCost(r,cost<0 ? Join("+",Price(-cost)) : Price(cost),cost>Game.Supplies);
            Name(name,r.center.x,r.yMax-4,tint,r.width-8);
            if (tile.on) Underline(r);
            return over;
        }
    }
}
