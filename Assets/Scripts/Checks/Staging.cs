using System;
using UnityEngine;

namespace Siltline
{
    internal static partial class Staging
    {
        // In a full Conquest battle both squads and what carries them are on their way to the first town.
        internal static bool RidesOut(this Skirmish game,Group unit) => game.Rules.Mode==BattleMode.Conquest &&
            game.Rules.OpeningCarrier(game.Map.Layout,unit.Side) && (unit.Role is Role.Line or Role.Hauler or Role.IFV);

        internal static void CheckOpeningRoster(this Skirmish game)
        {
            foreach (var army in game.Armies)
            {
                var units=game.Sections(army.Side);
                bool crossing=game.Rules.Mode==BattleMode.Breakthrough;
                // The battle's own rule: an easier computer opens with fewer squads, a person and a veteran with all of them.
                int full=crossing && army.Side==1 ? 3 : 2, squads=game.Rules.OpeningSquads(army.Side), truck=Mathf.Min(squads,2);
                bool escort=crossing && army.Side==-1 && squads>1;
                bool right=squads==full || squads>0 && squads<full && game.Rules.IsAI(army.Side) && game.Rules.Rival!=Difficulty.Veteran;
                int support=squads+2+(escort ? 1 : 0);
                // In an ordinary Town Control battle a computer army has its commander's own support behind the squads.
                if (game.Rules.Mode==BattleMode.TownControl && !game.Rules.Guided && !game.Campaign && game.Planner(army)!=null)
                {
                    right&=units.Count>squads && units[squads].Role==Role.Hauler;
                    for (int i=0;right && i<squads;i++) right=units[i].Stats==Profile.Find(Role.Line);
                }
                else
                {
                    right&=units.Count==support+(game.Rules.OpeningLauncher(game.Map.Layout,army.Side) ? 2 : game.Rules.OpeningCarrier(game.Map.Layout,army.Side) ? 1 : 0);
                    for (int i=0;right && i<units.Count;i++)
                        right=units[i].Role==(i==truck ? Role.Hauler : i==support+1 ? Role.AntiArmor :
                            i==support ? Role.IFV : i==support-1 ? Role.Mole :
                            escort && i==support-2 ? Role.AntiArmor : Role.Line);
                }
                foreach (var unit in units)
                {
                    var group=game.Desk(army.Side).Units[unit.Id];
                    bool rides=game.RidesOut(group);
                    right&=group.Riding!=null==(rides && unit.Stats.Human) && (!rides || game.Rules.IsAI(army.Side) || group.Issued==1);
                }
                if (!right)
                    throw new InvalidOperationException($"Incorrect {game.Rules.Mode} opening for {army.Side} on {game.Map.Layout.Name}: "+
                        $"{squads} squads by the rule, on the field {string.Join(", ",System.Linq.Enumerable.Select(units,u => u.Role))}");
            }
        }

        internal static (int fresh,int sent,int slots) RollCallCounts(this Skirmish game)
        {
            int fresh=0,sent=0,slots=0;
            foreach (var radio in game.radios)
            {
                fresh+=radio.FreshArrays;
                sent+=radio.ReportsSent;
                slots+=radio.FreshSlots;
            }
            return (fresh,sent,slots);
        }

        internal const float OpenFieldRadius=12;
        internal static Vector2 OpenField(this Skirmish game,Vector2 axis,System.Func<Vector2,bool> fits=null,bool district=false)
        {
            int top=district ? game.Map.Size.Height-32 : 216;
            int right=district ? game.Map.Size.Width-32 : 95;
            for (int z=47;z<top;z+=2)
            for (int x=32;x<right;x+=2)
            {
                var q=new Vector2(x,z);
                if ((q-game.Map.Layout.home).sqrMagnitude<45*45 || !game.Map.ClearPlot(q,OpenFieldRadius)) continue;
                if (!game.Map.ClearView(q-axis*10,1.5f,q+axis*10,1.5f)) continue;
                if (fits!=null && !fits(q)) continue;
                return q;
            }
            throw new System.InvalidOperationException("No open field for replay");
        }

