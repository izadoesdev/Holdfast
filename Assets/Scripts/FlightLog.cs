using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // One line in the play log for each flight of each aircraft: how it flew, what it fired and hit, what hit it and why it
    // broke off. It only reads what the battle shows, once a frame, so no battle and no network state can depend on it.
    internal sealed class FlightLog
    {
        sealed class Flown
        {
            internal string Name;
            internal int Side, Up, Still, Bursts, Rounds, Hits, Missiles, Rockets, Flares, Killed, Wounded, Vehicles;
            internal int LastShot=-1000, Injuries, FlaresSpent, BreakUntil;
            internal float Way, Top;
            internal bool Home, Done;
            internal readonly SortedDictionary<string,int> Taken=new(), Breaks=new();

            internal void Restart()
            {
                Up=Still=Bursts=Rounds=Hits=Missiles=Rockets=Flares=Killed=Wounded=Vehicles=0;
                Way=Top=0;
                Taken.Clear(); Breaks.Clear();
            }

            static string List(SortedDictionary<string,int> counts) =>
                counts.Count==0 ? "none" : string.Join(", ",counts.Select(c=>$"{c.Key} {c.Value}"));

            internal string Line(string end)
            {
                const float hz=Production.TicksPerSecond;
                return string.Format(CultureInfo.InvariantCulture,"Flight: {0}, side {1}, {2}. In the air {3:F0} s, hovering {4:F0} s, moving {5:F0} s, " +
                    "mean {6:F0} m/s, top {7:F0} m/s. Fired {8} bursts ({9} rounds), {10} rockets, {11} missiles, {12} hits. " +
                    "Killed {13}, wounded {14}, vehicles destroyed {15}. Hits taken: {16}. Broke off: {17}. Flares {18}",
                    Name,Side,end,Up/hz,Still/hz,(Up-Still)/hz,Up==0 ? 0 : Way*hz/Up,Top,Bursts,Rounds,Rockets,Missiles,Hits,
                    Killed,Wounded,Vehicles,List(Taken),List(Breaks),Flares);
            }
        }

        readonly Dictionary<Section,Flown> flights=new();
        // What the enemy's aircraft did stays unwritten until the battle is over.
        readonly List<string> later=new();
        Skirmish game;
        int seen, events;

        internal void Step(Skirmish now)
        {
            if (now!=game)
            {
                Close();
                (game,seen,events)=(now,now?.Ticks ?? 0,now?.BattleEvents.Count ?? 0);
            }
            if (game==null || game.Ticks==seen) return;
            foreach (var army in game.Armies)
            foreach (var team in game.Teams(army.Side))
                if (team.Stats.Helicopter) Watch(team);
            Shots();
            for (;events<game.BattleEvents.Count;events++)
            {
                var e=game.BattleEvents[events];
                if (e.Actor.Side==e.Victim.Side) continue;
                foreach (var (team,flight) in flights)
                {
                    if (team.Id!=e.Actor.Unit || team.Side!=e.Actor.Side) continue;
                    if (e.Kind==BattleOutcome.Killed) flight.Killed++;
                    else if (e.Kind==BattleOutcome.Wounded) flight.Wounded++;
                    else if (e.Kind==BattleOutcome.VehicleDestroyed) flight.Vehicles++;
                }
            }
            seen=game.Ticks;
            if (game.Winner!=0) Close();
        }

        void Watch(Section team)
        {
            var pilot=team.Leader;
            var state=pilot.Flight;
            if (state==null) return;
            if (!flights.TryGetValue(team,out var flight))
                flights[team]=flight=new Flown { Name=VehicleLibrary.Reference(team.Vehicle.Build).Call+" "+team.Call,Side=team.Side,Injuries=pilot.Injuries,FlaresSpent=pilot.Crew.FlaresSpent };
            if (flight.Done) return;
            int step=game.Ticks-seen;
            if (pilot.Airborne)
            {
                float speed=pilot.Velocity.magnitude;
                flight.Up+=step;
                if (speed<1) flight.Still+=step;
                flight.Way+=speed*Skirmish.Step*step;
                flight.Top=Mathf.Max(flight.Top,speed);
            }
            bool hit=pilot.Injuries>flight.Injuries;
            if (hit) Count(flight.Taken,pilot.ImpactWeapon.ToString(),pilot.Injuries-flight.Injuries);
            flight.Injuries=pilot.Injuries;
            flight.Flares+=Mathf.Max(0,pilot.Crew.FlaresSpent-flight.FlaresSpent);
            flight.FlaresSpent=pilot.Crew.FlaresSpent;
            // A longer wait behind the same cover is no second time.
            if (state.BreakUntil>game.Ticks && flight.BreakUntil<=seen)
                Count(flight.Breaks,game.AllShots.Exists(s=>s.Weapon==Weapon.Launcher && s.Side!=team.Side && s.LandingTick==state.BreakUntil) ? "missile" :
                    (hit ? "hit by " : "near miss, last hit ")+pilot.ImpactWeapon,1);
            flight.BreakUntil=state.BreakUntil;
            if (!pilot.Mobile || state.Falling)
            {
                End(flight,$"lost to {state.Hit.Weapon?.ToString() ?? state.Hit.Cause.ToString()}");
                flight.Done=true;
            }
            else if (state.Home && !flight.Home)
            {
                End(flight,"goes home");
                flight.Restart();
            }
            flight.Home=state.Home;
        }

        void Shots()
        {
            for (int i=game.AllShots.Count-1;i>=0 && game.AllShots[i].Tick>seen;i--)
            {
                var shot=game.AllShots[i];
                if (shot.Vehicle<0) continue;
                foreach (var (team,flight) in flights)
                {
                    if (flight.Done || shot.Side!=team.Side || shot.Vehicle!=Shot.Handle(team.Leader,game.Viewer)) continue;
                    if (shot.Hit) flight.Hits++;
                    if (shot.Weapon==Weapon.Launcher) flight.Missiles++;
                    else if (shot.Weapon==Weapon.Cannon) flight.Rockets++;
                    else
                    {
                        // Shots of one frame come in from the last to the first.
                        if (Mathf.Abs(shot.Tick-flight.LastShot)>Production.TicksPerSecond/2) flight.Bursts++;
                        flight.LastShot=shot.Tick;
                        flight.Rounds++;
                    }
                }
            }
        }

        static void Count(SortedDictionary<string,int> counts,string what,int more) => counts[what]=counts.GetValueOrDefault(what)+more;

        void End(Flown flight,string end)
        {
            if (flight.Side==game.Viewer) Debug.Log(flight.Line(end));
            else later.Add(flight.Line(end));
        }

        // The battle is over or was left.
        internal void Close()
        {
            if (game==null) return;
            foreach (var flight in flights.Values)
                if (!flight.Done && flight.Up>0) End(flight,"battle over");
            foreach (var line in later) Debug.Log(line);
            flights.Clear();
            later.Clear();
            game=null;
        }
    }
}
