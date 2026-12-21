using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The same high arc and clock drive the incoming sound, impact and warning.
    public readonly struct Shell
    {
        public const float Gravity=9.81f;
        public readonly Vector3 Muzzle, Landing;
        public readonly int Side, Tick, Flight;
        internal readonly int AudioId;
        internal readonly bool HeardClose, Smoke;
        internal readonly Role Source;
        // Whether the company sees the tube fire, and the burst.
        public readonly bool Launch, Burst;
        // An adjusting round is fired alone and watched; fire for effect follows.
        public readonly bool Adjusting;
        public int Explosion => Tick+Flight;
        internal bool Hellfire => Flight==0 && Source!=Role.Drone;
        internal BlastCharge Charge => Hellfire ? BlastCharge.Hellfire : Source==Role.Drone ? BlastCharge.Rocket :
            Source==Role.Sokol ? BlastCharge.Howitzer : Profile.RocketBattery(Source) ? BlastCharge.Rocket : BlastCharge.Mortar;

        internal Shell(Vector3 muzzle,Vector3 landing,int side,int tick,int flight,bool launch,bool burst,bool adjusting,int audioId=0,
            bool heardClose=false,Role source=Role.Mortar,bool smoke=false)
        {
            Source=source; Smoke=smoke;
            Muzzle=muzzle; Landing=landing; Side=side; Tick=tick; Flight=flight;
            Launch=launch; Burst=burst; Adjusting=adjusting; HeardClose=heardClose;
            AudioId=audioId;
        }

        internal Shell Seen(bool burst,Vector3? landing=null,bool heardClose=false)
        {
            var point=landing ?? Landing;
            return new Shell(Flight==0 ? point : Muzzle,point,Side,Tick,Flight,Launch,burst,Adjusting,AudioId,heardClose,Source,Smoke);
        }

        // The vacuum arc through both ends, rising to its apex at the right time.
        public Vector3 At(float tick)
        {
            float t=Mathf.Clamp(tick-Tick,0,Flight)*Skirmish.Step, total=Flight*Skirmish.Step;
            var flat=Vector3.Lerp(Muzzle,Landing,total>0 ? t/total : 1);
            flat.y=Muzzle.y+(Landing.y-Muzzle.y)*(total>0 ? t/total : 1)+.5f*Gravity*t*(total-t);
            return flat;
        }
    }

    // Offset is the persistent error in the lay. Each round also scatters independently.
    // A direct order names a place even if no observer can see the first burst.
    internal sealed class FireMission
    {
        public Vector2 Target, Offset;
        public bool Effect, Ordered, Smoke;
        public int Serial, Rounds, Adjusted, Lost, Spotting=-1;
    }

    internal sealed partial class Person
    {
        // Kneeling at a laid mortar: the gunner at the sight, the assistant at
        // the muzzle, the ammunition bearer behind with the rounds.
        internal bool Serving => Team.Role==Role.Mortar && Team.LaidAt>=0 && !Walking;
        internal int MortarFireUntil;
    }

    internal sealed partial class Section
    {
        // The tube is laid from this tick on; packed for the march while negative.
        internal int LaidAt=-1, PackUntil, VolleySpent, VolleyReset;
        internal Vector2 MountFacing;
        internal Vector2 Baseplate, Lay;
        internal FireMission Mission;
        internal bool CanFireMortar => !HoldFire && !ForcedTarget.HasValue && (!Stealth || Mission is { Ordered:true });
        internal Vector2 OrderedPoint;
        internal int MissionOrder=-1;
        internal bool ResumeOnMission;
        // Reserve an automatic job while its radio message is still in flight.
        internal Vector2? PendingAssignment;
        internal bool SendingMission(Group g) => g.Pending && g.Issued==MissionOrder;
        internal int AvailableRounds
        {
            get
            {
                if (Profile.Battery(Role)) return Leader.Mobile ? Leader.Ammo : 0;
                int count=0;
                foreach (var p in People)
                    if (p.Mobile) count+=p.Ammo/Skirmish.RoundCost;
                return count;
            }
        }
        internal int NextMortar;

        internal void PackBattery(int tick)
        {
            LaidAt=-1;
            PackUntil=tick+Stats.PackTicks;
        }
    }

    // Where a mortar stands for the view: the company's own always, the other
    // side's while someone sees its crew.
    public readonly struct Emplacement
    {
        public readonly Vector2 Position, Lay;
        public readonly int Side, Fired;
        public readonly bool Laid;
        // The gunner can change. The two pieces still belong to their original pack slots.
        internal readonly int TubeCarrier, PlateCarrier;

        // The same authored local socket drives the tube, flight and flash.
        internal Quaternion Rotation => Quaternion.LookRotation(-Lay.World(0));
        internal Vector3 Base(Battlefield map) => Position.World(map.PhysicalHeight(Position));
        internal Vector3 Muzzle(Battlefield map) => Base(map)+Rotation*new Vector3(0,.97831f,-.42262f);

        internal Emplacement(Section crew,int fired,bool laid)
        {
            Position=crew.Baseplate; Lay=crew.Lay; Side=crew.Side; Fired=fired; Laid=laid;
            TubeCarrier=crew.People[0].Key;
            PlateCarrier=crew.People[1].Key;
        }
    }

    public sealed partial class Skirmish
    {
        internal const float MortarMinimum=70, MortarMaximum=750, MortarAccuracy=20, DangerClose=45;
        const float StationRadiusSquared=4*4;
        // Moving costs a fresh setup. A full team has 18 rounds ready before reserve refills.
        internal const int LayTicks=600, EffectRounds=6, EffectInterval=48, RoundCost=8;
        List<Shell> shells => alderView.Shells;
        int nextAudioId;
        readonly List<(int index,Section crew,FireMission mission)> inbound=new List<(int,Section,FireMission)>(32);
        // Keep the simulation and replay trajectory private, including while a warning is audible.
        sealed class ShellReports : IReadOnlyList<Shell>
        {
            readonly List<Shell> records;
            readonly int side;
            internal ShellReports(List<Shell> records,int side) { this.records=records; this.side=side; }
            public int Count => records.Count;
            public Shell this[int index]
            {
                get
                {
                    var s=records[index];
                    return s.Side==side || s.Launch && s.Burst ? s :
                        new Shell(s.Launch ? s.Muzzle : default,s.Burst ? s.Landing : default,s.Side,s.Tick,
                            s.Flight,s.Launch,s.Burst,s.Adjusting,s.AudioId,s.HeardClose,
                            s.Launch || s.Burst ? s.Source : Role.Mortar,s.Burst && s.Smoke);
                }
            }
            public IEnumerator<Shell> GetEnumerator() { for (int i=0;i<Count;i++) yield return this[i]; }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
        internal const float MortarHearing=30;
        internal IReadOnlyList<Shell> AllShells => Picture(Viewer).Shells;
        public IReadOnlyList<Shell> Shells => Picture(Viewer).Reports ??=new ShellReports(Picture(Viewer).Shells,Viewer);
        public IReadOnlyList<Emplacement> Emplacements => Picture(Viewer).Emplacements;
        internal readonly List<Emplacement> AllEmplacements=new(8);

        // Keep the short-range arc, then increase speed smoothly at 60 degrees.
        // Crossing a street must not add a second flight's worth of delay.
        internal static bool Ballistics(float range,out float speed,out float elevation,out float seconds)
        {
            speed=elevation=seconds=0;
            if (RangeError(range)!=null) return false;
            const float lowest=60*Mathf.Deg2Rad;
            float reach=range*Shell.Gravity;
            speed=Mathf.Max(62,Mathf.Sqrt(reach/Mathf.Sin(2*lowest)));
            elevation=Mathf.PI*.5f-.5f*Mathf.Asin(reach/(speed*speed));
            seconds=2*speed*Mathf.Sin(elevation)/Shell.Gravity;
            return true;
        }

        float Gauss()
        {
            float u=Mathf.Max(Roll(),1e-6f), v=Roll();
            return Mathf.Sqrt(-2*Mathf.Log(u))*Mathf.Cos(2*Mathf.PI*v);
        }

        internal Vector2? MissionPoint(Group g) => MissionDisplay(g).point;

        internal (Vector2? point,bool ordered,int lastImpact) MissionDisplay(Group g)
        {
            if (g.Side!=Viewer || !Profile.Indirect(g.Role)) return default;
            var s=Team(g);
            if (s.SendingMission(g)) return (s.OrderedPoint,true,0);
            if (s.Mission is { } active) return (active.Target,active.Ordered,0);
            // The tube can take a new order while the last salvo is still airborne.
            // Show only the original aim point, never the predicted landing.
            for (int i=inbound.Count-1;i>=0;--i)
            {
                var (index,crew,mission)=inbound[i];
                if (crew==s && mission.Serial==g.Issued && mission.Effect && mission.Rounds==0)
                    return (mission.Target,mission.Ordered,shells[index].Explosion);
            }
            return default;
        }

        static readonly string tooClose=$"Too close: {MortarMinimum:F0} m minimum";
        static string RangeError(float range) =>
            range<MortarMinimum ? tooClose : range>MortarMaximum ? "Out of range" : null;

        static string RangeError(Profile stats,float range) => range<stats.MinRange ?
            (stats.Family==Role.Mortar ? tooClose : $"Too close: {stats.MinRange:F0} m minimum") :
            range>stats.MaxRange ? "Out of range" : null;

        internal static Vector2 RocketPattern(Role role) => role switch
        {
            Role.Katyusha=>new Vector2(64,32), Role.Branik=>new Vector2(32,12), _=>Vector2.zero
        };
        internal static float PatternRadius(Role role) => RocketPattern(role).magnitude*.5f;
        static float WarningRadius(Role role) => DangerClose+PatternRadius(role);
        internal bool MissionDanger(Group g,Vector2 point) => Near(point,g.Side,WarningRadius(g.Role));

        // The outpost is an open ring. Its assigned places replace the
        // team's usual formation, and the team keeps its post while working.
        static bool InRing(Section team) =>
            team.Garrison?.Service is { Type: Works.Outpost, Lost: false } &&
            team.Leader.AtPost && team.Leader.Building==team.Garrison;

        internal string MissionError(Group g,Vector2 at)
        {
            if (!Orderable(g)) return "Unable";
            if (!Profile.Indirect(g.Role)) return "No indirect weapon";
            if (Team(g).AvailableRounds==0) return "Out of rounds";
            at=Map.Size.Clamp(at);
            if (RangeError(g.Stats,(at-g.Position).magnitude) is string error) return error;
            var s=Team(g);
            if (s.Garrison!=null && !InRing(s)) return "Leave the building first";
            return null;
        }

        // A fire mission ordered on a point. It travels by radio like any order.
        public string FireMission(Group g,Vector2 at,bool smoke=false)
        {
            var error=MissionError(g,at);
            if (error!=null) return error;
            var s=Team(g);
            if (smoke && !s.Stats.CanScreen) return "No smoke rounds";
            Call(s,Map.Size.Clamp(at),true,smoke);
            return null;
        }

        // An ordered mission is an order: it halts the team where it stands and
        // supersedes what came before. The crew's own calls on reported contacts
        // carry no order number and lapse if any order or mission overtakes them.
        void Call(Section s,Vector2 at,bool ordered,bool smoke=false)
        {
            var desk=Desk(s.Side);
            var record=desk.Units[s.Id];
            int serial=s.LastReceived;
            if (ordered)
            {
                s.OrderedPoint=at;
                serial=s.MissionOrder=IssueOrder(s,Intent.Mission,at,smoke ? "Smoke screen" : "Fire mission",Tasking.Fire);
            }
            else
            {
                s.PendingAssignment=at;
                desk.LogAt(Ticks,$"{record.Call} / Fire mission / {Location(at,s.Side)}",false);
            }
            var network=RadioFor(s.Side);
            s.NextMortar=Mathf.Max(s.NextMortar,Ticks+1);
            var payload=new LanHash(RadioEvent.Mission);
            payload.Add(serial); payload.Add(at); payload.Add(ordered); payload.Add(smoke);
            network.Send(s,Supported(s),payload,() =>
            {
                if (!ordered)
                {
                    s.PendingAssignment=null;
                    if (record.Issued!=serial || s.LastReceived!=serial || s.Holding || !s.CanFireMortar || s.Mission!=null ||
                        !s.Leader.Mobile || s.AvailableRounds==0) return;
                }
                else
                {
                    bool ring=InRing(s);
                    if (!ReceiveOrder(s,record,serial,network,s.AvailableRounds>0 && (s.Garrison==null || ring))) return;
                    // IssueOrder clears an old designated target. Only release the hold that
                    // preceded this mission, never a newer fire order received during transit.
                    if (s.ResumeOnMission) s.DirectFire(Ticks);
                    s.Destination=s.Leader.BrakePoint(Map.Routes);
                    s.Heading=Vector2.zero;
                    foreach (var p in s.People)
                    {
                        if (!p.Mobile) continue;
                        if (ring) p.Hold(Map,s.Garrison,serial);
                        else p.Accept(Map,s.Stats.Human ? p.Position : s.Destination,serial);
                    }
                }
                // The mission order stores the range ring's centre in Destination.
                // Only a march can move the crew clear of that firing position.
                var origin=s.LaidAt<0 ? s.Position : s.Baseplate;
                float range=(at-origin).magnitude;
                if (RangeError(s.Stats,range) is string error &&
                    (!ordered || s.LaidAt<0 || (origin-record.Destination).sqrMagnitude>StationRadiusSquared))
                {
                    if (!ordered) return;
                    s.Respond(error,OrderReply.Refused);
                    network.Report(s,Supported(s));
                    return;
                }
                // A map pin is a known location. Only contact reports carry
                // a large error shared by the whole volley.
                float uncertainty=ordered ? 1+.001f*range : 7+.006f*range;
                float angle=Roll()*Mathf.PI*2;
                bool immediate=smoke || Profile.Battery(s.Role);
                s.Mission=new FireMission { Target=at, Ordered=ordered, Serial=serial, Smoke=smoke,
                    Effect=immediate, Rounds=!immediate ? 0 : s.Role==Role.Mortar ? 3 : s.Stats.MissionRounds,
                    Offset=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*uncertainty*(.7f+Roll()*.8f) };
                s.Respond(s.CanFireMortar ? "Copy: fire mission" : s.HoldFire ?
                    "Fire mission paused / holding fire" : "Fire mission paused / direct target",OrderReply.Acknowledged);
                network.Report(s,Supported(s));
            });
        }

        void MortarStep()
        {
            if (AllEmplacements.Count!=0)
            {
                foreach (var (_,picture) in pictures) picture.Emplacements.Clear();
                AllEmplacements.Clear();
            }
            for (int i=shells.Count-1;i>=0;--i)
            {
                if (Ticks-shells[i].Explosion<=80) continue;
                foreach (var (_,picture) in pictures) picture.Shells.RemoveAt(i);
                ShiftInbound(i);
            }
            for (int i=inbound.Count-1;i>=0;--i)
            {
                var (index,crew,mission)=inbound[i];
                var round=shells[index];
                // Match the normal-speed audio cue. Keep the 14-tick dive active through impact.
                int remaining=round.Explosion-Ticks;
                if (!round.Smoke)
                {
                    int warning=Profile.Battery(round.Source) ? 120 : 32;
                    if (remaining==Mathf.Min(warning,round.Flight-1)) Incoming(round,false);
                    if (remaining==12) Incoming(round,true);
                }
                if (Ticks<round.Explosion) continue;
                bool adjust=crew.Mission==mission && !round.Smoke &&
                    (round.Adjusting || round.Source is Role.Sokol or Role.Badger);
                bool aerial=ResolveBurst(index,adjust);
                if (adjust && crew.Mission==mission)
                {
                    if (round.Adjusting) Spot(crew,mission,round,aerial);
                    else if (Observed(crew,round.Landing.Ground(),aerial))
                    {
                        mission.Offset*=.35f;
                        ++mission.Adjusted;
                    }
                }
                inbound.RemoveAt(i);
            }
            foreach (var roster in rosters)
            {
                bool reportsReady=false;
                foreach (var s in roster)
                    if (s.Role==Role.Mortar) Mortar(s,ref reportsReady);
                    else if (Profile.Battery(s.Role)) Battery(s,ref reportsReady);
                    else if (s.Role==Role.Drone) Dive(s);
            }
        }

        bool ResolveBurst(int index,bool adjust=false)
        {
            var round=shells[index];
            var at=round.Landing.Ground();
            var landing=ShellLanding(at,out var building,out var hull);
            // Without a picture, an AI crew can still observe the public surface.
            var surface=hull==null && !Map.CraterTileAt(at) ? landing : ShellLanding(at,out _,launch:true);
            var report=surface;
            bool survey=hull==null && building==null && surface.y!=landing.y && landing.y==Map.CollisionFloor(at);
            foreach (var (side,picture) in pictures)
            {
                // A blind mission still shows its burst. Its height must not
                // disclose a hidden chassis or resurrect a roof lost in flight.
                var point=landing;
                if (survey) point.y=Map.SurveyFloor(at,side);
                if (hull!=null && hull.Team.Side!=side && !Visible(hull,side,record:false) &&
                    !(round.Hellfire && round.Side==side && AirSees(Of(side),hull)))
                    point=surface;
                if (round.Side==side) report=point;
                bool spotted=round.Side==side || SeenBlast(point+Vector3.up,side) ||
                    AirObserves(side,at,point.y+1);
                picture.Shells[index]=picture.Shells[index].Seen(spotted,point,!spotted && Near(at,side,MortarHearing));
            }
            if (round.Smoke)
            {
                Map.AddSmoke(landing,Ticks,round.Side);
                return false;
            }
            // Use the firing side's reported height before the burst changes cover or crew.
            bool aerial=adjust && AirObserves(round.Side,at,report.y+1);
            // Only the hull actually struck takes the penetrating hit. The wreck
            // can still shield nearby troops from the blast.
            if (round.Flight==0 && hull!=null)
                hull.Wound(false,Ticks,round.Hellfire ? Profile.Durability(hull.Team.Role) : 7);
            Burst(landing,building,round.Charge,round.Source==Role.Drone ? hull : null);
            return aerial;
        }

        void ShiftInbound(int removed)
        {
            for (int j=0;j<inbound.Count;j++)
                if (inbound[j].index>removed) inbound[j]=(inbound[j].index-1,inbound[j].crew,inbound[j].mission);
        }

        internal static (float aft,float height,float length,float elevation) BatteryMount(Role role) => role switch
        {
            Role.Badger=>(.44f,3.45f,1.55f,65f),
            Role.Sokol=>(1.65f,3.08f,4.4f,35f),
            Role.Branik=>(1.48f,3.55f,2.7f,35f),
            Role.Katyusha=>(1.65f,3.62f,4.25f,35f),
            _=>throw new System.ArgumentOutOfRangeException(nameof(role))
        };

        internal static Vector2 RailOffset(Role role,int slot) => role switch
        {
            Role.Katyusha=>new Vector2((slot%8-3.5f)*.285f,slot>=8 ? .19f : -.19f),
            Role.Branik=>new Vector2((slot-1.5f)*.46f,0), _=>Vector2.zero
        };

        internal static Vector3 BatteryMuzzle(Person p,Battlefield map,Vector2 bearing)
        {
            var (aft,height,length,elevation)=BatteryMount(p.Team.Role);
            float angle=elevation*Mathf.Deg2Rad;
            float cos=Mathf.Cos(angle), sin=Mathf.Sin(angle);
            // After spending a rocket the remaining count indexes the just-emptied rail.
            var rail=RailOffset(p.Team.Role,p.Ammo);
            float reach=length*cos-rail.y*sin;
            return (p.Position-p.Facing*aft+bearing*reach+Vector2.Perpendicular(bearing)*rail.x)
                .World(map.Natural(p.Position)+.026f+height+length*sin+rail.y*cos);
        }

        void FindMission(Section s,ref bool reportsReady)
        {
            if (s.Holding || s.PendingAssignment.HasValue || s.AvailableRounds==0 ||
                Desk(s.Side).Units[s.Id].Issued!=s.LastReceived) return;
            if (!Profile.Battery(s.Role)) s.NextMortar=Ticks+40+s.Id%7;
            if (MortarTarget(s,out var point,reportsReady)) Call(s,point,false);
            reportsReady=true;
        }

        bool ClearMission(Section s,FireMission mission,Vector2 aim,Vector2 landing)
        {
            if (mission.Ordered) return true;
            float radius=WarningRadius(s.Role);
            if (!Near(mission.Target,s.Side,radius,aim.Equals(mission.Target) ? null : aim,landing)) return true;
            Radio(s,"Cancelled, friendlies nearby",false);
            s.Mission=null;
            s.NextMortar=Ticks+200;
            return false;
        }

        static Vector2 ScreenPoint(Vector2 at,Vector2 bearing,int left,int count) =>
            at+Vector2.Perpendicular(bearing)*((count+1)*.5f-left)*6;

        // Keep the plotted sweep intact. Only individual round error grows
        // with range, with a residual laying error even on the shortest mission.
        internal static float BatterySpread(float at320,float range) => at320*(.5f+range/640);

        void Battery(Section s,ref bool reportsReady)
        {
            if (s.Safe || s.Isolated || s.Party>=0) return;
            var p=s.Leader;
            if (!p.Mobile || p.CrewLost) { s.Mission=null; s.LaidAt=-1; return; }
            if (p.TravelPending || Ticks<s.PackUntil || !s.CanFireMortar ||
                s.MissionOrder>s.LastReceived && s.SendingMission(Desk(s.Side).Units[s.Id])) return;
            var mission=s.Mission;
            if (mission==null)
            {
                // Stagger report checks without making a ready gun appear to reload.
                if (Ticks<s.NextMortar || (Ticks+s.Id)%40!=0) return;
                s.Baseplate=p.Position;
                FindMission(s,ref reportsReady);
                return;
            }
            var line=mission.Target-p.Position;
            float range=line.magnitude;
            if (RangeError(s.Stats,range) is string error)
            {
                Radio(s,error,false);
                s.Mission=null;
                return;
            }
            var bearing=line.normalized;
            // Measure from the original deployment. Small corrections cannot
            // walk the arc around the vehicle without packing up.
            if (s.LaidAt>=0 && ((s.Baseplate-p.Position).sqrMagnitude>.01f ||
                Vector2.Angle(s.MountFacing,bearing)>(s.Role==Role.Badger ? 90 : 25)))
            {
                s.PackBattery(Ticks);
                return;
            }
            if (s.LaidAt<0)
            {
                s.Baseplate=p.Position;
                s.MountFacing=bearing;
                s.LaidAt=Ticks+s.Stats.SetTicks;
            }
            s.Lay=bearing;
            int count=s.Stats.MissionRounds;
            // Only consecutive rounds of the same screen get the fast drill. Retargeting waits the full interval.
            const int badgerInterval=48;
            int advance=mission.Smoke && mission.Rounds<count ? badgerInterval/2 : 0;
            if (Ticks<s.LaidAt || Ticks+advance<s.NextMortar) return;
            if (p.Ammo==0) { s.Mission=null; Radio(s,"Out of rounds",true); return; }

            if (Ticks>=s.VolleyReset) s.VolleySpent=0;
            mission.Rounds=Mathf.Min(mission.Rounds,Mathf.Min(count-s.VolleySpent,p.Ammo));
            bool rockets=Profile.RocketBattery(s.Role);
            var aim=mission.Target+mission.Offset;
            Vector2 landing;
            if (mission.Smoke) landing=ScreenPoint(mission.Target,bearing,mission.Rounds,count);
            else if (rockets)
            {
                // Branik leaves gaps between pairs. Katyusha sweeps back across the far row.
                int slot=s.VolleySpent, half=count/2;
                var pattern=RocketPattern(s.Role);
                int lane=slot<half ? slot : count-1-slot;
                float across=s.Role==Role.Branik ? (slot switch { 0=>-3,1=>1,2=>-1,_=>3 })*pattern.x/8 :
                    ((lane+.5f)/half-.5f)*pattern.x;
                float along=(slot<half ? -1 : 1)*pattern.y/4;
                float scatter=BatterySpread(1.5f,range);
                landing=aim+Vector2.Perpendicular(bearing)*(across+Gauss()*scatter)+bearing*(along+Gauss()*scatter);
            }
            else
            {
                float spread=BatterySpread(mission.Adjusted>0 ? (s.Role==Role.Sokol ? 2.6f : 4) : 7,range);
                landing=aim+bearing*(spread*Gauss())+Vector2.Perpendicular(bearing)*(.65f*spread*Gauss());
            }
            landing=Map.Size.Clamp(landing);
            if (!ClearMission(s,mission,aim,landing)) return;
            --p.Ammo;
            p.MortarFireUntil=Ticks+Person.FireGestureTicks;
            Witnesses shown=default;
            foreach (var (side,picture) in pictures)
                if (side==s.Side || Visible(p,side)) shown.Add(side);
            float angle=BatteryMount(s.Role).elevation*Mathf.Deg2Rad;
            float seconds=Mathf.Max(6.2f,Mathf.Sqrt(2*range*Mathf.Tan(angle)/Shell.Gravity));
            QueueShell(s,mission,BatteryMuzzle(p,Map,bearing),landing,Mathf.RoundToInt(seconds/Step),shown);

            // The chassis owns the firing cycle. Retargeting and resupply cannot reset it.
            ++s.VolleySpent;
            bool end=s.VolleySpent==count;
            int delay=rockets ? (s.Role==Role.Branik && s.VolleySpent==2 ? 60 : 12) : s.Role==Role.Sokol ? 90 : badgerInterval;
            s.VolleyReset=Ticks+(s.Role==Role.Katyusha ? 150 : rockets ? 95 : s.Role==Role.Sokol ? 50 : 35)*Production.TicksPerSecond;
            s.NextMortar=end ? s.VolleyReset : Ticks+p.Crew.Reload(delay);
            if (--mission.Rounds>0 && !end && p.Ammo>0) return;
            mission.Rounds=0;
            s.Mission=null;
            if (mission.Smoke) s.PackBattery(Ticks);
            Radio(s,p.Ammo==0 ? "Out of rounds" : "Last round away",p.Ammo==0);
        }

        void Mortar(Section s,ref bool reportsReady)
        {
            if (s.Safe || s.Isolated || s.Party>=0) return;
            Person gunner=null;
            int crew=0, tubeUntil=0;
            bool marching=false;
            foreach (var p in s.People)
            {
                // The tube finishes its recoil even if the gunner goes down.
                tubeUntil=Mathf.Max(tubeUntil,p.MortarFireUntil);
                if (!p.Mobile) continue;
                ++crew;
                gunner??=p;
                // Walking to the tube or an assigned ring post is not a march.
                marching=s.Garrison==null && p.Walking && p.Duty!=Duty.SeekingShelter &&
                    (s.LaidAt<0 || (p.Destination-s.Baseplate).sqrMagnitude>StationRadiusSquared);
                if (marching) break;
            }
            if (gunner==null) { s.Mission=null; s.LaidAt=-1; return; }
            if (marching || s.Garrison!=null && !InRing(s))
            {
                // March order: the tube comes off the baseplate and the mission ends.
                s.LaidAt=-1;
                s.Mission=null;
                return;
            }
            if (s.LaidAt<0)
            {
                s.Baseplate=gunner.Position+gunner.Facing*.9f;
                var enemy=Map.Outward(s.Side,s.Baseplate);
                s.Lay=enemy.sqrMagnitude>1 ? enemy.normalized : gunner.Facing;
                // Fewer hands, slower drill.
                s.LaidAt=Ticks+LayTicks*3/Mathf.Max(1,Mathf.Min(3,crew));
                Stations(s);
            }
            bool laid=Ticks>=s.LaidAt;
            Witnesses shown=default;
            Emplacement Pose() => new Emplacement(s,tubeUntil,laid);
            void RefreshPose()
            {
                AllEmplacements[^1]=Pose();
                foreach (var (side,picture) in pictures)
                    if (shown.Includes(side)) picture.Emplacements[^1]=AllEmplacements[^1];
            }
            AllEmplacements.Add(Pose());
            foreach (var (side,picture) in pictures)
            {
                if (side!=s.Side && !Visible(gunner,side)) continue;
                shown.Add(side);
                picture.Emplacements.Add(AllEmplacements[^1]);
            }
            if (!laid || !s.CanFireMortar || Ticks<s.NextMortar) return;
            // Silence the previous salvo only until delivery, not until the reply comes back.
            if (s.MissionOrder>s.LastReceived && s.SendingMission(Desk(s.Side).Units[s.Id])) return;
            if (s.Mission==null)
            {
                FindMission(s,ref reportsReady);
                return;
            }
            var mission=s.Mission;
            if (mission.Spotting>=0) return;
            var aim=mission.Target+mission.Offset;
            var line=aim-s.Baseplate;
            // Set the flight time before scatter. A miss can land
            // outside the range ring even when the target was in reach.
            float range=Mathf.Clamp(line.magnitude,MortarMinimum,MortarMaximum);
            if (!Ballistics(range,out _,out _,out float seconds))
            {
                Radio(s,"Target out of range",false);
                s.Mission=null;
                return;
            }
            var bearing=line.normalized;
            float swing=Vector2.Angle(s.Lay,bearing);
            if (swing>3)
            {
                // Past the bipod's few degrees of traverse the crew shifts the
                // legs and re-lays the sight.
                s.Lay=bearing;
                RefreshPose();
                s.NextMortar=Ticks+30+(int)(swing*1.5f);
                Stations(s);
                return;
            }
            Person bearer=null;
            foreach (var p in s.People)
                if (p.Mobile && p.Ammo>=RoundCost && (bearer==null || p.Ammo>bearer.Ammo)) bearer=p;
            if (bearer==null)
            {
                Radio(s,"Out of rounds",true);
                s.Mission=null;
                s.NextMortar=Ticks+400;
                return;
            }
            // Without a spotter, spread individual shots around the pin
            // instead of moving the whole group to the next street.
            float spread=2+.004f*range;
            if (mission.Ordered && mission.Adjusted==0) spread*=1.5f;
            float along=spread*Gauss(), across=.5f*spread*Gauss();
            var landing=Map.Size.Clamp(mission.Smoke ? ScreenPoint(mission.Target,bearing,mission.Rounds,3) :
                aim+bearing*along+Vector2.Perpendicular(bearing)*across);
            if (!ClearMission(s,mission,aim,landing)) return;
            bearer.Ammo-=RoundCost;
            int flight=Mathf.RoundToInt(seconds/Step);
            tubeUntil=gunner.MortarFireUntil=Ticks+Person.FireGestureTicks;
            RefreshPose();
            var muzzle=AllEmplacements[^1].Muzzle(Map);
            var round=QueueShell(s,mission,muzzle,landing,flight,shown);
            if (!mission.Effect)
            {
                mission.Spotting=round.Explosion;
                Radio(s,mission.Adjusted+mission.Lost==0 ? "Shot, over" : "Shot",false);
                return;
            }
            if (--mission.Rounds>0) { Reload(s); return; }
            Radio(s,"Last round away",false);
            s.Mission=null;
            s.NextMortar=Ticks+200;
        }

        internal Shell QueueShell(Section s,FireMission mission,Vector3 muzzle,Vector2 landing,int flight,
            bool shown,bool residentShown)
        {
            Witnesses witnesses=default;
            if (shown) witnesses.Add(1);
            if (residentShown) witnesses.Add(-1);
            return QueueShell(s,mission,muzzle,landing,flight,witnesses);
        }

        Shell QueueShell(Section s,FireMission mission,Vector3 muzzle,Vector2 landing,int flight,Witnesses shown)
        {
            var point=ShellLanding(landing,out _,launch:true);
            int audioId=++nextAudioId;
            foreach (var (side,picture) in pictures)
                picture.Shells.Add(new Shell(muzzle,point,s.Side,Ticks,flight,
                    shown.Includes(side),false,!mission.Effect,audioId,source:s.Role,smoke:mission.Smoke));
            inbound.Add((shells.Count-1,s,mission));
            return shells[^1];
        }

        // The crew takes its places around the tube, facing along the lay.
        void Stations(Section s)
        {
            // A new traverse must not walk the crew out of its outpost.
            if (s.Garrison!=null) return;
            var across=Vector2.Perpendicular(s.Lay);
            int rank=0;
            foreach (var p in s.People)
            {
                if (!p.Mobile) continue;
                var spot=s.Baseplate+(rank==0 ? -s.Lay*.8f+across*.5f : rank==1 ? -s.Lay*.3f-across*.8f :
                    -s.Lay*(2.2f+.9f*(rank-2))-across*1.4f);
                ++rank;
                if (Map.Routes.Free(spot,Travel.Foot) && Map.Routes.OpenSegment(p.Position,spot,Travel.Foot))
                    p.Accept(Map,spot,p.LastOrder);
                p.Facing=s.Lay;
            }
        }

        void Radio(Section s,string text,bool urgent)
        {
            var desk=Desk(s.Side);
            desk.LogAt(Ticks,$"{desk.Units[s.Id].Call} / {text}",urgent);
        }

        void Reload(Section s) => s.NextMortar=Ticks+EffectInterval+(int)(Roll()*12);

        // A spotted round inside the target area starts fire for effect.
        void Spot(Section s,FireMission mission,in Shell round,bool aerial)
        {
            mission.Spotting=-1;
            var at=round.Landing.Ground();
            Reload(s);
            if (!Observed(s,at,aerial))
            {
                // A second blind ranging shot gives no new information about
                // a player-picked point. Automatic reports still need confirmation.
                bool watching=Observed(s,mission.Target);
                if (watching) mission.Offset*=.4f;
                if (mission.Ordered)
                {
                    Effect(s,mission,watching ? "Target in sight, fire for effect" : "Fire for effect, unobserved");
                    return;
                }
                if (watching && mission.Adjusted<5)
                {
                    ++mission.Adjusted;
                    Radio(s,"Lost",false);
                    return;
                }
                if (++mission.Lost<2) { Radio(s,"Lost, repeat",false); return; }
                Radio(s,"Lost, mission cancelled",false);
                s.Mission=null;
                return;
            }
            ++mission.Adjusted;
            // Limit the observed correction to the error in the lay. Chasing
            // one round's random scatter would shift the entire salvo.
            float miss=(at-mission.Target).magnitude;
            var correction=Vector2.ClampMagnitude(mission.Offset,miss)*(.9f+.2f*Roll())+new Vector2(Gauss(),Gauss());
            mission.Offset-=correction;
            var line=(mission.Target-s.Baseplate).normalized;
            string call=Correction(-Vector2.Dot(correction,line),Vector2.Dot(correction,Vector2.Perpendicular(line)));
            if (miss<=MortarAccuracy || mission.Adjusted>=6) Effect(s,mission,call+", fire for effect");
            else Radio(s,call,false);
        }

        static string Correction(float add,float right)
        {
            int range=Mathf.RoundToInt(add/5)*5, side=Mathf.RoundToInt(right/5)*5;
            string text=range>0 ? $"Add {range}" : range<0 ? $"Drop {-range}" : "";
            if (side!=0) text+=(text.Length>0 ? ", " : "")+(side>0 ? $"right {side}" : $"left {-side}");
            return text.Length>0 ? text : "On target";
        }

        void Effect(Section s,FireMission mission,string text)
        {
            mission.Effect=true;
            mission.Rounds=EffectRounds;
            Radio(s,text,true);
        }

        bool Observed(Section s,Vector2 at,bool? aerial=null)
        {
            // A target without a burst uses the same two-metre mark as the ground observers.
            if (aerial ?? AirObserves(s.Side,at,Map.Elevation(at)+2)) return true;
            foreach (var team in Teams(s.Side))
            {
                if (team.Isolated || team.Safe) continue;
                foreach (var p in team.People)
                {
                    if (!p.Mobile) continue;
                    if (new Look(p,Ticks,true).Sees(Map,at,2)) return true;
                }
            }
            return false;
        }

        // Check a correction and the scattered impact against the same set of friendlies.
        bool Near(Vector2 at,int side,float radius,Vector2? correction=null,Vector2? landing=null)
        {
            float radiusSquared=radius*radius;
            foreach (var team in Teams(side))
            {
                if (team.Isolated || team.Safe) continue;
                foreach (var p in team.People)
                {
                    if (!p.Mobile) continue;
                    if (DistanceSquared(p.Position,at)<radiusSquared ||
                        correction is Vector2 aim && DistanceSquared(p.Position,aim)<radiusSquared ||
                        landing is Vector2 hit && DistanceSquared(p.Position,hit)<DangerClose*DangerClose) return true;
                }
            }
            return false;
        }

        internal Vector3 ShellLanding(Vector2 at,out Structure building,bool launch=false) =>
            ShellLanding(at,out building,out _,launch);

        Vector3 ShellLanding(Vector2 at,out Structure building,out Person hull,bool launch=false)
        {
            // Keep the chosen ground point. A surviving pitch can project beyond
            // the wall, or leave a hole over the room before the whole roof goes.
            var nearby=Map.ShotCandidates(at,at);
            float ground=launch ? Map.ImpactFloor(at) : Map.CollisionFloor(at), top=Mathf.Max(ground,Map.WallTop(at));
            building=null;
            hull=null;
            foreach (var b in nearby)
            {
                if ((at-b.Center).sqrMagnitude>ShotPath.PoseRadiusSquared(b)) continue;
                top=Mathf.Max(top,Map.Natural(b.Center)+b.Height+1);
                // A nest or ruin can catch a shell on its rim but leave the deck open.
                if (!b.Collapsed && OpenPosition(b) &&
                    (building==null || b.Id<building.Id) && b.Contains(at)) building=b;
            }
            // A passing vehicle can catch the descending round. Never aim the
            // visible launch at a chassis that may be hidden or long gone.
            var hulls=launch ? null : ShotHulls(at,at);
            if (hulls is { Count:>0 }) top=Mathf.Max(top,ground+10);
            if (top>ground)
            {
                var hit=ShotPath.Toss(Map,at.World(top),at.World(ground),default,nearby,hulls,verticalToFloor:true);
                // Laid sandbags report a ground contact above the terrain endpoint.
                if (hit.Hull || hit.Wall!=null || hit.Ground && hit.Point.y>ground+.001f)
                {
                    building=hit.Wall is { Collapsed:false } ? hit.Wall : null;
                    hull=hit.Contact;
                    return hit.Point;
                }
            }
            if (building==null) return at.World(ground);
            return at.World(Map.SightBase(at,building)+building.Floor);
        }

        static bool AutomaticContact(in Sighting c) =>
            !Profile.Armored(c.Shape) && c.Shape is not (Role.Medic or Role.Ambulance);

        const int ClusterRadius=15;
        readonly Dictionary<Vector2Int,int> mortarCells=new();
        readonly List<(int key,Vector2 position,int age,int next,float score)> mortarReports=new();

        // The first ready crew on each side indexes the reports in command-post order.
        void IndexMortarReports(int side)
        {
            mortarCells.Clear();
            mortarReports.Clear();
            foreach (var c in Desk(side).Contacts.Values)
            {
                int age=Ticks-c.At;
                if (age>400 || !AutomaticContact(c)) continue;
                // At age 400 a report can win but no longer boosts a neighbor.
                int head=0;
                if (age<400)
                {
                    var cell=Vector2Int.FloorToInt(c.Position/ClusterRadius);
                    mortarCells.TryGetValue(cell,out head);
                    mortarCells[cell]=mortarReports.Count+1;
                }
                mortarReports.Add((c.Key,c.Position,age,head,0));
            }
        }

        // Only the cluster score is shared. Range, friendlies and missions can differ for the next crew.
        internal bool MortarTarget(Section s,out Vector2 point,bool reportsReady=false)
        {
            if (!reportsReady) IndexMortarReports(s.Side);
            point=default;
            if (mortarReports.Count==0) return false;
            float minimum=s.Stats.MinRange+5, maximum=s.Stats.MaxRange-20;
            float threshold=Profile.Battery(s.Role) ? (s.Role==Role.Katyusha ? 2.5f : 1.5f) : 0;
            float warning=WarningRadius(s.Role);
            float best=0;
            for (int i=0;i<mortarReports.Count;i++)
            {
                var c=mortarReports[i];
                float range=(c.position-s.Baseplate).magnitude;
                if (range<minimum || range>maximum) continue;
                float score=c.score;
                // Even the oldest eligible report starts above zero. Add each neighbor in grid order.
                if (score==0)
                {
                    score=1-c.age/600f;
                    var center=Vector2Int.FloorToInt(c.position/ClusterRadius);
                    for (int y=center.y-1;y<=center.y+1;y++)
                    for (int x=center.x-1;x<=center.x+1;x++)
                    {
                        if (!mortarCells.TryGetValue(new Vector2Int(x,y),out int link)) continue;
                        while (link!=0)
                        {
                            var other=mortarReports[link-1];
                            if (other.key!=c.key && DistanceSquared(other.position,c.position)<ClusterRadius*ClusterRadius) score+=1;
                            link=other.next;
                        }
                    }
                    c.score=score;
                    mortarReports[i]=c;
                }
                if (score<=best || score<threshold || Near(c.position,s.Side,warning)) continue;
                bool taken=false;
                foreach (var team in Teams(s.Side))
                {
                    if (team==s || !Profile.Indirect(team.Role)) continue;
                    var record=Desk(team.Side).Units[team.Id];
                    var assigned=team.SendingMission(record) ? team.OrderedPoint : team.Mission?.Target ?? team.PendingAssignment;
                    if (!assigned.HasValue) continue;
                    float separation=s.Role==Role.Katyusha || team.Role==Role.Katyusha ?
                        PatternRadius(s.Role)+PatternRadius(team.Role) : 30;
                    if (DistanceSquared(assigned.Value,c.position)<separation*separation) { taken=true; break; }
                }
                if (taken) continue;
                best=score;
                point=c.position;
            }
            return best>0;
        }

        void Incoming(in Shell round,bool react)
        {
            var at=round.Landing.Ground();
            var area=Nearby(at,22);
            bool warnSheltered=!react && Profile.Battery(round.Source);
            for (int y=area.yMin;y<area.yMax;y++)
            for (int x=area.xMin;x<area.xMax;x++)
            for (var p=sectors[y*Columns+x];p!=null;p=p.NextInSector)
            {
                if (p.Team.Isolated || !p.Mobile) continue;
                bool exposed=p.Team.Stats.Human && (!p.Inside || p.AtPost && p.Building.Model is "Outpost" or "MGNest");
                if (!exposed && !warnSheltered) continue;
                float d=DistanceSquared(p.Position,at);
                if (d>22*22) continue;
                if (!react) Desk(p.Team.Side).Incoming(p.Team,Ticks);
                else if (Roll()<.65f)
                {
                    if (p.Inside) p.DuckForGrenade(Ticks,round.Explosion);
                    else p.Dive(Map,at,Ticks,this);
                }
            }
        }

        // A round bursting at a point with no tube behind it, for the checks.
        internal Vector3 Detonate(Vector2 at,BlastCharge charge=null)
        {
            var landing=ShellLanding(at,out var building);
            Burst(landing,building,charge ?? BlastCharge.Mortar);
            return landing;
        }

        void Burst(Vector3 landing,Structure building,BlastCharge charge,Person struck=null)
        {
            var at=landing.Ground();
            if (building!=null) Damage(building,charge==BlastCharge.Hellfire ? .24f :
                charge==BlastCharge.Howitzer ? .20f : charge==BlastCharge.Rocket ? .05f : .14f,landing);
            else DamageFreight(at);
            Explode(charge,landing,building,struck);
        }
    }
}
