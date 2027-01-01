using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        BattleOrder lastControl;
        OrderBatch wheelReply;
        internal Group LocalGun => Lan.Active && Lan.Guest && AtControls && !lastControl.DriveToPoint &&
            (wheelReply?.Pending==true || wheelReply?.Accepted>0 && lastControl.Value<0) ? lastControl.Unit : null;
        int controlTick;
        // Rounds aboard when the button went down. Less than none: no shot is asked for.
        int heldFrom=-1;
        // A click a little too early still gets its round, one that is long over doesn't go off somewhere else.
        const float ClickKeeps=1;
        float letGoAt;
        bool wheelHint;
        internal bool AtControls => lastControl.Unit!=null;
        Group wheelWanted;
        // He rode along before he took the wheel, so that is what he goes back to.
        bool rodeAlong;
        internal bool CanDrive => Live && !Modal && !InAir && !Watching && !Reviewing && Mode==Tool.Select && Selection.Count==1 &&
            Skirmish.HasCrewGun(First) && !First.Disabled && Game.CanOrder(First) && First.FollowSlot()>=0 &&
            (!First.Stats.Helicopter || First.Reports[0].FlightHeight>0 && !First.Reports[0].Crew.GunnerHurt);
        internal bool CanTakeWheel => CanDrive && !Paused && Following && Rig.Arrived && !Rig.InEyes;
        internal Vector2 GunAim => lastControl.Point;
        // What is in the middle of the picture this frame. The order to the gun follows once a tick.
        internal Vector3 SightMark { get; private set; }
        // The mouse belongs to the view, and the sight is the middle of the picture.
        internal bool Sighting => AtControls && CanTakeWheel && Rig.Laying;
        internal Vector2 Steering => lastControl.Heading;
        internal bool Aimed { get; private set; }
        internal bool GunOnEnemy => lastControl.Value>=0;

        // From the field the camera goes there first, and he has the wheel when it arrives.
        void TakeWheel(Action action)
        {
            if (!AtControls && wheelWanted==null) rodeAlong=Following;
            if (AtControls || CanTakeWheel) { now.Wheel=action; return; }
            wheelWanted=First;
            if (!Following) ShowPerson(Action.Inspect,First.FollowSlot());
        }

        // At the wheel the launchers fire towards the sight at once.
        void ScreenAhead()
        {
            var hull=First.Reports[0];
            var aim=(GunAim-hull.Position).normalized;
            if (Vector2.Dot(aim,hull.ScreenFacing)<.6f) aim=hull.ScreenFacing;
            FieldChoice=FieldOp.Smoke;
            fieldUnit=First;
            PlaceFieldOrder(Game.Map.Size.Clamp(hull.Position+aim*(Skirmish.SmokeRange*.75f)));
        }

        // Only the button, Back or losing the unit ends control.
        internal static BattleOrder? WheelOrder(BattleOrder last,int elapsed,Group unit,Action action,
            Vector2 drive,Vector2 point,int? enemy,bool pressed,bool move=false,float height=0,bool letGo=false)
        {
            if (last.Unit!=null && (action is Action.TakeWheel or Action.Back || last.Unit!=unit))
                return new BattleOrder(Request.ControlGun,last.Unit){Connect=true};
            if (unit==null || last.Unit==null && action!=Action.TakeWheel) return null;
            int key=enemy ?? -1;
            if (move && drive==default && last.Unit!=null)
                return new BattleOrder(Request.ControlGun,unit,-1){Point=point,Ticket=1};
            if (last.Unit!=null && !last.DriveToPoint && !pressed && !letGo && last.Heading==drive && last.Value==key &&
                (elapsed==0 || point==last.Point && elapsed<Production.TicksPerSecond/2)) return null;
            return new BattleOrder(Request.ControlGun,unit,key,pressed){Point=point,Heading=drive,Yaw=height,Ticket=letGo && !pressed ? BattleOrder.LetGo : 0};
        }

        void DriveAnswered(Receipt answer)
        {
            if (answer.Ok) return;
            Notify(answer.Error);
            OrderSound(false);
        }

        Vector2? SeenAt(int key)
        {
            foreach (var enemy in View.EnemyPoses) if (enemy.Key==key) return enemy.Motion.Position;
            return null;
        }

        void VehicleInput()
        {
            Aimed=false;
            if (wheelWanted!=null)
            {
                if (!Following || First!=wheelWanted) wheelWanted=null;
                else if (CanTakeWheel) (wheelWanted,now.Wheel)=(null,Action.TakeWheel);
            }
            if (!AtControls && now.Wheel!=Action.TakeWheel) return;
            if (Game==null) { lastControl=default; return; }
            // A pause leaves everything as it is.
            if (Paused && Following && CanDrive && now.Wheel is not (Action.TakeWheel or Action.Back)) return;
            var unit=CanTakeWheel ? First : null;
            bool aiming=unit!=null && now.CurrentLayout && !now.OverPanel && Sighting;
            Aimed=aiming;
            var point=lastControl.Point;
            var trigger=Mouse.current?.leftButton;
            bool flying=unit?.Stats.Helicopter==true;
            bool pressed=aiming && trigger?.wasPressedThisFrame==true, letGo=false;
            // A held button goes on firing where the sight points, and so does a click whose round is still to come.
            // Letting go after the first round takes back the one still asked for.
            if (AtControls && unit!=null)
            {
                int rounds=Game.Sections(unit.Side)[unit.Id].Leader.RoundsLeft;
                if (pressed) heldFrom=rounds;
                if (trigger?.isPressed==true) letGoAt=FilmTime.Now;
                else if (heldFrom>=0 && (rounds<heldFrom || FilmTime.Now-letGoAt>ClickKeeps))
                {
                    letGo=true;
                    heldFrom=-1;
                }
            }
            else heldFrom=-1;
            bool fire=pressed || aiming && heldFrom>=0 && Game.Ticks!=controlTick;
            bool move=aiming && Mouse.current?.rightButton.wasPressedThisFrame==true;
            float height=0;
            if (aiming)
            {
                var end=Rig.PointerPoint(Pointer,out var ray);
                SightMark=end;
                point=Game.Map.Size.Clamp(end.Ground());
                // Somebody he points at is the mark, not the ground far behind him.
                if (now.Pick.enemy is int key && SeenAt(key) is Vector2 foe)
                {
                    var (from,way)=(ray.origin.Ground(),ray.direction.Ground());
                    SightMark=ray.GetPoint(Mathf.Max(0,Vector2.Dot(foe-from,way)/way.sqrMagnitude));
                    point=Game.Map.Size.Clamp(SightMark.Ground());
                    if (fire) height=Mathf.Max(0,SightMark.y-Game.Map.CollisionFloor(point));
                }
                // The wall is the mark before the click as well, or the gun would swing to it only then.
                else if (ShotPath.Pick(Game.Map,Rig.PastRider(ray),end) is { Wall:not null } hit)
                {
                    SightMark=hit.Point;
                    point=Game.Map.Size.Clamp(hit.Point.Ground());
                    if (fire) height=Mathf.Max(0,hit.Point.y-Game.Map.CollisionFloor(point));
                }
            }
            else if (!AtControls && unit!=null)
            {
                var pose=Game.FriendlyMotion(unit,SelectedPerson,1);
                point=Game.Map.Size.Clamp(pose.Position+pose.TurretFacing);
            }
            if (WheelOrder(lastControl,Game.Ticks-controlTick,unit,now.Wheel,flying ? default : now.Drive,point,
                aiming ? now.Pick.enemy : null,fire,move,height,letGo) is not { } order) return;
            if (order.Connect)
            {
                lastControl=default;
                Rig.Halt();
                if (!rodeAlong && now.Wheel is Action.TakeWheel or Action.Back) BeginNavigation();
                if ((uint)order.Unit.Id<Game.OwnGroups.Count && Game.OwnGroups[order.Unit.Id]==order.Unit) Order(order);
            }
            else
            {
                var answer=Order(order);
                // A click to drive says why it was refused, by this computer or by the host.
                if (order.DriveToPoint)
                {
                    if (answer.Pending) answer.Reply.Resolved=DriveAnswered;
                    else DriveAnswered(answer);
                }
                if (!answer.Ok) return;
                if (!AtControls && wheelHint && Prefs.Hints.Enabled)
                {
                    wheelHint=false;
                    SavedOptions.Write("WheelHint",1);
                    SavedOptions.Save();
                    Notify("The mouse turns the view and aims the gun. Hold the button to keep firing, scroll in for the sight.");
                }
                wheelReply=answer.Reply;
                lastControl=order;
                controlTick=Game.Ticks;
            }
        }
    }

    public sealed partial class FieldView
    {
        Group turningGun;
        Vector2 localBearing;
        float localSpeed;

        // Only the drawn yaw and the traverse motor lead the host. The bore
        // at the trigger, recoil, hit, ammunition and all orders stay authoritative.
        void LocalTraverse(FieldGame owner,float dt,float fraction)
        {
            var g=owner?.LocalGun;
            if (g==null || !g.Ready || g.Disabled || g.Side!=game.Viewer)
            {
                turningGun=null;
                return;
            }
            var hull=game.Sections(g.Side)[g.Id].Leader;
            if (!hull.CanOperate || !hull.ClearsHatches(game.Ticks))
            {
                turningGun=null;
                return;
            }
            var pose=game.FriendlyMotion(g,0,fraction);
            if (turningGun!=g)
            {
                localBearing=pose.TurretFacing;
                localSpeed=hull.Turret.Speed;
                turningGun=g;
            }
            if (owner.Paused || dt<=0) return;
            var gun=g.Vehicle.Gun;
            float rate=hull.TraverseRate;
            var toward=(owner.GunAim-pose.Position).normalized;
            if (toward==default || rate<=0 || pose.Firing)
            {
                turningGun=null;
                return;
            }
            float turn=BattleMath.SignedAngle(localBearing,toward);
            localSpeed=Laws.Slew(localSpeed,turn,0,rate,rate/gun.SpinUp,dt);
            localBearing=Person.Rotate(localBearing,localSpeed*dt);
        }

        internal Motion LocalMotion(Group g,in Motion pose) => g==turningGun ? new Motion(pose,localBearing) : pose;
    }

    public sealed partial class FieldHud
    {
        // The round that is being loaded: when it is in, and how long that takes altogether.
        (Group gun,int at,int span) loading;
        float LoadedShare(Group g)
        {
            int at=Game.Sections(g.Side)[g.Id].Leader.RoundAt, left=at-Game.Ticks;
            if (loading.gun!=g || loading.at!=at) loading=(g,at,left);
            // Between two shots of a burst nobody reads a bar.
            return left<=0 || loading.span<Production.TicksPerSecond ? 1 : 1-(float)left/loading.span;
        }

        // Riding along, the orders make room for the wheel and the way back. At the wheel the row shows all that it does.
        void WheelRow(Group g)
        {
            bool driving=play.AtControls, flying=g.Stats.Helicopter, smoke=driving && !flying && g.Vehicle.SmokeBanks>0;
            int cells=driving ? flying ? 3 : smoke ? 5 : 4 : play.CanDrive ? 2 : 1;
            float first=panel.xMax+Gap, pitch=OrderPitch(cells,first,w-Edge), wide=pitch*cells;
            orderRow=new Rect(Mathf.Clamp((w-wide)*.5f,first,Mathf.Max(first,w-Edge-wide)),h-Edge-OrderTall,wide,OrderTall);
            Plate(orderRow,FieldHud.smoke,rim);
            Hitbox(orderRow,Action.Block);
            var cell=new Rect(orderRow.x,orderRow.y,pitch,orderRow.height);
            if (driving)
            {
                float loaded=LoadedShare(g);
                int rounds=VehicleAmmo(g).stock;
                OrderCell(cell,"aim",rounds==0 ? "Empty" : loaded<1 ? "Loading" : "Fire",null,rounds==0 || loaded<1 ? muted : white);
                MouseButton(cell,right:false);
                if (loaded<1) Line(cell.x+6,cell.yMax-3,cell.width-12,loaded);
                cell.x+=pitch;
                OrderCell(cell,"route","Go there",null,white);
                MouseButton(cell,right:true);
                cell.x+=pitch;
                if (!flying)
                {
                    SteerKeys(cell);
                    cell.x+=pitch;
                }
                if (smoke)
                {
                    Block(cell.x,cell.y+Gap,Hairline,cell.height-2*Gap,rim);
                    int left=SmokeLeft(g);
                    bool over=Hitbox(cell,Action.FieldPick,id:(int)FieldOp.Smoke);
                    if (over) Plate(Grow(cell,-2),smokeHot,rim);
                    FlashKey(cell,Action.FieldPick,(int)FieldOp.Smoke);
                    OrderCell(cell,"smoke","Smoke",play.Prefs.Keys.Letter(Action.FieldPick,(int)FieldOp.Smoke),left<=0 ? muted : over ? white : plain,left);
                    cell.x+=pitch;
                }
            }
            if (driving || play.CanDrive)
            {
                Block(cell.x,cell.y+Gap,driving ? Hairline : 0,cell.height-2*Gap,rim);
                bool over=Hitbox(cell,Action.TakeWheel);
                if (over) Plate(Grow(cell,-2),smokeHot,rim);
                OrderCell(cell,driving ? "back" : flying ? "aim" : "wheel",driving ? "Give back" : flying ? "Take gun" : "Drive",driving ? "Esc" : play.Prefs.Keys.Letter(Action.TakeWheel,0),over ? white : plain);
                cell.x+=pitch;
            }
            if (!driving)
            {
                bool over=Hitbox(cell,Action.Frame);
                if (over) Plate(Grow(cell,-2),smokeHot,rim);
                OrderCell(cell,"back","Leave","Esc",over ? white : plain);
            }
        }

        // Which button of the mouse does it, where the others have their letter.
        void MouseButton(Rect cell,bool right)
        {
            float wide=Tall(Letters.Small)*.8f;
            var body=new Rect(cell.x+6,cell.y+5,wide,wide*1.4f);
            Border(body,muted);
            Paint(new Rect(right ? body.center.x : body.x,body.y,wide*.5f,wide*.65f),white);
        }

        // The four keys as they lie under the hand, lit while they are held.
        void SteerKeys(Rect cell)
        {
            var drive=play.Steering;
            float step=Tall(Letters.Small);
            var middle=new Vector2(cell.center.x,cell.y+cell.height*.36f);
            Key(Action.PanUp,0,-.5f,drive.y>0);
            Key(Action.PanLeft,-1.1f,.5f,drive.x<0);
            Key(Action.PanDown,0,.5f,drive.y<0);
            Key(Action.PanRight,1.1f,.5f,drive.x>0);
            Text(Upper("Steer"),cell.center.x,cell.yMax-Tall(Letters.Small)*.9f,Letters.Small,white,align:Align.Center);
            // "Num 4" is wider than the four keys stand apart. In this cross the digit says it.
            void Key(Action action,float x,float y,bool held)
            {
                int pad=play.Prefs.Keys.Physical(action)-UnityEngine.InputSystem.Key.Numpad0;
                Text((uint)pad<10 ? Number(pad) : play.Prefs.Keys.Letter(action,0) ?? "·",middle.x+x*step,middle.y+y*step,
                    Letters.Small,held ? friendlyMark : white,align:Align.Center);
            }
        }

        // Where he points, where the gun points, how far the next round is, where the vehicle drives and where fire comes from.
        void GunSight(Group g)
        {
            var pose=Game.FriendlyMotion(g,0,play.PictureFraction);
            if (g.EnRoute && Way(g) is { Count: >0 } way && Project(way[^1].World(Game.Map.ViewedFloor(way[^1])),out var goal))
            {
                Dot(goal,21,ink,true,.5f);
                Dot(goal,18,friendlyMark,true,.5f);
                Dot(goal,5,friendlyMark,aspect:.5f);
            }
            // The barrel's mark lies as far out and as high as what he looks at, so the two meet when the gun has come round.
            var mark=play.SightMark;
            float range=Vector2.Distance(pose.Position,mark.Ground());
            var bore=pose.Position+play.View.LocalMotion(g,pose).TurretFacing*range;
            bool shown=Project(bore.World(mark.y),out var gun);
            var hull=pose.Position.World(Game.Map.ViewedFloor(pose.Position));
            if (Place(hull,out var here))
                for (int i=0;i<Group.Octants;i++)
                    if ((g.FireFrom&(1<<i))!=0 && Place(hull+Group.Bearing(i).World(0)*12,out var from))
                    {
                        var dir=(from-here).normalized;
                        var tip=here+dir*Mathf.Min(w,h)*.3f;
                        System.Span<Vector2> wings=stackalloc Vector2[3];
                        (wings[0],wings[1],wings[2])=(tip-dir*12+Vector2.Perpendicular(dir)*20,tip,tip-dir*12-Vector2.Perpendicular(dir)*20);
                        Stroke(wings,7,shadow);
                        Stroke(wings,4,enemyMark);
                    }
            if (!play.Aimed) return;
            float reach=g.Vehicle.Gun.Range;
            // Its rockets and missiles go further, but only at somebody.
            if (g.Stats.Helicopter && play.GunOnEnemy)
                foreach (var station in g.Vehicle.Secondary) reach=Mathf.Max(reach,station.Gun.Range);
            bool far=range>reach, on=shown && (gun-mouse).sqrMagnitude<64;
            if (shown && !on) { Dot(gun,11,shadow,true); Dot(gun,9,white,true); }
            var tint=far ? enemyMark : on ? white : Fade(white,.7f);
            for (int i=0;i<4;i++)
            {
                var axis=new Vector2(i==0 ? 1 : i==1 ? -1 : 0,i==2 ? 1 : i==3 ? -1 : 0);
                Stroke(mouse+axis*8,mouse+axis*17,3.5f,shadow);
                Stroke(mouse+axis*8.5f,mouse+axis*16.5f,1.5f,tint);
            }
            Dot(mouse,3,tint);
            float loaded=LoadedShare(g);
            if (loaded<1)
            {
                const int parts=32;
                System.Span<Vector2> arc=stackalloc Vector2[parts+1];
                int count=Mathf.Max(2,Mathf.CeilToInt(loaded*parts)+1);
                for (int i=0;i<count;i++)
                {
                    float turn=2*Mathf.PI*Mathf.Min(loaded,(float)i/parts);
                    arc[i]=mouse+new Vector2(Mathf.Sin(turn),-Mathf.Cos(turn))*22;
                }
                Stroke(arc[..count],2,white);
            }
            if (far) Tag(Join("Too far · ",Metres(range)),mouse+Vector2.up*34,white,Letters.Small);
        }
    }
}
