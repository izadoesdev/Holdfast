using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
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
        readonly DepthOfField focus;
        readonly Camera lens;
        readonly ScreenSpaceAmbientOcclusionVolumeOverride contact;
        readonly Volume feed;
        readonly ColorAdjustments feedColor;
        readonly LiftGammaGain feedGrade;
        readonly ColorCurves heat;
        readonly Bloom diffusion;
        bool thermal, filterField;
        // Open ground gives back more light than houses and men. The lens is closed by these stops, set by eye,
        // so that a whole picture is as bright by day and by night as before the ground shared their light.
        internal readonly AirFeed Picture=new();
        float feedExposure, stop, missing;
        readonly int originalMap, originalTextures;
        readonly float originalDistance, originalScale;
        int lighting=-1;
        (int width,int height) window;
        readonly System.Collections.Generic.Dictionary<(int,int),FieldScale> scales=new();
        FieldScale auto;
        UniversalRenderPipeline upscaled;
        bool enlarged;
        float phase, untimed;
        // The last change of scale and the longest picture since. New picture memory shows in the first few.
        const int Watched=10;
        float fitted, before, longest;
        int since=Watched;
        District land;
        internal const int Afternoon=0, Overcast=1, Golden=2, Cycle=3, Moonlight=4;
        const int Title=5;
        // A lens that stands on the ground needs its shadows sharp, not far.
        internal const float Standing=.4f;

        internal VideoSettings(Preferences prefs,Camera lens)
        {
            this.prefs=prefs;
            pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            originalMap=pipeline.mainLightShadowmapResolution;
            originalDistance=pipeline.shadowDistance;
            originalScale=pipeline.renderScale;
            originalTextures=QualitySettings.globalTextureMipmapLimit;
            this.lens=lens;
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
            focus=profile.Add<DepthOfField>();
            focus.aperture.Override(1);
            // Where wheels, boots and walls meet the ground less of the sky lights it. The sun, lamps and the haze in
            // between stay as they are, so this is measured before the picture is lit. Strength 1 is the true share.
            contact=profile.Add<ScreenSpaceAmbientOcclusionVolumeOverride>(true);
            contact.quality=ScreenSpaceAmbientOcclusionQuality.Custom;
            contact.sampleCount=ScreenSpaceAmbientOcclusionSampleCount.Medium;
            contact.mode=ScreenSpaceAmbientOcclusionMode.GTAO;
            contact.intensity=1;
            contact.directLightingStrength=0;
            contact.afterOpaque=false;
            // Half resolution speckles thin ledges and window sills.
            contact.downsample=false;
            // The lens stands 53 m off or more, far past the distance the default fades at.
            contact.falloffDistance=900;
            // The sun, ambient sky and materials already supply the colour.
            // Separate shade from sunlit surfaces without tinting neutral greys
            // or driving bright salt and glints into the top of the LUT.
            grade=profile.Add<LiftGammaGain>();
            fieldCurves=profile.Add<ColorCurves>();
            // Keep the same scene exposures at the four field keys: AgX(Neutral⁻¹(key)).
            Curve(fieldCurves.master,true,(.0530773f,.044f),(.18f,.16f),(.4511221f,.52f),(.6735775f,.82f));
            // URP uses 0.5 for unchanged saturation. Keep muted kit and soil
            // distinct while compressing the strongest paint and crop colours.
            Curve(fieldCurves.satVsSat,false,(0,.5f),(.45f,.5f),(1,.41f));
            Curve(fieldCurves.lumVsSat,false,(.09f,.5f),(.35f,.5f));
            color.saturation.Override(-4);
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
            Curve(heat.red,true,  (.04f,.012f),(.14f,.077f),(.25f,.32f),(.46f,.875f),(.73f,.993f));
            Curve(heat.green,true,(.04f,.027f),(.14f,.104f),(.25f,.172f),(.46f,.407f),(.73f,.808f));
            Curve(heat.blue,true, (.04f,.041f),(.14f,.124f),(.25f,.092f),(.46f,.091f),(.73f,.461f));
            heat.active=false;
            var fringe=look.Add<Vignette>();
            fringe.intensity.Override(.32f);
            fringe.smoothness.Override(.56f);
            diffusion=look.Add<Bloom>();
            Apply(true);
            UpdateLighting(District.RedSalt,0);
            RenderPipelineManager.beginCameraRendering+=Receive;
        }

        void Receive(ScriptableRenderContext context,Camera lens)
        {
            if (!camera || lens.gameObject!=camera.gameObject) return;
            if (camera.scriptableRenderer is UniversalRenderer drawn)
                drawn.depthPrimingMode=InOrder==Order.Primed ? DepthPrimingMode.Forced : DepthPrimingMode.Disabled;
            camera.scriptableRenderer.EnqueuePass(oneLit);
            if (Again.Now!=HeldPicture.Turn.None) camera.scriptableRenderer.EnqueuePass(Again);
            Picture.Show(camera.scriptableRenderer,missing);
        }

        // The shade in corners needs to know how deep and how steep everything is before anything is lit, so the field is drawn
        // twice. Primed hands that depth on: the lit picture fetches it from memory and paints only what is nearest, and it is
        // copied for whoever wants to read it. Free leaves the lit picture to itself: nothing is copied or fetched, and a
        // chip that draws in tiles finds out by itself what is nearest. Both give the same picture (-check-orders).
        internal enum Order { Primed, Free }
        internal static readonly Order Usual=System.Enum.TryParse(SavedOptions.Value("-siltline-order"),true,out Order asked) ? asked : Order.Primed;
        internal Order InOrder=Usual;
        internal readonly HeldPicture Again=new();

        // The pipeline chooses its lit shaders anew for each picture, by what is in that picture, and whatever it asks for
        // the first time is built while the player waits. Two choices could still change during a battle, and stay on here:
        // Soft shadows. A picture without a single shadow, as from high up with a short shadow distance, gets no shadow map:
        // 3.2 s on a Mac at the first zoom out. A softness of nought is one look into an empty map, as without the keyword.
        // The shade of the clouds. Where sun and moon are equally strong the light is all but out (Orbit), and in that one
        // picture the engine leaves it out altogether: 3.5 s on a Mac at dawn. Without a light the shader's own question
        // finds no clouds, as without the keyword.
        // So the picture and its price stay the same.
        sealed class OneLit : ScriptableRenderPass
        {
            static readonly GlobalKeyword soft=GlobalKeyword.Create(ShaderKeywordStrings.SoftShadows), clouds=GlobalKeyword.Create(ShaderKeywordStrings.LightCookies);
            static readonly int strength=Shader.PropertyToID("_MainLightShadowParams");
            class Nothing { }

            // After the shadow map, before the first pass that draws the field.
            internal OneLit() => renderPassEvent=RenderPassEvent.BeforeRenderingPrePasses;

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                using var pass=graph.AddUnsafePass<Nothing>("One lit shader",out _);
                pass.AllowPassCulling(false);
                pass.AllowGlobalStateModification(true);
                pass.SetRenderFunc(static (Nothing _,UnsafeGraphContext context) =>
                {
                    context.cmd.EnableKeyword(soft);
                    context.cmd.EnableKeyword(clouds);
                    if (RenderSettings.sun is not { shadowStrength:>0 }) context.cmd.SetGlobalVector(strength,Vector4.zero);
                });
            }
        }
        readonly OneLit oneLit=new();

        // Author once in the volume's own textures. Switching cameras only
        // toggles the override, including while paused or changing quality.
        static void Curve(TextureCurveParameter channel,bool smooth,params (float at,float value)[] keys)
        {
            foreach (var (at,value) in keys) channel.value.AddKey(at,value);
            // A tone curve already has its two ends.
            if (smooth) for (int i=0;i<keys.Length+2;i++) channel.value.SmoothTangents(i,0);
            channel.overrideState=true;
        }

        static readonly (float sun,float sky,float ground) moon=Laws.Moonlit;
        static readonly Color noonSun=new Color(1,.952f,.87f).linear;
        // Rods see everything a little blue, at x=y=.25 (Jensen and others 2000). This is that blue at a luminance of one.
        static readonly Color rodBlue=new(.706f,.99f,1.966f);
        static readonly int ShadowsLeft=Shader.PropertyToID("_ShadowsLeft");
        float shade, open=1; // how dark the shadows are at this hour, and how much of that the height of the view leaves
        float rods; // their share in what is seen of open ground at this hour
        const float Sunlit=2.36f; // by eye: how bright level ground is drawn under a sun 59 degrees high

        // One light and one shadow map serve the sun by day and the moon after it. The sun takes its real way over this
        // land, and the light of sun, sky and moon follows Laws.Daylight, seen by a lens that adapts as the eye does.
        // Moon and moonlit sky have the colours of sun and day sky, only the eye sees them blue. Lamps keep their own colour.
        // Set by eye: the noon, and the moon, all but full, so opposite the sun, and equally high all night. So the ground only
        // ever gets darker from dusk to midnight.
        Quaternion laid=Quaternion.identity; // how the light stood when its shadow map was last laid out

        // The pipeline counts the cells of the shadow map from the corner of the land. Half a kilometre from there the sun's
        // turn from one picture to the next slid them by several cells, and every leaf and edge was cut anew: tree shade
        // changed its shape in each picture. So the light gives way by less than a cell, a few hundred-thousandths of a turn,
        // until where the lens looks the cells lie as they did.
        // Laid level, its rows run along every roof edge a low sun sees. Each step from row to row then shows as a tooth in the shadow on the
        // ground, one over the sine of the sun's height as long as a cell. Across the rows the steps come so close that the soft edge takes
        // them in. So wherever the light jumps the map is laid aslant (docs/FORMULAS.md), and from there it turns with the sun.
        const float Aslant=20, Jump=5;
        Quaternion Steady(Quaternion toward)
        {
            if (Vector3.Angle(laid*Vector3.forward,toward*Vector3.forward)>Jump) return laid=toward*Quaternion.AngleAxis(Aslant,Vector3.forward);
            // The sun's own way, without a turn about its ray, which would swing the rim of the picture round.
            toward=(Quaternion.FromToRotation(laid*Vector3.forward,toward*Vector3.forward)*laid).normalized;
            var eye=lens.transform;
            var at=eye.position+eye.forward*(eye.position.y/Mathf.Max(.1f,-eye.forward.y));
            float cell=FieldView.TownShadows.Texel(lens);
            Vector3 was=Quaternion.Inverse(laid)*at, now=Quaternion.Inverse(toward)*at;
            float Slid(float by) => by-cell*Mathf.Round(by/cell);
            float x=Slid(was.x-now.x), y=Slid(was.y-now.y);
            // The least turn that moves that place by x and y in the map. Where the light runs square to the way there from the
            // corner a turn moves it little, and the slide is slow too.
            const float loose=10*10;
            float a=now.y*now.y+now.z*now.z+loose, b=-now.x*now.y, c=now.x*now.x+now.z*now.z+loose, whole=a*c-b*b;
            float u=(c*x-b*y)/whole, v=(a*y-b*x)/whole;
            return laid=toward*new Quaternion(.5f*now.z*v,-.5f*now.z*u,.5f*(now.y*u-now.x*v),1).normalized;
        }

        // Dust or fog between the field and the sun, from none to all, and its colour. Of the light on it a wall of dust lets
        // about an eighth through (docs/FORMULAS.md), and that comes from everywhere: no beam is left and no sharp shadow.
        const float ThroughDust=.125f;
        float veil;
        Color veilTint=Color.white;

        void Orbit(Light light,Vector3 sun,float hour)
        {
            float height=BattleMath.Asin(sun.y)*Mathf.Rad2Deg;
            float night=Mathf.SmoothStep(0,1,height/-8.3f);
            var day=Laws.Daylight(height);
            // The lens is set for level ground at this land's noon. From there it follows the hour: over the field by the light
            // on the ground, over the title camp by the faces turned to the sun, which fill half of that picture.
            float highest=BattleMath.Asin(Vale.Sun(land,12).y)*Mathf.Rad2Deg;
            float kept=Laws.Kept(Land.Of(land).GroundShare);
            float adapted=Laws.Lens(Laws.Daylight(highest).ground/Laws.Noon,kept)*
                Laws.Lens((lighting==Title ? Laws.Glare(height) : Laws.FromAbove(day.ground+moon.ground))/Laws.Glare(highest),kept);

            // With a low sun the sky glows on its side. A wall turned there gets 1.6 times the sky's light on level ground,
            // half of it from an even sky. The rest comes from the glow, 8 degrees high, and lasts through dusk.
            float glow=1.1f*day.sky*(1-Mathf.SmoothStep(0,1,height/6));
            var side=new Vector3(sun.x,0,sun.z).normalized;
            var arch=new Vector3(side.x*.99f,.139f,side.z*.99f);
            var west=sun*day.sun+arch*glow;
            var east=Quaternion.Euler(Laws.MoonHeight,15*hour,0)*Vector3.back*moon.sun;
            float evening=west.magnitude, moonlight=east.magnitude, less=Mathf.Min(evening,moonlight);
            bool late=moonlight>evening;
            rods=Rods(day.ground+moon.ground);
            // The stronger one casts the shadows, by as much as it is stronger. The rest of both comes from everywhere.
            // Where they are equal there is no shadow, so the change of sides doesn't show.
            var from=(late ? east : west).normalized;
            var share=Laws.SunColour(height,Laws.NoonHeight);
            Color Sunlight(float at) { var c=Laws.SunColour(at,Laws.NoonHeight); return Even(noonSun*new Color(c.x,c.y,c.z)); }
            // The eye takes the light on level ground for white, as at this land's noon. After sunset that is the blue sky
            // alone, and without this sand would look like snow.
            var highAt=Laws.Daylight(highest);
            Color level=Sunlight(height)*(day.sun*Mathf.Max(0,sun.y))+Sunlight(6)*(arch.y*glow)+
                Even(NoonSky.linear)*(day.sky-arch.y*glow+moon.sky)+Even(noonSun)*(moon.ground-moon.sky);
            Color white=Sunlight(highest)*(highAt.ground-highAt.sky)+Even(NoonSky.linear)*highAt.sky;
            float taken=Laws.TakesUp(Laws.GivenBack*(day.ground+moon.ground)/Mathf.PI);
            Color Night(Color c)
            {
                var eye=Laws.Whitened(c,level,white,taken);
                return Color.Lerp(eye*(Seen(c)/Seen(eye)),rodBlue*Seen(c),rods);
            }
            // The light table counts what the eye sees. Colour must not add to it.
            var ray=Night(late ? Even(noonSun) : Color.Lerp(Sunlight(height),Sunlight(Mathf.Max(height,6)),glow/Mathf.Max(1e-6f,day.sun+glow)));
            float drawn=Sunlit/Laws.Noon*adapted, beam=Mathf.Max(evening,moonlight)-less, soft=late ? Laws.MoonSpread*beam : 0;
            float strength=(beam-soft)*drawn;
            light.transform.rotation=Steady(Quaternion.LookRotation(-from));
            light.color=(ray/ray.maxColorComponent).gamma;
            light.intensity=strength*ray.maxColorComponent*(1-.97f*veil);
            // A glow as wide as a quarter of the horizon has no sharp shadow.
            shade=late ? 1-Laws.MoonThrough : Mathf.Lerp(1,.5f,glow/Mathf.Max(1e-6f,day.sun+glow));
            light.shadowStrength=shade*open;

            // In shade there is the sky and what the ground gives back. The ground at the foot of a shaded wall lies in the wall's
            // own shadow. From half its height, ground beyond, lit by sun or moon, fills this share of what the wall sees below the horizon.
            float sky=day.sky-arch.y*glow+moon.sky+less*(west.normalized.y+east.normalized.y)+soft*from.y;
            static float Ahead(float up) => Mathf.Max(0,up)/Mathf.Sqrt(4-3*up*up);
            float up=east.normalized.y;
            Color above=Even(NoonSky.linear)*(sky*drawn);
            var ground=Land.Of(land);
            Color below=ground.Earth*(above+(Sunlight(height)*(day.sun*sun.y*Ahead(sun.y))+Even(noonSun)*(moon.sun*up*Ahead(up)))*drawn)*ground.GivenBack;
            float lux=day.ground+moon.ground;
            if (veil>0)
            {
                float left=ThroughDust*lux;
                var glowing=Even(Color.Lerp(Color.white,veilTint,.6f))*(Sunlit*left/Laws.Noon*
                    Laws.Lens(highAt.ground/Laws.Noon,kept)*Laws.Lens(left/Laws.Glare(highest),kept));
                above=Color.Lerp(above,glowing,veil);
                below=Color.Lerp(below,ground.Earth*glowing*ground.GivenBack,veil);
                lux=Mathf.Lerp(lux,left,veil);
            }
            Color upright=.5f*(above+below);
            RenderSettings.ambientSkyColor=Night(above).gamma;
            RenderSettings.ambientEquatorColor=Night(upright).gamma;
            RenderSettings.ambientGroundColor=Night(below).gamma;
            Landscape.Skylight(light,(1-share.z/share.x)*(1-night),night,lux,kept,
                Night(NoonSky.linear*(Seen(upright)/Upright)),Night(NoonShade*(Seen(upright)/Upright)),beam/(evening+moonlight));
            Shader.SetGlobalVector("_Moon",east.normalized);
            Shader.SetGlobalFloat("_Awake",Laws.Awake(hour));
        }

        // Closed cloud under the same sun. A quarter of the clear day's light comes through, and all of it from the sky.
        // By the CIE's overcast sky, three times as bright overhead as at the horizon, a wall gets 0.396 of what level
        // ground gets. An even sky would give it half. So a fifth of the light comes from above and casts what soft
        // shadow there is, leaning a little to the hidden sun, and the rest from everywhere.
        // Drops scatter all colours alike: cloud has the colour of sun and sky together, a little bluer by measurement.
        void Cloud(Light light,Vector3 sun)
        {
            const float wall=.396f;
            float kept=Laws.Kept(Land.Of(land).GroundShare);
            float lux=.25f*Laws.Daylight(BattleMath.Asin(sun.y)*Mathf.Rad2Deg).ground;
            rods=Rods(lux);
            float highest=BattleMath.Asin(Vale.Sun(land,12).y)*Mathf.Rad2Deg;
            Color sum=light.color.linear*(light.intensity*sun.y)+RenderSettings.ambientSkyColor.linear;
            var white=sum/Seen(sum)*new Color(.923f,1.007f,1.158f);
            // Nothing is brighter than level ground now, so the lens is set for that.
            float level=Sunlit*lux/Laws.Noon*
                Laws.Lens(Laws.Daylight(highest).ground/Laws.Noon,kept)*Laws.Lens(lux/Laws.Glare(highest),kept);
            var from=Vector3.Lerp(Vector3.up,sun,.2f).normalized;
            light.transform.rotation=Steady(Quaternion.LookRotation(-from));
            light.color=(white/white.maxColorComponent).gamma;
            light.intensity=(1-2*wall)*level*white.maxColorComponent/from.y;
            shade=.94f-.14f*from.y;
            light.shadowStrength=shade*open;
            RenderSettings.ambientSkyColor=(white*(2*wall*level)).gamma;
            float back=Land.Of(land).GivenBack;
            RenderSettings.ambientEquatorColor=(white*((wall+.5f*back)*level)).gamma;
            RenderSettings.ambientGroundColor=(white*(back*level)).gamma;
            Landscape.Skylight(light,0,0,lux,kept,RenderSettings.ambientSkyColor.linear,RenderSettings.ambientEquatorColor.linear,1,clouded:true);
        }
        // Glass, smoke and haze were painted under this sky, when an upright face got this much of its light.
        internal static readonly Color NoonSky=new(.666f,.785f,.934f);
        const float Upright=.33f;
        // Its colour: half blue sky, half sunlit earth that gives light back, with the noon sun at 55 degrees.
        internal static readonly Color NoonShade=Even(new Color(.87f,1.02f,1.2f))*Upright;
        static float Rods(float lux) => Laws.Rods(Laws.GivenBack*lux/Mathf.PI);
        static Color Even(Color c) => c/Seen(c);
        static float Seen(Color c) => .2126f*c.r+.7152f*c.g+.0722f*c.b;

        // Contacts reach a wheel's width up close and a wall's height from afar.
        // They close up again before single buildings become specks.
        void Ground(float span)
        {
            contact.radius=Mathf.Clamp(span*.045f,.8f,4.5f);
        }

        // The lens on a camp is a real one, focused on the men. A box right before it goes soft, the houses behind
        // only a little. In a battle the whole picture stays sharp, however close the player looks.
        internal void Focus(float reach)
        {
            bool blur=!FieldCamera.Above(lens) && filterField;
            focus.mode.Override(blur ? DepthOfFieldMode.Bokeh : DepthOfFieldMode.Off);
            if (!blur) return;
            // The circle of a point far away, in parts of the largest one the blur can draw.
            float circle=Mathf.Min(1,Camp.Softness*lens.pixelHeight*pipeline.renderScale/14);
            focus.focusDistance.Override(reach);
            focus.focalLength.Override(Mathf.Sqrt(1000*reach*circle));
        }

        // The title has a light of its own, whatever the player chose for the battle.
        internal bool UpdateLighting(District place,float seconds,bool title=false,DustView storm=null)
        {
            Ground(lens.orthographicSize*2);
            int next=title ? Title : prefs.Lighting.Value;
            // In steps too small to see, so that an hour that stands still is worked out anew only while the dust comes or goes.
            float dusk=storm==null ? 0 : Mathf.Round(storm.Veil*200)/200;
            if (lighting==next && land==place && veil==dusk && (lighting is not (Cycle or Title) || phase==seconds)) return false;
            (veil,veilTint)=(dusk,storm?.Tint ?? Color.white);
            lighting=next;
            land=place;
            Landscape.Extinction=Laws.Extinction(Land.Of(land).Visibility);
            phase=seconds;
            var sun=RenderSettings.sun;
            // An hour the player holds is an hour of the same day. Half past five on Red Salt is after sunset on Foundry,
            // so the golden hour is one height of the sun, with shadows five times as long as a thing is high.
            // Over the title camp it stands at 21.7 degrees, early or late. Rimewater's winter sun only gets to 15, at noon.
            float low=Vale.HourAt(land,21.7f);
            float hour=lighting switch
            {
                Golden => Vale.HourAt(land,11),
                Cycle => Vale.Hour(land,phase),
                Moonlight => 0,
                Title => Vale.Hour(land,phase)<12 ? 24-low : low,
                _ => 14.5f
            };
            Orbit(sun,Vale.Sun(land,hour),hour);
            if (lighting==Overcast) Cloud(sun,Vale.Sun(land,hour));
            Grade();
            return true;
        }

        void Grade()
        {
            // Follow the same twilight transition as the terrain and lamps.
            // Open the low end at night without lifting black or brightening windows.
            float night=1-Landscape.DaylightFactor;
            stop=Mathf.Lerp(-.4f,-.25f,night);
            color.postExposure.Override(prefs.Exposure.Factor+stop);
            grade.gamma.Override(new Vector4(1,1,1,.105f*night));
            // Rods take colour out of what is as dark as moonlit ground, a fifth of it by eye. What a lamp makes several times
            // brighter keeps its own.
            fieldCurves.lumVsSat.value.MoveKey(0,new Keyframe(.09f,.5f-.1f*rods));
        }

        internal void Apply(bool changeWindow)
        {
            if (QualitySettings.globalTextureMipmapLimit!=prefs.Textures.Value)
                QualitySettings.globalTextureMipmapLimit=prefs.Textures.Value;
            pipeline.mainLightShadowmapResolution=prefs.ShadowMap.Value;
            UpdatePost();
            // Even Low uses scene depth to soften smoke against roofs and excavated ground.
            camera.requiresDepthOption=FieldEffects.SmokeSteps(prefs.Particles.Value)>0 ?
                CameraOverrideOption.On : originalDepth;
            bloom.intensity.Override(prefs.Bloom.Value*.001f);
            color.postExposure.Override(prefs.Exposure.Factor+stop);
            color.contrast.Override(prefs.Contrast.Value);
            Fit(-1,0,playing:false);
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

        // How far shadows are drawn. Over the field they reach the far edge of the picture, on the way down to a camp the ground it looks at.
        // Only who sets less than the standard distance loses them from high up.
        internal float ShadowReach => FieldCamera.Above(lens) ? FieldShadows(lens,prefs.Distance.Value) :
            Mathf.Max(Standing*prefs.Distance.Value,1.35f*lens.orthographicSize/Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad));

        internal static float FieldShadows(Camera lens,float setting)
        {
            float depth=FieldCamera.FieldDepth(lens), reach=Mathf.Max(setting,1.25f*depth);
            if (setting<Preferences.FieldShadowRange) reach=Mathf.Min(reach,1.6f*setting);
            // From the standard setting up, no further than the farthest ground in the picture needs: every metre past it makes
            // the same shadow map coarser. That is the far corner on the lowest ground, short of where the pipeline begins the fade.
            else if (!lens.orthographic)
            {
                float tall=Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad), wide=tall*lens.aspect;
                reach=Mathf.Min(reach,depth*Mathf.Sqrt(1+wide*wide+tall*tall)/(1-UniversalRenderPipeline.asset.cascadeBorder));
            }
            // Hold shadow texels steady through zoom. The perspective frustum scales
            // with depth, while the survey keeps its diagonal at every distance.
            float Step(float value) => Mathf.Pow(2,Mathf.Ceil(8*Mathf.Log(value,2))/8);
            if (!lens.orthographic) return Step(reach);
            float across=2*lens.orthographicSize*Mathf.Sqrt(1+lens.aspect*lens.aspect), near=lens.nearClipPlane;
            float ball=Step(new Vector2(across,reach-near).magnitude);
            return near+Mathf.Sqrt(ball*ball-across*across);
        }

        // A new battle starts from the sharpest proven setting for its window.
        internal void BeginBattle()
        {
            scales.Clear();
            window=default;
        }

        // What follows the lens and the window, and on Auto the graphics time of the last picture.
        // Ten pictures after a change of scale it tells the play log what the change cost, otherwise nothing.
        internal string Fit(float gpu,float seconds,bool playing,float cpu=0,float span=0,int people=0)
        {
            // Those that end fade together, so none is lost before its neighbour. The setting says where that begins.
            float range=prefs.Distance.Value;
            open=!FieldCamera.Above(lens) || range>=Preferences.FieldShadowRange ? 1 :
                Mathf.SmoothStep(1,0,Mathf.InverseLerp(1.1f,1.6f,FieldCamera.FieldDepth(lens)/range));
            pipeline.shadowDistance=ShadowReach;
            Shader.SetGlobalFloat(ShadowsLeft,open);
            if (RenderSettings.sun is { } sun) sun.shadowStrength=shade*open;
            int width=Screen.width, height=Screen.height;
            if (width<=0 || height<=0) { auto?.Pause(); return null; }
            if (window!=(width,height))
            {
                window=(width,height);
                if (!scales.TryGetValue(window,out auto))
                    auto=new FieldScale(SavedOptions.Read(FoundScale(width,height),100));
                auto.Pause();
                untimed=0;
            }
            bool web=Application.platform==RuntimePlatform.WebGLPlayer;
            if (!playing || prefs.Scale.Enabled || SavedOptions.Check || Held.HasValue || web) auto.Pause();
            else
            {
                int proven=auto.Proven;
                if (gpu>0 && untimed>3) auto.Pause();
                if (auto.Changed(gpu,seconds,cpu,span,people) || auto.Proven!=proven) scales[window]=auto;
                if (auto.Proven!=proven) SavedOptions.Write(FoundScale(width,height),auto.Proven);
                untimed=gpu>0 ? 0 : untimed+seconds;
            }
            float scale=prefs.Scale.Enabled ? prefs.Scale.Factor : auto.Value;
            // A browser, and some graphics drivers, tell nobody how long a picture takes. A large window goes by its pixels there.
            if (!prefs.Scale.Enabled && (web || untimed>3 && !SavedOptions.Check))
                scale=Mathf.Clamp(Mathf.Sqrt(2457600f/(width*height)),.58f,1);
            Draw(Held ?? scale);
            return Cost(seconds);
        }

        string Cost(float seconds)
        {
            float now=pipeline.renderScale;
            if (now!=fitted)
            {
                (before,fitted,longest,since)=(fitted,now,0,0);
                return null;
            }
            if (since==Watched) return null;
            longest=Mathf.Max(longest,seconds);
            if (++since<Watched || before==0) return null;
            return $"Sharpness {before:P0} to {fitted:P0}: longest of the next {Watched} pictures {1000*longest:F0} ms"+
                (prefs.Scale.Enabled ? "" : $"; Auto last saw {auto.Reading:F1} ms on the graphics clock, {auto.Between:F1} ms from picture to picture");
        }

        // A scale a comparison picture is taken at, whatever the settings say. Stretched leaves out the edges and the sharpening.
        internal float? Held;
        internal bool Stretched;

