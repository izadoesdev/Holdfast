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
                if (chord<=0 || i.tint.a==0) return 0;
                float reach=sqrt(chord);
                float scene=LinearDepthToEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)));
                float end=min(reach,(scene-i.eye)/i.uv.z);
                if (end<=-reach) return 0;
                float stepLength=(reach+end)/_VolumeSteps;
                float z=reach-.5*stepLength;
                float3 p=mul((float3x3)UNITY_MATRIX_I_V,float3(q,z));
                float3 advance=mul((float3x3)UNITY_MATRIX_I_V,float3(0,0,-1))*stepLength;
                // DrawColumn packs impact phase as -1-phase. Stretch those
                // eddies vertically in world space as they roll up the column.
                bool impact=i.uv.w<0;
                float3 phase=float3(.081,-.27,.12)*(impact ? -1-i.uv.w : i.uv.w);
                float3 frequency=impact ? float3(.58,.4,.58) : float3(.52,.52,.52);
                // Stronger turbulence opens gaps through the core. A steeper
                // radial falloff keeps the surviving folds inside the soft rim.
                float radial=impact ? 2.05 : 1.36;
                float breakup=impact ? 5.4 : 1.82;
                float threshold=impact ? .64 : .22;
                // The view rotation preserves radius. The projection onto
                // the sun advances by a constant amount along this ray.
                float sun=dot(p,_MainLightPosition.xyz);
                float sunStep=dot(advance,_MainLightPosition.xyz);
                float extinction=-2.2*stepLength*i.tint.a;
                // Direct sun picks out folds in dense smoke. Soot scatters
                // little light, while pale haze is dominated by sky fill.
                float albedo=max(i.tint.r,max(i.tint.g,i.tint.b));
                float relief=smoothstep(.42,.65,i.tint.a)*saturate(min(8*albedo,2-4*albedo))
                    *saturate((_MainLightColor.r-1)*.75);
                float thickness=1+.75*relief;
                float protrusion=2.25*relief;
                float through=1,light=0;
                [loop] for (int j=0;j<(int)_VolumeSteps;j++)
                {
                    float n=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,p*frequency+phase,0).r;
                    float core=max(0,chord-z*z);
                    float eddy=n-.52;
                    float density=saturate(core*radial+eddy*breakup-threshold)*saturate(core*6);
                    UNITY_BRANCH if (density>0)
                    {
                        float path=sqrt(core+sun*sun)-sun;
                        // Dense folds reach the sun before the hollows between
                        // them. Keep the eye ray and its coverage unchanged.
                        path=max(0,path*thickness-eddy*protrusion);
                        float remaining=through*exp2(extinction*density);
                        light+=(through-remaining)*exp2(-path*(.76+density));
                        through=remaining;
                    }
                    p+=advance;
                    z-=stepLength;
                    sun+=sunStep;
                }
                // The constant fill sums to the total absorbed fraction.
                float alpha=1-through;
                light=lerp(.48*alpha+1.02*light,.16*alpha+2.1*light,relief);
                return half4(i.tint.rgb*(SkyFill()*(light/max(.0001,alpha))+i.flash),alpha);
            }

            half4 Frag(Varying i):SV_Target
            {
                UNITY_BRANCH if (i.uv.z>0)
                {
                    half4 smoke=Smoke(i);
                    if (smoke.a==0) discard;
                    return smoke;
                }
                half cloud=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv.xy).r;
                half alpha=i.tint.a*cloud;
                if (alpha==0) discard;
                // Keep sparks and hot flashes emissive as the air darkens.
                half hot=smoothstep(.6,1,max(i.tint.r,max(i.tint.g,i.tint.b)));
                return half4(i.tint.rgb*lerp(SkyFill()+i.flash,1,hot),alpha);
            }
            ENDHLSL
        }
    }
}
