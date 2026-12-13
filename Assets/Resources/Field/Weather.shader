Shader "Siltline/Wind"
{
    Properties { _MainTex("Smoke",2D)="white"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            struct Varying { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; half4 tint:COLOR; };
            Varying Vert(float3 position:POSITION,float2 uv:TEXCOORD0,half4 tint:COLOR)
            {
                Varying o;
                o.clip=TransformWorldToHClip(position);
                o.uv=uv;
                o.tint=tint;
                return o;
            }
            half4 Frag(Varying i):SV_Target
            {
                half cloud=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).r;
                return half4(i.tint.rgb,i.tint.a*cloud);
            }
            ENDHLSL
        }
    }
}