        internal static Vector2 DetourSite(this Skirmish game,Vector2 axis)
        {
            var reach=axis*25;
            var north=Vector2.Perpendicular(axis);
            return game.OpenField(axis,q =>
                game.Map.ClearPlot(q-reach,5) && game.Map.ClearPlot(q+reach,5) &&
                game.Map.Routes.Cruise(q-reach,q+reach) &&
                game.Map.ClearView(q-reach,2,q+reach,2) && game.Map.ClearPlot(q-north*9,6),district:true);
        }

        // The pose replay supplies its own positions and actions, not AI.
        internal static void AdvancePoseClock(this Skirmish game) => ++game.Ticks;

        internal static void StageStop(this Skirmish game,Section truck)
        {
            // Rounds at the cab never stop an armoured hull. It loses a track.
            if (truck.Armored) game.StopDrive(truck.Leader,HullPart.LeftTrack);
            else while (!truck.Leader.Crew.Disabled) game.HitCab(truck.Leader);
        }

        // The gun is out of sight, so the wall opens in the only burst there is to see.
        internal static void StageBreach(this Skirmish game,Vector3 from,Vector3 to,ShotPath hit,Person guard) =>
            game.StageFlight(new Shot(from,hit.Point,-guard.Team.Side,game.Ticks+1,false,false,Weapon.Cannon,Strike.Wall,
                wallId:hit.Wall.Id,blastRound:true,path:hit),guard,to,hit.Wall);

        internal static void AudioCheckShot(this Skirmish game,Vector3 a,Vector3 b,Weapon sound,ShotPath? path=null)
        {
            var shot=new Shot(a,b,1,game.Ticks+1,false,true,sound,Strike.Ground,path:path);
            foreach (var (_,picture) in game.pictures) picture.Shots.Add(shot);
            game.AllShots.Add(shot);
        }

        internal static (Vector3 muzzle,Vector3 aim) HullLane(this Skirmish game,Vector2 at,Vector2 offset)
        {
            var point=at.World(game.Map.Elevation(at)+1.4f);
            return (point+offset.normalized.World(0)*26,point);
        }

        internal static Shot StageHullHit(this Skirmish game,Person receiver,Weapon weapon,Vector2 offset,
            LauncherSpec launcher=null)
        {
            var (muzzle,point)=game.HullLane(receiver.Position,offset);
            var shot=new Shot(muzzle,point,-1,game.Ticks+1,true,true,weapon,
                Strike.Armor,struckVehicle:receiver.Team.Id,launcher:launcher);
            game.StageFlight(shot,receiver);
            return shot;
        }

        // Aim just inside the outside track. The normal and the outcome are
        // resolved by the same moving hull test as a shot in battle.
        internal static (Vector3 from,Vector3 to) GrazeLane(this Skirmish game,VehiclePlates plates,Vector2 at,Vector2 axis,float offset)
        {
            var face=plates.Hull;
            foreach (var part in plates.Fixed)
                if (part.max.z>face.max.z) face=part;
            var across=Vector2.Perpendicular(axis);
            var point=(at+axis*face.center.x+across*(face.max.z-.02f)).World(game.Map.Natural(at)+face.center.y);
            return (point+(across*offset-axis*22).World(.9f),point);
        }

        internal static void StageGraze(this Skirmish game,Person tank,Weapon weapon,float offset)
        {
            var (muzzle,point)=game.GrazeLane(tank.Team.Vehicle.Plates,tank.Position,tank.Facing,offset);
            game.StageFlight(new Shot(muzzle,point,-tank.Team.Side,game.Ticks+1,true,true,weapon,Strike.Armor,
                struckVehicle:tank.Team.Id),tank);
        }

