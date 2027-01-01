// Standalone real TCP/UDP exercise. It plays the network code against the compiled rules: in zsh, after `python3 Tools/siltline.py compile`,
// managed=/Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/Resources/Scripting
// sdk=$managed/DotNetSdk; roslyn=("$sdk"/sdk/10.*/Roslyn/bincore); out=Logs/LanSockets; mkdir -p $out
// cp Logs/siltline/compile/player/Siltline.Simulation.dll $managed/Managed/UnityEngine/UnityEngine.CoreModule.dll $out
// refs=(); for f in "$sdk"/packs/Microsoft.NETCore.App.Ref/10.*/ref/net10.0/*.dll $out/{Siltline.Simulation,UnityEngine.CoreModule}.dll; do refs+=("-r:$f"); done
// "$sdk/dotnet" "$roslyn/csc.dll" -nologo -langversion:9 -nowarn:0436 -nostdlib+ -optimize+ "${refs[@]}" -out:$out/Siltline.Game.dll -r:Assets/Plugins/BouncyCastle.Cryptography.dll Assets/Scripts/{LanLink,LanSession,FriendInvite,FriendTls,InviteGateway}.cs Tools/LanSockets.cs &&
// cp Assets/Plugins/BouncyCastle.Cryptography.dll $out && "$sdk/dotnet" exec --runtimeconfig "$roslyn/csc.runtimeconfig.json" $out/Siltline.Game.dll
// On a farm, compile with -define:HOLDFAST_ROUTER_SIMULATION and pass --invite /absolute/path/to/Tools/invite_router.py for TLS and loopback gateway checks.
// Pass --returns for the seat recovery cases alone.
// Pass --offline to run just the packet checks (local Unix streams, no TCP/UDP).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;

namespace Siltline
{
    // Only the battle and its orders are replaced. The hash depends on each tick,
    // every decision's order and side, the seed, the rules and AI ownership.
    static class Frame { internal static void Part<T>(T item,Action<T> run) => run(item); }
    static class BattleMath { internal static string FloatMode="float32"; }
    static class RulesVersion { internal static readonly ushort Number=0x90; }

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
            Mix(Rules.Versus ? 1 : 0); Mix(Rules.TeamCount); Mix(AiMask); Mix(Rules.Pairs ? 1 : 0);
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
        internal const string Failed="Order failed";
        // Reading refuses more than Valid does, as with the points and teams of a real order.
        internal const int Unreadable=123456789;
        internal int Side, Value;
        internal bool Valid(Skirmish game) => game.Rules.HasSide(Side) && Value>=0;
        internal static BattleOrder Pass(Wire w,Skirmish game,BattleOrder order=default,bool solo=false)
        {
            order.Side=w.Int(order.Side);
            order.Value=w.Int(order.Value);
            Wire.Check(!w.Reading || order.Value!=Unreadable && order.Valid(game));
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
        internal void CheckOffers()
        {
            // Both shipped readers require this exact prefix before decoding the name at offset 6.
            var oldPrefix=Encoding.ASCII.GetBytes("Siltline!");
            bool OldReader(byte[] packet)
            {
                if (!packet.AsSpan().StartsWith(oldPrefix)) return false;
                var data=packet.AsSpan(oldPrefix.Length);
                return data.Length is >=7 and <=30 && data[4]<MaxPlayers && data[5]<=1 &&
                    Encoding.ASCII.GetString(data.Slice(6))=="Guest";
            }
            foreach (byte revision in new byte[]{0x3b,0x62})
            {
                var old=oldPrefix.Concat(new byte[]{0x53,0x4c,0,revision,2,0}).Concat(Encoding.ASCII.GetBytes("Guest")).ToArray();
                if (!OldReader(old) || !TryOffer(old,out var previous) || previous.Compatible ||
                    previous.Map!=null || previous.Mode!=null || previous.Name!="Guest" ||
                    previous.Open!=2 || previous.Battle) throw new InvalidOperationException("Legacy listing");
            }
            Advertise("Guest",2,false,District.Foundry,BattleMode.Breakthrough);
            if (OldReader(advertisement) || !TryOffer(advertisement,out var current) ||
                !current.Compatible || current.Name!="Guest" || current.Map!=District.Foundry ||
                current.Mode!=BattleMode.Breakthrough) throw new InvalidOperationException("New listing");
            if (!OldReader(legacyAdvertisement) || TryOffer(legacyAdvertisement,out _) ||
                BinaryPrimitives.ReadUInt32BigEndian(legacyAdvertisement.AsSpan(oldPrefix.Length))!=Protocol)
                throw new InvalidOperationException("Older clients need one listing with our actual version");
            int map=Prefix.Length+6;
            if (TryOffer(advertisement.AsSpan(0,map+1),out _)) throw new InvalidOperationException("Truncated listing");
            foreach (int field in new[]{map,map+1})
            {
                var damaged=(byte[])advertisement.Clone();
                damaged[field]=255;
                if (TryOffer(damaged,out _)) throw new InvalidOperationException("Invalid battle settings");
            }
        }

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
            foreach (var ip in Found) seen[ip]=(new LanOffer("Host",1,false,Protocol,District.RedSalt,BattleMode.Holdout),0);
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
            seats[0]=new LanSeat { Name=PlayerName, Side=1, Host=true, Ready=true, Connected=true };
            Set(LanStage.Waiting,"");
            Configure(District.RedSalt,new MatchRules(BattleMode.Conquest));
        }

#if HOLDFAST_ROUTER_SIMULATION
        void CheckArmies()
        {
            if (Lobby) return;
            if (NeedsBuild && Count()==1) Loaded(new Skirmish(this));
            Check(Active);
            for (int i=0;i<Rules.TeamCount;i++)
            {
                int side=MatchRules.SideAt(i);
                if (game.IsAI(side)!=(Count(side,true)==0))
                    throw new Exception($"Side {side} has {Count(side,true)} ready players, AI={game.IsAI(side)}");
            }
        }

