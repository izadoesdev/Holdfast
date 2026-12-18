using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Art/streets.py cuts each model's windows from these same dimensions.
    [Serializable]
    internal sealed class BuildingPlan
    {
        public string name = null, label = null, lot = null, wall = null;
        public float x = 0, z = 0, top = 0, height = 0, display = 0;
        public bool upper = false, terrace = false, sliding = false;
        public Vector2 flue = default;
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
        public Vector2[] wallPath = null;
    }

    // The art bake puts neighbouring triangles together. All instances of
    // a model share this tree, independent of the renderer and camera LOD.
    internal sealed class CoverMesh
    {
        internal readonly (Vector3 low,Vector3 high,int next,int first,int end)[] Nodes;
        internal readonly (Vector3 a,Vector3 b,Vector3 c,Vector3 normal)[] Triangles;
        internal readonly Vector3 Low,High;
        internal readonly CoverMesh Shell;
        internal readonly Vector2[] WallPath;
        readonly int[] impact;
        internal CoverMaterial Material(int face) => impact==null ? CoverMaterial.None : (CoverMaterial)impact[face];

        internal CoverMesh(Masonry model,CoverMesh shell=null)
        {
            WallPath=model.wallPath;
            var v=model.vertices;
            Vector3 Vertex(int i)
            {
                int j=model.faces[i]*3;
                return new Vector3(v[j],v[j+1],v[j+2])*.001f;
            }
            Triangles=new (Vector3,Vector3,Vector3,Vector3)[model.faces.Length/3];
            // Preorder keeps the authored hit order. A missed box skips its entire subtree.
            var nodes=new List<(Vector3 low,Vector3 high,int next,int first,int end)>();
            int Build(int first,int end)
            {
                int here=nodes.Count;
                nodes.Add(default);
                if (end-first>8)
                {
                    int middle=(first+end)/2;
                    var left=nodes[Build(first,middle)];
                    var right=nodes[Build(middle,end)];
                    nodes[here]=(Vector3.Min(left.low,right.low),Vector3.Max(left.high,right.high),nodes.Count,0,0);
                }
                else
                {
                    var low=Vector3.positiveInfinity;
                    var high=Vector3.negativeInfinity;
                    for (int i=first;i<end;i++)
                    {
                        var a=Vertex(i*3);
                        var b=Vertex(i*3+1);
                        var c=Vertex(i*3+2);
                        Triangles[i]=(a,b,c,Vector3.Cross(b-a,c-a).normalized);
                        low=Vector3.Min(low,Vector3.Min(a,Vector3.Min(b,c)));
                        high=Vector3.Max(high,Vector3.Max(a,Vector3.Max(b,c)));
                    }
                    nodes[here]=(low,high,nodes.Count,first,end);
                }
                return here;
            }
            Build(0,Triangles.Length);
            Nodes=nodes.ToArray();
            if (model.impact is {Length:>0}) impact=model.impact;
            Shell=shell;
            Low=shell==null ? Nodes[0].low : Vector3.Min(shell.Low,Nodes[0].low);
            High=shell==null ? Nodes[0].high : Vector3.Max(shell.High,Nodes[0].high);
        }
    }

    [Serializable]
    internal sealed class Architecture
    {
        public float front = 0;
        public float[] shortSides = null, longSides = null;
        public BuildingPlan[] buildings = null;

        [Serializable]
        sealed class Survey
        {
            public Masonry[] models = null;
            public float[] stairwell = null;
            public int steps = 0;
        }

        internal static readonly Rect Stairwell;
        internal static readonly int Steps;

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

        static Architecture()
        {
            var survey=Resources.Load<TextAsset>("Field/Masonry");
            if (survey)
            {
                var data=Read<Survey>(survey);
                var well=data.stairwell;
                if (well is not {Length:4} || !(well[0]<well[2] && well[1]<well[3]) || data.steps<1)
                    throw new InvalidOperationException("Invalid stairwell in the masonry survey");
                Stairwell=Rect.MinMaxRect(well[0],well[1],well[2],well[3]);
                Steps=data.steps;
                foreach (var shell in data.models)
                    if (shell.faces is {Length:>0}) scenery.Add(shell.name,new CoverMesh(shell));
                    else shells.Add(shell.name,shell);
            }
            else Debug.LogWarning("Masonry survey missing. Shots will use building bounds.");
            foreach (var plan in Plans.buildings) models.Add(plan.name,plan);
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
            return scenery[key]=new CoverMesh(roof,Cover(model));
        }
    }
}
