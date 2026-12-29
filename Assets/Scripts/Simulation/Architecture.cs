using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Art/streets.py cuts each model's windows from these same dimensions.
    [Serializable]
    internal sealed class BuildingPlan
    {
        public string name = null, label = null, lot = null, wall = null, family = null;
        public float x = 0, z = 0, top = 0, height = 0, display = 0;
        public bool upper = false, terrace = false, sliding = false;
        public Vector2 flue = default;
        public float[] SideWindows => lot=="Hangar" ? Architecture.Plans.longSides : Architecture.Plans.shortSides;
        // Metres from the centre line, mirrored on either side of the door.
        public float[] frontBays = null, backBays = null;
        public float Front => frontBays[0];
    }

    // A place in the rubble, the way it looks and the climb up to it from open ground as x, z and height.
    [Serializable]
    internal struct Stand
    {
        public float x, z, foot, dx, dz;
        public float[] way;
    }

    // The FBX import turns a model's x over: from the survey of a house to the house as it is drawn, and back.
    internal static class DrawnFrame
    {
        internal static Vector2 Mirrored(this Vector2 p) => new(-p.x,p.y);
        internal static Vector3 Mirrored(this Vector3 p) => new(-p.x,p.y,p.z);
    }

    // Consecutive min/max xyz corners in the same model frame as Structure.ToLocal.
    [Serializable]
    internal sealed class Masonry
    {
        public string name = null;
        public float[] intact = null, damaged = null, floors = null, rooms = null, bags = null, boards = null;
        public float[] fallen = Array.Empty<float>(); // The heap of a collapsed house and what still stands in it.
        public Stand[] stands = Array.Empty<Stand>(); // Places behind the walls that are left.
        public float[] cover0 = Array.Empty<float>(), cover1 = Array.Empty<float>(); // Furniture that stops a bullet, per furnishing.
        public float[] screen0 = Array.Empty<float>(), screen1 = Array.Empty<float>(); // What only hides a man behind it.
        public float[] desertScreen0 = Array.Empty<float>(), desertScreen1 = Array.Empty<float>(); // The same in the desert version.
        public string[] underfoot = null, desertUnderfoot = null; // Per storey: boards, tile or screed.
        public int[] vertices = null, faces = null, impact = null;
        public Vector2[] wallPath = null;

        // A point for a sill or foot, a vertical interval for a doorway. Touching a face is clear.
        internal static bool Clear(float[] boxes,Vector2 at,float bottom,float top,float margin=0)
        {
            for (int i=0;boxes!=null && i<boxes.Length;i+=6)
                if (boxes[i+1]<top && boxes[i+4]>bottom && at.x>boxes[i]-margin && at.x<boxes[i+3]+margin &&
                    at.y>boxes[i+2]-margin && at.y<boxes[i+5]+margin) return false;
            return true;
        }

        // Sandbags in the windows of a fortified house, each .456 by .228 by .15 m.
        internal float Bags
        {
            get
            {
                float volume=0;
                for (int i=0;i<bags.Length;i+=6) volume+=(bags[i+3]-bags[i])*(bags[i+4]-bags[i+1])*(bags[i+5]-bags[i+2]);
                return volume/(.456f*.228f*.15f);
            }
        }
    }

    // The art bake puts neighbouring triangles together. All instances of
    // a model share this tree, independent of the renderer and camera LOD.
    internal sealed class CoverMesh
    {
        internal readonly (Vector3 low,Vector3 high,int next,int first,int end)[] Nodes,SightNodes;
        internal readonly int[] SightFaces,ShotLeaf;
        internal readonly (Vector3 a,Vector3 b,Vector3 c,Vector3 normal)[] Triangles;
        internal readonly Vector3 Low,High;
        internal readonly CoverMesh Shell;
        internal readonly Vector2[] WallPath;
        // What stands in the way of a hull, from the axles to the roof. A lamp's arm hangs clear above.
        internal readonly Rect Base;
        internal readonly List<(Vector2 a,Vector2 b,float height,float width)> WallSections;
        readonly int[] impact;
        // A tank breaks the low run at the open end of a wall and leaves the piers and the high part standing.
        internal const float LowWall=1.25f;
        internal readonly (Vector2 a,Vector2 b) LowRun;
        CoverMesh broken;
        // The wall without that run. Null when nothing of it is low enough to give way.
        internal CoverMesh Broken => LowRun.a==LowRun.b ? null : broken??=new CoverMesh(Break());
        internal CoverMaterial Material(int face) => impact==null ? CoverMaterial.None : (CoverMaterial)impact[face];

        // Only the finished trees outlive the survey. Reuse these buffers across models.
        internal sealed class Scratch
        {
            internal Vector3[] Vertices=Array.Empty<Vector3>(), Centers=Array.Empty<Vector3>();
            internal readonly List<(Vector3 low,Vector3 high,int next,int first,int end)> Nodes=new();
        }

        internal CoverMesh(Masonry model,CoverMesh shell=null,Scratch scratch=null)
        {
            WallPath=model.wallPath;
            var v=model.vertices;
            var faces=model.faces;
            scratch??=new Scratch();
            if (scratch.Vertices.Length<v.Length/3) scratch.Vertices=new Vector3[v.Length/3];
            var vertices=scratch.Vertices.AsSpan(0,v.Length/3);
            for (int i=0;i<v.Length;i+=3)
                vertices[i/3]=new Vector3(v[i],v[i+1],v[i+2])*.001f;
            Triangles=new (Vector3,Vector3,Vector3,Vector3)[faces.Length/3];
            SightFaces=new int[Triangles.Length];
            ShotLeaf=new int[Triangles.Length];
            if (scratch.Centers.Length<Triangles.Length) scratch.Centers=new Vector3[Triangles.Length];
            var centers=scratch.Centers;
            for (int i=0;i<Triangles.Length;i++)
            {
                var a=vertices[faces[i*3]];
                var b=vertices[faces[i*3+1]];
                var c=vertices[faces[i*3+2]];
                Triangles[i]=(a,b,c,Vector3.Cross(b-a,c-a).normalized);
                SightFaces[i]=i;
                // Both triangles of a rectangular panel share a bounds center.
                centers[i]=(Vector3.Min(a,Vector3.Min(b,c))+Vector3.Max(a,Vector3.Max(b,c)))*.5f;
            }
            // Shots need authored order for equal hits. Sight can group nearby
            // faces so a ray through a window skips the rest of the stall.
            int Split(int first,int end)
            {
                var low=centers[SightFaces[first]];
                var high=low;
                for (int i=first+1;i<end;i++)
                {
                    var center=centers[SightFaces[i]];
                    low=Vector3.Min(low,center);
                    high=Vector3.Max(high,center);
                }
                var span=high-low;
                span.y*=3; // Prefer height bands for near-horizontal ground sight lines.
                int axis=span.x>span.y ? 0 : 1;
                if (span.z>span[axis]) axis=2;
                float plane=(low[axis]+high[axis])*.5f;
                int middle=first;
                for (int i=first;i<end;i++)
                {
                    if (centers[SightFaces[i]][axis]>=plane) continue;
                    (SightFaces[i],SightFaces[middle])=(SightFaces[middle],SightFaces[i]);
                    middle++;
                }
                return middle==first || middle==end ? (first+end)/2 : middle;
            }
            var nodes=scratch.Nodes;
            nodes.Clear();
            int Build(int first,int end,bool sight)
            {
                int here=nodes.Count;
                nodes.Add(default);
                if (end-first>(sight ? 4 : 8))
                {
                    int middle=sight ? Split(first,end) : (first+end)/2;
                    var left=nodes[Build(first,middle,sight)];
                    var right=nodes[Build(middle,end,sight)];
                    nodes[here]=(Vector3.Min(left.low,right.low),Vector3.Max(left.high,right.high),nodes.Count,0,0);
                }
                else
                {
                    var low=Vector3.positiveInfinity;
                    var high=Vector3.negativeInfinity;
                    for (int i=first;i<end;i++)
                    {
                        var (a,b,c,_)=Triangles[sight ? SightFaces[i] : i];
                        if (!sight) ShotLeaf[i]=here;
                        else
                        {
                            // BeyondEdge allows a small negative signed area. Enclose
                            // those three extended half-planes even on narrow triangles.
                            float area=Vector3.Cross(b-a,c-a).magnitude;
                            if (area>0)
                            {
                                float scale=ShotPath.PanelMargin/area;
                                float u=scale*Mathf.Max(1,(b-c).magnitude);
                                float v=scale*Mathf.Max(1,(c-a).magnitude);
                                float w=scale*Mathf.Max(1,(a-b).magnitude);
                                (a,b,c)=(a+(a-b)*v+(a-c)*w,b+(b-c)*w+(b-a)*u,c+(c-a)*u+(c-b)*v);
                            }
                        }
                        low=Vector3.Min(low,Vector3.Min(a,Vector3.Min(b,c)));
                        high=Vector3.Max(high,Vector3.Max(a,Vector3.Max(b,c)));
                    }
                    nodes[here]=(low,high,nodes.Count,first,end);
                }
                return here;
            }
            Build(0,Triangles.Length,false);
            Nodes=nodes.ToArray();
            nodes.Clear();
            Build(0,Triangles.Length,true);
            SightNodes=nodes.ToArray();
            if (model.impact is {Length:>0}) impact=model.impact;
            Shell=shell;
            Low=shell==null ? Nodes[0].low : Vector3.Min(shell.Low,Nodes[0].low);
            High=shell==null ? Nodes[0].high : Vector3.Max(shell.High,Nodes[0].high);
            Base=Footprint(1);
            if (WallPath is { Length:>1 })
            {
                WallSections=new();
                for (int i=1;i<WallPath.Length;i++) Profile(WallPath[i-1],WallPath[i]);
                int low=WallSections.Count;
                while (low>0 && WallSections[low-1].height<=LowWall) low--;
                if (low>0 && low<WallSections.Count) LowRun=(WallSections[low].a,WallSections[^1].b);
            }
        }

        // The height a boot clears is in world metres. The same pile comes in several sizes.
        [LanLocal("Immutable model cross sections, cached by scale")]
        Dictionary<float,Rect> bases;
        internal Rect BaseAt(float scale)
        {
            if (scale==1) return Base;
            lock (this)
            {
                bases??=new();
                if (!bases.TryGetValue(scale,out var rect)) bases[scale]=rect=Footprint(scale);
                return rect;
            }
        }

        Rect Footprint(float scale)
        {
            float axle=Laws.RubbleStep/scale, roof=3/scale;
            var near=Vector2.positiveInfinity;
            var far=Vector2.negativeInfinity;
            foreach (var (a,b,c,_) in Triangles)
            {
                Edge(a,b);
                Edge(b,c);
                Edge(c,a);
            }
            return near.x<=far.x ? Rect.MinMaxRect(near.x,near.y,far.x,far.y) : default;

            void Edge(Vector3 a,Vector3 b)
            {
                if (a.y>b.y) (a,b)=(b,a);
                if (b.y<axle || a.y>roof) return;
                float rise=b.y-a.y;
                Corner(a.y<axle ? Vector3.Lerp(a,b,(axle-a.y)/rise) : a);
                Corner(b.y>roof ? Vector3.Lerp(a,b,(roof-a.y)/rise) : b);
            }
            void Corner(Vector3 at)
            {
                near=Vector2.Min(near,at.Ground());
                far=Vector2.Max(far,at.Ground());
            }
        }

        // Pull everything past the break back into the pier and drop the faces that close up.
        Masonry Break()
        {
            var axis=(LowRun.b-LowRun.a).normalized;
            var vertices=new List<int>();
            foreach (var (a,b,c,_) in Triangles)
            {
                var (p,q,r)=(Pull(a),Pull(b),Pull(c));
                if (Vector3.Cross(q-p,r-p).sqrMagnitude<1e-10f) continue;
                foreach (var v in stackalloc[]{p,q,r})
                {
                    vertices.Add(Mathf.RoundToInt(v.x*1000));
                    vertices.Add(Mathf.RoundToInt(v.y*1000));
                    vertices.Add(Mathf.RoundToInt(v.z*1000));
                }
            }
            var faces=new int[vertices.Count/3];
            for (int i=0;i<faces.Length;i++) faces[i]=i;
            var path=(Vector2[])WallPath.Clone();
            path[^1]=LowRun.a;
            return new Masonry { vertices=vertices.ToArray(),faces=faces,wallPath=path };

            Vector3 Pull(Vector3 v)
            {
                float past=Vector2.Dot(v.Ground()-LowRun.a,axis);
                return past>0 ? v-(axis*past).World(0) : v;
            }
        }

        // A single run of masonry can have a tall pier and a low return.
        // Split at the ends of the actual faces, once per model.
        void Profile(Vector2 start,Vector2 end)
        {
            var axis=(end-start).normalized;
            var normal=Vector2.Perpendicular(axis);
            float length=(end-start).magnitude;
            var cuts=new SortedSet<float> { 0,length };
            var panels=new List<(float lo,float hi,float top,float half)>();
            foreach (var (a,b,c,_) in Triangles)
            {
                float top=Mathf.Max(a.y,Mathf.Max(b.y,c.y));
                if (top<=.55f) continue; // Foundation below the knee, clear of the crest.
                float Along(Vector3 p) => Vector2.Dot(p.Ground()-start,axis);
                float Side(Vector3 p) => Mathf.Abs(Vector2.Dot(p.Ground()-start,normal));
                float lo=Mathf.Max(0,Mathf.Min(Along(a),Mathf.Min(Along(b),Along(c))));
                float hi=Mathf.Min(length,Mathf.Max(Along(a),Mathf.Max(Along(b),Along(c))));
                float half=Mathf.Max(Side(a),Mathf.Max(Side(b),Side(c)));
                if (lo>=hi || half>.6f) continue;
                panels.Add((lo,hi,top,half));
                cuts.Add(lo);
                cuts.Add(hi);
            }
            float previous=0;
            foreach (float cut in cuts)
            {
                if (cut==0) continue;
                float height=0,width=0;
                foreach (var panel in panels)
                    if (panel.lo<cut && panel.hi>previous)
                    {
                        height=Mathf.Max(height,panel.top);
                        width=Mathf.Max(width,2*panel.half);
                    }
                var a=start+axis*previous;
                var b=start+axis*cut;
                int last=WallSections.Count-1;
                if (previous>0 && WallSections[last].height==height && WallSections[last].width==width)
                    WallSections[last]=(WallSections[last].a,b,height,width);
                else WallSections.Add((a,b,height,width));
                previous=cut;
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

        internal static readonly Architecture Plans=Read<Architecture>(RuleData.Text("Field/Architecture"));
        static readonly Dictionary<string,BuildingPlan> models=new();
        static readonly Dictionary<string,Masonry> shells=new();
        static readonly Dictionary<string,CoverMesh> scenery=new();

        static Architecture()
        {
            var survey=RuleData.Text("Field/Masonry");
            if (survey)
            {
                var data=Read<Survey>(survey);
                var well=data.stairwell;
                if (well is not {Length:4} || !(well[0]<well[2] && well[1]<well[3]) || data.steps<1)
                    throw new InvalidOperationException("Invalid stairwell in the masonry survey");
                Stairwell=Rect.MinMaxRect(well[0],well[1],well[2],well[3]);
                Steps=data.steps;
                var scratch=new CoverMesh.Scratch();
                foreach (var shell in data.models)
                    if (shell.faces is {Length:>0}) scenery.Add(shell.name,new CoverMesh(shell,scratch:scratch));
                    else shells.Add(shell.name,shell);
            }
            else Debug.LogWarning("Masonry survey missing. Shots will use building bounds.");
            foreach (var plan in Plans.buildings)
            {
                if (plan.frontBays is not { Length:>0 }) plan.frontBays=new[]{plan.x*Plans.front};
                if (plan.backBays is not { Length:>0 }) plan.backBays=new[]{plan.Front};
                models.Add(plan.name,plan);
            }
        }

        // A cubic metre standing on the ground, for whatever is a plain block of any size.
        internal static readonly CoverMesh Block=new(new Masonry
        {
            vertices=new[]{ -500,0,-500, 500,0,-500, 500,0,500, -500,0,500, -500,1000,-500, 500,1000,-500, 500,1000,500, -500,1000,500 },
            faces=new[]{ 0,1,2, 0,2,3, 4,6,5, 4,7,6, 0,5,1, 0,4,5, 2,7,3, 2,6,7, 0,3,7, 0,7,4, 1,5,6, 1,6,2 }
        });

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
            var roof=CommandRoof.Survey(faction);
            return scenery[key]=new CoverMesh(roof,Cover(model));
        }
    }
}
