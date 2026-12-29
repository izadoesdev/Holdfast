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
        internal readonly int AudioId,TubeIndex;
        internal readonly bool HeardClose, Smoke;
        internal readonly Role Source;
        // Whether the company sees the tube fire, and the burst.
        public readonly bool Launch, Burst;
        // An adjusting round is fired alone and watched; fire for effect follows.
        public readonly bool Adjusting;
        public int Explosion => Tick+Flight;
        internal bool Hellfire => Flight==0 && Source!=Role.Drone;
        internal BlastCharge Charge => Hellfire ? BlastCharge.Hellfire : ChargeFor(Source);
        internal static BlastCharge ChargeFor(Role role) => role switch
        {
            Role.Drone=>BlastCharge.Drone, Role.Sokol=>BlastCharge.Howitzer, Role.Katyusha=>BlastCharge.Rocket,
            Role.Branik or Role.Himars=>BlastCharge.HeavyRocket, Role.TOS1A=>BlastCharge.Thermobaric, _=>BlastCharge.Mortar
        };

        internal Shell(Vector3 muzzle,Vector3 landing,int side,int tick,int flight,bool launch,bool burst,bool adjusting,int audioId=0,
            bool heardClose=false,Role source=Role.Mortar,bool smoke=false,int tubeIndex=-1)
        {
            Source=source; Smoke=smoke; TubeIndex=tubeIndex;
            Muzzle=muzzle; Landing=landing; Side=side; Tick=tick; Flight=flight;
            Launch=launch; Burst=burst; Adjusting=adjusting; HeardClose=heardClose;
            AudioId=audioId;
        }

        internal Shell Seen(bool burst,Vector3? landing=null,bool heardClose=false)
        {
            var point=landing ?? Landing;
            return new Shell(Flight==0 ? point : Muzzle,point,Side,Tick,Flight,Launch,burst,Adjusting,AudioId,heardClose,Source,Smoke,TubeIndex);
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
        internal bool Serving => Team.Stats.FootMortar && Team.LaidAt>=0 && !Walking;
        internal int MortarFireUntil;
        // On the way out of a house, or waiting for the stairs to clear.
        internal bool GoingOut => Inside && (exiting || leaving);
    }

    internal sealed partial class Section
    {
        // The tube is laid from this tick on; packed for the march while negative.
        internal int LaidAt=-1, PackUntil, VolleySpent, VolleyReset;
        internal Vector2 MountFacing;
        internal Vector2 Baseplate, Lay;
        // Registered is the last HE mission of a gun that can be corrected. Its observers' work stays with it.
        internal FireMission Mission, Registered;
        internal string MissionPause => HoldFire ? "Holding fire" : ForcedTarget.HasValue ? "Direct target" :
            Stealth && Mission is not { Ordered:true } ? "Stealth" :
            Vehicle!=null && Leader.WeaponHeld(VehicleMount.Main) ? "Gun switched off" : null;
        internal bool CanFireMortar => MissionPause==null;
        // A crew can lay an accepted mission during a reload, but cannot take a new one.
        internal int GunReadyAt => !CanFireMortar ? int.MaxValue : Mission==null ? Mathf.Max(PackUntil,NextMortar) : PackUntil;
        internal static bool GunReady(bool moving,int clearAt,int tick) => !moving && tick>=clearAt;
        internal Vector2 OrderedPoint;
        internal int MissionOrder=-1;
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
        internal readonly Faction Equipment;
        internal static string Model(Faction army) => Profile.National("Mortar",army);

        internal static string Tube(Faction army) => Model(army)+"Tube";

        static readonly Dictionary<Faction,Vector3> exits=new();
        internal static Vector3 Exit(Faction army)
        {
            if (exits.TryGetValue(army,out var tip)) return tip;
            string name=Tube(army);
            tip=RuleData.Place(RuleData.Model(name).transform.Find(name+"_Emitter"));
            exits.Add(army,tip);
            return tip;
        }

        // The same authored local socket drives the tube, flight and flash.
        internal Quaternion Rotation => BattleMath.LookRotation(-Lay.World(0));
        internal Vector3 Base(Battlefield map) => Position.World(map.PhysicalHeight(Position));
        internal Vector3 Muzzle(Battlefield map) => Base(map)+Rotation*Exit(Equipment);

        internal Emplacement(Section crew,int fired,bool laid)
        {
            Position=crew.Baseplate; Lay=crew.Lay; Side=crew.Side; Fired=fired; Laid=laid;
            Equipment=crew.Equipment;
            TubeCarrier=crew.People[0].Key;
            PlateCarrier=crew.People[1].Key;
        }
    }

    public sealed partial class Skirmish
    {
        internal const float MortarMinimum=17, MortarMaximum=872, MortarAccuracy=20, DangerClose=45;
        const float StationRadiusSquared=4*4;
        // Moving costs a fresh setup. A full team has 18 rounds ready before reserve refills.
        internal const int LayTicks=600, EffectRounds=6, EffectInterval=48, RoundCost=8;
        internal List<Shell> shells => alderView.Shells;
        internal int nextAudioId;
        internal readonly List<(int index,Section crew,FireMission mission,Person gunner)> inbound=new(32);
        // Keep the simulation and replay trajectory private, including while a warning is audible.
        sealed class ShellReports : IReadOnlyList<Shell>
        {
            readonly List<Shell> records;
            readonly Skirmish game;
            readonly int side;
            internal ShellReports(List<Shell> records,Skirmish game,int side) { this.records=records; this.game=game; this.side=side; }
            public int Count => records.Count;
            public Shell this[int index]
            {
                get
                {
                    var s=records[index];
                    return !game.Hostile(s.Side,side) || s.Launch && s.Burst ? s :
                        new Shell(s.Launch ? s.Muzzle : default,s.Burst ? s.Landing : default,s.Side,s.Tick,
                            s.Flight,s.Launch,s.Burst,s.Adjusting,s.AudioId,s.HeardClose,
                            s.Launch || s.Burst ? s.Source : Role.Mortar,s.Burst && s.Smoke,s.Launch ? s.TubeIndex : -1);
                }
            }
            public IEnumerator<Shell> GetEnumerator() { for (int i=0;i<Count;i++) yield return this[i]; }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
        // Calibrate the anonymous effect to its original quiet reach. This is not a physical blast level.
        internal const float MortarHearing=30;
        static readonly float MortarDb=Laws.QuietDb+Laws.DetectionDb+
            Laws.FreeFieldLoss(MortarHearing*MortarHearing*Person.FootScale*Person.FootScale);
        internal IReadOnlyList<Shell> AllShells => Picture(Viewer).Shells;
        public IReadOnlyList<Shell> Shells => Picture(Viewer).Reports ??=new ShellReports(Picture(Viewer).Shells,this,Viewer);
        public IReadOnlyList<Emplacement> Emplacements => Picture(Viewer).Emplacements;
        internal readonly List<Emplacement> AllEmplacements=new(8);

        internal static bool Ballistics(Faction equipment,float range,out float speed,out float elevation,out float seconds)
        {
            speed=elevation=seconds=0;
            if (RangeError(Profile.Roster[(int)Role.Mortar],equipment,range)!=null) return false;
            seconds=MortarFlight(range,out speed,out elevation);
            return true;
        }

        // Keep the short-range arc, then increase speed smoothly at 60 degrees.
        // Crossing a street must not add a second flight's worth of delay.
        static float MortarFlight(float range,out float speed,out float elevation)
        {
            const float lowest=60*Mathf.Deg2Rad;
            float reach=range*Shell.Gravity;
            speed=Mathf.Max(62,Mathf.Sqrt(reach/BattleMath.Sin(2*lowest)));
            elevation=Mathf.PI*.5f-.5f*BattleMath.Asin(reach/(speed*speed));
            return 2*speed*BattleMath.Sin(elevation)/Shell.Gravity;
        }

        static float Gauss(Person p)
        {
            float u=Mathf.Max(p.Roll(),1e-6f), v=p.Roll();
            return Mathf.Sqrt(-2*BattleMath.Log(u))*BattleMath.Cos(2*Mathf.PI*v);
        }

        internal Vector2? MissionPoint(Group g) => MissionDisplay(g).point;

        internal (Vector2? point,bool ordered,int lastImpact,int firstImpact) MissionDisplay(Group g)
        {
            if (g.Side!=Viewer || !Profile.Indirect(g.Role)) return default;
            var s=Team(g);
            if (s.SendingMission(g)) return (s.OrderedPoint,true,0,0);
            if (s.Mission is { } active) return (active.Target,active.Ordered,0,FirstImpact(active));
            // The tube can take a new order while the last salvo is still airborne.
            // Show only the original aim point, never the predicted landing.
            for (int i=inbound.Count-1;i>=0;--i)
            {
                var (index,crew,mission,_)=inbound[i];
                if (crew==s && mission.Serial==g.Issued && mission.Effect && mission.Rounds==0)
                    return (mission.Target,mission.Ordered,shells[index].Explosion,FirstImpact(mission));
            }
            return default;
        }

        // When the next round of this mission comes down. Zero with none in the air.
        int FirstImpact(FireMission mission)
        {
            int first=0;
            foreach (var (index,_,fired,_) in inbound)
                if (fired==mission && (first==0 || shells[index].Explosion<first)) first=shells[index].Explosion;
            return first;
        }

        static string RangeError(Profile stats,Faction equipment,float range)
        {
            var (min,max)=stats.RangeFor(equipment);
            return range<min ? $"Too close: {min:F0} m minimum" : range>max ? "Out of range" : null;
        }

        internal static Laws.Barrage Barrage(Role role,Faction equipment,float range,bool known,int adjusted)
        {
            var limits=Profile.Roster[(int)role].RangeFor(equipment);
            return new Laws.Barrage(role,Mathf.Clamp(range,limits.min,limits.max),known,adjusted);
        }

        internal readonly struct FirePlan
        {
            internal readonly Role Gun;
            readonly Faction equipment;
            readonly float range;
            internal readonly bool Known;
            internal FirePlan(Battlefield map,Role role,Faction equipment,float range,Vector2 target,bool ordered)
            {
                Gun=role; this.equipment=equipment; this.range=range;
                Known=IsKnown(map,target,ordered);
            }

            internal static bool IsKnown(Battlefield map,Vector2 at,bool ordered) =>
                ordered || map?.StructureAt(at) is { BuiltBy:0 };
            internal bool SameShot(in FirePlan other) => Gun==other.Gun && equipment==other.equipment &&
                range==other.range && Known==other.Known;
            internal bool Ranging => Gun==Role.Mortar;
            internal int Flight => BatteryFlightTicks(Gun,range);
            internal int FirstImpact(bool deployed,int message) =>
                message+(deployed && Ranging ? 0 : Profile.Roster[(int)Gun].SetTicks)+Flight;
            internal Laws.Barrage Spread(int adjusted=0) => Barrage(Gun,equipment,range,Known,adjusted);
            internal int Interval(int spent) => Ranging ? EffectInterval+ReloadVariation/2 : BatteryInterval(Gun,equipment,spent);
            internal int Rounds => Profile.Roster[(int)Gun].MissionRounds;
            internal int Cycle
            {
                get
                {
                    int ticks=MissionPauseTicks(Gun)+(Ranging ? Flight+Interval(0) : 0);
                    for (int i=1;i<Rounds;i++) ticks+=Interval(i);
                    return ticks;
                }
            }

            internal const int RangingLimit=6, ReloadVariation=12;
            internal enum Reply { Repeat, Cancel, Effect }
            internal static Reply AfterRound(bool known,int lost,int adjusted,float? miss)
            {
                if (miss.HasValue) return miss<=MortarAccuracy || adjusted>=RangingLimit ? Reply.Effect : Reply.Repeat;
                return known ? Reply.Effect : lost<2 ? Reply.Repeat : Reply.Cancel;
            }
            internal static Vector2 Correction(Vector2 offset,float miss,float roll,Vector2 error) =>
                Vector2.ClampMagnitude(offset,miss)*(.9f+.2f*roll)+error;
        }

        internal bool MissionDanger(Group g,Vector2 point,bool ordered=true) => Endangers(point,g.Side,
            new FirePlan(Map,g.Role,g.Equipment,Vector2.Distance(g.Position,point),point,ordered).Spread().Radius);

        // Splinters thin out with the square of the distance, and walls or a trench keep most of them out. To somebody behind
        // them a round much nearer is as harmless as one at DangerClose to somebody in the street.
        internal static float SafeDistance(BlastPath cover) => DangerClose*Mathf.Sqrt(BlastExposure(cover,1));

        // Could a heavy round there hurt any of our people? The crew, the computer and the warning before the player fires all ask this.
        bool Endangers(Vector2 at,int side,float pattern=0)
        {
            float widest=DangerClose+pattern;
            // Whoever is to storm a place counts as being there.
            foreach (var plan in assaults)
                if (!Hostile(plan.Runners.Side,side) && DistanceSquared(plan.Target.Center,at)<widest*widest) return true;
            var impact=at.World(Map.ImpactFloor(at));
            foreach (var team in Allies(side))
            {
                if (team.Isolated || team.Safe) continue;
                foreach (var p in team.People)
                {
                    float gap=DistanceSquared(p.Position,at);
                    if (!p.Mobile || gap>=widest*widest) continue;
                    var room=p.Inside ? p.Building : null;
                    // Whoever is on the way out has left his cover by the time the round is down.
                    if (!team.Stats.Human || p.TravelPending || p.GoingOut) return true;
                    float safe=SafeDistance(FragmentCover(p,room,impact))+pattern;
                    if (gap<safe*safe) return true;
                }
            }
            return false;
        }

        // The outpost is an open ring. Its assigned places replace the
        // team's usual formation, and the team keeps its post while working.
        static bool InRing(Section team) =>
            team.Garrison?.Service is { Plan: { Ring:true }, Lost: false } &&
            team.Leader.AtPost && team.Leader.Building==team.Garrison;

        internal string MissionError(Group g,Vector2 at)
        {
            if (!Orderable(g,allowDisabled:true)) return "Unable";
            if (!Profile.Indirect(g.Role)) return "No indirect weapon";
            if (Team(g).AvailableRounds==0) return "Out of rounds";
            at=Map.Size.Clamp(at);
            if (!OffRange(g,at) || !g.Disabled && Approach(g,Drive(at),false)) return null;
            return RangeError(g.Stats,g.Equipment,(at-g.Position).magnitude) ?? NoWay;
        }

        // It has to move before it can hit this place: too far, too near, or out of a house first.
        internal bool OffRange(Group g,Vector2 at) =>
            RangeError(g.Stats,g.Equipment,(at-g.Position).magnitude)!=null || Team(g).Garrison!=null && !InRing(Team(g));

        static FieldTrip Drive(Vector2 at,bool smoke=false) => new() { Shells=true, Smoke=smoke, At=at };

        // A fire mission ordered on a point. It travels by radio like any order.
        public string FireMission(Group g,Vector2 at,bool smoke=false)
        {
            var error=MissionError(g,at);
            if (error!=null) return error;
            var s=Team(g);
            if (smoke && !s.Stats.CanScreen) return "No smoke rounds";
            at=Map.Size.Clamp(at);
            if (OffRange(g,at)) Approach(g,Drive(at,smoke),true);
            else Call(s,at,true,smoke);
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
                serial=s.MissionOrder=IssueOrder(s,Intent.Mission,at,smoke ? "Smoke screen" : "Fire mission",Tasking.Fire,
                    kind:smoke ? DeskUpdate.Smoke : DeskUpdate.FireMission);
            }
            else
            {
                s.PendingAssignment=at;
                desk.LogAt(Ticks,DeskUpdate.FireMission,$"{record.Call} / Fire mission / {Location(at,s.Side)}",false,unit:record.Id);
            }
            // Keep the reporting eye on this point during radio delivery, before the gun's first roll call.
            if (!smoke && Planner(s.Company)!=null)
                foreach (var report in desk.Contacts.Values)
                    if (report.Position==at && !report.ByEar && desk.IsContact(report,Ticks))
                        foreach (var crew in desk.Units)
                            if (crew.Scouting && crew.Call==report.Source) WatchMark(Team(crew),at);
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
                if (RangeError(s.Stats,s.Equipment,range) is string error &&
                    (!ordered || s.LaidAt<0 || (origin-record.Destination).sqrMagnitude>StationRadiusSquared))
                {
                    if (!ordered) return;
                    s.Respond(error,OrderReply.Refused);
                    network.Report(s,Supported(s));
                    return;
                }
                var plan=new FirePlan(Map,s.Role,s.Equipment,range,at,ordered);
                var spread=plan.Spread();
                float angle=s.Leader.Roll()*Mathf.PI*2;
                float distance=spread.Offset*Mathf.Sqrt(-2*BattleMath.Log(Mathf.Max(s.Leader.Roll(),1e-6f)));
                var offset=new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*distance;
                bool immediate=smoke || !plan.Ranging;
                // A gun that has not moved keeps its correction for another salvo on the same ground, even while
                // the last one is still in the air.
                bool again=!smoke && s.LaidAt>=0 && s.Registered!=null &&
                    DistanceSquared(s.Registered.Target,at)<=MortarAccuracy*MortarAccuracy;
                var mission=again ? s.Registered : new FireMission { Offset=offset };
                mission.Target=at; mission.Ordered=ordered; mission.Serial=serial; mission.Smoke=smoke; mission.Effect=immediate;
                mission.Rounds=!immediate ? 0 : plan.Ranging ? 3 : plan.Rounds;
                s.Mission=mission;
                if (!smoke && Correctable(s.Role)) s.Registered=mission;
                s.Respond("Copy: fire mission",OrderReply.Acknowledged);
                network.Report(s,Supported(s));
            });
        }

        // One rocket's fall says little about the next.
        internal static bool Correctable(Role battery) => battery is Role.Badger or Role.Sokol;

        int checkedShells, earliestImpact=int.MaxValue;

        void ExpireShells()
        {
            // Launches append in firing order, but a later shot can land first.
            int expiredBefore=Ticks-80;
            Debug.Assert(checkedShells<=shells.Count);
            if (earliestImpact<expiredBefore)
            {
                checkedShells=0;
                earliestImpact=int.MaxValue;
            }
            else if (checkedShells==shells.Count) return;
            for (int i=shells.Count-1;i>=checkedShells;--i)
            {
                int impact=shells[i].Explosion;
                if (impact>=expiredBefore)
                {
                    earliestImpact=Mathf.Min(earliestImpact,impact);
                    continue;
                }
                foreach (var (_,picture) in pictures) picture.Shells.RemoveAt(i);
                ShiftInbound(i);
            }
            checkedShells=shells.Count;
        }

        void MortarStep()
        {
            if (AllEmplacements.Count!=0)
            {
                foreach (var (_,picture) in pictures) picture.Emplacements.Clear();
                AllEmplacements.Clear();
            }
            ExpireShells();
            foreach (var f in turns)
            {
                bool reportsReady=false;
                foreach (var s in Teams(f.Side))
                    if (s.Role==Role.Drone) Dive(s);
                    else if (s.Safe || s.Isolated || s.Party>=0) continue;
                    else if (s.Stats.FootMortar) Mortar(s,ref reportsReady);
                    else if (Profile.Battery(s.Role)) Battery(s,ref reportsReady);
            }
        }

        internal const int IncomingReactionTicks=12;
        internal const int IncomingRadius=22;
        internal static int WarningTicks(Role source,int flight) =>
            Mathf.Min(Profile.Battery(source) ? 120 : 32,flight-1);

        void ResolveShells()
        {
            for (int i=inbound.Count-1;i>=0;--i)
            {
                var (index,crew,mission,gunner)=inbound[i];
                var round=shells[index];
                // Match the normal-speed audio cue.
                if (!round.Smoke && round.Flight>0 && round.Explosion-Ticks==WarningTicks(round.Source,round.Flight))
                    Incoming(round.Landing.Ground(),round.Explosion,round.Source);
                if (Ticks<round.Explosion) continue;
                // Replay rounds have a fuse and a blast, but no crew to correct its aim.
                bool Current() => crew.Mission==mission || crew.Registered==mission;
                bool adjust=!round.Smoke && (round.Adjusting || Correctable(round.Source)) && crew!=null && Current();
                var cause=Profile.Battery(round.Source) ? BattleCause.Artillery : BattleCause.Mortar;
                bool aerial=ResolveBurst(index,new HitSource(gunner,cause),adjust);
                if (adjust && Current())
                {
                    if (round.Adjusting) Spot(crew,mission,round,aerial);
                    else if (Observed(crew.Side,round.Landing.Ground(),aerial))
                    {
                        mission.Offset*=Laws.Barrage.ObservedFraction;
                        ++mission.Adjusted;
                    }
                }
                inbound.RemoveAt(i);
                if (!round.Smoke && Profile.Indirect(round.Source)) LeaveShellfire(round);
            }
        }

        bool RoundsInFlight(Section team)
        {
            foreach (var (index,crew,_,_) in inbound)
                if (crew==team && shells[index].Explosion>Ticks) return true;
            return false;
        }

        void LeaveShellfire(in Shell round)
        {
            var at=round.Landing.Ground();
            foreach (var p in PeopleNear(at,DangerClose))
            {
                var s=p.Team;
                if (p!=s.Leader || p.Airborne || p.Inside || p.InTrench || !p.Mobile || p.Crew.Disabled || p.CrewLost || !s.Hostile(round.Side) ||
                    DistanceSquared(p.Position,at)>=DangerClose*DangerClose || s.Isolated || s.Party>=0 || s.Holding ||
                    s.Garrison!=null || s.Work!=null || s.Supply!=null || Ticks<s.PackUntil ||
                    (s.LaidAt<0 || !s.Stats.FootMortar) && s.MembersInTransit) continue;
                var g=Desk(s.Side).Units[s.Id];
                if (s.AwaitingOrder(g) || RoundsInFlight(s)) continue;
                var ahead=Map.Outward(s.Side,s.Position).normalized;
                if (Commander.FirePosition(Map,g,s.Position,ahead,s.Mission?.Target,true) is not Vector2 post ||
                    !p.Accept(Map,post,s.LastOrder))
                {
                    Radio(s,"Under fire, no route to another position",true);
                    continue;
                }
                // Keep the mission and its serial. A new order supersedes the move as usual.
                s.Destination=post;
                if (s.Stats.Human)
                {
                    s.MarchOrder=s.RunOrder=s.LastOrder;
                    s.StepOff=s.Position;
                    s.Heading=(post-s.Position).normalized;
                    AssignMarch(s,s.Heading,post,false);
                    foreach (var member in s.People)
                        if (member!=p && member.Mobile) member.Accept(Map,member.MarchGoal,s.LastOrder);
                }
                if (s.LaidAt>=0) s.PackBattery(Ticks);
                Radio(s,"Under shellfire, changing position",true);
            }
        }

        bool ResolveBurst(int index,HitSource source,bool adjust=false)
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
                if (hull!=null && !ActorVisible(hull,side,record:false) &&
                    !(round.Hellfire && round.Side==side && AirSees(Of(side),hull)))
                    point=surface;
                if (round.Side==side) report=point;
                bool spotted=!Hostile(round.Side,side) || SeenBlast(point+Vector3.up,side) ||
                    AirObserves(side,at,point.y+1);
                picture.Shells[index]=picture.Shells[index].Seen(spotted,point,!spotted && HeardBy(point,side,MortarDb));
