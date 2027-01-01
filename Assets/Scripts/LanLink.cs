using System;
using System.Net;
using System.Net.Sockets;
#if !UNITY_WEBGL
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text;
#endif

namespace Siltline
{
    internal readonly struct LanOffer
    {
        internal readonly string Name;
        internal readonly int Open;
        internal readonly bool Battle;
        internal readonly uint Protocol;
        internal readonly District? Map;
        internal readonly BattleMode? Mode;
        internal bool Compatible => Protocol==LanLink.Protocol;
        internal LanOffer(string name,int open,bool battle,uint protocol,District? map,BattleMode? mode)
        { Name=name; Open=open; Battle=battle; Protocol=protocol; Map=map; Mode=mode; }
    }

    // Keep the listener and its advertisement alive independently of each stream.
    internal sealed partial class LanLink : IDisposable
    {
        internal const int Port = 47621, MaxPlayers = 4, MaxAddressLength = 15, NameLength = 24;
        internal const int MaxControlPacket = 512, MaxPacket = 16 * 1024;
        // Peers need the same rules, map data and packets. Old copies know the game by the upper half.
        internal static readonly uint Protocol = 0x534C0000u | RulesVersion.Number;
        internal long BytesSent { get; private set; }
        internal long BytesReceived { get; private set; }

        internal static bool TryAddress(string address, out IPAddress ip)
        {
            ip = null;
            return address?.Length <= MaxAddressLength && IPAddress.TryParse(address, out ip) &&
                ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() == address;
        }

        // The letter under an accent: é is e. The sheet and the discovery packets have no small accented letters.
        internal static char Plain(char c) => char.IsSurrogate(c) ? c : c.ToString().Normalize(NormalizationForm.FormD)[0];

        internal static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Player";
            var chars = name.Substring(0, Math.Min(NameLength, name.Length)).ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i] = Plain(chars[i]);
                if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or ' ' or '.' or '_' or '-'))
                    chars[i] = '-';
            }
            string result = new string(chars).Trim();
            return result.Length == 0 ? "Player" : result;
        }
        internal string Error { get; private set; }
        internal bool Connected { get; private set; }
        internal bool RemoteClosed { get; private set; }
        internal string[] Found { get; private set; } = Array.Empty<string>();
        internal string LocalAddress { get; private set; } = "";

#if UNITY_WEBGL
        internal static bool Supported => false;
        internal bool Discovering => false;
        internal bool Scanning => false;
        internal void Rescan() { }
        internal bool Writable => false;
        internal LanLink Accept() => null;
        internal void Advertise(string host,int open,bool battle,District map,BattleMode mode) { }
        internal LanOffer Offer(int index) => default;
        internal void Host(int port = Port) => Error = "LAN play requires the desktop game.";
        internal void Join(string address, int port = Port) => Host();
        internal void Browse(int port = Port) => Host();
        internal bool Send(ReadOnlySpan<byte> packet) => false;
        internal bool Receive(out byte[] packet) { packet = null; return false; }
        internal void Poll(bool receive = true) { }
        public void Dispose() { }
#else
        internal static bool Supported => Socket.OSSupportsIPv4;
        internal bool Discovering => udp != null;
        internal bool Scanning => Discovering && Now < scanUntil;

        const int MaxBytes = 4 * 1024 * 1024, MaxPackets = 256;
        const int HeaderSize = sizeof(int);
        const string Disconnected = "The other player disconnected.";
        static readonly byte[] Query = Encoding.ASCII.GetBytes("Siltline?");
        // Old readers treat everything after the battle flag as a name. Give them a prefix they ignore.
        static readonly byte[] LegacyPrefix = Encoding.ASCII.GetBytes("Siltline!");
        static readonly byte[] Prefix = Encoding.ASCII.GetBytes("Siltline+");
        byte[] advertisement, legacyAdvertisement;
        internal bool Writable => Connected && !hungUp && !Backlogged && (encrypted==null || encrypted.Writable);
        bool Backlogged => outgoing.Count >= 32 || outgoingBytes > MaxBytes / 4;
        static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

        Socket listener, peer, udp;
        FriendPipe encrypted;
        internal int InviteSeat => encrypted.Seat;
        internal static LanLink Encrypted(Socket socket,Func<FriendTls> begin,bool serving) =>
            new() { encrypted=new FriendPipe(socket,begin), fromGuest=serving };

