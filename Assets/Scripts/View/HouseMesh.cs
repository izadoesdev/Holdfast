using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What a planned house looks like. Every wall, floor and step comes from HousePlan, the same ones that stop bullets.
    // This adds what the masonry carries: frames, bars, shutters, tanks, cables and finishes, all typical for the city.
    internal sealed class HouseMesh
    {
        internal enum Skin : byte { Brick, Block, Plaster, Stone, Concrete, Roof, Shutter, Sheet, Frame, Glass, Bars, Zinc, Plastic, Cloth, Inside, Dark, Lattice }
        internal struct Corner
        {
            internal Vector3 Point,Normal;
            internal Vector2 At;   // Metres along and up the surface.
            internal Color Tint;   // Alpha tells how worn it is.
            internal Vector2 Rain; // Metres above the ground and below the top of the wall: splash and streaks.
        }
        internal readonly List<Corner>[] Quads=new List<Corner>[System.Enum.GetValues(typeof(Skin)).Length];
        internal HouseMesh() { for (int i=0;i<Quads.Length;i++) Quads[i]=new(); }

        Vector2 origin,left,into;
        float ground,crown,worn;
        Vector2 slip; // No two houses start at the same place in a surface.
        uint draw;
        float Next() => Dice.Roll(ref draw);
        T Pick<T>(params T[] of) => of[(int)(Next()*of.Length)];

        static Color Rgb(int hex) => new((hex>>16&255)/255f,(hex>>8&255)/255f,(hex&255)/255f);
        static readonly Color[] brick={ Rgb(0xB3A386),Rgb(0xBFB193),Rgb(0xA4957B),Rgb(0xAC957A),Rgb(0xC4B89C),Rgb(0x9A8B74),Rgb(0xB8A88A) };
        static readonly Color[] block={ Rgb(0xA59C8A),Rgb(0xB3A88F),Rgb(0x958F83),Rgb(0xBBAF95),Rgb(0x8C8579) };
        static readonly Color[] plaster={ Rgb(0xBEB196),Rgb(0xC9BDA4),Rgb(0xB3A383),Rgb(0xA69D8B),Rgb(0xC6B48D),Rgb(0xB5A892),Rgb(0x9E9482),Rgb(0xBFA98C),Rgb(0xA9AFA6),Rgb(0xC1A487),Rgb(0xCFC8B8) };
        static readonly Color[] stone={ Rgb(0xC7BA9B),Rgb(0xBCAB88),Rgb(0xCFC5AC) };
        static readonly Color[] paint={ Rgb(0x6F8792),Rgb(0x7E8F82),Rgb(0x8C5A47),Rgb(0xB9B4A6),Rgb(0x55666E),Rgb(0x9A8D74),Rgb(0x7A3B34),Rgb(0x4F6A5E) };
        static readonly Color[] frames={ Rgb(0xC9C5BA),Rgb(0x6A5140),Rgb(0x4D5A55),Rgb(0x8B8F90) };
        static readonly Color concrete=Rgb(0xA9A294);

        // What nobody will see of a house is not laid at all: surfaces, a bit for each, and whatever looks down.
        internal int Unseen;
        internal bool Grounded;
        // Seen from above the city: nothing rounder than a tank stands for itself there.
        internal bool Distant;
        bool Lost(Skin skin) => (Unseen>>(int)skin&1)!=0;
        // The metres a pixel shows at the least where this is seen, 0 from close by: what is smaller there has gone.
        internal float Grain;
        bool Coarse => Grain>0;
        // Two pixels wide or sixteen in all. The edge of a slab never goes: without it the house stands open at every floor,
        // and a low sun shines through it. How deep a window sits in its wall City.shader draws.
        internal bool Small(Skin skin,float narrow,float area) => skin switch
        {
            Skin.Glass or Skin.Shutter or Skin.Dark or Skin.Sheet => narrow<.1f,
            Skin.Brick or Skin.Block or Skin.Plaster or Skin.Stone or Skin.Inside => narrow<HousePlan.Slab-.01f,
            Skin.Bars or Skin.Frame => true,
            _ => narrow<1.7f*Grain && area<2 || area<16*Grain*Grain
        };

        void Quad(Skin skin,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 normal,Vector2 ta,Vector2 tb,Vector2 tc,Vector2 td,Color tint)
        {
            tint.a=worn;
            var quads=Quads[(int)skin];
            normal=(left*normal.x+into*normal.z).World(normal.y);
            var start=skin is Skin.Bars or Skin.Lattice ? default : skin is Skin.Plaster or Skin.Concrete ? slip : new Vector2(slip.x,0);
            void Add(Vector3 p,Vector2 t) => quads.Add(new Corner { Point=(origin+left*p.x+into*p.z).World(p.y),Normal=normal,At=t+start,Tint=tint,
                Rain=new(p.y-ground,Mathf.Max(0,crown-p.y)) });
            Add(a,ta);
            Add(b,tb);
            Add(c,tc);
            Add(d,td);
        }

        const int Below=1, Above=2, Left=4, Right=8, Near=16, Far=32, All=63;
        void Box(Skin skin,Vector3 low,Vector3 high,Color tint,int faces=All,Vector2 shift=default)
        {
            if (Lost(skin) || high.x-low.x<.001f || high.y-low.y<.001f || high.z-low.z<.001f) return;
            if (Grounded && skin!=Skin.Cloth) faces&=~Below;
            float x0=low.x,x1=high.x,y0=low.y,y1=high.y,z0=low.z,z1=high.z;
            // Tanks and dishes are judged as a whole (CityMasonry.Hidden).
            if (Coarse && skin is not (Skin.Plastic or Skin.Zinc))
            {
                // With a little to spare: whether one on the limit stays is for the finished piece.
                bool Gone(float a,float b) => Small(skin,1.01f*Mathf.Min(a,b),1.02f*a*b);
                if (Gone(x1-x0,z1-z0)) faces&=~(Below|Above);
                if (Gone(z1-z0,y1-y0)) faces&=~(Left|Right);
                if (Gone(x1-x0,y1-y0)) faces&=~(Near|Far);
                if (faces==0) return;
            }
            void Face(int bit,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 n)
            {
                if ((faces & bit)==0) return;
                Vector2 At(Vector3 p) => shift+(n.y!=0 ? new Vector2(p.x,p.z) : n.x!=0 ? new Vector2(p.z,p.y) : new Vector2(p.x,p.y));
                Quad(skin,a,b,c,d,n,At(a),At(b),At(c),At(d),tint);
            }
            Face(Below,new(x0,y0,z0),new(x1,y0,z0),new(x1,y0,z1),new(x0,y0,z1),Vector3.down);
            Face(Above,new(x0,y1,z0),new(x1,y1,z0),new(x1,y1,z1),new(x0,y1,z1),Vector3.up);
            Face(Left,new(x0,y0,z0),new(x0,y1,z0),new(x0,y1,z1),new(x0,y0,z1),Vector3.left);
            Face(Right,new(x1,y0,z0),new(x1,y1,z0),new(x1,y1,z1),new(x1,y0,z1),Vector3.right);
            Face(Near,new(x0,y0,z0),new(x1,y0,z0),new(x1,y1,z0),new(x0,y1,z0),Vector3.back);
            Face(Far,new(x0,y0,z1),new(x1,y0,z1),new(x1,y1,z1),new(x0,y1,z1),Vector3.forward);
        }
        void Box(Skin skin,Bounds b,Color tint,int faces=All) => Box(skin,b.min,b.max,tint,faces);

        // Something fixed to a wall: metres along it, up, and out from its outer face.
        void On(HousePlan.Wall wall,Skin skin,float from,float to,float bottom,float top,float near,float far,Color tint,int faces=All)
        {
            float a=wall.Line-wall.Into*near, b=wall.Line-wall.Into*far;
            if (a>b) (a,b)=(b,a);
            if (wall.AlongX) Box(skin,new(from,bottom,a),new(to,top,b),tint,faces);
            else Box(skin,new(a,bottom,from),new(b,top,to),tint,faces);
        }

        void Tube(Skin skin,Vector3 a,Vector3 b,float radius,Color tint,int sides=8,bool caps=false)
        {
            if (Lost(skin) || Distant && skin>Skin.Roof && radius<.7f) return;
            var axis=(b-a).normalized;
            var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f ? Vector3.right : Vector3.up).normalized;
            var v=Vector3.Cross(axis,u);
            float length=(b-a).magnitude;
            Vector3 Out(int i)
            {
                float t=i*2*Mathf.PI/sides;
                return u*Mathf.Cos(t)+v*Mathf.Sin(t);
            }
            for (int i=0;i<sides;i++)
            {
                var (p,q)=(Out(i),Out(i+1));
                float s=i*2*Mathf.PI*radius/sides, t=(i+1)*2*Mathf.PI*radius/sides;
                Quad(skin,a+p*radius,a+q*radius,b+q*radius,b+p*radius,((p+q)*.5f).normalized,new(s,0),new(t,0),new(t,length),new(s,length),tint);
                if (caps && i%2==0)
                {
                    var r=Out(i+2);
                    Quad(skin,b,b+p*radius,b+q*radius,b+r*radius,axis,default,p*radius,q*radius,r*radius,tint);
                }
            }
        }

        Skin front,rest,bare,laid;
        Color frontTint,restTint,bareTint,frame,door;
        Color roof;
        bool shades,screens;
        // How far up the render of the side walls goes, and from where the walls are as the mason left them.
        float render,unfinished;
        // The edge of the slab stands out as a band, lies flush in the wall or is under the render.
        enum Edge { Band, Flush, Hidden }
        Edge edge;
        float plinth;
        enum Grille { Straight, Crossed, Fan }
        Grille grille;
        // How deep the walls go into the ground, so that none hangs over it where it falls away.
        const float Footing=.6f;

        // What the wall wears at the height of its foot, up to which height, and what follows above.
        (Skin skin,Color tint,float upTo,Skin above,Color aboveTint) Finish(HousePlan.Wall wall)
        {
            var (skin,tint)=wall.Street ? (front,frontTint) : (rest,restTint);
            if (wall.Bottom>=unfinished) return (bare,bareTint,float.MaxValue,bare,bareTint);
            if (!wall.Street && render>wall.Bottom) return (Skin.Plaster,frontTint,render,skin,tint);
            return (skin,tint,float.MaxValue,skin,tint);
        }

        // Shut: nobody looks into it. What only the rooms see is left out, and so is what lies against something else.
        bool shut;
        internal void Add(HousePlan plan,float level=0,bool middle=false,bool shut=false)
        {
            this.shut=shut;
            (origin,left,into)=(plan.Center,plan.ToWorld(Vector2.right)-plan.Center,plan.ToWorld(Vector2.up)-plan.Center);
            bool mended=Dress(plan.Seed,plan.Floors,plan.Mosque,level);
            foreach (var wall in plan.Walls) Masonry(plan,wall);
            foreach (var deck in plan.Decks) Deck(deck,mended);
            foreach (var step in plan.Steps) Box(Skin.Concrete,step,concrete);
            RoofLife(plan,middle);
        }

        // What it is built of, finished in and how old it looks. Returns whether its roof was mended.
        bool Dress(uint seed,int floors,bool mosque,float level)
        {
            draw=seed^0x51ce;
            slip=new(8*Next(),8*Next());
            ground=level;
            crown=HousePlan.Deck(floors)+HousePlan.Parapet;
            worn=.25f+.75f*Next();
            // A plot is built when there is money: the face to the street gets render or stone, the sides stay as laid.
            float pick=Next();
            (rest,restTint)=pick<.52f ? (Skin.Brick,Pick(brick)) : pick<.82f ? (Skin.Block,Pick(block)) : (Skin.Plaster,Pick(plaster));
            pick=Next();
            (front,frontTint)=mosque || pick<.4f ? (Skin.Plaster,Pick(plaster)) : pick<.5f ? (Skin.Stone,Pick(stone)) : (rest,restTint);
            frame=Pick(frames);
            door=Pick(paint);
            roof=Pick(Rgb(0xB1A691),Rgb(0xA39A89),Rgb(0xB8AB90),Rgb(0x8F897D),Rgb(0xA89A80));
            shades=Next()<.55f;
            screens=Next()<.28f;
            // Money ran out half way up, or the storey on top came years later.
            pick=Next();
            render=rest!=Skin.Plaster && pick<.24f ? .8f+1.8f*Next() : 0;
            (bare,bareTint)=Next()<.6f ? (Skin.Block,Pick(block)) : (Skin.Brick,Pick(brick));
            unfinished=!mosque && floors>1 && Next()<.24f ? HousePlan.Deck(floors-1) : float.MaxValue;
            pick=Next();
            edge=pick<.3f ? Edge.Band : pick<.65f ? Edge.Flush : Edge.Hidden;
            plinth=Next()<.5f ? 0 : .12f+.33f*Next();
            pick=Next();
            grille=pick<.8f ? Grille.Straight : pick<.92f ? Grille.Crossed : Grille.Fan;
            // Screed under dust, squares of concrete tile, or screed that was mended.
            pick=Next();
            laid=pick<.3f ? Skin.Roof : Skin.Concrete;
            return pick>.85f;
        }

        // A house so far off that only its outline is known: walls up to the edge of the roof, the roof behind them and the
        // head of the stairs. Its windows are too small to see and darken the walls a little.
        internal void Add(Vector2[] ring,int floors,int door,uint seed)
        {
            // Of a wall about a seventh is glass, a quarter as bright (CityMasonry.Put).
            const float panes=.95f;
            (origin,left,into)=(Vector2.zero,Vector2.right,Vector2.up);
            Dress(seed,floors,false,0);
            float deck=HousePlan.Deck(floors);
            for (int i=0;i<ring.Length;i++)
            {
                Vector2 a=ring[i], b=ring[(i+1)%ring.Length], along=(b-a).normalized;
                var (skin,tint)=i==door ? (front,frontTint) : (rest,restTint);
                Upright(skin,a,b,0,crown,new(along.y,-along.x),tint*panes);
                Upright(skin,a,b,deck,crown,new(-along.y,along.x),tint);
            }
            // The screed is laid from the middle of the house: a corner holds no more than 128 m of it (CityMasonry.Point).
            var middle=Vector2.zero;
            foreach (var corner in ring) middle+=corner/ring.Length;
            foreach (var (a,b,c,d) in Ears(ring)) Level(a,b,c,d,deck);
            if (Next()>.7f) return;
            // The stairs come out along one of the walls.
            const float wide=2.4f, deep=3.4f, off=.15f;
            for (int i=0;i<ring.Length;i++)
            {
                Vector2 from=ring[i], along=(ring[(i+1)%ring.Length]-from).normalized, inward=new(-along.y,along.x);
                Vector2 P(float x,float y) => from+along*(off+x)+inward*(off+y);
                Vector2 a=P(0,0), b=P(deep,0), c=P(deep,wide), d=P(0,wide);
                if (!HousePlan.Within(ring,a) || !HousePlan.Within(ring,b) || !HousePlan.Within(ring,c) || !HousePlan.Within(ring,d)) continue;
                float top=deck+HousePlan.HeadRoom;
                Upright(rest,a,b,deck,top,-inward,restTint);
                Upright(rest,b,c,deck,top,along,restTint);
                Upright(rest,c,d,deck,top,inward,restTint);
                Upright(rest,d,a,deck,top,-along,restTint);
                Level(a,b,c,d,top);
                return;
            }

            void Level(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float high) =>
                Quad(laid,a.World(high),b.World(high),c.World(high),d.World(high),Vector3.up,a-middle,b-middle,c-middle,d-middle,roof);

            void Upright(Skin skin,Vector2 a,Vector2 b,float bottom,float top,Vector2 outward,Color tint)
            {
                float length=(b-a).magnitude;
                if (length<.05f) return;
                Quad(skin,a.World(bottom),b.World(bottom),b.World(top),a.World(top),outward.World(0),new(0,bottom),new(length,bottom),new(length,top),new(0,top),tint);
            }
        }

        // Cuts an outline, counterclockwise, into triangles, and gives two that share an edge as one piece.
        static IEnumerable<(Vector2 a,Vector2 b,Vector2 c,Vector2 d)> Ears(Vector2[] ring)
        {
            var open=new List<Vector2>(ring);
            static float Turn(Vector2 a,Vector2 b,Vector2 c) => (b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
            (Vector2 a,Vector2 b,Vector2 c)? held=null;
            for (int i=0, missed=0;open.Count>=3 && missed<=open.Count;)
            {
                Vector2 a=open[i%open.Count], b=open[(i+1)%open.Count], c=open[(i+2)%open.Count];
                bool ear=Turn(a,b,c)>0 && !open.Exists(p => p!=a && p!=b && p!=c && Turn(a,b,p)>=0 && Turn(b,c,p)>=0 && Turn(c,a,p)>=0);
                (i,missed)=ear ? (i,0) : (i+1,missed+1);
                if (!ear) continue;
                open.Remove(b);
                if (held is not { } last) held=(a,b,c);
                else if (last.a==a && last.c==b)
                {
                    yield return (a,last.b,b,c);
                    held=null;
                }
                else
                {
                    yield return (last.a,last.b,last.c,last.a);
                    held=(a,b,c);
                }
            }
            if (held is { } rest) yield return (rest.a,rest.b,rest.c,rest.a);
        }

        void Deck(Bounds deck,bool mended)
        {
            bool ground=deck.min.y<.01f;
            Box(laid,deck,roof,Above);
            // Tar and fresh cement where the rain came through.
            if (mended && deck.max.y>crown-HousePlan.Parapet-.1f)
                for (int k=0;k<1+deck.size.x*deck.size.z/40;k++)
                {
                    var size=new Vector2(1+3*Next(),.8f+2*Next());
                    if (size.x>deck.size.x-.4f || size.y>deck.size.z-.4f) continue;
                    var at=new Vector2(Mathf.Lerp(deck.min.x+.2f,deck.max.x-.2f-size.x,Next()),Mathf.Lerp(deck.min.z+.2f,deck.max.z-.2f-size.y,Next()));
                    Box(Skin.Concrete,new(at.x,deck.max.y,at.y),new(at.x+size.x,deck.max.y+.006f+.003f*k,at.y+size.y),Next()<.3f ? Rgb(0x8A8276) : roof*(.86f+.24f*Next()),All&~Below);
                }
            if (ground) Box(Skin.Concrete,deck,concrete,Left|Right|Near|Far);
            // The roof over the head of the stairs lies in the open and stands out past its walls.
            else if (deck.min.y>crown-HousePlan.Parapet) Box(Skin.Concrete,deck,concrete,Below|Left|Right|Near|Far);
            else Box(Skin.Inside,deck,Rgb(0xC9C3B4),Below|Left|Right|Near|Far);
        }

        static int Outwards(HousePlan.Wall wall) => wall.AlongX ? wall.Into>0 ? Near : Far : wall.Into>0 ? Left : Right;
        static int Inwards(HousePlan.Wall wall) => wall.AlongX ? wall.Into>0 ? Far : Near : wall.Into>0 ? Right : Left;

        // Whether nobody sees the back of what is on or in this wall. Shops and porches stand open.
        bool blind;
        // The sides that can be seen of a thing on an outer wall, and of one that fills its opening from jamb to jamb.
        int Shown(HousePlan.Wall wall) => blind ? All&~Inwards(wall) : All;
        int Filling(HousePlan.Wall wall,int more=0) => blind ? Outwards(wall)|more : All;

        void Masonry(HousePlan plan,HousePlan.Wall wall)
        {
            blind=shut && wall.Into!=0 && (wall.Room<0 || plan.Rooms[wall.Room].Use is not (HousePlan.Use.Porch or HousePlan.Use.Shop));
            var (skin,tint,upTo,above,aboveTint)=Finish(wall);
            // Some stair sheds are clad in sheet metal. Keep the actual walls and door of the head.
            if (wall.Part==HousePlan.Part.StairHead && plan.Seed%5==0) (skin,tint)=(Skin.Zinc,Color.Lerp(door,concrete,.58f));
            bool outdoors=wall.Part!=HousePlan.Part.Partition;
            // The outer face wears the finish of the house, the inner one paint.
            int outer=Outwards(wall);
            foreach (var box in wall.Boxes())
            {
                if (wall.Part==HousePlan.Part.Outside)
                {
                    var (low,high)=(box.min,box.max);
                    if (wall.Storey==0 && low.y<.01f) low.y=-Footing;
                    // Its ends show at the corner of the house and beside a window.
                    int inner=Inwards(wall);
                    int worn=All&~(inner|Below|Above);
                    if (upTo>low.y) Box(skin,low,new(high.x,Mathf.Min(high.y,upTo),high.z),tint,worn);
                    if (upTo<high.y) Box(above,new(low.x,Mathf.Max(low.y,upTo),low.z),high,aboveTint,worn);
                    Box(Skin.Inside,box,Rgb(0xCFC7B2),inner);
                    Box(skin,box,tint,Below|Above);
                }
                else if (outdoors)
                {
                    if (wall.Part==HousePlan.Part.Parapet && screens && wall.Street && box.size.y>.9f)
                    {
                        // Pierced blocks between piers let the air on to the roof where the family sleeps in summer.
                        Lattice(wall,tint,skin);
                        continue;
                    }
                    Box(skin,box,tint,All&~Below);
                }
                else Box(Skin.Inside,box,Rgb(0xCFC7B2));
            }
            if (wall.Part==HousePlan.Part.Parapet)
                Box(Skin.Concrete,wall.Box(wall.From,wall.To,wall.Top,wall.Top+.07f).min-Flat(.035f),wall.Box(wall.From,wall.To,wall.Top,wall.Top+.07f).max+Flat(.035f),concrete);
            if (wall.Part==HousePlan.Part.Outside)
            {
                // Above bare walls the slab always shows.
                bool rough=wall.Bottom>=unfinished;
                if (edge==Edge.Band || rough) Course(wall,Skin.Concrete,wall.Top-(rough ? 0 : .12f),wall.Top+HousePlan.Slab,rough ? .012f : .035f,concrete);
                else if (edge==Edge.Flush) Course(wall,Skin.Concrete,wall.Top,wall.Top+HousePlan.Slab,.004f,concrete);
                else Course(wall,upTo<wall.Top ? above : skin,wall.Top,wall.Top+HousePlan.Slab,0,upTo<wall.Top ? aboveTint : tint);
                if (wall.Storey==0 && plinth>0) Course(wall,Skin.Concrete,-Footing,HousePlan.Plinth+plinth,.03f,concrete*.94f);
                Mend(wall,upTo<wall.Top ? upTo : 0);
            }
            foreach (var gap in wall.Openings) Fit(plan,wall,gap);
        }

        // Runs along a wall from door to door and as deep as it, for its end shows at the corner of the house.
        void Course(HousePlan.Wall wall,Skin skin,float bottom,float top,float proud,Color tint)
        {
            float from=wall.From;
            foreach (var gap in wall.Openings)
                if (gap.Sill<top && gap.Head>bottom)
                {
                    Run(from,gap.From);
                    from=gap.To;
                }
            Run(from,wall.To);

            void Run(float from,float to)
            {
                On(wall,skin,from,to,bottom,top,-HousePlan.Outer,proud,tint,All&~(Below|Above|Inwards(wall)));
                if (proud>0) On(wall,skin,from,to,bottom,top,0,proud,tint,Below|Above);
            }
        }

        // Render never ends in a straight line, and every wall was mended somewhere: where the plaster fell, round a new
        // window, over a pipe.
        void Mend(HousePlan.Wall wall,float line)
        {
            float length=wall.To-wall.From;
            if (line>0) Patch(wall,wall.From,wall.To,line-.05f,line-.02f,.34f,Skin.Plaster,frontTint,false);
            if (length<2 || Next()>.3f) return;
            for (int k=0;k<1+length/14;k++)
            {
                float wide=.5f+Mathf.Min(2.2f,length*.5f)*Next(), from=wall.From+(length-wide)*Next();
                float low=Next()<.5f ? wall.Bottom : wall.Bottom+1.8f*Next(), high=low+.35f+1.3f*Next();
                Patch(wall,from,from+wide,low,Mathf.Min(high,wall.Top-.3f),.22f,Skin.Plaster,Mortar(wall.Street ? frontTint : restTint),true);
            }
        }

        // Where a trowel stopped: long swings with small ones on them, from 0 to 1.
        System.Func<float,float> Trowel()
        {
            float a=6.3f*Next(), b=6.3f*Next(), c=6.3f*Next();
            return at => Mathf.Clamp01(.5f+.28f*Mathf.Sin(at*1.7f+a)+.14f*Mathf.Sin(at*4.9f+b)+.09f*Mathf.Sin(at*13+c)+.07f*Mathf.Sin(at*37+a+b));
        }

        // Cement of the same sand as the wall, never far from its colour.
        Color Mortar(Color wall) => Color.Lerp(wall,Pick(concrete,Rgb(0x9C968A),Rgb(0xB0A796)),.3f+.4f*Next());

        // A thin skin of render with an uneven edge on top, and all round when it is a patch.
        void Patch(HousePlan.Wall wall,float from,float to,float bottom,float top,float ragged,Skin skin,Color tint,bool round)
        {
            const float proud=.006f;
            int n=Mathf.Max(6,Mathf.CeilToInt((to-from)/.07f));
            float line=wall.Line-wall.Into*proud;
            Vector3 P(float along,float y) => wall.AlongX ? new(along,y,line) : new(line,y,along);
            var out_=wall.AlongX ? new Vector3(0,0,-wall.Into) : new Vector3(-wall.Into,0,0);
            var (over,under)=(Trowel(),Trowel());
            float middle=Mathf.Lerp(bottom,top,.3f+.4f*Next());
            if (Coarse) return; // No strip of it is wider than a hand.
            (float low,float high) At(float along)
            {
                float low=bottom, high=top+ragged*over(along);
                if (round)
                {
                    float t=2*(along-from)/(to-from)-1, open=Mathf.Sqrt(Mathf.Max(0,1-t*t*t*t))*(.7f+.3f*over(along*2));
                    low=bottom<=wall.Bottom+.01f ? bottom : Mathf.Lerp(middle,bottom+ragged*under(along),open);
                    high=Mathf.Lerp(low==bottom ? bottom : middle,high,open);
                }
                return (low,Mathf.Min(high,wall.Top));
            }
            float b=from;
            var q=At(b);
            for (int i=0;i<n;i++)
            {
                var (a,p)=(b,q);
                b=Mathf.Lerp(from,to,(i+1)/(float)n);
                q=At(b);
                bool free=true;
                foreach (var gap in wall.Openings)
                    free&=gap.To<a-.02f || gap.From>b+.02f || gap.Head<Mathf.Min(p.low,q.low) || gap.Sill>Mathf.Max(p.high,q.high)+.02f;
                if (free) Quad(skin,P(a,p.low),P(b,q.low),P(b,q.high),P(a,p.high),out_,new(a,p.low),new(b,q.low),new(b,q.high),new(a,p.high),tint);
            }
        }

        // Welded by the smith round the corner, each family to its own taste.
        void Grate(HousePlan.Wall wall,HousePlan.Opening gap)
        {
            const float bar=.008f, step=.17f;
            if (grille==Grille.Straight)
            {
                On(wall,Skin.Bars,gap.From,gap.To,gap.Sill,gap.Head,-.045f,-.04f,frame,Filling(wall));
                return;
            }
            float line=wall.Line+wall.Into*.045f, wide=gap.To-gap.From, high=gap.Head-gap.Sill;
            void Rod(float x0,float y0,float x1,float y1)
            {
                Vector3 P(float x,float y) => wall.AlongX ? new(gap.From+x,gap.Sill+y,line) : new(line,gap.Sill+y,gap.From+x);
                Tube(Skin.Frame,P(x0,y0),P(x1,y1),bar,frame,4);
            }
            foreach (float y in new[]{.02f,high-.02f}) Rod(0,y,wide,y);
            if (grille==Grille.Crossed)
                for (float c=step;c<wide+high;c+=step)
                {
                    // Both diagonals of the same slope, cut off at the edges.
                    float x0=Mathf.Max(0,c-high), x1=Mathf.Min(wide,c);
                    Rod(x0,c-x0,x1,c-x1);
                    Rod(wide-x0,c-x0,wide-x1,c-x1);
                }
            else
            {
                float middle=wide*.5f;
                for (float radius=middle-.03f;radius>.1f;radius*=.55f)
                    for (int k=0;k<10;k++)
                    {
                        float a=k*Mathf.PI/10, b=(k+1)*Mathf.PI/10;
                        float tall=Mathf.Min(1,(high-.05f)/radius);
                        Rod(middle+Mathf.Cos(a)*radius,Mathf.Sin(a)*radius*tall,middle+Mathf.Cos(b)*radius,Mathf.Sin(b)*radius*tall);
                    }
                for (float x=step*.5f;x<wide;x+=step) Rod(x,0,x,high);
            }
        }
        static Vector3 Flat(float by) => new(by,0,by);

        void Lattice(HousePlan.Wall wall,Color tint,Skin skin)
        {
            float length=wall.To-wall.From;
            int bays=Mathf.Max(1,Mathf.RoundToInt(length/2.2f));
            for (int k=0;k<=bays;k++)
            {
                float at=Mathf.Lerp(wall.From+.12f,wall.To-.12f,k/(float)bays);
                Box(skin,wall.Box(at-.12f,at+.12f,wall.Bottom,wall.Top),tint);
            }
            Box(skin,wall.Box(wall.From,wall.To,wall.Bottom,wall.Bottom+.28f),tint);
            Box(Skin.Lattice,wall.Box(wall.From,wall.To,wall.Bottom+.28f,wall.Top),tint);
        }

        void Fit(HousePlan plan,HousePlan.Wall wall,HousePlan.Opening gap)
        {
            float width=gap.To-gap.From, middle=(gap.From+gap.To)*.5f;
            switch (gap.Kind)
            {
                case HousePlan.Gap.Window:
                case HousePlan.Gap.Vent:
                {
                    const float back=-.14f, bar=.05f;
                    int first=wall.AlongX ? Left : Near, last=wall.AlongX ? Right : Far;
                    On(wall,Skin.Frame,gap.From,gap.From+bar,gap.Sill,gap.Head,back,back+.05f,frame,Filling(wall,last));
                    On(wall,Skin.Frame,gap.To-bar,gap.To,gap.Sill,gap.Head,back,back+.05f,frame,Filling(wall,first));
                    On(wall,Skin.Frame,gap.From,gap.To,gap.Head-bar,gap.Head,back,back+.05f,frame,Filling(wall,Below));
                    On(wall,Skin.Frame,gap.From,gap.To,gap.Sill,gap.Sill+bar,back,back+.05f,frame,Filling(wall,Above));
                    if (width>.8f) On(wall,Skin.Frame,middle-.025f,middle+.025f,gap.Sill,gap.Head,back,back+.05f,frame,Filling(wall,first|last));
                    if (width>.8f) On(wall,Skin.Frame,gap.From,gap.To,gap.Head-.42f,gap.Head-.38f,back,back+.05f,frame,Filling(wall,Below|Above));
                    On(wall,Skin.Glass,gap.From,gap.To,gap.Sill,gap.Head,back+.02f,back+.026f,Color.white,Filling(wall));
                    // Curtains keep the sun out behind most panes. City.shader paints those that are seen from outside.
                    if (Next()<.6f) On(wall,Skin.Cloth,gap.From,gap.From+width*(.35f+.65f*Next()),gap.Sill,gap.Head,-.25f,-.24f,Pick(plaster)*Pick(1,.9f,.75f),blind ? 0 : All);
                    if (wall.Storey==0 || Next()<.45f) Grate(wall,gap);
                    On(wall,Skin.Concrete,gap.From-.08f,gap.To+.08f,gap.Sill-.07f,gap.Sill,-.1f,.06f,concrete,Shown(wall));
                    if (shades) On(wall,Skin.Concrete,gap.From-.15f,gap.To+.15f,gap.Head+.05f,gap.Head+.13f,0,wall.Street ? .5f : .3f,concrete,Shown(wall));
                    else On(wall,Skin.Concrete,gap.From-.12f,gap.To+.12f,gap.Head,gap.Head+.16f,-.02f,.02f,concrete,Shown(wall));
                    if (gap.Kind==HousePlan.Gap.Window && Next()<.3f) Cooler(wall,gap);
                    break;
                }
                case HousePlan.Gap.Shutter:
                    Shop(plan,wall,gap);
                    break;
                case HousePlan.Gap.Porch:
                {
                    if (width>3.4f) Post(wall,middle);
                    On(wall,Skin.Concrete,gap.From-.1f,gap.To+.1f,.0f,.15f,0,.35f,concrete);
                    break;
                }
                case HousePlan.Gap.Door:
                {
                    if (wall.Part==HousePlan.Part.Partition && wall.Beyond>=0 && plan.Rooms[wall.Room].Use!=HousePlan.Use.Porch && plan.Rooms[wall.Beyond].Use!=HousePlan.Use.Porch) break;
                    float near=wall.Into==0 ? -.03f : -.12f;
                    On(wall,Skin.Sheet,gap.From,gap.To,gap.Sill,gap.Head,near,near+.045f,door,Filling(wall));
                    if (wall.Part==HousePlan.Part.Outside)
                    {
                        // Two equal steps up to the floor.
                        On(wall,Skin.Concrete,gap.From-.15f,gap.To+.15f,0,gap.Sill,0,.32f,concrete,Shown(wall));
                        On(wall,Skin.Concrete,gap.From-.3f,gap.To+.3f,-Footing,gap.Sill*.5f,0,.64f,concrete,Shown(wall));
                        On(wall,Skin.Concrete,gap.From-.35f,gap.To+.35f,gap.Head+.12f,gap.Head+.22f,0,.8f,concrete,Shown(wall));
                    }
                    break;
                }
            }
        }

        void Post(HousePlan.Wall wall,float at)
        {
            On(wall,Skin.Concrete,at-.13f,at+.13f,.18f,HousePlan.Deck(0)+2.62f,-.25f,-.0f,frontTint);
        }

        // Keep the window and the lintel clear, even when two neighbours share the pier between them.
        void Cooler(HousePlan.Wall wall,HousePlan.Opening gap)
        {
            int make=(int)(3*Next());
            float width=make==0 ? .68f : make==1 ? .92f : .79f;
            float h=make==0 ? .46f : make==1 ? .57f : .72f;
            float depth=make==2 ? .56f : .36f;
            float low=gap.Sill+.12f+.42f*Next(),at=(gap.From+gap.To-width)*.5f;
            float left=wall.From,right=wall.To;
            foreach (var other in wall.Openings)
            {
                if (other.To<=gap.From) left=Mathf.Max(left,(other.To+gap.From)*.5f);
                if (other.From>=gap.To) right=Mathf.Min(right,(gap.To+other.From)*.5f);
            }
            bool before=gap.From-left>width+.23f,after=right-gap.To>width+.23f;
            if (before && (!after || Next()<.5f)) at=gap.From-width-.18f;
            else if (after) at=gap.To+.18f;
            else
            {
                low=gap.Sill-.14f-h;
                if (low<wall.Bottom+.12f || at<left || at+width>right) return;
            }
            var casework=Pick(Rgb(0xC4BFB0),Rgb(0x9C9F96),Rgb(0xBCB399),Rgb(0x87938E));
            var dark=Rgb(0x514E44);
            On(wall,Skin.Plastic,at,at+width,low,low+h,.06f,depth,casework,Shown(wall));
            float end=at+width*(make==2 ? .9f : .71f);
            On(wall,Skin.Shutter,at+.06f,end,low+.06f,low+h-.06f,depth,depth+.012f,dark,Outwards(wall));
            for (int i=1;i<=4;i++)
            {
                float y=low+.06f+i*(h-.12f)/5;
                On(wall,Skin.Frame,at+.06f,end,y,y+.018f,depth+.012f,depth+.032f,casework,Outwards(wall)|Above);
            }
            foreach (float x in new[]{at+.08f,at+width-.12f})
                On(wall,Skin.Frame,x,x+.04f,low-.045f,low,0,depth,dark,Shown(wall));
            On(wall,Skin.Plastic,at+width-.06f,at+width-.02f,Mathf.Max(wall.Bottom+.06f,low-1.1f),low,.025f,.085f,casework,Shown(wall));
        }

        void Shop(HousePlan plan,HousePlan.Wall wall,HousePlan.Opening gap)
        {
            float a=gap.From,b=gap.To,head=gap.Head;
            var enamel=Pick(paint);
            // A shopkeeper can close a side bay behind the arcade. The entrance and firing positions stay clear.
            bool entry=wall==plan.Front;
            float roll=entry ? 1 : Next();
            float bottom=roll<.4f ? gap.Sill : roll<.7f ? gap.Sill+1.05f+.48f*Next() : head-.38f-.23f*Next();
            float setback=bottom<head-1 ? 1.12f : .08f;
            On(wall,Skin.Shutter,a,b,bottom,head-.32f,-setback-.04f,-setback,enamel,Filling(wall));
            On(wall,Skin.Frame,a,b,bottom,bottom+.055f,-setback,-setback+.025f,enamel*.57f,Filling(wall,Above));
            if (bottom>gap.Sill) On(wall,Skin.Dark,a,b,gap.Sill,head-.32f,-1.6f,-1.55f,Rgb(0x39332B),Filling(wall));
            float floor=HousePlan.Deck(0);
            On(wall,Skin.Cloth,a,b,floor,floor+.012f,roll<.4f ? -setback : -1.55f,-HousePlan.Outer,Rgb(0x675D4C),Above);
            On(wall,Skin.Sheet,a,b,head-.34f,head,-.2f,-.02f,enamel*.8f,Filling(wall,Below));
            if (Next()<.85f)
            {
                var board=Pick(Rgb(0xB7A98A),Rgb(0x8FA3A8),Rgb(0xB08A6A),Rgb(0xC9C2AE),Rgb(0x92302B),Rgb(0x3F6B57),Rgb(0x35567A));
                var trim=Next()<.5f ? Rgb(0xD3C6A5) : enamel*.65f;
                float top=head+.34f+.22f*Next();
                On(wall,Skin.Plastic,a-.1f,b+.1f,head+.06f,top,0,.12f,board,Shown(wall));
                On(wall,Skin.Plastic,a-.1f,b+.1f,head+.08f,head+.12f,.12f,.13f,trim,Outwards(wall));
                if (Next()<.6f) On(wall,Skin.Plastic,a,b,top-.06f,top-.03f,.12f,.13f,trim,Outwards(wall));
            }
            if (Next()<.63f) Awning(wall,gap);
            if (bottom==gap.Sill || Next()<.24f) return;
            float middle=(a+b)*.5f;
            // Low trays at one jamb, with the full width of the surveyed door left open.
            bool right=Next()<.5f;
            for (float d=b-middle-.26f;d>.26f+(entry ? plan.DoorWide : .65f);d-=.55f)
            {
                float x=middle+(right ? d : -d),depth=.38f+.12f*Next();
                Produce(wall,x,depth);
                if (Next()<.56f) Produce(wall,x,depth+.43f);
                if (Next()<.42f) break;
            }
        }

        void Produce(HousePlan.Wall wall,float x,float depth)
        {
            var crate=Pick(Rgb(0x504A3D),Rgb(0x8D724E),Rgb(0x41463A));
            float h=Next()<.5f ? .25f : .44f;
            On(wall,Skin.Plastic,x-.245f,x+.245f,0,h,depth-.19f,depth+.19f,crate);
            foreach (float y in new[]{.03f,h-.04f})
                On(wall,Skin.Frame,x-.25f,x+.25f,y,y+.035f,depth-.2f,depth+.2f,crate*1.3f);
            var fruit=Pick(Rgb(0xAA4931),Rgb(0xBC883D),Rgb(0xA39A4A),Rgb(0xBEA377));
            for (int i=-1;i<=1;i++)
                for (int j=-1;j<=1;j++)
                {
                    float at=x+i*.146f,z=depth+j*.11f;
                    float across=wall.Line-wall.Into*z;
                    var baseAt=wall.AlongX ? new Vector3(at,h,across) : new Vector3(across,h,at);
                    Tube(Skin.Cloth,baseAt,baseAt+Vector3.up*(.04f+.06f*Next()),.058f,fruit*(.84f+.29f*Next()),6,true);
                }
        }

        void Awning(HousePlan.Wall wall,HousePlan.Opening gap)
        {
            float high=gap.Head+.02f, low=high-.24f-.24f*Next(), deep=.92f+1.24f*Next();
            float sag=.04f+.14f*Next(), wear=Next(), hem=.12f+.1f*Next();
            var tint=Pick(Rgb(0xB7A378),Rgb(0x718A90),Rgb(0x91614D),Rgb(0xC6BEA7),Rgb(0x5B796A),Rgb(0xC6B89B));
            bool striped=Next()<.28f;
            Vector3 P(float along,float y,float away)
            {
                float across=wall.Line-wall.Into*away;
                return wall.AlongX ? new(along,y,across) : new(across,y,along);
            }
            var outward=wall.AlongX ? new Vector3(0,0,-wall.Into) : new Vector3(-wall.Into,0,0);
            int panels=Mathf.Max(4,Mathf.RoundToInt((gap.To-gap.From)/.48f));
            float drop=hem;
            for (int k=0;k<panels;k++)
            {
                float a=Mathf.Lerp(gap.From,gap.To,k/(float)panels), b=Mathf.Lerp(gap.From,gap.To,(k+1f)/panels);
                var cloth=striped && k%2==0 ? Rgb(0xCFC6AA) : tint*(1+wear*.18f*Next());
                float end=hem*(1+wear*(Next()-.5f));
                Vector3 Fold(float x) => P(x,(high+low)*.5f-sag*(.6f+.4f*Mathf.Sin((x-gap.From)*Mathf.PI/(gap.To-gap.From))),deep*.5f);
                var l=Fold(a); var r=Fold(b);
                Quad(Skin.Cloth,P(a,high,.02f),P(b,high,.02f),r,l,(Vector3.up+outward*((high-low+2*sag)/deep)).normalized,new(a,0),new(b,0),new(b,deep*.5f),new(a,deep*.5f),cloth);
                Quad(Skin.Cloth,l,r,P(b,low,deep),P(a,low,deep),(Vector3.up+outward*((high-low-2*sag)/deep)).normalized,new(a,deep*.5f),new(b,deep*.5f),new(b,deep),new(a,deep),cloth);
                Quad(Skin.Cloth,P(a,low,deep),P(b,low,deep),P(b,low-end,deep),P(a,low-drop,deep),outward,new(a,0),new(b,0),new(b,end),new(a,drop),cloth*.92f);
                drop=end;
            }
            var rail=Rgb(0x827B6B);
            Tube(Skin.Zinc,P(gap.From,low,deep),P(gap.To,low,deep),.024f,rail,6);
            foreach (float at in new[]{gap.From+.05f,gap.To-.05f})
                Tube(Skin.Zinc,P(at,low-.22f,0),P(at,low,deep),.025f,rail,6);
        }

        void RoofLife(HousePlan plan,bool middle)
        {
            if (!plan.Mosque && Next()<.24f) return;
            var places=new List<Rect>();
            foreach (var room in plan.Rooms)
                if (room.Use!=HousePlan.Use.Porch && room.Storeys==plan.Floors) places.Add(room.Area);
            if (places.Count==0) return;
            float top=HousePlan.Deck(plan.Floors);
            var head=plan.StairHead;
            var used=new List<Rect>();
            void Reserve(Vector2 at,float half) => used.Add(new Rect(at.x-half,at.y-half,2*half,2*half));
            foreach (var post in plan.Stands)
                if (post.Storey==plan.Floors) Reserve(post.At,.52f);
            if (plan.Drop is { } drop)
            {
                // The ropes and the men who step away from them, not only the two spots where the ropes end.
                const float step=2*Person.Gap, wide=Structure.RopeSpan+step;
                used.Add(new Rect(drop.x-wide,drop.y-step,2*wide,2*step));
            }
            foreach (var wall in plan.Walls)
                if (wall.Part==HousePlan.Part.StairHead)
                    foreach (var door in wall.Openings)
                    {
                        float at=(door.From+door.To)*.5f,off=wall.Line-wall.Into*.5f;
                        Reserve(wall.AlongX ? new(at,off) : new(off,at),.65f);
                    }
            bool Taken(Rect r)
            {
                if (plan.HasWell && r.Overlaps(head)) return true;
                foreach (var other in used) if (other.Overlaps(r)) return true;
                return false;
            }
            bool Clear(Rect r)
            {
                foreach (var place in places) if (place.xMin+.3f<r.xMin && place.xMax-.3f>r.xMax && place.yMin+.3f<r.yMin && place.yMax-.3f>r.yMax) return true;
                return false;
            }
            // Things stand together near the stairs, where they were carried up and the pipes and cables run.
            var corner=places[(int)(Next()*places.Count)];
            var hub=plan.HasWell ? head.center : new Vector2(Next()<.5f ? corner.xMin+1 : corner.xMax-1,Next()<.5f ? corner.yMin+1 : corner.yMax-1);
            float reach=plan.HasWell ? 1.6f+Mathf.Max(head.width,head.height)*.5f : 1;
            bool Find(float w,float d,out Rect found)
            {
                for (int k=0;k<16;k++)
                {
                    float turn=2*Mathf.PI*Next(), far=reach+k*.12f+1.4f*Next();
                    found=new Rect(hub.x+Mathf.Cos(turn)*far-w*.5f,hub.y+Mathf.Sin(turn)*far-d*.5f,w,d);
                    if (!Clear(found) || Taken(found)) continue;
                    used.Add(found);
                    return true;
                }
                found=default;
                return false;
            }
            int tanks=1;
            if (!plan.Mosque)
            {
                if (Next()<.16f) tanks=0;
                else if (Next()<(plan.AreaAfter>160 ? .68f : .21f)) tanks=2;
            }
            for (int k=0;k<tanks;k++)
            {
                if (plan.HasWell && k==0 && Next()<.65f)
                {
                    // Most tanks stand on the stair head, where the water has a fall to the taps, seldom in its middle.
                    float turn=2*Mathf.PI*Next(), off=.3f+.5f*Next();
                    var room=new Vector2(Mathf.Max(0,head.width*.5f-.72f),Mathf.Max(0,head.height*.5f-.72f));
                    var at=new Vector2(Mathf.Clamp(Mathf.Cos(turn)*off,-room.x,room.x),Mathf.Clamp(Mathf.Sin(turn)*off,-room.y,room.y));
                    Tank(head.center+at,top+HousePlan.HeadRoom,.25f,middle);
                    continue;
                }
                if (Find(1.5f,1.5f,out var spot)) Tank(spot.center,top,.5f+.8f*Next(),middle);
            }
            // What a family keeps up there. Some roofs are all but empty, a few are a second yard.
            float home=Next();
            int lots=home<.3f ? 0 : home<.8f ? 1+(int)(2*Next()) : 3+Mathf.Min(3,(int)(plan.AreaAfter/90));
            for (int lot=0;lot<lots;lot++)
            {
                if (Next()<.7f && Find(1.2f,1.2f,out var dish)) Dish(dish.center,top,middle);
                if (Next()<.45f && Find(1.3f,1.2f,out var cooler))
                {
                    // An evaporative cooler of sheet steel with straw in its sides.
                    var c=cooler.center;
                    Box(Skin.Concrete,new(c.x-.4f,top,c.y-.4f),new(c.x+.4f,top+.2f,c.y+.4f),concrete);
                    float r=.39f+.12f*Next(),high=top+.98f+.27f*Next();
                    var enamel=Pick(Rgb(0xA9AAA2),Rgb(0x839391),Rgb(0xBAB397));
                    Box(Skin.Zinc,new(c.x-r,top+.2f,c.y-r),new(c.x+r,high,c.y+r),enamel);
                    Box(Skin.Shutter,new(c.x-r+.08f,top+.3f,c.y-r-.01f),new(c.x+r-.08f,high-.08f,c.y+r+.01f),Rgb(0x827353),Near|Far);
                    Box(Skin.Zinc,new(c.x-r-.04f,high,c.y-r-.04f),new(c.x+r+.04f,high+.05f,c.y+r+.04f),enamel*1.08f);
                }
                if (!plan.Mosque && Next()<.55f && Find(2.85f,.75f,out var line)) Washing(line,top);
                if (!plan.Mosque && Next()<.34f && Find(1.95f,.91f,out var bed))
                {
                    var cloth=Pick(Rgb(0x8A5B50),Rgb(0x787C72),Rgb(0xB4A789));
                    Box(Skin.Cloth,new(bed.xMin,top,bed.yMin),new(bed.xMax,top+.14f,bed.yMax),cloth);
                    Box(Skin.Cloth,new(bed.xMin+.05f,top+.14f,bed.yMin+.1f),new(bed.xMin+.44f,top+.23f,bed.yMax-.1f),Rgb(0xC9C4B8));
                }
                if (Next()<.35f && Find(1.4f,1.1f,out var pile))
                    for (int k=0;k<5;k++)
                    {
                        float x=pile.xMin+.24f*k, high=.2f*(1+(int)(3*Next()));
                        Box(Skin.Block,new(x,top,pile.yMin),new(x+.22f,top+high,pile.yMin+.42f*(1+(int)(2*Next()))),Pick(block));
                    }
            }
            if (!plan.Mosque && Next()<.39f)
                foreach (var wall in plan.Walls)
                {
                    if (wall.Part!=HousePlan.Part.Parapet || wall.Storey!=plan.Floors || wall.To-wall.From<2.2f) continue;
                    float a=Mathf.Lerp(wall.From+.32f,wall.To-1.62f,Next());
                    var strip=wall.Box(a,a+1.3f,wall.Bottom,wall.Top);
                    var area=Rect.MinMaxRect(strip.min.x-.08f,strip.min.z-.08f,strip.max.x+.08f,strip.max.z+.08f);
                    if (Taken(area)) continue;
                    Carpet(wall,a,a+1.3f);
                    used.Add(area);
                    break;
                }
            // Rods left standing at the corners for the storey still to come.
            if (!plan.Mosque && Next()<.35f)
                foreach (var place in places)
                    for (int k=0;k<4;k++)
                    {
                        var at=new Vector2(k%2==0 ? place.xMin+.12f : place.xMax-.12f,k<2 ? place.yMin+.12f : place.yMax-.12f);
                        if (HousePlan.Distance(at,plan.Outline)>.3f) continue;
                        if (Taken(new Rect(at.x-.12f,at.y-.12f,.24f,.24f))) continue;
                        Reserve(at,.12f);
                        float foot=top;
                        Box(Skin.Concrete,new(at.x-.12f,foot,at.y-.12f),new(at.x+.12f,foot+HousePlan.Parapet+.12f,at.y+.12f),concrete);
                        for (int r=0;r<4;r++)
                        {
                            var p=new Vector3(at.x+(r%2-.5f)*.14f,foot+HousePlan.Parapet,at.y+(r/2-.5f)*.14f);
                            Tube(Skin.Dark,p,p+new Vector3(.1f*(Next()-.5f),.55f+.25f*Next(),.1f*(Next()-.5f)),.009f,Rgb(0x6A4A36),4);
                        }
                    }
        }

        void Washing(Rect line,float top)
        {
            float z=line.center.y;
            Vector3 Cord(float x)
            {
                float t=(x-line.xMin)/line.width;
                return new(x,top+1.77f-.52f*t*(1-t),z);
            }
            var steel=Rgb(0x77736A);
            foreach (float x in new[]{line.xMin,line.xMax}) Tube(Skin.Zinc,new(x,top,z),Cord(x)+Vector3.up*.05f,.023f,steel,6);
            for (int i=0;i<6;i++)
                Tube(Skin.Dark,Cord(line.xMin+i*line.width/6),Cord(line.xMin+(i+1)*line.width/6),.009f,steel,4);
            float breeze=.42f*Next()-.21f;
            for (float x=line.xMin+.12f;x<line.xMax-.5f;)
            {
                var dye=Pick(Rgb(0xD6D1C3),Rgb(0x7E8FA0),Rgb(0x9A5A4E),Rgb(0x5B6470),Rgb(0xB59F72),Rgb(0xC9C4B8));
                float w=Mathf.Min(line.xMax-x-.08f,.44f+.44f*Next()),h=.55f+.59f*Next();
                bool shirt=w>.54f && Next()<.44f;
                void Fold(float a,float b,float bottom)
                {
                    var l=Cord(a); var r=Cord(b);
                    Vector3 Hem(Vector3 p) => p+new Vector3(.035f,-bottom,breeze+.05f*Mathf.Cos(p.x*19));
                    var n=Vector3.Cross(Hem(l)-l,r-l).normalized;
                    foreach (int side in new[]{-1,1})
                        Quad(Skin.Cloth,l,r,Hem(r),Hem(l),n*side,new(a,0),new(b,0),new(b,bottom),new(a,bottom),dye);
                }
                if (shirt)
                {
                    Fold(x,x+.13f,.29f);
                    Fold(x+.13f,x+w-.13f,h);
                    Fold(x+w-.13f,x+w,.29f);
                }
                else Fold(x,x+w,h);
                x+=w+.08f+.13f*Next();
            }
        }

        void Carpet(HousePlan.Wall wall,float a,float b)
        {
            var dye=Pick(Rgb(0x8A4B39),Rgb(0x565A59),Rgb(0x634842));
            var border=Rgb(0xB49B72);
            float y=wall.Top+.085f,low=y-.83f-.3f*Next();
            On(wall,Skin.Cloth,a,b,y,y+.02f,-HousePlan.Inner-.06f,.06f,dye);
            On(wall,Skin.Cloth,a,b,y-.62f,y,-HousePlan.Inner-.06f,-HousePlan.Inner-.04f,dye);
            On(wall,Skin.Cloth,a,b,low,y,.04f,.06f,dye);
            foreach (float at in new[]{a+.08f,b-.13f})
                On(wall,Skin.Cloth,at,at+.05f,low+.06f,y,.06f,.073f,border,Outwards(wall));
            foreach (float at in new[]{low+.08f,y-.1f})
                On(wall,Skin.Cloth,a,b,at,at+.05f,.06f,.074f,border,Outwards(wall));
        }

        void Tank(Vector2 at,float foot,float stand,bool middle)
        {
            var steel=Rgb(0x6B6860);
            float r=.41f+.16f*Next(),h=.79f+.48f*Next();
            Vector3 P(float x,float y,float z) => new(at.x+x,foot+y,at.y+z);
            foreach (int x in new[]{-1,1}) foreach (int z in new[]{-1,1})
                Tube(Skin.Zinc,P(x*r*.86f,0,z*r*.86f),P(x*r*.86f,stand,z*r*.86f),.03f,steel,5);
            float w=r+.04f;
            Box(Skin.Zinc,P(-w,stand,-w),P(w,stand+.05f,w),steel);
            var pipe=Pick(steel,Rgb(0xBFB8A3));
            Tube(Skin.Plastic,P(r+.09f,0,0),P(r+.09f,stand+.18f,0),.027f,pipe,6,true);
            Tube(Skin.Plastic,P(r+.09f,stand+.18f,0),P(r-.02f,stand+.18f,0),.027f,pipe,6);
            foot+=stand+.05f;
            if (Next()<.48f)
            {
                var zinc=Pick(Rgb(0xB4B5AE),Rgb(0x929388),Rgb(0xAAA390));
                Box(Skin.Zinc,P(-r,0,-r),P(r,h,r),zinc);
                Box(Skin.Zinc,P(-.22f,h,-.22f),P(.22f,h+.06f,.22f),zinc*.82f);
                Box(Skin.Zinc,P(-r-.014f,h*.52f,-r-.014f),P(r+.014f,h*.52f+.044f,r+.014f),steel);
            }
            else
            {
                var tint=Pick(Rgb(0xC9C6BA),Rgb(0xC9C6BA),Rgb(0x3E5F78),Rgb(0x33332F),Rgb(0xB9AD90));
                Tube(Skin.Plastic,P(0,0,0),P(0,h,0),r,tint,middle ? 8 : 16,true);
                Tube(Skin.Plastic,P(0,h,0),P(0,h+.12f,0),.21f,tint*.78f,12,true);
                for (int k=1;k<=3;k++)
                {
                    float y=h*k/4;
                    Tube(Skin.Plastic,P(0,y,0),P(0,y+.045f,0),r+.018f,tint*.91f,16);
                }
            }
        }

        void Dish(Vector2 at,float foot,bool middle)
        {
            Tube(Skin.Zinc,new(at.x,foot,at.y),new(at.x,foot+.9f,at.y),.03f,Rgb(0x8B877C),6);
            // All of them look at the same satellites, high in the south.
            var south=new Vector2(-left.y,-into.y).normalized;
            var look=new Vector3(south.x*.75f,.66f,south.y*.75f);
            var side=Vector3.Cross(look,Vector3.up).normalized;
            var up=Vector3.Cross(side,look);
            var center=new Vector3(at.x,foot+1,at.y);
            int segments=middle ? 8 : 16,rings=middle ? 1 : 2;
            float step=2*Mathf.PI/segments;
            Vector2 At(float r,int k) => new Vector2(Mathf.Cos(k*step),Mathf.Sin(k*step))*r;
            Vector3 P(float r,int k)
            {
                var uv=At(r,k);
                return center+side*uv.x+up*uv.y+look*(r*r*.35f);
            }
            for (int ring=0;ring<rings;ring++)
            for (int k=0;k<segments;k++)
            {
                float a=ring*.44f/rings, b=a+.44f/rings;
                for (int way=-1;way<=1;way+=2)
                    Quad(Skin.Plastic,P(a,k),P(a,k+1),P(b,k+1),P(b,k),look*way,At(a,k),At(a,k+1),At(b,k+1),At(b,k),Rgb(0xB9B6AA));
            }
            Tube(Skin.Zinc,center+look*.02f-up*.5f,center+look*.6f,.012f,Rgb(0x77736A),4);
        }

        // The wall round a yard with its gate, on its own course and not that of the house.
        internal void Add(YardSurvey yard,uint seed,float level=0,Battlefield.YardGap[] gaps=null)
        {
            (origin,left,into)=(Vector2.zero,Vector2.right,Vector2.up);
            draw=PersonalKit.MixKey(seed*7919+3);
            ground=level;
            slip=new(8*Next(),8*Next());
            float high=yard.Height;
            crown=high;
            worn=.4f+.6f*Next();
            float pick=Next();
            var (skin,tint)=pick<.45f ? (Skin.Block,Pick(block)) : pick<.75f ? (Skin.Brick,Pick(brick)) : (Skin.Plaster,Pick(plaster));
            float splash=Next()<.35f ? .3f+.7f*Next() : 0;
            const float half=YardSurvey.Half, clear=YardSurvey.Way, gate=clear+.5f*YardSurvey.Post;
            for (int i=0;i<yard.Legs;i++)
            {
                var (a,b)=yard.Leg(i);
                float length=(b-a).magnitude;
                if (length<.05f) continue;
                var way=(b-a)/length;
                var inward=Vector2.Perpendicular(way)*yard.Inward(i);
                var torn=new List<(float from,float to)>();
                foreach (var gap in gaps ?? Array.Empty<Battlefield.YardGap>())
                {
                    if (Battlefield.DistanceToLine((gap.A+gap.B)*.5f,a,b)>.05f) continue;
                    var (s,e)=(Vector2.Dot(gap.A-a,way),Vector2.Dot(gap.B-a,way));
                    torn.Add((s,e));
                    Rubble(s,e,gap.Push);
                }
                foreach (var (from,to) in yard.Runs(i)) Run(from,to);
                if (yard.Gate.leg==i)
                {
                    float open=yard.Gate.along;
                    foreach (float at in new[]{open-gate,open+gate})
                    {
                        Slab(skin,a+way*(at-.2f),a+way*(at+.2f),.2f,-Footing,high+.25f,tint);
                        Slab(Skin.Concrete,a+way*(at-.26f),a+way*(at+.26f),.26f,high+.25f,high+.33f,concrete);
                    }
                    var leaf=Pick(paint);
                    float kind=Next();
                    // Both leaves stand open, folded back along the inside of the wall.
                    if (open-2*clear>half) Leaf(a+way*(open-clear)+inward*.24f,-way);
                    if (open+2*clear<length-half) Leaf(a+way*(open+clear)+inward*.24f,way);
                    // A ramp of concrete for the car, and now and then a roof over whoever knocks.
                    if (Next()<.4f)
                    {
                        float rise=.12f+.1f*Next(), run=1.2f+.5f*Next();
                        var side=new Vector2(-way.y,way.x);
                        foreach (int sign in new[]{-1,1})
                        {
                            var (l,m)=(a+way*(open-gate+.2f),a+way*(open+gate-.2f));
                            var foot=side*(sign*run);
                            Quad(Skin.Concrete,l.World(rise),m.World(rise),(m+foot).World(-.05f),(l+foot).World(-.05f),Vector3.up,default,new(2*gate-.4f,0),new(2*gate-.4f,run),new(0,run),concrete);
                            foreach (var end in new[]{l,m})
                                Quad(Skin.Concrete,end.World(rise),end.World(-.05f),(end+foot).World(-.05f),(end+foot).World(-.05f),(end==l ? -way : way).World(0),new(0,rise),default,new(run,0),new(run,0),concrete);
                        }
                    }
                    if (Next()<.2f)
                    {
                        float roof=high+.36f;
                        Slab(Skin.Concrete,a+way*(open-gate-.3f),a+way*(open+gate+.3f),.4f+.2f*Next(),roof,roof+.09f,concrete);
                    }

                    void Leaf(Vector2 hinge,Vector2 back)
                    {
                        const float wide=clear-.02f;
                        var swing=(back+inward*(.04f+.1f*Next())).normalized;
                        Slab(Skin.Sheet,hinge,hinge+swing*wide,.022f,.08f,high-.1f,leaf);
                        if (kind>.3f) // A frame of angle iron with a bar across.
                        {
                            foreach (float y in new[]{.08f,high*.55f,high-.16f}) Slab(Skin.Sheet,hinge,hinge+swing*wide,.036f,y,y+.06f,leaf*.9f);
                            foreach (float x in new[]{0,wide-.05f}) Slab(Skin.Sheet,hinge+swing*x,hinge+swing*(x+.05f),.036f,.08f,high-.1f,leaf*.9f);
                        }
                        if (kind>.65f)
                            for (float x=.16f;x<wide-.1f;x+=.16f) Slab(Skin.Sheet,hinge+swing*x,hinge+swing*(x+.025f),.034f,.14f,high-.16f,leaf*.96f);
                    }
                }
                void Run(float s,float e)
                {
                    if (e-s<.05f) return;
                    Worn(s,e);
                    float at=s;
                    torn.Sort();
                    foreach (var gap in torn)
                    {
                        if (gap.to<=s || gap.from>=e) continue;
                        Stand(at,gap.from);
                        at=Mathf.Max(at,gap.to);
                    }
                    Stand(at,e);

                    void Stand(float from,float to)
                    {
                        if (to-from<.05f) return;
                        if (from==s) from-=half;
                        if (to==e) to+=half;
                        Slab(skin,a+way*from,a+way*to,half,-Footing,high,tint);
                        if (skin!=Skin.Block) Slab(Skin.Concrete,a+way*from,a+way*to,half+.03f,high,high+.06f,concrete);
                    }
                }

                // What a shell or a tank leaves: broken courses at both ends, a row of stumps and the blocks lying where they were thrown.
                void Rubble(float s,float e,Vector2 push)
                {
                    uint before=draw;
                    draw=PersonalKit.MixKey(seed^(uint)Mathf.RoundToInt(s*16)*2654435761u);
                    foreach (int end in new[]{1,-1})
                    {
                        float top=high, at=end>0 ? s : e;
                        for (int k=0;k<2;k++,at+=end*.17f)
                        {
                            top*=.3f+.6f*Next();
                            Slab(skin,a+way*Mathf.Min(at,at+end*.17f),a+way*Mathf.Max(at,at+end*.17f),half,-Footing,top,tint);
                        }
                    }
                    for (float at=s;at<e;at+=.4f)
                        if (Next()<.7f) Slab(skin,a+way*at,a+way*Mathf.Min(e,at+.4f),half,-Footing,.05f+.15f*Next(),tint);
                    for (int k=Mathf.CeilToInt((e-s)*9);k>0;k--)
                    {
                        float off=1.7f*Next()*Next(), turn=Mathf.PI*Next(), size=.1f+.1f*Next(), foot=.3f*Next()*Mathf.Max(0,1-off);
                        var at=a+way*Mathf.Lerp(s-.2f,e+.2f,Next())+push*(off-.2f);
                        var lies=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*size;
                        Slab(skin,at-lies,at+lies,.05f+.05f*Next(),foot-.03f,foot+.08f+.11f*Next(),tint*(.8f+.2f*Next()));
                    }
                    draw=before;
                }

                // Render over the foot of the wall against the damp, and cement where something was mended.
                void Worn(float s,float e)
                {
                    var side=new Vector2(-way.y,way.x);
                    foreach (int sign in new[]{-1,1})
                    {
                        if (skin!=Skin.Plaster && splash>0) Ragged(s,e,-Footing,splash,Mortar(tint));
                        for (float at=s+12*Next();at<e-1;at+=8+14*Next())
                        {
                            float wide=Mathf.Min(e-at,.6f+1.8f*Next()), low=Next()<.6f ? -.1f : .8f*Next();
                            Ragged(at,at+wide,low,Mathf.Min(high-.25f,low+.4f+1.1f*Next()),Mortar(tint));
                        }

                        void Ragged(float from,float to,float bottom,float top,Color tint)
                        {
                            int n=Mathf.Max(6,Mathf.CeilToInt((to-from)/.07f));
                            var off=side*(sign*(half+.006f));
                            var edge=Trowel();
                            if (Coarse) return; // It goes on a trowel's width at a time.
                            bool patch=to-from<2.5f;
                            float High(float x)
                            {
                                float t=2*(x-from)/(to-from)-1;
                                return patch ? Mathf.Lerp(bottom,top-.2f*edge(x),Mathf.Sqrt(Mathf.Max(0,1-t*t*t*t))) : top-.2f*edge(x);
                            }
                            for (int k=0;k<n;k++)
                            {
                                float x=Mathf.Lerp(from,to,k/(float)n), x2=Mathf.Lerp(from,to,(k+1)/(float)n);
                                if (torn.Exists(gap => x2>gap.from && x<gap.to)) continue;
                                var (p,q)=(a+way*x+off,a+way*x2+off);
                                Quad(Skin.Plaster,p.World(bottom),q.World(bottom),q.World(High(x2)),p.World(High(x)),(side*sign).World(0),new(x,bottom),new(x2,bottom),new(x2,High(x2)),new(x,High(x)),tint);
                            }
                        }
                    }
                }
            }
        }

        void Slab(Skin skin,Vector2 a,Vector2 b,float half,float bottom,float top,Color tint)
        {
            var way=(b-a).normalized;
            var side=new Vector2(-way.y,way.x)*half;
            float length=(b-a).magnitude;
            var p=new[]{a-side,b-side,b+side,a+side};
            for (int i=0;i<4;i++)
            {
                var (u,v)=(p[i],p[(i+1)%4]);
                float l=i%2==0 ? length : 2*half;
                var out_=(u+v-a-b).normalized;
                Quad(skin,u.World(bottom),v.World(bottom),v.World(top),u.World(top),out_.World(0),new(0,bottom),new(l,bottom),new(l,top),new(0,top),tint);
            }
            Quad(skin,p[0].World(top),p[1].World(top),p[2].World(top),p[3].World(top),Vector3.up,new(0,0),new(length,0),new(length,2*half),new(0,2*half),tint);
        }
    }
}
