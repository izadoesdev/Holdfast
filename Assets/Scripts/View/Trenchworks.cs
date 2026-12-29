using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Siltline.TrenchBanks;

namespace Siltline
{
    // Dug trenches drawn as whole works instead of one repeated piece per metre:
    // duckboards on the floor; walls revetted bay by bay with planks, corrugated
    // sheet or woven stakes, or left as bare earth; posts at the corners; a closed
    // row of sandbags on the parapet that faces the enemy and a few loose ones on the parados.
    // Each run of joined cuts gets its own seeded look, junctions stay open, and
    // only the stretch where digging goes on is rebuilt.
    public sealed class Trenchworks
    {
        // The lining stands just inside the floor cut by the brush.
        const float Depth=Battlefield.TrenchDepth, FloorHalf=.66f;
        // The boards stand all but upright, one in nine, and the earth is packed in behind them up to the lip.
        const float HeadHalf=.80f;
        internal const float WallFoot=FloorHalf-WallInset, WallHead=HeadHalf-WallInset;
        const float Foot=Battlefield.CutRadius-Battlefield.DeformationStart, DrawnSpill=Foot-LipHalf;
        internal const float LandingHalfWidth = StepWidth;

        enum Revetment { Planks, Sheet, Wattle, Earth }

        // One mesh for each batch of the survey. It may be a few frames behind the digging.
        sealed class Stretch
        {
            public Batch Batch;
            public Mesh Mesh;
            public int Drawn; // The revision of the batch in the mesh.
            public bool Growing; // Somebody is still lining a metre of it.
            // Where each cut begins, and last where the steps do. Whatever lies before the
            // first changed cut stays as it is.
            public readonly List<(int revision,int laid,int vertices,int indices,int bags,int sacks)> Starts = new(ChunkCuts+1);
            public readonly List<Vector2> Bags = new(32);
            public readonly List<(WallLayout.Part part,Matrix4x4 pose)> Sacks = new(48);
            public readonly List<Step> Steps = new();
        }

        int surveyed;
        readonly Battlefield field;
        readonly Transform parent;
        readonly Material material;
        internal Material Earth => material;
        readonly List<Stretch> stretches = new();
        readonly EarthMesh shape = new(8192);
        readonly List<(Vector2 a,Vector2 b,float width)> nearby = new();
        readonly List<(Vector2 at,Vector2 edge)> ribs = new();
        readonly List<(int first,int last)> exposed = new();
        readonly Dictionary<Vector2Int,List<FieldView.ContactShape>> parapets = new();
        readonly Color soil;

        public Trenchworks(Battlefield map, Transform root)
        {
            field = map;
            parent = root;
            soil = Landscape.FreshEarth(map);
            material = new Material(Resources.Load<Shader>("Field/Earthworks")) { name = "Earthworks" };
            material.SetTexture("_BaseMap",Resources.Load<Texture2D>(Vale.SurveyPath(map.Layout.Id)+"Ground"));
            material.SetTexture("_Crust",Resources.Load<Texture2D>("Field/Crust"));
            material.SetFloat("_Urban",map.Layout.Land.Desert ? 0 : 1);
        }

        public void Dispose()
        {
            foreach (var stretch in stretches) Object.Destroy(stretch.Mesh);
            Object.Destroy(material);
        }

        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        // What one frame may spend rebuilding trench meshes. At least one goes each frame.
        const double FrameMs = .6;

        // Rebuild what changed, nearest the camera first, within a frame's
        // share of time. The ground is already cut, so a stretch whose boards
        // and bags follow a frame or two later shows nothing missing.
        public void Update(Camera camera = null,int tick=int.MaxValue)
        {
            if (field.Banks is not { } banks) return;
            now=tick;
            foreach (var stretch in stretches)
            {
                if (!stretch.Growing) continue;
                for (int i=0;i<stretch.Starts.Count-1;i++)
                    if (stretch.Starts[i].laid!=Laid(stretch.Batch.Cuts[i])) stretch.Drawn=-1;
            }
            // A nearby cut can lift the ground under loose earth without touching the boards or posts.
            // Check one more brush radius beyond the survey, including the flat triangle under the foot.
            for (;surveyed<field.Cuts.Count;surveyed++)
            {
                var (a,b,_)=field.Cuts[surveyed];
                var margin=Vector2.one*Battlefield.CutRadius;
                var low=Vector2.Min(a,b)-margin;
                var high=Vector2.Max(a,b)+margin;
                foreach (var stretch in stretches)
                {
                    if (!stretch.Batch.Near(low,high)) continue;
                    for (int i=0;i<stretch.Starts.Count-1;i++)
                    {
                        var cut=stretch.Batch.Cuts[i];
                        if (Battlefield.DistanceToLine(cut.Mid,a,b)>cut.Reach+Battlefield.CutRadius) continue;
                        EarthMesh.Cut(stretch.Starts,i+1);
                        stretch.Drawn=-1;
                        break;
                    }
                }
            }
            while (stretches.Count<banks.Batches.Count)
            {
                var mesh=new Mesh { name="Trench works" };
                mesh.MarkDynamic();
                FieldView.AttachMesh(parent,mesh,material,"Trench works").shadowCastingMode=ShadowCastingMode.On;
                stretches.Add(new Stretch { Batch=banks.Batches[stretches.Count],Mesh=mesh });
            }
            var eye=camera ? camera.transform.position.Ground() : default;
            clock.Restart();
            do
            {
                Stretch next=null;
                float best=float.MaxValue;
                foreach (var stretch in stretches)
                {
                    if (stretch.Drawn==stretch.Batch.Revision) continue;
                    float d=(stretch.Batch.Cuts[0].A-eye).sqrMagnitude;
                    if (d>=best) continue;
                    best=d;
                    next=stretch;
                }
                if (next==null) return;
                Build(next,banks);
            }
            while (!camera || clock.Elapsed.TotalMilliseconds<FrameMs);
        }