        internal static void StageFlight(this Skirmish game,in Shot shot,Person receiver,Vector3? aim=null,Structure wall=null,int seat=-1)
        {
            game.alderView.Shots.Add(shot);
            game.AllShots.Add(shot);
            game.Picture(-1)?.Shots.Add(shot);
            int id=shot.Vehicle;
            var shooter=id<0 ? null : shot.Side>0 ? game.Teams(1)[id].Leader : game.people[id];
            game.QueueFlight(shot,receiver,wall,false,aim ?? shot.Impact,shot.Strike,1,
                shot.Weapon switch
                {
                    Weapon.Launcher=>Person.AntiArmorRange, Weapon.MountedGun=>VehicleLibrary.MountedRange,
                    Weapon.Autocannon=>VehicleLibrary.AutocannonRange, _=>VehicleLibrary.ArmorRange
                },shooter:shooter,seat:seat);
        }

        internal static void AudioCheckPair(this Skirmish game,Vector2 at)
        {
            for (int i=0;i<2;i++)
                game.shells.Add(new Shell(at.World(1),at.World(0),1,game.Ticks+1,40,true,true,false,++game.nextAudioId));
        }

        // The camera check ends the battle on the spot.
        internal static void DeclareWinner(this Skirmish game,int side) => game.Result=side>0 ? Ending.BasesTaken : side<0 ? Ending.BasesLost : Ending.None;

        // Towns pay a point a second. Half an hour of that is put in at once.
        internal static void StageScores(this Skirmish game,params int[] points) => points.CopyTo(game.townScores,0);

        // Stage the fight in an empty square. Both patrols can still reinforce it from their yards.
        internal static void StagePatrolsAtHome(this Skirmish game)
        {
            foreach (var army in game.Armies)
                foreach (var team in game.Sections(army.Side))
                {
                    if (team.Role is not (Role.Line or Role.IFV or Role.AntiArmor)) continue;
                    if (!game.FindBay(army,team.Role,out var bay)) throw new InvalidOperationException("No space for the patrol at home");
                    var offset=bay-team.Position;
                    foreach (var person in team.People) person.Put(person.Position+offset);
                    game.Desk(army.Side).ReportNow(game.Ticks,team);
                }
        }

        // Replay the truck's reports around the outer streets, leaving just
        // the garrison in town. Use the same survey as a live command post.
        internal static void StageTownPatrol(this Skirmish game,int side,Town town)
        {
            var patrol=game.Desk(side).Units[2];
            var original=(patrol.Position,patrol.ReportedAt);
            var field=game.ground[MatchRules.IndexOf(side)];
            patrol.ReportedAt=game.Ticks;
            for (int i=0;i<Town.BlockCount;i++)
            {
                var (first,last)=town.OuterLots(i);
                var path=town.Outline(i);
                for (int j=first;j<last;j++)
                {
                    int count=Mathf.CeilToInt(Vector2.Distance(path[j],path[j+1])/15);
                    for (int k=0;k<count;k++)
                    {
                        var p=Vector2.Lerp(path[j],path[j+1],(float)k/count);
                        patrol.Position=p+(p-town.Center).normalized*8;
                        game.SurveyControl(field,side);
                    }
                }
            }
            (patrol.Position,patrol.ReportedAt)=original;
            game.SurveyControl(field,side);
        }

        internal static Vector2 StageTownContest(this Skirmish game)
        {
            while (game.Ticks%20!=19 && game.Winner==0) game.Tick();
            var town=game.Towns[0];
            for (int i=0;i<Town.BlockCount;i++)
            {
                var block=town.Block(i);
                if (block.Scoring!=game.Viewer || block.Empty) continue;
                var at=town.BlockCenter(i);
                game.StageCheck(-1,Role.Line,at);
                game.Tick();
                return at;
            }
            throw new System.InvalidOperationException("Missing live defenders in "+town.Name);
        }

