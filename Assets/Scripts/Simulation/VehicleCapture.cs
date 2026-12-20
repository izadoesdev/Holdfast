using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        internal const int CaptureTicks=8*Production.TicksPerSecond;
        internal static int CaptureCost(Profile vehicle) => (vehicle.Cost+3)/4;

        sealed class VehicleClaim
        {
            internal Group Squad;
            internal Person Hull;
            internal int Order, Progress;
        }

        readonly List<VehicleClaim> vehicleClaims=new();

        internal void AbandonVehicle(Person hull)
        {
            if (hull==null || !hull.Mobile || hull.Team.Stats.Human || hull.Team.Wiped || hull.Team.Isolated ||
                (uint)hull.Key>=people.Count || people[hull.Key]!=hull ||
                hull.Injuries>=Profile.Durability(hull.Team.Role)) return;

            var team=hull.Team;
            StopWork(team);
            if (Profile.Battery(team.Role) && team.LaidAt>=0) team.PackBattery(Ticks);
            team.Mission=null;
            team.ForcedTarget=null;
            team.Accepted=default;
            team.Destination=hull.Position;
            team.LastReceived=Desk(team.Side).Units[team.Id].Issued;
            hull.StandDown(Ticks);
            hull.Health=Condition.Unable;
            hull.DamageTick=Ticks;
            Retire(team,RadioFor(team.Side));
            // The normal emergency exit retries until every passenger has a safe landing.
            if (team.Stats.Seats>0) transporting=true;
        }

        bool AbandonedHull(Person hull) => hull.Health==Condition.Unable && hull.Team.Wiped && hull.HullPresent(Ticks);

        // The aircraft's separate camera feed cannot publish targets to the ground view.
        bool HullInSight(Person hull,int side) => hull.Team.Side==side ? Observed(hull.Team,hull.Position,aerial:false) :
            Visible(hull,side,record:false);

        internal static string CaptureExpense(Force f,Profile vehicle)
        {
            if (!f.Offers(vehicle)) return "No trained crew for this vehicle";
            if (f.Count+f.Reserved>=f.Slots) return "Needs a unit slot";
            return OrderCheck.Cost(f,CaptureCost(vehicle),vehicle.Personnel).Error;
        }

        bool AtHull(Person p,Person hull) => !p.Inside && DistanceSquared(p.Position,hull.Position)<=7*7 &&
            Map.Routes.OpenSegment(p.Position,hull.Position,Travel.Foot);

        bool CaptureHands(Section squad,out int fit,Person hull=null)
        {
            fit=0;
            int ready=0;
            foreach (var p in squad.People)
            {
                if (!Town.CanHold(p) || p.Inside || p.Pinned || p.InCare) continue;
                ++fit;
                if (hull!=null && (!p.HasTeamOrder || p.TravelPending || p.UnderFire(Ticks) ||
                    Ticks<p.DiveUntil || !AtHull(p,hull))) continue;
                if (++ready==2) return true;
            }
            return false;
        }

        internal string CaptureOrder(Group unit,Vector2 at,bool apply)
        {
            if (!Orderable(unit) || unit.Role is not (Role.Line or Role.Guard or Role.Engineer))
                return "Select infantry, gunners or engineers";
            if (!Map.Size.Inside(at)) return "Choose a point inside the district";
            var squad=Team(unit);
            if (unit.Boarding!=null || unit.Posted || unit.PendingWork!=null || squad.Work!=null ||
                squad.InboundOrder || squad.Garrison!=null || squad.Wiped || !CaptureHands(squad,out _))
                return "Needs two fit soldiers free on foot";

            Person hull=null;
            float best=6*6;
            foreach (var candidate in vehicles)
            {
                float gap=DistanceSquared(candidate.Position,at);
                if (gap>=best || !AbandonedHull(candidate) || !HullInSight(candidate,unit.Side)) continue;
                best=gap;
                hull=candidate;
            }
            if (hull==null) return "Choose a visible abandoned vehicle";
            if (CaptureExpense(squad.Company,hull.Team.Stats) is string error) return error;
            foreach (var claim in vehicleClaims)
                if (claim.Hull==hull && claim.Squad.Side==unit.Side && claim.Order==claim.Squad.Issued)
                    return "Already securing this vehicle";

            // Check terrain only. An unseen vehicle must never change the order preview.
            Vector2 door=default;
            best=float.PositiveInfinity;
            for (int face=0;face<3;face++)
            {
                var point=TransportPoint(hull.Team,face,0,0);
                float gap=DistanceSquared(point,squad.Position);
                if (gap>=best || !Map.Routes.OpenSegment(point,hull.Position,Travel.Foot) ||
                    !Map.Routes.Reachable(squad.Position,point,Travel.Foot)) continue;
                best=gap;
                door=point;
            }
            if (float.IsPositiveInfinity(best)) return "No clear approach to the vehicle";
            if (apply)
            {
                Transmit(squad,Intent.Move,door,"Secure "+squad.Company.UnitName(hull.Team.Stats),purpose:MovePurpose.Board);
                vehicleClaims.Add(new VehicleClaim { Squad=unit, Hull=hull, Order=unit.Issued });
            }
            return null;
        }

        internal void StepCapture()
        {
            // A fresh hit leaving one point of armour can force even a surviving crew out.
            foreach (var p in vehicles)
                if (p.DamageTick==Ticks-1 && p.Mobile && p.Injuries>0 && !p.LethalHitPending &&
                    p.Injuries+1==Profile.Durability(p.Team.Role)) AbandonVehicle(p);

            for (int i=vehicleClaims.Count-1;i>=0;--i)
                if (!SecureVehicle(vehicleClaims[i])) vehicleClaims.RemoveAt(i);
        }

        bool SecureVehicle(VehicleClaim claim)
        {
            var g=claim.Squad;
            var squad=Team(g);
            var hull=claim.Hull;
            if (g.Issued!=claim.Order || squad.Safe || squad.Wiped || squad.Riding!=null || !AbandonedHull(hull))
                return false;
            if (squad.AwaitingOrder(g)) return true;
            if (squad.LastOrder!=claim.Order || squad.Reply is OrderReply.Refused or OrderReply.Unreachable)
                return false;

            bool ready=CaptureHands(squad,out int fit,hull) && !HasRiders(hull.Team) && HullInSight(hull,g.Side);
            if (ready)
                foreach (var other in people)
                    if (other.Team.Side!=g.Side && Town.CanHold(other) && AtHull(other,hull))
                    {
                        ready=false;
                        break;
                    }
            if (!ready)
            {
                claim.Progress=0;
                if (fit<2)
                {
                    Desk(g.Side).LogAt(Ticks,$"{g.Call} / Capture stopped / Needs two fit soldiers",position:g.Position);
                    return false;
                }
                return squad.Reply!=OrderReply.Short || squad.MembersInTransit;
            }
            if (++claim.Progress<CaptureTicks) return true;

            var f=squad.Company;
            var stats=hull.Team.Stats;
            var desk=Desk(g.Side);
            if (CaptureExpense(f,stats) is string error)
            {
                desk.LogAt(Ticks,$"{g.Call} / Capture stopped / {error}",true,hull.Position);
                return false;
            }
            f.Supplies-=CaptureCost(stats);
            f.Personnel-=stats.Personnel;
            var vehicle=Add(g.Side,stats,NextCall(f,stats.Family,stats),hull.Position,captured:hull);
            desk.LogAt(Ticks,$"{g.Call} secured {vehicle.Call}",position:hull.Position);
            return false;
        }

        // A new roster entry keeps old orders and radio packets on the retired identity.
        // Move the stores before the first roll call, including a partly spent volley.
        void TransferHull(Section team,Person source)
        {
            var hull=team.Leader;
            team.Destination=source.Position;
            hull.TravelWith(source.Position,source.Facing);
            hull.TurretFacing=hull.PreviousTurret=source.TurretFacing;
            hull.GunSlope=source.GunSlope;
            hull.Injuries=source.Injuries;
            hull.Ammo=source.Ammo;
            hull.BlastAmmo=source.BlastAmmo;
            hull.PersonalFeed=source.PersonalFeed;
            hull.NextRound=source.NextRound;
            team.Reserve=source.Team.Reserve;
            team.NextMortar=source.Team.NextMortar;
            team.VolleySpent=source.Team.VolleySpent;
            team.VolleyReset=source.Team.VolleyReset;
            team.PackUntil=source.Team.PackUntil;
            source.Scrapped=true;
            source.Ammo=source.BlastAmmo=source.Team.Reserve=0;
            source.PersonalFeed=default;
            team.LocalReports[0]=new PersonReport(hull,Ticks);
            indexed=-1;
        }

        internal void HashCapture(ref LanHash h)
        {
            h.Add(vehicleClaims.Count);
            foreach (var claim in vehicleClaims)
            {
                h.Add(claim.Squad.Side); h.Add(claim.Squad.Id); h.Add(claim.Order);
                h.Add(claim.Hull.Key); h.Add(claim.Progress);
            }
        }

        internal void CaptureMarks(List<(Vector2 at,Profile stats,int progress)> marks)
        {
            marks.Clear();
            foreach (var hull in vehicles)
            {
                if (!AbandonedHull(hull) || !HullInSight(hull,Viewer)) continue;
                int progress=-1;
                foreach (var claim in vehicleClaims)
                    if (claim.Hull==hull && claim.Squad.Side==Viewer && claim.Order==claim.Squad.Issued)
                        progress=claim.Progress;
                marks.Add((hull.Position,hull.Team.Stats,progress));
            }
        }
    }
}
