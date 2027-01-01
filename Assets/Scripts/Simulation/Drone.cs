using System.Collections.Generic;
using static Siltline.VehicleLibrary;
using UnityEngine;

namespace Siltline
{
    internal enum DroneState { Grounded, Launching, Scouting, Recalling, Diving, Refitting }
    internal enum Patrol { Local, Orbit, Hover, Returning }

    internal sealed partial class Section
    {
        [LanLocal("Head turn towards the rotor, never a target")]
        internal (Vector3 point,int until) Overhead;
        // The flight of the scout drone they heard last, and since when.
        internal (int flight,int since) Overheard;

        internal Vector3 Glance(Person p,int tick)
        {
            if (tick<Overhead.until)
            {
                float floor=Field.SightBase(p.Position,p.Inside ? p.Building : null)+p.FloorHeight;
                var ray=Overhead.point-p.Position.World(floor+p.EyeHeight(Field,tick));
                // One lookout can warn the squad before the rotor is audible to every man.
                if (ray.y>0) return ray.normalized;
            }
            return p.WatchingPost ? p.LookRound(tick) : p.WatchStreet(tick);
        }

        internal readonly Skirmish.ScoutDrone Drone;
        internal float Flight => Drone?.Flight ?? default;
        internal float PreviousFlight => Drone?.PreviousFlight ?? default;
        internal Sighting? LastDroneReport { get=>Drone?.LastDroneReport; set=>Drone.LastDroneReport=value; }
        internal float DroneYaw => Drone?.DroneYaw ?? default;
        internal float PreviousDroneYaw => Drone?.PreviousDroneYaw ?? default;
        internal float RotorTurns => Drone?.RotorTurns ?? default;
        internal float PreviousRotorTurns => Drone?.PreviousRotorTurns ?? default;
        internal Vector2 DroneLean => Drone?.DroneLean ?? default;
        internal Vector2 PreviousDroneLean => Drone?.PreviousDroneLean ?? default;
        internal Vector2 DronePoint => Drone?.DronePoint ?? default;
        internal Patrol DroneTask => Drone?.DroneTask ?? default;
        internal Vector2 PatrolCenter => Drone?.PatrolCenter ?? default;
        internal int DroneTarget => Drone?.DroneTarget ?? -1;
        internal int DroneUntil => Drone?.DroneUntil ?? default;

        internal bool CanScout(int tick) => CanScout(tick,out _);

        internal bool CanScout(int tick,out Vector2 pad) => CanScout(tick,out pad,out _);

        internal bool CanScout(int tick,out Vector2 pad,out Person pilot,bool stopping=false)
        {
            pilot=null;
            var leader=Leader;
            pad=leader.Position;
            if (Field.WeatherAt(tick).Grounded || Isolated || Safe || Wiped || Work!=null || !leader.Mobile || Garrison is { Holdable:false })
                return false;
            bool ring=Garrison?.Service is { Plan: { Ring:true }, Lost:false } post && post.Side==Side;
            foreach (var p in People)
            {
                if (!p.Mobile) continue;
                // Hold can supersede a march still passing down the line. Launch waits for everyone.
                if (!p.HasTeamOrder && !stopping) return false;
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
                else if ((p.TravelPending || p.Duty!=Duty.Waiting) && !(stopping && p.Duty==Duty.Moving))
                {
                    // One operator can keep flying during the other's local spacing adjustment.
                    if (Flight==1 && p.Duty==Duty.Moving && p.Walking && !p.Stalled && !p.InPassage &&
                        (p.Destination-p.Position).sqrMagnitude<=Battlefield.SlotGapSquared) continue;
                    return false;
                }
                if (pilot!=null || p.Pinned || p.InCare || p.Gunner || tick<p.DiveUntil || tick<p.GrenadeCoverUntil) continue;
                // The person on the open deck must be able to launch the aircraft.
                if (Garrison!=null) pad=p.Position;
                pilot=p;
            }
            return pilot!=null;
        }
    }

    public sealed partial class Commander
    {
        float CameraReach => Skirmish.DroneGroundRadius(PatrolCamera.Reach(map.SightShare(now)));
        internal float ScoutReach => DroneLink+CameraReach;

        bool WatchingSector(Group crew,Vector2 at)
        {
            if (!crew.Scouting || !Heard(crew) || crew.Pending || crew.EnRoute) return false;
            float reach=CameraReach;
            if (!picture.InView(crew.ScoutPoint,at,reach,DroneHeight)) return false;
            // With no last fix the town centre stands for every unreported block.
            for (int i=0;i<towns.Count;i++)
                if (towns[i].Center==at)
                    for (int b=0;b<Town.BlockCount;b++)
                        if (UnseenShare(i,b)>0 && !picture.InView(crew.ScoutPoint,towns[i].BlockCenter(b),reach,DroneHeight)) return false;
            return true;
        }

        bool CanSeeFromPad(Vector2 pad,Vector2 at) => (at-pad).sqrMagnitude<=Laws.Square(ScoutReach) &&
            picture.InView(Vector2.MoveTowards(pad,at,DroneLink-1),at,CameraReach,DroneHeight);

        Vector2? ScoutObjective(Group crew)
        {
            if (towns.Count==0) return null;
            int rank=0;
            foreach (var g in desk.Units)
            {
                if (g==crew) break;
                if (g.Stats.PilotsDrone && g.Ready && !g.Safe && g.FlightState!=DroneState.Refitting) ++rank;
            }
            if (rank==0)
            {
                var lost=SearchSector(out bool sight);
                // A fresh fix can replace the very clue that brought us here. Keep the camera on it.
                if (sight)
                {
                    Sighting? nearest=null;
                    float best=Laws.Square(ScoutReach);
                    foreach (var c in picture.Contacts.Values)
                    {
                        float distance=(crew.Position-c.Position).sqrMagnitude;
                        if (c.Airborne || distance>best || !Visual(c) || !CanSeeFromPad(crew.Position,c.Position)) continue;
                        nearest=c;
                        best=distance;
                    }
                    if (nearest.HasValue) return nearest.Value.Position;
                }
                if (lost.HasValue && CanSeeFromPad(crew.Position,lost.Value)) return lost;
                if (lost.HasValue) return lost;
            }
            return ScoutWork(rank,out int target)>0 ? Approach(target) : null;

            // Sweep from the flag to the hostile approach, not back over the advancing column.
            Vector2 Approach(int i)
            {
                var center=towns[i].Center;
                return views[i].Seen.approach ?? Vector2.MoveTowards(center,EnemyYard(center),DroneOrbit);
            }
        }

        Vector2? ScoutPost(Group g,CommandPost reports,Vector2 anchor)
        {
            // A move recalls the scout. Stay at a safe post while the aircraft can cover the work.
            var objective=ScoutObjective(g);
            anchor=objective??anchor;
            float reach=ScoutReach;
            bool inReach=CanSeeFromPad(g.Position,anchor);
            Sighting? vehicle=null;
            foreach (var c in reports.Contacts.Values)
            {
                if (g.Scouting && c.Source==g.Call && Visual(c)) inReach=true;
                if (c.Stats.Human || c.Shape==Role.Ambulance) continue;
                if ((!objective.HasValue || c.Stats.DirectArmor && Visual(c)) &&
                    CanSeeFromPad(g.Position,c.Position)) inReach=true;
                if (vehicle==null || c.At>vehicle.Value.At) vehicle=c;
            }
            if (inReach && !picture.UnderGuns(g.Position)) return null;
            anchor=objective ?? vehicle?.Position ?? (Front() is >=0 and var front ? towns[front].Center : anchor);
            var near=Vector2.MoveTowards(anchor,g.Position,reach-DroneOrbit);
            if (Hidden(near,g.Position,VehicleLibrary.DroneOrbit,anchor,step:14,travel:Travel.Foot) is not Vector2 pad)
                pad=Hidden(near,g.Position,VehicleLibrary.DroneOrbit,step:14,travel:Travel.Foot) ?? g.Position;
            if ((pad-g.Position).sqrMagnitude<9) return null;
            return pad;
        }

