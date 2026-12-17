using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Siltline
{
    // Send the player's intent, after picking and before simulation. Cameras,
    // mouse coordinates, menu tabs and the other player's selection stay local.
    internal enum Request : byte
    {
        Move, Hold, Posture, Suppress, Mission, Garrison, Occupy, Man,
        Commission, Convert, Fortify, Help, CancelWork, Watch, PostTeam,
        Medic, Care, Base, NextBase, Rally, ClearRally, Recruit, Fleet, Refund,
        Priority, Deliver, Assign, Detach, Study, RemoveStudy, ClearStudies,
        Auto, Resume, CancelStudy, PrioritizeStudy, CallAir, RecallAir, Strike, RingBell, BookAid,
        ForceTarget, HoldFire, FireAtWill, Board, Unload
    }

    internal struct Receipt
    {
        internal string Error;
        internal bool Ok => Error==null;
        internal bool Pending, Linked, HoldingFire;
        internal bool? Suppressing;
        internal int Directed, Selected;
        internal SupplyLine Line;

        internal string Detail => Directed>0 && Selected>1 ? $"  /  {Directed} of {Selected} units" : null;
    }

    internal struct BattleOrder
    {
        internal const string Stale="Order expired / selection changed";
        internal int Side;
        internal Request Kind;
        internal Group Unit, Target;
        internal Site Site, Source;
        internal Structure House;
        internal int Value, Ticket;
        internal DistrictAid ExpectedAid;
        internal Vector2 Point, Heading;
        internal float Yaw;
        internal bool Flag, Connect;
        internal List<Group> Teams;
        internal List<Vector2> Path;
        internal PostRoster Watch;

        // A route survives many driving orders. With no route, a newer Hold
        // or Move must also invalidate an earlier truck selection.
        readonly bool TracksTruck => Unit!=null && Kind is (Request.Assign or Request.Detach or Request.Deliver);
        internal readonly bool CurrentTruck => Ticket==Unit.SupplyTicket &&
            (Unit.Supply!=null || Kind!=Request.Detach && Unit.Issued==Value);

        // Commission creates a job, so it has no ticket yet. Its second
        // integer carries the stroke choice. Zero keeps the original path.
        internal TrenchShape Shape
        {
            readonly get => (TrenchShape)Ticket;
            set => Ticket=(int)value;
        }

        internal BattleOrder(Request kind, Group unit=null, int value=0, bool flag=false) : this()
        {
            Side=1;
            Kind=kind;
            Unit=unit;
            Value=value;
            Flag=flag;
            if (TracksTruck)
            {
                Ticket=unit.SupplyTicket;
                Value=unit.Issued;
            }
        }

        internal static BattleOrder Recruit(Profile unit,Site station,bool supplyMap=false)
        {
            var order=new BattleOrder(Request.Recruit,value:unit.OrderId,flag:supplyMap);
            if (station?.Type==Works.ForwardBase) order.Source=station;
            else order.Site=station;
            return order;
        }

        // Only the host sequences these. A queue slot, unlike a company group
        // or site, can refer to a different item by the time an order arrives.
        internal Receipt Apply(Skirmish game)
        {
            int side=Side==0 ? 1 : Side;
            if (side!=1 && (side!=-1 || !game.Rules.Versus) ||
                Unit!=null && Unit.Side!=side || Target!=null && Target.Side!=side ||
                Site!=null && Site.Side!=side || Source!=null && Source.Side!=side)
                return new Receipt { Error="Order belongs to another side" };
            if (Teams!=null)
                foreach (var group in Teams)
                    if (group.Side!=side) return new Receipt { Error="Team belongs to another side" };
            if (TracksTruck && !CurrentTruck) return new Receipt { Error=Stale };
            var force=game.Of(side);
            var result=new Receipt();
            Assignment work=null;
            if (Kind is Request.Watch or Request.CancelWork or Request.Help)
            {
                work=force.WorkByTicket(Ticket);
                if (work==null) return new Receipt { Error=Stale };
            }

            bool accepted=true;
            switch (Kind)
            {
                case Request.RingBell: result.Error=game.RingBell(Value,Flag,side); break;
                case Request.BookAid: result.Error=game.BookAid(Value,Ticket,ExpectedAid,side); break;
                case Request.CallAir: result.Error=game.CallAir(force,Ticket,Point); break;
                case Request.RecallAir: result.Error=game.RecallAir(force,Ticket); break;
                case Request.Strike: result.Error=game.OrderStrike(force,Ticket,Value); break;
                case Request.Move: accepted=game.Move(Unit,Point,Flag,Heading); break;
                case Request.Hold: game.Stop(Unit); break;
                case Request.ForceTarget: case Request.HoldFire: case Request.FireAtWill:
                    // Resolve a toggle in command order, including two presses before a guest gets a reply.
                    result.Selected=Teams?.Count ?? 0;
                    result.HoldingFire=Kind==Request.HoldFire && (!Flag || game.ShouldHoldFire(Teams));
                    result.Error=game.DirectFire(Teams,Kind==Request.ForceTarget ? Value : null,
                        result.HoldingFire,out result.Directed);
                    break;
                case Request.Posture: accepted=game.SetPosture(Unit,Value<0 ? null : (Stance)Value); break;
                case Request.Suppress: result.Suppressing=game.ToggleSuppression(Teams); accepted=result.Suppressing!=null; break;
                case Request.Mission: result.Error=game.FireMission(Unit,Point); break;
                case Request.Board: result.Error=game.Board(Unit,Target); break;
                case Request.Unload: result.Error=game.Unload(Unit); break;
                case Request.Garrison: accepted=game.Garrison(Unit,House); break;
                case Request.Occupy:
                    if (!game.OccupyTrench(Teams,Path,Flag,Heading))
                        result.Error="Trench positions unavailable / Choose a new stretch";
                    break;
                case Request.Man: result.Error=game.Man(House,side); break;
                case Request.Commission:
                    var type=(Works)Value;
                    if (type==Works.Outpost && game.WatchError(force,Watch) is string reason)
                        return new Receipt { Error=reason };
                    int first=force.Works.Count;
                    result.Error=Connect
                        ? game.PlaceConnected(type,Point,Yaw,Teams,Flag,Path,out result.Linked,side)
                        : game.Commission(type,Point,Path,Yaw,Teams,Flag,side,Shape);
                    if (result.Ok && type==Works.Outpost) game.SetWatch(force.Works[first],Watch);
                    break;
                case Request.Convert: result.Error=game.Adapt(House,(Works)Value,Teams,Flag,side); break;
                case Request.Fortify: result.Error=game.Fortify(House,Unit,Teams,side); break;
                case Request.Help: accepted=game.Help(work,Teams,Flag); break;
                case Request.CancelWork: game.Cancel(work); break;
                // A teammate may have changed other teams on this ticket in transit.
                case Request.Watch: result.Error=game.SetWatch(work,work.Watch.With(Watch,Flag)); break;
                case Request.PostTeam: result.Error=game.SetPostRequest(Site,(Role)Value,Flag); break;
                case Request.Medic: result.Error=game.SetMedbayRequest(Site,Flag); break;
                case Request.Care: result.Error=game.SendToCare(Unit,Site); break;
                case Request.Base: game.SetBase(Value,side); break;
                case Request.NextBase: game.CycleBase(side); break;
                case Request.Rally: accepted=game.SetRally(Point,side); break;
                case Request.ClearRally: game.ClearRally(side); break;
                case Request.Recruit:
                    // A teammate can change muster while the station purchase is in flight.
                    if (Source!=null && (Site!=null || Source.Lost || Source!=force.Depot)) result.Error=Stale;
                    else if ((uint)Value>=Profile.Orders.Length || Flag && !game.NeedsFieldTruck(force)) result.Error=Stale;
                    else result.Error=game.OrderUnit(force,Profile.Orders[Value],false,Site);
                    break;
                case Request.Fleet: result.Error=game.OrderUnit(force,Role.Hauler,true); break;
                case Request.Refund:
                    // Earlier jobs can leave the queue while a cancellation travels.
                    var queue=force.Queue;
                    int index=0;
                    while (index<queue.Count && queue[index].Ticket!=Ticket) index++;
                    if (index==queue.Count || game.Winner!=0) result.Error=Stale;
                    else game.CancelProduction(index,side);
                    break;
                case Request.Priority: game.CyclePriority(Value,side); break;
                case Request.Deliver: result.Error=game.SendTruck(Site,Target,Unit,out result.Line); break;
                case Request.Assign:
                    if (Site?.Priority==Urgency.Paused || Unit?.Supply==null && !game.AvailableTruck(Unit,selected:true) ||
                        Flag && !game.CurrentDelivery(Source,Site,Target)) result.Error=Stale;
                    else result.Error=game.AssignSupply(Unit,Source,Site,Target);
                    break;
                case Request.Detach: game.CancelSupply(Unit); break;
                case Request.Study: result.Error=game.PlanResearch((Tech)Value,side); break;
                case Request.PrioritizeStudy: result.Error=game.PrioritizeStudy((Tech)Value,side); break;
                case Request.RemoveStudy: result.Error=game.RemoveStudy((Tech)Value,side); break;
                case Request.ClearStudies: result.Error=game.ClearStudies(side); break;
                case Request.Auto: result.Error=game.SetAutoResearch(Flag,side); break;
                case Request.Resume: result.Error=game.ResumeStudies(side); break;
                case Request.CancelStudy:
                    result.Error=force.ActiveStudy?.Id==(Tech)Value && force.StudyTicket==Ticket
                        ? game.CancelResearch(side) : Stale;
                    break;
                default: throw new InvalidDataException();
            }
            if (!accepted) result.Error="Order refused";
            return result;
        }

        // The two rosters reuse indices. Tag references with the owner's
        // side so even a changed order header cannot redirect one to its twin.
        static int Reference(int index,int side)
        {
            if (index<0) throw new InvalidDataException();
            return index*2+(side<0 ? 1 : 0);
        }

        static int UnitId(Group g) => g==null ? -1 : Reference(g.Id,g.Side);
        static int SiteId(Skirmish game,Site s) => s==null ? -1 : Reference(game.Of(s.Side).Sites.IndexOf(s),s.Side);

        internal void Write(BinaryWriter w,Skirmish game)
        {
            w.Write(Side==0 ? 1 : Side);
            w.Write((byte)Kind);
            w.Write(UnitId(Unit));
            w.Write(UnitId(Target));
            w.Write(SiteId(game,Site));
            w.Write(SiteId(game,Source));
            w.Write(House?.Id ?? -1);
            w.Write(Value);
            w.Write(Ticket);
            w.Write(Point.x); w.Write(Point.y);
            w.Write(Heading.x); w.Write(Heading.y);
            w.Write(Yaw);
            w.Write(Flag); w.Write(Connect);
            if (Kind==Request.BookAid) w.Write(ExpectedAid?.Id ?? -1);
            int watch=0;
            foreach (var role in Skirmish.WatchRoles)
                if (Watch.Has(role)) watch|=1<<(int)role;
            w.Write(watch);
            w.Write(Teams?.Count ?? 0);
            if (Teams!=null) foreach (var g in Teams) w.Write(UnitId(g));
            w.Write(Path?.Count ?? 0);
            if (Path!=null) foreach (var p in Path) { w.Write(p.x); w.Write(p.y); }
        }

        static T At<T>(IReadOnlyList<T> list,int id,int side=0) where T:class
        {
            if (id==-1) return null;
            if (side!=0)
            {
                if ((id&1)!=(side<0 ? 1 : 0)) throw new InvalidDataException();
                id>>=1;
            }
            if ((uint)id>=list.Count) throw new InvalidDataException();
            return list[id];
        }

        static Vector2 ReadPoint(BinaryReader r)
        {
            var point=new Vector2(r.ReadSingle(),r.ReadSingle());
            if (!(point.sqrMagnitude<=16*FieldSize.Standard.Width*FieldSize.Standard.Width)) throw new InvalidDataException();
            return point;
        }

        static bool ReadFlag(BinaryReader r) => r.ReadByte() switch
        {
            0 => false, 1 => true, _ => throw new InvalidDataException()
        };

        internal static BattleOrder Read(BinaryReader r,Skirmish game)
        {
            try { return ReadOrder(r,game); }
            catch (EndOfStreamException e) { throw new InvalidDataException("Incomplete battle order",e); }
        }

        static BattleOrder ReadOrder(BinaryReader r,Skirmish game)
        {
            int side=r.ReadInt32();
            if (side!=1 && (side!=-1 || !game.Rules.Versus)) throw new InvalidDataException();
            var groups=game.Desk(side).Units;
            var sites=game.Of(side).Sites;
            var order=new BattleOrder((Request)r.ReadByte())
            {
                Side=side,
                Unit=At(groups,r.ReadInt32(),side), Target=At(groups,r.ReadInt32(),side),
                Site=At(sites,r.ReadInt32(),side), Source=At(sites,r.ReadInt32(),side),
                House=At(game.Structures,r.ReadInt32()), Value=r.ReadInt32(), Ticket=r.ReadInt32(),
                Point=ReadPoint(r), Heading=ReadPoint(r), Yaw=r.ReadSingle(), Flag=ReadFlag(r), Connect=ReadFlag(r)
            };
            // The other player may have changed the same delivery. Resolve that
            // conflict when applying the order, including during a rejoin.
            if (order.Kind==Request.BookAid) order.ExpectedAid=At(DistrictAid.All,r.ReadInt32());
            int watch=r.ReadInt32();
            foreach (var role in game.Of(side).WatchRoles)
            {
                int bit=1<<(int)role;
                if ((watch & bit)!=0) order.Watch=order.Watch.With(role,true);
                watch&=~bit;
            }
            if (watch!=0) throw new InvalidDataException();
            int members=r.ReadInt32();
            if ((uint)members>groups.Count) throw new InvalidDataException();
            order.Teams=new List<Group>(members);
            for (int i=0;i<members;i++)
            {
                var g=At(groups,r.ReadInt32(),side);
                if (g==null || order.Teams.Contains(g)) throw new InvalidDataException();
                order.Teams.Add(g);
            }
            int count=r.ReadInt32();
            if (count<0 || r.BaseStream.Length-r.BaseStream.Position!=(long)count*8) throw new InvalidDataException();
            if (count>0)
            {
                order.Path=new List<Vector2>(count);
                for (int i=0;i<count;i++) order.Path.Add(ReadPoint(r));
            }
            if (!order.Valid(game)) throw new InvalidDataException();
            return order;
        }

        bool Valid(Skirmish game)
        {
            if (!(Mathf.Abs(Yaw)<100000) || (Kind!=Request.Commission && Kind!=Request.Occupy && Path!=null)) return false;
            switch (Kind)
            {
                case Request.Mission: return Unit?.Role==Role.Mortar;
                case Request.Move: case Request.Hold:
                case Request.Detach: return Unit!=null;
                case Request.ForceTarget: return Teams.Count>0 && Value>=0;
                case Request.HoldFire: case Request.FireAtWill: return Teams.Count>0;
                case Request.Posture: return Unit!=null && Value>=-1 && Value<=(int)Stance.Prone;
                case Request.Board: return Unit?.Stats.Human==true && Target?.Stats.Seats>0 && Teams.Count==0;
                case Request.Unload: return Unit?.Stats.Seats>0 && Target==null && Teams.Count==0;
                case Request.Garrison: case Request.Fortify: return House!=null && Unit!=null;
                case Request.Man: return House!=null;
                case Request.Occupy: return Path!=null && Teams.Count>0;
                case Request.Convert: return House!=null && (uint)Value<Blueprint.Catalog.Length && Blueprint.Of((Works)Value).Adaptable;
                case Request.Commission:
                    if ((uint)Value>=Blueprint.Catalog.Length) return false;
                    var plan=Blueprint.Of((Works)Value);
                    if ((uint)Shape>(plan.Type==Works.Trench ? (uint)TrenchShape.Straight : 0u)) return false;
                    return plan.Placeable && (Connect ? !plan.Line && Path?.Count>=2 :
                        plan.Line ? Path?.Count>=2 : Path==null);
                case Request.PostTeam: return Site!=null && game.Of(Side).IsWatchRole((Role)Value);
                case Request.Medic: return Site!=null;
                case Request.Care: return Unit!=null && Site!=null;
                case Request.Base: case Request.Priority: return (uint)Value<game.Of(Side).Sites.Count;
                case Request.Recruit: return (uint)Value<Profile.Orders.Length && game.Of(Side).Offers(Profile.Orders[Value]);
                case Request.RingBell: return game.Of(Side).FreeTowns && (uint)Value<game.Towns.Count;
                case Request.BookAid: return game.Of(Side).FreeTowns && Ticket>0 &&
                    (ExpectedAid==null || ExpectedAid.Available(game.Map.Layout)) &&
                    (Value==-1 || (uint)Value<DistrictAid.All.Length && DistrictAid.All[Value].Available(game.Map.Layout));
                case Request.Assign: return Unit!=null && Source!=null && (Target!=null ^ Site!=null);
                case Request.Deliver: return Target!=null ^ Site!=null;
                case Request.Study: case Request.RemoveStudy: case Request.CancelStudy:
                case Request.PrioritizeStudy: return game.Of(Side).Offers((Tech)Value);
                case Request.CallAir: return Ticket>=0 && game.Of(Side).Offers(Tech.Reaper);
                case Request.RecallAir: return Ticket>0 && game.Of(Side).Offers(Tech.Reaper);
                case Request.Strike: return Ticket>0 && Value>=0 && game.Of(Side).Offers(Tech.Reaper);
                default: return Kind<=Request.CancelStudy;
            }
        }
    }
}
