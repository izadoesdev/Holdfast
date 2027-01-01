using System;
using UnityEngine;

namespace Siltline
{
    // Who stands where, in a house, a bunker, an outpost or a nest. Whoever comes in, stands a quiet watch, hears of
    // somebody outside or has lost his place asks the same question: which free place is worth the most to him? Every
    // reason is in this file.
    public sealed partial class Structure
    {
        // Per spot in view: ground nobody else looks out on is what counts, then a second pair of eyes on it. Towards the
        // enemy both count more.
        const int Unwatched=8, WatchedOnce=1, Ahead=2;
        // Told which way to watch, every man who sees a spot on that side counts it, and not just the first two.
        const int Asked=16;
        // One shell or one grenade should not reach them all: a comrade on the same floor counts against a place, the more
        // the nearer he stands, and not at all beyond eight metres.
        const int Comrade=16, Apart=2;
        // An open gateway has no sill to get down behind, so it takes a view that no window has.
        const int NoSill=48;
        // Somebody reported outside. That anyone at all sees him, or the weapon he calls for, is worth more than the whole
        // watch over another side and the longest way there. A second gun is worth more than doubling that watch. Then
        // rather straight ahead, and nearer: on the way he sees nothing.
        internal const int Contact=256, Shot=64, Straight=16, Metre=2;
        // On a quiet watch nobody moves for less than this, or for ground nobody watches that is worth as much by itself.
        internal const int Settled=24;
        // One man in three can be spared for the roof. Beyond that it costs the more, the fewer are left at the windows, and
        // every crack in the house counts against it too.
        const int Missed=100, Cracked=48;
        // A drone crew needs one of its men under the open sky, and a Javelin has to climb before it dives on a tank.
        const int OpenSky=160;
        // Nothing up there stops a shell. After one they keep off it for a minute, whatever there is to see.
        const int Deadly=1024, Respite=60*Production.TicksPerSecond;

        int nextRound, nextRelief;
        // Until when each opening that was struck is remembered. Whoever shot at it still lies on it, so it is the worst
        // place in the house at first and as good as ever in the end.
        int[] watchedUntil;
        // The side that was shelled on the roof, and how long it still keeps off it.
        int roofSide, roofRest;

        // What is to be seen from each place, one bit per spot: twenty directions all round the house, each near the wall,
        // across the street and far down it.
        const int Directions=20, Spots=3*Directions;
        struct Survey { internal ulong[] Seen; internal int Walls, Works, Stage; }

        // Whoever asks shares one survey. Previews keep their own: what one player points at must not touch the match.
        Survey watch, preview;

        ulong[] Views(Battlefield map,ref Survey last)
        {
            if (last.Seen==null || last.Works!=Fortification || last.Stage!=Stage)
                last=new Survey { Seen=new ulong[posts.Length], Works=Fortification, Stage=Stage };
            if (last.Walls==map.SightRevision) return last.Seen;
            // Only resurvey points where the ground between the house and the point may have changed.
            var seen=last.Seen;
            var reach=Vector2.one*Radius;
            for (int k=0;k<Spots;k++)
            {
                float turn=k%Directions*(360f/Directions)*Mathf.Deg2Rad;
                var way=new Vector2(BattleMath.Sin(turn),BattleMath.Cos(turn));
                // A long house reaches further than its radius. There it starts at the wall.
                float edge=Mathf.Max(Radius,Mathf.Min(Half.x/Mathf.Abs(way.x),Half.y/Mathf.Abs(way.y)));
                var spot=ToWorld(way*(edge+(k<Directions ? 6 : k<2*Directions ? 20 : 80)));
                if (!map.Size.Inside(spot) || map.SightHolds(Vector2.Min(Center-reach,spot),Vector2.Max(Center+reach,spot),last.Walls)) continue;
                for (int i=0;i<seen.Length;i++)
                    if (Look.Through(map,this,i,spot,1.6f,planning:.5f)) seen[i]|=1ul<<k;
                    else seen[i]&=~(1ul<<k);
            }
            last.Walls=map.SightRevision;
            return seen;
        }

        // The spots on the side an order says to watch: everything within 45 degrees of it.
        ulong SpotsOn(Vector2 toward)
        {
            ulong spots=0;
            if (toward==default) return spots;
            for (int k=0;k<Spots;k++)
            {
                float turn=k%Directions*(360f/Directions)*Mathf.Deg2Rad;
                if (Vector2.Dot((ToWorld(new Vector2(BattleMath.Sin(turn),BattleMath.Cos(turn)))-Center).normalized,toward)>.7f) spots|=1ul<<k;
            }
            return spots;
        }

