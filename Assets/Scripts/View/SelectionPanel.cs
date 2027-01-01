using UnityEngine;

namespace Siltline
{
    // What the player holds in hand: the army under the menu, the selected units bottom left, their orders in one low row.
    public sealed partial class FieldHud
    {
        // The panel itself. Whatever belongs to the moment only (soldiers aboard, a fire order, one person's record) stands on top of it, and card is all of it.
        Rect panel;
        internal Rect orderRow;
        // Behind the orders: what somebody of these could do right here right now. Empty while there is nothing to offer.
        Rect offerCell;
        // Reserve holds while this crew could be offered something at all, so that no order moves when an offer comes or goes.
        partial void ReadFieldOffer(Group g,ref bool reserve,ref bool offered);
        partial void FieldOfferCell(Rect cell);
        const int MostSeen=5, MostMen=6;

        bool SeveralSelected => play.Selection.Count>1;
        float CallHeight => play.Selection.Count==1 || play.Following ? Tall(Letters.Small) : 0;
        float PanelTall => Points(124,72)+CallHeight;
        float PanelWide => Points(304,232);
        // At least the size of a finger on the screen, whatever the window.
        float RowTall => Mathf.Max(Points(28,20),32/Mathf.Min(Scale,1));
        float OrderTall => Points(54,44);
        internal float FootTop => h-Edge-PanelTall;

        bool Kitted => play.Selection.Count==1 && play.First.Stats.Raid;
        int PassengerColumns => Mathf.Min(selectionInfo.PassengerGroups+1,Mathf.FloorToInt(PanelWide/ControlHeight));
        // The first cell selects everyone aboard, each other one squad.
        int PassengerRows => selectionInfo.PassengerGroups==0 ? 0 : 1+selectionInfo.PassengerGroups/PassengerColumns;

        bool FlightPlanned => play.Flying && (play.NextFlight==FlightStep.Next || play.Selection.Exists(Game.FlightBusy));

        void MeasurePanel(float extra)
        {
            panel=new Rect(Edge,FootTop,PanelWide,PanelTall);
            card=panel;
            card.yMin-=extra;
            card.width=Mathf.Max(panel.width,extra>0 && (UnitDetails || PersonCard) ? Mathf.Min(DetailsWidth,w-2*Edge) : 0);
            orderRow=offerCell=default;
            if (selectionInfo.Orderable==0 || LowView) return;
            CollectOrders(play.First,selectionInfo.Riding==selectionInfo.Orderable);
            float first=panel.xMax+Gap, last=(column.Folds && !OrdersOpen && !ExpandedMap ? w-Edge : column.Numbers.x-Gap);
            bool reserve=false, offered=false;
            if (!SeveralSelected && selectionInfo.Riding==0) ReadFieldOffer(play.First,ref reserve,ref offered);
            int places=stripOrders.Count+(reserve ? 1 : 0);
            float cell=OrderPitch(places,first,last-(reserve ? Gap : 0)), wide=cell*places+(reserve ? Gap : 0);
            // The five stand in the middle of the screen while there is room, never under a page of the column.
            float x=Mathf.Clamp((w-fixedOrders*cell)*.5f,first,Mathf.Max(first,last-wide));
            orderRow=new Rect(x,h-Edge-OrderTall,cell*stripOrders.Count,OrderTall);
            if (offered) offerCell=new Rect(orderRow.xMax+Gap,orderRow.y,cell,OrderTall);
        }

        // As wide as its longest word, whoever is selected.
        float OrderPitch(int cells,float first,float last) =>
            Mathf.Min(Mathf.Max(Points(64,48),Length(Upper(BattleKeys.Caption(Action.HoldFire)),Letters.Small)+8),(last-first)/cells);

        void Selection()
        {
            if (card.width==0) return;
            var g=play.First;
            float y=card.y;
            if (PersonCard)
            {
                var record=new Rect(card.x,y,card.width,panel.y-y-Gap*.5f);
                PanelPlate(record,smoke);
                Soldier(Grow(record,-6),g,play.SelectedPerson);
            }
            else
            {
                if (UnitDetails)
                {
                    SelectionDetails(new Rect(card.x,y,card.width,DetailsHeight),g);
                    y+=DetailsHeight+Gap*.5f;
                }
                Rect Row(int rows=1)
                {
                    var row=new Rect(panel.x,y,panel.width,rows*RowTall);
                    Plate(row,smoke,rim);
                    Hitbox(row,Action.Block);
                    y=row.yMax+Gap*.5f;
                    return row;
                }
                if (FlightPlanned) FlightRow(Row(),g);
                if (PassengerRows>0) Passengers(Row(PassengerRows),g);
                if (selectionInfo.Support) Support(Row(),g);
                if (Kitted) Kit(Row(),g);
                if (activeAttack!=null) AttackProgress(Row());
                if (selectionInfo.FireRow && selectionInfo.Fire is { } fire) FireOrders(Row(),fire.hold,fire.suppress,fire.target);
            }
            Plate(panel,smoke,rim);
            Hitbox(panel,Action.Block);
            if (SeveralSelected) SelectedUnits();
            else SelectedUnit(g);
            if (orderRow.width>0) OrderRow(g);
            if (offerCell.width>0)
            {
                Plate(offerCell,smoke,rim);
                Hitbox(offerCell,Action.Block);
                FieldOfferCell(offerCell);
            }
        }

