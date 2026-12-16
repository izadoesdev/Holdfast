using System;
#if !UNITY_WEBGL
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
#endif

namespace Siltline
{
    // One link per attempt. Poll from the game loop, including while waiting in the menu.
    internal sealed class LanLink : IDisposable
    {
        internal const int Port = 47621;
        internal string Error { get; private set; }
        internal bool Connected { get; private set; }
        internal string[] Found { get; private set; } = Array.Empty<string>();

#if UNITY_WEBGL
        internal static bool Supported => false;
        internal static string LocalAddress => "";
        internal void Host(int port = Port) => Error = "LAN play requires the desktop game.";
        internal void Join(string address, int port = Port) => Host();
        internal void Browse(int port = Port) => Host();
        internal bool Send(byte[] packet) => false;
        internal bool Receive(out byte[] packet) { packet = null; return false; }
        internal void Poll() { }
        public void Dispose() { }
#else
        internal static bool Supported => Socket.OSSupportsIPv4;
        internal static string LocalAddress => networks.Count == 0 ? "127.0.0.1" : networks[0].address.ToString();

        const int MaxPacket = 1024 * 1024, MaxBytes = 4 * MaxPacket, MaxPackets = 256;
        const int HeaderSize = sizeof(int);
        static readonly byte[] Query = Encoding.ASCII.GetBytes("Siltline?");
        static readonly byte[] Offer = Encoding.ASCII.GetBytes("Siltline!");
        static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

        Socket listener, peer, udp;
        IAsyncResult connecting;
        double connectDeadline, nextQuery, readDeadline, writeDeadline;
        int port;
        bool closed;
        readonly Dictionary<string, double> seen = new();
        readonly byte[] datagram = new byte[64];
        readonly Queue<byte[]> incoming = new(), outgoing = new();
        readonly byte[] header = new byte[HeaderSize];
        readonly ArraySegment<byte>[] segment = new ArraySegment<byte>[1];
        byte[] body;
        int read, written, incomingBytes, outgoingBytes;

        // Only talk to addresses on an attached IPv4 subnet or this machine.
        // A two-seat check on one Mac must not advertise a game on the user's LAN.
        static readonly IPAddress bindAddress=Array.IndexOf(Environment.GetCommandLineArgs(),"-check-lan")>=0
            ? IPAddress.Loopback : IPAddress.Any;
        static List<(IPAddress address, uint mask)> networks = Interfaces();
        static uint Bits(IPAddress ip) => BitConverter.ToUInt32(ip.GetAddressBytes(), 0);

