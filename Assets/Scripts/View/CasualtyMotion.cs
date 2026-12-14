using UnityEngine;

namespace Siltline
{
    // The field is a rendered height mesh, not a Physics scene. Cache just
    // the triangles within reach, including the half-metre excavation grid.
    // Both the solver and its contact shadows use this same surface.
    internal sealed class LandingSurface
    {
        const int Side=11;
        // Two runners and the top of the slats in Trenchworks.
        public const float Boards=-1.134f;
        readonly float[] heights=new float[Side*Side];
        Vector2 start,centre;
        float density,deck;
        int cuts=-1, cells;
        bool indoors;
        public Vector3 Wall { get; private set; }
        Vector3 channel;

        public bool Sample(Battlefield map,Vector3 at,bool inside,float weight,bool walking=false)
        {
            var point=at.Ground();
            // A live stride needs a much smaller patch than a loose fall.
            // Retain the full patch at half-metre resolution in excavations.
            int size=walking && weight==0 ? 7 : Side;
            if (cuts>=0 && cells==size && inside==indoors && (inside ? deck==at.y :
                (centre-point).sqrMagnitude<.36f && (weight>1.09f)==(Wall!=Vector3.zero)))
            {
                // Cuts only append. Digging across the map must not wake
                // sleepers or replace their final contacts with the guides.
                while (cuts<map.Cuts.Count)
                {
                    var cut=map.Cuts[cuts];
                    if (!inside && Battlefield.DistanceToLine(centre,cut.a,cut.b)<5) break;
                    cuts++;
                }
                if (cuts==map.Cuts.Count) return false;
            }
            centre=point;
            cuts=map.Cuts.Count;
            cells=size;
            indoors=inside;
            Wall=Vector3.zero;
            deck=at.y;
            if (inside) return true;
            if (weight>1.09f)
            {
                // The revetment flares from 60 cm either side of the
                // bottom to 111 cm at the lip (Trenchworks.Wall).
                float best=1.4f;
                foreach (var cut in map.Cuts)
                {
                    var here=Battlefield.NearestOnLine(point,cut.a,cut.b);
                    float d=(point-here).sqrMagnitude;
                    if (d>=best) continue;
                    best=d;
                    channel=here.World(map.Natural(here)-1.23f);
                    Wall=Vector2.Perpendicular(cut.b-cut.a).normalized.World(0);
                }
            }
            density=weight>0 ? 2 : 1;
            int half=cells/2;
            start=new Vector2(Mathf.Floor(point.x*density)-half,Mathf.Floor(point.y*density)-half)/density;
            for (int z=0;z<cells;z++)
            for (int x=0;x<cells;x++)
            {
                var p=start+new Vector2(x,z)/density;
                float drop=cuts==0 ? 0 : Battlefield.Deformation(map.CutWeight(p));
                heights[x+z*Side]=map.Natural(p)+Mathf.Max(Boards,drop);
            }
            return true;
        }

        public Vector3 Inside(Vector3 p,float radius)
        {
            if (Wall==Vector3.zero) return p;
            float width=Mathf.Lerp(.54f,1.05f,(p.y-channel.y)/1.2f)-radius;
            float d=Vector3.Dot(p-channel,Wall);
            return p+Wall*(Mathf.Clamp(d,-width,width)-d);
        }

        public float Floor(Vector3 p)
        {
            if (indoors) return deck;
            float u=Mathf.Clamp((p.x-start.x)*density,0,cells-1.001f);
            float v=Mathf.Clamp((p.z-start.y)*density,0,cells-1.001f);
            int i=(int)u+(int)v*Side;
            u-=(int)u;
            v-=(int)v;
            // Landscape.Grid splits each cell from top left to bottom right.
            return u+v<=1 ? heights[i]*(1-u-v)+heights[i+1]*u+heights[i+Side]*v :
                heights[i+Side+1]*(u+v-1)+heights[i+Side]*(1-u)+heights[i+1]*(1-v);
        }

