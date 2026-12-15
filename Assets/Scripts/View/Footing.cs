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
        const int Capacity = 64;
        (Vector3 ground, Quaternion tilt, Vector2 half, float strength)[] hulls =
            new (Vector3, Quaternion, Vector2, float)[Capacity];
        Vector3[] points = new Vector3[Capacity*Vertices];
        Color[] colors = new Color[Capacity*Vertices];
        readonly List<int> indices = new List<int>(Capacity*Indices);
        int count;
        bool moved, faded;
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
            count = 0;
            moved = faded = false;
        }

        // `ground` is the point on the terrain under the hull's centre,
        // `half` the hull's half width and half length.
        public void Add(Vector3 ground, Quaternion tilt, Vector2 half, float strength)
        {
            if (strength <= .01f) return;
            if (count == hulls.Length)
            {
                System.Array.Resize(ref hulls, count*2);
                System.Array.Resize(ref points, hulls.Length*Vertices);
                System.Array.Resize(ref colors, hulls.Length*Vertices);
            }
            // Compare the actual draw inputs, including tilt and opacity. A
            // different vehicle can occupy the same slot after a camera cut.
            int start = count*Vertices;
            ref var last = ref hulls[count++];
            if (last.strength == 0 || !ground.Equals(last.ground) || !tilt.Equals(last.tilt) || !half.Equals(last.half))
            {
                moved = true;
                var lift = ground + Vector3.up*.05f;
                points[start] = lift;
                for (int i = 0; i < Rim; ++i)
                {
                    var d = ring[i];
                    points[start+2*i+1] = lift + tilt*new Vector3(d.x*(half.x+.12f), 0, d.y*(half.y+.12f));
                    points[start+2*i+2] = lift + tilt*new Vector3(d.x*(half.x*1.1f+.7f), 0, d.y*(half.y*1.06f+.8f));
                }
            }
            if (strength != last.strength)
            {
                faded = true;
                var dark = new Color(.03f, .025f, .015f, .62f*strength);
                colors[start] = dark;
                dark.a *= .82f;
                for (int i = 0; i < Rim; ++i)
                {
                    colors[start+2*i+1] = dark;
                    colors[start+2*i+2] = new Color(.035f, .03f, .02f, 0);
                }
            }
            last = (ground, tilt, half, strength);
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
            int size = count*Vertices;
            bool resize = mesh.vertexCount != size;
            if (resize) mesh.Clear();
            if (size == 0) return;
            const MeshUpdateFlags keep = MeshUpdateFlags.DontRecalculateBounds;
            if (resize || moved) mesh.SetVertices(points, 0, size, keep);
            if (resize || faded) mesh.SetColors(colors, 0, size, keep);
            if (!resize) return;
            int length = count*Indices;
            while (indices.Count < length) AddIndices(indices.Count / Indices * Vertices);
            mesh.SetTriangles(indices, 0, length, 0, false);
            mesh.bounds = new Bounds(new Vector3(Battlefield.Width*.5f, 0, Battlefield.Height*.5f),
                new Vector3(Battlefield.Width+64, 80, Battlefield.Height+64));
        }
    }
}
