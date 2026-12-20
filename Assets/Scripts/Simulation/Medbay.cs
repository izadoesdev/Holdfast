using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed class MedbayReport
    {
        readonly Force force;
        internal readonly Site Site;
        internal StaffRequest Request;
        readonly List<Person> patients=new();

        internal MedbayReport(Site site,Force force) { Site=site; this.force=force; }

        public bool Requested => Request is { Cancelled:false };
        public Production Order => Requested ? Request.Training : null;
        public Group Team => Requested ? Request.Assigned : null;
        public string Status => Site?.Capture>0 ? "Care paused" : !Requested ? "No team ordered" :
            Order is Production order ? force.DispatchEstimate(order).blocked ?? (order.Waiting ? "Queued" : "Training") :
            Request.Waiting ?? "Requested";
        public int Treating => patients.Count;
        public int Recovered { get; private set; }
        public string Patient => Treating==0 ? null : patients[0].Name;
        public float Progress
        {
            get
            {
                if (Treating==0) return 0;
                var p=patients[0];
                // An incapacitated patient first stabilizes, then heals.
                return p.CriticalCare ? (p.Aid+(p.Health==Condition.Unable ? 0 : 1))*.5f : p.Aid;
            }
        }

        internal static void Treat(Person p,MedbayReport ward,int tick)
        {
            if (p.Medbay!=ward)
            {
                p.Medbay?.patients.Remove(p);
                ward?.patients.Add(p);
                p.Medbay=ward;
                p.CriticalCare=false;
            }
            p.CriticalCare|=p.Health==Condition.Unable;
            p.TreatedAt=tick;
        }

        // Only credit recoveries still assigned to this ward at the end of the tick.
        internal void Review(int tick)
        {
            for (int i=patients.Count-1;i>=0;i--)
            {
                var p=patients[i];
                if (p.TreatedAt==tick && p.Health is Condition.Injured or Condition.Unable) continue;
                if (p.Health==Condition.Fit) ++Recovered;
                p.Medbay=null;
                patients.RemoveAt(i);
            }
        }
    }

    internal sealed partial class Person
    {
        internal MedbayReport Medbay;
        internal int TreatedAt=-1;
        internal bool CriticalCare;
    }

    public sealed partial class Skirmish
    {
        readonly List<MedbayReport> medbays=new();
        static readonly MedbayReport unstaffed=new(null,null);

        public MedbayReport Medbay(Site site) => Ward(site,false) ?? unstaffed;

        MedbayReport Ward(Site site,bool create)
        {
            foreach (var ward in medbays) if (ward.Site==site) return ward;
            if (!create) return null;
            var report=new MedbayReport(site,Of(site.Side));
            medbays.Add(report);
            return report;
        }

        static bool CareEntry(Battlefield map,Force force,Site site,Vector2 from,out Vector2 at)
        {
            var door=site.Position+(from-site.Position).normalized*(site.Plan.Radius+2);
            if (map.Routes.NearestReachable(from,door,Travel.Foot,out at,6) &&
                InCareRange(force,site,at,out _)) return true;
            // A blocked approach can leave another side of the same site accessible.
            return map.Routes.NearestReachable(from,site.Position,Travel.Foot,out at,force.CareReach(site)) &&
                InCareRange(force,site,at,out _);
        }

        // A clear patch on the far side of a wall is not a handoff point.
        // Pick by the reachable entrance, independently of the recruit muster.
        internal static (Site Site,Vector2 Point)? CareDestination(Battlefield map,Force force,Vector2 from)
        {
            (Site,Vector2)? best=null;
            float nearest=float.PositiveInfinity;
            foreach (var site in force.Sites)
            {
                if (site.Side!=force.Side || site.Type is not (Works.Clinic or Works.ForwardBase) ||
                    !ServiceOpen(site) || !CareEntry(map,force,site,from,out var at)) continue;
                float distance=DistanceSquared(from,at);
                if (distance>=nearest) continue;
                nearest=distance;
                best=(site,at);
            }
            return best;
        }

        internal static bool InCareRange(Force f,Site site,Vector2 at,out float distance)
        {
            distance=DistanceSquared(at,site.Position);
            int reach=f.CareReach(site);
            return distance<reach*reach;
        }

        internal static bool BeginFieldAid(Person patient,int tick)
        {
            if (patient.TreatedAt==tick) return false;
            // A medic can step first. Leave the clinic its treatment and patient record.
            if (patient.Team.Company is Force f && !patient.Team.Isolated && !patient.UnderFire(tick))
                foreach (var site in f.Sites)
                    if (site.Type==Works.Clinic && ServiceOpen(site) && InCareRange(f,site,patient.Position,out _))
                        return false;
            MedbayReport.Treat(patient,null,tick);
            return true;
        }

        bool RepairReady(Section unit)
        {
            var hull=unit.Leader;
            return hull.Mobile && !unit.Wiped && !unit.Isolated && Parked(unit) && unit.Work==null &&
                hull.Target==null && !hull.UnderFire(Ticks) && hull.PendingArmorDamage<=0 &&
                Ticks>=hull.FireUntil && (hull.DamageTick<0 || Ticks-hull.DamageTick>=4*Production.TicksPerSecond);
        }

        // One half-second service pass, even when a field crew and a depot overlap.
        void RepairHull(Force f,Section unit)
        {
            var hull=unit.Leader;
            bool field=FieldRepair(unit);
            if (!RepairReady(unit) || !field &&
                ServiceSite(f,hull.Position,repair:true)==null && ServiceTruck(f,hull.Position,repair:true)==null)
            {
                hull.Aid=0;
                return;
            }
            int price=unit.Stats.RepairCost;
            if (f.Supplies<price) return;
            hull.Aid+=field && f.Faction==Faction.Frontier ? 1f/6 : .125f; // Three or four seconds per point.
            if (hull.Aid<1) return;
            hull.Aid=0;
            f.Supplies-=price;
            --hull.Injuries;
            hull.Crew.Treat();
            unit.NextReport=Ticks+1;
        }

        // Only the fastest available service supplies base aid. In overlapping
        // medbays credit the nearer one, keeping the treatment rate unchanged.
        void BaseCare(Force f,Person p)
        {
            // Vehicles never take aid. One treatment per person per tick.
            if (!p.Team.Stats.Human || p.TreatedAt==Ticks) return;
            const float ambulance=6, fieldStation=ambulance*2;
            float seconds=Parked(f.Side,Role.Ambulance,p.Position) ? ambulance : float.PositiveInfinity;
            float nearest=float.PositiveInfinity;
            Site provider=null;
            foreach (var site in f.Sites)
            {
                if (!site.Plan.ProvidesCare || !ServiceOpen(site) ||
                    !InCareRange(f,site,p.Position,out float distance)) continue;
                float duration=site.Type==Works.Clinic ? (site.Host==null ? 4 : 5) : site==f.Sites[0] ? 5 : 12;
                if (duration>seconds || duration==seconds && distance>=nearest) continue;
                seconds=duration;
                nearest=distance;
                provider=site;
            }
            // A Frontier field truck is the slowest care, and not for casualties being carried.
            if (seconds>fieldStation && p.Duty!=Duty.Evacuated && FieldStationAt(f,p.Position))
            {
                seconds=fieldStation;
                provider=null;
            }
            if (!float.IsFinite(seconds)) return;
            var ward=PlayerSide(f.Side) && provider?.Type==Works.Clinic ? Ward(provider,true) : null;
            MedbayReport.Treat(p,ward,Ticks);
            p.ReceiveAid(Step/seconds);
        }

        bool AvailableMedbay(Site site) => site is { Type:Works.Clinic, Lost:false } && PlayerSide(site.Side) &&
            site.Host?.Collapsed!=true && Of(site.Side).Sites.Contains(site);

        public string SendToCare(Group group,Site site) => SendToCare(group,site,null);

        string SendToCare(Group group,Site site,StaffRequest staffing)
        {
            if (!AvailableMedbay(site) || site.Capture>0) return "Medbay unavailable";
            if (!Orderable(group) || group.Side!=site.Side || !group.Stats.Human) return "Group unavailable";
            if (!CareEntry(Map,Of(site.Side),site,group.Position,out var at) || !Move(group,at,false,default,staffing))
                return "No clear route to the medbay";
            return null;
        }

        public string SetMedbayRequest(Site site,bool on)
        {
            if (Winner!=0) return "Battle over";
            if (!AvailableMedbay(site)) return "Medbay unavailable";
            var ward=Ward(site,on);
            if (ward==null || ward.Requested==on) return null;
            if (on)
            {
                ward.Request=new StaffRequest(Role.Medic,Ticks);
                StaffMedbay(ward);
            }
            else ReleaseMedbay(ward);
            return null;
        }

        void ReleaseMedbay(MedbayReport ward)
        {
            RefundTraining(ward.Request);
            // Cancel a dispatch still travelling to a lost or released bay.
            // Leave active care and any later player order alone.
            if (ward.Team is Group group && group.Issued>0)
            {
                var team=ward.Request.Team;
                if (Orderable(group) && (team.AwaitingOrder(group) || team.MembersInTransit || HelpingPatient(team)))
                    Transmit(team,Intent.Hold,group.Position,"Hold",finishCare:true);
            }
            ward.Request.Cancel();
            ward.Request=null;
        }

        static bool HelpingPatient(Section team)
        {
            foreach (var member in team.People)
                if (member.Duty is Duty.Assisting or Duty.Carrying) return true;
            return false;
        }

        void AdvanceMedbays()
        {
            foreach (var ward in medbays)
            {
                ward.Review(Ticks);
                if (ward.Request==null) continue;
                // A later player order releases the team and ends the standing
                // purchase. Only a loss should automatically buy a replacement.
                if (!ward.Requested || !AvailableMedbay(ward.Site)) ReleaseMedbay(ward);
                else StaffMedbay(ward);
            }
        }

        void StaffMedbay(MedbayReport ward)
        {
            var request=ward.Request;
            var site=ward.Site;
            var team=request.Team;
            if (team==null)
            {
                if (request.Training!=null) return;
                if (site.Capture>0 || Ticks<request.Due) return;
                request.Due=Ticks+Production.TicksPerSecond;
                request.Waiting=OrderUnit(Of(site.Side),Role.Medic,request:request);
                return;
            }
            if (team.Wiped || team.Safe)
            {
                request.Assign(null,null);
                request.Waiting="Replacement requested";
                return;
            }
            var group=request.Assigned;
            if (site.Capture>0 || team.AwaitingOrder(group)) return;
            if (HelpingPatient(team)) { request.Waiting="Helping wounded"; return; }
            if (team.MembersInTransit)
            {
                request.Waiting=team.Leader.HeldUp ? "Route blocked" : group.Issued==0 ? "Leaving FOB" : "En route";
                return;
            }
            if (group.Issued>0 && InCareRange(Of(site.Side),site,team.Position,out _))
            { request.Waiting="On duty"; return; }
            if (Ticks<request.Due || !team.Leader.Mobile) return;
            request.Due=Ticks+5*Production.TicksPerSecond;
            if (SendToCare(group,site,request)!=null)
            { request.Waiting="Route blocked"; return; }
            request.Waiting="En route";
        }
    }
}
