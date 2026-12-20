// Standalone real TCP/UDP exercise. From the checkout root in zsh:
// sdk=/Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/Resources/Scripting/DotNetSdk
// roslyn=("$sdk"/sdk/10.*/Roslyn/bincore)
// refs=()
// for f in "$sdk"/packs/Microsoft.NETCore.App.Ref/10.*/ref/net10.0/*.dll; do refs+=("-r:$f"); done
// mkdir -p Logs/LanSockets
// "$sdk/dotnet" "$roslyn/csc.dll" -nologo -langversion:9 -nostdlib+ -optimize+ "${refs[@]}" -out:Logs/LanSockets/LanSockets.dll Assets/Scripts/{LanLink,LanSession,Simulation/MatchRules}.cs Tools/LanSockets.cs &&
// "$sdk/dotnet" exec --runtimeconfig "$roslyn/csc.runtimeconfig.json" Logs/LanSockets/LanSockets.dll
// Pass --offline to run just the packet checks (local Unix streams, no TCP/UDP).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;

namespace Siltline
{
    // Only the Unity simulation is replaced. The hash depends on each tick,
    // every decision's order and side, the seed, the rules and AI ownership.
    public enum District { Alder, Frostmill, DryHollow, WhiteBasin, RedSalt }
    static class Vale
    {
        internal static District Normalize(District map) => District.RedSalt;
        internal static string Title(District map) => "Red Salt";
    }
    static class Town { internal const int Short=2400, Medium=3600, Standard=4500, Long=5400; }
    sealed class Force
    {
        internal int Bases => 1;
        internal (bool Lost,int Id)[] Sites => throw new NotSupportedException();
    }
    struct Receipt { internal bool Pending; internal string Error; internal string Detail=>null; }

    sealed class Skirmish
    {
        internal const float Step=.05f;
        internal readonly MatchRules Rules;
        internal int Ticks, AiMask;
        internal int WinAt;
        internal int Winner => WinAt>0 && Ticks>=WinAt ? 1 : 0;
        uint hash;
        internal Skirmish(LanSession lan)
        {
            hash=(uint)lan.Seed;
            Rules=lan.Rules;
            AiMask=Rules.AiMask;
            Mix((int)lan.Map); Mix((int)Rules.Mode); Mix((int)Rules.Rival);
            Mix(Rules.Minutes); Mix(Rules.Supplies); Mix(Rules.TownTarget);
            Mix(Rules.Versus ? 1 : 0); Mix(Rules.TeamCount); Mix(AiMask);
            for (int i=0;i<Rules.TeamCount;i++) Mix((int)Rules.FactionFor(MatchRules.SideAt(i)));
        }
        internal void Mix(int value) => hash=unchecked((hash^(uint)value)*16777619u);
        internal void Tick() { Mix(++Ticks); Mix(AiMask); }
        internal uint LanFingerprint() => hash;
        internal bool IsAI(int side) => (AiMask & (1<<MatchRules.IndexOf(side)))!=0;
        internal void Handover(int side) { AiMask|=1<<MatchRules.IndexOf(side); Mix(AiMask); }
        internal void Reclaim(int side) { AiMask&=~(1<<MatchRules.IndexOf(side)); Mix(AiMask); }
    }

    struct BattleOrder
    {
        internal int Side, Value;
        internal void Write(BinaryWriter w,Skirmish game) { w.Write(Side); w.Write(Value); }
        internal static BattleOrder Read(BinaryReader r,Skirmish game)
        {
            var order=new BattleOrder { Side=r.ReadInt32(), Value=r.ReadInt32() };
            if (!game.Rules.HasSide(order.Side) || order.Value<0) throw new InvalidDataException();
            return order;
        }
        internal Receipt Apply(Skirmish game)
        {
            if (Value==int.MaxValue) return new Receipt { Error="Order expired" };
            game.Mix(Side); game.Mix(Value);
            return default;
        }
    }

#if !UNITY_WEBGL
    internal sealed partial class LanLink
    {
        internal void CheckInterfaceChange()
        {
            uint mask=Bits(IPAddress.Parse("255.255.255.0"));
            var wifi=IPAddress.Parse("192.0.2.1");
            var wired=IPAddress.Parse("198.51.100.1");
            var previous=new HashSet<(IPAddress,uint,string)> { (wifi,mask,"old"), (wired,mask,"wired") };
            networks.Add((wifi,mask,"new"));
            networks.Add((wired,mask,"wired"));
            networks.Add((IPAddress.Parse("198.51.100.2"),mask,"wired"));
            Found=new[]{"192.0.2.9","198.51.100.2","198.51.100.9","127.0.0.1"};
            foreach (var ip in Found) seen[ip]=(new LanOffer("Host",1,false),0);
            PruneOffers(0,previous);
            if (Found.Length!=2 || !Found.Contains("198.51.100.9") || !Found.Contains("127.0.0.1"))
                throw new InvalidOperationException("Replaced adapter or newly local address survived discovery");
        }
    }
#endif

    // Test-only access to each client's real stream, below the trusted UI.
    internal sealed partial class LanSession
    {
        void PrepareLobby()
        {
            ConfigureHost();
            link=new LanLink();
            LocalSeat=0;
            seats[0]=new LanSeat { Name="Host", Side=1, Host=true, Ready=true, Connected=true };
            Set(LanStage.Waiting,"");
            Configure(District.RedSalt,new MatchRules(BattleMode.Conquest));
        }