        // Riding with a soldier shows who and what he rides with, and no orders.
        void Rider()
        {
            if (!play.Following) return;
            card=panel=new Rect(Edge,FootTop,PanelWide,PanelTall);
            Plate(panel,smoke,rim);
            Hitbox(panel,Action.Block);
            SelectedUnit(play.First);
            WheelRow(play.First);
            if (play.AtControls) GunSight(play.First);
        }

        float RowsAbove()
        {
            if (PersonCard) return 194+2*SoldierLeading+Gap*.5f;
            int rows=PassengerRows+(FlightPlanned?1:0)+(selectionInfo.Support?1:0)+(Kitted?1:0)+(activeAttack!=null?1:0)+(selectionInfo.FireRow?1:0);
            int gaps=rows-Mathf.Max(0,PassengerRows-1);
            return rows*RowTall+gaps*Gap*.5f+(UnitDetails?DetailsHeight+Gap*.5f:0);
        }

        // The head of the panel: who it is, what it does.
        Rect PanelHead => new(panel.x+Points(12,8),panel.y+4,panel.width-Points(24,16),Points(24,18));
        // The foot: what is left to fire or to hand out.
        Rect PanelFoot => new(panel.x+Points(12,8),panel.yMax-Points(24,17),panel.width-Points(24,16),Points(20,14));
        // Between the two stand the people or the vehicle.
        Rect PanelBody => Rect.MinMaxRect(panel.x+Points(8,6),PanelHead.yMax+CallHeight,panel.xMax-Points(8,6),PanelFoot.y);

        float StateRoom(Rect head) => (head.width-Tall(Letters.Body))*.6f;

        void PanelTitle(string name,string state,bool urgent,Rect head)
        {
            float room=head.width-Tall(Letters.Body);
            string line=Upper(state);
            float stated=Mathf.Min(StateRoom(head),Length(line,Letters.Small));
            Text(line,head.xMax,head.center.y,Letters.Small,urgent?white:plain,align:Align.Right,max:stated+1);
            Title(name,head.x,head.center.y,room-stated);
        }

        // The number of a unit or the grid of a house stays when the name has to shorten.
        void Title(string name,float x,float y,float room)
        {
            int serial=name.LastIndexOf(' ')+1;
            if (Length(name,Letters.Body)<=room || serial==0 || serial==name.Length || !char.IsDigit(name[^1]))
            {
                Text(name,x,y,Letters.Body,white,max:room);
                return;
            }
            System.ReadOnlySpan<char> full=name;
            float digits=SpanLength(full[serial..],Letters.Body);
            TextSpan(full[..(serial-1)],x,y,Letters.Body,white,Type.Book,Align.Left,0,room-digits-4);
            TextSpan(full[serial..],x+room,y,Letters.Body,white,Type.Book,Align.Right,0,room);
        }

        static string UnitType(Group g) => g.Role==Role.Line && g.Stats.AssaultSquad ? "Rifle squad" : g.Stats.CardName(g.Equipment);

        void SelectedUnit(Group g)
        {
            var head=PanelHead;
            bool person=PersonCard || play.Following;
            var care=new Rect(head.xMax-ControlHeight,panel.y,ControlHeight,head.yMax-panel.y);
            if (!person && CareButton(care,g)) head.xMax=care.x-Gap;
            var (state,urgent)=UnitState(g);
            string name=play.Following && g.Stats.Human ? PersonName(g.Reports[play.SelectedPerson]) : g.Call;
            var heading=head;
            heading.height+=CallHeight;
            if (Hitbox(Grow(heading,4),person?Action.Frame:Action.ToggleUnit))
            {
                string note=person?"Back to the selection":!g.Stats.Human?VehicleCondition(g):
                    Join(FightingStrength(g),Game.ReplacementWaits(g) is { } waits?Join(" · ",waits):null);
                SquadTip(card,g.Call,person?Shortcut(Action.Frame):"Details",TargetWords(Targets.Of(g.Stats,g.Equipment,g,Profile.Indirect(g.Role)?SelectedSupply(g).stock:-1)) ?? OrderInfo(g),note);
            }
            PanelTitle(UnitType(g),state,urgent,head);
            Text(name,head.x,head.yMax+CallHeight*.5f,Letters.Small,paper,max:head.width);
            TempoSign(g,new Vector2(heading.xMax-Cell(Signs.Small)*.5f,head.yMax+CallHeight*.5f));
            NightSign(g,new Vector2(heading.xMax-Cell(Signs.Small)*1.5f,head.yMax+CallHeight*.5f));
            var body=PanelBody;
            if (g.Stats.Human) Members(body,g);
            else Vehicle(body,g);
            var (stores,capacity)=g.Stats.Human ? SelectedSupply(g) : VehicleAmmo(g);
            if (g.Stats.Cargo>0) (stores,capacity)=VisibleSupply(g);
            var foot=PanelFoot;
            if (g.Stats.Helicopter && CrewReported(g))
            {
                var tank=foot;
                tank.xMin=foot.center.x+Gap;
                foot.xMax=foot.center.x-Gap;
                float fuel=Mathf.Clamp01(g.Reports[0].FuelKg/g.Vehicle.Airframe.FuelKg);
                Gauge(tank,"FUEL",Phrase("{0}%",Mathf.RoundToInt(100*fuel)),fuel,plain);
            }
            if (capacity>0) StockRow(foot,g,stores,capacity);
            else if (selectionInfo.Seats is >0 and var seats)
            {
                Gauge(foot,"SEATS",Pair(selectionInfo.Passengers,seats),(float)selectionInfo.Passengers/seats,plain);
                if (foot.Contains(mouse)) hint=SeatLabel(selectionInfo.Passengers,seats,selectionInfo.Boarding);
            }
        }