        internal static int Count(ulong bits)
        {
            bits-=bits>>1&0x5555555555555555ul;
            bits=(bits&0x3333333333333333ul)+(bits>>2&0x3333333333333333ul);
            return (int)(unchecked((bits+(bits>>4)&0x0F0F0F0F0F0F0F0Ful)*0x0101010101010101ul)>>56);
        }

        // A good view means most to an observer, and a gunner gets more out of a long street than a rifleman.
        static bool Observer(Person p) => p.Team.Role is Role.Scout or Role.Sniper or Role.Drone;
        static int Eyes(Person p) => Observer(p) ? 3 : p.SquadGunner || p.ServesLauncher ? 2 : 1;

        // Whoever is changing his place counts where he is going. In a preview he may still be doing that in another house.
        int Place(Person p,int post) => p.Building==this && p.Relief>=0 ? p.Relief : post;

        // What a place is worth to him, given who has the others, and what he can do from it about a man who has been
        // reported.
        int Worth(Person p,int post,Person[] seats,ReadOnlySpan<ulong> views,Battlefield map,int report=0,ulong asked=0)
        {
            ulong once=0, twice=0, seen=views[post];
            // Of a team of lookouts one goes up. Of all the others together it is one in three.
            bool lookout=Lookout(p);
            int against=0, up=1, men=lookout ? 3 : 1;
            for (int i=0;i<seats.Length;i++)
            {
                // Somebody who is still in the air on his way here counts too.
                if (seats[i] is not { } other || other==p || !other.Mobile && !other.Aboard) continue;
                int at=Place(other,i);
                twice|=once & views[at];
                once|=views[at];
                if (Level(at)==Level(post)) against+=Mathf.Max(0,Comrade-(int)(Apart*Vector2.Distance(Cover(at),Cover(post))));
                if (Lookout(other)!=lookout || lookout && other.Team!=p.Team) continue;
                if (!lookout) ++men;
                if (IsRoof(at)) ++up;
            }
            if (IsRoof(post))
            {
                against+=Missed*Mathf.Max(0,3*up-men)/men+Cracked*Stage;
                if (Shelled(p,post)) against+=Deadly;
                if (up==1 && (p.Seeker || p.Team.Role==Role.Drone)) against-=OpenSky;
            }
            against+=Deadly*Watched(post,map.Routes.Game?.Ticks ?? 0)/Person.ThreatMemory;
            // An order that names a side takes the place of the guess that it is the enemy's.
            bool ahead=asked==0 && Vector2.Dot(facings[post],map.Outward(p.Team.Side,Center).normalized)>.5f;
            // All of this is what he adds to the watch as a whole, so whoever improves his own place improves the watch.
            int adds=Count(seen)+Unwatched*Count(seen & ~once)+WatchedOnce*Count(seen & once & ~twice)+
                (ahead ? Ahead*Count(seen & ~twice) : 0)+Asked*Count(seen & asked)-against;
            return Eyes(p)*(adds+report)+(HasSill(post) || IsRoof(post) ? 0 : -NoSill);
        }

        // Who works from a roof rather than from a window.
        static bool Lookout(Person p) => p.Seeker || Observer(p);

        internal void Strike(int post,int tick)
        {
            if (watchedUntil?.Length!=posts.Length) watchedUntil=new int[posts.Length];
            watchedUntil[post]=tick+Person.ThreatMemory;
        }
        internal bool Struck(int post,int tick) => Watched(post,tick)>0;
        int Watched(int post,int tick) => watchedUntil?.Length>post ? Mathf.Max(0,watchedUntil[post]-tick) : 0;

        internal void ClearRoof(int side) => (roofSide,roofRest)=(side,Respite);
        internal void CoolRoof() { if (roofRest>0 && --roofRest==0) roofSide=0; }
        internal bool Shelled(Person p,int post) => IsRoof(post) && roofSide==p.Team.Side;

