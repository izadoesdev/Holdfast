using System;
using System.Collections.Generic;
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
            Require(game.Map.Width==FieldSize.Standard.Width && game.Map.Height==FieldSize.Standard.Height && layout.Id==Siltline.District.RedSalt &&
                !game.Company.OpenCountry && !game.Rival.OpenCountry,"wrong desert survey or opening services");
            Opening(game);
            StreetReports(game);
            HomeGround(game);
            Opening(new Skirmish(layout,new MatchRules(BattleMode.Conquest,teamCount:3)));
            Opening(new Skirmish(layout,new MatchRules(BattleMode.TownControl,teamCount:4)));
            Opening(new Skirmish(layout,new MatchRules(BattleMode.Holdout,alderFaction:Faction.FreeTowns)));
            Opening(new Skirmish(layout,new MatchRules(BattleMode.Breakthrough,alderFaction:Faction.Frontier)));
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

        static void StreetReports(Skirmish game)
        {
            var flag=new Town(game.Map,0);
            var group=game.Groups[0];
            int near=flag.Approach(group,0,false),far=(near+2)%Town.BlockCount;
            var partial=new Town.Observation(flag,1<<far);
            var attack=new Town.Presence();
            attack.Add(-group.Side,flag.Block(near),true);
            flag.Block(near).Advance(attack);
            Require(partial.Block(near)==null && partial.Claim==null &&
                new Town.Observation(flag,1<<near).Claim==flag.Block(near),"a hidden capture changed the reported street");
            for (int tick=1;tick<=Town.Seconds;tick++) flag.Block(near).Advance(attack);
            Require(flag.Block(near).Owner==-group.Side && partial.Held(-group.Side)==0 &&
                flag.Approach(group,0,false,partial.Seen)==near && flag.Approach(group,0,false)!=near,
                "town order or street count disclosed an unseen occupation");
            Require(partial.Block(far)==flag.Block(far) && flag.Approach(group,1<<near,false,partial.Seen)!=near,
                "fog removed a known street or a friendly reservation");
            var desk=new CommandPost();
            DecisionChecks.Station(desk,game.Map,Role.Line,flag.BlockCenter(near),1);
            var known=flag.Reported(desk,1);
            Require(known.Block(near)!=null && known.Block(far)==null &&
                flag.Reported(desk,1+CommandPost.Expiry).Seen==0,"commander saw an unreported or expired street");
        }

        internal static string City(Vale layout)
        {
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl),17);
            Require(game.Towns.Count==5 && game.Towns[2].Name=="Union Square","wrong city objectives");
            Opening(game);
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
            foreach (var army in game.Armies)
            {
                var section=game.Sections(army.Side)[0];
                var town=game.ForwardObjective(army.Side);
                Require(!town.Contains(section.Position) && Vector2.Distance(section.Position,town.Center)<
                    Vector2.Distance(army.Yard,town.Center),"patrol did not start on the approach to "+town.Name);
            }
            var first=game.Wells;
            Require(game.Move(game.Groups[0],first.BlockCenter(3)),"no opening order");
            for (int i=0;i<120*Production.TicksPerSecond && first.Held(1)==0;i++) game.Tick();
            Require(first.Held(1)>0,"patrol failed to secure South Works");
            Opening(new Skirmish(layout,new MatchRules(BattleMode.TownControl,teamCount:4)));
            Opening(new Skirmish(layout,new MatchRules(BattleMode.Conquest,teamCount:3)));
            Opening(new Skirmish(layout,new MatchRules(BattleMode.Holdout,alderFaction:Faction.FreeTowns)));
            Opening(new Skirmish(layout,new MatchRules(BattleMode.Breakthrough,alderFaction:Faction.Frontier)));
            return $"{tall} slabs, {courts} courts, first block at {game.Ticks/20f:F1}s";
        }

        static void Opening(Skirmish game)
        {
            game.CheckOpeningRoster();
            var map=game.Map;
            foreach (var f in game.Armies)
            {
                var teams=game.Sections(f.Side);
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
                // every protected start, even with a different faction in that seat.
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
                            Require(gap>Skirmish.YardProtection(home)+unit.MaxRange+Skirmish.PatternRadius(unit.Family),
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
            var type=game.Map.Layout.OpenCountry ? Works.Clinic : Works.Bunkhouse;
            foreach (var force in new[]{game.Company,game.Rival})
            {
                int sites=0;
                for (int i=-4;i<=4;i++)
                for (int j=-4;j<=4;j++)
                {
                    var at=force.Yard+new Vector2(i,j)*14;
                    if (game.Placement(force,type,at,0,clearGrowth:false)==null) ++sites;
                }
                Require(sites>=24,game.Map.Layout.Name+" cramped yard on side "+force.Side);
                yards+=$" {sites} plots";
            }
            return yards;
        }

        static string Routes(Skirmish game)
        {
            var map=game.Map;
            Require(game.Towns.Count==5,map.Layout.Name+" town count");
            var path=new List<Vector2>();
            // Time to first claim depends on the second squad reaching a
            // different block. No squad is sent to the junction any more.
            string legs="";
            float Approach(IReadOnlyList<Group> squads,Town town)
            {
                float longest=0;
                int assigned=0;
                for (int i=0;i<2;i++)
                {
                    var group=squads[i];
                    int block=town.Approach(group,assigned,false);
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
                Require(map.Layout.OpenCountry ? buildings.Count==0 : buildings.Count>=2 &&
                    buildings.Exists(b=>Vector2.Distance(b.Center,town.Center)>20),
                    $"{town.Name} does not include its outer streets");
                foreach (var other in game.Towns)
                    Require(other==town || other.Name!=town.Name && Vector2.Distance(other.Center,town.Center)>80,
                        "duplicate or crowded: "+town.Name);
                legs+=$"\n{town.Name}";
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

        static int Area(ControlHistory field)
        {
            int held=0;
            foreach (var s in field.Strength) if (s.own>=ControlHistory.BorderLevel) ++held;
            return held;
        }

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
            Require(FieldHud.ControlFade(62,0,1)==0 && FieldHud.ControlFade(120,0,1)==0,
                "control covered the field as soon as unit counters appeared");
            float first=FieldHud.ControlFade(300,0,1f/60);
            float wide=FieldHud.ControlFade(300,first,1);
            Require(first>0 && first<wide && wide==1 && FieldHud.ControlFade(FieldSize.Standard.Width,wide,1)==wide,
                "control snapped on or faded away at district zoom");
            float returning=FieldHud.ControlFade(225,wide,1);
            Require(returning>0 && returning<wide && FieldHud.ControlFade(42,returning,1f/60)==0,
                "zooming back to a unit left control over close play");
            float pinned=FieldHud.ControlFade(42,0,1f/60,pinned:true);
            float released=FieldHud.ControlFade(225,pinned,1f/60);
            Require(pinned==1 && released>returning && released<pinned && FieldHud.ControlFade(42,pinned,1f/60)==0,
                "unpinning flashed an old zoom level or left close control on");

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
            var entering=new Color32(160,160,160,0);
            var interrupted=FieldHud.NextFront(entering,160,0,.5f,switched:false);
            Require(interrupted.a>0 && FieldHud.Zone(interrupted.b,interrupted.a)==1 &&
                FieldHud.Zone(interrupted.r,interrupted.g)==1,"an unrelated flag change flashed a contest");
            var switched=FieldHud.NextFront(entering,0,0,.5f,switched:true);
            Require(FieldHud.Zone(switched.b,switched.a)==0 && FieldHud.Zone(switched.r,switched.g)==0,
                "the next viewer inherited the previous observer's frontier");

            const int width=27, height=9;
            var history=new ControlHistory(width,height);
            var cost=new byte[width*height];
            Array.Fill(cost,(byte)5);
            int end=cost.Length-1;
            var reports=new List<(int cell,int strength)>{(0,188),(0,156),(end,-180)};
            history.Survey(cost,ref reports);
            // Eight diagonals cost seven each, then eighteen straight steps cost five.
            Require(history.Strength[end]==(42,180) && history.Strength[0]==(188,34),
                "control failed to cross the map in both directions");
            reports.Clear();
            reports.Add((0,188));
            reports.Add((0,156));
            reports.Add((0,-180));
            Require(history.Survey(cost,ref reports) && history.Strength[end]==(42,34) &&
                history.Strength[0]==(188,180),"moving one report left its old influence or displaced a stationary source");
            reports.Clear();
            reports.Add((0,156));
            history.Survey(cost,ref reports);
            Require(history.Strength[end]==(10,0) && history.Strength[0]==(156,0),
                "expired reports still extended or contested control");

            history.ResetDistrict();
            for (int i=8;i<cost.Length;i+=width) cost[i]=255;
            reports.Clear();
            reports.Add((end,-180));
            history.Survey(cost,ref reports);
            Require(history.Strength[0]==(0,0) && history.Strength[end]==(0,180),
                "a new district inherited control or spread it through a blocked column");
            var fronts=new Color32[cost.Length];
            history.Apply(fronts);
            reports.Clear();
            reports.Add((end,-180));
            Require(!history.Survey(cost,ref reports),"unchanged reports restarted the frontier fade");
            reports.Add((0,160));
            history.Survey(cost,ref reports);
            history.Apply(fronts,.5f);
            Require(fronts[end].g==180 && fronts[end].a==90 && fronts[0].r==160 && fronts[0].b==0,
                "a report behind an obstruction interrupted a fading frontier");
            var totals=new FieldHud.ControlTotals();
            Require(totals.Count(fronts,0)[0]==fronts.Length && totals.Count(fronts,.5f)[2]>0 &&
                totals.Count(fronts,.5f)[1]==0 && totals.Count(fronts,1)[1]>0,
                "map shares missed a threshold crossing during the interrupted fade");
            history.Apply();
            history.Apply(fronts,switched:true);
            Require(fronts[end].a==180 && fronts[0].b==160,
                "returning from a local view skipped unchanged command claims");
            totals.Invalidate();
            int held=totals.Count(fronts,1)[1];
            Require(held>0 && totals.Count(fronts,0)[1]==held && totals.Count(fronts,0)[2]>0,
                "reopening the control panel kept the previous observer's fade");

            var flags=new List<FieldHud.ControlFlag>{new(0,0,20),new FieldHud.ControlFlag(end,1,20).For(-1,true,1)};
            Require(history.Apply(fronts,flags:flags,flagsChanged:true) &&
                FieldHud.Zone(fronts[0].r,fronts[0].g)==0 && FieldHud.Zone(fronts[end].b,fronts[end].a)==3,
                "a flag change missed a neutral or contested cell without new reports");
            reports.Clear();
            reports.Add((0,155));
            reports.Add((end,-180));
            history.Survey(cost,ref reports);
            Require(!history.Apply(fronts,flags:flags),
                "a weaker report requested an upload of the unchanged field");
            flags[0]=flags[0].For(1,false,1);
            Require(history.Apply(fronts,flags:flags,flagsChanged:true) && fronts[0].r==160 &&
                FieldHud.Zone(fronts[0].b,fronts[0].a)==1 && fronts[end].g==180,
                "recapture lost the underlying claim or changed an unrelated flag");
            Require(history.Apply(fronts,switched:true,flags:flags) && fronts[0].b==160 &&
                !history.Apply(fronts,switched:true,flags:flags),
                "observer switch retained an old fade or re-uploaded identical pixels");

            var local=new ControlHistory(width,height,history);
            local.Apply(fronts,switched:true,flags:flags);
            Require(fronts[width].r==0 && fronts[end-width].g==0 && fronts[0].r==148 && fronts[end].g==148,
                "an empty local view inherited command contacts or lost public flags");
            history.Apply(fronts,switched:true,flags:flags);
            Require(fronts[width].r>0 && fronts[end-width].g>0 && fronts[0].r==160,
                "a local view discarded the hidden command history");
            history.ClearClaims();
            history.Apply(fronts,switched:true,flags:flags);
            Require(fronts[0].r==155 && fronts[0].b==155,
                "a new observer with identical reports kept the previous observer's stronger claim");
            flags[0]=flags[0].For(1,false,-1);
            history.Apply(fronts,switched:true,flags:flags);
            Require(FieldHud.Zone(fronts[0].r,fronts[0].g)==2 && FieldHud.Zone(fronts[0].b,fronts[0].a)==2,
                "changing sides kept the previous viewer's flag colours");

            // The first row must keep fading when the only new report is across a blocked row.
            history.ResetDistrict();
            Array.Fill(cost,(byte)255,width*(height/2),width);
            var hidden=new Color32[cost.Length];
            reports.Clear();
            reports.Add((0,160));
            history.Survey(cost,ref reports);
            history.Apply(hidden);
            reports.Clear();
            reports.Add((0,160));
            reports.Add((end,-180));
            history.Survey(cost,ref reports);
            history.Apply(hidden,.5f);
            Require(hidden[0].b==80 && hidden[width].r==155 && hidden[end-width].g==175 &&
                hidden[width*(height/2+1)].r==0,"a distant report lost a pending fade or crossed a blocked row");
        }

        static void Place(Section team,Vector2 point)
        {
            foreach (var p in team.People) p.Position=point;
        }

        static Section Post(Battlefield map,List<Person> people,int side,Vector2 point,Role role=Role.Line)
        {
            var team=new Section(people.Count,side,Profile.Roster[(int)role],"Guard",point,-1,map,
                people.Count,faction:Faction.FreeTowns);
            Place(team,point);
            people.AddRange(team.People);
            return team;
        }

        static void SupportPosts(Battlefield map)
        {
            foreach (var (support,combat) in new[]{(Role.Medic,Role.Guard),(Role.Mortar,Role.AntiArmor),(Role.Drone,Role.Sniper)})
            {
                var town=new Town(map,0);
                var block=town.Block(0);
                var at=town.BlockCenter(0);
                var people=new List<Person>();
                var crew=Post(map,people,2,at,support);
                var squad=Post(map,people,2,map.Yard,combat);
                var rival=Post(map,people,-1,map.Yard);
                void Hold(int seconds)
                {
                    for (int i=0;i<seconds;i++) town.Sample(people);
                }

                squad.Leader.Position=at;
                Hold(Town.Seconds);
                Require(block.Owner==0 && block.Claimant==0 && !block.Contested,support+" captured with one combat soldier");
                Place(squad,at);
                Hold(Town.Seconds-1);
                Place(rival,at);
                Hold(1);
                Require(block.Contested && block.PhaseLeft==1,combat+" lost a live claim during a contest");
                Place(squad,map.Yard);
                people.Reverse();
                Hold(1);
                Require(block.Contested && block.Receding && block.PhaseLeft==Town.Seconds-2,support+" froze a departed squad's claim");
                Place(rival,map.Yard);
                Hold(1);
                Require(block.Receding && block.PhaseLeft==Town.Seconds-3,support+" advanced an abandoned claim");
                Place(squad,at);
                Hold(3);
                Require(block.Owner==2 && block.Scoring==0,combat+" failed to finish the capture on time");

                Place(squad,map.Yard);
                Place(crew,map.Yard);
                Hold(2);
                Place(crew,at);
                Hold(2);
                Require(block.Scoring==2 && !block.Empty && block.GraceUsed==1,support+" failed to relieve the post");
                Place(crew,map.Yard);
                Place(rival,at);
                Hold(2);
                Place(crew,at);
                Hold(2);
                Require(block.Contested && block.Claimant==0 && block.Owner==2,support+" failed to repel the attack");
                Place(rival,map.Yard);
                Place(crew,map.Yard);
                Post(map,people,-2,at,support);
                Hold(Town.Seconds);
                Require(block.Contested && block.Owner==2 && block.Claimant==0 && block.Income==0,
                    support+" failed to contest without neutralizing");
            }
        }

        static void Flags(Skirmish game)
        {
            var flag=new Town(game.Map,0);
            var outside=flag.Center+Vector2.right*(Town.SearchRadius+1);
            var first=flag.BlockCenter(0);
            var next=flag.BlockCenter(1);
            var vehicle=game.Sections(-1)[2];
            Place(vehicle,first);
            var sample=new List<Person>(vehicle.People);
            var squad=Post(game.Map,sample,1,outside);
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
            squad.Riding=vehicle;
            NoVote("passengers");
            squad.Riding=null;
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
            squad.People[5].Position=next;
            flag.Sample(sample);
            Require(flag.Block(0).Receding && flag.Block(0).PhaseLeft==1 && flag.Block(1).Claim==1 &&
                !flag.Block(1).Receding && flag.Income==0,"section failed to shift to its strongest block");
            for (int i=1;i<=Town.Seconds;i++) flag.Sample(sample);
            Require(flag.Held(1)==1 && flag.Owner==0 && flag.Scoring==0 && flag.Income==0,
                "one section earned town income");
            Place(squad,outside);
            flag.Sample(sample);
            Require(flag.Approach(game.Groups[0],0,false)==1 && flag.Approach(game.Groups[0],1<<1,false)!=1,
                "town order bypassed an empty post or sent both relief squads there");
            for (int i=1;i<=Town.Grace;i++) flag.Sample(sample);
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
            int Result(int a,int b) => Town.Winner(stackalloc int[]{a,b},game.Rules.TownTarget,out _);
            Require(game.TownWinner()==0 && Result(Town.Standard,Town.Standard)==0 &&
                Result(Town.Standard+1,Town.Standard)==1 && Result(Town.Standard,Town.Standard+1)==-1,
                "HQ shortcut or side-biased tiebreak");
        }

        static void FriendlyTown(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,teamCount:4,aiMask:0));
            void Seconds(int count)
            {
                for (int i=0;i<count*Production.TicksPerSecond;i++) game.Tick();
            }

            // None of the four armies should need a local camera to hold its rear.
            for (int i=0;i<4;i++)
                game.StageCheck(MatchRules.SideAt(i),Role.Line,game.Towns[i].BlockCenter(0));
            Seconds(Town.Seconds+1);
            for (int i=0;i<4;i++)
            {
                int side=MatchRules.SideAt(i);
                var flag=game.Towns[i];
                Require(flag.Held(side)==1 && flag.Owner==0 && game.Score(side)==0,
                    flag.Name+" counted an isolated squad as a perimeter");
                game.StageTownPatrol(side,flag);
            }
            game.Viewer=-2;
            Seconds(1);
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
                Seconds(1);
            }
            Report(town.Center+Vector2.up*220);
            Require(town.Scoring==1 && game.CompanyScore==2,"distant report stopped a safe town");
            Report(town.Center+Vector2.up*95);
            Require(town.Held(1)==1 && town.RequiredBlocks(1)==2 && town.Owner==0 && town.Income==0 &&
                game.CompanyScore==2,"a rival approach left one block paying");
            game.Headquarters.Contacts.Remove(enemy.Key);
            game.StageTownPatrol(1,town);
            Seconds(1);
            Require(town.RequiredBlocks(1)==1 && town.Scoring==1 && game.CompanyScore==3,
                "retaking the approaches lost the already captured block");

            var people=new List<Person>();
            var guard=Post(game.Map,people,1,town.BlockCenter(0));
            var raiders=Post(game.Map,people,-1,town.BlockCenter(1));
            town.Sample(people);
            Require(town.Held(1)==1 && town.RequiredBlocks(1)==2 && town.Scoring==0,"fighting on a second street paid");
            Place(raiders,game.Rival.Yard);
            town.Sample(people);
            Require(town.Income==1,"clearing the street did not restore control");
            Place(guard,game.Company.Yard);
            town.Sample(people);
            var flags=new[]{town};
            Require(town.Empty && town.VacantSeconds==1 &&
                Town.Forecast(flags,Town.Grace,1,0)==(1,0,1,Town.Grace-1) &&
                Town.Forecast(flags,Town.Grace+1,1,0).winner==0,"single-block expiry or forecast");
            for (int i=1;i<Town.Grace;i++) town.Sample(people);
            Require(town.Scoring==1 && town.Income==0,"last grace point for a lone block");
            town.Sample(people);
            Require(town.Owner==0 && town.Abandoned && town.Scoring==0,"one block never expired");
            Debug.Log("Friendly perimeter: all four armies scored with one block, lost the bonus at the front, recovered and expired");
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
            for (int i=1;i<Town.Seconds;i++) town.Sample(people);
            var block=town.Block(corner);
            Require(block.Claim==1-Town.Seconds && !block.Contested,"two lone scouts pooled a vote");
            Place(birch,street);
            Place(flint,street);
            town.Sample(people);
            people.Reverse();
            town.Sample(people);
            Require(block.Contested && block.PhaseLeft==1 && block.Scoring==0 && town.Held(1)==2 &&
                town.Held(-1)==1 && town.Scoring==1 && town.Income==1,
                "a three-way contest stopped scoring in the house and trench");
            Place(birch,map.Yard);
            Place(flint,map.Yard);
            town.Sample(people);
            Require(block.Owner==-1 && block.Scoring==0 && town.Scoring==1 && town.Income==0,
                "last block skipped its first full second");
            town.Sample(people);
            Require(town.Held(1)==2 && town.Held(-1)==2 && town.Scoring==0 && town.Owner==0,
                "a 2-2 split paid a point");

            Place(rival,map.Yard);
            Place(birch,street);
            town.Sample(people);
            town.Sample(people);
            Require(block.Claim==2 && town.Scoring==1,"challenge failed to break a tied town");
            Place(birch,map.Yard);
            town.Sample(people);
            Require(block.Empty && block.Receding && block.PhaseLeft==1 && town.Scoring==0,
                "retreat failed to restore the tied block during recovery");
            for (int i=1;i<Town.Grace-1;i++) town.Sample(people);
            var pace=Town.Forecast(new[]{town},2,0,0);
            Require(block.VacantSeconds==Town.Grace-1 && pace==(0,0,1,3),
                "forecast missed an idle town becoming payable after a single block expired");
            town.Sample(people);
            Require(town.Scoring==0 && town.Income==1,"grace stopped one second early");
            town.Sample(people);
            Require(block.Abandoned && town.Scoring==1 && town.Held(-1)==1,"grace expired across blocks");
            Place(rival,street);
            for (int i=0;i<=Town.Seconds;i++) town.Sample(people);
            Require(town.Held(-1)==2 && town.Scoring==0 && town.Income==0,"relief failed to retake the block");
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
                for (int t=1;t<=rules.TownTarget+Town.Grace;t++)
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
                    int outcome=Town.Winner(new[]{blue,red},rules.TownTarget,out _);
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
                for (int i=0;i<=Town.Seconds;i++) flag.Sample(guards);
            var rates=new int[4];
            var scores=new[]{100,100,100,96};
            var pace=Town.Forecast(flags,100,scores,rates);
            Require(rates[0]==1 && rates[1]==1 && rates[2]==1 && rates[3]==2 &&
                pace.winner==-2 && pace.seconds==5,"fourth force failed to pass three tied leaders");
            for (int i=1;i<Town.Grace;i++) flags[4].Advance(false,false);
            Require(Town.Forecast(flags,100,scores,rates).winner==0,"expired flag broke a lasting tie");
            scores[1]=99;
            for (int i=1;i<Town.Grace;i++) flags[0].Advance(false,false);
            pace=Town.Forecast(flags,100,scores,rates);
            Require(pace.winner==2 && pace.seconds==2,"wrong lead after simultaneous flag expiry");

            var birch=flags[2];
            Require(birch.SecureFor(2) && !birch.SecureFor(1),"rival Free Towns shared control");
            Place(first[0],birch.BlockCenter(0));
            birch.Sample(guards);
            Require(birch.Contested && birch.Scoring==0 && birch.Held(2)==1 && birch.Block(0).Contested,
                "Alder and Birch shared a block or the contest stopped the other block");
            Place(first[2],flags[0].BlockCenter(0));
            birch.Sample(guards);
            Require(birch.Claimant==1 && birch.Claim==1,"wrong attacker at Birch");
            Place(first[0],flags[0].BlockCenter(0));
            Place(first[3],birch.BlockCenter(0));
            birch.Sample(guards);
            Require(birch.Claim==0 && birch.Income==0 && !birch.SecureFor(2),
                "changing attackers transferred progress or resumed scoring");
            for (int i=0;i<Town.Seconds;i++) birch.Sample(guards);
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
            void Hold(int seconds)
            {
                for (int i=0;i<seconds;i++) town.Sample(people);
            }

            Hold(Town.Seconds);
            Place(guard,map.Yard);
            Hold(Town.Grace-1);
            Place(guard,left);
            Hold(1);
            Require(town.SecureFor(side) && town.Income==side && town.Scoring==side,
                "relief left a staffed town counting down");
            Place(guard,map.Yard);
            Hold(1);
            Require(town.VacantSeconds==Town.Grace && town.Scoring==side && town.Income==0,
                "a passing squad renewed the vacancy grace");
            Place(guard,left);
            Hold(4);
            Place(guard,map.Yard);
            Hold(1);
            var scores=new int[4];
            var rates=new int[4];
            var flags=new[]{town};
            Require(town.VacantSeconds==Town.Grace-2 && Town.Forecast(flags,2,scores,rates)==(side,2) &&
                rates[army]==1 && Town.Forecast(flags,3,scores,rates).winner==0,
                "partial relief and the projected points disagree");

            Place(assault,left);
            Place(reserve,left);
            Hold(Town.Seconds-1);
            Require(post.Owner==side && post.Claimant==-side && post.PhaseLeft==1 && town.Scoring==0,
                "stacking attackers sped up neutralization");
            Place(guard,left);
            Hold(1);
            Require(post.Contested && post.Receding && post.PhaseLeft==Town.Seconds-2 && town.Income==0,
                "defenders failed to push back the attack");
            people.Reverse();
            Hold(Town.Seconds-2);
            Require(post.Claimant==0 && post.Contested && town.Scoring==0 && post.Owner==side,
                "the last attacker kept a claim or a contested street paid");
            Place(assault,map.Yard);
            Place(reserve,map.Yard);
            Hold(1);
            Require(town.SecureFor(side) && town.Scoring==side,"failed to resume scoring after defence");
            Place(guard,map.Yard);
            Hold(1);
            Require(town.VacantSeconds==Town.Grace-1,"fighting restored vacancy time");

            Place(rear,map.Yard);
            Place(assault,left);
            Place(reserve,right);
            Hold(Town.Seconds);
            Require(town.Owner==0 && post.Owner==0 && town.Income==0,"attack skipped the neutral phase");
            Hold(3);
            Place(assault,map.Yard);
            var rivals=Post(map,people,third,left);
            var raiders=Post(map,people,-third,left);
            Hold(1);
            Require(post.Contested && post.Claimant==-side && post.Receding && post.PhaseLeft==2,
                "two rivals froze an absent army's claim");
            Hold(2);
            Require(post.Claimant==0 && post.Owner==0,"a rival inherited the abandoned claim");
            Place(assault,left);
            Place(rivals,map.Yard);
            Place(raiders,map.Yard);
            Hold(Town.Seconds);
            Require(town.Owner==-side && town.Income==-side && town.Scoring==0,"attack failed to take both blocks");
            Hold(1);
            Require(town.Scoring==-side && town.SecureFor(-side),"new holder failed to score");
            Place(assault,map.Yard);
            Place(reserve,map.Yard);
            Place(guard,left);
            Place(rear,right);
            Hold(2*Town.Seconds);
            Require(town.Owner==side && town.Scoring==0 && town.Income==side,"recapture timing differed");
            Hold(1);
            Require(town.Scoring==side && town.SecureFor(side),"recaptured town failed to score");
            Place(guard,map.Yard);
            Hold(1);
            Require(town.VacantSeconds==1,"a recapture inherited the previous holder's vacancy");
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
                    guards.Add(DecisionChecks.Station(desk,game.Map,Role.Line,home.BlockCenter(b),1));
            }
            var ai=new Commander(game.Rival,game.Map.Layout.relays,Array.Empty<Structure>(),towns:towns);
            int tick=0;
            void Review(int seconds)
            {
                tick+=seconds*Production.TicksPerSecond;
                foreach (var guard in guards) DecisionChecks.ReportAt(desk,guard,guard.Position,tick);
                foreach (var g in desk.Units) g.ReportedAt=tick;
                ai.Think(desk,tick,false);
            }
            int Moves() => ai.Orders.FindAll(d=>towns[0].Contains(d.Point)).Count;
            Review(60);
            Require(Moves()==0,"left a scoring post during a short pause");
            ai.ForecastWinner=Town.Forecast(towns,game.Rules.TownTarget,0,0).winner;
            Review(150);
            Require(Moves()==0,"abandoned a scoring post while on course to win");
            ai.ForecastWinner=1;
            Review(10);
            Require(Moves()==0,"lost a scoring post to chase the lead without relief");
            DecisionChecks.Station(desk,game.Map,Role.Line,towns[1].BlockCenter(0),tick);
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
                return flag.Report(tick,previous);
            }
            Require(Sample(true,true)!=null && Sample(false,true)==null,"brief contest produced extra chatter");
            Sample(true,true);
            for (int i=1;i<Town.Seconds;++i) Require(Sample(true,true)==null,"duplicate contest call");
            Require(Sample(false,true)!=null && Sample(false,true)==null,"missing or repeated resolution");

            var force=new Force(-1,game.Rival.Yard,"Thorn",0)
                { Supplies=Skirmish.Price(Works.ForwardBase), Personnel=Skirmish.StaffCost(Works.ForwardBase) };
            var planner=new Commander(force,game.Map.Layout.relays,towns:new[]{flag});
            planner.Think(desk,tick,reviewField:false);
            Require(planner.Orders.Exists(d=>d.Kind==Directive.Line && d.Type==Works.Trench),"missing opening trench");
            planner.Placed(true);
            bool PlansBase()
            {
                planner.Think(desk,tick,reviewField:false);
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

        static void TownTrips(Skirmish game)
        {
            foreach (int moving in new[]{0,1})
            {
                var near=new Town(game.Map,3);
                var far=new Town(game.Map,2);
                var start=Vector2.MoveTowards(near.Center,far.Center,Town.SearchRadius+10);
                var desk=new CommandPost();
                for (int i=0;i<2;i++)
                {
                    var team=new Section(i,-1,Role.Line,"Town "+i,start,-1,game.Map,i*100);
                    desk.Register(team);
                    desk.Receive(new RollCall(team,1),1);
                }
                var trip=desk.Units[moving];
                // A route can end off centre and still reach the flag.
                var target=near.BlockCenter(0)+Vector2.right*2;
                trip.ApplyOrder(new OrderDetails { Kind=Intent.Move },target);
                trip.EnRoute=true;
                var ai=new Commander(game.Rival,game.Map.Layout.relays,Array.Empty<Structure>(),towns:new[]{near,far});
                ai.Think(desk,1,false);
                Require(!ai.Orders.Exists(d=>d.Group==moving) &&
                    ai.Orders.Exists(d=>d.Group!=moving && near.Contains(d.Point) && near.BlockAt(d.Point)!=near.BlockAt(target)),
                    "report order displaced the inbound group or duplicated its block");

                var partner=DecisionChecks.Station(desk,game.Map,Role.Line,near.BlockCenter(1),201);
                foreach (var g in desk.Units) g.ReportedAt=251;
                ai.Think(desk,251,false);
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
                DecisionChecks.Station(desk,game.Map,Role.Line,near.BlockCenter(0),arrival);
                DecisionChecks.ReportAt(desk,partner,near.BlockCenter(1),arrival);
                foreach (var g in desk.Units) g.ReportedAt=arrival;
                ai.Think(desk,trip.ReportedAt,false);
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

        static void GuardStaffing()
        {
            var layout=Vale.Load();
            // Keep both test bunkers and their approaches independent of the street layout.
            layout.roads=null;
            layout.props=Array.Empty<Vale.Prop>();
            Array.Clear(layout.levels,0,layout.levels.Length);
            Check(BattleMode.TownControl);
            Check(BattleMode.TownControl,local:true);
            Check(BattleMode.Conquest);

            void Check(BattleMode mode,bool local=false)
            {
                var game=new Skirmish(layout,new MatchRules(mode,versus:true));
                var desk=game.ResidentDesk;
                var town=game.Rules.Towns ? game.Towns[2] : new Town(game.Map,2);
                if (!game.Rules.Towns) game.StageEncounter(0);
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
                int sent=game.Ticks, expires=sent+60*Production.TicksPerSecond;
                while (game.Ticks<expires-Production.TicksPerSecond && game.Winner==0) game.Tick();
                Require(guard.OrderedAt==sent && guard.Issued==1 && !guard.ActiveOrder && guard.AllowsDispatch &&
                    !guard.Posted && town.Contains(guard.Position) && (!game.Rules.Towns || town.SecureFor(-1)),
                    $"{mode} guard never settled at the flag, order {guard.Issued} at {guard.OrderedAt}, {guard.Activity}");

                // Keep crew reviews and radio traffic running between field decisions.
                if (game.Rules.Towns) game.StageEncounter(0);
                Structure Raise(bool another=false)
                {
                    // Keep the next building clear of the first crew's approach.
                    var offset=local ? Vector2.down*9 : another ? new Vector2(-8,24) : new Vector2(7,21);
                    var at=game.FindSite(game.Rival,Works.Bunker,post+offset,0,1);
                    Require(at.HasValue,"no space for crew assignment");
                    game.Complete(new Assignment { Side=-1,Type=Works.Bunker,Start=at.Value,End=at.Value });
                    var b=game.Map.Structures[^1];
                    Require(town.Contains(b.Door)==local,$"unexpected crew destination {b.Door-town.Center}, local {local}");
                    return b;
                }
                void Review()
                {
                    for (int i=0;i<game.Map.Structures.Count;i++) game.Tick();
                }
                void AwaitReply()
                {
                    for (int i=0;guard.Pending && i<CommandPost.Expiry;i++) game.Tick();
                    Require(!guard.Pending,"no reply to the guard order");
                    Review();
                }
                var first=Raise();
                while (game.Ticks<expires-1 && game.Winner==0) game.Tick();
                Require(guard.Issued==1 && game.NeedsCrew(first),"automatic staffing ignored the recent move");
                Review();
                if (local || !game.Rules.Towns)
                {
                    Require(guard.Target==first.Id && guard.OrderedAt>=expires,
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
                Require(game.Man(second,-1)==null && other.Target==second.Id,"explicit crew order blocked");
            }
        }

        static void Handover(Skirmish game)
        {
            var near=new Town(game.Map,4);
            var far=new Town(game.Map,0);
            for (int i=0;i<=Town.Seconds;i++) near.Advance(false,true);
            var desk=new CommandPost();
            var ai=new Commander(game.Rival,game.Map.Layout.relays,towns:new[]{near,far});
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
                    desk.Receive(new RollCall(s,tick),tick);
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
            Review(601);
            Require(ai.Orders.Exists(d=>d.Group==team.Id && near.BlockAt(d.Point)==0),
                "uncollected losses kept survivors at the yard");
            Place(team,post);
            Review(901);
            Require(ai.Orders.Exists(d=>d.Group==relief.Id && far.Contains(d.Point)) &&
                !ai.Orders.Exists(d=>d.Group==team.Id),"rested survivors failed to release the fresh section");
        }

        static void Relief(Skirmish game)
        {
            var near=game.Towns[4];
            var desk=new CommandPost();
            for (int i=0;i<2;i++)
            {
                var s=new Section(i,-1,Role.Line,"Town "+i,i==0?near.BlockCenter(0):game.Map.Opposite,-1,game.Map,i*100);
                desk.Register(s);
                desk.Receive(new RollCall(s,1),1);
            }
            var ai=new Commander(game.Rival,game.Map.Layout.relays,towns:game.Towns);
            var house=game.Map.Structures.Find(b=>near.Contains(b.Center));
            Require(house!=null,"missing building for the town guard");
            var guard=desk.Units[0];
            guard.Position=house.Center;
            guard.Garrison=house.Id;
            for (int i=0;i<Town.Seconds;i++) near.Advance(false,true);
            near.Advance(true,true);
            ai.Think(desk,1,false);
            Require(!ai.Orders.Exists(d=>d.Group==guard.Id),"contest pulled the guard out of its building");
            Require(ai.Orders.Exists(d=>d.Group==1 && near.Contains(d.Point) && d.Reason=="Reinforce town"),
                "ignored contested town");
            near.Advance(true,false);
            near.Advance(true,false);
            near.Advance(false,true);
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

        static void ReportResponse(Skirmish game)
        {
            var far=game.Towns[0].Center;
            bool Redirected(Role shape)
            {
                var desk=new CommandPost();
                var team=new Section(0,-1,Role.AntiArmor,"Reserve",game.Map.Opposite,-1,game.Map,0);
                desk.Register(team);
                desk.Receive(new RollCall(team,100),100);
                desk.Receive(new Sighting(701,100,"Test",far,Vector2.left,shape),100);
                var ai=new Commander(game.Rival,game.Map.Layout.relays,towns:game.Towns);
                ai.Think(desk,100,false);
                return ai.Orders.Exists(d=>d.Group==0 && game.Towns[0].Contains(d.Point));
            }
            Require(!Redirected(Role.Line) && Redirected(Role.IFV),"town response ignored reported mix");

            var town=new Town(game.Map,2);
            var house=new Structure(0,"Farm","North",town.Center+new Vector2(12,16),0,3.7f,new Routes(),town.Center);
            void WindowCover(Role role,float offset,bool covered)
            {
                var desk=new CommandPost();
                var at=house.Window(0)+house.Facing(0)*offset;
                var support=DecisionChecks.Station(desk,game.Map,role,at,100);
                // A vehicle can cover the entry but cannot hold a block. Keep its guard behind the house.
                if (role==Role.IFV) DecisionChecks.Station(desk,game.Map,Role.Line,town.Center+new Vector2(-15,24),100);
                var entry=DecisionChecks.Station(desk,game.Map,Role.Line,house.Center+Vector2.up*8,100);
                desk.Receive(new Sighting(701,100,"Window",house.Post(0),house.Facing(0),Role.Line),100);
                var ai=new Commander(new Force(-1,game.Map.Opposite,"Test",0),game.Map.Layout.relays,new[]{house},towns:new[]{town});
                ai.Think(desk,100,false);
                bool sent=ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==house.Id);
                bool moved=ai.Orders.Exists(d=>d.Group==support.Id && d.Kind==Directive.Move);
                Require(sent==covered && moved!=covered,$"{role} at {at} covering window: entry {sent}, moved support {moved}");
            }
            WindowCover(Role.Line,60,true);
            WindowCover(Role.IFV,VehicleLibrary.AutocannonRange-1,true);
            WindowCover(Role.IFV,VehicleLibrary.AutocannonRange+1,false);
            WindowCover(Role.IFV,-60,false); // In range on the blind side of the house.
        }

        static Skirmish LoneCarrier(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),17);
            // Both sides order their reinforcements through the starting FOB.
            int third=DeliverySchedule.First+2*DeliverySchedule.Period;
            while (game.Ticks<third*Production.TicksPerSecond) game.Tick();
            Require(game.Enqueue(Role.IFV)==null,"player IFV purchase");
            var flag=game.Towns[4];
            Require(game.Map.Routes.NearestReachable(game.Map.Yard,flag.Center,Travel.Wheel,out var road,12),
                "no vehicle route to "+flag.Name);
            bool sent=false, arrived=false, reported=false, response=false, held=false;
            float closest=float.MaxValue;
            string responseLog="";
            // Vehicles cannot set Contested. Require a sighting, field response
            // and actual infantry presence on the scoring flag, not ownership alone.
            while (game.Winner==0 && game.Ticks<20*720)
            {
                game.Tick();
                if (game.Ticks%20!=0) continue;
                foreach (var g in game.Groups)
                {
                    if (g.Role!=Role.IFV || !g.Ready) continue;
                    if (!sent) sent=game.Move(g,road);
                    arrived|=Vector2.Distance(g.Position,flag.Center)<55;
                }
                foreach (var c in game.ResidentDesk.Contacts.Values)
                    reported|=c.Shape==Role.IFV && Vector2.Distance(c.Position,flag.Center)<70;
                if (!reported || !arrived) continue;
                if (game.Ticks%1200==0)
                {
                    responseLog+=$" [{game.Ticks/20}s";
                    foreach (var g in game.ResidentDesk.Units)
                        if (g.Ready && (g.Role==Role.AntiArmor || Profile.Armored(g.Role)))
                            responseLog+=$" {g.Id} {g.Role} {Vector2.Distance(g.Position,flag.Center):F0}m {g.Activity} "+
                                $"to {g.Destination-flag.Center} from flag, {g.Present} fit, weapon {g.ReportedAmmo.stock}, {g.Reply}";
                    responseLog+="]";
                }
                foreach (var s in game.Sections(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    float distance=Vector2.Distance(s.Position,flag.Center);
                    if (s.Role==Role.AntiArmor || Profile.Armored(s.Role))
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
            Require(sent && arrived && reported && response && held,
                $"lone IFV: sent={sent}, arrived={arrived}, reported={reported}, response={response}, held={held}, closest {closest:F1} m{responseLog}");
            return game;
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
            var bus=game.StageCheck(1,model,town.Center+Vector2.right*5);
            var truck=game.Groups[bus.Id];
            Require(game.AvailableTruck(truck) && game.AvailableTruck(truck,true),"empty bus unavailable for freight");
            Require(game.AssignSupply(truck,f.Sites[0],target:game.Groups[0])==null &&
                !game.MobileRelay(bus),"bus on a supply route kept its mast up");
            game.CancelSupply(truck);
            Require(game.MobileRelay(bus),"parked command bus offline");
            var occupants=new List<Person>{bus.Leader};
            for (int i=0;i<=Town.Seconds;i++) town.Sample(occupants);
            Require(town.Owner==0 && town.Claim==0,"a vehicle captured an empty flag");
            occupants.AddRange(game.StageCheck(1,Role.Line,town.BlockCenter(0)).People);
            occupants.AddRange(game.StageCheck(1,Role.Line,town.BlockCenter(1)).People);
            for (int i=0;i<=Town.Seconds;i++) town.Sample(occupants);
            bus.Leader.Duty=Duty.Moving;
            bus.Leader.Position=town.Center+Vector2.right*(Town.SearchRadius+1);
            town.Sample(occupants);
            Require(!game.MobileRelay(bus) && town.Owner==1 && town.Scoring==1 &&
                f.NextRecruits==DeliverySchedule.Recruits,"moving the bus changed town income or personnel");
        }

        static void FreeTowns(Vale vale,Skirmish alder)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.FreeTowns),17);
            var f=game.Company;
            Require(game.Rules.FreeTowns && f.FreeTowns && game.Rival.Faction==Faction.Union &&
                !game.Rival.FreeTowns,"Free Towns roster crossed to Thorn");
            Require(game.OpeningCount==alder.OpeningCount && game.Rival.Count==alder.Rival.Count &&
                f.Serials[(int)Role.Line]==2 && f.Serials[(int)Role.Warden]==0,"Free Towns opening");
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
            for (int i=0;i<DeliverySchedule.First*Production.TicksPerSecond;i++) game.Tick();
            Require(f.Inbound.Deliveries==1 && f.Personnel==DeliverySchedule.FirstRecruits &&
                f.Supplies==initial+DeliverySchedule.Stores && f.NextRecruits==DeliverySchedule.Recruits,
                "Free Towns did not receive the standard opening load");
            for (int i=0;i<DeliverySchedule.Period*Production.TicksPerSecond;i++) game.Tick();
            Require(f.Inbound.Deliveries==2 && f.Personnel==DeliverySchedule.FirstRecruits+DeliverySchedule.Recruits &&
                f.Supplies==initial+2*DeliverySchedule.Stores,"Free Towns follow-up delivery");
            int price=f.UnitCost(Role.Tank);
            f.Supplies=price-1;
            Require(game.Enqueue(Role.Tank)!=null && f.Queue.Count==0 && f.Supplies==price-1 &&
                game.RecruitError(Role.AntiArmor)==null,"unfunded armour was charged or its cheaper counter unavailable");
            for (int i=0;i<DeliverySchedule.Period*Production.TicksPerSecond;i++) game.Tick();
            Require(game.Enqueue(Role.Tank)==null && f.Supplies==DeliverySchedule.Stores-1,
                "armour purchase after resupply did not match its quote");
            game.CancelProduction(0);
            Require(game.Enqueue(Role.AntiArmor)==null,"could not order district AT team after refund");
            for (int i=0;i<120*Production.TicksPerSecond && f.Queue.Count>0;i++) game.Tick();
            Require(f.Serials[(int)Role.AntiArmor]==1 && game.Sections(1)[^1].People[0].Launcher,
                "district AT team arrived without a launcher");
            CommandBus(game,alder);
        }

        internal static string Run(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl);
            Require(rules.TownTarget==Town.Standard,"default points");
            foreach (int target in new[]{Town.Short,Town.Medium,Town.Standard,Town.Long})
            {
                var match=new MatchRules(BattleMode.TownControl,townTarget:target);
                int Result(int a,int b) => Town.Winner(stackalloc int[]{a,b},match.TownTarget,out _);
                Require(Result(target-1,0)==0 && Result(target,target)==0 &&
                    Result(target,0)==1 && Result(0,target)==-1,"point goal "+target);
            }
            var game=new Skirmish(vale,rules,17);
            FreeTowns(vale,game);
            var replay=new Skirmish(vale,rules,17);
            // RedSalt checks all opening routes. This case follows the fight.
            string summary=vale.Name;
            Require(game.Towns.Count==5 && game.Rules.Deadline==0,"setup");
            SettledTowns(game);
            TownTrips(game);
            GuardStaffing();
            Handover(game);
            while (game.Seconds<DeliverySchedule.First+DeliverySchedule.Period) { game.Tick(); replay.Tick(); }
            Require(game.Rival.Count>game.OpeningCount,"first truck failed to bring reinforcements");
            while (game.Seconds<150 && game.RivalScore==0) { game.Tick(); replay.Tick(); }
            Require(game.StateHash()==replay.StateHash() && game.RivalScore>0,"opening stalled or diverged");
            ReportResponse(replay);
            Territory();
            FriendlyTown(vale);
            Flags(replay);
            SupportPosts(replay.Map);
            Forecast(game.Map);
            var loss=new Skirmish(vale,rules,17);
            var held=loss.Towns[0];
            for (int t=0;t<Town.Seconds;t++) held.Advance(true,false);
            Require(held.Owner==1,"Alder failed to secure the flag");
            loss.StageCheck(-1,Role.Line,held.BlockCenter(0));
            for (int t=0;t<60;t++) loss.Tick();
            var alerts=loss.Headquarters.Log.FindAll(d=>d.Urgent && d.Position==held.Center);
            Require(held.Owner==1 && held.Claim==-3 && held.Income==0 && alerts.Count==1 && alerts[0].At==20,
                "unopposed flag loss must alert its owner once on the first missed point");
            Relief(replay);
            FourForces(replay.Map);
            for (int i=0;i<4;i++) Counterattack(replay.Map,i);
            StreetFight(replay.Map);
            var challenge=LoneCarrier(vale);
            Require(challenge.StateHash()==LoneCarrier(vale).StateHash(),"lone IFV replay diverged");
            summary+=$"; lone IFV arrived and reported, {challenge.Towns[4].Name} defended and scoring at "+
                $"{challenge.Seconds:F1}s (company {challenge.CompanyScore}, rival {challenge.RivalScore}, replay {challenge.StateHash():X})";
            bool defended=false;
            var deployed=new HashSet<Role>();
            int peakLines=0,earlyPosts=0,dugIn=-1;
            string atDeadline=null;
            string arrivals="";
            int checkedUnits=0;
            while (game.Winner==0 && game.Ticks<20*(Town.Standard+120))
            {
                game.Tick();
                if (game.Ticks%100!=0) continue;
                int staffed=0;
                while (checkedUnits<game.ResidentDesk.Units.Count && game.Seconds<=900)
                {
                    var added=game.ResidentDesk.Units[checkedUnits++];
                    arrivals+=$" {added.Id}:{added.Role} at {game.Seconds:F0}s {added.Position}";
                }
                int lines=0,posts=0;
                foreach (var s in game.Sections(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    if (s.Role==Role.Line) ++lines;
                    if (s.Role is Role.Line or Role.Guard or Role.AntiArmor or Role.Sniper) ++posts;
                    foreach (var town in game.Towns)
                        if (s.Stats.Human ? town.Contains(s.Position) : Vector2.Distance(s.Position,town.Center)<40)
                            deployed.Add(s.Role);
                }
                peakLines=Mathf.Max(peakLines,lines);
                if (game.Seconds<=600) earlyPosts=Mathf.Max(earlyPosts,posts);
                foreach (var town in game.Towns)
                    if (town.Owner<0 && town.VacantSeconds==0)
                        foreach (var g in game.ResidentDesk.Units)
                            if (g.Ready && g.Stats.Human && !g.EnRoute && town.Contains(g.Position))
                            { ++staffed; break; }
                defended|=staffed==game.Towns.Count && game.Seconds<=900;
                if (!defended && game.Ticks==900*Production.TicksPerSecond)
                {
                    atDeadline=$"at 900 s, {posts} squads, {game.Rival.Count}/{game.Rival.Slots} units, "+
                        $"{game.Rival.Personnel} people, {game.Rival.Supplies} stores, pit {dugIn}";
                    foreach (var site in game.Rival.Sites) atDeadline+=$"; {site.Type} {site.Position}";
                    foreach (var town in game.Towns) atDeadline+=$"; {town.Name} {town.Held(-1)}";
                    foreach (var g in game.ResidentDesk.Units)
                        if (g.Ready && g.Stats.Human) atDeadline+=$" [{g.Id} {g.Role} {g.Position} to {g.Destination} {g.Activity}]";
                }
                // The rival digs a gun pit at a flag it holds and its guard mans it.
                if (dugIn<0)
                    foreach (var s in game.Sections(-1))
                        if (s.Garrison is Structure pit && pit.BuiltBy<0 && pit.Model=="MGNest" &&
                            Array.Exists(s.People,p=>p.Mobile && p.Building==pit && p.OnGun))
                            foreach (var town in game.Towns)
                                if (town.Owner<0 && town.Contains(pit.Door) && town.Contains(pit.Post(0)) &&
                                    pit.Faces(0,game.Company.Yard)) dugIn=(int)game.Seconds;
                Require(game.Resident.Attacks==0 && !game.Company.Sites[0].Lost,"scripted base attack");
            }
            Require(defended && game.Result==Ending.TownsLost && game.RivalScore>=Town.Standard,
                $"passive battle: defended={defended}, score {game.RivalScore} at {game.Seconds}s, {atDeadline}, deployments{arrivals}");
            Require(game.Seconds>=Town.Standard/5+Town.Seconds,"faster than a five-town sweep");
            if (dugIn<0)
            {
                string detail=$"score {game.RivalScore} at {game.Seconds:F0}s";
                foreach (var pit in game.Structures)
                    if (pit.BuiltBy<0 && pit.Model=="MGNest")
                        detail+=$"; pit {pit.Id} at {pit.Center}, door {pit.Door}, gun {pit.Post(0)}, faces {pit.Faces(0,game.Company.Yard)}, occupied {pit.Inside}";
                foreach (var g in game.ResidentDesk.Units)
                    if (g.Stats.Human || g.Role==Role.Mole)
                        detail+=$"; {g.Role} {g.Id} {g.Position} to {g.Destination} {g.Activity} in {g.Garrison}";
                Require(false,"no manned gun pit at a town the rival holds: "+detail);
            }
            Require(earlyPosts>=game.Towns.Count && peakLines<=game.Towns.Count,
                $"staffing five flags: {earlyPosts} sections by minute ten, peak rifles={peakLines}");
            Require(deployed.Contains(Role.AntiArmor) && deployed.Contains(Role.Guard) &&
                deployed.Contains(Role.AFV) && (deployed.Contains(Role.IFV) || deployed.Contains(Role.Tank)),
                $"town deployments: {string.Join(", ",deployed)}, peak rifles={peakLines}, {game.Seconds:F0}s, {game.Rival.Count}/{game.Rival.Slots} units, "+
                $"{game.Rival.Personnel} people, {game.Rival.Supplies} stores");
            int end=game.Ticks;
            game.Tick();
            Require(game.Ticks==end,"continued after victory");

            // Same sim path as -check-towns, with no camera or input devices.
            // The player scenario selects the short goal; the passive battle above uses the default.
            var player=new Skirmish(vale,new MatchRules(BattleMode.TownControl,townTarget:Town.Short));
            var first=player.Towns[0];
            Require(player.CompanyScore==0 && player.RivalScore==0 && first.Owner==0,"fresh match");
            var infantry=player.Groups[0];
            int left=first.Approach(infantry,0,false);
            int right=first.Approach(player.Groups[1],1<<left,false);
            Require(player.Groups.Count==4 && player.Groups[3].Role==Role.Mole && player.Groups[2].Role==Role.Hauler &&
                infantry.Role==Role.Line && left!=right && player.Move(infantry,first.BlockCenter(left)) &&
                player.Move(player.Groups[1],first.BlockCenter(right)),"opening orders");
            while (player.CompanyScore==0 && player.Ticks<150*Production.TicksPerSecond) player.Tick();
            int score=player.CompanyScore;
            Require(score>0 && first.Owner==1,"company never reached first town");
            var disputed=player.StageTownContest();
            Require(first.Contested && player.CompanyScore==score,
                $"contest at {disputed}, blocks {left}/{right}, {first.Held(1)} paying, score {score} to {player.CompanyScore}, contested {first.Contested}");
            player.FinishTownCheck();
            Require(player.Result==Ending.TownsWon,$"company score {player.CompanyScore} vs {player.RivalScore}");
            return summary+$"; deployed {string.Join(", ",deployed)}, peak rifles={peakLines}"+
                $"; resident staffed every flag, manned a gun pit at a held town at {dugIn}s and won at {game.Seconds:F0}s; company won at {player.Seconds:F0}s";
        }
    }
}
