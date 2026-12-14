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
        readonly CameraOverrideOption originalDepth;
        readonly ColorAdjustments color;
        readonly LiftGammaGain grade;
        readonly Bloom bloom;
        readonly int originalMap, originalTextures;
        readonly float originalDistance, originalScale;
        int pixels;

        internal VideoSettings(Preferences prefs,Camera lens)
        {
            this.prefs=prefs;
            pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            originalMap=pipeline.mainLightShadowmapResolution;
            originalDistance=pipeline.shadowDistance;
            originalScale=pipeline.renderScale;
            originalTextures=QualitySettings.globalTextureMipmapLimit;
            camera=lens.GetUniversalAdditionalCameraData();
            originalDepth=camera.requiresDepthOption;
            var volume=lens.gameObject.AddComponent<Volume>();
            volume.isGlobal=true;
            volume.priority=100;
            var profile=volume.profile;
            color=profile.Add<ColorAdjustments>();
            bloom=profile.Add<Bloom>();
            // Shape the scene in URP's existing color LUT. Leave black at
            // zero and keep the player's contrast and exposure independent.
            grade=profile.Add<LiftGammaGain>();
            bloom.threshold.Override(1.12f);
            Apply(true);
        }

        void ApplyLighting()
        {
            // The ambient gradient lights models. The ground and foliage
            // also receive the directional light, even with post disabled.
            var sun=RenderSettings.sun;
            switch (prefs.Lighting.Value)
            {
                case 1: // Overcast: diffuse sky replaces much of the direct light.
                    sun.color=new Color(.944f,.973f,1);
                    sun.intensity=2.25f;
                    sun.shadowStrength=.48f;
                    RenderSettings.ambientSkyColor=new Color(.765f,.817f,.89f);
                    RenderSettings.ambientEquatorColor=new Color(.585f,.644f,.701f);
                    RenderSettings.ambientGroundColor=new Color(.47f,.466f,.436f);
                    grade.gamma.Override(new Vector4(.985f,1,1.012f,-.035f));
                    grade.gain.Override(new Vector4(1,1,1,.105f));
                    color.saturation.Override(-9);
                    break;
                case 2: // Golden hour: keep blue fill in the shade.
                    sun.color=new Color(1,.818f,.604f);
                    sun.intensity=3.91f;
                    sun.shadowStrength=.96f;
                    RenderSettings.ambientSkyColor=new Color(.608f,.69f,.91f);
                    RenderSettings.ambientEquatorColor=new Color(.491f,.51f,.64f);
                    RenderSettings.ambientGroundColor=new Color(.52f,.395f,.302f);
                    grade.gamma.Override(new Vector4(.995f,.992f,1.025f,-.065f));
                    grade.gain.Override(new Vector4(1.035f,1,.96f,.14f));
                    color.saturation.Override(4);
                    break;
                default:
                    sun.color=new Color(1,.915f,.786f);
                    sun.intensity=3.28f;
                    sun.shadowStrength=.88f;
                    RenderSettings.ambientSkyColor=new Color(.666f,.785f,.934f);
                    RenderSettings.ambientEquatorColor=new Color(.56f,.615f,.682f);
                    RenderSettings.ambientGroundColor=new Color(.486f,.465f,.412f);
                    grade.gamma.Override(new Vector4(.99f,1,1.018f,-.075f));
                    grade.gain.Override(new Vector4(1.012f,1,.985f,.135f));
                    color.saturation.Override(7);
                    break;
            }
        }

        internal void Apply(bool changeWindow)
        {
            if (QualitySettings.globalTextureMipmapLimit!=prefs.Textures.Value)
                QualitySettings.globalTextureMipmapLimit=prefs.Textures.Value;
            pipeline.mainLightShadowmapResolution=prefs.ShadowMap.Value;
            pipeline.shadowDistance=prefs.Distance.Value;
            camera.renderPostProcessing=prefs.Post.Enabled;
            // Ray integration ends at the opaque scene, including roofs and
            // the excavated ground. Low particles keep the original pipeline.
            camera.requiresDepthOption=FieldEffects.SmokeSteps(prefs.Particles.Value)>0 ?
                CameraOverrideOption.On : originalDepth;
            ApplyLighting();
            bloom.intensity.Override(prefs.Bloom.Value*.001f);
            color.postExposure.Override(prefs.Exposure.Factor);
            color.contrast.Override(prefs.Contrast.Value);
            pixels=0;
            if (!changeWindow || Application.isEditor || Application.platform==RuntimePlatform.WebGLPlayer || SavedOptions.Check) return;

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
            pipeline.mainLightShadowmapResolution=originalMap;
            pipeline.shadowDistance=originalDistance;
            pipeline.renderScale=originalScale;
            if (camera) camera.requiresDepthOption=originalDepth;
            QualitySettings.globalTextureMipmapLimit=originalTextures;
        }
    }
}
