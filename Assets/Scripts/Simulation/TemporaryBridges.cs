using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // It belongs to the army that began it. Its next crew goes on from the same bank.
    [LanState]
    internal sealed class BridgeWork : Workplace
    {
        internal override string Name => "bridge";
        [LanLocal("First sight on each player screen")] internal Skirmish.Witnesses Notified;
        internal BridgeSpan Span;
        internal int Side;
        internal Section Crew; // Null while nobody is at it.
        internal bool Reverse, Repositioned;
        internal int Ticket, Stalled, ResumeAt;
        internal Vector2 Bank => Reverse ? Span.B : Span.A;
        internal Vector2 FarBank => Reverse ? Span.A : Span.B;

        internal void State(ref Skirmish.LanHash h)
        {
            h.Add(Side); h.Add(Crew); h.Add(Span.Id); h.Add(Reverse); h.Add(Repositioned);
            h.Add(Ticket); h.Exact(Completed); h.Add(Stalled); h.Add(ResumeAt);
        }
    }

    internal sealed partial class Section
    {
        internal BridgeWork BridgeWork;
        internal bool Bridging => BridgeWork?.Ticket==LastOrder;
    }

    public sealed partial class Skirmish
    {
        internal readonly TemporaryBridges Decks;

        internal sealed class TemporaryBridges
        {
            internal const int Cost=100;
            // A game choice until it is settled which bridge this is: three engineers take 24 seconds, an excavator 18.
            const float Hours=14.4f;

            [LanLocal("Owning battle")] readonly Skirmish game;
            // The order they were begun in breaks same-tick ties without favouring a particular army.
            internal readonly List<BridgeWork> Begun=new();

            internal TemporaryBridges(Skirmish game) => this.game=game;

            internal BridgeWork At(BridgeSpan span,int side)
            {
                foreach (var job in Begun)
                    if (job.Side==side && job.Span==span) return job;
                return null;
            }

            // The crew walks to the bank on this order, so whoever is still on the way doesn't count.
            internal float Seconds(Section team,bool arrived=true) => game.FieldSeconds(Hours,team,Laws.MachineHands,arrived);

            // For the crew that is at it now. Nothing while nobody has reached the bank.
            internal int SecondsLeft(BridgeWork job) =>
                job.Crew is { Bridging:true } team && game.HandsReady(team,arrived:true)>0 ? job.SecondsLeft(Seconds(team)) : 0;

            internal BridgeSpan Site(Vector2 at)
            {
                if (!game.Map.Size.Inside(at)) return null;
                BridgeSpan best=null;
                float nearest=7.5f*7.5f;
                var spans=game.Bridges;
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

            static bool InReach(Section team,Vector2 at,Vector2 bank)
            {
                float reach=team.Stats.Human ? 4.5f : ExcavatorReach;
                return DistanceSquared(at,bank)<=reach*reach;
            }

            internal string Order(Group unit,Vector2 at,bool apply) => Order(unit,at,apply,out _);

            internal string Order(Group unit,Vector2 at,bool apply,out Vector2 spot)
            {
                spot=default;
                if (!game.FieldUnit(unit) || !unit.Stats.FieldRepairs)
                    return "Select engineers or an excavator";
                var span=Site(at);
                if (span==null) return "Choose a marked gap or ruined bridge";
                if (span.Open) return "Crossing already open";
                var team=game.Team(unit);
                if (!CanSupportWork(team)) return "The crew can't do this now";
                if (team.BridgeWork!=null) return "Already building a bridge";
                // Opposing crews can choose the same site without disclosing their plans.
                var job=At(span,unit.Side);
                if (job?.Crew!=null) return Workplace.Taken;
                if (job==null && team.Company.Wants(Cost) is string error) return error;

                bool reverse=job?.Reverse ?? Vector2.Dot(unit.Position-span.Center,span.Axis)>0;
                var bank=reverse ? span.B : span.A;
                var along=reverse ? -span.Axis : span.Axis;
                var pad=bank-along*(unit.Stats.Human ? 2 : unit.Vehicle.DigsAft ? 5.5f : 4);
                if (!game.Map.Routes.NearestReachable(unit.Position,pad,unit.Stats.Travel,out spot,2) ||
                    Vector2.Dot(bank-spot,along)<0 || !InReach(team,spot,bank))
                    return job==null ? "No approach to this bank" : "Go on from the bank where it was begun";
                if (!apply) return null;
                if (job==null)
                {
                    team.Company.Supplies-=Cost;
                    Begun.Add(job=new BridgeWork { Span=span, Side=unit.Side, Reverse=reverse });
                }
                game.Transmit(team,Intent.Move,spot,"Build temporary bridge",arrival:unit.Stats.Human ? along : default);
                job.Repositioned=false;
                (job.Crew,job.Ticket,job.Stalled)=(team,unit.Issued,0);
                team.BridgeWork=job;
                return null;
            }

            internal void Pause(Vector2 at,int resumeAt)
            {
                foreach (var job in Begun)
                {
                    var end=Vector2.Lerp(job.Bank,job.FarBank,job.Progress);
                    if (DistanceSquared(at,Battlefield.NearestOnLine(at,job.Bank,end))<6*6) job.ResumeAt=resumeAt;
                }
            }

            bool GoesOn(Section team,BridgeWork job)
            {
                if (team.LastReceived>job.Ticket || job.Span.Open || !CanSupportWork(team)) return false;
                if (team.LastReceived<job.Ticket) return true;
                if (!team.Bridging || team.Reply==OrderReply.Unreachable) return false;

                bool working=false;
                foreach (var p in team.People)
                {
                    bool near=InReach(team,p.Position,job.Bank);
                    // Stop backing round as soon as the arm can work from here.
                    if (game.Ticks<job.ResumeAt || !game.ReadyForWork(p,turning:near) || p.Health!=Condition.Fit ||
                        game.Ticks<p.FireUntil || game.Ticks<p.ThrowUntil || team.Stats.Human && !near)
                    {
                        if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                        continue;
                    }
                    var toward=job.Span.Center-p.Position;
                    if (team.Stats.Human) p.TurnOnFoot(toward);
                    else
                    {
                        bool stuck=false;
                        if (!near || !p.FaceWork(toward,out stuck))
                        {
                            if (near && !stuck) continue;
                            if (job.Repositioned || !game.Reposition(team,job.Bank)) return false;
                            job.Repositioned=true;
                            continue;
                        }
                        if (p.Velocity.sqrMagnitude>=.01f) continue;
                    }
                    p.Duty=Duty.Working;
                    working=true;
                }
                if (!working && !team.Leader.Walking)
                    return ++job.Stalled<Production.RefundSeconds*Production.TicksPerSecond;
                job.Stalled=0;
                return !working || !job.Advance(Seconds(team));
            }

            internal void Step()
            {
                for (int i=0;i<Begun.Count;)
                {
                    var job=Begun[i];
                    bool completed=false;
                    if (job.Crew is { } team)
                    {
                        if (GoesOn(team,job)) { ++i; continue; }
                        completed=job.Progress>=1 && game.OpenBridge(job.Span);
                        Leave(team,job,completed);
                    }
                    if (completed)
                    {
                        game.Desk(job.Side).LogAt(game.Ticks,DeskUpdate.Built,"Temporary bridge open",position:job.Span.Center);
                        foreach (var (side,picture) in game.pictures)
                            if (game.Hostile(side,job.Side)) picture.Reopened.Add(job.Span);
                        Begun.RemoveAt(i);
                    }
                    else if (job.Span.Open || job.Progress>=1)
                    {
                        // Somebody else was first. All of it goes back.
                        job.Completed=0;
                        Cancel(job);
                    }
                    else if (job.Completed==0) Cancel(job);
                    else
                    {
                        if (job.Crew!=null) game.Desk(job.Side).LogAt(game.Ticks,DeskUpdate.Interrupted,job.Left,position:job.Span.Center);
                        job.Crew=null;
                        ++i;
                    }
                }
            }

            void Leave(Section team,BridgeWork job,bool completed)
            {
                var unit=game.Desk(team.Side).Units[team.Id];
                bool current=job.Ticket==unit.Issued;
                // Never stop a replacement order or its working animation.
                if (team.Bridging)
                {
                    foreach (var p in team.People)
                        if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                    if (current && !completed && team.Leader.Mobile) game.EndApproach(team);
                    team.NextReport=game.Ticks;
                }
                else if (current && team.AwaitingOrder(unit) && job.Span.Open) game.Stop(unit);
                team.BridgeWork=null;
            }

            internal void Cancel(BridgeWork job)
            {
                int refund=job.Unspent(Cost);
                game.Of(job.Side).Supplies+=refund;
                game.Desk(job.Side).LogAt(game.Ticks,DeskUpdate.Info,$"Bridge cancelled / {refund} supplies returned",position:job.Span.Center);
                Begun.Remove(job);
            }

            internal void State(ref LanHash h)
            {
                h.Add(Begun.Count);
                foreach (var job in Begun) job.State(ref h);
            }
        }
    }
}
