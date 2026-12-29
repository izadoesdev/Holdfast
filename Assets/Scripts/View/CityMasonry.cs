using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Siltline
{
    // Lays the houses of a surveyed city and the walls round their yards out for the graphics card, on any thread. HouseMesh
    // says what a house looks like, this what of it can be seen: from the street, from above the quarter and from above the city.
    internal sealed class CityMasonry
    {
        // Every window with its frame; walls built up round each window; whole walls with the panes laid on them; from above the city.
        internal enum Level : byte { Near, Middle, Flush, Far }
        // Heaps and stumps of a fallen house wear a surface that no standing one has. Follows HouseMesh.Skin in City.shader.
        const byte Rubble=17;
        // In place of a wall's number: seen from so high that its shadow moves in one piece (City.shader, ShadowCaster).
        const byte Whole=255;
        // Added to the number of the house in what stands round its yard, and stays when the house leaves its block (City.shader, Read).
        const ushort Yards=0x8000;

        [StructLayout(LayoutKind.Sequential,Pack=4)]
        internal struct Point
        {
            internal Vector3 At;
            internal sbyte Nx,Ny,Nz,Nw;
            internal Color32 Tint;     // Alpha tells how worn it is.
            internal short Along,Up;   // Metres on the surface, 128 to the whole range.
            internal ushort Foot,Crown; // Metres above the ground and below the top of the wall, 16 to the whole range.
            internal ushort Home;
            internal byte Skin,Wall;
        }

        // What one mesh takes. Bars and pierced blocks come last, they need the material that leaves holes.
        internal sealed class Sheet
        {
            internal readonly List<Point> Points=new(1<<14), Pierced=new(1<<10);
            // From which corner on it belongs to which piece, and what CityPieces sorts it with.
            internal readonly List<(int from,int piece)> Marks=new();
            internal Point[] Laid=System.Array.Empty<Point>();
            internal float[] Looks=System.Array.Empty<float>();
            internal int[] Faces=System.Array.Empty<int>(), At=System.Array.Empty<int>(), Order=System.Array.Empty<int>();
            // Room for as many faces, and the corners as they were laid.
            internal void Room(int faces)
            {
                if (Looks.Length<faces) (Looks,Faces,At,Order,Laid)=(new float[2*faces],new int[2*faces],new int[2*faces],new int[2*faces],new Point[8*faces]);
                Points.CopyTo(Laid);
            }
            internal readonly List<Lamp> Lamps=new();
            internal Vector3 Low,High;
            internal int Solid;
            internal void Clear()
            {
                Points.Clear();
                Pierced.Clear();
                Lamps.Clear();
                Marks.Clear();
                (Low,High)=(Vector3.positiveInfinity,Vector3.negativeInfinity);
            }
            internal void Close()
            {
                Solid=Points.Count;
                Points.AddRange(Pierced);
                Pierced.Clear();
            }
            // The faces come in the order `At` names them. What `Order` calls the old ones by follows them.
            internal void Rearrange(int faces)
            {
                Points.Clear();
                for (int i=0;i<faces;i++)
                {
                    int from=4*At[i];
                    for (int k=0;k<4;k++) Points.Add(Laid[from+k]);
                    Faces[At[i]]=i;
                }
                for (int i=0;i<faces;i++) Order[i]=Faces[Order[i]];
            }
        }

        // A window on the ground floor without a curtain, behind which a lamp burns while a larger share of the city is awake.
        internal struct Lamp
        {
            internal int House;
            internal Vector3 At, Outward;
            internal Vector2 Half;
            internal float Luck, Asleep, Clear; // Clear: metres in front of it up to the next wall.
        }

        struct Face
        {
            internal int Axis;    // 0 to 2 along x, y or z of the house.
            internal float Line;
            internal Rect Area;
            internal float Solid, Shut; // Square metres of wall in it, and of windows, doors and shutters.
            internal byte Skin;
            internal bool Back;   // Looks down its axis.
            internal HouseMesh.Corner Corner;
        }

        // What closes an opening, from the wall it is laid on once that is one piece.
        struct Leaf
        {
            internal int Side;       // Of `faces`.
            internal float Line;
            internal Rect Area;
            internal byte Skin;
            internal HouseMesh.Corner A,B,C,D;
        }
        readonly List<Leaf> leaves=new();

        readonly HouseMesh mesh=new();
        // By the way they look, two for each axis.
        readonly List<Face>[] faces={ new(),new(),new(),new(),new(),new() };
        readonly HouseMesh.Corner[] corners=new HouseMesh.Corner[4];

        void Start()
        {
            foreach (var quads in mesh.Quads) quads.Clear();
            // A yard has none of what a house leaves out.
            mesh.Unseen=0;
            mesh.Grounded=mesh.Distant=false;
            mesh.Grain=0;
        }

        // A standing house. Alone it brings its rooms and says of every piece which outer wall it belongs to.
        internal void House(Structure house,Level level,bool alone,Sheet sheet) =>
            House(house.City.Plan(),house.Id,house.Foundation,level,alone,sheet,sheet.Lamps);
        internal void House(HousePlan plan,int id,float ground,Level level,bool alone,Sheet sheet,List<Lamp> lamps=null)
        {
            if (!alone) plan.Steps.Clear();
            Start();
            // Hidden and Flat would take these out one by one.
            mesh.Grounded=!alone;
            mesh.Distant=!alone && level==Level.Far;
            mesh.Grain=alone || level==Level.Near ? 0 : level==Level.Middle ? CityPicture.Frames : CityPicture.Reveals;
            mesh.Unseen=alone ? 0 : (level==Level.Near ? 0 : 1<<(int)HouseMesh.Skin.Bars | 1<<(int)HouseMesh.Skin.Frame) |
                (level==Level.Far ? 1<<(int)HouseMesh.Skin.Lattice : 0) |
                (plan.Rooms.Exists(static room => room.Use==HousePlan.Use.Porch) ? 0 : 1<<(int)HouseMesh.Skin.Inside);
            mesh.Add(plan,middle:level is Level.Middle or Level.Flush,shut:!alone && level!=Level.Far);
            foreach (var side in faces) side.Clear();
            leaves.Clear();
            var home=(ushort)id;
            for (int skin=0;skin<mesh.Quads.Length;skin++)
            {
                var kind=(HouseMesh.Skin)skin;
                var quads=mesh.Quads[skin];
                for (int i=0;i<quads.Count;i+=4)
                {
                    Take(quads,i);
                    if (kind==HouseMesh.Skin.Glass) Pane(plan,id,ground,level==Level.Far ? lamps : null);
                    byte wall=level==Level.Near ? (byte)0 : Whole;
                    if (alone) wall=Side(plan,kind);
                    else if (Hidden(plan,kind,level)) continue;
                    if (level>=Level.Flush && Flat(plan,(byte)skin,level)) continue;
                    Ledge(plan,kind);
                    Put(sheet,(byte)skin,wall,home,ground);
                }
            }
            if (level<Level.Flush) return;
            foreach (var side in faces)
            {
                Join(side,level);
                foreach (var face in side)
                    if (face.Solid>0 && (Mathf.Min(face.Area.width,face.Area.height)>HousePlan.Outer+.01f || level==Level.Flush && !Buried(plan,face)))
                        Put(sheet,plan,face,home,ground,level==Level.Far);
            }
            foreach (var leaf in leaves) Lay(sheet,plan,leaf,home,ground);
        }

        // The end of a piece of wall against the next one, and the sill and sides of an opening, which City.shader draws on what
        // is laid on the wall there: whatever has the same wall right before it. A porch and an arch stand open.
        static bool Buried(HousePlan plan,in Face face)
        {
            var on=face.Area.center;
            var at=face.Axis==0 ? new Vector3(face.Line,on.y,on.x) : face.Axis==1 ? new Vector3(on.x,face.Line,on.y) : new Vector3(on.x,on.y,face.Line);
            at[face.Axis]+=face.Back ? -.03f : .03f;
            foreach (var wall in plan.Walls)
            {
                float along=wall.AlongX ? at.x : at.z, across=wall.AlongX ? at.z : at.x;
                if (at.y<wall.Bottom || at.y>wall.Top || along<wall.From || along>wall.To || across<wall.Low || across>wall.High) continue;
                foreach (var gap in wall.Openings)
                    if (gap.Kind is HousePlan.Gap.Porch or HousePlan.Gap.Arch && along>gap.From && along<gap.To && at.y>gap.Sill && at.y<gap.Head) return false;
                return true;
            }
            return false;
        }

        // Lays a pane, a door or a shutter on its wall, the hindmost lowest. City.shader works out how far behind it glass and
        // the dark of an open shop are, and how much of the sill shows for it.
        void Lay(Sheet sheet,HousePlan plan,in Leaf leaf,ushort home,float ground)
        {
            float outwards=(leaf.Side&1)==0 ? 1 : -1, back=float.PositiveInfinity, line=0;
            var wall=default(Color);
            foreach (var face in faces[leaf.Side])
            {
                float deep=(face.Line-leaf.Line)*outwards;
                if (face.Solid<=0 || deep<-Flushed || deep>=Mathf.Min(back,Shop) || !face.Area.Contains(leaf.Area.center)) continue;
                (back,line,wall)=(deep,face.Line,face.Corner.Tint);
            }
            (corners[0],corners[1],corners[2],corners[3])=(leaf.A,leaf.B,leaf.C,leaf.D);
            bool stands=float.IsInfinity(back), hollow=!stands && back>.02f && leaf.Skin is (byte)HouseMesh.Skin.Glass or (byte)HouseMesh.Skin.Dark;
            if (!stands)
                for (int k=0;k<4;k++)
                {
                    var p=plan.ToLocal(corners[k].Point.Ground()).World(corners[k].Point.y);
                    p[leaf.Side>>1]=line+outwards*(.03f-.01f*back);
                    corners[k].Point=plan.ToWorld(p.Ground()).World(p.y);
                    if (!hollow) continue;
                    corners[k].Rain=new(p.y-leaf.Area.yMin,leaf.Area.yMax-p.y);
                    if (leaf.Skin==(byte)HouseMesh.Skin.Glass) corners[k].Tint=new(wall.r,wall.g,wall.b,corners[k].Tint.a);
                }
            Put(sheet,leaf.Skin,Whole,home,ground,hollow ? back : 0);
        }
        // Two pieces of one wall lie this far apart at most, and an open shop shuts this far behind its wall.
        const float Flushed=.04f, Shop=1.65f;

        // Every pane has a number of its own. From it and the house's, City.shader takes whether curtains are drawn behind it
        // and when somebody lights a lamp there. This is the same choice, for the light on the ground.
        void Pane(HousePlan plan,int house,float ground,List<Lamp> lamps)
        {
            var at=middle;
            uint number=PersonalKit.MixKey(unchecked((uint)(house*7919+Mathf.RoundToInt(at.x*16)*397+Mathf.RoundToInt(at.z*16)*31+Mathf.RoundToInt(at.y*4))))&255;
            float own=number/255f;
            for (int k=0;k<4;k++) corners[k].Tint.a=own;
            if (lamps==null || own<.6f || at.y>HousePlan.Deck(1) || narrow<.4f) return;
            float chance=Mathf.Repeat(7.31f*Number(house)+own,1), luck=Mathf.Repeat(13.7f*chance,1);
            if (chance>=.4f || luck>=.5f) return;
            var outward=corners[0].Normal;
            int side=Side(plan,HouseMesh.Skin.Glass);
            var out2=side<3 ? new Vector2(0,side==1 ? -1 : 1) : new Vector2(side==3 ? -1 : 1,0);
            if (side==0 || Vector2.Dot((plan.ToWorld(out2)-plan.Center),outward.Ground())<.9f) return;
            var across=corners[2].Point-corners[0].Point;
            lamps.Add(new Lamp { House=house,At=at+ground*Vector3.up,Outward=outward,
                Half=new(.5f*across.Ground().magnitude,.5f*Mathf.Abs(across.y)),Luck=luck,Asleep=chance/.4f });
        }

        // The number that tells one house from the next (City.shader, home.seed).
        internal static float Number(int house) => (PersonalKit.MixKey((uint)house)&0xffffff)/16777216f;

        // One piece at a time, with its middle and its size.
        Vector3 middle;
        float narrow,area;
        void Take(List<HouseMesh.Corner> quads,int at)
        {
            quads.CopyTo(at,corners,0,4);
            var (a,b,c,d)=(corners[0].Point,corners[1].Point,corners[2].Point,corners[3].Point);
            middle=(a+b+c+d)*.25f;
            float wide=Mathf.Sqrt(Mathf.Max((b-a).sqrMagnitude,(c-d).sqrMagnitude)), high=Mathf.Sqrt(Mathf.Max((d-a).sqrMagnitude,(c-b).sqrMagnitude));
            (narrow,area)=(Mathf.Min(wide,high),wide*high);
        }

        // Screed or tiles, laid level.
        bool Floor(HouseMesh.Skin skin) => skin==HouseMesh.Skin.Roof || skin==HouseMesh.Skin.Concrete && corners[0].Normal.y>.9f;

        // Rooms behind walls, floors below other floors, whatever looks down, and from farther away what is smaller than a pixel.
        // Glass and doors always stay: they close the house.
        bool Hidden(HousePlan plan,HouseMesh.Skin skin,Level level)
        {
            var normal=corners[0].Normal;
            if (normal.y<-.5f && skin!=HouseMesh.Skin.Cloth) return true;
            if (narrow<.012f) return true;
            var at=middle;
            var local=plan.ToLocal(at.Ground());
            if (skin==HouseMesh.Skin.Inside || Floor(skin))
            {
                int storey=Mathf.RoundToInt((at.y-HousePlan.Plinth)/HousePlan.Pitch);
                bool porch=false, covered=false;
                foreach (var room in plan.Rooms)
                {
                    var area2=room.Area;
                    if (skin==HouseMesh.Skin.Inside)
                        porch|=room.Use==HousePlan.Use.Porch && at.y<HousePlan.Deck(1) && local.x>area2.xMin-.3f && local.x<area2.xMax+.3f &&
                            local.y>area2.yMin-.3f && local.y<area2.yMax+.3f;
                    else if (area2.Contains(local))
                        covered=room.Storeys>storey && !(storey==0 && room.Use is HousePlan.Use.Porch or HousePlan.Use.Shop);
                }
                if (skin==HouseMesh.Skin.Inside ? !porch : covered) return true;
            }
            if (level==Level.Near) return false;
            // A round tank or dish reads as one object, even when each panel or upright is subpixel.
            if (level!=Level.Far && at.y>=HousePlan.Deck(plan.Floors))
            {
                if (skin==HouseMesh.Skin.Plastic && area>.06f) return false;
                if (skin==HouseMesh.Skin.Zinc && narrow>=.02f && area>=.008f) return false;
            }
            return mesh.Small(skin,narrow,area);
        }

        // A ledge of a finger's width is less than a pixel. It is as bright as its wall, or it would sparkle in the sun.
        void Ledge(HousePlan plan,HouseMesh.Skin skin)
        {
            if (corners[0].Normal.y<.9f || narrow>.06f) return;
            int side=Side(plan,skin);
            if (side==0) return;
            float outwards=(side&1)==1 ? -1 : 1;
            var normal=(plan.ToWorld(side<3 ? new(0,outwards) : new(outwards,0))-plan.Center).World(.1f); // Still up, for Put.
            for (int k=0;k<4;k++) corners[k].Normal=normal;
        }

        // Which way the outer wall faces that this piece belongs to: 1 to 4 for -z, +z, -x and +x, 0 for everything else.
        byte Side(HousePlan plan,HouseMesh.Skin skin)
        {
            var at=middle;
            var p=plan.ToLocal(at.Ground());
            if (skin==HouseMesh.Skin.Roof || corners[0].Normal.y>.9f && area>6) return 0;
            float best=float.PositiveInfinity;
            byte side=0;
            foreach (var wall in plan.Walls)
            {
                if (wall.Into==0 || at.y<wall.Bottom-.1f || at.y>wall.Top+.35f) continue;
                float along=wall.AlongX ? p.x : p.y, off=((wall.AlongX ? p.y : p.x)-wall.Line)*wall.Into;
                // Inwards as deep as the wall and its curtains, outwards as far as an awning.
                if (along<wall.From-.4f || along>wall.To+.4f || off>.3f || off<-2.2f || Mathf.Abs(off)>=best) continue;
                best=Mathf.Abs(off);
                side=(byte)((wall.AlongX ? 1 : 3)+(wall.Into>0 ? 0 : 1));
            }
            return side;
        }

        // From above the city a house is its roofs and one face to a wall. What stands on the roof stays if it is a pixel.
        bool Flat(HousePlan plan,byte skin,Level level)
        {
            var kind=(HouseMesh.Skin)skin;
            if (kind is HouseMesh.Skin.Lattice) return level==Level.Far;
            bool shut=kind is HouseMesh.Skin.Glass or HouseMesh.Skin.Shutter or HouseMesh.Skin.Dark or HouseMesh.Skin.Sheet;
            if (!shut && skin>(int)HouseMesh.Skin.Roof || kind==HouseMesh.Skin.Concrete && !Floor(kind) && (level==Level.Far || narrow<=HousePlan.Outer+.01f || Mathf.Abs(corners[0].Normal.y)>.1f))
                return level==Level.Far && narrow<.8f;
            var n=plan.ToLocal(plan.Center+corners[0].Normal.Ground());
            int axis=Mathf.Abs(corners[0].Normal.y)>.9f ? 1 : Mathf.Abs(n.x)>.9f ? 0 : 2;
            Vector2 low=Vector2.positiveInfinity, high=Vector2.negativeInfinity;
            float line=0;
            foreach (var corner in corners)
            {
                var p=plan.ToLocal(corner.Point.Ground()).World(corner.Point.y);
                line+=p[axis]*.25f;
                var on=axis==0 ? new Vector2(p.z,p.y) : axis==1 ? new Vector2(p.x,p.z) : new Vector2(p.x,p.y);
                (low,high)=(Vector2.Min(low,on),Vector2.Max(high,on));
            }
            bool back=(axis==0 ? n.x : axis==1 ? corners[0].Normal.y : n.y)<0;
            var extent=Rect.MinMaxRect(low.x,low.y,high.x,high.y);
            if (shut && level==Level.Flush && axis!=1)
                leaves.Add(new Leaf { Side=2*axis+(back ? 1 : 0),Line=line,Area=extent,Skin=skin,A=corners[0],B=corners[1],C=corners[2],D=corners[3] });
            faces[2*axis+(back ? 1 : 0)].Add(new Face { Axis=axis,Line=line,Area=extent,
                Solid=shut ? 0 : area,Shut=shut ? area : 0,Skin=skin,Back=back,Corner=corners[0] });
            return true;
        }

        // Two pieces of one wall become one, with the windows and shop fronts between them.
        // What is left of a wall's own look may only go where it is too far away to tell bricks from render.
        void Join(List<Face> faces,Level level)
        {
            int count=faces.Count;
            if (row.Length<count) (row,order,begun,changed)=(new Face[2*count],new int[2*count],new int[2*count],new int[2*count]);
            faces.CopyTo(row);
            for (int i=0;i<count;i++) (order[i],begun[i],changed[i])=(i,0,0);
            int now=0;
            for (bool joined=true;joined;)
            {
                joined=false;
                for (int i=0;i<count;i++)
                {
                    int own=order[i], since=begun[own], before=count;
                    ref var a=ref row[own];
                    begun[own]=++now;
                    for (int j=count-1;j>i;j--)
                    {
                        // Both as they were when they last met.
                        if (changed[own]<since && changed[order[j]]<since) continue;
                        ref readonly var b=ref row[order[j]];
                        if (Mathf.Abs(a.Line-b.Line)>(a.Solid>0 && b.Solid>0 ? Flushed : Shop)) continue;
                        if (level==Level.Flush && a.Solid>0 && b.Solid>0 && (a.Skin!=b.Skin || a.Corner.Tint!=b.Corner.Tint)) continue;
                        if (!Fit(a.Area,b.Area)) continue;
                        float left=Mathf.Min(a.Area.xMin,b.Area.xMin), right=Mathf.Max(a.Area.xMax,b.Area.xMax);
                        float bottom=Mathf.Min(a.Area.yMin,b.Area.yMin), top=Mathf.Max(a.Area.yMax,b.Area.yMax);
                        if (b.Solid>a.Solid) (a.Skin,a.Corner,a.Line)=(b.Skin,b.Corner,b.Line);
                        (a.Area,a.Solid,a.Shut)=(Rect.MinMaxRect(left,bottom,right,top),a.Solid+b.Solid,a.Shut+b.Shut);
                        changed[own]=now;
                        Array.Copy(order,j+1,order,j,--count-j);
                    }
                    joined|=count!=before;
                }
            }
            faces.Clear();
            for (int i=0;i<count;i++) faces.Add(row[order[i]]);
        }

        // Two rectangles are one if they lie edge to edge along a whole side, or one of them lies in the other. Anything looser
        // would square off a house whose corner is set back.
        static bool Fit(Rect a,Rect b)
        {
            bool Same(float a0,float a1,float b0,float b1) => Mathf.Abs(a0-b0)<Seam && Mathf.Abs(a1-b1)<Seam;
            bool Meet(float a0,float a1,float b0,float b1) => a0<b1+Seam && b0<a1+Seam;
            bool Within(Rect i,Rect o) => i.xMin>o.xMin-Seam && i.xMax<o.xMax+Seam && i.yMin>o.yMin-Seam && i.yMax<o.yMax+Seam;
            return Same(a.xMin,a.xMax,b.xMin,b.xMax) && Meet(a.yMin,a.yMax,b.yMin,b.yMax) ||
                Same(a.yMin,a.yMax,b.yMin,b.yMax) && Meet(a.xMin,a.xMax,b.xMin,b.xMax) || Within(a,b) || Within(b,a);
        }
        const float Seam=.06f;

        Face[] row=new Face[256];
        int[] order=new int[256], begun=new int[256], changed=new int[256];

        void Put(Sheet sheet,HousePlan plan,in Face face,ushort home,float ground,bool blind)
        {
            float top=HousePlan.Deck(plan.Floors)+HousePlan.Parapet;
            // Panes are dark by day. Where they no longer show, a wall is as bright as it and its windows are together.
            float solid=blind ? face.Solid/(face.Solid+face.Shut) : 1, dim=Mathf.Pow(solid+.25f*(1-solid),1/2.2f);
            var tint=face.Corner.Tint*dim;
            tint.a=face.Corner.Tint.a;
            for (int k=0;k<4;k++)
            {
                var on=new Vector2(k is 0 or 3 ? face.Area.xMin : face.Area.xMax,k<2 ? face.Area.yMin : face.Area.yMax);
                var p=face.Axis==0 ? new Vector3(face.Line,on.y,on.x) : face.Axis==1 ? new Vector3(on.x,face.Line,on.y) : new Vector3(on.x,on.y,face.Line);
                corners[k]=new HouseMesh.Corner { Point=plan.ToWorld(p.Ground()).World(p.y),Normal=face.Corner.Normal,At=on,Tint=tint,
                    Rain=new(p.y,Mathf.Max(0,top-p.y)) };
            }
            Put(sheet,face.Skin,Whole,home,ground);
        }

        // A house far past the edge of the battlefield (CityAround).
        internal void Outline(HouseSurvey house,ushort home,float ground,Sheet sheet)
        {
            Start();
            mesh.Add(HousePlan.Ring(house),house.floors,house.door,PersonalKit.MixKey(home));
            for (int skin=0;skin<mesh.Quads.Length;skin++)
                for (int i=0;i<mesh.Quads[skin].Count;i+=4)
                {
                    Take(mesh.Quads[skin],i);
                    Put(sheet,(byte)skin,Whole,home,ground);
                }
        }

        // Yard walls follow the ground.
        internal void Yard(YardSurvey yard,int number,ushort home,Func<Vector2,float> land,Level level,Sheet sheet,Battlefield.YardGap[] gaps)
        {
            Start();
            mesh.Grain=level==Level.Near ? 0 : CityPicture.Reveals;
            mesh.Add(yard,(uint)number,0,gaps);
            for (int skin=0;skin<mesh.Quads.Length;skin++)
            {
                var quads=mesh.Quads[skin];
                for (int i=0;i<quads.Count;i+=4)
                {
                    Take(quads,i);
                    if (corners[0].Normal.y<-.5f || level!=Level.Near && narrow<(level==Level.Far ? .5f : .19f)) continue;
                    for (int k=0;k<4;k++) corners[k].Point.y+=land(corners[k].Point.Ground());
                    Put(sheet,(byte)skin,level==Level.Near ? (byte)0 : Whole,(ushort)(home|Yards),0);
                }
            }
        }

        // What lies about a house: where it goes, and which part of the house it counts as (City.shader, Cut).
        Sheet heap;
        HousePlan lot;
        ushort own;
        float footing;
        byte part;
        internal const byte Loose=5;

        HousePlan Begin(Structure house,byte part,Sheet sheet)
        {
            (heap,lot,own,footing,this.part)=(sheet,house.City.Plan(),(ushort)house.Id,house.Foundation,part);
            return lot;
        }

        // The heap a fallen house leaves (Laws.Heap), but for what still stands or lies in it (CityFall). It ends at the
        // walls of the house next door.
        internal void Heap(Structure house,Func<Vector2,bool> taken,Sheet sheet)
        {
            var plan=Begin(house,0,sheet);
            uint draw=plan.Seed^0x7a11u;
            float Next() => Dice.Roll(ref draw);
            float Top(Vector2 p)
            {
                float high=house.Heap.At(p);
                float bump=.5f*(Mathf.PerlinNoise(p.x*.9f+plan.Seed%97,p.y*.9f)-.35f)+.22f*(Mathf.PerlinNoise(p.x*2.7f,p.y*2.7f+plan.Seed%89)-.5f);
                return high+bump*Mathf.Clamp01(high/.6f);
            }
            const float cell=.5f;
            var half=plan.Half+Vector2.one*house.Spill;
            int wide=Mathf.CeilToInt(2*half.x/cell), deep=Mathf.CeilToInt(2*half.y/cell);
            var tops=new float[(wide+1)*(deep+1)];
            for (int x=0;x<=wide;x++) for (int z=0;z<=deep;z++) tops[x*(deep+1)+z]=Top(new Vector2(x*cell-half.x,z*cell-half.y));
            for (int x=0;x<wide;x++)
            for (int z=0;z<deep;z++)
            {
                Vector3 P(int i,int j) => new((x+i)*cell-half.x,tops[(x+i)*(deep+1)+z+j]-.03f,(z+j)*cell-half.y);
                var (a,b,c,d)=(P(0,0),P(1,0),P(1,1),P(0,1));
                if (Mathf.Max(a.y,b.y,Mathf.Max(c.y,d.y))<=0 || taken(((a+c)*.5f).Ground())) continue;
                Quad(Rubble,a,b,c,d,Dust,Top);
            }
            // Broken bricks and lumps of concrete between the large pieces.
            for (int k=Mathf.RoundToInt(4*half.x*half.y*2.4f);k>0;k--)
            {
                var at=new Vector2((2*Next()-1)*half.x,(2*Next()-1)*half.y);
                bool slab=k%4==0;
                float edge=Fragment(.2f,Lump,Next());
                var size=new Vector3(edge,Mathf.Min(slab ? HousePlan.Slab : HousePlan.Outer,.55f*edge),(.55f+.35f*Next())*edge);
                var turn=Quaternion.Euler((Next()-.5f)*70,360*Next(),(Next()-.5f)*70);
                float shade=.85f+.2f*Next();
                if (Top(at)<=.05f || taken(at)) continue;
                Block(at.World(Top(at)+.04f),size,turn,slab ? HouseMesh.Skin.Concrete : HouseMesh.Skin.Brick,slab ? Cement : Bricks*shade);
            }
        }
        internal const float Lump=1; // Metres. What is longer in the heap of a fallen house is a piece of its walls and floors (CityFall).

        // Broken masonry has so many pieces longer than r as r^-2.5 (docs/FORMULAS.md, "What falls out of a breach"): how long the
        // next one is, and how much of the whole is in pieces shorter than that.
        const float Sizes=2.5f;
        static float Fragment(float finest,float largest,float roll) =>
            finest*Mathf.Pow(1-roll*(1-Mathf.Pow(finest/largest,Sizes)),-1/Sizes);
        internal static float Crumbled(float shorter,float largest) => Mathf.Pow(shorter/largest,3-Sizes);

        internal static readonly Color Bricks=new(.70f,.62f,.51f,1), Dust=new(.72f,.675f,.60f,1), Cement=new(.66f,.635f,.58f,1), Rust=new(.30f,.21f,.15f,1);

        // What a hit took out of a wall or a deck lies below it, on both sides of the wall (docs/FORMULAS.md, "What falls out
        // of a breach"). `clear` says how many metres are free in front of the wall.
        internal void Breach(Structure house,Structure.WallHit hit,float[] decks,Battlefield map,float clear,Sheet sheet)
        {
            const float finest=.12f, largest=.6f, wide=1.44f;
            var plan=Begin(house,Loose,sheet);
            var gap=hit.Opening(house);
            var from=gap.center;
            uint draw=PersonalKit.MixKey(unchecked((uint)(house.Id*7919+Mathf.RoundToInt(from.x*16)*397+Mathf.RoundToInt(from.z*16)*31+Mathf.RoundToInt(from.y*4))));
            float Next() => Dice.Roll(ref draw);
            bool roof=hit.OnRoof;
            Vector2 outward=hit.Normal, along=roof ? Vector2.right : Vector2.Perpendicular(outward);
            float thick=roof ? HousePlan.Slab : HousePlan.Outer, gone=wide*(roof ? wide : gap.size.y)*thick;
            float small=Crumbled(finest,largest);

            // Whatever is smaller than half a brick makes a heap at the foot, as steep as rubble lies.
            var heaps=new (Vector2 foot,Vector2 away,float on,float reach)[roof ? 1 : 2];
            for (int k=0;k<heaps.Length;k++)
            {
                var away=k==0 ? outward : -outward;
                var foot=hit.Point.Ground()-(k==0 ? 0 : thick)*outward;
                float volume=gone*small/heaps.Length/Laws.RubbleSlope*(roof ? 1 : 2), ridge=roof ? 0 : wide, reach=.7f;
                for (int i=0;i<8;i++) reach-=((Mathf.PI/3*reach+ridge)*reach*reach-volume)/((Mathf.PI*reach+2*ridge)*reach);
                if (k==0 && !roof && (Door(foot) || clear<reach)) reach=0;
                heaps[k]=(foot,away,Rest(foot+.2f*away),reach);
                Heap(heaps[k]);
            }
            float left=gone*(1-small);
            for (int i=0;i<160 && left>0;i++)
            {
                float edge=Fragment(finest,largest,Next());
                var size=new Vector3(edge,Mathf.Min(thick,.55f*edge),(.55f+.35f*Next())*edge);
                float bulk=size.x*size.y*size.z;
                if (bulk>left+.004f) continue;
                left-=bulk;
                // The burst throws one in four back out onto the deck.
                bool front=roof || Next()<.5f, flung=roof && Next()<.25f;
                float high=from.y+(roof ? 0 : (Next()-.5f)*gap.size.y);
                var start=roof ? from.Ground()+new Vector2(Next()-.5f,Next()-.5f)*wide :
                    hit.Point.Ground()+along*((Next()-.5f)*wide)+(front ? .1f : -thick-.1f)*outward;
                // Most drop at the foot of the wall, a few fly.
                float seconds=Mathf.Sqrt(2*Mathf.Max(0,high-Rest(start))/Shell.Gravity), speed=3*Mathf.Pow(Next(),2);
                var way=roof ? new Vector2(Next()-.5f,Next()-.5f) : ((front ? 1 : -1)*outward+along*(.9f*(Next()-.5f))).normalized;
                var at=start+way*Mathf.Min(speed*seconds,roof ? .8f : Mathf.Max(0,(front ? clear : 1.6f)-.1f-.5f*edge));
                if (flung) at=from.Ground()+way.normalized*(.62f*wide+2.2f*Mathf.Pow(Next(),2));
                if (flung ? !OnDeck(at) : front && !roof && Door(at)) continue;
                float lies=flung ? hit.Point.y : Rest(at);
                foreach (var heap in heaps) if (Mathf.Abs(heap.on-lies)<.3f) lies+=Top(heap,at);
                bool flat=Next()<.7f;
                var turn=Quaternion.Euler((Next()-.5f)*(flat ? 24 : 90),360*Next(),(Next()-.5f)*(flat ? 24 : 90));
                Block(at.World(lies+.35f*size.y),size,turn,roof || i%4==0 ? HouseMesh.Skin.Concrete : HouseMesh.Skin.Brick,
                    (roof || i%4==0 ? Cement : Bricks)*(.8f+.25f*Next()));
            }
            if (roof) Bars();

            bool Door(Vector2 at) => (at-house.Entry).sqrMagnitude<1.2f*1.2f;

            bool OnDeck(Vector2 at)
            {
                for (int i=0;i<decks.Length;i+=6)
                    if (Mathf.Abs(decks[i+4]-hit.Point.y)<.05f && at.x>decks[i] && at.x<decks[i+3] && at.y>decks[i+2] && at.y<decks[i+5]) return true;
                return false;
            }

            // The highest thing below the hole there: a floor, a lower roof or the ground.
            float Rest(Vector2 at)
            {
                float top=float.NegativeInfinity;
                for (int i=0;i<decks.Length;i+=6)
                    if (decks[i+4]<from.y-.4f && at.x>decks[i] && at.x<decks[i+3] && at.y>decks[i+2] && at.y<decks[i+5]) top=Mathf.Max(top,decks[i+4]);
                if (top>float.NegativeInfinity) return top;
                foreach (var room in house.City.Parts) if (room.Contains(at)) return HousePlan.Plinth;
                return map.Natural(plan.ToWorld(at))-footing;
            }

            float Top((Vector2 foot,Vector2 away,float on,float reach) heap,Vector2 at)
            {
                var off=at-heap.foot;
                if (!roof && Vector2.Dot(off,heap.away)<0) return 0;
                float side=roof ? 0 : Mathf.Clamp(Vector2.Dot(off,along),-.5f*wide,.5f*wide);
                return Laws.RubbleSlope*Mathf.Max(0,heap.reach-(off-side*along).magnitude)*(.7f+.6f*Mathf.PerlinNoise(at.x*5+plan.Seed%97,at.y*5));
            }

            void Heap((Vector2 foot,Vector2 away,float on,float reach) heap)
            {
                if (heap.reach<=0) return;
                const float cell=.14f;
                var across=roof ? Vector2.up : heap.away;
                int far=Mathf.CeilToInt(heap.reach/cell), half=Mathf.CeilToInt((heap.reach+(roof ? 0 : .5f*wide))/cell);
                for (int x=-half;x<half;x++)
                for (int z=roof ? -far : 0;z<far;z++)
                {
                    Vector3 P(int i,int j) { var at=heap.foot+along*((x+i)*cell)+across*((z+j)*cell); return at.World(heap.on+Top(heap,at)-.02f); }
                    var (a,b,c,d)=(P(0,0),P(1,0),P(1,1),P(0,1));
                    if (Mathf.Max(a.y,b.y,Mathf.Max(c.y,d.y))>heap.on) Quad(Rubble,a,b,c,d,Dust,at => Top(heap,at));
                }
            }

            // The steel of the deck stays in its edge and hangs into the hole.
            void Bars()
            {
                const float apart=.2f, steel=.014f;
                for (int axis=0;axis<2;axis++)
                for (int end=-1;end<=1;end+=2)
                for (float line=-.5f*wide+.5f*apart;line<.5f*wide;line+=apart)
                {
                    var inward=(axis==0 ? Vector2.right : Vector2.up)*-end;
                    var at=(from.Ground()+(axis==0 ? Vector2.up : Vector2.right)*line-inward*(.5f*wide+.25f)).World(hit.Point.y-.6f*thick);
                    float length=.35f+.3f*Next(), droop=0;
                    for (int piece=0;piece<3;piece++)
                    {
                        var way=Quaternion.LookRotation(inward.World(0))*Quaternion.Euler(droop,(Next()-.5f)*14*piece,0);
                        var next=at+way*new Vector3(0,0,length);
                        Block((at+next)*.5f,new(steel,steel,length),way,HouseMesh.Skin.Zinc,Rust);
                        at=next;
                        droop+=60*Next();
                        length=.06f+.34f*Mathf.Pow(Next(),2);
                    }
                }
            }
        }

        void Quad(byte skin,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color tint,Func<Vector2,float> top=null)
        {
            var normal=Vector3.Cross(b-a,d-a).normalized;
            if (top!=null && normal.y<0) normal=-normal;
            Span<Vector3> at=stackalloc[]{a,b,c,d};
            for (int k=0;k<4;k++)
            {
                var p=at[k];
                var n=top!=null ? Slope(p) : normal;
                var on=Mathf.Abs(normal.y)>.5f ? new Vector2(p.x,p.z) : Mathf.Abs(normal.x)>Mathf.Abs(normal.z) ? new Vector2(p.z,p.y) : new Vector2(p.x,p.y);
                var axis=lot.ToWorld(n.Ground())-lot.Center;
                corners[k]=new HouseMesh.Corner { Point=lot.ToWorld(p.Ground()).World(p.y),Normal=axis.World(n.y),At=on,Tint=tint,Rain=new(p.y+1,3) };
            }
            Put(heap,skin,part,own,footing);

            Vector3 Slope(Vector3 p)
            {
                const float by=.3f;
                return new Vector3(top(new(p.x-by,p.z))-top(new(p.x+by,p.z)),2*by,top(new(p.x,p.z-by))-top(new(p.x,p.z+by))).normalized;
            }
        }

        void Block(Vector3 middle,Vector3 size,Quaternion turn,HouseMesh.Skin skin,Color tint)
        {
            tint.a=1;
            size*=.5f;
            Vector3 P(float x,float y,float z) => middle+turn*new Vector3(x*size.x,y*size.y,z*size.z);
            Side(P(-1,1,-1),P(-1,1,1),P(1,1,1),P(1,1,-1));
            Side(P(-1,-1,-1),P(-1,1,-1),P(1,1,-1),P(1,-1,-1));
            Side(P(1,-1,1),P(1,1,1),P(-1,1,1),P(-1,-1,1));
            Side(P(-1,-1,1),P(-1,1,1),P(-1,1,-1),P(-1,-1,-1));
            Side(P(1,-1,-1),P(1,1,-1),P(1,1,1),P(1,-1,1));
            void Side(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
            {
                // Out from the middle, whichever way the corners run.
                if (Vector3.Dot(Vector3.Cross(b-a,d-a),a+c-2*middle)<0) (b,d)=(d,b);
                Quad((byte)skin,a,b,c,d,tint);
            }
        }

        // The four corners as they are now. What stands on the ground goes on into it, as the walls do.
        // `back` says how many metres behind the wall it really is, if it is laid on one and that shows.
        void Put(Sheet sheet,byte skin,byte wall,ushort home,float ground,float back=0)
        {
            var to=skin is (byte)HouseMesh.Skin.Bars or (byte)HouseMesh.Skin.Lattice ? sheet.Pierced : sheet.Points;
            var across=Vector3.Cross(corners[2].Point-corners[0].Point,corners[3].Point-corners[1].Point);
            // Clockwise as seen from outside.
            bool turn=Vector3.Dot(across,corners[0].Normal)<0;
            var point=new Point { Home=home,Skin=skin,Wall=wall,Nw=Tiny(back/2) };
            var (low,high)=(sheet.Low,sheet.High);
            var normal=Vector3.zero;
            for (int k=0;k<4;k++)
            {
                ref var c=ref corners[turn ? (4-k)&3 : k];
                var at=c.Point;
                float up=c.At.y;
                at.y+=ground;
                if (back==0 && Mathf.Abs(c.Rain.x)<.02f && Mathf.Abs(c.Normal.y)<.5f) { at.y-=.6f; up-=.6f; }
                (low,high)=(Vector3.Min(low,at),Vector3.Max(high,at));
                // Only a heap has more than one.
                if (k==0 || !c.Normal.Equals(normal))
                {
                    normal=c.Normal;
                    var n=c.Normal.normalized;
                    (point.Nx,point.Ny,point.Nz)=(Tiny(n.x),Tiny(n.y),Tiny(n.z));
                }
                if (k==0) point.Tint=c.Tint;
                (point.At,point.Along,point.Up,point.Foot,point.Crown)=(at,Short(c.At.x),Short(up),Share(c.Rain.x),Share(c.Rain.y));
                to.Add(point);
            }
            (sheet.Low,sheet.High)=(low,high);
            static sbyte Tiny(float v) => (sbyte)Mathf.RoundToInt(Mathf.Clamp(v,-1,1)*127);
            static ushort Share(float v) => (ushort)Mathf.RoundToInt(Mathf.Clamp01(v/16)*65535);
            static short Short(float v) => (short)Mathf.RoundToInt(Mathf.Clamp(v/128,-1,1)*32767);
        }
    }
}
