using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        // At a post of a gun pit, or the gun slot of a bunker: crewing the
        // emplaced machine gun rather than firing a rifle from a window.
        internal bool OnGun => AtPost && Building != null &&
            (Building.Model == "MGNest" || Building.Model == "Bunker" && Post == 1 && Building.Service == null);
    }

    // Friendly outposts order their own teams through production. Other works
    // still borrow nearby idle units on the strength of their radio reports.
    public sealed partial class Skirmish
    {
        public enum Crewing { Manned, OnTheWay, Unmanned, CrewDown, Off }

        sealed class Crew
        {
            public Section Team;
            public int NotifiedAt=-1;
            public bool Auto = true, Lost;
            public Crewing State = Crewing.Manned;
            public string Reason;
            public int Need;
            public List<StaffRequest> Watch;

            Section who;
            bool relief;
            string arrival;
            public string Arrival(Section team,bool replacing)
            {
                if (who!=team || relief!=replacing)
                {
                    who=team;
                    relief=replacing;
                    arrival=replacing ? $"Crew down: re-manning ({team.Call})" : $"Manning: {team.Call} on the way";
                }
                return arrival;
            }
        }

        readonly Dictionary<Structure,Crew> crews = new();
        int crewCursor;
        const float CrewReach = 110;

        static bool Crewed(Structure b) => b.BuiltBy!=0 && b.CrewWork;

        // The owner knows a service was lost, even without a report on its occupants.
        static bool ActiveCrewWork(Structure b) =>
            b!=null && Crewed(b) && !b.Collapsed && b.Service?.Lost!=true;

        // An incapacitated occupant keeps the seat but cannot cover the shift.
        static bool Staffed(Structure b)
        {
            if (b.Inside==0 || b.Side!=b.BuiltBy) return false;
            foreach (var p in b.Holders)
                if (p is { Inside:true, Mobile:true } && p.Building==b && p.Team.Side==b.BuiltBy) return true;
            return false;
        }

        Crew CrewOf(Structure b)
        {
            if (crews.TryGetValue(b,out var c)) return c;
            crews.Add(b,c = new Crew());
            if (b.Service is { Type: Works.Outpost } post && PlayerSide(post.Side))
                c.Watch = new List<StaffRequest>();
            return c;
        }

        public bool AutoCrew(Structure b) => b == null || !crews.TryGetValue(b,out var c) || c.Auto;

        public void SetAutoCrew(Structure b,bool on)
        {
            if (Winner!=0 || !ActiveCrewWork(b)) return;
            var c = CrewOf(b);
            c.Auto = on;
            Desk(b.BuiltBy).LogAt(Ticks,$"{b.Name} / auto-crew {(on ? "on" : "off")}");
        }

        // An explicit order can send a free team any distance, even to retake a lost post.
        public string Man(Structure b,int side=1)
        {
            if (Winner!=0) return "Battle over";
            if (b == null || !Crewed(b) || b.Collapsed || b.BuiltBy != side) return "Nothing to man";
            if (Staffed(b)) return "Already staffed";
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
            return c.Watch==null ? c.Reason : WatchStatus(b.Service,c).reason;
        }

        (Crewing state,string reason) WatchStatus(Site post,Crew c)
        {
            // A seat on the last roll call is not necessarily a working crew.
            bool down=false;
            foreach (var g in Desk(post.Side).Units)
            {
                if (g.Safe || g.Garrison!=post.Host.Id || g.Held==0) continue;
                if (PostOccupancy(g,post).staffed) return (Crewing.Manned,null);
                down=true;
            }
            if (IncomingCrew(post.Host) is { } team)
                return (Crewing.OnTheWay,PostDelay(post,Desk(post.Side).Units[team.Id]) ?? c.Arrival(team,down));
            // An order can be stuck behind another job at the same FOB.
            if (PostPurchase(post) is { } order) return (Crewing.OnTheWay,PostStatus(post,order.Role));
            if (c.Watch.Count==0) return (Crewing.Off,down ? "Crew down · Request relief" : "Unmanned · Request a team");
            if (c.Auto)
                foreach (var request in c.Watch)
                    if (request.Waiting!=null && Ticks>=request.Due)
                        return (Crewing.Unmanned,PostStatus(post,request.Role));
            return (Crewing.Off,PostStatus(post,c.Watch[0].Role));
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
                Review(b,CrewOf(b));
                return;
            }
        }

        void Review(Structure b,Crew c)
        {
            if (c.Watch!=null)
            {
                var (state,reason)=WatchStatus(b.Service,c);
                NotifyCrew(b,c,state,reason);
                return;
            }
            var team = c.Team;
            if (team!=null && !CanServe(team))
            {
                c.Lost = true;
                c.Team = null;
            }
            if (Staffed(b)) { Set(b,c,Crewing.Manned,null); c.Lost = false; return; }
            if (b.Inside>0 && b.Side==b.BuiltBy) c.Lost=true;
            c.Team=IncomingCrew(b);
            if (c.Team!=null)
            {
                Set(b,c,Crewing.OnTheWay,c.Team);
                return;
            }
            if (b.Service is { Type: Works.Outpost } post && ReinforcementsDue(post))
            {
                Set(b,c,Crewing.OnTheWay,null);
                return;
            }
            if (!c.Auto) { Set(b,c,Crewing.Off,null); return; }
            Staff(b,c,automatic:true);
        }

        // A manual destination reserves the same place as automatic staffing.
        // The reservation lasts until a different order, refusal or loss.
        Section IncomingCrew(Structure building)
        {
            int side=building.BuiltBy;
            foreach (var group in Desk(side).Units)
            {
                if (!group.Ready) continue;
                var team=Teams(side)[group.Id];
                if (group.Target!=building.Id && team.ExitPost?.Host!=building) continue;
                if (CanServe(team)) return team;
            }
            return null;
        }

        // The acting leader falls back to the first mobile member.
        static bool CanServe(Section team) => team is { Wiped:false, Leader:{ Mobile:true } };

        string Staff(Structure b,Crew c,bool automatic)
        {
            int side = b.BuiltBy;
            var desk = Desk(side);
            Section best = null;
            float top = float.PositiveInfinity;
            var planner=automatic ? Planner(Of(side)) : null;
            int overflow=int.MaxValue;
            foreach (var g in desk.Units)
            {
                // A mission can start or finish between reports. Both the team
                // and its last report must be clear before it can be reassigned.
                if (!g.Ready || g.ReportedAt<0 || g.ActiveOrder || g.Reserved || g.Party>=0 || !g.Stats.Human ||
                    g.Posted || g.Role==Role.Medic || g.FlightState!=DroneState.Grounded || g.OnMission) continue;
                var s = Teams(side)[g.Id];
                if (s.InboundOrder || s.Work!=null || s.Mission!=null || s.Queue.Count>0 || !CanServe(s)) continue;
                float d = Vector2.Distance(g.Position,b.Door);
                // Builders only on an explicit order, so construction carries on.
                if (g.Role is Role.Engineer or Role.Specialist)
                {
                    if (automatic) continue;
                    d += 40;
                }
                int outside=planner!=null && Rules.Towns ? Commander.CrewOverflow(g,b) : 0;
                if (outside>overflow || outside==overflow && d>=top) continue;
                if (automatic && (d>CrewReach || s.PendingAssignment.HasValue ||
                    g.OrderedAt>0 && Ticks-g.OrderedAt<1200 ||
                    planner?.CanSpare(g,desk,Ticks,b)==false)) continue;
                overflow=outside;
                top = d;
                best = s;
            }
            if (best == null)
            {
                if (c.Watch!=null) return "No free team";
                Set(b,c,c.Lost ? Crewing.CrewDown : Crewing.Unmanned,null);
                return c.Reason;
            }
            HoldPosition(best,b,!PlayerSide(side) && b.Service==null ? "Man "+b.Name : null);
            if (c.Watch==null)
            {
                c.Team = best;
                Set(b,c,Crewing.OnTheWay,best);
            }
            return null;
        }

        // One radio notice when a work stops working or can't be manned, never a stream.
        // The label text is built only when what it says changes: crews are
        // reviewed every tick and must not leave garbage behind each time.
        void Set(Structure b,Crew c,Crewing state,Section who)
        {
            int need = b.Capacity;
            if (state==Crewing.OnTheWay) c.Reason=who==null ? "Reinforcements inbound" : c.Arrival(who,c.Lost);
            else if (state!=c.State || need!=c.Need)
            {
                c.Need = need;
                c.Reason = state switch
                {
                    Crewing.CrewDown => $"Crew down: needs {need}",
                    Crewing.Unmanned => $"Unmanned: needs {need}",
                    Crewing.Off => "Unmanned: auto-crew off",
                    _ => null
                };
            }
            NotifyCrew(b,c,state,c.Reason);
        }

        void NotifyCrew(Structure b,Crew c,Crewing state,string reason)
        {
            var old=c.State;
            c.State=state;
            if (state == old || state is Crewing.Manned or Crewing.OnTheWay) return;
            if (c.Watch!=null && state==Crewing.Off) return;
            if (c.NotifiedAt >= 0 && Ticks - c.NotifiedAt < 1200) return;
            c.NotifiedAt = Ticks;
            Desk(b.BuiltBy).LogAt(Ticks,$"{b.Service?.Name ?? b.Name} / {reason}",true,b.Center);
        }
    }
}