        internal static void StageLastEvacuation(this Skirmish game)
        {
            game.Evacuated=1;
            game.EvacuationLoad=game.EvacuationRun=2;
            game.Company.EvacuationTruck=game.StageCheck(1,Role.Hauler,game.Company.Yard).Id;
        }

        internal static void FinishTownCheck(this Skirmish game)
        {
            // The report scenario needs a defended majority against the armoured column.
            // Stage mixed garrisons, leaving the capture clock and scoring live.
            foreach (var town in game.Towns)
                for (int block=0;block<Town.BlockCount;block++)
                    game.StageCheck(1,block%2==0 ? Role.Line : Role.AntiArmor,town.BlockCenter(block));
            while (game.Winner==0 && game.Ticks<20*(game.Rules.TownTarget+120)) game.Tick();
        }

        internal static bool TryThrow(this Skirmish game,Person p,Person enemy) =>
            game.TryThrow(new Look(p,game.Ticks),enemy);

        internal static bool HeavyGun(this Person p) => p.Issue.Heavy(p.Team.Role,p.MemberRole,p.Slot);

        // A round bursting at a point with no tube behind it, for the checks.
        internal static Vector3 Detonate(this Skirmish game,Vector2 at,BlastCharge charge=null)
        {
            var landing=game.ShellLanding(at,out var building);
            game.Burst(landing,building,charge ?? BlastCharge.Mortar,default);
            return landing;
        }

#if UNITY_EDITOR
        internal static float VehicleEngagementChance(this Skirmish game,Person p,Person enemy,float distance) =>
            1-game.VehicleMissChance(p,enemy,distance);

        internal static float VehicleMissChance(this Skirmish game,Person p,Person enemy,float distance)
        {
            if (p.FiresLauncher(default) && p.GuidedLauncher) return 1-LauncherSpec.Reliability;
            var gun=p.Team.Vehicle?.Gun;
            int prior=p.Burst>0 && gun!=null ? gun.Burst-p.Burst : 0;
            return game.ShotPattern(p,enemy,distance,Skirmish.DirectWeapon(p,default),prior,default).MissChance;
        }

        internal static void LaunchGrenade(this Skirmish game,Person p,Person enemy,Vector2 at)
        {
            var round=game.GrenadeFlight(p,enemy,at,out var building);
            game.LaunchGrenade(p,at,round,building);
        }

        internal static Shell QueueShell(this Skirmish game,Section s,FireMission mission,Vector3 muzzle,Vector2 landing,int flight,
            bool shown,bool residentShown)
        {
            Skirmish.Witnesses witnesses=default;
            if (shown) witnesses.Add(1);
            if (residentShown) witnesses.Add(-1);
            return game.QueueShell(s.Leader,mission,muzzle,landing,flight,witnesses);
        }

        // Draw from the real, advancing game stream without replaying the same
        // opening roll each time a test resets the two actors' poses. An empty weapon gets one more round.
        internal static Shot StageShot(this Skirmish game,Person actor,Person subject)
        {
            actor.Ammo=Mathf.Max(actor.Ammo,1);
            return game.Shoot(actor,subject,Vector2.Distance(actor.Aperture,subject.Aperture));
        }
#endif

