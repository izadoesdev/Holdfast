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
        public const float Boards=Battlefield.BoardLevel;
        readonly float[] heights=new float[Side*Side];
        Battlefield field;
        Vector2 start,centre;
        float density,deck;
        int cuts=-1, cells, revision;
        bool indoors;
        Structure enclosure;
        float doorway;
        public Vector3 Wall { get; private set; }
        public bool Enclosed => enclosure!=null;
        Vector3 channel;

        public bool Sample(Battlefield map,Vector3 at,bool inside,float weight,bool walking=false,
                           Structure room=null,float storey=0)
        {
            var point=at.Ground();
            int current=map.GroundVersion;
            int coarseSize=walking ? 7 : Side;
            // A stationary foot or settled body on coarse ground already has its full patch.
            if (field==map && revision==current && !inside && !indoors && weight<=0 &&
                density==1 && cells==coarseSize && centre.Equals(point)) return false;
            // A damaged shell has openings in different places. Never project
            // a falling person off an open platform or back through a breach.
            if (!inside || room is not { CanAdapt:true, Damaged:false } || !room.Contains(point)) room=null;
            bool entry=room!=null && storey<.1f;
            // A live stride needs a much smaller patch than a loose fall.
            // Retain the full patch at half-metre resolution in excavations.
            bool fine=!inside && (weight>0 || map.NearExcavation(point,3));
            int size=fine ? Side : coarseSize;
            float resolution=fine ? 2 : 1;
            // Only appended cuts can be checked locally. A bridge or crater change invalidates the patch.
            int added=map.Cuts.Count-cuts;
            bool same=field==map && revision+added==current && cells==size && inside==indoors && (inside || density==resolution);
            if (same && (inside ?
                deck==at.y && room==enclosure && entry==(doorway>0) :
                (centre-point).sqrMagnitude<.36f && (weight>1.09f)==(Wall!=Vector3.zero)))
            {
                // Cuts only append. Digging across the map must not wake
                // sleepers or replace their final contacts with the guides.
                while (cuts<map.Cuts.Count)
                {
                    var cut=map.Cuts[cuts];
                    if (!inside && Battlefield.DistanceToLine(centre,cut.a,cut.b)<7) break;
                    cuts++;
                }
                if (cuts==map.Cuts.Count)
                {
                    revision=current;
                    return false;
                }
            }
            bool reuse=same && cuts==map.Cuts.Count;
            field=map;
            centre=point;
            cuts=map.Cuts.Count;
            revision=current;
            cells=size;
            indoors=inside;
            enclosure=room;
            doorway=entry ? room.DoorHalfWidth : 0;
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
            Fill(map,point,resolution,cells/2,reuse);
            return true;
        }

        // A fragment sweeps at most 29 cm before the contact search. Even
        // on half-metre ground its bracket fits in the cell and its eight
        // neighbours. It needs the same triangles as a foot, not a full pose.
        internal void SampleImpact(Battlefield map,Vector2 point,float weight)
        {
            const int size=4;
            float resolution=weight>0 || map.NearExcavation(point,1) ? 2 : 1;
            int current=map.GroundVersion;
            bool reuse=field==map && cells==size && revision==current && density==resolution;
            if (reuse && (point.x-start.x)*density is >=1 and <2 &&
                (point.y-start.y)*density is >=1 and <2) return;
            field=map;
            cells=size;
            cuts=map.Cuts.Count;
            revision=current;
            indoors=false;
            enclosure=null;
            Wall=Vector3.zero;
            Fill(map,point,resolution,1,reuse);
        }

        void Fill(Battlefield map,Vector2 point,float resolution,int half,bool reuse)
        {
            var previous=start;
            density=resolution;
            start=new Vector2(Mathf.Floor(point.x*density)-half,Mathf.Floor(point.y*density)-half)/density;
            int dx=0,dz=cells;
            if (reuse)
            {
                dx=(int)((start.x-previous.x)*density);
                dz=(int)((start.y-previous.y)*density);
                if (dx==0 && dz==0) return;
                if (Mathf.Abs(dx)<cells && Mathf.Abs(dz)<cells)
                {
                    // One overlapping copy. Cross-row spill is in the strips refilled below.
                    int shift=dz*Side+dx;
                    System.Array.Copy(heights,Mathf.Max(0,shift),heights,Mathf.Max(0,-shift),
                        (cells-1)*Side+cells-Mathf.Abs(shift));
                }
            }
            for (int z=0;z<cells;z++)
            {
                int first=0,end=cells;
                if ((uint)(z+dz)<(uint)cells)
                {
                    if (dx>=0) first=Mathf.Max(0,cells-dx);
                    else end=Mathf.Min(cells,-dx);
                }
                for (int x=first;x<end;x++)
                {
                    var p=start+new Vector2(x,z)/density;
                    float drop=resolution==1 ? 0 : Battlefield.Deformation(map.GroundWeight(p));
                    heights[x+z*Side]=drop<Boards ? map.Natural(p)+Boards : Landscape.RootHeight(map,p,drop);
                }
            }
        }

        // The pelvis and both boots use the same triangles. On a steep
        // bank, limit vertical lag to what a planted leg can absorb.
        Trenchworks rim;
        bool bank;
        float BankFloor(Vector3 at) => bank && rim!=null ? rim.Support(at.Ground(),Floor(at)) : Floor(at);

        // The hips follow the continuous bank. Each sole can be on a different board.
        public float WalkFloor(Vector3 at,out bool tread)
        {
            if (rim!=null && rim.TryTread(at.Ground(),out float top))
            {
                tread=true;
                return top;
            }
            tread=false;
            return BankFloor(at);
        }

        public float WalkHeight(Battlefield map,Vector3 at,float weight,float previous,float travel,Trenchworks trenches=null)
        {
            rim=weight>.13f ? trenches : null;
            bank=weight<Battlefield.TrenchFloor;
            if (travel==0) return previous;
            if (weight<=.13f) return Mathf.MoveTowards(previous,at.y,travel);
            Sample(map,at,false,weight,true);
            float floor=BankFloor(at);
            return Mathf.Clamp(Mathf.MoveTowards(previous,floor,travel),floor-.055f,floor+.055f);
        }

        public Vector3 Inside(Vector3 p,float radius)
        {
            if (enclosure!=null)
            {
                // district.Shell walls run 22 cm inward from the footprint.
                // The front door is an opening only on the ground floor.
                var local=enclosure.ToLocal(p.Ground());
                var extent=enclosure.Half-Vector2.one*(.22f+radius);
                if (Mathf.Abs(local.x)<=extent.x && Mathf.Abs(local.y)<=extent.y) return p;
                if (local.y< -extent.y && Mathf.Abs(local.x)+radius<=doorway) return p;
                local.x=Mathf.Clamp(local.x,-extent.x,extent.x);
                local.y=Mathf.Clamp(local.y,-extent.y,extent.y);
                return enclosure.ToWorld(local).World(p.y);
            }
            if (Wall==Vector3.zero) return p;
            float width=Mathf.Lerp(.54f,1.05f,(p.y-channel.y)/1.2f)-radius;
            float d=Vector3.Dot(p-channel,Wall);
            return p+Wall*(Mathf.Clamp(d,-width,width)-d);
        }

        float GridX(float x) => Mathf.Clamp((x-start.x)*density,0,cells-1.001f);
        float GridZ(float z) => Mathf.Clamp((z-start.y)*density,0,cells-1.001f);

        public float Floor(Vector3 p) => indoors ? deck : Height(GridX(p.x),GridZ(p.z));
        float Height(float u,float v) => Height(u,v,out _,out _,out _);

        float Height(float u,float v,out float dx,out float dz,out int sign)
        {
            int i=(int)u+(int)v*Side;
            u-=(int)u;
            v-=(int)v;
            // Landscape.Grid splits each cell from top left to bottom right.
            sign=1;
            if (u+v>1)
            {
                i+=Side+1;
                u=1-u;
                v=1-v;
                sign=-1;
            }
            float y=heights[i];
            dx=heights[i+sign]-y;
            dz=heights[i+sign*Side]-y;
            return y+u*dx+v*dz;
        }

        // Only a supported sphere needs the triangle normal as well as its height.
        public float Support(Vector3 p,float radius,out Vector3 normal)
        {
            if (indoors) { normal=Vector3.up; return deck+radius; }
            float floor=Height(GridX(p.x),GridZ(p.z),out float dx,out float dz,out int sign);
            normal=new Vector3(-sign*dx*density,1,-sign*dz*density);
            float slope=normal.magnitude;
            normal/=slope;
            // At a trench lip the wall constraint takes over. The infinite
            // extension of the steep cut triangle would otherwise launch a limb.
            return floor+radius*Mathf.Min(1.32f,slope);
        }

        public Vector3 Normal(Vector3 p,float radius)
        {
            if (indoors) return new Vector3(0,2*radius,0).normalized;
            float u=GridX(p.x), v=GridZ(p.z);
            return new Vector3(Height(GridX(p.x-radius),v)-Height(GridX(p.x+radius),v),2*radius,
                Height(u,GridZ(p.z-radius))-Height(u,GridZ(p.z+radius))).normalized;
        }

        public float Sole(Transform joint,Quaternion angle,Vector3 ankle,float scale)
        {
            // Foot.up points down the instep to the toe joint (.112,-.059).
            // Restore the shoe axes before testing heel, tread and toe cap.
            var front=angle*new Vector3(0,.885f,.466f);
            var up=angle*new Vector3(0,-.466f,.885f);
            var side=angle*Vector3.right;
            var toe=joint ? angle*joint.localRotation : angle;
            // The boot tapers at both ends. A full-width toe props up a rolled foot.
            return Mathf.Max(Mathf.Max(Edge(-front*.081f-up*.092f,.05f),Edge(front*.065f-up*.093f,.069f)),
                Edge(front*.112f-up*.059f+toe*new Vector3(0,.08f,-.032f),.041f));

            float Edge(Vector3 offset,float width)
            {
                var lo=(offset-side*width)*scale;
                var hi=(offset+side*width)*scale;
                return Mathf.Max(Floor(ankle+lo)-lo.y,Floor(ankle+hi)-hi.y);
            }
        }
    }

    public sealed partial class FieldView
    {
        const float SkullRadius=.153f, SkullOffset=.145f;
        static Vector3 SkullCenter(Transform head,float scale)
        {
            head.GetPositionAndRotation(out var at,out var turn);
            return at+(turn*Vector3.up)*(SkullOffset*scale);
        }
        static float ChestDepth(FieldLoad load) => load==FieldLoad.NoVest ? .145f : .204f;

#if UNITY_EDITOR
        // Exercise the real solver on a cloned imported rig without loading a
        // field, camera or match. Rewind to zero to reuse the same figure.
        internal static System.Action<float> PreviewFall(GameObject model,Role role,Battlefield map,bool prone)
        {
            var joints=new System.Collections.Generic.List<Transform>();
            model.GetComponentsInChildren(true,joints);
            var f=new Figure {
                Body=model.transform, Fall=new FallDynamics(),
                Person=new Individual(7), Placed=true, Speed=prone ? 0 : 2.8f, Bearing=model.transform.rotation,
                DisplayPoint=model.transform.position, SampleWeight=map.CutWeight(model.transform.position.Ground())
            };
            f.Upper=new UpperBody(joints,f);
            var animation=model.GetComponentInChildren<Animation>();
            var start=animation.GetClip(prone ? "Prone" : "Stand");
            var end=animation.GetClip(prone ? "Prone" : "Dead");
            return seconds =>
            {
                f.Upper.Restore();
                f.Fall.Restore();
                f.Left.Restore();
                f.Right.Restore();
                if (seconds==0)
                {
                    start.SampleAnimation(animation.gameObject,0);
                    f.Hit=new Reaction { Fallen=true, Dead=true, FaceDown=prone, Side=.47f };
                    f.Fall.Begin(f,role,prone);
                }
                f.Hit.Age=seconds;
                f.Hit.Asleep=seconds>=FallDynamics.Sleep;
                f.Hit.Progress=Mathf.Clamp01(seconds/(prone ? .24f : .46f));
                end.SampleAnimation(animation.gameObject,end.length);
                f.Upper.Apply(f);
                f.Fall.Fit(f,map);
            };
        }
#endif

        // A small position-based ragdoll per rig. No scene objects, colliders
        // or engine clock. The points run in world metres; the final IK pass
        // restores exact reach, twist and the thickness of the worn kit.
        sealed partial class FallDynamics
        {
            const int Seat=0, Chest=1, Skull=2, Kit=3, Left=4, Right=Left+SideCount;
            const int Knee=0, Ankle=1, Elbow=2, Palm=3, Shoulder=4, Wrist=5, Toe=6, SideCount=7;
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

            readonly Mass[] mass=new Mass[Right+SideCount];
            readonly LandingSurface ground=new LandingSurface();
            public LandingSurface Surface => ground;
            // Hips, upper rig, two legs, then the four joints only the fall
            // edits after animation. Save those separately from the gait pass.
            const int PropLink=13, Extras=20;
            readonly Transform[] links=new Transform[Extras+4];
            readonly Quaternion[] pose=new Quaternion[Extras+4];
            readonly Quaternion[] before=new Quaternion[4];
            bool corrected;
            Vector3 pelvis,prop,origin,along,across,packRim;
            Vector3 drift,barrier,barrierNormal;
            Quaternion heading,dropTurn;
            float yaw,scale,pack,kitWidth,lean,pace,fraction;
            int step;
            bool live,prone,asleep,longPack;
            enum Support : byte { None, Ground, Drag, Lift }
            Support saved;
            public bool Observed => saved==Support.Ground;
            public Vector3? Landing => saved==Support.None ? null : links[0].parent.TransformPoint(pelvis);

            public void Reset()
            {
                Restore();
                live=asleep=retrieved=false;
                drift=barrierNormal=default;
                saved=Support.None;
                looseRoot=looseTip=-1;
                fraction=step=0;
            }

            public void Restore()
            {
                if (folded is not null)
                {
                    if (folded) folded.localScale=unfold;
                    folded=null;
                }
                if (!corrected) return;
                for (int i=0;i<before.Length;i++)
                    if (links[Extras+i]) links[Extras+i].localRotation=before[i];
                corrected=false;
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
                    links[Extras]=f.Left.toe;
                    links[Extras+1]=f.Right.toe;
                    links[Extras+2]=f.Left.knee.Find("PadL");
                    links[Extras+3]=f.Right.knee.Find("PadR");
                }
                // Rounded back, upper rim (half width, height above the ribs,
                // depth) and loose kit. A tall case tips onto its upper edge
                // before the centre of the pack touches (Art/people.py).
                // The two clothing cuts in each crew slot have the same contact
                // profile. Only the tall pack needs both ends fitted to a slope.
                role=Profile.Rig(role);
                int crewPack=role==Role.Mortar ? f.Person.Pack%PersonalKit.CrewPackGroups : -1;
                longPack=crewPack==0 && f.Person.Load!=FieldLoad.NoPack;
                kitWidth=KitRadius(role);
                (pack,packRim)=role switch
                {
                    Role.Drone=>(.39f,new Vector3(.144f,.222f,.385f)),
                    Role.Mortar when crewPack==1=>(.405f,new Vector3(.14f,.132f,.375f)),
                    Role.Mortar when crewPack==2=>(.355f,new Vector3(.122f,.168f,.341f)),
                    Role.Mortar=>(.483f,new Vector3(.19f,.639f,.458f)),
                    Role.Medic=>(.445f,new Vector3(.127f,.253f,.438f)),
                    Role.Guard=>(.422f,new Vector3(.139f,.238f,.408f)),
                    Role.AntiArmor=>(.412f,new Vector3(.293f,.276f,.399f)),
                    _=>(.353f,new Vector3(.12f,.174f,.341f))
                };
                if (f.Person.Load==FieldLoad.NoPack)
                {
                    // Without the rucksack the back of the vest bears the load.
                    pack=.172f;
                    packRim=new Vector3(.153f,.142f,.155f);
                }
                else if (role is Role.Line or Role.Medic)
                {
                    // The soft pack morph scales vertically about the webbing
                    // 15.4 cm below Chest, not about the centre of the bag.
                    float height=f.Person.Pack switch { 1=>.78f,2=>.91f,3=>1.07f,4=>1.058f,5=>1.12f,_=>1 };
                    packRim.y=(packRim.y+.154f)*height-.154f;
                }
                scale=f.Stature;
                prone=fromProne;
                var h=f.Hit;
                if (h.Loss!=LostLimb.None)
                {
                    // Reuse the two masses below the missing joint for the
                    // released piece. The elbow or knee stays with the body.
                    int side=h.Loss is LostLimb.LeftArm or LostLimb.LeftLeg ? Left : Right;
                    lowerLeg=h.Loss is LostLimb.LeftLeg or LostLimb.RightLeg;
                    looseRoot=side+(lowerLeg ? Ankle : Wrist);
                    looseTip=side+(lowerLeg ? Toe : Palm);
                }
                lean=h.Side*.75f+f.Person.Bias*.25f;
                pace=prone || !f.Placed ? 0 : Mathf.Clamp01(f.Speed/4);
                live=f.Placed && !h.Carried;
                if (!live) return;
                // The whole chain loses support on this sample. Inherit some
                // travel, but let the head and shoulders overtake the pelvis.
                var motion=f.Bearing*(new Vector3(.44f*lean,0,-.88f*pace));
                var push=f.Bearing*new Vector3(.65f*h.Side,0,h.FaceDown ? -1 : 1);
                var vertical=Vector3.down*(h.FatalHead ? 1.24f : h.Dead ? .99f : .83f);
                bool blast=h.Lift>0;
                if (blast)
                {
                    // The lane carries the whole chain. The shoulders take
                    // more of the pressure than the hips, the boots trail.
                    motion*=.3f;
                    push=h.Away*Mathf.Min(2.3f,h.Lift*.85f);
                    vertical=Vector3.up*h.Lift;
                }
                Launch(Seat,links[0].position,vertical+motion+push*.22f);
                Launch(Chest,bones[1].position,vertical+motion+push*.76f);
                Launch(Skull,SkullCenter(bones[3],scale),vertical+motion+push*(h.FatalHead ? 1.65f : 1.18f));
                Launch(Kit,bones[12].position,motion-f.Body.right*1.45f+(blast ? vertical*.68f : default));
                dropTurn=bones[12].rotation;
                Side(Left,6,f.Left,f.Body.right);
                Side(Right,10,f.Right,-f.Body.right);

                void Side(int index,int arm,Leg leg,Vector3 outward)
                {
                    var trail=blast ? vertical*(.71f+(index==Left ? .16f : -.16f)*lean)-push*.48f : default;
                    Launch(index+Knee,leg.knee.position,motion+outward*.46f+vertical*(blast ? .87f : .44f));
                    Launch(index+Ankle,leg.boot.position,motion*.28f+trail);
                    var toe=leg.toe ? leg.toe.position+leg.toe.up*(.07f*scale) :
                        leg.boot.position+leg.boot.up*(.19f*scale);
                    Launch(index+Toe,toe,motion*.17f+trail*.88f);
                    Launch(index+Shoulder,bones[arm-1].position,motion+outward*.18f+vertical+push*.8f);
                    Launch(index+Elbow,bones[arm].position,motion+outward*.73f+vertical);
                    Launch(index+Wrist,bones[arm+1].position,motion+outward*1.08f+vertical*.77f);
                    Launch(index+Palm,Reach.Glove(bones[arm],bones[arm+1]),motion+outward*1.24f+vertical*.69f);
                    if (looseRoot!=index+(lowerLeg ? Ankle : Wrist)) return;
                    var hinge=lowerLeg ? leg.knee : bones[arm];
                    var impulse=outward*(2.15f+.46f*f.Person.Bias)+motion+push*.9f;
                    var spin=f.Body.forward*(1.1f+f.Phase);
                    Launch(looseRoot,hinge.position,impulse+spin+Vector3.up*1.83f);
                    Launch(looseTip,hinge.position+hinge.up*(PieceLength*scale),impulse-spin+Vector3.up*.48f);
                }

                void Launch(int index,Vector3 p,Vector3 velocity)
                {
                    mass[index]=new Mass { At=p, Previous=p-velocity*(Step*(prone && !blast ? .32f : 1)) };
                }
            }

            Vector3 Inside(Vector3 p,float radius)
            {
                if (barrierNormal!=Vector3.zero)
                    p+=barrierNormal*Mathf.Max(0,radius-Vector3.Dot(p-barrier,barrierNormal));
                return ground.Inside(p,radius);
            }

            // Loose lateral guides provide an anatomical bend preference,
            // not a path to play back. Vertical motion comes from gravity,
            // connected masses and collision, never from a fade into Prone.
            void Guides(Figure f,bool place)
            {
                origin=place ? f.DisplayPoint+f.Hit.Away*f.Hit.Overrun :
                    f.Hit.Lift>0 ? f.Hit.Start : f.DisplayPoint;
                heading=f.Bearing;
                float sign=f.Hit.FaceDown ? -1 : 1;
                yaw=sign*(lean*34+f.Person.Drive*6)*(prone ? .28f : 1)*(1-.85f*f.Hit.Pull);
                var turn=Quaternion.AngleAxis(yaw,Vector3.up)*heading;
                var wall=ground.Wall!=Vector3.zero ? ground.Wall : barrierNormal;
                if (wall!=Vector3.zero)
                {
                    var axis=Vector3.Cross(wall,Vector3.up);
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
                Point(Chest,0,.246f,f.Hit.FaceDown ? ChestDepth(f.Person.Load) : pack-.018f);
                Point(Skull,.067f*lean,.64f,SkullRadius);
                Point(Kit,-.74f,.08f+.26f*f.Phase,kitWidth);
                Side(Left,1);
                Side(Right,-1);

                void Side(int index,float side)
                {
                    float fold=.5f+.5f*side*f.Person.Bias;
                    float sweep=side*f.Person.Curiosity;
                    float ankle=.183f+.15f*(1-fold), heel=-.837f+.156f*fold;
                    Point(index+Knee,side*(.21f+.15f*fold),-.383f,.123f);
                    Point(index+Ankle,side*ankle,heel,.105f);
                    Point(index+Toe,side*(ankle+.096f),heel-.137f,.042f);
                    Point(index+Shoulder,side*.222f,.414f,.115f);
                    Point(index+Elbow,side*(.396f+.039f*sweep),.361f+.194f*sweep,.078f);
                    Point(index+Wrist,side*(.432f+.094f*sweep),.337f+.427f*sweep,.056f);
                    Point(index+Palm,side*(.45f+.112f*sweep),.33f+.496f*sweep,.053f);
                    if (looseRoot==index+(lowerLeg ? Ankle : Wrist))
                    {
                        // First observed after death. Keep the piece beside
                        // the corresponding side without replaying a launch.
                        float end=(lowerLeg ? -.43f : .28f)+sweep*.17f;
                        Point(looseRoot,side*.87f,end,lowerLeg ? .092f : .075f);
                        Point(looseTip,side*(.87f+.6f*PieceLength),end-.8f*PieceLength,lowerLeg ? .08f : .046f);
                    }
                }

                void Point(int index,float side,float length,float radius)
                {
                    ref var m=ref mass[index];
                    m.Radius=radius*scale;
                    m.Goal=centre+(across*side+along*length)*scale;
                    if (!place) return;
                    m.At=Inside(m.Goal,m.Radius);
                    m.At.y=ground.Support(m.At,m.Radius,out _);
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
                bool blast=f.Hit.Lift>0;
                var shift=Vector3.zero;
                var lateral=across;
                if (blast)
                {
                    // Advance the lateral guides with the masses. A fixed
                    // guide pulls a thrown soldier back to the impact point.
                    float t=Mathf.Min(1,(step+1)*Step/f.Hit.Duration);
                    var next=f.Hit.Drift(t);
                    shift=next-drift;
                    drift=next;
                    if (t<1) lateral=Quaternion.AngleAxis(f.Hit.Roll(t),mass[Skull].At-mass[Seat].At)*across;
                    free=1-Mathf.SmoothStep(0,1,(step*Step-f.Hit.Duration+.16f)/.28f);
                }
                for (int i=0;i<mass.Length;i++)
                {
                    ref var m=ref mass[i];
                    var velocity=m.At-m.Previous;
                    bool detached=i==looseRoot || i==looseTip;
                    if (blast && !detached)
                    {
                        m.Goal+=shift;
                        m.At+=shift;
                    }
                    float drag=detached ? .994f : .949f;
                    velocity.x*=drag;
                    velocity.z*=drag;
                    velocity.y*=.996f;
                    var drive=detached ? Vector3.zero : m.Goal-m.At;
                    drive.y=0;
                    if (!blast && !detached && !prone && (i==Left+Ankle || i==Right+Ankle) && !m.Released)
                    {
                        // Peel the heels off separately as the knees buckle.
                        float load=(i==Left+Ankle ? 1 : -1)*f.Person.Bias;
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
                    Link(Left+Shoulder,Right+Shoulder,.446f,.5f);
                    Side(Left,lateral);
                    Side(Right,-lateral);
                    Separate(Left+Knee,Right+Knee,.208f);
                    if (looseRoot>=0) Link(looseRoot,looseTip,PieceLength,.5f);
                    if (looseRoot<0 || !lowerLeg) Separate(Left+Ankle,Right+Ankle,.149f);
                    if (looseRoot<0 || lowerLeg) Separate(Left+Palm,Right+Palm,.107f);
                    for (int i=0;i<mass.Length;i++)
                    {
                        ref var m=ref mass[i];
                        m.At=Inside(m.At,m.Radius);
                        float floor=ground.Support(m.At,m.Radius,out var normal);
                        if (m.At.y>floor) continue;
                        m.At.y=floor;
                        if (pass!=2) continue;
                        // A small inelastic return on a hard landing. Kill
                        // tangential motion at rest instead of skating downhill.
                        var movement=m.At-m.Previous;
                        float approach=Vector3.Dot(movement,normal);
                        float bounce=approach<-.012f ? -.13f*approach : 0;
                        movement-=normal*approach;
                        m.Previous=m.At-(movement.sqrMagnitude<.000002f ? Vector3.zero : movement*.72f)-normal*bounce;
                    }
                }

                void Side(int i,Vector3 outwards)
                {
                    var hip=mass[Seat].At+outwards*(.098f*scale);
                    // A shoulder can yield under a landing, within the travel
                    // of the clavicle. Its load transfers into the rib cage.
                    var girdle=Vector3.Lerp(mass[Chest].At,mass[Skull].At,.425f);
                    ref var shoulder=ref mass[i+Shoulder].At;
                    var rest=girdle+outwards*(.223f*scale);
                    shoulder=rest+Vector3.ClampMagnitude(shoulder-rest,.075f*scale);
                    Link(Chest,i+Shoulder,.288f,.14f);
                    // Limit knee flexion and keep each bend on its own side
                    // of the leg. A heel that catches shouldn't invert a knee.
                    ref var heel=ref mass[i+Ankle].At;
                    float fold=(i==Left ? 1 : -1)*f.Person.Bias;
                    float shortfall=scale*(.65f-.079f*fold)*unload-Vector3.Dot(hip-heel,along);
                    if (shortfall>0 && looseRoot!=i+Ankle) heel-=along*(.1f*shortfall);
                    ref var knee=ref mass[i+Knee].At;
                    float inside=.09f*scale*unload-Vector3.Dot(knee-(looseRoot==i+Ankle ? hip : (hip+heel)*.5f),outwards);
                    if (inside>0) knee+=outwards*(.31f*inside);
                    Attach(i+Knee,hip,.43f);
                    if (looseRoot!=i+Ankle)
                    {
                        Link(i+Knee,i+Ankle,.425f,.55f);
                        Link(i+Ankle,i+Toe,.19f,.18f);
                    }
                    Link(i+Shoulder,i+Elbow,.315f,.18f);
                    if (looseRoot!=i+Wrist)
                    {
                        Link(i+Elbow,i+Wrist,.27f,.39f);
                        Link(i+Wrist,i+Palm,.072f,.21f);
                        // Limit wrist flexion and folding back through the upper
                        // arm. The final IK solve retains the exact limb lengths.
                        Exclude(i+Palm,i+Elbow,.314f);
                        Exclude(i+Wrist,i+Shoulder,.19f);
                    }
                    Exclude(i+Elbow,Chest,.257f);
                    if (looseRoot==i+Wrist) return;
                    Exclude(i+Wrist,Skull,.203f);
                    Exclude(i+Wrist,Chest,.257f);
                    Exclude(i+Palm,Skull,.21f);
                    Exclude(i+Palm,Chest,.278f);
                    Exclude(i+Palm,Seat,.201f);
                }
            }

            void Separate(int left,int right,float distance)
            {
                var d=mass[left].At-mass[right].At;
                float gap=distance*scale;
                if (d.sqrMagnitude>=gap*gap) return;
                var apart=d.sqrMagnitude<1e-8f ? across : d.normalized;
                var correction=(apart*gap-d)*.5f;
                mass[left].At+=correction;
                mass[right].At-=correction;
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
                var p=Inside(m.At+(m.At-m.Previous)*fraction,m.Radius);
                p.y=Mathf.Max(p.y,ground.Support(p,m.Radius,out _));
                return p;
            }

            public bool Fit(Figure f,Battlefield map,bool held=false)
            {
                var h=f.Hit;
                bool stored=saved!=Support.None;
                // Losing sight mid-release freezes the fitted pose until the patient is seen again.
                bool rising=!h.Fallen && !(held && f.InTransfer && saved==Support.Lift);
                if (rising && (!stored || saved==Support.Lift || h.Contact<=.48f)) return false;
                f.Left.Save();
                f.Right.Save();
                if (!corrected)
                {
                    for (int i=0;i<before.Length;i++)
                        if (links[Extras+i]) before[i]=links[Extras+i].localRotation;
                    corrected=true;
                }
                if (rising)
                {
                    // Begin the get-up from this person's actual landing.
                    Recall(Mathf.SmoothStep(0,1,(h.Contact-.48f)/.52f));
                    // Blending two valid endpoint poses can swing a hand or
                    // boot through the uphill face before gait IK takes over.
                    var arms=f.Upper.Bones;
                    Brace(arms[5],arms[6],arms[7],.058f);
                    Brace(arms[9],arms[10],arms[11],.058f);
                    Brace(f.Left.hip,f.Left.knee,f.Left.boot,.094f,true);
                    Brace(f.Right.hip,f.Right.knee,f.Right.boot,.094f,true);
                    return true;

                    void Brace(Transform root,Transform joint,Transform end,float pad,bool leg=false)
                    {
                        var tip=end.position;
                        float floor=ground.Support(tip,pad*scale,out _);
                        if (floor<=tip.y) return;
                        var goal=tip;
                        goal.y=floor;
                        var rotation=end.rotation;
                        if (FitChain(root,joint,tip,goal,Vector3.up,ground.Floor(joint.position)+.087f*scale,1,leg:leg))
                            end.rotation=rotation;
                    }
                }
                var room=f.LastRoom>=0 ? map.Structures[f.LastRoom] : null;
                bool changed=ground.Sample(map,f.DisplayPoint,room!=null,f.SampleWeight,room:room,storey:f.LastFloor);
                if (!stored && h.Lift>0 && room==null && ground.Wall==Vector3.zero)
                {
                    // CanLand protects the root. Keep outstretched hands and
                    // the loose rifle on this side of the first wall or bag.
                    var from=(live ? h.Start : f.DisplayPoint)+Vector3.up*.48f;
                    var hit=ShotPath.First(map,from,from+h.Away*(h.Travel+1.18f));
                    if (hit.Blocked && Mathf.Abs(hit.Normal.y)<.1f)
                    {
                        barrier=hit.Point;
                        barrierNormal=hit.Normal.Ground().normalized.World(0);
                    }
                }
                bool moved=origin!=f.DisplayPoint || heading!=f.Bearing;
                if (stored && (held || asleep && h.Dead && !changed && !moved && !h.Carried))
                {
                    Recall(1);
                    return true;
                }
                if (h.Carried || saved is Support.Drag or Support.Lift || (stored && (origin-f.DisplayPoint).sqrMagnitude>2))
                {
                    barrierNormal=default;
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
                        m.At=Inside(m.At,m.Radius);
                        m.At.y=ground.Support(m.At,m.Radius,out _);
                        m.Previous=m.At;
                    }
                }
                origin=f.DisplayPoint;
                // Ground pieces are gathered at pickup. Neither a turn nor
                // an interrupted evacuation may tow a second limb along.
                retrieved|=h.Carried;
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
                if (h.Knocked) point=Reach.Glove(bones[10],bones[11]);
                item.SetPositionAndRotation(point,loose==1 ? rest : Quaternion.Slerp(dropTurn,rest,loose));
                if (!f.InTransfer) Remember(f);
                asleep=step>=Last && h.Dead && h.Brace==0 && h.Pull==0 && !f.InTransfer;
                return true;
            }

            // Also called after a paired lift. A fading contact must keep its
            // last observed limbs without following an unobserved carrier.
            public void Remember(Figure f)
            {
                links[0].GetLocalPositionAndRotation(out pelvis,out pose[0]);
                for (int i=1;i<links.Length;i++)
                    if (i==PropLink) links[i].GetLocalPositionAndRotation(out prop,out pose[i]);
                    else if (links[i]) pose[i]=links[i].localRotation;
                saved=f.InTransfer ? Support.Lift : f.Hit.Carried ? Support.Drag : Support.Ground;
            }

            public void Shade(Figure f,FieldEffects effects,float weight)
            {
                if (weight<=0) return;
                var bones=f.Upper.Bones;
                bones[3].GetPositionAndRotation(out var head,out var headTurn);
                var chest=bones[1].position;
                var hips=links[0].position;
                Shadow(hips,chest,.39f,.275f,.72f);
                Shadow(chest,bones[2].position,.314f,f.Hit.FaceDown ? (f.Person.Load==FieldLoad.NoVest ? .145f : .215f) : pack,.55f);
                Shadow(head,head+(headTurn*Vector3.up)*(.185f*scale),.226f,.156f,.61f);
                Side(5,f.Left,Left);
                Side(9,f.Right,Right);
                if (looseRoot>=0 && !retrieved) Shadow(Position(looseRoot),Position(looseTip),lowerLeg ? .164f : .125f,.083f,.54f);
                bones[12].GetPositionAndRotation(out var item,out var turn);
                var forward=turn*Vector3.forward;
                Shadow(item+forward*.17f,item-forward*.31f,.095f,kitWidth,.42f);

                void Side(int arm,Leg leg,int index)
                {
                    var elbow=bones[arm+1].position;
                    var knee=leg.knee.position;
                    Shadow(bones[arm].position,elbow,.158f,.1f,.48f);
                    if (looseRoot!=index+Wrist)
                    {
                        bones[arm+2].GetPositionAndRotation(out var wrist,out var rotation);
                        Shadow(elbow,wrist+(rotation*Vector3.up)*(.072f*scale),.124f,.075f,.58f);
                    }
                    Shadow(leg.hip.position,knee,.192f,.112f,.5f);
                    if (looseRoot==index+Ankle) return;
                    var boot=leg.boot.position;
                    Shadow(knee,boot,.157f,.102f,.52f);
                    Shadow(boot,leg.toe ? leg.toe.position : boot,.132f,.099f,.53f);
                }

                void Shadow(Vector3 a,Vector3 b,float width,float depth,float alpha) =>
                    effects.Contact(ground,a,b,width*scale,depth*scale,alpha*weight);
            }

            void Recall(float weight)
            {
                RecallPair(0,pelvis);
                for (int i=1;i<links.Length;i++)
                    if (i==PropLink) RecallPair(i,prop);
                    else if (links[i])
                        links[i].localRotation=weight==1 ? pose[i] : Quaternion.Slerp(links[i].localRotation,pose[i],weight);

                void RecallPair(int i,Vector3 point)
                {
                    var turn=pose[i];
                    if (weight!=1)
                    {
                        links[i].GetLocalPositionAndRotation(out var at,out var rotation);
                        point=Vector3.Lerp(at,point,weight);
                        turn=Quaternion.Slerp(rotation,turn,weight);
                    }
                    links[i].SetLocalPositionAndRotation(point,turn);
                }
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
                float support=brace*(.11f+.043f*h.Breath);
                var seat=Position(Seat);
                var ribs=Position(Chest);
                var crown=Position(Skull)+Vector3.up*((support+.235f*h.Pull)*scale);
                var pelvisTurn=Quaternion.AngleAxis(yaw*fall*.74f,Vector3.up)*hips.rotation;
                float tumble=h.Spin==0 ? 0 : h.Roll(h.Progress);
                if (tumble!=0) pelvisTurn*=Quaternion.AngleAxis(tumble*.83f,Vector3.up);
                hips.SetPositionAndRotation(seat,pelvisTurn);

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
                roll+=tumble+brace*h.GuardSide*(h.FaceDown ? -1 : 1)*19;
                chest.GetPositionAndRotation(out var chestAt,out var chestTurn);
                var turn=back.sqrMagnitude>.001f ? Quaternion.AngleAxis(roll,axis)*Quaternion.LookRotation(back,axis) : chestTurn;
                turn=Quaternion.Slerp(chestTurn,turn,Mathf.SmoothStep(0,1,h.Progress*1.75f));
                var spineAt=spine.position;
                float length=(chestAt-spineAt).magnitude;
                var probe=spineAt+(ribs-spineAt).normalized*length;
                float pad=h.FaceDown ? f.Person.Load==FieldLoad.NoVest ?
                    Mathf.Max(Edge(-.074f,-.135f),Edge(.105f,-.15f)) :
                    Mathf.Max(Edge(-.074f,-.241f),Edge(.105f,-.204f)) :
                    Mathf.Max(Edge(packRim.y,packRim.z,packRim.x),Mathf.Max(Edge(-.086f,pack-.009f),Edge(.135f,pack-.007f)));
                // The diagonal load also extends below the waist. Support both
                // ends on slopes so the lower corner cannot sink on a roll.
                if (longPack && !h.FaceDown) pad=Mathf.Max(pad,Edge(-.281f,.46f,.243f));
                float lift=scale*(brace*(.042f+.026f*h.Breath)+h.Pull*.096f);
                ribs.y=Mathf.Max(ribs.y,pad)+lift;
                float raise=pad+lift-spineAt.y-length*.966f;
                if (raise>0)
                {
                    hips.position+=Vector3.up*raise;
                    spineAt=spine.position;
                }
                var aim=(ribs-spineAt).normalized;
                if (spineAt.y+aim.y*length<pad+lift)
                    aim=Elevate(aim,(pad+lift-spineAt.y)/length);
                spine.rotation=Quaternion.FromToRotation(spine.up,aim)*spine.rotation;
                chest.rotation=turn;

                // Apply a patient's twitch only after fitting the chest. Moving
                // the shoulder or planted palm with it can swing a nearly
                // straight elbow a long way across the slope.
                crown.y+=.035f*scale*brace*h.Twitch;
                neck.GetPositionAndRotation(out var neckAt,out var neckTurn);
                var orient=Quaternion.FromToRotation(head.position-neckAt,crown-neckAt)*neckTurn;
                neck.rotation=Quaternion.RotateTowards(neckTurn,orient,38);
                head.GetPositionAndRotation(out var headAt,out var headTurn);
                var reach=Vector3.RotateTowards(chest.up,(crown-headAt).normalized,.98f,0);
                float radius=scale*(h.FaceDown ? .155f : .157f);
                float arm=SkullOffset*scale;
                float floor=ground.Floor(headAt+reach*arm)+radius;
                if (headAt.y+reach.y*arm<floor) reach=Elevate(reach,(floor-headAt.y)/arm);
                var look=Quaternion.FromToRotation(headTurn*Vector3.up,reach)*headTurn;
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
                // Fit the shoulder first. A planted elbow can push the
                // clavicle up, but cannot pull it through the rib cage.
                var clavicle=bones[arm-1];
                clavicle.GetPositionAndRotation(out var socketAt,out var socketTurn);
                var socket=bones[arm].position-socketAt;
                var shift=Position(index+Shoulder)-socketAt;
                var shrug=Quaternion.FromToRotation(socket,shift);
                clavicle.rotation=Quaternion.RotateTowards(Quaternion.identity,shrug,22*settle)*socketTurn;
                var wrist=bones[arm+2];
                var joint=Position(index+Wrist);
                var hand=Position(index+Palm);
                var elbow=Position(index+Elbow);
                // A soldier getting back up still has the rifle in the right hand.
                if (h.Brace>0 && (h.Knocked ? index==Left : side!=h.GuardSide))
                {
                    var brace=bones[arm].position+(along*.215f+outwards*.12f)*scale;
                    brace.y=ground.Floor(brace)+scale*.059f;
                    joint=Vector3.Lerp(joint,brace-along*(.072f*scale),h.Brace);
                    hand=Vector3.Lerp(hand,brace,h.Brace);
                    elbow=Vector3.Lerp(elbow,brace+(outwards*.095f-along*.235f)*scale,h.Brace);
                }
                else if (h.Brace>0 && !h.Knocked)
                {
                    // Guard the ribs on the back, or draw the hand up beside
                    // the cheek when the chest is against the ground.
                    var guard=h.HeadWound || h.FaceDown ?
                        SkullCenter(bones[3],scale)+outwards*(.214f*scale) :
                        Vector3.Lerp(links[0].position,bones[1].position,.48f)-bones[1].forward*((ChestDepth(f.Person.Load)+.05f)*scale);
                    hand=Vector3.Lerp(hand,guard,h.Brace);
                    joint=Vector3.Lerp(joint,guard+outwards*(.072f*scale),h.Brace);
                    elbow+=outwards*(.13f*h.Brace*scale);
                }
                if (looseRoot==index+Wrist) Upper(bones[arm],bones[arm+1],elbow,.082f);
                else
                {
                    Solve(bones[arm],bones[arm+1],wrist.position,joint,elbow,.082f,.056f);
                    // A clamped reach can place the wrist uphill of the
                    // simulated hand. Refit there before orienting the palm.
                    var tip=wrist.position;
                    float support=ground.Support(tip,.056f*scale,out var normal);
                    if (tip.y<support)
                    {
                        var goal=tip;
                        goal.y=support;
                        // A vertical lift can overfold the elbow. Slide along the
                        // slope to minimum reach so FitChain won't push the wrist back down.
                        var shoulder=bones[arm].position;
                        var hinge=bones[arm+1].position;
                        float near=JointReach((hinge-shoulder).magnitude,(tip-hinge).magnitude,0,false);
                        var delta=goal-shoulder;
                        if (delta.sqrMagnitude<near*near)
                        {
                            float height=Vector3.Dot(delta,normal);
                            var tangent=delta-normal*height;
                            if (tangent.sqrMagnitude<1e-7f) tangent=Vector3.ProjectOnPlane(outwards,normal);
                            goal=shoulder+normal*height+tangent.normalized*Mathf.Sqrt(Mathf.Max(0,near*near-height*height));
                        }
                        Solve(bones[arm],bones[arm+1],tip,goal,elbow,.082f,.056f);
                    }
                    // Preserve forearm length while a loose hand drops to the
                    // surface. The mitten and detailed glove share this axis.
                    var direction=(hand-joint).normalized;
                    var palm=Vector3.RotateTowards(wrist.up,direction,.76f*settle,0);
                    float reach=.072f*scale;
                    float floor=ground.Support(wrist.position+palm*reach,.053f*scale,out _);
                    if (wrist.position.y+palm.y*reach<floor)
                        palm=Elevate(palm,(floor-wrist.position.y)/reach);
                    wrist.rotation=Quaternion.FromToRotation(wrist.up,palm)*wrist.rotation;
                }

                // As support goes, the feet roll onto an edge. A toe-down
                // prone boot must not hold the entire shin above the ground.
                float roll=(h.FaceDown ? 87 : -32)*side+f.Person.Drive*8;
                var boot=leg.boot;
                var ankle=Position(index+Ankle);
                var knee=Position(index+Knee);
                if (looseRoot==index+Ankle)
                {
                    Upper(leg.hip,leg.knee,knee,.123f);
                    return;
                }
                if (h.Brace>0 && side==h.GuardSide)
                {
                    float draw=h.Brace*(.21f+.024f*h.Breath+.04f*h.Twitch)*scale;
                    ankle+=along*draw;
                    knee+=(outwards*.73f+(h.FaceDown ? along : Vector3.up))*draw;
                }
                var shin=Vector3.ProjectOnPlane(ankle-knee,Vector3.up);
                float swing=Mathf.Clamp(Vector3.SignedAngle(-along,shin,Vector3.up),-48,48);
                var angle=Quaternion.AngleAxis((yaw*.26f+swing)*settle,Vector3.up)*
                    Quaternion.AngleAxis(roll*settle,Quaternion.AngleAxis(yaw*settle*.74f,Vector3.up)*f.Body.forward)*boot.rotation;
                if (leg.toe)
                {
                    // The toe end lags the heel. Split the response between
                    // the ankle and a bounded bend around the ball of the foot.
                    var tip=(Position(index+Toe)-ankle)/scale;
                    var front=leg.toe.localRotation*Vector3.up;
                    var bend=Vector3.up*.1266f;
                    var swingTo=Quaternion.FromToRotation(angle*(bend+front*.07f),tip);
                    angle=Quaternion.RotateTowards(Quaternion.identity,swingTo,21*settle)*angle;
                    var target=Vector3.ProjectOnPlane(Quaternion.Inverse(angle)*tip-bend,Vector3.right);
                    float curl=Mathf.Clamp(Vector3.SignedAngle(front,target,Vector3.right),-13,24);
                    leg.toe.localRotation=Quaternion.AngleAxis(curl*settle,Vector3.right)*leg.toe.localRotation;
                }
                float pad=ground.Sole(leg.toe,angle,ankle,scale);
                float air=Mathf.Max(0,ankle.y-ground.Support(ankle,mass[index+Ankle].Radius,out _));
                ankle.y=pad+air;
                var shell=links[Extras+(index==Left ? 2 : 3)];
                var thigh=leg.hip.rotation;
                var calf=leg.knee.rotation;
                var cover=shell ? shell.rotation : Quaternion.identity;
                Solve(leg.hip,leg.knee,boot.position,ankle,knee,.123f,(pad-ground.Floor(ankle))/scale);
                boot.rotation=angle;
                // Art/rig.py seats the pad half way between thigh and shin.
                // Carry that relationship through the change made by IK.
                if (shell)
                    shell.rotation=Quaternion.Slerp(leg.hip.rotation*Quaternion.Inverse(thigh),
                        leg.knee.rotation*Quaternion.Inverse(calf),.5f)*cover;

                // No hand or foot remains to plant on this side.
                void Upper(Transform root,Transform end,Vector3 target,float radius)
                {
                    root.GetPositionAndRotation(out var at,out var rotation);
                    var link=end.position-at;
                    float length=link.magnitude;
                    var direction=(target-at).normalized;
                    float clearance=ground.Support(at+direction*length,radius*scale,out _);
                    if (at.y+direction.y*length<clearance)
                        direction=Elevate(direction,(clearance-at.y)/length);
                    root.rotation=Quaternion.FromToRotation(link,direction)*rotation;
                }

                void Solve(Transform root,Transform middle,Vector3 tip,Vector3 goal,Vector3 bend,float radius,float endPad)
                {
                    var a=root.position;
                    var b=middle.position;
                    float length=(b-a).magnitude+(tip-b).magnitude-.0004f;
                    goal=Inside(goal,endPad*scale);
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
                    bool thigh=root==leg.hip;
                    if (!FitChain(root,middle,tip,goal,normal,pad,1,pole,rest,leg:thigh) || !thigh) return;

                    // Art/people.py mounts the extra pouch on the outer
                    // thigh. A rolled hip can land on it before the knee.
                    // Transfer its clearance to the knee by the lever ratio,
                    // keeping both the hip and the planted heel in place.
                    const float alongThigh=.23f;
                    float offset=index==Right && f.Person.Item!=Special.None ? .147f : .083f;
                    var turn=root.rotation;
                    var pocket=a+((turn*Vector3.up)*alongThigh+(turn*Vector3.right)*(side*offset))*scale;
                    float lift=ground.Support(pocket,.046f*scale,out _)-pocket.y;
                    if (lift<=0) return;
                    float support=Vector3.Dot(normal,middle.position)+lift*normal.y*(.43f/alongThigh);
                    FitChain(root,middle,leg.boot.position,goal,normal,support,1,pole,leg:true);
                }
            }
        }
    }
}
