using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        readonly Blockwork kit=new();
        static Material worksPaint, tornPaint;
        internal static Material WorksPaint => worksPaint ? worksPaint : worksPaint=Resources.Load<Material>("Field/Materials/VehicleWorks");
        // The same, drawn from the inside as well.
        internal static Material TornPaint
        {
            get
            {
                if (tornPaint) return tornPaint;
                tornPaint=new Material(WorksPaint) { name="Torn works" };
                tornPaint.SetFloat("_Cull",(float)UnityEngine.Rendering.CullMode.Off);
                return tornPaint;
            }
        }
        readonly Dictionary<Faction,Mesh> commandRoofs=new();
        partial void CourseLanded(Assignment work,Vector3 at,bool complete);

        // The muzzle, occupants and shot tests all use the level bed at the
        // centre. Backfill below it instead of lifting or pitching the weapon.
        readonly Dictionary<Blueprint,Mesh> foundations=new();

        sealed class WorkPictures : Dictionary<Assignment,Project>
        {
            readonly List<Assignment> finished=new();
            int working;

            public void Draw(FieldView view,float dt,float phase,FieldGame play)
            {
                Frame.Part((v:view,phase,dt),static x => x.v.Deliveries(x.v.game.Own,ref x.v.inbound,x.phase,x.dt));
                for (int i=0;i<view.game.Armies.Count;i++)
                {
                    var owner=view.game.Armies[i];
                    if (owner!=view.game.Own && (view.RevealEnemies || view.rivalDeliveries[i]!=null || view.AirFeed || view.airLastFrame))
                        Frame.Part((v:view,owner,i,phase,dt),static x =>
                            x.v.Deliveries(x.owner,ref x.v.rivalDeliveries[x.i],x.phase,x.dt));
                    view.Bases(owner,view.siteBodies[i]??=new List<Transform>());
                }
                // Work pauses with the field, but a fast match still gives each course time to land.
                float step=dt>0 ? FilmTime.Step : 0;
                Frame.Part((v:view,step),static x => x.v.SyncWalls(x.step));
                Frame.Part((v:view,step),static x => x.v.SettleSites(x.step));
                Frame.Part(view,static v => v.BankPads());
                working=0;
                Projects(view,view.game.Own,step);
                if (view.RevealEnemies)
                    for (int i=0;i<view.game.Armies.Count;i++)
                        if (view.game.Armies[i]!=view.game.Own) Projects(view,view.game.Armies[i],step);
                if (working!=Count) FinishProjects(view,step);
                view.drawYards=play?.Rig.Covered!=true && play?.AtTitle!=true;
                if (play?.Rig.Covered!=true) Frame.Part(view,static v => v.DrawWalls(v.displayed));
                Frame.Part(view,static v => v.DrawEquipment());
                Frame.Part(view,static v => v.DrawBridge());
                Frame.Part(view,static v => v.DrawTemporary());
                Frame.Part(view,static v => v.DrawPhone());
                Frame.Part(view,static v => v.PowerLamps());
                Frame.Part(view,static v => v.wires.Refresh());
                Frame.Part(view,static v => v.Hush());
                if (view.lampsChanged || view.lampsSwitched || view.stovesChanged) Frame.Part(view,static v => v.RefreshFixtures());
            }

            void FinishProjects(FieldView view,float step)
            {
                // New jobs are already in the dictionary, even on a same-tick replacement.
                finished.Clear();
                foreach (var (work,project) in this)
                    if (project.LastPass!=view.wearPass) finished.Add(work);
                Frame.Each((v:view,step),finished.Count,static (x,i) =>
                {
                    var (v,step)=x;
                    var work=v.construction.finished[i];
                    v.construction.Remove(work,out var project);
                    if (!work.Line && work.Progress>=1 && ShowWork(work,v.RevealEnemies,v.game.Viewer))
                        v.FinishSite(work,project,step);
                    project.Clear();
                },static (x,i) => Frame.Of(x.v.construction.finished[i]));
                Debug.Assert(Count==working);
            }

            void Projects(FieldView view,Force owner,float dt)
            {
                Frame.Each((v:view,owner.Works,dt),owner.Works.Count,static (x,i) =>
                {
                    var (v,works,dt)=x;
                    var work=works[i];
                    if (!ShowWork(work,v.RevealEnemies,v.game.Viewer)) return;
                    if (!v.construction.TryGetValue(work,out var project))
                        v.construction.Add(work,project=v.Begin(work));
                    else if (project.LastPass==v.wearPass) return;
                    project.LastPass=v.wearPass;
                    ++v.construction.working;
                    // A cancelled order leaves the kit intact until the crew starts clearing.
                    if (project.Shown<=0 || v.contactViewer!=v.game.Viewer)
                        v.CampWork(work.Plan,work.Start,work.Yaw,work.Path,preview:work.Done==0);
                    v.Advance(work,project,dt);
                },static (x,i) => Frame.Of(x.Works[i]));
            }

            public void Dispose()
            {
                foreach (var project in Values) project.Clear();
                Clear();
            }
        }

        // Every pad on the field and the loose earth against it. A trench dug past one opens it.
        readonly List<(Transform body,Blueprint plan,Embankment earth,MeshRenderer drawn)> embankments=new();
        int bankedCuts;

        void BankPad(Transform body,Blueprint plan)
        {
            var earth=new Embankment();
            var drawn=AttachMesh(body,earth.Mesh,Trenches.Earth);
            drawn.enabled=earth.Build(game.Map,plan,body);
            embankments.Add((body,plan,earth,drawn));
        }

        void BankPads()
        {
            bool dug=bankedCuts!=game.Map.Cuts.Count;
            for (int i=embankments.Count-1;i>=0;i--)
            {
                var (body,plan,earth,drawn)=embankments[i];
                if (!body)
                {
                    Object.Destroy(earth.Mesh);
                    embankments.RemoveAt(i);
                    continue;
                }
                if (!dug) continue;
                float reach=plan.Radius+Embankment.Clear;
                for (int k=bankedCuts;k<game.Map.Cuts.Count;k++)
                {
                    if (Battlefield.DistanceToLine(body.position.Ground(),game.Map.Cuts[k].a,game.Map.Cuts[k].b)>reach) continue;
                    drawn.enabled=earth.Build(game.Map,plan,body);
                    break;
                }
            }
            bankedCuts=game.Map.Cuts.Count;
        }

        float FillDepth(Transform body,Blueprint plan)
        {
            // All vertices of the survey faces under the rotated pad fall inside
            // these bounds. The rear passage has its own cut and steps.
            var center=body.position;
            var right=body.right;
            var span=new Vector2(Mathf.Abs(right.x),Mathf.Abs(right.z));
            var half=(span*plan.Width+new Vector2(span.y,span.x)*plan.Depth)*.5f;
            var lo=Vector2Int.FloorToInt(center.Ground()-half);
            var hi=Vector2Int.CeilToInt(center.Ground()+half);
            float low=center.y;
            for (int z=lo.y;z<=hi.y;z++)
            for (int x=lo.x;x<=hi.x;x++)
                low=Mathf.Min(low,game.Map.Natural(new Vector2(x,z)));
            // On the line of a trench it stands over the old stretch.
            if (plan.Gun && game.Map.CutWeight(center.Ground())>.45f) low-=Battlefield.TrenchDepth;
            return center.y-low;
        }

        Renderer Backfill(Transform body,Blueprint plan)
        {
            BankPad(body,plan);
            float depth=FillDepth(body,plan);
            if (depth<=0) return null;
            if (!foundations.TryGetValue(plan,out var mesh))
                foundations.Add(plan,mesh=SiteCourses.Foundation(kit,plan));
            var renderer=AttachMesh(body,mesh,WorksPaint);
            renderer.transform.localScale=new Vector3(1,depth,1);
            renderer.SetShaderUserValue(Scenery);
            return renderer;
        }

        // Keep the surveyed footprint fixed. Only the rendered part changes height.
        readonly List<(Transform body,Vector3 scale,float travel,float age)> seating=new(16);
        void SeatCourse(Transform body,float travel,float dt)
        {
            if (dt<=0) return;
            var scale=body.localScale;
            seating.Add((body,scale,travel,0));
            body.localScale=new Vector3(scale.x,scale.y*(1-travel),scale.z);
        }

        void SettleSites(float dt)
        {
            if (dt<=0) return;
            for (int i=seating.Count-1;i>=0;i--)
            {
                var (body,scale,travel,age)=seating[i];
                if (!body) { seating.RemoveAt(i); continue; }
                age+=dt;
                if (age>=.16f)
                {
                    body.localScale=scale;
                    seating.RemoveAt(i);
                    continue;
                }
                seating[i]=(body,scale,travel,age);
                float left=1-age/.16f;
                scale.y*=1-travel*left*left*(3*left-2);
                body.localScale=scale;
            }
        }

        // Another army may win the same footprint on the final tick. Confirm
        // the actual handoff before reporting a completion or moving a mesh.
        void FinishSite(Assignment work,Project project,float dt)
        {
            Transform body=null;
            if (!work.Plan.Placeable)
            {
                CourseLanded(work,project.Body.TransformPoint(project.Main.Mesh.bounds.center),true);
                return;
            }
            if (work.Plan.Garrison)
            {
                for (int i=buildings.Count-1;i>=0;i--)
                {
                    var data=buildings[i].Data;
                    if (data.BuiltBy!=work.Side || data.Center!=work.Start || data.Model!=work.Plan.Model || data.Collapsed) continue;
                    body=buildings[i].Body;
                    break;
                }
            }
            else
            {
                var sites=game.Of(work.Side).Sites;
                for (int i=sites.Count-1;i>=0;i--)
                {
                    var site=sites[i];
                    if (site.Type!=work.Type || site.Position!=work.Start || site.Host!=work.Building || site.Lost) continue;
                    body=siteBodies[MatchRules.IndexOf(work.Side)][i];
                    break;
                }
            }
            if (!body) return;
            // Picking and stove mouths use the finished root, even on this first frame.
            for (int i=0;i<body.childCount;i++)
            {
                var part=body.GetChild(i);
                if (part.TryGetComponent<MeshRenderer>(out var mesh) && mesh.enabled)
                    SeatCourse(part,.018f,dt);
            }
            CourseLanded(work,body.position,true);
        }

        // The imported shell isn't readable in the player. Share one attachment
        // per faction, parented before scaling and preview tint.
        void CoverCommand(Transform body,Faction faction)
        {
            if (!commandRoofs.TryGetValue(faction,out var roof))
            {
                kit.Start();
                CommandRoof.Raise(kit,faction);
                commandRoofs.Add(faction,roof=Bake(kit,"Command canopy"));
            }
            AttachMesh(body,roof,WorksPaint);
        }

        // Trenches have their own terrain mesh. Conversion crews also repair damaged shells.
        internal static bool ShowWork(Assignment work,bool revealEnemies=false,int viewer=1) =>
            (work.Side==viewer || revealEnemies) && work.Type!=Works.Trench && work.Building?.Collapsed!=true &&
            (work.Plan.Placeable || work.Building!=null);

        // One mesh of all the boxes laid since the start.
        internal static Mesh Bake(Blockwork kit,string name,Mesh mesh=null)
        {
            if (!mesh) mesh=new Mesh();
            mesh.name=name;
            kit.Indices.Clear();
            kit.Fill(0,kit.Points.Count);
            Write(kit,mesh);
            return mesh;
        }

        static void Write(Blockwork kit,Mesh mesh)
        {
            mesh.Clear();
            Corners(kit,mesh);
            mesh.SetTriangles(kit.Indices,0);
        }

        static void Corners(Blockwork kit,Mesh mesh)
        {
            mesh.SetVertices(kit.Points);
            mesh.SetNormals(kit.Normals);
            mesh.SetTangents(kit.Tangents);
            mesh.SetUVs(0,kit.Uv);
        }

        // The works FBXs have a staked pad, frame, finished shell and close
        // detail. The shells aren't CPU-readable in the player. Bridge those
        // parts with one local mesh per building, in the same atlas and model
        // space. Never change the root scale chosen by Make (including compounds).
        internal sealed class CourseMesh
        {
            internal readonly Mesh Mesh;
            internal readonly Renderer Panels;
            readonly List<(Renderer part,int on,int off)> original;
            readonly (int on,int off)[] spans;
            readonly Blockwork boxes;
            readonly Vector3[] rest, scratch;
            static Vector3[] moving=System.Array.Empty<Vector3>();
            readonly List<(int piece,float age,float bottom,float travel)> rising;
            int shown=-1, next;

            internal CourseMesh(Blockwork kit,Transform body,Renderer[] parts,bool animate=false)
            {
                if (parts!=null)
                {
                    original=new(parts.Length);
                    foreach (var part in parts)
                    {
                        if (!part.transform.IsChildOf(body)) continue;
                        var name=part.name;
                        if (name.EndsWith("_Site")) original.Add((part,0,Blockwork.Staked));
                        else if (name.EndsWith("_Frame")) original.Add((part,Blockwork.Frame,Blockwork.Clad));
                        else original.Add((part,name.EndsWith("_Detail") ? 99 : Blockwork.Clad,101));
                    }
                }

                spans=kit.Courses.ToArray();
                boxes=kit;
                if (animate)
                {
                    rest=kit.Points.ToArray();
                    rising=new(spans.Length);
                    if (moving.Length<rest.Length) moving=new Vector3[rest.Length];
                    scratch=moving;
                }
                Mesh=new Mesh { name="Work in place" };
                Mesh.MarkDynamic();
                if (animate) Stream(kit);
                else Corners(kit,Mesh);
                Mesh.RecalculateBounds();
                var panels=AttachMesh(body,Mesh,WorksPaint);
                panels.SetShaderUserValue(Scenery);
                Panels=panels;
            }

            // Positions apart from the rest, so that a course can move on its own.
            static readonly VertexAttributeDescriptor[] streams={
                new(VertexAttribute.Position),new(VertexAttribute.Normal,stream:1),
                new(VertexAttribute.Tangent,dimension:4,stream:2),new(VertexAttribute.TexCoord0,dimension:2,stream:3)
            };

            void Stream(Blockwork kit)
            {
                Mesh.SetVertexBufferParams(kit.Points.Count,streams);
                Mesh.SetVertexBufferData(kit.Points,0,0,kit.Points.Count,0);
                Mesh.SetVertexBufferData(kit.Normals,0,0,kit.Normals.Count,1);
                Mesh.SetVertexBufferData(kit.Tangents,0,0,kit.Tangents.Count,2);
                Mesh.SetVertexBufferData(kit.Uv,0,0,kit.Uv.Count,3);
            }

            bool Visible(int on,int off)
            {
                if (shown>=off) return false;
                next=Mathf.Min(next,shown<on ? on : off);
                return shown>=on;
            }

            // A preview, supply change or first sight of an existing site
            // shows the current state immediately, without replaying work.
            internal void Show(float progress) => Show(progress,-1);

            internal Vector3? Show(float progress,float dt,FieldView view=null)
            {
                int step=Mathf.FloorToInt(100*Mathf.Clamp01(progress));
                if (step>=shown && step<next) return Settle(dt);
                int previous=shown;
                if (rising==null || step<previous) dt=-1;
                shown=step;
                next=101;
                if (original!=null)
                    foreach (var (part,on,off) in original)
                    {
                        bool active=Visible(on,off);
                        Toggle(part,active);
                        if (active && dt>0 && on>previous && (previous>=0 || progress==0))
                            view?.SeatCourse(part.transform,on==0 ? .24f : .027f,dt);
                    }
                boxes.Indices.Clear();
                for (int i=0;i<spans.Length;i++)
                {
                    if (!Visible(spans[i].on,spans[i].off)) continue;
                    if (dt>0 && previous>=0 && spans[i].on>previous) Raise(i);
                    boxes.Fill(i*Blockwork.Corners,(i+1)*Blockwork.Corners);
                }
                Mesh.SetTriangles(boxes.Indices,0,false);
                Toggle(Panels,boxes.Indices.Count>0);
                return Settle(dt);
            }

            void Raise(int piece)
            {
                int start=piece*Blockwork.Corners;
                float bottom=rest[start].y,top=bottom;
                for (int j=start+1;j<start+8;j++)
                {
                    bottom=Mathf.Min(bottom,rest[j].y);
                    top=Mathf.Max(top,rest[j].y);
                }
                rising.Add((piece,0,bottom,Mathf.Min(.74f,.38f/Mathf.Max(.01f,top-bottom))));
            }

            // Only moving pieces touch the position stream. Restoring the
            // authored coordinates at landing also makes a reverse seek exact.
            Vector3? Settle(float dt)
            {
                if (dt==0 || rising==null || rising.Count==0) return null;
                const float duration=.16f;
                Vector3? landed=null;
                int first=rest.Length,end=0;
                foreach (var (piece,_,_,_) in rising)
                {
                    first=Mathf.Min(first,piece*Blockwork.Corners);
                    end=Mathf.Max(end,(piece+1)*Blockwork.Corners);
                }
                System.Array.Copy(rest,first,scratch,first,end-first);
                for (int i=rising.Count-1;i>=0;i--)
                {
                    var (piece,age,bottom,travel)=rising[i];
                    int start=piece*Blockwork.Corners;
                    bool visible=spans[piece].on<=shown && shown<spans[piece].off;
                    age+=dt;
                    if (!visible || dt<0 || age>=duration)
                    {
                        if (visible && dt>=0) landed=(rest[start]+rest[start+7])*.5f;
                        rising.RemoveAt(i);
                        continue;
                    }
                    rising[i]=(piece,age,bottom,travel);
                    float left=1-age/duration;
                    float tuck=travel*left*left*left;
                    for (int j=start;j<start+Blockwork.Corners;j++)
                        scratch[j].y-=(rest[j].y-bottom)*tuck;
                }
                Mesh.SetVertexBufferData(scratch,first,first,end-first,0,MeshUpdateFlags.DontRecalculateBounds);
                return landed;
            }
        }
    }
}
