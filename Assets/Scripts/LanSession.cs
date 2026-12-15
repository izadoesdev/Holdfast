using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    internal enum LanStage { Idle, Browse, Waiting, Connecting, Ready, Loading, Playing, Failed }

    // One clock and one ordered stream of decisions. Both peers run the same
    // fixed-step battle. A guest never applies an order speculatively.
    internal sealed class LanSession : IDisposable
    {
        enum Packet : byte { Hello, Setup, Ready, Start, Loaded, Play, Frame, Ack, Ask, Commit, Clock, Ping }
        const uint Protocol=LanLink.Protocol;
        static void Identify(BinaryWriter writer)
        {
            writer.Write(Protocol);
            writer.Write(Application.version);
        }

        void CheckPartner(BinaryReader reader)
        {
            if (reader.ReadUInt32()!=Protocol || reader.ReadString()!=Application.version)
                throw new InvalidDataException();
        }

        const int Hz=(int)(1f/Skirmish.Step);
        LanLink link,listener;
        bool greeted, loaded, partnerLoaded;
        int seed, lastSent, confirmed, nextCheck;
        double changed, received, sent;
        Skirmish game;
        internal LanStage Stage { get; private set; }
        internal bool Hosting { get; private set; }
        internal bool Guest { get; private set; }
        internal bool Active => Stage==LanStage.Playing;
        internal bool NeedsBuild => Stage==LanStage.Loading && !loaded;
        internal bool Behind => Active && Hosting && game.Ticks-confirmed>=Hz;
        internal string Address { get; private set; }="";
        internal string LocalAddress { get; private set; }="";
        internal string[] Found => link?.Found ?? Array.Empty<string>();
        internal string Status { get; private set; }="";
        internal string Summary { get; private set; }="";
        internal District Map { get; private set; }
        internal MatchRules Rules { get; private set; }
        internal int Seed => seed;
        internal bool Paused { get; private set; }
        internal float Speed { get; private set; }=1;
        internal event System.Action<string> Feedback;
        internal int Confirmed => confirmed;
        static double Now => Time.realtimeSinceStartupAsDouble;

        void Set(LanStage stage,string status)
        {
            Stage=stage;
            Status=status;
            changed=Now;
        }

        public void Dispose()
        {
            listener?.Dispose();
            listener=null;
            link?.Dispose();
            link=null;
            game=null;
            Hosting=Guest=greeted=loaded=partnerLoaded=Paused=false;
            Speed=1;
            Summary="";
            lastSent=confirmed=0;
            nextCheck=Hz;
            Set(LanStage.Idle,"");
        }

        void Fail(string message)
        {
            Dispose();
            Set(LanStage.Failed,message);
        }

        void Setup(District map,MatchRules rules)
        {
            Map=map;
            Rules=rules;
            Summary=Vale.Title(map)+" / "+MatchRules.Title(rules.Mode)+" / "+rules.Rival;
        }

        internal void Browse()
        {
            Dispose();
            if (!LanLink.Supported) { Fail("LAN requires the desktop game"); return; }
            link=new LanLink();
            link.Browse();
            LocalAddress=LanLink.LocalAddress;
            Set(LanStage.Browse,"Choose a game or type its address");
        }

        internal void ConfigureHost()
        {
            Dispose();
            Hosting=true;
        }

        internal void Host(District map,MatchRules rules,int port=LanLink.Port)
        {
            ConfigureHost();
            Setup(map,rules);
            seed=Environment.TickCount;
            listener=new LanLink();
            listener.Host(port);
            listener.Advertise(new LanOffer(Environment.MachineName,1,false));
            LocalAddress=LanLink.LocalAddress;
            Set(LanStage.Waiting,"Waiting for a second player");
        }

        internal void Edit(Keyboard keyboard)
        {
            if (Stage!=LanStage.Browse) return;
            if (keyboard.backspaceKey.wasPressedThisFrame && Address.Length>0) Address=Address.Substring(0,Address.Length-1);
            if (keyboard.deleteKey.wasPressedThisFrame) Address="";
            if (keyboard.vKey.wasPressedThisFrame && (keyboard.ctrlKey.isPressed || keyboard.leftMetaKey.isPressed))
            {
                var text=GUIUtility.systemCopyBuffer?.Trim();
                if (ValidAddress(text)) Address=text;
                else Status="Paste an IPv4 address";
            }
            if (Address.Length>=15) return;
            for (int i=0;i<10;i++)
                if (keyboard[i==0 ? Key.Digit0 : Key.Digit1+i-1].wasPressedThisFrame ||
                    keyboard[Key.Numpad0+i].wasPressedThisFrame)
                { Address+=(char)('0'+i); return; }
            if (keyboard.periodKey.wasPressedThisFrame || keyboard.numpadPeriodKey.wasPressedThisFrame) Address+=".";
        }

        static bool ValidAddress(string address)
        {
            if (string.IsNullOrEmpty(address) || address.Length>15) return false;
            var parts=address.Split('.');
            if (parts.Length!=4) return false;
            foreach (var part in parts)
                if (!byte.TryParse(part,out byte value) || value.ToString()!=part) return false;
            return true;
        }

        internal void Join(string address,int port=LanLink.Port)
        {
            if (!ValidAddress(address)) { Status="Type the host's IPv4 address"; return; }
            Dispose();
            Guest=true;
            Address=address;
            link=new LanLink();
            link.Join(address,port);
            Set(LanStage.Connecting,"Connecting to "+address);
        }

        void Send(Packet type,System.Action<BinaryWriter> body=null)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write((byte)type);
            body?.Invoke(writer);
            if (link==null || !link.Send(stream.ToArray())) { Fail("Lost connection to the other player"); return; }
            sent=Now;
        }

        internal void Start(bool paused)
        {
            if (!Hosting || Stage!=LanStage.Ready) return;
            Paused=paused;
            listener.Advertise(new LanOffer(Environment.MachineName,0,true));
            Set(LanStage.Loading,"Preparing the field");
            Send(Packet.Start,w=>w.Write(paused));
        }

        internal void Loaded(Skirmish match)
        {
            game=match;
            loaded=true;
            Status="Waiting for the other player to load";
            if (Guest) Send(Packet.Loaded,w=>w.Write(game.LanFingerprint()));
            else TryStart();
        }

        uint firstHash;

        void TryStart()
        {
            if (!loaded || !partnerLoaded) return;
            if (game.LanFingerprint()!=firstHash) { Fail("Different starting maps / check both builds"); return; }
            Set(LanStage.Playing,"Connected");
            Send(Packet.Play);
        }

        internal void Clock(bool pause,float speed)
        {
            if (!Active) return;
            if (Hosting) { Paused=pause; Speed=speed; }
            Send(Packet.Clock,w=>{ w.Write(pause); w.Write(speed); });
        }

        internal Receipt Submit(BattleOrder order)
        {
            if (!Active) return new Receipt { Error="Waiting for the other player" };
            if (Guest)
            {
                Send(Packet.Ask,w=>order.Write(w,game));
                return Active ? new Receipt { Pending=true } : new Receipt { Error=Status };
            }
            return Commit(order,false);
        }

        Receipt Commit(BattleOrder order,bool fromGuest)
        {
            Send(Packet.Commit,w=>{ w.Write(game.Ticks); w.Write(fromGuest); order.Write(w,game); });
            return Active ? order.Apply(game) : new Receipt { Error=Status };
        }

        // Every order is bracketed by clock frames on the same TCP stream.
        // Limit host lead by acknowledgments so a slow guest cannot accumulate
        // minutes of catch-up, even at fast forward. Never skip a simulation tick.
        internal void Publish()
        {
            if (!Hosting || !Active || lastSent==game.Ticks) return;
            lastSent=game.Ticks;
            bool check=lastSent>=nextCheck || game.Winner!=0;
            if (check) nextCheck=lastSent+Hz;
            Send(Packet.Frame,w=>{
                w.Write(lastSent);
                w.Write(check);
                if (check) w.Write(game.LanFingerprint());
            });
        }

        internal void Poll()
        {
            if (listener!=null)
            {
                listener.Poll();
                if (listener.Error!=null) { Fail(listener.Error); return; }
                if (link==null && (link=listener.Accept())!=null)
                    listener.Advertise(new LanOffer(Environment.MachineName,0,false));
            }
            if (link==null) return;
            link.Poll();
            if (Active && game.Winner!=0) return;
            if (!string.IsNullOrEmpty(link.Error)) { Fail(link.Error); return; }
            if (Stage==LanStage.Browse) return;
            if (!link.Connected)
            {
                if (greeted || Stage==LanStage.Connecting && Now-changed>8) Fail("Cannot reach the other player");
                return;
            }
            if (!greeted)
            {
                greeted=true;
                received=Now;
                if (Guest) Send(Packet.Hello,Identify);
            }
            try
            {
                while (link!=null && link.Receive(out var packet))
                {
                    received=Now;
                    using var stream=new MemoryStream(packet,false);
                    using var r=new BinaryReader(stream);
                    Handle((Packet)r.ReadByte(),r);
                    if (stream.Position!=stream.Length) throw new InvalidDataException();
                    if (Active && game.Winner!=0) break;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or OverflowException)
            { Fail("Check Updates on both computers and use the same game version."); }
            if (link==null || Active && game.Winner!=0) return;
            if (Now-received>(Stage==LanStage.Loading ? 120 : 15)) { Fail("Connection timed out"); return; }
            if (Now-sent>2) Send(Packet.Ping);
        }

        void Handle(Packet type,BinaryReader r)
        {
            switch (type)
            {
                case Packet.Ping: return;
                case Packet.Hello when Hosting && Stage==LanStage.Waiting:
                    CheckPartner(r);
                    Set(LanStage.Connecting,"Checking game settings");
                    Send(Packet.Setup,w=>{
                        Identify(w);
                        w.Write((byte)Map); w.Write((byte)Rules.Mode); w.Write((byte)Rules.Rival);
                        w.Write(Rules.Minutes); w.Write(Rules.Supplies); w.Write(Rules.TownTarget); w.Write(seed);
                    });
                    return;
                case Packet.Setup when Guest && Stage==LanStage.Connecting:
                    CheckPartner(r);
                    var map=(District)r.ReadByte();
                    var mode=(BattleMode)r.ReadByte();
                    var difficulty=(Difficulty)r.ReadByte();
                    int minutes=r.ReadInt32(), supplies=r.ReadInt32(), target=r.ReadInt32();
                    seed=r.ReadInt32();
                    if ((uint)map>=FieldGame.DistrictCount || mode>BattleMode.TownControl || difficulty>Difficulty.Veteran ||
                        minutes<5 || minutes>30 || supplies<100 || supplies>300) throw new InvalidDataException();
                    var rules=new MatchRules(mode,minutes,supplies,difficulty,target);
                    if (rules.TownTarget!=target) throw new InvalidDataException();
                    Setup(map,rules);
                    Set(LanStage.Ready,"Connected / waiting for the host");
                    Send(Packet.Ready);
                    return;
                case Packet.Ready when Hosting && Stage==LanStage.Connecting:
                    Set(LanStage.Ready,"Second player connected");
                    return;
                case Packet.Start when Guest && Stage==LanStage.Ready:
                    Paused=r.ReadBoolean();
                    Set(LanStage.Loading,"Preparing the field");
                    return;
                case Packet.Loaded when Hosting && Stage==LanStage.Loading && !partnerLoaded:
                    firstHash=r.ReadUInt32();
                    partnerLoaded=true;
                    TryStart();
                    return;
                case Packet.Play when Guest && Stage==LanStage.Loading && loaded:
                    Set(LanStage.Playing,"Connected");
                    return;
                case Packet.Frame when Active && Guest:
                    int until=r.ReadInt32();
                    if (until<=game.Ticks || until-game.Ticks>Hz*2) throw new InvalidDataException();
                    bool checkedFrame=r.ReadBoolean();
                    uint expected=checkedFrame ? r.ReadUInt32() : 0;
                    while (game.Ticks<until && game.Winner==0) game.Tick();
                    if (game.Ticks!=until || checkedFrame && game.LanFingerprint()!=expected)
                    {
                        Fail("Battles fell out of sync / use matching builds");
                        return;
                    }
                    confirmed=until;
                    if (game.Winner==0) Send(Packet.Ack,w=>w.Write(until));
                    return;
                case Packet.Ack when Active && Hosting:
                    int ack=r.ReadInt32();
                    if (ack<=confirmed || ack>lastSent) throw new InvalidDataException();
                    confirmed=ack;
                    return;
                case Packet.Clock when Active:
                    bool paused=r.ReadBoolean();
                    float speed=r.ReadSingle();
                    if (!(speed is .5f or 1f or 2f or 3f or 4f)) throw new InvalidDataException();
                    if (Hosting) Clock(paused,speed);
                    else { Paused=paused; Speed=speed; }
                    return;
                case Packet.Ask when Active && Hosting:
                    Commit(BattleOrder.Read(r,game),true);
                    return;
                case Packet.Commit when Active && Guest:
                    if (game.Ticks!=r.ReadInt32()) throw new InvalidDataException();
                    bool mine=r.ReadBoolean();
                    var order=BattleOrder.Read(r,game);
                    var result=order.Apply(game);
                    if (mine) Feedback?.Invoke(result.Error ?? "Order confirmed");
                    return;
                default: throw new InvalidDataException();
            }
        }
    }
}
