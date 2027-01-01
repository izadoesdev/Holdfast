using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Force
    {
        internal HeavyWeapons Heavy;
    }

    // A reported tank or machine gun, or a gun pit or bunker our people
    // have seen. A gun can still cover its last position after its exact
    // spot is uncertain. Survey its reach on the public map, a few sight lines
    // a review: for each of sixteen bearings, how far it sees across open
    // ground (Clear, metres; negative until surveyed, and taken as all of
    // its reach until then).
    internal sealed class Threat
    {
        public int Key, Since, Seen, Watched;
        public bool Armour, Tank, Moved;
        public Sighting? Report;
        public bool Site => !Report.HasValue;
        // An engine alone gives neither the vehicle's armour nor its facing.
        internal bool NeedsWindow => Tank || Report is { ByEar:true };
        public Vector2 At;
        // For whoever is sent after it: what it is, and the place the windows were judged by.
        internal Sighting? Prey => Report is Sighting seen ? new Sighting(seen,At) : null;
        // Parked, unless it drove when somebody last saw it. An engine that is only heard is taken to be parked until heard
        // somewhere else, then again once heard in one place for twenty seconds.
        public bool Still => Report is not Sighting seen || (seen.ByEar ? !Moved || Seen-Since>=400 : seen.Action!=Sighting.Activity.Moving);
        public float Reach;

        public void Range(Sighting? contact,float light) =>
            Reach=contact?.CoverageIn(light) ?? Mathf.Min(Person.FixedGunRange,InfantryKit.Mounted.Reach(light));

        public void Reset(Vector2 at,int tick,bool moved)
        {
            At=at;
            Since=Seen=tick;
            Moved=moved;
            Watched=0;
        }

        // Whether it has somebody who stands there in view: over the public survey, or over the field itself as far as
        // our side knows it.
        public bool Sees(Battlefield ground,Vector2 p,Battlefield.SurveyMask known=null)
        {
            float eye=Armour ? 2.24f : 1.6f;
            if (known!=null) return ground.ClearSight(At,eye,p,1.4f,survey:known,smoke:false);
            // Whoever looks for a place asks about the same thousands of metres for every squad, review after review.
            bool middle=p.x==(int)p.x+.5f && p.y==(int)p.y+.5f && ground.Size.Inside(p);
            if (told==null || !lookedFrom.Equals((ground,At,eye,ground.SightRevision)))
            {
                lookedFrom=(ground,At,eye,ground.SightRevision);
                told??=new ulong[(ground.Size.Width*ground.Size.Height+31)/32];
                System.Array.Clear(told,0,told.Length);
                between.Clear();
            }
            if (!middle)
            {
                // The way from a squad that waits to each of those places leads over the same spots every time.
                if (between.TryGetValue(p,out bool seen)) return seen;
                // Half a megabyte at most for each weapon.
                if (between.Count==1<<14) between.Clear();
                return between[p]=View();
            }
            int cell=(int)p.y*ground.Size.Width+(int)p.x, bit=cell%32*2;
            ref ulong word=ref told[cell/32];
            if ((word>>bit&1)==0) word|=(View() ? 3UL : 1UL)<<bit;
            return (word>>bit&2)!=0;

            bool View() => ground.ClearView(At,eye,p,1.4f,Commander.Planning);
        }
        // Two bits for the middle of every metre: whether it was asked about, and whether it is in view.
        [LanLocal("Views kept, the same every time")] ulong[] told;
        [LanLocal("Views kept, the same every time")] readonly Dictionary<Vector2,bool> between=new();
        [LanLocal("What those views were for")] (Battlefield ground,Vector2 at,float eye,int sight) lookedFrom;
    }

    // The enemy's heavy weapons as a headquarters remembers them, from its own reports only, whoever commands there. A
    // marker says where one stands and fades within a minute. This says what it may still cover.
    internal sealed class HeavyWeapons
    {
        internal readonly List<Threat> All=new();
        // Guns and grounded aircraft: no danger to who passes, but worth a raid.
        internal readonly List<Threat> Parked=new();
        internal IEnumerable<Threat> Seen { get { foreach (var t in All) yield return t; foreach (var t in Parked) yield return t; } }
        readonly Skirmish game;
        readonly Force own;

        internal HeavyWeapons(Skirmish game=null,Force own=null) { this.game=game; this.own=own; }

        // A person's headquarters goes through its reports whenever the computer's would.
        internal void Read(CommandPost desk,Battlefield map,int now)
        {
            foreach (var seen in desk.Contacts.Values) Note(seen);
            Forget(desk,map,now,desk.Contacts);
        }

        internal void Drop(Threat t) { if (!All.Remove(t)) Parked.Remove(t); }

        // The tanks he still has as far as we know. Both armies open with one, so his counts until our own people have
        // seen one knocked out.
        internal int Tanks(CommandPost desk) => Mathf.Max(All.FindAll(static t=>t.Tank).Count,
            desk.TanksDown==0 && game?.Rules.OpeningCarrier(game.Map.Layout,-own.Side)==true ? 1 : 0);

        internal void Note(in Sighting seen)
        {
            if (seen.Airborne) return;
            if (seen.Stats.DirectArmor || seen.Shape==Role.Guard) Note(seen.Key,seen.Position,seen.At,seen);
            else if (seen.Vehicle is { } hull && (hull.Artillery || hull.Airframe.Crew>0)) Note(seen.Key,seen.Position,seen.At,seen,Parked);
        }

        internal void Note(int key,Vector2 at,int tick,Sighting? contact,List<Threat> list=null)
        {
            list??=All;
            var weapon=contact?.Stats;
            var t=list.Find(known=>known.Key==key);
            bool first=t==null;
            if (first) list.Add(t=new Threat { Key=key });
            // By its engine a tank may pass for a carrier. Whoever has seen it knows better.
            if (first || contact is { ByEar: false })
            {
                t.Range(contact,game?.Map.SightShare(game.Ticks) ?? 1);
                t.Armour=weapon?.DirectArmor==true;
                t.Tank=weapon?.Family==Role.Tank;
            }
            if (first) t.Reset(at,tick,false);
            else if (tick<=t.Seen) return;
            else if ((t.At-at).sqrMagnitude>8*8) t.Reset(at,tick,true);
            else
            {
                t.Seen=tick;
                t.Watched=0;
            }
            t.Report=contact;
        }

        // Until it has probably left its reach of this place, or our own people have stood there in peace since its
        // marker faded.
        internal void Forget(CommandPost desk,Battlefield map,int now,Dictionary<int,Sighting> current)
        {
            Forget(All,desk,map,now,current);
            Forget(Parked,desk,map,now,current);
        }

        static void Forget(List<Threat> list,CommandPost desk,Battlefield map,int now,Dictionary<int,Sighting> current)
        {
            for (int i=list.Count-1;i>=0;i--)
            {
                var t=list[i];
                if (t.Report is not { ByEar: true }) t.Range(t.Report,map.SightShare(now));
                if (t.Report is not Sighting seen || current.ContainsKey(t.Key)) continue;
                if (desk.Surrendered(t.Key) || desk.RetiredFixes.TryGetValue(t.Key,out int later) && later>seen.At ||
                    Laws.ReportChance(seen,now,t.Reach)<=.5f ||
                    StoodQuiet(desk,map,seen.Position,Laws.MarkerReview(seen))) list.RemoveAt(i);
            }
        }

        // Our own people have looked at this place from close by since then and met nobody, or a scout drone has looked into
        // it from above. A squad behind the next wall says nothing about it.
        internal const float QuietReach=30;
        // What a camera overhead can find empty: nothing in a house or a trench.
        internal static bool OpenToAir(Battlefield map,Vector2 at) => map.StructureAt(at)==null && !map.Routes.InTrench(at);
        internal static bool StoodQuiet(CommandPost desk,Battlefield map,Vector2 at,int since) =>
            desk.SeenEmpty(at,since) && OpenToAir(map,at) || desk.Units.Exists(g=>g.Stats.Human && g.ReportedAt>since && g.Present>0 && !g.Contact && !g.UnderFire &&
                (g.Position-at).sqrMagnitude<QuietReach*QuietReach && map.ClearView(g.Position,1.6f,at,1.4f,Commander.Planning));

        // How many gun vehicles on report see our people take these first steps out of a base. Riflemen they can fight there.
        // Its tent is what hides a side, so this is asked on the field, but only as our side knows it.
        internal int ArmourOn(Vector2 door,Vector2 step,System.Predicate<int> burnt=null)
        {
            int count=0;
            Battlefield.SurveyMask known=null;
            foreach (var t in All)
            {
                bool Sees(Vector2 at) => Look.InReach((t.At-at).sqrMagnitude,game.Map.SightLimit(game.Ticks,t.Reach)) &&
                    t.Sees(game.Map,at,known??=game.Surveyed(own.Side));
                if (t.Armour && (Sees(door) || Sees(step)) && burnt?.Invoke(t.Key)!=true) ++count;
            }
            return count;
        }

        // The same for the side by which this unit would leave this base.
        internal int AtExit(Site site,Profile unit) => game?.GunsAtExit(own,site,unit) ?? 0;
    }

    // The resident commander's staff work, from its own reports only: what
    // came of its own attacks, and how
    // it deals with armour that covers an objective.
    public sealed partial class Commander
    {
        // Back toward home in 15 metre steps, out of reported fire if possible.
        Vector2 Uncovered(Vector2 p)
        {
            if (!picture.Swept(p)) return p;
            for (int k=1;k<=4;k++)
                if (Ground(p+(home-p).normalized*15*k,gate,out var q) && !picture.Swept(q)) return q;
            return p;
        }

        // ---- What came of its own operations ----

        // The side of the objective an approach comes from, in 20 degree steps
        // round from the direct line home.
        int Sector(Vector2 objective,Vector2 from)
        {
            var back=Back(objective,home);
            return Mathf.RoundToInt(BattleMath.SignedAngle(back,from-objective)/20);
        }

        // An attack near this objective that is over, whichever way it went.
        static bool Tried(Operation op,Vector2 objective) => op.End>=0 && op.Kind!=Approach.Stop &&
            (op.Objective-objective).sqrMagnitude<40*40;

        // Recent results near an objective, fading over ten minutes: failures
        // count against an approach (and the side it came from), successes for it.
        float Record(Vector2 objective,Approach kind,int sector=int.MinValue)
        {
            float score=0;
            foreach (var op in Operations)
            {
                if (!Tried(op,objective) || (sector==int.MinValue ? op.Kind!=kind :
                    Mathf.Abs(Sector(op.Objective,op.Axis)-sector)>1)) continue;
                float fade=Mathf.Clamp01(1-(now-op.End)/12000f);
                score+=(op.Failed || op.Left*10<op.Committed*6 ? -1.3f : .4f)*fade;
            }
            return score;
        }

        // ---- Choosing an approach ----

        readonly int seed;
        uint luck;

        // Deterministic chance from the match's seed: 0 to 1.
        float Luck() => Dice.Roll(ref luck);

        // Its last report still says where it stands.
        internal bool Heard(Group g) => g.ReportedAt>=0 && now-g.ReportedAt<CommandPost.Expiry;

        bool LauncherReady(Group g) => g.ArmedLauncher && g.Ready && g.Party<0 && Heard(g) && now-g.Reports[0].At<CommandPost.Expiry && !Notes(g).Recovering.HasValue;

        Group ArmourGun() => armour.Find(static g=>g.Role==Role.Tank) ?? armour.Find(static g=>!g.Stats.MountedGun);

        bool CanFightArmour() => ArmourGun()!=null || desk.Units.Exists(LauncherReady);

        internal readonly List<Vector2> firingLines=new(3);
        // Within 30 degrees of the line somebody else fires along.
        bool Beside(Vector2 bearing) => firingLines.Exists(line=>Vector2.Dot(line,bearing)>.866f);

        // Where a gun supports the attack from its own range, off the launchers' lines.
        static readonly float[] soloAngles={0,30,-30,60,-60}, pairedAngles={-30,-50,-70,0,45};

        // An escort goes for his tank with the next urgent order. Only one that is on it already waits before it shifts.
        int Shift(Group gun) => OnTank(gun) ? 300 : 100;

        internal Vector2? FiringAngle(Group g,Threat target,bool paired)
        {
            var from=Departure(g);
            float reach=map.SightLimit(now,Mathf.Min(g.Stats.DirectRange,g.Vehicle.Optics.Reach(map.SightShare(now))*Laws.VehicleScale));
            bool InReach(Vector2 p) => Look.InReach((p-target.At).sqrMagnitude,reach) &&
                map.ClearView(p,g.Stats.Eye,target.At,2.24f,Planning) &&
                // The rough look is for the many places that are no good. From this one the crew has to see the tank.
                map.ClearView(p,g.Stats.Eye,target.At,2.24f);
            bool Separate(Vector2 p) => !Beside((p-target.At).normalized);
            var failed=FailedMove(g);
            var current=g.EnRoute || g.Pending ? g.Destination : from;
            bool established=g.Garrison<0 && !failed.HasValue && InReach(current) &&
                !CrossesFire(from,current,out _,nearest:false);
            // The lines are shared out among those who still look for one. Nobody leaves his for somebody else's.
            if (established) return current;
            if (!CanTask(g,Shift(g),true)) return null;
            var back=Back(target.At,assembly);
            float best=float.NegativeInfinity;
            Vector2? chosen=null;
            void Consider(Vector2 at)
            {
                if (failed.HasValue && SameGoal(at,failed.Value) || CrossesFire(from,at,out _,nearest:false)) return;
                // Sample the exposed part of the approach rather than the entire march from home.
                var approach=Vector2.MoveTowards(at,from,Mathf.Max(0,map.SightLimit(now,target.Reach)-reach)*.5f);
                float score=(map.Sheltered(at) ? 12 : 0)-25*(picture.Danger(at,true)+picture.Danger(approach,true))-
                    Vector2.Distance(from,at)*.1f;
                if (score<=best || !InReach(at)) return;
                best=score;
                chosen=at;
            }
            // On its own way up it often has the first clear line of all, and it need not cross in front of the target for it.
            if (map.Routes.NearestReachable(from,target.At,g.Stats.Travel,out var end) &&
                map.Routes.YardRoute(from,end,escortRoad,g.Vehicle))
            {
                var at=from;
                foreach (var corner in escortRoad)
                {
                    while (chosen==null && at!=corner) Consider(at=Vector2.MoveTowards(at,corner,5));
                    if (chosen!=null) break;
                }
            }
            // Work from a fixed axis so a new position report cannot send a team round in circles.
            var angles=paired ? pairedAngles : soloAngles;
            // Any clear line within reach of its gun will do. Every metre it drives there it isn't shooting.
            // If the weather cuts off even the first ring, take the outermost one still visible.
            float limit=Mathf.Min(Person.GunRange,map.WeatherAt(now).Sight-20);
            // Nobody who is nearer already drives out again to look for one.
            for (float ring=Mathf.Min(reach-6,Vector2.Distance(from,target.At));ring>limit;ring-=20)
                foreach (float angle in angles)
                    if (map.Routes.NearestReachable(from,target.At+Turn(back,angle)*ring,g.Stats.Travel,out var at,6) && Separate(at)) Consider(at);
            return chosen;
        }
    }
}
