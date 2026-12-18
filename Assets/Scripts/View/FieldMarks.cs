using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // Draw orders from the headquarters record, never from a hidden agent's path.
    public sealed class FieldMarks
    {
        readonly FieldGame play;
        readonly Battlefield field;
        List<Vector3> points=new(6000), previous=new(6000);
        readonly List<Color> colors = new List<Color>(6000);
        readonly List<int> indices = new List<int>(9000);
        readonly List<((Vector2,float,float,int,int) shape,int start,int end)> rings=new(64);
        readonly List<((Vector2,Vector2,float,int,int,bool) shape,int start)> lines=new(64);
        readonly List<((Vector2,Vector2,Vector2,Vector2,int,int,bool) shape,int start,int end)> strips=new(128);
        readonly List<float> distances=new(128);
        readonly List<Vector2> banks=new(128);
        (int start,int end) footprint, previousFootprint;
        (Blueprint,Vector2,float,int) sampledPlot;
        Vector3[] corners=new Vector3[128];
        int ringCount, previousRings, ringCuts, previousCuts;
        int lineCount, previousLines;
        int stripCount, previousStrips;
        int retained;
        bool recolored;
        int VertexCount => retained+points.Count;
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
        float stroke, pixel, pen, fade = 1;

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
        void BeginWriting()
        {
            for (int i=0;i<retained;i++) points.Add(previous[i]);
            colors.RemoveRange(retained,colors.Count-retained);
            retained=0;
        }

        // One dark edge against salt, one light edge against soil.
        static Color Edge(Color tint,bool fill)
        {
            var edge=fill ? tint : ink;
            edge.a=tint.a;
            return edge;
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, bool fill=false)
        {
            if (points.Count==0) BeginWriting();
            color.a *= fade;
            var edge=Edge(color,fill);
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            colors.Add(edge); colors.Add(color); colors.Add(color); colors.Add(edge);
        }

        // Match the triangles the camera sees, including the half-metre cut grid.
        Vector3 Drape(Vector2 point)
        {
            float y=field.NearExcavation(point,1) ? field.DugHeight(point)+field.BoardLift(point) : field.RootHeight(point);
            return point.World(y+.065f);
        }

        void Band(Vector2 a, Vector2 b, float width, Color color, bool fill=false, bool ring=false)
        {
            Vector2 edge = Vector2.Perpendicular(b-a).normalized * (width*.5f);
            Vector3 Lift(Vector2 point)
            {
                if (fill) return Drape(point);
                float height=field.Elevation(point)+.112f;
                // The cut brush can fall below the inner bank triangles. Keep the existing lift over the crest.
                if (ring && field.CutWeight(point)>0) height=Mathf.Max(height,Drape(point).y);
                return point.World(height);
            }
            Quad(Lift(a-edge), Lift(a+edge), Lift(b+edge), Lift(b-edge), color, fill);
        }

        // Like FieldView.Sample, reuse terrain only at identical points
        // between excavations. Colour and contact fade are always current.
        void Replay(int start,int end,Color color,bool fill=false)
        {
            var tint=color;
            tint.a*=fade;
            if (points.Count==0 && start==retained && end>start)
            {
                // A fade or a new verdict can change only the tint of a stationary mark.
                if (!colors[start+1].Equals(tint))
                {
                    var edge=Edge(tint,fill);
                    for (int i=start;i<end;i+=4)
                    {
                        colors[i]=colors[i+3]=edge;
                        colors[i+1]=colors[i+2]=tint;
                    }
                    Debug.Assert(colors[end-1].Equals(edge) && colors[end-2].Equals(tint));
                    recolored=true;
                }
                retained=end;
                return;
            }
            for (int i=start;i<end;i+=4)
                Quad(previous[i],previous[i+1],previous[i+2],previous[i+3],color,fill);
        }

        void Dashes(Vector2 a, Vector2 b, float width, Color color)
        {
            int n=Mathf.CeilToInt((b-a).magnitude / Mathf.Max(.95f, play.Rig.Span*.042f));
            if (n>0) Line(a,b,width,color,n);
        }

        void Line(Vector2 a,Vector2 b,float width,Color color,int dashes=0,bool fill=false)
        {
            // A solid edge and a single short dash have different endpoints.
            var shape=(a,b,width,dashes,field.Cuts.Count,fill);
            int vertices=4*Mathf.Max(1,dashes);
            int start=VertexCount;
            if (lineCount<previousLines && lines[lineCount].shape.Equals(shape))
            {
                int first=lines[lineCount].start;
                Replay(first,first+vertices,color,fill);
            }
            else if (dashes==0) Band(a,b,width,color,fill);
            else
            {
                var d=b-a;
                for (int i=0;i<dashes;i++)
                    Band(a+d*(i/(float)dashes),a+d*((i+.63f)/dashes),width,color,fill);
            }
            Debug.Assert(VertexCount-start==vertices);
            if (lineCount==lines.Count) lines.Add(default);
            lines[lineCount++]=(shape,start);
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
            // Band samples both sides of each chord. Include the outer edge and the terrain interpolation halo.
            float reach=radius+width*.5f+Landscape.CutReach;
            for (int i=cuts;i<count;i++)
            {
                var (a,b)=field.Cuts[i];
                if ((center-Battlefield.NearestOnLine(center,a,b)).sqrMagnitude<=reach*reach) return false;
            }
            return true;
        }

        void Ring(Vector2 center, float radius, float width, Color color, int gap = 0)
        {
            var directions=radius > 12 ? wideRing : play.Rig.Span < 18 ? nearRing : farRing;
            var shape=(center,radius,width,gap,directions.Length);
            int start=VertexCount;
            if (ringCount<previousRings && rings[ringCount].shape.Equals(shape) &&
                RingGroundUnchanged(field,previousCuts,center,radius,width))
            {
                var saved=rings[ringCount];
                Replay(saved.start,saved.end,color);
            }
            else
            {
                Vector2 last = center + directions[0]*radius;
                for (int i = 1; i < directions.Length; ++i)
                {
                    Vector2 next = center + directions[i]*radius;
                    if (gap == 0 || i % gap != 0) Band(last, next, width, color, ring:true);
                    last = next;
                }
            }
            if (ringCount==rings.Count) rings.Add(default);
            rings[ringCount++]=(shape,start,VertexCount);
        }

        // A solid keyline stays readable across both the salt and dark courtyards.
        void Trace(Vector2 a,Vector2 b,Color color,float width)
        {
            int steps=Mathf.CeilToInt((b-a).magnitude/.7f);
            var last=a;
            for (int i=1;i<=steps;i++)
            {
                var p=Vector2.Lerp(a,b,i/(float)steps);
                Line(last,p,width*1.85f,ink,fill:true);
                Line(last,p,width,color,fill:true);
                last=p;
            }
        }

        void Site(Vector2 at,Color color,Blueprint plan,float yaw)
        {
            Vector2 Local(float x,float z) => Footprint.ToWorld(new Vector2(x,z),at,yaw);
            float x=plan.Width*.5f, z=plan.Depth*.5f;
            if (plan.Type==Works.Outpost)
            {
                z=Skirmish.PostRadius;
                for (int i=0;i<Skirmish.PostRingSides;i++)
                    Trace(Skirmish.PostRingPoint(at,yaw,i),Skirmish.PostRingPoint(at,yaw,i+1),color,pen);
            }
            else
            {
                Trace(Local(-x,-z),Local(x,-z),color,pen);
                Trace(Local(x,-z),Local(x,z),color,pen);
                Trace(Local(x,z),Local(-x,z),color,pen);
                Trace(Local(-x,z),Local(-x,-z),color,pen);
            }
            float front=plan.Garrison ? 1 : -1;
            float reach=Mathf.Max(.92f,pen*5);
            var tip=Local(0,front*(z+reach));
            for (int side=-1;side<=1;side+=2)
                Trace(Local(side*reach*.72f,front*z),tip,color,pen*1.35f);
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
                Dashes(play.BuildPoint,plot,stroke*2,sage);
                Site(plot,clear,plan,play.BuildYaw);
                Ring(plot,.6f,stroke*2,sage);
            }
            if (plan.Type==Works.Clinic) Ring(play.BuildPoint,play.Game.Own.MedbayReach,stroke*2,ivory,6);
            var wash=play.Invalid==null ? clear : risk;
            wash.a=plan.Type==Works.Outpost ? .48f : .43f;
            var shape=(plan,play.BuildPoint,play.BuildYaw,field.Cuts.Count);
            int start=VertexCount;
            // Only the samples survive a frame where other marks took the mesh.
            bool same=sampledPlot.Equals(shape);
            if (same && previousFootprint.end>previousFootprint.start)
                Replay(previousFootprint.start,previousFootprint.end,wash,fill:true);
            else FillGround(plan,wash,!same);
            sampledPlot=shape;
            footprint=(start,VertexCount);
            Debug.Assert(VertexCount-start==4*(plan.Type==Works.Outpost ? Skirmish.PostRingSides :
                Mathf.CeilToInt(plan.Width)*Mathf.CeilToInt(plan.Depth)));
        }

        void FillGround(Blueprint plan,Color wash,bool sample)
        {
            // The ring is a strip one quad wide, with its first row repeated at the seam.
            bool post=plan.Type==Works.Outpost;
            int nx=post ? 1 : Mathf.CeilToInt(plan.Width);
            int nz=post ? Skirmish.PostRingSides : Mathf.CeilToInt(plan.Depth);
            if (nx==0 || nz==0) return;
            int stride=nx+1, count=stride*(nz+1);
            if (corners.Length<count) corners=new Vector3[count];
            if (sample && post)
            {
                float half=Blueprint.Of(Works.Trench).Width/3;
                for (int i=0;i<nz;i++)
                {
                    var p=Skirmish.PostRingPoint(play.BuildPoint,play.BuildYaw,i);
                    var edge=(p-play.BuildPoint).normalized*half;
                    corners[2*i]=Drape(p-edge);
                    corners[2*i+1]=Drape(p+edge);
                }
                corners[count-2]=corners[0];
                corners[count-1]=corners[1];
            }
            else if (sample)
            {
                for (int z=0;z<=nz;z++)
                for (int x=0;x<=nx;x++)
                    corners[z*stride+x]=Drape(Footprint.ToWorld(new Vector2(
                        (x/(float)nx-.5f)*plan.Width,(z/(float)nz-.5f)*plan.Depth),play.BuildPoint,play.BuildYaw));
            }
            Debug.Assert(sample || corners[0].Equals(Drape(corners[0].Ground())) &&
                corners[count-1].Equals(Drape(corners[count-1].Ground())));
            for (int z=0;z<nz;z++)
            for (int x=0;x<nx;x++)
            {
                int i=z*stride+x;
                Quad(corners[i],corners[i+1],corners[i+stride+1],corners[i+stride],wash,fill:true);
            }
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
            int offset=VertexCount;
            if (stripCount<previousStrips && strips[stripCount].shape.Equals(shape))
            {
                var saved=strips[stripCount];
                Replay(saved.start,saved.end,tint,fill:true);
            }
            else
            {
                // Each rail meets the old bank at a different point on an oblique join.
                const float bank=1.09f; // Battlefield.Sheltered cut threshold
                float Cut(Vector3 x,Vector3 y) => trench ? Mathf.Max(field.CutWeight(x.Ground()),field.CutWeight(y.Ground())) : 0;
                int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max((r-p).magnitude,(s-q).magnitude)/.6f));
                for (int j=0;j<across;j++)
                {
                    float u=j/(float)across, v=(j+1f)/across;
                    var x=Drape(Vector2.Lerp(p,q,u));
                    var y=Drape(Vector2.Lerp(p,q,v));
                    float cut=Cut(x,y);
                    for (int i=1;i<=steps;i++)
                    {
                        var l=Vector2.Lerp(p,r,i/(float)steps);
                        var h=Vector2.Lerp(q,s,i/(float)steps);
                        var nx=Drape(Vector2.Lerp(l,h,u));
                        var ny=Drape(Vector2.Lerp(l,h,v));
                        float next=Cut(nx,ny);
                        if (cut<=bank && next<=bank) Quad(x,y,ny,nx,tint,fill:true);
                        else if (cut<=bank || next<=bank)
                        {
                            float t=Mathf.InverseLerp(cut,next,bank);
                            var cx=Drape(Vector2.Lerp(x.Ground(),nx.Ground(),t));
                            var cy=Drape(Vector2.Lerp(y.Ground(),ny.Ground(),t));
                            if (cut<=bank) Quad(x,y,cy,cx,tint,fill:true);
                            else Quad(cx,cy,ny,nx,tint,fill:true);
                        }
                        cut=next;
                        x=nx;
                        y=ny;
                    }
                }
            }
            if (stripCount==strips.Count) strips.Add(default);
            strips[stripCount++]=(shape,offset,VertexCount);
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
            if (!distant) Banks(path,half,distances,banks);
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
                    Trace(a,b,tint,pen);
                    continue;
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
                if (play.From.Attached) Landing(play.From,PreviewColor(1));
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
            float radius=Mathf.Max(.72f,pen*3.5f);
            for (int i=1;i<farRing.Length;i++)
                if (!end.Planned || i%4!=0)
                    Trace(end.Point+farRing[i-1]*radius,end.Point+farRing[i]*radius,color,pen);
            if (end.Point!=end.Sill) Trace(end.Point,end.Sill,color,pen*1.45f);
        }

        void Sockets(TrenchHub hub,Color color)
        {
            if ((hub.Center-play.WorldMouse).sqrMagnitude>22*22) return;
            for (int i=0;i<4;i++)
            {
                var p=hub.Port(i);
                if (play.From.Attached && p==play.From.Point || play.To.Attached && p==play.To.Point ||
                    !play.Game.PortOpen(hub,i)) continue;
                Ring(p,Mathf.Max(.44f,stroke*3),stroke,color);
                Line(hub.Sill(i),p,stroke,color);
            }
        }

        // The footprint traced on the ground, a little outside the walls.
        void Outline(Structure b, Color color)
        {
            Vector2 Corner(int i)
            {
                var p=b.Corner(i);
                return p+(p-b.Center).normalized*.45f;
            }
            var first=Corner(0);
            var last=first;
            for (int i=1;i<=4;++i)
            {
                var next=i==4 ? first : Corner(i);
                Trace(last,next,color,pen);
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
            (points,previous)=(previous,points);
            previousFootprint=footprint;
            footprint=default;
            previousRings=ringCount;
            // All rings share the frame's stamp, including rings replayed without a mesh upload.
            previousCuts=ringCuts;
            ringCuts=field.Cuts.Count;
            previousLines=lineCount;
            previousStrips=stripCount;
            ringCount=lineCount=stripCount=retained=0;
            recolored=false;
            points.Clear();
            play.Display.GroundControl();
            if (play.Minimal || play.InAir) { Clear(); return; }
            // The expanded map reads off-screen orders and the supply drawer reads truck courses.
            var units=play.Game.OwnDesk.Units;
            foreach (var g in units) play.Game.UpdateCourse(g);
            if (play.Display.SupplyOpen) { Clear(); return; }
            stroke = Mathf.Clamp(play.Rig.Span*.0023f,.022f,.27f);
            pixel=play.Rig.Span/Mathf.Max(1,play.Rig.Lens.pixelHeight);
            pen=Mathf.Max(.095f,Mathf.Max(stroke*1.65f,pixel*1.8f));
            routeSelection.Clear();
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
                foreach (var (at,alpha) in contacts)
                    Ring(at.Ground(), Mathf.Max(.6f,play.Rig.Span*.012f), stroke*1.2f,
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
                var tint=job.Contested ? risk : job.Stalled ? amber : play.HoveredWork==job ? highlight : planned;
                if (job.Building!=null)
                {
                    if (job.Building!=conversion) Outline(job.Building,tint);
                }
                else if (!job.Line) Site(job.Start,tint,job.Plan,job.Yaw);
                else Ribbon(job.Path,job.Plan,tint,job);
                if (job.Stalled)
                {
                    var at=job.Line ? job.Focus : (job.Building?.Center ?? job.Start)-play.Rig.North*((job.Building?.Radius ?? job.Plan.Radius)+1);
                    float r=Mathf.Max(.6f,pen*3);
                    for (int s=-1;s<=1;s+=2)
                    {
                        var x=at+play.Rig.Right*(s*r*.48f);
                        Trace(x-play.Rig.North*r,x+play.Rig.North*r,tint,r*.45f);
                    }
                }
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
                    if (valid) Ring(point,VehicleLibrary.DroneRadius,stroke*2,ivory,4);
                }
            }
            if (preview)
            {
                Vector2 p = play.WorldMouse;
                Color c = play.Invalid == null ? clear : risk;
                if (play.Mode == Tool.Build && conversion == null) Ground();
                if (conversion!=null) Outline(conversion,c);
                else if (play.Mode==Tool.Build && play.Construction==Works.Trench) TrenchPreview(c);
                else if (play.Mode == Tool.Build && play.Plan.Line)
                {
                    if (play.PreviewRoute!=null) Ribbon(play.PreviewRoute,play.Plan,c);
                    Ring(p,.65f,stroke*1.8f,play.PreviewLength>0 ? PreviewColor(play.PreviewRoute.Count-1) : c);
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
                    Landing(play.From,c);
                    if (play.Fitted && !play.Dragging) Ring(p,.36f,stroke,amber);
                }
            }
            if (retained>0 && retained==previous.Count)
            {
                Debug.Assert(points.Count==0 && colors.Count==retained && mesh.vertexCount==retained);
                if (recolored) mesh.SetColors(colors);
                (points,previous)=(previous,points);
                return;
            }
            if (retained>0) BeginWriting();
            Debug.Assert(points.Count==0 || colors.Count==points.Count);
            // Every mark uses the same quad indices even as its points move.
            bool rebuild=previous.Count!=points.Count;
            if (points.Count==0) { Clear(); return; }
            if (rebuild) Clear();
            mesh.SetVertices(points,0,points.Count,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetColors(colors);
            if (!rebuild) { mesh.RecalculateBounds(); return; }
            for (int n=indices.Count/6*4;n<points.Count;n+=4)
            {
                indices.Add(n); indices.Add(n+1); indices.Add(n+2);
                indices.Add(n); indices.Add(n+2); indices.Add(n+3);
            }
            mesh.SetTriangles(indices,0,points.Count/4*6,0);
        }

        void Clear()
        {
            if (previous.Count!=0) mesh.Clear();
        }

        public void Dispose()
        {
            Object.Destroy(material);
            Object.Destroy(mesh);
        }
    }
}
