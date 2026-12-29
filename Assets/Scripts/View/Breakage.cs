using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Half strength trades a standing model for its broken one between two frames, and the
        // last hit trades that for its ruin. Whatever the next model lacks comes down in these
        // pieces, cut with the house in Art/district.py. All buildings of a model share them.
        internal sealed class Shards
        {
            internal Corner[] Corners=System.Array.Empty<Corner>();
            internal int[] Faces=System.Array.Empty<int>();
            internal LoosePiece[] Pieces=System.Array.Empty<LoosePiece>();

            internal void Measure()
            {
                for (int i=0;i<Pieces.Length;i++)
                {
                    ref var piece=ref Pieces[i];
                    if (piece.First==piece.End) continue;
                    var bounds=new Bounds(Corners[piece.First].Point,Vector3.zero);
                    for (int k=piece.First+1;k<piece.End;k++) bounds.Encapsulate(Corners[k].Point);
                    (piece.Center,piece.Half)=(bounds.center,bounds.extents);
                }
            }
        }

        internal struct Corner
        {
            internal Vector3 Point,Normal;
            internal Vector4 Tangent;
            internal Vector2 Uv;
            internal static readonly VertexAttributeDescriptor[] Layout={
                new(VertexAttribute.Position),new(VertexAttribute.Normal),
                new(VertexAttribute.Tangent,dimension:4),new(VertexAttribute.TexCoord0,dimension:2)
            };
        }

        readonly Dictionary<string,Shards> shards=new();
        readonly HashSet<string> fallModels=new();

        // Read while the map loads, so that the first hit finds every piece ready.
        void PrepareFalls(Building b,string model)
        {
            var s=b.Data;
            if (fallModels.Add(model)) ReadFalls(model);
            foreach (var fall in b.Falls)
            {
                string stage=fall.Last ? "_Fall_" : "_Break_";
                if (!shards.TryGetValue(model+stage+"Walls",out fall.Walls)) continue;
                string styled=$"{model}_Style{b.RoofStyle}{stage}", key=styled;
                bool deck=!s.Tower && s.HasTerrace && s.Plan==null;
                // A terrace takes the place of the roof, but not of what hangs on the front.
                if (!deck && Cut("Roof") is Shards roof) fall.Roof=roof;
                if (Cut("Facade") is Shards front) Add("+front",()=>front);
                // The parts of a roof that DressDistrict builds are boxes and come down as such.
                if (s.Tower) { if (fall.Last) Add("+flats",()=>Boxes(FlatsOf(b))); }
                else if (deck) Add("+deck"+s.Variant,()=>Boxes(HouseParts.Terrace(kit,s,fall.Last ? Deck.Broken : Deck.Lost)));
                else if (!fall.Last && RidgeOf(b) is int ridge) Add("+ridge"+ridge,()=>Boxes(HouseParts.Ridge(kit,s,ridge==1)));

                Shards Cut(string part)=>shards.GetValueOrDefault(styled+part) ?? shards.GetValueOrDefault(model+stage+part);

                void Add(string name,System.Func<Shards> part)
                {
                    key+=name;
                    if (!shards.TryGetValue(key,out var whole)) shards.Add(key,whole=Together(fall.Roof,part()));
                    fall.Roof=whole;
                }
            }
        }

        // The second UV set numbers the pieces and marks those that bear weight. The import
        // may have mixed their corners, so bring each piece together again.
        void ReadFalls(string model)
        {
            var file=Resources.Load<GameObject>($"Field/Models/{model}Falls");
            if (!file) return;
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var tangents=new List<Vector4>();
            var uv=new List<Vector2>();
            var tags=new List<Vector2>();
            foreach (var filter in file.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;
                mesh.GetVertices(points);
                mesh.GetNormals(normals);
                mesh.GetTangents(tangents);
                mesh.GetUVs(0,uv);
                mesh.GetUVs(1,tags);
                var faces=mesh.triangles;
                var frame=file.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                int count=0;
                foreach (var tag in tags) count=Mathf.Max(count,Mathf.RoundToInt(tag.x)+1);
                var pieces=new LoosePiece[count];
                foreach (var tag in tags) pieces[Mathf.RoundToInt(tag.x)].End++;
                for (int i=0;i<faces.Length;i+=3) pieces[Mathf.RoundToInt(tags[faces[i]].x)].FaceEnd+=3;
                for (int i=0,corner=0,face=0;i<count;i++)
                {
                    ref var piece=ref pieces[i];
                    (piece.First,piece.Face)=(corner,face);
                    corner+=piece.End;
                    face+=piece.FaceEnd;
                    (piece.End,piece.FaceEnd)=(piece.First,piece.Face);
                }
                var read=new Shards { Corners=new Corner[points.Count],Faces=new int[faces.Length],Pieces=pieces };
                var moved=new int[points.Count];
                for (int i=0;i<points.Count;i++)
                {
                    ref var piece=ref pieces[Mathf.RoundToInt(tags[i].x)];
                    piece.Heavy=tags[i].y>.5f;
                    var run=frame.MultiplyVector(tangents[i]);
                    read.Corners[moved[i]=piece.End++]=new Corner { Point=frame.MultiplyPoint3x4(points[i]),
                        Normal=frame.MultiplyVector(normals[i]).normalized,Tangent=new Vector4(run.x,run.y,run.z,tangents[i].w),Uv=uv[i] };
                }
                for (int i=0;i<faces.Length;i+=3)
                {
                    ref var piece=ref pieces[Mathf.RoundToInt(tags[faces[i]].x)];
                    for (int k=0;k<3;k++) read.Faces[piece.FaceEnd++]=moved[faces[i+k]];
                }
                read.Measure();
                shards[filter.name]=read;
                Resources.UnloadAsset(mesh);
            }
        }

        static Shards Boxes(Mesh mesh)
        {
            const int Corners=24, Faces=36;
            var points=mesh.vertices;
            var normals=mesh.normals;
            var tangents=mesh.tangents;
            var uv=mesh.uv;
            var all=new Shards { Corners=new Corner[points.Length],Faces=mesh.triangles,Pieces=new LoosePiece[points.Length/Corners] };
            Object.Destroy(mesh);
            for (int i=0;i<points.Length;i++)
                all.Corners[i]=new Corner { Point=points[i],Normal=normals[i],Tangent=tangents[i],Uv=uv[i] };
            for (int i=0;i<all.Pieces.Length;i++)
                all.Pieces[i]=new LoosePiece { First=i*Corners,End=(i+1)*Corners,Face=i*Faces,FaceEnd=(i+1)*Faces };
            all.Measure();
            for (int i=0;i<all.Pieces.Length;i++) all.Pieces[i].Heavy=all.Pieces[i].Half.magnitude>.8f;
            return all;
        }

        // What a bomb has already knocked out of a roof doesn't come down again with the rest of it.
        static Shards Unbroken(Shards roof,Structure house)
        {
            bool Out(in LoosePiece piece)
            {
                for (int i=0;i<house.FractureCount;i++)
                {
                    var hit=house.Fracture(i);
                    if (!hit.OnRoof || !hit.Opened) continue;
                    var hole=hit.Opening(house);
                    var p=piece.Center.Mirrored();
                    if (p.y>hole.min.y && Mathf.Abs(p.x-hole.center.x)<hole.extents.x && Mathf.Abs(p.z-hole.center.z)<hole.extents.z) return true;
                }
                return false;
            }
            if (house.FractureCount==0 || !System.Array.Exists(roof.Pieces,piece => Out(piece))) return roof;
            var corners=new List<Corner>(roof.Corners.Length);
            var faces=new List<int>(roof.Faces.Length);
            var pieces=new List<LoosePiece>(roof.Pieces.Length);
            foreach (var piece in roof.Pieces)
            {
                if (Out(piece)) continue;
                var left=piece;
                (left.First,left.Face)=(corners.Count,faces.Count);
                for (int k=piece.First;k<piece.End;k++) corners.Add(roof.Corners[k]);
                for (int k=piece.Face;k<piece.FaceEnd;k++) faces.Add(roof.Faces[k]-piece.First+left.First);
                (left.End,left.FaceEnd)=(corners.Count,faces.Count);
                pieces.Add(left);
            }
            return new Shards { Corners=corners.ToArray(),Faces=faces.ToArray(),Pieces=pieces.ToArray() };
        }

        static Shards Together(Shards a,Shards b)
        {
            int corner=a.Corners.Length, face=a.Faces.Length;
            return new Shards
            {
                Corners=a.Corners.Concat(b.Corners).ToArray(),
                Faces=a.Faces.Concat(b.Faces.Select(i=>i+corner)).ToArray(),
                Pieces=a.Pieces.Concat(b.Pieces.Select(p=>
                {
                    p.First+=corner; p.End+=corner;
                    p.Face+=face; p.FaceEnd+=face;
                    return p;
                })).ToArray()
            };
        }

        // The survey holds the flats of a tower as solid blocks.
        static List<(Vector3 low,Vector3 high,Finish paper)> Flats(float[] boxes)
        {
            var flats=new List<(Vector3,Vector3,Finish)>();
            for (int i=0;i<boxes.Length;i+=6)
            {
                var low=new Vector3(boxes[i+3],boxes[i+1],boxes[i+2]).Mirrored();
                var high=new Vector3(boxes[i],boxes[i+4],boxes[i+5]).Mirrored();
                var size=high-low;
                if (Mathf.Min(size.x,Mathf.Min(size.y,size.z))>1.5f)
                    flats.Add((low,high,(i/6%5) switch { 0 => Finish.Cream, 1 => Finish.Fabric, 2 => Finish.Lamp,
                        3 => Finish.Plaster, _ => Finish.Steel }));
            }
            return flats;
        }

        // Adds a part to the mesh of a model, which then fades, breaks and falls with it.
        Mesh Joined(Building b,MeshFilter filter,Mesh part)
        {
            var source=filter.sharedMesh;
            var whole=new Mesh { name=source.name+" "+part.name,indexFormat=source.indexFormat };
            roofParts[0]=new CombineInstance { mesh=source,transform=Matrix4x4.identity };
            roofParts[1]=new CombineInstance { mesh=part,transform=filter.transform.worldToLocalMatrix*b.Body.localToWorldMatrix };
            whole.CombineMeshes(roofParts);
            return whole;
        }

        // The broken model of a tower ends in blank blocks. Open the flats behind the loss.
        void OpenFlats(Building b)
        {
            var filter=b.RoofDamaged.GetComponent<MeshFilter>();
            var source=filter.sharedMesh;
            if (!districtMeshes.TryGetValue((source,0),out var open))
            {
                var torn=FlatsOf(b);
                districtMeshes.Add((source,0),open=Joined(b,filter,torn));
                Object.Destroy(torn);
            }
            filter.sharedMesh=open;
        }

        Mesh FlatsOf(Building b) =>
            TornFlats(kit,b.Data.Shell,WallStuff.Of(b.Data).Finish==Finish.Brick ? Finish.Brick : Finish.Plaster);

        // Every wall of a standing flat that faces a lost one still has its paper, a door
        // to nowhere and, along the floor, what is left of the slab with its steel.
        internal static Mesh TornFlats(Blockwork kit,Masonry survey,Finish facade)
        {
            kit.Start(DistrictGrid(null));
            var before=Flats(survey.intact);
            var standing=Flats(survey.damaged);
            var random=new System.Random(29);
            float Range(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
            int axis,side;
            float face;
            foreach (var (low,high,_) in standing)
                for (axis=0;axis<3;axis+=2)
                    for (side=-1;side<=1;side+=2)
                    {
                        face=side>0 ? high[axis] : low[axis];
                        foreach (var lost in before) Wall(low,high,lost.low,lost.high,lost.paper);
                        if (axis==0) End(low,high);
                    }
            foreach (var lost in before)
                foreach (var flat in standing) Floor(lost.low,lost.high,flat.low,flat.high);
            return Bake(kit,"Torn flats");

            Vector3 Point(float u,float y,float reach)
            {
                var p=new Vector3(0,y,0);
                p[axis]=face+side*reach;
                p[2-axis]=u;
                return p;
            }

            void Put(Finish tile,float u,float y,float reach,float run,float rise,float deep)
            {
                var p=Point(u,y,reach);
                kit.Box(tile,p.x,p.y,p.z,axis==0 ? deep : run,rise,axis==0 ? run : deep);
            }

            void Wall(Vector3 low,Vector3 high,Vector3 a,Vector3 c,Finish paper)
            {
                int along=2-axis;
                float beside=face+.3f*side;
                if (Mathf.Abs(a.y-low.y)>.1f || a[axis]>beside || c[axis]<beside) return;
                float left=Mathf.Max(a[along],low[along]), right=Mathf.Min(c[along],high[along]);
                bool under=false;
                foreach (var (p,q,_) in standing)
                {
                    if (p[axis]>beside || q[axis]<beside || q[along]<=left || p[along]>=right) continue;
                    under|=Mathf.Abs(q.y-low.y)<.1f;
                    if (Mathf.Abs(p.y-low.y)>.1f) continue;
                    if (p[along]<=left) left=q[along]; else right=p[along];
                }
                if (right-left<.8f) return;

                float floor=low.y+.12f, middle=(left+right)*.5f;
                Put(Finish.Brick,middle,(floor+high.y)*.5f,.006f,right-left,high.y-floor,.012f);
                for (float u=left+.06f;u<right-.07f;)
                {
                    float run=Run(u,right-.06f,.4f,1.1f), top=high.y-.05f-1.1f*Mathf.Pow(Range(0,1),4);
                    Put(paper,u+run*.5f,(floor+top)*.5f,.019f,run,top-floor,.014f);
                    u+=run;
                }
                float spot=Mathf.Lerp(left+.9f,right-.9f,Range(0,1));
                // The front of a torn stack has its door and slab already.
                if (axis==0 && right-left>2)
                {
                    Put(Finish.Night,spot,floor+1.02f,.03f,.86f,2.04f,.02f);
                    Put(Finish.Wood,spot,floor+2.07f,.04f,1,.07f,.08f);
                    for (int post=-1;post<=1;post+=2) Put(Finish.Wood,spot+.465f*post,floor+1.02f,.04f,.07f,2.04f,.08f);
                }
                for (float u=left+.5f;u<right-.5f;u+=Range(.9f,1.7f))
                {
                    if (Mathf.Abs(u-spot)<1) continue;
                    switch (random.Next(5))
                    {
                        case 0: Put(Finish.Cream,u,floor+.46f,.08f,.84f,.52f,.1f); break;
                        case 1: Put(Finish.Wood,u,floor+1.72f,.17f,.92f,.62f,.31f); break;
                        case 2: Put(Finish.Timber,u,floor+1.5f,.04f,.52f,.4f,.03f); break;
                        case 3: Put(Finish.Rust,u,(floor+high.y)*.5f,.07f,.06f,high.y-floor,.06f); break;
                    }
                }
                if (axis!=0 || under) return;
                for (float u=left;u<right-.01f;)
                {
                    float run=Run(u,right,.3f,.95f), reach=.14f+1.05f*Mathf.Pow(Range(0,1),1.8f);
                    Put(Finish.Crete,u+run*.5f,low.y+.02f,reach*.5f,run,.24f,reach);
                    if (reach>.45f) Put(Finish.Decking,u+run*.5f,low.y+.15f,reach*.4f,run,.02f,reach*.8f);
                    for (int k=0;k<2;k++)
                    {
                        float at=u+run*Range(.1f,.9f), y=low.y+Range(-.05f,.08f), droop=Range(.05f,.3f), far=reach+Range(.12f,.42f);
                        Vector3 root=Point(at,y,reach-.05f), bend=Point(at+Range(-.05f,.05f),y-droop*.4f,far);
                        Rod(root,bend);
                        Rod(bend,Point(at+Range(-.16f,.16f),y-droop-Range(.05f,.34f),far+Range(0,.24f)));
                    }
                    u+=run;
                }
            }

            // The end of a torn stack is still the outside of the house.
            void End(Vector3 low,Vector3 high)
            {
                bool cut=false;
                foreach (var (a,c,_) in before)
                {
                    if (Mathf.Abs(a.y-low.y)>.1f || a.z>=high.z || c.z<=low.z) continue;
                    if (a.x<face+.3f*side && c.x>face+.3f*side) return;
                    cut|=a.z<low.z-.1f && a.x<high.x && c.x>low.x;
                }
                if (!cut) return;
                float floor=low.y+.22f, ragged=low.z+Range(.5f,.9f);
                Put(Finish.Brick,(low.z+high.z)*.5f,(floor+high.y)*.5f,.006f,high.z-low.z,high.y-floor,.012f);
                // The render has come off along the break.
                for (float y=floor;y<high.y-.01f;)
                {
                    float rise=Run(y,high.y,.3f,.8f), from=low.z+Range(.06f,.8f);
                    Put(facade,(from+ragged+.4f)*.5f,y+rise*.5f,.018f,ragged+.4f-from,rise,.012f);
                    y+=rise;
                }
                Put(facade,(ragged+.4f+high.z)*.5f,(floor+high.y)*.5f,.018f,high.z-ragged-.4f,high.y-floor,.012f);
                for (float u=ragged+1.2f;u<high.z-.8f;u+=2)
                {
                    Put(Finish.Night,u,floor+1.4f,.026f,1.14f,1.42f,.016f);
                    Put(Finish.Crete,u,floor+.64f,.07f,1.36f,.1f,.14f);
                    for (int post=-1;post<=1;post+=2) Put(Finish.Trim,u+.57f*post,floor+1.4f,.036f,.07f,1.5f,.05f);
                    Put(Finish.Trim,u,floor+2.12f,.036f,1.21f,.07f,.05f);
                }
            }

            // The floor of a lost flat is the ceiling of the one below.
            void Floor(Vector3 a,Vector3 c,Vector3 low,Vector3 high)
            {
                if (Mathf.Abs(a.y-high.y)>.1f) return;
                var p=Vector3.Max(a,low);
                var q=Vector3.Min(c,high);
                if (q.x-p.x<1 || q.z-p.z<1) return;
                foreach (var (r,s,_) in standing)
                    if (Mathf.Abs(r.y-a.y)<.1f && r.x<q.x-.1f && s.x>p.x+.1f && r.z<q.z-.1f && s.z>p.z+.1f)
                    {
                        if (r.z<=p.z+.1f) p.z=s.z; else q.z=r.z;
                    }
                if (q.z-p.z<1) return;
                var tile=random.Next(3) switch { 0 => Finish.Plank, 1 => Finish.Decking, _ => Finish.Clay };
                for (float x=p.x+.12f;x<q.x-.13f;)
                {
                    float run=Run(x,q.x-.12f,.5f,1.3f), from=p.z+Range(.3f,1.2f), to=q.z-Range(.08f,.6f);
                    if (to>from) kit.Box(tile,x+run*.5f,a.y+.064f,(from+to)*.5f,run,.02f,to-from);
                    x+=run;
                }
            }

            // The next strip of a run. Take the rest along if it would be a sliver.
            float Run(float from,float to,float least,float most)
            {
                float run=Range(least,most);
                return from+run+least>to ? to-from : run;
            }

            void Rod(Vector3 a,Vector3 c)
            {
                var run=c-a;
                kit.Box(Finish.Rust,(a.x+c.x)*.5f,(a.y+c.y)*.5f,(a.z+c.z)*.5f,run.magnitude,.032f,.032f,Quaternion.FromToRotation(Vector3.right,run));
            }
        }

        // One of the two times a building gives way: at half strength and, at the last, for good.
        internal sealed class Break
        {
            internal readonly bool Last;
            internal Shards Walls,Roof=new(); // Without walls the model has no pieces.
            internal Cascade Cascade;
            internal float? Began; // The tick the lost part let go.
            internal Break(bool last) => Last=last;
        }

        // Seconds since it let go. What nobody saw go has long been down.
        float Since(Break fall) => fall.Began is float start ? (game.Ticks+tickFraction-start)*Skirmish.Step : float.PositiveInfinity;

        Corner[] shifted=System.Array.Empty<Corner>();
        int districtTick;

        void Breaks(Building b,Camera camera)
        {
            // Most houses of a town stand. Asking the clock twice for each cost more than looking at them.
            if (b.Data.Damaged || b.First.Began!=null || b.Last.Began!=null)
            {
                long t=Timings.Now;
                foreach (var fall in b.Falls) GiveWay(b,fall,camera);
                Timings.Lap(Timings.Part.Fracturing,t);
            }
            float since=Since(b.First);
            b.Airborne=since<1.1f;
            float dusting=Mathf.Min(since,Dusting);
            b.Darkening=dusting!=b.Dusted;
            b.Dusted=dusting;
        }

        Building Built(Structure house) => (uint)house.Id<(uint)buildings.Count ? buildings[house.Id] : null;

        // That a building broke is a public fact, the moment it goes is not. Whoever could not
        // see it, or comes late, finds what is left of it with its rubble at rest.
        // The same slab raises dust and carries the impact. Distant houses have no mesh yet.
        internal (float? began,IReadOnlyList<FieldEffects.Slab> slabs) CollapseTime(Structure house) =>
            house.City!=null ? city.Fall(house.Id) is { } drop ? (drop.Began,drop.Slabs) : default :
            Built(house)?.Last is { } fall ? (fall.Began,fall.Cascade?.Slabs) : default;

        // For a frame or two the slabs of a house that has just let go are still being worked out.
        internal bool Planning(Structure house) => house.City!=null ? city.Fall(house.Id) is not { Began: not null } :
            Built(house)?.Last.Cascade is { Planning:true };

        // Until its last piece lies still.
        internal bool Falling(Structure house) => house.City!=null ? city.Fall(house.Id) is { Settled:false } : Built(house) is { } b &&
            System.Array.Exists(b.Falls,fall=>fall.Cascade is { Settled:false });

        void GiveWay(Building b,Break fall,Camera camera)
        {
            // What has no loose pieces changes at half strength in one step. Its end still has a time.
            if (fall.Walls==null && !fall.Last) return;
            var s=b.Data;
            float now=game.Ticks+tickFraction;
            if (!(fall.Last ? s.Collapsed : s.Damaged))
            {
                fall.Cascade?.Clear(); // Repaired.
                fall.Cascade=null;
                fall.Began=null;
                return;
            }
            if (fall.Began is not float start)
            {
                // Only a building seen before it broke can be seen breaking (stages in Buildings).
                // One that goes from whole to nothing at once loses both halves together.
                if (b.Shown<0 || b.Shown>=(fall.Last ? 99 : 20)) return;
                bool witnessed=false;
                if (game.Ticks-districtTick<20)
                    for (int side=0;side<4 && !witnessed;side++)
                    {
                        var wall=Vector2.zero;
                        wall[side/2]=(side%2*2-1)*(s.Half[side/2]+1);
                        witnessed=ShowsBlast(s.ToWorld(wall).World(s.Foundation+.7f*s.Height));
                    }
                fall.Began=start=witnessed ? now : float.NegativeInfinity;
            }
            if (fall.Walls==null) return;
            float seconds=(now-start)*Skirmish.Step;
            // The ruin covers what came down before. A fall starts now. Rubble that has lain
            // there for a while can wait for its turn.
            bool covered=!fall.Last && s.Collapsed && b.Last.Began!=start;
            if (fall.Cascade==null && !covered)
            {
                if (!FieldEffects.Frames(camera,b.Body.position,s.Height,s.Radius)) buildings.WaitingRubble.Add(b);
                else if (laidOut && seconds!=0) buildings.Schedule(b);
                else fall.Cascade=new Cascade(this,b,fall,start,seconds);
            }
            fall.Cascade?.Draw(this,b,seconds);
        }

        // Old rubble comes one heap in each frame, so that a jump across the map doesn't stall.
        bool laidOut;

        // The upper floor comes down on the one below, and what stands in the rooms is crushed by what follows.
        void SinkRooms(Building b)
        {
            if (b.Sinking.Count==0) return;
            float t=b.Data.Collapsed ? Since(b.Last) : float.PositiveInfinity;
            float fall=.5f*Laws.Sinking*t*t;
            bool buried=true;
            foreach (var (part,stood,above) in b.Sinking)
            {
                float left=Mathf.Clamp01(1-(fall-above)/Structure.Upstairs);
                bool gone=left<.05f;
                // It stands on its own floor, which goes no further down than the ground floor.
                float foot=b.Body.position.y+Structure.FloorFor(b.Data.Model)+above;
                part.transform.position=gone ? stood : new Vector3(stood.x,foot-Mathf.Min(fall,above)+(stood.y-foot)*left,stood.z);
                part.transform.localScale=new Vector3(1,gone ? 1 : left,1);
                Toggle(part,!gone);
                buried&=gone;
            }
            if (buried) b.Sinking.Clear();
        }

        // The rooms behind a broken wall darken while the dust settles on them.
        const float Dusting=2.4f;
        MaterialPropertyBlock Exposed(Building b)
        {
            float t=Since(b.First)/Dusting;
            if (t>=1) return exposedRoom;
            dusted.SetColor("_BaseColor",Color.Lerp(Color.white,exposedRoom.GetColor("_BaseColor"),Mathf.SmoothStep(0,1,t)));
            return dusted;
        }
        readonly MaterialPropertyBlock dusted=new();

        internal const string BrokenOff="Broken off";

        // A building coming down to its broken model. Each piece starts where the standing
        // model had it and lies on the ground or on the heap at the end (HouseFall).
        internal sealed class Cascade
        {
            struct Layer
            {
                internal Shards Shards;
                internal int First; // Of its pieces in the fall.
                internal bool[] Done;
                internal Mesh Mesh;
                internal MeshRenderer View;
            }

            // What a worker finds out while the house stands for one more frame: every way down,
            // what raises the dust and what lies there at the end.
            sealed class Plan
            {
                internal HouseFall Fall;
                internal List<FieldEffects.Slab> Slabs;
                internal readonly (Corner[] corners,int[] faces)[] Rest=new (Corner[],int[])[2];
            }

            readonly Layer[] layers=new Layer[2];
            readonly float start;
            readonly bool last,whole; // The end of the house, and seen from the moment it lets go.
            Task<Plan> work;
            Plan plan;
            internal bool Planning => work!=null;
            internal IReadOnlyList<FieldEffects.Slab> Slabs => plan?.Slabs;
            internal bool Settled { get; private set; }
            float drawn=float.NaN;

            // The heap of a ruin grows as the house comes down on it. What is left of the walls stands there from the start.
            internal bool Heaping => bank;
            readonly float down;
            readonly float[] rises; // How far each corner of the ruin comes up with the heap.
            readonly MeshFilter ruin;
            readonly Mesh lain;
            Mesh bank;
            Vector3[] shape,risen;

            internal Cascade(FieldView field,Building b,Break part,float start,float seconds)
            {
                field.laidOut=true;
                (this.start,last,whole)=(start,part.Last,seconds<Patience);
                var house=b.Data;
                var roof=Unbroken(part.Roof,house);
                int roofs=roof.Pieces.Length;
                layers[0]=new Layer { Shards=roof,Done=new bool[roofs] };
                layers[1]=new Layer { Shards=part.Walls,First=roofs,Done=new bool[part.Walls.Pieces.Length] };
                var pieces=new LoosePiece[roofs+part.Walls.Pieces.Length];
                roof.Pieces.CopyTo(pieces,0);
                part.Walls.Pieces.CopyTo(pieces,roofs);

                // What sags goes on doing so until it lets go.
                var hit=BreakAtWall(house,out _);
                var slump=new Building.Slump(house,hit,b.Fracture,part.Last);
                bool roofSags=Sags(part.Last ? b.RoofDamaged : b.Roof),
                    wallsSag=part.Last ? Sags(b.ShellDamaged) || Sags(b.UpperDamaged) : Sags(b.Whole);
                bool Sags(Renderer from) => from && from.TryGetComponent<MeshFilter>(out var filter) &&
                    b.Broken.TryGetValue(filter,out var bent) && bent.source!=null;
                // The storeys of a tower stand back from the lot.
                Vector2 lot=house.Half, face=lot;
                if (roofs>0 && house.Tower)
                {
                    face=Vector2.zero;
                    foreach (var piece in roof.Pieces)
                        if (piece.Heavy) face=Vector2.Max(face,new Vector2(Mathf.Abs(piece.Center.x)+piece.Half.x,Mathf.Abs(piece.Center.z)+piece.Half.z));
                }
                for (int i=0;i<pieces.Length;i++)
                    if (i<roofs ? roofSags : wallsSag) pieces[i].Center=slump.At(pieces[i].Center);

                float height=house.Height, door=house.DoorHalfWidth;
                var heap=house.Heap;
                bool ruined=house.Collapsed;
                var (taken,ground)=HouseFall.Survey(field.game.Map,house,at => house.ToWorld(at.Mirrored()));
                down=Laws.FallTime(height);
                if (part.Last && !float.IsInfinity(seconds) && b.Fallen && b.Fallen.TryGetComponent(out ruin) && ruin.sharedMesh.isReadable)
                {
                    lain=ruin.sharedMesh;
                    shape=lain.vertices;
                    risen=lain.vertices;
                }
                // The first picture needs this already, so a worker sees to it while the pieces are mounted.
                var standing=house.Fallen;
                var rising=lain ? Aside(() => Rises(shape,standing,heap,ground)) : null;
                var stands=house.Shell.stands;
                int seed=house.Id;
                var world=b.Body.localToWorldMatrix;
                Plan Work()
                {
                    // The fall heaps its own pieces on the ground it is given.
                    var plan=new Plan { Fall=new HouseFall(pieces,roofs,heap,face,height,door,hit,ruined,seed,ground,taken,stands) };
                    plan.Slabs=plan.Fall.Slabs(pieces,world);
                    for (int l=0;l<layers.Length;l++) plan.Rest[l]=Rest(layers[l].Shards,plan.Fall,layers[l].First);
                    return plan;
                }
                work=Aside(Work);

                if (float.IsInfinity(seconds)) return; // It has long been down.
                for (int l=0;l<layers.Length;l++)
                {
                    ref var layer=ref layers[l];
                    var corners=layer.Shards.Corners;
                    if (corners.Length==0) continue;
                    if (l==0 ? roofSags : wallsSag)
                    {
                        if (field.shifted.Length<corners.Length) field.shifted=new Corner[corners.Length];
                        for (int i=0;i<layer.Done.Length;i++)
                        {
                            ref readonly var piece=ref layer.Shards.Pieces[i];
                            var sunk=pieces[layer.First+i].Center-piece.Center;
                            for (int k=piece.First;k<piece.End;k++)
                            {
                                field.shifted[k]=corners[k];
                                field.shifted[k].Point+=sunk;
                            }
                        }
                        corners=field.shifted;
                    }
                    Mount(field,b,ref layer,l==0,corners,layer.Shards.Corners.Length,layer.Shards.Faces,
                        new Bounds(new Vector3(0,height*.5f,0),new Vector3(2*lot.x+4,height+4,2*lot.y+4)),moves:true);
                    Toggle(layer.View,false);
                }
                if (!lain) return;
                ruin.sharedMesh=bank=Object.Instantiate(lain);
                bank.MarkDynamic();
                rises=rising.GetAwaiter().GetResult();
            }

            static Task<T> Aside<T>(System.Func<T> work) =>
#if UNITY_WEBGL && !UNITY_EDITOR
                Task.FromResult(work());
#else
                Task.Run(work);
#endif

            // Out of the ground it lies on. What the survey knows above the heap stands where it is.
            static float[] Rises(Vector3[] shape,float[] standing,Laws.Heap heap,float[] ground)
            {
                const float Skin=.05f;
                var rises=new float[shape.Length];
                for (int i=0;i<shape.Length;i++)
                {
                    var p=shape[i];
                    bool stands=false;
                    var q=p.Mirrored();
                    if (p.y>heap.At(p.Ground())+.1f)
                        for (int k=0;k<standing.Length && !stands;k+=6)
                            stands=q.x>standing[k]-Skin && q.x<standing[k+3]+Skin && q.y<standing[k+4]+Skin &&
                                q.z>standing[k+2]-Skin && q.z<standing[k+5]+Skin;
                    if (!stands) rises[i]=HouseFall.Rise(ground,heap,p.Ground());
                }
                return rises;
            }

            // The worker takes about a frame. In a tenth of a second the first pieces sink four centimetres,
            // so what stood stands still until then, and the picture waits no longer.
            const float Patience=.1f;
            bool Ready(FieldView field,Building b,float seconds)
            {
                if (plan!=null) return true;
                if (work==null || !work.IsCompleted && !(whole && seconds>=Patience)) return false;
                var done=work;
                work=null;
                if (done.IsFaulted) Clear();
                plan=done.GetAwaiter().GetResult();
                foreach (var layer in layers) if (layer.Mesh) layer.Mesh.bounds=plan.Fall.Bounds;
                if (plan.Slabs.Count>0) field.effects.Breaking(b.Data,start,last,plan.Slabs);
                return true;
            }

            void Mount(FieldView field,Building b,ref Layer layer,bool roof,Corner[] corners,int count,int[] faces,Bounds bounds,bool moves=false)
            {
                var mesh=layer.Mesh=new Mesh { name=BrokenOff };
                if (moves) mesh.MarkDynamic();
                if (count>65535) mesh.indexFormat=IndexFormat.UInt32;
                mesh.SetVertexBufferParams(count,Corner.Layout);
                mesh.SetVertexBufferData(corners,0,0,count,0,MeshUpdateFlags.DontRecalculateBounds);
                mesh.SetTriangles(faces,0,false);
                mesh.bounds=bounds;
                layer.View=AttachMesh(b.Body,mesh,roof ? field.RoofPaint(b) : b.Paint);
                layer.View.SetShaderUserValue(b.Burnt==0 ? Scenery : b.Burnt);
            }

            internal void Draw(FieldView field,Building b,float seconds)
            {
                if (Settled) return;
                bool ready=Ready(field,b,seconds);
                Settled=ready && seconds>=plan.Fall.End;
                // Nobody looks up from inside a room at what is still in the air.
                bool shown=b.Open<.02f && b.Cut<.02f && !b.Inspecting;
                // Paused or unseen, the pieces stay as the graphics card has them.
                bool moved=shown && seconds!=drawn;
                if (moved) drawn=seconds;
                for (int l=0;l<layers.Length;l++)
                {
                    ref var layer=ref layers[l];
                    if (layer.Shards.Pieces.Length==0) continue;
                    if (Settled)
                    {
                        // What can be seen of the pieces stays, in a mesh of its own.
                        Clear(ref layer);
                        var (corners,faces)=plan.Rest[l];
                        if (corners.Length==0) continue;
                        Mount(field,b,ref layer,l==0,corners,corners.Length,faces,plan.Fall.Bounds);
                        layer.Mesh.UploadMeshData(true);
                        continue;
                    }
                    if (moved && ready) Move(field,layer,seconds);
                    Toggle(layer.View,shown && (ready || whole));
                }
                if (moved || Settled || float.IsNaN(drawn)) Bank(b,seconds);
            }

            void Bank(Building b,float seconds)
            {
                if (!bank) return;
                if (seconds>=down)
                {
                    Toggle(b.Rubble,true);
                    DropBank();
                    return;
                }
                float missing=1-Laws.Heaped(seconds,down);
                for (int i=0;i<shape.Length;i++) risen[i].y=shape[i].y-missing*rises[i];
                bank.SetVertices(risen);
            }

            // Write the runs of corners that are in motion. The rest keep the places they have.
            void Move(FieldView field,in Layer layer,float seconds)
            {
                var pieces=layer.Shards.Pieces;
                if (field.shifted.Length<layer.Shards.Corners.Length) field.shifted=new Corner[layer.Shards.Corners.Length];
                var shifted=field.shifted;
                var fall=plan.Fall;
                int first=-1;
                for (int i=0;i<=pieces.Length;i++)
                {
                    if (i<pieces.Length && !layer.Done[i] && seconds>fall.Start(layer.First+i))
                    {
                        if (first<0) first=pieces[i].First;
                        layer.Done[i]=Shift(layer.Shards,i,fall,layer.First,seconds,shifted);
                    }
                    else if (first>=0)
                    {
                        layer.Mesh.SetVertexBufferData(shifted,first,first,pieces[i-1].End-first,0,MeshUpdateFlags.DontRecalculateBounds);
                        first=-1;
                    }
                }
            }

            // True once it lies.
            static bool Shift(Shards shards,int i,HouseFall fall,int own,float seconds,Corner[] to)
            {
                ref readonly var piece=ref shards.Pieces[i];
                var from=shards.Corners;
                bool lies=fall.Pose(own+i,seconds,out var at,out var turn,out float flat);
                Vector3 x=turn*Vector3.right, y=turn*Vector3.up, z=turn*Vector3.forward;
                var c=piece.Center;
                for (int k=piece.First;k<piece.End;k++)
                {
                    ref readonly var a=ref from[k];
                    ref var b=ref to[k];
                    float px=a.Point.x-c.x, py=a.Point.y-c.y, pz=a.Point.z-c.z;
                    b.Point.x=at.x+x.x*px+y.x*py+z.x*pz;
                    b.Point.y=at.y+(x.y*px+y.y*py+z.y*pz)*flat;
                    b.Point.z=at.z+x.z*px+y.z*py+z.z*pz;
                    b.Normal.x=x.x*a.Normal.x+y.x*a.Normal.y+z.x*a.Normal.z;
                    b.Normal.y=x.y*a.Normal.x+y.y*a.Normal.y+z.y*a.Normal.z;
                    b.Normal.z=x.z*a.Normal.x+y.z*a.Normal.y+z.z*a.Normal.z;
                    b.Tangent.x=x.x*a.Tangent.x+y.x*a.Tangent.y+z.x*a.Tangent.z;
                    b.Tangent.y=x.y*a.Tangent.x+y.y*a.Tangent.y+z.y*a.Tangent.z;
                    b.Tangent.z=x.z*a.Tangent.x+y.z*a.Tangent.y+z.z*a.Tangent.z;
                    b.Tangent.w=a.Tangent.w;
                    b.Uv=a.Uv;
                }
                return lies;
            }

            // The faces that can be seen of the pieces at rest.
            static (Corner[] corners,int[] faces) Rest(Shards shards,HouseFall fall,int own)
            {
                const float Slope=.3f; // The ground can drop this much along a piece.
                var lain=new Corner[shards.Corners.Length];
                var place=new int[lain.Length]; // One more than where a corner went.
                var kept=new List<Corner>();
                var faces=new List<int>();
                for (int i=0;i<shards.Pieces.Length;i++)
                {
                    if (fall.Buried(own+i)) continue;
                    ref readonly var piece=ref shards.Pieces[i];
                    Shift(shards,i,fall,own,fall.End,lain);
                    float ground=fall.Floor(own+i)-Slope;
                    for (int f=piece.Face;f<piece.FaceEnd;f+=3)
                    {
                        if (lain[shards.Faces[f]].Point.y<ground && lain[shards.Faces[f+1]].Point.y<ground &&
                            lain[shards.Faces[f+2]].Point.y<ground) continue;
                        for (int k=f;k<f+3;k++)
                        {
                            ref int at=ref place[shards.Faces[k]];
                            if (at==0)
                            {
                                kept.Add(lain[shards.Faces[k]]);
                                at=kept.Count;
                            }
                            faces.Add(at-1);
                        }
                    }
                }
                return (kept.ToArray(),faces.ToArray());
            }

            internal void Paint(uint value)
            {
                foreach (var layer in layers) if (layer.View) layer.View.SetShaderUserValue(value);
            }

            internal void Clear()
            {
                for (int l=0;l<layers.Length;l++) Clear(ref layers[l]);
                DropBank();
            }

            void DropBank()
            {
                if (!bank) return;
                ruin.sharedMesh=lain;
                Object.Destroy(bank);
                bank=null;
            }

            static void Clear(ref Layer layer)
            {
                if (layer.Mesh) Object.Destroy(layer.Mesh);
                if (layer.View) Object.Destroy(layer.View.gameObject);
                (layer.Mesh,layer.View)=(null,null);
            }
        }

        internal sealed partial class Building
        {
            internal readonly Break[] Falls={new(true),new(false)};
            internal Break Last => Falls[0];
            internal Break First => Falls[1];
            internal bool Airborne,Darkening;
            internal float Dusted=Dusting;
            internal uint Burnt;
            internal readonly List<(Renderer part,Vector3 stood,float above)> Sinking=new();

            // Only a fall that is seen from the start takes along what is seen of the rooms.
            internal void LetRoomsGo()
            {
                if (Last.Cascade==null) return;
                foreach (var part in new RoomParts(Rooms,Lower)) Take(part,0);
                foreach (var part in new RoomParts(Loft,Upper)) Take(part,Structure.Upstairs);
                if (RoofStairs) Take(RoofStairs,Structure.Upstairs);

                void Take(Renderer part,float above)
                {
                    if (part.enabled) Sinking.Add((part,part.transform.position,above));
                }
            }
        }
    }
}