        // How many pieces of a hand-dug metre are in place. Whoever opened it lines it from the floor up:
        // the boards underfoot, the walls, the posts, and the bags course by course.
        const int Pieces=30;
        const float Floored=.3f, Walled=.65f;
        int now=int.MaxValue;
        int Laid(Cut cut) => (int)(Pieces*Mathf.Clamp01((float)(((long)now-cut.Since)*Skirmish.Step/Laws.LiningSeconds)));
        static float Share(float laid,float from,float to) => Mathf.Clamp01((laid-from)/(to-from));

        static Revetment Style(uint seed, int bay)
        {
            float r = Roll(seed,bay,91);
            return r < .44f ? Revetment.Planks : r < .68f ? Revetment.Sheet : r < .88f ? Revetment.Wattle : Revetment.Earth;
        }

        // Palette, in sRGB, converted for the linear-space shader.
        // Pine after nine months outdoors reflects 29 % of the light (docs/FORMULAS.md). Walls, floor, steps and posts are cut from it.
        static readonly Color[] wood = { Rgb(175,143,103), Rgb(167,138,103), Rgb(180,147,103), Rgb(162,135,104), Rgb(175,146,110), Rgb(179,144,99) };
        static readonly Color[] sheets = { Rgb(116,112,104), Rgb(104,102,98), Rgb(132,90,60), Rgb(118,80,58), Rgb(96,92,86) };
        static readonly Color[] withies = { Rgb(104,88,64), Rgb(92,76,54), Rgb(114,98,72) };

        static Color Rgb(int r, int g, int b) => new Color(r/255f,g/255f,b/255f).linear;

        uint seed;
        int piece;

        // What a piece reflects, never how much light reaches it: sun, sky and shadow in the cut are the shader's.
        Color32 Tone(Color[] palette,float vary=.1f) => Tone(palette[(int)(Roll(seed,piece+1,7)*palette.Length)%palette.Length],vary);

        Color32 Tone(Color c,float vary=.1f) => c*(1-vary+2*vary*Roll(seed,++piece,13));

        Mesh buffered;

        void Build(Stretch stretch,TrenchBanks banks)
        {
            var mesh=stretch.Mesh;
            var cuts=stretch.Batch.Cuts;
            var starts=stretch.Starts;
            int from=0;
            while (from<starts.Count-1 && starts[from].revision==cuts[from].Revision && starts[from].laid==Laid(cuts[from])) from++;
            var (_,_,vertices,indices,laid,stacked)=starts.Count>0 ? starts[from] : default;
            // Consecutive metres usually extend the mesh still in these lists.
            if (vertices>0 && buffered!=mesh) shape.Read(mesh);
            shape.Keep(vertices,indices);
            // A new junction can remove part of a parapet. Retire the old
            // contacts together with the mesh, including its upper course.
            var laying=stretch.Bags;
            for (int j=laid;j<laying.Count;j++)
            {
                var point=laying[j];
                var cell=parapets[Vector2Int.FloorToInt(point)];
                for (int i=cell.Count-1;i>=0;i--)
                    if (cell[i].At.Equals(point)) { cell.RemoveAt(i); break; }
            }
            EarthMesh.Cut(laying,laid);
            EarthMesh.Cut(stretch.Sacks,stacked);
            if (starts.Count>0) EarthMesh.Cut(starts,from);
            var run=cuts[0].Run;
            seed=run.Seed;
            stretch.Growing=false;
            foreach (var cut in cuts) stretch.Growing|=Laid(cut)<Pieces;
            for (int i=from;i<=cuts.Count;i++)
            {
                starts.Add((i<cuts.Count ? cuts[i].Revision : 0,i<cuts.Count ? Laid(cuts[i]) : 0,shape.Points.Count,shape.Triangles.Count,laying.Count,stretch.Sacks.Count));
                if (i==cuts.Count) break;
                banks.Around(cuts[i],nearby);
                Segment(cuts[i],stretch);
            }
            foreach (var step in stretch.Steps)
                if (!banks.Steps.Contains(step) && treads.Remove(step)) TreadRevision++;
            stretch.Steps.Clear();
            foreach (var step in banks.Steps)
                if (step.Batch==stretch.Batch)
                {
                    stretch.Steps.Add(step);
                    Landing(step,run.Ring);
                }
            shape.Write(mesh);
            buffered=mesh;
            stretch.Drawn=stretch.Batch.Revision;
        }

        Vector3 Surface(Vector2 p, float offset) => p.World(field.RootHeight(p,offset));

        // The long edges of the slats follow the local grade.
        void Board(Vector2 a, Vector2 b, float offset)
        {
            var (start,end)=(Surface(a,offset),Surface(b,offset));
            var span = (end-start)*.5f;
            var side = Vector3.Cross(span,Vector3.up).normalized;
            Block((start+end)*.5f,span,Vector3.Cross(side,span).normalized*.016f,side*.055f,Tone(wood),Grain.Wood);
        }

