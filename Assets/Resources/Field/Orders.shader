Shader "Siltline/Orders"
{
    SubShader
    {
        // World marks and contact shadows must be in the scene before smoke blends over it.
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ReflectedSky.hlsl"
            struct Vertex { float4 position : SV_POSITION; half4 color : COLOR; };
            Vertex Vert(float3 position : POSITION, half4 color : COLOR)
            {
                Vertex o;
                o.position = TransformWorldToHClip(position);
                o.color = color;
                o.color.a *= BorderVisibility(position.xz);
                return o;
            }
            half4 Frag(Vertex i) : SV_Target { return i.color; }
            ENDHLSL
        }
    }
}