        public Vector3 Normal(Vector3 p,float radius)
        {
            var x=Vector3.right*radius;
            var z=Vector3.forward*radius;
            return new Vector3(Floor(p-x)-Floor(p+x),2*radius,Floor(p-z)-Floor(p+z)).normalized;
        }

        public float Sole(Transform joint,Quaternion angle,Vector3 ankle,float scale)
        {
            // Foot.up points down the instep to the toe joint (.112,-.059).
            // Restore the shoe axes before testing heel, tread and toe cap.
            var front=angle*new Vector3(0,.885f,.466f);
            var up=angle*new Vector3(0,-.466f,.885f);
            var side=angle*Vector3.right*.064f;
            var toe=joint ? angle*joint.localRotation : angle;
            return Mathf.Max(Mathf.Max(Edge(-front*.081f-up*.092f),Edge(front*.065f-up*.093f)),
                Edge(front*.112f-up*.059f+toe*new Vector3(0,.08f,-.032f)));

            float Edge(Vector3 offset)
            {
                var lo=(offset-side)*scale;
                var hi=(offset+side)*scale;
                return Mathf.Max(Floor(ankle+lo)-lo.y,Floor(ankle+hi)-hi.y);
            }
        }
    }

    public sealed partial class FieldView
    {
        // A small position-based ragdoll per rig. No scene objects, colliders
        // or engine clock. The points run in world metres; the final IK pass
        // restores exact reach, twist and the thickness of the worn kit.
        sealed class FallDynamics
        {
            const int Seat=0, Chest=1, Skull=2, Kit=3, Left=4, Right=8;
            const int Knee=0, Ankle=1, Elbow=2, Palm=3;
            const int Rate=120;
            const float Step=1f/Rate;
            public const float Sleep=1;
            const int Last=(int)(Rate*Sleep);

            struct Mass
            {
                public Vector3 At,Previous,Goal;
                public float Radius;
                public bool Released;
            }

            readonly Mass[] mass=new Mass[12];
            readonly LandingSurface ground=new LandingSurface();
            public LandingSurface Surface => ground;
            readonly Transform[] links=new Transform[20]; // hips, upper rig, two legs
            readonly Quaternion[] pose=new Quaternion[20];
            Vector3 pelvis,prop,origin,along,across,packRim;
            Quaternion heading,dropTurn;
            float yaw,scale,pack,kitWidth,lean,pace,fraction;
            int step;
            bool live,prone,stored,asleep,transport,longPack;
            public bool Observed => stored && !transport;
            public Vector3 Landing => links[0].parent.TransformPoint(pelvis);

            public void Reset()
            {
                live=stored=asleep=transport=false;
                fraction=step=0;
            }