#if HOLDFAST_ROUTER_SIMULATION
        internal static IPAddress SimulatedAddress(IPAddress address) =>
            address.Equals(IPAddress.Parse("93.184.216.35")) ? IPAddress.Parse("127.0.0.2") : IPAddress.Loopback;
#endif
        Func<FriendTls> handshake;
        internal void JoinFriend(FriendInvite invite,Guid token,int seat)
        {
            var destination=invite.IPv4;
#if HOLDFAST_ROUTER_SIMULATION
            destination=new IPEndPoint(SimulatedAddress(destination.Address),destination.Port);
#endif
            handshake=()=>new FriendTls(invite.Key,token,seat);
            try
            {
                peer=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                connectDeadline=Now+8;
                connecting=peer.BeginConnect(destination,null,null);
            }
            catch (SocketException e) { SocketFailure(e); }
        }

        IAsyncResult connecting;
        double connectDeadline, nextQuery, nextRefresh, scanUntil, readDeadline, writeDeadline;
        int port;
        bool closed, fromGuest, hungUp;
        readonly Dictionary<string, (LanOffer game, double at)> seen = new();
        readonly byte[] datagram = new byte[64];
        readonly Queue<byte[]> incoming = new();
        readonly Queue<ArraySegment<byte>> outgoing = new();
        readonly byte[] sendBuffer = new byte[HeaderSize + MaxControlPacket];
        readonly byte[] header = new byte[HeaderSize];
        readonly ArraySegment<byte>[] segment = new ArraySegment<byte>[1];
        byte[] body, spare;
        int read, written, incomingBytes, outgoingBytes;

        // A local pair must neither advertise on the LAN nor accept outside peers.
        static readonly IPAddress bindAddress = Array.IndexOf(Environment.GetCommandLineArgs(), "-lan-loopback") >= 0
            ? IPAddress.Loopback : IPAddress.Any;
        readonly HashSet<(IPAddress address, uint mask, string adapter)> networks = new();
        static uint Bits(IPAddress ip) => BitConverter.ToUInt32(ip.GetAddressBytes(), 0);
        static bool SameSubnet(IPAddress ip, IPAddress address, uint mask) =>
            ((Bits(ip) ^ Bits(address)) & mask) == 0;

        internal static bool AdapterError(Exception e) => e is NetworkInformationException or NotSupportedException
            or NotImplementedException or SocketException;

        internal IPAddress Router { get; private set; }

        static IPAddress Gateway(IPInterfaceProperties properties, IPAddress address, uint mask)
        {
            try
            {
                foreach (var gateway in properties.GatewayAddresses)
                    if (gateway.Address.AddressFamily == AddressFamily.InterNetwork &&
                        SameSubnet(gateway.Address, address, mask)) return gateway.Address;
            }
            catch (Exception e) when (AdapterError(e)) { } // Gateway metadata is optional on Mono.
            return null;
        }

        void RefreshInterfaces()
        {
            networks.Clear();
            Router = null;
#if HOLDFAST_ROUTER_SIMULATION
            Router = IPAddress.Loopback;
#endif
            LocalAddress = IPAddress.Loopback.ToString();
            if (bindAddress == IPAddress.Loopback) return;
            NetworkInterface[] adapters;
            try { adapters = NetworkInterface.GetAllNetworkInterfaces(); }
            catch (Exception e) when (AdapterError(e)) { return; }

            int best = -1;
            foreach (var nic in adapters)
            {
                try
                {
                    if (nic.OperationalStatus != OperationalStatus.Up ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var properties = nic.GetIPProperties();
                    string adapter = null;
                    try { adapter = nic.Id; }
                    catch (Exception e) when (AdapterError(e)) { } // An optional ID must not exclude an address.
                    foreach (var ip in properties.UnicastAddresses)
                    {
                        var address = ip.Address;
                        if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address) ||
                            address.Equals(IPAddress.Any)) continue;
                        var subnet = ip.IPv4Mask;
                        if (subnet == null) continue;
                        uint mask = Bits(subnet);
                        if (mask == 0 || mask == uint.MaxValue) continue;
                        networks.Add((address, mask, adapter));
                        // Prefer a routed LAN over virtual bridges and self-assigned addresses.
                        var bytes = address.GetAddressBytes();
                        int rank = bytes[0] == 169 && bytes[1] == 254 ? 0 : 1;
                        if (nic.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211) rank++;
                        var router = Gateway(properties, address, mask);
                        if (router != null) rank += 2;
                        if (rank <= best) continue;
                        best = rank;
                        Router = router;
                        LocalAddress = address.ToString();
                    }
                }
                catch (Exception e) when (AdapterError(e)) { } // A disappearing adapter must not hide the rest.
            }
        }

        bool Local(IPAddress ip, HashSet<(IPAddress, uint, string)> previous = null)
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
            if (IPAddress.IsLoopback(ip)) return true;
            foreach (var net in networks)
                if ((previous == null || previous.Contains(net)) && SameSubnet(ip, net.address, net.mask)) return true;
            return false;
        }

        bool OwnAddress(IPAddress ip)
        {
            foreach (var net in networks)
                if (net.address.Equals(ip)) return true;
            return false;
        }

        internal void Host(int port = Port) => Start(port, null, true);
        internal void Browse(int port = Port) => Start(port, null, false);
        internal void Join(string address, int port = Port) => Start(port, address?.Trim() ?? "", false);

        void Start(int number, string address, bool host)
        {
            if (closed || port != 0 || peer != null)
            {
                Fail("Start a new LAN connection.");
                return;
            }
            if (!Supported || number < 1 || number > 65535)
            {
                Fail("LAN play needs IPv4 and a valid port.");
                return;
            }
            port = number;
            try
            {
                if (address != null)
                {
                    RefreshInterfaces();
                    if (!TryAddress(address, out var ip) || !Local(ip))
                    {
                        Fail("Enter an IPv4 address on this network.");
                        return;
                    }
                    peer = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    connectDeadline = Now + 8;
                    connecting = peer.BeginConnect(ip, port, null, null);
                    return;
                }
                if (host)
                {
                    listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    listener.Blocking = false;
                    listener.Bind(new IPEndPoint(bindAddress, port));
                    listener.Listen(MaxPlayers);
                }
            }
            catch (SocketException e) { SocketFailure(e); return; }
            PollDiscovery(Now);
        }

        internal void Rescan()
        {
            if (closed || port == 0 || listener != null || peer != null) return;
            // Discard replies queued on the old network. Keep recent rows until their usual expiry.
            StopDiscovery();
            nextRefresh = 0;
            PollDiscovery(Now);
        }

        void PollDiscovery(double now)
        {
            try
            {
                if (now >= nextRefresh)
                {
                    var previous = listener == null ? new HashSet<(IPAddress, uint, string)>(networks) : null;
                    RefreshInterfaces();
                    nextRefresh = now + 5;
                    if (listener == null)
                    {
                        if (udp == null)
                        {
                            scanUntil = now + 3;
                            nextQuery = now;
                        }
                        // A queued reply can still look local on a replacement LAN with the same subnet.
                        else if (!previous.SetEquals(networks)) StopDiscovery();
                        PruneOffers(now, previous);
                    }
                    if (udp == null)
                    {
                        udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                        udp.Blocking = false;
                        udp.EnableBroadcast = listener == null && bindAddress == IPAddress.Any;
                        udp.Bind(new IPEndPoint(bindAddress, listener != null ? port : 0));
                    }
                }
                else if (listener == null && now >= nextQuery) PruneOffers(now);
                Discover(now);
            }
            catch (Exception e) when (e is SocketException or NotSupportedException or ObjectDisposedException)
            {
                // Retry discovery independently of the TCP listener and its guests.
                StopDiscovery();
            }
        }

        internal void Poll(bool receive = true)
        {
            if (closed) return;
            try
            {
                double now = Now;
                if (encrypted!=null && !Connected)
                {
                    if (!encrypted.Ready && encrypted.Ended) { Fail(FriendInvite.Unreachable); return; }
                    Connected=encrypted.Ready;
                }
                if (port != 0 && peer == null) PollDiscovery(now);
                if (connecting != null)
                {
                    if (!connecting.IsCompleted)
                    {
                        if (now >= connectDeadline) Fail("The host did not answer.");
                        return;
                    }
                    peer.EndConnect(connecting);
                    connecting = null;
                    if (handshake!=null)
                    {
                        peer.NoDelay=true;
                        encrypted=new FriendPipe(peer,handshake);
                        peer=null;
                        handshake=null;
                        return;
                    }
                    Ready();
                }
                if (!Connected) return;
                Flush(now);
                if (receive && Connected) Read(now);
            }
            catch (SocketException e) { SocketFailure(e); }
        }

        static bool HungUp(SocketError error) =>
            error is SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown;

        bool SocketFailure(SocketException e)
        {
            RemoteClosed = HungUp(e.SocketErrorCode);
            return Fail(e.SocketErrorCode switch
            {
                SocketError.AddressAlreadyInUse when listener != null => "The LAN port is in use. Close the other lobby or app and host again.",
                SocketError.AccessDenied => "Allow Holdfast to use the local network, then try again.",
                SocketError.ConnectionRefused => "The host refused the connection. Check the lobby is open and the address is correct.",
                SocketError.NetworkUnreachable or SocketError.HostUnreachable => "Cannot reach the other player",
                SocketError.TimedOut when !Connected => "The host did not answer.",
                _ when RemoteClosed => Disconnected,
                _ => e.Message
            });
        }

        internal LanLink Accept()
        {
            if (closed || listener == null) return null;
            LanLink guest = null;
            try
            {
                if (!listener.Poll(0, SelectMode.SelectRead)) return null;
                guest = new LanLink { peer = listener.Accept(), fromGuest = true };
                if (guest.peer.RemoteEndPoint is IPEndPoint remote && Local(remote.Address))
                {
                    guest.Ready();
                    return guest;
                }
            }
            catch (SocketException) { } // A reset during accept belongs to that guest.
            guest?.Dispose();
            return null;
        }

        void Ready()
        {
            peer.Blocking = false;
            peer.NoDelay = true;
            peer.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            Connected = true;
        }

        // A frame starts with a big-endian length. Hold a private copy until completely sent.
        internal bool Send(ReadOnlySpan<byte> packet)
        {
            if (!Connected || hungUp) return false;
            if (packet.IsEmpty || packet.Length > MaxPacket)
                return Fail("The other computer sent something this game can't read.");
            if (outgoing.Count >= MaxPackets || outgoingBytes + packet.Length > MaxBytes)
                return Fail("The other player's connection is too slow.");

            // The queue can still own sendBuffer after a partial write or WouldBlock.
            int size = HeaderSize + packet.Length;
            var frame = outgoing.Count == 0 && size <= sendBuffer.Length ? sendBuffer : new byte[size];
            BinaryPrimitives.WriteInt32BigEndian(frame, packet.Length);
            packet.CopyTo(frame.AsSpan(HeaderSize));
            outgoing.Enqueue(new ArraySegment<byte>(frame, 0, size));
            outgoingBytes += packet.Length;
            if (outgoing.Count == 1)
            {
                double now = Now;
                writeDeadline = now + 15;
                try { Flush(now); }
                catch (SocketException e) { return SocketFailure(e); }
            }
            return Connected && !hungUp;
        }

        void Flush(double now)
        {
            for (int i = 0; i < 64 && outgoing.Count != 0; i++)
            {
                var frame = outgoing.Peek();
                // Mono's byte[] overload retries WouldBlock in a loop. The vector overload
                // makes one native send, so a slow peer cannot stall the game thread.
                segment[0] = frame.Slice(written);
                int n = encrypted!=null ? encrypted.Send(segment[0],out var error) : peer.Send(segment, SocketFlags.None, out error);
                segment[0] = default;
                if (error == SocketError.WouldBlock)
                {
                    if (now >= writeDeadline) Fail("The other computer stopped taking data.");
                    return;
                }
                if (HungUp(error))
                {
                    // Nobody takes this any more. What the other side said before it left, the reason included, is still to be read.
                    hungUp = true;
                    outgoing.Clear();
                    outgoingBytes = written = 0;
                    return;
                }
                if (error != SocketError.Success) throw new SocketException((int)error);
                if (n == 0) { RemoteClosed = true; Fail(Disconnected); return; }
                writeDeadline = now + 15;
                BytesSent += n;
                written += n;
                if (written < frame.Count) return;
                written = 0;
                outgoingBytes -= outgoing.Dequeue().Count - HeaderSize;
            }
        }

        void Read(double now)
        {
            // Limit socket work per frame even if the peer never stops sending.
            for (int i = 0; i < 128; i++)
            {
                var buffer = body ?? header;
                int n = encrypted!=null ? encrypted.Receive(buffer,read,out var error) : peer.Receive(buffer, read, buffer.Length - read, SocketFlags.None, out error);
                if (error == SocketError.WouldBlock)
                {
                    if (hungUp) { RemoteClosed = true; Fail(Disconnected); }
                    else if ((read != 0 || body != null) && now >= readDeadline) Fail("Nothing has come from the other computer for too long.");
                    return;
                }
                if (error != SocketError.Success) throw new SocketException((int)error);
                if (n == 0) { RemoteClosed = true; Fail(Disconnected); return; }
                readDeadline = now + 15;
                BytesReceived += n;
                read += n;
                if (read < buffer.Length) continue;
                read = 0;
                if (body == null)
                {
                    int size = BinaryPrimitives.ReadInt32BigEndian(header);
                    if (size <= 0 || size > MaxPacket) { Fail("The other computer sent something this game can't read."); return; }
                    if (incoming.Count >= MaxPackets || incomingBytes + size > MaxBytes)
                    {
                        Fail("The other computer sent too much data.");
                        return;
                    }
                    if (spare?.Length == size)
                    {
                        body = spare;
                        spare = null;
                    }
                    else body = new byte[size];
                }
                else
                {
                    incoming.Enqueue(body);
                    incomingBytes += body.Length;
                    body = null;
                }
            }
        }

        internal bool Receive(out byte[] packet)
        {
            packet = incoming.Count == 0 ? null : incoming.Dequeue();
            if (packet == null) return false;
            incomingBytes -= packet.Length;
            // The host consumes guest packets before the next Poll. Guests can
            // retain host packets until their simulation reaches the packet tick.
            if (fromGuest && packet.Length <= MaxControlPacket) spare = packet;
            return true;
        }

        internal void Advertise(string host,int open,bool battle,District map,BattleMode mode)
        {
            var name = Encoding.ASCII.GetBytes(CleanName(host));
            advertisement = Listing(Prefix, details:true);
            legacyAdvertisement = Listing(LegacyPrefix, details:false);

            byte[] Listing(byte[] prefix, bool details)
            {
                int at = prefix.Length;
                var packet = new byte[at + (details ? 8 : 6) + name.Length];
                prefix.CopyTo(packet, 0);
                BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(at), Protocol);
                packet[at + 4] = (byte)open;
                packet[at + 5] = (byte)(battle ? 1 : 0);
                if (details)
                {
                    packet[at + 6] = (byte)map;
                    packet[at + 7] = (byte)mode;
                }
                name.CopyTo(packet, packet.Length - name.Length);
                return packet;
            }
        }

        static bool TryOffer(ReadOnlySpan<byte> packet, out LanOffer offer)
        {
            offer = default;
            bool legacy = packet.StartsWith(LegacyPrefix);
            if (!legacy && !packet.StartsWith(Prefix)) return false;
            var data = packet.Slice(legacy ? LegacyPrefix.Length : Prefix.Length);
            int header = legacy ? 6 : 8;
            if (data.Length - header is < 1 or > 24) return false;
            uint protocol = BinaryPrimitives.ReadUInt32BigEndian(data);
            if (protocol >> 16 != Protocol >> 16 || legacy && protocol == Protocol ||
                data[4] >= MaxPlayers || data[5] > 1) return false;
            District? map = legacy ? null : (District)data[6];
            BattleMode? mode = legacy ? null : (BattleMode)data[7];
            if (map.HasValue && Vale.Normalize(map.Value) != map ||
                mode is { } kind && !MatchRules.Supports(kind, 2)) return false;
            string name = Encoding.ASCII.GetString(data.Slice(header));
            if (name != CleanName(name)) return false;
            offer = new LanOffer(name, data[4], data[5] == 1, protocol, map, mode);
            return true;
        }

        internal LanOffer Offer(int index) => (uint)index < Found.Length ? seen[Found[index]].game : default;

        void PruneOffers(double now, HashSet<(IPAddress, uint, string)> previous = null)
        {
            foreach (var key in Found)
            {
                var ip = IPAddress.Parse(key);
                if (now - seen[key].at > 3 || !Local(ip, previous) || OwnAddress(ip)) seen.Remove(key);
            }
            if (Found.Length != seen.Count) Found = new List<string>(seen.Keys).ToArray();
        }

        void Discover(double now)
        {
            if (listener == null && now >= nextQuery)
            {
                nextQuery = now + 1;
                if (udp == null) return;
                bool sent = SendDiscovery(Query, new IPEndPoint(IPAddress.Loopback, port));
                foreach (var net in networks)
                {
                    uint hosts = ~net.mask;
                    if ((hosts & (hosts - 1)) == 0) continue; // A /31 has no broadcast address.
                    uint broadcast = Bits(net.address) | hosts;
                    sent |= SendDiscovery(Query, new IPEndPoint(new IPAddress(BitConverter.GetBytes(broadcast)), port));
                }
                if (!sent) StopDiscovery();
            }

            if (udp == null) return;
            for (int i = 0; i < 16 && udp.Poll(0, SelectMode.SelectRead); i++)
            {
                EndPoint source = new IPEndPoint(IPAddress.Any, 0);
                int count;
                try { count = udp.ReceiveFrom(datagram, ref source); }
                catch (SocketException e) when (e.SocketErrorCode is SocketError.WouldBlock
                    or SocketError.ConnectionReset or SocketError.MessageSize) { break; }
                var sender = (IPEndPoint)source;
                if (!Local(sender.Address)) continue;
                if (listener != null)
                {
                    if (advertisement != null && datagram.AsSpan(0, count).SequenceEqual(Query))
                    {
                        SendDiscovery(advertisement, sender);
                        SendDiscovery(legacyAdvertisement, sender);
                    }
                }
                else if (sender.Port == port && TryOffer(datagram.AsSpan(0, count), out var offer))
                {
                    var ip = OwnAddress(sender.Address) ? "127.0.0.1" : sender.Address.ToString();
                    if (seen.Count == 64 && !seen.ContainsKey(ip)) continue;
                    seen[ip] = (offer, now);
                    if (Found.Length != seen.Count) Found = new List<string>(seen.Keys).ToArray();
                }
            }
        }

        bool SendDiscovery(byte[] bytes, EndPoint to)
        {
            try { return udp.SendTo(bytes, to) == bytes.Length; }
            catch (SocketException) { return false; } // Broadcast can be unavailable on individual adapters.
        }

        void StopDiscovery()
        {
            udp?.Dispose();
            udp = null;
        }

        bool Fail(string message)
        {
            Error ??= handshake!=null ? FriendInvite.Unreachable : message;
            // Complete packets received before a disconnect can still be drained.
            Close();
            return false;
        }

        public void Dispose()
        {
            Close();
            incoming.Clear();
        }

        void Close()
        {
            if (closed) return;
            closed = true;
            Connected = false;
            StopDiscovery();
            listener?.Dispose();
            encrypted?.Dispose();
            peer?.Dispose();
            connecting = null;
            segment[0] = default;
            body = spare = null;
            outgoing.Clear();
            Found = Array.Empty<string>();
        }
#endif
    }
}