        internal void CheckTransitions()
        {
            Set(LanStage.Browse,BrowsePrompt);
            EditAddress("127.0.0.1",paste:true);
            EditAddress("invalid",paste:true);
            string error=Status;
            Join(Address,0); // Even an invalid port must not get as far as the transport.
            Check(Stage==LanStage.Browse && Address=="127.0.0.1" && error!=BrowsePrompt && Status==error);
            EditAddress("127.0.0.2",paste:true);
            Check(Address=="127.0.0.2" && Status==BrowsePrompt);
            EditAddress("192.168.100.100");
            EditAddress(Address+"1");
            error=Status;
            Join(Address,0);
            Check(Address=="192.168.100.100" && error!=BrowsePrompt && Status==error);
            PrepareLobby();
            var peer=new Peer(new LanLink());
            void Deliver()
            {
                var r=Read(Payload.ToArray());
                FromGuest(peer,(Packet)r.ReadByte(),r);
            }
            void Hello(Guid token)
            {
                peers.Add(peer);
                Begin(Packet.Hello);
                Identify();
                writer.Write("Guest");
                writer.Write(token.ToByteArray());
                Deliver();
            }
            void Edit(Packet type,int revision,sbyte value,bool reject=false,bool extra=false)
            {
                Begin(type).Write(revision);
                writer.Write(value);
                if (extra) writer.Write((byte)0);
                try { Deliver(); }
                catch (InvalidDataException) when (reject) { return; }
                if (reject) throw new InvalidOperationException($"Accepted {type} in {Stage} at revision {revision}");
            }

            // Reject a crew-based build before allocating it a seat, even at the same version.
            peers.Add(peer);
            Begin(Packet.Hello).Write(0x534C002Bu);
            writer.Write(Version);
            writer.Write("Guest");
            writer.Write(Guid.Empty.ToByteArray());
            Deliver();
            Check(peer.Seat<0 && !peers.Contains(peer));
            peer=new Peer(new LanLink());
            Hello(Guid.Empty);
            Edit(Packet.Side,Revision,-1);
            var first=peer;
            peer=new Peer(new LanLink());
            Hello(Guid.Empty);
            Edit(Packet.Side,Revision,-1);
            Edit(Packet.Ready,Revision,1);
            var teammate=peer;
            peer=first;
            Edit(Packet.Ready,Revision,1);
            int start=Revision;
            Start();
            Edit(Packet.Ready,start,0);
            Edit(Packet.Side,start,1);
            Edit(Packet.Ready,start-1,0);
            Edit(Packet.Side,start-1,1);
            Edit(Packet.Side,start,0,reject:true);
            Edit(Packet.Ready,start,2,reject:true);
            Edit(Packet.Side,start+1,1,reject:true);
            Edit(Packet.Ready,start,0,reject:true,extra:true);
            Check(NeedsBuild && Revision==start && seats[1].Ready && seats[1].Side==-1);
            var match=new Skirmish(this);
            Begin(Packet.Loaded).Write(match.LanFingerprint());
            Deliver();
            Edit(Packet.Ready,start,1,reject:true);
            peer=teammate;
            Begin(Packet.Loaded).Write(match.LanFingerprint());
            Deliver();
            peer=first;
            Loaded(match);
            Check(Active && match.AiMask==0);
            Edit(Packet.Side,start,1,reject:true);

            // A forged clock frame cannot substitute for a proposal.
            Begin(Packet.Clock).Write(true);
            writer.Write(4f);
            try { Deliver(); throw new InvalidOperationException("Guest set the clock"); }
            catch (InvalidDataException) { }
            TogglePause();
            Check(!Paused && VoteNeeded==2 && VoteYes==1);
            int expired=VoteId;
            voteEnds=Now-1;
            Edit(Packet.Vote,expired,1);
            Check(!Paused && VoteId==0);
            TogglePause();
            Edit(Packet.Vote,expired,1);
            Check(!Paused && VoteId!=0 && VoteYes==1);
            ChangeSpeed(2);
            Check(!Paused && VotingOnPause && VoteYes==1);
            Edit(Packet.Vote,VoteId,1);
            Check(Paused && VoteId==0 && Speed==2);
            TogglePause();
            Check(!Paused && VoteId==0);
            Begin(Packet.Propose).Write(clockRevision);
            writer.Write(0f);
            var simultaneous=Payload.ToArray();
            TogglePause();
            var request=Read(simultaneous);
            FromGuest(peer,(Packet)request.ReadByte(),request);
            Check(Paused && VoteId==0);
            TogglePause();
            ChangeSpeed(1);
            Check(!Paused && Speed==1);
            TogglePause();
            Check(VoteId!=0 && !Paused);
            var token=tickets[1];
            Drop(teammate);
            Check(!Paused && VoteId==0);
            string oneDeparture=Status;
            Check(match.AiMask==0 && HandoverTick<0);
            Drop(peer);
            Check(match.IsAI(-1) && Status!=oneDeparture);
            int entries=history.Count;
            peer=new Peer(new LanLink());
            Hello(token);
            Edit(Packet.Ready,start,1,reject:true);
            Begin(Packet.Loaded).Write(firstHash);
            Deliver();
            peer.Cursor=history.Count;
            peer.Boundary=match.Ticks;
            peer.Checksum=match.LanFingerprint();
            Begin(Packet.Caught).Write(peer.Boundary);
            writer.Write(peer.Cursor);
            writer.Write(peer.Checksum.Value);
            peer.Link.Dispose();
            Deliver();
            Check(!seats[1].Connected && !seats[1].Ready && tickets[1]==token &&
                match.IsAI(-1) && history.Count==entries);
            peer=new Peer(new LanLink());
            Hello(token);
            Check(peer.Rejoining && peer.Seat==1);
        }