            public void Begin(Figure f,Role role,bool fromProne)
            {
                Reset();
                if (!f.Upper.Valid || !f.Left.Valid || !f.Right.Valid) return;
                var bones=f.Upper.Bones;
                if (!links[0])
                {
                    links[0]=bones[0].parent;
                    bones.CopyTo(links,1);
                    links[14]=f.Left.hip; links[15]=f.Left.knee; links[16]=f.Left.boot;
                    links[17]=f.Right.hip; links[18]=f.Right.knee; links[19]=f.Right.boot;
                }
                // Rounded back, upper rim (half width, height above the ribs,
                // depth) and loose kit. A tall case tips onto its upper edge
                // before the centre of the pack touches (Art/people.py).
                longPack=role==Role.Mortar;
                (pack,packRim,kitWidth)=role switch
                {
                    Role.Drone=>(.39f,new Vector3(.144f,.222f,.385f),.05f),
                    Role.Mortar=>(.483f,new Vector3(.19f,.639f,.458f),.047f),
                    Role.Scout=>(.299f,new Vector3(.095f,.134f,.288f),.044f),
                    Role.Medic=>(.445f,new Vector3(.127f,.253f,.438f),.044f),
                    Role.Guard=>(.422f,new Vector3(.139f,.238f,.408f),.068f),
                    Role.Engineer=>(.429f,new Vector3(.195f,.243f,.364f),.051f),
                    Role.AntiArmor=>(.412f,new Vector3(.293f,.276f,.399f),.087f),
                    Role.Specialist=>(.411f,new Vector3(.158f,.283f,.405f),.057f),
                    Role.Sniper=>(.353f,new Vector3(.12f,.174f,.341f),.048f),
                    _=>(.353f,new Vector3(.12f,.174f,.341f),.047f)
                };
                if (role is Role.Line or Role.Scout or Role.Medic or Role.Engineer)
                {
                    // The soft pack morph scales vertically about the webbing
                    // 15.4 cm below Chest, not about the centre of the bag.
                    float height=f.Person.Pack switch { 1=>.78f,2=>.91f,3=>1.07f,4=>1.058f,5=>1.12f,_=>1 };
                    packRim.y=(packRim.y+.154f)*height-.154f;
                }
                scale=f.Stature;
                prone=fromProne;
                var h=f.Hit;
                lean=h.Side*.75f+f.Person.Bias*.25f;
                pace=prone || !f.Placed ? 0 : Mathf.Clamp01(f.Speed/4);
                live=f.Placed && !h.Carried;
                if (!live) return;
                // The whole chain loses support on this sample. Inherit some
                // travel, but let the head and shoulders overtake the pelvis.
                var motion=f.Bearing*(new Vector3(.44f*lean,0,-.88f*pace));
                var push=f.Bearing*new Vector3(.65f*h.Side,0,h.FaceDown ? -1 : 1);
                var down=Vector3.down*(h.FatalHead ? 1.24f : h.Dead ? .99f : .83f);
                Launch(Seat,links[0].position,down+motion+push*.22f);
                Launch(Chest,bones[1].position,down+motion+push*.76f);
                Launch(Skull,bones[3].position+bones[3].up*(.145f*scale),down+motion+push*(h.FatalHead ? 1.65f : 1.18f));
                Launch(Kit,bones[12].position,motion-f.Body.right*1.45f);
                dropTurn=bones[12].rotation;
                Side(Left,6,f.Left,f.Body.right);
                Side(Right,10,f.Right,-f.Body.right);

                void Side(int index,int arm,Leg leg,Vector3 outward)
                {
                    Launch(index+Knee,leg.knee.position,motion+outward*.46f+down*.44f);
                    Launch(index+Ankle,leg.boot.position,motion*.28f);
                    Launch(index+Elbow,bones[arm].position,motion+outward*.73f+down);
                    Launch(index+Palm,Reach.Glove(bones[arm],bones[arm+1]),motion+outward*1.24f+down*.69f);
                }
            }

            void Launch(int index,Vector3 p,Vector3 velocity)
            {
                mass[index]=new Mass { At=p, Previous=p-velocity*(Step*(prone ? .32f : 1)) };
            }

            // Loose lateral guides provide an anatomical bend preference,
            // not a path to play back. Vertical motion comes from gravity,
            // connected masses and collision, never from a fade into Prone.
            void Guides(Figure f,bool place)
            {
                origin=f.DisplayPoint;
                heading=f.Bearing;
                float sign=f.Hit.FaceDown ? -1 : 1;
                yaw=sign*(lean*34+f.Person.Drive*6)*(prone ? .28f : 1)*(1-.85f*f.Hit.Pull);
                var turn=Quaternion.AngleAxis(yaw,Vector3.up)*heading;
                if (ground.Wall!=Vector3.zero)
                {
                    var axis=Vector3.Cross(ground.Wall,Vector3.up);
                    if (Vector3.Dot(turn*Vector3.forward,axis)<0) axis=-axis;
                    yaw=Vector3.SignedAngle(heading*Vector3.forward,axis,Vector3.up);
                    turn=Quaternion.LookRotation(axis);
                }
                along=turn*Vector3.forward*sign;
                across=turn*Vector3.right;
                var centre=origin+scale*(along*(prone ? -.19f : .045f+.16f*pace)+across*(.076f*lean));
                // In a drag the helper is behind the crown. Align the
                // shoulders with both gloves, not the old impact direction.
                centre=Vector3.Lerp(centre,origin+along*(.037f*scale),f.Hit.Pull);
                Point(Seat,0,0,f.Hit.FaceDown ? .15f : .166f);
                Point(Chest,0,.246f,f.Hit.FaceDown ? .204f : pack-.018f);
                Point(Skull,.067f*lean,.64f,.153f);
                Point(Kit,-.74f,.08f+.26f*f.Phase,kitWidth);
                Side(Left,1);
                Side(Right,-1);

                void Side(int index,float side)
                {
                    float fold=.5f+.5f*side*f.Person.Bias;
                    float sweep=side*f.Person.Curiosity;
                    Point(index+Knee,side*(.21f+.15f*fold),-.383f,.105f);
                    Point(index+Ankle,side*(.183f+.15f*(1-fold)),-.837f+.156f*fold,.105f);
                    Point(index+Elbow,side*(.396f+.039f*sweep),.361f+.194f*sweep,.078f);
                    Point(index+Palm,side*(.45f+.112f*sweep),.33f+.496f*sweep,.053f);
                }

                void Point(int index,float side,float length,float radius)
                {
                    ref var m=ref mass[index];
                    m.Radius=radius*scale;
                    m.Goal=centre+(across*side+along*length)*scale;
                    if (!place) return;
                    m.At=ground.Inside(m.Goal,m.Radius);
                    m.At.y=ground.Floor(m.At)+m.Radius;
                    m.Previous=m.At;
                }
            }

