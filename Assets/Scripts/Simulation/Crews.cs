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
            public Section Who;
            public int Need;
            public List<StaffRequest> Watch;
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
            var c = CrewOf(b);
            return Staff(b,c,automatic:false) ? null : c.Reason;
        }

        internal bool NeedsCrew(Structure b) => Winner==0 && ActiveCrewWork(b) &&
            crews.TryGetValue(b,out var crew) && crew.Watch==null &&
            crew.State is Crewing.Unmanned or Crewing.CrewDown;

        // Label text: null when the work is manned and stocked.
        public string CrewStatus(Structure b)
        {
            if (!ActiveCrewWork(b) || !crews.TryGetValue(b,out var c)) return null;
            // The outpost label already includes the last reported stock.
            if (c.State == Crewing.Manned) return null;
            if (c.State==Crewing.Unmanned && c.Watch is { Count: >0 })
                return c.Watch[0].Waiting ?? c.Reason;
            return c.Reason;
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
            var team = c.Team;
            if (team!=null && (team.Wiped || Gone(team)))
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
            if (c.Watch!=null)
            {
                Set(b,c,c.Auto && c.Watch.Count>0 ? Crewing.Unmanned : Crewing.Off,null);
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
                if (group.Target!=building.Id || !group.Ready) continue;
                var team=Teams(side)[group.Id];
                if (!team.Wiped && !Gone(team)) return team;
            }
            return null;
        }

        static bool Gone(Section team)
        {
            foreach (var p in team.People) if (p.Mobile) return false;
            return true;
        }

        bool Staff(Structure b,Crew c,bool automatic)
        {
            int side = b.BuiltBy;
            var desk = Desk(side);
            Section best = null;
            float top = float.PositiveInfinity;
            foreach (var g in desk.Units)
            {
                // A mission can start or finish between reports. Both the team
                // and its last report must be clear before it can be reassigned.
                if (!g.Ready || g.ReportedAt<0 || g.ActiveOrder || g.Reserved || g.Party>=0 || !g.Stats.Human ||
                    g.Posted || g.Role==Role.Medic || g.FlightState!=DroneState.Grounded || g.OnMission) continue;
                var s = Teams(side)[g.Id];
                if (s.Wiped || s.InboundOrder || s.Work!=null || s.Mission!=null || s.Queue.Count>0 || Gone(s)) continue;
                float d = Vector2.Distance(g.Position,b.Door);
                // Builders only on an explicit order, so construction carries on.
                if (g.Role is Role.Engineer or Role.Specialist)
                {
                    if (automatic) continue;
                    d += 40;
                }
                if (d>=top) continue;
                if (automatic && (d>CrewReach || s.PendingAssignment.HasValue ||
                    g.OrderedAt>0 && Ticks-g.OrderedAt<1200 ||
                    Planner(Of(side))?.CanSpare(g,desk,Ticks,b.Door)==false)) continue;
                top = d;
                best = s;
            }
            if (best == null)
            {
                Set(b,c,c.Lost ? Crewing.CrewDown : Crewing.Unmanned,null);
                return false;
            }
            HoldPosition(best,b,!PlayerSide(side) && b.Service==null ? "Man "+b.Name : null);
            c.Team = best;
            Set(b,c,Crewing.OnTheWay,best);
            return true;
        }

        // One radio notice when a work stops working or can't be manned, never a stream.
        // The label text is built only when what it says changes: crews are
        // reviewed every tick and must not leave garbage behind each time.
        void Set(Structure b,Crew c,Crewing state,Section who)
        {
            var old = c.State;
            int need = b.Capacity;
            if (state != old || who != c.Who || need != c.Need || c.Reason == null && state != Crewing.Manned)
            {
                c.Who = who;
                c.Need = need;
                c.Reason = state switch
                {
                    Crewing.OnTheWay when who==null => "Reinforcements inbound",
                    Crewing.OnTheWay => c.Lost ? $"Crew down: re-manning ({who.Call})" : $"Manning: {who.Call} on the way",
                    Crewing.CrewDown => $"Crew down: needs {need}",
                    Crewing.Unmanned when c.Watch!=null => "Waiting for requested teams",
                    Crewing.Unmanned => $"Unmanned: needs {need}",
                    Crewing.Off when c.Watch!=null => "Manual staffing",
                    Crewing.Off => "Unmanned: auto-crew off",
                    _ => null
                };
            }
            c.State = state;
            var reason = c.Reason;
            if (state == old || state is Crewing.Manned or Crewing.OnTheWay) return;
            // An empty plan and the grace period after opening are normal.
            if (c.Watch!=null && (state==Crewing.Off || c.Watch.Count>0 && Ticks<c.Watch[0].Due)) return;
            if (c.NotifiedAt >= 0 && Ticks - c.NotifiedAt < 1200) return;
            c.NotifiedAt = Ticks;
            Desk(b.BuiltBy).LogAt(Ticks,$"{b.Service?.Name ?? b.Name} / {reason}",true,b.Center);
        }
    }
}
