using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed class BridgeWork
    {
        internal BridgeSpan Span;
        internal bool Reverse;
        internal int Ticket, Built, Required, Stalled, ResumeAt;
        internal Vector2 Bank => Reverse ? Span.B : Span.A;
        internal Vector2 FarBank => Reverse ? Span.A : Span.B;
        internal float Progress => (float)Built/Required;
    }

    internal sealed partial class Section
    {
        internal BridgeWork BridgeWork;
        internal bool Bridging => BridgeWork?.Ticket==LastOrder;
    }

    public sealed partial class Skirmish
    {
        internal const int BridgeCost=100;
        internal static bool CanBridge(Role role) => role is Role.Mole or Role.Engineer;
        internal static int BridgeSeconds(Role role) => role==Role.Mole ? 18 : 24;

        // Order of issue breaks same-tick ties without favouring a particular army.
        readonly List<Section> bridgeCrews=new();

        internal BridgeWork TemporaryAt(BridgeSpan span,int side)
        {
            foreach (var team in bridgeCrews)
                if (team.Side==side && team.BridgeWork.Span==span) return team.BridgeWork;
            return null;
        }

        internal BridgeSpan BridgeSite(Vector2 at)
        {
            if (!Map.Size.Inside(at)) return null;
            BridgeSpan best=null;
            float nearest=7.5f*7.5f;
            var spans=Bridges;
            for (int i=0;i<spans.Count;i++)
            {
                var span=spans[i];
                float d=DistanceSquared(at,Battlefield.NearestOnLine(at,span.A,span.B));
                if (d>=nearest) continue;
                best=span;
                nearest=d;
            }
            return best;
        }

        static bool WithinBridgeReach(Section team,Vector2 at,Vector2 bank)
        {
            float reach=team.Stats.Human ? 4.5f : ExcavatorReach;
            return DistanceSquared(at,bank)<=reach*reach;
        }

        internal string BridgeOrder(Group unit,Vector2 at,bool apply)
        {
            if (!Orderable(unit) || !CanBridge(unit.Role))
                return "Select engineers or an excavator";
            var span=BridgeSite(at);
            if (span==null) return "Choose a marked gap or ruined bridge";
            if (span.Open) return "Crossing already open";
            var team=Team(unit);
            if (!CanSupportWork(team)) return "Crew unavailable";
            if (team.BridgeWork!=null) return "Already building a bridge";
            // Opposing crews can choose the same site without disclosing their plans.
            if (TemporaryAt(span,unit.Side)!=null) return "Bridge already ordered here";
            var cost=OrderCheck.Cost(team.Company,BridgeCost);
            if (!cost.Success) return cost.Error;

            bool reverse=Vector2.Dot(unit.Position-span.Center,span.Axis)>0;
            var bank=reverse ? span.B : span.A;
            var along=reverse ? -span.Axis : span.Axis;
            var pad=bank-along*(unit.Role==Role.Mole ? 4 : 2);
            if (!Map.Routes.NearestReachable(unit.Position,pad,unit.Stats.Travel,out var spot,2) ||
                Vector2.Dot(bank-spot,along)<0 || !WithinBridgeReach(team,spot,bank))
                return "No approach to this bank";
            if (!apply) return null;
            team.Company.Supplies-=BridgeCost;
            Transmit(team,Intent.Move,spot,"Build temporary bridge",arrival:along);
            team.BridgeWork=new BridgeWork
            {
                Span=span, Reverse=reverse, Ticket=unit.Issued,
                Required=BridgeSeconds(unit.Role)*Production.TicksPerSecond
            };
            bridgeCrews.Add(team);
            return null;
        }

        internal void PauseBridgeWork(Vector2 at,int resumeAt)
        {
            foreach (var team in bridgeCrews)
            {
                var job=team.BridgeWork;
                var end=Vector2.Lerp(job.Bank,job.FarBank,job.Progress);
                if (DistanceSquared(at,Battlefield.NearestOnLine(at,job.Bank,end))<6*6) job.ResumeAt=resumeAt;
            }
        }

        bool ContinueBridge(Section team,Group unit,BridgeWork job)
        {
            if (job.Ticket!=unit.Issued || job.Span.Open || !CanSupportWork(team)) return false;
            if (team.AwaitingOrder(unit)) return true;
            if (!team.Bridging || team.Reply==OrderReply.Unreachable) return false;

            bool working=false;
            foreach (var p in team.People)
            {
                if (Ticks<job.ResumeAt || !ReadyForWork(p) || p.Health!=Condition.Fit || p.InCare ||
                    Ticks<p.FireUntil || Ticks<p.ThrowUntil || !WithinBridgeReach(team,p.Position,job.Bank))
                {
                    if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                    continue;
                }
                var toward=job.Span.Center-p.Position;
                if (team.Stats.Human) p.TurnOnFoot(toward);
                else if (!p.FaceWork(Map,toward)) continue;
                p.Duty=Duty.Working;
                working=true;
            }
            if (!working && !team.Leader.Walking)
                return ++job.Stalled<Production.RefundSeconds*Production.TicksPerSecond;
            job.Stalled=0;
            if (working) ++job.Built;
            return job.Built<job.Required;
        }

        internal void StepTemporary()
        {
            for (int i=0;i<bridgeCrews.Count;)
            {
                var team=bridgeCrews[i];
                var job=team.BridgeWork;
                var desk=Desk(team.Side);
                var unit=desk.Units[team.Id];
                if (ContinueBridge(team,unit,job)) { ++i; continue; }
                bridgeCrews.RemoveAt(i);
                bool completed=job.Built==job.Required && OpenBridge(job.Span);
                bool current=job.Ticket==unit.Issued;

                // Never stop a replacement order or its working animation.
                if (team.Bridging)
                {
                    foreach (var p in team.People)
                        if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                    if (current && !completed && team.Leader.Mobile) EndApproach(team);
                    team.NextReport=Ticks;
                }
                else if (current && team.AwaitingOrder(unit) && job.Span.Open) Stop(unit);
                team.BridgeWork=null;
                if (completed) desk.LogAt(Ticks,"Temporary bridge open",position:job.Span.Center);
                else
                {
                    int refund=job.Span.Open || job.Built==job.Required ? BridgeCost :
                        BridgeCost*(job.Required-job.Built)/job.Required;
                    team.Company.Supplies+=refund;
                    desk.LogAt(Ticks,$"Bridge cancelled / {refund} supplies returned",position:job.Span.Center);
                }
            }
        }

        internal void HashTemporary(ref LanHash h)
        {
            h.Add(bridgeCrews.Count);
            foreach (var team in bridgeCrews)
            {
                var job=team.BridgeWork;
                h.Add(team.Side); h.Add(team.Id); h.Add(job.Span.Id); h.Add(job.Reverse);
                h.Add(job.Ticket); h.Add(job.Built); h.Add(job.Required); h.Add(job.Stalled); h.Add(job.ResumeAt);
            }
        }
    }
}
