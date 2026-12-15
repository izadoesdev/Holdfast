using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // Soft contact shadows under vehicles: a dark ellipse on the ground under
    // each hull, densest beneath it and fading past the tracks, tilted with the
    // ground. The sun's shadow falls to one side; this keeps the hull sitting
    // in the dirt instead of floating over it. One dynamic mesh a frame, drawn
    // with the Orders shader and FieldMarks' vertex layout, so it adds no
    // shader variant or pipeline state.
    sealed class Footing
    {
        const int Rim = 18, Vertices = 2*Rim+1, Indices = 9*Rim;
        static readonly Vector2[] ring = Ring();
        readonly List<Vector3> points = new List<Vector3>(64*Vertices);
        readonly List<Color> colors = new List<Color>(64*Vertices);
        readonly List<int> indices = new List<int>(64*Indices);
        readonly Mesh mesh;
        readonly Material material;

        public Footing(Transform parent)
        {
            var node = new GameObject("Vehicle footing", typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(parent, false);
            mesh = new Mesh { name = "Vehicle footing", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.GetComponent<MeshRenderer>();
            material = new Material(Resources.Load<Shader>("Field/Orders")) { name = "Vehicle footing" };
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Dispose()
        {
            Object.Destroy(mesh);
            Object.Destroy(material);
        }

        static Vector2[] Ring()
        {
            var r = new Vector2[Rim];
            for (int i = 0; i < Rim; ++i)
            {
                float a = 2*Mathf.PI*i/Rim;
                r[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }
            return r;
        }

        public void Begin()
        {
            points.Clear();
            colors.Clear();
        }

        // `ground` is the point on the terrain under the hull's centre,
        // `half` the hull's half width and half length.
        public void Add(Vector3 ground, Quaternion tilt, Vector2 half, float strength)
        {
            if (strength <= .01f) return;
            var lift = ground + Vector3.up*.05f;
            var dark = new Color(.03f, .025f, .015f, .62f*strength);
            var clear = new Color(.035f, .03f, .02f, 0);
            points.Add(lift);
            colors.Add(dark);
            for (int i = 0; i < Rim; ++i)
            {
                var d = ring[i];
                points.Add(lift + tilt*new Vector3(d.x*(half.x+.12f), 0, d.y*(half.y+.12f)));
                colors.Add(new Color(dark.r, dark.g, dark.b, dark.a*.82f));
                points.Add(lift + tilt*new Vector3(d.x*(half.x*1.1f+.7f), 0, d.y*(half.y*1.06f+.8f)));
                colors.Add(clear);
            }
        }

        // Every hull uses the same rings. Keep the largest topology seen and
        // draw its prefix when vehicles leave the view.
        void AddIndices(int n)
        {
            for (int i = 0; i < Rim; ++i)
            {
                int j = (i+1)%Rim;
                int inner = n+1+2*i, outer = inner+1, nextInner = n+1+2*j, nextOuter = nextInner+1;
                indices.Add(n); indices.Add(nextInner); indices.Add(inner);
                indices.Add(inner); indices.Add(nextInner); indices.Add(nextOuter);
                indices.Add(inner); indices.Add(nextOuter); indices.Add(outer);
            }
        }

        public void End()
        {
            bool resize = mesh.vertexCount != points.Count;
            if (resize) mesh.Clear();
            if (points.Count == 0) return;
            const MeshUpdateFlags keep = MeshUpdateFlags.DontRecalculateBounds;
            mesh.SetVertices(points, 0, points.Count, keep);
            mesh.SetColors(colors, 0, colors.Count, keep);
            if (!resize) return;
            int count = points.Count / Vertices * Indices;
            while (indices.Count < count) AddIndices(indices.Count / Indices * Vertices);
            mesh.SetTriangles(indices, 0, count, 0, false);
            mesh.bounds = new Bounds(new Vector3(Battlefield.Width*.5f, 0, Battlefield.Height*.5f),
                new Vector3(Battlefield.Width+64, 80, Battlefield.Height+64));
        }
    }
}