        // Place the two sides of a controlled encounter without a cross-map
        // approach. Keep this opposing section out of the resident's orders.
        // Two squads take the middle town. One then stands 200 m back towards its base, and four enemy squads close in on the other.
        internal static (Town town,Group held,Group free,Section[] enemies) StageLastStand(this Skirmish game)
        {
            void Require(bool ok,string fault) { if (!ok) throw new System.InvalidOperationException("Last stand: "+fault); }
            const int second=Production.TicksPerSecond;
            var town=game.Towns[2];
            game.StagePatrolsAtHome();
            Group held=game.OwnGroups[game.StageCheck(1,Role.Line,town.BlockCenter(0)).Id], free=game.OwnGroups[game.StageCheck(1,Role.Line,town.BlockCenter(1)).Id];
            Require(game.AdvanceUntil(120*second,()=>town.Owner==1),town.Name+" was not taken");
            var home=(game.Of(1).Yard-town.Center).normalized;
            // He is there at once. On the minutes it takes to walk there the computer's own patrols would come first.
            Require(game.Map.Routes.NearestReachable(free.Position,town.Center+home*200,Travel.Foot,out var post),"no place for the second squad");
            var friend=game.Teams(1)[free.Id];
            var offset=post-friend.Position;
            foreach (var p in friend.People) p.Put(p.Position+offset);
            game.OwnDesk.ReportNow(game.Ticks,friend);
            var enemies=System.Array.ConvertAll(new[]{60f,20f,-20f,-60f},turn=>
            {
                Vector2 way=Quaternion.Euler(0,0,turn)*-home;
                Require(game.Map.Routes.NearestReachable(held.Position,held.Position+way*45,Travel.Foot,out var at),"no ground for the attack");
                return game.StageCheck(-1,Role.Line,at);
            });
            return (town,held,free,enemies);
        }

        // Foundry. A vehicle is sent up the south road into North Park. Two marksmen sit in the post office on the way and a
        // launcher team in a tower further on. Whoever sent it knows of nobody there.
        internal static (Group sent,Section rifles,Section launcher,Vector2 goal) StageAmbush(this Skirmish game,int side=1,Role role=Role.AFV)
        {
            void Require(bool ok,string fault) { if (!ok) throw new System.InvalidOperationException("Ambush: "+fault); }
            // Reports for itself and takes orders, whichever side it is on.
            Group Free(Section team)
            {
                team.NextReport=1;
                var unit=game.Desk(team.Side).Units[team.Id];
                unit.Busy=false;
                return unit;
            }
            Section Post(Role role,Vector2 house)
            {
                var walls=game.Map.Structures.Find(b => (b.Center-house).sqrMagnitude<4);
                Require(walls!=null && game.Map.Routes.NearestReachable(game.Towns[1].Center,walls.Door,Travel.Foot,out _),"no house");
                var team=game.StageCheck(-side,role,walls.Door);
                string fault=game.GarrisonOrder(Free(team),walls);
                Require(fault==null,fault);
                return team;
            }
            var rifles=Post(Role.Sniper,new(444,601));
            var launcher=Post(Role.AntiArmor,new(460,655));
            Require(game.AdvanceUntil(90*Production.TicksPerSecond,() => System.Array.TrueForAll(rifles.People,p => p.AtPost) &&
                System.Array.TrueForAll(launcher.People,p => p.AtPost)),"somebody never reached his window");
            Require(game.Map.Routes.NearestReachable(game.Towns[1].Center,new(435,544),Travel.Wheel,out var start),"no road");
            var unit=Free(game.StageCheck(side,role,start));
            var goal=game.Towns[1].Center;
            Require(game.Move(unit,goal),"the order was refused");
            return (unit,rifles,launcher,goal);
        }

        internal static Section StageCheck(this Skirmish game,int side,Role role,Vector2 center,string call=null) =>
            game.StageCheck(side,Profile.Roster[(int)role],center,call);

        internal static Section StageCheck(this Skirmish game,int side,Profile model,Vector2 center,string call=null)
        {
            var s=game.Add(side,model,call ?? (side>0 ? model.Family==Role.Medic ? "Field" : "Brook" : "Reed"),center);
            if (side<0)
            {
                s.NextReport=int.MaxValue;
                game.Desk(side).Units[s.Id].Busy=true;
            }
            foreach (var p in s.People) p.Facing=Vector2.right*side;
            return s;
        }

        // Why this unit can't be trained at once: a refusal, or what is still missing for its price.
        internal static string RecruitError(this Skirmish game,Role role,Site post=null) =>
            game.CheckRecruit(game.Own,role,false,post,out _).Error ?? Unpaid(game.Own,role).Error;

