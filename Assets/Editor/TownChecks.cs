using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline.Editor
{
    static class TownChecks
    {
        static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Town Control: "+detail);
        }

        internal static string District(Vale layout)
        {
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl),17);
            BehaviorChecks.ShotCandidates(game.Map);
            Require(layout.Id==Siltline.District.RedSalt && game.Map.Width==FieldSize.Standard.Width &&
                game.Map.Height==FieldSize.Standard.Height,"wrong Red Salt survey");
            Opening(game);
            EvenStart(layout);
            EvenPlayers(layout.Id);
            // The two halves of the market are the same ground seen from either side.
            var middle=game.Map.Size.Center;
            for (float y=-39.5f;y<40;y++)
            for (float x=-39.5f;x<40;x++)
            {
                var spot=middle+new Vector2(x,y);
                Require(game.Map.Routes.Free(spot,Travel.Foot)==game.Map.Routes.Free(game.Map.Size.Mirror(spot),Travel.Foot),
                    $"{spot} is open to one army and blocked for the other");
            }
            HomeGround(game);
            ReinforcePatrol();
            OtherOpenings(layout);
            DelayedPickup(layout);
            var routes=Routes(game);
            // Planning alone never puts the vehicles at the far base in the walkers' grid.
            game.Tick();
            var roads=game.Map.Routes;
            var grid=roads.Walkers;
            for (int i=0;i<roads.Traffic.Count;i++)
            {
                var at=roads.Traffic[i].At;
                int link=grid.First(at);
                while (link!=0 && grid.Index(link)!=i) link=grid.Next(link);
                Require(link!=0,$"missing opening traffic at {at}");
            }
            return routes;
        }

        // A squad sent to a street goes straight to its posts there, watches a street that isn't its side's, and stays put.
        // A front the player drew himself is kept as he drew it.
        static void StreetWatch(Vale vale)
        {
            foreach (bool drawn in new[]{false,true})
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,aiMask:0),17);
                var town=game.Towns[1];
                int block=town.Approach(game.Groups[0],0);
                Vector2 Free(Vector2 at) => game.Map.Routes.Nearest(at,Travel.Foot,out var free) ? free : at;
                var front=(town.BlockCenter(block)-town.Center).normalized;
                var post=Free(town.BlockCenter(block));
                var squad=game.StageCheck(1,Role.Line,Free(post+front*45));
                var unit=game.Desk(1).Units[squad.Id];
                game.AdvanceTicks(2);
                var places=new List<Place>();
                Require(game.PlacesAt(unit,post,places,new(),drawn ? front : default) && places.Count==squad.People.Length,"no places in the street");
                Require(game.Move(unit,post,arrival:drawn ? front : default),"the street was refused");
                Require(game.AdvanceUntil(60*Production.TicksPerSecond,()=>squad.MarchOrder==squad.LastOrder &&
                    !unit.EnRoute && Array.TrueForAll(squad.People,p=>p.Duty==Duty.Waiting && !p.Walking)),"the squad never settled in the street");
                game.AdvanceTicks(3*Production.TicksPerSecond);
                foreach (var place in places)
                    Require((place.At-squad.People[place.Slot].Position).sqrMagnitude<1,$"{place.Slot} went to {squad.People[place.Slot].Position}, shown at {place.At}");
                // With a front drawn he stands on the spot. Otherwise he is behind something in that street as well.
                float off=Vector2.Distance(squad.Leader.Position,squad.Destination), width=game.Map.StreetWidth(squad.Destination);
                Require(off<1 || !drawn && off<=width+1 && game.Map.RefugeGround(squad.Leader.Position,out _,out _,1),
                    $"the leader stands {off:F1} m from where he was sent, on a street {width:F0} m wide, front drawn {drawn}");
                string says=unit.DescribeActivity(out _);
                Require(says.StartsWith("Watching")!=drawn && drawn==(squad.Lookout==Vector2.zero),$"a squad {(drawn ? "with its own front" : "in the street")} says {says}");
                if (!drawn)
                {
                    Require(Array.TrueForAll(squad.People,p=>town.BlockAt(p.Position)==block),"a man left the street he was sent to");
                    Require(Vector2.Dot(squad.Leader.Facing,squad.Lookout)>.3f,"the leader turned his back on the open street");
                }
                var stood=Array.ConvertAll(squad.People,p=>p.Position);
                game.AdvanceTicks(60*Production.TicksPerSecond);
                for (int i=0;i<stood.Length;i++)
                    Require((squad.People[i].Position-stood[i]).sqrMagnitude<.01f,$"{i} left his post in a quiet street");
            }
        }

        static void BlockedStreet(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,aiMask:0),17);
            var unit=game.Groups.First(g=>g.Stats.Human && g.Ready);
            var town=game.Towns[1];
            int block=town.Approach(unit,0);
            var routes=game.Map.Routes;
            var outer=town.OuterPost(block);
            routes.Block(outer,1,Travel.Foot);
            var next=game.StreetPost(unit,town,block,true);
            Require(next!=outer && town.BlockAt(next)==block && town.OnOuterStreet(block,next) &&
                routes.Reachable(unit.Position,next,Travel.Foot),"a blocked outer post lost its street");
            routes.Block(outer,1,Travel.Foot,remove:true);
            Require(game.StreetPost(unit,town,block,true)==outer,"the reopened post was ignored");
            routes.Block(town.Center,Town.SearchRadius,Travel.Foot);
            var preview=new List<MovePlace>();
            game.MovePlaces(new List<Group>{unit},town.Center,default,preview,
                posts:new(){{unit,game.StreetPost(unit,town,block,true)}});
            Require(preview[0].Refusal!=null && preview[0].Places.Count==0,"offered places in a sealed town");
        }

        static void ReinforcePatrol()
        {
            var game=new Skirmish(Vale.Load(Siltline.District.RedSalt),new MatchRules(BattleMode.TownControl,versus:true,aiMask:0),16);
            foreach (var f in game.Armies)
            {
                var town=game.Towns.OrderBy(t=>(t.Center-f.Yard).sqrMagnitude).First();
                int street=0;
                foreach (var group in game.Desk(f.Side).Units.Where(g=>g.Ready && g.Stats.DirectRange>0))
                    Require(game.Move(group,game.StreetPost(group,town,street++,false)),"could not dispatch patrol");
                Require(street==Town.BlockCount-1,"patrol must leave a street for its reinforcement");
            }
            var rally=game.Rival.Yard;
            Require(game.RallyOrder(rally,-1)==null,"rally at home refused");
            // Passing through the last street can briefly claim it before the reinforcement exists.
            Require(game.AdvanceUntil(5*60*Production.TicksPerSecond,()=>game.Wells.Held(1)==Town.BlockCount &&
                game.Sections(1).Any(s=>s.Role==Role.Tank && game.Wells.Contains(s.Position))),
                "the reinforcement left the patrol's last street uncovered");
            var other=game.Sections(-1).Single(s=>s.Role==Role.Tank);
            Require(other.LastOrder>0 && !game.Towns.Any(t=>t.Contains(other.Destination)),
                "automatic reinforcement displaced an explicit rally");
        }

        // What an army knows of a street is what its own people last saw there. Headquarters hears of it with
        // their next roll call, and drawing the map only reads.
        static void StreetMemory(Vale vale)
        {
            Require(Play(false)==Play(true),"looking at the map changed the match");

            (uint lan,ulong state) Play(bool screen)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,teamCount:4,aiMask:0),17);
                var town=game.Towns[2];
                var unit=game.Groups[0];
                int block=town.Approach(unit,0);
                var post=town.BlockCenter(block);
                Town.BlockState Seen(int side) => town.Watched(side,game.Ticks).Block(block);
                Town.BlockState Heard(int side) => town.Reported(side,game.Ticks).Block(block);
                Town.Sight Last(int side) => town.Watched(side,game.Ticks).Last(block);
                void Draw()
                {
                    game.Viewer=MatchRules.SideAt(game.Ticks%4);
                    var view=town.Watched(game.Viewer,game.Ticks);
                    _=(view.Claim,view.Empty,view.Required(game.Viewer),town.Approach(unit,view.Held(game.Viewer),view));
                }
                void Until(Func<bool> done,int seconds,string failure) =>
                    Require(game.AdvanceUntil(seconds*Production.TicksPerSecond,done,screen ? Draw : null),failure);
                Vector2 Spot(float away,bool view)
                {
                    for (int i=0;i<16;i++)
                    {
                        var at=post+new Vector2(Mathf.Cos(i*Mathf.PI/8),Mathf.Sin(i*Mathf.PI/8))*away;
                        if (town.BlockAt(at)!=block && game.Map.Routes.Free(at,Travel.Foot) &&
                            game.Map.ClearView(at,1.6f,post,1.6f)==view) return at;
                    }
                    throw new InvalidOperationException($"Town Control: no spot {away} m from the post, view {view}");
                }

                var guard=game.StageCheck(1,Role.Line,post);
                Until(() => Seen(1)?.Owner==1 && Heard(1)?.Owner==1,30,"nobody noticed taking the street under their feet");
                // They leave while an older look is still on the air.
                Until(() => town.Known(1).Sent[block].At<Last(1).At,10,"the radio brings every look at once");
                Place(guard,game.Company.Yard);
                int left=Last(1).At;
                var raiders=game.StageCheck(-1,Role.Line,post);
                Until(() => town.Block(block).Claimant==-1 && game.Ticks-left>4*Production.TicksPerSecond,10,"no raid");
                Require(Seen(1)==null && Last(1).At==left && Last(1).State is { Owner:1, Claimant:0 } && Heard(1) is { Owner:1, Claimant:0 },
                    "a raid behind their backs reached people who had left");
                Until(() => town.Held(-1)==1,60,"the raiders never took the street");
                Require(Last(1).At==left && Last(1).State.Owner==1 && town.Watched(1,game.Ticks).Held(-1)==0,
                    "the last look changed after they had left");
                Require(town.Reported(1,game.Ticks).Last(block).At==left,"headquarters never heard their last look");
                Require(town.Reported(1,left+CommandPost.Expiry).Seen==0,"headquarters never stopped trusting an old look");
                Require(town.Approach(unit,0,town.Watched(1,game.Ticks))==block && town.Approach(unit,0)!=block,
                    "the order preview gave the raiders away");
                Require(Seen(-1)?.Owner==-1 && Heard(-1)==null,"headquarters knew before its people reported");
                Require(Last(2).State==null && Last(-2).State==null,"armies shared a look");

                // The street stands empty now. Flint flies over it, Birch passes by, then Alder sends somebody else to look.
                Place(raiders,game.Rival.Yard);
                var pilots=game.StageCheck(-2,Role.Drone,Spot(90,false));
                var distant=game.StageCheck(-2,Role.Drone,game.Of(-2).Yard);
                Until(() => Seen(-2)?.Owner==-1,20,"the drone missed the street below");
                Until(() => game.Desk(-2).Units[distant.Id].Scouting,10,"the second drone never launched");
                game.Watch(town,-2);
                Require(town.Known(-2).Lookouts[block]==pilots.Leader,"nobody would report what the drone saw");
                Place(pilots,game.Of(-2).Yard);
                var birch=game.StageCheck(2,Role.Line,Spot(24,true));
                Until(() => Seen(2)?.Owner==-1,2,"Birch walked past without looking");
                Place(birch,game.Of(2).Yard);
                var scouts=game.StageCheck(1,Role.Line,Spot(24,true));
                foreach (var p in scouts.People) p.Ducked=true;
                game.Watch(town,1);
                Require(Seen(1)==null && Last(1).At==left,"a man below the sill saw the street");
                Until(() => Seen(1)?.Owner==-1,2,"a new witness changed nothing");
                int look=Last(1).At;
                Require(Heard(1)==null,"headquarters saw through its scouts' eyes");
                Until(() => Heard(1)?.Owner==-1,8,"the scouts' report never arrived");
                Require(game.Headquarters.Units[scouts.Id].ReportedAt>=look,"the look arrived without its scouts' report");
                Require(new HashSet<int> { Last(1).At,Last(-1).At,Last(2).At,Last(-2).At }.Count==4 && Last(2).At<look && Last(-1).At<Last(2).At,
                    "four armies do not have four memories");

                // Three enemy headquarters are on every army's desk. One reported taken is a headquarters again
                // as soon as its walls are seen in other hands.
                foreach (var force in game.Armies)
                    Require(game.Desk(force.Side).KnownBases.Count==3 && Headquarters(game.Desk(force.Side))==3,
                        $"{game.Rules.ArmyName(force.Side)} knows {Headquarters(game.Desk(force.Side))} of three enemy headquarters");
                foreach (var (key,known) in new Dictionary<int,(Vector2 at,bool main)>(game.Headquarters.KnownBases))
                    if (known.at==game.Rival.Yard) game.Headquarters.BaseReport(key,known.at,false,game.Ticks);
                Require(Headquarters(game.Headquarters)==2,"a fallen headquarters stayed on the desk");
                Place(scouts,Vector2.MoveTowards(game.Rival.Yard,game.Map.Size.Center,35));
                Until(() => game.Headquarters.KnownBases.Count==3,10,"nobody saw the headquarters standing again");
                Require(Headquarters(game.Headquarters)==3,"a headquarters seen again counts as an ordinary base");
                game.Tick();
                // Back at the street, somebody looks again. The scouts may not have come home from the headquarters.
                game.StageCheck(1,Role.Line,Spot(24,true));
                uint before=game.LanFingerprint();
                game.Watch(town,1);
                Require(Last(1).At==game.Ticks && game.LanFingerprint()!=before,"two machines could remember different streets");
                return (game.LanFingerprint(),game.StateHash());
            }
        }

        static int Headquarters(CommandPost desk) => desk.KnownBases.Values.Count(known=>known.main);

        // Somebody has looked at every post and headquarters has heard.
        internal static void Witness(Town town,int side,int tick)
        {
            var known=town.Known(side);
            for (int i=0;i<Town.BlockCount;i++) known.See(i,town.Block(i),null,tick);
            known.Hear(null);
        }

        // A town somebody of that side has looked at. Nobody was there.
        internal static Town Seen(Battlefield field,int index)
        {
            var town=new Town(field,index);
            Witness(town,-1,1);
            return town;
        }

        internal static string City(Vale layout)
        {
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl),17);
            Require(game.Towns.Count==5 && game.Towns[2].Name=="Union Square","wrong city objectives");
            Opening(game);
            OpeningGuard(layout);
            EvenStart(layout);
            BlockedColumn(game);
            // The mirrored map is compared for two players' armies, as the even start is.
            EvenLand(new Skirmish(layout,new MatchRules(BattleMode.TownControl,versus:true),17));
            EvenPlayers(layout.Id);
            HomeGround(game);
            int tall=0,courts=0;
            foreach (var b in game.Structures)
            {
                if (!b.Tower) continue;
                if (b.Model=="Slab") ++tall;
                if (b.Model=="CourtTower") ++courts;
                Require(b.Height>20 && b.RoofRemains && b.Holders.Length>0 &&
                    game.Map.Routes.Reachable(game.Sections(1)[0].Position,b.Door,Travel.Foot),
                    $"apartment inaccessible at {b.Center}, door {b.Door}");
            }
            Require(tall>0 && courts>0,"missing residential skyline");
            for (int i=0;i<2;i++)
            for (int q=0;q<Town.BlockCount;q++)
            {
                var town=game.Towns[i];
                var other=game.Towns[4-i];
                var a=Rooms(town,q);
                var b=Rooms(other,(q+2)%Town.BlockCount);
                Require(a==b,$"{town.Name} {town.BlockName(q)} and {other.Name} differ in houses, upper floors or seats {a} / {b}");
            }

            (int,int,int) Rooms(Town town,int block)
            {
                int count=0,upper=0,seats=0;
                foreach (var b in game.Structures)
                {
                    if (town.BlockAt(b.Door)!=block) continue;
                    count++;
                    if (b.TwoStorey) upper++;
                    seats+=b.Capacity;
                    Require(game.Map.Routes.Reachable(town.Center,b.Door,Travel.Foot),$"door cut off at {b.Door}");
                }
                return (count,upper,seats);
            }
            var first=game.Wells;
            var patrol=game.Groups[0];
            Require(game.Move(patrol,first.BlockCenter(first.Approach(patrol,0)),run:true),"no opening order");
            for (int i=0;i<120*Production.TicksPerSecond && first.Held(1)==0;i++) game.Tick();
            Require(first.Held(1)>0,"patrol failed to secure South Works");
            OtherOpenings(layout);
            return $"{tall} slabs, {courts} courts, first block at {game.Ticks/20f:F1}s";
        }

        static void OtherOpenings(Vale layout)
        {
            Opening(new Skirmish(layout,new MatchRules(BattleMode.Conquest,teamCount:3)));
            Opening(new Skirmish(layout,new MatchRules(BattleMode.TownControl,teamCount:4)));
            var holdout=new Skirmish(layout,new MatchRules(BattleMode.Holdout,alderFaction:Faction.FreeTowns));
            Opening(holdout);
            for (int i=0;i<Production.TicksPerSecond;i++)
            {
                holdout.Tick();
                Require(holdout.AllShots.Count==0,"Holdout patrols started in a firefight");
            }
            Opening(new Skirmish(layout,new MatchRules(BattleMode.Breakthrough,alderFaction:Faction.Frontier)));
        }

        static void BlockedColumn(Skirmish clear)
        {
            var layout=Vale.Load(clear.Map.Layout.Id);
            var at=clear.Sections(1).Single(s=>s.Role==Role.IFV).Position;
            layout.props=layout.props.Append(new Vale.Prop {model="Farm",x=at.x,z=at.y,size=1,radius=3.6f}).ToArray();
            var tight=new Skirmish(layout,clear.Rules,clear.MatchSeed);
            Require(!tight.Map.Routes.Free(at,Travel.Wheel),"fixture did not close the carrier bay");
            foreach (var f in tight.Armies) Column(tight,f,tight:true);
        }

        internal static void Column(Skirmish game,Force f,bool tight=false)
        {
            var map=game.Map;
            f.Inbound.CheckLane(map);
            foreach (var role in new[]{Role.Hauler,Role.Line,Role.Drone,Role.Tank})
            {
                var order=new Production(f,f.Sites[0]) { Role=role };
                Require(game.TryExit(f,order,out var leg),$"{map.Layout.Id}: no {role} gate to {f.Yard}");
                for (int i=0;i<order.Stats.Members;i++)
                {
                    var at=order.Start(i);
                    Require(map.Layout.NearestYard(at)==MatchRules.IndexOf(f.Side) &&
                        map.Routes.Reachable(at,map.Apron(f.Side),order.Stats.Travel) &&
                        map.Routes.Reachable(at,at+leg,order.Stats.Travel) && !f.Inbound.Reserved(at,0),
                        $"{role} member {i} cannot enter from the rear at {at} for {f.Yard}");
                }
            }
            var front=(map.Layout.Middle-f.Yard).normalized;
            var teams=game.Sections(f.Side);
            var truck=teams.Single(s=>s.Role==Role.Hauler);
            var carrier=teams.SingleOrDefault(s=>s.Role==Role.IFV);
            if (!tight && carrier!=null)
                Require(Vector2.Dot(carrier.Position-truck.Position,front)>0,"truck ahead of carrier at "+f.Yard);
            foreach (var team in teams)
            {
                Require(map.Routes.Reachable(team.Position,game.ForwardObjective(f.Side).Value,team.Stats.Travel),
                    $"{team.Role} cannot reach the first town from {f.Yard}");
                foreach (var p in team.People)
                {
                    var at=p.Position;
                    Require(p.Facing==front && Vector2.Distance(at,f.Yard)<=ControlHistory.YardReach &&
                        !map.InRiver(at) && map.Routes.Free(at,team.Stats.Travel) && !f.Inbound.Reserved(at,Skirmish.BodyGap) &&
                        Vector2.Distance(at,map.Apron(f.Side))>Production.VehicleRadius,$"{team.Role} blocked or turned at {at}");
                }
                if (!team.Stats.Human)
                {
                    var half=Siltline.Routes.WreckSize(team);
                    Require(!map.Routes.Hits(team.Position,front,half) && !f.Inbound.Reserved(team.Position,front,half),
                        $"{team.Role} hull obstructed at {team.Position}");
                    if (team.Stats.Excavates) Require(Vector2.Dot(team.Position-f.Yard,front)<=0,"excavator ahead of depot");
                    continue;
                }
                // A computer's commander brings more squads than stand at a tailgate. His rifle squads board at once, as a player's do.
                if (tight || team.Id>1 && game.Planner(f)!=null) continue;
                var ride=team.Id==0 || team.Role==Role.AntiArmor ? carrier ?? truck : truck;
                Require(game.TransportDoor(ride,team.Position,out var door) &&
                    Vector2.Distance(team.Position,door)<=2*Production.VehicleRadius &&
                    map.Routes.OpenSegment(team.Position,door,Travel.Foot),$"{team.Call} cannot board {ride.Call} directly at {f.Yard}");
            }
        }

        static void Opening(Skirmish game)
        {
            game.CheckOpeningRoster();
            var map=game.Map;
            foreach (var f in game.Armies)
            {
                var teams=game.Sections(f.Side);
                bool escort=game.Rules.Mode==BattleMode.Holdout && f==game.Company;
                if (game.Rules.Mode==BattleMode.TownControl)
                {
                    Column(game,f);
                    if (game.Planner(f)==null && game.Rules.OpeningLauncher(map.Layout,f.Side))
                        Require(teams.Single(s=>s.Role==Role.AntiArmor).People.Any(p=>p.Launcher && p.BlastAmmo>0),"the AT team opened without a loaded launcher");
                }
                if (escort)
                {
                    var at=teams[1].Position;
                    Require(!game.Wells.Contains(at) && Vector2.Distance(at,f.Yard)>f.ResupplyReach &&
                        Vector2.Distance(at,game.Wells.Center)<Vector2.Distance(f.Yard,game.Wells.Center),
                        "patrol did not start on the approach from "+f.Yard);
                    Require(Vector2.Distance(at,game.Wells.Center)<=Person.RifleRange,
                        "the escort is too far back to cover the pickup");
                }
                Require(teams[2].Reserve==teams[2].Capacity && teams[2].Reserve>0,
                    $"wrong opening company for {f.Faction} at {f.Yard}");
                foreach (var team in teams)
                {
                    Require(f.Offers(team.Stats) && !f.Inbound.Reserved(team.Position,2) &&
                        map.Routes.Free(team.Position,team.Stats.Travel),"blocked starting position "+team.Position);
                    foreach (var other in teams)
                        if (other.Id<team.Id) Require(Vector2.Distance(team.Position,other.Position)>4,
                            "overlapping starting positions at "+f.Yard);
                }
                // The entire aimed pattern must fall short of Salt Market from
                // every protected start. Random scatter widens warnings, never aimed reach.
                if (game.Rules.Towns && map.Layout.Id==Siltline.District.RedSalt)
                {
                    var home=f.Sites[0];
                    float gap=float.PositiveInfinity;
                    for (int i=0;i<Town.BlockCount;i++)
                    {
                        var edge=game.Towns[2].Outline(i);
                        for (int j=0;j<edge.Count;j++)
                            gap=Mathf.Min(gap,Battlefield.DistanceToLine(home.Position,edge[j],edge[(j+1)%edge.Count]));
                    }
                    foreach (var unit in Profile.Roster)
                        if (Profile.Battery(unit.Family))
                            Require(gap>Skirmish.YardProtection(home)+unit.MaxRange+
                                Skirmish.Barrage(unit.Family,f.Faction,unit.MaxRange,true,0).SweepRadius,
                                $"{unit.Family} can cover Salt Market from protected start {f.Yard}");
                }
                foreach (var town in game.Towns)
                {
                    Require(map.Routes.Reachable(teams[2].Position,town.Center,Travel.Wheel),
                        $"no vehicle route from {f.Yard} to {town.Name}");
                    for (int i=0;i<Town.BlockCount;i++)
                        Require(map.Routes.Reachable(teams[0].Position,town.BlockCenter(i),Travel.Foot),
                            $"no approach from {f.Yard} to {town.Name} {town.BlockName(i)}");
                }
            }
        }

        static string Yards(Skirmish game)
        {
            string yards="";
            foreach (var force in new[]{game.Company,game.Rival})
            {
                int sites=0;
                for (int i=-4;i<=4;i++)
                for (int j=-4;j<=4;j++)
                {
                    var at=force.Yard+new Vector2(i,j)*14;
                    if (game.Placement(force,Works.Bunkhouse,at,0,clearGrowth:false)==null) ++sites;
                }
                Require(sites>=24,game.Map.Layout.Name+" cramped yard on side "+force.Side);
                yards+=$" {sites} plots";
            }
            return yards;
        }

        // The armies open as mirror images, facing each other, with people and trucks that are alike.
        // Two players' armies: a computer's commander brings support of his own.
        static void EvenStart(Vale layout)
        {
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl,versus:true),17);
            var size=game.Map.Size;
            var front=(size.Center-game.Company.Yard).normalized;
            for (int i=0;i<game.Sections(1).Count;i++)
            {
                var (ours,theirs)=(game.Sections(1)[i],game.Sections(-1)[i]);
                Require(ours.Role==theirs.Role && (size.Mirror(ours.Position)-theirs.Position).sqrMagnitude<1,
                    $"{ours.Role} {i} starts at {ours.Position} against {theirs.Position}");
                Require(ours.Stats.Human || Vector2.Dot(ours.Leader.Facing,front)>.9f && Vector2.Dot(theirs.Leader.Facing,front)<-.9f,
                    $"{ours.Role} {i} starts with its back to the front");
                for (int j=0;j<ours.People.Length;j++)
                {
                    var (a,b)=(ours.People[j],theirs.People[j]);
                    Require(a.PersonalPace==b.PersonalPace && (ours.Stats.Human || a.PersonalPace==1) &&
                        a.Temper==b.Temper && a.Experience==b.Experience,$"one army has the quicker or steadier {ours.Role} {i}");
                }
            }
        }

        // The same city turned half round. Whatever picks a way or a place has to pick the same one there,
        // or one corner owes its lead to a search that starts in the southwest.
        static void EvenLand(Skirmish game)
        {
            var size=game.Map.Size;
            var layout=Vale.Load(game.Map.Layout.Id);
            for (int i=0;i<layout.props.Length;i++)
            {
                ref var p=ref layout.props[i];
                (p.x,p.z,p.yaw)=(size.Width-p.x,size.Height-p.z,p.yaw+180);
            }
            layout.relays=Array.ConvertAll(layout.relays,size.Mirror);
            Array.Reverse(layout.levels);
            string HalfRound(string ground)
            {
                if (string.IsNullOrEmpty(ground)) return ground;
                var squares=new bool[size.Width*size.Height];
                new System.Collections.BitArray(Convert.FromBase64String(ground)).CopyTo(squares,0);
                Array.Reverse(squares);
                var mask=new byte[squares.Length/8];
                new System.Collections.BitArray(squares).CopyTo(mask,0);
                return Convert.ToBase64String(mask);
            }
            (layout.roads,layout.soft,layout.paved)=(HalfRound(layout.roads),HalfRound(layout.soft),HalfRound(layout.paved));
            var turned=new Skirmish(layout,game.Rules,17);
            bool Opposite(Vector2 a,Vector2 b) => (size.Mirror(a)-b).sqrMagnitude<.01f;
            Town Across(Town town) => turned.Towns[game.Towns.Count-1-town.Index];

            for (int i=0;i<layout.props.Length;i++)
            {
                var prop=game.Map.Layout.props[i];
                if (Battlefield.Goods(prop)!=null)
                    Require(Opposite(prop.Point,turned.Map.Layout.props[i].Point),$"{prop.variety} at {prop.Point} moved to another corner on the turned map");
            }
            var posts=new List<Vector2>();
            foreach (var town in game.Towns)
                for (int i=0;i<Town.BlockCount;i++)
                {
                    int across=(i+2)%Town.BlockCount;
                    Require(Opposite(town.BlockCenter(i),Across(town).BlockCenter(across)) && Opposite(town.OuterPost(i),Across(town).OuterPost(across)),
                        $"{town.Name} {town.BlockName(i)} gathers elsewhere on the turned map");
                    posts.Add(town.OuterPost(i));
                }

            // Orders from every post to every other. Rounding can shut a square at a house corner on one of the two maps.
            List<Vector2> way=new(),back=new();
            int trips=0,apart=0;
            string first="";
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
            foreach (var a in posts)
            foreach (var b in posts)
            {
                if (a==b || !game.Map.Routes.Nearest(a,mode,out var from) || !game.Map.Routes.Nearest(b,mode,out var to)) continue;
                ++trips;
                bool same=game.Map.Routes.Plan(from,to,mode,way)==turned.Map.Routes.Plan(size.Mirror(from),size.Mirror(to),mode,back) &&
                    way.Count==back.Count;
                for (int i=0;same && i<way.Count;i++) same=Opposite(way[i],back[i]);
                if (!same && apart++==0) first=$"{mode} from {from} to {to}";
            }
            Require(trips>700 && apart*50<trips,$"{apart} of {trips} ways lean to one side of the map, first {first}");

            var cost=ControlHistory.Costs(game.Map);
            var other=ControlHistory.Costs(turned.Map);
            int last=cost.Length-1;
            for (int i=0;i<=last;i++) Require(cost[i]==other[last-i],$"control crosses cell {i} for {cost[i]} and its opposite for {other[last-i]}");
            var field=new ControlHistory(size.Width/ControlHistory.Cell,size.Height/ControlHistory.Cell);
            var mirror=new ControlHistory(size.Width/ControlHistory.Cell,size.Height/ControlHistory.Cell);
            int[] Turn(int[] cells)
            {
                cells=Array.ConvertAll(cells,c=>last-c);
                Array.Sort(cells);
                return cells;
            }
            foreach (int side in new[]{1,-1})
            {
                Force ours=game.Of(side),theirs=turned.Of(-side);
                var help=field.YardSupport(cost,ours.Yard);
                var support=mirror.YardSupport(other,theirs.Yard);
                foreach (var town in game.Towns)
                {
                    var opposite=Across(town);
                    Require(Turn(town.perimeter).AsSpan().SequenceEqual(opposite.perimeter) && Turn(town.approaches).AsSpan().SequenceEqual(opposite.approaches),
                        $"the ring round {town.Name} is another one on the turned map");
                    Require((town.Keystone(side)+2)%Town.BlockCount==opposite.Keystone(-side),$"army {side} closes {town.Name} from another block");
                    for (int b=0;b<Town.BlockCount;b++)
                    {
                        field.Presence(cost,ours.Yard,ControlHistory.YardReach,true);
                        field.Presence(cost,town.BlockCenter(b),Skirmish.PresenceReach,true,help);
                        field.Survey(cost,ref field.Seeds,ours.Yard);
                        mirror.Presence(other,theirs.Yard,ControlHistory.YardReach,true);
                        mirror.Presence(other,opposite.BlockCenter((b+2)%Town.BlockCount),Skirmish.PresenceReach,true,support);
                        mirror.Survey(other,ref mirror.Seeds,theirs.Yard);
                        for (int i=0;i<=last;i++)
                            Require(field.Strength[i]==mirror.Strength[last-i],$"army {side} at {town.Name} {town.BlockName(b)} holds cell {i} with {field.Strength[i]}, its opposite with {mirror.Strength[last-i]}");
                        field.ResetDistrict();
                        mirror.ResetDistrict();
                    }
                }

                // Where recruits gather, where a building goes up and where lorries load.
                foreach (var role in new[]{Role.Line,Role.Hauler})
                {
                    var recruit=new Production(ours,ours.Sites[0]) { Role=role };
                    var twin=new Production(theirs,theirs.Sites[0]) { Role=role };
                    Require(game.TryExit(ours,recruit,out var leg) && turned.TryExit(theirs,twin,out var step) && (leg+step).sqrMagnitude<.01f,
                        $"army {side} sends its {role} to another side of the yard");
                }
                float yaw=side>0 ? 0 : 180;
                Require(game.FindSite(ours,Works.Bunkhouse,ours.Yard,yaw,16) is Vector2 plot && turned.FindSite(theirs,Works.Bunkhouse,theirs.Yard,180-yaw,16) is Vector2 ground &&
                    Opposite(plot,ground),$"army {side} builds on another side of its yard");
                List<Vector2> bays=new(), others=new();
                game.Bays(ours,ours.Sites[0],bays);
                turned.Bays(theirs,theirs.Sites[0],others);
                Require(bays.Count>=3 && bays.Count==others.Count,$"army {side} has {bays.Count} loading places, its mirror {others.Count}");
                for (int i=0;i<bays.Count;i++)
                    Require(Opposite(bays[i],others[i]),$"army {side} loads lorry {i} on another side of its yard");
            }
        }

        // The same battle with the players' numbers exchanged: the same countries in the same yards with the same dice, only
        // player one sits in another yard. It is the same battle to the last round, or somebody fights better for being player one.
        static void EvenPlayers(District map)
        {
            var countries=new[]{Faction.Union,Faction.Frontier,Faction.FreeTowns,Faction.China};
            // Each pair up to the first blood, the other way round on the other map, and the last of them to the end. Then all four at once.
            for (int i=0;i<4;i++)
            for (int j=0;j<i;j++)
                Play(map==Siltline.District.RedSalt ? new[]{countries[i],countries[j]} : new[]{countries[j],countries[i]},whole:(i,j)==(3,2));
            Play(countries,whole:false);
            // In Conquest each of them also draws whose headquarters it goes for.
            Play(countries,whole:false,BattleMode.Conquest);
            // Two against two as well.
            Play(countries,whole:false,pairs:true);
            Play(countries,whole:false,BattleMode.Conquest,pairs:true);

            void Play(Faction[] armies,bool whole,BattleMode mode=BattleMode.TownControl,bool pairs=false)
            {
                int n=armies.Length;
                Skirmish Seat(int moved)
                {
                    var layout=Vale.Load(map);
                    var yards=(Vector2[])layout.homes.Clone();
                    var players=new Faction[4];
                    for (int i=0;i<n;i++) (layout.homes[(i+moved)%n],players[(i+moved)%n])=(yards[i],armies[i]);
                    return new Skirmish(layout,new MatchRules(mode,versus:true,alderFaction:players[0],thornFaction:players[1],
                        birchFaction:players[2],flintFaction:players[3],teamCount:n,aiMask:(1<<n)-1,townTarget:Town.Short,pairs:pairs),17);
                }
                Skirmish game=Seat(0),other=Seat(1);
                bool blood=false;
                while (game.Winner==0 && (whole || !blood))
                {
                    game.Tick();
                    other.Tick();
                    for (int i=0;i<n;i++)
                    {
                        int side=MatchRules.SideAt(i),seat=MatchRules.SideAt((i+1)%n);
                        var ours=game.Sections(side);
                        var theirs=other.Sections(seat);
                        bool same=ours.Count==theirs.Count && game.Score(side)==other.Score(seat);
                        for (int s=0;same && s<ours.Count;s++)
                        for (int k=0;same && k<ours[s].People.Length;k++)
                        {
                            var (a,b)=(ours[s].People[k],theirs[s].People[k]);
                            same=a.Position.Equals(b.Position) && a.Facing.Equals(b.Facing) && a.Health==b.Health && a.Ammo==b.Ammo && a.Target?.Key==b.Target?.Key;
                            blood|=a.Injuries>0;
                        }
                        Require(same,$"{armies[i]} at {game.Of(side).Yard} fights another battle under another player's number, first after {game.Seconds:F1} s");
                    }
                }
                Require(game.Winner==0 || MatchRules.IndexOf(other.Winner)==(MatchRules.IndexOf(game.Winner)+1)%n,"another player wins the same battle");
            }
        }

        // Two armies against two. Everything here also runs with four armies on their own, where it has to come out the other way.
        // Whoever starts at the yard stands as far ahead or behind in it as his opposite number in the yard across.
        static void EvenStarts()
        {
            foreach (var land in new[]{Siltline.District.Foundry,Siltline.District.RedSalt})
            foreach (int count in new[]{2,4})
            {
                var game=new Skirmish(Vale.Load(land),new MatchRules(BattleMode.TownControl,teamCount:count,aiMask:0),17);
                int compared=0;
                for (int seat=0;seat<count;seat+=2)
                {
                    int side=MatchRules.SideAt(seat);
                    var here=game.Sections(side); var there=game.Sections(-side);
                    for (int i=0;i<here.Count;i++)
                    {
                        Vector2 At(Section team) => team.Position-game.Of(team.Side).Yard;
                        if (At(here[i]).magnitude>40) continue;
                        ++compared;
                        Require((At(here[i])+At(there[i])).magnitude<.1f,$"{land}, {count} armies: {here[i].Role} of seat {seat} starts at {At(here[i])}, opposite {At(there[i])}");
                    }
                }
                Require(compared>=count,"no squad starts at a yard");
            }
        }

        static void TwoAgainstTwo(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl,teamCount:4,aiMask:0,pairs:true);
            foreach (var kept in new[]{rules,rules.With(rival:Difficulty.Easy,mode:BattleMode.Conquest),rules.WithFaction(2,Faction.China)})
                for (int i=0;i<4;i++)
                for (int j=0;j<4;j++)
                    Require(kept.Hostile(MatchRules.SideAt(i),MatchRules.SideAt(j))==((i+j)%2==1),$"seats {i} and {j} stand on the wrong sides");
            Require(!rules.SameArmies(rules.Armies(4,0)) && !rules.Armies(3,0,pairs:true).Pairs && rules.Armies(3,0,pairs:true).Hostile(1,2),"pairs without four armies");
            foreach (bool pairs in new[]{true,false})
            {
                Neighbours(pairs);
                SharedSight(pairs);
                SharedTown(pairs);
                SharedYard(pairs);
                LostAlly(pairs);
            }

            Skirmish Match(BattleMode mode,bool pairs) => new(vale,rules.With(mode:mode).Armies(4,0,pairs),17);

            // Two squads in plain sight of each other in the open.
            void Neighbours(bool pairs)
            {
                var game=Match(BattleMode.TownControl,pairs);
                var (at,far)=OpenGround(game,50);
                var alder=game.StageCheck(1,Role.Line,at);
                var birch=game.StageCheck(2,Role.Line,far);
                game.AdvanceSeconds(60);
                int hurt=alder.People.Concat(birch.People).Sum(p=>p.Injuries);
                Require(hurt==0==pairs,pairs ? $"allies shot at each other, {hurt} hits" : "strangers let each other live");
            }

            // Alder's squad meets Thorn's, a long way from any of Birch's.
            void SharedSight(bool pairs)
            {
                var game=Match(BattleMode.TownControl,pairs);
                var (at,far)=OpenGround(game,50);
                var watch=game.StageCheck(1,Role.Line,at);
                var enemy=game.StageCheck(-1,Role.Line,far);
                foreach (var p in watch.People) p.Ammo=0;
                bool Told(int side) => Array.Exists(enemy.People,p=>game.Desk(side).Contacts.ContainsKey(p.Key));
                Require(game.Wait(()=>Told(1),30) && Told(2)==pairs && !Told(-2),pairs ? "an ally wasn't told of the enemy" : "a stranger was told of the enemy");
            }

            // One street held by Alder and one by Birch.
            void SharedTown(bool pairs)
            {
                var game=Match(BattleMode.TownControl,pairs);
                var town=game.Towns[2];
                game.StageCheck(1,Role.Line,town.BlockCenter(0));
                game.StageCheck(2,Role.Line,town.BlockCenter(2));
                game.AdvanceTicks(2*Town.Seconds*Production.TicksPerSecond);
                Require((town.Owner==1)==pairs && (game.Score(1)>0)==pairs && (game.Score(2)>0)==pairs && game.Score(-1)==0,
                    $"a town with a squad of each belongs to {town.Owner}, points {game.Score(1)} and {game.Score(2)}");
                Require(!pairs || game.Score(1)==game.Score(2) && game.Rules.TownTarget==game.Rules.Armies(2,0).TownTarget,"allies don't share their points or play for another goal");
                if (!pairs) return;
                var desk=game.OwnDesk;
                var enemy=game.Teams(-1)[0].Leader;
                var at=town.BlockCenter(1);
                desk.Contacts[enemy.Key]=new Sighting(enemy.Key,game.Ticks,"Patrol",at,Vector2.up,Role.Line);
                Require(FieldHud.ScoreObjective(game)==(town,true) && FieldGame.ReportedThreat(game,town)==at,
                    "the score overlooked a report in a town scoring for the pair");
                desk.Contacts[enemy.Key]=new Sighting(enemy.Key,game.Ticks-Sighting.ReportLife,"Patrol",at,Vector2.up,Role.Line);
                Require(!FieldHud.ScoreObjective(game).defend,"an expired report kept the warning on the score");
                desk.Contacts.Remove(enemy.Key);
                // The report sets the two beside each other. What they have together counts once.
                game.DeclareWinner(1);
                var report=new BattleReport(game);
                Require(report.Parties.SequenceEqual(new[]{1,-1}) && report.Armies.Select(army=>army.Side).SequenceEqual(new[]{1,2,-1,-2}),
                    "the report tore the allies apart");
                Require(report.Armies.Select(army=>army.Towns).SequenceEqual(new[]{1,1,0,0}) && report.Curve[^1].scores.SequenceEqual(new[]{game.Score(1),0}),
                    "the report doesn't count the towns and points of a pair together");
                Require(report.Turn>=0 && report.Fastest,"the report took the winner's ally for an opponent");
            }

            // A squad of Alder and one of Birch in Thorn's empty yard. Then Alder's leaves, and Birch's goes on alone.
            void SharedYard(bool pairs)
            {
                var game=Match(BattleMode.Conquest,pairs);
                var yard=game.Of(-1).Sites[0];
                foreach (var team in game.Sections(-1)) Place(team,game.Of(-1).Yard+(game.Map.Size.Center-game.Of(-1).Yard).normalized*300);
                var first=game.StageCheck(1,Role.Line,yard.Position+Vector2.right*8);
                var second=game.StageCheck(2,Role.Line,yard.Position+Vector2.left*8);
                foreach (var team in new[]{first,second}) foreach (var p in team.People) p.Ammo=0;
                game.AdvanceSeconds(Site.CaptureSeconds/2);
                Require(yard.Capture>0==pairs,pairs ? "two allies in one yard stop each other" : "two enemies took a yard together");
                float before=yard.Capture;
                Place(first,game.Of(1).Yard);
                game.AdvanceSeconds(2);
                Require(yard.Capture>before,pairs ? "an ally starts all over" : "nobody takes an empty yard");
                game.AdvanceSeconds(Site.CaptureSeconds);
                int key=MatchRules.IndexOf(-1);
                Require(yard.Lost && game.Desk(2).SiteTaken(key) && (game.Desk(1).SiteTaken(key) || !pairs),"an army that took the yard, or its ally, wasn't told");
            }

            // Thorn loses its headquarters for good, then Flint.
            void LostAlly(bool pairs)
            {
                var game=Match(BattleMode.Conquest,pairs);
                void Fall(int side)
                {
                    var army=game.Of(side);
                    army.Sites[0].Lost=true;
                    army.Sites[0].Capture=1;
                    game.AdvanceSeconds(2);
                }
                Fall(-1);
                Require(game.Of(-1).Beaten && !game.Of(-2).Beaten && game.Winner==0,"one lost headquarters ended the battle for both");
                Fall(-2);
                Require(pairs ? game.Winner==1 && game.Result==Ending.BasesTaken : game.Winner==0 && game.Of(-2).Beaten,"the last alliance in command didn't win");
                foreach (int side in new[]{1,-1,2,-2})
                {
                    game.Viewer=side;
                    Require(!pairs || game.Relative(game.Winner)==(side>0 ? 1 : -1),"an army doesn't share the result of its ally");
                }
            }

            // Two places so far apart with nothing between them.
            static (Vector2 at,Vector2 far) OpenGround(Skirmish game,float apart)
            {
                var middle=game.Map.Size.Center;
                for (int ring=0;ring<20;ring++)
                for (int i=0;i<12;i++)
                {
                    var at=middle+Direction(i)*ring*20;
                    for (int k=0;k<12;k++)
                    {
                        var far=at+Direction(k)*apart;
                        if (game.Map.Size.Inside(at) && game.Map.Size.Inside(far) && game.Map.Routes.Free(at,Travel.Foot) && game.Map.Routes.Free(far,Travel.Foot) &&
                            game.Map.ClearView(at,.4f,far,.4f)) return (at,far);
                    }
                }
                throw new InvalidOperationException("Two against two: no open ground");
                static Vector2 Direction(int i) => new(Mathf.Cos(i*Mathf.PI/6),Mathf.Sin(i*Mathf.PI/6));
            }
        }

        static string Routes(Skirmish game)
        {
            var map=game.Map;
            Require(game.Towns.Count==5,map.Layout.Name+" town count");
            var path=new List<Vector2>();
            // Compare the slower of the two routes to distinct blocks from each yard.
            string legs="";
            float Approach(IReadOnlyList<Group> squads,Town town)
            {
                float longest=0;
                int assigned=0;
                for (int i=0;i<2;i++)
                {
                    var group=squads[i];
                    int block=town.Approach(group,assigned);
                    var at=group.Position;
                    Require((assigned & (1<<block))==0 && map.Routes.Plan(at,town.BlockCenter(block),Travel.Foot,path),
                        $"unreachable or repeated {town.Name} / {town.BlockName(block)} for {group.Call}");
                    assigned|=1<<block;
                    float length=0;
                    foreach (var p in path) { length+=Vector2.Distance(at,p); at=p; }
                    longest=Mathf.Max(longest,length);
                    legs+=$" {town.BlockName(block)} {town.BlockCenter(block)-town.Center} {length:F1}";
                }
                return longest;
            }
            string summary="";
            float west=0,east=0;
            var fromWest=new List<float>();
            var fromEast=new List<float>();
            foreach (var town in game.Towns)
            {
                Require(map.Routes.Free(town.Center,Travel.Foot),"blocked "+town.Name);
                for (int i=0;i<Town.BlockCount;i++)
                {
                    var inner=town.BlockCenter(i);
                    var outer=town.OuterPost(i);
                    Require(town.BlockAt(inner)==i && town.Contains(inner) && town.BlockAt(outer)==i &&
                        town.Contains(outer) && Vector2.Distance(inner,outer)>=16 &&
                        map.Routes.Reachable(inner,outer,Travel.Foot),
                        $"no second approach at {town.Name} {town.BlockName(i)}: {inner} / {outer}");
                }
                var buildings=map.Structures.FindAll(b=>town.Contains(b.Center));
                Require(buildings.Count>=2 && buildings.Exists(b=>Vector2.Distance(b.Center,town.Center)>20),
                    $"{town.Name} does not include its outer streets");
                foreach (var other in game.Towns)
                    Require(other==town || other.Name!=town.Name && Vector2.Distance(other.Center,town.Center)>80,
                        "duplicate or crowded: "+town.Name);
                legs+=$" | {town.Name}";
                float a=Approach(game.Groups,town),b=Approach(game.ResidentDesk.Units,town);
                west+=a; east+=b;
                fromWest.Add(a);
                fromEast.Add(b);
                summary+=$" {town.Name} {a:F0}/{b:F0}m";
            }
            Require(Mathf.Abs(fromWest[0]-fromEast[4])<=8 && Mathf.Abs(fromWest[1]-fromEast[3])<=5 &&
                Mathf.Abs(fromWest[2]-fromEast[2])<=4,"uneven opening routes:"+summary+legs);
            Require(Mathf.Abs(fromWest[3]-fromEast[1])<=10 && Mathf.Abs(fromWest[4]-fromEast[0])<=25 &&
                Mathf.Abs(west-east)<=.03f*Mathf.Min(west,east),"uneven cross-map routes:"+summary+legs);
            return map.Layout.Name+":"+summary+Yards(game);
        }

        static void HomeGround(Skirmish game)
        {
            var cost=ControlHistory.Costs(game.Map);
            var field=new ControlHistory(game.Map.Width/ControlHistory.Cell,game.Map.Height/ControlHistory.Cell);
            foreach (var army in game.Armies)
            {
                var site=army.Sites[0];
                bool Cover(float reach)
                {
                    field.Seeds.Clear();
                    field.Presence(cost,site.Position,reach,true);
                    return field.Survey(cost,ref field.Seeds);
                }
                float build=Skirmish.BaseReach(site);
                Cover(build);
                int before=Area(field);
                Require(Cover(ControlHistory.YardReach),"yard change missed the survey");
                int after=Area(field);
                Require(after>before && !Cover(ControlHistory.YardReach) &&
                    Cover(build) && Area(field)==before,"home survey lost its boundary on repeat or withdrawal");
                Debug.Log($"HOME {game.Map.Layout.Id} side {army.Side}, headquarters alone {before} to {after} cells");
            }
        }

        static int Area(ControlHistory field) => field.Strength.Count(s=>s.own>=ControlHistory.BorderLevel);

        static void HomeTerritory()
        {
            const int width=220,height=100,row=50,home=46,near=home+64,far=home+146;
            var cost=new byte[width*height];
            Array.Fill(cost,(byte)5);
            Array.Fill(cost,(byte)3,row*width,width);
            var field=new ControlHistory(width,height);
            Vector2 Point(int x,int offset=0) => new((x+.5f)*ControlHistory.Cell,(row+offset+.5f)*ControlHistory.Cell);
            int Cell(int x,int offset=0) => (row+offset)*width+x;
            int Gaps()
            {
                int gaps=0;
                // The two reports must meet across a strip 40 m off the road.
                for (int x=home;x<=near;x++)
                    if (field.At(Cell(x,10)).own<ControlHistory.BorderLevel) ++gaps;
                return gaps;
            }
            void Survey(float reach,byte[] help=null,bool patrol=false,bool raid=false)
            {
                field.Seeds.Clear();
                field.Presence(cost,Point(home),reach,true);
                if (patrol)
                {
                    field.Presence(cost,Point(near),Skirmish.PresenceReach,true,help);
                    field.Presence(cost,Point(far),Skirmish.PresenceReach,true,help);
                }
                if (raid) field.Presence(cost,Point(near,15),Skirmish.PresenceReach,false);
                field.Survey(cost,ref field.Seeds);
            }

            float old=Skirmish.BaseReach(new Site{Type=Works.ForwardBase,MainYard=true});
            Survey(old);
            int before=Area(field);
            Survey(old,patrol:true);
            int gap=Gaps();
            field.ResetDistrict();
            var support=field.YardSupport(cost,Point(home));
            Survey(ControlHistory.YardReach);
            int after=Area(field);
            Require(after>2*before && gap>0,"yard footprint did not grow beyond construction reach");
            Survey(ControlHistory.YardReach,patrol:true);
            Require(Gaps()>0,"a larger yard alone swallowed the road patrol");
            Survey(ControlHistory.YardReach,support,patrol:true);
            int flank=Cell(near,15);
            byte Zone()
            {
                var (own,foe)=field.At(flank);
                return FieldHud.Zone(own,foe);
            }
            Require(Gaps()==0 && Zone()==1 && field.At(Cell(far,15)).own<ControlHistory.BorderLevel &&
                field.At(Cell(far)).own>=ControlHistory.BorderLevel,"home road did not join or a distant patrol borrowed its reach");
            Survey(ControlHistory.YardReach,support,patrol:true,raid:true);
            Require(Zone()==3,"the linked patrol hid a live contest");
            Survey(0,patrol:true,raid:true);
            Require(Zone()==2,"losing the yard left its bonus on the flank");
            Survey(ControlHistory.YardReach);
            Require(Zone()==2,"old patrol ground recaptured the flank without a live report");
            Survey(ControlHistory.YardReach,support,patrol:true);
            Require(Zone()==1,"a returning patrol failed to recover the flank");
            Debug.Log($"Yard control: {before} to {after} cells, {gap} missing cells beside the road to zero");
        }

        static void Territory()
        {
            HomeTerritory();
            Front();
            var unit=new Sighting(0,100,"Observer",Vector2.zero,Vector2.right,Role.Line);
            var post=new Sighting(0,100,"Observer",Vector2.zero,Vector2.right,unit.Stats,post:0);
            var ink=new Color32(255,138,112,255);
            int later=unit.At+10*Production.TicksPerSecond;
            var faded=FieldHud.ReportInk(unit,later,false,ink);
            Require(faded.a>0 && faded.a<FieldHud.ReportInk(post,later,false,ink).a &&
                FieldHud.ReportInk(unit,unit.At,false,ink).Equals(ink) && FieldHud.ReportInk(unit,later,true,ink).Equals(ink),
                "The map treated an old street report like a fixed post or dimmed a live contact");

            (byte own,byte foe) claim=default;
            (byte own,byte foe) Survey(byte own,byte foe) => ControlHistory.HoldGround(ref claim,own,foe);

            var friendly=Survey(170,0);
            Require(Survey(0,0)==friendly,"departure erased friendly ground");
            Require(Survey(160,150)==(160,150),"overlap missed a contest");
            Require(Survey(0,0)==friendly,"a vanished contest erased or replaced the last owner");
            Require(Survey(0,159)==(0,159) && Survey(0,0)==(0,159),"enemy advance did not take and hold ground");
            Require(Survey(160,0)==(160,0),"friendly return left a stale enemy claim");

            // Opposing reports can approach the edge of a cell without ever contesting it.
            var left=Survey(160,127);
            var right=Survey(127,160);
            Require(FieldHud.Zone((left.own+right.own)*.5f,(left.foe+right.foe)*.5f)!=3,
                "uncontested reports left a permanent contested strip between them");

            const int width=27, height=9;
            var history=new ControlHistory(width,height);
            var cost=new byte[width*height];
            Array.Fill(cost,(byte)5);
            int end=cost.Length-1;
            bool Hear(params (int cell,int strength)[] reports)
            {
                var heard=new List<(int cell,int strength)>(reports);
                return history.Survey(cost,ref heard);
            }
            Hear((0,188),(0,156),(end,-180));
            // Eight diagonals cost seven each, then eighteen straight steps cost five.
            Require(history.Strength[end]==(42,180) && history.Strength[0]==(188,34),
                "control failed to cross the map in both directions");
            Require(Hear((0,188),(0,156),(0,-180)) && history.Strength[end]==(42,34) &&
                history.Strength[0]==(188,180),"moving one report left its old influence or displaced a stationary source");
            Hear((0,156));
            Require(history.Strength[end]==(10,0) && history.Strength[0]==(156,0),
                "expired reports still extended or contested control");

            history.ResetDistrict();
            for (int i=8;i<cost.Length;i+=width) cost[i]=255;
            Hear((end,-180));
            Require(history.Strength[0]==(0,0) && history.Strength[end]==(0,180),
                "a new district inherited control or spread it through a blocked column");
            int revision=history.Revision;
            Require(!Hear((end,-180)) && history.Revision==revision,"unchanged reports drew the front again");
            Hear((0,160));
            Hear((0,140));
            var live=new (ushort own,ushort foe)[cost.Length];
            var held=new (byte own,byte foe)[cost.Length];
            (byte own,byte foe) Read(int cell)
            {
                history.Read(live,held);
                return ControlHistory.Shown(live[cell],held[cell]);
            }
            Require(Read(0)==(160,0) && Read(end)==(0,180),"a weaker or departed report lost the ground it had claimed");
            history.ClearClaims();
            Require(Read(0)==(140,0) && Read(end)==(0,0),"a new observer kept the previous observer's stronger claim");
        }

        // The picture of the front on a small field, sixty metres from the ends of a line that runs north.
        static void Front()
        {
            const int width=48, height=40, cell=ControlHistory.Cell;
            var front=new FrontLine(width,height,1);
            void Survey(float border)
            {
                for (int i=0;i<front.Survey.Length;i++)
                {
                    int own=Mathf.Clamp(Mathf.RoundToInt(127+2*(border-(i%width+.5f)*cell)),0,254);
                    front.Survey[i]=((byte)own,(byte)(254-own));
                }
            }
            void Trace(float shown,bool fresh)
            {
                front.Begin(shown,fresh);
                while (!front.Trace()) {}
            }
            // Metres inside our ground (0) and theirs (1), and the same as last shown (2, 3).
            float Metres(int x,int y,int channel) => (front.Land[4*(y*width+x)+channel]-127.5f)/FrontLine.Steps;
            float Along(int x,int y)
            {
                int k=4*(y*width+x);
                return Mathf.Atan2(front.Teeth[k+1]-127.5f,front.Teeth[k]-127.5f)*FrontLine.Turn/(2*Mathf.PI);
            }
            float Apart(float a,float b) => Mathf.Abs(Mathf.Repeat(a-b+FrontLine.Turn/2,FrontLine.Turn)-FrontLine.Turn/2);
            // Metres of straight line around it. Teeth twelve metres apart grow from eight to eighteen.
            float Room(int x,int y)
            {
                int k=4*(y*width+x);
                float length=new Vector2(front.Teeth[k]-127.5f,front.Teeth[k+1]-127.5f).magnitude/127.5f;
                return Mathf.Pow((length-FrontLine.Least)/(1-FrontLine.Least),2)*FrontLine.Room;
            }

            Survey(98);
            Trace(1,true);
            Require(Mathf.Abs(Metres(21,20,0)-12)<.6f && Mathf.Abs(Metres(21,20,1)+12)<.6f && Mathf.Abs(Metres(27,20,1)-12)<.6f,
                "the front is not where both sides are equally strong");
            Require(Metres(21,20,2)==Metres(21,20,0) && Metres(27,20,3)==Metres(27,20,1),"a new match glided in from another front");
            float tooth=Along(24,20);
            Require(Mathf.Abs(Apart(Along(24,26),tooth)-24)<1.5f,"the teeth are not evenly spaced along the front");

            foreach (int i in new[]{10*width+40,10*width+41,11*width+40}) front.Survey[i]=(200,54);
            Trace(1,false);
            Require(Metres(40,10,1)>12,"an old report left a crumb of our ground behind their front");

            Survey(106);
            Trace(1,false);
            Require(Mathf.Abs(Metres(21,20,0)-20)<.6f && Mathf.Abs(Metres(21,20,2)-12)<.6f,"an advance did not start from the front on screen");
            Require(Apart(Along(25,20),tooth)<1.5f,"the teeth slid along a front that only moved forward");
            Survey(98);
            Trace(.5f,false);
            Require(Mathf.Abs(Metres(21,20,2)-16)<.6f,"a report during an advance made the front jump");

            // Their block, thirty-two metres wide, in the middle of our ground.
            for (int y=0;y<height;y++)
            for (int x=0;x<width;x++)
            {
                float inside=Mathf.Min(16-Mathf.Abs((x+.5f)*cell-48),16-Mathf.Abs((y+.5f)*cell-80));
                if (inside>-6) front.Blocks.Add((y*width+x,0,Mathf.FloorToInt(2*inside)));
            }
            void Hold(int holder,float border)
            {
                Survey(border);
                front.Holders[0]=holder;
                Trace(1,false);
            }
            Hold(FrontLine.They,170);
            Require(Mathf.Abs(Metres(8,20,1)-2)<.6f && Mathf.Abs(Metres(7,20,1)+2)<.6f && Metres(12,20,1)>12 && Metres(12,20,0)<-12,
                "a block does not end at its outline");
            Require(Room(8,20)>18 && Room(8,16)<8,"teeth stand in the corner of a block, or not on its side");
            Hold(FrontLine.We,170);
            Require(Metres(12,20,0)>12 && Metres(12,20,1)<-12 && front.Shares[FrontLine.They]<height*width/3,
                "a retaken block stayed with the enemy");
            Hold(FrontLine.Nobody,170);
            Require(Metres(12,20,0)<-12 && Metres(12,20,1)<-12 && front.Shares[FrontLine.Nobody]>=64,
                "a block without a report was given to a side");
            Hold(FrontLine.Fought,48);
            Require(front.Shares[FrontLine.Fought]>=64 && Mathf.Abs(Metres(11,20,0)-2)<.6f && Mathf.Abs(Metres(12,20,1)-2)<.6f,
                "the front left the block both sides are fighting for");
        }

        static void Place(Section team,Vector2 point)
        {
            foreach (var p in team.People) p.Put(point);
        }

        // These squads go there, and then so many seconds pass over the town.
        static void Pass(this Town town,List<Person> people,int seconds,params (Section team,Vector2 at)[] moves)
        {
            foreach (var (team,at) in moves) Place(team,at);
            town.SampleFor(people,seconds);
        }

        static Section Post(Battlefield map,List<Person> people,int side,Vector2 point,Role role=Role.Line)
        {
            var team=new Section(people.Count,side,Profile.Roster[(int)role],"Guard",point,-1,map,
                people.Count,faction:Faction.FreeTowns);
            Place(team,point);
            people.AddRange(team.People);
            return team;
        }

        // Whoever is there with a working weapon takes and holds a street. Trucks without one hold nothing.
        static void ArmedPosts(Battlefield map)
        {
            foreach (var role in new[]{Role.Medic,Role.Mortar,Role.Drone,Role.Tank,Role.IFV,Role.Warden})
            {
                var town=new Town(map,0);
                var block=town.Block(0);
                var at=town.BlockCenter(0);
                var people=new List<Person>();
                var crew=Post(map,people,2,at,role);
                var rival=Post(map,people,-1,map.Yard);
                town.SampleFor(people,Town.Seconds-1);
                Require(block.Claimant==2 && block.PhaseLeft==1,role+" did not claim the street");
                town.Pass(people,1,(rival,at));
                Require(block.Contested && block.PhaseLeft==1,role+" lost a live claim during a contest");
                town.Pass(people,1,(rival,map.Yard));
                Require(block.Owner==2 && block.Scoring==0,role+" failed to finish the capture on time");
                town.Pass(people,2,(crew,map.Yard));
                town.Pass(people,2,(crew,at));
                Require(block.Scoring==2 && !block.Empty && block.GraceUsed==1,role+" failed to relieve the post");
                town.Pass(people,2,(crew,map.Yard),(rival,at));
                town.Pass(people,2,(crew,at));
                Require(block.Contested && block.Owner==2,role+" failed to repel the attack");
                var report=new Group(crew.Id,crew.Call,crew.Stats,-1,2,crew.Side)
                    { People=Array.ConvertAll(crew.People,p=>new PersonReport(p,0)),LeaderSlot=crew.Leader.Slot,Present=crew.People.Length };
                Require(Town.Holds(report,0) && !Town.Holds(report,CommandPost.Expiry),role+" held the street in one book only");
            }
            foreach (var role in new[]{Role.Hauler,Role.Mole,Role.Ambulance})
            {
                var town=new Town(map,0);
                var people=new List<Person>();
                var truck=Post(map,people,2,town.BlockCenter(0),role);
                town.SampleFor(people,Town.Seconds);
                Require(town.Block(0).Owner==0 && town.Block(0).Claim==0 && Town.Guards(truck.Leader)==0,role+" took a street without a weapon");
            }
        }

        static void OppositeCorners(Battlefield map)
        {
            var town=new Town(map,2);
            var people=new List<Person>();
            var west=Post(map,people,1,town.BlockCenter(3));
            var east=Post(map,people,-1,town.BlockCenter(1));
            west.Accepted.Kind=east.Accepted.Kind=Intent.Move;
            west.Destination=town.BlockCenter(0);
            east.Destination=town.BlockCenter(2);
            west.People[1].Position=west.Destination;
            east.People[1].Position=east.Destination;
            town.Sample(people);
            Require(town.Block(0).Claim==0 && town.Block(2).Claim==0,"one scout took a corner");
            west.People[2].Position=west.Destination;
            east.People[2].Position=east.Destination;
            var report=new Group(east.Id,east.Call,east.Stats,-1,1,east.Side)
                { People=Array.ConvertAll(east.People,p=>new PersonReport(p,0)),LeaderSlot=east.Leader.Slot };
            report.ApplyOrder(east.Accepted,east.Destination);
            Require(town.HeldBlock(report,0,out _)==2 && town.HeldBlock(report,CommandPost.Expiry,out _)==-1,
                "a roll call credited the wrong corner or outlived its reports");
            for (int i=1;i<Town.Seconds;i++)
            {
                people.Reverse();
                town.Sample(people);
                Require(town.Block(0).Claim==i && town.Block(2).Claim==-i && town.Claimant==0 &&
                    town.Block(1).Claim==0 && town.Block(3).Claim==0,"arrival depended on corner or sample order");
            }
            town.Sample(people);
            Require(town.Block(0).Owner==1 && town.Block(2).Owner==-1,"opposite arrivals captured on different ticks");
        }

        // Stage both riders over their landing points. Nobody can use those
        // points before ClearSeat, even if a capture sample falls mid-descent.
        internal static void RopePresence()
        {
            static Section Drop(Skirmish game,int side,Vector2 at)
            {
                var carrier=game.StageCheck(side,Role.BlackHawk,at);
                float bed=game.Map.PhysicalHeight(at);
                carrier.Leader.Flight.SetLevel(bed+Laws.RopeHeight-carrier.Vehicle.Plates.Rope.Sill,bed);
                var pair=game.StageCheck(side,Role.Sniper,at);
                pair.Riding=carrier;
                foreach (var p in pair.People)
                {
                    p.SeatPassenger(carrier,p.Slot,game.Ticks);
                    p.Aboard=false;
                    p.TravelWith(at+Vector2.up*p.Slot,carrier.Leader.Facing);
                    p.Descent=new RopeSlide(game.Ticks,p.Slot+1,Laws.RopeHeight,game.Map.PhysicalHeight(p.Position),1);
                }
                return pair;
            }

            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Holdout,versus:true));
            var town=game.Wells;
            foreach (var unit in game.Sections(1)) unit.Safe=true;
            var truck=game.StageCheck(1,Role.Hauler,town.Center+Vector2.up*8);
            var guard=Drop(game,1,town.BlockCenter(0));
            var sample=new List<Person>(guard.People);
            var helper=guard.People[0];
            var patient=guard.People[1];
            var suspended=new PersonReport(helper,game.Ticks);
            game.Evacuate();
            town.Sample(sample);
            Require(game.EvacuationTruck<0 && town.Block(0).Claim==0 && !Town.CanHold(suspended),
                "a rider guarded a pickup or claimed a street from a rope");
            helper.ClearSeat();
            town.Sample(sample);
            Require(town.Block(0).Claim==0 && !Town.CanHold(suspended) && Town.CanHold(new PersonReport(helper,1)),
                "one landing counted twice or rewrote the earlier report");
            patient.ClearSeat();
            guard.Riding=null;
            game.Evacuate();
            town.Sample(sample);
            Require(game.EvacuationTruck==truck.Id && town.Block(0).Claim>0,"landed guards never took the post");

            var raid=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true));
            foreach (var unit in raid.Sections(1)) unit.Safe=true;
            var home=raid.Company.Sites[0];
            var team=Drop(raid,-1,raid.YardApproach(raid.ResidentDesk.Units[0],home));
            raid.AdvanceTicks(Production.TicksPerSecond);
            Require(home.Capture==0,"a descending team captured the base");
            helper=team.People[0];
            patient=team.People[1];
            patient.Wound(true,raid.Ticks);
            Require(!helper.AvailableForAid(raid.Ticks),"a rider offered to help before landing");
            helper.ClearSeat();
            team.HelpOwn(raid.Ticks);
            patient.ReceiveAid(1,helper,raid.Ticks);
            Require(patient.Helper==null && patient.Health==Condition.Unable,"treated a casualty still on the rope");
            patient.ClearSeat();
            team.Riding=null;
            team.HelpOwn(raid.Ticks);
            Require(patient.Helper==helper,"did not start care after landing");
            patient.ReceiveAid(1,helper,raid.Ticks);
            Require(patient.Health==Condition.Injured,"landed casualty could not receive care");
            raid.AdvanceTicks(Production.TicksPerSecond);
            Require(home.Capture>0,"landed infantry failed to capture");
        }

        static void Flags(Skirmish game)
        {
            OppositeCorners(game.Map);
            var flag=new Town(game.Map,0);
            var outside=flag.Center+Vector2.right*(Town.SearchRadius+1);
            var first=flag.BlockCenter(0);
            var next=flag.BlockCenter(1);
            var vehicle=game.Sections(-1)[2];
            Place(vehicle,first);
            var sample=new List<Person>(vehicle.People);
            var squad=Post(game.Map,sample,1,outside);
            squad.Accepted.Kind=Intent.Move;
            squad.Destination=first;
            var member=squad.People[1];
            member.Position=squad.People[2].Position=first;
            void NoVote(string reason)
            {
                flag.Sample(sample);
                Require(flag.Claim==0 && !flag.Contested,reason+" counted with a lone guard");
            }
            foreach (var health in new[]{Condition.Unable,Condition.Dead,Condition.Injured,Condition.Exhausted})
            {
                member.Health=health;
                NoVote(health.ToString());
            }
            member.Health=Condition.Fit;
            member.Duty=Duty.Evacuated;
            NoVote("evacuee");
            member.Duty=Duty.Waiting;
            squad.Isolated=true;
            NoVote("isolated section");
            squad.Isolated=false;
            member.SeatPassenger(vehicle,member.Slot,game.Ticks);
            NoVote("one man aboard, one on the ground");
            member.ClearSeat();
            squad.Safe=true;
            NoVote("retired section");
            squad.Safe=false;
            member.Position=outside;
            NoVote("outside the town");

            member.Position=first;
            squad.People[3].Position=squad.People[4].Position=next;
            flag.Sample(sample);
            sample.Reverse();
            flag.Sample(sample);
            Require(flag.Block(0).Claim==2 && flag.Block(1).Claim==0 && !flag.Receding &&
                flag.PhaseLeft==Town.Seconds-2,"split section voted twice or relied on its leader or sample order");
            squad.Accepted.Kind=Intent.Hold;
            flag.Sample(sample);
            Require(flag.Block(0).Claim==1 && flag.Block(1).Claim==0,"an even split without its leader still held a block");
            squad.People[5].Position=first;
            flag.Sample(sample);
            Require(flag.Block(0).Claim==2 && flag.Block(1).Claim==0,"a leader outside took the others off their block");
            squad.People[3].Position=first;
            squad.Leader.Position=next;
            flag.Sample(sample);
            Require(flag.Block(0).Receding && flag.Block(0).PhaseLeft==1 && flag.Block(1).Claim==1 &&
                !flag.Block(1).Receding && !flag.Receding && flag.Income==0,"section failed to shift to its leader's block");
            flag.SampleFor(sample,Town.Seconds);
            Require(flag.Held(1)==1 && flag.Owner==0 && flag.Scoring==0 && flag.Income==0,
                "one section earned town income");
            flag.Pass(sample,1,(squad,outside));
            Require(flag.Approach(game.Groups[0],0)==1 && flag.Approach(game.Groups[0],1<<1)!=1,
                "town order bypassed an empty post or sent both relief squads there");
            flag.SampleFor(sample,Town.Grace);
            Require(flag.Block(1).Abandoned && flag.Claim==0,"unguarded block survived its grace period");
            foreach (bool blue in new[]{true,false})
            {
                int side=blue?1:-1;
                for (int i=1;i<Town.Seconds;++i)
                {
                    flag.Advance(blue,!blue);
                    Require(flag.Claimant==side && flag.PhaseLeft==Town.Seconds-i,"capture switched sides during countdown");
                }
                flag.Advance(true,true);
                Require(flag.Contested && flag.Owner==0 && flag.Claim==side*(Town.Seconds-1) && flag.PhaseLeft==1,"contest did not freeze");
                flag.Advance(blue,!blue);
                Require(flag.SecureFor(side) && flag.Claimant==0 && flag.Scoring==0 && flag.Income==side,"capture boundary");
                flag.Advance(false,false);
                Require(flag.Empty && !flag.SecureFor(side) && flag.Scoring==side,"empty owned flag");
                flag.Advance(!blue,blue);
                Require(!flag.Empty && flag.VacantSeconds==1 && flag.Claimant==-side && flag.Income==0,
                    "paused grace masked a takeover");
                flag.Advance(!blue,blue);
                flag.Advance(false,false);
                Require(flag.Empty && flag.VacantSeconds==2 && flag.Receding && flag.Scoring==side,
                    "departing challenger failed to resume the same grace period");
                flag.Advance(blue,!blue);
                Require(flag.SecureFor(side) && !flag.Empty,"returning owner failed to secure the flag");
                flag.Advance(true,true);
                Require(flag.Scoring==0 && flag.Owner==side && flag.Income==0,"contested income");
                for (int i=1;i<Town.Seconds;++i) flag.Advance(!blue,blue);
                Require(flag.Owner==side && flag.Claimant==-side && flag.Scoring==0 && flag.Income==0 && flag.PhaseLeft==1,"neutralization timing");
                flag.Advance(!blue,blue);
                Require(flag.Owner==0 && flag.Claim==0 && !flag.Abandoned,"skipped neutral phase");
                for (int i=0;i<Town.Seconds;i++) flag.Advance(blue,!blue);
                for (int i=0;i<Town.Grace;i++) flag.Advance(false,false);
                Require(flag.Owner==side && flag.Scoring==side && flag.Income==0,"early abandonment");
                flag.Advance(!blue,blue);
                Require(flag.VacantSeconds==Town.Grace && flag.Scoring==0,"challenger renewed an empty flag");
                flag.Advance(blue,!blue);
                Require(flag.VacantSeconds==0 && flag.Scoring==side,"relief did not renew control");
                for (int i=0;i<Town.Grace;i++) flag.Advance(blue,!blue);
                for (int i=0;i<Town.Grace;i++) flag.Advance(false,false);
                Require(flag.VacantSeconds==Town.Grace && flag.Scoring==side && flag.Income==0,
                    "a full watch failed to restore the entire grace period");
                flag.Advance(false,false);
                Require(flag.Owner==0 && flag.Scoring==0 && flag.Abandoned,"unguarded town kept scoring");
                flag.Advance(false,false);
                Require(!flag.Abandoned,"empty town reported a second departure");
            }
            game.Company.Sites[0].Lost=game.Rival.Sites[0].Lost=true;
            Require(game.TownWinner()==0,"HQ shortcut");
        }

        static void FriendlyTown(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,teamCount:4,aiMask:0));
            // None of the four armies should need a local camera to hold its rear.
            for (int i=0;i<4;i++)
                game.StageCheck(MatchRules.SideAt(i),Role.Line,game.Towns[i].BlockCenter(0));
            game.AdvanceSeconds(Town.Seconds+1);
            for (int i=0;i<4;i++)
            {
                int side=MatchRules.SideAt(i);
                var flag=game.Towns[i];
                Require(flag.Held(side)==1 && flag.Owner==0 && game.Score(side)==0,
                    flag.Name+" counted an isolated squad as a perimeter");
                game.StageTownPatrol(side,flag);
            }
            game.Viewer=-2;
            game.AdvanceSeconds(1);
            for (int i=0;i<4;i++)
            {
                int side=MatchRules.SideAt(i);
                var flag=game.Towns[i];
                Require(flag.RequiredBlocks(side)==1 && flag.RequiredBlocks(-side)==2 && flag.Owner==side &&
                    flag.Held(side)==1 && flag.Scoring==side && game.Score(side)==1,
                    $"{flag.Name} after patrol: side {side}, ground {flag.FriendlyGround}, owner {flag.Owner}, held {flag.Held(side)}");
            }

            var town=game.Towns[0];
            var enemy=game.Teams(-1)[0].Leader;
            void Report(Vector2 point)
            {
                game.Headquarters.Receive(new Sighting(enemy.Key,game.Ticks,"Scout",point,Vector2.left,Role.Line),game.Ticks);
                game.AdvanceSeconds(1);
            }
            Report(town.Center+Vector2.up*220);
            Require(town.Scoring==1 && game.CompanyScore==2,"distant report stopped a safe town");
            Report(town.Center+Vector2.up*95);
            Require(town.Held(1)==1 && town.RequiredBlocks(1)==2 && town.Owner==0 && town.Income==0 &&
                game.CompanyScore==2,"a rival approach left one block paying");
            game.Headquarters.Contacts.Remove(enemy.Key);
            game.StageTownPatrol(1,town);
            game.AdvanceSeconds(1);
            Require(town.RequiredBlocks(1)==1 && town.Scoring==1 && game.CompanyScore==3,
                "retaking the approaches lost the already captured block");

            var people=new List<Person>();
            var guard=Post(game.Map,people,1,town.BlockCenter(0));
            var raiders=Post(game.Map,people,-1,town.BlockCenter(1));
            town.Sample(people);
            Require(town.Held(1)==1 && town.RequiredBlocks(1)==2 && town.Scoring==0,"fighting on a second street paid");
            town.Pass(people,1,(raiders,game.Rival.Yard));
            Require(town.Income==1,"clearing the street did not restore control");
            town.Pass(people,1,(guard,game.Company.Yard));
            var flags=new[]{town};
            Require(town.Empty && town.VacantSeconds==1 &&
                Town.Forecast(flags,Town.Grace,1,0)==(1,0,1,Town.Grace-1) &&
                Town.Forecast(flags,Town.Grace+1,1,0).winner==0,"single-block expiry or forecast");
            town.SampleFor(people,Town.Grace-1);
            Require(town.Scoring==1 && town.Income==0,"last grace point for a lone block");
            town.Sample(people);
            Require(town.Owner==0 && town.Abandoned && town.Scoring==0,"one block never expired");
            Require(game.Changes.Count==0,"the debrief was visible during play");
            game.DeclareWinner(1);
            int captured=(Town.Seconds+2)*Production.TicksPerSecond;
            int together=0,changes=0;
            foreach (var entry in game.Changes)
            {
                if (entry.Tick==captured)
                {
                    ++together;
                    for (int i=0;i<4;i++) Require(entry.Scores[i]==1,"partial or overwritten simultaneous scores");
                }
                if (entry.Index!=town.Index) continue;
                ++changes;
                int side=changes==2 ? 0 : 1;
                Require(entry.Owner==side && entry.Scoring==side && entry.Scores[0]==changes && entry.At==town.Center,
                    "lost, moved or duplicated the capture, loss or recovery");
            }
            Require(together==4 && changes==3,"the debrief missed a street changing hands");
            var report=new BattleReport(game);
            Require(report.Handovers.Count==4 && report.Handovers[report.Turn].Index==town.Index && report.Town==town.Index,
                "the report counted a loss of a second or missed where the battle turned");
            Debug.Log("Friendly perimeter: all four armies scored with one block, lost the bonus at the front, recovered and expired");
        }

        // Past the goal a lead wins only with the most towns, so the town that brings them ends the battle and the report names it.
        // Without them no lead wins, however large.
        // The hint of a town counts the same points as the score. Second by second, the lead changes when it says.
        static void Swing()
        {
            var draw=new System.Random(5);
            for (int n=0;n<4000;n++)
            {
                int sides=2+n%3, mine=draw.Next(sides), goal=1500;
                int[] scores=new int[sides], rates=new int[sides];
                for (int i=0;i<sides;i++) (scores[i],rates[i])=(draw.Next(goal),draw.Next(6));
                bool Leads(int t) { for (int i=0;i<sides;i++) if (i!=mine && scores[i]+rates[i]*t>=scores[mine]+rates[mine]*t) return false; return true; }
                bool Won(int t) { for (int i=0;i<sides;i++) if (i!=mine && rates[i]>0 && scores[i]+rates[i]*t>=goal) return true; return false; }
                bool leads=Leads(0);
                int change=0;
                for (int t=1;t<=goal && change==0;t++)
                {
                    if (Leads(t)!=leads) change=t;
                    if (!leads && Won(t)) break;
                }
                var (ahead,seconds)=Town.Swing(scores,rates,mine,goal);
                string state=$"{string.Join("/",scores)} at {string.Join("/",rates)} for side {mine}: {ahead} {seconds}, by counting {change}";
                if (leads) Require(change==0 ? ahead && seconds==0 : !ahead && seconds==change,"the lead does not last as told, "+state);
                else if (change>0) Require(ahead && seconds==change,"the lead comes at another time, "+state);
                else Require(!ahead,"a lead is promised that never comes, "+state);
            }
        }

        // His shot into a hull is told with the plate and the metres, and the battle's end counts the sides and rears.
        static void KillReports()
        {
            int flanked=0;
            foreach (var (face,toward) in new[]{ ("front",Vector2.left),("right flank",Vector2.down),("rear",Vector2.right) })
            {
                var flat=Vale.Load(Siltline.District.RedSalt);
                flat.props=Array.Empty<Vale.Prop>();
                Array.Clear(flat.levels,0,flat.levels.Length);
                var game=flat.Duel();
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var ours=game.StageCheck(1,Role.Tank,at+Vector2.left*120);
                var theirs=game.StageCheck(-1,Role.Tank,at);
                game.AdvanceTicks(3);
                var hull=theirs.Leader;
                hull.Facing=toward;
                hull.Wound(true,game.Ticks+1,theirs.Durability,source:new HitSource(ours.Leader,Weapon.Cannon,
                    ours.Position.World(game.Map.Elevation(ours.Position)+2),at.World(game.Map.Elevation(at)+1.5f)));
                game.Tick();
                var line=game.Headquarters.Log.Find(d => d.Kind==DeskUpdate.EnemyDestroyed);
                Require(line.Text!=null && line.Cause?.Face==face && line.Text.EndsWith($"Cannon, {face}, 120 m"),$"a hit on the {face} was told as '{line.Text}'");
                game.StageScores(game.Rules.TownTarget);
                var e=game.BattleEvents.Single(b => b.Kind==BattleOutcome.VehicleDestroyed);
                if (BattleReport.Deed(game,e) && e.Face!="front") ++flanked;
                Require(e.Face==face,$"the history kept {e.Face} for {face}");
            }
            Require(flanked==2,$"{flanked} of the side and rear kills count");
        }

        // Enemy soldiers our own people saw brought down are told in one line. One nobody has in sight writes nothing.
        static void DownTally()
        {
            foreach (bool seen in new[]{ true,false })
            {
                var flat=Vale.Load(Siltline.District.RedSalt);
                flat.props=Array.Empty<Vale.Prop>();
                Array.Clear(flat.levels,0,flat.levels.Length);
                var game=flat.Duel();
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var ours=game.StageCheck(1,Role.Line,at+Vector2.left*(seen ? 60 : 30));
                var theirs=game.StageCheck(-1,Role.Line,seen ? at : at+Vector2.right*900);
                game.AdvanceTicks(3);
                foreach (var man in theirs.People.Take(2)) man.Wound(true,game.Ticks+1,source:new HitSource(ours.Leader,BattleCause.Gunfire));
                game.AdvanceTicks(40*Production.TicksPerSecond);
                var lines=game.Headquarters.Log.FindAll(d => d.Kind==DeskUpdate.EnemyDown);
                if (!seen) Require(lines.Count==0,"an unseen man was counted: "+string.Join(", ",lines.Select(d => d.Text)));
                else Require(lines.Count>0 && lines[^1].Text.StartsWith(game.Groups[ours.Id].Call+" / ") && lines[^1].Text.EndsWith(" down"),
                    "the fall of two men in sight went untold");
            }
        }

        // Headquarters calls a change of who is on course to win once it has held, not who led first, and not twice.
        static void CourseCalls(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true),17);
            void Take(int side,int town)
            {
                for (int block=0;block<Town.FrontBlocks;block++)
                    game.StageCheck(side,Role.Line,game.Towns[town].BlockCenter(block));
                CheckStage.AdvanceWhileOpen(game,Town.Seconds+2);
                Require(game.Towns[town].Owner==side,$"side {side} didn't take {game.Towns[town].Name}");
            }
            string Calls(int side) => string.Join(" | ",game.Desk(side).Log.FindAll(d => d.Kind==DeskUpdate.Course).Select(d => d.Text));
            Take(-1,4);
            CheckStage.AdvanceWhileOpen(game,40);
            Require(Calls(1)=="" && Calls(-1)=="",$"the first lead was called as a turn: {Calls(1)} / {Calls(-1)}");
            Take(1,0);
            Take(1,1);
            CheckStage.AdvanceWhileOpen(game,60);
            var lost=game.Desk(-1).Log.FindAll(d => d.Kind==DeskUpdate.Course);
            Require(lost.Count==1 && lost[0].Urgent && lost[0].Text.Contains(" wins in "),"the turn against him was told as "+Calls(-1));
            Require(Calls(1).StartsWith("You win in "),"the turn for him was told as "+Calls(1));
        }

        static void LastTown(Vale vale)
        {
            BattleReport Fought(int points)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true),17);
                void Take(int side,int town)
                {
                    for (int block=0;block<Town.FrontBlocks;block++)
                        game.StageCheck(side,Role.Line,game.Towns[town].BlockCenter(block));
                    CheckStage.AdvanceWhileOpen(game,Town.Seconds+2);
                    Require(game.Towns[town].Owner==side,$"side {side} didn't take {game.Towns[town].Name}");
                }
                Take(1,0);
                Take(-1,4);
                game.StageScores(points,game.Rules.TownTarget);
                CheckStage.AdvanceWhileOpen(game,10);
                Require(game.Winner==0,"a lead won with as many towns as the enemy");
                Take(1,1);
                Require(game.Winner==1,"the most towns did not end the battle");
                return new BattleReport(game);
            }
            int goal=new MatchRules(BattleMode.TownControl).TownTarget;
            foreach (int points in new[]{goal+goal/4,3*goal})
            {
                var taken=Fought(points);
                Require(taken.Sealed && taken.Town==1,"the report missed the town that ended the battle");
            }
        }

        static void StreetFight(Battlefield map)
        {
            var town=new Town(map,2);
            var people=new List<Person>();
            // Two posts beyond the junction, with only the people actually
            // inside the house or down in the cut able to vote.
            var house=map.Structures.Find(b=>b.CanAdapt && b.Inside==0 && b.Holders.Length>=2 &&
                town.Contains(b.Center) && Vector2.Distance(town.Center,b.Center)>20);
            Require(house!=null,"no outer house at "+town.Name);
            int room=town.BlockAt(house.Center);
            var cut=town.BlockCenter((room+2)%Town.BlockCount);
            var watch=Post(map,people,1,map.Yard);
            var trench=Post(map,people,1,map.Yard);
            map.Excavate(cut-Vector2.right*2,cut+Vector2.right*2);
            int tick=0;
            for (int i=0;i<2;i++)
            {
                var p=watch.People[i];
                p.Position=p.Previous=house.Door;
                Require(p.Hold(map,house,1),"outer house refused a guard");
                for (int j=0;j<400 && !p.AtPost;j++) p.Step(map,++tick);
                Require(p.AtPost && town.BlockAt(p.Position)==room,"window outside its block");
                var guard=trench.People[i];
                guard.Position=guard.Previous=cut+Vector2.right*(i-.5f);
                guard.Step(map,++tick);
                Require(guard.InTrench,"no cover at the trench post");
            }

            int corner=(room+1)%Town.BlockCount;
            var street=town.BlockCenter(corner);
            var rival=Post(map,people,-1,street);
            Post(map,people,-1,town.BlockCenter((room+3)%Town.BlockCount));
            var birch=Post(map,people,2,map.Yard);
            var flint=Post(map,people,-2,map.Yard);
            birch.Leader.Position=flint.Leader.Position=street;
            town.SampleFor(people,Town.Seconds-1);
            var block=town.Block(corner);
            Require(block.Claim==1-Town.Seconds && !block.Contested,"two lone scouts pooled a vote");
            town.Pass(people,1,(birch,street),(flint,street));
            people.Reverse();
            town.Sample(people);
            Require(block.Contested && block.PhaseLeft==1 && block.Scoring==0 && town.Held(1)==2 &&
                town.Held(-1)==1 && town.Scoring==1 && town.Income==1,
                "a three-way contest stopped scoring in the house and trench");
            town.Pass(people,1,(birch,map.Yard),(flint,map.Yard));
            Require(block.Owner==-1 && block.Scoring==0 && town.Scoring==1 && town.Income==0,
                "last block skipped its first full second");
            town.Sample(people);
            Require(town.Held(1)==2 && town.Held(-1)==2 && town.Scoring==0 && town.Owner==0,
                "a 2-2 split paid a point");

            town.Pass(people,2,(rival,map.Yard),(birch,street));
            Require(block.Claim==2 && town.Scoring==1,"challenge failed to break a tied town");
            town.Pass(people,1,(birch,map.Yard));
            Require(block.Empty && block.Receding && block.PhaseLeft==1 && town.Scoring==0,
                "retreat failed to restore the tied block during recovery");
            town.SampleFor(people,Town.Grace-2);
            var pace=Town.Forecast(new[]{town},2,0,0);
            Require(block.VacantSeconds==Town.Grace-1 && pace==(0,0,1,3),
                "forecast missed an idle town becoming payable after a single block expired");
            town.Sample(people);
            Require(town.Scoring==0 && town.Income==1,"grace stopped one second early");
            town.Sample(people);
            Require(block.Abandoned && town.Scoring==1 && town.Held(-1)==1,"grace expired across blocks");
            town.Pass(people,Town.Seconds+1,(rival,street));
            Require(town.Held(-1)==2 && town.Scoring==0 && town.Income==0,"relief failed to retake the block");
        }

        static void TownLead(Battlefield map)
        {
            var flags=new Town[4];
            for (int i=0;i<flags.Length;i++)
            {
                flags[i]=new Town(map,i);
                for (int t=0;t<Town.Seconds;t++) flags[i].Advance(i<2,i>=2);
            }
            var rates=new int[2];
            int Win(int a,int b) => Town.TownWinner(flags,new[] {a,b},100,out _);
            Require(Win(100,90)==0 && Win(149,98)==0 && Win(149,150)==0 && Win(150,150)==0 && Win(900,150)==0,
                "points alone won with as many towns as the enemy");
            Require(Town.Forecast(flags,100,new[] {99,98},rates).winner==0 &&
                Town.Forecast(flags,100,new[] {99,99},rates).winner==0,
                "promised a winner while both hold as many towns");

            // Red leads at the goal, but Blue holds two towns and can pass it.
            var three=new[] {flags[0],flags[1],flags[2]};
            Require(Town.Forecast(three,100,new[] {95,100},rates)==(1,6),
                "projected the points leader instead of the side catching up");
            flags[1].Advance(true,true);
            Require(flags[1].Income==0 && Town.TownWinner(three,new[] {100,99},100,out _)==1 &&
                Town.TownWinner(three,new[] {100,100},100,out _)==0,"contested holder or tied points");

            var two=new[] {flags[0],flags[2]};
            for (int t=1;t<Town.Grace;t++) flags[2].Advance(false,false);
            var scores=new[] {99,90};
            Require(Town.Forecast(two,100,scores,rates)==(1,2) &&
                Town.Forecast(two,100,scores,rates,projectExpiry:false).winner==0,
                "expired before the last payment or revealed an empty town");
            for (int t=1;t<=2;t++)
            {
                two[0].Advance(true,false);
                two[1].Advance(false,false);
                scores[0]+=two[0].Scoring;
                scores[1]-=two[1].Scoring;
                Require(Town.TownWinner(two,scores,100,out _)==(t==1 ? 0 : 1),
                    "forecast disagreed with the actual loss of a flag");
            }
        }

        // Compare the HUD forecast to actual payments and match resolution.
        // Each flag is either held continuously or already empty for N seconds.
        static void Forecast(Battlefield map)
        {
            var rules=new MatchRules(BattleMode.TownControl,townTarget:Town.Long);
            void Race(int blueLeft,int redLeft,params (int side,int empty)[] posts)
            {
                int blue=rules.TownTarget-blueLeft,red=rules.TownTarget-redLeft;
                var flags=new Town[posts.Length];
                for (int i=0;i<flags.Length;i++)
                {
                    var flag=flags[i]=new Town(map,i);
                    var (side,empty)=posts[i];
                    for (int k=0;k<Town.Seconds;k++) flag.Advance(side>0,side<0);
                    for (int k=0;k<empty;k++) flag.Advance(false,false);
                }
                var pace=Town.Forecast(flags,rules.TownTarget,blue,red);
                for (int t=1;t<=2*rules.TownTarget+Town.Grace;t++)
                {
                    int a=blue,b=red;
                    for (int i=0;i<flags.Length;i++)
                    {
                        var (side,empty)=posts[i];
                        flags[i].Advance(empty==0 && side>0,empty==0 && side<0);
                        if (flags[i].Scoring>0) blue++;
                        if (flags[i].Scoring<0) red++;
                    }
                    if (t==1) Require(blue-a==pace.blue && red-b==pace.red,"wrong next payout");
                    int outcome=Town.TownWinner(flags,new[]{blue,red},rules.TownTarget,out _);
                    if (outcome==0) continue;
                    Require(pace.seconds==t && pace.winner==outcome,
                        $"projected {pace} but got {outcome} after {t}s");
                    return;
                }
                Require(pace.winner==0,$"invented winner {pace}");
            }
            Race(Town.Long,Town.Long,(1,0));
            Race(2,1,(1,0),(1,0),(-1,0)); // equal at goal, lead a second later
            Race(1,1,(1,0),(-1,0),(-1,0)); // same second, rival overshoots
            Race(1,1,(1,0),(-1,0)); // stays tied
            Race(1,1,(1,Town.Grace-1),(-1,0)); // expiry breaks the tie
            Race(1,1,(1,Town.Grace-1),(1,Town.Grace-1),(-1,0)); // winning points expire together
            Race(0,0,(1,0),(-1,Town.Grace-1)); // at goal, one more tie before the lead
            Race(-1,-1,(1,Town.Grace-1),(-1,Town.Grace-1)); // tied above goal, both stop
            Race(10,5,(1,Town.Grace-1),(1,Town.Grace-3),(1,0),(-1,0));
            Race(3,2,(1,Town.Grace-2),(-1,Town.Grace)); // all income expires
        }

        // The report shows a town changing hands once, however often its streets swing within a minute.
        static void Handovers(Battlefield map)
        {
            Town Held(int side)
            {
                var town=new Town(map,0);
                var guards=new List<Person>();
                if (side!=0) for (int block=0;block<Town.FrontBlocks;block++) Post(map,guards,side,town.BlockCenter(block));
                town.SampleFor(guards,Town.Seconds+1);
                Require(town.Owner==side,"staged town has another owner");
                return town;
            }
            var (ours,theirs,empty)=(Held(1),Held(-1),Held(0));
            const int beat=Production.TicksPerSecond;
            string Kept(params (int second,Town town)[] changes) => string.Join(" ",
                BattleReport.Kept(changes.Select(c=>new Skirmish.Change(c.second*beat,c.town,new int[2])),60*beat)
                    .Select(h=>$"{h.Tick/beat}:{h.Before}>{h.Owner}"));
            void Reads(string expected,string kept) => Require(kept==expected,$"the report reads {kept} for {expected}");
            Reads("10:0>1 130:1>-1",Kept((10,ours),(100,empty),(130,theirs)));
            Reads("10:0>1 100:1>0 200:0>-1",Kept((10,ours),(100,empty),(200,theirs)));
            Reads("10:0>1",Kept((10,ours),(100,theirs),(130,ours)));
            Reads("10:0>1 100:1>0",Kept((10,ours),(100,empty)));

            // An army can lose any number of forward bases for good. The report still ends, and shows them while they fit.
            List<BattleReport.Handover> Lost(int bases) => BattleReport.Row(Enumerable.Range(0,bases).Select(i=>
                new Skirmish.Change((60+i)*beat,Skirmish.Stake.Base,i,1,default,-1)).ToArray(),Town.Seconds*beat,60*60*beat);
            Require(Lost(14).Count==14,"the report left out bases that fit in its row");
            Require(Lost(15) is { Count:1 } main && main[0].Index==0,"the report lost the headquarters among the forward bases");

            // Letters and flags that stand too close move apart, in order and inside their row.
            var row=new List<float> { 2,3,40,70,71,72,99 };
            FieldHud.Spread(row,10,5,95);
            for (int i=1;i<row.Count;i++) Require(row[i]-row[i-1]>=9.99f,"two letters of the report cover each other");
            Require(row[0]>=5 && row[^1]<=95.01f && Mathf.Approximately(row[2],40),"a letter left its row or moved without need");
        }

        static void FourForces(Battlefield map)
        {
            var flags=new Town[5];
            var guards=new List<Person>();
            var first=new Section[flags.Length];
            for (int i=0;i<flags.Length;i++)
            {
                var flag=flags[i]=new Town(map,i);
                int side=MatchRules.SideAt(Math.Min(i,3));
                first[i]=Post(map,guards,side,flag.BlockCenter(0));
                Post(map,guards,side,flag.BlockCenter(1));
            }
            foreach (var flag in flags)
                flag.SampleFor(guards,Town.Seconds+1);
            int goal=new MatchRules(BattleMode.TownControl,teamCount:4).TownTarget;
            var rates=new int[4];
            var pace=Town.Forecast(flags,goal,new int[4],rates);
            Require(pace.winner==-2 && pace.seconds==(goal+1)/2,"two paying towns missed the four-army finish");
            Require(Town.TownWinner(flags,new[] {99,99,99,100},100,out _)==-2 &&
                Town.TownWinner(flags,new[] {100,99,99,99},100,out _)==0,
                "two flags against three singletons must decide only for their holder");
            // Flint keeps the fifth town during a contest.
            flags[4].Advance(true,true);
            flags[4].Sample(guards);

            var scores=new[]{100,100,100,96};
            pace=Town.Forecast(flags,100,scores,rates);
            Require(rates[0]==1 && rates[1]==1 && rates[2]==1 && rates[3]==2 &&
                pace.winner==-2 && pace.seconds==5,"fourth force failed to pass three tied leaders");
            for (int i=1;i<Town.Grace;i++) flags[4].Advance(false,false);
            Require(Town.Forecast(flags,100,scores,rates).winner==0,"expired flag broke a lasting tie");
            scores[1]=99;
            for (int i=1;i<Town.Grace;i++) flags[0].Advance(false,false);
            foreach (int near in new[]{100,68})
                Require(Town.Forecast(flags,near,scores,rates).winner==0,"one of three singletons won without the most towns");

            var birch=flags[2];
            Require(birch.SecureFor(2) && !birch.SecureFor(1),"rival Free Towns shared control");
            birch.Pass(guards,1,(first[0],birch.BlockCenter(0)));
            Require(birch.Contested && birch.Scoring==0 && birch.Held(2)==1 && birch.Block(0).Contested,
                "Alder and Birch shared a block or the contest stopped the other block");
            birch.Pass(guards,1,(first[2],flags[0].BlockCenter(0)));
            Require(birch.Claimant==1 && birch.Claim==1,"wrong attacker at Birch");
            birch.Pass(guards,1,(first[0],flags[0].BlockCenter(0)),(first[3],birch.BlockCenter(0)));
            Require(birch.Claim==0 && birch.Income==0 && !birch.SecureFor(2),
                "changing attackers transferred progress or resumed scoring");
            birch.SampleFor(guards,Town.Seconds);
            Require(birch.Owner==0 && birch.Scoring==0 && birch.Block(0).Owner==0 && birch.Block(1).Owner==2,
                "Flint skipped neutralization or took the other block");
        }

        static void Counterattack(Battlefield map,int army)
        {
            int side=MatchRules.SideAt(army), third=MatchRules.SideAt((army+2)%4);
            var town=new Town(map,2);
            var people=new List<Person>();
            var left=town.BlockCenter(0);
            var right=town.BlockCenter(1);
            var post=town.Block(0);
            var guard=Post(map,people,side,left);
            var rear=Post(map,people,side,right);
            var assault=Post(map,people,-side,map.Yard);
            var reserve=Post(map,people,-side,map.Yard);
            town.SampleFor(people,Town.Seconds);
            town.Pass(people,Town.Grace-1,(guard,map.Yard));
            town.Pass(people,1,(guard,left));
            Require(town.SecureFor(side) && town.Income==side && town.Scoring==side,
                "relief left a staffed town counting down");
            town.Pass(people,1,(guard,map.Yard));
            Require(town.VacantSeconds==Town.Grace && town.Scoring==side && town.Income==0,
                "a passing squad renewed the vacancy grace");
            town.Pass(people,4,(guard,left));
            town.Pass(people,1,(guard,map.Yard));
            var scores=new int[4];
            var rates=new int[4];
            var flags=new[]{town};
            Require(town.VacantSeconds==Town.Grace-2 && Town.Forecast(flags,2,scores,rates)==(side,2) &&
                rates[army]==1 && Town.Forecast(flags,3,scores,rates).winner==0,
                "partial relief and the projected points disagree");

            town.Pass(people,Town.Seconds-1,(assault,left),(reserve,left));
            Require(post.Owner==side && post.Claimant==-side && post.PhaseLeft==1 && town.Scoring==0,
                "stacking attackers sped up neutralization");
            town.Pass(people,1,(guard,left));
            Require(post.Contested && post.Receding && post.PhaseLeft==Town.Seconds-2 && town.Income==0,
                "defenders failed to push back the attack");
            people.Reverse();
            town.SampleFor(people,Town.Seconds-2);
            Require(post.Claimant==0 && post.Contested && town.Scoring==0 && post.Owner==side,
                "the last attacker kept a claim or a contested street paid");
            town.Pass(people,1,(assault,map.Yard),(reserve,map.Yard));
            Require(town.SecureFor(side) && town.Scoring==side,"failed to resume scoring after defence");
            town.Pass(people,1,(guard,map.Yard));
            Require(town.VacantSeconds==Town.Grace-1,"fighting restored vacancy time");

            town.Pass(people,Town.Seconds,(rear,map.Yard),(assault,left),(reserve,right));
            Require(town.Owner==0 && post.Owner==0 && town.Income==0,"attack skipped the neutral phase");
            town.SampleFor(people,3);
            Place(assault,map.Yard);
            var rivals=Post(map,people,third,left);
            var raiders=Post(map,people,-third,left);
            town.Sample(people);
            Require(post.Contested && post.Claimant==-side && post.Receding && post.PhaseLeft==2,
                "two rivals froze an absent army's claim");
            town.SampleFor(people,2);
            Require(post.Claimant==0 && post.Owner==0,"a rival inherited the abandoned claim");
            town.Pass(people,Town.Seconds,(assault,left),(rivals,map.Yard),(raiders,map.Yard));
            Require(town.Owner==-side && town.Income==-side && town.Scoring==0,"attack failed to take both blocks");
            town.Sample(people);
            Require(town.Scoring==-side && town.SecureFor(-side),"new holder failed to score");
            town.Pass(people,2*Town.Seconds,(assault,map.Yard),(reserve,map.Yard),(guard,left),(rear,right));
            Require(town.Owner==side && town.Scoring==0 && town.Income==side,"recapture timing differed");
            town.Sample(people);
            Require(town.Scoring==side && town.SecureFor(side),"recaptured town failed to score");
            town.Pass(people,1,(guard,map.Yard));
            Require(town.VacantSeconds==1,"a recapture inherited the previous holder's vacancy");
        }

        static void FullTruck()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var truck=game.StageCheck(1,Role.Hauler,at);
            var report=game.Groups[truck.Id];
            int seat=0;
            while (seat<report.Seats)
            {
                var squad=game.StageCheck(1,Role.Line,at);
                squad.Riding=truck;
                foreach (var p in squad.People) p.SeatPassenger(truck,seat++,game.Ticks);
            }
            Require(seat==report.Seats && game.DropClear(report,at),"full truck has no room to unload");
            var driver=game.StageCheck(1,Profile.Crewman,at);
            driver.Riding=truck;
            driver.Leader.LeftHull=truck.Leader;
            driver.Leader.SeatPassenger(truck,-1,game.Ticks);
            Require(game.DropClear(report,at),"driver leaving the cab occupied a passenger exit");
        }

        // The reserve used to turn towards the crossroads, then back home when the next squad arrived.
        static void OpeningGuard(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),1);
            game.Tick();
            var rear=game.Towns.OrderBy(t=>(t.Center-game.Rival.Yard).sqrMagnitude).First();
            var order=game.Resident.Orders.First(d=>d.Kind==Directive.Move && rear.Contains(d.Point) &&
                game.Desk(-1).Units[d.Group].Stats.CanCapture);
            var guard=game.Sections(-1)[order.Group];
            while (game.Ticks<Commander.AdvanceTicks && !rear.Contains(guard.Position))
            {
                game.Tick();
                Require(!game.Resident.Orders.Exists(d=>d.Group==guard.Id && d.Kind is Directive.Move or Directive.Garrison &&
                    !rear.Contains(d.Point)),"opening guard diverted from "+rear.Name);
            }
            Require(rear.Contains(guard.Position),"opening guard never reached "+rear.Name);
        }

        static void OpeningChoices(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl);
            var targets=new HashSet<int>();
            // Only a commander with a gun to watch a flank has a second way to open, and not every one brings a gun.
            for (int seed=1;seed<=24 && targets.Count<2;seed++)
            {
                var game=new Skirmish(vale,rules,seed);
                game.Tick();
                var ai=game.Resident;
                int town=ai.OpeningTown;
                Require(town>=0 && ai.Orders.Exists(d=>d.Kind==Directive.Board && ai.RidingTo(d.Group,town)),
                    $"No patrol boarded for the opening town on {vale.Name}, seed {seed}");
                targets.Add(town);
                var hidden=new Skirmish(vale,rules,seed);
                hidden.StageCheck(1,Role.Tank,hidden.Company.Yard);
                hidden.Tick();
                Require(hidden.Resident.OpeningTown==town && hidden.Resident.Orders.SequenceEqual(ai.Orders),
                    "An unseen tank at the enemy yard changed opening orders");
            }
            Require(targets.Count>1,"Every patrol opened on the same town in "+vale.Name);
        }

        // Replay the same desk with only the enemy's perimeter or a house conversion changed.
        static void FogOrders(Vale vale)
        {
            var map=new Battlefield(vale,out var survey);
            bool city=vale.Id==Siltline.District.Foundry;
            var towns=Enumerable.Range(0,vale.towns.Length).Select(i=>new Town(map,i)).ToArray();
            var flag=towns[0];
            flag.MapApproaches(map,ControlHistory.Costs(map));
            for (int i=0;i<=Town.Seconds;i++) flag.Advance(true,false);
            Commander Planner() => new(new Force(-1,map.Opposite,"Test",0),survey,map.Structures,towns:towns) { ForecastLeft=15*60 };

            const int tick=14001;
            List<Direction> March()
            {
                var desk=new CommandPost();
                var at=city ? new Vector2(420.625f,339.75f) : new Vector2(328.5f,296.75f);
                CheckStage.Station(desk,map,Role.Line,at,tick);
                CheckStage.Station(desk,map,Role.Line,at+Vector2.right*4,tick);
                var ai=Planner();
                ai.Think(desk,tick,false);
                return ai.Orders;
            }
            var before=March();
            var need=flag.Reported(-1,tick).Required(1);
            Require(before.Count==2 && flag.Scoring==1 && flag.Reported(-1,tick).Seen==0 && flag.RequiredBlocks(1)==Town.FrontBlocks,
                "missing march on an unseen paying flag");
            var ground=new ControlHistory(map.Width/ControlHistory.Cell,map.Height/ControlHistory.Cell);
            foreach (int cell in flag.perimeter) ground.Strength[cell]=(ControlHistory.BorderLevel,0);
            ground.ClearClaims();
            flag.Survey(new[]{ground});
            Require(flag.RequiredBlocks(1)==1 && flag.Reported(1,tick).Required(1)==1 && flag.Reported(-1,tick).Required(1)==need &&
                before.SequenceEqual(March()),"an unseen enemy perimeter changed the town estimate or orders");

            List<Direction> Hunt()
            {
                var desk=new CommandPost();
                var at=city ? new Vector2(602,506.7f) : new Vector2(616,499.2f);
                var tank=city ? new Vector2(622,563.641f) : new Vector2(643.5f,549.5f);
                CheckStage.Station(desk,map,Role.AntiArmor,at,2);
                // Somebody else holds the street, or the team would keep its post.
                CheckStage.Station(desk,map,Role.Line,at+Vector2.right*4,2);
                desk.Receive(new Sighting(501,2,"Tank",tank,Vector2.left,Role.Tank),2);
                var ai=Planner();
                ai.Think(desk,2,false);
                return ai.Orders;
            }
            var hunt=Hunt();
            var order=hunt.Single(d=>d.Kind==Directive.Garrison && d.Reason=="Hunt armour");
            var house=map.Structures[order.Building];
            house.Service=new Site { Host=house,Position=house.Center,Type=Works.Depot,Side=1 };
            var surveyed=survey.Structures[house.Id];
            Require(surveyed.Service==null && surveyed.SightMap==survey && surveyed.Door==house.Door &&
                surveyed.Holders!=house.Holders,"a converted house leaked into the starting survey");
            Require(hunt.SequenceEqual(Hunt()),"an unseen depot changed the launcher team's orders");
            house.Service.ReportedTo=1<<MatchRules.IndexOf(-1);
            Require(!Hunt().Exists(d=>d.Kind==Directive.Garrison && d.Building==house.Id),"the team ignored a reported depot");

            foreach (var span in map.Bridges)
            {
                if (!span.Open) continue;
                span.Strength=0;
                map.ChangeBridge(span);
                Require(!map.Bridge(span.Center) && survey.Bridge(span.Center) &&
                    survey.DeckAt(span.Center)==survey.Bridges[span.Id],"an unreported bridge loss reached the planner");
            }
        }

        static void StreetGuard(Battlefield map)
        {
            var town=new Town(map,4);
            var at=town.BlockCenter(1);
            var desk=new CommandPost();
            var team=CheckStage.Station(desk,map,Role.AntiArmor,at,1);
            var guard=desk.Units[team.Id];
            var ai=map.Planner(new Force(-1,map.Opposite,"Guard",0),map.Structures,towns:new[]{town});
            foreach (var p in team.People) p.Suppress(at+Vector2.up*40,Laws.Startle,2);
            CheckStage.ReportAt(desk,team,at,3);
            Require(guard.UnderFire && !guard.PinnedDown,"missing fire on the street");
            guard.ApplyOrder(new OrderDetails { Kind=Intent.Hold },at);
            ai.Think(desk,3,false);
            Require(!ai.Orders.Exists(d=>d.Group==guard.Id),"an explicit hold sent the guard indoors");
            guard.ApplyOrder(default,at);
            ai.Think(desk,4,false);
            Require(ai.Orders.Exists(d=>d.Group==guard.Id && d.Kind==Directive.Garrison &&
                town.BlockAt(d.Point)==1 && Vector2.Distance(d.Point,at)<=Skirmish.BuildingStandoff),
                "idle guard left in the street beside an empty house under fire");
        }

        // A tank stands outside the town. With another squad on the same block the launcher team goes after it, alone it
        // keeps the post.
        static void LastGuard(Vale vale)
        {
            var map=new Battlefield(vale);
            var towns=new[]{new Town(map,0),new Town(map,1)};
            bool Leaves(Town town,int block,Vector2 tank,bool relieved)
            {
                var desk=new CommandPost();
                var at=town.BlockCenter(block);
                var team=CheckStage.Station(desk,map,Role.AntiArmor,at,2);
                if (relieved) CheckStage.Station(desk,map,Role.Line,at+Vector2.right*4,2);
                desk.Receive(new Sighting(501,2,"Tank",tank,Vector2.left,Role.Tank),2);
                var ai=map.Planner(new Force(-1,map.Opposite,"Guard",0),map.Structures,towns:towns);
                ai.Think(desk,2,false);
                return ai.Orders.Exists(d=>d.Group==team.Id && d.Reason=="Hunt armour" && town.BlockAt(d.Point)!=block);
            }
            int hunts=0;
            foreach (var town in towns)
                for (int block=0;block<Town.BlockCount;block++)
                    foreach (var way in new[]{Vector2.right,Vector2.up,Vector2.left,Vector2.down})
                    {
                        var tank=town.Center+way*90;
                        if (!Leaves(town,block,tank,true)) continue;
                        ++hunts;
                        Require(!Leaves(town,block,tank,false),$"the last squad left block {block} of {town.Name} to hunt a tank at {tank}");
                    }
            Require(hunts>0,"no launcher team ever left a relieved post to hunt a tank on "+vale.Name);
        }

        // Two quiet towns, and one is enough for each. The plan wants the far one too, but whoever stands alone in the near one
        // goes only once somebody else stands there. The one who is on his way holds nothing.
        static void AwaitsRelief(Vale vale)
        {
            var map=new Battlefield(vale);
            var towns=new[]{new Town(map,0),new Town(map,1)};
            for (int i=0;i<=Town.Seconds;i++) towns[0].Advance(false,true);
            var views=Array.ConvertAll(towns,t=>new Commander.TownView { Report=t.Reported(-1,1), Needed=1 });
            Require(views[0].Report.SecureFor(-1) && !views[1].Report.SecureFor(-1),"the scene has no quiet town of ours");
            int GuardGoesTo(float relief)
            {
                var plan=new Commander.TownPlan(views,-1,0,1);
                plan.Begin(1,Town.Standard,-1);
                Commander.TownPlan.Place Squad(int id,bool settled,float near,float far)
                {
                    var place=plan.Enlist(new Group(id,"Patrol",Role.Line,-1,id),0,settled,DeliverySchedule.FirstRecruits,true,false);
                    plan.Reach(place,0,near);
                    plan.Reach(place,1,far);
                    return place;
                }
                var guard=Squad(0,false,0,60);
                Squad(1,true,relief,relief+60);
                plan.Settle(0,false,-1);
                return guard.Town;
            }
            Require(GuardGoesTo(0)==1,"a relieved squad never took the open town");
            foreach (int relief in new[]{1,Town.Grace,2*Town.Grace})
                Require(GuardGoesTo(relief)==0,$"the only squad left a quiet town with its relief still {relief} s away");
        }

        // An abandoned vehicle beside the road into a town. A squad that is needed there walks on. One that isn't takes it, as
        // long as no gun of theirs looks at it.
        static void VehicleWaits(Vale vale)
        {
            var map=new Battlefield(vale);
            var profile=new Section(99,-1,Role.IFV,"Hull",map.Opposite,-1,map,9900).Stats;
            bool Takes(int guards,bool tank)
            {
                var town=new Town(map,2);
                for (int i=0;i<=Town.Seconds;i++) town.Advance(false,true);
                var desk=new CommandPost();
                for (int b=0;b<guards;b++) CheckStage.Station(desk,map,Role.Line,town.BlockCenter(b),1);
                var own=new Force(-1,map.Opposite,"Guard",0) { Supplies=9999,Personnel=99 };
                var from=town.Center+(own.Yard-town.Center).normalized*110;
                Require(map.Routes.NearestReachable(from,from,Travel.Foot,out from,20),"no road into the town");
                var team=CheckStage.Station(desk,map,Role.Line,from,1);
                var ai=map.Planner(own,map.Structures,towns:new[]{town});
                Require(map.Routes.NearestReachable(from+Vector2.right*15,from,Travel.Wheel,out var hull,30),"no place for the vehicle");
                if (tank) desk.Receive(new Sighting(501,2,"Tank",hull+(hull-town.Center).normalized*40,Vector2.left,Role.Tank),2);
                ai.Think(desk,2,false);
                if (guards<Town.FrontBlocks && !tank)
                {
                    var march=ai.Orders.Find(d=>d.Group==team.Id);
                    Require(town.Contains(march.Point),$"the squad wasn't sent into the town: {march.Reason}");
                    var g=desk.Units[team.Id];
                    g.EnRoute=true;
                    g.ApplyOrder(new OrderDetails { Kind=Intent.Move },march.Point);
                }
                ai.Hulls.Add((hull,profile,own.Faction,true,-1,2));
                CheckStage.ReportAt(desk,team,from,2+15*Production.TicksPerSecond);
                ai.ReviewWithFreshReports(desk,2+15*Production.TicksPerSecond,false);
                return ai.Orders.Exists(d=>d.Group==team.Id && d.Point==hull);
            }
            Require(Takes(Town.FrontBlocks,false),"a spare squad left the vehicle standing");
            Require(!Takes(0,false),"a squad on its way to an empty town turned off for a vehicle");
            Require(!Takes(Town.FrontBlocks,true),"a squad was sent to a vehicle in front of a tank");
        }

        static void SettledTowns(Skirmish game)
        {
            var towns=new[]{new Town(game.Map,2),new Town(game.Map,3),new Town(game.Map,4)};
            var desk=new CommandPost();
            var guards=new List<Section>();
            for (int i=0;i<2;i++)
            {
                var home=towns[i+1];
                for (int j=0;j<=Town.Seconds;j++) home.Advance(false,true);
                for (int b=0;b<2;b++)
                    guards.Add(CheckStage.Station(desk,game.Map,Role.Line,home.BlockCenter(b),1));
            }
            var ai=new Commander(game.Rival,game.Resident.PlanningMap,Array.Empty<Structure>(),towns:towns);
            int tick=0;
            void Review(int seconds)
            {
                tick+=seconds*Production.TicksPerSecond;
                foreach (var guard in guards) CheckStage.ReportAt(desk,guard,guard.Position,tick);
                ai.ReviewWithFreshReports(desk,tick,false);
            }
            int Moves() => ai.Orders.FindAll(d=>towns[0].Contains(d.Point)).Count;
            // Somebody has looked at the crossroads: it stands open.
            Witness(towns[0],-1,0);
            Review(60);
            Require(Moves()==0,"left a scoring post during a short pause");
            ai.ForecastLeft=Town.Forecast(towns,game.Rules.TownTarget,0,0).seconds;
            Review(150);
            Require(Moves()==0,"abandoned a scoring post while on course to win");
            Review(10);
            Require(Moves()==0,"lost a scoring post to chase the lead without relief");
            CheckStage.Station(desk,game.Map,Role.Line,towns[1].BlockCenter(0),tick);
            Review(10);
            Require(Moves()==1,"failed to send the spare to the open flag");
            var move=ai.Orders.Find(d=>towns[0].Contains(d.Point));
            var moving=desk.Units[move.Group];
            moving.EnRoute=true;
            moving.ApplyOrder(new OrderDetails { Kind=Intent.Move },move.Point);
            Review(15);
            Require(!ai.Orders.Exists(d=>d.Group==moving.Id),"repeated or reversed a move already accepted");
            Review(Town.Grace);
            Require(Moves()==0,"repeated a long trip already accepted");

            var flag=towns[1];
            string Sample(bool blue,bool red)
            {
                var previous=(flag.Owner,flag.Contested,flag.Scoring);
                tick+=Production.TicksPerSecond;
                flag.Advance(blue,red);
                return flag.Report(tick,previous,game.Rules).text;
            }
            Require(Sample(true,true)!=null && Sample(false,true)==null,"brief contest produced extra chatter");
            Sample(true,true);
            for (int i=1;i<Town.Seconds;++i) Require(Sample(true,true)==null,"duplicate contest call");
            Require(Sample(false,true)!=null && Sample(false,true)==null,"missing or repeated resolution");

            var force=new Force(-1,game.Rival.Yard,"Thorn",0)
                { Supplies=Skirmish.Price(Works.ForwardBase), Personnel=Blueprint.Of(Works.ForwardBase).Staff };
            var planner=new Commander(force,game.Resident.PlanningMap,towns:new[]{flag});
            planner.Think(desk,tick);
            Require(planner.Orders.Exists(d=>d.Kind==Directive.Line && d.Type==Works.Trench),"missing opening trench");
            planner.Placed(true);
            bool PlansBase()
            {
                Witness(flag,-1,tick);
                planner.Think(desk,tick);
                return planner.Orders.Exists(d=>d.Kind==Directive.Build && d.Type==Works.ForwardBase);
            }
            Require(Sample(true,false)!=null,"no warning on the first missed point");
            Require(!PlansBase(),"challenged flag selected for a forward base");
            for (int i=1;i<5;i++) Require(Sample(true,false)==null,"repeated loss warning");
            Require(Sample(false,true)==null && Sample(false,true)==null && flag.Scoring==-1 && flag.Receding &&
                !PlansBase(),"partial recovery reopened construction or produced chatter");
            Require(Sample(true,false)!=null && Sample(true,false)==null,"missed or repeated a renewed loss warning");
            for (int i=Mathf.Abs(flag.Claim);i>0;--i) Sample(false,true);
            Require(PlansBase(),"secure town never reopened for construction");

            for (int i=0;i<Town.Seconds;i++) Sample(true,false);
            Require(flag.Owner==0,"expected a neutral interval");
            for (int i=1;i<Town.Seconds;i++) Sample(false,true);
            Require(Sample(false,true)?.Contains("reclaimed")==true,"missed a returning holder");
        }

        static void DelayedPickup(Vale layout)
        {
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl),17);
            // Exercise a pickup at the yard even when the patrol normally sets off on foot.
            CheckStage.ReportAt(game.Headquarters,game.Sections(1)[0],game.Map.Apron(1),1);
            game.EnableDuel();
            var desk=game.Desk(1);
            Group squad=null;
            while (squad==null && game.Ticks<200)
            {
                game.Tick();
                squad=desk.Units.Find(g=>g.Boarding!=null && !g.Pending);
            }
            Require(squad!=null,"no opening ride");
            var truck=squad.Boarding;
            var screen=desk.Units.Single(g=>g.Role==Role.IFV);
            Require(truck.Role==Role.Hauler && !screen.HasPassengers &&
                game.Towns.Any(t=>t.Contains(game.Map.Size.Center) && t.Contains(screen.Destination)),
                "The truck lost its opening lift or the spare gun left the crossing unwatched");
            var ai=game.CompanyAI;
            int deadline=squad.OrderedAt+60*Production.TicksPerSecond;
            // The truck is still at the kerb. The last squad report predates the deadline.
            foreach (var g in desk.Units) g.ReportedAt=deadline+1;
            squad.ReportedAt=deadline-1;
            ai.Think(desk,deadline+1,false);
            Require(!ai.Orders.Exists(d=>d.Group==truck.Id || d.Group==squad.Id),"released pickup before the roll call");

            squad.Riding=truck;
            foreach (var g in desk.Units)
            {
                if (g.Boarding==truck) g.Boarding=null;
                g.ReportedAt=deadline+100;
            }
            ai.Think(desk,deadline+100,false);
            Require(ai.Orders.Exists(d=>d.Group==truck.Id && d.Kind==Directive.Move),"truck did not leave on the boarding report");
        }

        static void TownTrips(Skirmish game)
        {
            foreach (int moving in new[]{0,1})
            {
                var near=Seen(game.Map,3);
                var far=new Town(game.Map,1);
                // The town by the yard has its guard.
                var yard=Seen(game.Map,4);
                var start=Vector2.MoveTowards(near.Center,far.Center,Town.SearchRadius+10);
                var desk=new CommandPost();
                for (int i=0;i<2;i++) CheckStage.Register(desk,game.Map,Role.Line,start,1);
                for (int i=0;i<Town.FrontBlocks;i++) CheckStage.Station(desk,game.Map,Role.Line,yard.BlockCenter(i),1);
                var trip=desk.Units[moving];
                // A route can end off centre and still reach the flag.
                var target=near.BlockCenter(0)+Vector2.right*2;
                trip.ApplyOrder(new OrderDetails { Kind=Intent.Move },target);
                trip.EnRoute=true;
                var ai=new Commander(game.Rival,game.Resident.PlanningMap,Array.Empty<Structure>(),towns:new[]{near,far,yard});
                ai.Think(desk,1,false);
                Require(!ai.Orders.Exists(d=>d.Group==moving) &&
                    ai.Orders.Exists(d=>d.Group!=moving && near.Contains(d.Point) && near.BlockAt(d.Point)!=near.BlockAt(target)),
                    "report order displaced the inbound group or duplicated its block");

                var partner=CheckStage.Station(desk,game.Map,Role.Line,near.BlockCenter(1),201);
                ai.ReviewWithFreshReports(desk,251,false);
                Require(!ai.Orders.Exists(d=>d.Group==moving),"turned back before the flag was ours");

                for (int i=0;i<=Town.Seconds;i++) near.Advance(false,true);
                near.Advance(false,false);
                int vacant=251+(Town.Seconds+2)*Production.TicksPerSecond;
                trip.ReportedAt=vacant;
                ai.Think(desk,vacant,false);
                Require(!ai.Orders.Exists(d=>d.Group==moving),"stale guard report turned relief away from an empty flag");

                // A confirmed handover frees the original traveller to reconsider.
                near.Advance(false,true);
                int arrival=vacant+Production.TicksPerSecond;
                CheckStage.Station(desk,game.Map,Role.Line,near.BlockCenter(0),arrival);
                CheckStage.ReportAt(desk,partner,near.BlockCenter(1),arrival);
                ai.ReviewWithFreshReports(desk,arrival,false);
                Require(ai.Orders.Exists(d=>d.Group==moving && far.Contains(d.Point)),
                    "kept a duplicate trip after a different group took over the town");
            }
        }

        static void BlockedPit(Skirmish game,Town town)
        {
            const Works type=Works.MGNest;
            Vector2? Plot() => game.FindSite(game.Rival,type,town.Center,0,4,town);
            var first=Plot();
            Require(first.HasValue,"no gun pit site on open ground");
            var door=Structure.RearDoor(first.Value,0,Blueprint.Of(type).Radius);
            game.Map.Routes.Block(new Vector2((int)door.x+.5f,(int)door.y+.5f),0,Travel.Foot);
            var next=Plot();
            Require(next.HasValue && next!=first,"a blocked rear entrance stranded the gun crew");
            game.Complete(new Assignment { Type=type,Side=-1,Start=next.Value,End=next.Value });
            var pit=game.Map.Structures[^1];
            Require(town.Contains(pit.Door) && game.Map.Routes.Reachable(pit.Door,game.Map.Opposite,Travel.Foot),
                "the finished pit cut off its approach");
        }

        static void SendCrew()
        {
            foreach (var work in new[]{Works.Bunker,Works.Outpost})
            {
                var layout=CheckTerrain.Flat();
                layout.roads=null;
                var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl,versus:true));
                game.StageEncounter(0);
                game.StagePatrolsAtHome();
                foreach (var g in game.Groups) game.Stop(g);
                var town=game.Towns[2];
                var at=town.Center+new Vector2(21,32);
                var guard=game.Stage(1,Role.Line,at).group;
                game.AdvanceTicks(100);
                Require(town.HeldBlock(guard,game.Ticks,out _)>=0 && !guard.ActiveOrder && !guard.Reserved,"guard never settled");
                var place=at+new Vector2(7,25);
                game.Complete(new Assignment { Side=1,Type=work,Start=place,End=place });
                var house=game.Structures[^1];
                var order=new BattleOrder(Request.Man){House=house};
                var post=new FieldEquipment { Kind=FieldOp.Observation,At=place+Vector2.right*12,Ready=true,Side=1 };
                game.Deployed.All.Add(post);
                game.AdvanceTicks(game.Structures.Count);
                Require(game.Unmanned(house) && game.Unmanned(post) && game.CrewFor(house,1)==null &&
                    game.CrewFor(post,1)==null && !order.Apply(game).Ok && guard.Issued==0,"borrowed the town guard");
                var free=game.Stage(1,Role.Line,place+Vector2.up*70).group;
                var before=game.LanFingerprint();
                Require(game.CrewFor(house,1)==free && game.CrewFor(post,1)==free && game.LanFingerprint()==before,
                    "preview missed the free squad or sent it without a click");
                var lookout=new BattleOrder(Request.Man,free){Point=post.At};
                Require(order.Apply(game).Ok && free.Target==house.Id && game.Unmanned(house) &&
                    !order.Apply(game).Ok && !lookout.Apply(game).Ok && guard.Issued==0 &&
                    game.CrewComing(house)==free,"duplicate or stale crew order");
                Require(game.Wait(()=>!game.Unmanned(house),120) && house.Inside>0 && guard.Issued==0,"free crew never entered "+work);
                var next=game.Stage(1,Role.Line,post.At+Vector2.up*50).group;
                lookout.Unit=next;
                var sent=LanStateChecks.Transfer(game,game,lookout).Apply(game);
                Require(sent.Ok && !lookout.Apply(game).Ok,$"lookout order refused ({sent.Error}) or repeated");
                Require(game.Wait(()=>!game.Unmanned(post),90) && post.Observer.Team.Id==next.Id && guard.Issued==0,
                    $"lookout order missed its free squad: {next.Activity}, {next.Position-post.At}, {post.Observer?.Team.Id}");
            }
        }

        static void GuardStaffing()
        {
            var layout=CheckTerrain.Flat();
            // Keep both test bunkers and their approaches independent of the street layout.
            layout.roads=null;
            Check(BattleMode.TownControl);
            Check(BattleMode.TownControl,local:true);
            Check(BattleMode.Conquest);

            void Check(BattleMode mode,bool local=false)
            {
                var game=new Skirmish(layout,new MatchRules(mode,versus:true));
                var desk=game.ResidentDesk;
                var town=game.Rules.Towns ? game.Towns[2] : new Town(game.Map,2);
                // Crew reviews and radio traffic run, field decisions don't: the plan would send this guard
                // where it brings more while the opening squads ride in to take over.
                game.StageEncounter(0);
                if (game.Rules.Towns) game.StagePatrolsAtHome();
                game.Tick();
                // The opposite block has its own guard, unavailable as relief here.
                if (game.Rules.Towns) game.StageCheck(-1,Role.Line,town.BlockCenter(3));
                // A guard at the north edge can build on either side of the town boundary.
                var post=town.Center+new Vector2(21,32);
                var team=game.StageCheck(-1,Role.Line,post+Vector2.left*8);
                team.NextReport=game.Ticks+1;
                var guard=desk.Units[team.Id];
                Require(game.Move(guard,post),"guard could not take the post");
                game.Handover(-1);
                int sent=game.Ticks;
                game.AdvanceTicks(59*Production.TicksPerSecond);
                Require(guard.OrderedAt==sent && guard.Issued==1 && !guard.ActiveOrder && guard.AllowsDispatch &&
                    !guard.Posted && town.Contains(guard.Position) && (!game.Rules.Towns || town.SecureFor(-1)),
                    $"{mode} guard never settled at the flag, order {guard.Issued} at {guard.OrderedAt}, {guard.Activity}");

                Structure Raise(bool another=false)
                {
                    // Keep the next building clear of the first crew's approach.
                    var offset=local ? Vector2.down*9 : another ? new Vector2(-8,24) : new Vector2(7,25);
                    var at=game.FindSite(game.Rival,Works.Bunker,post+offset,0,1);
                    Require(at.HasValue,"no space for crew assignment");
                    game.Complete(new Assignment { Side=-1,Type=Works.Bunker,Start=at.Value,End=at.Value });
                    var b=game.Map.Structures[^1];
                    Require(town.Contains(b.Door)==local,$"unexpected crew destination {b.Door-town.Center}, local {local}");
                    return b;
                }
                void Review() => game.AdvanceTicks(game.Map.Structures.Count);
                void AwaitReply()
                {
                    Require(game.AdvanceUntil(CommandPost.Expiry,()=>!guard.Pending),"no reply to the guard order");
                    Review();
                }
                var first=Raise();
                Review();
                if (local || !game.Rules.Towns)
                {
                    Require(guard.Target==first.Id && guard.OrderedAt>sent,
                        local ? "guard could not staff its own flag" : "automatic staffing stopped outside Town Control");
                    if (local) BlockedPit(game,town);
                    return;
                }
                Require(guard.Issued==1 && game.NeedsCrew(first),
                    $"automatic staffing took the only guard after {guard.OrderedAt-sent} ticks, target {guard.Target}");

                // StageCheck marks the new section busy until its next roll call.
                var relief=game.StageCheck(-1,Role.Line,post+(post-first.Door).normalized*10);
                var other=desk.Units[relief.Id];
                Require(other.Reports[1].At==game.Ticks,"a late reinforcement arrived with an expired roll call");
                Review();
                Require(guard.Issued==1,"busy relief released the guard");
                desk.Receive(new RollCall(relief,game.Ticks),game.Ticks);
                Review();
                Require(guard.Target==first.Id && other.Issued==0,"reported relief did not release the nearer guard");
                var second=Raise(true);
                Require(game.Map.Routes.Free(first.Door,Travel.Foot),
                    $"first door at {first.Door-town.Center} was blocked after building at {second.Center-town.Center}");
                Review();
                Require(guard.Pending && other.Issued==0 && game.NeedsCrew(second),"pending transfer counted as relief");
                AwaitReply();
                Require(guard.EnRoute && town.Contains(guard.Position) && !town.Contains(guard.Destination) &&
                    other.Issued==0 && game.NeedsCrew(second),
                    $"Guard {guard.Reply} at {guard.Position-town.Center} to {guard.Destination-town.Center}, "+
                    $"door {first.Door-town.Center}, moving {guard.EnRoute}, relief order {other.Issued} to {other.Target}, second {game.CrewStatus(second)}");
                game.Stop(guard);
                AwaitReply();
                Require(guard.Holding && guard.Target<0 && other.Issued==0 && game.NeedsCrew(first),
                    $"cancelled transfer at {guard.Position-town.Center}, holding {guard.Holding}, target {guard.Target}, "+
                    $"relief at {other.Position-town.Center}, order {other.Issued} to {other.Target}, first {game.CrewStatus(first)}");
                // Relief is itself on guard now. The explicit order must reach a spare outside town.
                var spare=game.CrewFor(second,-1);
                Require(spare!=null && !town.Contains(spare.Position) && game.Man(second,-1)==null &&
                    spare.Target==second.Id && other.Issued==0 && guard.Holding,"explicit crew order took a guard or missed the spare");
            }
        }

        static void Handover(Skirmish game)
        {
            var near=new Town(game.Map,4);
            var far=new Town(game.Map,3);
            for (int i=0;i<=Town.Seconds;i++) near.Advance(false,true);
            var desk=new CommandPost();
            var ai=new Commander(game.Rival,game.Resident.PlanningMap,towns:new[]{near,far});
            var post=near.BlockCenter(0);
            var team=new Section(0,-1,Role.Line,"Guard",post,-1,game.Map,0);
            var relief=new Section(1,-1,Role.Line,"Relief",game.Rival.Yard,-1,game.Map,100);
            var medic=new Section(2,-1,Role.Medic,"Care",game.Rival.Yard,-1,game.Map,200);
            var partner=new Section(3,-1,Role.Line,"East",near.BlockCenter(1),-1,game.Map,300);
            var sections=new[]{team,relief,medic,partner};
            foreach (var s in sections) desk.Register(s);
            for (int i=team.People.Length/2;i<team.People.Length;i++)
            {
                team.People[i].Health=Condition.Dead;
                team.LocalReports[i]=new PersonReport(team.People[i],1);
            }
            void Review(int tick)
            {
                foreach (var s in sections)
                {
                    foreach (var p in s.People) s.LocalReports[p.Slot]=new PersonReport(p,tick);
                    desk.ReportNow(tick,s);
                }
                ai.Think(desk,tick,false);
            }
            Review(1);
            Require(!ai.Orders.Exists(d=>d.Group==team.Id) &&
                ai.Orders.Exists(d=>d.Group==relief.Id && near.BlockAt(d.Point)==0) &&
                ai.Orders.Exists(d=>d.Group==medic.Id && d.Reason=="Recover casualties"),
                "last guard left before relief or no pickup was sent");
            relief.Leader.Position=near.Center+Vector2.up*(Town.SearchRadius+1);
            relief.People[1].Position=near.BlockCenter(0);
            relief.LocalReports[1]=new PersonReport(relief.People[1],201);
            Review(201);
            Require(!ai.Orders.Exists(d=>d.Group==team.Id),"a straggler released the guard before the section reported in");
            relief.Leader.Position=near.BlockCenter(0);
            Review(301);
            Require(ai.Orders.Exists(d=>d.Group==team.Id && d.Reason=="Recover and resupply"),
                "guard stayed behind after relief arrived");
            Place(team,game.Rival.Yard);
            Review(901);
            Require(ai.Orders.Exists(d=>d.Group==team.Id && (near.Contains(d.Point) || far.Contains(d.Point))),
                "uncollected losses kept survivors at the yard");
            Place(team,post);
            Review(1201);
            // Either of the two fresh sections may go. The survivors are worth less out there.
            Require(ai.Orders.Exists(d=>(d.Group==relief.Id || d.Group==partner.Id) && far.Contains(d.Point)) &&
                !ai.Orders.Exists(d=>d.Group==team.Id && near.BlockAt(d.Point)!=near.BlockAt(post)),"rested survivors failed to release the fresh section");
        }

        static void Relief(Skirmish game)
        {
            var near=game.Towns[4];
            var desk=new CommandPost();
            foreach (var at in new[]{near.BlockCenter(0),game.Map.Opposite}) CheckStage.Register(desk,game.Map,Role.Line,at,1);
            // The others within reach have their guards.
            foreach (int other in new[]{1,2,3})
                for (int i=0;i<Town.FrontBlocks;i++) CheckStage.Station(desk,game.Map,Role.Line,game.Towns[other].BlockCenter(i),1);
            var ai=new Commander(game.Rival,game.Resident.PlanningMap,towns:game.Towns);
            var house=game.Map.Structures.Find(b=>near.Contains(b.Center));
            Require(house!=null,"missing building for the town guard");
            var guard=desk.Units[0];
            guard.Position=house.Center;
            guard.Garrison=house.Id;
            for (int i=0;i<Town.Seconds;i++) near.Advance(false,true);
            near.Advance(true,true);
            Require(near.Reported(-1,1).Required(-1)==Town.FrontBlocks,"a contested flag still paid for one guard on the map");
            ai.Think(desk,1,false);
            Require(!ai.Orders.Exists(d=>d.Group==guard.Id),"contest pulled the guard out of its building");
            Require(ai.Orders.Exists(d=>d.Group==1 && near.Contains(d.Point) && d.Reason=="Reinforce town"),
                "ignored contested town");
            near.Advance(true,false);
            near.Advance(true,false);
            near.Advance(false,true);
            Witness(near,-1,301);
            ai.Think(desk,301,false);
            Require(near.Receding && near.Scoring==-1 && !ai.Orders.Exists(d=>d.Group==guard.Id) &&
                ai.Orders.Exists(d=>d.Group==1 && near.Contains(d.Point)),$"abandoned the post during recovery, receding {near.Receding}, scoring {near.Scoring}, "+
                string.Join(", ",ai.Orders.ConvertAll(d=>$"{d.Group} {d.Reason} {d.Point}")));
            for (int i=0;i<2*Town.Seconds;i++) near.Advance(true,false);
            desk.Units[0].Safe=true;
            desk.Units[1].ReportedAt=601;
            ai.Think(desk,601,false);
            Require(ai.Orders.Exists(d=>d.Group==1 && near.Contains(d.Point) && d.Reason=="Retake town"),"ignored lost town");
        }

        static void CounterOrders(Skirmish game)
        {
            var flag=new Town(game.Map,2);
            var rear=new Town(game.Map,4);
            var desk=new CommandPost();
            var ai=new Commander(game.Rival,game.Resident.PlanningMap,towns:new[]{flag,rear});
            for (int t=0;t<Town.Seconds;t++) { flag.Advance(false,true); rear.Advance(false,true); }
            ai.Think(desk,1,false);
            for (int t=0;t<Town.Seconds;t++) flag.Advance(true,false);
            ai.Think(desk,401,false);
            for (int t=0;t<Town.Seconds;t++) flag.Advance(true,false);
            var start=Vector2.MoveTowards(flag.Center,rear.Center,2*Town.SearchRadius);
            var point=CheckStage.Station(desk,game.Map,Role.Line,start,801);
            var reserve=CheckStage.Station(desk,game.Map,Role.Guard,rear.BlockCenter(0),801);
            var tank=CheckStage.Station(desk,game.Map,Role.Tank,rear.Center,801);
            bool Sent(Section s) => ai.Orders.Exists(d=>d.Group==s.Id && d.Kind==Directive.Move && flag.Contains(d.Point));
            ai.Think(desk,801,false);
            Require(Sent(point) && Sent(tank),"a town lost through neutral was not answered at once by the nearest squad and the tank together");
            Require(!Sent(reserve) && ai.Orders.TrueForAll(d=>d.Group!=reserve.Id || rear.Contains(d.Point)),
                "the counterattack emptied the other town");
        }

        static void ReportResponse(Skirmish game)
        {
            // The yard's town and the crossroads have their guards. Somebody shows up in the town between them and its flank.
            var flank=game.Towns[3];
            bool Redirected(Role shape)
            {
                var desk=new CommandPost();
                foreach (var town in new[]{game.Towns[4],game.Towns[2]})
                    for (int i=0;i<Town.FrontBlocks;i++) CheckStage.Station(desk,game.Map,Role.Line,town.BlockCenter(i),100);
                var team=CheckStage.Register(desk,game.Map,Role.AntiArmor,game.Map.Opposite,100);
                desk.Receive(new Sighting(701,100,"Test",flank.Center,Vector2.left,shape),100);
                var ai=new Commander(game.Rival,game.Resident.PlanningMap,Array.Empty<Structure>(),towns:game.Towns);
                ai.Think(desk,100,false);
                Require(ai.Orders.Exists(d=>d.Group==team.Id && d.Kind==Directive.Move),"no launcher dispatch for "+shape);
                if (CheckStage.ReachesFlag(ai,desk,game.Map.Survey(),team,flank,100)) return true;
                // Hunt can stop short of the flag for a flank shot at the reported carrier.
                // Check the position actually reached, never the proposed destination.
                var g=desk.Units[team.Id];
                return !g.Pending && !g.EnRoute && g.Issued>0 && ai.picture.Threats.Exists(t=>
                    t.Key==701 && ai.picture.Takes(g.Position,null,t,g.ATWeapon));
            }
            // A tank rules out the open shot and still requires entry into the town.
            Require(!Redirected(Role.Line) && Redirected(Role.IFV) && Redirected(Role.Tank),"town response ignored reported mix");
        }

        static Skirmish LoneCarrier(Vale vale,int seed,out bool held,out int launchers)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),seed);
            game.StagePatrolsAtHome();
            held=false;
            Require(game.Groups.Single(g=>g.Role==Role.IFV).Ready,"missing lone IFV");
            var carrier=game.Sections(1).Single(s=>s.Role==Role.IFV);
            var flag=game.Towns[4];
            Require(game.Map.Routes.NearestReachable(game.Map.Yard,flag.Center,Travel.Wheel,out var road,12),
                "no vehicle route to "+flag.Name);
            bool sent=false, arrived=false, reported=false, response=false, joined=false;
            float closest=float.MaxValue;
            int stopped=-1, noticed=-1;
            string responseLog="";
            // Vehicles cannot set Contested. Require a sighting, field response
            // and actual infantry presence on the scoring flag, not ownership alone.
            while (game.Winner==0 && game.Ticks<20*900)
            {
                game.Tick();
                if (game.Ticks%20!=0) continue;
                foreach (var g in game.Groups)
                {
                    if (g.Role!=Role.IFV || !g.Ready) continue;
                    if (!sent) sent=game.Move(g,road);
                    float gap=Vector2.Distance(g.Position,flag.Center);
                    arrived|=gap<55;
                    // How many squads the plan spares for this town is another question. A second one comes in as it drives up.
                    if (joined || gap>=100) continue;
                    game.StageCheck(-1,Role.Line,flag.BlockCenter(0));
                    joined=true;
                }
                // This tests the response in town. Keep the approach clear until the carrier reaches the flag.
                foreach (var s in game.Sections(-1))
                    if (s.Role is Role.AntiArmor || s.Armored) s.HoldFire=!arrived;
                foreach (var s in game.Sections(1))
                    if (s.Role==Role.IFV) s.HoldFire=!arrived;
                foreach (var c in game.ResidentDesk.Contacts.Values)
                    reported|=c.Shape==Role.IFV && Vector2.Distance(c.Position,flag.Center)<70;
                if (arrived && stopped<0) stopped=game.Ticks;
                if (reported && noticed<0) noticed=game.Ticks;
                if (!reported || !arrived) continue;
                // A rocket from down the road answers it as well as a team that drives in. Line squads carry no launcher.
                response|=carrier.Wiped || carrier.Leader.Crew.Disabled;
                if (game.Ticks%1200==0)
                {
                    responseLog+=$" [{game.Ticks/20}s";
                    foreach (var g in game.ResidentDesk.Units)
                        if (g.Ready && (g.Role==Role.AntiArmor || g.Armored))
                            responseLog+=$" {g.Id} {g.Role} {Vector2.Distance(g.Position,flag.Center):F0}m {g.Activity} "+
                                $"to {g.Destination-flag.Center} from flag, {g.Present} fit, weapon {g.ReportedAmmo.stock}, {g.Reply}";
                    responseLog+="]";
                }
                foreach (var s in game.Sections(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    float distance=Vector2.Distance(s.Position,flag.Center);
                    if (s.Role==Role.AntiArmor || s.Armored)
                    {
                        closest=Mathf.Min(closest,distance);
                        if (distance<45) response=true;
                    }
                    if (response && flag.Contains(s.Position) && s.Stats.Human && flag.Scoring<0) held=true;
                }
                if (held) break;
            }
            if (!held)
            {
                Debug.Log(FieldChecks.WorkTrace(game,game.Rival));
                foreach (var g in game.Desk(-1).Units) Debug.Log($"{g.Role} {g.Position} {g.Activity}");
            }
            Require(sent && arrived && reported && response,
                $"lone IFV: sent={sent}, arrived={arrived}, reported={reported}, response={response}, held={held}, closest {closest:F1} m{responseLog}");
            // They hear it pull up. Launcher teams used to walk past its gun one after another.
            launchers=game.Sections(-1).Count(s=>s.Role==Role.AntiArmor && s.Wiped);
            Require(noticed-stopped<30*Production.TicksPerSecond,$"lone IFV noticed after {(noticed-stopped)/Production.TicksPerSecond} s");
            return game;
        }

        // A launcher team never stands in the open against a parked tank: it loses there from any side.
        static void HuntingGround(Vale vale,int seed)
        {
            // The computer takes over a standard opening. An army of a commander's own has other squads and errands,
            // and the launcher team is then not always the one he sends.
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true),seed);
            game.Handover(-1);
            // The parked tank must be the only forward armour for the launcher team to hunt.
            game.StagePatrolsAtHome();
            while (game.Ticks<330*Production.TicksPerSecond) game.Tick();
            var flag=game.Towns[4];
            Require(game.Map.Routes.Nearest(flag.Center,Profile.Roster[(int)Role.Tank].Travel,out var at,12),"no room for the tank at "+flag.Name);
            var tank=game.StageCheck(1,Role.Tank,at).Leader;
            // A fresh team comes up from the yard, still out of the tank's sight.
            var home=(game.Rival.Yard-at).normalized;
            float back=90;
            while (back<170 && game.Map.ClearView(at,2.6f,at+home*back,1.6f,.5f)) back+=4;
            Require(game.Map.Routes.Nearest(at+home*back,Travel.Foot,out var from,8),"no way up from the yard");
            var guns=new HeavyWeapons();
            guns.Note(new Sighting(tank,game.Ticks,"Engine",flag.Center));
            Require(!game.Resident.picture.Favoured(from,guns.All[0],LauncherSpec.Kornet),
                "an engine report alone promised a flank shot in the open");
            game.StageCheck(-1,Role.AntiArmor,from).NextReport=game.Ticks+1;
            int hunting=0;
            // Each order is judged as it was given, a changed or repeated one anew. The tank may still shell the team out of
            // that house afterwards.
            var judged=new HashSet<(int,int)>();
            for (int t=0;t<120*Production.TicksPerSecond;t++)
            {
                game.Tick();
                foreach (var g in game.ResidentDesk.Units)
                {
                    if (g.Role!=Role.AntiArmor || g.Task!="Hunt armour" || !judged.Add((g.Id,g.Issued))) continue;
                    ++hunting;
                    Require(g.Order==Intent.Garrison && g.Target>=0,$"launcher team sent to open ground against a tank at {game.Seconds:F0}s, start {seed}");
                }
            }
            Require(hunting>0,$"nobody went after the parked tank, start {seed}");
        }

        // Two men of the other army sit in a house of the middle town, and its quarter is theirs for as long as they do.
        // The computer has a squad in both quarters beside it and a third one comes up. It sends nobody to the door. Whoever
        // has a window in view fires at it, and after ten minutes hardly any of these houses still holds out.
        static void HeldHouse(Vale vale)
        {
            // One fight is a throw of the dice. Four of the eight houses nearest the centre have to fall.
            string streets="";
            int fallen=0;
            for (int nth=0;nth<8;nth++)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),17);
                game.StagePatrolsAtHome();
                var town=game.Towns[2];
                var houses=game.Map.Structures.FindAll(b=>b.CanAdapt && b.Service==null && b.BuiltBy==0 && b.Capacity>=4 &&
                    Structure.Enterable(b.Model) && town.BlockAt(b.Door)>=0 && town.BlockAt(b.Door)==town.BlockAt(b.Center));
                houses.Sort((a,b)=>((a.Center-town.Center).sqrMagnitude,a.Id).CompareTo(((b.Center-town.Center).sqrMagnitude,b.Id)));
                var house=houses[nth];
                int quarter=town.BlockAt(house.Door);

                void Squad(int beside)
                {
                    Require(game.Map.Routes.NearestReachable(game.Rival.Yard,town.BlockCenter((quarter+beside)%Town.BlockCount),Travel.Foot,out var at,12),
                        "no way into the quarter beside "+house.Name);
                    var team=game.StageCheck(-1,Role.Line,at);
                    team.NextReport=game.Ticks+1;
                    game.ResidentDesk.Units[team.Id].Busy=false;
                }

                var step=(house.Door-house.Center).normalized;
                var pair=game.StageCheck(1,Role.Line,house.Door+step*2);
                foreach (var p in pair.People)
                {
                    p.Put(house.Door+step*(1+.4f*p.Slot));
                    if (p.Slot>1) p.Health=Condition.Dead;
                }
                bool Inside(Person p) => p.Mobile && p.Inside && p.Building==house;
                Require(game.Garrison(game.Groups[pair.Id],house) && game.Wait(()=>pair.People[0].AtPost && pair.People[1].AtPost,30),
                    "the pair never got into "+house.Name);
                Squad(1);
                Squad(3);
                bool reported=game.Wait(()=>game.ResidentDesk.Contacts.Values.Any(c=>house.Contains(c.Position,.5f)),60);
                Squad(1);
                if (game.Wait(()=>!Array.Exists(pair.People,Inside),600))
                {
                    if (++fallen==4) return;
                    continue;
                }
                streets+=$" {house.Name} {(reported ? "held out" : "gave nobody away")};";
            }
            Require(false,$"{fallen} of eight held houses fell:"+streets);
        }

        // A round into the house next door is deadly to a squad in the street and harmless to the same squad behind its own walls.
        // The warning before the player fires and a crew of the computer's both go by that.
        static void HouseShelling(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),17);
            game.StagePatrolsAtHome();
            var town=game.Towns[2];
            var squad=game.StageCheck(1,Role.Line,town.Center);
            var group=game.Groups[squad.Id];
            var tube=game.Groups[game.StageCheck(1,Role.Mortar,game.Company.Yard).Id];
            Structure ours=null, theirs=null;
            float nearest=float.PositiveInfinity;
            foreach (var a in game.Map.Structures)
                foreach (var b in game.Map.Structures)
                {
                    float apart=Vector2.Distance(a.Center,b.Center);
                    if (!a.CanAdapt || !b.CanAdapt || a.Service!=null || b.Service!=null || !Structure.Enterable(a.Model) ||
                        a.Capacity<squad.People.Length || town.BlockAt(a.Door)<0 || apart<20 || apart>=nearest) continue;
                    // The complete first-round warning must clear every occupied window behind our walls.
                    float safe=Skirmish.SafeDistance(Skirmish.Walls(a))+
                        Skirmish.Barrage(tube.Role,tube.Equipment,Vector2.Distance(tube.Position,b.Center),true,0).Radius;
                    bool clear=true;
                    for (int i=0;i<a.Holders.Length;i++)
                        if (Vector2.Distance(a.Post(i),b.Center)<safe) { clear=false; break; }
                    if (!clear) continue;
                    (ours,theirs,nearest)=(a,b,apart);
                }
            Place(squad,ours.Door);
            Require(nearest<35 && Vector2.Distance(ours.Door,theirs.Center)<Skirmish.DangerClose,$"no two houses side by side, {nearest:F0} m");
            bool Warned(Structure mark) => game.MissionDanger(tube,mark.Center);
            void Until(string what,Func<bool> done) => Require(game.Wait(done,60),"they never "+what);
            Require(Warned(theirs),"no warning for a squad in the street");
            Require(game.Garrison(group,ours),"no way into "+ours.Name);
            Until("settled in "+ours.Name,()=>Array.TrueForAll(squad.People,p=>p.AtPost && p.Building==ours));
            Require(!Warned(theirs) && Warned(ours),$"in {ours.Name}, {nearest:F0} m off: warned of a round there {Warned(theirs)}, on their own roof {Warned(ours)}");
            // Whoever is on the way there is as good as there, and whoever is leaving has no walls any more.
            var plan=new AssaultPlan();
            plan.Begin(theirs);
            (plan.Runners,plan.StepOff)=(group,ours.Door);
            game.Begin(plan);
            Require(Warned(theirs),"no warning for a squad about to storm the house");
            Require(game.Move(group,ours.Door+(ours.Door-ours.Center)*3),"no way out of "+ours.Name);
            Until("heard the order",()=>group.Assault==null && !Array.Exists(squad.People,p=>p.AtPost));
            Require(Array.TrueForAll(squad.People,p=>p.Inside) && Warned(theirs),"no warning for a squad on its way out");

            // A crew of the computer's knows where a house on the map is. It fires the whole mission at one they are reported in,
            // even though nobody sees the rounds come down. Its own round may take the window, and then the next one has to do.
            for (int window=0;;window++)
            {
                Require(window<theirs.Holders.Length,"no window outlasted a mission");
                game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),17);
                game.StagePatrolsAtHome();
                var house=game.Map.Structures[theirs.Id];
                Require(game.Map.Routes.NearestReachable(game.Rival.Yard,Vector2.MoveTowards(house.Center,game.Rival.Yard,300),Travel.Foot,out var at,12),"no place for the tube");
                var crew=game.StageCheck(-1,Role.Mortar,at);
                crew.NextReport=game.Ticks+1;
                game.ResidentDesk.Units[crew.Id].Busy=false;
                int rounds=0;
                for (int i=0;i<120*Production.TicksPerSecond && !(rounds>0 && crew.Mission==null);i++)
                {
                    if (i%Production.TicksPerSecond==0)
                        game.ResidentDesk.Receive(new Sighting(9001,game.Ticks,"Window",house.Post(window),Vector2.down,Profile.Roster[(int)Role.Line],window),game.Ticks);
                    game.Tick();
                    foreach (var shell in game.AllShells) if (shell.Side==-1 && shell.Tick==game.Ticks) ++rounds;
                }
                if (!house.Available(window)) continue;
                Require(rounds==1+Skirmish.EffectRounds,$"{rounds} rounds at a held house nobody watches");
                return;
            }
        }

        static void CommandBus(Skirmish game,Skirmish alder)
        {
            var f=game.Company;
            var model=Profile.FieldBus;
            Require(f.Offers(model) && !alder.Company.Offers(model) && !game.Rival.Offers(model) &&
                alder.Enqueue(model)!=null,"command bus available outside the Free Towns");
            var order=LanStateChecks.Transfer(game,game,new BattleOrder(Request.Recruit,value:model.OrderId));
            Require(order.Apply(game).Ok && f.Queue.Count==1 && f.Queue[0].Stats==model,
                "bus order changed in transit");
            game.CancelProduction(0);
            try { LanStateChecks.Transfer(game,alder,order); Require(false,"Union accepted a district order"); }
            catch (System.IO.InvalidDataException) { }

            var town=game.Towns[1];
            int recruits=f.NextRecruits;
            var bus=game.StageCheck(1,model,town.Center+Vector2.right*5);
            var truck=game.Groups[bus.Id];
            Require(game.AvailableTruck(truck) && game.AvailableTruck(truck,true),"empty bus unavailable for freight");
            Require(game.AssignSupply(truck,f.Sites[0],target:game.Groups[0])==null &&
                !game.MobileRelay(bus),"bus on a supply route kept its mast up");
            game.CancelSupply(truck);
            Require(game.MobileRelay(bus),"parked command bus offline");
            var occupants=new List<Person>{bus.Leader};
            town.SampleFor(occupants,Town.Seconds+1);
            Require(town.Owner==0 && town.Claim==0,"a vehicle captured an empty flag");
            occupants.AddRange(game.StageCheck(1,Role.Line,town.BlockCenter(0)).People);
            occupants.AddRange(game.StageCheck(1,Role.Line,town.BlockCenter(1)).People);
            town.SampleFor(occupants,Town.Seconds+1);
            bus.Leader.Duty=Duty.Moving;
            bus.Leader.Position=town.Center+Vector2.right*(Town.SearchRadius+1);
            town.Sample(occupants);
            Require(!game.MobileRelay(bus) && town.Owner==1 && town.Scoring==1 &&
                f.NextRecruits==recruits,"moving the bus changed town income or personnel");
        }

        static void FreeTowns(Vale vale,Skirmish alder)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.FreeTowns),17);
            var f=game.Company;
            Require(game.Rules.FreeTowns && f.FreeTowns && game.Rival.Faction==Faction.Union &&
                !game.Rival.FreeTowns,"Free Towns roster crossed to Thorn");
            int openingAT=game.Rules.OpeningLauncher(vale,1) ? 1 : 0;
            Require(game.OpeningCount==alder.OpeningCount && game.Rival.Count==alder.Company.Count &&
                f.Serials[(int)Role.Line]==2 && f.Serials[(int)Role.AntiArmor]==openingAT && f.Serials[(int)Role.Warden]==0,"Free Towns opening");
            foreach (var unit in game.Sections(1))
                Require(f.Offers(unit.Stats) && unit.Role==alder.Sections(1)[unit.Id].Role,
                    "different starting role at "+unit.Id);
            foreach (Role role in Enum.GetValues(typeof(Role)))
                if (Profile.Retired(role))
                    Require(!f.Offers(role) && !alder.Company.Offers(role) && !game.Rival.Offers(role),
                        "retired role available for recruitment: "+role);
            // Compare base rates outside stocked Union posts.
            int BuildTime(Group crew) => game.BuildSeconds(Works.Clinic,0,crew,crew.Position+Vector2.up*48);
            int normal=BuildTime(game.ResidentDesk.Units[0]);
            Require(normal>0 && BuildTime(game.Groups[0])==normal,"opening build time differs");

            float initial=f.Supplies;
            int recruits=f.Beds;
            int loaded=DeliverySchedule.SuppliesFor(0);
            game.AdvanceTicks(DeliverySchedule.First*Production.TicksPerSecond);
            Require(f.Inbound.Deliveries==1 && f.Personnel==recruits && f.Inbound.Trip.recruits==0 &&
                f.Supplies==initial+loaded && f.Queue.Count==0 && f.Serials[(int)Role.IFV]==1,
                "the opening IFV spent the first squad's stores or recruits or was ordered twice");
            game.AdvanceTicks(f.Inbound.UnloadLeft);
            Require(f.Inbound.Deliveries==2 && f.Personnel==recruits && f.Inbound.Trip.recruits==0 &&
                f.Supplies==initial+2*loaded && f.Serials[(int)Role.IFV]==1,
                "Free Towns follow-up delivery");
            int price=f.UnitCost(Role.Tank);
            f.Supplies=price-1;
            Require(game.Enqueue(Role.Tank)==null && f.Queue.Count==1 && !f.Queue[0].Paid && f.Supplies==price-1 &&
                game.RecruitError(Role.AntiArmor)==null,"unfunded armour was charged or its cheaper counter unavailable");
            game.CancelProduction(0);
            game.AdvanceTicks(f.Inbound.UnloadLeft);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Tank && f.Queue[0].Paid && f.Supplies==price-1+loaded,
                "third convoy did not fund a tank");
            game.CancelProduction(0);
            Require(f.Supplies==2*price-1+loaded,"cancelled tank did not return its funding");
            Require(game.Enqueue(Role.Tank)==null && f.Supplies==price-1+loaded,
                "armour purchase after resupply did not match its quote");
            game.CancelProduction(0);
            Require(game.Enqueue(Role.AntiArmor)==null,"could not order district AT team after refund");
            for (int i=0;i<120*Production.TicksPerSecond && f.Queue.Count>0;i++) game.Tick();
            Require(f.Serials[(int)Role.AntiArmor]==openingAT+1 && game.Sections(1)[^1].People[0].Launcher,
                "district AT team arrived without a launcher");
            CommandBus(game,alder);
        }

        // A house serves the guided battle as well as before once it has lost only windows that never saw the road.
        static void DamagedAmbush()
        {
            var game=new Skirmish(Vale.Load(Siltline.District.Foundry),Training.Rules(Faction.Union),17);
            var town=game.Towns[0];
            var ambush=new Skirmish.Ambush(game,town);
            var first=ambush.House;
            int tried=0;
            foreach (var house in game.Map.Structures)
            {
                if (house==first || house.BuiltBy!=0 || house.Collapsed || !town.Contains(house.Door) || !ambush.Accept(house)) continue;
                int sees=0;
                for (int i=0;i<house.Holders.Length;i++)
                    if (ambush.road.Exists(at=>Look.Through(game.Map,house,i,at,1.8f,planning:.5f))) sees|=1<<i;
                house.Integrity=.6f;
                for (int corner=0;corner<4;corner++)
                {
                    house.BreakOrigin=house.Corner(corner);
                    bool spared=true;
                    for (int i=0;i<house.Holders.Length;i++) spared&=(sees>>i&1)==0 || house.Available(i);
                    if (!spared) continue;
                    ++tried;
                    ambush.Accept(first);
                    Require(ambush.Accept(house),$"{house.Name} was refused for the loss of windows that never saw the road");
                }
                house.Integrity=1;
                ambush.Accept(first);
            }
            Require(tried>0,"no house kept all its windows on the road");
        }

        // The guided battle keeps its promise for every army on both maps: a house of the first town sees the road,
        // and the team the player sends there stops the tank while the squads take the town.
        internal static string Lessons()
        {
            DamagedAmbush();
            const int second=Production.TicksPerSecond;
            var times=new List<string>();
            foreach (var land in new[]{Siltline.District.Foundry,Siltline.District.RedSalt})
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                string battle=$"guided battle on {land} for {army}, ";
                var game=new Skirmish(Vale.Load(land),Training.Rules(army),17);
                var town=game.Towns[0];
                var ambush=new Skirmish.Ambush(game,town);
                Require(ambush.House!=null,battle+"no house of the first town sees the road");
                int taken=0;
                foreach (var squad in game.OwnGroups)
                {
                    if (squad.Role!=Role.Line) continue;
                    int block=town.Approach(squad,taken);
                    taken|=1<<block;
                    Require(game.Move(squad,town.BlockCenter(block)),battle+squad.Call+" found no way into the town");
                }
                string glimpse=Glimpse(game,ambush,battle);
                var team=game.StageCheck(1,Role.AntiArmor,ambush.House.Door);
                var gunner=Array.Find(team.People,p=>p.Launcher);
                string refused=game.GarrisonOrder(game.Groups[team.Id],ambush.House);
                Require(refused==null,battle+refused);
                Until(()=>gunner.AtPost,60*second,"the gunner never came to his window");
                ambush.Send();
                int sent=game.Ticks;
                // As long as its missiles last, and the drive before the first one.
                var launcher=LauncherSpec.For(army);
                Until(()=>ambush.Stopped,60*second+gunner.BlastAmmo*(launcher.SettleTicks+launcher.ReloadTicks),"the tank outlasted the missiles");
                times.Add($"{land} {army} {(game.Ticks-sent)/second} s, {glimpse}");

                void Until(Func<bool> done,int limit,string failure)
                {
                    for (int end=game.Ticks+limit;!done();ambush.Step())
                    {
                        Require(game.Ticks<end,battle+failure);
                        Require(gunner.Mobile,battle+"the tank hit the gunner");
                        game.Tick();
                    }
                }
            }
            return "tank stopped after "+string.Join(", ",times);
        }

        // One squad alone in a town, under fire from four: the desk knows it by its own reports, the nearest free squad goes
        // there on an ordinary order, and nothing of it touches the battle until that order.
        internal static string LastStand()
        {
            const int second=Production.TicksPerSecond;
            var told=new List<string>();
            foreach (var land in new[]{Siltline.District.Foundry,Siltline.District.RedSalt})
            {
                // Only the four staged squads attack. Nobody commands an army that could shoot the relief on its way.
                var game=new Skirmish(Vale.Load(land),new MatchRules(BattleMode.TownControl,versus:true,aiMask:0),17);
                var (town,unit,friend,enemies)=game.StageLastStand();
                Require(game.LastStand(unit)==null,"a quiet town called for relief");
                var relief=new Relief();
                Relief.Stand stand=null, reached=null;
                int sent=0;
                int began=game.Ticks;
                while (stand==null)
                {
                    Require(game.Ticks-began<120*second && unit.Ready,$"{town.Name}: nobody called for relief, {unit.Present} left, "+
                        $"under fire {unit.UnderFire}, {game.OwnDesk.Contacts.Count} contacts");
                    game.Tick();
                    var print=game.LanFingerprint();
                    relief.Update(game);
                    var helper=game.ReliefFor(unit);
                    Require(game.LanFingerprint()==print,"looking for a last stand changed the battle");
                    stand=relief.Of(unit.Id);
                    if (stand!=null) Require(helper==friend,$"{helper?.Call ?? "nobody"} was chosen before the nearest free squad");
                }
                int called=(game.Ticks-began)/second;
                Require(unit.UnderFire && game.OwnDesk.Contacts.Values.Count(seen=>Vector2.Distance(seen.Position,unit.Position)<=Person.RifleRange)>unit.Present,
                    "a last stand without fire or without reports of more enemies");
                // The attack ends here. What counts from now on is the way there.
                foreach (var enemy in enemies) enemy.DirectFire(game.Ticks,hold:true);
                Vector2 goal=game.MoveGoal(town.BlockCenter(stand.Block)), away=friend.Position+(friend.Position-unit.Position).normalized*40;
                var beforePlan=game.LanFingerprint();
                Require(game.ReliefPlan(unit,town,stand.Block) is { } plan && plan.helper==friend && plan.goal==goal &&
                    plan.seconds>0 && plan.seconds<float.PositiveInfinity && game.LanFingerprint()==beforePlan,
                    "the relief preview chose a different squad or destination, had no ETA or changed the battle");
                Send(goal);
                Require(game.AdvanceUntil(20*second,()=>friend.EnRoute),"the relief never set out");
                Require(game.Move(friend,away),"no way back for the relief");
                Watch(20*second,()=>stand.Helper==null,"a relief that was sent elsewhere still counted as coming");
                Send(goal);
                Watch(300*second,()=>reached==stand,"the relief never arrived");
                Require(town.BlockAt(friend.Position)==stand.Block && relief.Of(unit.Id)==null,"the relief was announced before it was there");
                Require(game.LastStand(unit)==null,"a squad with help beside it still stood alone");
                told.Add($"{town.Name} called after {called} s, relieved from {Vector2.Distance(away,goal):F0} m or less within {(game.Ticks-sent)/second} s");

                void Send(Vector2 to)
                {
                    int before=friend.Issued;
                    Require(new BattleOrder(Request.Move,friend,flag:true){Point=to}.Apply(game).Ok,"the relief order was refused");
                    (stand.Helper,stand.Goal,stand.Before,stand.SentAt)=(friend,to,before,game.Ticks);
                    sent=game.Ticks;
                }
                void Watch(int limit,Func<bool> done,string failure)
                {
                    for (int end=game.Ticks+limit;!done();)
                    {
                        Require(game.Ticks<end && unit.Ready,failure);
                        game.Tick();
                        stand.Until=game.Ticks+second;
                        reached=relief.Update(game) ?? reached;
                    }
                }
            }
            return string.Join(", ",told);
        }

        // On their march the squads make out the tank with their own eyes, too far off to hurt or be hurt, and it is gone again.
        static string Glimpse(Skirmish game,Skirmish.Ambush ambush,string battle)
        {
            var glimpse=new Skirmish.TankGlimpse(game,ambush);
            int began=game.Ticks, seenAt=-1;
            float far=0, nearest=float.PositiveInfinity;
            while (!glimpse.Over)
            {
                game.Tick();
                glimpse.Step();
                Require(game.Ticks-began<120*Production.TicksPerSecond,battle+"the tank never drove back");
                if (glimpse.Tank is not { } tank) continue;
                var foot=game.OwnGroups.Where(g=>g.Stats.Human).SelectMany(g=>game.Sections(1)[g.Id].People).ToArray();
                bool seen=foot.Any(p=>p.Mobile && new Look(p,game.Ticks,true).Sees(game.Map,tank.Leader));
                Require(!glimpse.Over || !seen,battle+"the tank vanished in plain sight");
                Require(glimpse.Over || !tank.Leader.Crew.Disabled && tank.Leader.Mobile,battle+"the distant tank was stopped");
                float distance=foot.Min(p=>Vector2.Distance(p.Position,tank.Position));
                nearest=Mathf.Min(nearest,distance);
                Require(distance>Person.AntiArmorEffective,battle+$"the tank came as near as {distance:F1} m at tick {game.Ticks}");
                if (!glimpse.Reported || seenAt>=0) continue;
                seenAt=game.Ticks;
                far=distance;
                Require(glimpse.Report!=null,battle+"the card names a tank nobody reported");
            }
            Require(seenAt>=0,battle+"nobody saw the tank");
            Require(game.OwnGroups.All(g=>Array.TrueForAll(game.Sections(1)[g.Id].People,static p=>p.Health==Condition.Fit)),battle+"the distant tank hurt somebody");
            return $"seen after {(seenAt-began)/Production.TicksPerSecond} s at {far:F0} m, closest {nearest:F1} m, gone after {(game.Ticks-began)/Production.TicksPerSecond} s";
        }

        // The first town this side doesn't hold with a squad of its own.
        static Town Unmanned(Skirmish game,int side) => game.Towns.FirstOrDefault(town=>!Manned(game,town,side));

        static bool Manned(Skirmish game,Town town,int side) => town.Owner==side && town.VacantSeconds<=0 &&
            game.Desk(side).Units.Exists(g=>g.Ready && g.Stats.Human && !g.EnRoute && town.Contains(g.Position));

        // How the rival mans the flags against an army that stays where it is.
        sealed class Staffing
        {
            // The first carrier and the first tank come before two of the squads. In 120 battles the fifth town had its
            // squad between 795 and 1,250 seconds, so a single battle can miss this.
            internal const int Deadline=20*60;
            readonly Skirmish game;
            readonly int seed;
            readonly int[] manned;
            int looked;
            readonly Dictionary<Group,(Person leader,Vector2 at,Vector2 to,float left,int since)> marches=new();
            internal bool InTime;
            internal string AtDeadline;

            internal Staffing(Skirmish game,int seed) => (this.game,this.seed,manned)=(game,seed,new int[game.Towns.Count]);

            internal void Look()
            {
                looked=game.Ticks;
                for (int i=0;i<manned.Length;i++) if (Manned(game,game.Towns[i],-1)) manned[i]=looked;
                InTime|=Unmanned(game,-1)==null && game.Seconds<=Deadline;
                if (game.Ticks==Deadline*Production.TicksPerSecond) AtDeadline=$"battle {seed}: {Deployment(game,-1)}";
                foreach (var g in game.Desk(-1).Units)
                {
                    var team=game.Sections(-1)[g.Id];
                    if (!g.Ready || !g.EnRoute || team.Wiped || team.Safe) { marches.Remove(g); continue; }
                    float left=Vector2.Distance(team.Position,g.Destination);
                    // A new goal alone is no headway. The squad has to have moved as well.
                    // Section.Position follows the leader. A replacement starts from his own position.
                    bool begun=marches.TryGetValue(g,out var march) && march.leader==team.Leader;
                    bool turned=begun && (march.to-g.Destination).sqrMagnitude>1;
                    if (!begun || (turned ? (march.at-team.Position).sqrMagnitude>1 : left<march.left-1))
                        march=(team.Leader,team.Position,g.Destination,left,game.Ticks);
                    else if (turned) march=(team.Leader,march.at,g.Destination,left,march.since);
                    marches[g]=march;
                    // Everybody gives way or helps a comrade now and then. For as long as a whole march takes, nobody does.
                    Require(game.Ticks-march.since<Commander.AdvanceTicks,$"{g.Role} {g.Id} is stuck at {team.Position} on its way to "+
                        $"{g.Destination}, {g.Activity}, battle {seed}, {game.Seconds:F0} s");
                }
            }

            internal void End()
            {
                Require(game.Result==Ending.TownsLost && game.RivalScore>=Town.Standard,
                    $"passive battle {seed}: score {game.RivalScore} at {game.Seconds:F0} s, {Deployment(game,-1)}");
                // Won before that, it counts as it stood at the last look.
                int due=Mathf.Min(Deadline*Production.TicksPerSecond,looked);
                for (int i=0;i<manned.Length;i++)
                    Require(manned[i]>=due,$"no squad in {game.Towns[i].Name} "+
                        $"from {manned[i]/Production.TicksPerSecond} s to the end, battle {seed}, {game.Seconds:F0} s: {Deployment(game,-1)}");
            }
        }

        static Staffing PassiveBattle(Vale vale,MatchRules rules,int seed)
        {
            var game=new Skirmish(vale,rules,seed);
            var staffing=new Staffing(game,seed);
            while (game.Winner==0 && game.Ticks<20*(Town.Standard+120))
            {
                game.Tick();
                if (game.Ticks%100==0) staffing.Look();
            }
            staffing.End();
            return staffing;
        }

        static string Deployment(Skirmish game,int side)
        {
            var own=game.Of(side);
            string text=$"{own.Count} units, {own.Personnel} people, {own.Supplies} stores";
            foreach (var site in own.Sites) text+=$"; {site.Type} {site.Position}";
            foreach (var town in game.Towns) text+=$"; {town.Name} {town.Held(side)}";
            foreach (var g in game.Desk(side).Units)
                if (g.Ready && (g.Stats.Human || g.Role==Role.Mole)) text+=$" [{g.Id} {g.Role} {g.Position} to {g.Destination} {g.Activity} in {g.Garrison}]";
            return text;
        }

        // Against nobody, the computer has a squad in every town before its points are in. The squads the other side begins
        // with go home first: they shoot into the nearest town, and who wins there is luck.
        static void EveryTown(Vale vale,MatchRules rules,int seed)
        {
            var game=new Skirmish(vale,rules,seed);
            foreach (var team in game.Sections(-1)) team.Safe=true;
            var empty=game.Towns[0];
            while (empty!=null && game.Winner==0 && game.Ticks<20*(Town.Standard+120))
            {
                game.AdvanceSeconds(5);
                empty=Unmanned(game,1);
            }
            Require(empty==null,$"no squad in {empty?.Name} by the end, battle {seed}, {game.Seconds:F0} s: {Deployment(game,1)}");
        }

        internal static string Run(Vale vale)
        {
            FullTruck();
            OpeningChoices(vale);
            FogOrders(vale);
            LastGuard(vale);
            AwaitsRelief(vale);
            VehicleWaits(vale);
            StreetWatch(vale);
            BlockedStreet(vale);
            Require(new MatchRules(BattleMode.TownControl).TownTarget==Town.Short,"default points");
            var rules=new MatchRules(BattleMode.TownControl,townTarget:Town.Standard);
            Require(rules.TownTarget==Town.Standard,"standard points");
            foreach (int target in new[]{Town.Short,Town.Medium,Town.Standard,Town.Long})
            {
                var match=new MatchRules(BattleMode.TownControl,townTarget:target);
                int Result(int a,int b) => Town.Winner(stackalloc int[]{a,b},match.TownTarget,out _);
                Require(Result(target-1,0)==0 && Result(target,target)==0 && Result(target,0)==1 && Result(0,target)==-1 &&
                    Result(target+1,target)==1 && Result(target,target+1)==-1,"point goal or side-biased tiebreak "+target);
                for (int count=3;count<=4;count++)
                {
                    var lobby=match.Armies(count,0).WithFaction(2,Faction.China).With(rival:Difficulty.Easy);
                    int goal=lobby.TownTarget;
                    Require(goal<match.TownTarget && goal==Town.GoalFor(target,lobby.Parties) && lobby.TownPreset==target &&
                        lobby.Armies(2,0).TownTarget==target,"point choice changed with seats");
                    var points=new int[count];
                    points[^1]=goal-1;
                    Require(Town.Winner(points,goal,out _)==0,"last army won a point early");
                    points[^1]++;
                    Require(Town.Winner(points,goal,out _)==MatchRules.SideAt(count-1),"last army missed its goal");
                    match=lobby;
                }
            }
            var game=new Skirmish(vale,rules,17);
            FreeTowns(vale,game);
            // RedSalt checks all opening routes. This case follows the fight.
            string summary=vale.Name;
            Require(game.Towns.Count==5 && game.Rules.Deadline==0,"setup");
            EvenStarts();
            TwoAgainstTwo(vale);
            SettledTowns(game);
            if (vale.Id==Siltline.District.Foundry) StreetGuard(game.Map);
            TownTrips(game);
            GuardStaffing();
            SendCrew();
            Handover(game);
            // The people of those scenes still stand on that map and are walked around. Both openings start on a clean one.
            game=new Skirmish(vale,rules,17);
            var replay=new Skirmish(vale,rules,17);
            while (game.Seconds<DeliverySchedule.First+DeliverySchedule.Period) { game.Tick(); replay.Tick(); }
            // A patrol loss before the second delivery must not cancel out a reinforcement.
            Require(game.Rival.Enlisted>game.OpeningCount,"first truck failed to bring reinforcements");
            // As long as the computer reckons with for the march to the nearest town, and the time it takes to win it.
            float opening=Commander.AdvanceTicks*Mathf.Max(1,game.Towns.Min(t=>Vector2.Distance(t.Center,game.Rival.Yard))/250)/Production.TicksPerSecond+Town.Seconds;
            while (game.Seconds<opening && game.RivalScore==0) { game.Tick(); replay.Tick(); }
            Require(game.StateHash()==replay.StateHash() && game.RivalScore>0,"opening stalled or diverged");
            ReportResponse(replay);
            Territory();
            StreetMemory(vale);
            FriendlyTown(vale);
            LastTown(vale);
            KillReports();
            CourseCalls(vale);
            DownTally();
            Swing();
            RopePresence();
            Flags(replay);
            ArmedPosts(replay.Map);
            Forecast(game.Map);
            TownLead(game.Map);
            var loss=new Skirmish(vale,rules,17);
            var held=loss.Towns[0];
            for (int t=0;t<Town.Seconds;t++) held.Advance(true,false);
            Require(held.Owner==1,"Alder failed to secure the flag");
            loss.StageCheck(-1,Role.Line,held.BlockCenter(0));
            loss.AdvanceTicks(60);
            var alerts=loss.Headquarters.Log.FindAll(d=>d.Urgent && d.Position==held.Center);
            Require(held.Owner==1 && held.Claim==-3 && held.Income==0 && alerts.Count==1 && alerts[0].At==20,
                "unopposed flag loss must alert its owner once on the first missed point");
            Relief(replay);
            CounterOrders(replay);
            FourForces(replay.Map);
            Handovers(replay.Map);
            for (int i=0;i<4;i++) Counterattack(replay.Map,i);
            StreetFight(replay.Map);
            for (int seed=17;seed<23;seed++) HuntingGround(vale,seed);
            HeldHouse(vale);
            HouseShelling(vale);
            // One fight in twenty or so goes to the carrier.
            Skirmish challenge=null;
            // It costs a launcher team in one of ten, and two or more in one of a hundred: over 120 seeds 12 or 13 teams.
            const int fights=6;
            int wins=0, costly=0;
            for (int seed=17;seed<17+fights;seed++)
            {
                var fight=LoneCarrier(vale,seed,out bool stood,out int launchers);
                if (launchers>=2) ++costly;
                if (!stood) continue;
                ++wins;
                if (challenge!=null) continue;
                challenge=fight;
                Require(challenge.StateHash()==LoneCarrier(vale,seed,out _,out _).StateHash(),"lone IFV replay diverged");
            }
            Require(wins>=fights-1,$"the town fell to a lone IFV in {fights-wins} of {fights} games");
            Require(costly<=1,$"launcher teams walked past the lone IFV one after another in {costly} of {fights} games");
            summary+=$"; lone IFV arrived and reported, {challenge.Towns[4].Name} defended and scoring at "+
                $"{challenge.Seconds:F1}s (company {challenge.CompanyScore}, rival {challenge.RivalScore}, replay {challenge.StateHash():X})";
            var staffing=new Staffing(game,17);
            var deployed=new HashSet<Role>();
            int peakLines=0,earlyPosts=0,dugIn=-1,rifles=0,sections=0;
            // Towns where the rival has held a quarter. Spare trucks and medics wait behind those, not ahead of the squads.
            var reached=new bool[game.Towns.Count];
            int waited=0;
            while (game.Winner==0 && game.Ticks<20*(Town.Standard+120))
            {
                game.Tick();
                for (int i=0;i<reached.Length;i++) reached[i]|=game.Towns[i].Held(-1)>0;
                if (game.Ticks%100!=0) continue;
                foreach (var g in game.ResidentDesk.Units)
                {
                    if (!g.Ready || g.Task!="Staff service point") continue;
                    int behind=0;
                    for (int i=1;i<reached.Length;i++)
                        if ((game.Towns[i].Center-g.Destination).sqrMagnitude<(game.Towns[behind].Center-g.Destination).sqrMagnitude) behind=i;
                    var town=game.Towns[behind];
                    Require(reached[behind] || Vector2.Distance(town.Center,game.Rival.Yard)<Vector2.Distance(town.Center,game.Company.Yard),
                        $"{g.Role} {g.Id} waits at {town.Name} before a squad is there, at {game.Seconds:F0}s");
                    ++waited;
                }
                int lines=0,posts=0;
                foreach (var s in game.Sections(-1))
                {
                    if (s.Stats.Unarmed || s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    if (s.Role==Role.Line) ++lines;
                    if (s.Role is Role.Line or Role.Guard or Role.AntiArmor or Role.Sniper) ++posts;
                    foreach (var town in game.Towns)
                        if (s.Stats.Human ? town.Contains(s.Position) : Vector2.Distance(s.Position,town.Center)<40)
                            deployed.Add(s.Role);
                }
                // Rifles must not fill the whole front on their own.
                if (posts>=game.Towns.Count)
                {
                    Require(lines<posts,$"rifle-only front at {game.Seconds:F0}s: {lines} rifles, {posts} sections");
                    rifles+=lines;
                    sections+=posts;
                }
                peakLines=Mathf.Max(peakLines,lines);
                if (game.Seconds<=600) earlyPosts=Mathf.Max(earlyPosts,posts);
                staffing.Look();
                // The rival digs in at a flag it holds: the whole guard sits in the trench it was sent to.
                if (dugIn<0)
                    foreach (var s in game.Sections(-1))
                        if (s.Leader.Mobile && s.Accepted.TrenchPosts!=null && Array.TrueForAll(s.People,p=>!p.Mobile || p.InTrench))
                            foreach (var town in game.Towns)
                                if (town.Owner<0 && town.Contains(s.Position)) dugIn=(int)game.Seconds;
                Require(game.Resident.Attacks==0 && !game.Company.Sites[0].Lost,"scripted base attack");
            }
            staffing.End();
            Require(game.Seconds>=Town.Standard/5+Town.Seconds,"faster than a five-town sweep");
            Require(dugIn>=0,$"no guard in a trench at a town the rival holds: score {game.RivalScore} at {game.Seconds:F0}s, {Deployment(game,-1)}");
            Require(waited>0,"no spare truck or medic ever waited behind the front");
            // The computer buys two rifle squads to each machine gun squad, and launchers and marksmen besides.
            Require(3*rifles<=2*sections,$"rifles are {100f*rifles/sections:F0} % of the squads at the front, more than two in three");
            Require(earlyPosts>=game.Towns.Count,
                $"staffing five flags: {earlyPosts} sections by minute ten, peak rifles={peakLines}");
            Require(deployed.Contains(Role.AntiArmor) && deployed.Contains(Role.Guard) &&
                deployed.Contains(Role.IFV) && deployed.Contains(Role.Tank),
                $"town deployments: {string.Join(", ",deployed)}, peak rifles={peakLines}, {game.Seconds:F0}s, {Deployment(game,-1)}");
            int end=game.Ticks;
            game.Tick();
            Require(game.Ticks==end,"continued after victory");
            // One battle proves little.
            var starts=new[]{staffing,PassiveBattle(vale,rules,18),PassiveBattle(vale,rules,19)};
            var late=Array.FindAll(starts,s=>!s.InTime);
            Require(late.Length<=1,$"{late.Length} of 3 battles had a flag without a squad at {Staffing.Deadline} s: "+
                string.Join(" | ",late.Select(s=>s.AtDeadline)));
            // The same question from the other corner.
            for (int seed=17;seed<19;seed++) EveryTown(vale,new MatchRules(BattleMode.TownControl,townTarget:Town.Standard,versus:true,aiMask:1),seed);

            // Same sim path as -check-towns, with no camera or input devices.
            // The player scenario selects the short goal; the passive battle above uses Standard.
            var player=new Skirmish(vale,new MatchRules(BattleMode.TownControl,townTarget:Town.Short));
            var first=player.Towns[0];
            Require(player.CompanyScore==0 && player.RivalScore==0 && first.Owner==0,"fresh match");
            var infantry=player.Groups[0];
            int left=first.Approach(infantry,0);
            int right=first.Approach(player.Groups[1],1<<left);
            player.CheckOpeningRoster();
            Require(left!=right && player.Move(infantry,first.BlockCenter(left),run:true) &&
                player.Move(player.Groups[1],first.BlockCenter(right),run:true),"opening orders");
            while (player.CompanyScore==0 && player.Ticks<150*Production.TicksPerSecond) player.Tick();
            int score=player.CompanyScore;
            Require(score>0 && first.Owner==1,"company never reached first town");
            var disputed=player.StageTownContest();
            Require(first.Contested && player.CompanyScore==score,
                $"contest at {disputed}, blocks {left}/{right}, {first.Held(1)} paying, score {score} to {player.CompanyScore}, contested {first.Contested}");
            player.FinishTownCheck();
            Require(player.Result==Ending.TownsWon,$"company score {player.CompanyScore} vs {player.RivalScore}");
            return summary+$"; deployed {string.Join(", ",deployed)}, peak rifles={peakLines}"+
                $"; resident staffed every flag, sat in its trench at a held town at {dugIn}s and won at {game.Seconds:F0}s; company won at {player.Seconds:F0}s";
        }
    }
}