            void Advance(Figure f)
            {
                int through=Mathf.Min(Last,Mathf.FloorToInt(f.Hit.Age*Rate+.0001f));
                // No catch-up burst or replay from an unobserved stance.
                if (!live || through-step>Rate/5+1 || f.Hit.Asleep && through<Last)
                {
                    if (!live || step<Last) Guides(f,true);
                    live=true;
                    step=Last;
                }
                else
                {
                    if (step==0) Guides(f,false);
                    while (step<through)
                    {
                        Integrate(f);
                        step++;
                    }
                }
                fraction=step>=Last ? 0 : Mathf.Clamp01(f.Hit.Age*Rate-step);
            }

            void Integrate(Figure f)
            {
                float height=(mass[Seat].At.y-ground.Floor(mass[Seat].At))/scale;
                float unload=Mathf.SmoothStep(0,1,(.665f-height)/.5f);
                float free=1-Mathf.SmoothStep(0,1,(step*Step-.415f)/.31f);
                for (int i=0;i<mass.Length;i++)
                {
                    ref var m=ref mass[i];
                    var velocity=m.At-m.Previous;
                    velocity.x*=.949f;
                    velocity.z*=.949f;
                    velocity.y*=.996f;
                    var drive=m.Goal-m.At;
                    drive.y=0;
                    if (!prone && (i==Left+Ankle || i==Right+Ankle) && !m.Released)
                    {
                        // Peel the heels off separately as the knees buckle.
                        float load=(i==Left ? 1 : -1)*f.Person.Bias;
                        if (height>.58f+.112f*load) drive=Vector3.zero;
                        else
                        {
                            velocity+=Step*(Vector3.up*(.9f+.3f*load)-along*1.85f);
                            m.Released=true;
                        }
                    }
                    m.Previous=m.At;
                    m.At+=velocity+Step*Step*(drive*(i==Kit ? 32 : 51)*free+Vector3.down*9.81f);
                }
                for (int pass=0;pass<3;pass++)
                {
                    Link(Seat,Chest,.271f,.32f);
                    Link(Chest,Skull,.418f,.29f);
                    Side(Left,across);
                    Side(Right,-across);
                    for (int i=0;i<mass.Length;i++)
                    {
                        ref var m=ref mass[i];
                        m.At=ground.Inside(m.At,m.Radius);
                        float floor=ground.Floor(m.At)+m.Radius;
                        if (m.At.y>floor) continue;
                        m.At.y=floor;
                        if (pass!=2) continue;
                        // A small inelastic return on a hard landing. Kill
                        // tangential motion at rest instead of skating downhill.
                        var movement=m.At-m.Previous;
                        float bounce=movement.y<-.012f ? -.13f*movement.y : 0;
                        movement.y=0;
                        m.Previous=m.At-(movement.sqrMagnitude<.000002f ? Vector3.zero : movement*.72f)-Vector3.up*bounce;
                    }
                }

                void Side(int i,Vector3 outwards)
                {
                    var hip=mass[Seat].At+outwards*(.098f*scale);
                    var shoulder=Vector3.Lerp(mass[Chest].At,mass[Skull].At,.425f)+outwards*(.221f*scale);
                    // Limit knee flexion and keep each bend on its own side
                    // of the leg. A heel that catches shouldn't invert a knee.
                    ref var heel=ref mass[i+Ankle].At;
                    float fold=(i==Left ? 1 : -1)*f.Person.Bias;
                    float shortfall=scale*(.65f-.079f*fold)*unload-Vector3.Dot(hip-heel,along);
                    if (shortfall>0) heel-=along*(.1f*shortfall);
                    ref var knee=ref mass[i+Knee].At;
                    float inside=.09f*scale*unload-Vector3.Dot(knee-(hip+heel)*.5f,outwards);
                    if (inside>0) knee+=outwards*(.31f*inside);
                    Attach(i+Knee,hip,.43f);
                    Link(i+Knee,i+Ankle,.425f,.55f);
                    Attach(i+Elbow,shoulder,.315f);
                    Link(i+Elbow,i+Palm,.342f,.47f);
                    // Don't let a free hand pass through the head or chest.
                    Exclude(i+Palm,Skull,.21f);
                    Exclude(i+Palm,Chest,.278f);
                }
            }

