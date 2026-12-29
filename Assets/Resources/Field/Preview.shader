Shader "Siltline/Preview"
{
    Properties
    {
        [MainTexture] _BaseMap ("Atlas", 2D) = "white" {}
        [MainColor] _BaseColor ("Surface", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _FinishMap ("Occlusion, roughness, metal", 2D) = "white" {}
        _BumpScale ("Relief", Float) = 1
        _Cutoff ("Cutout", Float) = .5
        _AlphaClip ("Clip", Float) = 0
        _Cull ("Cull", Float) = 2
        _Tint ("Plan edge", Color) = (.74,1,.86,.25)
        _Valid ("Allowed", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull [_Cull]
        ZWrite On
        HLSLINCLUDE
            #pragma target 3.5
            #pragma vertex Vert
            // Wall pieces use RenderMeshInstanced. Buildings have ordinary renderers.
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #include "ReflectedSky.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_FinishMap); SAMPLER(sampler_FinishMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _Tint;
                half _BumpScale, _Cutoff, _AlphaClip, _Valid;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                half3 normal : NORMAL;
                half4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half3 tangent : TEXCOORD2;
                half3 bitangent : TEXCOORD3;
                float3 world : TEXCOORD4;
                half3 tint : COLOR;
            };

            Varyings Vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                o.world=TransformObjectToWorld(i.position);
                o.position=TransformWorldToHClip(o.world);
                o.uv=TRANSFORM_TEX(i.uv,_BaseMap);
                VertexNormalInputs basis=GetVertexNormalInputs(i.normal,i.tangent);
                o.normal=basis.normalWS;
                o.tangent=basis.tangentWS;
                o.bitangent=basis.bitangentWS;
                o.tint=i.color.rgb*_BaseColor.rgb;
                return o;
            }

            half4 Surface(Varyings i)
            {
                half4 surface=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
                clip(surface.a-_AlphaClip*_Cutoff);
                return surface;
            }
        ENDHLSL
        // The renderer works out depth first and then draws only what lies exactly there (PC_Renderer, m_DepthPrimingMode).
        // Without the two depth passes a preview is invisible.
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma fragment Frag
            half Frag(Varyings i) : SV_Target
            {
                Surface(i);
                return i.position.z;
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 Frag(Varyings i) : SV_Target
            {
                Surface(i);
                return half4(PackNormalWSToTexture(normalize(i.normal)),0);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                half4 surface=Surface(i);
                half3 bump=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv),_BumpScale);
                half3 finish=SAMPLE_TEXTURE2D(_FinishMap,sampler_FinishMap,i.uv).rgb;

                half3 n=normalize(i.normal*bump.z+i.tangent*bump.x+i.bitangent*bump.y);
                Light sun=GetMainLight();
                half3 eye=GetWorldSpaceNormalizeViewDir(i.world);
                half3 lit=surface.rgb*i.tint*LandLight(n,sun.color,saturate(dot(n,sun.direction)),1-finish.r);
                half sheen=pow(saturate(dot(reflect(-sun.direction,n),eye)),12);
                lit+=sun.color*sheen*(1-finish.g)*lerp(.06h,.42h,finish.b);
                half rim=1-saturate(dot(i.normal,eye));
                half3 color=lerp(lit,_Tint.rgb,_Tint.a*(.29h+rim*rim));
                // Screen-space stripes remain readable on a single bag or a whole wall.
                if (_Valid<.5h)
                {
                    float stripe=abs(frac((i.position.x+i.position.y)/16)-.5);
                    color=lerp(color,half3(1,.28,.14),.69h*(1-smoothstep(.09,.16,stripe)));
                }
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
