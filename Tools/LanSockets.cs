// Standalone real TCP/UDP exercise. From the checkout root in zsh:
// sdk=/Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/Resources/Scripting/DotNetSdk
// roslyn=("$sdk"/sdk/10.*/Roslyn/bincore)
// refs=()
// for f in "$sdk"/packs/Microsoft.NETCore.App.Ref/10.*/ref/net10.0/*.dll; do refs+=("-r:$f"); done
// mkdir -p Logs/LanSockets
// "$sdk/dotnet" "$roslyn/csc.dll" -nologo -langversion:9 -nostdlib+ -optimize+ "${refs[@]}" -out:Logs/LanSockets/LanSockets.dll Assets/Scripts/{LanLink,LanSession,Simulation/MatchRules}.cs Tools/LanSockets.cs &&
// "$sdk/dotnet" exec --runtimeconfig "$roslyn/csc.runtimeconfig.json" Logs/LanSockets/LanSockets.dll
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Siltline
{
    // Only the Unity simulation is replaced. The hash depends on each tick,
    // every decision's order and side, the seed, the rules and AI ownership.
    public enum District { Alder, Frostmill }
    static class Vale { internal static string Title(District map) => map.ToString(); }
    static class Town { internal const int Short=2400, Medium=3600, Standard=4500, Long=5400; }
    sealed class Force
    {
        internal int Bases => 1;
        internal (bool Lost,int Id)[] Sites => throw new NotSupportedException();
    }
    struct Receipt { internal bool Pending; internal string Error; }

    sealed class Skirmish
    {
        internal const float Step=.05f;
        internal int Ticks, Computer;
        internal int Winner => 0;
        uint hash;
        internal Skirmish(LanSession lan)
        {
            hash=(uint)lan.Seed;
            Mix(lan.Rules.Minutes); Mix(lan.Rules.Supplies); Mix(lan.Rules.Versus ? 1 : 0); Mix((int)lan.Rules.AlderFaction);
        }
        internal void Mix(int value) => hash=unchecked((hash^(uint)value)*16777619u);
        internal void Tick() { Mix(++Ticks); Mix(Computer); }
        internal uint LanFingerprint() => hash;
        internal void Handover(int side) { Computer=side; Mix(side); }
        internal void Reclaim(int side) { Computer=0; Mix(-side); }
    }

    struct BattleOrder
    {
        internal int Side, Value;
        internal void Write(BinaryWriter w,Skirmish game) { w.Write(Side); w.Write(Value); }
        internal static BattleOrder Read(BinaryReader r,Skirmish game)
        {
            var order=new BattleOrder { Side=r.ReadInt32(), Value=r.ReadInt32() };
            if (order.Side is not (1 or -1) || order.Value<0) throw new InvalidDataException();
            return order;
        }
        internal Receipt Apply(Skirmish game)
        {
            game.Mix(Side); game.Mix(Value);
            return default;
        }
    }

    // Test-only access to each client's real stream, below the trusted UI.
    internal sealed partial class LanSession
    {
        internal long Traffic => link.BytesSent+link.BytesReceived;
        internal void Inject(int side,int value,bool trailing=false)
        {
            new BattleOrder { Side=side, Value=value }.Write(Begin(Packet.Ask),game);
            if (trailing) writer.Write((byte)0);
            if (!link.Send(Payload)) throw new IOException("Injection failed");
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

        static void Lobby()
        {
            var rules=new MatchRules(BattleMode.Holdout,5);
            Host.Host(District.Alder,rules,port);
            using var browser=new LanSession("test");
            browser.Browse(port);
            void Browse() { browser.Poll(); Pump(); }
            int Index() => Array.IndexOf(browser.Found,Address);
            Until(()=>Index()>=0,"discovery",Browse);
            var offer=browser.Offer(Index());
            Require(offer.Compatible && !offer.Battle && offer.Open==3 && offer.Name==Host.Seats[0].Name,"advertisement");
            using var old=new LanSession("old");
            old.Join(Address,port);
            Until(()=>old.Stage==LanStage.Failed,"version",()=>{ old.Poll(); Pump(); });
            Require(old.Status.Contains("version"),"version rejection");
            Join(1); Join(2); Join(3);
            Host.Kick(2);
            Until(()=>!Host.Seats[2].Connected && players[2].Stage==LanStage.Failed,"kick");
            Require(players[2].Status.Contains("removed"),"kick message");
            Join(2);
            players[1].RequestSide(-1);
            Until(()=>players.All(p=>p.Versus && p.Seats[1].Side==-1),"guest side request");
            Host.SetSide(0,-1); Host.SetSide(2,-1); Host.SetSide(3,-1);
            Require(Host.StartBlocker.Contains("company"),"empty company");
            Host.SetSide(0,1); Host.SetSide(2,1); Host.SetSide(3,1);
            Until(()=>players.All(p=>p.Revision==Host.Revision),"side assignment");
            Ready();
            int revision=Host.Revision;
            players[3].SetReady(true); // A response already in flight for the old settings.
            Host.Configure(District.Frostmill,new MatchRules(BattleMode.TownControl,10,200,Difficulty.Regular,Town.Short,alderFaction:Faction.Frontier));
            Host.Start(false);
            Require(!Host.NeedsBuild && Host.Revision==revision+1 && Host.StartBlocker!=null,"blocked start");
            Until(()=>players.All(p=>p.Revision==Host.Revision && p.Seats.Skip(1).All(s=>!s.Ready)),"reset guests");
            Require(players.All(p=>p.Rules.AlderFaction==Faction.Frontier),"faction propagation");
            Require(players.All(p=>p.Map==Host.Map && p.Rules.Equals(Host.Rules)),"settings");
            Ready();
            Host.Start(true);
            Until(()=>players.All(p=>p.Active && p.Paused),"start");
            players[2].Clock(false,4);
            Until(()=>players.All(p=>!p.Paused && p.Speed==4),"shared clock");
            Until(()=>browser.Offer(Index()).Battle,"battle advertisement",Browse);
            Console.WriteLine("PASS discovery, version, 4 seats, kick, sides, settings, stale readiness, start and clock");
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
                if (Host.Behind) return;
                Game.Tick();
                Host.Publish();
            });
            Aligned();
        }

        static void Rejoin(int i)
        {
            var p=players[i];
            p.Browse(port);
            p.Join(Address,port);
            Until(()=>p.Stage==LanStage.Loading && !p.NeedsBuild,"rebuild");
            int start=Game.Ticks;
            Until(()=>Game.Ticks>=start+45,"no stall while rebuilding",()=>{
                for (int j=0;j<4;j++) if (j!=i) Update(j);
                Require(!Host.Behind,"rejoiner stalled host");
                Game.Tick();
                if (Game.Ticks%7==0) Host.Submit(new BattleOrder { Value=Game.Ticks });
                Host.Publish();
            });
            Until(()=>p.Active,"replay");
            Require(p.LocalSeat==i && Host.Seats[i].Ready,"token reclaim");
            Aligned();
        }

        static void Recover()
        {
            players[1].Dispose();
            Until(()=>!Host.Seats[1].Connected && players[3].HandoverTick>=0,"handover");
            Require(Host.HandoverTick==players[2].HandoverTick && Game.Computer==-1 &&
                notices[3].Last().EndsWith(" left"),"handover tick and notice");
            Continue(200);
            using var stranger=new LanSession("test");
            stranger.Join(Address,port);
            Until(()=>stranger.Stage==LanStage.Failed,"stranger",()=>{ stranger.Poll(); Pump(); });
            Require(stranger.Status.Contains("already started"),"no ticket");
            using var probe=new TcpClient(Address,port);
            Rejoin(1);
            Require(games.All(g=>g.Computer==0) && replayMax<=256,"reclaim");
            Console.WriteLine($"PASS continuation, AI handover, token-only rejoin, replay and reclaim (max {replayMax} replay ticks/call)");
        }

        static void Backpressure()
        {
            int start=Game.Ticks;
            void SlowGuest()
            {
                Update(0); Update(1); Update(3);
                players[2].Poll(); // Still answering pings but not consuming simulation ticks.
                if (!Host.Behind && Host.Seats[2].Connected) { Game.Tick(); Host.Publish(); }
            }
            Until(()=>Host.Behind,"slowest guest",SlowGuest);
            Require(Game.Ticks-start==20,"host passed one second of unconfirmed ticks");
            Until(()=>!Host.Seats[2].Connected,"stalled guest timeout",SlowGuest,20000);
            Until(()=>players[2].Stage==LanStage.Failed,"timeout notice");
            Require(players[2].Status.Contains("timed out") && !Host.Behind,"timeout recovery");
            Continue(30);
            Rejoin(2);
            Console.WriteLine("PASS slowest guest blocks at 20 ticks, times out despite pongs, and rejoins");
        }

        static void Measure()
        {
            const int ticks=2400;
            int target=Game.Ticks+ticks, lead=0, frame=0, behind=0;
            var steps=new List<int>(ticks*(players.Length-1));
            var start=players.Select(p=>p.Traffic).ToArray();
            var clock=Stopwatch.StartNew();
            int carry=0;
            double stopped=0;
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            while (Game.Ticks<target)
            {
                Update(0);
                bool blocked=Host.Behind;
                double began=clock.Elapsed.TotalMilliseconds;
                if (blocked) behind++;
                else
                {
                    carry+=80;
                    while (carry>=60 && Game.Ticks<target) { Game.Tick(); carry-=60; }
                    if (frame%120==0) Host.Submit(new BattleOrder { Value=frame });
                    Host.Publish();
                }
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
                if (blocked) stopped+=clock.Elapsed.TotalMilliseconds-began;
                Require(clock.Elapsed.TotalSeconds<45,"test duration");
            }
            Aligned();
            double seconds=clock.Elapsed.TotalSeconds;
            allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
            steps.Sort();
            Console.WriteLine($"{ticks} ticks at 4x over {seconds:F2}s, 60 Hz, guest 3 stalls six frames every 8s");
            Console.WriteLine($"host and guests together allocated {(double)allocated/frame:F1} B/frame on the test thread");
            Console.WriteLine($"max lead {lead} ticks, Behind {behind} frames ({stopped:F1} ms), Advance max {steps.Last()} p99 {steps[(int)(.99*steps.Count)]}");
            for (int i=1;i<4;i++)
                Console.WriteLine($"guest {i}: RTT {Host.Seats[i].PingMs} ms, {(players[i].Traffic-start[i])/seconds:F0} B/s (TCP payload + framing, both directions)");
            Require(lead<=21 && steps.Last()<=8,"pacing");
        }

        static void Main()
        {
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