        // One dug metre: floor, walls and banks, including the rounded end of the cut.
        void Segment(Cut cut,Stretch stretch)
        {
            var run=cut.Run;
            int i=cut.Key, last=run.Count-2;
            float laid=Laid(cut)/(float)Pieces, floor=Share(laid,0,Floored), wall=Share(laid,Floored,Walled), top=Share(laid,Walled,1);
            var (a,b)=(cut.A,cut.B);
            var bank=new BankSection(cut);
            var (dir,left)=(bank.Direction,bank.Left);
            if (cut.Entry.bank==default && (cut.Index>0 || run.Closed))
            {
                var incoming = (a-run[cut.Index == 0 ? last : cut.Index-1]).normalized;
                float outside = Mathf.Sign(Vector2.Dot(incoming,left));
                RoundBank(a,Vector2.Perpendicular(incoming)*outside,(incoming-dir).normalized,left*outside);
            }
            piece = i*977;
            int bay = cut.Bay;
            var style = run.Ring ? Revetment.Planks : Style(run.Seed,bay);

            // Duckboards on two runners, a few slats missing or knocked askew.
            var (floorStart,floorEnd)=(cut.Entry.floor,cut.Exit.floor);
            if (floorStart==default) floorStart=left;
            if (floorEnd==default) floorEnd=left;
            for (int side = -1; side <= 1 && floor>0; side += 2)
            {
                var p = Surface(a+floorStart*(side*.3f),.035f-Depth);
                var q = Surface(b+floorEnd*(side*.3f),.035f-Depth);
                var runner = Tone(wood);
                Course(p,q,Vector3.up*.03f,Vector3.up*.03f,floorStart.World(0)*.04f,floorEnd.World(0)*.04f,runner,Grain.Wood);
            }
            // They count from the start of the bay, however short the pieces are in which it was dug.
            const float slat = .25f;
            for (int s = Mathf.CeilToInt(cut.Along/slat-.5f); (s+.5f)*slat < cut.Along+bank.Length*floor; ++s)
            {
                int lot = bay*4099+s;
                if (Roll(seed,lot,200) < .05f) continue;
                float t = ((s+.5f)*slat-cut.Along)/bank.Length;
                var at = Vector2.Lerp(a,b,t);
                float skew = (Roll(seed,lot,300)-.5f)*.1f;
                var across = (Vector2.Lerp(floorStart,floorEnd,t)+dir*skew)*(FloorHalf-.08f);
                Board(at-across,at+across,.075f-Depth+Roll(seed,lot,400)*.012f);
            }

            bool frontBank=false, backBank=false;
            for (int side = -1; side <= 1; side += 2)
            {
                var outward = left*side;
                bool front = side == run.Front;
                // Two turns can consume the inside crest of a short chord.
                // Leave that bank bare instead of folding the wall back.
                float turn = bank.Turn*side;
                float span = bank.Span(side);
                if (span <= 0) continue;
                float room = turn < 0 ? span/-turn : float.PositiveInfinity;
                FindRibs(a,b,bank.Start*side,bank.End*side,span,nearby,ribs,exposed);
                foreach (var (first,final) in exposed)
                {
                    var (p,u)=ribs[first];
                    var (q,v)=ribs[final];
                    piece = (int)Hash(cut.Mid+outward*FloorHalf);
                    Wall(p,q,u,v,style,i,side,bay,cut.Along+Vector2.Dot(p-a,dir),wall);
                    for (int n = Mathf.CeilToInt((cut.Along-.01f)/PostGap); top>0 && n*PostGap < cut.Along+bank.Length-.01f; ++n)
                    {
                        float t = Mathf.InverseLerp(first,final,(n*PostGap-cut.Along)/bank.Length*(ribs.Count-1));
                        if (t > 0 && t < 1 || t == 0 && first == 0) Post(Vector2.Lerp(p,q,t),Vector2.Lerp(u,v,t));
                    }
                    Bank(first,final,room);
                    if (first!=0 || final!=ribs.Count-1) continue;
                    if (front) frontBank=true;
                    else backBank=true;
                }
            }
            // A bag rests on the ones before it.
            for (int k=0;k<cut.Bags.Count*top;k++) LayBag(cut.Bags[k],stretch);
            if (top>=1 && cut.BayStart && (!run.Ring || i%(Skirmish.PostRingSides/4)==1) && !run.Open(a,1.6f))
                Props(cut,bank,stretch,frontBank,backBank);
            if (run.Closed) return;
            // Where a neighbour digs towards him, the end stays open for him.
            if (cut.Index==0 && !run.Behind && !run.Open(a,.6f)) RoundBank(a,left,-dir,-left);
            if (cut.Index==last && !run.Ahead && !run.Open(b,.6f)) RoundBank(b,-left,dir,left);
        }

        const float PostGap=2; // The boards are four metres long and staggered by half.

