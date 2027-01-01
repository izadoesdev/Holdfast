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
                if (!p.CriticalCare) return p.Aid;
                float control=Laws.AidSeconds(p.WoundSite,Condition.Unable,true);
                float dress=Laws.AidSeconds(p.WoundSite,Condition.Injured,true);
                return (p.Health==Condition.Unable ? p.Aid*control : control+p.Aid*dress)/(control+dress);
            }
        }

        internal static void Treat(Person p,MedbayReport ward,int tick,bool medical=false)
        {
            if (p.Medbay!=ward)
            {
                p.Medbay?.patients.Remove(p);
                ward?.patients.Add(p);
                p.Medbay=ward;
                p.CriticalCare=false;
            }
            p.CriticalCare|=p.Health==Condition.Unable;
            if (p.Health==Condition.Unable && (p.Aid==0 || p.TreatedAt!=tick-1))
                p.PressureAt=tick+Laws.PressureTicks(medical)-1;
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
        internal int TreatedAt=-1, PressureAt;
        internal bool CriticalCare;
    }

    public sealed partial class Skirmish
    {
        public readonly Medbays Wards;

        public sealed class Medbays
        {
            [LanLocal("Owning battle")] readonly Skirmish game;
            readonly List<MedbayReport> all=new();
            static readonly MedbayReport unstaffed=new(null,null);

            internal Medbays(Skirmish game) => this.game=game;

            public MedbayReport Of(Site site) => Ward(site,false) ?? unstaffed;

            internal MedbayReport Ward(Site site,bool create)
            {
                foreach (var ward in all) if (ward.Site==site) return ward;
                if (!create) return null;
                var report=new MedbayReport(site,game.Of(site.Side));
                all.Add(report);
                return report;
            }

            // The card asks every frame. Only a new approach or a change to the open wards needs a route search.
            [LanLocal("Rechecked before choosing care")] readonly List<Site> openClinics=new();
            [LanLocal("Route lookup by position, revision and open clinics")] (Vector2 from,int revision,Site site) careChoice;

            internal Site For(Group group)
            {
                var force=game.Of(group.Side);
                int revision=game.Map.Routes.RevisionOf(Travel.Foot),count=0;
                bool changed=!careChoice.from.Equals(group.Position) || careChoice.revision!=revision;
                foreach (var site in force.Sites)
                {
                    if (site.Side!=force.Side || !site.Plan.Medical || !ServiceOpen(site)) continue;
                    if (count==openClinics.Count) { openClinics.Add(site); changed=true; }
                    else if (openClinics[count]!=site) { openClinics[count]=site; changed=true; }
                    count++;
                }
                if (count<openClinics.Count) { openClinics.RemoveRange(count,openClinics.Count-count); changed=true; }
                if (changed)
                    careChoice=(group.Position,revision,CareDestination(game.Map,force,group.Position,openClinics)?.Site);
                return careChoice.site;
            }

            bool Available(Site site) => site is { Plan: { Medical:true }, Lost:false } && game.PlayerSide(site.Side) &&
                site.Host?.Collapsed!=true && game.Of(site.Side).Sites.Contains(site);

            internal string Send(Group group,Site site,StaffRequest staffing=null)
            {
                if (!Available(site) || site.Capture>0) return "This medbay is lost or under attack";
                if (group?.Stats.Human==false) return "Only infantry use the medbay";
                if (!game.Orderable(group) || group.Side!=site.Side) return game.UnitError(group) ?? "This squad can't do it now";
                if (!CareEntry(game.Map,game.Of(site.Side),site,group.Position,out var at) || !game.Move(group,at,false,default,staffing))
                    return "No clear route to the medbay";
                return null;
            }

            public string Request(Site site,bool on)
            {
                if (game.Winner!=0) return "Battle over";
                if (!Available(site)) return "This medbay is lost or under attack";
                var ward=Ward(site,on);
                if (ward==null || ward.Requested==on) return null;
                if (on)
                {
                    ward.Request=new StaffRequest(Role.Medic,game.Ticks);
                    Staff(ward);
                }
                else Release(ward);
                return null;
            }

            void Release(MedbayReport ward)
            {
                game.RefundTraining(ward.Request);
                // Cancel a dispatch still travelling to a lost or released bay.
                // Leave active care and any later player order alone.
                if (ward.Team is Group group && group.Issued>0)
                {
                    var team=ward.Request.Team;
                    if (game.Orderable(group) && (team.AwaitingOrder(group) || team.MembersInTransit || HelpingPatient(team)))
                        game.Transmit(team,Intent.SupplyWait,group.Position,"End medbay assignment",finishCare:true);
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

            internal void Step()
            {
                foreach (var ward in all)
                {
                    ward.Review(game.Ticks);
                    if (ward.Request==null) continue;
                    // A later player order releases the team and ends the standing
                    // purchase. Only a loss should automatically buy a replacement.
                    if (!ward.Requested || !Available(ward.Site)) Release(ward);
                    else Staff(ward);
                }
            }

            void Staff(MedbayReport ward)
            {
                var request=ward.Request;
                var site=ward.Site;
                var team=request.Team;
                if (team==null)
                {
                    if (request.Training!=null) return;
                    if (site.Capture>0 || game.Ticks<request.Due) return;
                    request.Due=game.Ticks+Production.TicksPerSecond;
                    request.Waiting=game.Purchase(game.Of(site.Side),Profile.Roster[(int)Role.Medic],request:request).Error;
                    return;
                }
                if (team.Wiped || team.Safe)
                {
                    if (game.ReplacementWaits(request,site)) return;
                    request.Assign(null,null);
                    request.Waiting="Replacement requested";
                    return;
                }
                var group=request.Assigned;
                if (site.Capture>0 || team.AwaitingOrder(group)) return;
                if (HelpingPatient(team)) { request.Waiting="Helping wounded"; return; }
                if (team.MembersInTransit)
                {
                    request.Waiting=team.Leader.HeldUp ? "Route blocked" : group.Issued==0 ? "Leaving base" : "En route";
                    return;
                }
                if (group.Issued>0 && InCareRange(game.Of(site.Side),site,team.Position,out _))
                { request.Waiting="On duty"; return; }
                if (game.Ticks<request.Due || !team.Leader.Mobile) return;
                request.Due=game.Ticks+5*Production.TicksPerSecond;
                if (Send(group,site,request)!=null)
                { request.Waiting="Route blocked"; return; }
                request.Waiting="En route";
            }

            internal void State(ref LanHash h)
            {
                h.Add(all.Count);
                foreach (var ward in all)
                {
                    h.Add(ward.Site.Side); h.Add(game.Of(ward.Site.Side).Sites.IndexOf(ward.Site));
                    h.Add(ward.Treating); h.Staff(ward.Request);
                }
            }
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
        internal static (Site Site,Vector2 Point)? CareDestination(Battlefield map,Force force,Vector2 from,List<Site> clinics=null)
        {
            (Site,Vector2)? best=null;
            float nearest=float.PositiveInfinity;
            foreach (var site in clinics ?? force.Sites)
            {
                if (site.Side!=force.Side || !site.Plan.TakesPatients || !ServiceOpen(site)) continue;
                if (clinics!=null && InCareRange(force,site,from,out _)) return (site,from);
                if (!CareEntry(map,force,site,from,out var at)) continue;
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

        // Every one of them, not only the middle of the squad.
        internal static bool WoundedInCare(Force f,Site site,Group g)
        {
            foreach (var p in g.Reports)
                if (p.Condition is Condition.Injured or Condition.Unable && !InCareRange(f,site,p.Position,out _)) return false;
            return true;
        }

        internal static bool BeginFieldAid(Person patient,int tick,bool medical)
        {
            if (!patient.Grounded || patient.TreatedAt==tick) return false;
            // A medic can step first. Leave the clinic its treatment and patient record.
            if (patient.Team.Company is Force f && !patient.Team.Isolated && !patient.UnderFire(tick))
                foreach (var site in f.Sites)
                    if (site.Plan.Medical && ServiceOpen(site) && InCareRange(f,site,patient.Position,out _))
                        return false;
            MedbayReport.Treat(patient,null,tick,medical);
            return true;
        }

        bool RepairReady(Section unit)
        {
            var hull=unit.Leader;
            return hull.Mobile && !hull.Airborne && !unit.Wiped && !unit.Isolated && Parked(unit) && unit.Work==null &&
                hull.Target?.Team.Stats.Unarmed!=false && !hull.UnderFire(Ticks) && hull.PendingArmorDamage<=0 &&
                Ticks>=hull.FireUntil && (hull.DamageTick<0 || Ticks-hull.DamageTick>=4*Production.TicksPerSecond);
        }

        // Field crews already credit each tick worked until a new order reaches them.
        void RepairHull(Force f,Section unit)
        {
            var hull=unit.Leader;
            if (Engineering.Repairing(unit)) return;
            if (!RepairReady(unit) || (hull.Flight!=null ? Landing.PadAt(f,hull.Position)==null :
                ServiceSite(f,hull.Position,repair:true)==null && ServiceTruck(f,hull.Position,repair:true)==null))
                return;
            MendHull(unit,null,ServiceInterval);
        }

        internal float RepairShare(Section vehicle)
        {
            var hull=vehicle.Leader;
            int setup=hull.Setup(hull.Repairer,Ticks);
            int size=Mathf.Max(hull.RepairSize,hull.RepairPoints);
            float point=Laws.RepairSeconds(false,vehicle.CrewSize);
            float left=(hull.RepairPoints-hull.Aid)*point+(Laws.RepairSetup-setup)*Step;
            return 1-left/(Laws.RepairSetup*Step+size*point);
        }

        internal int RepairLeft(Group unit,Group target)
        {
            var vehicle=Team(target);
            var hull=vehicle.Leader;
            int fitters=0;
            foreach (var p in Team(unit).People)
                if (p.Mobile && p.Health==Condition.Fit && !p.InCare && ++fitters==Fitters) break;
            float seconds=(Laws.RepairSetup-hull.Setup(unit.Id,Ticks))*Step;
            var crew=hull.Crew;
            for (int n=0;n<hull.RepairPoints;n++)
            {
                float hands=Laws.RepairHands(vehicle.CrewSize-crew.Wounded,fitters,unit.Role,vehicle.Company.Faction);
                seconds+=(n==0 ? 1-hull.Aid : 1)*Laws.RepairSeconds(crew.TrackBroken,hands);
                crew.Treat();
            }
            return Mathf.CeilToInt(seconds);
        }

        void MendHull(Section unit,Section field,int ticks)
        {
            var f=unit.Company;
            var hull=unit.Leader;
            int price=unit.RepairCost;
            if (f.Supplies<price) return;
            int repairer=field?.Id ?? -1;
            hull.Prepared=hull.Setup(repairer,Ticks);
            hull.Repairer=repairer;
            hull.LastRepair=Ticks;
            hull.RepairSize=Mathf.Max(hull.RepairPoints,hull.RepairSize);
            if (hull.Prepared<Laws.RepairSetup)
            {
                int used=Mathf.Min(ticks,Laws.RepairSetup-hull.Prepared);
                hull.Prepared+=used;
                ticks-=used;
                if (ticks==0) return;
            }
            int fitters=0;
            if (field!=null)
                foreach (var p in field.People) if (p.Duty==Duty.Working) ++fitters;
            hull.Aid+=ticks*Step/Laws.RepairSeconds(hull.Crew.TrackBroken,
                Laws.RepairHands(unit.CrewSize-hull.Crew.Wounded,fitters,field?.Role ?? default,f.Faction));
            if (hull.Aid<1) return;
            f.Supplies-=price;
            if (hull.Injuries>0) --hull.Injuries;
            if (hull.Crew.Disabled) unit.Respond("Repaired");
            hull.Crew.Treat();
            if (hull.RepairPoints==0) hull.RepairSize=0;
            hull.Aid=hull.RepairPoints>0 ? hull.Aid-1 : 0;
            unit.NextReport=Ticks+1;
        }

        // Only the fastest available service supplies base aid. In overlapping
        // medbays credit the nearer one, keeping the treatment rate unchanged.
        void BaseCare(Force f,Person p)
        {
            // Vehicles never take aid. One treatment per person per tick.
            if (!p.Team.Stats.Human || !p.Grounded || p.TreatedAt==Ticks) return;
            var vehicle=ParkedAmbulance(f.Side,p.Position);
            bool medical=vehicle!=null;
            float nearest=float.PositiveInfinity;
            Site provider=null;
            foreach (var site in f.Sites)
            {
                if (!site.Plan.ProvidesCare || !ServiceOpen(site) ||
                    !InCareRange(f,site,p.Position,out float distance)) continue;
                bool clinic=site.Plan.Medical;
                if (medical && !clinic || medical==clinic && distance>=nearest) continue;
                medical=clinic;
                nearest=distance;
                provider=site;
            }
            if (provider==null && vehicle==null && (p.Duty==Duty.Evacuated || !FieldStationAt(f,p.Position))) return;
            var ward=PlayerSide(f.Side) && provider?.Plan.Medical==true ? Wards.Ward(provider,true) : null;
            MedbayReport.Treat(p,ward,Ticks,medical);
            Person helper=provider==null ? vehicle : null;
            if (ward?.Request?.Team is { Wiped:false } staff && staff.Leader.Mobile && staff.Leader.Grounded &&
                InCareRange(f,provider,staff.Leader.Position,out _)) helper=staff.Leader;
            p.ReceiveAid(Step/Laws.AidSeconds(p.WoundSite,p.Health,medical),helper,Ticks);
        }
    }
}
