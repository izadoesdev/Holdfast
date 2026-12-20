using static Siltline.VehicleLibrary;
using UnityEngine;

namespace Siltline
{
    internal enum DroneState { Grounded, Launching, Scouting, Recalling, Diving, Refitting }
    internal enum Patrol { Local, Orbit, Hover, Returning }

    internal sealed partial class Section
    {
        internal float Flight, PreviousFlight;
        internal Sighting? LastDroneReport;
        internal float DroneYaw, PreviousDroneYaw, RotorTurns, PreviousRotorTurns;
        internal Vector2 DroneLean, PreviousDroneLean;
        internal Vector2 DronePoint, PreviousDronePoint;
        internal Patrol DroneTask;
        internal Vector2 PatrolCenter;
        internal int DroneTarget=-1, DroneUntil;

        internal bool CanScout(int tick) => CanScout(tick,out _);

        internal bool CanScout(int tick,out Vector2 pad)
        {
            var leader=Leader;
            pad=leader.Position;
            if (Isolated || Safe || Wiped || Work!=null || !leader.Mobile || Garrison?.Collapsed==true)
                return false;
            bool ring=Garrison?.Service is { Type:Works.Outpost, Lost:false } post && post.Side==Side;
            bool hasOperator=false;
            foreach (var p in People)
            {
                if (!p.Mobile) continue;
                if (!p.HasTeamOrder) return false;
                if (Garrison!=null)
                {
                    if (p.Building!=Garrison || !p.AtPost || p.Duty!=Duty.Holding) return false;
                    if (!ring && !(Garrison.RoofAccess && Garrison.IsRoof(p.Post))) continue;
                }
                else if (p.Building!=null || p.PostedAt!=null) return false;
                else if (p.Duty==Duty.Resting && p.Sheltered && !p.TravelPending)
                {
                    if (p.Health!=Condition.Fit || p.UnderFire(tick)) continue;
                }
                else if (p.TravelPending || p.Duty!=Duty.Waiting)
                {
                    // One operator can keep flying during the other's local spacing adjustment.
                    if (Flight==1 && p.Duty==Duty.Moving && p.Walking && !p.Stalled && !p.InPassage &&
                        (p.Destination-p.Position).sqrMagnitude<=Battlefield.SlotGapSquared) continue;
                    return false;
                }
                if (hasOperator || p.Pinned || p.InCare || p.Gunner || tick<p.DiveUntil || tick<p.GrenadeCoverUntil) continue;
                // The person on the open deck must be able to launch the aircraft.
                if (Garrison!=null) pad=p.Position;
                hasOperator=true;
            }
            return hasOperator;
        }
    }

    public sealed partial class Skirmish
    {
        internal System.Collections.Generic.List<Section> Drones => Picture(Viewer).Drones;
        internal const int DivePrice=75, DroneRefit=60*Production.TicksPerSecond;
        static readonly float MaxDroneLean=Mathf.Tan(DroneMaxTilt*Mathf.Deg2Rad);
        internal static float DroneRotorSpeed(float flight) =>
            Mathf.SmoothStep(0,DroneRotorHz,flight*DroneTransferSeconds/DroneSpoolSeconds);

