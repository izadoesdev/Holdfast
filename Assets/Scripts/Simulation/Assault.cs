using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum AssaultStep : byte { Planned, Forming, Firing, Smoke, Closing, Grenades, Running }

    // What an attack goes for and covering fire is kept on: something the enemy fires from in a number of places, the first 64
    // of which are counted as bits. The places of a house are its windows, and the way in is the door.
    internal interface IStrongpoint
    {
        Vector2 Center { get; }
        bool Contains(Vector2 at,float margin);
        // It can be attacked, and this side doesn't have it already.
        bool Open(Skirmish game,int side);

        int Places { get; }
        Vector2 Place(int i);
        // The one a reported enemy fires from, or -1.
        int PlaceOf(in Sighting seen);
        bool Faces(int i,Vector2 at);
        // In view from there, or from this window of a house of our own.
        bool Shows(Battlefield map,int i,Vector2 at,float eye,Structure room=null,int post=-1);
        // Where a round for it has to go, if this soldier can get one there at all, and those he must leave alone for our own people.
        bool Aim(Skirmish game,in Look look,int i,Vector3 muzzle,out Vector3 end,Battlefield.SurveyMask survey=null);
        ulong Masked(Skirmish game,Person shooter);

        // Where a squad coming from there goes in, and which way that looks. The shortest, the best and the longest run to it.
        (Vector2 at,Vector2 outward) Entry(Vector2 from,ulong manned);
        (float least,float best,float most) Run(bool screened);
        // How far short of it they go to ground and wait for the bang of their own grenades. 0 to run straight in.
        float Halt { get; }
        bool Taken(Section squad);
    }

    public sealed partial class Structure : IStrongpoint
    {
        Vector2 IStrongpoint.Center => Center;
        bool IStrongpoint.Open(Skirmish game,int side) => CanAdapt && !Collapsed && Service==null && game.Rules.Hostile(Side,side);
        int IStrongpoint.Places => Mathf.Min(64,Holders.Length);
        Vector2 IStrongpoint.Place(int i) => PortOrigin(i);
        int IStrongpoint.PlaceOf(in Sighting seen) => (uint)seen.Post<64 && Contains(seen.Position,.5f) ? seen.Post : -1;
        bool IStrongpoint.Faces(int i,Vector2 at) => Faces(i,at,readOnly:true);
        bool IStrongpoint.Shows(Battlefield map,int i,Vector2 at,float eye,Structure room,int post) => room==null
            ? Look.Through(map,this,i,at,eye,planning:Commander.Planning)
            : Look.Through(map,room,post,default,0,this,i,planning:Commander.Planning);
        bool IStrongpoint.Aim(Skirmish game,in Look look,int i,Vector3 muzzle,out Vector3 end,Battlefield.SurveyMask survey) =>
            game.OpenWindow(look,this,i,muzzle,out end,survey);
        ulong IStrongpoint.Masked(Skirmish game,Person shooter) => game.OwnWindows(this,shooter.Team.Side);

        (Vector2 at,Vector2 outward) IStrongpoint.Entry(Vector2 from,ulong manned) =>
            (Door,(ToWorld(Vector2.down)-ToWorld(Vector2.zero)).normalized);
        // Nearer the squad forms up under the windows, farther out it arrives one by one. Smoke makes the longer run the better one.
        (float least,float best,float most) IStrongpoint.Run(bool screened) => (9,screened ? 26 : 17,36);
        float IStrongpoint.Halt => 0;
        bool IStrongpoint.Taken(Section squad) => squad.Garrison==this;
    }

    // A stretch of trench, as the ground shows it to both sides. Its places lie a few steps apart along the floor, and a squad
    // goes in at the nearest one where somebody has been reported.
    internal sealed class TrenchLine : IStrongpoint
    {
        internal const float Reach=15, Gap=3, Abreast=3;
        readonly Skirmish game;
        readonly Vector2[] places;
        internal TrenchLine(Skirmish game,Vector2[] places) { this.game=game; this.places=places; }

        public Vector2 Center => places[0];
        public bool Contains(Vector2 at,float margin) => Nearest(at,margin)>=0;
        public bool Open(Skirmish _,int side) => !game.Cleared(this,side);
        public int Places => places.Length;
        public Vector2 Place(int i) => places[i];
        public int PlaceOf(in Sighting seen) => seen.Stats.Human ? Nearest(seen.Position,.5f) : -1;
        public bool Faces(int i,Vector2 at) => true;
        // The head of a man standing in it is what shows.
        public bool Shows(Battlefield map,int i,Vector2 at,float eye,Structure room,int post)
        {
            float head=Skirmish.HeadHeight(map,places[i]);
            return room==null ? map.ClearView(at,eye,places[i],head,Commander.Planning) :
                Look.Through(map,room,post,places[i],head,planning:Commander.Planning);
        }
        public bool Aim(Skirmish game,in Look look,int i,Vector3 muzzle,out Vector3 end,Battlefield.SurveyMask survey) =>
            game.HeadAim(look,places[i],muzzle,out end,survey);
        public ulong Masked(Skirmish game,Person shooter) => game.Lifted(this,shooter);

        public (Vector2 at,Vector2 outward) Entry(Vector2 from,ulong manned)
        {
            int best=Mathf.Max(0,Nearest(from,float.PositiveInfinity,manned));
            return (places[best],(from-places[best]).normalized);
        }
        public (float least,float best,float most) Run(bool screened) => (Halt+Abreast,45,75);
        // As far back as the outermost of six in line can still throw a grenade at whoever was reported at the way in.
        public float Halt => Mathf.Sqrt(Laws.Square(Person.LongThrow)-Laws.Square(3*Abreast+Gap*.5f));
        public bool Taken(Section squad) => squad.TrenchOrder==squad.LastOrder;

        int Nearest(Vector2 at,float margin,ulong manned=0)
        {
            float best=Gap*.5f+Battlefield.TrenchFloorRadius+margin;
            int found=-1;
            best*=best;
            for (int i=0;i<places.Length;i++)
                if ((manned==0 || (manned>>i&1)!=0) && (places[i]-at).sqrMagnitude is var gap && gap<best)
                {
                    best=gap;
                    found=i;
                }
            return found;
        }
    }

    // An attack on something the enemy holds. One squad lines up a short run from it, everybody with a view of the places he
    // fires from keeps them under fire, smoke goes out and the squad runs. What the player sees before the order is the plan that is carried out.
    internal sealed class AssaultPlan
    {
        internal struct Support
        {
            internal Group Unit;
            internal Vector2 At;
            // Covers from where it is, because it needn't move or has got there.
            internal bool Stays;
            // The order this attack gave it. Any other one takes the unit out.
            internal int Serial;
        }

        internal IStrongpoint Target;
        internal Structure House => Target as Structure;
        internal AssaultStep Step;
        // The squad that runs, and the one that went into the trench after it.
        internal Group Runners, Follower;
        // A town order stages together, then crosses one start line at a time.
        internal int After=-1;
        internal List<(Group unit,int issued)> Reserve;
        // The middle of the start line, the way they set off and where they go in.
        internal Vector2 StepOff, Toward, Entry;
        internal Vector2? Smoke;
        // The covering party can go round the windows on its way to a firing position.
        internal Vector2 Approach => House==null ? Entry : default;
        internal Vector2 Halt => Entry-Toward*Target.Halt;
        internal (Vector2 at,float reach) Goal => Step<AssaultStep.Closing ? (StepOff,10) : (Entry,Target.Halt+5);
        internal readonly List<Support> Supports=new();
        // The run's own order, how many set out, when this step began and how long it may take. With grenades, when they get up.
        internal int Serial, Strength, Since, Until;
        // When support opened fire, 0 for none, when a round of theirs last passed one of the places, and when the run last had a chance.
        internal int Fire, Passed, Alive;
        internal (Vector3 point,float strain,bool pinned)[] Pressure;
        internal List<Vector2> Landings;

        internal void Begin(IStrongpoint target)
        {
            Target=target;
            Step=AssaultStep.Planned;
            Runners=Follower=null;
            After=-1;
            Reserve=null;
            StepOff=Toward=Entry=default;
            Smoke=null;
            Pressure=null;
            Landings=null;
            Supports.Clear();
            Serial=Strength=Since=Until=Fire=Passed=Alive=0;
        }

        internal void Enter(AssaultStep step,int tick)
        {
            if (step==AssaultStep.Grenades) Until=0;
            if (step==AssaultStep.Running)
            {
                Landings=null;
                Until=Step==AssaultStep.Grenades ? Runners.OrderDue : 0;
            }
            Step=step;
            Since=Alive=tick;
        }

        internal bool Takes(Group g)
        {
            if (g==Runners) return true;
            foreach (var support in Supports) if (support.Unit==g) return true;
            return false;
        }
    }

    public sealed partial class Skirmish
    {
        readonly List<AssaultPlan> assaults=new();

        // In front of the outermost man, and never in line with the run.
        const float LaneRoom=8;
        const float WatchHeight=1.1f;
        const int AssaultReview=5;
        const int SmokeFill=30, FirePause=Laws.RefreshSeconds*Production.TicksPerSecond;
        // How long to wait for effective supporting fire or for the runners to get back up.
        const int LongestWait=16*Production.TicksPerSecond;
        // Allow longer to prepare a pair of throws than a single smoke throw.
        const int ThrowWait=2*Production.TicksPerSecond, VolleyWait=3*Production.TicksPerSecond;
        // Half the squad down or pinned with nobody covering. After this long the run has failed.
        const int LostRun=8*Production.TicksPerSecond, LongestAttack=150*Production.TicksPerSecond;

        // Reads the last reports of the selected units, the enemies on this side's own desk and the public map. Changes nothing.
        // False with nobody reported there, or nobody selected who can go in.
        internal bool PlanAssault(List<Group> selection,IStrongpoint target,AssaultPlan plan,bool town=false,Vector2 front=default)
        {
            plan.Begin(target);
            if (selection==null || selection.Count==0 || target==null) return false;
            int side=selection[0].Side;
            if (!HeldByEnemy(target,side)) return false;
            if ((town || front!=default) && target is Structure house)
            {
                // A stale report must not reveal a change of hands or a hidden conversion.
                if (!house.CanAdapt || house.Service?.SeenBy(side)==true ||
                    Desk(side).Units.Exists(g=>g.Garrison==house.Id && g.Held>0)) return false;
            }
            else if (!target.Open(this,side)) return false;
            ulong manned=Reported(target,side);

            float least=float.PositiveInfinity;
            foreach (var g in selection)
            {
                if (g.Side!=side || !CanStorm(g,out int fit,out bool grenades)) continue;
                var from=Departure(g);
                var entry=target.Entry(from,manned).at;
                // Machine guns do more from the outside, and a squad with a view of the enemy is better left there.
                float cost=(from-entry).magnitude/8-2*fit+(g.Role==Role.Guard ? 8 : 0)+(grenades ? 0 : 4)+
                    (selection.Count>1 && PlacesFrom(g,target,manned==0 ? ~0ul : manned)!=0 ? 4 : 0);
                if (cost>=least) continue;
                least=cost;
                plan.Runners=g;
            }
            if (plan.Runners==null) return false;

            bool smoke=CarriesSmoke(plan.Runners);
            if (StartLine(plan,manned,smoke,front) is not Vector2 start) return false;
            Aim(plan,start,smoke);

            if (town) return true;
            ulong above=OverRun(plan);
            foreach (var g in selection)
                if (g!=plan.Runners && g.Side==side && SupportFrom(g,plan,manned,above) is { } support)
                    plan.Supports.Add(support);
            return true;
        }

        static ulong OverRun(AssaultPlan plan) => Facing(plan.Target,plan.StepOff)|
            Facing(plan.Target,Vector2.Lerp(plan.StepOff,plan.Entry,.5f));

        void Aim(AssaultPlan plan,Vector2 start,bool smoke)
        {
            var way=plan.Entry-start;
            float run=way.magnitude;
            plan.StepOff=start;
            plan.Toward=way.normalized;
            // Halfway, a little upwind, so that it stands across the run when the first man gets there.
            plan.Smoke=smoke && run>=14 ? start+plan.Toward*Mathf.Min(run*.5f,SmokeRange-2)-Battlefield.Breeze.Ground()*.6f : null;
        }

        readonly List<Sighting> assaultThreats=new();

        // Everybody else who could fire at them on the way, as this side knows it now. Whoever needs them asks again: the player looks
        // at plans for other places while an attack goes on.
        List<Sighting> Threats(IStrongpoint target,int side)
        {
            assaultThreats.Clear();
            var desk=Desk(side);
            float most=target.Run(true).most;
            foreach (var seen in desk.Contacts.Values)
                if (!target.Contains(seen.Position,.5f) && !desk.Withdrawn(seen) &&
                    (seen.Position-target.Center).sqrMagnitude<=Laws.Square(seen.Stats.DirectRange+most)) assaultThreats.Add(seen);
            return assaultThreats;
        }

        Vector2 Departure(Group g) => g.Garrison>=0 && g.Garrison<Map.Structures.Count ? Map.Structures[g.Garrison].Door : g.Position;

        bool HeldByEnemy(IStrongpoint target,int side)
        {
            var desk=Desk(side);
            foreach (var seen in desk.Contacts.Values)
                if (seen.Stats.Human && target.Contains(seen.Position,.5f) && !desk.Withdrawn(seen)) return true;
            return false;
        }

        bool CanStorm(Group g,out int fit,out bool grenades)
        {
            fit=0;
            grenades=false;
            if (!Able(g) || !g.HasReports || !g.Stats.AssaultSquad && g.Role!=Role.Engineer) return false;
            foreach (ref readonly var p in g.Reports)
            {
                if (!p.CanReport || p.Condition==Condition.Injured || p.Ammo<=0) continue;
                ++fit;
                grenades|=p.Grenades>0;
            }
            return fit>1;
        }

        // How far this soldier can keep somebody down, as last reported. The cannon of a tank doesn't count: its machine guns do this.
        static float CoverRange(Group g,in PersonReport p) =>
            !p.CanReport ? 0 : g.Vehicle!=null ? p.RakeRange : p.Ammo>0 ? p.WeaponRange : 0;

        static float CoverRange(Group g)
        {
            float reach=0;
            foreach (ref readonly var p in g.Reports) reach=Mathf.Max(reach,CoverRange(g,p));
            return reach;
        }

        static bool CarriesSmoke(Group g)
        {
            foreach (ref readonly var p in g.Reports)
                if (p.CanReport && p.Kit.Carried==Special.Smoke) return true;
            return false;
        }

        // Ground a short, straight run from the way in, out of sight of the enemy there and of anybody else if there is such a place.
        Vector2? StartLine(AssaultPlan plan,ulong manned,bool smoke,Vector2 front=default)
        {
            var squad=plan.Runners;
            var target=plan.Target;
            var from=Departure(squad);
            var (entry,outward)=target.Entry(from,manned);
            plan.Entry=entry;
            var (least,ideal,most)=target.Run(smoke);
            var threats=Threats(target,squad.Side);
            float best=float.PositiveInfinity;
            Vector2? chosen=null;
            if (squad.Garrison<0 && !squad.EnRoute) Try(from,-3);
            for (int i=0;i<11;i++)
            {
                float turn=(i+1)/2*15*((i&1)==0 ? 1 : -1);
                var way=Person.Rotate(outward,turn);
                for (int k=0;k<4;k++)
                {
                    float run=ideal+(k switch { 0=>0, 1=>-6, 2=>7, _=>-10 });
                    if (run<least || !Map.Routes.Nearest(MoveGoal(entry+way*run),Travel.Foot,out var at,3)) continue;
                    Try(at,front==default ? .2f*Mathf.Abs(turn) : 0);
                }
            }
            // A yard can hide the door from every point on the arc. Try the last clear leg of the actual foot route.
            if (chosen==null && plan.House!=null)
            {
                var path=new List<Vector2>();
                if (Map.Routes.Plan(from,entry,Travel.Foot,path,exact:true))
                {
                    least=0;
                    if (from!=entry && squad.Garrison<0) Try(from,0);
                    foreach (var bend in path)
                        if (bend!=entry) Try(bend,0);
                }
            }
            return chosen;

            void Try(Vector2 at,float cost)
            {
                float run=(at-entry).magnitude;
                if (run<least || run>most) return;
                // For a drawn approach, score the turn from the arrow instead of the door normal.
                if (front!=default) cost+=.2f*BattleMath.Angle(front,entry-at);
                cost+=.35f*Mathf.Abs(run-ideal)+.12f*(at-from).magnitude;
                if (cost>=best || !Map.Routes.OpenSegment(at,entry,Travel.Foot) ||
                    !Map.Routes.ParkedClear(at,entry,Travel.Foot,knownTo:Rules.Alliance(squad.Side)) || !Map.Routes.Reachable(from,at,Travel.Foot)) return;
                foreach (var field in Of(squad.Side).MarkedFields)
                    if (field.Threatens(true,squad.Side) && Battlefield.DistanceToLine(field.Point,at,entry)<=Minefields.Radius+1) return;
                // Every place over the run is a rifle, wherever they stand now.
                var middle=Vector2.Lerp(at,entry,.5f);
                for (int i=target.Places-1;i>=0 && cost<best;i--)
                {
                    bool held=(manned>>i&1)!=0;
                    if (target.Faces(i,middle)) cost+=held ? 1.5f : .5f;
                    if (target.Faces(i,at) && target.Shows(Map,i,at,WatchHeight)) cost+=held ? 2.5f : 1;
                }
                if (Map.RefugeGround(at,out _,out bool floor,squad.Side) && (floor || Person.Screens(Map,at,target.Center,squad.Side))) cost-=4;
                for (int i=0;i<threats.Count && cost<best;i++)
                    if (Sees(Map,threats[i],at,Ticks)) cost+=4;
                if (cost>=best) return;
                best=cost;
                chosen=at;
            }
        }

        static bool Sees(Battlefield map,in Sighting enemy,Vector2 at,int tick) =>
            Look.InReach((enemy.Position-at).sqrMagnitude,enemy.CoverageIn(map,tick)) &&
            map.ClearView(enemy.Position,enemy.Stats.Eye,at,WatchHeight,Commander.Planning,map.StructureAt(enemy.Position));

        // The places among those wanted that a unit can fire at, from its own windows or from where its people were last reported: the
        // gun reaches the middle of the target, by which the order to fire goes, and the place, and they can make out somebody there.
        internal ulong PlacesFrom(Group g,IStrongpoint target,ulong wanted)
        {
            ulong seen=0;
            var room=g.Garrison>=0 ? Map.Structures[g.Garrison] : null;
            float sight=Laws.SurveySight(g,room!=null,Map,Ticks);
            foreach (ref readonly var p in g.Reports)
            {
                float reach=CoverRange(g,p);
                if ((target.Center-p.Aperture).sqrMagnitude>reach*reach) continue;
                if (room==null) seen|=PlacesFrom(p.Position,CoverEye(g,p.Sheltered),target,wanted&~seen,reach,sight);
                else if (p.Building==room.Id && room.HasPort(p.Post))
                    for (int i=target.Places-1;i>=0;i--)
                        if (((wanted&~seen)>>i&1)!=0 && (target.Place(i)-room.PortOrigin(p.Post)).sqrMagnitude is var gap &&
                            gap<=reach*reach && Look.InReach(gap,sight,target as Structure,i) &&
                            target.Shows(Map,i,default,0,room,p.Post)) seen|=1ul<<i;
                if (seen==wanted) break;
            }
            return seen;
        }

        // On one knee, or up to look over whatever he has taken cover behind.
        static float CoverEye(Group g,bool sheltered) => g.Stats.Human && !sheltered ? WatchHeight : g.Stats.Eye;

        ulong PlacesFrom(Vector2 at,float eye,IStrongpoint target,ulong wanted,float reach,float sight)
        {
            ulong seen=wanted&Facing(target,at,reach*reach);
            for (int i=0;i<64 && seen>>i!=0;i++)
                if ((seen>>i&1)!=0 && (!Look.InReach((target.Place(i)-at).sqrMagnitude,sight,target as Structure,i) ||
                    !target.Shows(Map,i,at,eye))) seen&=~(1ul<<i);
            return seen;
        }

        // Where this unit covers the run best. It stays put if it is hardly better off anywhere else.
        AssaultPlan.Support? SupportFrom(Group g,AssaultPlan plan,ulong manned,ulong above)
        {
            float reach=CoverRange(g), sight=Laws.SurveySight(g,false,Map,Ticks);
            if (!CanCover(g) || reach==0) return null;
            var target=plan.Target;
            // A reported man over the run counts most. Anybody can move up to an empty place.
            ulong wanted=manned|above;
            float Worth(ulong places) => 1.5f*Bits(places&above)+2*Bits(places&manned)+4*Bits(places&manned&above);
            float all=Worth(wanted);
            if (all==0) return null;
            var from=Departure(g);
            var axis=-plan.Toward;
            bool human=g.Stats.Human;
            var threats=Threats(target,g.Side);
            // The run waits until half of those over it are held down. Who can't fire at that many covers nobody from there.
            ulong needed=manned&above;
            bool Holds(ulong places) => places!=0 && 2*Bits(places&needed)>=Bits(needed);
            float best=float.NegativeInfinity;
            Vector2? chosen=null;
            bool stays=false;
            ulong here=!g.EnRoute && ClearOfRun(g.Position) ? PlacesFrom(g,target,wanted) : 0;
            if (Holds(here))
            {
                // From behind, 12.6 of 24 staged attacks on a trench succeed, from beside the run 17.0 (FORMULAS).
                best=(Beside(g.Position) ? 10 : 7.4f)*Worth(here)/all+2.5f+Elsewhere(g.Position);
                chosen=g.Position;
                stays=true;
            }
            for (int i=0;i<8;i++)
            for (int k=0;k<5;k++)
                Try(i,(human ? 36 : 50)+k*11);
            // If streets block every distant position, look on the flanks of the run itself.
            if (chosen==null && human && plan.House!=null)
                for (int i=0;i<8;i++) Try(i,(plan.Entry-plan.StepOff).magnitude);
            return chosen is Vector2 place ? new AssaultPlan.Support { Unit=g, At=place, Stays=stays } : null;

            void Try(int i,float range)
            {
                float turn=(i/2) switch { 0=>45, 1=>60, 2=>35, _=>85 }*((i&1)==0 ? 1 : -1);
                var at=MoveGoal(plan.Entry+Person.Rotate(axis,turn)*range);
                float score=9.5f-.06f*(at-from).magnitude-(i/2)*.4f+Elsewhere(at);
                if (score<=best || !Map.Routes.NearestReachable(from,at,g.Stats.Travel,out at,5) || !ClearOfRun(at) || !Beside(at) ||
                    Map.StructureAt(at,human ? .6f : 3)!=null) return;
                foreach (var enemy in threats)
                    if (score>best && Sees(Map,enemy,at,Ticks)) score-=human || !enemy.Stats.Human || enemy.Shape==Role.AntiArmor ? 1.5f : .3f;
                if (score<=best) return;
                bool sheltered=false;
                if (human && Map.RefugeGround(at,out sheltered,out bool floor,g.Side) && (floor || Person.Screens(Map,at,target.Center,g.Side))) score+=1;
                ulong seen=PlacesFrom(at,CoverEye(g,sheltered),target,wanted,reach,sight);
                score-=10*(1-Worth(seen)/all);
                if (score<=best || !Holds(seen)) return;
                best=score;
                chosen=at;
                stays=false;
            }

            // Fire from beside the run, never along it. From behind it only helps as far as the halt.
            bool ClearOfRun(Vector2 at) => Battlefield.DistanceToLine(at,plan.StepOff,plan.Entry)>=LaneRoom && (target.Halt>0 || Beside(at));

            bool Beside(Vector2 at)
            {
                var way=at-plan.Entry;
                return Vector2.Dot(way,axis)<.93f*way.magnitude;
            }

            // Two units on opposite sides of the run see into more rooms than two next to each other.
            float Elsewhere(Vector2 at)
            {
                float cost=0;
                foreach (var other in plan.Supports)
                {
                    if ((other.At-at).sqrMagnitude<12*12) cost-=6;
                    else if (Vector2.Dot((other.At-plan.Entry).normalized,(at-plan.Entry).normalized)>.8f) cost-=2;
                }
                return cost;
            }
        }

        static int Bits(ulong places)
        {
            int count=0;
            for (;places!=0;places&=places-1) ++count;
            return count;
        }

        // A drag orders the reported positions from the near edge to the far edge.
        // Pick runners first so a covering role cannot consume the next assault squad.
        internal List<MovePlace> PlanTown(List<Group> selection,Town town,Vector2 front,List<AssaultPlan> plans)
        {
            plans.Clear();
            if (selection.Count==0 || front==default || town==null || !Rules.Towns) return null;
            var desk=Desk(selection[0].Side);
            var targets=new List<IStrongpoint>();
            foreach (var seen in desk.Contacts.Values)
            {
                if (!seen.Stats.Human || !town.Contains(seen.Position) || desk.Withdrawn(seen)) continue;
                bool known=false;
                foreach (var target in targets) if (target.Contains(seen.Position,.5f)) { known=true; break; }
                if (known) continue;
                var point=Map.StructureAt(seen.Position,.5f) ?? (IStrongpoint)TrenchAt(seen.Position);
                if (point==null) continue;
                int i=targets.Count;
                while (i>0 && Vector2.Dot(point.Center-targets[i-1].Center,front)<0) --i;
                targets.Insert(i,point);
            }
            var free=new List<Group>(selection);
            var lines=new List<(ulong manned,ulong above)>();
            foreach (var target in targets)
            {
                var plan=new AssaultPlan();
                if (!PlanAssault(free,target,plan,town:true)) continue;
                lines.Add((Reported(target,selection[0].Side),OverRun(plan)));
                if (plans.Count>0) plan.After=plans[^1].Runners.Id;
                plans.Add(plan);
                free.Remove(plan.Runners);
                if (free.Count==0) break;
            }
            if (plans.Count==0) return null;
            // Give each covering unit to the least supported position it can actually see.
            var reserve=new List<Group>();
            foreach (var g in free)
            {
                AssaultPlan best=null;
                AssaultPlan.Support cover=default;
                for (int i=0;i<plans.Count;i++)
                {
                    var plan=plans[i];
                    if (best!=null && best.Supports.Count<=plan.Supports.Count) continue;
                    if (SupportFrom(g,plan,lines[i].manned,lines[i].above) is not { } support) continue;
                    best=plan;
                    cover=support;
                }
                if (best==null) reserve.Add(g);
                else best.Supports.Add(cover);
            }
            return SupportPlaces(reserve,plans[0].StepOff,front);
        }

        internal string TownOrder(List<Group> selection,Vector2 center,Vector2 front)
        {
            var town=System.Array.Find(towns,t=>t.Center==center);
            var plans=new List<AssaultPlan>();
            var reserve=PlanTown(selection,town,front,plans);
            if (reserve==null) return "Nobody has seen an enemy there to storm";
            foreach (var g in selection) LeaveAssault(g);
            foreach (var plan in plans) Begin(plan);
            MoveReserve(plans[0],reserve,front);
            return null;
        }

        void MoveReserve(AssaultPlan plan,List<MovePlace> reserve,Vector2 front)
        {
            foreach (var p in reserve)
            {
                var g=p.Unit;
                if ((p.Refusal ?? MoveOrder(g,p.Point,false,front,null)) is string error)
                    Desk(g.Side).LogAt(Ticks,DeskUpdate.AttackStopped,g.Call+" / Reserve held / "+error,true,g.Position,unit:g.Id);
                else (plan.Reserve??=new()).Add((g,g.Issued));
            }
        }

        internal List<MovePlace> PlanStorm(List<Group> selection,IStrongpoint target,Vector2 front,AssaultPlan plan) =>
            PlanAssault(selection,target,plan,front:front)
                ? SupportPlaces(selection.FindAll(g=>!plan.Takes(g)),plan.StepOff,plan.Toward) : null;

        // The same plan, carried out from here on without another word from the player.
        internal string AssaultOrder(List<Group> selection,IStrongpoint target,Vector2 front=default)
        {
            var plan=new AssaultPlan();
            var reserve=PlanStorm(selection,target,front,plan);
            if (reserve==null) return "Nobody here can storm this";
            foreach (var g in selection) LeaveAssault(g);
            Begin(plan);
            MoveReserve(plan,reserve,plan.Toward);
            return null;
        }

        // Check the fire when the order reaches the squad. An independent covering party keeps its own orders.
        void CoveredEntry(Section team,Group unit,Structure house)
        {
            IStrongpoint target=house;
            if (unit.Assault!=null || team.HoldFire || team.Garrison!=null || !house.CanAdapt || house.Service!=null ||
                DistanceSquared(team.Position,house.Door)>Laws.Square(target.Run(true).most) ||
                !CanStorm(unit,out _,out _) || !HeldByEnemy(target,team.Side)) return;
            foreach (var guns in Teams(team.Side))
            {
                if (guns==team || guns.SuppressArea is not { } fire || fire.house!=house) continue;
                foreach (var p in guns.People)
                {
                    if (!p.Mobile || p.LastSuppression<fire.since || Ticks-p.LastSuppression>=FirePause) continue;
                    var plan=new AssaultPlan { Target=house, Runners=unit, Entry=house.Door, Serial=team.LastOrder,
                        Fire=p.LastSuppression, Passed=p.LastSuppression };
                    Aim(plan,team.Position,false);
                    plan.Enter(AssaultStep.Running,Ticks);
                    team.Accepted.StepOff=plan.StepOff;
                    team.Accepted.Entry=plan.Entry;
                    team.Accepted.Covered=true;
                    Begin(plan);
                    return;
                }
            }
        }

        // Carries out a plan just as it was worked out.
        internal void Begin(AssaultPlan plan)
        {
            for (int i=assaults.Count-1;i>=0;i--)
            {
                var other=assaults[i];
                if (other.Takes(plan.Runners) || plan.Supports.Exists(s=>other.Takes(s.Unit))) EndAssault(i);
            }
            assaults.Add(plan);
            plan.Pressure=new (Vector3,float,bool)[plan.Supports.Count==0 ? 0 : plan.Target.Places];
            if (plan.Pressure.Length>0 && plan.House!=null) SurveyForSuppression(plan.Runners.Side);
            for (int i=0;i<plan.Pressure.Length;i++)
            {
                var at=plan.Target.Place(i);
                float height=plan.House is { } house
                    ? WindowHeight(at,house,i,suppressionSurvey,out _)
                    : Map.Elevation(at)+HeadHeight(Map,at);
                plan.Pressure[i].point=at.World(height);
            }
            CanStorm(plan.Runners,out plan.Strength,out _);
            plan.Runners.Assault=plan;
            if (plan.Step==AssaultStep.Running) return;
            float way=FormUp(plan,waitForCover:plan.House!=null && plan.Supports.Exists(HoldsDown));
            for (int i=0;i<plan.Supports.Count;i++)
            {
                var support=plan.Supports[i];
                Team(support.Unit).DirectFire(Ticks);
                if (!support.Stays) way=Mathf.Max(way,TakePlace(support.Unit,support.At,(plan.Target.Center-support.At).normalized,plan.Approach));
                support.Serial=support.Unit.Issued;
                support.Unit.Assault=plan;
                plan.Supports[i]=support;
            }
            // About twice as long as the way takes at a walk.
            plan.Until=MusterBy(way);
        }

        // It takes 1.6 rounds a second past his window to keep a man down. A heavy machine gun by itself fires 1.1, so nobody waits
        // for a hull that has nothing else.
        static bool HoldsDown(AssaultPlan.Support support) => !support.Unit.Stats.MountedGun;

        int MusterBy(float way) => Ticks+(int)((12+way)*Production.TicksPerSecond);

        // Wait under cover until the windows are under fire. The ground already screens a trench approach.
        float FormUp(AssaultPlan plan,bool waitForCover=false)
        {
            if (waitForCover && plan.Runners.ActiveOrder) Halt(plan.Runners);
            Team(plan.Runners).DirectFire(Ticks);
            float way=waitForCover ? 0 : TakePlace(plan.Runners,plan.StepOff,plan.Toward,plan.Entry);
            plan.Serial=plan.Runners.Issued;
            plan.Enter(waitForCover ? AssaultStep.Firing : AssaultStep.Forming,Ticks);
            return way;
        }

        float TakePlace(Group g,Vector2 at,Vector2 facing,Vector2 entry)
        {
            float gap=(Departure(g)-at).magnitude;
            if (gap<3 && g.Garrison<0 && !g.ActiveOrder) return 0;
            MoveOrder(g,at,false,facing,null,entry:entry);
            return gap;
        }

        void EndAssault(int index,string news=null)
        {
            var plan=assaults[index];
            assaults.RemoveAt(index);
            foreach (var next in assaults)
            {
                if (next.After!=plan.Runners.Id || next.Runners.Side!=plan.Runners.Side) continue;
                next.After=plan.After;
                if (plan.Reserve is not { Count:>0 }) break;
                var free=new List<Group>();
                foreach (var (unit,issued) in plan.Reserve)
                    if (unit.Issued==issued && Able(unit) && unit.Assault==null) free.Add(unit);
                MoveReserve(next,SupportPlaces(free,next.StepOff,next.Toward),next.Toward);
                break;
            }
            if (!plan.Target.Open(this,plan.Runners.Side))
            {
                BringUp(plan.Runners);
                if (plan.Follower!=null) BringUp(plan.Follower);
            }
            else if (plan.House is { } house)
            {
                house.Watch(Team(plan.Runners),plan.Serial);
                foreach (var support in plan.Supports) house.Watch(Team(support.Unit),support.Serial);
            }
            Release(plan,plan.Runners);
            foreach (var support in plan.Supports) Release(plan,support.Unit);
            if (news!=null) Desk(plan.Runners.Side).LogAt(Ticks,DeskUpdate.AttackStopped,$"{plan.Runners.Call} / Attack called off / {news}",true,plan.Entry,unit:plan.Runners.Id);
        }

        // Now that it is taken, whoever stayed behind wounded comes up.
        void BringUp(Group group)
        {
            var squad=Team(group);
            // A last move along the trench can still be on the radio when the place falls.
            squad.Accepted.StepOff=default;
            var order=group.Details;
            if (squad.LastReceived<group.Issued && order.Approach && order.TrenchPosts!=null)
            {
                order.StepOff=default;
                group.ApplyOrder(order,group.Destination);
            }
            foreach (var p in squad.People)
            {
                if (!p.Mobile || !p.HasTeamOrder) continue;
                if (squad.Garrison is { } house)
                {
                    if (p.Building==null) p.Hold(Map,house,p.LastOrder);
                }
                else if (squad.TrenchOrder==p.LastOrder && p.MarchGoal!=default && p.Goal!=p.MarchGoal) p.Accept(Map,p.MarchGoal,p.LastOrder);
            }
        }

        // It keeps its place. Only the covering fire stops with the attack, and a word on its way ends that by itself.
        void Release(AssaultPlan plan,Group g)
        {
            if (g.Assault!=plan) return;
            g.Assault=null;
            var team=Team(g);
            if (g==plan.Runners && team.ResumeOrder(OrderPause.Storm,Ticks)) team.Respond("Attack ended");
            if (!team.FireEnds && team.SuppressArea is { } fire && fire.target==plan.Target) team.SuppressArea=null;
        }

        internal void LeaveAssault(Group g)
        {
            if (g==null) return;
            foreach (var attack in assaults)
                if (attack.Reserve!=null)
                    for (int i=attack.Reserve.Count-1;i>=0;i--)
                        if (attack.Reserve[i].unit==g) attack.Reserve.RemoveAt(i);
            if (g.Assault is not { } plan) return;
            if (g==plan.Runners) EndAssault(assaults.IndexOf(plan));
            else
            {
                plan.Supports.RemoveAll(s=>s.Unit==g);
                if (plan.Follower==g) plan.Follower=null;
                Release(plan,g);
            }
        }

        void StepAssaults()
        {
            for (int i=assaults.Count-1;i>=0;i--)
            {
                var plan=assaults[i];
                for (int j=0;j<plan.Pressure.Length;j++)
                {
                    ref var place=ref plan.Pressure[j];
                    if (place.strain==0) continue;
                    place.strain=Laws.RecoverStrain(place.strain,Step);
                    place.pinned=Laws.HeldDown(place.strain,place.pinned);
                }
                if ((Ticks+plan.Runners.Id)%AssaultReview==0 && Advance(plan,out string news)) EndAssault(i,news);
            }
        }

        // True once the attack is over, one way or the other.
        bool Advance(AssaultPlan plan,out string news)
        {
            news=null;
            var target=plan.Target;
            var squad=Team(plan.Runners);
            if (!target.Open(this,squad.Side) || plan.Runners.Issued!=plan.Serial ||
                squad.Wiped || squad.Safe || squad.Isolated || squad.HoldFire) return true;
            if (plan.After>=0)
            {
                plan.Until+=AssaultReview;
                plan.Since+=AssaultReview;
                return false;
            }
            bool covered=plan.Supports.Exists(HoldsDown), late=Ticks>=plan.Until;
            ReviewSupport(plan,late);
            var (able,up,there)=Muster(squad,plan.Goal);
            int age=Ticks-plan.Since;
            bool inside=plan.House is { } house ? house.Entered(squad.Side) :
                System.Array.Exists(squad.People,p=>p.Mobile && target.Contains(p.Position,0));
            // Everybody fires hard while they cross the open, until the first of them is in. In front of a house that begins with the
            // first step, but a hull sweeps so fast then that its belts wouldn't last for the run.
            bool cross=plan.Step>=AssaultStep.Closing;
            if (!inside && (cross || plan.House!=null && covered))
            {
                Harder(squad);
                foreach (var support in plan.Supports)
                {
                    if (plan.Step==AssaultStep.Running && plan.House!=null) Suppress(support.Unit,plan);
                    if (cross || support.Unit.Stats.Human) Harder(Team(support.Unit));
                }
            }
            if (plan.Step==AssaultStep.Running) return FinishRun();

            // Losing the covering party cannot recall a squad already running.
            if (able<2 || able*2<plan.Strength) { news="Too many losses"; return true; }
            if (covered && !plan.Supports.Exists(HoldsDown)) { news="No covering fire"; return !WaitOutside(); }
            // Keep the runners' order while the covering party works. One final entry only,
            // after the fire lifts. A repulsed entry belongs to the house's recall rule.
            if (squad.PausedFor==OrderPause.Storm)
            {
                if (up*2<=able || TakingFire()) return false;
                if (squad.ResumeOrder(OrderPause.Storm,Ticks)) Go(plan);
                return false;
            }
            Suppress(plan.Runners,plan);
            foreach (var support in plan.Supports) Suppress(support.Unit,plan);
            bool told=covered && plan.Step<=AssaultStep.Closing && CoverTells(plan);
            news=plan.Step switch
            {
                AssaultStep.Forming or AssaultStep.Closing => Gather(),
                AssaultStep.Firing => WaitForFire(),
                AssaultStep.Smoke => ScreenRun(),
                AssaultStep.Grenades => TimeVolley(),
                _ => throw new System.InvalidOperationException("Unstarted assault")
            };
            return news!=null && !WaitOutside();

            bool TakingFire() => System.Array.Exists(squad.People,p=>p.UnderPressure || p.FireFrom(Ticks)!=0);

            bool WaitOutside() => plan.House!=null && squad.LastOrder==plan.Serial && TakingFire() &&
                squad.PauseOrder(OrderPause.Storm,Ticks);

            string Gather()
            {
                // Allow one straggler, or half the squad at the deadline or under effective cover.
                int needed=late || told && plan.Step==AssaultStep.Forming ? (able+1)/2 : able-1;
                if (there>=needed)
                {
                    plan.Enter(plan.Step==AssaultStep.Forming ? AssaultStep.Firing : AssaultStep.Grenades,Ticks);
                    return null;
                }
                bool held=squad.Reply==OrderReply.HeldUp && squad.LastReceived==plan.Serial;
                // A detour can outlast the estimate even after the leader has arrived.
                if (late && !held && plan.House!=null && up*2>able && age<LongestAttack &&
                    (squad.AwaitingOrder(plan.Runners) || squad.MembersInTransit)) return null;
                if (held && told && StartLine(plan,Reported(target,squad.Side),plan.Smoke.HasValue) is Vector2 start)
                {
                    Aim(plan,start,plan.Smoke.HasValue);
                    plan.Until=Mathf.Max(plan.Until,MusterBy(FormUp(plan)));
                    return null;
                }
                return !late ? null : held ? "Held up" : "Could not form up";
            }

            string WaitForFire()
            {
                if (covered && !told)
                    return Ticks-plan.Until<LongestWait ? null : plan.Fire==0 ? "No clear shot" : "Enemy not suppressed";
                if (up*2<=able) return age>=LongestWait ? "Pinned down" : null;
                if (plan.House!=null && there==0) plan.Until=MusterBy(FormUp(plan));
                else if (plan.Smoke.HasValue) plan.Enter(AssaultStep.Smoke,Ticks);
                else Go(plan);
                return null;
            }

            int OrderDelay() => RadioFor(squad.Side).OrderTicks(squad,Supported(squad));

            string ScreenRun()
            {
                var at=plan.Smoke.Value;
                if (ScreenConflict(squad,at)==null && age<ThrowWait)
                {
                    if (ThrowSmoke(plan)) plan.Enter(AssaultStep.Smoke,Ticks);
                }
                // The cloud fills from landing. Allow for the time the order spends on the radio.
                else if (SmokeInFlight(squad.Side,at) is int lands) plan.Since=lands;
                else if (age+OrderDelay()>=SmokeFill) Go(plan);
                return null;
            }

            string TimeVolley()
            {
                if (up*2<=able) return age>=LongestWait ? "Pinned down" : null;
                // Prepare a pair, then let any ready thrower cover a gap. The radio order
                // must arrive after the last actual bang, even when the volley was interrupted.
                if (HeldByEnemy(target,squad.Side) && Volley(plan,squad,age))
                    return Ticks-Mathf.Max(plan.Since,plan.Until)>=LongestWait ? "No clear throw" : null;
                if (Ticks+OrderDelay()>plan.Until) Go(plan);
                return null;
            }

            bool FinishRun()
            {
                bool received=squad.LastReceived>=plan.Serial;
                if (received && (!target.Taken(squad) || age>LongestAttack)) return true;
                if (target is TrenchLine trench) Follow(trench,plan,squad);
                if (!received) return false;
                if (inside || up*2>able || plan.Fire!=0) plan.Alive=Ticks;
                return Ticks-plan.Alive>=LostRun;
            }
        }

        void ReviewSupport(AssaultPlan plan,bool late)
        {
            for (int i=plan.Supports.Count-1;i>=0;i--)
            {
                var support=plan.Supports[i];
                var team=Team(support.Unit);
                if (support.Unit.Issued==support.Serial && CanCover(support.Unit) && CoverRange(support.Unit)>0 &&
                    !team.Wiped && !team.Isolated && !team.HoldFire &&
                    !team.ForcedTarget.HasValue && (team.SuppressArea is not { } fire || fire.target==plan.Target))
                {
                    // Once time has run out it covers from wherever it has got to.
                    if (support.Stays) continue;
                    var (fit,_,set)=Muster(team,(support.At,10));
                    if (!late && set<(fit+1)/2) continue;
                    support.Stays=true;
                    plan.Supports[i]=support;
                    continue;
                }
                Release(plan,support.Unit);
                plan.Supports.RemoveAt(i);
            }
            if (plan.Passed==0 || Ticks-plan.Passed>=FirePause) plan.Fire=0;
            else if (plan.Fire==0) plan.Fire=Ticks;
        }

        int? SmokeInFlight(int side,Vector2 at)
        {
            foreach (var (_,round) in SmokeThrows)
                if (!Hostile(round.Side,side) && Ticks<=round.Lands && DistanceSquared(round.Landing.Ground(),at)<ScreenOverlap) return round.Lands;
            return null;
        }

        bool ThrowSmoke(AssaultPlan plan)
        {
            if (SmokeOrder(plan.Runners,plan.Smoke.Value,true)==null) return true;
            foreach (var support in plan.Supports) if (SmokeOrder(support.Unit,plan.Smoke.Value,true)==null) return true;
            return false;
        }

        // Whoever takes part in an attack throws at its target only on its word: together short of a trench, or through the door of
        // a house. Keep the trench clear of individual throws until the squad is in.
        bool LeftToAttack(Person p,Vector2 at)
        {
            var target=Desk(p.Team.Side).Units[p.Team.Id].Assault?.Target ?? p.Team.Garrison;
            if (target==null || !target.Contains(at,.5f)) return false;
            if (!target.Contains(p.Position,0)) return true;
            if (target is TrenchLine trench)
                foreach (var mate in p.Team.People)
                    if (mate.Mobile && !Inside(trench,mate)) return true;
            return false;
        }

        // Send the first two together if possible. After that, correct only uncovered reports.
        bool Volley(AssaultPlan plan,Section squad,int age)
        {
            foreach (var (round,_,_,thrower) in live)
                if (thrower.Team==squad && Ticks<=round.Lands) return true;

            Person first=null;
            Vector2? taken=null;
            bool preparing=plan.Until==0 && age<VolleyWait;
            bool turning=false;
            foreach (var p in squad.People)
            {
                if (!p.Mobile || p.Walking || !CanLob(p) || Reach(p,plan,taken) is not Vector2 at) continue;
                if (!p.Bears(at-p.Position,Ticks))
                {
                    turning=true;
                    Hold(p);
                    continue;
                }
                if (preparing && first==null)
                {
                    first=p;
                    taken=at;
                    continue;
                }
                bool thrown=first!=null && TryLob(first,taken.Value,ordered:true);
                if (TryLob(p,at,ordered:true) || thrown)
                {
                    plan.Until=live[^1].round.Explosion;
                    return true;
                }
                first=null;
                taken=null;
            }
            if (first!=null) Hold(first);
            return preparing || turning;

            void Hold(Person p)
            {
                p.VolleyUntil=Ticks+AssaultReview;
                p.NextRound=Mathf.Max(p.NextRound,p.FireUntil);
            }
        }

        // The report nearest to the way in that he can throw at, if possible not where the other grenade goes.
        Vector2? Reach(Person p,AssaultPlan plan,Vector2? taken)
        {
            Vector2? mark=null;
            float best=float.PositiveInfinity;
            int key=0;
            var desk=Desk(p.Team.Side);
            if (p.Grenades==0) return null;
            foreach (var seen in desk.Contacts.Values)
            {
                if (!seen.Stats.Human || !plan.Target.Contains(seen.Position,.5f) || desk.Withdrawn(seen) ||
                    !Person.InThrowRange((p.Position-seen.Position).sqrMagnitude)) continue;
                if (plan.Landings!=null && Covered(seen.Position)) continue;
                float cost=(seen.Position-plan.Entry).sqrMagnitude+(taken is Vector2 other && (other-seen.Position).sqrMagnitude<16 ? 400 : 0);
                if (cost>best || cost==best && seen.Key>key) continue;
                best=cost;
                key=seen.Key;
                mark=seen.Position;
            }
            return mark;

            bool Covered(Vector2 point)
            {
                foreach (var landing in plan.Landings)
                    if (DistanceSquared(landing,point)<=Laws.Square(BlastCharge.Grenade.PressureRadius)) return true;
                return false;
            }
        }

        // Straight through a door. In front of a trench, close to throwing range before the final run.
        void Go(AssaultPlan plan)
        {
            if (plan.House is { } house)
                HoldPosition(Team(plan.Runners),house,"Storm "+house.Name,stepOff:plan.StepOff,entry:plan.Entry,covered:plan.Fire!=0);
            else if (plan.Step==AssaultStep.Grenades) EnterTrench(plan.Runners,plan.Halt,plan.Entry,false);
            else
            {
                plan.Enter(AssaultStep.Closing,Ticks);
                float way=(plan.Runners.Position-plan.Halt).magnitude;
                CloseIn(plan,plan.Runners);
                plan.Serial=plan.Runners.Issued;
                plan.Until=MusterBy(way);
                return;
            }
            plan.Serial=plan.Runners.Issued;
            plan.Enter(AssaultStep.Running,Ticks);
        }

        // All at once under the fire of the others, and in line, the leader in the middle: nobody has a comrade in front of his rifle.
        void CloseIn(AssaultPlan plan,Group g)
        {
            var line=new Vector2[g.Reports.Length];
            for (int i=0;i<line.Length;i++)
            {
                var at=MoveGoal(plan.Halt+Vector2.Perpendicular(plan.Toward)*((i+1)/2*((i&1)==0 ? TrenchLine.Abreast : -TrenchLine.Abreast)));
                line[i]=Map.Routes.Nearest(at,Travel.Foot,out var open,2) ? open : at;
            }
            var team=Team(g);
            Transmit(team,Intent.Move,plan.Halt,"Close in",run:true,arrival:plan.Toward,posts:line,
                approach:(Departure(g),plan.Entry,true));
        }

        void Harder(Section team)
        {
            if (team.SuppressArea is not { } fire) return;
            fire.hard=Ticks+HardFire;
            team.SuppressArea=fire;
        }

        void EnterTrench(Group g,Vector2 from,Vector2 entry,bool covered)
        {
            var team=Team(g);
            var posts=new List<Vector2>();
            PlanOccupation(new List<Group> { g },entry,posts);
            if (posts.Count==0) posts.Add(entry);
            Transmit(team,Intent.Move,posts[0],"Storm trench",run:true,arrival:(entry-from).normalized,posts:posts.ToArray(),
                approach:(from,entry,covered));
        }

        // One half fires until the other is in, then it follows. Together they work along it to whoever else is reported there.
        // From the squads that cover, one moves up behind them as soon as they run, and goes in after their first man.
        void Follow(TrenchLine trench,AssaultPlan plan,Section squad)
        {
            Suppress(plan.Runners,plan);
            squad.NextBound=Mathf.Max(squad.NextBound,Ticks+2*Production.TicksPerSecond);
            if (squad.LastReceived<plan.Serial) return;
            if (plan.Follower==null) MoveUp(plan);
            else if (plan.Supports.Exists(s=>s.Unit==plan.Follower) && System.Array.Exists(squad.People,p=>Inside(trench,p)))
                EnterTrench(plan.Follower,Departure(plan.Follower),plan.Entry,true);
            // They need a moment to get going.
            if (Ticks-plan.Runners.OrderDue<FirePause) return;
            bool inside=false;
            foreach (var p in squad.People)
            {
                if (!p.Mobile || p.Health==Condition.Injured) continue;
                if (p.Velocity.sqrMagnitude>.04f) return;
                inside|=Inside(trench,p);
            }
            if (!inside || Unreached(trench,squad.Side,plan.Entry) is not Vector2 next) return;
            plan.Entry=next;
            EnterTrench(plan.Runners,plan.Halt,plan.Entry,false);
            plan.Serial=plan.Runners.Issued;
        }

        // It lifts its fire for those who run anyway. From where they lay it is with them in seconds.
        void MoveUp(AssaultPlan plan)
        {
            if (NextSupport(plan) is not int i) return;
            plan.Follower=plan.Supports[i].Unit;
            CloseIn(plan,plan.Follower);
            plan.Supports[i]=new AssaultPlan.Support { Unit=plan.Follower, At=plan.Halt, Serial=plan.Follower.Issued };
        }

        // Of the squads that cover, the one nearest to the way in goes in second. The last of them goes on covering, and a house takes one squad.
        internal Group Second(AssaultPlan plan) =>
            plan.Follower ?? (NextSupport(plan) is int i ? plan.Supports[i].Unit : null);

        int? NextSupport(AssaultPlan plan)
        {
            if (plan.Target.Halt==0 || plan.Supports.Count<2) return null;
            int? next=null;
            float least=float.PositiveInfinity;
            for (int i=0;i<plan.Supports.Count;i++)
            {
                var support=plan.Supports[i];
                float gap=(support.At-plan.Entry).sqrMagnitude;
                if (gap>=least || !CanStorm(support.Unit,out _,out _)) continue;
                least=gap;
                next=i;
            }
            return next;
        }

        // On its floor, at a post or on the way along it.
        bool Inside(TrenchLine trench,Person p) => p.Mobile && trench.Contains(p.Position,0) && Map.CutWeight(p.Position)>=Battlefield.TrenchFloor;

        // Somebody of ours is in there, nobody is reported in there any more and none of ours in there sees an enemy. What they see
        // themselves counts at once, the report of it takes seconds to get round.
        internal bool Cleared(TrenchLine trench,int side)
        {
            if (HeldByEnemy(trench,side)) return false;
            var desk=Desk(side);
            bool inside=false;
            foreach (var team in Allies(side))
                foreach (var p in team.People)
                {
                    if (!Inside(trench,p)) continue;
                    if (p.Seen is Sighting seen && seen.Stats.Human && desk.IsContact(seen,Ticks) && trench.Contains(seen.Position,.5f)) return false;
                    inside=true;
                }
            return inside;
        }

        // The nearest place in it where somebody is reported and none of our own people is on its floor.
        Vector2? Unreached(TrenchLine trench,int side,Vector2 from)
        {
            Vector2? next=null;
            float best=float.PositiveInfinity;
            var desk=Desk(side);
            foreach (var seen in desk.Contacts.Values)
            {
                if (!seen.Stats.Human || !trench.Contains(seen.Position,.5f) || desk.Withdrawn(seen)) continue;
                float gap=(seen.Position-from).sqrMagnitude;
                if (gap>=best || Reached(trench,seen.Position,side)) continue;
                best=gap;
                next=seen.Position;
            }
            return next;
        }

        bool Reached(TrenchLine trench,Vector2 at,int side)
        {
            foreach (var team in Allies(side))
                foreach (var p in team.People)
                    if ((p.Position-at).sqrMagnitude<=TrenchLine.Gap*TrenchLine.Gap && Inside(trench,p)) return true;
            return false;
        }

        // The stretch of trench around this point, null on open ground. A dig is public, so this tells nobody anything new.
        internal TrenchLine TrenchAt(Vector2 at)
        {
            if (!Map.TrenchHere(at)) return null;
            Map.Banks.IndexCuts();
            if (NearestPost(at,out var start)<0) return null;
            var posts=Map.Banks.Posts;
            var known=new HashSet<Vector2Int> { start };
            var edge=new Queue<(Vector2Int key,float way)>();
            var places=new List<Vector2>();
            edge.Enqueue((start,0));
            while (places.Count<64 && edge.TryDequeue(out var step))
            {
                var point=posts[step.key].point;
                if (places.TrueForAll(p=>(p-point).sqrMagnitude>=TrenchLine.Gap*TrenchLine.Gap)) places.Add(point);
                for (int y=-1;y<=1;y++)
                for (int x=-1;x<=1;x++)
                {
                    var key=step.key+new Vector2Int(x,y);
                    if (!posts.TryGetValue(key,out var next) || !known.Add(key)) continue;
                    float way=step.way+(next.point-point).magnitude;
                    if (way<=TrenchLine.Reach) edge.Enqueue((key,way));
                }
            }
            return new TrenchLine(this,places.ToArray());
        }

        // From wherever they are by now, as soon as one of them has the enemy's place in view. The squad that will run does its part until it goes.
        void Suppress(Group g,AssaultPlan plan)
        {
            var team=Team(g);
            if (!team.SuppressArea.HasValue && !team.ForcedTarget.HasValue && CanCover(g))
                SuppressAreaOrder(g,plan.Target.Center,true,plan.StepOff,plan.Target);
        }

        // The attack this unit is covering just now. On a direct rush the whole squad leaves, on a staged advance its covering half keeps firing.
        bool Covers(Section team,out AssaultPlan plan,out bool runs)
        {
            var unit=Desk(team.Side).Units[team.Id];
            plan=unit.Assault;
            runs=plan!=null && unit==plan.Runners;
            if (plan==null) return false;
            if (runs) return plan.Fire!=0 && plan.Target.Halt!=0;
            foreach (var support in plan.Supports)
                if (support.Unit==unit && !support.Stays) return false;
            return true;
        }

        // Use our own line of fire and the public openings. A hidden impact or occupant cannot change the estimate.
        void CoveringPass(Section team,Vector3 start,Vector3 aim)
        {
            if (!Covers(team,out var plan,out bool runs)) return;
            var travel=aim-start;
            float lengthSquared=Mathf.Max(.0001f,travel.sqrMagnitude);
            for (int i=0;i<plan.Pressure.Length;i++)
            {
                ref var place=ref plan.Pressure[i];
                if (!plan.Target.Faces(i,start.Ground())) continue;
                float d=Laws.MissSquared(start,travel,lengthSquared,place.point,out _);
                if (d>=Laws.PassRadius*Laws.PassRadius) continue;
                // Aimed at somebody in there or not, it is covering fire.
                if (!runs) plan.Passed=Ticks;
                float dose=Laws.PassStrain(Mathf.Sqrt(d),place.pinned)*Laws.ExposedShare(Stance.Stand,true);
                place.strain=Laws.AddStrain(place.strain,dose,place.pinned);
                place.pinned=Laws.HeldDown(place.strain,place.pinned);
            }
        }

        // A shell that bursts at the windows keeps heads down as well. Everybody sees where it goes off.
        void CoveringBurst(Section team,BlastCharge charge,Vector3 impact)
        {
            if (!Covers(team,out var plan,out bool runs)) return;
            for (int i=0;i<plan.Pressure.Length;i++)
            {
                ref var place=ref plan.Pressure[i];
                float d=(place.point-impact).magnitude;
                if (d>=charge.PressureRadius) continue;
                if (!runs) plan.Passed=Ticks;
                place.strain=Mathf.Clamp01(place.strain+BlastPressure(charge,d)*Person.BehindScreen);
                place.pinned=Laws.HeldDown(place.strain,place.pinned);
            }
        }

        bool CoverTells(AssaultPlan plan)
        {
            // With every window over the run shot out there is nobody to wait for.
            if (OverRun(plan)==0) return true;
            if (plan.Fire==0) return false;
            RollCall.Pressure estimate=default;
            var desk=Desk(plan.Runners.Side);
            foreach (var seen in desk.Contacts.Values)
            {
                int place=plan.Target.PlaceOf(seen);
                if ((uint)place>=plan.Pressure.Length || !plan.Target.Faces(place,plan.StepOff) || desk.Withdrawn(seen)) continue;
                ++estimate.Present;
                if (plan.Pressure[place].pinned) ++estimate.Pinned;
            }
            // Without a report to go on, give the covering party one opening burst.
            return estimate.Present>0 ? estimate.PinnedDown : Ticks-plan.Fire>=Laws.OpeningSeconds*Production.TicksPerSecond;
        }

        // How many are fit to fight, how many of those are not pinned, and how many have reached the place they were given.
        static (int able,int up,int there) Muster(Section team,(Vector2 at,float reach) goal)
        {
            int able=0, up=0, there=0;
            foreach (var p in team.People)
            {
                if (!p.Mobile || p.Health==Condition.Injured) continue;
                ++able;
                if (!p.Pinned) ++up;
                if ((p.Position-goal.at).sqrMagnitude<=goal.reach*goal.reach) ++there;
            }
            return (able,up,there);
        }

        void HashAssaults(ref LanHash h)
        {
            h.Add(assaults.Count);
            foreach (var plan in assaults)
            {
                h.Add(plan.House?.Id ?? -1); h.Add(plan.Target.Places);
                for (int i=0;i<plan.Target.Places;i++) h.Exact(plan.Target.Place(i));
                h.Add(plan.After);
                h.Add(plan.Reserve?.Count ?? 0);
                if (plan.Reserve!=null) foreach (var (unit,issued) in plan.Reserve) { h.Add(unit.Id); h.Add(issued); }
                h.Add((int)plan.Step); h.Add(plan.Runners.Side); h.Add(plan.Runners.Id); h.Add(plan.Follower?.Id ?? -1);
                h.Exact(plan.StepOff); h.Exact(plan.Toward); h.Exact(plan.Entry); h.Point(plan.Smoke);
                h.Add(plan.Serial); h.Add(plan.Strength); h.Add(plan.Since); h.Add(plan.Until); h.Add(plan.Fire); h.Add(plan.Passed); h.Add(plan.Alive);
                h.Add(plan.Landings?.Count ?? 0);
                if (plan.Landings!=null) foreach (var at in plan.Landings) h.Exact(at);
                h.Add(plan.Pressure.Length);
                foreach (var place in plan.Pressure)
                {
                    h.Add(place.point); h.Add(place.strain); h.Add(place.pinned);
                }
                h.Add(plan.Supports.Count);
                foreach (var support in plan.Supports)
                {
                    h.Add(support.Unit.Id); h.Exact(support.At); h.Add(support.Stays); h.Add(support.Serial);
                }
            }
        }
    }
}
