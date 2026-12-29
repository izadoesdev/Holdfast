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
            if (!inside) steps=default;
            if (inside || !walking) rim=null;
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
            BeginPatch(map,size,current,inside,room);
            centre=point;
            doorway=entry ? room.DoorHalfWidth : 0;
            deck=at.y;
            if (inside) return true;
            if (weight>1.09f)
            {
                float best=1.4f;
                foreach (var cut in map.Cuts)
                {
                    var here=Battlefield.NearestOnLine(point,cut.a,cut.b);
                    float d=(point-here).sqrMagnitude;
                    if (d>=best) continue;
                    best=d;
                    channel=here.World(map.Natural(here)+Battlefield.FloorDrop);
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
            BeginPatch(map,size,current,false,null);
            steps=default;
            rim=null;
            Fill(map,point,resolution,1,reuse);
        }

        void BeginPatch(Battlefield map,int size,int current,bool inside,Structure room)
        {
            field=map;
            cells=size;
            cuts=map.Cuts.Count;
            revision=current;
            indoors=inside;
            enclosure=room;
            Wall=Vector3.zero;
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
                    heights[x+z*Side]=drop<Boards ? map.Natural(p)+Boards : map.RootHeight(p,drop);
                }
            }
        }

        // The pelvis and both boots use the same triangles. On a steep
        // bank, limit vertical lag to what a planted leg can absorb.
        Trenchworks rim;
        FieldView.StepRun steps;
        Vector2 stepCentre;
        bool bank;
        float BankFloor(Vector3 at) => bank && rim!=null ? rim.Support(at.Ground(),Floor(at)) : Floor(at);

        public void Stairs(FieldView.StepRun steps,Vector2 centre)
        {
            this.steps=steps;
            stepCentre=centre;
            if (steps.Along!=Vector2.zero) rim=null;
        }

        // The take supplies the instant of contact. The same tread used for
        // the planted sole determines how it sounds on a stair or threshold.
        public FoleyTone Underfoot(Structure room,float storey) => steps.Along!=Vector2.zero ?
            steps.Surface : FieldView.StepRun.SurfaceOf(room,Mathf.Max(0,Mathf.RoundToInt(storey/Structure.Upstairs)));

        // The doorstep or the stairs he is on, if any.
        internal FieldView.StepRun Steps => indoors ? steps : default;
        internal float StepDistance(Vector3 at) => steps.Distance+Vector2.Dot(at.Ground()-stepCentre,steps.Along);

        // The floor behind the open door of a cab, for the man who is pulled out over its sill.
        const float CabDeep=1.6f, CabWide=.6f; // metres from the sill to the middle of the cab, and to either side of the door
        public Vector3 Sill { get; private set; }
        public Vector2 Exit { get; private set; }
        public bool InCab => Exit!=default;
        public void Cab(Vector3 sill,Vector2 exit) => (Sill,Exit)=(sill,exit);

        // How much higher than the ground he is held up there. Past the sill he slides down as steeply as a body falls while
        // his mate walks: to the ground in half the metres it lies below.
        public float Step(Vector3 at,float slope=2)
        {
            if (!InCab) return 0;
            var from=(at-Sill).Ground();
            float off=Vector2.Dot(from,Exit), drop=Sill.y-Height(GridX(at.x),GridZ(at.z));
            return off<-CabDeep || Mathf.Abs(Vector2.Dot(from,Vector2.Perpendicular(Exit)))>CabWide ? 0 : Mathf.Max(0,drop-slope*Mathf.Max(0,off));
        }

        // The hips follow the continuous bank. Each sole can be on a different board.
        public float WalkFloor(Vector3 at,out bool tread)
        {
            if (indoors)
            {
                tread=true;
                return steps.Along==Vector2.zero ? deck : steps.Floor(StepDistance(at),out tread);
            }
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
            // A casualty being pulled across the lip can still be entirely above the revetment.
            const float wallHeight=1.2f;
            float height=p.y-channel.y;
            if (Wall==Vector3.zero || height-radius>=wallHeight) return p;
            float width=Mathf.Lerp(Trenchworks.WallFoot,Trenchworks.WallHead,height/wallHeight)-.06f-radius;
            float d=Vector3.Dot(p-channel,Wall);
            return p+Wall*(Mathf.Clamp(d,-width,width)-d);
        }

        float GridX(float x) => Mathf.Clamp((x-start.x)*density,0,cells-1.001f);
        float GridZ(float z) => Mathf.Clamp((z-start.y)*density,0,cells-1.001f);

        public float Floor(Vector3 p) => indoors ? deck : Height(GridX(p.x),GridZ(p.z))+Step(p);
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

        public float Support(Vector3 p,float radius,out Vector3 normal)
        {
            float height=ContactHeight(p,radius,out normal,out float slope);
            normal/=slope;
            return height;
        }

        // Only the final contact pass needs a unit normal for the bounce.
        internal float ContactHeight(Vector3 p,float radius) => ContactHeight(p,radius,out _,out _);

        internal float ContactHeight(Vector3 p,float radius,out Vector3 normal,out float slope)
        {
            if (indoors) { normal=Vector3.up; slope=1; return deck+radius; }
            float floor=Height(GridX(p.x),GridZ(p.z),out float dx,out float dz,out int sign);
            normal=new Vector3(-sign*dx*density,1,-sign*dz*density);
            slope=normal.magnitude;
            if (Step(p) is var step && step>0)
            {
                (normal,slope)=(Vector3.up,1);
                floor+=step;
            }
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

        public float Sole(Quaternion toe,Quaternion angle,Vector3 ankle,float scale)
        {
            // Foot.up points down the instep to the toe joint (.112,-.059).
            // Restore the shoe axes before testing heel, tread and toe cap.
            var front=angle*new Vector3(0,.885f,.466f);
            var up=angle*new Vector3(0,-.466f,.885f);
            var side=angle*Vector3.right;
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
        internal const float SkullRadius=.153f, SkullOffset=.145f;
        internal static Vector3 SkullCenter(Transform head,float scale)
        {
            head.GetPositionAndRotation(out var at,out var turn);
            return at+(turn*Vector3.up)*(SkullOffset*scale);
        }
        static float ChestDepth(FieldLoad load) => load==FieldLoad.NoVest ? .145f : .204f;

        // The laid pieces stay parented to Chest but inactive. Use the same
        // mesh the player sees, including the folded stand's off-centre feet.
        internal static Bounds MortarBounds(Transform chest)
        {
            for (int i=0;i<chest.childCount;i++)
            {
                var load=chest.GetChild(i);
                if (!load.gameObject.activeSelf) continue;
                var name=load.name;
                if (!name.EndsWith("MortarBarrel",System.StringComparison.Ordinal) &&
                    !name.EndsWith("MortarPlate",System.StringComparison.Ordinal)) continue;
                var piece=load.GetComponentInChildren<MeshRenderer>(true);
                var box=piece.localBounds;
                Vector3 Local(Vector3 p) => chest.InverseTransformPoint(piece.transform.TransformPoint(p));
                var lo=box.min;
                var hi=box.max;
                var result=new Bounds(Local(box.center),Vector3.zero);
                for (int corner=0;corner<8;corner++)
                    result.Encapsulate(Local(new Vector3(
                        (corner&1)==0 ? lo.x : hi.x,(corner&2)==0 ? lo.y : hi.y,(corner&4)==0 ? lo.z : hi.z)));
                return result;
            }
            return default;
        }

        internal sealed partial class FallDynamics
        {
            public const float Sleep=1;
            public readonly LandingSurface Surface=new();
            public bool Observed { get; private set; }
            int tick;
            Vector3 barrier,normal;
            bool rigidPack;
            int packCut;
            FieldLoad packLoad;
            public float Depth;
            public Vector3 Rim,Base;
            public float Offset;

            public void Reset()
            {
                Restore();
                Observed=false;
                lost=LostLimb.None;
                retrieved=false;
                normal=default;
            }

            public Vector3 Inside(Vector3 p,float radius)
            {
                if (normal!=Vector3.zero) p+=normal*Mathf.Max(0,radius-Vector3.Dot(p-barrier,normal));
                return Surface.Inside(p,radius);
            }

            public void Observe(Figure f,Battlefield map)
            {
                ref readonly var h=ref f.Hit;
                if (!Observed || tick!=h.FallTick)
                {
                    Reset();
                    (Observed,tick)=(true,h.FallTick);
                    FitPack(f);
                    // The simulation has cleared the lane for the centre of the
                    // man. His arms, boots and dropped rifle must stop at the wall.
                    if (h.Lift>0 && f.LastRoom<0 && Surface.Wall==Vector3.zero)
                    {
                        var from=h.Start+Vector3.up*.48f;
                        var hit=ShotPath.First(map,from,from+h.Away*(h.Travel+1.18f));
                        if (hit.Blocked && Mathf.Abs(hit.Normal.y)<.1f)
                            (barrier,normal)=(hit.Point,hit.Normal.Ground().normalized.World(0));
                    }
                }
                else EnsurePack(f);
                if (h.Carried) normal=default;
                if (h.Loss!=LostLimb.None) Separate(f,map);
            }

            public void EnsurePack(Figure f)
            {
                if (Depth==0 || packCut!=f.Person.Pack || packLoad!=f.Person.Load ||
                    f.ModelRole==Role.Mortar && rigidPack!=f.CarryingMortar) FitPack(f);
            }

            public void FitPack(Figure f)
            {
                packCut=f.Person.Pack;
                packLoad=f.Person.Load;
                // The crew slot stays the same when the tube comes off the pack.
                rigidPack=f.ModelRole==Role.Mortar && f.CarryingMortar;
                Offset=0;
                Base=default;
                if (f.Person.Load==FieldLoad.NoPack)
                {
                    Depth=.172f;
                    Rim=new Vector3(.153f,.142f,.155f);
                    return;
                }
                var load=rigidPack ? MortarBounds(f.Act.Bone(Takes.Chest)) : default;
                if (load.size.y>0)
                {
                    Depth=load.max.z;
                    Offset=load.center.x;
                    Rim=new Vector3(load.extents.x,load.max.y,Depth);
                    Base=new Vector3(load.extents.x,load.min.y,Depth);
                    return;
                }
                if (Profile.Rig(f.ModelRole)==Role.Medic)
                {
                    (Depth,Rim)=Stretcher(f.Army);
                    return;
                }
                // All other roles wear the same national pack. Load scales
                // its lid about the webbing 15.4 cm below the chest.
                (Depth,Rim)=f.Army switch
                {
                    Faction.Union=>(.384f,new Vector3(.15f,.3f,.306f)),
                    Faction.China=>(.365f,new Vector3(.13f,.226f,.307f)),
                    Faction.FreeTowns when f.Person.Pack%2==1=>(.389f,new Vector3(.146f,.185f,.365f)),
                    Faction.FreeTowns=>(.374f,new Vector3(.13f,.25f,.332f)),
                    Faction.Frontier=>(.38f,new Vector3(.15f,.235f,.345f))
                };
                float height=f.Person.Pack switch { 1=>.78f,2=>.91f,3=>1.07f,4=>1.058f,5=>1.12f,_=>1 };
                Rim.y=(Rim.y+.154f)*height-.154f;
            }

            public void Shade(Figure f,FieldEffects effects,float weight)
            {
                if (weight<=0) return;
                var man=f.Act;
                float s=f.Stature;
                Shadow(man.At(Takes.Hips),man.At(Takes.Chest),.39f,.275f,.72f);
                Shadow(man.At(Takes.Chest),man.At(Takes.Neck),.314f,f.Hit.FaceDown ? ChestDepth(f.Person.Load) : Depth,.55f);
                Shadow(man.At(Takes.Head),man.Crown,.226f,.156f,.61f);
                Side(Takes.ArmL,Takes.LegL,LostLimb.LeftArm,LostLimb.LeftLeg);
                Side(Takes.ArmR,Takes.LegR,LostLimb.RightArm,LostLimb.RightLeg);
                if (lost!=LostLimb.None && !retrieved) Shadow(partA,partB,lowerLeg ? .164f : .125f,.083f,.54f);
                man.Gun.GetPositionAndRotation(out var item,out var rotation);
                var forward=Turn.Rot(rotation,Vector3.forward);
                Shadow(item+forward*.17f,item-forward*.31f,.095f,KitRadius(f.ModelRole),.42f);

                void Side(int arm,int leg,LostLimb sleeve,LostLimb boot)
                {
                    var elbow=man.At(arm+1);
                    var knee=man.At(leg+1);
                    Shadow(man.At(arm),elbow,.158f,.1f,.48f);
                    if (lost!=sleeve) Shadow(elbow,man.Palm(arm+2),.124f,.075f,.58f);
                    Shadow(man.At(leg),knee,.192f,.112f,.5f);
                    if (lost==boot) return;
                    Shadow(knee,man.At(leg+2),.157f,.102f,.52f);
                    Shadow(man.At(leg+2),man.At(leg+3),.132f,.099f,.53f);
                }

                void Shadow(Vector3 a,Vector3 b,float width,float depth,float alpha) =>
                    effects.Contact(Surface,a,b,width*s,depth*s,alpha*weight);
            }
        }

        internal sealed partial class Performer
        {
            bool loose;
            float limp;
            Vector3 fallSpeed;
            Quaternion landing, sightChest, sightNeck, sightHead;

            // Start from the actual shoulders and cheek on the stock.
            public void LeaveSights() => (sightChest,sightNeck,sightHead)=(turn[Chest],turn[Neck],turn[Head]);

            // From the instant the fingers open, a rolling wrist no longer turns the rifle.
            void Slump(in Cue cue,float dt)
            {
                if (!loose || cue.Fresh)
                {
                    loose=true;
                    if (cue.Fresh)
                    {
                        gun=Turn.Yaw(yaw);
                        gunPlace=at[Takes.HandR];
                    }
                    var along=Turn.Rot(gun,Vector3.back);
                    along.y=0;
                    if (along.sqrMagnitude<.01f) along=Turn.Ahead(yaw);
                    // A right-feed steel box projects below the receiver on that side.
                    float side=Owner.Magazine?.RightFeed==true || Turn.Rot(gun,Vector3.right).y<=0 ? 1 : -1;
                    landing=Barrel(along.normalized,side*Mathf.PI*.5f);
                    fallSpeed=Vector3.ClampMagnitude(cue.Velocity.World(0),2.6f)+cue.Push*.31f+Vector3.down;
                }
                carriage=Carriage.Loose;
                raise=raiseSpeed=0;
                limp=cue.Fresh ? 1 : Mathf.Min(1,limp+dt*5);
                if (act<0)
                {
                    var slack=Turn.Exp(new Vector3(-.12f,.5f*(Own(81)>.5f ? 1 : -1),.2f));
                    turn[Head]=Turn.Mul(turn[Chest],slack);
                    turn[Neck]=Turn.Blend(turn[Chest],turn[Head],.5f);
                }
                if (limp<1)
                {
                    float t=limp*limp*(3-2*limp);
                    var chest=Turn.Blend(sightChest,turn[Chest],t);
                    RotateAbove(Chest,Turn.Mul(chest,Turn.Inv(turn[Chest])),at[Chest]);
                    turn[Head]=Turn.Blend(sightHead,turn[Head],t);
                    turn[Neck]=Turn.Blend(sightNeck,turn[Neck],t);
                }
                Join(Head);
                handL.On=handR.On=On.Take;
                // The fall supplies the starting wrist. Only the final reach to the wound advances this elbow's spring.
                ref readonly var hit=ref Owner.Hit;
                ref var fold=ref hit.GuardSide>0 ? ref foldL : ref foldR;
                ref var swing=ref hit.GuardSide>0 ? ref swingL : ref swingR;
                var before=(fold,swing);
                MoveHands(cue);
                if (hit.Fallen && !hit.Knocked && hit.Brace*hit.Contact>0) (fold,swing)=before;
            }

            // A low seat can also be a kneel. Only a supported chest can skip the fall.
            public bool Lying => at[Chest].y-root.y<.39f*stature && at[Hips].y-root.y<.34f*stature;
            public Vector3 Crown => at[Head]+Turn.Rot(turn[Head],Vector3.up)*(SkullOffset*stature);

            // Keep the chosen fall, including the stride it began on. Only the blast
            // lane, the ground under the gear and a live patient's effort change it.
            public void Casualty(Figure f,Battlefield map)
            {
                ref readonly var h=ref f.Hit;
                if (!h.Fallen)
                {
                    if (f.Fall.Observed && h.Contact<=0) f.Fall.Reset();
                    if (h.Nod!=0 || h.Shock!=0)
                    {
                        var impulse=new Vector3(-h.Nod*.016f,h.GuardSide*h.Shock*.09f,h.Nod*h.GuardSide*.011f);
                        turn[Head]=Turn.Mul(turn[Head],Turn.Exp(impulse));
                    }
                    if (h.Contact>0) ClearLimbs(f.Fall);
                    if (haul>0) Haul(null);
                    return;
                }
                f.Fall.Observe(f,map);
                if (h.Lift>0)
                {
                    float t=h.Progress;
                    var drift=h.Start+h.Drift(t)-root;
                    drift.y=(h.Start.y-root.y+h.Lift*h.Duration*t)*(1-t);
                    var by=Turn.About(Turn.Rot(turn[Hips],Vector3.up),h.Roll(t)*Mathf.Deg2Rad);
                    var centre=at[Hips];
                    for (int i=0;i<Takes.Bones;i++)
                    {
                        turn[i]=Turn.Mul(by,turn[i]);
                        at[i]=centre+drift+Turn.Rot(by,at[i]-centre);
                    }
                }
                else if (h.FromProne) Collapse(h);
                else if (h.Progress<1 && h.Shock>0)
                {
                    // The hit takes his weight before the stride in the fall
                    // has finished. The boots are still where they were planted.
                    float slip=Mathf.Clamp01((at[Hips].y-root.y)/stature-.24f);
                    RaiseTrunk(-slip*stature*h.Shock*(h.FatalHead ? .19f : .12f));
                    Lean(Spine,Turn.Exp(Vector3.Cross(Vector3.up,h.Away)*(.19f*h.Shock)));
                }

                float effort=h.Brace*h.Contact;
                if (effort>0)
                {
                    var along=Turn.Rot(turn[Chest],Vector3.up);
                    float roll=(.27f+.045f*h.Breath)*effort*h.GuardSide;
                    Lean(Spine,Turn.About(along,roll));
                    var nod=Turn.About(Turn.Rot(turn[Neck],Vector3.right),(.17f+.09f*h.Twitch)*effort);
                    turn[Neck]=Turn.Mul(nod,turn[Neck]);
                    turn[Head]=Turn.Mul(nod,turn[Head]);
                    Join(Head);
                }
                float contact=h.FromProne ? h.Progress : h.Contact;
                float rest=h.Carried ? 0 : contact*Mathf.SmoothStep(0,1,(.49f-(at[Hips].y-root.y)/stature)/.22f);
                SettleBody(f,effort,rest);
                if (effort>0)
                {
                    int hand=h.GuardSide>0 ? Takes.HandL : Takes.HandR;
                    int brace=hand==Takes.HandL ? Takes.HandR : Takes.HandL;
                    if (h.Knocked) brace=Takes.HandL;
                    else ReachPalm(hand,Injury(f,hand),effort,guarding:true);
                    var palm=at[brace-2]+Turn.Rot(turn[Chest],new Vector3(brace==Takes.HandL ? .12f : -.12f,.21f,0))*stature;
                    palm.y=Under(palm)+.055f*stature;
                    ReachPalm(brace,palm,effort);
                }
                ClearLimbs(f.Fall,rest,effort);
                RestWeapon(f);
                if (haul>0 && (!h.Carried || f.Shouldered)) Haul(null);
            }

            // Already on the ground, he loses the supporting elbow. His shoulder
            // follows the blow and the helmet comes down beside the rifle.
            void Collapse(in Reaction h)
            {
                float t=h.Asleep ? 1 : Mathf.SmoothStep(0,1,h.Age/.16f);
                float side=h.GuardSide;
                float roll=side*((.46f+.5f*Own(84))*t+.22f*h.Shock);
                var axis=Turn.Rot(turn[Chest],Vector3.up);
                var bend=Turn.About(Vector3.up,side*(.15f+.27f*Own(85))*t);
                Lean(Spine,Turn.Mul(bend,Turn.About(axis,roll)));
                Shift(h.Away*((.075f*h.Shock+.048f*t)*stature));
                var neck=Crown-at[Chest];
                var level=neck;
                level.y=-.04f*stature;
                Lean(Chest,Turn.Blend(Turn.None,Turn.Between(neck.normalized,level.normalized),t));
            }

            Vector3 Injury(Figure f,int hand)
            {
                if (f.Hit.HeadWound)
                    return at[Head]+Turn.Rot(turn[Head],new Vector3(hand==Takes.HandL ? .15f : -.15f,.08f,-.08f))*stature;
                if (f.Hit.Site==Laws.Wound.Arm || f.Hit.Site==Laws.Wound.Leg && down) return HitLimb(f.Hit);
                // The side of the vest stays within reach as he rolls onto his chest.
                float front=ChestDepth(f.Person.Load)+.042f;
                var offset=down ? new Vector3(.2f*f.Hit.GuardSide,-.08f,-front*.55f) :
                    new Vector3(.064f*f.Hit.GuardSide,-.08f,-front);
                return at[Chest]+Turn.Rot(turn[Chest],offset)*stature;
            }

            // The wounded arm is the one the other hand goes to, the wounded leg the one on the side of that hand.
            // The place is on the skin, half-way along, or as near as the limb comes to whoever kneels at `near`.
            Vector3 HitLimb(in Reaction hit,Vector2? near=null)
            {
                bool left=hit.GuardSide>0,leg=hit.Site==Laws.Wound.Leg;
                var (from,to)=leg ? left ? (at[Takes.LegL],at[Takes.ShinL]) : (at[Takes.LegR],at[Takes.ShinR]) :
                    left ? (at[Takes.ArmR],at[Takes.ForearmR]) : (at[Takes.ArmL],at[Takes.ForearmL]);
                float thick=leg ? .085f : .06f;
                var axis=(to-from).normalized;
                // A prone patient presents the back of the limb to the medic.
                var skin=Vector3.ProjectOnPlane(near.HasValue ? Vector3.up : Turn.Rot(turn[Chest],Vector3.back),axis).normalized;
                float along=leg ? .38f : .5f;
                if (near is { } man)
                {
                    var flat=(to-from).Ground();
                    along=Mathf.Clamp(Vector2.Dot(man-from.Ground(),flat)/Mathf.Max(.01f,flat.sqrMagnitude),leg ? .15f : .3f,.65f);
                }
                return Vector3.Lerp(from,to,along)+skin*(thick*stature);
            }

            void RaiseTrunk(float amount)
            {
                for (int i=0;i<Takes.LegL;i++) at[i].y+=amount;
                at[Takes.LegL].y+=amount;
                at[Takes.LegR].y+=amount;
            }

            void SettleBody(Figure f,float effort,float rest=0)
            {
                var fall=f.Fall;
                var ground=fall.Surface;
                float s=stature;
                var seat=at[Hips];
                var low=fall.Inside(seat,.155f*s);
                bool trench=ground.Wall!=Vector3.zero;
                bool pulling=trench && (f.Hit.Carried || haul>0);
                if (!pulling)
                {
                    var head=Crown+(low-seat);
                    low+=fall.Inside(head,SkullRadius*s)-head;
                }
                bool rigid=fall.Base.x>0;
                var bottom=rigid ? fall.Base : new Vector3(.116f,-.086f,fall.Depth-.009f);
                if (trench && !pulling)
                {
                    // Slide the load inside the boards before treating the bank under it as a floor.
                    Fit(fall.Rim);
                    Fit(bottom);
                    low=fall.Inside(low,.155f*s);
                }
                // A soldier already on his belly rolls from his front onto the webbing.
                // Let the changing support lift the pack as the elbow folds.
                float rolled=f.Hit.FromProne ? Mathf.SmoothStep(0,1,f.Hit.Progress) : 1;
                // On his side he lies on the belt pouches, 26 cm from the hip joint on every army's model.
                float girth=Mathf.Max(.145f,.262f*Mathf.Abs(Turn.Rot(turn[Hips],Vector3.right).y));
                float supported=ground.ContactHeight(low,girth*s);
                low.y=Mathf.Lerp(low.y,supported,low.y<supported ? rolled : rest);
                Shift(low-seat);

                var ribs=at[Chest];
                var back=Turn.Rot(turn[Chest],Vector3.forward);
                // The carried stand and barrel have real lower corners. Let the
                // frame lie along the slope instead of balancing on one foot.
                if (rigid && back.y<-.25f)
                {
                    var normal=ground.Normal(ribs,(fall.Rim.y-fall.Base.y)*.5f*s);
                    float flat=Mathf.SmoothStep(0,1,(-back.y-.25f)/.6f)*f.Hit.Contact;
                    Lean(Chest,Turn.Blend(Turn.None,Turn.Between(back,-normal),flat));
                }
                float lift=Mathf.Max(Edge(fall.Rim,fall.Offset),Edge(bottom,fall.Offset));
                float vest=ChestDepth(f.Person.Load);
                lift=Mathf.Max(lift,Edge(new Vector3(.116f,-.074f,-vest)));
                lift=Mathf.Max(lift,Edge(new Vector3(.116f,.105f,-vest)));
                lift=Mathf.Max(lift*rolled,ground.ContactHeight(Crown,SkullRadius*s)-Crown.y);
                lift=Mathf.Max(0,lift)+effort*s*(.044f+.026f*f.Hit.Breath);
                if (lift>0)
                {
                    // Extend the spine before asking the legs to take the rest.
                    var span=ribs-at[Hips];
                    var along=span.normalized;
                    var higher=Vector3.RotateTowards(along,Vector3.up,.45f,0);
                    float room=(higher.y-along.y)*span.magnitude;
                    if (room>.0001f)
                    {
                        var by=Turn.Blend(Turn.None,Turn.Between(along,higher),Mathf.Min(1,lift/room));
                        turn[Hips]=Turn.Mul(by,turn[Hips]);
                        turn[Spine]=Turn.Mul(by,turn[Spine]);
                        Join(Spine); Join(Takes.LegL); Join(Takes.LegR);
                        var moved=ChildAt(Spine,Chest)-ribs;
                        for (int i=Chest;i<Takes.LegL;i++) at[i]+=moved;
                        lift=Mathf.Max(0,lift-moved.y);
                    }
                    if (lift>0) RaiseTrunk(lift);
                }
                // The pack can lift his head clear of the lip. Test the supported pose.
                if (trench)
                {
                    var head=Crown;
                    var shift=fall.Inside(head,SkullRadius*s)-head;
                    if (shift!=Vector3.zero) Shift(shift);
                }

                (Vector3 a,Vector3 b) Corners(Vector3 rim,float offset)
                {
                    var p=at[Chest]+Turn.Rot(turn[Chest],new Vector3(offset,rim.y,rim.z))*s;
                    var side=Turn.Rot(turn[Chest],Vector3.right)*(rim.x*s);
                    return (p+side,p-side);
                }

                void Fit(Vector3 rim)
                {
                    var (a,b)=Corners(rim,fall.Offset);
                    a+=low-seat;
                    low+=ground.Inside(a,0)-a;
                    b+=low-seat;
                    low+=ground.Inside(b,0)-b;
                }

                float Edge(Vector3 rim,float offset=0)
                {
                    var (a,b)=Corners(rim,offset);
                    return Mathf.Max(ground.Floor(a)-a.y,ground.Floor(b)-b.y);
                }
            }

            void RestWeapon(Figure f)
            {
                if (f.Hit.Knocked)
                {
                    gun=Turn.Mul(turn[Takes.HandR],Turn.Inv(hold.RightTurn));
                    gunPlace=at[Takes.HandR]-Turn.Rot(gun,hold.Right)*GunScale;
                }
                else
                {
                    float dt=step;
                    // Roll about the centre of mass. A shot retains the man's momentum,
                    // a wrist curling towards the wound adds no launch velocity.
                    var middle=(Stock+f.Muzzle)*(.42f*GunScale);
                    var centre=gunPlace+Turn.Rot(gun,middle);
                    var normal=f.Fall.Surface.Normal(centre,.36f*stature);
                    var rest=Turn.Mul(Turn.Between(Vector3.up,normal),landing);
                    gun=Turn.Blend(gun,rest,f.Hit.Asleep ? 1 : 1-Mathf.Exp(-14*dt));
                    centre+=fallSpeed*dt+Vector3.down*(4.905f*dt*dt);
                    fallSpeed.y-=9.81f*dt;
                    gunPlace=centre-Turn.Rot(gun,middle);
                }
                SupportWeapon(!f.Hit.Knocked);
            }

            void SupportWeapon(bool dropped,bool slung=false)
            {
                var fall=Owner.Fall;
                var ground=fall.Surface;
                float radius=KitRadius(Owner.ModelRole)*stature;
                var stock=Turn.Rot(gun,Stock)*GunScale;
                var muzzle=Turn.Rot(gun,Owner.Muzzle)*GunScale;
                // On the carrier's shoulders the rifle travels across the trench lip.
                // Support it on the bank instead of pinning it between the boards.
                if (!slung || ground.Wall==Vector3.zero)
                {
                    gunPlace=fall.Inside(gunPlace,radius);
                    gunPlace=fall.Inside(gunPlace+stock,radius)-stock;
                    gunPlace=fall.Inside(gunPlace+muzzle,radius)-muzzle;
                }
                float rise=Mathf.Max(ground.Floor(gunPlace+stock)-stock.y,ground.Floor(gunPlace+muzzle)-muzzle.y);
                if (dropped)
                {
                    float high=Crown.y+SkullRadius*stature-radius-Mathf.Max(stock.y,muzzle.y);
                    gunPlace.y=Mathf.Min(gunPlace.y,high);
                    if (Owner.Hit.Asleep || gunPlace.y<=rise+radius)
                    {
                        gunPlace.y=rise+radius;
                        fallSpeed=default;
                    }
                }
                else gunPlace.y=Mathf.Max(gunPlace.y,rise+radius);
            }

            void ClearLimbs(FallDynamics fall,float rest=0,float effort=0)
            {
                var ground=fall.Surface;
                float s=stature;
                Arm(Takes.ArmL); Arm(Takes.ArmR);
                Boot(Takes.LegL); Boot(Takes.LegR);

                void Arm(int arm)
                {
                    var hand=arm+2;
                    var wrist=at[hand];
                    var goal=fall.Inside(wrist,.07f*s);
                    var tip=Palm(hand)-wrist;
                    float support=Mathf.Max(ground.ContactHeight(goal,.053f*s),ground.Floor(goal+tip)+.045f*s-tip.y);
                    // Rolled over on to his side, he comes to rest with the upper arm along his body.
                    float above=front==default ? 0 : Mathf.Clamp01(.5f+(at[arm].y-at[Chest].y)/(.2f*s))*Mathf.Clamp01(since/calm);
                    float lies=rest*(1-effort)*(1-above);
                    goal.y=Mathf.Lerp(Mathf.Max(goal.y,support),support,lies);
                    if (goal!=wrist || !Exact(arm,at[arm+1])) Reach(arm-1,goal,turn[hand],1,Vector3.up,step);
                    ClearBend(arm,.073f*s);
                    Swing(arm,ref bent[arm==Takes.ArmL ? 0 : 1]);
                }

                void Boot(int hip)
                {
                    var ankle=at[hip+2];
                    var goal=fall.Inside(ankle,Takes.AnkleRadius*s);
                    float support=ground.Sole(turn[hip+3],turn[hip+2],goal,s);
                    goal.y=Mathf.Lerp(Mathf.Max(goal.y,support),support,rest);
                    if (goal!=ankle || !Exact(hip,at[hip+1]))
                    {
                        // A straight knee has no reliable bend direction. Keep the
                        // take's hinge as the foot lands, then clear the ground once.
                        var hinge=Hinge(hip,ankle,goal,out var along);
                        PlaceLeg(hip,goal,Vector3.Cross(hinge,along));
                        Join(hip+3);
                    }
                    ClearBend(hip,.099f*s);
                    Swing(hip,ref bent[hip==Takes.LegL ? 2 : 3]);
                }

                bool Exact(int i,Vector3 joint) =>
                    (joint-at[i]-Turn.Rot(turn[i],Takes.Offsets[i+1])*s).sqrMagnitude<.0000001f;

                // A knee or elbow can still meet a bank after the end is
                // planted. Roll about that contact without changing reach.
                void ClearBend(int i,float radius)
                {
                    var mid=at[i+1];
                    float low=ground.ContactHeight(mid,radius);
                    if (mid.y>=low) return;
                    var axis=(at[i+2]-at[i]).normalized;
                    var radial=Vector3.ProjectOnPlane(mid-at[i],axis);
                    var up=Vector3.ProjectOnPlane(Vector3.up,axis);
                    float range=radial.magnitude*up.magnitude;
                    if (range<.0001f) return;
                    float angle=Mathf.Acos(Mathf.Clamp(radial.y/range,-1,1));
                    float limit=Mathf.Acos(Mathf.Clamp((low-mid.y+radial.y)/range,-1,1));
                    float side=Mathf.Sign(Vector3.Dot(Vector3.Cross(radial,up),axis));
                    Roll(i,axis,side*(angle-limit));
                }

                void Roll(int i,Vector3 axis,float angle)
                {
                    var by=Turn.About(axis,angle);
                    turn[i]=Turn.Mul(by,turn[i]);
                    turn[i+1]=Turn.Mul(by,turn[i+1]);
                    Join(i+1);
                }

                // While his helper rolls him over, an elbow or knee that was lying on one side of its limb goes over the top to
                // the other, no faster than a hand moves, and never through the ground.
                void Swing(int i,ref Vector3 was)
                {
                    if (front==default) { was=default; return; }
                    var axis=(at[i+2]-at[i]).normalized;
                    var now=Vector3.ProjectOnPlane(at[i+1]-at[i],axis);
                    var from=Vector3.ProjectOnPlane(was,axis);
                    if (from.sqrMagnitude>.0001f && now.sqrMagnitude>.0001f)
                    {
                        float left=Mathf.Atan2(Vector3.Dot(Vector3.Cross(from,now),axis),Vector3.Dot(from,now)),arc=WristSpeed*step/now.magnitude,go=left;
                        if (Mathf.Abs(left)>1 && Turn.Rot(Turn.About(axis,.5f*left),from).y<0) go-=2*Mathf.PI*Mathf.Sign(left);
                        if (Mathf.Abs(go)>arc) Roll(i,axis,Mathf.Clamp(go,-arc,arc)-left);
                        now=Vector3.ProjectOnPlane(at[i+1]-at[i],axis);
                    }
                    if (now.sqrMagnitude>.0001f) was=now;
                }
            }
        }
    }
}