        (string text,bool urgent) UnitState(Group g)
        {
            var trouble=tracks[g.Id].Trouble;
            // At the wheel only what the driver cannot see: something is broken or empty.
            if (play.AtControls && g==play.First && trouble.sign is not ("damage" or "ammo")) return (g.Stats.Helicopter ? "Your gun" : "You drive",false);
            string state=trouble.text ?? (g.Pending && g.Riding==null ? MessageTime(g) : tracks[g.Id].Fault.wound ?? StripActivity(g));
            if (g.Role==Role.Mortar && trouble.text==null && !g.Pending)
            {
                var team=Game.Sections(g.Side)[g.Id];
                if (team.PackUntil>Game.Ticks) state=Join("Packing · ",TimeLabel.Seconds(SecondsUntil(team.PackUntil)));
                else if (team.LaidAt>Game.Ticks) state=Join("Setup · ",TimeLabel.Seconds(SecondsUntil(team.LaidAt)));
            }
            if (!g.Stats.Human && trouble.sign is null or "bearing")
                state=MissileHalt(g) ?? CrewAction(g) ?? (trouble.sign=="bearing" ? FireReport(g) : state);
            return (state,trouble.text!=null || g.Pending || g.Damaged || g.Wounded>0);
        }

        // What it is, how full, and how much that is.
        void Gauge(Rect row,string word,string value,float share,Color32 tint)
        {
            float left=row.x+Length("CARGO",Letters.Small)+Gap, right=row.xMax-Length("100%",Letters.Small)-Gap;
            Text(word,row.x,row.center.y,Letters.Small,tint);
            Text(value,row.xMax,row.center.y,Letters.Small,white,align:Align.Right);
            Line(left,row.center.y,right-left,share);
        }

        // What is left to spend. A press sends for more.
        void StockRow(Rect row,Group g,int stock,int capacity)
        {
            bool known=stock>=0, cargo=g.Stats.Cargo>0;
            float share=known ? Mathf.Clamp01((float)stock/capacity) : 0;
            string alert=Profile.Indirect(g.Role) ? AmmoAlert(stock,capacity) : StockAlert(g);
            bool recipient=Game.CanSupplyGroup(g);
            DisplayedDispatch=false;
            var (label,state,help)=recipient ? TruckAction(null,g) : ("Routes",null,"Click to plan your supply trucks");
            var reach=new Rect(row.x-4,row.center.y-RowTall*.5f,row.width+8,RowTall);
            bool over=LowView ? false : recipient ? Hitbox(reach,Action.SupplyGroup,help,g.Id) : Hitbox(reach,Action.MapLayer,help,(int)MapLayer.Supply);
            if (over)
            {
                hint=null;
                string note=g.Stats.Human ? UnitDescription(g.Stats,g.Equipment) : VehicleAmmoHint(g);
                SquadTip(card,Upper(label),known ? Pair(stock,capacity) : "No report",help,state??alert??note);
            }
            var tint=over ? white : plain;
            string word=cargo && g.Role!=Role.Hauler ? "CARGO" : "AMMO";
            string value=known ? Phrase("{0}%",Mathf.RoundToInt(100*share)) : "–";
            Gauge(row,word,value,share,tint);
        }

        // A thin line, filled as far as the thing is whole. A unit's turns white when it is hurt, as on its card.
        static bool Hurt(Group g) => g.Wounded>0 || g.Dead>0 || g.Damaged;
        void Line(float x,float y,float width,float share,bool hurt=false) => Line(new Rect(x,y-1,width,2),share,hurt);

        void Line(Rect r,float share,bool hurt=false)
        {
            Paint(r,rim);
            if (share>0) Paint(new Rect(r.x,r.y,r.width*Mathf.Clamp01(share),r.height),hurt?white:friendlyMark);
        }

        void Members(Rect box,Group g)
        {
            int count=g.Reports.Length;
            float pitch=box.width/Mathf.Max(count,MostMen);
            Frame.Each((hud:this,g,box,pitch),count,static (t,i) =>
                t.hud.Member(new Rect(t.box.x+i*t.pitch,t.box.y,t.pitch,t.box.height),t.g,i),static (t,i) => Frame.Of(t.g,i));
        }

        // One person at their place: portrait, health and weapon. Who fell leaves an empty frame, who is hurt a shorter line.
        void Member(Rect cell,Group g,int i)
        {
            ref readonly var p=ref g.Reports[i];
            bool hot=Hitbox(cell,Action.Person,null,i) || play.Hovered==g && play.HoveredMember==i, active=play.SelectedPerson==i;
            cell=Grow(cell,-1);
            if (hot || active) Plate(cell,hot?smokeHot:smoke,active?rimLit:rim);
            float weapon=Cell(Signs.Small);
            bool gone=p.Condition==Condition.Dead;
            var tint=gone || p.At<0 ? muted : white;
            float line;
            if (Dense)
            {
                line=cell.yMax-4;
                IssuedWeaponSign(g,i,new Vector2(cell.center.x,(cell.y+line)*.5f),Signs.Small,gone?Fade(tint,.4f):tint);
            }
            else
            {
                line=cell.yMax-weapon;
                var bust=Rect.MinMaxRect(cell.x,cell.y+2,cell.xMax,line-2);
                if (gone) Border(Grow(bust,-3),muted,Hairline);
                else Standing(BustSource(g.Member(i),g.Equipment),bust,p.At<0 || p.Condition==Condition.Unable ? .55f : 1);
                if (Veteran(p)) Chevrons(new Vector2(bust.xMax-6,bust.y+4));
                IssuedWeaponSign(g,i,new Vector2(cell.center.x,(line+cell.yMax)*.5f+1),Signs.Small,gone?Fade(tint,.4f):tint);
            }
            if (!gone) Line(cell.x+3,line,cell.width-6,p.Condition switch { Condition.Unable=>.15f, Condition.Injured=>.5f, _=>1 },p.Condition is Condition.Unable or Condition.Injured);
            if (!hot || LowView) return;
            if (play.Prefs.Hints.Enabled) PersonHint(g,i,strip:true);
            else Tag(PersonName(p),new Vector2(cell.center.x,cell.y-26),white,Letters.Body);
        }

