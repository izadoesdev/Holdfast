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
        public int[] vertices = null, faces = null, impact = null;

        // Shell.lay_upper emits left, right, front and rear slabs after the foundation.
        internal Rect Stairwell => Rect.MinMaxRect(floors[9],floors[23],floors[12],floors[26]);
    }

    // The art bake puts neighbouring triangles together. All instances of
    // a model share this tree, independent of the renderer and camera LOD.
    internal sealed class CoverMesh
    {
        internal readonly Vector3 Low,High;
        internal readonly CoverMesh Left,Right;
        internal readonly Vector3[] Triangles;
        readonly int[] impact;
        readonly int firstFace;
        internal CoverMaterial Material(int face) => impact==null ? CoverMaterial.None : (CoverMaterial)impact[firstFace+face];

        internal CoverMesh(CoverMesh shell,CoverMesh canopy)
        {
            Left=shell;
            Right=canopy;
            Low=Vector3.Min(shell.Low,canopy.Low);
            High=Vector3.Max(shell.High,canopy.High);
        }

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
            if (model.impact is {Length:>0}) impact=model.impact;
            firstFace=first;
            var v=model.vertices;
            Triangles=new Vector3[count*3];
            for (int i=0;i<Triangles.Length;i++)
            {
                int j=model.faces[first*3+i]*3;
                var p=new Vector3(v[j],v[j+1],v[j+2])*.001f;
                Triangles[i]=p;
                Low=Vector3.Min(Low,p);
                High=Vector3.Max(High,p);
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

        internal static CoverMesh ServiceCover(string model,Faction faction)
        {
            if (model!="Command") return Cover(model);
            // Two armies share the tent but build different roofs above it.
            string key=faction==Faction.Union ? "UnionCommand" : "FrontierCommand";
            if (scenery.TryGetValue(key,out var cover)) return cover;
            var roof=FieldView.ConstructionKit.CommandSurvey(faction);
            return scenery[key]=new CoverMesh(Cover(model),new CoverMesh(roof,0,roof.faces.Length/3));
        }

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
