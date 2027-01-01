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
        Medic, Care, Base, Rally, ClearRally, Recruit, Fleet, Refund,
        Priority, Deliver, Assign, Detach, CallAir, RecallAir, Strike,
        ForceTarget, HoldFire, FireAtWill, Board, Unload, HireRunner, Patrol, DroneStrike, Field, Tempo, Withdraw, Assault, DropOff,
        ToggleWeapon, TakeDown, Fly, ControlGun, Place, TakeAway, Restage, StartArmies, StayLow, DropStop, Fetch, Concede
    }

    internal struct Receipt
    {
        internal const string WithdrawalSent="Retreat order sent", FlyingHome="Flying home", ForTheWounded="Going for the wounded";
        internal static string FireState(bool held) => held ? "Holding fire" : "Fire at will";
        internal static string WeaponState(bool held) => held ? "This weapon holds its fire" : "This weapon fires again";
        internal static string FireRate(bool faster) => faster ? "Squads fire faster" : "Squads choose how fast to fire";
        internal OrderCheck Check;
        internal string Error { readonly get=>Check.Error; set=>Check=new OrderCheck(value); }
        internal string Confirmation;
        internal readonly bool Ok => Error==null;
        internal OrderBatch Reply;
        internal readonly bool Pending => Reply?.Pending==true;
        internal bool Linked, HoldingFire;
        internal bool? Suppressing;
        internal int Directed, Selected;
        // Why the others of the selection stay where they are, or what those who go can't do.
        internal string Left;
        internal SupplyLine Line;

        internal readonly string Detail => Directed==0 ? null :
            (Selected>1 ? $"  /  {Directed} of {Selected} units" : null)+(Left==null ? null : "  /  "+Left);
    }

    internal struct BattleOrder
    {
        internal const string Stale="Order expired. Check your selection.", Failed="Order failed. Try another one.";
        internal int Side;
        internal Request Kind;
        internal Group Unit, Target;
        internal Site Site, Source;
        internal Structure House;
        internal int Value, Ticket;
        internal Vector2 Point, Heading;
        internal float Yaw;
        internal bool Flag, Connect;
        internal List<Group> Teams;
        internal List<Vector2> Path;
        internal PostRoster Watch;
        readonly int Issuer => Side==0 ? 1 : Side;
        readonly int MemberCount => Teams?.Count ?? 0;
        readonly bool InfantrySelection => MemberCount>0 && Teams.TrueForAll(static g=>g.Stats.Human);
        readonly bool NoTargetOrFlags => Target==null && Site==null && Source==null && House==null &&
            !Flag && !Connect && Heading==default && Yaw==0;
        static bool PlayerSide(Skirmish game,int side) => game.Rules.HasSide(side) && !game.Rules.IsAI(side);

        // Before muster the purchase ticket takes the place of the unit reference on the wire.
        readonly bool ForArrival => Unit==null && MemberCount==0 && Ticket>0 &&
            Kind is Request.Move or Request.Garrison or Request.Unload or Request.DropOff or Request.HoldFire or Request.FireAtWill;

        readonly bool ValidArrival => Value==0 && Target==null && Site==null && Source==null && !Flag && !Connect &&
            Yaw==0 && Heading==default && Path==null && (Kind==Request.Garrison)==(House!=null) &&
            (Kind is Request.Move or Request.DropOff || Point==default);

        internal string SendToArrival(Skirmish game,Group unit)
        {
            Side=unit.Side;
            Ticket=0;
            if (Kind is Request.HoldFire or Request.FireAtWill) Teams=new(){unit};
            else Unit=unit;
            if (Kind==Request.DropOff)
            {
                Teams=new();
                game.DropCarrier(new(){unit},Teams);
                Heading=Point;
            }
            return CarryOut(game).Error;
        }

        // A route survives many driving orders. With no route, a newer Hold
        // or Move must also invalidate an earlier truck selection.
        readonly bool TracksTruck => Unit!=null && Kind is (Request.Assign or Request.Detach or Request.Deliver);
        internal readonly bool CurrentTruck => Ticket==Unit.SupplyTicket &&
            (Unit.Supply!=null || Kind!=Request.Detach && Unit.Issued==Value);

        // Commission creates a job, so it has no ticket yet. Its second
        // integer carries the stroke choice without changing packet layout.
        internal TrenchShape Shape
        {
            readonly get => (TrenchShape)Ticket;
            set => Ticket=(int)value;
        }

        // ControlGun uses Ticket to distinguish a destination and a released trigger from an aim, and Yaw for height above ground.
        internal readonly bool DriveToPoint => Kind==Request.ControlGun && Ticket==1;
        internal const int LetGo=2;
        internal readonly bool TriggerReleased => Kind==Request.ControlGun && Ticket==LetGo && !Flag;

        internal BattleOrder(Request kind, Group unit=null, int value=0, bool flag=false) : this()
        {
            Side=1;
            Kind=kind;
            Unit=unit;
            Value=value;
            Flag=flag;
            if (kind==Request.Commission) Shape=TrenchShape.Drawn;
            if (TracksTruck)
            {
                Ticket=unit.SupplyTicket;
                Value=unit.Issued;
            }
        }

        internal static BattleOrder Fly(FlightChoice choice) => new(Request.Fly,choice.Craft,(int)choice.Act)
        {
            Target=choice.Squad, Point=choice.At, Heading=choice.House==null ? choice.Walk : default, House=choice.House, Connect=choice.Later,
            Ticket=choice.Enemy?.Key ?? 0
        };

        // Takes one stop out of what a helicopter still has to do. The place says which, should the list have moved on meanwhile.
        internal static BattleOrder DropStop(Group craft,int index,FlightLeg stop) => new(Request.DropStop,craft,index) { Point=stop.At };

        // In the playground. The player gives them for either side, so the ticket says whose unit it is and of which army.
        internal static int StageId(int side,Faction army) => MatchRules.IndexOf(side)*MatchRules.FactionCount+(int)army;
        internal static BattleOrder Place(int side,Faction army,Profile unit,Vector2 at) =>
            new(Request.Place,value:unit.OrderId) { Ticket=StageId(side,army), Point=at };
        internal static BattleOrder Restage(Section unit,Vector2 at) => new(Request.Restage,value:unit.People[0].Key) { Point=at };
        internal static BattleOrder TakeAway(Section unit) => new(Request.TakeAway,value:unit.People[0].Key);

        internal static BattleOrder ToggleWeapon(Group unit,VehicleMount mount) => new(Request.ToggleWeapon,unit,(int)mount);

        internal static BattleOrder Recruit(Profile unit,Site station,bool supplyMap=false,bool mounted=false)
        {
            var order=new BattleOrder(Request.Recruit,value:unit.OrderId,flag:unit.Family==Role.IFV ? mounted : supplyMap);
            if (station?.Plan.Base==true) order.Source=station;
            else order.Site=station;
            return order;
        }

        // A helipad and the helicopter it is built for: both are ordered or neither. The ticket carries the helicopter.
        internal static BattleOrder PadFor(Profile unit,Vector2 at,float yaw,List<Group> crews=null) =>
            new(Request.Commission,value:(int)Works.Helipad,flag:true) { Ticket=unit.OrderId, Point=at, Yaw=yaw, Teams=crews };

        // This FOB receives supplies. It is independent of the selected deployment base.
        internal static BattleOrder AddSupplyTruck(Site destination) =>
            new(Request.Recruit,value:Profile.Roster[(int)Role.Hauler].OrderId) { Site=destination };

        // A house goes by its number, a stretch of trench by its middle. Every machine finds the same places around that point.
        internal static BattleOrder Attack(List<Group> teams,IStrongpoint target,Vector2 front=default) => new(Request.Assault)
        {
            Teams=teams, House=target as Structure, Point=target is Structure ? default : target.Center, Heading=front
        };

        // An order that fails is refused, as a part of the step that fails is left out. Both players' machines and a continued battle
        // carry out the same orders, so all of them refuse the same one and go on.
        internal readonly Receipt Apply(Skirmish game)
        {
            try { return CarryOut(game); }
            catch (System.Exception error) when (game.Fault!=null)
            {
                game.Fault(null,null,error);
                return new Receipt { Error=Failed };
            }
        }

        // Only the host sequences these. A queue slot, unlike a company group
        // or site, can refer to a different item by the time an order arrives.
        readonly Receipt CarryOut(Skirmish game)
        {
            int side=Issuer;
            if (!PlayerSide(game,side) ||
                Unit!=null && Unit.Side!=side || Target!=null && Target.Side!=side ||
                Site!=null && Site.Side!=side || Source!=null && Source.Side!=side)
                return new Receipt { Error="Order belongs to another side" };
            var force=game.Of(side);
            if (force.Beaten) return new Receipt { Error="Your army is out of the battle" };
            if (Teams!=null)
                foreach (var group in Teams)
                    if (group.Side!=side) return new Receipt { Error="Team belongs to another side" };
            if (ForArrival) return new Receipt { Error=ValidArrival ? game.ArrivalOrder(force,this) : Stale };
            if (Kind is Request.Place or Request.TakeAway or Request.Restage or Request.StartArmies or Request.Concede && !Valid(game)) return new Receipt { Error=Stale };
            if (Kind==Request.ControlGun)
                return new Receipt { Error=Valid(game) ? game.ControlGun(this) : Stale };
            if (TracksTruck && !CurrentTruck) return new Receipt { Error=Stale };
            var result=new Receipt();
            Assignment work=null;
            if (Kind is Request.Watch or Request.CancelWork or Request.Help)
            {
                work=force.WorkByTicket(Ticket);
                if (work==null) return new Receipt { Error=Stale };
            }

            switch (Kind)
            {
                case Request.CallAir: result.Check=game.FlightOrder(force,Ticket,Point); break;
                case Request.RecallAir: result.Error=game.RecallAir(force,Ticket); break;
                case Request.Strike: result.Error=game.OrderStrike(force,Ticket,Value); break;
                case Request.Patrol: result.Error=Unit?.Issued==Ticket ? game.SetPatrol(Unit,Point,Flag) : Stale; break;
                case Request.DroneStrike: result.Check=Unit?.DroneLaunch==Ticket ? game.DiveOrder(Unit,Value) : new OrderCheck(Stale); break;
                case Request.Field: result.Error=game.FieldOrder(Unit,(FieldOp)Value,Point,true,Ticket); break;
                case Request.Tempo:
                    result.Selected=MemberCount;
                    foreach (var g in Teams)
                        if (game.TempoOrder(g,(Tempo)Value)==null) ++result.Directed;
                    if (result.Directed==0) result.Error="Select infantry on foot";
                    break;
                case Request.StayLow:
                    bool hug=!Teams.TrueForAll(game.StaysLow);
                    result.Selected=MemberCount;
                    foreach (var g in Teams)
                        if (game.StayLow(g,hug)==null) ++result.Directed;
                    if (result.Directed==0) result.Error="Select helicopters";
                    else result.Confirmation=hug ? "Staying low" : "Flying at normal height";
                    break;
                case Request.Withdraw:
                    result.Error=game.Withdraw(Unit);
                    result.Confirmation=Unit.Stats.Helicopter ? Receipt.FlyingHome : Receipt.WithdrawalSent;
                    break;
                case Request.Move: result.Error=game.DirectedMove(Unit,Point,Flag,Heading,Value); break;
                case Request.Hold: result.Error=game.HoldOrder(Unit); break;
                case Request.ToggleWeapon:
                    result.Error=game.ToggleWeapon(Unit,Value,out result.HoldingFire);
                    if (result.Ok) result.Confirmation=Receipt.WeaponState(result.HoldingFire);
                    break;
                case Request.ForceTarget: case Request.HoldFire: case Request.FireAtWill:
                    // Resolve a toggle in command order, including two presses before a guest gets a reply.
                    result.Selected=MemberCount;
                    result.HoldingFire=Kind==Request.HoldFire && (!Flag || game.ShouldHoldFire(Teams));
                    result.Error=game.DirectFire(Teams,Kind==Request.ForceTarget ? Value : null,
                        result.HoldingFire,out result.Directed,out result.Left,advance:Kind==Request.ForceTarget && Flag);
                    if (result.Ok && Kind!=Request.ForceTarget) result.Confirmation=Receipt.FireState(result.HoldingFire);
                    break;
                case Request.Posture: result.Error=game.PostureOrder(Unit,Value<0 ? null : (Stance)Value); break;
                case Request.Suppress:
                    result.Error=game.SuppressionOrder(Teams,out result.Suppressing);
                    if (result.Suppressing is bool faster) result.Confirmation=Receipt.FireRate(faster);
                    break;
                case Request.Mission: result.Error=game.FireMission(Unit,Point,Flag); break;
                case Request.Board: result.Error=game.Board(Unit,Target); break;
                case Request.Fetch:
                    result.Selected=MemberCount;
                    result.Error=game.AidOrder(Teams,Target,Value,out result.Directed);
                    result.Confirmation=Receipt.ForTheWounded;
                    break;
                case Request.Unload: result.Error=game.Unload(Unit); break;
                // A rider drag sends two absolute points, or a stop and a house.
                // Value marks a driver who was only asked along for these squads.
                case Request.DropOff: result.Error=game.DropOff(Unit,Teams,Point,Heading,House,Flag,Path,lent:Value==1); break;
                case Request.Fly: result.Error=game.FlyOrder(Unit,(FlightAct)Value,Point,Heading,House,Target,Connect,Ticket); break;
                case Request.DropStop: result.Error=game.DropStop(Unit,Value,Point); break;
                case Request.Garrison: result.Error=game.GarrisonOrder(Unit,House,Heading); break;
                case Request.Assault:
                    result.Error=House==null && Heading!=default ? game.TownOrder(Teams,Point,Heading) :
                        game.AssaultOrder(Teams,House ?? (IStrongpoint)game.TrenchAt(Point),Heading);
                    break;
                case Request.Occupy:
                    if (!game.OccupyTrench(Teams,Path,Flag,Heading))
                        result.Error="Those places in the trench are taken / Choose another stretch";
                    break;
                case Request.Man: result.Error=House!=null ? game.Man(House,side) : game.ManLookout(Unit,Point); break;
                case Request.Commission:
                    var type=(Works)Value;
                    if (Blueprint.Of(type).Ring && game.WatchError(Watch) is string reason)
                        return new Receipt { Error=reason };
                    int first=force.Works.Count;
                    result.Check=Flag ? game.CommissionPadFor(force,Profile.Orders[Ticket],Point,Yaw,Teams,true) : Connect
                        ? game.PlaceConnected(force,type,Point,Yaw,Teams,true,Path,out result.Linked)
                        : game.Commission(force,type,Point,Path,Yaw,Teams,true,Shape);
                    if (result.Ok && Blueprint.Of(type).Ring) game.SetWatch(force.Works[first],Watch);
                    break;
                case Request.Convert: result.Check=game.Refit(House,(Works)Value,Teams,true,side); break;
                case Request.Fortify: result.Check=game.Refit(House,Works.Fortify,Teams,side:side); break;
                case Request.Help:
                    result.Error=game.Help(work,Teams);
                    break;
                case Request.CancelWork: game.Cancel(work); break;
                case Request.TakeDown: result.Error=game.TakeDown(force,House,Site); break;
                // A teammate may have changed other teams on this ticket in transit.
                case Request.Watch: result.Error=game.SetWatch(work,work.Watch.With(Watch,Flag)); break;
                case Request.HireRunner: result.Check=game.RunnerOrder(Site); break;
                case Request.PostTeam: result.Error=game.SetPostRequest(Site,(Role)Value,Flag); break;
                case Request.Medic: result.Error=game.Wards.Request(Site,Flag); break;
                case Request.Care: result.Error=game.Wards.Send(Unit,Site); break;
                case Request.Base: game.SetBase(Value,side); break;
                case Request.Rally: result.Error=game.RallyOrder(Point,side); break;
                case Request.ClearRally: game.ClearRally(side); break;
                case Request.Recruit:
                    // A teammate can switch deployment bases before the order arrives.
                    if (Source!=null && (Site!=null || Source.Lost || Source!=force.Depot)) result.Error=Stale;
                    else if ((uint)Value>=Profile.Orders.Length) result.Error=Stale;
                    else if (Flag && Profile.Orders[Value].Family!=Role.IFV &&
                        (Site!=null || !game.NeedsFieldTruck(force))) result.Error=Stale;
                    else result.Check=game.Purchase(force,Profile.Orders[Value],false,Site,mounted:Flag && Profile.Orders[Value].Family==Role.IFV);
                    break;
                case Request.Fleet: result.Check=game.Purchase(force,Profile.Roster[(int)Role.Hauler],true); break;
                case Request.Refund:
                    // Earlier jobs can leave the queue while a cancellation travels.
                    var queue=force.Queue;
                    int index=0;
                    while (index<queue.Count && queue[index].Ticket!=Ticket) index++;
                    if (index==queue.Count || game.Winner!=0) result.Error=Stale;
                    else game.CancelProduction(index,side);
                    break;
                case Request.Priority:
                    if (Value<=0 || Value>=force.Sites.Count || force.Sites[Value].Lost || !force.Sites[Value].Node)
                        result.Error=Stale;
                    else game.SetPriority(force.Sites[Value],Flag ? Urgency.Paused : Urgency.Normal);
                    break;
                case Request.Deliver: result.Error=game.SendTruck(Site,Target,Unit,out result.Line); break;
                case Request.Assign:
                    if (Site?.Priority==Urgency.Paused || Unit?.Supply==null && !game.AvailableTruck(Unit,selected:true) ||
                        Flag && !game.CurrentDelivery(Source,Site,Target)) result.Error=Stale;
                    else result.Error=game.AssignSupply(Unit,Source,Site,Target);
                    break;
                case Request.Detach: game.CancelSupply(Unit); break;
                case Request.StartArmies: game.StartArmies((BattleStart)Value); break;
                case Request.Concede: game.Concede(side); break;
                case Request.Place:
                    result.Error=game.Place(MatchRules.SideAt(Ticket/MatchRules.FactionCount),(Faction)(Ticket%MatchRules.FactionCount),
                        Profile.Orders[Value],Point);
                    break;
                case Request.Restage: result.Error=game.Restage(game.people[game.RosterSlot(Value)].Team,Point); break;
                case Request.TakeAway: result.Error=game.TakeAway(game.people[game.RosterSlot(Value)].Team); break;
                default: throw new InvalidDataException();
            }
            if (result.Ok && Unit?.Stats.Helicopter==true && Kind is Request.Move or Request.Hold or Request.Unload or Request.DropOff)
                game.ForgetLegs(Unit);
            if (result.Ok && Kind is not (Request.Assault or Request.Posture or Request.Tempo or Request.StayLow or Request.Suppress or Request.Fetch) &&
                (Unit!=null || Teams!=null))
            {
                game.LeaveAssault(Unit);
                if (Teams!=null) foreach (var g in Teams) game.LeaveAssault(g);
            }
            return result;
        }

        // Army rosters reuse indices. Tag references with the owner's
        // side so even a changed order header cannot redirect one to its twin.
        static int Reference(int index,int side)
        {
            if (index<0) throw new InvalidDataException();
            return checked(index*4+MatchRules.IndexOf(side));
        }

        static int UnitId(Group g) => g==null ? -1 : Reference(g.Id,g.Side);
        static int SiteId(Skirmish game,Site s) => s==null ? -1 : Reference(game.Of(s.Side).Sites.IndexOf(s),s.Side);

        static T Item<T>(Wire w,T item,int id,IReadOnlyList<T> list,int side=0) where T:class
        {
            id=w.Int(id);
            if (!w.Reading) return item;
            if (id==-1) return null;
            if (side!=0)
            {
                Wire.Check((id&3)==MatchRules.IndexOf(side));
                id>>=2;
            }
            Wire.Check((uint)id<list.Count);
            return list[id];
        }

        static Vector2 Place(Wire w,FieldSize size,Vector2 point)
        {
            point=w.Point(point);
            Wire.Check(!w.Reading || point.sqrMagnitude<=16f*size.Width*size.Width);
            return point;
        }

        // Writes this order, or reads one that this battle can carry out.
        internal static BattleOrder Pass(Wire w,Skirmish game,BattleOrder o=default,bool solo=false)
        {
            int side=o.Side=w.Int(o.Issuer);
            Wire.Check(!w.Reading || PlayerSide(game,side));
            var units=w.Reading ? game.Desk(side).Units : null;
            var sites=w.Reading ? game.Of(side).Sites : null;
            o.Kind=(Request)w.Byte((int)o.Kind);
            o.Unit=Item(w,o.Unit,UnitId(o.Unit),units,side);
            o.Target=Item(w,o.Target,UnitId(o.Target),units,side);
            o.Site=Item(w,o.Site,SiteId(game,o.Site),sites,side);
            o.Source=Item(w,o.Source,SiteId(game,o.Source),sites,side);
            o.House=Item(w,o.House,o.House?.Id ?? -1,game.Structures);
            o.Value=w.Int(o.Value);
            o.Ticket=w.Int(o.Ticket);
            o.Point=Place(w,game.Map.Size,o.Point);
            o.Heading=Place(w,game.Map.Size,o.Heading);
            o.Yaw=w.Float(o.Yaw);
            o.Flag=w.Bit(o.Flag);
            o.Connect=w.Bit(o.Connect);
            int watch=0;
            foreach (var role in Skirmish.WatchRoles)
                if (o.Watch.Has(role)) watch|=1<<(int)role;
            watch=w.Int(watch);
            if (w.Reading)
                foreach (var role in Skirmish.WatchRoles)
                {
                    int bit=1<<(int)role;
                    if ((watch & bit)!=0) o.Watch=o.Watch.With(role,true);
                    watch&=~bit;
                }
            Wire.Check(!w.Reading || watch==0);
            int members=w.Int(o.MemberCount,0,units?.Count ?? 0);
            Wire.Check(!w.Reading || members<=w.Left/sizeof(int));
            if (w.Reading && members>0) o.Teams=new List<Group>(members);
            for (int i=0;i<members;i++)
            {
                var team=w.Reading ? null : o.Teams[i];
                team=Item(w,team,UnitId(team),units,side);
                if (!w.Reading) continue;
                Wire.Check(team!=null && !o.Teams.Contains(team));
                o.Teams.Add(team);
            }
            int count=w.Int(o.Path?.Count ?? 0,0);
            Wire.Check(solo || count<=1024);
            Wire.Check(!w.Reading || w.Left==(long)count*8);
            if (w.Reading && count>0) o.Path=new List<Vector2>(count);
            for (int i=0;i<count;i++)
            {
                var point=Place(w,game.Map.Size,w.Reading ? default : o.Path[i]);
                if (w.Reading) o.Path.Add(point);
            }
            Wire.Check(!w.Reading || (o.Kind is not (Request.StartArmies or Request.Concede) || solo) && o.Valid(game));
            return o;
        }

        readonly bool Valid(Skirmish game)
        {
            if (ForArrival) return ValidArrival;
            if (!(Mathf.Abs(Yaw)<100000) || (Kind!=Request.Commission && Kind!=Request.Occupy && Kind!=Request.DropOff && Path!=null)) return false;
            switch (Kind)
            {
                case Request.ControlGun:
                    static bool Axis(float x) => x is -1 or 0 or 1;
                    if (!Skirmish.HasCrewGun(Unit) || MemberCount!=0 || Target!=null || Site!=null || Source!=null || House!=null) return false;
                    if (Connect) return Ticket==0 && Yaw==0 && !Flag && Heading==default && Point==default && Value==0;
                    if (!game.Map.Size.Inside(Point)) return false;
                    // Only the pilot flies it.
                    if (Unit.Stats.Helicopter && Heading!=default) return false;
                    if (DriveToPoint) return !Flag && Value==-1 && Heading==default && Yaw==0;
                    return (Ticket==0 || TriggerReleased && Yaw==0) && Value>=-1 && (Yaw==0 || Flag && Yaw>0) && Axis(Heading.x) && Axis(Heading.y);
                case Request.Mission: return Unit!=null && Profile.Indirect(Unit.Role) && (!Flag || Unit.Stats.CanScreen);
                case Request.Field: return Unit!=null && Skirmish.FieldJob.Of((FieldOp)Value)!=null && Ticket>=0 &&
                    game.Map.Size.Inside(Point) && MemberCount==0 && NoTargetOrFlags;
                case Request.Patrol: case Request.DroneStrike:
                    return Unit?.Stats.PilotsDrone==true && Ticket>=0 && (Kind==Request.Patrol || Value>=0);
                case Request.StayLow:
                    return Unit==null && MemberCount>0 && Teams.TrueForAll(static g=>g.Stats.Helicopter) &&
                        NoTargetOrFlags && Value==0 && Ticket==0 && Point==default;
                case Request.Tempo: case Request.Withdraw:
                    if (!NoTargetOrFlags || Ticket!=0 || Point!=default) return false;
                    return Kind==Request.Tempo ? Unit==null && InfantrySelection && Value>=0 && Value<=(int)Tempo.Quiet :
                        Unit!=null && MemberCount==0 && Value==0;
                case Request.Move: return Unit!=null && Value>=0 && Value<=game.Sections(Unit.Side).Count;
                case Request.Hold: case Request.Detach: return Unit!=null;
                case Request.ForceTarget: return MemberCount>0 && Value>=0;
                case Request.HoldFire: case Request.FireAtWill: return MemberCount>0;
                case Request.ToggleWeapon: return Unit?.Vehicle?.HasWeapon(Value)==true && MemberCount==0 &&
                    Ticket==0 && Point==default && NoTargetOrFlags;
                case Request.Posture: return Unit!=null && Value>=-1 && Value<=(int)Stance.Prone;
                case Request.Board: return Unit?.Stats.Human==true && Target?.Stats.Seats>0 && MemberCount==0;
                case Request.Fetch: return Unit==null && MemberCount>0 && Target?.Stats.Human==true && Value>=-1 && Value<Target.Reports.Length &&
                    Site==null && Source==null && House==null && !Flag && !Connect && Yaw==0 && Ticket==0 && Point==default && Heading==default;
                case Request.Unload: return Unit?.Stats.Seats>0 && Target==null && MemberCount==0;
                case Request.DropOff: return Unit?.Stats.Seats>0 && InfantrySelection && game.Map.Size.Inside(Point) &&
                    (House==null ? game.Map.Size.Inside(Heading) : Heading==default) &&
                    (Path==null || House==null && Heading==default && Path.Count==MemberCount &&
                        Path.TrueForAll(p=>game.Map.Size.Inside(p))) &&
                    Target==null && Site==null && Source==null && Ticket==0 && (Value==0 || Value==1 && !Unit.Stats.Helicopter) && !Connect && Yaw==0;
                case Request.Fly: return Unit?.Stats.Helicopter==true && (uint)Value<=(uint)FlightAct.Attack && (Target!=null)==(Value==(int)FlightAct.Pickup) &&
                    Target?.Stats.Human!=false && game.Map.Size.Inside(Point) && (House==null ? game.Map.Size.Inside(Heading) : Heading==default) &&
                    MemberCount==0 && Site==null && Source==null && (Value==(int)FlightAct.Attack ? Ticket>=0 : Ticket==0) && !Flag && Yaw==0;
                case Request.DropStop: return Unit?.Stats.Helicopter==true && Value>=0 && game.Map.Size.Inside(Point) &&
                    MemberCount==0 && NoTargetOrFlags && Ticket==0;
                case Request.Garrison: return House!=null && Unit!=null;
                case Request.Assault: return MemberCount>0 && (House==null ? game.Map.Size.Inside(Point) : Point==default);
                case Request.Man: return House!=null ? Unit==null : Unit!=null && game.Map.Size.Inside(Point) &&
                    MemberCount==0 && NoTargetOrFlags && Ticket==0 && Value==0;
                case Request.Fortify: return House!=null;
                case Request.TakeDown: return (House!=null ^ Site!=null) && Unit==null && Target==null && Source==null &&
                    MemberCount==0 && Ticket==0 && Value==0 && Point==default && Heading==default && Yaw==0 && !Flag && !Connect;
                case Request.Help: return Ticket>0 && MemberCount>0;
                case Request.Occupy: return Path!=null && MemberCount>0;
                case Request.Convert: return House!=null && (uint)Value<Blueprint.Catalog.Length && Blueprint.Of((Works)Value).CanRefit;
                case Request.Commission:
                    if ((uint)Value>=Blueprint.Catalog.Length) return false;
                    var plan=Blueprint.Of((Works)Value);
                    if (Flag) return plan.Pad && !Connect && Path==null && (uint)Ticket<Profile.Orders.Length &&
                        Profile.Orders[Ticket].Helicopter && game.Of(Side).Offers(Profile.Orders[Ticket]);
                    if (plan.Type==Works.Trench ? (uint)Shape>(uint)TrenchShape.Straight :
                        Shape is not (TrenchShape.Drawn or TrenchShape.Zigzag)) return false;
                    return plan.Placeable && (Connect ? !plan.Line && Path?.Count>=2 :
                        plan.Line ? Path?.Count>=2 : Path==null);
                case Request.HireRunner: return Site is { Plan: { Ring:true } } && Unit==null && MemberCount==0;
                case Request.PostTeam: return Site!=null && Skirmish.IsWatchRole((Role)Value);
                case Request.Medic: return Site!=null;
                case Request.Care: return Unit!=null && Site!=null;
                case Request.Base: case Request.Priority: return (uint)Value<game.Of(Side).Sites.Count;
                case Request.Recruit: return (uint)Value<Profile.Orders.Length && game.Of(Side).Offers(Profile.Orders[Value]);
                case Request.Assign: case Request.Deliver:
                    return (Kind==Request.Deliver || Unit!=null && Source!=null) && (Target!=null ^ Site!=null);
                case Request.CallAir: return Ticket>=0;
                case Request.RecallAir: return Ticket>0;
                case Request.Strike: return Ticket>0 && Value>=0;
                case Request.Concede: return !game.Rules.Contest.Sandbox && game.Winner==0 && NoTargetOrFlags && Unit==null &&
                    MemberCount==0 && Ticket==0 && Value==0 && Point==default;
                case Request.StartArmies: return game.Ticks==0 && Issuer==1 && NoTargetOrFlags && Unit==null && MemberCount==0 &&
                    Ticket==0 && Point==default && (BattleStart)Value is BattleStart.Storm or BattleStart.Helicopters or BattleStart.Artillery or BattleStart.LastStand;
                case Request.Place: return game.Rules.Contest.Sandbox && NoTargetOrFlags && Unit==null && MemberCount==0 && game.Map.Size.Inside(Point) &&
                    (uint)Ticket<game.Rules.TeamCount*MatchRules.FactionCount && (uint)Value<Profile.Orders.Length &&
                    !Profile.Orders[Value].Attached && Profile.Orders[Value].Serves((Faction)(Ticket%MatchRules.FactionCount));
                case Request.Restage: case Request.TakeAway:
                    return game.Rules.Contest.Sandbox && NoTargetOrFlags && Ticket==0 && Unit==null && MemberCount==0 &&
                        (uint)game.RosterSlot(Value)<game.people.Count && (Kind==Request.Restage ? game.Map.Size.Inside(Point) : Point==default);
                default: return Kind<=Request.Detach;
            }
        }
    }
}
