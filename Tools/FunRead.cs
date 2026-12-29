// One real match per Mono process. fun_read.py adds observers only in the farm's disposable copy.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Siltline;
using UnityEngine;

static class FunRead
{
    const int Hz=Production.TicksPerSecond;
    static Skirmish game;
    static int Now => game.Ticks;
    static string Sec(int ticks) => (ticks/(double)Hz).ToString("F2");
    static string Army(int side) => MatchRules.FactionName(game.Of(side).Faction);
    static string Unit(Section s) => $"{Army(s.Side)} {Card(s.Stats)} #{s.Id}";
    static void Cue(string kind,Vector2 at,string why,int tick=-1,string details="")
    {
        if (tick<0) tick=Now;
        Console.WriteLine($"cue\t{tick}\t{Sec(tick)}\t{at.x:R}\t{at.y:R}\t{kind}\t{why}\t{details}");
    }

    static string Card(Profile p) => p==Profile.FieldBus ? "FieldBus" :
        p==Profile.Convoy ? "Convoy" : p.Family.ToString();
    internal static void Buy(Force force,Production item)
    {
        string card=item==null ? "Air" : item.Fleet ? "Convoy" : Card(item.Stats);
        var at=item?.Source.Position ?? force.Yard;
        Cue("purchase",at,$"{Army(force.Side)} {card}");
    }

    static readonly HashSet<Section> fired=new(),lost=new();
    static readonly Dictionary<Person,(int first,int count)> damage=new();
    static readonly Dictionary<Section,Dictionary<Person,int>> down=new();
    static readonly Dictionary<Section,Vector2> checkDead=new();
    static readonly Dictionary<Section,int> lastWipe=new();
    static int firstKill=-1,firstFire=-1,lastAction,longest,deadTicks,gaps,longGaps;
    static Vector2 lastAt;
    static void Action(Vector2 at,bool fire=true)
    {
        if (fire && firstFire<0) { firstFire=Now; Cue("contact",at,"First fire"); }
        int gap=Now-lastAction;
        longest=Math.Max(longest,gap);
        if (gap>60*Hz)
        {
            deadTicks+=gap;
            gaps++;
            if (gap>120*Hz) longGaps++;
            Cue("quiet",lastAt,$"{Sec(gap)}s until {Sec(Now)}s",lastAction);
        }
        lastAt=at;
        lastAction=Now;
    }
    internal static void Capture(Vector2 at) => Action(at,false);
    internal static void Transfer(Person source,Person hull)
    {
        if (damage.TryGetValue(source,out var hits)) damage[hull]=hits;
        if (fired.Contains(source.Team)) fired.Add(hull.Team);
    }

    internal static void Fire(Person who)
    {
        fired.Add(who.Team);
        recent.Add((Now,who.Team.Side,who.Position));
        Action(who.Position);
    }
    internal static void Hit(Person who)
    {
        int hits=damage.TryGetValue(who,out var history) ? history.count : 0;
        damage[who]=(hits==0 ? Now : history.first,hits+1);
        reacted=true;
    }

    static void Lost(Section team,Vector2 at)
    {
        if (lost.Add(team) && !fired.Contains(team))
            Cue("never-fired",at,Unit(team)+" "+team.Stats.NameFor(team.Equipment)+
                (team.Stats.MaxRange>0 ? " (armed)" : " (support)"));
    }

