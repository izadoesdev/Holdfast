using System;
using System.Text;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class BalanceChecks
    {
        const int Trials=10, Seconds=90, Distance=42;

        // A short Holdout can end before the normal opening has finished.
        // Leave the player idle and observe when the rival first leaves home.
        internal static string Pacing()
        {
            var results=new StringBuilder();
            var rules=new MatchRules(BattleMode.Holdout,minutes:5);
            foreach (District district in Enum.GetValues(typeof(District)))
            {
                var game=new Skirmish(Vale.Load(district),rules,17);
                int first=-1;
                while (game.Winner==0 && game.Ticks<rules.Deadline)
                {
                    game.Tick();
                    if (first<0 && game.Resident.Operations.Count>0) first=game.Ticks;
                }
                // Allow the second team to arrive. A launch in the final
                // two minutes leaves too little time to reach the far yard.
                if (first<0 || first>rules.Deadline-120*Production.TicksPerSecond)
                    throw new InvalidOperationException($"{district} first Holdout operation at tick {first} of {rules.Deadline}");
                string began=$"{first*Skirmish.Step:F1}s";
                results.Append($" {district} first operation {began}, {game.Resident.Operations.Count} total.");
            }
            return results.ToString();
        }

        internal static string Run(Vale vale)
        {
            var flat=Vale.Load(vale.Id);
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);

            var report=new StringBuilder($"Balance {Trials} trials/row, gap={Distance}, {Seconds}s + flight, p50/p90 ticks (NA=unreached)");
            foreach (var role in new[]{Role.Tank,Role.AntiArmor,Role.IFV,Role.Line})
            foreach (int side in new[]{1,-1})
            {
                var opponent=role==Role.Line ? Role.Line : Role.Tank;
                string label=$"{role} side={side} vs {opponent}";
                int shots=0,hits=0,dry=0,unresolved=0;
                var first=new int[Trials];
                var down=new int[Trials];
                for (int i=0;i<Trials;i++)
                {
                    var game=new Skirmish(flat);
                    game.StageEncounter(i*1021);
                    var left=new Vector2(18.5f,120.5f);
                    var right=left+Vector2.right*Distance;
                    var source=game.StageCheck(side,role,side>0 ? left : right);
                    var target=game.StageCheck(-side,opponent,side>0 ? right : left);
                    foreach (var p in target.People) p.NextRound=int.MaxValue;
                    void Fault(string reason) => throw new InvalidOperationException(
                        $"Balance {label} trial={i} tick={game.Ticks} at {source.Position} vs {target.Position}: {reason}");
                    if (Mathf.Abs(Vector2.Distance(source.Position,target.Position)-Distance)>1)
                        Fault("staging gap changed");

                    var start=target.Position;
                    int cutoff=Seconds*Production.TicksPerSecond, lastImpact=0;
                    first[i]=down[i]=int.MaxValue;
                    while (game.Ticks<cutoff || game.Ticks<lastImpact)
                    {
                        if (game.Winner!=0) Fault("battle ended early");
                        game.Tick();
                        if (opponent==Role.Tank && (target.Position-start).sqrMagnitude>1)
                            Fault("fixed target moved");
                        if (game.AllGrenades.Count!=0 || target.Surrendered || target.Safe)
                            Fault("unexpected grenade or target withdrawal");
                        foreach (var shot in game.Shots)
                        {
                            if (shot.Tick!=game.Ticks) continue;
                            if (shot.Side!=side || !Near(source,shot.Muzzle) || !Near(target,shot.Impact))
                                Fault("unrelated shot or return fire");
                            first[i]=Math.Min(first[i],game.Ticks);
                            shots++;
                            if (shot.Hit) hits++;
                            if (shot.Weapon is Weapon.Cannon or Weapon.Autocannon or Weapon.Launcher)
                                lastImpact=Math.Max(lastImpact,shot.LandingTick);
                        }
                        if (down[i]==int.MaxValue && Array.TrueForAll(target.People,
                            p=>p.Health is Condition.Unable or Condition.Dead))
                        {
                            down[i]=game.Ticks;
                            cutoff=game.Ticks;
                        }
                        // Stop new launches, then finish every pending hit AND miss.
                        if (game.Ticks==cutoff)
                            foreach (var p in source.People) p.NextRound=int.MaxValue;
                    }
                    if (first[i]==int.MaxValue) Fault("no first shot");
                    if (down[i]==int.MaxValue)
                    {
                        unresolved++;
                        if (source.Stats.PersonalStores>0 && Array.TrueForAll(source.People,
                            p=>(role==Role.AntiArmor && !p.Launcher) || p.Ammo==0)) dry++;
                    }
                }
                report.Append($" | {label} shots={shots} hits={hits} first={Times(first)} down={Times(down)} unresolved={unresolved} dry={dry}");
            }
            return report.ToString();
        }

        static bool Near(Section team,Vector3 point)
        {
            foreach (var p in team.People)
                if ((p.Position-point.Ground()).sqrMagnitude<16*16) return true;
            return false;
        }

        // Nearest ranks over all trials. Unfinished fights sort after every down.
        static string Times(int[] ticks)
        {
            Array.Sort(ticks);
            string At(int percent)
            {
                int value=ticks[(ticks.Length*percent+99)/100-1];
                return value==int.MaxValue ? "NA" : value.ToString();
            }
            return At(50)+"/"+At(90);
        }
    }
}
