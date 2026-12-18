Shader "Siltline/Amber ground"
{
    Properties
    {
        _BaseMap ("Red Salt", 2D) = "white" {}
        _Grit ("Grit", 2D) = "gray" {}
        _Pasture ("Pasture", 2D) = "gray" {}
        _Straw ("Straw", 2D) = "gray" {}
        _Loam ("Loam", 2D) = "gray" {}
        _Shingle ("Shingle", 2D) = "gray" {}
        _Cover ("Cover", 2D) = "gray" {}
        _Canopy ("Canopy", 2D) = "black" {}
        [HideInInspector] _ClearedCrowns ("Cleared trees", 2D) = "black" {}
        _FieldTime ("Wind clock", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Loam"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Territory.hlsl"
            #include "Sight.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            SAMPLER(sampler_Pasture);
            TEXTURE2D(_Pasture);
            TEXTURE2D(_Loam);
            TEXTURE2D(_Shingle);
            TEXTURE2D(_Cover);
            TEXTURE2D(_Canopy);
            TEXTURE2D(_ClearedCrowns);
            SAMPLER(sampler_Canopy);
            float _FieldTime;
            half4 _CutBlend;
            float4 _RainRetention;

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half2 dirtFog : TEXCOORD2;
            };

            // Smooth value noise, about one feature per `p` unit.
            half Slow(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                float4 h=frac(sin(float4(dot(i,float2(127.1,311.7)),dot(i+float2(1,0),float2(127.1,311.7)),
                                         dot(i+float2(0,1),float2(127.1,311.7)),dot(i+1,float2(127.1,311.7))))*43758.55);
                return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
            }

            // A scan tile read twice, the second time turned 37 degrees and
            // scaled, mixed by slow noise. The contrast is restored around the
            // tile's mean so blended patches don't go soft. No repeat and no
            // feature of the scan (tyre lines in the loam) lines up across a field.
            half3 Untiled(TEXTURE2D_PARAM(tile,smp), float2 uv, half mix)
            {
                half3 a=SAMPLE_TEXTURE2D(tile,smp,uv).rgb;
                half3 b=SAMPLE_TEXTURE2D(tile,smp,float2(uv.x*.799-uv.y*.602,uv.x*.602+uv.y*.799)*.83+.37).rgb;
                half3 mean=SAMPLE_TEXTURE2D_LOD(tile,smp,float2(.5,.5),10).rgb;
                return max(0,mean+(lerp(a,b,mix)-mean)*rsqrt(mix*mix+(1-mix)*(1-mix)));
            }

            // Convert the filtered height change per pixel into a world-space
            // slope. Soften steep texel boundaries without moving the surface.
            half3 ReliefNormal(half3 n, float2 xy, float relief, half weight)
            {
                float2 dx=ddx(xy), dz=ddy(xy);
                float det=dx.x*dz.y-dx.y*dz.x;
                float2 slope=(ddx(relief)*dz.yx-ddy(relief)*dx.yx)*float2(1,-1)
                            *sign(det)/max(abs(det),1e-8);
                return normalize(n-float3(slope.x,0,slope.y)*weight*rsqrt(1+dot(slope,slope)*5));
            }

            half CrownShade(half density, float2 root)
            {
                half cut=SAMPLE_TEXTURE2D(_ClearedCrowns,sampler_LinearClamp,root/_Vale.xy).r;
                return saturate(density*1.56h)*(1-cut);
            }

            Varyings Vert(float3 position : POSITION, half3 normal : NORMAL, half4 mask : COLOR)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                // Refined edges carry the original triangle's interpolated normal.
                o.normal = TransformObjectToWorldNormal(normal,false);
                o.dirtFog = half2(mask.r, ComputeFogFactor(o.clip.z));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 xy = i.world.xz;
                float2 uv = saturate((xy-.5*_Vale.xy)/_Vale.z+.5);
                half distant = smoothstep(72,104,unity_OrthoParams.y);
                half reliefWeight = 1-smoothstep(17,82,unity_OrthoParams.y);
                half canopyWeight = smoothstep(58,90,unity_OrthoParams.y);
                half3 albedo = 0;
                half3 grade = normalize(i.normal);
                half3 n = grade;
                half pool = 0;
                half dug = smoothstep(_CutBlend.x,_CutBlend.y,i.dirtFog.x);
                half4 ground = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
                half3 weather = SurfaceWeather(xy);
                half earth = max(dug,ground.a);
                if (distant < 1)
                {
                    // Cover is linear data. Keep row phase in float even on mobile GPUs.
                    float4 cover = SAMPLE_TEXTURE2D(_Cover,sampler_BaseMap,uv);
                    float bearing = round(cover.a*255)*.25;
                    float angle = radians(floor(bearing)-32);
                    float2 axis = float2(cos(angle),sin(angle));
                    float2 local = float2(dot(xy,axis),dot(xy,axis.yx*float2(-1,1)));
                    float phase = local.x * 3.25-frac(bearing);
                    float footprint = fwidth(phase);
                    half resolved = 1-smoothstep(.22,.52,footprint);
                    // Let the drill wander a few centimetres. Change depth at
                    // the zero crossing so neighbouring rows meet without a step.
                    half clods = Slow(xy/3.1);
                    phase += (clods-.5)*.18;
                    half row = frac(sin(floor(phase+.25)*127.1)*43758.55);
                    half depth = (.74h+.52h*row)*saturate(10*abs(clods-row)-.1h);
                    // A steeper ridge face. Fade it and the row-to-row depth first.
                    float face, ridge;
                    sincos(phase*TWO_PI,face,ridge);
                    half fineRows = 1-smoothstep(.12,.25,footprint);
                    half profile = ridge*(1+.42*face*fineRows);
                    half furrow = profile*lerp(.88h,depth,fineRows)*resolved*cover.b;
                    // Each tile has a mean reflectance of ~0.25 after sRGB decoding.
                    half3 grass = SAMPLE_TEXTURE2D(_Pasture,sampler_Pasture,xy/2.51).rgb;
                    // Closing in, the sward gains contrast around its mean, so
                    // blades, clover and bare spots read instead of a smooth green.
                    half close = 1-smoothstep(16,46,unity_OrthoParams.y);
                    half3 sward = SAMPLE_TEXTURE2D_LOD(_Pasture,sampler_Pasture,float2(.5,.5),10).rgb;
                    grass = max(0,sward+(grass-sward)*(1+.75h*close));
                    // Roads and yards break the loam scan's tread marks into
                    // sharp-edged patches; drilled fields keep them on the row axis.
                    half mix = smoothstep(.4,.6,clods)*(1-saturate(cover.b*6));
                    half3 loam = Untiled(TEXTURE2D_ARGS(_Loam,sampler_Pasture),local/2.17,mix);
                    half3 gravel = SAMPLE_TEXTURE2D(_Shingle,sampler_Pasture,xy/3.13).rgb;
                    // Break up soft map boundaries with the actual blades and
                    // stone edges, keeping fully covered texels unchanged.
                    half soil = saturate(ground.a + ground.a*(1-ground.a)*(loam.r-grass.g)*2.4h);
                    half stones = saturate(cover.g + cover.g*(1-cover.g)*(gravel.r-.24h)*3);
                    half3 detail = (.16h + .25h*loam.g + .12h*clods)*half3(1,.97,.92);
                    detail = lerp(detail,loam,soil);
                    detail = lerp(detail,gravel,stones);
                    albedo = ground.rgb * (4.12h + .73h*furrow)*detail;
                    // The grain breaks up only the close edge. The distant blend
                    // must reach the same brush mask when the scans drop out.
                    half cut = smoothstep(_CutBlend.x,_CutBlend.y,i.dirtFog.x*(.84h+.64h*loam.g));
                    albedo = lerp(albedo,half3(.36,.235,.157)*loam,cut);
                    earth=lerp(max(cut,lerp(soil,1,stones)),earth,distant);
                    if (reliefWeight>0)
                    {
                        // Digging removes the old furrows, paving and ruts with the turf.
                        float relief = detail.g*lerp(.036,.054,stones)
                                     + furrow*.012 + ground.g*.085 - soil*.023;
                        n=ReliefNormal(n,xy,lerp(relief,loam.g*.036,cut),reliefWeight);
                        if (weather.b>0)
                        {
                            // Water retreats into the same ruts and hollows as
                            // it dries. Use the terrain grade before fine relief.
                            half slope=dot(grade.xz,grade.xz);
                            half retention=1-smoothstep(_RainRetention.x,_RainRetention.y,slope);
                            // Only the water level moves. Tyres sample the same
                            // stationary hollows before the fine grain is added.
                            half bed=SAMPLE_TEXTURE2D_LOD(_FieldWeather,sampler_LinearRepeat,xy*_RainRetention.w,0).a;
                            bed+=.84*(loam.g-.25)+(1-cut)*(.52*(ground.g-.25)+.13*stones+.1*furrow);
                            half level=_RainRetention.z*weather.b;
                            pool=earth*retention*reliefWeight*saturate(4*weather.b)
                                *(1-smoothstep(level-.046,level+.046,bed));
                            if (pool>0)
                            {
                                float2 tilt=RainTilt(xy,_FieldTime,weather.r);
                                n=normalize(lerp(n,float3(tilt.x,1,tilt.y),.94*pool));
                            }
                        }
                    }
                }
                if (distant>0)
                    albedo = lerp(albedo,lerp(ground.rgb,half3(.09,.059,.039),dug),distant);
                // Surface water loses its reflections at distance, but the soil stays damp.
                half damp=weather.g*lerp(.34h,1,earth);
                albedo*=1-half3(.38,.32,.26)*damp;
                half wet=damp*reliefWeight;
                // The steep side of a fold stays legible at command-map scale.
                // Trace four-metre contours from the same surface used for sight,
                // fading them in only when individual landforms get hard to see.
                {
                    float height=i.world.y;
                    half high=smoothstep(2,18,height);
                    half relief=clamp(dot(grade.xz,normalize(_MainLightPosition.xz)),-.53,.53);
                    half3 valley=half3(.99,.95,.89);
                    albedo*=lerp(valley,half3(1.14,1.11,1.04),high)*(1+.49*relief);
                    if (unity_OrthoParams.y>92)
                    {
                        float stepSize=max(fwidth(height),.001);
                        float delta=abs(frac(height*.25+.5)-.5)*4;
                        half contour=1-smoothstep(.12,.9,delta/stepSize);
                        contour*=smoothstep(.025,.135,stepSize)*smoothstep(92,216,unity_OrthoParams.y);
                        albedo*=1-.27*contour;
                    }
                }
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                sun.shadowAttenuation = lerp(sun.shadowAttenuation,1,GetMainLightShadowFade(i.world));
                sun.color *= SampleMainLightCookie(i.world);
                half diffuse = saturate(dot(sun.direction, n)) * sun.shadowAttenuation;
                // Past real-time shadow range, sample the lower and upper
                // crowns up-sun. Limit the reach on slopes facing away from
                // a low sun, where the light is already grazing the ground.
                half canopy=0;
                if (canopyWeight>0)
                {
                    half density=SAMPLE_TEXTURE2D(_Canopy,sampler_Canopy,uv).r;
                    canopy=CrownShade(density,xy)*canopyWeight;
                    float2 stepXZ=3.55*sun.direction.xz/max(.62,dot(grade,sun.direction));
                    float2 shift=stepXZ/_Vale.z;
                    half low=SAMPLE_TEXTURE2D_BIAS(_Canopy,sampler_Canopy,uv+shift,1.1).r;
                    half high=SAMPLE_TEXTURE2D_BIAS(_Canopy,sampler_Canopy,uv+shift*2,1.65).r;
                    half shade=.28h*canopy+canopyWeight*(.38h*CrownShade(low,xy+stepXZ)
                                                       +.59h*CrownShade(high,xy+stepXZ*2));
                    diffuse*=1-min(.77h,shade);
                }
                half3 indirect = SkyFill()*half3(.31,.389,.493)
                               *(.56h+.44h*saturate(grade.y)-.23h*canopy);
                half3 color = albedo * (indirect + sun.color * diffuse * .59 + LampLight(i.world)+FlashLight(i.world,n));
                if (wet>0)
                {
                    half3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                    half3 h = SafeNormalize(sun.direction + eye);
                    half grazing=1-saturate(dot(n,eye));
                    color+=wet*SkyFill()*half3(.065,.112,.17)*grazing*grazing;
                    color += wet * sun.color * diffuse * .14h * pow(saturate(dot(n,h)),24);
                    if (pool>0)
                    {
                        float3 ray=reflect(-eye,n);
                        half3 sky=lerp(half3(.64,.72,.78),half3(.18,.32,.51),saturate(ray.y));
                        sky+=SkyCloud(i.world,ray)*half3(.31,.29,.25);
                        color=lerp(color,sky*SkyFill(),pool*(.095h+.54h*Pow4(grazing)));
                    }
                }
                color=GroundShade(color,xy);
                if (_TerritoryWeight>0)
                {
                    half4 wash=Territory(xy/_Vale.xy);
                    if (all(xy>=0) && all(xy<=_Vale.xy))
                        color=lerp(color,wash.rgb,wash.a*_TerritoryWeight);
                }
                return half4(ValleyMist(MixFog(color,i.dirtFog.y),i.world),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
