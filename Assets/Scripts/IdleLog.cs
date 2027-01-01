using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Siltline
{
    // Every 30 seconds of battle one line in the play log: how many of the player's own units stand about, and why.
    // The roster marks the same ones. It only reads what the battle shows, so no battle and no network state can depend on it.
    internal sealed class IdleLog
    {
        const int Every=30*Production.TicksPerSecond;
        readonly Dictionary<Section,Standing> units=new();
        Skirmish game;
        int look, line;

        // What this unit leaves undone, once it has stood long enough to count. Null for one that doesn't.
        internal string Undone(Section s) => game!=null && units.TryGetValue(s,out var standing) && standing.Stands(game.Ticks) ? standing.Undone : null;

        internal void Step(Skirmish now,float speed)
        {
            if (now!=game)
            {
                units.Clear();
                game=now;
                (look,line)=(now?.Ticks ?? 0,(now?.Ticks ?? 0)+Every);
            }
            if (game==null || game.Winner!=0 || game.Ticks<look) return;
            look=game.Ticks+Standing.Every;
            bool due=game.Ticks>=line;
            int all=0, free=0, unordered=0, watching=0, idle=0, shotAt=0, since=int.MaxValue;
            string longest=null;
            foreach (var s in game.Teams(game.Viewer))
            {
                var unit=game.Desk(s.Side).Units[s.Id];
                if (!units.TryGetValue(s,out var standing)) units[s]=standing=new Standing();
                bool stands=standing.Idle(game,s,unit);
                if (!due || s.Wiped || s.Stats.Attached) continue;
                all++;
                if (!Standing.Counts(s,unit)) continue;
                free++;
                if (unit.Issued==0) unordered++;
                if (System.Array.Exists(s.People,p=>p.Mobile && p.UnderFire(game.Ticks))) shotAt++;
                if (unit.DescribeActivity(out _).StartsWith("Watching",System.StringComparison.Ordinal)) watching++;
                if (!stands) continue;
                idle++;
                if (standing.Since>=since) continue;
                since=standing.Since;
                longest=$", longest {unit.Call} for {(game.Ticks-since)/Production.TicksPerSecond} s: {standing.Why}";
            }
            if (!due) return;
            line=game.Ticks+Every;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,"Standing at {0:F0} s: {1} units, {2} armed and free, of them {3} without an order, {4} watching, {5} idle{6}, {7} under fire, {8}x",
                game.Seconds,all,free,unordered,watching,idle,longest,shotAt,speed));
        }
    }
}