#if UNITY_EDITOR
                // Count the impact before it can injure the listener or change his cover.
                if (side==Viewer && round.Side!=side && round.Flight>0 &&
                    (round.Source==Role.Mortar || Profile.Battery(round.Source)) &&
                    (spotted || picture.Shells[index].HeardClose && HeardAtFront(point)))
                    LastShellContact=Ticks;
#endif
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
            {
                // It comes down through the roof, onto whatever rounds are left.
                bool loaded=hull.Mobile && hull.Loaded;
                hull.Wound(false,Ticks,round.Hellfire ? Shot.HullDamage(Weapon.Launcher,0,true,hull.Team.Role,hull.Team.Vehicle,false,false,charge:round.Charge) : DroneHullDamage,source:source);
                if (loaded) hull.LoadedSideLoss=hull.Health==Condition.Dead;
            }
            Burst(landing,building,round.Charge,source,round.Source==Role.Drone ? hull : null);
            return aerial;
        }

        void ShiftInbound(int removed)
        {
            for (int j=0;j<inbound.Count;j++)
                if (inbound[j].index>removed) inbound[j]=(inbound[j].index-1,inbound[j].crew,inbound[j].mission,inbound[j].gunner);
        }

        internal static float BatteryElevation(Role role) => role==Role.Badger ? 65 : 35;

        // Between rounds of a salvo, before crew delays. A change of payload keeps the same clock.
        internal static int BatteryInterval(Role role,Faction equipment,int spent) => role switch
        {
            Role.Badger=>equipment==Faction.China ? 120 : 75,
            Role.Sokol=>240, Role.Himars=>150, Role.TOS1A or Role.Katyusha=>10,
            Role.Branik when spent==2=>60, _=>12
        };

        internal static int BatteryFlightTicks(Role role,float range)
        {
            if (role==Role.Mortar) return Mathf.RoundToInt(MortarFlight(range,out _,out _)/Step);
            float angle=BatteryElevation(role)*Mathf.Deg2Rad;
            float seconds=Mathf.Max(6.2f,Mathf.Sqrt(2*range*BattleMath.Tan(angle)/Shell.Gravity));
            return Mathf.RoundToInt(seconds/Step);
        }

        internal static float ExhaustOffset(in Shell round) => round.Muzzle==default ? 0 : round.Source switch
        {
            Role.Branik=>1.136f, Role.Katyusha=>3f, Role.Himars=>4.133f, Role.TOS1A=>3.747f, _=>0
        };

        static int BatteryTube(Person p) => p.Team.Vehicle.Plates.TubeAfter(p.Ammo);

        internal static Vector3 BatteryMuzzle(Person p,Battlefield map,Vector2 bearing)
        {
            float angle=BatteryElevation(p.Team.Role)*Mathf.Deg2Rad;
            float cos=BattleMath.Cos(angle), sin=BattleMath.Sin(angle);
            var vehicle=p.Team.Vehicle;
            var rig=vehicle.Plates;
            var offset=p.Facing*rig.Pivot.x+Vector2.Perpendicular(p.Facing)*rig.Pivot.y;
            var bed=p.PhysicalBed(map);
            float y=bed.Height+.026f+Vector2.Dot(bed.Slope,offset)+rig.Cradle.y;
            // The turntable rides on the chassis. Its firing direction and pitch are world-space.
            float sign=vehicle.FacesAft ? -1 : 1;
            var tip=rig.Exits[Mathf.Max(0,BatteryTube(p))];
            float forward=sign*(rig.Cradle.x+tip.x*cos)-tip.y*sin;
            float right=sign*(rig.Cradle.z+tip.z);
            return (p.Position+offset+bearing*forward+Vector2.Perpendicular(bearing)*right)
                .World(y+sign*tip.x*sin+tip.y*cos);
        }

        const int MissionCheckTicks=2*Production.TicksPerSecond;
        void FindMission(Section s,ref bool reportsReady)
        {
            if (s.Holding || s.PendingAssignment.HasValue || s.AvailableRounds==0 ||
                Desk(s.Side).Units[s.Id].Issued!=s.LastReceived) return;
            if (!Profile.Battery(s.Role)) s.NextMortar=Ticks+MissionCheckTicks+s.Id%7;
            if (Planner(s.Company) is Commander planner)
            {
                var g=Desk(s.Side).Units[s.Id];
                if (Profile.Battery(s.Role) && g.Order==Intent.Mission || s.Garrison!=null && !InRing(s)) return;
                // A reported squad is not a surveyed point. The mortar ranges in on it like anybody else's.
                if (planner.SupportTarget(s.Stats,Ticks,out var mark,out bool smoke,s.Baseplate)>0 &&
                    !Assigned(s,mark) && (smoke || !MissionDanger(g,mark,Profile.Battery(s.Role)))) Call(s,mark,smoke || Profile.Battery(s.Role),smoke);
                return;
            }
            if (MortarTarget(s,out var point,reportsReady)) Call(s,point,false);
            reportsReady=true;
        }

        internal static int MissionPauseTicks(Role role) => (role switch
        {
            Role.Mortar=>10, Role.Katyusha=>150, Role.Himars=>110, Role.TOS1A=>100,
            Role.Branik=>95, Role.Sokol=>50, _=>35
        })*Production.TicksPerSecond;

        bool ClearMission(Section s,FireMission mission,Vector2 aim,Vector2 landing,float pattern)
        {
            var planner=Planner(s.Company);
            if (mission.Ordered && (planner==null || mission.Smoke)) return true;
            bool unsafeShot=Endangers(mission.Target,s.Side,pattern) || Endangers(landing,s.Side) ||
                !aim.Equals(mission.Target) && Endangers(aim,s.Side,pattern);
            if (!unsafeShot && (planner==null || planner.StillReported(mission.Target,Ticks))) return true;
            Radio(s,unsafeShot ? "Cancelled, friendlies nearby" : "Cancelled, target lost",false);
            s.Mission=null;
            s.NextMortar=Ticks+MissionPauseTicks(Role.Mortar);
            return false;
        }

        static Vector2 ScreenPoint(Vector2 at,Vector2 bearing,int left,int count) =>
            at+Vector2.Perpendicular(bearing)*((count+1)*.5f-left)*6;

        static Vector2 Scatter(Person leader,Vector2 bearing,in Laws.Barrage spread,int slot,int rounds)
        {
            float along=Gauss(leader);
            var offset=spread.Scatter(slot,rounds,new Vector2(Gauss(leader),along));
            return bearing*offset.y+Vector2.Perpendicular(bearing)*offset.x;
        }

        // Stop the old salvo until the new order arrives, even if its reply takes longer.
        bool AwaitingMission(Section s) =>
            s.MissionOrder>s.LastReceived && s.SendingMission(Desk(s.Side).Units[s.Id]);

        void Battery(Section s,ref bool reportsReady)
        {
            var p=s.Leader;
            if (!p.Mobile || p.CrewLost) { s.Mission=null; s.LaidAt=-1; return; }
            if (!Section.GunReady(p.TravelPending,s.GunReadyAt,Ticks) || AwaitingMission(s)) return;
            var mission=s.Mission;
            if (mission==null)
            {
                // Stagger report checks without making a ready gun appear to reload.
                if ((Ticks+s.Id)%MissionCheckTicks!=0) return;
                s.Baseplate=p.Position;
                FindMission(s,ref reportsReady);
                return;
            }
            var line=mission.Target-p.Position;
            float range=line.magnitude;
            if (RangeError(s.Stats,s.Equipment,range) is string error)
            {
                Radio(s,error,false);
                s.Mission=null;
                return;
            }
            var bearing=line.normalized;
            // Measure from the original deployment. Small corrections cannot
            // walk the arc around the vehicle without packing up.
            if (s.LaidAt>=0 && ((s.Baseplate-p.Position).sqrMagnitude>.01f ||
                BattleMath.Angle(s.MountFacing,bearing)>(s.Role==Role.Badger ? 90 : 25)))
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
            var plan=new FirePlan(Map,s.Role,s.Equipment,range,mission.Target,mission.Ordered);
            int count=plan.Rounds;
            if (Ticks<s.LaidAt || Ticks<s.NextMortar) return;
            if (p.Ammo==0) { s.Mission=null; Radio(s,"Out of rounds",true); return; }

            if (Ticks>=s.VolleyReset) s.VolleySpent=0;
            mission.Rounds=Mathf.Min(mission.Rounds,Mathf.Min(count-s.VolleySpent,p.Ammo));
            var aim=mission.Target+mission.Offset;
            var spread=plan.Spread(mission.Adjusted);
            var landing=mission.Smoke ? ScreenPoint(mission.Target,bearing,mission.Rounds,count) :
                aim+Scatter(s.Leader,bearing,spread,s.VolleySpent,count);
            landing=Map.Size.Clamp(landing);
            if (!ClearMission(s,mission,aim,landing,spread.Radius)) return;
            --p.Ammo;
            p.MortarFireUntil=Ticks+Person.FireGestureTicks;
            Witnesses shown=default;
            foreach (var (side,picture) in pictures)
                if (ActorVisible(p,side)) shown.Add(side);
            QueueShell(p,mission,BatteryMuzzle(p,Map,bearing),landing,plan.Flight,shown,BatteryTube(p));

            // The chassis owns the firing cycle. Retargeting and resupply cannot reset it.
            ++s.VolleySpent;
            bool end=s.VolleySpent==count;
            int delay=plan.Interval(s.VolleySpent);
            s.VolleyReset=Ticks+MissionPauseTicks(s.Role);
            s.NextMortar=end ? s.VolleyReset : Ticks+p.Crew.Reload(delay);
            if (--mission.Rounds>0 && !end && p.Ammo>0) return;
            mission.Rounds=0;
            s.Mission=null;
            if (mission.Smoke) s.PackBattery(Ticks);
            Radio(s,p.Ammo==0 ? "Out of rounds" : "Last round away",p.Ammo==0);
        }

        // Past the bipod's few degrees of traverse the crew shifts the legs and re-lays the sight.
        static int ShiftTicks(float swing) => swing>3 ? 30+(int)(swing*1.5f) : 0;

        // From the click to the first burst: the order by radio, whatever the crew is still busy with, the tube turned to the
        // target, and the flight.
        internal int FirstImpact(Group g,Vector2 target,in FirePlan plan)
        {
            var s=Team(g);
            bool laid=s.LaidAt>=0;
            var from=laid ? s.Baseplate : g.Position;
            int turn=plan.Ranging ? ShiftTicks(BattleMath.Angle(laid ? s.Lay : Map.Outward(g.Side,from),target-from)) : 0;
            int message=RadioFor(g.Side).ChannelTicks(s,Supported(s)), ready=Mathf.Max(s.LaidAt,s.NextMortar)-Ticks;
            return Mathf.Max(plan.FirstImpact(laid,message),ready+plan.Flight)+turn;
        }

        void Mortar(Section s,ref bool reportsReady)
        {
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
                bool paused=p.MarchPaused;
                marching=s.Garrison==null && (paused || p.Walking && p.Duty!=Duty.SeekingShelter) &&
                    (s.LaidAt<0 || ((paused ? p.Goal : p.Destination)-s.Baseplate).sqrMagnitude>StationRadiusSquared);
                if (marching) break;
            }
            if (gunner==null || marching || s.Garrison!=null && !InRing(s))
            {
                s.LaidAt=-1;
                if (!marching) s.Mission=null;
                return;
            }
            if (Ticks<s.PackUntil) return;
            if (s.LaidAt<0)
            {
                // On a directed move the player placed the gunner. Fit the tube
                // beside him before asking the crew to change stations.
                var plate=gunner.Position-GunnerOffset(s.Heading);
                const float offset=.9f;
                if (gunner.InTrench)
                {
                    // Lay the tube along the trench floor, independently of the direction of fire.
                    s.Baseplate=gunner.Position;
                    int run=NearestPost(gunner.Position,out _,watch:true);
                    if (run>=0)
                    {
                        var cut=Map.Cuts[run];
                        var end=(cut.a-gunner.Position).sqrMagnitude>(cut.b-gunner.Position).sqrMagnitude ? cut.a : cut.b;
                        plate=Vector2.MoveTowards(gunner.Position,end,offset);
                        if (TrenchWalk.Open(Map,gunner.Position,plate)) s.Baseplate=plate;
                    }
                    s.Lay=s.Heading!=default ? s.Heading : gunner.Facing;
                }
                else if (s.Garrison==null && s.ArrivalOrder==s.LastOrder && s.Heading!=default &&
                    Map.Routes.OpenSegment(gunner.Position,plate,Travel.Foot))
                {
                    s.Baseplate=plate;
                    s.Lay=s.Heading;
                }
                else
                {
                    s.Baseplate=gunner.Position+gunner.Facing*offset;
                    var enemy=Map.Outward(s.Side,s.Baseplate);
                    s.Lay=enemy.sqrMagnitude>1 ? enemy.normalized : gunner.Facing;
                }
                // Fewer hands, slower drill.
                s.LaidAt=Ticks+s.Stats.SetTicks*s.People.Length/crew;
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
                if (!ActorVisible(gunner,side)) continue;
                shown.Add(side);
                picture.Emplacements.Add(AllEmplacements[^1]);
            }
            if (!laid || !s.CanFireMortar || Ticks<s.NextMortar || AwaitingMission(s)) return;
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
            var limits=s.Stats.RangeFor(s.Equipment);
            float range=Mathf.Clamp(line.magnitude,limits.min,limits.max);
            var plan=new FirePlan(Map,s.Role,s.Equipment,range,mission.Target,mission.Ordered);
            int flight=plan.Flight;
            var bearing=line.normalized;
            float swing=BattleMath.Angle(s.Lay,bearing);
            if (ShiftTicks(swing) is >0 and int shift)
            {
                s.Lay=bearing;
                RefreshPose();
                s.NextMortar=Ticks+shift;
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
            var spread=plan.Spread(mission.Adjusted);
            var landing=Map.Size.Clamp(mission.Smoke ? ScreenPoint(mission.Target,bearing,mission.Rounds,3) :
                aim+Scatter(s.Leader,bearing,spread,0,EffectRounds));
            if (!ClearMission(s,mission,aim,landing,spread.Radius)) return;
            bearer.Ammo-=RoundCost;
            tubeUntil=gunner.MortarFireUntil=Ticks+Person.FireGestureTicks;
            RefreshPose();
            var muzzle=AllEmplacements[^1].Muzzle(Map);
            var round=QueueShell(gunner,mission,muzzle,landing,flight,shown);
            if (!mission.Effect)
            {
                mission.Spotting=round.Explosion;
                Radio(s,mission.Adjusted+mission.Lost==0 ? "Shot, over" : "Shot",false);
                return;
            }
            if (--mission.Rounds>0) { Reload(s); return; }
            Radio(s,"Last round away",false);
            s.Mission=null;
            s.NextMortar=Ticks+MissionPauseTicks(s.Role);
        }

        internal Shell QueueShell(Person gunner,FireMission mission,Vector3 muzzle,Vector2 landing,int flight,Witnesses shown,int tubeIndex=-1)
        {
            var s=gunner.Team;
            var point=ShellLanding(landing,out _,launch:true);
            int audioId=++nextAudioId;
            foreach (var (side,picture) in pictures)
                picture.Shells.Add(new Shell(muzzle,point,s.Side,Ticks,flight,
                    shown.Includes(side),false,!mission.Effect,audioId,source:s.Role,smoke:mission.Smoke,tubeIndex:tubeIndex));
            inbound.Add((shells.Count-1,s,mission,gunner));
            return shells[^1];
        }

        static Vector2 GunnerOffset(Vector2 lay) => -lay*.8f+Vector2.Perpendicular(lay)*.5f;

        // The crew takes its places around the tube, facing along the lay.
        void Stations(Section s)
        {
            // A fire mission replaces the trench order, but the crew still serves from the floor.
            if (s.Garrison!=null || s.TrenchOrder==s.LastOrder || s.Leader.InTrench) return;
            var across=Vector2.Perpendicular(s.Lay);
            int rank=0;
            foreach (var p in s.People)
            {
                if (!p.Mobile) continue;
                var spot=s.Baseplate+(rank==0 ? GunnerOffset(s.Lay) : rank==1 ? -s.Lay*.3f-across*.8f :
                    -s.Lay*(2.2f+.9f*(rank-2))-across*1.4f);
                ++rank;
                if (spot!=p.Position && Map.Routes.Free(spot,Travel.Foot) && Map.Routes.OpenSegment(p.Position,spot,Travel.Foot))
                    p.Accept(Map,spot,p.LastOrder);
                p.Facing=s.Lay;
            }
        }

        void Radio(Section s,string text,bool urgent)
        {
            var desk=Desk(s.Side);
            desk.LogAt(Ticks,DeskUpdate.FireMission,$"{desk.Units[s.Id].Call} / {text}",urgent,unit:s.Id);
        }

        void Reload(Section s) => s.NextMortar=Ticks+EffectInterval+(int)(s.Leader.Roll()*FirePlan.ReloadVariation);

        // A spotted round inside the target area starts fire for effect.
        void Spot(Section s,FireMission mission,in Shell round,bool aerial)
        {
            mission.Spotting=-1;
            var at=round.Landing.Ground();
            Reload(s);
            if (!Observed(s.Side,at,aerial))
            {
                // A second blind ranging shot gives no new information about
                // a known place. Anything else still needs confirmation.
                bool watching=Observed(s.Side,mission.Target);
                if (watching) mission.Offset*=.4f;
                bool known=FirePlan.IsKnown(Map,mission.Target,mission.Ordered);
                var reply=FirePlan.AfterRound(known,mission.Lost+1,mission.Adjusted,null);
                if (reply==FirePlan.Reply.Effect)
                {
                    Effect(s,mission,watching ? "Target in sight, fire for effect" : "Fire for effect, unobserved");
                    return;
                }
                if (watching && mission.Adjusted<FirePlan.RangingLimit-1)
                {
                    ++mission.Adjusted;
                    Radio(s,"Lost",false);
                    return;
                }
                ++mission.Lost;
                if (reply==FirePlan.Reply.Repeat) { Radio(s,"Lost, repeat",false); return; }
                Radio(s,"Lost, mission cancelled",false);
                s.Mission=null;
                return;
            }
            ++mission.Adjusted;
            // Limit the observed correction to the error in the lay. Chasing
            // one round's random scatter would shift the entire salvo.
            float miss=(at-mission.Target).magnitude;
            var correction=FirePlan.Correction(mission.Offset,miss,s.Leader.Roll(),new Vector2(Gauss(s.Leader),Gauss(s.Leader)));
            mission.Offset-=correction;
            var line=(mission.Target-s.Baseplate).normalized;
            string call=Correction(-Vector2.Dot(correction,line),Vector2.Dot(correction,Vector2.Perpendicular(line)));
            if (FirePlan.AfterRound(false,0,mission.Adjusted,miss)==FirePlan.Reply.Effect)
                Effect(s,mission,call+", fire for effect");
            else Radio(s,call,false);
        }

        static string Correction(float add,float right)
        {
            static int Metres(float offset) => Mathf.RoundToInt(offset/5)*5;
            int range=Metres(add), side=Metres(right);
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

        // A target without a burst uses the same mark as a street lookout.
        internal bool Observed(int side,Vector2 at,bool? aerial=null) =>
            (aerial ?? AirObserves(side,at,Map.Elevation(at)+ObservationHeight)) || Lookout(side,at)!=null;

        internal bool HeardBy(Vector3 source,int side,float sourceDb,Section listener=null,Laws.Spectrum engine=null) =>
            Listener(source,side,sourceDb,listener,engine)!=null;

        Section Listener(Vector3 source,int side,float sourceDb,Section listener=null,Laws.Spectrum engine=null) =>
            FindNear(source.Ground(),side,Laws.HearingRange(sourceDb,Laws.QuietDb),(sourceDb,source.y,engine),listener);

#if UNITY_EDITOR
        internal int LastShellContact { get; private set; }=-1;

        // In a measured match the camera follows the player's foremost squad on foot.
        bool HeardAtFront(Vector3 point)
        {
            Section front=null;
            float best=float.PositiveInfinity;
            foreach (var team in Teams(Viewer))
            {
                if (team.Isolated || team.Safe || team.Wiped || !team.Stats.CanCapture || team.Riding!=null) continue;
                float distance=DistanceSquared(team.Position,Foe.Yard);
                if (distance>=best) continue;
                front=team;
                best=distance;
            }
            return front!=null && HeardBy(point,Viewer,MortarDb,front);
        }
#endif

        bool Near(Vector2 at,int side,float radius) => FindNear(at,side,radius)!=null;

        Section FindNear(Vector2 at,int side,float radius,(float db,float height,Laws.Spectrum engine)? sound=null,Section listener=null)
        {
            foreach (var team in Allies(side))
            {
                if (listener!=null && team!=listener || team.Isolated || team.Safe) continue;
                foreach (var p in team.People)
                {
                    if (!p.Mobile) continue;
                    float gap=DistanceSquared(p.Position,at);
                    if (gap>=radius*radius) continue;
                    if (sound is not { } cue) return team;
                    float floor=Map.SightBase(p.Position,p.Inside ? p.Building : null)+p.FloorHeight;
                    if (Laws.Hears(p,Ticks,Person.SkyWay(gap,cue.height-floor-p.EyeHeight(Map,Ticks)),cue.db,engine:cue.engine)) return team;
                }
            }
            return null;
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

        const int ClusterRadius=15;
        readonly Dictionary<Vector2Int,int> mortarCells=new();
        readonly List<(Sighting report,int next)> mortarReports=new();

        // The first ready crew on each side indexes the reports in command-post order.
        void IndexMortarReports(int side)
        {
            mortarCells.Clear();
            mortarReports.Clear();
            foreach (var c in Desk(side).Contacts.Values)
            {
                if (c.ByEar || c.Armored || c.Stats.Medical || !c.Located(Ticks)) continue;
                var cell=Vector2Int.FloorToInt(c.Position/ClusterRadius);
                mortarCells.TryGetValue(cell,out int head);
                mortarCells[cell]=mortarReports.Count+1;
                mortarReports.Add((c,head));
            }
        }

        // Crews share the grid. Each asks how many of the group are likely to remain at impact.
        internal bool MortarTarget(Section s,out Vector2 point,bool reportsReady=false)
        {
            if (!reportsReady) IndexMortarReports(s.Side);
            point=default;
            var limits=s.Stats.RangeFor(s.Equipment);
            float minimum=limits.min+5, maximum=limits.max-20;
            double best=0;
            foreach (var entry in mortarReports)
            {
                var at=entry.report.Position;
                float range=(at-s.Baseplate).magnitude;
                if (range<minimum || range>maximum) continue;
                var spread=new FirePlan(Map,s.Role,s.Equipment,range,at,false).Spread();
                // A wider miss makes the warning larger, not the reported group more likely to stay.
                float radius=Mathf.Max(ClusterRadius,spread.SweepRadius);
                int impact=Ticks+BatteryFlightTicks(s.Role,range);
                double score=0;
                var center=Vector2Int.FloorToInt(at/ClusterRadius);
                for (int y=center.y-1;y<=center.y+1;y++)
                for (int x=center.x-1;x<=center.x+1;x++)
                {
                    if (!mortarCells.TryGetValue(new Vector2Int(x,y),out int link)) continue;
                    while (link!=0)
                    {
                        var (report,next)=mortarReports[link-1];
                        if (DistanceSquared(report.Position,at)<ClusterRadius*ClusterRadius)
                            score+=Laws.ReportChance(report,impact,radius);
                        link=next;
                    }
                }
                bool stationary=entry.report.Action!=Sighting.Activity.Moving && !entry.report.Airborne &&
                    Sighting.Recent(entry.report.At,-1,Ticks);
                float threshold=stationary || !Profile.Battery(s.Role) ? .5f : s.Role==Role.Katyusha ? 2.5f : 1.5f;
                if (score<=best || score<threshold || Endangers(at,s.Side,spread.Radius) || Assigned(s,at)) continue;
                best=score;
                point=at;
            }
            return best>0;
        }

        bool Assigned(Section s,Vector2 point)
        {
            foreach (var team in Teams(s.Side))
            {
                if (team==s || !Profile.Indirect(team.Role)) continue;
                var record=Desk(team.Side).Units[team.Id];
                var assigned=team.SendingMission(record) ? team.OrderedPoint : team.Mission?.Target ?? team.PendingAssignment;
                if (!assigned.HasValue) continue;
                float separation=Mathf.Max(2*ClusterRadius,
                    new FirePlan(Map,s.Role,s.Equipment,Vector2.Distance(s.Baseplate,point),point,false).Spread().Radius+
                    Barrage(team.Role,team.Equipment,Vector2.Distance(team.Position,assigned.Value),true,0).Radius);
                if (DistanceSquared(assigned.Value,point)<separation*separation) return true;
            }
            return false;
        }

        void Incoming(Vector2 at,int impact,Role source,bool react=true)
        {
            const int radius=IncomingRadius;
            bool warnSheltered=Profile.Battery(source);
            foreach (var p in PeopleNear(at,radius))
            {
                if (p.Team.Isolated || !p.Mobile || p.Airborne || p.CrewLost) continue;
                float d=DistanceSquared(p.Position,at);
                if (d>radius*radius) continue;
                // Crew warnings go over the net. A running engine masks the whistle outside the cab.
                if (!p.Team.Stats.Human)
                {
                    if (source!=Role.Drone) Desk(p.Team.Side).Incoming(p.Team,Ticks,impact);
                    continue;
                }
                bool exposed=!p.Inside || p.OnDeck || p.AtPost && p.Building.OpenWork;
                if (!exposed && !warnSheltered || !Laws.Hears(p,Ticks,d,MortarDb)) continue;
                // A diving drone can still change course after the call.
                if (source!=Role.Drone || !react) Desk(p.Team.Side).Incoming(p.Team,Ticks,impact);
                if (!react || !exposed) continue;
                if (p.Inside) p.DuckForGrenade(Ticks,impact);
                else p.Dive(Map,at,impact,Ticks,this);
            }
        }

        internal void Burst(Vector3 landing,Structure building,BlastCharge charge,HitSource source,Person struck=null)
        {
            var at=landing.Ground();
            if (building!=null) Damage(building,charge.Breach,landing);
            else ShakeGround(at);
            Explode(charge,landing,building,struck,source:source);
        }
    }
}
