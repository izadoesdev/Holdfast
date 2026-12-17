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
        internal bool InAir => airTicket!=0;
        internal bool Infrared { get; private set; }
        internal bool AirPending => airRequest?.State==LanOrderState.Pending;
        internal float AirSpan { get; private set; }
        internal float AirTick => Game.Ticks+remainder/Skirmish.Step;
        internal float AirProgress => Mathf.Clamp01((AirTick-Game.Own.Air.Arrival)/Sortie.Duration);
        const float AirClose=18, AirWide=88, StationSpan=68;
        internal float AirMagnification => AirWide/AirSpan;
        internal float AirZoomFraction => Mathf.InverseLerp(AirWide,AirClose,AirSpan);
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
            if (AirPending || !f.Offers(Tech.Reaper)) return;
            Minimal=false;
            if (!f.Learned(Tech.Reaper))
            {
                if (!hud.ResearchOpen) Act(Action.Research);
                hud.SelectResearch(ResearchNode.For(Tech.Reaper),true);
                return;
            }
            if (f.Air.OnStation(Game.Ticks)) { EnterAir(); return; }
            if (f.Air.Active) { Notify("Reaper Drone en route",true); return; }
            if (Game.FlightError(f) is string error)
            {
                if (hud.OpenPanel!=Action.Support) Cancel();
                Notify(error,true);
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
            Infrared=false;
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
            if (air.Strike!=AirStrike.Ready) AirSelection=-1;
            else if (!Game.HasAirContact(AirSelection))
            {
                AirSelection=-1;
                Notify("Contact lost",true);
            }
        }

        void AirKeys(Keyboard k)
        {
            if (k.f1Key.wasPressedThisFrame) Act(Action.Guide);
            else if (k.escapeKey.wasPressedThisFrame || k.yKey.wasPressedThisFrame) LeaveAir();
            else if (k.iKey.wasPressedThisFrame) Act(Action.Infrared);
            else if (k.homeKey.wasPressedThisFrame) Act(Action.AirCenter);
            else if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) Act(Action.AirStrike);
        }

        void AirClick(Mouse mouse,(Action action,int value) hit,ref bool pause)
        {
            if (airDragging) return;
            if (mouse.rightButton.wasPressedThisFrame) AirSelection=-1;
            else if (mouse.leftButton.wasPressedThisFrame)
            {
                if (hit.action==Action.Pause) pause=true;
                else if (hit.action==Action.Ground) AirSelection=-1;
                else if (hit.action is Action.AirView or Action.Infrared or Action.AirZoom or Action.AirCenter or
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
            airGoal=StationSpan;
            centering=true;
        }

        void ZoomAir(float factor,Vector2 anchor)
        {
            centering=false;
            airGoal=Mathf.Clamp(airGoal*factor,AirClose,AirWide);
            airAnchor=anchor;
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
                float speed=AirSpan*.68f*Rig.PanSpeed*(input.Fast ? Rig.ShiftBoost : 1);
                airOffset+=AirShift(lens,input.Pan).normalized*(dt*speed);
            }
            else if (centering)
            {
                airOffset*=1-blend;
                if (airOffset.sqrMagnitude<.0001f) { airOffset=default; centering=false; }
            }
            var station=Game.Own.Air.Station;
            airOffset=Game.Map.Size.Clamp(station+Vector2.ClampMagnitude(airOffset,VehicleLibrary.DroneRadius))-station;
        }

        void AirShot()
        {
            var air=Game.Own.Air;
            var center=Game.Map.Size.Clamp(air.Station+airOffset);
            var rotation=AirRotation(Rig.Bearing,MenuMotion ? AirProgress : 0);
            float response=MenuMotion && !Paused ?
                Mathf.SmoothStep(-.66f,0,(Time.unscaledTime-irisOpened)/.32f) : 0;
            float age=(AirTick-air.Impact)*Skirmish.Step;
            if (MenuMotion && air.Strike==AirStrike.Complete && age>=0 && age<.82f)
            {
                // Light caught by the lens, then a damped return. A burst
                // outside the picture must never shake or bleach this view.
                var shells=Game.Shells;
                for (int i=shells.Count-1;i>=0;i--)
                {
                    var s=shells[i];
                    if (s.Flight!=0 || s.Side!=Game.Viewer || s.Tick!=air.Impact || !s.Burst) continue;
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
                    if (!shell.Burst || age<0 || age>=4 || !game.AirSeesPoint(shell.Landing+Vector3.up)) continue;
                    bool own=shell.Flight==0 && shell.Side==game.Viewer && shell.Tick==air.Impact;
                    var center=shell.Landing+Vector3.up*.38f;
                    if (own && age<.4f)
                    {
                        // A brief local bloom falls away to reveal the field's
                        // own wave, soil, snow, debris and depth-tested smoke.
                        float flash=Mathf.Exp(-13*age);
                        float size=3.4f+age*21;
                        Puff(center,right*size,up*size,new Color(8,5,2,.76f*flash));
                        Puff(center,right*(size*2.1f),up*(size*.19f),new Color(6,5,4,.38f*flash));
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
            if (air.Strike!=AirStrike.Inbound || !view.InSight.Contains(air.Contact) ||
                view.DisplayedAlpha(air.Contact,out var point)<=0) return;
            // A drawn streak on the weather mesh, tied to the final second
            // of the order. No trajectory or camera state enters simulation.
            float left=(air.Impact-tick)*Skirmish.Step;
            if (left>1) return;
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
        static readonly string airTerms=$"{airPrice}   /   {Sortie.TravelSeconds}s to arrive   /   {Sortie.Seconds}s on station   /   One strike   /   {Sortie.RefitSeconds/60} min refit";
        static readonly string airPlacement=$"Click to dispatch   /   {airPrice}   /   {Sortie.TravelSeconds}s to arrive   /   No refund   /   Esc cancels";
        static string FlightTime(int ticks) => Minutes((ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond);

        void SupportButton(Rect cell)
        {
            var air=OffersReaper ? Game.Own.Air : default;
            bool ready=air.OnStation(Game.Ticks);
            string label=air.Active ? Join("Support  ",FlightTime(ready ? air.Remaining(Game.Ticks) :
                air.UntilReady(Game.Ticks))) : "Support";
            TopButton(cell,label,Action.Support,ready ? "Reaper Drone on station   /   Y opens the view" :
                air.Active ? "Reaper Drone en route" : OffersReaper ? tabs[SupportTab].help :
                "Support vehicles, convoys and command bus");
            if (air.Active)
                Block(cell.x+6,cell.yMax-3,cell.width-12,2,ready ? amber : quiet);
        }

        // The vehicle grid, numbers and queue stay put as a flight changes state.
        void SupportOrders(Rect r)
        {
            var force=Game.Own;
            var air=force.Air;
            bool locked=!force.Learned(Tech.Reaper);
            bool ready=air.OnStation(Game.Ticks);
            int wait=air.UntilReady(Game.Ticks);
            bool transit=air.Active && !ready;
            bool shortfall=!locked && !air.Active && wait==0 && Game.Supplies<Sortie.Price;
            bool recall=transit && !play.AirPending;
            string detail=airSchedule;
            string label;
            if (play.AirPending) label="Waiting for host";
            else if (locked)
            {
                var study=ResearchNode.For(Tech.Reaper);
                int queuedAt=force.StudyIndex(study);
                label=force.ActiveStudy==study ? Join(StudyWait(force)??"Studying","   ",Minutes(force.StudySecondsLeft)) :
                    queuedAt>=0 ? Phrase("Queued   /   No. {0}",queuedAt+1) :
                    Phrase("Research   /   {0} RP",force.AdditionalCost(study));
            }
            else if (ready)
            {
                label=Join("Open view   ",FlightTime(air.Remaining(Game.Ticks)));
                detail=Join("On station   /   ",GridName(air.Station));
            }
            else if (wait>0) label=Join(transit ? "Arriving   " : "Refit   ",FlightTime(wait));
            else label=shortfall ? Phrase("Need {0} more",Sortie.Price-(int)Game.Supplies) : "Dispatch";
            string help=locked ? Join("Open Recon research   /   ",airTerms) :
                ready ? "Open the live picture   Y" : transit ? "View available after arrival" : airTerms;
            var link=r;
            if (recall) link.xMax-=88;
            bool hot=Hitbox(link,Action.AirView,help);
            Shade(r,hot ? raised : slate,new Color32(20,23,23,255),true);
            float artHeight=r.height-35;
            ReaperArt(new Vector2(r.xMax-68,r.y+artHeight*.52f),Mathf.Min(1,artHeight/66),locked);
            float left=r.x+12;
            bool compact=r.height<88;
            float titleY=r.y+(compact?15:18);
            Text(Sortie.Name,left,titleY,19,white,Type.Heavy);
            if (!transit && wait==0 && !play.AirPending)
                Code("[Y]",left+133,titleY,quiet,14);
            if (!compact) Text(detail,left,r.y+40,15,paper,max:171);
            float y=r.yMax-17;
            Block(r.x+10,y-17,r.width-20,1,steel);
            if (locked) Padlock(left,y,amber);
            Text(label,left+(locked?20:0),y,17,shortfall ? accent : amber,Type.Heavy,max:locked ? 152 : 172);
            if (recall)
                StationButton(new Rect(link.xMax,r.yMax-34,84,34),"Recall",Action.RecallAir,air.Ticket,paper,"End this flight without refund");
            else if (!air.Active && !play.AirPending)
                Text(airPrice,r.xMax-10,y,15,shortfall ? accent : paper,Type.Heavy,Align.Right);
            if (hot) Border(r,amber);
            if (air.Active || wait>0)
            {
                float share=ready ? (float)air.Remaining(Game.Ticks)/Sortie.Duration :
                    1f-(float)wait/(transit ? Sortie.Travel : Sortie.Refit);
                Block(r.x,r.yMax-3,r.width*Mathf.Clamp01(share),3,air.Active ? amber : quiet);
            }
        }

        // MQ-9A planform, 66 ft across by 36 ft long. Broaden the nose at card scale.
        void ReaperArt(Vector2 center,float scale,bool locked)
        {
            var light=locked ? quiet : paper;
            var metal=locked ? new Color32(135,131,121,255) : new Color32(186,176,152,255);
            var shade=new Color32(97,96,87,255);
            var trim=locked ? shade : new Color32(72,112,130,255);
            Vector2 P(float x,float y,float lift=0) =>
                center+new Vector2(x*.90f-y*.41f,y*.76f+x*.34f-lift)*scale;
            // The pusher sits behind the raised tail surfaces.
            Stroke(P(-10,33),P(10,33),1.8f*scale,metal);
            Dot(P(0,33),5*scale,shade);
            for (int side=-1;side<=1;side+=2)
            {
                Vector2 Wing(float x,float y,float lift=0) => P(side*x,y,lift);
                var face=side>0 ? light : metal;
                Quad(Wing(2,-7),Wing(66,-3),Wing(66,3),Wing(2,6),face,default);
                Quad(Wing(3,3),Wing(61,1),Wing(61,3),Wing(3,6),shade,default);
                Quad(Wing(3,-7),Wing(61,-3),Wing(61,-2),Wing(3,-5),light,default);
                Quad(Wing(48,-4),Wing(53,-4),Wing(53,2),Wing(48,2),trim,default);
                Quad(Wing(63,-3),Wing(66,-3),Wing(66,3),Wing(63,3),locked ? metal : amber,default);
                Quad(Wing(1,17),Wing(20,24,7),Wing(20,29,7),Wing(1,29),face,default);
                Stroke(Wing(2,28),Wing(20,28,7),1.8f*scale,shade);
                Quad(Wing(0,-36),Wing(5,-32),Wing(5,-13),Wing(0,-9),face,default);
                Quad(Wing(0,-10),Wing(5,-15),Wing(3,30),Wing(0,36),side>0 ? metal : shade,default);
            }
            Stroke(P(1,-27),P(1,19),1.6f*scale,light);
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
            Stroke(a,b,width+2,backing);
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

        // A clock on the rim counts down in game time. The last ten seconds
        // change colour without flashing, including when motion is disabled.
        void AirClock(in Sortie air)
        {
            int remaining=air.Remaining(Game.Ticks);
            bool low=remaining<=10*Production.TicksPerSecond;
            var tone=low ? ember : brass;
            var pivot=new Vector2(w-64,58);
            float share=1-play.AirProgress;
            Dot(pivot,65,Fade(backing,.68f));
            const int segments=30;
            for (int i=0;i<segments;i++)
            {
                float a=2*Mathf.PI*i/segments;
                var spoke=new Vector2(Mathf.Sin(a),-Mathf.Cos(a));
                var color=i<share*segments ? tone : Fade(paper,.30f);
                Stroke(pivot+spoke*(i%5==0 ? 25 : 28),pivot+spoke*35,4,color);
            }
            float angle=share*2*Mathf.PI;
            AirLine(pivot,pivot+new Vector2(Mathf.Sin(angle),-Mathf.Cos(angle))*18,3,phosphor);
            Dot(pivot,7,tone);
            AirText(FlightTime(remaining),w-116,42,34,low ? ember : phosphor,Align.Right);
            AirText(play.Paused ? "PAUSED" : "ON STATION",w-116,77,18,play.Paused ? brass : dim,Align.Right);
        }

        void AirReadouts(in Sortie air,Rect lens)
        {
            var tone=play.Infrared ? ember : brass;
            Wings(new Vector2(64,57),76,tone);
            Text(Upper(Sortie.Name),119,41,25,backing,Type.Heavy,spacing:1.8f);
            Text(Upper(Sortie.Name),118,39,25,white,Type.Heavy,spacing:1.8f);
            var mode=new Rect(109,56,225,46);
            bool hot=Hitbox(mode,Action.Infrared);
            if (hot) Paint(mode,raised);
            string picture=play.Infrared ? "INFRARED" : "OPTICAL";
            if (hot) picture=play.Infrared ? "TO OPTICAL" : "TO INFRARED";
            AirText(picture,118,78,19,tone);
            float width=Length(picture,19,Type.Mono,.55f);
            AirText("[I]",135+width,78,18,dim);
            Block(mode.x+9,mode.yMax-3,width,2,tone);

            string place=Join(Upper(Game.Map.Layout.Name),"   /   ",GridName(air.Station));
            float span=Mathf.Min(280,Length(place,19,Type.Mono,.55f));
            AirText(place,w*.5f,44,19,phosphor,Align.Center,span);
            for (int side=-1;side<=1;side+=2)
            {
                var end=new Vector2((w+span*side)*.5f+side*16,44);
                AirLine(end,end+Vector2.right*(side*37),1,dim);
                AirLine(end,end+new Vector2(4*side,-5),2,tone);
            }
            AirClock(air);

            // The thumb travels on the same arc as the magnification marks.
            float y=lens.center.y-22;
            Vector2 ScalePoint(float t) => new(lens.x+31+23*(1-t*t),y+82*t);
            for (int i=-10;i<=10;i++)
            {
                var tick=ScalePoint(i*.1f);
                AirLine(tick-Vector2.right*(i%5==0 ? 21 : 10),tick,i%5==0 ? 2 : 1,dim);
            }
            AirKey(new Rect(lens.x,y-137,62,48),"+",Action.AirZoom,80,size:30);
            AirKey(new Rect(lens.x,y+89,62,48),"−",Action.AirZoom,125,size:30);
            var thumb=ScalePoint(1-2*play.AirZoomFraction);
            AirLine(thumb-Vector2.right*27,thumb+Vector2.right*5,4,tone);
            int tenth=Mathf.RoundToInt(play.AirMagnification*10);
            AirText(Join(Number(tenth/10),".",Number(tenth%10),"×"),thumb.x+15,thumb.y,21,tone);
            var center=new Rect(lens.x,lens.yMax-46,96,46);
            Paint(center,Fade(backing,.63f));
            if (AirKey(center,"Center",Action.AirCenter))
                AirText("[HOME]",center.center.x,lens.yMax+16,18,phosphor,Align.Center);
        }

        void AirHud()
        {
            var air=Game.Own.Air;
            // The field may have a company drawer open behind the full-screen feed.
            var picture=new Rect(0,0,w,h);
            float mid=w*.5f;
            var lens=new Rect(14,h*.5f-166,131,332);
            var clock=new Rect(0,0,348,116);
            var channel=new Rect(mid-201,0,402,76);
            var timer=new Rect(w-298,0,298,100);
            var bottom=new Rect(0,h-102,w,102);
            bool Covered(Rect area) => clock.Overlaps(area) || channel.Overlaps(area) ||
                timer.Overlaps(area) || lens.Overlaps(area) || bottom.Overlaps(area);
            AirFrame();
            int pick=air.Strike==AirStrike.Inbound ? air.Contact : play.AirSelection;
            string name=null,hovered=null;
            int available=0;
            var poses=play.View.EnemyPoses;
            for (int i=0;i<poses.Count;i++)
            {
                var e=poses[i];
                bool chosen=e.Key==pick;
                if (e.Motion.Dead || !chosen && air.Strike!=AirStrike.Ready) continue;
                if (play.View.DisplayedAlpha(e.Key,out var point)<=0 ||
                    !Place(point+Vector3.up*(e.Stats.Human ? .85f : 1.45f),out var at) ||
                    !picture.Contains(at) || Covered(new Rect(at,Vector2.one))) continue;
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
                if (air.Strike==AirStrike.Ready && !play.AirPending)
                {
                    hot=Hitbox(rect,Action.AirContact,null,e.Key);
                    hot|=Hitbox(tab,Action.AirContact,null,e.Key);
                }
                if (chosen) name=e.Stats.NameFor(Game.Foe.Faction);
                if (hot) hovered=e.Stats.NameFor(Game.Foe.Faction);
                ++available;
                if (!chosen && !hot)
                {
                    Dot(mark,13,backing);
                    Dot(mark,8,phosphor);
                    continue;
                }
                var side=Vector2.right*12;
                var toward=below ? Vector2.down : Vector2.up;
                var tip=mark+toward*7;
                AirLine(mark-side,tip,4,chosen ? amber : phosphor);
                AirLine(mark+side,tip,4,chosen ? amber : phosphor);
                if (chosen) AirLine(mark-side-toward*7,mark+side-toward*7,3,amber);
            }
            fieldHits=hits.Count;
            Hitbox(clock,Action.Block);
            Hitbox(channel,Action.Block);
            Hitbox(timer,Action.Block);
            Hitbox(lens,Action.Block);
            Hitbox(bottom,Action.Block);
            AirReadouts(air,lens);
            AirFooter(air,pick,name,hovered,available);
        }

        void AirFooter(in Sortie air,int pick,string name,string hovered,int available)
        {
            float mid=w*.5f,y=h-39;
            var pause=new Rect(12,y-24,114,48);
            if (Hitbox(pause,Action.Pause))
            {
                Paint(pause,raised);
                AirText("[SPACE]",66,y-54,18,phosphor,Align.Center);
            }
            var clock=play.Paused ? brass : paper;
            Icon(play.Paused ? 13 : 14,21,y-10,20,clock);
            Text(play.Paused ? "Resume" : "Pause",48,y,20,clock,Type.Heavy);
            int step=play.SpeedStep;
            if (step>0) AirKey(new Rect(127,y-24,46,48),"−",Action.Speed,FieldGame.SpeedChoice(step-1),size:26);
            AirText(step==0 ? "0.5×" : Phrase("{0}×",step),201,y,20,phosphor,Align.Center);
            if (step<FieldGame.MaxSpeed) AirKey(new Rect(231,y-24,48,48),"+",Action.Speed,FieldGame.SpeedChoice(step+1),size:26);
            if (AirKey(new Rect(w-341,y-24,94,48),"Recall",Action.RecallAir))
                AirText("END FLIGHT  /  NO REFUND",w-338,y-54,18,amber);
            AirKey(new Rect(w-241,y-24,82,48),"Menu",Action.Menu);
            var back=new Rect(w-149,y-24,133,48);
            Paint(back,slate);
            AirKey(back,"Field  [Esc]",Action.AirView);

            string error=pick>=0 && air.Strike==AirStrike.Ready ? Game.StrikeError(Game.Own,pick) : null;
            bool ready=error==null && name!=null && air.Strike==AirStrike.Ready && !play.AirPending;
            float room=Mathf.Min(568,w-734);
            string status=air.Strike switch {
                AirStrike.Inbound => Join("STRIKE INBOUND  ",Phrase("{0}s",Mathf.CeilToInt((air.Impact-Game.Ticks)*Skirmish.Step))),
                AirStrike.Lost => "CONTACT LOST  /  STRIKE STOPPED",
                AirStrike.Blocked => "FRIENDLIES NEARBY  /  STOPPED",
                AirStrike.Protected => Skirmish.YardNotice,
                AirStrike.Complete => "STRIKE COMPLETE",
                _ => error ?? name ?? (pick>=0 ? "OUT OF FRAME" : hovered ??
                    (available==0 ? "NO CONTACTS  /  WASD TO PAN" : "SELECT A MARKED UNIT"))
            };
            if (play.AirPending) status="WAITING FOR HOST";
            else if (play.PriorityMessage && play.Message!=null) status=play.Message;
            if (ready)
            {
                float group=Mathf.Min(room,222+Length(status,21,Type.Heavy));
                var command=new Rect(mid+group*.5f-202,y-25,202,50);
                Text(status,command.x-20,y,21,white,Type.Heavy,Align.Right,max:room-command.width-20);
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