        internal void CheckReturns()
        {
            int failed=0;
            foreach (var stage in new[]{"lobby","loading","battle"})
            foreach (var change in new[]{"cut","restart","lease","port","address","offlinePort","offlineAddress","lobbyPort","lobbyAddress","silent","removed","rotate","kick","leaveAgain","kickAgain","timeoutAgain","retryAgain","fullHistory"})
            foreach (var path in new[]{"retry","old","new"})
            {
                bool again=change.EndsWith("Again");
                if ((again || change=="fullHistory") && (stage=="lobby" || path!="retry")) continue;
                if (stage=="lobby" && change is "silent" or "lobbyPort" or "lobbyAddress") continue;
                PrepareLobby();
                using var guest=new LanSession("test") { PlayerName="Alex" };
                using var other=new LanSession("test") { PlayerName="Ben" };
                using var restarted=new LanSession("test") { PlayerName="Alex" };
                var player=guest;
                void Wait(Func<bool> ok)
                {
                    double end=Now+5;
                    while (!ok() && Now<end)
                    {
                        Poll(); player.Poll(); other.Poll();
                        if (player.game!=null) player.Advance(Skirmish.Step);
                        Thread.Sleep(1);
                    }
                    if (!ok()) throw new Exception($"{stage} {change} {path} {Stage} {player.Stage} {player.Status}");
                }
                FriendListener Open(bool replacing=false)
                {
                    bool movePort=replacing && change.EndsWith("port",StringComparison.OrdinalIgnoreCase);
                    bool moveAddress=replacing && change.EndsWith("address",StringComparison.OrdinalIgnoreCase);
                    var ip=IPAddress.Parse(moveAddress ? "93.184.216.35" : "93.184.216.34");
                    var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                    socket.SetSocketOption(SocketOptionLevel.Socket,SocketOptionName.ReuseAddress,true);
                    socket.Bind(new IPEndPoint(LanLink.SimulatedAddress(ip),movePort ? 0 : InvitePort));
                    socket.Listen(4);
                    return new FriendListener(socket,new IPEndPoint(ip,((IPEndPoint)socket.LocalEndPoint).Port));
                }
                Check(Invite(BeginInvite(),Open()));
                var original=friends.Current;
                guest.JoinFriend(original);
                Wait(()=>KnockName=="Alex");
                AnswerKnock(KnockName,true);
                Wait(()=>guest.Lobby);
                Check(guest.Seats[0].Name==PlayerName && guest.Seats[1].Name=="Alex");
                if (change=="kick")
                {
                    other.JoinFriend(original);
                    Wait(()=>KnockName=="Ben");
                    AnswerKnock(KnockName,true);
                    Wait(()=>other.Lobby);
                    Kick(2);
                    Wait(()=>other.Stage==LanStage.Failed && guest.Revision==Revision);
                }
                if (change=="rotate" || path=="new" && stage=="lobby" && friends.Current==original) NewCode();
                var newest=friends.Current;
                if (change is "kick" or "rotate") Check(newest.Code()!=original.Code());
                var token=tickets[1];
                bool offline=change.StartsWith("offline");
                void Replace()
                {
                    if (offline)
                    {
                        guest.Lost("Router restarted");
                        Wait(()=>!seats[1].Connected);
                    }
                    string told=null;
                    void Hear(string notice) => told=notice;
                    Feedback+=Hear;
                    Invite(request,null);
                    Check(told==(Active ? LostInvite : null));
                    Check(Invite(BeginInvite(),Open(true)));
                    Check(told==(Active ? change=="lease" ? LostInvite : MovedInvite : null));
                    Feedback-=Hear;
                    Check((change=="lease")==original.IPv4.Equals(InviteEndpoint));
                    if (change!="lease") Check(Status.Contains("no longer works"));
                    Check(CopyInvite(false)==null && Status==AddressNotice);
                    Check(FriendInvite.Decode(CopyInvite(true),out newest)==null);
                    Check(newest.Code()!=original.Code() && newest.IPv4.Equals(InviteEndpoint));
                    Check(Lobby ? newest.Key!=null : newest.Key==null && friends.Current==null);
                    if (!offline) Wait(()=>guest.joining.Code()==newest.Code());
                }
                if (change.StartsWith("lobby")) Replace();
                if (stage!="lobby")
                {
                    SetSide(1,-1);
                    Wait(()=>guest.LocalSide==-1);
                    guest.SetReady(true);
                    Wait(()=>StartBlocker==null);
                    if (stage=="loading" && change=="cut") guest.Lost("Cut before Start");
                    Start();
                    if (guest.Guest) Wait(()=>guest.NeedsBuild);
                    if (stage=="battle")
                    {
                        Loaded(new Skirmish(this));
                        guest.Loaded(new Skirmish(guest));
                        Wait(()=>Active && guest.Active);
                    }
                }
                if (change is "lease" or "address" or "port" || offline) Replace();
                if (change=="fullHistory")
                {
                    historyLeft=-1;
                    restarted.ticket=guest.ticket;
                    player=restarted;
                    player.JoinFriend(original);
                    Wait(()=>player.Stage==LanStage.Failed);
                    Check(player.Status==Message(Reason.History) && seats[1].Ready &&
                        peers.Single(p=>p.Seat==1).Link.Connected);
                    player=guest;
                    if (NeedsBuild)
                    {
                        Loaded(new Skirmish(this));
                        guest.Loaded(new Skirmish(guest));
                    }
                    Wait(()=>Active && guest.Active);
                    game.Tick();
                    Publish();
                    Wait(()=>guest.game.Ticks==game.Ticks);
                    Check(game.LanFingerprint()==guest.game.LanFingerprint());
                    CheckArmies();
                    Console.WriteLine($"PASS {stage} full history preserves original player");
                    continue;
                }
                // Leave the original TCP stream open but unread. The host still counts the seat.
                using var silent=change is "silent" or "removed" || again && Active ? guest.link : null;
                if (silent!=null) guest.link=null;
                if (guest.Guest)
                {
                    bool live=guest.Active;
                    guest.Lost("Lost connection");
                    Check(guest.Dropped==live);
                }
                if (silent==null) Wait(()=>!seats[1].Connected);
                else Check(seats[1].Connected);
                if (change=="removed")
                {
                    var lease=request;
                    newest=friends.Return;
                    Kick(1);
                    Check(tickets[1]==Guid.Empty);
                    if (Lobby) newest=friends.Current;
                    else Check(friends==null && lease.IsCancellationRequested && !CanInvite);
                }
                if (path=="new" && newest==original)
                {
                    Check(CopyInvite(false)==null);
                    Check(FriendInvite.Decode(CopyInvite(true),out newest)==null && newest.Key==null);
                }
                if (path=="new") Check(newest.Code()!=original.Code());
                if (change=="restart") { guest.Dispose(); player=restarted; }
                if (path=="retry" && !player.CanRetry)
                {
                    Check(change=="restart");
                    CheckArmies();
                    Console.WriteLine($"PASS {stage} {change} {path} Retry unavailable after quitting. Paste a lobby invite.");
                    continue;
                }
                if (path=="retry") player.Retry();
                else
                {
                    Check(FriendInvite.Decode((path=="new" ? newest : original).Code(),out var pasted)==null);
                    if (!Lobby && change=="offlinePort" && path=="new")
                    {
                        // The host can reply Started before the new route's first roster.
                        player.BeginGuest(new LanLink(),"",pasted.IPv4.Port,true);
                        player.joining=pasted;
                        player.Fail(Reason.Started);
                        Check(player.CanRetry && player.Status!=Message(Reason.Started));
                        player.Retry();
                    }
                    else player.JoinFriend(pasted);
                }
                Wait(()=>player.Stage==LanStage.Failed || KnockName!=null || player.NeedsBuild);
                if (again)
                {
                    Check(player.NeedsBuild && player.rejoining);
                    if (NeedsBuild)
                    {
                        Loaded(new Skirmish(this));
                        player.Loaded(new Skirmish(player));
                        Wait(()=>Active);
                    }
                    var returning=peers.Single(p=>p.Seat==1);
                    Check(returning.Rejoining && !seats[1].Ready);
                    CheckArmies();
                    if (change=="kickAgain") Kick(1);
                    else if (change=="timeoutAgain")
                    {
                        returning.Received=Now-121;
                        Poll(returning);
                    }
                    else player.Lost("Disconnected again");
                    Wait(()=>!seats[1].Connected);
                    CheckArmies();
                    if (change!="retryAgain")
                    {
                        Console.WriteLine($"PASS {stage} {change} AI in command");
                        continue;
                    }
                    player.Retry();
                    Wait(()=>player.NeedsBuild);
                }
                bool moved=!original.IPv4.Equals(InviteEndpoint);
                bool expected=path=="new" || (path=="retry" && !offline && change!="removed" &&
                    (!Lobby || change=="lease" || moved)) || (Lobby ? newest==original : !moved);
                if (!Lobby && change is "restart" or "removed") expected=false;
                if (change=="removed") Check(!player.Lobby && !player.NeedsBuild && Count()==1);
                if (KnockName!=null)
                {
                    Check(Lobby);
                    Check(change!="removed" || path=="new");
                    AnswerKnock(KnockName,change!="removed");
                    if (change=="removed") { expected=false; Wait(()=>player.Stage==LanStage.Failed); }
                    else Wait(()=>player.Lobby);
                }
                if (player.NeedsBuild)
                {
                    Check(player.rejoining && player.LocalSeat==1 && tickets[1]==token);
                    player.Loaded(new Skirmish(player));
                    if (NeedsBuild) Loaded(new Skirmish(this));
                    Wait(()=>player.Active && seats[1].Ready);
                    Check(game.LanFingerprint()==player.game.LanFingerprint());
                }
                CheckArmies();
                bool back=player.Active || player.Lobby;
                bool ok=back==expected && (back || player.Status==FriendInvite.Unreachable ||
                    player.Status==FriendInvite.Reconnect || change=="restart" && player.Status==FriendInvite.NoSeat || change=="removed" && player.Status==Message(Reason.Declined));
                if (change=="silent") Check(peers.Count(p=>p.Seat==1)==1 && !peers.Any(p=>p.Seat==1 && p.Rejoining));
                if (!ok) failed++;
                Console.WriteLine($"{(ok?"PASS":"FAIL")} {stage} {change} {path} {(back?"back in":player.Status)}");
            }
            Check(failed==0);
        }

        internal void CheckInviteVictory()
        {
            using var guest=new LanSession("test") { PlayerName="Amy" };
            void Wait(Func<bool> done)
            {
                double end=Now+5;
                while (!done() && Now<end)
                {
                    Poll(); guest.Poll();
                    if (guest.game!=null) guest.Advance(Skirmish.Step);
                    Thread.Sleep(1);
                }
                Check(done());
            }
            guest.JoinFriend(friends.Current);
            Wait(()=>KnockName=="Amy");
            AnswerKnock(KnockName,true);
            Wait(()=>guest.Lobby);
            guest.SetReady(true);
            Wait(()=>StartBlocker==null);
            Start();
            Wait(()=>guest.NeedsBuild);
            Loaded(new Skirmish(this) { WinAt=1 });
            guest.Loaded(new Skirmish(guest) { WinAt=1 });
            Wait(()=>Active && guest.Active);
            game.Tick();
            Publish();
            Wait(()=>guest.Finished);
            Check(guest.game.LanFingerprint()==game.LanFingerprint());
            Console.WriteLine($"Winner received, listener open={InviteOpen}, lease active={request!=null}");
            Check(!InviteOpen && request==null);
        }

