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
        readonly List<Vector3> points = new List<Vector3>(6000);
        readonly List<Color> colors = new List<Color>(6000);
        readonly List<int> indices = new List<int>(9000);
        readonly Mesh mesh;
        readonly Material material;
        readonly Color blue = new Color(.033f,.425f,.564f,.965f);
        readonly Color yellow = new Color(.91f,.705f,.317f,.8f);
        readonly Color red = new Color(.89f,.188f,.117f);
        readonly List<(Vector3 at,float alpha)> contacts = new List<(Vector3,float)>(64);
        float stroke, fade = 1;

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
            renderer.sharedMaterial = material = new Material(Resources.Load<Shader>("Field/Orders"));
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            int n = points.Count;
            color.a *= fade;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
            indices.Add(n); indices.Add(n+1); indices.Add(n+2);
            indices.Add(n); indices.Add(n+2); indices.Add(n+3);
        }

        Vector3 Lift(Vector2 point) => point.World(field.Elevation(point)+.112f);

        void Band(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 edge = Vector2.Perpendicular(b-a).normalized * (width*.5f);
            Quad(Lift(a-edge), Lift(a+edge), Lift(b+edge), Lift(b-edge), color);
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
            Vector2 last = center + directions[0]*radius;
            for (int i = 1; i < directions.Length; ++i)
            {
                Vector2 next = center + directions[i]*radius;
                if (gap == 0 || i % gap != 0) Band(last, next, width, color);
                last = next;
            }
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

        // The build tool's ground, quiet and local: within about 22 m of the
        // cursor a faint wash where this kind of work can go, a thin red edge
        // round ground that stops it and a thin blue edge where the build area
        // ends. Cells are judged on a world-aligned grid, a few hundred a frame.
        const float Cell = 2.5f, Near = 12, Far = 22;
        const int Reach = 9, Columns = (int)(Battlefield.Width/Cell), Rows = (int)(Battlefield.Height/Cell);
        readonly sbyte[] ground = new sbyte[Columns*Rows];
        readonly int[] judged = new int[Columns*Rows];
        Works groundType = (Works)(-1);
        int groundEpoch = 1, groundCursor;

        // A cell's judgement while it is fresh: 1 open, -1 blocked, 0 outside, 2 unknown.
        int Judged(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Columns || y >= Rows) return 2;
            int i = y*Columns+x;
            return judged[i] < groundEpoch-1 ? 2 : ground[i];
        }

        void Ground()
        {
            var type = play.Construction;
            if (type != groundType) { groundType = type; groundEpoch += 2; }
            // The rules move with the battle (units, contacts, new works): forget
            // the old judgement every couple of seconds.
            if (Time.frameCount%120 == 0) ++groundEpoch;
            var at = play.BuildPoint;
            int cx = (int)(at.x/Cell), cy = (int)(at.y/Cell), side = Reach*2+1;
            int budget = 120;
            for (int n = 0; n < side*side && budget > 0; ++n)
            {
                groundCursor = (groundCursor+1)%(side*side);
                int x = cx-Reach+groundCursor%side, y = cy-Reach+groundCursor/side;
                if (x < 0 || y < 0 || x >= Columns || y >= Rows) continue;
                int i = y*Columns+x;
                if (judged[i] == groundEpoch) continue;
                judged[i] = groundEpoch;
                --budget;
                var p = new Vector2((x+.5f)*Cell,(y+.5f)*Cell);
                string why = play.Game.GroundAt(type,p);
                ground[i] = (sbyte)(why == null ? 1 : why == "Outside build area" || why == "Too close to the edge" ? 0 : -1);
            }
            const float h = Cell*.5f;
            float edge = Mathf.Max(.12f,stroke*2.2f);
            for (int y = cy-Reach; y <= cy+Reach; ++y)
            for (int x = cx-Reach; x <= cx+Reach; ++x)
            {
                int value = Judged(x,y);
                if (value == 2 || value == 0) continue;
                var m = new Vector2((x+.5f)*Cell,(y+.5f)*Cell);
                float fade = 1-Mathf.Clamp01(((m-at).magnitude-Near)/(Far-Near));
                if (fade <= 0) continue;
                if (value > 0)
                    Quad(Lift(m+new Vector2(-h,-h)),Lift(m+new Vector2(h,-h)),Lift(m+new Vector2(h,h)),Lift(m+new Vector2(-h,h)),
                        new Color(blue.r,blue.g,blue.b,.09f*fade));
                // Edges where the judgement changes: red round blocked ground,
                // blue where open ground meets the end of the build area.
                for (int k = 0; k < 4; ++k)
                {
                    int dx = k == 0 ? 1 : k == 1 ? -1 : 0, dy = k == 2 ? 1 : k == 3 ? -1 : 0;
                    int other = Judged(x+dx,y+dy);
                    if (other == 2 || other == value) continue;
                    Color c;
                    if (value < 0) c = new Color(red.r,red.g,red.b,.9f*fade);
                    else if (other == 0) c = new Color(blue.r,blue.g,blue.b,.85f*fade);
                    else continue;
                    // The side of this cell facing the other, drawn just inside it.
                    var n = new Vector2(dx,dy);
                    var t = new Vector2(-dy,dx);
                    var mid = m+n*(h-edge*.5f);
                    Band(mid-t*h,mid+t*h,edge,c);
                }
            }
            // Base areas, where production and service buildings may go.
            if (play.Plan.NeedsBase)
                foreach (var site in play.Game.Company.Sites)
                {
                    float r = Skirmish.BaseReach(site.Type);
                    if (!site.Lost && r > 0) Ring(site.Position,r,Mathf.Max(.14f,stroke*2.4f),new Color(blue.r,blue.g,blue.b,.9f));
                }
        }

        void Path(System.Collections.Generic.List<Vector2> path, float width, Color color, bool band)
        {
            for (int i = 1; i < path.Count; ++i)
            {
                if (band) Band(path[i-1], path[i], width, new Color(color.r, color.g, color.b, .3f));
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
                if (!play.Game.PortOpen(p)) continue;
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

        void DrawOrder(Group g)
        {
            if (g.Safe || g.ReportedAt < 0 || g.Id>=play.View.VisibleGroups) return;
            for (int i = 0; i < g.People.Length; ++i)
            {
                ref readonly var person=ref g.People[i];
                if (person.Condition==Condition.Dead || person.Recovered || person.Duty==Duty.Evacuated) continue;
                bool focus=play.First==g && play.SelectedPerson==i;
                if (play.SelectedPerson>=0 && !focus) continue;
                Ring(play.View.Member(g,i).Ground(),FieldView.Radius(g),focus?stroke*1.5f:stroke,focus?yellow:blue,5);
            }
            if ((!g.Pending && !g.EnRoute) || g.Course.Count==0) return;
            var tone = g.Pending ? yellow : blue;
            var from=play.View.Anchor(g).Ground();
            foreach (var next in g.Course)
            {
                Dashes(from,next,stroke*.95f,tone);
                from=next;
            }
            Ring(from,Mathf.Max(1.1f,stroke*6),stroke,tone,5);
        }

        public void Render()
        {
            if (points.Count!=0) mesh.Clear();
            points.Clear();
            indices.Clear();
            colors.Clear();
            if (play.Minimal) return;
            stroke = Mathf.Clamp(play.Rig.Span*.0023f,.022f,.27f);
            // Ground routes fade out as the HUD's screen routes fade in.
            fade = 1-play.Rig.Wideness;
            foreach (var g in play.Game.Groups)
            {
                play.Game.UpdateCourse(g);
                if (fade > .01f && (play.Selection.Contains(g) || play.Hovered==g)) DrawOrder(g);
            }
            fade = 1;
            if (play.Hovered != null && !play.Selection.Contains(play.Hovered))
                Ring(play.View.Anchor(play.Hovered).Ground(), FieldView.Radius(play.Hovered), stroke, Color.white, 5);
            // Enemies in sight of our people, ringed in red once the view is wide
            // enough that a figure in the grass is a few pixels tall.
            float wide = Mathf.InverseLerp(18,32,play.Rig.Span);
            if (wide > 0)
            {
                play.View.ShownContacts(contacts);
                foreach (var (at,alpha) in contacts)
                    Ring(at.Ground(), Mathf.Max(.6f,play.Rig.Span*.012f), stroke*1.2f,
                        new Color(red.r,red.g,red.b,.9f*alpha*wide));
            }
            foreach (var b in play.Game.Structures)
                if (!b.Collapsed && (play.HoveredStructure == b || play.OpenRoofs.Contains(b.Id)))
                    Outline(b,play.HoveredStructure == b ? Color.white : blue);
            foreach (var job in play.Game.WorksInProgress)
            {
                if (job.Building!=null) Outline(job.Building,yellow);
                else if (!job.Line) Site(job.Start,yellow,job.Plan.Width,job.Plan.Depth,job.Yaw);
                else Path(job.Path, job.Plan.Width, play.HoveredWork == job ? Color.white : yellow, false);
            }
            if (play.Pulse > 0) Ring(play.Marker, 2.95f-play.Pulse*2.81f, stroke*2, yellow, 10);
            if (!play.OverHud && play.Mode != Tool.Select && !play.Modal)
            {
                Vector2 p = play.WorldMouse;
                Color c = play.Invalid == null ? blue : red;
                if (play.Mode == Tool.Build && play.Conversion == null) Ground();
                // Who will build it: a dashed line from that crew to the site.
                if (play.Builder != null && play.Conversion == null && play.Builder.Id < play.View.VisibleGroups)
                    Dashes(play.View.Anchor(play.Builder).Ground(),play.PreviewRoute?[0] ?? play.BuildPoint,stroke*1.2f,yellow);
                if (play.Conversion!=null) Outline(play.Conversion,c);
                else if (play.Mode == Tool.Build && play.Plan.Line)
                {
                    // The path as it will be dug or laid: trenches already zigzag and join.
                    if (play.Construction==Works.Trench)
                    {
                        foreach (var hub in field.TrenchHubs)
                            if (hub.Side==play.Game.Company.Side && hub.Active) Sockets(hub,blue);
                        foreach (var job in play.Game.WorksInProgress)
                            if (!job.Line && job.Building==null && job.Plan.Placeable)
                                Sockets(new TrenchHub(job.Plan,job.Start,job.Yaw,job.Side),yellow);
                    }
                    if (play.PreviewRoute!=null) Path(play.PreviewRoute, play.Plan.Width, c, true);
                    Landing(play.From,c);
                    Landing(play.To,c);
                    if (play.Linking && !play.From.Attached) Ring(play.From.Point,.8f,stroke*2,yellow);
                    Ring(p, .56f, stroke, play.PreviewRoute!=null ? c : yellow);
                }
                else if (play.Mode == Tool.Rally) Ring(p, 1.8f, stroke, yellow);
                else
                {
                    Site(play.BuildPoint,c,play.Plan.Width,play.Plan.Depth,play.BuildYaw);
                    if (play.AccessLength>0)
                    {
                        Path(play.AccessRoute,Blueprint.Of(Works.Trench).Width,c,true);
                        Landing(play.To,c);
                    }
                    Landing(play.From,c);
                    if (play.Fitted && !play.Dragging) Ring(p,.36f,stroke,yellow);
                }
            }
            if (points.Count==0) return;
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
        }

        public void Dispose()
        {
            Object.Destroy(material);
            Object.Destroy(mesh);
        }
    }
}