    internal static void Record(Person p,BattleOutcome kind,HitSource source)
    {
        if (kind==BattleOutcome.Saved)
        {
            if (source.Cause==BattleCause.Treatment && down.TryGetValue(p.Team,out var saved)) saved.Remove(p);
            return;
        }
        reacted=true;
        var s=p.Team;
        if (kind==BattleOutcome.VehicleDestroyed)
        {
            if (firstKill<0) firstKill=Now;
            var (first,count)=damage[p];
            string shooter=source.By!=null ? Unit(source.By.Team) : source.Air?.Aircraft.Name ?? source.Cause.ToString();
            string weapon=source.Weapon?.ToString() ?? source.Cause.ToString();
            string range="";
            if (origin.HasValue)
            {
                range=Vector2.Distance(origin.Value,p.Position).ToString("F2");
                weapon=launcher ?? weapon;
            }
            string label=count==1 ? "one-hit" : Now-first<3*Hz ? "rapid-loss" : "vehicle-loss";
            string distance=range=="" ? "no muzzle" : range+"m";
            Cue(label,p.Position,$"{shooter} / {weapon} -> {Unit(s)} {s.Stats.NameFor(s.Equipment)}, {distance}, {count} hit(s) in {Sec(Now-first)}s",
                details:$"{source.By?.Team.Role}\t{weapon}\t{s.Role}\t{range}\t{count}\t{first}\t{source.Weapon}");
            Lost(s,p.Position);
        }
        else if (s.Stats.Human && s.Stats!=Profile.Runner && (kind==BattleOutcome.Killed || p.Health==Condition.Unable))
        {
            if (kind==BattleOutcome.Killed) checkDead[s]=p.Position;
            if (!down.TryGetValue(s,out var times)) down[s]=times=new();
            if (!times.ContainsKey(p))
            {
                times.Add(p,Now);
                int number=times.Values.Count(t=>Now-t<2*Hz);
                if (number>s.People.Length/2 && s.People.Length>1 &&
                    (!lastWipe.TryGetValue(s,out int tick) || Now-tick>=2*Hz))
                {
                    lastWipe[s]=Now;
                    Cue("wipe",p.Position,$"{Unit(s)}, {number}/{s.People.Length} down in <2s, {source.Weapon?.ToString() ?? source.Cause.ToString()}");
                }
            }
        }
        if ((kind is BattleOutcome.Killed or BattleOutcome.VehicleDestroyed) && !AtFront(p.Position))
            Cue("off-front-death",p.Position,$"{Unit(s)}, {source.Cause}");
    }

    // The call spans one impact, including deflection and secondary effects, even on early returns.
    static bool reacted;
    static Vector2? origin;
    static string launcher;
    static readonly List<(int tick,int side,Vector2 at)> recent=new();
    static bool AtFront(Vector2 at)
    {
        foreach (var town in game.Towns)
            if (town.Contested && town.Contains(at)) return true;
        int side=0;
        foreach (var hit in recent)
            if ((at-hit.at).sqrMagnitude<=60*60)
            {
                if (side!=0 && side!=hit.side) return true;
                side=hit.side;
            }
        return false;
    }

    internal static void Reaction() => reacted=true;
    internal readonly struct Impact : IDisposable
    {
        readonly Vector2 at;
        readonly Person shooter;
        readonly Role? shell;
        readonly Structure house;
        readonly string weapon;
        readonly bool nearby;

        internal Impact(Vector2 point,int side,Person who,string gun,Role? round=null,Structure target=null,bool near=false)
        {
            at=point; shooter=who; weapon=gun; shell=round; house=target; nearby=near;
            reacted=false;
            recent.Add((Now,side,point));
            if (!AtFront(point)) Cue("off-front-shot",point,$"{Army(side)} {who?.Team.Role} {gun}");
            if (fronts.TrueForAll(p=>(p-point).sqrMagnitude>60*60))
            {
                fronts.Add(point);
                if (fronts.Count>peak) { peak=fronts.Count; peakTick=Now; peakAt=point; }
            }
        }

        public void Dispose()
        {
            origin=null;
            launcher=null;
            if (reacted) return;
            string by=shooter==null ? weapon : Unit(shooter.Team)+(shell==Role.Mortar ? "" : " "+weapon);
            if (!shell.HasValue) Cue("no-reaction",at,by);
            else if (house!=null || nearby)
                Cue(shell==Role.Mortar && house!=null ? "quiet-mortar-house" : "quiet-shell",at,
                    by+(house!=null ? $" hit {house.Name} #{house.Id}, pending damage {house.PendingDamage:F3}" : " near infantry")+
                    ", no wound, hull damage, suppression or opening");
        }
    }

