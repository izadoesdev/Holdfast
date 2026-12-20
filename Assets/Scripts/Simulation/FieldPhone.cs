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
            internal string Name => house?.Service is { Type:Works.Outpost } post ? post.Name : house?.Name ?? yard.Name;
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

        internal sealed class PhoneLine
        {
            internal readonly PhoneEnd A,B;
            // Only the exposed cable between the two stakes takes blast damage.
            internal readonly Vector2 Start,End;

            internal PhoneLine(PhoneEnd a,PhoneEnd b)
            {
                A=a;
                B=b;
                float inset=Vector2.Distance(a.At,b.At)*.4f;
                Start=Vector2.MoveTowards(a.At,b.At,Mathf.Min(a.Radius+.35f,inset));
                End=Vector2.MoveTowards(b.At,a.At,Mathf.Min(b.Radius+.35f,inset));
            }

            internal bool Live(int side) => A.Live(side) && B.Live(side);
        }

        internal static bool PhoneCrew(Group unit) => unit!=null && (unit.Stats.CanCapture || unit.Role==Role.Engineer);

        (PhoneEnd? from,PhoneEnd? to) PhoneTerminals(Force owner,Vector2 origin,Vector2 target)
        {
            float bestFrom=float.PositiveInfinity, bestTo=float.PositiveInfinity;
            PhoneEnd? from=null,to=null;
            foreach (var site in owner.Sites)
                if (site.Host==null) Consider(new PhoneEnd(site));
            foreach (var house in Map.Structures) Consider(new PhoneEnd(house));
            return (from,to);

            void Consider(PhoneEnd end)
            {
                if (!end.Live(owner.Side)) return;
                float a=DistanceSquared(end.At,origin), b=DistanceSquared(end.At,target);
                if (a<bestFrom && end.Near(origin)) { bestFrom=a; from=end; }
                if (b<bestTo && end.Near(target,2)) { bestTo=b; to=end; }
            }
        }

        internal string PhoneOrder(Group unit,Vector2 at,bool apply)
        {
            const string unavailable="Select available infantry or engineers";
            if (!PhoneCrew(unit) || !Orderable(unit) || unit.Busy || unit.Pending || unit.Boarding!=null) return unavailable;
            var crew=Team(unit);
            if (!CanSupportWork(crew) || crew.Work!=null) return unavailable;
            var owner=crew.Company;
            var (start,end)=PhoneTerminals(owner,crew.Position,at);
            if (start is not PhoneEnd from)
                return "Move beside a base, relay, outpost or held fortification";
            if (!Map.Size.Inside(at)) return "Outside district";
            if (end is not PhoneEnd to)
                return "Choose a friendly base, relay, outpost or held fortification";
            if (from.At==to.At) return "Choose another position";
            if (DistanceSquared(from.At,to.At)>PhoneReach*PhoneReach) return beyondPhoneReach;
            foreach (var line in owner.Phones)
                if (line.A.At==from.At && line.B.At==to.At || line.A.At==to.At && line.B.At==from.At)
                    return "Telephone already connected";
            if (OrderCheck.Cost(owner,PhonePrice).Error is string error) return error;
            if (apply)
            {
                owner.Supplies-=PhonePrice;
                owner.Phones.Add(new PhoneLine(from,to));
                Desk(unit.Side).LogAt(Ticks,$"Telephone linked / {from.Name} to {to.Name}",position:to.At);
            }
            return null;
        }

        internal bool Wired(int side,Vector2 at)
        {
            // A shell or capture can disable a terminal before the next switchboard pass.
            foreach (var line in Of(side).Phones)
                if ((line.A.Near(at) || line.B.Near(at)) && line.Live(side)) return true;
            return false;
        }

        internal void StepPhone() => CheckPhones(default,null);
        internal void CutPhone(Vector3 impact,BlastCharge charge) => CheckPhones(impact,charge);

        void CheckPhones(Vector3 impact,BlastCharge charge)
        {
            var at=impact.Ground();
            float reach=charge==null ? 0 : charge.Core*charge.Core;
            foreach (var owner in sides)
            for (int i=owner.Phones.Count-1;i>=0;i--)
            {
                var line=owner.Phones[i];
                if (charge!=null)
                {
                    var point=Battlefield.NearestOnLine(at,line.Start,line.End);
                    if (DistanceSquared(point,at)>reach ||
                        (point.World(Map.CollisionFloor(point))-impact).sqrMagnitude>reach) continue;
                }
                else if (line.Live(owner.Side)) continue;
                owner.Phones.RemoveAt(i);
                // The switchboard knows which circuit went dead, never where the shell landed.
                Desk(owner.Side).LogAt(Ticks,$"Telephone cut / {line.A.Name} to {line.B.Name}",true,line.A.At);
            }
        }

        internal void HashPhone(ref LanHash h)
        {
            foreach (var owner in sides)
            {
                h.Add(owner.Phones.Count);
                foreach (var line in owner.Phones)
                {
                    h.Add(line.A.Key(owner));
                    h.Add(line.B.Key(owner));
                    h.Exact(line.Start);
                    h.Exact(line.End);
                }
            }
        }
    }
}
