using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    // Every building does its job once finished, with nobody touching it, or
    // says on its label why it can't.
    public static class BuildingChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Building check failed: "+message);
        }

        public static string Run()
        {
            var report=new List<string>();
            report.Add(Footprints());
            Openings();
            GarrisonSpacing();
            StreetCover();
            SteepAngles();
            RuinWatch();
            DirectedWatch();
            TacticalWatch();
            SillReaction();
            StackedWindows();
            EntryWindows();
            LauncherWatch();
            WindowLaunch();
            WindowFallback();
            WindowAmbush(rear:true);
            WindowAmbush(rear:false);
            MarkedTransport();
            ContactWatch(1);
            ContactWatch(-1);
            StairOrders();
            BunkerWatch();
            report.Add(PostRing());
            report.Add(Placeable());
            report.Add(Reasons());
            TornRoof();
            WallBreaches();
            TowerBreaches();
            report.Add(StructuralDamage());
            Conversions();
            foreach (var type in new[]{ Works.MGNest, Works.Bunker, Works.Outpost })
                report.Add(Manned(type));
            report.Add(GunFires());
            report.Add(Remanned());
            StaffingOrders();
            report.Add(Nobody());
            report.Add(Services());
            MedbayService();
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
            var tree=Array.Find(vale.props,p=>p.model=="Aspen0" && map.Size.Inside(p.Point));
            var trunk=tree.Point.World(map.RootHeight(tree.Point)+tree.size);
            var left=trunk-Vector3.right*.4f;
            var right=trunk+Vector3.right*.4f;
            Lane(left,right,CoverMaterial.Timber,"tree trunk");
            map.ClearGrowth(new Assignment {Type=Works.Bunkhouse,Start=tree.Point},1);
            Lane(left,right,CoverMaterial.None,"cleared tree");

            // One stretched pair of steel obstacles on the diagonal through the market.
            var center=map.Size.Center;
            var axis=new Vector2(.8f,.6f);
            var pose=map.SegmentPose(center,axis,5,Battlefield.SegmentLength(Works.TankTraps));
            var arm=pose.at+pose.turn*new Vector3(0,.754f,pose.stretch);
            var side=pose.turn*Vector3.right;
            Lane(arm-side,arm+side,CoverMaterial.None,"open road");
            map.Fence(Works.TankTraps,center-axis*2.5f,center+axis*2.5f);
            Lane(arm-side,arm+side,CoverMaterial.Metal,"steel beam");
            var gap=pose.at+pose.turn*(Vector3.up*.754f);
            Lane(gap-side,gap+side,CoverMaterial.None,"between the two steel obstacles");
            Require(ShotPath.Toss(map,arm-side,arm+side,Vector3.up*6).Passed,
                "an arcing round stopped on air above a tank trap");

            // The same command lot holds a tent and office, or a bus beside an open canopy.
            var baseCamp=new Site { Type=Works.ForwardBase,Position=vale.home,Yaw=-17 };
            var council=new Site { Type=Works.ForwardBase,Position=map.Size.Mirror(vale.home),Yaw=163,Side=-1 };
            map.AddService(baseCamp,Faction.Union,main:true);
            map.AddService(council,Faction.FreeTowns,main:true);
            Vector3 Local(Site s,float x,float y,float z) => s.Position.World(map.Natural(s.Position))+
                Quaternion.Euler(0,s.Yaw,0)*new Vector3(-x*s.Plan.Scale,y,z*s.Plan.Scale);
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
            map.RefreshService(baseCamp,Faction.Union);
            Lane(tentFront,tentBack,CoverMaterial.None,"fallen tent");
            Require(ShotPath.Pick(map,tentFront,tentBack).Passed &&
                ShotPath.Crosses(map.ReportedService(baseCamp,Faction.Union,false),tentFront,tentBack),
                "the real ruin gave away the fall of an unreported base");
            baseCamp.Lost=false;
            map.RefreshService(baseCamp,Faction.Union);
            Lane(tentFront,tentBack,CoverMaterial.Fabric,"recaptured tent");
            map.RefreshService(baseCamp,Faction.Frontier);
            Lane(Local(baseCamp,1.2f,1.4f,-4.04f),Local(baseCamp,3.15f,1.4f,-4.04f),CoverMaterial.Timber,"wood canopy post");
        }

        static void Openings()
        {
            var routes=new Routes();
            var nest=new Structure(1,"MGNest","Gun",new Vector2(64,72),37,2,routes);
            var barrel=Quaternion.Euler(0,nest.Yaw,0)*Vector3.forward;
            float grips=-.188f*Blueprint.Of(Works.MGNest).Scale;
            float operatorZ=nest.ToLocal(nest.Post(0)).y;
            Require(operatorZ>nest.ToLocal(nest.Doorway).y && grips-operatorZ is >.3f and <.5f &&
                nest.Step(0,nest.Steps(0)-1)==nest.Post(0) && !nest.Faces(0,nest.Center) &&
                Mathf.Abs(nest.ToLocal(nest.PortOrigin(0)).y-1.32f)<.001f,
                "operator missed the rear grips or moved the guarded opening");
            Require((nest.NestMuzzle-nest.Center-barrel.Ground()*(1.85f*Blueprint.Of(Works.MGNest).Scale)).sqrMagnitude<1e-8f &&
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
            house.Fortification=Structure.Fortified;
            Require(house.PortHeight(0) is >1.16f and <1.32f && house.PortHeight(roof)>1.32f,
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
            house.BreakOrigin=house.Corner(2);
            Require(house.DoorRemains,"distant break removed an intact door");
            house.Integrity=.2f;
            Require(!house.DoorRemains && !house.Faces(roof,approach) && house.Overhead==Structure.RoofLevel,
                "unsafe terrace admitted a lookout or exposed the upper floor");
            house.Integrity=1;
            Require(house.Faces(roof,approach),"repaired roof stayed blind");
            house.Integrity=0;
            Require(!house.RoofAccess && house.Overhead==0,"rubble kept its terrace");

            foreach (var model in new[]{"Farm","Mill","Barn","Hangar"}) Stations(model);
            foreach (var plan in Architecture.Plans.buildings) Stations(plan.name);

            void Stations(string model)
            {
                var room=new Structure(2,model,model,new Vector2(91,88),31,4,routes);
                var well=Architecture.Stairwell;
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
                    for (int j=0;j<room.Capacity;j++)
                    {
                        if (i==j || room.Storey(j)!=room.Storey(i)) continue;
                        Require(Battlefield.DistanceToLine(room.Cover(j),post,low)>.65f &&
                            Battlefield.DistanceToLine(room.Post(j),post,low)>.65f,
                            $"{label} overlapped {j} during a duck or rise");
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

        static void GarrisonSpacing()
        {
            // The bakery has a pair of windows at each corner. The first
            // three guards can spread out, but a full watch needs all eight.
            var layout=WatchLayout();
            layout.props=new Vale.Prop[3];
            for (int i=0;i<layout.props.Length;i++)
                layout.props[i]=new Vale.Prop { model="Bakery",x=210+220*i,z=211,size=1,radius=4 };
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,teamCount:3));
            var guards=new List<Person>();
            foreach (var army in game.Armies)
            {
                var house=game.Map.StructureAt(layout.props[MatchRules.IndexOf(army.Side)].Point);
                var watch=game.StageCheck(army.Side,Role.Line,house.Door).People;
                var relief=game.StageCheck(army.Side,Role.Sniper,house.Door).People;
                int tick=0;
                for (int i=0;i<house.Capacity;i++)
                {
                    var p=i<watch.Length ? watch[i] : relief[i-watch.Length];
                    p.Position=p.Previous=house.Door;
                    Require(p.Hold(game.Map,house,1),army.Faction+" refused entry");
                    for (int j=0;j<200 && !p.AtPost;j++) p.Step(game.Map,++tick);
                    Require(p.AtPost && house.Holders[p.Post]==p,army.Faction+" lost a usable window");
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

        static Vale WatchLayout()
        {
            var flat=Vale.Load();
            Array.Clear(flat.levels,0,flat.levels.Length);
            flat.props=new[]{ new Vale.Prop { model="PostOffice",x=210,z=211,size=1,radius=4 } };
            return flat;
        }

        static (Battlefield map,Structure house) WatchHouse()
        {
            var map=new Battlefield(WatchLayout());
            return (map,map.Structures.Find(b=>b.Model=="PostOffice"));
        }

        static void GrenadeCover(Battlefield map,Person guard,Person visitor,ref int tick)
        {
            int post=guard.Post, burst=tick+Grenade.Fuse-Grenade.Flight;
            var house=guard.Building;
            guard.Acquire(visitor,tick);
            if (house.IsRoof(post)) guard.ThrowUntil=tick+Grenade.Flight;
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

        static void RuinWatch()
        {
            var (map,_)=WatchHouse();
            var ruin=new Structure(map.Structures.Count,"Ruin","Corner",new Vector2(250,211),113,4,map.Routes,map.Yard);
            map.Structures.Add(ruin);
            map.Silhouette(ruin);
            var corner=ruin.ToWorld(new Vector2(-4,4));
            for (int i=0;i<ruin.Capacity;i++)
            {
                var at=ruin.Post(i);
                float height=ruin.PortHeight(i);
                if (i is 0 or 2)
                    Require(ruin.Faces(i,corner) && !Look.Through(map,ruin,i,corner,height),
                        "ruin watch saw through the surviving corner");
                var clear=at+ruin.Facing(i)*8;
                Require(ruin.PortOrigin(i)==at && Look.Through(map,ruin,i,clear,height) &&
                    !ShotPath.Crosses(map,ruin,clear.World(height),at.World(height)),
                    $"ruin post {i} cannot exchange fire over the broken wall");
            }

            // At the left return the ray crosses at 1.38 m crouching, 1.42 m raised.
            var crew=new Section(0,1,Role.Line,"Rubble",ruin.Door,-1,map,10).People;
            for (int i=0;i<=2;i++)
            {
                crew[i].Position=crew[i].Previous=ruin.Door;
                Require(crew[i].Hold(map,ruin,1),"ruin reservation refused");
            }
            var guard=crew[2];
            int tick=0;
            while (++tick<200 && !guard.AtPost) guard.Step(map,tick);
            Require(guard.AtPost && guard.Post==2,"missing left return guard");
            var axis=ruin.Facing(guard.Post);
            var trench=guard.Position+axis*5.7f;
            var along=Vector2.Perpendicular(axis)*3;
            map.Excavate(trench-along,trench+along);
            var visitor=new Section(1,-1,Role.Line,"Visitor",trench,-1,map,30).Leader;
            visitor.Position=visitor.Previous=trench;
            visitor.Facing=-axis;
            visitor.Stance=Stance.Crouch;
            void Sight(bool clear) => Require(new Look(guard,tick).Sees(map,visitor)==clear &&
                new Look(visitor,tick).Sees(map,guard)==clear,"trench exposure differed across the broken wall");
            Sight(false);
            visitor.FireUntil=tick+2;
            Sight(true);
            tick=visitor.FireUntil;
            Sight(false);
        }

        static void CheckCourses(Battlefield map,Structure house)
        {
            var index=new Dictionary<float[],ShotPath.Course[]>(map.Courses);
            Require(index[house.Shell.intact][0].Skip>0,"missing masonry tree");
            Battlefield.SightHint last=default;
            void Compare(Vector3 a,Vector3 b)
            {
                Require(map.ClearGroundSight(a.Ground(),a.y,0,b.Ground(),b.y,0,ref last)==
                    map.ClearViewAt(a.Ground(),a.y,b.Ground(),b.y),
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
            guard.Position=guard.Previous=house.Door;
            Require(guard.Hold(map,house,1),"roof order refused");
            int tick=0;
            while (++tick<350 && !guard.AtPost) guard.Step(map,tick);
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
            int better=house.Response(guard,map,(near,visitor.Team.Stats,visitor.Facing,-1));
            Require(better>=0 && house.Storey(better)==0 && Look.Through(map,house,better,near,1.59f),
                "missed a lower angle below the parapet");

            var tank=house.Port(guard.Post)+normal*2.85f;
            float body=Skirmish.BodyHeight(map,tank,false,Stance.Stand);
            var start=house.PortOrigin(guard.Post).World(map.Natural(house.Center)+guard.FloorHeight+house.PortHeight(guard.Post));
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
            for (int i=0;i<160 && !flank.AtPost;i++) flank.Step(map,++tick);
            Require(flank.AtPost && flank.Post==1,"missing flank gunner");
            visitor.Stance=Stance.Prone;
            visitor.Position=flank.Aperture+Vector2.up*4;
            Require(new Look(flank,tick).Sees(map,visitor),"pit blocked a clear approach");
            flank.Acquire(visitor,tick);
            // The inner return of the horseshoe screens a low visitor beside the flank.
            visitor.Position=nest.ToWorld(new Vector2(-1.42f,-.15f));
            flank.Track(map,++tick);
            Require(flank.Target==null && !new Look(visitor,tick,true).Sees(map,flank) &&
                !Look.Through(map,nest,flank.Post,visitor.Position,.37f,planning:.5f),
                "gunner tracked a low approach through the bags");
            visitor.Stance=Stance.Stand;
            Require(new Look(flank,tick).Sees(map,visitor) && new Look(visitor,tick,true).Sees(map,flank),
                "standing above the bags did not restore sight");

            visitor.Position=nest.ToWorld(new Vector2(-2,-.4f));
            flank.Acquire(visitor,tick);
            visitor.Stance=Stance.Prone;
            flank.Track(map,++tick);
            Require(flank.Target==null && flank.Seen?.Key==visitor.Key &&
                new Look(flank,tick).Spot(map,visitor,out bool blocked) && blocked &&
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
                member.Position=member.Previous=house.Door;
                Require(member.Hold(map,house,1),"rifle post refused");
                for (int i=0;i<400 && !member.AtPost;i++) member.Step(map,++tick);
                Require(member.AtPost && member.Target==null,"rifleman stalled or acquired from an order");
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
                return house.Response(p,map,(at,report.Stats,report.Facing,report.Post));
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
            Require(Choose(near+normal*60)<0 && Choose(edge,false)<0,"pointless move or changed automatic watch");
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
            for (int i=0;i<200 && !p.AtPost;i++) p.Step(map,++tick);
            Require(p.AtPost && p.Post==closer && p.NextCheck==tick+1 && p.Target==null && Choose(edge)<0,
                "moved again or acquired a target from the order alone");
        }

        static void SillReaction()
        {
            var layout=WatchLayout();
            layout.props[0].model="Slab";
            layout.props[0].radius=10;
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var block=map.Structures.Find(b=>b.Model=="Slab");
            var team=game.StageCheck(1,Role.Line,block.Door);
            var p=team.Leader;
            p.Position=p.Previous=block.Door;
            Require(p.Hold(map,block,team.LastOrder),"apartment entry");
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

        static void TacticalWatch()
        {
            var game=new Skirmish(WatchLayout(),new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var house=map.Structures.Find(b=>b.Model=="PostOffice");
            var team=game.StageCheck(1,Role.Line,house.Door);
            var p=team.Leader;
            int tick=0;
            p.Position=p.Previous=house.Door;
            Require(p.Hold(map,house,team.LastOrder),"watch refused");
            void Arrive(int post)
            {
                for (int i=0;i<300 && !p.AtPost;i++) p.Step(map,++tick);
                Require(p.AtPost && p.Post==post && p.Position==house.Post(post) && house.Holders[post]==p &&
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
            int Response(Vector2 point) => house.Response(p,map,(point,team.Stats,-normal,-1));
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
            for (int i=0;i<300 && !rear.AtPost;i++) rear.Step(map,++tick);
            Require(rear.AtPost && house.Faces(rear.Post,street) && !house.Faces(p.Post,street) && Response(street)<0,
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
            (Person low,Person high) Staff(Structure house,int side,Vector2 bearing)
            {
                var team=new Section(0,side,Role.Line,"Watch",house.Door,-1,map,side>0 ? 10 : 30);
                team.DirectFire(tick,new Sighting(90,tick,"Street",bearing,Vector2.zero,Role.Line));
                for (int i=0;i<2;i++)
                {
                    var member=team.People[i];
                    member.Position=member.Previous=house.Door;
                    Require(member.Hold(map,house,1),"street watch refused");
                    for (int j=0;j<400 && !member.AtPost;j++) member.Step(map,++tick);
                    Require(member.AtPost && member.Lift==i*Structure.Upstairs,"missing street lookout");
                }
                team.DirectFire(tick);
                return (team.People[0],team.People[1]);
            }
            var own=Staff(home,1,away.Post(1));
            var enemy=Staff(away,-1,home.Post(0));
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
            int Choose(Person guard,Sighting s) => home.Response(guard,map,(s.Position,s.Stats,s.Facing,s.Post));
            var unknown=new Sighting(upper.Key,tick,"Street",upper.Position,upper.Facing,upper.Shape);
            Require(Choose(own.high,upper)<0 && unknown.Post<0 && Choose(p,unknown)<0 && Choose(own.high,unknown)<0,
                "lost a clear angle or rejected a position-only report");
            p.Step(map,++tick);
            Require(p.Relief>=0 && home.Storey(p.Relief)==Structure.Upstairs && p.Target==null,
                "an empty downstairs window hid the marked upstairs contact");
            for (int i=0;i<400 && !p.AtPost;i++) p.Step(map,++tick);
            Require(p.AtPost && p.Lift==Structure.Upstairs && p.Target==null && new Look(p,tick).Sees(map,enemy.high),
                "failed to gain a real view from a second upstairs window");
        }

        static void EntryWindows()
        {
            var layout=WatchLayout();
            layout.props[0].model="Barn";
            void Check(Role role,bool escortFirst,bool late=false)
            {
                var map=new Battlefield(layout);
                var house=map.StructureAt(layout.props[0].Point);
                var team=new Section(0,escortFirst ? 1 : -1,role,"Entry",house.Door,-1,map,10);
                var shooter=team.People[0];
                var escort=team.People[1];
                foreach (var member in new[]{escort,shooter})
                {
                    member.Position=member.Previous=house.Door;
                    Require(member.Hold(map,house,1),"mixed team reservation refused");
                }
                // Along the barn wall only the first sash is within firing range.
                int angle=escort.Post, blind=shooter.Post, tick=100;
                var normal=house.Facing(angle);
                var point=house.Window(angle)+normal*(shooter.Range-.01f);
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
            var game=new Skirmish(WatchLayout(),new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var house=map.Structures.Find(b=>b.Model=="PostOffice");
            var crew=game.StageCheck(1,Role.AntiArmor,house.Door).People;
            // Reserve the first two levels before assigning the launcher.
            foreach (int i in new[]{1,2,0})
            {
                crew[i].Position=crew[i].Previous=house.Door;
                Require(crew[i].Hold(map,house,1),"launcher entry refused");
            }
            var p=crew[0];
            for (int i=0;i<450 && !p.AtPost;i++) game.Tick();
            Require(p.Launcher && p.AtPost && house.IsRoof(p.Post),"missing terrace launcher");
            var normal=house.Facing(p.Post);
            var near=house.Port(p.Post)+normal*4.5f;
            var tank=game.StageCheck(-1,Role.Tank,near).Leader;
            tank.NextRound=int.MaxValue;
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
            while (++tick<900 && !p.AtPost) p.Step(map,tick);
            tank.Position=near;
            Require(p.AtPost && p.Lift==0 && p.Target==null && new Look(p,tick).Sees(map,tank),
                "launcher failed to recover a clear angle downstairs");
        }

        static void WindowLaunch()
        {
            var game=new Skirmish(WatchLayout(),new MatchRules(BattleMode.Conquest,versus:true));
            // The starting riflemen now reach the entrance during the escort's walk.
            foreach (var team in game.Teams(1)) team.Isolated=true;
            var house=game.Map.Structures.Find(b=>b.Model=="PostOffice");
            var crew=game.StageCheck(-1,Role.AntiArmor,house.Door).People;
            var escort=crew[2];
            escort.Position=escort.Previous=house.Door;
            Require(escort.Hold(game.Map,house,1),"escort order refused");
            for (int i=0;i<200 && !escort.AtPost;i++) game.Tick();
            Require(escort.AtPost && escort.Lift==0,"escort missed the ground floor");
            var p=crew[0];
            p.Position=p.Previous=house.Door;
            Require(p.Hold(game.Map,house,1),"launcher order refused");
            var normal=house.Facing(escort.Post);
            var road=house.Port(escort.Post)+normal*40;
            var ifv=game.StageCheck(1,Role.IFV,road).Leader;
            ifv.NextRound=int.MaxValue;
            Require(!house.Faces(p.Post,road) && house.Response(p,game.Map,(road+normal*(p.Range-30),ifv.Team.Stats,ifv.Facing,-1))<0,
                "launcher abandoned the other wall for a distant IFV already under watch");
            p.Facing=(ifv.Position-p.Position).normalized;
            p.NextCheck=game.Ticks+1;
            for (int i=0;i<20 && !p.Inside;i++) game.Tick();
            Require(p.Inside && p.Seen?.Key==ifv.Key && p.Target==null && house.Faces(p.Post,road) && p.Post!=escort.Post,
                $"launcher inside {p.Inside}, saw {p.Seen?.Key}/{ifv.Key}, target {p.Target?.Key}, post {p.Post} escort {escort.Post}, faces road {house.Faces(p.Post,road)}, at {p.Position} health {p.Health}");
            for (int i=0;i<320 && !p.AtPost;i++) game.Tick();
            Require(p.AtPost && escort.AtPost,"launcher failed to reach its own window");
            // Same wall, just beyond reach from this sash and within reach from the next.
            var along=Vector2.Perpendicular(normal);
            if (Vector2.Dot(along,p.Aperture-house.Center)>0) along=-along;
            var edge=p.Aperture+(normal*69+along*30).normalized*(p.Range+.2f);
            int closer=house.Response(p,game.Map,(edge,ifv.Team.Stats,ifv.Facing,-1));
            Require(house.Faces(p.Post,edge) && (edge-p.Aperture).sqrMagnitude>p.RangeSquared &&
                closer>=0 && (edge-house.Window(closer)).sqrMagnitude<=p.RangeSquared,
                "launcher kept a distant view despite an open window in range");
            p.Ammo=p.Team.Reserve=0;
            int arrival=game.Ticks;
            for (int i=0;i<16;i++) game.Tick();
            Require(p.Seen is Sighting view && view.Key==ifv.Key && view.At>arrival && p.Target==null && p.FireUntil==0,
                "empty launcher lost sight or aimed without a round");
            p.Team.Reserve=p.Team.Stats.RoundCost;
            game.Distribute(game.Rival);
            Require(p.Ammo==1,"launcher missed the refill");
            int loaded=game.Ticks;
            for (int i=0;i<70 && p.FireUntil==0;i++) game.Tick();
            bool fired=false;
            foreach (var shot in game.Shots)
                fired|=shot.Side==p.Team.Side && shot.Tick==game.Ticks && shot.Weapon==Weapon.Launcher;
            Require(fired && p.AtPost && p.Target==ifv && p.Ammo==0 && p.FireUntil>game.Ticks && game.Ticks-loaded>=12,
                "window launcher skipped the kneel or failed to fire after resupply");
        }

        static void WindowFallback()
        {
            var game=new Skirmish(WatchLayout(),new MatchRules(BattleMode.Conquest,versus:true));
            game.StageEncounter(0);
            var house=game.Map.Structures.Find(b=>b.Model=="PostOffice");
            // Leave the other members outside rifle range.
            var post=game.StageCheck(-1,Role.Line,house.Door+Vector2.right*200).Leader;
            post.Team.HoldFire=true;
            post.Position=post.Previous=house.Door;
            Require(post.Hold(game.Map,house,1),"window fallback entry refused");
            for (int i=0;i<300 && !post.AtPost;i++) game.Tick();
            Require(post.AtPost && house.HasSill(post.Post),"fallback needed a window");
            var normal=house.Facing(post.Post);
            var at=post.Aperture+normal*30;
            var watch=game.StageCheck(1,Role.Line,at);
            foreach (var p in watch.People) p.NextRound=int.MaxValue;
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
            for (int i=0;i<40 && post.Ducked;i++) game.Tick();
            game.Observe(rifle);
            Require(!post.Ducked && new Look(rifle,game.Ticks).Sees(game.Map,post),"window never reopened");
            watch.DirectFire(game.Ticks,new Sighting(post,game.Ticks,rifle.ReportName));
            game.Observe(rifle);
            Require(rifle.Target==post,"could not refocus the reopened window");
        }

        static void WindowAmbush(bool rear)
        {
            var game=new Skirmish(WatchLayout(),new MatchRules(BattleMode.Conquest,versus:true));
            foreach (var team in game.Teams(1)) team.Isolated=true;
            var house=game.Map.Structures.Find(b=>b.Model=="PostOffice");
            // Keep the escorts out of the tank's arc so only the firing window draws a response.
            var p=game.StageCheck(1,Role.AntiArmor,house.Door+Vector2.right*(VehicleLibrary.ArmorRange+65)).People[0];
            p.Team.Reserve=0;
            p.Position=p.Previous=house.Door;
            Require(p.Hold(game.Map,house,1),"ambush entry refused");
            for (int i=0;i<300 && !p.AtPost;i++) game.Tick();
            Require(p.AtPost && house.HasSill(p.Post),"ambush needed a real window");
            var outward=house.Facing(p.Post);
            var tank=game.StageCheck(-1,Role.Tank,house.Port(p.Post)+outward*36).Leader;
            tank.Facing=tank.TurretFacing=rear ? outward : -outward;
            // The head-on tank is halfway through a reload when it sees the launch.
            if (!rear) tank.NextRound=game.Ticks+tank.Team.Vehicle.Gun.ReloadTicks/2;
            int load=p.Ammo;
            for (int i=0;i<50 && p.Ammo==load;i++) game.Tick();
            Require(p.Ammo==load-1 && p.Target==tank && p.Exposed && new Look(tank,game.Ticks).Sees(game.Map,p),
                "the first window launch was missing or invisible");
            if (!rear) tank.Team.DirectFire(game.Ticks,new Sighting(p,game.Ticks,"Window"));
            int ready=p.NextRound;
            for (int i=1;i<=60;i++)
            {
                game.Tick();
                if (game.Ticks<p.FireUntil) continue;
                Require(p.AtPost && p.Ducked && !p.Exposed && tank.FireUntil==0 &&
                    !new Look(tank,game.Ticks,true).Sees(game.Map,p),
                    $"window reload at {game.Ticks}, post {p.AtPost}, ducked {p.Ducked}, exposed {p.Exposed}, tank fired until {tank.FireUntil} at {tank.Target?.Key}, launcher {p.Key}");
            }
            Require(p.Target==null && tank.Target==null && p.Ammo==load-1,"reload retained a live target");
            var barrel=tank.Position.World(game.Map.Elevation(tank.Position)+Skirmish.BodyHeight(game.Map,tank));
            var low=house.PortOrigin(p.Post).World(game.Map.Natural(house.Center)+Skirmish.BodyHeight(game.Map,p));
            Require(ShotPath.Crosses(game.Map,house,barrel,low),"reload position was visible through the masonry");
            for (int i=0;i<100 && (rear ? p.Ammo==load-1 : tank.FireUntil==0);i++) game.Tick();
            if (rear)
                Require(game.Ticks>=ready && p.Ammo==load-2 && p.AtPost && p.Exposed && p.Target==tank,
                    "launcher missed its second shot after reacquiring the tank");
            else
                Require(tank.FireUntil>game.Ticks && tank.Target==p && p.Exposed && !p.Ducked,
                    "a trained tank could not answer the returning launcher");
        }

        static void MarkedTransport()
        {
            var game=new Skirmish(WatchLayout(),new MatchRules(BattleMode.Conquest,versus:true));
            var house=game.Map.Structures.Find(b=>b.Model=="PostOffice");
            var crew=game.StageCheck(1,Role.AntiArmor,house.Door).People;
            var p=crew[0];
            var escort=crew[2];
            // Isolate the designation from radio reports and escort fire.
            foreach (var member in crew)
                if (member!=p) member.NextBroadcast=member.NextRound=int.MaxValue;
            foreach (var member in new[]{escort,p})
            {
                member.Position=member.Previous=house.Door;
                Require(member.Hold(game.Map,house,1),"transport watch refused");
            }
            for (int i=0;i<400 && (!p.AtPost || !escort.AtPost);i++) game.Tick();
            Require(p.AtPost && escort.AtPost,"missing transport watch");
            int post=p.Post;
            Person Mark(float distance)
            {
                var at=house.Port(escort.Post)+house.Facing(escort.Post)*distance;
                var truck=game.StageCheck(-1,Role.Hauler,at).Leader;
                game.Tick();
                Require(new Look(escort,game.Ticks).Sees(game.Map,truck) && !house.Faces(post,truck.Position) &&
                    game.DirectFire(new() {game.Groups[p.Team.Id]},truck.Key,false,out _)==null,"missing escort designation");
                return truck;
            }
            Mark(p.Range+10);
            for (int i=0;i<22;i++) game.Tick();
            Require(p.AtPost && p.Post==post && p.Target==null,"left the watch for an out-of-range truck");
            var near=Mark(65);
            for (int i=0;i<22 && p.AtPost;i++) game.Tick();
            Require(p.Relief>=0 && house.Faces(p.Relief,near.Position) && house.Holders[p.Relief]==null &&
                house.Holders[post]==p && p.Target==null && !p.CanShoot,"marked truck missed a free window or granted a lock");
            near.Team.Isolated=true;
            for (int i=0;i<320 && !p.AtPost;i++) game.Tick();
            Require(p.AtPost && p.Post!=post && house.Holders[p.Post]==p && p.Target==null && p.FireUntil==0,
                "lost the new window or fired on a hidden truck");
            near.Team.Isolated=false;
            for (int i=0;i<60 && p.FireUntil==0;i++) game.Tick();
            Require(p.Target==near && p.FireUntil>game.Ticks,"failed to acquire the returning truck from the new window");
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
            Require(p.Hold(map,house,1),"contact entry refused");
            int initial=p.Post;
            Require(!house.Faces(initial,point) && new Look(p,tick).Sees(map,enemy),"missing outside engagement");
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
            arrival.Position=arrival.Previous=house.Door;
            Require(arrival.Hold(map,house,1) && house.IsRoof(arrival.Post),"missing second watch");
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
            void WalkUntil(Func<bool> done)
            {
                for (int i=0;i<400 && !done();i++)
                {
                    p.Previous=p.Position;
                    float lift=p.Lift;
                    p.Step(map,++tick);
                    p.Cover(tick);
                    float stride=p.Team.Stats.Speed*.62f*Skirmish.Step+.0001f;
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
            visitor.Team.Garrison=house;
            visitor.Team.Accepted=new OrderDetails { Kind=Intent.Garrison,Building=house.Id };
            visitor.Team.LastOrder=visitor.Team.LastReceived=1;
            void Challenge()
            {
                visitor.Position=visitor.Previous=house.Door;
                Require(visitor.Hold(map,house,1),"door approach refused");
                for (int i=0;i<20 && !house.Contested;i++) visitor.Step(map,++tick);
                house.ResolveEntry(map,tick);
                Require(house.Contested && !visitor.Inside,"visitor bypassed the occupied doorway");
            }
            WalkUntil(()=>p.Lift>.6f);
            float turn=p.Lift;
            Challenge();
            Require(p.Meeting && !p.AtDoorway && house.Holders[roof]==p,"climber ignored the door or lost the roof");
            int foot=0;
            while (house.Rise(roof,foot+1)==0) ++foot;
            WalkUntil(()=>p.Lift==0 || p.Lift>turn);
            Require(p.Position==house.Step(roof,foot) && p.Lift==0,"climber skipped the foot of the stairs");
            WalkUntil(()=>p.AtDoorway);
            Require(p.Position==house.Doorway,"climber missed the challenged door");
            p.DuckForGrenade(tick,tick+Grenade.Fuse-Grenade.Flight);
            visitor.LeaveRoom(map);
            house.ResolveEntry(map,tick);
            Require(!p.Meeting && !house.Contested && p.Post==roof,"withdrawn challenge lost the climb");
            WalkUntil(()=>p.Position!=house.Doorway);
            Require(p.Ducked && !new Motion(p,1,tick).Diving,"door warning froze the hall route or started an outdoor dive");
            WalkUntil(()=>p.Lift>Structure.RoofLevel-.6f);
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
            p.Acquire(guest,tick);
            p.FireUntil=tick+Person.FireGestureTicks;
            p.MeetAtDoor();
            var pose=new Motion(p,1,tick);
            Require(p.Target==null && !pose.Aiming && !pose.Firing,"guard carried a shot into the hall");
            p.Return();
            WalkUntil(()=>p.AtPost);

            // Replace a close street target on the descent. The new view is
            // already covered by the reserved terrace, one flight back up.
            var normal=house.Facing(roof);
            p.Team.DirectFire(tick,new Sighting(41,tick,"Street",house.Port(0)+normal*2,-normal,Role.Line));
            WalkUntil(()=>p.Lift<Structure.RoofLevel-.6f);
            int lower=p.Relief;
            Require(lower>=0 && house.Storey(lower)==0 && house.Holders[roof]==p,"missed the lower firing position");
            p.Team.DirectFire(tick,new Sighting(42,tick,"Road",point,-normal,Role.Line));
            WalkUntil(()=>p.Lift==Structure.Upstairs);
            Require(p.Post==roof && p.Relief<0 && house.Holders[lower]==null && !p.AtPost,"passed the turn for a replaced target");
            WalkUntil(()=>p.Lift>Structure.Upstairs+.4f);
            var rear=house.Center-normal*30;
            p.Team.DirectFire(tick,new Sighting(43,tick,"Rear",rear,normal,Role.Line));
            WalkUntil(()=>p.Lift==Structure.RoofLevel);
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
            WalkUntil(()=>p.Lift<Structure.RoofLevel-1);
            Require(p.Hold(map,house,5),"stair reversal refused");
            WalkUntil(()=>p.Lift>Structure.RoofLevel-.6f);
            house.Integrity=.2f;
            p.LosePost(map,tick);
            Challenge();
            Require(!p.Meeting,"a door challenge interrupted the forced exit");
            WalkUntil(()=>!p.Inside);
            Require(house.Holders[roof]==null && p.Lift==0 && p.Post<0 && map.Routes.Free(p.Position,Travel.Foot),
                "loss of roof access stranded the climber");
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
            {
                crew[i].Position=crew[i].Previous=b.Door;
                Require(crew[i].Hold(map,b,1),"bunker entry refused");
            }
            for (int i=0;i<160;i++) Step();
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
            gun.Cycle(tick,20,.5f,visitor);
            Require(b.GunBelt.ReloadUntil<0 && gun.PostBelt.ReloadUntil==0,
                "the bunker used its gunner's personal feed");
            gun.Wound(true,tick);
            Step();
            Require(b.Holders[1]==gun && rear.AtPost,"relief displaced an occupied seat");
            gun.LeaveRoom(map);
            rear.Hear(new Sighting(40,tick,"Approach",point,-b.Facing(1),Role.Line));
            Step();
            Require(!rear.AtPost && !rear.WatchingPost && b.Holders[3]==rear,"relief skipped the hall");
            for (int i=0;i<70 && !rear.AtPost;i++) Step();
            Require(rear.OnGun && rear.NextCheck==tick+1 && b.Holders[3]==null && b.Holders[4]==crew[4],
                "bunker relief lost the gun or moved both reserves");
            for (int i=0;i<12;i++) Step();
            Require(rear.Target==null && rear.HasNews(tick) && Vector2.Dot(rear.Facing,(point-rear.Aperture).normalized)>.99f &&
                new Look(rear,tick).Sees(map,point,1.59f),"replacement failed to watch the reported approach");
            rear.AdvanceReload(tick);
            int due=b.GunBelt.ReloadUntil;
            Require(due>tick && !rear.Ready(due-1),"bunker relief skipped the empty belt");
            rear.AdvanceReload(due);
            Require(rear.Ready(due) && b.GunBelt.Loaded>0,"replacement could not reload the bunker");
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

        // The models fill their footprints: drawn squeezed by Blueprint.Scale,
        // no model spills more than a sandbag beyond the ground it reserves.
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
                copy.transform.localScale=new Vector3(plan.Scale,1,plan.Scale);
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
            var layout=WatchLayout();
            layout.props[0].yaw=31;
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var b=map.Structures.Find(h=>h.Model=="PostOffice");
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
            Require(Until(game,5,()=>b.PendingDamage==0)>=0,"opposite-wall impacts never settled");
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
                Require(cutter.Cut(filter.sharedMesh,matrix,b),"no cut on the authored facade");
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
                var layout=WatchLayout();
                layout.props[0].model=plan.name;
                layout.props[0].radius=10;
                var map=new Battlefield(layout);
                var b=map.Structures.Find(h=>h.Model==plan.name);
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
                map.Rubble(b);
                Require(map.ClearWalls(from,to) && !map.ClearWalls(from.Ground().World(b.Foundation+.8f),
                    to.Ground().World(b.Foundation+.8f)) && map.Routes.Free(b.Door,Travel.Foot) &&
                    !map.Routes.Free(b.Center,Travel.Wheel),"tower ruin lost cover, blocked the street or admitted vehicles");
            }
        }

        static string StructuralDamage()
        {
            var game=new Skirmish(Vale.Load(District.RedSalt),new MatchRules(BattleMode.Conquest,versus:true));
            var house=game.Structures[0];
            var mill=game.Structures[1];
            var hall=game.Map.Structures.Find(b=>b.Model=="GrandBazaar");
            int posts=house.Capacity;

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
            Require(Until(game,15,()=>house.PendingDamage==0 && hall.PendingDamage==0 && mill.PendingDamage==0)>=0,
                "structural damage did not settle");
            string result=$"{rounds} autocannon hits left {mill.Integrity:P0}, mortar mission left house {house.Integrity:P0}, hall {hall.Integrity:P0}";
            Require(mill.Integrity<1 && mill.Stage==0 && house.Damaged && house.Capacity*2>=posts &&
                hall.Stage==1 && hall.Integrity>house.Integrity,result);
            Mission(house);
            Require(Until(game,15,()=>house.Collapsed)>=0 && house.Capacity==0,"sustained fire left the house standing");

            var guard=game.StageCheck(-1,Role.Line,mill.Door).Leader;
            guard.Position=guard.Previous=mill.Door;
            Require(guard.Hold(game.Map,mill,1) && Until(game,20,()=>guard.AtPost)>=0,"mill watch missed its window");
            var window=mill.PortOrigin(guard.Post).World(mill.Foundation+guard.FloorHeight+mill.PortHeight(guard.Post));
            var from=window+mill.Facing(guard.Post).World(0)*20;
            game.Impact(new Shot(from,window,1,game.Ticks,true,true,Weapon.Cannon,Strike.Person),guard,mill,false);
            Require(guard.Injuries>0 && mill.PendingDamage==0,"a solid round through the window also broke the wall");
            return result;
        }

        static void TornRoof()
        {
            var map=new Battlefield(Vale.Load(District.RedSalt));
            var house=map.Structures.Find(b=>b.Center==new Vector2(1155,602));
            Require(house is { Model:"Farm", HasTerrace:false },"missing rotated Red Salt farmhouse");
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
            var inn=map.Structures.Find(b=>b.Center==new Vector2(1017,767));
            Require(inn is { Model:"Inn", Yaw:0 },"missing Red Salt inn");
            float peak=map.Natural(inn.Center)+8.5f;
            Vector3 P(float x,float z,float y) => inn.ToWorld(new Vector2(x,z)).World(peak+y);
            ShotPath Drop(float x,float z) => ShotPath.First(map,P(x,z,1),P(x,z,-1));

            inn.Integrity=.49f;
            // The torn end rounds to -0.2210083 here. Model X is mirrored in the world.
            foreach (int side in new[]{-1,1})
            {
                var edge=Drop(side/16384f,-.221f);
                var tie=ShotPath.First(map,P(side*.5f,-.221f,1),P(-side*.5f,-.221f,-1));
                Require(edge.Wall==inn && edge.Point.y<peak && -side*edge.Normal.x>.55f &&
                    tie.Wall==inn && Mathf.Abs(tie.Point.y-peak)<.00001f && tie.Normal.y>.8f && -side*tie.Normal.x>.55f,
                    "the torn inn ridge lost its incoming pitch at the joint");
            }
            var exposed=Drop(0,-.222f);
            Require(exposed.Wall==inn && exposed.Normal.x>.55f && Drop(.001f,-.222f).Passed,
                "the exposed inn ridge disappeared or spanned the torn roof");
            inn.Integrity=1;
            Require(Drop(.001f,-.222f).Normal.x<-.55f,"repair left the inn ridge open");
        }

        static void Station(Site post,Faction faction)
        {
            var station=new FieldView.ConstructionKit().Station(null,faction);
            var desk=new CommandPost();
            uint Draw(float progress)
            {
                station.Show(progress);
                return station.Mesh.GetIndexCount(0);
            }
            uint View(int side,int expectedPaint=1,bool reveal=false)
            {
                var (progress,paint)=FieldView.ConstructionKit.StationState(post,side,reveal,desk);
                Require(paint==expectedPaint,faction+" station shows the wrong colours");
                return Draw(progress);
            }
            try
            {
                int owner=post.Side;
                uint frame=Draw(.35f);
                uint almost=Draw(.99f*FieldView.ConstructionKit.StationReady);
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

                Require(View(-owner,0)==empty && !FieldView.ShowsSite(post,-owner,false),
                    "unreported station lost its shell or showed its service");
                Require(View(-owner,-1,true)==empty && View(-owner,0)==empty,
                    "reveal leaked stores or marked a site seen");
                post.Seen=true;
                desk.SiteReport(0,post.Type,post.Position,true,1);
                Require(View(-owner,-1)==empty,"reported station missing or showing rival stores");
                post.Lost=true;
                desk.SiteReport(0,post.Type,post.Position,false,2);
                Require(View(owner,0)==empty && View(-owner,0)==empty && FieldView.ShowsSite(post,-owner,false),
                    "capture destroyed the station or left supplies on show");
                post.Lost=false;
                Require(View(-owner,0)==empty && View(-owner,-1,true)==empty,"unreported retake changed station paint");
                desk.SiteReport(0,post.Type,post.Position,true,3);
                Require(View(-owner,-1)==empty,"retake report failed to restore station paint");
                Require(View(owner)==full,"retaken station did not restore its stock");
                post.Ammo=0;
                Require(View(owner)==empty,"station kept empty supply crates");
                post.Lost=true;
                post.Host.Integrity=0;
                uint deck=View(owner,0);
                Require(deck>0 && deck<frame && View(-owner,0)==deck,"collapsed station did not leave its deck");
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
            var game=new Skirmish(Vale.Load());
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
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies+=5000;
            f.Personnel+=200;
            var far=Vector2.Lerp(f.Yard,game.Map.Opposite,.42f);
            Require(game.Map.Routes.Nearest(far,Travel.Foot,out far,12),"no open ground mid-map");
            game.StageCheck(1,Role.Line,far);
            int placed=0;
            foreach (var plan in Blueprint.Catalog)
            {
                if (!plan.Placeable) continue;
                foreach (var near in plan.NeedsBase ? new[]{ f.Yard } : new[]{ f.Yard, far })
                {
                    bool ok=false;
                    if (plan.Line)
                        for (int i=0;i<300 && !ok;i++)
                        {
                            var p=near+new Vector2(Mathf.Cos(i*2.39996f),Mathf.Sin(i*2.39996f))*(6+i*.06f);
                            ok=game.CheckWork(plan.Type,p,p+new Vector2(10,0))==null;
                        }
                    else ok=game.FindSite(f,plan.Type,near,0,4)?.magnitude>0;
                    Require(ok,$"no ordinary ground for a {plan.Name} near {(near==far ? "the squad" : "the HQ")}");
                    ++placed;
                }
            }
            Require(game.Placement(f,Works.Bunkhouse,far,0)=="Outside build area","bunkhouse outside the base");
            return $"{placed} placements on ordinary ground";
        }

        // Each refusal names one plain reason, found where it really applies.
        static string Reasons()
        {
            var game=new Skirmish(Vale.Load(District.RedSalt));
            var f=game.Company;
            f.Supplies+=5000;
            var map=game.Map;
            var mid=Vector2.Lerp(f.Yard,map.Opposite,.5f);
            Require(game.Placement(f,Works.Bunkhouse,mid,0)=="Outside build area","outside: "+game.Placement(f,Works.Bunkhouse,mid,0));
            // A squad whose leader is moved about makes any spot part of the area.
            var squad=game.StageCheck(1,Role.Line,f.Yard+new Vector2(0,8));
            string At(Vector2 p,Works type=Works.MGNest)
            {
                squad.Leader.Position=p;
                return game.Placement(f,type,p,0);
            }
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
            squad.Leader.Position=f.Yard+new Vector2(0,8);
            var spot=game.FindSite(f,Works.Clinic,f.Yard,0,8);
            Require(spot.HasValue,"no clinic site");
            game.Headquarters.Contacts[-77]=new Sighting(-77,game.Ticks,"check",spot.Value+new Vector2(12,0),Vector2.left,Role.Line);
            Require(game.Placement(f,Works.Clinic,spot.Value,0)=="Enemy too close","enemy near: "+game.Placement(f,Works.Clinic,spot.Value,0));
            game.Headquarters.Contacts.Remove(-77);
            f.Supplies=0;
            string poor=game.CheckWork(Works.Clinic,spot.Value,spot.Value);
            Require(poor!=null && poor.StartsWith("Need ",StringComparison.Ordinal),"no supplies: "+poor);
            found.Add("Outside build area");
            found.Add("Enemy too close");
            found.Add(poor);
            return "reasons: "+string.Join(", ",found);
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
            for (int z=-reach;z<reach;z++)
            for (int x=-reach;x<reach;x++)
            {
                var p=market.Center+new Vector2(x+.5f,z+.5f);
                if (map.OnRoad(p)) Require(map.Routes.Free(p,Travel.Wheel),"market road blocked at "+p);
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
            Require(Corner(6.8f)!=first && Corner(5.82f)==first,"pointer missed the rotated eave or hit the air above it");
            var plan=Blueprint.Of(Works.Clinic);
            game.Company.Personnel=plan.ConversionStaff;
            game.Company.Supplies=Structure.Price+plan.ConversionCost;
            Require(game.FortifyError(first)==Skirmish.OutsideArea && game.AdaptError(next,Works.Clinic)==Skirmish.OutsideArea,
                "an unoccupied building was in range of a distant base");
            game.StageCheck(1,Role.Line,first.Door);
            game.StageCheck(1,Role.Line,next.Door);
            var repair=game.Fortify(first);
            var clinic=game.Adapt(next,Works.Clinic);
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
            var depot=game.Adapt(other,Works.Depot,side:rival.Side);
            Require(depot==null,$"{other.Name} depot: {depot}");
            var partial=rival.Works[0];
            partial.Done=partial.Total*.5f;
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
                game.Personnel==0 && game.Supplies==supplies && rival.Works.Contains(partial) &&
                rival.Supplies==balance,"damage dropped a live conversion or changed its charge");

            game.Cancel(conversion);
            Require(game.Supplies==supplies+conversion.CancellationRefund && game.Personnel==plan.ConversionStaff &&
                game.Adapt(next,Works.Clinic)==null,"damaged clinic could not be repaired and adapted in one order");
            var rebooked=game.WorkAt(next.Center);
            Require(rebooked?.Type==Works.Clinic && rebooked.Paid==plan.ConversionCost && game.Personnel==0 &&
                game.Supplies==supplies,
                "repair and adaptation did not charge one order");

            balance+=partial.CancellationRefund;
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
            Require(game.AdaptError(house,Works.Clinic) is string hidden && !hidden.Contains(house.Service.Name),
                "conversion disclosed an unseen service");
            house.Service.Seen=true;
            Require(game.AdaptError(house,Works.Clinic).Contains(house.Service.Name),"reported service went unnamed");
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
            var game=new Skirmish(Vale.Load());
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
            Require(Until(game,60,() => Array.TrueForAll(nest.Holders,p=>p?.MountedNest==nest))>=0,"nest crew never seated");
            var at=nest.Window(0)+nest.Facing(0)*32;
            game.Map.Routes.Nearest(at,Travel.Foot,out at,8);
            var visitors=game.StageCheck(-1,Role.Line,at);
            foreach (var visitor in visitors.People) visitor.NextRound=int.MaxValue;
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
                    Require(next>=shot.Tick+Person.BurstInterval,"fixed gun did not cycle");
                    if (++rounds==1) first=Array.Find(nest.Holders,p=>p?.Team.Id==shot.Shooter && p.Slot==shot.Slot);
                }
                if (rounds==1 && first!=null && first.Mobile)
                {
                    first.Wound(true,game.Ticks);
                    first.Eject(game.Map,game.Ticks);
                }
                return rounds>1 && nest.GunBurst==0;
            });
            Require(seconds>=0 && first!=null && !first.Mobile && rounds==Person.Cadence(Role.Line,true,false).burst &&
                next>game.Ticks+Person.BurstInterval,"relief lost the fixed gun burst or its reload");
            Require(nest.GunBelt.Loaded==Magazine.Size(Role.Line,true).capacity-rounds,
                "relief replaced a belt still in the gun");
            var gun=Array.Find(nest.Holders,p=>p?.MountedNest==nest && p.Mobile);
            var relief=Array.Find(nest.Holders,p=>p!=gun && p?.MountedNest==nest && p.Mobile);
            Require(gun!=null && relief!=null && gun.SpendRound(),"missing surviving nest crew");
            gun.Cycle(next,32,.5f,visitors.Leader,true);
            gun.Strain=.5f;
            Require(relief.ShouldSuppress(visitors.Leader,nest.GunReadyAt),
                "relief lost the shared suppressive burst");
            foreach (var p in nest.Holders) if (p!=null) p.Ammo=0;
            relief.Ammo=1;
            Require(relief.SpendRound(),"missing last nest round");
            relief.Cycle(nest.GunReadyAt,32,.5f,visitors.Leader,true);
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
            Require(Until(game,60,() => nest.Inside>0)>=0,"nest never manned");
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
            var second=game.StageCheck(1,Role.Line,work.Door+new Vector2(12,-8));
            var a=game.Groups[first.Id];
            var b=game.Groups[second.Id];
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
            Require(Until(game,5,()=>b.Target==work.Id)>=0 && Assigned()==1,
                "a superseded assignment kept the building reserved");
            Require(Until(game,45,()=>Holds(work,second))>=0 && a.Holding,
                "staffing reused a held team or failed to send its replacement");
        }

        // Nobody free: the label says so and headquarters hears it once.
        static string Nobody()
        {
            var game=new Skirmish(Vale.Load());
            // Everyone sent well beyond reach of the new nest.
            foreach (var g in game.Groups) game.Move(g,game.Company.Yard+new Vector2(10,140));
            var nest=Raise(game,Works.MGNest,game.Company.Yard+new Vector2(30,10));
            for (int t=0;t<20*60;t++) game.Tick();
            var status=game.CrewStatus(nest);
            Require(status!=null && status.StartsWith("Unmanned: needs",StringComparison.Ordinal),$"wrong reason: '{status}', inside {nest.Inside}");
            int notices=0;
            foreach (var d in game.Headquarters.Log) if (d.Text.Contains("Unmanned")) ++notices;
            Require(notices==1,$"{notices} notices for one unmanned nest");
            return "unmanned shown: "+status;
        }

        static void MedbayService()
        {
            var map=Vale.Load();
            map.props=Array.Empty<Vale.Prop>();
            map.home=new Vector2(35,130);
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map);
            var f=game.Company;
            var at=f.Yard+Vector2.down*40;
            game.Complete(new Assignment { Type=Works.Clinic, Side=1, Start=at, End=at });
            var site=f.Sites[1];
            var existing=game.StageCheck(1,Role.Medic,at+Vector2.left*10);
            var patient=existing.Leader;
            void Advance(int n) { for (int i=0;i<n;i++) game.Tick(); }
            patient.Wound(false);
            Advance(5);
            var bay=game.Medbay(site);
            Require(bay.Treating==1 && bay.Patient==patient.Name && bay.Progress>0 && bay.Progress<1 &&
                !bay.Requested && f.Queue.Count==0,"Medbay missed an active treatment or ordered unsolicited staff");
            site.Capture=.2f;
            Require(game.SendToCare(game.Groups[existing.Id],site)!=null && game.Groups[existing.Id].Issued==0,
                "An overrun medbay accepted a return order");
            game.Tick();
            Require(bay.Treating==0 && bay.Recovered==0,"Contested medbay still claimed a patient");
            site.Capture=0;
            Advance(105);
            Require(patient.Health==Condition.Fit && bay.Treating==0 && bay.Recovered==1,"Medbay failed to count recovery once");

            f.Supplies=500;
            f.Personnel=0;
            Require(game.SetMedbayRequest(site,true)==null && bay.Requested && bay.Order==null,
                "Unfunded medbay skipped the personnel check");
            f.Personnel=30;
            Advance(21);
            var profile=Profile.Roster[(int)Role.Medic];
            Require(bay.Order?.Role==Role.Medic && f.Queue.Count==1 && f.Supplies==500-f.UnitCost(Role.Medic) &&
                f.Personnel==30-profile.Personnel && f.Reserved==1,"Medbay purchase missed the normal training costs");
            game.CancelProduction(0);
            Advance(25);
            Require(!bay.Requested && f.Queue.Count==0 && f.Supplies==500 && f.Personnel==30 && f.Reserved==0,
                "Cancelled medbay order charged or requeued");

            f.HasRally=true;
            f.Rally=f.Yard+Vector2.up*32;
            Require(game.SetMedbayRequest(site,true)==null && game.SetMedbayRequest(site,true)==null &&
                f.Queue.Count==1,"Duplicate standing order");
            Advance(bay.Order.Left);
            Require(bay.Team!=null && bay.Team.Id!=existing.Id && game.Groups[existing.Id].Issued==0 &&
                bay.Team.Issued==0 && game.Sections(1)[bay.Team.Id].Leader.Walking,"Medbay bypassed the exit or took existing medics");
            var team=game.Sections(1)[bay.Team.Id];
            for (int i=0;i<1200 && bay.Status!="On duty";++i) game.Tick();
            Require(bay.Status=="On duty" && (team.Position-site.Position).magnitude<f.CareReach(site),
                $"Medics went to the wrong rally: {bay.Status} at {team.Position}");
            foreach (var p in team.People) p.ResolveInjury(game.Map,true,0,game.Ticks);
            Advance(30);
            Require(bay.Order!=null && f.Queue.Count==1,"Lost medics did not trigger one replacement");
            Advance(bay.Order.Left);
            Require(bay.Team!=null && bay.Team.Id!=team.Id,"Replacement never left the FOB");
            var replacement=bay.Team;
            game.Stop(replacement);
            Require(!bay.Requested && bay.Team==null && replacement.Staffing==null,
                "manual order did not immediately release staffing");
            Advance(40);
            Require(replacement.Holding && !bay.Requested && bay.Team==null && f.Queue.Count==0,
                "automatic medbay dispatch or rally replaced Hold");
            Require(game.SetMedbayRequest(site,true)==null && bay.Order!=null,"Medbay could not reopen its request");
            Advance(bay.Order.Left);
            var inbound=bay.Team;
            Require(inbound!=null,"missing inbound medics");
            var travelling=game.Sections(1)[inbound.Id];
            for (int i=0;i<1200 && (travelling.LastOrder==0 || !travelling.Leader.Walking);i++) game.Tick();
            Require(travelling.LastOrder>0 && travelling.Leader.Walking,"medics never set out");
            RoadChecks.BlockTrip(game,travelling.Leader);
            var helper=travelling.People[1];
            for (int i=0;i<25 && !helper.HasTeamOrder;i++) game.Tick();
            Require(helper.HasTeamOrder && travelling.Leader.Stalled,"member still awaiting dispatch");
            var casualty=game.StageCheck(1,Role.Line,helper.Position+Vector2.right).Leader;
            casualty.Wound(false);
            helper.Assist(game.Map,casualty,tick:game.Ticks);
            Require(casualty.Helper==helper,"medic failed to start treatment");
            Require(game.SetMedbayRequest(site,false)==null,"could not dismiss blocked medics");
            Advance(20);
            Require(inbound.Holding && casualty.Helper==helper && !travelling.Leader.TravelPending,
                $"dismissed medics: hold {inbound.Holding}, leader {travelling.Leader.Duty}, moving {travelling.Leader.TravelPending}, "+
                $"helper {helper.Duty}, patient {casualty.Health}, gap {(casualty.Position-helper.Position).magnitude:F2}");
            Advance(600);
            Require(!bay.Requested && inbound.Holding && casualty.Health==Condition.Fit &&
                (helper.Position-site.Position).magnitude>f.CareReach(site) && Array.TrueForAll(travelling.People,
                p=>!p.Stalled && !p.Walking && p.LastOrder==travelling.LastOrder),
                "dismissed medics resumed a blocked trip");
            Require(game.SetMedbayRequest(site,true)==null && bay.Order!=null,"dismissal prevented a fresh request");
            var away=game.StageCheck(1,Role.Line,at+Vector2.right*32);
            Advance(12);
            var squad=game.Groups[away.Id];
            Require(game.SendToCare(squad,site)==null && (squad.Destination-at).magnitude<f.CareReach(site),
                "Return order did not choose a reachable point inside care range");
            site.Lost=true;
            site.Capture=1;
            game.Tick();
            Require(!bay.Requested && f.Queue.Count==0 && f.Reserved==0,"Lost medbay retained its training reservation");
            MedbayCapacity(map);
        }

        static void MedbayCapacity(Vale map)
        {
            var game=new Skirmish(map,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
            void Advance(int n) { for (int i=0;i<n;i++) game.Tick(); }
            var f=game.Company;
            var site=game.Prebuild(Works.Clinic);
            var housing=new Site { Type=Works.Bunkhouse, Side=f.Side, Position=f.Yard+Vector2.up*45 };
            f.Sites.Add(housing);
            int spare=f.Slots-f.Count-1;
            for (int i=0;i<spare;++i) game.StageCheck(1,Role.Line,f.Yard+new Vector2(30,8*i));
            f.Personnel=30;
            Require(game.FieldTruckQuote(out var available)==null && game.SetMedbayRequest(site,true)==null,
                "Could not request the last unit slot");
            var bay=game.Medbay(site);
            var order=bay.Order;
            Require(order!=null && f.Count+f.Reserved==f.Slots && game.FieldTruckQuote(out var quote)!=null &&
                quote.source==order.Source && quote.cost==available.cost && quote.staff==available.staff,
                "Last reservation failed or hid the supply truck price");
            housing.Lost=true;
            housing.Capture=1;
            Advance(order.Left);
            Require(order.BlockedSince==game.Ticks && order.NeedsSlot && order.BlockReason!=null && bay.Status==order.BlockReason,
                "Lost housing was mistaken for a blocked exit");
            int delay=Production.RefundSeconds*Production.TicksPerSecond;
            Advance(delay-1);
            Require(bay.Order==order && f.Reserved==1 && order.RefundIn(game.Ticks)==1,"Early capacity refund");
            float supplies=f.Supplies;
            int staff=f.Personnel;
            game.Tick();
            Require(bay.Requested && bay.Order==null && bay.Status==order.BlockReason+" · retrying" &&
                f.Queue.Count==0 && f.Reserved==0 && f.Supplies==supplies+order.Cost && f.Personnel==staff+order.Staff,
                "Capacity refund lost the reason, request or resources");
            housing.Lost=false;
            housing.Capture=0;
            Advance(delay-1);
            Require(bay.Order==null && f.Reserved==0,"Medbay retried before the refund delay elapsed");
            game.Tick();
            Require(bay.Order!=null && bay.Order.BlockReason==null && f.Queue.Count==1 && f.Count+f.Reserved==f.Slots,
                "Medbay did not reserve the restored slot once");
            Advance(bay.Order.Left);
            Require(bay.Team!=null && f.Count==f.Slots && f.Reserved==0 && f.Queue.Count==0,
                "The medbay's own reservation blocked dispatch");
        }

        static string Services()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var depot=game.Prebuild(f,Works.Depot);
            Require(depot!=null && depot.Type==Works.Depot,"no depot");
            var clinic=game.Prebuild(f,Works.Clinic);
            Require(clinic!=null && clinic.Type==Works.Clinic,"no clinic");
            var hurt=game.StageCheck(1,Role.Line,clinic.Position+new Vector2(0,-9)).People[2];
            hurt.Wound(false);
            Require(hurt.Health==Condition.Injured,"fixture wound");
            int healed=Until(game,120,() => hurt.Health==Condition.Fit);
            int stocked=Until(game,360,() => depot.Ammo>0);
            Require(healed>=0,"clinic never treated a casualty beside it");
            Require(stocked>=0,$"depot never stocked: {depot.Run.State} / {depot.Run.Reason}");
            return "clinic healed, depot stocked";
        }
    }
}
