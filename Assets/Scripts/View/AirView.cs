using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        // Only orders cross the wire. Two commanders can watch the same
        // sortie at different magnifications, or stay on the field.
        int airTicket;
        OrderBatch airRequest;
        Vector2 airOffset, airAnchor, airDragStart;
        bool airDragging, centering;
        float airGoal,irisOpened;
        internal int AirSelection { get; private set; }=-1;
        internal Vector3? AirImpact { get; private set; }
        internal bool AirFollowing { get; private set; }
        internal bool InAir => airTicket!=0;
        internal bool Infrared { get; private set; }
        internal bool AirPending => airRequest?.Pending==true;
        internal float AirSpan { get; private set; }
        internal float AirTick => Game.Ticks+remainder/Skirmish.Step;
        internal float AirProgress => Mathf.Clamp01((AirTick-Game.Own.Air.Arrival)/Sortie.Duration);
        // Leave a sixth of the picture above and below the orbit for the readouts.
        const float AirClose=10, AirWide=3*Sortie.Radius, StationSpan=68;
        internal float AirMagnification => AirWide/AirSpan;
        internal float AirZoomFraction => Mathf.Log(AirMagnification)/Mathf.Log(AirWide/AirClose);
        // The scout team whose drone's picture stands where the field was. It is for looking: the side's own contacts on the
        // ground the drone sees, and no orders from a click.
        Group lensTeam;
        float lensFocal;
        // The patrol cameras' wide and long lens, mm on the 24 mm gate of the other pictures (docs/FORMULAS.md, "Patrol cameras").
        const float WideLens=24, LongLens=162;
        internal bool Scoping => lensTeam!=null;
        internal int LensDrone => lensTeam?.Id ?? -1;
        bool DroneFlies(Group team) => team.Stats.PilotsDrone && team.Scouting && Game.DronePose(team,1,out _);

        void ToggleDroneView()
        {
            if (Scoping) { CloseDroneView(); return; }
            var team=First;
            if (Modal || InAir || team==null || !DroneFlies(team)) return;
            Cancel();
            BeginNavigation();
            (lensTeam,lensFocal)=(team,WideLens);
            video.Picture.Cut();
            LensSound();
        }

        void CloseDroneView()
        {
            if (!Scoping) return;
            lensTeam=null;
            video.AirLook(false,false);
            Rig.EndSurveyShot();
        }

        // A pan leaves the picture, as it leaves Follow. The wheel zooms the drone's lens, not the view under it.
        void SteerLens(CameraInput input,float dt)
        {
            if (input.Pan!=Vector2.zero || input.Grab) { CloseDroneView(); return; }
            float zoom=.18f*Mathf.Clamp(input.Wheel,-3,3)+2.4f*dt*input.KeyZoom;
            lensFocal=Mathf.Clamp(lensFocal*Mathf.Exp(zoom*Rig.ZoomSpeed),WideLens,LongLens);
        }

        // From where the drone is, on what it circles over: the marked spot, or its crew. Its gimbal holds that as it flies round.
        void DroneShot()
        {
            if (!Game.DronePose(lensTeam,remainder/Skirmish.Step,out var eye,drift:false)) return;
            var team=Game.Sections(lensTeam.Side)[lensTeam.Id];
            var mark=team.DroneTask==Patrol.Local ? team.Position : team.PatrolCenter;
            Rig.LensShot(eye,mark.World(Game.Map.Elevation(mark)),2*Mathf.Atan(12/lensFocal)*Mathf.Rad2Deg,team.Drone.DroneYaw);
            float missing=0;
            if (MenuMotion && !Paused) missing=video.Picture.Owe(mark,Rig.SoundSpan,false,FilmTime.Step);
            else video.Picture.Settle(mark,Rig.SoundSpan,false);
            video.AirLook(true,false,missing:missing);
        }

        void LensSound()
        {
            // Entering the feed or changing glass briefly closes the exposure.
            // Home moves the camera without changing its glass.
            irisOpened=MenuMotion && !Paused && !centering ? FilmTime.Now : -1;
            tones.PlayOneShot(ambience.Iris,Prefs.Selection.Factor*.7f);
        }

        void ToggleAir()
        {
            if (Modal) return;
            if (InAir) { LeaveAir(); return; }
            var f=Game.Own;
            if (AirPending) return;
            Minimal=false;
            if (f.Air.OnStation(Game.Ticks)) { EnterAir(); return; }
            if (f.Air.Active) { Notify(f.Aircraft.Name+" en route",true); return; }
            var quote=Game.FlightQuote(f);
            if (!quote.Success)
            {
                if (hud.OpenPanel!=Action.Support) Cancel();
                Answered(quote.Error,false,quote);
                return;
            }
            BeginTool(Tool.AirStation);
        }

        void EnterAir()
        {
            CloseDroneView();
            Cancel();
            HaltInput();
            airTicket=Game.Own.Air.Ticket;
            airOffset=default;
            AirSpan=StationSpan;
            StopAirMotion();
            video.Picture.Cut();
            LensSound();
            AirSelection=-1;
            Infrared=true;
            Message=null;
        }

        void LeaveAir()
        {
            airRequest=null;
            if (!InAir) return;
            // End the active drag while the Air controls still own it.
            HaltInput();
            airTicket=0;
            ClearAirContact();
            Infrared=false;
            video.AirLook(false,false);
            Rig.EndSurveyShot();
        }

        void SendAir(Request kind,Vector2 station=default)
        {
            if (AirPending) return;
            int ticket=InAir ? airTicket : Game.Own.Air.Ticket;
            if (kind==Request.CallAir) Cancel();
            var receipt=Order(new BattleOrder(kind,value:AirSelection) { Ticket=ticket, Point=station });
            if (receipt.Pending) { airRequest=receipt.Reply; return; }
            if (!receipt.Ok) { Result(receipt,null,true); return; }
            OrderSound(true);
            SyncAir();
        }

        void SyncAir()
        {
            var air=Game.Own.Air;
            if (InAir && (!air.OnStation(Game.Ticks) || airTicket!=air.Ticket))
            {
                LeaveAir();
                Notify(Game.Own.Aircraft.Name+" departed");
            }
            if (Mode==Tool.AirStation && air.Active) Cancel();
            if (AirPending) return;
            airRequest=null;
            if (!InAir || AirSelection<0) return;
            bool keep=Game.Map.Size.TryStrikePoint(AirSelection,out _) ?
                air.Strike is AirStrike.Ready or AirStrike.Inbound : Game.HasAirContact(AirSelection);
            if (!keep || air.Strike==AirStrike.Inbound && air.Contact!=AirSelection) ClearAirContact();
        }

        void ClearAirContact()
        {
            AirSelection=-1;
            AirFollowing=false;
        }

        void PickAirContact(int key,bool follow)
        {
            if (!InAir || AirPending || Game.Own.Air.Strike==AirStrike.Inbound || !Game.HasAirContact(key)) return;
            AirSelection=key;
            AirFollowing=follow;
            if (follow)
            {
                StopAirMotion();
                airGoal=Mathf.Min(AirSpan,StationSpan);
            }
            SelectSound();
            Message=null;
        }

        // Step through the entire footprint, including tracks beyond the current crop.
        void CycleAir(int category,bool reverse)
        {
            var list=View.EnemyPoses;
            int start=reverse ? 0 : -1;
            for (int i=0;i<list.Count;i++)
                if (list[i].Key==AirSelection) { start=i; break; }
            for (int n=1;n<=list.Count;n++)
            {
                var e=list[(start+(reverse ? -n : n)+list.Count)%list.Count];
                if (e.Motion.Dead || category!=0 && category!=(e.Stats.Human ? 2 : 1) || !Game.HasAirContact(e.Key)) continue;
                PickAirContact(e.Key,true);
                return;
            }
        }

        void AirKeys(Keyboard k)
        {
            if (Obey(k,Action.Guide) || Obey(k,Action.Infrared) || Obey(k,Action.AirTrack) || Obey(k,Action.AirCenter)) return;
            if (k.escapeKey.wasPressedThisFrame || AirShortcut(k)) Act(Action.AirView);
            else if (k[Prefs.Keys.Physical(Action.All)].wasPressedThisFrame && !k.altKey.isPressed) Act(Action.AirCycle);
            else if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) Act(Action.AirStrike);
        }

        void AirClick(Mouse mouse,(Action action,int value) hit,ref bool pause)
        {
            if (airDragging) return;
            if (mouse.rightButton.wasPressedThisFrame && !AirPending) ClearAirContact();
            else if (mouse.leftButton.wasPressedThisFrame)
            {
                if (hit.action==Action.Pause) pause=true;
                else if (hit.action==Action.Ground) PickAirGround();
                else if (OrderRow.Of(hit.action).Has(OrderTrait.FromAir)) Act(hit.action,hit.value);
            }
        }

        void StopAirMotion()
        {
            airDragging=centering=false;
            airGoal=AirSpan;
            airAnchor=default;
        }

        void ReturnToStation()
        {
            StopAirMotion();
            AirFollowing=false;
            airGoal=StationSpan;
            centering=true;
        }

        void ZoomAir(float factor,Vector2 anchor)
        {
            airGoal=Mathf.Clamp(airGoal*factor,AirClose,AirWide);
            centering=airGoal==AirWide;
            if (centering) AirFollowing=false;
            airAnchor=centering || AirFollowing ? default : anchor;
        }

        // One circuit per station. Counter-rotate the picture to hold the field bearing.
        internal static Quaternion AirRotation(float bearing,float progress)
        {
            float orbit=360*progress;
            return Quaternion.Euler(78,bearing+orbit,orbit);
        }

        // Both screen axes tilt during the orbit. Slide along the sightline to ground level.
        internal static Vector2 AirShift(Camera lens,Vector2 pixels)
        {
            var rotation=lens.transform.rotation;
            var delta=rotation*(Vector3)pixels;
            var forward=rotation*Vector3.forward;
            return (delta-forward*(delta.y/forward.y)).Ground()/Mathf.Max(1,lens.pixelHeight);
        }

        void SteerAir(CameraInput input,float dt,bool overPanel)
        {
            var lens=Rig.Lens;
            var middle=Mouse.current?.middleButton;
            if (airDragging && (overPanel || middle==null || !middle.isPressed || input.Pan!=Vector2.zero)) airDragging=false;
            if (middle!=null && middle.wasPressedThisFrame && input.Grab)
            {
                StopAirMotion();
                AirFollowing=false;
                airDragging=true;
                airDragStart=input.Pointer;
            }
            if (airDragging)
            {
                airOffset+=AirShift(lens,airDragStart-input.Pointer)*AirSpan;
                airDragStart=input.Pointer;
            }
            else if (input.Wheel!=0 || input.KeyZoom!=0)
            {
                float zoom=.18f*Mathf.Clamp(input.Wheel,-3,3)+2.4f*dt*input.KeyZoom;
                var anchor=input.Wheel!=0 && !Prefs.Anchor.Enabled ?
                    AirShift(lens,(input.WheelAt ?? input.Pointer)-lens.pixelRect.center) : default;
                ZoomAir(Mathf.Exp(-zoom*Rig.ZoomSpeed),anchor);
            }
            float blend=MenuMotion ? 1-Mathf.Exp(-21*dt) : 1;
            float next=Mathf.Lerp(AirSpan,airGoal,blend);
            if (Mathf.Abs(airGoal-next)<.015f) next=airGoal;
            airOffset+=airAnchor*(AirSpan-next);
            AirSpan=next;
            if (input.Pan!=Vector2.zero)
            {
                centering=false;
                AirFollowing=false;
                float speed=AirSpan*.68f*Rig.PanSpeed*(input.Fast ? Rig.ShiftBoost : 1);
                airOffset+=AirShift(lens,input.Pan).normalized*(dt*speed);
            }
            else if (centering)
            {
                airOffset*=1-blend;
                if (airOffset.sqrMagnitude<.0001f) { airOffset=default; centering=false; }
            }
            var station=Game.Own.Air.Station;
            airOffset=Game.Map.Size.Clamp(station+Vector2.ClampMagnitude(airOffset,Sortie.Radius))-station;
        }

        void AirShot()
        {
            var air=Game.Own.Air;
            // Lock to the interpolated frame. A second smoothing pass trails fast vehicles at 72×.
            if (AirFollowing && Game.AirTrackPoint(AirSelection,remainder/Skirmish.Step) is Vector2 target)
                airOffset=target-air.Station;
            var center=Game.Map.Size.Clamp(air.Station+airOffset);
            var rotation=AirRotation(Rig.Bearing,MenuMotion ? AirProgress : 0);
            float response=MenuMotion && !Paused ?
                Mathf.SmoothStep(-.66f,0,(FilmTime.Now-irisOpened)/.32f) : 0;
            float age=(AirTick-air.Impact)*Skirmish.Step;
            // The blast can destroy its own roof. Keep the viewer's recorded hit
            // for the confirmation even when camera shake is off.
            AirImpact=null;
            float missing=0;
            if (air.Strike==AirStrike.Complete && age>=0 && age<2)
            {
                var shells=Game.Shells;
                for (int i=shells.Count-1;i>=0;i--)
                {
                    var s=shells[i];
                    if (!s.Hellfire || s.Side!=Game.Viewer || s.Tick!=air.Impact || !s.Burst) continue;
                    AirImpact=s.Landing;
                    if (!Prefs.Shake.Enabled || age>=.82f) break;
                    // A burst outside the picture must never shake or bleach this view.
                    var local=Quaternion.Inverse(rotation)*(s.Landing-center.World(Game.Map.Elevation(center)));
                    float edge=Mathf.Max(Mathf.Abs(local.x)/Rig.Lens.aspect,Mathf.Abs(local.y))/AirSpan;
                    float weight=Mathf.InverseLerp(.5f,.26f,edge)*(.53f+.47f*AirZoomFraction);
                    // The flash changes every block at once.
                    missing=weight-age*AirFeed.Refresh;
                    float kick=weight*Mathf.Exp(-9*age);
                    var jolt=new Vector2(.5f*Mathf.Sin(age*54),Mathf.Cos(age*38));
                    center=Game.Map.Size.Clamp(center+jolt*(AirSpan*.011f*kick));
                    float pulse=Infrared ? .67f : .32f;
                    response+=weight*(pulse*Mathf.Exp(-38*age)-.38f*Mathf.Sin(Mathf.PI*age/.82f)*Mathf.Exp(-2.8f*age));
                    break;
                }
            }
            if (MenuMotion && !Paused)
                missing=Mathf.Max(missing,video.Picture.Owe(air.Station+airOffset,AirSpan,Infrared,FilmTime.Step));
            else
            {
                video.Picture.Settle(air.Station+airOffset,AirSpan,Infrared);
                if (Paused) missing=0;
            }
            Rig.SurveyShot(center,AirSpan,rotation,Game.Map.Elevation(center));
            video.AirLook(true,Infrared,response,missing);
        }
    }

    public sealed partial class FieldView
    {
        // The badge and the visible mesh share the same frame's observations.
        internal readonly List<(Vector3 point,Faction equipment,float yaw,Vector2 lean)> SeenDrones=new();

        internal Vector3 AirSurface(Vector2 at,out bool roof)
        {
            // Match the chart's visible roofs. Launch geometry excludes passing hulls.
            var surface=game.ShellLanding(at,out var b,launch:true);
            roof=b!=null && (b.BuiltBy==0 || b.Service==null || ShowsSite(b.Service));
            // The order is quantized, so project its saved position on this side’s survey.
            return roof ? surface : at.World(game.Map.GroundHeight(at));
        }
    }

    public sealed partial class FieldEffects
    {
        // Aircraft have flat bind poses, one material and no persistent damage
        // state. Submit the shared meshes only for this frame and this viewer.
        readonly Dictionary<(Faction,bool),FlightPart[]> aircraftModels=new();

        readonly struct FlightPart
        {
            internal readonly Vector3 Pivot;
            internal readonly string Joint;
            readonly Matrix4x4 basis;
            readonly Mesh mesh;
            readonly Material paint;

            internal FlightPart(GameObject model,MeshFilter part)
            {
                mesh=part.sharedMesh;
                paint=part.GetComponent<MeshRenderer>().sharedMaterial;
                string name=part.name;
                int split=name.IndexOf('_');
                Joint=split<0 ? "" : name.Substring(split+1);
                var bind=model.transform.worldToLocalMatrix*part.transform.localToWorldMatrix;
                Pivot=bind.GetColumn(3);
                basis=Matrix4x4.Translate(-Pivot)*bind;
            }

            internal void Draw(Camera camera,Vector3 at,Quaternion orientation)
            {
                var draw=new RenderParams(paint) {
                    camera=camera,receiveShadows=true,shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On
                };
                Graphics.RenderMesh(draw,mesh,0,Matrix4x4.TRS(at,orientation,Vector3.one)*basis);
            }
        }

        // Behind the loading page: read on the first sight of a drone or an air strike, they stopped the picture.
        internal void LoadAircraft(Faction faction)
        {
            FlightModel(faction,true);
            FlightModel(faction,false);
        }

        FlightPart[] FlightModel(Faction faction,bool scout)
        {
            var key=(faction,scout);
            if (aircraftModels.TryGetValue(key,out var parts)) return parts;
            string name=Profile.National(scout ? "ScoutDrone" : "Reaper",faction);
            var model=Resources.Load<GameObject>("Field/Models/"+name);
            if (!model)
            {
                Debug.LogWarning($"Missing aircraft model {name}");
                return aircraftModels[key]=System.Array.Empty<FlightPart>();
            }
            var filters=model.GetComponentsInChildren<MeshFilter>();
            parts=new FlightPart[filters.Length];
            for (int i=0;i<filters.Length;i++) parts[i]=new FlightPart(model,filters[i]);
            return aircraftModels[key]=parts;
        }

        void DrawScout(Camera camera,Faction faction,Vector3 center,float yaw,float spin,
            Vector2 lean,float flight,float tick)
        {
            // Simulation yaw zero travels along +Z. The models face -Z.
            var level=Quaternion.AngleAxis(180+yaw,Vector3.up);
            var turn=Quaternion.FromToRotation(Vector3.up,lean.World(1))*level;
            // The FPV lens stays fixed. The other cameras stabilise in pitch.
            float pitch=-Mathf.Atan2(VehicleLibrary.DroneHeight*flight,VehicleLibrary.DroneOrbit)*Mathf.Rad2Deg;
            var lens=faction==Faction.FreeTowns ? turn : level*Quaternion.AngleAxis(pitch,Vector3.right);
            Through?.Scout(center,faction);
            DrawScout(camera,faction,center,turn,lens,spin,tick);
        }

        void DrawScout(Camera camera,Faction faction,Vector3 center,Quaternion turn,Quaternion lens,float spin,float tick,string lost=null)
        {
            var clockwise=turn*Quaternion.AngleAxis(spin,Vector3.up);
            var counter=turn*Quaternion.AngleAxis(-spin,Vector3.up);
            foreach (var part in FlightModel(faction,true))
            {
                if (part.Joint==lost) continue;
                var attitude=part.Joint switch {
                    "RotorFL" or "RotorRR"=>counter, "RotorFR" or "RotorRL"=>clockwise,
                    "Gimbal"=>lens, _=>turn
                };
                var at=center+turn*part.Pivot;
                part.Draw(camera,at,attitude);
                if (lost==null && faction!=Faction.FreeTowns && part.Joint is "RotorFL" or "RotorFR" or "RotorRL" or "RotorRR")
                    ArmLight(faction,at,turn,part.Pivot,tick);
            }
        }

        // The arm lenses are fixed below the rotating shafts. See Art/x2d, mavic3e and evo2.
        void ArmLight(Faction faction,Vector3 at,Quaternion turn,Vector3 pivot,float tick)
        {
            bool front=pivot.z<0, even=Mathf.FloorToInt(tick*Skirmish.Step)%2==0;
            if (!even && (faction==Faction.China && front || faction==Faction.Frontier && !front)) return;
            bool red=faction switch { Faction.Union=>front, Faction.China=>!even, _=>front && !even };
            var offset=faction switch {
                Faction.Union=>pivot.Ground().normalized.World(0)*.021f+Vector3.up*(front ? .027f : -.027f),
                Faction.China=>new Vector3(0,-.033f,front ? -.017f : .017f),
                _=>new Vector3(0,front ? -.033f : -.028f,front ? -.016f : .016f)
            };
            var hue=red ? new Color(3.8f,.15f,.045f) : new Color(.15f,3.8f,.045f);
            Disc(at+turn*offset,Mathf.Max(.004f,.5f*pixel),hue,hue);
        }

        Skirmish.BattlePicture droneView;
        int lossesSeen;
        readonly List<(int index,TumblingPiece piece,string lost,Vector3 arm)> downed=new();

        internal static TumblingPiece DropScout(Battlefield map,LandingSurface surface,Faction issue,Vector3 at,Vector3 speed) =>
            new(map,surface,at,speed,.4f,Skirmish.DroneRefit*Skirmish.Step,Skirmish.DroneSize(issue).height*.5f);

        // Three motors coast down. Integrate their smoothstep once for blade turns and twice for body angle.
        internal static Quaternion FallingScout(Quaternion start,Vector3 arm,in Debris path,float seconds,out float turns)
        {
            const float coast=VehicleLibrary.DroneSpoolSeconds;
            float time=Mathf.Min(seconds,path.Hit)/coast, u=Mathf.Min(1,time), u2=u*u;
            turns=VehicleLibrary.DroneRotorHz*coast*u*(1-u2+.5f*u2*u);
            float integral=u2*(.5f-.25f*u2+.1f*u2*u)+.5f*(time-u);
            float angle=Siltline.Shell.Gravity*coast*coast*integral/(2*arm.magnitude);
            var turn=start*Quaternion.AngleAxis(angle*Mathf.Rad2Deg,Vector3.Cross(Vector3.up,arm));
            if (seconds<path.Hit) return turn;
            var up=turn*Vector3.up;
            var rest=Vector3.Dot(up,path.Normal)<0 ? -path.Normal : path.Normal;
            var settled=Quaternion.FromToRotation(up,rest)*turn;
            return seconds>=path.Stop ? settled : Quaternion.Slerp(turn,settled,Mathf.InverseLerp(path.Hit,path.Stop,seconds));
        }

        void DrawDowned(Camera camera,FieldView field,Skirmish game,float tick)
        {
            var view=game.Picture(game.Viewer);
            if (view!=droneView)
            {
                droneView=view;
                lossesSeen=0;
                downed.Clear();
            }
            var losses=view.DroneLosses;
            for (;lossesSeen<losses.Count;lossesSeen++)
            {
                var loss=losses[lossesSeen];
                if (tick-loss.tick>=Skirmish.DroneRefit) continue;
                string lost=loss.corner switch { 0=>"RotorRL", 1=>"RotorRR", 2=>"RotorFR", _=>"RotorFL" };
                var arm=Vector3.zero;
                foreach (var part in FlightModel(loss.issue,true))
                    if (part.Joint==lost) arm=part.Pivot.Ground().World(0);
                if (arm==default) arm=Quaternion.Euler(0,90*loss.corner-45,0)*Vector3.forward*(VehicleLibrary.DroneMotorDiagonal/2);
                downed.Add((lossesSeen,DropScout(map,impactSurface,loss.issue,loss.at,loss.speed),lost,arm));
            }
            for (int i=downed.Count-1;i>=0;i--)
            {
                var (index,piece,lost,arm)=downed[i];
                var loss=losses[index];
                if (tick-loss.tick>=Skirmish.DroneRefit) { downed.RemoveAt(i); continue; }
                float seconds=(tick-loss.contact)*Skirmish.Step;
                var center=seconds<0 ? loss.at+loss.speed*seconds : piece.At(seconds);
                if (!InView(camera,center) || (field.AirFeed ? !field.InPicture(center) : !loss.seen)) continue;
                float spin=loss.turns+(loss.contact-loss.tick)*Skirmish.Step*VehicleLibrary.DroneRotorHz;
                if (seconds<0)
                {
                    DrawScout(camera,loss.issue,center,loss.yaw,360*(spin+seconds*VehicleLibrary.DroneRotorHz),loss.lean,1,tick);
                    continue;
                }
                var level=Quaternion.AngleAxis(180+loss.yaw,Vector3.up);
                var from=Quaternion.FromToRotation(Vector3.up,loss.lean.World(1));
                var turn=FallingScout(from*level,arm,piece.Flight,seconds,out float turns);
                DrawScout(camera,loss.issue,center,turn,turn,360*(spin+turns),tick,lost);
                ContactDust(piece.Flight,seconds-piece.Flight.Hit,Skirmish.DroneSize(loss.issue).width,loss.tick);
            }
        }

        void DrawAircraft(Camera camera,FieldView field,Skirmish game,float fraction,float pixel)
        {
            if (field.Deserted) return;
            // Only use the viewer's picture. Enemy operators in sight
            // do not grant a live view of the aircraft they are controlling.
            Frame.Each((e:this,camera,game,fraction,pixel,lens:field.LensDrone),game.Drones.Count,static (s,i) =>
            {
                var (e,camera,game,fraction,pixel,lens)=s;
                var team=game.Drones[i];
                var g=game.OwnGroups[team.Id];
                // Nobody sees the drone he looks from.
                if (team.Id==lens || !game.DronePose(g,fraction,out var center) || !InView(camera,center)) return;
                var faction=game.EquipmentFaction(g);
                float flight=Mathf.Lerp(team.PreviousFlight,team.Flight,fraction);
                float speed=Skirmish.DroneRotorSpeed(flight)/VehicleLibrary.DroneRotorHz;
                var lean=Vector2.Lerp(team.PreviousDroneLean,team.DroneLean,fraction)*speed;
                float yaw=Mathf.LerpAngle(team.PreviousDroneYaw,team.DroneYaw,fraction);
                float spin=360*Mathf.Lerp(team.PreviousRotorTurns,team.RotorTurns,fraction);
                e.DrawScout(camera,faction,center,yaw,spin,lean,flight,game.Ticks+fraction);
                // Keep a small activity light at chart distances without
                // scaling the frame, arms or rotor centres with the camera.
                if (pixel>.05f)
                {
                    var x=camera.transform.right*pixel;
                    var y=camera.transform.up*pixel;
                    var lamp=g.Scouting ? new Color(.32f,.89f,1) : new Color(1,.54f,.12f);
                    e.Quad(center-x,center+y,center+x,center-y,lamp,lamp);
                }
            },static (s,i) => Frame.Of(s.game.Drones[i]));
            // A sighting carries the aircraft pose only, never the pilot or flight order.
            float tick=game.Ticks+fraction;
            DrawDowned(camera,field,game,tick);
            float phase=360*Mathf.Repeat(tick*Skirmish.Step*VehicleLibrary.DroneRotorHz,1);
            Frame.Each((e:this,camera,field,phase,tick),field.SeenDrones.Count,static (s,i) =>
            {
                var (point,equipment,yaw,lean)=s.field.SeenDrones[i];
                if (InView(s.camera,point)) s.e.DrawScout(s.camera,equipment,point,yaw,s.phase,lean,1,s.tick);
            },static (s,i) => ($"Drone of {s.field.SeenDrones[i].equipment}",s.field.SeenDrones[i].point.Ground()));
            Frame.Part((e:this,camera,field,game,tick),static s => s.e.DrawSortie(s.camera,s.field,s.game,s.tick));
        }

        // Match AirRotation's one circuit per station, independent of camera
        // motion. At the 42 m field span the top of the near plane reaches
        // only 69 m. At 21 m the widest banked wing fits above a centred pass.
        const float OrbitSpeed=2*Mathf.PI*Sortie.Radius/Sortie.Seconds;
        internal (Vector3 center,Quaternion turn) Orbit(Vector3 station,float elapsedTicks,bool oneWay)
        {
            var yaw=Quaternion.AngleAxis(360*elapsedTicks/Sortie.Duration,Vector3.up);
            var inward=yaw*Vector3.forward;
            var back=yaw*Vector3.right;
            var center=station-inward*Sortie.Radius;
            // Smooth the survey one second either side of the aircraft.
            // Bed clamps at map edges and ignores digging after a release.
            var at=center.Ground();
            var ahead=map.Bed(at-back.Ground()*OrbitSpeed);
            var behind=map.Bed(at+back.Ground()*OrbitSpeed);
            center.y=(oneWay ? Sortie.LoiterHeight : Sortie.Height)+(ahead+2*map.Bed(at)+behind)*.25f;
            back.y=(behind-ahead)/(2*OrbitSpeed);
            var up=Vector3.up+inward*(OrbitSpeed*OrbitSpeed/(Sortie.Radius*Siltline.Shell.Gravity));
            return (center,Quaternion.LookRotation(back,up));
        }

        // Only a witnessed release in this feed can leave smoke after contact ends.
        readonly struct StrikeArc : IFlight
        {
            readonly Vector3 start,tangent,drop;
            internal StrikeArc(Vector3 start,Vector3 tangent,Vector3 drop) =>
                (this.start,this.tangent,this.drop)=(start,tangent,drop);

            internal Vector3 Point(float t) => start+(tangent+drop*t)*t;
            public Vector3 At(float seconds) => Point(1+(seconds-1)/(Sortie.Delay*Skirmish.Step));
        }
        (int viewer,int ticket,int impact,StrikeArc arc) strikeSmoke;

        void DrawSortie(Camera camera,FieldView field,Skirmish game,float tick)
        {
            var air=game.Own.Air;
            if (!air.OnStation(game.Ticks)) return;
            bool oneWay=game.Own.Aircraft.OneWay;
            bool inbound=air.Strike==AirStrike.Inbound;
            float since=(tick-air.Impact)*Skirmish.Step;
            if (field.AirFeed && air.Strike==AirStrike.Complete && since>=0 && since<TrailLife(GuidedSize) &&
                strikeSmoke.viewer==game.Viewer && strikeSmoke.ticket==air.Ticket && strikeSmoke.impact==air.Impact)
                Ribbon(strikeSmoke.arc,1+since,1,GuidedSize,0,MissileSmoke,air.Impact*Skirmish.Step-1);
            // Only a detached store can enter its own aircraft's feed.
            if (field.AirFeed && (!inbound || oneWay)) return;
            var station=air.Station.World(map.Bed(air.Station));
            // The spinner phase is visual only. Derive it from the sortie clock
            // so pausing, seeking and changing the viewer cannot leave stale rigs.
            const float propellerHz=25.7f;
            var prop=Quaternion.AngleAxis((tick-air.Arrival)*Skirmish.Step*360*propellerHz,Vector3.forward);
            var parts=FlightModel(game.Own.Faction,false);
            if (!field.AirFeed && !(oneWay && inbound))
            {
                var (center,turn)=Orbit(station,tick-air.Arrival,oneWay);
                foreach (var part in parts)
                {
                    if (part.Joint=="Payload" && air.Strike!=AirStrike.Ready) continue;
                    var at=center+turn*part.Pivot;
                    var attitude=part.Joint switch {
                        "Propeller"=>turn*prop,
                        "Gimbal" when !oneWay=>Quaternion.LookRotation(at-station),
                        _=>turn
                    };
                    part.Draw(camera,at,attitude);
                }
            }
            if (!inbound) return;
            Vector3 target;
            if (game.Map.Size.TryStrikePoint(air.Contact,out var ground)) target=field.AirSurface(ground,out _);
            else if (!field.InSight.Contains(air.Contact) || field.DisplayedAlpha(air.Contact,out target)<=0) return;

            // Reconstruct the release pose from the order, never from a hidden
            // unit. A lost or protected contact immediately ends the visual.
            int release=air.Impact-Sortie.Delay;
            var (from,heading)=Orbit(station,release-air.Arrival,oneWay);
            float t=Mathf.Clamp01((tick-release)/Sortie.Delay);
            var nose=heading*Vector3.back;
            var tangent=nose*(OrbitSpeed*Sortie.Delay*Skirmish.Step);
            foreach (var part in parts)
            {
                if (!oneWay && part.Joint!="Payload") continue;
                var start=oneWay ? from : from+heading*part.Pivot;
                // Its missile comes straight from up there. These are the last seconds of its way, at the speed of every guided missile.
                if (!oneWay)
                {
                    tangent=(target-start).normalized*(1000f*Sortie.Delay/(Shot.MissileDuration(1000,0)-Shot.MissileDuration(0,0)));
                    start=target-tangent;
                }
                var drop=target-start-tangent;
                var arc=new StrikeArc(start,tangent,drop);
                var at=arc.Point(t);
                // Carry the bank through separation. Rebuilding a level frame
                // would snap the store upright and flip at a vertical descent.
                var direction=(tangent+drop*(2*t)).normalized;
                var angle=Quaternion.FromToRotation(nose,direction)*heading;
                if (oneWay) at+=angle*part.Pivot;
                part.Draw(camera,at,part.Joint=="Propeller" ? angle*prop : angle);
                if (oneWay || !field.AirFeed || since < -1) continue;
                // The GJ-2 store is unpowered. Blur only its dark body (Art/gj2.py, payload).
                if (game.Own.Faction==Faction.China)
                    Falling(arc.Point(Mathf.Max(0,t-EyeSums/(Sortie.Delay*Skirmish.Step))),at,1.686f,.244f);
                else
                {
                    strikeSmoke=(game.Viewer,air.Ticket,air.Impact,arc);
                    Ribbon(arc,1+since,1,GuidedSize,0,MissileSmoke,air.Impact*Skirmish.Step-1);
                    Plume(at,direction,RocketFlame*GuidedSize,GuidedSize);
                }
            }
        }

        void AirEffects(FieldView view,Skirmish game,float tick,Vector3 right,Vector3 up)
        {
            var air=game.Own.Air;
            if (!view.Thermal && !(air.Strike==AirStrike.Complete && tick-air.Impact<Production.TicksPerSecond)) return;
            var shells=game.Shells;
            for (int i=0;i<shells.Count;i++)
            {
                var shell=shells[i];
                float age=(tick-shell.Explosion)*Skirmish.Step;
                if (shell.Smoke || !shell.Burst || age<0 || age>=4 || !view.InPicture(shell.Landing)) continue;
                bool own=shell.Hellfire && shell.Side==game.Viewer && shell.Tick==air.Impact;
                var center=shell.Landing+Vector3.up*.38f;
                if (own && !view.Thermal && age<FlashLife)
                {
                    // Thermal already draws its own hot signature below.
                    float flash=ImpactHeat(age);
                    float size=ShellSize(shell)*Mathf.SmoothStep(.95f,1.36f,age/.12f);
                    var hot=center+Vector3.up*(size*.32f);
                    FlashPuff(hot,right*size,up*size,new Color(4,2.7f,1.5f,.28f*flash));
                }
                if (!view.Thermal) continue;
                float heat=1-age*.25f;
                Puff(center,right*2.1f,up*1.7f,new Color(4,3,2,.76f*heat*heat));
                if (!own) continue;
                // Warm eddies rise with the dust. Sample the recorded
                // event, so pausing or switching looks never replays it.
                for (int k=0;k<Mathf.Min(Particles,7);k++)
                {
                    float t=age*(.55f+.07f*k), size=.6f+t*.67f;
                    var drift=Wind*t+Vector3.up*(1.6f*t);
                    var lobe=center+drift+new Vector3(Mathf.Sin(4*k),0,Mathf.Cos(4*k))*(1+t);
                    Puff(lobe,puffRight[k]*size,puffUp[k]*size,new Color(3,2.6f,2,.48f*heat*heat));
                }
            }
        }
    }

    public sealed partial class FieldHud
    {
        static readonly string airSchedule=$"{TimeLabel.Seconds(Sortie.TravelSeconds)} to get there   ·   {TimeLabel.Seconds(Sortie.Seconds)} overhead";
        static readonly string airRefit=$"   ·   ready again after {Sortie.RefitSeconds/60} min";
        static readonly string airRadius=$"Click to send it   ·   sees {Sortie.Radius:0} m around   ·   ";
        static readonly string airTravel=$" supplies   ·   there in {TimeLabel.Seconds(Sortie.TravelSeconds)}   ·   No refund   ·   Esc cancels";
        string AirPlacement => Join(airRadius,Number(Game.Own.Aircraft.Price),airTravel);
        static string FlightTime(int ticks) => Minutes((ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond);

        // The vehicle grid, numbers and queue stay put as a flight changes state.
        // The circling aircraft stands among the tiles: its price while it can be sent, then the time it still needs or stays.
        void AircraftTile(Rect r)
        {
            var craft=Game.Own.Aircraft;
            var air=Game.Own.Air;
            bool ready=air.OnStation(Game.Ticks);
            int wait=air.UntilReady(Game.Ticks);
            bool transit=air.Active && !ready;
            bool offer=!air.Active && wait==0 && !play.AirPending;
            bool shortfall=offer && Game.Supplies<craft.Price;
            bool hot=Hitbox(r,Action.AirView,shortcut:ready?Shortcut(Action.AirView):null);
            if (hot && play.Prefs.Hints.Enabled)
            {
                if (offer)
                {
                    int need=craft.Price-(int)Game.Supplies;
                    string action=need==1 ? "Need 1 more supply" : shortfall ? Phrase("Need {0} more supplies",need) : "Click to choose where it circles";
                    string terms=Join(Number(craft.Price)," supplies   ·   ",airSchedule,"   ·   ");
                    OrderHelp(craft.Name,null,Join(terms,craft.Payload,airRefit),action,null,shortfall,key:Shortcut(Action.AirView));
                }
                else hint=play.AirPending ? "Waiting for host" : ready ? Join("Open the live picture · ",GridName(air.Station)) :
                    transit ? "You can watch as soon as it is there" : airSchedule;
            }

            var art=TileFace(r,Action.AirView,0,hot,air.Active);
            DroneArt(art.center,art.width/150);
            TileWords(r,craft.Name,Number(craft.Price),shortfall,0,"reaper");
            if (offer || play.AirPending) return;
            float share=ready ? (float)air.Remaining(Game.Ticks)/Sortie.Duration : 1f-(float)wait/(transit ? Sortie.Travel : Sortie.Refit);
            string clock=FlightTime(ready ? air.Remaining(Game.Ticks) : wait);
            if (transit) TileOrder(r,clock,share,Action.RecallAir,air.Ticket,"Send it home. You get no supplies back");
            else TileOrder(r,clock,share,Action.AirView,0,hint);
        }

        // MQ-9A planform, 66 ft across by 36 ft long, which the other armies' drones share. Broaden the nose at card scale.
        void DroneArt(Vector2 center,float scale)
        {
            var metal=new Color32(186,176,152,255);
            var shade=new Color32(97,96,87,255);
            var trim=new Color32(72,112,130,255);
            Vector2 P(float x,float y,float lift=0) =>
                center+new Vector2(x*.90f-y*.41f,y*.76f+x*.34f-lift)*scale;
            // The pusher sits behind the raised tail surfaces.
            Stroke(P(-10,33),P(10,33),1.8f*scale,metal);
            Dot(P(0,33),5*scale,shade);
            for (int side=-1;side<=1;side+=2)
            {
                Vector2 Wing(float x,float y,float lift=0) => P(side*x,y,lift);
                var face=side>0 ? paper : metal;
                Quad(Wing(2,-7),Wing(66,-3),Wing(66,3),Wing(2,6),face,default);
                Quad(Wing(3,3),Wing(61,1),Wing(61,3),Wing(3,6),shade,default);
                Quad(Wing(3,-7),Wing(61,-3),Wing(61,-2),Wing(3,-5),paper,default);
                Quad(Wing(48,-4),Wing(53,-4),Wing(53,2),Wing(48,2),trim,default);
                Quad(Wing(63,-3),Wing(66,-3),Wing(66,3),Wing(63,3),white,default);
                Quad(Wing(1,17),Wing(20,24,7),Wing(20,29,7),Wing(1,29),face,default);
                Stroke(Wing(2,28),Wing(20,28,7),1.8f*scale,shade);
                Quad(Wing(0,-36),Wing(5,-32),Wing(5,-13),Wing(0,-9),face,default);
                Quad(Wing(0,-10),Wing(5,-15),Wing(3,30),Wing(0,36),side>0 ? metal : shade,default);
            }
            Stroke(P(1,-27),P(1,19),1.6f*scale,paper);
            Dot(P(-4,-28),7*scale,shade);
            Dot(P(-4,-29),4*scale,trim);
        }

        // Etch the readouts directly into the picture. The dark keyline
        // keeps the same type usable over snow, roofs and hot highlights.
        static readonly Color32 phosphor=new(246,249,243,255), dim=new(223,229,222,255),
            backing=new(7,12,14,232), brass=new(255,198,100,255), ember=new(255,147,73,255);

        void AirText(string label,float x,float y,Letters size,Color32 tint,
            Align align=Align.Left,float max=float.PositiveInfinity)
        {
            float offset=Mathf.Max(1,1/Scale);
            Text(label,x+offset,y+offset,size,backing,Type.Book,align,.55f,max);
            Text(label,x,y,size,tint,Type.Book,align,.55f,max);
        }

        void AirLine(Vector2 a,Vector2 b,Color32 tint)
        {
            float width=Mathf.Max(2,1/Scale);
            Stroke(a,b,width+2*Mathf.Max(1,1/Scale),backing);
            Stroke(a,b,width,tint);
        }

        // Use the field's type and button treatment for actions. Only the
        // picture readouts use the fixed-width face.
        bool AirKey(Rect cell,string label,Action action,int id=0,bool active=false,Letters size=Letters.Head,string key=null)
        {
            bool hot=Hitbox(cell,action,null,id);
            if (active || hot) Paint(cell,!active ? raised : hot ? white : brass);
            if (!hot && action==Action.AirZoom)
                Text(label,cell.center.x+1,cell.center.y+2,size,backing,Type.Heavy,Align.Center);
            KeyCaption(Grow(cell,-5),label,key,size,active ? ink : hot ? white : paper);
            return hot;
        }

        void AirFrame()
        {
            var clear=Fade(backing,0);
            Shade(new Rect(0,0,w,166),backing,clear,true);
            Shade(new Rect(0,0,172,h),Fade(backing,.56f),clear);
            Shade(new Rect(w-132,0,132,h),clear,Fade(backing,.44f));
            Shade(new Rect(0,h-144,w,68),clear,Fade(backing,.54f),true);
            Shade(new Rect(0,h-76,w,76),Fade(backing,.88f),backing,true);
            for (int i=-1;i<=1;i+=2)
                for (int j=-1;j<=1;j+=2)
                {
                    var p=new Vector2(i<0?24:w-24,j<0?103:h-95);
                    Block(p.x-(i>0?20:0),p.y,20,Hairline,dim);
                    Block(p.x,p.y-(j>0?20:0),Hairline,20,dim);
                }
        }

        void AirReadouts(in Sortie air,Rect lens)
        {
            var tone=play.Infrared?phosphor:brass;
            Sign("reaper",new Vector2(58,45),Signs.Large,phosphor);
            AirText(Game.Own.Aircraft.Code,99,34,Letters.Head,phosphor,max:101);
            AirText(GridName(play.Rig.SoundFocus),99,59,Letters.Body,dim);
            for (int i=0;i<2;i++)
            {
                bool active=play.Infrared==(i==0);
                var cell=new Rect(203+i*51,22,48,35);
                bool hot=!active && Hitbox(cell,Action.Infrared);
                Paint(cell,active?phosphor:hot?raised:Fade(backing,.57f));
                Code(i==0?"IR":"TV",cell.center.x,cell.center.y,active?ink:paper,Letters.Body,Align.Center);
            }
            AirText(Shortcut(Action.Infrared),316,40,Letters.Body,dim);
            AirText(play.Infrared?"WHITE HOT":"OPTICAL",253,73,Letters.Body,phosphor,Align.Center);

            // The gimbal holds the field bearing as the aircraft circles.
            float bearing=Mathf.Repeat(play.Rig.Bearing,360);
            float middle=w*.5f;
            for (int i=-7;i<=7;i++)
            {
                int angle=5*(Mathf.RoundToInt(bearing/5)+i);
                float x=middle+(angle-bearing)*5;
                if (Mathf.Abs(x-middle)<38 || Mathf.Abs(x-middle)>180) continue;
                bool major=angle%15==0;
                Block(x,22,2,major ? 15 : 7,dim);
                if (major) AirText(Number((angle+360)%360),x,51,Letters.Body,dim,Align.Center);
            }
            AirText(Join(Number(Mathf.RoundToInt(bearing)%360),"°"),middle,36,Letters.Head,phosphor,Align.Center);
            Block(middle-3,55,6,6,brass);
            bool low=air.Remaining(Game.Ticks)<=10*Production.TicksPerSecond;
            AirText(play.Paused ? "PAUSED" : "ON STATION",w-133,37,Letters.Body,play.Paused ? brass : dim,Align.Right);
            AirText(FlightTime(air.Remaining(Game.Ticks)),w-28,36,Letters.Head,low ? ember : phosphor,Align.Right);
            Block(w-248,61,220,4,steel);
            Block(w-248,61,220*(1-play.AirProgress),4,low ? ember : tone);

            float y=lens.center.y-22;
            for (int i=0;i<=20;i++)
            {
                float line=i%5==0 ? 22 : 10;
                Block(lens.x+32-line,y+80-i*8,line,2,dim);
            }
            AirKey(new Rect(lens.x,y-137,54,48),"+",Action.AirZoom,80);
            AirKey(new Rect(lens.x,y+89,54,48),"−",Action.AirZoom,125);
            float thumb=y+80-play.AirZoomFraction*160;
            Block(lens.x+6,thumb-1,32,4,brass);
            int tenth=Mathf.RoundToInt(play.AirMagnification*10);
            AirText(Join(Number(tenth/10),".",Number(tenth%10),"×"),lens.x+46,thumb,Letters.Body,phosphor);
            var center=new Rect(lens.x,lens.yMax-46,96,46);
            Paint(center,Fade(backing,.63f));
            if (AirKey(center,"Center",Action.AirCenter))
                KeyLabel(Shortcut(Action.AirCenter),center.center.x+(KeySpace(Shortcut(Action.AirCenter))-8)*.5f,lens.yMax+16);
        }

        // The scope uses the same held bearing as the picture, even at maximum zoom.
        Rect AirScope => new(w-202,h*.5f-118,178,178);
        internal Vector2 ScopeOffset(Vector2 pointer)
        {
            var scope=AirScope;
            var uv=(ToHud(pointer)-scope.center)/(scope.width*.5f-9);
            return Vector2.ClampMagnitude(play.Rig.Right*uv.x-play.Rig.North*uv.y,1)*Sortie.Radius;
        }

        void DrawScope(Vector2 station,int selected,bool inbound)
        {
            var r=AirScope;
            var c=r.center;
            float radius=r.width*.5f-9, pixels=radius/Sortie.Radius;
            Vector2 right=play.Rig.Right, north=play.Rig.North;
            Vector2 Plot(Vector2 at)
            {
                var d=at-station;
                return c+pixels*new Vector2(Vector2.Dot(d,right),-Vector2.Dot(d,north));
            }
            Dot(c,r.width,Fade(backing,.61f));
            Hitbox(r,Action.AirScope);
            AirText("STATION",c.x,r.y-16,Letters.Body,phosphor,Align.Center);
            AirText(Metres(Sortie.Radius),c.x,r.yMax+12,Letters.Body,phosphor,Align.Center);
            for (int i=1;i<circle.Length;i++)
            {
                Vector2 a=circle[i-1]*radius, b=circle[i]*radius;
                Stroke(c+a,c+b,1.5f,Fade(phosphor,.7f));
                Stroke(c+a*.5f,c+b*.5f,1.5f,Fade(phosphor,.36f));
            }
            Block(c.x-1,c.y-radius,2,2*radius,Fade(phosphor,.3f));
            Block(c.x-radius,c.y-1,2*radius,2,Fade(phosphor,.3f));
            var eye=Plot(play.Rig.SoundFocus);
            float vertical=.5f*play.AirSpan*pixels;
            var frame=Rect.MinMaxRect(Mathf.Max(r.x+1,eye.x-vertical*play.Rig.Lens.aspect),
                Mathf.Max(r.y+1,eye.y-vertical),Mathf.Min(r.xMax-1,eye.x+vertical*play.Rig.Lens.aspect),
                Mathf.Min(r.yMax-1,eye.y+vertical));
            Paint(frame,Fade(phosphor,.055f));
            Brackets(frame,brass);
            foreach (var group in Game.OwnGroups)
            {
                if (!group.Ready || group.Riding!=null || group.ReportedAt<0 ||
                    (group.Position-station).sqrMagnitude>Sortie.Radius*Sortie.Radius) continue;
                var at=Plot(group.Position);
                Block(at.x-3,at.y-3,6,6,friendlyMark);
            }
            int vehicles=0,people=0;
            Vector2? locked=Game.Map.Size.TryStrikePoint(selected,out var aim) ? Plot(aim) : null;
            var poses=play.View.EnemyPoses;
            for (int i=0;i<poses.Count;i++)
            {
                var e=poses[i];
                if (e.Motion.Dead || !play.View.InSight.Contains(e.Key)) continue;
                var p=Plot(e.Motion.Position);
                if (e.Stats.Human) people++; else vehicles++;
                Dot(p,e.Stats.Human ? 5 : 9,OpponentTint(e.Side,Game.Viewer,ember));
                if (e.Key==selected) locked=p;
            }
            if (locked.HasValue) Dot(locked.Value,18,phosphor,true);
            Bin(0,Role.Tank,vehicles);
            Bin(1,Role.Line,people);
            void Bin(int i,Role icon,int count)
            {
                var cell=new Rect(r.x+i*91,r.yMax+24,87,36);
                bool can=count>0 && !inbound && !play.AirPending;
                bool hot=can && Hitbox(cell,Action.AirCycle,null,i+1);
                Paint(cell,hot ? raised : Fade(backing,.6f));
                UnitSign(Profile.Roster[(int)icon],new Vector2(cell.x+24,cell.center.y),Signs.Large,can?phosphor:muted);
                AirText(Number(count),cell.xMax-14,cell.center.y,Letters.Body,can ? white : muted,Align.Right);
            }
            if (!inbound && vehicles+people>0)
                KeyCaption(new Rect(c.x-60,r.yMax+63,120,28),"Next",Shortcut(Action.AirCycle),Letters.Body,dim);
        }

        void Brackets(Rect r,Color32 tone)
        {
            float leg=Mathf.Min(20,Mathf.Min(r.width,r.height)*.25f);
            for (int i=0;i<4;i++)
            {
                float x=(i&1)==0 ? 1 : -1, y=i<2 ? 1 : -1;
                var corner=new Vector2(x>0?r.x:r.xMax,y>0?r.y:r.yMax);
                AirLine(corner,corner+Vector2.right*(leg*x),tone);
                AirLine(corner,corner+Vector2.up*(leg*y),tone);
            }
        }

        void AirLock(Vector2 at,float radius,bool inbound)
        {
            var tint=inbound || play.AirFollowing ? brass : phosphor;
            if (inbound)
            {
                float left=Mathf.Clamp01((Game.Own.Air.Impact-play.AirTick)/Sortie.Delay);
                float rim=radius+10+left*14;
                for (int i=0;i<24;i++)
                {
                    float angle=i*Mathf.PI/12;
                    var d=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                    AirLine(at+d*rim,at+d*(rim+6),i<left*24 ? brass : steel);
                }
            }
            Brackets(new Rect(at.x-radius,at.y-radius,2*radius,2*radius),tint);
            for (int side=-1;side<=1;side+=2)
            {
                var arm=Vector2.right*side;
                AirLine(at+arm*(radius-5),at+arm*(radius+12),tint);
            }
        }

        const float AirControls=102;
        readonly Rect[] airPanels=new Rect[6];
        bool AirCovered(Rect area)
        {
            foreach (var panel in airPanels) if (panel.Overlaps(area)) return true;
            return false;
        }

        void AirHud()
        {
            var air=Game.Own.Air;
            float mid=w*.5f;
            var lens=new Rect(14,h*.5f-166,131,332);
            var scope=AirScope;
            airPanels[0]=new Rect(0,0,348,116); // Aircraft and look.
            airPanels[1]=new Rect(mid-201,0,402,76+VoteSpace); // Bearing.
            airPanels[2]=new Rect(w-298,0,298,100); // Time left.
            airPanels[3]=lens;
            airPanels[4]=new Rect(0,h-AirControls,w,AirControls); // Controls and target.
            airPanels[5]=new Rect(scope.x,scope.y-28,scope.width,scope.height+121);
            // The field may have a company drawer open behind the full-screen feed.
            bool Visible(Vector2 at) => new Rect(0,0,w,h).Contains(at) && !AirCovered(new Rect(at,Vector2.one));
            AirFrame();
            foreach (var sighting in play.View.SeenDrones)
                DroneBadge(sighting.point,new Rect(0,0,w,h),false,enemyMark);
            bool inbound=air.Strike==AirStrike.Inbound;
            var impact=air.Strike==AirStrike.Complete && play.AirSelection<0 &&
                Game.Map.Size.TryStrikePoint(air.Contact,out _) ? play.AirImpact : null;
            int pick=inbound || impact.HasValue ? air.Contact : play.AirSelection;
            Vector2 lockAt=default;
            float lockRadius=0;
            string name=null,hovered=null;
            void Lock(Vector2 at,float radius,Vector2 target)
            {
                lockAt=at;
                lockRadius=radius;
                float core=h*BlastCharge.Hellfire.Core/play.AirSpan;
                if ((inbound || air.Strike==AirStrike.Ready) && core>radius+15 && core<h)
                    SupportRing(new Rect(0,90,w,h-172),false,target,BlastCharge.Hellfire.Core,brass,true);
            }
            var poses=play.View.EnemyPoses;
            for (int i=0;i<poses.Count;i++)
            {
                var e=poses[i];
                bool chosen=e.Key==pick;
                if (e.Motion.Dead || !play.View.InSight.Contains(e.Key)) continue;
                if (play.View.DisplayedAlpha(e.Key,out var point)<=0 ||
                    !Place(point+Vector3.up*(e.Stats.Human ? .85f : 1.45f),out var at) ||
                    !Visible(at)) continue;
                float span=Mathf.Clamp(h*(e.Stats.Human ? .75f : 2.3f)/play.AirSpan,16,52);
                // Keep both the silhouette and its mark clickable. Flip the mark
                // at the top, or tuck it in if caught between two readouts.
                float lift=Mathf.Min(h*.18f,16+h*(e.Stats.Human ? 1.1f : 4.1f)/play.AirSpan);
                var tab=new Rect(Mathf.Clamp(at.x-16,0,w-32),at.y-lift-16,32,32);
                bool below=tab.y<0 || AirCovered(tab);
                if (below)
                {
                    tab.y+=2*lift;
                    if (AirCovered(tab)) tab.y=at.y-16;
                }
                var mark=tab.center;
                var rect=new Rect(at.x-span,at.y-span,span*2,span*2);
                bool hot=!inbound && !play.AirPending &&
                    Hitbox(rect,Action.AirContact,null,e.Key) | Hitbox(tab,Action.AirContact,null,e.Key);
                if (hot) hovered=TargetName(e);
                if (chosen)
                {
                    name=TargetName(e);
                    Lock(at,Mathf.Clamp(h*(e.Stats.Human ? .92f : 3.8f)/play.AirSpan,25,h*.30f),point.Ground());
                    continue;
                }
                if (hot) Brackets(rect,brass);
                var tint=hot ? brass : RivalCount>1 ? OpponentTint(e.Side,Game.Viewer,enemyMark) : phosphor;
                if (e.Stats.Human)
                {
                    Dot(mark,12,backing);
                    Dot(mark,7,tint);
                }
                else
                {
                    for (int side=-1;side<=1;side+=2)
                    {
                        var corner=mark+Vector2.right*(9*side);
                        AirLine(corner,mark+Vector2.up*9,tint);
                        AirLine(corner,mark-Vector2.up*9,tint);
                    }
                }
            }
            fieldHits=hits.Count;
            // The lens may have moved since input. Preview the encoded point under
            // this frame's cursor, giving the visible contact hitboxes first choice.
            bool preview=pick<0 && air.Strike==AirStrike.Ready && !play.AirPending &&
                Visible(mouse) && HitIndex(mouse,true)<0;
            int key=preview ? play.AirGroundKey() : pick;
            bool dangerClose=false;
            string error=key>=0 && air.Strike==AirStrike.Ready ? Game.StrikeError(Game.Own,key,out dangerClose) :
                preview ? "Off the map" : null;
            if (preview && error!=null)
            {
                Vector2 slash=new(8,8), back=new(-8,8);
                AirLine(mouse-slash,mouse+slash,enemyMark);
                AirLine(mouse-back,mouse+back,enemyMark);
            }
            else if (impact is Vector3 hit)
            {
                Debug.Assert(Game.Map.Size.TryStrikePoint(key,out var aim) && (hit.Ground()-aim).sqrMagnitude<.0001f,
                    "Strike confirmation moved from the ordered point");
                if (Place(hit,out var spot) && Visible(spot))
                    Brackets(new Rect(spot.x-24,spot.y-24,48,48),brass);
            }
            else if (Game.Map.Size.TryStrikePoint(key,out var ground))
            {
                var surface=play.View.AirSurface(ground,out bool roof);
                if (Place(surface,out var spot) && Visible(spot))
                {
                    if (air.Strike==AirStrike.Ready && error==null)
                    {
                        var label=Join(roof ? "Building " : "Ground ",GridName(ground));
                        if (preview) hovered=dangerClose ? Join(label," · Friendlies nearby") : Join("Click to mark ",label);
                        else name=label;
                    }
                    if (preview || error!=null)
                        Brackets(new Rect(spot.x-14,spot.y-14,28,28),error!=null ? enemyMark : dangerClose ? brass : phosphor);
                    else Lock(spot,24,ground);
                }
            }
            if (lockRadius>0) AirLock(lockAt,lockRadius,inbound);
            foreach (var panel in airPanels) Hitbox(panel,Action.Block);
            AirReadouts(air,lens);
            DrawScope(air.Station,pick,inbound);
            AirFooter(air,pick,name,hovered,error,dangerClose);
            Debug.Assert(!HasPanelControl(Action.AirStrike,pick) || lockRadius>0 && Visible(lockAt) && error==null &&
                pick==play.AirSelection && !play.AirPending,"Click something the drone can see");
            RidersRadio();
            VoteStrip(mid,76);
        }

        void AirFooter(in Sortie air,int pick,string name,string hovered,string error,bool dangerClose)
        {
            float mid=w*.5f,y=h-39;
            var pause=new Rect(18,y-22,48,44);
            if (Hitbox(pause,Action.Pause))
            {
                Paint(pause,raised);
                KeyCaption(new Rect(18,y-68,268,28),Upper(PauseAction.label),PauseAction.key,Letters.Body,phosphor);
            }
            Sign(play.Paused?"play":"pause",pause.center,Signs.Middle,play.Paused?brass:phosphor);
            int step=play.SpeedStep;
            void SpeedKey(Rect key,string label,int next)
            {
                if (AirKey(key,label,Action.Speed,FieldGame.SpeedChoice(next)) && play.Lan.Active)
                    AirText(Upper(SpeedHint(next)),18,y-54,Letters.Body,phosphor,max:268);
            }
            if (step>0) SpeedKey(new Rect(69,y-22,43,44),"−",step-1);
            AirText(step==0?"0.5×":Phrase("{0}×",step),140,y,Letters.Body,phosphor,Align.Center);
            if (step<FieldGame.MaxSpeed) SpeedKey(new Rect(166,y-22,43,44),"+",step+1);
            if (AirKey(new Rect(w-284,y-22,90,44),"Recall",Action.RecallAir,size:Letters.Body))
                AirText("END FLIGHT  ·  NO REFUND",w-28,y-54,Letters.Body,white,Align.Right);
            var menu=new Rect(w-190,y-22,45,44);
            if (Hitbox(menu,Action.Menu)) Paint(menu,raised);
            Sign("menu",menu.center,Signs.Small,phosphor);
            AirKey(new Rect(w-141,y-22,125,44),"Field",Action.AirView,size:Letters.Body,key:"Esc");

            bool ready=pick>=0 && error==null && name!=null && air.Strike==AirStrike.Ready && !play.AirPending;
            float room=Mathf.Min(632,w-594);
            bool track=air.Strike!=AirStrike.Inbound && pick>=0 && !Game.Map.Size.TryStrikePoint(pick,out _);
            var strip=new Rect(mid-room*.5f,y-27,room,54);
            if (track)
            {
                var follow=new Rect(strip.x,y-25,121,50);
                Paint(follow,slate);
                AirKey(follow,play.AirFollowing?"Tracking":"Track",Action.AirTrack,active:play.AirFollowing,size:Letters.Body,key:Shortcut(Action.AirTrack));
                strip.xMin+=125;
            }
            string status=air.Strike switch {
                AirStrike.Inbound => Join("STRIKE INBOUND  ",TimeLabel.Seconds(Mathf.CeilToInt((air.Impact-Game.Ticks)*Skirmish.Step))),
                AirStrike.Lost or AirStrike.Protected or AirStrike.Complete when name!=null => Join(name,"   ·   STRIKE USED"),
                AirStrike.Lost => "CONTACT LOST  ·  STRIKE STOPPED",
                AirStrike.Protected => Skirmish.YardNotice,
                AirStrike.Complete => "STRIKE COMPLETE",
                _ => error ?? name ?? (pick>=0 ? "OUT OF FRAME" : hovered ?? "CLICK A UNIT OR GROUND")
            };
            if (play.AirPending) status="WAITING FOR HOST";
            else if (play.PriorityMessage && play.Message!=null) status=play.Message;
            if (ready)
            {
                var strike=new Rect(strip.xMax-177,y-25,177,50);
                strip.xMax=strike.x-4;
                Paint(strip,ink);
                Text(Upper(status),strip.x+15,dangerClose?y-11:y,Letters.Body,white,Type.Heavy,max:strip.width-27);
                if (dangerClose) Text("Friendlies nearby",strip.x+15,y+11,Letters.Body,white,Type.Heavy,max:strip.width-24);
                AirKey(strike,Join("Strike  ",TimeLabel.Seconds(Sortie.Delay/Production.TicksPerSecond)),Action.AirStrike,pick,true,Letters.Body,"Enter");
            }
            else AirText(air.Strike==AirStrike.Inbound?status:Upper(status),strip.center.x,y,Letters.Body,error!=null || air.Strike==AirStrike.Protected ? white : dim,
                Align.Center,strip.width-14);

            if (air.Strike==AirStrike.Inbound)
            {
                float remaining=Mathf.Clamp01((air.Impact-play.AirTick)/Sortie.Delay);
                for (int i=0;i<18;i++)
                    Block(mid-134+i*15,y+18,12,4,i<remaining*18 ? brass : steel);
            }
        }
    }
}
