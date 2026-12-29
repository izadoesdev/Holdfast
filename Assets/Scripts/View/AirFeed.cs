using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // The aircraft's picture arrives over a radio link that carries only so much. What is new in it
    // comes through coarse and sharpens as the rest follows. The readouts are drawn on the ground.
    internal sealed class AirFeed : ScriptableRenderPass
    {
        // docs/FORMULAS.md, "Picture from the aircraft".
        const float Width=1280, Height=720, LinkRate=4e6f, BitsPerPixel=1;
        // How often a second the link could send the whole picture anew.
        internal const float Refresh=LinkRate/(Width*Height*BitsPerPixel);
        static readonly int coarse=Shader.PropertyToID("_Coarse");

        readonly Material material=new(Resources.Load<Shader>("Field/AirFeed")) { hideFlags=HideFlags.HideAndDontSave };
        (Vector2 center,float span,bool infrared)? sent;
        float owed;

        internal AirFeed()
        {
            renderPassEvent=RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture=true;
        }

        // The next picture shares nothing with the last one.
        internal void Cut() => sent=null;

        // The share of the picture still to come. Ground that stays in view is only moved, so it costs nothing.
        internal float Owe(Vector2 center,float span,bool infrared,float dt)
        {
            float kept=0;
            if (sent is { } last && last.infrared==infrared)
            {
                float scale=Mathf.Min(1,last.span/span);
                kept=scale*scale*Mathf.Clamp01(1-(center-last.center).magnitude/span);
            }
            sent=(center,span,infrared);
            return owed=Mathf.Clamp01(Mathf.Min(1,owed+1-kept)-dt*Refresh);
        }

        // Paused, the whole picture has arrived.
        internal void Settle(Vector2 center,float span,bool infrared) => (sent,owed)=((center,span,infrared),0);

        internal void Show(ScriptableRenderer renderer,float missing)
        {
            if (missing<=0) return;
            material.SetFloat(coarse,missing);
            renderer.EnqueuePass(this);
        }

        internal void Release() => CoreUtils.Destroy(material);

        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
        {
            var picture=frame.Get<UniversalResourceData>();
            if (picture.isActiveTargetBackBuffer) return;
            var from=picture.activeColorTexture;
            var shape=graph.GetTextureDesc(from);
            shape.name="Aircraft picture";
            shape.clearBuffer=false;
            shape.msaaSamples=MSAASamples.None;
            var to=graph.CreateTexture(shape);
            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(from,to,material,0),"Aircraft picture");
            picture.cameraColor=to;
        }
    }
}