        internal void CheckSubmissions()
        {
            using var host=new LanSession("test");
            host.ConfigureHost();
            host.link=new LanLink();
            host.LocalSeat=0;
            host.seats[0]=new LanSeat { Name="Host", Side=1, Ready=true, Connected=true };
            host.seats[1]=new LanSeat { Name="Guest", Side=-1, Ready=true, Connected=true };
            host.seats[2]=new LanSeat { Name="Peer", Side=1, Ready=true, Connected=true };
            host.Revision=1;
            host.Setup(District.RedSalt,new MatchRules(BattleMode.Conquest,versus:true));
            host.Set(LanStage.Playing,"");
            host.game=new Skirmish(host);
            var guest=new Peer(new LanLink()) { Seat=1 };
            host.peers.Add(guest);
            var token=Guid.NewGuid();
            const string local="127.0.0.1";
            var notices=new List<string>();
            Feedback+=notices.Add;

            void Deliver(byte[] packet=null)
            {
                packet??=host.Payload.ToArray();
                var r=Read(packet);
                FromHost((Packet)r.ReadByte(),r,packet);
            }
            void SetupSeat(string address,int seat,Guid issued,bool replay)
            {
                Dispose();
                Guest=true;
                link=new LanLink();
                Address=address;
                port=LanLink.Port;
                Set(LanStage.Connecting,"");
                host.WriteSeat(seat,issued,replay);
                Deliver();
            }
            void Connect(bool replay=false)
            {
                SetupSeat(local,guest.Seat,token,replay);
                host.Roster();
                Deliver();
                game=new Skirmish(this);
                if (!replay) { Set(LanStage.Playing,""); return; }
                foreach (var entry in host.history) Deliver(entry.data);
                host.Begin(Packet.Play).Write(host.game.Ticks);
                host.writer.Write(host.game.LanFingerprint());
                host.WriteClock(Ballot.None);
                Deliver();
                Advance(0);
            }
            // Only the successful socket write is skipped. Feed each Ask to the
            // real host later so several submissions can be in flight at once.
            ILanOrder Send()
            {
                Check(SentAsk().Pending && LastSubmission.State==LanOrderState.Pending);
                return LastSubmission;
            }
            void Respond(int value,bool wrongSide=false)
            {
                new BattleOrder { Side=wrongSide ? -LocalSide : LocalSide, Value=value }.Write(Begin(Packet.Ask),game);
                var r=host.Read(Payload.ToArray());
                host.FromGuest(guest,(Packet)r.ReadByte(),r);
                Deliver();
            }

            Connect();
            var first=Send();
            var second=Send();
            var failed=Submit(default); // Disconnected test link.
            Check(!failed.Pending && failed.Error!=null && LastSubmission==null);
            host.seats[2].Connected=host.seats[2].Ready=false;
            host.Roster();
            Deliver();
            // Rebuilding the field and dropping out again never made the seat playable.
            host.seats[2].Connected=true;
            host.Roster();
            Deliver();
            host.seats[2].Connected=false;
            host.Roster();
            Deliver();
            Check(!host.Submit(new BattleOrder { Value=1 }).Pending && host.LastSubmission==null);
            Deliver();
            Advance(0);
            Check(notices.Single()=="Peer left" && first.State==LanOrderState.Pending && second.State==LanOrderState.Pending);
            Respond(2);
            host.game.Tick();
            host.Publish();
            Deliver();
            Respond(int.MaxValue);
            Advance(0);
            Check(first.State==LanOrderState.Applied && second.State==LanOrderState.Pending);
            Advance(Skirmish.Step);
            Check(second.State==LanOrderState.Failed && notices.SequenceEqual(new[]{"Peer left","Order confirmed","Order expired"}));

            var queued=Send();
            var refused=Send();
            Respond(3);
            Respond(4,wrongSide:true);
            Check(queued.State==LanOrderState.Pending && refused.State==LanOrderState.Refused && notices.Last()=="Order refused / wrong side");
            Advance(0);
            Check(queued.State==LanOrderState.Applied && refused.State==LanOrderState.Refused && notices.Count==5);

            var results=new List<(string message,bool all)>();
            MovesResolved+=(message,all)=>results.Add((message,all));
            MoveBatch moves=null;
            var accepted=Send();
            TrackMove(ref moves,3);
            Send();
            TrackMove(ref moves,3);
            Send();
            TrackMove(ref moves,3);
            Respond(3);
            Respond(4,wrongSide:true);
            Respond(int.MaxValue);
            Check(results.Count==0 && accepted.State==LanOrderState.Pending);
            Advance(0);
            Check(results.Count==1 && !results[0].all && moves.Accepted==1 &&
                accepted.State==LanOrderState.Applied && notices.Count==5);

            moves=null;
            Send();
            TrackMove(ref moves,1);
            Respond(4);
            Advance(0);
            Check(results.Count==2 && results[1].all && moves.Accepted==1 && notices.Count==5);

            moves=null;
            var committed=Send();
            TrackMove(ref moves,2);
            var unanswered=Send();
            TrackMove(ref moves,2);
            Respond(5);
            host.Begin(Packet.Disconnect).Write((byte)Reason.Timeout);
            Deliver();
            Check(Stage==LanStage.Failed && LastSubmission==null && committed.State==LanOrderState.Cleared &&
                unanswered.State==LanOrderState.Cleared && queued.State==LanOrderState.Applied);
            // A new host sends Setup but never supplies a roster. The old seat still belongs to us.
            SetupSeat("127.0.0.2",2,Guid.NewGuid(),false);
            Check(Stage==LanStage.Connecting && CanRejoin(local) && !CanRejoin(Address));
            SetupSeat(local,2,token,true);
            Check(Stage==LanStage.Failed && !CanRetry && CanRejoin(local));
            SetupSeat(local,guest.Seat,Guid.NewGuid(),true);
            Check(Stage==LanStage.Failed && !CanRetry && CanRejoin(local));
            ++host.Seed;
            SetupSeat(local,guest.Seat,token,true);
            Check(Stage==LanStage.Failed && !CanRetry && CanRejoin(local));
            --host.Seed;
            SetupSeat(local,guest.Seat,token,true);
            host.seats[guest.Seat].Side=1;
            host.Roster();
            Deliver();
            Check(Stage==LanStage.Failed && !CanRetry && CanRejoin(local));
            host.seats[guest.Seat].Side=-1;
            Connect(replay:true);
            Check(Active && notices.Count==5 && results.Count==2 && LastSubmission==null);
            var fresh=Send();
            Advance(0);
            Check(fresh.State==LanOrderState.Pending && committed.State==LanOrderState.Cleared && unanswered.State==LanOrderState.Cleared);
            var abandoned=Send();
            Respond(6);
            Feedback+=_=>Dispose();
            Advance(0);
            Check(Stage==LanStage.Idle && notices.Count==6 && fresh.State==LanOrderState.Applied &&
                abandoned.State==LanOrderState.Cleared);

            Connect(replay:true);
            Check(Active && fresh.State==LanOrderState.Applied && abandoned.State==LanOrderState.Cleared);
            var late=Send();
            game.WinAt=host.game.WinAt=game.Ticks+1;
            host.game.Tick();
            host.Publish();
            Deliver();
            Advance(Skirmish.Step);
            Check(Active && game.Winner!=0 && late.State==LanOrderState.Cleared && LastSubmission==null);
            Check(Submit(default).Error=="Battle over");
            Dispose();
            Check(!CanRejoin(local));
        }

#if !UNITY_WEBGL
        // Exercise LanLink's real framing, backpressure and Poll without a network listener.
        Peer ConnectLocal(LanSession guest)
        {
            static LanLink Stream(Socket socket,bool fromGuest)
            {
                // Ready also sets TCP-only options, which Unix sockets reject.
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                socket.Blocking=false;
                socket.SendBufferSize=4096;
                var stream=new LanLink();
                typeof(LanLink).GetField("peer",flags).SetValue(stream,socket);
                typeof(LanLink).GetField("fromGuest",flags).SetValue(stream,fromGuest);
                typeof(LanLink).GetProperty("Connected",flags).SetValue(stream,true);
                return stream;
            }

            using var listener=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
            var address=new UnixDomainSocketEndPoint(Path.Combine("Logs/LanSockets",Path.GetRandomFileName()));
            listener.Bind(address);
            listener.Listen(1);
            var client=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
            client.Connect(address);
            var peer=new Peer(Stream(listener.Accept(),true));
            peers.Add(peer);
            guest.link=Stream(client,false);
            guest.server=new Peer(guest.link);
            guest.Guest=true;
            guest.Set(LanStage.Connecting,"");
            guest.Poll(); // Hello carries the saved ticket on reconnect.
            return peer;
        }