        internal void CheckInviteChanges()
        {
            var failures=new List<string>();
            void Expect(bool ok,string step)
            {
                Console.WriteLine((ok ? "PASS " : "FAIL ")+step);
                if (!ok) failures.Add(step);
            }
            PrepareLobby();
            Socket listening=null;
            FriendListener Open()
            {
                var socket=listening=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                socket.SetSocketOption(SocketOptionLevel.Socket,SocketOptionName.ReuseAddress,true);
                socket.Bind(new IPEndPoint(IPAddress.Loopback,InvitePort));
                socket.Listen(5);
                return new FriendListener(socket,new IPEndPoint(IPAddress.Parse("93.184.216.34"),((IPEndPoint)socket.LocalEndPoint).Port));
            }
            var attempt=BeginInvite();
            Check(AskingRouter && CopyInvite(false)==null && Status.Contains("Waiting"));
            Invite(attempt,Open());
            CopyInvite(false);
            var expired=friends;
            Invite(attempt,null);
            Check(Status==LostInvite && friends==null && !AskingRouter && attempt.IsCancellationRequested);
            Check(Invite(BeginInvite(),Open()));
            Expect(friends!=expired && warned==null && CopyInvite(true)==null,"replace expired lease in the same lobby");
            Invite(attempt,null);
            Check(friends!=null);
            using var a=new LanSession("test") { PlayerName="Amy" };
            using var b=new LanSession("test") { PlayerName="Ben" };
            using var c=new LanSession("test") { PlayerName="Cam" };
            void Wait(Func<bool> done)
            {
                double end=Now+6;
                while (!done() && Now<end) { Poll(); a.Poll(); b.Poll(); c.Poll(); Thread.Sleep(1); }
                Check(done());
            }
            foreach (string phase in new[]{"handshake","hello","knock"})
            {
                PrepareLobby();
                Check(Invite(BeginInvite(),Open()));
                a.JoinFriend(friends.Current);
                Check(listening.Poll(2000000,SelectMode.SelectRead));
                Poll(); // Take the key snapshot before the client starts TLS.
                if (phase=="hello")
                {
                    double end=Now+5;
                    while (peers.Count==0 && Now<end) { a.link.Poll(); Poll(); Thread.Sleep(1); }
                    Check(peers.Count==1 && !a.greeted && KnockName==null);
                }
                if (phase=="knock") Wait(()=>KnockName=="Amy");
                var moved=new IPEndPoint(InviteEndpoint.Address,InviteEndpoint.Port==65535 ? 65534 : InviteEndpoint.Port+1);
                Check(UpdateInvite(request,moved));
                Wait(()=>KnockName=="Amy");
                AnswerKnock(KnockName,true);
                Wait(()=>a.Lobby && a.joining.IPv4.Equals(moved));
                Check(a.port==moved.Port && a.ticket.port==moved.Port);
                a.Dispose();
                Console.WriteLine($"PASS address delivered after move during {phase}");
            }
            foreach (bool pending in new[]{true,false})
            {
                PrepareLobby();
                var local=ConnectLocal(a);
                Poll();
                SetSide(local.Seat,-1);
                var asking=BeginInvite();
                if (!pending) Check(Invite(asking,Open()));
                StartGuests(a);
                Check(asking.IsCancellationRequested && friends==null && !AskingRouter);
                if (pending) Check(!Invite(asking,Open()));
                Check(listening.SafeHandle.IsClosed && !Status.Contains("reconnect") && CopyInvite(false)==null);
                CheckArmies();
                a.Dispose();
            }
            Console.WriteLine("PASS LAN-only Start cancels pending and established invites");
            PrepareLobby();
            Check(Invite(BeginInvite(),Open()));
            var invite=friends.Current;
            a.JoinFriend(invite);
            Wait(()=>KnockName=="Amy");
            b.JoinFriend(invite);
            Wait(()=>peers.Count(p=>p.Knock!=null)==2);
            c.JoinFriend(invite);
            Wait(()=>c.Stage==LanStage.Failed);
            Expect(peers.Count==2 && c.CanRetry && c.Status==Message(Reason.Busy),"reserve LAN places");
            AnswerKnock(KnockName,true);
            Wait(()=>a.Lobby);
            a.SetReady(true);
            Wait(()=>seats[1].Ready);
            SetSide(0,-1);
            Expect(!seats[1].Ready,"host changes sides");
            Wait(()=>a.Revision==Revision);
            a.SetReady(true);
            Wait(()=>StartBlocker==null);
            Start();
            Wait(()=>b.Stage==LanStage.Failed);
            Expect(b.Status==Message(Reason.Started),"waiting guest told battle started");
            Loaded(new Skirmish(this));
            Wait(()=>a.NeedsBuild);
            a.Loaded(new Skirmish(a));
            Wait(()=>Active && a.Active);
            CheckArmies();
            a.Lost("Test interruption");
            a.Dispose();
            Wait(()=>!seats[1].Connected);
            Expect(ReturningFriend is { Name:"Amy", Connected:false },"show who can return");
            Check(FriendInvite.Decode(invite.Code(),out var pasted)==null);
            a.JoinFriend(pasted);
            Wait(()=>a.NeedsBuild || a.Stage==LanStage.Failed);
            Expect(a.NeedsBuild && a.rejoining && a.LocalSeat==1,"paste after leaving failure page");
            Expect(ReturningFriend is { Name:"Amy", Connected:true },"show who is rejoining");
            a.Dispose();
            Wait(()=>!seats[1].Connected);
            var oldSeat=a.ticket;
            var last=request;
            Kick(1);
            Expect(tickets[1]==Guid.Empty && friends==null && last.IsCancellationRequested && !CanInvite && ReturningFriend==null,
                "remove offline seat and cancel final lease");
            PrepareLobby();
            Invite(BeginInvite(),Open());
            a.JoinFriend(friends.Current);
            Wait(()=>KnockName=="Amy");
            b.JoinFriend(friends.Current);
            Wait(()=>peers.Count(p=>p.Knock!=null)==2);
            AnswerKnock(KnockName,false);
            Wait(()=>a.Stage==LanStage.Failed && b.Stage==LanStage.Failed);
            Expect(a.Status==Message(Reason.Declined) && b.Status==Message(Reason.Changed) &&
                Status.Contains("no longer works"),"decline distinguishes waiting guest");

            PrepareLobby();
            Invite(BeginInvite(),Open());
            a.JoinFriend(friends.Current);
            Wait(()=>KnockName=="Amy");
            AnswerKnock(KnockName,true);
            Wait(()=>a.Lobby);
            b.PlayerName="amy";
            b.JoinFriend(friends.Current);
            Wait(()=>b.Stage==LanStage.Failed);
            Expect(b.CanRetry && b.Status==Message(Reason.Duplicate),"duplicate name");
            b.PlayerName="Ben";
            invite=friends.Current;
            b.JoinFriend(invite);
            Wait(()=>KnockName=="Ben");
            NewCode();
            Wait(()=>b.Stage==LanStage.Failed);
            Expect(b.Status==Message(Reason.Changed) && a.Lobby && friends.Current!=invite,"new code keeps seated guest");
            Check(InviteNotice!=AddressNotice && CopyInvite(false)==null && CopyInvite(true)!=null);
            Expect(InviteNotice==AddressNotice,"confirmed copy clears obsolete notice");
            a.SetReady(true);
            Wait(()=>StartBlocker==null);
            Invite(request,null);
            var late=BeginInvite();
            Check(AskingRouter);
            Start();
            Check(AskingRouter && Invite(late,Open()) && !AskingRouter && friends.Current==null);
            Check(CopyInvite(false)==null); Check(FriendInvite.Decode(CopyInvite(true),out var addressOnly)==null &&
                addressOnly.Key==null && addressOnly.Code().Length==15);
            c.JoinFriend(addressOnly);
            Check(c.Stage==LanStage.Failed && c.Status==FriendInvite.NoSeat && KnockName==null);
            Console.WriteLine("PASS late lobby lease restored, address alone gives no seat");
            a.Dispose();
            PrepareLobby();
            Invite(BeginInvite(),Open());
            foreach (var player in new[]{a,b,c})
            {
                player.JoinFriend(friends.Current);
                Wait(()=>KnockName==player.PlayerName);
                AnswerKnock(KnockName,true);
                Wait(()=>player.Lobby);
            }
            Invite(request,null);
            Check(Status==LostInvite && CanInvite && Invite(BeginInvite(),Open()));
            Wait(()=>a.joining.Code()==friends.Current.Code() && b.joining.Code()==friends.Current.Code() &&
                c.joining.Code()==friends.Current.Code());
            Expect(Count()==MaxPlayers,"full lobby recovers its lease");
            using (var extra=new LanSession("test"))
            {
                extra.JoinFriend(friends.Current);
                Wait(()=>{ extra.Poll(); return extra.Stage==LanStage.Failed; });
                Expect(extra.Status==Message(Reason.Full),"full lobby answers immediately");
                extra.ticket=oldSeat;
                Check(extra.HasFriendSeat);
                extra.JoinFriend(friends.Current);
                Wait(()=>{ extra.Poll(); return extra.Stage==LanStage.Failed; });
                Expect(extra.Status==Message(Reason.Full) && !extra.CanRetry,"old ticket at a new full lobby");
            }
            a.Dispose(); b.Dispose(); c.Dispose();
            PrepareLobby();
            Check(Invite(BeginInvite(),Open()));
            a.JoinFriend(friends.Current);
            Wait(()=>KnockName==a.PlayerName);
            AnswerKnock(KnockName,true);
            Wait(()=>a.Lobby);
            b.JoinFriend(friends.Current);
            Wait(()=>KnockName==b.PlayerName);
            using (var local=new LanSession("test") { PlayerName="Sam" })
            {
                var cam=ConnectLocal(c);
                var sam=ConnectLocal(local);
                Wait(()=>Count()==MaxPlayers && a.seats[3].Connected);
                Check(KnockName==b.PlayerName && a.seats[cam.Seat].Name==c.PlayerName && a.seats[sam.Seat].Name==local.PlayerName);
                AnswerKnock(KnockName,false);
                Wait(()=>b.Stage==LanStage.Failed);
                Expect(b.Status==Message(Reason.Declined) && Count()==MaxPlayers && KnockName==null,
                    "LAN names retained and waiting friend declined at capacity");
            }
            a.Dispose(); c.Dispose();
            // Close while a final player message is arriving.
            int missing=0;
            for (int k=0;k<30;k++)
            {
                PrepareLobby();
                Invite(BeginInvite(),Open());
                a.JoinFriend(friends.Current);
                Wait(()=>KnockName!=null);
                AnswerKnock(KnockName,true);
                Wait(()=>a.Lobby);
                for (int j=0;j<16;j++) a.SetReady(j%2==0);
                Thread.Sleep(1);
                Kick(1);
                Wait(()=>a.Stage==LanStage.Failed);
                if (a.Status!=Message(Reason.Removed)) missing++;
            }
            Expect(missing==0,$"goodbye lost {missing}/30");
            if (failures.Count!=0) throw new Exception(string.Join(", ",failures));
        }

