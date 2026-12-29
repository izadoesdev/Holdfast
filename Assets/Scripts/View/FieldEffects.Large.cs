using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // A cloud larger on the screen than its film has nothing finer to show than every second dot. Such clouds are drawn at half the
    // width and height into a picture of their own and laid over the whole one (Billows.shader). Everything smaller, and every
    // smoke screen, stays at full size: before that picture what lies behind the large clouds, after it what lies in front.
    public sealed partial class FieldEffects
    {
        const int FilmDots=512, Across=64, Down=36;
        static readonly int LargeSpan=Shader.PropertyToID("_LargeSpan");
        CloudVertex[] sorted=new CloudVertex[WorkingQuads*4];
        (int left,int right,int bottom,int top)[] spans=new (int,int,int,int)[WorkingQuads];
        byte[] places=new byte[WorkingQuads];
        readonly ulong[] taken=new ulong[Down];
        readonly int[] runs=new int[3]; // corners behind the small picture, in it and in front of it
        readonly SubMeshDescriptor[] parts=new SubMeshDescriptor[3];
        MeshRenderer chimneys;
        Material overlay;
        Material[] fullSize;
        AheadPass large, shading;
        Camera halved; // whose picture has large clouds in it now

        void OpenLarge()
        {
            // Queues keep the order: what lies behind, the small picture, the places it leaves, what lies in front.
            Material After(int step) => new(smoke) { renderQueue=smoke.renderQueue+step };
            var (left,front)=(After(2),After(3));
            left.SetFloat("_Left",(float)CompareFunction.NotEqual);
            chimneys.sharedMaterials=fullSize=new[] { smoke, left, front };
            overlay=new Material(Resources.Load<Shader>("Field/Billows"));
            var coarse=new Material(smoke);
            coarse.SetFloat("_Coarse",1);
            large=new("Large clouds","_LargeClouds",clouds,1,coarse,2,GraphicsFormat.R16G16B16A16_SFloat);
            // What all clouds keep of the sun adds up in a picture of its own (PlumeShade).
            var sum=new Material(smoke);
            sum.EnableKeyword("_CLOUD_DEPTH");
            sum.SetFloat("_Keeps",(float)BlendMode.One);
            shading=new("Cloud shade","_CloudShade",shade,0,sum,1,GraphicsFormat.R16_SFloat);
            RenderPipelineManager.beginCameraRendering+=ReceiveLarge;
        }

        void CloseLarge()
        {
            RenderPipelineManager.beginCameraRendering-=ReceiveLarge;
            UnityEngine.Object.Destroy(fullSize[1]); UnityEngine.Object.Destroy(fullSize[2]); UnityEngine.Object.Destroy(overlay);
            large.Dispose(); shading.Dispose();
        }

        // Sorts the corners of this picture, which come from far to near, into the three runs.
        void FindLarge()
        {
            int count=cloudCount/4;
            (runs[0],runs[1],runs[2])=(cloudCount,0,0);
            if (count==0 || volumeSteps<=0 || lens.orthographic) return;
            if (places.Length<count) { Array.Resize(ref places,cloud.Length/4); Array.Resize(ref spans,cloud.Length/4); }
            var view=lens.projectionMatrix*lens.worldToCameraMatrix;
            float dots=lens.pixelHeight*UniversalRenderPipeline.asset.renderScale*.5f*lens.projectionMatrix.m11, near=lens.nearClipPlane;
            bool any=false;
            int whole=0; // the first strip of the same picture
            for (int i=0;i<count;i++)
            {
                float x0=1, x1=-1, y0=1, y1=-1, depth=0;
                for (int k=4*i;k<4*i+4;k++)
                {
                    var p=cloud[k].Position;
                    float w=view.m30*p.x+view.m31*p.y+view.m32*p.z+view.m33;
                    depth+=.25f*w;
                    if (w<near) { x0=y0=-1; x1=y1=1; continue; } // behind the eye: it may be anywhere
                    float x=(view.m00*p.x+view.m01*p.y+view.m02*p.z+view.m03)/w, y=(view.m10*p.x+view.m11*p.y+view.m12*p.z+view.m13)/w;
                    x0=Mathf.Min(x0,x); x1=Mathf.Max(x1,x); y0=Mathf.Min(y0,y); y1=Mathf.Max(y1,y);
                }
                spans[i]=x1<=-1 || x0>=1 || y1<=-1 || y0>=1 ? (1,0,1,0) : (Cell(x0,Across),Cell(x1,Across),Cell(y0,Down),Cell(y1,Down));
                ref readonly var corner=ref cloud[4*i];
                // Weather.shader reads the same: below -8 a picture of a film, 768 steps of 1024 above its number a smoke screen.
                places[i]=(byte)(corner.UV.w>=-8 ? Small : Mathf.Abs(corner.UV.z)>=768*1024 ? Curtain : corner.Tint.b*dots>=FilmDots*Mathf.Max(near,depth) ? Big : Small);
                // What the wind bends is one picture in several strips. They stay together, or a line would show between two of them.
                if (i>0 && (corner.Position-cloud[4*i-3].Position).sqrMagnitude<1e-6f && (cloud[4*i+3].Position-cloud[4*i-2].Position).sqrMagnitude<1e-6f)
                {
                    var (span,place)=(Both(spans[whole],spans[i]),Math.Max(places[whole],places[i]));
                    for (int k=whole;k<=i;k++) (spans[k],places[k])=(span,place);
                }
                else whole=i;
                any|=places[i]==Big && spans[i].right>=spans[i].left;
            }
            if (!any) return;
            // A screen that lies between two large clouds keeps its size, so all behind it keeps its own as well.
            int first=0;
            for (int held;(held=Place(first,count))>=0;) first=held+1;
            if (runs[1]==0) return;
            var reach=(left:Across,right:-1,bottom:Down,top:-1);
            int asked=0;
            for (int i=0;i<count;i++)
            {
                var span=spans[i];
                if (places[i]>>4!=1 || span.right<span.left) continue;
                reach=Both(reach,span);
                if (i==0 || span!=spans[i-1]) asked+=Cells(span); // the strips of one picture count once
            }
            // Laying the small picture over costs a third of one cloud as large as itself, and drawing at half size spares two
            // thirds of each. So it pays from half its size on, and a chip that has to begin one more picture wants more than that.
            if (asked<Cells(reach)) { (runs[0],runs[1],runs[2])=(cloudCount,0,0); return; }
            if (sorted.Length<cloud.Length) sorted=new CloudVertex[cloud.Length];
            Span<int> to=stackalloc int[] { 0, runs[0], runs[0]+runs[1] };
            for (int i=0;i<count;i++)
            {
                int place=places[i]>>4;
                Array.Copy(cloud,4*i,sorted,to[place],4);
                to[place]+=4;
            }
            (cloud,sorted)=(sorted,cloud);
            overlay.SetVector(LargeSpan,new Vector4(2f*reach.left/Across-1,2f*reach.bottom/Down-1,2f*(reach.right+1)/Across-1,2f*(reach.top+1)/Down-1));

            static int Cells((int left,int right,int bottom,int top) of) => (of.right-of.left+1)*(of.top-of.bottom+1);
            static (int left,int right,int bottom,int top) Both((int left,int right,int bottom,int top) a,(int left,int right,int bottom,int top) b) =>
                a.right<a.left ? b : b.right<b.left ? a :
                (Mathf.Min(a.left,b.left),Mathf.Max(a.right,b.right),Mathf.Min(a.bottom,b.bottom),Mathf.Max(a.top,b.top));
            static int Cell(float at,int cells) => Mathf.Clamp((int)((at+1)*.5f*cells),0,cells-1);
        }

        const int Small=0, Big=1, Curtain=2;

        // Everything that lies over a large cloud, by itself or by way of others, comes after it, and everything under one before
        // it. Only what does both is drawn among them. Returns the last smoke screen that would, or -1.
        int Place(int first,int count)
        {
            Array.Clear(taken,0,Down);
            for (int i=first;i<count;i++)
            {
                bool over=(places[i]&15)==Big || Takes(i);
                if (over) Take(i);
                places[i]=(byte)(places[i]&15 | (over ? 16 : 0));
            }
            for (int i=0;i<first;i++) places[i]&=15;
            Array.Clear(taken,0,Down);
            (runs[0],runs[1],runs[2])=(0,0,0);
            for (int i=count-1;i>=0;i--)
            {
                int kind=places[i]&15;
                bool under=kind==Big && i>=first || Takes(i);
                if (under) Take(i);
                int place=(places[i]&16)==0 ? 0 : under ? 1 : 2;
                if (place==1 && kind==Curtain) return i;
                places[i]=(byte)(kind | place<<4);
                runs[place]+=4;
            }
            return -1;
        }

        static ulong Row(int left,int right) => ~0UL>>63-(right-left)<<left;

        bool Takes(int i)
        {
            var (left,right,bottom,top)=spans[i];
            if (right<left) return false;
            ulong mask=Row(left,right);
            for (int y=bottom;y<=top;y++) if ((taken[y]&mask)!=0) return true;
            return false;
        }

        void Take(int i)
        {
            var (left,right,bottom,top)=spans[i];
            if (right<left) return;
            ulong mask=Row(left,right);
            for (int y=bottom;y<=top;y++) taken[y]|=mask;
        }

        // Only while its lens is drawn, as with the dust (DustView.Receive).
        void ReceiveLarge(ScriptableRenderContext context,Camera drawn)
        {
            if (drawn!=lens) return;
            var renderer=drawn.GetUniversalAdditionalCameraData().scriptableRenderer;
            if (halved) renderer.EnqueuePass(large);
            if (shading.Any || !shading.Built) renderer.EnqueuePass(shading);
        }

        void ShowClouds()
        {
            halved=null;
            // A mesh that grows sets its first part to the whole of it.
            if (cloudCount>clouds.vertexCount) clouds.subMeshCount=1;
            if (Fit<CloudVertex>(clouds,cloudCount,faces)) clouds.SetVertexBufferData(cloud,0,0,cloudCount,0,MeshUpdateFlags.DontRecalculateBounds);
            // Taken from the corners themselves. The mesh would count those in that nobody has written yet, whatever their memory
            // held before. The three parts change together, because one by one each lies over what another held in the last picture.
            var bounds=new Bounds();
            if (cloudCount>0)
            {
                Vector3 low=cloud[0].Position, high=low;
                for (int i=1;i<cloudCount;i++)
                {
                    ref readonly var p=ref cloud[i].Position;
                    if (p.x<low.x) low.x=p.x; else if (p.x>high.x) high.x=p.x;
                    if (p.y<low.y) low.y=p.y; else if (p.y>high.y) high.y=p.y;
                    if (p.z<low.z) low.z=p.z; else if (p.z>high.z) high.z=p.z;
                }
                bounds.SetMinMax(low,high);
            }
            for (int i=0,start=0;i<3;start+=runs[i++])
                parts[i]=new(start/4*6,runs[i]/4*6) { bounds=bounds, firstVertex=start, vertexCount=runs[i] };
            clouds.SetSubMeshes(parts,MeshUpdateFlags.DontRecalculateBounds);
            clouds.bounds=bounds;
            (large.Any,large.Twice)=(runs[1]>0,false);
            // The first picture of a battle comes behind the loading page, and builds there what the small one needs.
            if (runs[1]==0 && large.Built) return;
            large.Paint.SetFloat(Steps,volumeSteps);
            for (int i=1;i<3;i++) fullSize[i].SetFloat(Steps,volumeSteps);
            halved=lens;
            LayOver();
        }

        void LayOver(MaterialPropertyBlock more=null)
        {
            var view=lens.transform;
            Graphics.RenderPrimitives(new RenderParams(overlay) { camera=lens, matProps=more,
                worldBounds=new Bounds(view.position+view.forward*(2*lens.nearClipPlane+1),Vector3.one) },MeshTopology.Triangles,6);
        }

        // One part of a mesh in a picture of its own, a whole number of times smaller than the whole one. After the depth of everything
        // is known and before the first thing is painted, so that the whole picture is never put aside.
        sealed class AheadPass : ScriptableRenderPass
        {
            sealed class Data { public AheadPass source; }
            readonly string name;
            readonly int shown, part, smaller;
            readonly GraphicsFormat format;
            readonly Mesh mesh;
            internal readonly Material Paint;
            internal bool Any, Twice; // there is something to draw, and it is weighed: the second time leaves no trace
            internal bool Built { get; private set; }
            readonly MaterialPropertyBlock trace=new();
            internal readonly MaterialPropertyBlock None=new();
            readonly Mesh nothing=new() { name="No cloud" };

            internal AheadPass(string name,string shown,Mesh mesh,int part,Material paint,int smaller,GraphicsFormat format)
            {
                (this.name,this.shown,this.mesh,this.part,Paint,this.smaller,this.format)=(name,Shader.PropertyToID(shown),mesh,part,paint,smaller,format);
                None.SetFloat(Again,1);
                Fit<CloudVertex>(nothing,4,new());
                nothing.SetVertexBufferData(new CloudVertex[4],0,0,4);
                nothing.SetSubMesh(0,new SubMeshDescriptor(0,6));
                renderPassEvent=RenderPassEvent.BeforeRenderingOpaques;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            internal void Dispose()
            {
                UnityEngine.Object.Destroy(Paint); UnityEngine.Object.Destroy(nothing);
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var target=frame.Get<UniversalResourceData>();
                if (!target.cameraDepthTexture.IsValid()) return;
                var whole=frame.Get<UniversalCameraData>().cameraTargetDescriptor;
                var own=graph.CreateTexture(new TextureDesc((whole.width+smaller-1)/smaller,(whole.height+smaller-1)/smaller) { name=name,
                    format=format, filterMode=FilterMode.Bilinear, clearBuffer=true, clearColor=Color.clear });
                using var builder=graph.AddRasterRenderPass<Data>(name,out var data);
                data.source=this;
                builder.UseTexture(target.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(own,0);
                builder.SetGlobalTextureAfterPass(own,shown);
                builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                {
                    var pass=data.source;
                    if (!pass.Built) context.cmd.DrawMesh(pass.nothing,Matrix4x4.identity,pass.Paint,0,0,pass.trace);
                    pass.Built=true;
                    if (pass.Any) context.cmd.DrawMesh(pass.mesh,Matrix4x4.identity,pass.Paint,pass.part,0,pass.trace);
                    if (pass.Twice) context.cmd.DrawMesh(pass.mesh,Matrix4x4.identity,pass.Paint,pass.part,0,pass.None);
                });
            }
        }
    }
}
