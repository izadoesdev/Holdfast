using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Position, mobile strength and observers at one instant. A vehicle counts as one.
    internal readonly struct Trace
    {
        internal readonly Vector2 At;
        internal readonly byte Fit, Known;

        internal Trace(Vector2 at,int fit,int known) => (At,Fit,Known)=(at,(byte)fit,(byte)known);
        internal bool KnownTo(int side) => (Known>>MatchRules.IndexOf(side)&1)!=0;
    }

    internal sealed partial class Section
    {
        [LanLocal("Debrief only")] internal readonly List<Trace> Traces=new();
    }

    public sealed partial class Skirmish
    {
        internal const int TraceTicks=2*Production.TicksPerSecond;

        internal bool TraceAt(Section team,float tick,out Trace trace) => History.At(team,tick,out trace);

        [LanLocal("Debrief only")] internal readonly BattleTraces History;
        internal sealed class BattleTraces
        {
            readonly Skirmish game;
            internal BattleTraces(Skirmish game) => this.game=game;

            internal void Step()
            {
                foreach (var roster in game.rosters)
                    foreach (var team in roster)
                        if ((game.Ticks+team.Id)%TraceTicks==0) team.Traces.Add(TraceOf(team));
            }

            Trace TraceOf(Section team)
            {
                int fit=0,known=0;
                if (team.Isolated) return default;
                foreach (var p in team.People) if (p.Mobile) ++fit;
                if (fit==0) return default;
                for (int army=0;army<game.sides.Length;army++)
                    if (game.sides[army].Side!=team.Side && OnMapOf(game.desks[army],team)) known|=1<<army;
                return new Trace(team.Position,fit,known);
            }

            bool OnMapOf(CommandPost desk,Section team)
            {
                foreach (var p in team.People)
                    if (p.Mobile && desk.Contacts.TryGetValue(p.Key,out var seen) && seen.CloseTo(p.Position,game.Ticks)) return true;
                return false;
            }

            internal bool At(Section team,float tick,out Trace trace)
            {
                trace=default;
                if (game.Winner==0) return false;
                // Offset each team by its sampling phase.
                var traces=team.Traces;
                float since=(tick-game.Ticks+(game.Ticks+team.Id)%TraceTicks)/TraceTicks+traces.Count-1;
                int entry=Mathf.Min(Mathf.FloorToInt(since),traces.Count-1);
                if (entry<0 || (trace=traces[entry]).Fit==0) return false;
                if (entry+1<traces.Count && traces[entry+1] is { Fit:>0 } next)
                    trace=new Trace(Vector2.Lerp(trace.At,next.At,since-entry),trace.Fit,trace.Known);
                return true;
            }
        }
    }
}
