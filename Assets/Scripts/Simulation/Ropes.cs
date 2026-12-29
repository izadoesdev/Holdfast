using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A rider leaves the protected seat at the sill. Only this descent owns his height.
    [LanState]
    internal sealed class RopeSlide
    {
        internal readonly int Line,Duration;
        internal readonly float Drop,Floor;
        [LanLocal("Fixed by the aircraft or the parapet the rope hangs from")] internal readonly float Beam;
        // Off a flat roof there is no door to step out of. He climbs over the parapet first, from From to Foot.
        internal readonly int Over;
        internal readonly Vector2 From,Foot,Goal;
        internal int Start;
        internal bool Paused;
        internal float Rise,DeckRise,FallSpeed;
        [LanLocal("Worked out anew in every step")] internal float Rim;
        internal bool Falling => FallSpeed>0;

        internal RopeSlide(int tick,int line,float drop,float floor,float beam)
        {
            Start=tick; Line=line; Drop=Rise=drop; Floor=floor; Beam=beam;
            Duration=Laws.RopeTicks(drop);
        }

        internal RopeSlide(int tick,int over,float drop,float floor,Vector2 from,Vector2 foot,Vector2 goal)
            : this(tick+over,0,drop,floor,ShotPath.FlatParapet) => (Over,From,Foot,Goal)=(over,from,foot,goal);

        // The rope hangs from the house, not from an aircraft.
        internal bool OffRoof => Over>0;
        internal float Crossed(float tick) => OffRoof ? Mathf.Clamp01((tick-Start+Over)/Over) : 1;
        // The same arc as over any other wall. Rim is its height in this step.
        internal float Vault(float tick)
        {
            if (Falling) return 0;
            float t=Crossed(tick);
            return 4*t*(1-t)*ShotPath.FlatParapet;
        }

        internal float Progress(int tick,float fraction)
        {
            if (!Falling) return Laws.RopeProgress(tick-Start-(Paused ? 0 : 1-fraction),Duration);
            // Interpolate back from this tick's position and downward speed.
            float back=(1-fraction)*Skirmish.Step;
            return Mathf.Clamp01(1-(Rise+back*(FallSpeed-.5f*Shell.Gravity*back))/Drop);
        }

        internal void Fall(int tick)
        {
            // Keep the downward motion of the last completed step. A rider
            // stopped above a blocked landing lets go from rest.
            if (!Falling && !Paused)
            {
                float previous=Drop*(1-Laws.RopeProgress(tick-Start-2,Duration));
                FallSpeed=Mathf.Max(0,(previous-Rise)/Skirmish.Step);
            }
            Paused=false;
            Rise=Mathf.Max(0,Rise-(FallSpeed+.5f*Shell.Gravity*Skirmish.Step)*Skirmish.Step);
            FallSpeed+=Shell.Gravity*Skirmish.Step;
        }

        // From an aircraft he keeps his seat's number and its rope. Off a roof the rope is known by its two ends.
        internal void State(ref Skirmish.LanHash h,bool ontoRoof)
        {
            h.Add(Start);
            if (OffRoof) { h.Add(Over); h.Exact(From); h.Exact(Foot); h.Exact(Goal); }
            else { h.Add(Line); h.Add(Duration); }
            h.Exact(new Vector2(Floor,Drop)); h.Exact(new Vector2(Rise,FallSpeed));
            if (ontoRoof && !OffRoof) { h.Add(Paused); h.Add(DeckRise); }
        }
    }

    internal sealed partial class Person
    {
        internal RopeSlide Descent;

        internal bool HasRopers => Bench!=null && System.Array.Exists(Bench,static p=>p?.Descent!=null);

        // Coming down on the engines that are left a rider keeps his grip, as long as the cabin stays above him and in place.
        internal bool HoldsRope(RopeSlide slide) => !Flight.Unpowered || EngineRunning && Velocity==default &&
            Flight.Level+Team.Vehicle.Plates.Rope.Sill>slide.Floor+slide.Rise;

        // TC 21-24, pp. 5-10, 5-21, 5-28. Count riders across all squads using the same beam.
        internal bool RopeReady(int line,int tick)
        {
            int count=0;
            foreach (var man in Bench)
                if (man?.Descent is { } slide)
                {
                    if (slide.Falling || !man.Mobile) return false;
                    if (slide.Line!=line) continue;
                    if (slide.Paused || tick-slide.Start<Production.TicksPerSecond) return false;
                    count++;
                }
            return (count+1)*Team.Vehicle.Airframe.PassengerKg<=Laws.RopeLimitKg;
        }

        // Out of the room without the stairs or the door. The rope has him from here.
        internal void StepOffRoof(Battlefield map,int tick)
        {
            after=null;
            Goal=Position;
            FinishExit(map,tick,false);
            StandDown(tick);
        }

        internal void ClearRopeLanding(Battlefield map,int tick,Structure roof)
        {
            // A casualty cannot take a post. Use the same reachable place
            // beside the house as an injured occupant leaving a lost room.
            Abandon();
            Building=roof;
            Eject(map,tick);
        }
    }

    public sealed partial class Skirmish
    {
        // The points on the ground follow the two beams in the vehicle rig.
        static Vector2 RopePoint(Section vehicle,int line,out Vector2 outward) =>
            RopePoint(vehicle,vehicle.Position,vehicle.Leader.Facing,line,out outward);

        static Vector2 RopePoint(Section vehicle,Vector2 at,Vector2 forward,int line,out Vector2 outward)
        {
            outward=Vector2.Perpendicular(forward)*(line==1 ? 1 : -1);
            var rope=vehicle.Vehicle.Plates.Rope;
            return at+forward*rope.Forward+outward*rope.Offset;
        }

        const string RopesBlocked="Ropes blocked. Choose a clear landing area";

        const string RopesShort="The ropes don't reach that roof. What stands beside it is too tall";

        static bool RopeLongEnough(Section aircraft,float drop)
        {
            var rope=aircraft.Vehicle.Plates.Rope;
            return drop>0 && drop+rope.Beam-rope.Sill+Laws.RopeSlack<=Laws.RopeLength;
        }

        // Open ground at the foot of the rope, and a rope long enough from the height it has to hover at there.
        bool RopeReaches(Section aircraft,Vector2 hover,Vector2 boots,bool ground) =>
            TransportClear(aircraft,boots,approach:boots,ground:ground) &&
            RopeLongEnough(aircraft,Aviation.RopeLevel(aircraft.Vehicle,Map.RotorClearance(hover,aircraft.Vehicle.Airframe.Radius),
                Helicopters.FlightGround(aircraft,hover))+aircraft.Vehicle.Plates.Rope.Sill-Map.PhysicalHeight(boots));

        // The one question about a drop on open ground: can everybody aboard come down here? Asked before take-off, in the
        // preview and by the planner about the ground alone, on the spot about everybody who is there.
        bool RopeRoom(Section aircraft,Vector2 at,Vector2 nose,bool ground)
        {
            // The ropes themselves, also for a squad that is still on its way to the aircraft.
            for (int line=1;line<=2;line++)
                if (!RopeReaches(aircraft,at,RopePoint(aircraft,at,nose,line,out var side)+side*Laws.RopeGrip,ground)) return false;
            foreach (var squad in Teams(aircraft.Side))
            {
                if (squad.Riding!=aircraft || !squad.HasPassenger) continue;
                System.Span<Vector2> spots=stackalloc Vector2[squad.People.Length];
                if (!ExitSpots(aircraft,squad,spots,false,true,at,nose,ground)) return false;
                if (ground) continue;
                for (int line=1;line<=2;line++)
                    if (!Map.StepClear(aircraft.Leader,RopePoint(aircraft,at,nose,line,out var outward)+outward*Laws.RopeGrip)) return false;
            }
            return true;
        }

        // Whether its ropes reach the deck from beside the middle of a roof. What stands next door, a chimney say, can keep
        // the rotor too high for them.
        internal bool RoofReach(Section aircraft,Structure roof,Vector2 nose)
        {
            var craft=aircraft.Vehicle;
            var hover=roof.RopeDrop.middle-nose*craft.Plates.Rope.Forward;
            float deck=roof.DeckHeight(Map);
            return RopeLongEnough(aircraft,Aviation.RopeLevel(craft,Map.RotorClearance(hover,craft.Airframe.Radius),deck)+craft.Plates.Rope.Sill-deck);
        }

        internal bool RoofReach(Section aircraft,Structure roof) =>
            RoofReach(aircraft,roof,roof.RopeDrop.nose) || RoofReach(aircraft,roof,-roof.RopeDrop.nose);

        // Which way it stands over a roof: along the ropes there, the nose to the side it would like, or to the other one
        // if the ropes reach only from there.
        internal Vector2 RoofNose(Section aircraft,Structure roof,Vector2 toward)
        {
            var nose=roof.RopeDrop.nose;
            if (Vector2.Dot(toward,nose)<0) nose=-nose;
            return !RoofReach(aircraft,roof,nose) && RoofReach(aircraft,roof,-nose) ? -nose : nose;
        }

        // Where it would set its squad down when sent to this place: here, or the nearest spot within reach on foot of it.
        // A pad and a flat roof have their own rules.
        internal Vector2? RopeStop(Group vehicle,Vector2 near)
        {
            if (!vehicle.Stats.Helicopter) return near;
            var aircraft=Team(vehicle);
            near=Helicopters.FlightGoal(vehicle,near,out var pad);
            if (pad!=null) return near;
            if (Map.StructureAt(near,0) is { RoofAccess:true } roof) return RoofReach(aircraft,roof) ? near : null;
            return Aviation.Around(aircraft.Leader,near,LocalReach,at=>RopesClear(aircraft,at));
        }

        bool RopesClear(Section aircraft,Vector2 at)
        {
            var way=at-aircraft.Position;
            var nose=way.sqrMagnitude<=1 ? aircraft.Leader.Facing : Helicopters.Broadside(aircraft,at,way.normalized);
            // Sent to over a flat roof it would let them down on that.
            return Map.Size.Inside(at,aircraft.Vehicle.Airframe.Length*.5f) && Map.StructureAt(at,0) is not { RoofAccess:true } &&
                RopeRoom(aircraft,at,nose,ground:true);
        }

        // Over the place, and somebody or something is under the ropes. It moves over to the nearest free spot and lets the
        // rest down there. False when there is none, or when it is not the ground that stops them.
        bool MoveRopes(Section aircraft)
        {
            var pilot=aircraft.Leader;
            if (pilot.Flight.Unpowered || pilot.Flight.Land || aircraft.Accepted.Building.HasValue) return false;
            // Whoever is on the ropes comes down first.
            if (pilot.HasRopers) return true;
            var nose=pilot.Facing;
            if (Aviation.Around(pilot,aircraft.Drop?.Point ?? pilot.Position,LocalReach,at=>
                (at-pilot.Position).sqrMagnitude>1 && Map.Size.Inside(at,aircraft.Vehicle.Airframe.Length*.5f) &&
                Map.StructureAt(at,0)==null && Helicopters.Open(pilot,at) && RopeRoom(aircraft,at,nose,ground:false)) is not Vector2 spot) return false;
            foreach (var squad in Teams(aircraft.Side))
                if (squad.Riding==aircraft) { squad.Landings=null; squad.DoorBlocked=0; }
            Helicopters.Send(pilot,spot,false);
            pilot.Duty=Duty.Moving;
            aircraft.Heading=nose;
            aircraft.Respond("Ropes blocked. Moving over to clear ground");
            return true;
        }

        // Men on a rope off a roof, in the order they went over.
        readonly List<Person> ropes=new();

        // Leaves the room for a rope over the parapet: top on the deck, foot on the ground outside the wall, then on to
        // goal. False when he has to wait for the man ahead, the weight on the rope or somebody at its foot.
        internal bool RopeDown(Person p,Vector2 top,Vector2 foot,Vector2 goal)
        {
            if (!p.Mobile || p.Descent!=null || !p.Inside || !p.OnDeck) return false;
            int over=p.ClimbTime(CoverMaterial.Stone,false),start=Ticks+over,count=1;
            foreach (var other in ropes)
            {
                if (other.Descent.Foot!=foot) continue;
                if (other.Descent.Falling || !other.Mobile || start-other.Descent.Start<Production.TicksPerSecond) return false;
                ++count;
            }
            // TC 21-24 gives the limit for the attachment and the loaded man, whatever it hangs from.
            if (count*Laws.TroopKg>Laws.RopeLimitKg) return false;
            // He lands beside a casualty. Somebody on his feet has to move off first.
            foreach (var other in people)
                if (other.Mobile && !other.Inside && other.Descent==null && (other.Position-foot).sqrMagnitude<BodyGap*BodyGap) return false;
            float floor=Map.PhysicalHeight(foot),drop=p.Building.DeckHeight(Map)-floor;
            p.StepOffRoof(Map,Ticks);
            p.Descent=new RopeSlide(Ticks,over,drop,floor,top,foot,goal);
            p.TravelWith(top,(top-foot).normalized);
            p.Stance=Stance.Stand;
            ropes.Add(p);
            p.Team.LocalReports[p.Slot]=new PersonReport(p,Ticks);
            return true;
        }

        void StepRopes()
        {
            for (int i=0;i<ropes.Count;i++)
            {
                var p=ropes[i];
                var slide=p.Descent;
                p.Previous=p.Position;
                bool falling=!p.Mobile || slide.Falling;
                slide.Rim=falling ? 0 : slide.Vault(Ticks);
                p.Position=falling ? slide.Foot : Vector2.Lerp(slide.From,slide.Foot,slide.Crossed(Ticks));
                if (!SlideStep(p,falling)) continue;
                ropes.RemoveAt(i--);
                p.Descent=null;
                if (slide.Falling && p.Mobile) p.Wound(true,Ticks);
                if (p.Mobile)
                {
                    p.NextCheck=Ticks+1;
                    // An order that reached him on the rope comes first.
                    p.Accept(Map,p.Goal==slide.From ? slide.Goal : p.Goal,p.Team.LastOrder);
                }
                p.Team.LocalReports[p.Slot]=new PersonReport(p,Ticks);
            }
        }

        // One tick on a rope, hand over hand or in free fall. True when he is down.
        bool SlideStep(Person p,bool falling)
        {
            var slide=p.Descent;
            if (falling)
            {
                // StepSection skips everybody on a line, including casualties.
                // Retain the seat and the drop datum until the body touches down.
                p.Bleed(Map,Ticks);
                slide.Fall(Ticks);
                return slide.Rise<=0;
            }
            slide.Rise=slide.Drop*(1-slide.Progress(Ticks,1));
            return Ticks-slide.Start>=slide.Duration;
        }

        void ContinueSlide(Person p,bool emergency)
        {
            var slide=p.Descent;
            var carrier=p.Carrier;
            var roof=p.Team.DropRoof;
            carrier.GateRequest=Ticks;
            if (roof!=null) slide.DeckRise=slide.Floor-Map.PhysicalHeight(p.Position);
            bool falling=emergency || !p.Mobile || slide.Falling;
            if (!falling)
            {
                // A man may still be clearing the landing. Stop the whole file
                // behind the next pair of boots, including riders from another squad.
                slide.Paused=false;
                if (roof!=null && roof.RoofOpen(p.Team.Side) && !roof.DeckClear(p.Position))
                    foreach (var rider in carrier.Leader.Bench)
                        if (rider?.Descent is { } lower && lower.Line==slide.Line &&
                            (lower.Paused || Ticks-lower.Start>=lower.Duration))
                        {
                            slide.Paused=true;
                            ++slide.Start;
                            return;
                        }
            }
            if (!SlideStep(p,falling)) return;
            p.ClearSeat();
            if (slide.Falling)
            {
                if (p.Mobile) p.Wound(true,Ticks,source:carrier.Leader.Flight.Hit);
                if (roof!=null) p.ClearRopeLanding(Map,Ticks,roof);
            }
            else
            {
                p.NextCheck=Ticks+1;
                if (roof!=null) p.LandOnRoof(Map,Ticks,roof);
                else p.Accept(Map,p.Team.Landings[p.Slot],p.Team.LastOrder);
            }
            p.Team.LocalReports[p.Slot]=new PersonReport(p,Ticks);
        }

        // Who goes down this rope next, or nobody yet: over a house that is still free, not before they have their places in it.
        // The picture asks as well, so that the same man gets up from the bench.
        internal Person NextOnRope(Section squad,Section aircraft,int line)
        {
            var roof=squad.DropRoof;
            var exit=RopePoint(aircraft,line,out var outward);
            bool held=roof!=null && roof.Hostile(squad.Side) && roof.RoofFight(squad.Side)!=RoofState.Won;
            foreach (var rider in squad.People)
                if (rider.Aboard && rider.Health is not (Condition.Unable or Condition.Dead) &&
                    (held || (roof!=null ? rider.Building==roof && rider.Post>=0 && roof.RopeSuits(rider.Post,exit+outward*Laws.RopeGrip) :
                        squad.Landings!=null && Vector2.Dot(squad.Landings[rider.Slot]-exit,outward)>0))) return rider;
            return null;
        }

        // Once the first man is on the rope his whole squad comes down before the crew does anything else. It takes seconds, and
        // nobody is left behind on a roof without the others. While the enemy holds the house that can last, and a new order
        // counts at once.
        bool LettingDown(Section aircraft)
        {
            var pilot=aircraft.Leader;
            if (!pilot.Mobile || !pilot.Airborne || pilot.Flight.Unpowered || pilot.Flight.Land || aircraft.Accepted.Purpose!=MovePurpose.Unload) return false;
            foreach (var squad in Teams(aircraft.Side))
                if (squad.Riding==aircraft && squad.Dismounting && System.Array.Exists(squad.People,static p=>p.Descent!=null || !p.Aboard) &&
                    !(squad.DropRoof is { } roof && roof.Hostile(squad.Side) && roof.RoofFight(squad.Side)!=RoofState.Won)) return true;
            return false;
        }

        bool Lower(Section squad,Section aircraft)
        {
            var pilot=aircraft.Leader;
            var roof=squad.DropRoof;
            if (pilot.Flight.Unpowered || pilot.Flight.Land || aircraft.Accepted.Purpose!=MovePurpose.Unload ||
                aircraft.AwaitingOrder(Desk(aircraft.Side).Units[aircraft.Id]) && !LettingDown(aircraft)) return false;
            bool open=aircraft.OpenFor(Ticks); // They stay open through the last of the climb.
            if (!DoorStationary(aircraft) || pilot.Position!=pilot.Goal || pilot.Flight.VerticalSpeed!=0 || pilot.Flight.Tilt!=default ||
                roof!=null && pilot.Facing!=aircraft.Heading || !open) return true;
            // While the enemy has the house nobody can book a place in it. They land in pairs as the deck has room for
            // them, and the aircraft holds its hover until the fight for the stairs is settled.
            var fight=roof?.RoofFight(squad.Side) ?? RoofState.None;
            bool held=roof!=null && roof.Hostile(squad.Side) && fight!=RoofState.Won;
            int room=int.MaxValue;
            if (roof!=null && (!roof.RoofOpen(squad.Side) || fight==RoofState.Lost)) return false;
            if (held)
            {
                room=roof.DeckRoom(squad.Side);
                foreach (var rider in pilot.Bench) if (rider?.Descent!=null) --room;
            }
            else if (roof!=null)
            {
                // Whoever has a place in the house goes down. The others stay aboard until there is room.
                bool any=false;
                foreach (var rider in squad.People)
                    any|=rider.Descent!=null || rider.Aboard && rider.Health is not (Condition.Dead or Condition.Unable) &&
                        (rider.Building==roof && rider.Post>=0 || rider.Book(Map,roof));
                if (!any) return false;
            }
            bool waiting=pilot.HasRopers || held && fight==RoofState.Underway,occupied=false;
            for (int line=1;line<=2;line++)
            {
                if (!pilot.RopeReady(line,Ticks)) continue;
                if (room<=0) { occupied=true; break; }
                var exit=RopePoint(aircraft,line,out var outward);
                var boots=exit+outward*Laws.RopeGrip;
                // A blocked line must not send its next rider down the opposite door.
                if (NextOnRope(squad,aircraft,line) is not { } p) continue;
                var ground=Map.PhysicalHeight(boots);
                var floor=roof?.DeckHeight(Map) ?? ground;
                var rope=aircraft.Vehicle.Plates.Rope;
                float drop=pilot.Flight.Level+rope.Sill-floor;
                if (!RopeLongEnough(aircraft,drop) ||
                    roof==null && (!TransportClear(aircraft,boots,approach:boots) ||
                    !Map.Routes.OpenSegment(boots,squad.Landings[p.Slot],Travel.Foot))) continue;
                if (!(roof?.DeckClear(boots) ?? Map.StepClear(p,boots))) { occupied=true; continue; }
                --room;
                p.Aboard=false;
                p.PassageStart=0;
                p.TravelWith(boots,-outward);
                p.Stance=Stance.Stand;
                p.Descent=new RopeSlide(Ticks,line,drop,floor,rope.Beam-rope.Sill) { DeckRise=floor-ground };
                squad.LocalReports[p.Slot]=new PersonReport(p,Ticks);
                waiting=true;
            }
            // The previous pair still occupy the foot of the ropes on their touchdown tick.
            if (waiting || !occupied) squad.DoorBlocked=0;
            else if (squad.DoorBlocked==0) squad.DoorBlocked=Ticks;
            return waiting || occupied && Ticks-squad.DoorBlocked<DoorWait;
        }
    }
}
