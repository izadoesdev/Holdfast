using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // Owned by the persistent camera, not by an individual battle.
    internal sealed class VideoSettings
    {
        readonly Preferences prefs;
        readonly UniversalRenderPipelineAsset pipeline;
        readonly UniversalAdditionalCameraData camera;
        readonly ColorAdjustments color;
        readonly Bloom bloom;
        readonly ScreenSpaceAmbientOcclusionVolumeOverride ao;
        readonly int originalSamples, originalMap, originalTextures;
        readonly float originalDistance, originalScale;
        int pixels;

        internal VideoSettings(Preferences prefs,Camera lens)
        {
            this.prefs=prefs;
            pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            originalSamples=pipeline.msaaSampleCount;
            originalMap=pipeline.mainLightShadowmapResolution;
            originalDistance=pipeline.shadowDistance;
            originalScale=pipeline.renderScale;
            originalTextures=QualitySettings.globalTextureMipmapLimit;
            camera=lens.GetUniversalAdditionalCameraData();
            var volume=lens.gameObject.AddComponent<Volume>();
            volume.isGlobal=true;
            volume.priority=100;
            var profile=volume.profile;
            color=profile.Add<ColorAdjustments>();
            bloom=profile.Add<Bloom>();
            ao=profile.Add<ScreenSpaceAmbientOcclusionVolumeOverride>(true);
            ao.afterOpaque=true;
            ao.depthSource=ScreenSpaceAmbientOcclusionDepthSource.Depth;
            ao.falloffDistance=180;
            Apply(true);
        }

        internal void Apply(bool changeWindow)
        {
            int limit=prefs.Frames.Value;
            QualitySettings.vSyncCount=limit==0?1:0;
            Application.targetFrameRate=limit==0?-1:limit;
            if (QualitySettings.globalTextureMipmapLimit!=prefs.Textures.Value)
                QualitySettings.globalTextureMipmapLimit=prefs.Textures.Value;
            RenderSettings.sun.shadows=(LightShadows)prefs.Shadows.Value;
            pipeline.msaaSampleCount=prefs.AA.Value;
            pipeline.mainLightShadowmapResolution=prefs.ShadowMap.Value;
            pipeline.shadowDistance=prefs.Distance.Value;
            camera.renderPostProcessing=prefs.Post.Enabled;
            bloom.intensity.Override(prefs.Bloom.Value*.001f);
            color.postExposure.Override(prefs.Exposure.Factor);
            color.contrast.Override(prefs.Contrast.Value);
            ao.intensity=prefs.AO.Enabled?.6f:0;
            pixels=0;
            if (!changeWindow || Application.isEditor || Application.isBatchMode) return;

            var mode=prefs.Window.Value switch
            {
                2 => FullScreenMode.ExclusiveFullScreen,
                1 => FullScreenMode.FullScreenWindow,
                _ => FullScreenMode.Windowed
            };
            var desktop=Screen.currentResolution;
            int size=prefs.Size.Value;
            bool window=mode==FullScreenMode.Windowed;
            int width=size!=0?size/10000:window?Screen.width:desktop.width;
            int height=size!=0?size%10000:window?Screen.height:desktop.height;
            if (mode==FullScreenMode.ExclusiveFullScreen)
                Screen.SetResolution(width,height,mode,prefs.Rates[prefs.Refresh.Selected]);
            else if (mode!=Screen.fullScreenMode || width!=Screen.width || height!=Screen.height)
                Screen.SetResolution(width,height,mode);
        }

        internal void UpdateScale()
        {
            int next=Screen.width*Screen.height;
            if (next<=0 || next==pixels) return;
            pixels=next;
            float scale=prefs.Scale.Enabled?prefs.Scale.Factor:Mathf.Clamp(Mathf.Sqrt(2457600f/pixels),.58f,1);
            if (Mathf.Abs(scale-pipeline.renderScale)>.001f) pipeline.renderScale=scale;
        }

        internal void Restore()
        {
            if (!pipeline) return;
            pipeline.msaaSampleCount=originalSamples;
            pipeline.mainLightShadowmapResolution=originalMap;
            pipeline.shadowDistance=originalDistance;
            pipeline.renderScale=originalScale;
            QualitySettings.globalTextureMipmapLimit=originalTextures;
        }
    }
}
