using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What a helicopter is told to do at a place. Fetching and setting down need no helipad, only room.
    internal enum FlightAct : byte { Move, Pickup, Land, SetDown, Ropes, Circle, Return, Attack }

    // One order still waiting behind the present one.
    [LanState]
    internal sealed class FlightLeg
    {
        internal FlightAct Act;
        internal Vector2 At, Walk;
        internal Group Squad;
        internal Structure House;
        internal int Enemy;

        internal void State(ref Skirmish.LanHash h)
        {
            h.Add((int)Act); h.Add(At); h.Add(Walk); h.Add(Squad?.Id ?? -1); h.Add(House?.Id ?? -1); h.Add(Enemy);
        }
    }

    // What a click means for a helicopter. The cursor, the marks and the order are all read from this one answer.
    internal sealed class FlightChoice
    {
        internal Group Craft, Squad;
        internal FlightAct Act;
        // Where the rotor stands over the ground.
        internal Vector2 At, Walk;
        internal bool Shifted, Later;
        // They were to go onto the roof, but the ropes don't reach it.
        internal bool ShortRopes;
        internal Structure House;
        // Whom it attacks and from how far off, and the pad it goes home to.
        internal Sighting? Enemy;
        internal Site Pad;
        internal float Reach;
        internal FlightForecast Forecast;
        // Where the way there ends: at the edge of the circle, or as far off as its weapon reaches.
        internal Vector2 Way;
        internal readonly List<(Group Squad,Vector2 From,Vector2 To)> Walks=new();
        internal string Refusal;
        internal string Text => ShortRopes ? "Too tall beside that roof for the ropes. In by the door" : Act switch
        {
            FlightAct.Pickup => "Picking up "+Squad.Call,
            FlightAct.Land => Shifted ? "Landing at the nearest place with room" : "Landing here",
            FlightAct.SetDown => Shifted ? "Setting down at the nearest place with room" : "Setting them down here",
            FlightAct.Ropes => "Down on ropes",
            FlightAct.Circle => "Circling here",
            FlightAct.Attack => "Attacking "+Enemy.Value.Stats.Name,
            FlightAct.Return => Pad!=null ? "Returning to "+Pad.Name : "Returning to base",
            _ => "Flying there"
        };
    }

    // What comes of an order if nothing new turns up on the way: worked out by the rules the crew flies by.
    internal struct FlightForecast
    {
        // Until it is there, and how long it can stay after that before it has to go home for fuel.
        internal float Seconds, Stay;
        // Share of a full tank left when it is there.
        internal float Fuel;
        // What keeps it on the ground until then.
        internal string Waits;
        // Why it won't get there or won't stay, in the crew's words, and where it turns back.
        internal string Turns;
        internal Vector2 TurnsAt;
        // The first weapon somebody reported that could hit it on the way, where, and how many there are at that place.
        internal Sighting? Threat;
        internal Vector2 ThreatAt;
        internal int Threats;
    }

    internal sealed partial class Section
    {
        // Only a helicopter has a list.
        internal readonly List<FlightLeg> Legs=new();
    }

    public sealed partial class Skirmish
    {
        internal bool FlightBusy(Group g) => Registered(g) && (Team(g).Legs.Count>0 || !Idle(g,Team(g)));
        internal bool StaysLow(Group g) => Registered(g) && Team(g).StayLow;

        // Just over the roofs until he is told otherwise, whatever is reported on the way.
        internal string StayLow(Group craft,bool low)
        {
            if (!Orderable(craft) || !craft.Stats.Helicopter) return "Select helicopters";
            Team(craft).StayLow=low;
            return null;
        }

        internal void ForgetLegs(Group craft) => Team(craft).Legs.Clear();

        // What it still has to do after the present order, in this sequence.
        internal IReadOnlyList<FlightLeg> Stops(Group craft) => Team(craft).Legs;

        internal string DropStop(Group craft,int index,Vector2 at)
        {
            if (UnitError(craft,aboard:true) is string error) return error;
            var legs=Team(craft).Legs;
            // It may have flown on since the player clicked.
            if (index>=legs.Count || legs[index].At!=at) index=legs.FindIndex(leg=>leg.At==at);
            if (index<0) return "It has done that already";
            legs.RemoveAt(index);
            return null;
        }

        internal sealed partial class Aviation
        {
            // What was found in the way of a landing, and how near to it no other circle can lie either.
            [LanLocal("One search")] readonly List<(Vector2 at,float reach)> standing=new();
            [LanLocal("One search")] readonly List<(float squared,Vector2 at)> places=new();

            // The nearest open ground to a place, to a metre and as far as this side knows it, from where people can walk to
            // another one. Two of its own never get the same spot.
            internal Vector2? FieldSpot(Group craft,Vector2 near,float far,Vector2? walk=null)
            {
                var team=battle.Team(craft);
                float span=craft.Vehicle.Airframe.Length;
                standing.Clear();
                bool Free(Vector2 at)
                {
                    foreach (var other in battle.vehicles)
                        if (other!=team.Leader && other.Flight!=null && other.Mobile && other.Team.Side==craft.Side)
                        {
                            // An order the crew hasn't heard yet counts as well.
                            var flight=battle.Desk(craft.Side).Units[other.Team.Id];
                            if (DistanceSquared(other.Goal,at)<span*span ||
                                flight.Pending && DistanceSquared(flight.Destination,at)<span*span) return false;
                        }
                    return true;
                }
                bool Open(Vector2 at,int viewer)
                {
                    if (Map.LandingGround(at,span,0,0,viewer,out var stands)==null || viewer==0 && Unseen(craft.Side,at,span)) return true;
                    if (stands is { } thing) standing.Add(thing);
                    return false;
                }
                bool Clear(Vector2 at) => Map.Size.Inside(at,span) && Open(at,craft.Side) && Open(at,0) && OnFoot(walk,at) &&
                    LandingError(team.Company,at,span,team,preview:true)==null && Free(at);
                bool Covered(Vector2 at)
                {
                    for (int i=standing.Count-1;i>=0;i--) if (DistanceSquared(standing[i].at,at)<Laws.Square(standing[i].reach)) return true;
                    return false;
                }
                if (Clear(near)) return near;
                // Ever further out, as most places have room close by.
                for (float reach=Mathf.Min(far,.5f*span),within=0;;within=reach,reach=Mathf.Min(far,reach+.5f*span))
                {
                    Map.FieldPlaces(near,within,reach,span,places);
                    foreach (var (_,at) in places)
                        if (!Covered(at) && Clear(at)) return at;
                    if (reach>=far) return null;
                }
            }

            // Somebody who stands where nobody can walk, on wire or a wall, finds his own way out of there.
            bool OnFoot(Vector2? from,Vector2 at) => from is not Vector2 man || !Map.Routes.Free(man,Travel.Foot) || Map.Routes.Reachable(man,at,Travel.Foot);

            internal float WholeField => Map.Size.Width+Map.Size.Height;

            // Something there that nobody on this side has seen. The crew finds out when it arrives.
            bool Unseen(int side,Vector2 at,float radius)
            {
                foreach (var force in battle.sides)
                    foreach (var site in force.Sites)
                        if (!site.SeenBy(side) && DistanceSquared(at,site.Position)<
                            (radius+site.Plan.Width+site.Plan.Depth)*(radius+site.Plan.Width+site.Plan.Depth)) return true;
                foreach (var hole in Map.Craters.Holes)
                    if (DistanceSquared(at,hole.At)<=(radius+hole.Radius)*(radius+hole.Radius)) return true;
                return false;
            }

            // Down to the ground where it was told to land, it finds the place taken. It moves over to the next one that is
            // free. Whoever of its own people is only passing through is out of the way sooner than that.
            internal void MoveOver(Person pilot)
            {
                var team=pilot.Team;
                float span=team.Vehicle.Airframe.Length;
                foreach (var p in battle.PeopleNear(pilot.Goal,span))
                    if (p.Walking && !battle.Hostile(p.Team.Side,team.Side)) return;
                var goal=pilot.Goal;
                var desk=battle.Desk(team.Side);
                var walk=desk.Units.Find(g=>g.Boarding==desk.Units[team.Id])?.Position ?? goal;
                if (Around(pilot,goal,WholeField,at=>at!=goal && OnFoot(walk,at) && Open(pilot,at) &&
                    LandingError(team.Company,at,span,team)==null) is not Vector2 spot) return;
                Send(pilot,spot,true);
                pilot.Duty=Duty.Moving;
                desk.Units[team.Id].Destination=spot;
                if (team.Drop!=null) team.Drop.Point=spot;
                Say(pilot,"No room there, landing beside it",OrderReply.Update);
            }

            internal void BackAgain(Person pilot) => Say(pilot,"Going in again",OrderReply.Update);

            // Told to circle, it does until it gets another order. A pause for fuel or rounds doesn't end it.
            internal static bool Circles(Section team) => team.Accepted.Kind==Intent.Move && team.Accepted.Purpose==MovePurpose.Circle;

            // As wide as its gun still reaches the middle from all round, so that it can fight from wherever it is.
            // Without a gun, or with missiles only, it is as wide as it turns at full speed.
            internal static float CircleRadius(VehicleSpec vehicle) =>
                vehicle.Gun?.Range>0 ? vehicle.Gun.Range-vehicle.Airframe.Length : vehicle.Speed/Laws.CombatTurn;

            // All of the circle lies on the field.
            internal Vector2 CircleCentre(VehicleSpec vehicle,Vector2 at) => Map.Size.Clamp(at,CircleRadius(vehicle)+vehicle.Airframe.Length);

            // Where he steers on the circle, and how fast. From outside he comes in along the line that touches it.
            Vector2 OnCircle(Person pilot,out float speed)
            {
                var team=pilot.Team;
                var flight=pilot.Flight;
                var centre=pilot.Goal;
                float radius=CircleRadius(team.Vehicle);
                float away=Vector2.Distance(pilot.Position,centre);
                if (flight.CircleOrder!=team.LastOrder) (flight.CircleOrder,flight.Circled)=(team.LastOrder,0);
                var ahead=AheadOnCircle(FlightMotion.Of(pilot),team.Vehicle,centre,out speed);
                if (away<1.2f*radius) flight.Circled+=pilot.Velocity.magnitude*Step/radius*Mathf.Rad2Deg;
                var way=pilot.Velocity==default ? pilot.Facing : pilot.Velocity;
                // Another one of ours on the same circle not far ahead: he hangs back until there is room.
                foreach (var other in battle.vehicles)
                    if (other!=pilot && other.Airborne && other.Team.Side==team.Side && Circles(other.Team) && DistanceSquared(other.Goal,centre)<radius*radius &&
                        DistanceSquared(other.Position,pilot.Position)<Laws.Square(4*team.Vehicle.Airframe.Length) &&
                        Vector2.Dot(other.Position-pilot.Position,way)>0) { speed*=.8f; break; }
                return ahead;
            }

            static float RoundSpeed(VehicleSpec vehicle) => Mathf.Min(vehicle.Speed,Mathf.Sqrt(Laws.NormalAcceleration*CircleRadius(vehicle)));

            static Vector2 AheadOnCircle(in FlightMotion m,VehicleSpec vehicle,Vector2 centre,out float speed)
            {
                float radius=CircleRadius(vehicle);
                var out_=m.At-centre;
                if (out_==default) out_=m.Facing;
                float away=out_.magnitude;
                // Round the way he is going already.
                var way=m.Velocity==default ? m.Facing : m.Velocity;
                float side=out_.x*way.y-out_.y*way.x<0 ? -1 : 1;
                // The bank of an ordinary turn holds this speed on it.
                float round=RoundSpeed(vehicle);
                speed=Mathf.Min(vehicle.Speed,Mathf.Sqrt(round*round+2*Laws.NormalAcceleration*Mathf.Max(0,away-radius)));
                float ahead=Mathf.Max(2*round/radius,away>radius ? BattleMath.Acos(radius/away) : 0)*Mathf.Rad2Deg;
                return centre+Person.Rotate(out_/away,side*ahead)*radius;
            }

            [LanLocal("One forecast")] readonly List<(Vector3 at,int tick)> forecast=new();
            [LanLocal("One forecast")] readonly List<Sighting> forecastThreats=new();

            // One flight made in the head: where the aircraft is, how it moves, and the time and fuel it has used.
            [LanState]
            struct Rehearsal
            {
                const string forecast="One forecast";
                [LanLocal(forecast)] internal Person Pilot;
                [LanLocal(forecast)] internal FlightMotion Motion;
                [LanLocal(forecast)] internal int Tick, LowUntil;
                [LanLocal(forecast)] internal float Fuel, Highest;
                [LanLocal(forecast)] internal Vector2 Heading;
                [LanLocal(forecast)] internal bool Grounded;
            }

            Rehearsal Rehearse(Person pilot)
            {
                forecast.Clear();
                forecast.Add((pilot.Position.World(pilot.Flight.Level),0));
                var motion=FlightMotion.Of(pilot);
                // On the ground it stands exactly on it, as in the pilot's own step.
                if (!pilot.Airborne) motion.Level=FlightGround(pilot.Team,pilot.Position);
                return new() { Pilot=pilot, Motion=motion, LowUntil=pilot.Flight.LowUntil-Ticks, Fuel=pilot.Flight.Fuel, Heading=pilot.Team.Heading };
            }

            // Longer than any flight across the field takes.
            const int LongFlight=10*60*Production.TicksPerSecond;

            // How a leg of it ends: on the ground, in a hover, as he passes this near to the place, or where his circle round it begins.
            enum LegEnd : byte { Landed, Hovers, Near, Circle }

            // The pilot's own steps, one after the other, until the leg has ended or its time is up.
            void Fly(ref Rehearsal r,Vector2 goal,LegEnd end,float near=0,float? floor=null,Vector2? next=null,int limit=LongFlight)
            {
                var pilot=r.Pilot;
                var team=pilot.Team;
                var craft=team.Vehicle.Airframe;
                ref var m=ref r.Motion;
                bool land=end==LegEnd.Landed;
                float empty=FlightMass(pilot)-pilot.Flight.Fuel;
                for (int i=0;i<limit;i++)
                {
                    float ground=FlightGround(team,m.At), speed=m.Velocity.magnitude;
                    bool down=m.Level<=ground;
                    if (down)
                    {
                        if (land && m.At==goal) return;
                        // Nobody takes off in weather like that. The crew looks again twice a second and then hears where to.
                        if (Map.WeatherAt(Ticks+r.Tick).Grounded) { r.Tick+=Production.TicksPerSecond/2; i+=Production.TicksPerSecond/2-1; r.Grounded=true; continue; }
                    }
                    if (next is Vector2 after && Onward(m,team.Vehicle,goal,after)) return;
                    if (next==null && end is LegEnd.Near or LegEnd.Circle ? Vector2.Distance(m.At,goal)<=near : end==LegEnd.Hovers &&
                        // The ropes go out once it stands still at their height.
                        (floor==null ? Vector2.Distance(m.At,goal)<1 && speed<1 : Vector2.Distance(m.At,goal)<.1f && speed<.1f && Mathf.Abs(m.VerticalSpeed)<.5f)) return;
                    if (!pilot.Team.StayLow && r.Tick>=r.LowUntil && r.Tick%Production.TicksPerSecond==0 && Hides(pilot,m.At,goal)) r.LowUntil=r.Tick+HideSeconds*Production.TicksPerSecond;
                    if (i%(Production.TicksPerSecond/2)==0) r.Highest=Highest(craft,m.At,goal);
                    var power=Laws.Flight(craft,empty+r.Fuel,speed,craft.Engines);
                    var aim=new FlightAim { At=goal, Land=land, Low=pilot.Team.StayLow || r.Tick<r.LowUntil, Passing=end==LegEnd.Near, Heading=r.Heading, Floor=floor, Highest=r.Highest };
                    if (end==LegEnd.Circle)
                    {
                        (aim.At,aim.Middle,aim.Circling)=(AheadOnCircle(m,team.Vehicle,goal,out aim.Ring),goal,true);
                        if (speed>Laws.LowSpeed) aim.Round=BattleMath.SignedAngle(m.Velocity,aim.At-m.At);
                    }
                    Advance(ref m,aim,team.Vehicle,empty+r.Fuel,power.Climb,power.Acceleration,ground);
                    m.Level=Mathf.Max(m.Level,FlightGround(team,m.At));
                    r.Fuel=Mathf.Max(0,r.Fuel-power.FuelKgPerSecond*Step);
                    ++r.Tick;
                    if (r.Tick%(Production.TicksPerSecond/2)==0) forecast.Add((m.At.World(m.Level),r.Tick));
                }
            }

            // Until the word to go somewhere else has reached him he goes on with what he does.
            void Hear(ref Rehearsal r,Vector2 goal,LegEnd end,int ticks)
            {
                if (r.Motion.Level<=FlightGround(r.Pilot.Team,r.Motion.At)) { r.Tick+=ticks; return; }
                Fly(ref r,goal,end,limit:ticks);
            }

            void Send(ref Rehearsal r,Vector2 goal)
            {
                r.Motion.Departure=Laws.Departure(Vector2.Distance(r.Motion.At,goal),r.Motion.Velocity.magnitude);
                if (r.Motion.At!=goal) r.Heading=Broadside(r.Pilot.Team,goal,(goal-r.Motion.At).normalized);
            }

            // With a stop after this one he doesn't come to a halt here. He turns off so that an ordinary bank brings him round onto
            // the way to the next, but no sooner than he would begin to brake.
            static bool Onward(in FlightMotion m,VehicleSpec vehicle,Vector2 goal,Vector2 next)
            {
                var (rate,limit)=Laws.FlightLimits(vehicle.Airframe,m.Departure,false);
                float speed=m.Velocity.magnitude;
                float straight=Vector2.Dot((goal-m.At).normalized,(next-goal).normalized);
                float turns=straight>-1 ? speed*speed/limit*Mathf.Sqrt((1-straight)/(1+straight)) : float.PositiveInfinity;
                return Vector2.Distance(m.At,goal)<=Mathf.Max(vehicle.Airframe.Radius,
                    Mathf.Min(turns,Laws.BrakeDistance(speed,Vector2.Dot(m.Pull,m.Velocity.normalized),Laws.FlightRamp(rate),limit)));
            }

            // On his way to a place where there is nothing to do but fly on to the next.
            bool FliesOn(Person pilot)
            {
                var team=pilot.Team;
                return team.Legs.Count>0 && pilot.Airborne && team.Accepted.Kind==Intent.Move && team.Accepted.Purpose==MovePurpose.Direct && !pilot.Flight.Land &&
                    team.Drop==null && team.Departure==null && team.PausedFor==OrderPause.None && Landing.PadAt(team.Company,pilot.Goal)==null;
            }

            internal bool TurnsOff(Person pilot) => FliesOn(pilot) && !pilot.Flight.Running &&
                Onward(FlightMotion.Of(pilot),pilot.Team.Vehicle,pilot.Goal,pilot.Team.Legs[0].At);

            int HearTicks(Section team) => battle.RadioFor(team.Side).OrderTicks(team,battle.Supported(team));

            static LegEnd EndOf(FlightAct act) => act switch
            {
                FlightAct.Move or FlightAct.Ropes => LegEnd.Hovers,
                FlightAct.Circle => LegEnd.Circle,
                FlightAct.Attack => LegEnd.Near,
                _ => LegEnd.Landed
            };

            static FlightAct ActOf(in OrderDetails order,bool lands) =>
                order.Kind!=Intent.Move ? FlightAct.Move : order.Purpose==MovePurpose.Circle ? FlightAct.Circle : lands ? FlightAct.Land : FlightAct.Move;

            // The order flown through before it is given, with the same steps the pilot will fly. A later stop is reached by way of
            // those before it.
            internal FlightForecast Foresee(FlightChoice choice)
            {
                var g=choice.Craft;
                var team=battle.Team(g);
                var pilot=team.Leader;
                var craft=g.Vehicle.Airframe;
                var survey=battle.Surveyed(g.Side);
                var r=Rehearse(pilot);
                int hears=HearTicks(team);
                bool refuels=false;
                // What he does until he hears of it. In an attack he flies on.
                var goal=pilot.Goal;
                var end=EndOf(ActOf(team.Accepted,pilot.Flight.Land));
                if (pilot.Flight.Running) (goal,end)=(pilot.Position+pilot.Velocity.normalized*team.Vehicle.Speed*10,LegEnd.Near);
                // On the ground with somebody on the way to him already.
                if (Down(team) && !team.AwaitingOrder(g) && battle.SeatsReserved(g)>0 && (choice.Later || choice.Act!=FlightAct.Pickup)) TakeUp(pilot.Position,null);
                if (choice.Later)
                {
                    var legs=team.Legs;
                    Vector2 After(int i) => i<legs.Count ? legs[i].At : choice.At;
                    // The order he has, or the one that is on its way to him.
                    if (team.AwaitingOrder(g))
                    {
                        Hear(ref r,goal,end,Mathf.Max(0,g.OrderDue-Ticks)+1);
                        Send(ref r,g.Destination);
                        Stop(g.Destination,g.Purpose==MovePurpose.Board ? FlightAct.Pickup : ActOf(g.Details,g.Details.Lands),null,After(0));
                    }
                    else if (goal!=pilot.Position) Stop(goal,team.Accepted.Purpose==MovePurpose.Board ? FlightAct.Pickup : ActOf(team.Accepted,pilot.Flight.Land),null,After(0));
                    for (int i=0;i<legs.Count;i++)
                    {
                        Send(ref r,legs[i].At);
                        Stop(legs[i].At,legs[i].Act,legs[i].Squad,After(i+1));
                    }
                }
                void Stop(Vector2 at,FlightAct act,Group squad,Vector2 next)
                {
                    bool pad=Landing.PadAt(team.Company,at)!=null;
                    refuels|=pad;
                    (goal,end)=(at,EndOf(act));
                    if (act==FlightAct.Move && !pad) { end=LegEnd.Near; Fly(ref r,at,end,next:next); return; }
                    Fly(ref r,at,end,1.1f*CircleRadius(team.Vehicle));
                    // Once round.
                    if (act==FlightAct.Circle) r.Tick+=Mathf.CeilToInt(2*Mathf.PI*CircleRadius(team.Vehicle)/RoundSpeed(team.Vehicle)/Step);
                    if (act==FlightAct.Pickup) TakeUp(at,squad);
                }
                void TakeUp(Vector2 at,Group squad)
                {
                    // They come to the edge of the rotor meanwhile, then get in. Their word that all are aboard is the last thing he waits for.
                    int riders=0, down=r.Tick;
                    foreach (var unit in battle.Desk(g.Side).Units)
                    {
                        if (unit!=squad && unit.Boarding!=g) continue;
                        int left=System.Array.FindAll(battle.Team(unit).People,static p=>p.Mobile && !p.Aboard).Length;
                        if (left==0) continue;
                        riders+=left;
                        float walk=battle.WalkSeconds(unit,WalkFrom(battle.Team(unit)),at)/Step, step=(DoorRing(g.Vehicle)+4)/unit.Stats.Speed/Step;
                        r.Tick=Mathf.Max(r.Tick,Mathf.CeilToInt(Mathf.Max(walk,down+Mathf.Min(walk,step))));
                    }
                    r.Tick+=(riders>0 ? g.BoardTicks(riders) : 0)+hears;
                }
                // What is on his list he does without another word. The order is on its way to him while they get in.
                if (!choice.Later && (r.Motion.At!=choice.At || pilot.Goal!=pilot.Position)) Hear(ref r,goal,end,Mathf.Max(0,hears-r.Tick));
                Send(ref r,choice.At);
                // To the edge of the circle, or as far as the weapon meant for him needs.
                float off=choice.Act==FlightAct.Circle ? CircleRadius(g.Vehicle) : choice.Act==FlightAct.Attack ? choice.Reach : 0;
                choice.Way=Vector2.MoveTowards(r.Motion.At,choice.At,Mathf.Max(0,Vector2.Distance(r.Motion.At,choice.At)-off));
                bool lands=EndOf(choice.Act)==LegEnd.Landed || Landing.PadAt(team.Company,choice.At)!=null;
                Fly(ref r,choice.At,lands ? LegEnd.Landed : EndOf(choice.Act),choice.Act==FlightAct.Circle ? 1.1f*off : off,choice.Act==FlightAct.Ropes ? choice.House?.DeckHeight(Map) ?? Map.PhysicalHeight(choice.At) : null);

                var answer=new FlightForecast { Seconds=r.Tick*Step, Waits=r.Grounded ? Weather.FlightHold : null };
                float burn=Laws.Flight(craft,craft.MissionKg,g.Vehicle.Speed).FuelKgPerSecond, fuel=pilot.Flight.Fuel;
                foreach (var (at3,tick) in forecast)
                {
                    var at=at3.Ground();
                    if (answer.Threat==null)
                    {
                        float eye=team.Stats.Eye+at3.y-Map.SightBase(at,null,survey);
                        if ((answer.Threats=battle.ReportedFire(g,at,eye,true,survey,forecastThreats))>0) (answer.Threat,answer.ThreatAt)=(forecastThreats[0],at);
                    }
                    // Told to land it goes on. Anywhere else the crew turns back by its own rule.
                    if (answer.Turns!=null || refuels || lands || r.Grounded) continue;
                    if (Recall(pilot,at,fuel-burn*tick*Step,tick) is string why) (answer.Turns,answer.TurnsAt)=(why,at);
                }
                if (refuels) { answer.Fuel=1; return answer; }
                if (r.Fuel<=0 && answer.Turns==null) (answer.Turns,answer.TurnsAt)=("Not enough fuel to get there",choice.At);
                answer.Fuel=r.Fuel/craft.FuelKg;
                float home=Landing.NearestPad(team.Company,choice.At) is Site pad ? Vector2.Distance(pad.Position,choice.At)/g.Vehicle.Speed : 0;
                answer.Stay=Mathf.Max(0,(r.Fuel-Laws.ReturnFuel(craft,home))/burn);
                return answer;
            }

            // The first place it can stop at.
            internal Vector2 HaltPoint(Person pilot) => pilot.Airborne ?
                Map.Size.Clamp(pilot.Position+pilot.Velocity.normalized*BrakeDistance(pilot),pilot.Team.Vehicle.Airframe.Length*.5f) : pilot.Position;

            // Up, over and down again.
            internal float HopSeconds(Section team,Vector2 to)
            {
                var r=Rehearse(team.Leader);
                Send(ref r,to);
                Fly(ref r,to,LegEnd.Landed);
                return r.Tick*Step;
            }
        }

        // On the ground where its last order sent it, with nothing in between.
        static bool Down(Section aircraft)
        {
            var pilot=aircraft.Leader;
            return !pilot.Airborne && DoorStationary(aircraft) && pilot.Goal==pilot.Position && aircraft.PausedFor==OrderPause.None;
        }

        // Nothing left to do of what it was told.
        bool Idle(Group craft,Section aircraft)
        {
            var pilot=aircraft.Leader;
            return !aircraft.AwaitingOrder(craft) && aircraft.Departure==null && aircraft.Drop==null && !Unloading(craft,aircraft) &&
                SeatsReserved(craft)==0 && aircraft.PausedFor==OrderPause.None && !pilot.TravelPending && !pilot.HasRopers &&
                pilot.Goal==pilot.Position && pilot.Velocity==default && pilot.Duty!=Duty.Holding && !(aircraft.ForcedTarget.HasValue && aircraft.Stats.Gunship);
        }

        // Empty in the open it is only a target. With nothing else to do it goes back, and says so.
        void FlyHome(Group craft,Section aircraft)
        {
            if (aircraft.Legs.Count>0 || HasRiders(aircraft) || SeatsReserved(craft)>0 || aircraft.AwaitingOrder(craft) ||
                aircraft.Departure!=null || aircraft.PausedFor!=OrderPause.None || Evacuating(craft)) return;
            var home=Helicopters.RecoveryPoint(aircraft.Leader,reserve:false);
            if (DistanceSquared(home,aircraft.Position)<=LocalReach*LocalReach) return;
            Transmit(aircraft,Intent.Move,home,"Return to base",purpose:MovePurpose.Land,told:true);
            aircraft.Respond("Everybody out. Heading home",OrderReply.Acknowledged);
        }

        // Somebody needs this helipad. Whoever stands there with nothing to do lifts off and comes down beside it, once it is
        // full and mended. True while the pad is about to be free. Told to hold it stays.
        internal bool MakesRoom(Force f,Site pad)
        {
            foreach (var pilot in vehicles)
            {
                var aircraft=pilot.Team;
                if (pilot.Flight==null || !pilot.Mobile || aircraft.Company!=f ||
                    DistanceSquared(pilot.Position,pad.Position)>Landing.PadRadius*Landing.PadRadius) continue;
                if (pilot.Airborne) return !pilot.Flight.Unpowered;
                var craft=Desk(f.Side).Units[aircraft.Id];
                // Its word to lift off is given.
                if (aircraft.Accepted.Kind==Intent.Move && pilot.TravelPending) return true;
                if (!Idle(craft,aircraft) || aircraft.Accepted.Kind==Intent.Hold) return false;
                if (Helicopters.Served(pilot,pad) || Map.WeatherAt(Ticks).Grounded) return true;
                if (Helicopters.FieldSpot(craft,pad.Position,Helicopters.WholeField) is not Vector2 spot) return false;
                Transmit(aircraft,Intent.Move,spot,"Make room on the helipad",purpose:MovePurpose.Land,told:true);
                aircraft.Respond("Making room on the helipad",OrderReply.Acknowledged);
                return true;
            }
            return false;
        }

        // Room for a squad outside the disc its pilot wants clear.
        static float DoorRing(VehicleSpec craft) => Mathf.Max(RopeRing(craft),craft.Airframe.Length*.5f+2);

        // It is coming down for them. They get up in time to stand at the edge of the rotor on the side of the door when it
        // touches down. Under fire they keep their cover until the wheels are nearly on the ground.
        void StepUp(Section squad,Section aircraft)
        {
            var pilot=aircraft.Leader;
            var craft=aircraft.Vehicle;
            if (!pilot.Airborne || aircraft.Accepted.Purpose!=MovePurpose.Board || pilot.Goal!=aircraft.Destination) return;
            float edge=DoorRing(craft), stand=edge+4, far=stand+4;
            var place=pilot.Goal;
            if (squad.Accepted.Kind==Intent.Move && DistanceSquared(squad.Destination,place)<=far*far) return;
            // A man being treated is seen to first.
            if (System.Array.Exists(squad.People,static p=>p.Health!=Condition.Dead && (!p.Mobile || p.InCare))) return;
            bool fire=System.Array.Exists(squad.People,p=>p.Mobile && p.UnderFire(Ticks));
            var record=Desk(squad.Side).Units[squad.Id];
            if (fire ? pilot.Position!=place || pilot.Flight.Height>Laws.HoverHeight :
                Helicopters.SettingDown(pilot)>2*WalkSeconds(record,squad.Position,place) || (Ticks+squad.Id)%10!=0) return;
            var nose=aircraft.Heading!=default ? aircraft.Heading : pilot.Facing;
            var door=Vector2.Perpendicular(nose);
            var from=(squad.Position-place).normalized;
            if (Vector2.Dot(from,door)<0) door=-door;
            // Towards the door, but never so far round that the way there leads under the rotor.
            float turn=Mathf.Clamp(BattleMath.SignedAngle(from,door),-45,45);
            if (!Map.Routes.NearestReachable(squad.Position,place+Person.Rotate(from,turn)*stand,Travel.Foot,out var at,
                Mathf.CeilToInt(far-edge),p=>DistanceSquared(p,place)>=edge*edge && DistanceSquared(p,place)<=far*far)) return;
            int called=squad.PickupMove;
            var craftRecord=Desk(aircraft.Side).Units[aircraft.Id];
            int before=squad.LastOrder;
            Transmit(squad,Intent.Move,at,"Stand by for "+craftRecord.Call,run:fire,purpose:MovePurpose.Board,told:true);
            KeepPlace(squad,craftRecord,before);
            record.Boarding=craftRecord;
            squad.PickupMove=called;
        }

        [LanLocal("Set only while a crew begins on its next stop")] Section briefed;

        void StepFlightOrders()
        {
            foreach (var pilot in vehicles)
            {
                if (pilot.Flight==null || !pilot.Mobile || pilot.Flight.Unpowered) continue;
                var aircraft=pilot.Team;
                if (aircraft.Accepted.Kind==Intent.Move && aircraft.Accepted.Lands && pilot.Airborne)
                {
                    if (pilot.Flight.BreakUntil==Ticks) Helicopters.BackAgain(pilot);
                    if (pilot.Duty==Duty.Holding && pilot.Position==pilot.Goal && (Ticks+pilot.ScanTurn)%Production.TicksPerSecond==0)
                        Helicopters.MoveOver(pilot);
                }
                if (aircraft.Legs.Count==0) continue;
                var craft=Desk(aircraft.Side).Units[aircraft.Id];
                // A circle with something behind it is flown once round.
                if (!Idle(craft,aircraft) && !(!aircraft.AwaitingOrder(craft) && Helicopters.TurnsOff(pilot)) && !(Aviation.Circles(aircraft) && !aircraft.AwaitingOrder(craft) && aircraft.PausedFor==OrderPause.None &&
                    pilot.Flight.CircleOrder==aircraft.LastOrder && pilot.Flight.Circled>=360)) continue;
                var leg=aircraft.Legs[0];
                aircraft.Legs.RemoveAt(0);
                // They know what comes next and need no word for it.
                briefed=aircraft;
                string error=Begin(craft,leg,next:true);
                briefed=null;
                if (error!=null) aircraft.Respond(error,OrderReply.Unreachable);
            }
        }

        internal string FlyOrder(Group craft,FlightAct act,Vector2 at,Vector2 walk,Structure house,Group squad,bool later,int enemy=0)
        {
            if (craft?.Stats.Helicopter!=true) return "Select a helicopter";
            if (UnitError(craft,aboard:true) is string error) return error;
            var leg=new FlightLeg { Act=act,At=at,Walk=walk,House=house,Squad=squad,Enemy=enemy };
            var aircraft=Team(craft);
            if (later && (aircraft.Legs.Count>0 || !Idle(craft,aircraft)))
            {
                aircraft.Legs.Add(leg);
                return null;
            }
            // A squad that calls joins what the crew has to do. Any other order takes its place.
            if (act==FlightAct.Pickup) return Begin(craft,leg);
            // Refused, it takes nothing: refused orders are not saved or sent, so a battle continued from the file still has the stops.
            var waiting=aircraft.Legs.ToArray();
            aircraft.Legs.Clear();
            string refusal=Begin(craft,leg);
            if (refusal!=null) aircraft.Legs.AddRange(waiting);
            return refusal;
        }

        string Begin(Group craft,FlightLeg leg,bool next=false)
        {
            switch (leg.Act)
            {
                case FlightAct.Pickup:
                    if (!Orderable(leg.Squad)) return "The squad can't come";
                    // Its turn has come. What still waits behind it stays behind it.
                    return BoardError(leg.Squad,craft) ?? BoardAircraft(leg.Squad,craft,next:next || Idle(craft,Team(craft)));
                case FlightAct.Land: return Land(craft,leg.At,"Land");
                case FlightAct.Move: return DirectedMove(craft,leg.At);
                case FlightAct.Return: return Land(craft,leg.At,"Return to "+(Helicopters.ReturnPad(craft,leg.At)?.Name ?? "base"));
                case FlightAct.Circle:
                    var centre=Helicopters.CircleCentre(craft.Vehicle,leg.At);
                    Transmit(Team(craft),Intent.Move,centre,"Circle over "+Location(centre,craft.Side),purpose:MovePurpose.Circle);
                    return null;
                case FlightAct.Attack:
                    // From then on it keeps at him by itself until he is down, comes back from reloading, and goes in again.
                    // What it says with an order it has taken, that it has no weapon for him, is no refusal.
                    return DirectFire(new List<Group> { craft },leg.Enemy,false,out _,out _,advance:true);
                default:
                    var riders=new List<Group>();
                    if (DropCarrier(new List<Group> { craft },riders)==null) return "Nobody is aboard";
                    // Somebody just out of the door is not on the list of the next stop.
                    riders.RemoveAll(g=>!Orderable(g,aboard:true) || Team(g).Dismounting);
                    return DropOff(craft,riders,leg.At,leg.Walk,leg.House,false,land:leg.Act==FlightAct.SetDown);
            }
        }

        // It comes down on this place, or the nearest one with room, and waits there with its rotor turning.
        string Land(Group craft,Vector2 at,string text)
        {
            if (UnitError(craft,aboard:true) is string error) return error;
            at=Helicopters.FlightGoal(craft,at,out var pad);
            var aircraft=Team(craft);
            if (Down(aircraft) && DistanceSquared(at,aircraft.Position)<1) at=aircraft.Position;
            else if (pad==null)
            {
                if (Helicopters.FieldSpot(craft,at,Helicopters.WholeField) is not Vector2 spot) return NoField;
                at=spot;
            }
            Transmit(aircraft,Intent.Move,at,text,purpose:MovePurpose.Land);
            return null;
        }

        // Down right here, or as near as there is room.
        internal Vector2 HaltPoint(Group craft) => Helicopters.HaltPoint(Team(craft).Leader);

        const string NoField="There is no open ground to land on";

        static Vector2 WalkFrom(Section squad) => squad.Leader.Building?.Door ?? squad.Position;

        float WalkSeconds(Group squad,Vector2 from,Vector2 to) => Vector2.Distance(from,to)/squad.Stats.Speed;

        // The same by the road it would take: across a river a straight line makes walking look quick.
        float RoadSeconds(Group squad,Vector2 from,Vector2 to)
        {
            int roads=int.MaxValue;
            Map.Routes.TryWalk(from,to,ref roads,out float metres);
            return metres/squad.Stats.Speed;
        }

        // Where this squad gets aboard, and whether the aircraft has to come: it does when that is sooner, or when it is in the air.
        internal (Vector2 at,bool comes)? PickupPlace(Group squad,Group craft)
        {
            var aircraft=Team(craft);
            var from=WalkFrom(Team(squad));
            var pilot=aircraft.Leader;
            bool stands=Down(aircraft) && !aircraft.AwaitingOrder(craft) &&
                TransportDoor(aircraft,from,out _);
            float walk=stands ? RoadSeconds(squad,from,pilot.Position) : float.PositiveInfinity;
            // Others are on their way to it already.
            if (SeatsReserved(craft)>0 && craft.Purpose==MovePurpose.Board && !Down(aircraft) &&
                Map.Routes.Reachable(from,craft.Destination,Travel.Foot) &&
                RoadSeconds(squad,from,craft.Destination)<=2*Helicopters.HopSeconds(aircraft,from)) return (craft.Destination,true);
            if (stands && (SeatsReserved(craft)>0 || walk<=Helicopters.HopSeconds(aircraft,from))) return (pilot.Position,false);
            if (Helicopters.FieldSpot(craft,from,Helicopters.WholeField,from) is not Vector2 spot)
                return stands ? (pilot.Position,false) : null;
            return stands && walk<=Helicopters.HopSeconds(aircraft,spot)+RoadSeconds(squad,from,spot) ? (pilot.Position,false) : (spot,true);
        }

        // The aircraft comes to the squad, or the squad walks over if that is sooner.
        string BoardAircraft(Group squad,Group craft,bool next=false)
        {
            var aircraft=Team(craft);
            var team=Team(squad);
            if (aircraft.Departure!=null || aircraft.Drop!=null || Unloading(craft,aircraft) ||
                !next && aircraft.Legs.Exists(static leg=>leg.Act==FlightAct.Pickup))
                return Queue();
            if (PickupPlace(squad,craft) is not { } place) return NoField;
            if (!place.comes)
            {
                if (!BoardAtDoor(team,craft)) return BlockedDoor;
                squad.Boarding=craft;
                team.PickupMove=team.DoorBlocked=0;
                transporting=true;
                return null;
            }
            // Somebody else is getting aboard elsewhere. This squad is next.
            if (SeatsReserved(craft)>0 && place.at!=craft.Destination) return Queue();
            if (SeatsReserved(craft)==0) Transmit(aircraft,Intent.Move,place.at,"Pick up "+squad.Call,purpose:MovePurpose.Board,pickup:true);
            // They wait at the edge of the landing place, in what cover there is, and go in one walk once it stands.
            float span=craft.Vehicle.Airframe.Length;
            var from=WalkFrom(team);
            var out_=from-place.at;
            var edge=place.at+(out_==default ? Vector2.right : out_.normalized)*(span+OpenInterval);
            if (out_.magnitude>2*span && Map.Routes.NearestReachable(from,edge,Travel.Foot,out var wait,Mathf.CeilToInt(span),
                at=>DistanceSquared(at,place.at)>span*span))
                Transmit(team,Intent.Move,wait,"Meet "+craft.Call,purpose:MovePurpose.Board);
            else Transmit(team,Intent.Hold,team.Position,"Wait for "+craft.Call,purpose:MovePurpose.Board,finishCare:team.Garrison==null);
            squad.Boarding=craft;
            team.PickupMove=craft.Issued;
            team.DoorBlocked=0;
            transporting=true;
            return null;

            string Queue()
            {
                int after=0;
                while (after<aircraft.Legs.Count && aircraft.Legs[after].Act==FlightAct.Pickup) after++;
                if (!aircraft.Legs.Exists(leg=>leg.Squad==squad))
                    aircraft.Legs.Insert(after,new FlightLeg { Act=FlightAct.Pickup,Squad=squad,At=squad.Position });
                return null;
            }
        }

        // Another squad that was called to the same helicopter.
        internal void WalkToo(FlightChoice choice,Group squad) => choice.Walks.Add((squad,WalkFrom(Team(squad)),choice.At));

        // Whether soldiers will be aboard once it has done what it was told before this order.
        internal bool WillCarry(Group craft,bool later)
        {
            var aircraft=Team(craft);
            bool aboard=SeatsUsed(craft)+SeatsReserved(craft)>0;
            if (!later) return aboard && !Unloading(craft,aircraft);
            if (aircraft.Drop!=null || Unloading(craft,aircraft)) aboard=false;
            foreach (var leg in aircraft.Legs)
                if (leg.Act==FlightAct.Pickup) aboard=true;
                else if (leg.Act is FlightAct.SetDown or FlightAct.Ropes) aboard=false;
            return aboard;
        }

        // The one answer to a click: at an own squad, a house or a place. Drawn out to a second place, that is where they go from there.
        internal FlightChoice ChooseFlight(Group craft,Vector2 at,Group squad=null,Structure house=null,Vector2? walk=null,FlightAct? act=null,bool later=false,Sighting? enemy=null)
        {
            var choice=Choose(craft,at,squad,house,walk,act,later,enemy);
            if (choice.Refusal==null) choice.Forecast=Helicopters.Foresee(choice);
            return choice;
        }

        // Named acts are what the player asked for by its button. Without one the place decides.
        FlightChoice Choose(Group craft,Vector2 at,Group squad,Structure house,Vector2? walk,FlightAct? act,bool later,Sighting? enemy)
        {
            bool land=act==FlightAct.Land;
            var choice=new FlightChoice { Craft=craft,Later=later,At=at,Walk=at };
            choice.Refusal=UnitError(craft,aboard:true);
            if (choice.Refusal!=null) return choice;
            float span=craft.Vehicle.Airframe.Length;
            if (act==FlightAct.Circle)
            {
                choice.Act=FlightAct.Circle;
                choice.At=choice.Walk=Helicopters.CircleCentre(craft.Vehicle,at);
                choice.Shifted=choice.At!=at;
                return choice;
            }
            // An own pad or headquarters under the click means home as well.
            if (act==FlightAct.Return || act==null && squad==null && walk==null && !enemy.HasValue &&
                (Helicopters.ReturnPad(craft,at)!=null || at==Of(craft.Side).Sites[0].Position))
            {
                choice.Act=FlightAct.Return;
                // The one that was clicked, or else where the crew would go by itself.
                choice.At=choice.Walk=Helicopters.ReturnPad(craft,at)?.Position ?? Helicopters.RecoveryPoint(Team(craft).Leader,reserve:false);
                choice.Pad=Helicopters.ReturnPad(craft,choice.At);
                return choice;
            }
            if (act==FlightAct.Attack || act==null && enemy.HasValue && craft.Stats.Gunship)
            {
                choice.Act=FlightAct.Attack;
                choice.Enemy=enemy;
                if (enemy is not Sighting mark) choice.Refusal="Nobody has reported an enemy there";
                else if (!CanDirectFire(craft) || (choice.Reach=Team(craft).Leader.Hurts(mark) ? Team(craft).Leader.StationRange(mark.Armored,mark.Airborne) : 0)<=0)
                    choice.Refusal=Team(craft).Leader.OutOfFlightAmmo ? "Out of ammo" : "It has no weapon for that";
                else choice.At=choice.Walk=mark.Position;
                return choice;
            }
            if (squad!=null && !land)
            {
                choice.Act=FlightAct.Pickup;
                choice.Squad=squad;
                choice.Refusal=BoardError(squad,craft);
                if (choice.Refusal!=null) return choice;
                if (PickupPlace(squad,craft) is not { } place) { choice.Refusal=NoField; return choice; }
                choice.At=place.at;
                WalkToo(choice,squad);
                return choice;
            }
            at=choice.At=MoveGoal(at);
            var goal=Helicopters.FlightGoal(craft,at,out var pad);
            if (land)
            {
                choice.Act=FlightAct.Land;
                if (pad!=null) choice.At=goal;
                else if (Helicopters.FieldSpot(craft,at,Helicopters.WholeField) is Vector2 spot) (choice.At,choice.Shifted)=(spot,spot!=at);
                else choice.Refusal=NoField;
                return choice;
            }
            // To a pad or a base of ours it goes to stay, with whoever is aboard.
            if (pad!=null || !craft.Stats.Lift || !WillCarry(craft,later))
            {
                choice.At=goal;
                return choice;
            }
            // A click on a house means its roof or its door. Drawn out to a house, that is only where they go.
            var under=walk==null && house!=null ? house : Map.StructureAt(at,0);
            var roof=under is { RoofAccess:true } ? under : null;
            var aircraft=Team(craft);
            // Where the ropes don't reach they get out beside the house and go in by the door.
            if (roof!=null && !RoofReach(aircraft,roof))
            {
                if (walk==null) (choice.ShortRopes,house)=(true,roof);
                roof=null;
            }
            choice.House=house is { Holdable:true } ? house : roof;
            var end=choice.House?.Door ?? MoveGoal(walk ?? at);
            var riders=new List<Group>();
            DropCarrier(new List<Group> { craft },riders);
            bool Stands() => !later && riders.Count>0 && Down(aircraft) && !aircraft.AwaitingOrder(craft) &&
                (!Map.Routes.Free(end,Travel.Foot) || Map.Routes.Reachable(aircraft.Position,end,Travel.Foot));
            if (roof!=null) (choice.Act,choice.At)=(FlightAct.Ropes,roof.Center);
            else
            {
                var near=walk==null && house!=null ? house.Door : at;
                // It lands if they get out no further off than the whole front of a line squad. Ropes are for where that can't be done.
                if (Helicopters.FieldSpot(craft,near,2*LocalReach,end) is Vector2 field) (choice.Act,choice.At)=(FlightAct.SetDown,field);
                else if (RopeStop(craft,near) is Vector2 hover) (choice.Act,choice.At)=(FlightAct.Ropes,hover);
                else if (Helicopters.FieldSpot(craft,near,Helicopters.WholeField,end) is Vector2 far) (choice.Act,choice.At)=(FlightAct.SetDown,far);
                else if (!Stands()) { choice.Refusal=NoField; return choice; }
                // It stays where it stands if they are there as soon on foot.
                if (Stands() && (choice.Act==FlightAct.Move || RoadSeconds(riders[0],aircraft.Position,end)<=
                    Helicopters.HopSeconds(aircraft,choice.At)+RoadSeconds(riders[0],choice.At,end))) (choice.Act,choice.At)=(FlightAct.SetDown,aircraft.Position);
                choice.Shifted=choice.At!=at;
            }
            // The nearest ground to stand on to where they were sent.
            if (choice.House==null && !Map.PassableGoal(end,Travel.Foot) &&
                Map.Routes.NearestReachable(choice.At,end,Travel.Foot,out var beside)) end=beside;
            choice.Walk=end;
            foreach (var rider in riders) choice.Walks.Add((rider,choice.At,end));
            return choice;
        }
    }
}
