using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.InputSystem;
#endif

namespace Siltline
{
    internal enum LanStage { Idle, Browse, Waiting, Connecting, Ready, Loading, Playing, Failed }

    internal enum LanOrderState { Pending, Applied, Failed, Refused, Cleared }
    internal interface ILanOrder { LanOrderState State { get; } }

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
            Refused, Handover, Clock, Ping, Pong, Disconnect, Sync, Caught, Propose, Vote
        }
        enum Ballot : byte { None, Open, Passed, Rejected, Expired, Cancelled }
        enum Reason : byte { Full, Started, Removed, Invalid, Version, Map, Timeout }

        sealed class Submission : ILanOrder
        {
            public LanOrderState State { get; set; }
            internal MoveBatch Moves;
        }

        // One field gesture can submit several independent orders. Refusals
        // can overtake applied orders, so count completions in either order.
        internal sealed class MoveBatch
        {
            internal int Selected, Pending, Accepted;
            internal string Error;
        }

        sealed class Peer
        {
            internal readonly LanLink Link;
            internal int Seat=-1, Ack, Ping;
            internal double Received=Now, PingAt, Stalled;
            internal uint? Hash, Checksum;
            internal int Cursor, Boundary=-1;
            internal bool Rejoining;
            internal Peer(LanLink link) => Link=link;
        }

        internal const int MaxPlayers=LanLink.MaxPlayers;
        const string BrowsePrompt="Choose a game or type its address";
        const int Hz=(int)(1f/Skirmish.Step), MaxPlayLag=2*Hz;
        // Even at 4x a guest can catch up through the normal connection timeout.
        const int LiveTimeout=15, MaxLiveLag=LiveTimeout*4*Hz;
        static readonly int DistrictCount=Enum.GetValues(typeof(District)).Length;
        static double Now => (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;
        readonly LanSeat[] seats=new LanSeat[MaxPlayers];
        readonly List<Peer> peers=new(MaxPlayers+1);
        readonly Guid[] tickets=new Guid[MaxPlayers];
        readonly List<(int tick,byte[] data)> history=new();
        // A partial handshake must not replace the last confirmed seat.
        (Guid token,string address,int port,int seat,int seed,int side) ticket;
        Guid pendingTicket;
        int port, goal, handovers;
        internal int Preset { get; private set; }=-1;
        bool rejoining, playReceived;
        readonly Queue<(int tick,byte[] data)> pending=new();
        readonly Queue<Submission> awaitingReply=new(), awaitingTick=new();
        readonly MemoryStream output=new(), input=new();
        readonly BinaryWriter writer;
        readonly BinaryReader reader;
        LanLink link;
        Peer server;
        Skirmish game;
        int lastSent, confirmed, nextCheck, queuedBytes, ping, departures;
        float credit;
        uint firstHash;
        bool greeted;

#if UNITY_5_3_OR_NEWER
        // FieldGame constructs this object before Unity's main-thread callbacks.
        static string Version => Application.version;
#else
        readonly string Version;
        internal LanSession(string build) : this() => Version=build;
#endif
        internal LanSession()
        {
            writer=new BinaryWriter(output);
            reader=new BinaryReader(input);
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
        internal string Status
        {
            get => status==BrowsePrompt && Found.Length>0 && Scanning ? "Refreshing nearby games..." : status;
            private set { status=value; blockedHost=null; }
        }
        internal string Summary { get; private set; }="";
        internal District Map { get; private set; } = District.RedSalt;
        internal MatchRules Rules { get; private set; }
        internal int Seed { get; private set; }
        internal bool Paused { get; private set; }
        internal float Speed { get; private set; }=1;
        internal event System.Action<string> Feedback;
        internal event System.Action<string,bool> MovesResolved;
        // Capture immediately after Order returns Pending, before the next submission.
        Submission lastSubmission;
        internal ILanOrder LastSubmission => lastSubmission;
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
                        return "Discovery is unavailable. Copy the address for your guests.";
                    return "Waiting for a guest";
                }
                foreach (var seat in seats)
                    if (seat.Connected && !seat.Ready) return "Waiting for guests to ready up";
                return null;
            }
        }

        int Count(int side=0,bool playing=false)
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

        public void Dispose()
        {
            if (Guest && Finished && confirmed==game.Ticks) ticket=default;
            link?.Dispose();
            foreach (var p in peers) p.Link.Dispose();
            peers.Clear();
            pending.Clear();
            ClearOrders();
            history.Clear();
            Array.Clear(tickets,0,tickets.Length);
            pendingTicket=default;
            addressError=null;
            goal=handovers=0;
            Preset=-1;
            rejoining=playReceived=false;
            Array.Clear(seats,0,seats.Length);
            link=null;
            server=null;
            game=null;
            Hosting=Guest=greeted=Paused=CanRetry=false;
            Speed=1;
            clockRevision=0;
            FinishVote(Ballot.None);
            Summary="";
            Rules=default;
            credit=0;
            LocalSeat=HandoverTick=-1;
            lastSent=confirmed=Revision=queuedBytes=0;
            nextCheck=Hz;
            Set(LanStage.Idle,"");
        }

        void Fail(string message,bool retry=true)
        {
            bool canRetry=Guest && retry;
            Dispose();
            CanRetry=canRetry;
            Set(LanStage.Failed,message);
        }

        void Fail(Reason reason)
        {
            if (reason==Reason.Removed && Revision>0 && CanRejoin(Address)) ticket=default;
            // The host may still see the old connection while a seat is being reclaimed.
            if ((reason is Reason.Full or Reason.Started) && CanRejoin(Address))
                Fail("Your seat is unavailable. Check with the host, then try reconnecting.");
            else Fail(Message(reason),reason is Reason.Timeout or Reason.Invalid);
        }

        internal void Retry()
        {
            if (CanRetry) Join(Address,port);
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

        internal void Host(District map,MatchRules rules,int port=LanLink.Port)
        {
            ConfigureHost();
            link=new LanLink();
            link.Host(port);
            if (link.Error!=null) { Fail(link.Error); return; }
            Seed=Environment.TickCount;
            LocalSeat=0;
            seats[0]=new LanSeat { Name=LanLink.CleanName(Environment.MachineName), Side=1, Host=true, Ready=true, Connected=true };
            Set(LanStage.Waiting,"Waiting for guests");
            Configure(map,rules);
        }

        void EditAddress(string text,bool paste=false)
        {
            if (Stage!=LanStage.Browse) return;
            if (paste && !LanLink.TryAddress(text,out _))
            {
                Status=addressError="Paste the host's IPv4 address or type it again.";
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
        internal bool CanRejoin(string address) => address==ticket.address && port==ticket.port && ticket.token!=Guid.Empty;

        string OfferBlocker(int index)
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
            if (!LanLink.TryAddress(address,out _)) { Status="Type the host's IPv4 address"; return; }
            Connect(address,port);
        }

        void Connect(string address,int port)
        {
            var connection=new LanLink();
            connection.Join(address,port);
            if (connection.Error!=null)
            {
                connection.Dispose();
                if (Stage==LanStage.Browse) Status=connection.Error;
                else Fail(connection.Error,retry:false);
                return;
            }
            Dispose();
            Guest=true;
            Address=address;
            this.port=port;
            link=connection;
            server=new Peer(link);
            Set(LanStage.Connecting,"Connecting to "+address);
        }

        static void Check(bool valid)
        {
            if (!valid) throw new InvalidDataException();
        }

        static bool Bit(BinaryReader r)
        {
            byte b=r.ReadByte();
            Check(b<=1);
            return b==1;
        }

        static int Side(BinaryReader r)
        {
            int side=r.ReadSByte();
            Check(MatchRules.IndexOf(side)>=0);
            return side;
        }

        static string Name(BinaryReader r)
        {
            string name=r.ReadString();
            Check(name==LanLink.CleanName(name));
            return name;
        }

        BinaryWriter Begin(Packet type)
        {
            output.SetLength(0);
            writer.Write((byte)type);
            return writer;
        }

        ReadOnlySpan<byte> Payload => output.GetBuffer().AsSpan(0,(int)output.Length);

        void Identify()
        {
            writer.Write(LanLink.Protocol);
            writer.Write(Version);
        }

        bool SameBuild(BinaryReader r) => r.ReadUInt32()==LanLink.Protocol && r.ReadString()==Version;

        void WriteSeat(int seat,Guid token,bool returning)
        {
            Begin(Packet.Setup);
            Identify();
            writer.Write((byte)seat);
            writer.Write(Seed);
            writer.Write(token.ToByteArray());
            writer.Write(returning);
        }

        void Broadcast(bool remember=false,bool roster=false)
        {
            var packet=Payload;
            if (remember) history.Add((game.Ticks,packet.ToArray()));
            foreach (var p in peers)
                if (p.Seat>=0 && (!p.Rejoining || roster)) p.Link.Send(packet);
        }

        BinaryReader Read(byte[] packet)
        {
            input.SetLength(0);
            input.Write(packet,0,packet.Length);
            input.Position=0;
            return reader;
        }

        void End() => Check(input.Position==input.Length);

        void Setup(District map,MatchRules rules)
        {
            Map=Vale.Normalize(map);
            Rules=rules;
            Summary=Vale.Title(Map)+" / "+MatchRules.Title(rules.Mode)+" / "+(Versus ? rules.TeamCount+" teams" : rules.Rival.ToString());
        }

        int EmptyTeams(int count)
        {
            int mask=0;
            for (int i=0;i<count;i++)
                if (Count(MatchRules.SideAt(i))==0) mask|=1<<i;
            return mask;
        }

        internal void Configure(District map,MatchRules rules,bool moved=false)
        {
            if (!Hosting || !Lobby) return;
            rules=rules.Armies(rules.TeamCount,EmptyTeams(rules.TeamCount));
            if (!moved && Revision!=0 && Map==Vale.Normalize(map) && Rules.Equals(rules)) return;
            Setup(map,rules);
            Roster(true);
        }

        internal void Arrange(int teams,int preset=-1)
        {
            if (!Hosting || !Lobby || teams is <2 or >4 || preset is <-1 or >2) return;
            Preset=preset;
            if (preset>=0) teams=preset==2 ? Math.Max(2,Count()) : 2;
            int next=0;
            bool moved=false;
            for (int i=0;i<MaxPlayers;i++)
            {
                ref var seat=ref seats[i];
                if (!seat.Connected) continue;
                int index=MatchRules.IndexOf(seat.Side);
                if (preset>=0) index=preset==0 ? 0 : next++%teams;
                int side=MatchRules.SideAt(index%teams);
                moved|=seat.Side!=side;
                seat.Side=side;
            }
            Configure(Map,Rules.Armies(teams,EmptyTeams(teams)),moved);
        }

        internal void CycleFaction(int side)
        {
            if (Rules.HasSide(side)) Configure(Map,Rules.Armies(Rules.TeamCount,Rules.AiMask,side));
        }

        internal void SetSide(int seat,int side)
        {
            if (!Hosting || !Lobby || (uint)seat>=MaxPlayers || !seats[seat].Connected ||
                !Rules.HasSide(side) || seats[seat].Side==side) return;
            Preset=-1;
            seats[seat].Side=side;
            Configure(Map,Rules,true);
        }

        internal void RequestSide(int side)
        {
            if (!Guest || Stage!=LanStage.Ready || !Rules.HasSide(side)) return;
            Begin(Packet.Side).Write(Revision);
            writer.Write((sbyte)side);
            link.Send(Payload);
        }

        internal void SetReady(bool ready)
        {
            if (!Guest || Stage!=LanStage.Ready) return;
            Begin(Packet.Ready).Write(Revision);
            writer.Write(ready);
            link.Send(Payload);
        }

        internal void Kick(int seat)
        {
            if (!Hosting || seat<=0) return;
            foreach (var p in peers)
                if (p.Seat==seat) { Drop(p,Reason.Removed); return; }
        }

        void WriteSettings(BinaryWriter w)
        {
            w.Write((byte)Map); w.Write((byte)Rules.Mode); w.Write((byte)Rules.Rival);
            w.Write(Rules.Minutes); w.Write(Rules.Supplies); w.Write(Rules.TownTarget); w.Write(Versus);
            w.Write((byte)Rules.TeamCount);
            w.Write((byte)Rules.AiMask);
            for (int i=0;i<4;i++) w.Write((byte)Rules.FactionFor(MatchRules.SideAt(i)));
        }

        static (District,MatchRules) ReadSettings(BinaryReader r)
        {
            var map=(District)r.ReadByte();
            var mode=(BattleMode)r.ReadByte();
            var difficulty=(Difficulty)r.ReadByte();
            int minutes=r.ReadInt32(), supplies=r.ReadInt32(), target=r.ReadInt32();
            bool versus=Bit(r);
            int count=r.ReadByte(), ai=r.ReadByte();
            Check(count is >=2 and <=4 && ai<(1<<count)-1 && versus==(count>2 || ai!=2));
            Check(count==2 || mode is BattleMode.TownControl or BattleMode.Conquest);
            Faction ReadFaction()
            {
                var faction=(Faction)r.ReadByte();
                Check((uint)faction<MatchRules.FactionCount);
                return faction;
            }
            var rules=new MatchRules(mode,minutes,supplies,difficulty,target,versus,ReadFaction(),
                count,ai,ReadFaction(),ReadFaction(),ReadFaction());
            Check((uint)map<DistrictCount && mode<=BattleMode.TownControl && difficulty<=Difficulty.Veteran &&
                minutes>=5 && minutes<=MatchRules.MaxMinutes && supplies>=100 && supplies<=MatchRules.MaxSupplies && rules.TownTarget==target);
            // Older saved district IDs still resolve to Red Salt.
            return (Vale.Normalize(map),rules);
        }

        void Roster(bool changed=false)
        {
            if (changed)
            {
                ++Revision;
                for (int i=1;i<MaxPlayers;i++) seats[i].Ready=false;
            }
            if (Lobby) Set(Count()>1 ? LanStage.Ready : LanStage.Waiting,StartBlocker ?? "Ready to start");
            link.Advertise(new LanOffer(seats[0].Name,Lobby ? MaxPlayers-Count() : 0,!Lobby));
            var w=Begin(Packet.Roster);
            w.Write(Revision);
            WriteSettings(w);
            foreach (var s in seats)
            {
                w.Write(s.Name!=null);
                if (s.Name==null) continue;
                w.Write(s.Name); w.Write((sbyte)s.Side); w.Write(s.Ready); w.Write(s.Connected);
            }
            Broadcast(roster:true);
        }

        void ReadRoster(BinaryReader r)
        {
            int revision=r.ReadInt32();
            var (map,rules)=ReadSettings(r);
            Check(revision>0 && (Revision==0 || revision==Revision || Lobby && revision==Revision+1));
            if (revision==Revision) Check(Map==map && Rules.Equals(rules));
            bool reset=Lobby && revision!=Revision && seats[LocalSeat].Ready;
            string notice=null;
            for (int i=0;i<MaxPlayers;i++)
            {
                ref var seat=ref seats[i];
                if (!Bit(r))
                {
                    Check(i!=0 && (Stage==LanStage.Connecting || Lobby || seat.Name==null));
                    seat=default;
                    continue;
                }
                string name=Name(r);
                int side=Side(r);
                Check(rules.HasSide(side) && !rules.IsAI(side));
                bool ready=Bit(r), connected=Bit(r);
                Check(i!=0 || connected && ready);
                if (Lobby && revision==Revision && seat.Connected) Check(side==seat.Side);
                if (Active || Stage==LanStage.Loading)
                {
                    Check(seat.Name==name && seat.Side==side);
                    if (seat.Connected && seat.Ready && !connected) notice=Left(name);
                    else if (Active && i!=LocalSeat && !seat.Ready && ready && connected) notice=name+" rejoined";
                }
                seat=new LanSeat { Name=name, Side=side, Ready=ready, Connected=connected, Host=i==0, PingMs=seat.PingMs };
            }
            End();
            Check(seats[LocalSeat].Connected && (rejoining || Active || Stage==LanStage.Loading || rules.AiMask==EmptyTeams(rules.TeamCount)));
            if (Stage==LanStage.Connecting)
            {
                if (rejoining && LocalSide!=ticket.side)
                {
                    Fail("The host could not restore your original team.",retry:false);
                    return;
                }
                ticket=(pendingTicket,Address,port,LocalSeat,Seed,LocalSide);
                pendingTicket=default;
            }
            else if (Lobby) ticket.side=LocalSide;
            Revision=revision;
            Setup(map,rules);
            if (rejoining && Stage==LanStage.Connecting) Set(LanStage.Loading,"Rebuilding the field");
            else if (Stage==LanStage.Connecting || Lobby)
                Set(LanStage.Ready,seats[LocalSeat].Ready ? StartBlocker ?? "Waiting for the host to start" :
                    reset ? "Teams or settings changed. Select Ready again." : "Choose your team, then select Ready.");
            if (notice!=null) Feedback?.Invoke(notice);
        }

        internal void Start()
        {
            if (!Hosting || StartBlocker!=null) return;
            Set(LanStage.Loading,"Preparing the field");
            link.Advertise(new LanOffer(seats[0].Name,0,true));
            Begin(Packet.Start).Write(Revision);
            Broadcast();
        }

        internal void Loaded(Skirmish match)
        {
            if (!NeedsBuild) return;
            game=match;
            firstHash=game.LanFingerprint();
            Status=rejoining ? "Receiving battle history" : "Waiting for players to load";
            if (Guest)
            {
                Begin(Packet.Loaded).Write(firstHash);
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
            for (int i=0;i<Rules.TeamCount;i++)
            {
                int side=MatchRules.SideAt(i);
                if (!Rules.IsAI(side) && Count(side)==0) Handover(side);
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
            else if (VoteId!=0)
            {
                if (rate==ProposedRate) Answer(VoteId,true);
                else Feedback?.Invoke("Finish the current vote first");
            }
            else if (Hosting) Propose(LocalSeat,rate);
            else
            {
                Begin(Packet.Propose).Write(clockRevision);
                writer.Write(rate);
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
                Begin(Packet.Vote).Write(id);
                writer.Write(yes);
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
        void SendClock(Ballot result)
        {
            if (result!=Ballot.Open)
            {
                ++clockRevision;
                FinishVote(result);
            }
            Publish();
            Begin(Packet.Clock).Write(game.Ticks);
            WriteClock(result);
            Broadcast();
        }

        void WriteClock(Ballot result)
        {
            writer.Write(Paused);
            writer.Write(Speed);
            writer.Write(clockRevision);
            writer.Write((byte)result);
            if (result!=Ballot.Open) return;
            writer.Write((byte)proposer);
            writer.Write(ProposedRate);
            writer.Write((byte)yesVotes);
            writer.Write((byte)noVotes);
            writer.Write((float)Math.Max(0,voteEnds-Now));
        }

        void ReadClock(BinaryReader r)
        {
            Paused=Bit(r);
            Speed=r.ReadSingle();
            int revision=r.ReadInt32();
            var result=(Ballot)r.ReadByte();
            Check(ValidSpeed(Speed) && revision>=clockRevision && result<=Ballot.Cancelled);
            clockRevision=revision;
            if (result==Ballot.Open)
            {
                proposer=r.ReadByte();
                ProposedRate=r.ReadSingle();
                yesVotes=r.ReadByte();
                noVotes=r.ReadByte();
                float remaining=r.ReadSingle();
                Check(revision>0 && proposer<MaxPlayers && (ProposedRate==0 || ValidSpeed(ProposedRate)) &&
                    ProposedRate!=Speed && remaining>=0 && remaining<=VoteDuration &&
                    (yesVotes|noVotes)<(1<<MaxPlayers) && (yesVotes&noVotes)==0 && (yesVotes&(1<<proposer))!=0);
                voteEnds=Now+remaining;
            }
            End();
            if (result!=Ballot.Open) FinishVote(result);
        }

        internal Receipt Submit(BattleOrder order)
        {
            lastSubmission=null;
            if (!Active) return new Receipt { Error="Waiting for players" };
            if (Finished) return new Receipt { Error="Battle over" };
            order.Side=LocalSide;
            if (Hosting) return Commit(order,0);
            order.Write(Begin(Packet.Ask),game);
            return link.Send(Payload) ? SentAsk() : new Receipt { Error="Lost connection to the host" };
        }

        Receipt SentAsk()
        {
            var order=new Submission();
            awaitingReply.Enqueue(order);
            lastSubmission=order;
            return new Receipt { Pending=true };
        }

        // One reply per Ask on this stream. Match on receipt: a Refused can
        // finish before a previous Commit reaches its simulation tick.
        Submission Reply()
        {
            Check(awaitingReply.TryDequeue(out var order));
            return order;
        }

        internal void TrackMove(ref MoveBatch moves,int selected)
        {
            moves??=new MoveBatch { Selected=selected };
            lastSubmission.Moves=moves;
            ++moves.Pending;
        }

        void Resolve(Submission order,LanOrderState state,string notice)
        {
            order.State=state;
            if (order.Moves is not { } moves) { Feedback?.Invoke(notice); return; }
            if (state==LanOrderState.Applied) ++moves.Accepted;
            else moves.Error??=notice;
            if (--moves.Pending!=0) return;
            string message=moves.Selected==1 ? moves.Error ?? "Move confirmed" :
                $"{moves.Accepted} of {moves.Selected} moves confirmed";
            if (moves.Selected>1 && moves.Error!=null) message+="  /  "+moves.Error;
            MovesResolved?.Invoke(message,moves.Accepted==moves.Selected);
        }

        void ClearOrders()
        {
            lastSubmission=null;
            while (awaitingReply.TryDequeue(out var sent)) sent.State=LanOrderState.Cleared;
            while (awaitingTick.TryDequeue(out var queued)) queued.State=LanOrderState.Cleared;
        }

        Receipt Commit(BattleOrder order,int seat)
        {
            Publish();
            Begin(Packet.Commit).Write(game.Ticks);
            writer.Write((byte)seat);
            order.Write(writer,game);
            Broadcast(remember:true);
            return order.Apply(game);
        }

        void Handover(int side,bool reclaim=false)
        {
            if (Hosting)
            {
                Publish();
                Begin(Packet.Handover).Write(game.Ticks);
                writer.Write((sbyte)side);
                writer.Write(reclaim);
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
            Begin(Packet.Frame).Write(lastSent);
            writer.Write(check);
            if (check) { writer.Write(game.LanFingerprint()); nextCheck=lastSent+Hz; }
            Broadcast(remember:check);
        }

        // Replay the same decisions and checked frames as the live stream.
        // One outstanding batch bounds the guest queue even over a long battle.
        void Replay(Peer p)
        {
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
            Begin(Packet.Sync).Write(p.Boundary);
            writer.Write(game.Ticks);
            writer.Write(p.Cursor);
            writer.Write(tail);
            if (tail) writer.Write(p.Checksum.Value);
            p.Link.Send(Payload);
        }

        void Caught(Peer p,BinaryReader r)
        {
            Check(p.Boundary>=0 && r.ReadInt32()==p.Boundary && r.ReadInt32()==p.Cursor);
            if (p.Checksum.HasValue) Check(r.ReadUInt32()==p.Checksum);
            End();
            p.Ack=p.Boundary;
            p.Boundary=-1;
            p.Stalled=0;
            if (p.Checksum.HasValue && p.Cursor==history.Count && game.Ticks-p.Ack<=MaxPlayLag) Admit(p);
        }

        void Admit(Peer p)
        {
            // Anchor any last fraction of a second before joining live traffic.
            Publish();
            if (VoteId!=0) SendClock(Ballot.Cancelled);
            Begin(Packet.Play).Write(game.Ticks);
            writer.Write(game.LanFingerprint());
            WriteClock(Ballot.None);
            if (!p.Link.Send(Payload)) { Drop(p); return; }
            p.Rejoining=false;
            seats[p.Seat].Ready=true;
            // The winning fingerprint includes AI ownership. Play completes the report.
            if (Finished) return;
            Roster();
            int side=seats[p.Seat].Side;
            if ((handovers & (1<<MatchRules.IndexOf(side)))!=0) Handover(side,true);
            Feedback?.Invoke(seats[p.Seat].Name+" rejoined");
        }

        static string Message(Reason reason) => reason switch
        {
            Reason.Full => "All seats are taken. Choose another game.",
            Reason.Started => "The battle has already started. Only returning players can join.",
            Reason.Removed => "The host removed you from the game",
            Reason.Invalid => "Invalid LAN packet or unexpected message",
            Reason.Version => "Use the same game version on every computer",
            Reason.Map => "Different starting maps / check game versions",
            Reason.Timeout => "Connection timed out",
            _ => throw new InvalidDataException()
        };

        // The field shows only the last notice in a frame.
        string Left(string name) => ++departures==1 ? name+" left" : $"{departures} players left";

        void Drop(Peer p,Reason? reason=null)
        {
            if (reason.HasValue && p.Link.Connected)
            {
                Begin(Packet.Disconnect).Write((byte)reason.Value);
                p.Link.Send(Payload);
            }
            p.Link.Dispose();
            peers.Remove(p);
            int i=p.Seat;
            if (i<0) return;
            var seat=seats[i];
            if (Lobby || reason==Reason.Removed) tickets[i]=Guid.Empty;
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
            if (Active && Versus && !p.Rejoining && Count(seat.Side,true)==0) Handover(seat.Side);
            if (Stage==LanStage.Loading) TryStart();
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
                    Begin(Packet.Hello);
                    Identify();
                    writer.Write(LanLink.CleanName(Environment.MachineName));
                    writer.Write((CanRejoin(Address) ? ticket.token : Guid.Empty).ToByteArray());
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

        void Poll(Peer p)
        {
            try
            {
                while (p.Link.Receive(out var packet))
                {
                    p.Received=Now;
                    var r=Read(packet);
                    var type=(Packet)r.ReadByte();
                    if (type is not (Packet.Ask or Packet.Commit)) Check(packet.Length<=LanLink.MaxControlPacket);
                    if (Hosting) FromGuest(p,type,r);
                    else FromHost(type,r,packet);
                    if (!CanReceive(p)) return;
                    // A failed reply closes the socket, but complete inbound packets still belong to this seat.
                    if (!p.Link.Connected && (Hosting ? !peers.Contains(p) : p!=server)) return;
                }
            }
            catch (Exception e) when (Malformed(e))
            {
                if (Hosting) Drop(p,Reason.Invalid);
                else Fail(Reason.Invalid);
                return;
            }
            if (p.Link.Error!=null)
            {
                if (Hosting) Drop(p);
                else if (pending.Count==0 && (game==null || game.Ticks>=lastSent))
                    Fail(p.Link.RemoteClosed && (Active || Stage==LanStage.Loading) ? "The host left the battle" : p.Link.Error);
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
            double timeout=Stage==LanStage.Loading || p.Rejoining && !p.Checksum.HasValue ? 120 :
                Hosting && p.Seat<0 ? 5 : LiveTimeout;
            if (lag>=MaxLiveLag || now-p.Received>timeout || p.Stalled!=0 && now-p.Stalled>timeout)
            {
                if (Hosting) Drop(p,Reason.Timeout);
                else Fail(Reason.Timeout);
                return;
            }
            if (p.Rejoining) Replay(p);
            if (!Hosting || Finished || p.Seat<0 || p.Ping!=0 || now-p.PingAt<1) return;
            p.PingAt=now;
            p.Ping=++ping;
            Begin(Packet.Ping).Write(p.Ping);
            foreach (var s in seats) writer.Write(s.PingMs);
            p.Link.Send(Payload);
        }

        void FromGuest(Peer p,Packet type,BinaryReader r)
        {
            int i=p.Seat;
            if (i<0)
            {
                Check(type==Packet.Hello);
                if (!SameBuild(r)) { Drop(p,Reason.Version); return; }
                string name=Name(r);
                var token=new Guid(r.ReadBytes(16));
                End();
                if (p.Link.Error!=null) { Drop(p); return; }
                if (Lobby)
                {
                    for (i=1;i<MaxPlayers && seats[i].Connected;i++) { }
                    if (i==MaxPlayers) { Drop(p,Reason.Full); return; }
                    tickets[i]=Guid.NewGuid();
                    int initial=Preset==1 && Count(1)>Count(-1) ? -1 : 1;
                    if (Preset==2 || Rules.TeamCount>2)
                        for (int k=0;k<Rules.TeamCount;k++)
                            if (Rules.IsAI(MatchRules.SideAt(k))) { initial=MatchRules.SideAt(k); break; }
                    seats[i]=new LanSeat { Name=name, Connected=true, Side=initial };
                }
                else
                {
                    i=token==Guid.Empty ? -1 : Array.IndexOf(tickets,token);
                    if (!Active || i<=0 || seats[i].Connected) { Drop(p,Reason.Started); return; }
                    p.Rejoining=true;
                    seats[i].Connected=true;
                }
                p.Seat=i;
                WriteSeat(i,tickets[i],p.Rejoining);
                p.Link.Send(Payload);
                if (Lobby && Preset==2 && Count()>Rules.TeamCount)
                {
                    seats[i].Side=MatchRules.SideAt(Rules.TeamCount);
                    Configure(Map,Rules.Armies(Count(),EmptyTeams(Count())));
                }
                else if (Lobby && Rules.IsAI(seats[i].Side)) Configure(Map,Rules);
                else Roster();
                return;
            }
            switch (type)
            {
                case Packet.Pong when p.Ping!=0:
                    Check(r.ReadInt32()==p.Ping);
                    End();
                    seats[i].PingMs=(int)Math.Round((Now-p.PingAt)*1000);
                    p.Ping=0;
                    return;
                case Packet.Ready or Packet.Side:
                    // Start can cross a lobby edit. Loaded on this stream ends that window.
                    Check(!p.Rejoining && p.Hash==null && (Lobby || Stage==LanStage.Loading));
                    int revision=r.ReadInt32();
                    Check(revision>0 && revision<=Revision);
                    bool current=Lobby && revision==Revision;
                    if (type==Packet.Side)
                    {
                        int side=Side(r);
                        End();
                        if (current) SetSide(i,side);
                    }
                    else
                    {
                        bool ready=Bit(r);
                        End();
                        if (current && seats[i].Ready!=ready) { seats[i].Ready=ready; Roster(); }
                    }
                    return;
                case Packet.Loaded when (Stage==LanStage.Loading || p.Rejoining) && p.Hash==null:
                    p.Hash=r.ReadUInt32();
                    End();
                    if (p.Rejoining && p.Hash!=firstHash) Drop(p,Reason.Map);
                    else TryStart();
                    return;
                case Packet.Caught when Active && p.Rejoining:
                    Caught(p,r);
                    return;
                case Packet.Ack when Active && !p.Rejoining:
                    int ack=r.ReadInt32();
                    End();
                    Check(ack>p.Ack && ack<=lastSent);
                    p.Ack=ack;
                    p.Stalled=0;
                    return;
                case Packet.Propose when Active && !p.Rejoining:
                    int basis=r.ReadInt32();
                    float rate=r.ReadSingle();
                    End();
                    Check(basis>=0 && basis<=clockRevision && (rate==0 || ValidSpeed(rate)));
                    if (basis==clockRevision) Propose(i,rate);
                    // Matching requests can cross before either player sees the ballot.
                    else if (VoteId!=0 && basis==VoteId-1 && rate==ProposedRate) Cast(i,true);
                    return;
                case Packet.Vote when Active && !p.Rejoining:
                    int id=r.ReadInt32();
                    bool yes=Bit(r);
                    End();
                    Check(id>0 && id<=clockRevision);
                    if (id==VoteId) Cast(i,yes);
                    return;
                case Packet.Ask when Active && !p.Rejoining:
                    var order=BattleOrder.Read(r,game);
                    End();
                    if (order.Side!=seats[i].Side)
                    {
                        Begin(Packet.Refused);
                        p.Link.Send(Payload);
                    }
                    else Commit(order,i);
                    return;
                default: throw new InvalidDataException();
            }
        }

        void FromHost(Packet type,BinaryReader r,byte[] packet)
        {
            switch (type)
            {
                case Packet.Disconnect:
                    var reason=(Reason)r.ReadByte();
                    End();
                    Fail(reason);
                    return;
                case Packet.Setup when Stage==LanStage.Connecting && LocalSeat<0:
                    if (!SameBuild(r)) { Fail(Reason.Version); return; }
                    LocalSeat=r.ReadByte();
                    Check(LocalSeat>0 && LocalSeat<MaxPlayers);
                    Seed=r.ReadInt32();
                    var token=new Guid(r.ReadBytes(16));
                    Check(token!=Guid.Empty);
                    rejoining=Bit(r);
                    End();
                    pendingTicket=token;
                    if (rejoining && (!CanRejoin(Address) || token!=ticket.token || LocalSeat!=ticket.seat || Seed!=ticket.seed))
                        Fail("The host could not restore your original seat. Check which battle is running.",retry:false);
                    return;
                case Packet.Roster when LocalSeat>0:
                    ReadRoster(r);
                    return;
                case Packet.Ping when Revision>0:
                    int id=r.ReadInt32();
                    for (int i=0;i<MaxPlayers;i++)
                    {
                        seats[i].PingMs=r.ReadInt32();
                        Check(seats[i].PingMs>=0);
                    }
                    End();
                    Begin(Packet.Pong).Write(id);
                    link.Send(Payload);
                    return;
                case Packet.Start when Stage==LanStage.Ready && StartBlocker==null:
                    Check(r.ReadInt32()==Revision);
                    End();
                    Set(LanStage.Loading,"Preparing the field");
                    return;
                case Packet.Play when Stage==LanStage.Loading && game!=null && !rejoining:
                    End();
                    Set(LanStage.Playing,"Connected");
                    return;
                case Packet.Refused when Active:
                    End();
                    Resolve(Reply(),LanOrderState.Refused,"Order refused / wrong side");
                    return;
                case Packet.Sync or Packet.Play when rejoining && game!=null && !playReceived:
                case Packet.Commit or Packet.Handover or Packet.Frame when Active || rejoining && game!=null:
                case Packet.Clock when Active || playReceived:
                    int tick=r.ReadInt32();
                    bool replay=rejoining && !playReceived;
                    // Allow the final frame that crossed the host's lag limit before Poll.
                    Check(tick>=lastSent && (replay || tick-game.Ticks<=MaxLiveLag+Hz));
                    if (type==Packet.Frame)
                    {
                        Check(tick>lastSent);
                        bool hashed=Bit(r);
                        Check(hashed || !replay);
                        if (!hashed)
                        {
                            // Only the latest plain tick matters. Never let a minimized
                            // window fill the bounded queue with empty frames.
                            End();
                            lastSent=tick;
                            return;
                        }
                        r.ReadUInt32();
                        End();
                    }
                    else Check(replay || tick==lastSent);
                    if (type==Packet.Play)
                    {
                        Check(tick-game.Ticks<=MaxPlayLag);
                        playReceived=true;
                    }
                    if (type==Packet.Sync) { goal=r.ReadInt32(); Check(goal>=tick); }
                    lastSent=tick;
                    queuedBytes+=packet.Length;
                    Check(queuedBytes<=4*1024*1024 && pending.Count<256);
                    // History includes this seat's old orders. Only live commits
                    // answer a submission on the current connection.
                    if (type==Packet.Commit && !replay && r.ReadByte()==LocalSeat) awaitingTick.Enqueue(Reply());
                    pending.Enqueue((tick,packet));
                    return;
                default: throw new InvalidDataException();
            }
        }

        // Decode orders only at their exact tick. A referenced unit or site
        // might not exist yet when its packet first reaches the guest.
        void Apply(byte[] packet)
        {
            var r=Read(packet);
            var type=(Packet)r.ReadByte();
            Check(r.ReadInt32()==game.Ticks);
            switch (type)
            {
                case Packet.Frame:
                    bool mismatch=Bit(r) && r.ReadUInt32()!=game.LanFingerprint();
                    End();
                    if (mismatch) Fail("Battles fell out of sync / use matching builds");
                    return;
                case Packet.Commit:
                    int seat=r.ReadByte();
                    Check(seat<MaxPlayers && seats[seat].Name!=null);
                    var order=BattleOrder.Read(r,game);
                    End();
                    Check(order.Side==seats[seat].Side);
                    var result=order.Apply(game);
                    if (seat==LocalSeat && Active)
                    {
                        Resolve(awaitingTick.Dequeue(),result.Error==null ? LanOrderState.Applied : LanOrderState.Failed,
                            result.Error ?? (order.Kind==Request.Withdraw ? FieldGame.WithdrawalSent : "Order confirmed"+result.Detail));
                    }
                    return;
                case Packet.Clock:
                    ReadClock(r);
                    return;
                case Packet.Handover:
                    int side=Side(r);
                    bool reclaim=Bit(r);
                    End();
                    Check(Versus && Rules.HasSide(side) && !Rules.IsAI(side) &&
                        reclaim==((handovers & (1<<MatchRules.IndexOf(side)))!=0));
                    Handover(side,reclaim);
                    return;
                case Packet.Sync:
                    Check(r.ReadInt32()>=game.Ticks);
                    int cursor=r.ReadInt32();
                    bool tail=Bit(r);
                    uint hash=tail ? game.LanFingerprint() : 0;
                    if (tail && r.ReadUInt32()!=hash) { Fail("Battle replay fell out of sync"); return; }
                    End();
                    confirmed=game.Ticks;
                    Begin(Packet.Caught).Write(confirmed);
                    writer.Write(cursor);
                    if (tail) writer.Write(hash);
                    link.Send(Payload);
                    return;
                case Packet.Play:
                    if (r.ReadUInt32()!=game.LanFingerprint()) { Fail("Battle replay fell out of sync"); return; }
                    ReadClock(r);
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

        internal int Advance(float dt)
        {
            if (!Guest || game==null || !Active && !rejoining) return 0;
            bool replay=rejoining;
#if ENABLE_PROFILER
            using var advance=(replay ? replayMarker : advanceMarker).Auto();
#endif
            double deadline=replay ? Now+.008 : 0;
            int steps=0, lag=PendingTicks;
            // At 4x and 20 fps the host adds four ticks a frame. Keep the fractional catch-up credit.
            const int maxLiveSteps=8;
            credit=Math.Min(maxLiveSteps,credit+Math.Max(0,dt)*Speed*Hz*(lag>4 ? 1.15f : 1));
            int limit=rejoining ? 256 : lag>Hz/2 ? maxLiveSteps : (int)credit;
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
                        game.Tick();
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
                if (steps>0) Status=$"Catching up / {game.Ticks} of {Math.Max(lastSent,goal)} ticks";
                return steps;
            }
            // Poll stops reading replies once the winning frame has landed.
            if (game.Winner!=0) ClearOrders();
            credit=Math.Max(0,credit-steps);
            if (game.Ticks==lastSent) credit=Math.Min(1,credit);
            if (game.Ticks>confirmed)
            {
                confirmed=game.Ticks;
                Begin(Packet.Ack).Write(confirmed);
                link.Send(Payload);
            }
            return steps;
        }
    }
}
