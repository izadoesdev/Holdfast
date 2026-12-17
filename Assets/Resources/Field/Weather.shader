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
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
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
                float3 planeWS:TEXCOORD3;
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
                o.planeWS=position;
                o.flash=uv.z>0 ? 0 : FlashLight(position,half3(0,0,0));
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
                float extinction=(impact ? -2.85 : -2.2)*stepLength*i.tint.a;
                // Direct sun picks out folds in dense smoke. Soot scatters
                // little light, while pale haze is dominated by sky fill.
                float albedo=max(i.tint.r,max(i.tint.g,i.tint.b));
                float relief=smoothstep(.32,.67,i.tint.a)*(impact ? 1 : saturate(min(8*albedo,2-4*albedo)))
                    *saturate((_MainLightColor.r-1)*.75);
                float3 slopeLight=_MainLightPosition.xyz*frequency*(4.6*relief);
                float through=1,light=0,lightDepth=0;
                [loop] for (int j=0;j<(int)_VolumeSteps;j++)
                {
                    float4 field=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,p*frequency+phase,0);
                    float core=max(0,chord-z*z);
                    float eddy=field.r-.52;
                    float density=saturate(core*radial+eddy*breakup-threshold)*saturate(core*6);
                    UNITY_BRANCH if (density>0)
                    {
                        float path=sqrt(core+sun*sun)-sun;
                        // The two faces of a fold can have equal density but
                        // very different exposure to the sun.
                        float slope=dot(field.gba*2-1,slopeLight);
                        path=max(0,path*(1+.9*relief)-eddy*(2.1*relief)-slope);
                        float remaining=through*exp2(extinction*density);
                        float direct=(through-remaining)*exp2(-path*(.76+density));
                        light+=direct;
                        lightDepth+=direct*z;
                        through=remaining;
                    }
                    p+=advance;
                    z-=stepLength;
                    sun+=sunStep;
                }
                float alpha=1-through;
                if (alpha<=0) return 0;
                // Positive z is towards the eye. Sample at the light-weighted
                // depth of the visible chord, never on the wall behind it.
                float3 world=i.planeWS-GetViewForwardDir()*(i.uv.z*lightDepth/max(light,1e-7));
                if (MainLightShadowsAvailable())
                {
                    float4 coord=TransformWorldToShadowCoord(world,true);
                    half shadow=SampleMainLightRealtimeShadow(coord,true);
                    light*=lerp(shadow,1,GetMainLightShadowFade(world));
                }
                float fill=lerp(.48,.15,relief);
                float beam=lerp(1.02,2.65,relief)*light/max(.0001,alpha);
                half3 flash=FlashLight(world,half3(0,0,0));
                return half4(i.tint.rgb*(SkyFill()*(fill+beam)+flash*3),alpha);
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
                // Keep UVs affine across both triangles. Erode the spray in
                // texture space so the lit edge follows individual clumps.
                UNITY_BRANCH if (i.uv.w>0)
                {
                    float3 uvw=float3(i.uv.xy*float2(.5,1.3),i.uv.w);
                    half2 grain=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,uvw,0).rb-.5h;
                    half side=2*i.uv.x-1+.76h*grain.y;
                    half depth=.7h-.38h*i.uv.y-abs(side)+.82h*grain.x;
                    half coverage=smoothstep(-.13h,.24h,depth)*saturate(1.6h*cloud);
                    half lip=smoothstep(.04h,.33h,side)*saturate(.95h-2.6h*depth);
                    half3 rim=half3(.53,.39,.28)*saturate(_MainLightColor.r*.36h)+half3(3,1.33,.48)*i.flash.r;
                    return half4(i.tint.rgb*(SkyFill()+i.flash)+lip*rim,coverage*i.tint.a);
                }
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