        // The places nobody else has or is on his way to, one bit each.
        ulong Free(Person p,Person[] seats)
        {
            ulong free=0;
            for (int i=0;i<seats.Length;i++) if (seats[i]==null && SafePost(i)) free|=1ul<<i;
            for (int i=0;i<seats.Length;i++) if (seats[i] is { Mobile:true } other && other!=p) free&=~(1ul<<Place(other,i));
            // An outpost is one trench. Nobody squeezes past a comrade who stands in it.
            if (Ring && p.Inside && p.Post>=0)
                for (int i=0;i<seats.Length;i++)
                    for (int at=Mark(p.Post);(free>>i&1)!=0 && at!=Mark(i);)
                    {
                        at=Next(at,Mark(i));
                        for (int k=0;k<seats.Length;k++)
                            if (seats[k] is { AtPost:true } other && other!=p && Mark(k)==at) free&=~(1ul<<i);
                    }
            return free;
        }

        // A gun nobody works comes before every view. Whoever has the shortest way to it takes it over, also from a man
        // who is down beside it. The one who works it stays. In a nest all three have their hands on it.
        internal bool Serves(Person p) => GunPost(p.Post) && !p.ServesLauncher;
        bool GunManned()
        {
            foreach (var p in Holders) if (p is { Mobile:true, AtPost:true } && Serves(p)) return true;
            return false;
        }
        // Who comes to a man down at the gun draws him aside and takes over. The next one sees to him.
        internal bool TakesOver(Person p,Person fallen) => p.Post>=0 && !p.ServesLauncher && !fallen.Mobile && GunPost(fallen.Post) && !GunManned();
        internal int IdleGun(Person p,int tick)
        {
            if (!HasFixedGun || Contested || GunManned()) return -1;
            int gun=0;
            while (!GunPost(gun)) ++gun;
            if (!SafePost(gun) || Holders[gun] is { } man && (man.Mobile ? !man.ServesLauncher || !man.AtPost : man.Helper!=null)) return -1;
            int way=Walk(p.Post,gun);
            for (int i=0;i<Holders.Length;i++)
            {
                if (Holders[i] is not { } other || other==p) continue;
                if (other.Relief==gun) return -1;
                int his=Walk(i,gun);
                if ((his<way || his==way && i<p.Post) && other.CanTakeGun(tick)) return -1;
            }
            return gun;
        }

        // The best free place for him, given who has the others and what each of them sees. It only answers: a real
        // reservation and a preview both ask here, the preview with a list of its own.
        (int post,int score) Choose(Person p,Person[] seats,ReadOnlySpan<ulong> views,Battlefield map,ulong asked)
        {
            ulong free=Free(p,seats);
            int best=-1, most=int.MinValue;
            for (int i=0;i<seats.Length;i++)
            {
                if ((free>>i&1)==0) continue;
                // The first of a crew goes straight to the gun, the others take their places in order. Somebody with a
                // launcher leaves the gun to them while there is another place.
                if (HasFixedGun && !p.Inside)
                {
                    if (GunPost(i)!=p.Launcher) return (i,0);
                    if (best<0) best=i;
                    continue;
                }
                int worth=Worth(p,i,seats,views,map,asked:asked);
                if (worth<=most) continue;
                most=worth;
                best=i;
            }
            return (best,most);
        }

        internal int Reserve(Person p,Battlefield map)
        {
            if (!Holdable) return -1;
            for (int i=0;i<Holders.Length;i++)
            {
                if (Holders[i]==p) return i;
                if (Holders[i] is { } other && other.Team.Hostile(p.Team)) return -1;
            }
            int free=Choose(p,Holders,HasFixedGun ? default : Views(map,ref watch),map,SpotsOn(p.Team.Watches(this))).post;
            if (free>=0) Holders[free]=p;
            return free;
        }

        // The fight inside. Both sides want the same: that the enemy has as little ground as possible to cross unseen. For
        // each piece of floor closed to him:
        const int Closed=8;
        // Something that stops a bullet in front of him, or a place where others have to get past him.
        const int Behind=12, InTheWay=10;
        // A metre of the way there.
        const int Pace=2;
        // Nobody moves for less. A man at his window has a watch to give up.
        const int Stir=12, OwnWindow=24;

        // All the floor somebody can get to from here without crossing what is watched.
        FloorSet Reach(FloorSet from,FloorSet watched)
        {
            var all=from&~watched;
            for (var open=all;open.Any;)
            {
                FloorSet next=default;
                foreach (int at in open) next|=beside[at];
                open=next&~watched&~all;
                all|=open;
            }
            return all;
        }

