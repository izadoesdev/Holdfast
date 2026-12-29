// Run on a synced farm via Tools/lead-crash.sh. For a trace append 0 <last tick> verbose
// to suite/run.sh <root> <out> <seed> <ticks>. Each seed runs in a fresh process.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Siltline;

class PlayerHunt
{
    readonly Dictionary<string,int> totals=new();
    readonly Queue<string> recent=new();
    readonly Dictionary<int,int> last=new();
    readonly Dictionary<int,int> buildings=new();
    readonly Request[] kinds=(Request[])Enum.GetValues(typeof(Request));
    readonly FieldOp[] fields=(FieldOp[])Enum.GetValues(typeof(FieldOp));
    Skirmish game;
    Force f=>game.Own;
    System.Random rng;
    string where="start",scenario;
    bool trace;
    int attempts,accepted,previews,mutation,sequence,opseq,commission;
    int n(int x)=>rng.Next(x);
    bool coin=>n(2)==0;
    T Pick<T>(IReadOnlyList<T> list)=>list.Count==0?default:list[n(list.Count)];
    void Count(string s)=>totals[s]=totals.TryGetValue(s,out var k)?k+1:1;
    void Remember(string s)
    {
        if(trace) Console.WriteLine(s);
        recent.Enqueue(s);
        if(recent.Count>12) recent.Dequeue();
    }
    static string XY(Vector2 p)=>p.x.ToString("R")+","+p.y.ToString("R");
    void Preview(string label,System.Action action)
    {
        var prev=where;
        where="preview "+label+" "+prev;
        uint a=game.LanFingerprint();
        action();
        uint b=game.LanFingerprint();
        ++previews;
        Count("?"+label);
        if(a!=b) {
            if(mutation++==0 || !totals.ContainsKey("!"+label))
                Console.WriteLine($"MUTATE {scenario} t={game.Ticks} {where} {a:x8}->{b:x8}\n{Environment.StackTrace}");
            Count("!"+label);
        }
        where=prev;
    }
    void Send(BattleOrder o,string note)
    {
        var name=o.Kind==Request.Field?"Field."+((FieldOp)o.Value):o.Kind.ToString();
        where=$"{name} t={game.Ticks} {note} u={o.Unit?.Id} target={o.Target?.Id} team={string.Join(",",o.Teams?.Select(g=>g.Id)??Enumerable.Empty<int>())} house={o.House?.Id} at={XY(o.Point)} v={o.Value} ticket={o.Ticket} flag={o.Flag}";
        if(commit!=null)o.Side=game.Viewer;
        var wire=new Wire();
        BattleOrder.Pass(wire,game,o);
        byte[] bytes=wire.Bytes.ToArray();
        bool opening=o.Kind==Request.StartArmies;
        var packet=BattleOrder.Pass(wire.Read(bytes),game,solo:opening);
        ++attempts;
        Count(name);
        if(commit!=null){
            if(game.Viewer==1)commit(bytes);
            else pending.Enqueue((game.Ticks+1+n(60),bytes));
            Remember($"seat {game.Viewer} "+where);
            return;
        }
        bool network=!opening && coin;
        where=(network?"lan ":"local ")+where;
        if(stress && !opening && n(4)==0)pending.Enqueue((game.Ticks+n(21),bytes));
        var answer=(network?packet:o).Apply(game);
        Count(":"+note);
        if(answer.Ok){ ++accepted; Count("~"+note); Count("+"+name); }
        Remember(where+" -> "+(answer.Error??"OK"));
        if(trace) Console.WriteLine($"PACKET {game.Ticks} {Convert.ToBase64String(bytes)}");
    }
    Group[] units,foot,rider,trucks;
    void Selection()
    {
        units=game.OwnGroups.Where(u=>u.Ready).ToArray();
        foot=units.Where(u=>u.Stats.Human).ToArray();
        trucks=units.Where(u=>u.Stats.Seats>0).ToArray();
        rider=foot.Where(u=>u.Riding!=null).ToArray();
    }
    Vector2 Near(Vector2 p,int d=28)=>game.Map.Size.Clamp(p+new Vector2(n(2*d+1)-d,n(2*d+1)-d));
    void Issue(Request k,Group focus=null,string reason="random",FieldOp? wanted=null,Structure host=null)
    {
        where=$"select {k} {reason}";
        var u=focus??Pick(units);
        if(u==null)return;
        var man=u.Stats.Human?u:Pick(foot);
        var site=Pick(f.Sites);
        var t=Pick(trucks);
        var at=Near(u.Position);
        var house=host??game.Structures.Where(h=>h.Holdable).OrderBy(h=>(h.Center-at).sqrMagnitude).FirstOrDefault();
        var contact=Pick(game.OwnDesk.Contacts.Values.ToArray());
        var key=contact.Key;
        if(n(5)==0)at=game.Map.Size.Clamp(new Vector2(n(game.Map.Size.Width),n(game.Map.Size.Height)),0);
        else if(house!=null && coin)at=house.Center;
        else if(game.OwnDesk.Contacts.Count>0 && coin) at=game.Map.Size.Clamp(contact.Position);
        Vector2 heading=(at-u.Position).normalized;
        var teams=new List<Group>{u};
        if(n(3)==0)foreach(var a in units.OrderBy(a=>(a.Position-u.Position).sqrMagnitude).Take(3))
            if(a!=u && a.Stats.Human==u.Stats.Human)teams.Add(a);
        var order=new BattleOrder(k);
        where=$"{reason} {k} {u.Role}#{u.Id} h={house?.Id} at={XY(at)}";
        switch(k)
        {
            case Request.Move:
                if(teams.Count>1)Preview("Move",()=>game.MovePlaces(teams,at,heading,new List<MovePlace>()));
                order=new(k,u,flag:coin){Point=at,Heading=coin?heading:default};break;
        case Request.TakeDown: if (house!=null) order.House=house; else if (site!=null) order.Site=site; else return; break;
            case Request.Hold:order=new(k,u);break;
            case Request.Posture:order=new(k,man??u,n(4)-1);break;
            case Request.Suppress:case Request.HoldFire:case Request.FireAtWill:case Request.ForceTarget:
                order=new(k,value:k==Request.ForceTarget?Math.Max(0,key):0,flag:k==Request.HoldFire && coin){Teams=teams};break;
            case Request.Tempo:
                if(man==null)return;
                order=new(k,value:n(3)){Teams=teams.Where(a=>a.Stats.Human).DefaultIfEmpty(man).ToList()};break;
            case Request.Fetch:
                int Down(Group g){ for(int i=0;i<g.Reports.Length;i++) if(g.Reports[i].Condition is Condition.Injured or Condition.Unable) return i; return -1; }
                var hurt=Pick(units.Where(a=>a.Stats.Human && Down(a)>=0).ToArray());
                if(man==null || hurt==null)return;
                order=new(k,value:coin?-1:Down(hurt)){Teams=teams.Where(a=>a.Stats.Human).DefaultIfEmpty(man).ToList(),Target=hurt};break;
            case Request.Withdraw:if(man==null)return;order=new(k,man);break;
            case Request.ToggleWeapon:
                var vehicle=Pick(units.Where(a=>a.Vehicle!=null).ToArray());
                if(vehicle==null)return;
                var weapons=Enum.GetValues(typeof(VehicleMount)).Cast<VehicleMount>().Where(m=>vehicle.Vehicle.HasWeapon((int)m)).ToArray();
                if(weapons.Length==0)return;
                order=BattleOrder.ToggleWeapon(vehicle,Pick(weapons));break;
            case Request.Mission:
                var battery=Pick(units.Where(a=>Profile.Indirect(a.Role)).ToArray());if(battery==null)return;
                Preview("Mission",()=>game.MissionError(battery,at));
                order=new(k,battery,flag:battery.Stats.CanScreen&&coin){Point=at};break;
            case Request.Board:
                if(man==null || t==null)return;
                t=trucks.OrderBy(a=>(a.Position-man.Position).sqrMagnitude).FirstOrDefault(a=>game.BoardError(man,a)==null)??t;
                Preview("Board",()=>game.BoardError(man,t));order=new(k,man){Target=t};break;
            case Request.Unload:
                t=focus?.Riding??Pick(rider)?.Riding??t;if(t==null)return;order=new(k,t);break;
            case Request.DropOff:
                var passenger=focus?.Riding!=null?focus:Pick(rider)??man;
                if(passenger==null)return;t=passenger.Riding==null?t:game.DropCarrier(new List<Group>{passenger});if(t==null)return;
                var dest=coin?house:null;
                order=new(k,t,flag:coin){Teams=new(){passenger},Point=game.Map.Size.Clamp(dest?.Door??at),Heading=dest==null?Near(at):default,House=dest};break;
            case Request.Garrison:if(man==null||house==null)return;order=new(k,man){House=house};break;
            case Request.Assault:
                if(man==null||house==null)return;
                teams=foot.OrderBy(a=>(a.Position-man.Position).sqrMagnitude).Take(4).ToList();
                IStrongpoint target=game.TrenchAt(at)??(IStrongpoint)house;
                Preview("Assault",()=>game.PlanAssault(teams,target,new AssaultPlan()));
                order=BattleOrder.Attack(teams,target);break;
            case Request.Occupy:
                if(man==null)return;
                var posts=Pick(game.OwnGroups.Where(a=>a.TrenchPosts?.Length>0).ToArray())?.TrenchPosts;
                var point=posts==null?at:Pick(posts);
                var places=new List<Vector2>();teams=new(){man};
                Preview("Occupy",()=>game.PlanOccupation(teams,point,places));
                if(places.Count==0)places.Add(point);
                order=new(k,flag:coin){Teams=teams,Path=places,Heading=heading};break;
            case Request.Man:if(house==null)return;order.House=house;break;
            case Request.Fortify:if(house==null)return;Preview("Fortify",()=>game.RefitError(house,Works.Fortify));order.House=house;order.Teams=teams;break;
            case Request.Convert:
                if(house==null)return;
                var convert=Pick(Blueprint.Catalog.Where(b=>b.CanRefit).ToArray()).Type;
                Preview("Convert",()=>game.RefitError(house,convert));order=new(k,value:(int)convert){House=house,Teams=teams};break;
            case Request.Commission:
                var plans=Blueprint.Catalog.Where(b=>b.Placeable).ToArray();
                var plan=plans[commission++%plans.Length];
                var p=Near(coin?u.Position:f.Yard,55);var end=Near(p,16);
                var sap=plan.Type==Works.Trench && man!=null && coin;
                order=new(k,value:(int)plan.Type){Point=p,Teams=sap?new(){man}:coin?teams:null,Watch=plan.Type==Works.Outpost?PostRoster.Infantry:default};
                if(plan.Line)order.Path=new(){p,end};
                if(stress && plan.Type==Works.Trench){
                    var shape=(TrenchShape)n(4);
                    order.Shape=shape;
                    var path=order.Path;
                    Preview("Trench."+shape,()=>game.PlanLine(f,Works.Trench,path,out _,out _,out _,new(),shape:shape));
                }
                if(stress && plan.Type is Works.ForwardBase or Works.Outpost){
                    var access=new List<Vector2>();int length=0;
                    Preview("Access",()=>length=game.PreviewAccess(plan.Type,p,0,access,out _,out _));
                    if(length>0 && access.Count>=2){order.Connect=true;order.Path=access;Count("@connected");}
                }
                Preview("Build."+plan.Type,()=>game.CheckWork(plan.Type,p,end));
                break;
            case Request.Help:case Request.Watch:case Request.CancelWork:
                var job=Pick(f.Works.Where(j=>k!=Request.Watch||j.Type==Works.Outpost).ToArray());
                if(k==Request.Help && job!=null)Preview("Help",()=>game.HelpError(job,teams));
                order.Ticket=job?.Ticket??1;
                if(k==Request.Watch){order.Flag=coin;order.Watch=PostRoster.Infantry;}
                if(k==Request.Help)order.Teams=teams;break;
            case Request.HireRunner:case Request.PostTeam:
                var post=f.Sites.FirstOrDefault(a=>a.Type==Works.Outpost);
                if(k==Request.HireRunner&&post==null)return;
                order.Site=post??site; if(k==Request.PostTeam){order.Value=(int)Pick(Skirmish.WatchRoles);order.Flag=coin;}break;
            case Request.Medic:case Request.Care:
                order.Site=f.Sites.FirstOrDefault(a=>a.Type==Works.Clinic)??site;
                if(k==Request.Care)order.Unit=man??u;else order.Flag=coin;break;
            case Request.Base:case Request.Priority: order.Value=f.Sites.IndexOf(site);order.Flag=k==Request.Priority&&coin;break;
            case Request.Rally:Preview("Rally",()=>game.RallyError(at));order.Point=at;break;
            case Request.ClearRally:break;
            case Request.Recruit:
                var model=Pick(Profile.Orders.Where(a=>f.Offers(a)).ToArray());
                if(model==null)return;
                Preview("Recruit",()=>game.CheckRecruit(f,model,false,null,out _));
                order=BattleOrder.Recruit(model,null,mounted:model.Family==Role.IFV&&f.RecruitOffer(Role.IFV).mounted);break;
            case Request.Fleet:Preview("Fleet",()=>game.CheckRecruit(game.Own,Role.Hauler,true,null,out _));break;
            case Request.Refund:order.Ticket=f.Queue.Count>0?f.Queue[n(f.Queue.Count)].Ticket:1;break;
            case Request.Deliver:case Request.Assign:case Request.Detach:
                var truck=Pick(units.Where(a=>a.Role==Role.Hauler || a.Supply!=null).ToArray());
                if(truck==null&&k!=Request.Deliver)return;
                order=new(k,truck);
                if(k==Request.Detach)break;
                if(k==Request.Assign)order.Source=f.Sites[0];
                if(coin)order.Target=u;else order.Site=site;break;
            case Request.CallAir:Preview("CallAir",()=>game.AirStationError(f,at));order.Point=at;order.Ticket=f.Air.Ticket;break;
            case Request.RecallAir:case Request.Strike:
                order.Ticket=Math.Max(1,f.Air.Ticket);
                if(k==Request.Strike){int mark=key>0&&coin?key:game.Map.Size.StrikePointKey(at);Preview("Strike",()=>game.StrikeError(f,mark,out _));order.Value=mark;}break;
            case Request.Patrol:case Request.DroneStrike:
                var drone=units.FirstOrDefault(a=>a.Role==Role.Drone);if(drone==null)return;
                if(k==Request.Patrol){Preview("Patrol",()=>game.PatrolError(drone,at));order=new(k,drone,flag:coin){Point=at,Ticket=drone.Issued};}
                else {Preview("DroneStrike",()=>game.DiveError(drone,key,out _));order=new(k,drone,Math.Max(0,key)){Ticket=drone.DroneLaunch};}break;
            case Request.Field:
                var op=wanted??fields[opseq++%fields.Length];
                if(!game.OffersField(u,op))u=Pick(units.Where(a=>game.OffersField(a,op)).ToArray())??u;
                if(op is FieldOp.Smoke or FieldOp.SuppressArea or FieldOp.Illuminate or FieldOp.Phone || (int)op<=6)at=Near(u.Position,13);
                if(op==FieldOp.SuppressArea && host!=null)at=host.Center;
                if(rich){
                    if(op is FieldOp.Roadblock or FieldOp.Camouflage or FieldOp.Observation or FieldOp.Jam)at=Near(u.Position,4);
                    if(op is FieldOp.Clear or FieldOp.Trigger)at=game.Mines.All.FirstOrDefault(a=>a.Side==game.Viewer && a.Armed && (op==FieldOp.Clear||a.Kind==FieldOp.IED))?.Point??at;
                    if(op is FieldOp.Bridge or FieldOp.Demolish)at=game.Bridges.FirstOrDefault(b=>b.Open==(op==FieldOp.Demolish))?.Center??at;
                    if(op is FieldOp.Repair or FieldOp.Recover)at=units.FirstOrDefault(a=>a.Damaged)?.Position??at;
                    if(op==FieldOp.Salvage)at=game.OwnGroups.FirstOrDefault(a=>a.LostAt>0&&!a.Stats.Human)?.Position??at;
                    if(op==FieldOp.Phone)at=site.Position;
                }
                at=game.Map.Size.Clamp(at);
                var ticket=game.FieldTicket(u,op,at);
                where=$"{reason} {op} {u.Role}#{u.Id} at={XY(at)}";
                Preview("Field."+op,()=>game.FieldOrder(u,op,at,false));
                if(op==FieldOp.Smoke)Preview("SmokePath",()=>game.FieldOrder(u,op,at,false,smoke:new()));
                order=new(k,u,(int)op){Point=at,Ticket=ticket};break;
            case Request.Fly:
                var craft=Pick(units.Where(a=>a.Stats.Helicopter).ToArray());if(craft==null)return;
                var called=n(3)==0?null:Pick(foot);
                Vector2? out_=n(3)==0?game.Map.Size.Clamp(Near(at,20)):null;
                bool later=n(3)==0;FlightChoice choice=null;
                FlightAct? act=Pick(new FlightAct?[]{null,null,null,FlightAct.Land,FlightAct.Circle,FlightAct.Return,FlightAct.Attack});
                Sighting? spotted=game.OwnDesk.Contacts.Count>0 && (act==FlightAct.Attack || n(4)==0)?contact:null;
                Preview("Fly",()=>choice=game.ChooseFlight(craft,at,called,coin?house:null,out_,act,later,spotted));
                if(choice==null||choice.Refusal!=null)return;
                order=BattleOrder.Fly(choice);Count("@fly."+choice.Act);break;
            case Request.DropStop:
                var busy=Pick(units.Where(a=>a.Stats.Helicopter && game.Stops(a).Count>0).ToArray());if(busy==null)return;
                int stop=n(game.Stops(busy).Count);
                order=BattleOrder.DropStop(busy,stop,game.Stops(busy)[stop]);Count("@dropStop");break;
            case Request.StayLow:
                order.Teams=units.Where(a=>a.Stats.Helicopter).ToList();
                if(order.Teams.Count==0)return;
                Preview("StayLow",()=>order.Teams.TrueForAll(game.StaysLow));
                break;
            case Request.ControlGun:
                var tank=Pick(units.Where(Skirmish.HasCrewGun).ToArray());if(tank==null)return;
                if(n(4)==0){order=new(k,tank){Connect=true};break;}
                if(n(3)==0){order=new(k,tank,-1){Point=game.Map.Size.Clamp(at),Ticket=1};break;}
                if(n(4)==0){order=new(k,tank,-1,true){Point=game.Map.Size.Clamp(at),Yaw=n(3)*2,Heading=tank.Stats.Helicopter?default:new Vector2(n(3)-1,n(3)-1)};break;}
                int aimed=game.OwnDesk.Contacts.Count>0&&coin?key:-1;
                order=new(k,tank,aimed,aimed>=0&&coin){Point=at,Heading=tank.Stats.Helicopter?default:new Vector2(n(3)-1,n(3)-1)};break;
            case Request.StartArmies:return; // Before tick one only.
            case Request.Place:case Request.Restage:case Request.TakeAway:
                if(game.Rules.Contest.Sandbox) Edit(k,coin?1:-1,(Faction)n(MatchRules.FactionCount));
                return;
            default:throw new Exception("Unhandled "+k);
        }
        Send(order,reason);
    }
    void Events(bool allow)
    {
        var sections=game.Sections(1);
        foreach(var a in sections)
        {
            if(a.Id>=game.Groups.Count)continue;
            var u=game.Groups[a.Id]; int state=0;
            if(a.Stats.Human){
                int fit=0;
                foreach(var p in a.People){
                    if(p.Mobile)fit++;
                    if(p.Aboard)state|=1;
                    if(p.Inside && Structure.OnStairs(p))state|=2;
                    if(p.Descent!=null)state|=4;
                    if((p.Inside || stress&&p.Building!=null) && p.Post<0)state|=8;
                    if(p.Health is Condition.Injured or Condition.Unable)state|=16;
                }
                if(fit==1 && a.People.Length>1)state|=32;
                if(a.Garrison!=null)state|=64;
            }else if(!a.People[0].Mobile)state|=128;
            last.TryGetValue(a.Id,out int old);last[a.Id]=state;
            var edge=state&~old;
            if(!allow || edge==0 || game.Ticks<2)continue;
            string why=(edge&4)!=0?"rope":(edge&8)!=0?"window":(edge&2)!=0?"stairs":(edge&128)!=0?"wreck":(edge&32)!=0?"last":(edge&16)!=0?"wound":(edge&1)!=0?"ride":"enter";
            Count("@"+why);
            if(rich && (edge&1)!=0 && (edge&4)==0 && style==0)continue;
            if((edge&4)!=0){Issue(Request.Move,u,"rope");Issue(Request.Unload,u,"rope");continue;}
            if((edge&~(1|16|64))==0&&n(4)!=0)continue;
            Selection();
            if(stress && (edge&10)!=0){
                Issue(Request.Suppress,u,why);
                Issue(Request.Field,u,why,FieldOp.Smoke);
                Issue(Request.Field,u,why,FieldOp.SuppressArea);
                Issue(Request.Posture,u,why);
            }
            Issue((edge&1)!=0?Request.DropOff:(edge&128)!=0?Request.Hold:coin?Request.Field:Request.Move,u,why,FieldOp.SuppressArea);
        }
        foreach(var h in game.Structures){
            int side=h.Collapsed?99:h.Side;
            buildings.TryGetValue(h.Id,out int before);buildings[h.Id]=side;
            if(!allow||game.Ticks<2||before==side||!(before==1||side==1||side==99))continue;
            string why=side==99?"collapse":side==1?"won":"lost";Count("@"+why);
            Selection();
            var team=foot.OrderBy(a=>(a.Position-h.Center).sqrMagnitude).FirstOrDefault();
            if(stress && team!=null){
                Issue(Request.Suppress,team,why);
                Issue(Request.Field,team,why,FieldOp.Smoke,h);
                Issue(Request.Fortify,team,why,null,h);
            }
            Issue(Request.Field,team,why,FieldOp.SuppressArea,h);
            Issue(coin?Request.Garrison:Request.Assault,team,why,null,h);
        }
    }
    bool depart,unload,rich;
    int style;
    bool stress;
    readonly Queue<(int when,byte[] bytes)> pending=new();
    void ReplayPacket(byte[] bytes)
    {
        where="delayed read "+Convert.ToBase64String(bytes);
        var order=BattleOrder.Pass(new Wire().Read(bytes),game);
        var name=order.Kind==Request.Field?"Field."+((FieldOp)order.Value):order.Kind.ToString();
        where=$"deferred {name} t={game.Ticks} unit={order.Unit?.Id} at={XY(order.Point)} packet={Convert.ToBase64String(bytes)}";
        ++attempts;Count(name);Count(":delayed");
        var answer=order.Apply(game);
        if(answer.Ok){++accepted;Count("+"+name);Count("~delayed");}
        Remember(where+" -> "+(answer.Error??"OK"));
    }
    void Opportunities()
    {
        int tick=game.Ticks;
        if(style==0 && f.Personnel>=Blueprint.Of(Works.Helipad).Staff && !f.Sites.Any(x=>x.Type==Works.Helipad) &&
            !f.Works.Any(x=>x.Type==Works.Helipad) && game.BuildError(Works.Helipad)==null && tick%5==0)
        {
            string error=null;
            Vector2? spot=null;
            Preview("Site",()=>spot=game.FindSite(f,Works.Helipad,f.Yard,0));
            if(spot is Vector2 p){
                Preview("Pad",()=>error=game.CheckWork(Works.Helipad,p,p));
                if(error==null) Send(new(Request.Commission,value:(int)Works.Helipad){Point=p},"pad-ready");
            }
        }
        if(style==1 && !game.OwnGroups.Any(a=>a.Ready&&a.Role==Role.Drone)&&f.Personnel>1&&
            !f.Queue.Any(a=>a.Role==Role.Drone)&&game.RecruitError(Role.Drone)==null)
            Send(BattleOrder.Recruit(Profile.Roster[(int)Role.Drone],null),"available");
        if(tick%50!=0)return;
        Selection();
        if(units.Length==0)return;
        foreach(var a in units.Where(a=>a.Damaged)){
            foreach(var op in new[]{FieldOp.Recover,FieldOp.Repair}){
                var b=units.Where(x=>game.OffersField(x,op)).OrderBy(x=>(x.Position-a.Position).sqrMagnitude).FirstOrDefault();
                if(b!=null)Field(b,op,a.Position,"disabled");
            }
        }
        foreach(var p in game.People){
            if(p.Team.Stats.Human||p.Team.Safe||p.Recovered)continue;
            if(p.Team.Side!=1 && (p.Team.Wiped||p.Crew.Disabled)){
                var hand=foot.Where(x=>game.OffersField(x,FieldOp.Capture)).OrderBy(x=>(x.Position-p.Position).sqrMagnitude).FirstOrDefault();
                if(hand!=null && (hand.Position-p.Position).sqrMagnitude<100*100)Field(hand,FieldOp.Capture,p.Position,"abandoned");
            }
            if(p.Team.Wiped){
                var hand=units.Where(x=>game.OffersField(x,FieldOp.Salvage)).OrderBy(x=>(x.Position-p.Position).sqrMagnitude).FirstOrDefault();
                if(hand!=null && (hand.Position-p.Position).sqrMagnitude<100*100)Field(hand,FieldOp.Salvage,p.Position,"wreck");
            }
        }
        if(stress && tick%400==0){
            var line=foot.FirstOrDefault(a=>a.Role==Role.Line);
            var bridge=game.Bridges.Where(b=>b.Open).OrderBy(b=>(b.Center-f.Yard).sqrMagnitude).FirstOrDefault();
            if(line!=null && bridge!=null && line.Ready && !line.Pending){
                if((bridge.Center-line.Position).sqrMagnitude<18*18)Field(line,FieldOp.Demolish,bridge.Center,"crossing");
                else if(tick<=1200)Send(new(Request.Move,line){Point=bridge.Center},"crossing");
            }
            if(units.FirstOrDefault(a=>a.Damaged) is Group damaged && units.FirstOrDefault(a=>a.Role==Role.Mole) is Group helper && !helper.Pending)
                Send(new(Request.Move,helper){Point=Near(damaged.Position,5)},"aid");
        }
        if(tick%200!=0)return;
        foreach(var bridge in game.Bridges.Where(a=>a.Open)){
            var team=foot.Where(a=>game.OffersField(a,FieldOp.Demolish)).OrderBy(a=>(a.Position-bridge.Center).sqrMagnitude).FirstOrDefault();
            if(team!=null && (team.Position-bridge.Center).sqrMagnitude<100*100)Field(team,FieldOp.Demolish,bridge.Center,"crossing");
        }
    }
    void Field(Group unit,FieldOp op,Vector2 at,string reason)
    {
        if(!game.Map.Size.Inside(at))return;
        where=reason+" "+op+"#"+unit.Id+" "+XY(at);
        Preview("Field."+op,()=>game.FieldOrder(unit,op,at,false));
        Send(new(Request.Field,unit,(int)op){Point=at,Ticket=game.FieldTicket(unit,op,at)},reason);
    }
    void Special()
    {
        Selection();
        int tick=game.Ticks;
        if(tick==0)
        {
            if(style==1){
                Send(BattleOrder.Recruit(Profile.Roster[(int)Role.Drone],null),"pilots");
                Send(new(Request.CallAir){Point=game.Map.Size.Center,Ticket=f.Air.Ticket},"flight");
            }
            if(style==2){
                Send(BattleOrder.Recruit(Profile.Roster[(int)Role.Engineer],null),"builders");
                foreach(var g in foot)Issue(Request.Field,g,"opening",(FieldOp)((g.Id+game.Ticks+opseq)%3+(int)FieldOp.Roadblock));
            }
            if(style==3){
                var at=game.Map.Size.Center;
                Send(new(Request.CallAir){Point=at,Ticket=f.Air.Ticket},"flight");
                foreach(var u in foot)Issue(Request.Field,u,"opening",FieldOp.IED);
            }
        }
        if(f.Air.OnStation(tick)&&f.Air.Strike==AirStrike.Ready){
            int key=game.Map.Size.StrikePointKey(f.Air.Station);
            Preview("Strike",()=>game.StrikeError(f,key,out _));
            Send(new(Request.Strike,value:key){Ticket=f.Air.Ticket},"overhead");
        }
        if(f.Sites.FirstOrDefault(s=>s.Type==Works.Helipad && !s.Lost) is Site pad){
            var craft=units.FirstOrDefault(a=>a.Role==Role.BlackHawk);
            if(craft==null){
                if(!f.Queue.Any(a=>a.Role==Role.BlackHawk) && tick%5==0){
                    string error=null;
                    Preview("Helicopter",()=>error=game.RecruitError(Role.BlackHawk,pad));
                    if(error==null)Send(BattleOrder.Recruit(Profile.Roster[(int)Role.BlackHawk],pad),"helicopter");
                }
            }else {
                var team=foot.FirstOrDefault(a=>a.Riding==craft);
                if(!depart && team==null && tick%100==0 && !foot.Any(a=>a.Boarding==craft) && f.Personnel>=6 && game.RecruitError(Role.Line)==null)
                    Send(BattleOrder.Recruit(Profile.Roster[(int)Role.Line],null),"passengers");
                if(team==null&&!depart && !foot.Any(a=>a.Boarding==craft)){
                    var squad=foot.OrderBy(a=>(a.Position-craft.Position).sqrMagnitude).FirstOrDefault(a=>game.BoardError(a,craft)==null);
                    if(squad!=null)Send(new(Request.Board,squad){Target=craft},"takeoff");
                }
                if(team!=null && !depart){
                    depart=true;
                    var at=Vector2.Lerp(craft.Position,game.Map.Size.Center,.45f);
                    Send(new(Request.Move,craft){Point=at},"lift");
                }
                if(depart && !unload && game.Sections(1)[craft.Id].People[0].Airborne && (craft.Position-pad.Position).sqrMagnitude>80*80){
                    Send(new(Request.Unload,craft),"ropes");unload=true;
                }
                if(unload && tick%40==0)Issue(Request.Fly,craft,"flight");
            }
        }
        if(tick%100!=0 || style==0&&!unload)return;
        foreach(var drone in units.Where(g=>g.Role==Role.Drone && g.Scouting)){
            var key=game.OwnDesk.Contacts.Values.FirstOrDefault(c=>game.DroneContact(game.Sections(1)[drone.Id],c.Key)).Key;
            if(key>0)Send(new(Request.DroneStrike,drone,key){Ticket=drone.DroneLaunch},"seen");
            else Send(new(Request.Patrol,drone){Point=Near(game.Map.Size.Center,100),Ticket=drone.Issued},"scout");
        }
        if(foot.Length==0)return;
        if(tick%400==0){
            var h=game.Structures.Where(b=>b.Side==-1&&!b.Collapsed).OrderBy(b=>(b.Center-foot[0].Position).sqrMagnitude).FirstOrDefault();
            if(h!=null)Issue(Request.Assault,foot[0],"occupied",null,h);
            if(game.Mines.All.Any(a=>a.Side==1&&a.Armed&&a.Kind==FieldOp.IED))Issue(Request.Field,foot[0],"marked",FieldOp.Trigger);
        }
    }
    // Separate from the AI battle. The editor's roof, salvage and landing fixtures bring rare
    // transitions forward. Only the fixture supplies damage. All commands go through Send.
    void Transitions(District district,Faction west,Faction east,int seed)
    {
        var layout=Vale.Load(district);
        var c=layout.Size.Center;
        var lot=c+Vector2.up*85;
        Array.Clear(layout.levels,0,layout.levels.Length);
        layout.props=new[]{new Vale.Prop{model="PostOffice",x=lot.x,z=lot.y,yaw=n(360),radius=4,size=1}};
        game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:1000,
            alderFaction:west,thornFaction:east),seed);
        game.StageEncounter(0);
        var h=game.Structures.First(b=>b.RoofAccess);
        Group Card(Section s)=>game.Groups[s.Id];
        var line=game.StageCheck(1,Role.Line,h.Door);
        var beside=game.StageCheck(1,Role.Engineer,h.Door+(h.Door-h.Center).normalized*5);
        var digger=game.StageCheck(1,Role.Mole,h.ToWorld(new Vector2(h.Half.x+6,0)));
        var works=game.StageCheck(1,Role.Engineer,c+Vector2.up*5);
        var scrap=c-Vector2.up*60;
        var wreck=game.StageCheck(1,Role.Hauler,scrap);
        var hand=game.StageCheck(1,Role.Mole,scrap-Vector2.up*8);
        var load=game.StageCheck(1,Role.Tank,hand.Position+Vector2.right*26);
        var road=game.StageCheck(1,Role.Hauler,c-Vector2.right*85);
        var relief=game.StageCheck(1,Role.Hauler,c+new Vector2(-95,-25));
        var standby=game.StageCheck(1,Role.Hauler,c+new Vector2(-85,-50));
        var target=game.StageCheck(1,Role.Tank,c+new Vector2(135,30));
        target.Leader.Ammo=target.Leader.BlastAmmo=0;
        var bus=game.StageCheck(1,Role.Hauler,c+new Vector2(-100,50));
        var air=game.StageCheck(1,Role.BlackHawk,c+new Vector2(100,-55));
        Section Ride(Section vehicle){
            var s=game.StageCheck(1,Role.Line,vehicle.Position+Vector2.right*14);
            Preview("Board",()=>game.BoardError(Card(s),Card(vehicle)));
            Send(new(Request.Board,Card(s)){Target=Card(vehicle)},"load");
            return s;
        }
        var riders=Ride(bus);
        var squad=Ride(air);
        Send(new(Request.Garrison,Card(line)){House=h},"roof");
        Send(new(Request.Move,Card(road)){Point=c+Vector2.right*110},"drive");
        Send(new(Request.Assign,Card(relief)){Source=f.Sites[0],Target=Card(target)},"freight");
        Field(Card(works),FieldOp.Roadblock,c,"build-block");
        bool down=false,block=false, towed=false,truck=false,fly=false,shot=false,landed=false,rolling=false;
        int redirected=0,fall=-1,run=-1,lift=-1;
        int wait=n(55),turn=n(45)+60;
        void Lost(Section s,Section carrier,string reason){
            Count("@"+reason);
            Send(new(Request.Move,Card(s)){Point=Near(carrier.Position)},reason);
            Send(new(Request.Unload,Card(carrier)),reason);
            Send(new(Request.Hold,Card(s)),reason);
        }
        for(int i=0;i<1800 && game.Winner==0;i++){
            where="fixture";
            var tick=game.Ticks;
            if(tick==10){
                load.Leader.Wound(false,tick,damage:3);
                wreck.Leader.Wound(true,tick,wreck.Durability);
                game.RecordWrecks();
                Field(Card(hand),FieldOp.Salvage,scrap,"salvage");
                Field(Card(hand),FieldOp.Salvage,scrap,"duplicate");
            }
            if(!towed && game.Salvage.Jobs.Any(j=>j.Paid)){
                towed=true;
                Field(Card(hand),FieldOp.Recover,load.Position,"tow");
            }
            if(!block && game.Deployed.All.Any(e=>e.Ready && e.Kind==FieldOp.Roadblock)){
                block=true;
                Field(Card(works),FieldOp.ClearWorks,c,"clear-block");
            }
            if(redirected<3 && tick>turn*(redirected+1) && road.Leader.Velocity.sqrMagnitude>0){
                var to=c+new Vector2(redirected%2==0?95:-95,n(90)-45);
                Send(new(Request.Move,Card(road)){Point=to},"reroute");
                if(redirected==2 && relief.Leader.Velocity.sqrMagnitude>0 && Card(relief).Supply!=null){
                    Send(new(Request.Detach,Card(relief)),"detach");
                    Send(new(Request.Assign,Card(standby)){Source=f.Sites[0],Target=Card(target)},"take-over");
                    if(Card(relief).Supply==null && Card(standby).Supply!=null)Count("@truckSwap");
                    Send(new(Request.Move,Card(relief)){Point=c+Vector2.up*40},"redirect");
                }
                if(redirected++==1){
                    road.Leader.WoundCrew(0,tick,default);
                    Send(new(Request.Move,Card(road)){Point=c-Vector2.right*120},"driver-hit");
                }
            }
            if(!rolling && riders.Riding==bus && game.SeatsUsed(Card(bus))>0){
                rolling=true;
                Send(new(Request.Move,Card(bus)){Point=c+Vector2.up*50},"drive-aboard");
                run=tick;
            }
            if(!truck && rolling && tick>run+wait && bus.Leader.Velocity.sqrMagnitude>0){
                truck=true;
                if(riders.Riding==bus)Count("@truckAboard");
                bus.Leader.Wound(true,tick,bus.Durability);
                Lost(riders,bus,"truckLost");
            }
            if(!fly && squad.Riding==air && game.SeatsUsed(Card(air))>0){
                fly=true;
                Send(new(Request.Move,Card(air)){Point=c+Vector2.right*100},"takeoff");
                lift=tick;
            }
            if(!shot && fly && air.Leader.Airborne && tick>lift+wait+40){
                shot=true;
                if(squad.Riding==air)Count("@airAboard");
                air.Leader.Wound(true,tick,air.Durability);
                Lost(squad,air,"falling");
            }
            if(!landed && shot && !air.Leader.Airborne && !air.Leader.Mobile){
                landed=true;
                Lost(squad,air,"airLost");
            }
            if(!down && (line.People.Any(p=>p.OnDeck && p.AtPost) && line.People.Any(p=>p.Inside&&!p.OnDeck) || tick==1200)){
                if(line.People.Any(p=>p.Inside&&!p.OnDeck))Count("@inside");
                if(line.People.Any(p=>p.OnDeck && p.Inside))Count("@roof");
                if(beside.People.Any(p=>!p.Inside && (p.Position-h.Door).sqrMagnitude<100))Count("@beside");
                Field(Card(line),FieldOp.SuppressArea,Near(h.Center,45),"before-fall");
                if(coin)Send(new(Request.Move,Card(line)){Point=Near(h.Door)},"exit");
                h.Integrity=h.PendingDamage=.002f;
                down=true;
            }
            where="fixture tick";
            game.Tick();
            if(fall<0 && h.Collapsed){
                fall=game.Ticks;
                Count("@fallen");
                Field(Card(line),FieldOp.SuppressArea,Near(h.Center,45),"ruin");
                Send(new(Request.Move,Card(line)){Point=Near(h.Door)},"ruin");
                Send(new(Request.Hold,Card(beside)),"beside");
                Field(Card(digger),FieldOp.ClearWorks,h.Center,"clear-rubble");
            }
            if(fall>=0 && tick>fall+600 && landed && truck && tick>700)break;
        }
        if(h.Cleared)Count("@rubbleCleared");
        if(block && !game.Deployed.All.Any(e=>e.Kind==FieldOp.Roadblock))Count("@blockCleared");
        if(game.Salvage.Jobs.Any(j=>j.Paid))Count("@salvaged");
    }
    // Every bit of every man after every tick, rolled into one number a minute: tells when two builds part, not only whether they do.
    ulong exact=14695981039346656037UL;
    readonly List<string> minutes=new();
    void Exact()
    {
        void Add(uint v) => exact=(exact^v)*1099511628211UL;
        void Real(float v) => Add((uint)BitConverter.SingleToInt32Bits(v));
        foreach(var p in game.People){Real(p.Position.x);Real(p.Position.y);Real(p.Facing.x);Real(p.Facing.y);Add(p.DrawState);Add((uint)p.Health);Add((uint)p.Ammo);}
        if(game.Ticks%1200==0)minutes.Add(((uint)(exact^exact>>32)).ToString("x8"));
    }
    void Edit(Request kind,int side,Faction army,Profile model=null)
    {
        var at=Near(game.Map.Size.Center,100);
        if(kind==Request.Place){
            model??=Pick(Profile.Orders.Where(a=>!a.Attached && a.Serves(army)).ToArray());
            Preview("Place",()=>game.StandingRoom(side,model,army,at,out _));
            Send(BattleOrder.Place(side,army,model,at),"put-"+army+"-"+side);
            return;
        }
        var unit=Pick(game.Sections(side).Where(a=>!a.Safe && !a.Wiped && !a.Stats.Attached).ToArray());
        if(unit==null)return;
        Preview("StandingAt",()=>game.StandingAt(unit.Position,12));
        if(kind==Request.Restage)Preview("Restage",()=>game.StandingRoom(side,unit.Stats,unit.Equipment,at,out _));
        Send(kind==Request.Restage?BattleOrder.Restage(unit,at):BattleOrder.TakeAway(unit),"edit-"+side);
    }

    // Fill the yard the way a player does on the army page: add, change one's mind, add again.
    MyArmy Chosen(MyArmy yard)
    {
        if(yard==null)return null;
        var offers=yard.Offers.ToArray();
        for(int i=0;i<24;i++)
            if(n(5)==0)yard.Remove(n(yard.InYard.Count+1));
            else if(yard.Add(Pick(offers)))Count("@picked");
        if(!yard.CanStart)throw new Exception("Own army without anyone to take a town");
        return yard;
    }

    void War(int seed,Faction west,Faction east,int stop,int start,int end)
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try {
            where="start war";
            var war=new ShortWar(path);
            var first=new MatchRules(BattleMode.TownControl,alderFaction:west,thornFaction:east);
            if(!war.Start(first,seed,coin?Chosen(new MyArmy(west,first,Vale.Load(ShortWar.Stages[0]))):null))throw new IOException(where);
            for(int stage=0;stage<ShortWar.Stages.Count;stage++){
                var district=ShortWar.Stages[stage];
                bool regroup=stage>0 && (stage+seed)%2==0;
                where=$"open war stage={stage} map={district} regroup={regroup}";
                Remember(where);
                game=war.Continue(regroup,Chosen(war.Yard())).Build(Vale.Load(district),war.PrepareNextRules(),war.Seed,null,out var roster);
                Play(stop,start,end,roster);
                // Bound a crash run like an editor war fixture, using the normal result and save path.
                if(game.Winner==0){ game.DeclareWinner(coin?1:-1); Count("@timed"); }
                where="save war "+stage;
                if(!war.RecordResult(game,roster))throw new IOException(where);
                where="load war "+stage;
                var loaded=new ShortWar(path);
                if(loaded.Stage!=stage+1 || loaded.Won(stage)!=(game.Winner==1) || loaded.Seed!=war.Seed ||
                   loaded.CarriedVehicles!=war.CarriedVehicles || loaded.Roster.Ready.Count!=war.Roster.Ready.Count)
                    throw new InvalidDataException(where);
                war=loaded;
                Console.WriteLine($"STAGE {stage} map={district} regroup={regroup} troops={war.Roster.Ready.Count} vehicles={war.CarriedVehicles} ticks={game.Ticks}");
            }
        }
        finally { File.Delete(path); }
    }

    // As in LanStateChecks.Versus, use two real simulations with opposite views.
    // Queue asks before the host commits them. A disconnected guest misses the
    // commits, then catches up at their original ticks before reclaiming its seat.
    System.Action<byte[]> commit;
    void Versus(Vale layout,MatchRules rules,int seed,int stop)
    {
        var host=new Skirmish(layout,rules,seed);
        var guest=new Skirmish(layout,rules,seed){ Viewer=-1 };
        var missed=new Queue<(int tick,byte[] data,string error)>();
        int leave=stop/3,back=stop/2;
        game=host;
        commit=bytes=>{
            where=$"LAN commit {host.Ticks} {Convert.ToBase64String(bytes)}";
            var order=BattleOrder.Pass(new Wire().Read(bytes),host);
            var reply=order.Apply(host);
            Count(":"+order.Side);
            if(reply.Ok){++accepted;Count("+"+order.Side);}
            missed.Enqueue((host.Ticks,bytes,reply.Error));
            if(host.Planner(host.Rival)!=null)Count("@missed");
        };
        void Sync(){
            if(host.LanFingerprint()!=guest.LanFingerprint())
                throw new Exception($"LAN divergence at {host.Ticks} / {guest.Ticks}");
            Count("@synced");
        }
        void AdvanceGuest(int tick){
            while(guest.Ticks<tick && guest.Winner==0)guest.Tick();
            if(guest.Ticks!=tick)throw new Exception($"Guest ended at {guest.Ticks} before host tick {tick}");
        }
        void CatchUp(){
            while(missed.TryDequeue(out var item)){
                AdvanceGuest(item.tick);
                var copy=BattleOrder.Pass(new Wire().Read(item.data),guest);
                if(copy.Apply(guest).Error!=item.error)throw new Exception($"LAN reply differed at {item.tick}");
            }
            AdvanceGuest(host.Ticks);
        }
        for(int t=0;t<stop && host.Winner==0;t++){
            if(t==leave){
                pending.Clear(); // The departing connection loses any outstanding requests.
                host.Handover(-1);
                guest.Handover(-1);
                Count("@left");
            }
            if(t==back){
                CatchUp();
                Sync();
                host.Reclaim(-1);
                guest.Reclaim(-1);
                Count("@rejoined");
            }
            bool away=t>=leave && t<back;
            if(t%20==0){
                game=away || t%40==0 ? host : guest;
                Selection();
                Issue(t%100==0 ? Request.Move : Pick(kinds));
                game=host;
            }
            while(pending.TryPeek(out var ask) && ask.when<=t){
                pending.Dequeue();
                Count("@delayed");
                commit(ask.bytes);
            }
            host.Tick();
            if(!away){
                CatchUp();
                if(t%20==0)Sync();
            }
            Exact();
        }
        CatchUp();
        Sync();
        if(host.Ticks>back && (!totals.ContainsKey("@rejoined") || host.Planner(host.Rival)!=null || guest.Planner(guest.Rival)!=null))
            throw new Exception("Guest did not regain control");
    }

    void Run(string[] args)
    {
        int seed=int.Parse(args[0]),id=(seed-1)%384,stop=int.Parse(args[1]);
        bool lan=args.Length>2 && args[2]=="lan";
        int start=!lan && args.Length>2?int.Parse(args[2]):0,end=args.Length>3?int.Parse(args[3]):stop;
        trace=args.Length>4;
        var map=id%2==0?District.Foundry:District.RedSalt;
        var mode=(BattleMode)(id/2%4);
        var west=(Faction)(id/8%4);var east=(Faction)(((int)west+1+(id/32)%3)%4);
        int slot=(id%12+id/12)%12;
        bool war=!lan && slot==0;
        if(slot is 4 or 8)mode=BattleMode.Playground;
        if(lan){mode=BattleMode.TownControl;if(id%3==2)map=District.Fallujah;}
        // Starts 385 to 768 are the same battles on the winter map, 769 to 1152 in Fallujah.
        else map=((seed-1)/384%3) switch { 1=>District.Rimewater,2=>District.Fallujah,_=>map };
        scenario=$"kind={(lan?"lan":war?"war":mode==BattleMode.Playground?"playground":"battle")} index={id} map={map} mode={mode} west={west} east={east} seed={seed}";
        rng=new System.Random(seed);
        where="fixture setup";
        if(!lan)Transitions(map,west,east,seed);
        var staged=game?.LanFingerprint()??0;
        int fixture=attempts;
        where="battle setup";
        recent.Clear();
        rng=new System.Random(seed);
        stress=true;rich=id%5!=0;style=(id/2+id/8+id/32)%4;
        if(lan)Versus(Vale.Load(map),new MatchRules(mode,supplies:1000,versus:true,alderFaction:west,thornFaction:east),seed,stop);
        else if(war)War(seed,west,east,stop,start,end);
        else {
            int seats=id>=288 && mode is BattleMode.TownControl or BattleMode.Conquest ? (id%3==0?3:4):2;
            var spare=Enum.GetValues(typeof(Faction)).Cast<Faction>().Where(a=>a!=east&&a!=west).ToArray();
            var rules=new MatchRules(mode,supplies:rich?1000:100,alderFaction:west,thornFaction:east,
                teamCount:seats,aiMask:(1<<seats)-2,birchFaction:spare[0],flintFaction:spare[1],pairs:seats==4&&id%3==1);
            var land=Vale.Load(map);
            bool own=!rules.Contest.Sandbox && MyArmy.Solo(rules) && id/4%2==1;
            game=own ? ShortWar.Opening.Battle(Chosen(new MyArmy(west,rules,land)),rules,land).Build(land,rules,seed,null,out _) : new Skirmish(land,rules,seed);
            scenario+=" seats="+seats+" pairs="+rules.Pairs+" own="+own;
            Play(stop,start,end,null);
        }
        Console.WriteLine($"END {scenario} ticks={game.Ticks} staged={staged:x8} fixture={fixture} orders={attempts} accepted={accepted} previews={previews} mutations={mutation} fingerprint={game.LanFingerprint():x8}");
        Console.WriteLine("EXACT "+string.Join(" ",minutes)+" "+exact.ToString("x16"));
        Console.WriteLine("COUNTS "+string.Join(" ",totals.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value)));
    }

    void Play(int stop,int start,int end,VeteranRoster roster)
    {
        pending.Clear();last.Clear();buildings.Clear();depart=unload=false;
        bool sandbox=game.Rules.Contest.Sandbox;
        bool listen=roster==null && game.Rules.Towns && game.Towns.Count>0;
        if(listen){
            var town=game.Towns[0];
            var at=Vector2.MoveTowards(town.Center,game.Rival.Yard,90);
            game.Complete(new Assignment { Type=Works.Relay,Side=1,Start=at,End=at });
            var enemy=game.StageCheck(-1,Role.Tank,at);
            enemy.Radio=0;
            game.OwnDesk.Reported+=(kind,_,_)=>{if(kind==DeskUpdate.Intercepted)Count("@overheard");};
            game.Transmit(enemy,Intent.Move,town.Center,"attack",purpose:MovePurpose.Attack);
        }else game.EnableDuel();
        if(!listen && game.CompanyAI==null || game.Rules.IsAI(1)||!game.Rules.IsAI(-1))throw new Exception("Seat setup");
        if(sandbox){
            var opening=new[]{BattleStart.Helicopters,BattleStart.Artillery,BattleStart.LastStand};
            Send(new(Request.StartArmies,value:(int)Pick(opening)),"opening");
            foreach(int side in new[]{1,-1})
                foreach(var role in new[]{Role.Line,Role.Tank,Role.Apache})
                    Edit(Request.Place,side,game.Of(side).Faction,Profile.Find(role));
        }else{
            var kit=Profile.Find(coin?Role.Line:Role.Guard).OtherKit;
            Preview("OwnKit",()=>game.CheckRecruit(f,kit,false,null,out _));
            Send(BattleOrder.Recruit(kit,null),"own-kit");
        }
        sequence=n(kinds.Length);opseq=n(fields.Length);commission=n(14);
        int next=n(20);
        while(game.Winner==0&&game.Ticks<stop){
            int tick=game.Ticks;
            bool allow=tick>=start && tick<=end;
            if(listen && tick==100)game.EnableDuel();
            if(allow && sandbox && tick%200==0){
                int edit=tick/200,side=edit%2==0?1:-1;
                var army=(Faction)(edit/2%MatchRules.FactionCount);
                Edit(Request.Place,side,army);
                Edit(edit/2%2==0?Request.Restage:Request.TakeAway,side,army);
                Selection();
                Issue(Request.StayLow);
                Issue(Request.ControlGun);
            }
            while(pending.Count!=0 && pending.Peek().when<=tick)ReplayPacket(pending.Dequeue().bytes);
            where="observe";
            if(allow) Opportunities();
            if(rich&&allow && tick%(style==0?5:20)==0)Special();
            Events(allow);
            if(tick>=next){
                next=tick+20+n(100);
                if(allow && (!rich||style!=0||unload||tick>13500)){
                    Selection();
                    var u=Pick(units);
                    Issue(kinds[sequence++%kinds.Length],u);
                    if(n(3)==0)Issue(Request.Field,u);
                    if(n(4)==0){Issue(Request.Move,u,"replace");Issue(coin?Request.Hold:Request.Garrison,u,"replace");}
                }
            }
            where="Tick";
            game.Tick();
            // The game looks for the next roads on another thread between two ticks. Half the battles do so too.
            roster?.Muster(game);
            if(game.Map.Layout.Id==District.Foundry){where="LookAhead";game.LookAhead();}
            Exact();
        }
    }
    static int Main(string[] args)
    {
        var test=new PlayerHunt();
        try{test.Run(args);return 0;}
        catch(Exception ex){
            Console.WriteLine($"FAULT {test.scenario} exact={test.exact:X16} orders={test.attempts} previews={test.previews} mutations={test.mutation} tick={test.game?.Ticks} {test.where}\n{ex}\n"+string.Join("\n",test.recent));
            return 1;
        }
    }
}
