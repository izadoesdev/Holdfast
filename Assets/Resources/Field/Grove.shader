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
        HLSLINCLUDE
        #include "FullPrecision.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

        // Only a change of mesh parts the leaves. Both faces of a spray share one rank. Collapse it outside
        // the frustum in every pass. Branches keep alpha one.
        float _Parting;
        float4 _FirBounds;
        TEXTURE2D(_FirsFaded);
        // How much of this tree is drawn: less while somebody stands behind it (ThroughHouses.cs). Its shadow stays whole.
        float FirLeft()
        {
            UNITY_BRANCH if (_FirBounds.z>0)
            {
                float2 cell=(GetObjectToWorldMatrix()._m03_m23-_FirBounds.xy)*.5;
                if (all(cell>=0) && all(cell<_FirBounds.zw)) return 1-LOAD_TEXTURE2D(_FirsFaded,int2(cell)).r;
            }
            return 1;
        }
        void FadeFir(float2 uv,float4 positionCS,float left)
        {
            // Grove cells two and three are the winter sprays and their trunks.
            // A grid of four by four (Bayer 1973): a quarter left is one pixel of every two by two, an even veil without a hatch.
            if (left<1 && uv.y>.875 && uv.x>=.5)
            {
                // The sprays stay as a veil, the trunk goes: its last dots would still press a round dark spot into the snow (contact shading).
                if (uv.x>=.75) left=(left-.25)/.75;
                float4 p=floor(float4(positionCS.xy,positionCS.xy*.5));
                clip(left-.03-frac(p.x*.5+p.y*p.y*.75)-.25*frac(p.z*.5+p.w*p.w*.75));
            }
        }
        void Part(inout float4 positionCS, float rank)
        {
            if (rank<_Parting) positionCS=float4(2,2,2,1);
        }

        // Grove atlas cells 3 and 7 hold bark. Crops keep their own lighting.
        // Date palms: dry fronds in the first two, green ones in 29 and 30.
        bool Palm(int tile)
        {
            return tile<2 || tile==29 || tile==30;
        }

        bool Broadleaf(int tile)
        {
            return (tile>=4 && tile<=10 && tile!=7) || tile==28 || Palm(tile);
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            AlphaToMask [_AlphaToMask]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroveVertex
            #pragma fragment GroveFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #define _SCREEN_SPACE_OCCLUSION 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"

            half4 _Drought; // leaf colour against its own brightness, and how far to take it
            TEXTURE2D(_GrassBed);
            float _Pasture;

            Varyings GroveVertex(Attributes input, half4 shoot : COLOR, nointerpolation out float left : TEXCOORD14)
            {
                Varyings output=LitPassVertex(input);
                left=FirLeft();
                Part(output.positionCS,shoot.a);
                return output;
            }

            // One card can span two metres. Once its leaves merge, light it in
            // small clumps fixed to the branch. Fade each axis before it aliases.
            half CrownLight(int tile, float2 cell, InputData data, inout half3 albedo)
            {
                bool shoot=tile==6 || (tile>=8 && tile<=10) || tile==28 || Palm(tile);
                if (!shoot) return 0;
                float3 p=TransformWorldToObject(data.positionWS);
                if (p.y<.3) return 0; // fallen saplings
                float2 pixel=fwidth(cell);
                half merged=smoothstep(.003,.018,max(pixel.x,pixel.y));
                half rim=smoothstep(.18,1.65,length(p.xz)*(Palm(tile) ? .5 : 1)); // fronds reach 3.5 m
                half sun=dot(data.normalWS,_MainLightPosition.xyz);
                half light=.70h+.22h*rim+.18h*saturate(data.normalWS.y+.06h)+.08h*_FieldLead*sun;

                p*=float3(2.50,2.86,3.12);
                float3 q=p+.47*p.zxy-.27*p.yzx+cell.xyx*float3(1.6,-1.8,1.3);
                half3 weight=1-smoothstep(.34,.74,fwidth(q));
                q+=.16*(abs(frac(q.zxy*.87)-.5)*4-1);
                half grain=dot(weight,abs(frac(q)-.5)*4-1);
                albedo*=light*(1+.244h*grain*merged);
                // The sun reaches the outer leaves directly. Inside an autumn crown it crosses
                // another spray on its way in, with the same extinction as the overview mesh.
                if (_Drought.a==0) albedo*=exp(-.55h*(1-rim));
                // The crown's rounded normals can all face a low sun, but its leaves hang every way: on average they catch half
                // of the beam. Taken whole it burnt yellow and red leaves out to white.
                if (Broadleaf(tile) && !Palm(tile)) albedo*=1-.5h*smoothstep(.35h,1,sun);
                return merged;
            }

            half LeafWeight(float2 uv, out half sheetWeight)
            {
                float2 grid=float2(uv.x,1-uv.y)*float2(4,8);
                int tile=int(grid.y)*4+int(grid.x);
                float2 pixel=fwidth(grid);
                float footprint=max(pixel.x,pixel.y);
                sheetWeight=0;

                half tip=1-smoothstep(.15,.9,frac(grid.y));
                if (tile==11 || (tile>=15 && tile<28))
                {
                    // Upright crops keep a single sheet down to a few pixels.
                    sheetWeight=.75h*(1-smoothstep(.035,.16,footprint));
                    return .8h*tip;
                }

                if (!Broadleaf(tile)) return 0;
                half detail=1-smoothstep(.015,.065,footprint);
                sheetWeight=.74h*detail;
                return lerp(.4h,1.0h,lerp(.5h,tip,detail));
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

            URP_LIGHT_ACCUM4 GroveFragment(Varyings input, nointerpolation float left : TEXCOORD14) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                FadeFir(input.uv,input.positionCS,left);
                SurfaceData surface;
                InitializeStandardLitSurfaceData(input.uv,surface);
                LODFadeCrossFade(input.positionCS);
                // Desert leaves are small, grey and dusty. Dust lightens the darkest most. Wood keeps its colour.
                half sheet;
                half leaf=_Drought.a*saturate(2.5h*LeafWeight(input.uv,sheet));
                half grey=dot(surface.albedo,half3(.3,.55,.15));
                // Autumn crowns are painted in full daylight. In the desert they sit darker than the sand, and the two
                // painted in bright yellow no paler than the rest: the brightness of a yellow leaf isn't dust.
                float2 cell=float2(input.uv.x,1-input.uv.y)*float2(4,8);
                int tile=int(cell.y)*4+int(cell.x);
                if (Palm(tile)) leaf=0; // painted as they grow there
                if (Broadleaf(tile)) grey*=tile==8 || tile==9 ? .24h : .45h;
                surface.albedo=lerp(surface.albedo,_Drought.rgb*(.03h+1.2h*grey),leaf);
                InputData data;
                InitializeInputData(input,surface.normalTS,data);
                InitializeBakedGIData(input,data);
                half merged=0;
                float lamps=0;
                URP_LIGHT_ACCUM4 color;
                if (_Pasture>0 || (tile>=12 && tile<=14))
                {
                    half urban=_Drought.a>0 ? 0 : 1;
                    if (_Pasture>0)
                    {
                        // A whole spray takes its colour from the root. The dry heads catch more light.
                        float2 root=TransformObjectToWorld(float3(0,0,0)).xz;
                        half3 bed=SAMPLE_TEXTURE2D_LOD(_GrassBed,sampler_LinearClamp,(root-.5*_Vale.xy)/_Vale.z+.5,1).rgb;
                        half tip=smoothstep(.04h,.78h,1-frac(cell.y));
                        surface.albedo=bed*LandTint(data.positionWS.y,urban)*lerp(.9h,half3(1.30h,1.22h,1.04h),tip)*(1+.36h*grey);
                    }
                    else surface.albedo*=2*LooseStone(urban,tile==14 ? 1 : 0)*LandTint(data.positionWS.y,urban);
                    Light sun=GetMainLight(TransformWorldToShadowCoord(data.positionWS));
                    sun.color*=SampleMainLightCookie(data.positionWS);
                    half diffuse=(_Pasture>0 ? Sunlit(data.normalWS,sun.direction,LooseSlopes) :
                        saturate(dot(data.normalWS,sun.direction)))*sun.shadowAttenuation;
                    lamps=LampLux(data.positionWS,data.normalWS);
                    half3 light=LandLight(data.normalWS,sun.color,diffuse,Enclosed(input.positionCS));
                    color=half4(surface.albedo*light,surface.alpha);
                }
                else
                {
                    merged=CrownLight(tile,cell,data,surface.albedo);
                    color=UniversalFragmentPBR(data,surface,IsSpecularSetup(),UseSpecularHighlights(),
                        UseAlphaPremultiply(),UseClearCoat() || UseClearCoatMap(),ReceiveShadows(),
                        IsSurfaceTypeTransparent(),UseEnvironmentReflections());
                    color.rgb+=TransmittedSun(input.uv,data,surface);
                }
                // At the cutout edge alternate layers appear from one pixel to
                // the next. Use diffuse skylight there to soften the change.
                if (merged>0)
                {
                    half edge=merged*(1-smoothstep(.52h,1.0h,surface.alpha));
                    half sky=Luminance(half3(unity_SHAr.w,unity_SHAg.w,unity_SHAb.w))*(1-Enclosed(input.positionCS));
                    half3 fill=lerp(surface.albedo,.24h,.14h)*(1.9h*sky);
                    color.rgb=lerp(color.rgb,fill,.86h*edge);
                }
                half4 lamp=FlashLight(data.positionWS,data.normalWS,lamps);
                color.rgb=color.rgb*lamp.a+surface.albedo*lamp.rgb;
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
            #pragma shader_feature_local_vertex _ _ARMOUR // only vehicles, which borrow this pass (Glazing.shader)
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // So that nothing shades itself, the pipeline sinks each face by up to 1.25 cells of the shadow map. From 150 m away that is
            // as thick as an arm or a sandbag: they shrank, and from higher up turned inside out. The same depth along the light leaves
            // the outline whole. A face the light only grazes would need no end of it and gets no more than level ground does, or under
            // a high sun than its walls: more would part a shadow from the foot of what throws it.
            float3 SinkAlongLight(float3 at, float3 normal, float3 light)
            {
                float facing=max(dot(light,normal),max(.25,min(light.y,1-light.y)));
                return at+light*(_ShadowBias.x+_ShadowBias.y*(1-facing)/facing);
            }
            #if !defined(_ALPHATEST_ON) // leaves keep the shade they were matched with
            #define ApplyShadowBias SinkAlongLight
            #endif
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            #undef ApplyShadowBias

            #if defined(_ARMOUR)
            #include "Melt.hlsl"
            #endif

            Varyings SceneryShadowVertex(Attributes input, half4 shoot : COLOR,
            #if defined(_ARMOUR)
                float3 whole : TEXCOORD3,
            #endif
                out float4 leaf : TEXCOORD1)
            {
                #if defined(_ARMOUR)
                UNITY_SETUP_INSTANCE_ID(input);
                Melt(input.positionOS,shoot.r,whole);
                #endif
                Varyings output=ShadowPassVertex(input);
                Part(output.positionCS,shoot.a);
                // Where it is, and how high above its root.
                leaf.xyz=TransformObjectToWorld(input.positionOS.xyz);
                leaf.w=leaf.y-GetObjectToWorldMatrix()[1].w;
                return output;
            }

            half4 SceneryShadowFragment(Varyings input, float4 leaf : TEXCOORD1) : SV_TARGET
            {
                half4 result=0;
                #if defined(_ALPHATEST_ON)
                // A gap between leaves is drawn no finer than the light can: the sun's disc, .0093 of the way
                // down to the ground, blurs it, and the map needs two cells for it. Finer ones only flicker.
                float2 grid=float2(input.uv.x,1-input.uv.y)*float2(4,8), across=ddx(input.uv), up=ddy(input.uv);
                float3 cell=ddx(leaf.xyz);
                if (Broadleaf(int(grid.y)*4+int(grid.x)))
                {
                    UNITY_SETUP_INSTANCE_ID(input);
                    float disc=.0093*max(leaf.w,0)/max(abs(_LightDirection.y),.1);
                    float blur=max(2,.5*disc/max(length(cross(cell,_LightDirection)),1e-4));
                    // A fifth of the light passes a single leaf: where the leaves cover least of their place.
                    clip(SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,input.uv,across*blur,up*blur).a-.6);
                    LODFadeCrossFade(input.positionCS);
                }
                else result=ShadowPassFragment(input);
                #else
                result=ShadowPassFragment(input);
                #endif
                // Who fades lets the light through in the same measure, also in the opaque variant if his cutout variant was
                // stripped. His alpha alone tells it: the pipeline has dropped _Surface, that name is a constant 0 here.
                // The ground takes the mean of three cells of the map each way. Only a pattern of two by two cells comes out
                // even there; a finer grading lays a net on the ground. So the shadow goes in quarters, each a short dissolve.
                UNITY_SETUP_INSTANCE_ID(input);
                half seen=GetBaseColor().a;
                if (seen<1)
                {
                    uint2 cell=uint2(input.positionCS.xy)&1;
                    half quarter=(cell.x^cell.y)*2+cell.y+.5h;
                    clip(4*seen-quarter-.3h*(InterleavedGradientNoise(input.positionCS.xy,0)-.5h));
                }
                return result;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroveDepthVertex
            #pragma fragment GroveDepthFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"

            half GroveDepthFragment(Varyings input, nointerpolation float left : TEXCOORD14) : SV_Target
            {
                #if defined(_ALPHATEST_ON)
                    FadeFir(input.uv,input.positionCS,left);
                #endif
                return DepthOnlyFragment(input);
            }

            Varyings GroveDepthVertex(Attributes input, half4 shoot : COLOR, nointerpolation out float left : TEXCOORD14)
            {
                Varyings output=DepthOnlyVertex(input);
                left=FirLeft();
                Part(output.positionCS,shoot.a);
                return output;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroveNormalsVertex
            #pragma fragment GroveNormalsFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"

            void GroveNormalsFragment(Varyings input, nointerpolation float left : TEXCOORD14, out half4 normal : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint layers : SV_Target1
                #endif
                )
            {
                #if defined(_ALPHATEST_ON)
                    FadeFir(input.uv,input.positionCS,left);
                #endif
                DepthNormalsFragment(input,normal
                #ifdef _WRITE_RENDERING_LAYERS
                    ,layers
                #endif
                );
            }

            Varyings GroveNormalsVertex(Attributes input, half4 shoot : COLOR, nointerpolation out float left : TEXCOORD14)
            {
                Varyings output=DepthNormalsVertex(input);
                left=FirLeft();
                Part(output.positionCS,shoot.a);
                return output;
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
