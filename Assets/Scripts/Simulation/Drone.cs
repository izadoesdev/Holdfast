using UnityEngine;

namespace Siltline
{
    internal enum DroneState { Grounded, Launching, Scouting, Recalling }

    internal sealed partial class Section
    {
        internal float Flight, PreviousFlight;
        internal Sighting? LastDroneReport;
        internal float DroneYaw, PreviousDroneYaw, Bank;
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
        internal const float DroneRadius=144;
        const float DroneHeight=14, Orbit=42;

        // Compress the loop near a board edge instead of clipping a moving
        // point to the border. Keep it continuous through takeoff and recall.
        internal static Vector2 DroneLoop(Vector2 home,float angle)
        {
            var low=Battlefield.Clamp(home-Vector2.one*Orbit);
            var high=Battlefield.Clamp(home+Vector2.one*Orbit);
            return (low+high+Vector2.Scale(high-low,new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))))*.5f;
        }

        internal Vector2 PatrolPoint(Section s,float ahead=0) =>
            DroneLoop(s.Position,Seconds*.28f+s.Id*2.4f+ahead);

        // The HUD only passes contacts already drawn in the current view.
        internal bool DroneContact(Section s,int key) =>
            (uint)key<(uint)people.Count && people[key].Team.Side!=s.Side && DroneSees(s,people[key]);

        void StepDrone(Section s,Radio radio)
        {
            var record=Desk(s.Side).Units[s.Id];
            bool idle=!s.AwaitingOrder(record) && s.CanScout(Ticks);
            if (!idle && s.Flight==0 && s.PreviousFlight==0) return;
            s.PreviousFlight=s.Flight;
            s.PreviousDronePoint=s.Flight==0 ? s.Position : s.DronePoint;
            float speed=Mathf.Max(1,s.Bonus(idle ? Tech.QuickLaunch : Tech.Recall));
            s.Flight=Mathf.MoveTowards(s.Flight,idle ? 1 : 0,speed*Step/3);
            var loop=PatrolPoint(s);
            s.DronePoint=Vector2.Lerp(s.Position,loop,Mathf.SmoothStep(0,1,s.Flight));
            var delta=s.DronePoint-s.PreviousDronePoint;
            s.PreviousDroneYaw=s.DroneYaw;
            float yaw=delta.sqrMagnitude<.00001f ? s.DroneYaw : Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
            s.DroneYaw=Mathf.MoveTowardsAngle(s.DroneYaw,yaw,Step*135);
            float bank=Mathf.Clamp(-Mathf.DeltaAngle(s.PreviousDroneYaw,s.DroneYaw)*8,-24,24);
            s.Bank=Mathf.Lerp(s.Bank,bank,.18f);

            bool wasScouting=record.Scouting;
            record.FlightState=!idle ? (s.Flight>0 ? DroneState.Recalling : DroneState.Grounded) :
                s.Flight<1 ? DroneState.Launching : DroneState.Scouting;
            if (!record.Scouting) return;
            // Check on arrival, then spread recurring work across the second.
            int interval=Production.TicksPerSecond/Mathf.Max(1,s.Bonus(Tech.Sweep));
            if (wasScouting && (Ticks+s.Id)%interval!=0) return;
            Sweep(s,radio);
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
                    ReportDrone(s,radio,desk,p);
                    return;
                }
                found=p;
                oldest=seen;
            }
            if (found!=null) ReportDrone(s,radio,desk,found);
        }

        // Keep the radio callback out of the per-tick flight update.
        void ReportDrone(Section s,Radio radio,CommandPost desk,Person found)
        {
            var report=new Sighting(found.Key,Ticks,s.Call,found.Position,found.Facing,found.Team.Stats);
            desk.PendingDroneReports.Add(report.Key);
            radio.Send(s,Supported(s),()=>
            {
                desk.PendingDroneReports.Remove(report.Key);
                if (s.Safe || desk.Surrendered(report.Key)) return;
                desk.Receive(report,Ticks);
                if (!s.LastDroneReport.HasValue || report.At>s.LastDroneReport.Value.At)
                    s.LastDroneReport=report;
            });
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
            point=at.World(Map.Elevation(at)+Mathf.SmoothStep(1,DroneHeight,flight*2));
            return true;
        }
    }
}