            void Attach(int i,Vector3 root,float length)
            {
                var v=mass[i].At-root;
                mass[i].At=root+v.normalized*(length*scale);
            }

            void Link(int a,int b,float length,float share)
            {
                var v=mass[b].At-mass[a].At;
                var error=v-v.normalized*(length*scale);
                mass[a].At+=error*share;
                mass[b].At-=error*(1-share);
            }

            void Exclude(int a,int b,float radius)
            {
                var v=mass[a].At-mass[b].At;
                if (v.sqrMagnitude<radius*radius*scale*scale) mass[a].At=mass[b].At+v.normalized*(radius*scale);
            }

            Vector3 Position(int i)
            {
                ref var m=ref mass[i];
                var p=m.At+(m.At-m.Previous)*fraction;
                p.y=Mathf.Max(p.y,ground.Floor(p)+m.Radius);
                return p;
            }

            public bool Fit(Figure f,Battlefield map)
            {
                var h=f.Hit;
                if (!h.Fallen && (!stored || h.Contact<=.48f)) return false;
                f.Left.Save();
                f.Right.Save();
                if (!h.Fallen)
                {
                    // Begin the get-up from this person's actual landing.
                    Recall(Mathf.SmoothStep(0,1,(h.Contact-.48f)/.52f));
                    return true;
                }
                bool changed=ground.Sample(map,f.DisplayPoint,f.LastRoom>=0,f.SampleWeight);
                bool moved=origin!=f.DisplayPoint || heading!=f.Bearing;
                if (stored && (f.Missing>0 || asleep && h.Dead && !changed && !moved && !h.Carried))
                {
                    Recall(1);
                    return true;
                }
                if (h.Carried || transport || (stored && (origin-f.DisplayPoint).sqrMagnitude>2))
                {
                    Guides(f,true);
                    live=true;
                    step=Last;
                    fraction=0;
                }
                else Advance(f);
                // A last position interpolation or a distant new cut is not
                // permission to replace a settled pose with the guide pose.
                if (changed && stored && step>=Last && !h.Carried)
                {
                    for (int i=0;i<mass.Length;i++)
                    {
                        ref var m=ref mass[i];
                        m.At=ground.Inside(m.At,m.Radius);
                        m.At.y=ground.Floor(m.At)+m.Radius;
                    }
                }
                origin=f.DisplayPoint;
                transport=h.Carried;
                var bones=f.Upper.Bones;
                Torso(f,bones);
                Limb(f,bones,Left,5,f.Left,1);
                Limb(f,bones,Right,9,f.Right,-1);
                var item=bones[12];
                var rest=Quaternion.AngleAxis(16*f.Person.Drive,Vector3.up)*heading*Quaternion.Euler(0,0,90);
                var point=Position(Kit);
                rest=Quaternion.FromToRotation(Vector3.up,ground.Normal(point,.372f))*rest;
                var end=rest*Vector3.back*(.53f*scale);
                float clearance=ground.Floor(point+end)-end.y+kitWidth*scale;
                point.y=Mathf.Max(point.y,clearance);
                float loose=step>=Last ? 1 : Mathf.SmoothStep(0,1,h.Age/(prone ? .17f : .38f));
                item.SetPositionAndRotation(point,loose==1 ? rest : Quaternion.Slerp(dropTurn,rest,loose));
                if (f.Transfer==0) Remember();
                asleep=step>=Last && h.Dead && h.Brace==0 && h.Pull==0 && f.Transfer==0;
                return true;
            }

