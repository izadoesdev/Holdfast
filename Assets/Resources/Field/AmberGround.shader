Shader "Siltline/Amber ground"
{
    Properties
    {
        _BaseMap ("Vale", 2D) = "white" {}
        _Grit ("River ripples", 2D) = "gray" {}
        _Pasture ("Pasture", 2D) = "gray" {}
        _Straw ("Straw", 2D) = "gray" {}
        _Loam ("Loam", 2D) = "gray" {}
        _Shingle ("Shingle", 2D) = "gray" {}
        _Cover ("Cover", 2D) = "gray" {}
        _Canopy ("Far tree cover", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Loam"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            SAMPLER(sampler_Pasture);
            TEXTURE2D(_Pasture);
            TEXTURE2D(_Straw);
            TEXTURE2D(_Loam);
            TEXTURE2D(_Shingle);
            TEXTURE2D(_Cover);
            TEXTURE2D(_Canopy);
            SAMPLER(sampler_Canopy);

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half2 dirtFog : TEXCOORD2;
            };

            Varyings Vert(float3 position : POSITION, half3 normal : NORMAL, half4 mask : COLOR)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.dirtFog = half2(mask.r, ComputeFogFactor(o.clip.z));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 xy = i.world.xz;
                float2 uv = saturate((xy+float2(32,64))/384);
                half distant = smoothstep(72,104,unity_OrthoParams.y);
                half3 albedo = 0;
                half dug = smoothstep(.045,.46,i.dirtFog.x);
                if (distant < 1)
                {
                    half4 ground = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
                    // Cover is linear data. Keep row phase in float even on mobile GPUs.
                    float4 cover = SAMPLE_TEXTURE2D(_Cover,sampler_BaseMap,uv);
                    float angle = radians(round(cover.a*255)-128);
                    float2 axis = float2(cos(angle),sin(angle));
                    float2 local = float2(dot(xy,axis),dot(xy,axis.yx*float2(-1,1)));
                    float phase = local.x * 3.25;
                    half resolved = 1-smoothstep(.22,.52,fwidth(phase));
                    half furrow = cos(phase*TWO_PI)*resolved*cover.b;
                    // Each tile has a mean reflectance of ~0.25 after sRGB decoding.
                    half3 grass = SAMPLE_TEXTURE2D(_Pasture,sampler_Pasture,xy/2.51).rgb;
                    half3 straw = SAMPLE_TEXTURE2D(_Straw,sampler_Pasture,local/float2(1.94,2.35)).rgb;
                    half3 loam = SAMPLE_TEXTURE2D(_Loam,sampler_Pasture,local/2.17).rgb;
                    half3 gravel = SAMPLE_TEXTURE2D(_Shingle,sampler_Pasture,xy/3.13).rgb;
                    // A second, oblique octave breaks the repeat in large areas of pasture.
                    half blades = SAMPLE_TEXTURE2D(_Pasture,sampler_Pasture,
                        float2(.14*xy.x+.081*xy.y,.14*xy.y-.081*xy.x)).g;
                    half3 detail = lerp(grass,straw,cover.r) * (.81h+.76h*blades);
                    detail = lerp(detail,loam,ground.a);
                    detail = lerp(detail,gravel,cover.g);
                    albedo = ground.rgb * (4.12h + .73h*furrow)*detail;
                    dug = smoothstep(.045,.46,i.dirtFog.x*(.84h+.64h*loam.g));
                    albedo = lerp(albedo,half3(.36,.235,.157)*loam,dug);
                }
                if (distant>0)
                {
                    half3 proxy = SAMPLE_TEXTURE2D(_Canopy,sampler_Canopy,uv).rgb;
                    albedo = lerp(albedo,lerp(proxy,half3(.09,.059,.039),dug),distant);
                }
                half3 n = normalize(i.normal);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half diffuse = saturate(dot(sun.direction, n)) * sun.shadowAttenuation;
                half3 indirect = half3(.33,.401,.48);
                half3 color = albedo * (indirect + sun.color * diffuse * .59);
                float outside = max(max(-xy.x,xy.x-320),max(-xy.y,xy.y-256));
                return half4(lerp(MixFog(color,i.dirtFog.y),unity_FogColor.rgb,smoothstep(0,8,outside)),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
