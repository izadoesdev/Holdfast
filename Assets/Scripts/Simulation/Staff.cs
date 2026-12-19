using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The resident commander's staff work, from its own reports only: what it
    // remembers of the enemy's heavy weapons and where they cover, what came
    // of its own attacks, and how it picks the next approach from those, the
    // public map and a little deliberate chance.
    public sealed partial class Commander
    {
        // ---- The enemy's heavy weapons, as reported ----

        // A reported tank or machine gun, or a gun pit or bunker our people
        // have seen. Contacts on the desk fade in 37 seconds; a weapon that sat
        // in one place is remembered for minutes. Its field of fire is worked
        // out on the public map from where it was reported, a few sight lines
        // a review: for each of sixteen bearings, how far it sees across open
        // ground (Clear, metres; negative until surveyed, and taken as all of
        // its reach until then).
        sealed class Threat
        {
            public int Key, Since, Seen, Surveyed;
            public bool Armour, Site, Moved;
            public Vector2 At;
            public readonly float[] Clear=new float[Bearings];
            // Taken to be parked until reported somewhere else, then again once
            // reported in one place for twenty seconds.
            public bool Still => Site || !Moved || Seen-Since>=400;
            public float Reach;

            public void Reset(Vector2 at,int tick,bool moved)
            {
                At=at;
                Since=Seen=tick;
                Moved=moved;
                Surveyed=0;
                for (int i=0;i<Bearings;i++) Clear[i]=-1;
            }
        }

        const int Bearings=16;
        const int ThreatLimit=16;
        readonly List<Threat> threats=new(ThreatLimit);
        readonly Stack<Threat> retiredThreats=new(ThreatLimit);
        int surveyTurn, outpostRevision;

        void Forget(int index)
        {
            retiredThreats.Push(threats[index]);
            threats.RemoveAt(index);
        }

        Threat Find(int key)
        {
            foreach (var t in threats) if (t.Key==key) return t;
            return null;
        }

        void Note(int key,Vector2 at,int tick,Profile weapon)
        {
            var t=Find(key);
            if (t==null)
            {
                if (threats.Count==ThreatLimit)
                {
                    // Forget the stalest moving report first.
                    int stale=0;
                    for (int i=1;i<threats.Count;i++)
                        if (threats[i].Still==threats[stale].Still ? threats[i].Seen<threats[stale].Seen : threats[stale].Still) stale=i;
                    // Keep the same survey rotation as removing and appending a new report.
                    t=threats[stale];
                    threats.RemoveAt(stale);
                }
                else t=retiredThreats.Count>0 ? retiredThreats.Pop() : new Threat();
                t.Key=key;
                t.Armour=weapon?.DirectArmor==true;
                t.Site=weapon==null;
                t.Reach=weapon?.DirectRange ?? Person.FixedGunRange;
                t.Reset(at,tick,false);
                threats.Add(t);
            }
            else if (tick<=t.Seen) return;
            else if ((t.At-at).sqrMagnitude>8*8) t.Reset(at,tick,true);
            else t.Seen=tick;
        }

        // Refresh from the desk's contacts and the enemy works our people have
        // seen, then survey a few sight lines of one weapon's field of fire.
        void Remember(CommandPost reports)
        {
            if (outpostRevision!=reports.OutpostRevision)
            {
                outpostRevision=reports.OutpostRevision;
                for (int i=0;i<buildings.Count;i++)
                {
                    var b=buildings[i];
                    if (b.BuiltBy==0 || b.BuiltBy==own.Side || b.Collapsed || b.Model!="Outpost") continue;
                    int observed=reports.OccupiedAt(b.Center);
                    if (observed>=0) Note(-1-i,b.Center,observed,null);
                }
            }
            for (int i=threats.Count-1;i>=0;i--)
            {
                var t=threats[i];
                // Scouts report a fixed site again only when its ownership changes.
                if (t.Site)
                {
                    if (buildings[-1-t.Key].Collapsed || reports.OccupiedAt(t.At)<0) Forget(i);
                    continue;
                }
                if (reports.Surrendered(t.Key)) { Forget(i); continue; }
                if (now-t.Seen<=300) continue;
                // Our own people stood near where it was and reported nothing there since.
                foreach (var g in reports.Units)
                    if (g.Stats.Human && g.ReportedAt>t.Seen+300 && g.Present>0 && (g.Position-t.At).sqrMagnitude<30*30)
                    {
                        t.Seen=int.MinValue/2;
                        break;
                    }
                // A weapon that sat still is taken to be there until reported
                // gone or moved; one on the move soon could be anywhere.
                if (now-t.Seen>(t.Still ? 6000 : 900)) Forget(i);
            }
            Survey(16);
        }

        // Bearing by bearing, out ring by ring until something blocks the view.
        void Survey(int budget)
        {
            if (map==null || threats.Count==0) return;
            for (int n=0;n<threats.Count && budget>0;n++)
            {
                var t=threats[(surveyTurn+n)%threats.Count];
                if (!t.Still || t.Surveyed>=Bearings) continue;
                float eye=t.Armour ? 2.24f : 1.6f;
                while (t.Surveyed<Bearings && budget>0)
                {
                    int b=t.Surveyed;
                    float angle=b*(360f/Bearings)*Mathf.Deg2Rad;
                    var dir=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    float clear=t.Clear[b]<0 ? 0 : t.Clear[b];
                    float ring=Mathf.Min(clear==0 ? 30 : clear+20,t.Reach);
                    --budget;
                    if (map.ClearView(t.At,eye,own.Size.Clamp(t.At+dir*ring),1.4f,Planning))
                    {
                        t.Clear[b]=ring;
                        if (ring<t.Reach) continue;
                    }
                    else t.Clear[b]=(clear+ring)*.5f;
                    t.Surveyed++;
                }
                surveyTurn=(surveyTurn+n)%threats.Count;
                return;
            }
        }

        // Whether a reported weapon covers a point: within its reach and,
        // where its field of fire has been surveyed, in its sight.
        static bool Covers(Threat t,Vector2 p)
        {
            var d=p-t.At;
            float distance=d.sqrMagnitude;
            if (distance>t.Reach*t.Reach) return false;
            if (distance<12*12) return true;
            float angle=Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg;
            if (angle<0) angle+=360;
            int b=Mathf.RoundToInt(angle/(360f/Bearings))%Bearings;
            // An unfinished bearing stores the last successful probe, not an obstruction.
            if (b>=t.Surveyed) return true;
            float clear=t.Clear[b]+10;
            return distance<=clear*clear;
        }

        // How much reported fire covers a point, in units of the kill zones
        // its sections were hurt in: a tank's field of fire counts three, a
        // machine gun's two, the edge of its reach half.
        float Exposure(Vector2 p,bool againstArmour=false)
        {
            float sum=0;
            foreach (var t in threats)
            {
                if (!Covers(t,p)) continue;
                float weight=t.Armour ? (againstArmour ? 1 : 3) : 2;
                if (!t.Still) weight*=.5f;
                // Closer in counts for more, so a side further round is preferred.
                float d=(p-t.At).magnitude;
                sum+=weight*Mathf.Clamp01(1.2f-d/t.Reach);
            }
            return sum;
        }

        // Back toward home in 15 metre steps, out of reported fire if possible.
        Vector2 Uncovered(Vector2 p)
        {
            if (map==null || Exposure(p)<=0) return p;
            map.Routes.Nearest(home,Travel.Foot,out var start,8);
            for (int k=1;k<=4;k++)
                if (Ground(p+(home-p).normalized*15*k,start,out var q) && Exposure(q)<=0) return q;
            return p;
        }

        int ArmourReported
        {
            get
            {
                int n=0;
                foreach (var t in threats) if (t.Armour) ++n;
                return n;
            }
        }

        internal bool ArmourCovers(Vector2 p) => CoveringArmour(p)!=null;

        Threat CoveringArmour(Vector2 p,bool stationary=false)
        {
            Threat nearest=null;
            float best=float.PositiveInfinity;
            foreach (var t in threats)
            {
                if (!t.Armour) continue;
                float d=(p-t.At).sqrMagnitude;
                // A recent moving vehicle at a town door matters for entry, not for a sustained hunt.
                if (!t.Still && (stationary || towns.Count==0 || d>=30*30 || !Sighting.Recent(t.Seen,-1,now))) continue;
                if (d>=best || !Covers(t,p)) continue;
                if (!stationary) return t;
                nearest=t;
                best=d;
            }
            return nearest;
        }

        internal bool GunNear(Vector2 p)
        {
            foreach (var t in threats)
                if (!t.Armour && (t.At-p).sqrMagnitude<20*20) return true;
            return false;
        }

        // ---- What came of its own operations ----

        struct Lesson
        {
            public Vector2 At;
            public Approach Kind;
            public int Sector, Tick;
            public bool Failed;
        }

        readonly List<Lesson> lessons=new(24);

        // The side of the objective an approach comes from, in 20 degree steps
        // round from the direct line home.
        int Sector(Vector2 objective,Vector2 from)
        {
            var back=(home-objective).sqrMagnitude>1 ? (home-objective).normalized : -ahead;
            return Mathf.RoundToInt(Vector2.SignedAngle(back,from-objective)/20);
        }

        void Learn(in Operation op)
        {
            if (op.Kind is Approach.Stop or Approach.Wait) return;
            bool failed=op.Failed || op.Left*10<op.Committed*6;
            if (lessons.Count==24) lessons.RemoveAt(0);
            lessons.Add(new Lesson { At=op.Objective, Kind=op.Kind, Sector=Sector(op.Objective,op.Axis), Tick=now, Failed=failed });
        }

        // Recent results near an objective, fading over ten minutes: failures
        // count against an approach (and the side it came from), successes for it.
        float Record(Vector2 objective,Approach kind,int sector=int.MinValue)
        {
            float score=0;
            foreach (var l in lessons)
            {
                if ((l.At-objective).sqrMagnitude>=40*40 || l.Kind!=kind && sector==int.MinValue) continue;
                if (sector!=int.MinValue && Mathf.Abs(l.Sector-sector)>1) continue;
                float fade=Mathf.Clamp01(1-(now-l.Tick)/12000f);
                score+=(l.Failed ? -1.3f : .4f)*fade;
            }
            return score;
        }

        int Recently(Vector2 objective,Approach? kind,int ticks)
        {
            int n=0;
            foreach (var l in lessons)
                if ((kind==null || l.Kind==kind) && now-l.Tick<ticks && (l.At-objective).sqrMagnitude<40*40) ++n;
            return n;
        }

        // ---- Choosing an approach ----

        uint luck;

        // Deterministic chance from the match's seed: 0 to `span`.
        float Luck(float span)
        {
            luck^=luck<<13; luck^=luck>>17; luck^=luck<<5;
            return (luck&0xffffff)/16777216f*span;
        }

        // What its reports say is at an objective, against what it is sending:
        // fighting strength in people, a tank counting four and a machine gun two.
        (float enemy,float own,bool guns,int known) Odds(CommandPost reports,Vector2 target)
        {
            float enemy=0, mine=0;
            bool guns=false;
            int known=0;
            foreach (var t in threats)
            {
                if ((t.At-target).sqrMagnitude>=55*55) continue;
                enemy+=t.Armour ? 4 : t.Site ? 3 : 2;
                guns|=!t.Armour;
                ++known;
            }
            foreach (var c in reportedContacts.Values)
            {
                if (Profile.Armored(c.Shape) || c.Shape==Role.Guard ||
                    (c.Position-target).sqrMagnitude>=55*55) continue;
                enemy+=1;
                ++known;
            }
            foreach (var g in reports.Units)
                if (assault.Contains(g.Id)) mine+=Strength(g)*.5f;
            if (armour.Count>0) mine+=4;
            return (enemy,mine,guns,known);
        }

        bool LauncherReady(Group g) => g.ArmedLauncher && g.Ready && g.Party<0 && g.ReportedAt>=0 &&
            now-g.ReportedAt<CommandPost.Expiry && now-g.Reports[0].At<CommandPost.Expiry &&
            !recovering.ContainsKey(g.Id);

        Group ArmourGun()
        {
            Group first=null;
            foreach (var g in armour)
            {
                if (g.Role==Role.Tank) return g;
                if (!g.Stats.MountedGun) first??=g;
            }
            return first;
        }

        bool CanFightArmour(CommandPost reports)
        {
            if (ArmourGun()!=null) return true;
            foreach (var g in reports.Units)
                if (LauncherReady(g)) return true;
            return false;
        }

        // Every approach scored on its own merits, then a little chance:
        // a direct advance where the ground covers it, fire and flank where a
        // machine gun holds the objective or the sides are covered, a feint
        // where two approaches lie well apart, a probe where little is known,
        // and waiting where the odds are poor or armour stands uncontested.
        // Recent results at the same place count for and against each.
        Approach Decide(CommandPost reports,Vector2 target)
        {
            if (map==null) return Approach.Advance;
            var back=(home-target).sqrMagnitude>1 ? (home-target).normalized : -ahead;
            if (sampledObjective!=target || approachesOnMap.Count==0) SampleApproaches(target,back);
            var (enemy,mine,guns,known)=Odds(reports,target);
            float front=float.MinValue, sides=float.MinValue, any=float.MinValue;
            int spread=0;
            float firstAngle=float.NaN;
            foreach (var c in approachesOnMap)
            {
                float score=c.terrain-Danger(c.at)*25;
                any=Mathf.Max(any,score);
                if (Mathf.Abs(c.angle)<=20) front=Mathf.Max(front,score);
                else if (Mathf.Abs(c.angle)>=40) sides=Mathf.Max(sides,score);
                if (score<-40) continue;
                if (float.IsNaN(firstAngle)) firstAngle=c.angle;
                else if (Mathf.Abs(c.angle-firstAngle)>=50) spread=1;
            }
            if (front==float.MinValue) front=-60;
            if (sides==float.MinValue) sides=-60;
            bool pair=assault.Count>=2;
            bool uncontested=CoveringArmour(target,stationary:true)!=null && !CanFightArmour(reports);
            // A direct advance takes the best covered way in (see Plan); fire
            // and flank needs covered ground out to the sides. Ground counts
            // for at most ten either way: it informs the choice, not makes it.
            // Compare independent samples. The best overall score already
            // includes the sides, so subtracting them could never favour them.
            float ground=Mathf.Clamp((front-sides)*.25f,-10,10);
            float advance=44+ground+(front>=any-10 ? 6 : 0)+(known>0 && enemy<mine*.5f ? 10 : 0)+18*Record(target,Approach.Advance)-Habit(Approach.Advance)+Luck(20);
            float flank=pair ? 44-ground+(guns ? 8 : 0)+(enemy>=mine*.8f ? 6 : 0)+18*Record(target,Approach.Flank)-Habit(Approach.Flank)+Luck(20) : float.MinValue;
            float feint=pair && spread>0 ? 36+(guns ? 6 : 0)+(enemy>=mine*.8f ? 10 : 0)+18*Record(target,Approach.Feint)-Habit(Approach.Feint)+Luck(20) : float.MinValue;
            // A probe finds out what holds a place nobody has attacked lately;
            // after an attack there, the attack's own reports already say.
            float probe=Recently(target,null,3600)>0 ? float.MinValue :
                30+(known==0 ? 22 : -10)+(Record(target,Approach.Advance)+Record(target,Approach.Flank)<0 ? 14 : 0)-Habit(Approach.Probe)+Luck(20);
            float wait=float.MinValue;
            if ((enemy>mine*1.4f || uncontested) && WaitsAt(target)<(uncontested ? 4 : 2))
                wait=48+(uncontested ? 30 : 0)+Mathf.Min(30,(enemy-mine*1.4f)*4)+Luck(10);
            var choice=Approach.Advance;
            float best=advance;
            void Take(Approach kind,float score) { if (score>best) { best=score; choice=kind; } }
            Take(Approach.Flank,flank);
            Take(Approach.Feint,feint);
            Take(Approach.Probe,probe);
            if (wait>Mathf.Max(best,0)) choice=Approach.Wait;
            return choice;
        }

        // A commander who always does the same is easy to read: each of the
        // last two planned attacks that went the same way counts against it.
        float Habit(Approach kind)
        {
            float habit=0;
            int seen=0;
            for (int i=operations.Count-1;i>=0 && seen<2;i--)
            {
                var op=operations[i];
                if (op.Kind is Approach.Stop or Approach.Wait or Approach.Contest) continue;
                ++seen;
                if (op.Kind==kind) habit+=14;
            }
            return habit;
        }

        int WaitsAt(Vector2 target)
        {
            int n=0;
            foreach (var op in operations)
                if (op.Kind==Approach.Wait && now-op.Start<6000 && (op.Objective-target).sqrMagnitude<40*40) ++n;
            return n;
        }

        // Split launchers around the reported gun. A cannon can support from its own range.
        static readonly float[] soloAngles={0,-30,30,-60,60}, pairedAngles={30,50,70,0,-45};
        readonly List<Vector2> firingLines=new(3);

        Vector2? FiringAngle(Group g,Threat target,int file)
        {
            var from=Departure(g);
            float reach=g.Stats.Human ? Person.AntiArmorEffective : g.Stats.DirectRange;
            bool InReach(Vector2 p) => (p-target.At).sqrMagnitude<=reach*reach &&
                map.ClearView(p,g.Stats.Eye,target.At,2.24f,Planning);
            bool Separate(Vector2 p)
            {
                var bearing=(p-target.At).normalized;
                foreach (var line in firingLines)
                    if (Vector2.Dot(bearing,line)>.866f) return false; // Within 30 degrees.
                return true;
            }
            var failed=FailedMove(g);
            var current=g.EnRoute || g.Pending ? g.Destination : from;
            bool established=g.Garrison<0 && !failed.HasValue && InReach(current) &&
                !CrossesFire(from,current,out _,nearest:false);
            if (established && Separate(current)) return current;
            if (!CanTask(g,now,300,!g.Stats.Human)) return established ? current : null;
            var back=assembly-target.At;
            back=back.sqrMagnitude>1 ? back.normalized : -ahead;
            float best=float.NegativeInfinity;
            Vector2? chosen=null;
            // Work from a fixed axis so a new position report cannot send a team round in circles.
            var angles=file==0 ? soloAngles : pairedAngles;
            for (int i=0;i<angles.Length;i++)
            {
                if (file!=0 && i>=3 && chosen.HasValue) break;
                float angle=file%2==0 ? -angles[i] : angles[i];
                var point=target.At+Turn(back,angle)*(reach-6);
                if (!map.Routes.NearestReachable(from,point,g.Stats.Travel,out var at,6) ||
                    failed.HasValue && SameGoal(at,failed.Value) || !Separate(at) || CrossesFire(from,at,out _,nearest:false)) continue;
                // Sample the exposed part of the approach rather than the entire march from home.
                var approach=Vector2.MoveTowards(at,from,Mathf.Max(0,target.Reach-reach)*.5f);
                float score=(map.Sheltered(at) ? 12 : 0)-25*(Danger(at,true)+Danger(approach,true))-
                    Vector2.Distance(from,at)*.1f;
                if (score<=best || !InReach(at)) continue;
                best=score;
                chosen=at;
            }
            return chosen ?? (established ? current : (Vector2?)null);
        }

        void ArmourFirst(CommandPost reports,Threat target,int tick)
        {
            if (tick-released>=2400)
            {
                Recall(reports,tick);
                Finish(true);
                return;
            }
            var gun=ArmourGun();
            firingLines.Clear();
            for (int i=0;i<hunters.Count;i++)
            {
                var hunter=hunters[i];
                int file=hunters.Count==1 && gun==null ? 0 : i+1;
                if (FiringAngle(hunter,target,file) is not Vector2 post) continue;
                firingLines.Add((post-target.At).normalized);
                Task(hunter,new Direction(hunter.Id,post,"Hunt armour"),tick,300);
            }
            if (firingLines.Count>0) RecordHunters();
            if (gun!=null && CanTask(gun,tick,300,true) && FiringAngle(gun,target,hunters.Count>0 ? 2 : 0) is Vector2 fire)
            {
                escort=gun.Id;
                Task(gun,new Direction(gun.Id,fire,"Engage armour"),tick,300,true);
            }
            foreach (var g in available)
            {
                if (!assault.Contains(g.Id)) continue;
                var wait=RallySpot(g);
                if (ArmourCovers(wait) || Covers(target,Battlefield.NearestOnLine(target.At,g.Position,wait)))
                    wait=g.Position;
                Task(g,new Direction(g.Id,wait,"Wait for the armour to be cleared"),tick,0,true);
            }
            progressAt=phaseAt=tick;
        }

        // ---- Routes round reported fire ----

        // The next point on a group's way to `goal`: straight there, or if the
        // straight way crosses ground a reported weapon covers and the group
        // can't fight it, round the side of that weapon's reach, outside it.
        Vector2 Around(Group g,Vector2 goal) => g.Stats.Human ? Waypoint(g,goal,LauncherReady(g)) : goal;

        Vector2 Waypoint(Group g,Vector2 goal,bool againstArmour)
        {
            if (map==null || threats.Count==0) return goal;
            var from=g.Position;
            Threat worst=null;
            float exposed=0;
            for (int k=1;k<=6;k++)
            {
                var q=Vector2.Lerp(from,goal,k/7f);
                foreach (var t in threats)
                {
                    if (!t.Still || (t.Armour && againstArmour) || !Covers(t,q)) continue;
                    // The goal's own defenders are the objective, not a detour.
                    if ((t.At-goal).sqrMagnitude<30*30) continue;
                    float weight=t.Armour ? 3 : 2;
                    if (weight>exposed) { exposed=weight; worst=t; }
                }
            }
            if (worst==null) return goal;
            // Abreast of the weapon, clear of its reach on the far side of the
            // straight way from it; the other side if that ground is no good.
            var mid=Vector2.Lerp(from,goal,.5f);
            var across=Vector2.Perpendicular((goal-from).normalized);
            float lateral=Vector2.Dot(worst.At-mid,across);
            float side=lateral>0 ? -1 : 1;
            for (int tries=0;tries<2;tries++,side=-side)
            {
                var detour=own.Size.Clamp(mid+across*(lateral+side*(worst.Reach+12)));
                if (Ground(detour,from,out var open) && !Covers(worst,open)) return open;
            }
            return goal;
        }
    }
}