            // Also called after a paired lift. A fading contact must keep its
            // last observed limbs without following an unobserved carrier.
            public void Remember()
            {
                for (int i=0;i<links.Length;i++) pose[i]=links[i].localRotation;
                pelvis=links[0].localPosition;
                prop=links[13].localPosition;
                stored=true;
            }

            public void Shade(Figure f,FieldEffects effects,float weight)
            {
                var bones=f.Upper.Bones;
                var head=bones[3].position;
                var chest=bones[1].position;
                var hips=links[0].position;
                Shadow(hips,chest,.39f,.275f,.72f);
                Shadow(chest,bones[2].position,.314f,f.Hit.FaceDown ? .215f : pack,.55f);
                Shadow(head,head+bones[3].up*(.185f*scale),.226f,.156f,.61f);
                Side(5,f.Left);
                Side(9,f.Right);
                var item=bones[12];
                Shadow(item.position+item.forward*.17f,item.position-item.forward*.31f,.095f,kitWidth,.42f);

                void Side(int arm,Leg leg)
                {
                    var elbow=bones[arm+1].position;
                    var knee=leg.knee.position;
                    var boot=leg.boot.position;
                    Shadow(bones[arm].position,elbow,.158f,.1f,.48f);
                    Shadow(elbow,Reach.Glove(bones[arm+1],bones[arm+2]),.124f,.075f,.58f);
                    Shadow(leg.hip.position,knee,.192f,.112f,.5f);
                    Shadow(knee,boot,.157f,.102f,.52f);
                    Shadow(boot,leg.toe ? leg.toe.position : boot,.132f,.099f,.53f);
                }

                void Shadow(Vector3 a,Vector3 b,float width,float depth,float alpha) =>
                    effects.Contact(ground,a,b,width*scale,depth*scale,alpha*weight);
            }

            void Recall(float weight)
            {
                for (int i=0;i<links.Length;i++)
                    links[i].localRotation=weight==1 ? pose[i] : Quaternion.Slerp(links[i].localRotation,pose[i],weight);
                links[0].localPosition=weight==1 ? pelvis : Vector3.Lerp(links[0].localPosition,pelvis,weight);
                links[13].localPosition=weight==1 ? prop : Vector3.Lerp(links[13].localPosition,prop,weight);
            }

            // Keep the length of a bone while placing its end at a given
            // height. The horizontal projection sets the bend direction.
            static Vector3 Elevate(Vector3 v,float y)
            {
                y=Mathf.Clamp(y,-.991f,.991f);
                v.y=0;
                if (v.sqrMagnitude<1e-7f) return Vector3.up;
                return v.normalized*Mathf.Sqrt(1-y*y)+Vector3.up*y;
            }