        // The same for a building.
        internal static string BuildShort(this Skirmish game,Works type) => game.CheckBuild(game.Own,type) is var check ? check.Error ?? check.Warning : null;

        internal static bool AtBase(this Skirmish game,Vector2 p) => game.Sites.Exists(site=>!site.Lost && Skirmish.BaseReach(site) is var r && (site.Position-p).sqrMagnitude<r*r);

        internal static OrderCheck Unpaid(Force f,Role role) =>
            OrderCheck.Cost(f,0,f.UnitPersonnel(role)) is { Success:false } people ? people : OrderCheck.Cost(f,f.UnitCost(role));

        internal static string OrderUnit(this Skirmish game,Force f,Role role,bool fleet=false,Site post=null) =>
            game.Purchase(f,Profile.Roster[(int)role],fleet,post).Error;

        internal static string Enqueue(this Skirmish game,Role role,bool fleet=false,Site post=null) =>
            game.OrderUnit(game.Company,role,fleet,post);

        internal static string Enqueue(this Skirmish game,Profile unit,Site post=null) =>
            game.Purchase(game.Company,unit,post:post).Error;

        // Puts a unit on the field at once, paid for. A vehicle comes without its infantry.
        internal static string Deploy(this Skirmish game,Role role,out Group result)
        {
            string error=game.Deploy(game.Company,role,out var s);
            result=error==null ? game.Groups[s.Id] : null;
            if (error==null && game.Company.Rally is Vector2 rally) game.Move(result,rally);
            return error;
        }

        internal static string Deploy(this Skirmish game,Force f,Role role,out Section s)
        {
            s=null;
            int cost=f.UnitCost(role), staff=f.UnitPersonnel(role);
            string error=game.CheckRecruit(f,role,false,null,out _).Error ?? Unpaid(f,role).Error;
            if (error!=null) return error;
            if (!game.FindBay(f,role,out var entry)) return "No room to deploy. Clear the base exit or choose another base.";
            f.Supplies-=cost;
            f.Personnel-=staff;
            s=game.Muster(f,role,entry,f.Depot.Name);
            return null;
        }

        internal static bool SetRally(this Skirmish game,Vector2 at) => game.RallyOrder(at,1)==null;

        internal static Site Producer(this Skirmish game,Works type) => game.Sites.Find(site=>site.Type==type && !site.Lost);

        // A finished building near the main yard, as if the crew had built it earlier. Play always goes through Commission.
        internal static Site Prebuild(this Skirmish game,Works type) => game.Prebuild(game.Company,type);

        internal static Site Prebuild(this Skirmish game,Force f,Works type)
        {
            float yaw=f.Side>0 ? 0 : 180;
            if (game.FindSite(f,type,f.Yard,yaw,16) is not Vector2 at) return null;
            var job=new Assignment { Type=type, Side=f.Side, Start=at, End=at, Yaw=yaw };
            game.Map.ClearGrowth(job,game.Ticks);
            game.Complete(job);
            return f.Sites[^1];
        }

