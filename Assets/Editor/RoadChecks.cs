using System;
using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    // Each fixture can edit its survey without changing a later check.
    internal static class CheckTerrain
    {
        internal static bool MayStep(this Routes roads,RoadUser driver,Vector2 from,Vector2 facing,Vector2 to,Vector2 heading) =>
            roads.WreckStep(driver,from,facing,ref to,heading);

        internal static Vale Open(District id=District.RedSalt)
        {
            var layout=Vale.Load(id);
            layout.props=Array.Empty<Vale.Prop>();
            return layout;
        }

        internal static Vale Flat(District id=District.RedSalt)
        {
            var layout=Open(id);
            Array.Clear(layout.levels,0,layout.levels.Length);
            return layout;
        }

        internal static Vale OpenRoad()
        {
            var layout=Open();
            layout.home=new Vector2(35,130);
            return layout;
        }

        internal static Vale Crossing()
        {
            var layout=OpenRoad();
            for (int i=0;i<layout.relays.Length;i++) layout.relays[i]=new Vector2(140,80+i*40);
            return layout;
        }

        // Only charge the extra time the straight approach requires beyond the
        // book dirt speed. Waiting, turning and detours get no extra allowance.
        internal static float TerrainDelay(Routes nav,Person driver,Vector2 from,Vector2 to)
        {
            var hull=driver.Team.Vehicle;
            return Mathf.Max(0,nav.Ride(from,to,hull,driver.GroundLoad)/hull.Speed-(to-from).magnitude/hull.OffRoadSpeed);
        }

        static Battlefield bare;
        // A lorry of no army, standing right there and facing right.
        internal static Person Truck(Vector2 at,Battlefield map=null,int id=0)
        {
            var truck=new Section(id,1,Role.Hauler,"Driver",at,-1,map ?? (bare??=new Battlefield(Open())),4).Leader;
            truck.Position=truck.Previous=at;
            truck.Facing=truck.PreviousFacing=Vector2.right;
            truck.Driver=new RoadUser(truck);
            return truck;
        }

        // A forward base whose own truck stands somewhere on the way, loaded.
        internal static (Person truck,Site site) Carry(this Skirmish game,Vector2 to,Vector2 from,string name,Works type=Works.ForwardBase)
        {
            var truck=game.StageCheck(1,Profile.Convoy,from,name);
            truck.Reserve=Skirmish.Load;
            var site=new Site { Name=name,Type=type,Position=to,Truck=truck };
            game.Sites.Add(site);
            return (truck.Leader,site);
        }

        // The truck a base in the field gets for itself, once it has its first job.
        internal static Section OwnTruck(this Skirmish game,Site site)
        {
            if (!game.AdvanceUntil(20,()=>site.Truck?.Supply!=null)) throw new InvalidOperationException("No truck for "+site.Name);
            return site.Truck;
        }

        // Standing in one of the bays of that place.
        internal static bool Docked(this Skirmish game,Section truck,Site stop)
        {
            var bays=new List<Vector2>();
            game.Bays(truck.Company,stop,bays);
            return !truck.Leader.TravelPending && bays.Exists(bay=>Vector2.Distance(bay,truck.Position)<=BayApproach.Reach);
        }

        internal static bool Brought(this Person truck,Site site) => site.Ammo>0 && truck.Team.Reserve==0;
        internal static string Trip(this Person truck) =>
            $"{truck.Team.Supply?.Status} at {truck.Position} facing {truck.Facing}, bay {truck.Team.Supply?.Bay}, {truck.Team.Reserve} aboard, {truck.Trace(truck.Team.Field.Routes)}";
    }

    // Which man is hit, and where, is his own luck. A check names the draw or asks the law what this one needs.
    internal static class CheckLuck
    {
        // From unable to fit, once the helper is with him.
        internal static int CareTicks(Person p,bool medical) => Mathf.CeilToInt(
            (Laws.AidSeconds(p.WoundSite,Condition.Unable,medical)+Laws.AidSeconds(p.WoundSite,Condition.Injured,medical))/Skirmish.Step);

        internal static void Next(Person p,params float[] rolls)
        {
            for (uint state=1;;state++)
            {
                uint next=state;
                if (!Array.TrueForAll(rolls,roll=>Mathf.Abs(Dice.Roll(ref next)-roll)<.02f)) continue;
                p.DrawState=state;
                return;
            }
        }
    }

    public static class RoadChecks
    {
        public static void Run()
        {
            GroundSpeeds();
            ParkedOrders();
            OnePoint();
            ShortArrival();
            GoingAgain();
            foreach (var role in new[]{Role.Hauler,Role.Tank}) RetreatBacks(role);
            RetreatHides();
            TripEnds();
            foreach (var district in new[]{District.RedSalt,District.Foundry})
            {
                EdgeOfMap(district);
                QuickestWay(district);
                foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.FreeTowns,Faction.China}) Drops(Vale.Load(district),army);
            }
            AssignedSupply();
            foreach (var role in new[]{Role.Hauler,Role.Tank}) { LateWreck(role,true); LateWreck(role,false); }
            WreckClearance();
            foreach (float slant in new[]{0f,35f}) { ShutStreet(Role.Tank,slant); ShutStreet(Role.Hauler,slant); }
            WreckPivot();
            WreckPivot(rear:true);
            WreckPivot(rear:true,overlap:true);
            WreckPass(Role.IFV);
            WreckPass(Role.Hauler);
            WreckPass(null); // Scheduled delivery
            WreckPass(Role.Hauler,90);
            WreckPass(Role.IFV,45);
            WreckPass(null,-45);
            LaneEdges();
            DistrictLane();
            InterruptedPass();
            BlockedReverse();
            Crossing(new Vector2(185.5f,40.5f),true);
            Crossing(new Vector2(70.5f,40.5f),false);
        }

        static void GroundSpeeds()
        {
            var start=new Vector2(120.5f,100.5f);
            var end=start+Vector2.right*96;
            var way=new List<Vector2>{end};
            var truck=VehicleLibrary.For("Hauler");
            var tank=VehicleLibrary.For("Tank");
            var carrier=VehicleLibrary.For(Profile.Roster[(int)Role.IFV],Faction.China);
            var loaded=new Laws.GroundPace(truck,Laws.FullLoadTonnes);
            var empty=new Laws.GroundPace(truck);
            var road=new Laws.Ground(0,0,Laws.Pavement);
            var hill=new Laws.Ground(.2f,0,Laws.Pavement);
            var sand=new Laws.Ground(0,0,Laws.Sand);
            var nav=new Routes();
            for (int x=120;x<=216;x++) nav.Pave(x,100);
            foreach (var v in VehicleLibrary.Field)
                if (v.Airframe.Radius==0)
                    Require(new Laws.GroundPace(v).Limit(road,Vector2.right,true)==v.Speed && nav.Ride(start,end,v)==96,
                        $"{v.Model} changed on level pavement");
            Require(nav.FootGrade(start,Vector2.right)==1 &&
                nav.RoadSpeed(way,0,start,truck.Speed,3,2.6f,loaded)==truck.Speed,"Flat pavement changed speed");
            Require(loaded.Limit(hill,Vector2.right,true)<empty.Limit(hill,Vector2.right,true) &&
                loaded.Limit(hill,Vector2.up,true)==truck.Speed && loaded.Limit(hill,Vector2.left,true)==truck.Speed,
                "Load or direction lost on a grade");
            float SandSpeed(VehicleSpec v) => new Laws.GroundPace(v).Limit(sand,Vector2.right,false)/v.OffRoadSpeed;
            Require(SandSpeed(carrier)<SandSpeed(tank) && SandSpeed(tank)<1 && SandSpeed(truck)<1,
                "Sand must hold the wheeled carrier back more than the tank");
            // Published field curve rounded to two places, with slope in percent.
            float uphill=Laws.FootGrade(.2f,false), downhill=Laws.FootGrade(-.2f,false);
            Require(Mathf.Abs(uphill-.80f)<.005f && Mathf.Abs(downhill-.86f)<.005f && Laws.FootGrade(-.05f,true)>1,
                "Grade lost its sign, scale or gentle downhill peak");
            Debug.Log($"20% field grade, up {uphill:F3}, down {downhill:F3}. Sand relative to firm ground: {tank.Model} {SandSpeed(tank):F3}, {carrier.Model} {SandSpeed(carrier):F3}");
            for (int x=120;x<=216;x++) nav.Survey(x,100,hill);
            float up=nav.FootGrade(start,Vector2.right), down=nav.FootGrade(start,Vector2.left);
            Require(up<down && down<1 && Mathf.Abs(nav.Ride(start,end,null)*up-96)<.5f &&
                Mathf.Abs(nav.Ride(end,start,null)*down-96)<.5f,"Walking time disagrees with the signed grade");
            float budget=Laws.MarchReach(Profile.Roster[(int)Role.Line].Speed,10);
            float climb=nav.WalkReach(start,end,budget), descend=nav.WalkReach(end,start,budget);
            Require(climb<descend && descend<budget && nav.WalkReach(start,end,0)==0 &&
                nav.WalkReach(start,end,nav.Ride(start,end,null)+1)==96 &&
                Mathf.Abs(nav.Ride(start,start+Vector2.right*climb,null)-budget)<.001f &&
                Mathf.Abs(nav.Ride(end,end-Vector2.right*descend,null)-budget)<.001f,
                "The escort forecast did not spend the same march budget on the slope");
            float cap=nav.RoadSpeed(way,0,start,truck.Speed,3,2.6f,empty);
            Require(Mathf.Abs(nav.Ride(start,end,truck)/truck.Speed-96/cap)<.1f,"Driver and route disagree on the climb");

            // A short climb and a sandy strip both have a level shoulder. A direct
            // line is clear, so these also test the fast path and smoothing.
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
            {
                var field=new Routes();
                var hull=mode==Travel.Foot ? null : carrier;
                for (int y=96;y<=104;y++)
                for (int x=146;x<190;x++)
                    field.Survey(x,y,hull==null ? new Laws.Ground(x<168 ? .4f : -.4f,0,Laws.Field) : sand);
                Require(field.Plan(start,end,mode,way,true,null,hull:hull) &&
                    field.Ride(start,way,0,hull)<field.Ride(start,end,hull),
                    $"{mode} went straight through slow ground");
            }
        }

        // Keep the lane closed until the driver pauses between retries.
        internal static int BlockTrip(Skirmish game,Person driver)
        {
            int tick=game.Ticks;
            driver.Headway=0;
            while (!driver.Stalled && tick<game.Ticks+460)
            {
                game.Map.Routes.NewTick();
                driver.Step(game.Map,++tick);
            }
            driver.Headway=1;
            Require(driver.Stalled && !driver.Walking,"No retry pause");
            return tick;
        }

        static void ParkedOrders()
        {
            var game=new Skirmish(CheckTerrain.Open());
            var start=new Vector2(185.5f,40.5f);
            var goal=start+Vector2.right*30;
            var team=game.StageCheck(1,Role.Hauler,start);
            var driver=team.Leader;
            var truck=game.Groups[team.Id];
            driver.Facing=Vector2.right;
            Require(game.Move(truck,goal),"Move refused");
            Require(game.AdvanceUntil(120,()=>driver.Walking),"Truck never departed");
            int tick=BlockTrip(game,driver);
            game.Headquarters.ReportNow(tick,team);
            game.UpdateCourse(truck);
            Require(truck.ActiveOrder && truck.Course.Count!=0 && !game.AvailableTruck(truck),
                "A truck waiting to retry lost its route or became available");
            // The nearby bend is still needed while the inside corner is closed.
            var roads=game.Map.Routes;
            var here=truck.Position;
            var bend=here+Vector2.up*2;
            var corner=here+new Vector2(2,1);
            roads.Scenery(corner,.75f,Travel.Wheel,false);
            truck.Course.Clear();
            truck.Course.Add(bend);
            truck.Course.Add(bend+Vector2.right*4);
            truck.CourseRevision=roads.Revision;
            game.UpdateCourse(truck);
            Require(truck.Course.Count==2,"Map cut a blocked corner");
            roads.Scenery(corner,.75f,Travel.Wheel,true);
            game.UpdateCourse(truck);
            Require(truck.Course.Count==1,"Map held an open corner");
            truck.ClearCourse();
            var obstruction=truck.Feedback;
            Require(truck.Reply==OrderReply.HeldUp && truck.Activity=="Held up" && obstruction!=team.Response,
                "Missing temporary obstruction report");
            team.Reserve=0;
            var depot=new Site { Type=Works.Depot, Position=driver.Position, Ammo=100 };
            game.Sites.Add(depot);
            game.Distribute(game.Company);
            Require(team.Reserve==0,"A blocked truck loaded before parking");
            driver.Driver.LetPast(new Lane(driver.Position,Vector2.right),1,tick+1);
            for (int i=0;i<360;i++)
            {
                game.Map.Routes.NewTick();
                driver.Step(game.Map,++tick);
            }
            game.Headquarters.ReportNow(tick,team);
            game.UpdateCourse(truck);
            Require(truck.Reply==OrderReply.Acknowledged && truck.Feedback!=obstruction && truck.Course.Count==0,
                "Old obstruction or route still reported after arrival");
            Require(driver.Goal==goal && (driver.Position-goal).sqrMagnitude<=1 && game.AvailableTruck(truck),
                "Traffic diverted a retry or the truck stayed reserved after arrival");
            driver.Driver.LetPast(new Lane(driver.Position,Vector2.right),1,tick+1);
            driver.Step(game.Map,++tick);
            Require(driver.Walking,"An idle truck could not clear a lane");
        }

        // Eight vehicles are sent to the same point from all round. Each gets a place of its own by the outlines of the others,
        // none stands in another, and all of them can leave again.
        static void OnePoint()
        {
            var game=CheckTerrain.Flat().Duel(seed:17);
            var point=game.Map.Size.Center;
            var roles=new[] { Role.Tank,Role.IFV,Role.Hauler,Role.Ambulance,Role.Mole,Role.IFV,Role.Tank,Role.Hauler };
            var teams=new List<Section>();
            for (int i=0;i<roles.Length;i++)
            {
                var way=Person.Rotate(Vector2.right,i*45+10);
                teams.Add(game.StageCheck(1,roles[i],point+way*(60+i*3)));
                teams[i].Leader.Facing=-way;
            }
            foreach (var team in teams)
                Require(game.Move(game.Groups[team.Id],point),"Order to the common point refused");
            game.AdvanceUntil(200,()=>teams.TrueForAll(t=>t.Leader.TravelPending));
            Routes.Strip Hull(Section team,Vector2 at,Vector2 facing) => new(at,facing,Routes.WreckSize(team));
            foreach (var team in teams)
                Require(!game.Taken(team,Hull(team,team.Destination,team.Heading)),
                    $"{team.Role} was given a place that is taken: {team.Destination-point}");
            for (int i=0,still=0;i<150*Production.TicksPerSecond && still<40;i++)
            {
                game.Tick();
                still=teams.TrueForAll(t=>!t.Leader.TravelPending) ? still+1 : 0;
            }
            for (int i=0;i<teams.Count;i++)
            {
                var (team,driver)=(teams[i],teams[i].Leader);
                Require(!driver.TravelPending,$"{team.Role} never settled at the common point");
                for (int k=0;k<i;k++)
                    Require(!Hull(team,driver.Position,
                        driver.Facing).Touches(Hull(teams[k],teams[k].Position,teams[k].Leader.Facing)),
                        $"{team.Role} stands in {teams[k].Role}");
            }
            // A squad can be sent right up to any parked hull, on either side, wherever no other one stands.
            var squad=game.StageCheck(1,Role.Engineer,point+Vector2.up*90);
            int spots=0;
            foreach (var hull in teams)
            {
                Require(game.Taken(squad,new Routes.Strip(hull.Position,Vector2.right,Vector2.zero)),
                    $"A squad may not stand in a parked {hull.Role}");
                foreach (int side in new[] { -1,1 })
                {
                    var beside=new Routes.Strip(hull.Position+Vector2.Perpendicular(hull.Leader.Facing)*(side*(Routes.WreckSize(hull).y+1)),Vector2.right,Vector2.zero);
                    if (teams.Exists(t=>t!=hull && beside.Gap(t.Position,t.Leader.Facing,Routes.WreckSize(t))<1)) continue;
                    ++spots;
                    Require(!game.Taken(squad,beside),$"A squad may stand beside a parked {hull.Role}");
                }
            }
            Require(spots!=0,"No room beside any parked hull");
            for (int i=0;i<teams.Count;i++)
            {
                var team=teams[i];
                game.Move(game.Groups[team.Id],point+Person.Rotate(Vector2.right,i*45+30)*70);
                Require(game.Wait(()=>(team.Position-point).sqrMagnitude>=40*40,90),
                    $"{team.Role} could not leave the common point");
            }
        }

        // Somebody who wants to drive along a lane through there.
        internal sealed class Lane : IPasser
        {
            readonly Vector2 through;
            public Vector2 Heading { get; }
            internal Lane(Vector2 through,Vector2 heading) { this.through=through; Heading=heading; }
            public bool Meets(Vector2 at,Vector2 facing,Vector2 half) =>
                new Routes.Strip(through-Heading*20,through+Heading*20,RoadUser.HalfWidth).Touches(at,facing,half);
        }

        static void EdgeOfMap(District district)
        {
            var game=new Skirmish(Vale.Load(district));
            var map=game.Map;
            map.Routes.NewTick(10);
            foreach (var axis in new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down})
            {
                var at=map.Size.Clamp(map.Size.Center*.5f+axis*map.Width,5);
                var driver=game.StageCheck(1,Role.Hauler,at).Leader;
                driver.Position=at;
                driver.Facing=axis;
                driver.Driver=new RoadUser(driver);
                var lane=new Lane(at,Vector2.Perpendicular(axis));
                Require(driver.MakeWay(map,lane) && driver.Walking && !lane.Meets(driver.Goal,axis,driver.Driver.Half),
                    $"{district} truck failed to give way at {at}");
                foreach (var step in driver.Way.path)
                    Require(map.Size.Inside(step),$"{district} truck leaving lane at {at} chose {step}");
            }
        }

        // From the yards to the towns nobody is sent a way that takes him longer than the shortest one, and the lane he is given
        // on a road is still on it.
        static void QuickestWay(District district)
        {
            var game=new Skirmish(Vale.Load(district),new MatchRules(BattleMode.TownControl,versus:true));
            var nav=game.Map.Routes;
            foreach (var hull in new[]{VehicleLibrary.For("Hauler"),VehicleLibrary.For("Tank")})
            {
                float shortest=0, planned=0, lane=0;
                foreach (int side in new[]{1,-1})
                    foreach (var town in game.Towns)
                    {
                        var way=new List<Vector2>();
                        float Time() => nav.Ride(game.Of(side).Yard,way,0,hull)/hull.Speed;
                        var from=game.Of(side).Yard;
                        if (!nav.NearestReachable(from,town.Center,Travel.Wheel,out var stop,8) || !nav.Plan(from,stop,Travel.Wheel,way)) continue;
                        float direct=Time();
                        nav.Plan(from,stop,Travel.Wheel,way,false,null,hull:hull);
                        float quick=Time();
                        Require(quick<=direct*1.02f,
                            $"{hull.Model} to {town.Name}, {district}: planned {quick:F0} s, the shortest way takes {direct:F0}");
                        nav.KeepRight(game.Map,from,way,Routes.WreckSize(Role.Hauler).y);
                        shortest+=direct;
                        planned+=quick;
                        lane+=Time();
                    }
                Require(planned<shortest && lane<=planned*1.1f,
                    $"{hull.Model}, {district}: shortest {shortest:F0} s, planned {planned:F0}, on the right-hand side {lane:F0}");
                Debug.Log($"{hull.Model}, {district}: shortest {shortest:F0} s, planned {planned:F0}, on the right-hand side {lane:F0}");
            }
        }

        // Somebody parks on the ordered place while he is on his way. There is open ground all round it, so he ends beside it,
        // clear of the other, free for the next order, and doesn't claim to be under way.
        internal static void TripEnds()
        {
            foreach (var role in new[]{ Role.Tank,Role.IFV,Role.Hauler })
            {
                var game=new Skirmish(CheckTerrain.Open());
                var start=new Vector2(125.5f,40.5f);
                var goal=start+Vector2.right*60;
                var (team,unit)=game.Stage(1,role,start);
                var driver=team.Leader;
                driver.Facing=Vector2.right;
                Require(game.Move(unit,goal),$"{role}: drive refused");
                Require(game.AdvanceUntil(400,()=>(driver.Position-start).magnitude>15),$"{role} never set out");
                var parked=game.StageCheck(1,Role.Hauler,goal);
                game.Stop(game.Groups[parked.Id]);
                Require(game.Wait(()=>!driver.TravelPending && !unit.EnRoute && driver.Velocity==Vector2.zero,60),
                    $"{role} still on its way: {(goal-driver.Position).magnitude:F1} m left, {unit.Activity}");
                float beside=Routes.WreckSize(team).magnitude+Routes.WreckSize(parked).magnitude, off=(parked.Position-driver.Position).magnitude;
                Require(off<=beside+2,$"{role} stopped {off:F1} m from a taken place with open ground beside it, {beside:F1} m clears both");
                Require(Routes.Gap(Routes.WreckSize(team),driver.Facing,Routes.WreckSize(parked),parked.Leader.Facing,
                    driver.Position-parked.Position)>0,$"{role} stands in the parked truck");
                Require(driver.Goal==driver.Position && !driver.Stalled,$"{role} still waits for the taken place");
            }
        }

        // Told to retreat in peace, wheels back away like tracks do. Nobody turns round.
        static void RetreatBacks(Role role)
        {
            var flat=CheckTerrain.Flat();
            flat.home=new Vector2(35,130);
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,role,new Vector2(150.5f,165.5f));
            var driver=team.Leader;
            var nose=driver.Facing=(driver.Position-team.Company.Sites[0].Position).normalized;
            Require(new BattleOrder(Request.Withdraw,game.Groups[team.Id]).Apply(game).Ok,$"{role} retreat refused");
            bool backed=false;
            for (int i=0;i<30*Production.TicksPerSecond;i++)
            {
                game.Tick();
                Require(Vector2.Angle(nose,driver.Facing)<45,$"{role} turned round to retreat");
                backed|=Vector2.Dot(driver.Velocity,driver.Facing)<-.5f;
            }
            Require(backed,$"{role} never backed away");
        }

        // A tank in sight of another goes back as far as it takes to get a house between them.
        static void RetreatHides()
        {
            var flat=CheckTerrain.Flat();
            flat.home=new Vector2(35,165.5f);
            var game=new Skirmish(flat);
            var at=new Vector2(150.5f,165.5f);
            var house=at+Vector2.left*45;
            game.Map.Raise(house,house+Vector2.up*9);
            var team=game.StageCheck(1,Role.Tank,at);
            var enemy=game.StageCheck(-1,Role.Tank,at+Vector2.right*60);
            enemy.HoldFire=true;
            game.Desk(1).Contacts[enemy.Leader.Key]=new Sighting(enemy.Leader,game.Ticks,"Scout");
            int before=team.LastOrder;
            Require(new BattleOrder(Request.Withdraw,game.Groups[team.Id]).Apply(game).Ok &&
                game.AdvanceUntil(200,()=>team.LastOrder!=before),"Retreat refused");
            var goal=team.Destination;
            Require(!game.Map.ClearSight(enemy.Position,Laws.StandingEye,goal,team.Stats.Eye,smoke:false) && (goal-at).magnitude<80,
                $"The tank retreats {(goal-at).magnitude:F0} m and stays in sight");
        }

        // The word that it stopped short is taken back once it is clearly on its way again, not before.
        static void GoingAgain()
        {
            var game=new Skirmish(CheckTerrain.Open());
            var start=new Vector2(150.5f,40.5f);
            var (team,truck)=game.Stage(1,Role.Hauler,start);
            var driver=team.Leader;
            driver.Facing=Vector2.right;
            Require(game.Move(truck,start+Vector2.right*60) && game.AdvanceUntil(120,()=>driver.Walking),"Drive refused");
            team.RespondShort((driver.Asked-driver.Position).magnitude,"Stopped short: way blocked");
            game.Tick();
            Require(team.Reply==OrderReply.Short,"Taken back before the truck had got anywhere");
            Require(game.AdvanceUntil(400,()=>team.Reply==OrderReply.Acknowledged) && driver.Walking,
                "Truck drives again and still says it stopped short");
        }

        static void ShortArrival()
        {
            var game=new Skirmish(CheckTerrain.Open());
            var start=new Vector2(185.5f,40.5f);
            var (team,truck)=game.Stage(1,Role.Hauler,start);
            var driver=team.Leader;
            driver.Facing=Vector2.right;
            var goal=start+Vector2.right*6;
            Require(game.Move(truck,goal),"Short drive refused");
            game.AdvanceUntil(120,()=>driver.Walking);
            int tick=game.Ticks;
            game.Headquarters.Receive(new RollCall(team,++tick),tick);
            Require(truck.EnRoute && truck.Reply==OrderReply.Acknowledged,"Short drive not acknowledged");
            var parked=game.StageCheck(1,Role.Hauler,goal+Vector2.right*4).Leader;
            driver.Driver.Behind=new RoadUser(parked) { At=parked.Position, Facing=Vector2.right };
            driver.Headway=0;
            for (int i=0;i<100 && driver.Walking;i++)
            {
                game.Map.Routes.NewTick();
                driver.Step(game.Map,++tick);
            }
            Require(!driver.Walking && driver.Short,"Truck failed to stop short of occupied destination");
            game.Headquarters.Receive(new RollCall(team,++tick),tick);
            Require(truck.Reply==OrderReply.Short && !truck.EnRoute,"Truck stopped short but still reported "+truck.Feedback);
            Require(truck.Feedback.Contains($"{(goal-driver.Position).magnitude:F0} m short"),
                "Shortfall was measured to the substitute stop: "+truck.Feedback);
        }

        // Every army's truck comes in from either base to where it sets men down before a town that isn't quiet yet, and to a
        // place beside it. The last ten metres take no longer than braking at half the service brake, and nobody backs off there.
        // A wreck turns up when he has a metre and a half to go. On a free place he still gets there.
        // On a taken one he stops clear of it, at the nearest place that isn't.
        static void LateWreck(Role role,bool free)
        {
            var game=new Skirmish(CheckTerrain.Open());
            var start=new Vector2(150.5f,40.5f);
            var goal=start+Vector2.right*30;
            var team=game.StageCheck(1,role,start);
            var driver=team.Leader;
            driver.Facing=Vector2.right;
            Require(game.Move(game.Groups[team.Id],goal),$"{role} refused");
            game.AdvanceUntil(600,()=>(driver.Position-goal).magnitude<=1.5f);
            var own=driver.Driver.Half;
            var half=Routes.WreckSize(Role.IFV);
            var wreck=game.StageCheck(1,Role.IFV,goal+new Vector2(own.x+half.x+(free ? .4f : -.6f),free ? 2.4f : 0)).Leader;
            wreck.Facing=Vector2.right;
            wreck.Wound(false,game.Ticks);
            for (int i=0;i<200 && (i<20 || driver.TravelPending);i++) game.Tick();
            float left=(driver.Position-goal).magnitude;
            Require(!driver.TravelPending &&
                !Routes.Overlap(own,driver.Position,driver.Facing,half,wreck.Position,wreck.Facing) && left<=(free ? .1f : 1.6f),
                $"{role}, wreck {(free ? "beside" : "on")} his place: {left:F2} m from it, {(driver.TravelPending ? "still driving" : "stopped")}");
        }

        static void Drops(Vale vale,Faction army)
        {
            const float leadIn=60, last=10;
            for (int beside=0;beside<2;beside++)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:army,thornFaction:army));
                var nav=game.Map.Routes;
                var trucks=new List<(Person driver,Vector2 from,Vector2 stop)>();
                foreach (int side in new[]{1,-1})
                    foreach (var town in game.Towns)
                    {
                        var yard=game.Of(side).Yard;
                        var stop=Vector2.MoveTowards(town.Center,yard,Town.SearchRadius+45)+beside*14*Routes.Around(3);
                        var way=new List<Vector2>();
                        if (!nav.NearestReachable(yard,stop,Travel.Wheel,out stop,8) || !nav.Plan(yard,stop,Travel.Wheel,way)) continue;
                        var from=stop;
                        float left=leadIn;
                        int bend=way.Count-1;
                        for (;bend>=0 && left>0;bend--)
                        {
                            float leg=(way[bend]-from).magnitude;
                            from=Vector2.MoveTowards(from,way[bend],left);
                            left-=leg;
                            if (left<=0) break;
                        }
                        if (left>0 || trucks.Exists(t=>(t.driver.Position-from).sqrMagnitude<625 || (t.stop-stop).sqrMagnitude<900)) continue;
                        var team=game.StageCheck(1,Role.Hauler,from);
                        team.Leader.Facing=((bend+1<way.Count ? way[bend+1] : stop)-from).normalized;
                        Require(game.Move(game.Groups[team.Id],stop),$"{army} truck refused {stop}");
                        trucks.Add((team.Leader,from,stop));
                    }
                Require(trucks.Count>=4,$"Only {trucks.Count} drops to try");
                // This is about driving. Whoever holds the town would shoot now and then, and a driver who sees him takes a hidden way round.
                foreach (int side in new[]{1,-1})
                    foreach (var team in game.Sections(side))
                        if (!trucks.Exists(t=>t.driver.Team==team)) team.Isolated=true;
                var near=new int[trucks.Count];
                var terrain=new float[trucks.Count];
                for (int i=0;i<60*20;i++)
                {
                    game.Tick();
                    for (int k=0;k<trucks.Count;k++)
                    {
                        var (driver,from,stop)=trucks[k];
                        if (near[k]<0 || (driver.Position-from).sqrMagnitude<1) continue;
                        // On a doorstep he stops before it, and that is his place then.
                        if (near[k]==0 && (driver.Position-driver.Goal).sqrMagnitude<last*last)
                        {
                            near[k]=game.Ticks;
                            terrain[k]=CheckTerrain.TerrainDelay(nav,driver,driver.Position,driver.Goal);
                        }
                        if (near[k]==0) continue;
                        Require(!driver.Backing &&
                            (game.Ticks-near[k])*Skirmish.Step-terrain[k]<=2*Mathf.Sqrt(2*last/VehicleLibrary.ServiceBrake),
                            $"{army} truck shuffles before its drop {stop}: {driver.Trace(nav)}");
                        if (!driver.TravelPending) near[k]=driver.Short ? 0 : -1;
                    }
                }
                for (int k=0;k<trucks.Count;k++)
                    Require(near[k]<0,$"{army} truck never reached its drop {trucks[k].stop}: {trucks[k].driver.Trace(nav)}");
            }
        }

        static void AssignedSupply()
        {
            var game=new Skirmish(CheckTerrain.OpenRoad());
            var center=new Vector2(185.5f,40.5f);
            var source=new Site { Type=Works.Depot, Name="Pickup", Position=center-Vector2.right*30 };
            var site=new Site { Type=Works.Depot, Name="Delivery", Position=center+Vector2.right*30 };
            // Only the assigned truck works this road.
            source.TruckDue=site.TruckDue=int.MaxValue;
            game.Sites.Add(source);
            game.Sites.Add(site);
            var carrier=game.StageCheck(1,Role.Hauler,source.Position+Vector2.right*9);
            carrier.Reserve=0;
            var truck=game.Groups[carrier.Id];
            site.Target=carrier.Capacity+72;
            string error=game.AssignSupply(truck,source,site);
            Require(error==null,error);
            var line=game.SupplyFor(truck);
            game.AdvanceTicks(30);
            Require(!truck.AllowsDispatch && !carrier.Leader.Walking && carrier.Reserve==0 && site.Ammo==0 &&
                line.Stage==SupplyStage.Waiting && line.Why=="No spare ammo nearby",
                "Empty pickup produced cargo or made the truck available for dispatch");

            game.SetPriority(site,Urgency.Paused);
            int stock=source.Ammo=site.Goal+source.Goal;
            game.AdvanceTicks(60);
            Require(!carrier.Leader.Walking && source.Ammo==stock,"Paused truck loaded");
            game.SetPriority(site,Urgency.Normal);
            game.Map.Routes.Scenery(site.Position,22,Travel.Wheel,false);
            game.AdvanceTicks(200);
            Require(line.Blocked && carrier.Reserve==carrier.Capacity && source.Ammo==stock-carrier.Capacity && site.Ammo==0,
                "Blocked supply line lost its cargo");
            game.SetPriority(site,Urgency.Paused);
            game.Map.Routes.Scenery(site.Position,22,Travel.Wheel,true);
            game.AdvanceTicks(160);
            Require(!carrier.Leader.Walking && line==game.SupplyFor(truck) && carrier.Reserve==carrier.Capacity && site.Ammo==0 &&
                line.Stage==SupplyStage.Waiting && line.WaitSite==site && line.Why==$"Road paused to {site.Name}" &&
                !truck.AllowsDispatch,"Road pause failed to keep the route and its load");
            game.SetPriority(site,Urgency.Normal);
            game.AdvanceUntil(1800,()=>site.Ammo>=site.Goal);
            game.AdvanceTicks(60);
            Require(site.Ammo==site.Goal && line.Delivered==site.Goal && carrier.Reserve==0 && source.Ammo+site.Ammo==stock &&
                !carrier.Leader.Walking,
                $"Supply shuttle {line.Status} at {carrier.Position} delivered {line.Delivered}/{site.Goal}");

            // Keep even the trailing riflemen outside both depots' personal issue range.
            // The truck has to reload and follow without replacing that order.
            var start=center+Vector2.up*28;
            var team=game.StageCheck(1,Role.Line,start);
            var group=SupplyChecks.EmptyGroup(game,team);
            error=game.AssignSupply(truck,source,target:group);
            Require(error==null,error);
            line=game.SupplyFor(truck);
            Require(game.AssignSupply(truck,source,source)!=null && line==game.SupplyFor(truck),
                "Rejected order replaced a working supply line");
            var goal=start+Vector2.up*20;
            Require(game.Move(group,goal),"Infantry move refused");
            bool AtHalt() => !team.Leader.TravelPending && Vector2.Distance(team.Position,goal)<3;
            Require(game.AdvanceUntil(400,()=>AtHalt()) && line.Delivered==0,
                "Squad did not reach the halt ahead of its delivery");
            // Measure the shared reserve at the halt before members draw from it.
            team.Isolated=true;
            game.AdvanceUntil(1200,()=>team.Reserve>=team.Capacity);
            team.Isolated=false;
            Require(line.Delivered==team.Capacity && team.Reserve==team.Capacity &&
                source.Ammo+site.Ammo+carrier.Reserve+team.Reserve==stock && group.Destination==goal &&
                Vector2.Distance(team.Position,carrier.Position)<=15,
                $"Supply attachment {line.Status} delivered {line.Delivered}/{team.Capacity}");
            Require(game.Move(truck,center+Vector2.right*25) && game.SupplyFor(truck)==null,
                "Manual move did not detach the truck");
            game.Distribute(game.Company);
            int personal=0;
            foreach (var member in team.People) personal+=member.Ammo;
            Require(personal!=0 && team.Reserve+personal==line.Delivered,
                "Riflemen did not draw their personal stores from the delivery");
            // Losing a pickup changes the next trip. Losing the destination ends the job.
            site.Target+=carrier.Capacity;
            Require(game.AssignSupply(truck,source,site)==null,"Reassignment failed");
            line=game.SupplyFor(truck);
            source.Lost=true;
            source.Capture=1;
            Require(game.AdvanceUntil(1200,()=>line.Source!=source) && game.SupplyFor(truck)==line &&
                line.Source==game.Sites[0] && line.Delivered!=0,
                "Truck lost its load or failed to switch pickup after a depot loss");
            game.SetPriority(site,Urgency.Paused);
            site.Lost=true;
            site.Capture=1;
            game.AdvanceTicks(20);
            Require(game.SupplyFor(truck)==null && !truck.Reserved,"Lost destination kept its supply line");
        }

        // Both armies' first lorry, with its squad and a full bed, by the streets to the square in the middle. Whichever yard
        // it leaves, it may come later by less than a squad on foot takes to cross the block at the edge of that square.
        public static void OpeningRace()
        {
            string slow="";
            foreach (var district in new[]{District.Foundry,District.RedSalt})
            {
                // Two players' armies: a computer's commander brings support of his own, and his column may park differently.
                var game=new Skirmish(Vale.Load(district),new MatchRules(BattleMode.TownControl,versus:true),17);
                var map=game.Map;
                Town square=null;
                foreach (var town in game.Towns)
                    if (square==null || (town.Center-map.Size.Center).sqrMagnitude<(square.Center-map.Size.Center).sqrMagnitude) square=town;
                int area=0;
                for (int x=-Town.SearchRadius;x<Town.SearchRadius;x++)
                    for (int y=-Town.SearchRadius;y<Town.SearchRadius;y++)
                        if (square.Contains(square.Center+new Vector2(x+.5f,y+.5f))) ++area;
                float allowed=Mathf.Sqrt((float)area/Town.BlockCount)/Profile.Roster[(int)Role.Line].Speed;

                float Arrival(int side,Faction army)
                {
                    var yard=game.Desk(side).Units.Find(g=>g.Role==Role.Hauler).Position;
                    var team=new Section(0,1,Profile.Roster[(int)Role.Hauler],"Truck",yard,-1,map,4,faction:army);
                    var riders=new Section(1,1,Profile.Roster[(int)Role.Line],"Riders",yard,-1,map,4,faction:army);
                    foreach (var p in riders.People) p.SeatPassenger(team,p.Slot,1);
                    team.Reserve=team.Capacity;
                    var truck=team.Leader;
                    truck.Facing=(map.Size.Center-yard).normalized;
                    truck.Driver=new RoadUser(truck);
                    Require(truck.Accept(map,square.Center,1),$"{district}: no street for {army} from {yard} to {square.Name}");
                    for (int tick=1;truck.Walking && tick<=300*Production.TicksPerSecond;tick++)
                    {
                        map.Routes.NewTick();
                        truck.Previous=truck.Position;
                        truck.Driver.Begin(truck.Position,truck.Facing,true,truck.RoadTarget,1);
                        truck.Step(map,tick);
                        if (square.Contains(truck.Position)) return tick*Skirmish.Step;
                    }
                    throw new InvalidOperationException($"{district}: {army} from {yard} stopped at {truck.Position}");
                }

                foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
                {
                    float one=Arrival(-1,army), other=Arrival(1,army);
                    Debug.Log($"RACE {district} {army}: {one:F1} and {other:F1} s to {square.Name}, {allowed:F1} s apart allowed");
                    if (Mathf.Abs(one-other)>=allowed) slow+=$"{district} {army} {one:F1} against {other:F1} s, allowed {allowed:F1}. ";
                }
            }
            Require(slow.Length==0,"One yard is too far behind on the way to the square: "+slow);
        }

        enum Encounter { Committed, Approaching, Oncoming, Freight, Parked }

        public static void MixedTraffic()
        {
            string failures="";
            foreach (Encounter kind in Enum.GetValues(typeof(Encounter))) failures+=MixedLane(kind);
            Require(failures.Length==0,failures);
            BlockedFaces();
            LocalTrafficChecks.Run();
        }

        // A pivot by a wall can leave the walker just under a rear corner
        // with neither perpendicular exit open (seen in the long soak).
        static void BlockedFaces()
        {
            var game=new Skirmish(CheckTerrain.Open());
            var at=new Vector2(185.5f,40.5f);
            var nav=game.Map.Routes;
            nav.Block(at+new Vector2(-3,0),.51f,Travel.Foot);
            nav.Block(at+new Vector2(-2,1),.51f,Travel.Foot);
            var driver=game.StageCheck(1,Role.Warden,at).Leader;
            var foot=game.StageCheck(1,Role.Line,at+Vector2.up*20).Leader;
            foot.Position=foot.Previous=at+new Vector2(-2.25f,.47f);
            Require(driver.Accept(game.Map,at+Vector2.right*12,1) && foot.Accept(game.Map,at+Vector2.up*6,1),
                "Blocked corner routes refused");
            for (int i=0;i<200 && (foot.Walking || driver.Walking);i++)
            {
                game.Tick();
                Require((foot.Position-foot.Previous).sqrMagnitude<=.09f &&
                    nav.OpenSegment(foot.Previous,foot.Position,Travel.Foot),"Walker jumped through the blocked corner");
                Require(driver.Position==at || !driver.Driver.Contains(foot.Previous),"Driver moved before the walker cleared");
            }
            Require((driver.Position-driver.Goal).sqrMagnitude<=.25f && (foot.Position-foot.Goal).sqrMagnitude<=.25f,
                $"Blocked corner: {driver.Position}, {foot.Position}");
        }

        static string MixedLane(Encounter kind)
        {
            var game=new Skirmish(CheckTerrain.OpenRoad());
            var center=new Vector2(185.5f,40.5f);
            var road=Vector2.right;
            var nav=game.Map.Routes;
            bool parked=kind==Encounter.Parked, crossing=kind is Encounter.Committed or Encounter.Approaching;
            if (kind==Encounter.Oncoming)
                for (int x=-18;x<=18;x++) nav.Block(center+new Vector2(x,1),.51f,Travel.Foot);
            Site site=null;
            Person car;
            var end=center+road*30;
            if (kind==Encounter.Freight) (car,site)=game.Carry(end+road*20,center+new Vector2(-33,5.5f),"Mixed lane");
            else
            {
                car=game.StageCheck(1,Role.AFV,parked ? center : center-road*30).Leader;
                Require(parked || car.Accept(game.Map,end,1),"Lane refused");
            }
            Vector2 Motor() => car.Position;
            float Speed() => car.Velocity.magnitude;
            // Two seconds for a walker to step out of the lane.
            float Lead() => site!=null ? 2.07f*Mathf.Max(5,Speed()) : kind==Encounter.Approaching ? 12.5f : 14;
            while (game.Ticks<300 && Motor().x<center.x-Lead()) game.Tick();
            Require(parked || Motor().x>=center.x-Lead() && Speed()>=5,
                $"{kind}: failed rolling start at {Motor()}");

            // Introduce the walkers only once the driver is up to speed.
            // Keep the spare member well away from the lane in solo checks.
            var pair=game.StageCheck(1,Role.Sniper,center+Vector2.up*20).People;
            int count=kind==Encounter.Committed || parked ? 2 : 1;
            var goals=new Vector2[count];
            var direction=crossing ? Vector2.up : kind==Encounter.Oncoming ? -road : road;
            var start=kind switch {
                Encounter.Committed => new Vector2(0,-1.8f),
                Encounter.Approaching => new Vector2(0,-4.2f),
                Encounter.Oncoming => new Vector2(5,.12f),
                Encounter.Parked => new Vector2(-6,0),
                _ => Vector2.zero
            };
            for (int i=0;i<count;i++)
            {
                var p=pair[i];
                var row=(parked ? Vector2.up : road)*(i*(parked ? 1.1f : 2.6f));
                p.Position=p.Previous=center+start+row;
                p.Facing=direction;
                goals[i]=center+direction*(crossing ? 10 : 17)+row;
                Require(p.Accept(game.Map,goals[i],1),"Walk refused");
            }
            var half=Routes.WreckSize(car.Team);
            bool passed=false;
            int stops=0,backsteps=0,wait=0,done=0,arrived=0;
            float lift=0,clearance=100,shoulder=0,entry=0,early=0,brake=0,front=100;
            for (int t=1;t<=500;t++)
            {
                var before=Motor();
                float speed=Speed();
                game.Tick();
                var at=Motor();
                if (!parked && before.x<center.x+5)
                {
                    if (at.x-before.x<.01f) ++stops;
                    brake=Mathf.Max(brake,(speed-Speed())/Skirmish.Step);
                    if (lift==0 && brake>.1f) lift=center.x-before.x;
                }
                bool complete=true;
                for (int i=0;i<count;i++)
                {
                    var p=pair[i];
                    var step=p.Position-p.Previous;
                    Require(nav.OpenSegment(p.Previous,p.Position,Travel.Foot) && step.sqrMagnitude<=.36f,
                        $"{kind}: invalid step {p.Previous} -> {p.Position}");
                    var gap=p.Position-at;
                    if (Vector2.Dot(step,direction)<-.001f) ++backsteps;
                    // The cab comes abreast a second time while backing into
                    // its bay. Only the first pass tells us which side was yielded.
                    if (site!=null && gap.x < -half.x) passed=true;
                    if (!passed && gap.x>7) early=gap.y;
                    if (!passed && Mathf.Abs(gap.x)<half.x && Mathf.Abs(gap.y)>Mathf.Abs(shoulder)) shoulder=gap.y;
                    if (crossing && entry==0 && gap.y>=-1.55f) entry=gap.x;
                    if (crossing && Mathf.Abs(gap.y)<=1.55f) front=Mathf.Min(front,gap.x);
                    if (crossing && gap.y<-1.55f && step.sqrMagnitude<.0001f && t>2) ++wait;
                    // Clearance must still hold throughout the turn and reverse.
                    var face=car.Facing;
                    clearance=Mathf.Min(clearance,Mathf.Max(Mathf.Abs(Vector2.Dot(gap,face))-half.x,
                        Mathf.Abs(Vector2.Dot(gap,Vector2.Perpendicular(face)))-half.y));
                    complete &= !p.Walking && !p.Stalled && !p.Short && p.Goal==goals[i] && (p.Position-goals[i]).sqrMagnitude<.25f;
                }
                if (!complete) done=0;
                else if (done==0) done=t;
                if (arrived==0 && (parked || (site!=null ? car.Brought(site) :
                    !car.Walking && (car.Position-end).sqrMagnitude<.25f))) arrived=t;
                if (complete && arrived>0) break;
            }
            string detail=crossing ? $"entry {entry:F2}, front {front:F2}, waited {wait}" :
                $"shoulder {shoulder:F2} (at 7 m: {early:F2})";
            string report=$"Mixed {kind}: lift {lift:F2}, brake {brake:F1}, stopped {stops}, backsteps {backsteps}, "+
                $"gap {clearance:F2}, {detail}, foot {done}, motor {arrived}";
            Debug.Log(report);
            bool coordinated=kind switch {
                Encounter.Committed => lift>10 && brake<5 && front>4 && front<entry && wait==0,
                Encounter.Approaching => entry<-4.8f && wait>=5 && brake<.1f,
                Encounter.Oncoming => early<-1.5f && shoulder<-2,
                Encounter.Freight => Mathf.Abs(early)>1.5f && shoulder*early>0 && car.Brought(site),
                _ => true
            };
            if (!coordinated || clearance<.25f || stops!=0 || backsteps!=0 || done==0 || arrived==0)
                return report+"\n";
            return "";
        }

        static void WreckPivot(bool rear=false,bool overlap=false)
        {
            var game=new Skirmish(CheckTerrain.Open());
            var at=new Vector2(185.5f,40.5f);
            var driver=game.StageCheck(1,rear?Role.Tank:Role.IFV,at).Leader;
            driver.Facing=overlap ? new Vector2(.61f,.79f).normalized : rear ? new Vector2(.93f,-.36f).normalized : Vector2.right;
            var goal=at+(overlap ? new Vector2(1,24) : rear ? new Vector2(19,20) : Vector2.left*18);
            Require(driver.Accept(game.Map,goal,1),"Pivot route refused");
            // Room to stand, but not to pivot. Rear obstruction from the long battle.
            float gap=Routes.WreckSize(Role.IFV).x+Routes.WreckSize(Role.Hauler).y+.1f;
            var offset=overlap ? new Vector2(.67f,-5.55f) : rear ? new Vector2(-2.61f,-3.64f) : Vector2.right*gap;
            var wreck=game.StageCheck(1,rear && !overlap ? Role.Ambulance : Role.Hauler,at+offset).Leader;
            wreck.Facing=overlap ? new Vector2(-.47f,-.88f).normalized : rear ? new Vector2(.76f,-.65f).normalized : Vector2.up;
            wreck.Wound(false,game.Ticks);
            float Separation() => Routes.Gap(Routes.WreckSize(driver.Team),driver.Facing,
                Routes.WreckSize(wreck.Team),wreck.Facing,driver.Position-wreck.Position);
            float initial=Separation();
            Require(!overlap || initial<0,"Missing rear overhang at wreck formation");
            bool cleared=false;
            for (int t=0;t<20*20;t++)
            {
                var start=driver.Position;
                game.Tick();
                var shift=driver.Position-start;
                cleared|=rear ? Vector2.Dot(shift,driver.Facing)>.005f : Vector2.Dot(shift,driver.Facing)<-.005f;
                float separation=Separation();
                if (separation>0) overlap=false;
                Require(shift.sqrMagnitude<=.25f && !(overlap ? separation<initial-.001f : separation<=0),
                    "Pivot jumped or clipped the wreck");
                if (cleared && !driver.Walking && (driver.Position-goal).sqrMagnitude<.25f) return;
            }
            throw new InvalidOperationException($"Blocked {driver.Team.Role} pivot at {driver.Position}, cleared {cleared}, "+
                $"initial gap {initial:F5}, gap {Separation():F5}, facing {driver.Facing}: {driver.Trace(game.Map.Routes)}");
        }

        static void WreckPass(Role? role,int angle=0)
        {
            var game=new Skirmish(CheckTerrain.OpenRoad());
            var at=new Vector2(185.5f,40.5f);
            var goal=at+Vector2.right*30;
            Person driver;
            Site site=null;
            if (role.HasValue)
            {
                driver=game.StageCheck(1,role.Value,at-Vector2.right*30).Leader;
                Require(driver.Accept(game.Map,goal,1),$"{role} lane refused");
            }
            else (driver,site)=game.Carry(goal+Vector2.right*9.5f,at-Vector2.right*40,"Wreck lane");

            // The route is already in use when the truck is lost.
            string name=role?.ToString() ?? "Delivery";
            Vector2 Position() => driver.Position;
            while (game.Ticks<300 && Position().x<at.x-21) game.Tick();
            // A delivery picks its own bay and so its own lane. The wreck stands in that lane.
            if (site!=null) at=Position()+driver.Facing*21;
            Require(Vector2.Distance(Position(),at)<=21.5f && Mathf.Abs(Position().y-at.y)<=(site!=null ? 3 : 1) && driver.Velocity.magnitude>=2,
                $"{name} failed wreck approach at {Position()}");
            var wreck=game.StageCheck(1,Role.Hauler,at).Leader;
            var axis=new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad));
            wreck.Facing=axis;
            wreck.Wound(false,game.Ticks);

            // Use the full ZBL-08 length. Keep the existing clearance test
            // 10.5 cm wider on each side than the Bradley's skirts.
            float width=role==Role.IFV ? 3.48f : 2.98f;
            float length=role==Role.IFV ? 8f : 8.54f;
            for (int t=0;t<30*20;t++)
            {
                var before=Position();
                game.Tick();
                var pos=Position();
                var facing=driver.Facing;
                float yaw=Mathf.Atan2(facing.x,facing.y)*Mathf.Rad2Deg;
                Require(!wreck.Cleared && wreck.Position==at && wreck.Facing==axis,
                    $"{name} lost its stationary wreck at tick {game.Ticks}");
                Require((pos-before).sqrMagnitude<=1 && !Footprint.Overlap(pos,yaw,width,length,at,90-angle,2.98f,8.54f,0),
                    $"{name} crossed wreck at tick {game.Ticks}: {before} -> {pos}, facing {facing}");
                if (site!=null ? driver.Brought(site) : !driver.Walking && (pos-goal).sqrMagnitude<.25f) return;
            }
            throw new InvalidOperationException($"{name} failed to finish beyond wreck at {Position()}");
        }

        static void LaneEdges()
        {
            var flat=CheckTerrain.Flat();
            var cells=new byte[flat.Size.Width*flat.Size.Height/8];
            void Pave(int row,int width) => Array.Fill(cells,(byte)255,row*flat.Size.Width/8,width*flat.Size.Width/8);
            Pave(24,12);
            Pave(58,5);
            Pave(70,6);
            flat.roads=Convert.ToBase64String(cells);
            var map=new Battlefield(flat);
            var way=new List<Vector2>();
            void Drive(Vector2 start,Vector2 end)
            {
                way.Clear();
                way.Add(end);
                map.Routes.KeepRight(map,start,way,Routes.WreckSize(Role.Hauler).y);
                Require(way[^1]==end,"lane moved the stop");
            }
            Drive(new(160,40.5f),new(208,40.5f));
            Require(way.Count==1,"a broad paved apron pulled a passing truck off its line");
            Drive(new(160,60.5f),new(208,60.5f));
            Require(way.Exists(p=>p.y<60.5f),"missed the right lane going east");
            Drive(new(208,60.5f),new(160,60.5f));
            Require(way.Exists(p=>p.y>60.5f),"missed the right lane going west");
            Drive(new(160,80.5f),new(208,80.5f));
            Require(way.Exists(p=>map.OnRoad(p)) && way.TrueForAll(p=>p.y>=71.5f),
                "missed the road with its far kerb outside lane reach, or pulled beyond reach");
        }

        // Same unmodified district and oblique lane as the replay. An
        // empty test map alone misses interactions with roadside objects.
        static void DistrictLane()
        {
            var layout=Vale.Load();
            var game=new Skirmish(layout);
            var forward=layout.Size.Mirror(layout.home)-layout.home;
            var axis=new Vector2(forward.y,-forward.x).normalized;
            var at=game.DetourSite(axis);
            var wreck=game.StageCheck(1,Role.Hauler,at).Leader;
            var truck=game.StageCheck(1,Role.Hauler,at-axis*25).Leader;
            var goal=at+axis*25;
            wreck.Facing=truck.Facing=axis;
            Require(truck.Accept(game.Map,goal,1),"District drive refused");
            float delay=CheckTerrain.TerrainDelay(game.Map.Routes,truck,truck.Position,goal);
            for (int i=0;i<(18+delay)*Production.TicksPerSecond;i++)
            {
                if (i==20) wreck.Wound(false,game.Ticks);
                game.Tick();
                Require(!Routes.Overlap(Routes.WreckSize(truck.Team),truck.Position,truck.Facing, Routes.WreckSize(wreck.Team),
                    wreck.Position,wreck.Facing),$"District lane collision at {at}");
            }
            Require(!truck.Walking && (truck.Position-goal).sqrMagnitude<.25f && wreck.Position==at,
                $"District detour {at}: {truck.Trace(game.Map.Routes)}");
        }

        // Two dead lorries, one behind the other, shut the only street. Tracks push them out of it, wheels leave them where they are.
        static void ShutStreet(Role role,float slant)
        {
            const float half=4;
            var layout=CheckTerrain.OpenRoad();
            Array.Clear(layout.levels,0,layout.levels.Length);
            var game=new Skirmish(layout);
            var nav=game.Map.Routes;
            var middle=new Vector2(185.5f,40.5f);
            for (float y=.5f;y<game.Map.Size.Height;y++)
                if (Mathf.Abs(y-middle.y)>half) nav.Block(new Vector2(middle.x,y),.6f,Travel.Wheel);
            for (int x=-24;x<=24;x++)
                foreach (int side in new[]{1,-1}) nav.Block(middle+new Vector2(x,side*(half+.5f)),.6f,Travel.Wheel);
            var team=game.StageCheck(1,role,middle-Vector2.right*50);
            var driver=team.Leader;
            driver.Facing=Vector2.right;
            var wrecks=new List<Person>();
            foreach (int side in new[]{-1,1})
            {
                var wreck=game.StageCheck(1,Role.Hauler,middle+Vector2.right*(8*side)).Leader;
                wreck.Facing=Person.Rotate(Vector2.right,-side*slant);
                wreck.Wound(false,game.Ticks,wreck.Team.Durability);
                wrecks.Add(wreck);
            }
            var lay=wrecks.ConvertAll(w=>(w.Position,w.Facing));
            var goal=middle+Vector2.right*60;
            Require(game.Move(game.Groups[team.Id],goal),$"{role} refused the shut street");
            bool past=game.AdvanceUntil(120*Production.TicksPerSecond,()=>(driver.Position-goal).magnitude<1.5f,()=>
            {
                foreach (var wreck in wrecks)
                    Require(!Routes.Overlap(driver.Driver.Half-Vector2.one*.05f,driver.Position,driver.Facing,
                        Routes.WreckSize(wreck.Team)-Vector2.one*.05f,wreck.Position,wreck.Facing),$"{role} drove through a wreck in a shut street");
            });
            Require(past==driver.Driver.Tracked,$"{role} {(past ? "got" : "never got")} through a street shut by wrecks: {driver.Trace(nav)}");
            for (int i=0;i<wrecks.Count;i++)
            {
                var wreck=wrecks[i];
                Require(past ? wreck.Position!=lay[i].Position && !nav.Hits(wreck.Position,wreck.Facing,Routes.WreckSize(wreck.Team)-Vector2.one*.05f)
                    : (wreck.Position,wreck.Facing)==lay[i],$"{role} left a wreck at {wreck.Position}");
            }
        }

        static void WreckClearance()
        {
            var game=new Skirmish(CheckTerrain.Open());
            var at=new Vector2(185.5f,40.5f);
            var wreck=game.StageCheck(1,Role.Hauler,at).Leader;
            wreck.Wound(false,game.Ticks);

            // Start in shallow contact. A wreck that stands separates
            // the hulls. Once it has been cleared away it must not push the IFV back.
            var driver=game.StageCheck(1,Role.IFV,at-Vector2.right*5).Leader;
            var start=driver.Position;
            game.Tick();
            float push=start.x-driver.Position.x;
            Require(push>0 && push<=.101f && wreck.Position==at,
                $"Wreck separation: push {push:F3} m, wreck at {wreck.Position}");
            var stopped=driver.Position;
            wreck.Scrapped=true;
            game.Tick();
            Require(driver.Position==stopped,"Cleared wreck still displaced a vehicle");
            var goal=at+Vector2.right*12;
            Require(driver.Accept(game.Map,goal,1),"Open lane refused");
            bool crossed=false;
            for (int t=0;t<300 && driver.Walking;t++)
            {
                game.Tick();
                crossed|=(driver.Position-at).sqrMagnitude<1;
            }
            Require(crossed && Vector2.Distance(driver.Position,goal)<=.5f,
                $"Vehicle blocked by a cleared wreck at {driver.Position}");
        }

        static void BlockedReverse()
        {
            var roads=new Battlefield(CheckTerrain.Open()).Routes;
            var start=new Vector2(185.5f,40.5f);
            var driver=CheckTerrain.Truck(start).Driver;
            var other=CheckTerrain.Truck(start-Vector2.right*6).Driver;
            var road=new System.Collections.Generic.List<Vector2> { start+Vector2.right*.3f,start-Vector2.right*15 };
            other.Begin(start-Vector2.right*6,Vector2.up,false,start-Vector2.right*6,1);
            for (int tick=1;tick<=45;tick++)
            {
                driver.Begin(start,Vector2.right,true,RoadUser.LaneTarget(start,road,0),1);
                driver.Meet(other,roads,tick);
            }
            Require(driver.BlockedStop(other.At) && !driver.BlockedStop(other.At+Vector2.up*10),
                "Blocked approach confused with occupied destination");
            // A building leaves less than a turning radius ahead.
            roads.Block(start+Vector2.right*WheelSteer.TruckRadius,.8f,Travel.Wheel);
            var clear=driver.DetourStart(roads,other.At,false,WheelSteer.TruckRadius);
            Require(driver.Behind==other && clear.x>start.x && roads.Cruise(start,clear,Travel.Wheel),
                $"Blocked reverse needs a clear pull-up away from the parked truck, got {clear}");
        }

        static void InterruptedPass()
        {
            var map=new Battlefield(CheckTerrain.Open());
            var center=new Vector2(185.5f,40.5f);
            var a=new Section(0,1,Role.AFV,"Relay",center-Vector2.right*6,-1,map,0).Leader;
            var b=new Section(1,1,Role.Hauler,"Freight",center+Vector2.right*6,-1,map,1).Leader;
            var relay=new RoadUser(a);
            var freight=new RoadUser(b);
            void Approach(int tick)
            {
                relay.Begin(a.Position,Vector2.right,a.Walking,a.RoadTarget,1);
                freight.Begin(b.Position,Vector2.left,b.Walking,b.RoadTarget,1);
                relay.Meet(freight,map.Routes,tick);
            }
            a.Accept(map,center+Vector2.right*20,1);
            b.Accept(map,center-Vector2.right*20,1);
            Approach(1);
            Require(freight.YieldingTo==relay,"Missing initial pull-over");
            // A blocked truck replans without reaching its turn. Reinstating
            // the same shoulder leg each time would hold the relay indefinitely.
            for (int tick=2;tick<=81;tick++) Approach(tick);
            Require(relay.Waiting,"Relay moved before the shoulder was clear");
            b.Accept(map,b.Goal,1);
            Approach(82);
            Require(freight.YieldingTo==null && relay.YieldingTo==freight && freight.Pace==0,
                "Blocked pull-over renewed instead of exchanging priority");

            // Freight turns onto another road before crossing the relay's
            // shoulder. A momentary bend must not break the agreement.
            var away=center+Vector2.right*14+Vector2.up*14;
            void TurnOff(int tick,Vector2 heading)
            {
                relay.Begin(a.Position,Vector2.right,true,a.RoadTarget,1);
                freight.Begin(away,heading,true,away+heading*20,1);
                freight.Meet(relay,map.Routes,tick);
            }
            for (int t=83;t<=100;t++) TurnOff(t,Vector2.up);
            TurnOff(101,Vector2.left);
            for (int t=102;t<=121;t++) TurnOff(t,Vector2.up);
            Require(relay.YieldingTo==freight,"Transient turn broke the pass");
            TurnOff(122,Vector2.up);
            Require(relay.YieldingTo==null && !relay.Waiting && !freight.Waiting,
                "Driver still waiting after the other route diverged");
        }

        static void Crossing(Vector2 center,bool straight)
        {
            var game=new Skirmish(CheckTerrain.Crossing());
            // Force an oncoming truck to back out before it can pull aside.
            for (int x=-16;x<=16;x++)
            for (int side=-1;side<=1;side+=2)
                game.Map.Routes.Block(center+new Vector2(x,side*2),.51f,Travel.Wheel);
            (Person truck,Site site) Truck(int direction) => game.Carry(center+Vector2.right*(direction*39.5f),
                center+new Vector2(-33*direction,12),direction>0 ? "East" : "West");
            var (east,eastern)=Truck(1);
            var (west,western)=Truck(-1);
            Require(!straight || game.Map.Routes.OpenSegment(east.Position,west.Position,Travel.Wheel),
                "Passage fixture blocked by terrain");
            float closest=float.MaxValue;
            string moment="";
            bool pulledOver=false;
            // Both trucks must clear the passage within the original 45 s.
            // Keep checking their bodies through the turn, reverse and unload.
            bool AtBay(Person truck,Site site) => site.Ammo>0 || truck.Team.Supply?.Bay is Vector2 bay &&
                truck.RoadTarget==bay && Vector2.Distance(truck.Position,bay)<18;
            for (int t=0;t<65*20 && !(east.Brought(eastern) && west.Brought(western));t++)
            {
                game.Tick();
                Require(t!=45*20-1 || AtBay(east,eastern) && AtBay(west,western),$"Passage still occupied: {east.Trip()}; {west.Trip()}");
                float d=Vector2.Distance(east.Position,west.Position);
                if (d<closest)
                {
                    closest=d;
                    moment=$"t={t}, {east.Position} -> {east.RoadTarget}, {west.Position} -> {west.RoadTarget}, yielding {east.Driver.YieldingTo!=null}/{west.Driver.YieldingTo!=null}";
                }
                pulledOver|=Mathf.Abs(west.Position.y-center.y)>4 || Mathf.Abs(east.Position.y-center.y)>4;
                // Compare the oriented bodies even when a barrier separates the lanes.
                float Yaw(Vector2 axis) => Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg;
                Require(!Footprint.Overlap(east.Position,Yaw(east.Facing),2.6f,8.4f, west.Position,Yaw(west.Facing),2.6f,8.4f,
                    .05f),
                    $"Truck bodies intersect at tick {t}: {east.Position} {east.Facing} {east.Team.Supply?.Status} {east.Driver.Pace} to {east.RoadTarget} backing {east.Backing}, {west.Position} {west.Facing} {west.Team.Supply?.Status} {west.Driver.Pace} to {west.RoadTarget} backing {west.Backing}, yielding {east.Driver.YieldingTo!=null}/{west.Driver.YieldingTo!=null}");
                Require(game.Map.Routes.OpenSegment(east.Previous,east.Position,Travel.Wheel) &&
                    game.Map.Routes.OpenSegment(west.Previous,west.Position,Travel.Wheel),"Truck crossed a passage wall");
            }
            Require((!straight || pulledOver && closest>=4.5f) && east.Brought(eastern) && west.Brought(western),
                $"Passage: gap {closest:F2}, east {east.Trip()}, west {west.Trip()}; {moment}");
            Debug.Log($"Road checks passed: both delivered, minimum gap {closest:F2} m");
        }
    }
}
