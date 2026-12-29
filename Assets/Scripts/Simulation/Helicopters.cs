using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The vehicle owns the pilot, orders, stores, hits and crew. Only rotorcraft have this state.
    [LanState]
    internal sealed class FlightState
    {
        internal float Level,Height,VerticalSpeed,Fuel,Dispensed,Departure;
        internal float Yaw; // Degrees/s its nose comes round in flight, left positive.
        [LanLocal("Level one step ago, compared then")] internal float PreviousLevel;
        [LanLocal("Read off the flight of this step, for the picture")] internal float Cone,Wash;
        // A hit before this step's flight starts the fall from last step's tilt and mass.
        internal float Mass;
        internal Vector2 Tilt,PreviousTilt,BreakPoint;
        internal int BreakUntil;
        // The crew hides from reported air defence behind the roofs until this tick.
        internal int LowUntil;
        // Damage the crew has answered already.
        internal int Hurt;
        // Metres above the hover it rises to see over its cover, the tick it last started to, and where to.
        internal float Rise;
        internal int RiseAt;
        internal Vector2 RiseTo;
        internal bool Land,Falling;
        // On its own way home, not where it was told to: the corners left to fly round what is reported, the place they lead
        // to, and where it waits meanwhile if there is no way.
        internal bool Home,Waits;
        internal Vector2 WayTo,WaitAt;
        internal readonly List<Vector2> Way=new();
        internal void ForgetWay()
        {
            Way.Clear();
            Waits=false;
            WayTo=default;
        }
        // Attacks in runs: who it is after, and where it turns round while it is on its way out.
        internal bool Running,RunLost;
        internal int RunOn; // Whom he attacks, and how far the weapon meant for him reaches.
        internal float RunReach;
        internal Vector2 RunAt,RunOut;
        internal int RunOrder;
        // The circle it was told to fly, and how far round it has come, in degrees.
        internal int CircleOrder;
        internal float Circled;
        // Where its paused order was flown from when it had to go home.
        internal Vector2 Post;
        internal HitSource Hit;
        // Nose up, right roll and left turn in degrees/s, from the moment it starts to fall.
        internal Vector3 Turn;
        internal float Torque; // Degrees/s² the engine turns the hull by without a tail rotor, left positive.
        internal int FellAt; // Or lost its engines.
        // Share of full speed while the blades turn on the air as it comes down. Zero in level flight, or on the ground.
        internal float Rotor;
        internal bool Unpowered => Falling || Rotor>0;
        // From where it struck the ground to where it came to rest, and the speed it began that with.
        internal Vector2 Slid;
        internal float Skid;
        internal FlightState(Rotorcraft craft) { Fuel=craft.FuelKg; Mass=craft.MissionKg; }

        // Keep the world level. Subtracting and re-adding a slope can lose the last
        // bit of a climb and leave the pilot waiting for clearance indefinitely.
        internal void SetLevel(float level,float bed)
        {
            Level=Mathf.Max(level,bed);
            Height=Level-bed;
        }

        // What two machines have to agree on.
        internal void State(ref Skirmish.LanHash h)
        {
            h.Exact(new Vector2(Height,VerticalSpeed));
            h.Exact(new Vector2(Level,Departure));
            h.Exact(new Vector2(Fuel,Dispensed));
            h.Exact(Tilt); h.Exact(PreviousTilt); h.Exact(new Vector2(Yaw,0)); h.Add(Mass); h.Add(Land); h.Add(Falling); h.Add(Hurt); h.Exact(Post);
            if (Rotor>0) { h.Add(FellAt); h.Exact(new Vector2(Rotor,0)); }
            if (Falling) { h.Add(FellAt); h.Exact(new Vector2(Turn.x,Turn.y)); h.Exact(new Vector2(Turn.z,Torque)); h.Exact(Slid); h.Exact(new Vector2(Skid,0)); }
            if (RiseAt>0) { h.Exact(new Vector2(Rise,RiseAt)); h.Exact(RiseTo); }
            h.Add(Home); h.Add(Waits); h.Exact(WayTo); h.Exact(WaitAt); h.Add(Way.Count);
            foreach (var corner in Way) h.Exact(corner);
            h.Add(Running); h.Add(RunLost); h.Add(RunOn); h.Exact(new Vector2(RunReach,0)); h.Exact(RunAt); h.Exact(RunOut); h.Add(RunOrder); h.Add(CircleOrder); h.Exact(new Vector2(Circled,0));
            if (h.Tick<LowUntil) h.Add(LowUntil);
            if (h.Tick<BreakUntil) { h.Add(BreakUntil); h.Exact(BreakPoint); }
            if (Hit.Cause==default) return;
            h.Add(Hit.By?.Key ?? -1); h.Add(Hit.Air?.Side ?? 0); h.Add((int)Hit.Cause); h.Add((int)Hit.Against);
            h.Add((int)Hit.Mount); h.Add(Hit.BlastRound); h.Add((int)Hit.Caliber);
        }
    }

    // Six flares from one dispenser, three to each side, a tenth of a second apart.
    internal readonly struct Decoys
    {
        internal readonly int Side, Tick;
        internal readonly Vector3 From;
        readonly Vector2 facing, carried;
        // Each burns for about four seconds, its smoke hangs some six more.
        internal const float Burn=4, Apart=.1f;
        internal const int Life=11*Production.TicksPerSecond;
        // Thrown out at 30 m/s, 16 degrees upward, which clears the hull and stays under the rotor. The air slows so light a piece to a sink of 8 m/s, which sets how fast it loses the rest.
        const float Thrown=30, Drag=9.8f/8;

        internal Decoys(int side,int tick,Vector3 from,Vector2 facing,Vector2 carried)
        {
            Side=side; Tick=tick; From=from; this.facing=facing; this.carried=carried;
        }

        // Where one is so many seconds after it left.
        internal Vector3 At(int i,float age)
        {
            float run=(1-BattleMath.Exp(-Drag*age))/Drag, sink=(age-run)*9.8f/Drag;
            var side=Vector2.Perpendicular(facing)*(i%2==0 ? 1 : -1);
            var out_=(side*(.75f+.08f*i)-facing*(.2f+.09f*i)).normalized*(Thrown*.96f);
            var left=From+(carried*(i*Apart)).World(0);
            return left+((carried+out_)*run).World(Thrown*.28f*run-sink);
        }
    }

    internal sealed partial class Person
    {
        internal FlightState Flight;
        internal bool Airborne => Flight is { Height: >0 };
        // Half the hull gone takes one engine with it.
        internal int Engines => Team.Vehicle.Airframe.Engines-(Injuries*2>=Team.Durability ? 1 : 0);

        // Forward and to the left of the way it faces.
        internal Vector2 Local(Vector2 way) => new(Vector2.Dot(way,Facing),Vector2.Dot(way,Vector2.Perpendicular(Facing)));

        internal bool EngineRunning => !Flight.Falling && Flight.Fuel>0 && Engines>0;
        internal bool RotorTurning => EngineRunning || Flight.Rotor>0;
        // What is left can't hold it still in the air, only at speed or not at all.
        internal bool Limps => Airborne && Laws.Flight(Team.Vehicle.Airframe,Flight.Mass,0,EngineRunning ? Engines : 0).Climb<0;

        // Too little power to hover, but a crew to bring it down or home.
        internal void LosePower(int tick,in HitSource source)
        {
            if (Flight.Unpowered || !Limps) return;
            Flight.Rotor=1;
            Flight.Hit=source;
            Flight.FellAt=tick;
            Flight.Land=false;
        }

        // Whatever stops the flight first gets the credit for the wreck and everybody aboard.
        internal void Fall(int tick,in HitSource source)
        {
            if (Flight.Falling) return;
            Flight.Falling=true;
            Flight.Rotor=0;
            Flight.Hit=source;
            Flight.FellAt=tick;
            Struck(tick,source);
            var craft=Team.Vehicle.Airframe;
            var plates=Team.Vehicle.Plates;
            // Nobody holds it any more. It keeps the motion it had, and the blow adds its own.
            Flight.Turn=new Vector3(Flight.Tilt.x-Flight.PreviousTilt.x,Flight.Tilt.y-Flight.PreviousTilt.y,
                PreviousFacing==default ? 0 : BattleMath.SignedAngle(PreviousFacing,Facing))/Skirmish.Step;
            if (source.Push==default || plates==null) return;
            Vector2 arm=Local(source.At.Ground()-Position-Facing*plates.Rotor.x), push=Local(source.Push.Ground());
            Flight.Turn+=Laws.BlowTurn(craft,Flight.Mass,
                new Vector3(arm.x,source.At.y-Flight.Level-plates.Hull.center.y,arm.y),new Vector3(push.x,source.Push.y,push.y));
            // The shaft to the tail rotor runs aft from the gearbox under the mast.
            if (craft.Discs==1 && Engines>0 && arm.x<0)
                Flight.Torque=Laws.TorqueTurn(craft,Flight.Mass,Velocity.magnitude);
        }
    }

    public sealed partial class Battlefield
    {
        static readonly int Edge=Mathf.RoundToInt(Landing.PadWidth*500);
        static readonly CoverMesh PadSurface=new(new Masonry {
            vertices=new[]{-Edge,90,-Edge, Edge,90,-Edge, Edge,90,Edge, -Edge,90,Edge},
            faces=new[]{0,2,1,0,3,2}
        });

        // Reuse the upper bounds that sight updates when a wall falls or a tree is cleared.
        // A rehearsed flight asks some ten thousand times, mostly over the same few tiles.
        [LanLocal("The same answers the tiles would give")] readonly (long tiles,int revision,float top)[] rotorTops=new (long,int,float)[4096];

        internal float RotorClearance(Vector2 point,float radius)
        {
            int x0=Mathf.Max(0,(int)(point.x-radius)>>TileShift),z0=Mathf.Max(0,(int)(point.y-radius)>>TileShift);
            int x1=Mathf.Min(tileColumns-1,(int)(point.x+radius)>>TileShift);
            int z1=Mathf.Min((Height>>TileShift)-1,(int)(point.y+radius)>>TileShift);
            long tiles=(long)x0<<48 | (long)z0<<32 | (long)x1<<16 | (long)z1;
            ref var known=ref rotorTops[(x0+(x1&1)*32+(z0+(z1&1)*32)*64)&4095];
            if (known.tiles==tiles && known.revision==sightRevision) return known.top;
            float top=float.NegativeInfinity;
            for (int z=z0;z<=z1;z++)
                for (int x=x0;x<=x1;x++) top=Mathf.Max(top,TileTop(x<<TileShift,z<<TileShift));
            known=(tiles,sightRevision,top+Laws.LowHeight);
            return known.top;
        }

        internal bool TallerThan(Vector2 point,float radius,float level)
        {
            for (int z=Mathf.Max(0,(int)(point.y-radius));z<=Mathf.Min(Height-1,(int)(point.y+radius));z++)
            for (int x=Mathf.Max(0,(int)(point.x-radius));x<=Mathf.Min(Width-1,(int)(point.x+radius));x++)
                if (ReadSight(x,z).Top>level && Landing.Touches(new Vector2(x+.5f,z+.5f)-point,Vector2.one*.5f,radius)) return true;
            return false;
        }
    }

    public sealed partial class Skirmish
    {
        Battlefield.SurveyMask[] surveys;

        // The field as this side knows it, without enemy works and shell holes that none of its people has seen.
        internal Battlefield.SurveyMask Surveyed(int side)
        {
            surveys??=new Battlefield.SurveyMask[desks.Length];
            var survey=surveys[MatchRules.IndexOf(side)]??=new Battlefield.SurveyMask(Map);
            survey.Refresh(sides,side);
            return survey;
        }

        [LanLocal("Holds no state, every aircraft has its own FlightState")] internal readonly Aviation Helicopters;

        // Everything with a rotor: flight, pads, landing and what the pilots look for. Its state is FlightState.
        [LanState]
        internal sealed partial class Aviation
        {
            [LanLocal("Owning battle")] readonly Skirmish battle;
            Battlefield Map => battle.Map;
            int Ticks => battle.Ticks;
            internal Aviation(Skirmish battle) => this.battle=battle;

            // Mixer input only. A sound carries no contact, order, side or aircraft identity.
            internal void Audible(float fraction,List<(Vector3 point,float hz,float db)> output)
            {
                output.Clear();
                foreach (var force in battle.sides)
                foreach (var team in battle.Teams(force.Side))
                {
                    if (!team.Stats.Helicopter) continue;
                    var pilot=team.Leader;
                    if (!pilot.Airborne || pilot.Flight.Falling) continue;
                    var craft=team.Vehicle.Airframe;
                    var mast=team.Vehicle.Plates.Rotor;
                    var centre=Vector2.Lerp(pilot.Previous,pilot.Position,fraction);
                    var hub=centre+pilot.Facing*mast.x+Vector2.Perpendicular(pilot.Facing)*mast.z;
                    var point=hub.World(Mathf.Lerp(pilot.Flight.PreviousLevel,pilot.Flight.Level,fraction)+mast.y);
                    if (!battle.Hostile(force.Side,battle.Viewer) || battle.HeardBy(point,battle.Viewer,craft.SourceDb,engine:Laws.Air.For(Map.Layout.Land).Rotor))
                        output.Add((point,craft.BeatHz,craft.SourceDb));
                }
            }

            // View only. An unreported pad must not leave a gap in the dust.
            internal float WashLifts(Vector2 at,float speed)
            {
                if (speed<=0 || !Map.Size.Inside(at,0)) return 0;
                float flux=Map.Snow(at) ? Laws.SnowLift(speed) : Laws.SoilAt(Map,at).DustFlux(speed);
                if (flux==0 || Map.PhysicalHeight(at)<0 || Map.StructureAt(at,0)!=null) return 0;
                foreach (var f in battle.sides)
                foreach (var pad in f.Sites)
                    if (pad.Plan.Pad && pad.SeenBy(battle.Viewer) &&
                        (Landing.OnMat(at,pad.Position,pad.Yaw) || Landing.InBay(at,pad.Position,pad.Yaw,0))) return 0;
                return flux;
            }

            // Everybody as far out as the wind of a rotor that hangs low is hard to walk against.
            internal void Blow(Person pilot)
            {
                var craft=pilot.Team.Vehicle.Airframe;
                float height=pilot.Flight.Level+pilot.Team.Vehicle.Plates.Rotor.y-FlightGround(pilot.Team,pilot.Position), peak=1.6f*craft.Radius;
                float reach=peak*Laws.WashAt(craft,pilot.Flight.Wash,height,peak)/Laws.NearGale;
                if (reach<peak || pilot.Velocity.magnitude>10*Laws.Knot) return;
                foreach (var p in battle.PeopleNear(pilot.Position,reach))
                    if (p.Team.Stats.Human && (p.Position-pilot.Position).sqrMagnitude<=reach*reach) p.Buffet(pilot.Position,Ticks);
            }

            internal static float? FlightDeck(Battlefield map,Section team,Vector2 at)
            {
                foreach (var site in team.Company.Sites)
                    if (site.Plan.Pad && site.Position==at && site.CoverIndex>=0)
                        return map.ServiceCover(site,team.Company.Faction).Top;
                return null;
            }

            internal float FlightGround(Section team,Vector2 at) => FlightDeck(Map,team,at) ?? Map.PhysicalHeight(at);

            // Treat a broken mat like a lost service site. The same ground crew can secure it again. A captured one still
            // stands, and breaks like any other.
            internal void DamagePad(Vector3 impact,BlastCharge charge)
            {
                foreach (var f in battle.sides)
                for (int i=1;i<f.Sites.Count;i++)
                {
                    var pad=f.Sites[i];
                    if (!pad.Plan.Pad || pad.Broken ||
                        !(Landing.OnMat(impact.Ground(),pad.Position,pad.Yaw) &&
                            Mathf.Abs(impact.y-Map.ServiceCover(pad,f.Faction).Top)<=charge.Core ||
                            Landing.InBay(impact.Ground(),pad.Position,pad.Yaw,0) &&
                            impact.y<=Map.ReportedBay(pad,false).Top+charge.Core)) continue;
                    pad.DeckDamage+=charge.Breach;
                    pad.Strike(Footprint.ToLocal(impact.Ground(),pad.Position,pad.Yaw).World(0),charge.Breach,Ticks);
                    if (!pad.Broken) return;
                    Map.RefreshBay(pad);
                    if (pad.Lost) return;
                    battle.Fall(f,i);
                    battle.Link(f);
                    battle.Desk(f.Side).LogAt(Ticks,DeskUpdate.SiteLost,pad.Name+" damaged",true,pad.Position);
                    return;
                }
            }

            internal Site ReturnPad(Group unit,Vector2 point)
            {
                var pad=unit?.Stats.Helicopter==true ? Landing.NearestPad(battle.Of(unit.Side),point) : null;
                return pad!=null && Landing.OnMat(point,pad.Position,pad.Yaw) ? pad : null;
            }

            internal Vector2 FlightGoal(Group group,Vector2 at,out Site pad)
            {
                pad=ReturnPad(group,at);
                return pad?.Position ?? Map.Size.Clamp(at,group.Vehicle.Airframe.Length*.5f);
            }

            // One supply load buys one tank. A 50 US gallon/minute pump at 6.7 lb/gal
            // meters fuel on the same half-second pass as ammunition.
            internal void ServiceFlight(Person pilot)
            {
                var flight=pilot.Flight;
                if (pilot.Airborne || pilot.TravelPending || flight.Waits || Ticks<pilot.UnsafeUntil) return;
                var pad=Landing.PadAt(pilot.Team.Company,pilot.Position);
                bool served=pad!=null && Fill(pilot,pad);
                if (pilot.Team.PausedFor>=OrderPause.Rearming && !Map.WeatherAt(Ticks).Grounded) Resume(pilot,pad,served);
            }

            // True when it got something this time.
            bool Fill(Person pilot,Site pad)
            {
                var flight=pilot.Flight;
                bool served=false;
                float capacity=pilot.Team.Vehicle.Airframe.FuelKg;
                if (flight.Fuel<capacity && (flight.Dispensed>0 || pad.Ammo>0))
                {
                    if (flight.Dispensed<=0)
                    {
                        --pad.Ammo;
                        flight.Dispensed=capacity/DeliverySchedule.Stores;
                    }
                    const float pump=50*Laws.JetFuelKgPerGallon/60;
                    float kg=Mathf.Min(capacity-flight.Fuel,Mathf.Min(flight.Dispensed,pump*.5f));
                    flight.Dispensed-=kg;
                    flight.Fuel+=kg;
                    served=true;
                }
                served|=ReceiveStores(pilot.Team,ref pad.Ammo,18,false)>0;
                if (served) pilot.Team.BeginTransfer(Ticks);
                return served;
            }

            // Still something to get here: fuel, ammunition or repairs.
            internal bool Served(Person pilot,Site pad)
            {
                var team=pilot.Team;
                return pad.Ammo>0 && (pilot.Flight.Fuel<team.Vehicle.Airframe.FuelKg || pilot.NeedsVehicleAmmo) ||
                    pilot.RepairPoints>0 && team.Company.Supplies>=team.RepairCost;
            }

            internal void Send(Person pilot,Vector2 to,bool land)
            {
                pilot.Team.Destination=pilot.Goal=pilot.destination=to;
                pilot.Flight.Departure=Laws.Departure(Vector2.Distance(pilot.Position,to),pilot.Velocity.magnitude);
                pilot.Flight.Land=land;
                pilot.Flight.Home=false;
            }

            // On the ground with an order still open. It goes on when it is whole and full, or has what an empty pad could
            // give. Otherwise it says what it waits for.
            void Resume(Person pilot,Site pad,bool served)
            {
                var flight=pilot.Flight;
                var team=pilot.Team;
                var craft=team.Vehicle.Airframe;
                bool whole=pilot.Engines==craft.Engines;
                bool full=flight.Fuel>=craft.FuelKg && !pilot.NeedsVehicleAmmo;
                // There and back.
                bool usable=!pilot.OutOfFlightAmmo &&
                    flight.Fuel>Laws.ReturnFuel(craft,2*Vector2.Distance(pilot.Position,flight.Post)/team.Vehicle.Speed);
                if (!whole) Wait(team,OrderPause.EngineOut);
                // Mended while it stands here, as long as there are supplies for it.
                else if (served && !full || pad!=null && pilot.RepairPoints>0 && team.Company.Supplies>=team.RepairCost) return;
                else if (!full && !usable)
                {
                    float span=craft.Length;
                    if (pad!=null) Wait(team,OrderPause.NoStores);
                    else if (Landing.NearestPad(team.Company,pilot.Position,p=>FlightApproach(pilot,p.Position)==p.Position &&
                        LandingError(team.Company,p.Position,span,team,p)==null) is Site free)
                    {
                        Send(pilot,free.Position,true);
                        flight.Home=true;
                    }
                    else
                    {
                        var taken=Landing.NearestPad(team.Company,pilot.Position);
                        Wait(team,taken==null ? OrderPause.NoHelipad : OrderPause.HelipadBusy);
                        if (taken!=null) battle.MakesRoom(team.Company,taken);
                    }
                }
                else if (UnderAirDefence(pilot,flight.Post)) Wait(team,OrderPause.AirDefence);
                else if (team.ResumeOrder(team.PausedFor,Ticks))
                {
                    Send(pilot,flight.Post,team.Accepted.Lands);
                    Say(pilot,"Going back to its post",OrderReply.Update);
                }
            }

            void Wait(Section team,OrderPause why)
            {
                if (team.PausedFor==why) return;
                team.Accepted.Pause=OrderPause.None;
                if (team.PauseOrder(why,Ticks)) Say(team.Leader,why.Reason(),OrderReply.HeldUp);
            }

            void Say(Person pilot,string text,OrderReply reply)
            {
                var team=pilot.Team;
                team.Respond(text,reply);
                battle.Desk(team.Side).LogAt(Ticks,DeskUpdate.Info,$"{team.Call} / {text}",position:pilot.Position,unit:team.Id);
            }

            // Low behind the roofs: told to, or with air defence reported that reaches him higher up.
            bool Low(Person pilot) => pilot.Team.StayLow || Ticks<pilot.Flight.LowUntil;

            const float CruiseRise=Laws.CruiseHeight-Laws.LowHeight;
            const int HideSeconds=10;

            // Where he hovers over a place.
            internal float HoverLevel(Group g,Vector2 at) =>
                Map.RotorClearance(at,g.Vehicle.Airframe.Radius)+(Low(battle.Team(g).Leader) ? 0 : CruiseRise);

            // He keeps his height until it is well above what he needs, so he doesn't bob over every roof.
            static float Keep(float altitude,float level) => Mathf.Clamp(altitude,level,level+Laws.LowHeight);

            // Once a second he looks along his way for air defence that would see him at his usual height.
            void MindAirDefence(Person pilot)
            {
                if ((Ticks+pilot.ScanTurn)%Production.TicksPerSecond==0 && !pilot.Team.StayLow && Hides(pilot,pilot.Position,pilot.Goal))
                    pilot.Flight.LowUntil=Ticks+HideSeconds*Production.TicksPerSecond;
            }

            bool Hides(Person pilot,Vector2 from,Vector2 goal)
            {
                for (int ahead=0;ahead<=HideSeconds;ahead+=HideSeconds/2)
                    if (UnderAirDefence(pilot,Vector2.MoveTowards(from,goal,pilot.Team.Vehicle.Speed*ahead),CruiseRise)) return true;
                return false;
            }

            bool UnderAirDefence(Person pilot,Vector2 at,float rise=0)
            {
                var team=pilot.Team;
                var survey=battle.Surveyed(team.Side);
                float eye=Map.RotorClearance(at,team.Vehicle.Airframe.Radius)+rise+team.Stats.Eye-Map.SightBase(at,null,survey);
                battle.ReportedFire(battle.Desk(team.Side).Units[team.Id],at,eye,true,survey,skyThreats,pictured:false);
                return skyThreats.Exists(static t=>t.Stats.AirLauncher || t.Shape==Role.AirDefense);
            }

            // A witnessed launch prompts one bank to where something hides him from it, or else across the line of sight at full speed. Preserve the
            // flight order and use the same acceleration and obstacle checks as a move. A landing is broken off too, and flown
            // again afterwards, unless he is on the ground before he could be out of the way.
            internal void BreakAway(Person pilot,in Shot shot)
            {
                if (!CanBreak(pilot)) return;
                var flight=pilot.Flight;
                var craft=pilot.Team.Vehicle.Airframe;
                var across=Vector2.Perpendicular(pilot.Position-shot.Muzzle.Ground()).normalized;
                if (Vector2.Dot(across,pilot.Velocity)<0) across=-across;
                // As far as he can get by then, without slowing down: one who stops hangs beside his own flares.
                float run=craft.Radius+pilot.Team.Vehicle.Speed*Mathf.Max(0,shot.LandingTick-Ticks)*Step;
                var point=pilot.Position+across*run;
                if (!Map.Size.Inside(point,craft.Length*.5f)) point=pilot.Position-across*run;
                // The house has to stand on his side: over one beside the launcher the missile has long gone. So hide him from where
                // its last third begins.
                var nose=ShotPath.At(shot.Muzzle,shot.Impact,shot.Bend,2f/3);
                if (Hidden(pilot,new() { nose },(shot.LandingTick-Ticks)*Step) is Vector2 behind)
                    point=behind+(behind-pilot.Position).normalized*BrakeDistance(pilot); // Through it at full speed.
                flight.BreakPoint=Map.Size.Clamp(point,craft.Length*.5f);
                flight.BreakUntil=shot.LandingTick;
            }

            // How long until flares leave: half a second when the crew sees the launch itself, a second more when somebody of
            // theirs has to call it. Set by eye. Nobody warns them of a launch that nobody saw.
            const int OwnWarning=Production.TicksPerSecond/2, ToldWarning=OwnWarning+Production.TicksPerSecond;

            // One of the crew or a comrade sees the missile leave. The pilot banks away at once, or when he is told, and the
            // dispenser throws its flares. Returns the tick they leave.
            internal int? Warn(Person pilot,Person shooter,in Shot shot)
            {
                var team=pilot.Team;
                if (!team.Hostile(shooter.Team)) return null;
                int after=new Look(pilot,Ticks).Sees(Map,shooter,false) ? OwnWarning : 0;
                if (after==0)
                    foreach (var mate in battle.people)
                        if (mate.Team.Side==team.Side && mate.Mobile && !mate.Aboard && !mate.Team.Isolated && mate!=pilot &&
                            new Look(mate,Ticks).Sees(Map,shooter,false)) { after=ToldWarning; break; }
                if (after==0) return null;
                battle.Desk(team.Side).MissileAt(team,Ticks,shot.LandingTick);
                if (after==OwnWarning) BreakAway(pilot,shot);
                return Ticks+after;
            }

            [LanLocal("Only drawn. What they did is in the missile's own flight")] internal readonly List<Decoys> Burning=new();

            // Returns the brightest of them as the missile sees it, off to the side and sinking. Null with an empty dispenser.
            internal Vector3? ThrowFlares(Person pilot,in Shot shot)
            {
                if (!pilot.Airborne) return null;
                BreakAway(pilot,shot);
                Burning.RemoveAll(d=>Ticks-d.Tick>Decoys.Life);
                if (pilot.Crew.FlaresSpent>=VehicleCrew.FlareLoad) return null;
                ++pilot.Crew.FlaresSpent;
                pilot.Team.NextReport=Mathf.Min(pilot.Team.NextReport,Ticks+1);
                var from=battle.DirectPoint(pilot);
                Burning.Add(new Decoys(pilot.Team.Side,Ticks,from,pilot.Facing,pilot.Velocity));
                var side=Vector2.Perpendicular(pilot.Position-shot.Muzzle.Ground()).normalized;
                // Away from where he turns.
                if (Vector2.Dot(side,pilot.Flight.BreakPoint-pilot.Position)>0) side=-side;
                return from+(side*pilot.Team.Vehicle.Airframe.Length).World(-.25f*pilot.Team.Vehicle.Airframe.Length);
            }

            bool CanBreak(Person pilot)
            {
                var craft=pilot.Team.Vehicle.Airframe;
                return !pilot.Flight.Falling && pilot.Airborne && !pilot.HasRopers && Ticks>=pilot.Flight.BreakUntil &&
                    SettingDown(pilot)>=Laws.Sidestep(craft,craft.Radius);
            }

            // Hit by anything, or missed closely by something that brings him down: he goes behind the nearest thing that hides
            // him from there and stays until it has been quiet. Then he takes up his order again. With a squad to set down he
            // breaks off once and then sees it through. True for a hit after which the next could cost an engine.
            bool MindFire(Person pilot)
            {
                var flight=pilot.Flight;
                var craft=pilot.Team.Vehicle.Airframe;
                // A burst lands several hits. The one that sends him home counts whatever he is doing, also while he breaks off.
                bool hit=pilot.Injuries>flight.Hurt, shaken=hit && Laws.NextHitCrippling(pilot.Team.Durability-pilot.Injuries,pilot.Team.Durability);
                if (shaken && (!pilot.Airborne || flight.Falling || pilot.HasRopers)) return false;
                flight.Hurt=pilot.Injuries;
                // Where he hid, somebody has him in sight or hits him: that was no cover from this one.
                if (Ticks<flight.BreakUntil && (pilot.Position-flight.BreakPoint).sqrMagnitude<craft.Radius*craft.Radius)
                    if (hit) flight.BreakUntil=Ticks;
                    else if ((Ticks+pilot.Key)%Production.TicksPerSecond==0 && CanSee(pilot) is Vector2 watcher) Shelter(pilot,watcher);
                if (!hit && (pilot.Reaction.Struck==0 || Ticks-pilot.Reaction.Struck>1) || !CanBreak(pilot)) return shaken;
                // In an attack a run is the answer to rifles and machine guns.
                if (!shaken && flight.Running && pilot.Reaction.Struck!=Ticks && pilot.Reaction.Struck!=Ticks-1 &&
                    pilot.ImpactWeapon is not (Weapon.Launcher or Weapon.Cannon or Weapon.Autocannon)) return false;
                var from=pilot.ShotFrom(Ticks) ?? pilot.Position+pilot.Facing*FarAlarm;
                // His order takes him away from it already.
                if (!shaken && Vector2.Dot(pilot.Goal-pilot.Position,pilot.Position-from)>0 &&
                    (pilot.Goal-pilot.Position).sqrMagnitude>craft.Length*craft.Length) return false;
                if (!shaken && pilot.Team.Stats.Lift)
                {
                    if (pilot.Reaction.BrokeOrder==pilot.Team.LastOrder) return false;
                    pilot.Reaction.BrokeOrder=pilot.Team.LastOrder;
                }
                float seconds=Shelter(pilot,from);
                flight.BreakUntil=Ticks+Mathf.CeilToInt(seconds*Production.TicksPerSecond)+Person.QuietTicks;
                if (!shaken) Say(pilot,"Under fire, breaking off",OrderReply.Update);
                return shaken;
            }

            // Those he knows of whose weapons reach him here.
            void Reaching(Person pilot,List<Vector3> muzzles)
            {
                var desk=battle.Desk(pilot.Team.Side);
                foreach (var seen in desk.Contacts.Values)
                    if (!seen.Airborne && seen.Located(Ticks) && !desk.Surrendered(seen.Key) &&
                        Look.InReach((seen.Position-pilot.Position).sqrMagnitude,seen.SkyReach))
                        muzzles.Add(seen.Position.World(Map.PhysicalHeight(seen.Position)+seen.Stats.Eye));
            }

            // The nearest of them with a clear view of him.
            Vector2? CanSee(Person pilot)
            {
                var muzzles=new List<Vector3>();
                Reaching(pilot,muzzles);
                Vector2? nearest=null;
                float near=float.PositiveInfinity, top=pilot.Flight.Level+pilot.Team.Vehicle.Plates.Rotor.y;
                foreach (var muzzle in muzzles)
                {
                    float far=(muzzle.Ground()-pilot.Position).sqrMagnitude;
                    if (far>=near || !Map.ClearViewAt(pilot.Position,top,muzzle.Ground(),muzzle.y)) continue;
                    near=far;
                    nearest=muzzle.Ground();
                }
                return nearest;
            }

            // Sends him behind something that hides him from there, best where nobody else he knows of has him either: behind a
            // house, but not over the next squad. Without any, straight away from it. Returns the seconds he has for the way.
            float Shelter(Person pilot,Vector2 from)
            {
                var muzzles=new List<Vector3> { Map.Size.Clamp(from).World(Map.PhysicalHeight(Map.Size.Clamp(from))+Laws.StandingEye) };
                Reaching(pilot,muzzles);
                Vector2? behind=null;
                float seconds;
                while (true)
                {
                    seconds=1;
                    while (behind==null && (seconds*=2)*Production.TicksPerSecond<Person.QuietTicks) behind=Hidden(pilot,muzzles,seconds);
                    if (behind!=null || muzzles.Count==1) break;
                    muzzles.RemoveRange(1,muzzles.Count-1);
                }
                pilot.Flight.BreakPoint=behind ?? Map.Size.Clamp(pilot.Position+(pilot.Position-from).normalized*Town.SearchRadius,
                    pilot.Team.Vehicle.Airframe.Length*.5f);
                return seconds;
            }

            // Something has to stand between him and every one of these muzzles when the missile arrives. Where that is so, of the places he can
            // be by then with the speed he has, flying low and turning or braking as hard as he can.
            Vector2? Hidden(Person pilot,List<Vector3> muzzles,float seconds)
            {
                var craft=pilot.Team.Vehicle.Airframe;
                float level=pilot.Flight.Level, top=pilot.Team.Vehicle.Plates.Rotor.y;
                float sink=Laws.DiveRate(craft,pilot.Flight.Mass,pilot.Velocity.magnitude);
                float down=level-sink*Mathf.Max(0,seconds-.5f*sink/Laws.NormalAcceleration);
                // Long enough for the missile to pass where it last saw him.
                var before=pilot.Velocity.normalized*craft.Length*.5f;
                bool Behind(Vector2 p,float height)
                {
                    foreach (var muzzle in muzzles)
                        if (Map.ClearViewAt(p,height,muzzle.Ground(),muzzle.y)) return false;
                    return true;
                }
                return Around(pilot,pilot.Position+pilot.Velocity*seconds,Laws.Swerve(craft,seconds),p=>
                {
                    if (!Map.Size.Inside(p,craft.Length*.5f)) return false;
                    float height=Mathf.Max(Tops(pilot,p)+Laws.HoverHeight,down), way=Vector2.Distance(pilot.Position,p);
                    return height<=level && Tops(pilot,pilot.Position,p,way>0 ? (level-height)/way : 0)+Laws.HoverHeight<=level &&
                        Behind(p,height+top) && Behind(p-before,height+top);
                });
            }

            // Seconds until he stands on the ground if he carries on: to a halt over the place, then down.
            internal float SettingDown(Person pilot)
            {
                var flight=pilot.Flight;
                if (!flight.Land && !flight.Waits && Landing.PadAt(pilot.Team.Company,pilot.Goal)==null) return float.PositiveInfinity;
                float left=Vector2.Distance(pilot.Position,flight.Waits ? flight.WaitAt : pilot.Goal);
                // It comes down on the way in, and the last metres over the place.
                float hover=Mathf.Min(flight.Height,Laws.LowHeight), down=flight.Height>hover ? Laws.ClimbTime(flight.Height-hover,Laws.SinkRate(pilot.Team.Vehicle.Airframe,flight.Mass)) : 0;
                return Mathf.Max(left>0 ? 2*left/pilot.Velocity.magnitude : 0,down)+Laws.ClimbTime(hover,Laws.Descent);
            }

            // Check the assigned landing first. A nearer pad may be in use or under repair.
            internal Vector2 RecoveryPoint(Person pilot,bool reserve)
            {
                var team=pilot.Team;
                float span=team.Vehicle.Airframe.Length;
                bool Clear(Vector2 p,Site pad=null) => FlightApproach(pilot,p)==p && LandingError(team.Company,p,span,team,pad)==null;
                var chosen=Landing.PadAt(team.Company,pilot.Goal);
                if (chosen!=null && Clear(pilot.Goal,chosen)) return pilot.Goal;
                var at=pilot.Position;
                if (Landing.NearestPad(team.Company,at,p=>p!=chosen && Clear(p.Position,p)) is Site best) return best.Position;
                // With fuel left it comes down beside the pad it waits for, or at the yard, not where it ran dry.
                var near=reserve ? at : Landing.NearestPad(team.Company,at)?.Position ?? team.Company.Yard;
                return Around(pilot,near,Map.Size.Width+Map.Size.Height,p=>Clear(p)) ?? at;
            }

            // Search outwards at one rotor radius spacing, checking the actual ground under each disc.
            internal static Vector2? Around(Person pilot,Vector2 centre,float far,System.Predicate<Vector2> clear)
            {
                float step=pilot.Team.Vehicle.Airframe.Radius;
                for (float r=0;r<=far;r+=step)
                {
                    int n=Mathf.Max(1,Mathf.CeilToInt(2*Mathf.PI*r/step));
                    for (int i=0;i<n;i++)
                    {
                        var spot=centre+Person.Rotate(Vector2.right,360f*i/n)*r;
                        if (clear(spot)) return spot;
                    }
                }
                return null;
            }

            // Enclose the swept disc at every yaw, including the offset between hull and mast.
            internal static float RotorRoom(VehicleSpec vehicle) => Mathf.Max(vehicle.Airframe.Length*.5f,
                vehicle.Airframe.Radius+vehicle.Plates.Rotor.Ground().magnitude);

            // How it stands over the place it brings people to. It swings broadside to its approach while it brakes, the nose to
            // the side home is on. So both doors are clear of the way it came and it leaves without turning round.
            internal Vector2 Broadside(Section team,Vector2 at,Vector2 way)
            {
                if (Landing.PadAt(team.Company,at)!=null || !battle.HasRiders(team)) return way;
                var home=team.Company.Yard-at;
                if (battle.RoofUnder(at,way,team.Vehicle) is { } roof)
                {
                    // Beside the middle of the roof it has chosen its side already.
                    var ropes=roof.RopeDrop.middle-at;
                    return Mathf.Abs(ropes.magnitude-team.Vehicle.Plates.Rope.Forward)<.1f ? ropes.normalized : battle.RoofNose(team,roof,home);
                }
                var nose=Vector2.Perpendicular(way);
                return Vector2.Dot(home,nose)<0 ? -nose : nose;
            }

            // Close enough that the word to unload arrives while it still brakes, and nobody is in its way there.
            internal bool Arriving(Person pilot)
            {
                var (pitchRate,limit)=Laws.FlightLimits(pilot.Team.Vehicle.Airframe,pilot.Flight.Departure,false);
                float look=Laws.BrakeDistance(pilot.Velocity.magnitude,0,Laws.FlightRamp(pitchRate),limit);
                return pilot.Airborne && !pilot.Flight.Land && DistanceSquared(pilot.Position,pilot.Goal)<=look*look && !Queues(pilot);
            }

            // How high it hovers while its people go down the ropes: clear of everything its rotor could touch.
            internal static float RopeLevel(VehicleSpec vehicle,float ceiling,float floor) =>
                Mathf.Max(ceiling,floor+Laws.RopeHeight-vehicle.Plates.Rope.Sill);

            // No other aircraft has it or is on its way there.
            internal bool Open(Person pilot,Vector2 at) => FlightApproach(pilot,at)==at;

            // It stands off until another aircraft has left the place.
            internal bool Queues(Person pilot) => pilot.Airborne && FlightApproach(pilot,pilot.Goal)!=pilot.Goal;

            Vector2 FlightApproach(Person pilot,Vector2 goal)
            {
                float room=RotorRoom(pilot.Team.Vehicle);
                foreach (var other in battle.vehicles)
                {
                    if (other==pilot || other.Flight==null || !other.Mobile || other.Team.Isolated || other.Team.Safe) continue;
                    float gap=room+RotorRoom(other.Team.Vehicle);
                    // Only friendly pilots share orders. Keep the spot occupied through
                    // departure until the departing rotor really has cleared it.
                    bool shared=other.Team.Side==pilot.Team.Side && DistanceSquared(other.Goal,goal)<gap*gap;
                    var centre=shared ? other.Goal : goal;
                    float mine=DistanceSquared(pilot.Previous,centre);
                    float theirs=DistanceSquared(other.Previous,centre);
                    bool wait=theirs<gap*gap ? theirs<mine :
                        shared && mine>=gap*gap && (other.Team.Accepted.OrderedAt,theirs,other.Team.SquadSeed)
                            .CompareTo((pilot.Team.Accepted.OrderedAt,mine,pilot.Team.SquadSeed))<0;
                    if (!wait) continue;
                    var away=(pilot.Position-centre).normalized;
                    if (away==default) away=-pilot.Facing;
                    // The waiting disc also stays outside the first aircraft's field landing area.
                    goal=Map.Size.Clamp(centre+away*(other.Team.Vehicle.Airframe.Length+room),room);
                }
                return goal;
            }

            [LanLocal("One sight pass")] readonly List<Sighting> skyThreats=new();

            // An attack helicopter waits behind what hides it. It rises just far enough to see over it to somebody reported,
            // fires, and goes back down. Returns how far above the hover it should be.
            float Unmask(Person pilot,float hover,float climb)
            {
                var flight=pilot.Flight;
                var team=pilot.Team;
                if (flight.Rise>0)
                {
                    // A shot of this rise, with its burst done and its missile home.
                    bool fired=pilot.FireUntil-Person.FireGestureTicks>flight.RiseAt && pilot.Burst==0;
                    if (team.HoldFire || !battle.SteeringMissile(pilot) && (fired || Ticks>=flight.RiseAt+Laws.RiseTicks(flight.Rise,climb))) flight.Rise=0;
                    return flight.Rise;
                }
                // Down behind it again before the next look.
                if (flight.Level-hover>.005f || (Ticks+pilot.ScanTurn)%Production.TicksPerSecond!=0) return 0;
                if (UnmaskedBy(pilot,pilot.Position,hover,climb,battle.Surveyed(team.Side),out var seen) is not float rise) return 0;
                flight.Rise=rise;
                flight.RiseAt=Ticks;
                flight.RiseTo=seen.Position;
                return rise;
            }

            // The least rise over a place that shows a reported enemy this pilot can hit, or none if he has one in sight
            // already, sees nobody by rising, or would rise into the reach of another reported weapon.
            float? UnmaskedBy(Person pilot,Vector2 at,float hover,float climb,Battlefield.SurveyMask survey,out Sighting target)
            {
                target=default;
                var team=pilot.Team;
                if (!team.Stats.Gunship || team.HoldFire || pilot.Crew.GunnerHurt) return null;
                float eye=team.Stats.Eye, clear=pilot.Instrument(null).Reach(Map.SightShare(Ticks));
                float? best=null;
                var rank=(true,float.PositiveInfinity,int.MaxValue);
                var desk=battle.Desk(team.Side);
                foreach (var seen in desk.Contacts.Values)
                {
                    // Whoever stands at a window is left to the crew's own eyes.
                    if (desk.Surrendered(seen.Key) || seen.Post>=0 || !seen.Located(Ticks)) continue;
                    // He has looked there since it was reported and saw nobody.
                    if (seen.Position==pilot.Flight.RiseTo && seen.At<=pilot.Flight.RiseAt) continue;
                    bool ordered=team.ForcedTarget is Sighting forced && forced.Key==seen.Key;
                    if (team.ForcedTarget.HasValue && !ordered) continue;
                    float squared=DistanceSquared(at,seen.Position);
                    if (!Look.InReach(squared,Look.ReportReach(clear,seen.Stats.Human,null,-1,seen.Airborne)) || !LoadedFor(pilot,seen,squared)) continue;
                    float end=Map.SightBase(seen.Position,null,survey)+BodyHeight(Map,seen.Position,seen.Stats.Human,Stance.Stand)+seen.FlightHeight;
                    bool Sees(float rise) => Map.ClearViewAt(at,hover+rise+eye,seen.Position,end);
                    if (Sees(0)) return null;
                    var order=(!ordered,squared,seen.Key);
                    if (order.CompareTo(rank)>=0) continue;
                    float low=0, high=Laws.LowHeight, top=TopBetween(at,seen.Position)-hover;
                    while (!Sees(high) && high<top) (low,high)=(high,high+Laws.LowHeight);
                    if (!Sees(high)) continue;
                    for (int i=0;i<4;i++)
                    {
                        float half=.5f*(low+high);
                        if (Sees(half)) high=half; else low=half;
                    }
                    // High enough for the whole hull to look over the edge, not only its topmost point.
                    high+=eye;
                    // Still there when he looks.
                    if (!seen.Located(Ticks+Mathf.CeilToInt(Laws.ClimbTime(high,climb)*Production.TicksPerSecond))) continue;
                    if (!ordered)
                    {
                        battle.ReportedFire(battle.Desk(team.Side).Units[team.Id],at,hover+high+eye-Map.SightBase(at,null,survey),true,survey,skyThreats,pictured:false);
                        if (skyThreats.Exists(t=>t.Key!=seen.Key || t.Shape==Role.AirDefense)) continue;
                    }
                    (best,rank,target)=(high,order,seen);
                }
                return best;
            }

            float TopBetween(Vector2 from,Vector2 to)
            {
                float top=float.NegativeInfinity, distance=Vector2.Distance(from,to);
                for (float d=0;d<distance;d+=Laws.LowHeight) top=Mathf.Max(top,Map.RotorClearance(Vector2.Lerp(from,to,d/distance),0));
                return top;
            }

            // A weapon with a round in it that reaches this enemy and can hurt him.
            bool LoadedFor(Person pilot,in Sighting seen,float squared)
            {
                var spec=pilot.Team.Vehicle;
                if (pilot.Ammo>0 && spec.Gun!=null && squared<=spec.Gun.Range*spec.Gun.Range && pilot.DirectWeapon(seen.Vehicle,airborne:seen.Airborne)) return true;
                for (int i=0;i<(pilot.Stations?.Length ?? 0);i++)
                {
                    ref readonly var gun=ref spec.Secondary[i];
                    if (pilot.Stations[i].Ammo>0 && pilot.Stations[i].Ready<=Ticks && squared<=gun.Gun.Range*gun.Gun.Range &&
                        gun.CanEngage(seen.Armored,seen.Airborne)) return true;
                }
                return false;
            }

            [LanLocal("One preview")] readonly List<float> flightTops=new(), flightHighs=new();
            [LanLocal("One preview")] readonly List<bool> hidden=new();

            // The way an order would be flown, before it is given: straight, at the height Fly keeps over what stands
            // there, and where a weapon the side has been told of could hit. It reads and changes nothing.
            // The survey is the asking side's, refreshed by the caller once for all its helicopters.
            internal void FlightPath(Group g,Vector2 goal,Battlefield.SurveyMask survey,List<(Vector3 at,bool covered)> path)
            {
                path.Clear();
                if (!g.Stats.Helicopter || battle.UnitError(g,aboard:true)!=null) return;
                var team=battle.Team(g);
                var pilot=team.Leader;
                var craft=g.Vehicle.Airframe;
                goal=FlightGoal(g,battle.MoveGoal(goal),out var pad);
                bends.Clear();
                bends.Add(pilot.Position);
                bends.Add(goal);
                if (Survey(g,pilot,bends,survey,path,true) is not float level) return;
                if (pad!=null) level=FlightGround(team,goal);
                // How far he would rise there to look over his cover.
                else if (Low(pilot) && UnmaskedBy(pilot,goal,level,Laws.Flight(craft,pilot.Flight.Mass,0,craft.Engines).Climb,survey,out _) is float rise) level+=rise;
                else return;
                path.Add((goal.World(level),InReach(g,goal,level,survey,true)));
            }

            [LanLocal("One way")] readonly List<Vector2> bends=new();

            // Could a weapon the side has been told of hit him there? The preview and the pilots ask the same.
            bool InReach(Group g,Vector2 at,float level,Battlefield.SurveyMask survey,bool pictured) =>
                battle.ReportedFire(g,at,g.Stats.Eye+level-Map.SightBase(at,null,survey),true,survey,pictured:pictured)>0;

            // Adds every rotor radius of a way with these corners to the path. Returns the height at its end.
            float? Survey(Group g,Person pilot,List<Vector2> way,Battlefield.SurveyMask survey,List<(Vector3 at,bool covered)> path,bool pictured,bool hide=false)
            {
                var craft=g.Vehicle.Airframe;
                float climb=Laws.Flight(craft,pilot.Flight.Mass>0 ? pilot.Flight.Mass : craft.MissionKg,0,craft.Engines).Climb;
                flightHighs.Clear();
                float distance=0;
                for (int i=1;i<way.Count;i++) distance+=Vector2.Distance(way[i-1],way[i]);
                if (distance==0) return null;
                Vector2 Along(float metres)
                {
                    for (int i=1;i<way.Count;i++)
                    {
                        float part=Vector2.Distance(way[i-1],way[i]);
                        if (metres<=part || i==way.Count-1) return part==0 ? way[i] : Vector2.Lerp(way[i-1],way[i],metres/part);
                        metres-=part;
                    }
                    return way[0];
                }
                // One rotor radius at a time, as the pilot looks ahead.
                int legs=Mathf.CeilToInt(distance/craft.Radius);
                float leg=distance/legs;
                var (pitchRate,acceleration)=Laws.FlightLimits(craft,Laws.Departure(distance,pilot.Velocity.magnitude),false);
                float look=Laws.BrakeDistance(g.Vehicle.Speed,0,Laws.FlightRamp(pitchRate),acceleration)+craft.Radius;
                flightTops.Clear();
                hidden.Clear();
                bool low=hide || Low(pilot);
                for (int i=0;i<=legs;i++)
                {
                    flightTops.Add(Map.RotorClearance(Along(i*leg),craft.Radius));
                    hidden.Add(low || UnderAirDefence(pilot,Along(i*leg),CruiseRise));
                }
                // As far ahead as he looks for it, and as long as he stays down after it.
                int before=Mathf.CeilToInt(HideSeconds*g.Vehicle.Speed/leg), hides=low ? legs+1 : -1;
                float highest=float.NegativeInfinity;
                for (int i=legs;i>=0;i--)
                {
                    highest=Mathf.Max(highest,flightTops[i]);
                    flightHighs.Add(highest);
                }

                float level=pilot.Flight.Level, start=Mathf.Max(0,Vector2.Dot(pilot.Velocity,(way[1]-way[0]).normalized));
                if (level<flightTops[0]) Pass(way[0]);
                for (int i=0;i<=legs;i++)
                {
                    float ceiling=flightTops[i], speed=Mathf.Min(g.Vehicle.Speed,Mathf.Sqrt(Mathf.Min(start*start+2*acceleration*leg*i,2*acceleration*leg*(legs-i+1))));
                    for (int j=i+1;j<=legs && (j-i)*leg<=look;j++) ceiling=Mathf.Max(ceiling,flightTops[j]);
                    for (int j=i;j<=legs && j<=i+before;j++) if (hidden[j]) hides=Mathf.Max(hides,j+before);
                    float wanted=i<=hides ? ceiling : Keep(level,flightHighs[legs-i]+CruiseRise);
                    if (i>0) level=wanted>level ? Mathf.Min(wanted,level+Mathf.Min(climb/speed,Laws.SteepSlope)*leg) : Mathf.Max(wanted,level-Mathf.Max(level>ceiling ? Laws.SinkRate(craft,craft.MissionKg) : Laws.Descent,speed*Laws.SteepSlope)*leg/speed);
                    level=Mathf.Max(level,ceiling);
                    Pass(Along(i*leg));
                }
                return level;

                void Pass(Vector2 at)
                {
                    path.Add((at.World(level),InReach(g,at,level,survey,pictured)));
                }
            }

            // Something solid where the hull would be: a house, a wall, a trunk, deep water or another hull.
            bool Strikes(Person pilot,Vector2 at)
            {
                if (!Map.Routes.Free(at,Travel.Wheel)) return true;
                var half=Routes.WreckSize(pilot.Team);
                foreach (var p in battle.people)
                    if (p!=pilot && p.HullPresent && !p.Airborne && !p.Team.Isolated &&
                        Routes.Overlap(half,at,pilot.Facing,Routes.WreckSize(p.Team),p.Position,p.Facing)) return true;
                return false;
            }

            bool AmongMen(Person pilot,Vector2 at)
            {
                var half=Routes.WreckSize(pilot.Team);
                foreach (var p in battle.people)
                    if (p.Team.Stats.Human && p.Health!=Condition.Dead && !p.Airborne && !p.Inside && !p.Aboard && !p.Recovered &&
                        !p.Team.Safe && !p.Team.Isolated && Landing.Hull(p.Position,at,pilot.Facing,half,RoadUser.Shoulder)) return true;
                return false;
            }

            // Where the flare ends, or the nearest clear ground beyond it that a gentle turn, a hop or a longer glide still reaches.
            Vector2 ForcedLanding(Person pilot,float brake,int engines)
            {
                var team=pilot.Team;
                var craft=team.Vehicle.Airframe;
                float speed=pilot.Velocity.magnitude, radius=craft.Radius, mass=pilot.Flight.Mass;
                var way=speed>0 ? pilot.Velocity/speed : pilot.Facing;
                var end=pilot.Position+way*brake;
                float down=pilot.Flight.Height/-Laws.Flight(craft,mass,0,engines).Climb;
                float hop=.25f*Laws.NormalAcceleration*down*down;
                float sink=Mathf.Max(Laws.Descent,-Laws.Flight(craft,mass,speed,engines).Climb);
                float glide=speed*Mathf.Max(0,pilot.Flight.Level-Tops(pilot,pilot.Position))/sink;
                // Room for the turning rotor on ground that a hull can stand on. It cannot stop any shorter than the flare.
                bool Clear(Vector2 p)
                {
                    float ahead=Vector2.Dot(p-end,way), aside=Mathf.Abs(Vector2.Dot(p-end,Vector2.Perpendicular(way)));
                    return (brake==0 || ahead>=-.5f) && aside<=hop+.25f*(brake+ahead) && Map.Size.Inside(p,radius) && Map.LandingGround(p,radius,0,0,0)==null &&
                        !LandingOccupied(team.Company,p,radius,radius,team,false,false) && (speed==0 || Tops(pilot,pilot.Position,p,sink/speed)<=pilot.Flight.Level);
                }
                return Around(pilot,end,Mathf.Max(.25f*brake+hop,glide),Clear) ?? Map.Size.Clamp(end,craft.Length*.5f);
            }

            static Vector2 Pull(Person pilot) => FlightMotion.Of(pilot).Pull;

            static Vector2 Steer(Person pilot,Vector2 error,float rate,float limit)
            {
                var motion=FlightMotion.Of(pilot);
                var pull=motion.Steer(error,rate,limit);
                pilot.Flight.Tilt=motion.Tilt;
                return pull;
            }

            static void Yaw(Person pilot,float left,float most)
            {
                var motion=FlightMotion.Of(pilot);
                motion.Turn(pilot.Team.Vehicle.Airframe.YawRate,left,most);
                (pilot.Facing,pilot.Flight.Yaw)=(motion.Facing,motion.Yaw);
            }

            static float BrakeDistance(Person pilot) => Laws.BrakeDistance(pilot.Velocity.magnitude,
                Vector2.Dot(Pull(pilot),pilot.Velocity.normalized),Laws.FlightRamp(pilot.Team.Vehicle.Airframe.PitchRate),Laws.NormalAcceleration);

            // Over the roofs and trees themselves, without the height it flies above them in health.
            float Tops(Person pilot,Vector2 at) => Map.RotorClearance(at,pilot.Team.Vehicle.Airframe.Radius)-Laws.LowHeight;

            // The same all the way to a place, as seen from here by someone who comes down by this slope.
            float Tops(Person pilot,Vector2 from,Vector2 to,float slope=0)
            {
                float top=float.NegativeInfinity, distance=Vector2.Distance(from,to), step=pilot.Team.Vehicle.Airframe.Radius;
                for (float d=0;d<distance;d+=step) top=Mathf.Max(top,Tops(pilot,Vector2.Lerp(from,to,d/distance))+slope*d);
                return top;
            }

            // Turns towards a place unless it lies inside the turning circle: that comes no nearer by turning. Fly on until it
            // lies outside, as long as there is map to turn on.
            bool Turns(Vector2 at,Vector2 way,Vector2 delta,float radius)
            {
                var side=Vector2.Perpendicular(way)*Mathf.Sign(BattleMath.SignedAngle(way,delta));
                return (delta-side*radius).sqrMagnitude>=radius*radius || !Map.Size.Inside(at+way*(2*radius));
            }

            // Whether it gets home on the engines that are left: fast enough to hold its height before it has lost it, and then
            // climbing over everything on the way. Ceiling is the height it has to have now for that.
            bool CarriesOn(Person pilot,int engines,out float ceiling)
            {
                ceiling=float.NegativeInfinity;
                var flight=pilot.Flight;
                var craft=pilot.Team.Vehicle.Airframe;
                float mass=flight.Mass, speed=pilot.Velocity.magnitude, hold=Laws.HoldSpeed(craft,mass,engines);
                var (cruise,bank)=Laws.TurnSpeed(craft,mass,engines);
                if (bank<=0 || !(Landing.NearestPad(pilot.Team.Company,pilot.Position) is Site pad)) return false;
                var goal=flight.Land && flight.Rotor==0 ? pilot.Goal : pad.Position;
                var way=speed>0 ? pilot.Velocity/speed : pilot.Facing;
                var at=pilot.Position;
                float level=flight.Level, step=craft.Radius, fast=Mathf.Max(speed,hold), climbed=0;
                if (speed<hold) level-=Laws.SpeedHeight(craft,mass,engines,speed,hold);
                float radius=cruise*cruise/Laws.TiltAcceleration(bank), arc=step/radius*Mathf.Rad2Deg;
                float straight=Laws.Flight(craft,mass,cruise,engines).Climb/cruise, turning=Laws.Flight(craft,mass,cruise,engines,bank).Climb/cruise;
                float brake=Mathf.Max(step,BrakeDistance(pilot));
                for (float gone=0;gone<Map.Size.Width+Map.Size.Height;gone+=step)
                {
                    var left=goal-at;
                    if (left.magnitude<=brake) return true;
                    float top=Tops(pilot,at);
                    if (top>level+climbed) return false;
                    ceiling=Mathf.Max(ceiling,top+Laws.LowHeight-climbed);
                    if (fast<cruise) fast=Mathf.Sqrt(fast*fast+2*step*Laws.Flight(craft,mass,fast,engines).Acceleration);
                    else
                    {
                        float off=Turns(at,way,left,radius) ? BattleMath.SignedAngle(way,left) : 0;
                        way=Person.Rotate(way,Mathf.Clamp(off,-arc,arc));
                        climbed+=step*(Mathf.Abs(off)>arc ? turning : straight);
                    }
                    at+=way*step;
                }
                return false;
            }

            // Home on too little power to hover: straight until it is fast enough to turn, in turns that power still carries,
            // and never slower before it brakes over the place it comes down on.
            void Limp(Person pilot,int engines,float ceiling)
            {
                var flight=pilot.Flight;
                var craft=pilot.Team.Vehicle.Airframe;
                float speed=pilot.Velocity.magnitude;
                var way=speed>0 ? pilot.Velocity/speed : pilot.Facing;
                float hold=Laws.HoldSpeed(craft,flight.Mass,engines);
                var (cruise,bank)=Laws.TurnSpeed(craft,flight.Mass,engines);
                var error=way*(cruise-speed);
                float limit=speed<hold ? Laws.NormalAcceleration :
                    Laws.Flight(craft,flight.Mass,speed,engines).Acceleration;
                var delta=pilot.Goal-pilot.Position;
                if (speed>=cruise-Laws.Knot)
                {
                    float off=BattleMath.SignedAngle(way,delta)*Mathf.Deg2Rad, lateral=Laws.TiltAcceleration(bank);
                    if (Turns(pilot.Position,way,delta,speed*speed/lateral))
                    {
                        error+=Vector2.Perpendicular(way)*(speed*Mathf.Clamp(off,-1,1));
                        limit=lateral;
                    }
                }
                // Until it carries itself the height pays for the speed.
                if (speed<hold) ceiling=float.NegativeInfinity;
                float rotor=1;
                Yaw(pilot,BattleMath.SignedAngle(pilot.Facing,way),craft.YawRate);
                Sink(pilot,engines,pilot.Velocity+Steer(pilot,error,craft.PitchRate,limit)*Step,ceiling,false,ref rotor);
            }

            // Down on too little power, or none: flare to trade speed for lift, then spend the turning of the blades on the touchdown.
            void Glide(Person pilot,int engines,bool held)
            {
                var flight=pilot.Flight;
                var team=pilot.Team;
                var craft=team.Vehicle.Airframe;
                var speed=pilot.Velocity.magnitude;
                if (!pilot.Airborne)
                {
                    float grip=Laws.Grip(Laws.SoilAt(Map,pilot.Position),float.PositiveInfinity);
                    pilot.Velocity=Vector2.MoveTowards(pilot.Velocity,default,grip*Shell.Gravity*Step);
                    var on=Map.Size.Clamp(pilot.Position+pilot.Velocity*Step,craft.Length*.5f);
                    if (pilot.Velocity!=default && Strikes(pilot,on))
                    {
                        pilot.Wound(false,Ticks,Mathf.RoundToInt(team.Durability*Laws.CrashDamage(pilot.Velocity.magnitude)),source:flight.Hit);
                        pilot.Velocity=default;
                        if (!pilot.Mobile) return;
                    }
                    // Nothing in these rules runs men over, so it stops short of them.
                    else if (AmongMen(pilot,on) && !AmongMen(pilot,pilot.Position)) pilot.Velocity=default;
                    else pilot.Position=on;
                    if (pilot.Velocity!=default) return;
                    flight.Rotor=flight.VerticalSpeed=0;
                    team.Destination=pilot.Goal=pilot.Position;
                    pilot.Duty=Duty.Waiting;
                    team.Respond(flight.Fuel>0 ? "Down, engine out" : "Down, out of fuel");
                    return;
                }
                float look=BrakeDistance(pilot);
                // Straight down while men still hold on to the ropes, unless a house or a wood is below. Then he looks for a place.
                bool still=held || engines>0 && speed==0 && pilot.HasRopers &&
                    !Map.TallerThan(pilot.Position,craft.Radius,FlightGround(team,pilot.Position)+team.Vehicle.Plates.Rotor.y);
                if (!still && !flight.Land)
                {
                    flight.Land=true;
                    team.Destination=pilot.Goal=ForcedLanding(pilot,look,engines);
                    string why=flight.Fuel>0 ? "Engine out, going down" : "Out of fuel, going down";
                    team.Respond(why);
                    battle.Desk(team.Side).LogAt(Ticks,DeskUpdate.Info,$"{team.Call} / {why}",position:pilot.Position,unit:team.Id);
                }
                var next=pilot.Velocity;
                if (!still)
                {
                    var delta=pilot.Goal-pilot.Position;
                    float distance=delta.magnitude;
                    var aim=distance>0 ? delta/distance : default;
                    // Within the braking distance the steady pull that stops right there, 6Δ/T²−4v/T with T = 2Δ/v.
                    var error=distance<=look+speed*Step ? 3*speed*aim-4*pilot.Velocity :
                        aim*Mathf.Min(engines>0 ? Mathf.Max(speed,Laws.RunOn) : speed,Mathf.Sqrt(2*Laws.NormalAcceleration*distance))-pilot.Velocity;
                    next+=Steer(pilot,error,craft.PitchRate,Laws.NormalAcceleration)*Step;
                }
                // Over the roofs and trees until it has slowed down enough to go in between.
                Sink(pilot,engines,next,speed>Laws.RunOn ? Tops(pilot,pilot.Position+next*Step,pilot.Goal) : float.NegativeInfinity,held,ref flight.Rotor);
            }

            // One step at this velocity towards this level or the ground, and what it strikes there.
            void Sink(Person pilot,int engines,Vector2 next,float level,bool held,ref float rotor)
            {
                var flight=pilot.Flight;
                var team=pilot.Team;
                var craft=team.Vehicle.Airframe;
                float speed=pilot.Velocity.magnitude, mass=flight.Mass, braking=(speed-next.magnitude)/Step;
                pilot.Position=Map.Size.Clamp(pilot.Position+next*Step,craft.Length*.5f);
                float ground=FlightGround(team,pilot.Position), before=flight.VerticalSpeed;
                float rise=Mathf.Max(level,ground)-flight.Level;
                flight.VerticalSpeed=-Laws.Glide(craft,mass,engines,speed,braking,flight.Rotor>0 ? Mathf.Min(0,rise) : rise,
                    -before,held,ref rotor,flight.Tilt.y);
                pilot.Velocity=next;
                flight.SetLevel(flight.Level+.5f*(before+flight.VerticalSpeed)*Step,ground);
                var load=Laws.Flight(craft,mass,speed,engines,-flight.Tilt.y,flight.VerticalSpeed,-braking);
                flight.Cone=load.Coning;
                flight.Wash=load.Wash;
                flight.Fuel=Mathf.Max(0,flight.Fuel-load.FuelKgPerSecond*Step);
                pilot.Duty=Duty.Moving;
                float blades=flight.Level+team.Vehicle.Plates.Rotor.y;
                if (Tops(pilot,pilot.Position)>blades && Map.TallerThan(pilot.Position,craft.Radius,blades) || !pilot.Airborne && Strikes(pilot,pilot.Position))
                {
                    if (pilot.Airborne) pilot.Fall(Ticks,flight.Hit);
                    else
                    {
                        ShakeCabin(pilot);
                        pilot.Wound(true,Ticks,team.Durability,source:flight.Hit);
                    }
                }
                else if (!pilot.Airborne)
                {
                    // On the ground it runs out like any landing.
                    if (rotor>0) flight.Rotor=rotor;
                    ShakeCabin(pilot);
                    pilot.Wound(false,Ticks,Mathf.RoundToInt(team.Durability*Laws.LandingDamage(-flight.VerticalSpeed)),source:flight.Hit);
                }
            }

            // The men in the cabin are hurt as often as the landing breaks the hull. Past what the hull takes that is
            // everybody, and badly.
            void ShakeCabin(Person pilot)
            {
                float chance=Laws.LandingDamage(-pilot.Flight.VerticalSpeed);
                if (chance<=0) return;
                for (int seat=0;seat<pilot.Team.CrewSize;seat++)
                    if (!pilot.Crew.Hurt(seat) && pilot.Roll()<chance) pilot.WoundCrew(seat,Ticks,pilot.Flight.Hit);
                if (pilot.Bench==null) return;
                for (int i=0;i<pilot.Bench.Length;i++)
                    if (pilot.CrewPresent(pilot.Team.CrewSize+i) && pilot.Bench[i].Roll()<chance)
                        pilot.HurtRider(i,chance>=1,Ticks,pilot.Flight.Hit);
            }

            // Settles at once where a crashed hull comes to rest, so the wreck lies there for everybody from the first tick.
            // It ends at whatever stands in the way. Nothing in these rules runs men over, so it ends short of them too.
            void SlideOut(Person pilot)
            {
                var flight=pilot.Flight;
                var from=pilot.Position;
                float speed=pilot.Velocity.magnitude, grip=Laws.HullGrip(Laws.SoilAt(Map,from));
                flight.Skid=Laws.Skid(speed,-flight.VerticalSpeed,grip);
                if (flight.Skid<=0) return;
                var along=pilot.Velocity/speed;
                // What it lies on already doesn't hold it back.
                if (Strikes(pilot,from) || AmongMen(pilot,from)) return;
                const float step=.25f;
                float reach=Laws.SkidDistance(flight.Skid,grip), gone=0;
                bool Taken(Vector2 at) => Strikes(pilot,at) || AmongMen(pilot,at);
                while (gone<reach && !Taken(from+along*Mathf.Min(reach,gone+step))) gone=Mathf.Min(reach,gone+step);
                flight.Slid=along*gone;
                pilot.Position=pilot.Previous=from+flight.Slid;
            }

            // Why the crew breaks off by itself with this much fuel left there. The preview asks the same before the order is given.
            string Recall(Person pilot,Vector2 at,float fuel,int later=0)
            {
                if (Map.WeatherAt(Ticks+later).Grounded) return "Returning, poor visibility";
                if (OnReserve(pilot,at,fuel)) return LowFuel;
                if ((pilot.EngineRunning ? pilot.Engines : 0)<pilot.Team.Vehicle.Airframe.Engines) return "Returning, engine out";
                return pilot.OutOfFlightAmmo && !battle.SteeringMissile(pilot) ? NoRounds : null;
            }
            const string LowFuel="Returning, low on fuel", NoRounds="Returning to rearm";

            bool OnReserve(Person pilot,Vector2 at,float fuel)
            {
                var team=pilot.Team;
                float seconds=Landing.NearestPad(team.Company,at) is Site home ? Vector2.Distance(home.Position,at)/team.Vehicle.Speed : 0;
                return fuel<=Laws.ReturnFuel(team.Vehicle.Airframe,seconds);
            }

            // Transport mission weight includes every seat. The rope carries its rider until touchdown.
            static float FlightMass(Person pilot)
            {
                var craft=pilot.Team.Vehicle.Airframe;
                float mass=craft.MissionKg-craft.FuelKg+pilot.Flight.Fuel;
                if (pilot.Bench!=null)
                    foreach (var rider in pilot.Bench)
                        if (rider==null) mass-=craft.PassengerKg;
                return mass;
            }

            internal void Fly(Person pilot)
            {
                var flight=pilot.Flight;
                var team=pilot.Team;
                var craft=team.Vehicle.Airframe;
                var position=pilot.Position;
                float ground=FlightGround(team,position);
                if (!pilot.Airborne) flight.Level=ground;
                flight.PreviousLevel=flight.Level;
                flight.PreviousTilt=flight.Tilt;
                bool grounded=Map.WeatherAt(Ticks).Grounded;
                if (grounded && !pilot.Airborne && flight.Rotor==0 && pilot.Goal!=position)
                {
                    if (team.PauseOrder(OrderPause.Visibility,Ticks)) flight.Post=pilot.Goal;
                    Send(pilot,position,true);
                    pilot.Duty=Duty.Waiting;
                }
                if (!pilot.Airborne && pilot.Goal==position && flight.Rotor==0)
                {
                    var resting=pilot.PhysicalBed(Map);
                    flight.Level=flight.PreviousLevel=resting.Height;
                    flight.VerticalSpeed=0;
                    var slope=Shell.Gravity*pilot.Local(resting.Slope);
                    flight.Tilt.x=Mathf.MoveTowards(flight.Tilt.x,Laws.Bank(slope.x),craft.PitchRate*Step);
                    flight.Tilt.y=Mathf.MoveTowards(flight.Tilt.y,Laws.Bank(slope.y),Rotorcraft.RollRate*Step);
                    return;
                }
                float mass=FlightMass(pilot);
                flight.Mass=mass;
                int engines=pilot.EngineRunning ? pilot.Engines : 0;
                var speed=pilot.Velocity.magnitude;
                var power=Laws.Flight(craft,mass,speed,engines);
                if (!pilot.Airborne && power.Climb<=0 && flight.Rotor==0)
                {
                    team.Destination=pilot.Goal=position;
                    pilot.Duty=Duty.Waiting;
                    team.Respond("Too badly damaged to take off",OrderReply.Refused);
                    return;
                }
                if (flight.Fuel<=0) pilot.LosePower(Ticks,new HitSource(null,BattleCause.Fuel));
                if (flight.Falling)
                {
                    float fell=flight.VerticalSpeed;
                    flight.VerticalSpeed-=Shell.Gravity*Step;
                    pilot.Position=Map.Size.Clamp(position+pilot.Velocity*Step,1);
                    float floor=FlightGround(team,pilot.Position);
                    flight.SetLevel(flight.Level+.5f*(fell+flight.VerticalSpeed)*Step,floor);
                    // Only the attitude. Where it goes is settled above.
                    var wind=pilot.Local(pilot.Velocity);
                    Laws.Tumble(craft,mass,flight.Torque,new Vector3(wind.x,flight.VerticalSpeed,wind.y),ref flight.Tilt,ref flight.Turn);
                    pilot.Facing=Person.Rotate(pilot.Facing,flight.Turn.z*Step);
                    // It strikes with whatever hangs lowest, which in a dive is the nose, metres before the middle.
                    if (flight.Height<=Laws.Overhang(team.Vehicle,flight.Tilt)) flight.SetLevel(floor,floor);
                    if (pilot.Airborne) return;
                    Map.Crush(pilot.Position,pilot.Facing,Routes.WreckSize(team),pilot.Velocity,Ticks);
                    SlideOut(pilot);
                    ShakeCabin(pilot);
                    pilot.Wound(true,Ticks,team.Durability,source:flight.Hit);
                    return;
                }
                bool limps=engines<craft.Engines && pilot.Limps;
                if (flight.Rotor>0)
                {
                    bool held=pilot.Airborne && Ticks-flight.FellAt<Laws.PowerLossTicks(speed);
                    if (!pilot.Airborne || held || flight.Land || limps && !CarriesOn(pilot,engines,out _)) { Glide(pilot,engines,held); return; }
                    flight.Rotor=0;
                }

                bool reserve=OnReserve(pilot,position,flight.Fuel);
                string why=Recall(pilot,position,flight.Fuel);
                if (MindFire(pilot) && !flight.Land && (why==null || why==NoRounds)) why="Hit, returning for repairs";
                bool recall=why!=null;
                // Told to land where it is, it lands: that is as near as any other place. Only where it can't come down does
                // the landing wait until it has been home.
                bool landing=recall && flight.Land && pilot.Airborne && team.Accepted.Kind==Intent.Hold && team.PausedFor==OrderPause.None;
                if (landing && (LandingError(team.Company,pilot.Goal,craft.Length,team)==null || team.AwaitingOrder(battle.Desk(team.Side).Units[team.Id])))
                    landing=recall=false;
                if (recall && (!flight.Land || landing || pilot.Duty==Duty.Holding && Ticks%Production.TicksPerSecond==0))
                {
                    // An order to a pad is flown as it was given.
                    bool own=flight.Land && !landing ? flight.Home : Landing.PadAt(team.Company,pilot.Goal)==null;
                    if (!flight.Land || landing)
                    {
                        if ((Landing.PadAt(team.Company,pilot.Goal)==null || Circles(team)) && team.PauseOrder(grounded ? OrderPause.Visibility : OrderPause.Rearming,Ticks)) flight.Post=pilot.Goal;
                        Say(pilot,why,OrderReply.Update);
                    }
                    Send(pilot,RecoveryPoint(pilot,reserve || limps),true);
                    flight.Home=own;
                    if (!pilot.Airborne && pilot.Goal==position) { pilot.Duty=Duty.Waiting; return; }
                }
                if (limps)
                {
                    var left=pilot.Goal-position;
                    bool there=left.magnitude<=BrakeDistance(pilot)+speed*Step && Vector2.Dot(left,pilot.Velocity)>=.9f*left.magnitude*speed;
                    // The place it was coming down on may have been taken on the way.
                    if (there && LandingError(team.Company,pilot.Goal,craft.Length,team,Landing.PadAt(team.Company,pilot.Goal))!=null)
                    {
                        team.Destination=pilot.Goal=RecoveryPoint(pilot,true);
                        there=false;
                    }
                    if (!there && CarriesOn(pilot,engines,out float needed)) { Limp(pilot,engines,needed); return; }
                    flight.Rotor=1;
                    flight.Land=there;
                    Glide(pilot,engines,false);
                    return;
                }
                ChooseWay(pilot);
                MindAirDefence(pilot);
                if (flight.Waits && !pilot.Airborne && position==flight.WaitAt)
                {
                    pilot.Duty=Duty.Waiting;
                    pilot.Velocity=default;
                    flight.VerticalSpeed=0;
                    return;
                }
                // He turns for the next corner as soon as he would have to brake for this one.
                while (flight.Way.Count>0 && Vector2.Distance(flight.Way[0],position)<=Mathf.Max(craft.Radius,BrakeDistance(pilot))) flight.Way.RemoveAt(0);
                bool dropping=team.Accepted.Purpose==MovePurpose.Unload && pilot.Airborne && !flight.Land;
                var roof=dropping && team.Accepted.Building is int id ? Map.Structures[id] : null;
                bool hanging=pilot.HasRopers;
                bool breaking=Ticks<flight.BreakUntil && !hanging;
                var run=breaking || hanging || dropping ? null : AttackRun(pilot);
                bool running=run.HasValue, circling=!running && !breaking && !hanging && !dropping && !flight.Land && !flight.Waits && Circles(team);
                bool corner=!breaking && !flight.Waits && flight.Way.Count>0, passing=corner || !breaking && !running && FliesOn(pilot);
                float ring=0;
                var goal=running ? run.Value : circling ? OnCircle(pilot,out ring) : breaking ? flight.BreakPoint : flight.Waits ? flight.WaitAt : corner ? flight.Way[0] : pilot.Goal;
                var approach=hanging ? position : passing || running || circling ? goal : FlightApproach(pilot,goal);
                bool yielding=!hanging && approach!=goal;
                bool over=approach==position;
                var pad=flight.Waits ? null : Landing.PadAt(team.Company,pilot.Goal);
                bool land=!hanging && !yielding && !breaking && !running && !circling && !dropping && !passing && (flight.Land || flight.Waits || pad!=null);
                bool stopped=over && speed==0 && flight.Tilt==default;
                if (land && stopped && LandingError(team.Company,position,craft.Length,team,pad) is string reason)
                {
                    if (pilot.Duty!=Duty.Holding) team.Respond(reason,OrderReply.HeldUp);
                    pilot.Duty=Duty.Holding;
                    land=false;
                }
                bool low=Low(pilot);
                float rise=0;
                if (low && stopped && !land && !dropping && !hanging && !yielding && !breaking && team.Stats.Gunship) rise=Unmask(pilot,Map.RotorClearance(position,craft.Radius),power.Climb);
                else flight.Rise=0;
                // He knows from the start that men get out there, before the word to let them out.
                bool ropes=(dropping || pilot.Airborne && !land && !running && !breaking && !passing && team.Drop is { Passing:false } stop && stop.Point==goal) && !yielding && !hanging;
                var aim=new FlightAim
                {
                    At=approach, Land=land, Low=low, Running=running, Circling=circling, Breaking=breaking, Passing=passing, Hanging=hanging, Ring=ring, Rise=rise,
                    Middle=pilot.Goal, Floor=ropes ? roof?.DeckHeight(Map) ?? ground : null, Heading=team.Heading,
                    Round=(running || circling) && speed>Laws.LowSpeed ? RoundTo(pilot,approach-position) : 0,
                    Nose=roof!=null ? team.Heading : stopped && pilot.Target!=null ? pilot.LookFacing : rise>0 ? (flight.RiseTo-position).normalized : default,
                    Exact=roof!=null, Still=hanging || dropping && roof==null && stopped
                };
                var motion=FlightMotion.Of(pilot);
                Advance(ref motion,aim,team.Vehicle,mass,power.Climb,power.Acceleration,ground);
                pilot.Position=motion.At;
                pilot.Velocity=motion.Velocity;
                pilot.Facing=motion.Facing;
                (flight.Tilt,flight.Yaw,flight.VerticalSpeed)=(motion.Tilt,motion.Yaw,motion.VerticalSpeed);
                float change=(motion.Velocity.magnitude-speed)/Step;
                flight.SetLevel(motion.Level,FlightGround(team,pilot.Position));
                if (!pilot.Airborne && (!land || !stopped))
                {
                    pilot.Wound(true,Ticks,team.Durability,
                        source:engines<craft.Engines ? flight.Hit : new HitSource(null,BattleCause.Crash));
                    return;
                }
                var load=Laws.Flight(craft,mass,speed,engines,-flight.Tilt.y,flight.VerticalSpeed,change);
                flight.Cone=load.Coning;
                flight.Wash=load.Wash;
                flight.Fuel=Mathf.Max(0,flight.Fuel-load.FuelKgPerSecond*Step);
                if (yielding && stopped) pilot.Duty=Duty.Holding;
                else if (pilot.Duty!=Duty.Holding || !stopped || land)
                    pilot.Duty=!stopped || land && pilot.Airborne ? Duty.Moving : Duty.Waiting;
            }
        }
    }
}
