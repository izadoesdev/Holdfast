using System;
using UnityEngine;

namespace Siltline
{
    // A unit that is fit and free, has something to do in reach, and neither moves, fires, works nor tells the player why not.
    // The user gates and the play log both read it here, twice a second. It only reads.
    internal sealed class Standing
    {
        internal const int Every=Production.TicksPerSecond/2;
        // Long enough to look round, aim and call for help.
        const int Patience=15*Production.TicksPerSecond;
        static readonly string[] onTheWay={ "Moving","Running","Crawling" };

        // Since when it has stood there, and what it says and leaves undone.
        internal int Since { get; private set; } = -1;
        string said;
        internal Vector2 Post { get; private set; }
        internal string Why { get; private set; }
        internal string Undone { get; private set; }
        internal bool Stands(int now) => Since>=0 && now-Since>=Patience;

        internal static bool Counts(Section s,Group unit) => !s.Stats.Attached && s.Party<0 && !s.Wiped && !s.Safe && !s.Isolated && s.Riding==null &&
            s.Leader.Mobile && !s.Leader.Crew.Disabled && !unit.Holding && s.Stats.DirectRange>0;

        // True once it has stood for longer than it takes to look round. `sky`: aircraft count as something to do too.
        internal bool Idle(Skirmish game,Section s,Group unit,bool sky=false)
        {
            int now=game.Ticks;
            if (!Counts(s,unit) || !Silent(s,unit,now,out string says) || Job(game,s,sky) is not string job) { Since=-1; return false; }
            // The line is put together once for each reason, not twice a second.
            if (Undone!=job || said!=says) (Undone,said,Why)=(job,says,says+", "+job);
            if (Since<0 || (s.Position-Post).sqrMagnitude>4) (Since,Post)=(now,s.Position);
            return Stands(now);
        }

        static bool Silent(Section s,Group unit,int now,out string says)
        {
            says=null;
            foreach (var p in s.People)
                if (p.FireUntil>now-3*Production.TicksPerSecond || p.Mobile && (p.Velocity.magnitude>.3f || p.InAction(now) || p.Pinned || p.UnderFire(now) ||
                    p.Duty is Duty.Working or Duty.Assisting or Duty.Carrying or Duty.Loading)) return false;
            // What it says is a reason unless it names no cause, or a journey it isn't making.
            string text=says=unit.DescribeActivity(out _);
            return text is "Idle" or "Held up" or "In contact" or "Contact, out of reach" ||
                Array.Exists(onTheWay,way=>text.StartsWith(way,StringComparison.Ordinal));
        }

        // Something to do right here: somebody it was told of within its range whom it could hurt, comrades under fire
        // as near as that, or a town around it with streets that aren't theirs yet.
        static string Job(Skirmish game,Section s,bool sky)
        {
            int now=game.Ticks;
            float reach=s.Leader.Range*s.Leader.Range;
            var desk=game.Desk(s.Side);
            foreach (var seen in desk.Contacts.Values)
                if (seen.Located(now) && (sky || !seen.Airborne) && !desk.Surrendered(seen.Key) && (seen.Position-s.Position).sqrMagnitude<reach &&
                    Array.Exists(s.People,p=>p.Mobile && p.Ammo>0 && p.DirectWeapon(seen.Vehicle,seen.Vehicle?.OpenSeats.Length>0,seen.Airborne))) return "enemy";
            foreach (var mate in game.Sections(s.Side))
                if (mate!=s && !mate.Safe && (mate.Position-s.Position).sqrMagnitude<reach && Array.Exists(mate.People,p=>p.Mobile && p.UnderFire(now)))
                    return "comrades under fire";
            if (s.Stats.CanCapture)
                foreach (var town in game.Towns)
                    if (town.Contains(s.Position))
                        for (int b=0;b<Town.BlockCount;b++)
                            if (town.Block(b).Owner!=s.Side) return "open streets";
            return null;
        }
    }
}
