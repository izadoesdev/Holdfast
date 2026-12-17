Shader "Siltline/Hothouse"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"
            struct Pane
            {
                float4 clip:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                float2 uv:TEXCOORD2;
                half fog:TEXCOORD3;
            };
            Pane Vert(float3 pos:POSITION,float3 normal:NORMAL,float2 uv:TEXCOORD0)
            {
                Pane o;
                o.world=TransformObjectToWorld(pos);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(normal);
                o.uv=frac(float2(uv.x,1-uv.y)*float2(6,5));
                o.fog=ComputeFogFactor(o.clip.z);
                return o;
            }
            half4 Frag(Pane i):SV_Target
            {
                float3 eye=GetWorldSpaceNormalizeViewDir(i.world);
                float3 ray=reflect(-eye,i.normal);
                half haze=SkyCloud(i.world,ray);
                half3 tint=lerp(half3(.044,.13,.14),half3(.24,.46,.56),saturate(.36+ray.y));
                float2 edges=min(i.uv,1-i.uv);
                half rim=1-smoothstep(.07,.105,min(edges.x,edges.y));
                half fresnel=Pow4(1-saturate(abs(dot(eye,i.normal))));
                half streak=1-smoothstep(.015,.19,abs(i.uv.x+.25*i.uv.y+.34*ray.z-.65));
                tint+=haze*half3(.19,.18,.155)+streak*.043+rim*.096;
                tint=GroundShade(tint,TransformObjectToWorld(float3(0,0,0)).xz);
                return half4(ValleyMist(MixFog(tint*SkyFill(),i.fog),i.world),saturate(.225+.56*fresnel+.16*haze+.22*rim));
            }
            ENDHLSL
        }
    }
}
