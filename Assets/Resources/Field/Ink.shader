Shader "Siltline/Ink"
{
    Properties { [PerRendererData] _MainTex ("Print sheet", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Cull Off
            ZTest [unity_GUIZTestMode]
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Territory.hlsl"
            #include "Sight.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            struct Print { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; half4 tint:COLOR; };
            Print Vert(float3 pos:POSITION,float2 uv:TEXCOORD0,half4 tint:COLOR)
            {
                Print o;
                o.clip = TransformObjectToHClip(pos);
                o.uv = uv;
                o.tint = tint;
                return o;
            }
            half4 Frag(Print i):SV_Target
            {
                if (i.uv.x<-2.5)
                    return half4(.036,.065,.087,.4h*(1-GroundObservation(i.uv+float2(4,0))))*i.tint;
                if (i.uv.x<-.5)
                    return Territory(i.uv+float2(2,0))*i.tint;
                // Both sheets are 4096 high. Letterforms fill the top 576 rows.
                float texels = fwidth(i.uv.y)*4096;
                if (i.uv.y >= 1-576.0/4096)
                {
                    float field = SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,i.uv,0).a;
                    float edge = clamp(.045*texels,.032,.31);
                    float threshold = .496-.007*saturate(texels-2);
                    return half4(i.tint.rgb,i.tint.a*smoothstep(threshold-edge,threshold+edge,field));
                }
                return SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv)*i.tint;
            }
            ENDHLSL
        }
    }
}
