// Lays the large clouds, drawn at half the width and height, over the picture (FieldEffects.Large.cs). Where a roof, a man or a
// barrel ends between their dots it leaves the place alone and unmarked, and the clouds are drawn there once more at full size.
Shader "Siltline/Billows"
{
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZTest Always
            ZWrite Off
            Cull Off
            Stencil { Ref 1 WriteMask 1 Pass Replace }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE2D(_LargeClouds);
            float _Again; // laid once more to weigh it, without a trace
            float4 _LargeSpan; // the part of the picture they reach: left, bottom, right and top, from -1 to 1

            struct Varying { float4 clip:SV_POSITION; };
            Varying Vert(uint corner:SV_VertexID)
            {
                float2 side=float2(corner==1 || corner==2 || corner==4,corner==2 || corner==4 || corner==5);
                Varying o;
                o.clip=float4(lerp(_LargeSpan.xy,_LargeSpan.zw,side),UNITY_NEAR_CLIP_VALUE,1);
                o.clip.y*=sign(UNITY_MATRIX_P._m11); // on some chips a picture is painted upside down
                return o;
            }

            half4 Frag(Varying i):SV_Target
            {
                int2 whole=int2(_ScaledScreenParams.xy);
                float2 small=(whole+1)/2,at=.5*i.clip.xy-.5,cell=floor(at),share=at-cell;
                // Each of the four dots around has looked at one place of the scene (SceneMetres in Weather.shader). On level ground
                // the depth here lies right between theirs, for on a plane it changes evenly over the picture.
                int2 low=2*int2(max(cell,0))+1,high=min(2*int2(min(cell+1,small-1))+1,whole-1);
                float between=lerp(lerp(LoadSceneDepth(low),LoadSceneDepth(int2(high.x,low.y)),share.x),
                    lerp(LoadSceneDepth(int2(low.x,high.y)),LoadSceneDepth(high),share.x),share.y);
                // No cloud ends against a thing within less than this many metres.
                if (abs(LinearEyeDepth(between,_ZBufferParams)-LinearEyeDepth(LoadSceneDepth(int2(i.clip.xy)),_ZBufferParams))>.12) discard;
                return SAMPLE_TEXTURE2D_LOD(_LargeClouds,sampler_LinearClamp,.5*i.clip.xy/small,0)*(1-_Again);
            }
            ENDHLSL
        }
    }
}
