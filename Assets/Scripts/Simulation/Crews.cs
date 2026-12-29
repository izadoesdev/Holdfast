using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        // At a post of a gun pit, or the gun slot of a bunker: crewing the
        // emplaced machine gun rather than firing a rifle from a window.
        internal bool OnGun => AtPost && Building?.GunPost(Post)==true;
    }

    // Only an explicit watch request buys a team. Local staffing uses the radio reports.
    public sealed partial class Skirmish
    {
        public enum Crewing { Manned, OnTheWay, Unmanned, CrewDown, Off }

        sealed class Crew
        {
            public Section Team;
            public int NotifiedAt=-1;
            public bool Lost;
            public Crewing State = Crewing.Manned;
            public string Reason;
            public int Need;
            public List<StaffRequest> Watch;

            Section who;
            bool relief;
            string arrival;
            public string Arrival(Section team,bool replacing)
            {
                if (who==team && relief==replacing) return arrival;
                who=team;
                relief=replacing;
                arrival=replacing ? $"Crew down: re-manning ({team.Call})" : $"{team.Call} on the way";
                return arrival;
            }
        }

        readonly Dictionary<Structure,Crew> crews = new();
        int crewCursor;

        internal bool KeepsBlock(Vector2 place,Vector2 at,Person leaving=null)
        {
            foreach (var town in towns)
            {
                int block=town.BlockAt(place);
                if (!town.IsGoal(block)) continue;
                if (town.BlockAt(at)==block)
                {
                    // In a wide square the nearest cover can be on the central street.
                    if (leaving==null && place==town.OuterPost(block) &&
                        (!town.OnOuterStreet(block,at) || (at-place).sqrMagnitude>PostReach*PostReach)) return false;
                    continue;
                }
                if (leaving==null) return false;
                int left=0;
                foreach (var p in leaving.Team.People)
                    if (p!=leaving && Town.CanHold(p) && town.BlockAt(p.Position)==block &&
                        town.BlockAt(p.Walking ? p.Destination : p.Goal)==block) ++left;
                if (left<Town.MinimumGuard) return false;
            }
            return true;
        }

        static bool Crewed(Structure b) => b.BuiltBy!=0 && b.CrewWork;

        // The owner knows a service was lost, even without a report on its occupants.
        static bool ActiveCrewWork(Structure b) =>
            b!=null && Crewed(b) && !b.Collapsed && b.Service?.Lost!=true;

        static bool OccupiedByOwner(Structure b) => b.Inside>0 && b.Side==b.BuiltBy;

        // Hands for its weapons, one unless told otherwise. An incapacitated occupant keeps the seat but cannot cover the
        // shift, and a launcher crew has its own weapon.
        static bool Staffed(Structure b,int hands=1)
        {
            if (!OccupiedByOwner(b)) return false;
            foreach (var p in b.Holders)
                if (p is { Inside:true, Mobile:true } && p.Building==b && p.Team.Side==b.BuiltBy &&
                    (!p.ServesLauncher || !b.HasFixedGun) && --hands==0) return true;
            return false;
        }

        Crew CrewOf(Structure b)
        {
            if (crews.TryGetValue(b,out var c)) return c;
            crews.Add(b,c = new Crew());
            if (b.Service is { Plan: { Ring:true } } post && PlayerSide(post.Side))
                c.Watch = new List<StaffRequest>();
            return c;
        }

        internal bool Unmanned(Structure b) => ActiveCrewWork(b) && (b.Bunker || b.Ring) && !Staffed(b);

        internal Group CrewFor(Structure b,int side) =>
            Winner==0 && Unmanned(b) && b.BuiltBy==side && IncomingCrew(b)==null ? FreeCrew(side,b.Door,b) : null;

        internal Group CrewComing(Structure b) => IncomingCrew(b) is { } team ? Desk(b.BuiltBy).Units[team.Id] : null;

        // An explicit order can send a free team any distance, even to retake a lost post.
        public string Man(Structure b,int side=1)
        {
            if (Winner!=0) return "Battle over";
            if (b == null || !Crewed(b) || b.Collapsed || b.BuiltBy != side) return "Nothing to man";
            if (Staffed(b,b.Ring ? Capacity(PostDuty.Gunner)+Capacity(PostDuty.Observer) : 1)) return "It has a crew already";
            if (IncomingCrew(b)!=null) return "A crew is already on the way";
            return Staff(b,CrewOf(b),automatic:false);
        }

        internal bool NeedsCrew(Structure b) => Winner==0 && ActiveCrewWork(b) &&
            crews.TryGetValue(b,out var crew) && crew.Watch==null &&
            crew.State is Crewing.Unmanned or Crewing.CrewDown;

        // Requests, refunds and new orders can all happen between crew reviews.
        public string CrewStatus(Structure b)
        {
            if (!ActiveCrewWork(b) || !crews.TryGetValue(b,out var c)) return null;
            return c.Watch==null ? c.Reason : WatchStatus(b.Service,c,display:true).reason;
        }

        // Reviews only need the text for a new unmanned notice. The panel always asks for live details.
        (Crewing state,string reason) WatchStatus(Site post,Crew c,bool display)
        {
            // A seat on the last roll call is not necessarily a working crew.
            bool down=false;
            var units=Desk(post.Side).Units;
            foreach (var g in units)
            {
                if (g.Safe || g.Garrison!=post.Host.Id || g.Held==0) continue;
                if (PostOccupancy(g,post).staffed) return (Crewing.Manned,null);
                down=true;
            }
            if (IncomingCrew(post.Host) is { } team)
                return (Crewing.OnTheWay,display ? PostDelay(post,units[team.Id]) ?? c.Arrival(team,down) : null);
            // An order can be stuck behind another job at the same FOB.
            if (PostPurchase(post) is { } order) return (Crewing.OnTheWay,display ? PostStatus(post,order.Role) : null);
            if (c.Watch.Count==0) return (Crewing.Off,down ? "Crew down · Request relief" : "Unmanned · Request a team");
            foreach (var request in c.Watch)
                if (request.Waiting!=null && Ticks>=request.Due)
                    return (Crewing.Unmanned,display || c.State!=Crewing.Unmanned ? PostStatus(post,request.Role) : null);
            return (Crewing.Off,display ? PostStatus(post,c.Watch[0].Role) : null);
        }

        // One crewed work looked at per tick, so the search is spread out.
        void Crews()
        {
            var all = Map.Structures;
            if (Winner!=0 || all.Count==0) return;
            for (int tries = 0; tries < 8; ++tries)
            {
                var b = all[crewCursor++ % all.Count];
                if (!ActiveCrewWork(b)) continue;
                var c=CrewOf(b);
                if (c.Watch!=null && (c.Watch.Count>0 || CanServe(c.Team))) NotifyCrew(b,c,WatchStatus(b.Service,c,display:false));
                else Review(b,c);
                return;
            }
        }

        void Review(Structure b,Crew c)
        {
            if (c.Team!=null && !CanServe(c.Team))
            {
                c.Lost = true;
                c.Team = null;
            }
            if (Staffed(b))
            {
                c.Lost=false;
                Set(b,c,Crewing.Manned);
                return;
            }
            if (OccupiedByOwner(b)) c.Lost=true;
            c.Team=IncomingCrew(b);
            if (c.Team!=null || b.Service is { Plan: { Ring:true } } post && ReinforcementsDue(post))
                Set(b,c,Crewing.OnTheWay);
            else Staff(b,c,automatic:true);
        }

        // A manual destination reserves the same place as automatic staffing.
        // The reservation lasts until a different order, refusal or loss.
        Section IncomingCrew(Structure building)
        {
            int side=building.BuiltBy;
            var teams=Teams(side);
            foreach (var group in Desk(side).Units)
            {
                if (!group.Ready) continue;
                var team=teams[group.Id];
                if (group.Target!=building.Id && team.ExitPost?.Host!=building) continue;
                // The garrison order can arrive before the first passenger steps down.
                if (CanServe(team) || team.Dismounting && team.HasPassenger) return team;
            }
            return null;
        }

        // The acting leader falls back to the first mobile member.
        static bool CanServe(Section team) => team is { Wiped:false, Leader:{ Mobile:true } };

        // A planner checks for a replacement on the same block in CanSpare. A player's
        // crew request never doubles as permission to relieve a town guard.
        bool GuardsTown(Group g,Section team)
        {
            foreach (var town in towns)
                if (town.IsGoal(town.HeldBlock(g,Ticks,out _)) || town.BeyondGate(team.Position) ||
                    town.BeyondGate(team.Destination)) return true;
            return false;
        }

        Group FreeCrew(int side,Vector2 door,Structure b=null,bool automatic=false)
        {
            var desk = Desk(side);
            var teams=Teams(side);
            Group best = null;
            float top = float.PositiveInfinity;
            var planner=automatic ? Planner(Of(side)) : null;
            bool fitCrew=automatic && (PlayerSide(side) || planner!=null && Rules.Towns);
            int overflow=int.MaxValue;
            foreach (var g in desk.Units)
            {
                // A mission can start or finish between reports. Both the team
                // and its last report must be clear before it can be reassigned.
                if (!g.Ready || g.ReportedAt<0 || g.ActiveOrder || g.Reserved || g.Party>=0 || !g.Stats.Human ||
                    g.Role==Role.Medic || g.FlightState!=DroneState.Grounded || g.OnMission) continue;
                if (g.Posted)
                {
                    // A settled trench team also looks after a work on the stretch of line it holds.
                    if (b==null || g.Garrison>=0 || g.Target>=0 || g.Trench.posted==0 || g.Trench.pending || g.UnderFire ||
                        (g.Position-door).sqrMagnitude>Laws.Square(b.Row.Radius+g.Present*FightingInterval/2)) continue;
                }
                var s=teams[g.Id];
                if (s.InboundOrder || s.Mission!=null || s.PendingAssignment.HasValue ||
                    System.Array.Exists(s.People,static p=>p.FieldObserver)) continue;
                if (planner==null && (GuardsTown(g,s) || !Able(g))) continue;
                if (b==null && (g.UnderFire || !System.Array.Exists(s.People,CanObserve))) continue;
                float d=Vector2.Distance(g.Position,door);
                if (automatic && (s.PausedFor!=OrderPause.None || s.Holding || s.MembersInTransit || s.AwaitingOrder(g) ||
                    !NearPlace(s.Destination,door) || !NearPlace(s.Destination,b.Center))) continue;
                int outside=fitCrew ? Commander.CrewOverflow(g,b) : 0;
                if (outside>overflow || outside==overflow && d>=top) continue;
                if (!CanServe(s) || planner?.CanSpare(g,desk,Ticks,b)==false) continue;
                overflow=outside;
                top = d;
                best = g;
            }
            return best;
        }

        string Staff(Structure b,Crew c,bool automatic)
        {
            int side=b.BuiltBy;
            var best=FreeCrew(side,b.Door,b,automatic) is Group free ? Team(free) : null;
            if (best!=null)
            {
                var place=best.Destination;
                HoldPosition(best,b,!PlayerSide(side) && b.Service==null ? "Man "+b.Name : null);
                if (automatic) best.CrewReturn=place;
                c.Team=best;
            }
            if (c.Watch!=null) return best==null ? "No free team" : null;
            Set(b,c,best!=null ? Crewing.OnTheWay : c.Lost ? Crewing.CrewDown : Crewing.Unmanned);
            return best==null ? c.Reason : null;
        }

        // One radio notice when a work stops working or can't be manned, never a stream.
        // The label text is built only when what it says changes: crews are
        // reviewed every tick and must not leave garbage behind each time.
        void Set(Structure b,Crew c,Crewing state)
        {
            int need = b.Capacity;
            if (state==Crewing.OnTheWay) c.Reason=c.Team==null ? "Reinforcements inbound" : c.Arrival(c.Team,c.Lost);
            else if (state!=c.State || need!=c.Need)
            {
                c.Need = need;
                c.Reason = state switch
                {
                    Crewing.CrewDown => $"Crew down: needs {need}",
                    Crewing.Unmanned => $"Unmanned: needs {need}",
                    _ => null
                };
            }
            NotifyCrew(b,c,(state,c.Reason));
        }

        void NotifyCrew(Structure b,Crew c,(Crewing state,string reason) status)
        {
            var (state,reason)=status;
            var old=c.State;
            c.State=state;
            if (state==old || state is not (Crewing.CrewDown or Crewing.Unmanned)) return;
            if (c.NotifiedAt >= 0 && Ticks - c.NotifiedAt < 1200) return;
            c.NotifiedAt = Ticks;
            Desk(b.BuiltBy).LogAt(Ticks,state==Crewing.CrewDown ? DeskUpdate.CrewDown : DeskUpdate.Unmanned,$"{b.Service?.Name ?? b.Name} / {reason}",true,b.Center);
        }
    }
}
