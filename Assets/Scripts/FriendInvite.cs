#if !UNITY_WEBGL
using System;
using System.Buffers.Binary;
using System.Net;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Siltline
{
    // The clipboard is the only place this bearer credential leaves the lobby.
    internal sealed class FriendInvite
    {
        internal readonly IPEndPoint IPv4;
        internal readonly byte[] Key;
        const string Prefix="HF-";
        const string Invalid="This invite is incomplete or invalid. Copy it again from your friend.";
        internal const string Unreachable="Couldn't reach the game. Check the code with your friend or try hosting instead.";

        internal const string Reconnect="Couldn’t reconnect. Ask the host for the latest code.";
        internal const string NoSeat="You need your original seat. Ask your friend to invite you to the next lobby.";

        internal FriendInvite(IPEndPoint v4,bool entry=true)
        {
            IPv4=v4;
            if (!Valid(v4)) throw new ArgumentException(Invalid);
            if (!entry) return;
            Key=new byte[16];
            using var random=RandomNumberGenerator.Create();
            random.GetBytes(Key);
        }

        FriendInvite(byte[] data)
        {
            IPv4=new IPEndPoint(new IPAddress(data.AsSpan(3,4)),BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(7)));
            if (data.Length==25) Key=data.AsSpan(9).ToArray();
        }

        internal string Code()
        {
            var data=new byte[Key==null ? 9 : 25];
            data[0]=1;
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(1),(ushort)LanLink.Protocol);
            IPv4.Address.GetAddressBytes().CopyTo(data,3);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(7),(ushort)IPv4.Port);
            Key?.CopyTo(data,9);
            return Prefix+Convert.ToBase64String(data).TrimEnd('=').Replace('+','-').Replace('/','_');
        }

        internal static string Decode(string text,out FriendInvite invite)
        {
            invite=null;
            if (text==null || text.Length is not (15 or 37) || !text.StartsWith(Prefix,StringComparison.Ordinal)) return Invalid;
            var data=new byte[text.Length==15 ? 9 : 25];
            string encoded=text.Substring(Prefix.Length).Replace('-','+').Replace('_','/')+(data.Length==9 ? "" : "==");
            if (!Convert.TryFromBase64String(encoded,data,out int size) ||
                size!=data.Length) return Invalid;
            if (data[0]!=1 || BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(1))!=(ushort)LanLink.Protocol)
                return "This invite needs a different game version. Both players should update.";
            var parsed=new FriendInvite(data);
            if (!Valid(parsed.IPv4) || parsed.Code()!=text) return Invalid;
            invite=parsed;
            return null;
        }

        static bool Valid(IPEndPoint peer) => peer!=null && peer.Port>=1024 && Public(peer.Address);

        // A pasted string must never connect to a private, special-use or local destination.
        internal static bool Public(IPAddress address)
        {
            var b=address.GetAddressBytes();
            if (b.Length!=4) return false;
            return b[0] is >0 and <224 and not (10 or 127) && !(b[0] switch {
                100 => b[1] is >=64 and <128,
                169 => b[1]==254,
                172 => b[1] is >=16 and <32,
                192 => b[1]==168 || b[1]==0 && b[2] is 0 or 2 || b[1]==88 && b[2]==99,
                198 => b[1] is 18 or 19 || b[1]==51 && b[2]==100,
                203 => b[1]==0 && b[2]==113,
                _ => false
            });
        }
    }
    // Owns only the dedicated invite socket. LAN discovery and its subnet
    // checks never see this stream. Created after the lease is confirmed.
    internal sealed class FriendListener : IDisposable
    {
        readonly Socket listener;
        readonly FriendTls.Lobby lobby=new();
        internal readonly int LocalPort;
        internal FriendInvite Current { get; private set; }
        internal FriendInvite Return { get; private set; }
        internal void Move(IPEndPoint endpoint)
        {
            Return=new FriendInvite(endpoint,false);
            if (Current!=null) Current=new FriendInvite(endpoint);
        }
        internal FriendListener(Socket listener,IPEndPoint external)
        {
            Current=new FriendInvite(external);
            Return=new FriendInvite(external,false);
            LocalPort=(listener.LocalEndPoint as IPEndPoint)?.Port ?? 0;
            this.listener=listener;
            listener.Blocking=false;
        }
        readonly List<(IPAddress source,LanLink link)> opening=new();
        readonly Dictionary<IPAddress,double> refused=new();

        internal void EndEntry(bool renew)
        {
            if (Current==null) return;
            Current=renew ? new FriendInvite(Current.IPv4) : null;
            // Until Start the listener accepts only the lobby key.
            foreach (var item in opening) item.link.Dispose();
            opening.Clear();
        }

        internal void Refuse(IPAddress source,double now)
        {
            foreach (var pair in new List<KeyValuePair<IPAddress,double>>(refused))
                if (pair.Value<=now) refused.Remove(pair.Key);
            if (source!=null) refused[source]=now+15;
        }

        internal LanLink Accept(double now,Guid[] tickets,int invited,out IPAddress source)
        {
            source=null;
            for (int i=opening.Count-1;i>=0;i--)
            {
                var item=opening[i];
                item.link.Poll(false);
                if (!item.link.Connected && item.link.Error==null) continue;
                opening.RemoveAt(i);
                if (item.link.Connected) { source=item.source; return item.link; }
                item.link.Dispose();
            }
            Socket socket=null;
            try
            {
                if (!listener.Poll(0,SelectMode.SelectRead)) return null;
                socket=listener.Accept();
                if (socket.RemoteEndPoint is not IPEndPoint remote) return null;
                var ip=remote.Address;
                if (opening.Count>=8 || !lobby.Allow(ip,now)) return null;
                int same=0;
                foreach (var item in opening) if (item.source.Equals(ip) && ++same>=3) return null;
                if (Current!=null && refused.TryGetValue(ip,out double until) && now<until) return null;
                // Only the main thread reads the live ticket table. Hello checks it again.
                var keys=new byte[tickets.Length][];
                if (Current!=null) keys[0]=Current.Key;
                else for (int i=1;i<tickets.Length;i++)
                    if ((invited & (1<<i))!=0 && tickets[i]!=Guid.Empty) keys[i]=tickets[i].ToByteArray();
                socket.NoDelay=true;
                opening.Add((ip,LanLink.Encrypted(socket,()=>new FriendTls(keys),true)));
                socket=null;
            }
            catch (SocketException) { }
            finally { socket?.Dispose(); }
            return null;
        }
        public void Dispose()
        {
            foreach (var item in opening) item.link.Dispose();
            opening.Clear();
            listener.Dispose();
        }
    }
}
#endif
