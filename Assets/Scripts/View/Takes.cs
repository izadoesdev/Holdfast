using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Turns as plain numbers. Unity's Slerp, Inverse, AngleAxis and LookRotation
    // each cross into native code, too dear for every joint of every man.
    internal static class Turn
    {
        public static readonly Quaternion None=new Quaternion(0,0,0,1);

        public static Quaternion Mul(in Quaternion a,in Quaternion b) => new Quaternion(
            a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y,
            a.w*b.y-a.x*b.z+a.y*b.w+a.z*b.x,
            a.w*b.z+a.x*b.y-a.y*b.x+a.z*b.w,
            a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z);

        public static Quaternion Inv(in Quaternion q) => new Quaternion(-q.x,-q.y,-q.z,q.w);

        public static Vector3 Rot(in Quaternion q,in Vector3 v)
        {
            float x=2*(q.y*v.z-q.z*v.y),y=2*(q.z*v.x-q.x*v.z),z=2*(q.x*v.y-q.y*v.x);
            return new Vector3(v.x+q.w*x+q.y*z-q.z*y,v.y+q.w*y+q.z*x-q.x*z,v.z+q.w*z+q.x*y-q.y*x);
        }

        public static Quaternion Unit(in Quaternion q)
        {
            float n=q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w;
            if (n<1e-12f) return None;
            n=1/Mathf.Sqrt(n);
            return new Quaternion(q.x*n,q.y*n,q.z*n,q.w*n);
        }

        // A unit axis and radians.
        public static Quaternion About(in Vector3 axis,float a)
        {
            float s=Mathf.Sin(a*.5f);
            return new Quaternion(axis.x*s,axis.y*s,axis.z*s,Mathf.Cos(a*.5f));
        }

        public static Quaternion Yaw(float a) => new Quaternion(0,Mathf.Sin(a*.5f),0,Mathf.Cos(a*.5f));

        // Shortest way round, near enough to constant speed for the small steps used here.
        public static Quaternion Blend(in Quaternion a,in Quaternion b,float t)
        {
            float d=a.x*b.x+a.y*b.y+a.z*b.z+a.w*b.w,u=1-t,v=d<0 ? -t : t;
            return Unit(new Quaternion(a.x*u+b.x*v,a.y*u+b.y*v,a.z*u+b.z*v,a.w*u+b.w*v));
        }

        // A turn as an axis times radians, and back.
        public static Vector3 Log(in Quaternion q)
        {
            float s=q.w<0 ? -1 : 1,n=Mathf.Sqrt(q.x*q.x+q.y*q.y+q.z*q.z);
            float k=n<1e-6f ? 2*s : 2*s*Mathf.Atan2(n,q.w*s)/n;
            return new Vector3(q.x*k,q.y*k,q.z*k);
        }

        public static Quaternion Exp(in Vector3 v)
        {
            float a=Mathf.Sqrt(v.x*v.x+v.y*v.y+v.z*v.z);
            if (a<1e-6f) return Unit(new Quaternion(v.x*.5f,v.y*.5f,v.z*.5f,1));
            float s=Mathf.Sin(a*.5f)/a;
            return new Quaternion(v.x*s,v.y*s,v.z*s,Mathf.Cos(a*.5f));
        }

        // The least turn that carries one unit vector onto another.
        public static Quaternion Between(in Vector3 a,in Vector3 b)
        {
            float w=1+Vector3.Dot(a,b);
            if (w<1e-5f) return Mathf.Abs(a.x)<.8f ? About(Vector3.Cross(a,Vector3.right).normalized,Mathf.PI) :
                About(Vector3.Cross(a,Vector3.up).normalized,Mathf.PI);
            var c=Vector3.Cross(a,b);
            return Unit(new Quaternion(c.x,c.y,c.z,w));
        }

        // From three axes at right angles.
        public static Quaternion Basis(in Vector3 x,in Vector3 y,in Vector3 z)
        {
            float t=x.x+y.y+z.z;
            if (t>0) return Unit(new Quaternion(y.z-z.y,z.x-x.z,x.y-y.x,1+t));
            if (x.x>y.y && x.x>z.z) return Unit(new Quaternion(1+x.x-y.y-z.z,y.x+x.y,z.x+x.z,y.z-z.y));
            if (y.y>z.z) return Unit(new Quaternion(y.x+x.y,1+y.y-x.x-z.z,z.y+y.z,z.x-x.z));
            return Unit(new Quaternion(z.x+x.z,z.y+y.z,1+z.z-x.x-y.y,x.y-y.x));
        }

        // A limb whose bone runs along y and folds about an axis as near x as it can.
        public static Quaternion Limb(in Vector3 hinge,in Vector3 along)
        {
            var x=(hinge-along*Vector3.Dot(hinge,along)).normalized;
            return Basis(x,along,Vector3.Cross(x,along));
        }

        public static float YawOf(in Quaternion q) => 2*Mathf.Atan2(q.w<0 ? -q.y : q.y,Mathf.Abs(q.w));
        public static float Wrap(float a) => a-2*Mathf.PI*Mathf.Floor((a+Mathf.PI)/(2*Mathf.PI));
        public static float Bearing(Vector2 facing) => Mathf.Atan2(-facing.x,-facing.y);
        public static Vector3 Ahead(float yaw) => new Vector3(-Mathf.Sin(yaw),0,-Mathf.Cos(yaw));
    }

    // Recorded movement on the soldier's skeleton, one copy for everybody.
    // Art/motion/bake.py writes it and says where each take came from.
    // Every frame carries the ground point the man moves with, his posture,
    // the boots he has planted and the moves he may be used for.
    internal sealed class Takes
    {
        public const int Bones=21, Fps=30, Features=28;
        public const int Hips=0,Spine=1,Chest=2,Neck=3,Head=4,
            ClavicleL=5,ArmL=6,ForearmL=7,HandL=8,ClavicleR=9,ArmR=10,ForearmR=11,HandR=12,
            LegL=13,ShinL=14,FootL=15,ToeL=16,LegR=17,ShinR=18,FootR=19,ToeR=20;
        internal static readonly string[] Names={"Hips","Spine","Chest","Neck","Head",
            "ClavicleL","ArmL","ForearmL","HandL","ClavicleR","ArmR","ForearmR","HandR",
            "LegL","ShinL","FootL","ToeL","LegR","ShinR","FootR","ToeR"};
        internal static readonly int[] Parents={-1,0,1,2,3,2,5,6,7,2,9,10,11,0,13,14,15,0,17,18,19};
        // Where each joint hangs from its parent, in metres at a height of 1.
        internal static readonly Vector3[] Offsets={default,new(0,.087f,0),new(0,.202f,0),new(0,.223f,0),new(0,.07f,0),
            new(.042f,.165f,0),new(0,.1819f,0),new(0,UpperArm,0),new(0,Forearm,0),
            new(-.042f,.165f,0),new(0,.1819f,0),new(0,UpperArm,0),new(0,Forearm,0),
            new(.098f,0,0),new(0,.43f,0),new(0,.425f,0),new(0,.1266f,0),
            new(-.098f,0,0),new(0,.43f,0),new(0,.425f,0),new(0,.1266f,0)};
        public const float Thigh=.43f, Shin=.425f, UpperArm=Person.UpperArm, Forearm=Person.Forearm;
        // Of a level boot: the ankle and toe joint above the sole, the heel
        // behind the ankle, the ball ahead of it and the tip past the ball.
        public const float Ankle=.095f, Ball=.036f, Heel=.06f, Front=.112f, Tip=.052f;
        // Clearance against walls in metres at unit stature. The toe sphere sits ahead of the joint.
        public const float KneeRadius=.118f, AnkleRadius=.105f, ToeRadius=.064f, ToeReach=.08f;

        [Flags] public enum Use
        {
            Go=1, Idle=2, Aim=4, Kneel=8, KneelAim=16, Prone=32, ProneAim=64, Crawl=128,
            Low=256, Drag=512, Limp=1024, Glide=2048, Down=4096, Treat=8192, Hurt=16384, Haul=32768,
            // With nobody after them: on the move, standing about, on a knee and seated.
            Calm=1<<16, Ease=1<<17, EaseKneel=1<<18, Sit=1<<19,
            // Low behind a wall, where his boots go to their own places.
            Behind=1<<20,
            // With a man across his shoulders.
            Laden=1<<21
        }

        // Key is a number of its own that comes from its name, so a man's likings outlast a change to the rest of the library.
        public struct Clip { public string Name; public int Start,Count,Key; }

        // One thing done once: from any frame between From and Enter, through
        // Mark (the round leaves the hand, the body lands), until To. After
        // that the take can be left.
        // Leaves says how he is afterwards: 0 on his feet, 1 on a knee, 2 on his stomach, 3 down.
        // Work comes in both kinds: Left is the one in which his left hand leads. Laid is where the bag he
        // puts down comes to lie, seen from the ground point.
        public struct Act { public string Name; public int Clip,From,Enter,Mark,To,Leaves,Key; public bool Left; public Vector3 Laid; }
        public static int Leaves(string act) => act switch
        {
            "kneel" or "shelter" or "prone-kneel" or "kneel-turn" or "map" or "sit" or "kneel-easy" or "kneel-sit" or
            "scrape" or "hammer-low" or "tie" or "wire-low" or "handle" or "mine" or "probe" or "wrench-low" or "mend" or "bind" or "lower" or "feed-take" or "feed-hold" or "feed-give"=>1,
            "prone" or "kneel-prone" or "pivot" or "evade-roll" or "over" or "feed-low-take" or "feed-low-hold" or "feed-low-give" or "mend-low"=>2, "fall" or "roll" or "aside"=>3, _=>0
        };

        // A stretch of one take that serves one use.
        public struct Span { public int Clip,From,To; }

        public readonly Clip[] Clips;
        public readonly Act[] Acts;
        readonly Dictionary<Use,Span[]> spans=new();
        // The acts that go by one name, by where they stand in Acts.
        readonly Dictionary<string,int[]> named=new();
        public int[] Named(string act) => named.TryGetValue(act,out var found) ? found : Array.Empty<int>();
        public enum Care { Dressing, Packing, Finishing }
        // The first of each pair is done on a knee, the second lying down.
        readonly int[][] dressing=new int[2][], binding=new int[2][], packing=new int[2][], finishing=new int[2][];

        // The same hands meet at both ends of each take. Stretch the whole sequence to one treatment stage.
        public int Treatment(float progress,bool limb,Care stage,bool lying,out float seconds)
        {
            var all=stage switch
            {
                Care.Packing=>packing,
                Care.Finishing=>finishing,
                _=>limb ? binding : dressing
            };
            var order=all[lying ? 1 : 0];
            int frames=0;
            foreach (int a in order) frames+=Acts[a].To-Acts[a].From;
            float at=Mathf.Clamp01(progress)*frames;
            for (int i=0;i<order.Length;i++)
            {
                int a=order[i];
                ref readonly var take=ref Acts[a];
                if (at<take.To-take.From || i==order.Length-1)
                {
                    seconds=(take.From+at)/Fps;
                    return a;
                }
                at-=take.To-take.From;
            }
            throw new InvalidOperationException("Missing dressing takes");
        }
        readonly ushort[] data;
        readonly int stride,frames;
        // What a moment has to match, for every second frame: each number times what it counts, in 64ths.
        // Every take has an even number of frames, so each of them starts a row.
        public const int Every=2;
        const float Fine=64;
        readonly short[] moments;

        static Takes shared;
        public static Takes Shared => shared ??= Load();
        static Takes Load()
        {
            var file=Resources.Load<TextAsset>("Field/Takes");
            var takes=new Takes(file);
            Resources.UnloadAsset(file);
            return takes;
        }

        // Rotations 63, hips 3, ground point 6, rifle or tool 6, contact 1, use 2.
        const int Record=81, HipsAt=63, RootAt=66, GunAt=72, HeldAt=78, UseAt=79;

        Takes(TextAsset file)
        {
            var raw=file.GetData<ushort>();
            data=new ushort[raw.Length];
            for (int i=0;i<data.Length;i++) data[i]=raw[i];
            int at=0;
            int Next() => data[at++];
            string Text()
            {
                var letters=new char[Next()];
                for (int i=0;i<letters.Length;i++) letters[i]=(char)Next();
                return new string(letters);
            }
            if (Next()!=0x5354) throw new InvalidOperationException("Not a file of soldier takes");
            Clips=new Clip[Next()];
            int start=0;
            for (int i=0;i<Clips.Length;i++)
            {
                Clips[i]=new Clip { Name=Text(), Start=start, Count=Next() };
                Clips[i].Key=Keyed(Clips[i].Name);
                start+=Clips[i].Count;
                if (start%Every!=0) throw new InvalidOperationException("A soldier take of odd length: "+Clips[i].Name);
            }
            frames=start;
            Acts=new Act[Next()];
            for (int i=0;i<Acts.Length;i++)
            {
                Acts[i]=new Act { Name=Text(), Clip=Next(), From=Next(), Enter=Next(), Mark=Next(), To=Next() };
                at++; // Where the take stops being good, which nobody asks for.
                Acts[i].Left=Next()!=0;
                Acts[i].Leaves=Leaves(Acts[i].Name);
                Acts[i].Key=Keyed(Acts[i].Name,Clips[Acts[i].Clip].Key);
                var known=Named(Acts[i].Name);
                Array.Resize(ref known,known.Length+1);
                known[^1]=i;
                named[Acts[i].Name]=known;
            }
            for (int way=0;way<2;way++)
            {
                // Pressure, one reach to the pouch, tighten, wrap, keep pressure while looking up.
                int press=Mend(0),pouch=Mend(1),twist=Mend(2),wrap=Mend(3),watch=Mend(4);
                dressing[way]=new[]{press,pouch,wrap,watch};
                binding[way]=new[]{press,pouch,twist,watch};
                finishing[way]=new[]{press,wrap,watch};
                // On the long stage keep pressure between wraps instead of reaching into the pouch in slow motion.
                packing[way]=new[]{press,watch,press,pouch,press,watch,wrap,press,watch,wrap,press,watch};

                int Mend(int part)
                {
                    string clip=(way==0 ? "mend-" : "mend_low-")+part;
                    foreach (int a in Named(way==1 ? "mend-low" : part==2 ? "bind" : "mend"))
                        if (Clips[Acts[a].Clip].Name==clip) return a;
                    throw new InvalidOperationException("Missing dressing take "+clip);
                }
            }
            stride=at;
            if (data.Length!=at+frames*Record) throw new InvalidOperationException("Soldier takes are cut short");
            moments=new short[frames/Every*Features];
            Measure();
            Sort();
            var laid=new Still();
            foreach (int a in Named("bag"))
            {
                ref var it=ref Acts[a];
                int f=Clips[it.Clip].Start+it.From;
                while ((Flags(f)&Hands)!=Hands) f++;
                while ((Flags(f)&Hands)!=0) f++;
                Read(f,laid);
                it.Laid=laid.Shift;
            }
        }

        static int Keyed(string name,int key=17)
        {
            unchecked { foreach (char c in name) key=(key^c)*16777619; }
            return key;
        }

        // Every stretch that serves a use, long enough to be entered and followed.
        public Span[] Spans(Use use) => spans[use];
        void Sort()
        {
            var uses=(Use[])Enum.GetValues(typeof(Use));
            var found=new List<Span>[uses.Length];
            var from=new int[uses.Length];
            for (int k=0;k<uses.Length;k++) found[k]=new List<Span>();
            for (int c=0;c<Clips.Length;c++)
            {
                int end=Clips[c].Start+Clips[c].Count;
                Use was=0;
                for (int i=Clips[c].Start;i<=end;i++)
                {
                    var now=i<end ? Uses(i) : 0;
                    if (now==was) continue;
                    for (int k=0;k<uses.Length;k++)
                    {
                        if (((now^was)&uses[k])==0) continue;
                        if ((now&uses[k])!=0) from[k]=i;
                        else if (i-from[k]>8) found[k].Add(new Span { Clip=c, From=from[k], To=i-8 });
                    }
                    was=now;
                }
            }
            for (int k=0;k<uses.Length;k++) spans[uses[k]]=found[k].ToArray();
        }

        float Float(int at) => BitConverter.Int32BitsToSingle(data[at]|data[at+1]<<16);
        float Small(int at) => (short)data[at]*1e-4f;

        public Use Uses(int frame) => (Use)(data[stride+frame*Record+UseAt]|data[stride+frame*Record+UseAt+1]<<16);
        // What bears him and what his hands do, as in Pose.Held.
        public int Flags(int frame) => data[stride+frame*Record+HeldAt];

        static Quaternion Unpack(ushort[] d,int i)
        {
            int big=d[i]>>15|d[i+1]>>15<<1;
            const float k=1.41421356f/32767;
            float a=(d[i]&32767)*k-.70710678f,b=(d[i+1]&32767)*k-.70710678f,c=(d[i+2]&32767)*k-.70710678f;
            float w=Mathf.Sqrt(Mathf.Max(0,1-a*a-b*b-c*c));
            return big switch { 0=>new Quaternion(w,a,b,c), 1=>new Quaternion(a,w,b,c), 2=>new Quaternion(a,b,w,c), _=>new Quaternion(a,b,c,w) };
        }

        // One man's body at one moment, before the ground and his orders shape it.
        public sealed class Pose
        {
            public readonly Quaternion[] Local=new Quaternion[Bones];
            public Vector3 Hips,GunShift,GunTurn;
            // What he works with, seen from the hand that leads while it holds it, else from the other, else from the ground point.
            public Vector3 ToolAt,ToolTurn;
            public float X,Z,Yaw;
            // Heel and ball, left then right; then whether each hand has something else to do than hold the
            // weapon, at work whether it is on the tool, and whether it is closed; from the ninth bit how he
            // is: upright, squatting, kneeling, lying or down; from the twelfth his tool and from the
            // fifteenth what he strikes with it.
            public int Held;
            // The two recorded frames it lies between, kept until he has passed them.
            internal Still From=new(),To=new();
        }

        internal sealed class Still
        {
            public int Frame=-1,Held;
            public readonly Quaternion[] Local=new Quaternion[Bones];
            public Vector3 Hips,Shift,Spin;
            public float X,Z,Yaw;
        }

        public void Sample(int clip,float time,Pose into)
        {
            ref readonly var c=ref Clips[clip];
            float f=Mathf.Clamp(time*Fps,0,c.Count-1.001f);
            int i=(int)f;
            float t=f-i;
            i+=c.Start;
            // One frame on or back, he already has the other of the two.
            if (into.To.Frame==i || into.From.Frame==i+1) (into.From,into.To)=(into.To,into.From);
            Still a=into.From,b=into.To;
            Read(i,a);
            Read(i+1,b);
            for (int k=0;k<Bones;k++) into.Local[k]=Turn.Blend(a.Local[k],b.Local[k],t);
            into.Hips=Vector3.LerpUnclamped(a.Hips,b.Hips,t);
            into.X=Mathf.LerpUnclamped(a.X,b.X,t);
            into.Z=Mathf.LerpUnclamped(a.Z,b.Z,t);
            into.Yaw=Mathf.LerpUnclamped(a.Yaw,b.Yaw,t);
            // A tool that changes hands is in the one or in the other, never half way.
            if (((a.Held^b.Held)&(Tool|Hands))!=0) t=t<.5f ? 0 : 1;
            into.Held=(t<.5f ? a : b).Held;
            Vector3 shift=Vector3.LerpUnclamped(a.Shift,b.Shift,t),spin=Vector3.LerpUnclamped(a.Spin,b.Spin,t);
            bool works=(into.Held&Tool)!=0;
            (into.GunShift,into.GunTurn)=works ? default : (shift,spin);
            (into.ToolAt,into.ToolTurn)=works ? (shift,spin) : default;
        }
        const int Tool=7<<11, Hands=3<<4;

        void Read(int frame,Still into)
        {
            if (into.Frame==frame) return;
            into.Frame=frame;
            int a=stride+frame*Record;
            Vector3 Three(int at) => new Vector3(Small(a+at),Small(a+at+1),Small(a+at+2));
            for (int k=0;k<Bones;k++) into.Local[k]=Unpack(data,a+3*k);
            into.Hips=Three(HipsAt);
            (into.X,into.Z,into.Yaw)=Ground(frame);
            into.Held=data[a+HeldAt];
            into.Shift=Three(GunAt);
            into.Spin=Three(GunAt+3);
        }

        public (float x,float z,float yaw) Root(int clip,float time)
        {
            ref readonly var c=ref Clips[clip];
            float f=Mathf.Clamp(time*Fps,0,c.Count-1.001f);
            int i=(int)f;
            float t=f-i;
            int a=stride+(c.Start+i)*Record+RootAt,b=a+Record;
            return (Mathf.LerpUnclamped(Float(a),Float(b),t),Mathf.LerpUnclamped(Float(a+2),Float(b+2),t),Mathf.LerpUnclamped(Float(a+4),Float(b+4),t));
        }

        // Where he will be and face in .2, .45 and .8 s, both ankles, how they and the hips move and
        // how high the hips ride, seen from the ground point. The less one of them differs among men
        // on the move, the more it counts.
        static readonly float[] Ahead={.2f,.45f,.8f};
        static readonly float[] Counts={11.81f,3.80f,14.49f,60,5.35f,1.64f,7.03f,14.04f,3.26f,.97f,5.12f,6.30f,
            7.08f,13.54f,3.14f,1.43f,1.96f,.43f,6.90f,13.58f,3.11f,1.45f,1.94f,.43f,2.12f,4.68f,.74f,43.2f};
        public static float Horizon(int i) => Ahead[i];

        void Measure()
        {
            foreach (var c in Clips)
                for (int i=c.Start,last=c.Start+c.Count-1;i<=last;i+=Every)
                {
                    int at=i/Every*Features,lo=Mathf.Max(c.Start,i-1),hi=Mathf.Min(last,i+1);
                    void Put(float value) { moments[at]=Rough(value,at%Features); at++; }
                    var here=Ground(i);
                    var back=Turn.Yaw(-here.yaw);
                    foreach (float t in Ahead)
                    {
                        var then=Ground(Mathf.Min(last,i+(int)Mathf.Round(t*Fps)));
                        var way=Turn.Rot(back,new Vector3(then.x-here.x,0,then.z-here.z));
                        var faces=Turn.Ahead(then.yaw-here.yaw);
                        Put(way.x); Put(way.z); Put(faces.x); Put(faces.z);
                    }
                    for (int hip=LegL;hip>=0;hip=hip==LegL ? LegR : hip==LegR ? 0 : -1)
                    {
                        var on=Joint(i,hip);
                        var goes=Turn.Rot(back,Placed(hi,hip)-Placed(lo,hip))*(Fps/(float)(hi-lo));
                        if (hip>0) { Put(on.x); Put(on.y); Put(on.z); }
                        Put(goes.x); Put(goes.y); Put(goes.z);
                        if (hip==0) Put(on.y);
                    }
                }
        }

        static short Rough(float value,int k) => (short)Mathf.Clamp(Mathf.Round(value*Counts[k]*Fine),short.MinValue,short.MaxValue);

        (float x,float z,float yaw) Ground(int frame)
        {
            int a=stride+frame*Record+RootAt;
            return (Float(a),Float(a+2),Float(a+4));
        }

        // The ankle under this hip, or his hips for 0, seen from the ground point.
        Vector3 Joint(int frame,int hip)
        {
            int a=stride+frame*Record;
            var at=new Vector3(Small(a+HipsAt),Small(a+HipsAt+1),Small(a+HipsAt+2));
            if (hip==0) return at;
            var q=Unpack(data,a+3*Hips);
            for (int i=hip;i<hip+3;i++)
            {
                at+=Turn.Rot(q,Offsets[i]);
                if (i<hip+2) q=Turn.Mul(q,Unpack(data,a+3*i));
            }
            return at;
        }

        Vector3 Placed(int frame,int hip)
        {
            var g=Ground(frame);
            return new Vector3(g.x,0,g.z)+Turn.Rot(Turn.Yaw(g.yaw),Joint(frame,hip));
        }

        // How he is now, with the way ahead he is asked for in place of the one this take has.
        // Fast is how he lives through this one, against the one he looks for.
        public void Ask(int frame,float[] ahead,float fast,int[] query)
        {
            int at=frame/Every*Features;
            for (int k=0;k<Features;k++) query[k]=k<ahead.Length ? Rough(ahead[k],k) : k is >14 and <18 or >20 and <27 ? (int)(moments[at+k]*fast) : moments[at+k];
        }

        // How far a moment is from what is asked, giving up once it cannot win.
        // The first twelve numbers are the way ahead and count path times.
        public float Distance(int[] query,int frame,float limit,float path)
        {
            const float unit=1/(Fine*Fine);
            var row=new ReadOnlySpan<short>(moments,frame/Every*Features,Features);
            float d=Off(query,row,0,12)*path*unit;
            if (d<limit) d+=Off(query,row,12,20)*unit;
            return d<limit ? d+Off(query,row,20,Features)*unit : d;
        }

        static int Off(ReadOnlySpan<int> query,ReadOnlySpan<short> row,int from,int to)
        {
            int d=0;
            for (int k=to-1;k>=from;k-=4)
            {
                int a=query[k]-row[k],b=query[k-1]-row[k-1],c=query[k-2]-row[k-2],e=query[k-3]-row[k-3];
                d+=a*a+b*b+c*c+e*e;
            }
            return d;
        }
    }
}
