using System.Linq;
using Siltline.Editor;
using UnityEngine;

namespace Siltline
{
    internal static class FactionChecks
    {
        static void CheckRaidTeams(Vale vale,MatchRules rules)
        {
            const Role role=Role.Specialist;
            var game=new Skirmish(vale,rules);
            foreach (int side in new[]{1,-1,2,-2})
            {
                var f=game.Of(side);
                var price=f.UnitCost(role);
                f.Supplies=price;
                f.Personnel=InfantryKit.RaidSeats;
                if (game.OrderUnit(f,role)!=null ||
                    f.Personnel!=0 || f.Supplies!=0 || f.Queue[0].Seconds!=43)
                    throw new System.InvalidOperationException($"Incorrect raid offer for {f.Faction}");
                game.CancelProduction(0,side);
                if (f.Personnel!=InfantryKit.RaidSeats || f.Supplies!=price || f.Reserved!=0 || game.OrderUnit(f,role)!=null)
                    throw new System.InvalidOperationException($"Cannot cancel and reorder {f.Faction} raiders");
                f.Queue[0].Left=1;
            }
            game.Tick();
            foreach (int side in new[]{1,-1,2,-2})
            {
                var f=game.Of(side);
                var teams=game.Sections(side);
                var team=teams[teams.Count-1];
                if (team.Role!=role || team.People.Length!=InfantryKit.RaidSeats || !team.Stats.CanCapture || !team.CanSuppress ||
                    team.Call!=f.UnitName(team.Stats)+" 01" || team.ChargeSpent ||
                    team.Stats.Name!=team.Stats.NameFor(Faction.Union))
                    throw new System.InvalidOperationException($"Incomplete raid team for {f.Faction}");
                foreach (var p in team.People)
                {
                    if (p.Experience<Profile.Grades[2].xp || p.Ammo<=0 || p.Range<=0 || p.Launcher ||
                        p.BlastAmmo!=team.Stats.ShoulderLoad(f.Faction,p.Slot))
                        throw new System.InvalidOperationException($"Wrong training or gear for {team.Call} seat {p.Slot}");
                    if (Profile.RaidSkin(f.Faction,p.Slot)==null) continue;
                    var drawn=new Motion(p,1,game.Ticks,forView:true).Kit;
                    if (drawn.Load!=(p==team.ChargeCarrier ? FieldLoad.Full : FieldLoad.NoPack) || drawn.Carried!=p.Kit.Carried)
                        throw new System.InvalidOperationException($"Wrong pack or personal item for {team.Call} seat {p.Slot}");
                }
                f.Supplies=f.UnitCost(role);
                f.Personnel=InfantryKit.RaidSeats;
                if (game.OrderUnit(f,role)!=null)
                    throw new System.InvalidOperationException($"First team blocked a second order for {f.Faction}");
            }
        }

