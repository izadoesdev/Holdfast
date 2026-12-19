Shader "Siltline/Ink"
{
    Properties
    {
        [PerRendererData] _MainTex ("Print sheet", 2D) = "white" {}
        _District ("District", 2D) = "black" {}
        _Glyphs ("Lettering and crest", 2D) = "black" {}
    }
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
            TEXTURE2D(_District);
            SAMPLER(sampler_District);
            TEXTURE2D(_Glyphs);
            SAMPLER(sampler_Glyphs);
            float4 _MainTex_TexelSize, _Glyphs_TexelSize, _District_TexelSize;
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
                if (i.uv.x<-4.5)
                    return half4(SAMPLE_TEXTURE2D(_District,sampler_District,i.uv+float2(6,0)).rgb,1)*i.tint;
                if (i.uv.x<-2.5)
                {
                    float2 uv=i.uv+float2(4,0);
                    half4 survey=SAMPLE_TEXTURE2D_BIAS(_District,sampler_District,uv,-.45h);
                    // Recover the surveyed edge only when a texel spans several pixels.
                    half footprint=fwidth(uv.y)*_District_TexelSize.w;
                    half aa=max(.035h,footprint*.22h);
                    half inside=smoothstep(.5h-aa,.5h+aa,survey.a);
                    half detail=1-smoothstep(.35h,1.0h,footprint);
                    half3 land=survey.rgb*(1+detail*(inside-survey.a));
                    half3 fog=land*half3(.57,.64,.73)+half3(.002,.003,.004);
                    return half4(lerp(fog,land*1.28h,GroundObservation(uv)),1)*i.tint;
                }
                if (i.uv.x<-.5)
                    return Territory(i.uv+float2(2,0))*i.tint;
                // Preserve the canvas pixel grid across the two texture formats.
                float texels = fwidth(i.uv.y)*_MainTex_TexelSize.w;
                float glyphHeight = _Glyphs_TexelSize.w*_MainTex_TexelSize.y;
                if (i.uv.y >= 1-glyphHeight)
                {
                    float2 uv = float2(i.uv.x,1-(1-i.uv.y)/glyphHeight);
                    float field = SAMPLE_TEXTURE2D_LOD(_Glyphs,sampler_Glyphs,uv,0).r;
                    float edge = clamp(.045*texels,.032,.31);
                    float threshold = .496-.007*saturate(texels-2);
                    return half4(i.tint.rgb,i.tint.a*smoothstep(threshold-edge,threshold+edge,field));
                }
                return SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv+float2(0,glyphHeight))*i.tint;
            }
            ENDHLSL
        }
    }
}
