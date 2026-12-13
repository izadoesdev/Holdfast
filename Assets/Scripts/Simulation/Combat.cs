using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public readonly struct Shot
    {
        public readonly Vector3 Muzzle, Impact;
        public readonly int Side, Tick;
        public readonly bool Hit;

        internal Shot(Vector3 muzzle,Vector3 impact,int side,int tick,bool hit)
        {
            Muzzle=muzzle; Impact=impact; Side=side; Tick=tick; Hit=hit;
        }
    }

    public readonly struct Grenade
    {
        public const int Flight=20, Fuse=30;
        public readonly Vector3 From, Landing;
        public readonly int Side, Tick;
        public int Explosion => Tick+Fuse;

        internal Grenade(Vector3 from,Vector3 landing,int side,int tick)
        {
            From=from; Landing=landing; Side=side; Tick=tick;
        }

        public Vector3 At(float tick)
        {
            float t=Mathf.Clamp01((tick-Tick)/Flight);
            return Vector3.Lerp(From,Landing,t)+Vector3.up*(14*t*(1-t));
        }
    }

    public readonly struct VisibleEnemy
    {
        public readonly int Key;
        public readonly Role Role;
        public readonly Motion Motion;

        internal VisibleEnemy(Person p,float fraction,int tick)
        {
            Key=p.Key; Role=p.Team.Role; Motion=new Motion(p,fraction,tick);
        }
    }

    // Both local targeting and the camera use the same sight cone, window
    // apertures and terrain test. A command-post report is never a firing cue.
    internal readonly struct Look
    {
        public readonly Vector2 Eye;
        public readonly float Radius;
        readonly Person observer;
        readonly Structure window;

        public Look(Person p)
        {
            observer=p;
            window=p.Inside ? p.Building : null;
            Eye=p.Aperture;
            Radius=p.Team.Stats.Travel==Travel.Air ? 52 : Mathf.Max(33,p.Range);
            if (window!=null) Radius+=8+4*window.Fortification+2.4f*window.Floor;
        }

        public bool Sees(Battlefield map,Person p) =>
            Sees(map,p.Aperture,p.Team.Stats.Eye,p.Inside ? p.Building : null);

        public bool Sees(Battlefield map,Vector2 point,float height,Structure into=null)
        {
            var delta=point-Eye;
            float d=delta.sqrMagnitude;
            if (d>Radius*Radius*(into==null ? 1 : .38f)) return false;
            if (observer.Team.Stats.Travel!=Travel.Air && d>49 &&
                Vector2.Dot(observer.Facing,delta)<-.18f*Mathf.Sqrt(d)) return false;
            if (into!=null && Vector2.Dot(point-into.Center,delta)>0 && into.Floor<=0) return false;
            return map.ClearView(Eye,observer.Team.Stats.Eye+(window?.Floor ?? 0),
                point,height+(into?.Floor ?? 0),window,into);
        }
    }

    internal sealed partial class Person
    {
        public Person NextInSector, Target, Witness;
        public Stance Stance;
        public int FireUntil, ThrowUntil, DiveUntil, NextThrow, Grenades, NextRound, Burst, Bleeding;
        public bool Dragging;
        public bool Pinned => Strain>=.7f;
        public Vector2 Aperture => Inside ? Building.Window(Post) : Position;
        public float Range => Team.Role switch
        {
            Role.Line => 40, Role.Scout => 55, Role.Guard => 50, Role.Warden => 60,
            Role.Medic or Role.Engineer => 32, _ => 0
        };
        public bool CanShoot => Mobile && Target!=null && patient==null && Duty!=Duty.Working &&
            (!Inside || Duty==Duty.Holding) && Helper==null;

        int nextCover, alarmUntil;
        float lastAid;
        Vector2 danger, diveGoal;
        bool Withdrawing => Walking && (Duty==Duty.Returning || Duty==Duty.Carrying ||
            (Duty==Duty.Moving && Vector2.Dot(Goal-Position,danger-Position)<0));

        public float TargetScore(Person p,float distance)
        {
            if (distance>Range*Range || Range==0 || p.Team.Stats.Travel==Travel.Air) return float.MaxValue;
            if (p.Team.Role==Role.Warden && Team.Role!=Role.Warden &&
                (Grenades==0 || distance<64 || distance>576)) return float.MaxValue;
            // Prefer an existing contact and spread the section's attention.
            // Engage the escort before the evacuees it is bringing home.
            float priority=p.Team.Party>=0 ? 6 : p.Team.Role==Role.Medic ? 2 : 1;
            return distance*priority*(p==Target ? .68f : 1+.09f*((p.Key*7+Key*3)%5));
        }

        public void Acquire(Person target,int tick)
        {
            if (Target==target) return;
            if (Target==null && target!=null)
            {
                NextRound=Mathf.Max(NextRound,tick+5+Key*7%18);
                NextThrow=Mathf.Max(NextThrow,tick+25+Key*17%73);
            }
            Burst=0;
            Target=target;
        }

        public void Suppress(Vector2 from,float amount,int tick)
        {
            if (!Mobile || !Team.Stats.Human) return;
            Strain=Mathf.Clamp01(Strain+amount*(Sheltered ? .38f : Stance==Stance.Prone ? .74f : 1));
            danger=from;
            alarmUntil=tick+66;
            if (!Walking && !Inside && patient==null && (from-Position).sqrMagnitude>.1f)
                Facing=(from-Position).normalized;
        }

        public void Wound(bool severe)
        {
            if (!Mobile) return;
            ++Injuries;
            if (Team.Role==Role.Warden && Injuries<3) return;
            Health=severe || Health==Condition.Injured || !Team.Stats.Human ? Condition.Unable : Condition.Injured;
            Aid=lastAid=0;
            Release();
            if (Mobile) return;
            Target=null;
            steps.Clear();
            Velocity=Vector2.zero;
            Duty=Duty.Recovering;
            if (!Inside) Abandon();
        }

        void Die()
        {
            Helper?.Release();
            Health=Condition.Dead;
            if (Inside) { Inside=false; Abandon(); }
        }

        void React(Battlefield map,int tick)
        {
            if (Seen.HasValue && tick-Seen.Value.At<8 && Seen.Value.Shape!=Role.Kite)
            {
                danger=Seen.Value.Position;
                alarmUntil=tick+48;
            }
            bool alert=tick<alarmUntil || Strain>=.3f;
            Sheltered=Inside || map.Sheltered(Position) || (!Walking && map.AtEdge(Position) &&
                (!alert || Screens(map,Position,danger)));
            Stance=Pinned && !Withdrawing ? Stance.Prone :
                alert || Sheltered || patient!=null || Health==Condition.Injured ? Stance.Crouch : Stance.Stand;
            if (!alert || Inside || Walking || Pinned || patient!=null || Team.Work!=null ||
                Building!=null || Team.Party>=0 || tick<DiveUntil) return;
            if (Duty==Duty.Resting) RestUntil=Mathf.Max(RestUntil,tick+40);
            if (Sheltered) return;
            Stance=Stance.Prone;
            if (tick<nextCover) return;
            nextCover=tick+80+Key%21;
            if (FindCover(map,out var spot) && Route(map,spot,Duty.SeekingShelter))
                Stance=Stance.Crouch;
        }

        static bool Screens(Battlefield map,Vector2 at,Vector2 threat)
        {
            var ahead=(threat-at).normalized*1.55f;
            return map.CrossesRail(at,ahead) || !map.Routes.Free(at+ahead,Travel.Foot) ||
                !map.Routes.Free(at+ahead*.75f+Vector2.Perpendicular(ahead)*.55f,Travel.Foot) ||
                !map.Routes.Free(at+ahead*.75f-Vector2.Perpendicular(ahead)*.55f,Travel.Foot);
        }

        bool FindCover(Battlefield map,out Vector2 spot)
        {
            spot=Position;
            float best=0;
            var anchor=(Team.Destination-Goal).sqrMagnitude<100 ? Team.Destination : Goal;
            for (int y=-10;y<=10;y++)
            for (int x=-10;x<=10;x++)
            {
                var at=new Vector2((int)anchor.x+x+.5f,(int)anchor.y+y+.5f);
                float d=(at-Position).sqrMagnitude;
                if ((at-anchor).sqrMagnitude>100 || d>121 || d<.1f || !map.Routes.Free(at,Travel.Foot) ||
                    map.Rail(at) || !map.AtEdge(at)) continue;
                bool dug=map.Sheltered(at);
                if (!dug && !Screens(map,at,danger)) continue;
                float value=(dug ? 175 : 115)-d;
                if (map.CrossesRail(at,(danger-at).normalized*1.5f)) value+=25;
                if (value<=best || !map.Routes.OpenSegment(Position,at,Travel.Foot)) continue;
                foreach (var mate in Team.People)
                {
                    if (mate==this) continue;
                    var slot=mate.Walking ? mate.destination : mate.Position;
                    if ((slot-at).sqrMagnitude<1.8f) value-=175;
                }
                // Prefer a corner with a view to a blind wall.
                if (value<=best) continue;
                if (!map.ClearView(at,Team.Stats.Eye,danger,1.59f)) value-=65;
                if (value>best) { best=value; spot=at; }
            }
            return best>0;
        }

        public void Dive(Battlefield map,Vector2 landing,int tick)
        {
            if (!Mobile || !Team.Stats.Human || Inside || tick<DiveUntil || Duty==Duty.Carrying) return;
            var away=(Position-landing).normalized;
            if (away==Vector2.zero) away=-Facing;
            for (int i=0;i<6;i++)
            {
                var end=Position+Rotate(away,i%3==0 ? 0 : i%3==1 ? 48 : -48)*(i<3 ? 3.1f : 1.65f);
                if (!map.Routes.OpenSegment(Position,end,Travel.Foot) || map.CrossesRail(Position,end-Position)) continue;
                diveGoal=end;
                DiveUntil=tick+14;
                Facing=(end-Position).normalized;
                return;
            }
        }

        void DiveStep(Battlefield map,int tick)
        {
            Stance=Stance.Prone;
            Velocity=Vector2.zero;
            if (map.Routes.OpenSegment(Position,diveGoal,Travel.Foot))
                Position=Vector2.MoveTowards(Position,diveGoal,.36f);
            if (tick+1==DiveUntil && Walking) Route(map,destination,Duty);
        }
    }

    public sealed partial class Skirmish
    {
        // This coarse index includes windows, vehicles and aircraft, unlike the
        // much finer foot-traffic grid. Pad queries for movement within a tick.
        const int Sector=24, Columns=Battlefield.Width/Sector+1, Rows=Battlefield.Height/Sector+1;
        readonly Person[] sectors=new Person[Columns*Rows];
        int indexed=-1, visibleAt=-1;
        readonly List<Person> visible=new List<Person>();
        readonly List<Shot> shots=new List<Shot>(512);
        readonly List<Grenade> grenades=new List<Grenade>(32);
        readonly List<(Grenade round,Structure building,bool shown)> live=new List<(Grenade,Structure,bool)>(32);
        public IReadOnlyList<Shot> Shots => shots;
        public IReadOnlyList<Grenade> Grenades => grenades;

        RectInt Nearby(Vector2 center,float radius)
        {
            if (indexed!=Ticks)
            {
                System.Array.Clear(sectors,0,sectors.Length);
                foreach (var p in people)
                {
                    if (p.Team.Safe || p.Team.Isolated) continue;
                    int i=(int)p.Position.y/Sector*Columns+(int)p.Position.x/Sector;
                    p.NextInSector=sectors[i];
                    sectors[i]=p;
                }
                indexed=Ticks;
            }
            radius+=3;
            int x=Mathf.Max(0,(int)(center.x-radius)/Sector), y=Mathf.Max(0,(int)(center.y-radius)/Sector);
            return new RectInt(x,y,Mathf.Min(Columns,1+(int)(center.x+radius)/Sector)-x,
                Mathf.Min(Rows,1+(int)(center.y+radius)/Sector)-y);
        }

        bool Visible(Person enemy)
        {
            if (enemy.Witness!=null && enemy.Witness.Mobile && new Look(enemy.Witness).Sees(Map,enemy)) return true;
            enemy.Witness=null;
            foreach (var team in blue)
            {
                if (team.Isolated || team.Safe) continue;
                foreach (var p in team.People)
                    if (p.Mobile && new Look(p).Sees(Map,enemy)) { enemy.Witness=p; return true; }
            }
            return false;
        }

        // Revalidate sight now, even between the observer's staggered checks.
        // Cache only for the current tick; the caller owns the sample buffer.
        public void VisibleEnemies(float fraction,List<VisibleEnemy> samples)
        {
            samples.Clear();
            if (visibleAt!=Ticks)
            {
                visible.Clear();
                foreach (var team in red)
                    if (!team.Isolated && !team.Safe)
                        foreach (var p in team.People)
                            if (Visible(p)) visible.Add(p);
                visibleAt=Ticks;
            }
            fraction=Mathf.Clamp01(fraction);
            foreach (var p in visible) samples.Add(new VisibleEnemy(p,fraction,Ticks));
        }

        // Independent of rendering and UnityEngine.Random, including in captures.
        uint seed=0x5e71b9;
        float Roll()
        {
            seed^=seed<<13; seed^=seed>>17; seed^=seed<<5;
            return (seed&0xffffff)/16777216f;
        }

        void CombatStep()
        {
            Recount(Headquarters);
            Recount(ResidentDesk);
            int expired=0;
            while (expired<shots.Count && Ticks-shots[expired].Tick>17) ++expired;
            if (expired>0) shots.RemoveRange(0,expired);
            for (int i=grenades.Count-1;i>=0;--i)
                if (Ticks-grenades[i].Explosion>50) grenades.RemoveAt(i);
            for (int i=live.Count-1;i>=0;--i)
            {
                var (round,building,shown)=live[i];
                if (Ticks==round.Tick+Grenade.Flight) Scatter(round,building);
                if (Ticks<round.Explosion) continue;
                if (!shown && SeenBlast(round.Landing.Ground(),building))
                    grenades.Add(new Grenade(round.Landing,round.Landing,0,round.Tick));
                Blast(round,building);
                live.RemoveAt(i);
            }
            foreach (var p in people)
            {
                if (MissionTime<=Step) p.NextCheck=Ticks+1+p.Key%6;
                if (p.Target==null || !p.CanShoot || Ticks<p.NextRound || Ticks<p.ThrowUntil || Ticks<p.DiveUntil) continue;
                var enemy=p.Target;
                float distance=Vector2.Distance(p.Aperture,enemy.Aperture);
                if (!enemy.Mobile || distance>p.Range || !new Look(p).Sees(Map,enemy))
                { p.Acquire(null,Ticks); continue; }
                if (p.Pinned && Roll()>.12f) { p.NextRound=Ticks+16; continue; }
                if (p.Grenades>0 && distance>=8 && distance<=24 && Ticks>=p.NextThrow &&
                    !p.Pinned && TryThrow(p,enemy)) continue;
                if (enemy.Team.Role==Role.Warden && p.Team.Role!=Role.Warden)
                { p.NextRound=Ticks+6; continue; }
                Shoot(p,enemy,distance);
            }
        }

        // The legacy roll call excludes Unable only. Count from the delivered
        // reports, not live health: a death still has to travel over the radio.
        void Recount(CommandPost desk)
        {
            foreach (var group in desk.Units)
            {
                if (group.ReceivedAt!=Ticks || group.People==null) continue;
                int mobile=0;
                foreach (var member in group.People)
                    if (member.Condition!=Condition.Unable && member.Condition!=Condition.Dead) ++mobile;
                group.Present=mobile;
            }
        }

        Vector3 Point(Person p)
        {
            var at=p.Aperture;
            float height=!p.Team.Stats.Human ? 2.1f : p.Stance==Stance.Prone ? .37f :
                p.Stance==Stance.Crouch ? 1.02f : 1.38f;
            if (p.Inside) height+=p.Building.Floor;
            else if (Map.CutWeight(at)>1.09f) height+=.42f;
            return at.World(Map.Elevation(at)+height);
        }

        void Shoot(Person p,Person enemy,float distance)
        {
            bool heavy=p.Team.Role==Role.Warden;
            bool guard=p.Team.Role==Role.Guard;
            bool scout=p.Team.Role==Role.Scout;
            if (p.Burst==0) p.Burst=heavy ? 3 : guard ? 7 : scout ? 1 : 2;
            p.NextRound=Ticks+(--p.Burst>0 ? (heavy ? 5 : 3) : (guard ? 50 : 33)+(int)(Roll()*22));
            p.FireUntil=Ticks+12;
            float chance=heavy ? .22f : scout ? .28f : guard ? .055f : .116f;
            chance*=1-.68f*distance/p.Range;
            chance*=.88f+Mathf.Min(p.Experience,80)*.005f;
            chance*=p.Walking ? .35f : p.Stance==Stance.Prone ? 1.22f : p.Stance==Stance.Crouch ? 1.1f : 1;
            chance*=1-.78f*p.Strain;
            if (enemy.Inside) chance*=.23f/(1+.55f*enemy.Building.Fortification);
            else if (Map.Sheltered(enemy.Position)) chance*=.2f;
            else if (enemy.Sheltered) chance*=.43f;
            if (enemy.Stance==Stance.Prone) chance*=.51f;
            if (enemy.Walking || enemy.DiveUntil>Ticks) chance*=.8f;
            bool hit=Roll()<chance;
            var aim=(enemy.Aperture-p.Aperture).normalized;
            var muzzle=Point(p)+aim.World(0)*(heavy ? 2 : .68f);
            var impact=Point(enemy);
            if (!hit)
            {
                var miss=enemy.Aperture+new Vector2(Roll()-.5f,Roll()-.5f)*(enemy.Inside ? 2 : 4.7f);
                impact=miss.World(enemy.Inside ? impact.y+Roll()-.5f : Map.Elevation(miss)+.08f);
            }
            if (p.Team.Side>0 || Visible(p)) shots.Add(new Shot(muzzle,impact,p.Team.Side,Ticks,hit));
            if (enemy.Inside) Damage(enemy.Building,heavy ? .049f : .0018f);
            if (hit) enemy.Wound(Roll()<(heavy ? .24f : .065f));
            var area=Nearby(impact.Ground(),4);
            for (int y=area.yMin;y<area.yMax;y++)
            for (int x=area.xMin;x<area.xMax;x++)
            for (var q=sectors[y*Columns+x];q!=null;q=q.NextInSector)
            {
                float d=DistanceSquared(q.Aperture,impact.Ground());
                if (d<16 && q!=p) q.Suppress(p.Position,(heavy ? .47f : guard ? .21f : .116f)*(1-d/16),Ticks);
            }
        }

        bool TryThrow(Person p,Person enemy)
        {
            var at=enemy.Aperture;
            p.NextThrow=Ticks+14;
            if (!enemy.Sheltered && enemy.Team.Role!=Role.Warden)
            {
                bool cluster=false;
                foreach (var q in enemy.Team.People)
                    if (q!=enemy && q.Mobile && DistanceSquared(q.Position,at)<16) { cluster=true; break; }
                if (!cluster) return false;
            }
            foreach (var active in live)
                if (active.round.Side==p.Team.Side && DistanceSquared(active.round.Landing.Ground(),at)<81) return false;
            foreach (var mate in people)
                if (mate.Team.Side==p.Team.Side && !mate.Team.Isolated && !mate.Team.Safe &&
                    DistanceSquared(mate.Position,at)<25) return false;
            var building=enemy.Inside ? enemy.Building : null;
            if (building!=null) at=building.Post(enemy.Post);
            var landing=at.World(Map.Elevation(at)+(building?.Floor ?? 0)+.12f);
            var round=new Grenade(Point(p),landing,p.Team.Side,Ticks);
            bool shown=p.Team.Side>0 || Visible(p);
            live.Add((round,building,shown));
            if (shown) grenades.Add(round);
            --p.Grenades;
            p.ThrowUntil=Ticks+20;
            p.NextThrow=Ticks+260+p.Key%65;
            p.NextRound=Ticks+26;
            p.Burst=0;
            return true;
        }

        bool SeenBlast(Vector2 at,Structure building)
        {
            foreach (var team in blue)
                if (!team.Isolated && !team.Safe)
                    foreach (var p in team.People)
                        if (p.Mobile && new Look(p).Sees(Map,at,1,building)) return true;
            return false;
        }

        void Scatter(Grenade round,Structure building)
        {
            if (building!=null) return;
            var at=round.Landing.Ground();
            foreach (var p in people)
                if (!p.Team.Isolated && DistanceSquared(p.Position,at)<16 && new Look(p).Sees(Map,at,.3f))
                    p.Dive(Map,at,Ticks);
        }

        void Blast(Grenade round,Structure building)
        {
            var at=round.Landing.Ground();
            Damage(building,.18f);
            foreach (var p in people)
            {
                if (p.Team.Isolated || !p.Mobile || p.Team.Stats.Travel==Travel.Air) continue;
                float d=DistanceSquared(at,p.Position);
                if (d>=64 || (p.Inside ? p.Building : null)!=building) continue;
                if (building==null && !Map.ClearView(at,1.5f,p.Position,1.5f)) continue;
                p.Suppress(at,1.35f*(1-d/64),Ticks);
                if (d>=4.5f*4.5f) continue;
                if (p.Team.Role==Role.Warden) { p.Wound(false); continue; }
                float chance=d<4 ? .96f : .68f;
                if (p.DiveUntil>Ticks) chance*=.25f;
                if (Roll()<chance) p.Wound(d<4 && Roll()<.87f);
            }
        }
    }
}
