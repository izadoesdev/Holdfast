Shader "Siltline/Alder River"
{
    Properties { _MainTex ("Flow noise",2D)="white"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct Varying { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float2 flow:TEXCOORD1; half fog:TEXCOORD2; };
            Varying Vert(float3 pos:POSITION,float2 uv:TEXCOORD0)
            {
                Varying o;
                o.world = TransformObjectToWorld(pos);
                o.pos = TransformWorldToHClip(o.world);
                o.flow = uv;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 Frag(Varying v):SV_Target
            {
                float t=_Time.y;
                float2 xy=v.world.xz;
                float2 p=float2(v.flow.x,xy.y);
                float2 drift = float2(sin(p.y*.44+t*.29)*.06,t*.072);
                half ripples=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,p/float2(8.2,19.3)+drift).r;
                half curl=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,(p.yx+xy.yx*.85)/float2(3.7,8.3)+float2(t*.044,0)).b;
                half bank = smoothstep(0,.51,abs(v.flow.x)-v.flow.y+1.1+(ripples-.37)*.89);
                half3 water=lerp(half3(.031,.142,.163),half3(.108,.246,.207),smoothstep(.31,.91,abs(p.x)/v.flow.y));
                water+=half3(.045,.075,.124)*smoothstep(.13,.43,ripples);
                water+=smoothstep(.61,.88,curl+.23*ripples)*half3(.21,.28,.31);
                water=lerp(water,half3(.249,.292,.225),.53*bank);
                water+=smoothstep(.61,.94,ripples+curl*.32)*bank*.39;
                Light l=GetMainLight(TransformWorldToShadowCoord(v.world));
                water*=.55+.52*l.shadowAttenuation;
                half outside=max(-xy.y,xy.y-256);
                return half4(lerp(MixFog(water,v.fog),unity_FogColor.rgb,smoothstep(0,8,outside)),1);
            }
            ENDHLSL
        }
        // Depth priming draws every opaque surface into depth first, then
        // lights each pixel once. A surface without this pass would vanish.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float3 pos:POSITION):SV_POSITION { return TransformObjectToHClip(pos); }
            half Frag(float4 pos:SV_POSITION):SV_Target { return pos.z; }
            ENDHLSL
        }
    }
}
