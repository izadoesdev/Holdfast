// The picture from the aircraft while part of it is still on its way: every block has its level and its
// slope, not yet its detail, so the edges between blocks show. The blocks halve as the rest arrives.
Shader "Siltline/Air feed"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _Coarse;

            half3 Tap(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,uv,0).rgb;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // 16, 8, 4 and 2 of the 720 lines that are sent.
                float2 blocks=float2(720*_ScreenParams.x/_ScreenParams.y,720)/exp2(ceil(4*saturate(_Coarse)));
                float2 at=i.texcoord*blocks, block=floor(at);
                half2 within=(half2)saturate((at-block)*2-.5);
                float4 taps=float4(block+.25,block+.75)/blocks.xyxy;
                return half4(lerp(lerp(Tap(taps.xy),Tap(taps.zy),within.x),
                    lerp(Tap(taps.xw),Tap(taps.zw),within.x),within.y),1);
            }
            ENDHLSL
        }
    }
}