        // The floor and crest have different runs around a bend. Interpolate
        // between their four actual heights, never a single slope for both ends.
        void Wall(Vector2 a, Vector2 b, Vector2 start, Vector2 end, Revetment style, int i, int side, int bay, float along, float raised)
        {
            var lowA = Surface(a+start*WallFoot,-Depth);
            var lowB = Surface(b+end*WallFoot,-Depth);
            var highA = Surface(a+start*WallHead,-.03f);
            var highB = Surface(b+end*WallHead,-.03f);
            var forward = (b-a).normalized.World(0);
            var (slopeA,slopeB)=(highA-lowA,highB-lowB);
            var (inA,inB)=(-start.World(0),-end.World(0));
            float length = Vector3.Dot((highB-highA+lowB-lowA)*.5f,forward);
            switch (style)
            {
                case Revetment.Planks:
                {
                    // A board now and then has gone, and the rest sag a little.
                    const int rows = 4;
                    // Boards come four metres long. They meet on a post, every second row two metres on.
                    const float board = 4;
                    int keyA=(int)Hash(a)*side, keyB=(int)Hash(b)*side;
                    for (int r = 0; r < rows*raised; ++r)
                    {
                        if (Roll(seed,i*7+side,520+r) < .07f) continue;
                        float t = (r+.5f)/rows;
                        // Sag and setback belong to the joint, too.
                        Vector3 Offset(int key, Vector3 inward)
                        {
                            float sag = (Roll(seed,key,540+r)-.5f)*.05f;
                            return inward*(.02f+Roll(seed,key,500+r)*.012f)+Vector3.up*sag;
                        }
                        var p = lowA+slopeA*t+Offset(keyA,inA);
                        var q = lowB+slopeB*t+Offset(keyB,inB);
                        float from = along+r%2*board*.5f, to = from+length;
                        for (int n = Mathf.FloorToInt((from+.01f)/board); n*board < to-.01f; ++n)
                        {
                            // A board keeps its colour, grain and lie from end to end, even across
                            // mesh boundaries or a missing neighbour. Its ends don't quite touch the next.
                            piece = side*(1+(bay*61+n)*rows+r);
                            var lie = Vector3.up*((Roll(seed,piece,19)-.5f)*.024f);
                            var plank = Tone(wood);
                            float first = Mathf.Max(0,(n*board+.005f-from)/length), final = Mathf.Min(1,((n+1)*board-.005f-from)/length);
                            Course(Vector3.Lerp(p,q,first)+lie,Vector3.Lerp(p,q,final)+lie,
                                Vector3.Lerp(slopeA,slopeB,first)*(.47f/rows),Vector3.Lerp(slopeA,slopeB,final)*(.47f/rows),
                                Vector3.Lerp(inA,inB,first)*.022f,Vector3.Lerp(inA,inB,final)*.022f,plank,Grain.Wood);
                        }
                    }
                    break;
                }
                case Revetment.Sheet:
                {
                    // Whole waves meet in a trough at both ends of every sheet.
                    var tint = Tone(sheets,.06f);
                    int ridges = 2*Mathf.Max(1,Mathf.RoundToInt(length/.15f));
                    var p = lowA+inA*.03f;
                    var q = p+slopeA*.97f;
                    for (int k = 1; k < ridges*raised+1; ++k)
                    {
                        float t = (float)k/ridges;
                        var shift = Vector3.Lerp(inA,inB,t)*(k%2 == 0 ? .03f : .058f);
                        var next = Vector3.Lerp(lowA,lowB,t)+shift;
                        var top = next+Vector3.Lerp(slopeA,slopeB,t)*.97f;
                        Panel(p,next,top,q,tint,(k-1)*length/ridges,t*length);
                        (p,q)=(next,top);
                    }
                    break;
                }
                case Revetment.Wattle:
                {
                    int stakes = Mathf.Max(1,Mathf.RoundToInt(length/.42f));
                    for (int k = 0; k < stakes && raised>0; ++k)
                    {
                        float t = (k+.5f)/stakes;
                        var slope = Vector3.Lerp(slopeA,slopeB,t);
                        var inward = Vector3.Cross(slope,forward).normalized;
                        var c = Vector3.Lerp(lowA,lowB,t)+slope*.52f+Vector3.Lerp(inA,inB,t)*.05f;
                        Block(c,slope*.56f,forward*.025f,inward*.025f,Tone(withies),Grain.Wood);
                    }
                    for (int r = 0; r < 6*raised; ++r)
                    {
                        float t = (r+.5f)/6;
                        var p = lowA+slopeA*t+inA*(.03f+.012f*Mathf.Sin(r*1.7f+i));
                        var q = lowB+slopeB*t+inB*(.03f+.012f*Mathf.Sin(r*1.7f+i+1));
                        var weave = Tone(withies,.16f);
                        Course(p,q,slopeA*.045f,slopeB*.045f,inA*.02f,inB*.02f,weave,Grain.Wood);
                    }
                    break;
                }
                default:
                    if (raised>0 && Roll(seed,i,600+side) < .4f)
                    {
                        var slope = (slopeA+slopeB)*.5f;
                        var c = (lowA+lowB+slope)*.5f+(inA+inB)*.02f;
                        Block(c,slope*.55f,forward*.03f,Vector3.Cross(slope,forward).normalized*.03f,Tone(withies),Grain.Wood);
                    }
                    break;
            }
        }

        void Post(Vector2 at, Vector2 outward)
        {
            // Posts lean with the wall and stand a hand above it.
            var foot = Surface(at+outward*(WallFoot-.04f),-Depth);
            var head = Surface(at+outward*(WallHead-.04f),.09f);
            var axis = (head-foot)*.5f;
            var mid = (foot+head)*.5f;
            var across = Vector3.Cross(axis,Vector3.up).normalized*.05f;
            var depth = Vector3.Cross(axis,across).normalized*.05f;
            Course(mid-across,mid+across,axis,axis,depth,depth,Tone(wood),Grain.Wood);
        }

