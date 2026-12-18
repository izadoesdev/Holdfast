using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Art/streets.py cuts the windows from this same survey. Coordinates are
    // pairs of x,z on the existing lots, independent of scenery list order.
    [Serializable]
    internal sealed class BuildingPlan
    {
        public string name = null, label = null, lot = null, wall = null;
        public float x = 0, z = 0, top = 0, height = 0, display = 0;
        public bool upper = false, terrace = false, sliding = false;
        public Vector2 flue = default;
        public int[] alder = null, frost = null;
        public float[] SideWindows => lot=="Hangar" ? Architecture.Plans.longSides : Architecture.Plans.shortSides;
        public float Front => x*Architecture.Plans.front;
    }

    // Consecutive min/max xyz corners in the same model frame as Structure.ToLocal.
    [Serializable]
    internal sealed class Masonry
    {
        public string name = null;
        public float[] intact = null, damaged = null, floors = null, rooms = null, bags = null, boards = null;
        public int[] vertices = null, faces = null;

        // Shell.lay_upper emits left, right, front and rear slabs after the foundation.
        internal Rect Stairwell => Rect.MinMaxRect(floors[9],floors[23],floors[12],floors[26]);
    }

    // The art bake puts neighbouring triangles together. All instances of
    // a model share this tree, independent of the renderer and camera LOD.
    internal sealed class CoverMesh
    {
        internal readonly Vector3 Low,High;
        internal readonly CoverMesh Left,Right;
        internal readonly (Vector3 a,Vector3 b,Vector3 c,Vector3 normal)[] Triangles;

        internal CoverMesh(Masonry model,int first,int count)
        {
            if (count>8)
            {
                int half=count/2;
                Left=new CoverMesh(model,first,half);
                Right=new CoverMesh(model,first+half,count-half);
                Low=Vector3.Min(Left.Low,Right.Low);
                High=Vector3.Max(Left.High,Right.High);
                return;
            }
            Low=Vector3.positiveInfinity;
            High=Vector3.negativeInfinity;
            var v=model.vertices;
            Vector3 Vertex(int i)
            {
                int j=model.faces[i]*3;
                return new Vector3(v[j],v[j+1],v[j+2])*.001f;
            }
            Triangles=new (Vector3,Vector3,Vector3,Vector3)[count];
            for (int i=0;i<count;i++)
            {
                int j=(first+i)*3;
                var a=Vertex(j);
                var b=Vertex(j+1);
                var c=Vertex(j+2);
                Triangles[i]=(a,b,c,Vector3.Cross(b-a,c-a).normalized);
                Low=Vector3.Min(Low,Vector3.Min(a,Vector3.Min(b,c)));
                High=Vector3.Max(High,Vector3.Max(a,Vector3.Max(b,c)));
            }
        }
    }

    [Serializable]
    internal sealed class Architecture
    {
        public float front = 0;
        public float[] shortSides = null, longSides = null;
        public BuildingPlan[] buildings = null;

        [Serializable]
        sealed class Survey { public Masonry[] models = null; }

        static T Read<T>(TextAsset asset)
        {
#if SILTLINE_WATCH
            // Unity only registers the original record types at import.
            return Newtonsoft.Json.JsonConvert.DeserializeObject<T>(asset.text);
#else
            return JsonUtility.FromJson<T>(asset.text);
#endif
        }

        internal static readonly Architecture Plans=Read<Architecture>(Resources.Load<TextAsset>("Field/Architecture"));
        static readonly Dictionary<string,BuildingPlan> models=new();
        static readonly Dictionary<string,Masonry> shells=new();
        static readonly Dictionary<string,CoverMesh> scenery=new();
        static readonly Dictionary<Vector2Int,BuildingPlan> alder=new(), frost=new();

        static Architecture()
        {
            var survey=Resources.Load<TextAsset>("Field/Masonry");
            if (survey)
                foreach (var shell in Read<Survey>(survey).models)
                    if (shell.faces is {Length:>0}) scenery.Add(shell.name,new CoverMesh(shell,0,shell.faces.Length/3));
                    else shells.Add(shell.name,shell);
            else Debug.LogWarning("Masonry survey missing. Shots will use building bounds.");
            foreach (var plan in Plans.buildings)
            {
                models.Add(plan.name,plan);
                Place(alder,plan.alder,plan);
                Place(frost,plan.frost,plan);
            }
        }

        static void Place(Dictionary<Vector2Int,BuildingPlan> street,int[] plots,BuildingPlan plan)
        {
            for (int i=0;i<plots.Length;i+=2) street.Add(new Vector2Int(plots[i],plots[i+1]),plan);
        }

        internal static BuildingPlan Find(string model) =>
            model!=null && models.TryGetValue(model,out var plan) ? plan : null;

        internal static Masonry Shell(string model) => shells.TryGetValue(model,out var shell) ? shell : null;
        internal static CoverMesh Cover(string model) => scenery.TryGetValue(model,out var mesh) ? mesh : null;
        internal static CoverMesh Cover(Vale.Prop prop) => Cover(string.IsNullOrEmpty(prop.variety) ? prop.model : prop.variety);

        internal static void Populate(Vale map)
        {
            var plots=map.Winter ? frost : alder;
            foreach (ref var p in map.props.AsSpan())
            {
                if (p.model is not ("Farm" or "Mill" or "Barn" or "Hangar")) continue;
                if (plots.TryGetValue(Vector2Int.RoundToInt(p.Point),out var plan) && plan.lot==p.model)
                    p.model=plan.name;
            }
        }
    }
}
