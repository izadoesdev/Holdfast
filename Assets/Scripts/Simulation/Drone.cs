using UnityEngine;

namespace Siltline
{
    internal enum DroneState { Grounded, Launching, Scouting, Recalling }

    internal sealed partial class Section
    {
        internal float Flight, PreviousFlight;
        internal Sighting? LastDroneReport;
        internal float DroneYaw, PreviousDroneYaw, RotorTurns, PreviousRotorTurns;
        internal Vector2 DroneLean, PreviousDroneLean;
        internal Vector2 DronePoint, PreviousDronePoint;
        internal bool CanScout(int tick)
        {
            if (Isolated || Safe || Wiped || Work!=null || Garrison!=null || Queue.Count!=0 || !Leader.Mobile)
                return false;
            bool hasOperator=false;
            foreach (var p in People)
            {
                if (!p.Mobile) continue;
                if (p.TravelPending || p.Duty!=Duty.Waiting || p.Inside || p.PostedAt!=null || !p.HasTeamOrder)
                    return false;
                if (!p.Pinned && tick>=p.DiveUntil) hasOperator=true;
            }
            return hasOperator;
        }
    }

    public sealed partial class Skirmish
    {
        internal System.Collections.Generic.List<Section> Drones => Picture(Viewer).Drones;
        internal const float DroneRadius=144, DroneHeight=14, DroneOrbit=42, DroneOrbitRate=.28f;
        internal const float DroneTransferSeconds=3, DroneReleaseHeight=2, DroneSpoolSeconds=.36f;

        // Mavic 3 Enterprise, normal mode. Metres, metres per second and degrees.
        internal const float DroneMotorDiagonal=.3801f, DroneRotorDiameter=.2388f;
        internal const float DroneUnfoldedWidth=.283f, DroneFoldedLength=.221f, DroneFoldedWidth=.0963f;
        internal const float DroneNormalSpeed=15, DroneMaxTilt=30, DroneMaxYawRate=200;
        static readonly float MaxDroneLean=Mathf.Tan(DroneMaxTilt*Mathf.Deg2Rad);

        // Mavic 3M proxy: 173 blade passes per second in hover, two blades per rotor.
        internal const float DroneRotorHz=173*.5f;
        internal const float DroneMotorRadius=.015f; // Motor housing including the arm fairing.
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

        internal Vector2 PatrolPoint(Section s,float ahead=0) =>
            DroneLoop(s.Position,Seconds*DroneOrbitRate+s.Id*2.4f+ahead);

        // The HUD only passes contacts already drawn in the current view.
        internal bool DroneContact(Section s,int key) =>
            (uint)key<(uint)people.Count && people[key].Team.Side!=s.Side && DroneSees(s,people[key]);

        void StepDrone(Section s,Radio radio)
        {
            var record=Desk(s.Side).Units[s.Id];
            bool idle=!s.AwaitingOrder(record) && s.CanScout(Ticks);
            if (!idle && s.Flight==0 && s.PreviousFlight==0) return;
            var previousVelocity=s.Flight==0 ? Vector2.zero : (s.DronePoint-s.PreviousDronePoint)/Step;
            s.PreviousFlight=s.Flight;
            s.PreviousDronePoint=s.Flight==0 ? s.Position : s.DronePoint;
            float speed=Mathf.Max(1,s.Bonus(idle ? Tech.QuickLaunch : Tech.Recall));
            s.Flight=Mathf.MoveTowards(s.Flight,idle ? 1 : 0,speed*Step/DroneTransferSeconds);
            var loop=PatrolPoint(s);
            s.DronePoint=Vector2.Lerp(s.Position,loop,Mathf.SmoothStep(0,1,s.Flight));
            DroneAttitude(s,previousVelocity);

            bool wasScouting=record.Scouting;
            record.FlightState=!idle ? (s.Flight>0 ? DroneState.Recalling : DroneState.Grounded) :
                s.Flight<1 ? DroneState.Launching : DroneState.Scouting;
            if (!record.Scouting) return;
            // Check on arrival, then spread recurring work across the second.
            int interval=Production.TicksPerSecond/Mathf.Max(1,s.Bonus(Tech.Sweep));
            if (wasScouting && (Ticks+s.Id)%interval!=0) return;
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

        internal bool DroneSees(Section s,Person p) =>
            Desk(s.Side).Units[s.Id].Scouting && InDroneView(s.DronePoint,p) && ClearDroneView(s.DronePoint,p);

        static bool InDroneView(Vector2 eye,Person p) => p.Mobile && InDroneFootprint(eye,p);

        static bool InDroneFootprint(Vector2 eye,Person p) =>
            !p.Team.Isolated && (!p.Inside || p.AtPost && p.Building.IsRoof(p.Post)) &&
            DistanceSquared(eye,p.Position)<=DroneRadius*DroneRadius;

        bool ClearDroneView(Vector2 eye,Person p) =>
            Map.ClearSight(eye,DroneHeight,p.Position,p.Team.Stats.Eye+p.FloorHeight,null,p.Inside ? p.Building : null);

        bool DroneSeesPoint(Vector2 eye,Vector2 at,float height) =>
            DistanceSquared(eye,at)<=DroneRadius*DroneRadius &&
            Map.ClearSight(eye,DroneHeight,at,height-Map.Elevation(at));

        internal bool DronePose(Group g,float fraction,out Vector3 point)
        {
            var s=Team(g);
            point=default;
            if (s.Wiped || s.Safe) return false;
            float flight=Mathf.Lerp(s.PreviousFlight,s.Flight,fraction);
            if (flight<=0) return false;
            var at=Vector2.Lerp(s.PreviousDronePoint,s.DronePoint,fraction);
            // Clear the operator, then climb at up to 6 m/s over the normal three seconds.
            point=at.World(Map.Elevation(at)+Mathf.SmoothStep(DroneReleaseHeight,DroneHeight,flight));
            return true;
        }
    }
}