        // Throws on the first broken rule, like the other field checks.
        internal static string Run(Vale vale)
        {
            var four=new MatchRules(BattleMode.TownControl,teamCount:4);
            var mirror=four.Armies(2,0).WithFaction(1,Faction.Frontier);
            var three=four.WithFaction(1,Faction.China).WithFaction(2,Faction.China);
            if (mirror.ArmyName(1)!="Russia 1" || mirror.ArmyName(-1)!="Russia 2" ||
                three.ArmyName(1)!="China 1" || three.ArmyName(-1)!="Russia" ||
                three.ArmyName(2)!="China 2" || three.ArmyName(-2)!="China 3")
                throw new System.InvalidOperationException("Only repeated countries need a seat number");
            CheckRaidTeams(vale,four);
            var match=new Skirmish(vale,four);
            foreach (var role in new[]{Role.Tank,Role.IFV,Role.Mole,Role.Hauler,Role.Ambulance})
            {
                var models=new System.Collections.Generic.HashSet<string>();
                foreach (int side in new[]{1,-1,2,-2})
                {
                    var force=match.Of(side);
                    var unit=Profile.Roster[(int)role];
                    var reference=VehicleLibrary.Reference(unit.BuildFor(force.Faction));
                    if (role is Role.Tank or Role.IFV)
                    {
                        int price=force.UnitCost(role);
                        force.Personnel=force.UnitPersonnel(role);
                        force.Supplies=price-1;
                        if (match.OrderUnit(force,role)!=null || force.Queue[0].Paid || force.Supplies!=price-1)
                            throw new System.InvalidOperationException($"Underpaid {role} for {force.Faction}");
                        match.CancelProduction(0,side);
                        force.Supplies=price;
                        if (match.OrderUnit(force,role)!=null || force.Supplies!=0 || force.Queue[0].Cost!=price || force.Personnel!=0)
                            throw new System.InvalidOperationException($"Wrong {role} charge for {force.Faction}");
                        match.CancelProduction(0,side);
                        if (force.Supplies!=price || force.Personnel!=force.UnitPersonnel(role))
                            throw new System.InvalidOperationException($"Wrong {role} refund for {force.Faction}");
                    }
                    if (role==Role.Mole && (reference.Call!="Digger" ||
                        unit.CardName(force.Faction)!=reference.Analogue))
                        throw new System.InvalidOperationException($"Excavator lost its model or service call for {force.Faction}");
                    if (!models.Add(reference.Analogue))
                        throw new System.InvalidOperationException($"Repeated {role} model for {force.Faction}");
                }
            }
            foreach (int side in new[]{1,-1,2,-2})
            {
                var force=match.Of(side);
                var names=new System.Collections.Generic.HashSet<string>();
                foreach (var unit in Profile.Orders)
                {
                    if (unit.Human || !force.Offers(unit)) continue;
                    string call=VehicleLibrary.Reference(unit.BuildFor(force.Faction)).Call;
                    if (string.IsNullOrWhiteSpace(call) || call.Length>12 || !names.Add(call) ||
                        unit.NameFor(force.Faction)!=call || force.UnitName(unit)!=call)
                        throw new System.InvalidOperationException($"Repeated or inconsistent {call} call for {force.Faction}");
                }
            }
            foreach (var (role,owner,price) in new[]{(Role.Himars,Faction.Union,825),(Role.TOS1A,Faction.Frontier,695),
                (Role.SPG9,Faction.FreeTowns,265),(Role.AFT10,Faction.China,635)})
            foreach (int side in new[]{1,-1,2,-2})
            {
                var force=match.Of(side);
                force.Personnel=3;
                force.Supplies=price;
                bool available=force.Faction==owner;
                if (force.Offers(role)!=available || (match.OrderUnit(force,role)==null)!=available ||
                    force.Reserved!=(available ? 1 : 0) || (available && (force.Personnel!=0 || force.Supplies!=0)))
                    throw new System.InvalidOperationException($"Wrong access or cost for {force.Faction} {role}");
                if (available) match.CancelProduction(0,side);
                if (force.Supplies!=price || force.Personnel!=3 || force.Reserved!=0)
                    throw new System.InvalidOperationException($"Wrong refund for {force.Faction} {role}");
            }
            var army=match.Of(-2);
            if (army.Faction!=Faction.China || !army.Offers(Role.Badger) || !army.Offers(Role.Sokol) ||
                army.Offers(Role.Katyusha) || army.Offers(Profile.FieldBus))
                throw new System.InvalidOperationException("China did not receive its combined battery roster");
            for (int i=0;i<MatchRules.FactionCount;i++)
            {
                var changed=four.WithFaction(-2,(Faction)i);
                if (changed.FactionFor(-2)!=(Faction)i || changed.FactionFor(-2)==four.FactionFor(-2) ||
                    !changed.WithFaction(-2,four.FactionFor(-2)).Equals(four))
                    throw new System.InvalidOperationException("Changing the fourth player disturbed another army");
                four=changed;
            }
            if (four.FactionFor(-2)!=Faction.China) throw new System.InvalidOperationException("Fourth army was not restored");
            TankDeliveries(vale);
            foreach (int side in new[]{1,-1,2,-2})
            {
                SquadWeapons(match,side);
                RifleLoad(match.Of(side).Faction);
                FirstResponse(vale,match.Of(side).Faction);
            }
            FootEquipment(match);
            (string union,string frontier)? opening=null;
            foreach (var alder in new[]{Faction.Union,Faction.Frontier})
            {
                var rules=new MatchRules(BattleMode.Conquest,versus:true,alderFaction:alder);
                var game=new Skirmish(vale,rules);
                int side=alder==Faction.Union ? 1 : -1;
                var union=game.Of(side);
                var frontier=game.Of(-side);
                if (rules.FactionFor(side)!=Faction.Union || union.Faction!=Faction.Union ||
                    rules.FactionFor(-side)!=Faction.Frontier || frontier.Faction!=Faction.Frontier)
                    throw new System.InvalidOperationException($"Factions: Alder {alder}: side {side} rules/force "+
                        $"{rules.FactionFor(side)}/{union.Faction}, side {-side} {rules.FactionFor(-side)}/{frontier.Faction}");

                string Crew(Force force)
                {
                    var crew=game.Teams(force.Side).Find(s=>s.Role==Role.Line);
                    return game.Desk(force.Side).Units[crew.Id].Call;
                }
                var calls=(union:Crew(union),frontier:Crew(frontier));
                if (calls.union==calls.frontier || (opening.HasValue && opening.Value!=calls))
                    throw new System.InvalidOperationException($"Factions: crew calls changed with map end or collided: {opening} / {calls}");
                opening=calls;

                string error=MachineWork(game,union) ?? MachineWork(game,frontier)
                    ?? Stations(game,union,frontier);
                if (error!=null)
                    throw new System.InvalidOperationException($"Factions: Union {side}, Frontier {-side}, tick {game.Ticks}: {error}");
            }
            return "Union stocked sites, depot slots and Frontier field trucks hold for both map ends";
        }