        // The number of the lowest bit.
        internal static int First(ulong bits) => Ladder[(int)(((bits&(~bits+1))*0x07EDD5E59A4E28C2ul)>>58)];
        static readonly byte[] Ladder=Numbered();
        static byte[] Numbered()
        {
            var ladder=new byte[64];
            for (int i=0;i<64;i++) ladder[(int)(((1ul<<i)*0x07EDD5E59A4E28C2ul)>>58)]=(byte)i;
            return ladder;
        }

        // Where he should fight from and what he should keep his eyes on. Below zero he is to stay at his window.
        internal (int stop,int look) Stand(Person p,int tick)
        {
            bool attack=Raid.For(p.Team);
            FloorSet once=default, taken=FloorSet.One(0), foes=default, known=default;
            // Unless a rifle holds them up there are always some of the attackers on their way to look, while the others watch.
            bool stuck=attack && HoldsThemUp(tick), looks=attack && p.Fighting && !stuck && p.HasRound;
            int looking=0;
            FloorSet coming=default;
            for (int i=0;i<Places;i++)
            {
                if (Occupant(i) is not { Inside:true, Mobile:true } other || other==p) continue;
                if (other.Team.Hostile(p.Team)) { if (other.At>=0) foes|=FloorSet.One(piece[other.At]); continue; }
                if (!other.Fighting) continue;
                int at=piece[other.Standing];
                if (other.Advancing) { ++looking; coming|=View(at); }
                taken|=FloorSet.One(at);
                once|=View(at);
                if (other.Target is { Fighting:true, At:>=0 } foe && foe.Building==this) known|=FloorSet.One(piece[foe.At]);
            }
            // Attackers look for them in every place they have not seen. Defenders hear where they are.
            if (attack)
            {
                foes=Raid.Unseen;
                known|=Raid.Met|Marked;
                // What somebody is about to see is his.
                foes&=~coming|known;
                looks&=looking<Mathf.Max(1,Pairs);
            }
            else
            {
                if (Raid.Inside<Raid.Men.Count) foes|=FloorSet.One(0);
                if (Raid.Above) foes|=FloorSet.One(piece[Root]);
                known=foes;
            }

            // Where the ropes end nobody stays while others still come down on them.
            var landing=Raid.Above && attack && Raid.Squads.Exists(ComingDown) ? Landing : default;
            taken|=landing;

            // The first two take the corners on either side of the door.
            if (!p.Inside)
                for (int c=sheltered;c<corners;c++)
                    if (!taken[c]) return At(c);

            int from=Mathf.Max(0,p.At), own=p.Fighting ? piece[p.Standing] : -1;
            var floors=Fought(attack,tick);
            if (attack && !(floors&(On(Raid.Floor)|foes)).Any) return At(Below(from,taken,own,landing,stuck ? FieldOfFire(tick) : default));
            var (next,far)=Courses(from);
            // Nobody steps into that. The upper floor they take in one rush, whatever rifle they know of up there.
            var fire=stuck ? FieldOfFire(tick)&~(Raid.Floor==0 ? default : On(Raid.Floor)) : default;
            int before=Reach(foes&~once,once).Count;
            int best=own, most=int.MinValue;
            if (looks) most=int.MinValue;
            else if (own>=0 && (floors&~landing)[own]) most=Value(own)+Stir;
            else if (own<0 && p.Inside) most=OwnWindow;
            if (!attack && own>=0 && SafePost(p.Post) && FromEntry(Level(p.Post))>=Raid.Held && OwnWindow-Pace*(int)far[Mark(p.Post)] is var window && window>most)
                (best,most)=(-1,window);
            for (int c=0;c<spots.Length;c++)
            {
                if (taken[c] || c==own || !floors[c]) continue;
                int value=Value(c);
                if (value<=most) continue;
                most=value;
                best=c;
            }
            return At(best);

            (int,int) At(int c) => c<0 ? (-1,-1) : (spots[c],Watched(c));

            int Value(int c)
            {
                var seen=once|View(c);
                if (known[c] || attack && c==piece[Gate] || Crosses(fire,next,spots[c],from)) return int.MinValue;
                // Nobody runs into the arms of somebody he does not get to see before that.
                for (int at=spots[c];at!=from;at=next[at])
                    if (known[piece[at]] && (!attack || !Searched(piece[next[at]])[piece[at]])) return int.MinValue;
                // Ground the attackers have looked at is done with, whatever they turn their backs on to do it.
                int looked=attack ? (foes&View(c)).Count : 0;
                if (looks && looked==0) return int.MinValue;
                // Without a round he gets out of their sight and leaves the search to the others.
                if (!p.HasRound && (Overlooks(c)&known).Any) return int.MinValue;
                return Closed*(before-Reach(foes&~seen,seen).Count+looked)+(c<sheltered ? Behind : 0)-(c<aside ? 0 : InTheWay)-Pace*(int)far[spots[c]];
            }

            FloorSet View(int at) => attack ? Searched(at) : Overlooks(at);

            // The nearest place in view where one of them could come from.
            int Watched(int c)
            {
                FloorSet view=Overlooks(c), seen=once|view, rest=Reach(foes&~seen,seen), edge=view&foes;
                foreach (int at in view) if ((beside[at]&rest).Any) edge|=FloorSet.One(at);
                if ((view&known).Any) edge=view&known;
                edge&=~FloorSet.One(c);
                int look=-1;
                float nearest=float.MaxValue;
                foreach (int at in edge)
                {
                    float distance=(stops[spots[at]]-stops[spots[c]]).sqrMagnitude;
                    if (distance>=nearest) continue;
                    nearest=distance;
                    look=spots[at];
                }
                return look>=0 ? look : p.Watching;
            }
        }

