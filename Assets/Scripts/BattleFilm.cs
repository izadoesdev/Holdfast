using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // The moments that decided a battle, cut from its recording. The report and the service record say which they were.
    // The recording is played once, from the first to the last, and the lens stands on the ground at each of them.
    internal sealed class BattleFilm
    {
        internal const int Takes=5;
        const int Second=Production.TicksPerSecond;
        // Seconds of a take. A round is under way for a few of them, and what it did is seen for as long again.
        internal const float Shown=9, Ahead=5.5f;
        // A card names the hour and the place for so long. In its last second the sound of the next place comes in.
        internal const float Card=2, SoundFirst=1;
        // Five takes with a card before each, and one after the last.
        internal static float Seconds(int takes) => takes*(Card+Shown)+Card;

        internal sealed class Clip
        {
            internal readonly int Tick, From, To;
            // The handover it shows, or none.
            internal readonly int Which;
            internal readonly Vector2 At;
            internal readonly string Place, Line;
            internal bool Turning, Human;
            // Whom the lens looks at, where the other one of the two was, and the hulls that pass by meanwhile.
            readonly (int side,int unit) subject, other;
            readonly Vector2? against;
            readonly List<(Vector2 at,float reach)> traffic=new();

            // Settled from the match itself when the recording gets there.
            internal Vector3 Eye { get; private set; }
            internal Vector3 Aim { get; private set; }
            internal bool Placed { get; private set; }
            // Nothing on the ground had a clear view. The lens stays above the field.
            internal bool Aloft { get; private set; }
            internal string Men { get; private set; }
            IEnumerator<(Vector3 eye,Vector3 aim)> stands;

            internal Clip(Skirmish game,int tick,Vector2 at,string line,(int side,int unit) subject,(int side,int unit) other,int which=-1)
            {
                (Tick,At,Line,this.subject,this.other,Which)=(tick,at,line,subject,other,which);
                To=Mathf.Min(game.Ticks,tick+Mathf.RoundToInt((Shown-Ahead)*Second));
                From=Mathf.Max(0,To-Mathf.RoundToInt((Shown+SoundFirst)*Second));
                against=Stood(game,other,tick);
                Place=PlaceName(game,At);
                foreach (var army in game.Armies)
                    foreach (var team in game.Teams(army.Side))
                    {
                        if (team.Stats.Human) continue;
                        float reach=Routes.WreckSize(team).magnitude;
                        for (int t=From;t<=To;t+=Second)
                            if (game.TraceAt(team,t,out var trace)) traffic.Add((trace.At,reach));
                    }
            }

            internal bool Overlaps(Clip clip) => From<clip.To && clip.From<To;

            // Looks at so many places for the lens, so that no picture waits for it. True once it has one.
            internal bool Settle(Skirmish match,int tries)
            {
                if (Placed) return true;
                stands??=Stands(match).GetEnumerator();
                for (;tries>0;tries--)
                {
                    if (!stands.MoveNext()) { (Placed,Aloft)=(true,true); break; }
                    var (eye,aim)=stands.Current;
                    if (!Free(match.Map,eye,aim)) continue;
                    (Eye,Aim,Placed)=(eye,aim,true);
                    break;
                }
                if (!Placed) return false;
                stands=null;
                Men=Names(match);
                return true;
            }

            // By the gun or on the line of fire first, then round the subject, then further off. Always at the height of
            // a man's eyes and as far away as the subject needs to fill its part of the picture.
            IEnumerable<(Vector3 eye,Vector3 aim)> Stands(Skirmish match)
            {
                var map=match.Map;
                var team=Team(match,subject);
                var aims=new List<(Vector3 at,Vector2 from)>();
                float length=2*Laws.StandingEye;
                if (Indoors(map,At) is { } house)
                {
                    float ground=house.Foundation+house.Floor;
                    for (int post=0;post<house.Capacity;post++)
                        if (house.HasPort(post))
                            aims.Add(((house.Window(post)+house.Facing(post)*Room).World(ground+house.Storey(post)+house.PortHeight(post)),house.Facing(post)));
                    var outwards=(house.Door-house.Doorway).normalized;
                    aims.Add(((house.Door+outwards*Room).World(ground+house.DoorHeight*.5f),outwards));
                    // The side the other one was on is the side it happened on.
                    if (against is { } facing) aims=aims.OrderByDescending(aim=>Vector2.Dot(aim.from,(facing-At).normalized)).ToList();
                }
                else
                {
                    float height=Skirmish.TorsoHeight(true,Stance.Stand);
                    if (team!=null && !team.Stats.Human)
                    {
                        length=2*Routes.WreckSize(team).x;
                        height=team.Vehicle.Plates?.Envelope.center.y ?? Laws.StandingEye*.5f;
                    }
                    else if (Which>=0 && team!=null)
                    {
                        // A squad takes up as much of the picture as it is spread out.
                        var middle=team.Position;
                        foreach (var p in team.People) if (p.Mobile) length=Mathf.Max(length,2*(p.Position-middle).magnitude);
                    }
                    // Beside a man who fires the lens looks along his line. At one who is hit it stands on the side it comes from.
                    var way=against is { } far ? Beside ? At-far : far-At : team?.People[0].Facing ?? Vector2.up;
                    if (way==Vector2.zero) way=Vector2.up;
                    aims.Add((At.World(map.PhysicalHeight(At)+height),way.normalized));
                }
                float near=FieldCamera.Framing(length,16f/9);
                foreach (float far in distances)
                    foreach (var (aim,from) in aims)
                        foreach (float turn in bearings)
                        {
                            var at=aim.Ground()+Turned(from,turn)*(near*far);
                            if (map.Size.Inside(at)) yield return (at.World(map.PhysicalHeight(at)+Laws.StandingEye),aim);
                        }
            }
            // The subject across a third of the picture, then nearer and further as the place allows.
            static readonly float[] distances={ 2,3,1.4f,4.5f,7,10 };
            static readonly float[] bearings={ 25,-25,50,-50,80,-80,115,-115,150,-150,180 };
            // Room for the lens in front of a wall, in metres.
            const float Room=.35f;
            // The man who fires is the one to see, not what he hits.
            internal bool Beside { get; set; }

            static Vector2 Turned(Vector2 way,float degrees)
            {
                float a=degrees*Mathf.Deg2Rad,c=Mathf.Cos(a),s=Mathf.Sin(a);
                return new Vector2(way.x*c-way.y*s,way.x*s+way.y*c);
            }

            bool Free(Battlefield map,Vector3 eye,Vector3 aim)
            {
                var at=eye.Ground();
                if (map.Layout.river!=null && map.InRiver(at) && !map.Bridge(at)) return false;
                foreach (var (hull,reach) in traffic)
                    if ((hull-at).sqrMagnitude<(reach+Room)*(reach+Room)) return false;
                foreach (var house in map.ShotCandidates(at,at))
                    if (house.Rubble ? house.Buries(at) : !house.Cleared && house.Contains(at,Room)) return false;
                bool Sight(Vector3 a,Vector3 b) => map.SurveyGeometry(a.Ground(),a.y,b.Ground(),b.y,null);
                return Sight(eye,aim) && Sight(eye+Vector3.left*Room,eye+Vector3.right*Room) && Sight(eye+Vector3.back*Room,eye+Vector3.forward*Room);
            }

            static Structure Indoors(Battlefield map,Vector2 at)
            {
                foreach (var house in map.ShotCandidates(at,at))
                    if (!house.Cleared && !house.Collapsed && (house.Walled || house.Bunker) && house.Contains(at)) return house;
                return null;
            }

            // When two vehicles fight alone, distinguish witnesses in shot from the nearest squad off screen.
            string Names(Skirmish match)
            {
                string context=null;
                var squad=Team(match,subject);
                if (!Present(squad)) squad=Team(match,other);
                if (!Present(squad))
                {
                    squad=null;
                    if (Aloft) return null;
                    float nearest=float.PositiveInfinity, distance=float.PositiveInfinity;
                    Section nearby=null;
                    var look=(Aim-Eye).Ground();
                    foreach (var army in match.Armies)
                        foreach (var team in match.Teams(army.Side))
                        {
                            if (!team.Stats.Human) continue;
                            foreach (var p in team.People)
                            {
                                if (!p.Mobile) continue;
                                float range=(p.Position-At).sqrMagnitude;
                                if (range<distance) (distance,nearby)=(range,team);
                                var away=p.Position-Eye.Ground();
                                if (p.AtPost || away.sqrMagnitude>=nearest || Vector2.Angle(look,away)>FieldCamera.HalfWidth(16f/9)) continue;
                                var chest=p.Position.World(match.Map.PhysicalHeight(p.Position)+Skirmish.TorsoHeight(true,p.Stance));
                                if (!match.Map.SurveyGeometry(Eye.Ground(),Eye.y,p.Position,chest.y,null)) continue;
                                (nearest,squad)=(away.sqrMagnitude,team);
                            }
                        }
                    if (squad==null && nearby!=null)
                    {
                        squad=nearby;
                        context=$"Nearest · {Mathf.RoundToInt(Mathf.Sqrt(distance))} m · {match.Rules.ArmyName(squad.Side)} ";
                    }
                }
                if (squad==null) return null;
                var men=squad.People.Where(Here).Select(p=>p.Name);
                return context+squad.Call+": "+string.Join(", ",men);

                // Men about to dismount are not yet mobile on the first frame.
                static bool Here(Person p) => p.Mobile || p.Aboard && p.Health!=Condition.Dead;
                static bool Present(Section team) => team is { Stats: { Human: true } } && team.People.Any(Here);
            }

            static Section Team(Skirmish match,(int side,int unit) id) =>
                id.unit>=0 && match.Rules.HasSide(id.side) && id.unit<match.Teams(id.side).Count ? match.Teams(id.side)[id.unit] : null;

            // A hull that was destroyed stood there until just before.
            internal static Vector2? Stood(Skirmish game,(int side,int unit) id,int tick) =>
                Team(game,id) is { } team && (game.TraceAt(team,tick,out var trace) || game.TraceAt(team,tick-1,out trace)) ? trace.At : null;
        }

        // Review needs the finished traces even if the player stopped the replay before this moment.
        internal readonly Skirmish Record;
        internal readonly List<Clip> Clips=new();

        internal Review ReviewAt(int id)
        {
            if ((uint)id>=Clips.Count) return null;
            var clip=Clips[id];
            return new Review(clip.Which,clip.At,clip.Tick,Record,false,(clip.Place,clip.Line));
        }

        // The take that is on, or none.
        internal int On { get; private set; }=-1;
        internal bool Running => On>=0;
        internal Clip Now => Running && On<Clips.Count ? Clips[On] : null;
        // How long the card before it has stood.
        internal float Stood;
        // Nothing on the field reaches the player's desk while the recording runs ahead.
        internal bool Silent, Ready;

        internal void Start() => (On,Stood)=(0,0);
        internal void Next() => (On,Stood)=(On+1,0);
        internal void Stop() => On=-1;

        // The card covers the picture until its sound has come in. Then it is gone within a few pictures.
        internal float Cover(float tick) => Now is not { } clip || !clip.Placed || tick<clip.From ? 1 :
            1-Mathf.Clamp01(((tick-clip.From)/Second-SoundFirst)/.25f);

        // A battle nothing could be told of has a film without takes.
        internal BattleFilm() { }

        // Only the finished battle knows what decided it. Reads it and changes nothing, so it can be worked out beside the drawing.
        internal BattleFilm(Skirmish game,BattleReport report)
        {
            Record=game;
            // Given up before the first step. Takes without a length would not push each other out.
            if (report.End==0) return;
            var fights=game.BattleEvents.Where(e=>e.Actor.Unit>=0 && e.Kind!=BattleOutcome.Wounded &&
                game.Rules.Hostile(e.Actor.Side,e.Victim.Side)!=(e.Kind==BattleOutcome.Saved)).ToArray();
            bool Take(IEnumerable<Clip> from,out Clip taken)
            {
                taken=from.FirstOrDefault(clip=>Clips.TrueForAll(other=>!other.Overlaps(clip)));
                if (taken!=null) Clips.Add(taken);
                return taken!=null;
            }

            // What turned the battle, and somebody in it.
            var turned=report.Fight is { } fight ? new[] { Of(fight.dearest,Human(fight.dearest.Actor),", and the battle turned") } : Changes(report.Turn,1);
            if (Take(turned.Append(End()),out var turn)) turn.Turning=true;
            if (Take(Deeds(),out var deed)) deed.Human=true;
            // Then the dearest machines and the longest held towns in turn, and after them whoever fell.
            var kinds=new List<IEnumerator<Clip>> { Losses().GetEnumerator(),Gains().GetEnumerator() };
            for (int i=0;Clips.Count<Takes && kinds.Count>0;)
            {
                if (Take(Rest(kinds[i]),out _)) i=(i+1)%kinds.Count;
                else { kinds.RemoveAt(i); if (i==kinds.Count) i=0; }
            }
            while (Clips.Count<Takes && Take(Falls().Append(End()),out _)) { }
            Clips.Sort((a,b)=>a.Tick.CompareTo(b.Tick));

            static IEnumerable<Clip> Rest(IEnumerator<Clip> from) { while (from.MoveNext()) yield return from.Current; }

            Clip End()
            {
                var town=game.Map.Layout.towns[report.Town];
                var at=new Vector2(town.x,town.y);
                var last=Nearest(game,at,report.End,report.Winner);
                return new Clip(game,report.End,Clip.Stood(game,last,report.End) ?? at,game.Rules.ArmyName(report.Winner)+" won the battle",last,(0,-1));
            }

            IEnumerable<Clip> Changes(int first,int count)
            {
                for (int i=Mathf.Max(0,first);first>=0 && i<first+count;i++)
                {
                    var change=report.Handovers[i];
                    // A neutralised town can already be empty of the side that lost it.
                    var squad=Nearest(game,change.At,change.Tick,change.Owner);
                    yield return new Clip(game,change.Tick,Clip.Stood(game,squad,change.Tick) ?? change.At,
                        Told(game,change)+(i==report.Turn && report.Fight==null ? ", and the battle turned" : null),squad,(0,-1),i);
                }
            }

            IEnumerable<Clip> Gains()
            {
                float Held(int i)
                {
                    var gain=report.Handovers[i];
                    foreach (var later in report.Handovers.Skip(i+1))
                        if ((later.What,later.Side,later.Index)==(gain.What,gain.Side,gain.Index)) return later.Tick-gain.Tick;
                    return report.End-gain.Tick;
                }
                return Enumerable.Range(0,report.Handovers.Count).Where(i=>report.Handovers[i].Owner!=0)
                    .OrderByDescending(Held).SelectMany(i=>Changes(i,1));
            }

            IEnumerable<Clip> Losses() => fights.Where(e=>e.Kind==BattleOutcome.VehicleDestroyed)
                .OrderByDescending(e=>Human(e.Actor)).ThenByDescending(e=>Profile.Roster[(int)e.Victim.Role.Value].CostFor(e.Victim.Equipment))
                .Select(e=>Of(e,false));

            // Somebody who was saved, a man who stopped a machine, the best soldiers' work, or the last to fall.
            IEnumerable<Clip> Deeds()
            {
                var best=report.Armies.Where(army=>army.Soldier!=null).OrderByDescending(army=>army.Party==report.Winner).Select(army=>army.Soldier.Actor.Key).ToList();
                int Rank(BattleEvent e) => e.Kind==BattleOutcome.Saved ? 0 : !Human(e.Actor) ? 9 :
                    e.Kind==BattleOutcome.VehicleDestroyed ? 1 : best.Contains(e.Actor.Key) ? 2+best.IndexOf(e.Actor.Key) : 8;
                // First what one of our people did, then what happened to one of them, then the other army's.
                int Whose(BattleEvent e) => Ours(e.Actor) ? 0 : Ours(e.Victim) ? 1 : 2;
                return fights.Where(e=>Human(e.Victim) || Human(e.Actor)).OrderBy(Whose).ThenBy(Rank).ThenBy(e=>e.Building>=0).ThenByDescending(e=>e.Tick).Select(e=>Of(e,Human(e.Actor)));
            }

            IEnumerable<Clip> Falls() => fights.Where(e=>e.Kind==BattleOutcome.Killed).OrderBy(e=>!Ours(e.Victim)).ThenBy(e=>e.Building>=0).ThenByDescending(e=>e.Tick).Select(e=>Of(e,false));

            bool Ours(in BattleActor who) => Human(who) && game.Relative(who.Side)==1;

            Clip Of(BattleEvent e,bool actor,string outcome=null)
            {
                var (by,on)=((e.Actor.Side,e.Actor.Unit),(e.Victim.Side,e.Victim.Unit));
                var at=actor ? Clip.Stood(game,by,e.Tick) ?? e.At : e.At;
                return new Clip(game,e.Tick,at,Told(game,e)+outcome,actor ? by : on,actor ? on : by) { Beside=actor };
            }
        }

        static bool Human(in BattleActor actor) => actor.Role is { } role && actor.Unit>=0 && Profile.Roster[(int)role].Human;

        // The people of one party who were closest to a place.
        static (int side,int unit) Nearest(Skirmish game,Vector2 at,int tick,int party)
        {
            (int,int) found=(0,-1);
            float best=float.PositiveInfinity;
            foreach (var army in game.Armies)
            {
                if (party!=0 && game.Rules.Alliance(army.Side)!=game.Rules.Alliance(party)) continue;
                foreach (var team in game.Teams(army.Side))
                {
                    if (!team.Stats.Human || !game.TraceAt(team,tick,out var trace) || (trace.At-at).sqrMagnitude>=best) continue;
                    (best,found)=((trace.At-at).sqrMagnitude,(army.Side,team.Id));
                }
            }
            return found;
        }

        internal static string PlaceName(Skirmish game,Vector2 at)
        {
            var town=game.Towns.OrderBy(town=>(town.Center-at).sqrMagnitude).FirstOrDefault();
            return town==null ? Vale.Title(game.Map.Layout.Id) : town.Contains(at) ? town.Name : "Near "+town.Name;
        }

        static string Told(Skirmish game,in BattleReport.Handover change)
        {
            bool gained=change.Owner!=0;
            string army=game.Rules.ArmyName(gained ? change.Owner : change.Before),verb=gained ? " took " : " lost ";
            return change.What switch
            {
                Skirmish.Stake.Group => $"Group {change.Index} "+(change.Owner>0 ? "got home" : "was lost"),
                Skirmish.Stake.Exit => army+verb+"the "+game.EastGate.BlockName(change.Index)+" exit",
                Skirmish.Stake.Base => army+(change.Owner==change.Side ? " retook " : verb)+game.Of(change.Side).Sites[change.Index].Name,
                _ => army+verb+game.Towns[change.Index].Name
            };
        }

        // Who, what and from how far, in one line. A soldier of ours goes with his squad, everybody else with his army,
        // and so does every vehicle, for both sides number theirs from one.
        internal static string Told(Skirmish game,in BattleEvent e)
        {
            bool Ours(in BattleActor who) => Human(who) && game.Relative(who.Side)==1;
            string Name(in BattleActor who) => who.Unit<0 ? who.Name : Ours(who) ? $"{who.Name}, {who.Call}," :
                game.Rules.ArmyName(who.Side)+" "+who.Name;
            // A fire, a crash or dry tanks have nobody to name.
            if (e.Actor.Side==0)
            {
                string fate=Name(e.Victim).TrimEnd(',')+(e.Kind==BattleOutcome.VehicleDestroyed ? " was knocked out" : " was killed");
                return e.LossWeapon!=null ? fate+" · "+e.LossWeapon : fate;
            }
            string by=Name(e.Actor);
            // Who was saved belongs to the same army as the one who saved him.
            if (e.Kind==BattleOutcome.Saved) return $"{by} saved {(Human(e.Victim) ? e.Victim.Name : Name(e.Victim))}";
            string on=Name(e.Victim);
            string line=e.Kind==BattleOutcome.VehicleDestroyed ? $"{by} knocked out {on}" : $"{by} killed {on}";
            if (e.Cause==BattleCause.Gunfire && game.TraceAt(game.Teams(e.Actor.Side)[e.Actor.Unit],e.Tick,out var from))
                line+=$" at {Mathf.RoundToInt((from.At-e.At).magnitude)} m";
            else line=line.TrimEnd(',');
            return Human(e.Actor) && e.LossWeapon!=null ? line+" · "+e.LossWeapon : line;
        }
    }
}
