using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        internal const int SalvageSupplies=30, SalvageTicks=8*Production.TicksPerSecond;
        internal static bool CanSalvage(Role role) => role is Role.Engineer or Role.Mole;

        internal sealed class SalvageJob
        {
            internal Group Unit;
            internal Person Hand, Wreck;
            internal int Started, Order;
            internal bool Paid;
        }

        // The stripped chassis still blocks traffic and shots. Keep its receipt
        // until the hull expires so another seat cannot collect the same parts.
        internal readonly List<SalvageJob> Salvage=new();

        bool Salvaging(Group unit)
        {
            foreach (var job in Salvage) if (job.Unit==unit && !job.Paid) return true;
            return false;
        }

        bool SalvageReady(Group unit)
        {
            if (!Orderable(unit) || unit.Pending || unit.Busy || unit.Boarding!=null || unit.Staffing!=null) return false;
            var team=Team(unit);
            return !team.Isolated && !team.Wiped && !team.InboundOrder && !team.AwaitingOrder(unit) &&
                team.Work==null && team.Garrison==null && !team.Overwatch && Ticks>=team.TransferUntil;
        }

        static bool SalvageHand(Person p,int tick) =>
            p.Mobile && p.HasTeamOrder && !p.TravelPending && p.Velocity.sqrMagnitude<.01f &&
            !p.Inside && p.Building==null && !p.TrenchDuty && !p.InCare && !p.Ducked &&
            !p.Pinned && !p.UnderFire(tick) && tick>=p.DiveUntil && tick>=p.FireUntil && tick>=p.ThrowUntil;

        // Measure from the near face. A long truck can be reached from either end.
        static Vector2 WreckEdge(Person hull,Vector2 at)
        {
            var size=Routes.WreckSize(hull.Team.Role);
            var along=hull.Facing;
            var across=Vector2.Perpendicular(along);
            var delta=at-hull.Position;
            return hull.Position+along*Mathf.Clamp(Vector2.Dot(delta,along),-size.x,size.x)+
                across*Mathf.Clamp(Vector2.Dot(delta,across),-size.y,size.y);
        }

        bool CanReachWreck(Person hand,Person hull)
        {
            float reach=hand.Team.Role==Role.Mole ? ExcavatorReach : 2;
            var edge=WreckEdge(hull,hand.Position);
            return DistanceSquared(hand.Position,edge)<=reach*reach &&
                new Look(hand,Ticks,true).Sees(Map,hull,retainWitness:false) &&
                Map.Routes.OpenSegment(hand.Position,edge,Travel.Foot);
        }

        bool SalvageHull(Person hull) => hull.Health==Condition.Dead && hull.DamageTick>=0 &&
            !hull.Team.Isolated && hull.HullPresent(Ticks);

        internal string SalvageOrder(Group unit,Vector2 at,bool apply)
        {
            if (unit==null || !CanSalvage(unit.Role)) return "Select engineers or an excavator";
            if (!SalvageReady(unit)) return "Finish the current order first";
            if (!Map.Size.Inside(at)) return "Choose a point on the field";
            foreach (var job in Salvage)
                if (!job.Paid && job.Unit==unit) return "Already salvaging";

            var workers=Team(unit).People;
            Person wreck=null, hand=null;
            float best=float.PositiveInfinity;
            foreach (var hull in vehicles)
            {
                if (!SalvageHull(hull)) continue;
                float distance=DistanceSquared(at,hull.Position);
                if (distance>=best || DistanceSquared(at,WreckEdge(hull,at))>1.5f*1.5f) continue;
                float near=float.PositiveInfinity;
                foreach (var p in workers)
                {
                    if (p.Duty!=Duty.Waiting || !SalvageHand(p,Ticks) || !CanReachWreck(p,hull)) continue;
                    float d=DistanceSquared(p.Position,hull.Position);
                    if (d>=near) continue;
                    (hand,wreck,near,best)=(p,hull,d,distance);
                }
            }
            if (wreck==null) return "Stop beside a visible vehicle wreck";
            // Never identify another crew or its progress through an order preview.
            foreach (var job in Salvage)
                if (job.Wreck==wreck) return "No salvage available here";
            if (Ticks-wreck.DamageTick+SalvageTicks>=Person.WreckTicks) return "Too late to salvage this wreck";
            if (apply)
            {
                hand.Duty=Duty.Working;
                Salvage.Add(new SalvageJob { Unit=unit, Hand=hand, Wreck=wreck, Started=Ticks, Order=unit.Issued });
            }
            return null;
        }

        internal void StepSalvage()
        {
            for (int i=Salvage.Count-1;i>=0;i--)
            {
                var job=Salvage[i];
                bool present=SalvageHull(job.Wreck);
                if (job.Paid)
                {
                    if (!present) Salvage.RemoveAt(i);
                    continue;
                }
                var hand=job.Hand;
                var unit=job.Unit;
                if (present && job.Order==unit.Issued && SalvageReady(unit) && hand.Duty==Duty.Working &&
                    SalvageHand(hand,Ticks) && CanReachWreck(hand,job.Wreck))
                {
                    if (unit.Stats.Human) hand.TurnOnFoot(job.Wreck.Position-hand.Position);
                    if (Ticks-job.Started<SalvageTicks) continue;
                    job.Paid=true;
                    Of(unit.Side).Supplies+=SalvageSupplies;
                    Desk(unit.Side).LogAt(Ticks,$"{unit.Call} / Salvaged +{SalvageSupplies} supplies",position:job.Wreck.Position);
                }
                else
                {
                    Salvage.RemoveAt(i);
                    if (unit.Issued==job.Order)
                        Desk(unit.Side).LogAt(Ticks,$"{unit.Call} / Salvage interrupted",position:unit.Position);
                }
                if (hand.Duty==Duty.Working && hand.Team.Work==null) hand.Duty=Duty.Waiting;
            }
        }

        internal void HashSalvage(ref LanHash h)
        {
            h.Add(Salvage.Count);
            foreach (var job in Salvage)
            {
                h.Add(job.Unit.Side); h.Add(job.Unit.Id); h.Add(job.Hand.Key); h.Add(job.Wreck.Key);
                h.Add(job.Started); h.Add(job.Order); h.Add(job.Paid);
            }
        }
    }
}