        void LayBag(in Sack bag,Stretch stretch)
        {
            Stack(stretch.Sacks,seed,bag.At,(bag.Along*bag.Half).World(bag.Tilt),bag.Rise,bag.Width,bag.Piece);
            var p=bag.At.Ground();
            var key=Vector2Int.FloorToInt(p);
            if (!parapets.TryGetValue(key,out var cell)) parapets.Add(key,cell=new());
            cell.Add(new FieldView.ContactShape { At=p, Along=bag.Along, Half=bag.Half-bag.Width*.5f,
                Radius=bag.Width, Top=bag.At.y+bag.Rise, Grade=bag.Tilt/bag.Half });
            stretch.Bags.Add(p);
        }

        // The woven sacks of the drawn walls (WallLayout). Where a course is as deep as a sack is long,
        // they lie side by side across it.
        internal static void Stack(List<(WallLayout.Part part,Matrix4x4 pose)> sacks,uint seed,Vector3 at,Vector3 half,float rise,float width,int key)
        {
            const float length=WallLayout.Stretcher, breadth=WallLayout.BagWidth;
            float span=2*half.magnitude;
            var along=half.normalized;
            var across=Vector3.Cross(along,Vector3.up).normalized;
            var up=Vector3.Cross(across,along);
            int count=2*width>(length+breadth)*.5f ? Mathf.RoundToInt(span/breadth) : 1;
            for (int k=0;k<count;k++)
            {
                float turn=Roll(seed,key,31+3*k)<.5f ? -1 : 1;
                var x=(count>1 ? across*(2*width) : along*span)*(turn/length);
                var z=(count>1 ? -along*(span/count) : across*(2*width))*(turn/breadth);
                var pose=new Matrix4x4(x,up*(2*rise/WallLayout.BagThickness),z,at+half*((2*k+1f)/count-1));
                pose.m33=1;
                sacks.Add(((WallLayout.Part)(int)(Roll(seed,key,32+3*k)*WallLayout.Bags),pose));
            }
        }

        // Every sack that lies along the trenches within these planes.
        internal void Collect(Plane[] planes,System.Action<Bounds,List<(WallLayout.Part part,Matrix4x4 pose)>> draw)
        {
            foreach (var stretch in stretches)
            {
                if (stretch.Sacks.Count==0) continue;
                // Keep casting a shadow into the frame from just outside it.
                var box=stretch.Mesh.bounds;
                box.Expand(4);
                if (GeometryUtility.TestPlanesAABB(planes,box)) draw(box,stretch.Sacks);
            }
        }

        // Ease the toe onto the actual filled bags. Gaps, open junctions
        // and the bare back of the cut keep the ordinary earth height.
        internal float Support(Vector2 at,float floor)
        {
            if (parapets.Count==0) return floor;
            float height=floor;
            var cellAt=Vector2Int.FloorToInt(at);
            for (int y=cellAt.y-1;y<=cellAt.y+1;y++)
            for (int x=cellAt.x-1;x<=cellAt.x+1;x++)
            {
                if (!parapets.TryGetValue(new Vector2Int(x,y),out var cell)) continue;
                foreach (var bag in cell)
                {
                    var nearest=bag.Closest(at);
                    float d=(nearest-at).sqrMagnitude;
                    if (d>.16f) continue;
                    float top=bag.Top+bag.Grade*Vector2.Dot(nearest-bag.At,bag.Along);
                    if (top<=height) continue;
                    float t=Mathf.InverseLerp(.4f,bag.Radius,Mathf.Sqrt(d));
                    height=Mathf.Max(height,Mathf.SmoothStep(floor,top,t));
                }
            }
            return height;
        }

        // Bits of trench life at the start of some bays: a ladder up the back
        // wall, an ammunition crate, a shovel left in the parados, spare bags.
        void Props(Cut cut,in BankSection bank,Stretch stretch,bool frontBank,bool backBank)
        {
            int i=cut.Key;
            var a=cut.A;
            var dir=bank.Direction;
            piece=(int)Hash(a);
            var front=bank.Left*cut.Run.Front;
            var back=bank.Left*-cut.Run.Front;
            var forward = dir.World(0);
            if (backBank && Roll(seed,i,900) < .25f)
            {
                var at = a+dir*.6f;
                var foot = Surface(at+back*(FloorHalf-.16f),.05f-Depth);
                var head = Surface(at+back*(HeadHalf+.05f),.35f);
                var axis = head-foot;
                var depth = Vector3.Cross(axis.normalized,forward).normalized;
                for (int s = -1; s <= 1; s += 2)
                    Block((foot+head)*.5f+forward*(s*.21f),axis*.5f,forward*.025f,depth*.025f,Tone(wood),Grain.Wood);
                for (int k = 1; k <= 5; ++k)
                {
                    var c = Vector3.Lerp(foot,head,k/6f);
                    Block(c,forward*.21f,Vector3.up*.018f,depth*.018f,Tone(wood),Grain.Wood);
                }
            }
            if (frontBank && Roll(seed,i,901) < .2f)
            {
                var along = Rotate(dir,(Roll(seed,i,903)-.5f)*.5f);
                var c = Surface(a+dir*(.4f+Roll(seed,i,902)*.4f)+front*(FloorHalf-.32f),.27f-Depth);
                var side = Vector2.Perpendicular(along).World(0);
                Block(c,along.World(0)*.28f,Vector3.up*.17f,side*.17f,Tone(Rgb(84,90,62),.06f),Grain.Wood);
                Block(c+Vector3.up*.17f,along.World(0)*.29f,Vector3.up*.012f,side*.18f,Tone(Rgb(70,76,52),.04f),Grain.Wood);
            }
            if (backBank && Roll(seed,i,904) < .14f)
            {
                var spot = a+dir*.3f+back*(LipHalf-.1f);
                var lean = (Vector3.up+back.World(0)*.35f).normalized;
                var flat = Vector3.Cross(lean,forward).normalized;
                var blade = Surface(spot,LipRise+.05f);
                Block(blade+lean*.08f,lean*.14f,forward*.11f,flat*.01f,Tone(Rgb(92,94,92),.05f),Grain.Sheet);
                Block(blade+lean*.62f,lean*.42f,forward*.018f,flat*.018f,Tone(Rgb(132,104,70),.05f),Grain.Wood);
            }
            if (frontBank && Roll(seed,i,905) < .16f)
            {
                var at = a+dir*.9f+front*(FloorHalf-.25f);
                for (int k = 0; k < 3; ++k)
                {
                    float rise = .13f+(k == 2 ? .15f : 0);
                    var c = Surface(at+dir*(k == 2 ? .26f : k*.52f),rise-Depth);
                    var along = Rotate(dir,(Roll(seed,i,906+k)-.5f)*.4f);
                    Stack(stretch.Sacks,seed,c,along.World(0)*.25f,.075f,.15f,piece+k);
                }
            }
        }