        // Head and shoulders, the feet of the picture on the lower edge of its box.
        void Standing(Rect picture,Rect box,float share)
        {
            var size=picture.size*Mathf.Min(box.width/picture.width,box.height/picture.height);
            Paint(new Rect(box.center.x-size.x*.5f,box.yMax-size.y,size.x,size.y),Fade(Color.white,share),picture);
        }

        // Whose job has no portrait of its own wears the rifleman's.
        Rect BustSource(Profile member,Faction army) =>
            PortraitSource(PortraitIndex(member.Bust,army)<0 ? Bust(Role.Line) : member.Bust,army);

        void Vehicle(Rect box,Group g)
        {
            float line=box.yMax-6;
            var frame=new Rect(box.x,box.y,Points(116,84),box.height);
            // A helicopter's row has no room for Follow.
            if (g.Stats.Helicopter && !play.Following && g.FollowSlot() is >=0 and var follow)
            {
                if (Hitbox(frame,Action.Inspect,id:follow))
                    SquadTip(card,g.Stats.CardName(g.Equipment),Shortcut(Action.Inspect),VehicleCondition(g),"Click to fly along");
            }
            else if (Hitbox(frame,Action.Frame) && !LowView)
                SquadTip(card,g.Stats.CardName(g.Equipment),Shortcut(Action.Frame),VehicleCondition(g),VeteranLeader(g)?Join("Centre on vehicle",VeteranRadio):"Centre on vehicle");
            UnitPicture(g,Rect.MinMaxRect(frame.x+4,frame.y,frame.xMax-4,line-3));
            if (tracks[g.Id].Fault!=default) FaultMarks(g,frame.min+Vector2.one*Cell(Signs.Small)*.5f);
            if (VeteranLeader(g)) Chevrons(new Vector2(frame.xMax-10,frame.y+4));
            Line(frame.x+4,line,frame.width-8,g.HasReports && g.Reports[0].At>=0 && g.Durability>0 ? HullShare(g) : 0,Hurt(g));
            VehicleWeapons(Rect.MinMaxRect(frame.xMax+4,box.y,box.xMax,box.yMax-2),g);
        }

        static readonly string[] stationNames=System.Enum.GetNames(typeof(VehicleMount));

