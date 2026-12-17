Shader "Siltline/Glazed atlas"
{
    Properties
    {
        [MainTexture] _BaseMap("Atlas", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Relief", Float) = 1
        _Smoothness("Body smoothness", Range(0,1)) = .2
        _Metallic("Metallic", Range(0,1)) = 0
        _Cutoff("Cutout", Range(0,1)) = .5
        [HideInInspector] _AlphaClip("Clip", Float) = 1
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("Depth", Float) = 1
        [HideInInspector] _Surface("Surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment AtlasFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _VILLAGE _VEHICLES _UNIFORM
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"
            float _Frostmill;

            #if defined(_VEHICLES) || defined(_UNIFORM)
            void Weather(inout SurfaceData surface, half down, half3 normalWS, bool fabric, bool rubber)
            {
                // Coating.Layers in FieldWear.cs packs dust, dirt, clay,
                // ground moisture, panel exposure and rain in five-bit bands.
                uint layers=unity_RendererUserValue&0x3fffffffu;
                if (layers==0u) return;
                half4 coat=half4(layers&31u,(layers>>5)&31u,(layers>>10)&31u,(layers>>15)&31u)/31.0h;
                half exposure=half((layers>>20)&31u)/31.0h;
                half rain=half((layers>>25)&31u)/31.0h;

                // The painted drips and cloth hems run down the swatch. Use
                // their own relief for trapped silt so it follows the folds.
                // Tyres also form part of the fixed, distant track silhouette.
                half seam=saturate(6*dot(surface.normalTS.xy,surface.normalTS.xy));
                half bottom=smoothstep(.28h,.96h,down);
                half reach=rubber ? 1 : exposure;
                half contact=reach*(reach>.99h ? 1 : .42h+.58h*bottom);
                #if defined(_VEHICLES)
                // Wheel spray reaches the skirts, not the roof of the cab.
                // The bucket and running gear make direct contact instead.
                if (reach<.99h) contact*=1-.9h*smoothstep(.22h,.85h,normalWS.y);
                #endif
                half grime=coat.y*contact*(.39h+.18h*seam);
                half clay=coat.z*contact*(.48h+.19h*seam);
                half wet=coat.w*contact;
                if (rain>0)
                {
                    // Use the shower's wind axis and the panel normal. Cloth
                    // wicks beyond the struck face as hard surfaces drain.
                    float2 wind=_FieldWeatherUV.xy;
                    half windward=-dot(normalWS.xz,wind)/max(length(wind),1e-5);
                    half sky=smoothstep(-.52h,.92h,normalWS.y+.16h*windward);
                    half film=fabric ? rain*(.3h+.7h*sky) : rain*rain*sky;
                    wet=max(wet,film);
                }
                half powder=coat.x*(1-max(coat.w,wet))*reach*(.28h+.08h*seam);

                // Thin dielectric deposits still show the underlying grain.
                // Tint the sediment with the same damage as the base paint.
                half3 tint=GetBaseColor().rgb;
                surface.albedo=lerp(surface.albedo,tint*half3(.105,.068,.037),grime);
                surface.albedo=lerp(surface.albedo,tint*half3(.24,.15,.076),clay);
                surface.albedo=lerp(surface.albedo,tint*half3(.46,.34,.21),powder);
                half bare=(1-grime)*(1-clay)*(1-powder);
                surface.metallic*=bare;
                surface.smoothness=lerp(.065h,surface.smoothness,bare);

                // Cloth absorbs water. On rubber and enamel it forms a film.
                surface.albedo*=1-wet*(fabric || rubber ? .48h : .26h);
                surface.smoothness=lerp(surface.smoothness,fabric ? .23h : rubber ? .62h : .68h,wet);
            }
            #endif

            // Art/mesh.py pads each swatch. Classify before mip filtering so
            // small panes don't make neighbouring trim sparkle at map scale.
            bool Finish(float2 uv, half3 normalWS, inout SurfaceData surface, out float2 p, out half tint)
            {
                float2 grid=float2(uv.x,1-uv.y);
                #if defined(_VILLAGE)
                    grid*=float2(6,5);
                #else
                    grid*=8;
                #endif
                int id=int(grid.y)*8+int(grid.x);
                p=(frac(grid)-.068)/.864;
                // Reuse the swatch lookup for physical finishes. Offset the
                // current gloss so rain and accumulated dust still affect it.
                #if defined(_VILLAGE)
                    // The same atlas is used by the intact and damaged shells.
                    // Vary the finish by lot, keeping every face of a roof
                    // and both levels of a house in the same colour family.
                    float2 lot=TransformObjectToWorld(float3(0,0,0)).xz;
                    half batch=frac(dot(lot,float2(.227,.319)));
                    if (id==19 || id==33) // slate and fired clay
                    {
                        half3 slate=half3(.69,.84,.96);
                        half3 clay=half3(1.38,.63,.36);
                        half3 finish=lerp(slate,clay,smoothstep(.32,.62,batch));
                        half value=dot(surface.albedo,half3(.32,.56,.12));
                        surface.albedo=lerp(surface.albedo,value*finish,.78h)*(.81h+.49h*batch);
                    }
                    else if (id==32 || id==3) // limewash and brick
                        surface.albedo*=lerp(half3(.68,.8,.84),half3(1.16,1.01,.81),batch);
                    bool metal=id==0 || id==21 || id==29; // alloy, steel, zinc
                    surface.metallic=metal ? .48h : 0;
                    surface.smoothness=saturate(surface.smoothness+(metal ? .19h : -.065h));
                    tint=1;
                    return id==11;
                #elif defined(_VEHICLES)
                    // Fleet-only finishes occupy the spare atlas rows after
                    // the shared building swatches (Art/machines.py).
                    if (id>=62) id-=49;
                    else if (id>=53) id-=53;
                    else if (id==48) id=0;
                    else if (id==52) id=4;
                    // Housings are painted. Bare alloys and piston rods
                    // pick up a sharper sky highlight than canvas or rubber.
                    bool metal=id>=13 && id<=15;
                    bool fabric=id==4 || (id>=19 && id<=21) || id==41 || id==42 || id==45;
                    surface.metallic=metal ? (id==15 ? .78h : .46h) : 0;
                    half polish=metal ? (id==15 ? .43h : .22h) : fabric ? -.1h : id<8 ? .07h : 0;
                    surface.smoothness=saturate(surface.smoothness+polish);
                    tint=id==8 ? .84 : .46;
                    if (id==8 || id==9) return true;
                    // Company stripes, aid panels, lamps, warnings and serials.
                    bool marking=id==3 || id==6 || id==7 || (id>=24 && id<=27) || id==38 || id==50;
                    if (!marking) Weather(surface,p.y,normalWS,fabric,id==12 || id==49);
                    return false;
                #elif defined(_UNIFORM)
                    bool metal=id==17 || id==46 || id==47;
                    surface.metallic=metal ? .54h : 0;
                    surface.smoothness=saturate(surface.smoothness+(metal ? .24h : id==44 || id==45 ? .28h : -.08h));
                    tint=.42;
                    if (id==18 || id==31 || id==50) return true;
                    // Art/uniform.py keeps the face, tape and embroidered role
                    // patches on the same sheet as both cuts of the uniform.
                    bool face=id==20 || id==21 || (id>=40 && id<=45);
                    bool marking=id==4 || id==8 || id==48 || id>=55;
                    bool rubber=id==6 || id==51;
                    bool fabric=id<=5 || (id>=9 && id<=11) || id==13 || id==15 || (id>=24 && id<=26) ||
                        id==30 || id==32 || id==33 || (id>=36 && id<=39) || id==52 || id==54;
                    if (!face && !marking && id!=19 && id!=53) Weather(surface,p.y,normalWS,fabric,rubber);
                    return false;
                #else
                    bool metal=id>=4 && id<=6;
                    surface.metallic=metal ? .43h : 0;
                    surface.smoothness=saturate(surface.smoothness+(metal ? .23h : 0));
                    tint=id==22 ? .93 : .57;
                    return id==7 || id==22;
                #endif
            }

            void Glaze(float2 p, half tint, InputData data, inout SurfaceData surface)
            {
                float3 n=data.normalWS, eye=data.viewDirectionWS;
                float3 ray=reflect(-eye,n);
                float2 border=min(p,1-p);
                half seal=smoothstep(0,.045,min(border.x,border.y));
                half grazing=Pow4(1-saturate(dot(n,eye)));
                // Virtual landscape reflected in a slightly bowed pane. Keep the
                // horizon continuous across frames, even in orthographic views.
                float3 scene=data.positionWS+ray*11;
                float u=dot(scene.xz,float2(.72,.51))+.38*p.x;
                float h=.86+.49*ray.y-1.12*p.y+.12*p.x+.06*sin(u*.7);
                float ridge=.12*sin(u*1.7)+.065*sin(u*4.3)+.035*sin(u*8.2);
                half sky=smoothstep(-.09,.09,h-ridge);
                half cloud=SkyCloud(data.positionWS,ray);
                half3 light=lerp(half3(.41,.58,.63),half3(.105,.26,.38),saturate(h*.8));
                light+=cloud*half3(.29,.255,.21);
                half3 reflection=lerp(half3(.043,.092,.091)*(1+.6*ridge),light,sky);
                // Fine bevel and a broad travelling highlight across angled panels.
                half shine=1-smoothstep(.015,.14,abs(p.x+.43*p.y+.54*ray.x-.67));
                reflection+=shine*half3(.084,.107,.12)+.078*(1-smoothstep(.018,.034,border.y));
                surface.albedo*=.29*tint;
                surface.smoothness=lerp(.34,.84,seal);
                surface.emission=SkyFill()*reflection*(.28+.42*grazing)*tint*(.24+.76*seal);
                #if defined(_VEHICLES)
                    if (tint>.7)
                    {
                        // A recessed cab seen through smoked glass. The far
                        // window shifts against the near seal as the cab turns.
                        float2 view=float2(dot(eye,cross(n,float3(0,1,0))),eye.y);
                        float2 farPane=p+view*.21/max(.45,dot(n,eye));
                        float2 d=abs(farPane-.5);
                        half aperture=1-smoothstep(.36,.43,max(d.x,d.y*1.15));
                        half pillar=smoothstep(.016,.048,d.x);
                        half dash=smoothstep(.76,.84,p.y-.065*view.x);
                        surface.emission*=1-.32*dash;
                        surface.emission+=SkyFill()*half3(.037,.052,.052)*seal*aperture*pillar*(1-grazing);
                    }
                #endif
            }

            half4 AtlasFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData surface;
                InitializeStandardLitSurfaceData(input.uv,surface);
                InputData data;
                InitializeInputData(input,surface.normalTS,data);
                InitializeBakedGIData(input,data);
                float2 pane;
                half tint;
                [branch] if (Finish(input.uv,input.normalWS,surface,pane,tint))
                {
                    Glaze(pane,tint,data,surface);
                    #if defined(_VILLAGE)
                    // A few occupied rooms glow behind the glass. Key the
                    // lights to the house, not the camera or frame clock.
                    if (_Frostmill>0 || _FieldSky.w>0)
                    {
                        float2 house=TransformObjectToWorld(float3(0,0,0)).xz;
                        half seed=frac(dot(house,float2(.239,.387)));
                        half lamps=smoothstep(.08+.53*seed,.44+.53*seed,_FieldSky.w);
                        half lit=max(_Frostmill*step(.47,seed),lamps*(.65+1.55*seed));
                        half2 edge=min(pane,1-pane);
                        surface.emission+=half3(.81,.35,.076)*lit*smoothstep(.01,.18,min(edge.x,edge.y));
                    }
                    #endif
                }
                #if defined(_VILLAGE)
                else if (_Frostmill>0)
                {
                    // Snow catches on pitched roofs, not the flat interior
                    // floors exposed when inspecting an occupied building.
                    half pitch=normalize(input.normalWS).y;
                    half cap=smoothstep(.45,.78,pitch)*(1-smoothstep(.97,.999,pitch));
                    half fleck=saturate(surface.albedo.g*1.9);
                    surface.albedo=lerp(surface.albedo,half3(.62,.73,.82)*(.81+.32*fleck),cap);
                    surface.smoothness=lerp(surface.smoothness,.19,cap);
                }
                #endif
                #if defined(_VEHICLES) || defined(_UNIFORM)
                // Widen highlights only where the normals vary within a pixel.
                surface.smoothness=GeometricNormalFiltering(surface.smoothness,data.normalWS,.14,.16);
                #endif
                half4 color=UniversalFragmentPBR(data,surface,IsSpecularSetup(),UseSpecularHighlights(),
                    UseAlphaPremultiply(),UseClearCoat() || UseClearCoatMap(),ReceiveShadows(),
                    IsSurfaceTypeTransparent(),UseEnvironmentReflections());
                color.rgb+=surface.albedo*(LampLight(data.positionWS)+FlashLight(data.positionWS,data.normalWS));
                #if defined(_VILLAGE)
                color.rgb=GroundShade(color.rgb,TransformObjectToWorld(float3(0,0,0)).xz);
                #elif defined(_VEHICLES)
                if ((unity_RendererUserValue&0x40000000u)!=0u)
                    color.rgb=GroundShade(color.rgb,TransformObjectToWorld(float3(0,0,0)).xz);
                #endif
                color.rgb=ClampExposed(data.preExposureMultiplier*BlendDistanceFog(color.rgb,input.positionCS));
                color.rgb=ValleyMist(color.rgb,data.positionWS);
                return color;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
