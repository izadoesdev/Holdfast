using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed class MedbayReport
    {
        internal readonly Site Site;
        internal StaffRequest Request;
        readonly List<Person> patients=new();

        internal MedbayReport(Site site) { Site=site; }

        public bool Requested => Request is { Cancelled:false };
        public Production Order => Requested ? Request.Training : null;
        public Group Team => Requested ? Request.Assigned : null;
        public string Status => Site?.Capture>0 ? "Care paused" : !Requested ? "No team ordered" :
            Order!=null ? Order.BlockedSince>=0 ? "FOB exit blocked" : Order.Waiting ? "Queued" : "Training" :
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

        internal void Admit(Person p,int tick)
        {
            if (p.Medbay!=this)
            {
                p.Medbay?.patients.Remove(p);
                patients.Add(p);
                p.Medbay=this;
                p.CriticalCare=false;
            }
            p.CriticalCare|=p.Health==Condition.Unable;
            p.TreatedAt=tick;
        }

        // Settle after every helper has acted, even if a medic applied the
        // final dressing before the patient's own turn this tick.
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
        internal int TreatedAt;
        internal bool CriticalCare;
    }

    public sealed partial class Skirmish
    {
        readonly List<MedbayReport> medbays=new();
        static readonly MedbayReport unstaffed=new(null);

        public MedbayReport Medbay(Site site) => Ward(site,false) ?? unstaffed;

        MedbayReport Ward(Site site,bool create)
        {
            foreach (var ward in medbays) if (ward.Site==site) return ward;
            if (!create) return null;
            var report=new MedbayReport(site);
            medbays.Add(report);
            return report;
        }

        static Vector2 CarePoint(Site site,Vector2 from) =>
            site.Position+(from-site.Position).normalized*(site.Plan.Radius+2);

        // Only the fastest available service supplies base aid. In overlapping
        // medbays credit the nearer one, keeping the treatment rate unchanged.
        void BaseCare(Force f,Person p)
        {
            float seconds=Parked(f.Side,Role.Ambulance,p.Position) ? 6 : float.PositiveInfinity;
            float nearest=float.PositiveInfinity;
            Site provider=null;
            foreach (var site in f.Sites)
            {
                if (site.Lost || site.Capture>0 || !site.Plan.ProvidesCare || site.Host?.Collapsed==true) continue;
                int reach=f.CareReach(site);
                float distance=DistanceSquared(p.Position,site.Position);
                if (distance>=reach*reach) continue;
                float duration=site.Type==Works.Clinic ? (site.Host==null ? 4 : 5) : site==f.Sites[0] ? 5 : 12;
                if (site.Type==Works.Outpost) duration/=1+f.Bonus(Tech.Dispensary)/100f;
                if (duration>seconds || duration==seconds && distance>=nearest) continue;
                seconds=duration;
                nearest=distance;
                provider=site;
            }
            if (!float.IsFinite(seconds)) return;
            if (PlayerSide(f.Side) && provider?.Type==Works.Clinic && p.Team.Stats.Human) Ward(provider,true).Admit(p,Ticks);
            p.ReceiveAid(f.CareRate*Step/seconds);
        }

        bool AvailableMedbay(Site site) => site is { Type:Works.Clinic, Lost:false } && PlayerSide(site.Side) &&
            site.Host?.Collapsed!=true && Of(site.Side).Sites.Contains(site);

        public string SendToCare(Group group,Site site) => SendToCare(group,site,null);

        string SendToCare(Group group,Site site,StaffRequest staffing)
        {
            if (!AvailableMedbay(site) || site.Capture>0) return "Medbay unavailable";
            if (!Orderable(group) || group.Side!=site.Side || !group.Stats.Human) return "Group unavailable";
            int reach=Of(site.Side).CareReach(site);
            if (!Map.Routes.NearestReachable(group.Position,CarePoint(site,group.Position),Travel.Foot,out var at,6) ||
                DistanceSquared(at,site.Position)>=reach*reach || !Move(group,at,false,default,staffing))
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
            int reach=Of(site.Side).CareReach(site);
            if (group.Issued>0 && DistanceSquared(team.Position,site.Position)<reach*reach)
            { request.Waiting="On duty"; return; }
            if (Ticks<request.Due || !team.Leader.Mobile) return;
            request.Due=Ticks+5*Production.TicksPerSecond;
            if (SendToCare(group,site,request)!=null)
            { request.Waiting="Route blocked"; return; }
            request.Waiting="En route";
        }
    }
}