        // A picture for each gun, which a press switches off and on, and one count for all of a kind.
        void VehicleWeapons(Rect area,Group g)
        {
            var spec=g.Vehicle;
            var (rounds,capacity)=VehicleAmmo(g);
            bool main=capacity>0 && !spec.MissilesOnly;
            int cells=(main?1:0)+spec.Secondary.Length+(spec.SmokeBanks>0?1:0)+(g.Stats.Helicopter?1:0);
            if (cells==0)
            {
                string model=g.Stats.CardName(g.Equipment);
                float tall=WrappedCopy(model,area.width,size:Letters.Small);
                WrappedCopy(model,area.width,area.x,area.center.y-tall*.5f,plain,Letters.Small);
                return;
            }
            // Two kinds of shell need more room than one count.
            int blast=main && g.Stats.BlastFor(g.Equipment)>0 && rounds>=0 ? g.Reports[0].BlastAmmo : 0;
            string shells=!main ? null : rounds<0 ? "–" : blast>0 ? Join(Number(rounds-blast),"+",Number(blast)) : Number(rounds);
            float pitch=Mathf.Min(Points(56,44),area.width/cells), wide=main ? Mathf.Max(pitch,Mathf.Ceil(Length(shells,Letters.Small))+6) : 0;
            if (main && cells>1) pitch=Mathf.Min(pitch,(area.width-wide)/(cells-1));
            float foot=area.yMax-Tall(Letters.Small)*.7f, x=area.x;
            Rect Next(int n=1)
            {
                var cell=new Rect(x,area.y,pitch*n,area.height);
                x+=cell.width;
                return cell;
            }
            void Count(Rect cell,string count) => Text(count,cell.center.x,foot,Letters.Small,white,align:Align.Center,max:cell.width);
            void Mount(VehicleMount id,Rect cell,bool empty)
            {
                bool held=Game.WeaponHeld(g,id);
                bool hot=!LowView && play.Mode==Tool.Select && (held || Game.CanHoldWeapon(g,id)) &&
                    Hitbox(cell,Action.ToggleWeapon,id:(int)id);
                if (hot)
                {
                    Plate(Grow(cell,-1),smokeHot,rim);
                    hint=Join(id switch
                    {
                        VehicleMount.Main=>spec.Artillery?"Battery":"Main gun",
                        VehicleMount.Coax=>"Coaxial gun", VehicleMount.Roof=>"Roof gun",
                        VehicleMount.Loader=>"Loader's gun", VehicleMount.Twin=>"Second gun",
                        VehicleMount.BowL=>"Left bow gun", VehicleMount.BowR=>"Right bow gun",
                        VehicleMount.MissileL=>"Left missiles", VehicleMount.MissileR=>"Right missiles",
                        VehicleMount.Tube=>"Gun-launched missile",
                        _=>g.Stats.Helicopter?"Rockets":"Secondary cannon"
                    },held?" · Allow fire":" · Hold fire");
                }
                var frame=new Rect(cell.x+2,cell.y,cell.width-4,foot-Tall(Letters.Small)*.6f-cell.y);
                WeaponSign(spec.Build,stationNames[(int)id],frame,held || empty?muted:white);
                if (held) Sign("holdfire",frame.center,Signs.Small,white);
            }
            if (main)
            {
                var cell=new Rect(x,area.y,wide,area.height);
                x+=wide;
                Mount(VehicleMount.Main,cell,rounds==0);
                Count(cell,shells);
            }
            foreach (var weapon in new System.ReadOnlySpan<Weapon>(sideWeapons))
            {
                var (mounts,stock,_)=SecondaryRounds(g,weapon);
                if (mounts==0) continue;
                var all=Next(mounts);
                int index=0;
                foreach (var mount in spec.Secondary)
                    if (mount.Weapon==weapon) Mount(mount.Id,new Rect(all.x+index++*pitch,all.y,pitch,all.height),stock==0);
                Count(all,stock<0 ? "–" : Number(stock));
            }
            if (spec.SmokeBanks>0)
            {
                int left=SmokeLeft(g);
                var cell=Next();
                Sign("smoke",new Vector2(cell.center.x,(cell.y+foot-Tall(Letters.Small)*.6f)*.5f),Signs.Middle,left==0?muted:white);
                Count(cell,left<0 ? "–" : Number(left));
                if (cell.Contains(mouse)) hint="Smoke launchers left · Refills near supplies";
            }
            if (g.Stats.Helicopter)
            {
                int left=FlaresLeft(g);
                var cell=Next();
                Sign("burst",new Vector2(cell.center.x,(cell.y+foot-Tall(Letters.Small)*.6f)*.5f),Signs.Middle,left==0?muted:white);
                Count(cell,left<0 ? "–" : Number(left));
                if (cell.Contains(mouse)) hint=left<0 ? "No report" : left==0 ? "No flares · Rearm at a helipad" :
                    "Flare bursts left · The crew fires them by itself when it sees a missile launch";
            }
            Debug.Assert(x<=area.xMax+.01f,"The weapons run out of the panel");
        }
        static readonly Weapon[] sideWeapons={ Weapon.Cannon,Weapon.MountedGun,Weapon.Launcher };

        // What a raiding team carries besides its rifles.
        void Kit(Rect row,Group g)
        {
            var (rockets,missiles,charges,_,_)=RaidKit(g);
            var army=g.Equipment;
            var kit=InfantryKit.For(army);
            float width=row.width/3, sign=Cell(Signs.Middle);
            void Item(int column,int count,string model,string name)
            {
                var cell=new Rect(row.x+column*width,row.y,width,row.height);
                bool some=g.ReportedAt>=0 && count>0;
                ProfileMark(model,"",new Rect(cell.center.x-sign,cell.center.y-sign*.5f,sign,sign),some?white:muted);
                Text(g.ReportedAt<0?"–":Number(count),cell.center.x+Gap,cell.center.y,Letters.Body,g.ReportedAt<0?muted:white);
                if (cell.Contains(mouse)) hint=name;
            }
            Item(0,rockets,Profile.National("AntiArmorLight",army),Join(kit.LightLauncher.Name," · anti-tank rounds"));
            Item(1,missiles,Profile.National("AirDefense",army),Join(kit.AirLauncher.Name," · anti-air missiles"));
            Item(2,charges,"Charge","Demolition charge");
        }

        void SelectedUnits()
        {
            int count=play.Selection.Count, foot=0;
            foreach (var g in play.Selection) if (g.Stats.Human) ++foot;
            var head=PanelHead;
            if (selectionInfo.OnStrip) head.height=panel.height-8;
            string kinds=foot==0 || foot==count ? null : Join(Phrase(foot==1?"{0} squad":"{0} squads",foot)," · ",Phrase(count-foot==1?"{0} vehicle":"{0} vehicles",count-foot));
            string seats=selectionInfo.Seats>0 ? SeatLabel(selectionInfo.Passengers,selectionInfo.Seats,selectionInfo.Boarding) : null;
            Hitbox(Grow(head,4),Action.ToggleUnit,Join("Show selected units",Join(" · ",seats)));
            // The tiles say it too.
            if (kinds!=null && Length(Upper(kinds),Letters.Small)>StateRoom(head)) kinds="";
            PanelTitle(Phrase("{0} units",count),selectionInfo.Awaiting>0 ? Phrase("{0} waiting",selectionInfo.Awaiting) : kinds ?? seats ?? "",selectionInfo.Awaiting>0,head);
            if (selectionInfo.OnStrip) return;
            var body=Rect.MinMaxRect(panel.x+Points(12,8),head.yMax,panel.xMax-Points(12,8),panel.yMax-Points(8,6));
            bool large=count<=MostSeen && !Dense;
            // Five tiles and the gaps between them fill the panel of a low window to the pixel.
            int columns=large ? MostSeen : Mathf.FloorToInt((body.width+4)/ArmyPitch.x+.1f), rows=large ? 1 : (int)((body.height+4)/ArmyPitch.y), slots=columns*rows;
            var step=large ? new Vector2(body.width/columns,body.height) : new Vector2(Mathf.Min(ArmyPitch.x,(body.width+4)/columns),ArmyPitch.y);
            Frame.Each((hud:this,body,columns,slots,step,large),Mathf.Min(count,slots),static (t,i) =>
                t.hud.SelectedOne(new Rect(t.body.x+i%t.columns*t.step.x,t.body.y+i/t.columns*t.step.y,t.step.x-4,t.step.y-(t.large?0:4)),i,t.slots,t.large),
                static (t,i) => Frame.Of(t.hud.play.Selection[i]));
        }

