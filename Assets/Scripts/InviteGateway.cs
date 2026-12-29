#if !UNITY_WEBGL
using System;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Siltline
{
    internal sealed partial class LanSession
    {
        internal void CancelCopy() => warned=null;
        internal bool InviteOpen => friends!=null;
        internal bool ConfirmCopy => warned!=null;
        InviteGateway gateway;
        Task inviteWorker;
        readonly System.Collections.Concurrent.ConcurrentQueue<System.Action> inviteResults=new();

        void ReadInvite()
        {
            while (inviteResults.TryDequeue(out var apply)) apply();
        }

        // Only the explicit invite and retry buttons start a worker. A refresh
        // uses the same listener so players already in the lobby keep their seats.
        internal Task OpenInvite()
        {
            if (gateway!=null) { gateway.Refresh(); return Task.CompletedTask; }
            var owner=BeginInvite();
            if (owner==null) return Task.CompletedTask;
            var router=link?.Router;
            if (router==null || !IPAddress.TryParse(LocalAddress,out var local))
            { Invite(owner,null); return Task.CompletedTask; }
            var at=new IPEndPoint(local,InvitePort);
            int previous=InviteEndpoint?.Port ?? 0;
            var stop=owner.Token;
            var worker=Task.Run(()=>
            {
                Socket socket=null;
                try
                {
                    socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                    socket.Bind(at);
                    socket.Listen(MaxPlayers);
                    var route=new InviteGateway((IPEndPoint)socket.LocalEndPoint,router,previous);
                    route.Maintain(stop,ep=>
                    {
                        // Cancel and publication share this lock. Once posted, even a
                        // closing session drains the queue and disposes the listener.
                        lock (inviteResults)
                        {
                            if (stop.IsCancellationRequested) return;
                            if (socket==null) { inviteResults.Enqueue(()=>UpdateInvite(owner,ep)); return; }
                            var listener=new FriendListener(socket,ep);
                            socket=null;
                            inviteResults.Enqueue(()=>{ if (Invite(owner,listener)) gateway=route; });
                        }
                    });
                }
                catch (Exception e) when (LanLink.AdapterError(e) || e is ArgumentException or IOException or
                    InvalidOperationException or CryptographicException or HttpRequestException or XmlException or OperationCanceledException) { }
                finally
                {
                    socket?.Dispose();
                    lock (inviteResults)
                        if (!stop.IsCancellationRequested) inviteResults.Enqueue(()=>Invite(owner,null));
                }
            });
            // One that is closing still has its mapping to delete, and quitting waits for that too.
            inviteWorker=Task.WhenAll(inviteWorker ?? Task.CompletedTask,worker);
            return worker;
        }
    }

    // One TCP mapping on the selected gateway. All I/O runs on the lobby worker.
    internal sealed class InviteGateway : IDisposable
    {
        internal const int Seconds=120;
        const int MaxDocument=64*1024;
        const string Wan="urn:schemas-upnp-org:service:WAN";
        readonly IPEndPoint local;
        readonly IPAddress router;
        readonly byte[] nonce=new byte[12];
        Uri control;
        string service;
        enum Method { None, Pcp, Pmp, Igd }
        Method method;
        int outside;
        bool asked;
        static double Now => (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;
        static double Calendar => DateTime.UtcNow.Ticks/(double)TimeSpan.TicksPerSecond;
        static readonly SemaphoreSlim lease=new(1,1);
        double expires,renewBy;
        int refresh;
        internal void Refresh() => Interlocked.Exchange(ref refresh,1);
        internal static double CheckAfter(uint seconds) => Math.Min(30,seconds*.5);
        static bool Private(IPAddress ip)
        {
            var b=ip.GetAddressBytes();
            return b.Length==4 && (b[0]==10 || b[0]==172 && b[1] is >=16 and <32 || b[0]==192 && b[1]==168);
        }

        internal static bool OnNetwork(IPAddress local,IPAddress router,IPAddress mask)
        {
            if (mask==null || mask.Equals(IPAddress.Any) || !Private(local) || !Private(router) || local.Equals(router)) return false;
            uint bits=BitConverter.ToUInt32(mask.GetAddressBytes(),0);
            uint gateway=BitConverter.ToUInt32(router.GetAddressBytes(),0);
            return (gateway & ~bits)!=0 && (gateway | bits)!=uint.MaxValue &&
                ((gateway^BitConverter.ToUInt32(local.GetAddressBytes(),0)) & bits)==0;
        }

        static bool OwnRouter(IPAddress local,IPAddress router)
        {
#if HOLDFAST_ROUTER_SIMULATION
            return IPAddress.Loopback.Equals(local) && local.Equals(router);
#else
            NetworkInterface[] adapters;
            try { adapters=NetworkInterface.GetAllNetworkInterfaces(); }
            catch (Exception e) when (LanLink.AdapterError(e)) { return false; }
            foreach (var nic in adapters)
            {
                try
                {
                    if (nic.OperationalStatus!=OperationalStatus.Up) continue;
                    var props=nic.GetIPProperties();
                    foreach (var address in props.UnicastAddresses)
                        if (local.Equals(address.Address) && OnNetwork(local,router,address.IPv4Mask))
                            foreach (var gateway in props.GatewayAddresses)
                                if (router.Equals(gateway.Address)) return true;
                }
                catch (Exception e) when (LanLink.AdapterError(e)) { } // Try the next adapter.
            }
            return false;
#endif
        }

        internal IPEndPoint Endpoint { get; private set; }
        uint lifetime;
        CancellationToken cancellation;

        internal InviteGateway(IPEndPoint listener,IPAddress gateway,int previousPort=0)
        {
            if (listener.Port<1024 || !OwnRouter(listener.Address,gateway)) throw new ArgumentException("No local router");
            local=listener;
            router=gateway;
            outside=previousPort==0 ? listener.Port : previousPort;
            using var random=RandomNumberGenerator.Create();
            random.GetBytes(nonce);
        }

        // Only unicast to the chosen gateway, including SSDP. No search of the subnet.
        byte[] Exchange(byte[] request,int port=5351)
        {
            cancellation.ThrowIfCancellationRequested();
            using var socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
            socket.Bind(new IPEndPoint(local.Address,0));
            socket.Connect(router,port);
            socket.ReceiveTimeout=1100;
            socket.SendTimeout=1100;
            socket.Send(request);
            var data=new byte[port==5351 ? 1101 : 4097];
            int count=socket.Receive(data);
            if (count==data.Length) throw new InvalidDataException();
            return data.AsSpan(0,count).ToArray();
        }

        // RFC 6887 MAP. Reuse the same nonce on renewal and deletion.
        void Pcp(bool remove)
        {
            var map=new byte[60];
            map[0]=2;
            map[1]=1;
            WriteUInt32BigEndian(map.AsSpan(4),remove ? 0u : Seconds);
            local.Address.MapToIPv6().GetAddressBytes().CopyTo(map,8);
            // ANNOUNCE discovers PCP without creating a mapping. Once MAP
            // goes out, silence can mean a lost reply, never a safe fallback.
            if (!asked)
            {
                var probe=map.AsSpan(0,24).ToArray();
                probe[1]=probe[7]=0;
                var response=Exchange(probe);
                if (response.Length<24 || ReadUInt32BigEndian(response)!=0x02800000) throw new InvalidDataException();
            }
            nonce.CopyTo(map,24);
            map[36]=6;
            WriteUInt16BigEndian(map.AsSpan(40),(ushort)local.Port);
            WriteUInt16BigEndian(map.AsSpan(42),(ushort)outside);
            Endpoint?.Address.MapToIPv6().GetAddressBytes().CopyTo(map,44);
            asked=true;
            var reply=Exchange(map);
            if (reply.Length<60 || reply.Length%4!=0 || reply[0]!=2 || reply[1]!=129 ||
                !reply.AsSpan(24,12).SequenceEqual(nonce) || reply[36]!=6 || ReadUInt16BigEndian(reply.AsSpan(40))!=local.Port)
                throw new InvalidDataException();
            if (reply[3]!=0)
            {
                // A correlated refusal proves the first MAP created nothing.
                if (!remove && Endpoint==null) asked=false;
                throw new InvalidDataException();
            }
            if (remove)
            {
                if (ReadUInt32BigEndian(reply.AsSpan(4))!=0) throw new InvalidDataException();
                return;
            }
            var ip=new IPAddress(reply.AsSpan(44,16));
            Accept(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : IPAddress.None,ReadUInt16BigEndian(reply.AsSpan(42)),
                ReadUInt32BigEndian(reply.AsSpan(4)));
        }

        // RFC 6886. A zero lifetime deletes this internal port only.
        void Pmp(bool remove)
        {
            IPAddress address=null;
            if (!remove)
            {
                var result=Exchange(new byte[2]);
                if (result.Length!=12 || ReadUInt32BigEndian(result)!=0x00800000) throw new InvalidDataException();
                address=new IPAddress(result.AsSpan(8,4));
                if (!FriendInvite.Public(address)) throw new InvalidDataException();
            }
            var map=new byte[12];
            map[1]=2;
            WriteUInt16BigEndian(map.AsSpan(4),(ushort)local.Port);
            if (!remove)
            {
                WriteUInt16BigEndian(map.AsSpan(6),(ushort)outside);
                WriteUInt32BigEndian(map.AsSpan(8),Seconds);
            }
            asked=true;
            var reply=Exchange(map);
            if (reply.Length!=16 || ReadUInt16BigEndian(reply)!=0x0082 ||
                ReadUInt16BigEndian(reply.AsSpan(8))!=local.Port) throw new InvalidDataException();
            if (ReadUInt16BigEndian(reply.AsSpan(2))!=0)
            {
                if (!remove && Endpoint==null) asked=false;
                throw new InvalidDataException();
            }
            uint seconds=ReadUInt32BigEndian(reply.AsSpan(12));
            if (remove)
            {
                if (seconds!=0) throw new InvalidDataException();
                return;
            }
            Accept(address,ReadUInt16BigEndian(reply.AsSpan(10)),seconds);
        }

        void Accept(IPAddress ip,int port,uint life)
        {
            if (port==0) throw new InvalidDataException();
            var endpoint=new IPEndPoint(ip,port);
            // Refuse and remove grants that could linger for more than a day after a crash.
            if (port<1024 || !FriendInvite.Public(ip) || life is 0 or >86400)
            {
                throw new InvalidDataException();
            }
            outside=port;
            lifetime=life;
            Endpoint=endpoint;
        }

        Uri GatewayUri(Uri uri)
        {
            if (uri.Scheme!=Uri.UriSchemeHttp || uri.Host!=router.ToString() || uri.UserInfo!="" || uri.Fragment!="")
                throw new InvalidDataException();
            return uri;
        }

        XmlElement Document(HttpRequestMessage request,bool lookup=false)
        {
            // A gateway can finish its HTTP/1.0 reply before its FIN arrives.
            // ConnectionClose alone still let the next SOAP call reuse that socket.
            using var http=new HttpClient(new HttpClientHandler {
                AllowAutoRedirect=false,UseProxy=false,UseCookies=false,MaxResponseHeadersLength=8
            }) { Timeout=TimeSpan.FromSeconds(2),MaxResponseContentBufferSize=MaxDocument };
            request.Headers.ConnectionClose=true;
            using (request)
            using (var response=http.SendAsync(request,cancellation).GetAwaiter().GetResult())
            {
                bool fault=lookup && response.StatusCode==HttpStatusCode.InternalServerError;
                if (!fault) response.EnsureSuccessStatusCode();
                using var stream=response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                using var xml=XmlReader.Create(stream,new XmlReaderSettings {
                    DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxDocument
                });
                var doc=new XmlDocument { XmlResolver=null };
                doc.Load(xml);
                if (fault)
                {
                    // IGD 714 is the only positive answer that the port is unused.
                    const string soap="http://schemas.xmlsoap.org/soap/envelope/";
                    const string upnp="urn:schemas-upnp-org:control-1-0";
                    var detail=doc.DocumentElement?["Body",soap]?["Fault",soap]?["detail"];
                    if (detail?["UPnPError",upnp]?["errorCode",upnp]?.InnerText=="714") return null;
                    throw new InvalidDataException();
                }
                return doc.DocumentElement ?? throw new InvalidDataException();
            }
        }

        void Discover()
        {
            const string query="M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n";
            string reply=Encoding.ASCII.GetString(Exchange(Encoding.ASCII.GetBytes(query),1900));
            foreach (string line in reply.Split('\n'))
            {
                if (!line.StartsWith("location:",StringComparison.OrdinalIgnoreCase)) continue;
                var location=GatewayUri(new Uri(line.Substring(9).Trim(),UriKind.Absolute));
                var root=Document(new HttpRequestMessage(HttpMethod.Get,location));
                string ns=root.NamespaceURI;
                foreach (XmlElement item in root.GetElementsByTagName("service",ns))
                {
                    string type=item["serviceType",ns]?.InnerText;
                    if (type!=Wan+"IPConnection:1" && type!=Wan+"IPConnection:2" && type!=Wan+"PPPConnection:1") continue;
                    string path=item["controlURL",ns]?.InnerText;
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    control=GatewayUri(new Uri(location,path));
                    service=type;
                    return;
                }
                break;
            }
            throw new InvalidDataException();
        }

        XmlElement Call(string action,string args="")
        {
            var request=new HttpRequestMessage(HttpMethod.Post,control);
            request.Headers.Add("SOAPAction","\""+service+"#"+action+"\"");
            request.Content=new StringContent("<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" "+
                "s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:"+action+" xmlns:u=\""+service+"\">"+
                args+"</u:"+action+"></s:Body></s:Envelope>",Encoding.UTF8,"text/xml");
            var doc=Document(request,action=="GetSpecificPortMappingEntry");
            if (doc==null) return null;
            const string soap="http://schemas.xmlsoap.org/soap/envelope/";
            return doc["Body",soap]?[action+"Response",service] ?? throw new InvalidDataException();
        }

        void Igd(bool remove)
        {
            if (control==null) Discover();
            string port=$"<NewRemoteHost/><NewExternalPort>{outside}</NewExternalPort><NewProtocol>TCP</NewProtocol>";
            bool Ours(XmlElement entry) => entry?["NewInternalClient"]?.InnerText==local.Address.ToString() &&
                entry["NewInternalPort"]?.InnerText==local.Port.ToString();
            if (remove)
            {
                // A failed Add can mean someone else already owns the port.
                if (Ours(Call("GetSpecificPortMappingEntry",port))) Call("DeletePortMapping",port);
                return;
            }
            if (!IPAddress.TryParse(Call("GetExternalIPAddress")["NewExternalIPAddress"]?.InnerText,out var ip) ||
                !FriendInvite.Public(ip)) throw new InvalidDataException();
            var existing=Call("GetSpecificPortMappingEntry",port);
            if (existing!=null && (Endpoint==null || !Ours(existing))) throw new InvalidDataException();
            asked=true;
            Call("AddPortMapping",port+$"<NewInternalPort>{local.Port}</NewInternalPort><NewInternalClient>{local.Address}</NewInternalClient>"+
                $"<NewEnabled>1</NewEnabled><NewPortMappingDescription>Holdfast</NewPortMappingDescription><NewLeaseDuration>{Seconds}</NewLeaseDuration>");
            var result=Call("GetSpecificPortMappingEntry",port);
            if (!Ours(result) || !uint.TryParse(result["NewLeaseDuration"]?.InnerText,out var seconds))
                throw new InvalidDataException();
            Accept(ip,outside,seconds);
        }

        static bool Failed(Exception e) => e is IOException or InvalidDataException or SocketException or HttpRequestException
            or OperationCanceledException or XmlException or FormatException or ArgumentException;
        bool Map(Method protocol,bool remove=false)
        {
            try
            {
                double start=Now,wall=Calendar;
                method=protocol;
                switch (protocol)
                {
                    case Method.Pcp: Pcp(remove); break;
                    case Method.Pmp: Pmp(remove); break;
                    case Method.Igd: Igd(remove); break;
                    default: return false;
                }
                if (remove) return true;
                expires=start+lifetime;
                renewBy=wall+CheckAfter(lifetime);
                return expires>Now;
            }
            catch (Exception e) when (Failed(e)) { return false; }
        }

        // Called on a worker. A cancelled attempt must never publish a code, even
        // if the mapping succeeded just as the host left the lobby.
        internal bool Maintain(CancellationToken stop,Action<IPEndPoint> ready)
        {
            // One lobby per process. A replacement must not race the old worker's deletion.
            try { lease.Wait(stop); }
            catch (OperationCanceledException) { return true; }
            try
            {
                cancellation=stop;
                foreach (var protocol in new[]{Method.Pcp,Method.Pmp,Method.Igd})
                {
                    if (stop.IsCancellationRequested) return true;
                    if (Map(protocol)) break;
                    if (stop.IsCancellationRequested) return true;
                    if (asked) return false;
                }
                if (Endpoint==null) return false;
                if (stop.IsCancellationRequested) return true;
                ready(Endpoint);
                while (!stop.IsCancellationRequested)
                {
                    // Either clock can prompt renewal after sleep. Only elapsed time
                    // limits retries, so a calendar adjustment never cancels a live grant.
                    double renew=expires-lifetime+CheckAfter(lifetime);
                    while (Now<renew && Calendar<renewBy && Interlocked.Exchange(ref refresh,0)==0)
                        if (stop.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Min(1,Math.Max(0,renew-Now))))) return true;
                    if (stop.IsCancellationRequested) break;
                    var previous=Endpoint;
                    while (!Map(method))
                    {
                        if (stop.IsCancellationRequested) return true;
                        double left=expires-Now;
                        if (left<=Math.Min(6,lifetime*.2)) return false;
                        if (stop.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Min(2,left*.2)))) return true;
                    }
                    if (!stop.IsCancellationRequested && !Endpoint.Equals(previous)) ready(Endpoint);
                }
                return true;
            }
            finally
            {
                try { Dispose(); }
                finally { lease.Release(); }
            }
        }

        public void Dispose()
        {
            if (asked)
            {
                cancellation=default;
                for (int attempt=0;attempt<3;attempt++)
                    if (Map(method,true)) break;
                asked=false;
                Endpoint=null;
            }
        }
    }
}
#endif
