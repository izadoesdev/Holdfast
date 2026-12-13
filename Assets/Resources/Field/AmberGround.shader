Shader "Siltline/Amber ground"
{
    Properties
    {
        _BaseMap ("Vale", 2D) = "white" {}
        _Grit ("Detail", 2D) = "gray" {}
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
            TEXTURE2D(_Grit);
            SAMPLER(sampler_Grit);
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
                half3 meadow = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
                half far = smoothstep(72,105,unity_OrthoParams.y);
                if (far>0) meadow=lerp(meadow,SAMPLE_TEXTURE2D(_Canopy,sampler_Canopy,uv).rgb,far);
                half grain = SAMPLE_TEXTURE2D(_Grit, sampler_Grit, xy/9.3).g;
                half soil = SAMPLE_TEXTURE2D(_Grit, sampler_Grit, xy/2.8).r;
                half wash = SAMPLE_TEXTURE2D(_Grit, sampler_Grit, float2(.18*xy.x+xy.y,xy.x)/float2(17.4,39.)).b;
                half3 brown = half3(.103, .073, .052) * (.35 + grain*1.84);
                half road = smoothstep(.2,.6,meadow.r);
                half3 albedo = lerp(meadow, brown, smoothstep(.045,.46,i.dirtFog.x+(grain-.31)*.34));
                albedo *= 1+(grain*.74+soil*.67+wash*.56-.60)*lerp(1.19,.71,road);
                half3 n = normalize(i.normal + half3(ddx(grain),0,ddy(grain))*.29);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half diffuse = saturate(dot(sun.direction, n)) * sun.shadowAttenuation;
                half3 indirect = half3(.385,.457,.522) * (.89+.24*wash);
                half3 color = albedo * (indirect + sun.color * diffuse * .55);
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
