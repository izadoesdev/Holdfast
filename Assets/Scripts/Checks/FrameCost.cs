#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Timing=Siltline.Timings.Part;
using Profiler=UnityEngine.Profiling.Profiler;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static IEnumerator FrameCost()
        {
            const int seed=6101, tries=6;
            bool timed=Timings.On;
            using var counter=AllocationCheck.TryCreateForPlayer();
            try
            {
                yield return Deploy(District.Foundry);
                void StartBattle(MatchRules rules,int luck=seed)
                {
                    FieldGame.ReplaySeed=luck;
                    field.Restart(rules);
                    FieldGame.ReplaySeed=null;
                }

                Timings.On=true;
                StartBattle(new MatchRules(BattleMode.TownControl));
                yield return Measure("opening");

                var game=field.Game;
                var town=game.StageWorst(24);
                foreach (int side in new[]{1,-1})
                    for (int i=0;i<22;i++)
                        game.StageCheck(side,i%3==0 ? Role.Tank : Role.IFV,
                            town+new Vector2(-side*(68+9*(i%4)),(i/4-2.5f)*16));
                rig.Frame(town,140);
                yield return Measure("town");
                field.Act(Action.All);
                Require(field.Selection.Count>1 ? null : "No company to select");
                yield return Measure("selected");
                yield return Measure("sweep",true);

                Timings.On=false;
                const int late=45*60*Production.TicksPerSecond;
                // Four armies can settle it before then. The next luck is asked, and the log says how long each match took.
                for (int luck=seed;;luck++)
                {
                    StartBattle(new MatchRules(BattleMode.Conquest,teamCount:4,aiMask:14),luck);
                    game=field.Game;
                    game.EnableDuel();
                    if (!field.Paused) field.Act(Action.Pause);
                    while (game.Ticks<late && game.Winner==0)
                    {
                        game.Tick();
                        if (game.Ticks%1200==0) yield return null;
                    }
                    Debug.Log($"FRAME four-army match {luck}: {(game.Winner==0 ? "undecided" : "decided")} after {game.Seconds/60:F1} minutes");
                    if (game.Winner==0) break;
                    if (luck==seed+tries-1) throw new InvalidOperationException($"{tries} four-army matches in a row were decided within 45 minutes");
                }
                Timings.On=true;
                field.SetPhase(game.Seconds);
                rig.Frame(game.Map.Size.Center,rig.Widest);
                field.Act(Action.Pause);
                yield return null;
                // The own headquarters may have fallen by then. The battle asks first and stands still, and who stays goes on watching it.
                if (field.Menu==Panel.Eliminated) field.Act(Action.Back);
                yield return Measure("four45");
            }
            finally
            {
                Timings.On=timed;
                FieldGame.ReplaySeed=null;
            }

            IEnumerator Measure(string name,bool sweep=false)
            {
                const int frames=360;
                var game=field.Game;
                var peak=new double[(int)Timing.Counters+1];
                var costs=new Timings.Distribution[peak.Length];
                for (int i=0;i<costs.Length;i++) costs[i]=new Timings.Distribution();
                var from=game.Own.Yard;
                var to=game.Foe.Yard;
                if (sweep) rig.Frame(from,260);
                // Update closes the previous frame. Keep the first draw apart from steady play.
                yield return null;
                yield return null;
                double first=Timings.Last(Timing.View);
                for (int i=0;i<120;i++) yield return null;
                int tick=game.Ticks, gc=GC.CollectionCount(0);
                long heap=Profiler.GetMonoUsedSizeLong();
                long? events=0;
                void Record()
                {
                    bool worst=Timings.Last(Timing.View)>peak[(int)Timing.View];
                    for (var p=Timing.View;p<=Timing.Counters;p++)
                    {
                        costs[(int)p].Record(Timings.LastNanoseconds(p));
                        if (worst) peak[(int)p]=Timings.Last(p);
                    }
                }
                for (int i=0;i<frames;i++)
                {
                    if (sweep) rig.Frame(Vector2.Lerp(from,to,i/(float)frames),260);
                    counter?.Start();
                    yield return null;
                    events+=counter?.StopFrame();
                    if (i>0) Record();
                }
                long change=Profiler.GetMonoUsedSizeLong()-heap;
                int collections=GC.CollectionCount(0)-gc;
                int end=game.Ticks;
                ulong hash=game.StateHash();
                yield return null;
                Record();
                Require(costs[(int)Timing.View].Count==frames && peak[(int)Timing.View]>0 && end>tick &&
                    game.Winner==0 ? null : $"{name} lost timing samples or stopped at tick {game.Ticks}");
                int people=game.People.Count(p=>p.Team.Stats.Human);
                Debug.Log($"FRAME {name} ticks={tick}..{end} soldiers={people} vehicles={game.People.Count-people} "+
                    $"selected={field.Selection.Count} first_ms={first:F3} collections={collections} net_heap_bytes={change} "+
                    $"gc_events_{frames}_frames={events?.ToString() ?? "unavailable"} hash={hash:X16}");
                var report=new System.Text.StringBuilder($"FRAME {name} mean/p99/max/at-view-peak ms");
                for (var p=Timing.View;p<=Timing.Counters;p++)
                {
                    var d=costs[(int)p];
                    if (d.Max>0) report.Append($" {p} {d.Mean:F3}/{d.Percentile(.99):F2}/{d.Max:F2}/{peak[(int)p]:F3}");
                }
                Debug.Log(report.ToString());
            }
        }
    }
}
#endif
