using UnityEngine;

namespace Siltline
{
    internal sealed partial class Section
    {
        internal float Flight;
        internal Vector2 DronePoint, PreviousDronePoint;
        internal bool CanScout
        {
            get
            {
                if (Isolated || Safe || Wiped || Work!=null || Garrison!=null || Queue.Count!=0 || !Leader.Mobile)
                    return false;
                foreach (var p in People)
                    if (p.Mobile && (p.Walking || p.Stalled || p.Duty!=Duty.Waiting || p.Inside ||
                        p.PostedAt!=null || p.LastOrder!=LastOrder)) return false;
                return true;
            }
        }
    }

    public sealed partial class Skirmish
    {
        const float DroneRadius=96, DroneHeight=14;

        void StepDrone(Section s,Radio radio)
        {
            var record=Desk(s.Side).Units[s.Id];
            bool idle=record.Issued==s.LastOrder && s.CanScout;
            s.PreviousDronePoint=s.Flight==0 ? s.Position : s.DronePoint;
            s.Flight=Mathf.MoveTowards(s.Flight,idle ? 1 : 0,Step/3);
            record.Scouting=idle && s.Flight>=1;
            if (s.Flight==0) return;

            float angle=Seconds*.28f+s.Id*2.4f;
            var orbit=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            s.DronePoint=Battlefield.Clamp(s.Position+orbit*(42*Mathf.SmoothStep(0,1,s.Flight)));
            if (!record.Scouting || (Ticks+s.Id)%20!=0) return;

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
                if (p.Team.Side==s.Side || p.Team.Isolated) continue;
                int seen=desk.Contacts.TryGetValue(p.Key,out var contact) ? contact.At : -1;
                if (seen>=oldest || !DroneSees(s,p)) continue;
                found=p;
                oldest=seen;
            }
            if (found==null) return;
            var report=new Sighting(found.Key,Ticks,s.Call,found.Position,found.Facing,found.Team.Role);
            radio.Send(s,Supported(s),()=>desk.Receive(report,Ticks));
        }

        internal bool DroneSees(Section s,Person p) =>
            Desk(s.Side).Units[s.Id].Scouting && p.Mobile && !p.Inside &&
            DistanceSquared(s.DronePoint,p.Position)<=DroneRadius*DroneRadius &&
            Map.ClearView(s.DronePoint,DroneHeight,p.Position,p.Team.Stats.Eye+p.Lift);

        internal bool DronePose(Group g,float fraction,out Vector3 point)
        {
            var s=blue[g.Id];
            point=default;
            if (s.Flight<=0 || s.Wiped || s.Safe) return false;
            var at=Vector2.Lerp(s.PreviousDronePoint,s.DronePoint,fraction);
            point=at.World(Map.Elevation(at)+Mathf.Lerp(1,DroneHeight,Mathf.Clamp01(s.Flight*2)));
            return true;
        }
    }
}