        // Compress the loop near a board edge instead of clipping a moving
        // point to the border. Keep it continuous through takeoff and recall.
        internal Vector2 DroneLoop(Vector2 home,float angle)
        {
            var low=Map.Size.Clamp(home-Vector2.one*DroneOrbit);
            var high=Map.Size.Clamp(home+Vector2.one*DroneOrbit);
            return (low+high+Vector2.Scale(high-low,new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))))*.5f;
        }

        internal Vector2 PatrolPoint(Section s,float ahead=0) => s.DroneTask==Patrol.Hover ? s.PatrolCenter :
            DroneLoop(s.DroneTask==Patrol.Orbit ? s.PatrolCenter : s.Position,Seconds*DroneOrbitRate+s.Id*2.4f+ahead);

        internal bool DroneJammed(Section s,Vector2 pad) => Jammed(s.Side,pad) || s.Flight>0 && Jammed(s.Side,s.DronePoint);

        bool CanPilot(Group g) => g?.Role==Role.Drone && Orderable(g) && g.Scouting && g.Boarding==null &&
            !Team(g).AwaitingOrder(g) && Team(g).CanScout(Ticks);

        internal string PatrolError(Group g,Vector2 at)
        {
            if (!CanPilot(g)) return "Wait for the drone to launch";
            if (!Map.Size.Inside(at)) return "Outside district";
            return DistanceSquared(Team(g).Position,at)>DroneLink*DroneLink ? "Beyond control range" : null;
        }

        internal string SetPatrol(Group g,Vector2 at,bool hover)
        {
            if (PatrolError(g,at) is string error) return error;
            var s=Team(g);
            s.PatrolCenter=at;
            s.DroneTask=hover ? Patrol.Hover : Patrol.Orbit;
            return null;
        }

        // The HUD passes a resolved roster slot. Replacement keys live outside that range.
        internal bool DroneContact(Section s,int key)
        {
            int index=key>=FirstReplacement ? PersonIndex(key) : key;
            return (uint)index<(uint)people.Count && DroneSees(s,people[index]);
        }

        internal string DiveError(Group g,int key,out bool danger)
        {
            danger=false;
            if (!CanPilot(g)) return "Wait for the drone to launch";
            var s=Team(g);
            int i=PersonIndex(key);
            if (i<0 || !DroneSees(s,people[i])) return "Pick an enemy in drone view";
            var p=people[i];
            if (ProtectedYard(s.Company,p.Position)) return YardNotice;
            if (p.Team.Role is Role.Medic or Role.Ambulance) return "Medical unit";
            danger=Near(p.Position,s.Side,BlastCharge.Rocket.PressureRadius);
            return OrderCheck.Cost(s.Company,DivePrice).Error;
        }

        internal string OrderDive(Group g,int key)
        {
            if (DiveError(g,key,out _) is string error) return error;
            var s=Team(g);
            s.Company.Supplies-=DivePrice;
            s.DroneTarget=key;
            s.PatrolCenter=people[PersonIndex(key)].Position;
            s.DroneUntil=Ticks+12*Production.TicksPerSecond;
            g.FlightState=DroneState.Diving;
            return null;
        }

        // Resolve after movement alongside other overhead bursts, with current hulls and cover.
        void Dive(Section s)
        {
            var g=Desk(s.Side).Units[s.Id];
            if (g.FlightState!=DroneState.Diving) return;
            int i=PersonIndex(s.DroneTarget);
            // Losing the feed freezes the aim point. Never reacquire a runner behind cover.
            if (i>=0 && DroneSees(s,people[i]))
                s.PatrolCenter=people[i].Position;
            else s.DroneTarget=-1;

            var velocity=(s.DronePoint-s.PreviousDronePoint)/Step;
            s.PreviousDronePoint=s.DronePoint;
            s.PreviousFlight=s.Flight;
            s.DronePoint=Vector2.MoveTowards(s.DronePoint,s.PatrolCenter,DroneNormalSpeed*Step);
            if (s.DroneTarget>=0 && Jammed(s.Side,s.DronePoint)) s.DroneTarget=-1;
            const float descent=1.5f;
            float remaining=Vector2.Distance(s.DronePoint,s.PatrolCenter);
            s.Flight=Mathf.MoveTowards(s.Flight,Mathf.Clamp01(remaining/(DroneNormalSpeed*descent)),Step/descent);
            DroneAttitude(s,velocity);
            if (s.Flight>0 || remaining>0) return;

            s.PreviousFlight=0;
            s.DroneTask=Patrol.Local;
            s.DroneTarget=-1;
            s.DroneUntil=Ticks+DroneRefit;
            g.FlightState=DroneState.Refitting;
            AirBurst(s.Company,s.DronePoint,Role.Drone);
        }

        void StepDrone(Section s,Radio radio)
        {
            var record=Desk(s.Side).Units[s.Id];
            if (record.FlightState==DroneState.Diving) return;
            if (record.FlightState==DroneState.Refitting)
            {
                if (Ticks<s.DroneUntil) return;
                record.FlightState=DroneState.Grounded;
            }
            bool idle=s.CanScout(Ticks,out var pad) && record.Boarding==null && !s.AwaitingOrder(record);
            if (idle && s.Flight==0 && Jammed(s.Side,pad)) idle=false;
            if (!idle && s.Flight==0 && s.PreviousFlight==0) return;
            var previousVelocity=s.Flight==0 ? Vector2.zero : (s.DronePoint-s.PreviousDronePoint)/Step;
            s.PreviousFlight=s.Flight;
            s.PreviousDronePoint=s.Flight==0 ? pad : s.DronePoint;
            if (s.DroneTask==Patrol.Local)
            {
                s.Flight=Mathf.MoveTowards(s.Flight,idle ? 1 : 0,Step/DroneTransferSeconds);
                s.DronePoint=Vector2.Lerp(pad,PatrolPoint(s),Mathf.SmoothStep(0,1,s.Flight));
            }
            else
            {
                // A distant aircraft must fly home before descending, even if the crew stops again.
                idle&=s.DroneTask!=Patrol.Returning;
                if (!idle) s.DroneTask=Patrol.Returning;
                var destination=idle ? PatrolPoint(s) : pad;
                s.DronePoint=Vector2.MoveTowards(s.PreviousDronePoint,destination,DroneNormalSpeed*Step);
                if (!idle && Vector2.Distance(s.DronePoint,pad)<=DroneNormalSpeed*DroneTransferSeconds)
                {
                    s.Flight=Mathf.MoveTowards(s.Flight,0,Step/DroneTransferSeconds);
                    if (s.Flight==0) s.DroneTask=Patrol.Local;
                }
            }
            DroneAttitude(s,previousVelocity);

            bool wasScouting=record.Scouting;
            // Return on the aircraft's own navigation. Lose sight on the entry tick, before the sweep.
            if (idle && DroneJammed(s,pad))
            {
                idle=false;
                s.DroneTask=Patrol.Returning;
                if (wasScouting) Desk(s.Side).LogAt(Ticks,s.Call+" / Drone jammed, returning",position:s.DronePoint);
            }
            record.FlightState=!idle ? (s.Flight>0 ? DroneState.Recalling : DroneState.Grounded) :
                s.Flight<1 ? DroneState.Launching : DroneState.Scouting;
            if (!record.Scouting) return;
            if (!wasScouting) record.DroneLaunch=Ticks;
            // Check on arrival, then spread recurring work across the second.
            if (wasScouting && (Ticks+s.Id)%Production.TicksPerSecond!=0) return;
            Sweep(s,radio);
        }

        static void DroneAttitude(Section s,Vector2 previousVelocity)
        {
            var velocity=(s.DronePoint-s.PreviousDronePoint)/Step;
            float yaw=velocity.sqrMagnitude<.01f ? s.DroneYaw : Mathf.Atan2(velocity.x,velocity.y)*Mathf.Rad2Deg;
            s.PreviousDroneYaw=s.PreviousFlight==0 ? yaw : s.DroneYaw;
            s.DroneYaw=Mathf.MoveTowardsAngle(s.PreviousDroneYaw,yaw,Step*DroneMaxYawRate);

            // Tilt the thrust axis into acceleration and against quadratic drag.
            var lean=(velocity-previousVelocity)/(Step*Shell.Gravity)
                +velocity*(velocity.magnitude*MaxDroneLean/(DroneNormalSpeed*DroneNormalSpeed));
            s.PreviousDroneLean=s.PreviousFlight==0 ? Vector2.zero : s.DroneLean;
            s.DroneLean=Vector2.Lerp(s.PreviousDroneLean,Vector2.ClampMagnitude(lean,MaxDroneLean),.25f);

            // Wrap before the step so interpolation keeps complete turns, even on recall.
            s.PreviousRotorTurns=s.RotorTurns%1;
            s.RotorTurns=s.PreviousRotorTurns+(DroneRotorSpeed(s.PreviousFlight)+DroneRotorSpeed(s.Flight))*(Step*.5f);
        }

        internal void Sweep(Section s,Radio radio)
        {
            // Share one fresh map observation per sweep. Never give a soldier
            // a personal sighting or replace a pending order.
            Person found=null;
            var desk=Desk(s.Side);
            if (!desk.Units[s.Id].Scouting) return;
            int oldest=Ticks;
            var area=Nearby(s.DronePoint,DroneRadius);
            for (int y=area.yMin;y<area.yMax;y++)
            for (int x=area.xMin;x<area.xMax;x++)
            for (var p=sectors[y*Columns+x];p!=null;p=p.NextInSector)
            {
                if (p.Team.Side==s.Side || !InDroneView(s.DronePoint,p)) continue;
                if (desk.PendingDroneReports.Contains(p.Key)) continue;
                int seen=desk.Contacts.TryGetValue(p.Key,out var contact) ? contact.At : -1;
                if (seen>=oldest || !ClearDroneView(s.DronePoint,p)) continue;
                if (seen<0)
                {
                    ReportDrone(p);
                    return;
                }
                found=p;
                oldest=seen;
            }
            if (found!=null) ReportDrone(found);

            void ReportDrone(Person contact) => radio.ReportDrone(s,
                new Sighting(contact,Ticks,s.Call),Supported(s));
        }

        internal bool DroneSees(Section s,Person p)
        {
            if (p.Team.Side==s.Side) return false;
            if (Desk(s.Side).Units[s.Id].Scouting)
                return InDroneView(s.DronePoint,p) && ClearDroneView(s.DronePoint,p);
            // During a dive only the locked contact can stay visible.
            return s.DroneTarget==p.Key && Ticks<s.DroneUntil && s.CanScout(Ticks,out var pad) && !DroneJammed(s,pad) &&
                InDroneView(s.DronePoint,p) && !ProtectedYard(s.Company,p.Position) &&
                ClearDroneView(s.DronePoint,p,DroneAltitude(s.Flight));
        }

        static bool InDroneView(Vector2 eye,Person p) =>
            p.Mobile && !p.Team.Isolated && (!p.Inside || p.AtPost && p.Building.IsRoof(p.Post)) &&
            DistanceSquared(eye,p.Position)<=DroneRadius*DroneRadius;

        bool ClearDroneView(Vector2 eye,Person p,float altitude=DroneHeight) =>
            !UnderNet(p) && Map.ClearSight(eye,altitude,p.Position,p.Team.Stats.Eye+p.FloorHeight,null,p.Inside ? p.Building : null);

        static float DroneAltitude(float flight) => Mathf.SmoothStep(DroneReleaseHeight,DroneHeight,flight);

        bool DroneSeesPoint(Vector2 eye,Vector2 at,float height) =>
            DistanceSquared(eye,at)<=DroneRadius*DroneRadius &&
            Map.ClearSight(eye,DroneHeight,at,height-Map.SightBase(at,null));

        bool AirObserves(int side,Vector2 at,float height)
        {
            if (Of(side).Air.Covers(Ticks,at)) return true;
            // A single-player opponent has a roster but no presentation picture.
            foreach (var drone in Picture(side)?.Drones ?? Teams(side))
                if (drone.Role==Role.Drone && Desk(side).Units[drone.Id].Scouting &&
                    drone.CanScout(Ticks) && DroneSeesPoint(drone.DronePoint,at,height)) return true;
            return false;
        }

        internal bool DronePose(Group g,float fraction,out Vector3 point)
        {
            var s=Team(g);
            point=default;
            if (s.Wiped || s.Safe) return false;
            float flight=Mathf.Lerp(s.PreviousFlight,s.Flight,fraction);
            if (flight<=0) return false;
            var at=Vector2.Lerp(s.PreviousDronePoint,s.DronePoint,fraction);
            // Clear the operator, then climb at up to 6 m/s over the normal three seconds.
            float ground=Map.Elevation(at);
            float height=ground+DroneAltitude(flight);
            // Losing the roof post can trigger recall while the terrace is still solid.
            if (flight<1 && g.FlightState!=DroneState.Diving &&
                s.Leader is { Inside:true, Building:{ HasTerrace:true, RoofRemains:true } roof })
            {
                float deck=Map.Natural(roof.Center)+roof.Floor+Structure.RoofLevel;
                height=Mathf.SmoothStep(deck+DroneReleaseHeight,ground+DroneHeight,flight);
            }
            point=at.World(height);
            return true;
        }
    }
}
