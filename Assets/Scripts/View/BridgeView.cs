using UnityEngine;
using System.Collections.Generic;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal enum BridgePart { Banks, Stakes, Girder, Joint, Split, Wreck, Charge }
        sealed class CrossingView
        {
            internal MeshRenderer Banks,Near,Far,Joint,Split,Wreck,Charge,Shadow;
            internal (bool open,bool temporary,bool split,int fellAt,bool wired) State;
            internal bool Landed,Splashed;
        }
        CrossingView[] crossings;

        MeshRenderer BridgePiece(BridgePart part,Vector3 at,Quaternion rotation)
        {
            if (!districtMeshes.TryGetValue((null,(int)part),out var mesh))
            {
                mesh=BridgeMesh(kit,part);
                districtMeshes.Add((null,(int)part),mesh);
            }
            var piece=AttachMesh(root,mesh,WorksPaint);
            piece.SetShaderUserValue(Scenery);
            piece.transform.SetPositionAndRotation(at,rotation);
            return piece;
        }

        Material riverPaint;
        Mesh riverMesh;
        Landscape.Kind bulrush;
        readonly Plane[] reedPlanes=new Plane[6];
        readonly List<(Bounds bounds,List<Matrix4x4> poses)> reedBeds=new();
        Matrix4x4[] visibleReeds;
        MaterialPropertyBlock straw;
        Texture2D riverCourses,riverNoise;
        int reflectedRevision=-1;
        const float PierOffset=.6f, PierWidth=1.1f;

        IEnumerable<object> Water(Transform district)
        {
            var map=game.Map;
            float level=map.WaterLevel;
            Shader.SetGlobalFloat("_WaterLevel",float.IsNegativeInfinity(level) ? -100000 : level);
            if (float.IsNegativeInfinity(level)) yield break;
            const int size=256;
            var course=FieldGame.Beside(() =>
            {
                var surface=RiverSurface(map,land.Beyond.Height);
                var stands=new Dictionary<(int,int),List<Matrix4x4>>();
                foreach (var (root,yaw,scale) in Reeds(map,surface.points,surface.flow))
                {
                    var cell=((int)root.x/16,(int)root.z/16);
                    if (!stands.TryGetValue(cell,out var poses)) stands[cell]=poses=new();
                    var tilt=map.Layout.Land.Snows ? 45*scale : 0;
                    poses.Add(Matrix4x4.TRS(root,Quaternion.Euler(tilt,yaw,0),Vector3.one*scale));
                }
                // Two independent lattice values per texel, shared by moving waves and silt.
                var lattice=new byte[size*size*2];
                for (int i=0;i<lattice.Length;i++) lattice[i]=(byte)(256*TrenchBanks.Roll(73,i));
                return (surface,stands,lattice);
            });
            while (!course.IsCompleted) yield return null;
            var ((points,flow,faces),beds,noise)=course.GetAwaiter().GetResult();
            riverMesh=new Mesh { name="River",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32 };
            riverMesh.SetVertices(points);
            riverMesh.SetUVs(0,flow);
            riverMesh.SetTriangles(faces,0);
            riverMesh.UploadMeshData(true);
            riverPaint=new Material(Resources.Load<Shader>("Field/River"));
            riverNoise=new Texture2D(size,size,TextureFormat.RG16,false,true) { name="River noise" };
            riverNoise.SetPixelData(noise,0);
            riverNoise.Apply(false,true);
            riverPaint.SetTexture("_RiverNoise",riverNoise);
            riverPaint.SetFloat("_Ice",map.Layout.Id==District.Rimewater ? 1 : 0);
            var wind=Battlefield.Breeze.normalized;
            riverPaint.SetVector("_RiverWind",new Vector4(wind.x,wind.z,Battlefield.Breeze.magnitude,0));
            riverPaint.SetFloat("_PierOffset",PierOffset);
            riverPaint.SetFloat("_PierWidth",PierWidth);
            var renderer=AttachMesh(district,riverMesh,riverPaint);
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            int count=0;
            foreach (var poses in beds.Values) count+=poses.Count;
            if (count==0) yield break;
            bulrush=new Landscape.Kind("Tuft","Bulrush");
            if (map.Layout.Land.Snows)
            {
                straw=new MaterialPropertyBlock();
                straw.SetVector("_Drought",new Vector4(1.4f,1,.67f,1));
            }
            else straw=null;
            visibleReeds=new Matrix4x4[count];
            foreach (var poses in beds.Values)
            {
                var bounds=new Bounds(poses[0].GetColumn(3),Vector3.zero);
                foreach (var pose in poses) bounds.Encapsulate((Vector3)pose.GetColumn(3));
                bounds.Expand(2*1.35f*(bulrush.Mesh.bounds.extents.magnitude+bulrush.Mesh.bounds.center.magnitude));
                reedBeds.Add((bounds,poses));
            }
        }

        void DrawReeds()
        {
            GeometryUtility.CalculateFrustumPlanes(displayed,reedPlanes);
            var ray=Landscape.LightRay;
            int count=0;
            foreach (var (bounds,poses) in reedBeds)
            {
                var reach=bounds;
                reach.Encapsulate(new Bounds(bounds.center+ray*(bounds.extents.y/Mathf.Max(.15f,-ray.y)),bounds.size));
                if (!GeometryUtility.TestPlanesAABB(reedPlanes,reach)) continue;
                poses.CopyTo(visibleReeds,count);
                count+=poses.Count;
            }
            Landscape.DrawInstances(new RenderParams(bulrush.Material) { matProps=straw,
                camera=displayed,receiveShadows=true,shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On
            },bulrush.Mesh,visibleReeds,count);
        }

        // One row per straight reach. The first two texels give the world frame and
        // dimensions. Each metre then names its actual span and nearest support.
        internal static Color[] RiverRows(Battlefield map,out int width,out int rows)
        {
            width=2;
            rows=0;
            foreach (var deck in map.Layout.river.decks)
                for (int i=1;i<deck.course.Length;i++)
                {
                    width=Mathf.Max(width,2+Mathf.CeilToInt((deck.course[i]-deck.course[i-1]).magnitude));
                    rows++;
                }
            var data=new Color[width*rows];
            int row=0,index=0;
            foreach (var deck in map.Layout.river.decks)
                for (int i=1;i<deck.course.Length;i++,row+=width)
                {
                    var a=deck.course[i-1];
                    var run=deck.course[i]-a;
                    if (run==Vector2.zero) continue;
                    var axis=run.normalized;
                    float length=run.magnitude;
                    data[row]=new Color(a.x,a.y,axis.x,axis.y);
                    data[row+1]=new Color(length,deck.width*.5f,deck.height-map.WaterLevel,deck.truss ? 1 : 0);
                    int x=0;
                    while (index<map.Bridges.Count)
                    {
                        var span=map.Bridges[index++];
                        float left=Vector2.Dot(span.A-a,axis),right=Vector2.Dot(span.B-a,axis);
                        bool last=span.B==deck.course[i];
                        var sample=new Color(left,right,span.Open ? 1 : 0,span.Temporary ? 0 : 1);
                        while (x<length && (last || x+.5f<right)) data[row+2+x++]=sample;
                        if (last) break;
                    }
                }
            return data;
        }

        internal static IEnumerable<(Vector3 root,float yaw,float scale)> Reeds(Battlefield map,List<Vector3> points,List<Vector4> flow)
        {
            for (int i=0;i<points.Count;i++)
            {
                var p=points[i].Ground();
                if (Mathf.Abs(flow[i].z)>.6f || !map.Size.Inside(p,1)) continue;
                float stand=TrenchBanks.Roll(71,(int)p.x/12,(int)p.y/12);
                if (stand<(map.Layout.Land.Snows ? .85f : .3f)) continue;
                float fringe=.15f+.15f*TrenchBanks.Roll(72,(int)p.x/3,(int)p.y/3);
                uint seed=TrenchBanks.Hash(p);
                // Each half-metre clump already has seven sprays with lit backs.
                for (int j=0;j<(map.Layout.Land.Snows ? 1 : 4);j++)
                {
                    var jitter=new Vector2(TrenchBanks.Roll(seed,j),TrenchBanks.Roll(seed,j,1));
                    var at=p+(new Vector2(j%2,j/2)+jitter-Vector2.one)*.5f;
                    float bed=map.Bed(at);
                    if (Mathf.Abs(map.WaterLevel-bed-.1f)>fringe || map.Bridge(at) || map.Paved(at)) continue;
                    yield return (at.World(bed),360*TrenchBanks.Roll(seed,j,2),.85f+.5f*TrenchBanks.Roll(seed,j,3));
                }
            }
        }

        internal sealed class Channel
        {
            public float west,east,shift;
            public bool enclosed;
            public Channel south,north;
            public Vector2 velocity;
            public float Gradient => velocity.x/velocity.y;
            public float Overlap(Channel other) => other==null ? 0 :
                Mathf.Min(east,other.east)-Mathf.Max(west,other.west);
        }

        internal static Channel ChannelAt(List<Channel> row,float east)
        {
            Channel nearest=null;
            foreach (var arm in row)
            {
                if (nearest!=null && east<(nearest.east+arm.west)*.5f) break;
                nearest=arm;
            }
            return nearest;
        }

        internal static List<Channel>[] RiverCurrent(Battlefield map)
        {
            var rows=new List<Channel>[map.Height+1];
            var edges=new List<float>();
            var enclosed=new HashSet<RiverSurvey.Water>();
            foreach (var pool in map.Layout.river.water)
                if (System.Array.TrueForAll(pool.bank,p=>p.x>0 && p.x<map.Width && p.y>0 && p.y<map.Height))
                    enclosed.Add(pool);
            for (int z=0;z<=map.Height;z++)
            {
                var row=rows[z]=new();
                foreach (var pool in map.Layout.river.water)
                {
                    // The outer banks describe one current on both sides of an island.
                    edges.Clear();
                    map.BankEdges(pool.bank,z,edges);
                    edges.Sort();
                    for (int i=1;i<edges.Count;i+=2)
                    {
                        if (edges[i]<=edges[i-1]) continue;
                        var arm=new Channel { west=edges[i-1],east=edges[i],enclosed=enclosed.Contains(pool) };
                        row.Add(arm);
                        if (z==0) continue;
                        foreach (var prev in rows[z-1])
                        {
                            float overlap=arm.Overlap(prev);
                            if (overlap>arm.Overlap(arm.south)) arm.south=prev;
                            if (overlap>prev.Overlap(prev.north)) prev.north=arm;
                        }
                    }
                }
                row.Sort((a,b)=>a.west.CompareTo(b.west));
            }
            // Use one mean width down the reach. The first few metres at a
            // tapered tip alone can point the opposite way to the channel.
            var reach=new List<Channel>();
            foreach (var row in rows)
            foreach (var start in row)
            {
                if (start.south?.north==start) continue;
                reach.Clear();
                double total=0;
                for (var part=start;part!=null;part=part.north?.south==part ? part.north : null)
                {
                    reach.Add(part);
                    total+=part.east-part.west;
                }
                double radius=total/(2*reach.Count);
                int half=(int)radius;
                for (int z=0;z<reach.Count;z++)
                {
                    double weight=0,x=0,y=0,xy=0,yy=0;
                    for (int i=Mathf.Max(0,z-half);i<=Mathf.Min(reach.Count-1,z+half);i++)
                    {
                        var part=reach[i];
                        int d=i-z;
                        double w=(radius-Mathf.Abs(d))*(part.east-part.west);
                        double mid=(part.west+part.east)*.5;
                        weight+=w;
                        x+=w*mid;
                        y+=w*d;
                        xy+=w*d*mid;
                        yy+=w*d*d;
                    }
                    double spread=weight*yy-y*y;
                    reach[z].velocity=spread>0 ? new Vector2((float)((x*y-weight*xy)/spread),-1).normalized : Vector2.down;
                }
            }
            foreach (var row in rows)
            foreach (var arm in row)
            {
                if (arm.south==null) continue;
                // A branch leaves the fork tangent to the shared stream and
                // turns onto its own line over half its opening width.
                if (arm.south.north!=arm)
                {
                    float radius=(arm.east-arm.west)*.5f;
                    var part=arm;
                    for (int d=0;d<radius && part!=null;d++)
                    {
                        part.velocity=Vector2.Lerp(arm.south.velocity,part.velocity,d/radius).normalized;
                        part=part.north?.south==part ? part.north : null;
                    }
                }
                arm.shift=arm.south.shift+.5f*(arm.south.Gradient+arm.Gradient);
            }
            return rows;
        }

        internal static (List<Vector3> points,List<Vector4> flow,List<int> faces) RiverSurface(Battlefield map,System.Func<Vector2,float> beyond)
        {
            float level=map.WaterLevel;
            var points=new List<Vector3>();
            var flow=new List<Vector4>();
            var faces=new List<int>();
            // Both strips use the very same edge. Independent long quads left
            // T-junctions where a wide reach met a narrower one.
            int step=Landscape.Country.Step(map);
            int rim=Landscape.Country.Reach(map)/step;
            int width=map.Width+2*rim,height=map.Height+2*rim;
            var row=new (float depth,int index,bool flat)[width+1];
            var next=new (float depth,int index,bool flat)[row.Length];
            var current=RiverCurrent(map);
            Fill(row,0);
            for (int z=0;z<height;z++)
            {
                Fill(next,z+1);
                int a=-1,b=-1;
                for (int x=0;x<width;x++)
                {
                    if (row[x].depth<=0 && next[x].depth<=0 && row[x+1].depth<=0 && next[x+1].depth<=0)
                    {
                        a=b=-1;
                        continue;
                    }
                    if (a<0) a=Vertex(ref row[x],x,z);
                    if (b<0) b=Vertex(ref next[x],x,z+1);
                    // Join the two rows independently so both strips share every edge.
                    if (Keep(next,x+1))
                    {
                        int c=Vertex(ref next[x+1],x+1,z+1);
                        faces.Add(a); faces.Add(b); faces.Add(c);
                        b=c;
                    }
                    if (Keep(row,x+1))
                    {
                        int d=Vertex(ref row[x+1],x+1,z);
                        faces.Add(a); faces.Add(b); faces.Add(d);
                        a=d;
                    }
                }
                (row,next)=(next,row);
            }
            return (points,flow,faces);

            // Keep shared edges on the metre grid, then use the outer survey spacing.
            int Metres(int index,int extent)
            {
                int at=index-rim;
                int edge=Mathf.Clamp(at,0,extent);
                return edge+(at-edge)*step;
            }

            void Fill((float depth,int index,bool flat)[] line,int z)
            {
                int north=Metres(z,map.Height);
                for (int x=0;x<=width;x++)
                {
                    int east=Metres(x,map.Width);
                    var at=new Vector2(east,north);
                    bool outside=east<0 || east>map.Width || north<0 || north>map.Height;
                    float bed=outside ? beyond(at) : map.Bed(at);
                    bool flat=level-bed>.6f && (outside
                        ? beyond(at-Vector2.up*step)==bed && beyond(at+Vector2.up*step)==bed
                        : map.Bed(at-Vector2.up)==bed && map.Bed(at+Vector2.up)==bed);
                    line[x]=(level-bed,-1,flat);
                }
            }
            // Only collapse constant depth and current. Retain every possible reed root.
            static bool Keep((float depth,int index,bool flat)[] line,int x) =>
                x==line.Length-1 || !line[x].flat || !line[x-1].flat || !line[x+1].flat ||
                line[x].depth!=line[x-1].depth || line[x].depth!=line[x+1].depth;

            int Vertex(ref (float depth,int index,bool flat) cell,int x,int z)
            {
                if (cell.index>=0) return cell.index;
                cell.index=points.Count;
                int north=Metres(z,map.Height);
                points.Add(new Vector3(Metres(x,map.Width),level,north));
                int sample=Mathf.Clamp(north,0,map.Height);
                var arm=ChannelAt(current[sample],points[cell.index].x);
                float shift=arm==null ? 0 : arm.shift+(north-sample)*arm.Gradient;
                var velocity=arm?.enclosed==true ? Vector2.zero : (arm?.velocity ?? Vector2.down)*Mathf.Sqrt(Mathf.Clamp01(cell.depth/map.Layout.river.water[0].depth));
                flow.Add(new Vector4(velocity.x,velocity.y,cell.depth,points[cell.index].x-shift));
                return cell.index;
            }
        }

        // Only the driving face uses the street survey. Leave the underside and kerbs concrete.
        internal static int RoadFace(Blockwork span)
        {
            for (int i=0;i<span.Points.Count;i+=4)
                if (span.Normals[i]==Vector3.up && span.Points[i].y==0) return i;
            throw new System.InvalidOperationException("Bridge slab has no driving face");
        }

        // Blockwork.Solid repeats each corner for three surface normals. Shadows
        // need just the eight corners, with the same open gaps between beams.
        static readonly int[] boxCorners={0,1,2,3,4,5,6,7,1,4,7,2,5,0,3,6,3,2,7,6,5,4,1,0};
        internal static (List<Vector3> points,List<int> faces) SpanShadow(Blockwork kit)
        {
            var points=new List<Vector3>(kit.Points.Count/3);
            for (int i=0;i<kit.Points.Count;i+=Blockwork.Corners)
                for (int j=0;j<8;j++) points.Add(kit.Points[i+j]);
            kit.Indices.Clear();
            kit.Fill(0,kit.Points.Count);
            for (int i=0;i<kit.Indices.Count;i++)
            {
                int v=kit.Indices[i];
                kit.Indices[i]=v/Blockwork.Corners*8+boxCorners[v%Blockwork.Corners];
            }
            return (points,kit.Indices);
        }

        MeshRenderer RiverPiece(BridgeSpan span,bool pier,Vector3 at,Quaternion turn)
        {
            kit.Start();
            if (pier)
            {
                float height=at.y-game.Map.Bed(span.A);
                kit.Block(0,Tile.Concrete,0,-.65f,0,span.HalfWidth*2,.6f,1.2f);
                for (int side=-1;side<=1;side+=2)
                    kit.Block(0,Tile.Concrete,side*span.HalfWidth*PierOffset,-height*.5f,0,PierWidth,height,1.2f);
            }
            else span.Build(kit);
            Mesh mesh;
            if (pier) mesh=Bake(kit,"Bridge pier");
            else
            {
                int road=RoadFace(kit);
                mesh=new Mesh { name="Road span",subMeshCount=2 };
                Corners(kit,mesh);
                mesh.colors32=new Color32[kit.Points.Count]; // Undisturbed ground mask.
                kit.Indices.Clear();
                kit.Fill(0,road);
                kit.Fill(road+4,kit.Points.Count);
                mesh.SetTriangles(kit.Indices,0);
                kit.Indices.Clear();
                kit.Fill(road,road+4);
                mesh.SetTriangles(kit.Indices,1);
            }
            districtMeshes.Add((null,~(span.Id*2+(pier ? 1 : 0))),mesh);
            var renderer=AttachMesh(root,mesh,WorksPaint);
            if (!pier)
            {
                renderer.sharedMaterials=new[]{WorksPaint,land.StreetSurface};
                var (points,faces)=SpanShadow(kit);
                var shadow=new Mesh { name="Span shadow" };
                shadow.SetVertices(points);
                shadow.SetTriangles(faces,0);
                shadow.RecalculateNormals();
                districtMeshes.Add((mesh,0),shadow);
                var caster=AttachMesh(renderer.transform,shadow,WorksPaint);
                caster.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                crossings[span.Id].Shadow=caster;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            renderer.SetShaderUserValue(Scenery | (span.River.truss && !pier ? 1u : 0u));
            renderer.transform.SetPositionAndRotation(at,turn);
            return renderer;
        }

        void DrawBridge()
        {
            if (bulrush!=null) DrawReeds();
            if (riverPaint)
            {
                riverPaint.SetFloat("_RiverTime",(game.Ticks+tickFraction)*Skirmish.Step);
                if (reflectedRevision!=game.Map.BridgeRevision)
                {
                    var data=RiverRows(game.Map,out int width,out int rows);
                    if (rows>0)
                    {
                        if (!riverCourses) riverCourses=new Texture2D(width,rows,TextureFormat.RGBAFloat,false,true);
                        riverCourses.SetPixels(data);
                        riverCourses.Apply(false);
                        riverPaint.SetTexture("_Courses",riverCourses);
                    }
                    riverPaint.SetFloat("_CourseCount",rows);
                    reflectedRevision=game.Map.BridgeRevision;
                }
            }
            if (game.Map.Bridges.Count==0) return;
            crossings??=new CrossingView[game.Map.Bridges.Count];
            foreach (var span in game.Map.Bridges)
            {
                var view=crossings[span.Id];
                bool wired=span.Fuse>0 && (span.ArmedBy==game.Viewer || ShowsBlast(span.Charge));
                bool split=span.River==null && span.Open && !span.Temporary && span.Strength<=70;
                var state=(span.Open,span.Temporary,split,span.FellAt,wired);
                // Bearings are fixed. A visible charge can move, and the splice must finish falling.
                if (view!=null && !wired && view.State==state && (!span.Ruined || view.Landed)) continue;
                var a=span.A.World(span.Height(span.A));
                var b=span.B.World(span.Height(span.B));
                var center=(a+b)*.5f;
                var forward=Quaternion.LookRotation(b-a);
                bool road=span.Road;
                if (view==null)
                {
                    view=crossings[span.Id]=new CrossingView();
                    if (span.River!=null)
                    {
                        if (game.Map.Bed(span.A)<a.y-BridgeSpan.Slab) view.Banks=RiverPiece(span,true,a,forward);
                        view.Near=RiverPiece(span,false,center,forward);
                    }
                    else view.Banks=BridgePiece(road ? BridgePart.Banks : BridgePart.Stakes,center,forward);
                    if (road && span.River==null)
                    {
                        view.Near=BridgePiece(BridgePart.Girder,a,forward);
                        view.Far=BridgePiece(BridgePart.Girder,b,Quaternion.LookRotation(a-b));
                        view.Joint=BridgePiece(BridgePart.Joint,center,forward);
                    }
                }
                if (view.State.fellAt!=span.FellAt) view.Landed=view.Splashed=false;
                view.State=state;
                Toggle(view.Banks,road || !span.Open);
                if (wired)
                {
                    view.Charge??=BridgePiece(BridgePart.Charge,span.Charge,forward);
                    view.Charge.transform.position=span.Charge-Vector3.up*.1f;
                }
                Toggle(view.Charge,wired);
                if (span.River!=null)
                {
                    float age=(game.Ticks+tickFraction-span.FellAt)*Skirmish.Step;
                    float sinking=span.Open ? 0 : .5f*Shell.Gravity*age*age;
                    if (!view.Splashed && center.y-sinking<=game.Map.WaterLevel && game.Map.InRiver(span.Center))
                    {
                        view.Splashed=true;
                        if (ShowsBlast(center+Vector3.up))
                            effects.Splash(span.Center.World(game.Map.WaterLevel),game.Ticks+tickFraction,span.HalfWidth);
                    }
                    view.Landed=span.Ruined && sinking>=center.y-game.Map.Bed(span.Center)+span.HalfWidth;
                    Toggle(view.Near,!span.Temporary && !view.Landed);
                    Toggle(view.Shadow,view.Near.enabled);
                    if (!view.Landed) view.Near.transform.position=center-Vector3.up*sinking;
                    continue;
                }
                Toggle(view.Near,!span.Temporary);
                Toggle(view.Far,!span.Temporary);
                if (split && !view.Split) view.Split=BridgePiece(BridgePart.Split,center,forward);
                Toggle(view.Split,split);
                Toggle(view.Joint,span.Open && !span.Temporary && !split);
                Toggle(view.Wreck,span.Ruined);
                if (!span.Ruined) { view.Landed=false; continue; }
                if (view.Landed) continue;

                // The splice falls free. Each girder hangs on its own bearing until
                // its torn end reaches the bottom, then kicks up the channel dust.
                float seconds=(game.Ticks+tickFraction-span.FellAt)*Skirmish.Step;
                float depth=center.y-game.Map.Bed(span.Center)-.26f;
                float fall=Mathf.Min(depth,.5f*Shell.Gravity*seconds*seconds);
                if (!view.Wreck) view.Wreck=BridgePiece(BridgePart.Wreck,center,forward);
                view.Wreck.transform.SetPositionAndRotation(center-Vector3.up*fall,
                    forward*Quaternion.Euler(0,fall*4,fall*2));
                if (!span.Temporary)
                {
                    Tilt(view.Near,forward,seconds);
                    Tilt(view.Far,Quaternion.LookRotation(a-b),Mathf.Max(0,seconds-.1f));
                }
                if (fall<depth || seconds<.1f+Mathf.Sqrt(2*depth/Shell.Gravity)) continue;
                view.Landed=true;
                if (seconds>1.5f || !ShowsBlast(center+Vector3.up)) continue;
                var point=center-Vector3.up*depth;
                effects.SiteCommit(point,3.6f);
                Foley?.Offer(FoleyTone.Timber,point,1.5f,.7f);

                void Tilt(Renderer half,Quaternion bearing,float age)
                {
                    float drop=Mathf.Min(depth-.35f,.5f*Shell.Gravity*age*age);
                    float pitch=Mathf.Asin(drop/7.5f)*Mathf.Rad2Deg;
                    half.transform.rotation=bearing*Quaternion.Euler(pitch,0,drop*1.4f);
                }
            }
        }

        internal static Mesh BridgeMesh(Blockwork kit,BridgePart part)
        {
            kit.Start();
            const float half=BridgeSpan.Width*.5f;
            if (part is BridgePart.Banks or BridgePart.Stakes)
            {
                for (int end=-1;end<=1;end+=2)
                {
                    if (part==BridgePart.Banks)
                    {
                        kit.Block(0,Tile.Concrete,0,-1.58f,7.1f*end,7.1f,2.65f,1.25f);
                        kit.Block(0,Tile.Pad,0,-.37f,7.65f*end,7.35f,.25f,1.85f);
                    }
                    for (int side=-1;side<=1;side+=2)
                    {
                        float x=side*3.62f,z=end*8.8f;
                        if (part==BridgePart.Banks)
                        {
                            kit.Block(0,Tile.Concrete,x,-.51f,z,.43f,1.62f,2.7f);
                            kit.Block(0,Tile.Hazard,x,.48f,z+end,.5f,.96f,.26f);
                        }
                        kit.Block(0,Tile.Log,x,.12f,z+end*.7f,.16f,1.54f,.16f);
                        kit.Block(0,Tile.Cream,x,.63f,z+end*.7f,.18f,.36f,.18f);
                        kit.Block(0,Tile.Red,x,.65f,z+end*.7f,.19f,.14f,.19f);
                    }
                }
            }
            else if (part is BridgePart.Girder or BridgePart.Joint or BridgePart.Split)
            {
                bool joint=part!=BridgePart.Girder, split=part==BridgePart.Split;
                float start=joint ? -1.5f : 0,length=joint ? 3 : 7.5f,mid=start+length*.5f;
                int boards=joint ? 10 : 25;
                for (int i=0;i<boards;i++)
                    kit.Block(0,split && i is >=3 and <=6 ? Tile.Log : i%7==3 ? Tile.Wood : Tile.Plank,0,-.095f,start+(i+.5f)*.3f,
                        BridgeSpan.Width,.19f,.292f);
                for (int side=-1;side<=1;side+=2)
                {
                    float track=side*BridgeSpan.TrackOffset,x=side*(half-.13f);
                    kit.Block(0,Tile.Wood,track,BridgeSpan.TrackLift*.5f,mid,
                        BridgeSpan.TrackWidth,BridgeSpan.TrackLift,length-.018f);
                    kit.Block(0,Tile.Alloy,track,-.39f,mid,.28f,.4f,length);
                    kit.Block(0,Tile.Steel,x,-.24f,mid,.35f,.36f,length);
                    kit.Block(0,Tile.Alloy,x,.1f,mid,.24f,.2f,length);
                    if (split && side==1)
                    {
                        kit.Beam(0,Tile.Steel,new Vector3(x,1.12f,start),new Vector3(x+.42f,.4f,.4f),.16f,.15f);
                        continue;
                    }
                    kit.Block(0,Tile.Steel,x,1.12f,mid,.16f,.15f,length);
                    for (int i=0;i<boards/5;i++)
                    {
                        float z=start+1.5f*i;
                        kit.Block(0,Tile.Steel,x,.58f,z+.06f,.16f,1.08f,.12f);
                        kit.Block(0,Tile.Alloy,x,.18f,z+.06f,.27f,.3f,.29f);
                        kit.Block(0,Tile.Steel,track,.045f,z+.12f,.075f,.1f,.075f);
                        float rise=(i&1)==0 ? 1.07f : .17f;
                        kit.Beam(0,Tile.Alloy,new Vector3(x,rise,z+.06f),new Vector3(x,1.24f-rise,z+1.5f),.095f,.09f);
                    }
                }
            }
            else if (part==BridgePart.Wreck)
            {
                for (int i=0;i<15;i++)
                {
                    float x=i%3-1,z=(i*7%17-8)*.18f;
                    kit.Block(0,i%4==0 ? Tile.Alloy : Tile.Log,new Vector3(x,.08f*(i%4),z),
                        new Vector3(1.9f+.48f*(i%5),.19f,.26f),
                        Quaternion.Euler(i*39,i*71%51-25,i*19%17-8));
                }
            }
            else
            {
                kit.Block(0,Tile.Canvas,0,.12f,0,.65f,.24f,.44f);
                for (int side=-1;side<=1;side+=2)
                    kit.Block(0,Tile.Web,.2f*side,.13f,0,.08f,.26f,.47f);
                kit.Block(0,Tile.Red,0,.285f,0,.19f,.095f,.16f);
            }
            return Bake(kit,"Bridge "+part);
        }
    }
}
