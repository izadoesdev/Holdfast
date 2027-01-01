using UnityEngine;

namespace Siltline
{
    internal sealed partial class RoadUser
    {
        internal bool Driving => vehicle.Driving;
        internal Vector2 Velocity => vehicle.Velocity;
        internal bool ClearStroke(Routes nav,ref Vector2 to,ref Vector2 heading,ref float turn)
        {
            if (!Driving) return true;
            var requested=to;
            if (nav.Slide(this,ref to,ref heading,ref turn)) return true;
            // The swept corner may be blocked even with room for both ends of the arc.
            if (heading==Pointing) return false;
            heading=Pointing;
            turn=0;
            to=requested;
            return nav.Slide(this,ref to,ref heading,ref turn);
        }
    }

    public sealed partial class Routes
    {
        // The route grid includes a lane's width of margin. At the wheel use the real hull against scenery instead.
        internal bool Slide(RoadUser driver,ref Vector2 to,ref Vector2 heading,ref float turn)
        {
            if (!Size.Inside(to)) return false;
            var from=driver.Here;
            var facing=driver.Pointing;
            var half=driver.Half;
            var end=to;
            var axis=heading;
            float reach=half.magnitude;
            if (solids[BlockOf(Cell(to))] is { } near)
                foreach (var solid in near)
                    if (solid.Box.Within(end,reach) && solid.Box.Stops(driver.Tracked)) Resolve(solid.Box,0);
            foreach (var wreck in Wrecks)
                if ((wreck.At-end).sqrMagnitude<HullRange*HullRange && !driver.Pushes(wreck))
                    Resolve(new Strip(wreck.At,wreck.Facing,wreck.Half),WreckGap);
            if (axis==facing) turn=0;
            heading=axis;
            to=end;
            WallSpan wall=null;
            return OpenSegment(from,to,Travel.Wheel,false,ref wall,groundOnly:true) &&
                !Hits(to,heading,half,tracked:driver.Tracked,leaving:(from,facing)) &&
                !Swings(new Swing(from,facing,to,heading),half,driver.Tracked);

            void Resolve(in Strip box,float clearance)
            {
                var offset=end-box.Center;
                float gap=Gap(box.Half,box.Axis,half,axis,offset,out var normal);
                if (gap>clearance) return;
                if (Vector2.Dot(normal,offset)<0) normal=-normal;
                // A lock into the wall cannot turn the hull or steer its axle through the wall.
                float gear=Vector2.Dot(end-from,facing)<0 ? -1 : 1;
                if (Vector2.Dot(axis-facing,normal)*gear<0 && Mathf.Abs(Vector2.Dot(axis,normal))<1)
                {
                    axis=facing;
                    gap=Gap(box.Half,box.Axis,half,axis,offset,out normal);
                    if (gap>clearance) return;
                    if (Vector2.Dot(normal,offset)<0) normal=-normal;
                }
                var tangent=Vector2.Perpendicular(normal);
                var motion=end-from;
                float along=Vector2.Dot(motion,tangent);
                float travel=motion.magnitude;
                // If only one end of the bumper catches, the exposed part can pass the corner.
                float side=Vector2.Dot(offset,tangent);
                float span=Mathf.Abs(Vector2.Dot(box.Axis,tangent))*box.Half.x+Mathf.Abs(Vector2.Dot(box.Axis,normal))*box.Half.y;
                float free=Mathf.Clamp01((Mathf.Abs(side)-span)/half.y);
                float into=Mathf.Max(0,-Vector2.Dot(motion,normal));
                float slide=free*into*Mathf.Sign(side);
                if (slide*along<0 || Mathf.Abs(slide)<Mathf.Abs(along)) slide=along;
                // With the rack against the wall the rear axle still drives along the hull.
                float straight=Vector2.Dot(facing,tangent)*gear*travel;
                if (axis==facing && straight*slide>=0 && Mathf.Abs(straight)>Mathf.Abs(slide)) slide=straight;
                // Only the new thrust points along the hull. Keep momentum already running down the wall.
                float previous=Vector2.Dot(driver.Velocity,tangent)*Skirmish.Step;
                if (previous*slide>0 && travel>0)
                {
                    float carried=previous+slide*(1-driver.Speed*Skirmish.Step/travel);
                    if (carried*slide>slide*slide) slide=carried;
                }
                float push=clearance+.001f-gap;
                float across=Vector2.Dot(motion,normal)+push;
                float available=Mathf.Sqrt(Mathf.Max(0,travel*travel-across*across));
                end+=normal*push+tangent*(Mathf.Clamp(slide,-available,available)-along);
            }
        }
    }

    internal sealed partial class Person
    {
        // Renewed by orders in simulation time. Losing a peer cannot leave a throttle held down.
        internal int ControlUntil, GunContact, DriveOrder;
        internal float GunHeight;
        internal Vector2 Controls, GunPoint;
        internal bool Driving, Trigger;
        internal bool AtGunControls => ControlUntil!=0;
        internal int RoundsLeft
        {
            get
            {
                int count=Ammo;
                foreach (var station in Stations) count+=station.Ammo;
                return count;
            }
        }
        internal bool Triggered(Person target) => !AtGunControls || Trigger && target?.Key==GunContact;
        internal bool CanOperate => Mobile && !CrewLost && !Crew.Disabled && !Team.Isolated && !Team.Wiped &&
            (Flight==null || Airborne && !Flight.Falling && !Crew.GunnerHurt);

