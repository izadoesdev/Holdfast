using System;
using System.Text;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class BalanceChecks
    {
        const int Trials=10, Seconds=90, Distance=42;

        // Idle defenders should see pressure at West Wells during the first pickup: a squad that was sent there comes
        // in on foot, and an operation follows before the pickup closes.
        internal static string Pacing()
        {
            var results=new StringBuilder();
            foreach (Faction rival in Enum.GetValues(typeof(Faction)))
            {
                var rules=new MatchRules(BattleMode.Holdout,minutes:5,thornFaction:rival);
                var game=new Skirmish(Vale.Load(),rules,17);
                int first=-1;
                while (game.Winner==0 && game.EvacuationRun==1 && (first<0 || game.Resident.Operations.Count==0))
                {
                    game.Tick();
                    foreach (var team in game.Sections(-1))
                        if (first<0 && team.Stats.Human && team.Leader.Mobile && game.Wells.Contains(team.Position) &&
                            team.Accepted.Kind is Intent.Move or Intent.Garrison && game.Wells.Contains(team.Destination))
                            first=game.Ticks;
                }
                if (first<0) throw new InvalidOperationException($"{rival} sent nobody into West Wells during the first pickup");
                if (game.Resident.Operations.Count==0)
                    throw new InvalidOperationException($"{rival} opened no operation during the first pickup");
                results.Append($" {rival} first attackers entered West Wells at {first*Skirmish.Step:F1}s, first operation at "+
                    $"{game.Resident.Operations[0].Start*Skirmish.Step:F1}s.");
            }
            return results.ToString();
        }

        // Trials differ only in their dice. A battery fights for the army that fields it.
        static Skirmish Trial(Vale flat,int trial,Role? battery=null)
        {
            var game=battery is Role gun ? new Skirmish(flat,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Profile.BatteryFaction(gun))) :
                new Skirmish(flat);
            game.StageEncounter(trial*1021);
            return game;
        }

        internal static string Run(Vale vale)
        {
            var flat=CheckTerrain.Flat(vale.Id);
            var report=new StringBuilder($"Balance {Trials} trials/row, gap={Distance}, {Seconds}s + flight, p50/p90 ticks (NA=unreached)");
            foreach (var (role,opponent) in new[]{
                (Role.Tank,Role.Tank),(Role.AntiArmor,Role.Tank),(Role.IFV,Role.Tank),
                (Role.Line,Role.Line),(Role.Tank,Role.Line)})
            foreach (int side in new[]{1,-1})
            {
                bool shell=role==Role.Tank && opponent==Role.Line;
                string label=$"{role}{(shell ? " shell" : "")} side={side} vs {opponent}";
                int shots=0,hits=0,dry=0,unresolved=0,bursts=0,harmless=0;
                var first=new int[Trials];
                var down=new int[Trials];
                for (int i=0;i<Trials;i++)
                {
                    var game=Trial(flat,i);
                    // Stay outside both starting garrisons' fields of fire.
                    var source=game.StageCheck(side,role,Spot(side));
                    var target=game.StageCheck(-side,opponent,Spot(side,Distance));
                    // Silent people can still get out of the way, a crew of a launch and a squad of a tank. The fixed target has a Hold order.
                    target.Accepted.Kind=Intent.Hold;
                    foreach (var p in target.People) CheckStage.Silence(p);
                    // That row times the tank's shell. Its machine guns would cover for a weak one.
                    if (shell) CheckStage.Silence(source.Leader,main:false);
                    void Fault(string reason) => throw new InvalidOperationException(
                        $"Balance {label} trial={i} tick={game.Ticks} at {source.Position} vs {target.Position}: {reason}");
                    if (Mathf.Abs(Vector2.Distance(source.Position,target.Position)-Distance)>1)
                        Fault("staging gap changed");

                    var start=target.Position;
                    int cutoff=Seconds*Production.TicksPerSecond, lastImpact=0;
                    first[i]=down[i]=int.MaxValue;
                    // What one miss in a million of this tick's bullets would exceed.
                    float widest=0;
                    game.SmallArmsSample+=(_,pattern,_)=>widest=Mathf.Max(widest,pattern.Miss(1-1e-6f,0).magnitude);
                    while (game.Ticks<cutoff || game.Ticks<lastImpact)
                    {
                        if (game.Winner!=0) Fault("battle ended early");
                        widest=0;
                        game.Tick();
                        if (opponent==Role.Tank && (target.Position-start).sqrMagnitude>1)
                            Fault("fixed target moved");
                        if (game.AllGrenades.Count!=0 || target.Surrendered || target.Safe)
                            Fault("unexpected grenade or target withdrawal");
                        // The company's own picture hides where a round landed on someone it can't see.
                        foreach (var shot in game.AllShots)
                        {
                            // Hit records direct contact at launch. Count the
                            // effect of HE, including misses, on its landing tick.
                            if (opponent==Role.Line && shot.BlastRound && shot.LandingTick==game.Ticks)
                            {
                                ++bursts;
                                if (!Array.Exists(target.People,p=>p.InjuryTick==game.Ticks)) ++harmless;
                            }
                            if (shot.Tick!=game.Ticks) continue;
                            // A shell or rocket at a tank may not fall short of it by more than that limit. A bullet flies on over
                            // or into the ground, so its own spread says how far from the tank it may pass.
                            bool missed=opponent==Role.Tank && shot.Strike is Strike.Ground or Strike.Pass;
                            bool aimed=missed && Laws.Small(shot.Weapon) ? Gap(game,target.Leader,shot)<=widest :
                                missed && shot.Strike==Strike.Ground ? Near(target,shot.Impact) : Toward(target,shot);
                            bool ours=side==1 ? shot.Shooter==source.Id : Array.Exists(source.People,p=>p.Key==shot.Shooter);
                            if (shot.Side!=side || !ours || !Near(source,shot.Muzzle) || !aimed)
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
                            foreach (var p in source.People) CheckStage.Silence(p);
                    }
                    if (first[i]==int.MaxValue) Fault("no first shot");
                    if (down[i]==int.MaxValue)
                    {
                        unresolved++;
                        if (source.Stats.StoresFor(source.Equipment)>0 && Array.TrueForAll(source.People,
                            p=>(role==Role.AntiArmor && !p.Launcher) || p.Rounds()==0)) dry++;
                    }
                }
                report.Append($" | {label} shots={shots} hits={hits} first={Times(first)} down={Times(down)} unresolved={unresolved} dry={dry}");
                if (bursts>0) report.Append($" HE without injury={harmless}/{bursts}");
                // Nobody in the open at this range should outlast a tank's gun. The rows above are sorted by now.
                if (bursts>0 && down[(Trials-1)/2]>22*Production.TicksPerSecond)
                    throw new InvalidOperationException($"{label} needs too long: {report}");
            }
            return report.AppendLine().Append(BlastCover(flat)).ToString();
        }

        // A first round digs the hole that the next one has to reach into. One soldier lies on its floor, or on
        // the floor of a trench, while a tank round bursts on the open ground beside them.
        static string BlastCover(Vale flat)
        {
            var report=new StringBuilder($"Soldiers hurt below ground by one tank round, out of {2*Trials}:");
            foreach (var (trench,gap,least,most) in new[]{(false,2f,Trials,2*Trials),(false,9f,0,1),(true,3f,0,Trials/2)})
            {
                int hurt=0;
                for (int trial=0;trial<2*Trials;trial++)
                {
                    var game=Trial(flat,trial);
                    var at=Spot(1);
                    if (trench) game.Map.Excavate(at-Vector2.up*6,at+Vector2.up*6);
                    else game.Crater(at.World(game.Map.CollisionFloor(at)),BlastCharge.Tank);
                    var soldier=game.StageCheck(-1,Role.Line,at).Leader;
                    soldier.Position=soldier.Goal=soldier.Previous=at;
                    game.Tick();
                    soldier.Stance=Stance.Prone;
                    game.Detonate(soldier.Position+Vector2.right*gap,BlastCharge.Tank);
                    if (soldier.Health!=Condition.Fit) ++hurt;
                }
                report.Append($" {(trench?"trench":"shell hole")} at {gap}m {hurt}");
                if (hurt<least || hurt>most) throw new InvalidOperationException(report.ToString());
            }
            return report.ToString();
        }

        // Same starting ground and roll stream. Let each slot pick a target
        // and fire for itself, with no commander ordering a new destination.
        // Nobody opens fire past the farthest weapon in the team.
        internal static string InfantryContact(Vale vale)
        {
            var flat=CheckTerrain.Flat(vale.Id);
            var log=new StringBuilder("Infantry contact, 5 seconds per case, first shot in ticks, zero means silent");
            foreach (var role in new[]{Role.Line,Role.Guard,Role.AntiArmor,Role.Sniper,Role.Medic,Role.Drone,Role.Mortar,
                Role.Engineer,Role.Scout})
            foreach (int gap in new[]{5,30,65,120,145,185})
            foreach (var mode in new[]{"front","rear","exchange","hold"})
            {
                var game=Trial(flat,0);
                var team=game.StageCheck(1,role,Spot(1));
                var other=game.StageCheck(-1,Role.Line,Spot(1,gap));
                if (mode=="rear") foreach (var p in team.People) p.Facing=Vector2.left;
                team.HoldFire=mode=="hold";
                other.HoldFire=mode=="front" || mode=="rear";
                float reach=0;
                foreach (var p in team.People) reach=Mathf.Max(reach,Person.RangeAgainstInfantry(p.Member.Sidearm.Family,p.Gunner));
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
                    other.HoldFire && gap>reach && rounds>0)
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

        static (int rounds,int received,int stopped,int people,int lost,int downed) CoverFight(
            Vale flat,int side,Role role,Role foe,string cover,float gap,int trial)
        {
            var game=Trial(flat,trial);
            // Cycle through the same 60 bank positions on both sides, keeping the longer series on the map.
            int across=trial%60*3;
            var at=Spot(side,0,across);
            if (cover=="trench") for (int i=-6;i<6;i++) game.Map.Excavate(at+Vector2.up*i,at+Vector2.up*(i+1),side);
            if (cover=="sandbags") game.Map.Fence(Works.Sandbags,at+new Vector2(side*.8f,-6),at+new Vector2(side*.8f,6));
            var team=game.StageCheck(side,role,at);
            var other=game.StageCheck(-side,foe,Spot(side,gap,across));
            foreach (var p in team.People) p.Position=p.Goal=p.Previous=at+Vector2.up*(1.45f*(p.Slot-(team.People.Length-1)*.5f));
            int rounds=0,received=0,stopped=0;
            for (int tick=0;tick<30*Production.TicksPerSecond;tick++)
            {
                game.Tick();
                foreach (var shot in game.AllShots)
                {
                    if (shot.Tick!=game.Ticks) continue;
                    if (shot.Side!=side) { ++received; continue; }
                    ++rounds;
                    if ((shot.Impact-shot.Muzzle).sqrMagnitude<9) ++stopped;
                }
            }
            return (rounds,received,stopped,team.People.Length,Array.FindAll(team.People,p=>!p.Mobile).Length,
                Array.FindAll(other.People,p=>!p.Mobile).Length);
        }

        internal static string OwnCover(Vale vale)
        {
            var flat=CheckTerrain.Flat(vale.Id);
            var report=new StringBuilder("Behind their own cover against a squad in the open, 30 seconds:");
            // Equal rifles must win from cover. The marksmen still lose in the open up close.
            foreach (var (role,foe,cover,gap) in new[]{(Role.Line,Role.Line,"trench",30),(Role.Line,Role.Line,"sandbags",30),
                (Role.Sniper,Role.Guard,"no cover",42)})
            {
                int rounds=0,stopped=0,people=0,lost=0,downed=0;
                for (int trial=0;trial<Trials;trial++)
                foreach (int side in new[]{1,-1})
                {
                    var fight=CoverFight(flat,side,role,foe,cover,gap,trial);
                    rounds+=fight.rounds;
                    stopped+=fight.stopped;
                    people+=fight.people;
                    lost+=fight.lost;
                    downed+=fight.downed;
                }
                report.Append($" {role} v {foe} {cover} {gap}m fired {rounds}, stopped by their own cover {stopped}, lost {lost}/{people}, put down {downed}.");
                if (cover=="no cover" ? lost*2<people : stopped*100>rounds || downed==0 || lost*4>downed)
                    throw new InvalidOperationException(report.ToString());
            }

            // At 120 m a marksman can fire cleanly for many starts without putting anyone down.
            foreach (int side in new[]{1,-1})
                report.Append(PairedCover(flat,side,Role.Sniper,Role.Guard,64));
            return report.ToString();
        }

        // The gun crew rarely loses anyone, so each seat needs a longer series.
        internal static string GunCover(Vale vale,int side) =>
            PairedCover(CheckTerrain.Flat(vale.Id),side,Role.Guard,Role.Sniper,181);

        // ShotPath screens incoming fire without catching the squad's own rounds. Change only the bags.
        static string PairedCover(Vale flat,int side,Role role,Role foe,int starts)
        {
            int rounds=0,received=0,stopped=0,downed=0;
            string report=Margin($"{role} side {side} at 120m, saved",starts,trial=>
            {
                var bags=CoverFight(flat,side,role,foe,"sandbags",120,trial);
                var open=CoverFight(flat,side,role,foe,"no cover",120,trial);
                if (bags.rounds==0) throw new InvalidOperationException($"{role} side {side} trial {trial} never fired");
                rounds+=bags.rounds;
                // A crew that is quick enough ends some fights before anything comes back. Those count as nobody saved.
                received+=bags.received;
                stopped+=bags.stopped;
                downed+=bags.downed;
                return open.lost-bags.lost;
            });
            report+=$" stopped {stopped}/{rounds}, put down {downed}.";
            if (received==0 || stopped*100>rounds || downed==0) throw new InvalidOperationException(report);
            return report;
        }

        internal static string LongRangeCover(Vale vale)
        {
            var flat=CheckTerrain.Flat(vale.Id);
            // Laws.Variance gives the scoped rifle its advantage at the machine gun's range limit.
            // The four-to-one exchange is one observation per mirrored start, including return fire. The number of starts was
            // settled before anybody looked at the result. A farm plays the parts side by side.
            const int parts=32, each=50;
            double sum=0,squares=0;
            int sent=0,received=0,blocked=0,played=0;
            for (int part=0;part<parts;part++)
            {
                var got=LongRangeStarts(flat,each,part);
                sum+=got.sum;
                squares+=got.squares;
                sent+=got.sent;
                received+=got.received;
                blocked+=got.blocked;
                if (got.sent>0) ++played;
            }
            // A process that plays one part for the others has no verdict of its own.
            if (played==1) return $"one part of {parts}";
            string tally=$" stopped {blocked}/{sent}, received {received}.";
            string report=Margin($"Marksmen at {Person.GunRange}m, down minus four times lost",parts*each,sum,squares,tally);
            if (received==0 || blocked*100>sent) throw new InvalidOperationException(report);
            return report;
        }

        static (int sum,int squares,int sent,int received,int blocked) LongRangeStarts(Vale flat,int starts,int seed)
        {
            (int sum,int squares,int sent,int received,int blocked) all=default;
            for (int trial=seed*starts;trial<(seed+1)*starts;trial++)
            {
                int margin=0;
                foreach (int side in new[]{1,-1})
                {
                    var fight=CoverFight(flat,side,Role.Sniper,Role.Guard,"sandbags",Person.GunRange,trial);
                    all.sent+=fight.rounds;
                    all.received+=fight.received;
                    all.blocked+=fight.stopped;
                    margin+=fight.downed-4*fight.lost;
                }
                all.sum+=margin;
                all.squares+=margin*margin;
            }
            return all;
        }

        static string Margin(string label,int starts,Func<int,int> sample)
        {
            double sum=0,squares=0;
            for (int trial=0;trial<starts;trial++)
            {
                int value=sample(trial);
                sum+=value;
                squares+=value*value;
            }
            return Margin(label,starts,sum,squares);
        }

        static string Margin(string label,int starts,double sum,double squares,string tally="")
        {
            double mean=sum/starts, error=Math.Sqrt(Math.Max(0,squares/starts-mean*mean)/(starts-1));
            string report=$" {label} {mean:F3} ± {error:F3} over {starts} starts."+tally;
            if (mean<=3*error) throw new InvalidOperationException(report);
            return report;
        }

        static void FireDiscipline(Vale flat)
        {
            var game=Trial(flat,0);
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
            float fallback=observer.TargetScore(shooter,2500,tick);
            if (fallback==float.MaxValue || observer.TargetScore(first,2500,tick)>=fallback)
                throw new InvalidOperationException("The marked target must come first and its attacker remain a fallback");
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
                var game=Trial(flat,trial);
                var team=game.StageCheck(side,Role.Line,Spot(side));
                var observer=team.Leader;
                foreach (var p in team.People) p.NextRound=CheckStage.Never;
                var first=game.StageCheck(-side,Role.Line,Spot(side,40,30*flank));
                first.HoldFire=true;
                game.AdvanceTicks(Production.TicksPerSecond);
                var post=Spot(side,4*gap/5,-3*gap/5*flank);
                // Somebody still on his way down can lose the contact for one look, and one who is still walking to his place has his
                // back to the other bearing.
                game.AdvanceUntil(2*Production.TicksPerSecond,()=>observer.Target?.Team==first &&
                    new Look(observer,game.Ticks).Sees(game.Map,post,observer.Team.Stats.Eye));
                var second=game.StageCheck(-side,Role.Line,post);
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
                    foreach (var p in second.People) if (p!=shooter) p.NextRound=CheckStage.Never;
                    second.DirectFire(game.Ticks,new Sighting(observer,game.Ticks,shooter.ReportName));
                }
                else second.HoldFire=true;
                if (!observer.Mobile) { ++down; continue; }
                // Nominal ranges are between squad centres. Compare the two actual contacts at the opener.
                float held=(current.Aperture-observer.Aperture).sqrMagnitude;
                float fresh=(shooter.Aperture-observer.Aperture).sqrMagnitude;
                if (observer.TargetScore(shooter,fresh,game.Ticks)<observer.TargetScore(current,held,game.Ticks)) ++prefers;
                if (trial==0) geometry+=$" side{side}={Mathf.Sqrt(held):F2}/{Mathf.Sqrt(fresh):F2}m";
                // Allow the search for either contact, then two seconds to fire and time to settle.
                const int secondTicks=Production.TicksPerSecond;
                int Search(Person eye,Person target) =>
                    Mathf.Max(secondTicks,Laws.SearchTicks(eye,target,target.Aperture-eye.Aperture,game.Ticks));
                int answer=Mathf.Max(Search(observer,current),Search(observer,shooter))+2*secondTicks+observer.ProneAimTicks;
                if (!continuing) observer.NextRound=game.Ticks+secondTicks;
                int remaining=answer+(continuing ? Search(shooter,observer)+2*secondTicks : 0);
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
                                remaining=answer;
                            }
                            continue;
                        }
                        if (shot.Side!=side || shot.Slot!=observer.Slot || !Near(team,shot.Muzzle))
                            throw new InvalidOperationException("Unrelated shot during rifle response");
                        if (Toward(first,shot)) ++stayed;
                        else if (Toward(second,shot))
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
            var flat=CheckTerrain.Flat(vale.Id);
            var report=new StringBuilder($"Open ground, {2*Trials} mirrored trials per row, 30s, win/trade/loss/unresolved");
            // Each army pays its own national price, and every row is fought from both sides.
            var armies=new Skirmish(flat);
            string Price(Role role,int count)
            {
                int ours=count*armies.Company.UnitCost(role), theirs=count*armies.Rival.UnitCost(role);
                return ours==theirs ? $"{ours}" : $"{ours}|{theirs}";
            }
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
                    var game=Trial(flat,trial);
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
                report.AppendLine().Append($"{n} {role} {Price(role,n)}/{n*unit.Personnel} vs {foe} {Price(foe,1)}/{enemy.Personnel} at {gap}m {(pair?"crossfire":cross?"side":"front")}: {wins}/{trades}/{losses}/{unresolved}, fired {exchanges}, down {ownDown}/{enemyDown}");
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
            var flat=CheckTerrain.Flat(vale.Id);
            var report=new StringBuilder($"Salt Market, 320 m (TOS-1A 160 m), one unobserved salvo, {2*Trials} trials per row");
            foreach (var battery in Profile.Batteries)
            foreach (bool trench in new[]{false,true})
            {
                var role=battery.Family;
                int held=0,relief=0,bothLost=0,fit=0,outerFit=0;
                for (int trial=0;trial<Trials;trial++)
                foreach (int direction in new[]{1,-1})
                {
                    var game=Trial(flat,trial,role);
                    var town=game.Towns[2];
                    int block=trial%Town.BlockCount;
                    var target=town.BlockCenter(block);
                    var gun=game.StageCheck(1,role,target+Vector2.right*((role==Role.TOS1A ? 160 : 320)*direction));
                    if (trench) game.Map.Excavate(target-MarketAxis*9,target+MarketAxis*9);
                    var center=MarketLine(game,target);
                    var flank=MarketLine(game,town.OuterPost(block));
                    game.AdvanceTicks(4);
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
            return report.AppendLine().Append(BatteryRoles(flat)).AppendLine().Append(Registration(flat)).ToString();
        }

        // Every battery needs a job it does better than the other three. One salvo each, on the same six squads.
        static string BatteryRoles(Vale flat)
        {
            var crossing=new Vector2[]{new(-16,-20),new(16,-20),new(-8,0),new(8,0),new(-16,20),new(16,20)};
            var road=new Vector2[]{new(0,-40),new(0,-24),new(0,-8),new(0,8),new(0,24),new(0,40)};
            var report=new StringBuilder($"Hurt by one salvo at 320 m, out of {Trials*36}, round a crossing / along a road / dug in");
            (int open,int road,int dug) Salvo(Role role)
            {
                int Hurt(Vector2[] layout,bool trench)
                {
                    int hurt=0;
                    for (int trial=0;trial<Trials;trial++)
                    {
                        var game=Trial(flat,trial,role);
                        var town=game.Towns[2];
                        var gun=game.StageCheck(1,role,town.Center+Vector2.right*(trial%2==0 ? 320 : -320));
                        var squads=Array.ConvertAll(layout,offset=>game.StageCheck(-1,Role.Line,town.Center+offset));
                        for (int i=0;i<squads.Length;i++)
                        {
                            squads[i].HoldFire=true;
                            if (!trench) continue;
                            var at=town.Center+layout[i];
                            game.Map.Excavate(at-Vector2.up*5,at+Vector2.up*5);
                            foreach (var p in squads[i].People) p.Position=p.Goal=p.Previous=at+Vector2.up*(1.5f*p.Slot-3.75f);
                        }
                        game.AdvanceTicks(4);
                        Bombard(game,town,1,(gun,town.Center));
                        foreach (var squad in squads) hurt+=Array.FindAll(squad.People,p=>p.Health!=Condition.Fit).Length;
                    }
                    return hurt;
                }
                var result=(Hurt(crossing,false),Hurt(road,false),Hurt(crossing,true));
                report.Append($" | {role} {result.Item1}/{result.Item2}/{result.Item3}");
                return result;
            }
            var badger=Salvo(Role.Badger);
            var sokol=Salvo(Role.Sokol);
            var branik=Salvo(Role.Branik);
            var katyusha=Salvo(Role.Katyusha);
            static float PerStore(Role role,int hurt) => (float)hurt/(Profile.Roster[(int)role].MissionRounds*Profile.Roster[(int)role].RoundCost);
            if (katyusha.open*4<5*Math.Max(sokol.open,Math.Max(badger.open,branik.open)) || katyusha.dug*3>katyusha.open)
                throw new InvalidOperationException($"Sixteen rockets have to saturate open ground and waste themselves on trenches: {report}");
            if (branik.road<=badger.road || branik.road<=sokol.road)
                throw new InvalidOperationException($"Two rocket pairs across a road have to beat a gun's salvo there: {report}");
            if (sokol.open*4<=badger.open*3)
                throw new InvalidOperationException($"Three 122 mm shells cannot do less than three 81 mm bombs: {report}");
            if (PerStore(Role.Badger,badger.open)<=Mathf.Max(PerStore(Role.Sokol,sokol.open),
                Mathf.Max(PerStore(Role.Branik,branik.open),PerStore(Role.Katyusha,katyusha.open))))
                throw new InvalidOperationException($"The light carrier has to make the most of its stores: {report}");
            return report.ToString();
        }

        // Watched from the air, a gun's second salvo on the same mark uses what the first one taught its crew.
        static string Registration(Vale flat)
        {
            var report=new StringBuilder($"Mean miss of a watched gun's first and second salvo over {Trials} trials");
            foreach (var role in new[]{Role.Badger,Role.Sokol})
            {
                var miss=new float[2];
                int rounds=Profile.Roster[(int)role].MissionRounds;
                for (int trial=0;trial<Trials;trial++)
                {
                    var game=Trial(flat,trial,role);
                    var mark=game.Towns[2].Center;
                    var gun=game.StageCheck(1,role,mark+Vector2.right*320);
                    var group=game.Groups[gun.Id];
                    for (int ordered=0,landed=0;landed<2*rounds;)
                    {
                        if (game.Ticks>3*Minute) throw new InvalidOperationException($"{role} landed {landed} of {2*rounds} rounds");
                        // Order the second salvo as soon as the gun falls silent, with the last rounds still in the air.
                        if (ordered<2 && game.Ticks>=4 && gun.Mission==null && !gun.SendingMission(group))
                        {
                            if (game.FireMission(group,mark) is string error) throw new InvalidOperationException($"{role}: {error}");
                            ++ordered;
                        }
                        game.Company.Air=new Sortie { Station=mark,End=game.Ticks+Sortie.Duration };
                        game.Tick();
                        foreach (var shell in game.Shells)
                            if (shell.Explosion==game.Ticks) miss[landed++/rounds]+=Vector2.Distance(shell.Landing.Ground(),mark);
                    }
                }
                float before=miss[0]/(Trials*rounds), after=miss[1]/(Trials*rounds);
                report.Append($" | {role} {before:F1} m, {after:F1} m");
                if (after>.7f*before) throw new InvalidOperationException($"{role} forgot its spotter's correction: {report}");
            }
            return report.ToString();
        }

        // Equal defenders and identical aim points. Wait out the claim grace
        // after the last impact so empty flags can't count as a successful hold.
        internal static string BatteryPressure(Vale vale)
        {
            const int second=Production.TicksPerSecond;
            var flat=CheckTerrain.Flat(vale.Id);
            var report=new StringBuilder($"Salt Market, three salvos 15 s apart, four rifle squads, {2*Town.BlockCount} trials per row");
            foreach (var battery in Profile.Batteries)
            foreach (bool spread in new[]{false,true})
            {
                var role=battery.Family;
                int held=0,denied=0;
                for (int block=0;block<Town.BlockCount;block++)
                foreach (int direction in new[]{1,-1})
                {
                    var game=Trial(flat,block,role);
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
                        var gun=game.StageCheck(1,role,town.Center+new Vector2((role==Role.TOS1A ? 160 : 320)*direction,15*(i-1)));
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
            var flat=CheckTerrain.Flat(vale.Id);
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
        static Vector2 Spot(int side,float ahead=0,int across=0) =>
            new(FieldSize.Standard.Width/2+.5f+side*(ahead-50),FieldSize.Standard.Height/2+.5f+side*across);

        static Skirmish Encounter(Vale flat,int trial,int side,out Person observer)
        {
            var game=Trial(flat,trial);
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
                observer.HoldShots();
                foreach (int offset in new[]{-10,10})
                    game.StageCheck(-side,Role.AFV,Spot(side,90,offset)).Leader.HoldShots();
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
                hull.HoldShots();
                // Shots at men climbing out beside it would count as shots at the hull.
                hull.Team.CrewOut=true;
                game.StageCheck(-side,Role.Line,Spot(side,80,60));
                ulong hash=14695981039346656037;
                void Mix(int value) => hash=unchecked((hash^(uint)value)*1099511628211);
                int after=0,pending=0;
                for (int t=0;t<Minute;t++)
                {
                    // CombatStep chooses all shots before applying this tick's impacts.
                    bool mobile=hull.Mobile;
                    int remaining=hull.Team.Durability-hull.Injuries;
                    game.Tick();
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
                            if (!mobile) ++after;
                            else if (remaining<=0) ++pending;
                        }
                        if (shot.LandingTick>=game.Ticks) remaining-=shot.ArmorDamage;
                    }
                }
                if (after!=0) throw new InvalidOperationException($"Targeting side={side} trial={i} fired {after} rounds at a disabled vehicle");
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

        // Whom a round was meant for. A low miss lands short: follow its bearing on. A high one flies far past and
        // has to cross the squad on its way. The lateral limit is the same as for a hit.
        static bool Toward(Section team,in Shot shot)
        {
            if (shot.Hit || shot.Strike is not (Strike.Pass or Strike.Ground)) return Near(team,shot.Impact);
            Vector2 from=shot.Muzzle.Ground(), end=shot.Impact.Ground();
            if (shot.Strike==Strike.Ground) end=from+(end-from).normalized*1000;
            return Near(team,Battlefield.NearestOnLine(team.Position,from,end).World(0));
        }

        // How far from the point aimed at a bullet's line passes a hull.
        static float Gap(Skirmish game,Person hull,in Shot shot)
        {
            var aim=hull.Position.World(hull.SightGround(game.Map,hull.Position)+Skirmish.AimHeight(game.Map,hull,game.Ticks,out _));
            var along=(shot.Impact-shot.Muzzle).normalized;
            float reach=(hull.Position-shot.Muzzle.Ground()).magnitude/Mathf.Max(.001f,along.Ground().magnitude);
            return (shot.Muzzle+along*reach-aim).magnitude;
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
