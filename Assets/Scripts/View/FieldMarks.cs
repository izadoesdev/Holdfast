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
        float stroke;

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

        void Ring(Vector2 center, float radius, float width, Color color, int gap = 0)
        {
            int n = play.Rig.Span < 18 ? 32 : 20;
            Vector2 last = center + Vector2.right*radius;
            for (int i = 1; i <= n; ++i)
            {
                float angle = 2*Mathf.PI*i/n;
                Vector2 next = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle))*radius;
                if (gap == 0 || i % gap != 0) Band(last, next, width, color);
                last = next;
            }
        }

        // A square footprint turned to the building's yaw.
        void Site(Vector2 at, Color color, float radius, float yaw = 45)
        {
            var turn = Quaternion.Euler(0,yaw-45,0);
            Vector2 a = (turn*new Vector3(radius,0,radius)).Ground();
            Vector2 b = (turn*new Vector3(-radius,0,radius)).Ground();
            Band(at+a, at+b, stroke, color);
            Band(at+b, at-a, stroke, color);
            Band(at-a, at-b, stroke, color);
            Band(at-b, at+a, stroke, color);
        }

        // The footprint traced on the ground, a little outside the walls.
        void Outline(Structure b, Color color)
        {
            var c = b.Center;
            for (int i = 0; i < 4; ++i)
            {
                var a = b.Corner(i);
                var d = b.Corner((i+1)%4);
                Band(a+(a-c).normalized*.45f,d+(d-c).normalized*.45f,stroke*1.6f,color);
            }
        }

        void DrawOrder(Group g)
        {
            if (g.Safe || g.ReportedAt < 0) return;
            for (int i = 0; i < g.People.Length; ++i)
                if (play.SelectedPerson < 0 || (play.First == g && play.SelectedPerson == i))
                    Ring(play.View.Member(g,i).Ground(),FieldView.Radius(g),stroke,blue,5);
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
            points.Clear();
            indices.Clear();
            colors.Clear();
            mesh.Clear();
            if (play.Minimal) return;
            stroke = Mathf.Clamp(play.Rig.Span*.0023f,.022f,.27f);
            foreach (var g in play.Game.Groups)
            {
                play.Game.UpdateCourse(g);
                if (!play.Rig.Wide && (play.Selection.Contains(g) || play.Hovered==g)) DrawOrder(g);
            }
            if (play.Hovered != null && !play.Selection.Contains(play.Hovered))
                Ring(play.View.Anchor(play.Hovered).Ground(), FieldView.Radius(play.Hovered), stroke, Color.white, 5);
            foreach (var b in play.Game.Structures)
                if (!b.Collapsed && (play.HoveredStructure == b || play.OpenRoofs.Contains(b.Id)))
                    Outline(b,play.HoveredStructure == b ? Color.white : blue);
            foreach (var job in play.Game.WorksInProgress)
            {
                if (job.Type == Works.Fortify) Outline(job.Building,yellow);
                else if (!job.Line) Site(job.Start,yellow,job.Plan.Radius*.75f,job.Yaw);
                else Dashes(Vector2.Lerp(job.Start, job.End, job.Progress), job.End, stroke*2, yellow);
            }
            if (play.Pulse > 0) Ring(play.Marker, 2.95f-play.Pulse*2.81f, stroke*2, yellow, 10);
            if (!play.OverHud && play.Mode != Tool.Select && !play.Modal)
            {
                Vector2 p = play.WorldMouse;
                Color c = play.Invalid == null ? blue : red;
                if (play.Mode == Tool.Build && play.Plan.Line)
                {
                    if (play.Dragging)
                    {
                        Vector2 side = Vector2.Perpendicular(p-play.DigFrom).normalized*1.33f;
                        Dashes(play.DigFrom-side, p-side, stroke*2, c);
                        Dashes(play.DigFrom+side, p+side, stroke*2, c);
                        Band(play.DigFrom, p, 2.63f, new Color(c.r, c.g, c.b, .33f));
                    }
                    Ring(p, .56f, stroke, play.Dragging ? c : yellow);
                }
                else if (play.Mode == Tool.Rally) Ring(p, 1.8f, stroke, yellow);
                else Site(p,c,play.Plan.Radius*.75f,play.BuildYaw);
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
