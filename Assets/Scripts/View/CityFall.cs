using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Siltline
{
    // How a house of the city comes down (CityPicture). Its walls, floors and what hangs on them break into pieces as large as they
    // break into in earnest, HouseFall says where each goes and when, and the heap of the rules (Laws.Heap) rises round
    // them. The stumps that stop a bullet afterwards (HousePlan.Stumps) are the walls that never moved.
    internal sealed class CityFall
    {
        const float Panel=2.1f; // Metres of wall or floor that come down as one, less than a storey is high.
        const float Fitting=1.2f; // And of what stands on the roof.
        const float Crumbles=.5f; // Seconds in which a piece loses its corners once it strikes,
        const float Powder=.5f; // How much of its own colour lies under dust afterwards, by eye.
        const float Blunt=.6f, Chipped=.3f; // and the most that goes there and between them, as a share of half its width. By eye.
        const int Still=-1, Rising=-2; // In place of the number of a piece.

        // One face, in the measures of the house, and which piece it goes with.
        internal struct Quad
        {
            internal CityMasonry.Point A,B,C,D;
            internal int Piece;
            internal Vector3 Bend; // How far C and D go aside as the piece strikes.
            internal bool Pierced;
        }

        // What a fall is worked out in. The next one takes it over, for a large house needs 10 MB.
        internal sealed class Desk
        {
            internal const int Large=30000; // Faces of a large house in pieces, with its heap.
            internal Quad[] Faces; // What moves longest comes first, and what light falls through after all others.
            internal int Count;
            internal CityMasonry.Point[] Drawn;
            internal float[] Rests; // When each face lies still.
            internal float[] Rises; // How far each corner of the heap has to come up.
            internal Vector3[] Worn; // How far a corner of a piece has moved once its edges are gone.
            internal int[] Order;

            internal Desk(int faces)
            {
                Faces=new Quad[faces];
                Fit();
            }

            internal void Add(in Quad face)
            {
                if (Count==Faces.Length) Array.Resize(ref Faces,2*Count);
                Faces[Count++]=face;
            }

            internal void Fit()
            {
                int faces=Faces.Length;
                if (Order?.Length!=faces) (Drawn,Rests,Rises,Worn,Order)=(new CityMasonry.Point[4*faces],new float[faces],new float[4*faces],new Vector3[4*faces],new int[faces]);
            }

            // Puts them in order and says how many come before those that light falls through.
            internal int Sort(Func<int,float> rests)
            {
                Fit();
                int solid=0;
                for (int turn=0;turn<2;turn++)
                    for (int i=0,at=solid;i<Count;i++)
                        if (Faces[i].Pierced==(turn==1))
                        {
                            (Order[at],Rests[at++])=(i,-rests(Faces[i].Piece));
                            if (turn==0) solid=at;
                        }
                Array.Sort(Rests,Order,0,solid);
                Array.Sort(Rests,Order,solid,Count-solid);
                for (int i=0;i<Count;i++)
                {
                    Rests[i]=-Rests[i];
                    // One goes to the place of the next until the first is back.
                    if (Order[i]<0) continue;
                    var first=Faces[i];
                    int to=i;
                    for (int from;(from=Order[to])!=i;to=from)
                    {
                        Faces[to]=Faces[from];
                        Order[to]=-1;
                    }
                    Faces[to]=first;
                    Order[to]=-1;
                }
                return solid;
            }
        }

        readonly Structure house;
        readonly System.Collections.Concurrent.ConcurrentBag<Desk> desks;
        readonly Laws.Heap heap;
        readonly Vector2 hit;
        readonly float height, door, ends;
        readonly bool[] taken;
        readonly float[] ground;
        readonly Bounds[] holes;
        readonly Matrix4x4 world;
        readonly float down;
        Desk desk; // While it falls.
        LoosePiece[] pieces;
        HouseFall fall;
        (Vector3 right,Vector3 up,Vector3 ahead,Vector3 at,float flat,float worn,float whole)[] poses; // Of the pieces, in the world.
        bool[] apart; // Which of them come apart.
        int solid; // So many faces come before those that light falls through.
        float placed=float.NegativeInfinity; // The moment they were last laid out for.

        internal readonly bool Seen; // Or it was down before anybody looked.
        internal float? Began { get; private set; } // The tick it let go.
        internal List<FieldEffects.Slab> Slabs { get; private set; }
        internal bool Lies; // Its last picture has been asked for.
        internal bool Settled; // And is there.

        // While the battle stands still. `ends` is the height its walls ended at before.
        internal CityFall(Structure house,Battlefield map,bool seen,float ends,List<Structure.WallHit> hits,System.Collections.Concurrent.ConcurrentBag<Desk> desks)
        {
            this.desks=desks;
            (this.house,Seen,this.ends)=(house,seen,ends);
            (heap,height,door)=(house.Heap,house.Height,house.DoorHalfWidth);
            hit=house.ToLocal(house.BreakOrigin);
            down=Laws.FallTime(height);
            (taken,ground)=HouseFall.Survey(map,house,house.ToWorld);
            holes=hits.ConvertAll(h => h.Opening(house)).ToArray();
            Vector2 x=house.ToWorld(Vector2.right)-house.Center, z=house.ToWorld(Vector2.up)-house.Center;
            world=new Matrix4x4(x.World(0),Vector3.up,z.World(0),house.Center.World(house.Foundation));
            world.m33=1;
        }

        internal float End => fall.End;

        internal void LetGo(float tick) => Began=Seen ? tick : float.NegativeInfinity;

        // On a worker: takes the standing house out of the sheet, breaks it up and lays out the first picture of the fall, or the
        // last one if nobody saw it.
        internal void Break(CityMasonry mason,CityMasonry.Sheet sheet)
        {
            var plan=house.City.Plan();
            if (!desks.TryTake(out desk)) desk=new Desk(Desk.Large);
            desk.Count=0;
            var broken=new Breaking(plan,holes,ends,desk);
            broken.Take(this,sheet.Points,false);
            broken.Take(this,sheet.Pierced,true);
            float turned=Mathf.Sign(Vector3.Dot(Vector3.Cross(world.GetColumn(0),Vector3.up),world.GetColumn(2)));
            broken.Caps(house,turned);
            pieces=broken.Pieces();
            sheet.Clear();
            mason.Heap(house,at => HouseFall.Surveyed(taken,heap,at),sheet);
            broken.Heap(this,sheet.Points);
            apart=new bool[pieces.Length];
            float crumbled=CityMasonry.Crumbled(CityMasonry.Lump,Panel); // The heap has those already.
            for (int i=0;i<pieces.Length;i++)
            {
                uint draw=PersonalKit.MixKey(unchecked((uint)(house.Id*7919+i*31+17)));
                apart[i]=pieces[i].Heavy && Dice.Roll(ref draw)<crumbled;
            }
            broken.Steel(house,apart,turned);
            sheet.Clear();
            // The fall heaps its own pieces on the ground it is given.
            fall=new HouseFall(pieces,0,heap,heap.Half,height,door,hit,true,house.Id,(float[])ground.Clone(),taken,Array.Empty<Stand>());
            Slabs=fall.Slabs(pieces,world);
            solid=desk.Sort(piece => piece switch
            {
                Still => 0,
                Rising => down,
                _ => apart[piece] ? Crumbles-fall.Struck(piece,0) : Mathf.Max(fall.Rests(piece),Crumbles-fall.Struck(piece,0))
            });
            var (quads,rises,worn)=(desk.Faces,desk.Rises,desk.Worn);
            // The house before left its own there.
            Array.Clear(rises,0,4*desk.Count);
            Array.Clear(worn,0,4*desk.Count);
            for (int i=0;i<desk.Count;i++)
                if (quads[i].Piece==Rising)
                    for (int k=0;k<4;k++) rises[4*i+k]=HouseFall.Rise(ground,heap,Corner(ref quads[i],k).At.Ground());
                else if (quads[i].Piece>=0 && pieces[quads[i].Piece].Heavy)
                    for (int k=0;k<4;k++) worn[4*i+k]=Worn(quads[i].Piece,Corner(ref quads[i],k).At)+(k>1 ? quads[i].Bend : default);
            if (!Seen) { Rest(sheet); return; }
            Place(0);
            Lay(sheet,static (_,_) => true);
        }

        // No wall breaks into rectangles. A piece has nine points across its broad side, and all but the one in the middle move
        // inwards. What lies between them moves along.
        Vector3 Worn(int piece,Vector3 at)
        {
            var (center,half)=(pieces[piece].Center,pieces[piece].Half);
            int thin=half.x<half.y ? half.x<half.z ? 0 : 2 : half.y<half.z ? 1 : 2, u=thin==0 ? 2 : 0, v=thin==1 ? 2 : 1;
            float a=Mathf.Clamp((at[u]-center[u])/Mathf.Max(.01f,half[u]),-1,1), b=Mathf.Clamp((at[v]-center[v])/Mathf.Max(.01f,half[v]),-1,1);
            int i=a<0 ? -1 : 0, j=b<0 ? -1 : 0;
            Vector2 Point(int x,int y)
            {
                uint draw=PersonalKit.MixKey(unchecked((uint)(house.Id*7919+piece*31+(x+1)*3+y+1)));
                float most=x!=0 && y!=0 ? Blunt : Chipped, along=Dice.Roll(ref draw), up=Dice.Roll(ref draw);
                return new Vector2(x==0 ? .5f*(along-.5f) : -x*most*along,y==0 ? .5f*(up-.5f) : -y*most*up);
            }
            var moved=Vector2.Lerp(Vector2.Lerp(Point(i,j),Point(i+1,j),a-i),Vector2.Lerp(Point(i,j+1),Point(i+1,j+1),a-i),b-j);
            var by=Vector3.zero;
            (by[u],by[v])=(moved.x*half[u],moved.y*half[v]);
            return by;
        }

        // On a worker, once all of it is down: what can be seen of the pieces stays.
        internal void Rest(CityMasonry.Sheet sheet)
        {
            Place(Mathf.Max(fall.End,down));
            // Neither what looks down nor what the heap covers.
            Lay(sheet,(f,i) =>
            {
                int piece=f.desk.Faces[i].Piece;
                if (piece<0) return true;
                if (f.apart[piece] || f.fall.Buried(piece) || f.desk.Drawn[4*i].Ny<-64) return false;
                for (int k=4*i;k<4*i+4;k++)
                {
                    var at=f.desk.Drawn[k].At;
                    if (at.y-f.house.Foundation>f.heap.At(f.house.ToLocal(at.Ground()))-.15f) return true;
                }
                return false;
            });
            // Nothing of it moves again.
            desks.Add(desk);
            (desk,poses)=(null,null);
        }

        void Lay(CityMasonry.Sheet sheet,Func<CityFall,int,bool> shown)
        {
            for (int i=0;i<desk.Count;i++)
            {
                if (!shown(this,i)) continue;
                var to=desk.Faces[i].Pierced ? sheet.Pierced : sheet.Points;
                for (int k=4*i;k<4*i+4;k++) to.Add(desk.Drawn[k]);
            }
            var bounds=Room;
            (sheet.Low,sheet.High)=(bounds.min,bounds.max);
        }

        // All the room it takes on its way down, in the world.
        internal Bounds Room
        {
            get
            {
                var local=fall.Bounds;
                local.Encapsulate(new Bounds(Vector3.zero,2*new Vector3(heap.Half.x+heap.Spill,1,heap.Half.y+heap.Spill)));
                float reach=new Vector2(Mathf.Max(-local.min.x,local.max.x),Mathf.Max(-local.min.z,local.max.z)).magnitude;
                return new Bounds(house.Center.World(house.Foundation+.5f*height),new Vector3(2*reach,height+8,2*reach));
            }
        }

        // The house so many seconds after it let go.
        internal void Move(Mesh mesh,float seconds)
        {
            if (desk==null) return;
            float before=Mathf.Min(placed,seconds);
            Place(seconds);
            Send(0,solid);
            Send(solid,desk.Count);

            void Send(int from,int to)
            {
                int count=4*(Moving(from,to,before)-from);
                if (count>0) mesh.SetVertexBufferData(desk.Drawn,4*from,4*from,count,0,CityPicture.Plain);
            }
        }

        // Up to which of these faces something has moved since.
        int Moving(int from,int to,float since)
        {
            while (from<to)
            {
                int middle=(from+to)/2;
                if (desk.Rests[middle]>since) from=middle+1; else to=middle;
            }
            return from;
        }

        // The largest house has 15,000 faces: several cores share them.
        void Place(float seconds)
        {
            const int share=2048;
            poses??=new (Vector3,Vector3,Vector3,Vector3,float,float,float)[pieces.Length];
            for (int i=0;i<pieces.Length;i++)
            {
                fall.Pose(i,seconds,out var middle,out var turn,out float flat);
                float gone=Mathf.Clamp01(fall.Struck(i,seconds)/Crumbles);
                Vector3 Way(Vector3 axis) { var v=turn*axis; v.y*=flat; return world.MultiplyVector(v); }
                poses[i]=(Way(Vector3.right),Way(Vector3.up),Way(Vector3.forward),world.MultiplyPoint3x4(middle),flat,gone,
                    // What comes apart goes into the heap, which holds it already.
                    apart[i] ? 1-gone : 1);
            }
            float missing=1-Laws.Heaped(seconds,down);
            float since=Mathf.Min(placed,seconds);
            Some(0,Moving(0,solid,since));
            Some(solid,Moving(solid,desk.Count,since));
            placed=seconds;

            void Some(int from,int to) => Parallel.For(0,(to-from+share-1)/share,part =>
            {
                for (int i=from+part*share;i<Mathf.Min(to,from+(part+1)*share);i++) Place(i,missing);
            });
        }

        void Place(int i,float missing)
        {
            ref var quad=ref desk.Faces[i];
            int piece=quad.Piece;
            for (int k=0;k<4;k++)
            {
                ref var to=ref desk.Drawn[4*i+k];
                to=Corner(ref quad,k);
                var normal=new Vector3(to.Nx,to.Ny,to.Nz);
                if (piece<0)
                {
                    to.At=world.MultiplyPoint3x4(to.At);
                    to.At.y-=missing*desk.Rises[4*i+k];
                    normal=world.MultiplyVector(normal);
                }
                else
                {
                    ref readonly var pose=ref poses[piece];
                    var p=pose.whole*(to.At-pieces[piece].Center+pose.worn*desk.Worn[4*i+k]);
                    to.At=pose.at+pose.right*p.x+pose.up*p.y+pose.ahead*p.z;
                    normal=pose.right*normal.x+pose.up*normal.y+pose.ahead*normal.z;
                    // Dust comes to lie on what faces up. A broken edge keeps its colour.
                    to.Tint=Dusted(to.Tint,Powder*pose.worn*Mathf.Clamp01(normal.y/127));
                    normal.y/=pose.flat;
                }
                (to.Nx,to.Ny,to.Nz)=((sbyte)normal.x,(sbyte)normal.y,(sbyte)normal.z);
            }
        }

        static Color32 Dusted(Color32 tint,float much)
        {
            Color32 dust=CityMasonry.Dust;
            byte Mix(byte a,byte b) => (byte)(a+(b-a)*much);
            return new(Mix(tint.r,dust.r),Mix(tint.g,dust.g),Mix(tint.b,dust.b),tint.a);
        }

        static ref CityMasonry.Point Corner(ref Quad quad,int k)
        {
            if (k==0) return ref quad.A;
            if (k==1) return ref quad.B;
            if (k==2) return ref quad.C;
            return ref quad.D;
        }

        // Takes a house apart.
        sealed class Breaking
        {
            // A wall or a floor: where it is cut, along its two directions, and the pieces between.
            struct Slab
            {
                internal HousePlan.Wall Wall; // null for a floor
                internal Vector3 Low,High;
                internal int U,V,Along,Up; // The axes it is cut across, and into how many.
                internal readonly float Line(int axis,float k) => Low[axis]+(High[axis]-Low[axis])*k/(axis==U ? Along : Up);
                internal readonly int Cell(int axis,float at) =>
                    Mathf.Clamp((int)((at-Low[axis])/(High[axis]-Low[axis])*(axis==U ? Along : Up)),0,(axis==U ? Along : Up)-1);
            }

            readonly List<Slab> slabs=new();
            readonly List<(int slab,Bounds left)> stumps=new();
            readonly Bounds[] holes;
            readonly float ends;
            readonly Dictionary<(int slab,int u,int v,int w),int> numbers=new();
            readonly List<(Bounds box,bool heavy,bool known)> parts=new();
            readonly Desk quads;
            readonly Stack<Quad> open=new();

            internal Breaking(HousePlan plan,Bounds[] holes,float ends,Desk quads)
            {
                (this.holes,this.ends,this.quads)=(holes,ends,quads);
                foreach (var wall in plan.Walls)
                {
                    var box=wall.Box(wall.From,wall.To,wall.Bottom,wall.Top);
                    slabs.Add(new Slab { Wall=wall,Low=box.min,High=box.max,U=wall.AlongX ? 0 : 2,V=1,
                        Along=Mathf.Max(1,Mathf.RoundToInt((wall.To-wall.From)/Panel)),Up=Mathf.Max(1,Mathf.RoundToInt((wall.Top-wall.Bottom)/(.75f*Panel))) });
                }
                foreach (var deck in plan.Decks)
                    if (deck.max.y>HousePlan.Plinth+.1f) // The ground floor stays where it is.
                        slabs.Add(new Slab { Low=deck.min,High=deck.max,U=0,V=2,Along=Mathf.Max(1,Mathf.RoundToInt(deck.size.x/Panel)),
                            Up=Mathf.Max(1,Mathf.RoundToInt(deck.size.z/Panel)) });
                foreach (var (wall,left) in plan.Stumps()) stumps.Add((plan.Walls.IndexOf(wall),left));
            }

            internal void Take(CityFall into,List<CityMasonry.Point> points,bool pierced)
            {
                for (int i=0;i<points.Count;i+=4)
                {
                    var quad=new Quad { A=points[i],B=points[i+1],C=points[i+2],D=points[i+3],Pierced=pierced,Piece=Still };
                    // Nobody finds a pane in one piece again.
                    if (quad.A.Skin==(byte)HouseMesh.Skin.Glass) continue;
                    Bring(ref quad,into.world);
                    if (quad.A.Wall==CityMasonry.Loose) quads.Add(quad);
                    else Cut(quad);
                }
            }

            internal void Heap(CityFall into,List<CityMasonry.Point> points)
            {
                for (int i=0;i<points.Count;i+=4)
                {
                    var quad=new Quad { A=points[i],B=points[i+1],C=points[i+2],D=points[i+3],Piece=Rising };
                    Bring(ref quad,into.world);
                    quads.Add(quad);
                }
            }

            // Out of the world into the measures of the house.
            static void Bring(ref Quad quad,in Matrix4x4 world)
            {
                Vector3 x=world.GetColumn(0), z=world.GetColumn(2), from=world.GetColumn(3);
                Vector3 Turned(Vector3 v) => new(Vector3.Dot(v,x),v.y,Vector3.Dot(v,z));
                for (int k=0;k<4;k++)
                {
                    ref var p=ref Corner(ref quad,k);
                    p.At=Turned(p.At-from);
                    var n=Turned(new Vector3(p.Nx,p.Ny,p.Nz));
                    (p.Nx,p.Ny,p.Nz)=((sbyte)n.x,(sbyte)n.y,(sbyte)n.z);
                }
            }

            // Which wall or floor a face belongs to, -1 for what stands about.
            int Slabbed(Vector3 at)
            {
                int best=-1;
                float nearest=float.PositiveInfinity;
                for (int i=0;i<slabs.Count;i++)
                {
                    var slab=slabs[i];
                    if (slab.Wall is not { } wall)
                    {
                        if (at.y>slab.Low.y-.03f && at.y<slab.High.y+.1f && at.x>slab.Low.x-.03f && at.x<slab.High.x+.03f &&
                            at.z>slab.Low.z-.03f && at.z<slab.High.z+.03f) return i;
                        continue;
                    }
                    float along=at[slab.U], across=at[2-slab.U];
                    if (at.y<wall.Bottom-.1f || at.y>wall.Top+.3f || along<wall.From-.4f || along>wall.To+.4f) continue;
                    // Outwards as far as an awning, inwards as deep as the wall and its curtains.
                    float off=wall.Into==0 ? Mathf.Abs(across-wall.Line)-.1f : Mathf.Max((wall.Line-across)*wall.Into,(across-wall.Line)*wall.Into-.25f);
                    if (off>(wall.Into!=0 && (wall.Line-across)*wall.Into>0 ? 2.2f : .1f) || off>=nearest) continue;
                    (best,nearest)=(i,off);
                }
                return best;
            }

            void Cut(Quad whole)
            {
                var middle=Middle(whole);
                int slab=Slabbed(middle);
                open.Push(whole);
                while (open.Count>0)
                {
                    var quad=open.Pop();
                    if (slab>=0 && Divide(ref quad,slab,out var rest)) { open.Push(quad); open.Push(rest); continue; }
                    var at=Middle(quad);
                    if (at.y>ends) continue;
                    bool gone=false;
                    foreach (var hole in holes) gone|=slab>=0 && Within(hole,at,.12f);
                    if (gone) continue;
                    quad.Piece=Belongs(slab,at);
                    if (quad.Piece<0 && at.y>HousePlan.Plinth+.1f && slab<0) quad.Piece=Number((-1,(int)Mathf.Floor(at.x/Fitting),(int)Mathf.Floor(at.z/Fitting),(int)Mathf.Floor(at.y/HousePlan.Pitch)));
                    if (quad.Piece>=0 && !parts[quad.Piece].known) Hold(quad.Piece,quad);
                    quads.Add(quad);
                }
            }

            static bool Within(Bounds box,Vector3 at,float by) => Mathf.Abs(at.x-box.center.x)<box.extents.x+by &&
                Mathf.Abs(at.y-box.center.y)<box.extents.y+by && Mathf.Abs(at.z-box.center.z)<box.extents.z+by;

            static Vector3 Middle(in Quad quad) => (quad.A.At+quad.B.At+quad.C.At+quad.D.At)*.25f;

            // The piece of a wall or floor there, -1 where it stays as it is.
            int Belongs(int slab,Vector3 at)
            {
                if (slab<0) return -1;
                foreach (var (of,left) in stumps)
                    if (of==slab && at.y<left.max.y && at[slabs[slab].U]>=left.min[slabs[slab].U] && at[slabs[slab].U]<=left.max[slabs[slab].U]) return -1;
                var s=slabs[slab];
                return Number((slab,s.Cell(s.U,at[s.U]),s.Cell(s.V,at[s.V]),0));
            }

            int Number((int slab,int u,int v,int w) key)
            {
                if (numbers.TryGetValue(key,out int number)) return number;
                numbers.Add(key,number=parts.Count);
                parts.Add((default,key.slab>=0,false));
                return number;
            }

            // Until its masonry says how large it is, a piece is as large as what belongs to it.
            void Hold(int piece,in Quad quad)
            {
                var part=parts[piece];
                if (part.box.size==Vector3.zero) part.box=new Bounds(quad.A.At,Vector3.one*.02f);
                part.box.Encapsulate(quad.A.At);
                part.box.Encapsulate(quad.B.At);
                part.box.Encapsulate(quad.C.At);
                part.box.Encapsulate(quad.D.At);
                parts[piece]=part;
            }

            // Cuts a face where its wall or floor breaks, where a stump ends and along the edge of a hole.
            bool Divide(ref Quad quad,int slab,out Quad rest)
            {
                var s=slabs[slab];
                rest=default;
                // Across the middle of a piece too, where its edge gives (Worn).
                for (int k=1;k<2*s.Along;k++) if (Split(ref quad,s.U,s.Line(s.U,.5f*k),out rest)) return true;
                for (int k=1;k<2*s.Up;k++) if (Split(ref quad,s.V,s.Line(s.V,.5f*k),out rest)) return true;
                if (!float.IsInfinity(ends) && Split(ref quad,1,ends,out rest)) return true;
                var at=Middle(quad);
                foreach (var (of,left) in stumps)
                {
                    if (of!=slab) continue;
                    if (quad.A.At.y>left.max.y && quad.C.At.y>left.max.y) continue;
                    if (Split(ref quad,s.U,left.min[s.U],out rest) || Split(ref quad,s.U,left.max[s.U],out rest)) return true;
                    if (at[s.U]>left.min[s.U] && at[s.U]<left.max[s.U] && Split(ref quad,1,left.max.y,out rest)) return true;
                }
                foreach (var hole in holes)
                {
                    if (!Touches(quad,hole)) continue;
                    if (Split(ref quad,s.U,hole.min[s.U],out rest) || Split(ref quad,s.U,hole.max[s.U],out rest) ||
                        Split(ref quad,s.V,hole.min[s.V],out rest) || Split(ref quad,s.V,hole.max[s.V],out rest)) return true;
                }
                return false;
            }

            static bool Touches(in Quad quad,Bounds hole)
            {
                var room=new Bounds(quad.A.At,Vector3.zero);
                room.Encapsulate(quad.B.At);
                room.Encapsulate(quad.C.At);
                room.Encapsulate(quad.D.At);
                return room.Intersects(hole);
            }

            // Only a face with two sides across the cut can be cut. The rest go where their middle is.
            static bool Split(ref Quad quad,int axis,float at,out Quad rest)
            {
                const float least=.03f;
                rest=quad;
                float a=quad.A.At[axis], b=quad.B.At[axis], c=quad.C.At[axis], d=quad.D.At[axis];
                if (Mathf.Min(Mathf.Min(a,b),Mathf.Min(c,d))>at-least || Mathf.Max(Mathf.Max(a,b),Mathf.Max(c,d))<at+least) return false;
                if (Mathf.Abs(a-d)<.01f && Mathf.Abs(b-c)<.01f)
                {
                    float t=(at-a)/(b-a);
                    (quad.B,quad.C)=(Between(quad.A,quad.B,t),Between(quad.D,quad.C,t));
                    (rest.A,rest.D)=(quad.B,quad.C);
                    return true;
                }
                if (Mathf.Abs(a-b)<.01f && Mathf.Abs(c-d)<.01f)
                {
                    float t=(at-a)/(d-a);
                    (quad.D,quad.C)=(Between(quad.A,quad.D,t),Between(quad.B,quad.C,t));
                    (rest.A,rest.B)=(quad.D,quad.C);
                    return true;
                }
                return false;
            }

            static CityMasonry.Point Between(CityMasonry.Point a,in CityMasonry.Point b,float t)
            {
                a.At=Vector3.LerpUnclamped(a.At,b.At,t);
                a.Along=(short)Mathf.LerpUnclamped(a.Along,b.Along,t);
                a.Up=(short)Mathf.LerpUnclamped(a.Up,b.Up,t);
                a.Foot=(ushort)Mathf.LerpUnclamped(a.Foot,b.Foot,t);
                a.Crown=(ushort)Mathf.LerpUnclamped(a.Crown,b.Crown,t);
                return a;
            }

            // What the masonry shows where it broke, and how large that makes each piece.
            internal void Caps(Structure house,float turned)
            {
                for (int i=0;i<slabs.Count;i++)
                {
                    var s=slabs[i];
                    if (s.Wall==null) Broken(i,new Bounds((s.Low+s.High)*.5f,s.High-s.Low),(byte)HouseMesh.Skin.Concrete,CityMasonry.Cement);
                    else foreach (var box in s.Wall.Boxes()) Broken(i,box,(byte)HouseMesh.Skin.Brick,CityMasonry.Bricks);
                }

                void Broken(int slab,Bounds box,byte skin,Color tint)
                {
                    var s=slabs[slab];
                    int w=3-s.U-s.V;
                    float foot=float.NegativeInfinity;
                    foreach (var (of,left) in stumps)
                        if (of==slab && Mathf.Abs(left.min[s.U]-box.min[s.U])<.01f && Mathf.Abs(left.min.y-box.min.y)<.01f) foot=left.max.y;
                    if (foot>=box.max.y-.01f) return;
                    var (min,max)=(box.min,box.max);
                    if (foot>min.y) { min.y=foot; Face(1,foot,min,max,1,Still); }
                    max.y=Mathf.Min(max.y,ends);
                    for (int u=0;u<s.Along;u++)
                    for (int v=0;v<s.Up;v++)
                    {
                        Vector3 low=min, high=max;
                        (low[s.U],high[s.U])=(Mathf.Max(min[s.U],s.Line(s.U,u)),Mathf.Min(max[s.U],s.Line(s.U,u+1)));
                        (low[s.V],high[s.V])=(Mathf.Max(min[s.V],s.Line(s.V,v)),Mathf.Min(max[s.V],s.Line(s.V,v+1)));
                        if (high[s.U]-low[s.U]<.02f || high[s.V]-low[s.V]<.02f) continue;
                        int piece=Number((slab,u,v,0));
                        var part=parts[piece];
                        var room=new Bounds((low+high)*.5f,high-low);
                        if (part.known) part.box.Encapsulate(room); else (part.box,part.known)=(room,true);
                        parts[piece]=part;
                        for (int turn=0;turn<2;turn++)
                        {
                            int axis=turn==0 ? s.U : s.V;
                            int other=s.U+s.V-axis;
                            for (int end=0;end<2;end++)
                            {
                                // Two faces, which meet where the edge gives.
                                var (from,to)=(low,high);
                                (end==0 ? ref to : ref from)[other]=Mathf.Clamp(s.Line(other,(other==s.U ? u : v)+.5f),low[other],high[other]);
                                if (to[other]-from[other]<.01f) continue;
                                if (low[axis]>min[axis]+.01f || axis==1 && foot>float.NegativeInfinity && low.y<=foot+.01f) Face(axis,low[axis],from,to,-1,piece);
                                if (high[axis]<max[axis]-.01f) Face(axis,high[axis],from,to,1,piece);
                            }
                        }
                    }

                    void Face(int axis,float at,Vector3 low,Vector3 high,int way,int piece)
                    {
                        low[axis]=high[axis]=at;
                        foreach (var hole in holes) if (Within(hole,(low+high)*.5f,0)) return;
                        int a=axis==0 ? 2 : 0, b=axis==1 ? 2 : 1;
                        var point=new CityMasonry.Point { Home=(ushort)house.Id,Skin=skin,Tint=tint,Foot=(ushort)(65535*3/16),Crown=(ushort)(65535*3/16) };
                        var normal=new sbyte[3];
                        normal[axis]=(sbyte)(127*way);
                        (point.Nx,point.Ny,point.Nz)=(normal[0],normal[1],normal[2]);
                        CityMasonry.Point P(float u,float v)
                        {
                            var p=low;
                            (p[a],p[b])=(u,v);
                            (point.At,point.Along,point.Up)=(p,(short)(u*256),(short)(v*256));
                            return point;
                        }
                        var quad=new Quad { A=P(low[a],low[b]),B=P(high[a],low[b]),C=P(high[a],high[b]),D=P(low[a],high[b]),Piece=piece };
                        // Clockwise as seen from outside, once it is in the world.
                        if (Vector3.Cross(quad.B.At-quad.A.At,quad.D.At-quad.A.At)[axis]*way*turned<0) (quad.B,quad.D)=(quad.D,quad.B);
                        quads.Add(quad);
                    }
                }
            }

            // The steel of a floor sticks out of an edge where it broke and is bent once that has struck. The bars are those of
            // CityMasonry.Breach. Every other one is enough to see it.
            internal void Steel(Structure house,bool[] apart,float turned)
            {
                const float between=.4f, thick=.014f;
                foreach (var ((slab,u,v,_),piece) in numbers)
                {
                    if (slab<0 || slabs[slab].Wall!=null || !parts[piece].known || apart[piece]) continue;
                    var s=slabs[slab];
                    var box=parts[piece].box;
                    uint draw=PersonalKit.MixKey(unchecked((uint)(house.Id*7919+piece*31+23)));
                    float Next() => Dice.Roll(ref draw);
                    int side=(int)(4*Next()), axis=0, way=0;
                    for (int k=0;k<4 && way==0;k++,side++)
                    {
                        axis=(side&1)==0 ? s.U : s.V;
                        int cell=axis==s.U ? u : v, cells=axis==s.U ? s.Along : s.Up;
                        way=(side&2)==0 ? cell+1<cells ? 1 : 0 : cell>0 ? -1 : 0;
                    }
                    if (way==0) continue;
                    int along=2-axis;
                    for (float line=box.min[along]+between*(.3f+.4f*Next());line<box.max[along]-.05f;line+=between)
                    {
                        var foot=box.center;
                        (foot[axis],foot[along])=(way>0 ? box.max[axis] : box.min[axis],line);
                        foot.y=box.min.y+.4f*box.size.y;
                        if (Array.Exists(holes,hole => Within(hole,foot,0))) continue;
                        Vector3 off=default, aside=default;
                        (off[axis],aside[along])=(way,1);
                        float first=.08f+.12f*Next(), rest=.15f+.35f*Next();
                        var bend=off*(-.5f*rest*Next())+aside*(.6f*rest*(Next()-.5f))+Vector3.up*(1.4f*rest*(Next()-.6f));
                        Bar(foot-off*.05f,foot+off*first,default);
                        Bar(foot+off*first,foot+off*(first+rest),bend);

                        void Bar(Vector3 from,Vector3 to,Vector3 bent)
                        {
                            float reach=(to-from).magnitude;
                            for (int k=0;k<3;k++)
                            {
                                var (a,b)=(Rim(k),Rim(k+1));
                                var normal=(a+b).normalized;
                                if (Vector3.Dot(Vector3.Cross(b-a,to-from),normal)*turned<0) (a,b)=(b,a);
                                // The shader asks how these run over the surface: without them it has no answer.
                                CityMasonry.Point P(Vector3 at,float along,float round) => new() { At=at,Along=(short)(256*along),Up=(short)(256*round),Nx=(sbyte)(127*normal.x),Ny=(sbyte)(127*normal.y),Nz=(sbyte)(127*normal.z),
                                    Home=(ushort)house.Id,Skin=(byte)HouseMesh.Skin.Zinc,Tint=CityMasonry.Rust,Foot=(ushort)(65535*3/16),Crown=(ushort)(65535*3/16) };
                                quads.Add(new Quad { A=P(from+a,0,0),B=P(from+b,0,thick),C=P(to+b,reach,thick),D=P(to+a,reach,0),Piece=piece,Bend=bent });
                            }
                        }
                        Vector3 Rim(int k)
                        {
                            float turn=k*2*Mathf.PI/3+Mathf.PI/6;
                            return (aside*Mathf.Cos(turn)+Vector3.up*Mathf.Sin(turn))*(.5f*thick);
                        }
                    }
                }
            }

            internal LoosePiece[] Pieces()
            {
                var all=new LoosePiece[parts.Count];
                for (int i=0;i<all.Length;i++) all[i]=new LoosePiece { Center=parts[i].box.center,Half=parts[i].box.extents,Heavy=parts[i].heavy && parts[i].known };
                return all;
            }
        }
    }
}
