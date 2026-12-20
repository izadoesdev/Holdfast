using System;
using System.Text;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class BalanceChecks
    {
        const int Trials=10, Seconds=90, Distance=42;

        // Idle defenders should see pressure at West Wells during the first pickup.
        internal static string Pacing()
        {
            var results=new StringBuilder();
            foreach (Faction rival in Enum.GetValues(typeof(Faction)))
            {
                var rules=new MatchRules(BattleMode.Holdout,minutes:5,thornFaction:rival);
                var game=new Skirmish(Vale.Load(),rules,17);
                int first=-1;
                while (game.Winner==0 && game.EvacuationRun==1 && first<0)
                {
                    game.Tick();
                    foreach (var team in game.Sections(-1))
                        if (team.Stats.Human && team.Leader.Mobile && game.Wells.Contains(team.Position))
                            first=game.Ticks;
                }
                if (first<0 || game.Resident.Operations.Count==0)
                    throw new InvalidOperationException($"{rival} first pickup went unopposed at West Wells");
                results.Append($" {rival} first attackers entered West Wells at {first*Skirmish.Step:F1}s.");
            }
            return results.ToString();
        }

        static Vale Flat(Vale vale)
        {
            var flat=Vale.Load(vale.Id);
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            return flat;
        }

        internal static string Run(Vale vale)
        {
            var flat=Flat(vale);
            var report=new StringBuilder($"Balance {Trials} trials/row, gap={Distance}, {Seconds}s + flight, p50/p90 ticks (NA=unreached)");
            foreach (var (role,opponent) in new[]{
                (Role.Tank,Role.Tank),(Role.AntiArmor,Role.Tank),(Role.IFV,Role.Tank),
                (Role.Line,Role.Line),(Role.Tank,Role.Line)})
            foreach (int side in new[]{1,-1})
            {
                string label=$"{role} side={side} vs {opponent}";
                int shots=0,hits=0,dry=0,unresolved=0,bursts=0,harmless=0;
                var first=new int[Trials];
                var down=new int[Trials];
                for (int i=0;i<Trials;i++)
                {
                    var game=new Skirmish(flat);
                    game.StageEncounter(i*1021);
                    // Stay outside both starting garrisons' fields of fire.
                    var source=game.StageCheck(side,role,Spot(side));
                    var target=game.StageCheck(-side,opponent,Spot(side,Distance));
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
                            // Hit records direct contact at launch. Count the
                            // effect of HE, including misses, on its landing tick.
                            if (opponent==Role.Line && shot.BlastRound && shot.LandingTick==game.Ticks)
                            {
                                ++bursts;
                                if (!Array.Exists(target.People,p=>p.InjuryTick==game.Ticks)) ++harmless;
                            }
                            if (shot.Tick!=game.Ticks) continue;
                            if (shot.Side!=side || !Near(source,shot.Muzzle) || !Near(target,shot.Impact))
                                Fault($"unrelated shot or return fire from side {shot.Side} at {shot.Muzzle} to {shot.Impact}");
                            first[i]=Math.Min(first[i],game.Ticks);
                            shots++;
                            if (shot.Hit) hits++;
                            if (shot.Travelling)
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
                if (bursts>0) report.Append($" HE without injury={harmless}/{bursts}");
            }
            return report.ToString();
        }

        // Same starting ground and roll stream. Let each slot pick a target
        // and fire for itself, with no commander ordering a new destination.
        internal static string InfantryContact(Vale vale)
        {
            var flat=Flat(vale);
            var log=new StringBuilder("Infantry contact, 5 seconds per case, first shot in ticks, zero means silent");
            foreach (var role in new[]{Role.Line,Role.Guard,Role.AntiArmor,Role.Sniper,Role.Medic,Role.Drone,Role.Mortar,
                Role.Engineer,Role.Scout})
            foreach (int gap in new[]{5,30,65,120,145,185})
            foreach (var mode in new[]{"front","rear","exchange","hold"})
            {
                var game=new Skirmish(flat);
                game.StageEncounter(0);
                var team=game.StageCheck(1,role,Spot(1));
                var other=game.StageCheck(-1,Role.Line,Spot(1,gap));
                if (mode=="rear") foreach (var p in team.People) p.Facing=Vector2.left;
                team.HoldFire=mode=="hold";
                other.HoldFire=mode=="front" || mode=="rear";
                int first=0,rounds=0,returnFire=0,shooters=0,pinned=0;
                for (int tick=1;tick<=5*Production.TicksPerSecond;tick++)
                {
                    game.Tick();
                    foreach (var p in team.People)
                        if (p.Pinned) pinned|=1<<p.Slot;
                    foreach (var shot in game.AllShots)
                    {
                        if (shot.Tick!=game.Ticks) continue;
                        if (shot.Side<0) { ++returnFire; continue; }
                        if (shot.Shooter!=team.Id || shot.Slot<0 || shot.Weapon==Weapon.Launcher)
                            throw new InvalidOperationException($"Unexpected shooter or launcher against infantry in {role} {gap} {mode}");
                        if (first==0) first=tick;
                        shooters|=1<<shot.Slot;
                        ++rounds;
                    }
                }
                if (mode=="hold" && rounds!=0 || other.HoldFire && returnFire!=0 ||
                    mode=="front" && role is Role.Line or Role.Engineer or Role.Scout && gap<=30 && rounds==0 ||
                    mode=="front" && role==Role.Scout && gap>=65 && rounds>0)
                    throw new InvalidOperationException($"Fire control in {role} {gap} {mode}, sent {rounds}, received {returnFire}");
                int mobile=Array.FindAll(team.People,p=>p.Mobile).Length;
                log.AppendLine().Append($"CONTACT {role} {gap} {mode} first={first} slots={shooters} rounds={rounds} opposing={returnFire} pinned={pinned} mobile={mobile}");
            }
            foreach (int gap in new[]{30,50,60,90})
            {
                log.AppendLine().Append(ReturnFire(flat,gap,false));
                log.AppendLine().Append(ReturnFire(flat,gap,true));
                if (gap is 50 or 60) log.AppendLine().Append(ReturnFire(flat,gap,true,continuing:true));
            }
            // Reverse the bearings separately from the army to expose a formation advantage.
            foreach (int gap in new[]{50,60})
            {
                log.AppendLine().Append(ReturnFire(flat,gap,false,reverse:true));
                log.AppendLine().Append(ReturnFire(flat,gap,true,reverse:true));
                log.AppendLine().Append(ReturnFire(flat,gap,true,continuing:true,reverse:true));
            }
            FireDiscipline(flat);
            return log.ToString();
        }

        static void FireDiscipline(Vale flat)
        {
            var game=new Skirmish(flat);
            game.StageEncounter(0);
            var team=game.StageCheck(1,Role.Line,Spot(1));
            var observer=team.Leader;
            var first=game.StageCheck(-1,Role.Line,Spot(1,40,30)).Leader;
            var shooter=game.StageCheck(-1,Role.Line,Spot(1,40,-30)).Leader;
            const int tick=20;
            observer.Facing=Vector2.right;
            observer.Acquire(first,tick);
            bool PrefersShooter(int now) =>
                observer.TargetScore(shooter,(shooter.Position-observer.Position).sqrMagnitude,now) <
                observer.TargetScore(first,(first.Position-observer.Position).sqrMagnitude,now);
            if (PrefersShooter(tick)) throw new InvalidOperationException("Silent contact stole settled aim");
            observer.NoticeFire(game.Map,shooter,tick);
            if (!PrefersShooter(tick) || shooter.Threatens(team.People[1],tick) ||
                PrefersShooter(tick+Person.ContactMemory))
                throw new InvalidOperationException("Response missed its shooter, spread to a neighbour or outlived the contact");
            // At the same distance two visible attackers pose equal danger regardless of roster order.
            var other=shooter.Team.People[1];
            observer.NoticeFire(game.Map,other,tick);
            if (!other.Threatens(observer,tick) || observer.TargetScore(other,2500,tick)!=observer.TargetScore(shooter,2500,tick))
                throw new InvalidOperationException("Squad fire distribution biased a personal response");
            observer.Burst=1;
            if (PrefersShooter(tick)) throw new InvalidOperationException("New threat interrupted a burst");
            observer.Burst=0;
            team.DirectFire(tick,new Sighting(first,tick,observer.ReportName));
            if (observer.TargetScore(shooter,2500,tick)!=float.MaxValue)
                throw new InvalidOperationException("Retaliation overrode a marked target");
            team.DirectFire(tick,hold:true);
            if (observer.Target!=null || observer.TargetScore(shooter,2500,tick)!=float.MaxValue)
                throw new InvalidOperationException("Retaliation overrode hold fire");
            team.DirectFire(tick);
            int later=tick+Person.ContactMemory;
            game.Map.AddSmoke(Vector2.Lerp(observer.Position,shooter.Position,.5f).World(0),later-48);
            game.Map.AdvanceSmoke(later);
            observer.NoticeFire(game.Map,shooter,later);
            if (new Look(observer,later).Sees(game.Map,shooter) || shooter.Threatens(observer,later))
                throw new InvalidOperationException("An unseen shot renewed a personal threat");
        }

        // Give a rifleman a silent target at 50 m. Add a second section on
        // the other bearing, with or without one opening shot at the rifleman.
        static string ReturnFire(Vale flat,int gap,bool incoming,bool continuing=false,bool reverse=false)
        {
            int stayed=0,switched=0,positive=0,down=0,silent=0,followups=0,changes=0;
            int prefers=0;
            string geometry="";
            int flank=reverse ? -1 : 1;
            foreach (int side in new[]{1,-1})
            for (int trial=0;trial<Trials;trial++)
            {
                var game=new Skirmish(flat);
                game.StageEncounter(trial*1021);
                var team=game.StageCheck(side,Role.Line,Spot(side));
                var observer=team.Leader;
                foreach (var p in team.People) p.NextRound=int.MaxValue;
                var first=game.StageCheck(-side,Role.Line,Spot(side,40,30*flank));
                first.HoldFire=true;
                for (int t=0;t<Production.TicksPerSecond;t++) game.Tick();
                var second=game.StageCheck(-side,Role.Line,Spot(side,4*gap/5,-3*gap/5*flank));
                var shooter=second.Leader;
                if (observer.Target?.Team!=first || !new Look(observer,game.Ticks).Sees(game.Map,shooter))
                    throw new InvalidOperationException($"Missing rifle contact at {gap} m on side {side}");
                var current=observer.Target;
                if (incoming)
                {
                    if (!shooter.SpendRound()) throw new InvalidOperationException("Missing opening round");
                    game.StageShot(shooter,observer);
                }
                if (continuing)
                {
                    // Only this rifleman can follow up. Let the normal aim, burst and reload rules run.
                    foreach (var p in second.People) if (p!=shooter) p.NextRound=int.MaxValue;
                    second.DirectFire(game.Ticks,new Sighting(observer,game.Ticks,shooter.ReportName));
                }
                else second.HoldFire=true;
                if (!observer.Mobile) { ++down; continue; }
                // Nominal ranges are between squad centres. Compare the two actual contacts at the opener.
                float held=(current.Aperture-observer.Aperture).sqrMagnitude;
                float fresh=(shooter.Aperture-observer.Aperture).sqrMagnitude;
                if (observer.TargetScore(shooter,fresh,game.Ticks)<observer.TargetScore(current,held,game.Ticks)) ++prefers;
                if (trial==0) geometry+=$" side{side}={Mathf.Sqrt(held):F2}/{Mathf.Sqrt(fresh):F2}m";
                // At range the next burst can come several seconds later. Give the
                // observer a full second to scan after the shot being measured.
                const int secondTicks=Production.TicksPerSecond;
                if (!continuing) observer.NextRound=game.Ticks+secondTicks;
                int remaining=(continuing ? 6 : 3)*secondTicks;
                bool fired=false, waiting=continuing;
                var previous=first;
                while (remaining-- > 0 && !fired && observer.Mobile)
                {
                    game.Tick();
                    if (observer.Target?.Team is Section picked && picked!=previous)
                    {
                        previous=picked;
                        ++changes;
                    }
                    foreach (var shot in game.AllShots)
                    {
                        if (shot.Tick!=game.Ticks) continue;
                        if (continuing && shot.Side==-side && shot.Slot==shooter.Slot && Near(second,shot.Muzzle))
                        {
                            ++followups;
                            if (waiting)
                            {
                                waiting=false;
                                observer.NextRound=game.Ticks+secondTicks;
                                remaining=3*secondTicks;
                            }
                            continue;
                        }
                        if (shot.Side!=side || shot.Slot!=observer.Slot || !Near(team,shot.Muzzle))
                            throw new InvalidOperationException("Unrelated shot during rifle response");
                        if (Near(first,shot.Impact)) ++stayed;
                        else if (Near(second,shot.Impact))
                        {
                            ++switched;
                            if (side>0) ++positive;
                        }
                        else
                        {
                            var trace=new StringBuilder($"Unattributed rifle response at {gap} m, side {side}, trial {trial}, "+
                                $"tick {game.Ticks}, incoming {incoming}, continued {continuing}, reverse {reverse}, "+
                                $"{shot.Weapon} from {shot.Muzzle} to {shot.Impact}, {shot.Strike}, hit {shot.Hit}, "+
                                $"struck side {shot.StruckSide}, wall {shot.WallId}, aim {observer.ShotFacing}, "+
                                $"target {observer.Target?.Key}, first {first.Position}, second {second.Position}");
                            foreach (var p in team.People) trace.Append($" | own {p.Key} {p.Position} {p.Stance} {p.Health} injury {p.InjuryTick}");
                            throw new InvalidOperationException(trace.ToString());
                        }
                        fired=true;
                    }
                }
                if (waiting && observer.Mobile)
                    throw new InvalidOperationException($"Missing follow-up at {gap} m, side {side}, trial {trial}, target {shooter.Target?.Key}, ready {shooter.NextRound} at {game.Ticks}");
                if (!fired)
                {
                    if (!observer.Mobile) ++down;
                    else ++silent;
                }
            }
            if (continuing && followups==0) throw new InvalidOperationException($"No follow-up rifle fire at {gap} m");
            if (!incoming && (silent!=0 || down!=0 || gap<50 && switched==0))
                throw new InvalidOperationException($"No reliable control at {gap} m, switched {switched}, silent {silent}, down {down}");
            if (gap==50 && incoming && switched==0 || gap==90 && switched!=0)
                throw new InvalidOperationException($"Unexpected response at {gap} m, incoming {incoming}, switched {switched}, preferred {prefers}, stayed {stayed}, down {down}, silent {silent}, changes {changes}, {geometry}");
            string setting=continuing ? $"PRESSURE gap={gap} followups={followups} changes={changes}" :
                $"RESPONSE gap={gap} incoming={incoming}";
            return (reverse ? "REVERSE " : "")+setting+
                $" stayed={stayed} switched={switched} down={down} silent={silent} switchesBySide={positive}/{switched-positive}"+
                $" preferredAtOpen={prefers}"+geometry;
        }

        // Both sides can shoot. Keep trades and timeouts separate from outright wins.
        internal static string Counters(Vale vale)
        {
            var flat=Flat(vale);
            var report=new StringBuilder($"Open ground, {2*Trials} mirrored trials per row, 30s, win/trade/loss/unresolved");
            foreach (var (role,foe,gap,cross) in new[]{
                (Role.AntiArmor,Role.Tank,42,false),(Role.AntiArmor,Role.Tank,42,true),
                (Role.AntiArmor,Role.Tank,70,true),(Role.AntiArmor,Role.IFV,42,false),
                (Role.AntiArmor,Role.IFV,42,true),(Role.AntiArmor,Role.IFV,70,true),
                (Role.Tank,Role.IFV,42,false),(Role.Guard,Role.Line,42,false),
                (Role.Sniper,Role.Guard,42,false),(Role.Sniper,Role.Guard,70,false),
                (Role.Sniper,Role.Guard,120,false),(Role.Line,Role.Sniper,20,false)})
            {
                int wins=0,trades=0,losses=0,unresolved=0,exchanges=0,ownDown=0,enemyDown=0;
                bool pair=cross && foe==Role.Tank;
                for (int trial=0;trial<Trials;trial++)
                foreach (int side in new[]{1,-1})
                {
                    var game=new Skirmish(flat);
                    game.StageEncounter(trial*1021);
                    var team=game.StageCheck(side,role,Spot(side));
                    var target=game.StageCheck(-side,foe,Spot(side,gap));
                    if (cross && !pair) target.Leader.Facing=Vector2.up*side;
                    var flank=pair ? game.StageCheck(side,role,Spot(side,gap,gap)) : null;
                    if (flank!=null)
                        foreach (var p in flank.People) p.Facing=Vector2.down*side;
                    bool fired=false;
                    for (int t=0;t<30*Production.TicksPerSecond;t++)
                    {
                        game.Tick();
                        foreach (var shot in game.Shots)
                            if (shot.Tick==game.Ticks && (Near(team,shot.Muzzle) || Near(target,shot.Muzzle) ||
                                flank!=null && Near(flank,shot.Muzzle))) fired=true;
                    }
                    if (fired) exchanges++;
                    static int Active(Section s) => Array.FindAll(s.People,p=>p.Mobile).Length;
                    int survivors=Active(team)+(flank==null?0:Active(flank));
                    int enemies=Active(target);
                    ownDown+=team.People.Length+(flank?.People.Length ?? 0)-survivors;
                    enemyDown+=target.People.Length-enemies;
                    bool lost=survivors==0;
                    if (enemies==0) { if (lost) trades++; else wins++; }
                    else if (lost) losses++;
                    else unresolved++;
                }
                if (exchanges==0) throw new InvalidOperationException($"No engagement: {role} vs {foe} at {gap} m");
                var unit=Profile.Roster[(int)role];
                var enemy=Profile.Roster[(int)foe];
                int n=pair?2:1;
                report.AppendLine().Append($"{n} {role} {n*unit.Cost}/{n*unit.Personnel} vs {foe} {enemy.Cost}/{enemy.Personnel} at {gap}m {(pair?"crossfire":cross?"side":"front")}: {wins}/{trades}/{losses}/{unresolved}, fired {exchanges}, down {ownDown}/{enemyDown}");
            }
            return report.ToString();
        }

        // Follow the diagonal street so the end of the line stays inside the Bazaar.
        static readonly Vector2 MarketAxis=new Vector2(-1,1).normalized;

        static Section MarketLine(Skirmish game,Vector2 at)
        {
            var squad=game.StageCheck(-1,Role.Line,at);
            for (int i=0;i<squad.People.Length;i++)
            {
                var p=squad.People[i];
                p.Position=p.Goal=p.Previous=at+MarketAxis*((i-2.5f)*1.4f);
            }
            return squad;
        }

        static void Bombard(Skirmish game,Town town,int settleSeconds,params (Section gun,Vector2 target)[] orders)
        {
            const int second=Production.TicksPerSecond, spacing=15*second;
            var first=orders[0].gun;
            int fired=0,last=0,expected=orders.Length*first.Stats.MissionRounds;
            for (int t=0;t<(60+settleSeconds)*second+(orders.Length-1)*spacing;t++)
            {
                if (t%spacing==0 && t/spacing<orders.Length)
                {
                    var (gun,target)=orders[t/spacing];
                    if (game.FireMission(game.Groups[gun.Id],target) is string error)
                        throw new InvalidOperationException($"{gun.Role} at {target}: {error}");
                }
                game.Tick();
                foreach (var shot in game.Shells)
                    if (shot.Tick==game.Ticks && shot.Source==first.Role && shot.Side==first.Side)
                    {
                        ++fired;
                        last=Math.Max(last,shot.Explosion);
                    }
                if (town.Owner==first.Side || town.Scoring==first.Side)
                    throw new InvalidOperationException("Artillery took an unoccupied flag");
                if (fired==expected && game.Ticks>=last+settleSeconds*second) return;
            }
            throw new InvalidOperationException($"{first.Role} bombardment incomplete, {fired}/{expected} fired");
        }

        // Keep terrain flat to isolate the cut. The second squad is in the
        // same block, at its outer rally point. Neither reports for the gun.
        internal static string Batteries(Vale vale)
        {
            var flat=Flat(vale);
            var report=new StringBuilder($"Salt Market, 320 m, one unobserved salvo, {2*Trials} trials per row");
            foreach (var battery in Profile.Batteries)
            foreach (bool trench in new[]{false,true})
            {
                var role=battery.Family;
                var faction=Profile.BatteryFaction(role);
                int held=0,relief=0,bothLost=0,fit=0,outerFit=0;
                for (int trial=0;trial<Trials;trial++)
                foreach (int direction in new[]{1,-1})
                {
                    var game=new Skirmish(flat,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:faction));
                    game.StageEncounter(trial*1021);
                    var town=game.Towns[2];
                    int block=trial%Town.BlockCount;
                    var target=town.BlockCenter(block);
                    var gun=game.StageCheck(1,role,target+Vector2.right*(320*direction));
                    if (trench) game.Map.Excavate(target-MarketAxis*9,target+MarketAxis*9);
                    var center=MarketLine(game,target);
                    var flank=MarketLine(game,town.OuterPost(block));
                    for (int i=0;i<4;i++) game.Tick();
                    int start=Count(center),reserve=Count(flank);
                    if (start!=6 || reserve!=6)
                        throw new InvalidOperationException($"{town.BlockName(block)} defenders at {target} and {town.OuterPost(block)}: {start}/{reserve}");
                    Bombard(game,town,5,(gun,target));
                    int inner=Count(center),outer=Count(flank);
                    fit+=inner;
                    outerFit+=outer;
                    if (inner>=2) ++held;
                    if (outer>=2) ++relief;
                    if (inner<2 && outer<2) ++bothLost;

                    int Count(Section team) => Array.FindAll(team.People,p=>Town.CanHold(p) && town.BlockAt(p.Position)==block).Length;
                }
                report.AppendLine().Append($"{role} {(trench?"trench":"open")}: able to hold center {held}, outer {relief}, both lost {bothLost}, fit {fit}/{outerFit}");
                if (bothLost==2*Trials) throw new InvalidOperationException(report.ToString());
            }
            return report.ToString();
        }

        // Equal defenders and identical aim points. Wait out the claim grace
        // after the last impact so empty flags can't count as a successful hold.
        internal static string BatteryPressure(Vale vale)
        {
            const int second=Production.TicksPerSecond;
            var flat=Flat(vale);
            var report=new StringBuilder($"Salt Market, three salvos 15 s apart, four rifle squads, {2*Town.BlockCount} trials per row");
            foreach (var battery in Profile.Batteries)
            foreach (bool spread in new[]{false,true})
            {
                var role=battery.Family;
                var faction=Profile.BatteryFaction(role);
                int held=0,denied=0;
                for (int block=0;block<Town.BlockCount;block++)
                foreach (int direction in new[]{1,-1})
                {
                    var game=new Skirmish(flat,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:faction));
                    game.StageEncounter(block*1021);
                    var town=game.Towns[2];
                    int next=(block+1)%Town.BlockCount;
                    foreach (int index in new[]{block,next})
                    {
                        var at=town.BlockCenter(index);
                        MarketLine(game,at);
                        MarketLine(game,spread ? town.OuterPost(index) : at+Vector2.Perpendicular(MarketAxis)*2);
                    }
                    var orders=new (Section gun,Vector2 target)[3];
                    for (int i=0;i<orders.Length;i++)
                    {
                        var gun=game.StageCheck(1,role,town.Center+new Vector2(320*direction,15*(i-1)));
                        orders[i]=(gun,town.BlockCenter(i%2==0 ? block : next));
                    }
                    while (game.Ticks<(Town.Seconds+2)*second) game.Tick();
                    if (town.Scoring!=-1 || town.Held(-1)!=2) throw new InvalidOperationException("Two blocks not secured before bombardment");
                    Bombard(game,town,Town.Grace+2,orders);
                    if (town.Held(-1)==2) ++held;
                    if (town.Scoring==0) ++denied;
                }
                report.AppendLine().Append($"{role} {(spread?"spread":"massed")}: held both {held}, scoring denied {denied}");
                if (spread && held==0) throw new InvalidOperationException(report.ToString());
            }
            return report.ToString();
        }

        const int ResponseSeconds=15, Minute=60*Production.TicksPerSecond;

        internal static string Targeting(Vale vale)
        {
            var flat=Flat(vale);
            var report=new StringBuilder($"Targeting {Trials} trials/row, p50/p90 (NA=unreached), switch in ticks within {ResponseSeconds}s of first shot");
            foreach (int side in new[]{1,-1})
            {
                foreach (var role in new[]{Role.Tank,Role.IFV,Role.AFV})
                foreach (int gap in new[]{60,90,(int)VehicleLibrary.AutocannonRange+5})
                    report.AppendLine().Append(Switches(flat,side,role,gap));
                report.AppendLine().Append(Switches(flat,side,Role.AntiArmor,60));
                // Natural acquisition can win the race before a first shot.
                // Force one in-range opener as a control for that case.
                report.AppendLine().Append(Switches(flat,side,Role.IFV,90,immediate:true));
                report.AppendLine().Append(Oscillation(flat,side));
                report.AppendLine().Append(Overcommitment(flat,side));
                report.AppendLine().Append(Fog(flat,side));
            }
            return report.ToString();
        }

        // Mirror the same clear patch about the centre of the map. The line
        // is 100 m away and well separated from every vehicle impact.
        static Vector2 Spot(int side,int ahead=0,int across=0) =>
            new(FieldSize.Standard.Width/2+.5f+side*(ahead-50),FieldSize.Standard.Height/2+.5f+side*across);

        static Skirmish Encounter(Vale flat,int trial,int side,out Person observer)
        {
            var game=new Skirmish(flat);
            game.StageEncounter(trial*1021);
            observer=game.StageCheck(side,Role.IFV,Spot(side)).Leader;
            return game;
        }

        static string Switches(Vale flat,int side,Role role,int gap,bool immediate=false)
        {
            int acquired=0,visible=0,openers=0,scripted=0,early=0,switched=0,fired=0;
            var delay=new int[Trials];
            for (int i=0;i<Trials;i++)
            {
                delay[i]=int.MaxValue;
                var game=Encounter(flat,i,side,out var observer);
                var line=game.StageCheck(-side,Role.Line,Spot(side,80,60));
                // Wait for an active engagement, past the initial staggered scan.
                for (int t=0;t<Production.TicksPerSecond*5 && observer.FireUntil<=game.Ticks;t++) game.Tick();
                if (observer.Target?.Team!=line || observer.FireUntil<=game.Ticks) continue;
                ++acquired;
                var attacker=game.StageCheck(-side,role,Spot(side,gap)).People[0];
                if (new Look(observer,game.Ticks).Sees(game.Map,attacker)) ++visible;
                int first=-1;
                // Include a contact visible just beyond the IFV's reach.
                // Script only the opener when required, never the response.
                if ((immediate || gap>attacker.Range) && attacker.SpendRound())
                {
                    first=game.StageShot(attacker,observer).Tick;
                    ++scripted;
                }
                bool picked=false,answered=false;
                int window=ResponseSeconds*Production.TicksPerSecond;
                int end=game.Ticks+window;
                while (game.Ticks<end && game.Winner==0 && observer.Mobile)
                {
                    game.Tick();
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks) continue;
                        if (first<0 && shot.Side==-side && Near(attacker.Team,shot.Muzzle) && Near(observer.Team,shot.Impact))
                        {
                            first=shot.Tick;
                            end=first+window;
                        }
                        if (shot.Side==side && observer.Target==attacker && Near(observer.Team,shot.Muzzle)) answered=true;
                    }
                    if (observer.Target==attacker)
                    {
                        if (first<0) picked=true;
                        else delay[i]=Math.Min(delay[i],game.Ticks-first);
                    }
                    if (answered && delay[i]!=int.MaxValue) break;
                }
                if (first>=0) ++openers;
                if (picked) ++early;
                if (delay[i]!=int.MaxValue) ++switched;
                if (answered) ++fired;
            }
            return $"IFV side={side} vs {role} gap={gap} acquired={acquired} visible={visible} openers={openers} "+
                $"scripted={scripted} early={early} switched={switched} switch={Times(delay)} fired={fired}";
        }

        static string Oscillation(Vale flat,int side)
        {
            var changes=new int[Trials];
            for (int i=0;i<Trials;i++)
            {
                var game=Encounter(flat,i,side,out var observer);
                // No casualties or return fire to force a legitimate switch.
                observer.NextRound=int.MaxValue;
                foreach (int offset in new[]{-10,10})
                    game.StageCheck(-side,Role.AFV,Spot(side,90,offset)).Leader.NextRound=int.MaxValue;
                Person previous=null;
                for (int t=0;t<Minute;t++)
                {
                    game.Tick();
                    if (observer.Target==null) continue;
                    if (previous!=null && previous!=observer.Target) ++changes[i];
                    previous=observer.Target;
                }
                if (previous==null) changes[i]=int.MaxValue;
            }
            return $"Oscillation side={side} changes/min={Times(changes)}";
        }

        static string Overcommitment(Vale flat,int side)
        {
            var late=new int[Trials];
            var excess=new int[Trials];
            int down=0;
            (ulong hash,int after,int pending,bool down) RunTrial(int i)
            {
                var game=Encounter(flat,i,side,out _);
                foreach (int offset in new[]{-10,10}) game.StageCheck(side,Role.IFV,Spot(side,0,offset));
                var hull=game.StageCheck(-side,Role.AFV,Spot(side,60)).Leader;
                hull.NextRound=int.MaxValue;
                game.StageCheck(-side,Role.Line,Spot(side,80,60));
                ulong hash=14695981039346656037;
                void Mix(int value) => hash=unchecked((hash^(uint)value)*1099511628211);
                int after=0,pending=0;
                for (int t=0;t<Minute;t++)
                {
                    game.Tick();
                    int remaining=Profile.Durability(hull.Team.Role)-hull.Injuries;
                    // Shots are retained in launch order. Only the three IFVs
                    // fire at this hull, each hit worth one. Landings resolve
                    // before new launches, including on the destruction tick.
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick==game.Ticks)
                        {
                            Mix(shot.Tick); Mix(shot.Side); Mix(shot.Shooter); Mix((int)shot.Weapon);
                            Mix(shot.Muzzle.GetHashCode()); Mix(shot.Impact.GetHashCode()); Mix(shot.Hit ? 1 : 0);
                        }
                        if (shot.Side!=side || !Near(hull.Team,shot.Impact)) continue;
                        if (shot.Tick==game.Ticks)
                        {
                            if (!hull.Mobile) ++after;
                            else if (remaining<=0) ++pending;
                        }
                        if (shot.Hit && shot.LandingTick>game.Ticks) --remaining;
                    }
                }
                if (after>1) throw new InvalidOperationException($"Targeting side={side} trial={i} fired {after} rounds at a disabled vehicle");
                return (hash,after,pending,!hull.Mobile);
            }
            for (int i=0;i<Trials;i++)
            {
                var trial=RunTrial(i);
                late[i]=trial.after;
                excess[i]=trial.pending;
                if (trial.down) ++down;
                if (i==0 && RunTrial(i).hash!=trial.hash)
                    throw new InvalidOperationException($"Targeting side={side} trial={i} shot hash changed on replay");
            }
            return $"Overcommitment side={side} down={down} afterDown={Times(late)} lethalInFlight={Times(excess)}";
        }

        static string Fog(Vale flat,int side)
        {
            int hits=0;
            var hidden=new int[Trials];
            var recovery=new int[Trials];
            for (int i=0;i<Trials;i++)
            {
                var game=Encounter(flat,i,side,out var observer);
                var attacker=game.StageCheck(-side,Role.IFV,Spot(side,60)).Leader;
                // Mature smoke blocks both observers at an otherwise usable
                // range. Stage a real travelling hit, then let the smoke clear.
                game.Map.AddSmoke(Spot(side,30).World(0),-48);
                bool inbound=false;
                int clear=-1;
                recovery[i]=int.MaxValue;
                for (int t=0;t<SmokeCloud.Lifetime+Person.ContactInterval;t++)
                {
                    game.Tick();
                    if (!new Look(observer,game.Ticks).Sees(game.Map,attacker))
                    {
                        if (!inbound && t%5==0 && attacker.SpendRound())
                            inbound=game.StageShot(attacker,observer).Hit;
                        if (observer.Target==attacker)
                            throw new InvalidOperationException($"Targeting side={side} trial={i} tick={game.Ticks} selected hidden vehicle");
                        if (observer.DamageTick>=0) ++hidden[i];
                    }
                    else
                    {
                        if (clear<0) clear=game.Ticks;
                        if (observer.Target!=attacker) continue;
                        recovery[i]=game.Ticks-clear;
                        break;
                    }
                }
                if (hidden[i]>0) ++hits;
            }
            return $"Fog side={side} hitHidden={hits} hiddenTicks={Times(hidden)} reacquire={Times(recovery)}";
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