        internal void ReleaseControls(Battlefield map)
        {
            ControlUntil=GunContact=DriveOrder=0;
            GunHeight=0;
            Controls=GunPoint=default;
            Trigger=false;
            if (!Driving) return;
            Driving=false;
            // Only the route from the new position changed. Keep the accepted order and any radio traffic.
            if (CanOperate && Walking) Replan(map);
        }

        bool Shifting(float gear) => Vector2.Dot(Velocity,Facing)*gear<-.1f;
        bool InReverseGear => !Tracked ? wheels.Reversing : Controls.y<0 ? !Shifting(-1) : Shifting(1);

        internal Vector2 DriveAhead => Team.Field.Size.Clamp(Position+Facing*(InReverseGear ? -Hull.RoadSight : Hull.RoadSight));
    }

    public sealed partial class Skirmish
    {
        internal static bool HasCrewGun(Group unit) => unit?.Vehicle?.Gun!=null && (!unit.Stats.Helicopter || unit.Stats.Gunship);

        internal string ControlGun(in BattleOrder input)
        {
            var unit=input.Unit;
            if (!Registered(unit) || !HasCrewGun(unit)) return BattleOrder.Stale;
            var team=Team(unit);
            var hull=team.Leader;
            if (input.Connect)
            {
                hull.ReleaseControls(Map);
                return null;
            }
            if (!Orderable(unit) || !hull.CanOperate) return BattleOrder.Stale;
            if (input.DriveToPoint)
            {
                bool steering=hull.Driving;
                hull.Driving=false;
                hull.ControlUntil=Ticks+Production.TicksPerSecond;
                if (DirectedMove(unit,input.Point) is string error) { hull.Driving=steering; return error; }
                // A carrier waiting for passengers issues the move when they board.
                hull.DriveOrder=team.Departure==null ? unit.Issued : unit.Issued+1;
            }
            else if (input.Heading!=default)
            {
                // Supersede only our click, even if its radio order is still in flight.
                // A drive that only waits for those who climb in gives way to the wheel as well.
                if (team.Departure!=null && (team.Departure.Standing || hull.DriveOrder==unit.Issued+1)) ForgetDeparture(team);
                else if (hull.DriveOrder!=0 && hull.DriveOrder==unit.Issued)
                    Transmit(team,Intent.Move,hull.Position,"Move",purpose:MovePurpose.Direct,told:true);
                hull.DriveOrder=0;
                hull.Driving=true;
            }
            hull.Controls=input.Heading;
            hull.ControlUntil=Ticks+Production.TicksPerSecond;
            if (input.TriggerReleased) hull.Trigger=false;
            // Keep a clicked mark fixed in the world through traverse and reload.
            if (input.DriveToPoint || hull.Trigger && hull.GunContact<0 && !input.Flag) return null;
            int contact=input.Value;
            bool fire=input.Flag;
            if (contact>=0 && ContactByKey(GroundContacts(unit.Side),contact) is not { Mobile:true })
            {
                contact=-1;
                fire=false;
            }
            if (hull.GunContact!=contact) hull.Trigger=false;
            hull.GunContact=contact;
            hull.Trigger|=fire;
            hull.GunPoint=input.Point;
            hull.GunHeight=input.Yaw;
            return null;
        }

        void AimAtPoint(Person hull)
        {
            var point=hull.GunPoint;
            var mark=point.World(Map.CollisionFloor(point)+hull.GunHeight);
            var cradle=MainCradle(hull,point);
            var delta=mark-cradle;
            float distance=delta.Ground().magnitude;
            var bearing=delta.Ground().normalized;
            float lowest=hull.Team.Vehicle.LowestSlope(hull.Facing,bearing,hull.PhysicalBed(Map).Slope);
            if (delta.y<lowest*distance)
            {
                // Too near for the gun to get down to it. The round goes over it as low as it can.
                float level=cradle.y-Map.CollisionFloor(hull.Position);
                distance=lowest<0 ? Mathf.Min(-level/lowest,hull.Hull.Gun.Range) : hull.Hull.Gun.Range;
                mark=(cradle.Ground()+bearing*distance).World(cradle.y+lowest*distance);
                delta=mark-cradle;
            }
            hull.GunSlope=delta.y/Mathf.Max(.1f,distance);
            hull.LookFacing=bearing;
            hull.LookUntil=Ticks+Person.ContactInterval;
            hull.Raking=mark;
            hull.RiseToGun(Ticks);
            if (!hull.Traverse(Ticks,bearing) || hull.Ammo==0 || hull.Team.HoldFire || distance>hull.Hull.Gun.Range ||
                hull.Team.Stats.SharedObserver || !ClearsDeck(hull) || !hull.ReadyToFire(Ticks)) return;
            Shoot(hull,null,distance,false,exit:PrimaryExit(hull));
        }
    }
}
