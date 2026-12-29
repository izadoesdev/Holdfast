using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Force
    {
        internal readonly List<Skirmish.PhoneLine> Phones=new();
    }

    public sealed partial class Skirmish
    {
        internal const int PhonePrice=30, PhoneReach=150, PhoneAccess=5;
        static readonly string beyondPhoneReach=$"Telephone line exceeds {PhoneReach} m";

        // A converted building keeps its address, including through an MG nest upgrade.
        internal readonly struct PhoneEnd
        {
            readonly Site yard;
            readonly Structure house;
            internal PhoneEnd(Site site) { yard=site; house=null; }
            internal PhoneEnd(Structure building) { house=building; yard=null; }
            internal Vector2 At => house?.Center ?? yard.Position;
            internal string Name => house?.Service is { Plan: { Ring:true } } post ? post.Name : house?.Name ?? yard.Name;
            internal float Radius => house?.Radius ?? yard.Plan.Radius;
            internal int Key(Force owner) => house!=null ? ~house.Id : owner.Sites.IndexOf(yard);

            internal bool Live(int side)
            {
                if (house?.Damaged==true) return false;
                var site=house?.Service ?? yard;
                if (site!=null)
                    return site.Side==side && !site.Lost && (site.Type is Works.ForwardBase or Works.Relay or Works.Outpost ||
                        house?.Fortification>0);
                // Only a friendly garrison can make a non-service building a terminal.
                return house!=null && house.Side==side && house.Fortification>0 &&
                    (house.BuiltBy==0 || house.BuiltBy==side);
            }

            internal bool Near(Vector2 point,float margin=PhoneAccess) => house!=null ? house.Contains(point,margin) :
                InRect(point,yard.Position,yard.Yaw,yard.Plan.Width,yard.Plan.Depth,margin);
        }

        [LanState]
        internal sealed class PhoneLine
        {
            internal readonly PhoneEnd A,B;
            // Only the exposed cable between the two stakes takes blast damage.
            internal readonly Vector2 Start,End;
            internal Group Builder;
            internal int Order,Elapsed,Duration;
            internal bool Ready => Elapsed>=Duration;
            internal float Share => Ready ? 1 : (float)Elapsed/Duration;
            internal bool Links(PhoneEnd a,PhoneEnd b) =>
                A.At==a.At && B.At==b.At || A.At==b.At && B.At==a.At;

            internal PhoneLine(PhoneEnd a,PhoneEnd b)
            {
                (A,B)=(a,b);
                float inset=Vector2.Distance(a.At,b.At)*.4f;
                Start=Vector2.MoveTowards(a.At,b.At,Mathf.Min(a.Radius+.35f,inset));
                End=Vector2.MoveTowards(b.At,a.At,Mathf.Min(b.Radius+.35f,inset));
            }

            internal bool Live(int side) => A.Live(side) && B.Live(side);
        }

        internal readonly Switchboard Phones;
        internal void CutPhone(Vector3 impact,BlastCharge charge) => Phones.Step(impact,charge);
        internal sealed class Switchboard
        {
            [LanLocal("Owning battle")] readonly Skirmish game;
            internal Switchboard(Skirmish game) => this.game=game;

            (PhoneEnd? from,PhoneEnd? to) PhoneTerminals(Force owner,Vector2 origin,Vector2 target)
            {
                float bestFrom=float.PositiveInfinity, bestTo=float.PositiveInfinity;
                PhoneEnd? from=null,to=null;
                foreach (var site in owner.Sites)
                    if (site.Host==null) Consider(new PhoneEnd(site));
                foreach (var house in game.Map.Structures) Consider(new PhoneEnd(house));
                return (from,to);

                void Consider(PhoneEnd end)
                {
                    if (!end.Live(owner.Side)) return;
                    float a=DistanceSquared(end.At,origin), b=DistanceSquared(end.At,target);
                    if (a<bestFrom && end.Near(origin)) { bestFrom=a; from=end; }
                    if (b<bestTo && end.Near(target,2)) { bestTo=b; to=end; }
                }
            }

            // The nearest switchboard a line to that one can start from.
            internal PhoneEnd? Terminal(Group unit,Vector2 at)
            {
                var owner=game.Of(unit.Side);
                var from=game.Team(unit).Position;
                if (PhoneTerminals(owner,from,at).to is not PhoneEnd to) return null;
                PhoneEnd? best=null;
                foreach (var site in owner.Sites) if (site.Host==null) Consider(new PhoneEnd(site));
                foreach (var house in game.Map.Structures) Consider(new PhoneEnd(house));
                return best;

                void Consider(PhoneEnd end)
                {
                    if (end.At!=to.At && end.Live(owner.Side) && DistanceSquared(end.At,to.At)<=PhoneReach*PhoneReach &&
                        (best is not PhoneEnd prior || DistanceSquared(end.At,from)<DistanceSquared(prior.At,from))) best=end;
                }
            }

            internal bool Working(Group crew)
            {
                foreach (var line in game.Of(crew.Side).Phones)
                    if (line.Builder==crew) return true;
                return false;
            }

            internal (int seconds,int price)? Quote(Group crew,Vector2 at)
            {
                var owner=game.Of(crew.Side);
                var (start,end)=PhoneTerminals(owner,game.Team(crew).Position,at);
                if (end is not PhoneEnd b || (start ?? Terminal(crew,at)) is not PhoneEnd a) return null;
                foreach (var wire in owner.Phones)
                    if (wire.Links(a,b)) return (Mathf.CeilToInt((wire.Duration-wire.Elapsed)*Skirmish.Step),0);
                return (Mathf.CeilToInt(Duration(crew,new PhoneLine(a,b))*Skirmish.Step),PhonePrice);
            }

            static int Duration(Group crew,PhoneLine line) => Mathf.CeilToInt(Production.TicksPerSecond*
                (3+Laws.MarchTime(crew.Stats.Speed,Vector2.Distance(line.Start,line.End),crew.Tired)));

            internal string Order(Group unit,Vector2 at,bool apply)
            {
                const string unavailable="Select available infantry or engineers";
                if (unit?.Stats.PhoneCrew!=true || !game.FieldUnit(unit)) return unavailable;
                var crew=game.Team(unit);
                var owner=crew.Company;
                var (start,end)=PhoneTerminals(owner,crew.Position,at);
                if (!game.Map.Size.Inside(at)) return "Outside district";
                if (end is not PhoneEnd to)
                    return "Choose a friendly base, relay, outpost or held fortification";
                if (unit.Busy || unit.Pending || unit.Boarding!=null || !CanSupportWork(crew) || crew.Work!=null) return Occupied;
                if (start is not PhoneEnd from) return Terminal(unit,at)==null ? beyondPhoneReach : Distant;
                if (from.At==to.At) return "Choose another position";
                if (DistanceSquared(from.At,to.At)>PhoneReach*PhoneReach) return beyondPhoneReach;
                PhoneLine wire=null;
                foreach (var line in owner.Phones)
                    if (line.Links(from,to)) { wire=line; break; }
                if (wire?.Ready==true) return "Telephone already connected";
                if (wire?.Builder!=null || Working(unit)) return Workplace.Taken;
                if (wire==null && owner.Wants(PhonePrice) is string error) return error;
                if (apply)
                {
                    if (wire==null)
                    {
                        owner.Supplies-=PhonePrice;
                        owner.Phones.Add(wire=new PhoneLine(from,to));
                        wire.Duration=Duration(unit,wire);
                    }
                    wire.Builder=unit;
                    wire.Order=unit.Issued;
                }
                return null;
            }

            internal bool Wired(int side,Vector2 at)
            {
                // A shell or capture can disable a terminal before the next switchboard pass.
                foreach (var line in game.Of(side).Phones)
                    if (line.Ready && (line.A.Near(at) || line.B.Near(at)) && line.Live(side)) return true;
                return false;
            }

            void Lay(PhoneLine line)
            {
                if (line.Builder is not Group g) return;
                var crew=game.Team(g);
                if (crew.LastReceived<line.Order) return;
                if (crew.LastReceived!=line.Order || !game.Able(g) || crew.Wiped ||
                    !(line.A.Near(crew.Position) || line.B.Near(crew.Position)))
                {
                    line.Builder=null;
                    return;
                }
                if (game.HandsReady(crew)==0 || ++line.Elapsed<line.Duration) return;
                line.Builder=null;
                game.Desk(g.Side).LogAt(game.Ticks,DeskUpdate.Info,$"Telephone linked / {line.A.Name} to {line.B.Name}",position:line.B.At);
            }

            internal void Step(Vector3 impact=default,BlastCharge charge=null)
            {
                var at=impact.Ground();
                float reach=charge==null ? 0 : charge.Core*charge.Core;
                foreach (var owner in game.sides)
                for (int i=owner.Phones.Count-1;i>=0;i--)
                {
                    var line=owner.Phones[i];
                    if (charge!=null)
                    {
                        var point=Battlefield.NearestOnLine(at,line.Start,Vector2.Lerp(line.Start,line.End,line.Share));
                        if (DistanceSquared(point,at)>reach ||
                            (point.World(game.Map.CollisionFloor(point))-impact).sqrMagnitude>reach) continue;
                    }
                    else if (line.Live(owner.Side)) { Lay(line); continue; }
                    owner.Phones.RemoveAt(i);
                    // The switchboard knows which circuit went dead, never where the shell landed.
                    game.Desk(owner.Side).LogAt(game.Ticks,DeskUpdate.PhoneCut,$"Telephone cut / {line.A.Name} to {line.B.Name}",true,line.A.At);
                }
            }

            internal void State(ref LanHash h)
            {
                foreach (var owner in game.sides)
                {
                    h.Add(owner.Phones.Count);
                    foreach (var line in owner.Phones)
                    {
                        h.Add(line.A.Key(owner));
                        h.Add(line.B.Key(owner));
                        h.Exact(line.Start);
                        h.Exact(line.End);
                        h.Add(line.Builder?.Id ?? -1); h.Add(line.Order);
                        h.Add(line.Elapsed); h.Add(line.Duration);
                    }
                }
            }
        }
    }
}