        internal void CheckInvite()
        {
            var address=IPAddress.Parse("192.168.3.9");
            var mask=IPAddress.Parse("255.255.255.0");
            Check(InviteGateway.OnNetwork(address,IPAddress.Parse("192.168.3.1"),mask) &&
                !InviteGateway.OnNetwork(address,IPAddress.Parse("192.168.4.1"),mask) &&
                !InviteGateway.OnNetwork(address,IPAddress.Parse("93.184.216.34"),mask));
            PrepareLobby();
            var previous=BeginInvite();
            PrepareLobby();
            using var stale=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            Invite(previous,new FriendListener(stale,new IPEndPoint(IPAddress.Parse("93.184.216.34"),49360)));
            Check(friends==null && stale.SafeHandle.IsClosed);
            using var serverSocket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            serverSocket.Bind(new IPEndPoint(IPAddress.Loopback,0));
            serverSocket.Listen(4);
            Invite(BeginInvite(),new FriendListener(serverSocket,new IPEndPoint(IPAddress.Parse("93.184.216.34"),((IPEndPoint)serverSocket.LocalEndPoint).Port)));
            Check(CopyInvite(false)==null && Status==AddressNotice);
            string original=CopyInvite(true);
            Check(FriendInvite.Decode(original,out var invite)==null);
            using var other=new LanSession("test") { PlayerName="Ben" };
            using var guest=new LanSession("test") { PlayerName="Alex" };
            using var silent=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            silent.Connect(serverSocket.LocalEndPoint);
            Poll();
            Check(peers.Count==0);
            guest.JoinFriend(invite);
            void Until(Func<bool> ok,double seconds=5)
            {
                double until=Now+seconds;
                while (!ok() && Now<until)
                {
                    Poll();
                    foreach (var player in new[]{guest,other})
                    {
                        player.Poll();
                        if (player.game!=null) player.Advance(Skirmish.Step);
                    }
                    Thread.Sleep(2);
                }
                if (!ok()) throw new Exception($"Invite failed {Stage} {guest.Stage} {guest.Status}");
            }
            Until(()=>KnockName!=null && guest.Status=="Waiting for the host to let you in");
            Check(KnockName=="Alex" && Count()==1 && guest.LocalSeat<0 && tickets[1]==Guid.Empty);
            double wait=Now+LiveTimeout+1;
            Until(()=>Now>=wait,LiveTimeout+3);
            Check(Count()==1 && KnockName=="Alex" && guest.HostAddress=="");
            AnswerKnock(KnockName,true);
            Until(()=>guest.Lobby);
            Check(Count()==2 && seats[1].Name=="Alex" && tickets[1]!=Guid.Empty);
            string lobbyName=PlayerName;
            PlayerName="Renamed in lobby";
            Check(PlayerName==lobbyName && guest.seats[0].Name==lobbyName);
            other.JoinFriend(invite);
            Until(()=>KnockName=="Ben");
            AnswerKnock(KnockName,true);
            Until(()=>other.Lobby && guest.Revision==Revision);
            other.SetReady(true);
            Until(()=>seats[2].Ready);
            guest.RequestSide(-1);
            Until(()=>guest.LocalSide==-1 && other.Revision==Revision);
            Check(Versus && !seats[2].Ready && !seats[1].Ready);
            guest.RequestSide(1);
            Until(()=>guest.LocalSide==1 && other.Revision==Revision);
            // Even with both sides occupied, changing sides resets every Ready.
            SetSide(2,-1);
            Until(()=>other.Revision==Revision && guest.Revision==Revision);
            other.SetReady(true);
            Until(()=>seats[2].Ready);
            guest.RequestSide(-1);
            Until(()=>guest.LocalSide==-1 && other.Revision==Revision);
            Check(!seats[2].Ready && !seats[1].Ready);
            other.SetReady(true);
            guest.SetReady(true);
            Until(()=>StartBlocker==null);
            NewCode();
            Check(InviteNotice!=AddressNotice);
            Start();
            Loaded(new Skirmish(this));
            Until(()=>guest.NeedsBuild && other.NeedsBuild);
            guest.Loaded(new Skirmish(guest));
            other.Loaded(new Skirmish(other));
            Until(()=>Active && guest.Active && other.Active);
            Check(friends.Current==null);
            Check(InviteNotice==AddressNotice);
            string originalName=PlayerName;
            PlayerName="Changed in battle";
            var ben=tickets[2];
            Kick(1);
            Until(()=>guest.Stage==LanStage.Failed);
            Until(()=>!other.seats[1].Connected);
            Check(other.Active && other.seats[0].Name==originalName);
            CheckArmies();
            Console.WriteLine("PASS rename in battle keeps the connected guest");
            Check(guest.Status==Message(Reason.Removed) && tickets[1]==Guid.Empty && tickets[2]==ben);
            other.link.Dispose();
            other.Lost("Test interruption");
            Until(()=>!seats[2].Connected);
            Check(InviteNotice==AddressNotice && ReturningFriend?.Name==other.PlayerName);
            Console.WriteLine("PASS Start clears old code notice for offline guest");
            other.Retry();
            Until(()=>other.NeedsBuild);
            Check(KnockName==null && other.LocalSeat==2 && other.rejoining);
            other.Loaded(new Skirmish(other));
            Until(()=>other.Active && seats[2].Ready && game.LanFingerprint()==other.game.LanFingerprint());
            // Hold back the guest for nearly the entire 4x grace interval.
            double began=Now;
            for (int tick=1;tick<=14*4*Hz;tick++)
            {
                game.Tick();
                Publish();
                Poll();
                while (Now-began<tick/(4.0*Hz)) Thread.Sleep(1);
            }
            Until(()=>other.game?.Ticks==game.Ticks);
            Check(other.game.LanFingerprint()==game.LanFingerprint());
            Console.WriteLine("PASS 16 s waiting, two friends, kick, ticket reconnect and 14 s at 4x with matching hashes");
            other.Dispose();
            PrepareLobby();
            using var second=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            second.Bind(new IPEndPoint(IPAddress.Loopback,0));
            second.Listen(4);
            Invite(BeginInvite(),new FriendListener(second,new IPEndPoint(invite.IPv4.Address,((IPEndPoint)second.LocalEndPoint).Port)));
            Check(CopyInvite(false)==null);
            original=CopyInvite(true);
            Check(FriendInvite.Decode(original,out invite)==null);
            guest.JoinFriend(invite);
            Until(()=>KnockName=="Alex");
            AnswerKnock(KnockName,true);
            Until(()=>guest.Lobby);
            Kick(1);
            Until(()=>guest.Stage==LanStage.Failed);
            Check(CopyInvite(true)==null && Status==AddressNotice);
            string rotated=CopyInvite(true);
            Check(Count()==1 && rotated!=null && rotated!=original && tickets[1]==Guid.Empty && guest.Status==Message(Reason.Removed));
            Check(FriendInvite.Decode(rotated,out invite)==null);
            guest.JoinFriend(invite);
            Until(()=>KnockName=="Alex");
            AnswerKnock(KnockName,false);
            Until(()=>guest.Stage==LanStage.Failed);
            Check(CopyInvite(false)==null && FriendInvite.Decode(CopyInvite(true),out invite)==null);
            Check(invite.Code()!=rotated);
            guest.JoinFriend(invite);
            Until(()=>guest.Stage==LanStage.Failed);
            Check(KnockName==null && Count()==1);
        }