        // The storeys a side fights on now. The defenders keep whatever they have not given up. The attackers clear what
        // lies behind them, gather below the next one and only go up once a grenade is on its way.
        FloorSet Fought(bool attack,int tick)
        {
            if (!attack) return Raid.Held==0 ? FloorSet.All : Between(Raid.Held,Levels+1);
            var below=Between(0,Raid.Floor);
            return (Raid.Unseen&below).Any ? below : On(Raid.Floor==0 || Raid.Rushing(tick) ? Raid.Floor : Raid.Floor-1);
        }

        // The way there leads over floor that somebody has under fire, or ends on it. Whoever stands in it already gets
        // out of it any way he can.
        bool Crosses(FloorSet fire,int[] next,int to,int from)
        {
            if (fire[piece[to]]) return true;
            if (!fire.Any || fire[piece[from]]) return false;
            for (;to!=from;to=next[to]) if (fire[piece[to]]) return true;
            return false;
        }

        // The floor is theirs. They close up to the stairs, as far as nobody can look down on them.
        int Below(int from,FloorSet taken,int own,FloorSet landing,FloorSet fire)
        {
            var (next,_)=Courses(from);
            int foot=Flight(Raid.Floor).foot, best=own;
            float least=own<0 || !(On(Raid.Floor-1)&~landing)[own] ? float.MaxValue : Cost(own)-6;
            for (int c=0;c<spots.Length;c++)
            {
                if (taken[c] || c==own || !On(Raid.Floor-1)[c]) continue;
                float cost=Cost(c);
                if (cost>=least) continue;
                least=cost;
                best=c;
            }
            return best;

            float Cost(int c) => Crosses(fire,next,spots[c],from) ? 1000 : Far(spots[c],foot)+5*(Overlooks(c)&On(Raid.Floor)).Count;
        }

        // On the stairs they run. Whoever is still with a comrade when it is all over walks again.
        internal bool Dash(Person p,int tick) => Raid is { Decided:0, Floor:>0 } raid && raid.For(p.Team) && raid.Rushing(tick);

        // The posts these men would take one after the other, without promising them. Opponents inside
        // are left out: which windows are free must not tell the player who is in there.
        internal void PlanPosts(ReadOnlySpan<Person> men,Battlefield map,Span<int> chosen,Vector2 toward=default)
        {
            var seats=(Person[])Holders.Clone();
            // Told another way to watch than before, they all pick anew.
            bool anew=toward!=men[0].Team.Watches(this);
            for (int i=0;i<seats.Length;i++)
                if (seats[i]!=null && (seats[i].Team.Hostile(men[0].Team) || anew && seats[i].Team==men[0].Team)) seats[i]=null;
            ulong asked=SpotsOn(toward);
            var seen=HasFixedGun ? default : Views(map,ref preview);
            for (int n=0;n<men.Length;n++)
            {
                int post=Array.IndexOf(seats,men[n]);
                if (post<0) post=Choose(men[n],seats,seen,map,asked).post;
                if (post>=0) seats[post]=men[n];
                chosen[n]=post;
            }
        }

