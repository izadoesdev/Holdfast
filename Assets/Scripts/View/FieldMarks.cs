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
        readonly List<((Vector2,float,float,int,int,int) shape,int start,int end)> rings=new(64);
        int ringCount, previousRings;
        bool hadGrid;
        readonly Mesh mesh;
        readonly Material material;
        // The Orders shader takes linear vertex colours. Convert the HUD's
        // sRGB swatches once, including the chart washes.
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

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, bool fill=false)
        {
            // One dark edge against snow, one light edge against soil, using
            // the same four vertices even when replaying a cached ring.
            var edge=fill ? color : ink;
            color.a *= fade;
            edge.a=color.a;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            colors.Add(edge); colors.Add(color); colors.Add(color); colors.Add(edge);
        }

        Vector3 Lift(Vector2 point) => point.World(field.Elevation(point)+.112f);

        void Band(Vector2 a, Vector2 b, float width, Color color, bool fill=false)
        {
            Vector2 edge = Vector2.Perpendicular(b-a).normalized * (width*.5f);
            Quad(Lift(a-edge), Lift(a+edge), Lift(b+edge), Lift(b-edge), color, fill);
        }

        void Dashes(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 d = b-a;
            int n = Mathf.CeilToInt(d.magnitude / Mathf.Max(.95f, play.Rig.Span*.042f));
            for (int i = 0; i < n; i++) Band(a + d*(i/(float)n), a + d*((i+.63f)/n), width, color);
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

        void Ring(Vector2 center, float radius, float width, Color color, int gap = 0)
        {
            var directions=radius > 12 ? wideRing : play.Rig.Span < 18 ? nearRing : farRing;
            // Like FieldView.Sample, reuse terrain only at identical points
            // between excavations. Colour and contact fade are always current.
            var shape=(center,radius,width,gap,directions.Length,field.Cuts.Count);
            int start=points.Count;
            if (ringCount<previousRings && rings[ringCount].shape.Equals(shape))
            {
                var saved=rings[ringCount];
                for (int i=saved.start;i<saved.end;i+=4)
                    Quad(previous[i],previous[i+1],previous[i+2],previous[i+3],color);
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
            rings[ringCount++]=(shape,start,points.Count);
        }

        // A building's footprint turned to its yaw, with a tick on its front.
        void Site(Vector2 at, Color color, float width, float depth, float yaw)
        {
            Vector2 Corner(float x, float z) => Footprint.ToWorld(new Vector2(x*width*.5f,z*depth*.5f),at,yaw);
            var a=Corner(-1,-1);
            var b=Corner(1,-1);
            var c=Corner(1,1);
            var d=Corner(-1,1);
            Band(a,b,stroke*1.6f,color);
            Band(b,c,stroke,color);
            Band(c,d,stroke,color);
            Band(d,a,stroke,color);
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
            var near=play.Game.NearestArea(plan,play.BuildPoint);
            if (!plan.NeedsBase && near.radius==Skirmish.PresenceReach)
                Ring(near.center,near.radius,Mathf.Max(.11f,stroke*1.8f),tint,4);
            if (play.Invalid==Skirmish.OutsideArea && near.radius>0)
                Dashes(play.BuildPoint,Vector2.MoveTowards(near.center,play.BuildPoint,near.radius),stroke*2,tint);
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
            if (plan.Type==Works.Outpost)
            {
                wash.a=.48f;
                float half=Blueprint.Of(Works.Trench).Width/3;
                Vector3 Edge(int i,float offset)
                {
                    var p=Skirmish.PostRingPoint(play.BuildPoint,play.BuildYaw,i);
                    return Lift(p+(p-play.BuildPoint).normalized*offset);
                }
                for (int i=0;i<Skirmish.PostRingSides;i++)
                    Quad(Edge(i,-half),Edge(i,half),Edge(i+1,half),Edge(i+1,-half),wash,fill:true);
                return;
            }
            wash.a=.43f;
            int nx=Mathf.CeilToInt(plan.Width), nz=Mathf.CeilToInt(plan.Depth);
            Vector3 Sample(int x,int z) => Lift(Footprint.ToWorld(new Vector2(
                (x/(float)nx-.5f)*plan.Width,(z/(float)nz-.5f)*plan.Depth),play.BuildPoint,play.BuildYaw));
            for (int z=0;z<nz;z++)
            for (int x=0;x<nx;x++)
                Quad(Sample(x,z),Sample(x+1,z),Sample(x+1,z+1),Sample(x,z+1),wash,fill:true);
        }

        void Path(System.Collections.Generic.List<Vector2> path, float width, Color color, bool band)
        {
            for (int i = 1; i < path.Count; ++i)
            {
                if (band) Band(path[i-1], path[i], width, new Color(color.r, color.g, color.b, .3f),fill:true);
                Dashes(path[i-1], path[i], stroke*2, color);
            }
        }

        void Landing(TrenchEnd end,Color color)
        {
            if (!end.Attached) return;
            Ring(end.Point,Mathf.Max(.72f,stroke*5),stroke*1.7f,color,end.Planned ? 4 : 0);
            if (end.Point!=end.Sill) Band(end.Point,end.Sill,Mathf.Max(.48f,stroke*3),color);
        }

        void Sockets(TrenchHub hub,Color color)
        {
            if ((hub.Center-play.WorldMouse).sqrMagnitude>22*22) return;
            for (int i=0;i<4;i++)
            {
                var p=hub.Port(i);
                if (!play.Game.PortOpen(hub,i)) continue;
                Ring(p,Mathf.Max(.44f,stroke*3),stroke,color);
                Band(hub.Sill(i),p,stroke,color);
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
                Band(last,next,stroke*1.6f,color);
                last=next;
            }
        }

        void DrawOrder(Group g,bool hovered=false)
        {
            if (g.Safe || g.ReportedAt < 0 || g.Id>=play.View.VisibleGroups) return;
            bool focus=play.First==g && play.SelectedPerson>=0;
            var color=focus ? amber : hovered ? highlight : ivory;
            float width=stroke*(focus ? 1.5f : hovered ? 1.25f : 1);
            for (int i = 0; i < g.Reports.Length; ++i)
            {
                if (focus && i!=play.SelectedPerson) continue;
                if (!g.Reports[i].OnField) continue;
                Ring(play.View.Member(g,i).Ground(),FieldView.Radius(g),width,color,5);
            }
            if ((!g.Pending && !g.EnRoute) || g.Course.Count==0) return;
            var tone = g.Pending ? amber : ivory;
            var from=play.View.Anchor(g).Ground();
            foreach (var next in g.Course)
            {
                Dashes(from,next,stroke*.95f,tone);
                from=next;
            }
            Ring(from,Mathf.Max(1.1f,stroke*6),stroke,tone,5);
        }

        // Same cells as the chart. At strategic zoom sample more sparsely,
        // keeping the amount of terrain work bounded by the viewport.
        static readonly Color[] influence =
        {
            Color.clear, GroundTint(FieldHud.washes[1],.29f), GroundTint(FieldHud.washes[2],.31f),
            GroundTint(FieldHud.washes[3],.39f)
        };
        void ControlGround()
        {
            var hud=play.Display;
            hud.RefreshFieldControl();
            Vector2 focus=play.Rig.Focus;
            float span=play.Rig.Span;
            int size=FieldHud.ZoneStep*Mathf.Max(1,Mathf.CeilToInt(span/90));
            float reach=span*1.15f;
            int x0=Mathf.Max(0,Mathf.FloorToInt((focus.x-reach)/size)*size);
            int y0=Mathf.Max(0,Mathf.FloorToInt((focus.y-reach)/size)*size);
            int x1=Mathf.Min(Battlefield.Width,Mathf.CeilToInt(focus.x+reach));
            int y1=Mathf.Min(Battlefield.Height,Mathf.CeilToInt(focus.y+reach));
            // Shared vertices blend the chart colours at territory boundaries.
            int stride=(x1-x0+size-1)/size+1;
            for (int y=y0;y<=y1+size-1;y+=size)
            for (int x=x0;x<=x1+size-1;x+=size)
            {
                var p=new Vector2(Mathf.Min(x,Battlefield.Width),Mathf.Min(y,Battlefield.Height));
                int n=points.Count;
                colors.Add(influence[hud.ZoneAt(p)]);
                points.Add(p.World(field.Elevation(p)+.15f+size*.021f));
                if (x==x0 || y==y0) continue;
                int prev=n-stride;
                if (colors[n].a+colors[n-1].a+colors[prev].a+colors[prev-1].a==0) continue;
                indices.Add(prev-1); indices.Add(n-1); indices.Add(n);
                indices.Add(prev-1); indices.Add(n); indices.Add(prev);
            }
        }

        void SupplyGround()
        {
            var game=play.Game;
            foreach (var site in game.Sites)
            {
                if (!game.CanSupplyTo(site)) continue;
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
                    if (game.CanHaul(g) && !g.ActiveOrder && g.ReportedReserve>0)
                        Ring(g.Position,game.Own.TruckReach,stroke,ivory,3);
                    continue;
                }
                var tint=line.Destination?.Priority==Urgency.Paused?quiet:amber;
                Dashes(line.Source.Position,line.Target?.Position??line.Destination.Position,stroke*3,tint);
                if (line.Bay is Vector2 bay) Ring(bay,2,stroke*2,tint);
                if (g.ActiveOrder) Path(g.Course,stroke*2,tint,false);
            }
        }

        public void Render()
        {
            (points,previous)=(previous,points);
            previousRings=ringCount;
            ringCount=0;
            points.Clear();
            colors.Clear();
            if (play.Minimal || play.InAir) { Clear(); return; }
            // Iterate the concrete lists so per-frame enumerators stay unboxed.
            var units=play.Game.OwnDesk.Units;
            foreach (var g in units) play.Game.UpdateCourse(g);
            if (play.Display.SupplyOpen) { Clear(); return; }
            stroke = Mathf.Clamp(play.Rig.Span*.0023f,.022f,.27f);
            bool grid=play.Display.FieldLayer==MapLayer.Control;
            if (grid || hadGrid) indices.Clear();
            if (grid) ControlGround();
            int firstQuad=points.Count;
            if (play.Display.FieldLayer==MapLayer.Supply) SupplyGround();
            // Ground routes fade out as the HUD's screen routes fade in.
            fade = 1-play.Rig.Wideness;
            if (fade>.01f)
            {
                foreach (var g in play.Selection) DrawOrder(g);
                if (!play.Dragging && play.Hovered!=null && !play.Selection.Contains(play.Hovered))
                    DrawOrder(play.Hovered,hovered:true);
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
                        if (team.ActiveOrder) Path(team.Course,stroke*2,sage,false);
                    }
                }
            if (play.Pulse > 0) Ring(play.Marker, 2.95f-play.Pulse*2.81f, stroke*2, amber, 10);
            if (preview)
            {
                Vector2 p = play.WorldMouse;
                Color c = play.Invalid == null ? sage : risk;
                if (play.Mode == Tool.Build && conversion == null) Ground();
                // Who will build it: a dashed line from that crew to the site.
                if (play.Builder != null && conversion == null && play.Builder.Id < play.View.VisibleGroups)
                    Dashes(play.View.Anchor(play.Builder).Ground(),play.PreviewRoute?[0] ?? play.BuildPoint,stroke*1.2f,amber);
                if (conversion!=null) Outline(conversion,c);
                else if (play.Mode == Tool.Build && play.Plan.Line)
                {
                    // The path as it will be dug or laid: trenches already zigzag and join.
                    if (play.Construction==Works.Trench)
                    {
                        foreach (var hub in field.TrenchHubs)
                            if (hub.Side==play.Game.Own.Side && hub.Active) Sockets(hub,ivory);
                        foreach (var job in play.Game.WorksInProgress)
                            if (!job.Line && job.Building==null && job.Plan.Placeable)
                                Sockets(new TrenchHub(job.Plan,job.Start,job.Yaw,job.Side),amber);
                    }
                    if (play.PreviewRoute!=null) Path(play.PreviewRoute, play.Plan.Width, c, true);
                    Landing(play.From,c);
                    Landing(play.To,c);
                    if (play.Linking && !play.From.Attached) Ring(play.From.Point,.8f,stroke*2,amber);
                    Ring(p, .65f, stroke*1.8f, c);
                }
                else if (play.Mode == Tool.Rally) Ring(p, 1.8f, stroke, amber);
                else
                {
                    if (play.Construction!=Works.Outpost) Site(play.BuildPoint,c,play.Plan.Width,play.Plan.Depth,play.BuildYaw);
                    if (play.AccessLength>0)
                    {
                        Path(play.AccessRoute,Blueprint.Of(Works.Trench).Width,c,true);
                        Landing(play.To,c);
                    }
                    Landing(play.From,c);
                    if (play.Fitted && !play.Dragging) Ring(p,.36f,stroke,amber);
                }
            }
            // Only the control grid shares vertices. All remaining marks
            // use the same quad indices even when every point has moved.
            bool rebuild=grid || hadGrid || previous.Count!=points.Count;
            hadGrid=grid;
            if (points.Count==0) { Clear(); return; }
            if (rebuild) Clear();
            mesh.SetVertices(points,0,points.Count,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetColors(colors);
            if (!rebuild) { mesh.RecalculateBounds(); return; }
            for (int n=grid ? firstQuad : indices.Count/6*4;n<points.Count;n+=4)
            {
                indices.Add(n); indices.Add(n+1); indices.Add(n+2);
                indices.Add(n); indices.Add(n+2); indices.Add(n+3);
            }
            mesh.SetTriangles(indices,0,grid ? indices.Count : points.Count/4*6,0);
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