        internal void CheckStreamPacing()
        {
            using var listener=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            listener.Bind(new IPEndPoint(IPAddress.Loopback,0));
            listener.Listen(1);
            var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp) { NoDelay=true };
            socket.Connect(listener.LocalEndPoint);
            var key=Guid.NewGuid().ToByteArray();
            using var send=LanLink.Encrypted(socket,()=>new FriendTls(key),false);
            using var receive=LanLink.Encrypted(listener.Accept(),()=>new FriendTls(new[]{key}),true);
            double start=Now;
            while (!send.Connected || !receive.Connected)
            {
                send.Poll(); receive.Poll(); Thread.Sleep(1);
                Check(Now-start<8);
            }
            void Flow(int seconds,int rate,int bytes,bool pause)
            {
                var packet=new byte[bytes];
                int sent=0,read=0,total=seconds*rate;
                double began=Now;
                while (read<total)
                {
                    double time=Now-began;
                    send.Poll();
                    if (sent<total && time*rate>=sent)
                    {
                        BinaryPrimitives.WriteInt32BigEndian(packet,sent++);
                        Check(send.Send(packet));
                    }
                    if (!pause || time>=seconds)
                    {
                        receive.Poll();
                        while (receive.Receive(out var data))
                            Check(data.Length==bytes && BinaryPrimitives.ReadInt32BigEndian(data)==read++);
                    }
                    if (!send.Connected || !receive.Connected || time>=seconds+3)
                        throw new Exception($"At {rate}/s, {time:F2} s: sent {sent}, read {read}. {send.Error} {receive.Error}");
                    Thread.Sleep(1);
                }
            }
            Flow(LiveTimeout,4*Hz,16,true);
            Flow(12,60,8300,false);
            Console.WriteLine("PASS 15 s unread at 80 frames/s and 12 s at 60 x 8300 bytes/s in order");
        }