        internal static float StationBase(Battlefield field,Vector2 center,Vector2 forward)
        {
            float height=field.Natural(center);
            var across=Vector2.Perpendicular(forward)*1.34f;
            var along=forward*1.1f;
            for (int i=-1;i<=1;i+=2)
            for (int j=-1;j<=1;j+=2)
                height=Mathf.Max(height,field.Natural(center+across*i+along*j)-.1f);
            return height;
        }

        // Record the boards when their mesh is built. A queued rebuild can lag behind the cut.
        readonly Dictionary<Step,(Vector2 step,float[] tops)> treads=new();
        internal int TreadRevision { get; private set; }

        internal bool TryTread(Vector2 point,out float top)
        {
            top=0;
            if (treads.Count==0) return false;
            foreach (var (stair,(step,tops)) in treads)
            {
                var delta=point-stair.Foot;
                float length2=step.sqrMagnitude;
                float along=Vector2.Dot(delta,step);
                if (along<0 || along>length2*tops.Length) continue;
                float across=Vector2.Dot(delta,Vector2.Perpendicular(step));
                if (across*across>LandingHalfWidth*LandingHalfWidth*length2) continue;
                top=tops[Mathf.Min(tops.Length-1,(int)(along/length2))];
                return true;
            }
            return false;
        }

        // Let a line across a landing sample each horizontal tread without joining the risers.
        internal bool TreadCrossings(Vector2 a,Vector2 b,List<float> splits)
        {
            if (treads.Count==0) return false;
            bool nearby=false;
            foreach (var (stair,(step,tops)) in treads)
            {
                float length2=step.sqrMagnitude;
                var (from,to)=(a-stair.Foot,b-stair.Foot);
                float u=Vector2.Dot(from,step)/length2, v=Vector2.Dot(to,step)/length2;
                if (Mathf.Max(u,v)<0 || Mathf.Min(u,v)>tops.Length) continue;
                var side=Vector2.Perpendicular(step);
                float x=Vector2.Dot(from,side), y=Vector2.Dot(to,side);
                float edge=LandingHalfWidth*Mathf.Sqrt(length2);
                if (Mathf.Max(x,y)<-edge || Mathf.Min(x,y)>edge) continue;
                nearby=true;
                if (x!=y)
                {
                    Add((-edge-x)/(y-x));
                    Add((edge-x)/(y-x));
                }
                if (u!=v)
                    for (int i=Mathf.Max(0,Mathf.CeilToInt(Mathf.Min(u,v)));i<=tops.Length && i<Mathf.Max(u,v);i++)
                        Add((i-u)/(v-u));
            }
            return nearby;

            void Add(float t)
            {
                if (t>0 && t<1) splits.Add(t);
            }
        }

        // Follow the deformed ground out of the trough, over the lip and
        // down to the foundation. Close the risers on the steeper steps.
        void Landing(Step stair,bool station)
        {
            var (foot,gun)=(stair.Foot,stair.Gun);
            piece=(int)Hash(foot);
            var d=stair.Sill-foot;
            int count=Mathf.CeilToInt(d.magnitude/.24f);
            var across=Vector2.Perpendicular(d).normalized.World(0)*LandingHalfWidth;
            var along=(d/(2*count)).World(0);
            var step=d/count;
            bool changed=!treads.TryGetValue(stair,out var stairs) || stairs.tops.Length!=count || stairs.step!=step;
            if (changed) treads[stair]=stairs=(step,new float[count]);
            const float halfThickness=.047f;
            float floor=field.DugHeight(foot,true);
            float last=floor+.08f;
            float deck=station ? StationBase(field,foot+d.normalized*Skirmish.PostRadius,d.normalized)+.13f : 0;
            float gunFloor=gun!=null ? field.Natural(gun.Center)+gun.Floor : 0;
            float gunRun=gun!=null ? Vector2.Distance(foot,gun.Doorway) : 0;
            var ahead=along.Ground();
            for (int i=0;i<count;i++)
            {
                var p=foot+d*((i+.5f)/count);
                float y;
                if (gun!=null)
                {
                    float t=Vector2.Distance(foot,p)/gunRun;
                    y=gunFloor+Mathf.Lerp(gun.DoorLift,0,t)-halfThickness;
                }
                else
                {
                    y=Mathf.Max(field.DugHeight(p,true),field.DugHeight(p+ahead,true))+.05f;
                    if (station) y=Mathf.Max(y,Mathf.Lerp(floor+.08f,deck,(i+1f)/count));
                }
                if (Mathf.Abs(y-last)>.1f)
                    Block(p.World((last+y)*.5f)-along,across,Vector3.up*(Mathf.Abs(y-last)*.5f),
                        along*.2f,Tone(wood),Grain.Wood);
                Block(p.World(y),across,Vector3.up*halfThickness,along,Tone(wood),Grain.Wood);
                changed|=stairs.tops[i]!=y+halfThickness;
                stairs.tops[i]=y+halfThickness;
                last=y;
            }
            if (changed) TreadRevision++;
        }

