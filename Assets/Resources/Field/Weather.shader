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
                float3 view=TransformWorldToView(position);
                o.eye=-view.z;
                o.detail=uv.z>0 ? abs(uv.x-saturate(uv.x)) : 0;
                if (uv.z>0) uv.x=saturate(uv.x);
                // Test the nearest extent at every LOD. The fragment clips
                // to the actual chord, including soot and low-detail curls.
                if (uv.z>0 && _VolumeSteps>0) view.z+=uv.z;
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

            // The field scrolls up in parcel space. Broaden the rising head
            // and turn its outer folds back down without a second noise tap.
            float3 Billow(float3 p)
            {
                float radius2=dot(p.xz,p.xz);
                p.xz*=1-.31*p.y;
                p.y+=.32*radius2;
                return p;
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
                float end=reach;
                if (_VolumeSteps>0)
                {
                    float scene=LinearDepthToEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)));
                    end=min(reach,(scene-i.eye)/i.uv.z);
                    if (end<=-reach) return 0;
                }
                float contact=smoothstep(-reach,0,end);
                bool impact=i.uv.w<0;
                float3 phase=float3(.081,-.27,.12)*(impact ? -1-i.uv.w : i.uv.w);
                float3 frequency=impact ? float3(.52,.44,.52) : float3(.46,.42,.46);
                half daylight=saturate((_MainLightColor.r-.46h)*.55h);
                half3 sky=SkyFill();
                half3 sunlight=lerp(sky,_MainLightColor.rgb/max(.95h,_MainLightColor.r),daylight);
                half3 ambient=sky*half3(.88h,.97h,1.1h);
                half4 shell=0;
                UNITY_BRANCH if (i.detail<1)
                {
                    // A single lit envelope still has thickness against a wall.
                    float3 dome=mul((float3x3)UNITY_MATRIX_I_V,float3(q,reach));
                    half4 field=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,
                        Billow(dome)*frequency*.76+phase,0);
                    half sun=saturate(.46h+.5h*dot(dome+(field.gba-.5h)*3.9h,_MainLightPosition.xyz));
                    half beam=sun*sun*daylight;
                    half density=chord+(field.r-.5h)*(impact ? 1.64h : 1.14h);
                    if (!impact) density=max(density,2*chord-1);
                    half opacity=smoothstep(.08h,.73h,density)*smoothstep(0,.32,chord)*i.tint.a;
                    half3 scatter=ambient*(.64h-.34h*daylight)+sunlight*(beam*1.53h);
                    shell=half4(i.tint.rgb*(scatter+i.flash*2),opacity*(1-i.detail)*contact);
                    if (i.detail<=0) return shell;
                }
                float stepLength=(reach+end)/max(1.0,_VolumeSteps);
                float z=reach-(.5+.10*(InterleavedGradientNoise(i.clip.xy,0)-.5))*stepLength;
                float3 p=mul((float3x3)UNITY_MATRIX_I_V,float3(q,z));
                float3 advance=mul((float3x3)UNITY_MATRIX_I_V,float3(0,0,-1))*stepLength;
                // Stronger turbulence opens gaps through the core. A steeper
                // radial falloff keeps the surviving folds inside the soft rim.
                float radial=impact ? 2.23 : 1.67;
                float breakup=impact ? 5.6 : 3.68;
                float threshold=impact ? .66 : .39;
                // The view rotation preserves radius. The projection onto
                // the sun advances by a constant amount along this ray.
                float sun=dot(p,_MainLightPosition.xyz);
                float sunStep=dot(advance,_MainLightPosition.xyz);
                float extinction=(impact ? -3.25 : -2.72)*stepLength*i.tint.a;
                // Keep directional relief on pale screening smoke and the
                // thinner outer curls. Only the last wisps lose definition.
                float relief=daylight*lerp(.32,1,smoothstep(.06,.42,i.tint.a));
                float3 slopeLight=_MainLightPosition.xyz*frequency*(6.3*relief);
                float through=1,light=0,lightDepth=0;
                [loop] for (int j=0;j<(int)_VolumeSteps;j++)
                {
                    float4 field=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,Billow(p)*frequency+phase,0);
                    float core=max(0,chord-z*z);
                    float eddy=field.r-.52;
                    // A screening bank always retains its dense middle. Only
                    // an impact plume can tear all the way through its core.
                    float floorDensity=impact ? 0 : 2*core-1;
                    float density=saturate(max(floorDensity,core*radial+eddy*breakup-threshold))*saturate(core*6);
                    UNITY_BRANCH if (density>0)
                    {
                        float path=sqrt(core+sun*sun)-sun;
                        // The two faces of a fold can have equal density but
                        // very different exposure to the sun.
                        float slope=dot(field.gba*2-1,slopeLight);
                        path=max(0,path*(1+1.06*relief)-eddy*(2.5*relief)-slope);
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
                if (alpha<=0) return shell;
                // Positive z is towards the eye. As the visible chord shrinks,
                // keep its lighting on the near fold, even in deep shadow.
                float litZ=lightDepth/max(light,1e-7);
                litZ=lerp(reach,clamp(litZ,-end,reach),contact);
                float3 world=i.planeWS-GetViewForwardDir()*(i.uv.z*litZ);
                if (MainLightShadowsAvailable() && GetMainLightShadowParams().x>0)
                {
                    float4 coord=TransformWorldToShadowCoord(world,true);
                    half shadow=SampleMainLightRealtimeShadow(coord,true);
                    light*=lerp(shadow,1,GetMainLightShadowFade(world));
                }
                float fill=lerp(.48,.27-.11*alpha,relief);
                float beam=lerp(.91,2.6,relief)*light/max(.0001,alpha);
                // Backlit crowns scatter warm light along the thin outer folds.
                half forward=Pow4(saturate(.5+.5*dot(GetViewForwardDir(),_MainLightPosition.xyz)));
                half3 rim=sunlight*relief*beam*(1-alpha)*(.044+.35*forward);
                half3 flash=FlashLight(world,half3(0,0,0));
                half3 lit=i.tint.rgb*(ambient*fill+sunlight*beam+flash*3)+rim;
                float thick=alpha*i.detail*contact;
                return half4(lerp(shell.rgb,lit,thick/max(shell.a+thick,.00001)),shell.a+thick);
            }

            // Wien ratios for 650, 550 and 450 nm, white balanced at 6500 K.
            half3 Blackbody(float heat)
            {
                float kelvin=900+4200*heat*heat;
                float2 gb=exp2(float2(5806,14193)*(1.0/6500-rcp(kelvin)));
                return half3(.056,.042,.033)*SkyFill()*(1-heat)+half3(1,gb)*(8*heat*heat);
            }

            // Sorted hot quads use the same soft intersections as a muzzle
            // flash. Zero disables the depth read on the distant path.
            half ContactFade(Varying i,half softness)
            {
                half fade=1;
                UNITY_BRANCH if (softness>.01h)
                {
                    float scene=LinearDepthToEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.clip)));
                    fade=smoothstep(0.0,(float)softness,scene-i.eye);
                }
                return fade;
            }

            // Phase -4..-5 is one turn of the repeat-wrapped field clock.
            // Hot gas draws in at the base, then tears into narrowing tongues.
            half4 Flame(Varying i)
            {
                float y=i.uv.y;
                float phase=-4-i.uv.w;
                float3 at=float3(.42*i.uv.x,.69*y-phase,.35*y+phase);
                half3 curl=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,at,0).rgb-.5h;
                half side=2*i.uv.x-1;
                half flame=.76h-.73h*y+curl.r*.67h-abs(side+curl.b*(.45h+1.75h*y));
                half edge=smoothstep(0,.22,1-abs(side))*smoothstep(0,.24,1-y)*smoothstep(0,.11,y);
                half a=i.tint.a*edge*smoothstep(-.13h,.17h,flame);
                if (a<=0) return 0;
                half heat=saturate(i.tint.r-.36h*y+.66h*curl.r+.32h*curl.g-.28h*(1-saturate(2*flame)));
                return half4(Blackbody(heat),a*ContactFade(i,i.tint.g));
            }

            // Phase -6..-7 is a blast lobe's age. Carry a coarse fold up
            // through a finer skin. Break up the edges as hot gas mixes
            // with the smoke behind it, without a dark rim per pocket.
            half4 Fireball(Varying i)
            {
                float2 q=2*i.uv.xy-1;
                float r2=dot(q,q);
                if (r2>=1) return 0;
                float age=-6-i.uv.w;
                float3 dome=mul((float3x3)UNITY_MATRIX_I_V,float3(q,sqrt(1-r2)));
                float3 at=dome*(.34+.1*age)+float3(1.7,2.3,-1.2)*i.tint.g;
                at.y-=.22*age;
                half4 fold=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,at,0)-.5h;
                float3 skin=at*2.83+fold.gba*.26;
                skin.y+=.28*age;
                half4 fleck=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,skin,0)-.5h;
                half depth=.73h-r2+1.04h*fold.r+.42h*fleck.r-.18h*age;
                half a=i.tint.a*smoothstep(-.08h,.36h,depth)*smoothstep(0,.34,1-r2);
                if (a<=0) return 0;
                // Cooler folds separate the pockets of burning gas. Let the
                // lit underside of each fold show through the thinning skin.
                half ridge=dot(fleck.gba,half3(.6h,-1.15h,.35h));
                half hot=saturate(i.tint.r*(.84h+.82h*fold.r+.58h*fleck.r+ridge)-.16h*r2-.16h*age);
                hot*=smoothstep(-.12h,.32h,depth);
                half sun=saturate(.5h+.5h*dot(dome+fold.gba*3,_MainLightPosition.xyz));
                half soot=.28h+sun*sun*saturate(_MainLightColor.r*.43h)*1.78h;
                return half4(Blackbody(hot)*lerp(soot,1,saturate(hot*3)),a*ContactFade(i,i.tint.b));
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
                UNITY_BRANCH if (i.uv.w<=-5.5) return Fireball(i);
                UNITY_BRANCH if (i.uv.w<=-3.5) return Flame(i);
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
                half alpha=i.tint.a*cloud*ContactFade(i,softness);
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