        static List<(IPAddress, uint)> Interfaces()
        {
            var result = new List<(IPAddress, uint)>();
            if (bindAddress==IPAddress.Loopback) return result;
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    foreach (var ip in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily != AddressFamily.InterNetwork ||
                            IPAddress.IsLoopback(ip.Address) || ip.IPv4Mask == null) continue;
                        uint mask = Bits(ip.IPv4Mask);
                        if (mask == 0 || mask == uint.MaxValue) continue;
                        if (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                            nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                            result.Insert(0, (ip.Address, mask));
                        else result.Add((ip.Address, mask));
                    }
                }
            }
            catch (Exception e) when (e is NetworkInformationException or NotSupportedException or SocketException)
            {
                // Loopback remains usable when the OS cannot enumerate network adapters.
            }
            return result;
        }

        static bool Local(IPAddress ip)
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
            if (IPAddress.IsLoopback(ip)) return true;
            uint address = Bits(ip);
            foreach (var net in networks)
                if (((address ^ Bits(net.address)) & net.mask) == 0) return true;
            return false;
        }

        internal void Host(int port = Port) => Start(port, null, true);
        internal void Browse(int port = Port) => Start(port, null, false);
        internal void Join(string address, int port = Port) => Start(port, address?.Trim() ?? "", false);

        void Start(int number, string address, bool host)
        {
            if (closed || listener != null || peer != null || udp != null)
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
            networks = Interfaces();
            try
            {
                if (address != null)
                {
                    if (!IPAddress.TryParse(address, out var ip) || ip.ToString() != address || !Local(ip))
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
                    listener.Listen(1);
                }
            }
            catch (SocketException e) { Fail(e.Message); return; }

            // Failure to open the discovery port must not prevent direct joins.
            try
            {
                udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                udp.Blocking = false;
                udp.EnableBroadcast = !host && bindAddress!=IPAddress.Loopback;
                udp.Bind(new IPEndPoint(bindAddress, host ? port : 0));
            }
            catch (SocketException)
            {
                // If broadcast or UDP is restricted, direct TCP joins still work.
                StopDiscovery();
            }
        }

        internal void Poll()
        {
            if (closed) return;
            try
            {
                double now = Now;
                if (udp != null) Discover(now);
                if (listener != null)
                {
                    if (!listener.Poll(0, SelectMode.SelectRead)) return;
                    peer = listener.Accept();
                    if (!Local(((IPEndPoint)peer.RemoteEndPoint).Address))
                    {
                        peer.Dispose();
                        peer = null;
                        return;
                    }
                    listener.Dispose();
                    listener = null;
                    StopDiscovery();
                    Ready();
                }
                else if (connecting != null)
                {
                    if (!connecting.IsCompleted)
                    {
                        if (now >= connectDeadline) Fail("The host did not answer.");
                        return;
                    }
                    peer.EndConnect(connecting);
                    connecting = null;
                    Ready();
                }
                if (!Connected) return;
                Flush(now);
                if (Connected) Read(now);
            }
            catch (SocketException e) { Fail(e.Message); }
        }

        void Ready()
        {
            peer.Blocking = false;
            peer.NoDelay = true;
            peer.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            Connected = true;
        }

        // A frame starts with a big-endian length. Hold a private copy until completely sent.
        internal bool Send(byte[] packet)
        {
            if (!Connected) return false;
            if (packet == null || packet.Length == 0 || packet.Length > MaxPacket)
                return Fail("Invalid LAN packet size.");
            if (outgoing.Count >= MaxPackets || outgoingBytes + packet.Length > MaxBytes)
                return Fail("The other player cannot keep up with outgoing data.");

            var frame = new byte[HeaderSize + packet.Length];
            BinaryPrimitives.WriteInt32BigEndian(frame, packet.Length);
            Buffer.BlockCopy(packet, 0, frame, HeaderSize, packet.Length);
            outgoing.Enqueue(frame);
            outgoingBytes += packet.Length;
            if (outgoing.Count == 1)
            {
                writeDeadline = Now + 15;
                try { Flush(Now); }
                catch (SocketException e) { return Fail(e.Message); }
            }
            return Connected;
        }

        void Flush(double now)
        {
            for (int i = 0; i < 64 && outgoing.Count != 0; i++)
            {
                var frame = outgoing.Peek();
                // Mono's byte[] overload retries WouldBlock in a loop. The vector overload
                // makes one native send, so a slow peer cannot stall the game thread.
                segment[0] = new ArraySegment<byte>(frame, written, frame.Length - written);
                int n = peer.Send(segment, SocketFlags.None, out var error);
                segment[0] = default;
                if (error == SocketError.WouldBlock)
                {
                    if (now >= writeDeadline) Fail("LAN send timed out.");
                    return;
                }
                if (error != SocketError.Success) throw new SocketException((int)error);
                if (n == 0) { Fail("The other player disconnected."); return; }
                writeDeadline = now + 15;
                written += n;
                if (written < frame.Length) return;
                written = 0;
                outgoingBytes -= outgoing.Dequeue().Length - HeaderSize;
            }
        }

        void Read(double now)
        {
            // Limit socket work per frame even if the peer never stops sending.
            for (int i = 0; i < 128; i++)
            {
                var buffer = body ?? header;
                int n = peer.Receive(buffer, read, buffer.Length - read, SocketFlags.None, out var error);
                if (error == SocketError.WouldBlock)
                {
                    if ((read != 0 || body != null) && now >= readDeadline) Fail("LAN receive timed out.");
                    return;
                }
                if (error != SocketError.Success) throw new SocketException((int)error);
                if (n == 0)
                {
                    // A FIN can follow the final score in the same read loop.
                    // Let the consumer drain complete frames before reporting it.
                    if (incoming.Count == 0) Fail("The other player disconnected.");
                    return;
                }
                readDeadline = now + 15;
                read += n;
                if (read < buffer.Length) continue;
                read = 0;
                if (body == null)
                {
                    int size = BinaryPrimitives.ReadInt32BigEndian(header);
                    if (size <= 0 || size > MaxPacket) { Fail("Invalid LAN packet size."); return; }
                    if (incoming.Count >= MaxPackets || incomingBytes + size > MaxBytes)
                    {
                        Fail("Too much incoming LAN data.");
                        return;
                    }
                    body = new byte[size];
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
            return true;
        }

        void Discover(double now)
        {
            if (listener == null && now >= nextQuery)
            {
                nextQuery = now + 1;
                foreach (var ip in Found)
                    if (now - seen[ip] > 3) seen.Remove(ip);
                if (Found.Length != seen.Count) Found = new List<string>(seen.Keys).ToArray();
                SendDiscovery(Query, new IPEndPoint(IPAddress.Loopback, port));
                foreach (var net in networks)
                {
                    uint broadcast = Bits(net.address) | ~net.mask;
                    SendDiscovery(Query, new IPEndPoint(new IPAddress(BitConverter.GetBytes(broadcast)), port));
                }
            }

            for (int i = 0; i < 16 && udp.Poll(0, SelectMode.SelectRead); i++)
            {
                EndPoint source = new IPEndPoint(IPAddress.Any, 0);
                int count;
                try { count = udp.ReceiveFrom(datagram, ref source); }
                catch (SocketException) { break; }
                var sender = (IPEndPoint)source;
                var expected = listener != null ? Query : Offer;
                if (!datagram.AsSpan(0, count).SequenceEqual(expected) || !Local(sender.Address)) continue;
                if (listener != null) SendDiscovery(Offer, sender);
                else if (sender.Port == port)
                {
                    var ip = sender.Address.ToString();
                    foreach (var net in networks)
                        if (net.address.Equals(sender.Address)) ip = "127.0.0.1";
                    if (seen.Count == 64 && !seen.ContainsKey(ip)) continue;
                    seen[ip] = now;
                    if (Found.Length != seen.Count) Found = new List<string>(seen.Keys).ToArray();
                }
            }
        }

        void SendDiscovery(byte[] bytes, EndPoint to)
        {
            try { udp.SendTo(bytes, to); }
            catch (SocketException) { } // Broadcast can be unavailable on individual adapters.
        }

        void StopDiscovery()
        {
            udp?.Dispose();
            udp = null;
        }

        bool Fail(string message)
        {
            Error ??= message;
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
            peer?.Dispose();
            connecting = null;
            segment[0] = default;
            body = null;
            outgoing.Clear();
            Found = Array.Empty<string>();
        }
#endif
    }
}
