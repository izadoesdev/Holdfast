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
        readonly AntialiasingMode originalAA;
        readonly bool originalPost;
        readonly ColorAdjustments color;
        readonly LiftGammaGain grade;
        readonly ColorCurves fieldCurves;
        readonly Bloom bloom;
        readonly Volume feed;
        readonly ColorAdjustments feedColor;
        readonly LiftGammaGain feedGrade;
        readonly ColorCurves heat;
        readonly Bloom diffusion;
        bool thermal;
        float feedExposure;
        readonly int originalMap, originalTextures;
        readonly float originalDistance, originalScale;
        int pixels, lighting=-1;
        float phase;
        (Light sun,float day,float night,float beam) orbitLight;
        internal const int Cycle=3, Moonlight=4;
        internal const float Period=720;

        // An eight-minute day and four-minute night. The clock starts one
        // hour past sunrise and runs on the same time as wind and waves.
        internal static float Hour(float seconds)
        {
            float t=Mathf.Repeat(seconds+40,Period);
            return t<480 ? 6+t/40 : Mathf.Repeat(18+(t-480)/20,24);
        }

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
            originalAA=camera.antialiasing;
            originalPost=camera.renderPostProcessing;
            var volume=lens.gameObject.AddComponent<Volume>();
            volume.isGlobal=true;
            volume.priority=100;
            var profile=volume.profile;
            color=profile.Add<ColorAdjustments>();
            bloom=profile.Add<Bloom>();
            // The sun, ambient sky and materials already supply the colour.
            // Separate shade from sunlit surfaces without tinting neutral greys
            // or driving bright salt and glints into the top of the LUT.
            grade=profile.Add<LiftGammaGain>();
            fieldCurves=profile.Add<ColorCurves>();
            var tone=fieldCurves.master;
            tone.value.AddKey(.055f,.044f);
            tone.value.AddKey(.18f,.16f);
            tone.value.AddKey(.48f,.52f);
            tone.value.AddKey(.76f,.82f);
            for (int i=0;i<6;i++) tone.value.SmoothTangents(i,0);
            tone.overrideState=true;
            // URP uses 0.5 for unchanged saturation. Keep muted kit and soil
            // distinct while compressing the strongest paint and crop colours.
            var chroma=fieldCurves.satVsSat;
            chroma.value.AddKey(0,.5f);
            chroma.value.AddKey(.45f,.5f);
            chroma.value.AddKey(1,.41f);
            chroma.overrideState=true;
            bloom.threshold.Override(1.12f);
            // Above the field's flash colours, limit how much a pinpoint
            // reflection can light its neighbours. The reflection stays HDR.
            bloom.clamp.value=8;
            // Disable the entire override between sorties. The lighting clock
            // and the normal profile keep their own current values underneath.
            feed=lens.gameObject.AddComponent<Volume>();
            feed.enabled=false;
            feed.isGlobal=true;
            feed.priority=volume.priority+1;
            var look=feed.profile;
            feedColor=look.Add<ColorAdjustments>();
            feedGrade=look.Add<LiftGammaGain>();
            // Both quality profiles use URP's linear LDR LUT. After desaturation
            // its three curves see the same luminance. Keep the cold end blue
            // graphite, roll through brass, and let hot highlights go ivory.
            heat=look.Add<ColorCurves>();
            HeatRamp(heat.red,   .012f,.077f,.32f,.875f,.993f);
            HeatRamp(heat.green, .027f,.104f,.172f,.407f,.808f);
            HeatRamp(heat.blue,  .041f,.124f,.092f,.091f,.461f);
            heat.active=false;
            var fringe=look.Add<Vignette>();
            fringe.intensity.Override(.32f);
            fringe.smoothness.Override(.56f);
            diffusion=look.Add<Bloom>();
            Apply(true);
            UpdateLighting(0);
        }

        // Author once in the volume's own textures. Switching cameras only
        // toggles the override, including while paused or changing quality.
        static void HeatRamp(TextureCurveParameter channel,float a,float b,float c,float d,float e)
        {
            var curve=channel.value;
            curve.AddKey(.04f,a);
            curve.AddKey(.14f,b);
            curve.AddKey(.25f,c);
            curve.AddKey(.46f,d);
            curve.AddKey(.73f,e);
            for (int i=0;i<7;i++) curve.SmoothTangents(i,0);
            channel.overrideState=true;
        }

        // Use one shadow map for both the sun and the moon. Near the horizon
        // the direct light fades into the sky before the next arc starts.
        void Orbit(Light sun,float hour)
        {
            float angle=(hour-12)*Mathf.Deg2Rad*15;
            float height=Mathf.Cos(angle);
            float day=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.06f,.79f,height));
            float night=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.15f,-.36f,height));
            float warmth=1-day-night;
            float altitude=Mathf.Abs(height);
            float elevation=9+(height>0 ? 49 : 26)*altitude;
            sun.transform.rotation=Quaternion.Euler(elevation,15*(hour-12),0);
            Landscape.Skylight(sun,warmth,night);

            // The shadows and haze still move through full daylight and deep night.
            float beam=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.012f,.24f,altitude));
            if (orbitLight==(sun,day,night,beam)) return;
            sun.color=Color.Lerp(Color.Lerp(new Color(1,.684f,.411f),new Color(1,.952f,.87f),day),
                new Color(.535f,.706f,1),night);
            sun.intensity=Mathf.Lerp(.46f,Mathf.Lerp(Mathf.Lerp(4.25f,2.32f,day),.84f,night),beam);
            sun.shadowStrength=(.94f-.12f*day-.22f*night)*beam;

            RenderSettings.ambientSkyColor=Color.Lerp(Color.Lerp(new Color(.57f,.627f,.873f),new Color(.666f,.785f,.934f),day),
                new Color(.225f,.324f,.514f),night);
            RenderSettings.ambientEquatorColor=Color.Lerp(Color.Lerp(new Color(.56f,.461f,.559f),new Color(.56f,.615f,.682f),day),
                new Color(.176f,.231f,.345f),night);
            RenderSettings.ambientGroundColor=Color.Lerp(Color.Lerp(new Color(.54f,.355f,.261f),new Color(.486f,.465f,.412f),day),
                new Color(.142f,.166f,.25f),night);
            Grade();
            orbitLight=(sun,day,night,beam);
        }

        internal bool UpdateLighting(float seconds)
        {
            int next=prefs.Lighting.Value;
            if (lighting==next && (lighting!=Cycle || phase==seconds)) return false;
            lighting=next;
            phase=seconds;
            var sun=RenderSettings.sun;
            if (lighting==Cycle || lighting==Moonlight)
                Orbit(sun,lighting==Cycle ? Hour(phase) : 0);
            else
            {
                orbitLight=default;
                FixedLight(sun);
                Grade();
            }
            return true;
        }

        void Grade()
        {
            // Follow the same twilight transition as the terrain and lamps.
            // Open the low end at night without lifting black or brightening windows.
            float night=1-Landscape.DaylightFactor;
            grade.gamma.Override(new Vector4(1,1,1,.105f*night));
            color.saturation.Override(lighting==1 ? -9 : Mathf.Lerp(-4,-17,night));
        }

        void FixedLight(Light sun)
        {
            sun.transform.rotation=lighting==2 ? Quaternion.Euler(18,104,0) : Landscape.Afternoon;
            Landscape.Skylight(sun,lighting==2 ? .64f : 0,0,lighting==1);
            switch (lighting)
            {
                case 1: // Overcast: diffuse sky replaces much of the direct light.
                    sun.color=new Color(.944f,.973f,1);
                    sun.intensity=1.78f;
                    sun.shadowStrength=.29f;
                    RenderSettings.ambientSkyColor=new Color(.765f,.817f,.89f);
                    RenderSettings.ambientEquatorColor=new Color(.585f,.644f,.701f);
                    RenderSettings.ambientGroundColor=new Color(.47f,.466f,.436f);
                    break;
                case 2: // Golden hour: keep blue fill in the shade.
                    sun.color=new Color(1,.818f,.604f);
                    sun.intensity=3.91f;
                    sun.shadowStrength=.96f;
                    RenderSettings.ambientSkyColor=new Color(.608f,.69f,.91f);
                    RenderSettings.ambientEquatorColor=new Color(.491f,.51f,.64f);
                    RenderSettings.ambientGroundColor=new Color(.52f,.395f,.302f);
                    break;
                default:
                    sun.color=new Color(1,.915f,.786f);
                    sun.intensity=3.28f;
                    sun.shadowStrength=.88f;
                    RenderSettings.ambientSkyColor=new Color(.666f,.785f,.934f);
                    RenderSettings.ambientEquatorColor=new Color(.56f,.615f,.682f);
                    RenderSettings.ambientGroundColor=new Color(.486f,.465f,.412f);
                    break;
            }
        }

        internal void Apply(bool changeWindow)
        {
            if (QualitySettings.globalTextureMipmapLimit!=prefs.Textures.Value)
                QualitySettings.globalTextureMipmapLimit=prefs.Textures.Value;
            pipeline.mainLightShadowmapResolution=prefs.ShadowMap.Value;
            pipeline.shadowDistance=prefs.Distance.Value;
            UpdatePost();
            // Ray integration ends at the opaque scene, including roofs and
            // the excavated ground. Low particles keep the original pipeline.
            camera.requiresDepthOption=FieldEffects.SmokeSteps(prefs.Particles.Value)>0 ?
                CameraOverrideOption.On : originalDepth;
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
            int size=prefs.Size.Value;
            if (size==0 && mode==FullScreenMode.Windowed)
            {
                // While fullscreen, Screen.width and height are not the window size.
                if (Screen.fullScreenMode!=mode) Screen.fullScreenMode=mode;
                return;
            }
            var desktop=Screen.currentResolution;
            int width=size!=0?size/10000:desktop.width;
            int height=size!=0?size%10000:desktop.height;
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

        void UpdatePost()
        {
            bool field=!feed.enabled;
            bool post=prefs.Post.Enabled;
            camera.renderPostProcessing=!field || post;
            fieldCurves.active=field;
            // SMAA follows diagonals at the camera's existing High quality.
            // No jitter or frame history to trail orders or vanished contacts.
            bool filterField=post && field &&
                Application.platform!=RuntimePlatform.WebGLPlayer && !Application.isMobilePlatform;
            camera.antialiasing=filterField ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : originalAA;
            bloom.clamp.overrideState=filterField;
        }

        internal void AirLook(bool active,bool infrared,float response=0)
        {
            // Only the feed adapts to a flash. Keep the player's exposure,
            // HUD and the underlying day/night volume untouched.
            float exposure=(infrared ? -1.72f : .12f)+response;
            if (active && feedExposure!=exposure)
            {
                feedExposure=exposure;
                feedColor.postExposure.Override(exposure);
            }
            if (feed.enabled==active && thermal==infrared) return;
            feed.enabled=active;
            UpdatePost();
            thermal=infrared;
            heat.active=active && infrared;
            if (!active) return;
            diffusion.threshold.Override(infrared ? .8f : 1.06f);
            diffusion.intensity.Override(infrared ? .21f : .13f);
            feedColor.saturation.Override(infrared ? -100 : -28);
            feedColor.contrast.Override(infrared ? 15 : 17);
            feedGrade.lift.Override(infrared ? new Vector4(1,1,1,.01f) : new Vector4(.959f,1.009f,1.037f,.012f));
            feedGrade.gamma.Override(new Vector4(1,1,1,infrared ? .075f : .035f));
            feedGrade.gain.Override(infrared ? new Vector4(1,1,1,.04f) : new Vector4(1.049f,1.009f,.933f,.04f));
        }

        internal void Restore()
        {
            if (bloom) bloom.clamp.overrideState=false;
            if (camera)
            {
                camera.requiresDepthOption=originalDepth;
                camera.antialiasing=originalAA;
                camera.renderPostProcessing=originalPost;
            }
            if (!pipeline) return;
            pipeline.mainLightShadowmapResolution=originalMap;
            pipeline.shadowDistance=originalDistance;
            pipeline.renderScale=originalScale;
            QualitySettings.globalTextureMipmapLimit=originalTextures;
        }
    }
}
