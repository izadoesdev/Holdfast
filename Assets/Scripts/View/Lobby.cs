using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        const int ListChoice=-2,MissingHost=-3;
        int lanChoice,lanFirstRow,lanShownFirstRow;
        bool chooseNearby;
        (string address,LanOffer offer) lanHost;
        readonly (string address,LanOffer offer)[] lanRows=new (string,LanOffer)[3];
        bool LanCanStart => play.Lan.Hosting && play.Lan.Stage==LanStage.Ready && play.Lan.StartBlocker==null;
        // Revisions are positive. The sign distinguishes Ready from Not ready on the same revision.
        internal int LanReadyId => play.Lan.Seats[play.Lan.LocalSeat].Ready ? -play.Lan.Revision : play.Lan.Revision;

        // Poll runs before input. Resolve the host that was drawn, even if its row moved.
        int FindLanHost((string address,LanOffer offer) shown,bool continuous=false)
        {
            var lan=play.Lan;
            int index=System.Array.IndexOf(lan.Found,shown.address);
            if (index<0) return -1;
            var offer=lan.Offer(index);
            // Neither a delayed click nor rediscovery may turn a full lobby or live battle into a new join.
            if (!continuous && (offer.Battle!=shown.offer.Battle || shown.offer.Open==0 && offer.Open>0)) return -1;
            return offer.Name==shown.offer.Name && offer.Protocol==shown.offer.Protocol ? index : -1;
        }

        internal int DisplayedLanHost(int id)
        {
            // A rejected click must not leave Enter aimed at Host or an old address.
            chooseNearby=false;
            lanChoice=ListChoice;
            int row=id-lanShownFirstRow;
            if ((uint)row>=lanRows.Length) return -1;
            lanHost=lanRows[row];
            int index=FindLanHost(lanHost);
            lanChoice=index<0 ? MissingHost : id+1;
            return index;
        }

        internal void FocusLanAddress() { lanChoice=-1; chooseNearby=false; menuKey=default; }

        void RefreshLanHost()
        {
            // While discovery is silent, remember the host but give Enter no target.
            if (lanChoice<=0 && lanChoice!=MissingHost) return;
            int index=FindLanHost(lanHost,continuous:lanChoice>0);
            if (index<0) { lanChoice=MissingHost; return; }
            // Keep the selected host on the same row when earlier games disappear.
            if (lanChoice>0) lanFirstRow=Mathf.Max(0,lanFirstRow+index+1-lanChoice);
            SelectNearby(index);
        }

        void MoveLanChoice(int step)
        {
            var lan=play.Lan;
            chooseNearby=false;
            menuKey=default;
            RefreshLanHost();
            int count=lan.Found.Length;
            if (lanChoice is ListChoice or MissingHost)
                lanChoice=count==0 ? -1 : Mathf.Min(count,lanFirstRow+(step>0?1:lanRows.Length));
            else lanChoice=(lanChoice+1+step+count+2)%(count+2)-1; // Address, Host, then the game list.
            if (lanChoice>0) SelectNearby(lanChoice-1);
        }

        void SelectNearby(int index)
        {
            chooseNearby=false;
            lanChoice=index+1;
            lanHost=(play.Lan.Found[index],play.Lan.Offer(index));
        }

        string displayedLanAddress;
        float addressCopiedUntil;
        internal void CopyLanAddress()
        {
            // The host can switch networks between drawing the button and handling the click.
            if (displayedLanAddress==null || displayedLanAddress!=play.Lan.ShareAddress) return;
            GUIUtility.systemCopyBuffer=displayedLanAddress;
            addressCopiedUntil=Time.unscaledTime+2;
        }

        internal void LanPage(int step)
        {
            int next=Mathf.Max(0,lanShownFirstRow+step*lanRows.Length);
            if (next==lanShownFirstRow || next>=play.Lan.Found.Length) return;
            lanFirstRow=next;
            if (lanChoice<0) return;
            SelectNearby(next);
        }

        internal void ResetMenuFocus() { MenuFocus=SeatMenu=0; PointerMenu(); }

        (Action action,int id) menuKey,primaryKey;
        internal void PointerMenu() { menuKey=default; settingsFocus=-1; }

        // Tab follows the controls actually drawn, including host-only actions. It starts from the one Enter would press.
        internal void MenuStep(int step)
        {
            if (!LayoutCurrent) return;
            var key=menuKey==default ? primaryKey : menuKey;
            // The same control can stand twice on a page, as a link and as a block. The keys know it at its first place.
            int First((Action,int) control) => hits.FindIndex(fieldHits,hit=>(hit.action,hit.id)==control);
            int index=First(key);
            int count=hits.Count-fieldHits;
            if (step!=0 && menuKey==default && play.Lan.Stage==LanStage.Browse && lanChoice>0)
                index=hits.FindIndex(fieldHits,c=>c.action==Action.LanChoose && c.id==lanChoice-1);
            if (step==0)
            {
                if (menuKey!=default && index<fieldHits) return;
                if (key!=default) play.Act(key.action,key.id);
                return;
            }
            chooseNearby=false;
            if (index<fieldHits) index=step>0?fieldHits-1:hits.Count;
            for (int j=0;j<count;++j)
            {
                index=fieldHits+(index-fieldHits+step+count)%count;
                var hit=hits[index];
                if (hit.action is Action.Block or Action.Moment || play.Menu==Panel.Guide && hit.action==Action.GuidePage ||
                    First((hit.action,hit.id))!=index) continue;
                if (hit.action==Action.LanChoose) { DisplayedLanHost(hit.id); menuKey=default; return; }
                menuKey=(hit.action,hit.id);
                return;
            }
        }

        void ShowMenuKey()
        {
            if (menuKey==default) return;
            for (int i=fieldHits;i<hits.Count;i++)
                if ((hits[i].action,hits[i].id)==menuKey) { Border(hits[i].rect,white,2); return; }
            menuKey=default;
        }

        // A roster change can reuse a seat. Never carry a pending edit over to its next player.
        internal int SeatMenu { get; private set; }
        int seatRevision;
        internal bool ChoosingSeat => SeatMenu!=0 && play.Lan.MenuRevision==seatRevision;
        internal void EditSeats(int id)
        {
            SeatMenu=ChoosingSeat && id==SeatMenu?0:id;
            seatRevision=play.Lan.MenuRevision;
            menuKey=default;
        }

        void SeatName(string name,float x,float cy,float room,Color32 color) =>
            Text(name,x,cy,Letters.Body,color,Type.Heavy,max:room);

        static readonly string[] seating={"Co-op","Split armies","Free-for-all","2 vs 2","Custom"};
        static readonly string[] seatingHelp={
            "Share one army against the computer.",
            "Divide players evenly between two armies.",
            "Give each player a separate army as they join.",
            "Four armies, two on each side.",
            "Choose the armies and who plays together."};

        // An army in the lobby: its soldier over its flag and name, and above him everyone who commands it.
        void LobbyArmy(Rect cell,int side)
        {
            var lan=play.Lan;
            var rules=lan.Rules;
            bool mine=lan.LocalSide==side;
            var body=new Rect(cell.x,cell.y,cell.width,ManLine);
            bool hot=Hitbox(body,Action.LanSide,mine ? null : "Join this army",side);
            var name=new Rect(cell.x,cell.yMax-29,cell.width,29);
            if (lan.Hosting && Hitbox(name,Action.LanEdit,"Change the country",MatchRules.IndexOf(side)+2)) Paint(name,raised);
            Soldier(cell,rules.FactionFor(side),rules.ArmyName(side),mine,hot);

            const float pitch=30;
            var row=new Rect(cell.x,cell.y-Gap-pitch+2,cell.width,pitch-2);
            void Player(string who,string sign,Color32 tint,bool over)
            {
                Paint(row,over?raised:Fade(ink,.82f));
                float x=row.x+Gap;
                if (sign!=null) { Sign(sign,new Vector2(x+8,row.center.y),Signs.Small,tint); x+=16+Gap; }
                float room=row.xMax-Gap-x;
                var size=Length(who,Letters.Body,Type.Heavy)>room ? Letters.Small : Letters.Body;
                if (size==Letters.Small && Length(who,size,Type.Heavy)>room)
                {
                    int space=who.LastIndexOf(' ');
                    if (space>0)
                    {
                        string shortName=who[..(space+2)]+".";
                        who=Length(shortName,size,Type.Heavy)<=room ? shortName : who[..space];
                    }
                }
                Text(who,x,row.center.y,size,tint,Type.Heavy,max:room);
                row.y-=pitch;
            }
            if (rules.IsAI(side)) Player("Computer",null,paper,false);
            for (int j=lan.Seats.Count-1;j>=0;j--)
            {
                var seat=lan.Seats[j];
                if (!seat.Connected || seat.Side!=side) continue;
                bool own=j==lan.LocalSeat;
                // A long name is cut. Resting on it shows the whole of it and whether this player is ready.
                string help=Join(seat.Name,seat.Host ? ", host" : null,seat.Ready ? ", ready" : ", not ready yet",lan.Hosting && !own ? ". Click to move" : null);
                bool over=Hitbox(row,lan.Hosting && !own ? Action.LanEdit : Action.Block,help,-j);
                Player(own ? "You" : seat.Name,seat.Ready ? "ack" : "clock",own ? friendlyMark : white,over);
            }
        }

        void SeatingRow(Rect row)
        {
            var lan=play.Lan;
            bool hot=lan.Hosting && Hitbox(row,Action.LanEdit,"Who commands which army",1);
            Text("Seating",row.x,row.center.y,Letters.Body,muted);
            string name=lan.Preset<0 ? seating[^1] : seating[lan.Preset];
            Text(name,lan.Hosting ? row.xMax-24 : row.xMax,row.center.y,Letters.Body,hot ? friendlyMark : white,Type.Heavy,Align.Right);
            if (lan.Hosting) Sign("more",new Vector2(row.xMax-8,row.center.y),Signs.Small,hot ? friendlyMark : muted);
        }

        // Takes the place of the battle's own settings until something is picked.
        void SeatChoices(Rect r)
        {
            var lan=play.Lan;
            var rules=lan.Rules;
            bool countries=SeatMenu>1;
            int side=MatchRules.SideAt(SeatMenu-2);
            float y=r.y+DeskPad;
            Text(SeatMenu==1 ? "Seating" : countries ? "Choose a country" : Join("Move ",lan.Seats[-SeatMenu].Name),r.x,y+16,Letters.Head,white,Type.Heavy,max:r.width-110);
            Button(new Rect(r.xMax-96,y-4,96,ControlHeight),"Cancel",Action.LanEdit);
            y+=48;
            bool Choice(Rect cell,Action action,int id,bool on)
            {
                bool hot=Hitbox(cell,action,id:id);
                Paint(cell,on?Fade(friendlyMark,.13f):hot?raised:Fade(white,.05f));
                if (on) Border(cell,friendlyMark);
                return hot;
            }
            if (SeatMenu==1)
            {
                float pitch=(r.yMax-y)/seating.Length;
                for (int i=0;i<seating.Length;i++,y+=pitch)
                {
                    int id=i==seating.Length-1?-1:i;
                    Choice(new Rect(r.x,y,r.width,pitch-4),Action.LanPreset,id,lan.Preset==id);
                    Text(seating[i],r.x+14,y+pitch*.28f,Letters.Body,white,Type.Heavy);
                    Text(seatingHelp[i],r.x+14,y+pitch*.68f,Letters.Body,muted,max:r.width-28);
                }
                return;
            }
            int count=countries?MatchRules.FactionCount:rules.TeamCount;
            float half=(r.width-Gap)*.5f;
            for (int i=0;i<count;i++)
            {
                int army=MatchRules.SideAt(i);
                var faction=countries?(Faction)i:rules.FactionFor(army);
                var cell=new Rect(r.x+i%2*(half+Gap),y+i/2*(PlayHeight+Gap),half,PlayHeight);
                Choice(cell,countries?Action.LanFaction:Action.LanSide,countries?i:army,
                    countries?rules.FactionFor(side)==faction:lan.Seats[-SeatMenu].Side==army);
                ArmyFlag(faction,cell.x+14,cell.center.y,30);
                Text(countries?MatchRules.FactionName(faction):rules.ArmyName(army),cell.x+56,cell.center.y,Letters.Body,white,Type.Heavy);
            }
            if (!countries) Button(new Rect(r.x,y+2*(PlayHeight+Gap),r.width,PlayHeight),"Remove from the lobby",Action.LanKick,id:-SeatMenu);
        }

        // The host gives the address away. It stands beside the page's name.
        void ShareAddress(float x)
        {
            if (!play.Lan.Hosting) return;
            string address=play.Lan.ShareAddress;
            if (address!=displayedLanAddress) { displayedLanAddress=address; addressCopiedUntil=0; }
            float cy=Edge+ControlHeight*.5f;
            if (address==null) { Text("This computer only",x,cy,Letters.Body,paper); return; }
            string text=Time.unscaledTime<addressCopiedUntil ? "Copied" : Join("Copy address ",address);
            Button(new Rect(x,Edge,Length(text,Letters.Body,Type.Heavy)+32,ControlHeight),text,Action.LanCopy);
        }

        string LobbyStatus
        {
            get
            {
                var lan=play.Lan;
                if (lan.Hosting) return LanCanStart ? "Everyone is ready." :
                    lan.InviteNotice!=null ? lan.StartBlocker : lan.Status;
                return string.IsNullOrEmpty(lan.Status) ? "The host sets up the battle. Pick your army, then say you're ready." : lan.Status;
            }
        }

        void LobbyAction(Rect go)
        {
            var lan=play.Lan;
            if (lan.Hosting) { Button(go,"Start battle",LanCanStart ? Action.LanStart : Action.Block,LanCanStart,key:LanCanStart ? "Enter" : null); return; }
            Button(go,lan.Seats[lan.LocalSeat].Ready ? "Not ready" : "Ready",Action.LanReady,true,LanReadyId,"Enter");
        }

        string joinError,shownFriend;
        float copiedUntil;

        internal void ResetInvite()
        {
            joinError=shownFriend=null;
            copiedUntil=0;
        }

        internal void JoinFriend()
        {
#if !UNITY_WEBGL
            joinError=FriendInvite.Decode(GUIUtility.systemCopyBuffer?.Trim(),out var code);
            if (joinError==null) play.Lan.JoinFriend(code);
#endif
        }

        internal void AnswerFriend(bool allow)
        {
            play.Lan.AnswerKnock(shownFriend,allow);
            shownFriend=null;
        }

        internal void RefreshInvite()
        {
#if !UNITY_WEBGL
            if (play.Lan.InviteNotice!=null && play.Lan.CanInvite) play.Lan.OpenInvite();
#endif
        }

        internal void NewCode()
        {
#if !UNITY_WEBGL
            copiedUntil=0;
            play.Lan.NewCode();
#endif
        }

        internal void CopyCode(int step)
        {
#if !UNITY_WEBGL
            var lan=play.Lan;
            copiedUntil=0;
            if (step<0) { lan.CancelCopy(); return; }
            string code=lan.CopyInvite(step==1);
            if (code==null) return;
            GUIUtility.systemCopyBuffer=code;
            copiedUntil=Time.unscaledTime+3;
#endif
        }

        void FriendDesk(Rect nearby)
        {
            var box=new Rect(nearby.x-Gap-nearby.width,nearby.y,nearby.width,nearby.height);
            PanelPlate(box,desk);
            float x=box.x+DeskPad,y=box.y+DeskPad,width=box.width-2*DeskPad;
            Text("Play over the internet",x,y+20,Letters.Head,white,Type.Heavy);
            y+=56;
            Text("Your name",x,y+10,Letters.Body,muted);
            var name=new Rect(x,y+30,width,ControlHeight);
            bool editing=play.PlayerEdit!=null;
            bool hot=MenuHit(name,Action.FriendName);
            Paint(name,Fade(ink,.8f));
            Border(name,editing || hot?white:keyline);
            string value=editing ? Join(play.PlayerEdit,"|") : play.Lan.PlayerName;
            Text(value,x+10,name.center.y,Length(value,Letters.Body)>width-84 ? Letters.Small : Letters.Body,white,max:width-84);
            Text(editing?"Done":"Edit",name.xMax-12,name.center.y,Letters.Body,friendlyMark,Type.Heavy,Align.Right);
            var paste=new Rect(x,name.yMax+2*Gap,width,PlayHeight);
            Button(paste,"Paste a code and join",Action.JoinFriend);
            if (joinError!=null) Paragraph(joinError,x,paste.yMax+Gap,width,Letters.Body,white);
            var invite=new Rect(x,box.yMax-DeskPad-PlayHeight,width,PlayHeight);
            const string warning="Asks your router to let friends in. "+LanSession.AddressNotice;
            float note=Paragraph(warning,0,0,width,Letters.Body,default);
            y=invite.y-note-2*Gap;
            Block(box.x,y-2*Gap,box.width,Hairline,fieldRule);
            Paragraph(warning,x,y,width,Letters.Body,paper);
            Button(invite,"Invite a friend",Action.InviteFriend);
        }

        string FriendStatus(LanSeat seat) => Join(seat.Name,seat.Connected ? " is rejoining" : " is offline · Waiting to rejoin");

        void FriendControls(float top,float width)
        {
#if !UNITY_WEBGL
            var lan=play.Lan;
            if (!lan.Hosting || lan.InviteNotice==null || !lan.Lobby && !lan.CanInvite) return;
            shownFriend=lan.KnockName;
            bool full=lan.Lobby && lan.Count()>=LanSession.MaxPlayers;
            bool confirm=lan.ConfirmCopy;
            string heading=shownFriend!=null ? "Wants to join" : full ? "Lobby full" :
                lan.Lobby ? "Invite a friend" : "Return code";
            string note=shownFriend ?? (full ? "All seats are taken." : confirm ? LanSession.AddressNotice :
                !lan.InviteOpen || lan.InviteNotice!=LanSession.AddressNotice ? lan.InviteNotice :
                lan.Lobby ? "Send the code privately. You decide who joins with the code." :
                lan.ReturningFriend is { } seat ? FriendStatus(seat) : "Only friends who played can return.");
            float x=Edge+DeskPad,inner=width-2*DeskPad,y=top+DeskPad;
            bool controls=shownFriend!=null || !full && !lan.AskingRouter;
            string name=shownFriend ?? lan.ReturningFriend?.Name;
            var size=name!=null && Length(name,Letters.Body)>inner ? Letters.Small : Letters.Body;
            float lines=Paragraph(note,0,0,inner,size,default);
            var frame=new Rect(Edge,top,width,2*DeskPad+32+lines+(controls ? ControlHeight+2*Gap : 0));
            PanelPlate(frame,desk);
            Text(heading,x,y+10,Letters.Body,white,Type.Heavy);
            Paragraph(note,x,y+32,inner,size,paper);
            if (!controls) return;
            var row=new Rect(x,frame.yMax-DeskPad-ControlHeight,inner,ControlHeight);
            float half=(inner-Gap)/2;
            var left=new Rect(x,row.y,half,row.height);
            var right=new Rect(x+half+Gap,row.y,half,row.height);
            if (shownFriend!=null)
            {
                Button(full ? row : left,"Decline",Action.AnswerFriend,id:-1);
                if (!full) Button(right,"Let in",Action.AnswerFriend,id:1);
            }
            else if (!lan.InviteOpen) Button(row,"Try again",Action.RefreshInvite);
            else if (confirm)
            {
                Button(left,"Cancel",Action.CopyCode,id:-1);
                Button(right,"Confirm copy",Action.CopyCode,id:1);
            }
            else
            {
                Button(left,lan.Lobby ? "New code" : "Refresh",lan.Lobby ? Action.NewCode : Action.RefreshInvite);
                Button(right,Time.unscaledTime<copiedUntil ? "Copied" : "Copy code",Action.CopyCode);
            }
#endif
        }

        void NearbyGames()
        {
            var lan=play.Lan;
            CampBackdrop();
            const float game=68;
            float width=Mathf.Min(DeskWidth+(Dense ? 80 : 0),(w-2*Edge-Gap)/2);
            float inner=width-2*DeskPad;
            var desk=Desk(lan.Stage!=LanStage.Browse ? 250 : Dense ? 526 : 486,width);
            float x=desk.x+DeskPad,y=desk.y+DeskPad,end=x+inner;
            PageTitle("Multiplayer");
            if (lan.Stage!=LanStage.Browse)
            {
                bool failed=lan.Stage==LanStage.Failed;
                if (lan.Hosting) FriendControls(2*Edge+ControlHeight,width);
                Text(failed?lan.Dropped?"Disconnected":"Can’t connect":lan.Stage==LanStage.Connecting?"Connecting":lan.Hosting?"Starting the battle":"Joining the battle",x,y+12,Letters.Head,white,Type.Heavy);
                float used=Paragraph(lan.Status,x,y+34,inner,Letters.Body,paper);
                if ((!failed || lan.CanRetry) && !lan.FriendGuest && lan.InviteNotice==null) Text(lan.HostAddress,x,y+46+used,Letters.Body,muted);
                var again=new Rect(x,desk.yMax-DeskPad-PlayHeight,inner,PlayHeight);
                if (!failed) { Button(again,"Cancel",Action.Back); return; }
                if (lan.CanRetry)
                {
                    Button(new Rect(x,again.y,190,PlayHeight),"Find games",Action.LanScan);
                    again.xMin+=190+Gap;
                }
                Button(again,lan.CanRetry?"Reconnect":"Find games",Action.LanRetry,true,key:"Enter");
                return;
            }
            FriendDesk(desk);
            for (int i=0;chooseNearby && menuKey==default && i<lan.Found.Length;i++)
                if (lan.OfferBlocker(i)==null) SelectNearby(i);
            RefreshLanHost();
            System.Array.Clear(lanRows,0,lanRows.Length);
            int count=lan.Found.Length,rows=lanRows.Length;
            if (count<=rows) lanFirstRow=0;
            else if (lanChoice>0) lanFirstRow=Mathf.Clamp(lanFirstRow,lanChoice-rows,lanChoice-1);
            else if (lanFirstRow>=count) lanFirstRow=(count-1)/rows*rows;
            lanShownFirstRow=lanFirstRow;
            Text("Games on your network",x,y+20,Letters.Body,muted);
            Button(new Rect(end-128,y,128,ControlHeight),"Refresh",Action.LanScan,key:"F5");
            y+=ControlHeight+10;
            Block(desk.x,y,desk.width,Hairline,fieldRule);
            if (count==0)
            {
                Text(!lan.Discovering ? "Can't look for games here" : lan.Scanning ? "Looking for games" : "No games found",x,y+72,Letters.Head,white,Type.Heavy);
                float used=Paragraph("Both computers have to be on the same network. Type the address below, or host a game yourself.",x,y+92,inner,Letters.Body,muted);
                // A Mac that was never allowed to, finds nothing and says nothing.
                if (lan.Discovering && !lan.Scanning && Application.platform==RuntimePlatform.OSXPlayer)
                    Paragraph("On a Mac, also check that Holdfast is on in System Settings > Privacy & Security > Local Network.",x,y+92+used+Gap,inner,Letters.Body,paper);
            }
            for (int i=lanFirstRow;i<Mathf.Min(count,lanFirstRow+rows);i++)
            {
                var offer=lan.Offer(i);
                lanRows[i-lanFirstRow]=(lan.Found[i],offer);
                var row=new Rect(desk.x+Gap,y+(i-lanFirstRow)*game+4,desk.width-2*Gap,game-4);
                bool selected=menuKey==default && lanChoice==i+1;
                bool join=lan.OfferBlocker(i)==null;
                bool hot=Hitbox(row,Action.LanChoose,id:i);
                if (selected) primaryKey=(Action.LanChoose,i);
                if (hot || selected) Paint(row,selected?Fade(friendlyMark,.13f):raised);
                if (selected) Border(row,friendlyMark);
                float left=row.x+10,right=row.xMax-10,top=row.y+21,low=row.y+45;
                Text(string.IsNullOrEmpty(offer.Name)?"Local game":offer.Name,left,top,Letters.Body,white,Type.Heavy,max:right-left-120);
                string info=offer.Compatible && offer.Map is District map && offer.Mode is BattleMode mode ?
                    Join(Vale.Title(map),", ",MatchRules.Title(mode)) : offer.Compatible ? lan.Found[i] : "One of you needs an update. Look on the title page.";
                Text(info,left,low,Letters.Body,muted,max:right-left-(join?110:0));
                Text(join ? offer.Battle?"Rejoin":"Join" : !offer.Compatible?"Other version":offer.Battle?"In battle":"Full",
                    right,top,Letters.Body,join ? selected || hot ? friendlyMark : white : muted,Type.Heavy,Align.Right);
                if (join && !offer.Battle) Text(Join(Number(offer.Open),offer.Open==1?" seat free":" seats free"),right,low,Letters.Body,muted,align:Align.Right);
            }
            y+=rows*game+Gap;
            if (count>rows)
            {
                if (lanFirstRow>0) Button(new Rect(x,y,110,ControlHeight),"Previous",Action.LanPage,id:-1);
                if (lanFirstRow+rows<count) Button(new Rect(end-110,y,110,ControlHeight),"Next",Action.LanPage,id:1);
            }
            else if (lan.BrowseNotice is string notice) Paragraph(notice,x,y,inner,Letters.Body,white);
            var host=new Rect(x,desk.yMax-DeskPad-PlayHeight,inner,PlayHeight);
            var field=new Rect(x,host.y-14-ControlHeight,inner,ControlHeight);
            Block(desk.x,field.y-14,desk.width,Hairline,fieldRule);
            Button(host,"Host on this network",Action.LanHost,lanChoice==0,key:lanChoice==0?"Enter":null);
            bool empty=lan.Address.Length==0,editing=lanChoice==-1;
            field.width-=empty ? 0 : 96+Gap;
            bool over=Hitbox(field,Action.LanAddress);
            Paint(field,Fade(ink,.8f));
            Border(field,editing || over?white:keyline);
            Text(empty?"Host address":lan.Address,field.x+12,field.center.y,Letters.Body,empty?muted:white);
            if (editing && (!play.MenuMotion || Mathf.Repeat(Time.unscaledTime,1)<.65f))
                Block(field.x+10+(empty?0:Length(lan.Address,Letters.Body)+6),field.y+9,2,field.height-18,friendlyMark);
            Button(new Rect(field.xMax-94,field.y+4,90,field.height-8),empty?"Paste":"Clear",empty?Action.LanPaste:Action.LanClear);
            if (!empty) Button(new Rect(end-96,field.y,96,field.height),lan.CanRejoin(lan.Address)?"Rejoin":"Join",Action.LanJoin,editing,key:editing?"Enter":null);
        }
    }
}