        internal Vector2 ScoutOrbit(Vector2 pad,Sighting? approach,Group crew=null)
        {
            if ((crew==null ? SearchSector() : ScoutObjective(crew)) is Vector2 sector)
            {
                // Search the last reported street while the next flag is still beyond the camera.
                if (approach is Sighting clue && (sector-pad).sqrMagnitude>Laws.Square(ScoutReach))
                    sector=clue.Position;
                return Vector2.MoveTowards(pad,sector,DroneLink-1);
            }
            Vector2? point=Front() is >=0 and var front ? towns[front].Center : Storming ? objective : approach?.Position;
            if (!point.HasValue)
            {
                float nearest=float.PositiveInfinity;
                foreach (var bridge in map.Bridges)
                    if (bridge.Open && bridge.Road) Consider(bridge.Center);
                foreach (var town in towns) Consider(Vector2.MoveTowards(town.Center,EnemyYard(town.Center),20));

                void Consider(Vector2 at)
                {
                    float distance=(at-pad).sqrMagnitude;
                    if (distance>=nearest || Vector2.Dot(at-pad,ahead)<=0) return;
                    (point,nearest)=(at,distance);
                }
            }
            return own.Size.Clamp(Vector2.MoveTowards(pad,point??pad+ahead*DroneLink,DroneLink-1));
        }
    }

    public sealed partial class Skirmish
    {
        [LanState]
        internal sealed class ScoutDrone
        {
            internal float Flight, PreviousFlight;
            [LanLocal("One overhead call per side per flight")] internal byte Heard;
            [LanLocal("Last map report")] internal Sighting? LastDroneReport;
            [LanLocal("Animation")] internal float DroneYaw, PreviousDroneYaw, RotorTurns, PreviousRotorTurns;
            [LanLocal("Animation")] internal Vector2 DroneLean, PreviousDroneLean;
            [LanLocal("Hover correction, outside the patrol and sight rules")] internal Vector2 Drift, PreviousDrift;
            [LanLocal("Hover correction")] internal float Settling;
            internal Vector2 DronePoint, PreviousDronePoint;
            internal Patrol DroneTask;
            internal Vector2 PatrolCenter;
            internal int DroneTarget=-1, DroneUntil, PatrolAfter;
            // The place it was given and the crew's order then. It flies back there after every break until they get another.
            internal Patrol Given;
            internal Vector2 GivenCenter;
            internal int GivenOrder;
            internal bool Waits => Given!=Patrol.Local && DroneTask==Patrol.Local;
            internal Person DivePilot;
            // Collected from the rounds fired this step, consumed before the drone moves.
            internal int DefensiveFire;
            internal Person Defender;
            internal int TrackingSince;
            internal int UnderFireUntil;
            internal bool Survey;
            internal int OrbitStart, BreakAt;
            internal float Phase;
            internal Vector2 BreakSide;

            // One smooth sidestep and climb, returning to the same patrol with zero added velocity.
            internal float Break(int tick)
            {
                if (BreakAt==0) return 0;
                float u=(tick-BreakAt)*Skirmish.Step/DroneTransferSeconds;
                return u<=0 || u>=2 ? 0 : Mathf.SmoothStep(0,1,1-Mathf.Abs(u-1));
            }

            internal const float HoverAccuracy=.3f;
            internal float Height(int tick) => DroneHeight+BreakDistance*(DroneHeight/DroneOrbit)*Break(tick);
            internal Vector3 Travel(int tick) => (DronePoint-PreviousDronePoint).World(Height(tick)-Height(tick-1));
            internal Vector3 Sway(float fraction) => Vector2.Lerp(PreviousDrift,Drift,fraction).World(0);

            internal void Step(Skirmish game,Section s,Radio radio)
            {
                var record=game.Desk(s.Side).Units[s.Id];
                if (record.FlightState==DroneState.Diving)
                {
                    if (!game.Map.WeatherAt(game.Ticks).Grounded) return;
                    game.dives.Remove(s);
                    DivePilot=null;
                    DroneTarget=-1;
                    DefensiveFire=0;
                    DroneTask=Patrol.Returning;
                }
                if (record.FlightState==DroneState.Refitting)
                {
                    if (game.Ticks<DroneUntil) return;
                    record.FlightState=DroneState.Grounded;
                }
                bool idle=s.CanScout(game.Ticks,out var pad) && (record.Boarding==null || s.AwaitingOrder(record));
                if (idle && Flight==0 && game.Interference.Jammed(s.Side,pad)) idle=false;
                if (!idle && Flight==0 && PreviousFlight==0) return;
                var previousVelocity=Flight==0 ? Vector2.zero : (DronePoint-PreviousDronePoint)/Skirmish.Step;
                PreviousFlight=Flight;
                PreviousDronePoint=Flight==0 ? pad : DronePoint;
                if (BreakAt!=0 && (game.Ticks-BreakAt)*Skirmish.Step>2*DroneTransferSeconds) BreakAt=0;
                if (DroneTask==Patrol.Local)
                {
                    Flight=Mathf.MoveTowards(Flight,idle ? 1 : 0,Skirmish.Step/DroneClimbSeconds);
                    DronePoint=Vector2.Lerp(pad,game.PatrolPoint(s),Mathf.SmoothStep(0,1,Flight));
                    if (GivenOrder!=s.LastOrder && GivenOrder!=record.Issued) Given=Patrol.Local;
                    if (idle && Flight==1 && Waits && GivenOrder==s.LastOrder && !game.Interference.Jammed(s.Side,GivenCenter) &&
                        DistanceSquared(s.Position,GivenCenter)<=DroneLink*DroneLink)
                        (DroneTask,PatrolCenter)=(Given,GivenCenter);
                }
                else
                {
                    // A distant aircraft must fly home before descending, even if the crew stops again.
                    idle&=DroneTask!=Patrol.Returning;
                    if (!idle) DroneTask=Patrol.Returning;
                    var destination=idle ? game.PatrolPoint(s) : pad;
                    DronePoint=Vector2.MoveTowards(PreviousDronePoint,destination,DroneNormalSpeed*Skirmish.Step);
                    if (!idle && Vector2.Distance(DronePoint,pad)<=DroneNormalSpeed*DroneClimbSeconds)
                    {
                        Flight=Mathf.MoveTowards(Flight,0,Skirmish.Step/DroneClimbSeconds);
                        if (Flight==0) DroneTask=Patrol.Local;
                    }
                }
                PreviousDrift=Drift;
                Settling=Mathf.MoveTowards(Settling,Flight==1 && DroneTask!=Patrol.Returning ? 1 : 0,Skirmish.Step/DroneSpoolSeconds);
                const float rate=2*Mathf.PI/DroneTransferSeconds;
                float phase=game.Seconds*rate+s.Id;
                var wind=Battlefield.Breeze.Ground().normalized*(HoverAccuracy/Mathf.Sqrt(2)*Mathf.SmoothStep(0,1,Settling));
                var along=wind*BattleMath.Sin(phase);
                var across=Vector2.Perpendicular(wind)*BattleMath.Cos(phase/Mathf.Sqrt(2));
                Drift=along+across;
                Attitude(previousVelocity,(along+across*.5f)*(-rate*rate/Shell.Gravity));

                bool wasScouting=record.Scouting;
                // Return on the aircraft's own navigation. Lose sight on the entry tick, before the sweep.
                if (idle && game.DroneJammed(s,pad))
                {
                    idle=false;
                    DroneTask=Patrol.Returning;
                    if (wasScouting) game.Desk(s.Side).LogAt(game.Ticks,DeskUpdate.Info,s.Call+" / Drone jammed, returning",position:DronePoint,unit:s.Id);
                }
                record.FlightState=!idle ? (Flight>0 ? DroneState.Recalling : DroneState.Grounded) :
                    Flight<1 ? DroneState.Launching : DroneState.Scouting;
                if (!record.Scouting) { Defender=null; return; }
                record.ScoutPoint=DronePoint;
                if (Defender==null || !game.CanWatchDrone(Defender,s))
                {
                    Defender=null;
                    if (!wasScouting || (game.Ticks+s.Id)%Person.ContactInterval==0)
                    {
                        Defender=game.DroneGuard(s);
                        // Whoever loses it for a moment behind a roof is still on it when it comes out.
                        if (Defender!=null && game.Ticks>=Defender.LookUntil) TrackingSince=game.Ticks;
                    }
                }
                if (Defender!=null) game.scoutGuns.TryAdd(Defender,s);
                if (!wasScouting)
                {
                    record.DroneLaunch=game.Ticks;
                    Heard=0;
                }
                // Check on arrival, then spread recurring work across the second.
                if (wasScouting && (game.Ticks+s.Id)%Production.TicksPerSecond!=0) return;
                game.Sweep(s,radio);
                // A watch takes its first look from the near side, then circles back towards its crew.
                if (Survey && DroneTask==Patrol.Hover && DronePoint==PatrolCenter)
                {
                    var outwards=(DronePoint-s.Position).normalized;
                    if (outwards==default) outwards=Vector2.right;
                    PatrolCenter=game.Map.Size.Clamp(DronePoint-outwards*DroneOrbit);
                    Phase=BattleMath.Atan2(outwards.y,outwards.x);
                    OrbitStart=game.Ticks;
                    DroneTask=Patrol.Orbit;
                }
                if (game.Planner(s.Company) is not Commander ai || game.Ticks<UnderFireUntil) return;
                if (ai.Adjustment(record,DronePoint,game.Ticks) is Vector2 aim && game.WatchMark(s,aim)) return;
                if (game.Ticks>=PatrolAfter) game.ScoutAhead(ai,s,record);
                if (s.Company.Supplies>=DivePrice && game.CanPilot(record,out _,true) && game.StrikeTarget(s.Company,s) is Person target)
                    game.DiveOrder(record,target.Key,planned:true);
            }

