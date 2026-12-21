using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal Trenchworks Trenches => land.Trenches;
    }

    // Draw orders from the headquarters record, never from a hidden agent's path.
    public sealed class FieldMarks
    {
        readonly FieldGame play;
        readonly Battlefield field;
        Vector3[] points=new Vector3[6000], previous=new Vector3[6000];
        Color[] colors=new Color[6000];
        readonly List<int> indices = new List<int>(9000);
        readonly List<((Vector2 center,float radius,float width,int gap,int steps) shape,int start,int end,bool cut)> rings=new(128);
        readonly List<((Vector2,Vector2,float,int,int,bool) shape,int start,int end)> lines=new(128);
        readonly List<float> splits=new(32);
        int treadRevision, bridgeRevision;
        CraterBed survey;
        int holes,previousHoles;
        bool excavated;
        readonly List<((Vector2,Vector2,Vector2,Vector2,int,int,bool) shape,int start,int end)> strips=new(128);
        readonly List<float> distances=new(128);
        readonly List<Vector2> banks=new(128);
        (int start,int end) footprint, previousFootprint;
        (Blueprint,Vector2,float,int) sampledPlot;
        int ringCount, previousRings, ringCuts, previousCuts;
        int lineCount, previousLines;
        int stripCount, previousStrips;
        int vertexCount,previousCount;
        bool writing,recolored;
        readonly Mesh mesh;
        readonly Material material;
        // The Orders shader takes linear vertex colours. Convert the HUD's
        // sRGB swatches once.
        static Color GroundTint(Color32 tint,float alpha=1)
        {
            var linear=((Color)tint).linear;
            linear.a=alpha;
            return linear;
        }
        static readonly Color ink=GroundTint(FieldHud.ink), highlight=GroundTint(FieldHud.white);
        static readonly Color ivory=GroundTint(FieldHud.friendlyMark), amber=GroundTint(FieldHud.amber);
        static readonly Color opposing=GroundTint(FieldHud.accent), risk=GroundTint(new(226,83,54,255));
        static readonly Color planned=GroundTint(new(62,211,245,255)), clear=GroundTint(new(91,233,184,255));
        static readonly Color sage=GroundTint(new(181,203,144,255)), quiet=GroundTint(new(159,153,140,255));
        readonly List<(Vector3 at,float alpha)> contacts = new List<(Vector3,float)>(64);
        float stroke, pixel, groundPixel, pen, fade = 1;
        Vector2 fieldRight;
        float sideLimit;

        // Only player commands use the shared mark shader above the weather.
        internal static Material CommandMaterial() => new Material(Resources.Load<Shader>("Field/Orders"))
            { renderQueue = (int)RenderQueue.Transparent + 10 };

        public FieldMarks(FieldGame play, Transform parent)
        {
            this.play = play;
            field = play.Game.Map;
            var node = new GameObject("Orders", typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(parent, false);
            mesh = new Mesh { name = "Command marks", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material = CommandMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Keep a matching prefix in the old buffer until a mark actually changes.
        void Reserve(int end)
        {
            if (end>points.Length)
            {
                int size=Mathf.Max(end,points.Length*2);
                System.Array.Resize(ref points,size);
                if (size>colors.Length) System.Array.Resize(ref colors,size);
            }
            if (writing) return;
            if (vertexCount!=0) System.Array.Copy(previous,points,vertexCount);
            writing=true;
        }

        void Corners(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int i=vertexCount;
            points[i]=a; points[i+1]=b; points[i+2]=c; points[i+3]=d;
            vertexCount=i+4;
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            int i=vertexCount;
            if (!writing || i+4>points.Length) Reserve(i+4);
            Corners(a,b,c,d);
            color.a*=fade;
            // All four corners always share a tint, even when the mark moves.
            if (!recolored && colors[i].Equals(color)) return;
            colors[i]=colors[i+1]=colors[i+2]=colors[i+3]=color;
            recolored=true;
        }

        // A boundary triangle can already be higher than the duckboards.
        internal static float CutSurface(Battlefield map,Vector2 point) =>
            Mathf.Max(map.DugHeight(point,true),map.RootHeight(point,Battlefield.BoardLevel));

        // CraterBed.Near tests whole 8 m tiles. Include the 3 m PlotBand probe
        // because a newly occupied tile alone can change tessellation.
        bool NewCraterNear(Vector2 center,float radius,int first)
        {
            Debug.Assert(first>=0 && first<=holes);
            center=Vector2.Max(center,Vector2.zero);
            for (int i=first;i<holes;i++)
            {
                var hole=survey.Holes[i];
                var d=hole.At-center;
                float reach=radius+hole.Radius+8+3;
                if (Mathf.Abs(d.x)<=reach && Mathf.Abs(d.y)<=reach) return true;
            }
            return false;
        }

        internal static float MarkHeight(Battlefield map,Vector2 point,bool excavated)
        {
            // A band can cross both raised wheel strips between vertex samples.
            if (map.DeckAt(point) is {} span) return span.Height(point)+BridgeSpan.TrackLift;
            return excavated && map.NearExcavation(point,1) ? CutSurface(map,point) : map.RootHeight(point);
        }

        Vector3 Drape(Vector2 point,bool uncut=false) =>
            point.World(MarkHeight(field,point,!uncut && excavated)+.065f);

        // As in TrenchWalk.OnFloor, the brush along a line is quadratic within
        // each half-metre cell. Both ends can be clear with a wall in between.
        void Crossings(Vector2 a,Vector2 b,bool floor)
        {
            static float Boundary(float at,float delta) => delta==0 ? float.PositiveInfinity :
                ((delta>0 ? Mathf.Floor(at)+1 : Mathf.Ceil(at)-1)-at)/delta;
            var span=(b-a)*2;
            float x=Boundary(a.x*2,span.x), y=Boundary(a.y*2,span.y);
            float start=0, low=field.GroundWeight(a);
            while (true)
            {
                float end=Mathf.Min(1,Mathf.Min(x,y));
                float high=field.GroundWeight(Vector2.Lerp(a,b,end));
                float mid=field.GroundWeight(Vector2.Lerp(a,b,(start+end)*.5f));
                float curve=2*(low+high-2*mid), slope=high-low-curve;
                if (low>0 || mid>0 || high>0)
                {
                    Roots(Battlefield.TrenchBank);
                    if (floor) Roots(Battlefield.TrenchFloor);
                    // The cut mesh changes face on the descending diagonal of the same cell.
                    Add(Boundary((a.x+a.y)*2+(span.x+span.y)*start,(span.x+span.y)*(end-start)));
                }
                if (end>=1) break;
                if (high>0) splits.Add(end);
                if (x==end) x+=1/Mathf.Abs(span.x);
                if (y==end) y+=1/Mathf.Abs(span.y);
                start=end;
                low=high;

                void Roots(float limit)
                {
                    float c=low-limit;
                    if (Mathf.Abs(curve)<.00001f)
                    {
                        if (high!=low) Add(-c/(high-low));
                        return;
                    }
                    float disc=slope*slope-4*curve*c;
                    if (disc<0) return;
                    if (disc==0) { Add(-slope/(2*curve)); return; }
                    float q=-.5f*(slope+Mathf.Sign(slope)*Mathf.Sqrt(disc));
                    Add(q/curve);
                    Add(c/q);
                }
                void Add(float t)
                {
                    if (t>0 && t<1) splits.Add(Mathf.Lerp(start,end,t));
                }
            }
        }

        // Survey the two edges independently. Orders end at the bank, while
        // selection and connection marks resume on boards beyond the wall.
        void SurfaceBand(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color,bool floor,bool uniform=false)
        {
            if (!excavated || !field.NearExcavation((a+d)*.5f,
                Mathf.CeilToInt(((c-a).magnitude+(b-a).magnitude)*.5f)+1))
            {
                // On lines and rings the outer edge and fixed width bound all four corner probes.
                Quad(Drape(a,uniform),Drape(b,uniform),Drape(d,uniform),Drape(c,uniform),color);
                return;
            }
            splits.Clear();
            Crossings(a,c,floor);
            Crossings(b,d,floor);
            var from=(a+b)*.5f;
            var to=(c+d)*.5f;
            var stairs=play.View.Trenches;
            bool treads=floor && stairs.TreadCrossings(from,to,splits);
            if (splits.Count>1) splits.Sort();
            float start=0, draped=-1;
            Vector3 edgeA=default,edgeB=default;
            for (int i=0;i<=splits.Count;i++)
            {
                float end=i==splits.Count ? 1 : splits[i];
                if (end<=start) continue;
                float mid=(start+end)*.5f;
                if (treads && stairs.TryTread(Vector2.Lerp(from,to,mid),out float top))
                {
                    float y=top+.025f;
                    Quad(Vector2.Lerp(a,c,start).World(y),Vector2.Lerp(b,d,start).World(y),
                        Vector2.Lerp(b,d,end).World(y),Vector2.Lerp(a,c,end).World(y),color);
                }
                else
                {
                    float left=field.CutWeight(Vector2.Lerp(a,c,mid));
                    float right=field.CutWeight(Vector2.Lerp(b,d,mid));
                    if (Mathf.Max(left,right)<=Battlefield.TrenchBank ||
                        floor && Mathf.Min(left,right)>=Battlefield.TrenchFloor)
                    {
                        var p=draped==start ? edgeA : Drape(Vector2.Lerp(a,c,start));
                        var q=draped==start ? edgeB : Drape(Vector2.Lerp(b,d,start));
                        edgeA=Drape(Vector2.Lerp(a,c,end));
                        edgeB=Drape(Vector2.Lerp(b,d,end));
                        draped=end;
                        Quad(p,q,edgeB,edgeA,color);
                    }
                }
                start=end;
            }
        }

        // Like FieldView.Sample, reuse terrain only at identical points
        // between excavations. Colour and contact fade are always current.
        void Replay(int start,int end,Color color)
        {
            int count=end-start;
            if (count==0) return;
            Debug.Assert(start>=0 && end<=previousCount && count%4==0);
            if (writing || start!=vertexCount)
            {
                Reserve(vertexCount+count);
                System.Array.Copy(previous,start,points,vertexCount,count);
            }
            Tint(count,color,start==vertexCount);
            vertexCount+=count;
        }

        // A single colour sample is conclusive only for the same uniform span.
        void Tint(int count,Color color,bool sameSpan)
        {
            color.a*=fade;
            if (sameSpan && colors[vertexCount].Equals(color)) return;
            System.Array.Fill(colors,color,vertexCount,count);
            recolored=true;
        }

        // Height cannot move a point sideways in this orthographic view.
        bool Outside(Vector2 a,Vector2 b,float margin)
        {
            float limit=sideLimit+margin;
            float x=Vector2.Dot(a-play.Rig.Focus,fieldRight);
            if (Mathf.Abs(x)<=limit) return false;
            float y=Vector2.Dot(b-play.Rig.Focus,fieldRight);
            return x>limit ? y>limit : y< -limit;
        }

        void Dashes(Vector2 a, Vector2 b, float width, Color color)
        {
            int n=Mathf.CeilToInt((b-a).magnitude / Mathf.Max(.95f, play.Rig.Span*.042f));
            if (n>0) Line(a,b,width,color,n);
        }

        void Line(Vector2 a,Vector2 b,float width,Color color,int dashes=0,bool floor=true)
        {
            width=Mathf.Max(width,groundPixel*2);
            float halo=Mathf.Max(width+groundPixel*2,width*1.85f);
            if (dashes>0 && Outside(a,b,halo*.5f)) return;
            bool changed=lineCount<previousLines && previousHoles!=holes &&
                NewCraterNear((a+b)*.5f,(Vector2.Distance(a,b)+halo)*.5f,previousHoles);
            Layer(halo,ink);
            Layer(width,color);

            void Layer(float size,Color tint)
            {
                var shape=(a,b,size,dashes,field.SurfaceRevision,floor);
                int start=vertexCount;
                var saved=lineCount<previousLines ? lines[lineCount] : default;
                if (!changed && lineCount<previousLines && saved.shape.Equals(shape))
                {
                    Replay(saved.start,saved.end,tint);
                    if (saved.start==start) { ++lineCount; return; }
                }
                else
                {
                    var delta=b-a;
                    var edge=Vector2.Perpendicular(delta).normalized*(size*.5f);
                    for (int i=0;i<Mathf.Max(1,dashes);i++)
                    {
                        var from=dashes==0 ? a : a+delta*(i/(float)dashes);
                        var to=dashes==0 ? b : a+delta*((i+.63f)/dashes);
                        SurfaceBand(from-edge,from+edge,to-edge,to+edge,tint,floor,uniform:true);
                    }
                }
                if (lineCount==lines.Count) lines.Add(default);
                lines[lineCount++]=(shape,start,vertexCount);
            }
        }

        static readonly Vector2[] nearRing=Circle(32), farRing=Circle(20), wideRing=Circle(72);
        static Vector2[] Circle(int n)
        {
            var directions=new Vector2[n+1];
            directions[0]=Vector2.right;
            for (int i = 1; i <= n; ++i)
            {
                float angle = 2*Mathf.PI*i/n;
                directions[i]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            }
            return directions;
        }

        internal static bool RingGroundUnchanged(Battlefield field,int cuts,Vector2 center,float radius,float width)
        {
            int count=field.Cuts.Count;
            if (cuts>=count) return cuts==count;
            // Each layer passes its full width, including the ink on the outer pass.
            float reach=radius+width*.5f+Landscape.CutReach;
            for (int i=cuts;i<count;i++)
            {
                var (a,b,_)=field.Cuts[i];
                if ((center-Battlefield.NearestOnLine(center,a,b)).sqrMagnitude<=reach*reach) return false;
            }
            return true;
        }

        Vector2[] SmallRing => play.Rig.Span<18 ? nearRing : farRing;

        // A round end or a half-cell corner can be narrower than a straight cut.
        float FloorLimit(Vector2 center)
        {
            if (field.CutWeight(center)<Battlefield.TrenchFloor) return float.PositiveInfinity;
            var directions=SmallRing;
            float limit=Battlefield.TrenchFloorRadius-.01f;
            while (limit>.001f && !Fits()) limit*=.85f;
            return limit;

            bool Fits()
            {
                for (int i=1;i<directions.Length;i++)
                    if (!TrenchWalk.OnFloor(field,center+directions[i-1]*limit,center+directions[i]*limit)) return false;
                return true;
            }
        }

        void Ring(Vector2 center,float radius,float width,Color color,int gap=0,float limit=float.PositiveInfinity)
        {
            radius=Mathf.Min(radius,limit);
            if (radius<=0) return;
            width=Mathf.Min(radius*.5f,Mathf.Max(width,2*groundPixel));
            float halo=Mathf.Min(radius*.75f,Mathf.Max(width+2*groundPixel,width*1.4f));
            radius=Mathf.Min(radius,limit-halo*.5f);
            Debug.Assert(radius>halo*.5f && radius+halo*.5f<=limit+.0001f);
            float outer=radius+halo*.5f;
            if (Mathf.Abs(Vector2.Dot(center-play.Rig.Focus,fieldRight))>sideLimit+outer) return;
            var directions=radius>12 ? wideRing : SmallRing;
            // Include the half-chord reach of each band's probe on a large ring.
            bool changed=ringCount<previousRings && previousHoles!=holes &&
                NewCraterNear(center,outer*(1+Mathf.PI/(directions.Length-1)),previousHoles);
            bool cut=false;
            if (excavated)
            {
                var prior=ringCount<previousRings ? rings[ringCount] : default;
                cut=!changed && previousCuts==ringCuts && prior.shape.center.Equals(center) &&
                    prior.shape.radius==radius && prior.shape.width==halo ? prior.cut :
                    field.NearExcavation(center,Mathf.CeilToInt(outer)+1);
            }
            // At district zoom a contact grows in metres but stays tiny on screen.
            // Keep the dash pattern and all bank crossings at their original resolution.
            if (radius>12 && gap==0 && !cut && outer<=48*pixel)
            {
                directions=outer<=20*pixel ? farRing : nearRing;
                Debug.Assert(outer*(1-Mathf.Cos(Mathf.PI/(directions.Length-1)))<=pixel*.25f);
            }
            RingLayer(center,radius,halo,ink,gap,directions,cut,changed);
            RingLayer(center,radius,width,color,gap,directions,cut,changed);
        }

        void RingLayer(Vector2 center,float radius,float width,Color color,int gap,Vector2[] directions,bool cut,bool changed)
        {
            var shape=(center,radius,width,gap,directions.Length);
            int start=vertexCount;
            var saved=ringCount<previousRings ? rings[ringCount] : default;
            if (!changed && ringCount<previousRings && saved.shape.Equals(shape) &&
                (previousCuts==ringCuts || RingGroundUnchanged(field,previousCuts,center,radius,width)))
            {
                Replay(saved.start,saved.end,color);
                if (saved.start==start && saved.cut==cut) { ++ringCount; return; }
            }
            else
            {
                float outer=radius+width*.5f, inner=radius-width*.5f;
                var a=center+directions[0]*outer;
                var b=center+directions[0]*inner;
                var left=cut ? default : Drape(a,uncut:true);
                var right=cut ? default : Drape(b,uncut:true);
                int last=directions.Length-1;
                // Nothing consumes the final pair of heights if the ring ends in a gap.
                if (gap>0 && last%gap==0) --last;
                // Uncut segments always emit one quad. Reserve and tint the whole band once.
                int count=4*(gap==0 ? last : last-last/gap);
                if (!cut && count>0)
                {
                    Reserve(start+count);
                    Tint(count,color,saved.start==start && saved.end==start+count);
                }
                for (int i=1;i<=last;i++)
                {
                    var c=center+directions[i]*outer;
                    var d=center+directions[i]*inner;
                    bool draw=gap==0 || i%gap!=0;
                    if (cut)
                    {
                        if (draw) SurfaceBand(a,b,c,d,color,true,uniform:true);
                        a=c;
                        b=d;
                    }
                    else
                    {
                        var nextLeft=Drape(c,uncut:true);
                        var nextRight=Drape(d,uncut:true);
                        if (draw) Corners(left,right,nextRight,nextLeft);
                        left=nextLeft;
                        right=nextRight;
                    }
                }
                Debug.Assert(cut || vertexCount==start+count);
            }
            if (ringCount==rings.Count) rings.Add(default);
            rings[ringCount++]=(shape,start,vertexCount,cut);
        }

        // A solid keyline stays readable across both the salt and dark courtyards.
        void Trace(Vector2 a,Vector2 b,Color color,float width,bool floor=true,float step=.7f)
        {
            if (Outside(a,b,Mathf.Max(width,groundPixel*2))) return;
            int steps=Mathf.CeilToInt((b-a).magnitude/step);
            var last=a;
            for (int i=1;i<=steps;i++)
            {
                var p=Vector2.Lerp(a,b,i/(float)steps);
                Line(last,p,width,color,floor:floor);
                last=p;
            }
        }

        void WorkEdge(Vector2 a,Vector2 b,Color color,ref float remaining)
        {
            if (remaining<0) { Trace(a,b,color,pen); return; }
            float length=Vector2.Distance(a,b);
            if (remaining>0)
            {
                var end=Vector2.MoveTowards(a,b,remaining);
                Trace(a,end,color,pen*1.55f);
                remaining=Mathf.Max(0,remaining-length);
                if (end.Equals(b)) return;
                a=end;
            }
            color.a=.48f;
            Trace(a,b,color,pen);
        }

        void Site(Vector2 at,Color color,Blueprint plan,float yaw,Assignment job=null)
        {
            Vector2 Local(float x,float z) => Footprint.ToWorld(new Vector2(x,z),at,yaw);
            float x=plan.Width*.5f, z=plan.Depth*.5f;
            bool post=plan.Type==Works.Outpost;
            if (post) z=Skirmish.PostRadius;
            Vector2 Corner(int i) => post ? Skirmish.PostRingPoint(at,yaw,i) :
                Local(i==1 || i==2 ? x : -x,i>=2 ? z : -z);
            int count=post ? Skirmish.PostRingSides : 4;
            var first=Corner(0);
            float remaining=job==null ? -1 : job.Progress*(post ? count*Vector2.Distance(first,Corner(1)) :
                2*(plan.Width+plan.Depth));
            bool gun=job==null && plan.Type is (Works.MGNest or Works.Bunker);
            var last=first;
            for (int i=1;i<=count;i++)
            {
                var next=i==count ? first : Corner(i);
                // Keep the uphill keyline above short crests, even at oblique yaw.
                if (gun) Trace(last,next,color,pen,step:.25f);
                else WorkEdge(last,next,color,ref remaining);
                last=next;
            }
            float front=plan.Garrison ? 1 : -1;
            float reach=Mathf.Max(.92f,pen*5);
            var tip=Local(0,front*(z+reach));
            for (int side=-1;side<=1;side+=2)
                Trace(Local(side*reach*.72f,front*z),tip,color,pen*1.35f,step:gun ? .25f : .7f);
        }

        const int FanSteps=20;
        internal static readonly Color GunWash=new(clear.r,clear.g,clear.b,.15f);
        readonly Vector2[] rays=new Vector2[FanSteps+1];
        readonly float[] rayReach=new float[FanSteps+1];
        readonly List<(Battlefield.Scenery shape,bool lost)> roofs=new(8);
        (Blueprint,Vector2,float,int,int,int,Structure) gunPlot;
        int gunHoles;
        readonly List<Structure> gunObstacles=new();
        (int start,int end) fan,previousFan;

        // A report can arrive long after the physical terrain changed.
        bool SurveyRoofs(Vector2 port,float range)
        {
            bool unchanged=true;
            int count=0;
            var armies=play.Game.Armies;
            for (int side=0;side<armies.Count;side++)
            {
                var owner=armies[side];
                for (int i=0;i<owner.Sites.Count;i++)
                {
                    var site=owner.Sites[i];
                    if (site.Host!=null || !play.View.ShowsSite(site) ||
                        (site.Position-port).sqrMagnitude>(range+14)*(range+14)) continue;
                    bool lost=owner==play.Game.Own ? site.Lost : play.View.RivalSiteTaken(owner,i);
                    if (count==roofs.Count) roofs.Add(default);
                    var roof=roofs[count];
                    if (roof.shape.Site!=site || roof.lost!=lost)
                    {
                        roofs[count]=(field.ReportedService(site,owner.Faction,lost),lost);
                        unchanged=false;
                    }
                    count++;
                }
            }
            if (count==roofs.Count) return unchanged;
            roofs.RemoveRange(count,roofs.Count-count);
            return false;
        }

        // Long wedges span up to 15 m between adjacent traces. Subdivide the
        // paint only, preserving both the exact shot limits and the bank holes.
        void PlotBand(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color)
        {
            float width2=Mathf.Max((b-a).sqrMagnitude,(d-c).sqrMagnitude);
            var mid=(a+d)*.5f;
            bool cut=excavated && width2<=4 && field.NearExcavation(mid,3);
            if (width2>(cut ? .25f*.25f : 4))
            {
                var ab=(a+b)*.5f;
                var cd=(c+d)*.5f;
                PlotBand(a,ab,c,cd,color);
                PlotBand(ab,b,cd,d,color);
            }
            else if (cut) SurfaceBand(a,b,c,d,color,true);
            else
            {
                var p=Drape(a,true);
                var q=Drape(d,true);
                // A ridge or hollow can cross the diagonal even on undug land.
                if ((d-a).sqrMagnitude>.5f && Mathf.Abs(Drape(mid,true).y-(p.y+q.y)*.5f)>.04f)
                {
                    var ab=(a+b)*.5f;
                    var cd=(c+d)*.5f;
                    var ac=(a+c)*.5f;
                    var bd=(b+d)*.5f;
                    var center=(ab+cd)*.5f;
                    PlotBand(a,ab,ac,center,color);
                    PlotBand(ab,b,center,bd,color);
                    PlotBand(ac,center,c,cd,color);
                    PlotBand(center,bd,cd,d,color);
                }
                else Quad(p,Drape(b,true),q,Drape(c,true),color);
            }
        }

        // Structure.Layout, PortHeight and NestMuzzle in model space. Creating a
        // real Structure here would mark its footprint on the routing grid.
        internal static bool TryGunOrigin(Battlefield map,TrenchHub hub,out Vector3 origin)
        {
            bool nest=hub.Plan.Type==Works.MGNest;
            var port=hub.Center-hub.Normal(0)*((nest ? 1.85f : 1.84f)*hub.Plan.Scale);
            origin=port.World(map.Natural(hub.Center)+(nest ? 1.295f : .78f));
            return origin.y>map.ViewedFloor(port) && origin.y>map.DugHeight(port,true);
        }

        void GunPreview(Blueprint plan,Vector2 at,float yaw,Structure existing=null)
        {
            var hub=new TrenchHub(plan,at,yaw,play.Game.Viewer);
            var wing=Vector2.Perpendicular(hub.Normal(0));
            bool valid=play.Mode==Tool.Select || play.Invalid==null;
            for (int side=-1;side<=1;side+=2)
                Trace(hub.Approach(0)+wing*side,hub.Sill(0),valid ? ivory : risk,pen*1.3f);
            if (!valid) return;

            bool nest=plan.Type==Works.MGNest;
            if (!TryGunOrigin(field,hub,out var from))
            {
                Blocked(from.Ground());
                return;
            }
            var port=from.Ground();
            float range=Person.RangeAgainstInfantry(Role.Line,gunner:true);
            var key=(plan,at,yaw,field.SurveyRevision,field.SurfaceRevision,field.Sandbags.Count,existing);
            // Rays outlive the drawn fan when the cursor leaves the field.
            bool cached=SurveyRoofs(port,range) && gunPlot.Equals(key) &&
                (gunHoles==holes || !NewCraterNear(port,range,gunHoles));
            gunHoles=holes;
            if (!cached)
            {
                gunPlot=key;
                if (existing!=null)
                {
                    // The old breastwork is being replaced. Trace the rest of
                    // the neighbourhood with the same visibility as placement.
                    gunObstacles.Clear();
                    var span=Vector2.one*range;
                    foreach (var b in field.ShotCandidates(port-span,port+span))
                        if (b!=existing) gunObstacles.Add(b);
                }
                float half=nest ? 90 : Mathf.Atan2(.32f*plan.Scale,Structure.PortSetback)*Mathf.Rad2Deg;
                for (int i=0;i<=FanSteps;i++)
                {
                    var ray=Footprint.ToWorld(Vector2.up,Vector2.zero,yaw+half*(2f*i/FanSteps-1));
                    rays[i]=ray;
                    var target=port+ray*range;
                    var to=target.World(field.ViewedFloor(field.Size.Clamp(target))+Profile.Roster[(int)Role.Line].Eye);
                    // Pick traces public terrain and shells without mobile hulls or live services.
                    var hit=existing==null ? ShotPath.Pick(field,from,to) :
                        ShotPath.Toss(field,from,to,default,gunObstacles,skipServices:true,viewed:true);
                    foreach (var (roof,_) in roofs)
                    {
                        var d=roof.Center-port;
                        if ((d-ray*Mathf.Clamp(Vector2.Dot(ray,d),0,range)).sqrMagnitude<=roof.Radius*roof.Radius)
                            hit.Trace(roof,from,to);
                    }
                    rayReach[i]=range*hit.Time;
                    Debug.Assert(hit.Time>=0 && hit.Time<=1);
                }
            }

            int start=vertexCount;
            if (cached && previousFan.end>previousFan.start)
                Replay(previousFan.start,previousFan.end,GunWash);
            else
            {
                // Stop each wedge at the shorter ray. Never paint through a corner
                // just because the next sample clears it.
                for (int i=1;i<=FanSteps;i++)
                {
                    var a=port;
                    var b=port;
                    float limit=Mathf.Min(rayReach[i-1],rayReach[i]);
                    for (float d=0;d<limit;d+=2)
                    {
                        float end=Mathf.Min(d+2,limit);
                        var c=port+rays[i-1]*end;
                        var e=port+rays[i]*end;
                        PlotBand(a,b,c,e,GunWash);
                        a=c;
                        b=e;
                    }
                }
            }
            fan=(start,vertexCount);
            for (int i=1;i<=FanSteps;i++)
            {
                float limit=Mathf.Min(rayReach[i-1],rayReach[i]);
                if (limit<.1f) continue;
                var left=port+rays[i-1]*limit;
                var right=port+rays[i]*limit;
                Trace(left,right,limit<range ? amber : clear,stroke,step:1.5f);
                if (i==1 || i==FanSteps) Line(port,i==1 ? left : right,stroke,clear,Mathf.CeilToInt(limit/4));
            }
        }

        readonly Siltline.Site draft=new();
        void ServicePreview(Blueprint plan,Vector2 at,float yaw)
        {
            if (!plan.ProvidesCare && plan.Type is not (Works.Relay or Works.Depot)) return;
            var force=play.Game.Own;
            draft.Type=plan.Type;
            if (plan.ProvidesCare) Ring(at,force.CareReach(draft),pen,ivory,4);
            if (draft.Node)
            {
                Ring(at,force.ResupplyReach,pen,clear,3);
                Ring(at,Skirmish.InfantryReach,pen,sage,2);
                Ring(at,Skirmish.BaseReach(draft),pen,planned,5);
            }
            if (plan.Type==Works.Relay) Ring(at,force.RelayReach,pen,planned,4);
            var (mast,linked)=play.Display.NearestMast(at);
            if (mast!=null)
            {
                // Limit distant links to the visible field around the ghost.
                float span=play.Rig.Span*(play.Rig.Lens.aspect+2);
                var end=Vector2.MoveTowards(at,mast.Position,span);
                if (linked) Trace(at,end,clear,pen,step:3);
                else Line(at,end,pen,amber,Mathf.CeilToInt(Vector2.Distance(at,end)/5));
            }
            if (plan.Type is not (Works.ForwardBase or Works.Depot) || play.Conversion!=null) return;
            // Illustrate the rear centre slot. Bays() registers live truck routes
            // and may choose another face once work is complete.
            var back=Footprint.ToWorld(Vector2.down,Vector2.zero,yaw);
            var bay=at+back*(plan.Depth*.5f+4.5f);
            var turn=bay+back*SupplyRun.ApproachDistance;
            var half=Routes.WreckSize(Role.Hauler);
            var edge=Vector2.Perpendicular(back)*half.y;
            var stop=bay-back*half.x;
            var tint=field.Size.Inside(turn,half.y) && field.Routes.Cruise(turn,bay,avoidTrench:true) ? ivory : amber;
            Line(stop-edge,stop+edge,pen,tint);
            for (int side=-1;side<=1;side+=2)
            {
                Line(stop+edge*side,turn+edge*side,pen,tint,6);
                Line(bay+edge*side+back*2,bay,pen,tint);
            }
            Trace(turn,bay,tint,pen,step:2);
        }

        void Blocked(Vector2 at)
        {
            float r=Mathf.Max(.49f,pen*2);
            for (int s=-1;s<=1;s+=2)
            {
                var d=new Vector2(r,s*r);
                Trace(at-d,at+d,risk,pen);
            }
        }

        // Drape the actual rotated footprint over the terrain. No sampled
        // buildability grid: the tint is the current order's verdict.
        void Ground()
        {
            var plan=play.Plan;
            var tint=sage;
            tint.a=.78f;
            foreach (var site in play.Game.Own.Sites)
            {
                float r=Skirmish.BaseReach(site);
                if (!site.Lost && r>0) Ring(site.Position,r,Mathf.Max(.11f,stroke*1.8f),tint);
            }
            bool presence=!plan.NeedsBase, outside=play.Invalid==Skirmish.OutsideArea;
            if (presence || outside)
            {
                var near=play.Game.NearestArea(plan,play.BuildPoint);
                if (presence && near.radius==Skirmish.PresenceReach)
                    Ring(near.center,near.radius,Mathf.Max(.11f,stroke*1.8f),tint,4);
                if (outside && near.radius>0)
                    Dashes(play.BuildPoint,Vector2.MoveTowards(near.center,play.BuildPoint,near.radius),stroke*2,tint);
            }
            if (plan.Line) return;
            if (!play.UsingPlot && play.NearbyPlot is Vector2 plot)
            {
                var landing=clear;
                landing.a=.72f;
                Dashes(play.WorldMouse,plot,pen,clear);
                Site(plot,landing,plan,play.BuildYaw);
                Ring(plot,.6f,pen,clear);
            }
            if (plan.Type is Works.Bunker or Works.MGNest) GunPreview(plan,play.BuildPoint,play.BuildYaw);
            else ServicePreview(plan,play.BuildPoint,play.BuildYaw);
            var wash=play.Invalid==null ? clear : risk;
            wash.a=plan.Type==Works.Outpost ? .48f : .43f;
            var shape=(plan,play.BuildPoint,play.BuildYaw,field.Cuts.Count);
            int start=vertexCount;
            if (sampledPlot.Equals(shape) && previousFootprint.end>previousFootprint.start &&
                (previousHoles==holes || !NewCraterNear(play.BuildPoint,plan.Type==Works.Outpost ?
                    Skirmish.PostRadius+Blueprint.Of(Works.Trench).Width/3 : plan.Radius,previousHoles)))
                Replay(previousFootprint.start,previousFootprint.end,wash);
            else FillGround(plan,wash);
            sampledPlot=shape;
            footprint=(start,vertexCount);
        }

        void FillGround(Blueprint plan,Color wash)
        {
            if (plan.Type==Works.Outpost)
            {
                float half=Blueprint.Of(Works.Trench).Width/3;
                var last=Skirmish.PostRingPoint(play.BuildPoint,play.BuildYaw,Skirmish.PostRingSides-1);
                var edge=(last-play.BuildPoint).normalized*half;
                for (int i=0;i<Skirmish.PostRingSides;i++)
                {
                    var p=Skirmish.PostRingPoint(play.BuildPoint,play.BuildYaw,i);
                    var next=(p-play.BuildPoint).normalized*half;
                    PlotBand(last-edge,last+edge,p-next,p+next,wash);
                    last=p;
                    edge=next;
                }
                return;
            }
            int nx=Mathf.CeilToInt(plan.Width), nz=Mathf.CeilToInt(plan.Depth);
            var right=Footprint.ToWorld(Vector2.right,Vector2.zero,play.BuildYaw);
            var forward=Vector2.Perpendicular(right);
            Vector2 Corner(int x,int z) => play.BuildPoint+right*((x/(float)nx-.5f)*plan.Width)+
                forward*((z/(float)nz-.5f)*plan.Depth);
            for (int z=0;z<nz;z++)
            for (int x=0;x<nx;x++)
                PlotBand(Corner(x,z),Corner(x+1,z),Corner(x,z+1),Corner(x+1,z+1),wash);
        }

        void CourseLines(List<Vector2> path,Color color)
        {
            for (int i=1;i<path.Count;i++) Dashes(path[i-1],path[i],stroke*2,color);
        }

        // Measure turns over a trench width, independent of mouse sampling.
        // Keep every original vertex for verdicts and the advancing cut.
        internal static void Banks(List<Vector2> path,float half,List<float> along,List<Vector2> edges)
        {
            edges.Clear();
            along.Clear();
            along.Add(0);
            for (int i=1;i<path.Count;i++) along.Add(along[^1]+Vector2.Distance(path[i-1],path[i]));
            float length=along[^1], reach=Mathf.Min(half*2,length);
            Vector2 At(float d)
            {
                if (d<=0) return path[0];
                if (d>=length) return path[^1];
                int k=along.BinarySearch(d);
                if (k>=0) return path[k];
                k=~k;
                return Vector2.Lerp(path[k-1],path[k],(d-along[k-1])/(along[k]-along[k-1]));
            }
            for (int i=0;i<path.Count;i++)
            {
                // Reflect the last part of the stroke so a new, short leg
                // rotates the tip gradually instead of kicking it sideways.
                float a=along[i]-reach, b=along[i]+reach;
                var before=a<0 ? 2*path[0]-At(-a) : At(a);
                var after=b>length ? 2*path[^1]-At(2*length-b) : At(b);
                var incoming=(path[i]-before).normalized;
                var outgoing=(after-path[i]).normalized;
                var bisector=(incoming+outgoing).normalized;
                if (bisector==Vector2.zero) bisector=incoming;
                // Cap the mitre at the reach of a right-angle turn.
                float scale=half/Mathf.Max(.7071f,Vector2.Dot(bisector,incoming));
                var edge=Vector2.Perpendicular(bisector)*scale;
                // On hairpins even the outer ink edge must advance with the stroke.
                if (i>0) edge=Vector2.MoveTowards(edges[^1],edge,.8f*(along[i]-along[i-1]));
                edges.Add(edge);
            }
        }

        // Sample along both banks. Save the whole strip, including interior
        // grid points, so a held cursor or a change of verdict needs no resurvey.
        void Strip(Vector2 a,Vector2 b,Vector2 start,Vector2 end,float left,float right,Color tint,bool trench,int across=1)
        {
            var p=a+start*left;
            var q=a+start*right;
            var r=b+end*left;
            var s=b+end*right;
            var shape=(p,q,r,s,across,field.Cuts.Count,trench);
            int offset=vertexCount;
            var saved=stripCount<previousStrips ? strips[stripCount] : default;
            if (stripCount<previousStrips && saved.shape.Equals(shape) &&
                (previousHoles==holes || !NewCraterNear((a+b)*.5f,Vector2.Distance(a,b)*.5f+
                    2*Mathf.Max(start.magnitude,end.magnitude)*Mathf.Max(Mathf.Abs(left),Mathf.Abs(right)),previousHoles)))
            {
                Replay(saved.start,saved.end,tint);
                if (saved.start==offset) { ++stripCount; return; }
            }
            else
            {
                int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max((r-p).magnitude,(s-q).magnitude)/.6f));
                for (int j=0;j<across;j++)
                {
                    float u=j/(float)across, v=(j+1f)/across;
                    var x=Vector2.Lerp(p,q,u);
                    var y=Vector2.Lerp(p,q,v);
                    var fromLeft=trench ? default : Drape(x);
                    var fromRight=trench ? default : Drape(y);
                    for (int i=1;i<=steps;i++)
                    {
                        var l=Vector2.Lerp(p,r,i/(float)steps);
                        var h=Vector2.Lerp(q,s,i/(float)steps);
                        var nx=Vector2.Lerp(l,h,u);
                        var ny=Vector2.Lerp(l,h,v);
                        if (trench)
                        {
                            SurfaceBand(x,y,nx,ny,tint,false);
                            x=nx;
                            y=ny;
                        }
                        else
                        {
                            var toLeft=Drape(nx);
                            var toRight=Drape(ny);
                            Quad(fromLeft,fromRight,toRight,toLeft,tint);
                            fromLeft=toLeft;
                            fromRight=toRight;
                        }
                    }
                }
            }
            if (stripCount==strips.Count) strips.Add(default);
            strips[stripCount++]=(shape,offset,vertexCount);
        }

        Color PreviewColor(int leg) => play.View.LegValid(leg,play.Invalid==null) ? clear : risk;

        // Clip the original banks at the actual excavation. Recomputing a mitre
        // from the shortening leg makes the next bend twitch as the cut arrives.
        void Ribbon(List<Vector2> path,Blueprint plan,Color color,Assignment job=null)
        {
            bool preview=job==null;
            bool inspected=preview && path==play.PreviewRoute;
            bool trench=plan.Type==Works.Trench;
            float finished=preview ? 0 : trench ? job.Dug : job.VisibleMetres;
            float advancing=trench && !preview && !job.Stalled ? job.Metres-finished : 0;
            float half=plan.Radius;
            bool distant=half<pixel*4;
            float rail=Mathf.Clamp(pen*1.45f,.16f,half*.42f)/half;
            bool banksReady=false;
            for (int i=1;i<path.Count;i++)
            {
                var a=path[i-1];
                var b=path[i];
                float length=Vector2.Distance(a,b);
                if (finished>=length) { finished-=length; continue; }
                float left=length-finished;
                float clip=finished/length;
                a=Vector2.Lerp(a,b,clip);
                finished=0;
                var tint=inspected ? PreviewColor(i) : color;
                if (distant)
                {
                    // A gap narrower than the keylines shimmers at map scale.
                    Trace(a,b,tint,pen,floor:!trench);
                    continue;
                }
                // The capped mitre and its outer ink rail fit within two half-widths.
                if (Outside(a,b,2*half))
                {
                    advancing-=left;
                    continue;
                }
                if (!banksReady)
                {
                    Banks(path,half,distances,banks);
                    banksReady=true;
                }
                var edge=banks[i];
                var start=Vector2.Lerp(banks[i-1],edge,clip);
                if (preview)
                {
                    var wash=tint;
                    wash.a=trench ? .58f : .32f;
                    Strip(a,b,start,edge,-1,1,wash,trench,4);
                }
                // Keep the same two rails right up to the excavated metre.
                // The pale lead advances with work between cuts.
                if (advancing>0)
                {
                    float t=Mathf.Min(1,advancing/left);
                    var front=Vector2.Lerp(a,b,t);
                    var side=Vector2.Lerp(start,edge,t);
                    Rails(a,front,start,side,highlight);
                    advancing-=left;
                    if (t>=1) continue;
                    a=front;
                    start=side;
                }
                Rails(a,b,start,edge,tint);
            }
            if (inspected && !distant)
            {
                int previousLeg=-1;
                foreach (var (leg,point) in play.View.LineObstructions)
                {
                    // Adjacent legs sample the shared vertex twice. Mark each entry into blocked ground once.
                    if (leg!=previousLeg+1 || point!=path[leg-1]) Blocked(point);
                    previousLeg=leg;
                }
            }

            void Rails(Vector2 a,Vector2 b,Vector2 start,Vector2 edge,Color tint)
            {
                for (int side=-1;side<=1;side+=2)
                {
                    Strip(a,b,start,edge,side*(1-rail*1.5f),side*(1+rail*.42f),ink,trench);
                    Strip(a,b,start,edge,side*(1-rail),side,tint,trench);
                }
            }
        }

        void TrenchPreview(Color color)
        {
            foreach (var hub in field.TrenchHubs)
                if (hub.Side==play.Game.Own.Side && hub.Active) Sockets(hub,ivory);
            foreach (var job in play.Game.WorksInProgress)
                if (!job.Line && job.Building==null && job.Plan.Placeable)
                    Sockets(new TrenchHub(job.Plan,job.Start,job.Yaw,job.Side),amber);
            if (play.PreviewLength>0)
            {
                Ribbon(play.PreviewRoute,play.Plan,color);
                if (play.From.Attached)
                {
                    if (!play.To.Attached || play.From.Point!=play.To.Point) Landing(play.From,PreviewColor(1));
                }
                else Ring(play.From.Point,Mathf.Max(.6f,stroke*4),stroke*2,amber);
                color=PreviewColor(play.PreviewRoute.Count-1);
            }
            var tip=play.PreviewRoute==null ? play.From : play.To;
            if (!tip.Attached) Ring(tip.Point,Mathf.Max(.65f,stroke*4),stroke*1.8f,color);
            else
            {
                // One target at the actual join. A short lead shows what
                // snapped, without a second target at the raw mouse position.
                if (!play.DiggingIn && (play.WorldMouse-tip.Point).sqrMagnitude>1)
                    Dashes(play.WorldMouse,tip.Point,stroke*1.5f,color);
                Landing(tip,color);
            }
        }

        void Landing(TrenchEnd end,Color color)
        {
            if (!end.Attached) return;
            if (end.Point!=end.Sill) Trace(end.Point,end.Sill,color,pen*1.45f);
            float limit=FloorLimit(end.Point);
            if (play.From.Attached && play.To.Attached && play.From.Point!=play.To.Point)
                limit=Mathf.Min(limit,Vector2.Distance(play.From.Point,play.To.Point)*.48f);
            Ring(end.Point,Mathf.Max(.72f,pen*3.5f),pen,color,end.Planned ? 4 : 0,limit);
        }

        void Sockets(TrenchHub hub,Color color)
        {
            if ((hub.Center-play.WorldMouse).sqrMagnitude>22*22) return;
            for (int i=0;i<hub.Faces;i++)
            {
                var p=hub.Port(i);
                if (play.From.Attached && p==play.From.Point || play.To.Attached && p==play.To.Point ||
                    !play.Game.PortOpen(hub,i)) continue;
                Line(hub.Sill(i),p,stroke,color);
                Ring(p,Mathf.Max(.44f,stroke*3),stroke,color,limit:FloorLimit(p));
            }
        }

        // The footprint traced on the ground, a little outside the walls.
        void Outline(Structure b, Color color,Assignment job=null)
        {
            Vector2 Corner(int i)
            {
                var p=b.Corner(i);
                return p+(p-b.Center).normalized*.45f;
            }
            var first=Corner(0);
            float remaining=job==null ? -1 : 2*job.Progress*(Vector2.Distance(first,Corner(1))+Vector2.Distance(first,Corner(3)));
            var last=first;
            for (int i=1;i<=4;++i)
            {
                var next=i==4 ? first : Corner(i);
                WorkEdge(last,next,color,ref remaining);
                last=next;
            }
        }

        Group HoverOrder => play.Dragging ? null : play.Hovered;
        internal static bool HasRoute(Group g) => (g.Pending || g.EnRoute) && g.Course.Count>0;

        void DrawOrder(Group g,bool hovered=false)
        {
            if (!play.Display.CanMark(g)) return;
            bool focus=play.First==g && play.SelectedPerson>=0;
            var color=focus ? amber : hovered ? highlight : ivory;
            float width=stroke*(focus ? 1.5f : hovered ? 1.25f : 1);
            for (int i = 0; i < g.Reports.Length; ++i)
            {
                if (focus && i!=play.SelectedPerson) continue;
                if (!g.Reports[i].OnField) continue;
                Ring(play.View.Member(g,i).Ground(),FieldView.Radius(g),width,color,5);
            }
            if (!HasRoute(g)) return;
            var tone = g.Pending ? amber : ivory;
            var end=Course(g,play.View.Anchor(g).Ground(),stroke*.95f,tone);
            Ring(end,Mathf.Max(1.1f,stroke*6),stroke,tone,5);
        }

        // Marks run before HUD tracking. Index the current selection only for active assignments.
        readonly HashSet<Group> routeSelection=new();
        bool SelectedRoute(Group g)
        {
            if (play.Selection.Count<=1) return play.First==g;
            if (routeSelection.Count==0)
                foreach (var unit in play.Selection) routeSelection.Add(unit);
            return routeSelection.Contains(g);
        }

        void AssignmentCourse(Group g,Color tint)
        {
            if (!g.ActiveOrder) return;
            if (play.Display.CanMark(g) && HasRoute(g))
            {
                // DrawOrder handles focus. Recent dispatches also get a HUD line at wide zoom.
                if (g==HoverOrder || SelectedRoute(g)) return;
                if (play.Display.ShowWideOrder(g)) fade=1-play.Rig.Wideness;
            }
            if (fade>.01f) Course(g,g.Position,stroke*2,tint);
            fade=1;
        }

        // A group reports the next waypoint first. Construction paths and
        // automatic freight roads already include their starting position.
        Vector2 Course(Group g,Vector2 from,float width,Color color)
        {
            foreach (var next in g.Course)
            {
                Dashes(from,next,width,color);
                from=next;
            }
            return from;
        }

        void SupplyGround()
        {
            var game=play.Game;
            var sites=game.Sites;
            for (int i=0;i<sites.Count;i++)
            {
                if (!game.CanSupplyTo(i)) continue;
                var site=sites[i];
                int stores=game.ReportedStores(site);
                bool inactive=site.Priority==Urgency.Paused || stores<0;
                var color=inactive?quiet:
                    site.Run?.State==Freight.Blocked || Siltline.Site.LowSupply(stores,site.Goal)?risk:sage;
                Ring(site.Position,site.Plan.Radius+1,stroke*2,color,inactive?3:0);
                if (stores>0 && Skirmish.ServiceOpen(site))
                {
                    Ring(site.Position,game.Own.ResupplyReach,stroke,ivory,3);
                    Ring(site.Position,Skirmish.InfantryReach,stroke,sage);
                }
                if (site.Parent is { Lost:false }) Dashes(site.Parent.Position,site.Position,stroke*1.8f,color);
                if (site.Run is { Idle:false } run)
                {
                    CourseLines(run.Road,color);
                    if (run.Bay is Vector2 pad) Ring(pad,2,stroke*2,color);
                }
            }
            foreach (var g in game.OwnDesk.Units)
            {
                if (g.Role!=Role.Hauler) continue;
                if (game.SupplyFor(g) is not SupplyLine line)
                {
                    if (!g.ActiveOrder && game.CanHaul(g) && g.ReportedReserve>0)
                        Ring(g.Position,game.Own.TruckReach,stroke,ivory,3);
                    continue;
                }
                var tint=line.Destination?.Priority==Urgency.Paused?quiet:amber;
                Dashes(line.Source.Position,line.Target?.Position??line.Destination.Position,stroke*3,tint);
                if (line.Bay is Vector2 bay) Ring(bay,2,stroke*2,tint);
                AssignmentCourse(g,tint);
            }
        }

        public void Render()
        {
            previousCount=vertexCount;
            previousFan=fan;
            fan=default;
            previousFootprint=footprint;
            footprint=default;
            previousRings=ringCount;
            // All rings share the frame's stamp, including rings replayed without a mesh upload.
            previousCuts=ringCuts;
            ringCuts=field.Cuts.Count;
            previousLines=lineCount;
            previousStrips=stripCount;
            previousHoles=holes;
            holes=field.ViewedCraters?.Holes.Count ?? 0;
            excavated=ringCuts!=0 || holes!=0;
            // Only the viewer's survey can move marks. A different survey has no shared prefix.
            bool reset=survey!=field.ViewedCraters || holes<previousHoles || bridgeRevision!=field.BridgeRevision;
            if (reset)
            {
                bridgeRevision=field.BridgeRevision;
                survey=field.ViewedCraters;
                previousHoles=gunHoles=holes;
                gunPlot=default;
                previousStrips=0;
            }
            if (reset || treadRevision!=play.View.Trenches.TreadRevision)
            {
                treadRevision=play.View.Trenches.TreadRevision;
                previousLines=previousRings=0;
                previousFan=previousFootprint=default;
            }
            ringCount=lineCount=stripCount=vertexCount=0;
            writing=recolored=false;
            play.Display.GroundControl();
            if (play.Minimal || play.InAir) { Clear(); return; }
            // The expanded map reads off-screen orders and the supply drawer reads truck courses.
            var units=play.Game.OwnDesk.Units;
            foreach (var g in units) play.Game.UpdateCourse(g);
            if (play.Display.SupplyOpen || play.Rig.Covered) { Clear(); return; }
            stroke = Mathf.Clamp(play.Rig.Span*.0023f,.022f,.27f);
            var lens=play.Rig.Lens;
            pixel=play.Rig.Span/Mathf.Max(1,lens.pixelHeight);
            // The orthographic field has no roll. Only cull sideways, with room for late camera shake.
            fieldRight=play.Rig.Right;
            var fieldNorth=Vector2.Perpendicular(fieldRight);
            sideLimit=play.AtTitle ? float.PositiveInfinity : play.Rig.Span*(lens.aspect*.5f+.02f)+2*pixel;
            // A ground-space pixel along the view direction is foreshortened by the camera pitch.
            groundPixel=pixel/Mathf.Max(.5f,Mathf.Abs(lens.transform.forward.y));
            pen=Mathf.Max(.095f,Mathf.Max(stroke*1.65f,pixel*1.8f));
            routeSelection.Clear();
            foreach (var lane in play.Game.Passages)
            {
                if (lane.side!=play.Game.Viewer) continue;
                var edge=Vector2.Perpendicular(lane.along)*(lane.mode==Travel.Foot ? .8f : 1.7f);
                var span=lane.along*3;
                Line(lane.at+edge-span,lane.at+edge+span,pen,clear,3);
                Line(lane.at-edge-span,lane.at-edge+span,pen,clear,3);
            }
            foreach (var work in play.Game.Engineering)
            {
                if (work.Unit.Side!=play.Game.Viewer) continue;
                float remaining=work.Progress*6;
                var at=work.At-fieldNorth*3;
                WorkEdge(at-fieldRight*3,at+fieldRight*3,work.Unit.Pending ? amber : clear,ref remaining);
                Ring(work.At,2.4f,pen,planned,4);
            }
            if (play.Display.FieldLayer==MapLayer.Supply) SupplyGround();
            // Ground routes fade out as the HUD's screen routes fade in.
            fade = 1-play.Rig.Wideness;
            if (fade>.01f)
            {
                var hovered=HoverOrder;
                foreach (var g in play.Selection)
                {
                    if (g==hovered) hovered=null;
                    DrawOrder(g);
                }
                Debug.Assert(routeSelection.Count==0 || HoverOrder==null || routeSelection.Contains(HoverOrder)==(hovered==null));
                if (hovered!=null) DrawOrder(hovered,hovered:true);
            }
            fade = 1;
            // Enemies in sight of our people, ringed in coral once the view is wide
            // enough that a figure in the grass is a few pixels tall.
            float wide = Mathf.InverseLerp(18,32,play.Rig.Span);
            if (wide > 0)
            {
                play.View.ShownContacts(contacts);
                float radius=Mathf.Max(.6f,play.Rig.Span*.012f);
                foreach (var (at,alpha) in contacts)
                    Ring(at.Ground(),radius,stroke*1.2f,
                        new Color(opposing.r,opposing.g,opposing.b,.9f*alpha*wide));
            }
            // Draw each footprint once. A placement preview takes precedence over work and open roofs.
            bool preview=!play.OverHud && (play.Mode is Tool.Build or Tool.Rally) && !play.Modal;
            var conversion=preview ? play.Conversion : null;
            foreach (int id in play.OpenRoofs)
            {
                var b=field.Structures[id];
                if (!b.Collapsed && b!=conversion && play.HouseWork(b)==null)
                    Outline(b,play.HoveredStructure==b ? highlight : ivory);
            }
            foreach (var job in play.Game.WorksInProgress)
            {
                var tint=job.Contested ? risk : job.Stalled ? amber : play.HoveredWork==job ? highlight :
                    job.Helpers>0 && job.Sappers==null ? clear : planned;
                if (job.Building!=null)
                {
                    if (job.Building!=conversion) Outline(job.Building,tint,job);
                }
                else if (!job.Line) Site(job.Start,tint,job.Plan,job.Yaw,job);
                else Ribbon(job.Path,job.Plan,tint,job);
                if (job.Stalled)
                {
                    var at=job.Line ? job.Focus : (job.Building?.Center ?? job.Start)-fieldNorth*((job.Building?.Radius ?? job.Plan.Radius)+1);
                    float r=Mathf.Max(.6f,pen*3);
                    for (int s=-1;s<=1;s+=2)
                    {
                        var x=at+fieldRight*(s*r*.48f);
                        Trace(x-fieldNorth*r,x+fieldNorth*r,tint,r*.45f);
                    }
                }
            }
            if (play.Mode==Tool.Select && play.House is { HasFixedGun:true, Collapsed:false } gun &&
                gun.BuiltBy==play.Game.Viewer && !play.Modal)
            {
                var plan=Blueprint.Of(play.PreviewUpgrade || gun.Model=="Bunker" ? Works.Bunker : Works.MGNest);
                if (play.PreviewUpgrade) Site(gun.Center,clear,plan,gun.Yaw);
                GunPreview(plan,gun.Center,gun.Yaw,gun);
            }
            if (play.Mode==Tool.Select)
                foreach (var site in play.Game.Sites)
                {
                    if (site.Type!=Works.Clinic || site.Lost) continue;
                    bool focus=play.Display.Clinic==site;
                    if (!focus && (play.Rig.Span>=95 || site.Capture>0)) continue;
                    Ring(site.Position,play.Game.Own.CareReach(site),stroke*(focus?2.8f:1.4f),
                        site.Capture>0?risk:focus?sage:ivory,focus?0:5);
                    if (focus && play.Game.Medbay(site).Team is Group team && team.ReportedAt>=0 && team.LostAt<0)
                    {
                        Ring(team.Position,1.6f,stroke*2,sage);
                        AssignmentCourse(team,sage);
                    }
                }
            if (play.Pulse > 0) Ring(play.Marker, 2.95f-play.Pulse*2.81f, stroke*2, amber, 10);
            if (play.Mode==Tool.AirStation && !play.Modal)
            {
                for (int i=0;i<play.Game.Armies.Count;i++)
                {
                    var army=play.Game.Armies[i];
                    if (play.Game.Relative(army.Side)>=0) continue;
                    var home=army.Sites[0];
                    if (play.View.ShowsSite(home))
                        Ring(home.Position,Skirmish.YardProtection(home),stroke*3,risk);
                }
                if (!play.OverHud)
                {
                    var point=play.WorldMouse;
                    bool valid=play.Invalid==null;
                    Ring(point,Mathf.Max(1,stroke*7),stroke*2,valid ? amber : risk);
                    if (valid) Ring(point,Sortie.Radius,stroke*2,ivory,4);
                }
            }
            if (preview)
            {
                Vector2 p = play.WorldMouse;
                Color c = play.Invalid == null ? clear : risk;
                if (play.Mode == Tool.Build && conversion == null) Ground();
                if (conversion!=null)
                {
                    if (play.Plan.Type==Works.Bunker)
                    {
                        Site(conversion.Center,c,play.Plan,conversion.Yaw);
                        GunPreview(play.Plan,conversion.Center,conversion.Yaw,conversion);
                    }
                    else
                    {
                        ServicePreview(play.Plan,conversion.Center,conversion.Yaw);
                        Outline(conversion,c);
                    }
                }
                else if (play.Mode==Tool.Build && play.Construction==Works.Trench) TrenchPreview(c);
                else if (play.Mode == Tool.Build && play.Plan.Line)
                {
                    if (play.PreviewRoute!=null) Ribbon(play.PreviewRoute,play.Plan,c);
                    Ring(play.BuildPoint,.65f,stroke*1.8f,play.PreviewLength>0 ? PreviewColor(play.PreviewRoute.Count-1) : c);
                }
                else if (play.Mode == Tool.Rally) Ring(p, 1.8f, stroke, amber);
                else
                {
                    Site(play.BuildPoint,c,play.Plan,play.BuildYaw);
                    if (play.Invalid!=null) Blocked(play.BuildPoint);
                    if (play.AccessLength>0)
                    {
                        Ribbon(play.AccessRoute,Blueprint.Of(Works.Trench),c);
                        Landing(play.To,c);
                    }
                    if (play.Plan.Type is Works.MGNest or Works.Bunker && play.From.Attached)
                    {
                        foreach (var hub in field.TrenchHubs)
                            if (hub.Side==play.Game.Own.Side && hub.Active && hub.Plan.Type is Works.Outpost or Works.ForwardBase)
                                for (int i=0;i<hub.Faces;i++)
                                    if (hub.Port(i)==play.From.Point) Trace(hub.Sill(i),play.From.Point,c,pen*1.45f);
                    }
                    Landing(play.From,c);
                    if (play.Fitted && !play.Dragging) Ring(p,.36f,stroke,amber);
                }
            }
            if (vertexCount==0) { Clear(); return; }
            bool rebuild=previousCount!=vertexCount;
            if (writing) (points,previous)=(previous,points);
            Debug.Assert(vertexCount%4==0 && vertexCount<=previous.Length && vertexCount<=colors.Length);
            // Retire the index suffix before shrinking the vertex stream. Only empty frames clear the mesh.
            if (vertexCount<previousCount) mesh.SetTriangles(indices,0,vertexCount/4*6,0,false);
            const MeshUpdateFlags keep=MeshUpdateFlags.DontRecalculateBounds;
            if (writing || rebuild) mesh.SetVertices(previous,0,vertexCount,keep);
            if (recolored || rebuild) mesh.SetColors(colors,0,vertexCount,keep);
            // Every mark uses the same quad indices even as its points move.
            if (vertexCount>previousCount)
            {
                int count=vertexCount/4*6;
                if (indices.Capacity<count) indices.Capacity=Mathf.NextPowerOfTwo(count);
                for (int n=indices.Count/6*4;n<vertexCount;n+=4)
                {
                    indices.Add(n); indices.Add(n+1); indices.Add(n+2);
                    indices.Add(n); indices.Add(n+2); indices.Add(n+3);
                }
                mesh.SetTriangles(indices,0,count,0,false);
            }
            if (rebuild) Debug.Assert(mesh.vertexCount==vertexCount && mesh.GetIndexCount(0)==vertexCount/4*6);
            // After a resize, implicit bounds can still point to the previous plot.
            if (writing || rebuild) mesh.RecalculateBounds();
        }

        void Clear()
        {
            if (previousCount!=0) mesh.Clear();
        }

        public void Dispose()
        {
            Object.Destroy(material);
            Object.Destroy(mesh);
        }
    }
}
