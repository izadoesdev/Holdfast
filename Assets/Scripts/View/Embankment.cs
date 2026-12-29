using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Loose earth banked against the low side of a levelled pad. It starts under the
    // model's edge, falls at the angle spoil comes to rest and runs out on the ground.
    // Where the ground drops away faster than that, the face is packed steeper. Where the pad
    // lies level with the ground, low heaps lie against it, and in the desert the wind drifts sand over its edge.
    internal sealed class Embankment
    {
        // Metres down per metre out, and the thin scatter past the foot.
        const float Fall=1.1f, Scatter=.34f, Reach=2, ShoreDepth=.42f, Spacing=.4f, Step=.12f;
        internal const float Clear=Reach+2;
        const int Rows=8, BoardSpan=5;
        internal readonly Mesh Mesh=new() { name="Loose earth" };
        readonly EarthMesh shape=new(1024);
        readonly List<float> runs=new(96);
        readonly List<(Vector3 at,float size,Color tint)> clods=new(48);
        readonly List<(Vector3 at,Vector2 outward,float drop)> face=new(97);
        readonly List<(Vector2 at,Vector2 outward)> rim=new(96);
        static readonly Color board=new Color(122/255f,98/255f,70/255f).linear;

        // Where the drawn model meets the bed. A nest is round.
        internal static Vector2 Half(Blueprint plan) => Outline(plan).half;
        internal static (Vector2 half,float corner,float bevel) Outline(Blueprint plan) => plan.Type switch
        {
            Works.MGNest=>(new Vector2(1.76f,1.76f),1.72f,.88f),
            Works.Bunker=>(new Vector2(2.62f,1.94f),.4f,.3f),
            _=>(plan.ModelSize*.5f-new Vector2(.04f,.04f),.3f,.3f)
        };

        // True when there is any earth to draw.
        internal bool Build(Battlefield map,Blueprint plan,Transform body)
        {
            var center=body.position.Ground();
            var (half,corner,_)=Outline(plan);
            soil=Landscape.FreshEarth(map);
            float top=body.position.y+(plan.Garrison ? .055f : .04f);
            shape.Keep(0,0); rim.Clear(); clods.Clear(); face.Clear();
            var normal=body.forward.Ground().normalized;
            var tangent=-body.right.Ground().normalized;
            int arcs=Mathf.Max(2,Mathf.RoundToInt(corner*Mathf.PI*.5f/Spacing));
            for (int side=0;side<4;side++)
            {
                // Against the clock seen from above, so the earth and its boards face outwards.
                bool deep=(side&1)==0;
                float reach=deep ? half.y : half.x, run=(deep ? half.x : half.y)-corner;
                int count=Mathf.Max(1,Mathf.RoundToInt(2*run/Spacing));
                for (int i=0;i<=count;i++)
                    rim.Add((center+normal*reach+tangent*(run*(2f*i/count-1)),normal));
                var pivot=center+normal*(reach-corner)+tangent*run;
                for (int i=1;i<arcs;i++)
                {
                    float turn=i*Mathf.PI*.5f/arcs;
                    var direction=normal*Mathf.Cos(turn)+tangent*Mathf.Sin(turn);
                    rim.Add((pivot+direction*corner,direction));
                }
                (normal,tangent)=(tangent,-normal);
            }
            // Neighbours run out about as far as each other, so the face has no tears.
            int stations=rim.Count;
            runs.Clear();
            foreach (var (at,outward) in rim)
                runs.Add(Foot(map,at,outward,top));
            for (int i=1;i<stations*2;i++) Even(i%stations,(i-1)%stations);
            for (int i=stations*2-1;i>0;i--) Even((i-1)%stations,i%stations);
            bool any=false;
            uint heap=TrenchBanks.Hash(center);
            // The top of what the pad's edge is made of.
            float deck=body.position.y+(plan.Pad ? .09f : .055f);
            // Wind lifts dry sand. Damp soil stays where it was thrown, below the edge.
            float crest=deck+(map.Layout.Land.Desert ? .055f : -.03f);
            var turnBack=Quaternion.Inverse(body.rotation);
            var scale=body.localScale;
            int width=Rows+1;
            for (int i=0;i<=stations;i++)
            {
                int station=i%stations;
                var (at,outward)=rim[station];
                uint key=TrenchBanks.Hash(at);
                float run=runs[station], distance=station*Spacing;
                bool open=run>=0;
                float drop=body.position.y-map.DugHeight(at+outward*run,true);
                if (open && drop>.06f) any=true;
                run=Mathf.Max(.05f,run*Spread(heap,key,distance));
                float foot=map.DugHeight(at+outward*run,true);
                var above=at.World(top);
                // Heaps with bare stretches between them, none where the pad stands clear of the ground.
                float drift=open ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,.8f,Heap(heap,distance/1.9f,21)))*
                    Mathf.InverseLerp(.3f,.12f,body.position.y-map.DugHeight(at+outward*.3f,true)) : 0;
                any|=drift>0;
                bool shored=false, uphill=drop<.04f;
                for (int j=0;j<=Rows;j++)
                {
                    float t=Mathf.Min(1,j/(Rows-1f)), d=run*t;
                    float y=Mathf.Lerp(top,foot+.035f,1-Mathf.Pow(1-t,1.25f));
                    float rough=Mathf.Min(1,drop*1.6f)*Mathf.Sin(t*Mathf.PI);
                    d+=rough*(.09f*(TrenchBanks.Roll(key,j,17)-.5f)+.42f*(Heap(heap,distance/.95f,2.6f*t+3)-.5f));
                    y+=rough*(.07f*(TrenchBanks.Roll(key,j,29)-.5f)+.17f*(Heap(heap,distance/.8f,2.9f*t+9)-.5f));
                    if (j==Rows) d+=Scatter*Mathf.Min(1,2*run)*(.55f+.9f*TrenchBanks.Roll(key,7));
                    var p=at+outward*d;
                    float bed=map.DugHeight(p,true);
                    // Downhill the last row must reach bare ground before the bank disappears into it.
                    if (uphill) y=bed-.05f;
                    else if (j==Rows) y=bed;
                    else y=j==0 ? top-.03f : Mathf.Max(y,bed+.025f);
                    var spot=p.World(y);
                    float thick=y-bed;
                    if (drift>0)
                    {
                        // From under the deck's surface past the edge and down to the ground.
                        float over=Mathf.Lerp(-.45f,.35f+.6f*drift,j/(float)Rows)*(.93f+.14f*TrenchBanks.Roll(key,j,71));
                        var q=at+outward*over;
                        float land=map.DugHeight(q,true);
                        float high=over<0 ? crest+.055f*over/.3f : Mathf.Lerp(land-.03f,crest,Mathf.Pow(1-j/(float)Rows,1.4f)*1.7f);
                        spot=Vector3.Lerp(spot,q.World(high+.02f*(TrenchBanks.Roll(key,j,73)-.5f)),drift);
                        thick=Mathf.Lerp(thick,high-land,drift);
                        // A drift moves the foot sideways. Let the last crumbs meet the ground there.
                        if (j==Rows && !uphill) spot.y=map.DugHeight(spot.Ground(),true);
                    }
                    if (!shored && (y<=top-ShoreDepth || j==Rows))
                    {
                        face.Add((Vector3.Lerp(above,spot,Mathf.InverseLerp(above.y,y,top-ShoreDepth)),outward,open ? drop : 0));
                        shored=true;
                    }
                    above=spot;
                    float shade=(.8f+.4f*TrenchBanks.Roll(key,j,41))*(j==0 ? .7f : .9f+.16f*t);
                    // The ground shows through where the earth lies thin (Earthworks.shader).
                    shape.Add(Local(spot),default,Loose(shade,EarthMesh.Bare(thick)),lump);
                }
                if (i>0 && open && runs[i-1]>=0)
                    for (int j=0;j<Rows;j++)
                    {
                        int a=(i-1)*width+j, b=a+width;
                        shape.Triangle(a,b,a+1);
                        shape.Triangle(a+1,b,b+1);
                    }
                if (open && drop>.12f && TrenchBanks.Roll(key,53)<.6f)
                {
                    var p=at+outward*(run+.05f+.5f*TrenchBanks.Roll(key,59));
                    clods.Add((p.World(map.DugHeight(p,true)),.035f+.06f*TrenchBanks.Roll(key,61),
                        Loose(.7f+.4f*TrenchBanks.Roll(key,67),0)));
                }
            }
            if (!any) return false;
            var (points,normals,triangles)=(shape.Points,shape.Normals,shape.Triangles);
            for (int i=0;i<triangles.Count;i+=3)
            {
                int a=triangles[i], b=triangles[i+1], c=triangles[i+2];
                var facing=Vector3.Cross(points[b]-points[a],points[c]-points[a]);
                normals[a]+=facing; normals[b]+=facing; normals[c]+=facing;
            }
            // The ring closes on its first station.
            for (int j=0;j<width;j++)
                normals[j]=normals[stations*width+j]=normals[j]+normals[stations*width+j];
            for (int i=0;i<normals.Count;i++) normals[i]=normals[i]==default ? Vector3.up : normals[i].normalized;
            Shore(heap);
            foreach (var (at,size,shade) in clods) Clod(Local(at),size,shade);
            shape.Write(Mesh);
            return true;

            Vector3 Local(Vector3 world)
            {
                var spot=turnBack*(world-body.position);
                return new Vector3(spot.x/scale.x,spot.y/scale.y,spot.z/scale.z);
            }

            // Boards on pegs hold the tallest stretches back.
            void Shore(uint seed)
            {
                for (int i=0;i+BoardSpan<face.Count;i++)
                {
                    var (from,outward,drop)=face[i];
                    var (to,ahead,rest)=face[i+BoardSpan];
                    if (Mathf.Min(drop,rest)<.75f || Vector2.Dot(outward,ahead)<.99f || TrenchBanks.Roll(seed,i,83)>.72f) continue;
                    var slack=outward.World(0)*.07f;
                    var along=(to-from).normalized;
                    var up=(Vector3.up-outward.World(0)*.25f).normalized;
                    var thick=outward.World(0)*.022f;
                    for (int k=0;k<2;k++)
                    {
                        float slip=.22f*(TrenchBanks.Roll(seed,i,89+k)-.5f), tilt=.05f*(TrenchBanks.Roll(seed,i,97+k)-.5f);
                        Beam(from+slack+along*slip+up*(.21f*k-tilt),to+slack+along*slip+up*(.21f*k+tilt),up*.095f,thick,
                            board*(.75f+.4f*TrenchBanks.Roll(seed,i,101+k)));
                    }
                    for (int k=0;k<3;k++)
                    {
                        var foot=Vector3.Lerp(from,to,.08f+.42f*k)+slack*1.75f;
                        Beam(foot-up*.42f,foot+up*(.36f+.12f*TrenchBanks.Roll(seed,i,107+k)),along*.034f,thick*1.5f,board*.62f);
                    }
                    i+=BoardSpan;
                }
            }

            void Beam(Vector3 a,Vector3 b,Vector3 high,Vector3 thick,Color shade)
            {
                var length=(b-a)*.5f;
                // Keep the three in one order, or the beam is turned inside out.
                if (Vector3.Dot(Vector3.Cross(high,length),thick)<0) thick=-thick;
                var mid=(a+b)*.5f;
                Side(mid+thick,length,high); Side(mid-thick,-length,high);
                Side(mid+high,length,-thick); Side(mid-high,length,thick);
                Side(mid+length,-thick,high); Side(mid-length,thick,high);

                void Side(Vector3 at,Vector3 right,Vector3 rise)
                {
                    int first=shape.Points.Count;
                    var facing=(turnBack*Vector3.Cross(rise,right)).normalized;
                    for (int k=0;k<4;k++)
                    {
                        float x=k is 1 or 2 ? 1 : -1, y=k>1 ? 1 : -1;
                        // No two faces alike.
                        shape.Add(Local(at+right*x+rise*y),facing,shade,new Vector2(y*rise.magnitude,x*right.magnitude+first%256*3.7f-4096));
                    }
                    shape.Quad(first,first+1,first+2,first+3,facing);
                }
            }
        }

        // Whatever a spade turns up here, its colour, and how much of the ground shows through.
        static readonly Vector2 lump=new(0,(float)Grain.Loose);
        Color soil;
        Color Loose(float shade,float ground)
        {
            var loose=soil*shade;
            loose.a=ground;
            return loose;
        }

        // Thrown by the shovelful, so it lies in lobes.
        internal static float Spread(uint seed,uint key,float x,float z=0) =>
            .74f+.44f*Heap(seed,x/1.5f,z/1.5f)+.12f*TrenchBanks.Roll(key,3);

        // Smooth heaps from one repeatable roll per unit.
        static float Heap(uint seed,float a,float b)
        {
            int i=(int)a, j=(int)b;
            float x=Mathf.SmoothStep(0,1,a-i), y=Mathf.SmoothStep(0,1,b-j);
            return Mathf.Lerp(Mathf.Lerp(TrenchBanks.Roll(seed,i,j+131),TrenchBanks.Roll(seed,i+1,j+131),x),
                Mathf.Lerp(TrenchBanks.Roll(seed,i,j+132),TrenchBanks.Roll(seed,i+1,j+132),x),y);
        }

        void Even(int i,int beside)
        {
            if (runs[i]>=0) runs[i]=Mathf.Min(runs[i],Mathf.Max(.15f,runs[beside])+Spacing*.6f);
        }

        // A lump of earth that rolled off the foot.
        void Clod(Vector3 at,float size,Color shade)
        {
            int first=shape.Points.Count;
            for (int i=0;i<5;i++)
            {
                float turn=i*Mathf.PI*.5f+size*90;
                var side=i==4 ? Vector3.up*.8f : new Vector3(Mathf.Cos(turn),-.2f,Mathf.Sin(turn))*(i%2==0 ? 1 : 1.35f);
                shape.Add(at+side*size,side.normalized,shade,lump);
            }
            for (int i=0;i<4;i++) shape.Triangle(first+4,first+(i+1)%4,first+i);
        }

        // How far the bank runs before it meets the ground. A trench or a bunker's way down stays open.
        static float Foot(Battlefield map,Vector2 at,Vector2 outward,float top)
        {
            if (map.CutWeight(at+outward*.2f)>.6f) return -1;
            float run=0;
            for (;run<Reach;run+=Step)
            {
                var p=at+outward*run;
                if (map.CutWeight(p)>.9f || top-Fall*run<=map.DugHeight(p,true)) break;
            }
            return run;
        }
    }
}