        // Split the arc at its outward bisector so even a full end cap never
        // interpolates between opposite directions through the centre of the cut.
        void RoundBank(Vector2 at, Vector2 start, Vector2 middle, Vector2 end)
        {
            float half = LipHalf*Vector2.Angle(start,middle)*Mathf.Deg2Rad;
            Arc(start,middle);
            Arc(middle,end);
            Debug.Assert(Vector2.Dot(start+end,middle)>=0);

            void Arc(Vector2 u,Vector2 v)
            {
                FindRibs(at,at,u,v,half,nearby,ribs,exposed);
                foreach (var (first,last) in exposed) Bank(first,last);
            }
        }

        // One continuous cross section from the damp wall behind the boards
        // through the broken lip to scattered earth on the ground.
        // Seed each section at its crest so adjoining chunks meet exactly.
        void Bank(int first,int last,float room=float.PositiveInfinity)
        {
            bool begun = false;
            // Two cuts share their edge. On the outside of a bend the earth lies as wide round the corner of the boards as
            // along them, and each cut has half of that arc. On the inside it draws in with the boards.
            var dir = (ribs[^1].at-ribs[0].at).normalized;
            float into = Vector2.Dot(ribs[0].edge,dir), outOf = -Vector2.Dot(ribs[^1].edge,dir);
            for (int i = first; i <= last; ++i)
            {
                bool joint = i == first || i == last;
                var (at,outwards) = ribs[i];
                var next = ribs[i==first ? i+1 : i-1];
                float t = i/(ribs.Count-1f);
                var beyond = outwards-dir*Vector2.Dot(outwards,dir)+dir*(Mathf.Max(0,into)*(1-t)-Mathf.Max(0,outOf)*t);
                // Inside a bend one of the two can have less room, so there the foot draws in to the lip.
                float taper = joint && Vector2.Dot(outwards-next.edge,at-next.at) <= 0 ? Mathf.InverseLerp(1.036f,1,outwards.magnitude) : 1;
                const int turns = 3;
                bool starts = i == 0 && into < -.001f, ends = i == ribs.Count-1 && outOf < -.001f;
                for (int turn = starts ? turns : 0; turn > 0; --turn) Rib(at,outwards,Turned(turn),next,taper,turn == turns);
                Rib(at,outwards,beyond,next,taper,joint && !starts && !ends);
                for (int turn = 1; ends && turn <= turns; ++turn) Rib(at,outwards,Turned(turn),next,taper,turn == turns);

                Vector2 Turned(int turn) => Vector2.Lerp(beyond,outwards,turn/(float)turns).normalized;
            }

            void Rib(Vector2 at,Vector2 outwards,Vector2 beyond,(Vector2 at,Vector2 edge) next,float taper,bool end)
            {
                var normal = beyond.World(0).normalized;
                var rim = at+outwards*LipHalf;
                var up = field.BedNormal(rim);
                int key = (int)Hash(rim);
                float grain = Roll(seed,key,761);
                var earth = soil*(.68f+grain*.64f);
                int k = shape.Points.Count;
                Point(FloorHalf-.03f,-Depth-.04f,up*.4f-normal,earth);
                Point(HeadHalf-.04f+Roll(seed,key,762)*.04f,Roll(seed,key,763)*.06f-.09f,up-normal,earth);
                var lip=Crest(seed,key);
                Point(lip.width,lip.height,up,earth);
                // The world-space crest belongs to both cuts, including the round of an end.
                float loose=Mathf.Min(room,DrawnSpill*Embankment.Spread(seed,(uint)key,rim.x,rim.y))*taper;
                // A parallel cut can take just the outer foot of an intact bank.
                if (loose>0 && !Uncut(Out(LipHalf+loose),nearby)) loose=0;
                Spoil(.35f,.5f*(lip.height-LipRise),Color.Lerp(earth,soil,.5f));
                Spoil(.75f,0,soil);
                Spoil(1,0,soil);

                void Spoil(float share,float uneven,Color shade)
                {
                    float width=LipHalf+share*loose;
                    Point(width,Battlefield.SpoilHeight(width)+uneven,up+normal*.3f*share,shade,share);
                }

                Vector2 Out(float width) => at+outwards*Mathf.Min(width,TopHalf)+beyond*Mathf.Max(0,width-TopHalf);

                void Point(float width, float height, Vector3 facing, Color shade, float share=0)
                {
                    // A tight bend shortens the run, but the earth still thins to nothing.
                    shade.a=share==0 ? 0 : EarthMesh.Bare(Battlefield.SpoilHeight(LipHalf+share*DrawnSpill));
                    var p=Out(width);
                    var point=Surface(p,height);
                    // Clear the flat ground triangles inside the bank, then meet them at the toe.
                    if (share==1) point.y=field.DugHeight(p);
                    else if (share>0) point.y=Mathf.Max(point.y,field.DugHeight(p))+.03f;
                    shape.Add(point,facing.normalized,shade,new Vector2(grain+width,(float)Grain.Packed));
                }

                // The neighbouring half of an arc can itself be cut away.
                if (end)
                {
                    var past=(rim-next.at-next.edge*LipHalf).World(0);
                    shape.Quad(k,k+1,k+2,k+5,past);
                    shape.Quad(k+2,k+3,k+4,k+5,past);
                }
                if (!begun) { begun = true; return; }
                // The outer slope can be much wider at one end. Split it
                // across the short diagonal to avoid a twisted sliver.
                var points = shape.Points;
                for (int j = 0; j < 5; ++j)
                {
                    int a = k-6+j, b = k+j;
                    if ((points[a]-points[b+1]).sqrMagnitude > (points[b]-points[a+1]).sqrMagnitude) Slope(b,b+1,a+1,a);
                    else Slope(a,b,b+1,a+1);
                }
            }

            void Slope(int a,int b,int c,int d)
            {
                // Quad winds both triangles together. A fold hides the second one.
                var points=shape.Points;
                var diagonal=points[c]-points[a];
                Debug.Assert(Vector3.Cross(points[b]-points[a],diagonal).y*
                    Vector3.Cross(diagonal,points[d]-points[a]).y>=0);
                shape.Quad(a,b,c,d,Vector3.up);
            }
        }

