using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One fight for a house, from the first attacker at its door until a few seconds after it is decided. Inside, people
    // see, aim, hit, duck and fall by the same rules as in the street.
    internal sealed class Raid
    {
        // The house stays open to view this long after the end.
        internal const int Aftermath=5*Production.TicksPerSecond;
        internal readonly int Alliance, Since;
        // They have come down onto its roof. The floors count from their way in: up from the door, or down from the deck.
        internal readonly bool Above;
        internal bool For(Section team) => team.Alliance==Alliance;
        // Everybody of that side at the door and inside, in the order they came. Whoever falls stays on the list.
        internal readonly List<Person> Men=new(12);
        // The squads they belong to, and which of those have had enough, one bit each.
        internal readonly List<Section> Squads=new(2);
        internal int Beaten;
        internal bool Broken => Beaten==(1<<Squads.Count)-1;
        // Who fires through the opening when there is no grenade, who has got furthest into the house, and who goes first.
        internal Person Gunner, Leader, Point;
        // The piece of floor where they last saw or heard one of the occupants fire from, and when.
        internal int Spot=-1, Covered;
        // The lowest floor the occupants have not given up.
        internal int Held;
        // The floor they are out to take: the first one through the door, the others by the stairs. The deck is theirs once
        // they stand on it.
        internal int Floor;
        internal int Storey => Above ? levels-Floor : Floor;
        [LanLocal("Follows the house")] readonly int levels;
        // They go in from this moment on. Burst is when the last grenade of this rush goes off or its volley ends, Ready
        // when they began to look for a throw, Began when they first turned to this door or these stairs.
        internal int Go, Burst, Ready, Second, Began;
        // When that point man set out through the door or up the last steps.
        internal int First;
        internal bool Rushing(int tick) => Go!=0 && tick>=Go && !Broken;
        // The first man on the stairs has not thrown yet, or it has not gone off.
        internal bool Hold;
        internal void Again(int tick)
        {
            Go=Burst=Second=First=Ready=0;
            Swept=default;
            Point=null;
            Hold=false;
            Began=tick;
        }
        // Once the ground floor is theirs the rest come in as they please. If the others came in over the roof, they go in
        // by the door together with the last rush down the stairs.
        internal bool Open(int tick) => Above ? Floor==levels && Rushing(tick) : Floor>0 && !Broken || Rushing(tick);
        internal int Thrown, Inside, Foes;
        // Pieces of floor nobody has looked at yet, and those that the grenades of this rush reach.
        internal FloorSet Unseen, Swept;
        // Where they have one of the occupants in view right now, up or down.
        internal FloorSet Met;
        // The fewest there have been.
        internal int Least=int.MaxValue;
        // Zero while it goes on.
        internal int Decided;

        internal Raid(Section first,int tick,bool above,int levels)
        {
            this.levels=levels;
            Alliance=first.Alliance;
            Above=above;
            Floor=above ? 1 : 0;
            Squads.Add(first);
            Since=Began=tick;
        }
    }

    // The way into a held house. The attackers line up on both sides of the door, where hardly a window looks down on
    // them, force it, throw a grenade through and go in together. Then they clear it room by room, and floor by floor.
    public sealed partial class Structure
    {
        // From here on a man heads for a place beside the door instead of the step in front of it.
        const float FormUpReach=12, StackReach=4.4f;
        const int StackSize=12;
        // In a file along the wall they stand closer than anywhere else.
        const float Elbow=.8f;
        // A plain door gives way in a second. Boards and bags behind it take longer.
        const int ForceTicks=20, BarricadeTicks=30;
        // The first men at the door give the rest this long to come up, if nobody fires at them, and those at the stairs.
        const int GatherTicks=12*Production.TicksPerSecond, CloseTicks=6*Production.TicksPerSecond;
        // With so many men down in the doorway or on the stairs they give it up.
        const int Choked=2;
        // The occupants prop a broken door up again once they have been left alone.
        const int PropTicks=30*Production.TicksPerSecond;

        readonly List<(Vector2 at,float seen)> stack=new(StackSize);
        (int sight,int routes) stacked;
        int forcedAt, propAt;

        internal Raid Raid { get; private set; }
        internal bool Contested => Raid is { Decided:0 };
        // Once one of them is inside, their own side stops firing into the house.
        internal bool Entered(int side) => Contested && Raid.Alliance==Alliance(side) && Raid.Inside>0;

        // Broken open, not blown away: the leaf still hangs there.
        internal bool DoorForced
        {
            get => doorForced;
            private set
            {
                if (doorForced==value) return;
                doorForced=value;
                SightChanged();
            }
        }
        bool doorForced;

        // The nearest opening somebody in here could look out at him from.
        internal Vector2 Nearest(Vector2 at)
        {
            var nearest=Doorway;
            float least=(at-Doorway).sqrMagnitude;
            for (int i=0;i<posts.Length;i++)
            {
                float d=(Port(i)-at).sqrMagnitude;
                if (Level(i)!=0 || d>=least || !Faces(i,at,readOnly:true)) continue;
                least=d;
                nearest=Port(i);
            }
            return nearest;
        }

        internal bool BesideDoor(Vector2 at) => (at-Door).sqrMagnitude<=StackReach*StackReach;
        internal bool InLine(Vector2 at) => Mathf.Abs(ToLocal(at).x-Entry.x)<DoorHalfWidth+.1f;
        // From here he clears the door frame on a straight line to the doorway.
        internal bool StraightIn(Vector2 at)
        {
            Vector2 from=ToLocal(at), to=ToLocal(Doorway);
            return Mathf.Abs(Mathf.Lerp(from.x,to.x,(Entry.y-from.y)/(to.y-from.y))-Entry.x)<DoorHalfWidth-.3f;
        }

        // From here it is a few steps to the door: straight there, or out from the wall first, round whatever stands
        // beside it.
        internal bool AtStack(Battlefield map,Vector2 at) => BesideDoor(at) && Corner(map,at)!=null;
        internal Vector2? Corner(Battlefield map,Vector2 at)
        {
            if (map.Routes.OpenSegment(at,Door,Travel.Foot)) return Door;
            var turn=ToWorld(new Vector2(ToLocal(at).x,ToLocal(Door).y));
            return map.Routes.OpenSegment(at,turn,Travel.Foot) && map.Routes.OpenSegment(turn,Door,Travel.Foot) ? turn : null;
        }

        // Places on either side of the opening, never in line with it, as close to the wall as one can stand. Those under
        // the fewest windows and out of sight from most of the floor inside come first.
        List<(Vector2 at,float seen)> Stack(Battlefield map)
        {
            // Kept until something changes that they were chosen by: the walls and the door here, whatever stands or has been
            // dug around it, or where one can walk. Who asked first, and when, must not matter.
            Vector2 house=Vector2.one*Radius, near=Vector2.one*(StackReach+1);
            int routes=map.Routes.RevisionOf(Travel.Foot);
            if (stacked.routes==routes && map.SightHolds(Vector2.Min(Center-house,Door-near),Vector2.Max(Center+house,Door+near),stacked.sight)) return stack;
            stacked=(map.SightRevision,routes);
            stack.Clear();
            const int files=9, ranks=3;
            System.Span<Vector2> places=stackalloc Vector2[2*files*ranks];
            System.Span<int> windows=stackalloc int[places.Length];
            System.Span<int> inside=stackalloc int[places.Length];
            int count=0;
            var opening=ToWorld(Entry);
            for (int file=0;file<2*files;file++)
            {
                float aside=(DoorHalfWidth+.35f+file/2*.45f)*((file&1)==0 ? 1 : -1);
                int rank=0;
                for (float off=.4f;rank<ranks && off<2*StackReach;off+=rank>0 ? Elbow : .2f)
                {
                    var at=ToWorld(Entry+new Vector2(aside,-off));
                    if (Contains(at,.3f) || !map.Size.Inside(at,1) || !map.Routes.Free(at,Travel.Foot) || !AtStack(map,at)) continue;
                    ++rank;
                    int seen=0;
                    for (int i=0;i<posts.Length;i++)
                        if (Faces(i,at,readOnly:true) && Look.Through(map,this,i,at,1.1f,planning:.35f)) ++seen;
                    places[count]=at;
                    windows[count]=seen;
                    inside[count++]=InView(map,at);
                }
            }
            while (stack.Count<StackSize)
            {
                int best=-1;
                float lowest=float.MaxValue;
                for (int i=0;i<count;i++)
                {
                    if (windows[i]<0) continue;
                    float cost=windows[i]*StackReach+inside[i]+(places[i]-opening).magnitude;
                    if (cost<lowest) { lowest=cost; best=i; }
                }
                if (best<0) break;
                var chosen=places[best];
                stack.Add((chosen,windows[best]*StackReach+inside[best]));
                for (int i=0;i<count;i++)
                    if ((places[i]-chosen).sqrMagnitude<Elbow*Elbow) windows[i]=-1;
            }
            return stack;
        }

        internal IReadOnlyList<(Vector2 at,float seen)> DoorPlaces(Battlefield map) => Stack(map);

        // The best free place he can walk to for a man who has come to force the door. None while the house is far off or empty.
        internal Vector2? FormUp(Person p,Battlefield map)
        {
            if (Side==0 || !p.Team.Hostile(Side) || (p.Position-Door).sqrMagnitude>FormUpReach*FormUpReach) return null;
            Vector2? best=null;
            float lowest=float.MaxValue;
            var opening=ToWorld(Entry);
            map.Survey(p,Door,StackReach+2*Elbow);
            foreach (var (at,seen) in Stack(map))
            {
                float cost=seen+2*(at-opening).magnitude+(p.Position-at).magnitude;
                if (cost>=lowest || !map.Vacant(at,Elbow*Elbow) || !map.Routes.Reachable(p.Position,at,Travel.Foot)) continue;
                lowest=cost;
                best=at;
            }
            return best;
        }

        internal static bool HasRoom(Person p,Vector2 at,Battlefield map)
        {
            map.Survey(p,at,Elbow);
            return map.Vacant(at,Elbow*Elbow);
        }

        // Somebody has come for a house that others hold. False once none of them can fight any more: then he walks in.
        internal bool Besiege(Person p,Battlefield map,int tick,bool above=false)
        {
            if (!Contested)
            {
                if (!Array.Exists(Holders,h=>h is { Inside:true, Mobile:true })) { Surrendered(map,tick,p.Team); return false; }
                Raid=new(p.Team,tick,above,Levels) { Unseen=FloorSet.Under(spots.Length) };
            }
            if (!Raid.For(p.Team) || Raid.Men.Contains(p)) return true;
            int squad=Raid.Squads.IndexOf(p.Team);
            if (squad<0) Raid.Squads.Add(p.Team);
            // One that has been beaten back waits outside until the others are through with it.
            else if ((Raid.Beaten>>squad&1)!=0) return true;
            Raid.Men.Add(p);
            return true;
        }

        // The house is no longer theirs. Whoever is hurt too badly to walk is brought out to the door, where the usual rescue
        // rules apply, the dead stay where they fell, and those on their way here lose their place. Whoever searched the house calls it in, so that their mates
        // outside needn't go round its windows any more.
        void Surrendered(Battlefield map,int tick,Section finder)
        {
            // They count like those who attack. Whoever gets up again later doesn't go back in there alone.
            foreach (var holder in Holders)
                if (holder is { Inside:true, Team: var team } &&
                    Array.FindAll(Holders,p=>p is { Inside:true } && p.Team==team).Length>=Array.FindAll(team.People,p=>p.Mobile && p.Building==this).Length &&
                    Repel(team,tick)) team.FallBack(this,map,tick);
            foreach (var holder in Holders)
                if (holder is { Inside:true })
                {
                    map.Routes.Game?.ReportLoss(holder,finder);
                    if (holder.Health==Condition.Dead) holder.LieStill();
                    else holder.Eject(map,tick);
                }
                else holder?.YieldReservation();
        }

        // The defenders turn to their door within a second. It takes them longer to get a grenade out.
        internal bool Alerted(int tick,int after=AlertTicks) => tick>=Raid.Since+after;
        internal const int AlertTicks=8, DropTicks=50;

        // At most three for a house. One of them is kept back for the stairs.
        internal bool MoreGrenades => Raid.Thrown<(Raid.Floor>=(Raid.Above ? 1 : 0) && Raid.Floor<(Raid.Above ? Levels : Levels-1) ? 2 : 3) &&
            Raid.Men.Exists(p=>(p.Inside || Raid.Floor==0) && p.Mobile && p.Grenades>0);

        // On the rope to its deck, or still in the aircraft above it.
        bool ComingDown(Person p) => Raid.Above && p.Mobile && p.Team.DropRoof==this && (p.Aboard || p.Descent is { OffRoof:false });
        bool ComingDown(Section team) => Array.Exists(team.People,ComingDown);

        // They go in together, once the last of them has come up. Under fire two are enough.
        internal bool Gathering(int tick)
        {
            if (tick>=Raid.Began+(Raid.Floor>0 ? CloseTicks : GatherTicks)) return false;
            // From above a grenade only has to be dropped. Whoever has them under fire gets it before the rest have come up.
            if (Raid.Above && Known(tick) && MoreGrenades) return false;
            if (Raid.Floor>0) return Raid.Squads.Exists(ComingDown) || Raid.Men.Exists(p=>p.Mobile && !p.Pinned && p.Target==null &&
                !(p.Inside && p.Planted && FloorOf(p)==Raid.Floor-1));
            Section last=null;
            int here=0;
            bool coming=false, fire=false;
            foreach (var man in Raid.Men)
            {
                if (man.Mobile && !man.Pinned) ++here;
                fire|=man.UnderFire(tick);
                if (man.Team==last) continue;
                last=man.Team;
                foreach (var p in last.People)
                    coming|=p.Building==this && p.Mobile && !p.Inside && !p.Pinned && p.TravelPending && !BesideDoor(p.Position);
            }
            return coming && !(fire && here>1);
        }

        // Who is still in it, what they have seen of the house, and whether that decides it.
        internal void Review(Battlefield map,int tick)
        {
            var raid=Raid;
            int able=0, inside=0, through=0, there=0, foes=0;
            float ahead=raid.Leader is { Inside:true, Mobile:true, At:>=0 } leader && leader.Building==this ? Far(Root,leader.At)+3 : -1;
            if (ahead<0) raid.Leader=null;
            // Until he is heard from again, whoever was there before the burst counts for nothing.
            if (tick==raid.Burst && raid.Spot>=0 && raid.Swept[raid.Spot]) raid.Covered=Mathf.Min(raid.Covered,tick-Memory);
            FloorSet seen=default, held=default;
            for (int i=raid.Men.Count-1;i>=0;i--)
            {
                var p=raid.Men[i];
                if (!p.Mobile) continue;
                if (p.Building!=this || !p.Inside && !(Opposed(p) && (BesideDoor(p.Position) || p.Walking && BesideDoor(p.Goal))))
                {
                    raid.Men.RemoveAt(i);
                    continue;
                }
                ++able;
                if (p.Target is { Inside:true, At:>=0, Pinned:false } foe && foe.Building==this) Mark(foe,tick);
                if (!p.Inside) continue;
                ++inside;
                if (!p.OnWayOut && FloorOf(p)>=raid.Floor) ++through;
                if (!p.OnWayOut && Through(p)) ++there;
                if (p.At<0) continue;
                seen|=Searched(piece[p.At]);
                float far=Far(Root,p.At);
                if (far<=ahead) continue;
                ahead=far;
                raid.Leader=p;
            }
            int below=0;
            raid.Met=default;
            foreach (var holder in Holders)
            {
                if (holder is not { Inside:true, Mobile:true }) continue;
                ++foes;
                if (holder.At<0) continue;
                int at=piece[holder.At];
                if (On(raid.Held)[at]) ++below;
                raid.Met|=seen&FloorSet.One(at);
                if (holder.Pinned) continue;
                held|=FloorSet.One(at);
                if (tick<holder.FireUntil && holder.Target is { } mark && raid.Men.Contains(mark)) Mark(holder,tick);
            }
            // He has gone, or has his head down.
            if (raid.Spot>=0 && (seen&~held)[raid.Spot]) raid.Spot=-1;
            // Outnumbered two to one they give up the ground floor and hold the head of the stairs. Nobody lets himself be
            // driven out onto the roof.
            if (raid.Held<Levels-1 && storeys[raid.Held+1].Any && inside>=Mathf.Max(1,2*below)) ++raid.Held;
            raid.Foes=foes;
            raid.Inside=inside;
            var floor=FloorSet.Under(spots.Length);
            // Where they know of a rifle they are not finished.
            raid.Unseen=raid.Unseen&floor&~seen|raid.Met|Marked;
            // They have been everywhere and somebody is still here. Once more round the house.
            if (!raid.Unseen.Any && foes>0) raid.Unseen=floor&~seen;
            raid.Least=Mathf.Min(raid.Least,raid.Unseen.Count);
            GiveUp(map,tick);
            // Nobody in there can fight any more, and somebody of theirs is in it. Until their last grenade has gone off nobody
            // goes on.
            if (foes==0 && inside>0 && tick>raid.Burst)
            {
                Surrendered(map,tick,(raid.Leader ?? raid.Men.Find(p=>p.Mobile && p.Inside)).Team);
                // The last one fell while they were on their way out.
                raid.Beaten=0;
                foreach (var team in raid.Squads) team.Rally(this,map);
                Decide(map,tick);
            }
            else if (able==0 && !raid.Squads.Exists(ComingDown) || raid.Broken && inside==0) Decide(map,tick);
            else if (!raid.Broken)
            {
                // With nobody left to look for on this floor, the foot of the stairs is their next door. And if nobody
                // has got through, they begin again with another grenade.
                int next=0;
                while (raid.Unseen.Any && next<Levels && !(raid.Unseen&On(next)).Any) ++next;
                bool on=inside>0 && next>raid.Floor, back=inside==0 && raid.Floor>0 && !raid.Above;
                if (on || back) raid.Floor=back ? 0 : next;
                if (on || back || raid.Go!=0 && (there==0 && raid.Point is { Mobile:false } || through==0 && tick>=Mathf.Max(raid.Go,DoorFreeAt)+Rush))
                    raid.Again(tick);
            }
        }

        // Each squad for itself: with two of its men down in the doorway or on the stairs, or with half of those who got in
        // down, it goes back out. Whoever fell on the way doesn't count: the
        // way back leads over the same ground. Counting them too lost 1.9 +- 0.6 % of the houses in 743 paired storms and
        // saved 0.03 +- 0.02 men each.
        void GiveUp(Battlefield map,int tick)
        {
            for (int i=0;i<Raid.Squads.Count;i++)
            {
                var team=Raid.Squads[i];
                int fallen=0, choked=0, able=0;
                foreach (var p in Raid.Men)
                {
                    if (p.Team!=team || p.Mobile) continue;
                    ++fallen;
                    if (InGateway(p)) ++choked;
                }
                foreach (var p in team.People) if (p.Mobile && p.Building==this || ComingDown(p)) ++able;
                if ((Raid.Beaten>>i&1)!=0) { if (able==0) Repel(team,tick); continue; }
                if (choked<Choked && fallen<Mathf.Max(1,able)) continue;
                Raid.Beaten|=1<<i;
                team.FallBack(this,map,tick);
                Raid.Men.RemoveAll(p=>p.Building!=this);
            }
        }

        // The floor somebody fights on or is on his way to, counted from their way in like all of these.
        int FloorOf(Person p) => FromEntry(StoreyOf(p.Fighting ? p.Standing : Mathf.Max(0,p.At)));
        int FloorAt(int spot) => FromEntry(StoreyOf(spots[spot]));
        int FromEntry(int storey) => Raid.Above ? Levels-storey : storey;
        FloorSet On(int floor) => storeys[FromEntry(floor)];
        FloorSet Between(int first,int end)
        {
            FloorSet floors=default;
            for (int i=first;i<end;i++) floors|=On(i);
            return floors;
        }
        // The flight that leads onto that floor, from the end they come from. The first stop they reach in the house.
        (int foot,int head) Flight(int floor) => Raid.Above ? (flights[Levels-floor].head,flights[Levels-floor].foot) : flights[floor-1];
        int Root => Raid.Above ? flights[Levels-1].head : 0;
        int StoreyOf(int stop)
        {
            int storey=Levels;
            while (storey>0 && !storeys[storey][piece[stop]]) --storey;
            return storey;
        }

        // The stop where they come onto the floor they are out to take.
        int Gate => Raid.Floor==0 ? 0 : Flight(Raid.Floor).head;

        const int Rush=2*Production.TicksPerSecond;

        // A rifle they know about, above all one that is trained on the way in. They remember it for a while.
        void Mark(Person foe,int tick)
        {
            (Raid.Spot,Raid.Covered)=(piece[foe.At],tick);
        }
        FloorSet Marked => Raid.Spot>=0 ? FloorSet.One(Raid.Spot) : default;
        const int Memory=10*Production.TicksPerSecond;
        internal bool Known(int tick) => Raid.Spot>=0 && tick<Raid.Covered+Memory;
        // One of them has him in his sights. While he keeps him busy the others move.
        bool Engaged => Raid.Men.Exists(p=>p is { Inside:true, Mobile:true, Pinned:false, OnWayOut:false, Target:{ Inside:true, At:>=0 } foe } &&
            foe.Building==this && piece[foe.At]==Raid.Spot);
        bool HoldsThemUp(int tick) => Known(tick) && !Engaged;
        // The floor he has under fire.
        FloorSet FieldOfFire(int tick) => Known(tick) ? Overlooks(Raid.Spot) : default;
        // He stops them: there is ground in the rooms they hold or the way on that they would have to cross under his eyes.
        // From the stairs beyond he also covers the floor they are still taking.
        internal bool Stopped(int tick) => Raid.Inside>0 && Known(tick) && Raid.Covered<tick &&
            (FieldOfFire(tick)&(FloorAt(Raid.Spot)>Raid.Floor ? On(Raid.Floor) : Raid.Floor==0 ? storeys[0]&~FloorSet.One(0) : On(Raid.Floor-1))).Any;
        // Where the attackers were last fired at from, as a stop.
        internal int Rifle(Section team) => Raid!=null && Raid.For(team) && Raid.Spot>=0 ? spots[Raid.Spot] : -1;

        // One man goes through the door or up the last steps alone. A second later the others follow. If he has not got
        // through, the next one is alone again.
        bool Follows(Person p,int tick)
        {
            const int alone=Production.TicksPerSecond, most=3;
            if (p==Raid.Point) return true;
            if (Raid.Hold && Raid.Point==null) return p.Grenades>0;
            int climbing=0;
            foreach (var mate in Raid.Men) if (mate is { Inside:true, Mobile:true, OnWayOut:false } && FloorOf(mate)>=Raid.Floor && !Through(mate)) ++climbing;
            if (climbing>=most) return false;
            if (tick<Raid.First+alone) return false;
            return true;
        }

        // He has set out. Whoever does so while nobody is through or on his way is the first.
        void Sent(Person p,int tick)
        {
            if (p==Raid.Point && Raid.First!=0) return;
            Raid.First=tick;
            if (!Raid.Men.Exists(mate=>mate!=p && mate is { Inside:true, Mobile:true, OnWayOut:false } && (Through(mate) || Raid.Floor>0 && FloorOf(mate)>=Raid.Floor))) Raid.Point=p;
        }

        // He has reached the floor they are out to take.
        bool Through(Person p) => Raid.Above ? p.Lift<=Pitch*Raid.Storey+.1f : p.Lift>=Pitch*Raid.Floor-.1f;

        // The nearest place in view from there where one of them could still be. Below zero there is none.
        internal int Suspect(Person p,int stop)
        {
            if (Raid is not { Decided:0 } || !Raid.For(p.Team) || stop<0) return -1;
            int near=-1;
            float least=float.MaxValue;
            foreach (int spot in Overlooks(piece[stop])&Raid.Unseen)
            {
                int at=spots[spot];
                float away=(stops[at]-stops[stop]).sqrMagnitude;
                if (away>=least) continue;
                least=away;
                near=at;
            }
            return near;
        }

        // In the way of everybody who comes after him.
        bool InGateway(Person p) => p.Inside && p.Building==this ? OnStairs(p) || p.Lift<1 && (p.Position-Doorway).sqrMagnitude<1 ||
                Raid.Floor>0 && Mathf.Abs(p.Lift-stops[Gate].y)<1 && (p.Position-StopAt(Gate).Ground()).sqrMagnitude<1 :
            InLine(p.Position) && Person.OnStep((p.Position-Door).sqrMagnitude);
        internal static bool OnStairs(Person p) => Mathf.Abs(p.Lift/p.Building.Pitch-Mathf.Round(p.Lift/p.Building.Pitch))>.02f;

        void Decide(Battlefield map,int tick)
        {
            Raid.Decided=tick;
            if (Raid.Broken)
                foreach (var team in Raid.Squads) { team.FallBack(this,map,tick); Repel(team,tick); }
            foreach (var p in Raid.Men)
                if (p.Building!=this) continue;
                else if (!p.Inside) p.Enter();
                else if (p.Health==Condition.Dead) p.LieStill();
                else if (!p.Mobile) p.Eject(map,tick);
            foreach (var holder in Holders)
                if (holder is { Inside:true, Health:Condition.Dead }) holder.LieStill();
            Census();
        }

        // Squads that lost their fight for this house, with the last order each of them had then, and those whose attack on it
        // was broken off. The latter only keep an eye on it.
        readonly List<(Section team,int order,bool watch)> repelled=new(2);
        bool Repel(Section team,int tick,string why=null)
        {
            if (!team.LoseEntry(this,tick,why)) return false;
            repelled.RemoveAll(r=>r.team==team);
            repelled.Add((team,team.LastOrder,false));
            return true;
        }

        // A shell into a house that has half given way: whoever isn't told to stay exactly here gets out before it falls on
        // him, and goes back in by himself once none has hit it for a while.
        internal void DriveOut(Battlefield map,int tick)
        {
            foreach (var (team,_,watch) in repelled) if (!watch) team.EntryLostUntil=tick+Section.Regroup;
            if (holders==null || Contested) return;
            foreach (var p in holders)
                if (p is { Inside:true, Mobile:true } && !p.Team.Holding && Repel(p.Team,tick,"Shelled out of ")) p.Team.FallBack(this,map,tick);
        }
        internal void Watch(Section team,int order)
        {
            if (!repelled.Exists(r=>r.team==team)) repelled.Add((team,order,true));
        }

        // Whoever drove them off has bled out since, or gone. Those of them who are still beside the house, have got over it
        // and have been sent nothing else go in after all. If none of them does, one who has it in view tells the player.
        internal void CallBack(Skirmish game) { if (repelled.Count>0 && !Contested) Recall(game); }
        void Recall(Skirmish game)
        {
            // Those who have just been driven out may still be on the stairs.
            var able=Array.Find(Holders,h=>h is { Inside:true, Mobile:true } && !(h.GoingOut && h.Team.Garrison!=this));
            float near=Radius+FormUpReach;
            int settled=0;
            for (int i=repelled.Count-1;i>=0;i--)
            {
                var (team,order,watch)=repelled[i];
                var unit=game.Desk(team.Side).Units[team.Id];
                if (watch)
                {
                    if (!Holdable || team.Wiped || team.Safe || unit.Issued!=order || able!=null && !team.Hostile(able.Team)) repelled.RemoveAt(i);
                    else if (settled==0 && able==null && (game.Ticks+Id)%Production.TicksPerSecond==0 && !team.Isolated &&
                        !repelled.Exists(r=>!r.watch && r.team.Side==team.Side) && game.PlacesFrom(unit,this,~0ul)!=0)
                    {
                        game.Desk(team.Side).LogAt(game.Ticks,DeskUpdate.Unoccupied,$"{team.Call} / Nobody left to fight in {Name}",true,Door,unit:team.Id);
                        settled=team.Side;
                    }
                    continue;
                }
                if (!Holdable || team.Wiped || team.Safe || team.LastOrder!=order || team.AwaitingOrder(unit) ||
                    able!=null && !team.Hostile(able.Team)) { repelled.RemoveAt(i); continue; }
                if (able!=null || game.Ticks<team.EntryLostUntil || Array.Exists(team.People,p=>p.Inside) || team.BreakingSince>=0 || team.Isolated || team.Riding!=null || team.Work!=null ||
                    !Array.Exists(team.People,p=>p.Mobile && (p.Position-Center).sqrMagnitude<near*near)) continue;
                repelled.RemoveAt(i);
                team.Return(this,game.Map,game.Ticks);
                settled=team.Side;
            }
            if (settled!=0) repelled.RemoveAll(r=>r.watch && r.team.Side==settled);
        }

        // It has fallen down over their heads.
        internal void Abandon(int tick)
        {
            repelled.Clear();
            if (Contested) Raid.Decided=tick;
        }

        // The view has seen the end of it.
        internal void CloseRaid(int tick)
        {
            if (Raid is { Decided:>0 } raid && tick>=raid.Decided+Raid.Aftermath &&
                !raid.Men.Exists(p=>p.Inside && p.Mobile && p.Building==this && p.Post<0)) Raid=null;
        }

        // One behind the other, whoever is nearest to the opening first. A launcher or an empty rifle is no use in a room. Only the next
        // two step in front of the door, and they stop for nobody who has his head down. The others keep to the wall
        // until it is their turn. Whoever has one of them in his sights stops and fires, once he is past the opening.
        internal void SendIn(Battlefield map,int tick,bool open)
        {
            Person next=null, after=null;
            if (open)
                foreach (var p in Raid.Men)
                {
                    if (p.Inside || !p.Mobile || p.Target is { Inside:true, Pinned:false } || !p.WaitingAtDoor(map)) continue;
                    if (next==null || Ahead(p)<Ahead(next)) (next,after)=(p,next);
                    else if (after==null || Ahead(p)<Ahead(after)) after=p;
                }
            foreach (var p in Raid.Men)
                if (p!=next && p!=after && p is { Inside:false, Mobile:true, Target:{ Inside:true } } && !InLine(p.Position)) p.StandFast(map);
            next?.CloseUp(map);
            after?.CloseUp(map);
            float Ahead(Person p) => (p.Position-Door).sqrMagnitude+(p.Launcher || !p.HasRound ? 100 : 0);
            if (next!=null && (Raid.Floor>0 || Follows(next,tick)) && next.GoIn(map,tick) && Raid.Floor==0) Sent(next,tick);
        }
        // In a rush the next man is this close behind.
        internal const int Abreast=5;

        // One of each two looks round the next corner, the other watches.
        int Pairs => Raid.Inside/2;

        // Both sides look for better places, one man after the other. From room to room only two of them, or one of each two
        // attackers, are on the move at a time. To the stairs and up them the attackers go all together.
        internal void Direct(Battlefield map,int tick)
        {
            bool attack=(tick&2)!=0;
            if ((tick&1)!=0 || Raid.Broken && attack || !attack && !Alerted(tick)) return;
            int men=attack ? Raid.Men.Count : Holders.Length, most=attack ? Mathf.Max(2,Pairs) : 2, moving=0;
            var fought=Fought(attack,tick);
            bool cleared=attack && Raid.Floor>0 && !(fought&Raid.Unseen&~On(Raid.Floor)).Any;
            for (int i=0;i<men;i++)
            {
                if (Man(i) is not { Inside:true, Mobile:true, Advancing:true } p) continue;
                // That floor has been given up while he was on his way to it.
                if (!fought[piece[p.Standing]] && MayGo(p) && Goes(p,Stand(p,tick))) return;
                if (!cleared || FloorOf(p)>=Raid.Floor) ++moving;
            }
            for (int k=0;k<men;k++)
            {
                var p=Man((tick/4+k)%men);
                if (p is not { Inside:true, Mobile:true } || !p.CanShift(tick) || attack && Queues(p)) continue;
                bool together=cleared && FloorOf(p)<Raid.Floor;
                if (attack && moving>=most && !together || !MayGo(p)) continue;
                var place=Stand(p,tick);
                // Turning round where he is takes nobody's turn.
                bool turns=!attack && place.stop==p.At;
                if (moving>=most && !together && !turns) continue;
                Goes(p,place);
                if (!together && !turns) return;
            }

            // Up the stairs they go one behind the other, also whoever is still on his feet from the search below.
            bool Climbs(Person p) => attack && cleared && Raid.Rushing(tick) && FloorOf(p)<Raid.Floor;
            bool MayGo(Person p) => !Climbs(p) || Follows(p,tick);
            bool Goes(Person p,(int stop,int look) place)
            {
                bool climbs=Climbs(p);
                if (!p.TakeStand(place.stop,place.look)) return false;
                if (climbs) Sent(p,tick);
                return true;
            }

            Person Man(int i) => attack ? Raid.Men[i] : Holders[i];

            // Up the stairs one follows the other, whoever is nearest to them first.
            bool Queues(Person p)
            {
                if (Raid.Floor==0 || Raid.Go==0 || FloorOf(p)>=Raid.Floor) return false;
                int foot=Flight(Raid.Floor).foot;
                foreach (var mate in Raid.Men)
                    if (mate!=p && mate is { Inside:true, Mobile:true } && mate.CanShift(tick) && FloorOf(mate)<Raid.Floor && Follows(mate,tick) &&
                        Far(mate.At,foot)<Far(p.At,foot)) return true;
                return false;
            }
        }

        // The foremost man of a side. Each side only knows its own.
        internal Person Front(int side)
        {
            if (Raid==null || Raid.Alliance==Alliance(side)) return Raid?.Leader;
            Person first=null;
            foreach (var p in Holders)
                if (p is { Fighting:true, Mobile:true, At:>=0 } && !p.Team.Hostile(side) &&
                    (first==null || Far(Root,p.At)<Far(Root,first.At))) first=p;
            return first;
        }

        // One of theirs in here or at the door who has this enemy in view.
        internal Person Onlooker(Battlefield map,Person enemy,int side)
        {
            for (int i=0;i<Places;i++)
                if (Occupant(i) is { Mobile:true } p && !p.Team.Hostile(side) && p.Meets(enemy) && !Secluded(p,enemy) && InSight(map,p,enemy))
                    return p;
            return null;
        }

        // True once the way in is open.
        internal bool ForceDoor(int tick)
        {
            propAt=tick+PropTicks;
            if (!DoorRemains) return true;
            if (forcedAt==0) forcedAt=tick+ForceTicks+BarricadeTicks*Fortification;
            if (tick<forcedAt && (Raid==null || !BreachDoor(tick))) return false;
            DoorForced=true;
            return true;
        }

        // A team that has brought a charge for it does not wait for the door to give way.
        bool BreachDoor(int tick)
        {
            foreach (var p in Raid.Men)
            {
                if (p.Team.HoldFire || p.Team.ReadyCharge(tick)!=p || !p.WaitingAtDoor(p.Team.Field)) continue;
                p.Team.SpendCharge(tick);
                return true;
            }
            return false;
        }

        // Where something can be thrown in from the front: through a window on the ground floor, or the door for a number
        // below zero.
        internal (float middle,float width) Opening(int post) => post<0 ? (Entry.x,DoorRemains ? 0 : DoorHalfWidth) :
            geometry[post].Side==0 && Level(post)==0 && !geometry[post].Door && HasPort(post) ? (ToLocal(Port(post)).x,PortHalfWidth(post)) : default;

        internal void LeaveDoor(int tick)
        {
            forcedAt=0;
            if (!DoorForced || Inside==0 || tick<propAt) return;
            DoorForced=false;
        }

        // A place to throw at on the floor they are out to take: beside one of those from which somebody can cover the
        // head of the stairs.
        internal Vector3 Above(float pick,float x,float y)
        {
            FloorSet covering=Overlooks(piece[Gate])&On(Raid.Floor), covers=covering&Crouched;
            if (Answering)
            {
                covering=Marked;
                covers=default;
                foreach (int at in Overlooks(Raid.Spot)&storeys[StoreyOf(spots[Raid.Spot])])
                    if ((stops[spots[at]]-stops[spots[Raid.Spot]]).sqrMagnitude<Splinters*Splinters) covering|=FloorSet.One(at);
            }
            if (covers.Any && pick<.8f) (covering,pick)=(covers,pick/.8f);
            int chosen=Gate, skip=(int)(pick*covering.Count);
            foreach (int at in covering) if (skip--==0) chosen=spots[at];
            return stops[chosen]+new Vector2(2*x-1,2*y-1).World(0)*.8f;
        }

        // So far from the burst nobody keeps his head up.
        const float Splinters=3.5f;
        // They have noticed one of them on the ground floor.
        internal bool Noticed => Raid.Spot>=0 && storeys[0][Raid.Spot];
        // The next throw is for the rifle that has stopped them.
        bool Answering => !Raid.Hold && Raid.Spot>=0 && Raid.Inside>0;

        // The places behind the furniture that stops a bullet.
        FloorSet Crouched => FloorSet.Under(sheltered)&~FloorSet.One(0);
        internal const int Hides=200;

        // The pieces of floor a burst reaches, one bit each, and what that is worth to them: most of all where the way in
        // is covered from, and nothing if it misses the rifle that has stopped them.
        internal (FloorSet floor,int worth) Reached(Battlefield map,Vector3 burst,int least)
        {
            const float chest=.8f;
            FloorSet covering=Answering ? Marked : Overlooks(piece[Gate]), floor=default;
            float ground=SightMap.SightBase(Center,this)+Floor;
            int on=Answering ? spots[Raid.Spot] : Gate;
            if (burst.y-ground-stops[on].y is <-.1f or >1) return default;
            foreach (int at in storeys[StoreyOf(on)])
                if ((stops[spots[at]].Ground()-burst.Ground()).sqrMagnitude<Splinters*Splinters) floor|=FloorSet.One(at);
            if (Worth()<=least) return default;
            foreach (int at in floor)
                if (ShotPath.Crosses(map,this,burst,stops[spots[at]]+Vector3.up*(ground+chest))) floor&=~FloorSet.One(at);
            return Answering && !(floor&covering).Any ? default : (floor,Worth());

            int Worth() => (floor&~Raid.Swept).Count+2*(floor&~Raid.Swept&covering).Count+Hides*(floor&~Raid.Swept&covering&Crouched).Count;
        }

        // On the way up to the floor they are out to take, this high above the last one or higher.
        internal bool UnderParapet(Person p,float height) => !Raid.Above && OnStairs(p) && p.Lift>=Pitch*(Raid.Floor-1)+height;

        internal void HashEntry(ref Skirmish.LanHash h)
        {
            h.Add(DoorRemains); h.Add(DoorForced); h.Add(forcedAt); h.Add(propAt);
            h.Add(repelled.Count);
            foreach (var (team,order,watch) in repelled) { h.Add(team); h.Add(order); h.Add(watch); }
            h.Add(Raid!=null);
            if (Raid is not { } r) return;
            h.Add(r.Alliance); h.Add(r.Above); h.Add(r.Since); h.Add(r.Floor); h.Add(r.Go); h.Add(r.Burst); h.Add(r.Hold); h.Add(r.Ready); h.Add(r.Second); h.Add(r.Began); h.Add(r.First); h.Add(r.Thrown); h.Add(r.Beaten); h.Add(r.Inside); h.Add(r.Foes);
            r.Unseen.Hash(ref h); r.Swept.Hash(ref h); r.Met.Hash(ref h);
            h.Add(r.Least); h.Add(r.Decided);
            h.Add(r.Gunner?.Key ?? -1); h.Add(r.Leader?.Key ?? -1); h.Add(r.Point?.Key ?? -1); h.Add(r.Spot); h.Add(r.Covered); h.Add(r.Held);
            h.Add(r.Men.Count);
            foreach (var p in r.Men) h.Add(p.Key);
            h.Add(r.Squads.Count);
            foreach (var team in r.Squads) h.Add(team);
        }
    }

    internal sealed partial class Section
    {
        // The attack on a house has failed. Everybody comes away from its door.
        internal void FallBack(Structure house,Battlefield map,int tick)
        {
            foreach (var p in People) if (p.Mobile && p.Building==house) p.GiveGround(map,tick);
        }

        // It is theirs after all. Whoever still has the order goes back.
        internal void Rally(Structure house,Battlefield map)
        {
            if (Garrison==house && Work==null) foreach (var p in People) if (p.HasTeamOrder && p.Descent==null) p.Hold(map,house,LastOrder);
        }

        internal void Return(Structure house,Battlefield map,int tick)
        {
            Garrison=house;
            Accepted.Building=house.Id;
            Destination=house.Door;
            Respond("Entering "+house.Name);
            NextReport=tick;
            Rally(house,map);
        }

        internal const int Regroup=8*Production.TicksPerSecond;
        internal bool LoseEntry(Structure house,int tick,string why=null)
        {
            if (Garrison!=house || Work!=null) return false;
            Garrison=null;
            Accepted.Building=null;
            Destination=Position;
            EntryLostUntil=tick+Regroup;
            Respond((why ?? "Lost entry to ")+house.Name,OrderReply.Refused);
            NextReport=tick;
            return true;
        }
    }

    internal sealed partial class Person
    {
        internal static bool OnStep(float distanceSquared) => distanceSquared<=DoorReachSquared;

        bool BesideDoor(Battlefield map) => Building.AtStack(map,Position);

        // The last open stretch to a held house is taken at a run once anyone has been seen or has fired.
        bool Charging(float left) => left<ChargeReach && Post<0 && Building!=null && Building.Opposed(this);
        const float ChargeReach=35;

        // An order to a house leads to its door. On the last stretch to one that is held, make for a place beside it,
        // and for another one if somebody has taken that meanwhile. Once nobody holds it any more he goes to the door after all.
        void FormUp(Battlefield map)
        {
            if (Post>=0 || Duty!=Duty.Moving) return;
            bool held=Building.Opposed(this);
            if (!held && (!SeekingEntry || Goal==Building.Door || !Building.BesideDoor(Goal)) ||
                held && (Goal==Building.Door ? Building.BesideDoor(Position) || Building.Contested && Building.Raid.Men.Contains(this) :
                    !Building.BesideDoor(Goal) || Structure.HasRoom(this,Goal,map)) ||
                (held ? Building.FormUp(this,map) : Building.Door) is not Vector2 place) return;
            Goal=place;
            Route(map,place,Duty.Moving);
        }

        // Watch the opening he can be seen from, never from in front of the door.
        void AwaitEntry(Battlefield map,int tick)
        {
            if (Target==null) face=(Building.Nearest(Position)-Position).normalized;
            if (Building.Raid.Open(tick) || !Building.InLine(Position) || Building.FormUp(this,map) is not Vector2 place) return;
            Goal=place;
            Route(map,place,Duty.Moving);
        }

        // The house is empty. Don't stand about until the next look at the door.
        internal void Enter() => retry=0;

        // Where he fights in the house, as the number of a stop, and the stop he keeps his eyes on. Neither while he keeps
        // to his window.
        int stand=-1, watched=-1;
        internal bool Fighting => stand>=0 && Inside;
        internal bool OnWayOut => exiting;
        // In a house that others still hold.
        internal bool Raiding => Inside && Building.Contested && Building.Raid.For(Team);
        internal int Standing => stand;
        internal int Watching => watched;
        // Those who have left their windows to the fight, and the attackers beside the open door.
        internal bool Storming => Inside ? stand>=0 : Building is { Contested:true } house &&
            house.Raid.For(Team) && !house.DoorRemains && house.BesideDoor(Position);
        // Through the rooms of a house, and in or out of its door, two people can only be each other's business.
        internal bool Meets(Person other) => Building!=null && Building==other.Building && (Inside || other.Inside) &&
            Storming && other.Storming;
        // At his window or his place in the fight. Everybody else gets round him.
        internal bool Planted => AtPost || Fighting && !Underway;
        internal bool Advancing => Fighting && Underway && !exiting && !Engaging && !Pinned && behind>0;
        // Without a round for whoever he sees there is nothing to stand still for.
        bool Engaging => Target!=null && HasRound;
        internal bool CanShift(int tick) => !exiting && !leaving && !Pinned && !Engaging && tick>=GrenadeCoverUntil &&
            tick>=ThrowUntil && (Fighting ? !Underway : AtPost);

        // On to the step behind the others.
        internal void CloseUp(Battlefield map)
        {
            var to=Building.Corner(map,Position) ?? Building.Door;
            if (AtDoor(map) || Walking && (Goal-to).sqrMagnitude<.1f) return;
            Goal=to;
            Route(map,to,Duty.Moving);
        }

        internal void StandFast(Battlefield map)
        {
            if (!Walking) return;
            Goal=Position;
            Route(map,Goal,Duty.Moving);
        }

        // His turn at the opening. The way to his place has to be free before he steps in.
        internal bool GoIn(Battlefield map,int tick)
        {
            if (!AtDoor(map) || tick<Building.DoorFreeAt) return false;
            var (stop,look)=Building.Stand(this,tick);
            if (stop<0 || !MayEnter(map,tick,stop)) return false;
            StepIn(map,tick,stop);
            (stand,watched)=(stop,look);
            return true;
        }

        // One of them is in the house, and they have seen each other. The window has to wait.
        internal void TurnIn()
        {
            if (Fighting || !Inside) return;
            stand=Mathf.Max(0,OnStop ? behind : course[step]);
            relief=-1;
            if (exiting) return;
            Span<int> route=stackalloc int[Building.LongestCourse];
            SetOut(route[..Toward(route,stand)]);
        }

        // Off to a better place, or only to look somewhere else. Below zero is his own window. True if he sets out.
        internal bool TakeStand(int stop,int look)
        {
            watched=look;
            if (stop==stand) return false;
            Span<int> route=stackalloc int[Building.LongestCourse];
            route=route[..Toward(route,stop<0 ? Building.Mark(Post) : stop)];
            if (!WayClear(route)) return false;
            relief=-1;
            stand=stop;
            SetOut(route);
            Duty=Duty.Moving;
            return true;
        }

        // It is over. Back to his window, to one of his own if the house has changed hands, or out of the door.
        void StandDown(Battlefield map,int tick)
        {
            if (Post<0 && !leaving) Post=Building.Reserve(this,map);
            if (Post<0) { if (!leaving) Exit(); return; }
            stand=watched=-1;
            Span<int> route=stackalloc int[Building.LongestCourse];
            SetOut(route[..Toward(route,Building.Mark(Post))]);
            Duty=Duty.Moving;
        }

        // On the way out somebody further in keeps their heads down until the others are through.
        bool CoversExit()
        {
            int way=Building.LeavesByRoof(this) ? Building.WayUp : 0;
            for (int i=0;i<Building.Places;i++)
                if (Building.Occupant(i) is { Inside:true, Mobile:true, exiting:true } mate && !mate.Team.Hostile(Team) && mate.At>=0 &&
                    Building.Far(way,mate.At)<Building.Far(way,Mathf.Max(0,At))) return true;
            return false;
        }

        // With somebody in his sights he stands and shoots, only never in the doorway. Otherwise he goes where he is
        // wanted and watches from there.
        void Fight(Battlefield map,int tick)
        {
            if (leaving) Exit(displaced);
            bool aiming=Engaging && tick<LookUntil;
            if (Building.Raid is { Hold:true } raid && raid.Point==this && Building.UnderParapet(this,1.9f)) { gait=0; Velocity=Vector2.zero; return; }
            bool through=behind>=0 && (Position-Building.Doorway).sqrMagnitude>.5f && !Structure.OnStairs(this);
            if (Underway && !(aiming && !exiting && Structure.OnStairs(this)) && !(through && (Pinned || tick<GrenadeCoverUntil || tick<ThrowUntil || aiming && (!exiting || CoversExit()))))
            {
                Walk(tick,out _);
                if (Underway) return;
                if (exiting && !OnDeck && !BySill) { FinishExit(map,tick,displaced); return; }
            }
            if (!Underway && BySill) { ClimbOut(map,tick); return; }
            // At the parapet. Once it is over the stairs are free again: whoever was driven out stays, since the house is
            // theirs after all, and whoever has been sent elsewhere goes down. If the rope has lost its place he looks for another.
            if (exiting && !Underway && (!Building.Contested || Building.RopeAt(At)==null))
            {
                if (displaced && !Building.Contested) { Return(); return; }
                exiting=false;
                Exit(displaced);
                if (exiting) return;
            }
            Velocity=Vector2.zero;
            gait=0;
            Duty=Duty.Holding;
            if (aiming) TurnOnFoot(LookFacing);
            else TurnOnFoot(Danger(default));
        }

        // The rifle points where one of them has just fired from or could come from, as soon as the next step brings that
        // into view. On the way that is the nearest place nobody has searched yet. His feet take care of themselves.
        Vector2 Danger(Vector2 ahead)
        {
            if (!Fighting) return ahead;
            int at=Building.Rifle(Team);
            if (at<0 || !Covers(at)) at=ahead==default ? watched : Building.Suspect(this,course[step]);
            if (at<0 && watched>=0 && Covers(watched)) at=watched;
            return at<0 ? ahead : Building.StopAt(at).Ground()-Position;

            bool Covers(int stop) => behind>=0 && Building.Overlooks(behind,stop) ||
                Underway && course[step]>=0 && Building.Overlooks(course[step],stop);
        }
    }

    internal static partial class Laws
    {
        // The chance that so many men take a house from so many. On the way to the door the fire at the windows decides, and
        // everybody bears on everybody: Lanchester's square law, fitted to 4,412 staged storms. One in five is called off
        // whoever comes. Down the stairs from the roof they come one behind the other and only their number counts, while
        // everybody below can fire.
        internal static float Storm(float ours,float theirs,bool roof,bool grenades)
        {
            if (ours<=0) return 0;
            float weight=roof ? ours : ours*ours*(grenades ? 1 : .76f), edge=roof ? grenades ? .77f : 1.8f : 5.9f;
            return (roof ? 1 : .82f)*weight/(weight+edge*theirs*theirs);
        }
        // What fires at the windows, in men who cover. Whoever runs counts three tenths.
        internal static float StormFire(int runners,float covering) => .3f*runners+covering;
        // What a vehicle fires, in such men: every machine gun at its rate against a rifle's, the short bursts of an autocannon,
        // and a tank gun by its rounds a minute.
        internal static float StormFire(VehicleSpec hull)
        {
            float fire=hull.Gun switch
            {
                null => 0,
                { Machine: FireClass.Medium or FireClass.Heavy } gun => Share(gun),
                { ReloadTicks: 0 } => 5.1f,
                { } gun => 1.26f*60*gun.Sustained(0)
            };
            foreach (var mount in hull.Secondary) if (mount.Weapon==Weapon.MountedGun && mount.Seat>=0) fire+=Share(mount.Gun);
            return fire;

            static float Share(VehicleGun gun) => (float)Rate(gun.Machine)/Rate(FireClass.Rifle);
            static int Rate(FireClass kind) => FireClock.For(kind,FireMode.Suppress,true).Rate;
        }
        // Measured with three to six men. A pair turns back when the first of them falls.
        internal const int StormSquad=3;
    }

    // What a side can tell about storming a house before it sends anybody, from its own reports and nothing else.
    internal readonly struct StormForecast
    {
        internal enum Bar : byte { None, NoStairs, OnRoof, TooFew }
        // What would help most when the odds at the door are poor.
        internal enum Means : byte { None, Cover, Vehicles }
        internal readonly Bar Stop;
        // How many of the enemy have been seen in there, and how many that makes when nobody comes without his squad.
        internal readonly int Seen, Likely;
        // How many more outside are known to have the roof in their sights, or how many vehicles the door.
        internal readonly int Watching;
        internal readonly bool Roof, Grenades;
        internal readonly float Chance;
        internal readonly Means First;
        internal bool Known => Seen+Watching>0;

        internal StormForecast(Bar stop,int seen,int likely,int watching,bool roof,bool grenades,float chance,Means first) =>
            (Stop,Seen,Likely,Watching,Roof,Grenades,Chance,First)=(stop,seen,likely,watching,roof,grenades,chance,first);

        internal string Text => Stop switch
        {
            Bar.NoStairs => "No way in from the roof",
            Bar.OnRoof => "Enemy on the roof. Clear it by fire first",
            _ when !Known => "Nobody seen inside yet",
            Bar.TooFew => Enemy+". Too few men to storm",
            _ => $"{Enemy}. {(Chance>2/3f ? "Good" : Chance>1/3f ? "Even" : "Poor")} odds, {Tenths}{(Grenades ? "" : ", no grenades")}{Tip}"
        };
        string Tip => First switch
        {
            Means.Cover => ". Add covering fire",
            Means.Vehicles => Watching>1 ? ". Destroy the vehicles first" : ". Destroy the vehicle first",
            _ => ""
        };
        string Enemy => (Seen==0 ? "Nobody seen inside yet" : Likely>Seen ? $"{Seen} seen. Expect more" : $"{Seen} seen inside")+
            (Watching==0 ? "" : Roof ? $". {Watching} can fire on the roof" : Watching==1 ? ". 1 vehicle covers the door" : $". {Watching} vehicles cover the door");
        // Another 2,697 storms of 40 other houses came out within six points of the law.
        string Tenths => Mathf.Min(9,Mathf.RoundToInt(10*Chance)) is var n && n>0 ? $"{n}\u00a0in\u00a010" : "under 1\u00a0in\u00a010";
    }

    public sealed partial class Skirmish
    {
        // The house a unit's own men, or those it is setting down, are in right now. Their commander sees into it before they report.
        internal Structure Indoors(Group g)
        {
            var own=Team(g);
            if (own.Stats.Human) return In(own);
            foreach (var squad in Teams(g.Side))
                if (squad.Riding==own && In(squad) is { } house) return house;
            return null;

            static Structure In(Section team)
            {
                foreach (var p in team.People) if (p.Mobile && p.Inside) return p.Building;
                return null;
            }
        }

        // The viewer's own men over a house and in it: on its roof or on their way down to it by air, and below that roof.
        internal (int above,int below) Crowd(Structure house)
        {
            int above=0,below=0;
            foreach (var squad in Teams(Viewer))
                foreach (var p in squad.People)
                    if (p.Health is Condition.Dead or Condition.Unable) continue;
                    else if (p.Inside)
                    {
                        if (p.Building!=house) continue;
                        if (p.OnDeck) ++above; else ++below;
                    }
                    else if (p.Carrier is { } craft && (squad.DropRoof==house || BoundFor(craft))) ++above;
            return (above,below);

            // From the order on: it is sent to where its ropes hang over this roof, whichever way it will face there.
            bool BoundFor(Section craft) =>
                craft.Accepted is { Purpose:MovePurpose.Unload, Building:int id } ? id==house.Id :
                craft.Stats.Helicopter && house.RoofAccess && (craft.Drop?.Point ?? craft.Departure?.Point) is Vector2 stop &&
                (stop-house.RopeDrop.middle).magnitude<craft.Vehicle.Plates.Rope.Forward+.1f;
        }

        readonly List<Sighting> stormThreats=new();

        // Before the order, for the squads that would go in by the door or by rope onto the roof, and for those who cover them.
        internal StormForecast ForecastStorm(List<Group> squads,Structure house,bool roof,List<AssaultPlan.Support> covers=null)
        {
            int men=0, grenades=0, seen=0, likely=0, watching=0;
            float covering=0, outside=0;
            bool deck=false;
            foreach (var squad in squads) men+=Fit(squad,ref grenades);
            if (covers!=null)
                foreach (var cover in covers)
                    covering+=cover.Unit.Vehicle is { } hull ? Laws.StormFire(hull) : Fit(cover.Unit,ref grenades);
            if (squads.Count>0)
            {
                var desk=Desk(squads[0].Side);
                System.Span<int> kinds=stackalloc int[Profile.Roster.Length];
                kinds.Clear();
                foreach (var c in desk.Contacts.Values)
                {
                    if (!c.Stats.Human || desk.Surrendered(c.Key) || !house.Contains(c.Position,.5f)) continue;
                    ++seen;
                    // A squad goes into a house together. Whoever has seen one of them hasn't seen the others.
                    if (kinds[(int)c.Stats.Family]++%c.Stats.Members==0) likely+=c.Stats.Members;
                    deck|=house.IsRoof(c.Post);
                }
                // Who else has the place where they go in in his sights.
                SurveyForSuppression(squads[0].Side);
                var entry=roof ? house.RopeDrop.middle : house.Door;
                float chest=TorsoHeight(true,Stance.Stand)+(roof ? house.DeckHeight(Map)-Map.SightBase(entry,null,suppressionSurvey) : 0);
                ReportedFire(squads[0],entry,chest,false,suppressionSurvey,stormThreats,pictured:false);
                foreach (var c in stormThreats)
                {
                    // On the roof everybody who can fire at it fights them. Beside the door they stand so briefly that rifles
                    // outside hardly change who takes the house.
                    if (!roof && c.Stats.Human || house.Contains(c.Position,.5f)) continue;
                    ++watching;
                    outside+=c.Vehicle is { } hull ? Laws.StormFire(hull) : 1;
                }
            }
            // A storm throws up to three.
            bool bombs=grenades>=3;
            var stop=roof && (!house.RoofAccess || house.WayUp<0) ? StormForecast.Bar.NoStairs :
                roof && deck ? StormForecast.Bar.OnRoof : men<Laws.StormSquad ? StormForecast.Bar.TooFew : StormForecast.Bar.None;
            float Odds(float cover,float theirs) => Laws.Storm(roof ? men : Laws.StormFire(men,cover),theirs,roof,bombs);
            float chance=Odds(covering,likely+outside);
            // One more squad to cover, or nobody but those in the house.
            var first=roof || chance>=1/3f ? StormForecast.Means.None :
                Odds(covering,likely)>Odds(covering+Profile.Roster[(int)Role.Line].Members,likely+outside) ? StormForecast.Means.Vehicles : StormForecast.Means.Cover;
            return new StormForecast(stop,seen,likely,watching,roof,bombs,chance,first);

            static int Fit(Group squad,ref int grenades)
            {
                int fit=0;
                foreach (ref readonly var p in squad.Reports)
                    if (p.Condition is not (Condition.Dead or Condition.Unable) && !p.Recovered) { ++fit; grenades+=p.Grenades; }
                return fit;
            }
        }

        // The flat roof an aircraft would put people down on from here. Hanging its ropes over one it stands beside the
        // middle of it, often over the street or the neighbour, so that roof counts first, whichever way it faces so far.
        // Then the house below it, or else below its ropes.
        internal Structure RoofUnder(Vector2 at,Vector2 facing,VehicleSpec craft)
        {
            float forward=craft.Plates.Rope.Forward;
            for (int i=0;i<8;i++)
                if (Map.StructureAt(at+Person.Rotate(Vector2.right,45*i)*forward,0) is { RoofAccess:true } near)
                {
                    var (middle,nose)=near.RopeDrop;
                    var off=middle-at;
                    if (Mathf.Abs(off.sqrMagnitude-forward*forward)<forward && Mathf.Abs(Vector2.Dot(off,nose))>.9f*forward) return near;
                }
            return (Map.StructureAt(at,0) ?? Map.StructureAt(at+facing*forward,0)) is { RoofAccess:true } roof ? roof : null;
        }

        readonly List<Group> aboard=new();

        // What a drop from here would meet: the squads aboard and the roof they would come down on. Null over open ground.
        internal StormForecast? ForecastLanding(Group aircraft)
        {
            if (!aircraft.Stats.Helicopter || !aircraft.HasReports || aircraft.Reports[0].FlightHeight<=0 ||
                RoofUnder(aircraft.Reports[0].Position,aircraft.Reports[0].Facing,aircraft.Vehicle) is not { } house) return null;
            aboard.Clear();
            foreach (var g in Desk(aircraft.Side).Units) if (g.Riding==aircraft && g.Stats.Human) aboard.Add(g);
            return aboard.Count==0 ? null : ForecastStorm(aboard,house,roof:true);
        }

        internal void Storm(Structure b)
        {
            b.Review(Map,Ticks);
            if (!b.Contested) return;
            var raid=b.Raid;
            // One man forces the door while others already throw through the windows beside it.
            bool open=raid.Above && raid.Men.TrueForAll(p=>p.Inside) ? !b.DoorRemains : b.ForceDoor(Ticks);
            if (!raid.Broken)
            {
                if (raid.Go==0) { if (raid.Ready>0 || !b.Gathering(Ticks)) Prepare(b,raid,open); }
                else if (raid.Hold) Lift(b,raid);
                else if (Ticks<raid.Second) Toss(b,raid);
                else if (Ticks<raid.Go)
                {
                    if (raid.Gunner is { Mobile:true } gun && Ticks%Person.BurstInterval==0) FireInto(b,gun);
                }
                else if (Ticks>raid.Burst && b.Stopped(Ticks)) Toss(b,raid);
            }
            b.SendIn(Map,Ticks,open && raid.Open(Ticks+RunUp));
            b.Direct(Map,Ticks);
            if (raid.Above) Descend(b);
            if (b.Alerted(Ticks,Structure.DropTicks)) DropGrenade(b);
        }

        // Whoever has to leave by the way he came goes over the parapet and down a rope, one after the other.
        void Descend(Structure b)
        {
            foreach (var p in b.Raid.Men)
                if (p.Building==b && p.OnDeck && p.OnWayOut && p.Planted && b.RopeAt(p.At) is var (foot,goal) && RopeDown(p,p.Position,foot,goal)) return;
        }

        // Whoever goes first sets out while the fuse is burning. It takes him this long to get into view from inside.
        internal const int RunUp=12;

        // Nobody goes into a room that has not had a grenade. If there is none to be had, one of them fires through the
        // opening for a second.
        void Prepare(Structure b,Raid raid,bool open)
        {
            const int patience=3*Production.TicksPerSecond, volley=Production.TicksPerSecond, together=Production.TicksPerSecond/2;
            if (raid.Ready==0) raid.Ready=Ticks;
            raid.Gunner=null;
            // Down the stairs it is easily thrown. They go when it has gone off.
            if (raid.Above)
            {
                if (Toss(b,raid)) raid.Go=raid.Burst;
                else if (Ticks-raid.Ready>=patience || !b.MoreGrenades) raid.Go=Ticks;
                return;
            }
            if (raid.Floor>0)
            {
                if (b.Stopped(Ticks) && Ticks-raid.Ready<patience && b.MoreGrenades) { if (Ticks>raid.Burst) Toss(b,raid); return; }
                raid.Go=Ticks;
                raid.Hold=b.MoreGrenades;
                return;
            }
            if (Toss(b,raid))
            {
                // Another one follows at once, unless they had better keep it for the stairs.
                if (!b.TwoStorey || b.Noticed) raid.Second=Ticks+together;
                return;
            }
            if (!open || Ticks-raid.Ready<patience && b.MoreGrenades) return;
            foreach (var p in raid.Men)
            {
                if (p.Inside || !p.Mobile || p.Launcher || p.Ammo==0 || p.Team.HoldFire || !p.WaitingAtDoor(Map) || !Opening(b,p,out _,out _)) continue;
                raid.Gunner=p;
                p.StandFast(Map);
                raid.Go=raid.Burst=Ticks+volley;
                raid.Swept=FloorSet.All;
                return;
            }
            raid.Go=Ticks;
        }

        // From the last steps where the parapet still hides him he gets it over there, behind whatever they are kneeling behind.
        // From the hall below hardly any throw does. He goes on when it has gone off.
        void Lift(Structure b,Raid raid)
        {
            const int tries=30;
            if (raid.Burst>Ticks) return;
            if (raid.Burst>0) { raid.Hold=false; return; }
            if (raid.Point is not { Mobile:true, Inside:true } first) { if (raid.Point!=null || Ticks>raid.Go+40) raid.Again(Ticks); return; }
            if (!b.UnderParapet(first,1.5f)) return;
            if (raid.Ready>0) { raid.Ready=0; raid.Second=Ticks+tries; }
            if (!b.MoreGrenades || !CanLob(first) || Ticks>=raid.Second) { raid.Hold=false; return; }
            (Person by,Vector2 at,Grenade round,FloorSet floor,int worth) best=default;
            best.worth=raid.Second-Ticks>tries/4 ? Structure.Hides : 0;
            Lob(first,b,ref best);
            if (best.by==null) return;
            raid.Swept|=best.floor;
            LaunchGrenade(first,best.at,best.round,b);
            raid.Burst=best.round.Explosion;
            ++raid.Thrown;
        }

        // The best throw anybody at the door or below the stairs has. A second one is for a room the first does not reach.
        bool Toss(Structure b,Raid raid)
        {
            if (!b.MoreGrenades) return false;
            (Person by,Vector2 at,Grenade round,FloorSet floor,int worth) best=default;
            bool answer=raid.Floor>0 || raid.Go!=0 && Ticks>=raid.Go;
            best.worth=answer || raid.Go==0 ? 0 : 6;
            foreach (var p in raid.Men)
                if (p.Mobile && CanLob(p) && (answer ? p.Inside && p.CanShift(Ticks) : !p.Inside && !p.Walking)) Lob(p,b,ref best);
            if (best.by==null) return false;
            raid.Swept|=best.floor;
            LaunchGrenade(best.by,best.at,best.round,b);
            raid.Burst=best.round.Explosion;
            if (!answer) raid.Go=raid.Burst;
            ++raid.Thrown;
            return true;
        }

        // No good throw from here: look again after that many ticks.
        internal const int RetryLob=10;

        bool CanLob(Person p) => p.Grenades>0 && !p.Climbing && !p.Pinned && !p.Team.HoldFire && Ticks>=p.ThrowUntil && Ticks>=p.DiveUntil;

        // Through the door or a window next to it, from whoever has the best angle. Nobody outside knows who stands where,
        // so the squad works through the rooms.
        void Lob(Person p,Structure b,ref (Person by,Vector2 at,Grenade round,FloorSet floor,int worth) best)
        {
            if (p.Inside)
            {
                for (int i=0;i<12;i++) Try(p,b,b.Above(p.Roll(),p.Roll(),p.Roll()),2*p.Roll()-1,ref best);
                return;
            }
            var from=b.ToLocal(p.Position);
            for (int gap=-1;gap<b.Holders.Length;gap++)
            for (int i=0;i<4 && b.Opening(gap) is var (middle,width) && width>0;i++)
            {
                var gate=new Vector2(middle+(p.Roll()-.5f)*width,gap<0 ? b.Entry.y : b.ToLocal(b.Port(gap)).y);
                var way=(gate-from).normalized;
                if (way.y<.2f) continue;
                float side=(b.Half.x-.4f-gate.x*Mathf.Sign(way.x))/Mathf.Max(.01f,Mathf.Abs(way.x));
                float reach=Mathf.Min(5.5f,Mathf.Min(side,(2*b.Half.y-.5f)/way.y));
                if (reach<1.6f) continue;
                Try(p,b,b.ToWorld(gate+way*Mathf.Lerp(1.6f,reach,p.Roll())).World(0),-p.Roll(),ref best);
            }
        }

        void Try(Person p,Structure b,Vector3 spot,float loft,ref (Person by,Vector2 at,Grenade round,FloorSet floor,int worth) best)
        {
            var at=spot.Ground();
            var from=DirectPoint(p);
            var aim=at.World(Map.SightBase(at,b)+b.Floor+spot.y+Grenade.Radius);
            var room=b;
            var round=Fly(new Grenade(from,aim,p.Team.Side,Ticks,p.Key),from,Laws.Throw(from,aim,ThrowSpeed(p),loft),0,ref room);
            if (room!=b || Endangers(round,b,p.Team.Side)) return;
            var (floor,worth)=b.Reached(Map,round.Landing,best.worth);
            if (worth>best.worth) best=(p,at,round,floor,worth);
        }

        // From a window close by, a defender drops one on the men beside the door.
        void DropGrenade(Structure b)
        {
            const float reach=7;
            foreach (var p in b.Holders)
            {
                if (p is not { AtPost:true } || !CanLob(p) || !b.HasPort(p.Post) || Ticks<p.NextThrow ||
                    Ticks<p.Team.NextAreaEvent) continue;
                Person target=null;
                float nearest=reach*reach;
                foreach (var q in b.Raid.Men)
                {
                    if (q.Inside || !q.Mobile) continue;
                    float d=DistanceSquared(q.Position,p.Aperture);
                    if (d<nearest) { nearest=d; target=q; }
                }
                if (target==null) continue;
                var at=target.Position+new Vector2(p.Roll()-.5f,p.Roll()-.5f);
                var round=Throw(p,at.World(Map.CollisionFloor(at)+Grenade.Radius),null,out var room);
                if (room!=null || DistanceSquared(round.Landing.Ground(),at)>1 || Endangers(round,b,p.Team.Side))
                {
                    p.NextThrow=Ticks+RetryLob;
                    continue;
                }
                LaunchGrenade(p,at,round,null);
                return;
            }
        }

        // Would it reach one of that side, where he is or anywhere on his way that he can get to before it goes off?
        internal bool Endangers(in Grenade round,Structure b,int side)
        {
            const float reach=5;
            var burst=round.Landing;
            foreach (var team in Allies(side))
                foreach (var p in team.People)
                {
                    if (p.Health==Condition.Dead) continue;
                    if (p.Inside && p.Building==b)
                    {
                        if (DistanceSquared(p.Position,burst.Ground())<reach*reach && !ShotPath.Crosses(Map,b,burst,
                            p.Position.World(Map.SightBase(p.Position,b)+p.FloorHeight+FootBody))) return true;
                        continue;
                    }
                    if (Exposed(p.Position,p.FloorHeight) || p.Building==b && p.AtDoor(Map) && Exposed(Vector2.MoveTowards(p.Position,b.Doorway,.7f))) return true;
                    if (!p.Walking) continue;
                    float left=p.EscapePace(Ticks)*(round.Explosion-Ticks)*Step;
                    if (DistanceSquared(p.Position,burst.Ground())>(reach+left)*(reach+left)) continue;
                    var at=p.Position;
                    var (steps,next)=p.Way;
                    for (;next<steps.Count && left>0;next++)
                    {
                        float leg=(steps[next]-at).magnitude;
                        for (float gone=BodyGap;gone<Mathf.Min(leg,left);gone+=BodyGap)
                            if (Exposed(Vector2.MoveTowards(at,steps[next],gone))) return true;
                        at=Vector2.MoveTowards(at,steps[next],left);
                        if (Exposed(at)) return true;
                        left-=leg;
                    }
                }
            return false;

            bool Exposed(Vector2 at,float floor=0) => DistanceSquared(at,burst.Ground())<reach*reach &&
                BlastLine(burst,at.World(Map.Natural(at)+floor+FootBody),b);
        }

        // A line through the opening, past the edge of the floor above and past everybody on his own side.
        bool Opening(Structure b,Person by,out Vector3 muzzle,out Vector3 gate)
        {
            muzzle=DirectPoint(by);
            gate=default;
            for (int i=0;i<4;i++)
            {
                gate=b.ToWorld(b.Entry+new Vector2((by.Roll()-.5f)*b.DoorHalfWidth,0)).World(Map.Natural(b.Center)+b.Floor+.6f+.8f*by.Roll());
                if (!ShotPath.Crosses(Map,b,muzzle,gate) && !FriendlyInLane(by,muzzle,gate)) return true;
            }
            return false;
        }

        // A round through the opening at nobody in particular. It finds whoever is in its way.
        void FireInto(Structure b,Person by)
        {
            const float reach=12;
            if (!Opening(b,by,out var muzzle,out var gate) || !by.SpendRound()) return;
            var end=muzzle+(gate-muzzle).normalized*reach;
            by.ShotFacing=(end-muzzle).Ground().normalized;
            by.FireUntil=Ticks+Person.FireGestureTicks;
            var path=ShotPath.Remaining(Map,muzzle,end,false,0,0,this,by);
            bool hit=path.Contact!=null && !path.Hull;
            var shot=PublishShot(by,muzzle,end,path,by.MemberRole==Role.Guard ? Weapon.Machinegun : Weapon.Rifle,
                hit ? Strike.Person : path.Wall!=null ? Strike.Wall : path.Passed ? Strike.Pass : Strike.Ground,hit,path.Contact);
            Impact(shot,path.Contact,path.ImpactWall(shot.Strike,path.Contact),false,FireMode.Suppress,shots.Count-1,shooter:by);
        }
    }
}
