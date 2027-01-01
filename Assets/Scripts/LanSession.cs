using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.InputSystem;
#endif

namespace Siltline
{
    internal enum LanStage { Idle, Browse, Waiting, Connecting, Ready, Loading, Playing, Failed }

    internal struct LanSeat
    {
        internal string Name;
        internal int Side, PingMs;
        internal bool Ready, Connected, Host;
    }

    // One authoritative clock. Seats persist independently of TCP connections.
    internal sealed partial class LanSession : IDisposable
    {
        enum Packet : byte
        {
            Hello, Setup, Roster, Ready, Side, Start, Loaded, Play, Frame, Ack, Ask, Commit,
            Refused, Handover, Clock, Ping, Pong, Disconnect, Sync, Caught, Propose, Vote, ReturnAddress, Point
        }
        enum Ballot : byte { None, Open, Passed, Rejected, Expired, Cancelled }
        enum Reason : byte { Full, Started, Removed, Invalid, Version, Map, Timeout, History, Changed, Duplicate, Declined, Busy }

        sealed class Peer
        {
            internal readonly LanLink Link;
            internal int Seat=-1, Ack, Ping;
            internal double Received=Now, PingAt, Stalled;
            internal uint? Hash, Checksum;
            internal int Cursor, Boundary=-1;
            internal bool Rejoining, Invited;
            internal System.Net.IPAddress Source;
            internal string Knock;
            internal Peer(LanLink link) => Link=link;
        }