        // The way from one place to another, or from the door (-1), in metres on the flat.
        internal int Walk(int from,int to) => (int)Far(from<0 ? Mark(to,0) : Mark(from),Mark(to));

        // Whoever has lost his window goes to the nearest safe one, on his floor or below. In the rubble no way leads from
        // one place to another.
        internal int Refuge(Person p)
        {
            if (!CanAdapt) return -1;
            ulong free=Free(p,Holders);
            int best=-1, nearest=int.MaxValue;
            for (int i=0;i<Holders.Length;i++)
            {
                if ((free>>i&1)==0 || !HasSill(i) || Level(i)>Level(p.Post)) continue;
                int walk=Walk(p.Post,i);
                if (walk>=nearest) continue;
                nearest=walk;
                best=i;
            }
            return best;
        }

        // While all is quiet a man moves over to a place that is clearly better than his own, or closes the gap a comrade
        // left, one at a time. Every such move makes the watch as a whole better, so it comes to rest.
        int Better(Person p,Battlefield map,int tick)
        {
            if (tick<nextRound) return -1;
            foreach (var other in Holders)
                if (other is { Mobile:true, Inside:true } &&
                    (!other.AtPost || other.Target!=null || other.UnderFire(tick) || other.HasNews(tick))) return -1;
            var (best,gain)=Improves(p,map);
            if (gain<Settled && (gain<=0 || Unwatched*(Alone(p,best)-Alone(p,p.Post))<Settled)) return -1;
            // The one with the most to gain goes, and the others can stay.
            foreach (var other in Holders)
                if (other!=null && other!=p && other.CanStroll(tick) && !Serves(other) && Improves(other,map).gain>gain) return -1;
            return best;
        }

        // Whoever alone watches a side stays there while a comrade who doesn't is about to answer the same report. Nobody
        // can stand in for a gunner or a launcher, or at a window that is being struck.
        bool LeavesToAnother(Person p,Battlefield map,int tick,Vector2 point)
        {
            if (p.DirectedTarget.HasValue || p.Team.SuppressArea.HasValue || p.ServesLauncher || p.UsesMachineGun || p.MemberRole==Role.Sniper ||
                Struck(p.Post,tick) || Unwatched*Alone(p,p.Post)<Settled) return false;
            foreach (var other in Holders)
                if (other!=null && other!=p && other.CanStroll(tick) && !Serves(other) && Unwatched*Alone(other,other.Post)<Settled &&
                    other.WatchReport(tick) is { } same && same.point==point && Response(other,map,same,watchTick:tick)>=0) return true;
            return false;
        }

        // How much ground only he would see from there.
        int Alone(Person p,int post)
        {
            var views=watch.Seen;
            ulong seen=views[post];
            for (int i=0;i<Holders.Length;i++)
                if (Holders[i] is { } other && other!=p && (other.Mobile || other.Aboard)) seen&=~views[Place(other,i)];
            return Count(seen);
        }

        // The free place that is worth the most to him, and how much more than his own.
        internal (int post,int gain) Improves(Person p,Battlefield map)
        {
            var seen=Views(map,ref watch);
            ulong asked=SpotsOn(p.Team.Watches(this));
            var (best,score)=Choose(p,Holders,seen,map,asked);
            return (best,best>=0 ? score-Worth(p,p.Post,Holders,seen,map,asked:asked) : 0);
        }

        // The window he goes to on his watch, or -1 if he stays.
        internal int Round(Person p,Battlefield map,int tick,(Vector2 point,Sighting? contact)? report)
        {
            if (Contested || tick<nextRelief || Collapsed || Serves(p)) return -1;
            int best=report.HasValue ? Response(p,map,report.Value,watchTick:tick) : Better(p,map,tick);
            if (best>=0 && report.HasValue && LeavesToAnother(p,map,tick,report.Value.point)) return -1;
            if (best>=0)
            {
                nextRelief=tick+(report.HasValue ? 10 : 50);
                nextRound=tick+200;
            }
            return best;
        }

        internal void HashPosts(ref Skirmish.LanHash h)
        {
            h.Add(nextRound); h.Add(nextRelief); h.Add(roofSide); h.Add(roofRest);
            if (watchedUntil!=null) foreach (int until in watchedUntil) h.Add(until);
        }

