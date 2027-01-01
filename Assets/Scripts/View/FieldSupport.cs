using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One selection layer, shared by the terrain, minimap and district map.
    public sealed partial class FieldHud
    {
        readonly List<(int key,Vector2 position)> droneContacts=new(16);
        readonly List<Vector2> smokeLandings=new(6);
        string fieldRefusal;
        bool PointInPlay => chart.Contains(mouse) || !ExpandedMap && !play.OverHud;
        string Metres(float distance) => Phrase("{0} m",Mathf.RoundToInt(distance));
        string MissionReach(Profile unit,Faction equipment)
        {
            var (min,max)=unit.RangeFor(equipment);
            return Join(Number(Mathf.RoundToInt(min)),"–",Metres(max));
        }
        Color32 MissionTint(string error) => error!=null ? white : play.MissionSmoke ? paper : white;
        static string MissionLabel(Group g,Section team,bool ordered) =>
            team.Mission is { Smoke:true } shot && shot.Serial==g.Issued ? "Smoke  " : ordered ? "Your target  " : "Auto target  ";
        internal float ScoutRadius => Skirmish.DroneGroundRadius(VehicleLibrary.PatrolCamera.Reach(Game.Map.SightShare(Game.Ticks)));
        string DroneRangeText => Metres(ScoutRadius);
        string DroneReach => Join(DroneRangeText," radius");
        internal bool ScoutSelected => play.First is { Role:Role.Drone, Scouting:true } scout && ShowSupport(scout);
        const string DistrictReach="In range outside the dashed line";

        bool CoversDistrict(Group g)
        {
            var center=g.Position;
            var corner=new Vector2(Mathf.Max(center.x,Game.Map.Width-center.x),Mathf.Max(center.y,Game.Map.Height-center.y));
            float reach=g.Stats.RangeFor(g.Equipment).max;
            return corner.sqrMagnitude<=reach*reach;
        }

        // Glide clamps the span. Fit the circle on both axes around the field's centre.
        internal float SupportSpan(float radius)
        {
            if (h<=0) return radius*2;
            float height=h-2*Mathf.Max(card.height,roster.height);
            return radius*2*h/Mathf.Max(1,Mathf.Min(w-Side,height));
        }

        // Reported focus is a snapshot. Never follow a hidden opponent's current position.
        Sighting? SupportReport(Group g)
        {
            if (g.Role==Role.Drone)
            {
                var last=Game.Sections(Game.Viewer)[g.Id].LastDroneReport;
                return last.HasValue && Game.Ticks-last.Value.At<CommandPost.Expiry ? last : null;
            }
            Sighting? latest=null;
            if ((g.Role==Role.Sniper || Profile.IsLauncher(g.Role)) && g.HasReports)
                foreach (ref readonly var member in g.Reports)
                {
                    // A rifleman's contact is not the launcher's firing report.
                    if (Profile.IsLauncher(g.Role) && member.Key!=g.Reports[0].Key) continue;
                    if (!member.CanReport || !member.Focused || member.Direct is not Sighting seen ||
                        !Sighting.Recent(seen.At,-1,Game.Ticks) || !play.Picture.ContainsKey(seen.Key)) continue;
                    // The marker and Find report must refer to the enemy named on the card.
                    if (Game.Sections(Game.Viewer)[g.Id].ForcedTarget is Sighting priority &&
                        seen.Key!=priority.Key) continue;
                    if (!latest.HasValue || seen.At>latest.Value.At) latest=seen;
                }
            return latest;
        }

        internal Vector2? SupportPoint(Group g) => Profile.Indirect(g.Role) ? Game.MissionPoint(g) : SupportReport(g)?.Position;

        void ReadSupport()
        {
            droneContacts.Clear();
            var g=play.Mode==Tool.FieldPoint ? play.FieldCrew : play.First;
            // Read the order once, before drawing its footprint below the cards and its hint above them.
            if (play.Mode==Tool.FieldPoint && PointInPlay)
            {
                bool screen=play.FieldChoice==FieldOp.Smoke && g!=null && !g.Stats.Human;
                fieldRefusal=Game.FieldOrder(g,play.FieldChoice,play.MissionPoint,false,smoke:screen?smokeLandings:null);
                Debug.Assert(!screen || (fieldRefusal==null)==(smokeLandings.Count>0));
            }
            if (!ScoutSelected) return;
            var team=Game.Sections(Game.Viewer)[g.Id];
            var poses=play.View.EnemyPoses;
            for(int i=0;i<poses.Count;i++)
            {
                var enemy=poses[i];
                if (play.View.InSight.Contains(enemy.Key) && Game.DroneContact(team,Game.PersonIndex(enemy.Key)))
                    droneContacts.Add((enemy.Key,enemy.Motion.Position));
            }
        }

        // Prefer the body under the cursor at close zoom. At a distance the
        // same live rings are selectable on the field and both map sizes.
        internal int DiveTarget(out Vector2 aim)
        {
            var cursor=ToHud(play.Pointer);
            bool map=OverChart(play.Pointer);
            int? body=map ? null : EnemyUnderPointer(out _)?.Key;
            float radius=map ? ExpandedMap ? 15 : 9 : 25;
            float best=radius*radius;
            int key=-1;
            aim=default;
            foreach (var contact in droneContacts)
            {
                if (body.HasValue && body!=contact.key) continue;
                var projected=SupportScreen(contact.position,map);
                if (map && !chart.Contains(projected)) continue;
                float d=(projected-cursor).sqrMagnitude;
                if (!body.HasValue && d>best) continue;
                key=contact.key;
                aim=contact.position;
                best=d;
            }
            return key;
        }

        Vector3 SupportGround(Vector2 point) => point.World(Game.Map.Elevation(Game.Map.Size.Clamp(point))+.25f);

        internal Vector2 SupportScreen(Vector2 point,bool map)
        {
            if (map) return MapPoint(point);
            // Segments are clipped by the caller, including endpoints behind a panel.
            Place(SupportGround(point),out var p);
            return p;
        }

        // Clip before stroking so a far-off objective still has a visible direction.
        static bool SpanIn(Rect bounds,Vector2 a,Vector2 b,out Vector2 start,out Vector2 end)
        {
            var d=b-a;
            float lo=0,hi=1;
            bool show=ClipAxis(a.x-bounds.x,d.x,bounds.width,ref lo,ref hi,0) &&
                      ClipAxis(a.y-bounds.y,d.y,bounds.height,ref lo,ref hi,0);
            start=a+lo*d;
            end=a+hi*d;
            return show;
        }

        void Trace(Vector2 a,Vector2 b,Color32 tint,float width)
        {
            Stroke(a,b,width+2.5f,shadow);
            Stroke(a,b,width,tint);
        }

        // A line on the ground, as far as the land and the view reach.
        void GroundLine(Rect bounds,bool map,Vector2 from,Vector2 to,Color32 tint,float width)
        {
            if (SpanIn(WholeDistrict,from,to,out var a,out var b)) ClippedLine(bounds,SupportScreen(a,map),SupportScreen(b,map),tint,width);
        }

        void ClippedLine(Rect bounds,Vector2 from,Vector2 to,Color32 tint,float width)
        {
            if (SpanIn(bounds,from,to,out var a,out var b)) Trace(a,b,tint,width);
        }

        // Every round mark on the field has this size.
        float MarkSize => Cell(Signs.Middle)+10;

        // Work somebody does in one place, whatever it is: its sign, and a ring that closes as it gets done. It shows from near,
        // from anywhere while its crew is selected, and says whether the pointer is on it.
        bool WorkRing(Vector2 at,string sign,float share,Group crew)
        {
            float radius=MarkSize*.5f;
            var box=new Rect(at.x-radius,at.y-radius,MarkSize,MarkSize);
            if (play.Rig.Wideness>.5f && !play.Selection.Contains(crew) ||
                !FieldArea.Contains(box.min) || !FieldArea.Contains(box.max) || !Clear(box)) return false;
            reserved.Add(box);
            Dot(at,MarkSize,ink);
            Sign(sign,at,Signs.Small,white);
            const int Steps=36;
            float full=Mathf.Clamp01(share)*Steps;
            Vector2 Rim(float step)
            {
                float turn=2*Mathf.PI*step/Steps;
                return at+new Vector2(Mathf.Sin(turn),-Mathf.Cos(turn))*(radius-2.5f);
            }
            for (int i=0;i<Steps;i++)
            {
                float done=Mathf.Clamp01(full-i);
                if (done<1) Stroke(Rim(i+done),Rim(i+1),2,Fade(white,.25f));
                if (done>0) Stroke(Rim(i),Rim(i+done),3,white);
            }
            return !play.OverHud && (mouse-at).sqrMagnitude<radius*radius;
        }

        void HudWorks()
        {
            bool Ring(Vector2 point,string sign,float share,Group crew) =>
                Project(point.World(Game.Map.Elevation(point)+1),out var screen) && WorkRing(screen,sign,share,crew);
            string Remaining(string name,int ticks) => Join(name," · ",TimeLabel.Seconds(Mathf.CeilToInt(ticks*Skirmish.Step)));

            foreach (var claim in Game.Own.Claims)
            {
                int total=Skirmish.CaptureTicks(claim.Hull.Team.Vehicle);
                if (Ring(claim.At,"capture",(float)claim.Progress/total,claim.Squad))
                    hint=claim.Progress==0 ? "Squad on the way" : Remaining("Securing vehicle",total-claim.Progress);
            }
            foreach (var tow in Game.Tows)
            {
                if (tow.Load.Side!=Game.Viewer || tow.Start<0) continue;
                int elapsed=Game.Ticks-tow.Start, total=Skirmish.Tow.TakeUp+tow.Duration;
                if (Ring(tow.At(Game.Ticks),"tow",(float)elapsed/total,tow.Winch))
                    hint=Remaining(elapsed<Skirmish.Tow.TakeUp ? "Hooking up" : "Towing",total-elapsed);
            }
            foreach (var line in Game.Own.Phones)
                if (!line.Ready && line.Live(Game.Viewer) && Ring(line.Start,"phone",line.Share,line.Builder))
                    hint=Remaining(line.Builder==null ? "Telephone paused" : "Laying cable",line.Duration-line.Elapsed);
            foreach (var work in Game.Engineering.Jobs)
            {
                if (work.Side!=Game.Viewer || !Ring(work.At,work.Vehicle==null ? "passage" : "wrench",work.Progress,work.Unit)) continue;
                hint=work.Unit==null ? Unfinished(work,work.Name) : work.Vehicle==null ? Join("Clearing · ",WorkShare(work)) :
                    Join("Repairing · ",TimeLabel.Seconds(Game.RepairLeft(work.Unit,work.Vehicle)));
            }
            foreach (var vehicle in Game.Sections(Game.Viewer))
            {
                var hull=vehicle.Leader;
                if (vehicle.Stats.Human || vehicle.Wiped || hull.Repairer!=-1 || hull.RepairSize==0 ||
                    Game.Ticks-hull.LastRepair>Skirmish.ServiceInterval) continue;
                float share=Game.RepairShare(vehicle);
                if (Ring(hull.Position,"wrench",share,Game.OwnGroups[vehicle.Id])) hint=Join("Repairing · ",Percent(share));
            }
            foreach (var item in Game.Deployed.All)
                if (!item.Ready && item.Side==Game.Viewer && Project(item.At.World(Game.Map.Elevation(item.At)+1),out var at) &&
                    WorkRing(at,FieldGame.OrderRow.Of(Action.FieldPick,(int)item.Kind).Icon,item.Progress,item.Builder))
                    hint=item.Builder==null ? Unfinished(item,item.Name) : Join("Building ",item.Name," · ",WorkShare(item));
            foreach (var job in Game.Decks.Begun)
            {
                var span=job.Span;
                if (job.Side!=Game.Viewer || span.Open || !Project(span.Center.World(span.Height(span.Center)+.3f),out var at) ||
                    !WorkRing(at,"bridge",job.Progress,job.Crew is { } crew ? Game.OwnGroups[crew.Id] : null)) continue;
                int left=Game.Decks.SecondsLeft(job);
                hint=job.Crew==null ? Unfinished(job,job.Name) :
                    job.Stalled>0 ? "Bridge work paused" : left==0 ? "Crew en route" :
                    Join("Temporary bridge · ",TimeLabel.Seconds(left));
            }
            foreach (var g in Game.OwnGroups)
                if (g.LostAt<0 && !g.Safe && g.Riding==null)
                    for (int i=0;i<g.Reports.Length;i++)
                        if (Dressed(g,i) && g.Reports[i].Building<0 && Project(play.View.Member(g,i)+Vector3.up*2.6f,out var at) &&
                            WorkRing(at,"wounded",g.Reports[i].AidPercent*.01f,g))
                            hint=Phrase("First aid · {0}%",g.Reports[i].AidPercent);
        }

        // The ring over him says that he is down.
        bool Dressed(Group g,int slot) => g.Reports[slot].AidPercent>0 && !Hauled(g,slot);
        // As the picture shows him. His report can be seconds behind whoever drags or carries him.
        bool Hauled(Group g,int slot) => Game.FriendlyMotion(g,slot,1).Pose==Duty.Evacuated;

        // The 72-step rings use every other direction of the 144-step ring.
        static readonly Vector2[] supportCircle=BuildSupportCircle();
        static Vector2[] BuildSupportCircle()
        {
            var rays=new Vector2[145];
            for (int i=1;i<rays.Length;i++) rays[i]=SupportRay(i,144);
            return rays;
        }

        static Vector2 SupportRay(int i,int count)
        {
            float angle=i*(2*Mathf.PI/count);
            return new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
        }

        // Equal-radius clouds meet halfway between their centres. Keep only
        // the part of each chord on its own side, so there are no interior seams.
        bool SmokeEdge(Vector2 center,ref Vector2 a,ref Vector2 b)
        {
            foreach (var other in smokeLandings)
            {
                if (other==center) continue;
                var axis=other-center;
                var mid=(center+other)*.5f;
                float x=Vector2.Dot(a-mid,axis),y=Vector2.Dot(b-mid,axis);
                if (x>0 && y>0) return false;
                if (x>0) a=Vector2.Lerp(a,b,x/(x-y));
                else if (y>0) b=Vector2.Lerp(a,b,x/(x-y));
            }
            return true;
        }

        Vector2? SupportRing(Rect bounds,bool map,Vector2 center,float radius,Color32 tint,bool dashed=false,
            Vector2 axis=default,float aspect=1,bool smoke=false)
        {
            var district=WholeDistrict;
            var along=(axis==default?Vector2.right:axis)*radius;
            var across=Vector2.Perpendicular(along)*aspect;
            var previous=center+along;
            bool inside=district.Contains(previous);
            var a=inside ? SupportScreen(previous,map) : default;
            Vector2? arc=null;
            var anchor=new Vector2(bounds.xMax,bounds.center.y);
            int count=radius>Game.Map.Height ? 144 : 72;
            // Keep each dash and gap near 24 pixels when a range ring fills the map.
            if (map && ZoomedDistrict && dashed)
                count=3*Mathf.Clamp(Mathf.CeilToInt(2*Mathf.PI*radius*chart.width/DistrictWindow.width/24),24,96);
            int stride=count==72 ? 2 : count==144 ? 1 : 0;
            for(int i=1;i<=count;i++)
            {
                var direction=stride==0 ? SupportRay(i,count) : supportCircle[i*stride];
                var point=center+along*direction.x+across*direction.y;
                bool nextInside=district.Contains(point);
                var b=nextInside ? SupportScreen(point,map) : default;
                var u=previous;
                var v=point;
                if ((!dashed || i%3!=0) && (inside && nextInside ||
                    SpanIn(district,previous,point,out u,out v)) && (!smoke || SmokeEdge(center,ref u,ref v)))
                {
                    var from=inside && (!smoke || u==previous) ? a : SupportScreen(u,map);
                    var to=nextInside && (!smoke || v==point) ? b : SupportScreen(v,map);
                    if (SpanIn(bounds,from,to,out var first,out var last))
                    {
                        Trace(first,last,tint,map?1.6f:2);
                        var mid=(first+last)*.5f;
                        if (!arc.HasValue || (mid-anchor).sqrMagnitude<(arc.Value-anchor).sqrMagnitude)
                            arc=mid;
                    }
                }
                previous=point;
                inside=nextInside;
                a=b;
            }
            return arc;
        }

        // One distance per selection. Keep it on the arc, or at the edge if the arc leaves the view.
        void RangeCaption(Rect bounds,bool map,Vector2? arc,string kind,string distance,Color32 tint)
        {
            bool mini=map && !ExpandedMap;
            var size=mini ? Letters.Small : Letters.Body;
            string text=mini ? distance :
                Join(kind,distance,arc.HasValue ? null : " · Edge off screen");
            if (!map) bounds.yMin=HeaderBottom;
            var label=TagBox(text,default,size,bounds);
            for (int i=0;i<3;i++)
            {
                if (i==0 && (!arc.HasValue || mini)) continue;
                Vector2 p;
                if (i==0) p=arc.Value;
                else if (map) p=new Vector2(bounds.center.x,i==1 ? bounds.yMax-Tall(size) : bounds.y+Tall(size)*3);
                else
                {
                    // Keep the off-screen hint under the resource row, clear of incoming reports.
                    float x=i==1 ? bounds.xMax-Edge-label.width : bounds.x+Edge;
                    var (top,bottom)=PanelClearance(x,label.width,Gap);
                    top=Mathf.Max(top,bounds.y);
                    if (bottom-top<label.height) continue;
                    p=new Vector2(x+label.width*.5f,top-label.y);
                }
                var box=TagBox(text,p,size,bounds);
                if (box.xMin<bounds.x || box.xMax>bounds.xMax || box.yMin<bounds.y || box.yMax>bounds.yMax ||
                    !Clear(box)) continue;
                reserved.Add(box);
                Tag(text,p,tint,size,false,bounds);
                return;
            }
        }

        void ArrowHead(Vector2 at,Vector2 dir,Color32 tint,float size)
        {
            var across=Vector2.Perpendicular(dir)*size*.55f;
            var back=at-dir*size;
            Trace(back+across,at,tint,2.5f);
            Trace(back-across,at,tint,2.5f);
        }

        // A change of leader does not give the next person the missing kit.
        string SpecialistStatus(Group g)
        {
            if (!g.HasReports || g.Reports[0].Condition is Condition.Dead or Condition.Unable || g.Reports[0].Recovered)
                return Join(MemberJob(g.Member(0))," unavailable");
            return g.RoundsOf(0).stock==0 ? "Out of ammo" : null;
        }

        void SupportLegend(Rect slot,Group g)
        {
            bool indirect=Profile.Indirect(g.Role),drone=g.Role==Role.Drone;
            string issue=indirect || drone ? null : SpecialistStatus(g);
            string title=indirect ? Join(g.Stats.NameFor(Game.EquipmentFaction(g))," · ",MissionReach(g.Stats,g.Equipment)) :
                drone ? Join("Drone · ",DroneReach,g.Scouting ? Phrase(" · {0} in view",droneContacts.Count) : null) :
                issue ?? Join(g.Stats.NameFor(Game.EquipmentFaction(g))," · ",Metres(g.Reports[0].WeaponRange));
            bool diving=play.Mode==Tool.DroneStrike || g.FlightState==DroneState.Diving;
            string first=diving ? "The drone is lost" : indirect ? "Inside the dashes   Too close" :
                g.Stats.AirLauncher ? "Helicopters in flight" :
                g.Stats.AntiTankLauncher ? Join(g.ATWeapon.Name,"   ",Metres(g.ATWeapon.Effective)," effective") : !drone ? "Dashed ring   Range" :
                g.Scouting ? play.Mode==Tool.Patrol ? "Dashes   Patrol" : "Circle   Camera range" : Activity(g);
            string second=diving ? g.Scouting ? "Click a marked enemy" : "Gold line   Target" :
                indirect ? Game.MissionPoint(g)==null && CoversDistrict(g) ? DistrictReach : "Gold line   Target" :
                drone && g.Scouting ? "One sign per squad" : "White ring   Last report";
            float step=Mathf.Min(23,slot.height/4);
            void Line(string text,float row,Color32 tint) =>
                Text(text,slot.center.x,slot.center.y+row*step,Letters.Body,tint,Type.Heavy,Align.Center,max:slot.width-8);
            Line(title,-1.5f,white);
            if (issue==null) Line(first,-.5f,indirect?white:paper);
            Line(second,.5f,indirect?white:drone?paper:paper);
            Line(Join(Shortcut(Action.Chart)," to close"),1.5f,muted);
        }

        void FlightOverlay(Group g,Section team,Rect bounds,bool map,Vector3? aircraft)
        {
            var ground=aircraft is Vector3 air ? map ? MapPoint(air.Ground()) : DroneFoot(air) : SupportScreen(team.Position,map);
            bool picking=play.Mode==Tool.Patrol;
            bool aiming=play.Mode==Tool.DroneStrike;
            bool diving=g.FlightState==DroneState.Diving;
            bool preview=picking && (!play.OverHud || OverChart(play.Pointer));
            if (picking) SupportRing(bounds,map,team.Position,VehicleLibrary.DroneLink,white,true);
            var center=preview ? play.MissionPoint : team.DroneTask==Patrol.Local ? team.Position : team.PatrolCenter;
            var tint=preview && Game.PatrolError(g,center)!=null ? white : preview ? paper : white;
            bool hover=!preview && team.DroneTask==Patrol.Hover;
            if (diving || picking && (preview || team.DroneTask!=Patrol.Local))
            {
                if (diving) { center=team.PatrolCenter; tint=white; }
                var mark=SupportScreen(center,map);
                if (bounds.Contains(mark))
                {
                    TargetMark(mark,tint,map && !ExpandedMap ? 8 : 19);
                    reserved.Add(new Rect(mark.x-17,mark.y-17,34,34));
                }
                if (ground.HasValue) ClippedLine(bounds,ground.Value,mark,tint,1.4f);
            }
            if (map && g.Scouting && aircraft.HasValue) SupportRing(bounds,true,aircraft.Value.Ground(),ScoutRadius,Fade(paper,.6f));
            if (picking && !hover && !diving && g.FlightState!=DroneState.Recalling)
            {
                Vector2 ProjectLoop(int step) => SupportScreen(Game.DroneLoop(center,step*Mathf.PI/24),map);
                var from=ProjectLoop(0);
                for(int i=1;i<=48;i++)
                {
                    var to=ProjectLoop(i);
                    if (i%2==1) ClippedLine(bounds,from,to,Fade(tint,.8f),1.6f);
                    if (i==5 && bounds.Contains(to) && (!map || ExpandedMap))
                        ArrowHead(to,(to-from).normalized,tint,map?10:16);
                    from=to;
                }
            }
            // Individual targets matter only while choosing one.
            if (aiming) foreach (var (_,point) in droneContacts)
            {
                var p=SupportScreen(point,map);
                if (!bounds.Contains(p)) continue;
                float size=map ? 7 : 10;
                Dot(p,size+3,ink,true);
                Dot(p,size,white,true);
            }
            // The drone he looks through has no sign in its own picture.
            if (aircraft.HasValue && (map || g.Id!=play.LensDrone)) DroneBadge(aircraft.Value,bounds,map,g.Scouting ? paper : white,ground);
        }

        Vector2? DroneFoot(Vector3 aircraft)
        {
            var at=aircraft.Ground();
            return Place(at.World(Game.Map.GroundHeight(Game.Map.Size.Clamp(at))),out var foot) ? foot : null;
        }

        // Either end can be hidden. Keep the first clear length starting at the aircraft.
        internal static bool DroneStem(Rect bounds,IReadOnlyList<Rect> panels,Vector2 air,Vector2 foot,
            out Vector2 start,out Vector2 end)
        {
            if (!SpanIn(bounds,air,foot,out start,out end)) return false;
            for (int i=0;i<panels.Count;i++)
            {
                if (!SpanIn(Grow(panels[i],2),start,end,out var enter,out var exit)) continue;
                if (enter==start) start=exit;
                else end=enter;
            }
            return (end-start).sqrMagnitude>1;
        }

        void DroneBadge(Vector3 aircraft,Rect bounds,bool map,Color32 symbol,Vector2? projectedFoot=null)
        {
            if (map)
            {
                var point=projectedFoot ?? MapPoint(aircraft.Ground());
                if (!bounds.Contains(point)) return;
                Marked("drones",point,symbol);
                reserved.Add(new Rect(point.x-14,point.y-14,28,28));
                return;
            }

            bool Free(Rect r) => bounds.Contains(r.min) && bounds.Contains(r.max) &&
                (play.InAir ? !AirCovered(r) : Clear(r,panelsOnly:true));
            if ((projectedFoot ?? DroneFoot(aircraft)) is not Vector2 foot) return;
            // Perspective reverses the projected stem as the aircraft crosses behind the lens.
            bool front=Place(aircraft,out var air);
            if (!front) air=foot+(foot-air).normalized*bounds.size.magnitude;
            bool inView=front && Free(new Rect(air,Vector2.one));
            var footBox=new Rect(foot.x-4,foot.y-4,8,8);
            bool showFoot=Free(footBox);
            // Leave the half-metre rotor envelope clear even in a close fly-by.
            float radius=4+.5f*h/play.Rig.SpanAt(aircraft);
            var down=foot-air;
            var model=new Rect(air-Vector2.one*radius,Vector2.one*(2*radius));
            var dir=down.normalized;
            bool separate=!inView || down.magnitude>radius+4;
            if (separate && DroneStem(bounds,play.InAir ? airPanels : fieldPanels,
                inView ? air+dir*radius : air,foot,out var start,out var end))
            {
                bool fades=!showFoot || end!=foot;
                var side=Vector2.Perpendicular(dir);
                if (fades)
                {
                    var edge=end;
                    end=Vector2.MoveTowards(edge,start,44);
                    Fall(end-side,end+side,edge+side,edge-side,shadow);
                    Fall(end-side*.5f,end+side*.5f,edge+side*.5f,edge-side*.5f,Fade(symbol,.6f));
                }
                Trace(start,end,Fade(symbol,.6f),1);
                if (!inView)
                {
                    var tip=start+dir*4;
                    var badge=tip+dir*22;
                    if (!Badge(badge) && !Badge(badge+side*22)) Badge(badge-side*22);
                    ArrowHead(tip,-dir,symbol,8);
                }
            }
            if (separate && showFoot)
            {
                Dot(foot,8,ink,true);
                Dot(foot,6,symbol,true);
            }
            if (!inView) return;
            if (!play.InAir) reserved.Add(model);

            bool Badge(Vector2 p)
            {
                var box=new Rect(p.x-11,p.y-11,22,22);
                if (!Free(box) || !inView && box.Overlaps(footBox)) return false;
                Debug.Assert(!box.Overlaps(inView ? model : footBox),"Drone sign obscures its anchor");
                var a=new Vector2(6,4);
                var b=new Vector2(6,-4);
                Dot(p,22,ink);
                Stroke(p-a,p+a,2,symbol);
                Stroke(p-b,p+b,2,symbol);
                Dot(p-a,5,symbol,true); Dot(p+a,5,symbol,true);
                Dot(p-b,5,symbol,true); Dot(p+b,5,symbol,true);
                if (!play.InAir) reserved.Add(box);
                return true;
            }
            bool Mark(Vector2 side) => Vector2.Dot(side,down)<=radius && Badge(air+side*(radius+12));
            if (!Mark(Vector2.down) && !Mark(Vector2.right) && !Mark(Vector2.left) && !Mark(Vector2.up) && dir!=default)
                Badge(air+dir*((radius+12)/Mathf.Max(Mathf.Abs(dir.x),Mathf.Abs(dir.y))));
        }

        void SupportCaption(Rect bounds,Vector2 spot,string text,Color32 color,Vector2? gun=null)
        {
            float width=Length(text,Letters.Body,Type.Heavy)+20;
            bool PlaceCaption(Vector2 p)
            {
                var r=new Rect(p.x-width/2,p.y-14,width,28);
                if (!bounds.Contains(r.min) || !bounds.Contains(r.max) || !Clear(r)) return false;
                reserved.Add(r);
                Tag(text,p,color,Letters.Body,false,bounds);
                return true;
            }
            // Keep the rising column and the line back to the gun visible.
            if (gun is Vector2 tube)
            {
                float x=Mathf.Sign(spot.x-tube.x)*(width/2+18);
                float y=Mathf.Clamp(4.5f*h/play.Rig.Span,38,100);
                if (PlaceCaption(spot+new Vector2(x,y)) || PlaceCaption(spot+new Vector2(x,-y))) return;
            }
            for (int i=0;i<4;i++)
            {
                var p=spot+(i<2 ? Vector2.up*(i==0?-38:38) : Vector2.right*(i==2?1:-1)*(26+width/2));
                if (PlaceCaption(p)) return;
            }
        }

        static bool EscortsOnly(Section team,VehicleSpec enemy,bool airborne) =>
            team.People[0].Launcher && !airborne && !team.People[0].DirectWeapon(enemy,airborne:airborne);

        // Use the last roll call for readiness, even when the target is live.
        // Another squad seeing it is not proof this weapon has a clear shot.
        internal string FireStatus(Group g,int key,VehicleSpec enemy,Vector2 point,float flightHeight=0) =>
            FireStatus(g,key,enemy,point,out _,flightHeight);

        // Harmless: nothing this unit carries does anything to it, wherever it stands.
        internal string FireStatus(Group g,int key,VehicleSpec enemy,Vector2 point,out bool harmless,float flightHeight=0)
        {
            harmless=false;
            if (g.Reports.IsEmpty) return "No report yet";
            bool airborne=flightHeight>0;
            if (g.Stats.AirLauncher && !airborne && enemy?.Airframe.Radius>0)
                return "It is on the ground, the launcher can't fire";
            if (g.Stats.AirLauncher && airborne && Sighting.Recent(g.Reports[0].At,-1,Game.Ticks))
            {
                if (SpecialistStatus(g) is string issue) return issue;
                if (g.Stats.LauncherDown(Game.Posture(g),g.Reports[0].Building>=0))
                    return "Lying down · Crouch or stand to fire";
            }
            var team=Game.Sections(Game.Viewer)[g.Id];
            bool stale=false, equipped=false, loaded=false, close=false, ready=false, watch=g.Stats.Human && enemy?.Armored==true && !airborne;
            string aim=g.Role==Role.AFT10 ? "Nobody is watching the target" : "Can't see the target";
            for (int i=0;i<g.Reports.Length;i++)
            {
                ref readonly var report=ref g.Reports[i];
                if (!Sighting.Recent(report.At,-1,Game.Ticks)) { stale=true; continue; }
                if (!report.CanReport) continue;
                var member=team.People[i];
                if (!member.CanTargetHeight(airborne)) continue;
                watch&=!member.DirectWeapon(enemy);
                bool direct=member.DirectWeapon(enemy,enemy?.Armored==true && Game.ObservedCrew(key,report.Aperture),airborne);
                if (!direct && (member.ServesLauncher || report.Grenades==0)) continue;
                equipped=true;
                if (direct && (member.LauncherFor(enemy,airborne) ? report.BlastAmmo : report.Ammo)==0 && !(enemy?.Armored==true && !report.Crew.GunnerHurt &&
                    report.Missiles+report.SpareMissiles>0)) continue;
                loaded=true;
                // At people he fires his rifle, and no roof is in its way.
                bool missile=member.Member.AirLauncher && member.LauncherFor(enemy,airborne);
                float d=(point-report.Aperture).sqrMagnitude;
                if (direct ? !member.WithinWeaponRange(enemy,d,g.Stats.Human ? member.RangeSquaredTo(enemy,airborne) : report.WeaponRange*report.WeaponRange) : !Person.InThrowRange(d))
                {
                    if (missile) return Join("Out of range · It reaches ",Metres(report.WeaponRange));
                    continue;
                }
                close=true;
                if (report.Pinned && (!direct || member.Launcher || member.MemberRole==Role.Sniper)) continue;
                if (missile && BlockedLaunch(report,point,flightHeight)) return "Something is in the missile's way";
                ready=true;
                if (g.Role==Role.AFT10)
                {
                    if (report.Focused && report.Shared?.Key==key) aim="Another unit is watching the target";
                    break;
                }
                if (report.Direct?.Key!=key || !Sighting.Recent(report.SawAt,-1,Game.Ticks)) continue;
                aim=report.Focused ? "Tracking" : "Taking aim";
                if (report.Focused) break;
            }
            if (!equipped && stale) return "No report yet";
            harmless=watch || !equipped;
            if (watch) return team.ForcedTarget?.Key==key ? "Watching · Can't hurt it" : "Can't hurt it · Will watch from cover";
            string reason=!equipped ? "No weapon that works against it" : !loaded ? "Out of ammo" :
                !close ? "Out of range" : !ready ? "Pinned" : aim;
            return EscortsOnly(team,enemy,airborne) ? Join("Only the riflemen can fire · ",reason) : reason;
        }

        // MissileLane's first arc, with viewed terrain and no prediction of an unseen velocity.
        bool BlockedLaunch(in PersonReport launcher,Vector2 point,float height)
        {
            var map=Game.Map;
            var port=launcher.Aperture;
            float start=map.ViewedFloor(port)+Skirmish.TorsoHeight(true,launcher.Stance);
            if ((uint)launcher.Building<Buildings.Count && Buildings[launcher.Building] is { } room && room.HasPort(launcher.Post))
                start=room.Foundation+room.Floor+room.Storey(launcher.Post)+room.PortHeight(launcher.Post);
            var from=port.World(start);
            var to=point.World(map.ViewedFloor(point)+height+Skirmish.TorsoHeight(false,default));
            var hit=ShotPath.Toss(map,from,to,ShotPath.Arc(to-from),skipServices:true,viewed:true);
            return hit.Blocked || hit.Outside;
        }

        string LauncherHint(in Sighting seen)
        {
            var team=play.First;
            var reason=FireStatus(team,seen.Key,seen.Vehicle,seen.Position,seen.FlightHeight);
            if (team.Reports.IsEmpty || !Sighting.Recent(team.Reports[0].At,-1,Game.Ticks)) return Join(ContactName(seen)," · ",reason);
            return Join(ContactName(seen)," · ",Metres(Vector2.Distance(team.Reports[0].Aperture,seen.Position)),Join(" · ",reason));
        }

        internal VisibleEnemy? EnemyUnderPointer(out Vector3 center,bool throughSign=false)
        {
            center=default;
            if (play.OverHud && !throughSign || ExpandedMap) return null;
            int? picked=play.View.Pick(play,play.Pointer).enemy;
            if (picked==null)
            {
                var p=ToHud(play.Pointer);
                for (int i=drawnEnemies-1;i>=0;--i)
                {
                    ref var mark=ref enemies[i];
                    if (!mark.CanTarget(p)) continue;
                    var poses=play.View.EnemyPoses;
                    for (int j=0;j<poses.Count;++j)
                        if (poses[j].Key==mark.First) { picked=j; break; }
                    break;
                }
            }
            // Check visibility again. The displayed source may have gone out of sight.
            if (picked is not int index) return null;
            var enemy=play.View.EnemyPoses[index];
            if (!play.View.TargetBounds(enemy.Key,out var body,out var box)) return null;
            center=body.TransformPoint(box.center);
            return enemy;
        }

        internal string TargetName(in VisibleEnemy enemy)
        {
            var name=enemy.Stats.NameFor(Game.EquipmentFaction(enemy.Key));
            return Game.Rules.TeamCount>2 ? Join(Game.Rules.ArmyName(enemy.Side)," · ",name) : name;
        }

        string TargetPreview()
        {
            if (play.DrawingAttack)
            {
                var start=SupportScreen(play.AimPoint,false);
                bool ready=play.TownPlans.Count>0;
                if (SpanIn(FieldArea,start,mouse,out var a,out var b))
                {
                    var color=ready ? friendlyMark : paper;
                    Trace(a,b,ink,6);
                    Trace(a,b,color,3);
                    if (OnField(mouse) && (b-a).sqrMagnitude>28*28) ArrowHead(b,(b-a).normalized,color,14);
                }
                return ready ? "Release to storm it · Esc to cancel" : "Drag to an enemy house or a town";
            }
            if (EnemyUnderPointer(out var at) is not VisibleEnemy enemy)
            {
                bool map=OverChart(play.Pointer);
                if (play.OverHud && !map) return "Click an enemy, a house or the ground";
                var refused=play.FireRefusal(play.MissionPoint);
                TargetMark(SupportScreen(play.MissionPoint,map),refused==null?white:enemyMark,22);
                if (refused==null && play.MissionDanger(play.MissionPoint)) return "Your own are too near · Click to fire anyway";
                return refused ?? (play.CanDragAttack && !map ? "Click to fire here · Drag to a house or town to storm it" : "Click to fire here");
            }
            if (Project(at,out var spot)) TargetMark(spot,white,32);
            else if (OnField(mouse)) TargetMark(mouse,white,32);
            var name=TargetName(enemy);
            if (play.Selection.Count!=1) return Join("Fire at ",name);
            if (play.First.Stats.AirLauncher)
                return play.Picture.TryGetValue(enemy.Key,out var seen) ? LauncherHint(seen) : Join(name," · No report yet");
            if (Game.ClearLaneFor(play.First,enemy.Key) is Vector2 lane && lane!=play.First.Position)
            {
                GroundLine(FieldArea,false,play.First.Position,lane,friendlyMark,1.5f);
                var point=SupportScreen(lane,false);
                if (OnField(point))
                {
                    TargetMark(point,friendlyMark,22);
                    SupportCaption(FieldArea,point,"Clear shot from here",friendlyMark);
                }
            }
            string distance=Metres(Vector2.Distance(play.First.Position,enemy.Motion.Position));
            return Join(Join(name," · ",distance)," · ",FireStatus(play.First,enemy.Key,enemy.Vehicle,enemy.Motion.Position,enemy.Motion.FlightHeight));
        }

        // Where the selected squads keep firing.
        void SuppressedAreas(bool map)
        {
            foreach (var unit in play.Selection)
            {
                if (!Game.CanOrder(unit) || Game.Sections(Game.Viewer)[unit.Id].SuppressArea is not { } area) continue;
                var point=SupportScreen(area.at,map);
                if (map ? chart.Contains(point) : OnField(point)) OrderMark(point,white,map);
            }
        }

        // On the open map a name moves aside for the mark.
        void OrderMark(Vector2 point,Color32 tint,bool map)
        {
            float size=map && !ExpandedMap ? 16 : 32;
            TargetMark(point,tint,size);
            if (map && ExpandedMap) reserved.Add(new Rect(point.x-size*.5f,point.y-size*.5f,size,size));
        }

        void OrderedTarget(bool map)
        {
            SuppressedAreas(map);
            if (selectionInfo.MixedFire || selectionInfo.Fire?.target is not Sighting target) return;
            bool seen=target.At==Game.Ticks && play.View.InSight.Contains(target.Key);
            Vector2 point;
            if (map)
            {
                point=MapPoint(target.Position);
                if (!chart.Contains(point)) return;
            }
            else
            {
                Vector3 at;
                if (seen)
                {
                    if (!play.View.TargetBounds(target.Key,out var body,out var box)) return;
                    at=body.TransformPoint(box.center);
                }
                else at=target.Position.World(Game.Map.Elevation(target.Position)+1);
                if (!Project(at,out point)) return;
            }
            OrderMark(point,seen ? white : muted,map);
        }

        internal string TenthsOfSecond(int value) => Join(Number(value/10),".",TimeLabel.Seconds(value%10));
        string ImpactDelay(int at) => TenthsOfSecond(Mathf.CeilToInt((at-Game.Ticks)*Skirmish.Step*10));

        bool OldMark(Vector2 point)
        {
            bool old=false;
            foreach (var report in play.Picture.Values)
            {
                if ((report.Position-point).sqrMagnitude>Laws.MarkerRadius*Laws.MarkerRadius) continue;
                if (Sighting.Recent(report.At,-1,Game.Ticks) || play.View.InSight.Contains(report.Key)) return false;
                old=true;
            }
            return old;
        }

        void AimReadout(Rect bounds,bool map,Group g,Vector2 point,Vector2 spot,Color32 tint)
        {
            var line=point-g.Position;
            float range=line.magnitude;
            string title=play.MissionSmoke?"SMOKE SCREEN":g.Role==Role.Mortar?"RANGING ROUND":"FIRE MISSION";
            string second=null,other=null;
            var plan=new Skirmish.FirePlan(Game.Map,g.Role,g.Equipment,range,point,ordered:true);
            if (!play.MissionSmoke)
            {
                var barrage=plan.Spread();
                var size=barrage.Sweep;
                if (size!=Vector2.zero)
                {
                    RocketArea(bounds,map,line.normalized,point,size,tint);
                    second="Pattern";
                }
                else
                {
                    var axes=barrage.Axis90;
                    SupportRing(bounds,map,point,axes.x,tint,true,line.normalized,axes.y/axes.x);
                    second="90% spread";
                    size=axes*2;
                }
                other=Join(Number(Mathf.RoundToInt(size.x))," × ",Metres(size.y));
            }
            if (!bounds.Contains(spot)) return;
            bool old=OldMark(point);
            string impact=Join("~",TenthsOfSecond(Mathf.RoundToInt(Game.FirstImpact(g,point,plan)*Skirmish.Step*10)));
            if (!FiringData(bounds,spot,old?"Old mark":title,Metres(range),"First impact",impact,second,other))
                SupportCaption(bounds,spot,Join(old?"Old mark · First impact ":"First impact ",impact),white);
        }

        bool FiringData(Rect bounds,Vector2 aim,string title,string range,string key,string value,string next,string second)
        {
            float Pair(string word,string number,Type face=Type.Book) =>
                Length(word,Letters.Body,face)+Length(number,Letters.Body,Type.Book,.22f)+26+2*Gap;
            float width=Mathf.Max(248,Mathf.Max(Pair(title,range,Type.Heavy),Pair(key,value)));
            if (next!=null) width=Mathf.Max(width,Pair(next,second));
            float extra=Tall(Letters.Body)-17;
            float height=next==null?65+2*extra:89+3*extra;
            for (int i=0;i<4;i++)
            {
                var box=new Rect(i%2==0?aim.x-width-54:aim.x+54,i<2?aim.y-height-30:aim.y+30,width,height);
                if (!bounds.Contains(box.min) || !bounds.Contains(box.max) || !Clear(box)) continue;
                reserved.Add(box);
                Plate(box,smoke,rim);
                float y=box.y+17+extra*.5f;
                Text(title,box.x+13,y,Letters.Body,white,Type.Heavy);
                Code(range,box.xMax-13,y,muted,Letters.Body,Align.Right);
                Block(box.x+12,box.y+32+extra,width-24,1,fieldRule);
                y+=31+extra;
                Text(key,box.x+13,y,Letters.Body,paper);
                Code(value,box.xMax-13,y,white,Letters.Body,Align.Right);
                if (next!=null)
                {
                    y+=23+extra;
                    Text(next,box.x+13,y,Letters.Body,paper);
                    Code(second,box.xMax-13,y,white,Letters.Body,Align.Right);
                }
                return true;
            }
            return false;
        }

        void RocketArea(Rect bounds,bool map,Vector2 bearing,Vector2 target,Vector2 size,Color32 tint)
        {
            var half=size*.5f;
            var across=Vector2.Perpendicular(bearing)*half.x;
            var along=bearing*half.y;
            Vector2 Corner(int i) => target+(i is 1 or 2 ? across : -across)+(i<2 ? along : -along);
            for (int i=0;i<4;i++) GroundLine(bounds,map,Corner((i+3)%4),Corner(i),tint,1.6f);
        }

        void MineMarkers(bool map,Rect bounds)
        {
            bool mini=map && !ExpandedMap;
            bool hover=play.Mode==Tool.Select && (map ? chart.Contains(mouse) : !play.OverHud);
            foreach (var field in Game.Own.MarkedFields)
            {
                var spot=SupportScreen(field.Point,map);
                if (!bounds.Contains(spot) || !map && !OnField(spot)) continue;
                bool own=field.Side==Game.Viewer, warning=field.Burst!=0;
                bool uncertain=field.Uncertain(Game.Viewer,Game.Ticks);
                var tint=warning ? white : uncertain ? white : own ? paper : enemyMark;
                bool danger=false;
                if (hover && field.Contains(play.Aiming ? play.AimPoint : play.MissionPoint))
                    foreach (var unit in play.Selection)
                        if (field.Threatens(unit.Stats.Human,unit.Side)) { danger=true; break; }
                if (mini || map && !ZoomedDistrict)
                {
                    Dot(spot,mini ? 8 : 12,ink);
                    Dot(spot,mini ? 6 : 10,tint,true);
                    if (danger) hint="Danger · Walking here can set off mines";
                    if (mini || !warning) continue;
                }
                else SupportRing(bounds,map,field.Point,Skirmish.Minefields.Radius,tint,uncertain || !field.Armed);
                string label=field.Kind switch
                {
                    FieldOp.AT=>"AT", FieldOp.IED=>"IED", FieldOp.Alarm=>"Alarm",
                    FieldOp.Decoy when own=>"Decoy", FieldOp.AP or FieldOp.Decoy=>"AP",
                    _=>throw new System.InvalidOperationException("No label for "+field.Kind)
                };
                if (uncertain) label=Join("Last seen  ",label);
                bool ours=field.Worker?.Side==Game.Viewer;
                if (ours)
                {
                    label=Join(field.Armed ? "Clearing " : "Setting ",label);
                    if (field.Completed>0) label=Join(label," · ",WorkShare(field));
                }
                else if (field.Worker==null && field.Completed>0 &&
                    (field.Armed ? field.Cleared==Game.Viewer : Game.Relative(field.Side)==1))
                {
                    string what=field.Armed ? Join(field.Name," · ",label) : label;
                    if (hover && !danger && !warning && (field.Armed || own) && field.Contains(play.MissionPoint))
                        hint??=Workplace.GoOn;
                    label=Unfinished(field,what,null);
                }
                else if (!field.Armed) label=Join(Workplace.Unfinished,label);
                int left=warning ? Mathf.CeilToInt((field.Burst-Game.Ticks)*Skirmish.Step) : ours ? Game.Mines.SecondsLeft(field) : 0;
                if (left>0) label=Join(warning ? "IED! Move clear" : label,"  ",TimeLabel.Seconds(left));
                if (danger) label="Danger · The straight way there can set off mines";
                var box=TagBox(label,spot,Letters.Body,bounds);
                if (danger || warning || Clear(box))
                {
                    Tag(label,spot,danger ? white : tint,Letters.Body,bounds:bounds);
                    reserved.Add(box);
                }
            }
        }

        void DrawFront()
        {
            var across=Vector2.Perpendicular(play.MoveFront);
            float wing=0;
            foreach (var place in play.MovePreview)
            {
                if (place.LineSlot is not Vector2 slot) continue;
                wing=Mathf.Max(wing,Mathf.Abs(Vector2.Dot(slot-play.MovePreviewAt,across)));
                var at=MoveScreen(slot);
                if (!OnField(at)) continue;
                Dot(at,7,place.Refusal==null ? paper : white,true);
            }
            var end=across*wing;
            if (SpanIn(FieldArea,MoveScreen(play.MovePreviewAt-end),MoveScreen(play.MovePreviewAt+end),out var a,out var b))
                Trace(a,b,Fade(paper,.7f),2);
        }

        void SupportOverlay(bool map)
        {
            if (!map && play.PlacingLine) DrawFront();
            HudRecon(map);
            if (map==ExpandedMap) HudEw();
            var bounds=map ? chart : new Rect(6,6,w-Side-14,h-12);
            FlightStops(map,bounds);
            if (!map && landing is { Refusal:null }) LandingPreview(false,bounds);
            if (map==ExpandedMap)
                foreach (var at in decoyReports)
                {
                    var point=SupportScreen(at,map);
                    if (!bounds.Contains(point) || !map && !OnField(point)) continue;
                    OrderMark(point,white,map);
                    SupportCaption(bounds,point,StyleOf(DeskUpdate.Decoyed).Label,white);
                }
            foreach (var sighting in play.View.SeenDrones) DroneBadge(sighting.point,bounds,map,enemyMark);
            if (Game.Own.MarkedFields.Count!=0) MineMarkers(map,bounds);
            var g=play.First;
            if (play.Mode==Tool.FieldPoint) g=play.FieldCrew;
            if (g!=null && play.Mode==Tool.FieldPoint && play.FieldChoice==FieldOp.Smoke)
            {
                if (map!=ExpandedMap) return;
                if (g.Stats.Human)
                {
                    foreach (var carrier in Game.Sections(Game.Viewer)[g.Id].People)
                        if (carrier.SmokeReady(Game.Ticks)) SupportRing(bounds,map,carrier.Position,Skirmish.SmokeRange,paper,true);
                }
                else if (g.HasReports)
                {
                    SupportRing(bounds,map,g.Reports[0].Position,Skirmish.SmokeRange,paper,true);
                    if (PointInPlay && fieldRefusal==null)
                        foreach (var at in smokeLandings)
                            SupportRing(bounds,map,at,SmokeCloud.MaxRadius,paper,smoke:true);
                }
                return;
            }
            bool aiming=play.Mode==Tool.AimMission;
            if (aiming) g=play.Gunner;
            if (g==null || !aiming && !ShowSupport(g) || !play.PickingPoint && play.Mode is not (Tool.Select or Tool.ForceTarget)) return;
            var team=Game.Sections(Game.Viewer)[g.Id];
            bool mission=Profile.Indirect(g.Role);
            var origin=SupportScreen(g.Position,map);
            // Keep the unit label and both targeting lines clear of the laid tube and its crew.
            Rect crew=default;
            if (!map && g.Role==Role.Mortar && team.LaidAt>=0 && bounds.Contains(origin))
            {
                var tube=SupportScreen(team.Baseplate,false);
                var lo=Vector2.Min(origin,tube);
                var hi=Vector2.Max(origin,tube);
                foreach (var mark in memberMarks)
                {
                    if (mark.group!=g || mark.apart || !Place(mark.point,out var feet)) continue;
                    lo=Vector2.Min(lo,feet);
                    hi=Vector2.Max(hi,feet);
                }
                float metre=h/play.Rig.Span;
                crew=Grow(Rect.MinMaxRect(lo.x,lo.y-1.92f*metre,hi.x,hi.y),.5f*metre+3);
                reserved.Add(crew);
            }
            void MissionLine(Vector2 to,Color32 tint,float width)
            {
                var from=crew.width>0 && SpanIn(crew,origin,to,out _,out var edge) ? edge : origin;
                var area=bounds;
                if (!map) area.yMin=Mathf.Max(roster.yMax,TrafficTop)+3;
                if (!SpanIn(area,from,to,out var a,out var b)) return;
                if (!map && ticker.width>0 && SpanIn(Grow(ticker,4),a,b,out var entry,out var exit))
                {
                    if (a!=entry) Trace(a,entry,tint,width);
                    a=exit;
                }
                if (a!=b) Trace(a,b,tint,width);
            }
            if (g.Role==Role.Drone)
            {
                if (Game.DronePose(g,play.View.tickFraction,out var aircraft)) FlightOverlay(g,team,bounds,map,aircraft);
                else if (play.Mode==Tool.Patrol) FlightOverlay(g,team,bounds,map,null);
            }
            else if (mission)
            {
                var limits=g.Stats.RangeFor(g.Equipment);
                SupportRing(bounds,map,g.Position,limits.min,white,true);
                var arc=CoversDistrict(g) ? null : SupportRing(bounds,map,g.Position,limits.max,white);
                RangeCaption(bounds,map,arc,"Range ",map && !ExpandedMap ? Metres(limits.max) :
                    MissionReach(g.Stats,g.Equipment),white);
                if (play.Mode==Tool.AimMission)
                {
                    if (!play.OverHud || OverChart(play.Pointer))
                    {
                        var point=play.MissionPoint;
                        var preview=SupportScreen(point,map);
                        string error=play.MissionError(point);
                        var tint=MissionTint(error);
                        MissionLine(preview,tint,2);
                        if (error==null && !Game.OffRange(g,point) && map==chart.Contains(mouse) && (!map || ExpandedMap))
                            AimReadout(bounds,map,g,point,preview,tint);
                        if (map && !chart.Contains(mouse) && bounds.Contains(preview)) TargetMark(preview,tint,14);
                    }
                    if (!map && bounds.Contains(origin))
                    {
                        Dot(origin,32,ink);
                        UnitSign(g.Stats,origin,Signs.Middle,white);
                    }
                }
            }
            else if (SpecialistStatus(g)==null)
            {
                float reach=g.Reports[0].WeaponRange;
                var arc=SupportRing(bounds,map,g.Reports[0].Aperture,reach,paper,true);
                RangeCaption(bounds,map,arc,"Range ",Metres(reach),paper);
            }

            if (team.ForcedTarget.HasValue || play.Mode is Tool.ForceTarget or Tool.DroneStrike ||
                g.FlightState==DroneState.Diving) return;
            if (g.Role==Role.Drone && g.Scouting) return;
            var report=SupportReport(g);
            var fire=Game.MissionDisplay(g);
            if ((mission ? fire.point : report?.Position) is not Vector2 location) return;
            var spot=SupportScreen(location,map);
            var color=mission ? white : paper;
            bool mini=map && !ExpandedMap;
            if (mission) MissionLine(spot,color,mini?1.5f:2);
            if (bounds.Contains(spot) && (map || OnField(spot)))
            {
                float size=mini?17:34;
                TargetMark(spot,color,size);
                if (!mini && !(mission && play.Mode==Tool.AimMission))
                {
                    string caption=mission ? Join(MissionLabel(g,team,fire.ordered),GridName(location)) :
                        Join("Report · ",TimeLabel.Seconds(ReportAge(report.Value.At))," ago");
                    if (mission && fire.firstImpact>Game.Ticks)
                    {
                        bool salvo=fire.lastImpact>fire.firstImpact;
                        var next=ImpactDelay(fire.firstImpact);
                        if (!FiringData(bounds,spot,"IN FLIGHT",Metres(Vector2.Distance(location,g.Position)),
                            salvo?"Next impact":"Impact",next,salvo?"Last impact":null,salvo?ImpactDelay(fire.lastImpact):null))
                            SupportCaption(bounds,spot,Join("Impact in ",next),color);
                    }
                    else SupportCaption(bounds,spot,caption,color,mission && !map ? origin : null);
                }
                reserved.Add(new Rect(spot.x-size*.6f,spot.y-size*.6f,size*1.2f,size*1.2f));
            }
            else if (!map) SupportEdge(bounds,spot,mission?"Target":"Report",color);
        }

        void SupportEdge(Rect bounds,Vector2 spot,string label,Color32 color)
        {
            float top=Mathf.Max(ticker.yMax,companyHidden?fieldControls.yMax:roster.yMax);
            var safe=Rect.MinMaxRect(25,top+10,w-Side-28,card.y-30);
            if (safe.height<=0 || !SpanIn(safe,safe.center,spot,out _,out var edge)) return;
            var direction=(spot-safe.center).normalized;
            ArrowHead(edge,direction,color,19);
            SupportCaption(bounds,edge-direction*22,label,color);
        }
    }
}
