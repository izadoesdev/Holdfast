Shader "Siltline/Wind"
{
    Properties
    {
        _MainTex("Smoke",2D)="white"{}
        _Turbulence("Smoke density",3D)=""{}
        _VolumeSteps("Smoke samples",Float)=0
        [HideInInspector] _Coarse("Drawn at half the width and height",Float)=0
        [HideInInspector] _Mark("The mark of a place where something was drawn",Float)=1
        [HideInInspector] _Left("Which places are left to draw: all, or only those with or without that mark",Float)=8
        [HideInInspector] _Marks("Whether the mark stays as it is, is made or taken away",Float)=0
        [HideInInspector] _Adds("Lays its light over the picture. The shadow of a cloud only takes some away",Float)=1
        [HideInInspector] _Keeps("",Float)=10
        [HideInInspector] _Again("Drawn once more to weigh it, without a trace",Float)=0
        _BurstLight("Burst light and cover",2DArray)=""{}
        _BurstBody("Burst front light, fire, dust and depth",2DArray)=""{}
        _BurstDrift("Burst motion",2DArray)=""{}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend [_Adds] [_Keeps]
            ZWrite Off
            Cull Off
            Stencil { Ref [_Mark] ReadMask [_Mark] WriteMask [_Mark] Comp [_Left] Pass [_Marks] }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            // The shadow of a cloud covers more of the picture than the cloud. Drawn by itself, it doesn't pay for the smoke.
            // First every cloud adds how deep the sunbeam goes through it, then the picture is dimmed by all of them at once.
            // The corners know it too: nothing lights a shadow, and Apple's compiler falls over the fires that nobody reads there.
            #pragma multi_compile_local _ _CLOUD_DEPTH _CLOUD_SHADE
            #if defined(_CLOUD_DEPTH) || defined(_CLOUD_SHADE)
            #define SHADOW_ONLY
            #endif
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "ReflectedSky.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE3D(_Turbulence);
            SAMPLER(sampler_Turbulence);
            TEXTURE2D_ARRAY(_BurstLight);
            TEXTURE2D_ARRAY(_BurstBody);
            TEXTURE2D_ARRAY(_BurstDrift);
            #if defined(_CLOUD_SHADE)
            TEXTURE2D_FLOAT(_CloudShade);
            #endif
            CBUFFER_START(UnityPerMaterial)
                float4 _BurstLight_TexelSize;
                float _VolumeSteps;
                float _Again;
                float _Coarse;
            CBUFFER_END
            // Where the hit stands in every picture of a burst, and how far its
            // motion sheet can carry the dust, both as shares of the picture. The bursts were
            // simulated over level ground and seen from 38 degrees above it.
            static const float2 Foot=float2(.5,.27);
            static const float Swing=.25,FilmFall=1.2799;
            struct Varying
            {
                float4 clip:SV_POSITION;
                float4 uv:TEXCOORD0;
                float eye:TEXCOORD1;
                half4 tint:COLOR;
                half4 flash:TEXCOORD2;
                float3 planeWS:TEXCOORD3;
                half detail:TEXCOORD4;
                float4 sheet:TEXCOORD5;
                half4 sun:TEXCOORD6;
                // What fires send this burst: lux from its right, its left, above and the front, then from below, from behind
                // and how much of all that is white. The last is how wide a fire among its smoke is, squared.
                float4 lux:TEXCOORD7;
                float4 rest:TEXCOORD8;
                float4 fire:TEXCOORD9; // the way to that fire along the picture, its height and towards the eye, and its candela
                half4 air:TEXCOORD10; // the light of the haze in front of it, and the share of its own that comes through
            };

            // Smoke right before the lens of a gun sight is far out of its focus, so most of the view comes past it. In metres, 0 without one.
            float _SightClear;
            half PastSight(float eye) { return _SightClear>0 ? lerp(.12h,1,(half)smoothstep(.5*_SightClear,_SightClear,eye)) : 1; }

            half3 Unpack(float colour) { return floor(fmod(colour*float3(1.0/65536,1.0/256,1),256))/255; }

            float SceneMetres(Varying i)
            {
                // Of the four places a dot of the small picture covers, the last one's (Billows.shader asks for the same).
                float depth=SampleSceneDepth(GetNormalizedScreenSpaceUV(_Coarse>0 ? 2*i.clip.xy+.5 : i.clip.xy));
                return IsPerspectiveProjection() ? LinearEyeDepth(depth,_ZBufferParams) : LinearDepthToEyeDepth(depth);
            }

            // Along the ray, per metre of eye depth. The side rays diverge under a real lens.
            float3 SightRay(Varying i)
            {
                return IsPerspectiveProjection() ? (i.planeWS-GetCameraPositionWS())/max(i.eye,_ProjectionParams.y) : GetViewForwardDir();
            }

            // Bias depth only. Moving a vertex towards a perspective eye would balloon the entire sheet.
            float4 CloudClip(float3 view,float front)
            {
                float4 clip=mul(UNITY_MATRIX_P,float4(view.xy,front,1));
                if (IsPerspectiveProjection())
                {
                    float4 plane=mul(UNITY_MATRIX_P,float4(view,1));
                    plane.z=clip.z*plane.w/max(clip.w,_ProjectionParams.y);
                    return plane;
                }
                return clip;
            }

            // A cloud ends before its picture does. A small copy still holds dust in its last texel,
            // which would show from far away as a square.
            half Inside(float2 at,float lod)
            {
                float2 edge=min(at,1-at);
                return smoothstep(0,max(.05,1.5*_BurstLight_TexelSize.x*exp2(lod)),min(edge.x,edge.y));
            }

            // Fires and flashes light a cloud from where they stand. The film says how much of the light from the right, the left,
            // above and the front reaches each fold, and squares of the direction share a light out between those four, as they do
            // the sun's. What none of the four reaches lies open to below, where the sun never stands but most fires do. From
            // metres away that changes little over a picture, so its corners add up all such fires. The few that burn among the
            // smoke are handed on as one fire in their middle, for CloudLight to place each fold against it.
            void Lit(inout Varying o,float3 position,float2 across,float2 rise,float2 foot)
            {
                float3 ray;
                float squared, candela, white=0, all=0, wide=0;
                bool hot;
                [loop] for (int j=0;j<12;j+=2)
                {
                    if (!Flash(j,position,ray,squared,candela,hot)) break;
                    float4 source=_FieldFlashes[j], bounds=_FieldFlashes[j+1];
                    float3 seen=mul((float3x3)UNITY_MATRIX_V,ray), way=float3(dot(seen.xy,across),dot(seen.xy,rise),seen.z);
                    float size=o.sheet.x;
                    float among=1-smoothstep(.4,.7,length(way-float3(foot,0))/max(size,2*sqrt(bounds.x)));
                    // Houses keep it from the smoke behind them. A fire in the cloud's own middle shines through all of it.
                    [branch] if (among<1) candela*=FireShade(j,ray).x;
                    // By day one that reaches less than a quarter of the picture changes nothing in it.
                    float inside=among*source.w*(1-smoothstep(.5,1,.0625*size*size*bounds.z)), lux=(1-among)*candela/squared;
                    o.fire+=float4(way,1)*inside;
                    wide+=bounds.x*inside;
                    way*=rsqrt(squared);
                    way*=abs(way);
                    o.lux+=lux*max(float4(way.x,-way.x,way.y,way.z),0);
                    o.rest.xy+=lux*max(-way.yz,0);
                    lux+=inside/squared;
                    all+=lux;
                    if (hot) white+=lux;
                }
                o.fire.xyz/=max(o.fire.w,1e-6);
                o.rest.zw=float2(white/max(all,1e-6),wide/max(o.fire.w,1e-6));
            }

            // The sun at four places, each looked at once, at another corner of what its shadow is spread over. Nearly everywhere
            // they agree, far from any shadow's edge, and nine looks at each place would say the same.
            bool Agree(float4 at[4],out half open)
            {
                half seen=0;
                bool within=true;
                [unroll] for (int k=0;k<4;k++)
                {
                    float2 corner=1.5*(float2(k&1,k>>1)*2-1)*_MainLightShadowmapSize.xy;
                    seen+=.25h*(half)SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture,sampler_LinearClampCompare,float3(at[k].xy+corner,at[k].z));
                    within=within && at[k].z>0 && at[k].z<1;
                }
                open=seen>=1 ? 1 : 1-GetMainLightShadowParams().x;
                return seen>=1 || seen<=0 && within;
            }

            // What a wall in the shade gets from the sky and the ground around, in its own colour (VideoSettings.Orbit): the sunlit
            // ground takes most of the blue out of it.
            half3 WallShade()
            {
                float3 wall=max(unity_AmbientEquator.rgb,1e-5);
                return dot(SkyFill(),half3(.185h,.7295h,.0866h))*half3(wall/dot(wall,float3(.2126,.7152,.0722)));
            }

            // What a fold turned straight at the sun or the moon gets, against 1 in the noon sun. By day the lens keeps that nearly even.
            // In less light the picture gets darker, and dust by as much as the ground it comes from (Laws.Lamplit, 1.6 at noon),
            // but no light gives more than its strength against the noon sun's, whose red is 2.28 and whose colour is .9 as bright as
            // its red. `there` is how much of the hour's light has a direction.
            half3 Beam(out half there)
            {
                half3 sun=_MainLightColor.rgb;
                half full=.9h*_LampLens.y/1.6h,strong=max(dot(sun,half3(.2126h,.7152h,.0722h)),.0001h);
                half3 beam=sun*max(saturate((sun.r-.46h)*.55h)/max(.95h,sun.r),min(full/strong,.44h));
                there=saturate(dot(beam,half3(.2126h,.7152h,.0722h))/max(full,.0001h));
                return beam;
            }

            half Sunned(float3 world)
            {
                float4 at=TransformWorldToShadowCoord(world,true), all[4]={at,at,at,at};
                half open;
                UNITY_BRANCH if (!Agree(all,open)) open=SampleMainLightRealtimeShadow(at,true);
                return open;
            }

            // The mean of four places in one cloud.
            half SunAmong(float3 a,float3 b,float3 c,float3 d)
            {
                float4 at[4]={TransformWorldToShadowCoord(a,true),TransformWorldToShadowCoord(b,true),
                    TransformWorldToShadowCoord(c,true),TransformWorldToShadowCoord(d,true)};
                half open;
                UNITY_BRANCH if (!Agree(at,open))
                    open=.25h*(SampleMainLightRealtimeShadow(at[0],true)+SampleMainLightRealtimeShadow(at[1],true)
                        +SampleMainLightRealtimeShadow(at[2],true)+SampleMainLightRealtimeShadow(at[3],true));
                return open;
            }

            // The haze is one share taken and one light added for every colour, so black and white tell both.
            half4 Haze(float3 world)
            {
                half clear=saturate(ClearAir(world));
                half3 fog=unity_FogColor.rgb*(1-clear), light=ValleyMist(fog,world);
                return half4(light,ValleyMist(fog+clear,world).g-light.g);
            }

            // Light that has gone from grain to grain comes from everywhere within half a cloud, so the edge of a shadow is as wide
            // as that in it. It changes that slowly that the corners of the picture are enough, each the mean of a quarter.
            half Wandered(float3 position,float2 uv,float width,float2 across,float2 rise,bool leaves)
            {
                if (!MainLightShadowsAvailable() || GetMainLightShadowParams().x<=0) return 1;
                float3 x=mul(float3(across,0),(float3x3)UNITY_MATRIX_V)*width, y=mul(float3(rise,0),(float3x3)UNITY_MATRIX_V)*width;
                float3 z=UNITY_MATRIX_V[2].xyz*width, middle=position+x*(.5-uv.x)+y*(.5-uv.y);
                float ground=(position+x*(Foot.x-uv.x)+y*(Foot.y-uv.y)).y+.06*width;
                middle+=(uv.x>.5 ? .2 : -.2)*x+(uv.y>.5 ? .2 : -.2)*y;
                if (leaves) middle+=.25*z; // in front of the wall that it leaves, not half inside
                half open=0;
                [loop] for (int k=0;k<8;k++)
                {
                    float3 at=middle+((k&1)-.5)*.3*x+((k>>1&1)-.5)*.3*y+((k>>2)-.5)*.4*z;
                    at.y=max(at.y,ground);
                    open+=.125h*SampleMainLightRealtimeShadow(TransformWorldToShadowCoord(at,true),true);
                }
                return lerp(open,1,GetMainLightShadowFade(position));
            }

            Varying Vert(float3 position:POSITION,float4 uv:TEXCOORD0,float4 tint:COLOR)
            {
                Varying o=(Varying)0; // Lit takes it before the last rows are filled
                float3 view=TransformWorldToView(position);
                o.eye=-view.z;
                o.sheet=0;
                o.sun=0;
                o.lux=o.rest=o.fire=0;
                o.air=uv.z<0 && uv.w>=-8 ? half4(0,0,0,1) : Haze(position); // the shadow of a cloud has none
                if (uv.w<-8)
                {
                    // A picture of a burst stands in the plane of the hit. Each pixel has a depth of its
                    // own, up to one width of the picture nearer, so test the picture from there.
                    float code=-16-uv.w;
                    float span=FrameRadius(o.eye);
                    float texels=_BurstLight_TexelSize.z*2*span/(_ScaledScreenParams.y*tint.b);
                    // A whole turn above the picture's number is 256 steps of 1024. One more turn says that
                    // the cloud leaves a wall or a barrel rather than the ground, two that it is a length of rope, and
                    // three that it is a ball of smoke on the ground. The sheets hold light from the picture's own
                    // sides, so turn the sun with it, or mirror it.
                    float turn=floor(abs(uv.z)/1024),kind=floor(turn/256);
                    // A rope of no colour is the shadow of one, and soft.
                    o.sheet=float4(tint.b,floor(code)/4096,log2(max(texels,1e-4)),kind>2 ? 2 : 1-kind);
                    if (kind>2) o.air=half4(0,0,0,1); // a wall of smoke keeps its own look
                    if (tint.r+tint.g==0) o.sheet.z=max(3,o.sheet.z+1);
                    o.uv=float4(uv.xy,abs(uv.z)-1024*turn,-16-frac(code));
                    float2 rise;
                    sincos(turn*(TWO_PI/256),rise.x,rise.y);
                    float3 sun=mul((float3x3)UNITY_MATRIX_V,_MainLightPosition.xyz);
                    // Even steps above the opacity say how hot the fire still burns. Steps of 128 say how much of its finest
                    // folds old dust has lost, in fifteenths.
                    float worn=floor(tint.a/128),heat=2*floor(.5*tint.a-64*worn);
                    float2 across=float2(rise.y,-rise.x)*(uv.z<0 ? -1 : 1);
                    o.sun=float4(dot(sun.xy,across),dot(sun.xy,rise),sun.z,1-worn/15);
                    #if !defined(SHADOW_ONLY)
                    Lit(o,position,across,rise,kind==2 ? 0 : (Foot-uv.xy)*tint.b);
                    #endif
                    o.tint=half4(Unpack(tint.r),(tint.a-128*worn-heat)*BorderVisibility(position.xz));
                    o.flash=half4(Unpack(tint.g),Wandered(position,uv.xy,tint.b,across,rise,kind==1));
                    o.planeWS=position;
                    o.detail=heat/32;
                    float front=_VolumeSteps>0 ? min(view.z+tint.b,-1.01*_ProjectionParams.y) : view.z+.36*tint.b;
                    o.clip=CloudClip(view,front);
                    return o;
                }
                o.detail=uv.z>0 ? abs(uv.x-saturate(uv.x)) : 0;
                if (uv.z>0) uv.x=saturate(uv.x);
                // Test the nearest extent at every LOD. The fragment clips
                // to the actual chord, including soot and low-detail curls.
                float front=uv.z>0 && _VolumeSteps>0 ? view.z+uv.z : view.z;
                o.clip=CloudClip(view,IsPerspectiveProjection() ? min(front,-_ProjectionParams.y) : front);
                if (uv.z<0) o.clip.z=UNITY_NEAR_CLIP_VALUE*o.clip.w;
                o.uv=uv;
                o.tint=tint;
                o.planeWS=position;
                #if defined(SHADOW_ONLY)
                o.flash=half4(0,0,0,1);
                #else
                o.flash=uv.z<0 ? half4(0,0,0,1) : FlashLight(position,half3(0,0,0));
                #endif
                o.tint.a*=BorderVisibility(position.xz);
                return o;
            }

            // The solid thing seen here.
            float3 Behind(Varying i) { return i.planeWS+SightRay(i)*(SceneMetres(i)-i.eye); }

            // A negative size bounds a cloud's shadow: its own outline, taken from the picture the sun would see. Trace from
            // the opaque surface towards the sun, so that objects above the cloud stay in full light. Gives how deep the
            // sunbeam goes through this cloud, which adds up over all of them.
            float PlumeDepth(Varying i)
            {
                if (!MainLightShadowsAvailable() || GetMainLightShadowParams().x<=0) return 0;
                float3 from=Behind(i)-i.uv.xyw, across=normalize(cross(float3(0,1,0),_MainLightPosition.xyz));
                float2 at=float2(dot(from,across),dot(from,cross(_MainLightPosition.xyz,across)))/-i.uv.z;
                float2 here=Foot+at, next=Foot+at*i.tint.b;
                UNITY_BRANCH if (any(abs(here-.5)>.5) && any(abs(next-.5)>.5)) return 0;
                float cover=lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,here,i.tint.g-1,3).a*Inside(here,3),
                    SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,next,i.tint.g,3).a*Inside(next,3),i.tint.r);
                cover*=smoothstep(.06,-.1,dot(from,_MainLightPosition.xyz)/-i.uv.z)*i.tint.a;
                return -log(1-min(cover,.99));
            }

            #if defined(_CLOUD_SHADE)
            // What all clouds together leave of each colour: they keep the sun away and never the sky, so their shadow is as blue
            // as that of a house and never darker. The picture has steps of a 64th in red and green and of a 32nd in blue, and is
            // rounded down each time it is dimmed. Dimmed by one faint cloud after another, sunlit snow turned yellow. So it is
            // dimmed once, and not by less than it can show.
            half3 PlumeShade(Varying i)
            {
                float cover=1-exp(-SAMPLE_TEXTURE2D_LOD(_CloudShade,sampler_PointClamp,GetNormalizedScreenSpaceUV(i.clip.xy),0).r);
                UNITY_BRANCH if (cover<.006) return 1;
                float3 world=Behind(i);
                cover*=Sunned(world)*GetMainLightShadowParams().x*(1-GetMainLightShadowFade(world));
                // As level ground is lit (LandLight).
                half3 sun=_MainLightColor.rgb*saturate(_MainLightPosition.y);
                return 1-cover*sun/max(sun+SampleSH(half3(0,1,0)),1e-4h);
            }
            #endif

            // The field scrolls up in parcel space. Broaden the rising head
            // and turn its outer folds back down without a second noise tap.
            float3 Billow(float3 p)
            {
                float radius2=dot(p.xz,p.xz);
                p.xz*=1-.31*p.y;
                p.y+=.32*radius2;
                return p;
            }

            // Project each eye ray onto the centre of the unit sphere. Sample in
            // world axes so orbiting the camera reveals the other side of the same eddies.
            half SunAt(float3 world)
            {
                if (!MainLightShadowsAvailable() || GetMainLightShadowParams().x<=0) return 1;
                return lerp(Sunned(world),1,GetMainLightShadowFade(world));
            }

            half4 Smoke(Varying i)
            {
                float2 q=i.uv.xy*2-1;
                float chord=1-dot(q,q);
                float3 ray=SightRay(i), middle=mul((float3x3)UNITY_MATRIX_I_V,float3(q,0));
                float scale=1, shift=0;
                if (IsPerspectiveProjection())
                {
                    scale=length(ray);
                    ray/=scale;
                    shift=dot(middle,ray);
                    middle-=shift*ray;
                    chord+=shift*shift;
                }
                if (chord<=0) return 0;
                float reach=sqrt(chord);
                float end=reach;
                if (_VolumeSteps>0)
                {
                    float scene=SceneMetres(i);
                    end=min(reach,shift+(scene-i.eye)*scale/i.uv.z);
                    if (end<=-reach) return 0;
                }
                half contact=smoothstep(-reach,0,end);
                float3 phase=float3(.081,-.27,.12)*i.uv.w;
                const float3 frequency=float3(.46,.42,.46);
                half daylight;
                half3 sunlight=Beam(daylight);
                half3 ambient=.96h*WallShade();
                half4 shell=0;
                UNITY_BRANCH if (i.detail<1)
                {
                    // A single lit envelope still has thickness against a wall.
                    float3 dome=IsPerspectiveProjection() ? middle-ray*reach : mul((float3x3)UNITY_MATRIX_I_V,float3(q,reach));
                    half4 field=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,
                        Billow(dome)*frequency*.76+phase,0);
                    half sun=saturate(.46h+.5h*dot(dome+(field.gba-.5h)*3.9h,_MainLightPosition.xyz));
                    half beam=sun*sun*SunAt(i.planeWS-ray*(i.uv.z*(shift+reach)));
                    half density=max(chord+(field.r-.5h)*1.14h,2*chord-1);
                    half opacity=smoothstep(.08h,.73h,density)*smoothstep(0,.32,chord)*i.tint.a;
                    half3 scatter=ambient*(.64h-.24h*daylight)+sunlight*(beam*1.53h);
                    shell=half4(i.tint.rgb*(scatter*i.flash.a+i.flash.rgb),opacity*(1-i.detail)*contact);
                    if (i.detail<=0) return shell;
                }
                float stepLength=(reach+end)/max(1.0,_VolumeSteps);
                float z=reach-(.5+.10*(InterleavedGradientNoise(i.clip.xy,0)-.5))*stepLength;
                float3 p=IsPerspectiveProjection() ? middle-ray*z : mul((float3x3)UNITY_MATRIX_I_V,float3(q,z));
                float3 advance=ray*stepLength;
                // The view rotation preserves radius. The projection onto
                // the sun advances by a constant amount along this ray.
                float sun=dot(p,_MainLightPosition.xyz);
                float sunStep=dot(advance,_MainLightPosition.xyz);
                float extinction=-2.72*stepLength*i.tint.a;
                // Keep directional relief on pale screening smoke and the
                // thinner outer curls. Only the last wisps lose definition.
                half relief=daylight*lerp(.32h,1.0h,smoothstep(.06h,.42h,i.tint.a));
                float3 slopeLight=_MainLightPosition.xyz*frequency*(6.3*relief);
                float through=1,light=0,lightDepth=0;
                [loop] for (int j=0;j<(int)_VolumeSteps;j++)
                {
                    half4 field=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,Billow(p)*frequency+phase,0);
                    float core=max(0,chord-z*z);
                    half eddy=field.r-.52h;
                    // It always keeps its dense middle.
                    float density=saturate(max(2*core-1,core*1.67+eddy*3.68-.39))*saturate(core*6);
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
                float3 world=i.planeWS-ray*(i.uv.z*(shift+litZ));
                // A shadow crossing one fold only occludes part of the
                // visible gas. Both samples stay in front of the scene.
                light*=lerp(1,.5*(SunAt(world)+SunAt(world-ray*(.6*i.uv.z*(reach-litZ)))),daylight);
                half beam=lerp(.91h,2.6h,relief)*light/max(.0001,alpha);
                // Backlit crowns scatter warm light along the thin outer folds.
                half forward=Pow4(saturate(.5+.5*dot(ray,_MainLightPosition.xyz)));
                half3 rim=sunlight*relief*beam*(1-alpha)*(.044+.35*forward);
                half3 lit=(i.tint.rgb*(ambient*.4h+sunlight*beam)+rim)*i.flash.a+i.tint.rgb*i.flash.rgb;
                half thick=alpha*i.detail*contact;
                return half4(lerp(shell.rgb,lit,thick/max(shell.a+thick,.00001)),shell.a+thick);
            }

            // Wien ratios for 650, 550 and 450 nm, white balanced at 6500 K.
            half3 Glow(float heat)
            {
                float kelvin=900+4200*heat*heat;
                float2 gb=exp2(float2(5806,14193)*(1.0/6500-rcp(kelvin)));
                return half3(1,gb)*(8*heat*heat);
            }
            half3 Blackbody(float heat) { return half3(.056,.042,.033)*SkyFill()*(1-heat)+Glow(heat); }

            // One moment of a simulated burst and the next on its way in. The dust
            // of both follows its own motion, so needles fly instead of dissolving.
            // The sheets hold how it is lit from the right, the left, above and the
            // front, so the same burst serves every hour and every bearing.
            half Around(float2 at,float2 next,float slice,float blend,float lod)
            {
                return lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,at,slice,lod).a,
                    SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,next,slice+1,lod).a,blend);
            }

            // How much of it ends within one texel of that size: the slope from here to a quarter of one to the right and up. Taken
            // from the neighbouring pixels it came in blocks of two by two, and the noise that bends the picture made a grid of them.
            half Ends(half here,float2 at,float2 next,float slice,float blend,float lod,float grow)
            {
                float2 off=float2(.25*exp2(lod)*_BurstLight_TexelSize.x,0);
                half2 there=half2(Around(at+off,next+off*grow,slice,blend,lod),Around(at+off.yx,next+off.yx*grow,slice,blend,lod));
                return saturate(6*length(there-here));
            }

            // The same over a sixteenth of the picture. Read straight from so small a copy its grid would show in the light, so
            // this is the cubic B-spline through it, in four reads.
            half Broad(float2 at,float slice)
            {
                float2 spot=16*at-.5,cell=floor(spot),right=spot-cell,left=1-right;
                float2 near=(4-6*right*right+3*right*right*right)/6,low=left*left*left/6+near;
                float4 reads=float4(cell-.5+near/low,cell+1.5+right*right*right/(6*(1-low)))/16;
                float lod=log2(_BurstLight_TexelSize.z)-4;
                return lerp(lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,reads.zw,slice,lod).a,
                    SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,reads.xw,slice,lod).a,low.x),
                    lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,reads.zy,slice,lod).a,
                    SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,reads.xy,slice,lod).a,low.x),low.y);
            }

            // The sheets hold no light from below. Light fades as the power of the depth it has gone through, and a cloud is as deep
            // up and down as from side to side: s. With u already gone through from above, s / (s + 2u) of that depth lies below:
            // all of it at the top, half in the middle, and always some, for no fold hangs quite free.
            half UnderLight(half3 light)
            {
                float side=-log2(max(light.r*light.g,.0001)),upper=-log2(max(light.b,.01));
                return exp2(-side*side/(side+2*upper+.001));
            }
            // The firelight on a fold (see Lit). A fold turned right at a fire gets what the ground would. The smoke on the way
            // from a fire among it keeps light off, so a column glows at its foot and is dark higher up. There is as much of
            // it as around this fold: a third of its picture deep, it hides what it hides from the eye. Soot swallows that light,
            // but pale smoke hands it on from drop to drop. Light that wanders like this fades by sqrt(3(1-w)(1-gw)) of the
            // depth, for the share w a grain sends on and g forwards of that: a sixth as fast in a white cloud (.98, .6).
            half4 CloudLight(Varying i,float depth,half4 bright,half thin,half around,half spill)
            {
                half4 shut=1-saturate(bright);
                half below=shut.r*shut.g*shut.b*shut.a;
                float lux=dot(i.lux,bright)+dot(i.rest.xy,half2(below,thin));
                [branch] if (i.fire.w>0)
                {
                    float3 way=i.fire.xyz+float3(0,0,depth);
                    float squared=max(dot(way,way),i.rest.w);
                    float past=exp2(3*log2(max(1-around,.02h))*length(way)/i.sheet.x*lerp(1,.16,spill));
                    way*=rsqrt(squared);
                    way*=abs(way);
                    // Among the flames it comes from everywhere.
                    float reach=dot(max(half4(way.x,-way.x,way.y,way.z),0),bright)+dot(max(half2(-way.y,-way.z),0),half2(below,thin))
                        +.25*saturate(1-dot(abs(way),1));
                    lux+=i.fire.w*reach*past/squared;
                }
                return Kindled(lux*i.rest.z,lux*(1-i.rest.z));
            }

            half4 Burst(Varying i)
            {
                float blend=-16-i.uv.w,slice=i.uv.z-1,width=i.sheet.x,lod=i.sheet.z,mip=lod+_Coarse;
                float2 at=i.uv.xy;
                bool groundSheet=IsPerspectiveProjection() && i.sheet.w>.5;
                float3 foot=i.planeWS;
                if (groundSheet)
                {
                    // Recover the common foot from the two tangents, including wind and mirroring.
                    float2 x=ddx(at), y=ddy(at), off=Foot-at;
                    float area=x.x*y.y-x.y*y.x;
                    foot+=(ddx(i.planeWS)*(off.x*y.y-off.y*y.x)+ddy(i.planeWS)*(off.y*x.x-off.x*x.y))
                        *sign(area)/max(1e-12,abs(area));
                }
                // Fold the dust finer than the simulation resolved it, the more the closer the lens. Old dust has no such folds.
                half close=saturate(.4-.42*lod)*i.sun.w;
                // The noise repeats like tiles, so it is cut on a slant that never lines up with itself, except where
                // a rope closes. That lies in four lengths one above the other and runs on from each into the next.
                const float3 along=float3(14,-21,1)/25.55,upward=float3(.09,.116,.989),inward=float3(-.825,-.548,.139);
                // The pictures cover more and more ground. The noise widens with them and never jumps from one to the next.
                float2 spot=Foot+(at-Foot)*lerp(1,i.sheet.y,blend);
                float2 grit=i.sheet.w<0 ? float2(at.x+.875*floor(4*at.y),.25*frac(4*at.y)) : spot;
                half4 noise=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,(along*grit.x+upward*grit.y)*7.3+inward*(.023*(slice+blend)),0)-.5h;
                half grain=noise.r;
                half2 slope=half2(dot(noise.gba,along),dot(noise.gba,upward));
                at+=slope*(.02h*close);
                float2 next=Foot+(at-Foot)*i.sheet.y;
                // How far things go between the two moments, as the first tells it and more and more as the second does.
                // Both move by the same amount, so their folds and edges meet.
                float2 gone=(lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstDrift,sampler_LinearClamp,at,slice,0).rg,
                    SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstDrift,sampler_LinearClamp,next,slice+1,0).ba,blend)-128.0/255)*Swing;
                at-=gone*blend;
                next+=gone*((1-blend)*i.sheet.y);
                half4 a=SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,at,slice,mip);
                half4 b=SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,next,slice+1,mip);
                half4 inner=SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstBody,sampler_LinearClamp,at,slice,max(0,mip-1));
                half4 outer=SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstBody,sampler_LinearClamp,next,slice+1,max(0,mip-1));
                half first=Inside(at,lod), second=Inside(next,lod);
                a.a*=first; inner.g*=first;
                b.a*=second; outer.g*=second;
                half cover=lerp(a.a,b.a,blend),fire=lerp(inner.g,outer.g,blend);
                if (cover+fire<.006h) return 0;
                half share=b.a*blend/max(cover,.004h);
                float depth=lerp(inner.a-.5,(outer.a-.5)/i.sheet.y,share)*2*width;
                // Lay the dust on the ground as this lens sees it. What stands in the cloud is seen through the
                // dust in front of it alone, which thins towards a wall or a roof and never ends on it in a line.
                // The upright sheet already meets its foot. The overhead correction is singular at the horizon.
                float lift=(i.uv.y-Foot.y)*width,fall=IsPerspectiveProjection() ? FilmFall : UNITY_MATRIX_V._m11/UNITY_MATRIX_V._m21;
                depth+=saturate(i.sheet.w)*lift*(fall-FilmFall);
                float between=1;
                float room=1e6; // from the picture's plane to what stands or lies behind it
                half fade=1;
                if (_VolumeSteps>0)
                {
                    room=SceneMetres(i)-i.eye;
                    float front=room-depth;
                    float soft=clamp(.04*width,.12,.6);
                    if (groundSheet)
                    {
                        // A ground cloud extends .3 widths towards us (FieldEffects.Play).
                        // A grazing ray crosses its base gradually, even over a sloping road.
                        float reach=.3*width;
                        float3 ray=SightRay(i);
                        float above=i.planeWS.y+ray.y*depth-foot.y;
                        float edge=max(soft,reach*abs(ray.y));
                        fade=smoothstep(-edge,edge,above+soft*grain);
                        between=smoothstep(-reach,reach,front);
                    }
                    else if (i.sheet.w>.5)
                    {
                        // The film already ends at level ground, so the ground itself hides nothing more. What stands
                        // up from it hides the dust behind it. Its depth here is the mean of the dust that shows, so
                        // this runs from none there to one on the ground. The film knows that depth to within a step
                        // of its 255, so dust that lies lower than one is never taken to be under the ground.
                        float seen=-log(max(1-cover,.02))*(1+3*smoothstep(.9h,1,cover)),low=lift*fall-depth;
                        float sunk=1-(low-front)/clamp(low,2*width/255,.5*width);
                        // Dust is thickest at the ground and thins out upwards by the same share every metre, so the
                        // dust in front of a thing grows as steadily towards its foot. For so much dust its mean lies
                        // this many of those steps above the ground (within 5% of the integral over Beer-Lambert).
                        // Smoke hangs as a ball, thickest in its middle, as the sight rule has it (SmokeCloud.Depth).
                        between=i.sheet.w<1.5 ? min(1,exp(log(2.72+seen*(.82+.062*seen))*(sunk-1))) :
                            smoothstep(0,1,lerp(.5*pow(1+.4*seen,-.6),1,sunk));
                    }
                    else fade=smoothstep(-.4*soft,soft,front);
                    if (min(between,fade)<.001) return 0;
                }
                // The light on this whole side of the cloud, an eighth of the picture at a time.
                float side=log2(_BurstLight_TexelSize.z)-3;
                half4 flank=lerp(SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,at,slice,side),
                    SAMPLE_TEXTURE2D_ARRAY_LOD(_BurstLight,sampler_LinearClamp,next,slice+1,side),blend);
                half4 lit=lerp(half4(a.rgb,inner.r),half4(b.rgb,outer.r),share);
                // Less dust in the same cloud hides less behind it and keeps less light off itself.
                // White smoke is so bright that only deep folds still show in it.
                half thick=i.tint.a,white=saturate(6*i.tint.g-3);
                half through=log2(max(1-cover,.02h)),ahead=max(through,between*through*(1+3*smoothstep(.9h,1,cover)));
                // What burns behind a thing gives no light past it either.
                half shown=(1-exp2(ahead)+.01h*between)/(cover+.01h);
                cover=1-exp2(thick*ahead);
                // Light from the front comes no less deep than the eye sees, so more dust than the film's takes none of it where the
                // cloud is closed. A smoke screen keeps its own look.
                half deep=.45h+.55h*thick;
                lit=pow(max(lit,.03h),half4(deep.xxx,i.sheet.w>1.5 ? deep : min(deep,lerp(deep,1,cover)))*(1+.25h*white));
                // Light bounces once in thin dust and many times in thick, which deepens the colour. Soot is
                // black however thin it is.
                half pale=lerp(inner.b,outer.b,share);
                pale+=(1-pale)*.75h*(1-cover)*(1-cover)*saturate(4*i.flash.g-.4h);
                // Ragged edges, tongues of flame, and folds that catch the sun on one side only.
                cover=saturate(cover+grain*close*3.6h*cover*(1-cover));
                // Up close a thick cloud would end as sharply as paper. Let it dissolve where the dust around it thins,
                // and only there, so that nothing shows through its middle. Light still meets all of its dust.
                half dust=cover;
                // From afar only the widest shows. Haze that hides a few hundredths ends too softly to need it, and a fight up
                // close lies under ten of those, so it is spared the 18 looks this takes (under 1/255 for 99% of the picture).
                half solid=i.sheet.w>1.5 ? close : close*smoothstep(.25h,.5h,thick);
                UNITY_BRANCH if (solid>0)
                {
                    // How much dust there is around this pixel, over a 32nd, a 64th and a 128th of the picture: whole steps, for
                    // between two of them every look costs two. Their shares make up for the widths that lie between.
                    float wide=log2(_BurstLight_TexelSize.z)-5;
                    half3 around=half3(Around(at,next,slice,blend,wide),Around(at,next,slice,blend,wide-1),Around(at,next,slice,blend,wide-2));
                    // Where the dust is whole it matters no more how much of it ends.
                    half3 most=max(cover,.05h);
                    UNITY_BRANCH if (cover<.99h)
                        most=max(most,half3(Ends(around.x,at,next,slice,blend,wide,i.sheet.y),Ends(around.y,at,next,slice,blend,wide-1,i.sheet.y),
                            Ends(around.z,at,next,slice,blend,wide-2,i.sheet.y)));
                    half3 rim=smoothstep(.3h,1.0h,around*(1+1.2h*grain*(1-around))/most);
                    cover*=lerp(1,dot(rim,half3(.244h,.333h,.423h)),saturate(2.5h*solid));
                }
                fire*=1+close*1.5h*grain;
                half ball=step(1.5h,i.detail);
                UNITY_BRANCH if (ball>0)
                {
                    // A ball of burning fuel, which says so with two on top of its heat. The film holds the glow that gets out
                    // through the soot, so bright cracks and dark folds are its own. Where little of it
                    // gets out the soot in front takes over: dull red, then black. It draws in air, so it cools at the rim.
                    fire*=.6h+.4h*smoothstep(.35h,1.0h,Around(at,next,slice,blend,max(lod+2,log2(.026*_BurstLight_TexelSize.z))));
                    fire*=pow(saturate(fire/.62h),.833h);
                }

                float3 world=i.planeWS+SightRay(i)*depth;
                // Squares of the sun's direction share it out between the four lights.
                // The rest comes from behind, through whatever is thin.
                half4 way=max(half4(i.sun.x,-i.sun.x,i.sun.y,i.sun.z),0);
                way*=way;
                // From below, where the sun is for smoke that is blown away from it, UnderLight has it. A smoke screen keeps its own look.
                half down=i.sheet.w>1.5 ? 0 : max(-i.sun.y,0)*max(-i.sun.y,0),low=UnderLight(lit.rgb);
                half behind=saturate(1-dot(way,1)-down),thin=.04h+.96h*(1-dust)*(1-dust);
                half4 bright=lit*lit;
                half direct=.2h*(dot(way,bright)+behind*thin+down*low*low)+
                    .8h*exp2(dot(way,2*log2(lit))+behind*log2(thin)+down*2*log2(low));
                direct*=max(.12h,1+close*cover*(2.6h*grain+2.4h*dot(slope,i.sun.xy)));
                // How much of the sun gets here. Light that has wandered through the cloud came from the same sun, so in
                // the shade of a house only the sky is left.
                half open=1;
                if (MainLightShadowsAvailable() && GetMainLightShadowParams().x>0)
                {
                    // A shadow on the ground must not draw a second, upright aircraft on the face of the cloud.
                    if (groundSheet)
                    {
                        float3 r=float3(.15*width,0,0);
                        float3 centre=foot+r.yxz;
                        open=SunAmong(centre+r,centre-r,centre+r.yzx,centre-r.yzx);
                    }
                    else
                    {
                        // The edge of a house's shadow runs through metres of dust, so a cloud takes the mean of what it meets
                        // along this line of sight. The film's own depth jumps from fold to fold, and in a small cloud beside
                        // a wall every jump would cut the shade out like paper, so the smaller it is the more it is read
                        // through its middle. Each place has its own fold, or they would show as four edges. All the dust we see is
                        // on this side of the ground or the wall. The furthest place, a quarter of a width behind the middle, is
                        // too, or the part of a small cloud whose middle lies in there would turn a flat grey.
                        float inside=depth*saturate(width/12);
                        if (i.sheet.w<1.5) inside=min(inside,room-.25*width);
                        float3 deep=SightRay(i)*(.12*width),middle=i.planeWS+SightRay(i)*inside;
                        float4 places=float4(-1.5,-.5,.5,1.5)+1.2*noise;
                        open=SunAmong(middle+places.x*deep,middle+places.y*deep,middle+places.z*deep,middle+places.w*deep);
                    }
                    open=lerp(open,1,GetMainLightShadowFade(groundSheet ? foot : world));
                    // A shadow falls only where the sun does.
                    if (i.flash.g+i.tint.g==0) fade*=open;
                }
                half3 sky=SkyFill();
                half there;
                half3 sunlight=Beam(there);
                // A smoke screen keeps its own look.
                if (i.sheet.w>1.5) sunlight=_MainLightColor.rgb/max(.95h,_MainLightColor.r)*saturate((_MainLightColor.r-.46h)*.55h);
                half turned=smoothstep(.22h,.62h,(dot(way.xyz,flank.rgb)+down*UnderLight(flank.rgb))/max(.05h,dot(way.xyz,1)+down));
                half overhead=.4h*bright.b+.1h*(bright.r+bright.g)+.4h*bright.a;
                // Dull red where the fire dies under soot, orange where it shines through dust, then
                // yellow and white where it is bare. A ball of fuel stays orange but for its
                // first instant. The steep curve keeps black skin between the seams.
                half heat=17*fire*fire*fire*(i.detail-2*ball);
                half3 glow=heat*lerp(lerp(half3(1.25h,.25h,.02h),half3(1.55h,.52h,.08h),saturate(heat)),half3(1.9h,1.24h,.58h),saturate(lerp(.3h,.06h,ball)*heat));
                // Burning gas glows and reflects next to nothing.
                half3 earth=lerp(i.flash.rgb,i.tint.rgb,pale)*(1-.85h*saturate(2*heat));
                // A fold turned straight at the sun hides half its own dust, so half the light is full sun,
                // as bright as the ground beside it. Thin dust sends less of the light to the eye.
                // Light also wanders from grain to grain and comes out on the shaded side. Pale dust hands on
                // much of it and soot next to none, so only the smoke of burning fuel has black folds.
                half spill=saturate(3.2h*earth.g-.4h),wander=spill*(.05h+.22h*sqrt(.25h*dot(bright,1)));
                half beam=1.95h*lerp(wander,1,lerp(smoothstep(0,.66h,direct),min(direct,1),close))*lerp(.6h,1,cover)*lerp(1,lerp(.42h,1.17h,turned),cover);
                // Light that has met one grain left the cloud where it came in. The rest, most of what a pale cloud gives back,
                // follows the sun on half the cloud around (docs/FORMULAS.md).
                half beside=i.flash.a;
                open=lerp(open,beside,1-1/((1+earth.g)*(1+earth.g)));
                // The sky gives a cloud's face what it gives a wall, a fold as much less as it is less open than that face. What its
                // neighbours take from it they give back in their own colour, again and again. Sunlit ground close by
                // warms this light. A smoke screen keeps its own.
                half openness=overhead/.386h;
                half3 shaded=i.sheet.w>1.5 ? sky*half3(.87h,1.02h,1.2h) : WallShade();
                half3 fill=lerp(shaded,sky*half3(1.1h,.97h,.84h),beside)*(.4h*openness*(1+1.6h*close*cover*grain))/(1+earth*(openness-1));
                half smoke=0;
                UNITY_BRANCH if (i.fire.w>0) smoke=lerp(Broad(at,slice),Broad(next,slice+1),blend);
                half4 flash=CloudLight(i,depth,bright,thin,smoke,spill);
                half3 shade=earth*((sunlight*(open*(beam+.15h*bright.a))+fill)*flash.a+flash.rgb);
                half alpha=cover*fade;
                return half4(shade*alpha+glow*(fade*shown*saturate(64*thick)),alpha);
            }

            // Sorted hot quads use the same soft intersections as a muzzle
            // flash. Zero disables the depth read on the distant path.
            half ContactFade(Varying i,half softness)
            {
                half fade=1;
                UNITY_BRANCH if (softness>.01h)
                {
                    float scene=SceneMetres(i);
                    fade=smoothstep(0.0,(float)softness,scene-i.eye);
                }
                return fade;
            }

            // Where there is nothing it adds nothing. A shader that throws its dots away instead is worked out in full on some chips
            // before they ask whether anything shows there: behind a wall, or where the small picture has been laid already.
            half4 Matter(Varying i)
            {
                if (i.tint.a==0) return 0;
                half4 seen=0;
                UNITY_BRANCH if (i.uv.z>0) seen=Smoke(i);
                else
                {
                    half cloud=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv.xy).r;
                    if (cloud==0) return 0;
                    // Fade the hot core where it meets a body or wall. Keep the
                    // depth test so the flash never bleeds through solid cover.
                    bool fire=i.uv.w<-1;
                    float softness=-i.uv.w-(fire ? 2 : 0);
                    seen.a=i.tint.a*cloud*ContactFade(i,softness);
                    float2 q=i.uv.xy*2-1;
                    // Keep sparks and hot flashes emissive as the air darkens.
                    half hot=smoothstep(.6,1,max(i.tint.r,max(i.tint.g,i.tint.b)));
                    seen.rgb=fire ? Blackbody(saturate(i.tint.r-.69*dot(q,q)+.32*(cloud-.8))) :
                        i.tint.rgb*lerp(SkyFill()*i.flash.a+i.flash.rgb,1,hot);
                }
                return seen;
            }

            // Colours leave here already weighted by their cover, so fire can shine through clear air.
            half4 Frag(Varying i):SV_Target
            {
                #if defined(_CLOUD_DEPTH)
                return half4(PlumeDepth(i)*(1-_Again),0,0,0);
                #elif defined(_CLOUD_SHADE)
                return half4(_Again>0 ? 1 : PlumeShade(i),1);
                #else
                // The small picture has no depth of its own to test against.
                UNITY_BRANCH if (_Coarse>0) if (SceneMetres(i)<i.eye-(i.uv.w<-8 ? i.sheet.x : max(i.uv.z,0))) return 0;
                half4 seen;
                UNITY_BRANCH if (i.uv.w<-8) seen=Burst(i);
                else
                {
                    seen=Matter(i);
                    seen.rgb*=seen.a;
                }
                seen.rgb=seen.rgb*i.air.a+i.air.rgb*seen.a;
                return seen*((1-_Again)*PastSight(i.eye));
                #endif
            }
            ENDHLSL
        }
    }
}