        void SelectedOne(Rect cell,int i,int slots,bool large)
        {
            int count=play.Selection.Count;
            if (i==slots-1 && count>slots)
            {
                StationButton(cell,Phrase("+{0}",count-i),Action.ToggleUnit,0,plain);
                return;
            }
            var g=play.Selection[i];
            bool hot=Hitbox(cell,Action.Group,null,g.Id);
            if (hot) hint=Join(g.Call,Join(" · ",tracks[g.Id].Trouble.text)," · Click to select · Shift-click to remove");
            if (!large) { ArmyTile(g,cell,false,hot); return; }
            if (hot) Plate(cell,smokeHot,rim);
            float sign=Cell(Signs.Small), words=Tall(Letters.Small)*1.3f, line=cell.yMax-sign-words-2;
            UnitPicture(g,Rect.MinMaxRect(cell.x,cell.y,cell.xMax,line-3));
            TempoSign(g,new Vector2(cell.xMax-sign*.5f,cell.y+sign*.5f));
            NightSign(g,new Vector2(cell.x+sign*.5f,cell.y+sign*.5f));
            Line(cell.x+3,line,cell.width-6,Health(g),Hurt(g));
            UnitSign(g.Stats,new Vector2(cell.center.x,line+2+sign*.5f),Signs.Small,white);
            Text(g.Number,cell.center.x,cell.yMax-words*.5f,Letters.Small,white,align:Align.Center);
        }

        static float Health(Group g) => g.Stats.Human ? Mathf.Clamp01((g.Present-.5f*g.Wounded)/Mathf.Max(1,g.Reports.Length)) : HullShare(g);

        // The army at a glance. The strip and a large selection share these tiles.
        internal const int ArmyColumns=8;
        internal Vector2 ArmyPitch => new(Points(56,44),Points(44,35));

        // Behind the units: the mark that finds the next waiting one, the groups the player has made, and the place to make one.
        internal int StripTail
        {
            get
            {
                int groups=0;
                for (int i=0;i<9;i++) if (play.GroupSize(i)>0) ++groups;
                return groups+2;
            }
        }

        int ArmyCapacity(Rect strip,out int columns)
        {
            columns=Mathf.RoundToInt(strip.width/ArmyPitch.x);
            return columns*Mathf.RoundToInt(strip.height/ArmyPitch.y)-StripTail;
        }

        // Keep the lower tiles whenever the strip cannot select every member, including the one behind +N.
        bool OnArmyStrip()
        {
            if (play.Selection.Count<=MostSeen || quickRoster.width<=0 || ExpandedMap) return false;
            int capacity=ArmyCapacity(quickRoster,out _), left=play.Selection.Count;
            int visible=rosterUnits.Count>capacity ? capacity-1 : rosterUnits.Count;
            for (int i=0;i<visible;i++) if (tracks[rosterUnits[i].Id].Picked) --left;
            return left==0;
        }

        void QuickRoster(Rect strip)
        {
            if (strip.width<=0) return;
            int capacity=ArmyCapacity(strip,out int columns);
            int tiles=Mathf.Min(capacity,rosterUnits.Count);
            Frame.Each((hud:this,strip,columns,capacity),tiles,
                static (t,i) => t.hud.QuickTile(t.hud.ArmyPlace(t.strip,t.columns,i),t.capacity,i,i%t.columns==t.columns-1),
                static (t,i) => Frame.Of(t.hud.rosterUnits[i]));
            Frame.Part((hud:this,cell:ArmyPlace(strip,columns,tiles)),static x => x.hud.WaitingTile(x.cell));
            Frame.Part((hud:this,strip,columns,next:tiles+1),static x => x.hud.GroupTiles(x.strip,x.columns,x.next));
        }

        void GroupTiles(Rect strip,int columns,int next)
        {
            int selected=play.SelectedGroup;
            for (int i=0;i<9;i++)
            {
                if (play.GroupSize(i) is not (>0 and var size)) continue;
                var cell=ArmyPlace(strip,columns,next++);
                string number=Number(i+1), count=Number(size);
                bool hot=Hitbox(cell,Action.RecallGroup,i==selected ? "Click twice to go there" : Join("Select with ",number),i);
                Plate(cell,hot || i==selected ? smokeHot : smoke,i==selected ? white : rim);
                float wide=Length(count,Letters.Small)+2;
                Sign("together",new Vector2(cell.center.x-wide*.5f,cell.center.y+1),Signs.Middle,hot || i==selected ? white : plain);
                Text(count,cell.center.x+Cell(Signs.Middle)*.5f-wide*.5f+2,cell.yMax-4-Tall(Letters.Small)*.7f,Letters.Small,white);
                Text(number,cell.x+3,cell.y+Tall(Letters.Small)*.6f,Letters.Small,muted);
            }
            if (selected<0 && (play.Selection.Count<2 || play.FreeGroup<0)) return;
            var last=ArmyPlace(strip,columns,next);
            bool over=Hitbox(last,Action.KeepGroup,selected<0 ? Phrase("Make them group {0}",play.FreeGroup+1) : Phrase("Dissolve group {0}",selected+1));
            Plate(last,over?smokeHot:smoke,rim);
            Sign(selected<0 ? "plus" : "close",last.center,Signs.Small,over?white:plain);
        }

