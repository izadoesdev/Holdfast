using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // What a covering is made of decides how it breaks (Structure.WallHit.OnRoof).
        internal enum Covering { Tiles, Sheet, Boards, Slab, Earth }

        static Covering CoveringOf(int tile,bool desert) => (Finish)tile switch
        {
            Finish.Clay => Covering.Tiles,
            Finish.Roof or Finish.Zinc or Finish.Cargo or Finish.Steel or Finish.Alloy or Finish.Rust or Finish.Trim => Covering.Sheet,
            Finish.Plank or Finish.Wood or Finish.Timber or Finish.Log or Finish.Decking or Finish.Straw => Covering.Boards,
            _ => desert ? Covering.Earth : Covering.Slab
        };

        // The roof around one hole as the player sees it, in the space of the house as it is drawn.
        internal sealed class RoofSkin
        {
            const float Apart=1; // A hatch, chimney or balcony that far above or below the covering is not part of it.
            readonly List<(Vector3 a,Vector3 b,Vector3 c,Vector3 normal,int tile)> faces=new();
            Vector3 middle;
            Vector2 fall; // Metres it drops for each metre along x and z.
            internal int Tile { get; private set; }
            internal float Depth { get; private set; }
            internal Vector3 Normal { get; private set; }

            // The faces that look up, by the half metre they lie over. Every lump and tile around a hole asks for its height.
            const int Side=24;
            readonly List<int>[] over=System.Array.ConvertAll(new int[Side*Side],_ => new List<int>());
            static int Column(float at) => Mathf.Clamp((int)(2*at+Side/2),0,Side-1);

            internal void Clear()
            {
                faces.Clear();
                foreach (var cell in over) cell.Clear();
            }

            internal void Add(Vector3 a,Vector3 b,Vector3 c,int tile)
            {
                var across=Vector3.Cross(b-a,c-a);
                float size=across.magnitude;
                if (size<=1e-7f || Mathf.Abs(across.y)<=.2f*size) return;
                if (across.y>0)
                {
                    const float Seam=.01f;
                    var (low,high)=(Vector3.Min(a,Vector3.Min(b,c)),Vector3.Max(a,Vector3.Max(b,c)));
                    for (int x=Column(low.x-Seam);x<=Column(high.x+Seam);x++)
                        for (int z=Column(low.z-Seam);z<=Column(high.z+Seam);z++) over[x*Side+z].Add(faces.Count);
                }
                faces.Add((a,b,c,across/size,tile));
            }

            // Whether there is a covering at that point at all. It may have gone with the corner that the house lost.
            internal bool Find(Vector3 at)
            {
                (middle,fall)=(at,default);
                if (!Top(at.Ground(),out var y,out var normal)) return false;
                middle.y=y;
                fall=new Vector2(normal.x,normal.z)/normal.y;
                Normal=normal;
                float under=float.NegativeInfinity;
                foreach (var (a,b,c,n,_) in faces)
                    if (n.y<0 && Height(a,b,c,at.Ground()) is float low && low<y-.01f) under=Mathf.Max(under,low);
                Depth=Mathf.Clamp(y-under,.12f,.34f);
                return true;
            }

            internal bool Top(Vector2 at,out float height,out Vector3 normal)
            {
                float hoped=middle.y-Vector2.Dot(at-middle.Ground(),fall), best=Apart;
                (height,normal)=(0,Vector3.up);
                bool found=false;
                foreach (int i in over[Column(at.x)*Side+Column(at.y)])
                {
                    var (a,b,c,n,tile)=faces[i];
                    if (Height(a,b,c,at) is not float y || Mathf.Abs(y-hoped)>=best) continue;
                    (best,height,normal,found)=(Mathf.Abs(y-hoped),y,n,true);
                    Tile=tile;
                }
                return found;
            }

            static float? Height(Vector3 a,Vector3 b,Vector3 c,Vector2 p)
            {
                float whole=(b.x-a.x)*(c.z-a.z)-(c.x-a.x)*(b.z-a.z);
                float u=((p.x-a.x)*(c.z-a.z)-(c.x-a.x)*(p.y-a.z))/whole, v=((b.x-a.x)*(p.y-a.z)-(p.x-a.x)*(b.z-a.z))/whole;
                const float Seam=-.0005f;
                return u>=Seam && v>=Seam && u+v<=1-Seam ? a.y+u*(b.y-a.y)+v*(c.y-a.y) : null;
            }
        }

        // One bomb's hole. Its middle and half its width are those of the rules, and the edge follows the courses.
        internal struct RoofHole
        {
            internal Vector3 At;
            internal float Half,Bottom;
            internal bool Opened,Laid,AlongX; // Which way the courses run.
            internal Covering Covering;
            internal int Tile,Seed,Lands; // The tick its pieces reach the ground.
            internal float Depth;
            internal Vector3 Normal;
            internal const int Courses=5;
            internal const float Least=.12f; // The damage that opens it (Structure.WallHit.Opened).
            internal const float Wide=1.44f; // Structure.WallHit.Opening

            // Tiles hang on battens, mud lies on mats and beams, and concrete spalls off its bars. That shows around the hole.
            internal bool Layered => Covering is Covering.Tiles or Covering.Earth or Covering.Slab;

            // Metres that the soot goes. Clay and concrete don't burn.
            internal float Sooty => !Opened ? .55f : Covering is Covering.Earth or Covering.Slab ? .8f : 1.8f;

            internal RoofHole Cut()
            {
                var hole=this;
                hole.Laid=true;
                return hole;
            }

            // The same number for the same tile in every picture and on every machine.
            internal float Chance(int what)
            {
                uint h=(uint)(Seed*7919+what*104729)*2654435761u;
                h^=h>>15; h*=2246822519u; h^=h>>13;
                return (h&0xffffff)/16777216f;
            }

            internal float Range(int what,float low,float high) => Mathf.Lerp(low,high,Chance(what));

            // A place in the hole's own plan: along its courses, and across them down the slope.
            internal Vector2 Plan(float along,float across) =>
                At.Ground()+(AlongX ? new Vector2(along,across) : new Vector2(across,along));

            // The row of tiles or strip of slab that is missing there. Its ends vary by a few centimetres.
            internal Rect Course(int i,float beyond)
            {
                float wide=2*Half/Courses, low=-Half+i*wide;
                float left=-Half-beyond-Range(i*2,-.05f,.05f), right=Half+beyond+Range(i*2+1,-.05f,.05f);
                var a=Plan(left,low);
                var b=Plan(right,low+wide);
                return Rect.MinMaxRect(a.x,a.y,b.x,b.y);
            }

            // Where only the tiles have gone from around it, the courses above and below it included.
            internal Rect Bare(int i)
            {
                float wide=2*Half/Courses, low=-Half+i*wide;
                // Tiles go by whole courses. Mud and concrete break away in a round.
                bool round=Covering!=Covering.Tiles && (i<0 || i>=Courses);
                float from=round ? -.75f*Half : .1f, to=round ? -.2f*Half : .46f;
                var a=Plan(-Half-Range(20+2*i,from,to),low);
                var b=Plan(Half+Range(21+2*i,from,to),low+wide);
                return Rect.MinMaxRect(a.x,a.y,b.x,b.y);
            }

            // Where that row begins and ends, from the middle of the hole.
            internal (float left,float right) Ends(int i)
            {
                var bare=Bare(i);
                return AlongX ? (bare.xMin-At.x,bare.xMax-At.x) : (bare.yMin-At.z,bare.yMax-At.z);
            }

            // Whatever stood on that piece of roof goes with it.
            internal Bounds Gap(Rect plan)
            {
                const float Over=6;
                var gap=new Bounds();
                gap.SetMinMax(new Vector3(plan.xMin,Bottom,plan.yMin),new Vector3(plan.xMax,At.y+Over,plan.yMax));
                return gap;
            }

            internal bool Covers(Vector2 p,float margin) =>
                Opened && Mathf.Abs(p.x-At.x)<Half-margin && Mathf.Abs(p.y-At.z)<Half-margin;
        }

        readonly RoofSkin roofSkin=new();
        readonly List<Bounds> wallCuts=new(), roofCuts=new();

        // What the walls lose, in the space of the house as it is drawn. A hole in the roof takes a gable along above the eaves.
        void Openings(Structure house)
        {
            const float Wall=.5f; // Further in from the outer face there is nothing above the eaves but the roof.
            wallCuts.Clear();
            for (int i=0;i<house.FractureCount;i++)
            {
                var hit=house.Fracture(i);
                if (!hit.Opened) continue;
                var gap=hit.Opening(house);
                gap.center=gap.center.Mirrored();
                if (hit.OnRoof)
                {
                    gap.min=new Vector3(gap.min.x,Mathf.Max(gap.min.y,house.Eaves),gap.min.z);
                    if (Mathf.Max(Mathf.Abs(gap.center.x)+gap.extents.x-house.Half.x,Mathf.Abs(gap.center.z)+gap.extents.z-house.Half.y)<-Wall) continue;
                }
                if (gap.min.y<gap.max.y) wallCuts.Add(gap);
            }
        }

        // Cuts the part that the cutter holds, and lays the broken edges on the covering itself.
        bool TearRoof(Building b,bool covering,Matrix4x4 back,Fittings standing)
        {
            var holes=b.TornRoof;
            roofCuts.Clear();
            if (holes.TrueForAll(hole => hole.Laid)) return false;
            standing.Rip(holes);
            if (b.Rags.Remove(standing,out var rags)) cutter.Drop(rags.from,rags.to);
            foreach (var hole in holes)
                for (int i=0;hole.Opened && !hole.Laid && i<RoofHole.Courses;i++) roofCuts.Add(hole.Gap(hole.Course(i,0)));
            int through=roofCuts.Count;
            if (covering)
                foreach (var hole in holes)
                    for (int i=-1;hole.Opened && !hole.Laid && hole.Layered && i<=RoofHole.Courses;i++) roofCuts.Add(hole.Gap(hole.Bare(i)));
            bool cut=cutter.Cut(roofCuts,through,standing,holes);
            kit.Start(DistrictGrid(b.Data));
            if (covering) DressHoles(b.Data,holes);
            int dressed=kit.Points.Count;
            standing.Hang(kit,holes);
            if (kit.Points.Count==0) return cut;
            int from=cutter.Join(kit,back);
            if (kit.Points.Count>dressed) b.Rags.Add(standing,(from+dressed,from+kit.Points.Count));
            return true;
        }

        // Chimneys, tanks, vents and whatever else stands on a roof as a piece of its own.
        internal sealed class Fittings
        {
            internal int[] Of; // Of each corner of the model, or -1. Cloths count down from Cloth.
            internal const int Cloth=-2;
            internal readonly List<Bounds> Boxes=new();
            readonly List<Awning> awnings=new();

            internal bool Torn(int name) => awnings[Cloth-name].Torn;

            internal void Rip(List<RoofHole> holes)
            {
                foreach (var awning in awnings) awning.Torn=holes.Exists(hole => awning.Reached(hole));
            }

            internal void Hang(Blockwork kit,List<RoofHole> holes)
            {
                foreach (var awning in awnings) if (awning.Torn) awning.Hang(kit,holes);
            }

            internal Fittings(Mesh mesh,Matrix4x4 place)
            {
                const float Across=2.6f, Thick=.4f; // A sheet or a ridge tile is thinner and belongs to the covering.
                var points=mesh.vertices;
                var faces=mesh.triangles;
                var uv=mesh.uv;
                var joined=new int[points.Length];
                var at=new Dictionary<Vector3Int,int>(points.Length);
                for (int i=0;i<points.Length;i++)
                {
                    points[i]=place.MultiplyPoint3x4(points[i]);
                    joined[i]=i;
                    var millimetre=Vector3Int.RoundToInt(points[i]*1000);
                    if (!at.TryAdd(millimetre,i)) joined[i]=at[millimetre];
                }
                int Root(int i)
                {
                    while (joined[i]!=i) i=joined[i]=joined[joined[i]];
                    return i;
                }
                for (int i=0;i<faces.Length;i+=3)
                {
                    int a=Root(faces[i]);
                    joined[Root(faces[i+1])]=a;
                    joined[Root(faces[i+2])]=a;
                }
                var boxes=new Bounds[points.Length];
                var known=new bool[points.Length];
                for (int i=0;i<points.Length;i++)
                {
                    int root=Root(i);
                    if (known[root]) boxes[root].Encapsulate(points[i]);
                    else (boxes[root],known[root])=(new Bounds(points[i],Vector3.zero),true);
                }
                // How thick a piece is from top to bottom: its volume over its plan.
                var volume=new float[points.Length];
                var plan=new float[points.Length];
                for (int i=0;i<faces.Length;i+=3)
                {
                    int root=Root(faces[i]);
                    var middle=boxes[root].center;
                    Vector3 a=points[faces[i]]-middle, b=points[faces[i+1]]-middle, c=points[faces[i+2]]-middle;
                    volume[root]+=Vector3.Dot(a,Vector3.Cross(b,c))/6;
                    plan[root]+=Mathf.Abs(Vector3.Cross(b-a,c-a).y)/4;
                }
                // Hoops, a lid, legs and the tank they belong to are pieces that touch.
                var small=new List<int>();
                for (int i=0;i<points.Length;i++)
                    if (known[i] && boxes[i].size.x<Across && boxes[i].size.z<Across) small.Add(i);
                small.Sort((a,b) => boxes[b].size.y.CompareTo(boxes[a].size.y));
                var named=new Dictionary<int,int>();
                foreach (int piece in small)
                {
                    var box=boxes[piece];
                    var near=new Bounds(box.center,box.size+.06f*Vector3.one);
                    int home=-1;
                    for (int k=0;k<Boxes.Count && home<0;k++)
                    {
                        if (!Boxes[k].Intersects(near)) continue;
                        var both=Boxes[k];
                        both.Encapsulate(box);
                        if (both.size.x<Across && both.size.z<Across) (home,Boxes[k])=(k,both);
                    }
                    if (home<0 && Mathf.Abs(volume[piece])>Thick*plan[piece])
                    {
                        home=Boxes.Count;
                        Boxes.Add(box);
                    }
                    if (home>=0) named.Add(piece,home);
                }
                // A cloth is a wide sheet with a face on both sides and nothing between them.
                const float Smallest=.6f, Thin=.003f;
                for (int i=0;i<points.Length;i++)
                {
                    if (!known[i] || named.ContainsKey(i) || plan[i]<Smallest || Mathf.Abs(volume[i])>Thin*plan[i] ||
                        Mathf.Min(boxes[i].size.x,boxes[i].size.z)<Smallest) continue;
                    var awning=new Awning(boxes[i]);
                    for (int k=0;k<faces.Length;k+=3)
                        if (Root(faces[k])==i) awning.Add(points,uv,faces[k],faces[k+1],faces[k+2]);
                    if (!awning.Stretch()) continue;
                    named.Add(i,Cloth-awnings.Count);
                    awnings.Add(awning);
                }
                Of=new int[points.Length];
                for (int i=0;i<points.Length;i++) Of[i]=named.TryGetValue(Root(i),out int name) ? name : -1;
            }
        }

        // A sunshade over a roof. It is held along two opposite edges. A bomb tears it into ribbons between them, and each
        // ribbon that it cut hangs down from the edge that still holds it, its end burnt.
        internal sealed class Awning
        {
            readonly List<(Vector3 a,Vector3 b,Vector3 c,Vector2 ua,Vector2 ub,Vector2 uc)> weave=new(); // The upper side.
            readonly Bounds box;
            readonly int[] last=new int[2]; // The face that the last point of each side of a ribbon lay on. The next one lies near it.
            bool alongX; // Which way the ribbons run.
            internal bool Torn;

            internal Awning(Bounds box) => this.box=box;

            internal void Add(Vector3[] points,Vector2[] uv,int a,int b,int c)
            {
                if (Vector3.Cross(points[b]-points[a],points[c]-points[a]).y>0)
                    weave.Add((points[a],points[b],points[c],uv[a],uv[b],uv[c]));
            }

            // It sags between the edges that hold it, so those two are the higher ones.
            internal bool Stretch()
            {
                float Mean(bool x)
                {
                    float sum=0; int n=0;
                    for (int side=0;side<2;side++)
                        for (int i=1;i<8;i++)
                        {
                            alongX=x;
                            float across=Mathf.Lerp(First.x,Last.x,i/8f), along=side==0 ? First.y+.004f : Last.y-.004f;
                            if (!At(side,across,along,out var y,out _)) continue;
                            sum+=y; n++;
                        }
                    return n<8 ? float.MinValue : sum/n;
                }
                float ends=Mean(true), sides=Mean(false);
                alongX=ends>=sides;
                return Mathf.Max(ends,sides)>float.MinValue;
            }

            // Across the ribbons, and along them.
            Vector2 First => alongX ? new(box.min.z,box.min.x) : new(box.min.x,box.min.z);
            Vector2 Last => alongX ? new(box.max.z,box.max.x) : new(box.max.x,box.max.z);
            Vector2 Middle(in RoofHole hole) => alongX ? new(hole.At.z,hole.At.x) : new(hole.At.x,hole.At.z);

            // Metres around the bomb in which no cloth is left. One that made no hole only went through it.
            static float Blown(in RoofHole hole) => hole.Opened ? 2.1f*hole.Half : .3f;

            internal bool Reached(in RoofHole hole)
            {
                float reach=Blown(hole);
                return box.SqrDistance(hole.At.Ground().World(box.center.y))<reach*reach;
            }

            bool At(int side,float across,float along,out float height,out Vector2 thread)
            {
                var p=alongX ? new Vector2(along,across) : new Vector2(across,along);
                for (int i=0;i<=2*weave.Count;i++)
                {
                    int k=last[side]+((i&1)==0 ? -i/2 : (i+1)/2);
                    if (k<0 || k>=weave.Count) continue;
                    var (a,b,c,ua,ub,uc)=weave[k];
                    float whole=(b.x-a.x)*(c.z-a.z)-(c.x-a.x)*(b.z-a.z);
                    float u=((p.x-a.x)*(c.z-a.z)-(c.x-a.x)*(p.y-a.z))/whole, v=((b.x-a.x)*(p.y-a.z)-(p.x-a.x)*(b.z-a.z))/whole;
                    const float Seam=-.002f;
                    if (!(u>=Seam && v>=Seam && u+v<=1-Seam)) continue;
                    last[side]=k;
                    (height,thread)=(a.y+u*(b.y-a.y)+v*(c.y-a.y),ua+u*(ub-ua)+v*(uc-ua));
                    return true;
                }
                (height,thread)=(0,default);
                return false;
            }

            internal void Hang(Blockwork kit,List<RoofHole> holes)
            {
                var (low,high)=(First,Last);
                var luck=holes[0];
                int n=0;
                for (float left=low.x+.002f;left<high.x-.03f;n++)
                {
                    float right=Mathf.Min(high.x-.002f,left+luck.Range(2000+n,.18f,.46f));
                    if (high.x-right<.07f) right=high.x-.002f;
                    // Where this ribbon is cut. What is left between two cuts has nothing to hold it.
                    float from=high.y, to=low.y, middle=.5f*(left+right);
                    foreach (var hole in holes)
                    {
                        var at=Middle(hole);
                        float reach=Blown(hole)*hole.Range(2060+n,.76f,1.16f), aside=middle-at.x;
                        if (Mathf.Abs(aside)>=reach) continue;
                        float half=Mathf.Sqrt(reach*reach-aside*aside);
                        (from,to)=(Mathf.Min(from,at.y-half),Mathf.Max(to,at.y+half));
                    }
                    if (from>=to) Ribbon(kit,holes,n,left,right,low.y,high.y,1,false);
                    else
                    {
                        if (from-low.y>.1f) Ribbon(kit,holes,n,left,right,low.y,from,1,true);
                        if (high.y-to>.1f) Ribbon(kit,holes,n,left,right,high.y,to,-1,true);
                    }
                    left=right;
                }
            }

            // From the edge that holds it to its end. One that isn't cut stays where it was.
            void Ribbon(Blockwork kit,List<RoofHole> holes,int n,float left,float right,float edge,float end,int way,bool cut)
            {
                const float Step=.15f, Char=.08f;
                var hole=holes[0];
                int luck=2120+2*n+(way+1)/2;
                float whole=Mathf.Abs(end-edge);
                // The beam it was tied to has gone too.
                if (cut)
                    foreach (var gap in holes)
                        if (gap.Covers(alongX ? new Vector2(edge,.5f*(left+right)) : new Vector2(.5f*(left+right),edge),-.05f)) return;
                float deck=float.MinValue;
                foreach (var gap in holes) deck=Mathf.Max(deck,gap.At.y+.03f);
                float down=hole.Range(luck+60,48,100), sway=hole.Range(luck+120,-.16f,.16f), slant=hole.Range(luck+180,-.16f,.16f)*Mathf.Min(whole,.6f);
                int rows=Mathf.Max(2,Mathf.CeilToInt(whole/Step))+(cut ? 1 : 0);
                System.Span<Vector3> last=stackalloc Vector3[2];
                System.Span<Vector2> woven=stackalloc Vector2[2];
                System.Span<Vector3> next=stackalloc Vector3[2];
                System.Span<Vector2> weft=stackalloc Vector2[2];
                System.Span<Vector2> run=stackalloc Vector2[2]; // How far each side has come: along, and up.
                for (int row=0;row<=rows;row++)
                {
                    bool burnt=cut && row==rows;
                    for (int side=0;side<2;side++)
                    {
                        float across=side==0 ? left : right, length=whole+(cut ? side==0 ? slant : -slant : 0);
                        float gone=!cut ? length*row/rows : burnt ? length : (length-Char)*row/(rows-1);
                        float before=row==0 ? 0 : !cut ? length*(row-1)/rows : burnt ? length-Char : (length-Char)*(row-1)/(rows-1);
                        float along=edge+way*Mathf.Clamp(gone,.004f,Mathf.Abs(Last.y-First.y)-.004f);
                        if (!At(side,across,along,out float height,out weft[side])) return;
                        if (!cut) { next[side]=Place(across,along,height); continue; }
                        if (row==0) run[side]=new Vector2(along,height);
                        else
                        {
                            float bend=Mathf.Deg2Rad*Mathf.Lerp(12,down,Mathf.SmoothStep(0,1,.5f*(gone+before)/.34f)), piece=gone-before;
                            run[side]+=piece*new Vector2(way*Mathf.Cos(bend),-Mathf.Sin(bend));
                            if (run[side].y<deck) run[side]=new Vector2(run[side].x+.8f*way*(deck-run[side].y),deck+.01f*row);
                        }
                        float narrow=(side==0 ? 1 : -1)*.07f*(right-left)*gone/length;
                        next[side]=Place(across+narrow+sway*gone*gone,run[side].x,run[side].y);
                    }
                    if (row>0) Weave(kit,last[0],last[1],next[1],next[0],woven[0],woven[1],weft[1],weft[0],burnt);
                    next.CopyTo(last);
                    weft.CopyTo(woven);
                }
            }

            Vector3 Place(float across,float along,float height) => alongX ? new(along,height,across) : new(across,height,along);

            static void Weave(Blockwork kit,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector2 ua,Vector2 ub,Vector2 uc,Vector2 ud,bool burnt)
            {
                if (burnt)
                {
                    var soot=kit.Cell(Finish.Night);
                    (ua,ub,uc,ud)=(soot.min,new(soot.xMax,soot.y),soot.max,new(soot.x,soot.yMax));
                }
                var n=Vector3.Cross(b-a,c-a).normalized;
                Vector4 along=(b-a).normalized;
                along.w=1;
                kit.Quad(a,b,c,d,n,along,ua,ub,uc,ud);
                kit.Quad(b,a,d,c,-n,along,ub,ua,ud,uc);
            }
        }

        // The floor of the room under a roof. Some models have it in one mesh with the walls outside, which stand in the open
        // light. It lies a few millimetres over that once more, in the light of the room.
        internal sealed class Boards
        {
            readonly List<(Vector3 at,Vector4 along,Vector2 uv)> corners=new();

            internal Boards(Mesh shell,Matrix4x4 place,Vector2 half,float deck)
            {
                var points=shell.vertices;
                var tangents=shell.tangents;
                var uv=shell.uv;
                var faces=shell.triangles;
                for (int i=0;i<points.Length;i++) points[i]=place.MultiplyPoint3x4(points[i]);
                for (int i=0;i<faces.Length;i+=3)
                {
                    Vector3 a=points[faces[i]], b=points[faces[i+1]], c=points[faces[i+2]], middle=(a+b+c)/3;
                    var n=Vector3.Cross(b-a,c-a).normalized;
                    if (n.y<.99f || Mathf.Abs(middle.y-deck)>.06f || Mathf.Abs(middle.x)>half.x-.1f || Mathf.Abs(middle.z)>half.y-.1f) continue;
                    for (int k=0;k<4;k++)
                    {
                        int corner=faces[i+Mathf.Min(k,2)];
                        Vector4 along=place.MultiplyVector(tangents[corner]).normalized;
                        along.w=tangents[corner].w;
                        corners.Add((points[corner]+.004f*Vector3.up,along,uv[corner]));
                    }
                }
            }

            internal void Lay(Blockwork kit)
            {
                foreach (var (at,along,uv) in corners)
                {
                    kit.Points.Add(at);
                    kit.Normals.Add(Vector3.up);
                    kit.Tangents.Add(along);
                    kit.Uv.Add(uv);
                }
            }
        }

        readonly Dictionary<Mesh,Boards> boards=new();
        Boards BoardsOf(Renderer shell,Building b)
        {
            if (!shell || !shell.TryGetComponent<MeshFilter>(out var filter)) return null;
            var mesh=b.Broken.TryGetValue(filter,out var part) ? part.original : b.StandingMesh(filter);
            if (!mesh.isReadable) return null;
            if (!boards.TryGetValue(mesh,out var known))
                boards.Add(mesh,known=new Boards(mesh,b.Body.worldToLocalMatrix*filter.transform.localToWorldMatrix,b.Data.Half,
                    b.Data.Floor+(b.Data.TwoStorey ? Structure.Upstairs : 0)));
            return known;
        }

        // All houses of one model share it. It is measured in their own space.
        readonly Dictionary<Mesh,Fittings> fittings=new();
        Fittings FittingsOf(Mesh roof,Matrix4x4 place)
        {
            if (!fittings.TryGetValue(roof,out var known)) fittings.Add(roof,known=new Fittings(roof,place));
            return known;
        }

        // The share of its roof that a house has lost to the sky.
        static float OpenRoof(Building b,bool top)
        {
            var s=b.Data;
            if (!top) return 0;
            if (!b.StandingRoof) return 1;
            float open=s.Tower ? 0 : s.HasTerrace ? .05f : s.Damaged ? .34f : 0;
            for (int i=0;i<s.FractureCount;i++)
            {
                var hit=s.Fracture(i);
                if (!hit.OnRoof || !hit.Opened) continue;
                var gap=hit.Opening(s).size;
                open+=gap.x*gap.z/(4*s.Half.x*s.Half.y);
            }
            return Mathf.Min(1,open);
        }

        // A room the player looks into is lit to be read. With the roof and the walls on it gets what comes in.
        SphericalHarmonicsL2 RoomLight(Building b,bool upper,WindowSky street,float shown)
        {
            var light=shown<=0 ? Indoors(b,upper,street) : shown>=1 ? RoomProbe(b,upper,street) :
                Indoors(b,upper,street)*(1-shown)+RoomProbe(b,upper,street)*shown;
            light.AddAmbientLight(Landscape.Lit(Landscape.FlameColour,RoomFire(b,upper)));
            return light;
        }

        // Metres along both sides of what is one room to the light. In a block of flats that is the flat.
        static Vector2 Room(Structure s) => s.Tower ? Vector2.Min(2*s.Half,Laws.Dwelling*Vector2.one) : 2*s.Half;
        static float Walls(Vector2 room) => 2*room.x*room.y+2*(room.x+room.y)*Structure.Upstairs;

        // The light of the sky and the sun through every opening of this storey, and what the walls make of it.
        SphericalHarmonicsL2 Indoors(Building b,bool upper,WindowSky street)
        {
            var s=b.Data;
            var (sky,horizon,_,ray,sun,_)=daylight;
            var room=Room(s);
            float inside=Walls(room), first=Laws.FirstLight(inside), deck=s.Floor+(upper ? Structure.Upstairs : 0);
            var light=new SphericalHarmonicsL2();
            var all=Color.black;
            void Let(float cover,float beam,float opening,Vector2 facing)
            {
                var flux=(horizon*(1-cover)+sun*beam)*opening;
                all+=flux;
                light.AddDirectionalLight(facing.World(.4f).normalized,flux,first);
            }
            float Beam(Vector2 facing) => Mathf.Max(0,-Vector2.Dot(ray.Ground(),facing));
            for (int i=0;i<s.Holders.Length;i++)
            {
                if (s.Level(i)!=(upper ? 1 : 0) || s.IsRoof(i)) continue;
                float glass=Pane*(1-.32f*s.Fortification)*2*s.PortHalfWidth(i)*Laws.Glass;
                if (!upper && s.Plan is { display: > 0 } plan && s.ToLocal(s.Window(i)).y < -s.Half.y) glass*=plan.display;
                var (cover,beam)=street.Exposure(i,s.Facing(i),ray);
                Let(cover,beam,glass,s.Facing(i));
            }
            for (int i=0;i<s.FractureCount;i++)
            {
                var hit=s.Fracture(i);
                if (hit.OnRoof || !hit.Opened) continue;
                var gap=hit.Opening(s);
                if (gap.center.y<deck || gap.center.y>deck+Structure.Upstairs) continue;
                var facing=s.ToWorld(hit.Normal)-s.Center;
                Let(0,Beam(facing),gap.size.y*Mathf.Max(gap.size.x,gap.size.z),facing);
            }
            if (s.Damaged && !s.Tower)
            {
                // A quarter of its walls went with the corner.
                var facing=b.Body.TransformDirection(BreakAtWall(s,out _).normalized.World(0)).Ground();
                Let(0,Beam(facing),.5f*(room.x+room.y)*Structure.Upstairs,facing);
            }
            float open=OpenRoof(b,upper || !s.TwoStorey)*4*s.Half.x*s.Half.y;
            if (open>0)
            {
                all+=sky*open+sun*SunThrough(b,open,ray,street);
                // The camera leans, so what it sees through a hole lies well behind it. The hatch to a terrace is elsewhere.
                float torn=Mathf.Sqrt(open), aside=Structure.Upstairs/Mathf.Tan(FieldCamera.Pitch(22)*Mathf.Deg2Rad);
                if (b.StandingRoof && !s.Damaged) torn=Mathf.Min(torn,2*RoofHole.Wide);
                light.AddDirectionalLight(Vector3.up,sky,Laws.SkyThrough(torn,Structure.Upstairs,aside));
            }
            light.AddAmbientLight(all*(Laws.RoomLight(inside)-first));
            if (LampOn(b,upper)) light.AddAmbientLight(Landscape.Lit(Landscape.LampColour,4*Mathf.PI*Bulb*Laws.RoomLight(inside)));
            return light;
        }

        // Square metres of sunbeam that come in through the roof. A slope that is turned from the sun lets in less.
        float SunThrough(Building b,float open,Vector3 ray,WindowSky street)
        {
            if (ray.y>=0) return 0;
            float beam=0;
            foreach (var hole in b.TornRoof)
            {
                if (!hole.Opened) continue;
                float area=4*hole.Half*hole.Half;
                open-=area;
                if (hole.Normal.y>.1f && street.Sunny(game.Map,b.Body.TransformPoint(hole.At),ray))
                    beam+=area*Mathf.Max(0,-Vector3.Dot(ray,b.Body.TransformDirection(hole.Normal)))/hole.Normal.y;
            }
            var middle=b.Body.position+Vector3.up*b.Data.WallHeight;
            return open>0 && street.Sunny(game.Map,middle,ray) ? beam-ray.y*open : beam;
        }

        // Lux on the walls of a burning storey, from flames that stand as high as the fire is strong or up to the ceiling.
        // Nobody sees it before one of theirs has seen the house burn or holds it.
        float RoomFire(Building b,bool upper)
        {
            var s=b.Data;
            if (s.Fire is not StructureFire fire) { b.FireSeen=false; return 0; }
            float strength=0;
            foreach (var vent in fire.Vents)
            {
                b.FireSeen=b.FireSeen || !AirFeed && s.Inside>0 && s.Side==game.Viewer ||
                    ShowsBlast(StructureFire.Mouth(s,vent.post)+s.Facing(vent.post).World(0)*.24f);
                if (s.Level(vent.post)==(upper ? 1 : 0)) strength=Mathf.Max(strength,fire.Flame(s,vent,game.Ticks));
            }
            if (strength<=0 || !b.FireSeen) return 0;
            float half=.5f*Mathf.Min(Laws.FlameHeight(fire.Megawatts(s,game.Ticks),0),Structure.Upstairs);
            return 4*Mathf.PI*Laws.FlameCandela(half,strength)*Laws.RoomLight(Walls(Room(s)));
        }

        // Glazing.shader blackens a roof around its holes: a flag, where this house's holes begin and how many there are.
        // On works the top bit is taken (Long, and the wrecks of vehicles) and so is Dead, so the flag is the one below that.
        const uint Sooted=1u<<31, SootedWork=1u<<28;
        const int Burns=15;
        // With it on a camp or an outpost: its canvas and its roof have holes where they were hit (Tears.hlsl), and so has the
        // white cloth of an aid station.
        const uint Tears=1u<<20, White=1u<<21;
        const int SootRow=256;
        Texture2D soot;
        readonly List<(Building house,uint paint)> sooted=new();
        void ShareSoot()
        {
            if (!soot) soot=new Texture2D(SootRow,8,TextureFormat.RGBAFloat,false,true) { name="Roof holes",filterMode=FilterMode.Point };
            var rows=soot.GetPixelData<Vector4>(0);
            int next=0;
            sooted.Clear();
            foreach (var b in buildings.Live)
            {
                bool work=b.Data.CrewWork;
                int count=work ? b.Data.Collapsed ? 0 : b.Data.FractureCount : b.TornRoof.Count;
                if (count==0) continue;
                count=Mathf.Min(count,Burns,rows.Length-next);
                for (int i=0;i<count;i++) rows[next+i]=b.Black(i);
                uint paint=(!work ? Sooted : b.Data.Ring ? SootedWork|Tears : SootedWork)|(uint)count<<16|(uint)next;
                if (paint!=b.Soot) sooted.Add((b,paint));
                next+=count;
            }
            foreach (var look in looks.Values)
            {
                int count=Mathf.Min(look.Hits.Count,Burns,rows.Length-next);
                for (int i=0;i<count;i++) rows[next+i]=look.Black(i);
                look.Soot=count==0 ? 0 : look.Cloth|SootedWork|(uint)count<<16|(uint)next;
                next+=count;
            }
            soot.Apply(false,false);
            Shader.SetGlobalTexture("_RoofHoles",soot);
            foreach (var (b,paint) in sooted)
            {
                b.Soot=paint;
                b.Blacken();
            }
            foreach (var look in looks.Values) look.Blacken(Trenches.Earth);
        }

        // How far the soot of a hit on works goes. As a crater it grows with the cube root of the damage.
        static float Burn(float wear) => 1.35f*Mathf.Pow(wear/RoofHole.Least,1/3f);

        // The same for a hit so high above the floor. Below 0 it opens no boards or sheets: they are those of a floor there.
        static float Burst(float high,float wear) => (high>.5f ? 1 : -1)*Burn(wear);

        internal sealed partial class Building
        {
            internal uint Soot;

            // The middle of one burn and how far it goes.
            internal Vector4 Black(int i)
            {
                if (!Data.CrewWork)
                {
                    var hole=TornRoof[i];
                    var at=Body.TransformPoint(hole.At);
                    return new Vector4(at.x,at.y,at.z,hole.Sooty);
                }
                var hit=Data.Fracture(i);
                var spot=Data.ToWorld(hit.Point.Ground());
                float high=i<burst.Count ? burst[i] : hit.Point.y;
                return new Vector4(spot.x,Data.Foundation+high,spot.y,Burst(high,hit.Wear));
            }

            // The room lights of a block of flats use all the bits. A bombed one stays dark.
            internal void Blacken()
            {
                if (Data.CrewWork)
                {
                    foreach (var part in Body.GetComponentsInChildren<MeshRenderer>(true)) part.SetShaderUserValue(Scenery|Soot);
                    Scars.Blacken(Soot);
                    return;
                }
                foreach (var part in new[]{ Roof,RoofDamaged,RoofDetail,strewn })
                    if (part is MeshRenderer mesh) mesh.SetShaderUserValue((mesh.GetShaderUserValue()&(Scenery|1u<<28))|Soot);
            }

            // In the order of the hits. A covering that has gone since is still known here.
            internal readonly List<RoofHole> TornRoof=new();
            internal readonly Dictionary<Fittings,(int from,int to)> Rags=new(); // The corners of its torn cloths in the roof's mesh.
            Renderer strewn;
            Mesh strewnMesh;

            // Finds the new holes on the roof as it stands, or all of them on another roof.
            void MapRoof(FieldView field,bool other)
            {
                if (other) { TornRoof.Clear(); Rags.Clear(); }
                int known=0;
                for (int i=0;i<Data.FractureCount;i++)
                {
                    var hit=Data.Fracture(i);
                    if (!hit.OnRoof) continue;
                    int k=known++;
                    if (k<TornRoof.Count && TornRoof[k].Opened==hit.Opened)
                    {
                        TornRoof[k]=TornRoof[k].Cut();
                        continue;
                    }
                    var gap=hit.Opening(Data);
                    var fresh=new RoofHole { At=hit.Point.Mirrored(),Half=gap.extents.x,Bottom=gap.min.y,Opened=hit.Opened,
                        AlongX=true,Seed=Data.Id*31+i,Lands=hit.Tick+Mathf.CeilToInt(Laws.FallTime(hit.Point.y)/Skirmish.Step),Normal=Vector3.up,Depth=.2f,Tile=(int)Finish.Crete };
                    if (k<TornRoof.Count) TornRoof[k]=fresh; else TornRoof.Add(fresh);
                }
                foreach (var roof in new[]{ Roof,StandingRoof })
                {
                    if (!roof || roof==Roof && roof!=StandingRoof && !Data.Damaged || !roof.TryGetComponent<MeshFilter>(out var filter)) continue;
                    var source=Broken.TryGetValue(filter,out var part) ? part.original : filter.sharedMesh;
                    if (!field.cutter.Read(source,Body.worldToLocalMatrix*filter.transform.localToWorldMatrix)) continue;
                    field.cutter.Survey(field.roofSkin,TornRoof,DistrictGrid(Data));
                    for (int i=0;i<TornRoof.Count;i++)
                    {
                        var hole=TornRoof[i];
                        if (hole.Laid || !field.roofSkin.Find(hole.At)) continue;
                        var n=field.roofSkin.Normal;
                        (hole.Normal,hole.Depth,hole.Tile)=(n,field.roofSkin.Depth,field.roofSkin.Tile);
                        hole.AlongX=Mathf.Abs(n.z)>=Mathf.Abs(n.x);
                        hole.Covering=CoveringOf(hole.Tile,UsesBazaar(Data));
                        TornRoof[i]=hole;
                    }
                }
            }

            // What fell through lies on the floor below.
            void Strew(FieldView field)
            {
                int now=field.game.Ticks;
                lands=0;
                foreach (var hole in TornRoof)
                    if (hole.Lands>now && (lands==0 || hole.Lands<lands)) lands=hole.Lands;
                field.kit.Start(DistrictGrid(Data));
                HouseParts.Heap(field.kit,Data,TornRoof,now);
                field.BoardsOf(Data.TwoStorey ? StandingUpper : StandingLower,this)?.Lay(field.kit);
                strewnMesh=Bake(field.kit,"Fallen in",strewnMesh);
                if (strewn) return;
                strewn=AttachMesh(Body,strewnMesh,Paint);
                strewn.shadowCastingMode=ShadowCastingMode.Off;
                strewn.enabled=Near && !Data.Collapsed;
                if (Data.TwoStorey) Storey.Add((strewn,Paint,true));
            }

            void CloseRoof()
            {
                if (TornRoof.Count>0)
                {
                    TornRoof.Clear();
                    Rags.Clear();
                    Soot=0;
                    Blacken();
                    Light(this);
                }
                if (!strewn) return;
                Storey.RemoveAll(s => s.part==strewn);
                Object.Destroy(strewn.gameObject);
                Object.Destroy(strewnMesh);
                (strewn,strewnMesh)=(null,null);
            }

            internal Renderer Strewn => strewn;
        }

        // Lays what is left hanging and lying around the holes. It becomes part of the roof's own mesh, so it casts its shadow,
        // fades and sags with it and costs no draw.
        void DressHoles(Structure house,List<RoofHole> roofHoles)
        {
            for (int i=0;i<roofHoles.Count;i++)
            {
                var hole=roofHoles[i];
                if (hole.Laid || !roofSkin.Find(hole.At)) continue;
                switch (hole.Covering)
                {
                    case Covering.Tiles: Frame(hole,i,.6f,.28f); LooseTiles(hole,i); break;
                    case Covering.Sheet: Frame(hole,i,.9f,0); Petals(hole,i); break;
                    case Covering.Boards: Frame(hole,i,.7f,0); Splinters(hole,i); break;
                    default: Rim(hole,i); break;
                }
                if (house.Tower && hole.Opened) Attic(hole);
            }

            // On the covering or so far below it, turned with the slope. A piece whose place has gone with another hole goes too.
            bool Lay(in RoofHole hole,int own,Finish tile,float along,float across,float sunk,Vector3 size,Quaternion turn,bool overHole=false)
            {
                var at=hole.Plan(along,across);
                for (int k=0;k<roofHoles.Count;k++)
                    if ((k!=own || !overHole) && roofHoles[k].Covers(at,k==own ? 0 : .04f)) return false;
                // What sticks out into the hole goes on from the covering at its edge.
                var held=at;
                if (overHole)
                {
                    const float Beyond=.07f;
                    var from=at-hole.At.Ground();
                    int side=Mathf.Abs(from.x)>Mathf.Abs(from.y) ? 0 : 1;
                    if (Mathf.Abs(from[side])<hole.Half+Beyond) held[side]=hole.At.Ground()[side]+Mathf.Sign(from[side])*(hole.Half+Beyond);
                }
                if (!roofSkin.Top(held,out var y,out var normal)) return false;
                y-=Vector2.Dot(at-held,new Vector2(normal.x,normal.z)/normal.y);
                var run=hole.AlongX ? Vector3.right : Vector3.forward;
                var slope=Quaternion.LookRotation(Vector3.Cross(run,normal).normalized,normal);
                var p=at.World(y)-normal*sunk;
                kit.Box(tile,p.x,p.y,p.z,size.x,size.y,size.z,slope*turn);
                return true;
            }

            // Rafters down the slope and, over them, the battens the tiles hung from. Both end in the hole where they broke.
            void Frame(in RoofHole hole,int own,float apart,float lath)
            {
                if (!hole.Opened) return;
                float half=hole.Half, deep=hole.Depth;
                float first=Mathf.Ceil((hole.Plan(0,0)[hole.AlongX ? 0 : 1]-half)/apart)*apart-hole.Plan(0,0)[hole.AlongX ? 0 : 1];
                int n=0;
                for (float u=first;u<half-.03f;u+=apart,n++)
                    for (int side=-1;side<=1;side+=2)
                    {
                        float length=hole.Range(40+2*n+side,.12f,.62f), root=.12f;
                        if (Hidden(hole,own,u,side*(half+root*.5f))) continue;
                        Lay(hole,own,Finish.Log,u,side*(half+.5f*(root-length)),.6f*deep,new Vector3(.085f,.13f,length+root),
                            Quaternion.Euler(-side*hole.Range(60+n,-1,9),hole.Range(70+n,-3,3),0),true);
                        // The split end, paler than the weathered beam.
                        Lay(hole,own,Finish.Wood,u+.015f,side*(half-length-.05f),.6f*deep+.02f,new Vector3(.034f,.05f,.19f),
                            Quaternion.Euler(-side*8,side*11,14),true);
                    }
                if (lath==0) return;
                Under(hole,own,Finish.Bark,.075f,0);
                n=0;
                for (float v=-half-lath*.5f;v<half+lath;v+=lath,n++)
                    for (int side=-1;side<=1;side+=2)
                    {
                        float bare=.12f+.36f*hole.Chance(100+2*n+side), reach=hole.Range(130+2*n+side,.02f,.42f);
                        bool across=Mathf.Abs(v)<half;
                        float from=across ? half-reach : 0, to=half+bare+.1f;
                        if (across && Hidden(hole,own,side*(half+.05f),v)) continue;
                        Lay(hole,own,Finish.Wood,side*(from+to)*.5f,v,.045f,new Vector3(to-from,.045f,.055f),
                            Quaternion.Euler(0,hole.Range(150+2*n+side,-2,2),across ? -side*hole.Range(170+n,0,6) : 0),true);
                    }
            }

            // What the covering lay on, where it is missing around the hole: boards, or mats whose ends hang into it.
            void Under(in RoofHole hole,int own,Finish tile,float sunk,float ragged)
            {
                float half=hole.Half, wide=2*half/RoofHole.Courses;
                for (int i=-1;i<=RoofHole.Courses;i++)
                {
                    var (left,right)=hole.Ends(i);
                    float v=-half+(i+.5f)*wide;
                    if (i<0 || i>=RoofHole.Courses)
                    {
                        for (float u=left;u<right-.01f;u+=.24f)
                            Lay(hole,own,tile,Mathf.Min(u+.12f,right-.12f),v,sunk,new Vector3(.25f,.02f,wide+.03f),Quaternion.identity);
                        continue;
                    }
                    for (int side=-1;side<=1;side+=2)
                    {
                        float outer=side<0 ? -left : right, reach=ragged*hole.Chance(560+2*i+side);
                        if (reach>0 && Hidden(hole,own,side*(half+.05f),v)) reach=0;
                        Lay(hole,own,tile,side*.5f*(outer+half-reach),v,sunk,new Vector3(outer-half+reach+.02f,.02f,wide+.01f),
                            Quaternion.Euler(0,0,ragged==0 ? 0 : side*8*hole.Chance(580+2*i+side)),reach>0);
                    }
                }
            }

            bool Hidden(in RoofHole hole,int own,float along,float across)
            {
                var at=hole.Plan(along,across);
                for (int k=0;k<roofHoles.Count;k++) if (k!=own && roofHoles[k].Covers(at,0)) return true;
                return false;
            }

            void LooseTiles(in RoofHole hole,int own)
            {
                var tile=(Finish)hole.Tile;
                float half=hole.Half;
                // The courses beside the gap have lost their hold: lifted, turned, or slid a little.
                int count=hole.Opened ? 26 : 7;
                for (int j=0;j<count;j++)
                {
                    int k=200+j*5;
                    float edge=half+(hole.Opened ? hole.Range(k,.05f,.5f) : -half+.3f*hole.Chance(k)), turn=hole.Range(k+1,0,2*Mathf.PI);
                    // Points around the square, not around a circle.
                    var way=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn));
                    way/=Mathf.Max(Mathf.Abs(way.x),Mathf.Abs(way.y));
                    float slid=j%4==0 ? hole.Range(k+2,.1f,1.4f) : 0;
                    Lay(hole,own,tile,way.x*edge,way.y*edge+slid*Down(hole),-.028f,new Vector3(.19f,.022f,.29f)*hole.Range(k+3,.55f,1),
                        Quaternion.Euler(hole.Range(k+2,-9,4),j%3==0 ? hole.Range(k+4,-80,80) : hole.Range(k+4,-14,14),hole.Range(k+3,-7,7)));
                }
            }

            // Sheet doesn't break. It tears into tongues that stand up or hang into the hole.
            void Petals(in RoofHole hole,int own)
            {
                var tile=(Finish)hole.Tile;
                float half=hole.Half;
                if (!hole.Opened)
                {
                    for (int j=0;j<4;j++)
                        Lay(hole,own,Finish.Alloy,hole.Range(500+j,-.3f,.3f),hole.Range(510+j,-.3f,.3f),-.012f,new Vector3(.22f,.016f,.13f),
                            Quaternion.Euler(hole.Range(520+j,-16,16),hole.Range(530+j,0,180),0));
                    return;
                }
                for (int side=0;side<4;side++)
                    for (int j=0;j<4;j++)
                    {
                        int k=300+side*20+j*4;
                        float wide=2*half/4, at=-half+(j+.5f)*wide, length=hole.Range(k,.16f,.5f), bend=hole.Chance(k+1)<.38f ? -hole.Range(k+2,24,62) : hole.Range(k+2,35,82);
                        int sign=(side&1)==0 ? -1 : 1;
                        bool ends=side<2;
                        float u=ends ? sign*half : at, v=ends ? at : sign*half;
                        if (Hidden(hole,own,u+(ends ? sign*.05f : 0),v+(ends ? 0 : sign*.05f))) continue;
                        // Hinged on the edge, in two folds.
                        float a=bend*Mathf.Deg2Rad, inward=-sign*.5f*length*Mathf.Cos(a), sunk=.5f*length*Mathf.Sin(a);
                        var turn=ends ? Quaternion.Euler(0,0,sign*bend) : Quaternion.Euler(-sign*bend,0,0);
                        turn*=Quaternion.Euler(0,hole.Range(k+3,-9,9),0);
                        var size=ends ? new Vector3(length,.014f,wide*hole.Range(k+3,.7f,1.02f)) : new Vector3(wide*hole.Range(k+3,.7f,1.02f),.014f,length);
                        Lay(hole,own,j%3==1 ? Finish.Alloy : tile,u+(ends ? inward : 0),v+(ends ? 0 : inward),sunk,size,turn,true);
                    }
            }

            void Splinters(in RoofHole hole,int own)
            {
                var tile=(Finish)hole.Tile;
                float half=hole.Half;
                int count=hole.Opened ? 9 : 4;
                for (int j=0;j<count;j++)
                    for (int side=-1;side<=1;side+=2)
                    {
                        int k=400+j*8+side;
                        float wide=2*half/9, u=-half+(j+.5f)*wide, length=hole.Opened ? hole.Range(k,.08f,.46f) : .3f;
                        if (hole.Opened && Hidden(hole,own,u,side*(half+.05f))) continue;
                        float v=hole.Opened ? side*(half-.5f*length+.04f) : hole.Range(k,-.4f,.4f);
                        Lay(hole,own,tile,hole.Opened ? u : .4f*u,v,hole.Opened ? .03f : -.02f,new Vector3(.8f*wide,.032f,length+.08f),
                            Quaternion.Euler(-side*hole.Range(k+2,-7,16),hole.Range(k+3,-6,6),hole.Range(k+4,-9,9)),hole.Opened);
                    }
            }

            const float Crust=.09f; // How thick the layer is that broke away.

            // The broken edge of a flat roof. The mud or the concrete has gone from a strip around the hole, down to the mats on
            // their palm beams or to the bars, and stands in lumps along the outer edge of that strip.
            void Rim(in RoofHole hole,int own)
            {
                float half=hole.Half;
                bool earth=hole.Covering==Covering.Earth;
                var core=earth ? Finish.Plaster : Finish.Crete;
                if (hole.Opened)
                {
                    float wide=2*half/RoofHole.Courses;
                    Under(hole,own,earth ? Finish.Wood : Finish.Crete,Crust,earth ? .3f : .12f);
                    // Along the ends of every row, and from the end of one row to that of the next.
                    for (int i=-1;i<=RoofHole.Courses+1;i++)
                    {
                        var (left,right)=i<=RoofHole.Courses ? hole.Ends(i) : default;
                        var (above,beyond)=i>=0 ? hole.Ends(i-1) : default;
                        float v=-half+i*wide;
                        if (i<0 || i>RoofHole.Courses) Break(hole,own,core,300*(i+2),left+above,right+beyond,v,false);
                        else
                        {
                            Break(hole,own,core,300*(i+2),Mathf.Min(left,above),Mathf.Max(left,above),v,false);
                            Break(hole,own,core,300*(i+2)+60,Mathf.Min(right,beyond),Mathf.Max(right,beyond),v,false);
                        }
                        if (i>RoofHole.Courses) continue;
                        Break(hole,own,core,300*(i+2)+120,v,v+wide,left,true);
                        Break(hole,own,core,300*(i+2)+180,v,v+wide,right,true);
                    }
                    // The beams of a mud roof run one way, a hand and a half thick. Bars run both ways through concrete.
                    for (int side=0;side<4;side++)
                    {
                        int sign=(side&1)==0 ? -1 : 1, count=earth ? 3 : 6;
                        bool ends=side<2;
                        if (earth && ends) continue;
                        for (int j=0;j<count;j++)
                        {
                            int k=780+side*20+j*3;
                            float step=2*half/count, at=-half+(j+.5f)*step, length=earth ? hole.Range(k,.08f,.56f) : hole.Range(k,.1f,.52f);
                            float bend=earth ? hole.Range(k+1,-1,11) : hole.Range(k+1,6,48), a=bend*Mathf.Deg2Rad;
                            float inward=sign*(half-.5f*length*Mathf.Cos(a)), u=ends ? inward : at, v=ends ? at : inward;
                            if (Hidden(hole,own,ends ? sign*(half+.1f) : at,ends ? at : sign*(half+.1f))) continue;
                            var turn=ends ? Quaternion.Euler(0,hole.Range(k+2,-9,9),sign*bend) : Quaternion.Euler(-sign*bend,hole.Range(k+2,-6,6),0);
                            float thin=earth ? hole.Range(k+3,.12f,.16f) : .018f;
                            Lay(hole,own,earth ? Finish.Timber : Finish.Rust,u,v,(earth ? Crust+.02f+.5f*thin : .6f*Crust)+.5f*length*Mathf.Sin(a),
                                ends ? new Vector3(length+.1f,thin,thin) : new Vector3(thin,thin,length+.1f),turn,true);
                            // The split end, paler than the beam.
                            if (earth)
                                for (int split=-1;split<=1;split+=2)
                                    Lay(hole,own,Finish.Decking,at+split*.03f,sign*(half-length*Mathf.Cos(a)-.05f),Crust+.02f+(split<0 ? .3f : .7f)*thin+length*Mathf.Sin(a),
                                        new Vector3(.045f,.05f,hole.Range(k+5+split,.12f,.3f)),Quaternion.Euler(-sign*(bend+split*6),split*9,20),true);
                        }
                    }
                }
                // Lumps and grit thrown out onto the deck.
                for (int j=0;j<(hole.Opened ? 22 : 8);j++)
                {
                    int k=900+j*6;
                    float turn=hole.Range(k,0,2*Mathf.PI), far=hole.Chance(k+1), size=Mathf.Lerp(.24f,.05f,hole.Chance(k+2));
                    float out_=(hole.Opened ? half*1.08f : .1f)+(hole.Opened ? 1.3f : .5f)*far*far;
                    Lay(hole,own,j%6==0 ? Finish.Brick : core,Mathf.Cos(turn)*out_*1.1f,Mathf.Sin(turn)*out_*1.1f,-.26f*size,new Vector3(size,.55f*size,.8f*size),
                        Quaternion.Euler(hole.Range(k+3,-20,20),hole.Range(k+4,0,360),hole.Range(k+5,-20,20)));
                }
            }

            // The broken face of the layer from `from` to `to`, and the lumps on it.
            void Break(in RoofHole hole,int own,Finish core,int k,float from,float to,float at,bool across)
            {
                if (to-from<.02f) return;
                float middle=.5f*(from+to);
                int j=k;
                Lay(hole,own,core,across ? at : middle,across ? middle : at,.5f*Crust+.004f,
                    across ? new Vector3(.05f,Crust,to-from+.03f) : new Vector3(to-from+.03f,Crust,.05f),Quaternion.identity);
                for (float along=from+.03f;along<to;along+=hole.Range(k+1,.1f,.24f),k+=2)
                {
                    float big=hole.Chance(k), aside=hole.Range(k+300,-.07f,.05f)*Mathf.Sign(at), size=Mathf.Lerp(.06f,.22f,big*big);
                    float tall=Crust*hole.Range(k+500,.5f,.9f)+.35f*size;
                    Lay(hole,own,hole.Chance(k+700)<.06f ? Finish.Brick : j++%3==0 ? (Finish)hole.Tile : core,across ? at+aside : along,across ? along : at+aside,.7f*Crust-.5f*tall,
                        new Vector3(size,tall,size*hole.Range(k+900,.6f,1.3f)),
                        Quaternion.Euler(hole.Range(k+1100,-16,16),hole.Range(k+1300,0,180),hole.Range(k+1500,-16,16)));
                }
            }

            // A block of flats is only modelled from outside. The cut ends on the floor of the top flat.
            void Attic(in RoofHole hole)
            {
                float half=hole.Half+.16f, floor=hole.Bottom, high=hole.At.y-hole.Depth*.5f-floor;
                kit.Box(Finish.Decking,hole.At.x,floor,hole.At.z,2*half,.06f,2*half);
                for (int side=-1;side<=1;side+=2)
                {
                    kit.Box(Finish.Cream,hole.At.x+side*half,floor+.5f*high,hole.At.z,.05f,high,2*half);
                    kit.Box(Finish.Cream,hole.At.x,floor+.5f*high,hole.At.z+side*half,2*half,high,.05f);
                }
            }
        }

        internal static partial class HouseParts
        {
            // What a hole of that covering leaves in pieces.
            static (Finish tile,Vector3 size) Bit(in RoofHole hole,int j)
            {
                float big=hole.Range(1400+j,.45f,1);
                var beam=(Finish.Log,new Vector3(.085f,.1f,hole.Range(1430+j,.4f,1.5f)));
                var lath=(Finish.Wood,new Vector3(.05f,.035f,hole.Range(1430+j,.3f,1.1f)));
                return hole.Covering switch
                {
                    Covering.Tiles => j%7==0 ? beam : j%3==0 ? lath : ((Finish)hole.Tile,new Vector3(.24f,.022f,.3f)*big),
                    Covering.Sheet => j%6==0 ? beam : j%4==0 ? lath : ((Finish)hole.Tile,new Vector3(.55f,.014f,.36f)*big),
                    Covering.Boards => j%6==0 ? beam : ((Finish)hole.Tile,new Vector3(.16f,.03f,1.1f*big)),
                    Covering.Earth => j%6==0 ? beam : (j%5==0 ? Finish.Brick : Finish.Plaster,new Vector3(.34f,.2f,.28f)*big),
                    _ => (j%5==0 ? Finish.Brick : Finish.Crete,new Vector3(.36f,.17f,.3f)*big)
                };
            }

            // Under the hole, on the top floor. The stairs stay free.
            internal static void Heap(Blockwork kit,Structure house,List<RoofHole> holes,int now)
            {
                if (house.Tower) return;
                float floor=house.Floor+(house.TwoStorey ? Structure.Upstairs : 0);
                foreach (var hole in holes)
                {
                    if (!hole.Opened || hole.Lands>now) continue;
                    for (int j=0;j<26;j++)
                    {
                        var (tile,size)=Bit(hole,j);
                        float turn=hole.Range(1000+j,0,2*Mathf.PI), far=1.25f*Mathf.Sqrt(hole.Chance(1030+j)), clear=.3f+.5f*size.z;
                        var at=hole.At.Ground()+far*new Vector2(Mathf.Cos(turn),Mathf.Sin(turn));
                        at.x=Mathf.Clamp(at.x,clear-house.Half.x,house.Half.x-clear);
                        at.y=Mathf.Clamp(at.y,clear-house.Half.y,house.Half.y-clear);
                        if (house.TwoStorey && RoofOpening.Contains(at)) continue;
                        // The later ones lie on the first.
                        float up=.5f*size.y+.16f*Mathf.Max(0,1-far)*hole.Chance(1060+j);
                        kit.Box(tile,at.x,floor+up,at.y,size.x,size.y,size.z,
                            Quaternion.Euler(hole.Range(1090+j,-13,13),hole.Range(1120+j,0,360),hole.Range(1150+j,-13,13)));
                    }
                }
            }

            // What was thrown over the nearest eaves lies along the foot of the wall.
            internal static void Scatter(Blockwork kit,Structure house,List<RoofHole> holes,Skirmish game)
            {
                var map=game.Map;
                foreach (var hole in holes)
                {
                    if (hole.Lands>game.Ticks) continue;
                    var p=hole.At.Ground();
                    float gapX=house.Half.x-Mathf.Abs(p.x), gapZ=house.Half.y-Mathf.Abs(p.y);
                    var outward=gapX<gapZ ? new Vector2(Mathf.Sign(p.x),0) : new Vector2(0,Mathf.Sign(p.y));
                    float gap=Mathf.Min(gapX,gapZ);
                    var along=Vector2.Perpendicular(outward);
                    int count=Mathf.RoundToInt((hole.Opened ? 20 : 6)*Mathf.Clamp01(1.2f-gap/5));
                    for (int j=0;j<count;j++)
                    {
                        var (tile,size)=Bit(hole,j+40);
                        if (size.z>.6f) size.z=.6f;
                        float far=hole.Chance(1200+j);
                        var q=p+outward*(gap+.5f+2.1f*far*far)+along*hole.Range(1230+j,-1.6f,1.6f);
                        // The doorstep stays clear.
                        if (q.y<-house.Half.y+.4f && Mathf.Abs(q.x)<house.DoorHalfWidth+.66f) continue;
                        float y=map.Elevation(house.ToWorld(q.Mirrored()))-house.Foundation;
                        kit.Box(tile,q.x,y+.4f*size.y+.01f,q.y,size.x,size.y,size.z,
                            Quaternion.Euler(hole.Range(1260+j,-14,14),hole.Range(1290+j,0,360),hole.Range(1320+j,-14,14)));
                    }
                }
            }
        }

        // Which way is down the slope, for something that slides.
        static float Down(in RoofHole hole) => Mathf.Sign(hole.AlongX ? hole.Normal.z : hole.Normal.x);
    }
}
