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
        Commission, Convert, Fortify, Help, CancelWork, Watch, PostTeam, Runner,
        Medic, Care, Base, NextBase, Rally, ClearRally, Recruit, Fleet, Refund,
        Priority, Deliver, Assign, PauseRoute, Detach, Study, RemoveStudy, ClearStudies,
        Auto, Resume, CancelStudy, RingBell, BookAid
    }

    internal struct Receipt
    {
        internal string Error;
        internal bool Ok => Error==null;
        internal bool Pending, Linked;
        internal bool? Suppressing;
        internal SupplyLine Line;
    }

    internal struct BattleOrder
    {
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

        internal BattleOrder(Request kind, Group unit=null, int value=0, bool flag=false) : this()
        {
            Kind=kind;
            Unit=unit;
            Value=value;
            Flag=flag;
        }

        // Only the host sequences these. A queue slot, unlike a company group
        // or site, can refer to a different item by the time an order arrives.
        internal Receipt Apply(Skirmish game)
        {
            var result=new Receipt();
            const string stale="Order expired / selection changed";
            Assignment work=null;
            if (Kind is Request.Watch or Request.CancelWork or Request.Help)
            {
                foreach (var item in game.WorksInProgress)
                    if (item.Ticket==Ticket) { work=item; break; }
                if (work==null) return new Receipt { Error=stale };
            }

            bool accepted=true;
            switch (Kind)
            {
                case Request.RingBell: result.Error=game.RingBell(Value,Flag); break;
                case Request.BookAid: result.Error=game.BookAid(Value,Ticket); break;
                case Request.Move: accepted=game.Move(Unit,Point,Flag,Heading); break;
                case Request.Hold: game.Stop(Unit); break;
                case Request.Posture: accepted=game.SetPosture(Unit,Value<0 ? null : (Stance)Value); break;
                case Request.Suppress: result.Suppressing=game.ToggleSuppression(Teams); accepted=result.Suppressing!=null; break;
                case Request.Mission: result.Error=game.FireMission(Unit,Point); break;
                case Request.Garrison: accepted=game.Garrison(Unit,House); break;
                case Request.Occupy: accepted=game.OccupyTrench(Teams,Path,Flag); break;
                case Request.Man: result.Error=game.Man(House); break;
                case Request.Commission:
                    var type=(Works)Value;
                    if (type==Works.Outpost && game.WatchError(Watch) is string reason)
                        return new Receipt { Error=reason };
                    int first=game.WorksInProgress.Count;
                    result.Error=Connect
                        ? game.PlaceConnected(type,Point,Yaw,Teams,Flag,Path,out result.Linked)
                        : game.Commission(type,Point,Path,Yaw,Teams,Flag);
                    if (result.Ok && type==Works.Outpost) game.SetWatch(game.WorksInProgress[first],Watch);
                    break;
                case Request.Convert: result.Error=game.Adapt(House,(Works)Value,Teams,Flag); break;
                case Request.Fortify: result.Error=game.Fortify(House,Unit,Teams); break;
                case Request.Help: accepted=game.Help(work,Teams,Flag); break;
                case Request.CancelWork: game.Cancel(work); break;
                case Request.Watch: result.Error=game.SetWatch(work,Watch); break;
                case Request.PostTeam: result.Error=game.SetPostRequest(Site,(Role)Value,Flag); break;
                case Request.Runner:
                    result.Error=Value==2 ? game.ToggleRunner(Site) : Value==0 ? game.RecallRunners(Site) : game.SendRunner(Site);
                    break;
                case Request.Medic: result.Error=game.SetMedbayRequest(Site,Flag); break;
                case Request.Care: result.Error=game.SendToCare(Unit,Site); break;
                case Request.Base: game.SetBase(Value); break;
                case Request.NextBase: game.CycleBase(); break;
                case Request.Rally: accepted=game.SetRally(Point); break;
                case Request.ClearRally: game.ClearRally(); break;
                case Request.Recruit: result.Error=game.Enqueue(Profile.Orders[Value],Site); break;
                case Request.Fleet: result.Error=game.Enqueue(Role.Hauler,true); break;
                case Request.Refund:
                    var queue=game.Company.Queue;
                    if ((uint)Value>=queue.Count || queue[Value].Ticket!=Ticket) result.Error=stale;
                    else game.CancelProduction(Value);
                    break;
                case Request.Priority: game.CyclePriority(Value); break;
                case Request.Deliver: result.Error=game.SendTruck(Site,Target,Unit,out result.Line); break;
                case Request.Assign: result.Error=game.AssignSupply(Unit,Source,Site,Target); break;
                case Request.PauseRoute: game.PauseSupply(Unit,Flag); break;
                case Request.Detach: game.CancelSupply(Unit); break;
                case Request.Study: result.Error=game.PlanResearch((Tech)Value); break;
                case Request.RemoveStudy: result.Error=game.RemoveStudy((Tech)Value); break;
                case Request.ClearStudies: result.Error=game.ClearStudies(); break;
                case Request.Auto: result.Error=game.SetAutoResearch(Flag); break;
                case Request.Resume: result.Error=game.ResumeStudies(); break;
                case Request.CancelStudy:
                    result.Error=game.Company.ActiveStudy?.Id==(Tech)Value ? game.CancelResearch() : stale;
                    break;
                default: throw new InvalidDataException();
            }
            if (!accepted) result.Error="Order refused";
            return result;
        }

        internal void Write(BinaryWriter w,Skirmish game)
        {
            w.Write((byte)Kind);
            w.Write(Unit?.Id ?? -1);
            w.Write(Target?.Id ?? -1);
            w.Write(Site==null ? -1 : game.Sites.IndexOf(Site));
            w.Write(Source==null ? -1 : game.Sites.IndexOf(Source));
            w.Write(House?.Id ?? -1);
            w.Write(Value);
            w.Write(Ticket);
            w.Write(Point.x); w.Write(Point.y);
            w.Write(Heading.x); w.Write(Heading.y);
            w.Write(Yaw);
            w.Write(Flag); w.Write(Connect);
            int watch=0;
            foreach (var role in Skirmish.WatchRoles)
                if (Watch.Has(role)) watch|=1<<(int)role;
            w.Write(watch);
            w.Write(Teams?.Count ?? 0);
            if (Teams!=null) foreach (var g in Teams) w.Write(g.Id);
            w.Write(Path?.Count ?? 0);
            if (Path!=null) foreach (var p in Path) { w.Write(p.x); w.Write(p.y); }
        }

        static T At<T>(IReadOnlyList<T> list,int id) where T:class
        {
            if (id==-1) return null;
            if ((uint)id>=list.Count) throw new InvalidDataException();
            return list[id];
        }

        static Vector2 ReadPoint(BinaryReader r)
        {
            var point=new Vector2(r.ReadSingle(),r.ReadSingle());
            if (!(point.sqrMagnitude<=16*Battlefield.Width*Battlefield.Width)) throw new InvalidDataException();
            return point;
        }

        internal static BattleOrder Read(BinaryReader r,Skirmish game)
        {
            var order=new BattleOrder((Request)r.ReadByte())
            {
                Unit=At(game.Groups,r.ReadInt32()), Target=At(game.Groups,r.ReadInt32()),
                Site=At(game.Sites,r.ReadInt32()), Source=At(game.Sites,r.ReadInt32()),
                House=At(game.Structures,r.ReadInt32()), Value=r.ReadInt32(), Ticket=r.ReadInt32(),
                Point=ReadPoint(r), Heading=ReadPoint(r), Yaw=r.ReadSingle(), Flag=r.ReadBoolean(), Connect=r.ReadBoolean()
            };
            int watch=r.ReadInt32();
            foreach (var role in Skirmish.WatchRoles)
                if ((watch & (1<<(int)role))!=0) order.Watch=order.Watch.With(role,true);
            int members=r.ReadInt32();
            if ((uint)members>game.Groups.Count) throw new InvalidDataException();
            order.Teams=new List<Group>(members);
            for (int i=0;i<members;i++)
            {
                var g=At(game.Groups,r.ReadInt32());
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
                case Request.Move: case Request.Hold: case Request.Mission:
                case Request.Detach: case Request.PauseRoute: return Unit!=null;
                case Request.Posture: return Unit!=null && Value>=-1 && Value<=(int)Stance.Prone;
                case Request.Garrison: case Request.Fortify: return House!=null && Unit!=null;
                case Request.Man: return House!=null;
                case Request.Occupy: return Path!=null && Teams.Count>0;
                case Request.Convert: return House!=null && (uint)Value<Blueprint.Catalog.Length && Blueprint.Of((Works)Value).Adaptable;
                case Request.Commission:
                    if ((uint)Value>=Blueprint.Catalog.Length) return false;
                    var plan=Blueprint.Of((Works)Value);
                    return plan.Placeable && (Connect ? !plan.Line && Path?.Count>=2 :
                        plan.Line ? Path?.Count>=2 : Path==null);
                case Request.PostTeam: return Site!=null && System.Array.IndexOf(Skirmish.WatchRoles,(Role)Value)>=0;
                case Request.Runner: return Site!=null && (uint)Value<=2;
                case Request.Medic: return Site!=null;
                case Request.Care: return Unit!=null && Site!=null;
                case Request.Base: case Request.Priority: return (uint)Value<game.Sites.Count;
                case Request.RingBell: return game.Rules.FreeTowns && (uint)Value<game.Towns.Count;
                case Request.BookAid: return game.Rules.FreeTowns && Ticket>0 && (Value==-1 ||
                    (uint)Value<DistrictAid.All.Length && DistrictAid.All[Value].Available(game.Map.Layout));
                case Request.Recruit: return (uint)Value<Profile.Orders.Length && game.Company.Offers(Profile.Orders[Value]);
                case Request.Assign: return Unit!=null && Source!=null && (Target!=null ^ Site!=null);
                case Request.Deliver: return Target!=null ^ Site!=null;
                case Request.Study: case Request.RemoveStudy: case Request.CancelStudy: return (uint)Value<ResearchNode.Tree.Length;
                default: return Kind<=Request.CancelStudy;
            }
        }
    }
}