            internal void Attitude(Vector2 previousVelocity,Vector2 correction=default)
            {
                var velocity=(DronePoint-PreviousDronePoint)/Skirmish.Step;
                float yaw=velocity.sqrMagnitude<.01f ? DroneYaw : BattleMath.Atan2(velocity.x,velocity.y)*Mathf.Rad2Deg;
                PreviousDroneYaw=PreviousFlight==0 ? yaw : DroneYaw;
                DroneYaw=Mathf.MoveTowardsAngle(PreviousDroneYaw,yaw,Skirmish.Step*DroneMaxYawRate);

                // Tilt the thrust axis into acceleration and against quadratic drag.
                var lean=correction+(velocity-previousVelocity)/(Skirmish.Step*Shell.Gravity)
                    +velocity*(velocity.magnitude*MaxDroneLean/(DroneNormalSpeed*DroneNormalSpeed));
                PreviousDroneLean=PreviousFlight==0 ? Vector2.zero : DroneLean;
                DroneLean=Vector2.Lerp(PreviousDroneLean,Vector2.ClampMagnitude(lean,MaxDroneLean),.25f);

                // Wrap before the step so interpolation keeps complete turns, even on recall.
                PreviousRotorTurns=RotorTurns%1;
                RotorTurns=PreviousRotorTurns+(DroneRotorSpeed(PreviousFlight)+DroneRotorSpeed(Flight))*(Skirmish.Step*.5f);
            }

            internal void State(ref LanHash h,Group g,bool full)
            {
                h.Add((int)g.FlightState); h.Add(g.DroneLaunch); h.Add(Flight); h.Add(DronePoint); h.Add((int)DroneTask);
                if (DroneTask is Patrol.Orbit or Patrol.Hover || g.FlightState==DroneState.Diving) h.Add(PatrolCenter);
                h.Add(Defender?.Key ?? -1); h.Add(TrackingSince); h.Until(UnderFireUntil);
                h.Add(Survey); h.Add(OrbitStart); h.Add(BreakAt);
                if (OrbitStart!=0) h.Add(Phase);
                if (BreakAt!=0) h.Add(BreakSide);
                if (PatrolAfter!=0) h.Add(PatrolAfter);
                if (Given!=Patrol.Local) { h.Add((int)Given); h.Add(GivenCenter); h.Add(GivenOrder); }
                if (g.FlightState is DroneState.Diving or DroneState.Refitting)
                { h.Add(DroneTarget); h.Add(DroneUntil); }
                if (!full) return;
                h.Add(g.ScoutPoint); h.Add(PreviousFlight); h.Add(DivePilot?.Key ?? -1); h.Add(DefensiveFire);
                if (Flight>0) h.Add(PreviousDronePoint);
            }
        }

        internal List<Section> Drones => Picture(Viewer).Drones;
        readonly List<Section> dives=new();
        internal const float DroneDb=76;
        internal static float DiveSeconds(float distance) => Mathf.Max(distance/DroneNormalSpeed,DroneDiveSeconds);
        internal const int DivePrice=75, DroneRefit=60*Production.TicksPerSecond;
        static readonly float MaxDroneLean=BattleMath.Tan(DroneMaxTilt*Mathf.Deg2Rad);
        static readonly float BreakDistance=(Shell.Gravity*MaxDroneLean-DroneOrbit*DroneOrbitRate*DroneOrbitRate)
            *DroneTransferSeconds*DroneTransferSeconds/6;
        internal static float DroneRotorSpeed(float flight) =>
            Mathf.SmoothStep(0,DroneRotorHz,flight*DroneClimbSeconds/DroneSpoolSeconds);

