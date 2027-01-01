using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal static class LastOut
    {
        internal const string Enemy=" / Enemy crew. Send infantry to take prisoners";
        internal const string Waiting="Waiting for pickup", Prisoner="Crew member taken prisoner / ";
        internal const string Rescue="Reach stranded crew", Capture="Take crew prisoner";
        internal const string Call="Crew out. Send infantry or a transport", Heard="Crew distress call";
    }

    public sealed partial class Force
    {
        // These people already count in Personnel. Keep their rank until the next muster.
        internal readonly List<Person> ReturnedCrew=new();
        internal Person TakeCrew(int newKey)
        {
            if (ReturnedCrew.Count==0) return null;
            var man=ReturnedCrew[0];
            ReturnedCrew.RemoveAt(0);
            man.Team.History?.Rejoined?.Add(newKey,man.Key);
            return man;
        }
    }

    // The cab of a lost vehicle still holds a man who can't get out by himself. The first who lands at its door turns round,
    // takes him under the arms, goes backwards with him until his boots are off the sill, and drags him behind cover.
    internal sealed partial class Person
    {
        // Metres straight back from the door: the length of the man he pulls and his own arms, less where he starts.
        internal const float PullWay=1.45f;
        // From the seat to the door, for the man inside.
        const float SeatReach=1;
        // He leans in and gets hold, takes half a second to get him moving, and goes on at an even pace.
        const float Grasp=1, Setoff=.5f, Backwards=1.5f;
        // He lands with his back to the cab and steps round first.
        const int RoundTicks=30;
        internal const int PullTicks=(int)((Grasp+Backwards)*Production.TicksPerSecond);
        // Metres back from the door after that many seconds.
        internal static float Pulled(float seconds)
        {
            float t=Mathf.Clamp(seconds-Grasp,0,Backwards);
            return PullWay*(t<Setoff ? t*t/(2*Setoff) : t-Setoff/2)/(Backwards-Setoff/2);
        }

        // How far beside the middle of the door he can stand and still pull straight.
        internal const float DoorHalf=.3f;
        // Straight out from the cab door on that side.
        internal Vector2 CabSide(Vector2 foot)
        {
            var side=Vector2.Perpendicular(Facing);
            return Vector2.Dot(foot-Position,side)<0 ? -side : side;
        }

        // Only the two front seats are behind the cab doors.
        internal int HurtInCab => Team.Vehicle.Plates.CabDoor==0 ? -1 : Crew.Hurt(0) ? 0 : Crew.Hurt(1) ? 1 : -1;

        internal void TakeHold(Person mate,int tick)
        {
            var away=LeftHull.CabSide(Position);
            patient=mate;
            mate.Helper=this;
            liftSpot=Position;
            liftSince=tick+RoundTicks;
            Dragging=true;
            Duty=Duty.Carrying;
            mate.Duty=Duty.Evacuated;
            mate.TravelWith(Position-away*SeatReach,away);
        }

        // One tick of it.
        bool PullStep(Battlefield map,int tick)
        {
            if (!Rescues) return false;
            var game=map.Routes.Game;
            Velocity=Vector2.zero;
            Stance=Stance.Stand;
            if (patient==null) return true;
            var away=patient.Facing;
            if (tick<liftSince)
            {
                // Rounds came in or the cab caught fire before he had hold of him.
                if (!game.CanFetch(this))
                {
                    Release();
                    game.RunFromHull(this);
                    return true;
                }
                TurnOnFoot(-away);
                return true;
            }
            float time=(tick-liftSince)/(float)PullTicks;
            var at=liftSpot+away*Pulled((tick-liftSince)*Skirmish.Step);
            Velocity=(at-Position)/Skirmish.Step;
            Position=at;
            Facing=away;
            patient.Position=at-away*Mathf.Lerp(SeatReach,CarryReach,time);
            if (time<1) return true;
            LeftHull.Rescuer=null;
            patient.SavedBy(this,tick,BattleCause.Evacuation);
            // Out of the fire first. Where there is nothing to hide behind he sees to him right there.
            var shelter=game.Shelter(this) ?? Position;
            patient.Goal=patient.Team.Destination=shelter;
            if (Goal==liftSpot) Goal=Team.Destination=shelter;
            if (shelter==Position || !StartCarry(map,shelter,tick,true)) EndCarry();
            return true;
        }
    }

    public sealed partial class Skirmish
    {
        // Where a man goes who has just got out of a lost vehicle.
        internal Vector2? Shelter(Person man)
        {
            if (FromWreck(man.LeftHull,man.Position) is Vector2 cover) return cover;
            return StraightOut(man,5);
        }

        Vector2? StraightOut(Person man,float metres)
        {
            var from=man.Position;
            return Map.Routes.NearestReachable(from,from+man.LeftHull.ExitFacing(from)*metres,Travel.Foot,out var at,3) ? at : null;
        }

        // He stands right in front of the cab door, with room to go straight back from it.
        bool BeforeCab(Person hull,Vector2 foot)
        {
            var away=hull.CabSide(foot);
            return Mathf.Abs(Vector2.Dot(foot-hull.Position,hull.Facing)-hull.Team.Vehicle.Plates.CabDoor)<Person.DoorHalf && Map.Routes.OpenSegment(foot,foot+away*Person.PullWay,Travel.Foot);
        }

        internal void RunFromHull(Person man)
        {
            var cover=FromWreck(man.LeftHull,man.Position);
            // With nothing to hide behind, a burning hull is still no place to stand beside. A farther spot may not be open.
            if (man.LeftHull.OnFire) cover??=StraightOut(man,25) ?? StraightOut(man,18) ?? StraightOut(man,12);
            if ((cover??StraightOut(man,5)) is Vector2 to) man.Accept(Map,to,man.Team.LastOrder);
        }

        // Nobody stays at a door that burns or is shot at, and an order comes before his mate.
        internal bool CanFetch(Person man) => !man.LeftHull.OnFire && !man.UnderFire(Ticks) &&
            man.Team.Accepted.Kind==null;

        void TakeHold(Person man)
        {
            var hull=man.LeftHull;
            int seat=hull.HurtInCab;
            var mate=Add(man.Team.Side,Profile.Crewman,$"{hull.Team.Call} {VehicleCrew.Station(hull.Team.Role,seat).ToLowerInvariant()}",man.Position,name:hull.Team.CrewName(seat)).Leader;
            (mate.CrewSeat,mate.LeftHull,mate.Lands)=(seat,hull,Ticks);
            mate.Experience=hull.Experience;
            // The hit on the vehicle is on record already.
            mate.ApplyWound(true,-1,1,-1,default);
            mate.SetInjuryCue(Ticks);
            man.TakeHold(mate,Ticks);
            var desk=Desk(man.Team.Side);
            desk.Net?.Fetched(desk.Units[man.Team.Id],Ticks);
        }

        // Unarmed he doesn't look round for the wounded of others, but he sees to those he got out with, and comes back to them
        // when he had to leave them.
        void SeeToCrew(Person man)
        {
            // First he goes where he was sent.
            if (!man.AvailableForAid(Ticks) || man.TravelPending && man.Team.Accepted.Kind!=null) return;
            Person hurt=null;
            float best=float.PositiveInfinity;
            foreach (var team in Teams(man.Team.Side))
            {
                var mate=team.Leader;
                if (mate==man || mate.LeftHull!=man.LeftHull || mate.Health is not (Condition.Unable or Condition.Injured)) continue;
                float cost=man.AidCost(mate,DistanceSquared(mate.Position,man.Position),Ticks);
                if (cost<best) (best,hurt)=(cost,mate);
            }
            if (hurt!=null) man.SetOutFor(Map,hurt,Ticks);
        }

        // The first one down calls once for the whole crew. The position on the air is the wreck, not a tracking fix.
        void CrewCall(Person man)
        {
            var hull=man.LeftHull;
            var team=man.Team;
            team.Respond(LastOut.Waiting);
            foreach (var other in Teams(team.Side))
                if (other.Leader.LeftHull==hull && other.Leader.Lands<man.Lands) return;
            int at=Ticks;
            var point=hull.Position;
            var payload=new LanHash(RadioEvent.Loss);
            payload.Add(man.Key); payload.Add(at); payload.Exact(point);
            RadioFor(team.Side).Report(team,Supported(team),payload,()=>
                Desk(team.Side).LogAt(Ticks,DeskUpdate.Info,$"{hull.Team.Call} / {LastOut.Call}",true,point,at,unit:team.Id));

            int heard=0;
            foreach (var radio in PeopleNear(point,RadioReach,Opponents(team.Side)))
            {
                var squad=radio.Team;
                if (!squad.Hostile(team) || !radio.Mobile || radio.Slot!=squad.Stats.RadioSlot ||
                    (heard&SideBit(squad.Side))!=0 || DistanceSquared(radio.Position,point)>RadioReach*RadioReach ||
                    Interference.Jammed(squad.Side,radio.Position)) continue;
                heard|=SideBit(squad.Side);
                var call=new Sighting(man.Key,at,LastOut.Heard,point,default,Profile.Crewman);
                RadioFor(squad.Side).Share(radio,new Sighting.Snapshot(call),Supported(squad));
            }
        }

        // With their own infantry beside them they go at once. Alone they set out when it has been quiet, unless fetched first.
        bool CrewCanReturn(Person man) => NearbyInfantry(man.Team,friendly:true)!=null ||
            Ticks-man.Lands>=Person.QuietTicks && !man.UnderFire(Ticks) && NearbyInfantry(man.Team)==null;
    }

    public sealed partial class Commander
    {
        // Only reported survivors and fresh enemy fixes. One nearby squad per site, with priority to our own.
        void ReachCrew()
        {
            foreach (var crew in desk.Units)
                if (crew.Stats==Profile.Crewman && crew.Commandable && Heard(crew) && !crew.ActiveOrder && !crew.UnderFire &&
                    crew.Riding==null && crew.Boarding==null && crew.Issued==0)
                    Send(crew.Position,true);
            foreach (var seen in picture.Contacts.Values)
                if (seen.Stats==Profile.Crewman && desk.IsContact(seen,now) && seen.Located(now))
                    Send(seen.Position,false);

            void Send(Vector2 point,bool rescue)
            {
                const float near=Skirmish.WitnessReach*Skirmish.WitnessReach;
                if (picture.UnderGuns(point) || Orders.Exists(d=>d.Purpose==MovePurpose.Service && (d.Point-point).sqrMagnitude<=near)) return;
                Group best=null;
                Vector2 goal=default;
                float cost=Skirmish.RunnerReach;
                foreach (var g in desk.Units)
                {
                    if (!g.Ready || !g.Stats.Human || !Heard(g) || g.Riding!=null || g.Party>=0) continue;
                    if ((g.Position-point).sqrMagnitude<=near || g.ActiveOrder && (g.Destination-point).sqrMagnitude<=near) return;
                    if (!g.Stats.CanCapture || g.ActiveOrder || g.Posted || g.UnderFire || g.RecentFire(now) ||
                        Committed(g.Id) || !FreeToHelp(g) || !CanTask(g,0,false) || Orders.Exists(d=>d.Group==g.Id) ||
                        Notes(g).Recovering.HasValue || UnrelievedPost(g,desk,now).HasValue) continue;
                    float distance=Vector2.Distance(g.Position,point);
                    if (distance>=cost || !Unseen(g.Position,point) ||
                        !map.Routes.NearestReachable(g.Position,point,Travel.Foot,out var at,(int)Look.Close)) continue;
                    (cost,best,goal)=(distance,g,at);
                }
                if (best!=null) Task(best,new Direction(best.Id,goal,rescue ? LastOut.Rescue : LastOut.Capture)
                    { Purpose=MovePurpose.Service },0);
            }
        }
    }
}
