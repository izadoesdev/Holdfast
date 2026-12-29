using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        internal Vector2 ScreenAxis => Skirmish.HullSmoke(Team.Role) ? Facing : TurretAxis;

        // On his way to a casualty he may still throw: it covers the rescue. Indoors it would only blind his own people.
        internal bool CanHandleSmoke => HandsEmpty && !Recovered &&
            !Inside && Building==null && !Serving && !(Team.Flight>0 && Team.Leader==this) &&
            !Team.Isolated && !Team.Wiped && Team.Work==null && Team.Garrison==null;

        internal bool SmokeReady(int tick) => Kit.Carried==Special.Smoke && CanHandleSmoke &&
            tick>=DiveUntil && tick>=ThrowUntil && tick>=FireUntil;

        // ThrowUntil keeps the automatic rescue from spending the same grenade during windup.
        internal bool WindUpSmoke(int tick,int release)
        {
            if (!CanHandleSmoke || tick<DiveUntil || tick>=ThrowUntil || ThrowInterrupted || Kit.Carried!=Special.Smoke)
            {
                ThrowUntil=tick;
                ThrowInterrupted=true;
                return false;
            }
            if (Change.Pivot.Total==0) TurnOnFoot(ShotFacing);
            if (tick==release) Spend(tick);
            return true;
        }
    }

    public sealed partial class Commander
    {
        const int RetreatInterval=20*Production.TicksPerSecond;
        readonly List<Vector2> retreatClouds=new(6);

        internal static bool RetreatReady(in VehicleCrew crew,int tick) =>
            crew.NextSmoke==0 || tick>=crew.NextSmoke-Skirmish.ScreenDelay+RetreatInterval;

        bool CanScreenRetreat(Group g)
        {
            if (map==null || !g.HasReports || now-g.ReportedAt>=RetreatInterval) return false;
            ref readonly var p=ref g.Reports[0];
            return p.ScreenFacing!=default && p.Crew.SmokeSpent<VehicleLibrary.For(g.Stats,g.Equipment).SmokeBanks &&
                RetreatReady(p.Crew,now);
        }

        bool RetreatingFrom(Group g,Vector2 goal,in Sighting seen)
        {
            var delta=seen.Position-g.Position;
            if (Vector2.Dot(delta,goal-g.Position)>=0 || Vector2.Dot(delta.normalized,g.Reports[0].ScreenFacing)<.5f) return false;
            return g.Damaged || seen.Action==Sighting.Activity.Firing && FlankCover(seen.Position,g.Position)<2;
        }

        void ScreenRetreat(Group g,in Sighting threat)
        {
            var point=Vector2.MoveTowards(g.Position,threat.Position,Skirmish.ThreatScreenRange);
            if ((point-g.Position).sqrMagnitude<36) return;
            var spec=VehicleLibrary.For(g.Stats,g.Equipment);
            Skirmish.ScreenArc(map.Size,g.Position,point,spec.SmokeTubes.Length,g.Reports[0].Crew.SmokeSpent,retreatClouds);
            foreach (var other in desk.Units)
            {
                if (!other.Stats.Human || !other.Ready || !other.HasReports || Riding(other)) continue;
                foreach (ref readonly var man in other.Reports)
                    if (man.CanReport && Skirmish.UnderScreen(man.Position,retreatClouds)) return;
            }
            Orders.Add(Direction.Smoke(g.Id,point));
        }
    }

    public sealed partial class Skirmish
    {
        internal static bool HullSmoke(Role role) => role==Role.TOS1A;
        internal const int SmokeRange=24;
        const int ScreenOverlap=6*6;
        internal const int ThreatScreenRange=10;
        internal const int ScreenDelay=8*Production.TicksPerSecond;
        internal List<(Person carrier,Grenade round)> SmokeThrows => Canisters.Rounds;

        internal int SmokeBanks(Group group) => Team(group).Vehicle?.SmokeBanks ?? 0;

        readonly List<Vector2> screenPoints=new(6);

        // One cloud on the selected ray even before the clouds have expanded.
        // For an even count the extra tube alternates flanks between salvos.
        internal static void ScreenArc(FieldSize size,Vector2 origin,Vector2 at,int count,int spent,List<Vector2> points)
        {
            points.Clear();
            var delta=Vector2.ClampMagnitude(at-origin,SmokeRange);
            float distance=delta.magnitude;
            float step=Mathf.Min(110f/(count-1),2*Mathf.Rad2Deg*BattleMath.Asin(2.75f/Mathf.Max(distance,2.75f)));
            int middle=(count-spent)/2;
            for (int i=0;i<count;i++)
            {
                var offset=i==middle ? delta : Person.Rotate(delta,(i-middle)*step)*distance;
                points.Add(size.Clamp(origin+offset,.01f));
            }
        }

        internal string SmokePreview(Group unit,Vector2 at,List<Vector2> landings)
        {
            landings.Clear();
            if (unit==null || unit.Side!=Viewer || !unit.HasReports) return "Select a unit";
            var refusal=SmokeOrder(unit,at,false);
            if (refusal!=null) return refusal;
            if (unit.Stats.Human) landings.Add(at);
            else
            {
                ref readonly var report=ref unit.Reports[0];
                var spec=VehicleLibrary.For(unit.Stats,unit.Equipment);
                ScreenArc(Map.Size,report.Position,at,spec.SmokeTubes.Length,report.Crew.SmokeSpent,landings);
            }
            return null;
        }

        // A hit supplies a direction, never the identity or location of an unseen attacker. Nobody presses the button on the same
        // instant he sees the flash, but whoever watches a missile come has his thumb on it.
        void ScreenThreat(Person hull,Vector2 bearing,bool warning=false,bool missile=false)
        {
            if (hull.Team.Vehicle is not { SmokeBanks: >0 } || !warning && hull.Injuries+1>=hull.Team.Durability) return;
            var axis=hull.ScreenAxis;
            var direction=bearing.normalized;
            if (Vector2.Dot(direction,axis)<.5f) direction=axis;
            var point=hull.Position+direction*ThreatScreenRange;
            if (Map.Size.Inside(point)) Screen(hull,point,automatic:true,react:missile ? 0 : Laws.ReactionTicks);
        }

        internal static bool UnderScreen(Vector2 position,List<Vector2> points)
        {
            foreach (var point in points)
                if ((position-point).sqrMagnitude<SmokeCloud.MaxRadius*SmokeCloud.MaxRadius) return true;
            return false;
        }

        string Screen(Person hull,Vector2 at,Group preview=null,bool automatic=false,int react=0)
        {
            var team=hull.Team;
            if (team.Vehicle is not { SmokeBanks: >0 } spec) return "No smoke launchers";
            bool apply=preview==null;
            if (!apply && !preview.HasReports) return "The crew can't do this now";
            var info=apply ? default : preview.Reports[0];
            if (apply ? !hull.Mobile || hull.CrewLost || team.Wiped || team.Isolated || team.Safe : !info.CanReport)
                return "The crew can't do this now";
            var crew=apply ? hull.Crew : info.Crew;
            if (crew.SmokeSpent>=spec.SmokeBanks) return "Smoke empty. Stop near supplies to refill";
            if (Ticks<crew.NextSmoke) return "Smoke launchers recovering";
            var delta=at-(apply ? hull.Position : info.Position);
            if (delta.sqrMagnitude<36 || delta.sqrMagnitude>SmokeRange*SmokeRange) return "Choose ground 6–24 m from the vehicle";
            if (Vector2.Dot(delta.normalized,apply ? hull.ScreenAxis : info.ScreenFacing)<.5f)
                return HullSmoke(team.Role) ? "Choose ground ahead of the hull" : "Choose ground ahead of the turret";
            if (ScreenConflict(team,at) is string conflict) return conflict;
            if (!apply) return null;
            SmokeThrows.Add((hull,new Grenade(default,at.World(0),team.Side,Ticks,throwerKey:hull.Key,automaticScreen:automatic,react:react)));
            return null;
        }

        void FireScreen(int index,Person hull,in Grenade order)
        {
            var spec=hull.Team.Vehicle;
            var plates=spec.Plates;
            var axis=hull.ScreenAxis;
            var pivot=hull.Position+hull.Facing*plates.Pivot.x+Vector2.Perpendicular(hull.Facing)*plates.Pivot.y;
            var bed=hull.PhysicalBed(Map);
            int spent=hull.Crew.SmokeSpent;
            ScreenArc(Map.Size,hull.Position,order.Landing.Ground(),spec.SmokeTubes.Length,spent,screenPoints);
            var salvo=new Grenade[screenPoints.Count];
            int left=(screenPoints.Count+1-spent)/2;
            for (int i=0;i<screenPoints.Count;i++)
            {
                // Interleave the mouths so an odd row spends its spare on opposite sides.
                bool port=i<left;
                int tube=port ? 2*i+spent : 2*(i-left)+1-spent;
                var offset=spec.SmokeTubes[tube];
                if (port) offset.z=-offset.z;
                var mouth=(port ? plates.SmokeL : plates.SmokeR)+offset;
                var point=pivot+axis*mouth.x+Vector2.Perpendicular(axis)*mouth.z;
                float y=bed.Height+Vector2.Dot(bed.Slope,point-hull.Position)+mouth.y;
                var at=screenPoints[i];
                var from=point.World(y);
                var aim=at.World(Map.CollisionFloor(at)+Grenade.Radius);
                Structure room=null;
                // The charge in a tube is no limit within this range, so each goes the slowest way.
                salvo[i]=Fly(new Grenade(from,aim,order.Side,order.Tick,hull.Key,port ? -tube-1 : tube+1,react:order.Release-order.Tick-Grenade.WindUp),
                    from,Laws.Throw(from,aim,2*Laws.GrenadeThrowSpeed),0,ref room);
                screenPoints[i]=salvo[i].Landing.Ground();
            }
            // Infantry can enter the fan during windup, or an obstacle can shorten a throw.
            if (order.AutomaticScreen)
                foreach (var p in people)
                    if (!Hostile(p.Team.Side,order.Side) && p.Team.Stats.Human && p.Mobile && !p.Inside &&
                        UnderScreen(p.Position,screenPoints))
                    {
                        SmokeThrows.RemoveAt(index);
                        return;
                    }
            hull.Crew.SmokeSpent++;
            hull.Crew.NextSmoke=order.Tick+ScreenDelay;
            hull.Team.NextReport=Mathf.Min(hull.Team.NextReport,Ticks+1);
            Desk(order.Side).LogAt(Ticks,DeskUpdate.Smoke,$"{hull.Team.Call} / Screening",position:order.Landing.Ground(),unit:hull.Team.Id);
            SmokeThrows[index]=(hull,salvo[0]);
            for (int i=1;i<salvo.Length;i++) SmokeThrows.Add((hull,salvo[i]));
        }

        string ScreenConflict(Section team,Vector2 at)
        {
            foreach (var (carrier,round) in SmokeThrows)
            {
                if (carrier.Team==team) return team.Stats.Human ? "Already throwing smoke" : "Smoke launchers recovering";
                if (!Hostile(round.Side,team.Side) && DistanceSquared(round.Landing.Ground(),at)<ScreenOverlap) return "Smoke is already on its way here";
            }
            foreach (var cloud in Map.Smoke)
                if (!Hostile(cloud.Side,team.Side) && DistanceSquared(cloud.Center(Ticks).Ground(),at)<ScreenOverlap)
                    return "There is smoke here already";
            return null;
        }

        internal string SmokeOrder(Group unit,Vector2 at,bool apply)
        {
            if (!Able(unit) || !apply && unit.Side!=Viewer) return "Select a unit";
            if (!Map.Size.Inside(at)) return "Choose ground on the field";
            var team=Team(unit);
            if (!unit.Stats.Human) return Screen(team.Leader,at,apply ? null : unit);
            if (ScreenConflict(team,at) is string conflict) return conflict;

            Person thrower=null;
            float nearest=float.PositiveInfinity;
            bool issued=false;
            foreach (var p in team.People)
            {
                if (p.Kit.Carried!=Special.Smoke) continue;
                issued=true;
                if (!p.SmokeReady(Ticks)) continue;
                float distance=DistanceSquared(p.Position,at);
                if (distance>=nearest) continue;
                nearest=distance;
                thrower=p;
            }
            if (thrower==null) return issued ? UnderFire : "No smoke grenades left";
            if (nearest>SmokeRange*SmokeRange) return Distant;
            if (!apply) return null;

            thrower.BreakBurst(Ticks);
            thrower.ShotFacing=nearest>0 ? (at-thrower.Position).normalized : thrower.Facing;
            thrower.ThrowInterrupted=false;
            // The order stands at once. He throws when he has settled and come round.
            int start=thrower.BeginThrowTurn(Ticks);
            thrower.ThrowUntil=start+Grenade.Gesture;
            SmokeThrows.Add((thrower,new Grenade(DirectPoint(thrower),at.World(0),team.Side,start,throwerKey:thrower.Key)));
            Desk(team.Side).LogAt(Ticks,DeskUpdate.Smoke,$"{team.Call} / Throwing smoke",position:at,unit:team.Id);
            return null;
        }

        void CheckScreens()
        {
            for (int i=0;i<travelling.Count;i++)
            {
                var flight=travelling[i];
                if (flight.shot.Tick!=Ticks-1 || !flight.guided || flight.shot.Launcher?.Air!=true || !flight.target.Airborne) continue;
                if (Helicopters.Warn(flight.target,flight.shooter,flight.shot) is not int flares) continue;
                flight.flares=flares;
                travelling[i]=flight;
            }
            foreach (var flight in travelling)
                if (flight.shot.Tick==Ticks-1 && flight.shot.Weapon==Weapon.Launcher &&
                    flight.target?.Team.Vehicle!=null && flight.shooter!=null && flight.target.Team.Hostile(flight.shooter.Team) &&
                    new Look(flight.target,Ticks).Sees(Map,flight.shooter,false))
                {
                    var target=flight.target;
                    if (target.Airborne && flight.guided)
                    {
                        if (flight.flares==0) Helicopters.BreakAway(target,flight.shot);
                        continue;
                    }
                    ScreenThreat(target,flight.shot.Muzzle.Ground()-target.Position,warning:flight.guided,missile:flight.guided);
                    // A guided round is on its way: too late to fire first. After any other the crew has until the next one.
                    target.Meet(flight.shooter,Ticks,flight.guided ? 0 : flight.shooter.ATWeapon?.ReloadTicks ?? 0);
                }
        }

        internal readonly SmokeFlights Canisters;
        internal sealed class SmokeFlights
        {
            [LanLocal("Owning battle")] readonly Skirmish game;
            internal SmokeFlights(Skirmish game) => this.game=game;
            internal readonly List<(Person carrier,Grenade round)> Rounds=new();

            internal void Step()
            {
                game.CheckScreens();
                for (int i=Rounds.Count-1;i>=0;--i)
                {
                    var (p,round)=Rounds[i];
                    if (!p.Team.Stats.Human && game.Ticks<=round.Release)
                    {
                        if (!p.Mobile || p.Team.Wiped || p.CrewLost) { Rounds.RemoveAt(i); continue; }
                        if (game.Ticks<round.Release) continue;
                        game.FireScreen(i,p,round);
                        continue;
                    }
                    else if (game.Ticks<=round.Release)
                    {
                        if (!p.WindUpSmoke(game.Ticks,round.Release))
                        {
                            game.Desk(round.Side).LogAt(game.Ticks,DeskUpdate.Interrupted,$"{p.Team.Call} / Smoke throw interrupted",unit:p.Team.Id);
                            Rounds.RemoveAt(i);
                            continue;
                        }
                        if (game.Ticks<round.Release) continue;
                        // Trace from the moving hand at release. A preview must never probe unseen hulls.
                        var delta=Vector2.ClampMagnitude(round.Landing.Ground()-p.Position,SmokeRange);
                        var at=p.Position+delta;
                        var aim=at.World(game.Map.CollisionFloor(at)+Grenade.Radius);
                        round=game.Throw(p,aim,null,out _,start:round.Tick);
                        Rounds[i]=(p,round);
                    }
                    // The canister vents on landing. Its jet overlaps the first half-second of expansion.
                    if (game.Ticks==round.Lands) game.Map.AddSmoke(round.Landing,game.Ticks,round.Side,round.SmokeTube);
                    if (game.Ticks>=round.Explosion) Rounds.RemoveAt(i);
                }
            }

            internal void State(ref LanHash h)
            {
                h.Add(game.live.Count);
                foreach (var (round,_,_,_) in game.live)
                {
                    h.Add(round.ThrowerKey); h.Add(round.Release); h.Add(round.Lands); h.Add(round.Landing);
                }
                h.Add(Rounds.Count);
                foreach (var (_,round) in Rounds)
                {
                    h.Add(round.Side); h.Add(round.ThrowerKey); h.Add(round.Tick); h.Add(round.Landing);
                    if (round.AutomaticScreen) h.Add(true);
                    if (round.SmokeTube!=0) { h.Add(round.SmokeTube); h.Add(round.From); }
                }
                // Leaving the original post interrupts a throw before release.
                foreach (var (actor,release,atPost) in game.windups)
                {
                    h.Add(actor.Key); h.Add(release); h.Add(atPost);
                }
                // A canister vents on first contact, even if it rolls to the same endpoint.
                foreach (var (_,round) in Rounds) h.Add(round.Lands);
            }
        }
    }
}
