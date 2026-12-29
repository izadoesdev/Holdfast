// What the player complained about, counted in whole battles and in staged ambushes. user_gates.py builds this with two versions and compares them.
//   battle <Foundry|RedSalt> <UC|TR|..> <seed> <minutes> [alone]     small movements, first answers and idle units.
//        alone: the west is a player who sends everybody to the nearest town and then gives no more orders
//        sky: from the third minute the west has an attack helicopter in the air, and another one a minute after each loss. Alone, the
//             player flies it at whoever is reported nearest. Counts how long guns and missiles that reach it wait, and men hit while doing nothing
//   ambush <from> <to> [trace]                               one vehicle in a town, shot at by somebody it can't see or by a launcher it can
// It only reads what a version already offers, so that an older one can be built with it too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Siltline;
using UnityEngine;
using Motion=Siltline.Motion;

static class UserGates
{
    const int Hz=Production.TicksPerSecond;
    static Skirmish game;
    static int Now => game.Ticks;

    static void Main(string[] a)
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        if (a[0]=="battle") Battle(a[1],a[2],int.Parse(a[3]),int.Parse(a[4])*60*Hz,a.Contains("alone"),a.Contains("sky"));
        else for (int i=int.Parse(a[1]);i<=int.Parse(a[2]);i++) Ambush.Play(i,a.Length>3);
    }

    static Faction Army(char c) => c switch { 'U'=>Faction.Union, 'R'=>Faction.Frontier, 'C'=>Faction.China, 'T'=>Faction.FreeTowns, _=>throw new ArgumentException("army") };

    // ---- Whole battles, computer against computer

    static readonly Dictionary<string,double> sums=new();
    static readonly Dictionary<(string,string),int> where=new();
    static void Add(string what,double by=1) => sums[what]=sums.GetValueOrDefault(what)+by;
    static void Fidgets(string who,string what,string state)
    {
        Add(who+" fidget");
        where[(who+" "+what,state)]=where.GetValueOrDefault((who+" "+what,state))+1;
    }

    // In a battle "alone" side 1 is a player who gives everybody one order at the start and none after.
    static bool oneOrder;

    static void Battle(string map,string pair,int seed,int end,bool alone,bool sky)
    {
        game=new Skirmish(Vale.Load(Enum.Parse<District>(map)),new MatchRules(BattleMode.TownControl,versus:true,aiMask:alone ? 2 : 3,
            townTarget:Town.Short,alderFaction:Army(pair[0]),thornFaction:Army(pair[1])),seed);
        oneOrder=alone;
        var bodies=new Dictionary<Person,Body>();
        var units=new Dictionary<Section,Unit>();
        air=sky ? new Sky(alone) : null;
        while (game.Winner==0 && Now<end)
        {
            game.Tick();
            if (alone && Now==2*Hz) SendAll();
            air?.Step();
            foreach (int side in new[]{1,-1})
            foreach (var s in game.Sections(side))
            {
                foreach (var p in s.People) Watch(s,p,bodies);
                if (!units.TryGetValue(s,out var unit)) units[s]=unit=new();
                unit.Answers(s);
                unit.Replies(s);
                if (Now%Standing.Every==0) unit.Idles(s,$"{map} {pair} {seed}");
            }
        }
        air?.Close();
        foreach (var (what,sum) in sums) Console.WriteLine($"sum\t{what}\t{sum:F2}");
        foreach (var ((what,state),n) in where) Console.WriteLine($"where\t{what}\t{state}\t{n}");
    }

    static void SendAll()
    {
        var town=game.Towns.OrderBy(t=>(t.Center-game.Company.Yard).sqrMagnitude).First();
        int block=0;
        foreach (var unit in game.Headquarters.Units.Where(u=>u.Ready && u.Party<0 && u.Stats.DirectRange>0).ToArray())
        {
            var to=town.BlockCenter(block++%Town.BlockCount);
            if (game.Map.Routes.NearestReachable(unit.Position,to,unit.Stats.Travel,out to,25)) game.Move(unit,to);
        }
    }

    static void Watch(Section s,Person p,Dictionary<Person,Body> bodies)
    {
        bool shown=p.Mobile && s.Riding==null && p.Flight==null;
        var pose=shown ? new Motion(p,1,Now,forView:true) : default;
        if (!shown || pose.Aboard) { bodies.Remove(p); return; }
        bool man=s.Stats.Human;
        Add(man ? "man minutes" : "vehicle minutes",1/(60.0*Hz));
        if (!bodies.TryGetValue(p,out var body)) bodies[p]=body=new(p);
        body.Step(p,pose,man ? "man" : "vehicle",
            $"{p.Duty}/{s.Accepted.Kind}{(p.Inside ? "/inside" : p.InTrench ? "/trench" : "")}{(p.UnderFire(Now) ? "/under fire" : "")}");
    }

    // Who asked for a new road, and when. user_gates.py puts the call into Person.Route of the farm's copy.
    static readonly Dictionary<Person,List<(int tick,string who)>> asked=new();
    internal static void Asked(Person p)
    {
        if (p.Team.Stats.Human) return;
        var names=new List<string>();
        var stack=new System.Diagnostics.StackTrace(2,false);
        for (int i=0;i<stack.FrameCount && names.Count<3;i++)
        {
            string name=stack.GetFrame(i).GetMethod()?.Name ?? "?";
            if (name=="Tick") break;
            // A local function carries its owner's name in front of its own.
            if (name.Contains("g__")) name=name.Substring(name.IndexOf("g__",StringComparison.Ordinal)+3).Split('|')[0];
            if (name!="Route") names.Add(name);
        }
        if (!asked.TryGetValue(p,out var list)) asked[p]=list=new();
        if (list.Count>40) list.RemoveRange(0,20);
        list.Add((Now,string.Join(" for ",names)));
    }

    // A stop, a start or a change of gear belongs to a new road only if that was asked for while it came about.
    static string Because(Person p,int from,string otherwise)
    {
        if (asked.TryGetValue(p,out var list) && list[^1].tick>=from) return "new road by "+list[^1].who;
        return otherwise;
    }

    // One soldier or vehicle as the view draws it. Something begun and taken back at once is a fidget.
    sealed class Body
    {
        Vector2 at;
        bool walks,aims,shot,ducked,once;
        float way;
        int still,stopped=Never,lowered=Never,raised,stance=Never,duck=Never,heading,headed=Never,braked;
        Stance now,before;
        Person foe;
        string halted;
        bool turned;
        readonly float[] speeds=new float[4];
        readonly Queue<(int key,int tick)> foes=new();
        readonly Swing body=new(20,3*Hz),turret=new(6,3*Hz),hull=new(12,4*Hz);
        const int Never=-99999;

        internal Body(Person p) { at=p.Position; now=before=p.Stance; }

        internal void Step(Person p,in Motion pose,string who,string state)
        {
            void Fidget(string what,string because=null) => Fidgets(who,what,because ?? state);
            bool man=who=="man";
            float step=(p.Position-at).magnitude;
            at=p.Position;
            bool goes=step*Hz>.15f;
            // It brakes from the last moment at which it wasn't getting slower.
            if (goes && speeds[Now%speeds.Length]<=step*Hz+.02f) braked=Now-speeds.Length;
            speeds[Now%speeds.Length]=step*Hz;
            if (goes)
            {
                if (!walks)
                {
                    walks=true;
                    way=0;
                    if (Now-stopped<10*Hz) Fidget("sets off again within 10 s",man ? null : $"{halted}, on: {Because(p,stopped-Hz/2,"its own way")}");
                }
                way+=step;
                still=0;
            }
            else if (walks && ++still>=Hz/2)
            {
                walks=false;
                stopped=Now;
                if (!man) halted="stopped: "+Because(p,braked,p.TravelPending ? game.Desk(p.Team.Side).Units[p.Team.Id].Activity : "arrived");
                if (way<(man ? 3 : 6) && !p.Inside) Fidget("moves a few steps");
            }
            if (p.Target!=foe)
            {
                if (p.Target!=null)
                {
                    int key=p.Target.Key;
                    if (foe!=null && foes.Any(f=>f.key==key && Now-f.tick<5*Hz)) Fidget("changes target and back within 5 s");
                    foes.Enqueue((key,Now));
                    if (foes.Count>3) foes.Dequeue();
                }
                foe=p.Target;
            }
            if (!man)
            {
                // A wall its corner scrapes while it turns pushes it aside: that is neither forward nor back.
                float along=Vector2.Dot(p.Position-p.Previous,p.Facing), aside=Vector2.Dot(p.Position-p.Previous,Vector2.Perpendicular(p.Facing));
                int dir=!goes || Mathf.Abs(along)<=Mathf.Abs(aside) ? 0 : along>0 ? 1 : -1;
                if (dir!=0)
                {
                    if (heading!=0 && dir!=heading)
                    {
                        // The strokes of one planned turn have a line of their own, however long each takes.
                        if (turned && p.Turning) Fidgets("stroke","of one turn",$"{p.Team.Role} {state}");
                        else if (Now-headed<6*Hz) Fidget("forward and back within 6 s",Because(p,braked,"same road"));
                    }
                    heading=dir;
                    headed=Now;
                    turned=p.Turning;
                }
                if (hull.Back(pose.Facing)) Fidget("hull swings and swings back");
                // A truck has no gun to swing, only its hull, and that is counted above.
                if (p.Team.Vehicle.Gun!=null && turret.Back(pose.TurretFacing)) Fidget("turret swings and swings back");
                return;
            }
            if (pose.Firing) shot=true;
            if (pose.Aiming!=aims)
            {
                aims=pose.Aiming;
                if (aims)
                {
                    if (once && Now-lowered<4*Hz) Fidget("rifle down and up within 4 s");
                    raised=Now;
                    shot=pose.Firing;
                }
                else
                {
                    if (Now-raised<2*Hz && !shot) Fidget("rifle up under 2 s without a shot");
                    lowered=Now;
                    once=true;
                }
            }
            if (body.Back(pose.Aiming && pose.ActionFacing.sqrMagnitude>.5f ? pose.ActionFacing : pose.DisplayFacing)) Fidget("turns and turns back");
            if (p.Stance!=now)
            {
                if (p.Stance==before && Now-stance<6*Hz) Fidget("posture there and back within 6 s");
                (before,now,stance)=(now,p.Stance,Now);
            }
            if (pose.Ducked!=ducked)
            {
                if (Now-duck<3*Hz) Fidget("ducks and comes up within 3 s");
                (ducked,duck)=(pose.Ducked,Now);
            }
        }
    }

    // A turn of at least `least` degrees that is taken back by as much within `within` ticks.
    sealed class Swing
    {
        readonly float least;
        readonly int within;
        float peak;
        int sign,turned;
        bool any;
        internal Swing(float least,int within) { this.least=least; this.within=within; }

        internal bool Back(Vector2 way)
        {
            if (way.sqrMagnitude<.5f) return false;
            float angle=Mathf.Atan2(way.y,way.x)*Mathf.Rad2Deg;
            if (!any) { any=true; peak=angle; return false; }
            float by=Mathf.DeltaAngle(peak,angle);
            if (by*sign>0)
            {
                if (Mathf.Abs(by)>1) turned=Now;
                peak=angle;
                return false;
            }
            if (Mathf.Abs(by)<least) return false;
            bool back=sign!=0 && Now-turned<=within;
            sign=by>0 ? 1 : -1;
            peak=angle;
            turned=Now;
            return back;
        }
    }

    // The bullets and shells of this tick, with whoever fired them.
    static class Rounds
    {
        internal static readonly List<(Person who,Vector2 from,Vector2 to,Weapon weapon,bool struck)> Now=new();
        static int read=-1;

        internal static void Read()
        {
            if (read==game.Ticks) return;
            read=game.Ticks;
            Now.Clear();
            foreach (var s in game.AllShots)
            {
                if (s.Tick!=read || s.Shooter<0) continue;
                // Shot.Handle gives the viewer a team and slot, and an opponent a person key.
                Person who;
                if (s.Side==game.Viewer)
                    who=game.Sections(s.Side)[s.Shooter].People[Math.Max(0,s.Slot)];
                else
                {
                    int index=game.PersonIndex(s.Shooter);
                    if (index<0) continue;
                    who=game.People[index];
                }
                if (who.Team.Side!=s.Side || Shot.Handle(who,game.Viewer)!=s.Shooter || s.Slot>=0 && who.Slot!=s.Slot)
                    throw new InvalidOperationException("Incoming shot attributed to the wrong unit");
                Now.Add((who,s.Muzzle.Ground(),s.Impact.Ground(),s.Weapon,s.Strike==Strike.Armor));
            }
        }
    }

    sealed class Unit
    {
        int quiet=-99999,hit=-1,said=-1,opportunity;
        readonly Standing standing=new();

        // Track and AimStations already check sight and target suitability. Charge the time
        // spent turning, aiming and loading, even if the crew changes targets or drives away.
        static bool HasTarget(Person hull) => hull.WeaponAvailable && !hull.Team.HoldFire &&
            (hull.Target is { Mobile:true, Ducked:false } && hull.ArmedAtRest && hull.Ammo>0 && !hull.WeaponHeld(VehicleMount.Main) ||
             hull.Stations?.Any(gun=>gun.Target is { Mobile:true, Ducked:false })==true);

        // One alarm after ten quiet seconds. Close unanswered alarms after thirty seconds.
        internal void Answers(Section s)
        {
            if (s.Stats.DirectRange<=0 || s.Stats.Unarmed) return;
            bool squad=s.Stats.Human, shotAt=s.People.Any(p=>p.Mobile && p.UnderFire(Now));
            bool fires=squad ? s.People.Any(p=>p.FireUntil>Now) : s.Leader.LastFired==Now;
            if (hit<0 && shotAt && (!squad || !fires) && Now-quiet>=10*Hz && !s.HoldFire) hit=Now;
            if (shotAt || fires) quiet=Now;
            if (hit<0) return;
            bool gone=s.People.All(p=>!p.Mobile);
            if (!gone && !fires && Now-hit<30*Hz)
            {
                if (squad || HasTarget(s.Leader)) opportunity++;
                return;
            }
            if (!gone)
            {
                if (!squad && !fires && opportunity==0) Add("vehicle no target");
                else
                {
                    string who=squad ? "squad" : "vehicle";
                    if (!squad && !fires) Add("vehicle unanswered");
                    Add(who+" asked");
                    Add(who+" answer s",opportunity/(double)Hz);
                }
            }
            hit=-1;
            opportunity=0;
        }

        int struckAt=-99999, began=-1;
        float off;
        Vector2 stood;
        Person shooter;
        bool outgunned;

        // The same from the first enemy round that goes by within five metres of them and that they can notice, fired from within
        // their own range. A squad answers with a round, and one that is shot at by armour or an aircraft none of them can hurt also by getting out of
        // its sight. Those are counted by themselves. A crew also does by turning its gun there, or by driving off or out of sight.
        internal void Replies(Section s)
        {
            if (s.Stats.DirectRange<=0 || s.Riding!=null || s.Leader.Flight!=null) return;
            Rounds.Read();
            bool man=s.Stats.Human;
            foreach (var (who,from,to,weapon,struck) in Rounds.Now)
            {
                if (who.Team.Side==s.Side || !man && !struck && Laws.Small(weapon) && s.Vehicle.Armored && !s.Vehicle.OpenGun) continue;
                var way=to-from;
                var near=s.People.FirstOrDefault(p=>p.Mobile && p.Ammo>0 && (who.Position-p.Position).sqrMagnitude<=p.RangeSquared &&
                    (from+way*Mathf.Clamp01(Vector2.Dot(p.Position-from,way)/Mathf.Max(1e-6f,way.sqrMagnitude))-p.Position).sqrMagnitude<=25);
                if (near==null) continue;
                if (began<0 && Now-struckAt>=10*Hz && !s.HoldFire && !s.People.Any(p=>p.FireUntil>Now))
                {
                    (began,shooter,stood,off)=(Now,who,s.Position,Vector2.Angle(near.TurretFacing,who.Position-near.Position));
                    outgunned=man && (who.Team.Armored || who.Airborne) && !Hurts(s,new Sighting(who,Now,"Round",who.Position));
                }
                struckAt=Now;
            }
            if (began<0) return;
            var hull=s.Leader;
            float angle=man ? 0 : Vector2.Angle(hull.TurretFacing,shooter.Position-hull.Position);
            bool replies=s.People.Any(p=>p.LastFired>=began) || outgunned && Hidden(s) || !man && (angle<30 || angle<off-10 ||
                (s.Position-stood).magnitude>2*hull.Driver.HalfLength || !shooter.Mobile || !game.Map.ClearView(hull.Position,s.Stats.Eye,shooter.Aperture,
                    shooter.Inside && shooter.Post>=0 ? Look.PortLevel(shooter.Building,shooter.Post) : shooter.EyeHeight(game.Map,Now)+shooter.FloorHeight,null,shooter.Building));
            if (s.People.All(p=>!p.Mobile)) { began=-1; return; }
            if (!replies && Now-began<30*Hz) return;
            string name=outgunned ? "outgunned squad" : man ? "squad" : "vehicle";
            string by=new[]{ 1,-1 }.Any(side=>side!=s.Side && game.Sections(side).Any(t=>t.Stats.Gunship && t.Leader.Airborne &&
                (t.Position-s.Position).magnitude<t.Vehicle.ArmedRange)) ? " under a gunship" : " without one";
            Add(name+by);
            Add(name+by+" s",(Now-began)/(double)Hz);
            Add(name+" shot at");
            Add(name+" reply s",(Now-began)/(double)Hz);
            if (!replies) Add(name+" no reply");
            else if (Now-began<=5*Hz) Add(name+" quick reply");
            began=-1;
        }

        static bool Hurts(Section s,Sighting hull) => s.People.Any(p=>p.Mobile && hull.CanAnswer(p.Member,p.Ammo,p.OnBack,p.Grenades,p.Position));
        bool Hidden(Section s)
        {
            if (!shooter.Mobile) return true;
            var look=new Look(shooter,Now,true);
            return !s.People.Any(p=>p.Mobile && look.Sees(game.Map,p,false));
        }

        // Fit, free to act and with something to do in reach: it moves, fires, works or tells the player why not.
        internal void Idles(Section s,string battle)
        {
            var unit=game.Desk(s.Side).Units[s.Id];
            string owner=oneOrder && s.Side==1 ? "player" : "computer";
            if (Standing.Counts(s,unit)) { Add("unit minutes",.5/60); Add(owner+" minutes",.5/60); }
            if (!standing.Idle(game,s,unit,air!=null)) return;
            Add(owner+" idle minutes",.5/60);
            if (said==standing.Since) return;
            said=standing.Since;
            Console.WriteLine($"idle\t{battle}\t{said/Hz}\t{s.Role}\t{s.Side}#{s.Id}\t{standing.Post.x:F0} {standing.Post.y:F0}\t{standing.Why}\t{unit.Task}\t{owner}");
            where[("idle",$"{s.Role}: {standing.Why}")]=where.GetValueOrDefault(("idle",$"{s.Role}: {standing.Why}"))+1;
        }
    }

    // ---- Under an attack helicopter

    static Sky air;

    sealed class Sky
    {
        const int From=3*60*Hz;
        readonly bool flown;
        Section hawk;
        Site pad;
        int next=From,ordered,read;
        Vector2 post;
        // Since when each weapon that reaches it has had it in sight, and when it last did.
        readonly Dictionary<Person,(int from,int last,bool fired)> passes=new();
        readonly Dictionary<Person,string> doing=new(); // When it last had it in sight.
        readonly Dictionary<Person,int> rounds=new();
        readonly Dictionary<int,Man> men=new();
        readonly Dictionary<int,(int first,int last)> hit=new();
        sealed class Man { internal int Seen; internal Vector2 At; internal bool Aims,Covered,Fit; internal Person Who; }

        internal Sky(bool flown) => this.flown=flown;

        internal void Step()
        {
            if (Now<next) return;
            if (hawk==null)
            {
                pad??=Pad();
                if (pad==null) return;
                var own=game.Of(1);
                var order=new Production(own,pad) { Role=Role.Apache };
                hawk=game.Add(1,order.Stats,"Hawk",order.Start(0),order:order);
                read=game.BattleEvents.Count;
                return;
            }
            Victims();
            var p=hawk.Leader;
            if (!p.Mobile || hawk.Wiped || p.Flight.Falling)
            {
                Close();
                Add("sky lost");
                (hawk,next)=(null,Now+60*Hz);
                return;
            }
            if (flown) Fly(p);
            if (!p.Airborne) return;
            Add("sky minutes",1/(60.0*Hz));
            foreach (var s in game.Sections(-1))
            {
                if (s.Isolated || s.Safe || s.Wiped) continue;
                foreach (var q in s.People)
                {
                    bool reaches=s.Stats.Human ? q.Member.AirLauncher && q.ATWeapon!=null :
                        s.Vehicle?.Gun!=null && s.Stats.MainWeapon==Weapon.Autocannon && !s.Stats.Helicopter;
                    if (reaches)
                    {
                        // A missile man's rifle doesn't reach it.
                        int left=s.Stats.Human ? q.BlastAmmo : q.Ammo;
                        if (rounds.TryGetValue(q,out int had) && left<had && q.Target==p && passes.TryGetValue(q,out var shot)) passes[q]=(shot.from,Now,true);
                        rounds[q]=left;
                    }
                    if (Now%5!=0 || !q.Mobile || q.Aboard) continue;
                    float gap=(q.Aperture-p.Position).magnitude, reach=s.Stats.Human ? reaches ? q.ATWeapon.Range : 0 : s.Vehicle?.Gun?.Range ?? 0;
                    if (gap>Mathf.Max(reach,hawk.Vehicle.ArmedRange) || !new Look(q,Now).Sees(game.Map,p,false)) continue;
                    if (reaches && gap<=reach && rounds[q]>0) doing[q]=$"{q.Team.Role} {(q.Reloading(Now) ? "reloads" : q.Target==p ? "aims" : q.Target!=null ? "has another target" : "has no target")}, {q.Duty}{(q.Team.HoldFire ? ", holds fire" : "")}{(q.Pinned ? ", pinned" : "")}{(q.Velocity.magnitude>.3f ? ", moves" : "")}, tube {q.Loading}";
                    if (reaches && gap<=reach && rounds[q]>0) passes[q]=passes.TryGetValue(q,out var pass) ? (pass.from,Now,pass.fired) : (Now,Now,false);
                    if (!s.Stats.Human || gap>hawk.Vehicle.ArmedRange) continue;
                    if (!men.TryGetValue(q.Key,out var man) || Now-man.Seen>20*Hz) men[q.Key]=man=new Man { At=q.Position,Who=q };
                    man.Seen=Now;
                    man.Aims|=q.Target==p;
                }
            }
            if (Now%5!=0) return;
            foreach (var man in men.Values) (man.Covered,man.Fit)=(man.Who.Inside || man.Who.InTrench || man.Who.Sheltered || man.Who.Pinned,man.Who.Mobile);
            foreach (var q in passes.Keys.ToArray()) if (Now-passes[q].last>5*Hz) End(q);
        }

        internal void Close() { foreach (var q in passes.Keys.ToArray()) End(q); }

        // Three seconds in sight are a chance: recognised, taken aim at, fired. Whoever let it go by has not answered.
        void End(Person q)
        {
            var pass=passes[q];
            passes.Remove(q);
            if (!pass.fired && pass.last-pass.from<3*Hz) return;
            Add("sky asked");
            if (pass.fired) return;
            Add("sky silent");
            string why=doing[q];
            where[("silent",why)]=where.GetValueOrDefault(("silent",why))+1;
        }

        // Hit after his squad had three seconds to do something, on his feet, and he neither aimed at it nor moved nor lay under cover.
        void Victims()
        {
            for (;read<game.BattleEvents.Count;read++)
            {
                var e=game.BattleEvents[read];
                if (e.Actor.Unit!=hawk.Id || e.Actor.Side!=1 || e.Victim.Side!=-1 || e.Kind is not (BattleOutcome.Killed or BattleOutcome.Wounded)) continue;
                var since=hit.TryGetValue(e.Victim.Unit,out var h) && Now-h.last<30*Hz ? h.first : Now;
                hit[e.Victim.Unit]=(since,Now);
                if (!men.TryGetValue(e.Victim.Key,out var man) || !man.Fit) continue;
                Add("sky victims");
                if (Now-since>=3*Hz && !man.Aims && !man.Covered && (man.Who.Position-man.At).magnitude<=6) Add("sky helpless");
            }
        }

        void Fly(Person p)
        {
            var unit=game.Desk(1).Units[hawk.Id];
            if (Now<ordered || p.Flight.Home || hawk.PausedFor!=OrderPause.None) return;
            ordered=Now+15*Hz;
            Vector2? best=null;
            foreach (var seen in game.Desk(1).Contacts.Values)
                if (!seen.Airborne && Now-seen.At<60*Hz && !seen.Stats.AirLauncher &&
                    (best is not Vector2 b || (seen.Position-p.Position).sqrMagnitude<(b-p.Position).sqrMagnitude)) best=seen.Position;
            if (best is not Vector2 at) return;
            var to=game.Map.Size.Clamp(at+(p.Position-at).normalized*70,20);
            if ((to-post).magnitude>25) game.Move(unit,post=to);
        }

        static Site Pad()
        {
            var own=game.Of(1);
            for (float r=25;r<Skirmish.BaseReach(own.Sites[0])+20;r+=2)
            for (int i=0;i<72;i++)
            for (int j=0;j<4;j++)
            {
                var at=own.Yard+Person.Rotate(Vector2.right,i*5)*r;
                float yaw=90*j;
                if (!game.Map.Size.Inside(at,Landing.PadRadius) || game.Placement(own,Works.Helipad,at,yaw,clearGrowth:false)!=null ||
                    game.Helicopters.PadError(own,at,false,yaw)!=null) continue;
                var work=new Assignment { Type=Works.Helipad,Side=1,Start=at,End=at,Yaw=yaw };
                game.Map.ClearGrowth(work,Now);
                game.Complete(work);
                return own.Sites[own.Sites.Count-1];
            }
            return null;
        }
    }

    // ---- Ambushes

    static class Ambush
    {
        internal static void Play(int seed,bool trace)
        {
            var random=new System.Random(seed*7919+3);
            bool launcher=seed%2==0, parked=seed/2%2==0;
            var role=new[]{ Role.AFV,Role.IFV,Role.Tank }[seed/4%3];
            string name=$"{seed}\t{(launcher ? "launcher" : "rifle")}\t{(parked ? "parked" : "moving")}\t{role}";
            game=new Skirmish(Vale.Load(seed/12%2==0 ? District.Foundry : District.RedSalt),new MatchRules(BattleMode.TownControl,versus:true,aiMask:0,
                alderFaction:(Faction)(seed/24%4),thornFaction:(Faction)((seed/24+1)%4)),seed);
            game.Viewer=1;
            game.StageEncounter(0);
            var map=game.Map;
            var houses=map.Structures.Where(b=>b.Holdable && !b.Collapsed && b.Side==0 && b.Service==null && game.Towns.Any(t=>t.Contains(b.Center))).ToArray();
            for (int tries=0;tries<400;tries++)
            {
                var house=houses[random.Next(houses.Length)];
                var spot=house.Center+Person.Rotate(Vector2.up,random.Next(360))*random.Next(30,70);
                if (!map.Size.Inside(spot) || !map.OnRoad(spot) || !map.ClearPlot(spot,3) ||
                    !map.ClearView(spot,2.2f,Vector2.MoveTowards(house.Center,spot,house.Half.magnitude+1),1.6f)) continue;
                var start=spot;
                var goal=spot;
                if (!parked)
                {
                    var town=game.Towns.OrderBy(t=>(t.Center-spot).sqrMagnitude).First().Center;
                    goal=spot+(town-spot).normalized*60;
                    if (!map.Routes.NearestReachable(spot,goal,Travel.Wheel,out goal,20) ||
                        !map.Routes.NearestReachable(spot,spot-(goal-spot).normalized*50,Travel.Wheel,out start,20) || !map.ClearPlot(start,3)) continue;
                }
                Stage(name,house,launcher ? Role.AntiArmor : Role.Sniper,role,start,goal,trace);
                return;
            }
            Console.WriteLine($"scene\t{name}\tnone\tno place");
        }

        static void Stage(string name,Structure house,Role shooter,Role role,Vector2 start,Vector2 goal,bool trace)
        {
            var theirs=game.StageCheck(-1,shooter,house.Door);
            string fault=game.GarrisonOrder(game.Desk(-1).Units[theirs.Id],house);
            if (fault!=null || !game.AdvanceUntil(90*Hz,()=>theirs.People.All(p=>p.AtPost))) { Console.WriteLine($"scene\t{name}\tnone\t{fault ?? "not at the window"}"); return; }
            var team=game.StageCheck(1,role,start);
            var hull=team.Leader;
            hull.Previous=hull.Position=start;
            bool goes=goal!=start;
            hull.Facing=hull.TurretFacing=goes ? (goal-start).normalized : Vector2.Perpendicular((house.Center-start).normalized);
            game.Tick();
            if (goes && !game.Move(game.Groups[team.Id],goal)) { Console.WriteLine($"scene\t{name}\tnone\torder refused"); return; }

            // It begins with the round, or with the launcher they have in sight before it fires.
            int begun=-1, looked=-1, shot=-1, hidden=-1, acted=0, worst=0, threatened=-Hz*60, from=-1;
            float first=180, before=180;
            bool away=false;
            string cause="";
            for (int t=0;t<60*Hz && (begun<0 || t-begun<20*Hz);t++)
            {
                game.Tick();
                if (!hull.Mobile || hull.Crew.Disabled || theirs.People.All(p=>!p.Mobile)) break;
                bool seen=theirs.People.Any(p=>p.Mobile && InView(p)), threat=false, fires=false;
                foreach (var s in game.AllShots)
                {
                    if (s.Tick!=Now) continue;
                    if (s.Side>0) fires|=Vector2.Angle(s.Impact.Ground()-s.Muzzle.Ground(),house.Center-s.Muzzle.Ground())<20;
                    else if (theirs.People.Any(p=>p.Key==s.Shooter) && Passes(s.Muzzle,s.Impact)<5 && Noticed(s))
                    {
                        threat=true;
                        if (begun<0) (begun,cause)=(t,s.Weapon.ToString());
                    }
                }
                if (begun<0 && hull.Target!=null && Found() && theirs.People.Contains(hull.Target)) (begun,cause)=(t,"seen");
                float angle=Vector2.Angle(new Motion(hull,1,Now,forView:true).TurretFacing,house.Center-hull.Position);
                if (begun>=0)
                {
                    if (t==begun) (first,acted)=(angle,t);
                    // In somebody's sights it fires, loads, drives, brings its gun round or is out of view. Everything else is sitting there.
                    threat|=theirs.People.Any(p=>p.Launcher && p.Mobile && !p.Ducked && p.Target==hull && InView(p));
                    // Nor does it look on with whoever shot at it before its own gun.
                    threat|=hull.Target is { Mobile:true, Ducked:false } met && Found() && theirs.People.Contains(met) && InView(met);
                    if (threat && seen)
                    {
                        // The clock starts with the threat. What came before it was no time to do anything about it.
                        if (t-threatened>Laws.OpeningSeconds*Hz) acted=t;
                        threatened=t;
                        worst=Math.Max(worst,t-acted);
                    }
                    if (fires || Now<hull.NextRound || !seen || hull.Velocity.sqrMagnitude>.04f || angle<before-.2f && angle>5) acted=t;
                    if (fires && shot<0) shot=t;
                    if (!seen && hidden<0) hidden=t;
                    // Out of their sight is an answer too, and whoever has somebody else in his sights finishes that first.
                    // After either the clock starts again with the next threat.
                    if (!seen || hull.Target!=null && Found() && !theirs.People.Contains(hull.Target)) away=true;
                    else if (threat) away=false;
                    if (looked<0 && away) (from,first)=(t,angle);
                    if (looked<0 && (angle<30 || angle<first-10)) looked=t;
                }
                before=angle;
                if (trace && (t%10==0 || fires || threat)) Console.WriteLine($"  {(t-begun)/(float)Hz:F1} s at {hull.Position:F1} {(seen ? "in view" : "hidden")} {hull.Velocity.magnitude:F1} m/s turret {angle:F0} off, target {hull.Target?.Team.Role}{(hull.Target?.Ducked==true ? " ducked" : "")}, {hull.Injuries} hits, {game.Groups[team.Id].Activity}{(fires ? " FIRES" : "")}{(threat ? " THREAT" : "")}, sits {(t-acted)/(float)Hz:F1}");
            }
            string After(int t) => t<0 ? "-" : ((t-begun)/(float)Hz).ToString("F1");
            Console.WriteLine($"scene\t{name}\t{(begun<0 ? "quiet" : cause)}\t{(looked<0 ? away ? "away" : "-" : ((looked-Math.Max(begun,from))/(float)Hz).ToString("F1"))}\t{After(shot)}\t{After(hidden)}\t{worst/(float)Hz:F1}\t{(hull.Mobile && !hull.Crew.Disabled ? "fit" : "lost")}\t{(house.Center-hull.Position).magnitude:F0}");

            // Until then they are still searching for him.
            bool Found() => Now>=hull.AcquiredAt;

            // Under armour nobody hears a bullet go by. One that strikes the hull they do, and whoever is out in the open hears both.
            bool Noticed(in Shot s) => !Laws.Small(s.Weapon) || s.Strike==Strike.Armor || team.Vehicle?.Armored!=true || team.Vehicle.OpenGun && hull.Crew.Occupant(1)>=0;

            // Metres from the middle of the hull. A round well over its roof is meant for somebody else.
            float Passes(Vector3 from,Vector3 to)
            {
                var middle=hull.Position.World(game.Map.SightBase(hull.Position,null)+.5f*team.Stats.Eye);
                var way=to-from;
                return (from+way*Mathf.Clamp01(Vector3.Dot(middle-from,way)/Mathf.Max(1e-6f,way.sqrMagnitude))-middle).magnitude;
            }

            // From his own storey, and not through smoke.
            bool InView(Person p)
            {
                var room=p.Inside && p.Post>=0 ? p.Building : null;
                float eye=room==null ? 1.5f+p.FloorHeight : Look.PortLevel(room,p.Post), roof=team.Stats.Eye;
                var map=game.Map;
                return map.ClearView(hull.Position,roof,p.Aperture,eye,null,p.Building) &&
                    map.ClearSmoke(p.Aperture.World(map.SightBase(p.Aperture,p.Building)+eye),hull.Position.World(map.SightBase(hull.Position,null)+roof));
            }
        }
    }
}
