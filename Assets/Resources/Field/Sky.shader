// The open sky behind a lens that stands on the ground while the sun is low. It rises out of the land's
// own haze, and heaps of cloud drift through it, bright towards the sun and grey underneath.
Shader "Siltline/Sky"
{
    Properties
    {
        _Turbulence("Cloud density",3D)=""{}
        _Drift("How far the clouds have gone, and which way they go",Vector)=(0,0,1,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Pass
        {
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE3D(_Turbulence);
            SAMPLER(sampler_Turbulence);
            half4 _FieldSky; // how the light in the air differs from noon's (Landscape.Skylight)
            half _FieldOvercast, _FieldLead;
            float3 _Moon; // the way to it
            CBUFFER_START(UnityPerMaterial)
                float4 _Drift;
            CBUFFER_END
            struct Varying { float4 clip:SV_POSITION; float3 way:TEXCOORD0; };

            Varying Vert(float3 position:POSITION)
            {
                Varying o;
                o.clip=TransformObjectToHClip(position);
                o.way=position;
                return o;
            }

            // Density, and its slopes to the east and the north.
            float3 Billow(float2 at,float layer) { return SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,float3(at,layer),0).rgb; }

            half4 Frag(Varying i):SV_Target
            {
                float3 way=normalize(i.way);
                float up=saturate(way.y);
                half3 fill=half3(.401,.578,.857)*(1+_FieldSky.rgb);
                // The sheet of cloud bends down with the earth, so what is far off keeps some of its height.
                // A heap stands on a flat foot and its crown lies higher up, so the lens meets it further on.
                float2 far=.36*way.xz/(up+.45), at=far-_Drift.xy;
                float3 low=Billow(at,.13), high=Billow(at+.08*far,.13);
                if (_FieldOvercast>0)
                {
                    // The same CIE overcast dome as VideoSettings.Cloud. No sunlit breaks in this layer.
                    half3 closed=fill*(1+2*up)/3*(1+high.r-low.r);
                    return half4(lerp(unity_FogColor.rgb,closed,smoothstep(0,.1,up)),1);
                }
                half3 sun=_MainLightColor.rgb;
                sun/=max(.01h,max(sun.r,max(sun.g,sun.b)));
                // Haze at the foot, a breath of the sun's colour on the thick air above it, and deep blue overhead.
                half3 sky=lerp(unity_FogColor.rgb,half3(.29,.43,.57)*fill,1-exp(-5*up));
                float belt=(up-.05)/.09;
                half day=1-_FieldSky.w;
                sky=lerp(sky,lerp(.56,.92*sun,.55),day*.6*exp(-belt*belt)*smoothstep(0,.05,up));

                if (_FieldSky.w>0)
                {
                    // A sparse sky fixed to compass bearings. Resolve a point of light to one pixel.
                    float2 degreesAt=degrees(float2(atan2(way.x,way.z),asin(up)));
                    float3 seed=frac(sin(dot(floor(degreesAt),float2(12.9898,78.233))+float3(0,1,2))*43758.5453);
                    float pixel=degrees(2.0/(_ScaledScreenParams.y*abs(UNITY_MATRIX_P._m11)));
                    float star=step(.95,seed.z)*saturate(1-length(frac(degreesAt)-seed.xy)/pixel);
                    // The full disc spans half a degree.
                    float angle=degrees(length(way-_Moon));
                    float moon=1-smoothstep(.25-.5*pixel,.25+.5*pixel,angle);
                    sky+=_FieldSky.w*smoothstep(0,.1,up)*sun*(star+moon);
                }
                float3 fold=Billow(3.1*(at+.04*far)+float2(.3,0),.57), curl=Billow(9.7*(at+.04*far)+float2(0,.4),.81);
                float ragged=.34*fold.r+.17*curl.r-.214;
                float crown=high.r+1.25*ragged-.57;
                float foot=min(low.r+ragged-.535,crown+.1);
                // Small ones stand alone between the heaps.
                crown=max(crown,.62*(fold.r-.64)+.3*(curl.r-.42));

                // The breeze frays the side it leaves.
                float lee=dot(.6*low.gb+.4*fold.gb-.5,_Drift.zw);
                half cover=1-exp(-max(0,max(foot,crown))*lerp(30,9,saturate(.5+7*lee)));
                // Each fold of the crown is bright where it turns to the sun. The foot lets light through only where it is thin.
                float facing=_FieldLead*dot(2.2*high.gb+1.5*fold.gb+.9*curl.gb-2.3,normalize(_MainLightPosition.xz));
                foot=max(0,foot);
                half light=lerp(.45*exp(-22*foot),1.1*saturate(.62+3*facing),saturate(.42+6*(crown-.75*foot)));
                half3 lit=lerp(half3(.34,.365,.43)*lerp(1,fill,.5h),1.05h*lerp(.98h,sun,.4h),saturate(light));
                lit=lerp(lit*fill,lit,day);
                lit=lerp(lit,sky,.8*exp(-7*up));
                return half4(lerp(sky,lit,cover*smoothstep(.02,.1,up)),1);
            }
            ENDHLSL
        }
    }
}
