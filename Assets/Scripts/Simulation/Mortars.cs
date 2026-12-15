using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A 60 mm mortar round, from the tube to the burst. The figures follow the
    // US M224 and its M720 HE round: a minimum range of 70 m, high-angle fire
    // between 45 and 85 degrees, and a flight of ten to twenty seconds.
    public readonly struct Shell
    {
        public const float Gravity=9.81f;
        public readonly Vector3 Muzzle, Landing;
        public readonly int Side, Tick, Flight;
        internal readonly int AudioId;
        // Whether the company sees the tube fire, and the burst.
        public readonly bool Launch, Burst;
        // An adjusting round is fired alone and watched; fire for effect follows.
        public readonly bool Adjusting;
        public int Explosion => Tick+Flight;

        internal Shell(Vector3 muzzle,Vector3 landing,int side,int tick,int flight,bool launch,bool burst,bool adjusting,int audioId=0)
        {
            Muzzle=muzzle; Landing=landing; Side=side; Tick=tick; Flight=flight;
            Launch=launch; Burst=burst; Adjusting=adjusting;
            AudioId=audioId;
        }

        internal Shell Seen(bool burst) => new Shell(Muzzle,Landing,Side,Tick,Flight,Launch,burst,Adjusting,AudioId);

        // The vacuum arc through both ends, rising to its apex at the right time.
        public Vector3 At(float tick)
        {
            float t=Mathf.Clamp(tick-Tick,0,Flight)*Skirmish.Step, total=Flight*Skirmish.Step;
            var flat=Vector3.Lerp(Muzzle,Landing,total>0 ? t/total : 1);
            flat.y=Muzzle.y+(Landing.y-Muzzle.y)*(total>0 ? t/total : 1)+.5f*Gravity*t*(total-t);
            return flat;
        }
    }

    // A call for fire on a point: adjusting rounds one at a time, each spotted
    // and corrected by whoever can see it, until a round lands within 50 m of the
    // target; then fire for effect. Only explicit orders continue after two lost rounds.
    internal sealed class FireMission
    {
        public Vector2 Target, Offset;
        public bool Effect, Ordered;
        public int Rounds, Adjusted, Lost, Spotting=-1;
    }

    internal sealed partial class Person
    {
        // Kneeling at a laid mortar: the gunner at the sight, the assistant at
        // the muzzle, the ammunition bearer behind with the rounds.
        internal bool Serving => Team.Role==Role.Mortar && Team.LaidAt>=0 && !Walking;
    }

    internal sealed partial class Section
    {
        // The tube is laid from this tick on; packed for the march while negative.
        internal int LaidAt=-1;
        internal Vector2 Baseplate, Lay;
        internal FireMission Mission;
        internal Vector2 OrderedPoint;
        internal int MissionOrder=-1;
        // Reserve an automatic job while its radio message is still in flight.
        internal Vector2? PendingAssignment;
        internal bool SendingMission(Group g) => g.Pending && g.Issued==MissionOrder;
        internal int AvailableRounds
        {
            get
            {
                int count=0;
                foreach (var p in People)
                    if (p.Mobile) count+=p.Ammo/Skirmish.RoundCost;
                return count;
            }
        }
        internal int NextMortar;
    }

    // Where a mortar stands for the view: the company's own always, the other
    // side's while someone sees its crew.
    public readonly struct Emplacement
    {
        public readonly Vector2 Position, Lay;
        public readonly int Side, Fired;
        public readonly bool Laid;

        // The same authored local socket drives the tube, flight and flash.
        internal Quaternion Rotation => Quaternion.LookRotation(-Lay.World(0));
        internal Vector3 Base(Battlefield map) => Position.World(map.Elevation(Position));
        internal Vector3 Muzzle(Battlefield map) => Base(map)+Rotation*new Vector3(0,.97831f,-.42262f);

        internal Emplacement(Vector2 position,Vector2 lay,int side,int fired,bool laid)
        {
            Position=position; Lay=lay; Side=side; Fired=fired; Laid=laid;
        }
    }

    public sealed partial class Skirmish
    {
        // Charge 0 to 4 for the M720, in m/s. The lowest charge that reaches
        // keeps the round high and its fall steep.
        static readonly float[] charges={ 62, 92, 120, 145, 165 };
        internal const float MortarMinimum=70, MortarMaximum=600, DangerClose=45;
        // A trained crew lays a 60 mm mortar in about half a minute; a fire for
        // effect is six rounds at the 30-a-minute burst rate, then the sustained 20.
        internal const int LayTicks=600, EffectRounds=6, EffectInterval=48, RoundCost=8;
        List<Shell> shells => alderView.Shells;
        int nextAudioId;
        readonly List<(int index,Section crew,FireMission mission)> inbound=new List<(int,Section,FireMission)>(32);
        public IReadOnlyList<Shell> Shells => Picture(Viewer).Shells;
        public IReadOnlyList<Emplacement> Emplacements => Picture(Viewer).Emplacements;
        internal readonly List<Emplacement> AllEmplacements=new(8);

        // Elevation and time of flight for a range, ignoring drag: the high-angle
        // solution at the lowest charge that reaches. False beyond reach or inside
        // the minimum range, where the tube would have to stand above 85 degrees.
        internal static bool Ballistics(float range,out float speed,out float elevation,out float seconds)
        {
            speed=elevation=seconds=0;
            foreach (float v in charges)
            {
                float s=range*Shell.Gravity/(v*v);
                if (s>.98f) continue;
                elevation=Mathf.PI*.5f-.5f*Mathf.Asin(s);
                if (elevation>85.2f*Mathf.Deg2Rad) return false;
                speed=v;
                seconds=2*v*Mathf.Sin(elevation)/Shell.Gravity;
                return true;
            }
            return false;
        }

        float Gauss()
        {
            float u=Mathf.Max(Roll(),1e-6f), v=Roll();
            return Mathf.Sqrt(-2*Mathf.Log(u))*Mathf.Cos(2*Mathf.PI*v);
        }

        internal Vector2? MissionPoint(Group g)
        {
            var s=Team(g);
            return s.SendingMission(g) ? s.OrderedPoint : s.Mission?.Target;
        }

        static readonly string tooClose=$"Too close: {MortarMinimum:F0} m minimum";

        // The outpost is an open ring. Its assigned places replace the
        // team's usual formation, and the team keeps its post while working.
        static bool InRing(Section team) =>
            team.Garrison?.Service is { Type: Works.Outpost, Lost: false } &&
            team.Leader.AtPost && team.Leader.Building==team.Garrison;

        internal string MissionError(Group g,Vector2 at)
        {
            if (!Orderable(g)) return "Unable";
            if (g.Role!=Role.Mortar) return "Not a mortar team";
            if (Team(g).AvailableRounds==0) return "Out of rounds";
            at=Battlefield.Clamp(at);
            float range=(at-g.Position).magnitude;
            if (range<MortarMinimum) return tooClose;
            if (range>MortarMaximum) return "Out of range";
            var s=Team(g);
            if (s.Garrison!=null && !InRing(s) || s.Work!=null) return "Leave the building or the work first";
            return null;
        }

        // A fire mission ordered on a point. It travels by radio like any order.
        public string FireMission(Group g,Vector2 at)
        {
            var error=MissionError(g,at);
            if (error!=null) return error;
            var s=Team(g);
            Call(s,Battlefield.Clamp(at),true);
            return null;
        }

        // An ordered mission is an order: it halts the team where it stands and
        // supersedes what came before. The crew's own calls on reported contacts
        // carry no order number and lapse if any order or mission overtakes them.
        void Call(Section s,Vector2 at,bool ordered)
        {
            var desk=Desk(s.Side);
            var record=desk.Units[s.Id];
            int serial=s.LastReceived;
            if (ordered)
            {
                s.OrderedPoint=at;
                serial=s.MissionOrder=IssueOrder(s,Intent.Mission,at,"Fire mission",Tasking.Fire);
            }
            else
            {
                s.PendingAssignment=at;
                desk.LogAt(Ticks,$"{record.Call} / Fire mission / {Location(at,s.Side)}",false);
            }
            var network=s.Side>0 ? outbound : inland;
            s.NextMortar=Mathf.Max(s.NextMortar,Ticks+1);
            network.Send(s,Supported(s),() =>
            {
                if (!ordered)
                {
                    s.PendingAssignment=null;
                    if (record.Issued!=serial || s.LastReceived!=serial || s.Holding || s.Mission!=null ||
                        !s.Leader.Mobile || s.AvailableRounds==0) return;
                }
                else
                {
                    if (!ReceiveOrder(s,record,serial,network,s.AvailableRounds>0)) return;
                    s.Destination=s.Leader.Position;
                    s.Heading=Vector2.zero;
                    if (!InRing(s)) foreach (var p in s.People)
                        if (p.Mobile) p.Accept(Map,p.Position,serial);
                }
                float range=(at-s.Baseplate).magnitude;
                // The first round carries the error of the target's location and
                // the day's weather: tens of metres, more for a stale report.
                float error=25+.08f*range+(ordered ? 0 : 20);
                float angle=Roll()*Mathf.PI*2;
                s.Mission=new FireMission { Target=at, Ordered=ordered,
                    Offset=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*error*(.7f+Roll()*.8f) };
                s.Respond("Copy: fire mission",OrderReply.Acknowledged);
                network.Report(s,Supported(s));
            });
        }

        void MortarStep()
        {
            alderView.Emplacements.Clear();
            thornView?.Emplacements.Clear();
            AllEmplacements.Clear();
            for (int i=shells.Count-1;i>=0;--i)
                if (Ticks-shells[i].Explosion>80) { shells.RemoveAt(i); thornView?.Shells.RemoveAt(i); ShiftInbound(i); }
            for (int i=inbound.Count-1;i>=0;--i)
            {
                var (index,crew,mission)=inbound[i];
                var round=shells[index];
                // Match the normal-speed audio cue. Keep the 14-tick dive active through impact.
                int remaining=round.Explosion-Ticks;
                if (remaining==Mathf.Min(32,round.Flight-1)) Incoming(round,false);
                if (remaining==12) Incoming(round,true);
                if (Ticks<round.Explosion) continue;
                var at=round.Landing.Ground();
                var building=StruckBuilding(at);
                bool spotted=Picture(-round.Side)!=null && (SeenBlast(at,building,-round.Side) || Near(at,-round.Side,30));
                shells[index]=round.Seen(round.Side>0 || spotted);
                if (thornView!=null) thornView.Shells[index]=thornView.Shells[index].Seen(round.Side<0 || spotted);
                Burst(round,building);
                if (round.Adjusting && crew.Mission==mission) Spot(crew,mission,round);
                inbound.RemoveAt(i);
            }
            foreach (var f in sides)
                foreach (var s in Teams(f.Side))
                    if (s.Role==Role.Mortar) Mortar(s);
        }

        void ShiftInbound(int removed)
        {
            for (int j=0;j<inbound.Count;j++)
                if (inbound[j].index>removed) inbound[j]=(inbound[j].index-1,inbound[j].crew,inbound[j].mission);
        }

        void Mortar(Section s)
        {
            if (s.Safe || s.Isolated || s.Party>=0) return;
            Person gunner=null;
            int crew=0;
            foreach (var p in s.People)
                if (p.Mobile) { ++crew; gunner??=p; }
            if (gunner==null) { s.Mission=null; s.LaidAt=-1; return; }
            bool marching=false;
            // A walk to a station at the tube is not a march.
            foreach (var p in s.People)
                marching|=p.Mobile && p.Walking && p.Duty!=Duty.SeekingShelter &&
                    (s.LaidAt<0 || (p.Destination-s.Baseplate).sqrMagnitude>16);
            if (marching || s.Garrison!=null && !InRing(s) || s.Work!=null)
            {
                // March order: the tube comes off the baseplate and the mission ends.
                s.LaidAt=-1;
                s.Mission=null;
                return;
            }
            if (s.LaidAt<0)
            {
                s.Baseplate=gunner.Position+gunner.Facing*.9f;
                var enemy=Of(-s.Side).Sites[0].Position-s.Baseplate;
                s.Lay=enemy.sqrMagnitude>1 ? enemy.normalized : gunner.Facing;
                // Fewer hands, slower drill.
                s.LaidAt=Ticks+LayTicks*3/Mathf.Max(1,Mathf.Min(3,crew));
                if (s.Garrison==null) Stations(s);
            }
            bool laid=Ticks>=s.LaidAt;
            bool spotted=Picture(-s.Side)!=null && Visible(gunner);
            bool shown=s.Side>0 || spotted;
            bool residentShown=thornView!=null && (s.Side<0 || spotted);
            Emplacement Pose() => new Emplacement(s.Baseplate,s.Lay,s.Side,gunner.FireUntil,laid);
            void RefreshPose()
            {
                AllEmplacements[^1]=Pose();
                if (shown) alderView.Emplacements[^1]=AllEmplacements[^1];
                if (residentShown) thornView.Emplacements[^1]=AllEmplacements[^1];
            }
            AllEmplacements.Add(Pose());
            if (shown) alderView.Emplacements.Add(AllEmplacements[^1]);
            if (residentShown) thornView.Emplacements.Add(AllEmplacements[^1]);
            if (!laid || Ticks<s.NextMortar) return;
            if (s.Mission==null)
            {
                if (s.Holding || s.PendingAssignment.HasValue || s.AvailableRounds==0 ||
                    Desk(s.Side).Units[s.Id].Issued!=s.LastReceived) return;
                s.NextMortar=Ticks+40+s.Id%7;
                if (Target(s,out var point)) Call(s,point,false);
                return;
            }
            var mission=s.Mission;
            if (mission.Spotting>=0) return;
            var aim=mission.Target+mission.Offset;
            var line=aim-s.Baseplate;
            float range=line.magnitude;
            if (range<MortarMinimum || range>MortarMaximum || !Ballistics(range,out _,out _,out _))
            {
                Radio(s,range<MortarMinimum ? "Target inside minimum range" : "Target out of range",false);
                s.Mission=null;
                return;
            }
            var bearing=line/range;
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
            // Friendlies can arrive during setup or between rounds.
            if (!mission.Ordered && (Near(mission.Target,s.Side,DangerClose) || Near(aim,s.Side,DangerClose)))
            {
                Radio(s,"Cancelled, friendlies nearby",false);
                s.Mission=null;
                s.NextMortar=Ticks+200;
                return;
            }
            bearer.Ammo-=RoundCost;
            // Dispersion grows with range: a few metres across the line of fire
            // and about three times that along it.
            float along=(3+.012f*range)*1.48f*Gauss(), across=(1.5f+.004f*range)*1.48f*Gauss();
            var landing=Battlefield.Clamp(aim+bearing*along+Vector2.Perpendicular(bearing)*across);
            Ballistics((landing-s.Baseplate).magnitude,out _,out _,out float seconds);
            int flight=Mathf.Max(20,Mathf.RoundToInt(seconds/Step));
            var building=StruckBuilding(landing);
            float roof=building!=null ? building.Floor+3 : 0;
            gunner.FireUntil=Ticks+Person.FireGestureTicks;
            RefreshPose();
            var muzzle=AllEmplacements[^1].Muzzle(Map);
            var round=new Shell(muzzle,landing.World(Map.Elevation(landing)+roof),s.Side,Ticks,flight,
                shown,false,!mission.Effect,++nextAudioId);
            shells.Add(round);
            thornView?.Shells.Add(new Shell(muzzle,round.Landing,s.Side,Ticks,flight,
                residentShown,false,!mission.Effect,nextAudioId));
            inbound.Add((shells.Count-1,s,mission));
            gunner.ShotFacing=bearing;
            if (!mission.Effect)
            {
                mission.Spotting=round.Explosion;
                Radio(s,mission.Adjusted+mission.Lost==0 ? "Shot, over" : "Shot",false);
                return;
            }
            if (--mission.Rounds>0) { s.NextMortar=Ticks+EffectInterval+(int)(Roll()*12); return; }
            Radio(s,"Rounds complete",false);
            s.Mission=null;
            s.NextMortar=Ticks+200;
        }

        // The crew takes its places around the tube, facing along the lay.
        void Stations(Section s)
        {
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

        // Whoever on the firing side can see the burst calls the correction. A
        // spotted miss is corrected by what the observer judges it to be; within
        // 50 m of the target the next call is fire for effect.
        void Spot(Section s,FireMission mission,in Shell round)
        {
            mission.Spotting=-1;
            var at=round.Landing.Ground();
            s.NextMortar=Ticks+60+(int)(Roll()*60);
            if (!Observed(s,at))
            {
                // An observer who watches the target but not the burst calls a
                // large correction back toward it and keeps adjusting.
                if (mission.Adjusted<5 && Observed(s,mission.Target))
                {
                    ++mission.Adjusted;
                    mission.Offset*=.4f;
                    Radio(s,"Lost",false);
                    return;
                }
                if (++mission.Lost<2) { Radio(s,"Lost, repeat",false); return; }
                if (!mission.Ordered)
                {
                    Radio(s,"Lost, mission cancelled",false);
                    s.Mission=null;
                    return;
                }
                Effect(s,mission,"Fire for effect, unobserved");
                return;
            }
            ++mission.Adjusted;
            var miss=at-mission.Target;
            var line=(mission.Target-s.Baseplate).normalized;
            float add=-Vector2.Dot(miss,line), right=-Vector2.Dot(miss,-Vector2.Perpendicular(line));
            // The observer's judgement of distance is off by a tenth or so.
            mission.Offset-=miss*(.88f+.24f*Roll())+new Vector2(Gauss(),Gauss())*3;
            if (miss.magnitude<50 || mission.Adjusted>=6) { Effect(s,mission,Correction(add,right)+", fire for effect"); return; }
            Radio(s,Correction(add,right),false);
        }

        static string Correction(float add,float right)
        {
            int range=Mathf.RoundToInt(add/50)*50, side=Mathf.RoundToInt(right/10)*10;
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

        bool Observed(Section s,Vector2 at)
        {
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

        bool Near(Vector2 at,int side,float radius)
        {
            foreach (var team in Teams(side))
            {
                if (team.Isolated || team.Safe) continue;
                foreach (var p in team.People)
                    if (p.Mobile && DistanceSquared(p.Position,at)<radius*radius) return true;
            }
            return false;
        }

        Structure StruckBuilding(Vector2 at)
        {
            foreach (var b in Map.Structures)
                if (!b.Collapsed && b.Contains(at)) return b;
            return null;
        }

        static bool AutomaticContact(in Sighting c) =>
            !Profile.Armored(c.Shape) && c.Shape is not (Role.Medic or Role.Ambulance);

        // A mission on what the command post last heard: the freshest knot of
        // the enemy in range, never within danger-close distance of our own.
        bool Target(Section s,out Vector2 point)
        {
            point=default;
            var contacts=Desk(s.Side).Contacts;
            float best=0;
            foreach (var c in contacts.Values)
            {
                int age=Ticks-c.At;
                if (age>400 || !AutomaticContact(c)) continue;
                float range=(c.Position-s.Baseplate).magnitude;
                if (range<MortarMinimum+5 || range>MortarMaximum-20) continue;
                float score=1-age/600f;
                foreach (var other in contacts.Values)
                    if (other.Key!=c.Key && Ticks-other.At<400 && DistanceSquared(other.Position,c.Position)<15*15 &&
                        AutomaticContact(other)) score+=1;
                if (score<=best || Near(c.Position,s.Side,DangerClose)) continue;
                bool taken=false;
                foreach (var team in Teams(s.Side))
                {
                    if (team==s || team.Role!=Role.Mortar) continue;
                    var record=Desk(team.Side).Units[team.Id];
                    var assigned=team.SendingMission(record) ? team.OrderedPoint : team.Mission?.Target ?? team.PendingAssignment;
                    if (assigned.HasValue && DistanceSquared(assigned.Value,c.Position)<30*30) { taken=true; break; }
                }
                if (taken) continue;
                best=score;
                point=c.Position;
            }
            return best>0;
        }

        void Incoming(in Shell round,bool react)
        {
            var at=round.Landing.Ground();
            foreach (var p in people)
            {
                if (p.Team.Isolated || !p.Mobile || !p.Team.Stats.Human || p.Inside) continue;
                float d=DistanceSquared(p.Position,at);
                if (d>22*22) continue;
                if (!react) Desk(p.Team.Side).Incoming(p.Team,Ticks);
                else if (Roll()<.65f) p.Dive(Map,at,Ticks);
            }
        }

        // A round bursting at a point with no tube behind it, for the checks.
        internal void Detonate(Vector2 at,int side)
        {
            var landing=at.World(Map.Elevation(at));
            Burst(new Shell(landing,landing,side,Ticks,0,false,true,false),StruckBuilding(at));
        }

        // Fragments fall off with the square of distance; lying flat or in a
        // trench takes most of them away, walls take them all.
        void Burst(in Shell round,Structure building)
        {
            var at=round.Landing.Ground();
            if (building!=null) Damage(building,.24f,at);
            else DamageFreight(at);
            foreach (var p in people)
            {
                if (p.Team.Isolated || !p.Mobile) continue;
                float d2=DistanceSquared(at,p.Position);
                if (d2>=55*55) continue;
                // A closed building separates both pressure and damage, including parked vehicles.
                if ((p.Inside ? p.Building : null)!=building) continue;
                float d=Mathf.Max(1.2f,Mathf.Sqrt(d2));
                if (p.Team.Stats.Human)
                {
                    p.Suppress(at,1.5f*(1-d/55),Ticks);
                    if (d<25) p.Team.Spacing=Mathf.Min(1,p.Team.Spacing+.25f);
                }
                if (d>40) continue;
                if (!p.Team.Stats.Human)
                {
                    bool armored=Profile.Armored(p.Team.Role);
                    if (d<(armored ? 2.5f : 8) && Roll()<(armored ? .18f : .7f)*(1-d/(armored ? 2.5f : 8))) p.Wound(false,Ticks,Of(round.Side));
                    continue;
                }
                float exposure;
                if (p.Inside) exposure=.5f;
                else if (Map.Sheltered(p.Position)) exposure=d<3 ? .5f : .06f;
                else exposure=p.Stance==Stance.Prone || p.DiveUntil>Ticks ? .26f : p.Stance==Stance.Crouch ? .66f : 1;
                if (p.Sheltered && !p.Inside) exposure*=.4f;
                if (!p.Inside && !Map.ClearView(at,.6f,p.Position,.8f)) continue;
                float hit=1-Mathf.Exp(-exposure*81/(d*d));
                if (Roll()<hit)
                    p.ResolveInjury(Map,Roll()<(d<6 ? .6f : .25f),Roll(),Ticks,(p.Position-at).normalized,false,Of(round.Side),blast:true);
            }
        }
    }
}