        void StartGuests(params LanSession[] guests)
        {
            foreach (var guest in guests) { guest.Poll(); guest.SetReady(true); }
            Poll();
            Start();
            Loaded(new Skirmish(this));
            foreach (var guest in guests) { guest.Poll(); guest.Loaded(new Skirmish(guest)); }
            Poll();
            foreach (var guest in guests) { guest.Poll(); Check(Active && guest.Active); }
        }

        Peer StartLocal(LanSession guest)
        {
            PrepareLobby();
            var peer=ConnectLocal(guest);
            Poll();
            SetSide(peer.Seat,-1);
            StartGuests(guest);
            Check(guest.LocalSide==-1);
            return peer;
        }

        void ReceiveVictory(LanSession guest,Peer peer,LanStage stage=LanStage.Playing)
        {
            for (int i=0;i<100;i++)
            {
                Poll();
                guest.Poll();
                guest.Advance(Skirmish.Step);
                if (guest.Stage==stage && guest.game?.Winner==game.Winner && guest.pending.Count==0) return;
            }
            throw new InvalidOperationException($"Victory stalled at {peer.Cursor}/{history.Count} entries, guest {guest.Stage} tick {guest.game?.Ticks}/{game.Ticks}");
        }

        internal void CheckMovingRejoin()
        {
            using var guest=new LanSession("test");
            using var other=new LanSession("test");
            PrepareLobby();
            ConnectLocal(guest);
            Poll();
            ConnectLocal(other);
            Poll();
            Arrange(4);
            SetSide(2,2);
            SetSide(0,-1);
            SetSide(1,-2);
            StartGuests(guest,other);
            Check(LocalSide==-1 && guest.LocalSide==-2 && other.LocalSide==2 && Rules.IsAI(1) &&
                game.AiMask==Rules.AiMask && !game.IsAI(-2) && !game.IsAI(2) && HandoverTick<0);
            Check(guest.Submit(new BattleOrder { Value=21 }).Pending && other.Submit(new BattleOrder { Value=22 }).Pending);
            Poll();
            foreach (var player in new[]{guest,other})
            {
                player.Poll();
                player.Advance(0);
                Check(player.LastSubmission.State==LanOrderState.Applied && player.game.LanFingerprint()==game.LanFingerprint());
            }
            guest.Dispose();
            Poll();
            other.Poll();
            other.Advance(0);
            Check(other.game.IsAI(-2) && !other.game.IsAI(2) && other.game.LanFingerprint()==game.LanFingerprint());
            other.Dispose();
            Poll();
            Check(!Paused && game.IsAI(1) && game.IsAI(-2) && game.IsAI(2) && !game.IsAI(-1));
            var peer=ConnectLocal(guest);
            Poll();
            guest.Poll();
            guest.Loaded(new Skirmish(guest));
            Poll();
            guest.Poll();
            guest.Advance(0); // Caught is in flight while the host issues another order.
            Check(peer.Rejoining && peer.Checksum.HasValue && peer.Boundary==game.Ticks);
            for (int i=0;i<Hz+1;i++) { game.Tick(); Publish(); }
            Submit(new BattleOrder { Value=37 });
            TogglePause(); // Only the host is playing until the guest finishes reconnecting.
            Poll();
            guest.Poll();
            guest.Advance(0);
            Poll();
            Check(Paused && guest.Active && guest.Paused && !GuestBehind && peer.Ack==game.Ticks &&
                guest.LocalSide==-2 && !game.IsAI(-2) && game.IsAI(2) && game.IsAI(1) &&
                game.LanFingerprint()==guest.game.LanFingerprint());
        }

        internal void CheckReplayVictory(bool loaded)
        {
            using var guest=new LanSession("test");
            var peer=StartLocal(guest);
            var token=guest.ticket.token;
            // The last Ack and EOF reach the host together, just before the guest returns.
            game.Tick();
            Publish();
            guest.Poll();
            guest.TogglePause(); // The host may lose its reply before draining the Ack.
            guest.Advance(Skirmish.Step);
            guest.Dispose();
            var returning=loaded ? ConnectLocal(guest) : null;
            Poll();
            Check(peer.Ack==game.Ticks && !peers.Contains(peer) && !seats[peer.Seat].Ready &&
                seats[peer.Seat].Connected==loaded);
            Check(game.IsAI(-1) && token!=Guid.Empty);
            if (returning!=null)
            {
                // Caught followed by EOF must not reclaim the team even briefly.
                int before=history.Count;
                uint hash=game.LanFingerprint();
                guest.Poll();
                guest.Loaded(new Skirmish(guest));
                Poll();
                guest.Poll();
                guest.Advance(0);
                guest.Dispose();
                Poll();
                Check(returning.Ack==game.Ticks && !seats[peer.Seat].Connected && game.IsAI(-1) &&
                    history.Count==before && game.LanFingerprint()==hash);
            }
            // A guest still loading at victory must cross more than one replay batch.
            int ticks=loaded ? Hz : 33*Hz;
            for (int i=game.Ticks;i<ticks;i++) { game.Tick(); Publish(); }
            peer=ConnectLocal(guest);
            Poll();
            guest.Poll();
            Check(peer.Rejoining && guest.NeedsBuild && guest.ticket.token==token);
            game.WinAt=game.Ticks+1;
            guest.Loaded(new Skirmish(guest) { WinAt=game.WinAt });
            if (loaded)
            {
                Poll(); // The host wins while the previous tail's Sync is in flight.
                Check(peer.Checksum.HasValue && peer.Boundary==game.Ticks);
            }
            game.Tick();
            Publish();
            int entries=history.Count;
            uint final=game.LanFingerprint();
            ReceiveVictory(guest,peer,LanStage.Loading);
            Check(guest.rejoining && peer.Boundary==game.Ticks && peer.Cursor==entries && !GuestBehind);
            var last=history[entries-1];
            Check(last.tick==game.Ticks && (Packet)last.data[0]==Packet.Frame);
            // A second packet in the very same read as Caught must not revive gameplay.
            guest.Inject(-1,42);
            guest.Begin(Packet.Propose).Write(guest.clockRevision);
            guest.writer.Write(4f);
            Check(guest.link.Send(guest.Payload));
            ReceiveVictory(guest,peer);
            Check(guest.Confirmed==game.Ticks &&
                guest.game.LanFingerprint()==final && game.LanFingerprint()==final && history.Count==entries);
            Check(!Paused && Speed==1 && !peer.Rejoining && seats[peer.Seat].Ready &&
                guest.LastSubmission==null && tickets[peer.Seat]==token && game.IsAI(-1));
            Console.WriteLine($"PASS victory with {(loaded?"Sync":"Loaded")} in flight, replayed {entries} entries through tick {guest.Confirmed}, matching hash {final:X8}, AI and ticket retained");
        }

