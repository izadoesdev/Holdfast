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
            if (layout.Id==Siltline.District.RedSalt)
            {
                var map=game.Map;
                Require(map.Width==1280 && map.Height==1024 && !layout.HasRiver && !layout.Winter &&
                    !game.Company.OpenCountry && !game.Rival.OpenCountry,"wrong desert survey or opening services");
                foreach (var side in new[]{game.Company,game.Rival})
                {
                    Require(map.Routes.Nearest(side.Yard,Travel.Wheel,out var gate),"no road out of camp");
                    foreach (var town in game.Towns)
                        Require(map.Routes.Reachable(gate,town.Center,Travel.Wheel),"no vehicle route to "+town.Name);
                }
            }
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

        internal static string OpenDistrict(Siltline.District id,bool winter)
        {
            var layout=Vale.Load(id);
            Require(layout.Id==id && layout.OpenCountry && layout.Winter==winter && !layout.HasRiver,
                id+" loaded the wrong survey");
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl),17);
            var map=game.Map;
            Require(map.Structures.Count<=6,id+" too many buildings: "+map.Structures.Count);
            // Same two 120 m views on both surveys. The saddle interrupts the
            // first in Dry Hollow, the basin rim interrupts the second in snow.
            Require(map.ClearView(new Vector2(260,250),1.5f,new Vector2(380,250),1.5f)==winter &&
                map.ClearView(new Vector2(430,150),1.5f,new Vector2(550,150),1.5f)!=winter,
                id+" lost the open view or the intervening ridge");
            string routes=Routes(game);
            foreach (var side in new[]{ game.Company,game.Rival })
            {
                Require(side.Sites.Count==1 && side.OpenCountry && side.Slots==10 && side.Personnel==0 &&
                    side.Offers(Role.Guard),id+" opening on side "+side.Side);
                Require(map.Routes.Nearest(side.Yard,Travel.Wheel,out var gate),id+" motor exit");
                foreach (var town in game.Towns)
                    Require(map.Routes.Reachable(gate,town.Center,Travel.Wheel),"no vehicle access to "+town.Name);
            }
            int ours=game.Sections(1).Count, theirs=game.Sections(-1).Count;
            for (int i=1;i<=(DeliverySchedule.First+DeliverySchedule.Period)*Production.TicksPerSecond;++i)
            {
                int blue=game.Sections(1).Count, red=game.Sections(-1).Count;
                game.Tick();
                if (i==DeliverySchedule.First*Production.TicksPerSecond)
                {
                    float stores=game.Company.Supplies;
                    Require(game.Enqueue(Role.Guard)==null && game.Company.Supplies==stores-game.Company.UnitCost(Role.Guard),
                        id+" first delivery could not fund gunners");
                    game.CancelProduction(0);
                    Require(game.Enqueue(Role.Line)==null && game.Personnel==0 &&
                        game.Company.Supplies==stores-game.Company.UnitCost(Role.Line),id+" first squad staffing or refund");
                }
                if (game.Sections(1).Count>blue) CheckEntry(game.Company,blue);
                if (game.Sections(-1).Count>red) CheckEntry(game.Rival,red);
            }
            void CheckEntry(Force side,int index)
            {
                var unit=game.Sections(side.Side)[index].Leader;
                bool south=side.Yard.y<map.Size.Height/2;
                Require((south ? unit.Position.y<8 : unit.Position.y>map.Size.Height-8) &&
                    !side.Inbound.Reserved(unit.Position,1) && unit.Walking &&
                    (south ? unit.Goal.y>unit.Position.y : unit.Goal.y<unit.Position.y),
                    $"{id} wrong reinforcement lane at {unit.Position} on side {side.Side}");
            }
            Require(game.Sections(1).Count>ours && game.Sections(-1).Count>theirs,
                id+" reinforcements never reached the map");
            Require(game.Personnel==DeliverySchedule.Recruits,id+" unexpected recruits after the second delivery");

            // Let the rival play without player intervention. It should be
            // able to occupy flags and advance in Conquest on the initial FOB.
            while (game.Seconds<240 && game.Winner==0 && game.RivalScore==0) game.Tick();
            Require(game.RivalScore>0 && game.Rival.Bases==1,id+" rival waited for a forward base to score");
            var advance=new Skirmish(layout);
            while (advance.Seconds<360 && advance.Winner==0 && advance.Resident.Attacks==0) advance.Tick();
            Require(advance.Resident.Attacks>0 && advance.Rival.Bases==1,
                $"{id} construction stalled advance after {advance.Resident.Secured} stops");

            // Town Control protects both yards. In Conquest a second FOB keeps
            // the match running while the main yard is lost.
            var conquest=new Skirmish(layout);
            var company=conquest.Company;
            Require(conquest.Prebuild(Works.ForwardBase)!=null,id+" backup FOB");
            conquest.Tick();
            int slots=company.Slots;
            company.Sites[0].Lost=true;
            conquest.Tick();
            Require(company.Slots==slots-company.Sites[0].Plan.Slots-Blueprint.Of(Works.Bunkhouse).Slots,
                id+" main FOB capacity survived capture");
            company.Sites[0].Lost=false;
            conquest.Tick();
            Require(company.Slots==slots,id+" retaking the main FOB did not restore capacity");
            return routes+$" {map.Structures.Count} buildings, rival scored at {game.Seconds:F0}s and advanced at {advance.Seconds:F0}s";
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
            float Distance(Vector2 at,Town town)
            {
                Require(map.Routes.Plan(at,town.Center,Travel.Foot,path),"unreachable "+town.Name);
                float length=0;
                foreach (var p in path) { length+=Vector2.Distance(at,p); at=p; }
                return length;
            }
            string summary="";
            float west=0,east=0;
            var fromWest=new List<float>();
            var fromEast=new List<float>();
            foreach (var town in game.Towns)
            {
                Require(map.Routes.Free(town.Center,Travel.Foot),"blocked "+town.Name);
                int buildings=map.Structures.FindAll(b=>Vector2.Distance(b.Center,town.Center)<=Town.Radius).Count;
                Require(map.Layout.OpenCountry ? buildings==0 : buildings>=2,
                    $"{town.Name} has {buildings} buildings inside the flag");
                foreach (var other in game.Towns)
                    Require(other==town || other.Name!=town.Name && Vector2.Distance(other.Center,town.Center)>80,
                        "duplicate or crowded: "+town.Name);
                float a=Distance(map.Yard,town),b=Distance(map.Opposite,town);
                west+=a; east+=b;
                fromWest.Add(a);
                fromEast.Add(b);
                summary+=$" {town.Name} {a:F0}/{b:F0}m";
            }
            Require(Mathf.Abs(fromWest[0]-fromEast[4])<=8 && Mathf.Abs(fromWest[1]-fromEast[3])<=5 &&
                Mathf.Abs(fromWest[2]-fromEast[2])<=4,"uneven opening routes:"+summary);
            Require(Mathf.Abs(fromWest[3]-fromEast[1])<=10 && Mathf.Abs(fromWest[4]-fromEast[0])<=25 &&
                Mathf.Abs(west-east)<=.03f*Mathf.Min(west,east),"uneven cross-map routes:"+summary);
            return map.Layout.Name+":"+summary+Yards(game);
        }

        static void Territory()
        {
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
            (byte own,byte foe) Survey(byte own,byte foe) => FieldHud.HoldGround(ref claim,own,foe);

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
            var history=new FieldHud.ControlHistory(width,height);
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
                "a new district inherited control or spread it over water");
            var fronts=new Color32[cost.Length];
            history.Apply(fronts);
            reports.Clear();
            reports.Add((end,-180));
            Require(!history.Survey(cost,ref reports),"unchanged reports restarted the frontier fade");
            reports.Add((0,160));
            history.Survey(cost,ref reports);
            history.Apply(fronts,.5f);
            Require(fronts[end].g==180 && fronts[end].a==90 && fronts[0].r==160 && fronts[0].b==0,
                "a report beyond the river interrupted a fading frontier");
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

            var local=new FieldHud.ControlHistory(width,height,history);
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

            // The first row must keep fading when the only new report is across a horizontal river.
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

        static void Flags(Skirmish game)
        {
            var flag=new Town(game.Map,0);
            var p=game.Sections(1)[0].Leader;
            var vehicle=game.Sections(-1)[1].Leader;
            p.Position=vehicle.Position=flag.Center;
            var sample=new List<Person>{p,vehicle};
            p.Health=Condition.Unable;
            flag.Sample(sample);
            p.Health=Condition.Fit;
            p.Duty=Duty.Evacuated;
            flag.Sample(sample);
            p.Duty=Duty.Waiting;
            p.Team.Isolated=true;
            flag.Sample(sample);
            Require(flag.Claim==0 && !flag.Contested,"incapacitated, evacuated, absent or vehicle captured");
            p.Team.Isolated=false;
            p.Position=flag.Center+Vector2.right*(Town.Radius+1);
            flag.Sample(sample);
            Require(flag.Claim==0,"claimed from outside the circle");
            var member=p.Team.People[1];
            member.Position=flag.Center+Vector2.right*Town.Radius;
            sample.Add(member);
            flag.Sample(sample);
            Require(flag.Claim==1 && !flag.Contested,"member on the boundary did not count with the leader outside");
            flag.Advance(true,false);
            Require(!flag.Receding && flag.PhaseLeft==Town.Seconds-2,"capture countdown");
            flag.Advance(false,false);
            Require(flag.Receding && flag.PhaseLeft==1 && flag.Income==0,"abandoned claim still advancing");
            flag.Advance(false,false);
            Require(flag.Claim==0,"abandoned claim");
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
                for (int i=0;i<=Town.Grace;i++) flag.Advance(false,false);
                Require(flag.Owner==0 && flag.Scoring==0 && flag.Abandoned,"unguarded town kept scoring");
                flag.Advance(false,false);
                Require(!flag.Abandoned,"empty town reported a second departure");
            }
            game.Company.Sites[0].Lost=game.Rival.Sites[0].Lost=true;
            Ending Result(int a,int b) => game.Rules.Resolve(100000,game.Company,game.Rival,a,b);
            Require(Result(0,0)==Ending.None && Result(Town.Standard,Town.Standard)==Ending.None &&
                Result(Town.Standard+1,Town.Standard)==Ending.TownsWon && Result(Town.Standard,Town.Standard+1)==Ending.TownsLost,
                "HQ shortcut or side-biased tiebreak");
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
                    var outcome=rules.Resolve(t*20,null,null,blue,red);
                    if (outcome==Ending.None) continue;
                    Require(pace.seconds==t && pace.winner==(outcome==Ending.TownsWon ? 1 : -1),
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
            for (int i=0;i<flags.Length;i++)
            {
                var flag=flags[i]=new Town(map,i);
                int side=MatchRules.SideAt(Math.Min(i,3));
                guards.Add(new Section(i,side,Profile.Roster[(int)Role.Line],flag.Name,flag.Center,-1,map,
                    i*100,faction:Faction.FreeTowns).Leader);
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
            Require(birch.CanRingFor(2) && !birch.CanRingFor(1),"shared bell between rival Free Towns");
            guards[0].Position=birch.Center;
            birch.Sample(guards);
            Require(birch.Contested && birch.Scoring==0,"Alder and Birch shared a flag");
            guards[2].Position=flags[0].Center;
            birch.Sample(guards);
            Require(birch.Claimant==1 && birch.Claim==1,"wrong attacker at Birch");
            guards[0].Position=flags[0].Center;
            guards[3].Position=birch.Center;
            birch.Sample(guards);
            Require(birch.Claim==0 && birch.Income==0 && !birch.CanRingFor(2),
                "changing attackers transferred progress or reopened the bell");
            for (int i=0;i<Town.Seconds;i++) birch.Sample(guards);
            Require(birch.Owner==0 && birch.Scoring==0,"Flint skipped neutralization");
        }

        static void SettledTowns(Skirmish game)
        {
            var towns=new[]{new Town(game.Map,2),new Town(game.Map,3),new Town(game.Map,4)};
            var desk=new CommandPost();
            for (int i=0;i<2;i++)
            {
                var home=towns[i+1];
                for (int j=0;j<=Town.Seconds;j++) home.Advance(false,true);
                var team=new Section(i,-1,Role.Line,"Town "+i,home.Center,-1,game.Map,i*100);
                desk.Register(team);
                desk.Receive(new RollCall(team,1),1);
            }
            var ai=new Commander(game.Rival,game.Map.Layout.relays,Array.Empty<Structure>(),towns:towns);
            int tick=0;
            void Review(int seconds)
            {
                tick+=seconds*Production.TicksPerSecond;
                foreach (var g in desk.Units) g.ReportedAt=tick;
                ai.Think(desk,tick,false);
            }
            int Moves() => ai.Orders.FindAll(d=>d.Point==towns[0].Center).Count;
            Review(60);
            Require(Moves()==0,"left a scoring post during a short pause");
            ai.ForecastWinner=Town.Forecast(towns,game.Rules.TownTarget,0,0).winner;
            Review(150);
            Require(Moves()==0,"abandoned a scoring post while on course to win");
            ai.ForecastWinner=1;
            Review(10);
            Require(Moves()==0,"lost a scoring post to chase the lead without relief");
            var spare=new Section(2,-1,Role.Line,"Relief",towns[1].Center,-1,game.Map,200);
            desk.Register(spare);
            desk.Receive(new RollCall(spare,tick),tick);
            Review(10);
            Require(Moves()==1,"failed to send the spare to the open flag");
            var moving=desk.Units[ai.Orders.Find(d=>d.Point==towns[0].Center).Group];
            moving.EnRoute=true;
            moving.ApplyOrder(new OrderDetails { Kind=Intent.Move },towns[0].Center);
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
                var start=Vector2.MoveTowards(near.Center,far.Center,Town.Radius+10);
                var desk=new CommandPost();
                for (int i=0;i<2;i++)
                {
                    var team=new Section(i,-1,Role.Line,"Town "+i,start,-1,game.Map,i*100);
                    desk.Register(team);
                    desk.Receive(new RollCall(team,1),1);
                }
                var trip=desk.Units[moving];
                // A route can end off centre and still reach the flag.
                trip.ApplyOrder(new OrderDetails { Kind=Intent.Move },near.Center+Vector2.right*12);
                trip.EnRoute=true;
                var ai=new Commander(game.Rival,game.Map.Layout.relays,Array.Empty<Structure>(),towns:new[]{near,far});
                ai.Think(desk,1,false);
                Require(!ai.Orders.Exists(d=>d.Group==moving) &&
                    ai.Orders.Exists(d=>d.Group!=moving && d.Point==far.Center),
                    "report order displaced a group already headed to an open town");

                desk.Units[1-moving].Position=near.Center;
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
                foreach (var g in desk.Units) g.ReportedAt=vacant+Production.TicksPerSecond;
                ai.Think(desk,trip.ReportedAt,false);
                Require(ai.Orders.Exists(d=>d.Group==moving && d.Point==far.Center),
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
            var layout=Vale.Load(Siltline.District.DryHollow);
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
                var team=game.StageCheck(-1,Role.Line,town.Center+Vector2.left*8);
                team.NextReport=game.Ticks+1;
                var guard=desk.Units[team.Id];
                Require(game.Move(guard,town.Center),"guard could not take the post");
                game.Handover(-1);
                int sent=game.Ticks, expires=sent+60*Production.TicksPerSecond;
                while (game.Ticks<expires-Production.TicksPerSecond && game.Winner==0) game.Tick();
                Require(guard.OrderedAt==sent && guard.Issued==1 && !guard.ActiveOrder && guard.AllowsDispatch &&
                    !guard.Posted && town.Contains(guard.Position) && (!game.Rules.Towns || town.SecureFor(-1)),
                    $"{mode} guard never settled at the flag, order {guard.Issued} at {guard.OrderedAt}, {guard.Activity}");

                // Keep crew reviews and radio traffic running between field decisions.
                if (game.Rules.Towns) game.StageEncounter(0);
                Structure Raise()
                {
                    var at=game.FindSite(game.Rival,Works.Bunker,town.Center,0,local?10:Town.Radius+6);
                    Require(at.HasValue,"no space for crew assignment");
                    game.Complete(new Assignment { Side=-1,Type=Works.Bunker,Start=at.Value,End=at.Value });
                    var b=game.Map.Structures[^1];
                    Require(town.Contains(b.Door)==local,"unexpected crew destination");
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
                var relief=game.StageCheck(-1,Role.Line,town.Center+(town.Center-first.Door).normalized*10);
                var other=desk.Units[relief.Id];
                Review();
                Require(guard.Issued==1,"busy relief released the guard");
                desk.Receive(new RollCall(relief,game.Ticks),game.Ticks);
                Review();
                Require(guard.Target==first.Id && other.Issued==0,"reported relief did not release the nearer guard");
                var second=Raise();
                Review();
                Require(guard.Pending && other.Issued==0 && game.NeedsCrew(second),"pending transfer counted as relief");
                AwaitReply();
                Require(guard.EnRoute && town.Contains(guard.Position) && !town.Contains(guard.Destination) &&
                    other.Issued==0 && game.NeedsCrew(second),"a guard already leaving counted as relief");
                game.Stop(guard);
                AwaitReply();
                Require(guard.Holding && guard.Target<0 && other.Issued==0 && game.NeedsCrew(first),
                    "cancelling the first assignment took the last guard");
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
            var team=new Section(0,-1,Role.Line,"Guard",near.Center,-1,game.Map,0);
            var relief=new Section(1,-1,Role.Line,"Relief",game.Rival.Yard,-1,game.Map,100);
            var medic=new Section(2,-1,Role.Medic,"Care",game.Rival.Yard,-1,game.Map,200);
            var sections=new[]{team,relief,medic};
            foreach (var s in sections) desk.Register(s);
            for (int i=team.People.Length/2;i<team.People.Length;i++)
            {
                team.People[i].Health=Condition.Dead;
                team.LocalReports[i]=new PersonReport(team.People[i],1);
            }
            void Review(int tick)
            {
                foreach (var s in sections) desk.Receive(new RollCall(s,tick),tick);
                ai.Think(desk,tick,false);
            }
            Review(1);
            Require(!ai.Orders.Exists(d=>d.Group==team.Id) &&
                ai.Orders.Exists(d=>d.Group==relief.Id && d.Point==near.Center) &&
                ai.Orders.Exists(d=>d.Group==medic.Id && d.Reason=="Recover casualties"),
                "last guard left before relief or no pickup was sent");
            relief.Leader.Position=near.Center+Vector2.up*(Town.Radius+1);
            relief.People[1].Position=near.Center+Vector2.up*(Town.Radius-1);
            relief.LocalReports[1]=new PersonReport(relief.People[1],201);
            Review(201);
            Require(!ai.Orders.Exists(d=>d.Group==team.Id),"a straggler released the guard before the section reported in");
            relief.Leader.Position=near.Center+Vector2.up*Town.Radius;
            Review(301);
            Require(ai.Orders.Exists(d=>d.Group==team.Id && d.Reason=="Recover and resupply"),
                "guard stayed behind after relief arrived");
            team.Leader.Position=game.Rival.Yard;
            Review(601);
            Require(ai.Orders.Exists(d=>d.Group==team.Id && d.Point==near.Center),
                "uncollected losses kept survivors at the yard");
            team.Leader.Position=near.Center+Vector2.up*5;
            Review(901);
            Require(ai.Orders.Exists(d=>d.Group==relief.Id && d.Point==far.Center) &&
                !ai.Orders.Exists(d=>d.Group==team.Id),"rested survivors failed to release the fresh section");
        }

        static void Relief(Skirmish game)
        {
            var near=game.Towns[4];
            var desk=new CommandPost();
            for (int i=0;i<2;i++)
            {
                var s=new Section(i,-1,Role.Line,"Town "+i,i==0?near.Center:game.Map.Opposite,-1,game.Map,i*100);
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
            Require(ai.Orders.Exists(d=>d.Group==1 && d.Point==near.Center && d.Reason=="Reinforce town"),
                "ignored contested town");
            near.Advance(true,false);
            near.Advance(true,false);
            near.Advance(false,true);
            ai.Think(desk,301,false);
            Require(near.Receding && near.Scoring==-1 && !ai.Orders.Exists(d=>d.Group==guard.Id) &&
                ai.Orders.Exists(d=>d.Group==1 && d.Point==near.Center),"abandoned the post during recovery");
            for (int i=0;i<2*Town.Seconds;i++) near.Advance(true,false);
            desk.Units[0].Safe=true;
            desk.Units[1].ReportedAt=601;
            ai.Think(desk,601,false);
            Require(ai.Orders.Exists(d=>d.Group==1 && d.Point==near.Center && d.Reason=="Retake town"),"ignored lost town");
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
                return ai.Orders.Exists(d=>d.Group==0 && d.Point==far);
            }
            Require(!Redirected(Role.Line) && Redirected(Role.IFV),"town response ignored reported mix");
        }

        static Skirmish LoneCarrier(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),17);
            // Both sides order their reinforcements through the starting FOB.
            while (game.Ticks<20*90) game.Tick();
            Require(game.Enqueue(Role.IFV)==null,"player IFV purchase");
            var flag=game.Towns[4];
            Require(game.Map.Routes.NearestReachable(game.Map.Yard,flag.Center,Travel.Wheel,out var road,12),
                "no vehicle route to "+flag.Name);
            bool sent=false, arrived=false, reported=false, response=false, held=false;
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
                foreach (var s in game.Sections(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    float distance=Vector2.Distance(s.Position,flag.Center);
                    if (distance<45 && (s.Role==Role.AntiArmor || Profile.Armored(s.Role))) response=true;
                    if (response && distance<Town.Radius && s.Stats.Human && flag.Scoring<0) held=true;
                }
                if (held) break;
            }
            Require(sent && arrived && reported && response && held,
                $"lone IFV: sent={sent}, arrived={arrived}, reported={reported}, response={response}, held={held}");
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
            for (int i=0;i<=Town.Seconds;i++) town.Advance(true,false);
            var bus=game.StageCheck(1,model,town.Center+Vector2.right*5);
            var truck=game.Groups[bus.Id];
            Require(!game.AvailableTruck(truck) && game.AvailableTruck(truck,true),"automatic dispatch diverted the bus");
            Require(game.AssignSupply(truck,f.Sites[0],target:game.Groups[0])==null &&
                !game.BusAt(town) && !game.MobileRelay(bus),"bus on a supply route kept its mast up");
            game.CancelSupply(truck);
            Require(game.BusAt(town) && game.MobileRelay(bus),"parked district office offline");
            int regular=f.NextRecruits;
            var call=LanStateChecks.Transfer(game,game,new BattleOrder(Request.RingBell,value:1,flag:true));
            bus.Leader.Duty=Duty.Moving;
            Require(!game.MobileRelay(bus) && !call.Apply(game).Ok && town.CanRing &&
                f.NextRecruits==regular,"delayed request released the flag after departure");
            bus.Leader.Duty=Duty.Waiting;
            bus.Leader.Position=town.Center+Vector2.right*(Town.Radius+1);
            Require(!call.Apply(game).Ok && town.CanRing,"bus outside the flag answered the bell");
            bus.Leader.Position=town.Center+Vector2.right*5;
            Require(call.Apply(game).Ok && town.Owner==1 && town.Income==1 && town.Scoring==1 &&
                !call.Apply(game).Ok && f.NextRecruits==regular+DeliverySchedule.FirstRecruits,
                "district office lost the flag or paid the wrong number of volunteers");
        }

        static void MutualAid(Vale vale,Skirmish alder)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns),17);
            var f=game.Company;
            var trip=game.Inbound;
            BattleOrder RequestLoad(int id,DistrictAid seen) => LanStateChecks.Transfer(game,game,
                new BattleOrder(Request.BookAid,value:id) { Ticket=1, ExpectedAid=seen });
            void Reject(int id,DistrictAid seen=null)
            {
                try { RequestLoad(id,seen); Require(false,"invalid district service accepted over LAN"); }
                catch (System.IO.InvalidDataException) { }
            }
            var models=new HashSet<string>();
            foreach (var offer in DistrictAid.All)
            {
                Require(models.Add(offer.Model) && DistrictAid.All[offer.Id]==offer,"ambiguous aid vehicle "+offer.Model);
                Require(offer.Stores*offer.Recruits<0 && DeliverySchedule.Stores+offer.Stores>=0 &&
                    DeliverySchedule.Recruits+offer.Recruits>=0,"invalid aid load "+offer.Model);
                if (offer.Route==AidRoute.Rail && vale.Id!=Siltline.District.Frostmill)
                {
                    Require(game.BookAid(offer.Id,1,null)!=null,"route outside surveyed district "+offer.Model);
                    Reject(offer.Id);
                    Reject(-1,offer);
                }
            }

            var bus=DistrictAid.Bus;
            var logger=DistrictAid.Logger;
            Reject(-2);
            Reject(DistrictAid.All.Length);
            Require(alder.BookAid(bus.Id,1,null)!=null && game.BookAid(-2,1,null)!=null &&
                game.BookAid(DistrictAid.All.Length,1,null)!=null && f.BookedAid==null,"invalid district order accepted");
            int crew=f.NextRecruits, stores=f.NextStores;
            var booking=RequestLoad(bus.Id,null);
            Require(RequestLoad(logger.Id,null).Apply(game).Ok && f.NextStores==stores+60 && f.NextRecruits==crew-3,
                "logging truck forecast did not trade three people for 60 supplies");
            var cancel=RequestLoad(-1,logger);
            Require(!booking.Apply(game).Ok && f.BookedAid==logger,"stale booking replaced a partner's load");
            Require(RequestLoad(bus.Id,logger).Apply(game).Ok && !cancel.Apply(game).Ok &&
                f.BookedAid==bus && f.NextStores==stores+bus.Stores,"late cancellation erased the new booking");
            Require(RequestLoad(-1,bus).Apply(game).Ok && f.NextRecruits==crew && f.NextStores==stores,
                "cancelled load still due");
            Require(booking.Apply(game).Ok && f.BookedAid==bus && f.AidInTransit==null,"lost aid booking");
            float start=f.Supplies;
            for (int i=1;i<DeliverySchedule.First*Production.TicksPerSecond;i++) game.Tick();
            Require(trip.BookingDelivery==2 && !booking.Apply(game).Ok && game.BookAid(logger.Id,2,null)==null &&
                f.AidInTransit==bus && f.NextAid==bus && f.Supplies==start && f.Personnel==0,
                "inbound load changed or paid before unloading");
            game.Tick();
            Require(f.Supplies==start+stores-80 && f.Personnel==crew+4 &&
                f.RoadCarrier==bus && f.NextAid==logger && f.NextRecruits==DeliverySchedule.Recruits+logger.Recruits &&
                f.NextStores==DeliverySchedule.Stores+logger.Stores,"wrong load credited or forecast");
            for (int i=0;trip.Visible && i<DeliverySchedule.First*Production.TicksPerSecond;i++) game.Tick();
            Require(!trip.Visible && f.AidInTransit==null && f.BookedAid==logger && game.BookAid(-1,2,logger)==null &&
                f.NextAid==null && f.NextRecruits==DeliverySchedule.Recruits,"returning vehicle erased the next booking");
        }

        static void FreeTowns(Vale vale,Skirmish alder)
        {
            MutualAid(vale,alder);
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.FreeTowns),17);
            var f=game.Company;
            Require(game.Rules.FreeTowns && f.FreeTowns && game.Rival.Faction==Faction.Union &&
                !game.Rival.FreeTowns && game.Rival.ConversionRate==1,
                "Free Towns bonuses crossed to Thorn");
            Require(game.OpeningCount==alder.OpeningCount+2 && game.Rival.Count==alder.Rival.Count &&
                f.Serials[(int)Role.Line]==2 && f.Serials[(int)Role.Warden]==1,"Free Towns opening");
            foreach (var unit in game.Sections(1))
                Require(f.Offers(unit.Stats),"unavailable starting unit "+unit.Role);
            Require(f.Offers(Role.Scout) && !f.Offers(Role.Specialist) && !alder.Company.Offers(Role.Scout) &&
                !game.Rival.Offers(Role.Scout),"district roster leaked across sides");
            int BuildTime(Group crew) => game.BuildSeconds(Works.Clinic,0,crew,crew.Position);
            int normal=BuildTime(game.ResidentDesk.Units[0]);
            Require(f.ConversionRate==1.25f && normal>0 && BuildTime(game.Groups[0])==normal,
                "Free Towns conversion bonus missing or applied to new construction");

            var flag=game.Towns[0];
            var bell=new BattleOrder(Request.RingBell);
            Require(!bell.Apply(game).Ok && game.RingBell(-1)!=null,"unheld flag paid volunteers");
            for (int i=0;i<Town.Seconds;i++) flag.Advance(true,false);
            flag.Advance(true,true);
            Require(!bell.Apply(game).Ok,"contested flag paid volunteers");
            flag.Advance(false,false);
            Require(!bell.Apply(game).Ok,"empty flag paid volunteers");
            flag.Advance(true,false);
            game.Viewer=-1;
            var thornBell=new BattleOrder(Request.RingBell) { Side=-1 };
            var thornAid=new BattleOrder(Request.BookAid,value:0) { Side=-1, Ticket=1 };
            Require(!thornBell.Apply(game).Ok && flag.CanRing && !thornAid.Apply(game).Ok &&
                f.BookedAid==null && game.Rival.BookedAid==null,"Thorn used Alder district services");
            var received=LanStateChecks.Transfer(game,game,bell);
            int regular=f.NextRecruits;
            Require(received.Apply(game).Ok && flag.Owner==0 && flag.Income==0 && f.Personnel==0 &&
                f.NextRecruits==regular+DeliverySchedule.FirstRecruits && game.Rival.VolunteersDue==0,
                "flag trade or delivery timing");
            game.Viewer=1;
            for (int i=0;i<Town.Seconds;i++) flag.Advance(true,false);
            Require(flag.Owner==1 && !bell.Apply(game).Ok,"recaptured flag paid twice");
            for (int i=0;i<DeliverySchedule.First*Production.TicksPerSecond;i++) game.Tick();
            Require(f.Inbound.Deliveries==1 && f.Personnel==regular+DeliverySchedule.FirstRecruits &&
                f.NextRecruits==DeliverySchedule.Recruits,"volunteers missing or carried into next load");

            f.Supplies=1000;
            Require(game.Enqueue(Role.Tank)!=null && game.Enqueue(Role.AntiArmor)==null,"district armor defence unavailable");
            game.CancelProduction(0);
            Require(game.Enqueue(Role.AntiArmor)==null,"could not reorder district AT team");
            for (int i=0;i<120*Production.TicksPerSecond && f.Queue.Count>0;i++) game.Tick();
            Require(f.Serials[(int)Role.AntiArmor]==1 && game.Sections(1)[^1].People[0].Launcher,
                "district AT team arrived without a launcher");
            CommandBus(game,alder);
        }

        internal static string Run(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl);
            Require(rules.TownTarget==4500,"default points");
            foreach (int target in new[]{Town.Short,Town.Medium,Town.Standard,Town.Long})
            {
                var match=new MatchRules(BattleMode.TownControl,townTarget:target);
                Require(match.Resolve(0,null,null,target-1,0)==Ending.None &&
                    match.Resolve(0,null,null,target,target)==Ending.None &&
                    match.Resolve(0,null,null,target,0)==Ending.TownsWon &&
                    match.Resolve(0,null,null,0,target)==Ending.TownsLost,"point goal "+target);
            }
            var game=new Skirmish(vale,rules,17);
            FreeTowns(vale,game);
            var replay=new Skirmish(vale,rules,17);
            string summary=Routes(game)+"; "+Routes(new Skirmish(Vale.Load(true),rules,17));
            Require(game.Towns.Count==5 && game.Rules.Deadline==0,"setup");
            SettledTowns(game);
            TownTrips(game);
            GuardStaffing();
            Handover(game);
            while (game.Seconds<DeliverySchedule.First+DeliverySchedule.Period) { game.Tick(); replay.Tick(); }
            Require(game.Rival.Serials[(int)Role.Line]==2,"first truck failed to put a second squad in the field");
            while (game.Seconds<100) { game.Tick(); replay.Tick(); }
            Require(game.StateHash()==replay.StateHash() && game.RivalScore>0,"opening stalled or diverged");
            ReportResponse(replay);
            Territory();
            Flags(replay);
            Forecast(game.Map);
            var loss=new Skirmish(vale,rules,17);
            var held=loss.Towns[0];
            for (int t=0;t<Town.Seconds;t++) held.Advance(true,false);
            Require(loss.RingBell(0)!=null && held.Owner==1,"Alder released a flag for volunteers");
            loss.StageCheck(-1,Role.Line,held.Center);
            for (int t=0;t<60;t++) loss.Tick();
            var alerts=loss.Headquarters.Log.FindAll(d=>d.Urgent && d.Position==held.Center);
            Require(held.Owner==1 && held.Claim==-3 && held.Income==0 && alerts.Count==1 && alerts[0].At==20,
                "unopposed flag loss must alert its owner once on the first missed point");
            Relief(replay);
            FourForces(replay.Map);
            var challenge=LoneCarrier(vale);
            Require(challenge.StateHash()==LoneCarrier(vale).StateHash(),"lone IFV replay diverged");
            summary+=$"; lone IFV arrived and reported, {challenge.Towns[4].Name} defended and scoring at "+
                $"{challenge.Seconds:F1}s (company {challenge.CompanyScore}, rival {challenge.RivalScore}, replay {challenge.StateHash():X})";
            bool defended=false;
            var deployed=new HashSet<Role>();
            int peakLines=0,earlyPosts=0,dugIn=-1;
            while (game.Winner==0 && game.Ticks<20*(Town.Standard+120))
            {
                game.Tick();
                if (game.Ticks%100!=0) continue;
                int staffed=0;
                int lines=0,posts=0;
                foreach (var s in game.Sections(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    if (s.Role==Role.Line) ++lines;
                    if (s.Role is Role.Line or Role.Guard or Role.AntiArmor or Role.Sniper) ++posts;
                    foreach (var town in game.Towns)
                        if (Vector2.Distance(s.Position,town.Center)<(s.Stats.Human?Town.Radius:40))
                            deployed.Add(s.Role);
                }
                peakLines=Mathf.Max(peakLines,lines);
                if (game.Seconds<=600) earlyPosts=Mathf.Max(earlyPosts,posts);
                foreach (var town in game.Towns)
                    if (town.Owner<0 && town.VacantSeconds==0)
                        foreach (var g in game.ResidentDesk.Units)
                            if (g.Ready && g.Stats.Human && !g.EnRoute && Vector2.Distance(g.Position,town.Center)<Town.Radius)
                            { ++staffed; break; }
                defended|=staffed==game.Towns.Count && game.Seconds<=900;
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
                $"passive battle: defended={defended}, score {game.RivalScore} at {game.Seconds}s");
            Require(game.Seconds>=Town.Standard/5+Town.Seconds,"faster than a five-town sweep");
            Require(dugIn>=0,"no manned gun pit at a town the rival holds");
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
            var infantry=player.Groups[2];
            Require(player.Groups.Count==4 && player.Groups[3].Role==Role.Hauler &&
                infantry.Role==Role.Line && player.Move(infantry,first.Center),"opening order");
            while (player.CompanyScore==0 && player.Ticks<2400) player.Tick();
            int score=player.CompanyScore;
            Require(score>0 && first.Owner==1,"company never reached first town");
            player.StageTownContest();
            Require(first.Contested && player.CompanyScore==score,"income during contest");
            player.FinishTownCheck();
            Require(player.Result==Ending.TownsWon,$"company score {player.CompanyScore} vs {player.RivalScore}");
            return summary+$"; deployed {string.Join(", ",deployed)}, peak rifles={peakLines}"+
                $"; resident staffed every flag, manned a gun pit at a held town at {dugIn}s and won at {game.Seconds:F0}s; company won at {player.Seconds:F0}s";
        }
    }
}
