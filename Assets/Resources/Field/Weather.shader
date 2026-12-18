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
                half detail:TEXCOORD4;
            };
            Varying Vert(float3 position:POSITION,float4 uv:TEXCOORD0,half4 tint:COLOR)
            {
                Varying o;
                // Draw the front of the parcel's bounds, not the centre plane.
                // A wall through its middle must leave the near half visible.
                float3 view=TransformWorldToView(position);
                o.eye=-view.z;
                o.detail=uv.z>0 ? abs(uv.x-saturate(uv.x)) : 0;
                if (uv.z>0) uv.x=saturate(uv.x);
                view.z+=max(0,uv.z)*o.detail;
                o.clip=mul(UNITY_MATRIX_P,float4(view,1));
                if (uv.z<0) o.clip.z=UNITY_NEAR_CLIP_VALUE*o.clip.w;
                o.uv=uv;
                o.tint=tint;
                o.planeWS=position;
                o.flash=uv.z<0 || o.detail>=1 ? 0 : FlashLight(position,half3(0,0,0));
                o.tint.a*=BorderVisibility(position.xz);
                return o;
            }

            // Negative radius bounds a plume's shadow. Trace from the opaque
            // surface towards the sun so objects above it stay in full light.
            half4 PlumeShade(Varying i)
            {
                if (!MainLightShadowsAvailable() || GetMainLightShadowParams().x<=0) return 0;
                float scene=LinearDepthToEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)));
                float3 world=i.planeWS+GetViewForwardDir()*(scene-i.eye);
                float3 p=(world-i.uv.xyw)/-i.uv.z;
                float travel=-dot(p,_MainLightPosition.xyz);
                float3 offset=p+travel*_MainLightPosition.xyz;
                float d2=dot(offset,offset);
                if (travel<=0 || d2>=1) return 0;
                float eddy=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,offset*.42+i.tint.r,0).r;
                half density=smoothstep(0,.76,1-d2)*saturate(.8+2*(eddy-.5));
                half sun=SampleMainLightRealtimeShadow(TransformWorldToShadowCoord(world,true),true);
                sun*=saturate(_MainLightColor.r*.42h)*GetMainLightShadowParams().x;
                half opacity=i.tint.a*density*sun*saturate(travel)*(1-GetMainLightShadowFade(world));
                return half4(.034h,.03h,.026h,opacity);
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
                bool impact=i.uv.w<0;
                float3 phase=float3(.081,-.27,.12)*(impact ? -1-i.uv.w : i.uv.w);
                float3 frequency=impact ? float3(.58,.4,.58) : float3(.52,.52,.52);
                half4 shell=0;
                UNITY_BRANCH if (i.detail<1)
                {
                    // One lit envelope for small or distant parcels. Low quality
                    // never fetches scene depth, even when the puff fills the view.
                    float3 dome=mul((float3x3)UNITY_MATRIX_I_V,float3(q,reach));
                    half4 field=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,
                        dome*frequency*.72+phase,0);
                    half sun=saturate(.5h+.5h*dot(dome+(field.gba-.5h)*2.6h,_MainLightPosition.xyz));
                    half beam=lerp(.56h,1.46h,sun)*saturate(_MainLightColor.r*.43h);
                    half density=saturate(chord+(field.r-.5h)*(impact ? .95h : .56h));
                    half opacity=smoothstep(0,.75h,density)*saturate(chord*4)*i.tint.a;
                    shell=half4(i.tint.rgb*(SkyFill()*(.55h+.59h*beam)+i.flash*2),opacity);
                    if (i.detail<=0) return shell;
                }
                float scene=LinearDepthToEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)));
                float end=min(reach,(scene-i.eye)/i.uv.z);
                if (end<=-reach) return 0;
                float stepLength=(reach+end)/_VolumeSteps;
                float z=reach-(.5+.35*(InterleavedGradientNoise(i.clip.xy,0)-.5))*stepLength;
                float3 p=mul((float3x3)UNITY_MATRIX_I_V,float3(q,z));
                float3 advance=mul((float3x3)UNITY_MATRIX_I_V,float3(0,0,-1))*stepLength;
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
                shell.a*=(1-i.detail)*smoothstep(-reach,0,end);
                if (alpha<=0) return shell;
                // Positive z is towards the eye. Sample at the light-weighted
                // depth of the visible chord, never on the wall behind it.
                float3 world=i.planeWS-GetViewForwardDir()*(i.uv.z*lightDepth/max(light,1e-7));
                if (MainLightShadowsAvailable() && GetMainLightShadowParams().x>0)
                {
                    float4 coord=TransformWorldToShadowCoord(world,true);
                    half shadow=SampleMainLightRealtimeShadow(coord,true);
                    light*=lerp(shadow,1,GetMainLightShadowFade(world));
                }
                float fill=lerp(.48,.13,relief);
                float beam=lerp(1.02,3.05,relief)*light/max(.0001,alpha);
                // Backlit crowns scatter warm light along the thin outer folds.
                half forward=Pow4(saturate(.5+.5*dot(GetViewForwardDir(),_MainLightPosition.xyz)));
                half3 rim=half3(.38,.29,.19)*relief*beam*(1-alpha)*(.42+1.7*forward);
                half3 flash=FlashLight(world,half3(0,0,0));
                half3 lit=i.tint.rgb*(SkyFill()*(fill+beam)+flash*3)+rim;
                float thick=alpha*i.detail;
                return half4(lerp(shell.rgb,lit,thick/max(shell.a+thick,.00001)),shell.a+thick);
            }

            // Wien ratios for 650, 550 and 450 nm, white balanced at 6500 K.
            half3 Blackbody(float heat)
            {
                float kelvin=900+4200*heat*heat;
                float2 gb=exp2(float2(5806,14193)*(1.0/6500-rcp(kelvin)));
                return half3(.056,.042,.033)*SkyFill()*(1-heat)+half3(1,gb)*(8*heat*heat);
            }

            half4 Frag(Varying i):SV_Target
            {
                UNITY_BRANCH if (i.uv.z<0) return PlumeShade(i);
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
                    float3 uvw=float3(i.uv.xy*float2(.82,1.3),i.uv.w);
                    half3 grain=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,uvw,0).rgb-.5h;
                    half side=2*i.uv.x-1+.97h*grain.b;
                    half depth=.72h-.36h*i.uv.y-abs(side)+1.12h*grain.r;
                    half coverage=smoothstep(-.17h,.22h,depth)*saturate(2.4h*cloud);
                    half lip=saturate(side+4*grain.g)*saturate(1-2.8h*depth);
                    half3 rim=half3(.61,.45,.28)*saturate(_MainLightColor.r*.36h)+half3(3.5,1.82,.63)*i.flash.r;
                    // Backlight fine grains until the rising earth thickens.
                    half3 spill=i.flash*(1-i.tint.a)*saturate(1-2*depth);
                    return half4(i.tint.rgb*(SkyFill()+i.flash)+spill+lip*rim,coverage*i.tint.a);
                }
                // Fade the hot core where it meets a body or wall. Keep the
                // depth test so the flash never bleeds through solid cover.
                bool fire=i.uv.w<-1;
                float softness=-i.uv.w-(fire ? 2 : 0);
                UNITY_BRANCH if (softness>.01)
                {
                    float scene=LinearDepthToEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)));
                    cloud*=smoothstep(0,softness,scene-i.eye);
                }
                half alpha=i.tint.a*cloud;
                if (alpha==0) discard;
                UNITY_BRANCH if (fire)
                {
                    float2 q=i.uv.xy*2-1;
                    float heat=saturate(i.tint.r-.69*dot(q,q)+.32*(cloud-.8));
                    return half4(Blackbody(heat),alpha);
                }
                // Keep sparks and hot flashes emissive as the air darkens.
                half hot=smoothstep(.6,1,max(i.tint.r,max(i.tint.g,i.tint.b)));
                return half4(i.tint.rgb*lerp(SkyFill()+i.flash,1,hot),alpha);
            }
            ENDHLSL
        }
    }
}