            void Torso(Figure f,Transform[] bones)
            {
                var h=f.Hit;
                var hips=links[0];
                var spine=bones[0];
                var chest=bones[1];
                var neck=bones[2];
                var head=bones[3];
                float fall=Mathf.SmoothStep(0,1,h.Progress);
                float brace=h.Brace*fall;
                float support=brace*(.036f+.026f*h.Breath);
                var seat=Position(Seat);
                var ribs=Position(Chest);
                var crown=Position(Skull)+Vector3.up*((support+.235f*h.Pull)*scale);
                hips.SetPositionAndRotation(seat,Quaternion.AngleAxis(yaw*fall*.74f,Vector3.up)*hips.rotation);

                // Roll into the fall, then let the broad side of the pack or
                // chest take the load. Sample both corners, not just the joint.
                var axis=(crown-ribs).normalized;
                float pitch=Vector3.Dot(axis,f.Body.up);
                float limit=h.FaceDown ? .3f : Mathf.Lerp(.3f,.105f,Mathf.InverseLerp(.36f,.44f,pack));
                if (pitch<-limit) axis=(axis-f.Body.up*((pitch+limit)*fall)).normalized;
                // A long rigid pack rests along the slope. Fit its pitch to
                // both ends instead of levering the torso up by the top edge.
                if (longPack && !h.FaceDown)
                {
                    var run=Vector3.ProjectOnPlane(axis,Vector3.up).normalized;
                    float grade=(ground.Floor(ribs+run*(.64f*scale))-ground.Floor(ribs-run*(.28f*scale)))/(.92f*scale);
                    axis=Vector3.Slerp(axis,(run+Vector3.up*grade).normalized,fall);
                }
                var back=Vector3.Cross(across,axis);
                float roll=lean*(19-12*fall)+f.Person.Drive*4+h.Breath*1.35f;
                if (longPack && !h.FaceDown) roll*=1-.8f*fall;
                var turn=back.sqrMagnitude>.001f ? Quaternion.AngleAxis(roll,axis)*Quaternion.LookRotation(back,axis) : chest.rotation;
                turn=Quaternion.Slerp(chest.rotation,turn,Mathf.SmoothStep(0,1,h.Progress*1.75f));
                float length=(chest.position-spine.position).magnitude;
                var probe=spine.position+(ribs-spine.position).normalized*length;
                float pad=h.FaceDown ? Mathf.Max(Edge(-.074f,-.241f),Edge(.105f,-.204f)) :
                    Mathf.Max(Edge(packRim.y,packRim.z,packRim.x),Mathf.Max(Edge(-.086f,pack-.009f),Edge(.135f,pack-.007f)));
                // The diagonal load also extends below the waist. Support both
                // ends on slopes so the lower corner cannot sink on a roll.
                if (longPack && !h.FaceDown) pad=Mathf.Max(pad,Edge(-.281f,.46f,.243f));
                float lift=scale*(h.Breath*.009f+h.Pull*.096f);
                ribs.y=Mathf.Max(ribs.y,pad)+lift;
                float raise=pad+lift-spine.position.y-length*.966f;
                if (raise>0) hips.position+=Vector3.up*raise;
                var aim=(ribs-spine.position).normalized;
                if (spine.position.y+aim.y*length<pad+lift)
                    aim=Elevate(aim,(pad+lift-spine.position.y)/length);
                spine.rotation=Quaternion.FromToRotation(spine.up,aim)*spine.rotation;
                chest.rotation=turn;

                // Apply a patient's twitch only after fitting the chest. Moving
                // the shoulder or planted palm with it can swing a nearly
                // straight elbow a long way across the slope.
                crown.y+=.035f*scale*brace*h.Twitch;
                var toCrown=crown-neck.position;
                var orient=Quaternion.FromToRotation(head.position-neck.position,toCrown)*neck.rotation;
                neck.rotation=Quaternion.RotateTowards(neck.rotation,orient,38);
                var reach=Vector3.RotateTowards(chest.up,(crown-head.position).normalized,.98f,0);
                float radius=scale*(h.FaceDown ? .155f : .157f);
                float arm=.145f*scale;
                float floor=ground.Floor(head.position+reach*arm)+radius;
                if (head.position.y+reach.y*arm<floor) reach=Elevate(reach,(floor-head.position.y)/arm);
                var look=Quaternion.FromToRotation(head.up,reach)*head.rotation;
                float side=f.Person.Bias>0 ? 1 : -1;
                float loll=side*(h.FaceDown ? 65 : 29)+lean*17+h.Twitch*5-h.Brace*side*13;
                head.rotation=Quaternion.AngleAxis(loll*fall,reach)*look;

                float Edge(float height,float depth,float halfWidth=.116f)
                {
                    var offset=turn*new Vector3(0,height,depth)*scale;
                    var width=turn*Vector3.right*(halfWidth*scale);
                    return Mathf.Max(ground.Floor(probe+offset+width)-width.y,
                        ground.Floor(probe+offset-width)+width.y)-offset.y;
                }
            }

