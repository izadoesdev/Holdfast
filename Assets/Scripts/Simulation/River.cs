using System;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Vale
    {
        [LanLocal("Static geometry from the selected district survey")] public RiverSurvey river;
    }

    // Metres east and north of the survey's southwest corner. Elevations use the land datum.
    [Serializable]
    public sealed class RiverSurvey
    {
        [Serializable]
        public sealed class Island { public Vector2[] bank; }

        [Serializable]
        public sealed class Water
        {
            public Vector2[] bank;
            public Island[] islands;
            public float level, depth;
        }

        [Serializable]
        public sealed class Deck
        {
            public Vector2[] course;
            public float width, height;
            public bool truss;
            public float[] spans; // Interior supports, measured along the course from its first point.
        }

        public Water[] water;
        public Deck[] decks;
    }

    public sealed partial class Battlefield
    {
        internal void BankEdges(Vector2[] ring,float row,System.Collections.Generic.List<float> edges)
        {
            var a=ring[ring.Length-1];
            foreach (var b in ring)
            {
                if (row==Height ? (a.y>=row)!=(b.y>=row) : (a.y>row)!=(b.y>row))
                    edges.Add(a.x+(b.x-a.x)*((row-a.y)/(b.y-a.y)));
                a=b;
            }
        }

        internal float WaterLevel => Layout.river?.water[0].level ?? float.NegativeInfinity;
        internal bool InRiver(Vector2 p) => Layout.river!=null && Bed(p)<WaterLevel;
        internal bool WaterHit(Vector3 at) => Layout.river!=null && at.y<=WaterLevel+.01f && InRiver(at.Ground());
        internal float SurfaceAt(Vector2 p) => Layout.river==null ? Bed(p) : Mathf.Max(WaterLevel,Bed(p));

        internal bool Underpass(BridgeSpan span,Vector2 p)
        {
            float ground=Bed(p);
            return ground>=WaterLevel && span.Height(p)-BridgeSpan.Slab-ground>=Laws.StandingEye+Laws.EyeToCrown;
        }

        void RiverCrossings(RiverSurvey survey)
        {
            var edges=new System.Collections.Generic.List<float>();
            foreach (var pool in survey.water)
            {
                for (int y=0;y<=Height;y++) Scan(pool,y,false);
                Slope(pool,pool.bank);
                foreach (var island in pool.islands) Slope(pool,island.bank);
            }
            // Silt builds up on the shallow shelf, within the surveyed high-water line.
            for (int i=0;i<surface.Length;i++)
            {
                float depth=WaterLevel-surface[i];
                if (depth<=0 || depth>=1) continue;
                int x=i%Stride,y=i/Stride;
                surface[i]+=(1-depth)*(TrenchBanks.Roll(31,x/3,y/3)+TrenchBanks.Roll(47,x,y)*.5f)/3;
            }
            foreach (var deck in survey.decks)
            {
                float distance=0;
                int pier=0;
                for (int i=1;i<deck.course.Length;i++)
                {
                    var from=deck.course[i-1];
                    var to=deck.course[i];
                    float length=(to-from).magnitude;
                    var start=from;
                    while (pier<deck.spans.Length && deck.spans[pier]<=distance+length)
                    {
                        var end=Vector2.Lerp(from,to,(deck.spans[pier++]-distance)/length);
                        Add(deck,start,end);
                        start=end;
                    }
                    Add(deck,start,to);
                    distance+=length;
                }
            }

            foreach (var pool in survey.water)
                for (int y=0;y<Height;y++) Scan(pool,y,true);

            // A low flood bank grades back up to the surveyed street, leaving headroom at a bridge.
            void Slope(RiverSurvey.Water pool,Vector2[] ring)
            {
                float reach=3*Mathf.Max(pool.depth,-pool.level);
                var a=ring[ring.Length-1];
                foreach (var b in ring)
                {
                    // The survey clips the river at the frame. That edge is open water, not a ford.
                    if (a.x==b.x && (a.x==0 || a.x==Width) || a.y==b.y && (a.y==0 || a.y==Height))
                    {
                        a=b;
                        continue;
                    }
                    var min=Vector2.Max(Vector2.zero,Vector2.Min(a,b)-Vector2.one*reach);
                    var max=Vector2.Min(new(Width,Height),Vector2.Max(a,b)+Vector2.one*reach);
                    for (int y=(int)min.y;y<=max.y;y++)
                    for (int x=(int)min.x;x<=max.x;x++)
                    {
                        ref float h=ref surface[y*Stride+x];
                        var p=new Vector2(x,y);
                        float distance=(NearestOnLine(p,a,b)-p).magnitude;
                        h=h<pool.level ? Mathf.Max(h,pool.level-distance/3) : Mathf.Min(h,pool.level+distance/3);
                    }
                    a=b;
                }
            }

            void Scan(RiverSurvey.Water pool,int y,bool cells)
            {
                // Sample boundary vertices from inside the frame, including its far edges.
                float offset=cells ? .5f : 0;
                edges.Clear();
                BankEdges(pool.bank,y+offset,edges);
                foreach (var island in pool.islands) BankEdges(island.bank,y+offset,edges);
                edges.Sort();
                for (int i=1;i<edges.Count;i+=2)
                {
                    int left=Mathf.Max(0,Mathf.CeilToInt(edges[i-1]-offset));
                    int right=!cells && edges[i]==Width ? Width+1 : Mathf.Min(Width,Mathf.CeilToInt(edges[i]-offset));
                    if (right<=left) continue;
                    if (!cells)
                    {
                        for (int x=left;x<right;x++) surface[y*Stride+x]=pool.level-pool.depth;
                        continue;
                    }
                    int first=left;
                    for (int x=left;x<=right;x++)
                    {
                        var cell=new Vector2(x+.5f,y+.5f);
                        if (x<right && Routes.Crossing(cell)==null && pool.level-Bed(cell)>ShotPath.ProneHeight) continue;
                        if (x>first)
                        {
                            var strip=new Routes.Strip(new Vector2((first+x)*.5f,y+.5f),Vector2.right,new Vector2((x-first)*.5f,.5f));
                            Routes.Stand(strip);
                            Routes.RiverBank(first,x,y);
                        }
                        first=x+1;
                    }
                }
            }

            void Add(RiverSurvey.Deck deck,Vector2 a,Vector2 b)
            {
                if (a==b) return;
                var span=new BridgeSpan(Bridges.Count,deck,a,b);
                Bridges.Add(span);
                var margin=Vector2.one*(span.HalfWidth+2);
                var min=Vector2.Max(Vector2.zero,Vector2.Min(a,b)-margin);
                var max=Vector2.Min(new Vector2(Width,Height),Vector2.Max(a,b)+margin);
                for (int y=(int)min.y;y<max.y;y++)
                for (int x=(int)min.x;x<max.x;x++)
                {
                    // Seat the slab in the approach. Include the corners of every metre
                    // triangle it touches, tapering back to grade outside the kerbs.
                    var vertex=new Vector2(x,y);
                    float edge=Mathf.Max(Mathf.Abs(span.Along(vertex))-span.Reach,
                        Mathf.Abs(span.Across(vertex))-span.HalfWidth);
                    ref float bed=ref surface[y*Stride+x];
                    if (edge<1.5f)
                    {
                        float end=Mathf.Min((vertex-deck.course[0]).magnitude,(vertex-deck.course[deck.course.Length-1]).magnitude);
                        float seat=BridgeSpan.Slab*Mathf.Clamp01((end+.5f)/span.HalfWidth);
                        bed=Mathf.Min(bed,deck.height-seat*Mathf.Clamp01(1.5f-edge));
                    }
                    var p=new Vector2(x+.5f,y+.5f);
                    if (!span.Contains(p,span.HalfWidth))
                    {
                        // A bearing can lie in the approach cell. Index it for wheel
                        // height without cutting another lane through the bank.
                        if (a==deck.course[0] && x==(int)a.x && y==(int)a.y ||
                            b==deck.course[deck.course.Length-1] && x==(int)b.x && y==(int)b.y)
                            Routes.BridgeCell(x,y,span,0,false);
                        continue;
                    }
                    Routes.BridgeCell(x,y,span,Mathf.Abs(span.Across(p)),!Underpass(span,p));
                    (deckTops[y]??=new float[Width])[x]=deck.height+Spoil;
                }
            }
        }
    }

    internal sealed partial class Person
    {
        internal bool BelowDeck;

        // The grid sees the road above as open. Underneath it, follow the bank where
        // the same step would enter the water or run out of headroom.
        void FollowBank(Battlefield map,BridgeSpan span)
        {
            // The upper road can turn through the abutment. Aim through the dry opening instead.
            int exit=cursor;
            while (exit+1<steps.Count && map.DeckAt(steps[exit])==span) ++exit;
            var end=steps[exit];
            float side=span.Across(end);
            if (exit==cursor || Mathf.Abs(side)<=span.HalfWidth) return;
            var edge=Position+Vector2.Perpendicular(span.Axis)*(Mathf.Sign(side)*(span.HalfWidth+1)-span.Across(Position));
            for (int i=0;i<=4*span.HalfWidth;i++)
            {
                var gap=edge+span.Axis*Production.Spread(i);
                if (!map.Routes.OpenSegment(Position,gap,Travel.Foot) || map.InRiver(gap)) continue;
                cursor=exit-1;
                steps[cursor]=gap;
                tailCursor=-1;
                return;
            }
        }

        Vector2 BankStep(Battlefield map,Vector2 candidate)
        {
            if (map.DeckAt(candidate) is not { } span || map.Underpass(span,candidate)) return candidate;
            var across=Vector2.Perpendicular(span.Axis);
            var along=across*Mathf.Sign(Vector2.Dot(across,destination-Position));
            float stride=(candidate-Position).magnitude;
            // Try straight along the shore, then the two adjacent diagonals.
            for (int i=0;i<3;i++)
            {
                var direction=i==0 ? along : (along+span.Axis*(i==1 ? 1 : -1)).normalized;
                var step=Position+direction*stride;
                if ((map.DeckAt(step) is not { } next || map.Underpass(next,step)) &&
                    ClearStep(Position,step,map.Routes)) return step;
            }
            return Position;
        }

        internal void CrossBank(Battlefield map)
        {
            var span=map.DeckAt(Position);
            if (span==null || !Grounded || Inside) { BelowDeck=false; return; }
            if (!BelowDeck)
            {
                // A route across the river uses the ramp. Only a route following the bank passes below.
                var leg=Goal-Previous;
                if (map.DeckAt(Previous)!=null || Mathf.Abs(Vector2.Dot(leg,span.Axis))>=
                    Mathf.Abs(Vector2.Dot(leg,Vector2.Perpendicular(span.Axis)))) return;
            }
            if (map.Underpass(span,Position)) BelowDeck=true;
            else if (BelowDeck)
            {
                // A sidestep below the bridge cannot climb through the slab or enter deep water.
                Position=Previous;
                Velocity=Vector2.zero;
            }
        }
    }

    internal sealed partial class BridgeSpan
    {
        [LanLocal("Geometry baked from the deck survey")] internal CoverMesh Rails;
        internal const float Slab=.32f;

        // The same members are drawn, tested for sight and struck by bullets.
        internal void Build(Blockwork kit)
        {
            kit.Start();
            float length=2*Reach,width=2*HalfWidth;
            kit.Block(0,Tile.Concrete,0,-Slab*.5f,0,width,Slab,length);
            for (int side=-1;side<=1;side+=2)
            {
                float x=side*(HalfWidth-Kerb);
                kit.Block(0,Tile.Concrete,x,.15f,0,2*Kerb,.3f,length);
                kit.Block(0,Tile.Steel,x,-.53f,0,.32f,.42f,length);
                if (!River.truss)
                {
                    kit.Block(0,Tile.Concrete,x,.59f,0,.24f,.68f,length);
                    kit.Block(0,Tile.Steel,x,1,0,.15f,.14f,length);
                    continue;
                }
                float top=width*.5f;
                int bays=Mathf.Max(2,2*Mathf.RoundToInt(Reach/top));
                kit.Block(0,Tile.Olive,x,top,0,.38f,.36f,length);
                kit.Block(0,Tile.Olive,x,1,0,.12f,.12f,length);
                for (int i=0;i<bays;i++)
                {
                    float z=length*i/bays-Reach,next=length*(i+1)/bays-Reach;
                    kit.Block(0,Tile.Olive,x,top*.5f,z,.27f,top,.25f);
                    kit.Beam(0,Tile.Olive,new(x,0,z),new(x,top,next),.22f,.22f);
                    kit.Beam(0,Tile.Olive,new(x,top,z),new(x,0,next),.18f,.18f);
                    kit.Beam(0,Tile.Olive,new(x,top,z),new(-x,top,next),.16f,.16f);
                    if (side>0) kit.Block(0,Tile.Olive,0,top,z,width,.26f,.26f);
                }
            }
        }
    }
}