        // The benchmark's mid-game company, built through the same calls the
        // player makes: a forward base, bunkhouse, seven units sent
        // across the district and two trenches. Identical across builds.
        internal static System.Collections.Generic.List<Group> StageBench(this Skirmish game)
        {
            void Need(string error) { if (error!=null) throw new System.Exception("Bench setup: "+error); }
            var home=game.Map.Layout.home;
            while (game.Inbound.Deliveries<2) game.Tick();
            Vector2 site=home;
            float best=42*42;
            for (int z=-42;z<=42;z+=3)
            for (int x=-42;x<=42;x+=3)
            {
                var p=home+new Vector2(x,z);
                float d=(p-home).sqrMagnitude;
                if (d<best && d>20*20 && game.CheckWork(Works.ForwardBase,p,p)==null) { site=p; best=d; }
            }
            Need(game.Commission(Works.ForwardBase,site,site));
            for (int i=0;i<20*120 && game.Own.Bases<2;i++) game.Tick();
            game.Prebuild(Works.Bunkhouse);
            var company=new System.Collections.Generic.List<Group>();
            var relays=game.Map.Layout.relays;
            var goals=new[]{ relays[0]+new Vector2(-6,0), relays[Mathf.Min(1,relays.Length-1)]+new Vector2(-6,0),
                new Vector2(122,109), relays[0]+new Vector2(-9,3), new Vector2(160,120),
                new Vector2(200,100), new Vector2(149,115) };
            var roles=new[]{Role.Line,Role.Line,Role.Line,Role.Medic,game.Company.LightTransport,Role.Guard,Role.Medic};
            foreach (var role in roles) game.Company.Personnel+=Profile.Roster[(int)role].Personnel;
            for (int n=0;n<roles.Length;n++)
            {
                for (int i=0;i<20*600 && game.RecruitError(roles[n])!=null && game.RecruitError(roles[n]).StartsWith("Need");i++) game.Tick();
                Need(game.Deploy(roles[n],out var unit));
                game.Move(unit,goals[n]);
                company.Add(unit);
                for (int i=0;i<200;i++) game.Tick();
            }
            int cuts=0;
            for (int z=0;z<40 && cuts<2;z+=4)
            {
                var a=home+new Vector2(9,-14+z);
                if (game.Commission(Works.Trench,a,a+new Vector2(9,0))==null) ++cuts;
            }
            for (int i=0;i<company.Count;i++) game.Move(company[i],goals[(i+2)%goals.Length]);
            for (int i=0;i<200;i++) game.Tick();
            return company;
        }

        // A crowded front for the stress benchmark: squads of both sides staged
        // a few hundred metres apart, the company's marched into
        // the resident's, while both commanders' own forces keep playing.
        internal static int StageStress(this Skirmish game,int squads)
        {
            var west=game.Map.Layout.home;
            var east=game.Map.Size.Mirror(west);
            var targets=new System.Collections.Generic.List<Vector2>();
            for (int i=0;i<squads;i++)
            {
                var offset=new Vector2(26+(i%3)*12,-55+(i/3)*28);
                var red=game.StageCheck(-1,Role.Line,east-new Vector2(offset.x,-offset.y));
                targets.Add(red.Destination);
            }
            var marchers=new System.Collections.Generic.List<Section>();
            for (int i=0;i<squads;i++)
            {
                var offset=new Vector2(26+(i%3)*12,-55+(i/3)*28);
                marchers.Add(game.StageCheck(1,Role.Line,west+offset));
            }
            game.Tick();
            for (int i=0;i<marchers.Count;i++) game.Move(game.Groups[marchers[i].Id],targets[(i*5)%targets.Count]);
            for (int i=0;i<200;i++) game.Tick();
            return game.people.Count;
        }