    internal static Impact Direct(Shot shot,Person shooter)
    {
        origin=shot.Muzzle.Ground();
        launcher=shot.Launcher?.Name;
        return new Impact(shot.Impact.Ground(),shot.Side,shooter,launcher ?? shot.Weapon.ToString());
    }

    internal static Impact Burst(Shell shell,HitSource source,Structure building,Vector2 at)
    {
        Action(at);
        if (source.By!=null) fired.Add(source.By.Team);
        origin=shell.Flight>0 ? shell.Muzzle.Ground() : (Vector2?)null;
        bool near=false;
        float radius=shell.Charge.PressureRadius;
        foreach (var p in game.People)
            if (p.Mobile && p.Team.Stats.Human && !p.Team.Isolated && (p.Position-at).sqrMagnitude<=radius*radius)
            { near=true; break; }
        return new Impact(at,shell.Side,source.By,source.Cause.ToString(),
            shell.Flight>0 ? shell.Source : null,building?.CanAdapt==true ? building : null,near);
    }

    static readonly List<Vector2> fronts=new();
    static int peak,peakTick;
    static Vector2 peakAt;
    static readonly List<int> scores=new() { 0 };
    static int flips,leader,minuteTen,scoreFlips,scoreLeader,scoreTen;
    static int[] owners;
    static void Tick()
    {
        if (Now%Hz==1) fronts.Clear();
        recent.RemoveAll(hit=>Now+1-hit.tick>=5*Hz);
        game.Tick();
        foreach (var (s,where) in checkDead)
            if (Array.TrueForAll(s.People,p=>p.Health==Condition.Dead)) Lost(s,where);
        checkDead.Clear();
        int margin=game.Score(1)-game.Score(-1);
        scores.Add(margin);
        int flags=0,i=0;
        Vector2 changed=lastAt;
        foreach (var town in game.Towns)
        {
            flags+=town.Owner;
            void Owner(int side,Vector2 point)
            {
                if (side!=owners[i])
                {
                    changed=point;
                    if (side!=0) Action(point,false);
                }
                owners[i++]=side;
            }
            Owner(town.Owner,town.Center);
            for (int b=0;b<Town.BlockCount;b++) Owner(town.Block(b).Owner,town.BlockCenter(b));
        }
        if (flags!=0)
        {
            if (leader*flags<0) { flips++; Cue("lead-flip",changed,Army(Math.Sign(flags))+" leads on towns"); }
            leader=Math.Sign(flags);
        }
        if (margin!=0)
        {
            if (scoreLeader*margin<0) scoreFlips++;
            scoreLeader=Math.Sign(margin);
        }
        if (Now==600*Hz) { minuteTen=Math.Sign(flags); scoreTen=Math.Sign(margin); }
        if (Now%(60*Hz)==0 || game.Winner!=0)
        {
            if (peak>0) Cue("fronts",peakAt,$"{peak} distinct impact areas in one second, minute {(Now-1)/(60*Hz)+1}",peakTick);
            else Cue("fronts",lastAt,$"0 distinct impact areas, minute {(Now-1)/(60*Hz)+1}");
            peak=0;
        }
        Positions();
    }

    sealed class Movement
    {
        internal int order,still,open,post;
        internal bool moving;
        internal Vector2 goal,previous;
        internal Site site;
    }

    static readonly Dictionary<Section,Movement> movement=new();
    static readonly Dictionary<Person,(int segment,Vector2 last,int left,int order)> trenches=new();
    static readonly TrenchWalk walk=new();
    static readonly Dictionary<Site,Section> idle=new();
    static readonly HashSet<Site> clumped=new(),crowded=new();

