using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        // The stripped parts stay gone when a different crew or army takes over.
        internal double Salvaged;
        internal int SalvageStage => Mathf.Min(3,(int)(Salvaged*4));
    }

    public sealed partial class Skirmish
    {
        internal readonly SalvageCrews Salvage;

        // Measure from the near face. A long truck can be reached from either end.
        static Vector2 WreckEdge(Person hull,Vector2 at) => NearEdge(Routes.WreckSize(hull.Team),hull.Position,hull.Facing,at);

        internal static Vector2 NearEdge(Vector2 size,Vector2 at,Vector2 along,Vector2 from)
        {
            var across=Vector2.Perpendicular(along);
            var delta=from-at;
            return at+along*Mathf.Clamp(Vector2.Dot(delta,along),-size.x,size.x)+
                across*Mathf.Clamp(Vector2.Dot(delta,across),-size.y,size.y);
        }

        [LanState]
        internal sealed class SalvageJob
        {
            internal Group Unit;
            [LanLocal("First sight on each player screen")] internal Skirmish.Witnesses Notified;
            internal Person Hand, Wreck;
            internal int Finished, Order, Earned;
            internal bool Paid => Finished!=0;
            internal bool Repositioned;

            internal void State(ref LanHash h)
            {
                h.Add(Unit.Side); h.Add(Unit.Id); h.Add(Hand.Key); h.Add(Wreck.Key);
                h.Add(Finished); h.Add(Order); h.Add(Earned); h.Add(Repositioned);
            }
        }

        internal sealed class SalvageCrews
        {
            internal const int Clearing=10*Production.TicksPerSecond;

            // Play scale in man-hours for recovering useful parts, not a workshop dismantling standard.
            internal float Seconds(Section crew,Person wreck)
            {
                float hours=wreck.Team.Vehicle.Armor switch { VehicleArmor.Tank=>54, VehicleArmor.Light=>32, _=>16 };
                return game.FieldSeconds(hours,crew,Laws.MachineHands);
            }

            internal static int Value(Person wreck) => Mathf.RoundToInt(wreck.Team.Stats.CostFor(wreck.Team.Equipment)/5f);
            static int Recovered(Person wreck) => Mathf.FloorToInt(Mathf.Clamp01((float)wreck.Salvaged)*Value(wreck));

            internal (int seconds,int supplies)? Quote(Group unit,Vector2 at)
            {
                if (unit==null || Target(unit.Side,at,true) is not Person wreck ||
                    !game.Observed(unit.Side,wreck.Position)) return null;
                float seconds=Seconds(game.Team(unit),wreck);
                if (float.IsInfinity(seconds)) return null;
                return (Mathf.CeilToInt((1-Mathf.Clamp01((float)wreck.Salvaged))*seconds),Value(wreck)-Recovered(wreck));
            }

            [LanLocal("Owning battle")] readonly Skirmish game;
            // The stripped chassis blocks traffic and shots until it has been cleared away. Its receipt
            // stays as long, so another seat cannot collect the same parts.
            internal readonly List<SalvageJob> Jobs=new();

            internal SalvageCrews(Skirmish game) => this.game=game;

            internal bool Working(Group unit)
            {
                foreach (var job in Jobs) if (job.Unit==unit && !job.Paid) return true;
                return false;
            }

            // How much of a wreck still shows while it is cleared away, from 1 down to 0.
            internal float Remains(int wreck,float now)
            {
                foreach (var job in Jobs)
                    if (job.Paid && job.Wreck.Key==wreck) return Mathf.Clamp01((job.Finished+Clearing-now)/Clearing);
                return 1;
            }

            Section Crew(Group unit) =>
                game.CrewAtHand(unit) is { Wiped:false, InboundOrder:false, Overwatch:false } team && game.Ticks>=team.TransferUntil ? team : null;

            bool Free(Person p) =>
                p.Mobile && p.HasTeamOrder && !p.TravelPending && p.Velocity.sqrMagnitude<.01f &&
                !p.Inside && p.Building==null && !p.TrenchDuty && !p.InCare && !p.Ducked &&
                !game.EngineeringContact(p);

            static float Reach(Profile crew) => crew.Excavates ? ExcavatorReach : 2;

            bool InReach(Person hand,Person hull,bool begun=false)
            {
                float reach=Reach(hand.Team.Stats)+(begun && hand.Team.Vehicle is { DigsAft:true } ? Backing : 0);
                var edge=WreckEdge(hull,hand.Position);
                return DistanceSquared(hand.Position,edge)<=reach*reach &&
                    game.Map.Routes.OpenSegment(hand.Position,edge,Travel.Foot) &&
                    new Look(hand,game.Ticks,true).Sees(game.Map,hull,retainWitness:false);
            }

            bool Wreck(Person hull) => hull.Health==Condition.Dead && hull.DamageTick>=0 &&
                !hull.Team.Isolated && hull.HullPresent;

            // Who does it: the nearest who is free and can reach it, a wounded man only when nobody fit can.
            Person Nearest(Section crew,Person hull)
            {
                Person hand=null;
                float near=float.PositiveInfinity;
                foreach (var p in crew.People)
                {
                    if (p.Duty!=Duty.Waiting) continue;
                    float d=DistanceSquared(p.Position,hull.Position)+(p.Health==Condition.Fit ? 0 : 4096);
                    if (d>=near || !Free(p) || !InReach(p,hull)) continue;
                    (hand,near)=(p,d);
                }
                return hand;
            }

            internal Person AtHand(Group unit)
            {
                if (game.FieldCrew(unit)==null || Crew(unit) is not Section crew) return null;
                foreach (var hull in game.vehicles)
                    if (Wreck(hull) && Nearest(crew,hull)!=null && game.Observed(unit.Side,hull.Position,aerial:false) &&
                        Order(unit,hull.Position,false)==null) return hull;
                return null;
            }

            Person Target(int side,Vector2 at,bool preview)
            {
                Person best=null;
                float near=float.PositiveInfinity;
                foreach (var hull in game.vehicles)
                {
                    if (!Wreck(hull)) continue;
                    float distance=DistanceSquared(at,hull.Position);
                    if (distance>=near || DistanceSquared(at,WreckEdge(hull,at))>1.5f*1.5f) continue;
                    if (preview && !game.Observed(side,hull.Position,aerial:false) && !(game.Picture(side)?.WreckIndex(hull.Key)>=0)) continue;
                    (best,near)=(hull,distance);
                }
                return best;
            }

            internal string Order(Group unit,Vector2 at,bool apply)
            {
                var wreck=Target(unit.Side,at,!apply);
                if (wreck==null) return "Choose a vehicle wreck";
                if (game.FieldCrew(unit)==null || Crew(unit) is not Section crew) return Occupied;
                var hand=Nearest(crew,wreck);
                if (hand==null) return crew.Leader.TravelPending ? Occupied : game.EngineeringContact(crew.Leader) ? UnderFire : Distant;
                // Never identify another crew or its progress through an order preview.
                foreach (var job in Jobs)
                    if (job.Wreck==wreck) return "No salvage available here";
                if (apply)
                {
                    hand.Duty=Duty.Working;
                    Jobs.Add(new SalvageJob { Unit=unit, Hand=hand, Wreck=wreck, Order=unit.Issued });
                }
                return null;
            }

            internal void Step()
            {
                for (int i=Jobs.Count-1;i>=0;i--)
                {
                    var job=Jobs[i];
                    bool present=Wreck(job.Wreck);
                    if (job.Paid)
                    {
                        if (game.Ticks-job.Finished>=Clearing) job.Wreck.Scrapped=true;
                        if (!Wreck(job.Wreck)) Jobs.RemoveAt(i);
                        continue;
                    }
                    var hand=job.Hand;
                    var unit=job.Unit;
                    var crew=present && Crew(unit) is { } team && team.LastReceived==job.Order ? team : null;
                    bool stuck=false, works=crew!=null;
                    if (works && job.Repositioned && hand.Duty==Duty.Moving) continue;
                    if (works && job.Repositioned && hand.Duty==Duty.Waiting) hand.Duty=Duty.Working;
                    works=works && hand.Duty==Duty.Working && InReach(hand,job.Wreck,begun:true);
                    if (works && !unit.Stats.Human &&
                        (!hand.FaceWork(job.Wreck.Position-hand.Position,out stuck) || hand.Velocity.sqrMagnitude>=.01f))
                    {
                        if (!stuck) continue;
                        if (!job.Repositioned && game.Reposition(hand.Team,WreckEdge(job.Wreck,hand.Position)))
                        {
                            job.Repositioned=true;
                            continue;
                        }
                        works=false;
                    }
                    if (works && Free(hand))
                    {
                        if (unit.Stats.Human) hand.TurnOnFoot(job.Wreck.Position-hand.Position);
                        int before=Recovered(job.Wreck);
                        bool done=Workplace.Advance(ref job.Wreck.Salvaged,Seconds(crew,job.Wreck));
                        int earned=Recovered(job.Wreck)-before;
                        job.Earned+=earned;
                        game.Of(unit.Side).Supplies+=earned;
                        if (!done) continue;
                        job.Finished=game.Ticks;
                        game.Desk(unit.Side).LogAt(game.Ticks,DeskUpdate.Info,$"{unit.Call} / Salvaged +{job.Earned} supplies",position:job.Wreck.Position,unit:unit.Id);
                    }
                    else if (crew!=null && Nearest(crew,job.Wreck) is Person next)
                    {
                        // Whoever is free takes it over where he left it.
                        job.Hand=next;
                        next.Duty=Duty.Working;
                    }
                    else if (!stuck && crew!=null && System.Array.Exists(crew.People,p=>p.Mobile && game.AwayFromWork(p)))
                    {
                        // It waits for them to come back from cover or a wounded man.
                        continue;
                    }
                    else
                    {
                        Jobs.RemoveAt(i);
                        if (game.Team(unit).LastReceived==job.Order)
                            game.Desk(unit.Side).LogAt(game.Ticks,DeskUpdate.Interrupted,$"{unit.Call} / Salvage interrupted",position:unit.Position,unit:unit.Id);
                    }
                    if (hand.Duty==Duty.Working && hand.Team.Work==null) hand.Duty=Duty.Waiting;
                }
            }

            internal void State(ref LanHash h)
            {
                h.Add(Jobs.Count);
                foreach (var job in Jobs) job.State(ref h);
            }
        }
    }
}