        // A box from its centre and three half-extent vectors.
        void Block(Vector3 c, Vector3 x, Vector3 y, Vector3 z, Color32 tint, Grain kind)
        {
            Side(c+x,y,z,x);
            Side(c-x,y,z,-x);
            Side(c+y,x,z,y);
            Side(c-y,x,z,-y);
            Side(c+z,x,y,z);
            Side(c-z,x,y,-z);

            void Side(Vector3 at, Vector3 u, Vector3 v, Vector3 facing) =>
                Face(at-u-v,at-u+v,at+u+v,at+u-v,u,v,facing.normalized,tint,kind);
        }

        // Each end of a course has its own slope and mitre. Its six faces
        // still use the box grain, but their normals come from the cut edges.
        void Course(Vector3 a, Vector3 b, Vector3 upA, Vector3 upB, Vector3 depthA, Vector3 depthB,
            Color32 tint, Grain kind)
        {
            var a0 = a-upA-depthA; var a1 = a+upA-depthA;
            var a2 = a+upA+depthA; var a3 = a-upA+depthA;
            var b0 = b-upB-depthB; var b1 = b+upB-depthB;
            var b2 = b+upB+depthB; var b3 = b-upB+depthB;
            Side(a0,a1,a2,a3,a-b);
            Side(b0,b1,b2,b3,b-a);
            Side(a0,a1,b1,b0,-depthA-depthB);
            Side(a3,a2,b2,b3,depthA+depthB);
            Side(a1,a2,b2,b1,upA+upB);
            Side(a0,a3,b3,b0,-upA-upB);

            void Side(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 facing)
            {
                var n = Vector3.Cross(r-p,s-q).normalized;
                if (Vector3.Dot(n,facing)<0) n = -n;
                Face(p,q,r,s,(s-p)*.5f,(q-p)*.5f,n,tint,kind);
            }
        }

        // Grain lines run along the longer side, so the pattern varies across the shorter one.
        void Face(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 u, Vector3 v, Vector3 n, Color32 tint, Grain kind)
        {
            float g = Roll(seed,piece,17)*3;
            bool wide = u.sqrMagnitude >= v.sqrMagnitude;
            var run = (wide ? u : v).normalized;
            float span = (wide ? v : u).magnitude;
            int k = Corner(p,false);
            Corner(q,wide); Corner(r,true); Corner(s,!wide);
            shape.Quad(k,k+1,k+2,k+3,n);

            int Corner(Vector3 at, bool far) => shape.Add(at,n,tint,
                new Vector2(far ? g+span : g-span,kind==Grain.Wood ? Vector3.Dot(at,run)+11*g-4096 : (float)kind));
        }

        // Thin sheet: both faces, each lit from its own side.
        void Panel(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color32 tint, float from, float to)
        {
            var n = Vector3.Cross(p1-p0,p3-p0).normalized;
            Vector2 g0 = new(from,(float)Grain.Sheet), g1 = new(to,(float)Grain.Sheet);
            int k = shape.Add(p0,n,tint,g0);
            shape.Add(p1,n,tint,g1); shape.Add(p2,n,tint,g1); shape.Add(p3,n,tint,g0);
            shape.Quad(k,k+1,k+2,k+3,n);
            shape.Add(p0,-n,tint,g0); shape.Add(p3,-n,tint,g0); shape.Add(p2,-n,tint,g0); shape.Add(p1,-n,tint,g0);
            shape.Quad(k+4,k+5,k+6,k+7,-n);
        }
    }
}
