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
        int requestedFlight;
        Vector2 airOffset, airAnchor, airDragStart;
        bool airDragging, centering;
        float airGoal;
        internal int AirSelection { get; private set; }=-1;
        internal bool InAir => airTicket!=0;
        internal bool Infrared { get; private set; }
        internal bool AirPending => airRequest?.State==LanOrderState.Pending;
        internal float AirSpan { get; private set; }
        internal float AirTick => Game.Ticks+remainder/Skirmish.Step;
        const float AirClose=18, AirWide=88, StationSpan=68;
        internal float AirMagnification => AirWide/AirSpan;
        internal float AirZoomFraction => Mathf.InverseLerp(AirWide,AirClose,AirSpan);
        void LensSound() => tones.PlayOneShot(ambience.Iris,Prefs.Selection.Factor*.7f);

        void ToggleAir()
        {
            if (Modal) return;
            if (InAir) { LeaveAir(); return; }
            if (AirPending) return;
            Minimal=false;
            if (Game.Own.Air.Active) { EnterAir(); return; }
            if (OrderCheck.Cost(Game.Own,Sortie.Price).Error is string error)
            {
                Cancel();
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
            requestedFlight=0;
            if (!InAir) return;
            airTicket=0;
            AirSelection=-1;
            Infrared=false;
            video.AirLook(false,false);
            Rig.EndSurveyShot();
            HaltInput();
        }

        void SendAir(Request kind,Vector2 station=default)
        {
            if (AirPending) return;
            int ticket=kind==Request.CallAir ? Game.Own.Air.Ticket : airTicket;
            if (kind==Request.CallAir) Cancel();
            var receipt=Order(new BattleOrder(kind,value:AirSelection) { Ticket=ticket, Point=station });
            OrderSound(receipt.Ok);
            if (!receipt.Ok) { Notify(receipt.Error,true); return; }
            if (kind==Request.CallAir) requestedFlight=ticket+1;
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
            if (InAir && (!air.Active || airTicket!=air.Ticket))
            {
                LeaveAir();
                Notify("Drone departed");
            }
            if (Mode==Tool.AirStation && air.Active) Cancel();
            if (AirPending) return;
            if (airRequest?.State is LanOrderState.Failed or LanOrderState.Refused) PriorityMessage=true;
            if (!Modal && requestedFlight!=0 && air.Active && air.Ticket==requestedFlight &&
                (airRequest==null || airRequest.State==LanOrderState.Applied)) EnterAir();
            airRequest=null;
            requestedFlight=0;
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

        // Project a screen displacement onto the inclined ground plane. The
        // wheel keeps its original gesture anchor through the momentum tail.
        Vector2 AirShift(Vector2 pixels)
        {
            var lens=Rig.Lens;
            var right=lens.transform.right.Ground();
            var north=new Vector2(-right.y,right.x);
            return (right*pixels.x+north*(pixels.y/-lens.transform.forward.y))/Mathf.Max(1,lens.pixelHeight);
        }

        void SteerAir(CameraInput input,float dt)
        {
            var middle=Mouse.current?.middleButton;
            if (airDragging && (middle==null || !middle.isPressed || input.Pan!=Vector2.zero)) airDragging=false;
            if (middle!=null && middle.wasPressedThisFrame && input.Grab)
            {
                StopAirMotion();
                airDragging=true;
                airDragStart=input.Pointer;
            }
            if (airDragging)
            {
                airOffset+=AirShift(airDragStart-input.Pointer)*AirSpan;
                airDragStart=input.Pointer;
            }
            else if (input.Wheel!=0 || input.KeyZoom!=0)
            {
                float zoom=.18f*Mathf.Clamp(input.Wheel,-3,3)+2.4f*dt*input.KeyZoom;
                var anchor=input.Wheel!=0 && !Prefs.Anchor.Enabled ?
                    AirShift((input.WheelAt ?? input.Pointer)-Rig.Lens.pixelRect.center) : default;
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
                airOffset+=AirShift(input.Pan).normalized*(dt*speed);
            }
            else if (centering)
            {
                airOffset*=1-blend;
                if (airOffset.sqrMagnitude<.0001f) { airOffset=default; centering=false; }
            }
            var station=Game.Own.Air.Station;
            airOffset=Battlefield.Clamp(station+Vector2.ClampMagnitude(airOffset,Skirmish.DroneRadius))-station;
        }

        void AirShot()
        {
            var air=Game.Own.Air;
            float time=(Sortie.Duration-air.End+AirTick)*Skirmish.Step;
            float angle=MenuMotion ? time*.095f : 0;
            float yaw=Rig.Bearing+Mathf.Sin(angle)*9;
            var center=Battlefield.Clamp(air.Station+airOffset);
            var rotation=Quaternion.Euler(78+Mathf.Sin(angle*1.47f)*2,yaw,0);
            float response=0;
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
                    center=Battlefield.Clamp(center+jolt*(AirSpan*.011f*kick));
                    response=weight*(1.02f*Mathf.Exp(-38*age)-.6f*Mathf.Sin(Mathf.PI*age/.82f)*Mathf.Exp(-2.8f*age));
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
            var sweep=up*32-right*24-forward*18;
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
        const int AirRow=40;
        static readonly string airPrice=$"{Sortie.Price} supplies  /  {Sortie.Seconds}s";
        static readonly string airPlacement=$"Click the field to call a drone   /   {airPrice}   /   One strike   /   Esc cancels";
        string AirTime => Minutes((Game.Own.Air.Remaining(Game.Ticks)+Production.TicksPerSecond-1)/Production.TicksPerSecond);

        void AirLink(Rect r)
        {
            bool active=Game.Own.Air.Active;
            bool choosing=play.Mode==Tool.AirStation;
            bool hot=Hitbox(r,Action.AirView,active ? "Return to the drone   Y" :
                choosing ? "Cancel placement" : "Choose a station on the field   /   One strike   /   No refund");
            ControlFace(r,hot,choosing);
            var tint=choosing ? ground : active ? calm : Game.Supplies<Sortie.Price ? accent : paper;
            Icon(93,r.x+8,r.y+7,24,tint);
            Text(choosing ? "Choose point" : "Air View",r.x+39,r.center.y,19,choosing?ground:white,Type.Heavy);
            Text(play.AirPending ? "Waiting" : active ? Join("On station   ",AirTime) : airPrice,
                r.xMax-37,r.center.y,18,tint,Type.Heavy,Align.Right,max:144);
            Code("Y",r.xMax-11,r.center.y,choosing?ink:quiet,16,Align.Right);
            if (active) Block(r.x,r.yMax-2,r.width*Game.Own.Air.Remaining(Game.Ticks)/Sortie.Duration,2,calm);
        }

        // Etch the readouts directly into the picture. The dark keyline
        // keeps the same type usable over snow, roofs and hot highlights.
        static readonly Color32 phosphor=new(240,247,241,255), dim=new(204,215,209,235),
            backing=new(3,8,8,207), warning=new(255,198,111,255);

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

        // The whole cell responds, even when its only visible part is text.
        bool AirKey(Rect cell,string label,Action action,int id=0,bool active=false,float size=19)
        {
            bool hot=Hitbox(cell,action,null,id);
            if (hot) Paint(cell,Fade(ground,.68f));
            AirText(label,cell.center.x,cell.center.y,size,active || hot ? phosphor : dim,
                Align.Center,cell.width-6);
            if (hot || active)
            {
                var under=new Vector2(cell.center.x,cell.center.y+size*.81f);
                var half=Vector2.right*(cell.width*.32f);
                AirLine(under-half,under+half,2,phosphor);
            }
            return hot;
        }

        void AirFrame()
        {
            // Soft edge falloff, with no continuous border across the scene.
            var clear=Fade(ground,0);
            var dark=Fade(ground,.62f);
            Shade(new Rect(0,0,w,139),dark,clear,true);
            Shade(new Rect(0,h-122,w,122),clear,dark,true);
            Shade(new Rect(0,0,118,h),Fade(ground,.34f),clear);
            for (int i=0;i<4;i++)
            {
                int sx=(i&1)==0 ? 1 : -1, sy=i<2 ? 1 : -1;
                var corner=new Vector2(sx>0 ? 22 : w-22,sy>0 ? 22 : h-22);
                AirLine(corner,corner+Vector2.right*(sx*28),2,phosphor);
                AirLine(corner,corner+Vector2.up*(sy*28),2,phosphor);
            }
        }

        void AirReadouts(in Sortie air,Rect lens)
        {
            var lamp=new Vector2(51,51);
            Dot(lamp,14,backing);
            Dot(lamp,10,play.Paused ? warning : phosphor);
            AirText(play.Paused ? "PAUSED" : "LIVE",68,51,21,phosphor);
            AirText(Clock(Game.Ticks),169,51,21,phosphor);
            string channel=Join(Phrase("AIR {0:00}",air.Ticket),"  /  ",Upper(Game.Map.Layout.Name),Join("  ",GridName(air.Station)));
            AirText(channel,w*.5f,51,19,dim,Align.Center,342);
            bool hot=Hitbox(new Rect(33,70,238,44),Action.Infrared);
            string mode=play.Infrared ? "INFRARED" : "OPTICAL";
            if (hot) mode=play.Infrared ? "TO OPTICAL" : "TO INFRARED";
            AirText(Join("[I]  ",mode),46,90,19,hot ? phosphor : dim);
            int remaining=air.Remaining(Game.Ticks);
            var time=remaining<=10*Production.TicksPerSecond ? warning : phosphor;
            AirText("ON STATION",w-157,51,18,dim,Align.Right);
            AirText(AirTime,w-45,51,29,time,Align.Right);
            var start=new Vector2(w-276,82);
            AirLine(start,start+Vector2.right*231,2,Fade(phosphor,.28f));
            float length=231f*remaining/Sortie.Duration;
            if (length>0) Block(start.x,start.y-1,length,2,time);
            for (int i=0;i<=9;i++)
            {
                float offset=231*i/9f;
                Block(start.x+offset-1,start.y-4,2,8,offset<=length ? time : dim);
            }

            // The ruler reports only the magnification of the game camera.
            float x=lens.x+36,y=lens.y+60;
            AirKey(new Rect(x-28,lens.y,56,48),"+",Action.AirZoom,80,size:28);
            AirKey(new Rect(x-28,y+158,56,48),"−",Action.AirZoom,125,size:28);
            for (int i=0;i<=16;i++)
            {
                var tick=new Vector2(x-9,y+i*9);
                AirLine(tick,tick+Vector2.right*(i%4==0 ? 19 : 9),1.6f,dim);
            }
            int tenth=Mathf.RoundToInt(play.AirMagnification*10);
            var pos=new Vector2(x-12,y+144*(1-play.AirZoomFraction));
            AirLine(pos,pos+Vector2.right*31,4,phosphor);
            AirText(Join(Number(tenth/10),".",Number(tenth%10),"×"),pos.x+41,pos.y,21,phosphor);
            if (AirKey(new Rect(lens.x,lens.yMax-45,120,45),"CENTER",Action.AirCenter))
                AirText("[HOME]",lens.x+60,lens.yMax+12,18,phosphor,Align.Center);
        }

        void AirHud()
        {
            var air=Game.Own.Air;
            // The field may have a company drawer open behind the full-screen feed.
            var picture=new Rect(0,0,w,h);
            float mid=w*.5f;
            var lens=new Rect(22,h*.5f-156,129,312);
            var clock=new Rect(0,0,286,116);
            var channel=new Rect(mid-180,0,360,76);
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
                if (!chosen && air.Strike!=AirStrike.Ready) continue;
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
                    Dot(mark,9,backing);
                    Dot(mark,5,dim);
                    continue;
                }
                var side=Vector2.right*10;
                var toward=below ? Vector2.down : Vector2.up;
                var tip=mark+toward*5;
                AirLine(mark-side,tip,3,phosphor);
                AirLine(mark+side,tip,3,phosphor);
                if (chosen) AirLine(mark-side-toward*6,mark+side-toward*6,2,phosphor);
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
            float mid=w*.5f,y=h-51;
            if (AirKey(new Rect(35,y-24,98,48),play.Paused ? "RESUME" : "PAUSE",Action.Pause))
                AirText("[SPACE]",84,y-33,18,phosphor,Align.Center);
            for (int step=0;step<=FieldGame.MaxSpeed;step++)
            {
                var cell=new Rect(143+step*46,y-24,46,48);
                bool active=step==play.SpeedStep;
                string rate=step==0 ? ".5" : Number(step);
                AirKey(cell,active ? Join(rate,"×") : rate,Action.Speed,FieldGame.SpeedChoice(step),active);
            }
            if (AirKey(new Rect(w-379,y-24,106,48),"RECALL",Action.RecallAir))
                AirText("END FLIGHT  /  NO REFUND",w-374,y-33,18,warning);
            AirKey(new Rect(w-262,y-24,81,48),"MENU",Action.Menu);
            AirKey(new Rect(w-170,y-24,137,48),"FIELD [ESC]",Action.AirView);

            string error=pick>=0 && air.Strike==AirStrike.Ready ? Game.StrikeError(Game.Own,pick) : null;
            bool ready=error==null && name!=null && air.Strike==AirStrike.Ready && !play.AirPending;
            float room=Mathf.Min(516,w-810);
            string status=air.Strike switch {
                AirStrike.Inbound => Join("STRIKE INBOUND  ",Phrase("{0}s",Mathf.CeilToInt((air.Impact-Game.Ticks)*Skirmish.Step))),
                AirStrike.Lost => "CONTACT LOST  /  STRIKE STOPPED",
                AirStrike.Blocked => "FRIENDLIES NEARBY  /  STOPPED",
                AirStrike.Complete => "STRIKE COMPLETE",
                _ => error ?? name ?? (pick>=0 ? "OUT OF FRAME" : hovered ??
                    (available==0 ? "NO CONTACTS  /  WASD TO PAN" : "SELECT A MARKED UNIT"))
            };
            if (play.AirPending) status="WAITING FOR HOST";
            else if (play.PriorityMessage && play.Message!=null) status=play.Message;
            if (ready)
            {
                var command=new Rect(mid-122,y-22,244,48);
                AirText(Upper(status),mid,y-33,19,phosphor,Align.Center,room);
                AirKey(command,Phrase("[ENTER] STRIKE  /  {0}s",Sortie.Delay/Production.TicksPerSecond),
                    Action.AirStrike,pick,true,19);
            }
            else AirText(Upper(status),mid,y,19,error!=null ? warning : dim,Align.Center,room);
            if (air.Strike==AirStrike.Inbound)
                Block(mid-120,y+18,240*Mathf.Clamp01(1-(air.Impact-play.AirTick)/Sortie.Delay),2,phosphor);
        }
    }
}