        internal void CheckBufferedVictory()
        {
            using var guest=new LanSession("test");
            var peer=StartLocal(guest);
            Check(guest.Submit(new BattleOrder { Value=1 }).Pending);
            var late=guest.LastSubmission;
            guest.TogglePause();
            // Fill the stream with valid packets until the winning frame must queue.
            for (int i=0;i<4096 && peer.Link.Writable;i++) Roster();
            Check(peer.Link.Connected && !peer.Link.Writable);
            long sent=peer.Link.BytesSent;
            game.WinAt=guest.game.WinAt=1;
            game.Tick();
            Publish();
            Check(peer.Link.BytesSent==sent);
            uint final=game.LanFingerprint();
            ReceiveVictory(guest,peer);
            Check(peer.Link.BytesSent>sent &&
                guest.game.LanFingerprint()==final && late.State==LanOrderState.Cleared && guest.LastSubmission==null);
            TogglePause();
            ChangeSpeed(4);
            Check(Submit(default).Error=="Battle over" && !Paused && Speed==1 && game.LanFingerprint()==final);
        }

        internal void CheckVictoryTimeout()
        {
            using var guest=new LanSession("test");
            var peer=StartLocal(guest);
            Drop(peer,Reason.Started);
            guest.Poll();
            Check(guest.Stage==LanStage.Failed && guest.CanRetry && guest.CanRejoin(guest.Address));
            guest.Dispose();
            peer=ConnectLocal(guest);
            Poll();
            guest.Poll();
            Poll(); // Drain the Pong but withhold Loaded.
            Check(peer.Rejoining && peer.Hash==null && guest.NeedsBuild);
            using var late=new LanSession("test");
            var handshake=ConnectLocal(late);
            game.WinAt=1;
            game.Tick();
            Publish();
            Poll();
            Check(!handshake.Link.Connected && peer.Link.Connected && peers.Count==1);
            peer.Received=Now-121;
            Poll();
            guest.Poll();
            Check(peers.Count==0 && !seats[peer.Seat].Connected && tickets[peer.Seat]==guest.ticket.token &&
                guest.Stage==LanStage.Failed && guest.Status==Message(Reason.Timeout) && game.IsAI(-1));
        }
#endif

        internal long Traffic => link.BytesSent+link.BytesReceived;
        internal void Inject(int side,int value,bool trailing=false)
        {
            new BattleOrder { Side=side, Value=value }.Write(Begin(Packet.Ask),game);
            if (trailing) writer.Write((byte)0);
            if (!link.Send(Payload)) throw new IOException("Injection failed");
            SentAsk();
        }
    }

    static class LanSockets
    {
        const string Address="127.0.0.1";
        const float Frame=1/60f;
        static readonly LanSession[] players=Enumerable.Range(0,4).Select(_=>new LanSession("test")).ToArray();
        static readonly Skirmish[] games=new Skirmish[4];
        static readonly List<string>[] notices=players.Select(_=>new List<string>()).ToArray();
        static LanSession Host => players[0];
        static Skirmish Game => games[0];
        static int port;
        static int replayMax;

        static void Require(bool condition,string step)
        {
            if (condition) return;
            var details=players.Select((p,i)=>$"{i}: {p.Stage} {p.Status} tick {games[i]?.Ticks}");
            throw new InvalidOperationException(step+" / "+string.Join(", ",details));
        }

        static int Update(int i)
        {
            var lan=players[i];
            lan.Poll();
            bool replay=lan.Stage==LanStage.Loading;
            int steps=lan.Advance(Frame);
            if (replay) replayMax=Math.Max(replayMax,steps);
            if (lan.NeedsBuild) lan.Loaded(games[i]=new Skirmish(lan));
            return steps;
        }

        static void Pump()
        {
            for (int i=0;i<4;i++) Update(i);
        }

        static void Until(Func<bool> done,string step,System.Action pump=null,int timeout=6000)
        {
            var timer=Stopwatch.StartNew();
            while (!done())
            {
                Require(timer.ElapsedMilliseconds<timeout,step);
                if (pump==null) Pump(); else pump();
                Thread.Sleep(1);
            }
        }

        static void Join(int i)
        {
            players[i].Join(Address,port);
            Until(()=>players[i].Stage==LanStage.Ready,"join "+i);
            Require(players[i].LocalSeat==i && Host.Seats[i].Connected,"seat "+i);
        }

        static void Ready()
        {
            foreach (var p in players.Skip(1)) p.SetReady(true);
            Until(()=>players.All(p=>p.StartBlocker==null),"ready");
        }