        // The nearest free window from where he is now that looks out on that place, or -1 if that is his own or there is none.
        internal int First(Person p,Vector2 at)
        {
            if (Contested || Collapsed || !Walled) return -1;
            ulong free=Free(p,Holders);
            int best=-1;
            float least=Faces(p.Post,at) ? p.WayTo(p.Post) : float.PositiveInfinity;
            for (int i=0;i<Holders.Length;i++)
            {
                if ((free>>i&1)==0 || !HasSill(i) || !Faces(i,at)) continue;
                float far=p.WayTo(i);
                if (far>=least) continue;
                (best,least)=(i,far);
            }
            return best;
        }

        // Somebody has been reported outside. Stacked windows can share a footprint. Use only the witnessed opening
        // when known, never the opposing building's current occupants.
        internal int Response(Person p,Battlefield map,(Vector2 point,Sighting? contact) report,
            bool reserveShot=false,AreaFire? area=null,int watchTick=-1)
        {
            if (Contested || Collapsed) return -1;
            var (point,contact)=report;
            var stats=contact?.Stats;
            var facing=contact?.Facing ?? default;
            int post=contact?.Post ?? -1;
            // Area fire wants the windows of a house in range, whether or not anyone could be made out behind them.
            bool directed=p.DirectedTarget.HasValue;
            if (!directed) area??=p.Team.SuppressArea;
            var into=area!=null ? area.Value.house : map.StructureAt(point,0);
            if (post>=0 && (into==null || !into.HasPort(post) || into.Post(post)!=point)) return -1;
            // Resolve a position-only report once, retaining every matching storey.
            Span<int> matches=stackalloc int[post<0 && into!=null && !into.Collapsed ? into.posts.Length : 0];
            if (!matches.IsEmpty)
            {
                int count=0;
                for (int j=0;j<into.posts.Length;j++)
                    if (area!=null ? into.HasPort(j) : into.Post(j)==point) matches[count++]=j;
                if (count==0) return -1;
                matches=matches[..count];
            }
            directed|=area!=null;
            // A window trace uses its own sill height. Only ground reports need terrain height.
            bool ground=post<0 && (into==null || into.Collapsed);
            float height=ground && stats!=null ? Skirmish.BodyHeight(map,point,stats.Human,Stance.Stand) : 1.6f;
            bool Covers(Person watcher,int i,ReadOnlySpan<int> openings)
            {
                int tick=map.Routes.Game?.Ticks ?? 0;
                float reach=map.SightLimit(tick,watcher.Instrument(this).Reach(map.SightShare(tick),watcher.NightSight));
                var at=Window(i);
                bool InReach(float distanceSquared,Structure room=null,int opening=-1) =>
                    (!directed || distanceSquared<=watcher.RangeSquared) &&
                    (area!=null || Look.InReach(distanceSquared,reach,room,opening));
                bool Through(int j) => InReach((into.Window(j)-at).sqrMagnitude,into,j) &&
                    Look.Through(map,this,i,point,height,into,j,reach:reach);
                if (post>=0) return Through(post);
                if (ground)
                    return InReach((point-at).sqrMagnitude) &&
                        Look.Through(map,this,i,point,height,launch:Look.LaunchAt(watcher,stats,facing),reach:reach);
                foreach (int j in openings)
                    if (Through(j)) return true;
                return false;
            }

            // Keep a useful angle. An escort can report a vehicle without covering
            // it with a rocket, and sight can extend beyond launcher range.
            var target=post>=0 ? into.Window(post) : point;
            bool InRange(Person watcher,int i) => (target-Window(i)).sqrMagnitude<=watcher.RangeSquared;
            bool needsLauncher=!directed && p.HasTube && Look.LaunchAt(p,stats,facing).HasValue;
            bool wantsShot=needsLauncher || reserveShot || p.Inside && !directed && stats!=null && p.Ammo>0 &&
                p.DirectWeapon(contact?.Vehicle,exposed:contact?.Vehicle?.OpenSeats.Length>0,airborne:contact?.Airborne==true);
            // In a house just taken nobody has a window of his own yet.
            bool watching=p.Post>=0 && Covers(p,p.Post,matches);
            // From an opening that has just been struck he goes to any other, also out of that man's sight.
            bool away=p.Inside && p.Post>=0 && Struck(p.Post,map.Routes.Game?.Ticks ?? 0);
            if (!away && watching && (!wantsShot || InRange(p,p.Post))) return -1;
            if (directed && p.Relief>=0 && Holders[p.Relief]==null && SafePost(p.Relief) && Covers(p,p.Relief,matches)) return p.Relief;

            bool needsGunner=p.Inside && wantsShot && contact is { ByEar:false, Stats:{ Human:true } } &&
                (p.UsesMachineGun || p.MemberRole==Role.Sniper);
            // Who has eyes on it already, and who brings the weapon for it. A comrade's view cannot satisfy an order to
            // take this shot.
            int covering=0, responding=0;
            for (int i=0;i<Holders.Length && !directed;i++)
            {
                if (Holders[i] is not { Inside:true, Mobile:true, Pinned:false } other || other==p) continue;
                // Whoever is changing his place counts where he is going, but not for somebody who is on his way himself:
                // neither turns back for the other. A new arrival on the stairs may outlast the report.
                if (!other.AtPost && (p.Relief>=0 || other.Duty!=Duty.Holding)) continue;
                int at=Place(other,i);
                if (!Covers(other,at,matches)) continue;
                if (needsLauncher && other.ServesLauncher && other.HasTube && InRange(other,at)) needsLauncher=false;
                if (needsGunner && other.MemberRole==p.MemberRole && other.Ammo>0 && InRange(other,at)) needsGunner=false;
                if (!other.AtPost) ++responding;
                ++covering;
            }
            bool specialist=(needsLauncher || needsGunner) && responding<2;

            // He goes where he is worth more than here, less the way there. Two pairs of eyes on it will do, but every gun
            // counts: only ground nobody else would watch keeps a man from the fight.
            var views=Views(map,ref watch);
            ulong free=Free(p,Holders);
            int from=p.Inside ? p.Post : -1, best=-1;
            bool wanted=specialist || reserveShot;
            // One man may keep an eye on a hull his weapon does nothing to. Everybody else has no business in its sight.
            bool helpless=!directed && !wantsShot && stats is { Human:false } && covering>0;
            int Value(int i,bool sees,bool shot) => Worth(p,i,Holders,views,map,!sees ? 0 :
                (covering==0 || shot && wanted ? Contact : 0)+(shot ? Shot : sees && helpless ? -Shot : 0)+
                // To the side he sees less, and steeply down he has to lean out.
                (int)(Straight*Vector3.Dot(facings[i].World(0),(point-Port(i)).World(2*Storey(i)).normalized)))-Metre*Walk(from,i);
            // An order to take this shot leaves him no choice but where to.
            int most=directed || p.Post<0 ? int.MinValue : Value(p.Post,watching,false);
            // Take a shot on this floor before starting for the stairs. A rifleman gives up his
            // place only when no free opening on this floor works for the missing weapon.
            bool local=p.Inside && p.Post>=0 && !directed && wantsShot && contact is { ByEar:false } &&
                (specialist || covering==0);
            int priority=0;
            for (int i=0;i<Holders.Length;i++)
            {
                bool vacant=(free>>i&1)!=0;
                bool sees=!away || directed || Covers(p,i,matches), shot=wantsShot && sees && InRange(p,i);
                bool same=local && shot && Level(i)==Level(p.Post);
                if (!vacant && !(same && specialist && responding==0 && watchTick>=0 && SafePost(i) &&
                    Holders[i] is Person mate && mate.Team==p.Team && mate.CanYieldWindow(watchTick))) continue;
                if (!shot && !away && (watching || covering>=2)) continue;
                int value=Value(i,sees,shot);
                int rank=!same ? 0 : vacant ? 2 : 1;
                if (rank<priority || rank==priority && value<=most || (!away || directed) && !Covers(p,i,matches)) continue;
                priority=rank;
                most=value;
                best=i;
            }
            // Prefer a free firing angle. Only exchange two outside claims
            // when an escort holds the last usable shot for this weapon.
            if (reserveShot && (best<0 || !InRange(p,best)))
                foreach (var mate in p.Team.People)
                {
                    int i=mate.Post;
                    if (mate==p || mate.Inside || mate.Building!=this || i<0 || mate.PostedAt!=null ||
                        !mate.Mobile || Holders[i]!=mate || !SafePost(i) || !InRange(p,i)) continue;
                    if (!p.ServesLauncher && mate.Ammo>0 && InRange(mate,i)) continue;
                    if (Covers(p,i,matches)) return i;
                }
            return best;
        }
    }
}
