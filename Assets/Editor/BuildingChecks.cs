using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    // Every building does its job once finished, with nobody touching it, or
    // says on its label why it can't.
    public static class BuildingChecks
    {
        // Men at windows trade fire with squads outside. Whoever goes down below the sill stays there long enough to be believed,
        // and they still fire from there.
        static string CalmWindows()
        {
            int downs=0,bobs=0,shots=0;
            foreach (int far in new[]{60,120})
            for (int luck=0;luck<6;luck++)
            {
                var (game,house)=WatchGame("Slab",10,luck:luck);
                var (squad,unit)=game.Stage(1,Role.Line,Outside(house,9));
                Require(game.Garrison(unit,house) && game.Wait(()=>squad.People.All(p=>p.AtPost),90),"the squad did not get to its windows");
                var street=house.Center+house.Facing(squad.Leader.Post)*far;
                for (int side=-1;side<2;side+=2) game.StageCheck(-1,Role.Line,street+side*8*Vector2.Perpendicular(house.Facing(squad.Leader.Post)));
                // Since when each is down, or 0.
                var low=new int[squad.People.Length];
                game.Wait(()=>
                {
                    foreach (var p in squad.People)
                    {
                        ref int since=ref low[p.Slot];
                        if (!p.AtPost || !p.Mobile) { since=0; continue; }
                        if (new Motion(p,1,game.Ticks).Firing) ++shots;
                        if (p.Ducked) { if (since==0) { since=game.Ticks; ++downs; } }
                        else { if (since>0 && game.Ticks-since<=Production.TicksPerSecond/2) ++bobs; since=0; }
                    }
                    return false;
                },45);
            }
            Require(downs>20 && shots>downs && bobs*20<=downs,$"men at windows went down {downs} times, {bobs} of them for less than half a second, and fired {shots} times");
            return $"men at windows went down {downs} times, {bobs} of them for less than half a second, and fired {shots} times";
        }

        public static string Run()
        {
            var report=new List<string>();
            FieldChecks.All(
                ()=>report.Add(Footprints()), Openings, QuietHouses, Plans, GarrisonSpacing, StreetCover, SteepAngles, RuinWatch,
                DirectedWatch, TacticalWatch, SillReaction, StruckWindow, ()=>report.Add(CalmWindows()), StackedWindows, EntryWindows, LauncherWatch, WindowLaunch, HuntingWindow,
                ()=>report.Add(PassingCarrier()), FlankWatch, WindowFallback, EngineOutside, ()=>WindowAmbush(rear:true),
                ()=>WindowAmbush(rear:false), MarkedTransport, ()=>ContactWatch(1), ()=>ContactWatch(-1), StairOrders,
                StairTraffic, ()=>report.Add(StairPace()), ()=>report.Add(HouseTraffic()), ()=>report.Add(WreckOnTheStep()), ()=>report.Add(SharedWatch()), ()=>report.Add(NoRoom()),
                ()=>report.Add(RoofWatch()), ()=>report.Add(RoofLanding()), ()=>report.Add(RoofStorm()), FileInside, StormOdds, HouseMemory, PlannedDoor, EmptiedHouse, ShotOnTheWayOut, LastGuard, HouseWatch, BackWindow, FallenStay, ()=>report.Add(CityBlock()), WordOfAnEmptyHouse, AmongTheFallen, NextDoor, RaidersInLine, ()=>report.Add(RoofRope()), InterruptedDrop, RoofStaysOn, ()=>report.Add(HeldRoof()),
                ()=>report.Add(Arrivals()), ()=>report.Add(RoomCare()), RoomCareOrders, NestCare, BunkerWatch, ()=>BunkerSteps(passage:false), ()=>BunkerSteps(passage:true),
                ()=>report.Add(PostRing()), ()=>report.Add(Placeable()), ()=>report.Add(Reasons()), TornRoof, WallBreaches,
                TowerBreaches, Heaps, ()=>report.Add(Flattened()), ()=>report.Add(RubbleTraffic()), BreakingUp, ()=>FloorChange("MerchantHouse"), ()=>FloorChange("CourtTower"), OldRuin, ()=>report.Add(StructuralDamage()), Yardstick, ShelledOut, Conversions,
                ()=>{ foreach (var type in new[]{ Works.MGNest, Works.Bunker, Works.Outpost }) report.Add(Manned(type)); },
                ()=>report.Add(GunFires()), ()=>report.Add(Remanned()), StaffingOrders, ()=>report.Add(Nobody()),
                ()=>report.Add(Services()), MedbayService, TakenSites);
            return string.Join("; ",report);
        }

        static void StreetCover()
        {
            var vale=Vale.Load();
            var map=new Battlefield(vale);
            var stall=Array.Find(vale.props,p=>p.variety=="RugStall");
            var tower=Array.Find(vale.props,p=>p.model=="Cistern");
            Require(stall.size>0 && tower.size>0,"missing market and water tower");
            Vector3 At(Vale.Prop p,float x,float y,float z) => p.Point.World(map.Natural(p.Point))+
                Quaternion.Euler(0,p.yaw,0)*new Vector3(-x,y,z)*p.size;
            void Lane(Vector3 from,Vector3 to,CoverMaterial material,string label)
            {
                bool blocked=material!=CoverMaterial.None;
                var hit=ShotPath.First(map,from,to);
                Require(hit.Material==material,label+" produced the wrong impact");
                Require(hit.Blocked==blocked && map.ClearWalls(from,to)!=blocked &&
                    map.ClearViewAt(from.Ground(),from.y,to.Ground(),to.y)!=blocked,label+" sight and shot disagree");
                if (blocked) Require(hit.Ground && hit.Wall==null && Vector3.Dot(hit.Normal,to-from)<0 &&
                    hit.Time>0 && hit.Time<1,label+" missed the incoming face");
            }
            foreach (var kind in new[]{"Saloon","PanelVan"})
            {
                var car=Array.Find(vale.props,p=>p.variety==kind);
                Require(car.size>0 && !map.Routes.Free(car.Point,Travel.Foot) &&
                    !map.Routes.Free(car.Point,Travel.Wheel),kind+" missing from the street or its routes");
                // A missing side window leaves a line of sight above the steel door.
                Vector3 Side(float x,float y) => At(car,x,y,-.43f);
                Lane(Side(-1.5f,.7f),Side(1.5f,.7f),CoverMaterial.Metal,kind+" door");
                Lane(Side(-1.5f,1.15f),Side(1.5f,1.15f),CoverMaterial.None,kind+" window");
            }
            var a=At(stall,.41f,.6f,-1.8f);
            var b=At(stall,.41f,.6f,.12f);
            Lane(a,b,CoverMaterial.Timber,"counter");
            var point=ShotPath.First(map,a,b);
            var round=new Shot(a,point.Point,1,1,false,true,Weapon.Rifle,Strike.Ground,path:point);
            Require(round.Material==CoverMaterial.Timber && new Shot(round,b).Material==CoverMaterial.None,
                "impact lost the trading counter or disclosed it through fog");
            Require((point.Point-At(stall,.41f,.6f,-1.155f)).magnitude<.01f &&
                ShotPath.Remaining(map,a,b,false,.1f,0).Ground,"missed the counter's front plank on recheck");
            Require(ShotPath.Toss(map,a,b,Vector3.up*3).Passed,"a lob above the trading counter hit its footprint");
            Lane(a+Vector3.up,b+Vector3.up,CoverMaterial.None,"open trading window");
            // Sweep through the frame, shelf and opening from both sides. Sight can stop early,
            // but it must agree with the shot that finds the closest surface.
            int leaf=0;
            foreach (var prop in new[]{stall,Array.Find(vale.props,p=>p.variety=="SpiceStall")})
            {
                var booth=new Battlefield.Scenery(Architecture.Cover(prop),At(prop,0,0,0),
                    Quaternion.Euler(0,prop.yaw,0),Vector3.one*prop.size,CoverMaterial.Timber);
                for (int i=-16;i<=16;i++)
                for (int j=2;j<=26;j++)
                for (int rise=0;rise<=1;rise++)
                {
                    var start=At(prop,i*.1f,j*.1f,-1.8f);
                    var end=At(prop,i*.1f+.17f,j*.1f+.25f*rise,.4f);
                    if (i<0) (start,end)=(end,start);
                    var shot=new ShotPath { Time=1 };
                    bool hit=shot.Trace(booth,start,end);
                    Require(ShotPath.Crosses(booth,start,end)==hit && ShotPath.Crosses(booth,start,end,ref leaf)==hit,
                        $"Sight and impact disagree through {prop.variety} at {i}, {j}, rise {rise}");
                }
            }
            Lane(At(stall,1.58f,1.9f,-1.7f),At(stall,1.58f,1.9f,-1),CoverMaterial.Timber,"canopy post");
            Lane(At(stall,0,4,0),At(stall,0,1.4f,0),CoverMaterial.None,"cloth awning");
            Lane(At(tower,-.5f,2,-2.3f),At(tower,-.5f,2,2.3f),CoverMaterial.None,"water tower legs");
            Lane(At(tower,0,8.5f,-3),At(tower,0,8.5f,3),CoverMaterial.Metal,"elevated tank");
            var bench=Array.Find(vale.props,p=>p.variety=="SaltBench");
            Lane(At(bench,0,.6f,-.06f),At(bench,0,.6f,.45f),CoverMaterial.Stone,"masonry bench");
            foreach (var kind in new[]{"CourtWall","YardWall","KilnStack"})
            {
                var cover=Array.Find(vale.props,p=>p.variety==kind);
                Require(cover.size>0,"missing "+kind);
                void Across(float x,Stance stance,CoverMaterial material)
                {
                    float height=Skirmish.TorsoHeight(true,stance);
                    Lane(At(cover,x,height,-1.65f),At(cover,x,height,1.65f),material,$"{kind} at {x}, {stance}");
                }
                Across(-.82f,Stance.Stand,CoverMaterial.Stone);
                Across(1.1f,Stance.Crouch,CoverMaterial.Stone);
                Across(1.1f,Stance.Stand,CoverMaterial.None);
                if (kind=="KilnStack") continue;
                var tip=Architecture.Cover(cover).WallPath[^1];
                var wall=At(cover,0,0,tip.y).Ground();
                var court=At(cover,0,0,tip.y-1).Ground();
                var lane=At(cover,0,0,tip.y+1).Ground();
                var slot=map.Routes.WallSlot(wall,court);
                Require(map.Routes.Free(slot,Travel.Foot) && map.AtEdge(slot) && Vector2.Distance(slot,court)<.1f &&
                    map.Routes.Free(lane,Travel.Foot) && !map.Routes.OpenSegment(slot,lane,Travel.Foot) &&
                    !map.Routes.Free(slot,Travel.Wheel),kind+" failed to separate the two firing positions");
                if (kind=="CourtWall")
                    Require(map.Routes.OpenSegment(At(cover,tip.x+1,0,tip.y-1).Ground(),
                        At(cover,tip.x+1,0,tip.y+1).Ground(),Travel.Foot),"blocked flank past the low end");
            }
            var tree=Array.Find(vale.props,p=>Battlefield.Tree(p.model) && map.Size.Inside(p.Point));
            var trunk=tree.Point.World(map.RootHeight(tree.Point)+tree.size);
            var left=trunk-Vector3.right*.4f;
            var right=trunk+Vector3.right*.4f;
            Lane(left,right,CoverMaterial.Timber,"tree trunk");
            map.ClearGrowth(new Assignment {Type=Works.Bunkhouse,Start=tree.Point},1);
            Lane(left,right,CoverMaterial.None,"cleared tree");

            // Two hedgehogs on the diagonal through the market, with open air between them.
            var center=map.Size.Center;
            var axis=new Vector2(.8f,.6f);
            var hub=map.Hedgehog(center+axis,axis).at+Vector3.up*Battlefield.HedgehogHub;
            var side=Vector2.Perpendicular(axis).World(0);
            Lane(hub-side,hub+side,CoverMaterial.None,"open road");
            map.Fence(Works.TankTraps,center-axis*2,center+axis*2);
            Lane(hub-side,hub+side,CoverMaterial.Metal,"steel beam");
            var gap=center.World(hub.y);
            Lane(gap-side,gap+side,CoverMaterial.None,"between the two steel obstacles");
            // A shell on the near one leaves its neighbour standing.
            var far=map.Hedgehog(center-axis,axis).at+Vector3.up*Battlefield.HedgehogHub;
            Require(map.BreachWalls(center+axis,BlastCharge.Howitzer),"a howitzer shell left the steel it landed on");
            Lane(hub-side,hub+side,CoverMaterial.None,"cleared steel");
            Lane(far-side,far+side,CoverMaterial.Metal,"steel beside a cleared gap");
            map.Fence(Works.TankTraps,center,center+axis*2);
            Require(ShotPath.Toss(map,hub-side,hub+side,Vector3.up*6).Passed,
                "an arcing round stopped on air above a tank trap");

            // The same command lot holds a tent and office, or a bus beside an open canopy.
            var baseCamp=new Site { Type=Works.ForwardBase,Position=vale.home,Yaw=-17 };
            var council=new Site { Type=Works.ForwardBase,Position=map.Size.Mirror(vale.home),Yaw=163,Side=-1 };
            map.AddService(baseCamp,Faction.Union,main:true);
            map.AddService(council,Faction.FreeTowns,main:true);
            Vector3 Local(Site s,float x,float y,float z) => s.Position.World(map.Natural(s.Position))+
                Quaternion.Euler(0,s.Yaw,0)*new Vector3(-x,y,z);
            var tentFront=Local(baseCamp,0,2.2f,-5);
            var tentBack=Local(baseCamp,0,2.2f,5);
            Lane(tentFront,tentBack,CoverMaterial.Fabric,"command tent");
            Lane(Local(baseCamp,2.5f,1.65f,-5),Local(baseCamp,2.5f,1.65f,5),CoverMaterial.None,"office gap");
            Lane(Local(council,0,2.2f,-5),Local(council,0,2.2f,5),CoverMaterial.None,"open council awning");
            Lane(Local(council,4.1f,2.2f,-5),Local(council,4.1f,2.2f,5),CoverMaterial.Metal,"council bus");
            var roof=ShotPath.First(map,Local(baseCamp,0,6,.4f),Local(baseCamp,0,2,.4f));
            Require(roof.Ground && roof.Material==CoverMaterial.Metal &&
                roof.Point.y>map.Natural(baseCamp.Position)+3.7f,"round passed through the upper canopy");
            Lane(Local(baseCamp,1.2f,.15f,-3.6f),Local(baseCamp,3.15f,.15f,-3.6f),CoverMaterial.Stone,"concrete footing");
            baseCamp.Lost=true;
            Lane(tentFront,tentBack,CoverMaterial.Fabric,"captured tent");
            baseCamp.Lost=false;
            // The Frontier's own command post, on the same lot.
            var camp=new Site { Type=Works.ForwardBase,Position=baseCamp.Position,Yaw=baseCamp.Yaw };
            var post=new ShotPath { Time=1 };
            Require(post.Trace(map.ServiceCover(camp,Faction.Frontier),Local(baseCamp,1.2f,1.4f,-4.04f),Local(baseCamp,3.15f,1.4f,-4.04f)) &&
                post.Material==CoverMaterial.Timber,"wood canopy post");
        }

        // Taking a site and taking it back changes who runs it, never what stands there. Only hits bring something down,
        // and winning the place back puts up what they broke.
        static void TakenSites()
        {
            var map=CheckTerrain.OpenRoad();
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map);
            foreach (var type in new[]{Works.ForwardBase,Works.Depot,Works.Clinic,Works.Relay,Works.Helipad})
            {
                var site=game.Prebuild(type);
                Require(site!=null,type+" found no room");
                // A landing mat lies flat. What stands on a helipad is its service bay.
                var middle=site.Plan.Pad ? Landing.Bay(site.Position,site.Yaw) : site.Position;
                var ground=middle.World(game.Map.PhysicalHeight(middle));
                // What a round meets on 48 ways through the site at three heights.
                List<(CoverMaterial,float)> Lanes()
                {
                    var met=new List<(CoverMaterial,float)>();
                    for (int i=0;i<48;i++)
                    foreach (float height in new[]{.6f,1.4f,2.4f})
                    {
                        var way=Quaternion.Euler(0,7.5f*i,0);
                        var aside=way*Vector3.right*(i%5-2)*1.5f+Vector3.up*height;
                        var shot=ShotPath.First(game.Map,ground+aside-way*Vector3.forward*14,ground+aside+way*Vector3.forward*14);
                        met.Add((shot.Material,shot.Time));
                    }
                    return met;
                }
                void Hold(int side)
                {
                    foreach (var f in new[]{game.Company,game.Rival})
                    foreach (var team in game.Teams(f.Side))
                    {
                        bool here=f.Side==side && team==game.Teams(f.Side)[0];
                        team.HoldFire=true;
                        team.Destination=here ? site.Position+Vector2.right*8 : game.Rival.Yard+Vector2.right*(12*f.Side);
                        foreach (var p in team.People)
                            p.Position=p.Previous=p.Goal=team.Destination+Vector2.up*(2*p.Slot);
                    }
                }
                // Things fall out of these stacks when it is taken, so something has to stand there.
                foreach (var faction in new[]{Faction.Union,Faction.FreeTowns})
                {
                    var plan=site.Plan.Pad ? Blueprint.PadBay : site.Plan;
                    var shape=site.Plan.Pad ? game.Map.ReportedBay(site,false) : game.Map.ServiceShape(site,faction);
                    Require(SpilledStores.Stacks.TryGetValue(Blueprint.ModelFor(plan.Model,faction),out var stacks),type+" has no stores to spill");
                    foreach (var stack in stacks)
                    {
                        var at=ground+Quaternion.Euler(0,site.Yaw,0)*new Vector3(stack.x,0,stack.y);
                        var shot=new ShotPath { Time=1 };
                        Require(shot.Trace(shape,at+Vector3.up*1.7f,at+Vector3.up*.25f),
                            $"no stores at {stack.x}, {stack.y} of {plan.Model} for {faction}");
                    }
                }
                var stood=Lanes();
                Require(stood.Exists(shot=>shot.Item1!=CoverMaterial.None),type+" stops nothing");
                void Same(string when) => Require(Lanes().SequenceEqual(stood),type+" changed shape "+when);
                // The claim itself is measured elsewhere. Its last step goes through the normal rule.
                const float step=1f/Site.CaptureSeconds;
                void Take()
                {
                    Hold(game.Rival.Side);
                    site.Capture=1-step;
                    game.AdvanceTicks(Production.TicksPerSecond);
                    Require(site.Lost,type+" was not taken");
                }
                void Retake()
                {
                    Hold(game.Company.Side);
                    site.Capture=step;
                    game.AdvanceTicks(Production.TicksPerSecond);
                    Require(!site.Lost,type+" was not won back");
                }
                // A bomb on a camp leaves a mark where it fell, for every machine of a match, and costs the camp nothing. One
                // beside it leaves none. It lasts through the capture until the camp is won back.
                if (!site.Plan.Pad)
                {
                    var spot=site.Position+Vector2.up;
                    var roof=new ShotPath { Time=1 };
                    Require(roof.Trace(game.Map.ServiceCover(site,game.Company.Faction),spot.World(ground.y+20),spot.World(ground.y-1)),type+" has nothing over its middle");
                    var bomb=spot.World(Mathf.Lerp(ground.y+20,ground.y-1,roof.Time));
                    var before=(site.Ammo,site.Powered,site.Capture,site.Lost);
                    var hash=game.LanFingerprint();
                    Hold(0);
                    game.Explode(BlastCharge.Mortar,(site.Position+Vector2.right*site.Plan.ModelSize.magnitude).World(ground.y),null);
                    Require(site.Hits.Count==0,type+" was marked by a bomb beside it");
                    game.Explode(BlastCharge.Mortar,bomb,null);
                    var there=site.Hits.Count==1 ? Footprint.ToWorld(site.Hits[0].Point.Ground(),site.Position,site.Yaw) : default;
                    Require(site.Hits.Count==1 && (there-spot).sqrMagnitude<.0001f && game.LanFingerprint()!=hash,type+" kept no mark where it was hit");
                    Require(before==(site.Ammo,site.Powered,site.Capture,site.Lost) && !site.Broken,"a mark cost the "+type+" something");
                    Same("when it was hit");
                }
                Take();
                Same("when it was taken");
                Require(site.Hits.Count==(site.Plan.Pad ? 0 : 1),type+" lost its marks when it was taken");
                Require(game.Placement(game.Company,type,site.Position,site.Yaw)!=null,"built into a captured "+type);
                Retake();
                Same("when it was won back");
                Require(site.Hits.Count==0,"nobody mended the "+type);
                if (!site.Plan.Pad) continue;
                foreach (bool captured in new[]{false,true})
                {
                    if (captured) Take();
                    int hits=0;
                    while (!site.Broken && hits++<20) game.Helicopters.DamagePad(ground,BlastCharge.Howitzer);
                    Require(site.Broken && site.Lost && !Lanes().SequenceEqual(stood),"a broken helipad still stands");
                    Retake();
                    Require(!site.Broken && site.Hits.Count==0,"the crew did not mend the helipad");
                    Same("after it was mended");
                }
            }
        }

        static void QuietHouses()
        {
            var pictures=new FieldView.HousePictures();
            var routes=new Routes();
            for (int i=0;i<2;i++)
                pictures.Enter(new FieldView.Building { Data=new Structure(i,"PostOffice","Watch",new Vector2(40+40*i,40),31,4,routes) });
            pictures.BeginUpdates();
            Require(pictures.Updated.Count==2,"new houses missed their first picture");
            var house=pictures[1].Data;
            house.AfterHit(house.Center.World(2),1000).Integrity=.5f;
            pictures.BeginUpdates();
            Require(pictures.Updated.Count==0 && house.Integrity==1,"a forecast woke a quiet house");
            house.Integrity=.8f;
            house.Integrity=.4f;
            pictures.BeginUpdates();
            Require(pictures.Updated.Count==1 && pictures.Updated[0].Data==house,"repeated hits lost or painted twice");
            house.Integrity=1;
            pictures.BeginUpdates();
            Require(pictures.Updated.Count==1 && pictures.Updated[0].Data==house,"repair left damage on screen");
            pictures.Dispose();
            house.Integrity=.7f;
            pictures.BeginUpdates();
            Require(pictures.Updated.Count==0,"an old view is still listening to the battle");
        }

        static void Openings()
        {
            var routes=new Routes();
            var nest=new Structure(1,"MGNest","Gun",new Vector2(64,72),37,2,routes);
            var barrel=Quaternion.Euler(0,nest.Yaw,0)*Vector3.forward;
            const float grips=.247f;
            float operatorZ=nest.ToLocal(nest.Post(0)).y;
            Require(operatorZ>nest.ToLocal(nest.Doorway).y && grips-operatorZ is >.3f and <.5f &&
                nest.Step(0,nest.Steps(0)-1)==nest.Post(0) && !nest.Faces(0,nest.Center) &&
                Mathf.Abs(nest.ToLocal(nest.PortOrigin(0)).y-1.32f)<.001f,
                "operator missed the rear grips or moved the guarded opening");
            Require((nest.NestMuzzle-nest.Center-barrel.Ground()*1.85f).sqrMagnitude<1e-8f &&
                nest.Contains(nest.PortOrigin(0)) && !nest.Contains(nest.NestMuzzle),
                "rotated nest lost the barrel tip or moved sight outside the parapet");
            var house=new Structure(0,"PostOffice","Watch",new Vector2(40,40),31,4,routes);
            var walls=new HashSet<Vector2>(house.FootprintCells());
            var eaves=new HashSet<Vector2>(house.FootprintCells(1));
            var edge=house.ToWorld(house.Half+Vector2.one*.99f);
            Require(eaves.IsProperSupersetOf(walls) && eaves.Contains(new Vector2(Mathf.Floor(edge.x)+.5f,Mathf.Floor(edge.y)+.5f)),
                "sight missed a rotated eave or widened navigation");
            var approachPoint=Structure.RearDoor(house.Center,house.Yaw,house.Radius);
            var anchor=new Vector2(20,20);
            house.SetDoor(routes,anchor);
            Require(house.Door==approachPoint,"rotated approach disagrees with placement");
            routes.Block(approachPoint,.8f,Travel.Foot);
            house.SetDoor(routes,anchor);
            Require(house.Door!=approachPoint && routes.Reachable(house.Door,anchor,Travel.Foot),
                "blocked entry lost its alternate approach");
            int roof=-1;
            for (int i=0;i<house.Capacity;i++)
            {
                var port=house.Port(i);
                var normal=house.Facing(i);
                var along=Vector2.Perpendicular(normal);
                Require(house.Contains(house.PortOrigin(i)) && !house.Faces(i,house.PortOrigin(i)) &&
                    house.Contains(port-normal*.01f) && !house.Contains(port+normal*.01f) &&
                    house.Faces(i,port+normal*.05f) && !house.Faces(i,port-normal*.05f),
                    "blind strip or sight through the wall");
                if (house.IsRoof(i)) roof=i;
                else Require(house.Faces(i,port+(normal+along)*10) && !house.Faces(i,port+normal+along*8),
                    "window did not distinguish an open angle from a solid jamb");
            }
            Require(roof>=0,"missing terrace");
            // Up there he fires from one knee over the parapet and can stand for somebody below it, boards or not.
            float knee=house.PortHeight(roof), stand=house.PortHeight(roof,Stance.Stand);
            house.Fortification=Structure.Fortified;
            Require(house.PortHeight(0) is >1.16f and <1.32f &&
                house.PortHeight(roof)==knee && house.PortHeight(roof,Stance.Stand)==stand &&
                knee==Skirmish.TorsoHeight(true,Stance.Crouch) && knee>house.RoofRim && stand>1.32f,
                "boards blocked the street lookout or lowered the parapet watch");
            var barn=new Structure(1,"Barn","Barn",new Vector2(70,40),0,4,routes);
            Require(barn.PortHeight(0)>1.245f,"barn aim under the sill");
            barn.Fortification=Structure.Fortified;
            Require(barn.PortHeight(0) is >1.48f and <1.64f && barn.PortHeight(barn.Capacity-1)<1.48f,
                "barn aim missed the boarded cut or the unboarded door sash");
            var approach=house.Port(roof)+house.Facing(roof)*20;
            house.Integrity=.6f;
            house.BreakOrigin=house.Doorway;
            Require(!house.DoorRemains,"struck door still shields its entry");
            Require(house.Available(roof) && Enumerable.Range(0,house.Holders.Length).Count(house.Available)==house.Capacity,
                "damage at the front lost the rear roof post or miscounted the surviving places");
            house.BreakOrigin=house.Corner(2);
            Require(house.DoorRemains,"distant break removed an intact door");
            house.Integrity=.2f;
            Require(!house.DoorRemains && !house.Faces(roof,approach) && house.Overhead==house.RoofLevel,
                "unsafe terrace admitted a lookout or exposed the upper floor");
            house.Integrity=1;
            Require(house.Faces(roof,approach),"repaired roof stayed blind");
            house.Integrity=0;
            Require(!house.RoofAccess && house.Overhead==0,"rubble kept its terrace");

            foreach (var model in Houses) Stations(model);

            void Stations(string model)
            {
                var room=new Structure(2,model,model,new Vector2(91,88),31,4,routes);
                var well=Architecture.Stairwell;
                if (room.Plan is { } plan)
                {
                    int windows=2*(plan.frontBays.Length+plan.backBays.Length+2*plan.SideWindows.Length);
                    int total=windows*(plan.upper ? 2 : 1)+(plan.sliding ? 2 : 0)+(plan.terrace ? 4 : 0);
                    Require(room.Capacity==total && total<=32,$"{model}: {room.Capacity} places for {total} openings");
                }
                for (int i=0;i<room.Capacity;i++)
                {
                    var post=room.Post(i);
                    var low=room.Cover(i);
                    var facing=room.Facing(i);
                    var port=room.Port(i);
                    string label=$"{model} post {i}";
                    Require(room.Step(i,room.Steps(i)-1)==post && room.Contains(port-facing*.01f) &&
                        !room.Contains(port+facing*.01f) && room.Faces(i,port+facing*8),label+" missed the opening");
                    var at=room.ToLocal(low);
                    float knee=room.Floor+room.Storey(i)+.52f;
                    Require((low-post).magnitude<.131f && room.Contains(low,-.55f) &&
                        Clear(room.Shell.intact,at,knee) && Clear(room.Shell.damaged,at,knee) &&
                        Clear(room.Shell.rooms,at,knee),label+" crowded the sill or partition");
                    Require(Clear(room.Shell.cover0,at,knee) && Clear(room.Shell.cover1,at,knee),label+" crowded the furniture");
                    for (int j=0;j<room.Capacity;j++)
                    {
                        if (i==j || room.Storey(j)!=room.Storey(i)) continue;
                        Require(Battlefield.DistanceToLine(room.Cover(j),post,low)>.65f &&
                            Battlefield.DistanceToLine(room.Post(j),post,low)>.65f,
                            $"{label} overlapped {j} during a duck or rise");
                        if (room.Plan is { } layout && (layout.frontBays.Length>1 || layout.backBays.Length>1) &&
                            room.HasSill(i) && room.HasSill(j))
                        {
                            var turn=room.Step(i,room.Steps(i)-2);
                            Require(Battlefield.DistanceToLine(room.Cover(j),turn,post)>=Person.Gap &&
                                Battlefield.DistanceToLine(room.Post(j),turn,post)>=Person.Gap,
                                $"{label} walked through {j} on the last step");
                        }
                    }
                    for (int k=1;k<room.Steps(i);k++)
                    {
                        if (room.Rise(i,k)==room.Rise(i,k-1) || !room.TwoStorey) continue;
                        var foot=room.ToLocal(room.Step(i,k-1));
                        var top=room.ToLocal(room.Step(i,k));
                        Require(foot.y>well.yMax && top.y<well.yMin && foot.x>well.xMin && foot.x<well.xMax &&
                            top.x>well.xMin && top.x<well.xMax,label+" bypassed the stairwell");
                    }
                }
            }

            // The lead knee in KneelAim projects 33 cm plus its pad at rest.
            // Check the cutaway against the baked masonry on this floor.
            static bool Clear(float[] boxes,Vector2 at,float height)
            {
                for (int i=0;i<boxes.Length;i+=6)
                {
                    if (height<boxes[i+1] || height>boxes[i+4]) continue;
                    var nearest=new Vector2(Mathf.Clamp(at.x,boxes[i],boxes[i+3]),Mathf.Clamp(at.y,boxes[i+2],boxes[i+5]));
                    if ((at-nearest).sqrMagnitude<.44f*.44f) return false;
                }
                return true;
            }
        }

        // People in a house tell from their stops who goes first. That needs ways that part once and never meet again.
        // How many metres the best way round saves him. In a ruin there is none from one place to another.
        static float PartingWays(Structure house)
        {
            float saved=0;
            for (int a=0;a<house.Capacity;a++)
            for (int b=0;b<house.Capacity;b++)
            {
                int apart=0;
                while (apart<house.Steps(a) && apart<house.Steps(b) && house.Mark(a,apart)==house.Mark(b,apart)) ++apart;
                for (int k=0;k<house.Steps(a);k++)
                    Require(house.IndexOn(b,house.Mark(a,k))==(k<apart ? k : -1) && house.StopAt(house.Mark(a,k)).Ground()==house.Step(a,k),
                        $"{house.Model}: the ways to {a} and {b} meet again at stop {k} of {house.Steps(a)}");
                // Every place in a ruin has its own gap to climb in by, or shares the whole climb with a neighbour.
                // Everybody else uses the one door.
                Require((house.Collapsed ? apart>0 || Clearance(a,b)>.5f : apart>0 && house.Mark(a,0)==0) &&
                    house.Steps(a)+house.Steps(b)+2<=house.LongestCourse,$"{house.Model}: no room to walk from {a} to {b}");
                if (house.Collapsed) continue;
                float back=0;
                for (int k=house.Steps(a)-1;k>=apart;k--) back+=Structure.Between(house.StopAt(house.Mark(a,k)),house.StopAt(house.Mark(a,k-1)));
                for (int k=apart;k<house.Steps(b);k++) back+=Structure.Between(house.StopAt(house.Mark(b,k-1)),house.StopAt(house.Mark(b,k)));
                float way=house.Far(house.Mark(a),house.Mark(b));
                Require(way<=back+.01f,$"{house.Model}: {way} m from {a} to {b}, and {back} back along his own way");
                saved=Mathf.Max(saved,back-way);
            }
            return saved;

            float Clearance(int a,int b)
            {
                float least=float.MaxValue;
                for (int i=1;i<house.Steps(a);i++)
                for (int k=0;k<=8;k++)
                {
                    var at=Vector2.Lerp(house.Step(a,i-1),house.Step(a,i),k/8f);
                    for (int j=1;j<house.Steps(b);j++)
                        least=Mathf.Min(least,Battlefield.DistanceToLine(at,house.Step(b,j-1),house.Step(b,j)));
                }
                return least;
            }
        }

        // The plan of a floor is the floor the men use: nobody walks through a wall that is drawn, everyone at
        // a window has his own opening in front of him, and a wall shot open is open on the plan as well.
        static void Plans()
        {
            var routes=new Routes();
            foreach (var model in new[]{"Bunker","MGNest","Outpost"})
                PartingWays(new Structure(1,model,model,new Vector2(40,60),14,3,routes));
            foreach (var model in Houses)
            {
                var house=new Structure(2,model,model,new Vector2(91,88),31,4,routes);
                float saved=PartingWays(house);
                // From the back rooms to the stairs and across the landing nobody goes round by the front door.
                Require(saved>2 || !house.TwoStorey || model is "Farm" or "Mill",$"{model}: only {saved} m saved by the way round");
                PartingWays(new Structure(3,model,model,new Vector2(91,88),31,4,routes,fallen:true));
                var drawn=new HashSet<int>();
                foreach (var floor in house.Floors)
                {
                    string label=$"{model} floor {floor.Level}";
                    void Open(Vector2 from,Vector2 to,string what)
                    {
                        for (int i=0;i<=40;i++)
                        {
                            var at=Vector2.Lerp(from,to,i/40f);
                            foreach (var wall in floor.Walls)
                                Require(!wall.Contains(at),$"{label}: a wall is drawn across {what} at {at}");
                        }
                    }
                    Require(floor.Walls.Count>=4 && Mathf.Abs(floor.Deck-house.Floor-floor.Level*Structure.Upstairs)<.001f,
                        label+" has no walls or the wrong height");
                    foreach (var spot in floor.Spots)
                    {
                        int post=spot.Post;
                        var port=house.OnPlan(house.Port(post));
                        Require(drawn.Add(post) && house.Level(post)==floor.Level && (house.OnPlan(house.Post(post))-spot.At).magnitude<.001f &&
                            Vector2.Dot(port-spot.At,spot.Facing)>.5f,$"{label} moved or repeated post {post}");
                        Require(spot.Window<0==house.IsRoof(post),$"{label} post {post} lost its window");
                        if (spot.Window<0) continue;
                        var sash=floor.Windows[spot.Window];
                        var across=Vector2.Perpendicular(spot.Facing);
                        float width=Mathf.Abs(sash.width*across.x)+Mathf.Abs(sash.height*across.y);
                        Require(width is >.6f and <3.2f && Mathf.Abs(Vector2.Dot(sash.center-port,across))<.2f &&
                            Mathf.Abs(Vector2.Dot(sash.center-port,spot.Facing))<.3f,$"{label} post {post} stands beside window {sash}");
                        Open(spot.At,port+spot.Facing*.3f,"window "+post);
                    }
                    // Every way from the door or from one place to another.
                    var trodden=new HashSet<(int,int)>();
                    for (int post=0;post<house.Capacity;post++)
                    for (int from=-1;from<house.Capacity;from++)
                    {
                        int at=from<0 ? 0 : house.Mark(from), goal=house.Mark(post);
                        for (int next, steps=0;at!=goal;at=next)
                        {
                            next=house.Next(at,goal);
                            Require(++steps<house.LongestCourse,$"{label}: no way from {from} to {post}");
                            Vector3 a=house.StopAt(at), b=house.StopAt(next);
                            if (a.y==floor.Level*Structure.Upstairs && b.y==a.y && trodden.Add((at,next)))
                                Open(house.OnPlan(a.Ground()),house.OnPlan(b.Ground()),$"the way from {from} to {post}");
                        }
                    }
                    int stairs=(floor.Level>0 ? 1 : 0)+(floor.Level<house.Floors.Length-1 ? 1 : 0);
                    Require(floor.Stairs.Count==stairs && floor.Stairs.TrueForAll(s=>s.To==s.From+1 && s.Steps.width>.6f &&
                        s.Foot.y>s.Steps.yMax && s.Head.y<s.Steps.yMin),label+" shows the wrong stairs");
                    if (floor.Level>0) continue;
                    var sill=new Vector2(0,-house.Half.y+.05f);
                    Open(house.OnPlan(house.Doorway),sill+Vector2.down,"the front door");
                    Require(floor.Doors.Exists(d=>Mathf.Abs(d.center.x)<.1f && Mathf.Abs(d.center.y-sill.y)<.3f),label+" has no front door");
                }
                Require(drawn.Count==house.Capacity && house.Floors.Length==(house.HasTerrace ? 3 : house.TwoStorey ? 2 : 1),
                    model+" left out a post or a floor");
                int hit=house.Capacity-1;
                while (!house.HasSill(hit)) --hit;
                var whole=house.Floors;
                Require(ReferenceEquals(whole,house.Floors),model+" is drawn again without a change");
                var pier=house.Port(hit)+Vector2.Perpendicular(house.Facing(hit))*(house.PortHalfWidth(hit)+.15f);
                var gap=house.OnPlan(pier-house.Facing(hit)*.1f);
                bool Walled() => house.Floors[house.Level(hit)].Walls.Exists(w=>w.Contains(gap));
                bool before=Walled();
                house.StrikeWall(pier.World(house.Foundation+house.Floor+house.Storey(hit)+1.38f),.16f,1);
                Require(before && !Walled() && !ReferenceEquals(whole,house.Floors),model+" hides a hole in its wall");
            }
            var bunker=new Structure(3,"Bunker","Bunker",new Vector2(64,72),37,3,routes);
            Require(bunker.Floors.Length==1 && bunker.Floors[0].Spots.FindAll(s=>s.Window>=0).Count==3 &&
                bunker.Floors[0].Spots.Count==5,"bunker plan lost its slits or its relief");
        }

        static void GarrisonSpacing()
        {
            // The first three guards can spread out, but a full watch needs every window.
            var layout=WatchLayout();
            layout.props=new Vale.Prop[3];
            for (int i=0;i<layout.props.Length;i++)
                layout.props[i]=new Vale.Prop { model="Bakery",x=210+220*i,z=211,size=1,radius=4 };
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,teamCount:3));
            var guards=new List<Person>();
            foreach (var army in game.Armies)
            {
                var house=game.Map.StructureAt(layout.props[MatchRules.IndexOf(army.Side)].Point);
                var corner=house.ToWorld(house.Half-Vector2.one*.01f);
                Require(game.Map.StructureAt(corner,0)==house && !game.Map.Routes.Free(corner,Travel.Foot),
                    "outer bay outside the house or its route footprint");
                var watch=game.StageCheck(army.Side,Role.Line,house.Door).People.ToList();
                watch.AddRange(game.StageCheck(army.Side,Role.Sniper,house.Door).People);
                while (watch.Count<house.Capacity) watch.AddRange(game.StageCheck(army.Side,Role.Line,house.Door).People);
                int tick=0;
                for (int i=0;i<house.Capacity;i++)
                {
                    var p=watch[i];
                    Require(GoIn(game.Map,house,p),army.Faction+" refused entry");
                    // Allow a sidestep out and back past a guard, then braking at the assigned window.
                    float metres=Vector2.Distance(house.Door,house.Doorway)+house.Far(0,house.Mark(p.Post));
                    int ticks=WalkTicks(p,metres);
                    Require(Settle(game.Map,p,ref tick,ticks) && house.Holders[p.Post]==p,
                        $"{army.Faction} missed window {p.Post} after {metres:F1} m in {ticks} ticks");
                    int station=p.Post;
                    p.DuckForGrenade(tick,tick+1);
                    Require(p.Ducked && !p.Exposed,army.Faction+" stayed up during a grenade warning");
                    tick+=2;
                    p.Cover(tick);
                    Require(!p.Ducked && p.Post==station && p.Position==house.Post(station),
                        army.Faction+" left the firing position after taking cover");
                    if (i<3)
                        for (int j=0;j<i;j++)
                            Require((house.Cover(p.Post)-house.Cover(watch[j].Post)).sqrMagnitude>=Battlefield.SlotGapSquared,
                                army.Faction+" shared a corner despite an equally clear empty one");
                    guards.Add(p);
                }
                house.Integrity=house.PendingDamage=.002f;
            }
            game.Tick();
            foreach (var p in guards)
                Require(!p.Inside && p.Post<0 && p.Building==null,"collapse left a guard at a window");
        }

        // Every house a map can have.
        static string[] Houses => new[]{"Farm","Mill","Barn","Hangar"}.Concat(Architecture.Plans.buildings.Select(plan=>plan.name)).ToArray();

        // One of each, in rows on level ground.
        static Battlefield Estate(Vector2 corner,int apart,int row)
        {
            var layout=CheckTerrain.Flat();
            layout.props=Houses.Select((model,i)=>new Vale.Prop { model=model,x=corner.x+apart*(i%row),z=corner.y+apart*(i/row),yaw=31*i,size=1,radius=4 }).ToArray();
            return new Battlefield(layout);
        }

        // One house by itself on level ground.
        static Vale WatchLayout(string model="Printworks",float radius=4,float yaw=0)
        {
            var flat=CheckTerrain.Flat();
            flat.props=new[]{ new Vale.Prop { model=model,x=210,z=211,yaw=yaw,size=1,radius=radius } };
            return flat;
        }

        static (Battlefield map,Structure house) WatchHouse(string model="Printworks",float radius=4)
        {
            var map=new Battlefield(WatchLayout(model,radius));
            return (map,map.Structures.Find(b=>b.Model==model));
        }

        static (Skirmish game,Structure house) WatchGame(string model="Printworks",float radius=4,float yaw=0,int luck=0,
            Faction alder=Faction.Union,Faction thorn=Faction.Frontier)
        {
            // The district keeps farms of its own, so the house is asked for by its place.
            var layout=WatchLayout(model,radius,yaw);
            var game=layout.Duel(alder,thorn,luck);
            return (game,game.Map.StructureAt(layout.props[0].Point));
        }

        // A real town with the opening squads out of the way.
        static Skirmish Town(District district)
        {
            var game=Vale.Load(district).Duel(seed:17);
            game.StageEncounter(0);
            return game;
        }

        static bool GoIn(Battlefield map,Structure house,Person p,int order=1)
        {
            p.Position=p.Previous=house.Door;
            return p.Hold(map,house,order);
        }

        // He walks on to his place, whatever else goes on.
        static bool Settle(Battlefield map,Person p,ref int tick,int ticks)
        {
            for (int i=0;i<ticks && !p.AtPost;i++) p.Step(map,++tick);
            return p.AtPost;
        }

        static Vector2 Outside(Structure house,float metres) => house.Door+(house.Door-house.Center).normalized*metres;

        // The first of a new squad holds the house from one of these places. Without any named, from a window.
        static Person Guard(Skirmish game,Structure house,Predicate<int> meant=null)
        {
            var guard=game.StageCheck(1,Role.Line,house.Door).Leader;
            Assign(game.Map,house,guard,1,meant ?? (i=>!house.IsRoof(i)));
            int tick=game.Ticks-1;
            Require(Settle(game.Map,guard,ref tick,300*Production.TicksPerSecond),house.Model+": the guard is not at his place");
            house.Census();
            Require(house.Side==1,"nobody holds the house");
            return guard;
        }

        // Down one of the two ropes of an aircraft over the house, on to a roof they have to fight for.
        static void Rope(Skirmish game,Structure house,Person p,int side)
        {
            p.TravelWith(house.RopeDrop.middle+side*Structure.RopeSpan*Vector2.Perpendicular(house.RopeDrop.nose),house.RopeDrop.nose);
            Require(p.LandOnRoof(game.Map,game.Ticks,house) && p.Fighting,"nobody came down on the roof");
        }

        static void GrenadeCover(Battlefield map,Person guard,Person visitor,ref int tick)
        {
            int post=guard.Post, burst=tick+Person.DiveTicks;
            var house=guard.Building;
            guard.Acquire(visitor,tick);
            if (house.IsRoof(post)) guard.ThrowUntil=tick+Grenade.Gesture;
            else guard.FireUntil=tick+Person.FireGestureTicks;
            int reload=guard.NextRound=burst+5;
            guard.Cover(tick);
            var before=new Motion(guard,1,tick);
            Require(guard.Exposed && (before.Firing || before.Throwing),"missing exposed action before grenade warning");
            guard.DuckForGrenade(tick,burst-3);
            guard.Team.DirectFire(tick,hold:true);
            guard.DuckForGrenade(tick,burst);
            guard.DuckForGrenade(tick,burst-2);
            var pose=new Motion(guard,1,tick);
            Require(pose.Ducked && !pose.Exposed && !pose.Diving && !pose.Aiming && !pose.Firing && !pose.Throwing &&
                guard.Target==null && guard.NextRound==reload,"grenade warning left a raised shooter or changed the reload");
            guard.NextCheck=burst+10;
            while (tick<burst)
            {
                guard.Step(map,++tick);
                guard.Cover(tick);
                Require(guard.Ducked && !guard.Exposed && !guard.ReadyToFire(tick) && guard.AtPost &&
                    guard.Position==house.Post(post) && guard.Lift==house.Storey(post) && house.Holders[post]==guard &&
                    !new Look(guard,tick).Sees(map,visitor),"peeked, fired or left the post before detonation");
            }
            guard.Cover(++tick);
            Require(guard.NextCheck<=tick+1 && guard.Target==null && !guard.Ducked && guard.GrenadeCoverUntil==0 &&
                guard.Team.HoldFire && new Look(guard,tick).Sees(map,visitor) &&
                guard.TargetScore(visitor,(guard.Aperture-visitor.Aperture).sqrMagnitude,tick)==float.MaxValue,
                "lost hold fire or missed the fresh look after a grenade");
            guard.Team.DirectFire(tick);
        }

        // What a fallen house offers is what its rubble has: every place behind a broken wall that somebody can climb to
        // from the street, and no other.
        internal static void RuinPlaces(Battlefield map,Structure house)
        {
            var stands=house.Shell.stands;
            int open=0;
            for (int i=0;i<stands.Length;i++)
            {
                var way=stands[i].way;
                Vector2 foot=house.ToWorld(new Vector2(way[0],way[1])), up=house.ToWorld(new Vector2(way[3],way[4]));
                var outward=(foot-up).normalized;
                bool reached=false;
                for (int k=0;k<=6 && !reached;k++) reached=map.Routes.Reachable(foot+outward*(.5f*k),map.Yard,Travel.Foot);
                if (reached) ++open;
                Require(house.Available(i)==reached,$"{house.Name}: place {i} in the rubble is {(house.Available(i) ? "open" : "shut")}, its way up is not");
            }
            Require(open>0 && house.Capacity==open,$"{house.Name}: {house.Capacity} places in the ruin, its rubble offers {open} of {stands.Length}");
            for (int i=stands.Length;i<house.Holders.Length;i++)
                Require(!house.Available(i),$"{house.Name}: window {i} outlived its wall");
        }

        static void RuinWatch()
        {
            foreach (var model in Houses)
            {
                var (map,_)=WatchHouse();
                var ruin=new Structure(map.Structures.Count,model,null,new Vector2(250,211),113,4,map.Routes,map.Yard,fallen:true);
                map.Structures.Add(ruin);
                map.Silhouette(ruin);
                Require(ruin.Holdable && ruin.Capacity>=3 && ruin.Capacity==ruin.Shell.stands.Length,$"{model}: {ruin.Capacity} places in the ruin");
                float ground=map.Natural(ruin.Center);
                for (int i=0;i<ruin.Capacity;i++)
                {
                    var facing=ruin.Facing(i);
                    float height=ruin.Storey(i)+ruin.PortHeight(i);
                    var clear=ruin.Post(i)+facing*14;
                    Require(Look.Through(map,ruin,i,clear,height) && !ShotPath.Crosses(map,ruin,clear.World(ground+height),ruin.PortOrigin(i).World(ground+height)),
                        $"{model}: the man at {i} cannot fire over the broken wall");
                    var shin=ruin.Post(i).World(ground+ruin.Storey(i)+.3f);
                    Require(ShotPath.Crosses(map,ruin,(ruin.Post(i)+facing*14).World(ground+.3f),shin),$"{model}: nothing covers the legs of the man at {i}");
                }
                var squad=new Section(0,1,Role.Line,"Rubble",ruin.Door,-1,map,10);
                var guard=squad.People[0];
                Require(GoIn(map,ruin,guard),model+": a place in the ruin was refused");
                int tick=0;
                while (++tick<400 && !guard.AtPost) guard.Step(map,tick);
                Require(guard.AtPost && ruin.Holders[guard.Post]==guard && guard.Position==ruin.Post(guard.Post) && guard.Lift==ruin.Storey(guard.Post),
                    model+": nobody reached a place in the ruin");
                guard.Eject(map,tick);
                Require(!guard.Inside && map.Routes.Reachable(guard.Position,ruin.Door,Travel.Foot),model+": the way out of the ruin ends in the rubble");
            }

            // The house comes down on a squad. They get out, and can go back in to fight from what is left.
            var game=new Skirmish(CheckTerrain.Open());
            var house=game.Structures[0];
            var (men,group)=game.Stage(1,Role.Line,house.Door);
            Require(game.Garrison(group,house),"hold order refused");
            void Until(System.Func<bool> done,string failure)
            {
                Require(game.Wait(done,60),failure);
            }
            Until(() => men.People.All(p => p.AtPost),"the squad never took the house");
            // Something stands in the street where one of the climbs begins.
            var climb=house.Shell.stands[0].way;
            game.Map.Routes.Block(house.ToWorld(new Vector2(climb[0],climb[1])),3.6f,Travel.Foot);
            house.PendingDamage=1;
            Until(() => house.Collapsed,"the house did not fall");
            RuinPlaces(game.Map,house);
            Require(!house.Available(0),"a place in the ruin stayed open with its way up blocked");
            Require(house.Inside==0 && men.People.All(p => !p.Inside),"somebody stayed inside a house that fell");
            int able=men.People.Count(p => p.Mobile);
            if (able==0) return;
            Require(game.Garrison(group,house),"the ruin refused a squad");
            int places=Mathf.Min(house.Capacity,men.People.Count(p => p.Mobile));
            Until(() => house.Inside>=places && house.Holders.Count(p => p!=null && p.AtPost)>=places,$"{house.Inside} of {places} men took up places in the ruin");

            // It can also fall while men on their way out have just been told to stay after all, and mean to turn round outside.
            void CalledBack()
            {
                game=new Skirmish(CheckTerrain.Open());
                house=game.Structures[0];
                men=game.StageCheck(1,Role.Line,house.Door);
                group=game.Groups[men.Id];
                Require(game.Garrison(group,house),"hold order refused");
                Until(() => men.People.All(p => p.AtPost),"the squad never took the house");
                game.Move(group,house.Door+Vector2.down*40);
                Until(() => men.People.Any(p => !p.AtPost),"nobody left the house");
                game.AdvanceTicks(10);
                Require(game.Garrison(group,house),"the order to stay was refused");
            }
            bool Turning() => men.People.Any(p => p.GoingOut && p.LastOrder==men.LastOrder);
            // Once to see how long they take over it, then again for moments all along it.
            CalledBack();
            int from=game.Ticks,to;
            Until(Turning,"nobody was turning round");
            from=game.Ticks-from;
            for (to=from;Turning();to++) game.Tick();
            for (int k=0;k<9;k++)
            {
                CalledBack();
                int wait=from+(to-from)*k/9;
                game.AdvanceTicks(wait);
                Require(Turning(),$"nobody was turning round after {wait} steps");
                house.Integrity=.01f;
                house.PendingDamage=1;
                Until(() => house.Collapsed,"the house did not fall");
                Require(men.People.All(p => p.Building==null),$"{wait}: somebody still had a room in a house that has just fallen");
                game.AdvanceTicks(100);
            }
        }

        static void CheckCourses(Battlefield map,Structure house)
        {
            var index=new Dictionary<float[],ShotPath.Course[]>(map.Courses);
            Require(index[house.Shell.intact][0].Skip>0,"missing masonry tree");
            Battlefield.SightHint last=default,moving=default;
            void Compare(Vector3 a,Vector3 b)
            {
                bool clear=map.ClearViewAt(a.Ground(),a.y,b.Ground(),b.y);
                Require(map.ClearGroundSight(a.Ground(),a.y,0,b.Ground(),b.y,0,ref last)==clear &&
                    map.ClearGroundSight(b.Ground(),b.y,0,a.Ground(),a.y,0,ref moving,moving:true)==clear,
                    $"previous wall changed sight from {a} to {b} at stage {house.Stage}");
                int panel=0,flatPanel=0;
                bool blocked=ShotPath.Crosses(map,house,a,b,ref panel);
                var hit=ShotPath.First(map,a,b);
                map.Courses.Clear();
                bool flat=ShotPath.Crosses(map,house,a,b,ref flatPanel);
                var other=ShotPath.First(map,a,b);
                foreach (var entry in index) map.Courses.Add(entry.Key,entry.Value);
                Require(blocked==flat && panel==flatPanel && hit.Wall==other.Wall && hit.Time==other.Time &&
                    hit.Point.Equals(other.Point) && hit.Normal.Equals(other.Normal) && hit.Material==other.Material,
                    $"indexed wall changed the first contact from {a} to {b} at stage {house.Stage}");
            }

            foreach (var (health,fort) in new[]{(1f,0),(1f,Structure.Fortified),(.49f,0),(0f,0),(1f,0)})
            {
                house.Integrity=health;
                house.Fortification=fort;
                for (int i=-8;i<=8;i++)
                {
                    var a=house.ToWorld(new Vector2(i*.55f,-8)).World(1.45f);
                    var b=house.ToWorld(new Vector2(i*.55f,8)).World(i%2==0 ? 1.45f : 5);
                    Compare(a,b);
                    Compare(b,a);
                }
            }
        }

        static void SteepAngles()
        {
            var (map,house)=WatchHouse();
            // Walkers cannot shoot indoors. Trace the same low miss from both ends of
            // the corridor and flight, including the open space above a lower stair.
            var well=Architecture.Stairwell;
            float deck=map.SightBase(house.Center,house)+house.Floor;
            void Across(Vector2 middle,Vector2 axis,float rise)
            {
                var feet=house.ToWorld(middle);
                foreach (int side in new[]{-1,1})
                {
                    var at=house.ToWorld(middle+axis*(side*.8f));
                    float floor=deck+rise;
                    float drop=rise>0 ? side*.8f*Structure.Upstairs/well.height : 0;
                    float chest=Skirmish.TorsoHeight(true,Stance.Crouch);
                    var from=at.World(floor-drop+chest);
                    Require(ShotPath.First(map,from,feet.World(floor+chest)).Passed,"the test bore was obstructed");
                    var forward=(feet-at).normalized;
                    var mark=Skirmish.ContactMiss(forward,feet,floor,new(0,.2f));
                    var hit=ShotPath.First(map,from,from+(mark-from)*4);
                    Require(hit.Wall==house && Mathf.Abs(Vector2.Dot(hit.Point.Ground()-feet,forward))<Skirmish.BodyGap*.5f &&
                        hit.Point.y<from.y,"a close miss crossed the opposite end of the hall or stairs");
                }
            }
            Across(new(0,-1.8f),Vector2.right,0);
            Across(well.center,Vector2.up,Structure.Upstairs*.5f);
            CheckCourses(map,house);
            int revision=map.SightRevision;
            house.Integrity=.9f;
            Require(map.SightRevision==revision,"surface damage changed a sight line");
            house.Integrity=.6f;
            Require(map.SightRevision!=revision,"damage left the old shell in sight");
            revision=map.SightRevision;
            house.Integrity=1;
            Require(map.SightRevision!=revision,"repair left a breach in sight");
            revision=map.SightRevision;
            house.Fortification=1;
            Require(map.SightRevision!=revision,"sandbags left bare windows in sight");
            house.Fortification=0;
            var guard=new Section(0,1,Role.Sniper,"Roof",house.Door,-1,map,10).Leader;
            Require(GoIn(map,house,guard),"roof order refused");
            int tick=0;
            while (++tick<500 && !guard.AtPost) guard.Step(map,tick);
            Require(guard.AtPost && house.IsRoof(guard.Post),"missing parapet lookout");
            var normal=house.Facing(guard.Post);
            int lower=0;
            while (lower<house.Capacity && (house.Facing(lower)!=normal || house.Storey(lower)>0)) ++lower;
            Require(lower<house.Capacity,"missing lower window");
            var near=house.Port(lower)+normal*2;
            var far=house.Port(lower)+normal*30;
            var visitor=new Section(1,-1,Role.Line,"Visitor",far,-1,map,30).Leader;
            visitor.Position=far;
            Require(new Look(guard,tick).Sees(map,visitor),"roof missed a clear lane");
            GrenadeCover(map,guard,visitor,ref tick);
            guard.Acquire(visitor,tick);
            visitor.Position=near;
            guard.Track(map,++tick);
            Require(guard.Target==null && !new Look(visitor,tick,true).Sees(map,guard) &&
                !Look.Through(map,house,guard.Post,near,1.59f,planning:.5f),"looked through the parapet");
            int better=house.Response(guard,map,(near,new Sighting(visitor,0,"Watch")));
            Require(better>=0 && house.Storey(better)==0 && Look.Through(map,house,better,near,1.59f),
                "missed a lower angle below the parapet");

            var tank=house.Port(guard.Post)+normal*2.85f;
            float body=Skirmish.BodyHeight(map,tank,false,Stance.Stand);
            var start=house.PortOrigin(guard.Post).World(map.Natural(house.Center)+guard.FloorHeight+house.PortHeight(guard.Post,Stance.Stand));
            var end=tank.World(map.Elevation(tank)+body);
            Require(!ShotPath.Crosses(map,house,start,end,true) &&
                !Look.Through(map,house,guard.Post,tank,body,launch:(Role.Tank,-normal)) &&
                Look.Through(map,house,guard.Post,far,body,launch:(Role.Tank,-normal)),"used a launch arc as a sight line");
            for (int level=1;level<=Structure.Fortified;level++)
            {
                house.Fortification=level;
                Require(Look.Through(map,house,lower,far,1.59f) &&
                    !Look.Through(map,house,lower,house.Port(lower)+normal*.15f,.37f),
                    "fortification blocked a clear view or exposed a prone passer under the sill");
            }
            Require(Look.Through(map,house,lower,far,body) &&
                !Look.Through(map,house,lower,far,body,launch:(Role.Tank,-normal)),"launcher ignored the upper board");
            map.AddSmoke(Vector2.Lerp(house.Port(lower),far,.5f).World(0),tick);
            map.AdvanceSmoke(tick+70);
            Require(!Look.Through(map,house,lower,far,1.59f) &&
                Look.Through(map,house,lower,far,1.59f,planning:.5f),"smoke confused personal and planning sight");
            map.AdvanceSmoke(tick+SmokeCloud.Lifetime);
            Require(Look.Through(map,house,lower,far,1.59f),"cleared smoke left the slot blind");
            var planning=new Battlefield(map.Layout);
            Require(Look.Through(planning,house,lower,far,1.59f,planning:1.5f) &&
                !Look.Through(planning,house,lower,near,.37f,planning:1.5f),
                "public map hid a matching opening or ignored the boards");

            var nest=new Structure(map.Structures.Count,"MGNest","Pit",new Vector2(210,240),0,2,map.Routes,map.Yard);
            map.Structures.Add(nest);
            var crew=new Section(2,1,Role.Line,"Gunners",nest.Door,-1,map,50).People;
            crew[0].Position=crew[0].Previous=nest.Door;
            var flank=crew[1];
            flank.Position=flank.Previous=nest.Door;
            Require(crew[0].Hold(map,nest,1) && flank.Hold(map,nest,1),"pit entry refused");
            Require(Settle(map,flank,ref tick,160) && flank.Post==1,"missing flank gunner");
            visitor.Stance=Stance.Prone;
            visitor.Position=flank.Aperture+Vector2.up*4;
            Require(new Look(flank,tick).Sees(map,visitor),"pit blocked a clear approach");
            flank.Acquire(visitor,tick);
            // The inner return of the horseshoe screens a low visitor beside the flank.
            visitor.Position=nest.ToWorld(new Vector2(-nest.Half.x-.02f,-.15f));
            flank.Track(map,++tick);
            Require(flank.Target==null && !new Look(visitor,tick,true).Sees(map,flank) &&
                !Look.Through(map,nest,flank.Post,visitor.Position,.37f,planning:.5f),
                "gunner tracked a low approach through the bags");
            visitor.Stance=Stance.Stand;
            Require(new Look(flank,tick).Sees(map,visitor) && new Look(visitor,tick,true).Sees(map,flank),
                "standing above the bags did not restore sight");

            // Keep the same oblique approach outside the full-width return.
            visitor.Position=nest.ToWorld(new Vector2(-2.5f,-.5f));
            flank.Acquire(visitor,tick);
            visitor.Stance=Stance.Prone;
            flank.Track(map,++tick);
            Require(flank.Target==null && flank.Seen?.Key==visitor.Key &&
                new Look(flank,tick).Spot(map,visitor,visitor.Aperture,out bool blocked) && blocked &&
                new Look(flank,tick,true).Sees(map,visitor) && new Look(visitor,tick).Sees(map,flank),
                "flank gunner fired through the front bags or lost the visible approach");
            bool Planned(bool gun) => Look.Through(map,nest,flank.Post,visitor.Position,
                Skirmish.BodyHeight(map,visitor.Position,true,visitor.Stance),planning:.5f,fixedGun:gun);
            Require(Planned(false) && !Planned(true),"reported nest used the guard's angle for its barrel");
            visitor.Stance=Stance.Stand;
            Require(Planned(true) && new Look(flank,tick).Sees(map,visitor),"fixed gun stayed blocked above the rim");
        }

        static void DirectedWatch()
        {
            var (map,house)=WatchHouse();
            var team=new Section(0,1,Role.Line,"Watch",house.Door,-1,map,10);
            int tick=0;
            void Enter(Person member)
            {
                Require(GoIn(map,house,member),"rifle post refused");
                Require(Settle(map,member,ref tick,400) && member.Target==null,"rifleman stalled or acquired from an order");
            }
            var p=team.Leader;
            Enter(p);
            int old=p.Post;
            var normal=house.Facing(old);
            var near=p.Aperture+normal*40;
            int Choose(Vector2 at,bool directed=true)
            {
                var report=new Sighting(90,tick,"Spotter",at,-normal,Role.Line);
                team.ForcedTarget=directed ? report : null;
                return house.Response(p,map,(at,report));
            }
            for (int i=1;i<=2;i++)
            {
                Require(Choose(near)<0,"left a clear firing position");
                Enter(team.People[i]);
                Require(house.Faces(team.People[i].Post,near),"another rifleman's view cancelled the order");
            }
            var along=Vector2.Perpendicular(normal);
            if (Vector2.Dot(along,p.Aperture-house.Center)>0) along=-along;
            var edge=p.Aperture+(normal*74+along*31).normalized*(p.Range+.2f);
            Require(Choose(near+normal*60)<0,"pointless move");
            // Without the order he goes as well: two others watch his side, and from here his rifle does not reach.
            int nearer=Choose(edge,false);
            Require(nearer>=0 && (edge-p.Aperture).sqrMagnitude>p.RangeSquared && (edge-house.Window(nearer)).sqrMagnitude<=p.RangeSquared,
                "a rifleman to spare stayed out of range");
            map.AddSmoke(Vector2.Lerp(p.Aperture,edge,.9f).World(0),tick);
            map.AdvanceSmoke(tick+70);
            Require(Choose(edge)<0,"directed fire ignored smoke");
            map.AdvanceSmoke(tick+SmokeCloud.Lifetime);
            int closer=Choose(edge);
            Require((edge-p.Aperture).sqrMagnitude>p.RangeSquared && closer>=0 && house.Holders[closer]==null &&
                (edge-house.Window(closer)).sqrMagnitude<=p.RangeSquared,"covered target prevented an in-range rifle shot");
            p.Wound(false,tick);
            p.Step(map,++tick);
            Require(p.Health==Condition.Injured && p.Relief==closer && house.Holders[old]==p && !p.CanShoot,
                "injured rifleman ignored the order, lost the claim or fired while moving");
            team.DirectFire(tick,hold:true);
            for (int i=0;i<100 && p.Post==old;i++) p.Step(map,++tick);
            house.Census();
            Require(house.Inside==3 && house.Side==team.Side && p.Post==closer && !p.AtPost && !p.CanShoot &&
                house.Holders[old]==null && house.Holders[closer]==p,"hold fire broke the window handoff");
            team.DirectFire(tick);
            Require(Settle(map,p,ref tick,300) && p.Post==closer && p.NextCheck==tick+1 && p.Target==null && Choose(edge)<0,
                "moved again or acquired a target from the order alone");
        }

        static void SillReaction()
        {
            var (game,block)=WatchGame("Slab",10);
            var map=game.Map;
            var team=game.StageCheck(1,Role.Line,block.Door);
            var p=team.Leader;
            Require(GoIn(map,block,p,team.LastOrder),"apartment entry");
            int tick=0;
            for (;!p.AtPost && tick<400;) p.Step(map,++tick);
            Require(p.AtPost && block.HasSill(p.Post),"no apartment watch");
            int old=p.Post;
            var front=block.Facing(old);
            tick+=60;
            p.Suppress(p.Aperture+front*36,.42f,tick);
            p.Cover(tick);
            Require(p.Ducked && !p.Exposed && !p.Pinned,"miss did not interrupt the exposed watch");
            p.Step(map,++tick);
            int next=p.Relief;
            Require(next>=0 && block.Storey(next)==block.Storey(old) && block.Holders[old]==p &&
                block.Holders[next]==null && !p.CanShoot && !p.HasNews(tick),"no safe change of window after a near miss");
            // The other street becomes dangerous while the guard is in the hall.
            var back=block.Center-front*36;
            for (int i=0;i<400 && !p.AtPost;i++)
            {
                if (i%20==0) p.Hear(new Sighting(91,tick,"Rear",back,front,Role.Line));
                var at=p.Position;
                p.Step(map,++tick);
                p.Cover(tick);
                Require((p.Position-at).sqrMagnitude<.04f && p.Target==null && block.Holders[p.Post]==p,
                    "guard jumped, dropped a post or fired from hearsay");
            }
            Require(p.AtPost && p.Post!=old && block.Holders[old]==null && block.Faces(p.Post,back) &&
                block.Storey(p.Post)==block.Storey(old),"guard ignored a new approach in the hall");

            int struck=p.Post;
            team.DirectFire(tick,hold:true);
            block.StrikeWall(block.Port(struck).World(block.Foundation+block.Floor+block.Storey(struck)+1.38f),.16f,tick);
            Require(!block.Available(struck),"the destroyed sill remained a usable post");
            p.LosePost(map,++tick);
            int refuge=p.Relief;
            Require(refuge>=0 && block.Storey(refuge)==block.Storey(struck),"no same-floor refuge after a breach");
            for (int i=0;i<400 && !p.AtPost;i++)
            {
                if (p.Post==struck) p.LosePost(map,tick);
                var at=p.Position;
                p.Step(map,++tick);
                Require(p.Inside && (p.Position-at).sqrMagnitude<.04f,
                    "breach sent a fit guard outside or skipped the hall");
            }
            Require(p.AtPost && p.Post==refuge && block.Holders[struck]==null && team.HoldFire,
                "lost the replacement window or forgot Hold Fire");
        }

        // A burst that lies on his window keeps him down for as long as it lasts. He makes off below the sill, pinned or
        // not, and doesn't come up there again while the gun still waits for him.
        static void StruckWindow()
        {
            var (game,block)=WatchGame("Slab",10);
            var map=game.Map;
            var p=game.StageCheck(1,Role.Line,block.Door).Leader;
            Require(GoIn(map,block,p,p.Team.LastOrder),"struck window entry");
            int tick=0;
            for (;!p.AtPost && tick<400;) p.Step(map,++tick);
            Require(p.AtPost && block.HasSill(p.Post),"no struck window watch");
            int old=p.Post;
            var gun=p.Aperture+block.Facing(old)*36;
            tick+=60;
            p.Strain=1;
            bool pinned=false;
            int left=tick;
            for (;tick<left+600 && (p.Post==old || !p.AtPost);)
            {
                if (p.AtPost && (tick-left)%6==0) p.Suppress(gun,1,tick);
                p.Cover(tick);
                Require(!p.AtPost || p.Ducked,"rose at a window that was still being struck");
                pinned|=p.Pinned;
                p.Step(map,++tick);
            }
            Require(pinned && p.AtPost && p.Post!=old,$"a man stayed at the struck window {old}: {p.Post}, on his way to {p.Relief}, was pinned {pinned}, down {p.Ducked}, after {tick-left}, {Vector2.Distance(p.Position,block.Post(old)):0.0} m from it, there {p.AtPost}");
            Require(block.Response(p,map,(gun,new Sighting(92,tick,"Watch",gun,-block.Facing(old),Role.Line)))!=old,
                "went back to the window the gun still lies on");
        }

        static void TacticalWatch()
        {
            var (game,house)=WatchGame();
            var map=game.Map;
            var team=game.StageCheck(1,Role.Line,house.Door);
            var p=team.Leader;
            int tick=0;
            Require(GoIn(map,house,p,team.LastOrder),"watch refused");
            void Arrive(int post)
            {
                Require(Settle(map,p,ref tick,300) && p.Post==post && p.Position==house.Post(post) && house.Holders[post]==p &&
                    p.Relief<0 && p.Target==null,"watch lost its claim or acquired a target from a report");
            }
            int old=p.Post;
            Arrive(old);
            var normal=house.Facing(old);
            var along=Vector2.Perpendicular(normal);
            if (Vector2.Dot(along,p.Aperture-house.Center)>0) along=-along;
            var edge=p.Aperture+(normal*74+along*31).normalized*(p.Range+.2f);
            int Shift()
            {
                tick+=60;
                p.Hear(new Sighting(90,tick,"Spotter",edge,-normal,Role.Line));
                p.Step(map,++tick);
                int next=p.Relief;
                Require(next>=0 && house.Holders[next]==null && house.Holders[old]==p && !p.CanShoot &&
                    house.Storey(next)==house.Storey(old) && (edge-house.Window(old)).sqrMagnitude>p.RangeSquared &&
                    (edge-house.Window(next)).sqrMagnitude<=p.RangeSquared,"missed a reachable shot on the same floor");
                p.Step(map,++tick);
                return next;
            }
            Shift();
            p.Strain=.9f;
            p.Step(map,++tick);
            Require(p.Pinned && p.Relief<0,"pinned guard retained a second window");
            p.Strain=0;
            Arrive(old);
            Shift();
            var group=game.Groups[team.Id];
            uint reserved=p.ReactionFingerprint(tick);
            Require(game.SetPosture(group,Stance.Prone) && p.Relief<0 && p.ReactionFingerprint(tick)!=reserved,
                "stance order left a reservation or failed to update the shared state");
            Arrive(old);
            Require(game.SetPosture(group,null),"stance release refused");
            Shift();
            Require(game.Garrison(group,house) && p.Relief>=0 && group.Issued>team.LastOrder,
                "an undelivered order interrupted the watch");
            game.RadioFor(team.Side).Advance(tick);
            Require(team.LastOrder==group.Issued && p.Relief<0,"superseded watch survived order receipt");
            Arrive(old);
            int next=Shift();
            Arrive(next);
            Require(house.Holders[old]==null,"old window remained reserved");

            var back=p.Aperture+(normal*74-along*31).normalized*(p.Range+.2f);
            int Response(Vector2 point) => house.Response(p,map,(point,new Sighting(0,0,"Watch",point,-normal,team.Stats)));
            Require(Response(back)==old,"shorter return to the original window missed");
            map.BlockSite(Vector2.Lerp(house.Port(old),back,.05f),.2f,2);
            int upper=Response(back);
            Require(upper>=0 && house.Storey(upper)>0 && (back-house.Window(upper)).sqrMagnitude<=p.RangeSquared,
                "blocked ground window hid a shot upstairs");

            var rear=team.People[1];
            rear.Position=rear.Previous=house.Door;
            var street=house.Center-normal*30;
            rear.Hear(new Sighting(91,tick,"Rear",street,normal,Role.Line));
            Require(rear.Hold(map,house,team.LastOrder),"rear watch refused");
            Require(Settle(map,rear,ref tick,300) && house.Faces(rear.Post,street) && !house.Faces(p.Post,street) && Response(street)<0,
                "sole front guard abandoned a lane already covered at the rear");

            var contact=game.StageCheck(-1,Role.Line,edge).Leader;
            team.People[1].Strain=.5f;
            var before=Skirmish.LanHash.Start;
            before.Member(p,tick);
            Require(p.ShouldSuppress(contact,tick) && p.ShouldSuppress(contact,tick),"unstable covering decision");
            var after=Skirmish.LanHash.Start;
            after.Member(p,tick);
            Require(before.Value==after.Value,"checking suppression changed the volunteer");
        }

        // One of the other side has come to the door of a held house, with the order to take it.
        internal static Person Visit(Battlefield map,Structure house,Person p)
        {
            p.Team.Garrison=house;
            p.Team.Accepted=new OrderDetails { Kind=Intent.Garrison,Building=house.Id };
            p.Team.LastOrder=p.Team.LastReceived=1;
            Require(GoIn(map,house,p),"door approach refused");
            return p;
        }

        // Sends him to one of these places: the others are spoken for while he chooses.
        static void Assign(Battlefield map,Structure house,Person p,int order,Predicate<int> meant)
        {
            var others=new Section(80,p.Team.Side,Role.Line,"Others",map.Yard,-1,map,800).Leader;
            for (int i=0;i<house.Holders.Length;i++) if (!meant(i)) house.Holders[i]??=others;
            Require(p.Hold(map,house,order) && p.Post>=0 && meant(p.Post),"missing place in "+house.Model);
            for (int i=0;i<house.Holders.Length;i++) house.Release(others,i);
        }

        static void StackedWindows()
        {
            var layout=WatchLayout();
            var across=layout.props[0];
            across.z-=8+2*Architecture.Find(across.model).z;
            layout.props=new[]{layout.props[0],across};
            var map=new Battlefield(layout);
            var home=map.StructureAt(layout.props[0].Point);
            var away=map.StructureAt(across.Point);
            home.Fortification=away.Fortification=Structure.Fortified;
            int tick=0;
            // One above the other, across the street from the other pair.
            (Person low,Person high) Staff(Structure house,int side,Structure street)
            {
                var team=new Section(0,side,Role.Line,"Watch",house.Door,-1,map,side>0 ? 10 : 30);
                var (low,high)=(team.People[0],team.People[1]);
                foreach (var member in new[]{low,high})
                {
                    member.Position=member.Previous=house.Door;
                    Assign(map,house,member,1,i=>member==low ? house.Level(i)==0 && house.Faces(i,street.Center) :
                        house.Level(i)==1 && house.Post(i)==low.Position);
                    Require(Settle(map,member,ref tick,400),"missing street lookout");
                }
                return (low,high);
            }
            var own=Staff(home,1,away);
            var enemy=Staff(away,-1,home);
            var p=own.low;
            var down=new Look(p,tick);
            Require(enemy.low.Position==enemy.high.Position && down.Sees(map,enemy.low) && !down.Sees(map,enemy.high) &&
                new Look(own.high,tick).Sees(map,enemy.high),"street slits did not separate the two floors");
            int lower=enemy.low.Post;
            var beforeExit=new PersonReport(enemy.low,tick);
            enemy.low.LeaveRoom(map);
            Require(beforeExit.Post==lower && new PersonReport(enemy.low,tick).Post<0 &&
                new PersonReport(enemy.high,tick).Post==enemy.high.Post && enemy.high.Post!=lower,
                "roll call confused two floors or reported a departing watch");
            for (int i=0;i<200 && enemy.low.Inside;i++) enemy.low.Step(map,++tick);
            own.high.See(enemy.high,tick);
            var upper=own.high.Seen.Value;
            Require(away.Holders[lower]==null && upper.Post==enemy.high.Post,"missing witnessed floor or vacant downstairs");
            p.Team.DirectFire(tick,upper);
            int Choose(Person guard,Sighting s) => home.Response(guard,map,(s.Position,s));
            var unknown=new Sighting(upper.Key,tick,"Street",upper.Position,upper.Facing,upper.Shape);
            Require(Choose(own.high,upper)<0 && unknown.Post<0 && Choose(p,unknown)<0 && Choose(own.high,unknown)<0,
                "lost a clear angle or rejected a position-only report");
            p.Step(map,++tick);
            Require(p.Relief>=0 && home.Storey(p.Relief)==Structure.Upstairs && p.Target==null,
                "an empty downstairs window hid the marked upstairs contact");
            Require(Settle(map,p,ref tick,400) && p.Lift==Structure.Upstairs && p.Target==null && new Look(p,tick).Sees(map,enemy.high),
                "failed to gain a real view from a second upstairs window");
        }

        static void EntryWindows()
        {
            void Check(Role role,bool escortFirst,bool late=false)
            {
                var (map,house)=WatchHouse("Barn");
                var team=new Section(0,escortFirst ? 1 : -1,role,"Entry",house.Door,-1,map,10);
                var shooter=team.People[0];
                var escort=team.People[1];
                foreach (var member in new[]{escort,shooter})
                    Require(GoIn(map,house,member),"mixed team reservation refused");
                // Along the barn wall only the first sash can see that far and hit it.
                int angle=escort.Post, blind=shooter.Post, tick=100;
                var normal=house.Facing(angle);
                float reach=Mathf.Min(shooter.Range,shooter.Instrument(house).Clear);
                var point=house.Window(angle)+normal*(reach-.01f);
                Require(!house.Faces(blind,point),"missing blind reservation");
                void Report()
                {
                    var contact=new Sighting(90,tick,"Road",point,-normal,shooter.Launcher ? Role.IFV : Role.Line);
                    if (shooter.Launcher) team.DirectFire(tick,contact);
                    else shooter.Hear(contact);
                }
                var first=escortFirst ? escort : shooter;
                var second=escortFirst ? shooter : escort;
                if (!late) Report();
                for (int i=0;i<20 && !first.Inside;i++) first.Step(map,++tick);
                Require(first.Inside && !second.Inside && second.Position==house.Door &&
                    house.Holders[first.Post]==first && house.Holders[second.Post]==second &&
                    shooter.Post==(late ? blind : angle) && escort.Post==(late ? angle : blind),
                    "wrong outside handoff or a lost reservation");
                if (late) Report();
                for (int i=0;i<300 && (!first.AtPost || !second.AtPost);i++)
                {
                    first.Step(map,++tick);
                    second.Step(map,tick);
                }
                house.Census();
                Require(house.Inside==2 && first.AtPost && second.AtPost && shooter.Target==null &&
                    house.Holders[angle]==(late ? escort : shooter) && house.Holders[blind]==(late ? shooter : escort),
                    "displaced an indoor guard, fired on a report or lost the entry route");
            }
            Check(Role.AntiArmor,true);
            Check(Role.Sniper,false);
            Check(Role.AntiArmor,true,late:true);
        }

        static void LauncherWatch()
        {
            var (game,house)=WatchGame();
            var map=game.Map;
            var crew=game.StageCheck(1,Role.AntiArmor,house.Door).People;
            // Reserve the first two levels before assigning the launcher.
            foreach (int i in new[]{1,2,0})
                Require(GoIn(map,house,crew[i]),"launcher entry refused");
            var p=crew[0];
            Require(game.AdvanceUntil(450,()=>p.AtPost) && p.Launcher && house.IsRoof(p.Post),"missing terrace launcher");
            var normal=house.Facing(p.Post);
            var near=house.Port(p.Post)+normal*4.5f;
            var tank=game.StageCheck(-1,Role.Tank,near).Leader;
            tank.NextRound=Never;
            tank.Position=tank.Previous=house.Port(p.Post)+normal*2.85f;
            tank.Facing=-normal;
            game.Tick();
            int tick=game.Ticks;
            Require(p.Seen?.Key!=tank.Key && !p.ArmorAlert(tick) && p.Target==null,"hidden center gave an armor warning");

            // Hold the frame between scans so the first warning, a turn
            // during a scan and a turn between scans can be checked separately.
            tank.Position=near;
            tank.Facing=-normal;
            game.Observe(p);
            Require(new Look(p,tick,true).Sees(map,tank) && p.Seen is Sighting first && first.Key==tank.Key &&
                first.Position==near && p.ArmorAlert(tick) && p.Target==null,"first blocked shot lost the sighting");
            tank.Facing=Vector2.Perpendicular(normal);
            game.Observe(p);
            Require(p.Target==tank,"turning the hull did not clear the parapet");
            tank.Facing=-normal;
            game.Observe(p);
            Require(p.Target==null && p.Seen?.Facing==-normal,"current target hid its turn from the scan");
            int broadcast=p.NextBroadcast;
            tank.Position=near+normal*.2f;
            game.Observe(p,local:true);
            Require(p.Target==null && p.Seen?.Position==tank.Position && p.NextBroadcast==broadcast,
                "short scan lost the approach or transmitted a second report");
            tank.Position=near+normal*12;
            game.Observe(p);
            Require(p.Target==tank,"receding hull stayed blocked");
            tank.Position=near;
            p.Track(map,tick);
            Require(p.Target==null && p.Seen?.Position==near && !p.ReadyToFire(tick),
                "tracking fired at a hidden hull or forgot the visible approach");
            tank.Position=near+normal*12;
            p.Step(map,++tick);
            Require(p.Relief>=0 && house.Storey(p.Relief)==0 && p.Target==null,
                "launcher used a live hull instead of the reported approach");
            int limit=tick+WalkTicks(p,house.Far(house.Mark(p.Post),house.Mark(p.Relief))/Person.Stroll);
            while (++tick<limit && !p.AtPost) p.Step(map,tick);
            tank.Position=near;
            Require(p.AtPost && p.Lift==0 && p.Target==null && new Look(p,tick).Sees(map,tank),
                "launcher failed to recover a clear angle downstairs");
        }

        static void WindowLaunch()
        {
            // Only an unguided launcher sees farther from a window than it can shoot.
            var (game,house)=WatchGame(thorn:Faction.FreeTowns);
            // The starting riflemen now reach the entrance during the escort's walk.
            foreach (var team in game.Teams(1)) team.Isolated=true;
            var crew=game.StageCheck(-1,Role.AntiArmor,house.Door).People;
            var escort=crew[2];
            Require(GoIn(game.Map,house,escort),"escort order refused");
            Require(game.AdvanceUntil(200,()=>escort.AtPost) && escort.Lift==0,"escort missed the ground floor");
            var p=crew[0];
            Require(GoIn(game.Map,house,p),"launcher order refused");
            var normal=house.Facing(escort.Post);
            var road=house.Port(escort.Post)+normal*40;
            var ifv=game.StageCheck(1,Role.IFV,road).Leader;
            Silence(ifv); // Its machine gun too: this is about his way and his aim, not about getting up under fire.
            Require(!house.Faces(p.Post,road) && house.Response(p,game.Map,(road+normal*(p.Range-30),new Sighting(ifv,0,"Watch")))<0,
                "launcher abandoned the other wall for a distant IFV already under watch");
            p.Facing=(ifv.Position-p.Position).normalized;
            p.NextCheck=game.Ticks+1;
            Require(game.AdvanceUntil(20,()=>p.Inside) && p.Seen?.Key==ifv.Key && p.Target==null && house.Faces(p.Post,road) &&
                p.Post!=escort.Post,
                $"launcher inside {p.Inside}, saw {p.Seen?.Key}/{ifv.Key}, target {p.Target?.Key}, post {p.Post} escort {escort.Post}, faces road {house.Faces(p.Post,road)}, at {p.Position} health {p.Health}");
            Require(game.AdvanceUntil(WalkTicks(p,Vector2.Distance(house.Door,house.Doorway)+house.Far(0,house.Mark(p.Post))),()=>p.AtPost) && escort.AtPost,"launcher failed to reach its own window");
            // Same wall, just beyond reach from this sash and within reach from the next.
            var along=Vector2.Perpendicular(normal);
            if (Vector2.Dot(along,p.Aperture-house.Center)>0) along=-along;
            var edge=p.Aperture+(normal*69+along*30).normalized*(p.Range+.2f);
            int closer=house.Response(p,game.Map,(edge,new Sighting(ifv,0,"Watch")));
            Require(house.Faces(p.Post,edge) && (edge-p.Aperture).sqrMagnitude>p.RangeSquared &&
                closer>=0 && (edge-house.Window(closer)).sqrMagnitude<=p.RangeSquared,
                "launcher kept a distant view despite an open window in range");
            p.BlastAmmo=p.Team.Reserve=0;
            int arrival=game.Ticks;
            game.AdvanceTicks(16);
            Require(p.Seen is Sighting view && view.Key==ifv.Key && view.At>arrival && p.Target==null && p.FireUntil==0,
                "empty launcher lost sight or aimed without a round");
            p.Team.Reserve=p.Team.Stats.RoundCost;
            game.Distribute(game.Rival);
            Require(p.BlastAmmo==1,"launcher missed the refill");
            // The empty one went on his back. He takes it down again before he aims.
            Require(game.AdvanceUntil(LauncherSpec.UnslingTicks+Person.ScanInterval,()=>p.LauncherInHand),"refilled launcher stayed on his back");
            int loaded=game.Ticks;
            Require(game.AdvanceUntil(Person.ContactInterval,()=>p.Target==ifv),"refilled launcher missed the IFV");
            // A hit on the sill interrupts the kneel. Count only time above cover against the aim budget.
            int exposed=0;
            game.AdvanceUntil(2*p.ATWeapon.SettleTicks+2*Person.RiseTicks,()=>p.FireUntil!=0,()=>
            {
                if (!p.Ducked) ++exposed;
            });
            bool fired=false;
            foreach (var shot in game.Shots)
                fired|=shot.Side==p.Team.Side && shot.Tick==game.Ticks && shot.Weapon==Weapon.Launcher;
            Require(fired && p.AtPost && p.Target==ifv && p.BlastAmmo==0 && p.FireUntil>game.Ticks && game.Ticks-loaded>=p.ATWeapon.SettleTicks &&
                exposed<=2*p.ATWeapon.SettleTicks && p.AimTicks>=p.ATWeapon.SettleTicks,
                "window launcher skipped the kneel or failed to fire after resupply");
        }

        // A team sent after a tank none of them has seen: the man with the missile takes a window that looks on the place it
        // was reported at. The others stay where they are.
        static void HuntingWindow()
        {
            var (game,house)=WatchGame();
            foreach (var other in game.Teams(1).Concat(game.Teams(-1))) other.Isolated=true;
            var team=game.StageCheck(1,Role.AntiArmor,house.Door);
            foreach (var man in team.People) Require(GoIn(game.Map,house,man),"hunters refused the house");
            Require(game.AdvanceUntil(900,()=>Array.TrueForAll(team.People,static p=>p.AtPost)),"hunters missed their windows");
            // Whatever they saw on the way in is old by now.
            game.AdvanceTicks(Sighting.ReportLife);
            var gunner=Array.Find(team.People,static p=>p.Member.CarriesLauncher);
            bool Looks(int post,Vector2 at) => house.SafePost(post) && Look.Through(game.Map,house,post,at,2.24f);
            Vector2? place=null;
            for (int i=0;i<16 && !place.HasValue;i++)
            {
                var at=house.Center+Person.Rotate(Vector2.up,i*22.5f)*60;
                if (!Array.Exists(team.People,p=>Looks(p.Post,at)) &&
                    Enumerable.Range(0,house.Holders.Length).Any(post=>house.Holders[post]==null && Looks(post,at))) place=at;
            }
            Require(place.HasValue,"no side of the house was left unwatched");
            var before=team.People.Select(static p=>p.Post).ToArray();
            game.HoldPosition(team,house,"Hunt armour",quarry:new Sighting(9001,0,"Test",place.Value,Vector2.up,Role.Tank));
            Require(game.AdvanceUntil(900,()=>gunner.AtPost && Looks(gunner.Post,place.Value)),
                $"the launcher stayed at window {gunner.Post} with the reported tank out of its sight");
            for (int i=0;i<team.People.Length;i++)
                Require(team.People[i]==gunner || team.People[i].Post==before[i],"a rifleman went to look at the tank as well");
        }

        static string PassingCarrier()
        {
            int first=-1;
            foreach (int squads in new[]{2,10,30})
            {
                var (game,house)=WatchGame("Farm",thorn:Faction.FreeTowns);
                foreach (var team in game.Teams(1).Concat(game.Teams(-1))) team.Isolated=true;
                var crew=game.StageCheck(-1,Role.AntiArmor,house.Door);
                var gun=crew.Leader;
                crew.DirectFire(game.Ticks,hold:true);
                foreach (var p in crew.People)
                {
                    p.Put(house.Door);
                    Assign(game.Map,house,p,crew.LastOrder,i=>house.HasSill(i) && house.Level(i)==0 &&
                        house.Facing(i)==(p==gun ? Vector2.down : Vector2.up));
                    Require(game.AdvanceUntil(500,()=>p.AtPost),"missing carrier watch");
                }
                int old=gun.Post;
                var loader=gun.Loader;
                int opposite=loader.Post;
                for (int i=2;i<squads;i++)
                    game.StageCheck(-1,Role.Line,new Vector2(400+10*(i%7),400+10*(i/7)));
                var from=house.Center+new Vector2(-15,50);
                var (carrier,unit)=game.Stage(1,Role.IFV,from);
                Silence(carrier.Leader);
                Require(game.Move(unit,from+Vector2.right*70),"passing carrier route refused");
                Require(game.AdvanceUntil(Sighting.ReportLife,()=>gun.Heard is Sighting contact &&
                    contact.Key==carrier.Leader.Key && !contact.ByEar),"no sighting from the opposite window");
                game.AdvanceTicks(10);
                Require(gun.AtPost && gun.Post==old && !house.Faces(old,carrier.Position) && gun.FireUntil==0,
                    "launcher left the blind side on Hold Fire");
                int start=game.Ticks;
                crew.DirectFire(start);
                Require(game.AdvanceUntil(240,()=>gun.FireUntil>game.Ticks,()=>
                {
                    Require(gun.Lift==0 && loader.Lift==0,"took the stairs for a ground-floor shot");
                    Require(gun.AtPost || gun.Target==null && !gun.CanShoot,"tracked the carrier from the hall");
                }) && gun.AtPost && gun.Post==opposite && loader.Post==old && house.Holders[old]==loader &&
                    house.Holders[opposite]==gun && gun.Target==carrier.Leader && carrier.Leader.Velocity.sqrMagnitude>0 &&
                    game.Shots.Any(s=>s.Tick==game.Ticks && s.Side==crew.Side && s.Weapon==Weapon.Launcher),
                    $"no window exchange and shot at the passing carrier with {squads} squads");
                int elapsed=game.Ticks-start;
                if (first<0) first=elapsed;
                Require(first==elapsed,$"{squads} squads changed engagement from {first} to {elapsed} ticks");
            }
            return $"passing carrier engaged in {first} ticks at 2, 10 and 30 squads";
        }

        static void FlankWatch()
        {
            foreach (var role in new[]{Role.Guard,Role.Sniper,Role.Line})
            {
                var (game,house)=WatchGame("Farm");
                var map=game.Map;
                var team=new Section(0,1,role,"Watch",house.Door,-1,map,10);
                var gun=team.Leader;
                int tick=0;
                void Post(Person p,Vector2 side)
                {
                    p.Put(house.Door);
                    Assign(map,house,p,1,i=>house.Level(i)==0 && house.Facing(i)==side);
                    Require(Settle(map,p,ref tick,300),"flank watch missed its post");
                }
                Post(gun,Vector2.down);
                if (role==Role.Guard)
                {
                    Post(team.People[1],Vector2.up);
                    Post(team.People[2],Vector2.up);
                }
                var at=house.Center+Vector2.up*40;
                gun.Hear(new Sighting(90,tick,"Flank",at,Vector2.down,Role.Line));
                gun.See(new Sighting(91,++tick,"Front",house.Center-Vector2.up*40,Vector2.up,Role.Tank));
                gun.Step(map,++tick);
                Require(!gun.AtPost && Settle(map,gun,ref tick,300) && house.Level(gun.Post)==0 &&
                    house.Faces(gun.Post,at) && gun.Target==null,role+" missed the reported flank or fired on hearsay");
            }
        }

        static void WindowFallback()
        {
            var (game,house)=WatchGame();
            game.StageEncounter(0);
            // Leave the other members outside rifle range.
            var post=game.StageCheck(-1,Role.Line,house.Door+Vector2.right*200).Leader;
            post.Team.HoldFire=true;
            Require(GoIn(game.Map,house,post),"window fallback entry refused");
            Require(game.AdvanceUntil(300,()=>post.AtPost) && house.HasSill(post.Post),"fallback needed a window");
            var normal=house.Facing(post.Post);
            var at=post.Aperture+normal*30;
            var watch=game.StageCheck(1,Role.Line,at);
            foreach (var p in watch.People) p.NextRound=Never;
            var rifle=watch.Leader;
            rifle.Facing=-normal;
            game.Tick();
            game.Observe(rifle);
            Require(rifle.Target==post,"rifleman missed the exposed window");
            post.DuckForGrenade(game.Ticks,game.Ticks+6);
            game.Observe(rifle);
            Require(post.Ducked && rifle.Target==post && !rifle.ReadyToFire(game.Ticks),"lost or fired at the lone ducked contact");
            var street=game.StageCheck(-1,Role.Line,at-normal*12+Vector2.Perpendicular(normal)*33);
            street.HoldFire=true;
            game.Tick();
            game.Observe(rifle);
            Require(rifle.Target?.Team==street && post.Ducked,"empty window masked a visible street contact");
            game.AdvanceUntil(40,()=>!post.Ducked);
            game.Observe(rifle);
            Require(!post.Ducked && new Look(rifle,game.Ticks).Sees(game.Map,post),"window never reopened");
            watch.DirectFire(game.Ticks,new Sighting(post,game.Ticks,rifle.ReportName));
            game.Observe(rifle);
            Require(rifle.Target==post,"could not refocus the reopened window");
        }

        // A truck idling on the side nobody watches brings the sentry to a window that faces it.
        // A dead one makes no sound, so he stays where he was put.
        static void EngineOutside()
        {
            EngineAcrossDistrict();
            EngineAtWindow(false);
            EngineAtWindow(true);
            BehindWall(Role.Hauler,false);
            BehindWall(Role.Tank,true);
        }

        static void EngineAcrossDistrict()
        {
            var (game,house)=WatchGame();
            var guard=game.StageCheck(1,Role.Line,house.Door).Leader;
            Require(GoIn(game.Map,house,guard) && game.AdvanceUntil(300,()=>guard.AtPost),"no sentry at the window");
            var tank=game.StageCheck(-1,Role.Tank,game.Map.Size.Center).Leader;
            var engines=new List<Person>{tank};
            foreach (var land in Land.All)
            {
                var air=Laws.Air.For(land);
                foreach (var vehicle in VehicleLibrary.Field)
                {
                    var sound=air.Engine(vehicle);
                    float near=sound.Mix(0,out float open), far=sound.Mix(500,out float muffled);
                    Require(sound.Transmission(1/Person.FootScale)==1 && near==1 && far>0 && far<near && muffled<open,
                        "air did not attenuate "+vehicle.Model+" on "+land.Title);
                }
            }
            bool Heard(Vector2 offset)
            {
                tank.Position=guard.Position+offset;
                tank.Previous=tank.Position-Vector2.right*(tank.Team.Vehicle.Speed*Skirmish.Step);
                Require(game.Map.Size.Inside(tank.Position),"engine outside the district");
                return Laws.HeardEngine(game.Map,guard,game.Ticks,engines)==tank;
            }
            Require(Heard(new Vector2(85,65)) && !Heard(new Vector2(850,650)),
                "sentry missed a nearby tank or heard it across the district");
        }

        static void BehindWall(Role role,bool running)
        {
            var flat=CheckTerrain.Flat();
            flat.props=new[]{new Vale.Prop { model="Landmark",variety="CourtWall",x=210,z=210,size=3,radius=6 }};
            var game=flat.Duel();
            foreach (int side in new[]{1,-1})
                foreach (var t in game.Teams(side)) t.Isolated=true;
            var at=new Vector2(212.5f,206);
            var squad=game.StageCheck(1,Role.Line,at);
            var engine=game.StageCheck(-1,role,at+Vector2.up*8).Leader;
            engine.Position=engine.Previous=at+Vector2.up*8;
            engine.Crew.Disabled=!running;
            foreach (var p in squad.People) p.Position=p.Previous=at+Vector2.right*(p.Slot*.25f);
            var listener=squad.Leader;
            Require(!game.Map.ClearWalls(at.World(1.6f),engine.Position.World(1.1f)) &&
                !new Look(listener,0).Sees(game.Map,engine),"engine needs a solid wall");
            for (int i=0;i<Production.TicksPerSecond;i++)
            {
                foreach (var p in squad.People) p.LastImpact=game.Ticks;
                game.Tick();
            }
            Require(!squad.People.Any(p=>p.HasNews(game.Ticks)),"an impact did not mask the engine");
            game.AdvanceTicks(2*Production.TicksPerSecond);
            Require(squad.People.All(p=>p.Seen==null && p.Target==null),"sound gave sight or a target through a wall");
            if (!running)
            {
                Require(!squad.People.Any(p=>p.Heard.HasValue),"heard a truck with its engine off");
                return;
            }
            Require(!Laws.Hears(engine,game.Ticks,1,Laws.VoiceDb),"a shout carried over the crew's own engine");
            Require(squad.People.Any(p=>p.Heard is Sighting h && h.Key==engine.Key && h.Position!=engine.Position),
                "no estimated engine report behind the wall after the impacts stopped");
            game.Wait(()=>game.Desk(1).Contacts.ContainsKey(engine.Key),8);
            var desk=game.Desk(1);
            Require(desk.Contacts.TryGetValue(engine.Key,out var fix) && fix.ByEar && fix.Shape!=engine.Team.Role &&
                fix.ObservedEquipment==null && fix.Facing==Vector2.zero && fix.Position!=engine.Position &&
                squad.People.Any(p=>p.Heard?.Position==fix.Position),"radio lost the estimate or identified the hidden tank");
            Require(squad.People.All(p=>p.Seen==null && p.Target==null && p.FireUntil==0) &&
                game.DirectFire(new List<Group>{desk.Units[squad.Id]},fix.Key,false,out int accepted,out _)!=null && accepted==0,
                "a heard tank could be fired on through the wall");
            var heard=Skirmish.LanHash.Start;
            heard.Contact(fix);
            var still=Skirmish.LanHash.Start;
            still.Contact(new Sighting(fix.Key,fix.At,fix.Source,fix.Position,fix.Facing,fix.Shape));
            Require(heard.Value!=still.Value,"the network hash mistook an engine for a witnessed vehicle");
            var witness=new Sighting(engine,fix.At,"Lookout");
            desk.Receive(witness,game.Ticks);
            desk.Receive(new Sighting(engine,game.Ticks,"Listener",fix.Position),game.Ticks);
            Require(!desk.Contacts[engine.Key].ByEar,"hearing displaced a live sighting");
        }

        static void EngineAtWindow(bool running)
        {
            var (game,house)=WatchGame();
            foreach (var team in game.Teams(1)) team.Isolated=true;
            var p=game.StageCheck(1,Role.Line,house.Door+Vector2.right*(VehicleLibrary.ArmorRange+65)).People[0];
            Require(GoIn(game.Map,house,p),"sentry refused");
            game.AdvanceUntil(300,()=>p.AtPost);
            int post=p.Post, blind=-1;
            Vector2 at=default;
            for (int i=0;i<house.Capacity && blind<0;i++)
            {
                if (!house.HasPort(i)) continue;
                at=house.Port(i)+house.Facing(i)*30;
                if (Look.Through(game.Map,house,i,at,1.6f) && !Look.Through(game.Map,house,post,at,2.24f)) blind=i;
            }
            Require(p.AtPost && blind>=0,"no window on a side out of the sentry's view");
            var truck=game.StageCheck(-1,Role.Hauler,at).Leader;
            truck.Crew.Disabled=!running;
            Require(game.Wait(()=>p.Seen?.Key==truck.Key,12)==running && (running ? p.Post!=post && Look.Through(game.Map,house,p.Post,at,2.24f) :
                p.Post==post && !p.HasNews(game.Ticks)),
                $"engine running {running}: sentry at {p.Post}, was at {post}, truck seen {p.HasNews(game.Ticks)}");
        }

        static void WindowAmbush(bool rear)
        {
            var (game,house)=WatchGame();
            foreach (var team in game.Teams(1)) team.Isolated=true;
            // Keep the escorts out of the tank's arc so only the firing window draws a response.
            var p=game.StageCheck(1,Role.AntiArmor,house.Door+Vector2.right*(VehicleLibrary.ArmorRange+65)).People[0];
            p.Team.Reserve=0;
            p.Position=p.Previous=house.Door;
            // The roof has just been shelled, so he takes a window.
            house.ClearRoof(1);
            Require(p.Hold(game.Map,house,p.Team.LastOrder),"ambush entry refused");
            Require(game.AdvanceUntil(300,()=>p.AtPost) && house.HasSill(p.Post),"ambush needed a real window");
            var outward=house.Facing(p.Post);
            var tank=game.StageCheck(-1,Role.Tank,house.Port(p.Post)+outward*36).Leader;
            tank.Facing=tank.TurretFacing=rear ? outward : -outward;
            // It would find the launching window and keep him pinned. This is about his second tube.
            if (rear) tank.Team.HoldFire=true;
            // The head-on tank is halfway through a reload when it sees the launch.
            if (!rear)
            {
                // All stations come ready together. A loaded coax can end the ambush before the first launch.
                tank.NextRound=game.Ticks+tank.Team.Vehicle.Gun.ReloadTicks/2;
                for (int i=0;i<tank.Stations.Length;i++) tank.Stations[i].Ready=tank.NextRound;
            }
            // A smoke screen would send the operator up to a window that sees over it.
            tank.Crew.SmokeSpent=tank.Team.Vehicle.SmokeBanks;
            int load=p.BlastAmmo;
            Require(game.AdvanceUntil(p.ATWeapon.SettleTicks+30,()=>p.BlastAmmo!=load) && p.BlastAmmo==load-1 && p.Target==tank &&
                p.Exposed && new Look(tank,game.Ticks).Sees(game.Map,p),"the first window launch was missing or invisible");
            if (!rear) tank.Team.DirectFire(game.Ticks,new Sighting(p,game.Ticks,"Window"));
            for (int i=1;i<=60;i++)
            {
                game.Tick();
                if (game.Ticks<p.FireUntil) continue;
                foreach (var shot in game.AllShots)
                    Require(shot.Tick!=game.Ticks || shot.Side!=-1,"tank station fired at the ducked launcher");
                Require(p.AtPost && p.Ducked && !p.Exposed && tank.FireUntil==0 &&
                    !new Look(tank,game.Ticks,true).Sees(game.Map,p),
                    $"window reload at {game.Ticks}, post {p.AtPost}, ducked {p.Ducked}, exposed {p.Exposed}, tank fired until {tank.FireUntil} at {tank.Target?.Key}, launcher {p.Key}");
            }
            Require(p.Loading==Person.Tube.Solo,"the launcher at the window did not reload without his escort");
            int ready=p.FallBackAt+p.ChangeTicks;
            Require(p.NextRound==ready,$"solo reload due at {ready}, scheduled for {p.NextRound}");
            Require(p.Target==null && tank.Target==null && p.BlastAmmo==load-1,
                $"reload retained a live target: launcher at {p.Target?.Name}, {tank.Team.Role} at {tank.Target?.Name} {tank.Target?.Team.Role} {tank.Target?.Team.Side}, {load-p.BlastAmmo} rounds gone");
            var barrel=tank.Position.World(game.Map.Elevation(tank.Position)+Skirmish.BodyHeight(game.Map,tank));
            var low=house.PortOrigin(p.Post).World(game.Map.Natural(house.Center)+Skirmish.BodyHeight(game.Map,p));
            Require(ShotPath.Crosses(game.Map,house,barrel,low),"reload position was visible through the masonry");
            if (rear)
            {
                while (game.Ticks<ready+40 && p.BlastAmmo==load-1) game.Tick();
                Require(game.Ticks>=ready && p.BlastAmmo==load-2 && p.AtPost && p.Exposed && p.Target==tank,
                    "launcher missed its second shot after reacquiring the tank");
                return;
            }
            // Its fire can send him to another window. Once he is up again, whichever gun bears on him answers.
            Require(game.AdvanceUntil(900,()=>game.Ticks>=ready && p.Exposed && !p.Ducked),"the launcher never came back to a window");
            Require(game.AdvanceUntil(40,()=>game.AllShots.Exists(shot=>shot.Tick==game.Ticks && shot.Side==-1 && shot.Shooter==tank.Key)) &&
                tank.Target==p && p.Exposed && !p.Ducked,
                $"a trained tank could not answer the returning launcher: at {tank.Target?.Name}, he is up {p.Exposed}, ducked {p.Ducked}, {game.Ticks-ready} ticks after his reload");
        }

        static void MarkedTransport()
        {
            // The escort has to see a truck that the launcher cannot reach.
            var (game,house)=WatchGame(alder:Faction.FreeTowns);
            foreach (var team in game.Teams(1)) team.Isolated=true;
            var crew=game.StageCheck(1,Role.AntiArmor,house.Door).People;
            var p=crew[0];
            var escort=crew[2];
            // Isolate the designation from the opening squads, radio reports and escort fire.
            foreach (var member in crew)
                if (member!=p) member.NextBroadcast=member.NextRound=Never;
            foreach (var member in new[]{escort,p})
                Require(GoIn(game.Map,house,member),"transport watch refused");
            Require(game.AdvanceUntil(400,()=>p.AtPost && escort.AtPost),"missing transport watch");
            int post=p.Post;
            Person Mark(float distance)
            {
                var at=house.Port(escort.Post)+house.Facing(escort.Post)*distance;
                var truck=game.StageCheck(-1,Role.Hauler,at).Leader;
                game.Tick();
                Require(new Look(escort,game.Ticks).Sees(game.Map,truck) && !house.Faces(post,truck.Position) &&
                    game.DirectFire(new() {game.Groups[p.Team.Id]},truck.Key,false,out _,out _)==null,"missing escort designation");
                return truck;
            }
            Mark(p.Range+10);
            game.AdvanceTicks(22);
            Require(p.AtPost && p.Post==post && p.Target==null,"left the watch for an out-of-range truck");
            var near=Mark(65);
            Require(game.AdvanceUntil(22,()=>!p.AtPost) && p.Relief>=0 && house.Faces(p.Relief,near.Position) &&
                house.Holders[p.Relief]==null && house.Holders[post]==p && p.Target==null && !p.CanShoot,
                "marked truck missed a free window or granted a lock");
            near.Team.Isolated=true;
            Require(game.AdvanceUntil(320,()=>p.AtPost) && p.Post!=post && house.Holders[p.Post]==p && p.Target==null &&
                p.FireUntil==0,"lost the new window or fired on a hidden truck");
            near.Team.Isolated=false;
            Require(game.AdvanceUntil(Person.ContactInterval,()=>p.Target==near),"missed the returning truck");
            int ready=game.Ticks+Laws.SearchTicks(p,near,near.Aperture-p.Aperture,game.Ticks);
            Require(p.AcquiredAt==ready && game.AdvanceUntil(ready-game.Ticks,()=>p.FireUntil!=0) &&
                game.Ticks==ready && p.Target==near && p.FireUntil>game.Ticks,
                "failed to acquire the returning truck from the new window");
        }

        static void ContactWatch(int side)
        {
            var (map,house)=WatchHouse();
            var p=new Section(0,side,Role.Line,"Watch",house.Door,-1,map,10).Leader;
            var point=house.Center+Vector2.right*(side*30);
            var enemy=new Section(1,-side,Role.Line,"Approach",point,-1,map,30).Leader;
            p.Position=p.Previous=house.Door;
            enemy.Position=enemy.Previous=point;
            p.Facing=(point-p.Position).normalized;
            int tick=100;
            void Step()
            {
                p.Previous=p.Position;
                p.Step(map,++tick);
                p.Cover(tick);
                p.Track(map,tick);
            }
            Sighting Report(int at) => new Sighting(enemy.Key,at,"Approach",point,-p.Facing,Role.Line);
            // His window looks out on another side.
            Assign(map,house,p,1,i=>!house.Faces(i,point));
            int initial=p.Post;
            Require(new Look(p,tick).Sees(map,enemy),"missing outside engagement");
            p.Acquire(enemy,tick);
            p.See(Report(tick));
            for (int i=0;i<20 && !p.Inside;i++) Step();
            Require(p.Inside && house.Holders[initial]==null && house.Holders[p.Post]==p &&
                house.Faces(p.Post,point) && p.Target==null && p.HasNews(tick),"lost contact or retained a lock at entry");
            int chosen=p.Post;
            enemy.Position=house.Center-Vector2.right*(side*30);
            for (int i=0;i<220 && !p.AtPost;i++)
            {
                Require(!p.CanShoot && !new Look(p,tick).Sees(map,enemy),"tracked a hidden target in the hall");
                Step();
            }
            Require(p.AtPost && p.Post==chosen && !new Look(p,tick).Sees(map,enemy),"followed a live actor in fog");
            house.Fortification=Structure.Fortified;
            enemy.Position=house.Port(chosen)+house.Facing(chosen)*2;
            enemy.Stance=Stance.Prone;
            Require(!new Look(p,tick,true).Sees(map,enemy) && !new Look(enemy,tick,true).Sees(map,p),
                "camera revealed a prone contact through the boards");
            enemy.Stance=Stance.Stand;
            enemy.Position=point;
            Require(new Look(p,tick,true).Sees(map,enemy) && new Look(enemy,tick,true).Sees(map,p),
                "camera missed the open slit after the contact returned");
            if (side>0) GrenadeCover(map,p,enemy,ref tick);
            house.Fortification=0;
            bool ready=false;
            for (int i=0;i<45 && !ready;i++)
            {
                Step();
                if (!new Look(p,tick).Sees(map,enemy)) continue;
                p.Acquire(enemy,tick);
                p.See(Report(tick));
                ready=p.ReadyToFire(tick);
            }
            Require(ready && Vector2.Dot(p.Facing,p.LookFacing)>.94f,"failed to face and reacquire from cover");

            var normal=house.Facing(chosen);
            map.BlockSite(Vector2.Lerp(house.Port(chosen),point,.2f),.3f,12);
            Step();
            Require(p.Target==null && !p.ReadyToFire(tick),"fired through a newly blocked angle");
            bool walked=false;
            for (int i=0;i<300 && (p.Post==chosen || !p.AtPost);i++)
            {
                p.Hear(Report(tick));
                Step();
                if (p.AtPost) continue;
                walked=true;
                Require(!p.CanShoot && house.Holders[p.Post]==p,"shot in transit or lost the claim");
            }
            for (int i=0;i<24 && p.Ducked;i++) Step();
            Require(walked && p.AtPost && p.Post!=chosen && house.Facing(p.Post)==normal &&
                new Look(p,tick).Sees(map,enemy),"failed to recover at another sash on the same wall");
            int recovered=p.Post;
            for (int i=0;i<45;i++) { p.Hear(Report(tick)); Step(); }
            Require(p.AtPost && p.Post==recovered && p.Target==null,"radio alone fired or moved a useful sentry");
            for (int i=0;i<90;i++) Step();
            p.Hear(new Sighting(enemy.Key,tick-85,"Delayed",house.Door,-normal,Role.Line));
            for (int i=0;i<24;i++) Step();
            Require(!p.HasNews(tick) && p.AtPost && p.Post==recovered,"late relay renewed an expired contact");

            var arrival=new Section(2,side,Role.Sniper,"Relief",house.Door,-1,map,50).Leader;
            Require(GoIn(map,house,arrival) && house.IsRoof(arrival.Post),"missing second watch");
            arrival.Step(map,++tick);
            if (side<0) p.Wound(false,tick);
            p.Strain=.8f;
            p.Cover(tick);
            p.Hear(new Sighting(enemy.Key,tick,"Flank",house.Center-normal*30,normal,Role.Line));
            p.Step(map,++tick);
            Require(p.Ducked && p.AtPost,"pinned lookout left cover");
            p.Strain=0;
            for (int i=0;i<24 && p.AtPost;i++)
            {
                arrival.Step(map,++tick);
                p.Step(map,tick);
            }
            Require(arrival.Inside && !arrival.AtPost && p.Relief>=0 && house.Faces(p.Relief,house.Center-normal*30),
                "a previous duck or unrelated arrival blocked the fresh flank report");
        }

        static void StairOrders()
        {
            var (map,house)=WatchHouse();
            var p=new Section(0,-1,Role.Sniper,"Roof",house.Door,-1,map,10).Leader;
            p.Position=p.Previous=house.Door;
            int tick=0;
            float pace=0;
            void WalkUntil(Func<bool> done)
            {
                for (int i=0;i<400 && !done();i++)
                {
                    p.Previous=p.Position;
                    float lift=p.Lift;
                    p.Step(map,++tick);
                    p.Cover(tick);
                    pace=Mathf.Max(IndoorPace(p),pace-Laws.BrakeStep);
                    float stride=pace*Skirmish.Step+.0001f;
                    Require((p.Position-p.Previous).sqrMagnitude+Mathf.Pow(p.Lift-lift,2)<=stride*stride,
                        "skipped an indoor stride");
                    if (p.AtPost) Require(p.Position==house.Post(p.Post) && p.Lift==house.Storey(p.Post),
                        "claimed arrival before reaching the post");
                    else Require(!p.CanShoot,"fired on the stairs");
                }
                Require(done(),"indoor order stalled");
            }
            Require(p.Hold(map,house,1) && house.IsRoof(p.Post),"missing terrace route");
            int roof=p.Post;
            var visitor=new Section(2,1,Role.Line,"Door",house.Door,-1,map,60).Leader;
            void Challenge()
            {
                Visit(map,house,visitor);
                for (int i=0;i<100 && !house.Contested;i++) visitor.Step(map,++tick);
                bool came=house.Contested;
                house.Review(map,tick);
                Require(house.Contested && !visitor.Inside,$"visitor bypassed the occupied doorway: came {came}, at {house.ToLocal(visitor.Position)}, {visitor.Duty}, post {visitor.Post}, house of {house.Side}");
            }
            WalkUntil(()=>p.Lift>.6f);
            float turn=p.Lift;
            Challenge();
            p.Step(map,++tick);
            Require(!p.Fighting && p.Lift>turn && house.Holders[roof]==p,"a man at the door called the climber off");
            turn=p.Lift;
            Require(p.TakeStand(0,-1),"no way back down to the door");
            int foot=0;
            while (house.Rise(roof,foot+1)==0) ++foot;
            WalkUntil(()=>p.Lift==0 || p.Lift>turn);
            Require(p.Position==house.Step(roof,foot) && p.Lift==0,"climber skipped the foot of the stairs");
            WalkUntil(()=>p.Planted);
            Require(p.Position==house.Doorway && !p.AtPost && p.Post==roof,"climber missed the challenged door");
            p.DuckForGrenade(tick,tick+Person.DiveTicks);
            visitor.LeaveRoom(map);
            house.Review(map,tick);
            Require(!house.Contested && p.Post==roof,"withdrawn challenge lost the climb");
            WalkUntil(()=>p.Position!=house.Doorway);
            Require(!p.Fighting,"went on fighting with nobody left at the door");
            Require(p.Ducked && !new Motion(p,1,tick).Diving,"door warning froze the hall route or started an outdoor dive");
            WalkUntil(()=>p.Lift>p.Building.RoofLevel-.6f);
            var point=house.Port(roof)+house.Facing(roof)*18+Vector2.right*8;
            p.Wound(false,tick);
            p.Hear(new Sighting(40,tick,"Visitor",point,-house.Facing(roof),Role.Line));
            p.ReceiveAid(1);
            WalkUntil(()=>p.AtPost);
            Require(p.WatchingPost && p.Post==roof && p.NextCheck==tick+1,"aid on a flight left a resting lookout");
            int settle=tick+18;
            WalkUntil(()=>tick>=settle);
            Require(p.Target==null && p.HasNews(tick) && Vector2.Dot(p.Facing,(point-p.Aperture).normalized)>.99f,
                "recovered lookout lost the report or acquired through fog");
            var guest=new Section(1,1,Role.Line,"Visitor",point,-1,map,40).Leader;
            guest.Position=point;
            Require(new Look(p,tick).Sees(map,guest),"no roof view");
            Challenge();
            p.Acquire(guest,tick);
            p.FireUntil=tick+Person.FireGestureTicks;
            Require(p.TakeStand(0,-1),"no way down to the door");
            WalkUntil(()=>(p.Position-p.Previous).sqrMagnitude>0);
            for (int i=0;i<2;i++) { p.Previous=p.Position; p.Step(map,++tick); }
            var pose=new Motion(p,1,tick);
            Require(p.Target==null && tick<p.FireUntil && !pose.Aiming && !pose.Firing,"guard carried a shot into the hall");
            visitor.LeaveRoom(map);
            house.Review(map,tick);
            WalkUntil(()=>p.AtPost);

            // Replace a close street target on the descent. The new view is
            // already covered by the reserved terrace, one flight back up.
            var normal=house.Facing(roof);
            p.Team.DirectFire(tick,new Sighting(41,tick,"Street",house.Port(0)+normal*2,-normal,Role.Line));
            WalkUntil(()=>p.Lift<p.Building.RoofLevel-.6f);
            int lower=p.Relief;
            Require(lower>=0 && house.Storey(lower)==0 && house.Holders[roof]==p,"missed the lower firing position");
            p.Team.DirectFire(tick,new Sighting(42,tick,"Road",point,-normal,Role.Line));
            WalkUntil(()=>p.Lift==Structure.Upstairs);
            Require(p.Post==roof && p.Relief<0 && house.Holders[lower]==null && !p.AtPost,"passed the turn for a replaced target");
            WalkUntil(()=>p.Lift>Structure.Upstairs+.4f);
            var rear=house.Center-normal*30;
            p.Team.DirectFire(tick,new Sighting(43,tick,"Rear",rear,normal,Role.Line));
            WalkUntil(()=>p.Lift==p.Building.RoofLevel);
            Require(!p.AtPost && house.Holders[roof]==null && house.Holders[p.Post]==p && house.IsRoof(p.Post) &&
                house.Faces(p.Post,rear),"missed the new approach at the roof landing");
            roof=p.Post;
            WalkUntil(()=>p.AtPost);
            Require(p.Post==roof && p.NextCheck==tick+1 && p.Target==null,"replacement skipped a stair or granted a lock");
            p.Team.DirectFire(tick);

            var goal=house.Door+Vector2.down*8;
            Require(p.Accept(map,goal,2),"exit rejected");
            WalkUntil(()=>(p.Position-house.Post(roof)).sqrMagnitude>.16f);
            Require(p.Hold(map,house,3) && !p.AtPost,"reversed exit granted a distant window");
            WalkUntil(()=>p.AtPost);
            Require(p.Accept(map,goal,4),"second exit rejected");
            WalkUntil(()=>p.Lift<p.Building.RoofLevel-1);
            Require(p.Hold(map,house,5),"stair reversal refused");
            WalkUntil(()=>p.Lift>p.Building.RoofLevel-.6f);
            house.Integrity=.2f;
            p.LosePost(map,tick);
            int refuge=p.Relief;
            Require(refuge>=0 && !house.IsRoof(refuge) && house.SafePost(refuge) && house.HasSill(refuge),
                "loss of the roof cleared the whole house");
            WalkUntil(()=>p.AtPost);
            Require(p.Post==refuge && house.Holders[roof]==null,"climber missed the window he fell back to");
            for (int i=0;i<house.Holders.Length;i++)
                if (house.HasSill(i) && house.Available(i))
                    house.StrikeWall(house.Port(i).World(house.Foundation+house.Floor+house.Storey(i)+1.38f),.16f,tick);
            Require(house.Refuge(p)<0,"a struck house kept a safe window");
            p.LosePost(map,tick);
            Challenge();
            p.Step(map,++tick);
            Require(p.OnWayOut,"a man at the door interrupted the forced exit");
            WalkUntil(()=>!p.Inside);
            Require(house.Holders[refuge]==null && p.Lift==0 && p.Post<0 && map.Routes.Free(p.Position,Travel.Foot),
                "loss of the last window stranded its guard");
        }

        // As fast as he may walk in a house. Whoever fights for it hurries.
        static float IndoorPace(Person p) => p.Team.Stats.Speed*(p.Fighting ? .9f : .62f);
        // With a sidestep out and back past somebody, and slowing down at the end.
        internal static int WalkTicks(Person p,float metres) =>
            Mathf.CeilToInt((metres+2*Person.Gap)/(IndoorPace(p)*Skirmish.Step)+IndoorPace(p)/Laws.BrakeStep);

        // Two people inside keep a body's width apart, nobody skips a stride or stands still for long on his way, and
        // whoever is out is on open ground.
        sealed class Traffic
        {
            readonly Structure house;
            readonly Person[] men;
            readonly (Vector2 at,float lift,bool inside,int still,float stride)[] last;
            readonly List<(Vector3 from,Vector3 leg)> ways=new();
            internal float Nearest=float.MaxValue, Passing=float.MaxValue;
            internal int Longest;

            internal Traffic(Structure house,params Person[] men)
            {
                this.house=house;
                this.men=men;
                last=new (Vector2,float,bool,int,float)[men.Length];
                // Two stops are next to each other where the shortest way from one leads straight to the other.
                for (int a=0;a<house.Stops;a++)
                    for (int b=0;b<a;b++)
                        if (house.Next(a,b)==b) ways.Add((house.StopAt(a),house.StopAt(b)-house.StopAt(a)));
            }

            // How far he is from the nearest hall, flight or doorway that leads anywhere in this house.
            float Astray(Person p)
            {
                float nearest=float.MaxValue;
                var at=p.Position.World(p.Lift);
                foreach (var (from,leg) in ways)
                {
                    float along=Mathf.Clamp01(Vector3.Dot(at-from,leg)/Mathf.Max(leg.sqrMagnitude,.0001f));
                    nearest=Mathf.Min(nearest,(from+along*leg-at).sqrMagnitude);
                }
                return Mathf.Sqrt(nearest);
            }

            internal bool Settled => Array.TrueForAll(men,p=>!p.Mobile || (p.Inside ? p.AtPost : p.Post<0));
            internal bool Clear => Array.TrueForAll(men,p=>!p.Inside || !p.Mobile);

            internal void Watch(Battlefield map,int tick)
            {
                for (int i=0;i<men.Length;i++)
                {
                    var p=men[i];
                    var (at,lift,inside,still,stride)=last[i];
                    float moved=(p.Position-at).sqrMagnitude+(p.Lift-lift)*(p.Lift-lift);
                    // He comes in as fast as he walked outside, and slows down.
                    stride=p.Inside && inside ? Mathf.Max(IndoorPace(p),stride-Laws.BrakeStep) : Mathf.Sqrt(moved)/Skirmish.Step;
                    if (p.Inside && inside)
                    {
                        Require(Mathf.Sqrt(moved)<=stride*Skirmish.Step+.0005f,$"{house.Model}: a stride of {Mathf.Sqrt(moved):0.000} m at {tick}");
                        Require(!house.Contains(p.Position) || Astray(p)<.6f,$"{house.Model}: {Astray(p):0.00} m off the ways of the house at {tick}");
                    }
                    bool waiting=p.Inside && p.Mobile && !p.Planted && moved<1e-8f;
                    last[i]=(p.Position,p.Lift,p.Inside,waiting ? still+1 : 0,stride);
                    Longest=Mathf.Max(Longest,last[i].still);
                    if (!p.Inside && inside && p.Mobile)
                        Require(map.Routes.Free(p.Position,Travel.Foot) && p.Lift==0,$"{house.Model}: left into a wall at {tick}");
                    if (p.Short && !p.Inside && p.Mobile && p.Post>=0 && p.Building==house)
                        Require(!p.AtDoor(map),$"{house.Model}: #{p.Key} called a clear doorway blocked at {tick}");
                    if (!p.Inside || !p.Mobile) continue;
                    for (int j=0;j<i;j++)
                    {
                        var q=men[j];
                        if (!q.Inside || !q.Mobile || p.AtPost && q.AtPost) continue;
                        float gap=Mathf.Sqrt((p.Position-q.Position).sqrMagnitude+(p.Lift-q.Lift)*(p.Lift-q.Lift));
                        if (p.AtPost || q.AtPost) Passing=Mathf.Min(Passing,gap);
                        else Nearest=Mathf.Min(Nearest,gap);
                    }
                }
            }

            internal void Orderly() => Require(Nearest>.35f && Passing>.15f && Longest<5*Production.TicksPerSecond,
                $"{house.Model}: men came within {Nearest:0.00} m, {Passing:0.00} m past a window, waited {Longest} ticks");
        }

        // A lost carrier lies aslant across the doorstep of every kind of house and covers its middle. The whole squad gets in
        // beside it and out again: one left in the street keeps the others on their way for good.
        static string WreckOnTheStep()
        {
            var game=Town(District.RedSalt);
            var nav=game.Map.Routes;
            var cases=new List<(Structure house,Section team,Vector2 yard)>();
            foreach (var b in game.Structures)
            {
                if (!b.CanAdapt || b.Capacity<6 || (b.Door-game.Map.Opposite).sqrMagnitude<400*400 || cases.Exists(c=>c.house.Model==b.Model || (c.yard-b.Door).sqrMagnitude<40*40)) continue;
                var hull=game.StageCheck(1,Role.IFV,game.Map.Yard).Leader;
                var half=Routes.WreckSize(hull.Team);
                Vector2 Out(Vector2 v) => (b.ToWorld(v)-b.Center).normalized;
                hull.Facing=Out(new Vector2(1,-1));
                hull.Previous=hull.Position=b.Door+Out(Vector2.up)*RoadUser.Shoulder+hull.Facing*half.x+Out(new Vector2(-1,-1))*half.y;
                hull.Health=Condition.Dead;
                if (!nav.NearestReachable(b.Door,Outside(b,14)+Out(Vector2.left)*8,Travel.Foot,out var yard,4)) continue;
                cases.Add((b,game.StageCheck(1,Role.Line,yard),yard));
            }
            foreach (bool enter in new[]{ true,false })
            {
                foreach (var (house,team,yard) in cases)
                {
                    var unit=game.Groups[team.Id];
                    team.NextReport=game.Ticks+1;
                    unit.Busy=false;
                    Require(enter ? game.Garrison(unit,house) : game.Move(unit,yard),$"{house.Model} with a wreck on the step: order refused");
                }
                bool Done((Structure house,Section team,Vector2 yard) c) => Array.TrueForAll(c.team.People,p=>p.Inside==enter);
                for (int i=0;i<60*Production.TicksPerSecond && !cases.TrueForAll(Done);i++) game.Tick();
                foreach (var c in cases)
                    Require(Done(c),$"{c.house.Model} with a wreck on the step: {Array.FindAll(c.team.People,p=>p.Inside!=enter).Length} never got {(enter ? "in" : "out")}: "+
                        string.Join("; ",Array.ConvertAll(c.team.People,p=>p.Inside ? "inside" : p.Trace(nav))));
            }
            return $"{cases.Count} houses entered past a wreck on the step";
        }

        // Two squads share one house of every kind on both maps: in through the door, up the stairs, to their windows
        // and back out into the street.
        static string HouseTraffic()
        {
            int kinds=0, filled=0, cleared=0, longest=0;
            float nearest=float.MaxValue, passing=float.MaxValue;
            foreach (var district in new[]{District.RedSalt,District.Foundry})
            {
                var game=Town(district);
                var cases=new List<(Structure house,Vector2 yard,Section[] teams,Traffic traffic)>();
                foreach (var b in game.Structures)
                {
                    // Out of sight of the troops who wait at the far edge.
                    if (!b.CanAdapt || b.Capacity<4 || (b.Door-game.Map.Opposite).sqrMagnitude<400*400 || cases.Exists(c=>c.house.Model==b.Model || (c.yard-b.Door).sqrMagnitude<30*30) ||
                        !game.Map.Routes.NearestReachable(b.Door,Outside(b,9),Travel.Foot,out var yard,4)) continue;
                    var teams=new[]{game.StageCheck(1,Role.Line,yard),game.StageCheck(1,Role.Line,yard)};
                    var men=new List<Person>(teams[0].People);
                    men.AddRange(teams[1].People);
                    cases.Add((b,yard,teams,new Traffic(b,men.ToArray())));
                }
                kinds+=cases.Count;
                int Run(Func<Group,Structure,Vector2,bool> order,Func<Traffic,bool> done,string failure)
                {
                    foreach (var c in cases)
                        foreach (var team in c.teams)
                        {
                            var unit=game.Groups[team.Id];
                            team.NextReport=game.Ticks+1;
                            unit.Busy=false;
                            Require(order(unit,c.house,c.yard),$"{c.house.Model} {failure}: order refused");
                        }
                    int start=game.Ticks;
                    // The order still has to reach everybody.
                    for (int i=0;i<60*Production.TicksPerSecond && (i<200 || !cases.TrueForAll(c=>done(c.traffic)));i++)
                    {
                        game.Tick();
                        foreach (var c in cases) c.traffic.Watch(game.Map,game.Ticks);
                    }
                    foreach (var c in cases)
                        Require(done(c.traffic),$"{c.house.Model} {failure}: "+string.Join(", ",Array.ConvertAll(c.teams[0].People,p=>p.IndoorPosition ?? "outside")));
                    return game.Ticks-start;
                }
                for (int round=0;round<2;round++)
                {
                    filled=Mathf.Max(filled,Run((unit,house,yard)=>game.Garrison(unit,house),t=>!t.Clear && t.Settled,"never filled"));
                    foreach (var c in cases)
                    {
                        c.house.Census();
                        Require(c.house.Inside==Mathf.Min(12,c.house.Capacity),$"{c.house.Model} kept {c.house.Inside} of {c.house.Capacity} places filled");
                    }
                    cleared=Mathf.Max(cleared,Run((unit,house,yard)=>game.Move(unit,yard,true),t=>t.Clear,"never cleared"));
                    foreach (var c in cases)
                        Require(Array.TrueForAll(c.house.Holders,p=>p==null),c.house.Model+" kept a place for somebody who left");
                }
                foreach (var c in cases)
                {
                    nearest=Mathf.Min(nearest,c.traffic.Nearest);
                    passing=Mathf.Min(passing,c.traffic.Passing);
                    longest=Mathf.Max(longest,c.traffic.Longest);
                    c.traffic.Orderly();
                }
            }
            return $"{kinds} houses filled within {filled/20} s and cleared within {cleared/20} s twice, men at least {nearest:0.00} m apart, "+
                $"{passing:0.00} m past a window, longest wait {longest/20f:0.0} s";
        }

        // Two squads come down on every kind of flat roof, one man on each rope every second, and go to their places from
        // there. They have booked them while they were all still aboard.
        static string RoofLanding()
        {
            int kinds=0, slowest=0, longest=0;
            float nearest=float.MaxValue;
            foreach (var district in new[]{District.RedSalt,District.Foundry})
            {
                var game=Town(district);
                var map=game.Map;
                var carrier=game.StageCheck(1,Role.Hauler,map.Yard);
                var drops=new List<(Structure house,Vector2 yard,Section[] teams,Person[] men,Vector2[] feet,Traffic traffic)>();
                foreach (var b in game.Structures)
                {
                    if (!b.RoofAccess || (b.Door-map.Opposite).sqrMagnitude<400*400 || drops.Exists(d=>d.house.Model==b.Model) ||
                        Array.Exists(b.Holders,p=>p!=null) ||
                        !map.Routes.NearestReachable(b.Door,Outside(b,9),Travel.Foot,out var yard,4)) continue;
                    var (middle,nose)=b.RopeDrop;
                    var across=Vector2.Perpendicular(nose)*Structure.RopeSpan;
                    var feet=new[]{middle-across,middle+across};
                    foreach (var at in feet)
                    {
                        int stop=b.DeckStop(at);
                        Require((b.StopAt(stop).Ground()-at).sqrMagnitude<1e-4f && b.Roomy(at,b.RoofLevel),b.Model+": no room at the foot of a rope");
                        for (int i=0;i<b.Holders.Length;i++) Require(b.Far(stop,b.Mark(i))<float.MaxValue,$"{b.Model}: no way from the roof to {i}");
                    }
                    var teams=new[]{game.StageCheck(1,Role.Line,yard),game.StageCheck(1,Role.Line,yard)};
                    var men=new Person[12];
                    for (int i=0;i<men.Length;i++) men[i]=teams[i/6].People[i%6];
                    var shown=new int[men.Length];
                    b.PlanPosts(men,map,shown);
                    foreach (var p in men) p.SeatPassenger(carrier,p.Slot,game.Ticks);
                    for (int i=0;i<men.Length;i++)
                        Require(men[i].Book(map,b) && men[i].Post==shown[i] && b.Holders[shown[i]]==men[i],$"{b.Model}: {i} was shown {shown[i]} and booked {men[i].Post}");
                    var hash=game.LanFingerprint();
                    men[^1].Abandon();
                    Require(b.Holders[shown[^1]]==null && game.LanFingerprint()!=hash && men[^1].Book(map,b) && game.LanFingerprint()==hash,
                        b.Model+": a place given up is still taken, or the shared state misses it");
                    drops.Add((b,yard,teams,men,feet,new Traffic(b,men)));
                }
                kinds+=drops.Count;
                int start=game.Ticks;
                void Run(Func<Traffic,bool> done,string failure)
                {
                    for (int t=0;t<60*Production.TicksPerSecond && (t<200 || !drops.TrueForAll(d=>done(d.traffic)));t++)
                    {
                        if (t%Production.TicksPerSecond==0)
                            foreach (var (b,_,_,men,feet,_) in drops)
                                foreach (var foot in feet)
                                {
                                    if (Array.Find(men,q=>q.Aboard && b.RopeSuits(q.Post,foot)) is not { } p) continue;
                                    int place=p.Post;
                                    // No aircraft hovers to the centimetre.
                                    var at=foot+b.RopeDrop.nose*.2f;
                                    Require(b.DeckClear(at),b.Model+": somebody still stands where the next one comes down");
                                    p.ClearSeat();
                                    p.TravelWith(at,b.RopeDrop.nose);
                                    // He was aboard when his squad got its last order.
                                    --p.LastOrder;
                                    Require(p.LandOnRoof(map,game.Ticks,b) && p.Inside && p.Position==at && p.Lift==b.RoofLevel && !b.DeckClear(at) &&
                                        p.Post==place && p.HasTeamOrder && p.Goal==b.Door,$"{b.Model}: the man for {place} did not come down where the rope ends, or is not in the house like the others");
                                }
                        game.Tick();
                        foreach (var d in drops) d.traffic.Watch(map,game.Ticks);
                    }
                    foreach (var d in drops)
                        Require(done(d.traffic),$"{d.house.Model} {failure}: "+string.Join(", ",Array.ConvertAll(d.men,p=>p.IndoorPosition ?? "outside")));
                }
                foreach (var d in drops) foreach (var team in d.teams) { team.Garrison=d.house; team.Destination=d.house.Door; }
                Run(t=>!t.Clear && t.Settled,"never got from the roof to their places");
                slowest=Mathf.Max(slowest,game.Ticks-start);
                foreach (var d in drops)
                {
                    d.house.Census();
                    Require(d.house.Inside==12,$"{d.house.Model} holds {d.house.Inside} of 12 who came down");
                    foreach (var team in d.teams)
                    {
                        team.NextReport=game.Ticks+1;
                        game.Groups[team.Id].Busy=false;
                        Require(game.Move(game.Groups[team.Id],d.yard,true),d.house.Model+": the way out was refused");
                    }
                }
                Run(t=>t.Clear,"never left by the door");
                foreach (var (b,_,_,men,feet,traffic) in drops)
                {
                    nearest=Mathf.Min(nearest,traffic.Nearest);
                    longest=Mathf.Max(longest,traffic.Longest);
                    traffic.Orderly();
                    Require(Array.TrueForAll(b.Holders,p=>p==null),b.Model+" kept a place for somebody who left");
                    // On the rope he finds the roof gone, or the house taken by others who have already left it again.
                    var p=men[0];
                    void Drop()
                    {
                        p.SeatPassenger(carrier,p.Slot,game.Ticks);
                        Require(p.Book(map,b),b.Model+": an empty house was refused");
                    }
                    Drop();
                    b.Integrity=.2f;
                    p.ClearSeat();
                    p.TravelWith(feet[0],Vector2.up);
                    Require(!p.LandOnRoof(map,game.Ticks,b) && p.Mobile && !p.Inside && p.Building==null && p.Lift==0 && !b.Contains(p.Position) &&
                        map.Routes.Free(p.Position,Travel.Foot) && Array.TrueForAll(b.Holders,q=>q==null) && !p.Book(map,b) && p.Building==null,
                        b.Model+": came down into a house that has no roof");
                    b.Integrity=1;
                    Drop();
                    b.Side=-1;
                    p.ClearSeat();
                    p.TravelWith(feet[0],Vector2.up);
                    Require(p.LandOnRoof(map,game.Ticks,b) && p.Inside && p.OnDeck && !b.Contested && b.Holders[p.Post]==p,b.Model+": an abandoned house kept him out");
                    p.Eject(map,game.Ticks);
                    p.Abandon();
                    b.Census();
                    // No place left.
                    for (int i=0;i<b.Holders.Length;i++) b.Holders[i]=men[1];
                    Require(!p.Book(map,b) && p.Building==null,b.Model+": booked a place in a full house");
                    Array.Clear(b.Holders,0,b.Holders.Length);
                }
            }
            return $"{kinds} flat roofs: twelve men came down in six seconds and were at their places within {slowest/20} s, "+
                $"at least {nearest:0.00} m apart, longest wait {longest/20f:0.0} s";
        }

        // In a file on the stairs or in a passage the first man has somebody close behind him, and the last one somebody in front.
        static void FileInside()
        {
            var (game,house)=WatchGame();
            var map=game.Map;
            var guard=Guard(game,house,house.IsRoof);
            Require(guard.OnDeck,"the guard is not on the roof");
            var squad=game.StageCheck(-1,Role.Line,map.Opposite);
            Person first=squad.People[0], second=squad.People[1];
            Rope(game,house,first,1);
            Rope(game,house,second,-1);
            guard.TurnIn();
            // All three on the deck, in one line along its longer side.
            var along=house.ToWorld(house.Half.x>house.Half.y ? Vector2.right : Vector2.up)-house.ToWorld(Vector2.zero);
            void Stand(Person p,float at,float beside=0)
            {
                p.Position=p.Previous=house.Center+along*at+Vector2.Perpendicular(along)*beside;
                p.Facing=(p==guard ? -1 : 1)*along;
                p.Stance=Stance.Stand;
            }
            bool Aims(float mate,float beside=0)
            {
                Stand(guard,1.6f);
                Stand(first,-1.6f);
                Stand(second,mate,beside);
                first.Acquire(null,game.Ticks);
                Require(house.InSight(map,first,guard) && !house.Secluded(first,guard),"no view across the deck");
                game.Observe(first);
                return first.Target==guard;
            }
            Require(!Aims(-.3f),"fired through the comrade in front of him");
            foreach (float gap in new[]{.45f,.6f,.9f})
                Require(Aims(-1.6f-gap),$"held his fire because of the man {gap} m behind him");
            foreach (float shoulder in new[]{-.55f,.55f})
                Require(Aims(-1.2f,shoulder),"held his fire because of the man at his shoulder");
        }

        // The odds of a storm come from what the side has reported, never from who is really in there.
        static void StormOdds()
        {
            var (game,house)=WatchGame();
            var map=game.Map;
            var guards=Guard(game,house).Team.People;
            var squad=game.StageCheck(-1,Role.Line,map.Opposite);
            var desk=game.Desk(-1);
            var unit=desk.Units[squad.Id];
            desk.Contacts.Clear();
            StormForecast Ask(bool roof)
            {
                unit.People=Array.ConvertAll(squad.People,p=>new PersonReport(p,game.Ticks));
                return game.ForecastStorm(new List<Group>{unit},house,roof);
            }
            void See(int i,int post) => desk.Contacts[guards[i].Key]=
                new Sighting(guards[i].Key,game.Ticks,"check",house.Center,Vector2.up,guards[i].Team.Stats,post);
            int window=Array.FindIndex(house.Holders,p=>p==guards[0]), deck=Enumerable.Range(0,house.Holders.Length).First(house.IsRoof);
            foreach (bool roof in new[]{false,true})
            {
                desk.Contacts.Clear();
                var before=Ask(roof);
                Require(before.Seen==0 && before.Text=="Nobody seen inside yet","the forecast knows of a man nobody has seen: "+before.Text);
                // They went in together: one man at a window promises no more than the six of them.
                float last=0;
                for (int i=0;i<guards.Length;i++)
                {
                    See(i,window);
                    var now=Ask(roof);
                    Require(now.Stop==StormForecast.Bar.None && now.Seen==i+1 && now.Likely==guards.Length &&
                        now.Text.Contains("Expect more")==(i+1<guards.Length),$"{i+1} seen: {now.Text}");
                    Require(i==0 || now.Chance==last,$"other odds with {i+1} of the same squad seen: {now.Text}");
                    last=now.Chance;
                }
                var gunner=game.StageCheck(1,Role.Guard,map.Opposite).Leader;
                desk.Contacts[gunner.Key]=new Sighting(gunner.Key,game.Ticks,"check",house.Center,Vector2.up,gunner.Team.Stats,window);
                Require(Ask(roof).Chance<last,"as good against two squads");
                desk.Contacts.Remove(gunner.Key);
                foreach (var p in squad.People) p.Grenades=0;
                int ours=squad.People.Length;
                float with=Laws.Storm(roof ? ours : Laws.StormFire(ours,0),guards.Length,roof,true);
                float without=Laws.Storm(roof ? ours : Laws.StormFire(ours,0),guards.Length,roof,false);
                var bare=Ask(roof);
                Require(last==with && !bare.Grenades && bare.Chance==without && without<with && bare.Text.EndsWith(roof ? ", no grenades" : ", no grenades. Add covering fire"),
                    $"without grenades {(roof ? "on the roof" : "at the door")}: {bare.Chance} after {last}, {bare.Text}");
                foreach (var p in squad.People) p.Grenades=2;
                Require(Ask(roof) is { Grenades:true } armed && armed.Chance==last && !armed.Text.Contains("grenades"),"grenades went unnoticed: "+Ask(roof).Text);
                See(3,deck);
                Require(Ask(roof).Stop==(roof ? StormForecast.Bar.OnRoof : StormForecast.Bar.None),"a man on the roof: "+Ask(roof).Text);
                desk.Contacts.Clear();
                See(0,window);
                float alone=Ask(roof).Chance;
                // A rifle across the street, as high as the place they go in at. On the roof it is as bad as one more in there. At
                // the door it changes nothing, so nobody is warned of it.
                void Watch(float metres,Role role=Role.Line) => desk.Contacts[guards[1].Key]=new Sighting(guards[1].Key,game.Ticks,"check",
                    house.Door+(house.Door-house.Center).normalized*metres,(house.Center-house.Door).normalized,Profile.Roster[(int)role],
                    flightHeight:roof ? house.Floor+house.RoofLevel : 0);
                Watch(30);
                Require(Ask(roof) is { Seen:1 } watched && watched.Watching==(roof ? 1 : 0) && watched.Text.Contains("can fire on the roof")==roof &&
                    watched.Chance==(roof ? Laws.Storm(squad.People.Length,guards.Length+1,true,true) : alone),
                    "a rifle across the street: "+Ask(roof).Text);
                Watch(1.5f*Profile.Roster[(int)Role.Line].DirectRange);
                Require(Ask(roof) is { Seen:1, Watching:0 },"a rifle out of range counted: "+Ask(roof).Text);
                Watch(30,Role.Tank);
                var under=Ask(roof);
                Require(under.Watching==1 && under.Chance<.02f && under.Text.Contains(roof ? "1 can fire on the roof" : "1 vehicle covers the door"),
                    "good odds under a tank's gun: "+under.Text);
                // One squad alone needs cover before anything else. For two the tank is what stands in the way.
                Require(under.Text.Contains("Add covering fire")!=roof && game.ForecastStorm(new List<Group>{unit,unit},house,roof) is var two &&
                    two.Text.EndsWith("Destroy the vehicle first")!=roof,"no word of what would help: "+under.Text);
                Watch(30,Role.AFV);
                Require(Ask(roof) is { Watching:1 } gun && gun.Chance<alone && gun.Chance>under.Chance && gun.Text.Contains("Add covering fire")!=roof,
                    "one machine gun is as bad as a tank: "+Ask(roof).Text);
                Watch(30,Role.Hauler);
                Require(Ask(roof) is { Watching:0 } lorry && lorry.Chance==alone,"a truck without a weapon counted: "+Ask(roof).Text);
                desk.Contacts.Clear();
                See(0,window);
                foreach (var p in squad.People) if (p.Slot>1) p.Health=Condition.Dead;
                Require(Ask(roof).Stop==StormForecast.Bar.TooFew,"odds for two men: "+Ask(roof).Text);
                foreach (var p in squad.People) p.Health=Condition.Fit;
            }
        }

        // A squad comes down onto a house that others hold. It takes the house from the top, or it leaves over the parapet.
        static string RoofStorm()
        {
            int won=0, lost=0, longest=0;
            foreach (var district in new[]{District.RedSalt,District.Foundry})
                foreach (int guards in new[]{1,6})
                {
                    var first=Fight(out var kinds);
                    Require(first==Fight(out _),"the same storm from the roof went two ways");
                    Require(kinds>0,"no flat roof to land on");

                    uint Fight(out int houses)
                    {
                        var game=Town(district);
                        var map=game.Map;
                        var carrier=game.StageCheck(-1,Role.Hauler,map.Opposite);
                        var storms=new List<(Structure house,Section hosts,Section guests,RoofState end,int ended)>();
                        foreach (var b in game.Structures)
                        {
                            if (!b.RoofAccess || (b.Door-map.Opposite).sqrMagnitude<400*400 || storms.Exists(d=>d.house.Model==b.Model || (d.house.Door-b.Door).sqrMagnitude<120*120) ||
                                Array.Exists(b.Holders,p=>p!=null) ||
                                !map.Routes.NearestReachable(b.Door,Outside(b,9),Travel.Foot,out var yard,4)) continue;
                            storms.Add((b,game.StageCheck(1,Role.Line,yard),game.StageCheck(-1,Role.Line,map.Opposite),RoofState.None,0));
                        }
                        houses=storms.Count;
                        foreach (var (house,hosts,_,_,_) in storms)
                        {
                            hosts.NextReport=game.Ticks+1;
                            game.Groups[hosts.Id].Busy=false;
                            Require(game.Garrison(game.Groups[hosts.Id],house),house.Model+": hosts refused");
                        }
                        game.AdvanceTicks(45*Production.TicksPerSecond);
                        Require(game.Winner==0,"the match is over before the storm");
                        foreach (var (house,hosts,guests,_,_) in storms)
                        {
                            for (int i=guards;i<6;i++) { hosts.People[i].Eject(map,game.Ticks); hosts.People[i].Health=Condition.Dead; }
                            house.Census();
                            Require(house.Side==1 && house.Inside==guards,$"{house.Model}: {house.Inside} of {guards} hosts are in");
                            bool above=Array.Exists(hosts.People,p=>p.OnDeck);
                            Require(house.RoofOpen(-1) && house.RoofFight(-1)==RoofState.None && house.DeckRoom(-1)>0==!above,
                                $"{house.Model}: closed to a landing, or open on top of a guard");
                            // Nobody comes down among guards on the roof. Somebody has to shoot them off it first.
                            foreach (var p in hosts.People) if (p.OnDeck) { p.Eject(map,game.Ticks); p.Health=Condition.Dead; }
                            Require(house.DeckRoom(-1)>0,house.Model+": no room on an empty deck");
                            foreach (var p in guests.People) { p.SeatPassenger(carrier,p.Slot,game.Ticks); Require(!p.Book(map,house),house.Model+": a place in a house others hold"); }
                            guests.DropRoof=house;
                        }
                        int start=game.Ticks;
                        for (;game.Winner==0 && game.Ticks<start+240*Production.TicksPerSecond && storms.Exists(d=>d.ended==0);game.Tick())
                            for (int i=0;i<storms.Count;i++)
                            {
                                var (house,_,guests,_,ended)=storms[i];
                                if (ended>0) continue;
                                var state=house.RoofFight(-1);
                                foreach (var p in guests.People)
                                    if (p.OnDeck && p.Planted) Require(!Look.Hidden(p),house.Model+": nobody can see him up there");
                                if (state is RoofState.Won or RoofState.Lost && !house.Contested)
                                {
                                    storms[i]=(house,storms[i].hosts,guests,state,game.Ticks);
                                    foreach (var p in guests.People) if (p.Aboard) { p.ClearSeat(); p.TravelWith(map.Opposite,Vector2.up); p.Abandon(); }
                                    guests.DropRoof=null;
                                    continue;
                                }
                                // The stand-in for their aircraft is on the ground, where the game takes them to have landed.
                                guests.DropRoof=house;
                                if ((game.Ticks-start)%Production.TicksPerSecond!=0 || state==RoofState.Lost) continue;
                                int room=house.DeckRoom(-1);
                                foreach (var side in new[]{-1,1})
                                {
                                    var at=house.RopeDrop.middle+side*Structure.RopeSpan*Vector2.Perpendicular(house.RopeDrop.nose);
                                    if (room--<=0 || !house.DeckClear(at) || Array.Find(guests.People,q=>q.Aboard) is not { } p) continue;
                                    p.ClearSeat();
                                    p.TravelWith(at,house.RopeDrop.nose);
                                    uint hash=game.LanFingerprint();
                                    Require(p.LandOnRoof(map,game.Ticks,house) && p.OnDeck && p.Fighting && p.Post<0 && house.Raid.Above && house.RoofFight(-1)==RoofState.Underway &&
                                        game.LanFingerprint()!=hash,house.Model+": he came down and is not in the fight");
                                }
                                // With the last man down the squad has the house for its order, as after any landing.
                                if (Array.TrueForAll(guests.People,q=>!q.Aboard) && Array.Exists(guests.People,q=>q.Inside)) { guests.Garrison=house; guests.Destination=house.Door; }
                            }
                        foreach (var (house,hosts,guests,end,ended) in storms)
                        {
                            string Where() => $"{house.Model} with {guards}: "+string.Join(", ",guests.People.Select(p=>$"{p.Health} {p.IndoorPosition ?? "outside"} {p.Lift:0.0}"))+" against "+string.Join(", ",hosts.People.Select(p=>$"{p.Health} {p.IndoorPosition ?? "outside"}"));
                            Require(ended>0,Where()+": no end to it");
                            longest=Mathf.Max(longest,ended-start);
                            if (end==RoofState.Won) ++won; else ++lost;
                        }
                        game.AdvanceTicks(20*Production.TicksPerSecond);
                        // Whoever is out at the door with their own wounded comes back in when that is done.
                        bool Out() => storms.Exists(d=>
                        {
                            d.house.Census();
                            return d.end==RoofState.Won && d.house.Side==0 && Array.Exists(d.guests.People,p=>p.InCare);
                        });
                        for (int left=2*60*Production.TicksPerSecond;left>0 && Out();--left) game.Tick();
                        for (int left=20*Production.TicksPerSecond;left>0 && storms.Exists(d=>d.end==RoofState.Won && d.house.Side==0);--left)
                        {
                            game.Tick();
                            foreach (var d in storms) d.house.Census();
                        }
                        foreach (var (house,hosts,guests,end,_) in storms)
                        {
                            house.Census();
                            foreach (var p in guests.People)
                                if (p.Mobile && p.Inside && (end==RoofState.Lost || p.Fighting || p.Post<0 || house.Holders[p.Post]!=p))
                                    throw new InvalidOperationException($"{house.Model}: {end}, and he is {p.IndoorPosition ?? "outside"} at {p.Lift:0.0} m, place {p.Post}, {p.Health}, fighting {p.Fighting}, planted {p.Planted}, stop {p.At}");
                            Require(house.Side==(end==RoofState.Won ? -1 : Array.Exists(hosts.People,p=>p.Mobile && p.Inside) ? 1 : 0),$"{house.Model}: {end}, and it belongs to {house.Side}: "+string.Join(", ",guests.People.Select(p=>$"{p.Health} {p.IndoorPosition ?? "outside"} {p.Post}")));
                        }
                        return game.LanFingerprint();
                    }
                }
            Require(won>0 && lost>0,$"every storm from a roof ends the same way: {won} won, {lost} lost");
            return $"squads came down on held houses and took {won/2} of {(won+lost)/2} within {longest/20} s, the others left by rope";
        }

        // Somebody they aim at may stand in another house. Where he is there says nothing about the rooms of this one.
        static void NextDoor()
        {
            var layout=WatchLayout("Farm");
            var next=layout.props[0];
            next.model="MerchantHouse";
            next.x+=40;
            layout.props=new[]{layout.props[0],next};
            var game=layout.Duel();
            var map=game.Map;
            Structure house=map.StructureAt(layout.props[0].Point), other=map.StructureAt(next.Point);
            Guard(game,house,i=>house.Level(i)==0);
            var men=game.StageCheck(-1,Role.Line,map.Opposite).People;
            for (int i=0;i<2;i++) Rope(game,house,men[i],2*i-1);
            house.Review(map,game.Ticks);
            Require(house.Raid.Spot<0,"they know of somebody already");
            var before=house.Stand(men[1],game.Ticks);
            for (int post=0;post<other.Holders.Length;post++)
            {
                if (!other.SafePost(post)) continue;
                var far=Guard(game,other,i=>i==post);
                far.TurnIn();
                Require(far.Fighting && far.At>=0,"the man next door is not in a fight");
                men[0].Acquire(far,game.Ticks);
                Require(men[0].Target==far,"he does not aim at the man next door");
                Require(house.Stand(men[1],game.Ticks)==before,$"he goes elsewhere because of a man in another house, at place {post}");
                house.Review(map,game.Ticks);
                Require(house.Raid.Spot<0,$"they look out in here for a man in another house, at place {post}");
                far.Eject(map,game.Ticks);
                far.Abandon();
            }
        }

        // Men storming a house stand in the same line at the door as anybody else. When one of them gets in, the next no
        // longer takes the step for blocked, and when one of them wants out, his comrades know it and the enemy doesn't care.
        static void RaidersInLine()
        {
            var (game,house)=WatchGame("Farm");
            var map=game.Map;
            var guard=Guard(game,house);
            foreach (var team in game.Teams(1)) team.HoldFire=true;
            var squad=game.StageCheck(-1,Role.Line,Outside(house,9));
            squad.HoldFire=true;
            foreach (var p in squad.People) p.Grenades=0;
            Require(game.Garrison(game.Desk(-1).Units[squad.Id],house),"the squad was refused");
            var until=typeof(Person).GetField("closedUntil",BindingFlags.Instance|BindingFlags.NonPublic);
            var step=typeof(Person).GetField("closedStep",BindingFlags.Instance|BindingFlags.NonPublic);
            int followed=0;
            for (int i=0;i<60*Production.TicksPerSecond && followed==0;i++)
            {
                // Everybody beside the door makes for it, and has just found the step in front of it blocked.
                var line=house.Contested ? house.Raid.Men.Where(p=>!p.Inside && p.Building==house && house.BesideDoor(p.Position)).ToArray() : Array.Empty<Person>();
                foreach (var p in line) { p.Goal=house.Door; step.SetValue(p,house.Door); until.SetValue(p,game.Ticks+400); }
                game.Tick();
                if (!line.Any(p=>p.Inside)) continue;
                foreach (var p in line)
                {
                    if (p.Inside || p.Building!=house || p.Goal!=house.Door) continue;
                    Require((int)until.GetValue(p)==0,"the next man still takes the step to the door for blocked");
                    ++followed;
                }
            }
            Require(followed>0,"nobody waited behind another man");
            Require(house.Contested,"the fight was over before anybody wanted out");
            var first=squad.People.First(p=>p.Inside);
            Require(!house.ComingOut(squad),"somebody is coming out");
            first.GiveGround(map,game.Ticks);
            Require(first.WantsOut && house.ComingOut(squad) && !house.ComingOut(guard.Team),"his comrades do not see him coming out");
        }

        // Two men hold the house by themselves and nobody stands around outside. They never fire, and neither does the squad that
        // comes: only what is staged decides, whatever dice the men of this battle have.
        static Person[] Marksmen(Skirmish game,Structure house)
        {
            // The opening squads can see the door across the flat field.
            foreach (var team in game.Teams(1)) team.Isolated=true;
            var men=game.StageCheck(1,Role.Sniper,house.Door).People;
            for (int k=0;k<men.Length;k++)
            {
                men[k].NextRound=Never;
                Assign(game.Map,house,men[k],k+1,i=>!house.IsRoof(i));
                for (int i=0;i<60*Production.TicksPerSecond && !men[k].AtPost;i++) men[k].Step(game.Map,game.Ticks+i);
                Require(men[k].AtPost,house.Model+": a guard never got to his place");
            }
            house.Census();
            return men;
        }

        // A house order drawn out says which way to watch: they take the windows that look that way and keep their eyes there,
        // also when they are in already, and then they stay. A scout team in a house is shown where to look the same way.
        static void HouseWatch()
        {
            foreach (var role in new[]{Role.Line,Role.Scout})
            {
                var (game,house)=WatchGame("Printworks");
                var (squad,unit)=game.Stage(1,role,Outside(house,9));
                var back=(house.Center-house.Door).normalized;
                int Looking(Vector2 way) => squad.People.Count(p=>p.AtPost && Vector2.Dot(p.Facing,way)>.7f);
                bool Settled() => squad.People.All(p=>p.AtPost);
                Require((role==Role.Line ? game.GarrisonOrder(unit,house,back*3) : game.GarrisonOrder(unit,house))==null &&
                    game.Wait(Settled,90),role+" did not take the house");
                if (role==Role.Scout)
                {
                    Require(game.ReconOrder(unit,unit.Position+back*60,apply:true)==null,"a scout team in a house cannot be shown where to look");
                    game.AdvanceSeconds(30);
                }
                Require(Looking(back)*2>squad.People.Length,$"{role}: only {Looking(back)} of {squad.People.Length} watch the side they were told");
                var side=Vector2.Perpendicular(back);
                int before=Looking(side);
                if (role==Role.Line) Require(game.GarrisonOrder(unit,house,side)==null,"the order to watch another side was refused");
                else Require(game.ReconOrder(unit,unit.Position+side*60,apply:true)==null,"the second look was refused");
                game.AdvanceSeconds(30);
                Require(Looking(side)>before && Looking(side)*2>squad.People.Length && Settled(),
                    $"{role}: {before} then {Looking(side)} of {squad.People.Length} watch the new side");
                game.AdvanceSeconds(30);
                var posts=squad.People.Select(p=>p.Post).ToArray();
                for (int t=0;t<90*Production.TicksPerSecond;t++)
                {
                    game.Tick();
                    Require(squad.People.Select(p=>p.Post).SequenceEqual(posts),role+": they went on changing windows");
                }
            }
        }

        // Told to leave while their door is being stormed, they go over the sill of a back window. Boarded up, there is no
        // such way and they stay until it is over.
        static void BackWindow()
        {
            foreach (bool boarded in new[]{false,true})
            {
                var (game,house)=WatchGame("Farm");
                var (squad,unit)=game.Stage(1,Role.Line,Outside(house,9));
                Require(game.GarrisonOrder(unit,house)==null && game.Wait(()=>squad.People.All(p=>p.AtPost),90),"the squad did not take the house");
                var (foes,enemy)=game.Stage(-1,Role.Line,Outside(house,14));
                foreach (var p in squad.People.Concat(foes.People)) (p.Grenades,p.NextRound)=(0,Never);
                if (boarded) house.Fortification=Structure.Fortified;
                Require(game.Garrison(enemy,house) && game.Wait(()=>house.Contested,30),"nobody came to storm the house");
                var back=house.BackWay(1);
                Require(back.HasValue!=boarded,boarded ? "a boarded window still counts as a way out" : "the farm has no window at the back to leave by");
                Require(new BattleOrder(Request.Move,unit){Point=back ?? house.Door}.Apply(game).Ok,"the order to leave was refused");
                var front=(house.Door-house.Center).normalized;
                var climbed=new HashSet<Person>();
                for (int t=0;t<30*Production.TicksPerSecond && house.Contested && squad.People.Any(p=>p.Inside);t++)
                {
                    game.Tick();
                    foreach (var p in squad.People)
                        if (p.Climbing && p.WallLink.Wall?.Id<0)
                        {
                            climbed.Add(p);
                            Require(Vector2.Dot(p.WallLink.To-house.Center,front)<0,"he climbed out on the side of the door");
                        }
                }
                if (boarded) Require(climbed.Count==0 && squad.People.All(p=>p.Inside),"they left a boarded house under the storm");
                else Require(climbed.Count==squad.People.Length && squad.People.All(p=>p.Mobile && !p.Inside),
                    $"{climbed.Count} of {squad.People.Length} got out by the back, {squad.People.Count(p=>p.Inside)} still inside");
            }
        }

        // Whoever is killed inside stays where he fell, in the fight and when it is decided, and his window is free again.
        static void FallenStay()
        {
            var (game,house)=WatchGame("Farm");
            var (squad,unit)=game.Stage(1,Role.Line,Outside(house,9));
            Require(game.GarrisonOrder(unit,house)==null && game.Wait(()=>squad.People.All(p=>p.AtPost),90),"the squad did not take the house");
            var fell=new List<(Person man,Vector2 at,float lift)>();
            void Kill(Person p)
            {
                fell.Add((p,p.Position,p.Lift));
                int post=p.Post;
                p.Die(game.Map,game.Ticks);
                Require(p.Inside && house.Holders[post]!=p,"a man killed at his window did not stay inside, or kept the window");
            }
            void Unmoved(string when) => Require(fell.All(f=>f.man.Inside && f.man.Position==f.at && f.man.Lift==f.lift),"the fallen did not stay where they fell "+when);
            Kill(squad.People.OrderByDescending(p=>p.Lift).First());
            game.AdvanceSeconds(5);
            Unmoved("in a quiet house");
            // Orders to his squad leave him where he is, also in a house that has been hit, and he holds no house for it.
            house.Integrity=.7f;
            Require(new BattleOrder(Request.Garrison,unit){House=house}.Apply(game).Ok && new BattleOrder(Request.Hold,unit).Apply(game).Ok,
                "the squad took no order with one of them down inside");
            game.AdvanceSeconds(10);
            Unmoved("when the squad was told to hold again");
            house.Integrity=1;
            Require(new BattleOrder(Request.Move,unit){Point=Outside(house,20)}.Apply(game).Ok &&
                game.Wait(()=>!squad.People.Any(p=>p.Mobile && p.Inside),60),"the squad did not leave");
            game.AdvanceSeconds(10);
            Unmoved("when the squad left");
            Require(game.Desk(1).Units[squad.Id].Garrison<0,"a man who lies dead inside still holds the house for his squad");
            Require(game.GarrisonOrder(unit,house)==null && game.Wait(()=>squad.People.All(p=>!p.Mobile || p.AtPost),90),"the squad did not go back in");
            var (foes,enemy)=game.Stage(-1,Role.Line,Outside(house,14));
            foreach (var p in squad.People.Concat(foes.People)) (p.Grenades,p.NextRound)=(0,Never);
            Require(game.Garrison(enemy,house) && game.Wait(()=>house.Contested,30),"nobody came to storm the house");
            foreach (var p in squad.People.Where(p=>p.AtPost).ToArray()) Kill(p);
            Require(game.Wait(()=>!house.Contested && house.Side==-1,60),"the house did not change hands");
            game.AdvanceSeconds(10);
            Unmoved("when the house was taken");
        }

        // Half the squad is down at the door and it draws back. Then the last guard bleeds out. Those who are left beside the
        // house go in after all once they are over the shock, unless they have been sent elsewhere meanwhile, even if that
        // order is still on the air. When the house comes down there is nothing to go back to.
        static void EmptiedHouse()
        {
            for (int luck=0;luck<4;luck++)
            foreach (var (sent,falls) in new[]{(false,false),(true,false),(false,true)})
            {
                var (game,house)=WatchGame("Farm",luck:luck);
                var map=game.Map;
                var guards=Marksmen(game,house);
                var (squad,unit)=game.Stage(-1,Role.Line,Outside(house,9));
                foreach (var p in squad.People) (p.Grenades,p.NextRound)=(0,Never);
                Person[] AtTheDoor() => house.Raid.Men.Where(p=>p.Team==squad && p.Mobile && p!=squad.Leader).Take(4).ToArray();
                Require(game.Garrison(unit,house) && game.Wait(()=>house.Contested && AtTheDoor().Length==4,30),$"the squad did not come to the door, luck {luck}");
                foreach (var p in AtTheDoor()) p.Wound(true,game.Ticks);
                Require(game.Wait(()=>squad.Garrison==null && !house.Contested,30) && house.Side==1 && guards.All(p=>p.Mobile),$"the squad did not draw back from the door, luck {luck}");
                var beaten=(System.Collections.ICollection)typeof(Structure).GetField("repelled",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(house);
                Require(beaten.Count==1,"nobody remembers the squad that was driven off");
                if (falls)
                {
                    house.Integrity=0;
                    game.AdvanceSeconds(2);
                    Require(house.Collapsed && beaten.Count==0,"a fallen house still remembers who was driven off");
                    continue;
                }
                int shock=squad.EntryLostUntil;
                Require(shock>game.Ticks,"no shock after a lost fight for the door");
                if (sent)
                {
                    while (game.Ticks<=shock) game.Tick();
                    Require(game.Move(unit,Outside(house,20)) && squad.LastOrder!=unit.Issued,"the order to go elsewhere is not on the air");
                }
                foreach (var p in guards) p.Wound(true,game.Ticks);
                while (!sent && game.Ticks<shock) { Require(squad.Garrison==null,"they went back in before they were over the shock"); game.Tick(); }
                Require(game.Wait(()=>house.Side==-1,60)!=sent,sent ? "they went into the house against their orders" :
                    $"nobody can fight in there any more, and it still belongs to {house.Side}, luck {luck}: "+string.Join(", ",squad.People.Select(p=>$"{p.Health} {(p.Position-house.Door).magnitude:0} m")));
            }
        }

        // Ordered out of a house with an enemy firing into it, everybody who can still walk leaves. Nobody turns back to a window
        // on the stairs and stays behind for good, with the squad and its truck waiting for him.
        static void ShotOnTheWayOut()
        {
            for (int luck=0;luck<4;luck++)
            {
                var (game,house)=WatchGame("Farm",luck:luck);
                foreach (var team in game.Teams(1)) team.Isolated=true;
                var (squad,unit)=game.Stage(1,Role.Line,Outside(house,9));
                Require(game.Garrison(unit,house) && game.Wait(()=>squad.People.All(p=>p.Inside && p.AtPost),90),$"the squad did not man the house, luck {luck}");
                var away=(house.Door-house.Center).normalized;
                game.Stage(-1,Role.Line,house.Center+away*45);
                game.AdvanceSeconds(6);
                Require(game.DirectedMove(unit,house.Center-away*45)==null,"no way to the rear");
                Require(game.Wait(()=>squad.People.All(p=>!p.Mobile || !p.Inside),45),$"still in the house 45 s after the order to leave, luck {luck}: "+
                    squad.People.Count(p=>p.Mobile && p.Inside));
            }
        }

        // The last guard falls. While the squad is still forming up for the rush, the order to take the house stands and they
        // walk in. With the first of them inside, the fight is over at once, not when every room has been walked through.
        static void LastGuard()
        {
            for (int luck=0;luck<4;luck++)
            foreach (var (early,pinned) in new[]{(true,false),(false,false),(true,true)})
            {
                var (game,house)=WatchGame("Farm",luck:luck);
                var map=game.Map;
                var guards=Marksmen(game,house);
                var (squad,unit)=game.Stage(-1,Role.Line,Outside(house,early ? 24 : 9));
                foreach (var p in squad.People) (p.Grenades,p.NextRound)=(0,Never);
                if (early)
                {
                    squad.NextReport=game.Ticks;
                    Require(game.Wait(()=>unit.HasReports,10),"the squad was not heard from");
                    unit.Busy=false;
                    game.Desk(-1).Receive(new Sighting(guards[0],game.Ticks,"Check"),game.Ticks);
                    string refused=game.AssaultOrder(new List<Group> { unit },house);
                    Require(refused==null,refused);
                    Require(game.Wait(()=>squad.LastReceived>=unit.Assault.Serial,10) && unit.Assault.Step<AssaultStep.Running,
                        $"no attack forming up: {unit.Assault?.Step}, {squad.Response}, heard {squad.LastReceived} of {unit.Assault?.Serial}");
                }
                else Require(game.Garrison(unit,house) && game.Wait(()=>house.Contested && house.Raid.Inside>0,60),$"nobody got in, luck {luck}");
                if (pinned)
                {
                    for (int i=0;i<90*Production.TicksPerSecond && squad.PausedFor==OrderPause.None;i++)
                    {
                        if (i%10==0)
                            foreach (var p in squad.People) p.Suppress(house.Door,1,game.Ticks);
                        game.Tick();
                    }
                    Require(squad.PausedFor==OrderPause.Storm && unit.Assault!=null,
                        $"pinned squad abandoned the house, luck {luck}: {squad.Response}, {unit.Assault?.Step}");
                }
                foreach (var p in guards)
                {
                    p.Eject(map,game.Ticks);
                    p.Health=Condition.Dead;
                }
                house.Census();
                if (early) Require(game.Wait(()=>house.Side==-1,60),$"the last guard fell before the rush, and nobody went in, luck {luck}, pinned {pinned}: {squad.Response}, {unit.Assault?.Step}, {squad.PausedFor}, {squad.Position}");
                else
                {
                    int burst=house.Raid.Burst;
                    Require(game.Wait(()=>!house.Contested,1+Mathf.Max(0,burst-game.Ticks)/Production.TicksPerSecond),
                        $"they still fight for a house with nobody left to fight, luck {luck}");
                    // An order to fire that comes now finds men without a window of their own yet.
                    int asked=0;
                    bool Settled()
                    {
                        if (Array.Exists(squad.People,p=>p.Inside && p.Mobile && p.Post<0))
                            for (int i=0;i<8;i++,asked++)
                                game.SuppressAreaOrder(unit,house.Center+new Vector2(Mathf.Cos(i*Mathf.PI/4),Mathf.Sin(i*Mathf.PI/4))*60,false);
                        return house.Side==-1;
                    }
                    Require(game.Wait(Settled,60),$"the house they had fought for is not theirs, luck {luck}");
                    Require(asked>0,$"everybody had a window at once, luck {luck}");
                }
            }
        }

        // A block with a yard, sixty metres across. One man upstairs sees half of it and never fires. A squad that has got in
        // finds him, however long the way round is and whoever of them is busy with him at the time.
        static string CityBlock()
        {
            var game=Town(District.Fallujah);
            var map=game.Map;
            foreach (int side in new[]{1,-1}) foreach (var team in game.Teams(side)) team.Isolated=true;
            var blocks=new List<Structure>(game.Structures);
            blocks.RemoveAll(b=>b.City==null || !b.CanAdapt || b.Levels!=1 || b.Side!=0 || !map.Routes.Reachable(Outside(b,9),b.Door,Travel.Foot));
            blocks.Sort((a,b)=>b.Radius.CompareTo(a.Radius));
            int longest=0;
            foreach (var house in blocks.GetRange(0,3))
            {
                var guard=Guard(game,house,i=>house.IsRoof(i));
                guard.NextRound=Never;
                foreach (var p in guard.Team.People) if (p!=guard) p.Health=Condition.Dead;
                var (squad,unit)=game.Stage(-1,Role.Line,Outside(house,9));
                foreach (var p in squad.People) p.Grenades=0;
                Require(game.Garrison(unit,house) && game.Wait(()=>house.Contested && house.Raid.Inside>0,90),$"{house.Name}: nobody got in");
                int from=game.Ticks;
                Require(game.Wait(()=>house.Side==-1,480),$"{house.Name}: {house.Raid?.Inside} men never found the last one, "+
                    $"{house.Raid?.Unseen.Count} places not looked at, given up {house.Raid?.Beaten}");
                longest=Mathf.Max(longest,game.Ticks-from);
            }
            return $"three city blocks of up to {2*blocks[0].Radius:F0} m searched to the last man, {longest/Production.TicksPerSecond} s at most";
        }

        // The dead lie where they fell. Nobody is sent to stand on one, whichever part of him is in the way. Where there is a way
        // round them it is taken, and a man they lie all round steps over them.
        static void AmongTheFallen()
        {
            var (game,house)=WatchGame("Farm");
            var map=game.Map;
            Guard(game,house);
            var front=(house.Door-house.Center).normalized;
            var squad=game.StageCheck(-1,Role.Line,house.Door+front*9);
            var man=squad.Leader;
            Vector2 chosen=house.FormUp(man,map) ?? throw new Exception("no place beside the door");
            var fallen=game.StageCheck(1,Role.Line,house.Door+front*30).People;
            void Lay(Person p,Vector2 at,Vector2 facing)
            {
                p.Position=p.Previous=at;
                p.Facing=p.PreviousFacing=facing;
                p.Stance=Stance.Prone;
                p.Health=Condition.Dead;
            }
            // His legs reach across the place, his chest is a metre from it.
            Lay(fallen[0],chosen+front,front);
            Require(house.FormUp(man,map) is not Vector2 next || Skirmish.FromBody(next-fallen[0].Position,front).magnitude>=Skirmish.BodyGap,
                "sent to stand on a fallen man");

            // However the ring happens to lie about him and however tired he is.
            foreach (var (shut,turn,tired) in new[]{(false,0f,0f)}.Concat(
                from turn in new[]{0f,10,20,30,40} from tired in new[]{0f,.4f,.8f} select (true,turn,tired)))
            {
                (game,house)=WatchGame("Farm");
                map=game.Map;
                front=(house.Door-house.Center).normalized;
                var start=house.Door+front*20;
                man=game.StageCheck(-1,Role.Line,start).Leader;
                foreach (var p in man.Team.People) if (p!=man) Lay(p,start+front*40,front);
                var ring=game.StageCheck(1,Role.Line,start+front*30).People.Concat(game.StageCheck(1,Role.Line,start+front*30).People).ToArray();
                man.Position=man.Previous=start;
                man.Fatigue=tired;
                foreach (var team in game.Teams(1)) team.HoldFire=true;
                // Head to foot in a circle, or one of them across the straight way.
                for (int i=0;i<ring.Length;i++)
                {
                    var side=Person.Rotate(-front,turn+360f*i/8);
                    Lay(ring[i],shut && i<8 || i==0 ? start+side*1.9f : start+front*(45+3*i),Vector2.Perpendicular(side));
                }
                Require(game.Garrison(game.Desk(-1).Units[man.Team.Id],house),"the order was refused");
                bool over=false;
                game.AdvanceUntil(60*Production.TicksPerSecond,()=>man.Inside,()=>
                    over|=Array.Exists(ring,p=>Skirmish.FromBody(man.Position-p.Position,p.Facing).magnitude<.5f*Skirmish.BodyGap));
                Require(man.Inside,$"a man with the fallen {(shut ? "all round" : "in front of")} him never got to the door, ring turned {turn}, tiredness {tired}, {(man.Position-house.Door).magnitude:0.0} m left: {man.Duty} {man.Team.Response} short {man.Short} heard {man.Team.LastReceived} of {man.LastOrder}, {man.Health} {man.Position-start} from the start");
                Require(over==shut,shut ? "nobody lay in his way" : "he stepped over a fallen man with open ground beside him");
            }

            // The fallen lie all the way round the door, close to it or further out, and nothing else keeps a whole squad from going in.
            foreach (float far in new[]{2.2f,3.2f,5})
            {
                (game,house)=WatchGame("Farm");
                front=(house.Door-house.Center).normalized;
                var (six,group)=game.Stage(-1,Role.Line,house.Door+front*12);
                foreach (var team in game.Teams(1)) team.HoldFire=true;
                int bodies=Mathf.CeilToInt(Mathf.PI*far/1.7f)+1;
                var ring=new List<Person>();
                while (ring.Count<bodies) ring.AddRange(game.StageCheck(1,Role.Line,house.Door+front*40).People);
                for (int i=0;i<ring.Count;i++)
                {
                    var away=Person.Rotate(front,-90+180*(i+.5f)/bodies);
                    Lay(ring[i],i<bodies ? house.Door+away*far : house.Door+front*(45+2*i),Vector2.Perpendicular(away));
                }
                Require(game.Garrison(game.Desk(-1).Units[six.Id],house),"the order was refused");
                int took=0;
                for (;took<60*Production.TicksPerSecond && !six.People.All(p=>p.Inside);took++) game.Tick();
                Require(six.People.All(p=>p.Inside),$"{six.People.Count(p=>p.Inside)} of 6 got in past a ring of the fallen {far} m from the door");

                // Go back through the same blocked doorway. A wider ring is out in the yard.
                if (!house.BesideDoor(ring[0].Position)) continue;
                Require(game.Move(group,house.Door+front*12),"refused the order to leave");
                var crossed=new HashSet<Person>();
                bool Clear(Person p) => !p.Inside && !house.BesideDoor(p.Position) && !p.StepsOver(game.Ticks);
                for (int tick=0;tick<60*Production.TicksPerSecond && !six.People.All(Clear);tick++)
                {
                    game.Tick();
                    foreach (var p in six.People)
                        if (!p.Inside && p.StepsOver(game.Ticks)) crossed.Add(p);
                }
                Require(crossed.Count==six.People.Length && six.People.All(Clear),
                    $"{crossed.Count} stepped over the fallen on exit, {six.People.Count(Clear)} cleared the door");
            }
        }

        // The attack is broken off before the rush. The squads who were to make it still have the house in view, and when the
        // last guard can fight no more the player hears of it, once and from one of them. They don't go in by themselves.
        static void WordOfAnEmptyHouse()
        {
            foreach (bool sent in new[]{false,true})
            {
                var (game,house)=WatchGame("Farm");
                var map=game.Map;
                var guard=Guard(game,house);
                foreach (var team in game.Teams(1)) team.HoldFire=true;
                var squad=game.StageCheck(-1,Role.Line,Outside(house,24));
                squad.HoldFire=true;
                var desk=game.Desk(-1);
                var unit=desk.Units[squad.Id];
                squad.NextReport=game.Ticks;
                game.AdvanceSeconds(3);
                unit.Busy=false;
                squad.HoldFire=false;
                desk.Receive(new Sighting(guard,game.Ticks,"Check"),game.Ticks);
                Require(game.AssaultOrder(new List<Group> { unit },house)==null,"the attack was refused");
                foreach (var p in squad.People.Skip(1).Take(4)) p.Wound(true,game.Ticks);
                Require(game.Wait(()=>unit.Assault==null,10) && desk.Log.Any(d=>d.Kind==DeskUpdate.AttackStopped) &&
                    house.Side==1 && guard.Mobile,"the attack was not broken off");
                foreach (var team in game.Teams(-1)) team.HoldFire=true;
                int Words() => desk.Log.Count(d=>d.Kind==DeskUpdate.Unoccupied && d.Text.Contains(house.Name));
                game.AdvanceSeconds(5);
                Require(Words()==0,"reported empty with a guard at his window");
                if (sent) Require(game.Move(unit,Outside(house,40)),"the order to go elsewhere was refused");
                guard.Eject(map,game.Ticks);
                guard.Health=Condition.Dead;
                game.AdvanceSeconds(30);
                Require(Words()==(sent ? 0 : 1),sent ? "a squad sent elsewhere still watches the house" : $"told {Words()} times that nobody is left in there");
                Require(house.Side==0 && squad.Garrison==null,"they went in without an order");
            }
        }

        // The enemy has the house. Two men land, the aircraft waits over them until the fight is settled, then the rest
        // come down or fly away with it. A fight that stays open lasts as long as the fuel.
        static string HeldRoof()
        {
            foreach (var end in new[]{RoofState.Won,RoofState.Lost,RoofState.Underway}) DropOnHeld(end);
            WaitForRope();
            return "drops on a held roof won, lost and left open";
        }

        // The fight ends while two of them wait at the parapet and cannot get down the rope. The one who was driven out stays
        // in the house, the one who has been sent elsewhere takes the stairs.
        static void WaitForRope()
        {
            var (game,house)=WatchGame();
            game.StageEncounter(0);
            var map=game.Map;
            var guard=Guard(game,house);
            foreach (var team in game.Teams(1)) team.HoldFire=true;
            var men=new Person[2];
            for (int i=0;i<2;i++) Rope(game,house,men[i]=game.StageCheck(-1,Role.Line,map.Opposite).Leader,2*i-1);
            men[0].GiveGround(map,game.Ticks);
            Require(game.Move(game.Desk(-1).Units[men[1].Team.Id],map.Opposite),"the order to leave was refused");
            // Somebody stands where the rope comes down.
            var below=game.StageCheck(-1,Role.Line,map.Opposite).People;
            bool Waiting(Person p) => p.OnDeck && p.OnWayOut && p.Planted;
            void Tick()
            {
                for (int i=0;i<2;i++)
                    if (house.RopeAt(house.Mark(house.RopePost(men[i]))) is var (foot,_)) below[i].Position=below[i].Previous=foot;
                game.Tick();
            }
            for (int i=0;i<20*Production.TicksPerSecond && !Array.TrueForAll(men,Waiting);i++) Tick();
            Require(Array.TrueForAll(men,Waiting) && house.Contested,$"they do not wait at the parapet: {State(men[0])}; {State(men[1])}");
            guard.Eject(map,game.Ticks);
            guard.Health=Condition.Dead;
            for (int i=0;i<30*Production.TicksPerSecond && !(house.Raid==null && men[0].AtPost);i++) Tick();
            string State(Person p) => $"{p.Health} {p.IndoorPosition ?? "outside"} at {p.Lift:0.0} m, place {p.Post}, at it {p.AtPost}, leaving {p.OnWayOut}";
            Require(house.Raid==null && men[0].AtPost && house.Holders[men[0].Post]==men[0] && !men[1].Inside && house.Side==-1,
                $"left on the roof after the fight: {State(men[0])}; {State(men[1])}; the fight is {(house.Raid==null ? "over" : "still open")} and {house.Side} has the house");
        }

        // What can be seen in a house, and where to stand at its door, is the same for whoever has asked before a change and
        // for whoever asks for the first time after it.
        static void HouseMemory()
        {
            var changes=new (string what,Action<Structure,Battlefield> make)[]
            {
                ("the door gave way",ForceOpen),
                ("bags were put up",(b,_)=>b.Fortification=1),
                ("the windows were boarded up",(b,_)=>b.Fortification=Structure.Fortified),
                ("a hole was shot in the wall",(b,_)=>b.StrikeWall(b.Port(0).World(b.Foundation+b.Floor+1.4f),1,1)),
                ("half of it was gone",(b,_)=>b.Integrity=.4f),
                ("it fell",(b,_)=>b.Integrity=0),
                ("sandbags were laid in front of it",(b,map)=>
                {
                    var ahead=(b.Door-b.Center).normalized;
                    var along=Vector2.Perpendicular(ahead);
                    map.Fence(Works.Sandbags,b.Door+ahead*1.5f+along*1.5f,b.Door+ahead*1.5f+along*6);
                }),
            };
            foreach (var district in new[]{District.RedSalt,District.Foundry})
                foreach (var (what,make) in changes)
                {
                    var layout=Vale.Load(district);
                    Battlefield early=new(layout), late=new(layout);
                    var models=new HashSet<string>();
                    for (int k=0;k<early.Structures.Count;k++)
                    {
                        Structure asked=early.Structures[k], fresh=late.Structures[k];
                        if (!asked.CanAdapt || !models.Add(asked.Model)) continue;
                        See(asked,early);
                        make(asked,early);
                        make(fresh,late);
                        Require(See(asked,early)==See(fresh,late),$"{asked.Model}: still remembers what was seen before {what}");
                    }
                    Require(models.Count>5,"too few houses to look into");
                }

            string See(Structure b,Battlefield map)
            {
                var seen=new System.Text.StringBuilder();
                foreach (var (at,_) in b.DoorPlaces(map)) seen.Append(at.x).Append(' ').Append(at.y).Append(' ');
                for (int i=0;i<b.Holders.Length;i++)
                    for (int k=0;k<b.Holders.Length;k++) seen.Append(b.Overlooks(b.Mark(i),b.Mark(k)) ? '1' : '0');
                return seen.ToString();
            }
        }

        // A guard goes in, and an enemy at the door forces it.
        static void ForceOpen(Structure house,Battlefield map)
        {
            var guard=new Section(900,1,Role.Line,"Guard",house.Door,-1,map,5000).Leader;
            Require(guard.Hold(map,house,1),house.Model+": the guard was refused");
            for (int t=1;t<60*Production.TicksPerSecond && !guard.AtPost;t++) guard.Step(map,t);
            house.Census();
            var raider=new Section(901,-1,Role.Line,"Raider",house.Door,-1,map,5100).Leader;
            KickIn(house,map,raider,1);
        }

        static void KickIn(Structure house,Battlefield map,Person raider,int tick)
        {
            Require(house.Besiege(raider,map,tick) && house.DoorRemains,house.Model+": no door to force");
            for (int end=tick+20*Production.TicksPerSecond;!house.ForceDoor(tick);tick++) Require(tick<end,house.Model+": the door does not give way");
        }

        // Two machines play the same battle. On one of them the player looks at the places beside a door before it is forced.
        static void PlannedDoor()
        {
            Skirmish host=Stage(looks:true), peer=Stage(looks:false);
            for (int i=0;i<40*Production.TicksPerSecond;i++)
            {
                Require(host.LanFingerprint()==peer.LanFingerprint() && host.StateHash()==peer.StateHash(),
                    $"looking at a door changed the battle after {i/20f:0.0} s");
                host.Tick();
                peer.Tick();
            }

            static Skirmish Stage(bool looks)
            {
                var (game,house)=WatchGame("Farm");
                var map=game.Map;
                Guard(game,house);
                if (looks) house.DoorPlaces(map);
                KickIn(house,map,game.StageCheck(-1,Role.Line,house.Door).Leader,game.Ticks);
                var squad=game.StageCheck(-1,Role.Line,Outside(house,9));
                Require(game.Garrison(game.Desk(-1).Units[squad.Id],house),"the squad was refused");
                return game;
            }
        }

        // A transport with a squad beside it on empty desert, and one house with a flat roof to put them down on.
        static (Skirmish game,Structure house,Section carrier,Section squad) Aircraft(Faction army)
        {
            var layout=Vale.Load(District.RedSalt);
            var yard=Skirmish.Home(layout,1)+new Vector2(130,70);
            Array.Clear(layout.levels,0,layout.levels.Length);
            layout.props=new[]{new Vale.Prop { model="PostOffice",x=yard.x+70,z=yard.y+60,yaw=31,radius=4,size=1 }};
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,teamCount:2,alderFaction:army));
            game.StageEncounter(0);
            return (game,game.Structures.Single(b=>b.RoofAccess),game.StageCheck(1,Role.BlackHawk,yard),game.StageCheck(1,Role.Line,yard+Vector2.right*16));
        }

        static void DropOnHeld(RoofState end)
        {
            var (game,house,carrier,squad)=Aircraft(Faction.Frontier);
            var pilot=carrier.Leader;
            Vector2 yard=pilot.Position, at=house.Center;
            // More than come down before the first of them is in the fight.
            var second=game.StageCheck(1,Role.Line,yard+Vector2.right*16+Vector2.up*8);
            var men=squad.People.Concat(second.People).ToArray();
            var unit=game.Groups[carrier.Id];
            Require(game.Board(game.Groups[squad.Id],unit)==null && game.Board(game.Groups[second.Id],unit)==null &&
                game.Wait(()=>squad.Riding==carrier && second.Riding==carrier && game.SeatsUsed(unit)==men.Length,90),
                "squad for the held roof failed to board");
            var enemy=game.StageCheck(-1,Role.Line,Outside(house,4));
            Require(game.Garrison(game.Desk(-1).Units[enemy.Id],house) && game.Wait(()=>house.Side==-1 && enemy.People.All(p=>p.Inside),60),"enemy did not take the house");
            // This is about the roof. On the way there six rifles shoot the transport down every other time.
            enemy.HoldFire=true;
            // Beside the house with only the ropes over its roof, the player reads the same odds as from right above it.
            var nose=house.RopeDrop.nose;
            var beside=house.ToWorld(new Vector2(0,-house.Half.y-.5f));
            Require(game.Move(unit,beside,arrival:nose) && game.Wait(()=>pilot.Airborne && (pilot.Position-beside).magnitude<.2f && pilot.Velocity==default &&
                (unit.Position-pilot.Position).magnitude<.1f && Vector2.Dot(pilot.Facing,nose)>.99f,90),"transport did not reach the side of the held house");
            Require(game.Map.StructureAt(pilot.Position,0)==null && game.ForecastLanding(unit)!=null,"no odds with the ropes over a held roof");
            Require(game.Move(unit,at) && game.Wait(()=>pilot.Airborne && pilot.Position==at && pilot.Velocity==default,60),"transport did not reach the held house");
            enemy.HoldFire=false;
            // Nobody drops among guards on the roof. The aircraft says so and keeps everybody aboard.
            if (enemy.People.Any(p=>p.OnDeck))
                Require(game.Unload(unit)==null && game.Wait(()=>carrier.Reply==OrderReply.Unreachable,30) && men.All(p=>p.Aboard) &&
                    carrier.Response.StartsWith("Enemy on the roof"),"dropped among guards: "+carrier.Response);
            foreach (var p in enemy.People) if (p.OnDeck) { p.Eject(game.Map,game.Ticks); p.Health=Condition.Dead; }
            house.Census();
            Require(house.Side==-1 && game.Unload(unit)==null && game.Wait(()=>men.Count(p=>p.Descent!=null)==2,30),$"nobody went down to the held roof: {carrier.Response}, air {pilot.Airborne} {pilot.Position-at} land {pilot.Flight.Land} building {game.Map.StructureAt(pilot.Position,0)?.Name}, house {house.Side} open {house.RoofOpen(1)} room {house.DeckRoom(1)} fight {house.RoofFight(1)}, {men.Count(p=>p.Aboard)} aboard, {men.Count(p=>p.Descent!=null)} on ropes");
            string State() => $"{house.RoofFight(1)}, {men.Count(p=>p.Aboard)} aboard, {men.Count(p=>p.Descent!=null)} on ropes, {men.Count(p=>p.Inside)} inside, {carrier.Reply} {carrier.Response}";
            Require(game.Wait(()=>men.Any(p=>p.Inside),20) && house.RoofFight(1)==RoofState.Underway && house.Raid.Above,"men on a held roof are not in a fight: "+State());
            Require(men.Any(p=>p.Aboard && p.Descent==null),"nobody is left aboard over the fight: "+State());
            if (end==RoofState.Won)
            {
                foreach (var p in enemy.People) if (p.Inside) { p.Wound(true,game.Ticks); p.Eject(game.Map,game.Ticks); }
                house.Census();
                int up=men.Count(p=>p.Aboard);
                Require(game.Wait(()=>carrier.Accepted.Purpose!=MovePurpose.Unload,60) && squad.Riding==null && squad.Garrison==house && house.Side==1 &&
                    (men.Count(p=>p.Aboard)<up || carrier.Response.StartsWith("No room in")),"the rest did not follow after the fight was won: "+State());
                return;
            }
            if (end==RoofState.Underway)
            {
                pilot.Flight.Fuel=1.01f*Laws.ReturnFuel(carrier.Vehicle.Airframe,0);
                int aboardThen=0;
                Require(game.Wait(()=>{ if (!pilot.Flight.Land) aboardThen=men.Count(p=>p.Aboard && p.Descent==null); return pilot.Flight.Land; },120) &&
                    men.Count(p=>p.Aboard)==aboardThen,"aircraft waited past its fuel, or dropped men on leaving: "+State());
                Require(game.Wait(()=>!pilot.Airborne,120) && pilot.Mobile && !pilot.Flight.Falling && pilot.Flight.Fuel>0 &&
                    (pilot.Position-at).magnitude>carrier.Vehicle.Airframe.Length && men.All(p=>p.Descent==null || p.Descent.OffRoof),
                    $"aircraft did not land clear of the house: {pilot.Flight.Fuel:0} kg, {(pilot.Position-at).magnitude:0} m, "+State());
                return;
            }
            // Nobody follows a beaten squad down.
            Require(game.Wait(()=>{ foreach (var p in men) if (!p.Aboard) p.Wound(true,game.Ticks); return house.RoofFight(1)==RoofState.Lost; },20),"beaten men still count as a fight: "+State());
            int aboard=men.Count(p=>p.Aboard);
            Require(game.Wait(()=>carrier.Accepted.Purpose!=MovePurpose.Unload,10) && aboard>0 && men.Count(p=>p.Aboard)==aboard &&
                carrier.Reply==OrderReply.Unreachable && carrier.Response.StartsWith("Roof lost"),"aircraft did not give up a lost roof: "+State());
            // As on approach, keep rifle hits from diverting the transport for repairs on the way out.
            enemy.HoldFire=true;
            Require(men.All(p=>p.Team.DropRoof==null || !p.Aboard) && game.Move(unit,yard) && game.Wait(()=>pilot.Position==yard,60) &&
                men.Count(p=>p.Aboard)==aboard,$"the rest did not fly away: {(pilot.Position-yard).magnitude:0.0} m short, moving {pilot.Velocity.magnitude:0.0} m/s, "+State());
        }

        // Both landing points become occupied on the first pass. The crew stops, moves over
        // with the remaining passengers and gets a fresh order for a roof on the way.
        static void InterruptedDrop()
        {
            var (game,house,carrier,squad)=Aircraft(Faction.Union);
            var pilot=carrier.Leader;
            var men=squad.People;
            var unit=game.Groups[carrier.Id];
            void Drop(Vector2 goal)
            {
                Require(game.Move(unit,goal) && game.Wait(()=>pilot.Airborne && pilot.Position==goal && pilot.Velocity==default,60),
                    "transport failed to reach the drop");
                Require(game.Unload(unit)==null && game.Wait(()=>pilot.HasRopers,30),"new unload failed to put men on the ropes");
            }
            Require(game.Board(game.Groups[squad.Id],unit)==null &&
                game.Wait(()=>squad.Riding==carrier && game.SeatsUsed(unit)==men.Length,90),"interrupted drop failed to board");
            Drop(pilot.Position+Vector2.right*70);
            var pair=Array.FindAll(men,p=>p.Descent!=null);
            Require(pair.Length==2,"expected one man at each door");
            float start=pair[0].ClimbRise;
            int tick=game.Ticks;
            foreach (var man in pair) man.Wound(true,tick);
            for (int i=0;i<Production.TicksPerSecond;i++)
            {
                game.Tick();
                float elapsed=(game.Ticks-tick)*Skirmish.Step;
                Require(pair.All(p=>p.Descent is { Falling:true } && p.Carrier==carrier && pilot.Bench[p.Seat]==p &&
                        p.Health==Condition.Unable && Mathf.Abs(p.ClimbRise-start+.5f*Shell.Gravity*elapsed*elapsed)<.001f) &&
                    men.Count(p=>p.Aboard)==men.Length-2,"casualty lost height, health or seat before impact, or another man stepped off");
                var motion=new Motion(pair[0],1,game.Ticks);
                Require(Mathf.Abs(motion.Lift-pair[0].ClimbRise-game.Map.PhysicalHeight(pair[0].Position))<.001f,
                    "falling casualty shown above or below his actual position");
            }
            Require(game.Wait(()=>!pilot.HasRopers,2) && pair.All(p=>p.Carrier==null && p.Seat<0 && p.ClimbRise==0 &&
                    p.Health==Condition.Unable && p.Bleeding>0) && squad.DoorBlocked==game.Ticks,
                "touchdown did not release both seats and start one wait for the blocked field");
            int deadline=squad.DoorBlocked+10*Production.TicksPerSecond;
            Require(game.Wait(()=>game.Ticks==deadline-1,10) && squad.Dismounting && carrier.Accepted.Purpose==MovePurpose.Unload,
                "drop ended before the landing wait expired");
            var over=pilot.Position;
            int seated=men.Length-2;
            game.Tick();
            Require(!squad.Dismounting && squad.DoorBlocked==0 && carrier.Accepted.Purpose==MovePurpose.Unload &&
                pilot.Goal!=over && Skirmish.NearPlace(over,pilot.Goal),"blocked landing did not send the crew to a free spot close by");
            // A new order wins while it moves over, and everybody still seated goes along.
            Require(squad.Riding==carrier && !pilot.HasRopers && pilot.Bench.Count(p=>p!=null)==seated,"moving over lost a seated passenger");

            Drop(house.Center);
            var rider=Array.Find(men,p=>p.Descent!=null);
            int post=rider.Post;
            Require(squad.DropRoof==house && post>=0 && house.Holders[post]==rider,"retry did not reserve a roof post");
            game.AdvanceTicks(Production.TicksPerSecond/2);
            float height=rider.ClimbRise;
            rider.Wound(true,game.Ticks);
            game.Tick();
            Require(rider.Descent is { Falling:true } && rider.ClimbRise<height && rider.ClimbRise>height-1 &&
                rider.Building==null && house.Holders[post]!=rider,"falling rider kept his post or disappeared above the deck");
            Require(game.Wait(()=>rider.Descent==null,3) && rider.Health==Condition.Unable && !rider.Inside &&
                !house.Contains(rider.Position) && rider.Carrier==null,"roof casualty stranded in the house or aircraft");
            Require(game.Wait(()=>squad.Riding==null,30) && squad.Garrison==house && !squad.Dismounting &&
                pilot.Bench.All(p=>p==null) && men.All(p=>p.Carrier==null && p.Descent==null) &&
                house.Holders.All(p=>p==null || p.Inside && p.Building==house),"retry left occupied seats or orphan roof posts");
        }

        // The picture keeps the roof on for whoever comes by air, from the order until the first of them is below it.
        // For a squad that is set down beside the house to walk in, it does not.
        static void RoofStaysOn()
        {
            foreach (bool byAir in new[]{true,false})
            {
                var (game,house,carrier,squad)=Aircraft(Faction.Union);
                var men=squad.People;
                var unit=game.Groups[carrier.Id];
                var riders=new List<Group> { game.Groups[squad.Id] };
                Require(game.Board(riders[0],unit)==null && game.Wait(()=>squad.Riding==carrier && men.All(p=>p.Aboard),90),"the squad for the roof never got in");
                Require(game.Crowd(house)==(0,0),"men count for a house nobody was sent to");
                var stop=byAir ? house.Center : house.Door+(house.Door-house.Center).normalized*25;
                Require(game.DropOff(unit,riders,stop,stop,house,false)==null,"drop refused");
                bool hung=false,lower=false;
                Require(game.Wait(() =>
                {
                    var (above,below)=game.Crowd(house);
                    hung|=men.Any(p=>p.Descent!=null);
                    int inside=men.Count(p=>p.Inside && p.Building==house && !p.OnDeck);
                    lower|=inside>0;
                    Require(below==inside && above==(byAir ? men.Length-inside : men.Count(p=>p.OnDeck)),
                        $"{(byAir ? "by air" : "on foot")}: {above} above and {below} below with {inside} of {men.Length} below the roof");
                    return squad.Riding==null && men.All(p=>p.Inside);
                },150) && hung,$"the squad never came in {(byAir ? "by air" : "on foot")}: {carrier.Response}, {squad.Response}");
                Require(game.Wait(()=>lower || game.Crowd(house).below>0,60),"nobody went below the roof");
            }
        }

        // Who goes up on a roof, who is left at the windows, and what a shell up there does to that.
        // A squad leaves every kind of flat roof on one rope over the parapet. One of them is hit on the way down.
        static string RoofRope()
        {
            int kinds=0,longest=0;
            float highest=0;
            foreach (var district in new[]{District.RedSalt,District.Foundry})
            {
                var seen=new HashSet<string>();
                while (true)
                {
                    var game=Town(district);
                    var map=game.Map;
                    Vector2 top=default,foot=default,goal=default;
                    var house=game.Structures.FirstOrDefault(b=>
                    {
                        if (!b.RoofAccess || seen.Contains(b.Model) || (b.Door-map.Opposite).sqrMagnitude<400*400) return false;
                        foreach (var side in new[]{Vector2.up,Vector2.down,Vector2.left,Vector2.right})
                        {
                            float reach=side.x!=0 ? b.Half.x : b.Half.y;
                            top=b.ToWorld(side*(reach-.55f)); foot=b.ToWorld(side*(reach+.6f)); goal=b.ToWorld(side*(reach+8));
                            if (map.Routes.OpenSegment(foot,goal,Travel.Foot)) return true;
                        }
                        return false;
                    });
                    if (house==null) break;
                    seen.Add(house.Model);
                    var team=game.StageCheck(1,Role.Line,goal);
                    var men=team.People;
                    void Land(Person p)
                    {
                        p.TravelWith(top,house.RopeDrop.nose);
                        --p.LastOrder;
                        Require(p.LandOnRoof(map,game.Ticks,house),house.Model+": not on the deck");
                    }
                    Land(men[0]);
                    float deck=house.DeckHeight(map);
                    var hash=game.LanFingerprint();
                    var hit=men[2];
                    // Patched up at the foot of the rope, he goes on like the others, and whoever saw to him as well. In a match
                    // the squad's order takes them along.
                    var late=new HashSet<Person> { hit };
                    void Follow()
                    {
                        if (hit.Helper!=null) late.Add(hit.Helper);
                        foreach (var p in late)
                            if (p.Mobile && !p.Inside && p.Descent==null && p.Duty==Duty.Waiting && p.CarePartner==null &&
                                (p.Position-foot).sqrMagnitude<=1) p.Accept(map,goal,team.LastOrder);
                    }
                    int next=0,start=game.Ticks,last=-1;
                    bool felled=false;
                    while (game.Ticks-start<60*Production.TicksPerSecond && (next<men.Length || Array.Exists(men,p=>p.Descent!=null)))
                    {
                        // He would not stay on the deck without an order. Bring him up when the rope is free again.
                        if (next<men.Length && men[next].Lift!=house.RoofLevel && game.Ticks-last>=Production.TicksPerSecond &&
                            !Array.Exists(men,p=>p.Descent is { Falling:true })) Land(men[next]);
                        if (next<men.Length && men[next].Inside && game.RopeDown(men[next],top,foot,goal))
                        {
                            var p=men[next++];
                            Require(last<0 || game.Ticks-last>=Production.TicksPerSecond,house.Model+": two men went over within a second");
                            last=game.Ticks;
                            if (next==1)
                            {
                                Land(men[next]);
                                Require(!game.RopeDown(men[next],top,foot,goal) && men[next].Inside,house.Model+": the next man did not wait for his second");
                            }
                            Require(!p.Inside && p.Building==null && p.Post<0 && game.LanFingerprint()!=hash,house.Model+": still in the house, or the shared state misses the rope");
                            Require(Mathf.Abs(new Motion(p,1,game.Ticks).Lift-deck)<.01f,house.Model+": the rope does not begin on the deck");
                        }
                        int loaded=0;
                        foreach (var p in men)
                        {
                            if (p.Descent is not { } slide) continue;
                            ++loaded;
                            var pose=new Motion(p,1,game.Ticks,true,true,true);
                            Require(Mathf.Abs(pose.Lift-map.PhysicalHeight(foot)-p.ClimbRise)<.01f,$"{house.Model}: drawn {pose.Lift-map.PhysicalHeight(foot)} m up, hit at {p.ClimbRise}");
                            Require((pose.RopeAt-foot).magnitude<=Laws.RopeGrip+.001f && !Look.Hidden(p) && !p.WeaponAvailable,house.Model+": rope moved, or its man hidden or shooting");
                            highest=Mathf.Max(highest,pose.Lift-deck);
                        }
                        Require(loaded*Laws.UH60M.PassengerKg<=Laws.RopeLimitKg,house.Model+": too many on one rope");
                        if (hit.Descent is { Rise:>1 } fall && fall.Rise<fall.Drop-1 && hit.Mobile) hit.Wound(true,game.Ticks);
                        if (felled) Follow();
                        game.Tick();
                        felled|=hit.Descent==null && !hit.Mobile && !hit.Inside && (hit.Position-foot).sqrMagnitude<.01f;
                    }
                    Require(next==men.Length && Array.TrueForAll(men,p=>p.Descent==null && !p.Inside && !p.Aboard),$"{house.Model}: somebody never came down, {next} went, "+string.Join(", ",men.Select(p=>$"{p.IndoorPosition ?? "outside"} {p.Lift:0.0} {p.Health}")));
                    Require(felled,house.Model+": the man who was hit is not at the foot of the rope");
                    longest=Mathf.Max(longest,game.Ticks-start);
                    for (int i=0;i<10*Production.TicksPerSecond || hit.Helper!=null && i<60*Production.TicksPerSecond;i++) { Follow(); game.Tick(); }
                    for (int i=0;i<10*Production.TicksPerSecond;i++) { Follow(); game.Tick(); }
                    foreach (var p in men)
                        if (p!=hit) Require(p.Health==Condition.Fit && (p.Position-foot).sqrMagnitude>1,$"{house.Model}: {p.Slot} did not walk on, {p.Health}");
                    ++kinds;
                }
            }
            Require(kinds>0 && Mathf.Abs(highest-ShotPath.FlatParapet)<.1f,$"nobody climbed the parapet: {highest:0.00} m");
            return $"squads left {kinds} kinds of flat roof by rope within {longest/20f:0.0} s";
        }

        static string RoofWatch()
        {
            {
                var (battle,house)=WatchGame();
                var lookout=Guard(battle,house,house.IsRoof);
                var crew=battle.StageCheck(-1,Role.Mortar,battle.Map.Opposite);
                foreach (var p in lookout.Team.People) if (p!=lookout) p.Position=p.Previous=battle.Map.Yard;
                var point=battle.ShellLanding(lookout.Position,out _);
                var shell=new Shell(default,point,-1,battle.Ticks,Skirmish.IncomingReactionTicks+2,false,false,false);
                battle.inbound.Add((battle.shells.Count,crew,null,crew.Leader));
                foreach (var (_,view) in battle.pictures) view.Shells.Add(shell);
                battle.Tick();
                Require(battle.Desk(1).Units[lookout.Team.Id].IncomingAt==battle.Ticks,"no incoming call on the roof");
                Require(lookout.GrenadeCoverUntil>shell.Explosion,"the roof lookout missed the incoming call");
            }
            int houses=0, back=0;
            foreach (var district in new[]{District.RedSalt,District.Foundry})
            {
                var game=Town(district);
                var map=game.Map;
                var models=new HashSet<string>();
                var watches=new List<(Structure house,Person[] men)>();
                foreach (var b in game.Structures)
                {
                    // Well away from the enemy, so that nothing but the shelling moves them.
                    if (!b.RoofAccess || b.Capacity<8 || (b.Door-map.Opposite).sqrMagnitude<400*400 ||
                        Array.Exists(b.Holders,p=>p!=null) || !models.Add(b.Model)) continue;
                    ++houses;
                    Person[] Enter(Role role,int side=1)
                    {
                        var men=new Section(900+houses,side,role,"Lookout",b.Door,-1,map,5000+houses*10).People;
                        var shown=new int[men.Length];
                        b.PlanPosts(men,map,shown);
                        for (int i=0;i<men.Length;i++)
                            Require(GoIn(map,b,men[i]) && men[i].Post==shown[i],$"{b.Model}: {role} {i} shown at {shown[i]}, went to {men[i].Post}");
                        return men;
                    }
                    int Leave(Person[] men)
                    {
                        int up=Array.FindAll(men,p=>b.IsRoof(p.Post)).Length;
                        foreach (var p in men) p.LeaveRoom(map);
                        return up;
                    }
                    var squad=Enter(Role.Line);
                    Require(!b.IsRoof(squad[0].Post),b.Model+": the first man inside went up on the roof");
                    // Lookouts work from up there, however many of the squad do.
                    foreach (var role in new[]{Role.Scout,Role.Sniper,Role.Drone,Role.AntiArmor})
                    {
                        var men=Enter(role);
                        Require(role!=Role.AntiArmor || b.IsRoof(Array.Find(men,p=>p.Seeker).Post),b.Model+": the Javelin stayed below");
                        // Of a team of lookouts one goes up, of all the others in the house one in three.
                        bool Watches(Person p) => role!=Role.AntiArmor || p.Seeker;
                        int one=Array.FindAll(men,p=>Watches(p) && b.IsRoof(p.Post)).Length, rest=squad.Length+Array.FindAll(men,p=>!Watches(p)).Length;
                        int above=Array.FindAll(squad,p=>b.IsRoof(p.Post)).Length+Leave(men)-one;
                        Require(one==1 && above*3<=rest,$"{b.Model}: {one} of {role} on the roof and {above} of the {rest} others");
                    }
                    int up=Leave(squad);
                    Require(up is 1 or 2,$"{b.Model}: {up} of a squad on the roof");
                    b.Integrity=.45f;
                    Require(Leave(Enter(Role.Line))==0 && Leave(Enter(Role.Drone))==1 && Leave(Enter(Role.AntiArmor))==1,
                        $"{b.Model}: riflemen on a damaged roof, or no drone or missile from it");
                    b.Integrity=1;
                    var hash=game.LanFingerprint();
                    b.ClearRoof(1);
                    Require(game.LanFingerprint()!=hash,"the shared state misses a shelled roof");
                    Require(Leave(Enter(Role.Line))+Leave(Enter(Role.Drone))==0 && Leave(Enter(Role.Line,-1))>0,
                        $"{b.Model}: went up on a shelled roof, or told the other side about it");
                    var team=game.StageCheck(1,Role.Line,b.Door);
                    game.Desk(1).Units[team.Id].Busy=false;
                    Require(game.Garrison(game.Desk(1).Units[team.Id],b),b.Model+" refused a squad");
                    watches.Add((b,team.People));
                }
                int Aloft((Structure house,Person[] men) w) => Array.FindAll(w.men,p=>p.Mobile && p.Inside && p.Lift>=w.house.RoofLevel).Length;
                void Run(int seconds,System.Action each=null) =>
                    game.AdvanceTicks(seconds*Production.TicksPerSecond,each);
                Run(150);
                // Once it is over one or two go up. Nobody stays below who would clearly gain by it.
                foreach (var (house,men) in watches)
                {
                    int up=Aloft((house,men));
                    Require(!house.Shelled(men[0],house.Holders.Length-1) && up<=2 && (up>0 ||
                        Array.TrueForAll(men,p=>house.Improves(p,map).gain<Structure.Settled)),$"{house.Model}: {up} went up once the shelling was over");
                }
                var upthere=watches.FindAll(w=>Aloft(w)>0);
                Require(upthere.Count>0,"nobody went up anywhere once the shelling was over");
                // Light cannon doesn't move them. A mortar bomb does, on the deck as well as on the head of the stair in its middle.
                foreach (var w in watches) game.Detonate(w.house.Center,BlastCharge.Autocannon);
                Run(12);
                foreach (var w in upthere) Require(Aloft(w)>0,$"{w.house.Model}: left the roof for a chip off the parapet");
                for (int i=0;i<watches.Count;i++)
                    game.Detonate(watches[i].house.ToWorld(new Vector2(i%2*(watches[i].house.Half.x-1.5f),0)));
                // Only the shelling is looked at here. What a fire does to the men inside is in FireChecks.
                foreach (var w in watches) w.house.Fire=null;
                const int comeDown=15;
                Run(comeDown);
                // Whoever sets out for it again is shelled again, and turns round at once. Only a wounded comrade brings
                // somebody up there, and each such pair comes down as quickly as the others did.
                int turned=0;
                var seenTo=new Dictionary<Person,int>();
                Run(150,() =>
                {
                    foreach (var (house,men) in watches)
                    {
                        int up=Aloft((house,men));
                        foreach (var p in men)
                        {
                            if (p.Helper?.InCare!=true || p.Lift<house.RoofLevel) continue;
                            // The shelling lasts as long as the dressing does, so they still have to come down after it.
                            seenTo[p]=game.Ticks;
                            house.ClearRoof(1);
                        }
                        Require(up<=2*Array.FindAll(men,p=>seenTo.TryGetValue(p,out int at) && game.Ticks-at<comeDown*Production.TicksPerSecond).Length,
                            $"{house.Model}: {up} on a roof under fire");
                        if (!Array.Exists(men,p=>p.Mobile && p.Relief>=0 && house.IsRoof(p.Relief))) continue;
                        Require(!house.Shelled(men[0],house.Holders.Length-1),house.Model+": still on his way to a roof under fire");
                        house.ClearRoof(1);
                        ++turned;
                    }
                });
                Require(turned>0,"nobody wanted to go back up");
                Run(150);
                foreach (var w in watches) if (Aloft(w)>0) ++back;
            }
            return $"{houses} kinds of roof: up go one or two of a squad and one of every team of lookouts, down again when it is shelled, and back later in {back}";
        }

        // Six men share the ground around a house of every kind: none of them could show the squad much more of it from
        // another window. They stay there and close the gap when one of them falls. When somebody shows up, everybody goes
        // who can be spared: the first one from wherever he is, and nobody after him who is the last to watch a side.
        static string SharedWatch()
        {
            int kinds=0, reports=0, joined=0;
            float missed=0;
            var shown=new float[2];
            foreach (var district in new[]{District.RedSalt,District.Foundry})
            {
                var game=Town(district);
                var map=game.Map;
                var models=new HashSet<string>();
                int tick=100;
                foreach (var b in game.Structures)
                {
                    if (!b.CanAdapt || b.Capacity<6 || Array.Exists(b.Holders,p=>p!=null) || !models.Add(b.Model)) continue;
                    ++kinds;
                    // The open ground all round, near and far, as far as it can be seen from the house at all.
                    var spots=new List<(Vector2 at,bool[] from)>();
                    for (int a=0;a<96;a++)
                    {
                        var ahead=(Vector2)(Quaternion.Euler(0,0,a/4*15)*Vector2.up);
                        float wall=0;
                        while (b.Contains(b.Center+ahead*wall)) wall+=.25f;
                        var at=b.Center+ahead*(wall+(a%4) switch { 0 => 3, 1 => 10, 2 => 30, _ => 75 });
                        if (!map.Size.Inside(at) || !map.Routes.Free(at,Travel.Foot)) continue;
                        var from=new bool[b.Holders.Length];
                        for (int i=0;i<from.Length;i++) from[i]=b.SafePost(i) && Look.Through(map,b,i,at,1.6f);
                        if (Array.Exists(from,seen=>seen)) spots.Add((at,from));
                    }
                    var men=new Section(900+kinds,1,Role.Line,"Watch",b.Door,-1,map,5000+kinds*10).People;
                    bool Watched(bool[] from,int post=-1,int other=-1) => Array.Exists(men,p=>p.Mobile && p.AtPost &&
                        (p.Post==post ? other>=0 && from[other] : from[p.Post]));
                    int Shown(int post=-1,int other=-1) => spots.FindAll(s=>Watched(s.from,post,other)).Count;
                    void Settled(string when)
                    {
                        int now=Shown(), best=now;
                        foreach (var p in men)
                            for (int i=0;i<b.Holders.Length && p.Mobile;i++)
                            {
                                if (b.Holders[i]!=null || !b.HasSill(i) || !b.SafePost(i)) continue;
                                int there=Shown(p.Post,i);
                                Require(b.HasSill(p.Post) || b.IsRoof(p.Post) || there<now,$"{b.Model} at {b.Center}: stands in an open gateway for nothing {when}");
                                best=Mathf.Max(best,there);
                            }
                        float gap=(best-now)/(float)spots.Count;
                        missed=Mathf.Max(missed,gap);
                        Require(gap<.15f,$"{b.Model} at {b.Center}: one man in another window would show {gap:P0} more {when}");
                        Require(Run(3600)==0,$"{b.Model} at {b.Center}: walked about {when}");
                    }
                    // How often somebody leaves his window meanwhile.
                    int Run(int ticks)
                    {
                        int changes=0;
                        for (int t=0;t<ticks;t++)
                        {
                            ++tick;
                            foreach (var p in men)
                            {
                                if (!p.Mobile) continue;
                                bool there=p.AtPost;
                                p.Previous=p.Position;
                                p.Step(map,tick);
                                if (there && !p.AtPost) ++changes;
                            }
                        }
                        return changes;
                    }
                    foreach (var p in men)
                        Require(GoIn(map,b,p),b.Model+" refused a man");
                    // The first two cannot watch everything. They look towards the enemy.
                    var outward=map.Outward(1,b.Center).normalized;
                    for (int side=0;side<2;side++)
                    {
                        var half=spots.FindAll(s=>Vector2.Dot((s.at-b.Center).normalized,side==0 ? outward : -outward)>.5f);
                        if (half.Count>0) shown[side]+=half.FindAll(s=>s.from[men[0].Post] || s.from[men[1].Post]).Count/(float)half.Count;
                    }
                    Run(900);
                    Settled("once all are in place");

                    var lost=men[0];
                    foreach (var p in men) if (Shown(p.Post)<Shown(lost.Post)) lost=p;
                    while (lost.Mobile) lost.Wound(true,tick);
                    Run(1200);
                    Settled("after the loss of a man");

                    // Somebody is reported where none of them looks, but two free windows would.
                    bool Two(bool[] from)
                    {
                        int free=0;
                        for (int i=0;i<from.Length;i++) if (from[i] && b.Holders[i]==null && b.HasSill(i) && b.SafePost(i)) ++free;
                        return free>1;
                    }
                    int blind=spots.FindIndex(s=>(s.at-b.Center).sqrMagnitude<40*40 && !Watched(s.from) && Two(s.from));
                    if (blind>=0)
                    {
                        ++reports;
                        var hash=game.LanFingerprint();
                        Require(Array.Exists(men,p=>p.Mobile && b.Round(p,map,tick,(spots[blind].at,null))>=0) &&
                            game.LanFingerprint()!=hash,$"{b.Model} at {b.Center}: nobody answers a report, or the shared state misses it");
                        Answer(spots[blind].at,spots[blind].from);
                    }
                    // Two of them have him in view already. That is no reason for a third to stand by.
                    int seen=spots.FindIndex(s=>(s.at-b.Center).sqrMagnitude<40*40 && Spare(s.from)>0 &&
                        Array.FindAll(men,p=>p.Mobile && p.AtPost && s.from[p.Post]).Length>1);
                    if (seen>=0)
                    {
                        ++joined;
                        Answer(spots[seen].at,spots[seen].from);
                    }

                    // Men with a free window to go to, not too far off, and no ground that they alone watch.
                    int Spare(bool[] from)
                    {
                        bool Free(int post)
                        {
                            for (int i=0;i<from.Length;i++)
                                if (from[i] && b.Holders[i]==null && b.HasSill(i) && b.SafePost(i) && Structure.Metre*b.Walk(post,i)<Structure.Shot) return true;
                            return false;
                        }
                        return Array.FindAll(men,p=>p.Mobile && p.AtPost && !from[p.Post] && Free(p.Post) &&
                            !spots.Exists(s=>s.from[p.Post] && !Array.Exists(men,o=>o!=p && o.Mobile && o.AtPost && s.from[o.Post]))).Length;
                    }
                    // The four sides of the house, by the ground in front of them.
                    int Guarded()
                    {
                        int sides=0;
                        foreach (var s in spots)
                        {
                            var way=b.ToLocal(s.at);
                            if (Watched(s.from)) sides|=Mathf.Abs(way.x)>Mathf.Abs(way.y) ? way.x>0 ? 1 : 2 : way.y>0 ? 4 : 8;
                        }
                        return sides;
                    }
                    void Answer(Vector2 at,bool[] from)
                    {
                        int before=Guarded(), moves=0, able=Array.FindAll(men,p=>p.Mobile).Length;
                        for (int t=0;t<800;t++)
                        {
                            if (t%20==0) foreach (var p in men) if (p.Mobile) p.Hear(new Sighting(90,tick,"Street",at,Vector2.zero,Role.Line));
                            moves+=Run(1);
                            Require(Array.Exists(men,p=>p.Mobile && p.AtPost),$"{b.Model} at {b.Center}: nobody at a window during a report");
                        }
                        int bare=before&~Guarded();
                        Require(Watched(from) && Spare(from)==0 && (bare&(bare-1))==0 && moves<=able,
                            $"{b.Model} at {b.Center}: seen {Watched(from)}, {Spare(from)} to spare stood by, sides left bare {bare}, {moves} moves by {able} men for one report");
                    }
                    foreach (var p in men) p.Eject(map,tick);
                }
            }
            Require(shown[0]>1.5f*shown[1] && reports>4 && joined>0,
                $"the first two see {shown[0]/kinds:P0} of the ground towards the enemy and {shown[1]/kinds:P0} behind, {reports} reports, {joined} joined");
            return $"six men in each of {kinds} kinds of house: another window would show at most {missed:P0} more, the first two "+
                $"see {shown[0]/kinds:P0} of the ground towards the enemy and {shown[1]/kinds:P0} behind, {reports} reports answered, {joined} joined by those to spare";
        }

        // A ruin has fewer places than a squad has men. The rest neither block the way in nor stand about in the open,
        // unless one is on his way to a wounded comrade.
        static string NoRoom()
        {
            int ruins=0, over=0;
            // With nobody about there is cover for every one of them. In the other two battles the enemy's patrols come by.
            foreach (var (district,seed,quiet) in new[]{ (District.RedSalt,17,true),(District.Foundry,17,true),(District.RedSalt,5,false),(District.Foundry,10,false) })
            {
                var game=Vale.Load(district).Duel(seed:seed);
                if (quiet) foreach (var s in game.Sections(-1)) foreach (var p in s.People) if (p.Health!=Condition.Dead) p.Die(game.Map,game.Ticks);
                game.StagePatrolsAtHome();
                var teams=new List<(Structure ruin,Section team)>();
                foreach (var b in game.Structures)
                {
                    if (!b.Holdable || b.Shell==null || b.Shell.stands.Length is 0 or >5 ||
                        teams.Exists(t=>t.ruin.Model==b.Model || (t.ruin.Center-b.Center).sqrMagnitude<60*60)) continue;
                    if (!b.Collapsed)
                    {
                        b.Integrity=.01f;
                        b.PendingDamage=1;
                        Require(game.Wait(()=>b.Collapsed,5),b.Model+" did not fall");
                    }
                    var team=game.StageCheck(1,Role.Line,b.Door+(b.Door-b.Center).normalized*12);
                    game.Desk(1).Units[team.Id].Busy=false;
                    Require(game.Garrison(game.Desk(1).Units[team.Id],b),b.Model+": the ruin refused a squad");
                    teams.Add((b,team));
                }
                game.AdvanceTicks(40*Production.TicksPerSecond);
                if (quiet) foreach (var (ruin,team) in teams)
                {
                    ++ruins;
                    foreach (var p in team.People)
                    {
                        if (!p.Mobile || p.Building!=ruin || p.Post>=0 || p.patient!=null) continue;
                        ++over;
                        Require(p.Sheltered && (p.Position-ruin.Door).sqrMagnitude>4,
                            $"{ruin.Model} at {ruin.Center}: no room for {p.Slot}, who stands {(p.Position-ruin.Door).magnitude:F1} m from the way in, in cover {p.Sheltered}");
                    }
                }
                // One gun after another finds them. Nobody who is hidden from the last one only stays put in front of the next.
                var still=new Dictionary<Person,(Vector2 at,int since)>();
                for (int i=0;i<45*Production.TicksPerSecond && !quiet;i++)
                {
                    game.Tick();
                    foreach (var (ruin,team) in teams)
                        foreach (var p in team.People)
                        {
                            bool open=p.Mobile && p.Health==Condition.Fit && p.Building==ruin && p.Post<0 && p.patient==null && p.Helper==null &&
                                !p.Sheltered && p.UnderFire(game.Ticks);
                            if (!open || !still.TryGetValue(p,out var was) || (p.Position-was.at).sqrMagnitude>1) still[p]=(p.Position,game.Ticks);
                            else Require(game.Ticks-was.since<10*Production.TicksPerSecond,
                                $"{ruin.Model} at {ruin.Center}: {p.Slot} stays in front of a gun for 10 s, {p.Duty}");
                        }
                }
            }
            Require(over>ruins,$"only {over} without a place at {ruins} ruins");
            return $"{over} men without a place at {ruins} ruins found cover clear of the way in";
        }

        // On the stairs people keep the share of their pace that was measured, and a soldier in a house walks by it.
        static string StairPace()
        {
            // Fujiyama and Tyler 2004, table 3, ages 25 to 60 in a hurry: riser, tread, metres a second up and down.
            // On the flat they walked at 1.84.
            foreach (var (riser,tread,up,down) in new[]{ (.185f,.230f,.78f,.87f),(.175f,.250f,.91f,.92f),(.157f,.267f,.97f,1.08f),(.152f,.332f,1.16f,1.18f) })
                Require(Mathf.Abs(1.84f*tread/Laws.Stairs(riser,tread)-up)<.05f && Mathf.Abs(1.84f*tread/Laws.Stairs(-riser,tread)-down)<.05f,
                    $"{1.84f*tread/Laws.Stairs(riser,tread):0.00} m/s up and {1.84f*tread/Laws.Stairs(-riser,tread):0.00} down a stair of {riser}/{tread} m, measured {up} and {down}");

            var (map,house)=WatchHouse();
            var p=new Section(0,-1,Role.Line,"Stair",house.Door,-1,map,1).Leader;
            Assign(map,house,p,1,house.IsRoof);
            int tick=0, climbing=0, descending=0;
            bool ledTurn=false;
            void Until(Func<bool> done,ref int stairs)
            {
                for (int i=0;i<900 && !done();i++)
                {
                    float lift=p.Lift;
                    var facing=p.Facing;
                    var from=p.Position;
                    p.Step(map,++tick);
                    house.KeepClear(map,tick);
                    if (p.Lift!=lift) ++stairs;
                    // His shoulders start round a corner while his feet still follow the straight hall.
                    else if (p.Inside && p.OnTheMove && Vector2.Dot(facing,(p.Position-from).normalized)>.9995f &&
                        Vector2.Dot(facing,p.Facing)<.9995f) ledTurn=true;
                }
                Require(done(),"never got up or down the stairs");
            }
            Until(()=>p.AtPost,ref climbing);
            Require(ledTurn,"turned only after walking past the corner of the hall");
            Require(p.Accept(map,house.Door+Vector2.down*12,2),"refused to come down");
            Until(()=>!p.Inside,ref descending);
            // Two storeys. His pace on the flat indoors is about two metres a second.
            float storey=climbing*Skirmish.Step/2, back=descending*Skirmish.Step/2;
            Require(storey>3.5f && storey<5 && back>3 && back<storey,$"a storey took {storey:0.0} s up and {back:0.0} s down");
            return $"a storey takes {storey:0.0} s up and {back:0.0} s down";
        }

        // One stair, two people. Whoever is on it has it, the other one waits where he is of use or out of the way.
        static void StairTraffic()
        {
            var (map,house)=WatchHouse();
            var goal=house.Door+Vector2.down*12;
            int tick=0, order=1;
            Person Man(int id,Role role)
            {
                var p=new Section(id,-1,role,"Stair",house.Door+Vector2.down*(3+2*id),-1,map,10*id).Leader;
                return p;
            }
            Traffic traffic=null;
            void Step(Person[] men)
            {
                ++tick;
                foreach (var p in men) p.Step(map,tick);
                if (house.Contested) house.Review(map,tick);
                house.KeepClear(map,tick);
                traffic.Watch(map,tick);
            }
            void Until(Func<bool> done,string failure,params Person[] men)
            {
                for (int i=0;i<900 && !done();i++) Step(men);
                Require(done(),failure);
                Require(traffic.Nearest>.35f,$"{failure}: walked through each other, {traffic.Nearest:0.00} m");
            }
            var top=Man(0,Role.Sniper);
            var next=Man(1,Role.Line);
            void SendUp(Person p,int level) => Assign(map,house,p,order,i=>house.Level(i)>=level);
            traffic=new Traffic(house,top,next);
            Require(top.Hold(map,house,order),"first man refused");
            Until(()=>top.AtPost,"never reached the roof",top);
            Require(house.IsRoof(top.Post),"first man missed the roof");

            // The way down is taken by somebody who is on his way up. The man on the roof stays on watch until it clears.
            SendUp(next,2);
            Until(()=>next.Lift>.6f,"second man never climbed",top,next);
            int post=top.Post;
            uint watching=top.ReactionFingerprint(tick);
            Require(top.Accept(map,goal,++order) && top.AtPost && top.IndoorPosition=="Leaving" && top.Post==post,
                "left the roof into a man on the stairs");
            Require(watching!=top.ReactionFingerprint(tick),"two games could disagree about who is about to leave");
            Until(()=>!top.Inside,"never came down after the stairs cleared",top,next);
            Require(next.AtPost && house.Holders[post]==null && (top.Position-house.Door).sqrMagnitude<.01f,"lost a man on the stairs");

            // Coming down he has the stairs. Whoever wants in waits beside the door, not in front of it.
            Require(next.Accept(map,goal,++order),"second man refused to leave");
            Until(()=>next.Lift<Structure.Upstairs-.5f,"second man never came down",next);
            top.Position=top.Previous=house.Door;
            SendUp(top,1);
            bool stoodAside=false;
            Until(()=>
            {
                Require(!top.Inside || !next.Inside,"came in against a man on his way out");
                stoodAside|=!house.InLine(top.Position) && house.BesideDoor(top.Position);
                return !next.Inside;
            },"never got out past the man at the door",top,next);
            Require(stoodAside,$"stood in the way of a man who was coming out, at {house.ToLocal(top.Position)}");
            Until(()=>top.AtPost,"never got back in",top,next);

            // A casualty on the stairs holds nobody up.
            var fallen=Man(2,Role.Line);
            fallen.Position=fallen.Previous=house.Door;
            SendUp(fallen,1);
            traffic=new Traffic(house,top,fallen);
            Until(()=>fallen.Lift>1.2f,"third man never climbed",top,fallen);
            while (fallen.Mobile) fallen.Wound(true,tick);
            Require(fallen.Inside && fallen.Health==Condition.Unable && fallen.Lift>1.2f,"the casualty left the stairs");
            Require(top.Accept(map,goal,++order),"order past the casualty refused");
            int started=tick;
            Until(()=>!top.Inside,"a casualty on the stairs held the others up",top,fallen);
            Require(tick-started<25*Production.TicksPerSecond && traffic.Longest<Production.TicksPerSecond,"stopped at the casualty");
            fallen.Eject(map,tick);

            // A casualty on the threshold must leave a walkable first stride for the next man out.
            var atStep=Man(5,Role.Line);
            Require(GoIn(map,house,atStep,order),"threshold guard refused");
            atStep.Step(map,++tick);
            Require(atStep.Inside && !atStep.AtPost,"missed the threshold");
            while (atStep.Mobile) atStep.Wound(true,tick);
            atStep.Eject(map,tick);
            Require(map.Routes.Reachable(house.Door,atStep.Position,Travel.Foot),"the medic cannot reach the casualty");
            for (int i=0;i<=10;i++)
                Require(Skirmish.FromBody(house.Door+Vector2.down*(i*.25f)-atStep.Position,atStep.Facing).magnitude>=Skirmish.BodyGap,
                    "a casualty blocked the way out of the house");

            // Nobody walks into a fight at the door. The guards keep to their windows as long as nobody has come in, even
            // one who is told to leave, and a comrade on his way in keeps clear of the doorstep.
            top.Position=top.Previous=house.Door;
            var mate=Man(3,Role.Line);
            mate.Position=mate.Previous=house.Door;
            var late=Man(4,Role.Line);
            traffic=new Traffic(house,top,mate,late);
            Require(top.Hold(map,house,order) && mate.Hold(map,house,order),"guards refused");
            Until(()=>top.AtPost && mate.AtPost,"guards never settled",top,mate);
            late.Position=late.Previous=house.Door+Vector2.down*7;
            Require(late.Hold(map,house,order) && late.Walking,"late arrival refused");
            var visitor=Visit(map,house,new Section(9,1,Role.Line,"Door",house.Door,-1,map,90).Leader);
            Until(()=>house.Contested,"no fight at the door",top,mate,visitor);
            Require(mate.Accept(map,goal,++order),"order to leave refused");
            var all=new[]{top,mate,late,visitor};
            for (int i=0;i<120;i++)
            {
                Step(all);
                Require(house.Contested && top.AtPost && mate.AtPost,"left his window for a fight at the door");
                Require(!late.Inside && !house.BesideDoor(late.Position),"a comrade walked into the fight at the door");
            }
            visitor.LeaveRoom(map);
            Until(()=>!house.Contested && !mate.Inside && late.AtPost,"the house never went back to its business",top,mate,late);
            Require(top.AtPost,"left his window after the fight at the door");

            // Called from one side of the house to another while he is on his way, he turns where the ways part, goes by
            // the stairs and halls all the time and takes over the last window he was called to.
            foreach (var p in new[]{top,mate,late}) p.Eject(map,tick);
            var runner=Man(6,Role.Line);
            runner.Position=runner.Previous=house.Door;
            traffic=new Traffic(house,runner);
            Require(runner.Hold(map,house,order),"runner refused");
            Until(()=>runner.AtPost,"runner never settled",runner);
            var mark=Vector2.zero;
            // What another house would offer him and a comrade has nothing to do with where he is running in this one.
            var farm=map.Structures.Find(b=>b.Model=="Farm");
            var pair=new[]{runner,Man(7,Role.Line)};
            int[] Offer() { var places=new int[pair.Length]; farm.PlanPosts(pair,map,places); return places; }
            var offered=Offer();
            int running=0;
            for (int call=0;call<40;call++)
            {
                var ahead=house.Facing(call*5%house.Holders.Length);
                mark=house.Center+ahead*30;
                runner.Team.DirectFire(tick,new Sighting(60+call,tick,"Street",mark,-ahead,Role.Line));
                for (int i=0;i<10+call*7%50;i++)
                {
                    Step(new[]{runner});
                    if (runner.Relief>=0) ++running;
                    Require(Offer().SequenceEqual(offered),$"the farm offered other places while he ran to {runner.Relief} in his own house");
                }
            }
            Require(running>0,"never ran from one window to another");
            Until(()=>runner.AtPost,"runner stalled",runner);
            Require(house.Faces(runner.Post,mark) && Array.FindAll(house.Holders,p=>p!=null).Length==1,"runner missed the last call");
        }

        // Everybody who goes to a place in a house gets there, however far the house stands from the corner of the map and
        // whoever he steps round on his last metres. Two windows on, a mate is under fire and crouches back from his sill.
        static string Arrivals()
        {
            var map=Estate(new Vector2(1040,60),27,9);
            const int longest=45;
            int tick=0, walks=0;
            foreach (var house in map.Structures)
                for (int place=0;place<house.Capacity;place++)
                {
                    var team=new Section(0,1,Role.Line,"Arrival",house.Door,-1,map,0);
                    var (mate,man)=(team.People[0],team.People[1]);
                    void Go(Person p,int to)
                    {
                        p.Position=p.Previous=house.Door;
                        Assign(map,house,p,1,i=>i==to);
                        for (int i=0;i<longest*Production.TicksPerSecond && !p.AtPost;i++)
                        {
                            ++tick;
                            if (mate.AtPost && tick%20==0) mate.Suppress(house.Center+Vector2.up*40,.1f,tick);
                            mate.Cover(tick);
                            mate.Step(map,tick);
                            if (p!=mate) p.Step(map,tick);
                        }
                        Require(p.AtPost,$"{house.Model}: still {(p.Position-house.Post(to)).magnitude*1000:0.0} mm from place {to} after {longest} s, at {p.Velocity.magnitude:0.00} m/s");
                        ++walks;
                    }
                    Go(mate,(place+2)%house.Capacity);
                    Go(man,place);
                    mate.Eject(map,tick);
                    man.Eject(map,tick);
                }
            return $"{walks} walks to a place in {map.Structures.Count} houses, all of them arrived";
        }

        // Whoever goes down in a house is seen to by one of his own from another window, wherever he lies: on the same
        // floor, on another one or on the stairs. The other goes there through the rooms, kneels beside him, and both are
        // at their own windows again afterwards.
        static string RoomCare()
        {
            var map=Estate(new Vector2(120,120),60,10);
            var desk=new CommandPost();
            int tick=0, cases=0, stairs=0, floors=0, longest=0;
            foreach (var house in map.Structures)
            for (int post=0;post<house.Capacity;post++)
            {
                float part=((post+house.Id)%3) switch { 0=>.4f, 1=>.7f, _=>1 };
                int own=(post*5+(int)(part*10))%house.Capacity;
                if (own==post) own=(own+1)%house.Capacity;
                string what=$"{house.Model} {own} to {post} after {part:0.0} of the way";
                var team=new Section(0,1,Role.Line,"Rooms",house.Door+Vector2.down*9,-1,map,0) { LastOrder=1 };
                Person helper=team.People[1], fallen=team.People[2];
                var traffic=new Traffic(house,helper,fallen);
                void Step()
                {
                    ++tick;
                    team.HelpOwn(tick);
                    helper.Step(map,tick);
                    fallen.Step(map,tick);
                    traffic.Watch(map,tick);
                }
                void Enter(Person p,int place)
                {
                    p.Position=p.Previous=house.Door;
                    Assign(map,house,p,1,i=>i==place);
                }
                Enter(helper,own);
                for (int i=0;i<900 && !helper.AtPost;i++) Step();
                Enter(fallen,post);
                while (!fallen.Inside || fallen.IndoorPosition=="Entering") Step();
                float walk=house.Far(house.Mark(post,0),house.Mark(post))/(team.Stats.Speed*.62f);
                for (int i=0;i<900 && !fallen.AtPost && (part==1 || i<part*walk/Skirmish.Step);i++) Step();
                Require(helper.AtPost && helper.Post==own && fallen.Inside && fallen.Post==post,what+": never took their places");
                while (fallen.Mobile) fallen.Wound(true,tick);
                var lies=fallen.Position.World(fallen.Lift);
                int start=tick;
                bool hands=false;
                while (fallen.Health!=Condition.Fit)
                {
                    Step();
                    // There before he has bled to death, then two dressings of eight seconds.
                    Require(tick-start<fallen.AidDeadline+17*Production.TicksPerSecond && fallen.Health!=Condition.Dead,what+": bled to death with a comrade in the house");
                    Require(fallen.Health==Condition.Fit || fallen.Position.World(fallen.Lift)==lies,what+": the wounded man moved under the hands of the other");
                    Require(house.Holders[own]==helper && house.Holders[post]==fallen,what+": lost a window meanwhile");
                    if (!helper.Helping) continue;
                    hands=true;
                    Require((helper.Position.World(helper.Lift)-lies).magnitude<1,$"{what}: treated him from {(helper.Position.World(helper.Lift)-lies).magnitude:0.00} m");
                }
                Require(hands,what+": healed by nobody");
                longest=Mathf.Max(longest,tick-start);
                // Once there, either may change to another window as anybody on watch does.
                bool back=false, up=false;
                for (int i=0;i<900 && !(back && up);i++)
                {
                    Step();
                    back|=helper.AtPost && helper.Post==own;
                    up|=fallen.AtPost && fallen.Post==post;
                }
                Require(back && up && !helper.InCare && !fallen.InCare,what+": the two never went back to their windows");
                ++cases;
                if (lies.y>.1f && Mathf.Abs(lies.y-Structure.Upstairs)>.1f && lies.y<house.RoofLevel-.1f) ++stairs;
                else if (house.Level(own)!=house.Level(post)) ++floors;
                helper.Eject(map,tick);
                fallen.Eject(map,tick);
            }
            Require(stairs>20 && floors>100,$"only {stairs} men on the stairs and {floors} on another floor");
            return $"{cases} men seen to in {map.Structures.Count} kinds of house, {stairs} of them on the stairs and {floors} on another floor, within {longest/20} s";
        }

        // Everybody in the nest is down. A mate outside comes to the door and pulls them out, on Hold he stays where he is.
        // Whoever of another squad is in there helps like a mate.
        static void NestCare()
        {
            foreach (var how in new[]{"mates outside","on hold","another squad inside"})
            {
                var game=CheckTerrain.Flat().Duel();
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var nest=Raise(game,Works.MGNest,at);
                var team=game.StageCheck(1,Role.Line,nest.Door+Vector2.down*4);
                var group=game.Groups[team.Id];
                Require(game.Garrison(group,nest) && game.Wait(()=>nest.Inside==nest.Capacity && !team.MembersInTransit,60),how+": the squad never took the nest");
                var crew=team.People.Where(p=>p.Inside).ToArray();
                var mates=team.People.Where(p=>!p.Inside).ToArray();
                Require(crew.Length>0 && mates.Length>0,how+": nobody inside or nobody outside");
                if (how=="another squad inside")
                {
                    // One bed is another squad's.
                    var guest=game.StageCheck(1,Role.Line,nest.Door+Vector2.down*9);
                    foreach (var p in mates) p.Die(game.Map,game.Ticks);
                    crew[0].Die(game.Map,game.Ticks);
                    crew[1].Die(game.Map,game.Ticks);
                    Require(game.Garrison(game.Groups[guest.Id],nest) && game.Wait(()=>guest.People.Any(p=>p.AtPost),60),how+": the others never came in");
                    var last=crew[2];
                    Require(last.Inside,how+": the last man left his post");
                    while (last.Mobile) last.Wound(true,game.Ticks);
                    Require(game.Wait(()=>last.Helper?.Team==guest,3) && game.Wait(()=>last.Health==Condition.Fit,60),how+": they let him bleed to death beside them");
                    continue;
                }
                if (how=="on hold") game.Stop(group);
                game.AdvanceSeconds(10);
                foreach (var p in crew) while (p.Mobile) p.Wound(true,game.Ticks);
                var stood=mates.Select(p=>p.Position).ToArray();
                if (how=="on hold")
                {
                    game.AdvanceSeconds(20);
                    Require(mates.Select((p,i)=>(p.Position-stood[i]).magnitude).Max()<1 && crew.All(p=>p.Helper==null),"a man on Hold ran to the nest: "+
                        string.Join(", ",mates.Select((p,i)=>$"{(p.Position-stood[i]).magnitude:F1} m {p.Duty}")));
                    continue;
                }
                Require(game.Wait(()=>crew.Any(p=>p.Helper!=null),3),"nobody went to the nest");
                Require(game.Wait(()=>crew.Any(p=>p.Health==Condition.Fit),60),"nobody was pulled out of the nest in time");
            }
        }

        // The rest of the squad and its orders. One goes, the leader last, and nobody who is under fire or has the enemy at
        // the door. Hands on, an order waits for the two and for nobody else. Everybody who can't stay is helped outside.
        static void RoomCareOrders()
        {
            var goal=new Vector2(210,170);
            (Skirmish game,Structure house,Section team,Group group) Held()
            {
                var layout=WatchLayout();
                layout.props=new[]{ layout.props[0],new Vale.Prop { model="PostOffice",x=240,z=211,size=1,radius=4 } };
                var game=layout.Duel();
                game.StageEncounter(0);
                var house=game.Map.StructureAt(layout.props[0].Point);
                var team=game.StageCheck(1,Role.Line,house.Door+Vector2.down*4);
                Require(game.Garrison(game.Groups[team.Id],house) && game.Wait(()=>Array.TrueForAll(team.People,p=>p.AtPost),60),"the squad never took the house");
                return (game,house,team,game.Groups[team.Id]);
            }
            void Down(Skirmish game,Person p) { while (p.Mobile) p.Wound(true,game.Ticks); }
            bool Arrived(Section team) => !team.MembersInTransit && Array.TrueForAll(team.People,p=>!p.Inside && (p.Position-p.MarchGoal).magnitude<1);

            // A walking casualty can keep watch. Give him a dressing once the contact clears.
            {
                var (game,house,team,_)=Held();
                var hurt=team.People[2];
                hurt.Wound(false,game.Ticks);
                hurt.See(new Sighting(9001,game.Ticks,"Tank",house.Door+Vector2.right*40,Vector2.left,Role.Tank));
                team.HelpOwn(game.Ticks);
                Require(hurt.Health==Condition.Injured && hurt.Helper==null,"left a window to dress a man watching a tank");
                Require(game.Wait(()=>hurt.Helper!=null,60),"nobody came when the report expired");
                var helper=hurt.Helper;
                helper.See(new Sighting(9001,game.Ticks,"Tank",house.Door+Vector2.right*40,Vector2.left,Role.Tank));
                team.HelpOwn(game.Ticks);
                Require(hurt.Helper==null,"kept dressing a walking casualty when the tank returned");
                int lull=game.Ticks+Sighting.ReportLife;
                Require(!helper.DressingWaits(hurt,lull) && float.IsPositiveInfinity(helper.AidCost(hurt,(helper.Position-hurt.Position).sqrMagnitude,lull)),
                    "sent the same rifleman back in the first gap between reports");
                Require(game.Wait(()=>hurt.Health==Condition.Fit,60),"nobody dressed him after the tank report expired");
            }

            // Sent to a man of another squad: out of the house to him, and from the street in to him. The rest keep their windows.
            foreach (bool inside in new[]{ false,true })
            {
                var (game,house,held,record)=Held();
                var stranger=game.StageCheck(1,Role.Line,house.Door+Vector2.down*18);
                var (help,hurt)=inside ? (stranger,held.People[2]) : (held,stranger.People[2]);
                foreach (var p in hurt.Team.People) if (p!=hurt) p.ResolveInjury(game.Map,true,0,game.Ticks);
                Down(game,hurt);
                Require(new BattleOrder(Request.Fetch,value:hurt.Slot){ Teams=new(){ game.Groups[help.Id] },Target=game.Groups[hurt.Team.Id] }.Apply(game).Ok &&
                    game.Wait(()=>hurt.Health==Condition.Injured,150),$"nobody saw to the man {(inside ? "in the house" : "in the street")}: {hurt.Health}, {hurt.Helper?.Duty}");
                Require(inside || game.Wait(()=>Array.TrueForAll(help.People,p=>p.AtPost),120),"they didn't all go back to their windows: "+string.Join(", ",Array.ConvertAll(help.People,p=>$"{p.Duty} {p.Inside} {(p.Position-house.Door).magnitude:F0} m"))+$" / {hurt.Health} {hurt.Helper?.Slot}");
            }

            // From one house to a man in the next one there is no way but the street, and the sign warns of a tank reported there.
            foreach (bool tank in new[]{ false,true })
            {
                var layout=WatchLayout();
                layout.props=new[]{ layout.props[0],new Vale.Prop { model="PostOffice",x=240,z=211,size=1,radius=4 },
                    new Vale.Prop { model="PostOffice",x=275,z=211,size=1,radius=4 } };
                var game=layout.Duel();
                game.StageEncounter(0);
                Section Hold(Vale.Prop at)
                {
                    var house=game.Map.StructureAt(at.Point);
                    var team=game.StageCheck(1,Role.Line,house.Door+Vector2.down*4);
                    Require(game.Garrison(game.Groups[team.Id],house) && game.Wait(()=>Array.TrueForAll(team.People,p=>p.AtPost),60),"the squad never took its house");
                    return team;
                }
                Section help=Hold(layout.props[1]), other=Hold(layout.props[2]);
                var hurt=other.People[2];
                foreach (var p in other.People) if (p!=hurt) p.ResolveInjury(game.Map,true,0,game.Ticks);
                Down(game,hurt);
                var door=game.Map.StructureAt(layout.props[2].Point).Door;
                if (tank) game.Desk(1).Receive(new Sighting(99999,game.Ticks,"Tank",door+Vector2.down*60,Vector2.up,Role.Tank),game.Ticks);
                bool warned=false;
                for (int i=0;i<100 && !warned;i++)
                {
                    warned=game.AidDanger(new(){ game.Groups[help.Id] },game.Groups[other.Id],hurt.Slot);
                    game.UpdateCourses(new());
                }
                Require(warned==tank,tank ? "no warning of the tank between two houses" : "a warning with nothing in the street between two houses");
                if (tank) continue;
                Require(new BattleOrder(Request.Fetch,value:hurt.Slot){ Teams=new(){ game.Groups[help.Id] },Target=game.Groups[other.Id] }.Apply(game).Ok &&
                    game.Wait(()=>hurt.Health==Condition.Injured,150),$"nobody saw to the man in the next house: {hurt.Health}, {hurt.Helper?.Duty}");
            }

            // Time to a comrade stops at arm's reach, but a helper at a window has to get outside first.
            {
                var (game,house,team,_)=Held();
                var helper=team.People[1];
                var fallen=team.People[2];
                float Cost() => helper.AidCost(fallen,(helper.Position-fallen.Position).sqrMagnitude,game.Ticks);
                void Boundary()
                {
                    float walk=Cost()-fallen.AidDeadline*Skirmish.Step;
                    int need=Laws.PressureTicks(false)+Mathf.CeilToInt(walk/Skirmish.Step);
                    fallen.Bleeding=fallen.AidDeadline-need-1;
                    Require(float.IsFinite(Cost()),"refused a reachable casualty in a house");
                    fallen.Bleeding+=2;
                    Require(float.IsPositiveInfinity(Cost()),"ignored the time to control bleeding in a house");
                    fallen.Bleeding=0;
                }
                Down(game,fallen);
                Boundary();
                fallen.Eject(game.Map,game.Ticks);
                fallen.Position=house.Door;
                float door=Cost();
                fallen.Position+=Vector2.down*1.25f;
                Require(door>fallen.AidDeadline*Skirmish.Step && Cost()==door,"walked through the wall or past arm's reach");
                Boundary();
                fallen.Position+=Vector2.down*2;
                Require(Cost()>door,"ignored the walk from the door to a casualty outside");
            }

            foreach (var order in new[]{"none","march on the way","march","other house","hold"})
            {
                var (game,house,team,group)=Held();
                // Up the stairs, so that the order comes while his helper is on the way.
                var fallen=team.People[order=="march on the way" ? 4 : 2];
                Down(game,fallen);
                Require(game.Wait(()=>fallen.Helper!=null,2),"a squad watched its own man bleed to death in the next room");
                Require(fallen.Helper!=team.Leader && team.People.Count(p=>p.InCare)==2,"the wrong man left his window");
                if (order!="march on the way") Require(game.Wait(()=>fallen.Helper?.Helping==true,30),"nobody reached him before "+order);
                var helper=fallen.Helper;
                if (order.StartsWith("march")) Require(game.Move(group,goal),"march refused");
                if (order=="other house") Require(game.Garrison(group,game.Map.StructureAt(new Vector2(240,211))),"other house refused");
                if (order=="hold") game.Stop(group);
                // Whoever is still on his way when the march is ordered goes through with it as well.
                if (order=="march on the way") Require(game.Wait(()=>team.Leader.Duty==Duty.Moving,6) && !helper.Helping,"help was there before the order");
                if (order!="none" && order!="hold")
                {
                    bool gone=false;
                    while (fallen.Health!=Condition.Fit)
                    {
                        game.Tick();
                        gone|=!team.Leader.Inside;
                        Require(fallen.Health!=Condition.Dead && (fallen.Health==Condition.Fit || fallen.Inside && fallen.Helper==helper && helper.Inside),
                            $"{order}: took the help away from him");
                    }
                    Require(gone,$"{order}: the others waited for the two");
                    Require(game.Wait(()=>order!="other house" ? Arrived(team) :
                        Array.TrueForAll(team.People,p=>p.AtPost && p.Building.Center.x>230),120),$"{order}: the two never followed");
                    continue;
                }
                Require(game.Wait(()=>fallen.Health==Condition.Fit,60) && game.Wait(()=>helper.AtPost && fallen.AtPost,60) &&
                    house.Holders[helper.Post]==helper,$"{order}: the two never went back to their windows");
            }

            // Under fire everybody stays where he is, and goes when it lifts. Nobody sets out for a man he can't reach alive.
            {
                var (game,house,team,_)=Held();
                var fallen=team.People[2];
                Down(game,fallen);
                foreach (var p in team.People) p.Suppress(house.Center+Vector2.up*40,.1f,game.Ticks);
                while (Array.Exists(team.People,p=>p.Mobile && p.UnderFire(game.Ticks+1)))
                {
                    game.Tick();
                    Require(fallen.Helper==null || !fallen.Helper.UnderFire(game.Ticks),"somebody left his window under fire");
                }
                Require(game.Wait(()=>fallen.Helper!=null,2),"nobody went once the fire had lifted");
                var other=team.People[4];
                Down(game,other);
                var last=Array.Find(team.People,p=>p.AtPost && p.Mobile);
                float Cost() => last.AidCost(other,(last.Position-other.Position).sqrMagnitude,game.Ticks);
                Require(float.IsFinite(Cost()),"no way to a man in the same house");
                other.Bleeding=other.AidDeadline-2;
                Require(float.IsPositiveInfinity(Cost()),"set out for a man with a tenth of a second to live");
            }

            // Whoever was hit on the way in lies in front of the house. One of the others comes out for him, and both go
            // in. Nobody comes out into the fire, into the view of an enemy, or for a man who has died before he is at the door.
            foreach (bool dies in new[]{false,true})
            {
                var (game,house,team,_)=Held();
                var reports=game.Desk(team.Side).Contacts;
                void Enemy(Vector2 at) => reports[-77]=new Sighting(-77,game.Ticks,"Street",at,(house.Center-at).normalized,Role.Line);
                var fallen=team.People[2];
                fallen.Eject(game.Map,game.Ticks);
                fallen.Position=fallen.Previous=house.Door+Vector2.down*8;
                Down(game,fallen);
                foreach (var p in team.People) if (p!=fallen) p.Suppress(house.Center+Vector2.up*40,.1f,game.Ticks);
                while (Array.Exists(team.People,p=>p.Mobile && p.UnderFire(game.Ticks+1)))
                {
                    game.Tick();
                    Require(fallen.Helper==null || !fallen.Helper.UnderFire(game.Ticks),"somebody came out into the fire");
                }
                Enemy(house.Center+Vector2.up*40);
                Require(game.Wait(()=>fallen.Helper!=null,2),"a squad watched its own man bleed to death in front of the house");
                var helper=fallen.Helper;
                Require(helper!=team.Leader && helper.Inside,"the wrong man came out");
                if (dies)
                {
                    int post=helper.Post;
                    fallen.Bleeding=fallen.AidDeadline;
                    bool left=false;
                    Require(game.Wait(()=>{ left|=!helper.Inside; return fallen.Health==Condition.Dead && helper.AtPost; },30) &&
                        !left && helper.Post==post && house.Holders[post]==helper,"went on to a dead man");
                    continue;
                }
                Enemy(house.Door+Vector2.down*40);
                game.AdvanceTicks(100,()=>
                    Require(fallen.Helper==null && team.People.Count(p=>!p.Inside)==1,"somebody came out in view of an enemy"));
                Require(helper.AtPost,"never went back to his window");
                reports.Remove(-77);
                fallen.Bleeding=0;
                Require(game.Wait(()=>fallen.Helper?.Helping==true,30) && team.People.Count(p=>!p.Inside)==2,"nobody reached him in front of the house");
                Require(game.Wait(()=>fallen.Health==Condition.Fit,30),"nobody helped him in front of the house");
                Require(game.Wait(()=>Array.TrueForAll(team.People,p=>p.AtPost),60),"the two never went in to the others");
            }

            // He lies behind the house, out of the guns' sight, but not the way round to him and back. While two carriers look at both
            // sides of the house they stay in. They go as soon as one side is open, though a gun still looks at the other.
            {
                var (game,house,team,_)=Held();
                var reports=game.Desk(team.Side).Contacts;
                var fallen=team.People[2];
                fallen.Eject(game.Map,game.Ticks);
                fallen.Position=fallen.Previous=house.ToWorld(Vector2.up*(house.Half.y+2.5f));
                Down(game,fallen);
                void Carrier(int side,Vector2 off)
                {
                    var at=house.Center+off;
                    Require(!game.Map.ClearSight(at,Profile.Roster[(int)Role.IFV].Eye,fallen.Position,.8f),"the gun sees the wounded man himself");
                    reports[-77+side]=new Sighting(-77+side,game.Ticks,"Corner",at,-off.normalized,Role.IFV);
                }
                for (int i=0;i<200;i++)
                {
                    foreach (int side in new[]{-1,1}) Carrier(side,new Vector2(side*75,-130));
                    game.Tick();
                    Require(fallen.Helper==null && Array.TrueForAll(team.People,p=>p==fallen || p.Inside),"somebody left the house for a man behind it, round the corner in front of two guns");
                }
                reports.Remove(-78);
                Carrier(1,Vector2.right*60);
                Require(game.Wait(()=>fallen.Helper!=null,2),"nobody took the covered side of the house to him");
                Require(game.Wait(()=>fallen.Health==Condition.Fit,60),"nobody helped him behind the house");
            }

            // The house comes down on them. Both are outside, and he is helped there.
            {
                var (game,house,team,_)=Held();
                var fallen=team.People[2];
                Down(game,fallen);
                Require(game.Wait(()=>fallen.Helper?.Helping==true,30),"nobody reached him before the collapse");
                house.Integrity=house.PendingDamage=.002f;
                game.Tick();
                Require(house.Collapsed && Array.TrueForAll(team.People,p=>!p.Inside),"left somebody in the ruin");
                Require(game.Wait(()=>fallen.Health==Condition.Fit,60),"nobody helped him after the collapse");
            }

            var (map,room)=WatchHouse();
            var desk=new CommandPost();
            int tick=0;
            var squad=new Section(1,-1,Role.Line,"Stair",room.Door+Vector2.down*9,-1,map,10) { LastOrder=1 };
            Person helps=squad.People[1], lies2=squad.People[2], third=squad.People[3];
            var visitor=new Section(9,1,Role.Line,"Door",room.Door,-1,map,90).Leader;
            void Step(params Person[] men)
            {
                ++tick;
                squad.HelpOwn(tick);
                foreach (var p in men) p.Step(map,tick);
                if (room.Contested) room.Review(map,tick);
                room.KeepClear(map,tick);
            }
            void Steps(Func<bool> done,string failure,params Person[] men)
            {
                for (int i=0;i<900 && !done();i++) Step(men);
                Require(done(),failure);
            }
            void Post(Person p,Predicate<int> meant)
            {
                p.Position=p.Previous=room.Door;
                Assign(map,room,p,1,meant);
                Steps(()=>p.AtPost,"never settled",p);
            }

            // Whoever falls on the doorstep isn't in yet. He lies beside the door and not in the way.
            lies2.Position=lies2.Previous=room.Door;
            Assign(map,room,lies2,1,i=>room.Level(i)==0);
            Steps(()=>lies2.Inside,"never came in",lies2);
            while (lies2.Mobile) lies2.Wound(true,tick);
            Step(lies2);
            Require(!lies2.Inside && lies2.Post<0 && map.Routes.Reachable(room.Door,lies2.Position,Travel.Foot),"a man who fell on the doorstep lies out of reach");
            while (lies2.Health!=Condition.Fit) lies2.ReceiveAid(1);

            // The enemy at the door comes first. He lets go, and he or another one is back as soon as it is decided.
            Post(helps,i=>room.Level(i)==0);
            Post(lies2,i=>room.Level(i)==0);
            while (lies2.Mobile) lies2.Wound(true,tick);
            Steps(()=>helps.Helping,"nobody reached him before the fight",helps,lies2);
            Visit(map,room,visitor);
            Steps(()=>room.Contested,"no fight at the door",helps,lies2,visitor);
            Step(helps,lies2,visitor);
            Require(lies2.Helper==null && !helps.Helping,"went on bandaging with the enemy at the door");
            lies2.Bleeding=0;
            visitor.LeaveRoom(map);
            Steps(()=>lies2.Health==Condition.Fit && helps.AtPost && lies2.AtPost,"never came back to him after the fight",helps,lies2);

            // His own window is shot away meanwhile. He finishes first and takes another one.
            while (lies2.Mobile) lies2.Wound(true,tick);
            Steps(()=>helps.Helping,"nobody reached him before the window was lost",helps,lies2);
            int gone2=helps.Post;
            for (int i=0;i<20 && room.SafePost(gone2);i++)
                room.StrikeWall(room.Port(gone2).World(room.Foundation+room.Floor+room.Storey(gone2)+1.2f),.5f,tick);
            Require(!room.SafePost(gone2) && room.SafePost(lies2.Post),"the window never broke");
            helps.LosePost(map,tick);
            Require(lies2.Helper==helps,"a lost window took him away from the wounded man");
            Steps(()=>lies2.Health==Condition.Fit && helps.AtPost,"never found another window",helps,lies2);
            Require(helps.Post!=gone2 && room.SafePost(helps.Post),"went back to a window that is gone");

            // The two on the stairs hold nobody up.
            lies2.Eject(map,tick);
            Post(third,i=>room.Level(i)==1);
            lies2.Position=lies2.Previous=room.Door;
            Assign(map,room,lies2,1,i=>room.Level(i)==1);
            Steps(()=>lies2.Lift>1.2f,"never climbed",helps,lies2,third);
            while (lies2.Mobile) lies2.Wound(true,tick);
            while (squad.People.All(p=>p.Helper!=helps && p.Helper!=third)) Step(helps,lies2,third);
            var kneels=lies2.Helper;
            var passes=kneels==helps ? third : helps;
            Steps(()=>kneels.Helping,"nobody reached him on the stairs",helps,lies2,third);
            var traffic=new Traffic(room,passes);
            squad.LastOrder=2;
            Require(passes.Accept(map,room.Door+Vector2.down*12,2),"order past the two refused");
            int began=tick;
            while (passes.Inside && tick-began<30*Production.TicksPerSecond) { Step(helps,lies2,third); traffic.Watch(map,tick); }
            Require(!passes.Inside && traffic.Longest<Production.TicksPerSecond,$"waited {traffic.Longest} ticks for the two on the stairs");
        }

        static void BunkerWatch()
        {
            var (map,_)=WatchHouse();
            var b=new Structure(map.Structures.Count,"Bunker","Watch",new Vector2(210,240),0,3,map.Routes,map.Yard);
            var crew=new Section(0,1,Role.Line,"Crew",b.Door,-1,map,10).People;
            int tick=0;
            void Step()
            {
                ++tick;
                for (int i=0;i<5;i++)
                    if (crew[i].Building==b) crew[i].Step(map,tick);
            }
            for (int i=0;i<5;i++)
                Require(GoIn(map,b,crew[i]),"bunker entry refused");
            var seats=(Person[])b.Holders.Clone();
            Require(seats[1]==crew[0],"the first man into a bunker did not go to its gun");
            for (int i=0;i<160;i++) Step();
            Require(seats.SequenceEqual(b.Holders),"a bunker crew changed places after coming in");
            var gun=b.Holders[1];
            var rear=b.Holders[3];
            var point=b.Port(1)+b.Facing(1)*19+Vector2.right*7;
            Require(gun.OnGun && b.PortOrigin(1)==b.Port(1) && Mathf.Abs(b.ToLocal(b.Port(1)).x)<.01f &&
                new Look(gun,tick).Sees(map,point,1.59f),
                "gunner missed the centre slit");
            for (int i=0;i<5;i++)
                Require(b.Holders[i].AtPost && !b.Faces(i,b.Center+Vector2.right*20) &&
                    new Look(b.Holders[i],tick).Sees(map,point,1.59f)==(i<3),"bunker exposed a solid wall or rear seat");
            var visitor=new Section(1,-1,Role.Line,"Visitor",point,-1,map,60).Leader;
            gun.Ammo=1;
            Require(gun.SpendRound(),"missing bunker round");
            gun.Cycle(tick,20,.5f,visitor,false,out _);
            Require(b.GunBelt.ReloadUntil<0 && gun.PostBelt.ReloadUntil==0,
                "the bunker used its gunner's personal feed");
            gun.Wound(true,tick);
            Step();
            // The nearest reserve takes over the gun and draws the wounded man aside. He walks there. Everybody else stays.
            Require(b.Holders[1]==rear && b.Holders[3]==gun && !rear.AtPost && !rear.WatchingPost,"relief skipped the hall");
            bool Stay() => b.Holders[0]==seats[0] && b.Holders[2]==seats[2] && b.Holders[4]==seats[4];
            for (int i=0;i<70 && !rear.AtPost;i++) Step();
            Require(rear.OnGun && rear.NextCheck==tick+1 && Stay(),"bunker relief lost the gun or moved another man");
            rear.Hear(new Sighting(40,tick,"Approach",point,-b.Facing(1),Role.Line));
            for (int i=0;i<12;i++) Step();
            Require(rear.Target==null && rear.HasNews(tick) && Vector2.Dot(rear.Facing,(point-rear.Aperture).normalized)>.99f &&
                new Look(rear,tick).Sees(map,point,1.59f),"replacement failed to watch the reported approach");
            rear.AdvanceReload(tick);
            int due=b.GunBelt.ReloadUntil;
            Require(due>tick && !rear.Ready(due-1),"bunker relief skipped the empty belt");
            rear.AdvanceReload(due);
            Require(rear.Ready(due) && b.GunBelt.Loaded>0,"replacement could not reload the bunker");
            for (int i=0;i<60;i++) Step();
            gun.LeaveRoom(map);
            for (int i=0;i<60;i++) Step();
            Require(b.Holders[1]==rear && rear.OnGun && b.Holders[3]==null && Stay(),"the crew moved again once the wounded man was out");
        }

        // The crew of a bunker goes down where the player sees a way down: along its passage, or in the doorway when
        // there is none. Up to there their feet stay on the ground.
        static void BunkerSteps(bool passage)
        {
            var (map,_)=WatchHouse();
            var b=new Structure(map.Structures.Count,"Bunker","Steps",new Vector2(210,240),0,3,map.Routes,map.Yard);
            map.Structures.Add(b);
            map.Silhouette(b);
            if (passage) b.LinkEntrance(map,b.ToWorld(new Vector2(0,-b.Half.y-2.35f)));
            var crew=new Section(0,1,Role.Line,"Crew",b.Door,-1,map,10).People[..b.Capacity];
            var away=b.Door+Vector2.down*12;
            int tick=0;
            float lowest=0;
            void Walk(Predicate<Person> done,string failure)
            {
                for (int i=0;i<600 && !Array.TrueForAll(crew,done);i++)
                {
                    ++tick;
                    foreach (var p in crew)
                    {
                        p.Step(map,tick);
                        if (!p.Inside) continue;
                        var pose=new Motion(p,1,tick);
                        float feet=map.SightBase(pose.Position,b)+pose.Lift+pose.Storey-map.Natural(pose.Position);
                        lowest=Mathf.Min(lowest,feet);
                        Require(passage ? pose.Storey>b.DoorLift-.01f && pose.Storey<.01f :
                            Mathf.Abs(feet)<.02f || b.ToLocal(pose.Position).y>-b.Half.y-.01f,
                            $"bunker crew {feet:0.00} m off the ground {-b.Half.y-b.ToLocal(pose.Position).y:0.0} m behind the wall");
                    }
                }
                Require(Array.TrueForAll(crew,done),failure);
            }
            foreach (var p in crew)
                Require(GoIn(map,b,p),"bunker entry refused");
            Walk(p=>p.AtPost,"bunker crew never took its places");
            Require(lowest<b.Floor+.1f,"bunker crew never went down");
            foreach (var p in crew) Require(p.Accept(map,away,2),"bunker exit refused");
            Walk(p=>!p.Inside,"bunker crew never came out");
        }

        static Structure Raise(Skirmish game,Works type,Vector2 near)
        {
            var f=game.Company;
            var spot=game.FindSite(f,type,near,0,4);
            Require(spot.HasValue,"no room for "+type);
            game.Complete(new Assignment { Type=type, Side=1, Start=spot.Value, End=spot.Value });
            var b=game.Map.Structures[game.Map.Structures.Count-1];
            Require(b.BuiltBy==1,"not a built work: "+type);
            Require((b.Overhead>0)==(type==Works.Bunker),type+" overhead cover disagrees with the model");
            // Every post and its cover stay inside the compact footprint, and the
            // door is open ground a crew can walk to.
            for (int i=0;i<b.Capacity;i++)
                Require(b.Contains(b.Post(i),.05f) && b.Contains(b.Cover(i),.05f),$"{type} post {i} outside its {b.Radius*2:F1} m footprint");
            Require(game.Map.Routes.Free(b.Door,Travel.Foot),$"{type} door blocked");
            return b;
        }

        // Only loose earth and fittings may overhang the reserved ground.
        static string Footprints()
        {
            Transform Spawn(string model)
            {
                var prefab=Resources.Load<GameObject>("Field/Models/"+model);
                Require(prefab!=null,"missing model for "+model);
                return UnityEngine.Object.Instantiate(prefab).transform;
            }
            var sizes=new List<string>();
            foreach (var plan in Blueprint.Catalog)
            {
                if (plan.Line || !plan.Placeable) continue;
                var copy=(plan.Type==Works.Outpost ? FieldView.Outpost(null,Spawn) : Spawn(plan.Model)).gameObject;
                var bounds=new Bounds(copy.transform.position,Vector3.zero);
                foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                    if (!r.name.EndsWith("_Site") && !r.name.EndsWith("_Frame")) bounds.Encapsulate(r.bounds);
                UnityEngine.Object.DestroyImmediate(copy);
                float x=bounds.size.x, z=bounds.size.z;
                Require(x<=plan.Width+.8f && z<=plan.Depth+.8f && x>=plan.Width*.6f && z>=plan.Depth*.6f,
                    $"{plan.Name} model {x:F1}x{z:F1} m against a {plan.Width:F1}x{plan.Depth:F1} m footprint");
                sizes.Add($"{plan.Name} {plan.Width:0.#}x{plan.Depth:0.#} (model {x:0.#}x{z:0.#})");
            }
            return "footprints "+string.Join(", ",sizes);
        }

        static void WallBreaches()
        {
            var (game,b)=WatchGame(yaw:31);
            var map=game.Map;
            int capacity=b.Capacity;
            var original=b.Shell.intact;
            Battlefield.SightHint hint=default;
            (Vector3 from,Vector3 to) Jamb(int post)
            {
                var n=b.Facing(post);
                var side=Vector2.Perpendicular(n);
                var p=b.Port(post);
                p+=side*(Mathf.Sign(Vector2.Dot(b.Center-p,side))*(b.PortHalfWidth(post)+.24f));
                var at=p.World(b.Foundation+b.Floor+b.Storey(post)+1.38f);
                return (at+n.World(0)*1.8f,at-n.World(0)*.36f);
            }
            void Check(int post,bool open)
            {
                var (from,to)=Jamb(post);
                Require(ShotPath.First(map,from,to).Passed==open && map.ClearWalls(to,from)==open &&
                    map.ClearGroundSight(from.Ground(),from.y,0,to.Ground(),to.y,0,ref hint)==open &&
                    b.Available(post)!=open,$"jamb {post} disagrees with firing port, reverse ray or cached sight");
            }
            void Fire(int post,bool explosive)
            {
                var (from,to)=Jamb(post);
                var path=ShotPath.First(map,from,to);
                Require(path.Wall==b,"missed a solid jamb");
                game.Impact(new Shot(from,path.Point,1,game.Ticks,false,true,Weapon.Cannon,Strike.Wall,
                    wallId:b.Id,blastRound:explosive,path:path),null,b,false);
            }
            Check(0,false);
            Fire(0,false);
            Fire(0,false);
            Check(0,false);
            Fire(0,false);
            Check(0,true);
            Check(1,false);
            Check(8,false); // Next storey, directly above zero.
            Fire(1,true);
            Check(1,true);
            Check(0,true);
            Require(b.FractureCount==2 && b.Capacity==capacity-2 && b.Stage==0 &&
                map.Routes.Free(b.Door,Travel.Foot) && !map.Routes.Free(b.Center,Travel.Foot),
                "local breach moved the entrance, opened a walking route or removed the wrong stations");
            Require(game.Wait(()=>b.PendingDamage==0,5),"opposite-wall impacts never settled");
            Check(0,true);
            Check(1,true);
            Check(8,false);

            // One authored wall quad can span the entire new aperture.
            var asset=Resources.Load<GameObject>("Field/Models/"+b.Model);
            var filter=Array.Find(asset.GetComponentsInChildren<MeshFilter>(),m=>m.name==b.Model+"_Ground");
            var matrix=Matrix4x4.Scale(new Vector3(-1,1,1))*asset.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var cutter=new FieldView.WallCutter();
            var clipped=new Mesh();
            try
            {
                var openings=new List<Bounds>();
                for (int i=0;i<b.FractureCount;i++) if (b.Fracture(i).Opened) openings.Add(b.Fracture(i).Opening(b));
                Require(cutter.Read(filter.sharedMesh,matrix) && cutter.Cut(openings),"no cut on the authored facade");
                cutter.Upload(clipped);
                var center=b.Fracture(0).Opening(b).center;
                Require(Backed(filter.sharedMesh,center) && !Backed(clipped,center) &&
                    Backed(clipped,new Vector3(.95f,center.y,center.z)),"FBX breach or far jamb differs from shot path");
            }
            finally { UnityEngine.Object.DestroyImmediate(clipped); }

            bool Backed(Mesh mesh,Vector3 center)
            {
                var v=mesh.vertices;
                var t=mesh.triangles;
                for (int i=0;i<v.Length;i++) v[i]=matrix.MultiplyPoint3x4(v[i])-center;
                for (int i=0;i<t.Length;i+=3)
                {
                    var a=v[t[i]]; var c=v[t[i+1]]; var d=v[t[i+2]];
                    if (Mathf.Abs(a.z)>.025f || Mathf.Abs(c.z)>.025f || Mathf.Abs(d.z)>.025f) continue;
                    float x=a.x*c.y-a.y*c.x, y=c.x*d.y-c.y*d.x, z=d.x*a.y-d.y*a.x;
                    if (Mathf.Abs(x+y+z)>1e-7f && (x>=0 && y>=0 && z>=0 || x<=0 && y<=0 && z<=0)) return true;
                }
                return false;
            }

            b.Integrity=1;
            Require(b.FractureCount==0 && b.WallBlocks==original && b.Capacity==capacity,
                "repair kept a cut or changed the shared facade");
            Check(0,false);
            Check(1,false);
            Fire(8,true);
            Check(8,true);
            Check(0,false);
        }

        static void TowerBreaches()
        {
            foreach (var plan in Architecture.Plans.buildings)
            {
                if (plan.family!="apartments") continue;
                var (map,b)=WatchHouse(plan.name,10);
                var from=b.ToWorld(new Vector2(0,-8)).World(b.Foundation+7.5f);
                var to=b.Center.World(from.y);
                int seats=b.Capacity;
                var first=ShotPath.First(map,from,to);
                Require(first.Wall==b,"missing upper apartment course on "+b.Name);
                b.StrikeWall(first.Point,.16f,1);
                var next=ShotPath.First(map,from,to);
                Require(next.Wall==b && next.Point.z>first.Point.z+.5f && b.Capacity==seats &&
                    map.ClearWalls(from,first.Point+Vector3.forward*.35f),
                    "tower breach blocked the opening, pierced the whole flat or cost a lower post");
                b.Integrity=.2f;
                Require(b.RoofRemains && ShotPath.First(map,from,to).Wall==b,"damaged tower lost its standing floors");
                b.Integrity=1;
                Require(ShotPath.First(map,from,to).Point==first.Point,"rebuilt tower kept an open bay");
                b.Integrity=0;
                b.Spread(map.Routes);
                b.FitRubble();
                b.SetDoor(map.Routes,map.Yard);
                map.Rubble(b);
                // Across the whole foot of the heap, through it and over it.
                float heap=b.Heap.Top, reach=b.Half.y+b.Spill+1;
                bool Open(float y) => map.ClearWalls(b.ToWorld(new Vector2(0,-reach)).World(b.Foundation+y),
                    b.ToWorld(new Vector2(0,reach)).World(b.Foundation+y));
                Require(Open(b.Height) && !Open(.7f*heap) && !Open(.8f) && map.Routes.Free(b.Door,Travel.Foot) &&
                    !map.Routes.Free(b.Center,Travel.Wheel),"tower ruin lost cover, blocked the street or admitted vehicles");
            }
        }

        // The surveyed heap that stops men and bullets is the one of the law, for every house. Stumps stand out of it and
        // the places to fire from are cut into it.
        static void Heaps()
        {
            foreach (var model in Houses)
            {
                var (_,b)=WatchHouse(model,10);
                float law=0, held=0;
                int fits=0, all=0;
                var foot=b.Half+Vector2.one*b.Spill;
                for (float x=-foot.x;x<foot.x;x+=.5f)
                    for (float z=-foot.y;z<foot.y;z+=.5f)
                    {
                        float want=b.Heap.At(new Vector2(x,z)), top=0;
                        if (want<Laws.RubbleStep) continue;
                        for (int i=0;i<b.Fallen.Length;i+=6)
                            if (x>=b.Fallen[i] && x<=b.Fallen[i+3] && z>=b.Fallen[i+2] && z<=b.Fallen[i+5])
                                top=Mathf.Max(top,b.Fallen[i+4]);
                        law+=want;
                        held+=Mathf.Min(top,want);
                        all++;
                        if (Mathf.Abs(top-want)<.45f) fits++;
                    }
                // Boxes under a slope leave some of it out, and a place to fire from takes a bite of it.
                Require(held>.8f*law && fits>.8f*all,
                    $"{model}'s survey holds {held/law:P0} of its heap, {(float)fits/all:P0} at the right height. Run Art/district.py again");
            }
        }

        // Houses come down one after the other in the real towns, each with a squad and a tank right beside it. Whoever the
        // heap catches comes out over it on his feet or tracks. Nobody is set anywhere or shut in behind it, and no
        // neighbour loses the way to his door.
        static string Flattened()
        {
            var report=new List<string>();
            foreach (var id in new[]{ District.Foundry,District.RedSalt })
            {
                // Nobody rides into town or has a launcher that reaches it: what a shot does to them is not the house's doing.
                var game=Vale.Load(id).Encounter();
                var map=game.Map;
                var squad=game.StageCheck(1,Role.Line,map.Yard);
                var tank=game.StageCheck(1,Role.Tank,map.Yard).Leader;
                var hull=Routes.WreckSize(tank.Team);
                int fell=0;
                var walks=new List<float>();
                var drives=new List<float>();
                var houses=new List<Structure>(map.Structures);
                for (int k=0;k<houses.Count;k++)
                {
                    var b=houses[k];
                    if (b.Shell==null || b.Collapsed || b.Service!=null || !b.Tower && k%7!=0) continue;
                    string where=$"{id}: {b.Model} at {b.Center}";
                    var open=houses.FindAll(h=>h!=b && !h.Cleared && (h.Center-b.Center).magnitude<60 && map.Routes.Reachable(h.Door,map.Yard,Travel.Foot));
                    // All round the walls, where the rubble will lie.
                    var edge=b.Half+Vector2.one*.9f;
                    foreach (var p in squad.People)
                    {
                        float turn=2*Mathf.PI*p.Slot/squad.People.Length;
                        var way=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn));
                        var at=b.ToWorld(way/Mathf.Max(Mathf.Abs(way.x)/edge.x,Mathf.Abs(way.y)/edge.y));
                        if (!map.Routes.NearestReachable(map.Yard,at,Travel.Foot,out p.Position,12)) p.Position=map.Yard;
                        p.Previous=p.Position;
                    }
                    Park();
                    var stood=tank.Position;
                    var men=Array.ConvertAll(squad.People,p=>p.Position);
                    var last=(Vector2[])men.Clone();
                    var rolled=stood;
                    b.PendingDamage=b.Integrity=.004f;
                    for (int i=0;i<30*Production.TicksPerSecond && (i<4 || tank.Climbing || Array.Exists(squad.People,p=>p.Climbing));i++)
                    {
                        game.Tick();
                        for (int p=0;p<last.Length;p++) Moved(squad.People[p],ref last[p],.4f);
                        Moved(tank,ref rolled,.8f);
                    }
                    Require(b.Rubble,where+" would not fall");
                    fell++;
                    for (int i=0;i<men.Length;i++)
                    {
                        var p=squad.People[i];
                        Require(p.Health==Condition.Dead || map.Routes.Reachable(p.Position,map.Yard,Travel.Foot),
                            $"{where} shut in a man at {p.Position}, who stood at {men[i]}, {(map.Routes.Free(p.Position,Travel.Foot) ? "behind" : "inside")} the heap");
                        float walked=(p.Position-men[i]).magnitude;
                        if (walked>.7f) walks.Add(walked);
                    }
                    if ((tank.Position-stood).magnitude>.7f) drives.Add((tank.Position-stood).magnitude);
                    // Rubble may lie against the hull, but it drives off.
                    var left=tank.Position;
                    Require(game.Move(game.Groups[tank.Team.Id],map.Yard),$"{where} left a tank no way out from {left}, it stood at {stood} facing {tank.Facing}");
                    Require(game.AdvanceUntil(2400,()=>(tank.Position-left).magnitude>=6),
                        $"{where} held a tank at {tank.Position}, which stood at {stood} facing {tank.Facing}: {tank.Health}, hurt seats {tank.Crew.Wounds}, disabled {tank.Crew.Disabled}, order {tank.Team.LastOrder} heard {tank.Team.LastReceived} of {game.Groups[tank.Team.Id].Issued}, {tank.Team.Reply} \"{tank.Team.Response}\", {tank.Trace(map.Routes)}");
                    foreach (var house in open)
                        Require(map.Routes.Reachable(house.Door,map.Yard,Travel.Foot),$"{where} closed the door of {house.Model} at {house.Center}");
                    Require(map.Routes.Reachable(b.Door,map.Yard,Travel.Foot),$"nobody can reach the ruin, {where}");

                    // Where a driver could have come from: room to roll on or back.
                    void Park()
                    {
                        // A blocked wall needs another approach. Parking at the destination tests no escape.
                        var way=k%2==0 ? Vector2.right : Vector2.down;
                        for (int side=0;side<4;side++,way=Vector2.Perpendicular(way))
                        {
                            var beside=b.ToWorld(Vector2.Scale(way,edge+Vector2.one*2));
                            for (float ring=0;ring<12;ring+=.5f)
                                for (int i=0;i<16;i++)
                                    for (int turn=0;turn<8;turn++)
                                    {
                                        var at=beside+Routes.Around(i)*ring;
                                        var facing=Routes.Around(2*((turn+k)%8));
                                        if (!map.Routes.Reachable(at,map.Yard,Travel.Wheel) || !map.Routes.RollsOut(at,facing,hull,false)) continue;
                                        (tank.Position,tank.Previous,tank.Facing,tank.PreviousFacing)=(at,at,facing,facing);
                                        return;
                                    }
                        }
                        throw new InvalidOperationException(where+" has no reachable approach for a tank");
                    }

                    void Moved(Person p,ref Vector2 from,float most)
                    {
                        Require((p.Position-from).magnitude<most,$"{where} set {(p==tank ? "a tank" : "a man")} from {from} to {p.Position} in one step");
                        from=p.Position;
                    }
                }
                report.Add($"{id}: {fell} houses fell, {Spread(walks)} men climbed out of the rubble and {Spread(drives)} tanks drove out");

                static string Spread(List<float> ways)
                {
                    if (ways.Count==0) return "0";
                    ways.Sort();
                    return $"{ways.Count} ({ways[ways.Count/2]:0.0} m, {ways.FindAll(w=>w>2).Count} over 2, {ways[^1]:0.0} at most)";
                }
            }
            return string.Join("; ",report);
        }

        // A driver on his way out of the rubble keeps to the rules of the road: he goes round whatever stands in it, waits for
        // whoever comes into it, and one that is shot to a standstill stays there.
        static string RubbleTraffic()
        {
            Skirmish Field(out Person tank)
            {
                var game=Vale.Load(District.RedSalt).Duel();
                tank=game.StageCheck(1,Role.Tank,game.Map.Yard).Leader;
                return game;
            }
            void Put(Person p,Vector2 at,Vector2 facing) =>
                (p.Position,p.Previous,p.Facing,p.PreviousFacing)=(at,at,facing,facing);
            float Gap(Person a,Person b) =>
                Routes.Gap(Routes.WreckSize(a.Team),a.Facing,Routes.WreckSize(b.Team),b.Facing,a.Position-b.Position);

            var game=Field(out var tank);
            var map=game.Map;
            var house=map.Structures[0];
            // Fourteen metres of open ground, on and back, away from the traffic of the yard.
            var (from,way)=Lane();
            (Vector2,Vector2) Lane()
            {
                for (float ring=50;ring<120;ring+=2)
                    for (int i=0;i<16;i++)
                        for (int turn=0;turn<16;turn++)
                        {
                            var at=map.Yard+Routes.Around(i)*ring;
                            bool open=true;
                            for (float roll=-34;roll<=20 && open;roll+=.5f)
                                open=!map.Routes.Hits(at+Routes.Around(turn)*roll,Routes.Around(turn),new Vector2(6,5));
                            if (open) return (at,Routes.Around(turn));
                        }
                throw new System.InvalidOperationException("No open ground");
            }

            foreach (int sense in new[]{ 1,-1 })
            {
                game=Field(out tank);
                Put(tank,from,way*sense);
                game.Tick();
                tank.Clamber(house,from+way*14,1.5f,game.Ticks);
                game.AdvanceTicks(60);
                Require(tank.Climbing && tank.Driver.Moving && tank.Backing==(sense<0),"A driver on the rubble counted as parked");
                tank.Health=Condition.Unable;
                var halted=tank.Position;
                game.AdvanceTicks(100);
                Require(!tank.Climbing && tank.Position==halted,$"A disabled tank rolled on over the rubble from {halted} to {tank.Position}");

                foreach (var role in new[]{ Role.Hauler,Role.Line })
                {
                    game=Field(out tank);
                    var others=game.StageCheck(1,role,game.Map.Yard);
                    Put(tank,from,way*sense);
                    foreach (var p in others.People) Put(p,from-way*30,way);
                    game.Tick();
                    tank.Clamber(house,from+way*14,1.5f,game.Ticks);
                    game.AdvanceTicks(40);
                    foreach (var p in others.People) Put(p,from+way*13+Vector2.Perpendicular(way)*(p.Slot-others.People.Length/2)*.9f,Vector2.Perpendicular(way));
                    for (int i=0;i<200;i++)
                    {
                        game.Tick();
                        foreach (var p in others.People)
                            Require(role==Role.Line ? (p.Position-tank.Position).magnitude>1.6f : Gap(tank,p)>0,
                                $"A tank rolled over {(role==Role.Line ? "a man" : "a truck")} on its way out of the rubble");
                    }
                    foreach (var p in others.People) Put(p,from-way*30,way);
                    Require(game.AdvanceUntil(300,()=>!tank.Climbing),
                        $"A tank waited on for nobody: {tank.Trace(game.Map.Routes)}");
                }
            }

            // Houses fall beside a tank. Where it had a straight way out, the same house falls again with that way shut,
            // before he sets off or just after.
            int again=0, other=0, stuck=0;
            game=Field(out tank);
            map=game.Map;
            var (hull,size)=(Routes.WreckSize(tank.Team),Routes.WreckSize(game.StageCheck(1,Role.Hauler,map.Yard).Leader.Team));
            for (int k=0;k<game.Map.Structures.Count && again<12;k++)
            {
                if (Fall(k,default,default,Condition.Fit,0) is not { } first || (first.to-first.from).magnitude<7) continue;
                var state=new[]{ Condition.Fit,Condition.Unable,Condition.Dead }[again%3];
                var across=Vector2.Perpendicular(first.facing);
                if (Fall(k,first.from+(first.to-first.from).normalized*Mathf.Max(7,(first.to-first.from).magnitude*.6f),across,state,again/3%2*20) is not { } second) continue;
                again++;
                if ((second.to-first.to).magnitude>1) other++;
                if (tank.Climbing) stuck++;
            }
            Require(again>=6,$"Only {again} tanks had a long way out");
            return $"{again} ways out shut, {other} tanks took another, {stuck} still wait";

            (Vector2 from,Vector2 to,Vector2 facing)? Fall(int k,Vector2 shut,Vector2 across,Condition state,int after)
            {
                var b=map.Structures[k];
                if (b.Shell==null || b.Collapsed || b.Service!=null) return null;
                var beside=b.ToWorld(new Vector2(k%2==0 ? b.Half.x+2.9f : 0,k%2==0 ? 0 : -b.Half.y-2.9f));
                var facing=b.ToWorld(k%2==0 ? Vector2.up : Vector2.right)-b.Center;
                facing.Normalize();
                if (!map.Routes.Reachable(beside,map.Yard,Travel.Wheel) || map.Routes.Hits(beside,facing,hull)) return null;
                if (across!=default && (map.Routes.Hits(shut,across,size) || Routes.Overlap(size,shut,across,hull,beside,facing))) return null;
                game=Field(out tank);
                b=game.Map.Structures[k];
                Put(tank,beside,facing);
                Person truck=null;
                if (across!=default)
                {
                    truck=game.StageCheck(1,Role.Hauler,map.Yard).Leader;
                    if (after==0) Put(truck,shut,across);
                    truck.Health=state;
                }
                game.Tick();
                b.PendingDamage=b.Integrity=.004f;
                for (int i=0;i<30*Production.TicksPerSecond && (i<4 || tank.Climbing);i++)
                {
                    if (truck!=null && i==after) Put(truck,shut,across);
                    game.Tick();
                    Require(truck==null || truck.Scrapped || Gap(tank,truck)>-.01f,
                        $"{b.Model} at {b.Center} fell and its tank drove through a {(state==Condition.Fit ? "parked truck" : "wreck")} at {truck?.Position}");
                }
                return (beside,tank.Position,facing);
            }
        }

        // At half strength a building trades its model for the broken one. In front of the
        // camera all that goes must still stand at that moment, then come down in dust. A loss
        // that nobody saw is found at rest.
        // Panels, floors and beams of every length come down on level ground. No corner may go through it, on the way or at rest,
        // and none may hang in the air with nothing under it, or lie where soldiers climb the heap and stand on it.
        static void SlabsLie()
        {
            var map=new Battlefield(WatchLayout());
            foreach (var model in Houses)
            {
                var house=new Structure(map.Structures.Count,model,null,new Vector2(250,211),113,4,map.Routes,map.Yard,fallen:true);
                var lot=house.Half;
                float height=house.Height;
                var heap=house.Heap;
                var stands=house.Shell.stands;
                var pieces=new List<LoosePiece>();
                var random=new System.Random(7);
                float Range(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
                for (float y=1.5f;y<height;y+=3)
                for (int side=0;side<4;side++)
                for (int k=-1;k<=1;k++)
                {
                    bool flank=side<2;
                    float sign=side%2*2-1, wide=Range(.3f,flank ? lot.y : lot.x)*.5f;
                    var half=flank ? new Vector3(.15f,Range(.3f,1.5f),wide) : new Vector3(wide,Range(.3f,1.5f),.15f);
                    pieces.Add(new LoosePiece { Heavy=k==0,Half=half,Center=flank ? new Vector3(sign*(lot.x-.15f),y,k*lot.y*.6f) :
                        new Vector3(k*lot.x*.6f,y,sign*(lot.y-.15f)) });
                    pieces.Add(new LoosePiece { Heavy=true,Half=new Vector3(Range(.5f,2),.12f,Range(.5f,2)),
                        Center=new Vector3(Range(-.6f,.6f)*lot.x,y+1.4f,Range(-.6f,.6f)*lot.y) });
                }
                var fall=new HouseFall(pieces.ToArray(),0,heap,lot,height,1,new Vector2(lot.x,0),true,3,HouseFall.Survey(heap,_=>0f),HouseFall.Survey(heap,at=>NextDoor(at+new Vector2(.5f*HouseFall.Cell,0))),stands);
                float deep=0, high=0;
                for (int i=0;i<pieces.Count;i++)
                {
                    for (float t=0;t<=fall.End+.05f;t+=.05f) deep=Mathf.Min(deep,Bottom(i,t));
                    if (fall.Buried(i)) continue;
                    high=Mathf.Max(high,Gap(i));
                    Require(!Covers(i,OnTheWay),$"{model}: slab {i} lies on a soldier's way over the rubble");
                    Require(!Covers(i,NextDoor),$"{model}: slab {i} lies on the roof next door");
                }
                bool OnTheWay(Vector2 at) => System.Array.Exists(stands,stand =>
                {
                    for (int j=0;j<stand.way.Length;j+=3)
                        if (Vector2.Distance(at,new Vector2(-stand.way[j],stand.way[j+1]))<.35f) return true;
                    return false;
                });
                bool NextDoor(Vector2 at) => at.x>lot.x+2;
                bool Covers(int i,System.Func<Vector2,bool> there)
                {
                    fall.Pose(i,fall.End+1,out var at,out var turn,out _);
                    for (int k=0;k<49;k++)
                    {
                        // Its three middle planes from corner to corner, seen from above.
                        for (int n=0;n<3;n++)
                        {
                            var p=new Vector3(k%7-3,k/7-3,0)/3;
                            p=turn*Vector3.Scale(pieces[i].Half,n==0 ? p : n==1 ? new Vector3(p.x,0,p.y) : new Vector3(0,p.x,p.y));
                            var spot=new Vector2(at.x+p.x,at.z+p.z);
                            if (there(spot)) return true;
                        }
                    }
                    return false;
                }
                // From the heap or the street up to the nearest point of its box.
                float Gap(int i)
                {
                    fall.Pose(i,fall.End+1,out var at,out var turn,out float flat);
                    float gap=float.PositiveInfinity;
                    for (int k=0;k<7*7*7;k++)
                    {
                        var p=turn*Vector3.Scale(pieces[i].Half,new Vector3(k%7-3,k/7%7-3,k/49-3)/3);
                        gap=Mathf.Min(gap,at.y+p.y*flat-heap.At(new Vector2(at.x+p.x,at.z+p.z)));
                    }
                    return gap;
                }
                float Bottom(int i,float t)
                {
                    fall.Pose(i,t,out var at,out var turn,out float flat);
                    var h=pieces[i].Half;
                    return at.y-flat*(Mathf.Abs((turn*Vector3.right).y)*h.x+Mathf.Abs((turn*Vector3.up).y)*h.y+Mathf.Abs((turn*Vector3.forward).y)*h.z);
                }
                // Loose slabs lie on the finished heap, which is known at the middle of each of its cells.
                Require(deep>-.05f && high<HouseFall.Strewn+.5f*HouseFall.Cell*Laws.RubbleSlope,$"{model} drives a slab {-deep:F2} m into the street or leaves one {high:F2} m up in the air");
            }
        }

        static void BreakingUp()
        {
            SlabsLie();
            // Every house leaves a ruin of its own, on both kinds of ground.
            foreach (var model in Houses)
            {
                Require(Architecture.Shell(model).fallen.Length>0,model+" leaves no cover when it falls");
                foreach (var drawn in new[]{ model,"Salt"+model })
                {
                    var asset=Resources.Load<GameObject>("Field/Models/"+drawn);
                    if (asset) Require(Array.Exists(asset.GetComponentsInChildren<MeshFilter>(),m=>m.name==drawn+"_Fallen"),drawn+" leaves no ruin");
                }
            }
            // Worn down to half and then to nothing, in sight and out of it, and gone in a single hit.
            var ways=new List<System.Action>();
            foreach (var model in Houses)
            foreach (var (seen,once) in new[]{ (true,false),(true,true),(false,false) })
                ways.Add(()=>Break(model,seen,once));
            FieldChecks.All(ways.ToArray());
        }

        // While a storey comes or goes, its floor, its furniture and its walls are see-through. The nearest of them still
        // has to hide the others, or the bare boards are painted over the carpet and the sofa.
        static void FloorChange(string model)
        {
            var (game,house)=WatchGame(model,10);
            using var stage=new CheckView(game,house.Center.World(house.Foundation+house.Height*.5f),54);
            {
                var lens=stage.Lens;
                float original=lens.orthographicSize;
                lens.orthographicSize=CityPicture.Reveals*lens.pixelHeight;
                stage.Frame();
                var b=stage.View.buildings[house.Id];
                var shell=b.Distant?.Body;
                Require(shell && shell.enabled && b.Whole.forceRenderingOff &&
                    shell.GetComponent<MeshFilter>().sharedMesh.name.EndsWith("_LOD2"),"Missing distant shell");
                lens.orthographicSize=lens.pixelHeight;
                stage.Frame();
                Require(shell.enabled && shell.GetComponent<MeshFilter>().sharedMesh.name.EndsWith("_LOD3"),
                    "Missing map-scale shell for "+model);
                stage.Open.Add(house.Id);
                stage.Frame();
                Require(!shell.enabled && !b.Whole.forceRenderingOff,"The distant shell covers an open house");
                lens.orthographicSize=original;
            }
            stage.Open.Add(house.Id);
            for (int i=0;i<20;i++) stage.Frame();
            var body=stage.Body(house);
            Require(body,"missing "+model);
            // Up, on to the roof where there is one, and down again.
            for (int change=0;change<(house.RoofAccess ? 3 : 2);change++)
            {
                bool below=stage.View.LookingDownstairs(house);
                stage.View.SwitchFloor(house);
                int most=0, fading=0;
                for (int i=0;i<10;i++)
                {
                    stage.Frame();
                    fading=0;
                    foreach (var part in body.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (!part.enabled) continue;
                        var skins=part.sharedMaterials;
                        bool clear=skins[0].renderQueue>=(int)UnityEngine.Rendering.RenderQueue.Transparent;
                        if (clear) ++fading;
                        Require(clear ? Array.Exists(skins,m=>m.renderQueue<skins[0].renderQueue && m.GetFloat("_ZWrite")==1) :
                            Array.TrueForAll(skins,m=>m.renderQueue<=(int)UnityEngine.Rendering.RenderQueue.GeometryLast),
                            $"{part.name} {(clear ? "lets what lies behind it show through" : "kept its veil")} at change {change}, frame {i}");
                    }
                    most=Mathf.Max(most,fading);
                }
                bool storey=below || stage.View.LookingDownstairs(house);
                Require(most>(storey ? 1 : 0) && fading==0,
                    $"{model} changed floors {change} with {most} parts fading, {fading} of them still after half a second");
            }
        }

        static void Break(string model,bool seen,bool once)
        {
            var (game,house)=WatchGame(model,10);
            // The flat ground of the checks is desert, where a farm is drawn as its flat-roofed desert model.
            string drawn=(house.Desert ? "Salt" : "")+model;
            foreach (var team in game.Teams(1)) team.Isolated=!seen;
            using (var stage=new CheckView(game,house.Center.World(house.Foundation+house.Height*.5f),54,seen))
            {
                var view=stage.View;
                void Frame(int ticks=1) => stage.Frame(ticks);
                Frame();
                var body=stage.Body(house);
                Require(body,"missing "+drawn);

                // Every 30 cm of what the building shows, apart from its panes and, if so asked, from what has come off or
                // from the heap, which waits under the ground and comes up as the house comes down.
                HashSet<Vector3Int> Drawn(bool standing=false,bool heap=true)
                {
                    var drawn=new HashSet<Vector3Int>();
                    foreach (var part in body.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (!part.enabled || part.forceRenderingOff || part.name.EndsWith("_Glass",StringComparison.Ordinal) ||
                            !heap && part.name.Contains("_Fallen")) continue;
                        // Rubble at rest is with the graphics card alone.
                        var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                        if (!mesh.isReadable || standing && mesh.name==FieldView.BrokenOff) continue;
                        var v=mesh.vertices;
                        var t=mesh.triangles;
                        for (int i=0;i<v.Length;i++) v[i]=part.transform.TransformPoint(v[i])/.3f;
                        for (int i=0;i<t.Length;i+=3)
                        {
                            Vector3 a=v[t[i]], b=v[t[i+1]]-a, c=v[t[i+2]]-a;
                            int steps=Mathf.CeilToInt(Mathf.Max(b.magnitude,Mathf.Max(c.magnitude,(b-c).magnitude)));
                            for (int j=0;j<=steps;j++)
                            for (int k=0;k<=steps-j;k++) drawn.Add(Vector3Int.RoundToInt(a+(b*j+c*k)/Mathf.Max(1,steps)));
                        }
                    }
                    return drawn;
                }
                static int Lowest(HashSet<Vector3Int> all)
                {
                    int low=int.MaxValue;
                    foreach (var p in all) low=Mathf.Min(low,p.y);
                    return low;
                }
                // How high every corner of the ruin and its heap lies. Null while they are not drawn.
                float[] Heap()
                {
                    var part=Array.Find(body.GetComponentsInChildren<MeshRenderer>(),r=>r.enabled && r.name.EndsWith("_Fallen",StringComparison.Ordinal));
                    return part ? Array.ConvertAll(part.GetComponent<MeshFilter>().sharedMesh.vertices,v=>part.transform.TransformPoint(v).y) : null;
                }
                static float Missing(HashSet<Vector3Int> before,HashSet<Vector3Int> now)
                {
                    int gone=0;
                    foreach (var p in before)
                    {
                        bool found=false;
                        for (int i=0;i<27 && !found;i++) found=now.Contains(p+new Vector3Int(i%3-1,i/3%3-1,i/9-1));
                        if (!found) gone++;
                    }
                    return gone/(float)before.Count;
                }

                // All that stood is still there in the first frame, and the walls take the time
                // that gravity gives them.
                void Falls(HashSet<Vector3Int> before,string what)
                {
                    float gone=Missing(before,Drawn());
                    Require(gone<.01f,$"{gone:P0} of the {what} {drawn} vanished in one frame");
                    float half=.5f*Mathf.Sqrt(house.Height/9.81f);
                    int deepest=Mathf.Min(Lowest(before),Lowest(Drawn(heap:false)));
                    float[] first=Heap(), heap=first;
                    void Look()
                    {
                        Frame();
                        var now=Heap();
                        for (int i=0;i<heap?.Length;i++)
                            Require(now?.Length==heap.Length && now[i]>=heap[i]-.001f,$"the heap of the {what} {drawn} sank or vanished");
                        first??=now;
                        heap=now;
                    }
                    for (int i=0;i<half/Skirmish.Step;i++) Look();
                    var midway=Drawn();
                    for (int i=0;i<70 || view.Falling(house);i++)
                    {
                        Require(i<200,$"the {what} {drawn} never came to rest");
                        Look();
                        if (i%10==0) Require(Lowest(Drawn(heap:false))>=deepest-1,$"the {what} {drawn} went through the ground");
                    }
                    Require(!midway.SetEquals(Drawn()),$"the {what} {drawn} was down after {half:F1} s");
                    if (!house.Collapsed) return;
                    // What came up lies as high as the heap that stops men and bullets.
                    float top=float.NegativeInfinity;
                    for (int i=0;i<heap?.Length;i++) if (heap[i]>first[i]+.1f) top=Mathf.Max(top,heap[i]-house.Foundation);
                    float law=house.Heap.Top;
                    Require(top>.8f*law,$"the heap of the {what} {drawn} came up to {top:F2} m, the law gives {law:F2} m");
                }

                if (once)
                {
                    var stood=Drawn();
                    house.Integrity=0;
                    Frame();
                    Falls(stood,"whole");
                    return;
                }

                // Just enough to break it. What stands sinks further with every further loss of strength.
                house.PendingDamage=.504f;
                while (house.Integrity>=.504f) Frame();
                var whole=Drawn();
                var built=new HashSet<Vector3Int>(whole);
                int clouds=view.FilmClouds;
                while (!house.Damaged) Frame();
                if (seen)
                {
                    Falls(whole,"whole");
                    Require(view.FilmClouds>clouds,model+" came down without dust");
                }
                // The rubble at the foot of a wall hides nothing of what the wall has lost.
                float gone=Missing(whole,Drawn(standing:true));
                Require(gone>.03f,$"{model} lost only {gone:P0} {(seen ? "in sight" : "out of sight")}");
                var rest=Drawn();
                for (int i=0;i<20;i++) Frame();
                Require(rest.SetEquals(Drawn()),$"{model} kept falling after {(seen ? "it was down" : "a break out of sight")}");
                if (!seen) return;

                // The last hit. What the ruin lacks comes down the same way, and no wall appears that had gone.
                house.PendingDamage=house.Integrity;
                while (house.Integrity>.004f) Frame();
                whole=Drawn();
                while (!house.Collapsed) Frame();
                Falls(whole,"broken");
                // Only what stands out of the heap is wall. Beams and slabs that came off lie on top of it, and its own lumps
                // are up to half a metre high.
                var ruin=Drawn(standing:true);
                ruin.RemoveWhere(p=>p.y*.3f<house.Foundation+.6f+
                    house.Heap.At(house.ToLocal(new Vector2(p.x*.3f,p.z*.3f))));
                Require(ruin.Count>0,model+" left nothing standing");
                // Fallen floors may lie where nothing stood. A wall may not come back.
                int tall=ruin.Count;
                ruin.RemoveWhere(p=>Missing(new HashSet<Vector3Int>{ p },built)>0);
                Require(Missing(ruin,whole)*ruin.Count<.1f*tall,model+" left walls that were gone before");
            }
        }

        // A bunker has no loose pieces, only dust. It rises for whoever sees the end, not for a ruin.
        static void OldRuin()
        {
            foreach (var seen in new[]{ true,false })
            {
                // No map has a bunker of its own. Every one is dug by an army.
                var game=WatchLayout().Duel();
                var bunker=Raise(game,Works.Bunker,game.Company.Yard+new Vector2(30,10));
                foreach (var team in game.Teams(1)) team.Isolated=true;
                using var stage=new CheckView(game,bunker.Center.World(bunker.Foundation+1),54,seen);
                if (seen) stage.Frame();
                int clouds=stage.View.FilmClouds;
                bunker.Integrity=0;
                stage.Frame(seen ? 1 : 200);
                stage.Frame();
                Require(stage.View.FilmClouds>clouds==seen,seen ? "a bunker went without dust" : "an old ruin raised fresh dust");
            }
        }

        // Direct hits it takes to bring down a house, without its fires: the game's own yardstick.
        static void Yardstick()
        {
            int Hits(BlastCharge charge,float floor) => Mathf.CeilToInt(1/Laws.HouseLoss(charge.Breach,floor));
            foreach (var (floor,least,most) in new[]{ (50f,3,4),(70f,3,4),(160f,6,8),(357f,10,14) })
            {
                int heavy=Hits(BlastCharge.Howitzer,floor);
                float mortar=Laws.HouseLoss(BlastCharge.Howitzer.Breach,floor)/Laws.HouseLoss(BlastCharge.Mortar.Breach,floor);
                Require(heavy>=least && heavy<=most,$"{floor} m2 takes {heavy} hits of a howitzer");
                Require(mortar>=2 && mortar<=3,$"a mortar needs {mortar:F1} times as many hits");
                Require(Hits(BlastCharge.Tank,floor)>heavy,"a tank round does as much as a howitzer");
            }
            Require(1/Laws.HouseLoss(.0002f,50)>5000,"rifle fire brings down a house");
        }

        // Shells drive a squad out of a house from half its strength. It goes back in once they stop, and stays if told to hold.
        static void ShelledOut()
        {
            foreach (bool hold in new[]{ false,true })
            {
                var game=Vale.Load(District.RedSalt).Duel();
                var house=game.Map.Structures.Find(b=>b.Model=="MerchantHouse");
                var (men,group)=game.Stage(1,Role.Line,house.Door);
                Require(game.Garrison(group,house) && game.Wait(()=>men.People.All(p=>p.AtPost),60),"the squad never took the house");
                if (hold)
                {
                    game.Stop(group);
                    Require(game.Wait(()=>men.Holding,10),"the order to hold never arrived");
                }
                int In() => men.People.Count(p=>p.Inside);
                // Too light to start a fire.
                void Shell() => game.Damage(house,BlastCharge.LowPressure.Breach,house.Center.World(house.Foundation+house.Height));
                while (house.Integrity-house.PendingDamage>.6f) Shell();
                game.AdvanceTicks(200);
                Require(In()==men.People.Length && !house.Damaged,"left a house that still stands well");
                while (house.Integrity-house.PendingDamage>=.5f) Shell();
                if (hold)
                {
                    game.AdvanceTicks(400);
                    Require(In()>0,"left the house against the order to hold");
                    continue;
                }
                Require(game.Wait(()=>In()==0,20) && !house.Collapsed,"nobody left the shelled house in time");
                Require(men.People.All(p=>p.Mobile && !house.Contains(p.Position)),"somebody was lost on the way out");
                Require(game.Wait(()=>In()>0,40),"nobody went back in once it was quiet");
            }
        }

        static string StructuralDamage()
        {
            var game=Vale.Load(District.RedSalt).Duel();
            var house=game.Structures[0];
            var mill=game.Structures[1];
            var hall=game.Map.Structures.Find(b=>b.Model=="GrandBazaar");

            // Seven close-range IFV bursts used to level an entire building.
            var muzzle=mill.ToWorld(new Vector2(0,-4)).World(game.Map.Natural(mill.Center)+1.5f);
            var path=ShotPath.First(game.Map,muzzle,mill.Center.World(muzzle.y));
            Require(path.Wall==mill,"autocannon missed the mill door");
            var shot=new Shot(muzzle,path.Point,1,game.Ticks,false,true,Weapon.Autocannon,Strike.Wall,wallId:mill.Id,path:path);
            int rounds=7*VehicleLibrary.For("IFV").Gun.Burst;
            for (int i=0;i<rounds;i++) game.Impact(shot,null,mill,false);

            // Even the ranging round lands on the roof. Wait for all damage to propagate.
            void Mission(Structure b)
            {
                for (int i=0;i<=Skirmish.EffectRounds;i++) game.Detonate(b.ToWorld(Vector2.right));
            }
            Mission(house);
            Mission(hall);
            Require(game.Wait(()=>house.PendingDamage==0 && hall.PendingDamage==0 && mill.PendingDamage==0,15),
                "structural damage did not settle");
            string result=$"{rounds} autocannon hits left {mill.Integrity:P0}, mortar mission left house {house.Integrity:P0}, hall {hall.Integrity:P0}";
            Require(mill.Integrity<1 && mill.Stage==0 && house.Damaged && !house.Collapsed &&
                hall.Stage==1 && hall.Integrity>house.Integrity,result);
            Mission(house);
            Require(game.Wait(()=>house.Collapsed,15),"sustained fire left the house standing");
            RuinPlaces(game.Map,house);

            var guard=game.StageCheck(-1,Role.Line,mill.Door).Leader;
            Require(GoIn(game.Map,mill,guard) && game.Wait(()=>guard.AtPost,20),"mill watch missed its window");
            var window=mill.PortOrigin(guard.Post).World(mill.Foundation+guard.FloorHeight+mill.PortHeight(guard.Post));
            var from=window+mill.Facing(guard.Post).World(0)*20;
            game.Impact(new Shot(from,window,1,game.Ticks,true,true,Weapon.Cannon,Strike.Person),guard,mill,false);
            Require(guard.Injuries>0 && mill.PendingDamage==0,"a solid round through the window also broke the wall");
            return result;
        }

        static void TornRoof()
        {
            var map=new Battlefield(Vale.Load(District.RedSalt));
            var house=map.Structures.Find(b=>b.Model=="Farm" && !b.HasTerrace && Mathf.Abs(Mathf.DeltaAngle(0,4*b.Yaw))>40);
            Require(house!=null,"missing rotated Red Salt farmhouse");
            // The pitched roof Foundry's farmhouses have. The flat desert roof has its own check.
            house.Desert=false;
            // The neighbour's lower eave extends under the torn end of the pitch.
            var barn=new Structure(map.Structures.Count,"Barn","Barn",house.ToWorld(new Vector2(0,-6.5f)),house.Yaw,5,map.Routes);
            var pair=new List<Structure>{house,barn};
            float ground=map.Natural(house.Center);
            map.Structures.Add(barn);
            var start=house.ToWorld(new Vector2(0,-10)).World(ground+7.4f);
            var end=house.Center.World(ground+.3f);
            var throughBoth=new Ray(start,end-start);
            Require(FieldGame.StructureUnder(map,throughBoth,end,out _)==barn,
                "a farther house listed first stole the barn roof");
            var eave=house.ToWorld(new Vector2(.951f,-3));
            var pointer=new Ray(eave.World(ground+9),Vector3.down);
            Structure UnderEave() => FieldGame.StructureUnder(map,pointer,eave.World(ground+1),out _);
            ShotPath Drop(float x,float z)
            {
                var at=house.ToWorld(new Vector2(x,z));
                var a=at.World(ground+9);
                var b=at.World(ground+1);
                var hit=ShotPath.Toss(map,a,b,default,pair);
                pair.Reverse();
                var other=ShotPath.Toss(map,a,b,default,pair);
                Require(hit.Wall==other.Wall && hit.Point.Equals(other.Point) && hit.Normal.Equals(other.Normal),
                    "roof drop depended on candidate order");
                return hit;
            }

            house.Integrity=.49f;
            Require(UnderEave()==barn,"the missing roof still caught the pointer");
            var inside=Drop(.949f,-2);
            var edge=Drop(.95f,-2);
            var gap=Drop(.951f,-2);
            Require(inside.Wall==house && edge.Wall==house && Mathf.Abs(edge.Point.y-ground-6.244f)<.001f &&
                Mathf.Abs(edge.Point.y-inside.Point.y)<.001f && edge.Normal.y is >.91f and <.92f &&
                Vector3.Dot(edge.Normal,house.Facing(0).World(0))>.4f,"drop fell through the surviving roof edge");
            Require(gap.Wall==house && Mathf.Abs(gap.Point.y-ground-house.Floor-Structure.Upstairs)<.001f &&
                gap.Normal==Vector3.up && Drop(.951f,-3).Wall==barn,"the torn pitch covered the room or adjacent eave");
            house.Fortification=1;
            house.Integrity=1;
            Require(UnderEave()==house,"the repaired roof did not cover the barn again");
            var repaired=Drop(.951f,-2);
            Require(repaired.Wall==house && Mathf.Abs(repaired.Point.y-edge.Point.y)<.001f &&
                Vector3.Dot(repaired.Normal,edge.Normal)>.999f && Drop(.951f,-3).Wall==house,
                "repair failed to restore the upper slope");
            Ridge(map);
            InnRidge(map);
            // A shot across the feature and a parallel shot over the open roof.
            void CheckRoof(string model,float height,float solid,float clear)
            {
                var hall=map.Structures.Find(b=>b.Model==model);
                Require(hall!=null,"missing "+model);
                float high=map.Natural(hall.Center)+height, reach=hall.Half.x+1;
                bool Hit(float z) => ShotPath.Crosses(map,hall,
                    hall.ToWorld(new Vector2(-reach,z)).World(high),hall.ToWorld(new Vector2(reach,z)).World(high));
                Require(Hit(solid) && !Hit(clear),$"{model} missed its roof profile at {height} m");
                hall.Integrity=.49f;
                Require(!Hit(solid),model+" kept blocking shots after losing the roof");
                hall.Integrity=1;
                Require(Hit(solid),model+" repairs left the roof open");
            }
            CheckRoof("GrandBazaar",8,0,3.6f);
            CheckRoof("SaltExchange",8.35f,0,5.45f); // Raised drum
            CheckRoof("SaltExchange",11,-4.49f,4.8f); // Wind towers
            CheckRoof("DryingHall",8.7f,0,6.25f); // Ridge vent
        }

        static void Ridge(Battlefield map)
        {
            var barn=map.Structures.Find(b=>b.Center==new Vector2(367,804));
            Require(barn is { Model:"Barn", Yaw:0 },"missing Red Salt barn");
            barn.Desert=false; // Only a pitched roof has a ridge.
            float peak=map.Natural(barn.Center)+5.085f;
            Vector3 P(float x,float z,float y) => barn.ToWorld(new Vector2(x,z)).World(peak+y);
            ShotPath Strike(Vector3 from,Vector3 to)
            {
                var hit=ShotPath.First(map,from,to,true);
                var resumed=ShotPath.Remaining(map,from,to,true,hit.Time*.75f,0);
                Require(hit.Wall==barn && hit.Normal.y>.9f && resumed.Wall==barn &&
                    resumed.Point.Equals(hit.Point) && resumed.Normal.Equals(hit.Normal) && resumed.Bend.Equals(hit.Bend),
                    "continuing a rocket changed the ridge contact");
                Require(ShotPath.Remaining(map,from,to,true,hit.Time+.0001f,0).Passed,
                    "the far pitch caught a rocket past the ridge");
                return hit;
            }

            foreach (int side in new[]{-1,1})
            {
                // One representable step on either side of the 8.35 m ridge.
                float z=side/16384f;
                var hit=Strike(P(-2,z,1),P(2,z,-1));
                Require(hit.Point.y<peak && side*hit.Normal.z>.4f,"the opposite roof pitch took the hit");
                // At t=.5 the accelerating shot has covered 41% of the horizontal run.
                var from=P(0,side*41/64f,1.29375f);
                var to=P(0,-side*59/64f,-2.45625f);
                var tie=Strike(from,to);
                Require(Mathf.Abs(tie.Time-.5f)<.00001f && Mathf.Abs(tie.Point.y-peak)<.00001f &&
                    side*tie.Normal.z>.4f,"a rocket slipped between the pitches or changed sides");
                var graze=Strike(P(0,side*41/16f,-.375f),P(0,-side*59/16f,-.375f));
                Require(Mathf.Abs(graze.Time-.5f)<.00001f && side*graze.Normal.z>.4f,
                    "grazing the crest produced an underside hit");
                var near=Strike(from-Vector3.up*.0001f,to-Vector3.up*.0001f);
                Require(near.Time<.5f && side*near.Normal.z>.4f,"the far slope stole the near ridge hit");
            }
            barn.Integrity=.49f;
            var start=P(1.7f,-.001f,1);
            var end=P(2.7f,-.001f,-1);
            Require(ShotPath.First(map,start,end,true).Passed && ShotPath.Remaining(map,start,end,true,.4f,0).Passed,
                "the surviving pitch covered the torn gap");
            barn.Integrity=1;
            Require(Strike(start,end).Normal.z<-.4f,"repair did not restore the near pitch");
        }

        static void InnRidge(Battlefield map)
        {
            var inn=map.Structures.Single(b=>b.Model=="Inn" && b.Center.y==767 && b.Center.x>map.Size.Center.x);
            Require(inn is { Model:"Inn", Yaw:0 },"missing Red Salt inn");
            inn.Desert=false; // Only a pitched roof has a ridge.
            float peak=map.Natural(inn.Center)+8.5f;
            Vector3 P(float x,float z,float y) => inn.ToWorld(new Vector2(x,z)).World(peak+y);
            ShotPath Drop(float x,float z) => ShotPath.First(map,P(x,z,1),P(x,z,-1));
            bool Pitch(ShotPath hit,int side)
            {
                var normal=new Vector3(-side*(8.5f-inn.Plan.top-.1f),inn.Half.x+.33f,0).normalized;
                return hit.Wall==inn && (hit.Normal-normal).sqrMagnitude<1e-8f;
            }

            inn.Integrity=.49f;
            // The torn end rounds to -0.2210083 here. Model X is mirrored in the world.
            foreach (int side in new[]{-1,1})
            {
                var edge=Drop(side/16384f,-.221f);
                var tie=ShotPath.First(map,P(side*.5f,-.221f,1),P(-side*.5f,-.221f,-1));
                Require(Pitch(edge,side) && edge.Point.y<peak &&
                    Pitch(tie,side) && Mathf.Abs(tie.Point.y-peak)<.00001f && tie.Normal.y>.8f,
                    "the torn inn ridge lost its incoming pitch at the joint");
            }
            var exposed=Drop(0,-.222f);
            Require(Pitch(exposed,-1) && Drop(.001f,-.222f).Passed,
                "the exposed inn ridge disappeared or spanned the torn roof");
            inn.Integrity=1;
            Require(Pitch(Drop(.001f,-.222f),1),"repair left the inn ridge open");
        }

        static void Station(Site post,Faction faction)
        {
            var station=FieldView.SiteCourses.Station(new Blockwork(),null,faction);
            var desk=new CommandPost();
            uint Draw(float progress)
            {
                station.Show(progress);
                return station.Mesh.GetIndexCount(0);
            }
            uint View(int side) => Draw(FieldView.StationState(post,side));
            try
            {
                int owner=post.Side;
                uint frame=Draw(.35f);
                uint almost=Draw(.99f*FieldView.StationReady);
                uint empty=View(owner);
                var fixedParts=new HashSet<int>(station.Mesh.triangles);
                post.Ammo=post.Goal/2;
                uint half=View(owner);
                post.Ammo=post.Goal;
                uint full=View(owner);
                Require(frame>0 && frame<almost && almost<empty && empty<half && half<full,
                    faction+" station or supplies failed to assemble");
                var vertices=station.Mesh.vertices;
                foreach (var v in vertices)
                {
                    Require(new Vector2(v.x,v.z).magnitude<Skirmish.PostRadius-1.25f,"station overlaps the ring");
                    Require(v.y<=post.Host.Height+.001f,faction+" station exceeds its host height");
                }
                foreach (int i in station.Mesh.triangles)
                    if (!fixedParts.Contains(i))
                        Require(Mathf.Abs(vertices[i].x)>Trenchworks.LandingHalfWidth,faction+" stores block the landing");

                Require(View(-owner)==empty && !FieldView.ShowsSite(post,-owner,false),
                    "unreported station lost its shell or showed its service");
                Require(FieldView.ShowsSite(post,-owner,true) && View(-owner)==empty && !FieldView.ShowsSite(post,-owner,false),
                    "reveal leaked stores or marked a site seen");
                post.Seen=true;
                desk.SiteReport(0,post.Type,post.Position,true,1);
                Require(desk.OccupiedAt(post.Position)==1 && View(-owner)==empty,"reported station missing or showing rival stores");
                post.Lost=true;
                desk.SiteReport(0,post.Type,post.Position,false,2);
                Require(View(owner)==empty && View(-owner)==empty && FieldView.ShowsSite(post,-owner,false),
                    "capture destroyed the station or left supplies on show");
                post.Lost=false;
                Require(View(-owner)==empty && desk.OccupiedAt(post.Position)<0,"unreported retake leaked ownership");
                desk.SiteReport(0,post.Type,post.Position,true,3);
                Require(View(-owner)==empty && desk.OccupiedAt(post.Position)==3,"retake report lost or revealed supplies");
                Require(View(owner)==full,"retaken station did not restore its stock");
                post.Ammo=0;
                Require(View(owner)==empty,"station kept empty supply crates");
                post.Lost=true;
                post.Host.Integrity=0;
                uint deck=View(owner);
                Require(deck>0 && deck<frame && View(-owner)==deck,"collapsed station did not leave its deck");
                Require(!FieldView.ShowsSite(post,owner,false) && !FieldView.ShowsSite(post,-owner,false) &&
                    !FieldView.ShowsSite(post,-owner,true),"destroyed station labelled as taken");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(station.Panels.gameObject);
                UnityEngine.Object.DestroyImmediate(station.Mesh);
            }
        }

        static string PostRing()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var map=game.Map;
            var f=game.Company;
            const float yaw=27;
            var spot=game.FindSite(f,Works.Outpost,f.Yard+new Vector2(26,8),yaw,4);
            Require(spot.HasValue,"no ground for a rotated post");
            var at=spot.Value;
            var hub=new TrenchHub(Blueprint.Of(Works.Outpost),at,yaw,f.Side);
            var clear=new List<int>();
            for (int i=0;i<4;i++) if (game.PortOpen(hub,i)) clear.Add(i);
            Require(clear.Count>=2,"post fixture needs two clear approaches");
            void Touch(int face) => map.Excavate(hub.Port(face)+hub.Normal(face),hub.Port(face));
            Touch(clear[0]);
            game.Complete(new Assignment { Type=Works.Outpost,Side=f.Side,Start=at,End=at,Yaw=yaw });
            var host=f.Sites.Find(s=>s.Type==Works.Outpost).Host;
            foreach (var batch in map.Banks.Batches)
                foreach (var cut in batch.Cuts)
                    Require(!cut.Pending,"an outpost left an unfinished bank after joining a spur");
            Require(host.Capacity==12 && map.CutWeight(at)==0,"outpost has no central island or missing places");
            bool Dug(Vector2 p) => map.CutWeight(p)>=Battlefield.TrenchFloor && map.Routes.Free(p,Travel.Foot);
            for (int i=0;i<host.Capacity;i++) Require(Dug(host.Post(i)),"post above the floor or obstructed");
            for (int i=0;i<96;i++)
                Require(Dug(Footprint.ToWorld(Vector2.up*Skirmish.PostRadius,at,i*360f/96)),"break in the walkable ring");
            var second=clear[1];
            var gap=(hub.Sill(second)+hub.Port(second))*.5f;
            Require(!Dug(gap),"an unconnected entry was dug");
            map.Routes.Scenery(gap,.9f,Travel.Foot,false);
            Require(!game.PortOpen(hub,second),"preview offered an obstructed approach");
            Touch(second);
            Require(map.CutWeight(gap)<Battlefield.TrenchFloor,"approach cut through an obstacle");
            map.Routes.Scenery(gap,.9f,Travel.Foot,true);
            map.Excavate(hub.Port(second),hub.Port(second)+Vector2.Perpendicular(hub.Normal(second)));
            for (int i=0;i<2;i++)
                for (int j=0;j<=20;j++)
                    Require(Dug(Vector2.Lerp(hub.Sill(clear[i]),hub.Port(clear[i]),j*.05f)),"break between the landing and ring");
            foreach (var faction in new[]{ Faction.Union,Faction.Frontier })
            {
                host.Integrity=1;
                host.Service.Seen=host.Service.Lost=false;
                Station(host.Service,faction);
            }
            return "walkable outpost, both station layouts, reports, capture and collapse";
        }

        // Every blueprint goes up on ordinary ground: services
        // inside the base area, field works there and beside a squad far out.
        static string Placeable()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            f.Supplies+=5000;
            f.Personnel+=200;
            var far=Vector2.Lerp(f.Yard,game.Map.Opposite,.42f);
            Require(game.Map.Routes.Nearest(far,Travel.Foot,out far,12),"no open ground mid-map");
            int placed=0;
            foreach (var plan in Blueprint.Catalog)
            {
                if (!plan.Placeable) continue;
                foreach (var near in new[]{ f.Yard, far })
                {
                    bool ok=false;
                    if (plan.Line)
                        for (int i=0;i<300 && !ok;i++)
                        {
                            var p=near+new Vector2(Mathf.Cos(i*2.39996f),Mathf.Sin(i*2.39996f))*(6+i*.06f);
                            ok=game.CheckWork(plan.Type,p,p+new Vector2(10,0))==null;
                        }
                    else ok=game.FindSite(f,plan.Type,near,0,4)?.magnitude>0;
                    Require(ok,$"no ordinary ground for a {plan.Name} near {(near==far ? "the middle" : "the HQ")}");
                    ++placed;
                }
            }
            return $"{placed} placements on ordinary ground";
        }

        // Each refusal names one plain reason, found where it really applies.
        static string Reasons()
        {
            var game=new Skirmish(Vale.Load(District.RedSalt),CheckStage.InTheYard());
            var f=game.Company;
            f.Supplies+=5000;
            var map=game.Map;
            string At(Vector2 p,Works type=Works.MGNest) => game.Placement(f,type,p,0);
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && (house==null || (b.Center-f.Yard).sqrMagnitude<(house.Center-f.Yard).sqrMagnitude)) house=b;
            Require(At(house.Center)=="Blocked by "+house.Name,$"on {house.Name}: {At(house.Center)}");
            var wanted=new[]{ "Too steep", "On a road" };
            var found=new HashSet<string>();
            for (int y=8;y<map.Height-8 && found.Count<wanted.Length;y+=3)
            for (int x=8;x<map.Width-8 && found.Count<wanted.Length;x+=3)
            {
                var p=new Vector2(x,y);
                string why=At(p);
                if (Array.IndexOf(wanted,why)>=0) found.Add(why);
            }
            foreach (var why in wanted) Require(found.Contains(why),"never refused: "+why);
            found.Add("Blocked by "+house.Name);
            var spot=game.FindSite(f,Works.Clinic,f.Yard,0,8);
            Require(spot.HasValue,"no clinic site");
            // An enemy there is the player's risk, and he is told. Empty stores only make the crew wait.
            string safe=game.Danger(f,spot.Value);
            game.Headquarters.Contacts[-77]=new Sighting(-77,game.Ticks,"check",spot.Value+new Vector2(12,0),Vector2.left,Role.Line);
            string risk=game.Danger(f,spot.Value);
            Require(safe==null && risk=="Enemy reported 12 m away" && game.CheckWork(Works.Clinic,spot.Value,spot.Value)==null,"enemy near: "+risk);
            game.Headquarters.Contacts.Remove(-77);
            f.Supplies=0;
            Require(game.CheckWork(Works.Clinic,spot.Value,spot.Value)==null,"no supplies: "+game.CheckWork(Works.Clinic,spot.Value,spot.Value));
            f.Sites[0].Lost=true;
            string poor=game.CheckWork(Works.Clinic,spot.Value,spot.Value);
            Require(poor!=null && poor.StartsWith("Need ",StringComparison.Ordinal),"no supplies and no more trucks: "+poor);
            found.Add(poor);
            return "reasons: "+string.Join(", ",found);
        }

        // The verge of a road may be closed to the middle of a vehicle. Then one has to get past within two metres of it,
        // straight along the road and by its real outline.
        static bool Passable(Battlefield map,Vector2 verge,Vector2 hull)
        {
            for (int turn=0;turn<16;turn++)
            {
                float angle=turn*Mathf.PI/16;
                var way=new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle));
                for (float aside=-2;aside<=2;aside+=.25f)
                {
                    var past=verge+Vector2.Perpendicular(way)*aside;
                    bool clear=map.Routes.OpenSegment(past-way*4,past+way*4,Travel.Wheel);
                    for (float along=-4;along<=4 && clear;along+=.5f)
                        clear=map.OnRoad(past+way*along) && !map.Routes.Hits(past+way*along,way,hull);
                    if (clear) return true;
                }
            }
            return false;
        }

        static void Market(Skirmish game)
        {
            var market=game.Towns[2];
            var map=game.Map;
            const int reach=60;
            foreach (var army in game.Armies)
            {
                var entrance=market.Center+(army.Yard-market.Center).normalized*reach;
                Require(map.Routes.OpenSegment(entrance,market.Center,Travel.Foot),"blocked market alley from "+army.Side);
                var teams=game.Sections(army.Side);
                Require(teams.Count==4 && teams[3].Role==Role.Mole && teams[0].Role==Role.Line && teams[1].Role==Role.Line && teams[2].Role==Role.Hauler,
                    "wrong Red Salt opening at "+army.Side);
                foreach (var team in teams)
                    Require(map.Routes.Reachable(team.Leader.Position,market.Center,team.Stats.Travel),
                        team.Call+" cannot reach "+market.Name);
            }
            // The longest and the widest hull there is, with the room a driver keeps beside something that stands.
            var hull=Vector2.zero;
            foreach (var unit in Profile.Roster)
                if (!unit.Human && !unit.Helicopter) hull=Vector2.Max(hull,Routes.WreckSize(unit));
            hull+=Vector2.up*.35f;
            for (int z=-reach;z<reach;z++)
            for (int x=-reach;x<reach;x++)
            {
                var p=market.Center+new Vector2(x+.5f,z+.5f);
                if (map.OnRoad(p)) Require(map.Routes.Free(p,Travel.Wheel) || Passable(map,p,hull),"market road blocked at "+p);
            }
            // Every possible watch position must keep scoring, even after a change of window.
            int guards=0;
            foreach (var b in map.Structures)
            {
                if (!market.Contains(b.Center) || b.Capacity==0) continue;
                Require(map.Routes.Reachable(b.Door,market.Center,Travel.Foot),"market entry cut off at "+b.Name);
                bool inside=market.Contains(b.Door);
                for (int i=0;i<b.Capacity && inside;i++) inside=market.Contains(b.Post(i));
                if (inside) guards++;
            }
            Require(guards>=2,"market needs two defensible buildings inside the flag");
        }

        static void Conversions()
        {
            var game=new Skirmish(Vale.Load(District.RedSalt),new MatchRules(BattleMode.TownControl,teamCount:4));
            Market(game);
            var houses=game.Map.Structures.FindAll(b=>b.CanAdapt);
            var first=houses[0];
            var next=houses.Find(b=>b.Model=="GrandBazaar");
            Require(next!=null && game.Map.Routes.Reachable(next.Door,game.Map.Yard,Travel.Foot),"bazaar door cut off");
            // Pass above the eave, then lower the same ray onto its sloping face.
            var corner=first.ToWorld(first.Half+Vector2.one*.1f);
            var tangent=Vector2.Perpendicular(corner-first.Center).normalized.World(-1);
            Structure Corner(float height)
            {
                var at=corner.World(game.Map.Natural(first.Center)+height);
                return FieldGame.StructureUnder(game.Map,new Ray(at-tangent*3,tangent),at+tangent*3,out _);
            }
            // Only a pitched roof has an eave. Red Salt's own are flat, so the house stands here the way Foundry builds it.
            Require(first.Desert,first.Name+" is no desert house");
            first.Desert=false;
            Require(Corner(6.8f)!=first && Corner(5.82f)==first,$"pointer missed the rotated eave of {first.Name} ({first.Model}) or hit the air above it");
            first.Desert=true;
            var plan=Blueprint.Of(Works.Clinic);
            game.Company.Personnel=plan.ConversionStaff;
            game.Company.Supplies=Structure.Price+plan.ConversionCost;
            Require(game.RefitError(first,Works.Fortify)==null && game.RefitError(next,Works.Clinic)==null,"a building away from the base was refused");
            game.StageCheck(1,Role.Line,first.Door);
            game.StageCheck(1,Role.Line,next.Door);
            var repair=game.Refit(first,Works.Fortify).Error;
            var clinic=game.Refit(next,Works.Clinic).Error;
            Require(repair==null && clinic==null,$"{first.Name} fortify: {repair}, {next.Name} clinic: {clinic}");
            var conversion=game.WorkAt(next.Center);
            var other=houses.Find(b=>b.Model=="Caravanserai");
            var rival=game.Rival;
            int depotStaff=Blueprint.Of(Works.Depot).ConversionStaff;
            rival.Personnel=depotStaff;
            Require(other!=null,"missing caravanserai");
            // The two doorways face one another within close-contact distance.
            // Secure the caravanserai from the east road before applying damage.
            game.StageCheck(rival.Side,Role.Line,game.Towns[2].Center+Vector2.right*47);
            var depot=game.Refit(other,Works.Depot,side:rival.Side).Error;
            Require(depot==null,$"{other.Name} depot: {depot}");
            var depotWork=rival.Works[0];
            depotWork.Done=.5f;
            float supplies=game.Supplies, balance=rival.Supplies;

            first.Integrity=next.Integrity=other.Integrity=.25f;
            game.Tick();
            Require(conversion!=null && game.WorkAt(next.Center)==conversion && conversion.Done==0 &&
                game.WorkAt(first.Center)?.Done==0 && game.Personnel==0,"conversion advanced ahead of the machine");
            foreach (var group in game.Groups)
                Require(group.Role==Role.Mole || group.Issued==0,"construction commandeered "+group.Call);
            first.PendingDamage=next.PendingDamage=other.PendingDamage=.004f;
            game.Tick();
            Require(game.WorkAt(first.Center)?.Type==Works.Fortify && game.WorkAt(next.Center)==conversion &&
                game.Personnel==0 && game.Supplies==supplies && rival.Works.Contains(depotWork) &&
                rival.Supplies==balance,"damage dropped a live conversion or changed its charge");

            game.Cancel(conversion);
            Require(game.Supplies==supplies+conversion.CancellationRefund && game.Personnel==plan.ConversionStaff &&
                game.Refit(next,Works.Clinic).Error==null,"damaged clinic could not be repaired and adapted in one order");
            var rebooked=game.WorkAt(next.Center);
            Require(rebooked?.Type==Works.Clinic && rebooked.Paid==plan.ConversionCost && game.Personnel==0 &&
                game.Supplies==supplies,
                "repair and adaptation did not charge one order");

            balance+=depotWork.CancellationRefund;
            other.Integrity=other.PendingDamage=first.Integrity=first.PendingDamage=.002f;
            game.Tick();
            Require(Corner(5.82f)!=first,"collapsed roof still intercepted the pointer");
            Require(game.WorkAt(first.Center)==null && game.WorkAt(next.Center)==rebooked && game.Personnel==0 &&
                rival.Works.Count==0 && rival.Supplies==balance && rival.Personnel==depotStaff,
                "collapse removed the wrong job or refunded completed work");
            game.Tick();
            Require(rival.Supplies==balance && rival.Personnel==depotStaff,"collapsed conversion refunded twice");

            var house=houses[3];
            game.Complete(new Assignment { Type=Works.Relay, Side=-1, Building=house, Start=house.Center, Yaw=house.Yaw });
            Require(game.RefitError(house,Works.Clinic) is string hidden && !hidden.Contains(house.Service.Name),
                "conversion disclosed an unseen service");
            house.Service.Seen=true;
            Require(game.RefitError(house,Works.Clinic).Contains(house.Service.Name),"reported service went unnamed");
        }

        static int Until(Skirmish game,int seconds,Func<bool> done)
        {
            for (int t=0;t<seconds*20;t++)
            {
                if (done()) return t/20;
                game.Tick();
            }
            return done() ? seconds : -1;
        }

        static (Skirmish game,Structure work,Section squad) Fixture(Works type)
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            // Keep the opening infantry on hold so only the staged teams can take the watch.
            foreach (var group in game.Groups) if (group.Role==Role.Line) game.Stop(group);
            var work=Raise(game,type,game.Company.Yard+new Vector2(30,10));
            var squad=game.StageCheck(1,Role.Line,work.Door+new Vector2(-14,6));
            return (game,work,squad);
        }

        // The outpost requests a new infantry watch from the base. The other
        // works can call over a squad that is already nearby.
        static string Manned(Works type)
        {
            var (game,work,squad)=Fixture(type);
            bool post=type==Works.Outpost;
            if (post)
            {
                game.Company.Personnel+=Profile.Roster[(int)Role.Line].Members;
                Require(game.SetPostRequest(work.Service,Role.Line,true)==null,"Infantry watch refused");
            }
            int seconds=Until(game,post ? Skirmish.Duration(Role.Line)+90 : 60,() => work.Inside>0);
            if (seconds<0 && post)
            {
                var report=game.PostGroup(work.Service,Role.Line);
                throw new InvalidOperationException($"Unstaffed {work.Name} at {work.Door}: {game.PostStatus(work.Service,Role.Line)} {report?.Call} at {report?.Position} task {report?.Task} to {report?.Destination} held {report?.Held}, seats {game.PostVacancies(game.Company,work.Service)}");
            }
            Require(seconds>=0,$"{type} never manned: {game.CrewStatus(work)}");
            if (post) Require(squad.Garrison!=work && Array.Exists(work.Holders,p=>p!=null && p.Inside && p.Team.Role==Role.Line && p.Team!=squad),
                "outpost commandeered a nearby squad or failed to send its infantry watch");
            return $"{type} manned in {seconds}s";
        }

        static string GunFires()
        {
            var (game,nest,_)=Fixture(Works.MGNest);
            Require(game.Wait(() => Array.TrueForAll(nest.Holders,p=>p?.MountedNest==nest),60),"nest crew never seated");
            var at=nest.Window(0)+nest.Facing(0)*32;
            game.Map.Routes.Nearest(at,Travel.Foot,out at,8);
            var visitors=game.StageCheck(-1,Role.Line,at);
            foreach (var visitor in visitors.People) visitor.NextRound=Never;
            int rounds=0, next=0;
            Person first=null;
            int seconds=Until(game,40,() =>
            {
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side<0 || shot.Weapon!=Weapon.Machinegun ||
                        shot.Muzzle.Ground()!=nest.NestMuzzle) continue;
                    Require(shot.Tick>=next,"another crew member skipped the barrel pause");
                    next=nest.GunReadyAt;
                    int ms=rounds*80;
                    Require(shot.OffsetMs==ms%50 && (nest.GunBurst==0 ? next>shot.Tick+Person.BurstInterval :
                        next==shot.Tick+(ms+80)/50-ms/50),"fixed gun lost its 750 rpm cycle during relief");
                    if (++rounds==1) first=Array.Find(nest.Holders,p=>p?.Team.Id==shot.Shooter && p.Slot==shot.Slot);
                }
                if (rounds==1 && first!=null && first.Mobile)
                {
                    first.Wound(true,game.Ticks);
                    first.Eject(game.Map,game.Ticks);
                }
                return rounds>1 && nest.GunBurst==0;
            });
            Require(seconds>=0 && first!=null && !first.Mobile && rounds==FireClock.For(FireClass.Medium).Burst &&
                next>game.Ticks+Person.BurstInterval,"relief lost the fixed gun burst or its reload");
            Require(nest.GunBelt.Loaded==Magazine.Size(Role.Line,true).capacity-rounds,
                "relief replaced a belt still in the gun");
            var gun=Array.Find(nest.Holders,p=>p?.MountedNest==nest && p.Mobile);
            var relief=Array.Find(nest.Holders,p=>p!=gun && p?.MountedNest==nest && p.Mobile);
            Require(gun!=null && relief!=null && gun.SpendRound(),"missing surviving nest crew");
            gun.Cycle(next,32,.5f,visitors.Leader,true,out _);
            gun.Strain=.5f;
            Require(relief.ShouldSuppress(visitors.Leader,nest.GunReadyAt),
                "relief lost the shared suppressive burst");
            foreach (var p in nest.Holders) if (p!=null) p.Ammo=0;
            relief.Ammo=1;
            Require(relief.SpendRound(),"missing last nest round");
            relief.Cycle(nest.GunReadyAt,32,.5f,visitors.Leader,true,out _);
            int delivered=nest.GunReadyAt+100;
            relief.AdvanceReload(delivered);
            Require(nest.GunBelt.Loaded==0 && nest.GunBelt.ReloadUntil<0,"dry nest reloaded without supplies");
            relief.Ammo=Person.Refill;
            relief.AdvanceReload(delivered);
            int due=nest.GunBelt.ReloadUntil;
            Require(due>delivered && !relief.Ready(due-1),"resupplied nest skipped its belt change");
            relief.AdvanceReload(due);
            Require(relief.Ready(due) && nest.GunBelt.Loaded==relief.Ammo,"nest did not load exactly the available rounds");
            return $"MG fired after {seconds}s";
        }

        static string Remanned()
        {
            var (game,nest,first)=Fixture(Works.MGNest);
            Require(game.Wait(() => nest.Inside>0,60),"nest never manned");
            var second=game.StageCheck(1,Role.Line,nest.Door+new Vector2(12,-8));
            foreach (var p in first.People)
                for (int i=0;i<5 && p.Health!=Condition.Dead;i++) p.ResolveInjury(game.Map,true,0,game.Ticks);
            int seconds=Until(game,90,() => nest.Inside>0 && Holds(nest,second));
            Require(seconds>=0,$"nest not re-manned after its crew fell: {game.CrewStatus(nest)}");
            return $"re-manned in {seconds}s";
        }

        static bool Holds(Structure b,Section s)
        {
            foreach (var p in s.People) if (p.Inside && p.Building==b) return true;
            return false;
        }

        static void StaffingOrders()
        {
            var (game,work,first)=Fixture(Works.Bunker);
            var (second,b)=game.Stage(1,Role.Line,work.Door+new Vector2(12,-8));
            var a=game.Groups[first.Id];
            int Assigned()
            {
                int count=0;
                foreach (var group in game.Groups) if (group.Target==work.Id) ++count;
                return count;
            }
            Require(game.Garrison(a,work),"manual building assignment");
            game.Tick();
            Require(Assigned()==1 && b.Issued==0,"auto staffing duplicated an incoming manual team");
            game.Man(work);
            Require(Assigned()==1,"repeat staffing drew a second crew");
            game.Stop(a);
            Require(game.Wait(()=>b.Target==work.Id,5) && Assigned()==1,
                "a superseded assignment kept the building reserved");
            Require(game.Wait(()=>Holds(work,second),45) && a.Holding,
                "staffing reused a held team or failed to send its replacement");
        }

        // Nobody free: the label says so and headquarters hears it once.
        static string Nobody()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            // Everyone sent well beyond reach of the new nest.
            foreach (var g in game.Groups) game.Move(g,game.Company.Yard+new Vector2(10,140));
            var nest=Raise(game,Works.MGNest,game.Company.Yard+new Vector2(30,10));
            game.AdvanceTicks(20*60);
            var status=game.CrewStatus(nest);
            Require(status!=null && status.StartsWith("Unmanned: needs",StringComparison.Ordinal),$"wrong reason: '{status}', inside {nest.Inside}");
            int notices=0;
            foreach (var d in game.Headquarters.Log) if (d.Text.Contains("Unmanned")) ++notices;
            Require(notices==1,$"{notices} notices for one unmanned nest");
            return "unmanned shown: "+status;
        }

        static void MedbayService()
        {
            var map=CheckTerrain.OpenRoad();
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map,CheckStage.InTheYard());
            var f=game.Company;
            var at=f.Yard+Vector2.down*40;
            game.Complete(new Assignment { Type=Works.Clinic, Side=1, Start=at, End=at });
            var site=f.Sites[1];
            var (existing,treated)=game.Stage(1,Role.Medic,at+Vector2.left*10);
            var patient=existing.Leader;
            patient.Wound(false);
            game.AdvanceTicks(5);
            var bay=game.Wards.Of(site);
            Require(bay.Treating==1 && bay.Patient==patient.Name && bay.Progress>0 && bay.Progress<1 &&
                !bay.Requested && f.Queue.Count==0,"Medbay missed an active treatment or ordered unsolicited staff");
            Require(game.Wards.For(treated)==site,"The squad did not offer its treating medbay");
            site.Capture=.2f;
            Require(game.Wards.For(treated)==null,"The squad offered a contested clinic or headquarters");
            Require(game.Wards.Send(game.Groups[existing.Id],site)!=null && game.Groups[existing.Id].Issued==0,
                "An overrun medbay accepted a return order");
            game.Tick();
            Require(bay.Treating==0 && bay.Recovered==0,"Contested medbay still claimed a patient");
            site.Capture=0;
            Require(game.Wards.For(treated)==site,"The squad did not offer care again when the medbay reopened");
            var lorry=game.StageCheck(1,Role.Hauler,at+Vector2.right*30);
            Require(game.Wards.Send(game.Groups[lorry.Id],site)=="Only infantry use the medbay","A truck sent to the medbay was not told why");
            game.AdvanceTicks(CheckLuck.CareTicks(patient,true));
            Require(patient.Health==Condition.Fit && bay.Treating==0 && bay.Recovered==1,"Medbay failed to count recovery once");

            f.Supplies=500;
            f.Personnel=0;
            Require(game.Wards.Request(site,true)==null && bay.Requested && bay.Order is { Paid:false } && f.Supplies==500,
                "The medbay's order did not wait for its people");
            f.Personnel=30;
            game.AdvanceTicks(21);
            var profile=Profile.Roster[(int)Role.Medic];
            Require(bay.Order?.Role==Role.Medic && f.Queue.Count==1 && f.Supplies==500-f.UnitCost(Role.Medic) &&
                f.Personnel==30-profile.Personnel && f.Reserved==1,"Medbay purchase missed the normal training costs");
            game.CancelProduction(0);
            game.AdvanceTicks(25);
            Require(!bay.Requested && f.Queue.Count==0 && f.Supplies==500 && f.Personnel==30 && f.Reserved==0,
                "Cancelled medbay order charged or requeued");

            f.Rally=f.Yard+Vector2.up*32;
            Require(game.Wards.Request(site,true)==null && game.Wards.Request(site,true)==null &&
                f.Queue.Count==1,"Duplicate standing order");
            game.AdvanceTicks(bay.Order.Left);
            Require(bay.Team!=null && bay.Team.Id!=existing.Id && game.Groups[existing.Id].Issued==0 &&
                bay.Team.Issued==0 && game.Sections(1)[bay.Team.Id].Leader.Walking,"Medbay bypassed the exit or took existing medics");
            var team=game.Sections(1)[bay.Team.Id];
            Require(game.AdvanceUntil(1200,()=>bay.Status=="On duty") &&
                (team.Position-site.Position).magnitude<f.CareReach(site),
                $"Medics went to the wrong rally: {bay.Status} at {team.Position}");
            foreach (var p in team.People) p.ResolveInjury(game.Map,true,0,game.Ticks);
            game.AdvanceTicks(30);
            Require(bay.Order!=null && f.Queue.Count==1,"Lost medics did not trigger one replacement");
            game.AdvanceTicks(bay.Order.Left);
            Require(bay.Team!=null && bay.Team.Id!=team.Id,"Replacement never left the FOB");
            var replacement=bay.Team;
            game.Stop(replacement);
            Require(!bay.Requested && bay.Team==null && replacement.Staffing==null,
                "manual order did not immediately release staffing");
            game.AdvanceTicks(40);
            Require(replacement.Holding && !bay.Requested && bay.Team==null && f.Queue.Count==0,
                "automatic medbay dispatch or rally replaced Hold");
            Require(game.Wards.Request(site,true)==null && bay.Order!=null,"Medbay could not reopen its request");
            game.AdvanceTicks(bay.Order.Left);
            var inbound=bay.Team;
            Require(inbound!=null,"missing inbound medics");
            var travelling=game.Sections(1)[inbound.Id];
            Require(game.AdvanceUntil(1200,()=>travelling.LastOrder>0 && travelling.Leader.Walking),"medics never set out");
            RoadChecks.BlockTrip(game,travelling.Leader);
            var helper=travelling.People[1];
            Require(game.AdvanceUntil(25,()=>helper.HasTeamOrder) && travelling.Leader.Stalled,
                "member still awaiting dispatch");
            var casualty=game.StageCheck(1,Role.Line,helper.Position+Vector2.right).Leader;
            casualty.Wound(false);
            helper.Assist(game.Map,casualty,tick:game.Ticks);
            Require(casualty.Helper==helper,"medic failed to start treatment");
            Require(game.Wards.Request(site,false)==null,"could not dismiss blocked medics");
            game.AdvanceTicks(20);
            Require(!inbound.Holding && casualty.Helper==helper && !travelling.Leader.TravelPending,
                $"dismissed medics: hold {inbound.Holding}, leader {travelling.Leader.Duty}, moving {travelling.Leader.TravelPending}, "+
                $"helper {helper.Duty}, patient {casualty.Health}, gap {(casualty.Position-helper.Position).magnitude:F2}");
            game.AdvanceTicks(600);
            Require(!bay.Requested && inbound.AllowsDispatch && casualty.Health==Condition.Fit &&
                (helper.Position-site.Position).magnitude>f.CareReach(site) && Array.TrueForAll(travelling.People,
                p=>!p.Stalled && !p.Walking && p.LastOrder==travelling.LastOrder),
                "dismissed medics resumed a blocked trip");
            Require(game.Wards.Request(site,true)==null && bay.Order!=null,"dismissal prevented a fresh request");
            var (away,squad)=game.Stage(1,Role.Line,at+Vector2.right*32);
            game.AdvanceTicks(12);
            Require(game.Wards.Send(squad,site)==null && (squad.Destination-at).magnitude<f.CareReach(site),
                "Return order did not choose a reachable point inside care range");
            site.Lost=true;
            site.Capture=1;
            game.Tick();
            Require(!bay.Requested && f.Queue.Count==0 && f.Reserved==0,"Lost medbay retained its training reservation");
        }

        static string Services()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            var depot=game.Prebuild(f,Works.Depot);
            Require(depot!=null && depot.Type==Works.Depot,"no depot");
            var clinic=game.Prebuild(f,Works.Clinic);
            Require(clinic!=null && clinic.Type==Works.Clinic,"no clinic");
            // The two buildings close the yard's other loading bays. Who put them up stands by the last one, not on the open bays.
            Require(game.Move(game.Groups.First(unit => unit.Stats.Excavates),clinic.Position+Vector2.right*20),"the excavator was refused its place");
            var hurt=game.StageCheck(1,Role.Line,clinic.Position+new Vector2(0,-9)).People[2];
            hurt.Wound(false);
            Require(hurt.Health==Condition.Injured,"fixture wound");
            int healed=Until(game,120,() => hurt.Health==Condition.Fit);
            int stocked=Until(game,360,() => depot.Ammo>0);
            Require(healed>=0,"clinic never treated a casualty beside it");
            Require(stocked>=0,$"depot never stocked: {depot.Truck?.Leader.Trip()}");
            return "clinic healed, depot stocked";
        }
    }

    // The whole view of a match over one spot, a tick to a frame.
    internal sealed class CheckView : IDisposable
    {
        internal readonly FieldView View;
        internal readonly Transform Root;
        readonly Skirmish game;
        internal readonly Camera Lens;
        internal readonly (string name,Texture texture)[] Textures=Array.ConvertAll(new[]{"_LampCells","_SightMap"},name=>
        {
            var texture=Shader.GetGlobalTexture(name);
            return (name,texture ? texture : null);
        });
        readonly (string name,Vector4 value)[] vectors=Array.ConvertAll(
            new[]{"_Vale","_SiltlineGlassDrift","_SightState"},name=>(name,Shader.GetGlobalVector(name)));
        static readonly int Flashes=Shader.PropertyToID("_FieldFlashes");
        readonly Vector4[] flashes=Shader.GetGlobalVectorArray(Flashes);
        // Dust, smoke and the outlines behind houses join the renderer with their view and leave it in FieldView.Dispose, which edit
        // mode cannot run. Left there they would keep every view with its battle and its ground.
        static readonly FieldInfo Drawing=typeof(UnityEngine.Rendering.RenderPipelineManager).GetField("beginCameraRendering",
            BindingFlags.Static|BindingFlags.NonPublic);
        readonly object drawing=Drawing.GetValue(null);
        readonly Dictionary<int,Sighting> picture=new();
        internal readonly HashSet<int> Open=new();
        float phase=1;

        internal CheckView(Skirmish game,Vector3 at,float span,bool reveal=true)
        {
            this.game=game;
            Root=new GameObject("Check view").transform;
            Lens=new GameObject("Lens").AddComponent<Camera>();
            Lens.transform.SetParent(Root,false);
            Lens.enabled=false;
            Lens.orthographic=true;
            Lens.orthographicSize=span*.5f;
            Lens.aspect=1.6f;
            var turn=Quaternion.Euler(50,130,0);
            Lens.transform.SetPositionAndRotation(at-turn*Vector3.forward*120,turn);
            View=new FieldView(game,Root) { RevealEnemies=reveal };
        }

        internal void Frame(int ticks=1)
        {
            game.AdvanceTicks(ticks);
            Show(Skirmish.Step);
        }

        // From straight above, with the battle standing still.
        internal void Frame(Vector2 at,float dt)
        {
            Lens.transform.SetPositionAndRotation(at.World(60),Quaternion.Euler(90,0,0));
            Show(dt);
            View.FinishPoses();
        }

        void Show(float dt)
        {
            phase+=dt;
            View.Display(Lens,dt,phase,1,picture,Open);
        }

        internal Transform Body(Structure house)
        {
            string drawn=(house.Desert ? "Salt" : "")+house.Model;
            foreach (Transform child in Root)
                if ((child.position.Ground()-house.Center).sqrMagnitude<.01f && child.name.StartsWith(drawn,StringComparison.Ordinal)) return child;
            return null;
        }

        public void Dispose()
        {
            foreach (var (name,texture) in Textures) Shader.SetGlobalTexture(name,texture ? texture : null);
            foreach (var (name,value) in vectors) Shader.SetGlobalVector(name,value);
            if (flashes is {Length:>0}) Shader.SetGlobalVectorArray(Flashes,flashes);
            // Unity cannot unset an array first published by this view. Zero every light it added.
            else if (Shader.GetGlobalVectorArray(Flashes) is {Length:>0} lights)
                Shader.SetGlobalVectorArray(Flashes,new Vector4[lights.Length]);
            Drawing.SetValue(null,drawing);
            UnityEngine.Object.DestroyImmediate(Root.gameObject);
            // FieldView.Dispose uses delayed destruction, unavailable in edit mode.
            UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate(true);
        }
    }
}