        internal const int MaxPlayers=LanLink.MaxPlayers;
        const string BrowsePrompt="Choose a game or type its address";
        const int Hz=(int)(1f/Skirmish.Step), MaxPlayLag=2*Hz;
        internal const int MinuteTicks=60*Hz;
        // Even at 4x a guest can catch up through the normal connection timeout.
        const int LiveTimeout=15, MaxLiveLag=LiveTimeout*4*Hz;
        static double Now => (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;
        internal const string StoodStill="This computer hung for too long and lost the host. Reconnect to go on.";
        // By the calendar clock, because the other one may stop while a computer sleeps.
        DateTime polled;
        // Pings still to come until it is certain that the host kept this seat through the last stand-still.
        int unproven;
        readonly LanSeat[] seats=new LanSeat[MaxPlayers];
        readonly List<Peer> peers=new(MaxPlayers+1);
        readonly Guid[] tickets=new Guid[MaxPlayers];
        readonly List<(int tick,byte[] data)> history=new();
        // The busiest saved battle sent eight orders in four game seconds. The
        // stress run peaked at 102 at 4x. Bound one seat even across reconnects.
        const int OrdersPerSecond=256, HistoryBudget=64*1024*1024;
        readonly Queue<double>[] submissions=new Queue<double>[MaxPlayers];
        int historyLeft=HistoryBudget;
        const string Busy="Too many orders at once. Try again in a second.";

        bool AllowOrder(int seat,double now)
        {
            var times=submissions[seat]??=new Queue<double>();
            while (times.Count>0 && times.Peek()<=now-1) times.Dequeue();
            if (times.Count>=OrdersPerSecond) return false;
            times.Enqueue(now);
            return true;
        }

        // A partial handshake must not replace the last confirmed seat.
        (Guid token,string address,int port,int seat,int seed,int side) ticket;
        Guid pendingTicket;
        int port, goal, handovers;
        internal const int PairPreset=3;
        int seating=-1;
        internal int Preset => Rules.Pairs ? PairPreset : seating;
        bool rejoining, playReceived;
        readonly Queue<(int tick,byte[] data)> pending=new();
        readonly Queue<OrderBatch> awaitingReply=new(), awaitingTick=new();
        readonly Wire output=new(), input=new();
        LanLink link;
        Peer server;
        Skirmish game;
        int lastSent, confirmed, nextCheck, queuedBytes, ping, departures;
        float credit,arrivalGap,longestGap,reserve;
        int lastArrival;
        uint firstHash;
        bool greeted;

#if UNITY_5_3_OR_NEWER
        // FieldGame constructs this object before Unity's main-thread callbacks.
        static string Version => Application.version;
#else
        readonly string Version;
        internal LanSession(string build) => Version=build;
#endif

        string playerName;
        internal string PlayerName
        {
#if UNITY_5_3_OR_NEWER
            get => playerName ??= SavedOptions.MultiplayerName;
#else
            get => playerName ??= "Commander "+Guid.NewGuid().ToString("N").Substring(0,4);
#endif
            set { if (!Hosting && !Guest) playerName=LanLink.CleanName(value); }
        }
        internal string InviteNotice { get; private set; }
        internal bool FriendGuest => server?.Invited==true;
        int invitedSeats;
        bool Reserved(int i) => (invitedSeats & (1<<i))!=0 && tickets[i]!=Guid.Empty;

        internal LanSeat? ReturningFriend
        {
            get
            {
                if (Hosting && (Active || Stage==LanStage.Loading) && !Finished)
                    for (int i=1;i<MaxPlayers;i++)
                        if (Reserved(i) && !seats[i].Ready) return seats[i];
                return null;
            }
        }

        internal const string AddressNotice="Anyone with the code can see your internet address.";
        internal const string MovedInvite="The code you shared no longer works. Send the new code to anyone offline.";
        internal const string NoInvite="Your router won't let friends in. Ask your friend to host instead.";
#if !UNITY_WEBGL
        FriendListener friends;
        FriendInvite joining;
        FriendInvite warned;
        // The worker rebinds this local port and requests the same external one.
        internal int InvitePort { get; private set; }
        internal System.Net.IPEndPoint InviteEndpoint { get; private set; }
        CancellationTokenSource request;
        const string LostInvite="The invite connection was lost. Try again for a new code.";
        const string WaitingRouter="Waiting for your router…";
        internal bool AskingRouter => request!=null && friends==null;
        internal bool HasInvitedSeat
        {
            get
            {
                for (int i=1;i<MaxPlayers;i++)
                    if (Reserved(i)) return true;
                return false;
            }
        }

        internal bool CanInvite => Hosting && !Finished &&
            (Lobby && Count()<MaxPlayers || HasInvitedSeat);

        internal CancellationTokenSource BeginInvite()
        {
            if (!CanInvite || request!=null) return null;
            Set(Stage,InviteNotice=WaitingRouter);
            return request=new CancellationTokenSource();
        }

        void CloseInvite()
        {
            lock (inviteResults) request?.Cancel();
            request=null;
            ReadInvite();
            gateway=null;
            friends?.Dispose();
            friends=null;
            warned=null;
        }

        // A null result also reports a later loss of this particular lease.
        internal bool Invite(CancellationTokenSource requested,FriendListener opened)
        {
            if (requested==null || requested!=request || opened!=null && (Finished || friends!=null))
            { opened?.Dispose(); return false; }
            if (opened==null)
            {
                EndEntry(false);
                CloseInvite();
                Set(Stage,InviteNotice=InviteEndpoint==null ? NoInvite : LostInvite);
                // On the field only the menu shows the notice, and a friend who drops now can't return.
                if (Active) Feedback?.Invoke(InviteNotice);
                return false;
            }
            InvitePort=opened.LocalPort;
            friends=opened;
            if (!Lobby) friends.EndEntry(false);
            return UpdateInvite(requested,opened.Return.IPv4);
        }

        // The lease worker posts a new address to the game thread. Never put it
        // on the LAN, in the shared roster, or in replay history.
        internal bool UpdateInvite(CancellationTokenSource requested,System.Net.IPEndPoint endpoint)
        {
            if (requested!=request || friends==null || Finished) return false;
            bool moved=InviteEndpoint!=null && !endpoint.Equals(InviteEndpoint);
            if (!endpoint.Equals(friends.Return.IPv4)) friends.Move(endpoint);
            InviteEndpoint=endpoint;
            warned=null;
            foreach (var p in peers)
                if (p.Invited && p.Seat>0) SendAddress(p);
            Set(Stage,InviteNotice=moved ? MovedInvite :
                Lobby ? AddressNotice : "Friends can reconnect. Send the return code to anyone offline.");
            if (moved && Active) Feedback?.Invoke(InviteNotice);
            return true;
        }

        void SendAddress(Peer p)
        {
            if (friends==null) return;
            Begin(Packet.ReturnAddress).Text((friends.Current ?? friends.Return).Code());
            p.Link.Send(Payload);
        }

        internal void NewCode()
        {
            if (Hosting && Lobby && friends!=null) EndEntry();
        }

        // Show the warning first. Only a second action can reach the clipboard.
        internal string CopyInvite(bool confirmed)
        {
            if (!CanInvite) return null;
            if (friends==null) { Status=AskingRouter ? WaitingRouter : InviteEndpoint==null ? NoInvite : LostInvite; return null; }
            var code=friends.Current ?? friends.Return;
            if (!confirmed || warned!=code)
            {
                warned=code;
                Status=AddressNotice;
                return null;
            }
            warned=null;
            InviteNotice=AddressNotice;
            return code.Code();
        }
#endif
        Peer Knock => peers.Find(p=>p.Knock!=null);
        internal string KnockName => Knock?.Knock;
        internal void AnswerKnock(string name,bool allow)
        {
            var p=Knock;
            if (p==null || !ReferenceEquals(name,p.Knock)) return;
            p.Knock=null;
            if (!allow || !Lobby || !p.Link.Connected)
            {
                Drop(p,Reason.Declined);
#if !UNITY_WEBGL
                if (!allow) friends?.Refuse(p.Source,Now);
#endif
                if (!allow) EndEntry();
                return;
            }
            SeatGuest(p,name,Guid.Empty);
        }

        internal LanStage Stage { get; private set; }
        internal bool Hosting { get; private set; }
        internal bool Guest { get; private set; }
        internal bool Active => Stage==LanStage.Playing;
        bool Finished => Active && game.Winner!=0;
        internal bool Lobby => Stage is LanStage.Waiting or LanStage.Ready;
        internal bool NeedsBuild => Stage==LanStage.Loading && game==null;
        // Acknowledgements measure guest lag. They never gate the host clock.
        internal bool GuestBehind => Hosting && Active && !Finished && game.Ticks-Confirmed>=Hz;
        // Nothing has come from the host for longer than a second and a half of battle.
        internal bool HostQuiet => Guest && Active && !Finished && !Paused && !rejoining && arrivalGap>1.5f*Speed*Hz;
        internal int Confirmed
        {
            get
            {
                if (!Hosting || !Active) return confirmed;
                int tick=lastSent;
                foreach (var p in peers) if (p.Seat>=0 && !p.Rejoining) tick=Math.Min(tick,p.Ack);
                return tick;
            }
        }
        internal string Address { get; private set; }="";
        internal string LocalAddress => link?.LocalAddress ?? "";
        internal string HostAddress => Hosting ? LocalAddress : Address;
        internal string ShareAddress => Lobby && HostAddress.Length>0 && !HostAddress.StartsWith("127.",StringComparison.Ordinal)
            ? HostAddress : null;
        internal bool Discovering => link?.Discovering==true;
        internal bool Scanning => link?.Scanning==true;
        internal bool CanRetry { get; private set; }
        internal string[] Found => link?.Found ?? Array.Empty<string>();
        internal LanOffer Offer(int index) => link?.Offer(index) ?? default;
        string status="", blockedHost, addressError;
        internal string BrowseNotice => status==BrowsePrompt ? null : status;
        internal string Status
        {
            get => status==BrowsePrompt && Found.Length>0 && Scanning ? "Refreshing nearby games..." : status;
            private set { status=value; blockedHost=null; }
        }
        internal District Map { get; private set; } = District.RedSalt;
        internal MatchRules Rules { get; private set; }
        internal int Seed { get; private set; }
        internal bool Paused { get; private set; }
        internal float Speed { get; private set; }=1;
        internal event System.Action<string> Feedback;
        // A place one friend shows the others, and a friend's order to the army they share. Only the view reads
        // them: neither is part of the battle or of its history.
        internal event System.Action<int,UnityEngine.Vector2> Pointed;
        internal event System.Action<int,BattleOrder> Ordered;
        internal int Revision { get; private set; }
        // The controls can change without a settings revision, including a seat being reused.
        internal int MenuRevision { get; private set; }
        internal bool Versus => Rules.Versus;
        internal IReadOnlyList<LanSeat> Seats => seats;
        internal int LocalSeat { get; private set; }=-1;
        internal int LocalSide => LocalSeat<0 || seats[LocalSeat].Side==0 ? 1 : seats[LocalSeat].Side;
        internal int HandoverTick { get; private set; }=-1;
        internal string StartBlocker
        {
            get
            {
                if (!Lobby || Count()==1)
                {
                    if (Stage==LanStage.Waiting && !Discovering && ShareAddress!=null)
                        return "Copy the host address to invite guests.";
                    return "Waiting for a guest";
                }
                foreach (var seat in seats)
                    if (seat.Connected && !seat.Ready) return "Waiting for "+seat.Name;
                return null;
            }
        }

        internal int Count(int side=0,bool playing=false)
        {
            int n=0;
            foreach (var seat in seats) if (seat.Connected && (!playing || seat.Ready) && (side==0 || seat.Side==side)) n++;
            return n;
        }

        void Set(LanStage stage,string status)
        {
            ++MenuRevision;
            Stage=stage;
            Status=status;
        }

        internal void Quit()
        {
            Dispose();
#if !UNITY_WEBGL
            // Only process shutdown waits for the router to delete its mapping.
            inviteWorker?.Wait(2000);
#endif
        }

        public void Dispose()
        {
            if (Guest && Finished && confirmed==game.Ticks) ticket=default;
#if !UNITY_WEBGL
            CloseInvite();
            InviteNotice=null;
            joining=null;
            InvitePort=0;
            InviteEndpoint=null;
#endif
            link?.Dispose();
            foreach (var p in peers) p.Link.Dispose();
            peers.Clear();
            pending.Clear();
            ClearOrders();
            history.Clear();
            historyLeft=HistoryBudget;
            Array.Clear(submissions,0,submissions.Length);
            invitedSeats=0;
            Array.Clear(tickets,0,tickets.Length);
            pendingTicket=default;
            addressError=null;
            goal=handovers=0;
            seating=-1;
            rejoining=playReceived=false;
            Array.Clear(seats,0,seats.Length);
            link=null;
            server=null;
            game=null;
            Hosting=Guest=greeted=Paused=CanRetry=false;
            Speed=1;
            clockRevision=0;
            FinishVote(Ballot.None);
            Rules=default;
            credit=arrivalGap=longestGap=reserve=0;
            lastArrival=0;
            LocalSeat=HandoverTick=-1;
            lastSent=confirmed=Revision=queuedBytes=unproven=0;
            nextCheck=Hz;
            Set(LanStage.Idle,"");
        }

        // The last failure ended a battle under way, not an attempt to get into one.
        internal bool Dropped { get; private set; }

        void Fail(string message,bool retry=true)
        {
            Dropped=Active;
            bool canRetry=Guest && retry;
#if !UNITY_WEBGL
            if (joining!=null && message==FriendInvite.Unreachable && HasFriendSeat)
                message=FriendInvite.Reconnect;
            var retryInvite=canRetry ? joining : null;
#endif
            Dispose();
#if !UNITY_WEBGL
            joining=retryInvite;
#endif
            CanRetry=canRetry;
            Set(LanStage.Failed,message);
        }

        void Lost(string message) => Fail(unproven>0 ? StoodStill : message);

        void Fail(Reason reason)
        {
            if (reason==Reason.Removed && Revision>0 && CanRejoin(Address)) ticket=default;
            // The host may still see the old connection while a seat is being reclaimed.
            if ((reason==Reason.Started || reason==Reason.Full && server?.Invited!=true) && CanRejoin(Address))
                Fail("Your seat is unavailable. Check with the host, then try reconnecting.");
            else if (reason==Reason.Timeout) Lost(Message(reason));
            else Fail(Message(reason),reason is Reason.Invalid or Reason.Duplicate or Reason.Busy);
        }

        internal void Retry()
        {
            if (!CanRetry) return;
#if !UNITY_WEBGL
            if (joining!=null) { JoinFriend(joining); return; }
#endif
            Join(Address,port);
        }

        internal void Browse(int port=LanLink.Port)
        {
            Dispose();
            if (!LanLink.Supported) { Fail("LAN play requires the desktop game."); return; }
            link=new LanLink();
            this.port=port;
            link.Browse(port);
            if (link.Error!=null) { Fail(link.Error); return; }
            Set(LanStage.Browse,BrowsePrompt);
        }

        internal void Rescan()
        {
            if (Stage!=LanStage.Browse) return;
            link.Rescan();
            Status=addressError ?? BrowsePrompt;
        }

        internal void ConfigureHost()
        {
            Dispose();
            Hosting=true;
        }

        bool CheckArithmetic()
        {
            if (BattleMath.FloatMode!=null) return true;
            Fail("This computer failed the check that keeps a LAN battle the same for everyone. Restart the game.",retry:false);
            return false;
        }

        internal void Host(District map,MatchRules rules,int port=LanLink.Port)
        {
            if (!CheckArithmetic()) return;
            ConfigureHost();
            link=new LanLink();
            link.Host(port);
            if (link.Error!=null) { Fail(link.Error); return; }
            Seed=Environment.TickCount;
            LocalSeat=0;
            seats[0]=new LanSeat { Name=PlayerName, Side=1, Host=true, Ready=true, Connected=true };
            Set(LanStage.Waiting,"Waiting for guests");
            Configure(map,rules);
        }

        void EditAddress(string text,bool paste=false)
        {
            if (Stage!=LanStage.Browse) return;
            if (paste && !LanLink.TryAddress(text,out _))
            {
                Status=addressError="Paste the host's address or type it again.";
                return;
            }
            if (text.Length>LanLink.MaxAddressLength)
            {
                Status=addressError="The address is too long. Use Backspace or Clear to correct it.";
                return;
            }
            addressError=null;
            Address=text;
            Status=BrowsePrompt;
        }

        internal void ClearAddress() => EditAddress("");

#if UNITY_5_3_OR_NEWER
        internal void PasteAddress()
        {
            if (Stage!=LanStage.Browse) return;
            EditAddress(GUIUtility.systemCopyBuffer?.Trim(),paste:true);
        }

        internal bool Edit(Keyboard keyboard)
        {
            if (Stage!=LanStage.Browse) return false;
            if (keyboard.deleteKey.wasPressedThisFrame) ClearAddress();
            else if (keyboard.backspaceKey.wasPressedThisFrame) EditAddress(Address.Length==0 ? "" : Address.Substring(0,Address.Length-1));
            else if (keyboard.vKey.wasPressedThisFrame && (keyboard.ctrlKey.isPressed || keyboard.leftMetaKey.isPressed))
                PasteAddress();
            else
            {
                for (int i=0;i<10;i++)
                    if (keyboard[i==0 ? Key.Digit0 : Key.Digit1+i-1].wasPressedThisFrame ||
                        keyboard[Key.Numpad0+i].wasPressedThisFrame)
                    { EditAddress(Address+(char)('0'+i)); return true; }
                if (!keyboard.periodKey.wasPressedThisFrame && !keyboard.numpadPeriodKey.wasPressedThisFrame) return false;
                EditAddress(Address+".");
            }
            return true;
        }

#endif
        bool Returning()
        {
#if !UNITY_WEBGL
            // Only the TLS peer that proved the seat key may receive the ticket.
            if (server?.Invited==true) return link.InviteSeat!=0;
#endif
            return CanRejoin(Address);
        }

        internal bool CanRejoin(string address) => address==ticket.address && (port==ticket.port || server?.Invited==true) && ticket.token!=Guid.Empty;

        internal string OfferBlocker(int index)
        {
            var offer=Offer(index);
            if (!offer.Compatible) return "Everyone needs the same version. Check Updates on the main menu.";
            if (offer.Battle) return CanRejoin(Found[index]) ? null : Message(Reason.Started);
            return offer.Open==0 ? Message(Reason.Full) : null;
        }

        internal void JoinOffer(int index)
        {
            if (Stage!=LanStage.Browse) return;
            if ((uint)index>=Found.Length) { Status="That host is no longer listed. Scan again."; return; }
            string blocker=OfferBlocker(index);
            if (blocker==null) { Connect(Found[index],port); return; }
            Status=blocker;
            blockedHost=Found[index];
        }

        internal void Join(string address,int port=LanLink.Port)
        {
            if (addressError!=null && address==Address) { Status=addressError; return; }
            if (!LanLink.TryAddress(address,out _)) { Status="Type the host's address"; return; }
            Connect(address,port);
        }

#if !UNITY_WEBGL
        bool HasFriendSeat => ticket.address=="" && ticket.token!=Guid.Empty;

        internal void JoinFriend(FriendInvite invite)
        {
            if (!CheckArithmetic()) return;
            if (invite.Key==null && !HasFriendSeat) { Fail(FriendInvite.NoSeat,false); return; }
            var connection=new LanLink();
            connection.JoinFriend(invite,HasFriendSeat ? ticket.token : Guid.Empty,ticket.seat);
            BeginGuest(connection,"",invite.IPv4.Port,true);
            joining=invite;
        }
#endif

        void Connect(string address,int port)
        {
            if (!CheckArithmetic()) return;
            var connection=new LanLink();
            connection.Join(address,port);
            if (connection.Error!=null)
            {
                connection.Dispose();
                if (Stage==LanStage.Browse) Status=connection.Error;
                else Fail(connection.Error,retry:false);
                return;
            }
            BeginGuest(connection,address,port,false);
        }

        void BeginGuest(LanLink connection,string address,int port,bool invited)
        {
            Dispose();
            Guest=true;
            Address=address;
            this.port=port;
            link=connection;
            server=new Peer(link) { Invited=invited };
            polled=DateTime.UtcNow;
            Set(LanStage.Connecting,invited ? "Connecting to your friend" : "Connecting to "+address);
        }

        static void Check(bool valid) => Wire.Check(valid);

        Wire Begin(Packet type)
        {
            output.Write().Byte((byte)type);
            return output;
        }

        Wire Begin(Packet type,int first)
        {
            Begin(type).Int(first);
            return output;
        }

        ReadOnlySpan<byte> Payload => output.Bytes;

        internal bool SameVersion(string version) => version==Version;
        bool SameBuild(Wire w) => w.Hash(LanLink.Protocol)==LanLink.Protocol && SameVersion(w.Text(Version));

        void WriteSeat(int seat,Guid token,bool returning)
        {
            SameBuild(Begin(Packet.Setup));
            output.Byte(seat);
            output.Int(Seed);
            output.Token(token);
            output.Bit(returning);
        }

        void Broadcast(bool remember=false)
        {
            var packet=Payload;
            if (remember && historyLeft>=0)
            {
                // Charge the array and list entry too. A partial replay cannot
                // restore a seat, but everyone connected can keep playing.
                if (Hosting) historyLeft-=packet.Length+64;
                if (historyLeft<0) history.Clear();
                else history.Add((game.Ticks,packet.ToArray()));
            }
            foreach (var p in peers)
                if (p.Seat>=0 && !p.Rejoining) p.Link.Send(packet);
        }

        void Setup(District map,MatchRules rules)
        {
            Map=Vale.Normalize(map);
            Rules=rules;
        }

        int EmptyTeams(int count)
        {
            int mask=0;
            for (int i=0;i<count;i++)
                if (Count(MatchRules.SideAt(i))==0) mask|=1<<i;
            return mask;
        }

        // Only the selected battle options may change. Use the current seats and their armies.
        internal void ApplySettings(District map,MatchRules settings) =>
            Configure(map,Rules.With(settings.Mode,settings.Minutes,settings.Supplies,settings.Rival,settings.TownPreset,
                alderFaction:settings.AlderFaction,thornFaction:Rules.FactionFor(-1),sky:settings.Sky));

        void Configure(District map,MatchRules rules,bool moved=false,int? teams=null,bool? pairs=null)
        {
            if (!Hosting || !Lobby) return;
            int count=teams??rules.TeamCount;
            rules=rules.Armies(count,EmptyTeams(count),pairs??rules.Pairs);
#if UNITY_5_3_OR_NEWER
            rules=SavedOptions.WithOpeningHistory(map,rules);
#endif
            if (!moved && Revision!=0 && Map==Vale.Normalize(map) && Rules.Equals(rules)) return;
            Setup(map,rules);
            Roster(true);
        }

        internal void Arrange(int teams,int? preset=null)
        {
            if (!Hosting || !Lobby || teams is <2 or >4 || preset is <-1 or >PairPreset) return;
            seating=preset??-1;
            teams=seating switch { -1=>teams, 2=>Math.Max(2,Count()), PairPreset=>4, _=>2 };
            int next=0;
            bool moved=false;
            for (int i=0;i<MaxPlayers;i++)
            {
                ref var seat=ref seats[i];
                if (!seat.Connected) continue;
                int index=MatchRules.IndexOf(seat.Side);
                if (seating>=0) index=seating==0 ? 0 : next++%teams;
                int side=MatchRules.SideAt(index%teams);
                moved|=seat.Side!=side;
                seat.Side=side;
            }
            Configure(Map,Rules,moved,teams,preset.HasValue ? preset==PairPreset : Rules.Pairs);
        }

        internal void SetFaction(int side,Faction faction)
        {
            if (Rules.HasSide(side) && (uint)faction<MatchRules.FactionCount) Configure(Map,Rules.WithFaction(side,faction));
        }

        internal void SetSide(int seat,int side)
        {
            if (!Hosting || !Lobby || (uint)seat>=MaxPlayers || !seats[seat].Connected ||
                !Rules.HasSide(side) || seats[seat].Side==side) return;
            seating=-1;
            seats[seat].Side=side;
            Configure(Map,Rules,true);
        }

        internal void RequestSide(int side)
        {
            if (!Guest || Stage!=LanStage.Ready || !Rules.HasSide(side)) return;
            Begin(Packet.Side,Revision).Side(side);
            link.Send(Payload);
        }

        internal void SetReady(bool ready)
        {
            if (!Guest || Stage!=LanStage.Ready) return;
            Begin(Packet.Ready,Revision).Bit(ready);
            link.Send(Payload);
        }

        void ForgetSeat(int seat)
        {
            tickets[seat]=Guid.Empty;
            // Keep the displayed names stable in a battle, even after removal.
            if (Lobby) invitedSeats&=~(1<<seat);
#if !UNITY_WEBGL
            else if (!HasInvitedSeat) CloseInvite();
#endif
        }

        internal void Kick(int seat)
        {
            if (!Hosting || seat<=0 || seat>=MaxPlayers) return;
            if (!seats[seat].Connected) { ForgetSeat(seat); return; }
            foreach (var p in peers)
                if (p.Seat==seat)
                {
                    Drop(p,Reason.Removed);
                    if (Lobby) EndEntry();
                    return;
                }
        }

        void EndEntry(bool renew=true)
        {
#if !UNITY_WEBGL
            warned=null;
            if (friends==null) return;
            friends.EndEntry(renew && Lobby);
            if (Lobby && renew) Set(Stage,InviteNotice="The code you shared no longer works.");
#endif
            for (int i=peers.Count-1;i>=0;i--)
                if (peers[i].Invited && peers[i].Seat<0) Drop(peers[i],Lobby ? Reason.Changed : Reason.Started);
        }

        // The low four bits belong to the computer seats. Older readers reject the two above them.
        const byte PairFlag=0x80, GuidedFlag=0x40;

        static (District,MatchRules) Settings(Wire w,District map=default,MatchRules rules=default)
        {
            map=(District)w.Byte((int)map,(int)Land.All[^1].Id);
            var mode=(BattleMode)w.Byte((int)rules.Mode);
            var rival=(Difficulty)w.Byte((int)rules.Rival,(int)Difficulty.Veteran);
            int minutes=w.Int(rules.Minutes,1,MatchRules.ClockMinutes);
            int supplies=w.Int(rules.Supplies,0);
            int preset=w.Int(rules.TownPreset);
            bool versus=w.Bit(rules.Versus);
            var sky=(Sky)w.Byte((int)rules.Sky,(int)Sky.Foul);
            int previous=w.Byte(rules.PreviousOpening+1,Land.Of(map).Towns.Length)-1;
            int count=w.Byte(rules.TeamCount,MaxPlayers);
            int seats=w.Byte(rules.AiMask | (rules.Pairs ? PairFlag : 0) | (rules.Guided ? GuidedFlag : 0)), ai=seats & ~(PairFlag|GuidedFlag);
            bool pairs=(seats & PairFlag)!=0, guided=(seats & GuidedFlag)!=0;
            Faction Army(int index) => (Faction)w.Byte((int)rules.FactionFor(MatchRules.SideAt(index)),MatchRules.FactionCount-1);
            Faction alder=Army(0), thorn=Army(1), birch=Army(2), flint=Army(3);
            if (!w.Reading) return (map,rules);
            Check(count>=2 && ai<(1<<count)-1 && versus==(count>2 || ai!=2) && MatchRules.Supports(mode,count));
            rules=new MatchRules(mode,minutes,supplies,rival,preset,versus,alder,count,ai,thorn,birch,flint,pairs,previous,guided,sky);
            Check(rules.TownPreset==preset && rules.Pairs==pairs && rules.PreviousOpening==previous);
            // Older saved district IDs still resolve to Red Salt.
            return (Vale.Normalize(map),rules);
        }

        static LanSeat Seat(Wire w,LanSeat seat=default)
        {
            if (!w.Bit(seat.Name!=null)) return default;
            seat.Name=Name(w,seat.Name);
            seat.Side=w.Side(seat.Side);
            seat.Ready=w.Bit(seat.Ready);
            seat.Connected=w.Bit(seat.Connected);
            return seat;
        }

        static string Name(Wire w,string name=null)
        {
            name=w.Text(name);
            Check(!w.Reading || name==LanLink.CleanName(name));
            return name;
        }

        void Advertise() => link.Advertise(seats[0].Name,Lobby ? MaxPlayers-Count() : 0,!Lobby,Map,Rules.Mode);

        void Roster(bool changed=false)
        {
            if (changed)
            {
                ++Revision;
                for (int i=1;i<MaxPlayers;i++) seats[i].Ready=false;
            }
            if (Lobby) Set(Count()>1 ? LanStage.Ready : LanStage.Waiting,StartBlocker ?? "Ready to start");
            Advertise();
            CheckControl();
            Settings(Begin(Packet.Roster,Revision),Map,Rules);
            foreach (var seat in seats) Seat(output,seat);
            foreach (var peer in peers)
                if (peer.Seat>=0) peer.Link.Send(Payload);
        }

        void ReadRoster(Wire r)
        {
            int revision=r.Int(min:1);
            var (map,rules)=Settings(r);
            Check((Revision==0 || revision==Revision || Lobby && revision==Revision+1));
            if (revision==Revision) Check(Map==map && Rules.Equals(rules));
            bool reset=Lobby && revision!=Revision && seats[LocalSeat].Ready;
            string notice=null;
            for (int i=0;i<MaxPlayers;i++)
            {
                ref var seat=ref seats[i];
                var next=Seat(r);
                string name=next.Name;
                if (name==null)
                {
                    Check(i!=0 && (Stage==LanStage.Connecting || Lobby || seat.Name==null));
                    seat=default;
                    continue;
                }
                Check(rules.HasSide(next.Side) && !rules.IsAI(next.Side) && (i!=0 || next.Connected && next.Ready));
                if (Lobby && revision==Revision && seat.Connected) Check(next.Side==seat.Side);
                if (Active || Stage==LanStage.Loading)
                {
                    Check(seat.Name==name && seat.Side==next.Side);
                    if (seat.Connected && seat.Ready && !next.Connected) notice=Left(name);
                    else if (Active && i!=LocalSeat && !seat.Ready && next.Ready && next.Connected) notice=name+" rejoined";
                }
                next.Host=i==0;
                next.PingMs=seat.PingMs;
                seat=next;
            }
            r.End();
            Check(seats[LocalSeat].Connected && (rejoining || Active || Stage==LanStage.Loading || rules.AiMask==EmptyTeams(rules.TeamCount)));
            if (Stage==LanStage.Connecting)
            {
                if (rejoining && LocalSide!=ticket.side)
                {
                    Fail("The host could not restore your original army.",retry:false);
                    return;
                }
                ticket=(pendingTicket,Address,port,LocalSeat,Seed,LocalSide);
                pendingTicket=default;
            }
            else if (Lobby) ticket.side=LocalSide;
            reset&=!seats[LocalSeat].Ready;
            if (reset)
            {
                notice="Battle changed. Ready again?";
                for (int i=0;i<rules.TeamCount;i++)
                {
                    int side=MatchRules.SideAt(i);
                    if (!Rules.HasSide(side) || Rules.FactionFor(side)==rules.FactionFor(side)) continue;
                    notice=MatchRules.FactionName(Rules.FactionFor(side))+" is now "+MatchRules.FactionName(rules.FactionFor(side))+". Ready again?";
                    break;
                }
            }
            Revision=revision;
            Setup(map,rules);
            if (rejoining && Stage==LanStage.Connecting) Set(LanStage.Loading,"Rebuilding the field");
            else if (Stage==LanStage.Connecting || Lobby)
                Set(LanStage.Ready,seats[LocalSeat].Ready ? StartBlocker ?? "Waiting for the host to start" :
                    reset ? notice : "");
            if (notice!=null && !reset) Feedback?.Invoke(notice);
        }

        internal void Start()
        {
            if (!Hosting || StartBlocker!=null) return;
            Set(LanStage.Loading,"Preparing the field");
            EndEntry();
#if !UNITY_WEBGL
            if (!HasInvitedSeat) CloseInvite();
            else if (InviteOpen && InviteNotice!=MovedInvite) InviteNotice=AddressNotice;
#endif
            Advertise();
            Begin(Packet.Start,Revision);
            Broadcast();
        }

        internal void Loaded(Skirmish match)
        {
            if (!NeedsBuild) return;
#if UNITY_5_3_OR_NEWER
            UnityEngine.Debug.Log($"LAN match starting. {BattleMath.FloatMode}");
#endif
            game=match;
            firstHash=game.LanFingerprint();
            Status=rejoining ? "Receiving battle history" : "Waiting for players to load";
            if (Guest)
            {
                Begin(Packet.Loaded).Hash(firstHash);
                link.Send(Payload);
            }
            else TryStart();
        }

        void TryStart()
        {
            if (game==null || Stage!=LanStage.Loading) return;
            for (int i=peers.Count-1;i>=0;i--)
            {
                var p=peers[i];
                if (p.Seat<0) continue;
                if (p.Hash==null) return;
                if (p.Hash!=firstHash) { Drop(p,Reason.Map); return; }
            }
            Set(LanStage.Playing,"Connected");
            Begin(Packet.Play);
            Broadcast();
            CheckControl();
        }

        // A seat receiving history has no control until its fingerprint matches.
        void CheckControl()
        {
            if (!Hosting || !Active || Finished || !Versus) return;
            for (int i=0;i<Rules.TeamCount;i++)
            {
                int side=MatchRules.SideAt(i);
                if (Rules.IsAI(side)) continue;
                bool vacant=Count(side,true)==0;
                bool handedOver=(handovers & (1<<i))!=0;
                if (vacant!=handedOver) Handover(side,reclaim:!vacant);
            }
        }

        static bool ValidSpeed(float speed) => speed is .5f or 1f or 2f or 3f or 4f;

        const int VoteDuration=20;
        int clockRevision, proposer, yesVotes, noVotes;
        double voteEnds;
        // Zero requests a pause toggle. A positive rate changes only speed.
        internal float ProposedRate { get; private set; }
        internal bool VotingOnPause => VoteId!=0 && ProposedRate==0;
        internal int VoteId => voteEnds!=0 && Active && !Finished ? clockRevision : 0;
        internal string VoteProposer => seats[proposer].Name;
        internal int VoteSeconds => Math.Max(0,(int)Math.Ceiling(voteEnds-Now));
        internal int VoteYes => Tally(yesVotes);
        internal int VoteNeeded => Count(playing:true)/2+1;
        internal int MyVote => (yesVotes & (1<<LocalSeat))!=0 ? 1 : (noVotes & (1<<LocalSeat))!=0 ? -1 : 0;

        static int Tally(int mask)
        {
            int n=0;
            while (mask!=0) { mask&=mask-1; n++; }
            return n;
        }

        internal void TogglePause() => RequestClock(0);
        internal void ChangeSpeed(float rate)
        {
            if (ValidSpeed(rate)) RequestClock(rate);
        }

        // Where every player is on one side, nobody needs another's leave to stop the clock.
        internal bool OneSide
        {
            get
            {
                int alliance=0;
                for (int i=0;i<Rules.TeamCount;i++)
                {
                    int side=MatchRules.SideAt(i);
                    if (Rules.IsAI(side)) continue;
                    if (alliance!=0 && alliance!=Rules.Alliance(side)) return false;
                    alliance=Rules.Alliance(side);
                }
                return true;
            }
        }

        bool PausesAtOnce(float rate) => rate==0 && !Paused && OneSide;

        void RequestClock(float rate)
        {
            if (!Active || Finished || rate==Speed) return;
            if (Hosting && (rate!=0 || Paused))
            {
                ApplyChange(rate);
                // Setting the speed does not decide a vote to pause, or vice versa.
                if (VoteId==0) SendClock(Ballot.None);
                else if (VotingOnPause!=(rate==0)) SendClock(Ballot.Open);
                else SendClock(rate==ProposedRate ? Ballot.None : Ballot.Cancelled);
            }
            else if (VoteId!=0 && !PausesAtOnce(rate))
            {
                if (rate==ProposedRate) Answer(VoteId,true);
                else Feedback?.Invoke("Finish the current vote first");
            }
            else if (Hosting) Propose(LocalSeat,rate);
            else
            {
                Begin(Packet.Propose,clockRevision).Float(rate);
                link.Send(Payload);
            }
        }

        void ApplyChange(float rate)
        {
            if (rate==0) Paused=!Paused;
            else Speed=rate;
        }

        void Propose(int seat,float rate)
        {
            if (PausesAtOnce(rate))
            {
                ApplyChange(rate);
                // An open speed vote goes on.
                SendClock(VoteId!=0 ? Ballot.Open : Ballot.None,pausedBy:seat+1);
                return;
            }
            if (VoteId!=0 || rate==Speed) return;
            proposer=seat;
            ProposedRate=rate;
            yesVotes=noVotes=0;
            voteEnds=Now+VoteDuration;
            ++clockRevision;
            Cast(seat,true);
        }

        internal void Answer(int id,bool yes)
        {
            if (id<=0 || id!=VoteId || MyVote!=0) return;
            if (Hosting) Cast(LocalSeat,yes);
            else
            {
                Begin(Packet.Vote,id).Bit(yes);
                link.Send(Payload);
            }
        }

        void Cast(int seat,bool yes)
        {
            if (Now>=voteEnds) { SendClock(Ballot.Expired); return; }
            int bit=1<<seat;
            if (((yesVotes|noVotes)&bit)!=0) return;
            if (yes) yesVotes|=bit;
            else noVotes|=bit;
            if (VoteYes>=VoteNeeded)
            {
                ApplyChange(ProposedRate);
                SendClock(Ballot.Passed);
            }
            else if (Count(playing:true)-Tally(noVotes)<VoteNeeded) SendClock(Ballot.Rejected);
            else SendClock(Ballot.Open);
        }

        void FinishVote(Ballot result)
        {
            voteEnds=0;
            yesVotes=noVotes=0;
            if (result==Ballot.None) return;
            Feedback?.Invoke(result switch
            {
                Ballot.Passed => "Vote passed",
                Ballot.Rejected => "Vote did not pass",
                Ballot.Expired => "Vote timed out",
                _ => "Vote cancelled"
            });
        }

        // Only the host sends clock snapshots. Advance the revision on resolution
        // so a request already in flight cannot start a second vote or undo a change.
        void SendClock(Ballot result,int pausedBy=0)
        {
            if (result!=Ballot.Open)
            {
                ++clockRevision;
                FinishVote(result);
            }
            Publish();
            Clock(Begin(Packet.Clock,game.Ticks),result,pausedBy);
            Broadcast();
        }

        // pausedBy is one more than the seat that stopped the clock without a vote, so that the others read who did.
        void Clock(Wire w,Ballot result=Ballot.None,int pausedBy=0)
        {
            Paused=w.Bit(Paused);
            Speed=w.Float(Speed);
            clockRevision=w.Int(clockRevision,min:clockRevision);
            result=(Ballot)w.Byte((int)result,(int)Ballot.Cancelled);
            pausedBy=w.Byte(pausedBy,MaxPlayers);
            bool open=result==Ballot.Open;
            float remaining=0;
            if (open)
            {
                proposer=w.Byte(proposer,MaxPlayers-1);
                ProposedRate=w.Float(ProposedRate);
                yesVotes=w.Byte(yesVotes,(1<<MaxPlayers)-1);
                noVotes=w.Byte(noVotes,(1<<MaxPlayers)-1);
                remaining=w.Float((float)Math.Max(0,voteEnds-Now),0,VoteDuration);
            }
            if (w.Reading)
            {
                w.End();
                Check(ValidSpeed(Speed) && (pausedBy==0 || Paused && seats[pausedBy-1].Name!=null));
                if (!open) FinishVote(result);
            }
            // After the vote's own notice, as the field shows only the last one.
            if (pausedBy!=0 && pausedBy-1!=LocalSeat) Feedback?.Invoke(seats[pausedBy-1].Name+" paused");
            if (!w.Reading || !open) return;
            Check(clockRevision>0 && (ProposedRate==0 || ValidSpeed(ProposedRate)) && ProposedRate!=Speed &&
                (yesVotes&noVotes)==0 && (yesVotes&(1<<proposer))!=0);
            voteEnds=Now+remaining;
        }

        int SideOf(int seat) => seats[seat].Side==0 ? 1 : seats[seat].Side;
        bool Allied(int a,int b) => Rules.Alliance(SideOf(a))==Rules.Alliance(SideOf(b));

        // There is somebody on this side to show a place to.
        internal bool CanPoint
        {
            get
            {
                if (!Active || Finished || LocalSeat<0) return false;
                for (int i=0;i<MaxPlayers;i++)
                    if (i!=LocalSeat && seats[i].Connected && Allied(i,LocalSeat)) return true;
                return false;
            }
        }

        internal void PointAt(UnityEngine.Vector2 at)
        {
            if (!CanPoint) return;
            if (Hosting) { if (AllowOrder(LocalSeat,Now)) Relay(LocalSeat,at); return; }
            Begin(Packet.Point).Point(at);
            if (link.Send(Payload)) Pointed?.Invoke(LocalSeat,at);
        }

        // The host passes it to the sender's side and to nobody else.
        void Relay(int seat,UnityEngine.Vector2 at)
        {
            Begin(Packet.Point).Byte(seat);
            output.Point(at);
            foreach (var p in peers)
                if (p.Seat>=0 && p.Seat!=seat && !p.Rejoining && Allied(p.Seat,seat)) p.Link.Send(Payload);
            if (Allied(LocalSeat,seat)) Pointed?.Invoke(seat,at);
        }

        void Tell(int seat,in BattleOrder order)
        {
            if (seat!=LocalSeat && order.Side==LocalSide) Ordered?.Invoke(seat,order);
        }

        internal Receipt Submit(BattleOrder order,OrderBatch batch=null)
        {
            if (!Active) return new Receipt { Error="Waiting for players" };
            if (Finished) return new Receipt { Error="Battle over" };
            order.Side=LocalSide;
            if (!Ask(order)) return new Receipt { Error=BattleOrder.Failed };
            if (Hosting) return AllowOrder(0,Now) ? Commit(order,0) : new Receipt { Error=Busy };
            if (!link.Send(Payload)) return new Receipt { Error="Lost connection to the host" };
            return SentAsk(batch);
        }

        // The other computers leave the battle over an order they cannot read, so this one reads it first.
        bool Ask(BattleOrder order)
        {
            try
            {
                BattleOrder.Pass(Begin(Packet.Ask),game,order);
                if (Payload.Length+5>LanLink.MaxPacket) return false;
                BattleOrder.Pass(input.Read(Payload[1..]),game);
                input.End();
                return true;
            }
            catch (Exception e) when (Malformed(e)) { return false; }
        }

        Receipt SentAsk(OrderBatch batch=null)
        {
            batch??=new OrderBatch();
            ++batch.Remaining;
            awaitingReply.Enqueue(batch);
            return new Receipt { Reply=batch };
        }

        // One reply per Ask on this stream. Match on receipt: a Refused can
        // finish before a previous Commit reaches its simulation tick.
        OrderBatch Reply()
        {
            Check(awaitingReply.TryDequeue(out var order));
            return order;
        }

        void ClearOrders()
        {
            while (awaitingReply.TryDequeue(out var sent)) sent.Clear();
            while (awaitingTick.TryDequeue(out var queued)) queued.Clear();
        }

        Receipt Commit(BattleOrder order,int seat)
        {
            Publish();
            Begin(Packet.Commit,game.Ticks).Byte(seat);
            BattleOrder.Pass(output,game,order,solo:!Hosting);
            var result=order.Apply(game);
            if (result.Ok) { Broadcast(remember:true); Tell(seat,order); }
            return result;
        }

        void Handover(int side,bool reclaim=false)
        {
            if (Hosting)
            {
                Publish();
                Begin(Packet.Handover,game.Ticks).Side(side);
                output.Bit(reclaim);
                Broadcast(remember:true);
            }
            int bit=1<<MatchRules.IndexOf(side);
            if (reclaim) { game.Reclaim(side); handovers&=~bit; }
            else { game.Handover(side); handovers|=bit; }
            HandoverTick=handovers==0 ? -1 : game.Ticks;
        }

        internal void Publish()
        {
            if (!Hosting || !Active || lastSent==game.Ticks) return;
            lastSent=game.Ticks;
            bool check=lastSent>=nextCheck || game.Winner!=0;
            SendFrame(check);
            if (check) nextCheck=lastSent+Hz;
        }

        void SendFrame(bool check)
        {
            Begin(Packet.Frame,game.Ticks).Bit(check);
            if (check) output.Hash(game.LanFingerprint());
            Broadcast(remember:check);
        }

        // Replay the same decisions and checked frames as the live stream.
        // One outstanding batch bounds the guest queue even over a long battle.
        void Replay(Peer p)
        {
            if (historyLeft<0) { Drop(p,Reason.History); return; }
            if (!p.Link.Writable || p.Hash==null || p.Boundary>=0) return;
            int bytes=0;
            for (int i=0;i<32 && p.Cursor<history.Count && bytes<1024*1024 && p.Link.Writable;i++)
            {
                var entry=history[p.Cursor++];
                if (!p.Link.Send(entry.data)) return;
                bytes+=entry.data.Length;
            }
            bool tail=p.Cursor==history.Count;
            // Send the intervening orders before Play, whose hash verifies the
            // new boundary. A moving battle need never stop for a round trip.
            if (tail && p.Checksum.HasValue && !Finished && game.Ticks-p.Ack<=MaxPlayLag)
            {
                Admit(p);
                return;
            }
            p.Boundary=tail ? game.Ticks : history[p.Cursor-1].tick;
            p.Checksum=tail ? game.LanFingerprint() : null;
            Begin(Packet.Sync,p.Boundary).Int(game.Ticks);
            output.Int(p.Cursor);
            output.Bit(tail);
            if (tail) output.Hash(p.Checksum.Value);
            p.Link.Send(Payload);
        }

        void Caught(Peer p,Wire r)
        {
            Check(p.Boundary>=0 && r.Int()==p.Boundary && r.Int()==p.Cursor);
            if (p.Checksum.HasValue) Check(r.Hash()==p.Checksum);
            r.End();
            p.Ack=p.Boundary;
            p.Boundary=-1;
            p.Stalled=0;
            if (historyLeft>=0 && p.Checksum.HasValue && p.Cursor==history.Count && game.Ticks-p.Ack<=MaxPlayLag) Admit(p);
        }

        void Admit(Peer p)
        {
            // Anchor any last fraction of a second before joining live traffic.
            Publish();
            if (VoteId!=0) SendClock(Ballot.Cancelled);
            Begin(Packet.Play,game.Ticks).Hash(game.LanFingerprint());
            Clock(output);
            if (!p.Link.Send(Payload)) { Drop(p); return; }
            p.Rejoining=false;
            seats[p.Seat].Ready=true;
            // The winning fingerprint includes AI ownership. Play completes the report.
            if (Finished) return;
            Roster();
            Feedback?.Invoke(seats[p.Seat].Name+" rejoined");
        }

        static string Message(Reason reason) => reason switch
        {
            Reason.Full => "All seats are taken. Choose another game.",
            Reason.Started => "The battle has already started. Only returning players can join.",
            Reason.Changed => "The invite changed. Ask your friend for the new code.",
            Reason.Duplicate => "That name is still in use. Try again in a few seconds or choose another.",
            Reason.Declined => "The host declined your request.",
            Reason.Busy => "Two friends are waiting. Try again shortly.",
            Reason.Removed => "The host removed you from the game",
            Reason.Invalid => "The other computer sent something this game can't read",
            Reason.Version => "Use the same game version on every computer",
            Reason.Map => "The maps differ / Use the same game version on every computer",
            Reason.History => "This battle is too long to rejoin.",
            Reason.Timeout => "Connection timed out",
            _ => throw new InvalidDataException()
        };

        // The field shows only the last notice in a frame.
        string Left(string name) => ++departures==1 ? name+" left" : $"{departures} players left";

        void Drop(Peer p,Reason? reason=null)
        {
            if (reason.HasValue && p.Link.Connected)
            {
                Begin(Packet.Disconnect).Byte((int)reason.Value);
                p.Link.Send(Payload);
            }
            p.Link.Dispose();
            peers.Remove(p);
            int i=p.Seat;
            if (i<0) return;
            var seat=seats[i];
            if (Lobby || reason==Reason.Removed) ForgetSeat(i);
            if (Lobby) seats[i]=default;
            else seats[i].Connected=seats[i].Ready=false;
            if (Finished) return;
            if (seat.Ready && VoteId!=0) SendClock(Ballot.Cancelled);
            if (Lobby && Rules.AiMask!=EmptyTeams(Rules.TeamCount)) Configure(Map,Rules);
            else Roster();
            string notice=reason==Reason.Removed ? seat.Name+" was removed" :
                p.Rejoining ? seat.Name+" could not rejoin" : Left(seat.Name);
            if (reason.HasValue && reason!=Reason.Removed && departures<=1) notice+=" / "+Message(reason.Value);
            Status=notice;
            Feedback?.Invoke(notice);
            if (Stage==LanStage.Loading) TryStart();
        }

        void Lose(Peer p,Reason reason)
        {
            if (Hosting) Drop(p,reason);
            else Fail(reason);
        }

        // Only admitted rejoiners still owe us Loaded or Caught after victory.
        bool CanReceive(Peer p) => !Finished || p.Rejoining;

        void PollPeers(bool seated)
        {
            for (int i=peers.Count-1;i>=0;i--)
            {
                if (i>=peers.Count) continue;
                var p=peers[i];
                if ((p.Seat>=0)!=seated) continue;
                if (Finished && p.Seat<0) { Drop(p,Reason.Started); continue; }
                // Keep flushing a queued winning Frame or Play on every stream.
                bool receive=CanReceive(p);
                p.Link.Poll(receive);
                if (receive) Poll(p);
            }
        }

        internal void Poll()
        {
            departures=0;
#if !UNITY_WEBGL
            if (request!=null)
            {
                if (Finished) CloseInvite();
                else ReadInvite();
            }
#endif
            if (Guest)
            {
                var now=DateTime.UtcNow;
                // The host waits from its last answered ping.
                if ((now-polled).TotalSeconds>=Patience(server)-PingEvery) unproven=2;
                polled=now;
            }
            // A returning guest's Hello can arrive alongside the previous connection's final Ack.
            if (Hosting)
            {
                if (VoteId!=0 && Now>=voteEnds) SendClock(Ballot.Expired);
                PollPeers(seated:true);
                PollPeers(seated:false);
            }
            if (link==null || Finished) return;
            link.Poll();
            if (Guest)
            {
                if (!greeted && link.Connected)
                {
                    greeted=true;
                    SameBuild(Begin(Packet.Hello));
                    Name(output,PlayerName);
                    output.Token(Returning() ? ticket.token : Guid.Empty);
                    link.Send(Payload);
                }
                Poll(server);
                return;
            }
            if (link.Error!=null) { Fail(link.Error); return; }
            if (!Hosting)
            {
                if (blockedHost==null) return;
                int index=Array.IndexOf(Found,blockedHost);
                if (index<0 || OfferBlocker(index)!=status) Status=addressError ?? BrowsePrompt;
                return;
            }
            for (int i=1;i<MaxPlayers;i++)
            {
#if !UNITY_WEBGL
                if (friends!=null && friends.Accept(Now,tickets,invitedSeats,out var source) is LanLink remote)
                {
                    var friend=new Peer(remote) { Invited=true, Source=source };
                    if (remote.InviteSeat==0 && Count()==MaxPlayers) Drop(friend,Reason.Full);
                    else if (peers.Count>=MaxPlayers+1 || peers.FindAll(p=>p.Invited && p.Seat<0).Count>=2)
                        Drop(friend,Reason.Busy);
                    else peers.Add(friend);
                }
#endif
                var guest=link.Accept();
                if (guest==null) break;
                var p=new Peer(guest);
                // Keep room for real handshakes alongside transient probes.
                if (peers.Count>=MaxPlayers+1 || Count()==MaxPlayers) Drop(p,Reason.Full);
                else peers.Add(p);
            }
        }

        static bool Malformed(Exception e) => e is IOException or InvalidDataException or ArgumentException
            or OverflowException or FormatException;

        const int PingEvery=1;
        double Patience(Peer p) => Stage==LanStage.Loading || p.Rejoining && !p.Checksum.HasValue ? 120 :
            Hosting && p.Seat<0 && p.Knock==null ? (p.Invited ? 10 : 5) : LiveTimeout;

        void Poll(Peer p)
        {
            try
            {
                while (p.Link.Receive(out var packet))
                {
                    p.Received=Now;
                    Take(p,packet);
                    if (!CanReceive(p)) return;
                    // A failed reply closes the socket, but complete inbound packets still belong to this seat.
                    if (!p.Link.Connected && (Hosting ? !peers.Contains(p) : p!=server)) return;
                }
            }
            catch (Exception e) when (Malformed(e)) { Lose(p,Reason.Invalid); return; }
            if (p.Link.Error!=null)
            {
                if (Hosting) Drop(p);
                else if (pending.Count==0 && (game==null || game.Ticks>=lastSent))
                    Lost(p.Invited && greeted ? "Connection lost. Try reconnecting." :
                        p.Link.RemoteClosed && (Active || Stage==LanStage.Loading) ? "The host left the battle" : p.Link.Error);
                return;
            }
            double now=Now;
            // Pongs alone cannot keep a stalled seat occupied.
            int lag=Hosting && Active && p.Seat>=0 && !p.Rejoining ? game.Ticks-p.Ack : 0;
            if (lag>=Hz || p.Rejoining && p.Checksum.HasValue)
            {
                if (p.Stalled==0) p.Stalled=now;
            }
            else p.Stalled=0;
            double timeout=Patience(p);
            if (lag>=MaxLiveLag || now-p.Received>timeout || p.Stalled!=0 && now-p.Stalled>timeout)
            {
                Lose(p,Reason.Timeout);
                return;
            }
            if (p.Rejoining && Stage!=LanStage.Loading) Replay(p);
            if (!Hosting || Finished || p.Seat<0 && p.Knock==null || p.Ping!=0 || now-p.PingAt<PingEvery) return;
            p.PingAt=now;
            p.Ping=++ping;
            Begin(Packet.Ping,p.Ping);
            foreach (var s in seats) output.Int(s.PingMs);
            p.Link.Send(Payload);
        }

        // Who may send what, and when. Anything else ends the connection.
        bool Allowed(Packet type,Peer p) => Hosting ? p.Seat<0 ? (p.Knock==null ? type==Packet.Hello : type==Packet.Pong && p.Ping!=0) : type switch
        {
            Packet.Pong => p.Ping!=0,
            // Start can cross a lobby edit. Loaded on this stream ends that window.
            Packet.Ready or Packet.Side => !p.Rejoining && p.Hash==null && (Lobby || Stage==LanStage.Loading),
            Packet.Loaded => (Stage==LanStage.Loading || p.Rejoining) && p.Hash==null,
            Packet.Caught => Active && p.Rejoining,
            Packet.Ack or Packet.Propose or Packet.Vote or Packet.Ask or Packet.Point => Active && !p.Rejoining,
            _ => false
        } : type switch
        {
            Packet.ReturnAddress => p?.Invited==true && LocalSeat>0,
            Packet.Disconnect => true,
            Packet.Setup => Stage==LanStage.Connecting && LocalSeat<0,
            Packet.Roster => LocalSeat>0,
            Packet.Ping => Revision>0 || Stage==LanStage.Connecting && p.Invited,
            Packet.Start => Stage==LanStage.Ready && StartBlocker==null,
            Packet.Play => game!=null && (rejoining ? !playReceived : Stage==LanStage.Loading),
            Packet.Sync => game!=null && rejoining && !playReceived,
            Packet.Commit or Packet.Handover or Packet.Frame => Active || rejoining && game!=null,
            Packet.Clock or Packet.Point => Active || playReceived,
            Packet.Refused => Active,
            _ => false
        };

        void Take(Peer p,byte[] packet)
        {
            var r=input.Read(packet);
            var type=(Packet)r.Byte();
            Check(Allowed(type,p) && (packet.Length<=LanLink.MaxControlPacket || type is Packet.Ask or Packet.Commit));
            switch (type)
            {
                case Packet.Hello:
                    Greet(p,r);
                    return;
                case Packet.Pong:
                    Check(r.Last(r.Int())==p.Ping);
                    if (p.Seat>=0) seats[p.Seat].PingMs=(int)Math.Round((Now-p.PingAt)*1000);
                    p.Ping=0;
                    return;
                case Packet.Ready or Packet.Side:
                    bool current=r.Int(min:1,max:Revision)==Revision && Lobby;
                    int choice=r.Last(type==Packet.Side ? r.Side() : r.Byte(max:1));
                    if (!current) return;
                    if (type==Packet.Side) SetSide(p.Seat,choice);
                    else if (seats[p.Seat].Ready!=(choice==1)) { seats[p.Seat].Ready=choice==1; Roster(); }
                    return;
                case Packet.Loaded:
                    p.Hash=r.Last(r.Hash());
                    if (p.Rejoining && Active && p.Hash!=firstHash) Drop(p,Reason.Map);
                    else TryStart();
                    return;
                case Packet.Caught:
                    Caught(p,r);
                    return;
                case Packet.Ack:
                    p.Ack=r.Last(r.Int(min:p.Ack+1,max:lastSent));
                    p.Stalled=0;
                    return;
                case Packet.Propose:
                    int basis=r.Int(min:0,max:clockRevision);
                    float rate=r.Last(r.Float());
                    Check(rate==0 || ValidSpeed(rate));
                    if (basis==clockRevision) Propose(p.Seat,rate);
                    // Matching requests can cross before either player sees the ballot.
                    else if (VoteId!=0 && basis==VoteId-1 && rate==ProposedRate) Cast(p.Seat,true);
                    return;
                case Packet.Vote:
                    bool counts=r.Int(min:1,max:clockRevision)==VoteId, yes=r.Last(r.Bit());
                    if (counts) Cast(p.Seat,yes);
                    return;
                case Packet.Ask:
                    if (!AllowOrder(p.Seat,Now))
                    {
                        Publish();
                        Begin(Packet.Refused,game.Ticks).Text(Busy);
                        p.Link.Send(Payload);
                        return;
                    }
                    Check(packet.Length+5<=LanLink.MaxPacket);
                    var order=BattleOrder.Pass(r,game);
                    r.End();
                    if (order.Side!=seats[p.Seat].Side) Begin(Packet.Refused);
                    else
                    {
                        var answer=Commit(order,p.Seat);
                        if (answer.Ok) return;
                        Begin(Packet.Refused,game.Ticks).Text(answer.Error);
                        if (Payload.Length>LanLink.MaxControlPacket) Begin(Packet.Refused,game.Ticks).Text(BattleOrder.Failed);
                    }
                    p.Link.Send(Payload);
                    return;
#if !UNITY_WEBGL
                case Packet.Point when Hosting:
                    var shown=r.Last(r.Point());
                    // A finger held down is bounded like a flood of orders.
                    if (AllowOrder(p.Seat,Now)) Relay(p.Seat,shown);
                    return;
                case Packet.Point:
                    int friend=r.Byte(max:MaxPlayers-1);
                    var place=r.Last(r.Point());
                    Check(seats[friend].Name!=null);
                    Pointed?.Invoke(friend,place);
                    return;
                case Packet.ReturnAddress:
                    Check(FriendInvite.Decode(r.Last(r.Text()),out var route)==null);
                    joining=route;
                    port=ticket.port=route.IPv4.Port;
                    return;
#endif
                case Packet.Disconnect:
                    Fail((Reason)r.Last(r.Byte()));
                    return;
                case Packet.Setup:
                    if (!SameBuild(r)) { Fail(Reason.Version); return; }
                    LocalSeat=r.Byte(max:MaxPlayers-1);
                    Seed=r.Int();
                    pendingTicket=r.Token();
                    rejoining=r.Last(r.Bit());
                    Check(LocalSeat>0 && pendingTicket!=Guid.Empty);
                    if (server?.Invited==true) Check(Returning()==rejoining);
                    if (rejoining && (!Returning() || pendingTicket!=ticket.token || LocalSeat!=ticket.seat || Seed!=ticket.seed))
                        Fail("The host could not restore your original seat. Check which battle is running.",retry:false);
                    return;
                case Packet.Roster:
                    ReadRoster(r);
                    return;
                case Packet.Ping:
                    if (LocalSeat<0) Status="Waiting for the host to let you in";
                    // One ping may have waited through a stand-still. The host sends the next only after its answer.
                    if (unproven>0) --unproven;
                    int id=r.Int();
                    for (int i=0;i<MaxPlayers;i++) seats[i].PingMs=r.Int(min:0);
                    r.End();
                    Begin(Packet.Pong,id);
                    link.Send(Payload);
                    return;
                case Packet.Start:
                    Check(r.Last(r.Int())==Revision);
                    Set(LanStage.Loading,"Preparing the field");
                    return;
                case Packet.Play when !rejoining:
                    r.End();
                    Set(LanStage.Playing,"Connected");
                    return;
                case Packet.Refused:
                    if (r.Left>0) { Queue(type,r,packet); return; }
                    r.End();
                    Reply().Resolve(new Receipt { Error="Order refused · wrong side" });
                    return;
                default:
                    Queue(type,r,packet);
                    return;
            }
        }

        void Greet(Peer p,Wire r)
        {
            if (!SameBuild(r)) { Drop(p,Reason.Version); return; }
            string name=Name(r);
            var token=r.Last(r.Token());
            if (p.Link.Error!=null) { Drop(p); return; }
#if !UNITY_WEBGL
            if (p.Invited)
            {
                int seat=p.Link.InviteSeat;
                if (Lobby && seat==0 && token==Guid.Empty)
                {
                    if (Count()==MaxPlayers) Drop(p,Reason.Full);
                    else if (Array.Exists(seats,s=>s.Connected && string.Equals(s.Name,name,StringComparison.OrdinalIgnoreCase)) ||
                        peers.Exists(q=>string.Equals(q.Knock,name,StringComparison.OrdinalIgnoreCase))) Drop(p,Reason.Duplicate);
                    else p.Knock=name;
                    return;
                }
                if (Lobby || seat<=0 || token==Guid.Empty || tickets[seat]!=token)
                { Drop(p,Reason.Started); return; }
            }
#endif
            SeatGuest(p,name,token);
        }

        void SeatGuest(Peer p,string name,Guid token)
        {
            int i;
            if (Lobby)
            {
                for (i=1;i<MaxPlayers && seats[i].Connected;i++) { }
                if (i==MaxPlayers) { Drop(p,Reason.Full); return; }
                var bytes=new byte[16];
                using (var rng=System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
                tickets[i]=new Guid(bytes);
                if (p.Invited) invitedSeats|=1<<i;
                int initial=Preset==1 && Count(1)>Count(-1) ? -1 : 1;
                if (Preset==2 || Rules.TeamCount>2)
                    for (int k=0;k<Rules.TeamCount;k++)
                        if (Rules.IsAI(MatchRules.SideAt(k))) { initial=MatchRules.SideAt(k); break; }
                seats[i]=new LanSeat { Name=name, Connected=true, Side=initial };
            }
            else
            {
                i=token==Guid.Empty ? -1 : Array.IndexOf(tickets,token);
                if ((!Active && !(p.Invited && Stage==LanStage.Loading)) || i<=0 || !p.Invited && seats[i].Connected || p.Invited!=((invitedSeats & (1<<i))!=0)) { Drop(p,Reason.Started); return; }
                if (historyLeft<0) { Drop(p,Reason.History); return; }
                // Replace a silent connection only after accepting its authenticated return.
                if (seats[i].Connected)
                {
                    var previous=peers.Find(old=>old.Seat==i);
                    previous.Link.Dispose();
                    peers.Remove(previous);
                }
                seats[i].Ready=false;
                p.Rejoining=true;
                seats[i].Connected=true;
            }
            p.Seat=i;
            WriteSeat(i,tickets[i],p.Rejoining);
            p.Link.Send(Payload);
#if !UNITY_WEBGL
            if (p.Invited) SendAddress(p);
#endif
            if (Lobby && Preset==2 && Count()>Rules.TeamCount)
            {
                seats[i].Side=MatchRules.SideAt(Rules.TeamCount);
                Configure(Map,Rules,teams:Count());
            }
            else if (Lobby && Rules.IsAI(seats[i].Side)) Configure(Map,Rules);
            else Roster();
        }

        // What happens at a tick waits here until the battle reaches it.
        void Queue(Packet type,Wire r,byte[] packet)
        {
            bool replay=rejoining && !playReceived;
            // Allow the final frame that crossed the host's lag limit before Poll.
            int tick=r.Int(min:lastSent,max:replay ? int.MaxValue : game.Ticks+MaxLiveLag+Hz);
            if (type==Packet.Frame)
            {
                bool hashed=r.Bit();
                Check(tick>lastSent && (hashed || !replay));
                if (hashed) r.Hash();
                r.End();
                // Only the latest plain tick matters. Never let a minimized
                // window fill the bounded queue with empty frames.
                if (!hashed) { lastSent=tick; return; }
            }
            else Check(replay || tick==lastSent);
            if (type==Packet.Play)
            {
                Check(tick-game.Ticks<=MaxPlayLag);
                playReceived=true;
            }
            if (type==Packet.Sync) goal=r.Int(min:tick);
            lastSent=tick;
            queuedBytes+=packet.Length;
            Check(queuedBytes<=4*1024*1024 && pending.Count<256);
            // History includes this seat's old orders. Only live commits
            // answer a submission on the current connection.
            if (type==Packet.Refused || type==Packet.Commit && !replay && r.Byte()==LocalSeat) awaitingTick.Enqueue(Reply());
            pending.Enqueue((tick,packet));
        }

        // Decode orders only at their exact tick. A referenced unit or site
        // might not exist yet when its packet first reaches the guest.
        void Apply(byte[] packet)
        {
            var r=input.Read(packet);
            var type=(Packet)r.Byte();
            Check(r.Int()==game.Ticks);
            switch (type)
            {
                case Packet.Frame:
                    bool mismatch=r.Bit() && r.Hash()!=game.LanFingerprint();
                    r.End();
                    if (mismatch) Fail("The battle is no longer the same on both computers / Use the same game version");
                    return;
                case Packet.Refused:
                    string error=r.Text();
                    r.End();
                    awaitingTick.Dequeue().Resolve(new Receipt { Error=error });
                    return;
                case Packet.Commit:
                    int seat=r.Byte(max:MaxPlayers-1);
                    Check(seats[seat].Name!=null);
                    var order=BattleOrder.Pass(r,game,solo:Stage==LanStage.Idle);
                    r.End();
                    Check(order.Side==seats[seat].Side);
                    var result=order.Apply(game);
                    if (seat==LocalSeat && Active) awaitingTick.Dequeue().Resolve(result);
                    else if (Active && result.Ok) Tell(seat,order);
                    return;
                case Packet.Clock:
                    Clock(r);
                    return;
                case Packet.Handover:
                    int side=r.Side();
                    bool reclaim=r.Last(r.Bit());
                    Check(Versus && Rules.HasSide(side) && !Rules.IsAI(side) &&
                        reclaim==((handovers & (1<<MatchRules.IndexOf(side)))!=0));
                    Handover(side,reclaim);
                    return;
                case Packet.Sync:
                    r.Int(min:game.Ticks);
                    int cursor=r.Int();
                    bool tail=r.Bit();
                    uint hash=tail ? game.LanFingerprint() : 0;
                    if (tail && r.Hash()!=hash) { Fail("The battle could not be rebuilt the way it was"); return; }
                    r.End();
                    confirmed=game.Ticks;
                    Begin(Packet.Caught,confirmed).Int(cursor);
                    if (tail) output.Hash(hash);
                    link.Send(Payload);
                    return;
                case Packet.Play:
                    if (r.Hash()!=game.LanFingerprint()) { Fail("The battle could not be rebuilt the way it was"); return; }
                    Clock(r);
                    // A pause can land between Sync and Play. Acknowledge those
                    // intervening ticks even if there is no next running frame.
                    rejoining=false;
                    Set(LanStage.Playing,"Reconnected");
                    return;
                default: throw new InvalidDataException();
            }
        }

        internal int PendingTicks => game==null ? 0 : lastSent-game.Ticks;
        internal bool HasUpdates => pending.Count!=0 || PendingTicks>0;

#if ENABLE_PROFILER
        static readonly Unity.Profiling.ProfilerMarker advanceMarker=new("Holdfast.LAN.Advance");
        static readonly Unity.Profiling.ProfilerMarker replayMarker=new("Holdfast.LAN.Replay");
        static readonly Unity.Profiling.ProfilerMarker tickMarker=new("Holdfast.LAN.GuestTick");
        static readonly Unity.Profiling.ProfilerMarker applyMarker=new("Holdfast.LAN.ApplyPacket");
#endif

        internal int Advance(float dt,double replayBudget=.008,int replaySteps=256)
        {
            if (!Guest || game==null || !Active && !rejoining) return 0;
            bool replay=rejoining;
#if ENABLE_PROFILER
            using var advance=(replay ? replayMarker : advanceMarker).Auto();
#endif
            double deadline=replay ? Now+replayBudget : 0;
            int steps=0, lag=PendingTicks;
            // At 4x and 20 fps the host adds four ticks a frame. Keep the fractional catch-up credit.
            const int maxLiveSteps=8;
            float elapsed=Math.Max(0,dt)*Speed*Hz;
            // Cover the second-longest gap: repeated gaps need a buffer, one
            // isolated stall does not. Age out a tick per quiet connection timeout.
            if (replay || Paused) arrivalGap=longestGap=reserve=0;
            else if (elapsed>0)
            {
                arrivalGap+=elapsed;
                reserve=Math.Max(0,reserve-dt/LiveTimeout);
                longestGap=Math.Max(0,longestGap-dt/LiveTimeout);
                if (lastSent!=lastArrival)
                {
                    reserve=Math.Max(reserve,Math.Min(longestGap,arrivalGap));
                    longestGap=Math.Max(longestGap,arrivalGap);
                    arrivalGap=0;
                }
            }
            lastArrival=lastSent;
            credit=Math.Min(maxLiveSteps,credit+elapsed+(lag>Math.Max(1,Math.Round(reserve)) && elapsed>0 ? 4*dt : 0));
            int limit=rejoining ? replaySteps : lag>Hz/2 ? maxLiveSteps : (int)credit;
            try
            {
                while (HasUpdates)
                {
                    if (rejoining && Now>=deadline) break;
                    int through=pending.Count==0 ? lastSent : pending.Peek().tick;
                    if (game.Ticks<through)
                    {
                        if (steps>=limit || replay && Active) break;
                        Check(game.Winner==0);
#if ENABLE_PROFILER
                        using var tick=tickMarker.Auto();
#endif
                        Frame.Part(game,static game => game.Tick());
                        steps++;
                        continue;
                    }
                    var packet=pending.Dequeue().data;
                    queuedBytes-=packet.Length;
#if ENABLE_PROFILER
                    using var apply=applyMarker.Auto();
#endif
                    Apply(packet);
                    if (!Guest || game==null) return steps;
                }
            }
            catch (Exception e) when (Malformed(e)) { Fail(Reason.Invalid); return steps; }
            if (rejoining)
            {
                if (steps>0) Status=$"Catching up / minute {game.Ticks/MinuteTicks} of {Math.Max(lastSent,goal)/MinuteTicks}";
                return steps;
            }
            // Poll stops reading replies once the winning frame has landed.
            if (game.Winner!=0) ClearOrders();
            credit=Math.Max(0,credit-steps);
            if (game.Ticks==lastSent) credit=Math.Min(1,credit);
            if (game.Ticks>confirmed)
            {
                confirmed=game.Ticks;
                Begin(Packet.Ack,confirmed);
                link.Send(Payload);
            }
            return steps;
        }
    }
}
