using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // A soft pool between the wheels and tighter shade at the running gear.
    // All three shapes share one grid, one mesh and the Orders vertex layout.
    sealed class Footing
    {
        const int Columns = 5, Rows = 9, Vertices = Columns*Rows, Indices = (Columns-1)*(Rows-1)*6;
        const int Capacity = 64;
        const float Lift = .018f;
        (Vector3 at, Vector3 across, Vector3 along, Vector2 core, float feather, int cuts, float strength)[] patches =
            new (Vector3, Vector3, Vector3, Vector2, float, int, float)[Capacity];
        Vector3[] points = new Vector3[Capacity*Vertices];
        Color[] colors = new Color[Capacity*Vertices];
        readonly List<int> indices = new List<int>(Capacity*Indices);
        int count;
        bool moved, faded;
        readonly Mesh mesh;
        readonly Material material;
        public float Contrast { get; private set; }

        readonly FieldSize district;

        public Footing(Transform parent,FieldSize size)
        {
            district=size;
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

        public void Begin()
        {
            count = 0;
            moved = faded = false;
            // Keep diffuse contact even when the direct light is weak. The
            // directional shadow already accounts for the sun's travel.
            var sun = RenderSettings.sun;
            Contrast = Mathf.Lerp(.72f,1,sun ? sun.shadowStrength : 0);
        }

        // Art/district.py span: on both bridge meshes the wheel boards
        // stand proud of the cross timbers represented by DeckHeight.
        internal static float BoardLift(Battlefield map, Vector2 p)
        {
            const float offset = 1.086f, half = .738f*.5f;
            return map.Bridge(p,offset+half) && !map.Bridge(p,offset-half) ? .0845f : 0;
        }

        internal static float Surface(Battlefield map, Vector2 at) => map.GroundHeight(at)+BoardLift(map,at);

        // Visiting district vehicles have hull bounds but no field wheel rig.
        internal void Add(Battlefield map, Transform body, Vector2 half, float centre=0, float opacity=1)
        {
            body.GetPositionAndRotation(out var origin,out var rotation);
            Hull(map,origin,rotation*Vector3.right,rotation*Vector3.forward,half,centre,opacity*Contrast);
        }

        void Hull(Battlefield map,Vector3 origin,Vector3 across,Vector3 along,Vector2 half,float centre,float strength) =>
            Patch(map,origin+along*centre,across,along,new Vector2(half.x*.52f,half.y*.76f),half.x*.48f+.28f,.45f*strength);

        public void Add(Battlefield map, FieldView.VehicleRig rig, float opacity)
        {
            if (opacity <= .01f) return;
            float strength = opacity*Contrast;
            rig.Body.GetPositionAndRotation(out var origin,out var rotation);
            var across = rotation*Vector3.right;
            var along = rotation*Vector3.forward;
            // Only the fixed chassis blocks the sky between the two runs.
            // Its penumbra is already fading where the tyres meet the road.
            float width = rig.Track > 0 ? rig.Track : rig.Hull.extents.x;
            Hull(map,origin,across,along,new Vector2(width,rig.Hull.extents.z),rig.Hull.center.z,strength);

            if (rig.Hubs.Length > 0)
            {
                // The shoes form one continuous run per side, even where
                // the rollers are far apart. Never stack discs at the hubs.
                var centre = origin+along*((rig.Front+rig.Rear)*.5f);
                var core = new Vector2(rig.PrintWidth*.8f,(rig.Rear-rig.Front)*.5f);
                for (int side = -1; side <= 1; side += 2)
                    Patch(map,centre+across*(side*rig.Track),across,along,core,.26f,.54f*strength);
            }
            else
            {
                var core = new Vector2(rig.PrintWidth*.76f,rig.Radius*.28f);
                for (int i = 0; i < rig.Wheels.Length; i++)
                {
                    ref var tyre = ref rig.Tyres[i];
                    Patch(map,tyre.Contact,rig.Wheels[i].right,tyre.Run,core,.21f,.55f*strength);
                }
            }
        }

        // On a crest the front and rear tyres touch different slopes. Fit
        // the tangent in the steered wheel's plane over the contact length.
        internal static Vector3 TyreContact(Battlefield map, Vector3 hub, Vector3 axle, Vector3 normal,
            float radius, out Vector3 run)
        {
            run = Vector3.Cross(axle,normal).normalized;
            var down = Vector3.Cross(axle,run);
            var at = (hub+down*radius).Ground();
            var reach = run.Ground()*(radius*.5f);
            float rise = (Surface(map,at+reach)-Surface(map,at-reach))/radius;
            // Bound the correction where a single probe leaves the bridge.
            run = (run-down*Mathf.Clamp(rise-run.y,-.35f,.35f)).normalized;
            return hub+Vector3.Cross(axle,run)*radius;
        }

        // The hub travels along the suspension, not vertically. Keep the
        // actual contact point even when the wheel reaches its travel stop.
        internal static float SeatTyre(Battlefield map, Vector3 hub, Vector3 axle, Vector3 normal,
            Vector3 up, float radius, out Vector3 contact, out Vector3 run)
        {
            contact = TyreContact(map,hub,axle,normal,radius,out run);
            var radial = Vector3.Cross(run,axle);
            float gap = Surface(map,contact.Ground())-contact.y;
            float stroke = Mathf.Clamp(gap*radial.y/Vector3.Dot(up,radial),-.155f,.155f);
            contact += up*stroke;
            return stroke;
        }

        void Patch(Battlefield map, Vector3 at, Vector3 across, Vector3 along, Vector2 core, float feather, float strength)
        {
            if (count == patches.Length)
            {
                System.Array.Resize(ref patches, count*2);
                System.Array.Resize(ref points, patches.Length*Vertices);
                System.Array.Resize(ref colors, patches.Length*Vertices);
            }
            // Camera cuts can put a different axle or even a hull in this slot.
            int start = count*Vertices;
            ref var last = ref patches[count++];
            bool project = !at.Equals(last.at) || !across.Equals(last.across) || !along.Equals(last.along) ||
                !core.Equals(last.core) || feather != last.feather || map.Cuts.Count != last.cuts;
            if (!project && strength == last.strength) return;
            last = (at,across,along,core,feather,map.Cuts.Count,strength);
            moved |= project;

            // Independent heights along each side keep the far end of a
            // tilted belt on the slope. Let light back in under lifted gear.
            for (int row = 0; row < Rows; ++row)
            {
                float t = (row-Rows/2)/(float)(Rows/2-1);
                bool end = row == 0 || row == Rows-1;
                var centre = at+along*(end ? Mathf.Sign(t)*(core.y+feather) : t*core.y);
                float weight=1-.22f*t*t;
                for (int col = 0; col < Columns; ++col)
                {
                    int i = start+row*Columns+col;
                    bool edge = col == 0 || col == Columns-1;
                    // The clear rim needs terrain heights but never a suspension or fade calculation.
                    if ((end || edge) && !project) continue;
                    float x = edge ? Mathf.Sign(col-2)*(core.x+feather) : (col-2)*core.x;
                    var p = centre+across*(end ? x*.74f : x);
                    if (project)
                    {
                        var ground = p.Ground();
                        points[i] = ground.World(Surface(map,ground)+Lift);
                        if (end || edge)
                        {
                            colors[i]=new Color(.009f,.009f,.012f,0);
                            continue;
                        }
                    }
                    // Ignore the render offset and the small clearance of a
                    // distant rig. Dim only the parts sinking into the dirt
                    // as a wreck settles, without a switch on the impact frame.
                    float gap = p.y-points[i].y+Lift;
                    float support = gap < 0 ? Mathf.SmoothStep(1,.7f,(-gap-.09f)/.13f) :
                        Mathf.SmoothStep(1,0,(gap-.026f)/feather);
                    float alpha = strength*((col == 2 ? 1 : .78f)*weight)*support;
                    faded |= colors[i].a != alpha;
                    colors[i] = new Color(.009f,.009f,.012f,alpha);
                }
            }
        }

        // Keep the largest topology seen and draw only the visible prefix.
        void AddIndices(int n)
        {
            for (int row = 0; row < Rows-1; ++row)
            for (int col = 0; col < Columns-1; ++col)
            {
                int i = n+row*Columns+col;
                indices.Add(i); indices.Add(i+Columns); indices.Add(i+1);
                indices.Add(i+1); indices.Add(i+Columns); indices.Add(i+Columns+1);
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
            mesh.bounds = new Bounds(new Vector3(district.Width*.5f, 0, district.Height*.5f),
                new Vector3(district.Width+64, 80, district.Height+64));
        }
    }
}
