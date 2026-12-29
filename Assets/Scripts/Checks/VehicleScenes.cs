#if !UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static IEnumerator ConvoyRoute()
        {
            if (Flag("-wreck-lane")) yield return Detour();
            else
            {
                yield return Departure();
                yield return Convoy();
            }
        }

        static IEnumerator Departure()
        {
            var truck=game.Inbound;
            string map=game.Map.Layout.Id.ToString();
            game.AdvanceUntil(1400,()=>truck.State==Freight.Homebound && truck.OnMap);
            Require(truck.State==Freight.Homebound && truck.OnMap ? null : "No departure");
            game.AdvanceUntil(220,()=>!game.Map.Size.Inside(truck.Position,6));
            yield return CenterFor(truck.Position,5,true);
            Save(map+"Departure");
            game.AdvanceUntil(220,()=>!truck.OnMap);
            yield return Frames(12);
            Require(truck.Visible && !truck.OnMap && truck.Speed>0 ? null : "Vehicle vanished at the edge");
            Save(map+"Beyond");
        }

        static IEnumerator Detour()
        {
            yield return CleanView();
            var axis=rig.Right;
            var reach=axis*25;
            var center=game.DetourSite(axis);
            var truck=game.StageCheck(1,Role.Hauler,center).Leader;
            var driver=game.StageCheck(1,Role.Hauler,center-reach).Leader;
            truck.Facing=driver.Facing=axis;
            var goal=center+reach;
            var focus=center-reach*.5f;
            yield return FrameFor(focus,23,6);
            Require(driver.Accept(game.Map,goal,1) ? null : "Detour order refused");

            const int frames=30*18;
            int frame=0;
            float offset=0;
            void Observe()
            {
                if (++frame==30)
                {
                    Require(truck.Mobile && truck.Position==center && driver.Velocity.sqrMagnitude>0
                        ? null : "Detour needs a stationary truck and a moving follower");
                    truck.Wound(false,game.Ticks);
                }
                var delta=driver.Position-center;
                // Tighten on the pass, keeping both trucks in frame on approach and exit.
                focus=Vector2.Lerp(focus,(center+field.View.FilmPosition(driver))*.5f,.16f);
                rig.Frame(focus,15+Mathf.Abs(Vector2.Dot(focus-center,axis))*.64f);
                if (frame<30) return;
                Require(!Routes.Overlap(Role.Hauler,driver.Position,driver.Facing,Role.Hauler,truck.Position,truck.Facing)
                    ? null : $"Detour clipped the wreck at frame {frame}, {driver.Position}");
                if (Mathf.Abs(Vector2.Dot(delta,axis))<1)
                    offset=Mathf.Max(offset,Mathf.Abs(Vector2.Dot(delta,rig.North)));
            }
            yield return Recording("Detour",frames,1,Observe);
            Debug.Log($"Detour: {frame} frames at 30 fps, offset {offset:F2} m, finish {driver.Position}, goal {goal}");
            Require(offset>=2.98f && !driver.Walking && (driver.Position-goal).sqrMagnitude<.25f &&
                truck.Position==center && !truck.Mobile ? null : "Hauler did not clear the wreck and arrive");
        }

        static IEnumerator Convoy()
        {
            var axis=rig.Right;
            var center=game.OpenField(axis);
            var column=new Section[4];
            for (int i=0;i<4;i++) column[i]=game.StageCheck(1,Role.Tank,center-axis*(48+i*11));
            // Orders go to units the command post has heard from.
            game.AdvanceTicks(60);
            for (int i=0;i<4;i++)
            {
                if (!game.Map.Routes.Nearest(center+axis*(62-i*11),Travel.Wheel,out var goal,12)) goal=center+axis*(62-i*11);
                Require(game.Move(game.Groups[column[i].Id],goal) ? null : $"convoy order to {goal} refused");
            }
            rig.Center(center,true);
            int notches=Mathf.RoundToInt(Mathf.Log(52/rig.Span)/Mathf.Log(1.16f));
            var middle=lens.pixelRect.center;
            if (notches!=0) rig.Steer(1/60f,new CameraInput{ Wheel=-notches, Pointer=middle });
            var start=column[0].Position;
            yield return Recording("Convoy",30*24,240);
            Require(Vector2.Distance(column[0].Position,start)>30 ? null : $"the convoy did not drive past {center}");
        }

        // Two simultaneous move orders, one fixed shot. -capture-detail writes Footage/Mixed.mjpeg.
        static IEnumerator Mixed()
        {
            var road=Vector2.right*12;
            var walk=Vector2.up*8;
            var center=game.OpenField(Vector2.right,p=>game.Map.Routes.OpenSegment(p-road,p+road,Travel.Wheel) &&
                game.Map.Routes.OpenSegment(p-walk,p+walk,Travel.Foot));
            var truck=game.StageCheck(1,Role.Hauler,center-road,"Freight");
            var squad=game.StageCheck(1,Role.Line,center-walk,"Brook");
            var driver=truck.Leader;
            rig.Inspect(center,false);
            yield return CleanView();
            yield return Frames(60);
            // Leave room for the full truck at both ends of the crossing.
            rig.Steer(1/60f,new CameraInput { Wheel=-1, Pointer=new Vector2(target.width,target.height)*.5f });
            Require(field.Minimal && driver.Position.x<center.x-10 && squad.People.All(p=>p.Position.y<center.y-3)
                ? null : "mixed: bad framing or starting positions");
            Require(game.Move(game.Groups[truck.Id],center+road) && game.Move(game.Groups[squad.Id],center+walk)
                ? null : "mixed: move refused");

            bool OnCamera(Section team,int index)
            {
                var body=GameObject.Find($"{team.Call} {index+1}");
                return body && Drawn(body.transform);
            }
            using var film=DetailFilm.Open("Mixed");
            int tick=game.Ticks, together=0;
            bool drove=false, crossed=false, visible=false;
            float clearance=float.MaxValue;
            // A driver may let the men across first. It ends once everybody is through.
            bool Cleared() => driver.Position.x>center.x+8 && squad.People.All(p=>p.Position.y>center.y+2);
            for (int frame=0;frame<60*40 && !Cleared();frame++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
                if (game.Ticks==tick) continue;
                Require(game.Ticks==tick+1 ? null : "mixed: skipped a movement tick");
                tick=game.Ticks;
                // Across the way they walk. He may swing round them on either side.
                drove|=driver.Previous.x<center.x && driver.Position.x>=center.x && Mathf.Abs(driver.Position.y-center.y)<walk.y;
                bool moving=false;
                for (int i=0;i<squad.People.Length;i++)
                {
                    var p=squad.People[i];
                    crossed|=p.Previous.y<center.y && p.Position.y>=center.y && Mathf.Abs(p.Position.x-center.x)<4;
                    var d=p.Position-driver.Position;
                    // Use the hauler's full runtime length at the end-of-tick pose, not the pre-move snapshot.
                    float along=Mathf.Abs(Vector2.Dot(d,driver.Facing));
                    float side=Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(driver.Facing)));
                    clearance=Mathf.Min(clearance,Mathf.Max(along-driver.Driver.HalfLength,side-1.45f));
                    if (d.sqrMagnitude>49 || driver.Position.x-driver.Previous.x<.5f*Skirmish.Step ||
                        p.Position.y-p.Previous.y<.5f*Skirmish.Step) continue;
                    moving=true;
                    if (!visible) visible=OnCamera(truck,0) && OnCamera(squad,i);
                }
                if (moving) ++together;
            }
            int through=squad.People.Count(p=>p.Position.y>center.y+2);
            Debug.Log($"MIXED {center}: {together} ticks moving together, min hull clearance {clearance:F3} m, truck {driver.Position}, {through}/{squad.People.Length} across");
            Require(drove && crossed && together>=10 && visible ? null : "mixed: no visible simultaneous crossing");
            Require(clearance>=0 ? null : $"mixed: walker entered truck by {-clearance:F3} m");
            Require(driver.Position.x>center.x+8 && through==squad.People.Length ? null : "mixed: traffic did not clear");
        }
    }
}
#endif
