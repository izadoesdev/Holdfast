using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Siltline.Editor
{
    public static class CameraChecks
    {
        const float Dt = 1f/60;
        static readonly Vector2 Middle = new Vector2(FieldSize.Standard.Width,FieldSize.Standard.Height)*.5f;

        static void GroundMesh()
        {
            var mesh=new Mesh();
            try
            {
                var relief=new Landscape.Relief();
                // A dug patch, then natural ground from one patch to a whole block.
                foreach (int patches in new[]{0,1,2,4})
                {
                    bool fine=patches==0;
                    var data=fine ? Landscape.GroundBuffer() : relief.Points;
                    int edges=Landscape.Size*(fine ? 2 : patches);
                    int side=edges+1;
                    for (int i=0;i<side*side;i++)
                    {
                        data[i].Position=new Vector3(i%side,3,i/side);
                        data[i].Normal=Vector3.up;
                        data[i].Mask=new Color32(1,2,3,4);
                    }
                    if (fine) Landscape.UploadGround(mesh,data);
                    else
                    {
                        relief.Simplify(edges);
                        Landscape.UploadSurvey(mesh,relief,edges);
                    }
                    Require(mesh.lodCount==(fine ? 1 : 2),"Only uncut ground can simplify at distance");
                    if (!fine)
                    {
                        var far=mesh.GetTriangles(0,1,true);
                        var used=new HashSet<int>(far);
                        int area=0;
                        for (int i=0;i<far.Length;i+=3)
                        {
                            int a=far[i],b=far[i+1],c=far[i+2];
                            int twice=(b/side-a/side)*(c%side-a%side)-(b%side-a%side)*(c/side-a/side);
                            Require(twice>0,"Inverted distant ground face");
                            area+=twice;
                        }
                        Require(area==2*edges*edges && far.Length<edges*edges*3,"Flat survey coverage or reduction");
                        for (int i=0;i<side;i++)
                            Require(used.Contains(i) && used.Contains(edges*side+i) && used.Contains(i*side) &&
                                used.Contains(i*side+edges),"A survey edge would split beside a trench");
                    }
                    var corner=mesh.vertices[side*side-1];
                    Require(mesh.GetIndexCount(0)==edges*edges*6 && corner==new Vector3(edges,3,edges) &&
                        mesh.bounds.size==new Vector3(edges,0,edges) && mesh.normals[0]==Vector3.up && mesh.colors32[0].g==2,
                        $"Ground upload at {edges}: {mesh.vertexCount} vertices, {mesh.GetIndexCount(0)} indices, " +
                        $"corner {corner}, normal {mesh.normals[0]}, color {mesh.colors32[0]}, bounds {mesh.bounds}");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        static void SightShortcut()
        {
            Require(FieldGame.OrderRow.Of(Action.CheckSight).Key==UnityEngine.InputSystem.Key.LeftCtrl,
                "reach is not bound to left Ctrl");
            var hold=new SightHold();
            hold.Sample(1,pressed:true,alone:true);
            Require(!hold.Ready(1.149) && hold.Ready(1.15),"sight hold delay");
            hold.Sample(1.2,pressed:false,alone:false);
            hold.Sample(1.3,pressed:false,alone:true);
            Require(!hold.Ready(2),"sight returned after a shortcut without another press");
            hold.Sample(3,pressed:true,alone:false);
            hold.Sample(3.1,pressed:false,alone:true);
            Require(!hold.Ready(4),"a chord started a sight preview");
            hold.Sample(5,pressed:true,alone:true);
            Require(hold.Ready(5.2),"fresh sight hold lost");
            hold=default;
            hold.Sample(6,pressed:false,alone:true);
            Require(!hold.Ready(7),"sight survived focus loss");
        }

        static void ArrivalSigns()
        {
            var field=new Rect(0,0,170,92);
            var sign=new Rect(52,28,46,26);
            // One slot between a panel, two signs and the order strip, off the rank grid.
            var occupied=new List<Rect> { new(0,0,63,92),new(109,0,61,92),new(63,0,46,41),new(63,67,46,25) };
            var gap=FieldHud.MoveGap(sign,field,occupied);
            Require(gap==new Rect(63,41,46,26),"Arrival missed the slot between signs");
            occupied.Add(field);
            Require(FieldHud.MoveGap(sign,field,occupied).width==0,"Arrival claimed a blocked slot");
            var hull=new HashSet<int> { occupied.Count-1 };
            Require(FieldHud.MoveGap(sign,field,occupied,hull)==gap,"Close vehicle hid the last sign slot");
            occupied.Add(gap);
            Require(FieldHud.MoveGap(sign,field,occupied,hull).width==0,"Two arrivals claimed the same slot");

            // Both ends of the height line are behind the interface, but the scout is still overhead.
            var panels=new[] { new Rect(110,0,60,34),new Rect(0,72,170,20) };
            var air=new Vector2(142,20);
            var foot=new Vector2(126,110);
            Require(FieldHud.DroneStem(field,panels,air,foot,out var tip,out var end) &&
                tip.y>panels[0].yMax && tip.y<end.y && end.y<panels[1].yMin,
                "Scout lost between the minimap and the order strip, or drawn through a panel");
            Require(!FieldHud.DroneStem(field,panels,air,air+Vector2.right*60,out _,out _),
                "A scout entirely behind the minimap left a line");
        }

        // At most window sizes a pixel is no round part of the page, so edges round. A pile of signs still ends.
        static void PiledSigns()
        {
            foreach (float scale in new[]{ 1000/1080f,1,1169/1080f,4/3f,5/3f,1964/1080f,2234/1080f })
                for (int row=-40;row<120;row++)
                {
                    var placed=new List<Rect> { new(0,row/scale,60,35),new(30,(row-20)/scale,60,35) };
                    var sign=FieldHud.Above(new Rect(10,row/scale+20,48,35),placed);
                    foreach (var other in placed)
                        Require(sign.yMax<=other.y+.01f,$"Sign {sign} covers {other} at scale {scale}");
                }
        }

        static void AirReports()
        {
            var desk=new CommandPost();
            var gunship=Profile.Roster[(int)Role.Apache];
            desk.Receive(new Sighting(1,1,"Scout",Middle,Vector2.up,gunship),1);
            desk.Receive(new Sighting(2,1,"Scout",Middle,Vector2.up,Profile.Roster[(int)Role.BlackHawk],flightHeight:Laws.LowHeight),1);
            Require(!FieldHud.GunshipReported(desk,1),"A parked gunship or flying transport lit the recruit cards");
            desk.Receive(new Sighting(3,2,"Scout",Middle,Vector2.up,gunship,flightHeight:Laws.LowHeight),2);
            Require(FieldHud.GunshipReported(desk,2) && !FieldHud.GunshipReported(desk,2+Sighting.ReportLife),
                "Recruit cards missed a gunship or kept a stale contact");
            desk.ConfirmLoss(3,3,3);
            Require(!FieldHud.GunshipReported(desk,3),"Destroyed gunship still lit the recruit cards");
        }

        static void BattleControls(FieldCamera rig,Vale layout)
        {
            var game=new Skirmish(layout);
            var root=new GameObject("Battle controls",typeof(RectTransform),typeof(CanvasRenderer));
            root.SetActive(false);
            try
            {
                var field=root.AddComponent<FieldGame>();
                field.BindCheckMatch(game,rig);
                var hud=root.AddComponent<FieldHud>();
                hud.BindSupplyCheck(field);
                var panel=new Vector2(3024,1964);
                float dpi=panel.magnitude/14.2f;
                var compact=hud.CheckReading(new Vector2(844,390),1,96);
                Require(compact.label*hud.Scale>=13-.01f && compact.order*hud.Scale>=16-.01f,
                    "Compact window shrank the text twice");
                foreach (float factor in new[]{.8f,1f,1.2f})
                {
                    var (label,order)=hud.CheckReading(panel,factor,dpi);
                    Require(label<=17 && order<=21 && label*hud.Scale>=33*factor-.01f && order*hud.Scale>=42*factor-.01f,
                        "Dense display lost the reading size or grew letters beyond the controls");
                    Require(hud.CheckAlertLine()*hud.Scale>=42*factor-.01f,"Warnings are drawn smaller than the size for orders");
                    var window=hud.CheckReading(new Vector2(1440,900),factor,dpi);
                    Require(window.label<=17 && window.order<=21,"Window text overlapped the squad or orders");
                }
                Require(hud.CheckCornerTargets(),"Displaced map symbols or empty ground took the wrong click");
                hud.Pointing(false,false,0);
                Require(!hud.FieldHelpReady(1),"Parked pointer opened field help");
                hud.Pointing(true,false,1);
                Require(!hud.FieldHelpReady(1) && hud.FieldHelpReady(1+FieldHud.HelpDelay),"Field help ignored deliberate pointing");
                hud.Pointing(false,true,2);
                hud.Pointing(false,false,3);
                Require(!hud.FieldHelpReady(4),"Camera movement opened help without a fresh pointer move");
                var site=new Assignment { Type=Works.Trench,Side=game.Viewer };
                string waiting=hud.WorkLabel(site);
                site.Done=.45f;
                Require(hud.WorkLabel(site).Contains(waiting) && hud.WorkLabel(site,100).Contains("45%"),
                    "Unattended site lost the crew status or the share on a narrow card");
                site.Contested=true;
                Require(hud.WorkLabel(site).Contains("Contested") && hud.WorkLabel(site).Contains("45%") && hud.WorkLabel(site,100).Contains("45%"),
                    "A contested site hid how far it had got");
                site.Contested=false;
                site.Done=.9999f;
                Require(hud.WorkLabel(site,100).Contains("99%"),"An unfinished trench looks complete");
                site.Done=0;
                Require(hud.WorkLabel(site)==waiting,"An untouched site reads as interrupted");
                var hull=game.StageCheck(1,Role.IFV,game.Map.Yard);
                var unit=game.Groups[hull.Id];
                field.Selection.Add(unit);
                Require(FieldGame.OrderRow.Of(Action.DigIn).Blocked(field,0)!=null,"A carrier was offered trench work");
                var mortar=new Group(1,"Mortar",Role.Mortar,-1,1);
                field.Selection.Add(mortar);
                Require(FieldGame.MissionCrew(mortar),"Selected mortar missed the fire mission");
                mortar.LostAt=game.Ticks;
                Require(!FieldGame.MissionCrew(mortar) && field.Selection.Contains(mortar),"Loss card took a fire mission");
                field.Selection.Remove(mortar);
                var left=VehicleMount.MissileL;
                var right=VehicleMount.MissileR;
                foreach (int width in new[]{160,320})
                {
                    int free=hud.CheckWeaponRack(width);
                    Vector2 Button(VehicleMount gun) => hud.ControlCenter(Action.ToggleWeapon,(int)gun);
                    var a=Button(left);
                    var b=Button(right);
                    Require(hud.Hit(a,out _)==(Action.ToggleWeapon,(int)left) &&
                        hud.Hit(b,out _)==(Action.ToggleWeapon,(int)right),"Missile rails share a control");
                    var toggle=BattleOrder.ToggleWeapon(unit,left);
                    Require(toggle.Apply(game).HoldingFire && !game.WeaponHeld(unit,right) &&
                        hud.CheckWeaponRack(width)>free && Button(left)==a,"Held weapon lost its mark or moved its control");
                    Require(toggle.Apply(game).Ok && !game.WeaponHeld(unit,left) && hud.CheckWeaponRack(width)==free,
                        "Freeing a weapon left the held mark");
                    field.Selection.Clear();
                    Require(hud.Hit(a,out _).action==Action.Block,"Stale weapon control survived deselection");
                    field.Selection.Add(unit);
                }
                void Report(int tick) => game.Headquarters.Receive(new RollCall(hull,tick),tick);
                Report(1);
                var clean=hud.CheckVehicleMarks();
                var frame=hud.hits.Single(hit=>hit.action==Action.Frame).rect;
                var strip=hud.CheckStrip;
                Require(frame.yMin>=strip.yMin && frame.yMax<=strip.yMax && frame.xMin>=strip.xMin && frame.xMax<=strip.xMax,"Vehicle portrait took clicks above its strip");
                hull.Leader.Crew.Drive=HullPart.LeftTrack;
                Require(hud.CheckVehicleMarks()==clean,"Unreported hit leaked into the HUD");
                Report(2);
                var track=hud.CheckVehicleMarks();
                Require(track.fault=="Left track broken" && track.badge=="damage" && clean.badge!="damage" && track.portrait>clean.portrait,
                    "Track damage missing from the badge or portrait");
                hull.Leader.Crew.Wound(1);
                Report(3);
                var both=hud.CheckVehicleMarks();
                Require(both.badge=="damage" && both.fault=="Left track broken · Gunner hurt" && both.portrait>track.portrait,"Gunner wound displaced track damage");
                hull.Leader.Crew.Treat();
                Report(4);
                Require(hud.CheckVehicleMarks()==("Gunner hurt",track.portrait,"wounded"),"Track repair hid the wounded gunner");
                hull.Leader.Crew.Treat();
                Report(5);
                Require(hud.CheckVehicleMarks()==clean,"Repair left stale vehicle marks");
                hull.Leader.Reaction.Doing=Reaction.AvoidingLauncher;
                Require(FieldHud.CrewAction(unit)==null,"The card revealed an unreported launcher");
                Report(6);
                Require(FieldHud.CrewAction(unit)=="Evading a launcher","Crew reaction missing from the vehicle card");
                hull.Leader.Reaction.Doing=Reaction.None;
                Report(7);
                Require(FieldHud.CrewAction(unit)==null,"A returned crew still appeared to be evading");
                field.Selection.Clear();

                void ReportNews(DeskUpdate kind,int serial)
                {
                    var item=new Dispatch(10,kind,kind.ToString(),true,serial,game.Map.Size.Center,10);
                    hud.warnings.Add((item,null,"alarm",item.Text));
                }
                ReportNews(DeskUpdate.Incoming,1);
                ReportNews(DeskUpdate.EnemyInfantry,2);
                ReportNews(DeskUpdate.Contested,3);
                ReportNews(DeskUpdate.EnemyAircraft,4);
                ReportNews(DeskUpdate.UnderFire,5);
                ReportNews(DeskUpdate.TownLost,FieldHud.FlagSerial(0));
                hud.OrderWarnings();
                Require(hud.Alert(0,0,0,out int top).Kind==DeskUpdate.Incoming &&
                    hud.Alert(0,top,top,out _).Kind==DeskUpdate.TownLost,"Routine reports displaced incoming fire or a lost town");
                Require(hud.Alert(0,FieldHud.FlagSerial(0),top,out _).Kind==DeskUpdate.EnemyAircraft,
                    "Routine fire hid the helicopter warning");
                hud.warnings.Clear();
                hud.OrderWarnings();
                var sighted=Middle+Vector2.right*80;
                game.OwnDesk.LogAt(10,DeskUpdate.EnemyAircraft,"Enemy helicopter",true,sighted,unit:unit.Id);
                int air=game.OwnDesk.Log[0].Serial;
                game.OwnDesk.LogAt(11,DeskUpdate.EnemyVehicle,"Enemy vehicle",true,Middle,unit:unit.Id);
                Require(hud.Alert(air,0,0,out _).Position==sighted,"Helicopter click followed the next report");

                var house=game.Structures.Where(b=>b.RoofAccess && b.Capacity>=4)
                    .OrderBy(b=>(b.Center-Middle).sqrMagnitude).First();
                var teams=new[]{game.StageCheck(1,Role.Sniper,house.Door),game.StageCheck(1,Role.Sniper,house.Door)};
                foreach (var team in teams)
                {
                    team.Garrison=house;
                    foreach (var p in team.People)
                    {
                        p.TravelWith(house.Center,house.RopeDrop.nose);
                        Require(p.LandOnRoof(game.Map,1,house),"Could not stage the roof occupants");
                        team.LocalReports[p.Slot]=new PersonReport(p,1);
                    }
                    game.Headquarters.Receive(new RollCall(team,1),1);
                }
                rig.FromDistrict(house.Center,22,null);
                Require(hud.CheckHouseSigns(house)==(2,0),"Close view merged squad signs");
                rig.FromDistrict(house.Center,FieldCamera.Opening,null);
                Require(hud.CheckHouseSigns(house)==(0,1) && hud.ReportedRoom(house)?.free==house.Capacity-teams.Sum(t=>t.People.Length),
                    "Distant house lost occupants or kept individual signs");
                var badge=hud.ControlCenter(Action.Structure,house.Id);
                Require(hud.CheckLessonSign(teams[0].Id)==(Action.Structure,house.Id),"A lesson can't find a squad inside a house");
                Require(hud.CheckHouseSigns(house,badge)==(0,4),"Hover did not open the two-squad roll");
                foreach (var team in teams)
                {
                    Require(hud.Hit(hud.ControlCenter(Action.Unit,team.Id),out _)==(Action.Unit,team.Id),
                        "House row selected the wrong squad");
                    Require(hud.CheckLessonSign(team.Id)==(Action.Unit,team.Id),"A lesson misses its squad in the open house roll");
                }
                Require(hud.CheckHouseSigns(house)==(0,1),"Leaving the roof left stale squad controls");
                Require(hud.CheckReservations(out int taken,out int cells) && cells>1 && taken<=cells,
                    $"Signs lie over each other, or one large place took {taken} cells on a screen of {cells}");
                foreach (var hiding in game.Structures.Take(40))
                {
                    float before=rig.Bearing;
                    // From the door the house itself hides him on some bearings. The view is in shares of the screen.
                    rig.Visit(hiding.Door,new Rect(0,0,1,1),hud,0);
                    RunFrames(rig,120);
                    Require(Mathf.Abs(Mathf.DeltaAngle(before,rig.Bearing))<=90.5f,"A radio call swung the view past a quarter turn");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void Run()
        {
            SightShortcut();
            LowAir();
            ArrivalSigns();
            PiledSigns();
            AirReports();
            GroundMesh();
            var map = new Battlefield(Vale.Load());
            var fog = RenderSettings.fog;
            var color = RenderSettings.fogColor;
            var mode = RenderSettings.fogMode;
            float start = RenderSettings.fogStartDistance, end = RenderSettings.fogEndDistance;
            var lens = new GameObject("Camera stability check").AddComponent<Camera>();
            var target = new RenderTexture(1280,800,0);
            FieldCamera active=null;
            try
            {
                lens.enabled = false;
                lens.targetTexture = target;
                lens.aspect = 1.6f;
                FieldCamera Rig(int side=1) => active=new FieldCamera(lens,map,side);
                BattleControls(Rig(),map.Layout);
                foreach (var building in map.Structures)
                {
                    var corner=building.ToWorld(building.Half+Vector2.one*.49f);
                    Require(building.Contains(corner,.5f) && map.ShotCandidates(corner,corner).Contains(building),
                        $"{map.Layout.Name} lost a garrison report by the corner of {building.Name}");
                }
                var rig=Rig();
                var home=map.Layout.home;
                var enemy=map.Size.Mirror(home);
                void CheckOpening()
                {
                    var own=lens.WorldToViewportPoint(home.World(map.Elevation(home)));
                    var rival=lens.WorldToViewportPoint(enemy.World(map.Elevation(enemy)));
                    Require(own.x>0 && own.x<1 && own.y>0 && own.y<1 &&
                        Mathf.Abs(own.x-rival.x)<.001f && rival.y>own.y,
                        map.Layout.Name+" should open over the home base looking toward its opponent");
                    var ray=rig.ViewRay(new Vector2(.5f,0));
                    var bottom=ray.GetPoint((rig.Pivot-ray.origin.y)/ray.direction.y);
                    var ahead=lens.WorldToViewportPoint(bottom+rig.North.World(0)*ControlHistory.YardReach);
                    Require(Mathf.Abs(ahead.y-1)<.001f,"opening view should span one yard reach on level ground");
                }
                CheckOpening();
                rig.CampShot(Camp.Of(map),1);
                rig.EndCampShot();
                Require(rig.OnField && !lens.orthographic,"The title's lens stayed on for the battle");
                RunFrames(rig,60);
                CheckOpening();
                FieldChecks.All(
                    ()=>Approach(rig),()=>Canopy(rig,map.Layout),()=>Lands(District.Foundry),()=>Lands(District.RedSalt),()=>Pitches(District.Fallujah),
                    ()=>Relief(Rig(1),map,Crest()),()=>Relief(Rig(-1),map,Crest()),
                    ()=>ZoomTransitions(Rig()),()=>ReaperOrbit(Rig()),()=>Impact(Rig()),()=>Motion(Rig()),()=>Response(Rig()),
                    ()=>Momentum(Rig()),()=>Commands(Rig()),()=>Drag(Rig()),()=>StaticView(Rig(),map),()=>Atmosphere(lens));
                void Lands(District district)
                {
                    var field=new Battlefield(Vale.Load(district));
                    Apron(field);
                    Arrivals(field);
                    Camps(new FieldCamera(lens,field),field);
                }
                void Pitches(District district)
                {
                    var field=new Battlefield(Vale.Load(district));
                    Camps(new FieldCamera(lens,field),field);
                }
                // No nearer ground can hide the highest point of the survey.
                Vector3 Crest()
                {
                    var crest=Vector3.negativeInfinity;
                    for (int z=0;z<=map.Size.Height;z++)
                    for (int x=0;x<=map.Size.Width;x++)
                    {
                        var at=new Vector2(x,z);
                        float height=map.Elevation(at);
                        if (height>crest.y) crest=at.World(height);
                    }
                    return crest;
                }
                Debug.Log("Camera stability checks passed");
            }
            finally
            {
                active?.Detach();
                lens.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(lens.gameObject);
                RenderSettings.fog = fog;
                RenderSettings.fogColor = color;
                RenderSettings.fogMode = mode;
                RenderSettings.fogStartDistance = start;
                RenderSettings.fogEndDistance = end;
            }
        }

        // Every camp stands on open ground, where the menus leave it in sight, and nobody stands in the way of
        // any army's own vehicles.
        static void Camps(FieldCamera rig,Battlefield map)
        {
            // The choice of a battle is wider than the title's menu and lies along the bottom, too: above it, the men from their knees up.
            for (int visit=0;visit<2;visit++) Look(Camp.Of(map,visit),$"camp {visit+1}",.5f);
            // The report's strip leaves the whole men in sight.
            for (int town=0;town<map.Layout.towns.Length;town++)
            {
                var places=Camp.In(map,town).ToArray();
                for (int i=0;i<places.Length;i++)
                {
                    string name=$"{map.Layout.towns[town].name}, camp {i+1}";
                    Require(places[i].Blocked(map)==0,$"{map.Layout.Name}, {name}: taken before anybody fought there");
                    Require(places[i].Blocked(map,new Assignment { Type=Works.Depot, Start=places[i].At(new(0,6)) })>0,
                        $"{map.Layout.Name}, {name}: nobody notices a building site there");
                    Look(places[i],name,0);
                }
            }
            rig.EndCampShot();

            void Look(Camp camp,string name,float from)
            {
                rig.CampShot(camp,1);
                // No tree, stack or house between the lens and the men, the tank or the carrier.
                foreach (var place in camp.Squad.Append(camp.Tank).Append(camp.Carrier))
                    for (float d=1,far=((Vector2)place).magnitude;d<far;d+=.25f)
                    {
                        var at=camp.At(place*(d/far));
                        Require(map.Routes.Free(at,Travel.Foot),$"{map.Layout.Name}, {name}: something at {at} hides what stands at {place}");
                    }
                foreach (var man in camp.Squad) Stands(camp.At(man),from,.58f,from>0 ? .3f : .235f,Travel.Foot);
                foreach (var army in new[]{ Faction.Union,Faction.Frontier,Faction.FreeTowns,Faction.China })
                    foreach (var (role,corner) in new[]{ (Role.Tank,camp.Tank),(Role.IFV,camp.Carrier),(Camp.Escort(army),camp.Support) })
                    {
                        string model=Profile.Roster[(int)role].ModelFor(army);
                        var hull=new FieldView.VehicleLayout(Resources.Load<GameObject>("Field/Models/"+model).transform,model).Hull;
                        var middle=camp.Middle(corner,hull);
                        Stands(middle,1,.68f,0,Travel.Wheel);
                        foreach (var man in camp.Squad)
                        {
                            const float room=.4f;
                            var away=camp.At(man)-middle;
                            float ahead=Vector2.Dot(away,camp.Toward(corner.z)), aside=Vector2.Dot(away,camp.Toward(corner.z+90));
                            Require(ahead>room-hull.min.z || ahead<-room-hull.max.z || Mathf.Abs(aside)>room+hull.extents.x,
                                $"{map.Layout.Name}, {name}: a man at {man} stands in {model}");
                        }
                    }
                void Stands(Vector2 at,float up,float right,float bottom,Travel how)
                {
                    var seen=rig.Lens.WorldToViewportPoint(at.World(map.Natural(at)+up));
                    Require(map.Routes.Free(at,how) && seen.z>0 && seen.x>0 && seen.x<right && seen.y>bottom && seen.y<1,
                        $"{map.Layout.Name}, {name}: something stands at {at}, or the menu lies over it, at {seen} in the picture");
                }
            }
        }

        static void ZoomTransitions(FieldCamera rig)
        {
            var levels=new FieldView.ZoomLevels();
            var lens=rig.Lens;
            int original=lens.cullingMask;
            const int count=8,all=(1<<count)-1;
            int Frame(float size,float tick=1,bool survey=false,bool air=false)
            {
                // The survey has one depth. Exercise the exact cutoffs and return
                // margins there, then both ends of the field frustum below.
                rig.SurveyShot(Middle,2*size);
                levels.Apply(lens,tick,air,survey);
                return lens.cullingMask;
            }
            int Squads()
            {
                int mask=0;
                for (int i=0;i<count;i++) if (levels.Overview(i,Middle.World(rig.Pivot))) mask|=1<<i;
                return mask;
            }

            // Reverse small trackpad steps while paused, then cross back fully.
            int close=Frame(14);
            Require(Frame(14.8f)==close && levels.FineBlend(7)==1,"fine pose changed before the skin transition");
            int far=Frame(15);
            lens.cullingMask=original;
            Require(close!=far && Frame(14.8f)==far && levels.FineBlend(7)==1 &&
                Frame(14.4f)==close && levels.FineBlend(7)==1,
                "uniform changed twice at a shallow zoom reversal, or its fine pose with it");
            Require(Frame(23.8f)==far && levels.FineBlend(7)==0 && Frame(23.4f)==far && levels.FineBlend(7)>0,
                "fine pose held on from afar");
            int wide=Frame(32);
            Require(wide!=far && Frame(31.8f)==wide && !levels.Detail &&
                Frame(31.4f)==far && levels.Detail,
                "detail layer flickered during zoom");

            Frame(44.5f);
            int split=Squads();
            Require(split!=0 && split!=all,"all squads switched to overview together");
            Frame(44.3f);
            Require(Squads()==split,"squads flickered on a small zoom reversal");
            Frame(45);
            Frame(44.75f);
            Require(Squads()==all,"animated squads returned before leaving the margin");
            Frame(44.5f,tick:.5f);
            Require(Squads()==split,"rewind inherited overview detail");
            Frame(43.4f);
            Require(Squads()==0,"a squad stayed in overview after zooming in");

            Frame(32);
            Require(Frame(31.8f,survey:true)==far,"survey inherited the field cutoff");
            Frame(32,survey:true);
            Require(Frame(31.8f,survey:true,air:true)==far,"Air View inherited the survey cutoff");
            Frame(32);
            rig.SurveyShot(Vector2.zero,63.6f);
            levels.Apply(lens,1,false,false);
            Require(lens.cullingMask==far,"map jump inherited detail from the previous location");
            rig.EndSurveyShot();
            rig.Frame(Middle,63.6f);
            Require(rig.OnField && !lens.orthographic,"survey did not give the field its lens back");
            levels.Apply(lens,1,false,false);
            var eye=lens.transform.position;
            var depth=lens.transform.forward/Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad);
            Require(!levels.Overview(0,eye+depth*10) && levels.Overview(0,eye+depth*50),
                "A distant and a nearby soldier had the same detail under the ground lens");
            Require(levels.Close && levels.RadiusAt(eye+depth*50)>levels.RadiusAt(eye+depth*10),
                "near edge lost detail when the middle crossed the cutoff");
            // The finer skin goes sooner than the other close detail. The same edge decides.
            rig.Frame(Middle,39.8f);
            levels.Apply(lens,1,false,false);
            Require(levels.Person && levels.RadiusAt(Middle.World(rig.Pivot))>15,
                "near edge lost the finer skin when the middle crossed the cutoff");
            // On the actual field reverse the wheel across the near-edge cutoff.
            // Find it by projecting the bottom pixel, independent of NearSize.
            int Field(float radius)
            {
                float low=FieldCamera.Closest,high=FieldCamera.DistrictSpan;
                for (int i=0;i<16;i++)
                {
                    float span=(low+high)*.5f;
                    rig.Frame(Middle,span);
                    var ray=rig.ViewRay(new Vector2(.5f,0));
                    var at=ray.GetPoint((rig.Pivot-ray.origin.y)/ray.direction.y);
                    if (lens.WorldToViewportPoint(at+lens.transform.right*(radius*lens.aspect)).x>1) low=span;
                    else high=span;
                }
                levels.Apply(lens,1,false,false);
                return lens.cullingMask;
            }
            Require(Field(14)==close && Field(15.1f)==far && Field(14.8f)==far && Field(14.4f)==close &&
                Field(23)==far && levels.Close && Field(24.1f)==far && !levels.Close && Field(23.8f)==far && !levels.Close &&
                Field(23.4f)==far && levels.Close &&
                Field(32.1f)==wide && Field(31.8f)==wide && Field(31.4f)==far,
                "field detail flickered on the near edge");
            lens.cullingMask=original;

            // Both far corners must still receive sunlight shadows after
            // crossing the old 76 m cutoff, including a zoom reversal.
            foreach (float span in new[]{10f,18f,20f,30f,42f,75.78f,77.2f,80f,84f,75.78f,42f})
            {
                rig.Frame(Middle,span);
                levels.Apply(lens,1,false,false);
                Require(levels.ThroughWindows,$"field view lost the rooms behind the glass at {span} m");
                foreach (float x in new[]{0f,1f})
                {
                    var ray=lens.ViewportPointToRay(new Vector3(x,1,0));
                    var ground=ray.GetPoint((rig.Pivot-ray.origin.y)/ray.direction.y);
                    float reach=VideoSettings.FieldShadows(lens,Preferences.FieldShadowRange);
                    Require(Vector3.Distance(ground,lens.transform.position)<reach*(1-UniversalRenderPipeline.asset.cascadeBorder),
                        $"shadows fade before the far corner of the picture at {span} m: reach {reach}");
                    if (x==0) Debug.Log($"CameraChecks: at {span} m shadows reach {reach:F0} m, the far corner is {Vector3.Distance(ground,lens.transform.position):F0} m off");
                }
            }
            lens.cullingMask=original;
        }

        static void Approach(FieldCamera rig)
        {
            // Project an outpost and its approach on level ground, separately
            // from the changing slopes beneath the real cursor in Relief.
            var lens=rig.Lens;
            var aspect=lens.aspect;
            float Row(float metres) => lens.WorldToViewportPoint((rig.Focus+rig.North*metres).World(rig.Pivot)).y;
            foreach (float ratio in new[]{1.6f,844f/390})
            {
                lens.aspect=ratio;
                rig.Center(Middle,true);
                var post=lens.WorldToViewportPoint(Middle.World(rig.Pivot));
                Require(Mathf.Abs(post.x-.5f)<.001f && post.y>.35f && post.y<.45f &&
                    Row(27)<.85f && Row(-20)>.08f,"field zoom cropped the approach or left no room behind the post");
                rig.ZoomOnFocus=true;
                for (int i=0;i<3;i++) rig.Steer(Dt,new CameraInput{Wheel=-1});
                Require(Row(45)<.85f && Row(-30)>.08f && rig.Focus==Middle,
                    "zooming out above a post did not open up the ground ahead");
                rig.ZoomOnFocus=false;
            }
            lens.aspect=aspect;
            rig.Center(Middle,true);
        }

        static void Canopy(FieldCamera rig,Vale layout)
        {
            rig.Overview();
            RunFrames(rig,120);
            float widest=FieldCamera.NearSize(rig.Lens);
            var seen=new HashSet<(string,string)>();
            var roots=new List<Matrix4x4>();
            foreach (var p in layout.props)
            {
                if (p.model=="Landmark" && seen.Add((p.model,p.variety)))
                    Require(new Landscape.Kind(p).Material.FindPass("ShadowCaster")>=0,
                        $"{p.variety} lost the shared scenery shadow pass");
                if (Battlefield.Shrub(p.model) && seen.Add((p.model,p.variety)))
                {
                    var bush=new Landscape.Kind(p);
                    var last=bush.Crown ? bush.Crown : bush.Far;
                    Require(bush.InRange(widest) && last && last.GetIndexCount(0)*20<bush.Mesh.GetIndexCount(0),
                        $"{p.model} needs a cheaper mesh for the overview");
                }
                if (!Battlefield.Tree(p.model) || !layout.Size.Inside(p.Point)) continue;
                roots.Add(Matrix4x4.TRS(p.Point.World(0),Quaternion.Euler(0,p.yaw,0),Vector3.one*p.size));
                if (!seen.Add((p.model,p.variety))) continue;
                var tree=new Landscape.Kind(p);
                Require(tree.Tree && tree.InRange(widest/.6f) && tree.Far && tree.Crown &&
                    tree.Material.FindPass("ShadowCaster")>=0,
                    $"{layout.Name} loses {p.model} {p.variety} in overview");
                var crown=tree.Crown;
                Require(crown.GetIndexCount(0)*3<tree.Far.GetIndexCount(0) &&
                    crown.bounds.size.x>tree.Mesh.bounds.size.x*.5f &&
                    Mathf.Abs(crown.bounds.max.y-tree.Mesh.bounds.max.y)<.7f &&
                    crown.bounds.min.y<=0 && tree.Material.enableInstancing,
                    $"{crown.name} must keep the silhouette and root on a cheaper instanced mesh");
            }
            Require(roots.Count>0 && Landscape.TreeLevel(widest/1.25f)==2,
                layout.Name+" failed to reach overview trees");
            rig.Frame(rig.Focus);
            RunFrames(rig,120);
            Require(Landscape.TreeLevel(FieldCamera.NearSize(rig.Lens))==0,"tree detail did not return at field zoom");

            // Wind changes between frames, but every root must stay in the
            // same draw at a given zoom, even in a partial final batch.
            var poses=roots.ToArray();
            var batch=new Matrix4x4[Landscape.BatchSize];
            var later=new Matrix4x4[batch.Length];
            var pending=new HashSet<Vector3>();
            var stands=new int[Landscape.Stands];
            for (int stand=0;stand<Landscape.Stands;stand++)
            for (int next=0,after=0;next<poses.Length;)
            {
                int n=Landscape.TreeBatch(poses,ref next,poses.Length,batch,stand,stand+1,.017f,0);
                Require(n==Landscape.TreeBatch(poses,ref after,poses.Length,later,stand,stand+1,.017f,7) && next==after,
                    "wind changed tree level");
                stands[stand]+=n;
                for (int i=0;i<n;i++)
                    Require(batch[i].GetColumn(3)==later[i].GetColumn(3) && pending.Add(batch[i].GetColumn(3)),
                        "zoom moved or duplicated a trunk");
            }
            Require(pending.Count==poses.Length,"a tree belongs to no stand");
            Require(Array.TrueForAll(stands,n=>n>0 && n<poses.Length/4),"whole wood changed detail at once");
            // Seen along the ground every tree takes the step of its own distance, and none ever comes back finer farther off.
            int finest=Landscape.TreeStep(poses[0],0), crowned=Landscape.TreeStep(poses[0],2);
            foreach (var pose in poses)
            {
                int last=finest;
                for (float level=0;level<=2;level+=.01f)
                {
                    int step=Landscape.TreeStep(pose,level);
                    Require(step>=last && step<=crowned && step-last<=2,"a tree jumped or turned back as it stood farther off");
                    last=step;
                }
                Require(Landscape.TreeStep(pose,0)==finest && Landscape.TreeStep(pose,1)*2==crowned && Landscape.TreeStep(pose,2)==crowned,
                    "a tree does not stand whole in its nearest, middle or farthest mesh");
            }
        }

        const float AcrossOffset=.25f;
        static void ApronProfile(Vector3[] points,int[] indices,float z,float[] heights)
        {
            // A gap or a back face must fail the height check.
            Array.Fill(heights,float.NaN);
            for (int i=0;i<indices.Length;i+=3)
            {
                var a=points[indices[i]];
                var b=points[indices[i+1]];
                var c=points[indices[i+2]];
                if ((a.z<z && b.z<z && c.z<z) || (a.z>z && b.z>z && c.z>z)) continue;
                var u=b-a;
                var v=c-a;
                float area=Vector3.Cross(u,v).y;
                if (area<=0) continue;
                int first=Mathf.Max(0,Mathf.FloorToInt(Vector3.Min(a,Vector3.Min(b,c)).x));
                float end=Mathf.Min(heights.Length,Vector3.Max(a,Vector3.Max(b,c)).x);
                for (int x=first;x<end;x++)
                {
                    var d=new Vector3(x+AcrossOffset-a.x,0,z-a.z);
                    float s=Vector3.Cross(d,v).y,t=Vector3.Cross(u,d).y;
                    if (s>=0 && t>=0 && s+t<=area) heights[x]=a.y+(s*u.y+t*v.y)/area;
                }
            }
        }

        // The drawn land has to run on from the survey without a step: from the
        // last surveyed metre to the apron, and from the apron to the broad pieces.
        static void Apron(Battlefield field)
        {
            const int size=Landscape.Size;
            var layout=field.Layout;
            var land=new Landscape.Country(field);
            int block=land.Block;
            var data=Landscape.GroundBuffer();
            float[] near=new float[field.Width], far=new float[field.Width];
            Mesh tile=new(), piece=new();
            try
            {
                foreach (int edge in new[]{0,field.Height})
                foreach (int col in new[]{0,field.Width/(2*size),field.Width/size-1})
                {
                    int row=edge==0 ? -1 : 0;
                    float outer=edge+(2*row+1)*size;
                    Landscape.Border(land,new Vector2Int(col,edge/size+row),tile,data);
                    ApronProfile(tile.vertices,tile.triangles,edge,near);
                    Compare(edge,x=>field.Bed(new Vector2(x+AcrossOffset,edge)));
                    ApronProfile(tile.vertices,tile.triangles,outer,near);
                    land.Piece(new Vector2Int(col*size/block,edge/block+row),piece,data);
                    ApronProfile(piece.vertices,piece.triangles,outer,far);
                    Compare(outer,x=>far[x]);

                    void Compare(float z,Func<int,float> expected)
                    {
                        for (int x=col*size;x<(col+1)*size;x++)
                            Require(Mathf.Abs(near[x]-expected(x))<.001f,
                                $"{layout.Name} land gap at {x+AcrossOffset}, {z}: {near[x]} beside {expected(x)}");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tile);
                UnityEngine.Object.DestroyImmediate(piece);
            }
        }

        // A delivery drives in over land that only the view knows about. The
        // simulation keeps the truck level with the border, so the drawn lane must be too.
        static void Arrivals(Battlefield field)
        {
            var land=new Landscape.Country(field);
            for (int i=0;i<4;i++)
            {
                int side=MatchRules.SideAt(i);
                var run=new DeliverySchedule(Skirmish.Home(field.Layout,side)) { Fleet=4 };
                int outside=0;
                for (int tick=0;tick<(DeliverySchedule.First+run.Interval)*Production.TicksPerSecond;tick++)
                {
                    run.Advance();
                    if (!run.Visible || run.OnMap) continue;
                    ++outside;
                    foreach (float across in new[]{-1.3f,0,1.3f})
                    foreach (float along in new[]{-4,0,4})
                    {
                        var wheel=run.Position+run.Direction*along+Vector2.Perpendicular(run.Direction)*across;
                        float gap=land.Height(wheel)-field.Natural(wheel);
                        Require(Mathf.Abs(gap)<.06f,$"{field.Layout.Name} side {side}: arriving truck is {-gap:F2} m off the drawn lane at {wheel}");
                    }
                }
                Require(outside>20,$"{field.Layout.Name} side {side}: no truck came in from outside");
            }
        }

        static void Atmosphere(Camera lens)
        {
            var previous=RenderSettings.sun;
            var light=new GameObject("Haze check").AddComponent<Light>();
            try
            {
                light.type=LightType.Directional;
                light.transform.rotation=Quaternion.Euler(32,0,0);
                RenderSettings.sun=light;
                // The glow up-sun is what the last hour set left behind, and nothing before the first. Here it is a clear noon.
                Landscape.Skylight(light,0,0,Laws.Noon,1,VideoSettings.NoonSky.linear,VideoSettings.NoonShade,1);
                Landscape.Haze(lens,Quaternion.Euler(40,180,0),60,16);
                float facingSun=lens.backgroundColor.r;
                // It is linear and begins at the middle of the picture, where it still takes nothing.
                Require(RenderSettings.fogStartDistance>=60,"haze obscured focus");
                Landscape.Haze(lens,Quaternion.Euler(40,0,0),60,16);
                Require(lens.backgroundColor.r<facingSun,"haze ignored sun direction");
                Landscape.Haze(lens,Quaternion.Euler(60,0,0),180,200);
                var wide=lens.backgroundColor;
                Landscape.Haze(lens,Quaternion.Euler(60,180,0),180,200);
                Require(lens.backgroundColor==wide,"overview changed tint on rotation");
            }
            finally
            {
                RenderSettings.sun=previous;
                UnityEngine.Object.DestroyImmediate(light.gameObject);
            }
        }

        // Near the ground the street stands in clear air to well past rifle range and the rim still ends in the haze.
        // What the mist and the dust wall read from it stays what it was.
        static void LowAir()
        {
            foreach (float sees in new[]{ 256f,384 })
            {
                float Shows(float start,float at) => Mathf.Clamp01((sees-at)/(sees-start));
                var (start,cleared)=FieldCamera.Air(90,sees,sees,1,true);
                Require(Shows(start,150)==1 && Shows(start,sees)==0,"haze lay over the street from a low view");
                for (float at=0;at<=sees;at+=8)
                    Require(Mathf.Abs((sees-at)/(sees-start)*(1-cleared)-(sees-at)/(sees-Camp.Clear))<.0001f,
                        "the mist lost its ramp with the clear air");
            }
            Require(FieldCamera.Air(90,460,256,1,false)==(Camp.Clear,0),"a camp picture changed its air");
            Require(FieldCamera.Air(90,1758,256,0,true)==(90,0),"the air changed before the camera came down");
        }

        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Camera: "+message);
        }

        static void ReaperOrbit(FieldCamera rig)
        {
            var lens=rig.Lens;
            var before=lens.transform.position;
            var drag=new Vector2(337,-155);
            var previous=Vector2.zero;
            for (int i=0;i<=8;i++)
            {
                rig.SurveyShot(Middle,68,FieldGame.AirRotation(rig.Bearing,i/8f));
                var direction=lens.transform.forward.Ground();
                Require(Vector2.Dot(rig.SoundRight,rig.Right)>.97f &&
                    (i==0 || Mathf.Abs(Vector2.SignedAngle(previous,direction)+45)<.01f),
                    "Reaper orbit stalled or turned the map with it");
                previous=direction;
                var point=Middle+FieldGame.AirShift(lens,drag)*rig.SoundSpan;
                var pixel=(Vector2)lens.WorldToScreenPoint(point.World(0));
                Require(Vector2.Distance(pixel,lens.pixelRect.center+drag)<.05f,"Reaper drag slipped off the ground");
            }
            rig.EndSurveyShot();
            Require(!rig.AirCenter.HasValue && lens.transform.position==before && rig.SoundSpan==rig.Span,
                "Reaper orbit carried over to the field");
        }

        static void Impact(FieldCamera rig)
        {
            rig.Frame(Middle,22);
            var before=rig.Lens.transform.position;
            var focus=rig.Focus;
            rig.Shake(1);
            var peak=rig.RenderOffset.magnitude;
            Require(peak>.01f*rig.Span && peak<.02f*rig.Span,"Missing or excessive close impact");
            for (int i=0;i<30;i++)
            {
                rig.Settle(Dt);
                Require(rig.Lens.transform.position==before && rig.Focus==focus &&
                    rig.RenderOffset.magnitude<=.02f*rig.Span,"Impact moved the command camera");
            }
            Require(rig.RenderOffset==Vector3.zero,"Camera failed to settle");
            rig.Frame(Middle,80);
            rig.Shake(1);
            Require(rig.RenderOffset==Vector3.zero,"Overview shook");

            // Follow from a wide map. A switch to the tank must also clear the previous burst.
            var road=Quaternion.Euler(12,90,-6);
            Check(null,true,"On foot");
            foreach (var role in new[]{Role.Tank,Role.BlackHawk})
            {
                var model=Profile.Roster[(int)role];
                var source=Resources.Load<GameObject>("Field/Models/"+model.ModelFor(Faction.Union));
                var copy=UnityEngine.Object.Instantiate(source);
                try
                {
                    var vehicle=new FieldView.VehicleRig(copy.transform,model,Faction.Union);
                    if (role==Role.BlackHawk)
                    {
                        Check(vehicle.SuspensionTurn(road),true,"Helicopter");
                        continue;
                    }
                    vehicle.Bed=new Vector3(3,-2,0);
                    var rest=vehicle.Bed+vehicle.Lean(0,0);
                    var parked=road*Quaternion.Euler(rest.x,0,rest.y);
                    vehicle.ChassisRotation=parked;
                    Require(vehicle.SuspensionTurn(road) is { } still && still*Vector3.up==Vector3.up,
                        "The camera inherited the grade at rest");
                    foreach (float impulse in new[]{Laws.MountImpulse(120),-Laws.Momentum(120,false,1)})
                    {
                        var rate=Laws.RecoilVelocity(Vector3.forward*(impulse/60),Vector3.up*2,1,2,1,0,Dt,out _);
                        vehicle.ChassisRotation=road*Quaternion.Euler(rest.x+rate.x*Dt,0,rest.y+rate.y*Dt);
                        var offset=vehicle.SuspensionTurn(road);
                        Require(offset is { } turn && turn*Vector3.up!=Vector3.up &&
                            turn*(parked*Vector3.up)==vehicle.ChassisRotation*Vector3.up,
                            "The camera lost or doubled the hull impulse");
                        Check(offset,false,"Tank");
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(copy); }
            }
            rig.EndCampShot();
            rig.Settle(Dt);
            Require(rig.RenderOffset==Vector3.zero,"Follow shake leaked into overview");

            void Check(Quaternion? suspension,bool shakes,string who)
            {
                rig.CheckLowView(6,suspension);
                rig.Settle(Dt);
                rig.Shake(1);
                rig.Settle(Dt);
                Require(rig.LowView && (rig.RenderOffset!=Vector3.zero)==shakes,who+" Follow shake");
            }
        }

        static void RunFrames(FieldCamera rig,int frames,CameraInput input = default)
        {
            for (int i=0;i<frames;i++) rig.Steer(Dt,input);
        }

        static void Still(FieldCamera rig)
        {
            var before = (rig.Focus,rig.Bearing,rig.Span,rig.Lens.transform.position);
            RunFrames(rig,240,new CameraInput { Wheel = .004f });
            Require(before == (rig.Focus,rig.Bearing,rig.Span,rig.Lens.transform.position),
                "idle drift or residual scroll");
        }

        // Compare motion at the focal plane. A fixed landmark changes depth
        // during a forward pan, and its perspective magnification changes with it.
        static Vector2 AtFocusScale(FieldCamera rig)
        {
            var lens=rig.Lens;
            var p=lens.WorldToScreenPoint(Middle.World(0));
            return ((Vector2)p-lens.pixelRect.center)*(p.z/lens.WorldToScreenPoint(rig.FieldCentre).z);
        }

        static void Response(FieldCamera rig)
        {
            const float frame=1f/120;
            rig.Center(Middle);
            Vector2 Project() => AtFocusScale(rig);
            var origin=Project();
            var right=new CameraInput { Pan=Vector2.right };
            rig.Steer(frame,right);
            var first=Project();
            rig.Steer(frame,right);
            var second=Project();
            Require((first-origin).magnitude>6 && ((second-first)-(first-origin)).magnitude<.02f,
                "pan didn't reach full speed on its first frame");
            rig.Steer(frame,new CameraInput { Pan=Vector2.left });
            Require((Project()-first).magnitude<.02f,"reverse input inherited velocity");
            rig.Center(Middle);
            rig.Steer(frame,new CameraInput { Pan=Vector2.up });
            Require(Mathf.Abs((Project()-origin).magnitude-(first-origin).magnitude)<.02f,
                "panning along the approach was slower than panning across it");
            float span=rig.Span;
            rig.Steer(frame,new CameraInput { Wheel=1,Pointer=new Vector2(450,270) });
            Require(Mathf.Abs(rig.Span-span*Mathf.Exp(-.18f))<.001f,"wheel input left queued motion");
            Still(rig);
            rig.Overview();
            RunFrames(rig,100);
            float aspect=rig.Lens.aspect, wide=rig.Span;
            rig.Lens.aspect=1.2f;
            rig.Steer(Dt,default);
            var edge=new Vector2(FieldSize.Standard.Width,Middle.y).World(rig.Pivot);
            Require(rig.Span>wide && rig.Lens.pixelRect.Contains(rig.Lens.WorldToScreenPoint(edge)),
                "narrowing the window failed to refit the district");
            rig.Lens.aspect=aspect;
            rig.Steer(Dt,default);
            Require(rig.Span==wide,"overview did not refit after widening the window");
            foreach (bool survey in new[]{false,true})
            {
                rig.Lens.aspect=1.2f;
                rig.Frame(Middle,float.MaxValue);
                rig.Halt();
                if (survey) rig.SurveyShot(Middle,64);
                rig.Lens.aspect=aspect;
                if (survey) rig.EndSurveyShot(); else rig.RefitField();
                Require(rig.Span==wide && rig.Lens.orthographicSize==wide*.5f,
                    "resuming after resize showed the old zoom limit for one frame");
                Still(rig);
            }
            rig.SurveyShot(Middle,64);
            rig.Look(Middle+Vector2.right*6);
            rig.EndSurveyShot();
            Require(rig.Gliding,"leaving the map cancelled Locate");
            rig.Center(Middle,true);
            Require(rig.Focus==Middle && rig.Span==FieldCamera.Opening,"minimap failed to center immediately at field zoom");
            Still(rig);
            Debug.Log($"Camera 120 Hz: first frame {(first-origin).magnitude:F2}px; next {(second-first).magnitude:F2}px; no pan or zoom tail");
        }

        static void Momentum(FieldCamera rig)
        {
            float wheel=0;
            for (int i=0;i<24;i++)
            {
                wheel=.2f*Mathf.Pow(.9f,i);
                rig.Classify(ref wheel,Dt);
            }
            Require(wheel==0,"momentum kept zooming");
            for (int i=0;i<5;i++)
            {
                wheel=.015f;
                rig.Classify(ref wheel,Dt);
            }
            Require(wheel>0,"a steady trackpad gesture stayed stuck behind a fading one");
            rig.Overview();
            rig.Steer(Dt,new CameraInput{Wheel=.02f,Tail=true});
            Require(rig.Gliding && rig.AppliedWheel==0,"trackpad momentum cancelled overview");
            rig.Steer(Dt,new CameraInput{Wheel=.02f,Pointer=new Vector2(500,400)});
            Require(!rig.Gliding && rig.AppliedWheel>0,"deliberate scroll failed to take over");
        }

        static void Motion(FieldCamera rig)
        {
            // Project out depth so differences in terrain compensation don't
            // count as differences in the distance travelled on screen.
            var pan = new CameraInput { Pan = Vector2.one, Fast = true };
            Vector2 Picture() => AtFocusScale(rig);
            rig.Center(Middle);
            RunFrames(rig,60,pan);
            var regular = Picture();
            Still(rig);
            rig.Center(Middle);
            for (int i=0;i<30;i++)
            {
                rig.Steer(1f/120,pan);
                rig.Steer(1f/40,pan);
            }
            Require(Vector2.Distance(regular,Picture()) < .1f,"pan depends on frame cadence");
            rig.Center(Middle);
            rig.Steer(0,pan);
            Require(!rig.Steered && rig.Focus == Middle,"zero duration moved the lens");
            rig.Steer(4,pan);
            var stalled = Picture();
            rig.Center(Middle);
            rig.Steer(.05f,pan);
            Require(Vector2.Distance(stalled,Picture()) < .01f,"replayed a stalled frame");
            rig.Steer(Dt,new CameraInput { Spin = 1, KeyZoom = 1 });
            rig.Halt();
            Require(!rig.Grabbing && !rig.Steered,"halt left input active");
            Still(rig);
            rig.SpinLocked = true;
            float bearing = rig.Bearing;
            RunFrames(rig,30,new CameraInput { Spin = -1 });
            Require(!rig.Steered && rig.Bearing == bearing,"locked rotation leaked");
        }

        static void Commands(FieldCamera rig)
        {
            rig.Center(Middle);
            rig.Overview();
            RunFrames(rig,4);
            float bearing = rig.Bearing, span = rig.Span;
            rig.Steer(Dt,new CameraInput { Pan = Vector2.left });
            Require(rig.Steered && rig.Span == span && rig.Bearing == bearing,"overview fought steering");
            Still(rig);
            rig.Inspect(Middle,true);
            rig.Steer(Dt,default);
            Require(rig.Gliding && rig.Span < span && !rig.ManuallyZoomed,"inspect counted as manual zoom");
            RunFrames(rig,179);
            Require(rig.Focus == Middle && rig.Span == 6.7f,"inspect did not settle");
            rig.ZoomOnFocus = true;
            rig.Look(Middle);
            rig.Steer(Dt,new CameraInput { Wheel = -1, Pointer = new Vector2(960,700) });
            Require(rig.Gliding && rig.ManuallyZoomed && !rig.Steered,"missed wheel zoom while following");
            RunFrames(rig,120);
            Require(rig.Focus == Middle && Mathf.Abs(rig.Span-6.7f*Mathf.Exp(.18f)) < .001f,
                "follow zoom pulled off target");
            span = rig.Span;
            rig.Look(Middle);
            rig.Steer(Dt,new CameraInput { KeyZoom = 1 });
            Require(rig.Gliding && rig.ManuallyZoomed && !rig.Steered && rig.AppliedWheel == 0 && rig.Span < span,
                "missed keyboard zoom while following");
            rig.Steer(Dt,default);
            Require(!rig.ManuallyZoomed,"manual zoom carried into an idle frame");
            span = rig.Span;
            rig.Steer(Dt,new CameraInput { Wheel = .02f, Tail = true });
            Require(rig.Span < span && !rig.ManuallyZoomed,"momentum counted as manual zoom");
            rig.ZoomOnFocus = false;
            RunFrames(rig,30,new CameraInput { KeyZoom = -1 });
            RunFrames(rig,120);
            Require(rig.Focus == Middle,"keyboard zoom drifted toward the sidebar");
            Still(rig);
            rig.Frame(Middle,0);
            span = rig.Span;
            rig.Steer(Dt,new CameraInput { KeyZoom = 1 });
            Require(rig.Span == span && !rig.ManuallyZoomed,"zoom counted at the near limit");
            rig.Steer(Dt,new CameraInput { KeyZoom = -1 });
            Require(rig.Span > span && rig.ManuallyZoomed,"zoom did not resume off the limit");
            rig.Halt();
            Require(!rig.ManuallyZoomed,"manual zoom survived a halt");
        }

        static void Relief(FieldCamera rig,Battlefield map,Vector3 point)
        {
            // Keep the crest off axis so zoom has to hold both coordinates.
            rig.Center(point.Ground()-rig.Right*10,true);
            var lens=rig.Lens;
            Vector2 cursor=lens.WorldToScreenPoint(point);
            var hit=rig.Intersect(cursor);
            float error=Vector2.Distance(lens.WorldToScreenPoint(hit.World(map.Elevation(hit))),cursor);
            Require(lens.pixelRect.Contains(cursor) && Mathf.Abs(point.y-rig.Pivot)>.5f,
                $"{map.Layout.Name} crest {point} is off screen or too close to the pivot");
            Require(Vector2.Distance(hit,point.Ground())<.001f && error<.03f,
                $"{map.Layout.Name} crest {point} at {rig.Bearing}°: picked {hit}, missed by {error:F4}px");
            foreach (float x in new[]{1f,.8f,.72f,1f})
            {
                var corner=rig.ViewCorner(new Vector2(x,1));
                Vector2 projected=lens.WorldToScreenPoint(corner.World(map.Elevation(corner)));
                Require(Mathf.Abs(lens.pixelWidth*x-projected.x)<.03f && Mathf.Abs(lens.pixelHeight-projected.y)<.03f,
                    $"{map.Layout.Name} exposed corner at {x} projected to {projected}");
            }
            for (int i=0;i<180;i++)
            {
                rig.Steer(Dt,new CameraInput { Pointer = cursor, Wheel = i<10 ? 1 : 0 });
                float slip = Vector2.Distance(lens.WorldToScreenPoint(point),cursor);
                Require(slip < .25f,$"relief slipped {slip:F3}px at frame {i}");
            }
            Require(rig.Span < 7,"did not traverse pitch transition");
            Still(rig);
            var pull = new Vector2(90,40);
            var p0 = rig.Intersect(cursor);
            var grip = p0.World(map.Elevation(p0));
            rig.Steer(Dt,new CameraInput { Pointer = cursor, Grab = true });
            rig.Steer(Dt,new CameraInput { Pointer = cursor+pull, Grab = true, Wheel = -3 });
            RunFrames(rig,120,new CameraInput { Pointer = cursor-pull });
            Require(Vector2.Distance(lens.WorldToScreenPoint(grip),cursor+pull) < .25f,
                "releasing a drag lost the active zoom anchor");
        }

        static void StaticView(FieldCamera rig,Battlefield map)
        {
            var lens = rig.Lens;
            rig.Center(map.Layout.home);
            var cursor = lens.pixelRect.center;
            var before = rig.Intersect(cursor);
            lens.transform.hasChanged = false;
            RunFrames(rig,10);
            Require(!lens.transform.hasChanged && before.Equals(rig.Intersect(cursor)),
                "idle frames rewrote the lens or moved the pointer");

            // The same stationary ray must follow our survey, never an unseen impact.
            var shell=new CraterBed.Hole(before,4.5f);
            map.ViewedCraters=map.KnownCraters(1);
            Require(map.StampCrater(shell) && before.Equals(rig.Intersect(cursor)),
                "a hidden shell hole moved the cursor");
            map.ViewedCraters.Stamp(shell);
            var point=rig.PointerPoint(cursor,out var ray);
            var at=point.Ground();
            Require(at==rig.Intersect(cursor) && point.y<map.Elevation(at)-.3f &&
                Mathf.Abs(point.y-map.GroundHeight(at))<.001f &&
                Vector2.Distance(lens.WorldToScreenPoint(point),cursor)<.05f &&
                Vector3.Cross(point-ray.origin,ray.direction).magnitude<.001f,
                "the fixed pointer or its ray missed the surveyed crater floor");
            map.ViewedCraters=map.KnownCraters(-1);
            Require(rig.Intersect(cursor)==before,"a second observer inherited the crater pick");

            map.Excavate(before-rig.North*4,before+rig.North*4);
            var after = rig.Intersect(cursor);
            Require(Vector2.Distance(before,after) > .1f,"stationary pointer missed an excavation");

            lens.aspect = 1.2f;
            rig.Steer(Dt,default);
            Vector2 center = lens.WorldToScreenPoint(rig.Focus.World(0));
            Require(Mathf.Abs(center.x-cursor.x) < .05f,"aspect change lost field centering");
            RunFrames(rig,12,new CameraInput { Pan = Vector2.right, Spin = 1, KeyZoom = 1 });
            var hit = rig.Intersect(cursor);
            Require(Vector2.Distance(lens.WorldToScreenPoint(hit.World(map.Elevation(hit))),cursor) < .1f,
                "pointer retained the previous camera pose");
        }

        static void Drag(FieldCamera rig)
        {
            rig.Center(Middle);
            RunFrames(rig,12,new CameraInput { Pan = Vector2.right });
            var start = new Vector2(500,400);
            var grab = new CameraInput { Grab = true, Pointer = start, Pan = Vector2.one, Spin = 1 };
            var before = (rig.Focus,rig.Bearing);
            RunFrames(rig,15,grab);
            Require(rig.Grabbing && before == (rig.Focus,rig.Bearing),"stationary drag inherited motion");
            rig.Steer(Dt,default);
            Still(rig);
            rig.Center(Vector2.zero);
            rig.Steer(Dt,grab);
            float towardWest = Mathf.Sign(rig.Right.x);
            grab.Pointer.x += 300*towardWest;
            rig.Steer(Dt,grab);
            float west=-rig.FocusSlack;
            Require(rig.Focus.x==west,"drag missed the west edge");
            grab.Pointer.x -= 10*towardWest;
            rig.Steer(Dt,grab);
            Require(rig.Focus.x>west,"drag stuck after reversing at edge");
            rig.Halt();
            Require(!rig.Grabbing && !rig.Steered,"grab survived focus loss");
            Still(rig);
        }
    }
}
