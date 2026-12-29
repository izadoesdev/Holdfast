#if !UNITY_WEBGL
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;

namespace Siltline
{
    // Both ends run in this player, without opening a socket.
    static class InviteCheck
    {
        internal static IEnumerator Run()
        {
            yield return null;
            UnityEngine.Debug.Log(Measure());
        }

        internal static string Measure()
        {
            using var random=RandomNumberGenerator.Create();
            var key=new byte[16];
            var wire=new byte[4096];
            var read=new byte[512];
            var hosts=new FriendTls[3];
            var guests=new FriendTls[3];

            double elapsed=0;
            int Pump(FriendTls from,FriendTls to)
            {
                int n=from.Drain(wire);
                if (n<=0 || from.Outgoing!=0) throw new InvalidDataException("Invite record size");
                to.Feed(wire,n,elapsed);
                return n;
            }

            void Transfer(FriendTls from,FriendTls to,byte[] data)
            {
                from.Write(data,0,data.Length);
                Pump(from,to);
                if (to.Read(read,0,read.Length)!=data.Length || !data.AsSpan().SequenceEqual(read.AsSpan(0,data.Length)))
                    throw new InvalidDataException("Invite payload changed");
            }

            var clock=Stopwatch.StartNew();
            double first=0;
            int bytes=0;
            const int count=50;
            for (int i=0;i<=count;i++)
            {
                random.GetBytes(key);
                var guest=guests[i%3]=new FriendTls(key);
                var host=hosts[i%3]=new FriendTls(new[]{key});
                bytes=Pump(guest,host)+Pump(host,guest)+Pump(guest,host);
                if (!guest.Connected || !host.Connected) throw new InvalidDataException("Invite handshake failed");
                if (i==0) { first=clock.Elapsed.TotalMilliseconds; clock.Restart(); }
            }
            double warm=clock.Elapsed.TotalMilliseconds/count;

            // 100 seconds at 20 Hz, five orders per guest per second.
            var frame=new byte[16];
            var ack=new byte[9];
            var order=new byte[90];
            random.GetBytes(order);
            clock.Restart();
            for (int tick=0;tick<2000;tick++)
                for (int i=0;i<3;i++)
                {
                    elapsed=tick/20.0;
                    Transfer(hosts[i],guests[i],frame);
                    Transfer(guests[i],hosts[i],ack);
                    if (tick%4!=0) continue;
                    Transfer(guests[i],hosts[i],order);
                    for (int j=0;j<3;j++) Transfer(hosts[j],guests[j],order);
                }
            double load=clock.Elapsed.TotalMilliseconds/100;
            void Refuse(FriendTls server,int count)
            {
                try { server.Feed(wire,count); }
                catch (IOException) when (!server.Connected && server.Outgoing==0) { return; }
                throw new InvalidDataException("Unexpected reply to an invalid hello");
            }

            var room=new FriendTls.Lobby();
            for (int i=0;i<4;i++) if (!room.Allow(IPAddress.Loopback,0)) throw new InvalidDataException();
            if (room.Allow(IPAddress.Loopback,0) || !room.Allow(IPAddress.Parse("127.0.0.2"),0) ||
                !room.Allow(IPAddress.Loopback,1)) throw new InvalidDataException("Invite start budget");
            int hello=new FriendTls(key).Drain(wire);
            random.GetBytes(key);
            Refuse(new FriendTls(new[]{key}),hello);
            guests[0].Write(order,0,order.Length);
            guests[0].Close();
            Pump(guests[0],hosts[0]);
            if (hosts[0].Read(read,0,read.Length)!=order.Length || !order.AsSpan().SequenceEqual(read.AsSpan(0,order.Length)))
                throw new InvalidDataException("Lost the last message");
            try { hosts[0].Write(order,0,order.Length); throw new InvalidOperationException(); }
            catch (IOException) { }

            // Accelerated legitimate TLS records hit each budget separately.
            for (int i=1;i<=2;i++)
            {
                elapsed+=2;
                var payload=i==1 ? ack : new byte[4000];
                int sent=0;
                try
                {
                    for (;sent<=FriendTls.RecordRate;sent++)
                    {
                        guests[i].Write(payload,0,payload.Length);
                        Pump(guests[i],hosts[i]);
                        hosts[i].Read(wire,0,wire.Length);
                    }
                    throw new InvalidOperationException("Unlimited invite traffic");
                }
                catch (InvalidDataException) when (!hosts[i].Connected &&
                    (i==1 ? sent==FriendTls.RecordRate : sent==FriendTls.ByteRate/(payload.Length+22))) { }
            }
            var ip=new IPEndPoint(IPAddress.Parse("93.184.216.34"),49000);
            var invite=new FriendInvite(ip);
            var text=invite.Code();
            if (FriendInvite.Decode(text,out var copy)!=null || !ip.Equals(copy.IPv4) ||
                !copy.Key.AsSpan().SequenceEqual(invite.Key) || FriendInvite.Decode(text.Substring(1),out _)==null ||
                FriendInvite.Public(IPAddress.Loopback) || FriendInvite.Public(IPAddress.Parse("100.64.0.1")))
                throw new InvalidDataException("Invite address or key did not round-trip");
            return $"Invite TLS 1.3 {random.GetType().Name}, first {first:F2} ms, warm {warm:F2} ms, {bytes} bytes, four players {load:F2} ms/s, wrong key refused and final message read";
        }
    }
}
#endif