        // Both armies converge while their commanders keep building and digging.
        // Keep the camera on the same front as the two convoys.
        internal static Vector2 StageWorst(this Skirmish game,int squads)
        {
            foreach (var f in game.sides) { f.Supplies+=8000; f.Personnel+=800; }
            game.Prebuild(Works.Bunkhouse);
            game.Prebuild(game.Rival,Works.Bunkhouse);
            var front=game.Map.Size.Center;
            var blueLine=new System.Collections.Generic.List<Section>();
            var redLine=new System.Collections.Generic.List<Section>();
            for (int i=0;i<squads;i++)
            {
                var offset=new Vector2(34+(i%3)*10,(i/3-(squads/3-1)*.5f)*22);
                blueLine.Add(game.StageCheck(1,i%4==3 ? Role.Guard : Role.Line,front-offset));
                redLine.Add(game.StageCheck(-1,i%4==3 ? Role.Guard : Role.Line,front+offset));
            }
            float rear=Mathf.Min(115,Mathf.Min(front.x,game.Map.Width-front.x)-6);
            var vehicles=new[]{ Role.Hauler,Role.Tank,Role.Hauler,Role.IFV,Role.Ambulance,Role.Hauler };
            for (int i=0;i<vehicles.Length;i++)
            {
                // Offset the files between infantry rows and keep 9 m headway.
                var back=new Vector2(rear-18+(i/2)*9,(i%2)*10-5);
                var west=game.StageCheck(1,vehicles[i],front-back);
                var east=game.StageCheck(-1,vehicles[i],front+back);
                if (west.Position.x>=front.x || east.Position.x<=front.x)
                    throw new System.InvalidOperationException("Load convoys must approach from opposite sides of the front");
                game.Transmit(west,Intent.Move,front+back,"Move");
                game.Transmit(east,Intent.Move,front-back,"Move");
            }
            // Keep simultaneous construction behind both fronts.
            foreach (var f in game.sides)
            {
                var home=f.Yard;
                var toward=(front-home).normalized;
                var across=Vector2.Perpendicular(toward);
                for (int i=0;i<3;i++)
                {
                    var a=home+toward*(46+i*12)+across*(i*14-28);
                    game.Commission(f,Works.Trench,a,new System.Collections.Generic.List<Vector2>{ a,a+across*18,a+across*30+toward*4 },0,
                        null,false);
                }
                foreach (var type in new[]{ Works.Bunker,Works.Clinic,Works.Outpost })
                {
                    var spot=game.FindSite(f,type,home+toward*40,f.Side>0 ? 0 : 180,6);
                    if (spot.HasValue) game.Commission(f,type,spot.Value,null,f.Side>0 ? 0 : 180,
                        null,false);
                }
            }
            game.Tick();
            for (int i=0;i<blueLine.Count;i++)
            {
                game.Transmit(blueLine[i],Intent.Move,redLine[(i*5)%redLine.Count].Position,"Move");
                game.Transmit(redLine[i],Intent.Move,blueLine[(i*7)%blueLine.Count].Position,"Move");
            }
            return front;
        }

        // Where the time goes, per system, over the next ticks.
        internal static string Breakdown(this Skirmish game,int ticks)
        {
            bool was=Timings.On;
            Timings.On=true;
            Timings.Reset();
            for (int i=0;i<ticks;i++) game.Tick();
            string text=Timings.Report(Timings.Part.Tick,Timings.Part.Routes);
            Timings.Reset();
            Timings.On=was;
            return text;
        }

        // Average and worst wall-clock cost of the next ticks, for the benchmark only.
        internal static string Measure(this Skirmish game,int ticks)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            double worst=0;
            var routes=game.Map.Routes;
            int searches=routes.Searches, failures=routes.Failures;
            long expanded=routes.Expanded;
            string worstAt="";
            // Mono's per-thread allocation API isn't reliable on all Unity
            // backends. Report net managed heap change, not allocated bytes.
            long heap=UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            int start=game.Ticks;
            double total=0;
            for (int i=0;i<ticks && game.Winner==0;i++)
            {
                int s0=routes.Searches, f0=routes.Failures;
                long e0=routes.Expanded;
                double before=clock.Elapsed.TotalMilliseconds;
                game.Tick();
                double cost=clock.Elapsed.TotalMilliseconds-before;
                total+=cost;
                if (cost>worst) { worst=cost; worstAt=$"tick {game.Ticks}: {routes.Searches-s0} searches, {routes.Failures-f0} failed, {routes.Expanded-e0} cells"; }
            }
            long delta=UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()-heap;
            int ran=game.Ticks-start;
            if (ran!=ticks) throw new System.InvalidOperationException($"Benchmark stopped at {ran}/{ticks} ticks");
            return $"{ran} ticks total={total:F1}ms avg={total/ran:F3}ms worst tick={worst:F2}ms ({worstAt}); net heap {delta}B; route searches {routes.Searches-searches}, failed {routes.Failures-failures}, cells {routes.Expanded-expanded}";
        }
    }
}
