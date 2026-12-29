using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        sealed class WallKit
        {
            internal readonly Mesh[] Near=new Mesh[WallLayout.Parts], Far=new Mesh[WallLayout.Parts];
            internal readonly Material Paint=Resources.Load<Material>("Field/Materials/FinishEarthworks"),
                Plan=Resources.Load<Material>("Field/Materials/PreviewEarthworks");

            internal WallKit()
            {
                foreach (var model in new[]{"WorksKit","BagBreaks"})
                foreach (var mesh in Resources.LoadAll<Mesh>("Field/Models/"+model))
                {
                    bool far=mesh.name.EndsWith("_Far");
                    if (System.Enum.TryParse<WallLayout.Part>(far ? mesh.name[..^4] : mesh.name,out var part))
                        (far ? Far : Near)[(int)part]=mesh;
                }
                foreach (var kit in new[]{ Near,Far })
                    (kit[(int)WallLayout.Part.EarthRun0],kit[(int)WallLayout.Part.EarthRun1])=
                        (kit[(int)WallLayout.Part.SandRun0],kit[(int)WallLayout.Part.SandRun1]);
                for (int i=0;i<2;i++)
                {
                    Near[(int)WallLayout.Part.Heap0+i]=WallLayout.Heap(i,22,32);
                    Far[(int)WallLayout.Part.Heap0+i]=WallLayout.Heap(i,8,12);
                }
                for (int i=0;i<WallLayout.Parts;i++)
                    Debug.Assert(Near[i] && Far[i],$"WorksKit has no {(WallLayout.Part)i}");
            }

            internal void Dispose()
            {
                foreach (var kit in new[]{ Near,Far })
                    for (int i=0;i<2;i++) Object.Destroy(kit[(int)WallLayout.Part.Heap0+i]);
            }
        }

        WallKit wallKit;
        // What fills a barrier has the colour of the ground it stands on, in a base's yard too.
        readonly MaterialPropertyBlock barrierEarth=new();
        // One layout per finished defence, in the order the field keeps them.
        readonly List<WallLayout> fences=new();
        int removedFences;
        // Burst bags in the gaps, one layout per gap.
        readonly List<WallLayout> spills=new();
        int clearedSpills;
        readonly List<(Works type,Vector2 a,Vector2 b)> adjoining=new();
        readonly List<Vector2> disturbed=new();
        readonly Plane[] wallPlanes=new Plane[6];
        readonly Matrix4x4[][] wallPoses=new Matrix4x4[WallLayout.Parts][];
        readonly int[] wallCounts=new int[WallLayout.Parts];
        MaterialPropertyBlock soilTint, sandTint, desertTint;
        Bounds wallBounds;
        bool wallsShown;
        System.Action<Bounds,List<(WallLayout.Part part,Matrix4x4 pose)>> laySacks;

        List<(Works,Vector2,Vector2)> Neighbours(Vector2 a,Vector2 b,int except=-1)
        {
            adjoining.Clear();
            var low=Vector2.Min(a,b)-Vector2.one*2;
            var high=Vector2.Max(a,b)+Vector2.one*2;
            for (int i=0;i<game.Map.Defences.Count;i++)
            {
                var (type,p,q,_)=game.Map.Defences[i];
                if (i==except || Mathf.Max(p.x,q.x)<low.x || Mathf.Max(p.y,q.y)<low.y ||
                    Mathf.Min(p.x,q.x)>high.x || Mathf.Min(p.y,q.y)>high.y) continue;
                adjoining.Add((type,p,q));
            }
            return adjoining;
        }

        void Lay(WallLayout wall,Works type,List<Vector2> path,int leg)
        {
            var nearby=Neighbours(path[leg-1],path[leg]);
            for (int i=1;i<path.Count;i++)
                if (i!=leg && path[i]!=path[i-1]) nearby.Add((type,path[i-1],path[i]));
            wall.Build(game.Map,type,path[leg-1],path[leg],nearby);
        }

        // Follow the field's list of defences. Only a changed joint relays the wall beside it.
        void SyncWalls(float dt)
        {
            var map=game.Map;
            disturbed.Clear();
            while (removedFences<map.RemovedDefences.Count)
            {
                int index=map.RemovedDefences[removedFences++];
                if (index>=fences.Count) continue;
                disturbed.Add(fences[index].A);
                disturbed.Add(fences[index].B);
                fences.RemoveAt(index);
            }
            int standing=fences.Count;
            while (fences.Count<map.Defences.Count)
            {
                var line=map.Defences[fences.Count];
                ClearCampLine(line.a,line.b,Blueprint.Of(line.type).Width*.5f,shared:true);
                var wall=TakeLeg(line.type,line.a,line.b,line.side) ?? new WallLayout();
                fences.Add(wall);
                wall.Build(map,line.type,line.a,line.b,Neighbours(line.a,line.b,fences.Count-1));
                disturbed.Add(line.a);
                disturbed.Add(line.b);
            }
            for (int i=0;i<standing && disturbed.Count>0;i++)
            {
                var wall=fences[i];
                bool near=false;
                foreach (var p in disturbed) near|=Battlefield.DistanceToLine(p,wall.A,wall.B)<1.2f;
                // A new wall can also pass across an end that already stood.
                for (int j=standing;j<fences.Count && !near;j++)
                    near=Battlefield.DistanceToLine(wall.A,fences[j].A,fences[j].B)<1.2f ||
                        Battlefield.DistanceToLine(wall.B,fences[j].A,fences[j].B)<1.2f;
                if (!near) continue;
                wall.Build(map,wall.Type,wall.A,wall.B,Neighbours(wall.A,wall.B,i),rejoin:true);
            }
            if (clearedSpills!=map.ClearedSpills)
            {
                clearedSpills=map.ClearedSpills;
                spills.Clear();
            }
            while (spills.Count<map.Spills.Count)
            {
                var gap=map.Spills[spills.Count];
                var spill=new WallLayout();
                if (gap.type==Works.Barrier) spill.Burst(map,gap.a,gap.b,gap.push);
                else spill.Scatter(map,gap.a,gap.b,gap.push);
                spills.Add(spill);
            }
            foreach (var wall in fences)
                if (wall.Front<wall.Travel) wall.Follow(wall.Travel,dt);
        }

        // The legs of a line become defences in path order as its job is released.
        // Hand over the drawn wall, so a bag still in the air lands where it was going.
        WallLayout TakeLeg(Works type,Vector2 a,Vector2 b,int side)
        {
            foreach (var (work,project) in construction)
            {
                if (work.Side!=side || work.Type!=type || project.Legs==null) continue;
                foreach (var wall in project.Legs)
                    if (wall!=null && wall.A==a && wall.B==b)
                    {
                        project.Legs.Remove(wall);
                        return wall;
                    }
            }
            return null;
        }

        void GrowWall(Assignment work,Project project,float dt)
        {
            if (project.Legs.Count==0)
            {
                float before=0;
                for (int i=1;i<work.Path.Count;i++)
                {
                    var wall=new WallLayout { Front=0 };
                    Lay(wall,work.Type,work.Path,i);
                    wall.Supply(game,before);
                    project.Legs.Add(wall);
                    before+=wall.Length;
                }
            }
            float remaining=work.Metres;
            // A preview, a replay seek or the first sight of a site shows the work as it stands.
            if (project.Shown<0) dt=-1;
            project.Shown=work.Progress;
            // Raise a little dust as each armful goes down.
            int lifts=(int)(work.Metres/.6f);
            if (dt>0 && lifts>project.Lifts)
            {
                var at=work.Along(work.Metres);
                CourseLanded(work,at.World(game.Map.RootHeight(at)),false);
            }
            project.Lifts=lifts;
            foreach (var wall in project.Legs)
            {
                float built=Mathf.Clamp(remaining,0,wall.Length);
                wall.Follow(built<=0 ? 0 : wall.Target(built),dt);
                remaining-=wall.Length;
            }
        }

        // How high the bags lie where somebody is laying them.
        float Stacked(Vector2 at)
        {
            float high=0;
            foreach (var (work,project) in construction)
                if (work.Type==Works.Sandbags && project.Legs!=null)
                    foreach (var wall in project.Legs) high=Mathf.Max(high,wall.Height(at));
            return high;
        }

        // The bag somebody there takes next.
        Vector3 Ready(Vector2 near)
        {
            foreach (var (work,project) in construction)
                if (work.Type==Works.Sandbags && project.Legs!=null)
                    foreach (var wall in project.Legs)
                        if (wall.Ready(near) is var top && top!=default) return top;
            return default;
        }

        // Every wall in the frame shares one set of batches per part.
        void DrawWalls(Camera camera)
        {
            wallKit??=new WallKit();
            if (sandTint==null)
            {
                sandTint=new MaterialPropertyBlock();
                sandTint.SetColor("_BaseColor",new Color(.9f,.73f,.53f));
                soilTint=new MaterialPropertyBlock();
                soilTint.SetColor("_BaseColor",new Color(.57f,.5f,.43f));
                // Dug earth in the desert, a shade darker than the ground around it.
                desertTint=new MaterialPropertyBlock();
                desertTint.SetColor("_BaseColor",new Color(.86f,.77f,.62f));
                barrierEarth.SetVector("_BaseColor",game.Map.Layout.Land.Desert ?
                    new Vector4(2.45f,2.21f,1.94f,1) : new Vector4(1.1f,1.05f,.9f,1));
            }
            GeometryUtility.CalculateFrustumPlanes(camera,wallPlanes);
            wallsShown=false;
            foreach (var wall in fences) Collect(wall);
            foreach (var spill in spills) Collect(spill);
            Trenches.Collect(wallPlanes,laySacks??=(bounds,sacks) =>
            {
                Show(bounds);
                foreach (var (part,pose) in sacks) Room((int)part,1)[wallCounts[(int)part]++]=pose;
            });
            foreach (var project in construction.Values)
                if (project.Legs!=null)
                    foreach (var wall in project.Legs) Collect(wall);
            var draw=new RenderParams(wallKit.Paint) {
                camera=camera, receiveShadows=true, shadowCastingMode=ShadowCastingMode.On,
                worldBounds=wallBounds, rendererShaderUserValue=Scenery
            };
            if (wallsShown) FlushWalls(draw);
            DrawScars(draw);
        }

        void Show(Bounds bounds)
        {
            if (wallsShown) wallBounds.Encapsulate(bounds);
            else (wallBounds,wallsShown)=(bounds,true);
        }

        void Collect(WallLayout wall,bool cull=true)
        {
            if (wall.Front<=0) return;
            foreach (var chunk in wall.Chunks)
            {
                if (!chunk.Any) continue;
                // Keep casting a shadow into the frame from just outside it.
                var box=chunk.Bounds;
                box.Expand(4);
                if (cull && !GeometryUtility.TestPlanesAABB(wallPlanes,box)) continue;
                Show(chunk.Bounds);
                foreach (var (part,pose,from,until) in chunk.Stock)
                {
                    if (wall.Front<=from || wall.Front>=until) continue;
                    ref var poses=ref Room((int)part,1);
                    poses[wallCounts[(int)part]]=pose;
                    Settle(part,ref poses[wallCounts[(int)part]++],Mathf.Clamp01((wall.Front-from)/WallLayout.Drop));
                }
                for (int part=0;part<WallLayout.Parts;part++)
                {
                    var group=chunk.Groups[part];
                    if (group==null || group.Poses.Count==0) continue;
                    var type=(WallLayout.Part)part;
                    float window=type==WallLayout.Part.Fill ? Battlefield.BarrierCell+WallLayout.Drop : WallLayout.Drop;
                    int count=group.At.Count;
                    while (count>0 && group.At[count-1]>=wall.Front) count--;
                    int total=wallCounts[part];
                    ref var poses=ref Room(part,count);
                    group.Poses.CopyTo(0,poses,total,count);
                    for (int i=count-1;i>=0 && group.At[i]+window>wall.Front;i--)
                        Settle(type,ref poses[total+i],Mathf.Clamp01((wall.Front-group.At[i])/window));
                    wallCounts[part]=total+count;
                }
            }
        }

        ref Matrix4x4[] Room(int part,int more)
        {
            ref var poses=ref wallPoses[part];
            int needed=wallCounts[part]+more;
            if (poses==null || poses.Length<needed) System.Array.Resize(ref poses,Mathf.NextPowerOfTwo(Mathf.Max(256,needed)));
            return ref poses;
        }

        // Bags drop the last hand's breadth, cages fold out and earth rises inside them.
        static void Settle(WallLayout.Part part,ref Matrix4x4 pose,float share)
        {
            switch (part)
            {
                case WallLayout.Part.Coil: return;
                case WallLayout.Part.Fill:
                    pose.m13-=(1-share)*Battlefield.WallHeight(Works.Barrier);
                    return;
                case WallLayout.Part.Cage:
                    var fold=pose.GetColumn(0);
                    float open=Mathf.Lerp(.12f,1,share*(2-share));
                    pose.SetColumn(0,fold*open);
                    pose.SetColumn(3,pose.GetColumn(3)-fold*((1-open)*.5f*Battlefield.BarrierCell));
                    return;
                case WallLayout.Part.Spill0:
                case WallLayout.Part.Spill1:
                    pose.SetColumn(1,pose.GetColumn(1)*Mathf.Max(.02f,share));
                    return;
                default:
                    pose.m13+=(1-share*share)*(part==WallLayout.Part.Hedgehog ? .5f : .3f);
                    return;
            }
        }

        // Loose earth takes the colour of the ground it came from. A plan has none yet.
        void FlushWalls(RenderParams draw,bool plan=false)
        {
            var meshes=levels.Person ? wallKit.Near : wallKit.Far;
            for (int part=0;part<WallLayout.Parts;part++)
            {
                if (wallCounts[part]==0) continue;
                var type=(WallLayout.Part)part;
                bool spill=type>=WallLayout.Part.Spill0, desert=game.Map.Layout.Land.Desert;
                // The earth in a barrier and at the foot of a wall is local. A torn sack spills its own sand.
                if (!plan)
                {
                    draw.matProps=type is >=WallLayout.Part.SandRun0 and <=WallLayout.Part.BagFill3 ? sandTint :
                        type is WallLayout.Part.Fill or >=WallLayout.Part.Heap0 ? barrierEarth : !spill ? null : desert ? desertTint : soilTint;
                    draw.shadowCastingMode=spill && type<WallLayout.Part.EarthRun0 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                }
                if (!spill || !plan) Landscape.DrawInstances(draw,meshes[part],wallPoses[part],wallCounts[part]);
                wallCounts[part]=0;
            }
        }

        // The planned line, one layout per leg.
        readonly List<WallLayout> planned=new();
        readonly List<Vector2> plannedPath=new();
        Works plannedType;
        int plannedLegs, plannedWalls;

        void DrawPlan(Works type,List<Vector2> path,bool valid)
        {
            wallKit??=new WallKit();
            // Lay the line again only when it, or a wall it might join, has changed.
            int walls=game.Map.Defences.Count+(game.Map.RemovedDefences.Count<<16);
            bool changed=plannedLegs==0 || plannedType!=type || plannedWalls!=walls || plannedPath.Count!=path.Count;
            for (int i=0;i<path.Count && !changed;i++) changed=plannedPath[i]!=path[i];
            if (changed)
            {
                (plannedType,plannedWalls)=(type,walls);
                plannedPath.Clear();
                plannedPath.AddRange(path);
                for (int i=1;i<path.Count;i++)
                {
                    if (planned.Count<i) planned.Add(new WallLayout());
                    Lay(planned[i-1],type,path,i);
                }
            }
            for (int i=1;i<path.Count;i++)
            {
                var wall=planned[i-1];
                if (wall.Length<.05f) continue;
                PlanTint(LegValid(i,valid));
                wallsShown=false;
                Collect(wall,cull:false);
                if (!wallsShown) continue;
                FlushWalls(new RenderParams(wallKit.Plan) {
                    camera=displayed, matProps=ghostTint, worldBounds=wallBounds, shadowCastingMode=ShadowCastingMode.Off
                },plan:true);
            }
            plannedLegs=path.Count-1;
        }
    }
}
