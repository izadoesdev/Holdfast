using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    // -check Duel. Only the observer reads both sides. No measurements are
    // exposed to the commanders or used to change subsequent orders.
    static class DuelChecks
    {
        sealed class Track
        {
            internal int Serial, Start, Pressed=-1000;
            internal Vector2 Origin;
        }

        sealed class Ledger
        {
            readonly List<Track> tracks=new();
            readonly Dictionary<Site,int> captures=new();
            readonly HashSet<int> casualties=new();
            public int Orders, Started, Delay, Idle, Contact=-1, Falls, Pressed, Taken, Held;
            public int Checkpoints;

            internal void Observe(Skirmish game,int side,CommandPost reports,Force opponent)
            {
                int now=game.Ticks;
                if (Contact<0 && reports.Contacts.Count>0) Contact=now;
                var teams=game.Sections(side);
                while (tracks.Count<teams.Count) tracks.Add(new Track());
                foreach (var s in teams)
                {
                    if (!s.Stats.Human) continue;
                    var t=tracks[s.Id];
                    foreach (var member in s.People)
                    {
                        if (member.Health is Condition.Unable or Condition.Dead) casualties.Add(member.Key);
                        if (member.Mobile && member.UnderFire(now)) t.Pressed=now;
                    }
                    if (s.Party>=0 || s.Wiped || s.Safe) continue;
                    var g=reports.Units[s.Id];
                    var p=s.Leader;
                    if (t.Start!=0 && s.LastOrder==t.Serial && p.Walking && (p.Position-t.Origin).sqrMagnitude>=.25f)
                    {
                        Delay+=now-t.Start;
                        Started++;
                        t.Start=0;
                    }
                    if (g.Issued!=t.Serial)
                    {
                        t.Serial=g.Issued;
                        t.Start=0;
                        if (g.Task=="Fall back")
                        {
                            Falls++;
                            if (now-t.Pressed<=100) Pressed++;
                        }
                        if ((g.Destination-p.Position).sqrMagnitude>4 && g.Target<0 && s.Work==null)
                        {
                            Orders++;
                            t.Start=now;
                            t.Origin=p.Position;
                        }
                    }
                    // An available but unassigned line group, not a sentry,
                    // engineer, patient, garrison or squad awaiting radio.
                    if (s.Role is not (Role.Line or Role.Guard) || reports.KnownBases.Count==0 ||
                        s.Work!=null || s.Garrison!=null || g.Pending || !g.Ready || g.Busy ||
                        g.Task is "Hold the line" or "Hold the crossroads" or "Defend the base" ||
                        !p.Mobile || p.Duty!=Duty.Waiting || p.Walking || now-t.Pressed<=100) continue;
                    Idle++;
                }
                if (now%20!=0) return;
                foreach (var site in opponent.Sites)
                {
                    if (!site.Lost) { captures.Remove(site); continue; }
                    if (!captures.TryGetValue(site,out int at)) { captures.Add(site,now); Taken++; }
                    else if (now-at==600) Held++;
                }
            }

            public string Summary(Ledger other) =>
                $"starts={Started}/{Orders} latencyTicks={Delay} idleTicks={Idle} contactTick={Contact} "+
                $"exchange={other.casualties.Count}/{casualties.Count} taken={Taken} held30s={Held} checkpoints={Checkpoints} pressure={Pressed}/{Falls}";
        }

        public static string Run()
        {
            var vale=Vale.Load();
            foreach (int seed in new[]{17,43,89,137,317,911})
            {
                // Perturb opening resources symmetrically. Fixed seed and
                // draw order; no global RNG or dependence on wall time.
                var random=new System.Random(seed);
                int supplies=random.Next(0,121), staff=random.Next(0,13);
                var game=new Skirmish(vale);
                game.EnableDuel();
                foreach (var force in new[]{game.Company,game.Rival})
                {
                    force.Supplies+=supplies;
                    force.Personnel+=staff;
                }
                var west=new Ledger();
                var east=new Ledger();
                // 20 Hz simulation at 4x: 80 steps per virtual second.
                for (int second=0;second<300 && game.Winner==0;second++)
                for (int i=0;i<80 && game.Winner==0;i++)
                {
                    game.Tick();
                    west.Observe(game,1,game.Headquarters,game.Rival);
                    east.Observe(game,-1,game.ResidentDesk,game.Company);
                }
                if (west.Orders==0 || east.Orders==0)
                    throw new InvalidOperationException($"Inactive commander in duel {seed}");
                west.Checkpoints=game.CompanyCheckpoints;
                east.Checkpoints=game.Resident.Secured;
                Debug.Log($"DUEL {seed} west {west.Summary(east)}");
                Debug.Log($"DUEL {seed} east {east.Summary(west)} ticks={game.Ticks} hash={game.StateHash():X16}");
            }
            return "6 seeded games, both sides, 20 simulated minutes or victory";
        }
    }
}