        // Shrink the loop at map edges to keep takeoff and recall continuous.
        internal Vector2 DroneLoop(Vector2 home,float angle)
        {
            var low=Map.Size.Clamp(home-Vector2.one*DroneOrbit);
            var high=Map.Size.Clamp(home+Vector2.one*DroneOrbit);
            return (low+high+Vector2.Scale(high-low,new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))))*.5f;
        }

        internal Vector2 PatrolPoint(Section s)
        {
            var air=s.Drone;
            float phase=Seconds*DroneOrbitRate+s.Id*2.4f;
            if (air.OrbitStart!=0 && s.DroneTask==Patrol.Orbit)
            {
                float t=(Ticks-air.OrbitStart)*Step;
                phase=air.Phase+DroneOrbitRate*(t<DroneTransferSeconds ? t*t/(2*DroneTransferSeconds) : t-DroneTransferSeconds/2);
            }
            var at=s.DroneTask==Patrol.Hover ? s.PatrolCenter :
                DroneLoop(s.DroneTask==Patrol.Orbit ? s.PatrolCenter : s.Position,phase);
            return air.BreakAt==0 ? at : Map.Size.Clamp(at+air.BreakSide*air.Break(Ticks));
        }

        internal bool DroneJammed(Section s,Vector2 pad) => Interference.Jammed(s.Side,pad) || s.Flight>0 && Interference.Jammed(s.Side,s.DronePoint);

        bool CanPilot(Group g,out Person pilot,bool planned=false,bool climbing=false)
        {
            pilot=null;
            if (g?.Role!=Role.Drone || g.Boarding!=null || !(planned ? Planner(Team(g).Company)!=null && Able(g) : Orderable(g))) return false;
            bool launch=climbing && !planned && g.NeedsLaunch;
            var s=Team(g);
            return (launch || g.Scouting || climbing && g.FlightState==DroneState.Launching) && !s.AwaitingOrder(g) &&
                s.CanScout(Ticks,out var pad,out pilot,stopping:launch) && (!launch || !DroneJammed(s,pad));
        }

        internal bool BeyondRadio(Group g,Vector2 at) => g?.Role==Role.Drone && DistanceSquared(Team(g).Position,at)>DroneLink*DroneLink;

        internal string PatrolError(Group g,Vector2 at,bool planned=false)
        {
            if (Map.WeatherAt(Ticks).Grounded) return Weather.FlightHold;
            // A player's crew walks into radio range first, so what stops a launch where it stands doesn't matter.
            bool walks=!planned && Map.Size.Inside(at) && BeyondRadio(g,at);
            if (walks ? !Orderable(g) || g.FlightState is DroneState.Diving or DroneState.Refitting : !CanPilot(g,out _,planned,climbing:true))
                return LaunchBlock(g) ?? "Wait for the drone to launch";
            if (!Map.Size.Inside(at)) return "Off the map";
            return planned && BeyondRadio(g,at) ? "Too far for the drone's radio" : null;
        }

        // What keeps a grounded drone down for as long as its crew stays put.
        string LaunchBlock(Group g)
        {
            if (g?.Role!=Role.Drone || !g.NeedsLaunch) return null;
            var s=Team(g);
            if (Interference.Jammed(s.Side,s.Leader.Position)) return "Drone link jammed here";
            bool ring=s.Garrison?.Service is { Plan: { Ring:true }, Lost:false } post && post.Side==s.Side;
            return s.Garrison is { RoofAccess:false } && !ring ? "Move out of the house to launch" : null;
        }

        internal string SetPatrol(Group g,Vector2 at,bool hover,bool planned=false)
        {
            if (PatrolError(g,at,planned) is string error) return error;
            var s=Team(g);
            if (planned && hover && s.Drone.Survey && s.Drone.GivenCenter==at && s.Drone.GivenOrder==s.LastOrder) return null;
            s.Drone.Survey=planned && hover;
            if (!planned && BeyondRadio(g,at))
            {
                // One loop inside the radio, so a man a few steps off his post still holds the link.
                var post=Vector2.MoveTowards(at,s.Position,DroneLink-DroneOrbit);
                // Water or a wall may stand there: the nearest ground they can walk to that still holds the link.
                var mark=at;
                if (!Map.Routes.NearestReachable(s.Position,post,g.Stats.Travel,out post,
                    accept:p=>DistanceSquared(p,mark)<=DroneLink*DroneLink)) return "No way to within radio range";
                if (DirectedMove(g,post) is string refused) return refused;
                s.Drone.OrbitStart=0;
                (s.Drone.Given,s.Drone.GivenCenter,s.Drone.GivenOrder)=(hover ? Patrol.Hover : Patrol.Orbit,at,g.Issued);
                return null;
            }
            // A marching crew first receives Hold. Keep the patrol on that same radio order through launch.
            if (!g.Scouting)
            {
                if (g.NeedsLaunch && !s.CanScout(Ticks)) Halt(g);
                (s.Drone.Given,s.Drone.GivenCenter,s.Drone.GivenOrder)=(hover ? Patrol.Hover : Patrol.Orbit,at,g.Issued);
                return null;
            }
            s.Drone.OrbitStart=0;
            // Hover fixes the ground point. Finish any climb without snapping down to cruise height.
            if (hover && !planned) s.Drone.BreakSide=default;
            (s.Drone.PatrolCenter,s.Drone.DroneTask)=(at,hover ? Patrol.Hover : Patrol.Orbit);
            (s.Drone.Given,s.Drone.GivenCenter,s.Drone.GivenOrder)=(s.DroneTask,at,s.LastOrder);
            return null;
        }

        // The HUD passes a resolved roster slot. Replacement keys live outside that range.
        internal bool DroneContact(Section s,int key)
        {
            int index=key>=FirstReplacement ? PersonIndex(key) : key;
            return (uint)index<(uint)people.Count && DroneSees(s,people[index]);
        }

        internal string DiveError(Group g,int key,out bool danger) => CheckDive(g,key,out danger,out _).Error;

        internal OrderCheck CheckDive(Group g,int key,out bool danger,out Person pilot,bool planned=false)
        {
            danger=false;
            if (!CanPilot(g,out pilot,planned)) return new OrderCheck(Map.WeatherAt(Ticks).Grounded ? Weather.FlightHold : "Wait for the drone to launch");
            var s=Team(g);
            int i=PersonIndex(key);
            if (i<0 || !DroneSees(s,people[i])) return new OrderCheck("Pick an enemy in drone view");
            var p=people[i];
            if (ProtectedYard(s.Company,p.Position)) return new OrderCheck(YardNotice);
            if (p.Team.Stats.Medical) return new OrderCheck("Medical unit");
            danger=Near(p.Position,s.Side,BlastCharge.Drone.PressureRadius);
            return OrderCheck.Cost(s.Company,DivePrice);
        }

        internal const int DroneHullDamage=7;
        internal const int StrikeGroup=3;
        readonly List<Person> strikeContacts=new();

        // Both feeds get one attack. Prefer a kill, then hull damage, then a group under the burst.
        Person StrikeTarget(Force f,Section drone=null)
        {
            bool air=drone==null;
            float core=(air ? BlastCharge.Hellfire : BlastCharge.Drone).Core;
            strikeContacts.Clear();
            foreach (var p in air ? PeopleNear(f.Air.Station,Sortie.Radius) : PeopleNear(drone.DronePoint,DroneRadius))
            {
                if (!(air ? AirSees(f,p) : DroneSees(drone,p))) continue;
                if (!air && (!Desk(f.Side).Contacts.TryGetValue(p.Key,out var seen) || seen.ByEar ||
                    !Desk(f.Side).IsContact(seen,Ticks) || seen.Source!=drone.Call)) continue;
                if (p.Team.Stats.Medical || ProtectedYard(f,p.Position)) continue;
                // A sight line through a window is not a clear approach from above.
                if (p.Inside && !p.OnDeck) continue;
                strikeContacts.Add(p);
            }
            Person chosen=null;
            var best=(0,0f,0);
            var reports=Desk(f.Side).Contacts;
            foreach (var p in strikeContacts)
            {
                int priority;
                float value;
                var report=air ? default : reports[p.Key];
                if (!air && report.Action!=Sighting.Activity.Firing) continue;
                if (p.Team.Stats.Human)
                {
                    int count=0;
                    foreach (var q in strikeContacts)
                        if (q.Team.Stats.Human && (air ? DistanceSquared(p.Position,q.Position) :
                            DistanceSquared(report.Position,reports[q.Key].Position))<=core*core)
                            ++count;
                    if (count<StrikeGroup) continue;
                    priority=1;
                    value=count;
                }
                else
                {
                    if (!air && (!report.ObservedEquipment.HasValue || !(report.Stats.DirectArmor ||
                        Profile.Indirect(report.Shape)))) continue;
                    int hp=air ? p.Team.Durability : report.Vehicle.Durability;
                    bool kill=air || hp<=DroneHullDamage;
                    priority=kill ? 3 : 2;
                    value=(air ? p.Team.Stats.CostFor(p.Team.Equipment) : report.Stats.CostFor(report.ObservedEquipment.Value))*
                        (kill ? 1f : (float)DroneHullDamage/hp);
                    if (!air && value<=DivePrice) continue;
                }
                var rank=(priority,value,-p.Key);
                if (rank.CompareTo(best)<=0 || Unsafe(p)) continue;
                (chosen,best)=(p,rank);
            }
            return chosen;

            bool Unsafe(Person p)
            {
                if (f.Air.Strike==AirStrike.Inbound && f.Air.Contact==p.Key) return true;
                foreach (var crew in Teams(f.Side))
                    if (crew.Role==Role.Drone && crew.DroneTarget==p.Key && Desk(f.Side).Units[crew.Id].FlightState==DroneState.Diving) return true;
                if (!air) return KnownInterference(drone,p.Position,0) ||
                    Near(p.Position,f.Side,BlastCharge.Drone.PressureRadius) || !CanFollowDive(drone,p);
                var aim=p.Position+p.Velocity*(Sortie.Delay*Step);
                return !f.Air.Covers(Ticks+Sortie.Delay,aim) || ProtectedYard(f,aim) ||
                    Endangers(p.Position,f.Side) || Endangers(aim,f.Side);
            }
        }

        // Project only the observed motion. Smoke, a new turn or a lost operator can still break contact.
        bool CanFollowDive(Section s,Person target)
        {
            var point=s.DronePoint;
            var aim=target.Position;
            float flight=s.Flight, step=.5f;
            for (float time=step;time<MaxDiveSeconds;time+=step)
            {
                aim+=target.Velocity*step;
                if (!Map.Size.Inside(aim) || DistanceSquared(point,aim)>DroneRadius*DroneRadius) return false;
                float left=ApproachDive(ref point,ref flight,aim,step);
                if (!DroneSightLine(point,DroneAltitude(flight),aim,target)) return false;
                if (left==0 && flight==0)
                    return !ProtectedYard(s.Company,aim) && !KnownInterference(s,aim,0) &&
                        !Near(aim,s.Side,BlastCharge.Drone.PressureRadius);
            }
            return false;
        }

        const int MaxDiveSeconds=12;
        static float ApproachDive(ref Vector2 point,ref float flight,Vector2 aim,float dt)
        {
            // From close by it comes down steeper and not faster: over the target and on the ground at once.
            float down=Mathf.Max(dt,flight*DroneDiveSeconds);
            point=Vector2.MoveTowards(point,aim,Mathf.Min(DroneNormalSpeed,Vector2.Distance(point,aim)/down)*dt);
            float remaining=Vector2.Distance(point,aim);
            flight=Mathf.MoveTowards(flight,Mathf.Clamp01(remaining/(DroneNormalSpeed*DroneDiveSeconds)),dt/DroneDiveSeconds);
            return remaining;
        }

        internal string OrderDive(Group g,int key) => DiveOrder(g,key).Error;

        internal OrderCheck DiveOrder(Group g,int key,bool planned=false)
        {
            var check=CheckDive(g,key,out _,out var pilot,planned);
            if (!check.Success) return check;
            var s=Team(g);
            s.Company.Supplies-=DivePrice;
            (s.Drone.DivePilot,s.Drone.DroneTarget)=(pilot,key);
            s.Drone.PatrolCenter=people[PersonIndex(key)].Position;
            s.Drone.DroneUntil=Ticks+MaxDiveSeconds*Production.TicksPerSecond;
            g.FlightState=DroneState.Diving;
            dives.Add(s);
            float approach=DiveSeconds(Vector2.Distance(s.DronePoint,s.PatrolCenter));
            int due=Ticks+Mathf.CeilToInt(approach/Step);
            Incoming(s.PatrolCenter,due,Role.Drone,false);
            var target=people[PersonIndex(key)];
            if (!target.Team.Stats.Human)
            {
                Desk(target.Team.Side).Incoming(target.Team,Ticks,due);
                ScreenThreat(target,s.DronePoint-target.Position,warning:true);
                if (target.Team.Role==Role.Tank)
                    target.EvadeStrike(Map,Ticks);
            }
            return default;
        }

        [LanLocal("Rebuilt from the current defenders before combat")]
        readonly Dictionary<Person,Section> scoutGuns=new();

        internal bool WatchingDrone(Section team)
        {
            foreach (var pair in scoutGuns)
                if (pair.Key.Team==team && pair.Value.Flight>0 && !team.HoldFire) return true;
            return false;
        }
        const float DroneDefenceRange=40;

        // One idle gun keeps the watch until it loses sight or gets ground work.
        internal bool CanWatchDrone(Person p,Section s)
        {
            if (!p.Mobile || p.Member.Unarmed || p.Team.Isolated || !p.Team.Hostile(s) || p.Team.HoldFire && !p.Team.Lying || p.Team.Stealth || p.Team.ForcedTarget.HasValue ||
                p.Team.FireMark.HasValue || p.Team.SuppressArea.HasValue || p.TravelPending || p.Ducked ||
                p.Pinned || !p.WeaponAvailable || p.CrewLost || p.Flight!=null || p.Member.AirLauncher || p.Launcher || p.ActiveBurst!=0 && s.Drone.Defender!=p) return false;
            var d=DistanceSquared(p.Aperture,s.DronePoint);
            if (d>DroneDefenceRange*DroneDefenceRange) return false;
            foreach (var mate in p.Team.People)
                if (mate.Mobile && (mate.Target!=null || mate.UnderFire(Ticks) || mate.HasNews(Ticks) || mate.Marching)) return false;
            if (!p.Team.Stats.Human && !p.CanTargetHeight(true))
            {
                if (p.Stations==null) return false;
                bool ready=false;
                for (int i=0;i<p.Stations.Length;i++)
                {
                    var gun=p.Team.Vehicle.Secondary[i];
                    if (p.Stations[i].Target!=null) return false;
                    if (!gun.CoversAir || !gun.CanEngage(false,true) || p.WeaponHeld(gun.Id) ||
                        p.Stations[i].Ammo==0 || p.Crew.Occupant(gun.Seat)<0) continue;
                    var offset=s.DronePoint.World(Map.Elevation(s.DronePoint)+s.Drone.Height(Ticks))-StationCradle(p,i,p.TurretAxis);
                    if (gun.CanElevate(offset.y/Mathf.Max(.1f,offset.Ground().magnitude)) &&
                        Look.InReach(offset.sqrMagnitude,gun.Gun.Range)) ready=true;
                }
                if (!ready || !Look.InReach(d,p.StationRange(false,airborne:true))) return false;
            }
            else if (!Person.DirectWeapon(p.Member,null,airborne:true) || p.Ammo==0 || p.WeaponHeld(VehicleMount.Main) ||
                !p.WithinWeaponRange(null,d,p.RangeSquared) || !p.Team.Stats.Human && p.Crew.Occupant(1)<0) return false;
            return new Look(p,Ticks,true).Sees(Map,s.DronePoint,s.Drone.Height(Ticks));
        }

        Person DroneGuard(Section s)
        {
            Person nearest=null;
            float best=float.PositiveInfinity;
            foreach (var p in PeopleNear(s.DronePoint,DroneDefenceRange))
            {
                float d=DistanceSquared(p.Aperture,s.DronePoint);
                if (d>=best || scoutGuns.ContainsKey(p) || !CanWatchDrone(p,s)) continue;
                (nearest,best)=(p,d);
            }
            return nearest;
        }

        internal static (float width,float length,float height) DroneSize(Faction issue) => issue switch
        {
            Faction.Union=>(.66f,.56f,.20f),
            Faction.Frontier=>(.348f,.283f,.108f),
            Faction.China=>(.506f,.620f,.111f),
            Faction.FreeTowns=>(.173f,.173f,.034f),
            _=>throw new System.ArgumentOutOfRangeException(nameof(issue))
        };

        // Project the roster airframe as an ellipsoid along the actual shot, including the underside.
        static float DroneArea(Faction issue,Vector3 ray,Vector2 nose)
        {
            var (width,length,height)=DroneSize(issue);
            // At hover the yaw belongs to the renderer. Average the squared projection over headings.
            if (nose==default)
                return Mathf.PI*.25f*Mathf.Sqrt(ray.Ground().sqrMagnitude*(width*width+length*length)*height*height*.5f+
                    Laws.Square(ray.y*width*length));
            float front=Vector2.Dot(ray.Ground(),nose)*width*height;
            float side=Vector2.Dot(ray.Ground(),Vector2.Perpendicular(nose))*length*height;
            return Mathf.PI*.25f*Mathf.Sqrt(front*front+side*side+Laws.Square(ray.y*width*length));
        }

        void DroneShot(Section s,Person p,in Shot shot,int prior=0,MountSpec mount=default)
        {
            var air=s.Drone;
            var desk=Desk(s.Side);
            var g=desk.Units[s.Id];
            var weapon=shot.Weapon;
            if (g.FlightState==DroneState.Diving)
            {
                air.DefensiveFire+=weapon==Weapon.MountedGun ? MountedDefence : 35;
                return;
            }
            var ray=shot.Impact-shot.Muzzle;
            var velocity=(air.DronePoint-air.PreviousDronePoint)/Step;
            float area=DroneArea(s.Equipment,ray.normalized,velocity.normalized);
            float crossing=Vector2.Dot(velocity-p.Velocity,Vector2.Perpendicular(ray.Ground().normalized));
            // Unlike intermittent ground contacts the guard tracks the aircraft every step.
            var pattern=MovingPattern(Variance(p,weapon,Mathf.Sqrt(Person.SkyWay(ray.Ground().sqrMagnitude,ray.y)),prior,mount,area),area,crossing,interval:1);
            float roll=p.Roll();
            bool hit=roll<pattern.Chance;
            bool warning=Ticks>=air.UnderFireUntil;
            if (!hit && warning)
                desk.LogAt(Ticks,DeskUpdate.DroneUnderFire,s.Call+" / Drone under fire",true,position:air.DronePoint,unit:s.Id);
            air.UnderFireUntil=Ticks+Person.QuietTicks;
            if (hit)
            {
                // End observation immediately. The falling airframe has no feed, pilot or map contact.
                desk.LogAt(Ticks,DeskUpdate.DroneLost,s.Call+" / Scout drone lost",position:air.DronePoint,unit:s.Id);
                Desk(p.Team.Side).LogAt(Ticks,DeskUpdate.EnemyDroneDown,p.Team.Call+" / Enemy drone down",position:air.DronePoint,unit:p.Team.Id);
                var at=ScoutPosition(s);
                var speed=(air.Travel(Ticks)+(air.Drift-air.PreviousDrift).World(0))/Step;
                var contact=at+air.Sway(1)+speed*(shot.FlightTicks*Step);
                // The hit roll, conditional on a hit, picks a rotor on the incoming side.
                float bearing=BattleMath.Atan2(ray.x,ray.z)*Mathf.Rad2Deg-air.DroneYaw;
                int corner=Mathf.FloorToInt(bearing/90+.5f+roll/pattern.Chance)&3;
                foreach (var (side,view) in pictures)
                {
                    bool seen=s.Side==side || Of(side).Beaten || SeenBlast(at,side);
                    if (seen || Of(side).Air.Covers(Ticks,at.Ground()))
                        view.DroneLosses.Add((Ticks,s.Equipment,contact,speed,air.DroneYaw,air.DroneLean,seen,corner,air.RotorTurns,shot.LandingTick));
                }
                if (p.Team.Stats.Human) p.ShotDown=(shot.Impact,air.Travel(Ticks)/Step,shot.LandingTick);
                Refit(s,g);
            }
            else if (warning)
            {
                if (Planner(s.Company)!=null) PullScoutBack(g,planned:true);
                if (air.DroneTask==Patrol.Hover && !air.Survey || air.BreakAt!=0) return;
                var side=Vector2.Perpendicular(velocity==default ? (s.Position-s.DronePoint).normalized : velocity.normalized);
                if (Vector2.Dot(side,s.Position-s.DronePoint)<0) side=-side;
                air.BreakAt=Ticks;
                air.BreakSide=side*BreakDistance;
            }
        }

        Vector3 ScoutPosition(Section s) => s.DronePoint.World(Map.Elevation(s.DronePoint)+s.Drone.Height(Ticks));

        // One volley per dive, with time for the men to turn and the mounts to traverse.
        const float DefenceHeight=1.2f/DroneDiveSeconds;

        Section IncomingDrone(Person p,out Vector3 point,bool station=false)
        {
            point=default;
            if (p.Member.AirLauncher || p.Team.HoldFire && !p.Team.Lying || !p.WeaponAvailable || p.Ducked || p.Pinned ||
                p.Target!=null && DistanceSquared(p.Position,p.Target.Position)<=Look.CloseSquared) return null;
            Section nearest=null;
            float best=DroneDefenceRange*DroneDefenceRange;
            foreach (var s in dives)
            {
                if (!s.Hostile(p.Team) || s.PreviousFlight<=DefenceHeight) continue;
                float d=DistanceSquared(p.Position,s.DronePoint);
                if (d>best) continue;
                float height=DroneAltitude(s.Flight);
                if (!new Look(p,Ticks,true).Sees(Map,s.DronePoint,height)) continue;
                best=d;
                point=s.DronePoint.World(Map.Elevation(s.DronePoint)+height);
                nearest=s;
            }
            if (nearest!=null || !scoutGuns.TryGetValue(p,out var scout) || station!=(!p.Team.Stats.Human && !p.CanTargetHeight(true)) ||
                !Desk(scout.Side).Units[scout.Id].Scouting || !CanWatchDrone(p,scout)) return nearest;
            point=ScoutPosition(scout);
            float distance=Vector3.Distance(point,FiringPoint(p));
            int ticks=Shot.DirectTicks(station ? Weapon.MountedGun : DirectWeapon(p,default),distance);
            point+=scout.Drone.Travel(Ticks)*ticks;
            point=Map.Size.Clamp(point.Ground()).World(point.y);
            return scout;
        }

        // He brings the weapon round while identifying the scout, before the first round.
        bool DroneInSights(Section drone) => Desk(drone.Side).Units[drone.Id].Scouting
            ? Ticks-drone.Drone.TrackingSince>=Person.ContactInterval : drone.Flight<=DefenceHeight;

        bool DefendFromDrone(Person p)
        {
            bool mounted=p.Team.Stats.MountedGun || p.Team.Role==Role.IFV;
            if (p.Launcher || p.Ammo==0 || p.ActiveBurst!=0 && (mounted || !scoutGuns.ContainsKey(p)) || p.Team.SuppressArea!=null ||
                (mounted ? p.Target!=null || p.CrewLost || p.Crew.Occupant(1)<0 :
                    !p.Team.Stats.Human || p.Walking || Ticks<p.ThrowUntil || Ticks<p.DiveUntil) ||
                IncomingDrone(p,out var end) is not { } drone) return false;
            bool scouting=Desk(drone.Side).Units[drone.Id].Scouting;
            if (!scouting && p.Team.Role==Role.IFV) return false;
            var start=mounted ? MainCradle(p,drone.DronePoint) : FiringPoint(p);
            var delta=end-start;
            if (delta.sqrMagnitude>p.RangeSquared) return false;
            var bearing=delta.Ground().normalized;
            // A shared coax follows area fire. A scout is not an area-fire order.
            if (!scouting || !mounted) p.Raking=end;
            p.LookFacing=bearing;
            p.LookUntil=Ticks+Person.ContactInterval;
            p.GunSlope=delta.y/Mathf.Max(.1f,delta.Ground().magnitude);
            if (scouting && !mounted)
            {
                p.Team.Overhead=(end,p.LookUntil);
                // Alone in the open while the others hide, he fires from the knee.
                p.KneelToFire(Ticks);
            }
            if (mounted)
            {
                if (!p.Traverse(Ticks,bearing) || !ClearsDeck(p)) return true;
            }
            else if (!p.Bears(bearing,Ticks)) return true;
            if (!DroneInSights(drone) || !p.Ready(Ticks) || mounted && p.Team.Vehicle.OpenGun && !p.AtGun()) return true;
            var muzzle=Muzzle(p,ref start,end,bearing,out _,VehicleMount.Main);
            var path=ShotPath.Remaining(Map,start,end,false,0,0,this,p);
            if (!path.Passed || !p.SpendRound()) return true;
            byte offset;
            if (p.Team.Role==Role.IFV) CyclePrimary(p,null,delta.magnitude,true,out offset);
            else p.Cycle(Ticks,delta.magnitude,p.Roll(),null,true,out offset);
            int prior=scouting && !mounted ? p.Feed.Fired-1 : 0;
            if (!scouting || mounted)
            {
                p.BreakBurst(Ticks);
                if (p.Emplacement is { } mount) mount.GunBurst=0;
                p.NextRound=Mathf.Max(p.NextRound,p.FireUntil);
            }
            p.ShotFacing=bearing;
            var weapon=DirectWeapon(p,default);
            var shot=PublishShot(p,muzzle,end,path,weapon,Strike.Pass,false,null,offsetMs:offset,airDefence:true);
            DroneShot(drone,p,shot,prior);
            return true;
        }

        // He keeps his rifle on what he shot down until it lies there, and lowers it then.
        bool FollowsDown(Person p)
        {
            if (p.ShotDown is not { } fall) return false;
            float seconds=(Ticks-fall.since)*Step;
            var point=fall.at+fall.speed*seconds;
            var at=point.Ground();
            float height=point.y-.5f*Shell.Gravity*Laws.Square(Mathf.Max(0,seconds)), floor=Map.Elevation(Map.Size.Clamp(at));
            if (height<=floor-Laws.SimpleReaction*Shell.Gravity*seconds || p.Target!=null || p.Walking || p.Ducked || p.Pinned || !p.WeaponAvailable)
            {
                p.ShotDown=null;
                return false;
            }
            var end=at.World(Mathf.Max(floor,height));
            var delta=end-FiringPoint(p);
            p.Raking=end;
            p.LookFacing=delta.Ground().normalized;
            p.LookUntil=Ticks+1;
            p.GunSlope=delta.y/Mathf.Max(.1f,delta.Ground().magnitude);
            return true;
        }

        // Chances per thousand. Six riflemen together get 210, an elevated vehicle gun 260.
        const int MountedDefence=260;

        // Resolve after movement alongside other overhead bursts, with current hulls and cover.
        void Dive(Section s)
        {
            var g=Desk(s.Side).Units[s.Id];
            if (g.FlightState!=DroneState.Diving) return;
            var air=s.Drone;
            var velocity=(air.DronePoint-air.PreviousDronePoint)/Step;
            // A common roll caps the whole defence, independently of squad iteration order.
            if (air.DefensiveFire>0 && air.DivePilot.Roll()*1000<Mathf.Min(500,air.DefensiveFire))
            {
                air.DroneTarget=-1;
                air.PatrolCenter=Map.Size.Clamp(air.DronePoint+velocity*.45f);
            }
            air.DefensiveFire=0;
            int i=PersonIndex(air.DroneTarget);
            // Losing the feed freezes the aim point. Never reacquire a runner behind cover.
            if (i>=0 && DroneSees(s,people[i]))
                air.PatrolCenter=people[i].Position;
            else air.DroneTarget=-1;

            (air.PreviousDronePoint,air.PreviousFlight)=(air.DronePoint,air.Flight);
            float remaining=ApproachDive(ref air.DronePoint,ref air.Flight,air.PatrolCenter,Step);
            if (air.DroneTarget>=0 && Interference.Jammed(s.Side,air.DronePoint)) air.DroneTarget=-1;
            const float react=IncomingReactionTicks*Step/DroneDiveSeconds;
            if (air.PreviousFlight>react && air.Flight<=react)
                Incoming(air.PatrolCenter,Ticks+IncomingReactionTicks,Role.Drone,true);
            air.PreviousDrift=air.Drift;
            air.Drift=Vector2.MoveTowards(air.Drift,default,ScoutDrone.HoverAccuracy*Step/DroneSpoolSeconds);
            air.Attitude(velocity);
            if (air.Flight>0 || remaining>0) return;

            dives.Remove(s);
            var pilot=air.DivePilot;
            Refit(s,g);
            AirBurst(s.Company,air.DronePoint,new HitSource(pilot,BattleCause.Drone),Role.Drone);
        }

        void Refit(Section s,Group g)
        {
            var air=s.Drone;
            air.Flight=air.PreviousFlight=0;
            air.BreakAt=air.OrbitStart=0;
            air.Drift=air.PreviousDrift=default;
            air.Settling=0;
            air.DroneTask=Patrol.Local;
            air.DroneTarget=-1;
            air.DroneUntil=Ticks+DroneRefit;
            air.DivePilot=air.Defender=null;
            g.FlightState=DroneState.Refitting;
        }

        // The warning gives the aircraft's position, never the gunner's. Use only a delivered firing contact.
        internal bool PullScoutBack(Group unit,bool planned=false)
        {
            var crew=Team(unit);
            var eye=crew.DronePoint;
            var back=(crew.Position-eye).normalized;
            var desk=Desk(crew.Side);
            float closest=DroneDefenceRange*DroneDefenceRange;
            foreach (var c in desk.Contacts.Values)
            {
                if (c.ByEar || c.Airborne || c.Action!=Sighting.Activity.Firing || !desk.IsContact(c,Ticks)) continue;
                float d=DistanceSquared(eye,c.Position);
                if (d>closest || d==0) continue;
                closest=d;
                back=(eye-c.Position).normalized;
            }
            if (back==default) back=Vector2.right;
            // One watch diameter clears even an unlocated shooter on the near side of the aircraft.
            var retreat=Map.Size.Clamp(eye+back*(2*DroneDefenceRange));
            if (DistanceSquared(crew.Position,retreat)>DroneLink*DroneLink || KnownInterference(crew,retreat,0))
                retreat=Vector2.MoveTowards(eye,crew.Position,2*DroneDefenceRange);
            // Looking away is no reason to march the crew off.
            return !BeyondRadio(unit,retreat) && SetPatrol(unit,retreat,true,planned)==null;
        }

        bool WatchMark(Section crew,Vector2 mark)
        {
            if (Ticks<crew.Drone.UnderFireUntil) return false;
            var aim=Vector2.MoveTowards(crew.Position,mark,DroneLink-1);
            // Observe from the near side of the orbit if the target remains visible over intervening cover.
            var near=Vector2.MoveTowards(mark,crew.Position,DroneOrbit);
            if (DistanceSquared(crew.Position,near)<DistanceSquared(crew.Position,aim) &&
                DroneSeesPoint(near,mark,Map.Elevation(mark)+ObservationHeight)) aim=near;
            return !KnownInterference(crew,aim,0) && SetPatrol(Desk(crew.Side).Units[crew.Id],aim,true,planned:true)==null;
        }

        internal void ScoutAhead(Commander ai,Section s,Group unit)
        {
            s.Drone.PatrolAfter=Ticks+10*Production.TicksPerSecond;
            var desk=Desk(s.Side);
            // The desk retires stale, disproved and surrendered contacts before this patrol.
            float reach=ai.ScoutReach;
            Sighting? vehicle=null, approach=null;
            foreach (var report in desk.Contacts.Values)
            {
                if (!Linked(report.Position)) continue;
                if (!report.Stats.Human)
                {
                    if (report.Stats.DirectArmor && !report.Stats.Medical && Newer(report,vehicle)) vehicle=report;
                }
                else if (Newer(report,approach)) approach=report;
            }
            if (vehicle is Sighting seen && !seen.ByEar && desk.IsContact(seen,Ticks))
            {
                var point=seen.Position;
                if (seen.Action==Sighting.Activity.Moving)
                {
                    float lead=Mathf.Min(DroneRadius*.5f,seen.Stats.Speed*(Ticks-seen.At)*Step);
                    var forward=seen.Facing.normalized;
                    bool road=Map.OnRoad(point);
                    for (float d=2;d<=lead;d+=2)
                    {
                        var next=seen.Position+forward*d;
                        if (!Linked(next) || !Map.Size.Inside(next) || road && !Map.OnRoad(next)) break;
                        point=next;
                    }
                }
                if (WatchMark(s,point)) return;
            }
            // A loop over a reported squad would carry the camera straight back into its guns.
            if (approach is Sighting squad && squad.Source==unit.Call && !squad.ByEar && desk.IsContact(squad,Ticks) && WatchMark(s,squad.Position)) return;
            var orbit=ai.ScoutOrbit(s.Position,approach,unit);
            // At the radio limit a loop spends half its time looking back at the crew.
            bool edge=DistanceSquared(s.Position,orbit)>=Laws.Square(DroneLink-DroneOrbit);
            if (!KnownInterference(s,orbit,edge ? 0 : DroneOrbit)) SetPatrol(unit,orbit,edge,planned:true);

            bool Linked(Vector2 p) => DistanceSquared(s.Position,p)<=reach*reach;
            bool Newer(Sighting c,Sighting? prior) => prior is not Sighting last || c.At>last.At ||
                c.At==last.At && DistanceSquared(s.Position,c.Position)<DistanceSquared(s.Position,last.Position);
        }

        // The mast is visible, the enemy's chosen centre is private.
        bool KnownInterference(Section crew,Vector2 goal,float radius)
        {
            foreach (var jam in Jammers)
            {
                if (!jam.Carrier.Hostile(crew) || Ticks>=jam.End) continue;
                var mast=jam.Carrier.Leader;
                if (Battlefield.DistanceToLine(mast.Position,crew.DronePoint,goal)<=JamReach+JamRadius+radius &&
                    (DroneSees(crew,mast) || Visible(mast,crew.Side,record:false))) return true;
            }
            return false;
        }

        internal void Sweep(Section s,Radio radio)
        {
            // One transmission time for the entire frame, even when two drones overlap.
            var desk=Desk(s.Side);
            if (!desk.Units[s.Id].Scouting) return;
            if (DronePose(desk.Units[s.Id],1,out var point,drift:false))
                foreach (var army in sides)
                {
                    byte side=SideBit(army.Side);
                    if (!Hostile(army.Side,s.Side) || (s.Drone.Heard&side)!=0 ||
                        Listener(point,army.Side,DroneDb) is not Section watch) continue;
                    s.Drone.Heard|=side;
                    watch.Overhead=(point,Ticks+Person.ContactInterval);
                    if (watch.Side==army.Side) Desk(army.Side).Net?.Overhead(watch,Ticks);
                    Desk(army.Side).LogAt(Ticks,DeskUpdate.Hazard,watch.Call+" / Drone overhead",true,
                        unit:watch.Side==army.Side ? watch.Id : -1);
                }
            List<Sighting> frame=null;
            foreach (var p in PeopleNear(s.DronePoint,DroneRadius))
            {
                if (!p.Team.Hostile(s) || !InDroneView(s.DronePoint,p) ||
                    desk.PendingDroneReports.TryGetValue(p.Key,out int pending) && pending>=Ticks ||
                    desk.Contacts.TryGetValue(p.Key,out var seen) && seen.At>=Ticks || !AerialSight(s.DronePoint,p,s.Drone.Height(Ticks))) continue;
                (frame??=new()).Add(new Sighting(p,Ticks,s.Call));
            }
            if (frame!=null) radio.ReportDrone(s,frame,Supported(s));
            LookOver(s,radio);
        }

        // A marked spot the camera sees into, with no enemy in view round it, counts as looked at once the word is in.
        // Whoever hides behind something stays unseen, so a house or a trench is never taken for empty.
        void LookOver(Section s,Radio radio)
        {
            var desk=Desk(s.Side);
            var force=Of(s.Side);
            float altitude=s.Drone.Height(Ticks);
            List<Vector2> empty=null;
            foreach (var report in desk.Contacts.Values)
                if (!report.ByEar && report.Post<0 && report.Action!=Sighting.Activity.DugIn && !desk.IsContact(report,Ticks))
                    Check(report.Position,report.At);
            foreach (var threat in force.Heavy.All)
                if (threat.Report is Sighting held && !held.ByEar && held.Post<0 && held.Action!=Sighting.Activity.DugIn) Check(held.Position,Laws.MarkerReview(held));
            if (Planner(force) is { } planner)
                foreach (var scar in planner.picture.Scars) Check(scar.Position,scar.At+300);
            if (empty!=null) radio.ReportEmpty(s,empty,Ticks,Supported(s));

            void Check(Vector2 at,int since)
            {
                if (Ticks<=since || desk.SeenEmpty(at,since) || desk.EmptyLooks.TryGetValue(at,out var sent) && !sent.heard &&
                    Ticks-sent.seen<CommandPost.Expiry || empty?.Contains(at)==true) return;
                if (!HeavyWeapons.OpenToAir(Map,at) ||
                    !DroneSeesPoint(s.DronePoint,at,Map.Elevation(at)+Laws.KneelingEye,altitude)) return;
                // As near as our own people's quiet counts: further off than a soldier looks, since nobody searches on foot.
                foreach (var p in PeopleNear(at,HeavyWeapons.QuietReach))
                    if (p.Team.Hostile(s) && DistanceSquared(p.Position,at)<=HeavyWeapons.QuietReach*HeavyWeapons.QuietReach &&
                        InDroneView(s.DronePoint,p) && AerialSight(s.DronePoint,p,altitude)) return;
                (empty??=new()).Add(at);
            }
        }

        internal bool DroneSees(Section s,Person p)
        {
            if (!p.Team.Hostile(s)) return false;
            if (Desk(s.Side).Units[s.Id].Scouting)
                return InDroneView(s.DronePoint,p) && AerialSight(s.DronePoint,p,s.Drone.Height(Ticks));
            // During a dive only the locked contact can stay visible.
            return s.DroneTarget==p.Key && Ticks<s.DroneUntil && s.CanScout(Ticks,out var pad) && !DroneJammed(s,pad) &&
                InDroneView(s.DronePoint,p) && !ProtectedYard(s.Company,p.Position) &&
                AerialSight(s.DronePoint,p,DroneAltitude(s.Flight));
        }

        static bool InDroneView(Vector2 eye,Person p) =>
            p.Mobile && !p.Team.Isolated &&
            DistanceSquared(eye,p.Position)<=DroneRadius*DroneRadius;

        bool AerialSight(Vector2 eye,Person p,float altitude=DroneHeight,float reach=0)
        {
            if (Deployed.Covers(p)) return false;
            if (p.Inside && !p.OnDeck && (!p.AtPost || p.Ducked)) return false;
            return DroneSightLine(eye,altitude,p.Position,p,reach);
        }

        bool DroneSightLine(Vector2 eye,float altitude,Vector2 aim,Person p,float reach=0)
        {
            int post=p.AtPost && !p.OnDeck ? p.Post : -1;
            if (post>=0) aim=p.Aperture;
            var delta=aim-eye;
            float d=delta.sqrMagnitude;
            if (reach==0) reach=PatrolCamera.RangeTo(p,delta,d,Laws.Silhouette(p,Ticks),p.LightShare(Ticks));
            return Look.InReach(d,reach) && Look.GroundView(Map,eye,altitude,aim,p.EyeHeight(Map,Ticks,target:true)+p.Lift,
                p.Inside ? p.Building : null,post,null,true,reach);
        }

        static float DroneAltitude(float flight) => Mathf.SmoothStep(DroneReleaseHeight,DroneHeight,flight);

        internal static float DroneGroundRadius(float reach) => Mathf.Min(DroneRadius,reach);

        bool DroneSeesPoint(Vector2 eye,Vector2 at,float height,float altitude=DroneHeight)
        {
            float reach=PatrolCamera.Reach(Map.SightShare(Ticks));
            return Look.InReach(DistanceSquared(eye,at),DroneGroundRadius(reach)) &&
                Map.ClearSight(eye,altitude,at,height-Map.SightBase(at,null),reach:reach);
        }

        bool AirObserves(int side,Vector2 at,float height) => AirObserves(side,at,height,out _);

        bool AirObserves(int side,Vector2 at,float height,out Person pilot)
        {
            pilot=null;
            foreach (var force in sides) if (!Hostile(force.Side,side) && force.Air.Covers(Ticks,at)) return true;
            foreach (var force in sides)
            {
                if (Hostile(force.Side,side)) continue;
                var desk=Desk(force.Side);
                // A single-player opponent has a roster but no presentation picture.
                foreach (var drone in Picture(force.Side)?.Drones ?? Teams(force.Side))
                    if (drone.Role==Role.Drone && desk.Units[drone.Id].Scouting &&
                        drone.CanScout(Ticks,out _,out var observer) && DroneSeesPoint(drone.DronePoint,at,height,drone.Drone.Height(Ticks)))
                    {
                        pilot=observer;
                        return true;
                    }
            }
            return false;
        }

        internal void VisibleEnemyDrones(float fraction,bool airFeed,List<(Vector3 point,Faction equipment,float yaw,Vector2 lean)> output) =>
            EnemyDrones(fraction,airFeed,output,null);

        internal void AudibleEnemyDrones(float fraction,List<Vector3> output) =>
            EnemyDrones(fraction,false,null,output);

        internal bool NoticesDrone(Section watch) => EnemyDrones(1,false,null,null,watch);

        // An observed aircraft reveals nothing about its pilot or mission. Hearing alone gives no identification.
        bool EnemyDrones(float fraction,bool airFeed,List<(Vector3,Faction,float,Vector2)> visible,List<Vector3> audible,Section watch=null)
        {
            visible?.Clear();
            audible?.Clear();
            foreach (var army in sides)
            {
                if (army.Side==Viewer || watch!=null && !Hostile(army.Side,Viewer)) continue;
                foreach (var s in Picture(army.Side)?.Drones ?? Teams(army.Side))
                {
                    if (s.Role!=Role.Drone || s.Flight<=0 ||
                        !DronePose(Desk(army.Side).Units[s.Id],fraction,out var point,drift:false)) continue;
                    var center=point+s.Drone.Sway(fraction);
                    if (watch!=null)
                    {
                        if (HeardBy(point,Viewer,DroneDb,watch)) return true;
                        var at=point.Ground();
                        float height=point.y-Map.SightBase(at,null);
                        foreach (var p in watch.People)
                            if (p.Mobile && new Look(p,Ticks,true).Sees(Map,at,height)) return true;
                    }
                    else if (audible!=null)
                    {
                        if (HeardBy(point,Viewer,DroneDb)) audible.Add(center);
                    }
                    else if (airFeed ? AirSeesPoint(point) : Own.Beaten || SeenBlast(point,Viewer))
                        visible.Add((center,s.Equipment,Mathf.LerpAngle(s.PreviousDroneYaw,s.DroneYaw,fraction),
                            Vector2.Lerp(s.PreviousDroneLean,s.DroneLean,fraction)));
                }
            }
            return false;
        }

        internal bool DronePose(Group g,float fraction,out Vector3 point,bool drift=true)
        {
            var s=Team(g);
            point=default;
            if (s.Wiped || s.Safe || s.Drone is not ScoutDrone air) return false;
            float flight=Mathf.Lerp(air.PreviousFlight,air.Flight,fraction);
            if (flight<=0) return false;
            var at=Vector2.Lerp(air.PreviousDronePoint,air.DronePoint,fraction);
            // Clear the operator, then climb.
            float ground=Map.Elevation(at);
            float height=ground+DroneAltitude(flight);
            height+=Mathf.Lerp(air.Height(Ticks-1),air.Height(Ticks),fraction)-DroneHeight;
            // Losing the roof post can trigger recall while the terrace is still solid.
            if (flight<1 && g.FlightState!=DroneState.Diving &&
                s.Leader is { Inside:true, Building:{ HasTerrace:true, RoofRemains:true } roof })
            {
                float deck=Map.Natural(roof.Center)+roof.Floor+roof.RoofLevel;
                height=Mathf.SmoothStep(deck+DroneReleaseHeight,ground+DroneHeight,flight);
            }
            point=at.World(height);
            if (drift) point+=air.Sway(fraction);
            return true;
        }
    }
}