        static void Teams()
        {
            void Expect(int count,params int[] sides)
            {
                Until(()=>players.All(p=>p.Revision==Host.Revision && p.Rules.TeamCount==count &&
                    p.Seats.Select(s=>s.Side).SequenceEqual(sides)),"team assignment "+string.Join(",",sides));
                Require(players.All(p=>p.Rules.Equals(Host.Rules) && p.Seats.Skip(1).All(s=>!s.Ready)),
                    "team settings or readiness differed");
            }

            Ready();
            Host.Arrange(4,2);
            Expect(4,1,-1,2,-2);
            Require(Host.Versus && Host.Rules.AiMask==0,"four independent players");
            Ready();
            var original=Host.Rules.FactionFor(-2);
            var target=Host.Rules.FactionFor(2);
            Host.CycleFaction(-2);
            Expect(4,1,-1,2,-2);
            Require(Host.Rules.FactionFor(-2)!=original,"fourth faction did not change");
            for (int i=0;i<MatchRules.FactionCount && Host.Rules.FactionFor(-2)!=target;i++) Host.CycleFaction(-2);
            Expect(4,1,-1,2,-2);
            Require(players.All(p=>p.Rules.FactionFor(2)==target && p.Rules.FactionFor(-2)==target),
                "two teams sharing a faction");

            Ready();
            players[3].RequestSide(2);
            Expect(4,1,-1,2,2);
            Require(Host.Rules.IsAI(-2) && !Host.Rules.IsAI(2),"vacated fourth team");
            Host.Arrange(3);
            Expect(3,1,-1,2,2);
            Require(!Host.Rules.HasSide(-2) && Host.Rules.AiMask==0,"removed fourth team");
            Host.Arrange(2,1);
            Expect(2,1,-1,1,-1);
            Require(Host.Versus && Host.Rules.AiMask==0,"split teams");
            Host.Arrange(2,0);
            Expect(2,1,1,1,1);
            Require(!Host.Versus && Host.Rules.IsAI(-1) && !Host.Rules.IsAI(1),"co-op against Thorn");
            players[1].RequestSide(-1);
            Expect(2,1,-1,1,1);
            Host.SetSide(0,-1); Host.SetSide(2,-1); Host.SetSide(3,-1);
            Expect(2,-1,-1,-1,-1);
            Require(Host.Versus && Host.Rules.IsAI(1) && !Host.Rules.IsAI(-1),"all players against Alder");
            Ready();
            Host.SetSide(0,1); Host.SetSide(2,1); Host.SetSide(3,1);
            Expect(2,1,-1,1,1);
            Require(Host.Versus && Host.Rules.AiMask==0,"restored versus teams");
        }

        static void Lobby()
        {
            var rules=new MatchRules(BattleMode.Holdout,5);
            using var browser=new LanSession("old");
            using (var busy=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp))
            {
                busy.Bind(new IPEndPoint(IPAddress.Loopback,port));
                Host.Host(District.RedSalt,rules,port);
                Require(Host.Stage==LanStage.Waiting && !Host.Discovering,"host without discovery");
                browser.Join(Address,port);
                Until(()=>browser.Stage==LanStage.Failed,"manual join",()=>{ browser.Poll(); Pump(); });
                Require(browser.Status.Contains("version"),"version rejection without discovery");
                Require(!browser.CanRetry,"retry offered after direct version rejection");
            }
            browser.Browse(port);
            Require(browser.Discovering && browser.Scanning && !browser.CanRetry,"initial scan");
            void Browse() { browser.Poll(); Pump(); }
            int Index() => Array.IndexOf(browser.Found,Address);
            Until(()=>!browser.Scanning && Index()>=0,"discovery recovery",Browse,8000);
            var offer=browser.Offer(Index());
            Require(offer.Compatible && !offer.Battle && offer.Open==3 && offer.Name==Host.Seats[0].Name,"advertisement");
            browser.Rescan();
            Require(browser.Scanning && browser.Address==Address && browser.Offer(Index()).Name==offer.Name,"rescan");
            browser.ClearAddress();
            Require(browser.Address=="" && Index()>=0,"clear address");
            browser.JoinOffer(-1);
            Require(browser.Stage==LanStage.Browse && browser.Address=="","stale selection opened a connection");
            browser.JoinOffer(Index());
            Until(()=>browser.Stage==LanStage.Failed,"listed game join",Browse);
            Require(browser.Status.Contains("version") && browser.Address==Address,"listed game chose a different host or port");
            Require(!browser.CanRetry,"retry offered after listed game version rejection");
            Host.Start();
            Require(Host.Stage==LanStage.Waiting && Host.StartBlocker!=null,"host still needs a guest");
            Join(1); Join(2); Join(3);
            browser.Browse(port);
            Until(()=>Index()>=0 && browser.Offer(Index()).Open==0,"full listing",Browse);
            browser.Rescan();
            browser.JoinOffer(Index());
            Require(browser.Stage==LanStage.Browse && browser.Address==Address,"refresh offered a full lobby");
            string full=browser.Status;
            int displayed=Host.MenuRevision,settings=Host.Revision;
            Host.Kick(2);
            Until(()=>!Host.Seats[2].Connected && players[2].Stage==LanStage.Failed,"kick");
            Require(players[2].Status.Contains("removed"),"kick message");
            Require(!players[2].CanRetry && !players[2].CanRejoin(Address),"removed seat offered for return");
            Until(()=>Index()>=0 && browser.Offer(Index()).Open==1,"seat reopened",Browse);
            Require(browser.Status!=full,"stale full listing after a seat opened");
            Join(2);
            Require(Host.MenuRevision!=displayed && Host.Revision==settings,"reused seat kept stale controls or reset settings");
            Teams();
            Ready();
            int revision=Host.Revision;
            players[3].SetReady(true); // A response already in flight for the old settings.
            Host.Configure(District.RedSalt,new MatchRules(BattleMode.TownControl,10,200,Difficulty.Regular,Town.Short,alderFaction:Faction.Frontier));
            Host.Start();
            Require(!Host.NeedsBuild && Host.Revision==revision+1 && Host.StartBlocker!=null,"blocked start");
            Until(()=>players.All(p=>p.Revision==Host.Revision && p.Seats.Skip(1).All(s=>!s.Ready)),"reset guests");
            Require(players.All(p=>p.Rules.AlderFaction==Faction.Frontier),"faction propagation");
            Require(Host.Map==District.RedSalt && players.All(p=>p.Map==Host.Map && p.Rules.Equals(Host.Rules)),"settings");
            Ready();
            Host.Start();
            Until(()=>players.All(p=>p.Active && !p.Paused),"start");
            Host.TogglePause();
            Until(()=>players.All(p=>p.VoteId!=0 && p.VoteNeeded==3 && !p.Paused),"host pause needs a majority");
            int vote=Host.VoteId;
            players[1].Answer(vote,true);
            players[1].Answer(vote,true);
            players[2].Answer(vote,false);
            Until(()=>players.All(p=>p.VoteYes==2) && players[2].MyVote==-1,"duplicate answer or premature pause");
            players[3].Answer(vote,false);
            Until(()=>players.All(p=>p.VoteId==0 && !p.Paused),"split vote keeps playing");

