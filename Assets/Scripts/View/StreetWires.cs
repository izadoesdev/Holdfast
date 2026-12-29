using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The wires between the poles of a street and from there to the houses. For the eye alone: nothing in a
        // battle is stopped by them. They go with the pole or the house they hang from.
        sealed class StreetWires
        {
            const int Block=256, Steps=8;
            // Four bare aluminium wires of 50 mm² ("Ant", BS 215: 9.3 mm across, 145 g/m) and a black twin cable to each house.
            const float Conductor=.00465f, ConductorWeight=.145f, Aluminium=.24f, Cable=.006f, CableWeight=.15f, Rubber=.035f;
            // Farther apart two poles belong to different lines. A house is fed from a pole across the street at most.
            const float LongestSpan=46, LongestDrop=24;
            static readonly Vector2[] Seats={ new(-.8f,8.78f), new(.8f,8.78f), new(-.8f,7.98f), new(.8f,7.98f) };

            readonly struct Span
            {
                internal readonly int A,B; // the poles, or a pole and a house
                internal readonly bool House;
                internal Span(int a,int b,bool house) => (A,B,House)=(a,b,house);
            }

            sealed class Patch
            {
                internal readonly List<Span> Spans=new();
                internal Mesh Mesh;
                internal int Hanging;
            }

            readonly Battlefield map;
            readonly List<Vale.Prop> poles=new();
            readonly HashSet<Vector2> gone=new();
            readonly List<Patch> patches=new();
            readonly Material paint;
            readonly List<Vector3> points=new(), runs=new(), sides=new();
            readonly List<int> faces=new();
            int cleared, turn;

            internal StreetWires(Battlefield map,Transform district)
            {
                this.map=map;
                foreach (var prop in map.Layout.props)
                    if (prop.variety is "PowerPole" or "PowerPoleTransformer") poles.Add(prop);
                if (poles.Count==0) return;
                paint=new Material(Resources.Load<Shader>("Field/Wire"));
                var places=new Dictionary<Vector2Int,Patch>();
                void Hang(Span span)
                {
                    var key=Vector2Int.FloorToInt(poles[span.A].Point/Block);
                    if (!places.TryGetValue(key,out var patch))
                    {
                        places.Add(key,patch=new Patch { Mesh=new Mesh { name=$"Wires {key.x}/{key.y}" },Hanging=-1 });
                        patches.Add(patch);
                        AttachMesh(district,patch.Mesh,paint).shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    patch.Spans.Add(span);
                }
                // The survey lists the poles of a street in the order they stand (Art/city_streets.py).
                for (int i=1;i<poles.Count;i++)
                {
                    var run=poles[i].Point-poles[i-1].Point;
                    if (run.magnitude<LongestSpan && Along(poles[i-1],run) && Along(poles[i],run)) Hang(new(i-1,i,false));
                }
                var lots=new Dictionary<Vector2Int,List<int>>();
                for (int i=0;i<poles.Count;i++)
                {
                    var lot=Vector2Int.FloorToInt(poles[i].Point/LongestDrop);
                    if (!lots.TryGetValue(lot,out var there)) lots.Add(lot,there=new());
                    there.Add(i);
                }
                foreach (var house in map.Structures)
                {
                    int best=-1;
                    float near=LongestDrop*LongestDrop;
                    var home=Vector2Int.FloorToInt(house.Door/LongestDrop);
                    for (int k=0;k<9;k++)
                    {
                        if (!lots.TryGetValue(home+new Vector2Int(k%3-1,k/3-1),out var there)) continue;
                        foreach (int i in there)
                        {
                            float apart=(poles[i].Point-house.Door).sqrMagnitude;
                            if (apart<near || apart==near && i<best) (best,near)=(i,apart);
                        }
                    }
                    if (best>=0) Hang(new(best,house.Id,true));
                }

                static bool Along(Vale.Prop pole,Vector2 run) =>
                    Mathf.Abs(Vector2.Dot(Across(pole),run))<.77f*run.magnitude;
            }

            // Strings the whole town while a battle loads, a patch at a time.
            internal IEnumerable<object> String()
            {
                for (int i=0;i<patches.Count;i++)
                {
                    Refresh();
                    yield return null;
                }
            }

            static Vector2 Across(Vale.Prop pole) => (BattleMath.Yaw(pole.yaw)*Vector3.right).Ground();

            // One patch a frame is soon enough for a wire to come down.
            internal void Refresh()
            {
                if (patches.Count==0) return;
                for (;cleared<map.Cleared.Count;cleared++) gone.Add(map.Cleared[cleared].prop.Point);
                var patch=patches[turn++%patches.Count];
                int hanging=0;
                foreach (var span in patch.Spans) if (Up(span)) ++hanging;
                if (hanging==patch.Hanging) return;
                patch.Hanging=hanging;
                points.Clear(); runs.Clear(); sides.Clear(); faces.Clear();
                foreach (var span in patch.Spans)
                    if (Up(span))
                        if (span.House) Drop(poles[span.A],map.Structures[span.B]);
                        else Street(poles[span.A],poles[span.B]);
                patch.Mesh.Clear();
                patch.Mesh.indexFormat=points.Count>65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                patch.Mesh.SetVertices(points);
                patch.Mesh.SetNormals(runs);
                patch.Mesh.SetUVs(0,sides);
                patch.Mesh.SetTriangles(faces,0);
            }

            bool Up(Span span) => !gone.Contains(poles[span.A].Point) &&
                (span.House ? !map.Structures[span.B].Collapsed : !gone.Contains(poles[span.B].Point));

            Vector3 Seat(Vale.Prop pole,Vector2 seat) =>
                (pole.Point+Across(pole)*seat.x).World(map.Natural(pole.Point)+seat.y);

            void Street(Vale.Prop a,Vale.Prop b)
            {
                // Keep each wire on its own side where the next pole stands turned about.
                float side=Vector2.Dot(Across(a),Across(b))<0 ? -1 : 1;
                for (int i=0;i<Seats.Length;i++)
                    // Pulled up to 1.3 kN when new, a sixth of what they bear. Old ones have crept.
                    Wire(Seat(a,Seats[i]),Seat(b,new(side*Seats[i].x,Seats[i].y)),ConductorWeight,
                        Mathf.Lerp(350,1300,Chance(a.Point+Seats[i])),Conductor,Aluminium);
            }

            void Drop(Vale.Prop pole,Structure house)
            {
                // It ends over the lamp beside the front door.
                var across=Vector2.Perpendicular(house.Door-house.Doorway).normalized;
                var end=(Vector2.Lerp(house.Doorway,house.Door,.4f)+across*(house.DoorHalfWidth+.4f))
                    .World(map.Natural(house.Center)+house.Floor+2.85f);
                float side=Vector2.Dot(Across(pole),end.Ground()-pole.Point)<0 ? -.8f : .8f;
                Wire(Seat(pole,new(side,7.98f)),end,CableWeight,Mathf.Lerp(70,260,Chance(house.Center)),Cable,Rubber);
            }

            static float Chance(Vector2 at) => Mathf.Repeat(Mathf.Sin(Vector2.Dot(at,new(12.9898f,78.233f)))*4375.85f,1);

            // A wire held at both ends hangs w L² / 8T lower in the middle than the straight line between them.
            void Wire(Vector3 a,Vector3 b,float weight,float tension,float radius,float shade)
            {
                float span=(b-a).Ground().magnitude, sag=weight*Shell.Gravity*span*span/(8*tension);
                int first=points.Count;
                for (int i=0;i<=Steps;i++)
                {
                    float t=(float)i/Steps;
                    var at=Vector3.Lerp(a,b,t)+Vector3.down*(4*sag*t*(1-t));
                    var run=(b-a+Vector3.down*(4*sag*(1-2*t))).normalized;
                    for (int side=-1;side<=1;side+=2)
                    {
                        points.Add(at);
                        runs.Add(run);
                        sides.Add(new(side,radius,shade));
                    }
                    if (i==0) continue;
                    int n=first+2*i;
                    faces.Add(n-2); faces.Add(n-1); faces.Add(n);
                    faces.Add(n); faces.Add(n-1); faces.Add(n+1);
                }
            }

            internal void Clear()
            {
                foreach (var patch in patches) Object.Destroy(patch.Mesh);
                if (paint) Object.Destroy(paint);
            }
        }
        StreetWires wires;
    }
}