    static void Positions()
    {
        idle.Clear();
        crowded.Clear();
        foreach (var f in game.Armies)
        foreach (var team in game.Sections(f.Side))
        {
            if (team.Safe || team.Wiped || team.Isolated || team.Stats.Attached) continue;
            var leader=team.Leader;
            if (!movement.TryGetValue(team,out var m)) movement.Add(team,m=new());
            if (!leader.Mobile) { m.moving=false; m.still=m.open=m.post=0; continue; }
            var at=leader.Position;
            bool ordered=team.Accepted.Kind is Intent.Move or Intent.Supply;
            if (team.LastOrder!=m.order)
            {
                if (m.moving)
                {
                    var remaining=m.goal-at;
                    string change=!ordered ? "abandoned" :
                        Vector2.Dot(remaining,team.Destination-at)<0 ? "reversed" : null;
                    if (change!=null)
                        Cue(change,at,$"{Unit(team)} {remaining.magnitude:F1}m left, new order {team.Accepted.Kind} {team.Accepted.Purpose}");
                }
                m.order=team.LastOrder;
                m.still=0;
            }
            m.moving=ordered && leader.TravelPending;
            m.goal=team.Destination;
            if (!team.Stats.Human)
            {
                // A gunship can keep its Move order while hovering at the waypoint.
                if (!m.moving || !m.previous.Equals(at) ||
                    team.Stats.Helicopter && Vector2.Distance(at,m.goal)<=5) m.still=0;
                else if (++m.still==15*Hz+1)
                    Cue("stuck",at,$"{Unit(team)} stationary >15s with {team.Accepted.Kind} pending, {Vector2.Distance(at,m.goal):F1}m left, disabled={leader.Crew.Disabled}");
                m.previous=at;
                continue;
            }

            bool waiting=true,exposed=true,fire=false;
            foreach (var p in team.People)
            {
                if (!p.Mobile) { trenches.Remove(p); continue; }
                waiting &= !p.TravelPending && !p.InAction(Now) && p.Duty is Duty.Waiting or Duty.Holding;
                exposed &= !p.Sheltered && !p.Inside && !p.InTrench;
                fire |= p.UnderFire(Now);
                if (game.Map.Cuts.Count>0) Trench(p);
            }
            bool town=false;
            if (waiting && exposed && !fire)
                foreach (var t in game.Towns)
                    if (Town.CanHold(leader) && t.Contains(at) && t.Owner==team.Side) { town=true; break; }
            if (!waiting || !exposed || !(town || fire)) m.open=0;
            else if (++m.open==Hz && Nearby(at) is string cover)
                Cue("open",at,$"{Unit(team)} stationary in open, {(fire ? "under fire" : "holding town")}, {cover}");

            Site site=null;
            if (waiting)
                foreach (var b in f.Sites)
                    if (!b.Lost && !b.MainYard && b.Type is Works.ForwardBase or Works.Outpost &&
                        (at-b.Position).sqrMagnitude<=b.GuardReach*b.GuardReach) { site=b; break; }
            if (site!=m.site || site==null) m.post=0;
            m.site=site;
            if (site==null || ++m.post<=15*Hz) continue;
            if (m.post==15*Hz+1) Cue("idle",at,$"{Unit(team)} waiting >15s at {site.Name}");
            if (idle.TryGetValue(site,out var other))
            {
                crowded.Add(site);
                if (clumped.Add(site)) Cue("clump",at,$"{Unit(team)} and {Unit(other)} waiting >15s at {site.Name}");
            }
            else idle[site]=team;
        }
        clumped.RemoveWhere(site=>!crowded.Contains(site));
    }

    static string Nearby(Vector2 at)
    {
        foreach (var b in game.Map.Structures)
            if (b.CanAdapt && b.Inside==0 && b.Capacity>0 && b.Service==null && (at-b.Door).sqrMagnitude<=25*25)
                return $"empty {b.Name} #{b.Id} door {Vector2.Distance(at,b.Door):F1}m away";
        foreach (var (a,b,_) in game.Map.Cuts)
        {
            float distance=Battlefield.DistanceToLine(at,a,b);
            if (distance>25) continue;
            bool occupied=false;
            foreach (var p in game.People)
                if (p.Mobile && Battlefield.DistanceToLine(p.Position,a,b)<=Battlefield.TrenchFloorRadius)
                { occupied=true; break; }
            if (!occupied) return $"empty trench {distance:F1}m away";
        }
        return null;
    }

