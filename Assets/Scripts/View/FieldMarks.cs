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

        static readonly Vector2[] nearRing=Circle(32), farRing=Circle(20);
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
            var directions=play.Rig.Span < 18 ? nearRing : farRing;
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

        void Path(System.Collections.Generic.List<Vector2> path, float width, Color color, bool band)
        {
            for (int i = 1; i < path.Count; ++i)
            {
                if (band) Band(path[i-1], path[i], width, new Color(color.r, color.g, color.b, .3f));
                Dashes(path[i-1], path[i], stroke*2, color);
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
                if (play.Conversion!=null) Outline(play.Conversion,c);
                else if (play.Mode == Tool.Build && play.Plan.Line)
                {
                    // The path as it will be dug or laid: trenches already zigzag and join.
                    if (play.Dragging) Path(play.Game.Route(play.Construction,play.Drawn()), play.Plan.Width, c, true);
                    Ring(p, .56f, stroke, play.Dragging ? c : yellow);
                }
                else if (play.Mode == Tool.Rally) Ring(p, 1.8f, stroke, yellow);
                else Site(play.BuildPoint,c,play.Plan.Width,play.Plan.Depth,play.BuildYaw);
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
