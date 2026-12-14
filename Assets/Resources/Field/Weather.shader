Shader "Siltline/Wind"
{
    Properties
    {
        _MainTex("Smoke",2D)="white"{}
        _Turbulence("Smoke density",3D)=""{}
        _VolumeSteps("Smoke samples",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "ReflectedSky.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE3D(_Turbulence);
            SAMPLER(sampler_Turbulence);
            CBUFFER_START(UnityPerMaterial)
                float _VolumeSteps;
            CBUFFER_END
            struct Varying
            {
                float4 clip:SV_POSITION;
                float4 uv:TEXCOORD0;
                float eye:TEXCOORD1;
                half4 tint:COLOR;
                half3 flash:TEXCOORD2;
            };
            Varying Vert(float3 position:POSITION,float4 uv:TEXCOORD0,half4 tint:COLOR)
            {
                Varying o;
                // Draw the front of the parcel's bounds, not the centre plane.
                // A wall through its middle must leave the near half visible.
                float3 view=TransformWorldToView(position);
                o.eye=-view.z;
                view.z+=uv.z;
                o.clip=mul(UNITY_MATRIX_P,float4(view,1));
                o.uv=uv;
                o.tint=tint;
                o.flash=FlashLight(position,half3(0,0,0));
                o.tint.a*=BorderVisibility(position.xz);
                return o;
            }

            // Orthographic rays are parallel. Intersect the unit sphere in
            // view space, then sample in world axes so orbiting the camera
            // reveals the other side of the same eddies.
            half4 Smoke(Varying i)
            {
                float2 q=i.uv.xy*2-1;
                float chord=1-dot(q,q);
                if (chord<=0) return 0;
                float reach=sqrt(chord);
                float scene=LinearDepthToEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)));
                float end=min(reach,(scene-i.eye)/i.uv.z);
                if (end<=-reach) return 0;
                float stepLength=(reach+end)/_VolumeSteps;
                float3 dir=mul((float3x3)UNITY_MATRIX_I_V,float3(0,0,-1));
                float3 p=mul((float3x3)UNITY_MATRIX_I_V,float3(q,reach-.5*stepLength));
                float3 phase=float3(.081,-.27,.12)*i.uv.w;
                float through=1,light=0;
                [loop] for (int j=0;j<(int)_VolumeSteps;j++)
                {
                    float n=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,p*.52+phase,0).r;
                    float core=saturate(1-dot(p,p));
                    float density=saturate(core*1.36+(n-.52)*1.82-.22)*saturate(core*6);
                    // Approximate the optical path to the sun through the
                    // remaining sphere. Cooler shade collects in the centre.
                    float sun=dot(p,_MainLightPosition.xyz);
                    float path=sqrt(core+sun*sun)-sun;
                    float lit=.48+1.02*exp2(-path*(.76+density));
                    float absorb=1-exp2(-2.2*density*stepLength*i.tint.a);
                    light+=through*absorb*lit;
                    through*=1-absorb;
                    p+=dir*stepLength;
                }
                float alpha=1-through;
                return half4(i.tint.rgb*(SkyFill()*(light/max(.0001,alpha))+i.flash),alpha);
            }

            half4 Frag(Varying i):SV_Target
            {
                UNITY_BRANCH if (i.uv.z>0) return Smoke(i);
                half cloud=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv.xy).r;
                // Keep sparks and hot flashes emissive as the air darkens.
                half hot=smoothstep(.6,1,max(i.tint.r,max(i.tint.g,i.tint.b)));
                return half4(i.tint.rgb*lerp(SkyFill()+i.flash,1,hot),i.tint.a*cloud);
            }
            ENDHLSL
        }
    }
}