#if SILTLINE_CHECKS || UNITY_EDITOR
        string trial;
        internal void CompareLens(string id,bool dual=false)
        {
            trial=id;
            upscaled=null;
            bloom.filter.overrideState=dual;
            if (dual) bloom.filter.value=BloomFilterMode.Dual;
            Draw(Held ?? Drawn);
        }
#endif

        // Old AutoScale values included one-frame drops. Only trust a sustained step.
        static string FoundScale(int width,int height) => $"HeldScale{width}x{height}";

        // Below full scale the picture is enlarged along its edges and sharpened again. At full scale it stays untouched.
        internal void Draw(float scale)
        {
            if (Mathf.Abs(scale-pipeline.renderScale)>.001f) pipeline.renderScale=scale;
            if (RenderPipelineManager.currentPipeline is not UniversalRenderPipeline drawn) return;
            bool enlarge=scale<1 && !Stretched && FSRUtils.IsSupported();
            if (drawn==upscaled && enlarge==enlarged) return;
            (upscaled,enlarged)=(drawn,enlarge);
#if SILTLINE_CHECKS || UNITY_EDITOR
            if (trial!=null)
            {
                if (!drawn.SetUpscaler(trial)) throw new System.InvalidOperationException("Unavailable upscaler "+trial);
                Debug.Log($"LENS {trial} {drawn.activeUpscalerName}, scale {scale}, bloom {(bloom.filter.overrideState ? "Dual" : "profile")}");
                return;
            }
#endif
            drawn.SetUpscaler(enlarge ? "amd.fsr1" : "unity.auto");
        }

        internal float Drawn => pipeline.renderScale;

        // One picture without a part of it, to weigh that part (ChipWeigh). What comes back puts it in again. Nothing is
        // switched off here: that would ask for shaders the game was built without. The shadows reach nowhere, and the
        // contact shading gives up on every pixel by itself.
        internal System.Action Without(ChipWeigh.Part part)
        {
            float reach=pipeline.shadowDistance, contacts=contact.falloffDistance, scale=pipeline.renderScale, glow=bloom.intensity.value;
            bool post=camera.renderPostProcessing;
            var (edges,blur)=(camera.antialiasing,focus.mode.value);
            int seen=lens.cullingMask;
            switch (part)
            {
                case ChipWeigh.Part.Shadows: pipeline.shadowDistance=0; break;
                case ChipWeigh.Part.Contact: contact.falloffDistance=.01f; break;
                case ChipWeigh.Part.Lens: camera.renderPostProcessing=false; break;
                case ChipWeigh.Part.Blur: focus.mode.value=DepthOfFieldMode.Off; break;
                case ChipWeigh.Part.Edges: camera.antialiasing=AntialiasingMode.None; break;
                case ChipWeigh.Part.Glow: bloom.intensity.value=0; break;
                // The same shading, only that its far looks go to a smaller copy of the depth. Whether that is cheaper this chip has to say.
                case ChipWeigh.Part.Pyramid: contact.depthSampling=ScreenSpaceAmbientOcclusionDepthSampling.DepthPyramid; break;
                case ChipWeigh.Part.All: lens.cullingMask=0; break;
                case ChipWeigh.Part.Pixels: pipeline.renderScale=.5f*scale; break;
            }
            return () =>
            {
                pipeline.shadowDistance=reach;
                contact.falloffDistance=contacts;
                contact.depthSampling=ScreenSpaceAmbientOcclusionDepthSampling.CameraDepth;
                camera.renderPostProcessing=post;
                (camera.antialiasing,focus.mode.value,bloom.intensity.value)=(edges,blur,glow);
                lens.cullingMask=seen;
                pipeline.renderScale=scale;
            };
        }

        void UpdatePost()
        {
            bool field=!feed.enabled;
            bool post=prefs.Post.Enabled;
            camera.renderPostProcessing=!field || post;
            fieldCurves.active=field;
            // SMAA follows diagonals at the camera's existing High quality.
            // No jitter or frame history to trail orders or vanished contacts.
            filterField=post && field &&
                Application.platform!=RuntimePlatform.WebGLPlayer && !Application.isMobilePlatform;
            camera.antialiasing=filterField ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : originalAA;
            bloom.clamp.overrideState=filterField;
        }

        internal void AirLook(bool active,bool infrared,float response=0,float missing=0)
        {
            this.missing=missing;
            // Only the feed adapts to a flash. Keep the player's exposure,
            // HUD and the underlying day/night volume untouched.
            float exposure=(infrared ? -1.72f : .12f)+stop+response;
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
            RenderPipelineManager.beginCameraRendering-=Receive;
            Picture.Release();
            Again.Release();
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
            Draw(originalScale);
            QualitySettings.globalTextureMipmapLimit=originalTextures;
        }
    }
}
