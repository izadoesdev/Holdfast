#if !UNITY_WEBGL
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Security.Cryptography;
using System.Diagnostics;
using System.IO;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Crypto.Prng;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace Siltline
{
    internal sealed class FriendTls
    {
        // TLS 1.3 external PSK with ephemeral X25519. No certificates, early
        // data or ticket resumption. Public identity 0 is entry, 1–3 a seat.
        static BcTlsCrypto Provider() => new(new SecureRandom(new CryptoApiRandomGenerator(RandomNumberGenerator.Create())));
        static TlsFatalAlert Reject() => new(AlertDescription.handshake_failure);

        sealed class Host : DefaultTlsServer
        {
            readonly byte[][] keys;
            internal int Seat { get; private set; }
            internal Host(byte[][] keys):base(Provider()) => this.keys=keys;
            public override int GetMaxHandshakeMessageSize() => 4096;
            protected override ProtocolVersion[] GetSupportedVersions() => ProtocolVersion.TLSv13.Only();
            protected override int[] GetSupportedCipherSuites() => new[]{CipherSuite.TLS_AES_128_GCM_SHA256};
            public override int[] GetSupportedGroups() => new[]{NamedGroup.x25519};
            public override TlsPskExternal GetExternalPsk(IList<PskIdentity> ids)
            {
                if (ids.Count is <1 or >2) throw Reject();
                foreach (var id in ids)
                {
                    if (id.Identity.Length!=1) throw Reject();
                    Seat=id.Identity[0];
                    if (Seat<keys.Length && keys[Seat]!=null)
                        return new BasicTlsPskExternal(id.Identity,Crypto.CreateSecret(keys[Seat]));
                }
                throw Reject();
            }
            public override TlsCredentials GetCredentials() => throw Reject();
        }

        sealed class Guest : DefaultTlsClient
        {
            readonly TlsPskExternal[] offers;
            internal int Seat { get; private set; }
            internal Guest(byte[] key,Guid ticket,int seat):base(Provider())
            {
                TlsPskExternal Offer(int id,byte[] secret) =>
                    new BasicTlsPskExternal(new[]{checked((byte)id)},Crypto.CreateSecret(secret));
                if (ticket==Guid.Empty) offers=new[]{Offer(0,key)};
                else
                {
                    var saved=Offer(seat,ticket.ToByteArray());
                    offers=key==null ? new[]{saved} : new[]{saved,Offer(0,key)};
                }
            }
            public override int GetMaxHandshakeMessageSize() => 4096;
            protected override ProtocolVersion[] GetSupportedVersions() => ProtocolVersion.TLSv13.Only();
            protected override int[] GetSupportedCipherSuites() => new[]{CipherSuite.TLS_AES_128_GCM_SHA256};
            protected override IList<int> GetSupportedGroups(IList<int> roles) => new[]{NamedGroup.x25519};
            public override IList<TlsPskExternal> GetExternalPsks() => offers;
            public override void NotifySelectedPsk(TlsPsk selected)
            {
                if (selected==null) throw Reject();
                Seat=selected.Identity[0];
            }
            public override TlsAuthentication GetAuthentication() => throw Reject();
        }
        // Count before allocating a TLS engine. Only the listener calls this.
        internal sealed class Lobby
        {
            readonly Dictionary<IPAddress,int> starts=new();
            int total;
            double window;
            internal bool Allow(IPAddress source,double now)
            {
                if (now>=window) { window=now+1; starts.Clear(); total=0; }
                starts.TryGetValue(source,out int n);
                if (n>=4 || total>=8) return false;
                starts[source]=n+1;
                total++;
                return true;
            }
        }

        sealed class Server : TlsServerProtocol
        {
            protected override ServerHello GenerateServerHello(ClientHello hello,HandshakeMessageInput input)
            {
                var reply=base.GenerateServerHello(hello,input);
                if (!m_selectedPsk13) throw Reject();
                return reply;
            }
        }

        // One owner pumps a nonblocking TLS session. Never forward queued
        // alerts from a refused handshake to the socket.
        internal const int Record=16384, ByteRate=512*1024, RecordRate=1024;
        readonly TlsProtocol tls;
        readonly double deadline;
        double window;
        int bytes,handshake,records,headerSize,left;
        readonly byte[] header=new byte[5];
        bool failed;
        static double Now => (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;

        readonly Host host;
        readonly Guest guest;
        internal int Seat => host?.Seat ?? guest.Seat;
        internal FriendTls(byte[][] keys)
        {
            deadline=Now+8;
            var server=new Server();
            host=new Host(keys);
            server.Accept(host);
            tls=server;
        }

        internal FriendTls(byte[] key,Guid ticket=default,int seat=0)
        {
            if (key==null ? ticket==Guid.Empty : key.Length!=16) throw new ArgumentException("Expected a 16-byte invite key.");
            deadline=Now+8;
            var client=new TlsClientProtocol();
            guest=new Guest(key,ticket,seat);
            client.Connect(guest);
            tls=client;
        }

        internal bool Connected => !failed && tls.IsConnected;
        internal int Outgoing => failed ? 0 : tls.GetAvailableOutputBytes();
        internal int Drain(byte[] wire) => failed ? 0 : tls.ReadOutput(wire,0,wire.Length);

        internal void CheckTime()
        {
            if (failed || (tls.IsClosed ? tls.GetAvailableInputBytes()==0 : !Connected && Now>=deadline))
            {
                failed=true;
                throw new IOException(FriendInvite.Unreachable);
            }
        }

        // After a pause TCP can deliver several seconds in one read. Take
        // only what fits this second, even if every record is just a header.
        internal int ReadBudget()
        {
            bool fresh=Now>=window;
            int room=fresh ? ByteRate : ByteRate-bytes;
            int headers=fresh ? RecordRate : RecordRate-records;
            return Math.Min(Record,Math.Min(room,left+headers*header.Length-headerSize));
        }

        internal void Feed(byte[] wire,int count) => Feed(wire,count,Now);
        internal void Feed(byte[] wire,int count,double now)
        {
            CheckTime();
            if (now>=window) { window=now+1; bytes=records=0; }
            failed=true;
            if (count<=0 || count>wire.Length || count>Record || (bytes+=count)>ByteRate ||
                !tls.IsConnected && (handshake+=count)>2*Record)
                throw new InvalidDataException();
            // TCP may split a record or carry many. Count complete headers,
            // leaving all record interpretation and authentication to TLS.
            for (int i=0;i<count;)
            {
                if (left>0)
                {
                    int take=Math.Min(count-i,left);
                    left-=take;
                    i+=take;
                    continue;
                }
                header[headerSize++]=wire[i++];
                if (headerSize!=header.Length) continue;
                if (++records>RecordRate) throw new InvalidDataException();
                left=(header[3]<<8)|header[4];
                headerSize=0;
            }
            tls.OfferInput(wire,0,count);
            if (tls.GetAvailableInputBytes()>2*Record || tls.GetAvailableOutputBytes()>2*Record)
                throw new InvalidDataException();
            failed=false;
        }

        internal void Write(byte[] data,int offset,int count)
        {
            if (!Connected) throw new IOException(FriendInvite.Unreachable);
            if (count>Record || Outgoing!=0) throw new InvalidOperationException();
            tls.WriteApplicationData(data,offset,count);
        }

        internal int Read(byte[] data,int offset,int count) =>
            !failed && tls.GetAvailableInputBytes()>0 ? tls.ReadInput(data,offset,count) : 0;

        internal void Close() => tls.Close();
    }
    // Only the worker touches the socket or TLS. LanLink still owns all framing.
    internal sealed class FriendPipe : IDisposable
    {
        readonly Queue<byte[]> incoming=new(), outgoing=new();
        int offset;
        volatile bool closing;
        readonly Timer closeDeadline;
        internal bool Writable { get { lock (outgoing) return !Ended && !closing && outgoing.Count<32; } }
        internal volatile bool Ready, Ended;
        internal int Seat { get; private set; }
        internal FriendPipe(Socket socket,Func<FriendTls> begin)
        {
            closeDeadline=new Timer(_=>socket.Dispose(),null,Timeout.Infinite,Timeout.Infinite);
            new Thread(()=>Pump(socket,begin)) { IsBackground=true, Name="Holdfast invite" }.Start();
        }

        internal int Send(ArraySegment<byte> frame,out SocketError error)
        {
            lock (outgoing)
            {
                error=Ended || closing ? SocketError.Shutdown : outgoing.Count>=32 ? SocketError.WouldBlock : SocketError.Success;
                if (error!=SocketError.Success) return 0;
                outgoing.Enqueue(frame.ToArray());
                return frame.Count;
            }
        }

        internal int Receive(byte[] target,int at,out SocketError error)
        {
            lock (incoming)
            {
                error=SocketError.Success;
                if (incoming.Count==0)
                {
                    if (!Ended) error=SocketError.WouldBlock;
                    return 0;
                }
                var data=incoming.Peek();
                int n=Math.Min(data.Length-offset,target.Length-at);
                Buffer.BlockCopy(data,offset,target,at,n);
                offset+=n;
                if (offset==data.Length) { incoming.Dequeue(); offset=0; Monitor.Pulse(incoming); }
                return n;
            }
        }

        void Pump(Socket socket,Func<FriendTls> begin)
        {
            try
            {
                socket.Blocking=true;
                socket.SendTimeout=15000;
                socket.ReceiveTimeout=2000;
                var tls=begin();
                var buffer=new byte[FriendTls.Record];
                var plain=new byte[FriendTls.Record+sizeof(int)];
                var clock=Stopwatch.StartNew();
                double next=0;
                void Flush()
                {
                    while (tls.Outgoing>0)
                    {
                        int size=tls.Drain(buffer);
                        for (int at=0;at<size;)
                        {
                            int n=socket.Send(buffer,at,size-at,SocketFlags.None);
                            if (n==0) throw new IOException();
                            at+=n;
                        }
                    }
                }
                Flush();
                while (true)
                {
                    tls.CheckTime();
                    if (!Ready && tls.Connected) { Seat=tls.Seat; Ready=true; }
                    // Batch nearby frames and pace large replays below the receiver's budget.
                    double now=clock.Elapsed.TotalSeconds;
                    int size=0;
                    if (now>=next || closing)
                        lock (outgoing)
                            while (outgoing.Count!=0 && outgoing.Peek().Length<=plain.Length-size)
                            {
                                var frame=outgoing.Dequeue();
                                frame.CopyTo(plain,size);
                                size+=frame.Length;
                            }
                    if (size!=0)
                    {
                        next=Math.Max(next,now-.002)+Math.Max((size+22.0)/FriendTls.ByteRate,1.0/FriendTls.RecordRate);
                        for (int at=0;at<size;at+=buffer.Length)
                        {
                            tls.Write(plain,at,Math.Min(buffer.Length,size-at));
                            Flush();
                        }
                    }
                    else if (closing)
                    {
                        if (Ready)
                        {
                            tls.Close();
                            Flush();
                            socket.Shutdown(SocketShutdown.Send);
                            // Drain the peer's last writes before close. Dispose armed the deadline.
                            while (socket.Receive(buffer)>0) { }
                        }
                        return;
                    }
                    // Leave bytes in TCP while the game is paused. Still service writes.
                    int budget=tls.ReadBudget();
                    lock (incoming)
                        if (incoming.Count>=256 || budget<=0)
                        {
                            if (!closing) Monitor.Wait(incoming,10);
                            continue;
                        }
                    if (!socket.Poll(size==0 ? 2000 : 0,SelectMode.SelectRead)) continue;
                    int count=socket.Receive(buffer,0,budget,SocketFlags.None);
                    if (count==0) return;
                    tls.Feed(buffer,count);
                    int read;
                    while ((read=tls.Read(buffer,0,buffer.Length))>0)
                        lock (incoming)
                        {
                            while (incoming.Count>=256 && !closing) Monitor.Wait(incoming);
                            if (closing) break;
                            incoming.Enqueue(buffer.AsSpan(0,read).ToArray());
                        }
                    Flush();
                }
            }
            // An exception escaping this background thread would kill the player.
            catch (Exception) { /* Ended reports the lost link without exposing TLS or socket details. */ }
            finally
            {
                lock (incoming) { Ended=true; closeDeadline.Dispose(); }
                socket.Dispose();
            }
        }
        public void Dispose()
        {
            lock (incoming)
            {
                if (closing || Ended) return;
                closing=true;
                // Bound the whole drain, including a Send already blocked on a slow reader.
                closeDeadline.Change(2000,Timeout.Infinite);
                Monitor.Pulse(incoming);
            }
        }
    }
}
#endif
