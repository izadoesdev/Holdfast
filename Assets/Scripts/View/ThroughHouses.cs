using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // What our side sees behind a house or a tree shows through it: men and vehicles as a thin line round them in the colours
    // of their unit signs, and the flashes and tracers of their fight. The house and the tree stay as they are. Only a fir under
    // snow is too busy for a thin line: the whole of it turns faint while somebody stands behind it, and keeps its shadow.
    // Who may be behind one is a rough guess made here. Each point of the picture then compares depths.
    internal sealed class ThroughHouses : ScriptableRenderPass
    {
        // docs/FORMULAS.md, "Still set by eye".
        const float Mourned=10;
        // A man this far from where his house was last looked for looks again, and everybody after so many pictures.
        const float Moved=.5f;
        const int Patience=16;
        // His line comes and goes within so many seconds. In a higher picture than so many metres he has none.
        const float Fade=.3f, MenUpTo=45, VehiclesUpTo=100;
        // How much of such a fir is still drawn: one pixel of four, which Grove.shader spreads evenly. Of its trunk nothing is.
        const float FirLeft=.25f;
        // As in the shader.
        const int MostFaint=32;
        // In between come the rivals, each in the colour of his signs.
        const int Own=0, Neutral=1, Fallen=5;
        // Above the layers that lamps use. None of them has a name.
        const int FirstLayer=24;
        const uint Layers=0x3fu<<FirstLayer;
        static readonly int tintId=Shader.PropertyToID("_Tint"), shapesId=Shader.PropertyToID("_Shapes"),
            shapeDepthId=Shader.PropertyToID("_ShapeDepth"), sceneDepthId=Shader.PropertyToID("_SceneDepth"),
            middleId=Shader.PropertyToID("_Middle"), acrossId=Shader.PropertyToID("_Across"), riseId=Shader.PropertyToID("_Rise"),
            lookId=Shader.PropertyToID("_Look"), sheetId=Shader.PropertyToID("_Sheet"),
            faintId=Shader.PropertyToID("_Faint"), faintsId=Shader.PropertyToID("_Faints");
        static readonly ShaderTagId[] drawn={ new("UniversalForward"), new("UniversalForwardOnly"), new("SRPDefaultUnlit") };

        readonly Skirmish game;
        readonly Landscape land;
        readonly Material[] shapes=new Material[Fallen+1];
        readonly Material picture;
        readonly Mesh fire=new() { name="Fire behind houses", hideFlags=HideFlags.HideAndDontSave };
        // Who is only coming into or out of the picture: where, how far round him, and how much of his line is there.
        readonly Vector4[] faint=new Vector4[MostFaint];
        readonly List<Vector3> corners=new(), shape=new();
        readonly List<Matrix4x4> scouts=new();
        readonly List<Color> heat=new();
        readonly List<int> triangles=new();
        Camera lens;
        Vector3 right,up,forward,eye;
        float plane,tallest,now;
        int measured,tints,faints,viewer=int.MinValue;
        bool on;
        // Who may have been behind something in this picture and in the one before: across, up, and how far round him.
        List<Vector3> covered=new(), coveredBefore=new();
        // The part of the picture they are in, in metres along right and up.
        Vector2 low,high;

        internal ThroughHouses(Skirmish game,Landscape land)
        {
            (this.game,this.land)=(game,land);
            if (game.Map.Layout.Land.Snows) fade=root =>
            {
                if (!firs.TryGetValue(root,out var fir)) firs.Add(root,fir=new Fir());
                fir.Until=Time.frameCount+Patience+1;
            };
            renderPassEvent=RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture=true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            var shader=Resources.Load<Shader>("Field/ThroughHouses");
            for (int i=0;i<shapes.Length;i++) shapes[i]=new Material(shader) { hideFlags=HideFlags.HideAndDontSave };
            picture=new Material(shader) { hideFlags=HideFlags.HideAndDontSave };
            fire.MarkDynamic();
            RenderPipelineManager.beginCameraRendering+=Receive;
        }

        // The same colours as on the field and the map, from the side that looks on.
        void Dye()
        {
            viewer=game.Viewer;
            Paint(Own,FieldHud.friendlyMark);
            Paint(Neutral,Rival(0));
            Paint(Fallen,new Color32(150,156,158,255));
            foreach (var army in game.Armies)
                if (game.Relative(army.Side)<0) Paint(Slot(army.Side),Rival(army.Side));

            void Paint(int slot,Color colour) => shapes[slot].SetVector(tintId,colour.linear);
            Color Rival(int side) => FieldHud.OpponentTint(game.Rules.Alliance(side),game.Rules.Alliance(viewer),FieldHud.enemyMark);
        }

        int Slot(int side) => game.Relative(side)>0 ? Own :
            Neutral+1+FieldHud.RivalSlot(game.Rules.Alliance(side),game.Rules.Alliance(viewer));

        internal void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=Receive;
            foreach (var material in shapes) CoreUtils.Destroy(material);
            Shader.SetGlobalVector("_FirBounds",Vector4.zero);
            CoreUtils.Destroy(faded);
            CoreUtils.Destroy(picture);
            CoreUtils.Destroy(fire);
        }

        // Only from above. A lens on the ground or in an aircraft sees no more than what is in front of it.
        internal void Begin(Camera camera,float tick,bool fromAbove)
        {
            (lens,now)=(camera,tick);
            if (viewer!=game.Viewer) Dye();
            var turned=camera.transform;
            (right,up,forward)=(turned.right,turned.up,turned.forward);
            on=fromAbove && FieldCamera.Above(camera) && forward.y<0;
            eye=turned.position;
            plane=camera.orthographic ? 0 : camera.orthographicSize/Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad);
            (tints,faints)=(0,0);
            low=Vector2.positiveInfinity;
            high=Vector2.negativeInfinity;
            (covered,coveredBefore)=(coveredBefore,covered);
            covered.Clear();
            corners.Clear();
            scouts.Clear();
            shape.Clear();
            heat.Clear();
            for (var houses=game.Structures;measured<houses.Count;measured++) tallest=Mathf.Max(tallest,houses[measured].Height);
            // Every frame, whether the lens draws or not: a photograph is a single picture after many frames.
            foreach (var (root,fir) in firs)
            {
                fir.Left=Mathf.MoveTowards(fir.Left,fir.Until>Time.frameCount ? FirLeft : 1,Time.unscaledDeltaTime*(1-FirLeft)/Fade);
                if (fir.Left==1) whole.Add(root);
            }
            foreach (var root in whole) firs.Remove(root);
            whole.Clear();
        }

        // Only a small patch of the existing depth picture needs the airframe edge test.
        internal void Scout(Vector3 center,Faction issue)
        {
            if (!on) return;
            var (width,length,height)=Skirmish.DroneSize(issue);
            float radius=.5f*Mathf.Sqrt(width*width+length*length+height*height);
            if (Vector3.Dot(center-eye,forward)>radius)
                scouts.Add(Matrix4x4.TRS(center,lens.transform.rotation,Vector3.one*radius));
        }

        // Whether a house, a tree or a shrub may stand between the lens and this point. It may say so too often, never too seldom. Whoever is in
        // a house stands at its window for all to see, and his sign over it. For him only another one counts that really does.
        internal bool Behind(Vector3 at,float radius,int room=-1) => Behind(at,radius,room,null);

        bool Behind(Vector3 at,float radius,int room,System.Action<Vector2> fade)
        {
            if (!on) return false;
            var ray=plane>0 ? eye-at : -forward;
            if (ray.y<=0) return false;
            var step=ray/ray.y;
            var a=at.Ground();
            float bottom=at.y-radius;
            foreach (var house in game.Map.ShotCandidates(a,a+step.Ground()*(tallest+radius)))
            {
                // Its foundation is known once shots have been traced against it. Before that take the whole way.
                float top=house.SightMap==game.Map ? house.Foundation+house.Height-bottom : tallest+radius;
                if (house.Height<2 || top<=0 || house.Id==room) continue;
                var near=Battlefield.NearestOnLine(house.Center,a,a+step.Ground()*top);
                float width=Mathf.Sqrt(ShotPath.PoseRadiusSquared(house))+radius;
                if ((house.Center-near).sqrMagnitude<width*width && (room<0 ||
                    ShotPath.Crosses(game.Map,house,at+Vector3.up,at+Vector3.up+step*top))) return true;
            }
            var level=step.Ground();
            float reach=Mathf.Max(.01f,level.magnitude);
            return land.Behind(at,room<0 ? radius : 0,level/reach,1/reach,fade);
        }

        // The same for somebody we draw, who mostly stands still.
        bool Behind(FieldView.Figure f,Vector3 at,float radius,int room)
        {
            if (!on) return false;
            var toLens=plane>0 ? (eye-at).normalized : -forward;
            int frame=Time.frameCount;
            if (f.Covered.until>frame && (at-f.Covered.at).sqrMagnitude<Moved*Moved && Vector3.Dot(toLens,f.Covered.toLens)>.999f)
                return f.Covered.hidden;
            f.Covered=(at,toLens,frame+Patience,Behind(at,radius+Moved,room,fade));
            return f.Covered.hidden;
        }

        int Tint(FieldView.Figure f,int side,bool dead)
        {
            // Whoever falls there turns grey, stays for a moment and is gone.
            if (dead) return (now-f.AliveAt)*Skirmish.Step<Mourned ? Fallen : -1;
            f.AliveAt=now;
            return Slot(side);
        }

        // Each frame for everybody whose figure is in the picture.
        internal void Mark(FieldView.Figure f,Vector3 at,int side,in Motion pose) => Mark(f,at,Tint(f,side,pose.Dead),pose.Building);
        // A contact lost a moment ago keeps the outline it had for as long as it stands there whole.
        internal void Keep(FieldView.Figure f) => Mark(f,f.DisplayPoint,f.Outline-1,f.LastRoom);

        // By root: how much of it is drawn now, and until which picture somebody is known to be behind it.
        sealed class Fir { internal float Left=1; internal int Until; }
        readonly Dictionary<Vector2,Fir> firs=new();
        readonly System.Action<Vector2> fade;
        readonly List<Vector2> whole=new();
        Texture2D faded;

        void Mark(FieldView.Figure f,Vector3 at,int tint,int room)
        {
            float radius=f.Vehicle!=null ? 6 : 1.5f;
            // From further up his squad's sign says as much, and says it better.
            float depth=plane>0 ? Vector3.Dot(at-eye,forward) : 1;
            float scale=plane>0 && depth>0 ? plane/depth : 1;
            float height=2*lens.orthographicSize/scale;
            bool hidden=tint>=0 && depth>0 && height<(f.Vehicle!=null ? VehiclesUpTo : MenUpTo) && Behind(f,at,radius,room);
            if (plane>0 && depth>0) at=eye+(at-eye)*scale;
            var place=new Vector3(Vector3.Dot(at,right),Vector3.Dot(at,up),radius*scale);
            if (hidden) covered.Add(place);
            // Whoever stands in front of one of them is drawn with them. Otherwise that one's line would run over his back.
            bool before=!hidden && tint>=0 && depth>0 && height<VehiclesUpTo && Before(place);
            if (!hidden && !before && f.Outline==0) return;
            if (f.Outline==0) f.Drawn=0;
            f.Drawn=before ? 1 : Mathf.MoveTowards(f.Drawn,hidden ? 1 : 0,Time.unscaledDeltaTime/Fade);
            if (hidden || before) f.Outline=tint+1;
            else if (f.Drawn==0) f.Outline=0;
            bool shows=f.Outline>0;
            uint layer=shows ? 1u<<FirstLayer+f.Outline-1 : 0;
            Outline(f,layer);
            foreach (var man in f.Crew) Outline(man.Figure,layer);
            foreach (var man in f.Riders) if (man!=null) Outline(man.Figure,layer);
            if (!shows) return;
            // The compositing quad and its fading marks share a plane through the focus.
            if (depth<=0) return;
            Include(place,(radius+2)*scale,f.Outline-1);
            float there=f.Drawn*f.Opacity;
            if (there<1 && faints<MostFaint)
                faint[faints++]=new Vector4(place.x,place.y+.5f*Mathf.Min(radius,2)*scale,place.z,there);
        }

        bool Before(Vector3 place)
        {
            if (on) foreach (var other in coveredBefore)
                if (((Vector2)(other-place)).sqrMagnitude<(other.z+place.z)*(other.z+place.z)) return true;
            return false;
        }

        // Parts come and go with what he carries, so all of them are looked at every time.
        static void Outline(FieldView.Figure f,uint layer)
        {
            if (f.Renderers==null) return;
            foreach (var part in f.Renderers)
            {
                if (!part) continue;
                uint old=part.renderingLayerMask, wanted=old&~Layers|layer;
                if (old!=wanted) part.renderingLayerMask=wanted;
            }
        }

        void Include(Vector2 point,float radius,int tint)
        {
            tints|=1<<tint;
            low=Vector2.Min(low,point-Vector2.one*radius);
            high=Vector2.Max(high,point+Vector2.one*radius);
        }

        internal void Tracer(Vector3 tail,Vector3 head,float width,Color hot)
        {
            if (!Behind(head,1) && !Behind(tail,1)) return;
            var along=head-tail;
            var side=Vector3.Cross(along,forward).normalized*width;
            if (side!=Vector3.zero) Quad(tail-side,tail+side,head+side,head-side,0,hot);
        }

        internal void Flash(Vector3 at,float radius,float strength)
        {
            if (!Behind(at,1)) return;
            Vector3 x=right*radius, y=up*radius;
            Quad(at-x-y,at+x-y,at+x+y,at-x+y,1,new Color(1,.63f,.27f,strength));
        }

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float round,Color hot)
        {
            hot/=Mathf.Max(1,hot.maxColorComponent);
            corners.Add(a); corners.Add(b); corners.Add(c); corners.Add(d);
            shape.Add(new(-1,-1,round)); shape.Add(new(1,-1,round)); shape.Add(new(1,1,round)); shape.Add(new(-1,1,round));
            for (int i=0;i<4;i++) heat.Add(hot);
        }

        // Only the patch that holds the faint firs. Two metres a cell, narrower than the smallest pair of surveyed crowns.
        Vector4 FirBounds()
        {
            Vector2 first=Vector2.positiveInfinity,last=Vector2.negativeInfinity;
            foreach (var root in firs.Keys)
            {
                first=Vector2.Min(first,root);
                last=Vector2.Max(last,root);
            }
            var span=(last-first)/2;
            int size=Mathf.NextPowerOfTwo(1+(int)Mathf.Max(span.x,span.y));
            if (!faded || faded.width<size)
            {
                CoreUtils.Destroy(faded);
                faded=new Texture2D(size,size,TextureFormat.RFloat,false,true);
            }
            var gone=faded.GetPixelData<float>(0);
            for (int i=0;i<gone.Length;i++) gone[i]=0;
            foreach (var (root,fir) in firs)
            {
                var cell=(root-first)/2;
                gone[(int)cell.y*faded.width+(int)cell.x]=1-fir.Left;
            }
            faded.Apply(false,false);
            Shader.SetGlobalTexture("_FirsFaded",faded);
            return new Vector4(first.x,first.y,size,size);
        }

        void Receive(ScriptableRenderContext context,Camera camera)
        {
            Shader.SetGlobalVector("_FirBounds",camera==lens && firs.Count>0 ? FirBounds() : Vector4.zero);
            if (camera!=lens) return;
            if (tints==0 && corners.Count==0 && scouts.Count==0) return;
            if (corners.Count>0)
            {
                while (triangles.Count<corners.Count/4*6)
                {
                    int first=triangles.Count/6*4;
                    triangles.Add(first); triangles.Add(first+1); triangles.Add(first+2);
                    triangles.Add(first); triangles.Add(first+2); triangles.Add(first+3);
                }
                fire.Clear();
                fire.indexFormat=IndexFormat.UInt32;
                fire.SetVertices(corners);
                fire.SetUVs(0,shape);
                fire.SetColors(heat);
                fire.SetTriangles(triangles,0,corners.Count/4*6,0,false);
            }
            if (tints!=0)
            {
                // At the depth the lens looks from, the middle of its range.
                var middle=.5f*(low+high);
                var half=.5f*(high-low);
                float depth=Vector3.Dot(eye,forward)+(plane>0 ? plane : .5f*(lens.nearClipPlane+lens.farClipPlane));
                picture.SetVector(middleId,right*middle.x+up*middle.y+forward*depth);
                picture.SetVector(acrossId,right*half.x);
                picture.SetVector(riseId,up*half.y);
                for (int i=0;i<faints;i++) faint[i]-=(Vector4)middle;
                picture.SetVectorArray(faintId,faint);
                picture.SetVector(faintsId,new Vector4(half.x,half.y,faints));
            }
            // In the dark the same share of a light colour stands out more. x: the line, y: the dark that sets it off.
            float day=Landscape.DaylightFactor;
            picture.SetVector(lookId,new Vector4(Mathf.Lerp(.5f,.65f,day),.35f,0,
                2*lens.orthographicSize/lens.pixelHeight));
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
        }

        sealed class ShapeData { public RendererListHandle[] lists; public ThroughHouses source; }
        sealed class PictureData { public TextureHandle shapes,shapeDepth,sceneDepth; public ThroughHouses source; }

        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
        {
            var target=frame.Get<UniversalResourceData>();
            if (target.isActiveTargetBackBuffer || !target.cameraDepthTexture.IsValid()) return;
            TextureHandle colours=default, depths=default;
            var size=graph.GetTextureDesc(target.cameraDepthTexture);
            // The finished picture can be larger than the one its depth was drawn in.
            picture.SetVector(sheetId,new Vector4(size.width,size.height,
                (float)size.width/graph.GetTextureDesc(target.activeColorTexture).width));
            if (tints!=0)
            {
                var sheet=new TextureDesc(size.width,size.height)
                    { name="Behind houses", format=UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, clearBuffer=true, clearColor=Color.clear };
                colours=graph.CreateTexture(sheet);
                sheet.name="Behind houses, depth";
                sheet.format=UnityEngine.Experimental.Rendering.GraphicsFormat.D32_SFloat;
                depths=graph.CreateTexture(sheet);
                using var shapePass=graph.AddRasterRenderPass<ShapeData>("Behind houses",out var data);
                data.source=this;
                data.lists??=new RendererListHandle[Fallen+1];
                var culled=frame.Get<UniversalRenderingData>().cullResults;
                for (int i=0;i<=Fallen;i++)
                {
                    if ((tints&1<<i)==0) continue;
                    data.lists[i]=graph.CreateRendererList(new RendererListDesc(drawn,culled,lens)
                    {
                        renderQueueRange=RenderQueueRange.opaque, sortingCriteria=SortingCriteria.CommonOpaque,
                        overrideMaterial=shapes[i], overrideMaterialPassIndex=0, renderingLayerMask=1u<<FirstLayer+i
                    });
                    shapePass.UseRendererList(data.lists[i]);
                }
                shapePass.SetRenderAttachment(colours,0);
                shapePass.SetRenderAttachmentDepth(depths);
                shapePass.SetRenderFunc(static (ShapeData data,RasterGraphContext context) =>
                {
                    var source=data.source;
                    for (int i=0;i<=Fallen;i++)
                        if ((source.tints&1<<i)!=0) context.cmd.DrawRendererList(data.lists[i]);
                });
            }
            using var pass=graph.AddRasterRenderPass<PictureData>("Through houses",out var seen);
            (seen.source,seen.shapes,seen.shapeDepth,seen.sceneDepth)=(this,colours,depths,target.cameraDepthTexture);
            pass.UseTexture(seen.sceneDepth);
            if (tints!=0)
            {
                pass.UseTexture(colours);
                pass.UseTexture(depths);
            }
            pass.SetRenderAttachment(target.activeColorTexture,0,AccessFlags.ReadWrite);
            pass.SetRenderFunc(static (PictureData data,RasterGraphContext context) =>
            {
                var source=data.source;
                source.picture.SetTexture(sceneDepthId,data.sceneDepth);
                if (source.tints!=0)
                {
                    source.picture.SetTexture(shapesId,data.shapes);
                    source.picture.SetTexture(shapeDepthId,data.shapeDepth);
                    context.cmd.DrawProcedural(Matrix4x4.identity,source.picture,1,MeshTopology.Triangles,6);
                }
                if (source.corners.Count>0) context.cmd.DrawMesh(source.fire,Matrix4x4.identity,source.picture,0,2);
                foreach (var scout in source.scouts)
                    context.cmd.DrawProcedural(scout,source.picture,3,MeshTopology.Triangles,6);
            });
        }
    }
}