#endif

        internal void CheckPairSettings()
        {
            PrepareLobby();
            void Reject(byte flags)
            {
                Begin(Packet.Setup);
                Settings(output,Map,Rules);
                var bytes=Payload.ToArray();
                bytes[^5]=flags; // Seat mask before the four factions.
                var r=input.Read(bytes);
                r.Byte();
                try { Settings(r); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException("Invalid pairing or seat mask accepted");
            }
            Reject(PairFlag|2);
            Arrange(3);
            Reject(PairFlag|6);
            Arrange(3,PairPreset);
            Check(Rules.Pairs && Rules.TeamCount==4 && Rules.AiMask==14);
            Reject(PairFlag|15);
            Reject(PairFlag|16);
            Arrange(4);
            Check(Rules.Pairs);
            Arrange(4,-1);
            Check(!Rules.Pairs && Preset==-1 && Rules.AiMask==14);
        }

        internal void CheckTransitions()
        {
            BattleMath.FloatMode=null;
            Host(District.RedSalt,new MatchRules(BattleMode.Conquest));
            Check(Stage==LanStage.Failed && !Hosting && link==null);
            Dispose();
            Join("127.0.0.1");
            Check(Stage==LanStage.Failed && !Guest && !CanRetry && link==null);
            BattleMath.FloatMode="float32";
            Dispose();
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
            void Deliver() => Take(peer,Payload.ToArray());
            void Hello(Guid token)
            {
                peers.Add(peer);
                SameBuild(Begin(Packet.Hello));
                output.Text("Guest");
                output.Token(token);
                Deliver();
            }
            void Edit(Packet type,int revision,sbyte value,bool reject=false,bool extra=false)
            {
                Begin(type,revision).Byte((byte)value);
                if (extra) output.Byte();
                try { Deliver(); }
                catch (InvalidDataException) when (reject) { return; }
                if (reject) throw new InvalidOperationException($"Accepted {type} in {Stage} at revision {revision}");
            }

            // Reject a crew-based build before allocating it a seat, even at the same version.
            peers.Add(peer);
            Begin(Packet.Hello).Hash(0x534C002Bu);
            output.Text(Version);
            output.Text("Guest");
            output.Token();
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
            Begin(Packet.Loaded).Hash(match.LanFingerprint());
            Deliver();
            Edit(Packet.Ready,start,1,reject:true);
            peer=teammate;
            Begin(Packet.Loaded).Hash(match.LanFingerprint());
            Deliver();
            peer=first;
            Loaded(match);
            Check(Active && match.AiMask==0);
            Edit(Packet.Side,start,1,reject:true);

            // A forged clock frame cannot substitute for a proposal.
            Begin(Packet.Clock).Bit(true);
            output.Float(4f);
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
            Begin(Packet.Propose,clockRevision).Float(0);
            var simultaneous=Payload.ToArray();
            TogglePause();
            Take(peer,simultaneous);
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
            Begin(Packet.Loaded).Hash(firstHash);
            Deliver();
            peer.Cursor=history.Count;
            peer.Boundary=match.Ticks;
            peer.Checksum=match.LanFingerprint();
            Begin(Packet.Caught,peer.Boundary).Int(peer.Cursor);
            output.Hash(peer.Checksum.Value);
            peer.Link.Dispose();
            Deliver();
            Check(!seats[1].Connected && !seats[1].Ready && tickets[1]==token &&
                match.IsAI(-1) && history.Count==entries);
            peer=new Peer(new LanLink());
            Hello(token);
            Check(peer.Rejoining && peer.Seat==1);
        }

        // Friends on one side stop the clock without asking. Going on and another speed are still asked.
        internal void CheckFriendsPause()
        {
            using var guest=new LanSession("test") { PlayerName="Amy" };
            var read=new List<string>(); var own=new List<string>();
            Feedback+=read.Add;
            guest.Feedback+=own.Add;
            PrepareLobby();
            ConnectLocal(guest);
            Poll();
            StartGuests(guest);
            void Deliver() { guest.Poll(); guest.Advance(0); }
            Check(OneSide && guest.OneSide);
            guest.TogglePause();
            Poll();
            Deliver();
            Check(Paused && guest.Paused && VoteId==0 && guest.VoteId==0 && read.Contains("Amy paused") && !own.Contains("Amy paused"));
            guest.TogglePause();
            Poll();
            Deliver();
            Check(Paused && guest.Paused && VoteId!=0 && VotingOnPause);
            TogglePause();
            Deliver();
            Check(!Paused && !guest.Paused && VoteId==0);
            // Both press together: the second press must not set the battle going again.
            guest.TogglePause();
            TogglePause();
            Poll();
            Deliver();
            Check(Paused && guest.Paused && VoteId==0);
            TogglePause();
            Deliver();
            guest.ChangeSpeed(2);
            Poll();
            Deliver();
            read.Clear();
            guest.TogglePause();
            Poll();
            Deliver();
            Check(Paused && guest.Paused && VoteId!=0 && !VotingOnPause && read.Contains("Amy paused") && !own.Contains("Amy paused"));
        }

        internal void CheckFriendsPoint()
        {
            using var guest=new LanSession("test") { PlayerName="Amy" };
            var mine=new List<(int,float)>(); var theirs=new List<(int,float)>();
            var myOrders=new List<(int,int)>(); var theirOrders=new List<(int,int)>();
            Pointed+=(seat,at)=>mine.Add((seat,at.x));
            guest.Pointed+=(seat,at)=>theirs.Add((seat,at.x));
            Ordered+=(seat,order)=>myOrders.Add((seat,order.Value));
            guest.Ordered+=(seat,order)=>theirOrders.Add((seat,order.Value));
            PrepareLobby();
            ConnectLocal(guest);
            Poll();
            StartGuests(guest);
            void Deliver() { Poll(); guest.Poll(); guest.Advance(0); }
            Deliver();
            uint hash=game.LanFingerprint();
            int past=history.Count;
            Check(CanPoint && guest.CanPoint);
            PointAt(new(1,2));
            Deliver();
            guest.PointAt(new(3,4));
            Deliver();
            var both=new[]{(0,1f),(1,3f)};
            Check(mine.SequenceEqual(both) && theirs.SequenceEqual(both));
            Check(history.Count==past && game.LanFingerprint()==hash);
            Submit(new BattleOrder { Side=1, Value=5 });
            Deliver();
            guest.Submit(new BattleOrder { Side=1, Value=6 });
            Deliver();
            Check(myOrders.SequenceEqual(new[]{(1,6)}) && theirOrders.SequenceEqual(new[]{(0,5)}));
        }

        // The other side is shown neither a place nor an order.
        internal void CheckNothingForTheEnemy()
        {
            using var guest=new LanSession("test");
            int seen=0;
            guest.Pointed+=(_,_)=>++seen;
            guest.Ordered+=(_,_)=>++seen;
            Ordered+=(_,_)=>++seen;
            StartLocal(guest);
            void Deliver() { Poll(); guest.Poll(); guest.Advance(0); }
            Deliver();
            Check(!CanPoint && !guest.CanPoint);
            Relay(0,new(1,2));
            Submit(new BattleOrder { Side=1, Value=5 });
            Deliver();
            guest.Submit(new BattleOrder { Side=-1, Value=6 });
            Deliver();
            Check(seen==0);
        }

        internal void CheckSubmissions()
        {
            using var host=new LanSession("test");
            for (int i=0;i<OrdersPerSecond;i++) Check(host.AllowOrder(1,0));
            Check(!host.AllowOrder(1,.999) && host.AllowOrder(2,.999) && host.AllowOrder(1,1));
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

            void Deliver(byte[] packet=null) => Take(server,packet??host.Payload.ToArray());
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
                host.Begin(Packet.Play,host.game.Ticks).Hash(host.game.LanFingerprint());
                host.Clock(host.output);
                Deliver();
                Advance(0);
            }
            // Only the successful socket write is skipped. Feed each Ask to the
            // real host later so several submissions can be in flight at once.
            OrderBatch Send()
            {
                var sent=SentAsk();
                Check(sent.Pending);
                sent.Reply.Resolved+=ReportAnswer;
                return sent.Reply;
            }
            void Respond(int value,bool wrongSide=false)
            {
                BattleOrder.Pass(Begin(Packet.Ask),game,new BattleOrder { Side=wrongSide ? -LocalSide : LocalSide, Value=value });
                host.Take(guest,Payload.ToArray());
                Deliver();
            }

            Connect();
            var first=Send();
            var second=Send();
            var failed=Submit(default); // Disconnected test link.
            Check(!failed.Pending && failed.Error!=null && failed.Reply==null && first.Pending && second.Pending);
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
            Check(!host.Submit(new BattleOrder { Value=1 }).Pending && host.awaitingReply.Count==0 && host.awaitingTick.Count==0);
            Deliver();
            Advance(0);
            Check(notices.Single()=="Peer left" && first.Pending && second.Pending);
            Respond(2);
            host.game.Tick();
            host.Publish();
            Deliver();
            int accepted=host.history.Count;
            Respond(int.MaxValue);
            Check(host.history.Count==accepted);
            Advance(0);
            Check(!first.Pending && first.Accepted==1 && second.Pending);
            Advance(Skirmish.Step);
            Check(!second.Pending && second.Accepted==0 && notices.SequenceEqual(new[]{"Peer left","Order confirmed","Order expired"}));

            var queued=Send();
            var refused=Send();
            Respond(3);
            Respond(4,wrongSide:true);
            Check(queued.Pending && !refused.Pending && refused.Accepted==0 && notices.Last()=="Order refused · wrong side");
            Advance(0);
            Check(!queued.Pending && queued.Accepted==1 && !refused.Pending && refused.Accepted==0 && notices.Count==5);

            var results=new List<Receipt>();
            var moves=SentAsk().Reply;
            SentAsk(moves);
            SentAsk(moves);
            moves.Resolved=results.Add;
            Respond(3);
            Respond(4,wrongSide:true);
            Respond(int.MaxValue);
            Check(results.Count==0 && moves.Pending);
            Advance(0);
            Check(results.Count==1 && moves.Accepted==1 && !moves.Pending &&
                results[0].Error=="Order refused · wrong side" && notices.Count==5);

            moves=SentAsk().Reply;
            moves.Resolved=results.Add;
            Respond(4);
            Advance(0);
            Check(results.Count==2 && results[1].Ok && moves.Accepted==1 && !moves.Pending && notices.Count==5);

            var missions=SentAsk().Reply;
            missions.Resolved=results.Add;
            Respond(int.MaxValue);
            Check(missions.Pending && results.Count==2);
            Advance(0);
            Check(results.Count==3 && !missions.Pending && missions.Accepted==0 && results[2].Error=="Order expired");

            moves=SentAsk().Reply;
            SentAsk(moves);
            moves.Resolved=results.Add;
            Respond(5);
            host.Begin(Packet.Disconnect).Byte((byte)Reason.Timeout);
            Deliver();
            Check(Stage==LanStage.Failed && !moves.Pending && moves.Resolved==null && results.Count==3 &&
                awaitingReply.Count==0 && awaitingTick.Count==0 && queued.Accepted==1);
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
            Check(Active && notices.Count==5 && results.Count==3 && awaitingReply.Count==0 && awaitingTick.Count==0);
            var fresh=Send();
            Advance(0);
            Check(fresh.Pending && !moves.Pending && results.Count==3);
            var abandoned=Send();
            Respond(6);
            Feedback+=_=>Dispose();
            Advance(0);
            Check(Stage==LanStage.Idle && notices.Count==6 && fresh.Accepted==1 && !fresh.Pending &&
                !abandoned.Pending && abandoned.Resolved==null && abandoned.Accepted==0);

            Connect(replay:true);
            Check(Active && fresh.Accepted==1 && !fresh.Pending && !abandoned.Pending && abandoned.Resolved==null && abandoned.Accepted==0);
            var late=Send();
            game.WinAt=host.game.WinAt=game.Ticks+1;
            host.game.Tick();
            host.Publish();
            Deliver();
            Advance(Skirmish.Step);
            Check(Active && game.Winner!=0 && !late.Pending && late.Accepted==0 && awaitingReply.Count==0 && awaitingTick.Count==0);
            Check(Submit(default).Error=="Battle over");
            host.historyLeft=1;
            host.SendFrame(true);
            Check(host.historyLeft<0 && host.history.Count==0 && host.Active);
            host.SendFrame(true);
            Check(host.history.Count==0);
            Dispose();
            Check(!CanRejoin(local));
        }