            players[2].TogglePause();
            Until(()=>players.All(p=>p.VoteId!=0 && p.VoteYes==1),"guest proposal");
            players[1].Answer(Host.VoteId,true);
            players[3].Answer(Host.VoteId,true);
            Until(()=>players.All(p=>p.Paused && p.VoteId==0),"guest majority pause");
            players[2].ChangeSpeed(.5f);
            Until(()=>players.All(p=>p.VoteId!=0 && p.Paused && p.Speed==1),"guest speed requires consent");
            players[1].Answer(Host.VoteId,true);
            Host.Answer(Host.VoteId,true);
            Until(()=>players.All(p=>p.Paused && p.Speed==.5f && p.VoteId==0),"speed vote kept pause");
            Host.TogglePause();
            Until(()=>players.All(p=>!p.Paused && p.Speed==.5f),"host resume");
            players[2].ChangeSpeed(2);
            Until(()=>players.All(p=>p.VoteId!=0),"pending speed");
            players[1].Answer(Host.VoteId,true);
            Host.ChangeSpeed(4);
            Until(()=>players.All(p=>!p.Paused && p.Speed==4 && p.VoteId==0),"host speed override");
            Until(()=>Index()>=0 && browser.Offer(Index()).Battle,"battle advertisement",Browse);
            browser.JoinOffer(Index());
            Require(browser.Stage==LanStage.Browse && browser.Discovering,"spectator joined without a return ticket");
            Console.WriteLine("PASS discovery, version, kick, 2-4 teams, shared factions, AI teams, stale readiness, start and clock");
        }

        static void Orders()
        {
            foreach (var inbox in notices) inbox.Clear();
            uint before=Game.LanFingerprint();
            players[1].Inject(1,42);
            Until(()=>notices[1].Count!=0,"refusal");
            Require(notices[1].Single().Contains("wrong side") && notices.Sum(n=>n.Count)==1 &&
                Game.LanFingerprint()==before,"private refusal");
            Game.Tick();
            Host.Submit(new BattleOrder { Value=2 }); // Host order between a tick and Publish.
            players[3].Submit(new BattleOrder { Value=3 });
            players[1].Submit(new BattleOrder { Value=4 });
            Until(()=>notices[3].Count==1 && notices[1].Count==2,"order receipts");
            Require(notices[1].Last()=="Order confirmed" && notices[3].Single()=="Order confirmed" &&
                notices.Sum(n=>n.Count)==3,"private confirmation");
            Aligned();
            before=Game.LanFingerprint();
            players[2].Inject(1,17,true);
            Until(()=>players[2].Stage==LanStage.Failed && !Host.Seats[2].Connected,"malformed order");
            Require(Game.LanFingerprint()==before && players[1].Active && players[3].Active,"malformed packet isolation");
            Continue(80);
            Rejoin(2);
            Console.WriteLine("PASS private wrong-side rejection and confirmation, ordered commits, malformed peer isolation");
        }

        static void Aligned()
        {
            Until(()=>players.All(p=>!p.Active || p.Confirmed==Game.Ticks),"acknowledgements");
            Require(players.Select((p,i)=>!p.Active || games[i].LanFingerprint()==Game.LanFingerprint()).All(v=>v),"fingerprint");
        }

        static void Continue(int ticks)
        {
            int end=Game.Ticks+ticks;
            Until(()=>Game.Ticks==end,"host progression",()=>{
                Pump();
                Require(!Host.Paused,"unexpected shared pause");
                Game.Tick();
                Host.Publish();
            });
            Aligned();
        }

        static void Rejoin(int i)
        {
            var p=players[i];
            if (p.Stage==LanStage.Failed)
            {
                Require(p.CanRetry,"retry disconnected guest");
                p.Retry();
            }
            else
            {
                p.Browse(port);
                p.Join(Address,port);
            }
            Require(p.Stage==LanStage.Connecting && !p.CanRetry,"reconnecting");
            Until(()=>p.Stage==LanStage.Loading && !p.NeedsBuild,"rebuild");
            int start=Game.Ticks;
            Until(()=>Game.Ticks>=start+45,"no stall while rebuilding",()=>{
                for (int j=0;j<4;j++) if (j!=i) Update(j);
                Require(!Host.Paused,"rejoiner paused host");
                Game.Tick();
                if (Game.Ticks%7==0) Host.Submit(new BattleOrder { Value=Game.Ticks });
                Host.Publish();
            });
            // Keep issuing orders during the last round trip. The guest must
            // join a moving stream even when every reply has a stale cursor.
            int frames=0;
            Until(()=>p.Active,"delayed replay",()=>{
                for (int j=0;j<4;j++) if (j!=i) Update(j);
                Require(!Host.Paused,"delayed replay paused host");
                Game.Tick();
                if (Game.Ticks%7==0) Host.Submit(new BattleOrder { Value=Game.Ticks });
                Host.Publish();
                if (++frames%12==0) Update(i);
            });
            Require(p.LocalSeat==i && Host.Seats[i].Ready,"token reclaim");
            Aligned();
        }

        static void Recover()
        {
            players[1].Dispose();
            Until(()=>!Host.Seats[1].Connected && players[3].HandoverTick>=0,"handover");
            Require(Host.HandoverTick==players[2].HandoverTick && Game.IsAI(-1) &&
                notices[3].Last().EndsWith(" left"),"handover tick and notice");
            Continue(200);
            using var stranger=new LanSession("test");
            stranger.Join(Address,port);
            Until(()=>stranger.Stage==LanStage.Failed,"stranger",()=>{ stranger.Poll(); Pump(); });
            Require(stranger.Status.Contains("already started"),"no ticket");
            Require(!stranger.CanRetry,"retry offered without a return ticket");
            using var probe=new TcpClient(AddressFamily.InterNetwork);
            probe.Connect(IPAddress.Loopback,port);
            int hostNotices=notices[0].Count,otherNotices=notices[3].Count;
            Rejoin(1);
            Require(games.All(g=>g.AiMask==0) && replayMax<=256,"reclaim");
            Require(notices[0].Count==hostNotices+1 && notices[3].Count==otherNotices+1 &&
                notices[0].Last()==notices[3].Last(),"missing or duplicate return notice");
            Console.WriteLine($"PASS continuation, AI handover, token-only rejoin, replay and reclaim (max {replayMax} replay ticks/call)");
        }

