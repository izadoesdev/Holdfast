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
            if (window!=null) Radius+=8+4*window.Fortification+2.4f*(window.Floor+p.Lift);
        }

        // Someone down below a sill keeps track of the enemy they were engaging but
        // sees nothing new until they rise into the window.
        public bool Sees(Battlefield map,Person p) =>
            (!observer.Ducked || p==observer.Target) &&
            Sees(map,p.Aperture,p.Team.Stats.Eye+p.Lift,p.Inside ? p.Building : null);

        public bool Sees(Battlefield map,Vector2 point,float height,Structure into=null)
        {
            if (window!=null && observer.Duty!=Duty.Holding) return false;
            var delta=point-Eye;
            if (window!=null && Vector2.Dot(window.Facing(observer.Post),delta)<=0) return false;
            float d=delta.sqrMagnitude;
            if (d>Radius*Radius*(into==null ? 1 : .38f)) return false;
            if (observer.Team.Stats.Travel!=Travel.Air && d>49 &&
                Vector2.Dot(observer.Facing,delta)<-.18f*Mathf.Sqrt(d)) return false;
            if (into!=null && Vector2.Dot(point-into.Center,delta)>0 && into.Floor<=0) return false;
            return map.ClearView(Eye,observer.Team.Stats.Eye+(window!=null ? window.Floor+observer.Lift : 0),
                point,height+(into?.Floor ?? 0),window,into);
        }
    }

    internal sealed partial class Person
    {
        public Person NextInSector, Target, Witness;
        internal int DamageTick = -1;
        // Cosmetic directions sampled on a direct observation or a gesture.
        // Neither the renderer nor a missed observation follows a live actor.
        internal const int ContactInterval=12;
        internal Vector2 LookFacing, ShotFacing;
        internal int LookUntil;
        public Stance Stance;
        public int FireUntil, ThrowUntil, DiveUntil, NextThrow, Grenades, NextRound, Burst, Bleeding;
        public bool Dragging;
        public bool Pinned => Strain>=.7f;
        public Vector2 Aperture => Inside ? Building.Window(Post) : Position;
        public float Range => Team.Role switch
        {
            Role.Line => 40, Role.Scout => 55, Role.Guard => 50,
            Role.Sniper => 64, Role.Specialist => 36,
            Role.Warden or Role.Tank or Role.IFV or Role.AFV => 60,
            Role.AntiArmor or Role.AirGuard => 40, Role.Medic or Role.Engineer => 32, _ => 0
        };
        public bool CanShoot => Mobile && Target!=null && patient==null && Duty!=Duty.Working &&
            (!Inside || Duty==Duty.Holding) && Helper==null;

        int nextCover, alarmUntil;
        // Shot at, suppressed or alarmed by a sighting just now.
        internal bool UnderFire(int tick) => (Mobile && Strain >= .25f) || tick < alarmUntil;

        // At a window post: down below the sill beside the opening (Ducked: much harder to
        // hit, sees only the enemy already engaged), or up in the opening to look out and
        // fire (Exposed). Calm, they keep beside the window and glance out now and then;
        // alerted, they rise for each round and for a look; under fire only to shoot, and
        // pinned not at all.
        public bool Ducked, Exposed;

        internal void Cover(int tick)
        {
            if (!AtPost) { Ducked=Exposed=false; return; }
            bool pressed=Strain>=.3f, alert=tick<alarmUntil || pressed;
            bool firing=tick<FireUntil || tick<ThrowUntil;
            bool aiming=Target!=null && NextRound-tick<=(pressed ? 3 : 8);
            bool look=!pressed && (tick+Key*13)%(alert ? 64 : 160)<(alert ? 14 : 40);
            Exposed=!Pinned && (firing || aiming || look);
            Ducked=!Exposed && alert;
        }
        float lastAid;
        Vector2 danger, diveGoal;
        bool Withdrawing(int tick) => Walking && (Duty==Duty.Returning || Duty==Duty.Carrying ||
            (Duty==Duty.Moving && tick<alarmUntil && Vector2.Dot(Goal-Position,danger-Position)<0));

        public float TargetScore(Person p,float distance)
        {
            if (distance>Range*Range || Range==0) return float.MaxValue;
            if (p.Team.Stats.Travel==Travel.Air) return Team.Role==Role.AirGuard ? distance*.2f : float.MaxValue;
            if (Profile.Armored(p.Team.Role) && Team.Role==Role.AntiArmor) return distance*.2f;
            if (Profile.Armored(p.Team.Role) && !Profile.Armored(Team.Role) &&
                (Grenades==0 || distance<64 || distance>576)) return float.MaxValue;
            // Prefer an existing contact and spread the section's attention.
            // Engage the escort before the evacuees it is bringing home.
            float priority=p.Team.Party>=0 ? 6 : p.Team.Role==Role.Medic ? 2 : 1;
            return distance*priority*(p==Target ? .68f : 1+.09f*((p.Key*7+Key*3)%5));
        }

        public void Acquire(Person target,int tick)
        {
            if (target!=null)
            {
                LookFacing=(target.Aperture-Aperture).normalized;
                LookUntil=tick+ContactInterval;
            }
            else LookUntil=0;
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

        public void Wound(bool severe,int tick=-1)
        {
            if (!Mobile) return;
            if (!Team.Stats.Human)
            {
                DamageTick=tick;
                // Request a fresh report; normal radio delay still applies.
                if (tick>=0) Team.NextReport=Mathf.Min(Team.NextReport,tick+1);
            }
            ++Injuries;
            if (Injuries<Profile.Durability(Team.Role)) return;
            if (!Team.Stats.Human) Team.Reserve=0;
            SetInjuryCue();
            Health=!Team.Stats.Human ? Condition.Dead : severe || Health==Condition.Injured ? Condition.Unable : Condition.Injured;
            Aid=lastAid=0;
            Release();
            if (Mobile) return;
            Target=null;
            steps.Clear();
            Velocity=Vector2.zero;
            Duty=Duty.Recovering;
            if (!Inside) Abandon();
        }

        // Choose the visual endpoint and pose together, independently of the outcome rolls.
        internal bool DirectHitCue(int tick, ref Vector3 endpoint)
        {
            if (!Team.Stats.Human || !Mobile) return false;
            uint variant=unchecked((uint)(tick+Key*31)*2654435761u);
            if ((variant >> 29)!=0) return false;
            endpoint.y+=Stance==Stance.Prone || Ducked ? .12f : .24f;
            return true;
        }

        internal void ResolveInjury(Battlefield map,bool severe,float fate,int tick=-1,
            Vector2 direction=default,bool head=false)
        {
            if (!Mobile) return;
            Wound(severe,tick);
            if (!Team.Stats.Human) return;
            if (Injuries>=4 || (severe && fate<.32f) || (Health==Condition.Unable && Injuries>=2 && fate<.18f))
                Die(map);
            if (tick>=0) SetInjuryCue(tick,direction,head);
        }

        // Someone who dies at a window is carried out to the door, not left
        // inside the walls.
        void Die(Battlefield map)
        {
            Helper?.Release();
            Release();
            Target=null;
            steps.Clear();
            Velocity=Vector2.zero;
            Health=Condition.Dead;
            if (Inside) Eject(map);
            else Abandon();
            Duty=Duty.Recovering;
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
            Stance=Inside ? Stance.Crouch : Pinned && !Withdrawing(tick) ? Stance.Prone :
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
                if (Mathf.Abs(map.Elevation(end)-map.Elevation(Position))>.45f ||
                    Mathf.Abs(map.Elevation((Position+end)*.5f)-map.Elevation(Position))>.45f) continue;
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
                            if (!p.Recovered && !p.WreckExpired(Ticks) && Visible(p)) visible.Add(p);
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
                if (Ticks<=1) p.NextCheck=Ticks+1+p.Key%6;
                p.Cover(Ticks);
                if (p.Target==null || !p.CanShoot || Ticks<p.NextRound || Ticks<p.ThrowUntil || Ticks<p.DiveUntil) continue;
                if (p.Ducked) continue;
                // Under fire at a window: duck the round about half the time.
                if (p.Inside && p.Strain>=.3f && Roll()<.45f) { p.NextRound=Ticks+14+(int)(Roll()*24); continue; }
                var enemy=p.Target;
                float distance=Vector2.Distance(p.Aperture,enemy.Aperture);
                if (!enemy.Mobile || distance>p.Range || !new Look(p).Sees(Map,enemy))
                { p.Acquire(null,Ticks); continue; }
                if (p.Pinned && Roll()>.12f) { p.NextRound=Ticks+16; continue; }
                if (p.Grenades>0 && distance>=8 && distance<=24 && Ticks>=p.NextThrow && Ticks>=p.Team.NextAreaEvent &&
                    !p.Pinned && TryThrow(p,enemy)) continue;
                if (Profile.Armored(enemy.Team.Role) && !Profile.Armored(p.Team.Role) && p.Team.Role!=Role.AntiArmor)
                { p.NextRound=Ticks+6; continue; }
                if (p.Team.Stats.Human)
                {
                    if (p.Ammo==0) { p.NextRound=Ticks+10; continue; }
                    --p.Ammo;
                }
                Shoot(p,enemy,distance);
            }
        }

        Vector3 Point(Person p)
        {
            var at=p.Aperture;
            float height=!p.Team.Stats.Human ? 2.1f : p.Inside && p.Ducked ? .62f : p.Stance==Stance.Prone ? .37f :
                p.Stance==Stance.Crouch ? 1.02f : 1.38f;
            if (p.Inside) height+=p.Building.Floor+p.Lift;
            else if (Map.CutWeight(at)>1.09f) height+=.42f;
            return at.World(Map.Elevation(at)+height);
        }

        void Shoot(Person p,Person enemy,float distance)
        {
            bool heavy=Profile.Armored(p.Team.Role);
            bool guard=p.Team.Role==Role.Guard;
            bool scout=p.Team.Role is Role.Scout or Role.Sniper;
            if (p.Burst==0) p.Burst=heavy ? 3 : guard ? 7 : scout ? 1 : 2;
            p.NextRound=Ticks+(--p.Burst>0 ? (heavy ? 5 : 3) : (guard ? 50 : 33)+(int)(Roll()*22));
            p.FireUntil=Ticks+12;
            float chance=heavy ? .22f : scout ? .28f : guard ? .055f : .116f;
            chance*=1-.68f*distance/p.Range;
            chance*=.88f+Mathf.Min(p.Experience,80)*.005f;
            chance*=p.Velocity.sqrMagnitude>.25f ? .35f : p.Stance==Stance.Prone ? 1.22f : p.Stance==Stance.Crouch ? 1.1f : 1;
            chance*=1-.78f*p.Strain;
            if (enemy.Inside) chance*=(enemy.Ducked?.055f:.14f)/(1+.7f*enemy.Building.Fortification);
            else if (Map.Sheltered(enemy.Position)) chance*=.13f;
            else if (enemy.Sheltered) chance*=.32f;
            if (enemy.Stance==Stance.Prone) chance*=.51f;
            if (enemy.Walking || enemy.DiveUntil>Ticks) chance*=.8f;
            bool hit=Roll()<chance;
            var aim=(enemy.Aperture-p.Aperture).normalized;
            p.ShotFacing=aim;
            var muzzle=Point(p)+aim.World(0)*(heavy ? 2 : .68f);
            var impact=Point(enemy);
            bool head=hit && enemy.DirectHitCue(Ticks,ref impact);
            if (!hit)
            {
                var miss=enemy.Aperture+new Vector2(Roll()-.5f,Roll()-.5f)*(enemy.Inside ? 2 : 4.7f);
                impact=miss.World(enemy.Inside ? impact.y+Roll()-.5f : Map.Elevation(miss)+.08f);
            }
            if (p.Team.Side>0 || Visible(p)) shots.Add(new Shot(muzzle,impact,p.Team.Side,Ticks,hit));
            if (enemy.Inside) Damage(enemy.Building,heavy ? .049f : .0018f,impact.Ground());
            if (hit) enemy.ResolveInjury(Map,Roll()<(heavy ? .24f : .065f),Roll(),Ticks,aim,head);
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
            p.NextThrow=Ticks+80+KeyDelay(p);
            if (!enemy.Sheltered && !Profile.Armored(enemy.Team.Role))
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
            float angle=Roll()*Mathf.PI*2;
            at=Battlefield.Clamp(at+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(.8f+Roll()*3.8f));
            var building=enemy.Inside && enemy.Building.Contains(at) ? enemy.Building : null;
            p.Team.NextAreaEvent=Ticks+400+KeyDelay(p);
            var landing=at.World(Map.Elevation(at)+(building!=null ? building.Floor+enemy.Lift : 0)+.12f);
            var round=new Grenade(Point(p),landing,p.Team.Side,Ticks);
            bool shown=p.Team.Side>0 || Visible(p);
            live.Add((round,building,shown));
            if (shown) grenades.Add(round);
            --p.Grenades;
            p.ShotFacing=(at-p.Aperture).normalized;
            p.ThrowUntil=Ticks+20;
            p.NextThrow=Ticks+260+p.Key%65;
            p.NextRound=Ticks+26;
            p.Burst=0;
            return true;
        }

        static int KeyDelay(Person p) => p.Key*17%91;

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

        internal void Blast(Grenade round,Structure building)
        {
            var at=round.Landing.Ground();
            Damage(building,.18f,at);
            if (building==null) DamageFreight(at);
            foreach (var p in people)
            {
                if (p.Team.Isolated || !p.Mobile || p.Team.Stats.Travel==Travel.Air) continue;
                float d=DistanceSquared(at,p.Position);
                if (d>=64 || (p.Inside ? p.Building : null)!=building) continue;
                // A grenade through an upstairs window leaves the floor below standing.
                if (building!=null && Mathf.Abs(round.Landing.y-Map.Elevation(at)-building.Floor-.12f-p.Lift)>1.5f) continue;
                if (building==null && !Map.ClearView(at,1.5f,p.Position,1.5f)) continue;
                p.Team.Spacing=Mathf.Min(1,p.Team.Spacing+.3f);
                p.Suppress(at,1.35f*(1-d/64),Ticks);
                if (d>=4.5f*4.5f) continue;
                if (Profile.Armored(p.Team.Role)) { p.Wound(false,Ticks); continue; }
                float chance=d<4 ? .96f : .68f;
                if (p.Sheltered || p.Inside) chance*=.32f;
                if (p.DiveUntil>Ticks) chance*=.25f;
                if (Roll()<chance) p.ResolveInjury(Map,d<4 && Roll()<.87f,Roll(),Ticks,p.Position-at);
            }
        }
    }
}
