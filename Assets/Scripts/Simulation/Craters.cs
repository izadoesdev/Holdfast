using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Physical and observed ground use separate copies of the same half-metre brush.
    internal sealed class CraterBed
    {
        internal sealed class Hole
        {
            internal readonly Vector2 At;
            internal readonly float Radius;
            internal byte Seen;
            internal Hole(Vector2 at,float radius) { At=at; Radius=radius; }
        }

        internal readonly List<Hole> Holes=new();
        readonly int seat;
        internal CraterBed(int seat=0) => this.seat=seat;
        internal int Version => Holes.Count==0 ? 0 : (seat<<27)+Holes.Count;
        sealed class Page
        {
            [LanLocal("Its place in the list")] internal readonly int Tile;
            [LanLocal("Stamped from the holes")] internal readonly byte[] Weights=new byte[Side*Side];
            internal Page(int tile) => Tile=tile;
        }
        readonly Dictionary<int,Page> tiles=new();
        // Any thread may read the ground, so what it remembers for the next one is written in one go, here and in `heights`.
        [LanLocal("The page read last")] Page last;
        const int Shift=4, Side=1<<Shift, Mask=Side-1;
        internal const float Precision=180;

        static int Tile(int x,int z) => ((z>>Shift)<<16) | (x>>Shift);
        static int Index(int x,int z) => ((z&Mask)<<Shift) | (x&Mask);

        byte[] Block(int tile)
        {
            var page=last;
            if (page==null || page.Tile!=tile)
            {
                if (!tiles.TryGetValue(tile,out page)) return null;
                last=page;
            }
            return page.Weights;
        }

        // Shell fragments, wheels and spreading dust repeatedly cross the same half-metre triangles. Remember their corners,
        // never the height between them. A corner and its height are one number: nobody reads the half of each.
        [LanLocal("Heights the ground gives again")] readonly long[] heights=new long[64*64];
        [LanLocal("Ground those heights belong to")] int heightsOf=-1;
        const long Unlearned=long.MinValue; // no corner of any map has this key

        internal bool Corner(int x,int z,int revision,out float height)
        {
            if (System.Threading.Volatile.Read(ref heightsOf)!=revision)
            {
                System.Array.Fill(heights,Unlearned);
                System.Threading.Volatile.Write(ref heightsOf,revision);
            }
            long known=System.Threading.Volatile.Read(ref heights[((z&63)<<6)|(x&63)]);
            height=System.BitConverter.Int32BitsToSingle((int)known);
            return known>>32==((z<<16)|(x&65535));
        }

        internal void Learn(int x,int z,float height) => System.Threading.Volatile.Write(ref heights[((z&63)<<6)|(x&63)],
            (long)((z<<16)|(x&65535))<<32|(uint)System.BitConverter.SingleToInt32Bits(height));

        internal bool Stamp(Hole hole)
        {
            var at=hole.At;
            float radius=hole.Radius;
            uint seed=PersonalKit.MixKey((uint)(at.x*4)+((uint)(at.y*4)<<16));
            var axis=new Vector2((seed&255)-127.5f,((seed>>8)&255)-127.5f).normalized;
            var cross=Vector2.Perpendicular(axis);
            float core=1.19f+.031f*radius;
            bool changed=false;
            for (int z=(int)((at.y-radius)*2);z<=(at.y+radius)*2;z++)
            for (int x=(int)((at.x-radius)*2);x<=(at.x+radius)*2;x++)
            {
                var d=(new Vector2(x,z)*.5f-at)/radius;
                if (d.sqrMagnitude>=1) continue;
                float along=Vector2.Dot(d,axis), across=Vector2.Dot(d,cross);
                // One steep wall, a longer throw on the opposite side and a broken apron.
                float grit=(PersonalKit.MixKey(seed^(uint)(x+(z<<16)))&255)/255f;
                float r=Mathf.Sqrt(along*along*(along>0 ? 1.04f : 1.52f)+across*across*1.36f);
                r*=1+.14f*grit+.18f*along*across;
                if (r>=1) continue;
                float weight=r<.62f ? Mathf.Lerp(core,1.02f,r*r/(.62f*.62f)) :
                    Mathf.Lerp(1.02f,.13f,(r-.62f)/.38f);
                byte sample=(byte)Mathf.RoundToInt(weight*Precision);
                int tile=Tile(x,z);
                var block=Block(tile);
                if (block==null)
                {
                    var page=new Page(tile);
                    tiles.Add(tile,page);
                    block=page.Weights;
                }
                ref byte value=ref block[Index(x,z)];
                if (sample<=value) continue;
                value=sample;
                changed=true;
            }
            if (changed) Holes.Add(hole);
            return changed;
        }

        byte Sample(int x,int z) => tiles.TryGetValue(Tile(x,z),out var page) ? page.Weights[Index(x,z)] : (byte)0;

        internal bool Near(Vector2 p,int radius)
        {
            if (tiles.Count==0) return false;
            int first=Mathf.Max(0,(int)(p.x-radius)*2)/Side, last=(int)(p.x+radius)*2/Side;
            for (int z=Mathf.Max(0,(int)(p.y-radius)*2)/Side;z<=(int)(p.y+radius)*2/Side;z++)
            for (int x=first;x<=last;x++)
                if (tiles.ContainsKey((z<<16)|x)) return true;
            return false;
        }

        internal bool Shelters(Vector2 p) => Weight(p)>1.13f;

        // A threat on the same floor has no lip between it and the soldier.
        internal bool Screens(Vector2 at,Vector2 delta)
        {
            if (!Shelters(at)) return false;
            var ray=Vector2.ClampMagnitude(delta,5);
            int steps=Mathf.CeilToInt(ray.magnitude*1.5f);
            for (int i=1;i<=steps;i++)
                if (Weight(at+ray*((float)i/steps))<1) return true;
            return false;
        }

        internal float Weight(Vector2 p)
        {
            if (tiles.Count==0 || p.x<0 || p.y<0) return 0;
            float x=p.x*2,z=p.y*2;
            int i=(int)x,j=(int)z;
            var block=Block(Tile(i,j));
            bool interior=(i&Mask)!=Mask && (j&Mask)!=Mask;
            if (block==null && interior) return 0;
            int k=Index(i,j);
            float a=block==null ? 0 : block[k];
            if (x==i && z==j) return a/Precision;
            if (interior)
                return Mathf.Lerp(Mathf.Lerp(a,block[k+1],x-i),
                    Mathf.Lerp(block[k+Side],block[k+Side+1],x-i),z-j)/Precision;
            if (z==j) return Mathf.Lerp(a,Sample(i+1,j),x-i)/Precision;
            if (x==i) return Mathf.Lerp(a,Sample(i,j+1),z-j)/Precision;
            return Mathf.Lerp(Mathf.Lerp(a,Sample(i+1,j),x-i),
                Mathf.Lerp(Sample(i,j+1),Sample(i+1,j+1),x-i),z-j)/Precision;
        }
    }

    public sealed partial class Skirmish
    {
        internal CraterBed ObservedCraters => Map.KnownCraters(Viewer);

        // How far from the middle a burst on the ground breaks it up, in metres.
        internal static float HoleRadius(BlastCharge charge) => Mathf.Min(4.5f,1.85f*charge.Scale);

        internal void Crater(Vector3 impact,BlastCharge charge)
        {
            if (charge.Scale<=BlastCharge.Grenade.Scale) return;
            var at=impact.Ground();
            float radius=HoleRadius(charge);
            if (!Map.Size.Inside(at,radius+.5f) || Map.Bridge(at) || Map.InRiver(at) ||
                Mathf.Abs(impact.y-Map.CollisionFloor(at))>.08f || Map.CutWeight(at)>.13f ||
                !Map.Routes.Free(at,Travel.Foot)) return;
            var hole=new CraterBed.Hole(at,radius);
            if (Map.StampCrater(hole)) CraterWatch.Observe(hole);
        }

        internal readonly CraterSurvey CraterWatch;
        internal sealed class CraterSurvey
        {
            [LanLocal("Owning battle")] readonly Skirmish game;
            internal CraterSurvey(Skirmish game) => this.game=game;

            int nextCrater;
            internal void Observe(CraterBed.Hole hole)
            {
                if (hole.Seen==(1<<game.sides.Length)-1) return;
                var at=hole.At;
                float lip=game.Map.Natural(at)+.2f;
                foreach (var force in game.sides)
                {
                    int side=force.Side;
                    byte bit=SideBit(side);
                    if ((hole.Seen&bit)!=0 || !game.AirObserves(side,at,lip) && !game.SeenBlast(at.World(lip),side)) continue;
                    hole.Seen|=bit;
                    game.Map.KnownCraters(side).Stamp(hole);
                }
            }

            internal void Step()
            {
                // Revisit unseen ground as patrols advance, with bounded sight work per tick.
                var holes=game.Map.Craters.Holes;
                for (int i=0,count=Mathf.Min(8,holes.Count);i<count;i++)
                {
                    Observe(holes[nextCrater++]);
                    if (nextCrater==holes.Count) nextCrater=0;
                }
            }

            internal void State(ref LanHash h)
            {
                h.Add(nextCrater);
                h.Add(game.Map.Craters.Holes.Count);
                foreach (var hole in game.Map.Craters.Holes)
                {
                    h.Exact(hole.At);
                    h.Add(hole.Radius);
                    h.Add((int)hole.Seen);
                }
            }
        }
    }
}