        static void Backpressure()
        {
            int start=Game.Ticks;
            void SlowGuest()
            {
                Update(0); Update(1); Update(3);
                players[2].Poll(); // Still answering pings but not consuming simulation ticks.
                Require(!Host.Paused && players[1].Active && players[3].Active,"isolated guest delayed other seats");
                Game.Tick();
                Host.Publish();
            }
            // Longer than the packet queue. Keep orders and checksums in order,
            // then recover the same seat without leaving or stopping the host.
            Until(()=>Game.Ticks>=start+150,"background guest",SlowGuest);
            Host.Submit(new BattleOrder { Value=Game.Ticks });
            Until(()=>Game.Ticks>=start+300,"guest lag",SlowGuest);
            Require(Host.GuestBehind && players[2].Active && games[2].Ticks==start &&
                games[1].Ticks>=Game.Ticks-8 && games[3].Ticks>=Game.Ticks-8,"other seats fell behind");
            Continue(120);
            Require(!Host.GuestBehind && players[2].Active && Host.Seats[2].Ready,"temporary lag lost seat");
            start=Game.Ticks;
            Until(()=>!Host.Seats[2].Connected,"stalled guest timeout",SlowGuest,20000);
            Until(()=>players[2].Stage==LanStage.Failed,"timeout notice");
            Require(players[2].Status.Contains("timed out") && !Host.GuestBehind &&
                Game.Ticks>start+20,"timeout recovery");
            Continue(30);
            Rejoin(2);
            Console.WriteLine("PASS guest catches up, times out on a longer stall and rejoins a running battle");
        }

        static void Measure()
        {
            const int ticks=2400;
            int target=Game.Ticks+ticks, lead=0, frame=0, lagging=0;
            var steps=new List<int>(ticks*(players.Length-1));
            var start=players.Select(p=>p.Traffic).ToArray();
            var clock=Stopwatch.StartNew();
            int carry=0;
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            while (Game.Ticks<target)
            {
                Update(0);
                if (Host.GuestBehind) lagging++;
                carry+=80;
                while (carry>=60 && Game.Ticks<target) { Game.Tick(); carry-=60; }
                if (frame%120==0) Host.Submit(new BattleOrder { Value=frame });
                Host.Publish();
                lead=Math.Max(lead,Game.Ticks-Host.Confirmed);
                for (int i=1;i<4;i++)
                {
                    if (i==3 && frame%480 is >=300 and <306) continue;
                    steps.Add(Update(i));
                    Require(players[i].Active,"lost guest during measurement");
                }
                frame++;
                int delay=(int)(1000.0*frame/60-clock.Elapsed.TotalMilliseconds);
                if (delay>0) Thread.Sleep(delay);
                Require(clock.Elapsed.TotalSeconds<45,"test duration");
            }
            Aligned();
            double seconds=clock.Elapsed.TotalSeconds;
            allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
            steps.Sort();
            Console.WriteLine($"{ticks} ticks at 4x over {seconds:F2}s, 60 Hz, guest 3 stalls six frames every 8s");
            Console.WriteLine($"host and guests together allocated {(double)allocated/frame:F1} B/frame on the test thread");
            Console.WriteLine($"max lead {lead} ticks, guest lag {lagging} frames, Advance max {steps.Last()} p99 {steps[(int)(.99*steps.Count)]}");
            for (int i=1;i<4;i++)
                Console.WriteLine($"guest {i}: RTT {Host.Seats[i].PingMs} ms, {(players[i].Traffic-start[i])/seconds:F0} B/s (TCP payload + framing, both directions)");
            Require(lead<=21 && steps.Last()<=8,"pacing");
        }

        static void Main(string[] args)
        {
            using (var session=new LanSession("test")) session.CheckTransitions();
            Console.WriteLine("PASS lobby edits across start and failed rejoin with ticket recovery");
            using (var session=new LanSession("test")) session.CheckSubmissions();
            Console.WriteLine("PASS local order matching, application errors, early refusal, disconnect, replay, victory and reentrant leave");
#if !UNITY_WEBGL
            using (var link=new LanLink()) link.CheckInterfaceChange();
            using (var session=new LanSession("test")) session.CheckMovingRejoin();
            Console.WriteLine("PASS four-team start with AI Alder, orders, independent handovers and moving rejoin");
            using (var session=new LanSession("test")) session.CheckReplayVictory(loaded:true);
            using (var session=new LanSession("test")) session.CheckReplayVictory(loaded:false);
            using (var session=new LanSession("test")) session.CheckBufferedVictory();
            using (var session=new LanSession("test")) session.CheckVictoryTimeout();
            Console.WriteLine("PASS queued victory drains, late gameplay ignored, pending order cleared, unfinished handshake closed and stalled rebuild timed out");
#endif
            if (args.Contains("--offline")) return;
            using (var probe=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp))
            {
                probe.Bind(new IPEndPoint(IPAddress.Loopback,0));
                port=((IPEndPoint)probe.LocalEndPoint).Port;
            }
            for (int i=0;i<4;i++) players[i].Feedback+=notices[i].Add;
            try
            {
                Lobby();
                Orders();
                Recover();
                Backpressure();
                Measure();
                games[3].Mix(12345);
                Continue(25);
                Until(()=>players[3].Stage==LanStage.Failed,"desync");
                Require(players[3].Status.Contains("out of sync"),"desync message");
                Host.Dispose();
                Until(()=>players[1].Stage==LanStage.Failed && players[2].Stage==LanStage.Failed,"host leaving");
                Require(players.Skip(1).Take(2).All(p=>p.Status=="The host left the battle"),"host left message");
                Console.WriteLine("PASS divergence detected and host departure reported to both remaining guests");
            }
            finally { foreach (var p in players) p.Dispose(); }
        }
    }
}
