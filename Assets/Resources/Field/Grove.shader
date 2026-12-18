Shader "Siltline/Grove"
{
    Properties
    {
        [MainTexture] _BaseMap("Atlas", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Relief", Float) = 1
        _Smoothness("Smoothness", Range(0,1)) = .2
        _Metallic("Metallic", Range(0,1)) = 0
        _Cutoff("Cutout", Range(0,1)) = .5
        [HideInInspector] _AlphaClip("Clip", Float) = 1
        [HideInInspector] _AlphaToMask("Coverage", Float) = 1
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
            ZWrite [_ZWrite]
            AlphaToMask [_AlphaToMask]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment GroveFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"

            // Art/valley.py packs the distant crowns into the right half of
            // the birch swatch. Classify by UV so filtering can't light wood.
            half LeafWeight(float2 uv, out half sheetWeight)
            {
                float2 grid=float2(uv.x,1-uv.y)*float2(4,8);
                int tile=int(grid.y)*4+int(grid.x);
                float2 pixel=fwidth(grid);
                float footprint=max(pixel.x,pixel.y);
                sheetWeight=0;
                if (tile==3 || (tile==7 && grid.x<3.5) || (tile>=12 && tile<=14)) return 0;

                half tip=1-smoothstep(.15,.9,frac(grid.y));
                if (tile>=11 && tile<28)
                {
                    // Upright crops keep a single sheet down to a few pixels.
                    sheetWeight=.75h*(1-smoothstep(.035,.16,footprint));
                    return .8h*tip;
                }

                // As sprays shrink, converge on a shared mix of tips and
                // stems. A crown occupies a quarter swatch on each axis.
                half detail=1-smoothstep(.015,.065,footprint*(tile==7 ? 4 : 1));
                bool needles=tile<3 || tile==31;
                if (tile==7)
                {
                    // CROWN_CELLS starts with fir, leader and spruce. The
                    // sprays point outwards from each dense, overlapping hub.
                    float2 cell=(grid-float2(3.5,1))*4;
                    needles=int(cell.y)*2+int(cell.x)<3;
                    float2 offset=frac(cell)-.5;
                    tip=smoothstep(.025,.18,dot(offset,offset));
                }
                else sheetWeight=.35h*detail;
                tip=lerp(.5h,tip,detail);
                return (needles ? .42h : 1.0h)*lerp(.4h,1.0h,tip);
            }

            half3 TransmittedSun(float2 uv, InputData data, SurfaceData surface)
            {
                // Opposite sides share the authored shading normal. Only
                // transmission needs the plane of the wind-bent spray.
                half3 sheet=SafeNormalize(cross(ddx(data.positionWS),ddy(data.positionWS)));
                half sheetWeight;
                half weight=LeafWeight(uv,sheetWeight);
                AmbientOcclusionFactor ao=CreateAmbientOcclusionFactor(data,surface,IsSurfaceTypeTransparent());
                Light sun=GetMainLight(data,CalculateShadowMask(data),ao,ReceiveShadows(),IsSurfaceTypeTransparent());
                if (weight<=0 || !IsMatchingLightLayer(sun,GetMeshRenderingLayer())) return 0;

                // Light crosses the sheet when sun and eye are on opposite
                // sides. The product fades edge-on blades whichever side faces us.
                half through=saturate(-dot(sheet,sun.direction)*dot(sheet,data.viewDirectionWS));
                half facing=dot(data.normalWS,sun.direction);
                half canopy=saturate(-facing)*saturate(dot(data.normalWS,data.viewDirectionWS));
                half back=lerp(canopy,through,sheetWeight);
                half towardSun=saturate(.5h-.5h*dot(data.viewDirectionWS,sun.direction));
                half scatter=.23h*back+(.36h+.2h*back)*Pow4(towardSun)*(1-saturate(facing));
                // Keep URP's indirect fill in shade without treating its
                // residual shadow brightness as an unobstructed beam.
                half beam=sun.distanceAttenuation*sun.shadowAttenuation*sun.shadowAttenuation*(1-_FieldSky.w);
                return surface.albedo*half3(.93h,1,.56h)*sun.color*(beam*scatter*weight);
            }

            URP_LIGHT_ACCUM4 GroveFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData surface;
                InitializeStandardLitSurfaceData(input.uv,surface);
                LODFadeCrossFade(input.positionCS);
                InputData data;
                InitializeInputData(input,surface.normalTS,data);
                InitializeBakedGIData(input,data);
                URP_LIGHT_ACCUM4 color=UniversalFragmentPBR(data,surface,IsSpecularSetup(),UseSpecularHighlights(),
                    UseAlphaPremultiply(),UseClearCoat() || UseClearCoatMap(),ReceiveShadows(),
                    IsSurfaceTypeTransparent(),UseEnvironmentReflections());
                color.rgb+=TransmittedSun(input.uv,data,surface);
                color.rgb+=surface.albedo*FlashLight(data.positionWS,data.normalWS);
                color.rgb=GroundShade(color.rgb,TransformObjectToWorld(float3(0,0,0)).xz);
                color.rgb=ClampExposed(data.preExposureMultiplier*BlendDistanceFog(color.rgb,input.positionCS));
                color.rgb=ValleyMist(color.rgb,data.positionWS);
                color.a=OutputAlpha(color.a,IsSurfaceTypeTransparent());
                return color;
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SceneryShadowVertex
            #pragma fragment SceneryShadowFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            // Only fading landscape draws supply coverage and cells per metre.
            float4 _SceneryShadow;

            Varyings SceneryShadowVertex(Attributes input, out float3 world : TEXCOORD1)
            {
                Varyings output=ShadowPassVertex(input);
                world=GetAbsolutePositionWS(TransformObjectToWorld(input.positionOS.xyz));
                return output;
            }

            half4 SceneryShadowFragment(Varyings input, float3 world : TEXCOORD1) : SV_TARGET
            {
                half4 result=ShadowPassFragment(input);
                if (_SceneryShadow.y>0)
                {
                    // Offset each height slice so vertical walls dither too, even as the sun turns.
                    float3 cell=floor(world*_SceneryShadow.y);
                    float2 tile=cell.xz+float2(cell.y,-cell.y);
                    clip(_SceneryShadow.x-InterleavedGradientNoise(tile,0));
                }
                return result;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