        Rect ArmyPlace(Rect strip,int columns,int i) => new(strip.position+ArmyPitch*new Vector2(i%columns,i/columns),ArmyPitch-Vector2.one*4);

        // How many wait. A click goes to the next of them.
        void WaitingTile(Rect cell)
        {
            int waiting=0;
            foreach (var g in rosterUnits) if (RosterWait(g).reason!=null) waiting++;
            if (waiting==0) return;
            bool hot=Hitbox(cell,Action.NextWaiting,Phrase(waiting==1 ? "{0} unit waiting · Click to go there" : "{0} units waiting · Click for the next",waiting));
            Plate(cell,hot?smokeHot:smoke,rim);
            string count=Number(waiting);
            float wide=Length(count,Letters.Small)+2;
            Sign("unused",new Vector2(cell.center.x-wide*.5f,cell.center.y),Signs.Middle,hot?white:plain);
            Text(count,cell.center.x+Cell(Signs.Middle)*.5f-wide*.5f+2,cell.center.y,Letters.Small,white);
        }

        void QuickTile(Rect cell,int capacity,int i,bool last)
        {
            if (i==capacity-1 && rosterUnits.Count>capacity)
            {
                Plate(cell,Hitbox(cell,Action.ToggleRoster,"All units")?smokeHot:smoke,rim);
                Text(Phrase("+{0}",rosterUnits.Count-i),cell.center.x,cell.center.y,Letters.Body,plain,align:Align.Center);
                return;
            }
            var g=rosterUnits[i];
            bool more=i+1==capacity-1 && rosterUnits.Count>capacity;
            // Tiles of one kind touch.
            if (!last && !more && i+1<rosterUnits.Count && rosterUnits[i+1].Role==g.Role) cell.width+=3;
            ArmyTile(g,cell,play.Selection.Contains(g),RosterHit(cell,g) || Lit(g));
        }

        // What it is, how many there are, how whole they are, and the number that selects them.
        void ArmyTile(Group g,Rect r,bool picked,bool hot)
        {
            bool fire=g.UnderFire || g.FireFrom!=0 || g.PinnedDown;
            Plate(r,picked || hot?smokeHot:smoke,fire?enemyMark:picked?white:rim);
            if (picked && fire) Border(Grow(r,-1),white,Mathf.Max(1,1/Scale));
            bool foot=g.Stats.Human;
            float sign=Cell(Signs.Middle), line=r.yMax-4, y=(r.y+line)*.5f+1;
            string count=foot ? Number(g.Present) : null;
            float wide=foot ? Length(count,Letters.Small)+2 : 0;
            if (foot) UnitSign(g.Stats,new Vector2(r.center.x-wide*.5f,y),Signs.Middle,white);
            else UnitPicture(g,Rect.MinMaxRect(r.x+2,r.y+2,r.xMax-2,line-2));
            // The number stands low, so that a mark has the corner above it.
            if (foot) Text(count,r.center.x+sign*.5f-wide*.5f+2,line-Tall(Letters.Small)*.7f,Letters.Small,white);
            if (hot && play.NumberSelects(g)) Text(g.Number,r.x+3,r.y+Tall(Letters.Small)*.6f,Letters.Small,muted);
            else NightSign(g,new Vector2(r.x+Cell(Signs.Small)*.5f+2/Scale,r.y+Cell(Signs.Small)*.5f+2/Scale));
            if (RosterWait(g).blocked)
                Sign("stuck",new Vector2(r.xMax-Cell(Signs.Small)*.5f,r.y+Cell(Signs.Small)*.5f),Signs.Small,white);
            else TempoSign(g,new Vector2(r.xMax-Cell(Signs.Small)*.5f-2/Scale,r.y+Cell(Signs.Small)*.5f+2/Scale));
            Line(r.x+4,line,r.width-8,Health(g),Hurt(g));
        }

        // How they go: what the player chose for them, or that they run or come up on somebody quietly by themselves.
        void TempoSign(Group g,Vector2 at)
        {
            var tempo=Game.TempoOf(g);
            if (tempo==Tempo.Auto && Game.OwnStalk(g)!=Section.Stalking.None) tempo=Tempo.Quiet;
            if (tempo!=Tempo.Auto || Game.OwnGoing(g)==Going.Runs) Sign(tempo==Tempo.Quiet ? "quiet" : "run",at,Signs.Small,white);
        }

        // While the dark shortens sight: who has something to see through it with.
        void NightSign(Group g,Vector2 at)
        {
            var aid=g.NightSight;
            if (aid==NightAid.None || Game.Map.SightShare(Game.Ticks)>=1) return;
            Sign("eye",at,Signs.Small,white);
            var size=Vector2.one*Cell(Signs.Small);
            if (new Rect(at-size*.5f,size).Contains(mouse)) hint=aid==NightAid.Thermal ? "Thermal sights · Sees in the dark" : "Night-vision goggles · Sees in the dark";
        }

        void UnitPicture(Group g,Rect box) => CardArt(box,g.Stats,false,g.Equipment);

