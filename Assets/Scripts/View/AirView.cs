using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        // Only orders cross the wire. Two commanders can watch the same
        // sortie at different magnifications, or stay on the field.
        int airTicket;
        ILanOrder airRequest;
        Vector2 airOffset, airAnchor, airDragStart;
        bool airDragging, centering;
        float airGoal,irisOpened;
        internal int AirSelection { get; private set; }=-1;
        internal Vector3? AirImpact { get; private set; }
        internal bool AirFollowing { get; private set; }
        internal bool InAir => airTicket!=0;
        internal bool Infrared { get; private set; }
        internal bool AirPending => airRequest?.State==LanOrderState.Pending;
        internal float AirSpan { get; private set; }
        internal float AirTick => Game.Ticks+remainder/Skirmish.Step;
        internal float AirProgress => Mathf.Clamp01((AirTick-Game.Own.Air.Arrival)/Sortie.Duration);
        // Leave a sixth of the picture above and below the orbit for the readouts.
        const float AirClose=10, AirWide=3*Sortie.Radius, StationSpan=68;
        internal float AirMagnification => AirWide/AirSpan;
        internal float AirZoomFraction => Mathf.Log(AirMagnification)/Mathf.Log(AirWide/AirClose);
        void LensSound()
        {
            // Entering the feed or changing glass briefly closes the exposure.
            // Home moves the camera without changing its glass.
            irisOpened=MenuMotion && !Paused && !centering ? Time.unscaledTime : -1;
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
            if (f.Air.Active) { Notify("Reaper Drone en route",true); return; }
            if (Game.FlightError(f) is string error)
            {
                if (hud.OpenPanel!=Action.Support) Cancel();
                Notify(error,true);
                TrackShortfall(OrderCheck.Cost(f,Sortie.Price));
                OrderSound(false);
                return;
            }
            BeginTool(Tool.AirStation);
        }

        void EnterAir()
        {
            Cancel();
            HaltInput();
            Minimal=false;
            airTicket=Game.Own.Air.Ticket;
            airOffset=default;
            AirSpan=StationSpan;
            StopAirMotion();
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
            AirSelection=-1;
            AirFollowing=false;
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
            OrderSound(receipt.Ok);
            if (!receipt.Ok) { Notify(receipt.Error,true); return; }
            if (receipt.Pending)
            {
                airRequest=Lan.LastSubmission;
                Notify("Waiting for the host",true);
            }
            else SyncAir();
        }

        void SyncAir()
        {
            var air=Game.Own.Air;
            if (InAir && (!air.OnStation(Game.Ticks) || airTicket!=air.Ticket))
            {
                LeaveAir();
                Notify("Reaper Drone departed");
            }
            if (Mode==Tool.AirStation && air.Active) Cancel();
            if (AirPending) return;
            if (airRequest?.State is LanOrderState.Failed or LanOrderState.Refused) PriorityMessage=true;
            airRequest=null;
            if (!InAir || AirSelection<0) return;
            bool keep=Skirmish.TryStrikePoint(AirSelection,out _) ?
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
            if (!InAir || AirPending || Game.Own.Air.Strike==AirStrike.Inbound) return;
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
            if (k.f1Key.wasPressedThisFrame) Act(Action.Guide);
            else if (k.escapeKey.wasPressedThisFrame || k.yKey.wasPressedThisFrame) LeaveAir();
            else if (k.iKey.wasPressedThisFrame) Act(Action.Infrared);
            else if (k.tabKey.wasPressedThisFrame) Act(Action.AirCycle);
            else if (k.fKey.wasPressedThisFrame) Act(Action.AirTrack);
            else if (k.homeKey.wasPressedThisFrame) Act(Action.AirCenter);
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
                else if (hit.action is Action.AirView or Action.Infrared or Action.AirZoom or Action.AirCenter or
                    Action.AirCycle or Action.AirScope or Action.AirTrack or
                    Action.AirContact or Action.AirStrike or Action.RecallAir or Action.Speed or Action.Menu)
                    Act(hit.action,hit.value);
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
                Mathf.SmoothStep(-.66f,0,(Time.unscaledTime-irisOpened)/.32f) : 0;
            float age=(AirTick-air.Impact)*Skirmish.Step;
            // The blast can destroy its own roof. Keep the viewer's recorded hit
            // for the confirmation even when camera motion is disabled.
            AirImpact=null;
            if (air.Strike==AirStrike.Complete && age>=0 && age<2)
            {
                var shells=Game.Shells;
                for (int i=shells.Count-1;i>=0;i--)
                {
                    var s=shells[i];
                    if (!s.Hellfire || s.Side!=Game.Viewer || s.Tick!=air.Impact || !s.Burst) continue;
                    AirImpact=s.Landing;
                    if (!MenuMotion || age>=.82f) break;
                    // A burst outside the picture must never shake or bleach this view.
                    var local=Quaternion.Inverse(rotation)*(s.Landing-center.World(Game.Map.Elevation(center)));
                    float edge=Mathf.Max(Mathf.Abs(local.x)/Rig.Lens.aspect,Mathf.Abs(local.y))/AirSpan;
                    float weight=Mathf.InverseLerp(.5f,.26f,edge)*(.53f+.47f*AirZoomFraction);
                    float kick=weight*Mathf.Exp(-9*age);
                    var jolt=new Vector2(.5f*Mathf.Sin(age*54),Mathf.Cos(age*38));
                    center=Game.Map.Size.Clamp(center+jolt*(AirSpan*.011f*kick));
                    response+=weight*(1.02f*Mathf.Exp(-38*age)-.6f*Mathf.Sin(Mathf.PI*age/.82f)*Mathf.Exp(-2.8f*age));
                    break;
                }
            }
            Rig.SurveyShot(center,AirSpan,rotation,Game.Map.Elevation(center));
            video.AirLook(true,Infrared,response);
        }
    }

    public sealed partial class FieldView
    {
        internal Vector3 AirSurface(Vector2 at,out bool roof)
        {
            // Match the chart's visible roofs. Launch geometry excludes passing hulls.
            var surface=game.ShellLanding(at,out var b,launch:true);
            roof=b!=null && (b.BuiltBy==0 || b.Service==null || ShowsSite(b.Service));
            return roof ? surface : at.World(game.Map.Elevation(at));
        }
    }

    public sealed partial class FieldEffects
    {
        void AirEffects(FieldView view,Skirmish game,float tick,Vector3 right,Vector3 up,Vector3 forward,float pixel)
        {
            var air=game.Own.Air;
            if (view.Thermal || air.Strike==AirStrike.Complete && tick-air.Impact<Production.TicksPerSecond)
            {
                var shells=game.Shells;
                for (int i=0;i<shells.Count;i++)
                {
                    var shell=shells[i];
                    float age=(tick-shell.Explosion)*Skirmish.Step;
                    if (shell.Smoke || !shell.Burst || age<0 || age>=4 || !game.AirSeesPoint(shell.Landing+Vector3.up)) continue;
                    bool own=shell.Hellfire && shell.Side==game.Viewer && shell.Tick==air.Impact;
                    var center=shell.Landing+Vector3.up*.38f;
                    if (own && age<FlashLife)
                    {
                        // Let the sensor bloom expand with the hot core before the rising dust masks it.
                        float flash=ImpactHeat(age);
                        float size=ShellSize(shell)*Mathf.SmoothStep(1.55f,2.6f,age/.12f);
                        var hot=center+Vector3.up*(size*.32f);
                        FlashPuff(hot,right*size,up*size,new Color(8,5,2,.95f*flash));
                        FlashPuff(hot,right*(size*2.1f),up*(size*.19f),new Color(6,5,4,.45f*flash));
                    }
                    if (!view.Thermal) continue;
                    float heat=1-age*.25f;
                    Puff(center,right*2.1f,up*1.7f,new Color(4,3,2,.76f*heat*heat));
                    if (!own || InRiver(center)) continue;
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
            if (air.Strike!=AirStrike.Inbound) return;
            // A drawn streak on the weather mesh, tied to the final second
            // of the order. No trajectory or camera state enters simulation.
            float left=(air.Impact-tick)*Skirmish.Step;
            if (left>1) return;
            Vector3 point;
            if (Skirmish.TryStrikePoint(air.Contact,out var ground)) point=view.AirSurface(ground,out _);
            else if (!view.InSight.Contains(air.Contact) || view.DisplayedAlpha(air.Contact,out point)<=0) return;
            var rise=Vector3.ProjectOnPlane(Vector3.up,forward).normalized;
            var sweep=rise*32-Vector3.Cross(rise,forward)*24-forward*18;
            var head=point+sweep*(left*(1.4f-.4f*left));
            float width=Mathf.Max(pixel*1.35f,.052f);
            var tail=head+sweep*.38f;
            for (int k=0;k<Mathf.Min(Particles,9);k++)
            {
                float u=(k+1)*.047f;
                float widthAtTail=width*2+u*.91f;
                var curl=head+sweep*u+Wind*(u*u)+right*(.12f*Mathf.Sin(k*4+left*13)*u);
                Puff(curl,puffRight[k]*widthAtTail,puffUp[k]*widthAtTail,
                    new Color(.83f,.8f,.75f,.46f*(1-u*2)));
            }
            Streak(tail,head,forward,width*3,Color.clear,new Color(5,2,.7f,.27f));
            Streak(tail,head,forward,width,Color.clear,new Color(10,8,6,1));
            Puff(head,right*width*4,up*width*4,new Color(7,5,3,.9f));
        }
    }

    public sealed partial class FieldHud
    {
        static readonly string airPrice=$"{Sortie.Price} supplies";
        static readonly string airSchedule=$"{Sortie.TravelSeconds}s travel   /   {Sortie.Seconds}s on station";
        static readonly string airTerms=$"{airPrice}   /   {Sortie.TravelSeconds}s to arrive   /   {Sortie.Seconds}s on station   /   One Hellfire   /   {Sortie.RefitSeconds/60} min refit";
        static readonly string airPlacement=$"Click to dispatch   /   {Sortie.Radius:0} m radius   /   {airPrice}   /   {Sortie.TravelSeconds}s out   /   No refund   /   Esc cancels";
        static string FlightTime(int ticks) => Minutes((ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond);

        // The vehicle grid, numbers and queue stay put as a flight changes state.
        void SupportOrders(Rect r)
        {
            var air=Game.Own.Air;
            bool ready=air.OnStation(Game.Ticks);
            int wait=air.UntilReady(Game.Ticks);
            bool transit=air.Active && !ready;
            bool offer=!air.Active && wait==0 && !play.AirPending;
            bool shortfall=offer && Game.Supplies<Sortie.Price;
            bool recall=transit && !play.AirPending;
            var link=r;
            if (recall) link.xMax-=88;
            bool hot=Hitbox(link,Action.AirView);
            if (hot && play.Prefs.Hints.Enabled)
            {
                if (offer)
                {
                    int need=Sortie.Price-(int)Game.Supplies;
                    string action=need==1 ? "Need 1 more supply" : shortfall ? Phrase("Need {0} more supplies",need) : "Click to choose a station";
                    OrderHelp(Sortie.Name,"Y",airTerms,action,null,shortfall);
                }
                else hint=ready ? Join("Open the live picture   Y   /   ",GridName(air.Station)) :
                    transit ? "View available after arrival" : airSchedule;
            }

            float left=r.x+(recall?84:128);
            float y=r.center.y;
            float prior=opacity;
            if (shortfall) opacity*=.5f;
            ReaperArt(new Vector2(r.x+(recall?42:69),y),recall?.55f:.8f);
            opacity=prior;
            if ((ready || offer) && !play.AirPending) Code("Y",r.x+10,r.y+12,focusGold,14,Align.Center);
            Text(Sortie.Name,left,y-10,17,shortfall?quiet:white,Type.Heavy);
            if (offer)
                OrderPrice(left,y+10,Number(Sortie.Price),0,shortfall?MissingResource.Supplies:MissingResource.None);
            else
            {
                string label=play.AirPending ? "Waiting for host" :
                    ready ? Join("Open view   ",FlightTime(air.Remaining(Game.Ticks))) :
                    Join(transit ? "Arriving   " : "Refit   ",FlightTime(wait));
                Text(label,left,y+10,16,focusGold,Type.Heavy,max:link.xMax-left-4);
            }
            if (recall)
                StationButton(new Rect(link.xMax,r.yMax-34,84,34),"Recall",Action.RecallAir,air.Ticket,paper,"End this flight without refund");
            if (hot) Border(link,amber,2);
            if (air.Active || wait>0)
            {
                float share=ready ? (float)air.Remaining(Game.Ticks)/Sortie.Duration :
                    1f-(float)wait/(transit ? Sortie.Travel : Sortie.Refit);
                Block(r.x,r.yMax-3,r.width*Mathf.Clamp01(share),3,air.Active ? amber : quiet);
            }
        }

        // MQ-9A planform, 66 ft across by 36 ft long. Broaden the nose at card scale.
        void ReaperArt(Vector2 center,float scale)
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
                Quad(Wing(63,-3),Wing(66,-3),Wing(66,3),Wing(63,3),amber,default);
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

        // The same folded-wing insignia at both sizes, drawn on the HUD mesh.
        void Wings(Vector2 at,float span,Color32 tint)
        {
            float unit=span/64;
            for (int side=-1;side<=1;side+=2)
            {
                Vector2 P(float x,float y) => at+new Vector2(x*side,y)*unit;
                Quad(P(32,-15),P(8,-8),P(4,-2),P(17,-6),tint,default);
                Quad(P(25,-6),P(5,0),P(3,5),P(15,1),Fade(tint,.86f),default);
                Quad(P(16,3),P(4,7),P(1,14),P(10,8),Fade(tint,.68f),default);
            }
            Quad(at+Vector2.down*(11*unit),at+Vector2.right*(4*unit),
                at+Vector2.up*(10*unit),at+Vector2.left*(4*unit),tint,default);
        }

        void AirText(string label,float x,float y,float size,Color32 tint,
            Align align=Align.Left,float max=float.PositiveInfinity)
        {
            float offset=Mathf.Max(1,1/Scale);
            Text(label,x+offset,y+offset,size,backing,Type.Mono,align,.55f,max);
            Text(label,x,y,size,tint,Type.Mono,align,.55f,max);
        }

        void AirLine(Vector2 a,Vector2 b,float width,Color32 tint)
        {
            width=Mathf.Max(width,1/Scale);
            Stroke(a,b,width+2*Mathf.Max(1,1/Scale),backing);
            Stroke(a,b,width,tint);
        }

        // Use the field's type and button treatment for actions. Only the
        // picture readouts use the fixed-width face.
        bool AirKey(Rect cell,string label,Action action,int id=0,bool active=false,float size=20)
        {
            bool hot=Hitbox(cell,action,null,id);
            if (active)
            {
                var face=hot ? white : brass;
                float cut=7;
                Quad(cell.min,new Vector2(cell.xMax-cut,cell.y),cell.max,new Vector2(cell.x+cut,cell.yMax),face,default);
            }
            else if (hot) Paint(cell,raised);
            if (!hot && action==Action.AirZoom)
                Text(label,cell.center.x+1,cell.center.y+2,size,backing,Type.Heavy,Align.Center);
            Text(label,cell.center.x,cell.center.y,size,active ? ink : hot ? white : paper,Type.Heavy,
                Align.Center,max:cell.width-10);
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
            Block(0,h-76,w,1,steel);
            Block(297,h-56,1,36,steel);
            Block(w-351,h-56,1,36,steel);
        }

        void AirReadouts(in Sortie air,Rect lens)
        {
            var tone=play.Infrared ? ice : brass;
            Wings(new Vector2(50,41),56,tone);
            AirText("REAPER",94,33,24,phosphor);
            AirText(GridName(play.Rig.SoundFocus),94,58,16,dim);
            var mode=new Rect(205,21,112,46);
            bool hot=Hitbox(mode,Action.Infrared);
            Paint(mode,hot ? raised : Fade(backing,.68f));
            Block(mode.x,mode.y,3,mode.height,tone);
            AirText(play.Infrared ? "IR   [I]" : "TV   [I]",mode.center.x,mode.center.y,18,tone,Align.Center);
            if (hot) AirText(play.Infrared ? "OPTICAL" : "INFRARED",mode.center.x,84,16,phosphor,Align.Center);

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
                if (major) AirText(Number((angle+360)%360),x,51,15,dim,Align.Center);
            }
            AirText(Number(Mathf.RoundToInt(bearing)%360),middle,36,23,phosphor,Align.Center);
            Block(middle-3,55,6,6,brass);
            bool low=air.Remaining(Game.Ticks)<=10*Production.TicksPerSecond;
            AirText(play.Paused ? "PAUSED" : "ON STATION",w-133,37,17,play.Paused ? brass : dim,Align.Right);
            AirText(FlightTime(air.Remaining(Game.Ticks)),w-28,36,28,low ? ember : phosphor,Align.Right);
            Block(w-248,61,220,4,steel);
            Block(w-248,61,220*(1-play.AirProgress),4,low ? ember : tone);

            float y=lens.center.y-22;
            for (int i=0;i<=20;i++)
            {
                float line=i%5==0 ? 22 : 10;
                Block(lens.x+32-line,y+80-i*8,line,2,dim);
            }
            AirKey(new Rect(lens.x,y-137,54,48),"+",Action.AirZoom,80,size:30);
            AirKey(new Rect(lens.x,y+89,54,48),"−",Action.AirZoom,125,size:30);
            float thumb=y+80-play.AirZoomFraction*160;
            Block(lens.x+6,thumb-1,32,4,brass);
            int tenth=Mathf.RoundToInt(play.AirMagnification*10);
            AirText(Join(Number(tenth/10),".",Number(tenth%10),"×"),lens.x+46,thumb,18,phosphor);
            var center=new Rect(lens.x,lens.yMax-46,96,46);
            Paint(center,Fade(backing,.63f));
            if (AirKey(center,"Center",Action.AirCenter))
                AirText("[HOME]",center.center.x,lens.yMax+16,18,phosphor,Align.Center);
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
            Paint(r,backing);
            Hitbox(r,Action.AirScope);
            float scale=radius/ringOffsets[0].magnitude;
            for (int i=1;i<ringOffsets.Length;i++)
            {
                var a=ringOffsets[i-1]*scale;
                var b=ringOffsets[i]*scale;
                Stroke(c+a,c+b,2,Fade(ice,.5f));
                Stroke(c+a*.5f,c+b*.5f,1.5f,Fade(ice,.25f));
            }
            Block(c.x-1,c.y-radius,2,2*radius,Fade(ice,.18f));
            Block(c.x-radius,c.y-1,2*radius,2,Fade(ice,.18f));
            var eye=Plot(play.Rig.SoundFocus);
            float vertical=.5f*play.AirSpan*pixels;
            var frame=Rect.MinMaxRect(Mathf.Max(r.x+1,eye.x-vertical*play.Rig.Lens.aspect),
                Mathf.Max(r.y+1,eye.y-vertical),Mathf.Min(r.xMax-1,eye.x+vertical*play.Rig.Lens.aspect),
                Mathf.Min(r.yMax-1,eye.y+vertical));
            Paint(frame,Fade(ice,.055f));
            Brackets(frame,ice);
            foreach (var group in Game.OwnGroups)
            {
                if (!group.Ready || group.Riding!=null || group.ReportedAt<0 ||
                    (group.Position-station).sqrMagnitude>Sortie.Radius*Sortie.Radius) continue;
                var at=Plot(group.Position);
                Block(at.x-3,at.y-3,6,6,ice);
            }
            int vehicles=0,people=0;
            bool fixedPoint=Skirmish.TryStrikePoint(selected,out var aim);
            Vector2? locked=fixedPoint ? Plot(aim) : null;
            var poses=play.View.EnemyPoses;
            for (int i=0;i<poses.Count;i++)
            {
                var e=poses[i];
                if (e.Motion.Dead || !play.View.InSight.Contains(e.Key)) continue;
                var p=Plot(e.Motion.Position);
                if (e.Stats.Human) people++; else vehicles++;
                Dot(p,e.Stats.Human ? 5 : 9,ember);
                if (e.Key==selected) locked=p;
            }
            if (locked.HasValue) Dot(locked.Value,18,phosphor,true);
            Bin(0,Role.Tank,vehicles);
            Bin(1,Role.Line,people);
            void Bin(int i,Role icon,int count)
            {
                var cell=new Rect(r.x+i*91,r.yMax+3,87,42);
                bool can=count>0 && !inbound && !play.AirPending;
                bool hot=can && Hitbox(cell,Action.AirCycle,null,i+1);
                Paint(cell,hot ? raised : backing);
                Icon(Insignia(icon),cell.x+11,cell.y+10,22,can ? ember : quiet);
                AirText(Number(count),cell.xMax-14,cell.center.y,18,can ? white : quiet,Align.Right);
            }
            if (!inbound && selected>=0 && !fixedPoint)
            {
                var track=new Rect(r.x,r.yMax+48,r.width,42);
                Paint(track,backing);
                AirKey(track,play.AirFollowing ? "Tracking   [F]" : "Track   [F]",Action.AirTrack,active:play.AirFollowing,size:17);
            }
            else if (!inbound && vehicles+people>0)
                AirText("NEXT   [TAB]",c.x,r.yMax+68,16,dim,Align.Center);
        }

        void Brackets(Rect r,Color32 tone)
        {
            float leg=Mathf.Min(20,Mathf.Min(r.width,r.height)*.25f);
            for (int i=0;i<4;i++)
            {
                float x=(i&1)==0 ? 1 : -1, y=i<2 ? 1 : -1;
                var corner=new Vector2(x>0?r.x:r.xMax,y>0?r.y:r.yMax);
                AirLine(corner,corner+Vector2.right*(leg*x),2,tone);
                AirLine(corner,corner+Vector2.up*(leg*y),2,tone);
            }
        }

        void AirLock(Vector2 at,float radius,bool inbound)
        {
            var tint=inbound ? ember : phosphor;
            if (inbound)
            {
                float left=Mathf.Clamp01((Game.Own.Air.Impact-play.AirTick)/Sortie.Delay);
                float rim=radius+10+left*14;
                for (int i=0;i<24;i++)
                {
                    float angle=i*Mathf.PI/12;
                    var d=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                    AirLine(at+d*rim,at+d*(rim+6),2,i<left*24 ? brass : steel);
                }
            }
            Brackets(new Rect(at.x-radius,at.y-radius,2*radius,2*radius),tint);
            for (int side=-1;side<=1;side+=2)
            {
                var arm=Vector2.right*side;
                AirLine(at+arm*(radius-5),at+arm*(radius+12),2,tint);
            }
        }

        void AirHud()
        {
            var air=Game.Own.Air;
            // The field may have a company drawer open behind the full-screen feed.
            var picture=new Rect(0,0,w,h);
            float mid=w*.5f;
            var lens=new Rect(14,h*.5f-166,131,332);
            var clock=new Rect(0,0,348,116);
            var channel=new Rect(mid-201,0,402,76+VoteSpace);
            var timer=new Rect(w-298,0,298,100);
            var bottom=new Rect(0,h-102,w,102);
            var scope=AirScope;
            scope.yMax+=90;
            bool Covered(Rect area) => clock.Overlaps(area) || channel.Overlaps(area) ||
                timer.Overlaps(area) || lens.Overlaps(area) || bottom.Overlaps(area) || scope.Overlaps(area);
            bool Visible(Vector2 at) => picture.Contains(at) && !Covered(new Rect(at,Vector2.one));
            AirFrame();
            bool inbound=air.Strike==AirStrike.Inbound;
            var impact=air.Strike==AirStrike.Complete && play.AirSelection<0 &&
                Skirmish.TryStrikePoint(air.Contact,out _) ? play.AirImpact : null;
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
                bool below=tab.y<0 || Covered(tab);
                if (below)
                {
                    tab.y+=2*lift;
                    if (Covered(tab)) tab.y=at.y-16;
                }
                var mark=tab.center;
                var rect=new Rect(at.x-span,at.y-span,span*2,span*2);
                bool hot=false;
                if (!inbound && !play.AirPending)
                {
                    hot=Hitbox(rect,Action.AirContact,null,e.Key);
                    hot|=Hitbox(tab,Action.AirContact,null,e.Key);
                }
                if (hot) hovered=TargetName(e);
                if (chosen)
                {
                    name=TargetName(e);
                    Lock(at,Mathf.Clamp(h*(e.Stats.Human ? .92f : 3.8f)/play.AirSpan,25,h*.30f),point.Ground());
                    continue;
                }
                if (hot) Brackets(rect,brass);
                if (e.Stats.Human)
                {
                    Dot(mark,12,backing);
                    Dot(mark,7,hot ? brass : phosphor);
                }
                else
                {
                    for (int side=-1;side<=1;side+=2)
                    {
                        var corner=mark+Vector2.right*(9*side);
                        AirLine(corner,mark+Vector2.up*9,2,hot ? brass : phosphor);
                        AirLine(corner,mark-Vector2.up*9,2,hot ? brass : phosphor);
                    }
                }
            }
            fieldHits=hits.Count;
            // The lens may have moved since input. Preview the encoded point under
            // this frame's cursor, giving the visible contact hitboxes first choice.
            bool preview=pick<0 && air.Strike==AirStrike.Ready && !play.AirPending &&
                Visible(mouse) && HitIndex(mouse,true)<0;
            int key=preview ? play.AirGroundKey(play.Rig.Intersect(play.Pointer)) : pick;
            bool dangerClose=false;
            string error=key>=0 && air.Strike==AirStrike.Ready ? Game.StrikeError(Game.Own,key,out dangerClose) :
                preview ? "Outside district" : null;
            if (preview && error!=null)
            {
                var slash=new Vector2(8,8);
                AirLine(mouse-slash,mouse+slash,2,accent);
                slash.x=-slash.x;
                AirLine(mouse-slash,mouse+slash,2,accent);
            }
            else if (impact is Vector3 hit)
            {
                Debug.Assert(Skirmish.TryStrikePoint(key,out var aim) && (hit.Ground()-aim).sqrMagnitude<.0001f,
                    "Strike confirmation moved from the ordered point");
                if (Place(hit,out var spot) && Visible(spot))
                    Brackets(new Rect(spot.x-24,spot.y-24,48,48),brass);
            }
            else if (Skirmish.TryStrikePoint(key,out var ground))
            {
                var surface=play.View.AirSurface(ground,out bool roof);
                if (Place(surface,out var spot) && Visible(spot))
                {
                    if (air.Strike==AirStrike.Ready && error==null)
                    {
                        var label=Join(roof ? "Building " : "Ground ",GridName(ground));
                        if (preview) hovered=dangerClose ? Join(label," / Friendlies nearby") : Join("Click to mark ",label);
                        else name=label;
                    }
                    if (preview || error!=null)
                        Brackets(new Rect(spot.x-14,spot.y-14,28,28),error!=null ? accent : dangerClose ? brass : phosphor);
                    else Lock(spot,24,ground);
                }
            }
            if (lockRadius>0) AirLock(lockAt,lockRadius,inbound);
            Hitbox(clock,Action.Block);
            Hitbox(channel,Action.Block);
            Hitbox(timer,Action.Block);
            Hitbox(lens,Action.Block);
            Hitbox(bottom,Action.Block);
            Hitbox(scope,Action.Block);
            AirReadouts(air,lens);
            DrawScope(air.Station,pick,inbound);
            AirFooter(air,pick,name,hovered,error,dangerClose);
            Debug.Assert(!HasPanelControl(Action.AirStrike,pick) || lockRadius>0 && Visible(lockAt) && error==null &&
                pick==play.AirSelection && !play.AirPending,"Strike requires a visible, valid selection");
            VoteStrip(mid,76);
        }

        void AirFooter(in Sortie air,int pick,string name,string hovered,string error,bool dangerClose)
        {
            float mid=w*.5f,y=h-39;
            var pause=new Rect(12,y-24,114,48);
            if (Hitbox(pause,Action.Pause))
            {
                Paint(pause,raised);
                if (play.Lan.Active) AirText(Upper(PauseHint),18,y-54,18,phosphor,max:268);
                else AirText("[SPACE]",66,y-54,18,phosphor,Align.Center);
            }
            var clock=play.Paused ? brass : paper;
            Icon(play.Paused ? 13 : 14,21,y-10,20,clock);
            Text(play.Paused ? "Resume" : "Pause",48,y,20,clock,Type.Heavy);
            int step=play.SpeedStep;
            void SpeedKey(Rect key,string label,int next)
            {
                if (AirKey(key,label,Action.Speed,FieldGame.SpeedChoice(next),size:26) && play.Lan.Active)
                    AirText(Upper(SpeedHint(next)),18,y-54,18,phosphor,max:268);
            }
            if (step>0) SpeedKey(new Rect(127,y-24,46,48),"−",step-1);
            AirText(step==0 ? "0.5×" : Phrase("{0}×",step),201,y,20,phosphor,Align.Center);
            if (step<FieldGame.MaxSpeed) SpeedKey(new Rect(231,y-24,48,48),"+",step+1);
            if (AirKey(new Rect(w-341,y-24,94,48),"Recall",Action.RecallAir))
                AirText("END FLIGHT  /  NO REFUND",w-338,y-54,18,amber);
            AirKey(new Rect(w-241,y-24,82,48),"Menu",Action.Menu);
            var back=new Rect(w-149,y-24,133,48);
            Paint(back,slate);
            AirKey(back,"Field  [Esc]",Action.AirView);

            bool ready=pick>=0 && error==null && name!=null && air.Strike==AirStrike.Ready && !play.AirPending;
            float room=Mathf.Min(568,w-734);
            string status=air.Strike switch {
                AirStrike.Inbound => Join("STRIKE INBOUND  ",Phrase("{0}s",Mathf.CeilToInt((air.Impact-Game.Ticks)*Skirmish.Step))),
                AirStrike.Lost or AirStrike.Protected or AirStrike.Complete when name!=null => Join(name,"   /   MISSILE SPENT"),
                AirStrike.Lost => "CONTACT LOST  /  STRIKE STOPPED",
                AirStrike.Protected => Skirmish.YardNotice,
                AirStrike.Complete => "STRIKE COMPLETE",
                _ => error ?? name ?? (pick>=0 ? "OUT OF FRAME" : hovered ?? "CLICK A UNIT OR GROUND")
            };
            if (play.AirPending) status="WAITING FOR HOST";
            else if (play.PriorityMessage && play.Message!=null) status=play.Message;
            if (ready)
            {
                const string warning="Friendlies nearby";
                float label=Length(status,21,Type.Heavy);
                if (dangerClose) label=Mathf.Max(label,Length(warning,18,Type.Heavy));
                float group=Mathf.Min(room,222+label);
                var command=new Rect(mid+group*.5f-202,y-25,202,50);
                Text(status,command.x-20,dangerClose ? y-11 : y,21,white,Type.Heavy,Align.Right,max:room-command.width-20);
                if (dangerClose) Text(warning,command.x-20,y+12,18,amber,Type.Heavy,Align.Right,max:room-command.width-20);
                AirKey(command,Phrase("Strike  ·  {0}s   [Enter]",Sortie.Delay/Production.TicksPerSecond),
                    Action.AirStrike,pick,true);
            }
            else AirText(Upper(status),mid,y,20,error!=null || air.Strike==AirStrike.Protected ? amber : dim,Align.Center,room);
            if (air.Strike==AirStrike.Inbound)
            {
                float remaining=Mathf.Clamp01((air.Impact-play.AirTick)/Sortie.Delay);
                for (int i=0;i<18;i++)
                    Block(mid-134+i*15,y+18,12,4,i<remaining*18 ? brass : steel);
            }
        }
    }
}