#if !UNITY_WEBGL
        // Exercise LanLink's real framing, backpressure and Poll without a network listener.
        Peer ConnectLocal(LanSession guest,int buffer=4096)
        {
            LanLink Stream(Socket socket,bool fromGuest)
            {
                // Ready also sets TCP-only options, which Unix sockets reject.
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                socket.Blocking=false;
                socket.SendBufferSize=buffer;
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
            guest.polled=DateTime.UtcNow;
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

        Peer StartLocal(LanSession guest,int buffer=4096)
        {
            PrepareLobby();
            var peer=ConnectLocal(guest,buffer);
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

        internal void CheckShortStall()
        {
            using var guest=new LanSession("test");
            StartLocal(guest);
            for(int i=0;i<Hz+4;i++)
            {
                game.Tick();
                Publish();
                if(i<4) continue;
                guest.Poll();
                guest.Advance(Skirmish.Step);
                Poll();
            }
            Check(guest.game.Ticks==game.Ticks && guest.game.LanFingerprint()==game.LanFingerprint());
        }

        internal void CheckMovingRejoin(bool pairs)
        {
            using var guest=new LanSession("test");
            using var other=new LanSession("test");
            PrepareLobby();
            if (pairs) Arrange(2,PairPreset);
            ConnectLocal(guest);
            Poll();
            ConnectLocal(other);
            Poll();
            if (pairs) Check(seats[1].Side==-1 && seats[2].Side==2 && Rules.IsAI(-2));
            else Arrange(4);
            SetSide(2,2);
            SetSide(0,-1);
            SetSide(1,-2);
            StartGuests(guest,other);
            Check(Rules.Pairs==pairs && guest.Rules.Equals(Rules) && other.Rules.Equals(Rules));
            Check(LocalSide==-1 && guest.LocalSide==-2 && other.LocalSide==2 && Rules.IsAI(1) &&
                game.AiMask==Rules.AiMask && !game.IsAI(-2) && !game.IsAI(2) && HandoverTick<0);
            var left=guest.Submit(new BattleOrder { Value=21 });
            var right=other.Submit(new BattleOrder { Value=22 });
            Check(left.Pending && right.Pending);
            Poll();
            foreach (var (player,order) in new[]{(guest,left),(other,right)})
            {
                player.Poll();
                player.Advance(0);
                Check(!order.Pending && order.Reply.Accepted==1 && player.game.LanFingerprint()==game.LanFingerprint());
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
            Check(guest.Rules.Pairs==pairs && guest.game.Rules.Equals(Rules));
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
            guest.Begin(Packet.Propose,guest.clockRevision).Float(4);
            Check(guest.link.Send(guest.Payload));
            ReceiveVictory(guest,peer);
            Check(guest.Confirmed==game.Ticks &&
                guest.game.LanFingerprint()==final && game.LanFingerprint()==final && history.Count==entries);
            Check(!Paused && Speed==1 && !peer.Rejoining && seats[peer.Seat].Ready &&
                guest.awaitingReply.Count==0 && guest.awaitingTick.Count==0 && tickets[peer.Seat]==token && game.IsAI(-1));
            Console.WriteLine($"PASS victory with {(loaded?"Sync":"Loaded")} in flight, replayed {entries} entries through tick {guest.Confirmed}, matching hash {final:X8}, AI and ticket retained");
        }

        internal void CheckBufferedVictory()
        {
            using var guest=new LanSession("test");
            var peer=StartLocal(guest);
            var late=guest.Submit(new BattleOrder { Value=1 }).Reply;
            Check(late.Pending);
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
                guest.game.LanFingerprint()==final && !late.Pending && late.Accepted==0 && guest.awaitingReply.Count==0 && guest.awaitingTick.Count==0);
            TogglePause();
            ChangeSpeed(4);
            Check(Submit(default).Error=="Battle over" && !Paused && Speed==1 && game.LanFingerprint()==final);
        }

        // A guest reads why it lost its seat, even with far more waiting than one Poll takes in.
        internal void CheckLostSeat()
        {
            void Lose(string expected,Action<LanSession> before,Action<LanSession,Peer> end)
            {
                using var guest=new LanSession("test");
                var peer=StartLocal(guest,1<<18); // As much as a real connection keeps for a guest that isn't reading.
                before(guest);
                end(guest,peer);
                for (int i=0;i<100 && guest.Stage!=LanStage.Failed;i++) { guest.Poll(); guest.Advance(Skirmish.Step); }
                Check(guest.Stage==LanStage.Failed && guest.CanRetry && guest.CanRejoin(guest.Address));
                if (guest.Status!=expected) throw new InvalidOperationException($"Told \"{guest.Status}\" instead of \"{expected}\"");
                Dispose();
            }
            void StandStill(LanSession guest) => guest.polled=guest.polled.AddSeconds(-20);
            void TimeOut(LanSession guest,Peer peer)
            {
                Poll();
                for (int i=0;i<5*Hz;i++) { game.Tick(); Publish(); }
                peer.Received=Now-LiveTimeout-1;
                Poll();
                Check(!peer.Link.Connected && !seats[peer.Seat].Connected);
            }
            // The host answers twice after the pause, so this seat was still held when it left.
            void Leave(LanSession guest,Peer peer)
            {
                for (int i=0;i<3;i++) { guest.Poll(); Poll(); peer.PingAt=0; Poll(); }
                guest.Poll();
                Dispose();
            }
            Lose(Message(Reason.Timeout),_=>{ },TimeOut);
            Lose(StoodStill,StandStill,TimeOut);
            Lose(StoodStill,StandStill,(_,_)=>Dispose());
            Lose("The host left the battle",_=>{ },Leave);
            Lose("The host left the battle",StandStill,Leave);
            // Building the field may take longer than a stand-still.
            Lose("The host left the battle",guest=>{ guest.Set(LanStage.Loading,""); StandStill(guest); },(_,_)=>Dispose());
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

        internal void ReportAnswer(Receipt answer) => Feedback?.Invoke(answer.Error ?? "Order confirmed");
        internal long Traffic => link.BytesSent+link.BytesReceived;
        internal void Inject(int side,int value,bool trailing=false)
        {
            BattleOrder.Pass(Begin(Packet.Ask),game,new BattleOrder { Side=side, Value=value });
            if (trailing) output.Byte();
            if (!link.Send(Payload)) throw new IOException("Injection failed");
            SentAsk().Reply.Resolved=ReportAnswer;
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
            Require(Host.Versus && !Host.Rules.Pairs && Host.Rules.AiMask==0,"four independent players");
            Ready();
            Host.Arrange(4,LanSession.PairPreset);
            Expect(4,1,-1,2,-2);
            Require(players.All(p=>p.Rules.Pairs && p.Preset==LanSession.PairPreset),"pairing did not reach all four players");
            Ready();
            Host.Arrange(4,2);
            Expect(4,1,-1,2,-2);
            Require(players.All(p=>!p.Rules.Pairs && p.Preset!=LanSession.PairPreset),"free-for-all retained alliances");
            Host.Arrange(4,LanSession.PairPreset);
            Expect(4,1,-1,2,-2);
            Ready();
            var original=Host.Rules.FactionFor(-2);
            var target=Host.Rules.FactionFor(2);
            Host.SetFaction(-2,Faction.Union);
            Expect(4,1,-1,2,-2);
            Require(Host.Rules.FactionFor(-2)!=original,"fourth faction did not change");
            Host.SetFaction(-2,target);
            Expect(4,1,-1,2,-2);
            Require(players.All(p=>p.Rules.FactionFor(2)==target && p.Rules.FactionFor(-2)==target),
                "two teams sharing a faction");

            Ready();
            players[3].RequestSide(2);
            Expect(4,1,-1,2,2);
            Require(Host.Rules.Pairs && Host.Rules.IsAI(-2) && !Host.Rules.IsAI(2),"vacated fourth army lost its ally");
            Host.Arrange(3);
            Expect(3,1,-1,2,2);
            Require(!Host.Rules.Pairs && !Host.Rules.HasSide(-2) && Host.Rules.AiMask==0,"removed fourth team");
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
            Require(offer.Compatible && !offer.Battle && offer.Open==3 && offer.Name==Host.Seats[0].Name &&
                offer.Map==District.RedSalt && offer.Mode==BattleMode.Holdout,"advertisement");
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
            Host.Arrange(2,2);
            Join(1);
            var settingsOpen=Host.Rules;
            Join(2);
            Join(3);
            var seats=Host.Seats.Select(s=>s.Side).ToArray();
            Ready();
            players[1].SetReady(true);
            Host.ApplySettings(District.Foundry,settingsOpen.With(supplies:300,townTarget:Town.Long));
            Until(()=>players.All(p=>p.Revision==Host.Revision && p.Map==District.Foundry),"late joins during settings");
            Require(players.All(p=>p.Rules.TeamCount==4 && p.Rules.Supplies==300 && p.Rules.AiMask==0 &&
                p.Rules.TownPreset==Town.Long && p.Rules.TownTarget==Town.GoalFor(Town.Long,p.Rules.Parties) &&
                p.Rules.Mode==BattleMode.TownControl && p.Seats.Select(s=>s.Side).SequenceEqual(seats) &&
                p.Seats.Skip(1).All(s=>!s.Ready)),"settings replaced current armies or kept stale readiness");
            Host.Arrange(2,0);
            Until(()=>players.All(p=>p.Revision==Host.Revision),"co-op before kick");
            Require(players.All(p=>p.Rules.TownTarget==Town.Long),"co-op lost the selected point goal");
            browser.Browse(port);
            Until(()=>Index()>=0 && browser.Offer(Index()).Open==0,"full listing",Browse);
            Require(browser.Offer(Index()).Map==Host.Map && browser.Offer(Index()).Mode==Host.Rules.Mode,"updated listing");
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
            Host.ApplySettings(District.RedSalt,new MatchRules(BattleMode.TownControl,10,200,Difficulty.Regular,Town.Short,alderFaction:Faction.Frontier));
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
            Require(browser.Offer(Index()).Map==Host.Map && browser.Offer(Index()).Mode==Host.Rules.Mode,"battle settings");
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
            players[3].Submit(new BattleOrder { Value=3 }).Reply.Resolved=players[3].ReportAnswer;
            players[1].Submit(new BattleOrder { Value=4 }).Reply.Resolved=players[1].ReportAnswer;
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

        // Nobody else may lose the battle over an order that only its sender could take.
        static void Unreadable()
        {
            uint before=Game.LanFingerprint();
            foreach (int i in new[]{0,1})
            {
                var answer=players[i].Submit(new BattleOrder { Value=BattleOrder.Unreadable });
                for (int k=0;k<20;k++) { Pump(); Thread.Sleep(1); }
                Require(answer.Error==BattleOrder.Failed && players.All(p=>p.Active) && Game.LanFingerprint()==before,"unreadable order of player "+i);
            }
            Continue(20);
            Console.WriteLine("PASS an order the others cannot read is refused by its own computer, host or guest");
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

        // One computer stops for 20 seconds, as with a closed lid. The others play on.
        static void StandStill(int still)
        {
            var clock=Stopwatch.StartNew();
            int start=Game.Ticks;
            while (clock.Elapsed.TotalSeconds<20)
            {
                for (int i=0;i<4;i++) if (i!=still) Update(i);
                if (still!=0 && Game.Ticks-start<clock.Elapsed.TotalSeconds/Skirmish.Step) { Game.Tick(); Host.Publish(); }
                Thread.Sleep(1);
            }
            if (still!=0)
            {
                Require(!Host.Seats[still].Connected,"the host kept a stopped seat");
                Until(()=>players[still].Stage==LanStage.Failed,"stopped guest");
                Require(players[still].Status==LanSession.StoodStill,"a stopped computer read: "+players[still].Status);
                Continue(30);
                Rejoin(still);
            }
            else
            {
                Require(players.Skip(1).All(p=>p.Stage==LanStage.Failed && p.Status=="Connection timed out" && p.CanRetry),"stopped host");
                players[1].Retry(); // The way back stays open while the host still stands.
                for (int i=0;i<200;i++) { Update(1); Thread.Sleep(1); }
                Require(players[1].Stage==LanStage.Connecting,"return before the host wakes");
                players[1].Dispose();
                Until(()=>Host.Seats.Skip(1).All(s=>!s.Connected),"host wakes");
                Continue(30);
                for (int i=1;i<4;i++) Rejoin(i);
            }
            Require(players.All(p=>p.Active) && Game.AiMask==0,"everybody back");
            Console.WriteLine($"PASS {(still==0?"the host":"a guest")} stands still for 20 s, the others read why, and every seat returns");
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
#if HOLDFAST_ROUTER_SIMULATION
            if (args.Length>0 && (args[0]=="--invite" || args[0]=="--returns"))
            {
                using var host=new LanSession("test");
                host.CheckReturns();
                if (args[0]=="--returns") return;
                host.CheckInviteChanges();
                host.CheckInvite();
                host.CheckStreamPacing();
                Console.WriteLine("PASS loopback TLS, name, approval before seat, kick, key rotation and goodbye");
                var start=new ProcessStartInfo("python3") {
                    UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardInput=true
                };
                start.ArgumentList.Add(args.Length>1 ? args[1] : "Tools/invite_router.py");
                using var simulator=Process.Start(start);
                int count=0;
                while (simulator.StandardOutput.ReadLine() is string test)
                {
                    if (test is "pmpPage" or "pmpWin")
                    {
                        host.Host(District.RedSalt,new MatchRules(BattleMode.Conquest));
                        Require(host.CanInvite && !host.AskingRouter && !host.InviteOpen,"LAN alone stays local");
                        var worker=host.OpenInvite();
                        Require(host.AskingRouter && !host.InviteOpen,"wait for the router");
                        var timer=Stopwatch.StartNew();
                        while (host.AskingRouter && timer.ElapsedMilliseconds<8000) { host.Poll(); Thread.Sleep(1); }
                        Require(host.InviteOpen && host.InvitePort>0 && host.CopyInvite(true)==null &&
                            host.ConfirmCopy && FriendInvite.Decode(host.CopyInvite(true),out var code)==null &&
                            code.IPv4.Port==(test=="pmpWin" ? host.InvitePort : 53219),"publish only after confirmation");
                        if (test=="pmpWin")
                        {
                            host.CheckInviteVictory();
                            Require(worker.Wait(5000),"win did not release the mapping");
                            host.Dispose();
                        }
                        else
                        {
                            host.Quit();
                            Require(worker.IsCompleted && !host.InviteOpen,"quit returned before router cleanup");
                            Console.WriteLine("PASS worker finished before quit");
                        }
                        simulator.StandardInput.WriteLine("done");
                        count++;
                        continue;
                    }
                    var local=new IPEndPoint(IPAddress.Loopback,49360);
                    using var gateway=new InviteGateway(local,IPAddress.Loopback,test=="pcpRestore" ? 53219 : 0);
                    using var stop=new CancellationTokenSource();
                    bool expect=test is "pcp" or "pmp" or "igd" or "pcpRefuse" or "pcpLong" or "pcpRestore" or "pcpMoved" or "igdRenamed" ||
                        test.EndsWith("Renew") || test.EndsWith("Delete");
                    IPEndPoint endpoint=null;
                    bool ok=gateway.Maintain(stop.Token,ep=>{
                        if (test=="pcpMoved")
                        {
                            Require(InviteGateway.CheckAfter(3600)<=30,"long lease check interval");
                            if (endpoint==null) { gateway.Refresh(); stop.CancelAfter(4000); }
                            else { Require(ep.Address.ToString()=="93.184.216.35","address refresh"); stop.Cancel(); }
                        }
                        else stop.CancelAfter(test.EndsWith("Renew") ? 4700 : 1500);
                        endpoint=ep;
                    });
                    if (ok!=expect || (endpoint!=null)!=expect || gateway.Endpoint!=null ||
                        expect && endpoint.Port!=(test=="pcpMoved" ? 53220 : test.StartsWith("igd") ? 49360 : 53219)) throw new Exception($"{test}: opened={ok}, published={endpoint?.Port}, cleared={gateway.Endpoint==null}");
                    simulator.StandardInput.WriteLine("done");
                    count++;
                }
                simulator.WaitForExit();
                Require(simulator.ExitCode==0 && count>0,"router simulator");
                Console.WriteLine($"PASS {count} simulated gateway cases");
                return;
            }
            if (!args.Contains("--offline")) throw new ArgumentException("Use --invite or --offline in the simulator");
#endif

            using (var session=new LanSession("test")) session.CheckTransitions();
            Console.WriteLine("PASS lobby edits across start and failed rejoin with ticket recovery");
            using (var session=new LanSession("test")) session.CheckSubmissions();
            using (var session=new LanSession("test")) session.CheckFriendsPause();
            Console.WriteLine("PASS friends on one side pause at once, resume and speed are still asked");
            using (var session=new LanSession("test")) session.CheckFriendsPoint();
            using (var session=new LanSession("test")) session.CheckNothingForTheEnemy();
            Console.WriteLine("PASS a friend's place and order reach the same side, not the enemy or the battle");
            Console.WriteLine("PASS local order matching, application errors, early refusal, disconnect, replay, victory and reentrant leave");
#if !UNITY_WEBGL
            using (var link=new LanLink()) { link.CheckOffers(); link.CheckInterfaceChange(); }
            Console.WriteLine("PASS old and new LAN listings, damaged and truncated packets");
            using (var session=new LanSession("test")) session.CheckPairSettings();
            using (var session=new LanSession("test")) session.CheckShortStall();
            foreach (bool pairs in new[]{false,true})
                using (var session=new LanSession("test")) session.CheckMovingRejoin(pairs);
            Console.WriteLine("PASS four independent or paired armies, invalid masks, AI Alder, orders, handovers and moving rejoin");
            using (var session=new LanSession("test")) session.CheckReplayVictory(loaded:true);
            using (var session=new LanSession("test")) session.CheckReplayVictory(loaded:false);
            using (var session=new LanSession("test")) session.CheckBufferedVictory();
            using (var session=new LanSession("test")) session.CheckVictoryTimeout();
            using (var session=new LanSession("test")) session.CheckLostSeat();
            Console.WriteLine("PASS a lost seat names its reason: own stand-still, timeout or the host leaving");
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
                Unreadable();
                Recover();
                Backpressure();
                StandStill(2);
                StandStill(0);
                Measure();
                games[3].Mix(12345);
                Continue(25);
                Until(()=>players[3].Stage==LanStage.Failed,"desync");
                Require(players[3].Status=="The battle is no longer the same on both computers / Use the same game version","desync message");
                Host.Dispose();
                Until(()=>players[1].Stage==LanStage.Failed && players[2].Stage==LanStage.Failed,"host leaving");
                Require(players.Skip(1).Take(2).All(p=>p.Status=="The host left the battle"),"host left message");
                Console.WriteLine("PASS divergence detected and host departure reported to both remaining guests");
            }
            finally { foreach (var p in players) p.Dispose(); }
        }
    }
}