        // The orders of the selection in one row: a sign and its word, the key and what it does under the mouse.
        void OrderRow(Group g)
        {
            Plate(orderRow,smoke,rim);
            Hitbox(orderRow,Action.Block);
            float width=orderRow.width/stripOrders.Count;
            // Either every order says its word or none does.
            bool worded=true;
            foreach (var order in stripOrders) worded&=Length(Upper(OrderWord(order.action,order.id,order.active,width)),Letters.Small)<=width-4;
            for (int i=0;i<stripOrders.Count;i++)
            {
                var (icon,action,effect,active,id,charges,note,enabled)=stripOrders[i];
                var cell=new Rect(orderRow.x+i*width,orderRow.y,width,orderRow.height);
                bool over=Hitbox(cell,enabled?action:Action.Block,id:id);
                int key=action==Action.Inspect ? 0 : id;
                string name=OrderName(action,id,active);
                if (action is Action.Withdraw or Action.FieldOrders || i==fixedOrders) Block(cell.x,cell.y+Gap,Hairline,cell.height-2*Gap,rim);
                if (over && enabled) Plate(Grow(cell,-2),smokeHot,rim);
                FlashKey(cell,action,id);
                if (action==Action.FireAtWill && play.Selection.Exists(Cued)) Paint(Grow(cell,-2),Fade(white,.24f*Beat));
                var tint=!enabled?Fade(plain,.4f):note!=null && !active?muted:active || over?white:plain;
                OrderCell(cell,icon,worded ? OrderWord(action,id,active,width) : null,play.Prefs.Keys.Letter(action,key),tint,charges);
                if (active) Underline(cell);
                if (!over || !play.Prefs.Hints.Enabled || !HelpReady) continue;
                if (action==Action.ForceTarget && play.CanDragAttack) effect=Join(effect," Drag to a house or town to storm it.");
                if ((action==Action.Unload || action==Action.Fly && active && id==(int)FlightStep.SetDown) && !SeveralSelected) effect=Game.ForecastLanding(g)?.Text ?? effect;
                if (action==Action.FieldPick && id==(int)FieldOp.Jam) effect=Join(Phrase("{0} supplies · ",Skirmish.FieldJob.Of(FieldOp.Jam).Price(Game.Own.Faction)),effect);
                SquadTip(cell,Upper(name),play.Prefs.Keys.Hint(action,key),effect,note);
            }
        }

        // The key above, the sign with what is left beside it, the word at the foot while there is room for it.
        void OrderCell(Rect cell,string icon,string name,string letter,Color32 tint,int charges=-1)
        {
            string word=name==null ? null : Upper(name);
            bool said=word!=null && Length(word,Letters.Small)<=cell.width-4;
            float y=said ? cell.y+cell.height*.36f : cell.center.y, sign=Cell(Signs.Middle);
            Sign(icon,new Vector2(cell.center.x,y),Signs.Middle,tint);
            if (letter!=null) Text(letter,cell.x+6,cell.y+Tall(Letters.Small)*.8f,Letters.Small,muted);
            if (charges>=0) Text(Number(charges),cell.center.x+sign*.5f+2,y-sign*.25f,Letters.Small,tint);
            if (said) Text(word,cell.center.x,cell.yMax-Tall(Letters.Small)*.9f,Letters.Small,tint,align:Align.Center);
        }

        string OrderWord(Action action,int id,bool active,float width)
        {
            string name=OrderName(action,id,active);
            return Length(Upper(name),Letters.Small)>width-4 ? BattleKeys.Caption(action,action==Action.Inspect ? 0 : id,true) : name;
        }

        string OrderName(Action action,int id,bool active) => action switch
        {
            // One toggle keeps one name. The line under it says that it is on.
            Action.FireAtWill => BattleKeys.Caption(Action.HoldFire),
            Action.Fly when active && id==(int)FlightStep.SetDown => "Out now",
            Action.Fly when active => "Cancel",
            Action.AimMission or Action.DroneStrike when active => "Cancel",
            Action.Patrol when active && id==0 => "Cancel",
            Action.Land when active => "Land now",
            _ => BattleKeys.Caption(action,action==Action.Inspect ? 0 : id)
        };

        // Help stands above what it explains, inside the field.
        void SquadTip(Rect about,string title,string key,string effect,string note=null)
        {
            if (!play.Prefs.Hints.Enabled || !HelpReady) return;
            float width=Points(304,232), inner=width-24;
            float height=Tall(Letters.Body)*2+16+WrappedCopy(effect,inner);
            if (!string.IsNullOrEmpty(note)) height+=8+WrappedCopy(note,inner);
            float x=Mathf.Clamp(about.center.x-width*.5f,Edge,column.Numbers.x-Gap-width);
            float space=play.Message!=null || play.Paused && !PauseInBar || play.Mode!=Tool.Select ? 60 : Gap;
            var box=new Rect(x,about.y-height-(about.x>panel.xMax?space:Gap),width,height);
            HelpPlate(box);
            float left=box.x+12, y=box.y+Tall(Letters.Body)+2;
            Text(title,left,y,Letters.Body,white,max:inner-KeySpace(key??"Click"));
            KeyLabel(key??"Click",box.xMax-12,y);
            y+=Tall(Letters.Body)+2;
            y+=WrappedCopy(effect,inner,left,y,plain);
            if (!string.IsNullOrEmpty(note)) WrappedCopy(note,inner,left,y+8,white);
        }
    }
}
