using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One selection layer, shared by the terrain, minimap and district map.
    public sealed partial class FieldHud
    {
        readonly List<(int key,Vector2 position)> droneContacts=new(16);
        string Metres(float distance) => Phrase("{0} m",Mathf.RoundToInt(distance));
        string MissionReach(Profile unit) => Join(Number(Mathf.RoundToInt(unit.MinRange)),"–",Metres(unit.MaxRange));
        Color32 MissionTint(string error) => error!=null ? accent : play.MissionSmoke ? ice : amber;
        static string MissionLabel(Group g,Section team,bool ordered) =>
            team.Mission is { Smoke:true } shot && shot.Serial==g.Issued ? "Smoke  " : ordered ? "Your target  " : "Auto target  ";
        static readonly string droneView=$"{VehicleLibrary.DroneRadius:0} m";
        static readonly string DroneReach=$"{droneView} radius";
        const string DistrictReach="In range outside the red ring";

        bool CoversDistrict(Group g)
        {
            var center=g.Position;
            var corner=new Vector2(Mathf.Max(center.x,Game.Map.Width-center.x),Mathf.Max(center.y,Game.Map.Height-center.y));
            return corner.sqrMagnitude<=g.Stats.MaxRange*g.Stats.MaxRange;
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
            if (g.Role is Role.Sniper or Role.AntiArmor && g.HasReports)
                foreach (ref readonly var member in g.Reports)
                {
                    // A rifleman's contact is not the launcher's firing report.
                    if (g.Role==Role.AntiArmor && member.Key!=g.Reports[0].Key) continue;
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
            var g=play.First;
            if (g==null || g.Role!=Role.Drone || !ShowSupport(g) || !g.Scouting) return;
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
            bool map=chart.Contains(cursor);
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

        Vector2 SupportScreen(Vector2 point,bool map)
        {
            if (map) return MapPoint(point);
            // Segments are clipped by the caller, including endpoints behind a panel.
            Place(point.World(Game.Map.Elevation(Game.Map.Size.Clamp(point))+.25f),out var p);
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

        Vector2? SupportRing(Rect bounds,bool map,Vector2 center,float radius,Color32 tint,bool dashed=false)
        {
            var district=new Rect(0,0,Game.Map.Width,Game.Map.Height);
            var previous=center+Vector2.right*radius;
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
                var point=center+direction*radius;
                bool nextInside=district.Contains(point);
                var b=nextInside ? SupportScreen(point,map) : default;
                var u=previous;
                var v=point;
                if ((!dashed || i%3!=0) && (inside && nextInside ||
                    SpanIn(district,previous,point,out u,out v)))
                {
                    var from=inside ? a : SupportScreen(u,map);
                    var to=nextInside ? b : SupportScreen(v,map);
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
        // The minimap is too small for the full interval; it shows only the outer distance.
        void RangeCaption(Rect bounds,bool map,Vector2? arc,string kind,string distance,string outer,Color32 tint,bool district=false)
        {
            const int miniSize=12,fieldSize=16;
            bool mini=map && !ExpandedMap;
            int size=mini ? miniSize : fieldSize;
            string text=mini ? outer : district ? Join(distance,"  /  ",DistrictReach) :
                Join(kind,distance,arc.HasValue ? null : "  /  Edge off screen");
            float half=Length(text,size,Type.Heavy)*.5f+size;
            if (!map) bounds.yMin=roster.yMax;
            for (int i=0;i<3;i++)
            {
                if (i==0 && (!arc.HasValue || mini)) continue;
                Vector2 p;
                if (i==0) p=arc.Value;
                else if (map) p=new Vector2(bounds.center.x,i==1 ? bounds.yMax-size : bounds.y+size*3);
                else
                {
                    // Fit below the actual alert stack or try the opposite edge.
                    float x=i==1 ? bounds.x : bounds.xMax-half*2;
                    var (top,bottom)=PanelClearance(x,half*2,6);
                    if (bottom-top<size*2) continue;
                    p=new Vector2(x+half,Mathf.Clamp(bounds.y+size*2,top+size,bottom-size));
                }
                var box=new Rect(p.x-half,p.y-size,half*2,size*2);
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
                return Join(MemberJob(g.Stats.Member(0))," unavailable");
            return g.Reports[0].Ammo==0 ? "Out of ammo" : null;
        }

        void SupportLegend(Rect slot,Group g)
        {
            bool indirect=Profile.Indirect(g.Role),drone=g.Role==Role.Drone;
            string issue=indirect || drone ? null : SpecialistStatus(g);
            string title=indirect ? Join(g.Stats.NameFor(Game.Own.Faction),"  /  ",MissionReach(g.Stats)) :
                drone ? Join("Drone  /  ",DroneReach,g.Scouting ? Phrase("  /  {0} in view",droneContacts.Count) : null) :
                issue ?? Join(g.Stats.NameFor(Game.Own.Faction),"  /  ",Metres(g.Reports[0].WeaponRange));
            bool diving=play.Mode==Tool.DroneStrike || g.FlightState==DroneState.Diving;
            string first=diving ? "One-way dive" : indirect ? "Red dashes   Too close" :
                g.Role==Role.AntiArmor ? Join("Effective   ",Metres(Person.AntiArmorEffective)) : !drone ? "Dashed ring   Range" :
                g.Scouting ? "White dashes   Patrol" : Activity(g);
            string second=diving ? g.Scouting ? "Click a marked enemy" : "Gold line   Target" :
                indirect ? Game.MissionPoint(g)==null && CoversDistrict(g) ? DistrictReach : "Gold line   Target" :
                drone ? "Small rings   In view" : "White ring   Last report";
            float step=Mathf.Min(23,slot.height/4);
            void Line(string text,float row,Color32 tint) =>
                Text(text,slot.center.x,slot.center.y+row*step,15,tint,Type.Heavy,Align.Center,max:slot.width-8);
            Line(title,-1.5f,white);
            if (issue==null) Line(first,-.5f,indirect?accent:drone?paper:ice);
            Line(second,.5f,indirect?amber:drone?ice:paper);
            Line("M to close",1.5f,quiet);
        }

        void FlightOverlay(Group g,Section team,Rect bounds,bool map,Vector2 origin,Vector3 aircraft)
        {
            var ground=SupportScreen(aircraft.Ground(),map);
            var air=ground;
            if (!map) Place(aircraft,out air);
            bool picking=play.Mode==Tool.Patrol;
            bool aiming=play.Mode==Tool.DroneStrike;
            bool diving=g.FlightState==DroneState.Diving;
            bool preview=picking && (!play.OverHud || chart.Contains(mouse));
            if (picking) SupportRing(bounds,map,team.Position,VehicleLibrary.DroneLink,amber,true);
            var center=preview ? play.MissionPoint : team.DroneTask==Patrol.Local ? team.Position : team.PatrolCenter;
            var tint=preview && Game.PatrolError(g,center)!=null ? accent : preview ? ice : white;
            bool hover=preview ? play.ShiftHeld : team.DroneTask==Patrol.Hover;
            if (diving || !aiming && g.Scouting && (preview || team.DroneTask!=Patrol.Local))
            {
                if (diving) { center=team.PatrolCenter; tint=amber; }
                var mark=SupportScreen(center,map);
                if (bounds.Contains(mark))
                {
                    TargetMark(mark,tint,map && !ExpandedMap ? 8 : 19);
                    reserved.Add(new Rect(mark.x-17,mark.y-17,34,34));
                }
                if (SpanIn(bounds,air,mark,out var a,out var b)) Trace(a,b,tint,1.4f);
            }
            if (g.Scouting)
            {
                var arc=SupportRing(bounds,map,aircraft.Ground(),VehicleLibrary.DroneRadius,ice);
                RangeCaption(bounds,map,arc,"View ",droneView,droneView,ice);
            }
            if (!hover && !aiming && !diving && g.FlightState!=DroneState.Recalling)
            {
                Vector2 ProjectLoop(int step) => SupportScreen(Game.DroneLoop(center,step*Mathf.PI/24),map);
                var from=ProjectLoop(0);
                for(int i=1;i<=48;i++)
                {
                    var to=ProjectLoop(i);
                    if (i%2==1 && SpanIn(bounds,from,to,out var a,out var b)) Trace(a,b,Fade(tint,.8f),1.6f);
                    if (i==5 && bounds.Contains(to) && (!map || ExpandedMap))
                        ArrowHead(to,(to-from).normalized,tint,map?10:16);
                    from=to;
                }
            }
            if (SpanIn(bounds,origin,ground,out var first,out var last)) Trace(first,last,ice,1.4f);
            if (!map && SpanIn(bounds,ground,air,out var foot,out var top)) Trace(foot,top,white,1.5f);
            foreach (var (_,point) in droneContacts)
            {
                var p=SupportScreen(point,map);
                if (!bounds.Contains(p)) continue;
                float size=aiming ? map ? 7 : 10 : map ? ExpandedMap ? 24 : 14 : 45;
                Dot(p,size+3,ink,true);
                Dot(p,size,aiming ? amber : ice,true);
            }
            if (bounds.Contains(air))
            {
                float size=map && !ExpandedMap ? 16 : 24;
                if (!map && play.Rig.Span<18) Dot(air,40,tint,true);
                else
                {
                    Dot(air,size+5,ink);
                    Icon(Insignia(g.Role),air.x-size/2,air.y-size/2,size,g.Scouting?ice:amber);
                }
                reserved.Add(new Rect(air.x-14,air.y-14,28,28));
            }
        }

        void SupportCaption(Rect bounds,Vector2 spot,string text,Color32 color,Vector2? gun=null)
        {
            float width=Length(text,16,Type.Heavy)+20;
            bool PlaceCaption(Vector2 p)
            {
                var r=new Rect(p.x-width/2,p.y-14,width,28);
                if (!bounds.Contains(r.min) || !bounds.Contains(r.max) || !Clear(r)) return false;
                reserved.Add(r);
                Tag(text,p,color,16,false,bounds);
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

        static bool EscortsOnly(Section team,Profile enemy) =>
            team.People[0].Launcher && !team.People[0].DirectWeapon(enemy);

        // Use the last roll call for readiness, even when the target is live.
        // Another squad seeing it is not proof this weapon has a clear shot.
        internal string FireStatus(Group g,int key,Profile enemy,Vector2 point)
        {
            if (!g.HasReports) return "Awaiting report";
            var team=Game.Sections(Game.Viewer)[g.Id];
            bool stale=false, equipped=false, loaded=false, close=false, ready=false;
            string aim="No direct sighting reported";
            for (int i=0;i<g.Reports.Length;i++)
            {
                ref readonly var report=ref g.Reports[i];
                if (!Sighting.Recent(report.At,-1,Game.Ticks)) { stale=true; continue; }
                if (!report.CanReport) continue;
                var member=team.People[i];
                bool direct=member.DirectWeapon(enemy);
                if (!direct && (member.Launcher || report.Grenades==0)) continue;
                equipped=true;
                if (direct && report.Ammo==0) continue;
                loaded=true;
                float d=(point-report.Aperture).sqrMagnitude;
                if (direct ? d>report.WeaponRange*report.WeaponRange : !Person.InThrowRange(d)) continue;
                close=true;
                if (report.Pinned && (!direct || member.Launcher || member.MemberRole==Role.Sniper)) continue;
                ready=true;
                if (report.Direct?.Key!=key || !Sighting.Recent(report.SawAt,-1,Game.Ticks)) continue;
                aim=report.Focused ? "Tracking" : "Awaiting aim";
                if (report.Focused) break;
            }
            if (!equipped && stale) return "Awaiting report";
            string reason=!equipped ? "No suitable weapon" : !loaded ? "Out of ammo" :
                !close ? "Out of range" : !ready ? "Pinned" : aim;
            return EscortsOnly(team,enemy) ? Join("Escorts only  /  ",reason) : reason;
        }

        internal VisibleEnemy? EnemyUnderPointer(out Vector3 center)
        {
            center=default;
            if (play.OverHud || play.View.Pick(play,play.Pointer).enemy is not int index) return null;
            var enemy=play.View.EnemyPoses[index];
            if (!play.View.TargetBounds(enemy.Key,out var body,out var box)) return null;
            center=body.TransformPoint(box.center);
            return enemy;
        }

        internal string TargetName(in VisibleEnemy enemy)
        {
            var name=enemy.Stats.NameFor(Game.Of(enemy.Side).Faction);
            return Game.Rules.TeamCount>2 ? Join(MatchRules.TeamName(enemy.Side)," / ",name) : name;
        }

        string TargetPreview()
        {
            if (EnemyUnderPointer(out var at) is not VisibleEnemy enemy)
            {
                if (!play.OverHud && OnField(mouse)) TargetMark(mouse,white,22);
                return "Click a visible enemy   /   Esc to cancel";
            }
            if (Project(at,out var spot)) TargetMark(spot,amber,32);
            else if (OnField(mouse)) TargetMark(mouse,amber,32);
            var name=TargetName(enemy);
            if (play.Selection.Count!=1) return Join("Force target  /  ",name);
            string distance=Metres(Vector2.Distance(play.First.Position,enemy.Motion.Position));
            return Join(Join(name,"  /  ",distance),"  /  ",FireStatus(play.First,enemy.Key,enemy.Stats,enemy.Motion.Position));
        }

        void OrderedTarget(bool map)
        {
            if (mixedFire || fireOrder?.target is not Sighting target) return;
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
            TargetMark(point,seen ? amber : quiet,map && !ExpandedMap ? 16 : 32);
        }

        void RocketArea(Rect bounds,bool map,Role role,Vector2 from,Vector2 target,Color32 tint)
        {
            var bearing=(target-from).normalized;
            var half=Skirmish.RocketPattern(role)*.5f;
            var across=Vector2.Perpendicular(bearing)*half.x;
            var along=bearing*half.y;
            var district=new Rect(0,0,Game.Map.Width,Game.Map.Height);
            Vector2 Corner(int i) => target+(i is 1 or 2 ? across : -across)+(i<2 ? along : -along);
            var last=Corner(3);
            for (int i=0;i<4;i++)
            {
                var next=Corner(i);
                if (SpanIn(district,last,next,out var u,out var v) &&
                    SpanIn(bounds,SupportScreen(u,map),SupportScreen(v,map),out var a,out var b))
                    Trace(a,b,tint,1.6f);
                last=next;
            }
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
                var tint=warning ? accent : uncertain ? amber : own ? ice : accent;
                bool danger=false;
                if (hover && field.Contains(play.Aiming ? play.AimPoint : play.MissionPoint))
                    foreach (var unit in play.Selection)
                        if (field.Threatens(unit.Stats.Human,unit.Side)) { danger=true; break; }
                if (mini || map && !ZoomedDistrict)
                {
                    Dot(spot,mini ? 8 : 12,ink);
                    Dot(spot,mini ? 6 : 10,tint,true);
                    if (danger) hint="Danger / Moving onto this marker can trigger mines";
                    if (mini || !warning) continue;
                }
                else SupportRing(bounds,map,field.Point,Skirmish.MineRadius,tint,uncertain || !field.Armed);
                string label=field.Kind switch
                {
                    MineOrder.AT=>"AT", MineOrder.IED=>"IED", MineOrder.Alarm=>"Alarm",
                    MineOrder.Decoy when own=>"Decoy", _=>"AP"
                };
                if (uncertain) label=Join("Last seen  ",label);
                if (field.Worker?.Side==Game.Viewer)
                    label=Join(field.Armed ? "Clearing " : "Setting ",label);
                int due=warning ? field.Burst : field.Worker?.Side==Game.Viewer ? field.Finish : 0;
                if (due>0) label=Join(warning ? "IED! Move clear" : label,
                    Phrase("  {0}s",Mathf.CeilToInt((due-Game.Ticks)*Skirmish.Step)));
                if (danger) label="Danger / Direct move can trigger mines";
                var box=TagBox(label,spot,14,bounds);
                if (danger || warning || Clear(box))
                {
                    Tag(label,spot,danger ? accent : tint,14,bounds:bounds);
                    reserved.Add(box);
                }
            }
        }

        void SupportOverlay(bool map)
        {
            HudRecon(map);
            if (map==ExpandedMap) HudEw();
            var bounds=map ? chart : new Rect(6,6,w-Side-14,h-12);
            if (Game.Own.MarkedFields.Count!=0) MineMarkers(map,bounds);
            var g=play.First;
            if (g!=null && play.Mode==Tool.FieldPoint && play.FieldChoice==FieldOp.Smoke)
            {
                if (map==ExpandedMap)
                    foreach (var carrier in Game.Sections(Game.Viewer)[g.Id].People)
                        if (carrier.SmokeReady(Game.Ticks))
                            SupportRing(bounds,map,carrier.Position,Skirmish.SmokeRange,ice,true);
                return;
            }
            if (g==null || !ShowSupport(g) || !play.PickingPoint && play.Mode is not (Tool.Select or Tool.ForceTarget)) return;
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
                if (Game.DronePose(g,1,out var aircraft)) FlightOverlay(g,team,bounds,map,origin,aircraft);
            }
            else if (mission)
            {
                SupportRing(bounds,map,g.Position,g.Stats.MinRange,accent,true);
                bool district=CoversDistrict(g);
                var arc=district ? null : SupportRing(bounds,map,g.Position,g.Stats.MaxRange,amber);
                RangeCaption(bounds,map,arc,"Range ",MissionReach(g.Stats),Metres(g.Stats.MaxRange),amber,district);
                if (play.Mode==Tool.AimMission)
                {
                    if (!play.OverHud || chart.Contains(mouse))
                    {
                        var point=play.MissionPoint;
                        var preview=SupportScreen(point,map);
                        string error=play.MissionError(point);
                        var tint=MissionTint(error);
                        MissionLine(preview,tint,2);
                        if (Profile.RocketBattery(g.Role) && error==null && (!map || ExpandedMap))
                            RocketArea(bounds,map,g.Role,g.Position,point,tint);
                        if (map && !chart.Contains(mouse) && bounds.Contains(preview)) TargetMark(preview,tint,14);
                    }
                    if (!map && bounds.Contains(origin))
                    {
                        Dot(origin,32,ink);
                        Icon(Insignia(g.Role),origin.x-12,origin.y-12,24,white);
                    }
                }
            }
            else if (SpecialistStatus(g)==null)
            {
                float reach=g.Reports[0].WeaponRange;
                var arc=SupportRing(bounds,map,g.Reports[0].Aperture,reach,ice,true);
                string distance=Metres(reach);
                RangeCaption(bounds,map,arc,"Range ",distance,distance,ice);
            }

            if (team.ForcedTarget.HasValue || play.Mode is Tool.ForceTarget or Tool.DroneStrike ||
                g.FlightState==DroneState.Diving) return;
            var report=SupportReport(g);
            var fire=Game.MissionDisplay(g);
            if ((mission ? fire.point : report?.Position) is not Vector2 location) return;
            var spot=SupportScreen(location,map);
            var color=mission ? amber : paper;
            bool mini=map && !ExpandedMap;
            if (mission) MissionLine(spot,color,mini?2:3.5f);
            if (bounds.Contains(spot) && (map || OnField(spot)))
            {
                float size=mini?17:34;
                bool live=false;
                if (g.Role==Role.Drone)
                    foreach (var contact in droneContacts)
                        if (contact.key==report?.Key && (SupportScreen(contact.position,map)-spot).sqrMagnitude<size*size) { live=true; break; }
                if (!live) TargetMark(spot,color,size);
                if (!mini)
                {
                    string caption=mission ? Join(MissionLabel(g,team,fire.ordered),GridName(location)) :
                        live ? "In view" : Phrase("Report  /  {0}s ago",ReportAge(report.Value.At));
                    SupportCaption(bounds,spot,caption,live?ice:color,mission && !map ? origin : null);
                }
                reserved.Add(new Rect(spot.x-size*.6f,spot.y-size*.6f,size*1.2f,size*1.2f));
            }
            else if (!map)
            {
                float top=Mathf.Max(ticker.yMax,companyHidden?fieldControls.yMax:roster.yMax);
                var safe=Rect.MinMaxRect(25,top+10,w-Side-28,card.y-30);
                if (safe.height>0 && SpanIn(safe,safe.center,spot,out _,out var edge))
                {
                    var direction=(spot-safe.center).normalized;
                    ArrowHead(edge,direction,color,19);
                    SupportCaption(bounds,edge-direction*22,mission?"Target":"Report",color);
                }
            }
        }
    }
}
