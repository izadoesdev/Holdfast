using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Soft helmet, plain dark clothes, nothing on the back: Art/crews.py.
        internal static string CrewSkin(Faction army) => Profile.National("Crew",army);

        // Up to his hips in a hatch, on his feet on an open bed, or sitting down.
        internal enum PostKind : byte { Hatch, Bed, Seat }

        // What carries a handle: the ring he turns with, the cradle that rises and falls, or the gun that recoils on it.
        internal enum Ride : byte { Ring, Cradle, Gun }

        // What one fist closes around: the middle of a bar, its direction on the thumb's side and its thickness.
        internal readonly struct Bar
        {
            internal readonly Vector3 At, Along;
            internal readonly float Radius;
            internal readonly Ride On;

            internal Bar(Vector3 at,Vector3 along,float radius,Ride on=Ride.Ring) =>
                (At,Along,Radius,On)=(at,along,radius,on);

            // Two upright grips behind a machine gun. Whoever holds them looks along -Z, so his left is +X.
            internal static (Bar,Bar) Spades(float apart,float up,float back,float radius,Ride on=Ride.Gun) =>
                (new(new(apart,up,back),Vector3.up,radius,on),new(new(-apart,up,back),Vector3.up,radius,on));

            // The rim of a wheel at ten and two. The face of the wheel leans back this far.
            internal static (Bar,Bar) Rim(Vector3 hub,float reach,float lean,float radius)
            {
                float over=.82f*reach, above=.57f*reach;
                var up=new Vector3(0,Mathf.Cos(lean),-Mathf.Sin(lean));
                return (Held(1),Held(-1));
                Bar Held(float side) => new(hub+Vector3.right*(side*over)+up*above,up*.82f-Vector3.right*(side*.57f),radius);
            }

            // The same bar from somewhere else.
            internal Bar From(Vector3 origin,in Quaternion turn) =>
                new(Turn.Rot(turn,At-origin),Turn.Rot(turn,Along),Radius,On);

            internal float Apart(in Bar to) => (At-to.At).magnitude+.05f*(Along-to.Along).magnitude;
        }

        // A man's place at a gun in the open, seen from the ring that turns it: his hips, or on a bed
        // the ground below them.
        internal sealed class CrewPost
        {
            internal readonly int Seat;
            internal readonly Grip Grip;
            internal readonly GunRig Gun;
            internal readonly Transform Cover;
            // On the right of his gun he has the wheel at his left knee.
            internal readonly bool RightHand;
            internal readonly Vector3 Place;
            // From his own axes to those of the ring. He looks along +Z, and his left is -X.
            internal readonly Quaternion Frame;
            // Where he has his shoulders with the gun level, to his right and ahead: the point the rule fires at.
            internal readonly Vector2 Shoulders;
            readonly float facing;
            // This gun among the hull's, or -1 for the main one, and whether the man here also loads the cannon.
            readonly int station;
            readonly bool loads;
            // On the bed of a pickup.
            internal readonly Tray Tray;
            // From 0, out of the enemy's sight, to 1, up at his gun, on the clock that lets him be hit. In a hatch the lid
            // takes the first part of his way up and the last part of his way down.
            internal const float Lid=.3f;
            internal float Rise { get; private set; }=1;
            // The wounded man can still be sinking when the next one reaches the gun.
            internal int Drawn;
            internal int Occupant { get; private set; }=-1;
            internal bool Manned => Occupant>=0;
            internal bool Hurt { get; private set; }
            internal bool Loading { get; private set; }
            // Nothing to aim at.
            internal bool Idle { get; private set; }

            internal PostKind Kind => Grip.Kind;

            internal CrewPost(in OpenSeat place,GunRig gun,Transform marker,in Grip grip,Transform cover)
            {
                Drawn=Seat=place.Seat;
                Grip=grip;
                Gun=gun;
                Cover=cover;
                if (Kind==PostKind.Bed) Tray=new Tray(gun,grip.Laden);
                float lift=cover ? Vector3.Dot(cover.position-marker.position,marker.up)-.19f : grip.Lift;
                Place=gun.Ring.InverseTransformPoint(marker.position+marker.up*lift);
                RightHand=Place.x<0;
                facing=Mathf.PI+grip.Turned;
                Frame=Turn.Yaw(facing);
                var from=place.GunOffset;
                Shoulders=Turn.Rot(Turn.Inv(Frame),new Vector3(from.y,0,-from.x)-Place).Ground();
                station=System.Array.IndexOf(gun.Vehicle.Secondary,gun);
                loads=gun==gun.Vehicle.Station(VehicleMount.Loader);
            }

            // Without anybody to ask, he is as he was last seen.
            internal void Observe(in Motion pose,Person hull,float now)
            {
                Occupant=hull?.CrewPresent(Seat)==true ? hull.Crew.Occupant(Seat) : -1;
                if (hull!=null)
                {
                    const int quiet=60;
                    Hurt=hull.Crew.Hurt(Drawn);
                    var target=station<0 ? hull.Target : hull.Stations?[station].Target;
                    // Under fire he shuts the lid even while he loads.
                    Loading=loads && hull.LoadsCannon((int)now) && now>=hull.ShelterCrewUntil;
                    Idle=target==null && (Gun.FiredAt<0 || now-Gun.FiredAt>quiet);
                }
                if (Manned) Rise=pose.CrewRise(Seat);
            }

            // Both hands and the eyepiece in his own axes, as the gun lies now, and his hands with the gun level.
            internal Bar Left => Seen(Grip.Hands.Left,Gun.Cradle.localRotation,Gun.Stroke);
            internal Bar Right => Seen(Grip.Hands.Right,Gun.Cradle.localRotation,Gun.Stroke);
            internal Vector3 Eyepiece => Grip.Eyepiece==default ? default :
                Turn.Rot(Turn.Inv(Frame),Gun.Cradle.localPosition+Turn.Rot(Gun.Cradle.localRotation,Grip.Eyepiece)-Place);
            internal (Bar Left,Bar Right) Level => (Seen(Grip.Hands.Left,Turn.None,0),Seen(Grip.Hands.Right,Turn.None,0));

            Bar Seen(in Bar bar,in Quaternion tilt,float stroke)
            {
                var own=Turn.Inv(Frame);
                if (bar.On==Ride.Ring) return bar.From(Place,own);
                var hinge=Gun.Cradle.localPosition+Turn.Rot(tilt,Vector3.forward*(bar.On==Ride.Gun ? stroke : 0));
                return bar.From(default,tilt).From(Place-hinge,own);
            }

            // Where he looks to aim.
            internal Vector3 Aim => Turn.Rot(Turn.Inv(Frame),Turn.Rot(Gun.Cradle.localRotation,Vector3.back));

            // Where he looks with the gun at this bearing, as a turn in the axes of the hull.
            internal float Facing(float bearing) => bearing+facing;

            // From his own axes to those of the hull, with the gun at this bearing, and back.
            internal Vector3 Aboard(Vector3 own,float bearing) =>
                Gun.Ring.localPosition+Turn.Rot(Turn.Yaw(bearing),Place+Turn.Rot(Frame,own));

            internal Vector3 Own(Vector3 aboard,float bearing) =>
                Turn.Rot(Turn.Inv(Frame),Turn.Rot(Turn.Yaw(-bearing),aboard-Gun.Ring.localPosition)-Place);
        }

        // A place on the side wall of a pickup for one of the squad. The rule holds the same seat open to fire.
        internal sealed class Berth
        {
            internal readonly int Seat;
            internal readonly Vector3 Hips,Sill;
            internal readonly float Cushion, Facing;
            // Who sits here and whether he can still hold himself up. Without anybody to ask, as last seen.
            internal Person Man { get; private set; }
            internal bool Hurt { get; private set; }
            // How much of him there is to see, and in the way of the man at the gun, how far inside the wall he has his hips, and
            // how far he has slid from the rail down to the bench.
            internal float Filled, Inside, Slid;

            internal Berth(in OpenSeat place) => (Seat,Hips,Facing)=(place.Seat,place.Perch,place.Perch.x>0 ? .5f*Mathf.PI : -.5f*Mathf.PI);
            internal Berth(Vector3 seat,Vector3 sill,bool backward) =>
                (Seat,Hips,Cushion,Facing,Sill)=(-1,seat+Vector3.up*.10f,seat.y-sill.y,backward ? 0 : Mathf.PI,sill);

            internal void Observe(Person man)
            {
                Man=man is { Aboard:true } ? man : null;
                Hurt=Man?.Health is Condition.Unable or Condition.Dead;
            }
        }

        // The bed of an HZJ79 with a gun on it (Art/hzj79.py, Art/spg9.py), from above and in the axes of the hull: what a man
        // there has to keep clear of.
        internal sealed class Tray
        {
            // The stand is a column on three legs. They end this far from it, and meet it a metre above the bed.
            static readonly Vector2[] legs={ new(0,-.77f), new(.38f,.7f), new(-.38f,.7f) };
            readonly GunRig gun;
            readonly bool laden;

            internal Tray(GunRig gun,bool laden) => (this.gun,this.laden)=(gun,laden);

            Vector2 Middle => gun.Ring.localPosition.Ground();

            // Along both walls: ammunition, a bench that is folded down, or just the wheel arches. Inner edge, front, back and top.
            (float Side,float Front,float Back,float Top) Ledge =>
                laden ? (.55f,1.1f,2.16f,.45f) :
                gun.Vehicle.BenchL && Mathf.Abs(gun.Vehicle.BenchL.localRotation.z)<.1f ? (.45f,.83f,2.62f,.25f) : (.51f,1.13f,2.07f,.19f);

            // One part of a man, moved out of whatever is in its way, if he is this wide there and fills the space between
            // these two heights over the bed. A boot can step on a ledge.
            Vector2 Clear(Vector2 at,float wide,float low,float high,bool steps=false)
            {
                var middle=Middle;
                Past(middle,middle,.06f);
                foreach (var leg in legs) Past(middle+leg*Out(high),middle+leg*Out(low),.03f);
                // The spare wheel against the cab.
                Round(new(laden ? -.37f : .36f,.65f),new(.39f,.13f));
                var (side,front,back,top)=Ledge;
                if (low<top && !steps)
                    for (int s=-1;s<2;s+=2) Round(new(s,.5f*(front+back)),new(1-side,.5f*(back-front)));
                // Whoever sits on the wall leaves no room behind him to the cab or to the tailgate. He leans out over it, so
                // his back is more in the way of boots and knees than of hips, and less so the lower he sits.
                foreach (var berth in gun.Vehicle.Berths)
                {
                    float deep=low<.4f ? .12f : .05f-.09f*berth.Slid;
                    float end=berth.Hips.z<middle.y ? .4f : 2.9f, edge=Mathf.MoveTowards(berth.Hips.z,middle.y,.2f);
                    Round(new(berth.Hips.x,.5f*(end+edge)),new(berth.Inside+deep,.5f*Mathf.Abs(end-edge)),berth.Filled);
                }
                return new(Mathf.Clamp(at.x,wide-.8f,.8f-wide),Mathf.Clamp(at.y,(laden ? .82f : .55f)+wide,2.72f-wide));

                static float Out(float height) => Mathf.Clamp01(1-(height-.04f)/1.05f);

                void Past(Vector2 a,Vector2 b,float thick)
                {
                    var from=at-Battlefield.NearestOnLine(at,a,b);
                    float far=from.magnitude;
                    if (far<wide+thick) at+=(far>.001f ? from/far : Vector2.right)*(wide+thick-far);
                }

                void Round(Vector2 centre,Vector2 half,float share=1)
                {
                    var from=at-centre;
                    float x=share*(half.x+wide)-Mathf.Abs(from.x), z=share*(half.y+wide)-Mathf.Abs(from.y);
                    if (x<=0 || z<=0) return;
                    if (x<z) at.x+=from.x<0 ? -x : x; else at.y+=from.y<0 ? -z : z;
                }
            }

            // Somebody on his feet: his hips as near to this point as there is room for them.
            internal Vector3 Stand(Vector3 at)
            {
                var hips=at.Ground();
                for (int i=0;i<3;i++) hips=Clear(hips,.19f,.5f,1.3f);
                return new(hips.x,at.y,hips.y);
            }

            // One boot that points this way, by its ankle: beside the legs of the stand, and on a ledge or off it, but never
            // on the ammunition.
            internal Vector3 Boot(Vector3 at,float way)
            {
                var (side,front,back,top)=Ledge;
                var to=at.Ground();
                var toe=Turn.Rot(Turn.Yaw(way),Vector3.forward).Ground()*.17f;
                for (int i=0;i<4;i++)
                {
                    to=Clear(to,.07f,0,.35f,true);
                    to=Clear(to+toe,.06f,0,.2f,true)-toe;
                }
                if (to.y>front-.06f && to.y<back+.06f)
                {
                    float x=Mathf.Abs(to.x);
                    bool up=x>side && !laden;
                    if (up) at.y+=top;
                    to.x=Mathf.Sign(to.x)*(up ? Mathf.Max(x,side+.055f) : Mathf.Min(x,side-.07f));
                }
                return new(to.x,at.y,to.y);
            }

            // On his knees and curled up, he is as long as this line from his hips forwards and as wide as his knees all round it,
            // but for his shoulders.
            const float Heels=.06f, Crown=.5f, Knees=.2f, Shoulders=.27f;
            internal static (Vector2 From,Vector2 To) Curled(Vector2 hips,float way)
            {
                var ahead=Turn.Rot(Turn.Yaw(way),Vector3.forward).Ground();
                return (hips+ahead*Heels,hips+ahead*Crown);
            }

            // Where he goes down on his knees, and which way: as near as he can to where he stands and looks, with the
            // least of him in the stand, the walls, the load and his mate. He tries the spot he is on and four around it.
            internal (Vector2 Hips,float Way) Shelter(Vector2 from,float facing,(Vector2 From,Vector2 To)? mate)
            {
                const float Aside=.35f;
                float least=float.MaxValue;
                (Vector2 Hips,float Way) best=default;
                for (int spot=0;spot<5;spot++)
                    for (int i=0;i<8;i++)
                        Try(spot==0 ? from : from+Turn.Rot(Turn.Yaw(spot*.5f*Mathf.PI),Vector3.forward*Aside).Ground(),Turn.Wrap(i*.25f*Mathf.PI));
                for (float fine=Mathf.PI/8;fine>.1f;fine*=.5f)
                {
                    var near=best;
                    Try(near.Hips,near.Way-facing-fine);
                    Try(near.Hips,near.Way-facing+fine);
                }
                return best;

                void Try(Vector2 hips,float turned)
                {
                    float way=facing+turned, tight=1;
                    var ahead=Turn.Rot(Turn.Yaw(way),Vector3.forward).Ground();
                    for (int round=0;round<8 && tight>1e-6f;round++)
                    {
                        tight=0;
                        for (int part=0;part<5;part++)
                        {
                            float wide=part==3 ? Shoulders : Knees;
                            var at=hips+ahead*Mathf.Lerp(Heels,Crown,.25f*part);
                            var to=Clear(at,wide,part>2 ? .25f : 0,.76f);
                            if (mate is { } other)
                            {
                                var apart=to-Battlefield.NearestOnLine(to,other.From,other.To);
                                float far=apart.magnitude;
                                if (far<wide+Knees && far>.001f) to+=apart*((wide+Knees)/far-1);
                            }
                            hips+=(round<2 ? 1 : .6f)*(to-at);
                            tight+=(to-at).sqrMagnitude;
                        }
                    }
                    tight+=.03f*(hips-from).sqrMagnitude+.003f*turned*turned;
                    if (tight<least) (least,best)=(tight,(hips,way));
                }
            }
        }

        // Everything that makes a man at a gun take a new pose, in his own axes.
        internal struct Service
        {
            public Bar Left,Right;
            public Vector3 Eyepiece;
            // Round and up, into the gun, down behind the sights, on his knees or bowed, and out of sight.
            public float Look,Nod,Lean,Aims,Low,Down;
            // On a bed: where his hips and boots are, how far each boot still points past the gun, and where he goes down
            // on his knees and how far he turns for that.
            public Vector3 Hips,LeftBoot,RightBoot,Knees;
            public Vector2 Toes;
            public float Aside;

            public readonly float Apart(in Service to) => Left.Apart(to.Left)+Right.Apart(to.Right)+
                .2f*(Mathf.Abs(Look-to.Look)+Mathf.Abs(Nod-to.Nod))+.5f*Mathf.Abs(Lean-to.Lean)+.3f*Mathf.Abs(Aims-to.Aims)+
                Mathf.Abs(Low-to.Low)+Mathf.Abs(Down-to.Down)+(LeftBoot-to.LeftBoot).magnitude+(RightBoot-to.RightBoot).magnitude;
        }

        // He hangs on the ring of his gun, so a turning turret and a rocking hull carry him along.
        // Only what he does himself costs a new pose.
        internal sealed class Crewman
        {
            // Hurt, he sinks into his hatch in a moment. On an open bed he falls over his gun.
            const float Sinks=.7f, Collapse=2.6f, LidOpen=104, LidRate=400, Pace=.32f, Patience=.21f;
            readonly CrewPost post;
            public readonly Figure Figure;
            readonly int homeKey;
            public int Seat => post.Seat;
            public Figure AtPost => post.Occupant==post.Drawn ? Figure : null;
            float hurt=1, low, lid, lean, aims, step;
            Vector2 boots;
            bool rightBoot, sheltered;
            (Vector2 Hips,float Way) floor;
            Service shown;

            public Crewman(CrewPost post,Figure figure)
            {
                (this.post,Figure,homeKey)=(post,figure,figure.Person.Key);
                Fit();
            }

            void Fit()
            {
                var (left,right)=post.Level;
                Take(Figure,left,right,post.Kind,post.Grip.Bench,post.RightHand,post.Shoulders);
            }

            // The rig belongs to the post. The face, uniform and reach belong to the man.
            static int Key(Figure hull,int man)
            {
                if (man==0) return NextCrewKey(hull.Cab.Length!=0 ? hull.Vehicle.Spec.Build.Length : hull.Crew[^1].homeKey);
                int below=man;
                foreach (var member in hull.Crew)
                {
                    if (member.Seat==man) return member.homeKey;
                    if (member.Seat<man) below--;
                }
                // Continue the same roll call for men normally below deck.
                int key=hull.Crew[^1].homeKey;
                while (below-- > 0) key=NextCrewKey(key);
                return key;
            }

            // In the open there is nothing to sink into: what is left of him fades where he fell.
            public float Presence => post.Kind==PostKind.Hatch ? 1 : Mathf.InverseLerp(1,.8f,hurt);

            float Bearing
            {
                get
                {
                    var ring=post.Gun.Ring.localRotation;
                    return 2*Mathf.Atan2(ring.y,ring.w);
                }
            }

            // The floor he takes up on a bed, in the axes of the hull.
            (Vector2 From,Vector2 To) Floor => sheltered ? Tray.Curled(floor.Hips,floor.Way) : (floor.Hips,floor.Hips);

            // Whether any of him can be seen after this frame.
            public bool Move(Figure hull,float now,float dt,bool fresh)
            {
                if (post.Manned && post.Drawn!=post.Occupant && (fresh || !post.Hurt || hurt>=1))
                {
                    post.Drawn=post.Occupant;
                    Outfit(Figure,Key(hull,post.Drawn),default);
                    Fit();
                    shown=default;
                    sheltered=false;
                    fresh=true;
                }
                bool hatch=post.Kind==PostKind.Hatch, gone=AtPost==null;
                // A healthy man leaving for another station does not fall over his old gun.
                if (gone && !post.Hurt) hurt=1;
                if (!gone && hurt>=1) fresh=true;
                low=1-(hatch ? Mathf.InverseLerp(CrewPost.Lid,1,post.Rise) : post.Rise);
                float freed=dt;
                if (post.Cover)
                {
                    // It shuts behind him. For a man who only loads the cannon it stays as it is.
                    float open=gone ? fresh || hurt>.6f ? 0 : 1 :
                        post.Loading && (fresh || lid>0) ? 1 : Mathf.Min(1,post.Rise/CrewPost.Lid);
                    lid=fresh ? open*LidOpen : Mathf.MoveTowards(lid,open*LidOpen,LidRate*dt);
                    post.Cover.localRotation=Turn.About(Vector3.right,lid*Mathf.Deg2Rad);
                    if (lid<.8f*LidOpen) freed=0;
                }
                float rate=1/(hatch ? Sinks : Collapse);
                hurt=fresh ? gone ? 1 : 0 : gone ? Mathf.Min(1,hurt+dt*rate) : Mathf.Max(0,hurt-freed*rate);
                aims=Toward(aims,!post.Idle,.6f);
                bool fires=post.Gun.FiredAt>=0 && now-post.Gun.FiredAt<.45f/Skirmish.Step;
                lean=Toward(lean,fires,fires ? .14f : .5f);
                if (post.Kind==PostKind.Bed) Walk(Bearing,dt,fresh);
                bool there=hurt<1 && !(hatch && low==1);
                if (there) Figure.Act.Watch(now*Skirmish.Step,fresh ? 0 : dt,post.Idle ? default : post.Aim);
                return there;

                float Toward(float at,bool on,float seconds) =>
                    fresh ? on ? 1 : 0 : Mathf.MoveTowards(at,on ? 1 : 0,dt/seconds);
            }

            // His boots stay where they stand on the bed. Once the gun has come round far enough
            // he goes after it, one foot at a time.
            void Walk(float ring,float dt,bool fresh)
            {
                if (fresh) (boots,step)=(new Vector2(ring,ring),0);
                float left=Mathf.Abs(Turn.Wrap(ring-boots.x)), right=Mathf.Abs(Turn.Wrap(ring-boots.y)), most=Mathf.Max(left,right);
                if (step==0)
                {
                    if (most<Patience || low+hurt>0) return;
                    rightBoot=right>left;
                }
                step+=dt/Mathf.Lerp(Pace,.5f*Pace,1.5f*most-.5f);
                if (step<1) return;
                step=0;
                if (rightBoot) boots.y=ring; else boots.x=ring;
            }

            // Where a boot is on its way from the last foothold to the next one, and where it points.
            Vector3 Boot(Vector3 rest,float then,float bearing,bool swings,out float toe)
            {
                float way=swings ? Mathf.SmoothStep(0,1,step) : 0;
                toe=Turn.Wrap(then-bearing)*(1-way);
                var at=Foothold(then);
                if (way>0) at=Vector3.Lerp(at,Foothold(bearing),way)+Vector3.up*(.09f*Mathf.Sin(step*Mathf.PI));
                return post.Own(at,bearing);

                Vector3 Foothold(float facing)
                {
                    var hips=post.Aboard(Figure.Act.StandsAt,facing);
                    return post.Tray.Boot(post.Aboard(rest,facing)+post.Tray.Stand(hips)-hips,post.Facing(facing));
                }
            }

            public void Pose(float tolerance,Crewman mate)
            {
                var act=Figure.Act;
                bool hatch=post.Kind==PostKind.Hatch;
                var now=new Service {
                    Left=post.Left, Right=post.Right, Eyepiece=post.Eyepiece, Look=act.Look, Nod=act.Nod,
                    Lean=lean, Aims=aims, Low=hatch ? 0 : low, Down=hatch ? Mathf.Max(hurt,low) : hurt
                };
                if (post.Kind==PostKind.Bed)
                {
                    float bearing=Bearing, ahead=post.Facing(bearing);
                    now.LeftBoot=Boot(act.LeftBoot,boots.x,bearing,!rightBoot,out now.Toes.x);
                    now.RightBoot=Boot(act.RightBoot,boots.y,bearing,rightBoot,out now.Toes.y);
                    // His hips follow his boots a little more than half way.
                    var over=.5f*(now.LeftBoot+now.RightBoot-act.LeftBoot-act.RightBoot);
                    var hips=post.Tray.Stand(post.Aboard(act.StandsAt+new Vector3(.6f*over.x,0,.6f*over.z),bearing));
                    now.Hips=post.Own(hips,bearing);
                    if (low==0) (sheltered,floor)=(false,(hips.Ground(),0));
                    else if (!sheltered) (floor,sheltered)=(post.Tray.Shelter(hips.Ground(),ahead,mate?.Floor),true);
                    now.Knees=post.Own(new Vector3(floor.Hips.x,hips.y,floor.Hips.y),bearing);
                    now.Aside=Turn.Wrap(floor.Way-ahead);
                }
                if (now.Apart(shown)<tolerance) return;
                shown=now;
                post.Gun.Ring.GetPositionAndRotation(out var at,out var turn);
                act.Serve(now,post.Kind,at+Turn.Rot(turn,post.Place),Turn.Mul(turn,post.Frame));
            }

            // The solver that stands any soldier to a weapon gives him his build and his hands. Sitting
            // or in a hatch, its ground is a leg's length below his hips.
            public static Performer Take(Figure man,in Bar left,in Bar right,PostKind kind,float bench,bool rightHand=false,
                Vector2 shoulders=default)
            {
                float legs=kind==PostKind.Bed ? 0 : .94f*man.Stature;
                StandSoldier(man,Vector3.zero,Turn.None,Vector3.forward,0,
                    .5f*(left.At+right.At)+Vector3.up*legs,.5f*(left.At-right.At).magnitude);
                man.Act.TakePost(left,right,kind,bench,rightHand,shoulders);
                return man.Act;
            }
        }

        internal sealed partial class Performer
        {
            // The middle of the hand between the roots of the fingers, from the wrist.
            const float Knuckles=.088f;
            // How far a man in a hatch can move forwards or back from the middle.
            const float Hatchway=.13f;
            Vector3[] postAt;
            Quaternion[] postTurn;
            // From his hands to his shoulders, with the gun level.
            Vector3 armsLength;
            // On a bed, straight behind his gun: the bed below his hips, and his boots.
            public Vector3 StandsAt { get; private set; }
            public Vector3 LeftBoot { get; private set; }
            public Vector3 RightBoot { get; private set; }
            public float Look => look;
            public float Nod => nod;

            // With nothing to aim at he has his own ground to watch, like any other man.
            public void Watch(float clock,float dt,Vector3 aim) => Gaze(new Cue { Clock=clock, Aim=aim },dt,0);

            // How far his shoulders still are from where they belong when his hands are here.
            Vector3 Behind(Vector3 hands) => hands+armsLength-.5f*(at[Takes.ArmL]+at[Takes.ArmR]);

            // Every pose at the gun starts from this one again.
            public void TakePost(in Bar left,in Bar right,PostKind kind,float bench,bool rightHand,Vector2 shoulders)
            {
                yaw=Mathf.PI;
                narrow=kind==PostKind.Seat;
                // Well above the grips, or his wrists and elbows suffer.
                var hands=.5f*(left.At+right.At);
                armsLength=new Vector3(shoulders.x-hands.x,.15f*stature,shoulders.y-hands.z);
                if (kind!=PostKind.Bed) Shift(-at[Hips]);
                // Square to the gun and upright: behind a rifle the left shoulder leads, and he leans into it.
                Shrug(true);
                var across=at[Takes.ArmR]-at[Takes.ArmL];
                Lean(Hips,Turn.Yaw(.9f*Mathf.Atan2(across.z,across.x)));
                if (kind==PostKind.Seat) Sit(bench,rightHand);
                else
                {
                    var trunk=.5f*(at[Takes.ArmL]+at[Takes.ArmR])-at[Spine];
                    Lean(Spine,Turn.Blend(Turn.None,Turn.Between(trunk.normalized,Vector3.up),.85f));
                    TurnHead(Raise(default,0,0));
                    var by=Behind(hands);
                    // As near as the hatch lets him. On a bed he can stand where he likes.
                    Shift(kind==PostKind.Hatch ?
                        new Vector3(Mathf.Clamp(by.x,-.05f,.05f),Mathf.Clamp(by.y,-.15f,.2f),Mathf.Clamp(by.z,-Hatchway,Hatchway)) :
                        new Vector3(by.x,0,by.z));
                    StandsAt=new Vector3(at[Hips].x,0,at[Hips].z);
                    LeftBoot=StandsAt+new Vector3(-.17f,Takes.Ankle,.05f)*stature;
                    RightBoot=StandsAt+new Vector3(.17f,Takes.Ankle,-.15f)*stature;
                }
                root=new Vector3(at[Hips].x,kind==PostKind.Bed ? 0 : at[Hips].y-.94f*stature,at[Hips].z);
                postAt=(Vector3[])at.Clone();
                postTurn=(Quaternion[])turn.Clone();
                TakeBar(Takes.HandL,left);
                TakeBar(Takes.HandR,right);
            }

            // His shoulders as men have them in the takes, both sides alike: at ease with hanging arms, or higher and further
            // forward with the arms raised before the chest. In a rifleman's stance one leads, with one man further than another.
            void Shrug(bool raised)
            {
                for (int side=1;side>-2;side-=2)
                {
                    int bone=side>0 ? Takes.ClavicleL : Takes.ClavicleR;
                    var rest=raised ? new Quaternion(-.507f,-.466f*side,-.37f*side,.624f) : new(-.586f,-.463f*side,-.437f*side,.501f);
                    turn[bone]=Turn.Mul(turn[Chest],rest);
                    at[bone+1]=at[bone]+Turn.Rot(turn[bone],Takes.Offsets[bone+1])*stature;
                }
            }

            // Fingers round a bar. The thicker it is, the wider they stay open. They close about it the way it lies in the palm.
            void Close(int hand,float radius)
            {
                bool isLeft=hand==Takes.HandL;
                ref var hold=ref isLeft ? ref leftClutch : ref rightClutch;
                var bar=InPalm(hold.Closed=hold.Lies);
                float roots=Mathf.Clamp(.56f-60*(radius-.026f),.1f,.56f), tips=Mathf.Clamp(1.43f-61*(radius-.01f),.1f,1.43f);
                for (int i=0;i<4;i++)
                    if (fingers[isLeft ? i : 5+i] is var joint && joint)
                        joint.localRotation=Turn.About(bar,(isLeft ? 1 : -1)*(i%2==0 ? roots : tips));
            }

            // How one arm holds its bar: how far the bar slants across the palm as he took hold of it, as it lies there now and
            // as his fingers are closed round it, where that puts his wrist, and to which side of the line from his shoulder
            // the elbow hangs.
            internal struct Clutch
            {
                public Vector3 Wrist,Elbow;
                public float Slant,Lies,Closed;
            }
            Clutch leftClutch,rightClutch;

            // A bar in the axes of the hand around it: back of the hand, fingers, thumb.
            static Vector3 InPalm(float slant) => new(0,Mathf.Sin(slant),Mathf.Cos(slant));

            // Where one hand is and how it is turned, and to which side of his arm the elbow goes.
            struct Pull
            {
                public Vector3 Wrist,Elbow;
                public Quaternion Glove;

                public static Pull Blend(in Pull a,in Pull b,float t) => new() {
                    Wrist=Vector3.Lerp(a.Wrist,b.Wrist,t), Elbow=Vector3.Lerp(a.Elbow,b.Elbow,t), Glove=Turn.Blend(a.Glove,b.Glove,t)
                };
            }

            // A hand that holds nothing, by where its fingers and its thumb point.
            static Pull Free(Vector3 wrist,Vector3 fingers,Vector3 thumb,Vector3 elbow)
            {
                fingers=fingers.normalized;
                thumb=Vector3.ProjectOnPlane(thumb,fingers).normalized;
                return new() { Wrist=wrist, Elbow=elbow, Glove=Turn.Basis(Vector3.Cross(fingers,thumb),fingers,thumb) };
            }

            // docs/FORMULAS.md, "How a gunner's arms hang from his grips". A fist at rest is bent back and a little to the side
            // of the small finger (O'Driscoll 1992). Of a bar that stands badly the wrist takes this share and the palm the rest
            // (Drury, Begbie, Ulate and Deeb 1985).
            const float BentBack=35*Mathf.Deg2Rad, BentAside=7*Mathf.Deg2Rad, WristShare=.32f;
            // As far as a wrist goes in daily work, towards the thumb and towards the small finger (Ryu et al. 1991).
            const float ToThumb=-17*Mathf.Deg2Rad, ToSmallFinger=40*Mathf.Deg2Rad;
            // The most a handle slanted across a palm at the worst angles they measured (Drury and Deeb 1986).
            const float Oblique=35*Mathf.Deg2Rad;
            const float Vest=.265f;
            // How far out a seat leaves room for an elbow, before the door or the next man, m.
            const float ElbowRoom=.25f;
            bool narrow;

            // He takes hold with the gun level.
            void TakeBar(int hand,in Bar bar)
            {
                ref var hold=ref hand==Takes.HandL ? ref leftClutch : ref rightClutch;
                hold=new() { Wrist=bar.At-(bar.At-at[hand-2]).normalized*(Knuckles*stature), Elbow=new(hand==Takes.HandL ? -.3f : .3f,-1,-.3f) };
                Settle(hand,bar,ref hold,16,true);
                Close(hand,bar.Radius);
            }

            Pull Clasp(int hand,in Bar bar)
            {
                ref var hold=ref hand==Takes.HandL ? ref leftClutch : ref rightClutch;
                var glove=Settle(hand,bar,ref hold,4,false);
                if (Mathf.Abs(hold.Lies-hold.Closed)>.03f) Close(hand,bar.Radius);
                return new() { Wrist=hold.Wrist, Glove=glove, Elbow=hold.Elbow };
            }

            // His elbow sinks as low as his grip, his forearm and his vest let it.
            Quaternion Settle(int hand,in Bar bar,ref Clutch hold,int steps,bool grasps)
            {
                // Once he holds on he swings his elbow round, and never throws it: about 4 cm from one pose to the next.
                float stride=grasps ? .4f : .05f;
                for (;steps>0;steps--)
                {
                    float before=Lift(hand,bar,ref hold,-Probe,grasps,out _), after=Lift(hand,bar,ref hold,Probe,grasps,out _);
                    float swing=ElbowStep(before,Lift(hand,bar,ref hold,0,grasps,out var held),after,stride);
                    hold.Elbow=Turn.Rot(Turn.About((hold.Wrist-at[hand-2]).normalized,swing),hold.Elbow);
                    hold.Wrist=Wrist(hand,bar,held);
                }
                Lift(hand,bar,ref hold,0,grasps,out var glove);
                hold.Wrist=Wrist(hand,bar,glove);
                return glove;
            }

            Vector3 Wrist(int hand,in Bar bar,in Quaternion glove) =>
                bar.At-Turn.Rot(glove,new Vector3((hand==Takes.HandL ? -1 : 1)*(bar.Radius-.001f),Knuckles*stature,0));

            // The work it takes to hold his elbow there, swung this far round, in joules.
            float Lift(int hand,in Bar bar,ref Clutch hold,float swing,bool grasps,out Quaternion glove)
            {
                float upper=Takes.UpperArm*stature, fore=Takes.Forearm*stature;
                var arm=hold.Wrist-at[hand-2];
                float reach=Mathf.Clamp(arm.magnitude,upper-fore+.01f,.999f*(upper+fore));
                var line=arm.normalized;
                hold.Elbow=Vector3.ProjectOnPlane(hold.Elbow,line).normalized;
                float along=(reach*reach+upper*upper-fore*fore)/(2*reach);
                var above=line*along+Turn.Rot(Turn.About(line,swing),hold.Elbow)*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
                var below=(line*reach-above).normalized;
                glove=Fist(hand,bar,below,ref hold,grasps,out float beyond);
                float twist=Wind(Vector3.Cross(above,below).normalized,below,glove);
                var elbow=at[hand-2]+above;
                float inside=Mathf.Max(0,Vest*stature-(elbow-at[Chest]).Ground().magnitude);
                float outside=narrow ? Mathf.Max(0,Mathf.Abs(elbow.x-at[Chest].x)-ElbowRoom*stature) : 0;
                return ElbowWork(above.y,twist,inside,outside,beyond);
            }

            // The hand at the end of this forearm. When the gun turns he keeps his hold and bends his wrist. Where that stops,
            // the bar slips round in his palm.
            static Quaternion Fist(int hand,in Bar bar,Vector3 fore,ref Clutch hold,bool grasps,out float beyond)
            {
                float flat=Mathf.Cos(BentBack), lies=Mathf.Clamp(Vector3.Dot(fore,bar.Along),-1,1);
                if (grasps) hold.Slant=Slant(BentAside+WristShare*(Mathf.Asin(lies)-BentAside));
                float aside=Mathf.Clamp(Angle(Mathf.Cos(hold.Slant),flat*Mathf.Sin(hold.Slant),lies),ToThumb,ToSmallFinger);
                hold.Lies=Slant(aside);
                // A forearm nearly in line with the bar is more than palm and wrist can make up between them.
                float most=Mathf.Sin(aside)*Mathf.Cos(hold.Lies)+Mathf.Cos(aside)*flat*Mathf.Sin(hold.Lies);
                beyond=Mathf.Asin(lies)-Mathf.Asin(Mathf.Clamp(most,-1,1));
                float back=hand==Takes.HandL ? -Mathf.Sin(BentBack) : Mathf.Sin(BentBack);
                var own=new Vector3(back*Mathf.Cos(aside),flat*Mathf.Cos(aside),Mathf.Sin(aside));
                return Turn.Mul(Across(fore,bar.Along),Turn.Inv(Across(own,InPalm(hold.Lies))));
                float Slant(float wrist) => Mathf.Clamp(Angle(Mathf.Cos(wrist)*flat,Mathf.Sin(wrist),lies),-Oblique,Oblique);
                static Quaternion Across(Vector3 fore,Vector3 bar)
                {
                    var x=Vector3.Cross(fore,bar).normalized;
                    return Turn.Basis(x,Vector3.Cross(bar,x),bar);
                }
                // a sin x + b cos x = c
                static float Angle(float a,float b,float c) => Mathf.Asin(Mathf.Clamp(c/Mathf.Sqrt(a*a+b*b),-1,1))-Mathf.Atan2(b,a);
            }

            public void Serve(in Service s,PostKind kind,Vector3 origin,in Quaternion basis)
            {
                System.Array.Copy(postAt,at,Takes.Bones);
                System.Array.Copy(postTurn,turn,Takes.Bones);
                bool hatch=kind==PostKind.Hatch, bed=kind==PostKind.Bed;
                float falls=hatch ? 0 : Mathf.SmoothStep(0,1,s.Down*4), sinks=hatch ? Mathf.SmoothStep(0,1,s.Down) : 0;
                float ducks=Mathf.SmoothStep(0,1,s.Low)*(1-falls), stands=(1-falls)*(1-sinks)*(1-ducks), tilt=0;
                float sights=s.Eyepiece==default ? 0 : Mathf.SmoothStep(0,1,s.Aims)*stands;
                var hands=.5f*(s.Left.At+s.Right.At);
                if (kind!=PostKind.Seat)
                {
                    // A gun that points up brings its grips down to him, and he bends his knees behind it.
                    var follow=s.Eyepiece==default ? Behind(hands) : default;
                    var by=new Vector3(0,Mathf.Clamp(.8f*follow.y,-.2f,hatch ? .06f : 0)-.26f*falls-.93f*sinks,
                        Mathf.Clamp(.6f*follow.z,-.08f,.1f)+.03f*s.Lean+.1f*falls);
                    if (hatch) by.z=Mathf.Clamp(at[Hips].z+by.z,-Hatchway,Hatchway)-at[Hips].z;
                    if (bed) by+=s.Hips-StandsAt;
                    Shift(by);
                    // What is still missing between his arms and the grips he makes up with his back. Off his sight
                    // he straightens up, clear of the eyepiece.
                    tilt=s.Eyepiece==default ? Mathf.Clamp(Behind(hands).z/(.45f*stature),-.2f,.35f)*stands : -.2f*(stands-sights);
                }
                // Under fire on an open bed he goes down on his knees and curls up where the stand of the gun leaves
                // him room. In a seat he bows behind the ammunition.
                bool kneels=bed && ducks>0;
                Bow(tilt+.1f*s.Lean+.9f*falls+.2f*sinks+(kneels ? 1.4f : .85f)*ducks,kneels ? .33f : .2f,.4f,.3f);
                if (kneels)
                {
                    var aside=Turn.Yaw(s.Aside*ducks);
                    Shift((s.Knees+Vector3.up*(.31f*stature)-at[Hips])*ducks);
                    Lean(Hips,aside);
                    // His knees come together below his chest.
                    var thigh=Turn.Limb(Turn.Rot(aside,Vector3.left),Vector3.down);
                    turn[Takes.LegL]=Turn.Blend(Turn.Mul(aside,turn[Takes.LegL]),thigh,ducks);
                    turn[Takes.LegR]=Turn.Blend(Turn.Mul(aside,turn[Takes.LegR]),thigh,ducks);
                }
                TurnHead(Raise(s,falls,ducks));
                float tiptoe=0;
                for (int i=0;i<2 && sights>0;i++)
                {
                    // He brings his eye to the sight with his back, and stands as tall as he can, if need be on his toes.
                    if (bed)
                    {
                        float legs=.96f*stature, up=Mathf.Min((s.Eyepiece.y-AimingEye.y)*sights,legs+.05f-at[Hips].y);
                        Shift(Vector3.up*up);
                        tiptoe=Mathf.Max(0,at[Hips].y-legs);
                    }
                    var from=AimingEye-at[Spine];
                    Lean(Spine,Turn.Blend(Turn.None,Turn.Between(from.normalized,(s.Eyepiece-at[Spine]).normalized),sights));
                    TurnHead(Raise(s,falls,ducks));
                }
                if (bed)
                {
                    // On the way down his feet go round with him.
                    var back=Turn.Rot(Turn.Yaw(s.Aside),Vector3.back);
                    float knee=s.Knees.y+.07f*stature;
                    var lift=Vector3.up*(.1f*Mathf.Sin(ducks*Mathf.PI));
                    Plant(Down(s.LeftBoot,Takes.LegL),Down(s.RightBoot,Takes.LegR),Vector2.Lerp(s.Toes,Vector2.one*s.Aside,ducks),
                        Mathf.Lerp(tiptoe/(Takes.Front*stature),1.05f,ducks));

                    // His knees rest on the bed, and his shins lie flat behind them with the heels up.
                    Vector3 Down(Vector3 boot,int hip)
                    {
                        if (ducks==0) return boot;
                        float thigh=Takes.Thigh*stature, fall=Mathf.Min(at[hip].y-knee,.99f*thigh);
                        var ankle=at[hip]+back*(.52f*stature-Mathf.Sqrt(thigh*thigh-fall*fall));
                        ankle.y=knee+(Takes.Ankle-.07f)*stature;
                        return Vector3.Lerp(boot,ankle,ducks)+lift;
                    }
                }
                // Hit, he lets go. Going below, he takes his hands in first. On his knees he puts them on his helmet.
                float off=hatch ? Mathf.Clamp01(3*s.Down) : falls, covers=bed ? ducks : 0;
                Take(Takes.HandL,s.Left,-1);
                Take(Takes.HandR,s.Right,1);
                Write(origin,basis);

                void Take(int hand,in Bar bar,float side)
                {
                    var arm=off==1 || covers==1 ? default : Clasp(hand,bar);
                    if (covers>0) arm=Pull.Blend(arm,Covering(hand,side),covers);
                    if (off>0) arm=Pull.Blend(arm,hatch ?
                        Free(at[Chest]+new Vector3(side*.11f,-.03f,.24f)*stature,new Vector3(-side*.5f,.55f,.65f),Vector3.up,new Vector3(side*.5f,-1,-.2f)) :
                        Free(at[hand-2]+new Vector3(0,-.5f,.12f)*stature,new Vector3(0,-1,.15f),Vector3.forward,new Vector3(side*.6f,0,-1)),off);
                    Reach(hand-3,arm.Wrist,arm.Glove,0,Turn.Rot(Turn.Inv(turn[Chest]),arm.Elbow),0);
                }
            }

            // One hand on his helmet, and his elbow this far out.
            Pull Covering(int hand,float side,float elbow=.08f) => Free(at[Head]+Turn.Rot(turn[Head],new Vector3(-side*.165f,.05f,-.02f))*stature,
                Turn.Rot(turn[Head],new Vector3(side*.45f,.75f,.48f)),Turn.Rot(turn[Head],new Vector3(0,-.54f,.84f)),new Vector3(side*elbow,-1,.15f));

            // Where his eyes go: along the barrel, over the ground he watches, or down into his arms.
            Quaternion Raise(in Service s,float falls,float ducks) =>
                Turn.Blend(Turn.Mul(Turn.Yaw(Mathf.PI+Mathf.Clamp(s.Look,-1.15f,1.15f)),Turn.About(Vector3.right,s.Nod-.08f)),
                    Turn.Mul(turn[Chest],Turn.About(Vector3.right,-.5f)),Mathf.Max(falls,ducks));

            void TurnHead(in Quaternion head)
            {
                turn[Head]=head;
                turn[Neck]=Turn.Blend(turn[Chest],head,.5f);
                at[Head]=at[Neck]+Turn.Rot(turn[Neck],Takes.Offsets[Head])*stature;
            }

            Vector3 AimingEye => at[Head]+Turn.Rot(turn[Head],Eye)*stature;

            // Toes a little apart, and past the gun by as much as he has not yet turned after it. The balls of
            // his feet stay where they are when his heels come up.
            void Plant(Vector3 leftBoot,Vector3 rightBoot,Vector2 toes,float heels)
            {
                Boot(Takes.LegL,leftBoot,Mathf.PI-.2f+toes.x);
                Boot(Takes.LegR,rightBoot,Mathf.PI+.2f+toes.y);

                void Boot(int hip,Vector3 ankle,float way)
                {
                    var flat=Turn.Yaw(way);
                    var sole=Turn.Mul(flat,Turn.About(Vector3.right,-heels));
                    var ball=new Vector3(0,Takes.Ball-Takes.Ankle,-Takes.Front)*stature;
                    Leg(hip,new Foot { Planted=true, Ankle=ankle+Turn.Rot(flat,ball)-Turn.Rot(sole,ball), Sole=sole, Bend=heels });
                }
            }
        }

        // Everything that makes a man on the side wall take a new pose: round and up, down behind his knees, fallen, holding on,
        // and swayed to his right and outwards by the truck.
        internal struct Perch
        {
            public float Look,Nod,Low,Down,Held;
            public Vector2 Sway;
            // The top of the rail from his hips, and where his weapon comes to lie when he drops it, and which way it points.
            public Vector3 Rail,Lies,Points;
            public float Door;

            public readonly float Apart(in Perch to) => .2f*(Mathf.Abs(Look-to.Look)+Mathf.Abs(Nod-to.Nod))+
                Mathf.Abs(Low-to.Low)+Mathf.Abs(Down-to.Down)+.5f*Mathf.Abs(Held-to.Held)+.75f*(Sway-to.Sway).magnitude;
        }

        // One of the squad on the bed of a pickup. He sits on the side wall with his legs over the outside and his weapon
        // in his hands, so the man at the gun can go round behind him.
        internal sealed class Rider
        {
            // He comes up over the tailgate. When he is hit he falls off the wall onto the bench behind it, with his knees over
            // the rail, and stays there until the others carry him off.
            const float Climbs=.3f, Collapse=1.1f;
            // How far below his seat on the rail the bench is, and the rail below his hips there.
            const float Down=.15f, Top=.09f;
            // Without a hand he tips once a push reaches this share of his weight: half the breadth of his seat over the height
            // of what it carries. Along the truck the seat reaches from thigh to thigh, across it no further than the rail.
            const float Height=.38f, Thighs=.098f, Rail=.043f;
            static readonly Vector2 seat=new(Thighs/Height,Rail/Height);
            // A seated body swings .7 times a second (Fairley and Griffin 1990), so it hangs about as far over as a plumb line.
            const float Swing=2*Mathf.PI*.7f, Damping=.4f;
            // How long his hand takes to the rail.
            const float Grabs=.4f;
            public readonly Figure Figure;
            readonly Vector3 hips;
            readonly Quaternion frame;
            Perch shown=new() { Low=-1 };
            readonly int place,way;
            readonly float cushion;
            readonly Transform deck;
            float progress;
            Vector3 perch;
            Quaternion bearing;
            // How far inside the rail he has his hips, so that his weight is over it: up there, and ducked on the bench. Hit, he
            // falls from there to where something holds him, and his weight stays between bench and rail.
            readonly float sits, ducks;
            readonly Slump slump;
            float here, down, held, calm=float.MaxValue;
            Vector3 sway, swing;

            // The six never sit alike: one with his muzzle up, the next holding on to the rail, the third over his knees.
            public Rider(Figure figure,Berth[] berths,int place)
            {
                (Figure,this.place,hips,way)=(figure,place,berths[place].Hips,(place+place/3)%3);
                frame=Turn.Yaw(berths[place].Facing);
                cushion=berths[place].Cushion;
                if (cushion>0)
                {
                    deck=figure.Body.parent;
                    perch=hips;
                    bearing=frame;
                }
                slump=Slump.At(place);
                StandSoldier(figure,Vector3.zero,Turn.None,Vector3.forward,0,new Vector3(0,1.2f,.35f),.1f);
                figure.Act.Mount();
                // A seat supports the pelvis. Only a rider balancing on a rail shifts under his centre of mass.
                if (cushion>0) return;
                sits=Balance(0);
                ducks=Balance(1);

                float Balance(float low)
                {
                    figure.Act.Ride(new Perch { Low=low },way,slump,Vector3.zero,Turn.None);
                    return figure.Act.Weight.z;
                }
            }

            public float Presence => here;

            // Only the simulation knows who has a landing place on each line. Those
            // behind the first pair have the preceding man's spacing to reach the sill.
            public void Approach(Skirmish game,Berth berth,float tick,float dt,bool fresh)
            {
                var squad=berth.Man.Team;
                var aircraft=squad.Riding;
                float target=0;
                if (aircraft!=null && aircraft.Leader.HasRopers)
                {
                    for (int line=1;line<=2;line++)
                    {
                        if (game.NextOnRope(squad,aircraft,line)!=berth.Man) continue;
                        int last=-1;
                        foreach (var mate in aircraft.Leader.Bench)
                            if (mate?.Descent is { } slide && slide.Line==line) last=Mathf.Max(last,slide.Start);
                        if (last<0) continue;
                        target=(line==1 ? 1 : -1)*Mathf.Clamp01((tick-last)/Production.TicksPerSecond);
                        break;
                    }
                }
                // A hit or a cancelled drop can change the order at the door.
                progress=fresh ? target : Mathf.MoveTowards(progress,target,dt);
                if (progress==shown.Door) return;
                MoveToDoor(berth.Sill,Mathf.Sign(progress),Mathf.Abs(progress));
            }

            void MoveToDoor(Vector3 edge,float side,float elapsed)
            {
                float u=Mathf.SmoothStep(0,1,elapsed);
                edge.x=side*Mathf.Abs(edge.x);
                // Get the weight over the boots before turning out of the door.
                edge.y=hips.y+Takes.Ankle*Figure.Stature;
                perch=Vector3.Lerp(hips,edge,u);
                bearing=Turn.Blend(frame,Turn.Yaw(side*Mathf.PI*.5f),u);
            }

            // The first pair is chosen only when the hover settles. Use the acceleration
            // part of their own slide, with the old seat still moving with the airframe.
            public bool SwingOut(Performer man,in Performer.Cue cue)
            {
                if (!deck || cue.ClimbTicks<=0 || shown.Low<0) return false;
                float duration=cue.ClimbTicks*Skirmish.Step;
                float span=Mathf.Min(duration*.5f,Laws.RopeSpeed/Shell.Gravity);
                float t=duration*Laws.RopeElapsed(cue.Climb,cue.ClimbTicks)/span;
                if (t>=1) return false;
                var start=deck.TransformPoint(perch);
                man.LeaveSeat(Figure.Act,start,Turn.Mul(deck.rotation,bearing),Turn.Yaw(cue.Facing),t);
                Debug.Assert(t>0 || (man.At(Takes.Hips)-start).sqrMagnitude<1e-6f,"Rope transfer left its seat");
                return true;
            }
            // From the rail, 0, down to the bench, 1.
            public float Slid => Mathf.SmoothStep(0,1,Mathf.Max(down,shown.Low));
            public float Inside => Mathf.Lerp(sits,ducks,Slid);

            public void Move(float now,float dt,bool fresh,bool hurt,Vector2 push)
            {
                here=fresh ? 1 : Mathf.MoveTowards(here,1,dt/Climbs);
                down=fresh ? hurt ? 1 : 0 : Mathf.MoveTowards(down,hurt ? 1 : 0,dt/Collapse);
                if (down<1) Figure.Act.Watch(now*Skirmish.Step,fresh ? 0 : dt,default);

                // His seat holds him as far as it goes. From there on he needs the rail, and he keeps it until the truck has run
                // quietly for a while. One is quicker about it than the other.
                var from=Turn.Rot(Turn.Inv(frame),push.World(0))/Shell.Gravity;
                float nerve=Figure.Act.Nerve;
                if (Mathf.Max(Mathf.Abs(from.x)/seat.x,Mathf.Abs(from.z)/seat.y)>.85f+.3f*nerve) calm=0; else calm+=dt;
                float hold=calm<1+1.5f*nerve && !hurt ? 1 : 0;
                held=fresh ? hold : Mathf.MoveTowards(held,hold,dt/Grabs);
                var hangs=new Vector3(Mathf.Clamp(from.x,-seat.x,seat.x),0,Mathf.Clamp(from.z,-seat.y,seat.y));
                var off=fresh ? default : sway-hangs;
                if (fresh) swing=default;
                else Spring(ref off,ref swing,dt,Swing*Mathf.Sqrt(1-Damping*Damping),Swing*Damping);
                sway=hangs+off;
            }

            public void Pose(float tolerance,Transform hull,GunRig gun,float rise)
            {
                var act=Figure.Act;
                var now=new Perch { Look=act.Look, Nod=act.Nod, Low=gun==null ? 0 : Mathf.Max(1-rise,Under(gun)), Down=down, Held=cushion>0 ? 0 : held, Sway=sway.Ground() };
                now.Door=progress;
                if (now.Apart(shown)<tolerance && now.Door==shown.Door) return;
                shown=now;
                hull.GetPositionAndRotation(out var at,out var turn);
                if (cushion>0)
                {
                    act.Ride(shown,way,slump,at+Turn.Rot(turn,perch),Turn.Mul(turn,bearing),cushion+(perch.y-hips.y));
                    return;
                }
                var seat=new Vector3(0,-Down*Slid,-Inside);
                shown.Rail=Vector3.down*Top-seat;
                var (lies,points)=Slump.Weapon(place);
                shown.Lies=Turn.Rot(Turn.Inv(frame),lies-hips)-seat;
                shown.Points=Turn.Rot(Turn.Inv(frame),points);
                act.Ride(shown,way,slump,at+Turn.Rot(turn,hips+Turn.Rot(frame,seat)),Turn.Mul(turn,frame));
            }

            // How far he goes down when the barrel comes over him.
            const float Crown=.8f, Bowed=.32f, Barrel=.09f, Wide=.2f, Warned=.3f;
            float Under(GunRig gun)
            {
                var head=hips+Turn.Rot(frame,Vector3.forward*.15f)-gun.Ring.localPosition-Turn.Rot(gun.Ring.localRotation,gun.Cradle.localPosition);
                var barrel=Turn.Rot(Turn.Mul(gun.Ring.localRotation,gun.Cradle.localRotation),Vector3.back);
                var along=barrel.Ground().normalized;
                float far=Vector2.Dot(head.Ground(),along);
                if (far<0) return 0;
                float aside=(head.Ground()-along*far).magnitude, room=far*barrel.y/Mathf.Max(.1f,barrel.Ground().magnitude)-Barrel-head.y;
                return Mathf.Clamp01((Crown-room)/(Crown-Bowed))*Mathf.SmoothStep(1,0,(aside-Wide)/Warned);
            }
        }

        // Where a limp hand comes to lie.
        internal enum Limp { Rail, Lap, Bench }

        // How a man who is hit comes to rest on the bench: how far he bows and leans to his right, until something holds him,
        // which way his head hangs, and what becomes of his hands.
        internal readonly struct Slump
        {
            public readonly float Bow,Lean,Nod,Tilt;
            public readonly Limp Left,Right;
            Slump(float bow,float lean,float nod,float tilt,Limp left,Limp right) => (Bow,Lean,Nod,Tilt,Left,Right)=(bow,lean,nod,tilt,left,right);

            public static Slump At(int place) => place switch
            {
                // Against the spare wheel.
                0=>new(.4f,.2f,.35f,.5f,Limp.Rail,Limp.Bench),
                // Against the back of the cab.
                3=>new(.25f,-.85f,.25f,-.35f,Limp.Bench,Limp.Lap),
                // With his head on the shoulder of the next man.
                2 or 4=>new(.45f,.1f,.3f,.7f,Limp.Rail,Limp.Lap),
                // Over his own knees.
                _=>new(.62f,0,.6f,0,Limp.Rail,Limp.Rail)
            };

            // Where his weapon comes to lie on the bed, in the axes of the hull, and which way it points: along the benches for
            // the two men in front, and across before the tailgate for the last one.
            public static (Vector3 At,Vector3 Points) Weapon(int place)
            {
                float side=place<3 ? 1 : -1;
                const float Deck=.846f;
                return (place%3) switch
                {
                    0=>(new(.36f*side,Deck,1.02f),Vector3.forward),
                    1=>(new(.28f*side,Deck,2.02f),new Vector3(-.1f*side,0,-1).normalized),
                    _=>(new(-.2f*side,Deck,2.55f+.07f*side),Vector3.right*side)
                };
            }
        }

        internal sealed partial class Performer
        {
            // Where the weight of his body lies: the shares of its parts and their middles after Winter 2009, table 4.1.
            public Vector3 Weight => .578f*Vector3.Lerp(.5f*(at[Takes.LegL]+at[Takes.LegR]),.5f*(at[Takes.ArmL]+at[Takes.ArmR]),.66f)+
                Limbs(Takes.ArmL,Takes.LegL)+Limbs(Takes.ArmR,Takes.LegR);
            Vector3 Limbs(int arm,int leg) =>
                .028f*Vector3.Lerp(at[arm],at[arm+1],.436f)+.022f*Vector3.Lerp(at[arm+1],at[arm+2],.682f)+
                .1f*Vector3.Lerp(at[leg],at[leg+1],.433f)+.061f*Vector3.Lerp(at[leg+1],at[leg+2],.606f);

            // Square to the wall and upright, from the hips. Every pose on it starts from this one.
            public void Mount()
            {
                yaw=Mathf.PI;
                Shift(-at[Hips]);
                Shrug(false);
                var across=at[Takes.ArmR]-at[Takes.ArmL];
                Lean(Hips,Turn.Yaw(Mathf.Atan2(across.z,across.x)));
                var trunk=.5f*(at[Takes.ArmL]+at[Takes.ArmR])-at[Spine];
                Lean(Spine,Turn.Between(trunk.normalized,Vector3.up));
                root=new Vector3(0,-.94f*stature,0);
                postAt=(Vector3[])at.Clone();
                postTurn=(Quaternion[])turn.Clone();
            }

            // How soon he takes hold of something, from 0 to 1.
            public float Nerve => Own(84);

            public void LeaveSeat(Performer seated,Vector3 start,Quaternion facing,Quaternion door,float t)
            {
                // Interpolate in each joint's parent frame so neither arm nor leg changes length.
                float u=Mathf.SmoothStep(0,1,t);
                var old=Turn.Inv(seated.turn[Chest]);
                var next=Turn.Inv(turn[Chest]);
                var weapon=Vector3.Lerp(Turn.Rot(old,seated.gunPlace-seated.at[Chest]),Turn.Rot(next,gunPlace-at[Chest]),u);
                // Swing past the outside of the shoulder, muzzle forward as the
                // stock clears his cheek. A direct half-turn crosses the face.
                weapon+=Vector3.left*(4*u*(1-u)*Takes.UpperArm*stature);
                gun=Turn.Blend(Turn.Blend(Turn.Mul(old,seated.gun),Turn.None,u),Turn.Blend(Turn.None,Turn.Mul(next,gun),u),u);
                for (int i=Takes.Bones-1;i>0;i--)
                {
                    int p=Takes.Parents[i];
                    turn[i]=Turn.Blend(Turn.Mul(Turn.Inv(seated.turn[p]),seated.turn[i]),Turn.Mul(Turn.Inv(turn[p]),turn[i]),u);
                }
                // The take starts facing out and swings half a turn around the rope.
                // Blend relative to the door so passing 180° never reverses the turn.
                var swivel=Turn.Blend(seated.turn[Hips],Turn.Mul(Turn.Inv(door),turn[Hips]),u);
                turn[Hips]=Turn.Mul(Turn.Blend(facing,door,u),swivel);
                at[Hips]=Vector3.Lerp(start,at[Hips],u)+Vector3.up*(4*u*(1-u)*Takes.Ankle*stature);
                for (int i=1;i<Takes.Bones;i++)
                {
                    int p=Takes.Parents[i];
                    turn[i]=Turn.Mul(turn[p],turn[i]);
                    at[i]=ChildAt(p,i);
                }
                gunPlace=at[Chest]+Turn.Rot(turn[Chest],weapon);
                gun=Turn.Mul(turn[Chest],gun);
            }

            // Where a weapon has its grip on the way over there, from his hips, how far it points up and to his left,
            // and how far he bows over it.
            static readonly (Vector3 Grip,float Up,float Across,float Bow)[] ways={
                (new(.13f,.21f,.3f),1.05f,.6f,.5f), (new(.18f,.22f,.27f),1.2f,-.15f,.36f), (new(.1f,.12f,.26f),.14f,.5f,.78f)
            };

            public void Ride(in Perch s,int way,in Slump slump,Vector3 origin,in Quaternion basis,float cushion=0)
            {
                System.Array.Copy(postAt,at,Takes.Bones);
                System.Array.Copy(postTurn,turn,Takes.Bones);
                float a=Own(81)-.5f, b=Own(82)-.5f, c=Own(83)-.5f;
                float low=Mathf.SmoothStep(0,1,s.Low), fell=Mathf.SmoothStep(0,1,s.Down), bench=Mathf.Max(low,fell);
                // A long gun or a launcher needs both hands.
                if (cushion>0 || way==1 && Owner.Muzzle.z<-.7f) way=0;
                var (grip,up,across,bow)=ways[way];
                // Holding on, he has his weapon in the right hand and upright on his thigh.
                float held=way==1 ? 1 : Mathf.SmoothStep(0,1,s.Held);
                grip=Vector3.Lerp(grip,ways[1].Grip,held);
                up=Mathf.Lerp(up,ways[1].Up,held);
                across=Mathf.Lerp(across,ways[1].Across,held);
                Bow(Mathf.Lerp(Mathf.Lerp(bow+.12f*a,1.05f,low),slump.Bow,fell)+s.Sway.y*(1-bench),.3f,.4f,.3f);
                var aside=Turn.About(Vector3.Cross(at[Neck]-at[Spine],Vector3.right).normalized,.5f*Mathf.Lerp(s.Sway.x,slump.Lean,fell));
                LeanTrunk(aside,aside);
                // Under fire he still looks out from below the rim of his helmet. Once he has fallen his head hangs.
                TurnHead(Turn.Blend(Turn.Mul(Turn.Yaw(Mathf.PI+Mathf.Clamp(s.Look,-1.15f,1.15f)),Turn.About(Vector3.right,s.Nod-.08f-.25f*low)),
                    Turn.Mul(turn[Chest],Turn.Mul(Turn.About(Vector3.forward,slump.Tilt),Turn.About(Vector3.right,-slump.Nod))),fell));
                if (cushion>0)
                {
                    float reach=Mathf.SmoothStep(Takes.Thigh,Takes.Front,Mathf.Abs(s.Door));
                    SeatedFeet(cushion,reach*stature,shuffle:s.Door);
                }
                else
                {
                    Hang(Takes.LegL,-1,b);
                    Hang(Takes.LegR,1,c);
                }

                // The butt on his thigh, and the muzzle no higher than his helmet. Under fire he points it out over his knees, in
                // both hands or in his right.
                bool both=way==0;
                const float crown=.74f;
                if (cushion>0)
                {
                    // The next row needs its own space. Lower a long gun between the knees.
                    grip=new Vector3(0,Mathf.Min(Takes.KneeRadius,crown+Owner.Muzzle.z),Takes.Thigh)*stature;
                    gun=Barrel(Vector3.up,0);
                }
                else
                {
                    grip=Vector3.Lerp(grip,both ? new(.17f,.27f,.47f) : new(.2f,.19f,.4f),low)*stature;
                    up=Mathf.Min(Mathf.Lerp(up,.05f,low),Mathf.Asin(Mathf.Clamp01((crown-grip.y)/-Owner.Muzzle.z)));
                    across=Mathf.Lerp(across+.3f*b,both ? .8f : .05f,low);
                    gun=Barrel(new Vector3(-Mathf.Sin(across)*Mathf.Cos(up),Mathf.Sin(up),Mathf.Cos(across)*Mathf.Cos(up)),0);
                }
                gunPlace=grip;
                // When he falls he lets go of it, and it slips past his side and over the wall onto the bed.
                float lets=Mathf.SmoothStep(0,1,3*s.Down), slips=Mathf.SmoothStep(0,1,1.25f*s.Down-.25f);
                if (slips>0)
                {
                    var past=new Vector3(.38f*Mathf.Sign(s.Lies.x),.35f,.05f)*stature;
                    gunPlace=Vector3.Lerp(Vector3.Lerp(grip,past,slips),Vector3.Lerp(past,s.Lies,slips),slips);
                    gun=Turn.Blend(gun,Barrel(s.Points,.5f*Mathf.PI),slips);
                }
                (raise,point,fist,handL.On,handR.On)=(0,0,0,On.Weapon,On.Weapon);
                // Under fire a free left hand goes to his helmet, unless he holds on with it.
                var rail=Free(s.Rail+new Vector3(-.22f,.04f,-.06f)*stature,new Vector3(-.15f,-.3f,1),Vector3.right,new Vector3(.1f,.1f,-1));
                var left=rail;
                if (held<1)
                {
                    left=new Pull { Wrist=OnGun(hold.Left), Glove=Turn.Mul(gun,hold.LeftTurn), Elbow=Turn.Rot(turn[Chest],new Vector3(.42f+.58f*low,-.85f,.12f)) };
                    if (low>0 && !both) left=Pull.Blend(left,Covering(Takes.HandL,-1,.6f),low);
                    // Over his thigh and down to the rail.
                    left=Pull.Blend(left,rail,held);
                    left.Wrist+=Vector3.up*(.4f*held*(1-held)*stature);
                }
                var right=new Pull { Wrist=OnGun(hold.Right), Glove=Turn.Mul(gun,hold.RightTurn),
                    Elbow=Turn.Rot(turn[Chest],new Vector3(Mathf.Lerp(both ? -.6f : -.6f+.45f*low,.1f,held),-.7f,Mathf.Lerp(.35f,.9f,held))) };
                if (lets>0) (left,right)=(Pull.Blend(left,Drop(-1,slump.Left),lets),Pull.Blend(right,Drop(1,slump.Right),lets));
                (openL,openR)=(Mathf.Max(held,lets),lets);
                Reach(Takes.ClavicleL,left.Wrist,left.Glove,0,Turn.Rot(Turn.Inv(turn[Chest]),left.Elbow),0);
                Reach(Takes.ClavicleR,right.Wrist,right.Glove,0,Turn.Rot(Turn.Inv(turn[Chest]),right.Elbow),0);
                Write(origin,basis);

                Pull Drop(float side,Limp lies) => lies switch
                {
                    Limp.Lap=>Free(new Vector3(side*.07f,.24f,.19f)*stature,new Vector3(-side*.5f,-.1f,.8f),new Vector3(-side*.8f,.3f,-.4f),new Vector3(-side*.15f,-.2f,-.86f)),
                    Limp.Bench=>Free(new Vector3(side*.3f,-.02f,.08f)*stature,new Vector3(side*.2f,-.3f,1),new Vector3(-side,.2f,0),new Vector3(side*.6f,0,-1)),
                    _=>Free(new Vector3(side*.2f,-.1f,.31f)*stature,new Vector3(0,-1,.1f),Vector3.forward,new Vector3(side*.6f,0,.65f))
                };

                // Over the rail, and down from the knee, with the toes hanging. Under fire he brings his knees together, and from
                // the bench they are higher than his hips.
                void Hang(int hip,float side,float own)
                {
                    var flat=Turn.Yaw(Mathf.PI+side*.16f*(1-low));
                    turn[hip]=flat;
                    var ankle=Vector3.Lerp(new(side*(.13f+.05f*own),-.5f,.34f+.1f*own),new(side*.13f,-.22f,.47f),bench);
                    Leg(hip,new Foot { Planted=true, Ankle=at[Hips]+ankle*stature,
                        Sole=Turn.Mul(flat,Turn.About(Vector3.right,-.4f)) });
                }
            }
        }

        // A man behind clear glass.
        static void SitInCab(Figure man,in CabSeat seat,Vector3 cushion)
        {
            var hips=cushion+Vector3.up*.1f;
            // The hull faces -Z, and he looks along his own +Z.
            var facing=Turn.Yaw(seat.Backward ? 0 : Mathf.PI);
            var sticks=seat.Sticks;
            var (left,right)=seat.Rim>0 ? Bar.Rim(seat.Wheel-hips,seat.Rim,seat.Lean,.016f) :
                sticks!=default ? (Stick(-1),Stick(1)) : (Thigh(1),Thigh(-1));
            if (seat.Rim>0) (left,right)=(left.From(default,facing),right.From(default,facing));
            Crewman.Take(man,left,right,PostKind.Seat,.42f).Serve(new Service { Left=left, Right=right },PostKind.Seat,hips,facing);

            static Bar Thigh(float side) => new(new(-.12f*side,.06f,.36f),Vector3.right*side,.034f);
            Bar Stick(float side) => new(new(side*sticks.x,sticks.y-(hips.y-cushion.y),sticks.z),Vector3.up,.02f);
        }

        // They never stir, so all cabs of one model and army share one pair of meshes.
        readonly Dictionary<(string Model,Faction Army),(Mesh Near,Mesh Far)> cabs=new();
        (Mesh Near,Mesh Far) Cab(string model,int side)
        {
            var army=PaintFaction(side);
            if (cabs.TryGetValue((model,army),out var pair)) return pair;
            var seats=VehicleModel.For(model).Cab;
            if (seats.Length>0)
            {
                var body=Prefab(model).transform;
                var near=new CombineInstance[seats.Length];
                var far=new CombineInstance[seats.Length];
                int key=model.Length;
                for (int i=0;i<seats.Length;i++)
                {
                    var man=Recruit(side,ref key);
                    man.Body.SetParent(null,false);
                    SitInCab(man,seats[i],body.Find(model+"_"+seats[i].Joint).localPosition);
                    foreach (var part in man.Renderers)
                        if (part is SkinnedMeshRenderer skin)
                        {
                            var still=new CombineInstance { mesh=new Mesh(), transform=skin.transform.localToWorldMatrix };
                            skin.BakeMesh(still.mesh,true);
                            (part.gameObject.layer==FarLayer ? far : near)[i]=still;
                        }
                    DestroyFigure(man);
                }
                pair=(Join(near),Join(far));
            }
            cabs.Add((model,army),pair);
            return pair;

            static Mesh Join(CombineInstance[] men)
            {
                var mesh=new Mesh { name="Cab crew", indexFormat=IndexFormat.UInt32 };
                mesh.CombineMeshes(men);
                mesh.UploadMeshData(true);
                foreach (var man in men) Object.DestroyImmediate(man.mesh);
                return mesh;
            }
        }

        static int NextCrewKey(int key)
        {
            // Four of the twelve heads wear a crewman's helmet, two of them over each kind of clothes.
            // The next man of a crew never looks like the last.
            int last=Individual.Head(key)/2, head;
            do head=Individual.Head(key+=1000003); while (head>3 || head/2==last);
            return key;
        }

        Figure Recruit(int side,ref int key)
        {
            key=NextCrewKey(key);
            return Create(Profile.Roster[(int)Role.Line],side,key,uniform:CrewSkin(PaintFaction(side)));
        }

        // The hull gets its men from whoever fights it, even if another army built it.
        void Enlist(Figure hull,int side,int key)
        {
            (hull.CrewSide,hull.CrewKey)=(side,key);
            hull.Riders=new Rider[hull.Vehicle.Berths.Length];
            hull.Crew=System.Array.ConvertAll(hull.Vehicle.Posts,post =>
            {
                var man=Recruit(side,ref key);
                man.Body.SetParent(post.Gun.Ring,false);
                Show(man,false);
                return new Crewman(post,man);
            });
            var (near,far)=Cab(hull.Vehicle.Spec.Build,side);
            if (!near) return;
            var paint=Team(Uniform(CrewSkin(PaintFaction(side))).dyes[0],side);
            hull.Cab=new[]{Seat(near,NearLayer),Seat(far,FarLayer)};

            Renderer Seat(Mesh mesh,int layer)
            {
                var part=new GameObject("Cab crew") { layer=layer };
                var swivel=hull.Vehicle.Swivel;
                part.transform.SetParent(swivel ? swivel : hull.Body,false);
                if (swivel) part.transform.localPosition=-swivel.localPosition;
                part.AddComponent<MeshFilter>().sharedMesh=mesh;
                var skin=part.AddComponent<MeshRenderer>();
                skin.sharedMaterial=paint;
                skin.shadowCastingMode=ShadowCastingMode.Off;
                skin.forceRenderingOff=!hull.Shown;
                hull.Add(skin);
                System.Array.Resize(ref hull.Panels,hull.Renderers.Length);
                hull.Panels[^1]=WearPart.Crew;
                return skin;
            }
        }

        // How one man of the crew leaves a wreck: all he needs to know at any moment, so that he is right after a pause or a look away.
        internal readonly struct WreckExit
        {
            // The wreck, and in its own metres where his boots leave it, the lower edge of a door or the rim of a hatch, and the way out.
            internal readonly Transform Hull;
            internal readonly Vector3 Sill, Out;
            // How high the hull's own deck lies there. From a turret he comes down onto it before he jumps.
            internal readonly float Deck;
            // He falls at Rest. The others stand up at Foot and run on as the men the rules know.
            internal readonly bool Wounded;
            // In the world: where he gets to the ground, and where he stays.
            internal readonly Vector3 Foot, Rest;
            // Seconds after the loss: when the lid stands open, when he starts to come through, when his boots are at Foot.
            internal readonly float Open, Leaves, Lands;
            // From 0 to 1, his own.
            internal readonly float Seed;

            internal WreckExit(Transform hull,Vector3 sill,float deck,Vector3 way,Vector3 foot,Vector3 rest,bool wounded,float open,float leaves,float lands,float seed) =>
                (Hull,Sill,Deck,Out,Foot,Rest,Wounded,Open,Leaves,Lands,Seed)=(hull,sill,deck,way,foot,rest,wounded,open,leaves,lands,seed);
        }

        // Everybody who gets out of a hull that was just lost. The rules say who does unhurt, when he is down and where. The
        // wounded follow them, and are only a picture. Each gets a lid of his own as long as there is one that fits.
        Leaver[] Exits(Figure hull)
        {
            const float clear=.55f; // metres from the plates to his boots, as in Skirmish.BailOut
            const float over=1.8f, through=.9f, tail=.6f; // seconds across the roof and through a door, and in the air after the push
            var v=hull.Vehicle;
            var lost=game.People[hull.Wear.Key];
            // Whoever is down already, when somebody first looks, runs as his own figure.
            var men=new List<Person>();
            // Whom a mate gets out of the cab is a man the rules know too.
            int gone=0, fetched=lost.Rescuer!=null ? lost.HurtInCab : -1;
            foreach (var team in game.Teams(lost.Team.Side))
                if (team.Leader.LeftHull==lost)
                    if (team.Leader.Aboard) men.Add(team.Leader);
                    else if (lost.Crew.Hurt(team.Leader.CrewSeat)) fetched=team.Leader.CrewSeat;
                    else ++gone;
            men.Sort((a,b) => a.Lands.CompareTo(b.Lands));
            int hurt=0, key=hull.CrewKey;
            if (!lost.LoadedSideLoss && v.Rotor==null)
                for (int seat=0;seat<v.CrewSize;seat++)
                    if (seat!=fetched && lost.Crew.Hurt(seat)) ++hurt;
            var used=new float[v.Lids.Length];
            var leavers=new Leaver[men.Count+hurt];
            for (int i=0;i<leavers.Length;i++)
            {
                var man=i<men.Count ? men[i] : null;
                float Chance(int n) => SampleKey(lost.Key+1471*(16*i+n),0x9e3779b1u,0x5bd1e995u);
                float seed=Chance(0), lands=man!=null ? (man.Lands-v.WreckTick)*Skirmish.Step :
                    Skirmish.FirstOut+(gone+i)*(v.Burns ? Skirmish.NextFromFire : Skirmish.NextOut);
                float side=i%2==0 ? 1 : -1, along=0;
                if (man==null) { if (!Clear(side) && Clear(-side)) side=-side; }
                else
                {
                    var at=v.Wreck.InverseTransformPoint(man.Doorway.World(0));
                    (side,along)=(Mathf.Sign(at.x),at.z);
                }
                int lid=Pick();
                bool door=lid>=0 && v.Lids[lid].Door;
                float leaves=lands-(door ? through : over), open=leaves;
                // Without a lid that fits he comes over the side.
                var sill=new Vector3(.8f*side*Edge(side),v.Hull.max.y,along);
                if (lid>=0)
                {
                    leaves=Mathf.Max(leaves,used[lid]-tail);
                    used[lid]=lands;
                    v.Lids[lid].Serve(leaves);
                    sill=v.Wreck.InverseTransformPoint(v.Lids[lid].Sill);
                    if (man==null) along=sill.z;
                }
                var foot=man!=null ? FieldEffects.GroundPoint(game.Map,man.Doorway) : Beside(clear);
                along+=2.2f*(Chance(1)-.5f);
                var rest=Beside(clear+1.2f+3*Chance(2));
                if (game.Map.StructureAt(rest.Ground())!=null) rest=foot;
                var figure=man!=null ? Create(Profile.Crewman,hull.CrewSide,man.Key,man.Kit) : Recruit(hull.CrewSide,ref key);
                figure.PerformerForRig();
                Show(figure,false);
                leavers[i]=new Leaver(new WreckExit(v.Wreck,sill,Mathf.Min(sill.y,v.Hull.max.y),door ? side*Vector3.right : Vector3.up,foot,rest,man==null,open,leaves,lands,seed),figure,man);

                float Edge(float way) => way>0 ? v.Hull.max.x : -v.Hull.min.x;
                Vector3 Beside(float off) =>
                    FieldEffects.GroundPoint(game.Map,v.Wreck.TransformPoint(new(side*(Edge(side)+off),0,along)).Ground());
                bool Clear(float way) =>
                    game.Map.StructureAt(v.Wreck.TransformPoint(new(way*(Edge(way)+clear),0,0)).Ground())==null;

                int Pick()
                {
                    int best=-1;
                    float least=float.PositiveInfinity;
                    for (int n=0;n<v.Lids.Length;n++)
                    {
                        ref readonly var way=ref v.Lids[n];
                        if (!way.Way) continue;
                        var at=v.Wreck.InverseTransformPoint(way.Sill);
                        // Nobody climbs across the cab to the other door.
                        if (way.Door && at.x*side<0) continue;
                        float cost=Mathf.Abs(at.z-along)+(used[n]>0 ? 20 : 0);
                        if (cost<least) (best,least)=(n,cost);
                    }
                    return best;
                }
            }
            return leavers;
        }

        // Nobody stays with a wreck.
        void Bail(Figure hull)
        {
            ShowCrew(hull,false);
            foreach (var part in hull.Cab) part.enabled=false;
        }

        // The men who climb out of a wreck, each on the clock of the loss.
        void ClimbOut(Figure hull,float age)
        {
            const float told=.1f; // seconds until the rules have sent them out
            const float known=.6f; // seconds a man may stand there before somebody who sees the wreck also sees him
            if (hull.Leaving==null)
            {
                if (age<told || hull.CrewSide<0) return;
                hull.Leaving=hull.Vehicle.DiscoveredWreck ? System.Array.Empty<Leaver>() : Exits(hull);
            }
            for (int i=0;i<hull.Leaving.Length;i++)
            {
                ref var leaver=ref hull.Leaving[i];
                if (age<leaver.Exit.Leaves) continue;
                bool here=hull.Shown;
                if (leaver.Real!=null && age>=leaver.Exit.Lands)
                {
                    // From here on his own figure runs.
                    here&=age<leaver.Exit.Lands+known && Drawn(leaver.Real)?.Shown!=true;
                }
                Show(leaver.Man,here);
                if (!here || leaver.Still) continue;
                Opacity(leaver.Man,hull.Opacity);
                leaver.Still=!BailOut(leaver,age);
            }
        }

        internal struct Leaver
        {
            internal readonly WreckExit Exit;
            internal readonly Figure Man;
            // Who he is in the rules, if he got out unhurt.
            internal readonly Person Real;
            // He lies where he fell, and nothing moves him any more.
            internal bool Still;
            internal Leaver(in WreckExit exit,Figure man,Person real) : this() => (Exit,Man,Real)=(exit,man,real);
        }

        static void DropLeavers(Figure hull)
        {
            if (hull.Leaving!=null)
                foreach (var leaver in hull.Leaving) DestroyFigure(leaver.Man);
            hull.Leaving=null;
        }

        static void ShowCrew(Figure hull,bool on)
        {
            if (!on && hull.Leaving!=null)
                foreach (var leaver in hull.Leaving) Show(leaver.Man,false);
            foreach (var man in hull.Crew) Show(man.Figure,on);
            foreach (var man in hull.Riders)
                if (man!=null) Show(man.Figure,on);
        }

        // The squad on the bed of a pickup: a second figure for each man who is aboard, dressed and as dirty as his own.
        void SeatRiders(Figure hull,in Motion pose,float dt,bool fresh)
        {
            var berths=hull.Vehicle.Berths;
            for (int i=0;i<hull.Riders.Length;i++)
            {
                var berth=berths[i];
                ref var rider=ref hull.Riders[i];
                if (rider!=null && rider.Figure.Person.Key!=berth.Man?.Key)
                {
                    DestroyFigure(rider.Figure);
                    rider=null;
                }
                berth.Filled=0;
                if (berth.Man==null) continue;
                // His own figure still has the pickup's gate until the passage ends.
                if (berth.Seat>=0 && berth.Man.Team.Side==game.Viewer && berth.Man.PassageStart>0) continue;
                if (rider==null)
                {
                    rider=new Rider(Passenger(berth.Man,hull.Body,out var own),berths,i);
                    if (berth.Seat<0 && berth.Man.Team.Side==game.Viewer && own?.Person.Key==berth.Man.Key)
                        own.Cabin=rider;
                }
                if (berth.Seat<0 && berth.Man.Team.Side==game.Viewer)
                    rider.Approach(game,berth,game.Ticks-1+tickFraction,dt,fresh);
                rider.Move(game.Ticks+tickFraction,dt,fresh,berth.Hurt,hull.Vehicle.Push);
                var man=rider.Figure;
                berth.Filled=rider.Presence;
                (berth.Inside,berth.Slid)=(rider.Inside,rider.Slid);
                Show(man,berth.Filled>0);
                if (!man.Shown) continue;
                SetHeat(man,pose);
                Opacity(man,hull.Opacity*berth.Filled,man.Wear.Dirty);
                rider.Pose(Mathf.Max(.0005f,.25f*levels.PixelAt(hull.DisplayPoint)),hull.Body,hull.Vehicle.Main,
                    berth.Seat<0 ? 1 : pose.CrewRise(berth.Seat));
            }

            Figure Passenger(Person man,Transform bed,out Figure own)
            {
                var f=Register(man.Member,man.Key,man.Kit);
                BindModel(f,man.Member,ArmyPaint(man.Team.Equipment,man.Team.Side),man.Team.Role,man.Slot);
                f.Body.SetParent(bed,false);
                // His pack is off, and he has a rifle in his hands even if he came to fly a drone.
                f.Operator?.Present(true);
                foreach (var part in f.Renderers)
                    if (part is SkinnedMeshRenderer skin) f.Person.SetPackDown(skin,true);
                own=Drawn(man);
                if (own?.Person.Key==man.Key) f.Wear=own.Wear;
                f.Wear.Dirty=true;
                return f;
            }
        }

        // The figure that shows him on the field, if there is one.
        Figure Drawn(Person man) => man.Team.Side==game.Viewer && man.Team.Id<groups.Count ? groups[man.Team.Id][man.Slot] :
            sightings.GetValueOrDefault(man.Key);

        void ServeGuns(Figure hull,in Motion pose,float dt,bool fresh)
        {
            SeatRiders(hull,pose,dt,fresh);
            bool manned=hull.Vehicle.Manned;
            foreach (var part in hull.Cab)
                if (part.enabled!=manned) part.enabled=manned;
            for (int i=0;i<hull.Crew.Length;i++)
            {
                var man=hull.Crew[i];
                bool there=man.Move(hull,game.Ticks+tickFraction,dt,fresh);
                Show(man.Figure,there);
                if (!there) continue;
                SetHeat(man.Figure,pose);
                Opacity(man.Figure,hull.Opacity*man.Presence,man.Figure.Wear.Dirty);
                // Nobody sees less than a quarter of a pixel.
                man.Pose(Mathf.Max(.0005f,.25f*levels.PixelAt(hull.DisplayPoint)),hull.Crew.Length>1 && hull.Crew[1-i].AtPost!=null ? hull.Crew[1-i] : null);
            }
        }
    }
}
