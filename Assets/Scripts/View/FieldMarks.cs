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
        readonly List<((Vector2,Vector2,Vector2,Vector2,float,bool,int) shape,Vector2 edge,int start)> trenchLegs=new(64);
        (int start,int end) footprint, previousFootprint;
        (Blueprint,Vector2,float,int) sampledPlot;
        Vector3[] corners=new Vector3[128];
        int ringCount, previousRings, ringCuts, previousCuts;
        int lineCount, previousLines;
        int legCount, previousLegs;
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
        static readonly Color sage=GroundTint(new(181,203,144,255)), quiet=GroundTint(new(159,153,140,255));
        readonly List<(Vector3 at,float alpha)> contacts = new List<(Vector3,float)>(64);
        float stroke, fade = 1;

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

        // One dark edge against snow, one light edge against soil.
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

        Vector3 Lift(Vector2 point) => point.World(field.Elevation(point)+.112f);

        void Band(Vector2 a, Vector2 b, float width, Color color, bool fill=false)
        {
            Vector2 edge = Vector2.Perpendicular(b-a).normalized * (width*.5f);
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
                    if (gap == 0 || i % gap != 0) Band(last, next, width, color);
                    last = next;
                }
            }
            if (ringCount==rings.Count) rings.Add(default);
            rings[ringCount++]=(shape,start,VertexCount);
        }

        // A building's footprint turned to its yaw, with a tick on its front.
        void Site(Vector2 at, Color color, float width, float depth, float yaw)
        {
            Vector2 Corner(float x, float z) => Footprint.ToWorld(new Vector2(x*width*.5f,z*depth*.5f),at,yaw);
            var a=Corner(-1,-1);
            var b=Corner(1,-1);
            var c=Corner(1,1);
            var d=Corner(-1,1);
            Line(a,b,stroke*1.6f,color);
            Line(b,c,stroke,color);
            Line(c,d,stroke,color);
            Line(d,a,stroke,color);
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
                if (plan.Type==Works.Outpost) Ring(plot,Skirmish.PostRadius,stroke*2.4f,sage,6);
                else Site(plot,sage,plan.Width,plan.Depth,play.BuildYaw);
                Ring(plot,.6f,stroke*2,sage);
            }
            if (plan.Type==Works.Clinic) Ring(play.BuildPoint,play.Game.Own.MedbayReach,stroke*2,ivory,6);
            var wash=play.Invalid==null ? sage : risk;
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
                    corners[2*i]=Lift(p-edge);
                    corners[2*i+1]=Lift(p+edge);
                }
                corners[count-2]=corners[0];
                corners[count-1]=corners[1];
            }
            else if (sample)
            {
                for (int z=0;z<=nz;z++)
                for (int x=0;x<=nx;x++)
                    corners[z*stride+x]=Lift(Footprint.ToWorld(new Vector2(
                        (x/(float)nx-.5f)*plan.Width,(z/(float)nz-.5f)*plan.Depth),play.BuildPoint,play.BuildYaw));
            }
            Debug.Assert(sample || corners[0].Equals(Lift(corners[0].Ground())) &&
                corners[count-1].Equals(Lift(corners[count-1].Ground())));
            for (int z=0;z<nz;z++)
            for (int x=0;x<nx;x++)
            {
                int i=z*stride+x;
                Quad(corners[i],corners[i+1],corners[i+stride+1],corners[i+stride],wash,fill:true);
            }
        }

        void Path(System.Collections.Generic.List<Vector2> path, float width, Color color, bool band)
        {
            for (int i = 1; i < path.Count; ++i)
            {
                if (band) Line(path[i-1], path[i], width, new Color(color.r, color.g, color.b, .3f),fill:true);
                Dashes(path[i-1], path[i], stroke*2, color);
            }
        }

        // Share one cross-section at each bend. Limit the mitre to half
        // of either leg so neighbouring cross-sections can't overlap.
        static Vector2 Bank(Vector2 run,Vector2 next,float half)
        {
            var along=run.normalized;
            if (next==Vector2.zero) return Vector2.Perpendicular(along)*half;
            var tangent=along+next.normalized;
            var edge=Vector2.Perpendicular(tangent)*(half/Mathf.Max(1,Vector2.Dot(tangent,along)));
            float reach=Mathf.Abs(Vector2.Dot(edge,along));
            float limit=Mathf.Min(run.magnitude,next.magnitude)*.5f;
            return reach>limit ? edge*(limit/reach) : edge;
        }

        void Trench(List<Vector2> path,Color color,int? dug=null)
        {
            float half=Blueprint.Of(Works.Trench).Radius;
            float skip=dug ?? 0;
            var wash=color;
            wash.a=dug.HasValue ? .15f : .36f;
            Vector2? lastEdge=null;
            for (int i=1;i<path.Count;i++)
            {
                var a=path[i-1];
                var b=path[i];
                // Start square at the last actual cut. A partial leg has
                // less room for its next corner than the original plan.
                float length=(b-a).magnitude;
                if (length<=skip) { skip-=length; continue; }
                if (skip>0) { a=Vector2.Lerp(a,b,skip/length); skip=0; }
                var start=lastEdge ?? Vector2.Perpendicular((b-a).normalized)*half;
                var next=i+1<path.Count ? path[i+1]-b : default;
                // Either neighbouring bend can change the banks of an otherwise identical leg.
                var shape=(a,b,start,next,stroke,dug.HasValue,field.Cuts.Count);
                int offset=VertexCount;
                Vector2 edge;
                if (legCount<previousLegs && trenchLegs[legCount].shape.Equals(shape))
                {
                    var saved=trenchLegs[legCount];
                    Debug.Assert(previous[saved.start].Ground().Equals(a-start) ||
                        previous[saved.start].Ground().Equals(a+start));
                    edge=saved.edge;
                    Replay(saved.start,saved.start+4,wash,fill:true);
                    if (!dug.HasValue) Replay(saved.start+4,saved.start+12,color);
                }
                else
                {
                    edge=Bank(b-a,next,half);
                    var left=Lift(a-start);
                    var right=Lift(a+start);
                    var endLeft=Lift(b-edge);
                    var endRight=Lift(b+edge);
                    // At a hairpin, keep the diagonal inside the concave quad.
                    var cross=Vector2.Perpendicular(b-a+start+edge);
                    if (Vector2.Dot(cross,start)<0 || Vector2.Dot(cross,edge)<0)
                        Quad(right,endRight,endLeft,left,wash,fill:true);
                    else Quad(left,right,endRight,endLeft,wash,fill:true);
                    if (!dug.HasValue)
                    {
                        float inner=1-stroke*2/half;
                        Quad(left,Lift(a-start*inner),Lift(b-edge*inner),endLeft,color);
                        Quad(right,Lift(a+start*inner),Lift(b+edge*inner),endRight,color);
                    }
                }
                Debug.Assert(VertexCount-offset==(dug.HasValue ? 4 : 12));
                if (legCount==trenchLegs.Count) trenchLegs.Add(default);
                trenchLegs[legCount++]=(shape,edge,offset);
                lastEdge=edge;
                if (dug.HasValue) Dashes(a,b,stroke*2,color);
                else if (i+1<path.Count) Line(b-edge*.32f,b+edge*.32f,stroke*2,color);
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
                Trench(play.PreviewRoute,color);
                if (play.From.Attached) Landing(play.From,color);
                else Ring(play.From.Point,Mathf.Max(.6f,stroke*4),stroke*2,amber);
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
            Ring(end.Point,Mathf.Max(.72f,stroke*5),stroke*1.7f,color,end.Planned ? 4 : 0);
            if (end.Point!=end.Sill) Line(end.Point,end.Sill,Mathf.Max(.48f,stroke*3),color);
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
                Line(last,next,stroke*1.6f,color);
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
                if (stores>0) Ring(site.Position,game.Own.ResupplyReach,stroke,ivory,3);
                if (site.Parent is { Lost:false }) Dashes(site.Parent.Position,site.Position,stroke*1.8f,color);
                if (site.Run is { Idle:false } run)
                {
                    Path(run.Road,stroke*2,color,false);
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
            previousLegs=legCount;
            ringCount=lineCount=legCount=retained=0;
            recolored=false;
            points.Clear();
            play.Display.GroundControl();
            if (play.Minimal || play.InAir) { Clear(); return; }
            // The expanded map reads off-screen orders and the supply drawer reads truck courses.
            var units=play.Game.OwnDesk.Units;
            foreach (var g in units) play.Game.UpdateCourse(g);
            if (play.Display.SupplyOpen) { Clear(); return; }
            stroke = Mathf.Clamp(play.Rig.Span*.0023f,.022f,.27f);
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
                var tint=play.HoveredWork==job ? highlight : amber;
                if (job.Building!=null)
                {
                    if (job.Building!=conversion) Outline(job.Building,tint);
                }
                else if (job.Type==Works.Outpost) Ring(job.Start,Skirmish.PostRadius,stroke*1.8f,tint,6);
                else if (!job.Line) Site(job.Start,tint,job.Plan.Width,job.Plan.Depth,job.Yaw);
                else if (job.Type==Works.Trench) Trench(job.Path,tint,job.Dug);
                else Path(job.Path,job.Plan.Width,tint,false);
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
                Color c = play.Invalid == null ? sage : risk;
                if (play.Mode == Tool.Build && conversion == null) Ground();
                // Who will build it: a dashed line from that crew to the site.
                if (play.Builder != null && conversion == null && play.Builder.Id < play.View.VisibleGroups)
                    Dashes(play.View.Anchor(play.Builder).Ground(),play.PreviewRoute?[0] ?? play.BuildPoint,stroke*1.2f,amber);
                if (conversion!=null) Outline(conversion,c);
                else if (play.Mode==Tool.Build && play.Construction==Works.Trench) TrenchPreview(c);
                else if (play.Mode == Tool.Build && play.Plan.Line)
                {
                    if (play.PreviewRoute!=null) Path(play.PreviewRoute, play.Plan.Width, c, true);
                    Ring(p, .65f, stroke*1.8f, c);
                }
                else if (play.Mode == Tool.Rally) Ring(p, 1.8f, stroke, amber);
                else
                {
                    if (play.Construction!=Works.Outpost) Site(play.BuildPoint,c,play.Plan.Width,play.Plan.Depth,play.BuildYaw);
                    if (play.AccessLength>0)
                    {
                        Trench(play.AccessRoute,c);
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