    static void Trench(Person p)
    {
        bool tracked=trenches.TryGetValue(p,out var last) && last.order==p.LastOrder;
        if (game.Map.CutWeight(p.Position)<Battlefield.TrenchFloor)
        {
            if (!tracked || !p.Walking) trenches.Remove(p);
            else if (last.left==0) trenches[p]=(last.segment,last.last,Now,p.LastOrder);
            return;
        }
        int segment=-1;
        float nearest=float.MaxValue;
        for (int i=0;i<game.Map.Cuts.Count;i++)
        {
            var cut=game.Map.Cuts[i];
            float d=Battlefield.DistanceToLine(p.Position,cut.a,cut.b);
            if (d<nearest) { segment=i; nearest=d; }
        }
        if (tracked && last.left>0 && last.segment!=segment &&
            walk.PassageTo(game.Map,last.last,p.Position,null)!=TrenchWalk.Passage.Separate)
            Cue("trench-exit",last.last,$"{Unit(p.Team)} slot {p.Slot} left connected cuts {last.segment} to {segment} for {Sec(Now-last.left)}s",last.left);
        trenches[p]=(segment,p.Position,0,p.LastOrder);
    }

    static void Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        Faction F(char c) => c switch { 'U'=>Faction.Union, 'R'=>Faction.Frontier, 'C'=>Faction.China,
            'T'=>Faction.FreeTowns, _=>throw new ArgumentException("army") };
        var rules=new MatchRules(BattleMode.TownControl,versus:true,aiMask:3,
            townTarget:args[4]=="standard" ? Town.Standard : args[4]=="long" ? Town.Long : Town.Default,
            alderFaction:F(args[2][0]),thornFaction:F(args[2][1]));
        game=new Skirmish(Vale.Load(Enum.Parse<District>(args[0])),rules,int.Parse(args[1]));
        game.Fault=(_,_,e)=>throw e;
        bool plain=args[3]=="-1";
        owners=new int[game.Towns.Count*(Town.BlockCount+1)];
        lastAt=game.Towns[0].Center;
        foreach (var f in game.Armies)
        {
            foreach (var p in Profile.Orders)
                if (f.Offers(p)) Console.WriteLine($"card\t{Army(f.Side)}\t{Card(p)}\t{p.NameFor(f.Faction)}");
            Console.WriteLine($"card\t{Army(f.Side)}\tAir\t{f.Aircraft.Name}");
            Console.WriteLine($"card\t{Army(f.Side)}\tConvoy\tConvoy upgrade");
        }
        while (game.Winner==0 && Now<180*60*Hz)
        {
            if (plain) game.Tick(); else Tick();
        }
        if (game.Winner==0) throw new Exception("Unfinished Town Control match");
        Console.WriteLine($"hash\t{Now}\t{game.StateHash():X16}");
        if (plain) return;
        if (game.BattleEvents.Count(e=>e.Kind==BattleOutcome.VehicleDestroyed)!=lost.Count(s=>!s.Stats.Human))
            throw new Exception("Hull losses disagree with the battle record");
        Action(lastAt,false);
        Cue("finish",lastAt,$"{Army(game.Winner)} wins {game.Score(1)}–{game.Score(-1)}, last activity position");
        string When(int t) => t<0 ? "-" : Sec(t);
        string Won(int sign) => Now<600*Hz ? "early" : sign==0 ? "tie" : sign==game.Winner ? "yes" : "no";
        Console.WriteLine($"end\t{rules.Mode}\t{rules.TownTarget}\t{Now}\t{Sec(Now)}\t{Army(game.Winner)}\t{Math.Abs(scores[Now])}"+
            $"\t{When(firstFire)}\t{When(firstKill)}\t{Sec(longest)}\t{gaps}\t{longGaps}\t{deadTicks/(60.0*Hz):F3}"+
            $"\t{flips}\t{Won(minuteTen)}\t{scoreFlips}\t{Won(scoreTen)}\t{Math.Abs(scores[Now/2])}\t{Math.Abs(scores[Now*3/4])}");
    }
}
