using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Siltline
{
    public sealed partial class FieldView
    {
        readonly Dictionary<string,VehicleLoss> vehicleLosses=new();
        readonly HashSet<string> requestedLosses=new();
        readonly Queue<(string asset,string name,ResourceRequest request)> loadingLosses=new();
        readonly Dictionary<int,(int teams,int ticket)> lossOrders=new();
        IEnumerator<bool> wrecking;

        void LoadLosses(string asset)
        {
            if (!requestedLosses.Add(asset)) return;
            void Load(string name) => loadingLosses.Enqueue((asset,name,Resources.LoadAsync<TextAsset>("Field/Models/"+name)));
            Load(asset+"Stopped");
            Load(asset+"Wreck");
            if (VehicleModel.For(asset).LooseTurret) Load(asset+"Burnt");
        }

        // Only prefetch art. Ownership, visibility and the actual loss stay with the observation.
        void PrepareLosses()
        {
            for (int side=0;side<game.Armies.Count;side++)
            {
                var army=game.Armies[side];
                var teams=game.Sections(army.Side);
                lossOrders.TryGetValue(army.Side,out var previous);
                if (previous.teams==teams.Count && previous.ticket==army.LastTicket) continue;
                for (int i=previous.teams;i<teams.Count;i++)
                    if (teams[i].Vehicle is VehicleSpec spec) LoadLosses(spec.Model);
                if (previous.ticket!=army.LastTicket)
                    foreach (var job in army.Queue)
                        if (!job.Fleet && !job.Stats.Human) LoadLosses(job.Stats.ModelFor(army.Faction));
                lossOrders[army.Side]=(teams.Count,army.LastTicket);
            }
            PumpLosses();
        }

        // Never wait on a disk read or a worker at impact. While the battle is seen, preparing wrecks may take a millisecond
        // of a picture; behind the loading screen a whole step of it.
        void PumpLosses(float milliseconds=1)
        {
            long from=Stopwatch.GetTimestamp(), room=(long)(milliseconds*Stopwatch.Frequency/1000);
            wrecking??=Wrecking().GetEnumerator();
            do
                // A wreck that cannot be read says so. The next one goes on, and so does a battle that is loading.
                try { if (!wrecking.MoveNext()) { wrecking=null; return; } }
                catch (InvalidDataException error) { UnityEngine.Debug.LogException(error); wrecking=null; return; }
            while (wrecking.Current && Stopwatch.GetTimestamp()-from<room);
        }

        // Yields true where more can be done at once, false where it waits.
        IEnumerable<bool> Wrecking()
        {
            // The losses of one vehicle come one after another and share what is read off its chassis.
            string read=null;
            VehicleLoss.Chassis chassis=null;
            while (loadingLosses.Count>0)
            {
                if (!loadingLosses.Peek().request.isDone) { yield return false; continue; }
                var (asset,name,request)=loadingLosses.Dequeue();
                var data=(TextAsset)request.asset;
                if (!data) throw new InvalidDataException("Missing wreck "+name);
                if (read!=asset)
                {
                    (read,chassis)=(asset,new VehicleLoss.Chassis(Prefab(asset).transform));
                    foreach (var _ in chassis.Read()) yield return true;
                }
                var (from,bytes)=(chassis,data.bytes);
                yield return true;
#if UNITY_WEBGL && !UNITY_EDITOR
                var work=Task.FromResult(new VehicleLoss(from,name,bytes));
#else
                var work=Task.Run(() => new VehicleLoss(from,name,bytes));
#endif
                while (!work.IsCompleted) yield return false;
                var loss=work.GetAwaiter().GetResult();
                bool whole=false;
                try
                {
                    foreach (var _ in loss.Upload()) yield return true;
                    vehicleLosses.Add(loss.Hull.name,loss);
                    whole=true;
                }
                finally { if (!whole) loss.Dispose(); }
            }
        }

        // Art/wrecks.py stores displacements, heat and torn edges. Positions,
        // UVs and topology come from the unposed chassis, including the two
        // skinned runs. All losses of one kind share a single static result.
        internal sealed class VehicleLoss
        {
            public Mesh Hull { get; private set; }
            public Mesh RunningGear { get; private set; }
            // The load with its bows and canvas, as far as the fire left any. Null where there is none.
            public Mesh Cargo { get; private set; }
            // Metres the hull comes down onto its axles once its running gear is gone.
            public readonly float AxleDrop;
            // The same aircraft after it fell on its belly: gear folded, blades snapped. Null for everything on the ground.
            public Mesh Fallen { get; private set; }
            // Blades snapped in two, on an aircraft that lies on its belly and on one that rolled onto its side. The hub may be
            // bent, so each hinge has its place in the wreck.
            public readonly Snapped Flat, Rolled;
            public readonly List<Pose> Hinges=new();
            public Mesh Turret { get; private set; }
            List<(Surface surface,Action<Mesh> into)> bare=new();
            public readonly List<(Mesh mesh,Pose origin,bool fire)> Mounted=new();
            public readonly Pose First, Second;
            public readonly Vector3 Ring, Hatch, Vent;
            // Every lid, door and tailgate that stands open or lies on the ground beside the remains.
            public readonly List<Lid> Lids=new();
            // Metres the hull comes down as its tyres burn off the rims.
            public readonly float Drop;
            // What a thrown turret can land on: the point of its body that sticks out furthest each way. The gun reaches
            // past the hull, where there is no deck to strike.
            public readonly Vector3[] Corners;

            // A blade pointing forward: the end that stays, about its hinge, and the one that flies off, about its own middle.
            internal sealed class Snapped
            {
                public Mesh Stub { get; private set; }
                public Mesh Blade { get; private set; }
                public readonly float Arm, Length;
                readonly Surface stub, blade;

                public Snapped(Surface stub,Surface blade,float arm,float length) =>
                    (this.stub,this.blade,Arm,Length)=(stub,blade,arm,length);

                internal IEnumerable<(Surface,Action<Mesh>)> Surfaces()
                {
                    yield return (stub,mesh => Stub=mesh);
                    yield return (blade,mesh => Blade=mesh);
                }
            }

            // A lid as it was with the vehicle whole and as it is on the remains. Its mesh lies as the remains have it.
            internal sealed class Lid
            {
                const float Slack=.02f, Flown=.6f; // metres; a leaf no point of which stayed nearer than that has come off
                readonly Surface surface;
                public Mesh Mesh { get; private set; }
                // The joint that carries it, or null on the hull, its own name, and the middle of its opening.
                public readonly string On, Joint;
                public readonly Vector3 Mouth, Sill;
                public readonly bool Torn;
                public bool Moves { get; }
                // Over the squad's room, whose roof burns away with it.
                public bool Bay => Joint.Contains("TroopHatch") || Joint.Contains("DeckHatch") || Joint.Contains("RoofDoor");
                readonly Vector3 pin, shift;
                readonly Quaternion turn;
                // A man gets out through it, and not up through the roof but sideways.
                public bool Manway => !Bay && (Joint.Contains("Hatch") || Door);
                public bool Door => Joint.Contains("Door");
                // Seconds in the air with this much speed upwards, by eye.
                readonly float flight;
                const float Tossed=3.4f;

                public Lid(Surface surface,List<Vector3> shut,string on,string joint)
                {
                    (this.surface,On,Joint)=(surface,on,joint);
                    var open=surface.Positions;
                    Vector3 from=default, to=default, low=shut[0], high=low;
                    float near=float.PositiveInfinity, far=0;
                    for (int i=0;i<shut.Count;i++)
                    {
                        from+=shut[i];
                        to+=open[i];
                        low=Vector3.Min(low,shut[i]);
                        high=Vector3.Max(high,shut[i]);
                        float way=(open[i]-shut[i]).sqrMagnitude;
                        far=Mathf.Max(far,way);
                        if (way<near) { near=way; pin=shut[i]; }
                    }
                    from/=shut.Count;
                    to/=shut.Count;
                    Mouth=(low+high)/2;
                    Sill=new(Mouth.x,low.y,Mouth.z);
                    Moves=far>Slack*Slack;
                    turn=Fit(shut,open,from,to);
                    Torn=near>Flown*Flown && Quaternion.Angle(turn,Quaternion.identity)>30;
                    // What stays on turns about the point that moved least, its hinge. What flies turns about its middle.
                    if (Torn) pin=from;
                    shift=to+turn*(pin-from)-pin;
                    flight=(Tossed+Mathf.Sqrt(Mathf.Max(0,Tossed*Tossed-2*Shell.Gravity*shift.y)))/Shell.Gravity;
                }

                // The turn that brings one set of points nearest to the other (Müller and others, 2016). Bent fittings only pull
                // at it a little.
                static Quaternion Fit(List<Vector3> shut,List<Vector3> open,Vector3 from,Vector3 to)
                {
                    Vector3 x=default, y=default, z=default;
                    for (int i=0;i<shut.Count;i++)
                    {
                        var a=shut[i]-from;
                        var b=open[i]-to;
                        x+=a.x*b;
                        y+=a.y*b;
                        z+=a.z*b;
                    }
                    var turn=Quaternion.identity;
                    for (int n=0;n<64;n++)
                    {
                        Vector3 right=turn*Vector3.right, up=turn*Vector3.up, ahead=turn*Vector3.forward;
                        var over=(Vector3.Cross(right,x)+Vector3.Cross(up,y)+Vector3.Cross(ahead,z))/
                            (Mathf.Abs(Vector3.Dot(right,x)+Vector3.Dot(up,y)+Vector3.Dot(ahead,z))+1e-6f);
                        float angle=over.magnitude;
                        if (angle<1e-5f) break;
                        turn=(Quaternion.AngleAxis(angle*Mathf.Rad2Deg,over/angle)*turn).normalized;
                    }
                    return turn;
                }

                // Seconds from the latch to the stop: thrown open by what burns inside, or pushed up by a man.
                public float Takes(bool blown) => Torn ? flight : blown ? .22f : .75f;

                // Where its mesh belongs so far on its way, from 0, shut, to 1.
                public Pose At(float way)
                {
                    var swung=Quaternion.SlerpUnclamped(Quaternion.identity,turn,way);
                    var place=pin+shift*way;
                    if (Torn) place.y+=.5f*Shell.Gravity*flight*flight*way*(1-way);
                    var back=swung*Quaternion.Inverse(turn);
                    return new(place-back*(pin+shift),back);
                }

                internal (Surface,Action<Mesh>) Surface => (surface,mesh => Mesh=mesh);
            }

            // Unity objects may only be read on the main thread. The worker
            // gets plain vertex arrays and the original rigid shoe assignments.
            internal sealed class Part
            {
                public string Name;
                public Vector3[] Vertices;
                public Vector2[] UV;
                public int[] Indices;
                public Matrix4x4 Local;
                public bool Fitting;
                public string[] Bones;
                public int[] Hangs; // The bone of each corner
                public MeshCopy Copy;
                // On the ground only. The doors of a wreck that fell out of the sky keep their place in it.
                public bool Leaf => Name.Contains("Hatch") || Name.Contains("Door") || Name.EndsWith("_Gate",StringComparison.Ordinal) ||
                    Name.EndsWith("_Slider",StringComparison.Ordinal);
                public bool MainBlade => Name.Contains("Blade") && char.IsDigit(Name[^1]);
            }

            // The whole vehicle as all its losses start from it.
            internal sealed class Chassis
            {
                public readonly List<Part> Parts=new();
                public readonly float Belly, Half;
                public readonly Vector3 Mast;
                readonly Transform source;

                public Chassis(Transform source)
                {
                    this.source=source;
                    var hub=source.Find(source.name+"_Rotor");
                    if (!hub) return;
                    Vector3 Corner(string end) => source.Find(source.name+"_HitHull"+end).localPosition;
                    Vector3 low=Corner("Min"), high=Corner("Max");
                    Belly=Mathf.Min(low.y,high.y);
                    Half=.5f*Mathf.Abs(high.x-low.x);
                    Mast=hub.localPosition;
                }

                // A joint at a time.
                public IEnumerable<bool> Read()
                {
                    foreach (Transform joint in source)
                    {
                        if (joint.name.EndsWith("_LOD1",StringComparison.Ordinal)) continue;
                        // Import separates the moving fittings from a single baked
                        // surface. Their wreck edits still belong to that surface.
                        foreach (Transform child in joint)
                            if (child.name is "WhipL" or "WhipR" or "Hoist") Collect(child,true);
                        Collect(joint,false);
                        yield return true;
                    }
                    foreach (var part in Parts)
                        for (int ask=1;part.Copy!=null;ask++)
                        {
                            while (!part.Copy.Done) yield return false;
                            bool whole=part.Copy.Whole;
                            yield return true;
                            if (whole || ask==3) break;
                            part.Copy=part.Copy.Again();
                        }
                }

                // For the worker, once for all the losses of this vehicle.
                public void Unpack()
                {
                    foreach (var part in Parts)
                    {
                        if (part.Copy==null) continue;
                        (part.Vertices,part.UV,part.Indices)=(part.Copy.Vertices(),part.Copy.UV(),part.Copy.Triangles());
                        if (part.Bones!=null) part.Hangs=part.Copy.Bones();
                        part.Copy=null;
                    }
                }

                void Collect(Transform joint,bool fitting)
                {
                    var part=new Part { Name=fitting ? joint.parent.name : joint.name, Fitting=fitting };
                    Mesh mesh;
                    if (joint.TryGetComponent(out SkinnedMeshRenderer track))
                    {
                        mesh=track.sharedMesh;
                        part.Local=Matrix4x4.identity;
                        part.Bones=Array.ConvertAll(track.bones,bone=>bone.name);
                    }
                    else
                    {
                        if (!joint.TryGetComponent(out MeshFilter filter)) return;
                        mesh=filter.sharedMesh;
                        part.Local=source.worldToLocalMatrix*joint.localToWorldMatrix;
                    }
                    Parts.Add(part);
                    if (!mesh.isReadable) { part.Copy=new MeshCopy(mesh); return; }
                    if (part.Bones!=null) part.Hangs=Array.ConvertAll(mesh.boneWeights,weight=>weight.boneIndex0);
                    part.Vertices=mesh.vertices;
                    part.UV=mesh.uv;
                    part.Indices=mesh.triangles;
                }
            }

            internal VehicleLoss(Chassis chassis,string name,byte[] bytes)
            {
                chassis.Unpack();
                var (source,belly,half,mast)=(chassis.Parts,chassis.Belly,chassis.Half,chassis.Mast);
                using var stream=new DeflateStream(new MemoryStream(bytes,false),CompressionMode.Decompress);
                using var buffer=new MemoryStream();
                stream.CopyTo(buffer);
                buffer.Position=0;
                using var input=new BinaryReader(buffer);
                var pending=new List<(Surface surface,Pose origin,bool fire)>();
                int kind=input.ReadByte();
                if ((kind&8)!=0) Drop=input.ReadSingle();
                kind&=7;
                Vector3 Point() => new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                Pose ReadPose() => new(Point(),Quaternion.LookRotation(Point(),Point()));
                var ring=Point();
                var hatch=Point();
                var vent=Point();
                if (kind!=0) (Ring,Hatch,Vent)=(ring,hatch,vent);
                if (kind==2) (First,Second)=(ReadPose(),ReadPose());
                // Keep the wheel, roller and track joints together. The rest of the hull stays the same size.
                var gear=belly==0 ? new Surface(name+"_Gear") : null;
                var cargo=belly==0 ? new Surface(name+"_Cargo") : null;
                var hull=Restore(source,name,input,Pose.identity,kind!=0,belly>0 ? null : Lids,gear:gear,cargo:cargo);
                bare.Add((hull,mesh => Hull=mesh));
                if (gear!=null && gear.Indices.Count>0)
                {
                    bare.Add((gear,mesh => RunningGear=mesh));
                    AxleDrop=Mathf.Max(0,hull.Footing());
                }
                if (cargo!=null && cargo.Indices.Count>0) bare.Add((cargo,mesh => Cargo=mesh));
                if (belly>0)
                {
                    bare.Add((hull.Collapse(belly),mesh => Fallen=mesh));
                    var blades=source.FindAll(p => p.MainBlade);
                    foreach (var part in blades)
                    {
                        Vector3 pin=part.Local.GetColumn(3);
                        Hinges.Add(new Pose(pin+hull.HubShift,Quaternion.LookRotation((pin-mast).Ground().World(0))));
                    }
                    Flat=Snap(blades[0],Hinges[0].rotation,0,kind!=0);
                    // On its side the hub is half a hull's width off the ground, and what is longer strikes it.
                    Vector3 grip=blades[0].Local.GetColumn(3);
                    Rolled=Snap(blades[0],Hinges[0].rotation,Mathf.Max(.2f,half-(grip-mast).Ground().magnitude),kind!=0);
                    bare.AddRange(Flat.Surfaces());
                    bare.AddRange(Rolled.Surfaces());
                }
                if (kind==2)
                {
                    var turret=Restore(source,name+"_Turret",input,First,true);
                    Corners=Outermost(turret.Positions);
                    bare.Add((turret,mesh => Turret=mesh));
                }
                if (kind>2) throw new InvalidDataException(name);
                while (buffer.Position<buffer.Length)
                {
                    string joint=input.ReadString();
                    bool fire=input.ReadBoolean();
                    var origin=ReadPose();
                    pending.Add((Restore(source,joint,input,origin,kind!=0,belly>0 ? null : Lids,joint),origin,fire));
                }
                if (pending.Exists(p=>p.surface.Name=="Stand"))
                {
                    gun=new();
                    int count=0;
                    foreach (var (part,_,_) in pending)
                    {
                        // Treat the sheet metal as equally thick. Area weights
                        // keep the many small faces on fittings from biasing the pivot.
                        Vector3 sum=default;
                        float area=0;
                        var p=part.Positions;
                        var ids=part.Indices;
                        for (int i=0;i<ids.Count;i+=3)
                        {
                            var a=p[ids[i]];
                            var b=p[ids[i+1]];
                            var c=p[ids[i+2]];
                            float weight=Vector3.Cross(b-a,c-a).magnitude;
                            area+=weight;
                            sum+=(a+b+c)*weight;
                        }
                        if (area<=0) throw new InvalidDataException(part.Name);
                        gun.Add((part.Name,p,sum/(3*area),area));
                        count+=p.Count;
                    }
                    contacts=new Vector3[count];
                }
                foreach (var lid in Lids) bare.Add(lid.Surface);
                foreach (var (surface,origin,fire) in pending) bare.Add((surface,mesh => Mounted.Add((mesh,origin,fire))));
                foreach (var (surface,_) in bare) surface.LayOut();
            }

            static Vector3[] Outermost(List<Vector3> points)
            {
                const float Body=2.2f; // metres from the middle of its ring
                var found=new HashSet<Vector3>();
                for (int n=0;n<27;n++)
                {
                    var way=new Vector3(n%3-1,n/3%3-1,n/9-1).normalized;
                    if (way==Vector3.zero) continue;
                    var best=Vector3.zero;
                    foreach (var point in points)
                        if (point.Ground().sqrMagnitude<Body*Body && Vector3.Dot(point-best,way)>0) best=point;
                    found.Add(best);
                }
                return new List<Vector3>(found).ToArray();
            }

            readonly List<(string name,List<Vector3> points,Vector3 centre,float area)> gun;
            readonly Vector3[] contacts;

            public (Vector3 centre,Pose rest) GunPose(Transform wreck)
            {
                var down=new Vector3(0,-.6f,.8f);
                Vector3 centre=default,foot=default;
                float area=0;
                int count=0;
                foreach (var part in gun)
                {
                    var t=wreck.Find(Hull.name+"_"+part.name);
                    t.GetLocalPositionAndRotation(out var at,out var turn);
                    area+=part.area;
                    centre+=part.area*(at+turn*part.centre);
                    foreach (var point in part.points)
                    {
                        var p=contacts[count++]=at+turn*point;
                        if (part.name=="Stand" && Vector3.Dot(p-foot,down)>0) foot=p;
                    }
                }
                centre/=area;
                var b=new Vector3(Mathf.Abs(foot.x),foot.y,foot.z);
                var a=new Vector3(-b.x,b.y,b.z);
                var rest=Settle(contacts,centre,a,b,down);
#if UNITY_EDITOR
                float bottom=float.PositiveInfinity;
                foreach (var point in contacts)
                    bottom=Mathf.Min(bottom,(rest.rotation*(point-centre)).y+rest.position.y);
                if (Mathf.Abs(bottom)>.001f) throw new InvalidDataException(Hull.name+" loose gun clearance "+bottom);
#endif
                return (centre,rest);
            }

            // Tip about the two rear feet. Roll over each supporting edge until
            // the centre projects inside the triangle, whatever the gun bearing.
            static Pose Settle(Vector3[] points,Vector3 centre,Vector3 a,Vector3 b,Vector3 down)
            {
                for (int i=0;i<32;i++)
                {
                    var edge=(b-a).normalized;
                    var across=Vector3.Cross(down,edge);
                    float best=float.NegativeInfinity;
                    Vector3 c=default;
                    foreach (var p in points)
                    {
                        var r=p-a;
                        float x=Vector3.Dot(r,across), y=-Vector3.Dot(r,down);
                        if (Mathf.Abs(x)+Mathf.Abs(y)<.000001f) continue;
                        float slope=x/Mathf.Max(y,.0000001f);
                        if (slope>best) { best=slope; c=p; }
                    }
                    var normal=Vector3.Cross(edge,c-a).normalized;
                    if (normal==Vector3.zero) break;
                    down=normal;
                    float left=Vector3.Dot(down,Vector3.Cross((c-a).normalized,centre-a));
                    float right=Vector3.Dot(down,Vector3.Cross((b-c).normalized,centre-c));
                    if (Mathf.Max(left,right)<.00001f) break;
                    if (left>right) b=c;
                    else a=c;
                }
                float height=Vector3.Dot(a-centre,down);
                return new Pose(Vector3.up*height,Quaternion.FromToRotation(down,Vector3.down));
            }

            // Bare metal bends as Unity itself rounds a mesh, and only the main thread may ask it. A big wreck took 40 ms of one
            // picture. Now a share of it comes to a step, and the rest was laid out by the worker.
            public IEnumerable<bool> Upload()
            {
                var bench=new Mesh { name="Wreck bench",hideFlags=HideFlags.HideAndDontSave };
                try
                {
                    foreach (var (surface,into) in bare)
                    {
                        foreach (var share in surface.Shares)
                        {
                            surface.Round(share,bench);
                            yield return true;
                        }
                        into(surface.Upload());
                        yield return true;
                    }
                }
                finally { Discard(bench); }
                bare=null;
            }

            static void Discard(Mesh mesh)
            {
                if (!mesh) return;
                if (Application.isPlaying) Object.Destroy(mesh);
                else Object.DestroyImmediate(mesh);
            }

            public void Dispose()
            {
                Discard(Hull);
                Discard(RunningGear);
                Discard(Cargo);
                Discard(Turret);
                Discard(Fallen);
                foreach (var snapped in new[]{Flat,Rolled})
                    if (snapped!=null) { Discard(snapped.Stub); Discard(snapped.Blade); }
                foreach (var part in Mounted) Discard(part.mesh);
                foreach (var lid in Lids) Discard(lid.Mesh);
            }

            const int Scale=4096;
            static Vector3Int Key(BinaryReader input,bool wide=false) => wide
                ? new(input.ReadInt32(),input.ReadInt32(),input.ReadInt32())
                : new(input.ReadInt16(),input.ReadInt16(),input.ReadInt16());
            static Vector3 Position(Vector3Int k) => (Vector3)k/Scale;
            // The file leaves out points that lie still and take no soot from the hit. On a hull that burns the shader sends
            // soot over those too, and knows them by their colour. On one that only stopped they have none.
            static Color32 Untouched(bool burns) => burns ? Ash(10,0) : default;
            // Tyres and flaps have this tone. The shader shrinks them from their whole shape as the fire goes on.
            const byte Rubber=1;
            static Color32 Ash(byte light,byte alpha) => new(light,(byte)(light*.94f),(byte)(light*.88f),alpha);

            sealed class Casting
            {
                readonly Dictionary<Vector3Int,(Vector3Int to,Color32 ash)> edits;
                readonly bool subset,wide;
                public Casting(BinaryReader input)
                {
                    int n=input.ReadInt32();
                    // Only castings beyond ±8 m need 32-bit coordinates.
                    wide=n==int.MinValue;
                    if (wide) n=input.ReadInt32();
                    if (n==0) return;
                    // A negative count lists only the vertices of a detached subset.
                    if (n<0) { subset=true; n=-n; }
                    edits=new(n);
                    var keys=new Vector3Int[n];
                    for (int i=0;i<n;i++) keys[i]=Key(input,wide);
                    var tones=input.ReadBytes(2*n);
                    var moved=input.ReadBytes(n);
                    for (int i=0;i<n;i++)
                        edits[keys[i]]=(moved[i]!=0 ? Key(input,wide) : keys[i],Ash(tones[2*i],tones[2*i+1]));
                }

                public bool Apply(ref Vector3 p,ref Color32 ash)
                {
                    if (edits==null) return true;
                    var scaled=p*Scale;
                    var key=Vector3Int.RoundToInt(scaled);
                    // A conversion through FBX can just cross a half-step on a seam.
                    if (!edits.TryGetValue(key,out var change))
                    {
                        var epsilon=Vector3.one*.015f;
                        var min=Vector3Int.RoundToInt(scaled-epsilon);
                        var max=Vector3Int.RoundToInt(scaled+epsilon);
                        if (min==max) return !subset;
                        for (int x=min.x;x<=max.x;x++)
                        for (int y=min.y;y<=max.y;y++)
                        for (int z=min.z;z<=max.z;z++)
                        {
                            key=new Vector3Int(x,y,z);
                            if (edits.TryGetValue(key,out change)) goto found;
                        }
                        return !subset;
                    }
                    found:
                    if (change.to.x==(wide ? int.MinValue : short.MinValue)) return false;
                    if (change.to!=key) p=Position(change.to);
                    ash=change.ash;
                    return true;
                }
            }

            // What hangs on a joint is kept about it, so a lid shuts where that joint had it.
            static Surface Restore(List<Part> source,string name,BinaryReader input,Pose landing,bool burns,List<Lid> lids=null,string on=null,Surface gear=null,Surface cargo=null)
            {
                int count=input.ReadInt32();
                float plane=input.ReadSingle();
                var parts=new Dictionary<string,Casting>(count);
                for (int i=0;i<count;i++) parts.Add(input.ReadString(),new Casting(input));
                var whole=new Surface(name);
                var into=whole;
                var blades=whole.Blades;
                // The joints of a whole model stand square to it.
                var mount=on==null ? null : source.Find(part => part.Name.EndsWith("_"+on,StringComparison.Ordinal));
                Vector3 seat=mount==null ? default : mount.Local.GetColumn(3);
                if (on!=null && mount==null) lids=null;
                var inverse=Quaternion.Inverse(landing.rotation);
                void Emit(Vector3 p,Vector2 texel,Color32 ash,Vector3 lost=default)
                {
                    into.Positions.Add(inverse*(p-landing.position));
                    into.Melt.Add(inverse*lost);
                    into.UV.Add(texel);
                    into.Paint.Add(ash);
                }

                Casting Read(string joint) => parts.Remove(joint,out var piece) ? piece : null;
                foreach (var joint in source)
                {
                    var links=joint.Bones==null ? null : Array.ConvertAll(joint.Bones,Read);
                    var piece=joint.Fitting ? parts.GetValueOrDefault(joint.Name) : links==null ? Read(joint.Name) : null;
                    // A mounted surface has no shoes. Skip the two whole tracks.
                    if (links==null ? piece==null : !Array.Exists(links,link=>link!=null)) continue;
                    var vertices=joint.Vertices;
                    var local=joint.Local;
                    bool open=name.EndsWith("_Turret",StringComparison.Ordinal) && joint.Name.EndsWith("_Turret",StringComparison.Ordinal);
                    var map=new int[vertices.Length];
                    int kept=0;
                    var shut=lids!=null && links==null && !joint.Fitting && joint.Leaf ? new List<Vector3>() : null;
                    into=shut!=null ? new Surface(joint.Name) : gear!=null && (joint.Bones!=null ||
                        joint.Name.Contains("_Wheel") || joint.Name.Contains("_Roll")) ? gear :
                        cargo!=null && (joint.Name.Contains("_Freight") || joint.Name.Contains("_Canopy") || joint.Name.Contains("_Bow_Detail")) ? cargo : whole;
                    var indices=into.Indices;
                    Vector3 shift=default;
                    for (int i=0;i<vertices.Length;i++)
                    {
                        var patch=links==null ? piece : links[joint.Hangs[i]];
                        var point=local.MultiplyPoint3x4(vertices[i]);
                        var ash=Untouched(burns);
                        var home=point;
                        map[i]=-1;
                        if (patch==null || !patch.Apply(ref point,ref ash)) continue;
                        map[i]=into.Positions.Count;
                        shut?.Add(home-seat);
                        ++kept;
                        shift+=point-home;
                        bool rubber=burns && ash.r==Rubber;
                        into.Melts|=rubber;
                        Emit(point,joint.UV[i],ash,rubber ? home-point : default);
                    }
                    if (joint.Name.EndsWith("_Rotor",StringComparison.Ordinal) && kept>0) whole.HubShift=shift/kept;
                    var triangles=joint.Indices;
                    int first=indices.Count;
                    bool OnRing(int i) => Mathf.Abs(vertices[triangles[i]].y-plane)<.001f;
                    for (int i=0;i<triangles.Length;i+=3)
                    {
                        int a=map[triangles[i]], b=map[triangles[i+1]], c=map[triangles[i+2]];
                        if (a<0 || b<0 || c<0) continue;
                        if (open && OnRing(i) && OnRing(i+1) && OnRing(i+2)) continue;
                        indices.Add(a);
                        indices.Add(b);
                        indices.Add(c);
                    }
                    if (joint.MainBlade) blades.Add((first,indices.Count-first));
                    if (shut==null) continue;
                    var leaf=into;
                    into=whole;
                    if (leaf.Indices.Count==0) continue;
                    var lid=new Lid(leaf,shut,on,joint.Name);
                    if (lid.Moves) lids.Add(lid);
                    else whole.Join(leaf);
                }
                if (parts.Count!=0)
                    throw new InvalidDataException(name+" missing parts: "+string.Join(", ",parts.Keys));
                into=whole;
                // Bare metal faces have no paint islands. Reverse their winding
                // across the FBX handedness change, as for the original surfaces.
                int faces=input.ReadInt32();
                for (int face=0;face<faces;face++)
                {
                    int n=input.ReadByte(), first=whole.Positions.Count;
                    // The black behind an open hatch is as dark as rubber, but it doesn't burn away.
                    var tone=Ash((byte)Mathf.Max(input.ReadByte(),Rubber+1),255);
                    for (int i=0;i<n;i++)
                    {
                        Emit(Position(Key(input)),new Vector2(.5f,.5f),tone);
                        if (i<2) continue;
                        whole.Indices.Add(first);
                        whole.Indices.Add(first+i);
                        whole.Indices.Add(first+i-1);
                    }
                }
                return whole;
            }

            // At the given distance from its hinge, or with none where its own inertia bends it most.
            static Snapped Snap(Part blade,Quaternion along,float broken,bool burns)
            {
                var turn=Quaternion.Inverse(along);
                var points=Array.ConvertAll(blade.Vertices,p => turn*blade.Local.MultiplyVector(p));
                float tip=0;
                foreach (var p in points) tip=Mathf.Max(tip,p.z);
                if (broken==0) broken=tip*Laws.BladeBreak;
                float middle=.5f*(tip+broken);
                Surface Piece(string name,float origin)
                {
                    var piece=new Surface(name);
                    var index=new Dictionary<int,int>();
                    int Add(Vector3 p,Vector2 uv)
                    {
                        piece.Positions.Add(p-origin*Vector3.forward);
                        piece.UV.Add(uv);
                        piece.Paint.Add(Untouched(burns));
                        return piece.Positions.Count-1;
                    }
                    bool Mine(int i) => points[i].z<=broken==(origin<broken);
                    var corners=new List<int>(4);
                    for (int i=0;i<blade.Indices.Length;i+=3)
                    {
                        corners.Clear();
                        for (int k=0;k<3;k++)
                        {
                            int a=blade.Indices[i+k], b=blade.Indices[i+(k+1)%3];
                            if (Mine(a))
                            {
                                if (!index.TryGetValue(a,out int at)) index[a]=at=Add(points[a],blade.UV[a]);
                                corners.Add(at);
                            }
                            if (Mine(a)==Mine(b)) continue;
                            float share=(broken-points[a].z)/(points[b].z-points[a].z);
                            corners.Add(Add(Vector3.Lerp(points[a],points[b],share),Vector2.Lerp(blade.UV[a],blade.UV[b],share)));
                        }
                        for (int k=2;k<corners.Count;k++)
                        {
                            piece.Indices.Add(corners[0]);
                            piece.Indices.Add(corners[k-1]);
                            piece.Indices.Add(corners[k]);
                        }
                    }
                    return piece;
                }
                return new(Piece("BladeStub",0),Piece("BladeEnd",middle),middle,tip-broken);
            }

            internal sealed class Surface
            {
                public readonly string Name;
                public List<Vector3> Positions=new();
                public List<Vector2> UV=new();
                public List<Color32> Paint=new();
                // How far each point shrinks as its rubber burns. Only read if any does.
                public readonly List<Vector3> Melt=new();
                public bool Melts;
                public List<int> Indices=new();
                public readonly List<(int first,int count)> Blades=new(); // Which of the indices are main blades.
                public Vector3 HubShift; // How far the rotor head has sunk into a bent roof.

                public Surface(string name) => Name=name;

                public void Join(Surface other)
                {
                    int first=Positions.Count;
                    Positions.AddRange(other.Positions);
                    UV.AddRange(other.UV);
                    Paint.AddRange(other.Paint);
                    Melt.AddRange(other.Melt);
                    Melts|=other.Melts;
                    foreach (int i in other.Indices) Indices.Add(first+i);
                }

                // How high above the ground the lowest points stand that can carry it level: they have to surround its middle. A torn
                // edge that hangs lower at one end carries nothing.
                public float Footing()
                {
                    const float Beside=.1f; // metres off the middle, half of what an axle's housing is wide
                    const int Ways=16;
                    Vector3 low=Positions[Indices[0]], high=low;
                    foreach (int i in Indices) (low,high)=(Vector3.Min(low,Positions[i]),Vector3.Max(high,Positions[i]));
                    var middle=(low+high)*.5f;
                    float height=low.y;
                    for (int way=0;way<Ways;way++)
                    {
                        float turn=way*2*Mathf.PI/Ways, x=Mathf.Cos(turn), z=Mathf.Sin(turn), least=high.y;
                        foreach (int i in Indices)
                        {
                            var p=Positions[i];
                            if (p.y<least && (p.x-middle.x)*x+(p.z-middle.z)*z>Beside) least=p.y;
                        }
                        height=Mathf.Max(height,least);
                    }
                    return height;
                }

                // Whatever stood below the belly folds outwards about it, a leg in the middle folds aft, and loose parts
                // that lay on the ground come up with it. The whole blades go: their snapped ends are parts of their own.
                public Surface Collapse(float belly)
                {
                    const float middle=.4f;
                    var (sin,cos)=(Mathf.Sin(84*Mathf.Deg2Rad),Mathf.Cos(84*Mathf.Deg2Rad));
                    var points=new List<Vector3>(Positions);
                    for (int i=0;i<points.Count;i++)
                    {
                        var p=points[i];
                        float deep=belly-p.y;
                        if (deep<=0) continue;
                        p.y=belly-deep*cos;
                        if (Mathf.Abs(p.x)<middle) p.z+=deep*sin;
                        else p.x+=Mathf.Sign(p.x)*deep*sin;
                        points[i]=p;
                    }
                    var left=new List<int>(Indices);
                    for (int i=Blades.Count-1;i>=0;i--) left.RemoveRange(Blades[i].first,Blades[i].count);
                    return new Surface(Name+"Fallen") { Positions=points, UV=UV, Paint=Paint, Indices=left };
                }

                // Points that no face joins can be rounded apart from each other with the same result. So the surface falls
                // into shares of so many points, or of a single piece of metal that has more.
                const int Share=4096;
                internal sealed class Shared
                {
                    public int[] Own;
                    public Vector3[] Points;
                    public Vector2[] UV;
                    public int[] Faces;
                }
                internal Shared[] Shares { get; private set; }
                struct Corner { public Vector3 At, Normal; public Vector4 Tangent; public Color32 Paint; public Vector2 UV; }
                static readonly VertexAttributeDescriptor[] layout={
                    new(VertexAttribute.Position), new(VertexAttribute.Normal), new(VertexAttribute.Tangent,VertexAttributeFormat.Float32,4),
                    new(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4), new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2)
                };
                static readonly VertexAttributeDescriptor[] melting={layout[0],layout[1],layout[2],layout[3],layout[4],
                    new(VertexAttribute.TexCoord3,VertexAttributeFormat.Float32,3,1)};
                Corner[] corners;
                ushort[] near;
                int[] far;
                Bounds bounds;

                public void LayOut()
                {
                    if (Indices.Count==0) throw new InvalidDataException("Empty wreck "+Name);
                    int n=Positions.Count;
                    var piece=new int[n];
                    for (int i=0;i<n;i++) piece[i]=i;
                    int Root(int i)
                    {
                        while (piece[i]!=i) i=piece[i]=piece[piece[i]];
                        return i;
                    }
                    for (int i=0;i<Indices.Count;i+=3)
                    {
                        int a=Root(Indices[i]);
                        piece[Root(Indices[i+1])]=a;
                        piece[Root(Indices[i+2])]=a;
                    }
                    var size=new int[n];
                    for (int i=0;i<n;i++) size[Root(i)]++;
                    // Piece by piece into the shares, then every point and face in the order it had.
                    var share=new int[n];
                    var counts=new List<int>();
                    for (int i=0;i<n;i++)
                    {
                        int root=Root(i);
                        if (size[root]>0)
                        {
                            if (counts.Count==0 || counts[^1]+size[root]>Share) counts.Add(0);
                            counts[^1]+=size[root];
                            share[root]=counts.Count-1;
                            size[root]=0;
                        }
                    }
                    var place=new int[n];
                    var faces=new List<int>[counts.Count];
                    Shares=new Shared[counts.Count];
                    var filled=new int[counts.Count];
                    for (int k=0;k<Shares.Length;k++)
                    {
                        faces[k]=new();
                        Shares[k]=new Shared { Own=new int[counts[k]],Points=new Vector3[counts[k]],UV=new Vector2[counts[k]] };
                    }
                    corners=new Corner[n];
                    for (int i=0;i<n;i++)
                    {
                        int k=share[Root(i)], at=place[i]=filled[k]++;
                        (Shares[k].Own[at],Shares[k].Points[at],Shares[k].UV[at])=(i,Positions[i],UV[i]);
                        corners[i]=new Corner { At=Positions[i],Paint=Paint[i],UV=UV[i] };
                    }
                    Vector3 low=Positions[Indices[0]], high=low;
                    foreach (int i in Indices)
                    {
                        faces[share[Root(i)]].Add(place[i]);
                        low=Vector3.Min(low,Positions[i]);
                        high=Vector3.Max(high,Positions[i]);
                    }
                    bounds=new Bounds((low+high)*.5f,high-low);
                    for (int k=0;k<Shares.Length;k++) Shares[k].Faces=faces[k].ToArray();
                    if (n>65535) far=Indices.ToArray();
                    else near=Array.ConvertAll(Indices.ToArray(),i => (ushort)i);
                }

                static readonly List<Vector3> normals=new();
                static readonly List<Vector4> tangents=new();
                public void Round(Shared share,Mesh bench)
                {
                    if (share.Faces.Length==0) return;
                    bench.Clear();
                    bench.indexFormat=share.Own.Length>65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                    bench.SetVertices(share.Points);
                    bench.SetUVs(0,share.UV);
                    bench.SetTriangles(share.Faces,0,false);
                    bench.RecalculateNormals();
                    bench.RecalculateTangents();
                    bench.GetNormals(normals);
                    bench.GetTangents(tangents);
                    for (int i=0;i<share.Own.Length;i++)
                        (corners[share.Own[i]].Normal,corners[share.Own[i]].Tangent)=(normals[i],tangents[i]);
                }

                public Mesh Upload()
                {
                    var mesh=new Mesh { name=Name };
                    mesh.SetVertexBufferParams(corners.Length,Melts ? melting : layout);
                    mesh.SetVertexBufferData(corners,0,0,corners.Length,0,CityPicture.Plain);
                    if (Melts) mesh.SetVertexBufferData(Melt,0,0,Melt.Count,1,CityPicture.Plain);
                    int count=Indices.Count;
                    mesh.SetIndexBufferParams(count,near==null ? IndexFormat.UInt32 : IndexFormat.UInt16);
                    if (near==null) mesh.SetIndexBufferData(far,0,0,count,CityPicture.Plain);
                    else mesh.SetIndexBufferData(near,0,0,count,CityPicture.Plain);
                    mesh.subMeshCount=1;
                    mesh.SetSubMesh(0,new SubMeshDescriptor(0,count) { bounds=bounds,vertexCount=corners.Length },CityPicture.Plain);
                    mesh.bounds=bounds;
                    mesh.UploadMeshData(true);
                    return mesh;
                }
            }
        }
    }
}
