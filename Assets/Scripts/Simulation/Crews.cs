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
            if (b == null || !Crewed(b)) return;
            var c = CrewOf(b);
            c.Auto = on;
            Desk(b.BuiltBy).LogAt(Ticks,$"{b.Name} / auto-crew {(on ? "on" : "off")}");
        }

        // The explicit order: man it now from anyone free, however far.
        public string Man(Structure b,int side=1)
        {
            if (b == null || !Crewed(b) || b.Collapsed || b.BuiltBy != side) return "Nothing to man";
            if (b.Inside>0 && b.Side==b.BuiltBy) return "Already staffed";
            if (IncomingCrew(b)!=null) return "A crew is already on the way";
            var c = CrewOf(b);
            if (Staff(b,c,float.PositiveInfinity)) return null;
            return c.Reason;
        }

        internal bool NeedsCrew(Structure b) => crews.TryGetValue(b,out var crew) &&
            crew.State==Crewing.Unmanned && crew.Watch==null;

        // Label text: null when the work is manned and stocked.
        public string CrewStatus(Structure b)
        {
            if (b == null || b.Collapsed || !Crewed(b) || !crews.TryGetValue(b,out var c)) return null;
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
            if (all.Count == 0) return;
            for (int tries = 0; tries < 8; ++tries)
            {
                var b = all[crewCursor++ % all.Count];
                if (!Crewed(b) || b.Collapsed) continue;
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
            if (b.Inside > 0 && b.Side == b.BuiltBy) { Set(b,c,Crewing.Manned,null); c.Lost = false; return; }
            c.Team=IncomingCrew(b);
            if (c.Team!=null)
            {
                Set(b,c,Crewing.OnTheWay,c.Team);
                return;
            }
            if (b.Service is { Type: Works.Outpost } post &&
                PostVacancies(Of(post.Side),post)<b.Capacity)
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
            Staff(b,c,CrewReach);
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

        bool Staff(Structure b,Crew c,float reach)
        {
            int side = b.BuiltBy;
            var desk = Desk(side);
            Section best = null;
            float top = float.PositiveInfinity;
            foreach (var g in desk.Units)
            {
                // Only units headquarters believes are free: reported, fit,
                // on foot, without an order in hand or a building to hold.
                if (!g.Ready || g.ReportedAt < 0 || !g.AllowsDispatch || g.EnRoute || g.Busy || g.Party >= 0 || !g.Stats.Human ||
                    g.Posted || g.Role is Role.Medic or Role.Mole) continue;
                // A planned halt can outlast the recent-order grace period.
                // Don't let automatic staffing divert a group between waypoints.
                if (float.IsFinite(reach) && (g.OrderedAt > 0 && Ticks - g.OrderedAt < 1200 ||
                    Planner(side<0 ? Rival : Company)?.Committed(g.Id)==true)) continue;
                var s = Teams(side)[g.Id];
                if (s.Wiped || s.InboundOrder || s.Work != null || s.Queue.Count > 0) continue;
                float d = Vector2.Distance(g.Position,b.Door);
                // Builders only on an explicit order, so construction carries on.
                if (g.Role is Role.Engineer or Role.Specialist)
                {
                    if (!float.IsPositiveInfinity(reach)) continue;
                    d += 40;
                }
                if (d > reach || d >= top) continue;
                top = d;
                best = s;
            }
            if (best == null)
            {
                Set(b,c,c.Lost ? Crewing.CrewDown : Crewing.Unmanned,null);
                return false;
            }
            HoldPosition(best,b,side<0 && b.Service==null ? "Man "+b.Name : null);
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
