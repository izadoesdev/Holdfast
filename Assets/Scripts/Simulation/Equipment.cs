using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    [LanState]
    internal sealed class FieldEquipment : Workplace
    {
        internal const float Reach=4;
        internal override string Name => Skirmish.FieldJob.Of(Kind).Leaves;
        [LanLocal("First sight on each player screen")] internal Skirmish.Witnesses Notified;
        internal FieldOp Kind;
        internal Vector2 At, Front;
        internal int Side, Order, Price;
        internal Group Builder;
        internal Person Observer;
        internal bool Ready;
        internal Vector2 Half => Vector2.Perpendicular(Front)*Reach;
        internal Vector2 Nearest(Vector2 point)
        {
            if (Kind!=FieldOp.Roadblock) return At;
            var half=Half;
            return Battlefield.NearestOnLine(point,At-half,At+half);
        }

        internal void State(ref Skirmish.LanHash h)
        {
            h.Add((int)Kind); h.Add(Side); h.Exact(At); h.Add(Front);
            h.Add(Observer?.Key ?? -1); h.Add(Ready);
            if (!Ready) { h.Add(Builder?.Id ?? -1); h.Add(Order); h.Exact(Completed); h.Add(Price); }
        }
    }

    public sealed partial class Skirmish
    {
        internal readonly Deployments Deployed;

        // Only a current picture can identify the job. A remembered truck or a noisy link gives no fix.
        void ReportWork(int side,BattlePicture picture)
        {
            foreach (var item in Deployed.All)
                if (item.Kind is FieldOp.Camouflage or FieldOp.Roadblock && Hostile(side,item.Side) &&
                    !item.Notified.Includes(side) && Deployed.Visible(item,side))
                {
                    item.Notified.Add(side);
                    Tell(item.Kind==FieldOp.Camouflage ? "Enemy camouflage net" : "Enemy roadblock",item.At);
                }
            foreach (var jam in Jammers)
                if (Hostile(side,jam.Carrier.Side) && !jam.Notified.Includes(side) && jam.Active(Ticks) &&
                    picture.Contacts.Contains(jam.Carrier.Leader))
                {
                    jam.Notified.Add(side);
                    Tell("Enemy jammer active",jam.Carrier.Position);
                }
            foreach (var job in Salvage.Jobs)
                if (!job.Paid && Hostile(side,job.Unit.Side) && !job.Notified.Includes(side) &&
                    job.Hand.Duty==Duty.Working && picture.Contacts.Contains(job.Hand) &&
                    SeenBlast(job.Wreck.Position.World(Map.Elevation(job.Wreck.Position)+1),side))
                {
                    job.Notified.Add(side);
                    Tell("Enemy salvaging wreck",job.Wreck.Position);
                }
            foreach (var job in Decks.Begun)
                if (job.Completed>0 && job.Crew!=null && Hostile(side,job.Side) && !job.Notified.Includes(side))
                    foreach (var p in job.Crew.People)
                        if (p.Duty==Duty.Working && picture.Contacts.Contains(p))
                        {
                            job.Notified.Add(side);
                            Tell("Enemy repairing crossing",job.Bank);
                            break;
                        }
            for (int i=picture.Reopened.Count-1;i>=0;i--)
            {
                var span=picture.Reopened[i];
                if (span.Open && !SeenBlast(span.Center.World(span.Height(span.Center)+1),side)) continue;
                picture.Reopened.RemoveAt(i);
                if (span.Open) Tell("Crossing open again",span.Center);
            }

            void Tell(string text,Vector2 at) => Desk(side).Witness(Ticks,DeskUpdate.EnemyWork,text,at);
        }

        internal bool Unmanned(FieldEquipment post) =>
            post is { Ready:true, Kind:FieldOp.Observation } && post.Observer?.Spotter!=true;

        internal Group CrewFor(FieldEquipment post,int side)
        {
            if (Winner!=0 || !Unmanned(post) || post.Side!=side || !Deployed.All.Contains(post)) return null;
            foreach (var g in Desk(side).Units)
                if (g.Ready && (g.Pending || g.EnRoute) && g.Order==Intent.Move && g.Destination==post.At) return null;
            return FreeCrew(side,post.At);
        }

        // Recheck when a queued click reaches the host. A plain Move could take a newly assigned guard.
        internal string ManLookout(Group unit,Vector2 at)
        {
            if (unit==null) return BattleOrder.Stale;
            foreach (var post in Deployed.All)
            {
                if (post.At!=at || CrewFor(post,unit.Side)!=unit) continue;
                if (MoveError(unit.Stats,at) is string refusal) return refusal;
                // A direct ground click beside a trench would occupy the trench instead.
                Transmit(Team(unit),Intent.Move,at,post.Name,purpose:MovePurpose.Service);
                return null;
            }
            return BattleOrder.Stale;
        }

        static bool CanObserve(Person p) => p.Mobile && p.Health==Condition.Fit && !p.TravelPending &&
            !p.Inside && !p.InCare && !p.Ducked && p.Duty is Duty.Waiting or Duty.Resting;

        internal sealed class Deployments
        {
            internal static float CrewReach(FieldOp kind) => kind==FieldOp.Observation ? FieldEquipment.Reach : 8;
            const int Spacing=8;
            static readonly string tooClose=$"Leave {Spacing} m between defences";

            [LanLocal("Owning battle")] readonly Skirmish game;
            internal readonly List<FieldEquipment> All=new();
            [LanLocal("Index of deployed camouflage")] readonly List<FieldEquipment> nets=new();

            internal Deployments(Skirmish game) => this.game=game;

            internal bool Working(Group g)
            {
                if (g==null) return false;
                foreach (var item in All)
                    if (item.Builder==g) return true;
                return false;
            }

            // What a side has begun here and not finished.
            internal FieldEquipment Begun(int side,Vector2 at)
            {
                foreach (var item in All)
                    if (!item.Ready && item.Side==side &&
                        DistanceSquared(at,item.At)<=FieldEquipment.Reach*FieldEquipment.Reach) return item;
                return null;
            }

            bool AtWork(Person leader,Vector2 at,FieldOp kind) =>
                leader.Mobile && !leader.TravelPending && leader.Building==null &&
                !leader.InCare && !leader.UnderFire(game.Ticks) && DistanceSquared(leader.Position,at)<=Laws.Square(CrewReach(kind)) &&
                game.Map.Routes.OpenSegment(leader.Position,at,Travel.Foot);

            internal string Order(Group unit,Vector2 at,FieldOp kind,bool apply)
            {
                if (!game.Map.Size.Inside(at,6)) return "Too close to the edge";
                var begun=Begun(unit.Side,at);
                if (begun?.Kind!=kind) begun=null;
                if (begun?.Builder!=null) return Workplace.Taken;
                if (begun!=null) at=begun.At;
                var team=game.FieldCrew(unit);
                var force=game.Of(unit.Side);
                if (game.ProtectedYard(force,at)) return YardNotice;
                int price=FieldJob.Of(kind).Price(force.Faction);
                foreach (var item in All)
                    if (item!=begun && DistanceSquared(at,item.At)<Spacing*Spacing && Visible(item,unit.Side))
                        return tooClose;
                if (team==null) return Occupied;
                var front=begun?.Front ?? Facing(team,at,kind);
                if (!Fits(kind,at,front)) return "Needs open, level ground";
                if (!AtWork(team.Leader,at,kind)) return team.Leader.UnderFire(game.Ticks) ? UnderFire : Distant;
                if (begun==null && force.Wants(price) is string error) return error;
                if (!apply) return null;
                if (begun==null)
                {
                    force.Supplies-=price;
                    All.Add(begun=new FieldEquipment { Kind=kind, At=at, Front=front, Side=unit.Side, Price=price });
                }
                begun.Builder=unit;
                begun.Order=unit.Issued;
                return null;
            }

            internal Vector2 Facing(Section team,Vector2 at,FieldOp kind)
            {
                var front=(at==team.Position ? team.Leader.Facing : at-team.Position).normalized;
                if (front==Vector2.zero) front=Vector2.up;
                if (kind==FieldOp.Roadblock && game.Map.OnRoad(at))
                {
                    // Across the lane even when the crew approaches from the verge.
                    var bearing=front;
                    float best=-1;
                    for (int i=0;i<8;i++)
                    {
                        float angle=i*Mathf.PI/8;
                        var axis=new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle));
                        if (!game.Map.OnRoad(at+axis*7) || !game.Map.OnRoad(at-axis*7)) continue;
                        float match=Mathf.Abs(Vector2.Dot(axis,bearing));
                        if (match>best) { best=match; front=axis; }
                    }
                }
                return front;
            }

            bool Fits(FieldOp kind,Vector2 at,Vector2 front)
            {
                var across=Vector2.Perpendicular(front)*(kind==FieldOp.Observation ? 1 : FieldEquipment.Reach);
                var depth=kind==FieldOp.Camouflage ? front*FieldEquipment.Reach : Vector2.zero;
                float height=game.Map.Elevation(at);
                bool Clear(Vector2 point) => game.Map.Routes.OpenSegment(at,point,Travel.Foot) &&
                    Mathf.Abs(game.Map.Elevation(point)-height)<.85f && !game.DeliveryLane(point,1.6f);
                return Clear(at) && Clear(at+across+depth) && Clear(at-across-depth) &&
                    (depth==Vector2.zero || Clear(at+across-depth) && Clear(at-across+depth));
            }

            internal bool Visible(FieldEquipment item,int side) => !game.Hostile(item.Side,side) ||
                item.Ready && game.SeenBlast(item.At.World(game.Map.Elevation(item.At)+1),side);

            internal void Step()
            {
                if (All.Count==nets.Count) return;
                for (int i=All.Count-1;i>=0;i--)
                {
                    var item=All[i];
                    if (!item.Ready)
                    {
                        if (item.Builder==null) continue;
                        var team=game.CrewAtHand(item.Builder);
                        bool assigned=team!=null && team.LastReceived==item.Order && team.Leader.Mobile;
                        bool ready=assigned && AtWork(team.Leader,item.At,item.Kind);
                        if (assigned && game.WaitForWork(team,ready ? null : item.At)) continue;
                        if (!ready)
                        {
                            var owner=game.Team(item.Builder);
                            if (owner.LastReceived==item.Order) owner.ResumeOrder(owner.PausedFor,game.Ticks);
                            item.Builder=null;
                            if (item.Completed==0) Remove(i);
                            else game.Desk(item.Side).LogAt(game.Ticks,DeskUpdate.Interrupted,item.Left,position:item.At);
                            continue;
                        }
                        if (!item.Advance(game.FieldSeconds(FieldJob.Of(item.Kind).Hours(team),team))) continue;
                        item.Builder=null;
                        if (!RoomFor(item))
                        {
                            // There is no room for it any more. All of it goes back.
                            item.Completed=0;
                            Remove(i);
                            continue;
                        }
                        item.Ready=true;
                        if (item.Kind==FieldOp.Roadblock) BlockWheels(item,false);
                        else if (item.Kind==FieldOp.Camouflage) nets.Add(item);
                    }
                    if (item.Kind==FieldOp.Observation) StaffLookout(item);
                }
            }

            bool RoomFor(FieldEquipment item)
            {
                if (!Fits(item.Kind,item.At,item.Front)) return false;
                // A vehicle can enter during assembly. Never probe an unseen hull in a placement preview.
                return item.Kind!=FieldOp.Roadblock || !game.HullBlocked(Role.Hauler,
                    item.At-item.Half,item.At+item.Half,item.Front,radius:1.6f);
            }

            void StaffLookout(FieldEquipment item)
            {
                if (item.Observer!=null) item.Observer.FieldObserver=false;
                item.Observer=null;
                float best=FieldEquipment.Reach*FieldEquipment.Reach;
                foreach (var p in game.PeopleNear(item.At,FieldEquipment.Reach,SideBit(item.Side)))
                {
                    float gap=DistanceSquared(item.At,p.Position);
                    if (gap>best || gap==best && item.Observer!=null) continue;
                    if (p.Team.Side!=item.Side || !p.Team.Stats.Human || p.Team.Stats.Unarmed ||
                        !CanObserve(p) || p.UnderFire(game.Ticks)) continue;
                    if (!game.Map.Routes.OpenSegment(p.Position,item.At,Travel.Foot)) continue;
                    item.Observer=p;
                    best=gap;
                }
                if (item.Observer!=null) item.Observer.FieldObserver=true;
            }

            internal bool Covers(Person p)
            {
                if (p.Inside) return false;
                foreach (var item in nets)
                    if (!game.Hostile(item.Side,p.Team.Side) &&
                        DistanceSquared(p.Position,item.At)<=FieldEquipment.Reach*FieldEquipment.Reach) return true;
                return false;
            }

            void BlockWheels(FieldEquipment item,bool remove)
            {
                // The reference-counted layer preserves trees and overlapping obstacles on clearance.
                game.Map.Routes.Stand(new(item.At-item.Half,item.At+item.Half,.3f),remove);
            }

            internal bool ClearRoadblock(Group unit,Vector2 at,bool apply)
            {
                if (!game.Map.Size.Inside(at) || !game.Orderable(unit)) return false;
                for (int i=0;i<All.Count;i++)
                {
                    var item=All[i];
                    if (item.Kind!=FieldOp.Roadblock || !item.Ready ||
                        DistanceSquared(at,item.Nearest(at))>2.5f*2.5f || !Visible(item,unit.Side)) continue;
                    if (apply) Remove(i);
                    return true;
                }
                return false;
            }

            internal void Blast(BlastCharge charge,Vector3 impact)
            {
                var at=impact.Ground();
                float reach=charge.Core*charge.Core;
                for (int i=All.Count-1;i>=0;i--)
                {
                    var target=All[i].Nearest(at);
                    if (DistanceSquared(at,target)>reach) continue;
                    float ground=game.Map.Elevation(target);
                    if ((impact-target.World(ground+.6f)).sqrMagnitude>reach) continue;
                    if (!game.Map.ClearViewAt(at,impact.y+.2f,target,ground+.6f)) continue;
                    var item=All[i];
                    var kind=item.Kind switch { FieldOp.Roadblock=>BrokenWork.Roadblock, FieldOp.Observation=>BrokenWork.Observation,
                        _=>BrokenWork.Camouflage };
                    var half=kind==BrokenWork.Observation ? Vector2.Perpendicular(item.Front) : item.Half;
                    foreach (var (side,view) in game.pictures)
                        if (Visible(item,side)) view.Breaks.Add((kind,item.At-half,item.At+half,game.Ticks));
                    Remove(i);
                }
            }

            internal void Remove(int index)
            {
                var item=All[index];
                if (!item.Ready)
                {
                    int refund=item.Unspent(item.Price);
                    game.Of(item.Side).Supplies+=refund;
                    game.Desk(item.Side).LogAt(game.Ticks,DeskUpdate.Interrupted,$"Deployment cancelled / {refund} supplies returned",position:item.At);
                }
                else if (item.Kind==FieldOp.Roadblock) BlockWheels(item,true);
                else if (item.Kind==FieldOp.Camouflage) nets.Remove(item);
                if (item.Observer!=null) item.Observer.FieldObserver=false;
                All.RemoveAt(index);
            }

            internal void State(ref LanHash h)
            {
                if (All.Count==0) return;
                h.Add(All.Count);
                foreach (var item in All) item.State(ref h);
            }
        }
    }
}
