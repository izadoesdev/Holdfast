using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The simulation supplies the targets. Pose matching, foot plants and grips affect only the picture.
        internal sealed partial class Performer
        {
            const int Hips=Takes.Hips,Spine=Takes.Spine,Chest=Takes.Chest,Neck=Takes.Neck,Head=Takes.Head;

            public enum Job : byte { None, Strip, Sort, Repair, Brace, Open, Inspect, Hoist, Tension, PayOut, Lay }

            public struct Cue
            {
                public string Take;
                public Takes.Use Rest;
                public Vector2 Point,Velocity,Trend;
                public float Floor,Facing,Dt,Clock,Effort,Flinch;
                // Time into the throw in seconds, negative when idle.
                public float Throw;
                // Along the barrel, and where a round came from.
                public Vector3 Aim,Push;
                // Intended aim even while running or ducked. Zero without a target.
                public Vector3 Means;
                public bool Aiming,Fresh,Shot,Fallen,Dead,Hauled,Cab,Tight,Entering;
                public bool Snow,Cold;
                public float DustAge,Dust;
                public bool ByWall;
                public LandingSurface Ground;
                // Those who lie where they fell, as last drawn.
                public FallenGrid Laid;
                // Seconds into a magazine or belt change and how long it takes.
                public float Reload,ReloadSpan;
                // His weapon can fire again within a moment.
                public bool Primed;
                // Nearby fire and cover. Gap and Edge measure the near face and crest from the boots.
                public float Danger,Edge,Gap;
                public Vector2 Wall;
                // A grenade he has seen land: where it lies and the seconds until it goes off.
                public Vector2 Bomb;
                public float Fuse;
                public Motion.Evasion Evade;
                // He leads his squad, and an order for it is on its way.
                public bool Leads,Called;
                public bool Prone;
                // Seconds until the covering half advances, or −1 if no change is scheduled.
                public float Swap;
                // He knows of somebody to fight, or was told how to hold himself.
                public bool Alert,Ordered,Exposed,Watching,OnReport;
                // Ticks left in a commanded change. Reversing it starts partway through.
                public float? ChangeLeft;
                // A turn on the ground and the ticks it has run.
                public Posture.Pivot Pivot;
                public float PivotAge;
                // Climb tracks a crossing, descent or pickup. For walls Grip is the world-space crest centre.
                public float Climb,ClimbHeight,ClimbWidth;
                public int ClimbTicks;
                public Vector3 Grip;
                // The bags that lie ready to his left and right, the middle of the top one.
                public Vector3 PileL,PileR;
                public Labour Labour;
                public Job Job;
                public float Progress;
                public bool Collect;
                public float? Handover;
            }

            enum Level : byte { Up, Knee, Flat, Down }

            // Sound, dust and loose props follow contacts on the finished pose.
            public enum Touch : byte { Boot, Body, Palm, Land, EarthIn, EarthOut, Hammer, Handle, Weapon, Magazine, Bolt, Pouch }
            // Where it was and how hard, 1 at most. For the last four 1 means the hand is there and 0 that it leaves.
            public readonly struct Beat
            {
                public readonly Touch What;
                public readonly bool Left;
                public readonly Vector3 At;
                public readonly float Force;
                public Beat(Touch what,bool left,Vector3 at,float force) => (What,Left,At,Force)=(what,left,at,force);
            }
            public readonly List<Beat> Beats=new(4);

            // World transforms of both tools and velocity of the working tip. Lefty mirrors the grip.
            public enum Kit : byte { None, Spade, Mallet, Wrench, Stake, Picket, Bag, Strand, Round, Tin, Cord, PhoneWire }
            public Kit Tool,Other;
            public Vector3 ToolAt,ToolWay,OtherAt;
            public Quaternion ToolTurn=Turn.None,OtherTurn=Turn.None;
            public bool Lefty;

            public readonly Figure Owner;
            readonly Takes takes=Takes.Shared;
            internal readonly Transform body;
            readonly Transform[] bones=new Transform[Takes.Bones];
            readonly Transform[] fingers=new Transform[10];
            readonly Transform prop,padL,padR;
            readonly Hold primary,carbine;
            internal Hold hold => carbine!=null && Owner.Magazine==Owner.Pair.Rifle ? carbine : primary;
            readonly float stature;
            readonly int seed;

            int clip=-1,act=-1,restClip=-1,restFrom,restTo;
            float time,frameStart,rate=1,nextSearch,since,held,way=1;
            internal readonly Takes.Pose pose=new(),fresh=new();
            readonly int[] query=new int[Takes.Features];
            readonly float[] ahead=new float[12];

            Vector3 root,goal;
            float yaw,turning;
            public Vector3 Root => root;
            public Vector3 Goal => goal;
            public string Playing => clip<0 ? "" : takes.Clips[clip].Name;
            public float PlayTime => time;

            // What is left of the last change of take, gone after a set time.
            readonly Vector3[] gap=new Vector3[Takes.Bones],gapSpeed=new Vector3[Takes.Bones];
            Vector3 hipGap,hipGapSpeed,shiftGap,spinGap,shownShift,shownSpin;
            float calm=.4f;
            readonly Quaternion[] shown=new Quaternion[Takes.Bones],earlier=new Quaternion[Takes.Bones];
            Vector3 shownHips,earlierHips;
            float earlierDt;

            // The finished pose in the world.
            readonly Quaternion[] turn=new Quaternion[Takes.Bones];
            readonly Vector3[] at=new Vector3[Takes.Bones];
            Foot left,right;
            float drop,folded;
            Vector3 sway,carry;

            // A planted sole rolls about At, the point below a level ankle. Positive pitch lifts the toes.
            struct Foot
            {
                public bool Planted,Known,Placed,Rolls;
                // After an overstride, wait for the take's next plant.
                public bool Spent;
                // Override the recorded stride to prolong support or land early.
                public bool Stays,Sent;
                public bool Climbs;
                public bool Bears; // Planted and within reach of the hip.
                public Vector2 At;
                public float Yaw,Floor,Tilt,Pitch,Extra,Bend,BendSpeed,Lift,High,Catch;
                public float WinterLift;
                // What is left between the boot and where it should be.
                public Vector3 Off,OffSpeed,OffTurn,OffTurnSpeed;
                public Vector3 Ankle;
                public Quaternion Sole;
                // A step of his own: how far into it, how long it takes, where it began, and how fast the boot goes and turns.
                public float Step,StepTime,ToYaw,FromFloor,FromPitch,FromLift;
                // At a doorstep: the height of the ground under it as far as it has got there, and how far it is pushed up clear of the edge.
                public float Under,Push;
                public Vector3 Pace;
                // Extra clearance over a fallen body.
                public float Over,OverSpeed,Short;
                public float Tuck,TuckSpeed;
                public bool Passes;
                // Distance short of the target when swing time runs out.
                public float Lacks;
                // Which part of the sole rests on the ground, heel, ball or toe, and where.
                public int Touch;
                public Vector2 Rests,Was;
                // The spot it would stand on if the take had its way.
                public Vector2 Wants;
                public Vector2 From,To;
                // Upwards, if the step began in the air, or 9 if it began on the ground.
                public float Rise;
                public Vector3 Going,Last;
                public readonly bool Stepping => StepTime>0;
                public readonly float Remaining => (1-Step)*StepTime;
            }

            public static Performer For(Figure f,AnimationClip aim)
            {
                var joints=new List<Transform>();
                f.Body.GetComponentsInChildren(true,joints);
                var p=new Performer(f,joints,aim);
                return p.hold!=null ? p : null;
            }

            Performer(Figure f,List<Transform> joints,AnimationClip aim)
            {
                Owner=f;
                body=f.Body;
                stature=f.Stature;
                seed=f.Person.Key*7919+17;
                place=PlaceOf(f.Person.Key);
                foreach (var joint in joints)
                {
                    int i=Array.IndexOf(Takes.Names,joint.name);
                    if (i>=0) bones[i]=joint;
                    i=Array.IndexOf(Hold.Fingers,joint.name);
                    if (i>=0) fingers[i]=joint;
                    if (joint.name=="Prop") prop=joint;
                    else if (joint.name=="PadL") padL=joint;
                    else if (joint.name=="PadR") padR=joint;
                    // The man moulded onto the carrier's back is a second soldier now.
                    else if (joint.name=="Passenger") joint.localScale=Vector3.one*.0001f;
                }
                foreach (var bone in bones) if (!bone) return;
                if (prop) primary=Hold.From(f,f.Pair?.Launcher ?? f.Magazine,aim,bones,fingers,prop);
                if (f.Pair!=null) carbine=Hold.From(f,f.Pair.Rifle,aim,bones,fingers,prop);
            }

            // ------------------------------------------------------------ springs

            static void Settle(ref Vector3 x,ref Vector3 v,float half,float dt)
            {
                float y=1.3863f/Mathf.Max(half,1e-4f),e=Mathf.Exp(-y*dt);
                var j=v+x*y;
                x=(x+j*dt)*e;
                v=(v-j*(y*dt))*e;
            }

            static void Follow(ref float x,ref float v,float goal,float half,float dt)
            {
                if (x==goal && v==0) return;
                float y=1.3863f/Mathf.Max(half,1e-4f),e=Mathf.Exp(-y*dt),d=x-goal,j=v+d*y;
                x=goal+(d+j*dt)*e;
                v=(v-j*(y*dt))*e;
            }

            static void Follow(ref Vector3 x,ref Vector3 v,Vector3 goal,float half,float dt)
            {
                var d=x-goal;
                Settle(ref d,ref v,half,dt);
                x=goal+d;
            }

            static Vector3 TurnGap(in Quaternion current,in Quaternion target) => Turn.Log(Turn.Mul(current,Turn.Inv(target)));

            static void Follow(ref Quaternion q,ref Vector3 v,in Quaternion goal,float half,float dt)
            {
                var d=TurnGap(q,goal);
                Settle(ref d,ref v,half,dt);
                q=Turn.Mul(Turn.Exp(d),goal);
            }

            // Replan the lift from its current derivatives to finish at rest.
            static void Heave(ref float x,ref float v,ref float a,ref float left,float goal,float dt)
            {
                if (left<=dt) { (x,v,a,left)=(goal,0,0,0); return; }
                float t=left,h=(goal-x)/(t*t*t),u=v/(t*t),w=a/t;
                float b=10*h-6*u-1.5f*w,c=(-15*h+8*u+1.5f*w)/t,d=(6*h-3*u-.5f*w)/(t*t);
                (x,v,a)=(x+dt*(v+dt*(.5f*a+dt*(b+dt*(c+dt*d)))),v+dt*(a+dt*(3*b+dt*(4*c+dt*5*d))),a+dt*(6*b+dt*(12*c+dt*20*d)));
                left-=dt;
            }

            // A steady number between 0 and 1 of this man's own.
            float Own(int about)
            {
                uint h=(uint)(seed+about*0x9E3779B1);
                h^=h>>15; h*=0x2C1B3C6D; h^=h>>12; h*=0x297A2D39; h^=h>>15;
                return (h&0xFFFF)/65535f;
            }

            // Separate neighbours in the second deal while keeping each squad member in a distinct bin.
            float Dealt(int about,bool other) => ((other ? place%2*3+place/2 : place)+Own(about))/6;

            // ------------------------------------------------------------ choosing

            static Level LevelOf(int held) => (held>>8&7) switch { 0 or 1=>Level.Up, 2=>Level.Knee, 3=>Level.Flat, _=>Level.Down };

            static (Level level,Takes.Use use) Wants(in Cue cue,bool moving) => cue.Take switch
            {
                "Down"=>(Level.Down,Takes.Use.Down),
                "Aim"=>(Level.Up,moving ? Takes.Use.Glide : Takes.Use.Aim),
                "Help" when cue.Prone=>(Level.Flat,moving ? Takes.Use.Crawl : Takes.Use.Prone),
                "Crouch" or "Help"=>(Level.Knee,Takes.Use.Kneel),
                "KneelAim"=>(Level.Knee,Takes.Use.KneelAim),
                "Prone" or "Dive"=>(Level.Flat,Takes.Use.Prone),
                "Throw" when cue.Prone=>(Level.Flat,Takes.Use.ProneAim),
                "ProneAim"=>(Level.Flat,Takes.Use.ProneAim),
                "Crawl"=>(Level.Flat,Takes.Use.Crawl),
                "CrouchWalk" or "Scramble"=>(Level.Up,Takes.Use.Low),
                "Drag"=>(Level.Up,Takes.Use.Drag),
                "Carry"=>(Level.Up,Takes.Use.Laden),
                "Limp"=>(Level.Up,Takes.Use.Limp),
                "Stand" or "Signal" or "Dig" or "Build" or "Work" or "Ride"=>(Level.Up,moving ? Takes.Use.Go : Takes.Use.Idle),
                _=>(Level.Up,Takes.Use.Go)
            };

            // Postures he keeps, as opposed to ways of moving.
            const Takes.Use Kept=Fronts|Takes.Use.Down|Takes.Use.Treat|
                Takes.Use.Ease|Takes.Use.EaseKneel|Takes.Use.Sit|Takes.Use.Behind;

            int Frame => takes.Clips[clip].Start+Mathf.Clamp((int)(time*Takes.Fps),0,takes.Clips[clip].Count-1);
            float Left => (takes.Clips[clip].Count-1)/(float)Takes.Fps-time;

            // Prefer clips in less use and acts started less recently.
            static int[] crowd=Array.Empty<int>();
            static float[] begun=Array.Empty<float>();
            static readonly List<Performer> seen=new(64);
            static float counted;
            float clock;
            bool listed;

            // Whoever has not moved for a quarter of a second is off screen and in nobody's way.
            void Count()
            {
                if (clock!=counted || crowd.Length==0)
                {
                    counted=clock;
                    if (crowd.Length==0) (crowd,begun,against)=(new int[takes.Clips.Length],new float[takes.Acts.Length],new float[takes.Acts.Length]);
                    Array.Clear(crowd,0,crowd.Length);
                    for (int i=seen.Count-1;i>=0;i--)
                    {
                        var man=seen[i];
                        if (Mathf.Abs(clock-man.clock)<.25f) { crowd[man.clip]++; continue; }
                        man.listed=false;
                        seen.RemoveAt(i);
                    }
                }
                if (listed) return;
                listed=true;
                seen.Add(this);
                if (clip>=0) crowd[clip]++;
            }

            // Twice the recorded acceleration needs about √2 times the playback rate for the same distance.
            static float Quick(in Cue cue)
            {
                float v=cue.Velocity.magnitude;
                return v<.3f ? 1 : Mathf.Clamp(Mathf.Sqrt(Mathf.Abs(Vector2.Dot(cue.Trend,cue.Velocity))/(4.5f*v)),1,1.45f);
            }

            // The body as it is, and where it has to be in the next second.
            float Ask(in Cue cue)
            {
                var back=Turn.Yaw(-yaw);
                float face=Turn.Wrap(cue.Facing-yaw),quick=Quick(cue);
                for (int k=0;k<3;k++)
                {
                    float t=Takes.Horizon(k)/quick;
                    // Braking stops; it never backs up.
                    var v=cue.Velocity;
                    float slow=Vector2.Dot(cue.Trend,v);
                    float until=slow<0 ? Mathf.Min(t,v.sqrMagnitude/-slow) : Mathf.Min(t,.3f);
                    var run=v*t+cue.Trend*(until*(t-.5f*until));
                    if (slow<0 && until<t) run=v*until+cue.Trend*(.5f*until*until);
                    var d=Turn.Rot(back,(goal-root)*Mathf.Min(1,t/.6f)+run.World(0))/stature;
                    var h=Turn.Ahead(face*Mathf.Min(1,t/.5f));
                    ahead[4*k]=d.x; ahead[4*k+1]=d.z; ahead[4*k+2]=h.x; ahead[4*k+3]=h.z;
                }
                takes.Ask(Frame,ahead,rate/quick,query);
                var soon=cue.Velocity+cue.Trend*.1f;
                news=(soon-asked).magnitude;
                (asked,askedWay)=(soon,cue.Facing);
                // Slow men are held to their path as closely as fast ones.
                return 1.5f+7/(.4f+cue.Velocity.magnitude);
            }

            // Stagger searches after a group order, giving urgent changes priority.
            const int Looks=24000;
            static int looked;
            static float lookedAt;
            // The way he was going when he last looked, and how much that had changed.
            Vector2 asked;
            float askedWay,news;

            // What it costs to change into a moment in which his other boot bears him.
            const float Phase=3;
            // The best frame that serves this use, favouring the one already playing. False while he has none.
            bool Match(in Cue cue,Takes.Use use,bool must,float span)
            {
                if (clock!=lookedAt) (looked,lookedAt)=(0,clock);
                if (looked>(must ? Looks : Looks/2)) return false;
                float best=float.MaxValue,path=Ask(cue);
                int found=-1,into=-1,frame=Frame;
                bool serves=(takes.Uses(frame)&use)!=0 && Left>.2f,kept=(use&Kept)!=0;
                // What he has just begun he sees through, unless it fits him badly or he is on his way elsewhere now.
                if (serves && !must) best=takes.Distance(query,frame,float.MaxValue,path)*.8f-.8f-8*Mathf.Clamp01(1-since/.5f)*Mathf.Clamp01(1-news);
                int bears=kept ? 0 : (Stands(left) ? 3 : 0)|(Stands(right) ? 12 : 0);
                // In a posture he keeps, neighbouring moments are the same choice. Each man looks at others than the next.
                int step=kept ? 12 : 2*Takes.Every;
                float alike=kept ? 3 : .5f;
                void Try(int clip,int i,float taste)
                {
                    // Not the half second he has just been through.
                    if (clip==this.clip && i>frame-24 && i<frame+9) return;
                    // The boot he stands on is the one he stands on there.
                    if (bears!=0 && (takes.Flags(i)&bears)==0) taste+=Phase;
                    float d=takes.Distance(query,i,best-taste,path)+taste;
                    if (d<best) (best,found,into)=(d,i,clip);
                }
                foreach (var it in takes.Spans(use))
                {
                    // Each man has takes he prefers, and nobody wants his neighbour's.
                    int key=takes.Clips[it.Clip].Key;
                    float taste=1.6f*Own(key)+alike*crowd[it.Clip];
                    looked++;
                    if (taste>=best || serves && must && it.Clip==clip) continue;
                    int first=it.From+(kept ? (int)(Own(key+61)*Mathf.Min(step,it.To-it.From)) : 0),was=found;
                    looked+=(it.To-first)/step;
                    for (int i=first+first%Takes.Every;i<it.To;i+=step) Try(it.Clip,i,taste);
                    // On the move the moments on either side of the best one may fit better still.
                    if (kept || found==was) continue;
                    was=found;
                    if (was>first) Try(it.Clip,was-Takes.Every,taste);
                    if (was+Takes.Every<it.To) Try(it.Clip,was+Takes.Every,taste);
                }
                if (found<0) return serves;
                Cut(into,(found-takes.Clips[into].Start)/(float)Takes.Fps,span);
                return true;
            }

            // Launch marks the frame when a starting step takes effect.
            float press=1,launch;
            bool sets,shuffles,dives,rounds,first,paced,lifts,bears,ropes,evading;
            // How he was told to hold himself, and when the rules count him as ready to fire again.
            Level told;
            float due;
            // How far from where he was hit he may come to lie.
            float fell;
            // What speaks against each act this once. Whoever asks for one fills it in for that name.
            static float[] against=Array.Empty<float>();
            bool Begin(in Cue cue,string name,float span,float hurry=0,bool weighed=false)
            {
                Ask(cue);
                float best=float.MaxValue;
                int chosen=-1,from=0;
                // The dead stay where they fell, so two who lie alike are seen for good.
                float alike=name=="fall" ? 45 : name=="prone" ? 14 : 7;
                // On the spot a change of posture or a turn has to be over, rifle and all, when the next round may leave.
                float left=cue.Velocity.sqrMagnitude<.1f && !covered ? due-clock-.15f : 0;
                foreach (int a in takes.Named(name))
                {
                    ref readonly var it=ref takes.Acts[a];
                    float ago=clock-begun[a];
                    float taste=3*Own(it.Key)+alike*(crowd[it.Clip]+(begun[a]>0 && ago>=0 && ago<8 ? 1-ago/8 : 0))+hurry*(it.Mark-it.From)+(weighed ? against[a] : 0);
                    int start=takes.Clips[it.Clip].Start;
                    for (int i=it.From;i<=it.Mark;i+=Takes.Every)
                    {
                        // Half way through another change, join this one part way.
                        float late=i>it.Enter ? .5f*(i-it.Enter) : .02f*(i-it.From);
                        if (left>0) late+=30*Mathf.Max(0,(it.To-i)/(float)Takes.Fps-1.2f*left);
                        float d=takes.Distance(query,start+i,best-taste-late,1)+taste+late;
                        if (d<best) { best=d; chosen=a; from=i; }
                    }
                }
                if (chosen<0) return false;
                StartAct(chosen,from/(float)Takes.Fps,span);
                // Out of a run under fire he throws himself down as fast as he can fall.
                paced=left>0;
                press=paced ? Mathf.Clamp((takes.Acts[act].To-from)/(Takes.Fps*left),.85f,1.4f) : name=="prone" ? 1+.35f*wary : 1;
                rate=Mathf.Max(rate,press);
                sets=name is "kneel-run" or "kneel-rush" or "prone-run" or "prone-rush" or "kneel-walk";
                dives=name is "prone" or "fall" or "roll";
                rounds=name is "turn" or "kneel-turn";
                first=false;
                lowers=name is "kneel" or "kneel-easy";
                if (lowers)
                {
                    Steady(takes.Acts[act].To/(float)Takes.Fps);
                    Lower(cue,Level.Knee,cue.Velocity.magnitude);
                }
                if (sets)
                {
                    ref readonly var it=ref takes.Acts[act];
                    var a=takes.Root(it.Clip,from/(float)Takes.Fps);
                    for (launch=from;launch<it.Mark;launch++)
                    {
                        var b=takes.Root(it.Clip,launch/Takes.Fps);
                        if (RootTravel(a,b).sqrMagnitude>.01f) break;
                    }
                }
                return true;
            }

            void StartAct(int chosen,float when,float span)
            {
                Cut(takes.Acts[chosen].Clip,when,span);
                act=chosen;
                begun[chosen]=clock;
            }

            // Move to another moment without a jump: what differs is kept and dies away.
            void Cut(int into,float when,float span)
            {
                takes.Sample(into,when,fresh);
                if (clip>=0)
                {
                    crowd[clip]--;
                    takes.Sample(into,when+1f/Takes.Fps,pose);
                    for (int i=0;i<Takes.Bones;i++)
                    {
                        gap[i]=TurnGap(shown[i],fresh.Local[i]);
                        var speed=earlierDt>0 ? TurnGap(shown[i],earlier[i])/earlierDt : default;
                        gapSpeed[i]=Vector3.ClampMagnitude(speed-TurnGap(pose.Local[i],fresh.Local[i])*Takes.Fps,7);
                    }
                    hipGap=shownHips-fresh.Hips;
                    var velocity=earlierDt>0 ? (shownHips-earlierHips)/earlierDt : default;
                    hipGapSpeed=Vector3.ClampMagnitude(velocity-(pose.Hips-fresh.Hips)*Takes.Fps,1.2f);
                    shiftGap=shownShift-fresh.GunShift;
                    spinGap=shownSpin-fresh.GunTurn;
                }
                crowd[into]++;
                clip=into;
                time=when;
                calm=span;
                since=0;
                act=restClip=-1;
                regrips|=labours;
                dives=rounds=lowers=leisure=paced=labours=lifts=ropes=pivots=evading=false;
                climbing=0;
                rate=Mathf.Max(rate,.7f);
                way=1;
            }

            // ------------------------------------------------------------ one frame

            bool down;
            public void Advance(Cue cue)
            {
                float dt=cue.Dt;
                (step,underfoot,standing,clock)=(dt,cue.Ground,cue.Floor,cue.Clock);
                Beats.Clear();
                Count();
                if (!cue.Hauled) haul=Mathf.Max(0,haul-dt*1.6f);
                if (cue.Fresh || Owner.Hit.Carried) front=default;
                Tend(ref cue);
                float speed=cue.Velocity.magnitude;
                bool moving=speed>.25f;
                Tow(ref cue);
                // He can shoulder the tube on a report before he has his own target.
                if (cue.Take is "Stand" or "Crouch" && Owner.Tube is { Up:true })
                    cue.Take=cue.Take=="Stand" ? "Aim" : "KneelAim";
                Ready(ref cue,speed);
                var (level,use)=Wants(cue,moving);
                if (cue.Aiming && moving && cue.Take is "Walk" or "CrouchWalk") use=Takes.Use.Glide;
                Follow(ref gait,ref gaitSpeed,speed,.14f,dt);
                Direct(cue,dt,speed);
                Guard(ref cue,ref level,ref use,moving,speed);
                Swivel(ref cue,ref level,ref use,moving);
                Sweep(ref cue,level);
                var before=goal;
                goal=(cue.Point+beside).World(cue.Floor);
                bool placing=clip<0 || cue.Fresh;
                // A man hit while prone or first seen down never starts a strike take.
                if (cue.Fallen && (placing || !down)) fell=.25f+.14f*speed;
                steps=cue.Fallen || cue.Ground==null ? default : cue.Ground.Steps;
                Among(cue);
                if (placing) Place(cue,level,use);
                Choose(cue,level,use,moving,speed);

                // Advance the take and carry the ground point with it.
                var a=takes.Root(clip,time);
                var ahead=takes.Root(clip,time+1f/Takes.Fps);
                float own=RootTravel(a,ahead).magnitude*Takes.Fps*stature;
                float pace=1;
                if (restClip>=0) pace=way*(.7f+.5f*Own(3));
                else if (act>=0 && sets) pace=cue.Swap>0 && speed<.25f ? Mathf.Clamp((launch/Takes.Fps-time)/Mathf.Max(cue.Swap,.02f),.5f,1.5f) :
                    Mathf.Clamp((speed+3*Lag(cue.Velocity))/Mathf.Max(own,.4f),.85f,1.45f);
                else if (labours) pace=(pause-=dt)>0 ? 0 : press;
                else if (act>=0) pace=time*Takes.Fps<(paced ? takes.Acts[act].To : takes.Acts[act].Mark) ? press : 1;
                else if (own>.4f && speed>.3f || own>.2f && use==Takes.Use.Drag)
                {
                    // Extend the stride after reaching the pace limit. Dragging allows a stationary lean.
                    pace=Mathf.Clamp((speed+.9f*Lag(cue.Velocity))/own,use==Takes.Use.Drag ? 0 : .84f,1.12f*Quick(cue));
                }
                if (down && act<0) pace=cue.Dead || (takes.Uses(Frame)&Takes.Use.Down)==0 ? 0 : pace*.5f;
                rate=Mathf.Lerp(rate,pace,1-Mathf.Exp(-(restClip>=0 ? 5 : 8)*dt));
                // A cut can start anywhere in the same clip. Only count the interval played after it.
                frameStart=time*Takes.Fps;
                bool boreL=!left.Known || Bearing(left),boreR=!right.Known || Bearing(right);
                time=Mends && act==treatment ? treatmentTime :
                    (vaults || lifts || pivots || evading || climbing!=0 || ropes && cue.Take=="Rope") && act>=0 ? Into(takes.Acts[act],cue) : Mathf.Max(0,time+dt*rate);
                var b=takes.Root(clip,time);
                var move=Turn.Rot(Turn.Yaw(yaw-a.yaw),RootTravel(a,b).World(0))*stature;
                yaw+=b.yaw-a.yaw;
                // The fan-out order can arrive while both fists still bear his weight.
                bool releasing=cue.Take!="Rope" && OnRope;
                if (!releasing) Go(cue,move,goal-before,level);
                // A new crater can change the support under a paused pose.
                root.y=cue.Tight ? cue.Floor : Floor(cue,root);
                if (!releasing) Face(cue,move.magnitude,level);

                takes.Sample(clip,time,pose);
                if (pivots) Shorten(ref cue);
                Blend(dt);
                Cast(cue,dt);
                Stand(cue,dt);
                Vault(cue,dt);
                if (labours) Wield(cue);
                else if (stows) Tote(cue);
                else tied=false;
                if (cue.Aiming) cue.Aim=Led(cue.Aim);
                Arm(cue,dt,speed);
                Swung(cue,dt);
                if (FreeBoots) return;
                // Last of all his legs, from wherever his hips have ended up to where his boots stand.
                carry=at[Hips]-carry;
                Leg(Takes.LegL,left,dt);
                Leg(Takes.LegR,right,dt);
                Trod(ref left,true,boreL,cue);
                Trod(ref right,false,boreR,cue);
                if (act>=0 && frameStart<takes.Acts[act].Mark && time*Takes.Fps>=takes.Acts[act].Mark) Drop(cue,takes.Acts[act].Name);
            }

            // Walk backwards with the casualty trailing at arm's length through the turn.
            Vector2 towed;
            bool tows;
            static bool Boards(in Cue cue) => cue.Take is "Board" or "BoardStep" or "BoardDuck";
            static bool Leaps(in Cue cue) => cue.Take is "Leap" or "LeapLow";
            // How far through the lift both his fists have closed.
            float Closes => lifts && act>=0 ? Mathf.InverseLerp(takes.Acts[act].From,takes.Acts[act].To,takes.Acts[act].Mark) : 0;
            void Tow(ref Cue cue)
            {
                bool had=tows && cue.Climb>=1;
                if (!(tows=cue.Take=="Drag")) return;
                var to=had ? towed-cue.Point : Turn.Ahead(cue.Facing).Ground()*Person.CarryReach;
                towed=cue.Point+Vector2.ClampMagnitude(to,Person.CarryReach);
                if (to.sqrMagnitude<.01f) return;
                cue.Facing=Turn.Bearing(to);
                if (cue.Climb>=1 && cue.Velocity.sqrMagnitude>.04f) cue.Facing+=Mathf.Clamp(Turn.Wrap(Turn.Bearing(-cue.Velocity)-cue.Facing),-.9f,.9f);
            }

            // The moment his weight meets the ground: a knee, his seat or all of him.
            void Drop(in Cue cue,string act)
            {
                if (act=="rope") { Beats.Add(new Beat(Touch.Land,false,root,.8f)); return; }
                float force=act switch { "kneel" or "shelter"=>.35f, "kneel-easy"=>.12f, "sit"=>.5f, "kneel-sit"=>.25f, "kneel-prone"=>.6f, "prone"=>.75f*press, "fall"=>1, _=>0 };
                if (force<=0) return;
                int part=act is not ("kneel" or "shelter" or "kneel-easy") ? Hips : at[Takes.ShinL].y<at[Takes.ShinR].y ? Takes.ShinL : Takes.ShinR;
                var spot=at[part];
                spot.y=Floor(cue,spot);
                Beats.Add(new Beat(Touch.Body,part==Takes.ShinL,spot,force));
            }

            static bool Bearing(in Foot foot) => Stands(foot) && foot.Touch!=0 && foot.WinterLift==0;

            // First frame of a complete plant between pictures, with neither endpoint planted.
            public int PassedPlant(bool rightBoot)
            {
                if (down || step<=Skirmish.Step) return -1;
                ref readonly var take=ref takes.Clips[clip];
                int first=Mathf.RoundToInt(frameStart),last=Mathf.Min(Mathf.RoundToInt(time*Takes.Fps),take.Count-1);
                int mask=rightBoot ? 12 : 3;
                if (last<=first+1 || ((takes.Flags(take.Start+first)|takes.Flags(take.Start+last))&mask)!=0) return -1;
                for (int f=first+1;f<last;f++)
                    if ((takes.Flags(take.Start+f)&mask)!=0) return f;
                return -1;
            }

            void Trod(ref Foot foot,bool isLeft,bool bore,in Cue cue)
            {
                var contact=Support(!isLeft);
                // The leg can fall short of the planned plant after his shoulders and hips move.
                if (contact is Vector3 sole && SoleGap(cue,sole)>SoleClearance)
                {
                    foot.Touch=0;
                    contact=null;
                }
                if (bore) return;
                if (contact is Vector3 spot) StrikeGround(spot);
                else
                {
                    int f=PassedPlant(!isLeft);
                    if (f<0) return;
                    takes.Sample(clip,f/(float)Takes.Fps,fresh);
                    var shift=Turn.Rot(Turn.Yaw(yaw-pose.Yaw),new Vector3(fresh.X-pose.X,0,fresh.Z-pose.Z));
                    var face=Turn.Yaw(yaw+fresh.Yaw-pose.Yaw);
                    var landing=root+TakeFoot(fresh,isLeft ? Takes.LegL : Takes.LegR,face,shift,1).ankle*stature;
                    landing.y=Floor(cue,landing);
                    StrikeGround(landing);
                }

                void StrikeGround(Vector3 point) => Beats.Add(new Beat(Touch.Boot,isLeft,point,Mathf.Min(1,.12f+.18f*gait)));
            }

            // The part of this boot's sole that bears him, where it is drawn, or nothing while it is in the air.
            public Vector3? Support(bool rightBoot)
            {
                ref readonly var foot=ref rightBoot ? ref right : ref left;
                return !Bearing(foot) ? null :
                    Sole(foot,foot.Touch)+at[rightBoot ? Takes.FootR : Takes.FootL]-foot.Ankle;
            }

            // Across his shoulders: y goes up his spine and z to his back.
            public (Vector3 at,Quaternion turn) Load => (at[Chest]+Turn.Rot(turn[Chest],new Vector3(0,.19f,.1f))*stature,turn[Chest]);

            // How far the simulated point is ahead of him along his way.
            float Lag(Vector2 v)
            {
                float n=v.magnitude;
                return n<.01f ? 0 : Vector2.Dot((goal-root).Ground(),v)/n;
            }

            void Place(in Cue cue,Level level,Takes.Use use)
            {
                root=goal;
                yaw=cue.Facing+((use&(Takes.Use.Prone|Takes.Use.ProneAim))!=0 ? Slant : 0);
                turning=0;
                left=right=default;
                heft=heftSpeed=default;
                vaults=false;
                openL=openR=openLSpeed=openRSpeed=0;
                rides=0;
                drop=0;
                braced=walled=halts=lowers=false;
                (behind,rise)=(covered ? 1 : 0,covered ? riseTo : 0);
                behindSpeed=riseSpeed=risePush=riseLeft=0;
                riseTo=rise;
                down=cue.Fallen;
                if (clip>=0) crowd[clip]--;
                clip=-1;
                // Any moment of the right kind will do; men first seen together must differ.
                var spans=takes.Spans(use);
                if (spans.Length==0) spans=takes.Spans(Takes.Use.Idle);
                float best=float.MaxValue;
                int pick=0;
                for (int i=0;i<spans.Length;i++)
                {
                    float cost=Own(takes.Clips[spans[i].Clip].Key+31)+crowd[spans[i].Clip];
                    if (cost<best) { best=cost; pick=i; }
                }
                float into=Mathf.Lerp(spans[pick].From,spans[pick].To-1,Own(11));
                Cut(spans[pick].Clip,(into-takes.Clips[spans[pick].Clip].Start)/Takes.Fps,.3f);
                takes.Sample(clip,time,pose);
                strokes=0;
                grasp=0;
                // He is first seen as he comes out of the door.
                if (Escape(cue) || Descend(cue) || Climb(cue,level)) takes.Sample(clip,time,pose);
                else if (toils && Again(cue))
                {
                    // Whoever comes into view at work is in the middle of it.
                    if (fed!=2 && !Mends && cue.Job==0) time=Mathf.Lerp(takes.Acts[act].From,takes.Acts[act].To,Own(11))/Takes.Fps;
                    (pause,grasp)=(0,Grasped);
                    takes.Sample(clip,time,pose);
                }
                Array.Copy(pose.Local,shown,Takes.Bones);
                shownHips=pose.Hips;
                Array.Clear(gap,0,gap.Length);
                Array.Clear(gapSpeed,0,gapSpeed.Length);
                hipGap=hipGapSpeed=shiftGap=spinGap=default;
                shownShift=pose.GunShift;
                shownSpin=pose.GunTurn;
                haul=0;
                earlierDt=nextSearch=0;
                restClip=-1;
                Seize(cue);
            }

            void Choose(in Cue cue,Level level,Takes.Use use,bool moving,float speed)
            {
                float dt=cue.Dt;
                bool setDown=bears && !cue.Fresh && cue.Take!="Carry" && Patient?.InTransfer==true && !cue.Fallen;
                bears=cue.Take=="Carry" && cue.Climb>=1 && !cue.Fallen;
                if (Escape(cue) || Cross(cue) || Descend(cue) || Climb(cue,level)) return;
                var now=down ? Level.Down : LevelOf(pose.Held);
                if (level!=told)
                {
                    due=clock+(cue.ChangeLeft ?? Posture.ChangeTicks(StanceOf(now),StanceOf(level)))*Skirmish.Step;
                    told=level;
                }
                if (cue.Fallen && !down)
                {
                    down=true;
                    restClip=-1;
                    limp=0;
                    // From how he is drawn, which behind a wall is not how the take has him.
                    float high=earlierDt>0 ? (at[Hips].y-root.y)/stature : shownHips.y;
                    if (!Owner.Hit.FromProne && Strike(cue,high>.7f ? Level.Up : Level.Knee,speed)) return;
                }
                if (!cue.Fallen && down)
                {
                    down=false;
                    now=Level.Flat;
                    act=-1;
                    // How he slumped goes with him into what he does next.
                    for (int i=0;i<Takes.Bones;i++)
                        shown[i]=earlier[i]=Turn.Mul(Turn.Inv(i==Hips ? Turn.Yaw(yaw) : turn[Takes.Parents[i]]),turn[i]);
                    shownHips=earlierHips=Turn.Rot(Turn.Yaw(-yaw),at[Hips]-root)/stature;
                    if (Supine(pose) || front!=default) TurnOver();
                    else Cut(clip,time,.3f);
                    front=default;
                }
                // Finish rolling over or setting the patient down before starting another task.
                if ((Turning || Lowering) && !cue.Fallen && time*Takes.Fps<takes.Acts[act].To) return;
                if (setDown && Timed(cue,"lower",.2f)) { halts=false; press=1; return; }
                if (lowers) Lower(cue,level,speed);
                // He takes hold of the man and lifts him in the time the game gives him, however late he is first seen.
                string lift=down ? null : cue.Take switch
                {
                    "Drag" when cue.Climb<1=>cue.Cab ? "unload" : "lift",
                    "Carry" when cue.Climb<1=>"hoist",
                    "Board"=>"board",
                    "BoardStep"=>"board-step",
                    "BoardDuck"=>"board-duck",
                    "Leap"=>"leap",
                    "LeapLow"=>"leap-low",
                    _=>null
                };
                if (lift!=null)
                {
                    if (!lifts || act<0 || takes.Acts[act].Name!=lift) lifts=Timed(cue,lift,.3f);
                    if (lifts) { halts=false; return; }
                }
                // A boarding take measures the hips from the ground outside. The walk starts on deck.
                if (lifts && act>=0 && takes.Acts[act].Name is "board" or "board-step" or "board-duck")
                    shownHips=earlierHips=Turn.Rot(Turn.Yaw(-yaw),at[Hips]-goal)/stature;
                if (lifts) (lifts,act)=(false,-1);
                // Push by push over planted elbows and toes.
                if (runs>=0 && round.Rise<=0)
                {
                    if (!pivots) pivots=Timed(cue,"pivot",.25f,arc);
                    if (pivots) return;
                }
                else if (pivots) (pivots,act,nextSearch)=(false,-1,0);
                // Setting off, he is judged by the pace he is getting up to.
                float soon=speed+(speed>.05f ? .4f*Mathf.Max(0,Vector2.Dot(cue.Trend,cue.Velocity)/speed) : 0);
                bool willRun=soon>2.2f || early || cue.Take is "Run" or "Sprint";
                // Up again and told to stop, he stops, however he got up.
                if ((act<0 || sets && now==Level.Up) && Halt(cue,now,level,speed) && (moving || level==Level.Knee)) return;
                if (act>=0)
                {
                    if (labours && toils && craft=="bag") Restack(cue);
                    if (Mends && toils && treatment>=0 && (act==treatment || Again(cue))) return;
                    ref readonly var it=ref takes.Acts[act];
                    // Off he goes: whoever was only getting to his feet does it on the way.
                    string way=it.Name switch { "rise" or "rise-easy" or "kneel-walk" when willRun=>KneelRun, "rise" or "rise-easy" when speed>.3f=>"kneel-walk", "prone-rise" when speed>.3f=>ProneRun, _=>null };
                    bool late=way!=null && shownHips.y<.66f;
                    if (!late && time*Takes.Fps<it.To && Left>.06f && !Overtaken(it,level,moving) && !(rounds && moving) && !(leisure && !easy) && !(labours && (!toils || Offers(cue))) && !(easy && hears && it.Name is not ("sit" or "getup" or "rise-easy" or "kneel-easy" or "kneel-sit"))) return;
                    act=-1;
                    if (late && Begin(cue,way,.3f)) { nextSearch=.2f; return; }
                }
                if (down)
                {
                    if ((takes.Uses(Frame)&Takes.Use.Down)!=0) Rest(Takes.Use.Down);
                    return;
                }
                bool seated=now==Level.Knee && shownHips.y<.2f && use!=Takes.Use.Sit;
                if (now!=level || seated)
                {
                    string name=(now,level) switch
                    {
                        (Level.Up,Level.Knee)=>use switch { Takes.Use.Sit=>"sit", Takes.Use.Behind=>"shelter", _=>easy ? "kneel-easy" : "kneel" },
                        (Level.Up,Level.Flat)=>"prone",
                        (Level.Knee,_) when seated=>"getup",
                        (Level.Knee,Level.Up)=>willRun ? KneelRun : speed>.3f ? "kneel-walk" : easy ? "rise-easy" : "rise",
                        (Level.Knee,Level.Flat)=>"kneel-prone",
                        (Level.Flat,Level.Knee)=>"prone-kneel",
                        (Level.Flat,Level.Up)=>willRun || speed>.3f || wary>.4f && cue.Take=="Walk" ? ProneRun : "prone-rise",
                        _=>null
                    };
                    restClip=-1;
                    // On his stomach he comes round slowly, so with nobody firing at him he turns on his knee first.
                    if (first=name=="kneel-prone" && !moving && !covered && wary<=.4f && Round(cue,now)) return;
                    // With rounds coming in, the quickest way down, or up, is the best one.
                    float hurry=name is "prone" or "kneel-rush" or "prone-rush" ? 10*wary/Takes.Fps : 0;
                    if (name!=null && Begin(cue,name,.36f,hurry)) { nextSearch=.2f; return; }
                }
                if (!moving && !covered && (use&(Fronts|Takes.Use.Ease|Takes.Use.EaseKneel))!=0 && cue.Take!="Ride" && !(toils && heads) && Round(cue,level)) return;
                if (toils && !heads && Again(cue)) return;
                bool serves=(takes.Uses(Frame)&use)!=0 || (use&Kept)!=0 && Soon(use);
                if ((use&Kept)!=0)
                {
                    if (serves)
                    {
                        Rest(use);
                        if (easy && Occupy(cue)) return;
                        // After a while he shifts to another way of standing about, and soon if somebody beside him is just like him.
                        bool looks=(int)(2*held)!=(int)(2*(held+=dt));
                        if ((use is not (Takes.Use.Idle or Takes.Use.Ease) || held<7+9*Own(41+(int)(cue.Clock*.07f))) &&
                            !(looks && !fires && clock-shifted>4 && Doubled())) return;
                        shifted=clock;
                    }
                    // Coming to a halt, he finishes the step he is in first.
                    else if (use==Takes.Use.Idle && Soon(use,27)) { restClip=-1; return; }
                    held=0;
                    restClip=-1;
                    if (Match(cue,use,true,serves ? .7f : .45f)) Rest(use);
                    return;
                }
                restClip=-1;
                // While his way stays the same he looks again only now and then.
                bool turns=(cue.Velocity+cue.Trend*.1f-asked).sqrMagnitude>.06f || Mathf.Abs(Turn.Wrap(cue.Facing-askedWay))>.2f;
                nextSearch-=turns ? 3*dt : dt;
                // Nor does anybody change his step in mid-air, or at all while he has a man in tow: one pull is like the next.
                if (serves && Left>.1f && (nextSearch>0 || aloft>0 || use==Takes.Use.Drag)) return;
                if (Match(cue,use,!serves || Left<=.1f,.3f)) nextSearch=.3f+.15f*Own(5);
            }

            // Under fire he bursts out of it bent double. With nobody after him he straightens up as he goes.
            string KneelRun => wary>.4f ? "kneel-rush" : "kneel-run";
            string ProneRun => wary>.4f ? "prone-rush" : "prone-run";

            // Postures with a front, which he turns to whoever he fires at.
            const Takes.Use Fronts=Takes.Use.Idle|Takes.Use.Aim|Takes.Use.Kneel|Takes.Use.KneelAim|Takes.Use.Prone|Takes.Use.ProneAim;

            const float HeadRoom=1.1f;
            float turnTo;
            static bool AtWatch(in Cue cue) => cue.Take is "Stand" or "Crouch" or "Aim" or "KneelAim";
            static bool Scanning(in Cue cue) => cue.Watching || !cue.Aiming && AtWatch(cue);
            bool LookingAround(in Cue cue) => Scanning(cue) && !hears && !pointing && !shies && !toils;

            // Large heading changes need a step or a knee lift.
            bool Round(in Cue cue,Level level)
            {
                float off=Turn.Wrap(cue.Facing-yaw);
                if (level==Level.Flat || Mathf.Abs(off)<.5f) return false;
                // At rest the feet start as the head reaches its limit. A real aim takes precedence.
                if (LookingAround(cue) && (Mathf.Abs(off)<=HeadRoom || look*Mathf.Sign(off)<.95f*HeadRoom)) return false;
                if (cue.Aiming && Mathf.Abs(off)<=HeadRoom && BeyondReach(cue.Facing)==0) return false;
                string name=level==Level.Up ? "turn" : "kneel-turn";
                // Only a man about to shoot hurries it, more so if he has yet to lie down.
                float until=due;
                if (cue.Aiming || cue.Alert) due=clock+(Posture.TurnTicks(StanceOf(level),off*Mathf.Rad2Deg)+2)*Skirmish.Step;
                foreach (int a in takes.Named(name))
                {
                    ref readonly var it=ref takes.Acts[a];
                    against[a]=9*Mathf.Abs(Turned(it.Clip,it.From,it.To)-off);
                }
                bool begun=Begin(cue,name,.22f,0,true);
                due=Mathf.Max(due,until);
                if (begun) (turnTo,nextSearch)=(cue.Facing,.2f);
                return begun;
            }

            static Vector2 RootTravel((float x,float z,float yaw) from,(float x,float z,float yaw) to) =>
                new(to.x-from.x,to.z-from.z);

            float Turned(int clip,float from,float to) => takes.Root(clip,to/Takes.Fps).yaw-takes.Root(clip,from/Takes.Fps).yaw;

            // ------------------------------------------------------------ round on the ground

            // Use the same pivot for an ordered turn and for a local alignment. Positive arc turns right.
            Posture.Pivot round;
            float runs=-1,came,arc,share,pointed,points;
            bool ruled,mine,pivots;

            // Supported weapons need the body straight behind them.
            float Slant => tends || Gunner || Issued.AntiTankLauncher || Issued.HandWeapon==Siltline.Weapon.Marksman ? 0 : .21f+.14f*Own(107);
            float Barrels => Turn.Bearing(Turn.Rot(gun,Vector3.back).Ground());

            // The rules say when, which way and for how long: over his elbows, or up on a knee and down again. Until he is round he does not aim.
            void Swivel(ref Cue cue,ref Level level,ref Takes.Use use,bool moving)
            {
                bool was=ruled;
                ruled=cue.Pivot.Total>0;
                if (level!=Level.Flat || moving || down || cue.Fallen || cue.Evade.Total>0) { runs=-1; return; }
                // The facing in the cue is a tick behind the clock of the turn.
                float to=cue.Facing-(ruled && !cue.Aiming ? cue.Pivot.Degrees-cue.Pivot.Swept(cue.PivotAge-1) : 0)*Mathf.Deg2Rad;
                bool begins=ruled && (!was || runs<0 || cue.PivotAge<runs);
                if (begins) (round,mine)=(cue.Pivot,false);
                else if (runs<0 && act<0 && !ruled && !cue.Fresh && LevelOf(pose.Held)==Level.Flat)
                {
                    float off=Turn.Wrap(yaw-to-Slant)*Mathf.Rad2Deg;
                    if (begins=Mathf.Abs(off)>1.25f*Posture.Sweep) (round,mine)=(new Posture.Pivot(off,1,99),true);
                }
                if (begins)
                {
                    float whole=-round.Degrees*Mathf.Deg2Rad,most=1.1f*Count(round)*Posture.Sweep*Mathf.Deg2Rad;
                    came=cue.Fresh ? to+Slant-whole : yaw;
                    arc=Mathf.Clamp(whole+Turn.Wrap(to+Slant-came-whole),-most,most);
                    (runs,share,pivots,pointed)=(0,0,false,cue.Fresh ? came : Barrels);
                }
                if (runs<0) return;
                runs=ruled ? cue.PivotAge : runs+cue.Dt*Production.TicksPerSecond;
                points=to;
                if (mine) return;
                cue.Aiming&=runs>=round.Total;
                if (round.Rise==0) return;
                if (runs>=round.Total) { runs=-1; return; }
                (cue.Facing,cue.ChangeLeft)=runs<round.Rise ? (came,round.Rise-runs) : (to,round.Total-runs);
                if (runs<round.Rise+round.Turn) (level,use,cue.Prone)=(Level.Knee,Takes.Use.Kneel,false);
            }

            static int Count(in Posture.Pivot turn) => Mathf.CeilToInt(Mathf.Abs(turn.Degrees)/Posture.Sweep);

            // As many pushes as the rules count. Once they have him round he brings his elbows up in his own time.
            float Pushed(in Takes.Act it)
            {
                int count=Count(round);
                float whole=it.Mark-it.From,last=count-1+(it.Enter-it.From)/whole;
                float at=runs<round.Turn ? last*runs/round.Turn : last+(runs-round.Turn)*Skirmish.Step*Takes.Fps/whole;
                if (at>=count) (at,runs)=(count,-1);
                int k=Mathf.Min((int)at,count-1);
                float from=it.From+whole*((k+(int)(3*Own(109)))%Mathf.RoundToInt((it.To-it.From)/whole)),now=from+whole*(at-k);
                share=(k+Turned(it.Clip,from,now)/Turned(it.Clip,from,from+whole))/count;
                return now/Takes.Fps;
            }

            // With less far to go each push is as much smaller, and his rifle comes round with him.
            void Shorten(ref Cue cue)
            {
                float by=Mathf.Abs(arc)/(Count(round)*Posture.Sweep*Mathf.Deg2Rad);
                takes.Sample(clip,takes.Acts[act].From/(float)Takes.Fps,fresh);
                for (int i=0;i<Takes.Bones;i++) pose.Local[i]=Turn.Blend(fresh.Local[i],pose.Local[i],by);
                pose.Hips=Vector3.LerpUnclamped(fresh.Hips,pose.Hips,by);
                if (!mine) cue.Facing=pointed+share*(arc+Turn.Wrap(points-pointed-arc));
            }

            // Start walking as soon as the rising legs can support it.
            bool Overtaken(in Takes.Act it,Level level,bool moving) => !down && ((int)level!=it.Leaves && !(it.Name=="getup" && shownHips.y<.45f) && !(first && level==Level.Flat && wary<=.4f) ||
                moving && time*Takes.Fps>=it.Mark && it.Name is "rise" or "rise-easy" or "prone-rise" or "rope");

            // Whether somebody who has been near him for longer looks just as he does, joint for joint within a hand's breadth.
            static readonly int[] Outline={Chest,Head,Takes.ArmL,Takes.ForearmL,Takes.HandL,Takes.ArmR,Takes.ForearmR,Takes.HandR,Takes.ShinL,Takes.FootL,Takes.ShinR,Takes.FootR};
            float shifted=-9;
            bool Doubled()
            {
                foreach (var man in seen)
                {
                    if (man==this || man.restClip<0 || man.held<held || man.held==held && man.seed<seed || (man.root-root).sqrMagnitude>100) continue;
                    float off=0;
                    foreach (int i in Outline) off+=((at[i]-at[Hips])/stature-(man.at[i]-man.at[Hips])/man.stature).sqrMagnitude;
                    if (off<Outline.Length*.0049f) return true;
                }
                return false;
            }

            // Whether this take settles into it by itself in a moment.
            bool Soon(Takes.Use use,int within=15)
            {
                int f=Frame,end=Mathf.Min(f+within,takes.Clips[clip].Start+takes.Clips[clip].Count);
                for (;f<end;f++) if ((takes.Uses(f)&use)!=0) return true;
                return false;
            }

            // A kept posture breathes back and forth over the stretch where he stays in it.
            void Rest(Takes.Use use)
            {
                int first=takes.Clips[clip].Start,f=Frame-first;
                if (restClip!=clip || f<restFrom-3 || f>restTo+3)
                {
                    int lo=f,hi=f,last=takes.Clips[clip].Count-2;
                    while (hi<last && (takes.Uses(first+hi)&use)==0) lo=++hi;
                    while (lo>0 && (takes.Uses(first+lo-1)&use)!=0) lo--;
                    while (hi<last && (takes.Uses(first+hi+1)&use)!=0) hi++;
                    (restClip,restFrom,restTo)=(clip,lo,hi);
                }
                float at=time*Takes.Fps,room=Mathf.Min(8,.3f*(restTo-restFrom));
                if (at>restTo-room) way=-1;
                else if (at<restFrom+room) way=1;
            }

            // Which way he goes down follows the blow, his speed and how he was standing.
            bool Strike(in Cue cue,Level from,float speed)
            {
                var push=Turn.Rot(Turn.Yaw(-yaw),cue.Push);
                push.y=0;
                var going=push*1.1f+Turn.Rot(Turn.Yaw(-yaw),cue.Velocity.World(0));
                // Whoever falls behind a wall comes to lie on his side of it.
                bool walls=behind>.1f;
                var wall=Turn.Ahead(stance-yaw);
                foreach (int a in takes.Named("fall"))
                {
                    ref readonly var it=ref takes.Acts[a];
                    float cost=LevelOf(takes.Flags(takes.Clips[it.Clip].Start+it.From))==from ? 0 : 60;
                    var o=takes.Root(it.Clip,Mathf.Max(0,it.From-6)/(float)Takes.Fps);
                    var b=takes.Root(it.Clip,it.From/(float)Takes.Fps);
                    float was=RootTravel(o,b).magnitude*Takes.Fps/Mathf.Max(1,Mathf.Min(6,it.From));
                    cost+=5*Mathf.Abs(was-speed);
                    var e=takes.Root(it.Clip,it.To/(float)Takes.Fps);
                    var way=Turn.Rot(Turn.Yaw(-b.yaw),RootTravel(b,e).World(0));
                    if (going.sqrMagnitude>.04f && way.sqrMagnitude>.01f) cost+=6*(1-Vector3.Dot(going.normalized,way.normalized));
                    cost+=25*Mathf.Max(0,way.magnitude*stature-fell-.1f);
                    if (walls)
                    {
                        takes.Sample(it.Clip,it.To/(float)Takes.Fps,fresh);
                        cost+=400*Mathf.Max(0,Extent(fresh,way,e.yaw-b.yaw,wall)-space);
                    }
                    against[a]=cost;
                }
                return Begin(cue,"fall",.22f,0,true);
            }

            // How far this pose reaches along a direction, all seen from where he starts.
            float Extent(Takes.Pose pose,Vector3 from,float turned,Vector3 along)
            {
                float far=0;
                for (int i=0;i<Takes.Bones;i++)
                {
                    int p=Takes.Parents[i];
                    probeTurn[i]=i==0 ? Turn.Mul(Turn.Yaw(turned),pose.Local[0]) : Turn.Mul(probeTurn[p],pose.Local[i]);
                    probe[i]=i==0 ? from+Turn.Rot(Turn.Yaw(turned),pose.Hips) : probe[p]+Turn.Rot(probeTurn[p],Takes.Offsets[i]);
                    far=Mathf.Max(far,Vector3.Dot(probe[i],along));
                }
                return far+.1f;
            }
            static readonly Vector3[] probe=new Vector3[Takes.Bones];
            static readonly Quaternion[] probeTurn=new Quaternion[Takes.Bones];

            // Keep hips near the simulated hit position even when the take drives the first steps.
            void Go(in Cue cue,Vector3 move,Vector3 along,Level level)
            {
                float dt=cue.Dt;
                if (dt<=0) return;
                along.y=move.y=root.y=0;
                root+=down || act>=0 && sets ? move : along;
                var err=goal-root;
                err.y=0;
                float far=err.magnitude,room=down ? fell : act>=0 ? .2f : .1f;
                if (far>1e-4f)
                {
                    bool still=act<0 && cue.Velocity.sqrMagnitude<.1f;
                    if (!still) shuffles=false;
                    else if (far>(walled ? .02f : .08f)) shuffles=true;
                    else if (far<.02f) shuffles=false;
                    float pull=down ? 0 : !still ? 4*far : shuffles ? level==Level.Flat ? .12f : .32f : 0,over=far/room;
                    over*=over;
                    // Once he has fallen nothing moves him but whoever drags him.
                    float held=!down || along!=Vector3.zero ? 1 : act>=0 ? Mathf.Clamp01((takes.Acts[act].To-time*Takes.Fps)/12) : 0;
                    root+=err*(Mathf.Min(far,(pull+6*over*over*held)*dt)/far);
                }
            }

            void Face(in Cue cue,float moved,Level level)
            {
                float dt=cue.Dt;
                if (Lowering) { turning=0; return; }
                if (Rolling) { if (evading) yaw=cue.Facing; turning=0; return; }
                if (down || dt<=0) return;
                if (pivots) { yaw=came+arc*share; return; }
                float go=Mathf.Max(moved/dt,cue.Velocity.magnitude);
                bool lies=level==Level.Flat && go<=.35f;
                if (lies && act<0 && LevelOf(pose.Held)==Level.Flat) return;
                float off=Turn.Wrap(cue.Facing+(lies ? Slant : 0)-yaw);
                if (act>=0 && rounds)
                {
                    if (LookingAround(cue)) off=Turn.Wrap(turnTo-yaw);
                    // The movement turns him. What it lacks or has too much is spread over all of it.
                    float to=takes.Acts[act].To,left=Mathf.Max(dt,(to/Takes.Fps-time)/Mathf.Max(rate,.5f));
                    yaw+=Mathf.Clamp(Turn.Wrap(off-Turned(clip,time*Takes.Fps,to))*(dt/left),-2*dt,2*dt);
                    return;
                }
                // At work he turns between two strokes, not with the hammer over the stake.
                if (toils && heads || labours && (Other!=Kit.None || Mathf.Abs(off)>=.5f)) return;
                if (!covered && cue.Velocity.sqrMagnitude<=.25f*.25f && (LookingAround(cue) ||
                    cue.Aiming && AtWatch(cue) && act<0 && Mathf.Abs(off)<=HeadRoom && BeyondReach(cue.Facing)==0))
                {
                    // Only the recorded step turns a planted sentry. Do not swivel him under it.
                    turning=0;
                    return;
                }
                float turns=FreeTurn(cue,off,level,go,shownHips.y,act>=0,dt,ref turning);
                yaw+=tows ? Mathf.Clamp(turns,-2*dt,2*dt) : turns;
            }

            static float FreeTurn(in Cue cue,float off,Level level,float go,float hips,bool acting,float dt,ref float turning)
            {
                if (go<=.35f && Scanning(cue) && turning==0 && Mathf.Abs(off)<=HeadRoom) return 0;
                if (go>.35f || acting || Mathf.Abs(off)>(level==Level.Up ? .3f : .4f)) turning=1;
                else if (Mathf.Abs(off)<.04f) turning=0;
                if (turning<=0) return 0;
                // On his stomach nobody spins, whether he crawls or not.
                float quick=hips<.35f && level==Level.Flat ? go>.35f ? 1.9f : .9f : go>.35f ? 5 : level==Level.Up ? 2.6f : 1.8f;
                return Mathf.Clamp(off*(1-Mathf.Exp(-dt/(go>.35f ? .2f : .28f))),-quick*dt,quick*dt);
            }

            // Eyes lead the rifle, which must settle before the shot. The hips follow last.
            float swept,sweptSpeed,sweptPush,sweptLeft,sweptTo;
            bool sights;
            Vector3 Eyes;

            void Sweep(ref Cue cue,Level level)
            {
                Eyes=cue.Aim;
                if (!cue.Aiming || cue.Aim.sqrMagnitude<.5f) { sights=false; sweptLeft=0; return; }
                float to=Turn.Bearing(cue.Aim.Ground());
                // He raises it from the way he faces, or lying from where it points already.
                if (!sights || cue.Fresh) (sights,swept,sweptSpeed,sweptPush,sweptLeft)=(true,cue.Fresh ? to : level==Level.Flat ? Barrels : Heading(turn[Chest]),0,0,0);
                float start=sweptLeft<=0 ? swept : sweptTo;
                bool other=Mathf.Abs(Turn.Wrap(to-start))>.14f;
                sweptTo=other ? swept+Turn.Wrap(to-swept) : start+Turn.Wrap(to-start);
                if (other) sweptLeft=Mathf.Max(.1f,(Posture.TurnTicks(StanceOf(level),(sweptTo-swept)*Mathf.Rad2Deg)-1)*Skirmish.Step);
                Heave(ref swept,ref sweptSpeed,ref sweptPush,ref sweptLeft,sweptTo,cue.Dt);
                cue.Aim=Turn.Rot(Turn.Yaw(swept-to),cue.Aim);
            }

            static Stance StanceOf(Level level) => level switch { Level.Up=>Stance.Stand, Level.Knee=>Stance.Crouch, _=>Stance.Prone };

            // His rifle is round before his hips are, but no further than his back lets it.
            float BeyondReach(float bearing)
            {
                float off=Turn.Wrap(bearing-Heading(turn[Hips]));
                bool prone=shownHips.y<.35f && LevelOf(pose.Held)==Level.Flat;
                return Mathf.Clamp(off,prone ? -.9f : -1.22f,prone ? .9f : .87f)-off;
            }

            Vector3 Led(Vector3 aim)
            {
                float by=BeyondReach(Turn.Bearing(aim.Ground()));
                return by==0 ? aim : Turn.Rot(Turn.Yaw(by),aim);
            }

            // What the take shows now, plus what is left of the last change.
            void Blend(float dt)
            {
                Array.Copy(shown,earlier,Takes.Bones);
                earlierHips=shownHips;
                earlierDt=dt;
                since+=dt;
                Fade(since,calm,out float keep,out float carry);
                for (int i=0;i<Takes.Bones;i++)
                    shown[i]=keep==0 && carry==0 ? pose.Local[i] : Turn.Mul(Turn.Exp(gap[i]*keep+gapSpeed[i]*carry),pose.Local[i]);
                shownHips=pose.Hips+hipGap*keep+hipGapSpeed*carry;
                shownShift=pose.GunShift+shiftGap*keep;
                shownSpin=pose.GunTurn+spinGap*keep;
            }

            // The smoothest way for a difference, and the speed it had, to end in a set time.
            static void Fade(float age,float span,out float keep,out float carry)
            {
                float u=age/span;
                if (u>=1) { keep=carry=0; return; }
                float c=u*u*u;
                keep=1-c*(10-u*(15-6*u));
                carry=age-c*(6-u*(8-3*u))*span;
            }

            // ------------------------------------------------------------ legs

            // Level boot: x to his left, y down the instep, z up it.
            internal static readonly Quaternion FootBind=Turn.Unit(Turn.Basis(Vector3.right,
                new Vector3(0,-.466f,-.885f).normalized,new Vector3(0,.885f,-.466f).normalized));
            static readonly Quaternion SoleBind=Turn.Inv(FootBind);

            Vector3 ChildAt(int parent,int child) => at[parent]+Turn.Rot(turn[parent],Takes.Offsets[child])*stature;

            void Join(int joint) => at[joint]=ChildAt(Takes.Parents[joint],joint);

            void Skeleton(in Quaternion face)
            {
                turn[Hips]=Turn.Mul(face,shown[Hips]);
                at[Hips]=root+Turn.Rot(face,shownHips)*stature;
                for (int i=1;i<Takes.Bones;i++)
                {
                    int p=Takes.Parents[i];
                    turn[i]=Turn.Mul(turn[p],cast>.003f ? Laid(i) : shown[i]);
                    at[i]=ChildAt(p,i);
                }
            }

            void Stand(in Cue cue,float dt)
            {
                var face=Turn.Yaw(yaw);
                float flat=Mathf.Clamp01((.55f-shownHips.y)/.3f);
                if (flat>0 && cue.Ground!=null && !cue.Tight)
                    face=Turn.Mul(Turn.Blend(Turn.None,Owner.ProneTilt(cue.Ground),flat),face);
                Skeleton(face);
                if (vaults) Shift(new Vector3(0,(cue.Grip.y-root.y-Crest*stature)*Over(cue.Climb),0));
                // The takes go up as far as one tailgate and one sill (GATE and SILL in work.py). This one is higher or lower.
                if (Boards(cue)) Shift(new Vector3(0,(cue.ClimbHeight-(cue.Take=="Board" ? GateHeight : StepHeight)*stature)*Mathf.SmoothStep(0,1,(cue.Climb-.12f)/.3f),0));
                // Tall or short, he has the rope where it hangs.
                if (cue.Take=="Rope") Shift((cue.Grip-root-Turn.Ahead(yaw)*(Laws.RopeGrip*stature)).Ground().World(0)*Mathf.Clamp01(20*(1-cue.Climb)));
                bool up=LevelOf(pose.Held)==Level.Up;
                carry=at[Hips];
                if (FreeBoots) { left=right=default; return; }
                // Crouched he comes up as far as his leg needs to get over somebody.
                Follow(ref taller,ref tallerSpeed,down ? 0 : Mathf.Min(Mathf.Max(left.Short,right.Short),Mathf.Max(0,Tallest*stature+root.y-at[Hips].y)),.05f,dt);
                left.Short=right.Short=0;
                if (taller>.001f) Shift(new Vector3(0,taller,0));
                Brace(cue);
                Bear(cue,dt);
                Plan(ref left,cue,Takes.LegL,(pose.Held&3)!=0 || left.Stays,up,dt,right,spotL);
                // The other may just have left the ground.
                Plan(ref right,cue,Takes.LegR,(pose.Held&12)!=0 || right.Stays || gait<2.2f && left.Stepping && Stands(right) && Lasts(Takes.LegR,right,cue.Velocity)>0,up,dt,left,spotR);
                Reach();

                Shelter(cue,dt);
                // Keep the pelvis over the supporting boot without locking the knee.
                var over=Vector3.zero;
                if (up && left.Stepping!=right.Stepping)
                {
                    ref readonly var stays=ref left.Stepping ? ref right : ref left;
                    if (stays.Planted) over=(stays.At-at[Hips].Ground()).World(0)*(.3f*(1-behind)*Mathf.Sin(Mathf.PI*(left.Stepping ? left.Step : right.Step)));
                }
                else if (lowers) over=aside.World(0);
                else if ((up ? act<0 : LevelOf(pose.Held)==Level.Knee) && !braced && gait<.6f && Stands(left) && Stands(right))
                    over=Vector3.ClampMagnitude((left.At-left.Wants+right.At-right.Wants).World(0)*.5f,.1f*stature);
                if (cue.Snow || cue.Cold || waitingInCold>0 || stamp>0 || left.WinterLift+right.WinterLift>0)
                    WinterStep(cue,ref over);
                sway=Vector3.Lerp(sway,over,1-Mathf.Exp(-14*dt));
                Follow(ref duck,ref duckSpeed,down || vaults || ropes ? 0 : Mathf.Max(cue.Flinch,shock),.06f,dt);
                // Over a wound he ducks from the waist. His planted knee carries the reach.
                Shift(Mends ? sway : sway+new Vector3(0,(up ? -.11f : -.05f)*duck*(1-behind)*stature,0));
                if (!up && !down && behind<.5f) Kneel(cue,at[Takes.ShinL].y<at[Takes.ShinR].y ? Takes.LegL : Takes.LegR);
                float need=Mathf.Max(Strain(Takes.LegL,ref left,cue.Velocity),Strain(Takes.LegR,ref right,cue.Velocity));
                drop=need>drop ? Mathf.MoveTowards(drop,need,1.3f*dt) : Mathf.Lerp(drop,need,1-Mathf.Exp(-9*dt));
                if (drop>0) Shift(new Vector3(0,-drop,0));
                Weigh(dt);
                folded=Mathf.Clamp01((Bent()-.3f)/.5f)*Mathf.Clamp01((shownHips.y-.45f)/.2f)*(1-behind);
            }

            // Fix the kneeling shin length and move the hips to keep the lower knee grounded.
            void Kneel(in Cue cue,int hip)
            {
                float a=Takes.Thigh*stature,b=Takes.Shin*stature,high=at[hip+1].y;
                float w=Mathf.Clamp01((.22f*stature+root.y-high)/(.06f*stature))*Mathf.Clamp01((shownHips.y-.14f)/.06f)*(1-behind);
                ref readonly var foot=ref hip==Takes.LegL ? ref left : ref right;
                // On a planted knee the boot can pivot or lift without releasing the shin.
                if (w<=0 || !Stands(foot) && LevelOf(pose.Held)!=Level.Knee) return;
                // Blending the kneel into the dressing can sweep the supporting knee below the floor.
                if (cue.Take=="Help")
                {
                    float pad=Floor(cue,at[hip+1])+KneePad*stature;
                    if (high<pad) { Shift(Vector3.up*(pad-high)); high=pad; }
                }
                var to=at[hip+1]-foot.Ankle;
                float rise=high-foot.Ankle.y;
                to.y=0;
                if (to.sqrMagnitude<1e-4f || Mathf.Abs(rise)>=b) return;
                var knee=foot.Ankle+to.normalized*Mathf.Sqrt(b*b-rise*rise)+Vector3.up*rise;
                Shift(Vector3.ClampMagnitude(knee+(at[hip]-knee).normalized*a-at[hip],.12f*stature)*w);
                // And that way his leg folds.
                Vector3 along=(foot.Ankle-at[hip]).normalized,thigh=knee-at[hip],fold=Vector3.Cross(along,thigh-along*Vector3.Dot(thigh,along)).normalized;
                if (fold!=default) turn[hip]=Turn.Limb(Vector3.Lerp(Turn.Rot(turn[hip],Vector3.right),fold,w),thigh.normalized);
            }

            // Equipment lags the hips when accelerating and compresses the stance on landing.
            Vector3 heft,heftSpeed,rode,ridden;
            int rides;
            void Weigh(float dt)
            {
                if (dt<=0) return;
                var pace=(at[Hips]-rode)/dt;
                if (rides>1) heftSpeed-=Vector3.ClampMagnitude(pace-ridden,1.5f);
                (rode,ridden,rides)=(at[Hips],pace,Mathf.Min(rides+1,2));
                for (float t=dt;t>0;t-=.008f)
                {
                    float h=Mathf.Min(t,.008f);
                    heftSpeed-=(heft*620+heftSpeed*27)*h;
                    heft+=heftSpeed*h;
                }
                heft=Vector3.ClampMagnitude(heft,.06f);
            }

            // ------------------------------------------------------------ under fire

            // Rise runs from hidden (0) to firing over cover (1).
            float wary,behind,behindSpeed,rise,riseSpeed,edge,space,peep=.5f;
            float risePush,riseLeft,riseTo;
            int looks;
            bool covered,fires,climbs,early;
            // Covering up from a grenade, and what a burst nearby has knocked out of him.
            float dread,dreadSpeed,noticed,shock;
            float bombWay;
            Vector3 knock,knockSpeed;
            bool shies;

            // Stay low under fire except to peek or shoot.
            void Guard(ref Cue cue,ref Level level,ref Takes.Use use,bool moving,float speed)
            {
                float dt=cue.Dt;
                // Ordered to run, he runs like a man who expects to be shot at.
                float fear=Mathf.Max(cue.Danger,Mathf.InverseLerp(4.6f,5.1f,gait));
                wary=cue.Fresh ? fear : Mathf.MoveTowards(wary,fear,dt*(fear>wary ? 5 : .5f));
                if (use==Takes.Use.Go && wary>.4f) use=Takes.Use.Low;
                else if (use==Takes.Use.Go && wary<.15f && !cue.Alert) use=Takes.Use.Calm;
                // He takes to a wall he stands at or is about to, not each time he slows down beside one.
                bool rests=covered || speed<.3f || Vector2.Dot(cue.Trend,cue.Velocity)<-2*speed*speed;
                covered=rests && cue.Edge>.6f*stature && cue.Edge<1.5f*stature && !cue.Prone && !cue.Fallen && !cue.Hauled &&
                    cue.Take is not ("Drag" or "Carry" or "Help" or "Dive" or "Crawl" or "Dig" or "Build" or "Work" or "Ride");
                if (covered) { (level,use)=(Level.Knee,Takes.Use.Behind); (edge,space)=(cue.Edge,cue.Gap/stature); }
                if (cue.Dust>0 || windBrace>0) Dust(ref cue,moving);
                Relax(ref cue,ref level,ref use);
                Shy(ref cue,ref level,ref use,speed);
                Toil(ref cue,ref level,ref use,moving);
                // He knows when the others will cover him, and is off the ground when it is his turn.
                early=cue.Prone && !moving && cue.Swap>=0 && cue.Swap<.42f+.16f*Own(71) && !shies && !cue.Fallen;
                if (early) (level,use,cue.Aiming)=(Level.Up,Takes.Use.Low,false);

                // Cover decides when he can look. Only the height needed to see over this lip is local.
                fires=cue.Shot || cue.Aiming && cue.Reload>=cue.ReloadSpan;
                float goal=fires ? 1 : pointing ? .8f : cue.Exposed && cue.Reload>=cue.ReloadSpan ? peep : 0;
                if (cue.Throw>=0 && cue.Throw<Release+.25f) goal=.9f;
                // Whoever has a round to fire this moment flinches but stays up for it.
                if (shies || !fires && Mathf.Max(cue.Flinch,shock)>.3f) goal=0;
                climbs=fires && goal>.9f;
                if (Mathf.Abs(goal-riseTo)>.05f || riseLeft<=0 && goal!=rise)
                {
                    float far=Mathf.Abs(goal-rise),span=Mathf.Sqrt(far)*(shies ? .32f : fires ? .43f : goal>.05f ? .8f+.3f*Own(59) : .5f+.12f*Own(59));
                    // On his way there already, he does not shoot past it.
                    if (riseSpeed*(goal-rise)>0) span=Mathf.Min(span,2.2f*far/Mathf.Abs(riseSpeed));
                    (riseTo,riseLeft)=(goal,Mathf.Max(.12f,span));
                    float most=6*Mathf.Max(far,.1f)/(riseLeft*riseLeft);
                    risePush=Mathf.Clamp(risePush,-most,most);
                }
                Heave(ref rise,ref riseSpeed,ref risePush,ref riseLeft,goal,dt);
            }

            // A shot can be legal on the first still tick, so raise the rifle during braking.
            void Ready(ref Cue cue,float speed)
            {
                if (cue.Aiming || !cue.Primed || cue.Means.sqrMagnitude<.5f || cue.Throw>=0 && cue.Throw<Release+.1f) return;
                float brakes=-Vector2.Dot(cue.Trend,cue.Velocity);
                if (speed>2 && speed*speed>.5f*brakes) return;
                (cue.Aiming,cue.Aim,cue.Facing)=(true,cue.Means,Turn.Bearing(cue.Means.Ground()));
                // A report and a sighting use the same stance. Losing sight need not start a new take.
                cue.Take=cue.Take switch { "Stand"=>"Aim", "Crouch"=>"KneelAim", "Prone"=>"ProneAim", _=>cue.Take };
            }

            // ------------------------------------------------------------ with nobody after them

            // Rest actions that preserve posture only need to animate the hands.
            const Takes.Use Any=Takes.Use.Ease|Takes.Use.EaseKneel|Takes.Use.Sit;
            static readonly (string act,Takes.Use from,Takes.Use to,float seldom,bool leads)[] Pastimes={
                ("drink",Any,0,.1f,false), ("mag",Any,0,.1f,false), ("wipe",Any,0,.25f,false), ("sling",Any,0,.15f,false),
                ("radio",Any,0,-.9f,true), ("show",Any,0,-.6f,true), ("map",Takes.Use.EaseKneel,Takes.Use.EaseKneel,-.7f,true),
                ("boot",Takes.Use.EaseKneel,Takes.Use.Ease,.35f,false), ("kneel-easy",Takes.Use.Ease,Takes.Use.EaseKneel,.4f,false),
                ("rise-easy",Takes.Use.EaseKneel,Takes.Use.Ease,.4f,false), ("sit",Takes.Use.Ease,Takes.Use.Sit,.6f,false),
                ("kneel-sit",Takes.Use.EaseKneel,Takes.Use.Sit,.5f,false), ("getup",Takes.Use.Sit,Takes.Use.Ease,.5f,false) };
            // When anybody last began each of them.
            static readonly float[] lately=new float[Pastimes.Length];
            Takes.Use ease=Takes.Use.Ease;
            readonly int place;
            float idle;
            bool easy,leisure;

            static int PlaceOf(int key) => (key%6+6)%6;
            static Takes.Use FirstRest(int place) => place switch
                { 1 or 4=>Takes.Use.EaseKneel, 3=>Takes.Use.Sit, _=>Takes.Use.Ease };
            static bool AtEase(in Cue cue,Takes.Use use) => use==Takes.Use.Idle &&
                cue.Take is "Stand" or "Signal" && !cue.Alert && !cue.Ordered && !cue.Called && !cue.Tight;

            float windBrace,windSide;
            bool sheltering;

            void Dust(ref Cue cue,bool moving)
            {
                if (cue.Dust<=0 || cue.Alert || cue.Aiming || cue.Shot || cue.Means!=default || cue.Danger>0 ||
                    cue.Bomb!=default || cue.Flinch>0 || cue.ReloadSpan>0 || cue.Called || cue.Tight || cue.Fallen ||
                    cue.Take is not ("Stand" or "Crouch" or "Walk" or "CrouchWalk" or "Run") ||
                    wary>=.15f || Owner.Pinned || pointing || !freeHand)
                {
                    windBrace=cue.Dust=0;
                    return;
                }
                // Time from the front crossing his boots, independent of camera cuts and local swirls.
                cue.DustAge-=Own(1841)*ShoulderTime;
                cue.Dust*=Mathf.SmoothStep(0,1,cue.DustAge/(2*GripTime));
                if (windBrace==0 || cue.Fresh) windSide=Mathf.Sign(Vector3.Dot(Turn.Rot(Turn.Yaw(cue.Facing),Vector3.right),Battlefield.Breeze));
                float stand=moving ? 0 : cue.Dust;
                windBrace=cue.Fresh ? stand : Mathf.MoveTowards(windBrace,stand,cue.Dt/(2*GripTime));
            }

            // Nobody to fight, nowhere to go: he stands, kneels or sits as he likes.
            void Relax(ref Cue cue,ref Level level,ref Takes.Use use)
            {
                bool was=easy;
                easy=wary<.15f && !stows && AtEase(cue,use);
                hears=(heard-=cue.Dt)<0 && heard>-Listens && easy;
                if (!easy) { sheltering=false; return; }
                // Men of one squad first seen together are not all on their feet.
                if (cue.Fresh) ease=cue.Rest!=0 ? cue.Rest : FirstRest(place);
                else if (!was) ease=Takes.Use.Ease;
                if (cue.Fresh || !was) idle=.5f+4.5f*Own(33);
                if (cue.Fresh) sheltering=false;
                if (cue.Dust>0 && cue.ByWall && cue.DustAge>4*GripTime && ease==Takes.Use.Ease)
                {
                    ease=Takes.Use.EaseKneel;
                    sheltering=true;
                }
                if (sheltering && cue.Dust==0)
                {
                    ease=Takes.Use.Ease;
                    sheltering=false;
                }
                if (cue.Dust>0) idle=RestInterval;
                else if (act<0 && task<0) idle-=cue.Dt;
                (level,use)=(ease==Takes.Use.Ease ? Level.Up : Level.Knee,ease);
                // What he hears behind him he turns to, unless he sits.
                float off=Turn.Wrap(heardWay-cue.Facing);
                if (hears && ease!=Takes.Use.Sit && Mathf.Abs(off)>1.3f) cue.Facing+=off-Mathf.Sign(off)*1.1f;
            }

            float waitingInCold,stamp;
            const float RestInterval=25;
            const float Print=Laws.Ground.PrintCm*.01f;
            static readonly float DropTime=Mathf.Sqrt(2*Print/Shell.Gravity);

            void WinterStep(in Cue cue,ref Vector3 over)
            {
                // The walk already shortens with ground speed. Lift only the swinging boot
                // by the depth of a print, leaving the take's toe-off and touchdown intact.
                left.WinterLift=ClearSnow(left,3,cue);
                right.WinterLift=ClearSnow(right,12,cue);
                if (!cue.Cold || cue.Fresh || !easy || hears || cue.Aiming || cue.Shot || cue.Means!=default ||
                    cue.Danger>0 || cue.Flinch>0 || cue.Bomb!=default || cue.Take!="Stand")
                {
                    waitingInCold=stamp=0;
                    return;
                }
                waitingInCold+=cue.Dt;
                if (stamp==0) return;
                if (!Stands(left) || !Stands(right) || act>=0 || task>=0)
                {
                    stamp=0;
                    return;
                }
                // Shift onto the supporting leg, lift the other, let it drop and settle.
                bool liftLeft=Own(1841)<.5f;
                var planted=liftLeft ? right.At : left.At;
                stamp=Mathf.Max(0,stamp-cue.Dt);
                float t=7-stamp/DropTime;
                over=Vector3.Lerp(over,(planted-at[Hips].Ground()).World(0),Mathf.SmoothStep(0,1,Mathf.Min(t,7-t)/2));
                ref var boot=ref liftLeft ? ref left : ref right;
                boot.WinterLift=Print*(t<4 ? Mathf.SmoothStep(0,1,(t-2)/2) : Mathf.Max(0,1-(t-4)*(t-4)));
            }

            float ClearSnow(in Foot foot,int mask,in Cue cue)
            {
                float change=Print*cue.Dt/DropTime;
                if (!cue.Snow) return Mathf.Max(0,foot.WinterLift-change);
                if (Stands(foot) || foot.Touch!=0 || foot.Stepping && foot.Passes) return 0;
                float untilPlant=foot.Stepping ? foot.Remaining : Lands(mask,foot.Spent);
                return Mathf.Min(foot.WinterLift+change,Mathf.SmoothStep(0,Print,untilPlant/DropTime));
            }

            // Now and then he does something the others are not doing, and then nothing for a while.
            bool Occupy(in Cue cue)
            {
                if (idle>0 || hears || task>=0) return false;
                int now=(int)(cue.Clock*2),chosen=-1;
                idle=1.5f+3.5f*Own(1300+now);
                if (cue.Cold && ease==Takes.Use.Ease && waitingInCold>RestInterval*(1+Own(1840)) && Bearing(left) && Bearing(right))
                {
                    waitingInCold=0;
                    stamp=7*DropTime;
                    return true;
                }
                float best=1.6f;
                for (int i=0;i<Pastimes.Length;i++)
                {
                    var it=Pastimes[i];
                    if ((it.from&ease)==0 || it.leads && !cue.Leads) continue;
                    float ago=clock-lately[i],cost=Own(1400+now+37*i)+it.seldom+(lately[i]>0 && ago is >=0 and <RestInterval ? 1.2f-ago/RestInterval : 0);
                    if (cost<best) (best,chosen)=(cost,i);
                }
                if (chosen<0) return false;
                lately[chosen]=clock;
                if (Pastimes[chosen].to!=0 && Begin(cue,Pastimes[chosen].act,.7f)) { (ease,leisure)=(Pastimes[chosen].to,true); return true; }
                if (Pastimes[chosen].act=="show") Point((Own(1500+now)-.5f)*1.6f);
                else if (Pastimes[chosen].to==0) Handle(Pastimes[chosen].act);
                return false;
            }

            // A shot somewhere: as soon as he has noticed it his head goes round to it.
            float heard=-9,heardWay;
            bool hears;
            float Listens => 1.7f+1.8f*Own(96);
            public void Hear(Vector3 from,float delay)
            {
                float way=Turn.Bearing((from-root).Ground());
                float due=delay+.236f+.2f*(Own(95)-.5f); // Head onset to a sound: 236 ms, deviation 57 ms.
                // Burst after burst must not swing him back and forth: the first is still on its way to him,
                if (heard>0) { heard=Mathf.Min(heard,due); return; }
                // or he is looking already, and holds still while the fire goes on over there. Elsewhere waits its turn.
                if (heard>-Listens)
                {
                    if (Mathf.Abs(Turn.Wrap(way-heardWay))<1) heard=-.001f;
                    return;
                }
                (heard,heardWay)=(due,way);
            }

            // Turn away and shield the face after the visual reaction delay (275 ± 37 ms).
            void Shy(ref Cue cue,ref Level level,ref Takes.Use use,float speed)
            {
                float dt=cue.Dt;
                shock=Mathf.MoveTowards(shock,0,dt*1.8f);
                if (startle>0 && (cringes-=dt)<=0) (shock,startle)=(Mathf.Max(shock,startle),0);
                Follow(ref knock,ref knockSpeed,Vector3.zero,.1f,dt);
                noticed=cue.Fuse<8 ? noticed+dt : 0;
                shies=noticed>.275f+.13f*(Own(87)-.5f) && cue.Fuse>-(.4f+.9f*Own(88)) && !cue.Fallen && !cue.Hauled;
                if (noticed>0) bombWay=Turn.Bearing(cue.Bomb-root.Ground());
                Follow(ref dread,ref dreadSpeed,shies ? 1 : 0,shies ? .05f : .16f,dt);
                if (!shies || cue.Evade.Total>0 || covered || speed>.7f || cue.Tight || cue.Take is "Drag" or "Carry" or "Help") return;
                var away=cue.Point-cue.Bomb;
                if (away.sqrMagnitude<.01f) away=-Turn.Ahead(yaw).Ground();
                cue.Aiming=false;
                // Whoever lies already only buries his face.
                if (LevelOf(pose.Held)==Level.Flat) { (level,use,cue.Facing)=(Level.Flat,Takes.Use.Prone,yaw-Slant); return; }
                cue.Facing=Turn.Bearing(away)+(Own(89)-.5f)*.9f;
                // Farthest from it, a few only drop to a knee behind their arm.
                (level,use)=away.magnitude>5 && Own(90)<.35f ? (Level.Knee,Takes.Use.Kneel) : (Level.Flat,Takes.Use.Prone);
            }

            // A burst nearby: it knocks him away from it and, once his neck has had the 60 ms it needs, makes him pull his head in.
            float startle,cringes;
            public void Jolt(Vector2 away,float force)
            {
                if (down || force<=0) return;
                if (startle<=0) cringes=.06f;
                startle=Mathf.Max(startle,Mathf.Min(1,1.3f*force));
                knockSpeed+=away.World(0)*(9*force);
            }

            // ------------------------------------------------------------ at work

            // Where he works on a wounded man, and from where. With rounds coming in he does it lying down.
            bool mends,tends;
            // The way he faces there, the wound it was chosen for, and how far that puts him from his own place.
            float across;
            Vector2 wounded,beside;
            bool OnBelly => LevelOf(pose.Held)==Level.Flat;
            void Tend(ref Cue cue)
            {
                bool was=mends && !cue.Fresh,lay=tends;
                // The patient is posed first. An upright casualty still needs the standing reach.
                mends=cue.Take=="Help" && Patient!=null && (Patient.Hit.Fallen || Patient.Act.Lying);
                (tends,limbGrip)=(mends && cue.Prone,null);
                treatment=-1;
                var want=Vector2.zero;
                if (mends)
                {
                    bool turned=Patient.Act.front!=default;
                    if (Patient.Hit.Site is Laws.Wound.Arm or Laws.Wound.Leg)
                    {
                        var site=Patient.Act.HitLimb(Patient.Hit,cue.Point);
                        if ((site.Ground()-cue.Point).magnitude<=Stretch*stature) limbGrip=site;
                    }
                    // Keep the trunk hold if the far limb is beyond his kneeling reach.
                    float thick=limbGrip.HasValue ? 0 : .21f*Patient.Act.stature;
                    Vector3 wound;
                    if (limbGrip is { } target) wound=target;
                    else
                    {
                        // Lying, his hands come over the near side of the chest, clear of the head. A man on his side
                        // offers the middle of it.
                        var (a,axis,nearest)=ChestLine(Patient.Act);
                        wound=a+axis*(turned ? .6f : tends ? Mathf.Min(nearest,.6f) : nearest);
                    }
                    // Lying, he works half way up the side of it.
                    var side=tends ? new Vector2(.7071f,.7071f)*thick : new Vector2(thick,0);
                    var way=wound.Ground()-cue.Point;
                    float reach=side.x+(tends ? Low : Wound-(turned ? TurnedBends : Bends))*stature;
                    // On his stomach he reaches less far than over his knee. On a knee he only makes room for himself
                    // beside a man he has pulled to his own place.
                    if (tends || turned || way.magnitude<reach)
                    {
                        if (!was || turned || lay!=tends || (wound.Ground()-wounded).sqrMagnitude>.04f)
                            (across,wounded)=(Clear(cue,wound.Ground(),turned ? Turn.Bearing(-Patient.Act.front) : way==default ? cue.Facing : Turn.Bearing(way),reach),wound.Ground());
                        want=Stand(cue,wounded,across,reach)-cue.Point;
                        cue.Facing=across;
                    }
                    else cue.Facing=Turn.Bearing(way);
                    cue.Grip=wound+Vector3.up*side.y-Turn.Ahead(cue.Facing)*side.x;
                    treatment=takes.Treatment(Patient.Hit.Aid,limbGrip.HasValue,Patient.Hit.Stage,tends,out treatmentTime);
                }
                if (cue.Fresh) { beside=want; return; }
                // He stays where he was until he next moves.
                if (!mends && (down || act<0 && cue.Velocity==Vector2.zero)) return;
                var gap=want-beside;
                // Down there already he crawls the rest of the way. On his way down he is there when he lands.
                if (tends && OnBelly && act<0 && gap.sqrMagnitude>.15f*.15f) cue.Velocity=gap.normalized*Creep;
                float left=mends && !Mends && act>=0 ? takes.Acts[act].To/(float)Takes.Fps-time : 0;
                beside=Vector2.MoveTowards(beside,want,cue.Dt*(left>0 ? Mathf.Clamp(gap.magnitude/left,Creep,2) : Creep));
            }

            Vector2 Stand(in Cue cue,Vector2 wound,float way,float far)
            {
                var at=wound-Turn.Ahead(way).Ground()*far;
                return cue.Ground==null ? at : cue.Ground.Inside(at.World(cue.Floor),.3f*stature).Ground();
            }

            // As he came, turned only as far as keeps his own body off the wounded man's and out of the walls.
            float Clear(in Cue cue,Vector2 wound,float came,float far)
            {
                float best=float.PositiveInfinity,clear=came;
                for (int k=0;k<=30;k++)
                {
                    float turn=(k+1)/2*(k%2==0 ? .2f : -.2f),cost=.35f*Mathf.Abs(turn);
                    var ahead=Turn.Ahead(came+turn).Ground();
                    var hips=wound-ahead*far;
                    cost+=4*(Stand(cue,wound,came+turn,far)-hips).magnitude;
                    if (cue.Wall!=default) cost+=4*Mathf.Max(0,Vector2.Dot(hips-cue.Point,cue.Wall.normalized)+.3f*stature-cue.Gap);
                    // A man rolled over on to his side has kept that side free.
                    for (int i=Patient.Act.front==default ? 1 : Takes.Bones;i<Takes.Bones;i++)
                        for (int half=0;half<2;half++)
                        {
                            var limb=Patient.Act.at[i];
                            if (half>0) limb=(limb+Patient.Act.at[Takes.Parents[i]])*.5f;
                            var off=(limb.Ground()-hips)/stature;
                            // Half his own width, from his head down to his boots, and half a limb's.
                            float fore=Vector2.Dot(off,ahead);
                            if (fore>.9f || fore<-.9f) continue;
                            cost+=4*Mathf.Max(0,Mathf.Lerp(.36f,.16f,(fore-.57f)/.33f)-Mathf.Abs(off.x*ahead.y-off.y*ahead.x));
                        }
                    if (cost<best) (best,clear)=(cost,came+turn);
                }
                return clear;
            }

            // Track strokes and recovery within the current job.
            string craft;
            bool toils,labours;
            int doing,strokes;
            int treatment;
            float treatmentTime;
            float pause;
            // Keep the tool out and the rifle slung between work sites.
            bool stows;
            Vector2 station;
            float stays,stayed,idles;

            // Whether the game is still swinging him round to his job, and which way he looked a moment ago.
            bool heads;
            float headed;

            // On his feet or on a knee, as the job wants it, and never with a grenade about.
            void Toil(ref Cue cue,ref Level level,ref Takes.Use use,bool moving)
            {
                bool could=!shies && !cue.Fallen && !cue.Hauled && !Lowering;
                bool feeds=cue.Labour==Labour.Feed;
                if (!feeds || cue.Fresh) fed=0;
                if (feeds && !cue.Handover.HasValue && fed<2) fed=3;
                bool told=(cue.Take is "Dig" or "Build" or "Work" or "Ride" || mends) && !(feeds && fed==3);
                toils=could && (told && !moving || labours && (told || cue.Labour!=Labour.None) && cue.Velocity.sqrMagnitude<.36f);
                if (toils)
                {
                    // He faces what he works at, and turns to it once and in full before he goes at it.
                    var works=cue.Grip==default || mends ? default : cue.Grip.Ground()-cue.Point;
                    if (works.sqrMagnitude>.04f) cue.Facing=Turn.Bearing(works);
                    (heads,headed)=(cue.Take!="Ride" && Mathf.Abs(Turn.Wrap(cue.Facing-headed))>2*cue.Dt,cue.Facing);
                    bool slings=cue.Take!="Ride";
                    // His free hands start again from where they let go of the rifle.
                    regrips|=slings && !stows;
                    (stows,station,idles)=(slings,cue.Point,0);
                    stays+=cue.Dt;
                    craft ??= Craft(cue);
                    if (Takes.Leaves(craft)==1) (level,use)=(Level.Knee,Takes.Use.Kneel);
                    if ((feeds || tends) && cue.Prone) (level,use)=(Level.Flat,Takes.Use.Prone);
                    return;
                }
                craft=null;
                if (stays>0) (stayed,stays)=(stays,0);
                idles=moving ? 0 : idles+cue.Dt;
                stows&=could && idles<.5f && wary<.4f && !cue.Aiming && !cue.Prone && (cue.Point-station).sqrMagnitude<6.25f &&
                    (told || cue.Take is "Stand" or "Crouch" or "Walk" or "CrouchWalk" or "Scramble" or "Run" or "Sprint");
                if (!stows) (strokes,stayed)=(0,0);
                // Between two spots he neither gets up nor down.
                else if (!moving) (level,use)=LevelOf(pose.Held)==Level.Knee ? (Level.Knee,Takes.Use.Kneel) : (Level.Up,Takes.Use.Idle);
                // The round is handed over: he stays down by the gunner until he is let go.
                if (fed==3 && !moving) (level,use)=cue.Prone ? (Level.Flat,Takes.Use.Prone) : (Level.Knee,Takes.Use.Kneel);
            }

            // Below the ground he throws the earth out over the side, above it on to a heap beside him.
            string Craft(in Cue cue)
            {
                if (cue.Job!=0)
                {
                    if (cue.Job is Job.Hoist or Job.PayOut) return "wire";
                    if (cue.Job is Job.Tension or Job.Lay) return "wire-low";
                    if (cue.Job is Job.Repair or Job.Strip && !Finishing(cue) && !(cue.Collect && strokes==1) &&
                        strokes>0 && craft!="wrench-low") return "wrench-low";
                    return "handle";
                }
                if (cue.Take=="Help") return tends ? "mend-low" : limbGrip.HasValue ? "bind" : "mend";
                if (cue.Take=="Ride") return "ride";
                bool low=Dealt(101,false)<.5f;
                if (cue.Take=="Dig")
                {
                    var from=cue.Point.World(0);
                    var side=Turn.Rot(Turn.Yaw(cue.Facing),new Vector3(LeadsLeft(true) ? -1.3f : 1.3f,0,0));
                    float high=Mathf.Max(Floor(cue,from+side*stature),Floor(cue,from+Turn.Ahead(cue.Facing)*(1.3f*stature)));
                    return high>cue.Floor+.5f*stature ? "dig" : low ? "scrape" : "scoop";
                }
                if (cue.Take=="Build") return low ? "hammer-low" : "hammer";
                return cue.Labour switch
                {
                    // After every few he ties up the ones that will be next.
                    Labour.Bags=>strokes%5==1+(int)(4*Own(102)) ? "tie" : "bag",
                    Labour.Wire=>low ? "wire-low" : "wire",
                    Labour.Repair=>low ? "wrench-low" : "wrench",
                    Labour.Mine=>"mine", Labour.Probe=>"probe",
                    Labour.Build when !low=>"raise",
                    Labour.Feed when cue.Handover<Offer=>cue.Prone ? "feed-low-give" : "feed-give",
                    Labour.Feed when fed==0=>cue.Prone ? "feed-low-take" : "feed-take",
                    Labour.Feed=>cue.Prone ? "feed-low-hold" : "feed-hold",
                    _=>"handle"
                };
            }

            // Loader phase from pickup to handover. Match the transfer tick in serving (work.py).
            int fed;
            const float Offer=1;
            bool Offers(in Cue cue) => cue.Labour==Labour.Feed && fed==1 && cue.Handover<Offer;

            // Men who dig together throw to the same side. Otherwise one in six leads with his left.
            bool LeadsLeft(bool digs) => digs ? (place-Owner.Person.Key)%12!=0 : Own(103)<.17f;

            // Reserve the last stroke for securing or testing the work, using the pace so far.
            bool Finishing(in Cue cue) => strokes>0 && (strokes+1.5f)*cue.Progress>=strokes;

            // handle: heave, turn, sort, press, tamp, fit and lash (handling and HANDS in work.py).
            string WorkStroke(in Cue cue)
            {
                bool end=Finishing(cue);
                if (cue.Collect && strokes==1) return "handle-2";
                if (craft=="wrench-low") return null;
                return cue.Job switch
                {
                    Job.Strip=>end ? "handle-0" : strokes==0 ? "handle-1" : null,
                    Job.Repair=>end ? "handle-3" : strokes==0 ? "handle-5" : null,
                    Job.Sort=>end ? "handle-6" : strokes==0 ? "handle-4" : null,
                    Job.Brace=>end ? "handle-5" : strokes==0 ? "handle-3" : null,
                    Job.Open=>end ? "handle-3" : strokes==0 ? "handle-0" : null,
                    Job.Inspect=>end ? "handle-1" : strokes==0 ? "handle-6" : null,
                    Job.Hoist=>end ? "wire-2" : strokes==0 ? "wire-1" : "wire-0",
                    Job.Tension=>end ? "wire_low-1" : strokes==0 ? "wire_low-0" : "wire_low-2",
                    Job.PayOut=>end ? "wire-1" : strokes==0 ? "wire-0" : null,
                    Job.Lay=>end ? "wire_low-1" : strokes==0 ? "wire_low-2" : null,
                    _=>null
                };
            }

            // Vary strokes across neighbours and fit at least one between moves.
            bool Again(in Cue cue)
            {
                if (cue.Take is "Dig" or "Build" or "Work" or "Help" or "Ride") craft=Craft(cue);
                if (fed>=2) { fed=3; return false; }
                // For this one he has to get up or down first.
                var stance=LevelOf(pose.Held);
                if (Takes.Leaves(craft)==1!=(stance==Level.Knee) || Takes.Leaves(craft)==2 && stance!=Level.Flat) return false;
                if (treatment>=0)
                {
                    // Start at the hands that caught the patient, even if the rifle is already slung.
                    StartAct(treatment,treatmentTime,labours ? .3f : AidReachTime);
                    regrips=true;
                    (labours,doing,lies,Lefty)=(true,act,Vector3.back*(tends ? Low : Wound),false);
                    return true;
                }
                bool brief=stayed is >0 and <4,digs=craft is "dig" or "scoop" or "scrape",left=LeadsLeft(digs);
                int when=(int)(cue.Clock*7);
                if (craft!="scrape" && digs && !brief && strokes>4+(int)(4*Own(1700+when))) (craft,strokes)=("dig-rest",0);
                float wall=cue.Grip==default ? 0 : (cue.Grip.y-root.y)/stature;
                string stroke=cue.Job==0 ? null : WorkStroke(cue);
                foreach (int a in takes.Named(craft))
                {
                    ref readonly var it=ref takes.Acts[a];
                    string name=takes.Clips[it.Clip].Name;
                    if (cue.Job!=0)
                    {
                        // Reserve the pick-up for the loose part and the overhead hook for the net.
                        bool skip=stroke!=null ? name!=stroke :
                            it.Clip==clip || name=="handle-2" || cue.Job==Job.PayOut && name=="wire-2";
                        float duration=(it.To-it.From)/(float)Takes.Fps;
                        float recent=begun[a]>0 ? Mathf.Clamp01(1-(clock-begun[a])/(3*duration)) : 0;
                        against[a]=skip ? float.PositiveInfinity : 1000*(recent+Own(1650+when+a));
                        continue;
                    }
                    // Give each stroke the same range of variation as his own preference in Begin.
                    against[a]=3*Own(1650+when+a)+(it.Left==left ? 0 : 1000)+(brief ? (place%2==0 ? .4f : -.4f)*(it.To-it.From) : 0)+
                        (craft=="bag" ? 60*Mathf.Abs(it.Laid.y-Thick-wall) : 0);
                }
                if (!Begin(cue,craft,grasp<=0 ? .45f : .3f,0,true)) return false;
                ref readonly var now=ref takes.Acts[act];
                (labours,paced,regrips,doing,Lefty)=(true,false,Tool is not (Kit.Cord or Kit.PhoneWire),act,now.Left);
                lies=craft switch { "mend" or "bind"=>Vector3.back*Wound, "wrench" or "wrench-low"=>Vector3.back*Plate,
                    "handle" when cue.Job!=0 && cue.Grip!=default && !(cue.Collect && strokes==1)=>Vector3.back*Plate,
                    _=>now.Laid };
                press=(.92f+.16f*Own(1800+when))*(brief ? Mathf.Clamp((now.To-now.From)/(Takes.Fps*stayed),1,1.3f) : 1);
                pause=brief ? 0 : (stays<.1f ? 1.2f : .35f)*Own(1900+when);
                if (cue.Job!=0 && Finishing(cue))
                {
                    float remaining=stays*(1-cue.Progress)/cue.Progress;
                    press=Mathf.Clamp((now.To/(float)Takes.Fps-time)/Mathf.Max(GripTime,remaining),.7f,1.3f);
                    pause=0;
                }
                if (cue.Labour==Labour.Feed)
                {
                    (fed,pause,press)=(cue.Handover<Offer ? 2 : 1,0,1);
                    if (fed==2) time=now.From/(float)Takes.Fps+Offer-cue.Handover.Value;
                }
                strokes++;
                return true;
            }

            // Bag centre and repair contact relative to the ground point (PLATE in work.py).
            Vector3 lies;
            const float Thick=.078f,Plate=.525f,Wound=1.20f,Skin=.30f,WorkReach=.25f;
            // The same two for a helper on his stomach (LOW and NEAR in work.py).
            const float Low=1.02f,SkinLow=.235f;
            // How much nearer than that his bent arms and his hips can still work on a knee (Assist).
            const float Bends=.18f+.25f;
            // The same beside a man rolled over to him, who lies lower than the recorded one: near enough to reach down to him
            // with bent arms, far enough to keep his own head and chest clear of him.
            const float TurnedBends=.05f;
            // Crawling: a line squad's 2.65 m/s times Person.CrawlPace.
            const float Creep=2.65f*Person.CrawlPace;
            internal const float Stretch=1.5f;
            internal static float PlateReach(float height) => Plate*height;
            internal static bool AtPlate(float gap,float height) => gap<=PlateReach(height)+WorkReach;
            Vector3? limbGrip;
            bool Mends => labours && craft is "mend" or "bind" or "mend-low";
            public Vector3? DressingLimb => Mends ? limbGrip : null;

            // Where the take has the bag he picks up, on the side of the hand he leads with (`bagging` in work.py).
            static readonly Vector3 Pile=new(.62f,.16f,-.26f);

            // With the bag in his arms he sees how high the wall has got meanwhile. Up to then all of these takes are the same.
            void Restack(in Cue cue)
            {
                ref readonly var it=ref takes.Acts[act];
                float into=time-it.From/(float)Takes.Fps,wall=(cue.Grip.y-root.y)/stature;
                if (cue.Grip==default || into is <1.3f or >2.2f) return;
                float Off(int a) => Mathf.Abs(takes.Acts[a].Laid.y-Thick-wall);
                int best=act;
                foreach (int a in takes.Named("bag"))
                    if (takes.Acts[a].Left==it.Left && Off(a)<Off(best)-.1f) best=a;
                if (best==act) return;
                ref readonly var to=ref takes.Acts[best];
                Cut(to.Clip,into+to.From/(float)Takes.Fps,.2f);
                (act,doing,labours,lies)=(best,best,true,to.Laid);
            }

            const float IronHead=.17f; // Art/tools.py, shared by the short and long pickets.
            // The end he works with, on the tool as its model is.
            static Vector3 End(Kit kit) => kit switch
            {
                Kit.Spade=>new Vector3(0,-.732f,0), Kit.Mallet=>new Vector3(0,.278f,.079f), Kit.Wrench=>new Vector3(0,.3f,0),
                Kit.Picket=>new Vector3(0,-1.18f,0), _=>default
            };

            // Anchor both grips to the working pose, letting the leading hand move the tool.
            bool tied,regrips;
            Vector3 tie;
            Quaternion tieTurn=Turn.None;
            void FromChest(Takes.Pose from,bool both,bool leans=true)
            {
                Extent(from,default,0,Vector3.up);
                var by=leans ? Turn.Mul(turn[Chest],Turn.Inv(probeTurn[Chest])) : Turn.Yaw(yaw);
                for (int hand=Takes.HandL;hand<=Takes.HandR;hand+=Takes.HandR-Takes.HandL)
                    (at[hand],turn[hand])=(at[Chest]+Turn.Rot(by,probe[hand]-probe[Chest])*stature,Turn.Mul(by,probeTurn[hand]));
                tied=both;
                if (!both) return;
                int lead=Lefty ? Takes.HandL : Takes.HandR,other=Lefty ? Takes.HandR : Takes.HandL;
                var back=Turn.Inv(probeTurn[lead]);
                (tie,tieTurn)=(Turn.Rot(back,probe[other]-probe[lead]),Turn.Mul(back,probeTurn[other]));
            }

            // Keep the opening grip on long tools in transit and let free arms swing.
            void Tote(in Cue cue)
            {
                tied=false;
                if (Tool is not (Kit.Spade or Kit.Picket)) { Hang(true); Hang(false); return; }
                ref readonly var it=ref takes.Acts[doing];
                takes.Sample(it.Clip,it.From/(float)Takes.Fps,fresh);
                FromChest(fresh,true,false);
                if (Tool==Kit.Picket)
                {
                    // Regrip after levering, steady the top and take the weight at the midpoint.
                    (grip,gripTurn)=(fresh.ToolAt,Turn.Exp(fresh.ToolTurn));
                    var middle=Vector3.up*((End(Tool).y+IronHead)*.5f);
                    tie=grip+Turn.Rot(gripTurn,middle)-Turn.Rot(tieTurn,Vector3.up)*PalmOffset;
                }
                int lead=Lefty ? Takes.HandL : Takes.HandR;
                var tip=at[lead]+Turn.Rot(turn[lead],grip+Turn.Rot(gripTurn,End(Tool)))*stature;
                float low=Floor(cue,tip)+.12f*stature-tip.y;
                if (low<.5f*stature) at[lead].y+=Mathf.Max(0,low);
                if (Tool==Kit.Picket)
                {
                    var shoulder=at[Lefty ? Takes.ArmR : Takes.ArmL];
                    var reach=at[lead]+Turn.Rot(turn[lead],tie)*stature-shoulder;
                    at[lead]+=Vector3.ClampMagnitude(reach,(Takes.UpperArm+Takes.Forearm)*stature)-reach;
                }
            }

            // His hands reach for what he works with, and it meets the ground and the wall where they really are.
            void Wield(in Cue cue)
            {
                float s=stature;
                int held=pose.Held,lead=Lefty ? Takes.HandL : Takes.HandR,other=Lefty ? Takes.HandR : Takes.HandL;
                var kit=(Kit)(held>>11&7);
                FromChest(pose,(held&48)==48);
                // How far the ground under his work lies above his own, and his hips above where the take has them.
                int bears=ToolHand(held);
                Debug.Assert(kit!=Kit.Picket || bears!=0);
                var low=held>>14!=0 ? Palm(other) : kit is Kit.Spade or Kit.Picket ? Grasps(bears)+Turn.Rot(Grips(bears),End(kit))*s :
                    at[lead].y<at[other].y ? Palm(lead) : Palm(other);
                float sunk=at[Hips].y-root.y-shownHips.y*s;
                float near=held>>14!=0 ? 1 : 1-Mathf.SmoothStep(0,1,((low.y-root.y-sunk)/s-.15f)/.35f);
                if (kit is Kit.Bag or Kit.Strand or Kit.Wrench) low=root;
                var shift=new Vector3(0,Mathf.Clamp(Floor(cue,low)-root.y-sunk,-.2f,.2f)*near,0);
                // Lying, his whole trunk is tilted with the ground already.
                if (Mends && OnBelly) shift=default;
                at[lead]+=shift;
                at[other]+=shift;
                if (cue.Collect && strokes==2)
                {
                    var palm=Palm(Takes.HandL);
                    at[Takes.HandL].y+=Mathf.Max(0,Floor(cue,palm)+Lid*s-palm.y)*Stroke(Picking,0,.3f,1.4f,1.7f);
                }
                if (lies==default || cue.Grip==default) { laid=default; return; }
                // His hands go to the hull where it really stands, and the bag on to the near half of the wall, as high as that is by now.
                bool bag=craft=="bag";
                var place=root+Turn.Rot(Turn.Yaw(yaw),lies)*s;
                if (Mends && OnBelly)
                {
                    // Where the take has the skin, carried along by his chest as his hands are.
                    place=at[Chest]+Turn.Rot(Turn.Mul(turn[Chest],Turn.Inv(probeTurn[Chest])),new Vector3(0,SkinLow,-Low)-probe[Chest])*s;
                    var off=Vector3.ClampMagnitude(cue.Grip-place,WorkReach);
                    at[lead]+=off*Near(at[lead],.25f,.55f);
                    at[other]+=off*Near(at[other],.25f,.55f);
                    return;
                }
                if (Mends) place+=attendShift;
                laid=Vector3.ClampMagnitude((cue.Grip+Vector3.ClampMagnitude((root-cue.Grip).Ground().World(0),bag ? .1175f : 0)-place).Ground().World(0),WorkReach);
                if (bag) laid.y=Mathf.Clamp(cue.Grip.y+Thick*s-place.y,-.22f,.22f);
                else if (Mends) laid.y=Mathf.Clamp(cue.Grip.y-root.y-Skin*s,-.22f*s,WorkReach*s)-attendRise;
                float Near(Vector3 p,float from,float to) => 1-Mathf.SmoothStep(0,1,((p-place).Ground().magnitude/s-from)/(to-from));
                bool carries=bag && bears!=0;
                var pile=Lefty ? cue.PileL : cue.PileR;
                if (bag && pile!=default)
                {
                    // He bends as far as the pile is low by now.
                    float into=time-takes.Acts[act<0 ? doing : act].From/(float)Takes.Fps;
                    var from=root+Turn.Rot(Turn.Yaw(yaw),new Vector3(Lefty ? Pile.x : -Pile.x,Pile.y,Pile.z))*s;
                    var lower=Vector3.ClampMagnitude(pile-from,.35f)*(Mathf.SmoothStep(0,1,(into-.35f)/.6f)*(1-Mathf.SmoothStep(0,1,(into-1.2f)/.7f)));
                    at[lead]+=lower;
                    at[other]+=lower;
                }
                float together=carries ? Near(Grasps(bears),.05f,.5f) : 0;
                at[lead]+=laid*(carries ? together : Near(at[lead],.25f,.55f));
                at[other]+=laid*(carries ? together : Near(at[other],.25f,.55f));
            }

            Vector3 laid;
            int ToolHand(int held) => (held&48) switch
            {
                16=>Takes.HandL, 32=>Takes.HandR, 48=>Lefty ? Takes.HandL : Takes.HandR, _=>0
            };
            Quaternion Grips(int hand) => Turn.Mul(turn[hand],Turn.Exp(pose.ToolTurn));
            Vector3 Grasps(int hand) => at[hand]+Turn.Rot(turn[hand],pose.ToolAt)*stature;

            // It is in his hand from half way through reaching for it until half way back to his rifle.
            const float Grasped=.4f;
            float grasp;
            // Which hand carries it, 0 while it lies on the ground, how it sits in that hand and what is left of the last change.
            int bearer;
            Vector3 grip,slip,slipSpeed;
            Quaternion gripTurn=Turn.None;
            // Where the end he works with was, how fast at most on this stroke, whether it is in the ground and has earth on it.
            Vector3 tipWas;
            float peak;
            bool sunk,loaded,swiftL,swiftR;
            Vector3 restL,restR;

            // Read contact and release from the working tip after posing the hands.
            void Swung(in Cue cue,float dt)
            {
                float s=stature;
                grasp=Mathf.MoveTowards(grasp,labours || stows ? Grasped : 0,dt);
                int held=labours ? pose.Held : 0,lead=Lefty ? Takes.HandL : Takes.HandR;
                var (kit,iron)=((Kit)(held>>11&7),held>>14);
                // Swinging a long bar into the opening grip would register a blow before work starts.
                if ((kit==Kit.Strand || kit==Kit.Picket && Tool!=kit) && (handL.Held.Reaching || handR.Held.Reaching)) kit=Kit.None;
                if (kit==Kit.Strand && cue.Job!=0) kit=cue.Job is Job.PayOut or Job.Lay ? Kit.PhoneWire : Kit.Cord;
                // The baked grip uses the two-handed bag slot. Release on the same tick as the gunner takes it.
                if (kit==Kit.Bag && cue.Labour==Labour.Feed) kit=cue.Handover.HasValue ? Kit.Round : Kit.None;
                var was=Tool;
                if (labours) (Tool,Other)=grasp<Grasped*.5f ? (Kit.None,Kit.None) : (kit,iron==0 ? Kit.None : (Kit)((int)Kit.Stake+iron-1));
                else
                {
                    Other=Kit.None;
                    if (Tool is Kit.Bag or Kit.Round or Kit.Strand or Kit.Cord or Kit.PhoneWire || !stows && (Tool==Kit.Picket || grasp<Grasped*.5f || bearer==0)) Tool=Kit.None;
                }
                if (!labours) (sunk,loaded,peak)=(false,false,0);
                if (cue.Collect && labours) SetAside(cue);
                if (Tool==Kit.None) { (ToolWay,sunk,loaded,peak)=(default,false,false,0); if (labours && craft!="bag" && cue.Labour!=Labour.Feed) Rested(dt); return; }
                int bore=bearer;
                if (!labours) bearer=stows ? lead : bearer;
                else
                {
                    bearer=ToolHand(held);
                    (grip,gripTurn)=(pose.ToolAt,Turn.Exp(pose.ToolTurn));
                }
                var before=ToolAt;
                if (bearer!=0) (ToolAt,ToolTurn)=(at[bearer]+Turn.Rot(turn[bearer],grip)*s,Turn.Mul(turn[bearer],gripTurn));
                else
                {
                    var face=Turn.Yaw(yaw);
                    ToolAt=root+Turn.Rot(face,grip)*s+((grip-lies).sqrMagnitude<.0025f ? laid : default);
                    ToolTurn=Turn.Mul(face,gripTurn);
                }
                bool same=was==Tool;
                // Put down or taken up it stays where it was, and what it lacks it makes up in a moment.
                if (same && bore!=bearer) (slip,slipSpeed)=(Vector3.ClampMagnitude(before-ToolAt,.12f*s),default);
                else if (!same) slip=slipSpeed=default;
                Settle(ref slip,ref slipSpeed,.05f,dt);
                ToolAt+=slip;
                if (iron!=0)
                {
                    // The iron stands in his other fist.
                    int fist=Lefty ? Takes.HandR : Takes.HandL;
                    var up=Turn.Rot(turn[fist],Shaft);
                    var back=Turn.Ahead(yaw)*-1;
                    back=(back-up*Vector3.Dot(back,up)).normalized;
                    (OtherAt,OtherTurn)=(Palm(fist),Turn.Basis(Vector3.Cross(up,back),up,back));
                }
                var tip=ToolAt+Turn.Rot(ToolTurn,End(Tool))*s;
                var way=same && dt>0 ? (tip-tipWas)/dt : default;
                float fast=way.magnitude;
                (tipWas,ToolWay)=(tip,way);
                if (!labours) return;
                switch (Tool)
                {
                    case Kit.Spade:
                        float deep=Floor(cue,tip)-tip.y;
                        if (!sunk && deep>.01f*s)
                        {
                            sunk=true;
                            if (fast>.25f) Beats.Add(new Beat(Touch.EarthIn,Lefty,tip,Mathf.Clamp(.2f+.2f*fast,.2f,1)));
                        }
                        loaded|=sunk && deep>.02f*s;
                        if (deep<-.02f*s) sunk=false;
                        if (!loaded || sunk) { peak=0; break; }
                        // The earth flies on as the blade slows down.
                        peak=Mathf.Max(peak,fast);
                        if (peak<1.8f || fast>.8f*peak) break;
                        // Drawn back for a second push it keeps its earth.
                        if (deep>-.2f*s) { peak=0; break; }
                        Beats.Add(new Beat(Touch.EarthOut,Lefty,tip,Mathf.Clamp01(.25f*peak)));
                        loaded=false;
                        break;
                    case Kit.Mallet:
                        // It has come down on the iron's head and gone no further.
                        peak=Mathf.Max(peak,-way.y);
                        if (peak<1 || -way.y>.3f*peak) break;
                        if ((tip-OtherAt-Turn.Rot(OtherTurn,new Vector3(0,IronHead,0))*s).sqrMagnitude<.0064f*s*s)
                            Beats.Add(new Beat(Touch.Hammer,Lefty,tip,Mathf.Clamp01(.2f*peak)));
                        peak=0;
                        break;
                    case Kit.Picket:
                        // The bar he rams the earth with has come down on it.
                        float over=tip.y-Floor(cue,tip);
                        if (sunk) { sunk=over<=.05f*s; break; }
                        peak=Mathf.Max(peak,-way.y);
                        if (over<.02f*s)
                        {
                            sunk=true;
                            if (peak>.6f) Beats.Add(new Beat(Touch.EarthIn,Lefty,tip,Mathf.Clamp01(.25f*peak)));
                            peak=0;
                        }
                        break;
                    case Kit.Bag when same && bore!=0 && bearer==0:
                        Beats.Add(new Beat(Touch.Handle,Lefty,ToolAt,.8f));
                        break;
                    case Kit.Bag when bearer==0: case Kit.Strand: case Kit.Cord: case Kit.PhoneWire: case Kit.Wrench:
                        Rested(dt);
                        break;
                }
            }

            // The lid in Art/camp.py and the pickup and release in handling() in Art/motion/work.py.
            const float Lid=.166f;
            float Picking => time-takes.Acts[doing].From/(float)Takes.Fps;

            void SetAside(in Cue cue)
            {
                Other=Kit.Tin;
                OtherTurn=Facing;
                float t=strokes==2 ? Picking : strokes<2 ? 0 : 2;
                var offset=t<1 ? new Vector3(.12f,0,-.55f) : new Vector3(.55f,0,-.28f);
                var spot=root+Turn.Rot(Facing,offset)*stature;
                spot.y=Floor(cue,spot);
                var held=Palm(Takes.HandL)-Vector3.up*(Lid*stature);
                held.y=Mathf.Max(held.y,Floor(cue,held));
                OtherAt=Vector3.Lerp(spot,held,Stroke(t,.5f,.85f,1.2f,1.4f));
            }

            void Rested(float dt)
            {
                Rest(Takes.HandL,true,ref restL,ref swiftL);
                Rest(Takes.HandR,false,ref restR,ref swiftR);
                void Rest(int hand,bool isLeft,ref Vector3 was,ref bool swift)
                {
                    var palm=Palm(hand);
                    float fast=dt>0 && was!=default ? (palm-was).magnitude/dt : 0;
                    was=palm;
                    if (fast>.6f) swift=true;
                    else if (swift && fast<.2f)
                    {
                        swift=false;
                        if (grasp>=Grasped && (Tool!=Kit.Bag || (palm-ToolAt).sqrMagnitude<.09f*stature*stature))
                            Beats.Add(new Beat(Touch.Handle,isLeft,palm,.3f));
                    }
                }
            }

            // ------------------------------------------------------------ coming to a stand

            // Each boot's own place on the ground, for as long as he stays.
            struct Spot { public Vector2 At; public float Yaw,Pitch; }
            Spot spotL,spotR,toL,toR;
            bool halts,lowers;
            float slows,given,steady;

            // Plan the last two steps from the final stance.
            static float Braking(in Cue cue,float speed) => speed>.01f ? -Vector2.Dot(cue.Trend,cue.Velocity)/speed : 0;

            bool Halt(in Cue cue,Level now,Level level,float speed)
            {
                float brakes=Braking(cue,speed);
                // Braking, he is slower with every tick. If he keeps a slower pace instead, he isn't stopping.
                steady=Mathf.Abs(Owner.Speed-given)<.05f ? steady+cue.Dt : 0;
                given=Owner.Speed;
                if (steady>.07f && given>.6f) return halts=false;
                if (!halts)
                {
                    if (now!=Level.Up || level!=Level.Up || speed<.45f || brakes<3.5f || speed>.45f*brakes || covered || cue.Take is "Drag" or "Carry" or "Limp") return false;
                    var still=cue;
                    still.Velocity=still.Trend=default;
                    if (!Match(still,cue.Means.sqrMagnitude>.5f || cue.Aiming ? Takes.Use.Aim : wary<.15f && !cue.Alert && !cue.Ordered ? Takes.Use.Ease : Takes.Use.Idle,true,.45f)) return false;
                    halts=true;
                    Steady(time);
                }
                else if (level==Level.Flat || down || covered || speed>.6f && brakes<.5f || speed<.05f && Stands(left) && Stands(right)) return halts=false;
                Spots(cue,level,speed,brakes);
                return true;
            }

            // Anchor the nearer boot and adjust the other boot and hips around it.
            Vector2 aside;
            void Lower(in Cue cue,Level level,float speed)
            {
                aside=default;
                if (level!=Level.Knee || down || covered || act<0 && speed<.05f && Stands(left) && Stands(right)) { lowers=false; return; }
                Spots(cue,level,speed,Braking(cue,speed));
                Vector2 l=left.At-spotL.At,r=right.At-spotR.At;
                bool first=Stands(left) && (!Stands(right) || l.sqrMagnitude<r.sqrMagnitude);
                if (!first && !Stands(right)) return;
                aside=Vector2.ClampMagnitude(first ? l : r,.08f*stature);
                spotL.At+=aside;
                spotR.At+=aside;
            }

            void Steady(float when)
            {
                takes.Sample(clip,when,fresh);
                var face=Turn.Yaw(0);
                toL=Meant(fresh,Takes.LegL,face,Vector3.zero,1);
                toR=Meant(fresh,Takes.LegR,face,Vector3.zero,1);
                slows=5;
            }

            // Project the final stance onto the stopping point.
            void Spots(in Cue cue,Level level,float speed,float brakes)
            {
                // The simulation brakes at 9 m/s², at leisure at 5, and what he feels of his speed is a moment old.
                if (brakes>5.6f) slows=9;
                var going=speed>.01f ? cue.Velocity.World(0)/speed : default;
                // Turning round as he stops, he opens his boots no further than his hips will follow, and steps again for the rest.
                float way=yaw+Mathf.Clamp(Turn.Wrap(cue.Facing-yaw),-1,1),v=Mathf.Max(0,speed-.045f*brakes),lasts=v/slows;
                Vector3 In(float t) => goal+going*(v*Mathf.Min(t,lasts)-.5f*slows*Mathf.Min(t,lasts)*Mathf.Min(t,lasts));
                Spot At(in Spot to,in Foot foot,in Foot other)
                {
                    // Going down on a knee he has no use for another step.
                    if (halts && level==Level.Knee && Stands(foot)) return new Spot { At=foot.At, Yaw=foot.Yaw, Pitch=foot.Pitch };
                    // It comes down no further from him than his leg reaches. That step brakes him, and the next one takes it home.
                    var by=In(foot.Stepping ? foot.Remaining : foot.Planted ? .3f : .12f);
                    var p=(by+Vector3.ClampMagnitude(In(lasts)+Turn.Rot(Turn.Yaw(way),to.At.World(0))-by,(lowers ? .55f : .42f)*stature)).Ground();
                    // Flying, he gets the boot in front down first, as far as it comes in a moment.
                    if (!Stands(foot) && !Stands(other) && Vector3.Dot(foot.Ankle-other.Ankle,going)>0)
                    {
                        var from=foot.Stepping ? foot.At : foot.Ankle.Ground();
                        p=from+Vector2.ClampMagnitude(p-from,foot.Stepping ? (Hard*foot.Remaining+2*foot.Pace.magnitude)*foot.Remaining/6 : .66f);
                    }
                    return new Spot { At=p, Yaw=way+to.Yaw, Pitch=to.Pitch };
                }
                (spotL,spotR)=(At(toL,left,right),At(toR,right,left));
            }

            static bool Stands(in Foot foot) => foot.Planted && !foot.Stepping;

            // So far from the stance he means to take he leaves a boot where it came down, and stands over it.
            const float Loose=.15f;

            // ------------------------------------------------------------ behind a wall

            Vector3 stood,sat,satSpeed;
            float stance,posed,posedSpeed;
            bool braced,walled,leftFore,seated;

            // Behind cover the front boot stays flat and the rear boot pivots on its toes.
            bool kneels;
            bool Squats => !kneels && Dealt(54,false)<.3f;
            void Brace(in Cue cue)
            {
                braced=covered && !down;
                if (!braced) { walled=false; return; }
                float s=stature,way=Beside(cue,cue.Facing);
                // Still braking, he sets his boots for the spot he will come to rest on.
                float speed=cue.Velocity.magnitude;
                var rest=goal+cue.Velocity.World(0)*(Vector2.Dot(cue.Trend,cue.Velocity)<0 ? speed/18 : 0);
                // Up to fire, he turns on his boots as far as he can before he sets them anew.
                if (!walled || (rest-stood).sqrMagnitude>.06f || Mathf.Abs(Turn.Wrap(way-stance))>(rise>.6f ? .56f : .42f))
                {
                    (walled,stood,stance)=(true,rest,way);
                    // Over a low wall he fires from his right knee.
                    kneels=edge<.92f*s;
                    var ahead=Turn.Ahead(way);
                    var aside=Turn.Rot(Turn.Yaw(way),Vector3.right);
                    Vector2 See(in Foot f)
                    {
                        var d=(Here(f)-stood.Ground()).World(0);
                        return new Vector2(Vector3.Dot(d,ahead),Vector3.Dot(d,aside))/s;
                    }
                    Vector2 l=See(left),r=See(right);
                    bool known=left.Known && right.Known;
                    // The boot that swings now comes down in front, the one that carries him stays behind.
                    leftFore=kneels || (known && speed>.8f && left.Planted!=right.Planted ? right.Planted : known && Mathf.Abs(l.x-r.x)>.12f ? l.x>r.x : Own(55)<.8f);
                    var (near,far)=leftFore ? (l,r) : (r,l);
                    float room=Mathf.Clamp(cue.Gap/s-.21f,.02f,.5f),side=leftFore ? 1 : -1;
                    float wide=(Squats ? .15f : .08f)+.1f*Own(58),open=kneels ? .68f+.06f*Dealt(57,true) : Squats ? .16f+.12f*Own(57) : .43f+.17f*Dealt(57,true);
                    // He kneels over his own point, so his rear boot lies a little behind it.
                    float sit=.06f*(Own(56)-.5f)-(kneels ? .33f : Knelt(Mathf.Clamp(edge/s-.72f,.3f,.47f)-KneePad,open));
                    float give=speed>.3f && !kneels ? .13f : .06f,bx=known ? Mathf.Clamp(far.x,sit-give,sit+give) : sit;
                    float bz=known ? Mathf.Clamp(far.y*-side,wide-.05f,wide+.07f) : wide;
                    float ax=Mathf.Min(room,known ? Mathf.Clamp(near.x,bx+open-(kneels ? 0 : .1f),bx+open+.1f) : bx+open);
                    float az=known ? Mathf.Clamp(near.y*side,wide-.05f,wide+.07f) : wide;
                    Spot At(float x,float y,float turned)
                    {
                        var p=stood+(ahead*x+aside*y)*s;
                        return new Spot { At=p.Ground(), Yaw=way+turned };
                    }
                    // His left boot points where he fires, the right one is turned out.
                    float straight=-Bladed-.12f+.25f*Own(60),turnedOut=.12f+.35f*Own(62);
                    (spotL,spotR)=leftFore ? (At(ax,az*side,straight),At(bx,-bz*side,turnedOut)) : (At(bx,-bz*side,straight),At(ax,az*side,turnedOut));
                }
                // Down he is on the toes of the rear boot, to fire he stands on both soles.
                float up=Mathf.Clamp01(1.35f*rise);
                ref var front=ref leftFore ? ref spotL : ref spotR;
                ref var back=ref leftFore ? ref spotR : ref spotL;
                front.Pitch=Squats ? -.3f*(1-up) : 0;
                back.Pitch=kneels ? -1.22f : Mathf.Lerp(Squats ? -.9f : -1.22f,0,up);
            }

            // Hip offset from the rear boot varies with knee height and stance width.
            const float KneePad=.08f;
            static float Knelt(float high,float apart) => Mathf.Lerp(.03f,.419f-Mathf.Sqrt(Mathf.Max(0,.185f-high*high)),Mathf.InverseLerp(.28f,.42f,apart));

            // How far to the right of his rifle his hips are, and so which way he stands behind the wall.
            float Bladed => .2f+.42f*Dealt(68,true);
            float Beside(in Cue cue,float fires)
            {
                float wall=Turn.Bearing(cue.Wall);
                return wall+Mathf.Clamp(Turn.Wrap(fires-wall)+Bladed,-.9f,1.35f);
            }

            // Rise from the heel just far enough to clear the bags with the rifle.
            void Shelter(in Cue cue,float dt)
            {
                Follow(ref behind,ref behindSpeed,braced ? 1 : 0,gait>.6f ? .13f : .09f,dt);
                if (behind<.003f) { seated=false; return; }
                float s=stature,up=Mathf.Clamp01(rise);
                if (!seated) (posed,posedSpeed)=(stance,0);
                Follow(ref posed,ref posedSpeed,posed+Turn.Wrap(stance-posed),.1f,dt);
                // To fire he stands on nearly straight legs, each as tall as he likes, and bends over the bags as far as they are low.
                float tall=kneels ? .47f : Mathf.Lerp(.84f/Mathf.Min(s,1),.93f,Dealt(52,false)*Mathf.InverseLerp(.95f,1.1f,edge/s)),over0=Mathf.Clamp(Mathf.Acos(Mathf.Clamp((edge/s+.045f-tall)/.461f,-1,1))-.219f,.05f,1.05f);
                float stoop=(kneels ? .95f : .5f)+(kneels ? .25f : .5f)*Dealt(51,true);
                Bow((Mathf.Lerp(stoop,over0,up)+.22f*dread-Bent())*behind,.3f,.4f,.3f);
                // His hips stay to the right of his rifle, as far as his boots let them turn, and he leans his own way.
                float beside=posed+Mathf.Clamp(Turn.Wrap(Beside(cue,cue.Aiming ? Mathf.Atan2(-lastAim.x,-lastAim.z) : yaw)-posed),-.4f,.4f),blade=Turn.Wrap(beside-Heading(turn[Hips]))*behind,list=(Dealt(69,true)-.5f)*.46f*behind*(1-.4f*up);
                var tip=Turn.About(Turn.Ahead(yaw),list);
                Lean(Hips,Turn.Yaw(blade));
                Lean(Spine,Turn.Mul(tip,Turn.Yaw(-.5f*blade)));
                Lean(Chest,Turn.Yaw(-.5f*blade));
                // How high his shoulder and the top of his helmet are over his hips when he is so far up.
                float level=Mathf.Cos(Mathf.Lerp(stoop,over0,up)+.219f);
                float Taller(float far) => .461f*s*(Mathf.Cos(Mathf.Lerp(stoop,over0,far)+.219f)-level);
                float crown=at[Head].y+.2f*s-at[Hips].y,pocket=at[Chest].y+Turn.Rot(turn[Chest],hold.Butt).y*s-at[Hips].y+Taller(1);
                // To fire, the bore clears the bags by a hand's breadth, muzzle and all; to watch, only his eyes do.
                float low=Mathf.Clamp(edge-(kneels ? .06f : .1f)*s-crown-Taller(0),(kneels ? .38f : .3f)*s,(kneels ? .43f : .47f)*s);
                float high=Mathf.Clamp(edge+.02f+.03f*Own(63)+Mathf.Max(0,-.75f*s*lastAim.y)-pocket,low,(kneels ? .5f : .94f)*s);
                float least=0,most=1;
                for (int i=0;i<5;i++)
                {
                    float far=.5f*(least+most);
                    if (Mathf.Lerp(low,high,far)+crown+Taller(far)<edge+.05f+.1f*s) least=far; else most=far;
                }
                peep=Mathf.Clamp(.5f*(least+most),.2f,.85f);
                float hip=Mathf.LerpUnclamped(low,high,rise),h=hip/s-KneePad;
                var ahead=Turn.Ahead(posed);
                var (front,back)=leftFore ? (left.Ankle,right.Ankle) : (right.Ankle,left.Ankle);
                float fore=Vector3.Dot(front-root,ahead),rear=Vector3.Dot(back-root,ahead);
                // His rear knee turns about the spot it kneels on, then leaves it.
                float knelt=rear+Knelt(h,(fore-rear)/s)*s;
                float over=kneels ? knelt : Mathf.Lerp(knelt,Mathf.Lerp(rear,fore,.32f+.2f*Own(64)),Mathf.SmoothStep(0,1,(h-.36f)/.18f));
                // Whichever way his boots stand, he stays over his own point.
                over=Mathf.Clamp(over,-.11f*s,.11f*s);
                var aside=Turn.Rot(Turn.Yaw(posed),Vector3.right);
                float drift=.012f*s*Mathf.Sin(cue.Clock*(.7f+.4f*Own(65))+6*Own(66));
                float across=.5f*Vector3.Dot(front+back-root*2,aside)+drift;
                var sits=root+ahead*over+aside*across;
                sits.y=root.y+hip;
                if (!seated) (sat,satSpeed)=(sits,default);
                seated=true;
                // Up and down he goes as he means to, forward and back as his legs let him.
                Follow(ref sat,ref satSpeed,sits,.045f,dt);
                sat.y=sits.y;
                Shift((sat-at[Hips])*behind);
            }

            // How far his trunk is tipped towards the way he faces.
            float Bent()
            {
                var u=Turn.Rot(turn[Chest],Vector3.up);
                return Mathf.Atan2(Vector3.Dot(u,Turn.Ahead(yaw)),u.y);
            }

            void Bow(float by,float hips,float spine,float chest)
            {
                var side=Turn.Rot(Turn.Yaw(yaw),Vector3.right);
                Lean(Hips,Turn.About(side,-by*hips));
                Lean(Spine,Turn.About(side,-by*spine));
                Lean(Chest,Turn.About(side,-by*chest));
            }

            void Shift(Vector3 by)
            {
                for (int i=0;i<Takes.Bones;i++) at[i]+=by;
            }

            // When the stride exceeds leg reach, move the higher boot first.
            void Reach()
            {
                float most=Mathf.Lerp(.88f,1.02f,gait-.8f),near=most-.14f;
                var apart=left.Ankle-right.Ankle;
                apart.y=0;
                float far=apart.magnitude,l=Mathf.Clamp01(left.High/.05f),r=Mathf.Clamp01(right.High/.05f);
                if (far<=near || l+r<=0) return;
                var by=apart*((far-most+(most-near)*Mathf.Exp((near-far)/(most-near)))/(far*Mathf.Max(1,l+r)));
                Give(ref left,by*-l);
                Give(ref right,by*r);
            }

            static void Give(ref Foot foot,Vector3 by)
            {
                if (by==Vector3.zero) return;
                foot.Ankle+=by;
                if (!foot.Planted) foot.Off+=by;
                else if (foot.Step>=Settled) foot.To+=by.Ground();
            }

            // Release a trailing boot, but sink over a leading boot during braking.
            float Strain(int hip,ref Foot foot,Vector2 going)
            {
                float need=Short(hip,foot);
                if (need<.008f*stature || gait<2.2f && !vaults || braced || halts || lowers || !foot.Planted) return need;
                bool behind=Vector2.Dot(foot.At-at[hip].Ground(),going)<=0;
                if (foot.Stepping) return behind || foot.Remaining>.07f ? 0 : Mathf.Min(need,.09f*stature);
                if (!behind) return Mathf.Min(need,.09f*stature);
                (foot.Spent,foot.Sent)=(true,false);
                if (need>.03f*stature) foot.Touch=0;
                return Mathf.Min(need,.015f*stature);
            }

            float Short(int hip,in Foot foot) => Short(hip,foot.Ankle);

            float Short(int hip,Vector3 ankle)
            {
                var d=at[hip]-ankle;
                float most=(Takes.Thigh+Takes.Shin)*.9975f*stature,flat=d.x*d.x+d.z*d.z;
                if (d.y<=0 || d.sqrMagnitude<=most*most) return 0;
                return Mathf.Max(0,d.y-Mathf.Sqrt(Mathf.Max(.01f,most*most-flat)));
            }

            // Heel, ball and tip of the toe, as low as the sole reaches.
            Vector3 BallJoint(in Foot foot) => foot.Ankle+Turn.Rot(foot.Sole,new Vector3(0,Takes.Ball-Takes.Ankle,-Takes.Front))*stature;

            Vector3 Sole(in Foot foot,int part)
            {
                if (part==1) return foot.Ankle+Turn.Rot(foot.Sole,new Vector3(0,-Takes.Ankle,Takes.Heel))*stature;
                var joint=BallJoint(foot);
                return joint+Turn.Rot(Turn.Mul(foot.Sole,Turn.About(Vector3.right,foot.Bend)),new Vector3(0,-Takes.Ball,part==2 ? 0 : -Takes.Tip))*stature;
            }

            // What rests on the ground stays exactly where it rests until it is lifted clear.
            float SoleClearance => .011f*stature;
            float SoleGap(in Cue cue,Vector3 point) => steps.Flight
                ? steps.SoleGap(cue.Ground.StepDistance(point),point.y) : point.y-Floor(cue,point);

            void Grip(ref Foot foot,in Cue cue)
            {
                float clear=SoleClearance;
                if (foot.Touch>0)
                {
                    var p=Sole(foot,foot.Touch);
                    if (SoleGap(cue,p)<clear)
                    {
                        var by=foot.Rests-p.Ground();
                        foot.Ankle+=by.World(0);
                        if (!foot.Planted) foot.Off+=by.World(0);
                        else if (!foot.Stepping) foot.At+=by;
                    }
                    else foot.Touch=0;
                }
                float least=clear;
                int now=0;
                var rests=foot.Rests;
                for (int part=1;part<=3;part++)
                {
                    var p=Sole(foot,part);
                    // The part that already bears him keeps doing so until another is clearly lower.
                    float h=SoleGap(cue,p)-(part==foot.Touch ? .004f*stature : 0);
                    if (h<least) (least,now,rests)=(h,part,part==foot.Touch ? foot.Rests : p.Ground());
                }
                (foot.Touch,foot.Rests)=(now,rests);
            }

            // The ground under a man on a rope is where he is going to land.
            static float Floor(in Cue cue,Vector3 p) => cue.Take=="Rope" ? cue.Floor-cue.ClimbHeight*(1-cue.Climb) :
                cue.Ground==null ? cue.Floor : cue.Ground.WalkFloor(p,out _);

            // ------------------------------------------------------------ boots

            void Plan(ref Foot foot,in Cue cue,int hip,bool contact,bool up,float dt,in Foot other,in Spot spot)
            {
                bool leaves=!foot.Planted;
                var off=foot.Off;
                Tread(ref foot,cue,hip,contact,up,dt,other,spot);
                Toe(ref foot,shown[hip+3],dt);
                if (Stands(foot)) foot.High=0;
                else Clear(ref foot,cue);
                if (foot.Stepping || climbing!=0 && !foot.Planted) foot.Touch=0;
                else Grip(ref foot,cue);
                // As long as his toes still rest on the ground it does not move at all.
                if (leaves && !foot.Planted && foot.Touch>0 && dt>0) (foot.OffSpeed,foot.Catch)=((foot.Off-off)/dt,Mathf.Max(foot.Catch,.2f));
                if (dt>0) foot.Going=foot.Last==default ? default : (foot.Ankle-foot.Last)/dt;
                foot.Last=foot.Ankle;
            }

            // Preserve one support until the other lands. Limit flight time at a run.
            float aloft;
            bool lastLeft;
            void Bear(in Cue cue,float dt)
            {
                bool l=(pose.Held&3)!=0,r=(pose.Held&12)!=0;
                left.Stays=right.Stays=false;
                (left.Bears,right.Bears)=(Stands(left),Stands(right));
                // On a knee it is that knee.
                bool kneels=gait<.6f && Mathf.Min(at[Takes.ShinL].y,at[Takes.ShinR].y)-root.y<.16f*stature;
                if (down || vaults || ropes || climbing!=0 || Boards(cue) || Leaps(cue) || braced || halts || lowers || kneels || shownHips.y<(dives ? .45f : .3f)) { left.Sent=right.Sent=false; aloft=0; return; }
                aloft=left.Bears || right.Bears ? 0 : aloft+dt;
                float runs=(gait-1.5f)*1.4f,most=Mathf.Lerp(.02f,.28f,runs),brief=Mathf.Lerp(.02f,.2f,runs);
                float reachL=Lasts(Takes.LegL,left,cue.Velocity),reachR=Lasts(Takes.LegR,right,cue.Velocity);
                if (left.Bears && (l || right.Bears && r)) left.Sent=false;
                if (right.Bears && (r || left.Bears && l)) right.Sent=false;
                // A step begun at a walk is finished, even if the take has changed its mind.
                left.Sent|=gait<1.8f && !l && left.Stepping;
                right.Sent|=gait<1.8f && !r && right.Stepping;
                bool stood=left.Bears && right.Bears,leftLasts=reachL>reachR || reachL==reachR && lastLeft;
                left.Bears&=reachL>0;
                right.Bears&=reachR>0;
                float toL=Due(left,3),toR=Due(right,12);
                left.Stays=!l && left.Planted && (left.Stepping ? left.Sent : reachL>0 && (right.Bears ? !r && leftLasts : toR>brief));
                right.Stays=!r && right.Planted && (right.Stepping ? right.Sent : reachR>0 && (left.Bears ? !l && !leftLasts : toL>brief));
                left.Sent&=left.Planted;
                right.Sent&=right.Planted;
                // When the next boot has to be down at the latest, and whether it will be. With both behind him it is time for the one further back.
                float need=Mathf.Max(.09f,Stands(left) || Stands(right) ? Mathf.Max(Stands(left) ? reachL : 0,Stands(right) ? reachR : 0)+most : most-aloft);
                if (!dives && need<(stood ? .28f : .42f) && Mathf.Min(Stands(left) ? 9 : toL,Stands(right) ? 9 : toR)>need+.03f)
                {
                    bool isLeft=stood ? !leftLasts : !Stands(left) && (Stands(right) || toL<toR || toL==toR && !lastLeft);
                    ref var next=ref isLeft ? ref left : ref right;
                    if (!next.Stepping || (isLeft ? toL : toR)>need+.04f)
                        Send(ref next,Ahead(isLeft ? Takes.LegL : Takes.LegR,cue,need),cue,need);
                }
                Over(ref left,Takes.LegL,3,cue);
                Over(ref right,Takes.LegR,12,cue);
                if (Stands(left)!=Stands(right)) lastLeft=Stands(left);
                Below(ref spotL,left,Takes.LegL,cue);
                Below(ref spotR,right,Takes.LegR,cue);
            }

            // A boot with the edge of a doorstep or a fallen man on its way takes one step over it, on to a single board or clear ground.
            void Over(ref Foot foot,int hip,int mask,in Cue cue)
            {
                bool edges=steps.Along!=default && !steps.Flight;
                if (!foot.Known || Stands(foot) || foot.Sent || cue.Velocity.sqrMagnitude<.06f || !edges && !AmongBodies()) return;
                float due=Lands(mask,foot.Spent),within=due<1 ? Mathf.Max(due,.12f) : .3f;
                Vector2 from=foot.Ankle.Ground(),means=Aims(hip,cue,within),to=Foothold(means,yaw,hip);
                float a=Up(from),b=Up(to),room=.17f*stature;
                if ((!edges || steps.Edge(Mathf.Min(a,b)-room,Mathf.Max(a,b)+room)==null) && !Crosses(from,to,yaw) && (to==means || !Crosses(from,means,yaw))) return;
                Send(ref foot,to,cue,within);
            }

            // How far a place is up the steps he is on.
            float Up(Vector2 p) => steps.Distance+Vector2.Dot(p-root.Ground(),steps.Along);

            // The nearest place for a boot where no edge runs under it. Its toes may stand over one.
            Vector2 Foothold(Vector2 p,float turned,int hip) => Beside(OnBoard(p,turned),turned,hip);
            Vector2 OnBoard(Vector2 p,float turned)
            {
                if (steps.Along==default || steps.Flight) return p;
                bool ascends=Vector2.Dot(Turn.Ahead(turned).Ground(),steps.Along)>=0;
                float d=Up(p),low=ascends ? Takes.Heel : Takes.Front+Takes.Tip,high=ascends ? Takes.Front+Takes.Tip : Takes.Heel;
                if (steps.Edge(d-low*stature,d+high*stature) is not { } edge) return p;
                float under=edge-high*stature-.01f,above=edge+(ascends ? Takes.Heel : Takes.Front)*stature+.01f;
                return p+steps.Along*((d-under<above-d ? under : above)-d);
            }

            // No boot goes up or down a doorstep in a moment.
            const float Lifts=5;
            float Grade(ref Foot foot,float ground,float dt) =>
                foot.Under=steps.Along==default || !foot.Known ? ground : Mathf.MoveTowards(foot.Under,ground,Lifts*dt);

            // The seconds until this boot bears him.
            float Due(in Foot foot,int mask)
            {
                // One that stands but bears him no more has yet to be lifted.
                if (foot.Planted) return foot.Stepping ? foot.Remaining : foot.Bears ? 0 : .3f;
                // Far from where the take has it, it takes as long as he needs to swing it there.
                return Mathf.Max(Lands(mask,foot.Spent),foot.Catch);
            }

            // The seconds until the take sets this boot down, 9 if not soon. The end of a step bears nobody any more.
            float Lands(int mask,bool spent=false)
            {
                int f=Frame,last=takes.Clips[clip].Start+takes.Clips[clip].Count,end=Mathf.Min(f+17,last);
                for (int i=f,on=0;i<end;i++)
                {
                    if ((takes.Flags(i)&mask)==0) { spent=false; on=0; }
                    else if (!spent && ++on==4) return (i-3-f)/(Takes.Fps*Mathf.Max(rate,.5f));
                }
                // How he goes on after the take has run out is not settled yet. It may be down the moment it does.
                return end<last ? 9 : (end-f)/(Takes.Fps*Mathf.Max(rate,.5f));
            }

            // And for how much longer that leg reaches the ground there while he goes on.
            float Lasts(int hip,in Foot foot,Vector2 going)
            {
                float most=(Takes.Thigh+Takes.Shin)*stature,n=going.magnitude;
                var d=at[hip]-foot.Ankle;
                // At a walk his hips give way a little first.
                d.y-=.05f*stature*Mathf.Clamp01(2.2f-gait);
                float room=most*most-d.y*d.y-d.x*d.x-d.z*d.z;
                if (n<.05f) return room>0 ? 9 : 0;
                float along=(d.x*going.x+d.z*going.y)/n;
                room+=along*along;
                return room<=0 ? 0 : Mathf.Max(0,(Mathf.Sqrt(room)-along)/n);
            }

            // It comes down in that time as far ahead as he can swing it, but not behind him: then it takes longer.
            void Send(ref Foot foot,Vector2 landing,in Cue cue,float within)
            {
                float left=foot.Stepping ? foot.Remaining : 9,n=cue.Velocity.magnitude;
                if (!foot.Stepping) Raise(ref foot,cue,landing,Hard);
                foot.Sent=foot.Stays=true;
                foot.Lacks=0;
                if (n>.5f)
                {
                    var way=cue.Velocity/n;
                    float has=Vector2.Dot(foot.Pace,way),lands=Vector2.Dot(Strikes(cue),way),most=Mathf.Max(0,Mathf.Min(4*has+2*lands,2*has+4*lands));
                    float far=Vector2.Dot(landing-foot.At,way),room=.1f*stature+Mathf.Min(.11f*n,.3f*stature);
                    foot.Lacks=Mathf.Clamp(far-(Swift*within+most)*within/6,0,room);
                    // Even so it may take longer, and he is further on by then.
                    float slow=6*n-most,rest=far-foot.Lacks-n*within;
                    within=Mathf.Max(within,(slow+Mathf.Sqrt(Mathf.Max(0,slow*slow+24*Swift*rest)))/(2*Swift));
                }
                if (within<left-.01f && !foot.Passes) foot.StepTime=Mathf.Min(within,.5f)/(1-foot.Step);
            }
            // At a sprint he throws it forward harder.
            float Swift => Mathf.Lerp(Hard,100,(gait-2)*.5f);

            // Where a boot that comes down so many seconds from now can bear him for as long as possible, and the nearest place it can stand.
            Vector2 Ahead(int hip,in Cue cue,float within) => Foothold(Aims(hip,cue,within),yaw,hip);
            Vector2 Aims(int hip,in Cue cue,float within)
            {
                float n=cue.Velocity.magnitude,high=at[Hips].y-root.y-Takes.Ankle*stature,leg=.83f*stature;
                var from=(at[Hips]+Turn.Rot(Turn.Yaw(yaw),new Vector3((hip==Takes.LegL ? .08f : -.08f)*stature,0,0))).Ground();
                return n<.05f ? from : from+cue.Velocity*(within+Mathf.Min(.11f,.7f*Mathf.Sqrt(Mathf.Max(.01f,leg*leg-high*high))/n))+cue.Trend*(.5f*within*Mathf.Min(within,.3f));
            }

            void Below(ref Spot spot,in Foot foot,int hip,in Cue cue)
            {
                if (!foot.Sent) return;
                float n=cue.Velocity.magnitude,past=n<.05f ? 0 : Vector2.Dot(at[hip].Ground()-foot.At,cue.Velocity)/n;
                spot=foot.Stepping ? new Spot { At=Open(foot) ? Ahead(hip,cue,foot.Remaining)-(n<.05f ? default : cue.Velocity*(foot.Lacks/n)) : foot.To, Yaw=yaw } :
                    new Spot { At=foot.At, Yaw=foot.Yaw, Pitch=-1.1f*Mathf.SmoothStep(0,1,(past/stature-.08f)/.45f) };
            }

            // Where a boot is now, standing or in the air.
            static Vector2 Here(in Foot foot) => Stands(foot) ? foot.At : foot.Ankle.Ground();

            // One boot bears him until the other is all but down, or as long as his leg reaches.
            bool CanLift(int hip,in Foot foot,in Foot other) => other.Bears && Stands(other) ||
                gait<1.8f && (other.Stepping && other.Step>.8f || Short(hip,foot)>.05f*stature);

            // Transfer support through a step whenever the current plant no longer fits.
            void Tread(ref Foot foot,in Cue cue,int hip,bool contact,bool up,float dt,in Foot other,in Spot spot)
            {
                float s=stature;
                int mask=hip==Takes.LegL ? 3 : 12;
                var sole=Turn.Mul(turn[hip+2],SoleBind);
                var ankle=at[hip+2];
                if (climbing!=0)
                {
                    (ankle,sole)=OnStairs(pose,hip,climbing,stair);
                    foot.Under=Floor(cue,ankle);
                }
                else if (cue.Take!="Rope") ankle.y+=(Grade(ref foot,Floor(cue,ankle),dt)-root.y)*Mathf.Clamp01((shownHips.y-.3f)/.25f);
                var (own,pitch)=Lies(sole);
                // Up on its toes, a boot stands well behind its ankle.
                var bearing=ContactSole(sole,own,pitch,pose.Held,(at[hip+1].y-root.y)/s);
                var to=foot.Wants=Under(ankle/s,bearing,own,pitch,out _)*s;
                if (foot.Climbs!=(climbing!=0))
                {
                    // On to the stairs or off them a boot in the air goes on from where it is.
                    foot.Climbs=climbing!=0;
                    foot.Was=ankle.Ground();
                    if (foot.Known && !Stands(foot)) Part(ref foot,ankle,sole,Vector2.zero,.25f);
                }
                var swings=foot.Known && dt>0 ? (ankle.Ground()-foot.Was)/dt : Vector2.zero;
                float pace=swings.magnitude;
                foot.Was=ankle.Ground();
                bool placed=braced || halts || lowers || foot.Sent;
                if (!contact || placed) foot.Spent=false;
                contact&=!foot.Spent;
                // While one take fades into the next he steps to where the new one will have that boot.
                if (contact && climbing==0 && gait<.6f && since<calm)
                {
                    var next=Meant(pose,hip,Turn.Mul(turn[Hips],Turn.Inv(shown[Hips])),root,s);
                    (to,own)=(next.At,next.Yaw);
                }
                if (contact && !placed && shownHips.y>.35f && (pendingBodies!=null || nearbyCount!=0) &&
                    (!Stands(foot) || CanLift(hip,foot,other)))
                    to=Beside(to,own,hip);
                // Going down, the heel of the boot behind him comes up with that knee, as the take has it.
                if (placed) (contact,to,own,pitch)=(true,spot.At,spot.Yaw,lowers && Stands(foot) ? Mathf.Clamp(pitch,Mathf.Min(spot.Pitch,0),0) : spot.Pitch);
                if (!foot.Known)
                {
                    foot.Known=true;
                    foot.Ankle=ankle;
                    foot.Sole=sole;
                    if (contact)
                    {
                        (foot.At,foot.Yaw,foot.Pitch,foot.Planted)=(to,own,pitch,true);
                        Lay(ref foot,cue);
                    }
                }
                // Just down, or told to stand another way, a boot on the ground rolls over to it.
                if (Stands(foot) && (foot.Placed!=placed || foot.Rolls)) (foot.Extra,foot.Rolls)=(foot.Pitch-pitch,false);
                foot.Placed=placed;
                if (!contact && (foot.Stepping || foot.Planted)) Part(ref foot,ankle,sole,swings,Lands(mask));
                else if (contact && foot.Stepping)
                {
                    // A late change of landing needs a fresh step.
                    if (gait<1.8f && !foot.Passes && !Open(foot) && (to-foot.To).sqrMagnitude>.0144f*s*s)
                        Raise(ref foot,cue,to,Hard);
                }
                else if (contact && !foot.Planted)
                {
                    if (placed) Raise(ref foot,cue,to,halts || lowers ? Hard : gait>.6f ? 60 : 13);
                    else if (Mathf.Abs(pitch)<(shownHips.y is >.35f and <.7f ? 1.5f : 1.1f))
                    {
                        // Down where it is now and as it is now, not where the take would have it.
                        foot.Ankle=ankle+foot.Off;
                        foot.Sole=Turn.Mul(Turn.Exp(foot.OffTurn),sole);
                        Clear(ref foot,cue);
                        var (here,lies,stood,faced)=(foot.Ankle,foot.Sole,foot.At,foot.Yaw);
                        float above=Set(ref foot,cue,here,lies);
                        // Hardly lifted, it goes back to where it stood.
                        if ((foot.At-stood).sqrMagnitude<.0025f*s*s && Mathf.Abs(Turn.Wrap(foot.Yaw-faced))<.25f)
                        {
                            (foot.At,foot.Yaw)=(stood,faced);
                            Lay(ref foot,cue);
                        }
                        // Still swinging through, it finishes its step first.
                        if (above>.05f*s && foot.Going.Ground().magnitude>4 ||
                            shownHips.y>.35f && AmongBodies() && !Free(new BootSole(foot.Yaw,stature),foot.At))
                            Raise(ref foot,cue,to,Hard);
                        else
                        {
                            Roll(foot,foot.Pitch,s,out var on,out var laid);
                            foot.Off=here-on;
                            foot.OffTurn=TurnGap(lies,laid);
                            foot.OffSpeed=foot.OffTurnSpeed=default;
                            foot.Extra=foot.Pitch-pitch;
                            foot.Planted=true;
                        }
                    }
                }
                if (Stands(foot))
                {
                    var off=to-foot.At;
                    // On his way a boot that stands further on than the take has it only bears him longer.
                    float n=cue.Velocity.magnitude;
                    if (n>.6f && !placed) off-=cue.Velocity*(Mathf.Clamp(Vector2.Dot(off,cue.Velocity)/n,-.35f*s,0)/n);
                    float strain=off.magnitude/s,bent=Mathf.Abs(Turn.Wrap(own-foot.Yaw));
                    bool astray=halts ? strain>Loose || bent>.5f : braced || lowers ? strain>.05f || bent>.35f :
                        labours ? strain>.08f || bent>.35f : act>=0 && !easy ? strain>.3f || bent>.55f :
                        !up ? strain>.17f || bent>.6f : other.Planted ? strain>Loose || bent>.45f : strain>.3f;
                    if (astray && CanLift(hip,foot,other))
                        Raise(ref foot,cue,to,halts || lowers && gait>.6f ? Hard : clock<due ? 40 : braced || act<0 && gait<.4f ? 11 : 22);
                }

                if (foot.Stepping) StepOn(ref foot,hip,cue,to,own,pitch,dt);
                else if (foot.Planted)
                {
                    float lands=foot.Off.Ground().sqrMagnitude<1e-4f*s*s ? foot.Off.y-1.5f*dt : 9;
                    Settle(ref foot.Off,ref foot.OffSpeed,.03f,dt);
                    if (foot.Off.y>lands) (foot.Off.y,foot.OffSpeed.y)=(Mathf.Max(0,lands),0);
                    Settle(ref foot.OffTurn,ref foot.OffTurnSpeed,.03f,dt);
                    foot.Extra*=Mathf.Exp(-12*dt);
                    foot.Pitch=pitch+foot.Extra;
                    Roll(foot,foot.Pitch,s,out foot.Ankle,out foot.Sole);
                    foot.Ankle+=foot.Off;
                    foot.Sole=Turn.Mul(Turn.Exp(foot.OffTurn),foot.Sole);
                }
                else
                {
                    Glide(ref foot.Off,ref foot.OffSpeed,Vector3.zero,Vector3.zero,foot.Catch,dt);
                    foot.Catch=Mathf.Max(0,foot.Catch-dt);
                    Settle(ref foot.OffTurn,ref foot.OffTurnSpeed,.07f,dt);
                    foot.Ankle=ankle+foot.Off;
                    foot.Sole=Turn.Mul(Turn.Exp(foot.OffTurn),sole);
                    // It is off the ground while it travels, the higher the faster, or it stands still.
                    float behind=foot.Off.Ground().magnitude/s,hastes=Mathf.Clamp01(2.5f*behind-.2f);
                    bool travels=pace>(foot.Lift>0 ? .16f : .28f) || behind>(foot.Lift>0 ? .008f : .02f);
                    foot.Lift=Mathf.MoveTowards(foot.Lift,travels ? (.015f+.015f*Mathf.Clamp01(pace-.3f)+.04f*hastes)*s : 0,dt*(travels ? 1.3f+2*hastes : .35f));
                }
            }

            Spot Meant(Takes.Pose take,int hip,Quaternion face,Vector3 origin,float scale)
            {
                var (ankle,sole,knee)=TakeFoot(take,hip,face,origin,scale);
                var (yaw,pitch)=Lies(sole);
                var bearing=ContactSole(sole,yaw,pitch,take.Held,knee);
                return new Spot { At=Under(ankle/scale,bearing,yaw,pitch,out _)*stature, Yaw=yaw, Pitch=pitch };
            }

            // Use the hinge for yaw when the toes point straight down.
            static (float yaw,float pitch) Lies(in Quaternion sole)
            {
                var side=Turn.Rot(sole,Vector3.right);
                var toes=Turn.Rot(sole,new Vector3(0,0,-1));
                float x=toes.x+side.z,z=toes.z-side.x,n=Mathf.Sqrt(x*x+z*z);
                return n<.05f ? (0,0) : (Mathf.Atan2(-x,-z),Mathf.Atan2(toes.y,(toes.x*x+toes.z*z)/n));
            }

            // Match the recorded swing from the actual release position and velocity.
            void Part(ref Foot foot,Vector3 ankle,in Quaternion sole,Vector2 swings,float due)
            {
                var going=foot.Stepping ? foot.Going.Ground() : Vector2.zero;
                (foot.StepTime,foot.Planted)=(0,false);
                foot.Off=foot.Ankle-ankle+swings.World(0)*step;
                foot.OffSpeed=(going-swings).World(0);
                // It is back where the take has it by the time that sets it down, or as soon as he can swing it there.
                foot.Catch=Mathf.Clamp(Mathf.Max(due<1 ? due : .25f,Swings(-foot.Off.Ground(),foot.OffSpeed.Ground(),Vector2.zero,Hard)),.12f,.45f);
                foot.OffTurn=TurnGap(foot.Sole,sole);
                foot.OffTurnSpeed=default;
                foot.Lift=0;
            }

            // The spot a boot stands on if it comes down as it is, and how far above it it still is.
            float Set(ref Foot foot,in Cue cue,Vector3 ankle,in Quaternion sole)
            {
                (foot.Yaw,foot.Pitch)=Lies(sole);
                foot.At=Under(ankle/stature,sole,foot.Yaw,foot.Pitch,out float low)*stature;
                Lay(ref foot,cue);
                return low*stature-foot.Floor;
            }

            // Where the ankle would stand if the boot lay flat on the part it touches down with now, and how low that part is.
            static Vector2 Under(Vector3 ankle,in Quaternion sole,float turned,float pitch,out float low)
            {
                var (r,h)=Pivot(pitch);
                var pivot=ankle-Turn.Rot(sole,Vector3.up)*(Takes.Ankle-h)+Turn.Rot(sole,new Vector3(0,0,-1))*r;
                var way=Turn.Ahead(turned);
                low=pivot.y-h;
                return new Vector2(pivot.x-way.x*r,pivot.z-way.z*r);
            }

            void Lay(ref Foot foot,in Cue cue)
            {
                var mid=foot.At.World(root.y);
                foot.Floor=Footing(cue,foot.At,foot.Yaw);
                foot.Tilt=steps.Along!=default ? 0 : Tilt(cue,mid,Turn.Ahead(foot.Yaw),stature);
            }

            // How high the ground is that bears a boot there. On a board the ball of his foot does, and his heel or toes may be over the edge.
            float Footing(in Cue cue,Vector2 at,float turned) => Floor(cue,at.World(root.y)+(steps.Along!=default ? Turn.Ahead(turned)*(Takes.Front*stature) : default));

            // How the ground rises from his heel to the ball of his foot.
            static float Tilt(in Cue cue,Vector3 mid,Vector3 way,float s) => cue.Ground==null ? 0 :
                Mathf.Clamp(Mathf.Atan2(Floor(cue,mid+way*(Takes.Front*s))-Floor(cue,mid-way*(Takes.Heel*s)),(Takes.Front+Takes.Heel)*s),-.5f,.5f);

            // A boot that is off the ground stays off it, heel, ball and toe.
            void Clear(ref Foot foot,in Cue cue)
            {
                float low=float.MaxValue;
                for (int part=1;part<=3;part++)
                {
                    var p=Sole(foot,part);
                    low=Mathf.Min(low,p.y-Floor(cue,p));
                }
                // The take lifts it over every edge.
                if (climbing!=0) { foot.High=Mathf.Max(0,low); return; }
                float least=foot.Stepping ? .022f*stature*Mathf.Clamp01(7*Mathf.Min(foot.Step,1-foot.Step)) : foot.Lift;
                float push=Mathf.Max(0,least-low);
                foot.Push=steps.Along==default || foot.Last==default ? push : Mathf.MoveTowards(foot.Push,push,Lifts*step);
                foot.High=low+foot.Push;
                foot.Ankle.y+=foot.Push;
            }

            // The pivot switches from heel to toe as the heel rises.
            static (float ahead,float high) Pivot(float pitch) => pitch>=0 ? (-Takes.Heel,0) : (Takes.Front,Takes.Ball);

            // Preserve the rear boot's roll when kneeling to avoid pulling the hips sideways.
            static Quaternion ContactSole(in Quaternion sole,float yaw,float pitch,int held,float knee) =>
                LevelOf(held)==Level.Knee && knee<.22f ? Planted(yaw,pitch) : sole;

            static Quaternion Planted(float yaw,float pitch) => Turn.Mul(Turn.Yaw(yaw),Turn.About(Vector3.right,pitch));

            // Heel, flat, then ball, about a spot that does not move.
            static void Roll(in Foot foot,float pitch,float s,out Vector3 ankle,out Quaternion sole)
            {
                var way=Turn.Ahead(foot.Yaw);
                sole=Planted(foot.Yaw,foot.Tilt+pitch);
                var u=Turn.Rot(sole,Vector3.up);
                var v=Turn.Rot(sole,new Vector3(0,0,-1));
                var (r,h)=Pivot(pitch);
                var pivot=new Vector3(foot.At.x,foot.Floor,foot.At.y)+
                    (way*(Mathf.Cos(foot.Tilt)*r-Mathf.Sin(foot.Tilt)*h)+new Vector3(0,Mathf.Sin(foot.Tilt)*r+Mathf.Cos(foot.Tilt)*h,0))*s;
                ankle=pivot+(u*(Takes.Ankle-h)-v*r)*s;
            }

            // As hard as a man can swing a boot, in m/s².
            const float Hard=90;

            // The least time in which it gets from one place, at one speed, to another at another.
            static float Swings(Vector2 way,Vector2 pace,Vector2 lands,float swing)
            {
                float far=way.magnitude;
                if (far<.01f) return 0;
                way/=far;
                float a=Vector2.Dot(pace,way),b=Vector2.Dot(lands,way),has=Mathf.Max(0,Mathf.Min(4*a+2*b,2*a+4*b));
                return (Mathf.Sqrt(has*has+24*swing*far)-has)/(2*swing);
            }

            // Retarget the swing without losing its current velocity.
            static void Glide(ref Vector3 p,ref Vector3 v,Vector3 to,Vector3 lands,float left,float dt)
            {
                if (left<=dt) { (p,v)=(to,lands); return; }
                float h=dt/left;
                Vector3 d=to-p,b=3*d-(2*v+lands)*left,c=(v+lands)*left-2*d;
                p+=(v*left+(b+c*h)*h)*h;
                v+=(2*b+3*h*c)*(h/left);
            }

            // Running, he does not wait for a boot to come to rest above its spot: it strikes the ground.
            Vector2 Strikes(in Cue cue) => cue.Velocity*(.5f*Mathf.Clamp01((gait-2)*.5f));

            // Start with the current height and momentum, including a boot already in flight.
            void Raise(ref Foot foot,in Cue cue,Vector2 to,float swing)
            {
                // One that stands has no speed yet, though its heel may be rolling up.
                var going=Stands(foot) ? Vector2.zero : foot.Going.Ground();
                foot.FromLift=Mathf.Max(0,Set(ref foot,cue,foot.Ankle,foot.Sole));
                (foot.From,foot.FromFloor,foot.FromPitch)=(foot.At,foot.Floor,foot.Pitch);
                (foot.Step,foot.To,foot.Pace,foot.Lacks)=(0,to,new Vector3(going.x,going.y,0),0);
                foot.StepTime=Mathf.Clamp(Swings(to-foot.At,going,Strikes(cue),swing),foot.Planted && foot.FromLift<.03f*stature ? .16f : .08f,.5f);
                foot.Rise=foot.FromLift>.04f*stature ? Mathf.Clamp(foot.Going.y,-2,1.5f) : 9;
                foot.Planted=true;
                (foot.Passes,foot.Over,foot.OverSpeed)=(false,foot.FromLift,foot.Rise>8 ? 0 : foot.Rise);
                foot.Off=foot.OffTurn=foot.OffSpeed=foot.OffTurnSpeed=default;
            }

            // One deliberate step to where the stance wants the boot. From half way on he has made up his mind where that is.
            const float Settled=.55f;
            static bool Open(in Foot foot) => foot.Step<Settled || foot.Passes && foot.Remaining>.2f;
            void StepOn(ref Foot foot,int hip,in Cue cue,Vector2 to,float own,float pitch,float dt)
            {
                float left=foot.Remaining,shift=(to-foot.To).magnitude;
                bool open=Open(foot);
                if (open)
                {
                    (foot.To,foot.ToYaw)=(to,own);
                    if (gait<1.8f && shift>.03f*stature) foot.StepTime=(left=Mathf.Max(left,Mathf.Sqrt(6*shift/Hard)))/(1-foot.Step);
                }
                // Slowed down while it swings, he sets it down no further off than his leg will reach by then.
                float tall=at[hip].y-root.y-(Takes.Ankle+.09f)*stature,leg=(Takes.Thigh+Takes.Shin)*stature;
                var below=at[hip].Ground()+cue.Velocity*left;
                var off=foot.To-below;
                foot.To=Vector2.MoveTowards(foot.To,below+Vector2.ClampMagnitude(off,Mathf.Sqrt(Mathf.Max(.01f,leg*leg-tall*tall))),9*dt);
                foot.To=Foothold(foot.To,foot.ToYaw,hip);
                // At a walk it comes up before it travels and is there a moment before it is down.
                bool stood=foot.Rise>8;
                var strikes=Strikes(cue);
                float calm=Mathf.Clamp01(2.2f-gait);
                float travels=left*Mathf.Max(0,1-.1f*calm/(1-foot.Step)),waits=stood && foot.Step<=.07f*calm ? 1 : 0;
                var lands=new Vector3(foot.To.x,foot.To.y,foot.Yaw+Turn.Wrap(foot.ToYaw-foot.Yaw));
                foot.Passes=foot.Passes || Crosses(foot.At,foot.To,foot.ToYaw);
                if (foot.Passes)
                {
                    strikes=Vector2.zero;
                    Pass(ref foot,lands,at[hip].y,open,ref left,out travels,out waits,dt);
                }
                if (waits<=0)
                {
                    var p=new Vector3(foot.At.x,foot.At.y,foot.Yaw);
                    Glide(ref p,ref foot.Pace,lands,new Vector3(strikes.x,strikes.y,0),travels,dt);
                    (foot.At,foot.Yaw)=(new Vector2(p.x,p.y),p.z);
                }
                foot.Step=Mathf.Min(1,foot.Step+dt/foot.StepTime);
                // Walking he sets it down, running it strikes the ground from above.
                float u=foot.Step,ease=u*u*(3-2*u),far=Mathf.Min(1,(foot.To-foot.From).magnitude),falls=1-Mathf.Lerp(u*u,ease,calm);
                float high=Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.PI*u)),u<.5f ? 2 : 1+calm);
                float under=Footing(cue,foot.To,foot.ToYaw);
                // Up a step it is over the edge before it gets there, down one it is past it before it sinks.
                float sinks=Mathf.Clamp01(under>foot.FromFloor ? u*1.7f : (u-.4f)/.6f);
                foot.Floor=steps.Along==default ? Mathf.Lerp(foot.FromFloor,under,ease) :
                    Mathf.MoveTowards(foot.Floor,Mathf.Lerp(foot.FromFloor,under,sinks*sinks*(3-2*sinks)),Lifts*dt);
                float push=(stood ? -.42f*Mathf.Sin(Mathf.PI*Mathf.Min(1,u*1.55f))*(1-u) : 0)+.14f*Mathf.Sin(Mathf.PI*Mathf.Clamp01((u-.55f)/.45f));
                foot.Pitch=Mathf.Lerp(foot.FromPitch,pitch,ease)+push;
                foot.Extra=0;
                Roll(foot,foot.Pitch,stature,out foot.Ankle,out foot.Sole);
                float arc=Mathf.Max(.03f*far*stature,(.04f+.16f*far)*stature-(stood ? 0 : .6f*foot.FromLift))*high+foot.FromLift*falls+(stood ? 0 : foot.Rise*foot.StepTime*u*(1-u)*(1-u));
                if (!foot.Passes) (foot.Over,foot.OverSpeed)=(arc,dt>0 ? (arc-foot.Over)/dt : 0);
                foot.Ankle.y+=foot.Over;
                if (u<1) return;
                (foot.At,foot.Yaw,foot.StepTime,foot.Rolls)=(foot.To,foot.ToYaw,0,true);
                Lay(ref foot,cue);
            }

            // Carry the bend axis from the take so a fully extended joint still has a hinge.
            Vector3 Hinge(int top,Vector3 end,Vector3 target,out Vector3 along)
            {
                along=(target-at[top]).normalized;
                var h=Turn.Rot(Turn.Between((end-at[top]).normalized,along),Turn.Rot(turn[top],Vector3.right));
                return (h-along*Vector3.Dot(h,along)).normalized;
            }

            LandingSurface WindowRoom => Owner.WindowBlend && underfoot is { Enclosed:true } ? underfoot : null;

            // At a high slit, roll up on the ball without changing the planted contact for the next step.
            Vector3 AtSill(int hip,in Foot foot,out Quaternion sole)
            {
                sole=foot.Sole;
                if (!foot.Planted || !Owner.WindowBlend || Owner.PortLift<=0) return foot.Ankle;
                float need=Short(hip,foot);
                if (need<=0) return foot.Ankle;
                var ball=BallJoint(foot);
                var arm=ball-foot.Ankle;
                float radius=arm.magnitude;
                float angle=Mathf.Acos(Mathf.Min(1,(need-arm.y)/radius))-Mathf.Acos(-arm.y/radius);
                var roll=Turn.About(Turn.Rot(sole,Vector3.right),angle);
                sole=Turn.Mul(roll,sole);
                return ball-Turn.Rot(roll,arm);
            }

            Vector3 LegTarget(int hip,in Foot foot,Vector3 travel,out Quaternion boot,out Quaternion toe,out Vector3 along,out Vector3 hinge)
            {
                // The higher a boot swings, the more it goes with his hips.
                var to=foot.Ankle;
                to.y+=foot.WinterLift;
                if (!foot.Planted) to+=travel*Mathf.Clamp01((to.y-root.y)/(.6f*stature)-.2f);
                boot=Turn.Mul(foot.Sole,FootBind);
                toe=Turn.Mul(boot,Turn.About(Vector3.right,Instep+foot.Bend));
                if (WindowRoom is { } room)
                {
                    if (foot.Planted && Owner.PortLift>0)
                    {
                        to=AtSill(hip,foot,out var sole);
                        boot=Turn.Mul(sole,FootBind);
                    }
                    var tip=(Turn.Rot(boot,Takes.Offsets[hip+3])+Turn.Rot(toe,Vector3.up)*Takes.ToeReach)*stature;
                    to=room.Inside(to,Takes.AnkleRadius*stature);
                    to+=room.Inside(to+tip,Takes.ToeRadius*stature)-(to+tip);
                }
                if ((to-at[hip]).sqrMagnitude<Squat*Squat*stature*stature)
                {
                    // Folded as far as it goes, his heel gives way, and his toes stay as high as they stand.
                    var ball=Turn.Rot(boot,Takes.Offsets[hip+3])*stature;
                    float high=to.y+ball.y,length=ball.magnitude;
                    to=at[hip]+(to-at[hip]).normalized*(Squat*stature);
                    float down=Mathf.Clamp(high-to.y,-length,length);
                    var lies=(ball.Ground().normalized*Mathf.Sqrt(length*length-down*down)).World(down);
                    boot=Turn.Mul(Turn.Between(ball/length,lies/length),boot);
                }
                along=(to-at[hip]).normalized;
                // A knee has one hinge, across the thigh, wherever the boot goes.
                hinge=Turn.Rot(turn[hip],Vector3.right);
                hinge=(hinge-along*Vector3.Dot(hinge,along)).normalized;
                if (behind>.003f)
                {
                    // Behind a wall the knees point where his boots do: ahead and a little apart.
                    float apart=(hip==Takes.LegL ? -1 : 1)*(.08f+.4f*Own(67));
                    var own=Vector3.Cross(along,Turn.Ahead(posed+apart)).normalized;
                    hinge=Vector3.Lerp(hinge,own,Mathf.Min(1,behind)).normalized;
                }
                if (foot.Stepping && foot.Passes && foot.Over>0)
                {
                    // Over somebody the knee goes out to its own side, clear of what he carries before him.
                    var own=Vector3.Cross(along,Turn.Ahead(yaw+(hip==Takes.LegL ? -Turnout : Turnout))).normalized;
                    hinge=Vector3.Lerp(hinge,own,Mathf.Min(1,foot.Over/(.35f*stature))).normalized;
                }
                return to;
            }

            bool BracedKnee => Owner.WindowBlend || LevelOf(pose.Held)==Level.Knee && gait<.6f && !down;

            Vector3 KneeAtGrip(int hip,in Foot foot)
            {
                var to=LegTarget(hip,foot,at[Hips]-carry,out _,out _,out var along,out var hinge);
                return Joint(at[hip],to,Takes.Thigh*stature,Takes.Shin*stature,Vector3.Cross(hinge,along),out _);
            }

            void Leg(int hip,in Foot foot,float dt=0)
            {
                var to=LegTarget(hip,foot,carry,out var boot,out var toe,out var along,out var hinge);
                var knee=PlaceLeg(hip,to,Vector3.Cross(hinge,along),hinge);
                bool brace=BracedKnee;
                if (brace || foot.Tuck!=0)
                {
                    ref var planted=ref hip==Takes.LegL ? ref left : ref right;
                    float angle=brace && handL.On is (On.Weapon or On.Load) && handR.On==On.Weapon ?
                        UnderSleeve(hip,knee,along) : 0;
                    Follow(ref planted.Tuck,ref planted.TuckSpeed,angle,handL.On==On.Load ? LoadGripTime : .05f,dt);
                    if (Mathf.Abs(planted.Tuck)>.001f)
                    {
                        var by=Turn.About(along,planted.Tuck);
                        knee=at[hip+1]=at[hip]+Turn.Rot(by,knee-at[hip]);
                        turn[hip]=Turn.Mul(by,turn[hip]);
                        turn[hip+1]=Turn.Mul(by,turn[hip+1]);
                    }
                    else if (angle==0) planted.Tuck=planted.TuckSpeed=0;
                }
                turn[hip+2]=boot;
                Join(hip+3);
                turn[hip+3]=toe;
                if (WindowRoom is { } room)
                {
                    var inside=room.Inside(knee,Takes.KneeRadius*stature);
                    if (inside!=knee) KeepKnee(hip,inside,(knee-inside).normalized);
                }
            }

            // The forearm can rest outside the leading knee. Keep hip, boot and grips fixed.
            float UnderSleeve(int hip,Vector3 knee,Vector3 axis)
            {
                bool left=hip==Takes.LegL;
                int joint=left ? Takes.ForearmL : Takes.ForearmR;
                var elbow=at[joint];
                var hand=Palm(joint+1);
                float room=(Sleeve+Takes.KneeRadius)*stature;
                if (Mathf.Max(knee.y,at[hip].y)+room<Mathf.Min(elbow.y,hand.y)) return 0;
                var thigh=knee-at[hip];
                // Nearest point on the sleeve to the thigh, including the hand on the pouch.
                var sleeve=hand-elbow;
                var normal=Vector3.ProjectOnPlane(sleeve,thigh);
                var near=elbow+sleeve*Mathf.Clamp01(Vector3.Dot(at[hip]-elbow,normal)/Mathf.Max(1e-8f,normal.sqrMagnitude));
                float t=Mathf.Clamp01(Vector3.Dot(near-at[hip],thigh)/thigh.sqrMagnitude);
                var offset=thigh*t;
                var delta=at[hip]+offset-near;
                float gap=delta.magnitude;
                if (gap>=room) return 0;
                var tangent=Vector3.Cross(axis,offset);
                float by=Mathf.Min(Turnout,Mathf.Atan2(room-gap,tangent.magnitude));
                if (handL.On==On.Load) return Mathf.Sign(Vector3.Dot(tangent,delta))*by;
                return left ? -by : by;
            }

            // As far as a knee folds, in degrees: 150 to 160 kneeling on the heel (Hefzy et al. 1997), 157 on average squatting (Hemmerich et al. 2006).
            internal const float KneeFlexion=160;
            static readonly float Squat=Mathf.Sqrt(Takes.Thigh*Takes.Thigh+Takes.Shin*Takes.Shin+
                2*Takes.Thigh*Takes.Shin*Mathf.Cos(KneeFlexion*Mathf.Deg2Rad));

            Vector3 PlaceLeg(int hip,Vector3 goal,Vector3 pole,Vector3? axis=null)
            {
                float a=Takes.Thigh*stature,b=Takes.Shin*stature;
                var leg=goal-at[hip];
                if (leg.sqrMagnitude<Squat*Squat*stature*stature) goal=at[hip]+(leg==default ? Vector3.down : leg.normalized)*(Squat*stature);
                var knee=Joint(at[hip],goal,a,b,pole,out var end);
                var thigh=(knee-at[hip])/a;
                var shin=(end-knee)/b;
                // A walking boot fixes the hinge. A trailing leg follows the solved bend.
                var hinge=axis ?? Vector3.Cross(shin,thigh);
                if (!axis.HasValue) hinge=hinge.sqrMagnitude<1e-6f ? Turn.Rot(turn[hip],Vector3.right) : hinge.normalized;
                turn[hip]=Turn.Limb(hinge,thigh);
                turn[hip+1]=Turn.Limb(hinge,shin);
                at[hip+1]=knee;
                at[hip+2]=end;
                return knee;
            }

            // The foot bone runs down the instep, so a level toe is bent up by this much.
            const float Instep=.4847f;

            // The toe goes after the bend the take has, and lies on the ground while the heel is up.
            void Toe(ref Foot foot,in Quaternion own,float dt)
            {
                var joint=BallJoint(foot);
                bool rolls=Stands(foot) && foot.Pitch<-.1f,flat=!rolls && (foot.Stepping ? foot.Step>.5f : foot.Planted && foot.Pitch<.1f);
                float side=own.w<0 ? -1 : 1,least=-1,heel=Mathf.Clamp(-foot.Pitch,0,1.3f);
                float bend=rolls || flat || braced ? heel : Mathf.Max(.45f*heel,Mathf.Clamp(2*Mathf.Atan2(own.x*side,own.w*side)-Instep,-.35f,1.1f));
                float h=(joint.y-foot.Floor)/stature,r=Mathf.Sqrt(Takes.Ball*Takes.Ball+Takes.Tip*Takes.Tip);
                if (h<r)
                {
                    var ahead=Turn.Rot(foot.Sole,new Vector3(0,0,-1));
                    least=Mathf.Min(1.35f,Mathf.Asin(Mathf.Clamp(-Mathf.Max(h,0)/r,-1,1))+Mathf.Atan2(Takes.Ball,Takes.Tip)+(foot.Planted ? foot.Tilt : 0)-Mathf.Asin(Mathf.Clamp(ahead.y,-1,1)));
                }
                float was=foot.Bend;
                Follow(ref foot.Bend,ref foot.BendSpeed,Mathf.Max(bend,least),flat ? .03f : .06f,dt);
                if (rolls) least=Mathf.Max(bend,least);
                else if (foot.Bend>least) return;
                (foot.Bend,foot.BendSpeed)=(least,dt>0 ? (least-was)/dt : 0);
            }

            // With both ends fixed, an elbow or knee can move only on this circle.
            static float JointCircle(Vector3 start,Vector3 joint,Vector3 axis,out Vector3 centre)
            {
                centre=start+axis*Vector3.Dot(joint-start,axis);
                return (joint-centre).magnitude;
            }

            static Vector3 Joint(Vector3 a,Vector3 target,float l1,float l2,Vector3 pole,out Vector3 end)
            {
                var d=target-a;
                float r=d.magnitude;
                var n=r>1e-6f ? d/r : Vector3.down;
                r=Mathf.Clamp(r,Mathf.Abs(l1-l2)+1e-3f,l1+l2-1e-4f);
                float x=(l1*l1-l2*l2+r*r)/(2*r),h=Mathf.Sqrt(Mathf.Max(0,l1*l1-x*x));
                var side=pole-n*Vector3.Dot(pole,n);
                side=side.sqrMagnitude>1e-8f ? side.normalized : Vector3.Cross(n,Vector3.right).normalized;
                end=a+n*r;
                return a+n*x+side*h;
            }

            // ------------------------------------------------------------ over a wall

            // The wall the takes go over, this high for a man of middle height.
            const float Crest=1.15f;
            // WallSpot is zero for the rifle hand. WallL and WallR mark weight-bearing palms.
            public Vector3 WallSpotL,WallSpotR;
            public bool WallL,WallR;
            bool vaults;
            // The first palm comes down and the last one leaves, one boot stands behind the wall and then both, as shares of the crossing.
            (float on,float off,float first,float land) marks;
            float openL,openLSpeed,openR,openRSpeed;

            // What the game times is the clock of its take: every moment of the one has its place in the other.
            float Into(in Takes.Act it,in Cue cue)
            {
                if (cue.Evade.Total>0 && it.Name is "prone" or "kneel-prone" or "evade-roll")
                    return Mathf.Lerp(it.From,it.To,cue.Evade.Elapsed/cue.Evade.Total)/Takes.Fps;
                if (it.Name=="pivot") return Pushed(it);
                if (climbing!=0) return Mathf.Lerp(it.From,it.To,Mathf.InverseLerp(Along(it,it.From),Along(it,it.To),stair))/Takes.Fps;
                if (cue.Take!="Rope") return Mathf.Lerp(it.From,it.To,cue.Climb)/Takes.Fps;
                // He gets on to a rope and brakes on it as fast as ever. A longer one only keeps him on it for longer.
                float whole=cue.ClimbTicks*Skirmish.Step,t=whole*Laws.RopeElapsed(cue.Climb,cue.ClimbTicks);
                return it.From/(float)Takes.Fps+t+((it.Mark-it.From)/(float)Takes.Fps-whole)*Mathf.SmoothStep(0,1,t/whole);
            }

            bool OnRope => ropes && (pose.Held&(64|128))!=0;

            bool Descend(in Cue cue)
            {
                if (cue.Fallen) return false;
                if (cue.Take=="Rope") return ropes || (ropes=Timed(cue,"rope",.2f));
                if (!ropes || act<0) return false;
                // Absorb the landing, then let the first stride finish straightening his legs.
                ref readonly var it=ref takes.Acts[act];
                float frame=time*Takes.Fps;
                Debug.Assert(frame<it.To || !OnRope);
                return frame<it.Mark || frame<it.To && (OnRope || shownHips.y<earlierHips.y);
            }

            // ------------------------------------------------------------ on stairs

            // Up (1), down (-1) or on none, and how many metres of the take's way along the flight he has behind him.
            int climbing;
            float stair;
            StepRun steps;

            // A flight is one take, a board a step. Where the game has him on it says which moment of it he is in.
            bool Climb(in Cue cue,Level level)
            {
                int way=0;
                if (steps.Flight && level==Level.Up && !cue.Fallen && cue.Take is not ("Drag" or "Help" or "Carry"))
                {
                    float along=Vector2.Dot(cue.Velocity,steps.Along);
                    way=along>.15f ? 1 : along<-.15f ? -1 : climbing;
                    // Past the lowest board he turns off into the hall.
                    if (way<0 && steps.Distance<-.1f) way=0;
                }
                if (way==0)
                {
                    if (climbing!=0) (climbing,act,nextSearch)=(0,-1,0);
                    return false;
                }
                if (way!=climbing && !Mount(way)) return false;
                float at=way*steps.Distance,pace=cue.Velocity.magnitude;
                // A late start is made up for with quicker steps. Stopped, he puts both boots down first.
                if (pace>.1f) stair=Mathf.Max(stair,Mathf.Max(at-.3f,Mathf.MoveTowards(stair,at,Mathf.Max(way>0 ? .85f : 1.05f,1.5f*pace)*cue.Dt)));
                else if (stair<at+.15f && ((pose.Held&3)==0 || (pose.Held&12)==0)) stair+=.4f*cue.Dt;
                return true;
            }

            // Where on its way along the flight a take is at this frame.
            float Along(in Takes.Act it,int frame) => -takes.Root(it.Clip,frame/(float)Takes.Fps).z;

            // He starts with the moment nearest to where he is and to how his boots stand.
            bool Mount(int way)
            {
                float best=float.MaxValue,from=0,when=0,at=way*steps.Distance;
                int chosen=-1;
                foreach (int a in takes.Named(way>0 ? "stair-up" : "stair-down"))
                {
                    ref readonly var it=ref takes.Acts[a];
                    float first=Along(it,it.From),last=Along(it,it.To),ago=clock-begun[a];
                    float own=.3f*Own(it.Key)+.5f*crowd[it.Clip]+(begun[a]>0 && ago is >=0 and <3 ? 1 : 0),here=Mathf.Clamp(at,first,last);
                    for (float w=here-.24f;w<here+.1f;w+=.03f)
                    {
                        if (w<first || w>last) continue;
                        float t=Mathf.Lerp(it.From,it.To,Mathf.InverseLerp(first,last,w))/Takes.Fps;
                        takes.Sample(it.Clip,t,fresh);
                        float cost=own+3*Mathf.Abs(w-here)+Fits(left,Takes.LegL,3,w)+Fits(right,Takes.LegR,12,w);
                        if (cost<best) (best,chosen,from,when)=(cost,a,w,t);
                    }
                }
                if (chosen<0) return false;
                StartAct(chosen,when,.3f);
                (climbing,stair,halts)=(way,from,false);
                return true;

                float Fits(in Foot foot,int hip,int mask,float w)
                {
                    if (!foot.Known) return 0;
                    bool stands=(fresh.Held&mask)!=0;
                    if (stands!=Stands(foot)) return .5f;
                    return stands ? Mathf.Min(1,(OnStairs(fresh,hip,way,w).ankle.Ground()-foot.Ankle.Ground()).magnitude/(.3f*stature)) : 0;
                }
            }

            // Stairs use the recorded stride. Level ground scales it to the soldier.
            static (Vector3 ankle,Quaternion sole,float knee) TakeFoot(Takes.Pose from,int hip,Quaternion face,Vector3 origin,float scale)
            {
                var p=origin+Turn.Rot(face,from.Hips)*scale;
                var q=Turn.Mul(face,from.Local[Hips]);
                float knee=0;
                for (int i=hip;i<hip+3;i++)
                {
                    p+=Turn.Rot(q,Takes.Offsets[i])*scale;
                    q=Turn.Mul(q,from.Local[i]);
                    if (i==hip+1) knee=(p.y-origin.y)/scale;
                }
                return (p,Turn.Mul(q,SoleBind),knee);
            }

            (Vector3 ankle,Quaternion sole) OnStairs(Takes.Pose from,int hip,int way,float w)
            {
                var face=Turn.Yaw(Turn.Bearing(steps.Along*way));
                var (p,sole,_)=TakeFoot(from,hip,face,Vector3.zero,1);
                var foot=root.Ground()+steps.Along*(way*w-steps.Distance)+p.Ground();
                return (foot.World(steps.Ride(way*w)+p.y+Takes.Ankle*(stature-1)),sole);
            }

            // A drag or roll carries both boots. A planted toe would twist the legs back to the pickup point.
            bool FreeBoots => Rolling || down && haul>0;
            bool Rolling => Turning || evading && act>=0 && takes.Acts[act].Name=="evade-roll";
            bool Turning => act>=0 && takes.Acts[act].Name=="over";
            bool Lowering => act>=0 && takes.Acts[act].Name=="lower";
            public bool Supporting => bears || Lowering;

            // Patched up on his back he rolls on to his stomach, to the side the game has him on. From his side he has only the
            // rest of the way to go.
            void TurnOver()
            {
                var head=Turn.Rot(turn[Chest],Vector3.up).Ground();
                float lies=Turn.Wrap(Turn.Bearing(head)-yaw);
                int chosen=-1;
                float best=float.MaxValue,start=0;
                var chest=Turn.Mul(Turn.Yaw(-yaw-lies),turn[Chest]);
                foreach (int a in takes.Named("over"))
                {
                    ref readonly var it=ref takes.Acts[a];
                    float when=it.From/(float)Takes.Fps,off=float.MaxValue;
                    for (int k=it.From;k<it.To;k++)
                    {
                        takes.Sample(it.Clip,k/(float)Takes.Fps,fresh);
                        float apart=TurnGap(chest,Turn.Mul(fresh.Local[Hips],Turn.Mul(fresh.Local[Spine],fresh.Local[Chest]))).magnitude;
                        if (apart<off) (off,when)=(apart,k/(float)Takes.Fps);
                    }
                    var from=takes.Root(it.Clip,when);
                    var to=takes.Root(it.Clip,it.To/(float)Takes.Fps);
                    var ends=root+Turn.Rot(Turn.Yaw(yaw+lies),RootTravel(from,to).World(0))*stature;
                    float cost=Own(it.Key)+crowd[it.Clip]+20*(goal-ends).Ground().magnitude+20*off;
                    if (cost<best) (best,chosen,start)=(cost,a,when);
                }
                if (chosen<0) return;
                // The take has his head in front. How he lies stays the same.
                yaw+=lies;
                var back=Turn.Yaw(-lies);
                (shown[Hips],earlier[Hips])=(Turn.Mul(back,shown[Hips]),Turn.Mul(back,earlier[Hips]));
                (shownHips,earlierHips)=(Turn.Rot(back,shownHips),Turn.Rot(back,earlierHips));
                StartAct(chosen,start,.4f);
                press=1;
                (leftGun,leftPlace)=(gun,gunPlace);
                // Start from the settled wrists and dropped rifle, after the fall has moved both.
                weapon=default;
                RememberGrip(Takes.HandL);
                RememberGrip(Takes.HandR);
                halts=false;
                sets=true;
                Clasp();
            }

            // Only the final drop uses the evasion clock. A hit or blast interrupts it.
            bool Escape(in Cue cue)
            {
                if (cue.Evade.Total<=0 || cue.Fallen)
                {
                    if (evading) (evading,dives,act,nextSearch)=(false,false,-1,0);
                    return false;
                }
                if (evading) return true;
                string name=cue.Evade.From switch { Stance.Prone=>"evade-roll", Stance.Crouch=>"kneel-prone", _=>"prone" };
                if (!Timed(cue,name,Mathf.Min(.3f,cue.Evade.Total*Skirmish.Step))) return false;
                halts=sets=false;
                press=(takes.Acts[act].To-takes.Acts[act].From)/(cue.Evade.Total*Skirmish.Step*Takes.Fps);
                evading=dives=true;
                if (Rolling) Clasp();
                return true;
            }

            // How his fists have the rifle against his chest half way round.
            void Clasp()
            {
                // Mirroring swaps the wrists, but both thumbs still point up the barrel.
                ref readonly var roll=ref takes.Acts[act];
                takes.Sample(clip,roll.Mark/(float)Takes.Fps,fresh);
                var grip=Turn.None;
                for (int i=Takes.ClavicleR;i<=Takes.HandR;i++) grip=Turn.Mul(grip,fresh.Local[i]);
                var z=-Turn.Rot(grip,Shaft).normalized;
                var x=Vector3.Cross(Vector3.right,z).normalized;
                rollGrip=Turn.Basis(x,Vector3.Cross(z,x),z);
            }

            // Of the ways to do it, or of those that take him round to this side, he takes one he likes that nobody near him has just begun.
            bool Timed(in Cue cue,string name,float span,float side=0)
            {
                float best=float.MaxValue;
                int chosen=-1;
                foreach (int a in takes.Named(name))
                {
                    ref readonly var it=ref takes.Acts[a];
                    if (side!=0 && side*Turned(it.Clip,it.From,it.To)<0) continue;
                    float ago=clock-begun[a],cost=Own(it.Key)+3*crowd[it.Clip]+(begun[a]>0 && ago is >=0 and <2 ? 4-ago : 0);
                    if (cue.Evade.Total>0)
                    {
                        // Compare travel in boot lengths and duration in simulation ticks.
                        var start=takes.Root(it.Clip,it.From/(float)Takes.Fps);
                        var end=takes.Root(it.Clip,it.To/(float)Takes.Fps);
                        var travel=RootTravel(start,end)*stature;
                        if (name=="evade-roll")
                        {
                            var world=Turn.Rot(Turn.Yaw(cue.Facing-start.yaw),travel.World(0));
                            if (Vector2.Dot(world.Ground(),cue.Evade.Way)<=0) continue;
                        }
                        cost+=Mathf.Abs(travel.magnitude-cue.Evade.Way.magnitude)/((Takes.Heel+Takes.Front+Takes.Tip)*stature)
                            +Mathf.Abs((it.To-it.From)/(Takes.Fps*Skirmish.Step)-cue.Evade.Total);
                    }
                    if (cost<best) (best,chosen)=(cost,a);
                }
                if (chosen<0) return false;
                StartAct(chosen,Into(takes.Acts[chosen],cue),span);
                return true;
            }

            // Whether he is on his way over a wall. Whoever goes next to him goes over it another way.
            bool Cross(in Cue cue)
            {
                if (cue.Take!="Vault" || cue.Fallen)
                {
                    if (vaults) (vaults,act,nextSearch)=(false,-1,0);
                    return false;
                }
                if (vaults) return act>=0;
                vaults=true;
                // Use both palms under load, otherwise plant the hand on the take-off side.
                bool both=cue.ClimbTicks>=40,lefty=TakesOffLeft();
                WallSpotL=both || lefty ? OnTop(cue,1) : default;
                WallSpotR=both || !lefty ? OnTop(cue,-1) : default;
                marks=both ? (.1f,.7f,.82f,.93f) : (.15f,.55f,.75f,.93f);
                if (!Timed(cue,both ? "over-both" : lefty ? "over-left" : "over-right",.22f)) return false;
                ref readonly var way=ref takes.Acts[act];
                int zero=takes.Clips[way.Clip].Start,first=Down(way.Mark,15),land=Down(first,(takes.Flags(zero+first)&3)!=0 ? 12 : 3);
                int Down(int f,int boot)
                {
                    int to=takes.Acts[act].To;
                    while (f<to && (takes.Flags(zero+f)&boot)==0) f++;
                    return f;
                }
                float n=way.To-way.From;
                marks=((way.Enter-way.From)/n,(way.Mark-way.From)/n,(first-way.From)/n,(land-way.From)/n);
                return true;
            }

            // The boot that is still ahead of him while it bears him, or else the one that comes down next.
            bool TakesOffLeft()
            {
                float l=Lead(left),r=Lead(right);
                if (l>-9 || r>-9) return l>-9 && r>-9 ? l>r : l>-9 ? l>0 : r<=0;
                int end=takes.Clips[clip].Start+takes.Clips[clip].Count;
                for (int f=Frame;f<end;f++)
                    if ((takes.Flags(f)&15)!=0) return (takes.Flags(f)&3)!=0;
                return true;
                float Lead(in Foot foot) => Stands(foot) ? Vector3.Dot(foot.Ankle-at[Hips],Turn.Ahead(yaw)) : -10;
            }

            // How far he is up over the wall, and so how much its height matters to him.
            float Over(float climb) => Mathf.SmoothStep(0,1,(climb-marks.on)/.15f)*Mathf.SmoothStep(0,1,(marks.first-climb)/(marks.first-marks.off));

            void Vault(in Cue cue,float dt)
            {
                if (!vaults || cue.Climb>=marks.land)
                {
                    if (vaults && WallSpotL!=WallSpotR) Beats.Add(new Beat(Touch.Land,false,root,.7f));
                    WallSpotL=WallSpotR=default;
                }
                int bears=!vaults ? 0 : act>=0 ? pose.Held : cue.Climb>=marks.on && cue.Climb<marks.off ? 48 : 0;
                // At work a hand lies open unless it is closed round something, and it hangs half open.
                float Opens(int closed) => labours ? (pose.Held&closed)==0 ? .8f : 0 :
                    stows && !tied && (Tool==Kit.None || closed==64!=Lefty) || ropes && (pose.Held&closed)==0 ? .5f : 0;
                Press(ref WallL,WallSpotL,(bears&16)!=0,true,cue,dt,Opens(64),ref openL,ref openLSpeed);
                Press(ref WallR,WallSpotR,(bears&32)!=0,false,cue,dt,Opens(128),ref openR,ref openRSpeed);
            }

            // Beside his way and on his side of a deep wall, the heel of the hand still on it.
            Vector3 OnTop(in Cue cue,int side) => cue.Grip+Turn.Rot(Turn.Yaw(cue.Facing),
                new Vector3(.24f*side*stature,0,Mathf.Max(0,.5f*cue.ClimbWidth-.12f)));

            // Flat on the edge with the fingers open and pointing over it, a little outwards.
            void Press(ref bool palm,Vector3 spot,bool bears,bool isLeft,in Cue cue,float dt,float opens,ref float open,ref float speed)
            {
                bool goes=spot!=default;
                if (goes)
                {
                    // The open glove runs from the heel 33 mm below the wrist to the pads 5 mm above it.
                    var along=Turn.Ahead(cue.Facing+(isLeft ? -.35f : .35f))-Vector3.up*((GloveHeel+.005f)/GloveLength);
                    turn[isLeft ? Takes.HandL : Takes.HandR]=Turn.Limb(isLeft ? Vector3.up : Vector3.down,along.normalized);
                }
                bears&=goes;
                if (bears && !palm) Beats.Add(new Beat(Touch.Palm,isLeft,spot,.6f));
                palm=bears;
                Follow(ref open,ref speed,goes && cue.Climb<marks.off ? 1 : opens,.035f,dt);
            }

            // ------------------------------------------------------------ onto the rig

            // Turned as far as it goes, 56.1 degrees, L1 to S1 gives 8.9 of them and the ribs the rest (Fujii et al. 2005, MRI).
            const float Loins=8.9f/56.1f;
            Quaternion Waist()
            {
                var back=Turn.Inv(turn[Hips]);
                float Twist(int joint)
                {
                    var q=Turn.Mul(back,turn[joint]);
                    return Turn.Wrap(2*Mathf.Atan2(q.y,q.w));
                }
                return Turn.Mul(turn[Spine],Turn.Yaw(Loins*Twist(Chest)-Twist(Spine)));
            }

            // How much of its range a joint uses, all directions together: 1 is its limit, in degrees.
            static float Used(in Quaternion q,float bend,float extend,float turn,float side)
            {
                static float Share(float axis,float limit)
                {
                    float share=axis/Mathf.Sin(limit*Mathf.Deg2Rad*.5f);
                    return share*share;
                }
                return Mathf.Sqrt(Share(q.x,q.x*q.w<0 ? bend : extend)+Share(q.y,turn)+Share(q.z,side));
            }

            // The same bend, with only so much of it.
            static Quaternion Bent(in Quaternion q,float share)
            {
                float k=q.w<0 ? -share : share;
                var v=new Vector3(q.x,q.y,q.z)*k;
                return new Quaternion(v.x,v.y,v.z,Mathf.Sqrt(Mathf.Max(0,1-v.sqrMagnitude)));
            }

            // What his back cannot bend, his hips give.
            Vector3 SpareBack()
            {
                var spine=at[Spine];
                Spare(turn[Chest],65,32,50,36);
                Spare(Waist(),57,28,10,26);
                return at[Spine]-spine;
                void Spare(in Quaternion to,float bend,float extend,float around,float side)
                {
                    var q=Turn.Mul(Turn.Inv(turn[Hips]),to);
                    float used=Used(q,bend,extend,around,side)/.998f;
                    if (used<=1) return;
                    turn[Hips]=Turn.Mul(to,Turn.Inv(Bent(q,1/used)));
                    var by=ChildAt(Hips,Spine)-at[Spine];
                    for (int i=Spine;i<Takes.LegL;i++) at[i]+=by;
                    Join(Takes.LegL);
                    Join(Takes.LegR);
                }
            }

            // How his fingers were last written.
            (float,float,float,float,float,bool) gripped=(-1,0,0,0,0,false);
            // Use the same neck range behind the sight and on the final rig, in chest space.
            bool NeckLimit(out Quaternion neck,out Quaternion head)
            {
                var back=Turn.Inv(turn[Chest]);
                head=Turn.Mul(back,turn[Head]);
                float craned=Used(head,56,72,75,42);
                if (craned<=1) { neck=default; return false; }
                neck=Turn.Blend(Turn.None,Turn.Mul(back,turn[Neck]),1/craned);
                head=Bent(head,1/craned);
                return true;
            }

            public void Write() => Write(Vector3.zero,Turn.None);

            // On a deck that drives and rocks he is worked out level with it, and laid onto it here.
            public void Write(Vector3 origin,in Quaternion basis)
            {
                var ground=Turn.Yaw(yaw);
                body.SetPositionAndRotation(origin+Turn.Rot(basis,root),Turn.Mul(basis,ground));
                float scale=1/stature;
                bones[Hips].SetLocalPositionAndRotation(Turn.Rot(Turn.Inv(ground),at[Hips]-root)*scale,Turn.Mul(Turn.Inv(ground),turn[Hips]));
                for (int i=1;i<Takes.Bones;i++)
                    bones[i].localRotation=Turn.Mul(Turn.Inv(turn[Takes.Parents[i]]),turn[i]);
                var waist=Waist();
                bones[Spine].localRotation=Turn.Mul(Turn.Inv(turn[Hips]),waist);
                bones[Chest].localRotation=Turn.Mul(Turn.Inv(waist),turn[Chest]);
                if (NeckLimit(out var neck,out var head))
                {
                    bones[Neck].localRotation=neck;
                    bones[Head].localRotation=Turn.Mul(Turn.Inv(neck),head);
                }
                var chest=Turn.Inv(turn[Chest]);
                Gun.SetLocalPositionAndRotation(Turn.Rot(chest,gunPlace-at[Chest])*scale,Turn.Mul(chest,gun));
                Owner.Pair?.Write(Owner);
                // Keep the trigger finger straight until the weapon rises.
                static float Some(float w) => w>.01f ? w : 0;
                var grips=(Some(point),Some(fist),Some(openL),Some(openR),Some(handR.On==On.Weapon ? 1-Mathf.Clamp01(raise) : 0),vaults);
                for (int i=0;i<10 && grips!=gripped;i++)
                {
                    if (!fingers[i]) continue;
                    var bent=hold.Finger[i];
                    if (i<2 && grips.Item1>0) bent=Turn.Blend(bent,Turn.None,grips.Item1);
                    else if (i<4 && grips.Item2>0) bent=Turn.Blend(bent,Turn.About(Vector3.forward,1.15f),grips.Item2);
                    else if (i is 5 or 6 && grips.Item5>0) bent=Turn.Blend(bent,i==5 ? hold.SafeIndex : hold.SafeTip,grips.Item5);
                    float open=i<5 ? grips.Item3 : grips.Item4;
                    // Spread the thumb beside the index instead of curling it under the bearing palm.
                    var straight=vaults && i is 4 or 9 ? Turn.About(Vector3.up,i==4 ? Mathf.PI*.5f : -Mathf.PI*.5f) : Turn.None;
                    fingers[i].localRotation=open>0 ? Turn.Blend(bent,straight,open) : bent;
                }
                gripped=grips;
                Pad(padL,Takes.LegL);
                Pad(padR,Takes.LegR);
            }

            // The knee pad halves the fold of the knee.
            void Pad(Transform pad,int hip)
            {
                if (!pad) return;
                var fold=Turn.Log(Turn.Mul(Turn.Inv(turn[hip]),turn[hip+1]));
                pad.localRotation=Turn.About(Vector3.right,-Mathf.PI-fold.x*.5f);
            }
        }
    }
}