        static void TankDeliveries(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,supplies:100,teamCount:4));
            for (int trip=1;trip<=5;trip++)
            {
                game.AdvanceTicks(game.Inbound.UnloadLeft);
                foreach (int side in new[]{1,-1,2,-2})
                {
                    var force=game.Of(side);
                    int needed=force.Faction switch { Faction.FreeTowns=>3, Faction.Union=>5, _=>4 };
                    if (trip>needed) continue;
                    var quote=game.CheckRecruit(force,Role.Tank,false,null,out _);
                    if (trip<needed ? quote.Missing!=MissingResource.Supplies : game.OrderUnit(force,Role.Tank)!=null)
                        throw new System.InvalidOperationException($"{force.Faction} tank budget wrong on delivery {trip}");
                }
            }
        }

        static void FirstResponse(Vale vale,Faction faction)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,
                alderFaction:faction,thornFaction:Faction.FreeTowns));
            int first=game.OpeningCount;
            while (game.Ticks<DeliverySchedule.First*Production.TicksPerSecond) game.Tick();
            if (game.OrderUnit(game.Company,Role.AntiArmor)!=null ||
                game.OrderUnit(game.Rival,game.Rival.LightTransport)!=null)
                throw new System.InvalidOperationException($"{faction} first delivery missed an opening order");
            int due=game.Ticks+Skirmish.Duration(game.Rival.LightTransport)*Production.TicksPerSecond;
            while (game.Ticks<due && game.Sections(1).Count==first) game.Tick();
            if (game.Sections(1).Count<=first || game.Sections(-1).Count!=first ||
                !game.CanOrder(game.Groups[first]) || !game.Move(game.Groups[first],game.Company.Yard))
                throw new System.InvalidOperationException($"{faction} launcher unavailable before the first technical");
        }

        static void FootEquipment(Skirmish game)
        {
            var at=game.Map.Size.Center;
            var gun=game.StageCheck(1,Role.Line,at).Leader;
            foreach (int side in new[]{-1,2,-2})
            {
                var team=game.StageCheck(side,Role.Guard,at+Vector2.right*40);
                var first=team.People[0];
                bool volunteer=team.Equipment==Faction.FreeTowns;
                if ((first.PersonalWeapon!=team.People[3].PersonalWeapon)!=volunteer ||
                    team.People[3].PersonalWeapon!=game.StageCheck(side,Role.AntiArmor,at).People[1].PersonalWeapon)
                    throw new System.InvalidOperationException("Gun team and launcher escort received the wrong guns");

                // An identical body hit between the two injury thresholds. A head hit bypasses the vest.
                void Hit(Person man,bool head)
                {
                    man.DrawState=129; // First roll 0.07888
                    game.Impact(new Shot(at.World(1),man.Position.World(1),1,game.Ticks,true,true,
                        Weapon.Rifle,Strike.Person),man,null,head,shooter:gun);
                    if (man.Mobile!=(!volunteer && !head) || man.Injuries!=1)
                        throw new System.InvalidOperationException("Plate protection applied to the wrong hit");
                }
                Hit(first,false);
                Hit(team.People[1],true);
            }
        }

        static void RifleLoad(Faction faction)
        {
            var game=new Skirmish(Siltline.Editor.CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,alderFaction:faction),1273);
            game.StageEncounter(0);
            var f=game.Company;
            f.Supplies=f.UnitCost(Role.Line);
            f.Personnel=f.UnitPersonnel(Role.Line);
            var unit=Profile.Roster[(int)Role.Line];
            if (game.Purchase(f,unit).Error!=null || f.Supplies!=0 || f.Personnel!=0 || f.Queue[0].Stats!=unit)
                throw new System.InvalidOperationException($"{faction} rifle squad price or queue");
            game.CancelProduction(0,1);
            if (game.Purchase(f,unit).Error!=null) throw new System.InvalidOperationException("Rifle squad refund");
            f.Queue[0].Left=1;
            game.Tick();
            var teams=game.Sections(1);
            var delivered=teams[teams.Count-1];
            foreach (var man in delivered.People)
                if (man.HasTube || man.PersonalWeapon!=(man.Slot==5 ? man.Issue.SquadGun : man.Issue.Rifle) ||
                    man.MemberRole!=(man.Slot==5 ? Role.Guard : Role.Line) ||
                    game.Groups[delivered.Id].Member(man.Slot)!=man.Member)
                    throw new System.InvalidOperationException($"{faction} wrong rifle or tube on delivery");

            var squad=game.StageCheck(1,unit,game.Map.Size.Center);
            var p=squad.People[4];
            // Exercise the light launcher rig with a staged load, separate from normal issue.
            int rounds=faction==Faction.FreeTowns ? 2 : 1;
            p.BlastAmmo=rounds;
            p.Position=p.Previous=p.Goal=squad.Position+Vector2.right*8;
            squad.People.HoldShots(p);
            var tank=game.StageCheck(-1,Role.Tank,p.Position+Vector2.right*58);
            tank.DirectFire(game.Ticks,hold:true);
            CheckWarning(p,tank.Leader,game.Ticks);
            int stock=p.Ammo;
            Motion Pose() => new Motion(p,0,game.Ticks,forView:true);
            while (game.Ticks<120 && Pose().TubeDraw<.5f) game.Tick();
            if (!Pose().TubeUp || Pose().TubeDraw>=1 || !p.HasTube)
                throw new System.InvalidOperationException($"{faction} skipped the draw");
            p.Strain=1;
            if (Pose().TubeUp || Pose().TubeDraw!=0 || !p.HasTube)
                throw new System.InvalidOperationException($"{faction} suppression failed to interrupt the draw");
            p.Strain=0;
            while (game.Ticks<240 && Pose().TubeDraw<.5f) game.Tick();
            if (!Pose().TubeUp) throw new System.InvalidOperationException($"{faction} did not retry after suppression");
            p.Wound(false,game.Ticks);
            if (Pose().TubeUp || !p.HasTube)
                throw new System.InvalidOperationException($"{faction} hit failed to interrupt the draw");
            int ready=game.Ticks+LauncherSpec.UnslingTicks+p.ATWeapon.SettleTicks;
            while (game.Ticks<ready-1 && p.BlastAmmo==rounds) game.Tick();
            if (p.BlastAmmo!=rounds || Pose().TubeDraw!=1)
                throw new System.InvalidOperationException($"{faction} failed to draw again before settling");
            for (int left=rounds;left>0;--left)
            {
                while (game.Ticks<ready+120 && p.BlastAmmo==left)
                {
                    int drawn=p.DrawTicks;
                    game.Tick();
                    if (p.DrawTicks>drawn+1)
                        throw new System.InvalidOperationException($"{faction} skipped the draw after an interruption");
                }
                if (game.Ticks<ready || p.BlastAmmo!=left-1 || p.Ammo!=stock || p.HasTube!=(left>1) ||
                    !game.AllShots.Exists(s=>s.Weapon==Weapon.Launcher && s.Slot==p.Slot))
                    throw new System.InvalidOperationException($"{faction} wrong round, timing or rifle stock with {left} left");
                ready=game.Ticks+p.Issue.LightLauncher.ReloadTicks;
                if (left>1)
                {
                    var next=game.StageCheck(-1,Role.Tank,p.Position+new Vector2(48,left*8));
                    next.DirectFire(game.Ticks,hold:true);
                    // Check the same target before the wounded soldier can leave to seek cover.
                    if (left==rounds)
                    {
                        game.Tick();
                        if (!p.Launcher || p.DrawTicks!=LauncherSpec.UnslingTicks || p.AimTicks!=0)
                            throw new System.InvalidOperationException("Slung the launcher or kept aim during recoil");
                        p.Strain=1;
                        if (!p.PreparingTube(game.Ticks) || p.DrawTicks!=LauncherSpec.InHandTicks || p.AimTicks!=0)
                            throw new System.InvalidOperationException("Dropped the tube or kept aiming when pinned");
                        p.Strain=0;
                    }
                }
            }
            if (p.Launcher) throw new System.InvalidOperationException($"{faction} still holding an empty launcher");
            var foot=game.StageCheck(-1,Role.Line,p.Position+Vector2.up*45);
            foot.DirectFire(game.Ticks,hold:true);
            squad.Reserve=0; // A local refill on the firing tick would hide the spent rifle round.
            while (game.Ticks<ready+120 && p.Ammo==stock) game.Tick();
            if (p.Ammo>=stock || p.HasTube || !game.AllShots.Exists(s=>s.Weapon==Weapon.Rifle && s.Slot==p.Slot))
                throw new System.InvalidOperationException($"{faction} failed to return to the rifle");

            var carrier=delivered.People[4];
            carrier.BlastAmmo=rounds;
            carrier.Target=tank.Leader;
            carrier.DrawTicks=LauncherSpec.UnslingTicks;
            carrier.Strain=1;
            float lowered=new Motion(carrier,0,game.Ticks,forView:true).TubeDraw;
            if (lowered<=0 || lowered>=1 || new Motion(carrier,.5f,game.Ticks,forView:true).TubeDraw!=lowered ||
                new Motion(carrier,1,game.Ticks,forView:true).TubeDraw!=lowered)
                throw new System.InvalidOperationException("The launcher rose between ticks while pinned");
            carrier.Strain=0;
            for (int i=0;i<LauncherSpec.ShoulderTicks;i++)
                if (!carrier.PreparingTube(game.Ticks+i) || carrier.DrawTicks!=LauncherSpec.InHandTicks+i+1)
                    throw new System.InvalidOperationException("Skipped the shoulder movement after ducking");
            delivered.MarchOrder=carrier.LastOrder=delivered.LastOrder;
            carrier.MarchGoal=carrier.Goal=carrier.Position+Vector2.right*10;
            carrier.Duty=Duty.Moving;
            carrier.Velocity=Vector2.right;
            if (!carrier.PreparingTube(game.Ticks+LauncherSpec.ShoulderTicks) || carrier.DrawTicks!=0)
                throw new System.InvalidOperationException("Marched off with the launcher still up");
            carrier.Velocity=Vector2.zero;
            if (!carrier.PreparingTube(game.Ticks+LauncherSpec.ShoulderTicks+1) || carrier.DrawTicks!=1)
                throw new System.InvalidOperationException("Skipped the draw from the pack after marching");
        }

        static void CheckWarning(Person man,Person hull,int tick)
        {
            var old=(hull.Position,hull.Facing,hull.Velocity);
            float reach=man.ATWeapon.Range;
            float lead=hull.Team.Vehicle.Speed*LauncherSpec.UnslingTicks*Skirmish.Step;
            hull.Position=man.Position+Vector2.right*(reach+lead*.5f);
            hull.Facing=hull.Velocity=Vector2.right;
            man.Hear(new Sighting(hull,tick,"Scout"));
            if (man.PreparingTube(tick)) throw new System.InvalidOperationException("Drew for departing armour");
            hull.Facing=hull.Velocity=Vector2.left;
            man.Hear(new Sighting(hull,tick+1,"Scout"));
            (hull.Position,hull.Facing,hull.Velocity)=old;
            if (!man.PreparingTube(tick+1) || man.DrawTicks!=1 || man.Target!=null)
                throw new System.InvalidOperationException("A closing report should start the draw without a target");
            if (man.PreparingTube(tick+1+Sighting.ReportLife) || man.DrawTicks!=0)
                throw new System.InvalidOperationException("Kept the launcher out on an expired report");
            man.Heard=null;
        }

        static void SquadWeapons(Skirmish game,int side)
        {
            var team=game.Teams(side).Find(s=>s.Role==Role.Line && !s.Isolated);
            var report=game.Desk(side).Units[team.Id];
            var faction=game.Of(side).Faction;
            int capacity=team.Capacity;
            foreach (var p in team.People)
            {
                var role=p.Slot==5 ? Role.Guard : Role.Line;
                if (p.MemberRole!=role || p.Member!=report.Member(p.Slot) || p.Ammo!=report.Reports[p.Slot].Ammo)
                    throw new System.InvalidOperationException($"{faction} squad slot {p.Slot} disagrees with its report");
                capacity+=p.Ammo*p.Member.RoundCost;
            }
            if (report.ReportedSupply.capacity!=capacity)
                throw new System.InvalidOperationException($"{faction} squad load ignored its specialist");

            void Fire(Person p,int load,int next,int swap)
            {
                var target=game.Teams(-side).Find(s=>s.Role==Role.Line).Leader;
                int tick=0;
                p.Ammo=load+40;
                for (int i=0;i<load;i++)
                {
                    tick=p.NextRound;
                    p.AdvanceReload(tick);
                    if (!p.Ready(tick) || !p.SpendRound()) throw new System.InvalidOperationException($"{faction} stopped at {i}");
                    p.Cycle(tick,35,0,target,suppressing:p.MemberRole!=Role.Sniper,out _);
                }
                var state=game.StateHash();
                var lan=game.LanFingerprint();
                ++p.PersonalFeed.ReloadCapacity;
                if (state==game.StateHash() || lan==game.LanFingerprint())
                    throw new System.InvalidOperationException("A pending magazine change escaped the match hashes");
                --p.PersonalFeed.ReloadCapacity;
                p.Ammo+=100;
                p.AdvanceReload(tick+swap-1);
                if (p.PersonalFeed.Loaded!=0 || p.Ready(tick+swap-1))
                    throw new System.InvalidOperationException($"{faction} skipped a change");
                p.AdvanceReload(tick+swap);
                if (p.Ammo!=140 || p.PersonalFeed.Loaded!=next)
                    throw new System.InvalidOperationException($"{faction} resupply changed the chosen feed");
            }
            int rifle=faction==Faction.Union ? 20 : 30;
            const int magazine=3*Production.TicksPerSecond, belt=7*Production.TicksPerSecond;
            Fire(team.People[0],rifle,rifle,magazine);
            var pair=game.StageCheck(side,Role.Sniper,team.Position);
            int marksman=faction==Faction.Union ? 20 : faction==Faction.China ? 30 : 10;
            Fire(pair.People[0],marksman,marksman,magazine);
            Fire(pair.People[1],rifle,rifle,magazine);
            switch (faction)
            {
                case Faction.Union: Fire(team.People[5],100,50,belt); break;
                case Faction.Frontier: Fire(team.People[5],45,45,magazine); break;
                case Faction.China: Fire(team.People[5],100,30,magazine); break;
                default: Fire(team.People[5],40,40,magazine); break;
            }
        }

        static string MachineWork(Skirmish game,Force f)
        {
            var home=f.Sites[0];
            var at=f.Yard+Vector2.right*(15*f.Side);
            var job=new Assignment { Side=f.Side, Type=Works.Bunker, Start=at, End=at };
            f.AddWork(job);
            game.Viewer=f.Side;
            for (int t=0;t<20*45 && !job.Excavating;t++) game.Tick();
            if (!job.Excavating) return "Excavator did not arrive for "+f.Faction;
            int stock=home.Ammo;
            foreach (int ammo in new[]{0,1})
            {
                home.Ammo=ammo;
                // American tools at a stocked yard get a third more done by hand. They don't make the bucket any bigger.
                float tools=f.Faction==Faction.Union && ammo>0 ? 1.35f : 1;
                float whole=Laws.WorkSeconds(job.Plan.Earth,job.Plan.ManHours/tools,f.Excavator.Bucket,0);
                float before=job.Done;
                int seconds=game.BuildSeconds(job.Type,0,null,at);
                game.Tick();
                if (seconds!=Mathf.CeilToInt(whole) || Mathf.Abs(job.Done-before-Skirmish.Step/whole)>.0000001f ||
                    game.BuildSeconds(Works.Trench,20,null,at)!=Mathf.CeilToInt(Laws.WorkSeconds(20*Battlefield.TrenchEarth,0,f.Excavator.Bucket,0,1,20/Laws.RunTransition)))
                    return $"{f.Faction} stock {ammo}, estimate {seconds}s, progress {job.Done-before}";
            }
            home.Ammo=stock;
            game.Cancel(job);
            return null;
        }

        // Keep other helpers out of the measurement. One member can still
        // report, the second is dead and the third needs stabilising.
        static Section Patients(Skirmish game,int side,Vector2 at)
        {
            var team=game.StageCheck(side,Role.Medic,at);
            team.Leader.Wound(false);
            team.Leader.Duty=Duty.Resting;
            team.Leader.RestUntil=int.MaxValue;
            // Moved about for single ticks, he would otherwise take fright at whatever stands there.
            team.Leader.NextCheck=int.MaxValue;
            team.People[1].Health=Condition.Dead;
            team.People[2].Wound(true);
            return team;
        }

        // Force a roll call on each side of the same truck. Keep the first
        // receipt visible even when another report would normally follow.
        static string Reports(Skirmish game,Section team,Section enemy)
        {
            int sent=game.Ticks+1;
            team.NextReport=enemy.NextReport=sent;
            game.Tick();
            team.NextReport=enemy.NextReport=int.MaxValue;
            int friendly=Radio.Delay(team,team.Company.Yard,true);
            int opposing=Radio.Delay(enemy,enemy.Company.Yard,false);
            for (int i=0;i<Mathf.Max(friendly,opposing);i++) game.Tick();
            var own=game.Desk(team.Side).Units[team.Id];
            var other=game.Desk(enemy.Side).Units[enemy.Id];
            if (own.ReportedAt!=sent || other.ReportedAt!=sent ||
                own.ReceivedAt!=sent+friendly || other.ReceivedAt!=sent+opposing)
                return $"Truck report at {sent}: Frontier received {own.ReceivedAt}/{sent+friendly}, "+
                    $"Union {other.ReceivedAt}/{sent+opposing} (sent {own.ReportedAt}/{other.ReportedAt})";
            return null;
        }

        static string Stations(Skirmish game,Force union,Force frontier)
        {
            var map=game.Map;
            // A patient can stand up during the roll call. Keep the whole station
            // out of sight of the opening force, including the men outside HQ.
            var observers=game.Teams(union.Side).SelectMany(s=>s.People).Select(p=>new Look(p,game.Ticks,true)).ToArray();
            var field=game.OpenField(Vector2.right,p=>!map.OnRoad(p) && !map.OnRoad(p-Vector2.right*6) &&
                map.Routes.OpenSegment(p,p-Vector2.right*11,Travel.Wheel) &&
                map.Routes.Free(p+Vector2.down*8,Travel.Wheel) &&
                (p-union.Yard).sqrMagnitude>200*200 && (p-frontier.Yard).sqrMagnitude>200*200 &&
                observers.All(eye=>(eye.Eye-p).sqrMagnitude>Laws.Square(eye.SearchRadius+Staging.OpenFieldRadius)),district:true);
            var park=field-Vector2.right*6;
            var other=game.StageCheck(union.Side,Role.Hauler,park);
            var enemy=Patients(game,union.Side,field+Vector2.up*8);
            game.Tick();
            if (game.FieldStation(other) || game.MobileRelay(enemy) || enemy.Leader.Aid!=0)
                return $"Union truck provided radio {game.MobileRelay(enemy)} or aid {enemy.Leader.Aid}, expected false/0";

            // All nearby Union observers are now down. Their command post
            // should learn nothing about a Frontier truck in the same place.
            other.Safe=true;
            enemy.Leader.Wound(true);
            game.Viewer=union.Side;
            var opposing=game.OwnDesk;
            int contacts=opposing.Contacts.Count;
            int side=frontier.Side;
            var team=Patients(game,side,park+Vector2.right*(frontier.TruckReach-1));
            var truck=game.StageCheck(side,Role.Hauler,park);
            var driver=truck.Leader;
            var group=game.Desk(side).Units[truck.Id];
            var patient=team.Leader;
            var dead=team.People[1];
            dead.Position=field+Vector2.down*3;
            var vehicle=game.StageCheck(side,frontier.LightTransport,field+Vector2.down*8).Leader;
            vehicle.Wound(false,game.Ticks);
            vehicle.Health=Condition.Injured;

            float Aid()
            {
                float before=patient.Aid;
                game.Tick();
                return patient.Aid-before;
            }

            string Inactive(string reason)
            {
                bool radio=game.MobileRelay(team);
                float aid=Aid();
                return radio || aid!=0 ? $"{reason}: radio {radio}, aid {aid}, expected false/0" : null;
            }

            truck.Reserve=0;
            if (Inactive("Empty truck") is string empty) return empty;
            // Remove the post before ticking so its own care cannot hide
            // the difference between the empty and the stocked truck.
            var post=new Site { Type=Works.Outpost, Side=side, Position=patient.Position };
            frontier.Sites.Add(post);
            bool cut=game.RadioCut(post);
            truck.Reserve=truck.Capacity;
            bool linked=!game.RadioCut(post);
            frontier.Sites.Remove(post);
            if (!cut || !linked)
                return $"Remote post radio with empty/stocked truck {!cut}/{linked}, expected false/true";
            float rate=Aid();
            bool own=game.MobileRelay(team), crossed=game.MobileRelay(enemy);
            if (!game.FieldStation(truck) || !own || crossed || rate<=0 || enemy.Leader.Aid!=0 ||
                patient.TreatedAt!=game.Ticks)
                return $"Parked truck: Frontier/Union radio {own}/{crossed}, aid {rate}/{enemy.Leader.Aid}";
            MedbayReport.Treat(patient,null,game.Ticks+1);
            patient.ReceiveAid(rate);
            float extra=Aid();
            float next=Aid();
            if (extra!=0 || Mathf.Abs(next-rate)>.000001f)
                return $"Truck aid after prior treatment: same tick {extra}/0, next tick {next}/{rate}";
            // Check first aid before waiting for radio reports. Hull repairs also advance Aid.
            if (dead.Health!=Condition.Dead || dead.Aid!=0 || vehicle.Aid!=0 ||
                dead.TreatedAt>=0 || vehicle.TreatedAt>=0 ||
                vehicle.Injuries!=1 || vehicle.Health!=Condition.Injured)
                return $"Truck aid, fallen/vehicle {dead.Aid}/{vehicle.Aid}, treatment ticks "+
                    $"{dead.TreatedAt}/{vehicle.TreatedAt}, damage {vehicle.Injuries}/1";
            if (Reports(game,team,enemy) is string report) return report;
            var visible=new System.Collections.Generic.List<VisibleEnemy>();
            game.VisibleEnemies(1,visible);
            if (opposing.Contacts.Count!=contacts || visible.Count!=0)
                return $"Hidden station: Union contacts {opposing.Contacts.Count}/{contacts}, visible {visible.Count}/0";

            patient.Position+=Vector2.right*2;
            if (Inactive("Beyond truck reach") is string range) return range;
            patient.Position-=Vector2.right*2;
            // Same southern road as MarchSurface. Move the receiver with the
            // truck so that distance cannot explain a loss of service.
            var road=new Vector2(150,40);
            if (!map.OnRoad(road)) return $"Missing road at {road}, parking at {park}";
            var inside=patient.Position;
            driver.Position=road;
            patient.Position=road+Vector2.right*8;
            if (Inactive("Parked on road") is string onRoad) return onRoad;
            driver.Position=park;
            patient.Position=inside;
            driver.Velocity=Vector2.right;
            if (Inactive("Rolling without a route") is string rolling) return rolling;
            driver.Stalled=true;
            if (Inactive("Travel pending at rest") is string pending) return pending;
            driver.Stalled=false;
            truck.Isolated=true;
            if (Inactive("Isolated truck") is string isolated) return isolated;
            truck.Isolated=false;
            truck.Wiped=true;
            if (Inactive("Lost crew") is string lost) return lost;
            truck.Wiped=false;
            var target=game.Desk(side).Units[team.Id];
            if (game.AssignSupply(group,frontier.Sites[0],target:target) is string error)
                return $"Truck {truck.Id} to group {team.Id} refused: {error}";
            if (Inactive("Parked on supply run") is string assigned) return assigned;
            game.CancelSupply(group);
            if (!driver.Accept(map,park-Vector2.right*5,driver.LastOrder) || !driver.Walking)
                return $"Truck route from {park} to {driver.Goal} failed, {driver.StepsLeft} steps";
            if (Inactive("Moving truck") is string moving) return moving;
            driver.StandDown(game.Ticks);
            driver.Position=park;
            float resumed=Aid();
            if (!game.MobileRelay(team) || Mathf.Abs(rate-resumed)>.000001f)
                return $"Reparked truck: radio {game.MobileRelay(team)}/true, aid {resumed}/{rate}";

            var clinic=new Site { Side=side, Type=Works.Clinic, Position=patient.Position+Vector2.up*9 };
            frontier.Sites.Add(clinic);
            truck.Reserve=0;
            float alone=Aid();
            truck.Reserve=truck.Capacity;
            float both=Aid();
            if (alone<=rate || Mathf.Abs(alone-both)>.000001f ||
                patient.Medbay!=game.Wards.Of(clinic) || patient.TreatedAt!=game.Ticks)
                return $"Best single treatment: truck {rate}, clinic {alone}, both {both}, treated tick {patient.TreatedAt}/{game.Ticks}";

            // A single tick can stabilise a casualty. No second provider
            // should begin healing the new injury during that same tick.
            patient.Wound(true);
            patient.Aid=1-.5f*Skirmish.Step/Laws.AidSeconds(patient.WoundSite,patient.Health,true);
            game.Tick();
            if (patient.Health!=Condition.Injured || patient.Aid!=0)
                return $"Same-tick treatment: {patient.Health}/Injured, extra aid {patient.Aid}/0";
            frontier.Sites.Remove(clinic);
            // The truck has his comrade back on his feet, who would now see to him by hand.
            team.People[2].Health=Condition.Dead;
            driver.Health=Condition.Dead;
            if (Inactive("Dead driver") is string deadDriver) return deadDriver;

            // An order can be in flight before the replacement starts moving.
            var replacement=game.StageCheck(side,Role.Hauler,field);
            var record=game.Desk(side).Units[replacement.Id];
            if (!record.FieldStation || !game.MobileRelay(team) || !game.Move(record,park-Vector2.right*5) ||
                !replacement.AwaitingOrder(record) || replacement.Leader.TravelPending)
                return $"Replacement order: issued {record.Issued}, received {replacement.LastReceived}";
            if (Mathf.Abs(Aid()-rate)>.000001f) return "The station closed before the word to leave had arrived";
            // Keep the last known status until a newer roll call arrives.
            if (!record.FieldStation) return "A pending move changed station status before the report";
            for (int i=0;i<100 && replacement.AwaitingOrder(record);i++) game.Tick();
            int sentAt=game.Ticks;
            replacement.NextReport=sentAt+1;
            for (int i=0;i<30*Production.TicksPerSecond && record.ReportedAt<=sentAt;i++) game.Tick();
            if (record.ReportedAt<=sentAt || record.FieldStation)
                return "A truck still reported a field station after leaving";
            return null;
        }
    }
}