            void Limb(Figure f,Transform[] bones,int index,int arm,Leg leg,float side)
            {
                var h=f.Hit;
                float settle=Mathf.SmoothStep(0,1,h.Progress);
                var outwards=across*side;
                var hand=Position(index+Palm);
                var elbow=Position(index+Elbow);
                if (h.Brace>0 && side*f.Person.Bias>=0)
                {
                    // One arm can take weight while the other remains loose.
                    var brace=bones[arm].position+along*.255f*scale;
                    brace.y=ground.Floor(brace)+scale*.059f;
                    hand=Vector3.Lerp(hand,brace,h.Brace*.74f);
                    elbow+=outwards*(.088f*h.Brace*scale);
                }
                var glove=Reach.Glove(bones[arm+1],bones[arm+2]);
                Solve(bones[arm],bones[arm+1],glove,hand,elbow,.082f,.055f);

                // As support goes, the feet roll onto an edge. A toe-down
                // prone boot must not hold the entire shin above the ground.
                float roll=(h.FaceDown ? 87 : -32)*side+f.Person.Drive*8;
                var boot=leg.boot;
                var ankle=Position(index+Ankle);
                var knee=Position(index+Knee);
                var shin=Vector3.ProjectOnPlane(ankle-knee,Vector3.up);
                float swing=Mathf.Clamp(Vector3.SignedAngle(-along,shin,Vector3.up),-48,48);
                var angle=Quaternion.AngleAxis((yaw*.26f+swing)*settle,Vector3.up)*
                    Quaternion.AngleAxis(roll*settle,Quaternion.AngleAxis(yaw*settle*.74f,Vector3.up)*f.Body.forward)*boot.rotation;
                float pad=ground.Sole(leg.toe,angle,ankle,scale);
                float air=Mathf.Max(0,ankle.y-ground.Floor(ankle)-mass[index+Ankle].Radius);
                ankle.y=pad+air;
                Solve(leg.hip,leg.knee,boot.position,ankle,knee,.104f,(pad-ground.Floor(ankle))/scale);
                boot.rotation=angle;

                void Solve(Transform root,Transform middle,Vector3 tip,Vector3 goal,Vector3 bend,float radius,float endPad)
                {
                    var a=root.position;
                    var b=middle.position;
                    float length=(b-a).magnitude+(tip-b).magnitude-.0004f;
                    goal=ground.Inside(goal,endPad*scale);
                    goal.y=Mathf.Max(goal.y,ground.Floor(goal)+endPad*scale);
                    // Limit horizontal reach first: a fully extended leg should
                    // not lift its heel just to keep a requested stride length.
                    var delta=goal-a;
                    float y=Mathf.Clamp(delta.y,-length,length);
                    delta.y=0;
                    goal=a+Vector3.up*y+Vector3.ClampMagnitude(delta,Mathf.Sqrt(length*length-y*y));
                    var pole=bend-a+outwards*(.05f*settle*scale);
                    // The exact IK hinge can be well to one side of its
                    // simulated pole. Fit to the local plane, not the height
                    // directly below the pole on the other side of a slope.
                    var normal=ground.Normal(bend,.13f);
                    var floor=bend;
                    floor.y=ground.Floor(bend);
                    float pad=Vector3.Dot(floor,normal)+radius*scale;
                    float rest=settle*Mathf.Clamp01(1-(Vector3.Dot(bend,normal)-pad)/.07f);
                    FitChain(root,middle,tip,goal,normal,pad,1,pole,rest);
                }
            }
        }
    }
}
