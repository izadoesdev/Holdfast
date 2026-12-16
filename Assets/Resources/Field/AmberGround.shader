Shader "Siltline/Amber ground"
{
    Properties
    {
        _BaseMap ("Vale", 2D) = "white" {}
        _Grit ("River ripples", 2D) = "gray" {}
        _Pasture ("Pasture", 2D) = "gray" {}
        _Straw ("Straw", 2D) = "gray" {}
        _Loam ("Loam", 2D) = "gray" {}
        _Shingle ("Shingle", 2D) = "gray" {}
        _Cover ("Cover", 2D) = "gray" {}
        _Canopy ("Canopy and snow cover", 2D) = "black" {}
        [HideInInspector] _ClearedCrowns ("Cleared trees", 2D) = "black" {}
        [HideInInspector] _SnowRelief ("Snow pressure and stain", 2D) = "black" {}
        [HideInInspector] _SnowArea ("Patch origin and scale", Vector) = (0,0,0,0)
        [HideInInspector] _PowderWeight ("Loose snow relief", Float) = 1
        _FieldTime ("Wind clock", Float) = 0
        _Uplands ("Open terrain", Float) = 0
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

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            SAMPLER(sampler_Pasture);
            TEXTURE2D(_Pasture);
            TEXTURE2D(_Straw);
            TEXTURE2D(_Loam);
            TEXTURE2D(_Shingle);
            TEXTURE2D(_Cover);
            TEXTURE2D(_Canopy);
            TEXTURE2D(_ClearedCrowns);
            SAMPLER(sampler_Canopy);
            TEXTURE2D(_SnowRelief);
            SAMPLER(sampler_SnowRelief);
            TEXTURE2D(_FieldWeather);
            float4 _FieldWeatherUV;
            float4 _SnowArea;
            half _PowderWeight;
            float _FieldTime;
            float _Frostmill, _Uplands;

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 dirtFog : TEXCOORD2;
                half breeze : TEXCOORD3;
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

            // Decode the packed points before filtering. The low nibble is
            // signed relief, 9 mm per step, the high nibble absorbed stain.
            // The same four samples give both slopes of the local surface.
            float4 SnowBed(float2 p)
            {
                float2 uv=(floor(p)+.5)*_SnowArea.w;
                float2 s=float2(_SnowArea.w,0);
                float4 code=round(255*float4(
                    SAMPLE_TEXTURE2D_LOD(_SnowRelief,sampler_SnowRelief,uv,0).r,
                    SAMPLE_TEXTURE2D_LOD(_SnowRelief,sampler_SnowRelief,uv+s.xy,0).r,
                    SAMPLE_TEXTURE2D_LOD(_SnowRelief,sampler_SnowRelief,uv+s.yx,0).r,
                    SAMPLE_TEXTURE2D_LOD(_SnowRelief,sampler_SnowRelief,uv+s.xx,0).r));
                float4 stain=floor(code/16);
                float4 q=code-16*stain;
                float4 h=(16*step(11.5,q)-q)*.009;
                float2 t=frac(p);
                float2 f=lerp(t,t*t*(3-2*t),.42);
                float4 weights=float4(1-f.x,f.x,1-f.x,f.x)*float4(1-f.y,1-f.y,f.y,f.y);
                float2 slope=float2(lerp(h.y-h.x,h.w-h.z,f.y),lerp(h.z-h.x,h.w-h.y,f.x));
                return float4(dot(h,weights),dot(stain,weights)/15,slope*_SnowArea.z*(.58+2.52*t*(1-t)));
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

            // A drop dimples only the water surface. Decay the ring before
            // it reaches the edge of its cell or becomes smaller than a pixel.
            float2 Dimple(float2 xy)
            {
                float2 p=xy*1.7;
                float seed=frac(dot(floor(p),float2(.754878,.56984)));
                float age=frac(_FieldTime*(1.63+.52*seed)+seed*17);
                float2 d=frac(p)-.5-.36*(frac(seed*float2(41,53))-.5);
                float r=length(d);
                float wave=(r-.28*age)*21;
                return d/max(r,.001)*wave*saturate(1-abs(wave))*(1-age);
            }

            Varyings Vert(float3 position : POSITION, half3 normal : NORMAL, half4 mask : COLOR)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                // Same two waves as Landscape.Gust. Highlights travel across
                // the standing crop even beyond the mesh draw distance.
                float2 p=o.world.xz;
                o.breeze=.38*sin(_FieldTime*1.36-dot(p,float2(.23,.09)))
                        +.2*sin(_FieldTime*3.1-dot(p,float2(.47,-.38)));
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.dirtFog = half4(mask.r, ComputeFogFactor(o.clip.z),mask.ba);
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
                half3 n = normalize(i.normal);
                half wet = 0, pool = 0;
                half dug = smoothstep(.045,.46,i.dirtFog.x);
                half4 ground = 0;
                half4 coverShade=0;
                if (_Frostmill>0 || canopyWeight>0)
                    coverShade=SAMPLE_TEXTURE2D(_Canopy,sampler_Canopy,uv);
                if (_Frostmill==0)
                    ground = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv);
                if (_Frostmill==0 && distant < 1)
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
                    half3 straw = SAMPLE_TEXTURE2D(_Straw,sampler_Pasture,local/float2(1.94,2.35)).rgb;
                    // Roads and yards break the loam scan's tread marks into
                    // sharp-edged patches; drilled fields keep them on the row axis.
                    half mix = smoothstep(.4,.6,clods)*(1-saturate(cover.b*6));
                    half3 loam = Untiled(TEXTURE2D_ARGS(_Loam,sampler_Pasture),local/2.17,mix);
                    half3 gravel = SAMPLE_TEXTURE2D(_Shingle,sampler_Pasture,xy/3.13).rgb;
                    // A second, oblique octave breaks the repeat in large areas of pasture.
                    half blades = SAMPLE_TEXTURE2D(_Pasture,sampler_Pasture,
                        float2(.14*xy.x+.081*xy.y,.14*xy.y-.081*xy.x)).g;
                    // Break up soft map boundaries with the actual blades and
                    // stone edges, keeping fully covered texels unchanged.
                    half soil = saturate(ground.a + ground.a*(1-ground.a)*(loam.r-grass.g)*2.4h);
                    half stones = saturate(cover.g + cover.g*(1-cover.g)*(gravel.r-.24h)*3);
                    half3 detail = lerp(grass,straw,cover.r) * (.81h+.76h*blades);
                    detail = lerp(detail,loam,soil);
                    detail = lerp(detail,gravel,stones);
                    albedo = ground.rgb * (4.12h + .73h*furrow)*detail;
                    albedo *= 1+i.breeze*(1-soil)*(1-stones)*(.045h+.23h*cover.b);
                    dug = smoothstep(.045,.46,i.dirtFog.x*(.84h+.64h*loam.g));
                    albedo = lerp(albedo,half3(.36,.235,.157)*loam,dug);
                    if (reliefWeight>0)
                    {
                        float relief = lerp(detail.g,loam.g,dug)*lerp(.036,.054,stones)
                                     + furrow*.012 + ground.g*.085 - soil*.023;
                        n=ReliefNormal(n,xy,relief,reliefWeight);
                        // Capillary fringe at the river plane. Grit breaks up
                        // the waterline; raised stones dry before the silt.
                        half exposed=lerp(soil,1,stones);
                        float height=i.world.y+.19*(loam.g-.25)+stones*.24*(gravel.r-.19);
                        wet=reliefWeight*exposed*(1-smoothstep(.035,.48,height));
                        albedo*=lerp(half3(1,1,1),half3(.56,.63,.71),wet);
                    }
                    if (any(_FieldWeatherUV.xy!=0))
                    {
                        float2 wind=_FieldWeatherUV.xy;
                        float2 at=float2(dot(xy,wind)+_FieldWeatherUV.z,dot(xy,float2(-wind.y,wind.x)));
                        half3 weather=SAMPLE_TEXTURE2D_LOD(_FieldWeather,sampler_LinearRepeat,at,0).rgb;
                        half earth=max(dug,lerp(soil,1,stones));
                        half damp=weather.g*lerp(.34h,1,earth);
                        albedo*=1-half3(.38,.32,.26)*damp*(1-wet);
                        wet=max(wet,damp*reliefWeight);
                        if (weather.b>0 && reliefWeight>0)
                        {
                            // Water retreats into the same ruts and hollows as
                            // it dries. Use the terrain grade before fine relief.
                            half slope=dot(i.normal.xz,i.normal.xz);
                            half retention=1-smoothstep(.001,.016,slope);
                            half bed=.66*clods+.52*ground.g+.84*(loam.g-.25)+.13*stones+.1*furrow;
                            half level=.36*weather.b;
                            pool=earth*retention*reliefWeight*saturate(4*weather.b)
                                *(1-smoothstep(level-.046,level+.046,bed));
                            if (pool>0)
                            {
                                float2 tilt=0;
                                half drops=weather.r*(1-smoothstep(12,39,unity_OrthoParams.y));
                                if (drops>0) tilt=Dimple(xy)*(.37*drops);
                                n=normalize(lerp(n,float3(tilt.x,1,tilt.y),.94*pool));
                            }
                        }
                    }
                }
                if (_Frostmill==0 && distant>0)
                {
                    albedo = lerp(albedo,lerp(ground.rgb,half3(.09,.059,.039),dug),distant);
                }
                if (_Frostmill>0)
                {
                    // Packed snow on streets, deeper drifts on unbroken land.
                    // Keep contact shade and fresh cuts readable on snow.
                    half grain=SAMPLE_TEXTURE2D(_Shingle,sampler_Pasture,xy/3.7).g;
                    float2 wind=float2(dot(xy,float2(.94,.34)),dot(xy,float2(-.34,.94)));
                    half drift=SAMPLE_TEXTURE2D(_Loam,sampler_Pasture,wind/float2(23,9)).r;
                    half road=max(coverShade.a,i.dirtFog.z);
                    half width=road+(grain-.24)*.24+(drift-.24)*.16;
                    half lane=smoothstep(.22,.79,width);
                    half nearStreet=1-smoothstep(43,95,unity_OrthoParams.y);
                    half rut=smoothstep(.68,.97,width)*nearStreet;
                    const float lip=.21;
                    half berm=(1-smoothstep(.04,lip,abs(width-lip)))*nearStreet;
                    half shelf=smoothstep(.015,.44,i.world.y+(drift-.24)*.45);
                    half depth=coverShade.g;
                    half3 snow=lerp(half3(.405,.516,.668),half3(.81,.858,.91),depth)
                              *(.76+.48*drift+.29*grain);
                    half3 slush=half3(.231,.222,.217)*(.56+1.56*grain+.44*drift);
                    slush*=1.12-.54*rut;
                    snow*=1+.14*berm;
                    half worn=smoothstep(.14,.88,i.dirtFog.w+(grain-.24)*.6);
                    half outcrop=smoothstep(.14,.91,coverShade.b+(grain-.24)*.54);
                    snow=lerp(snow,half3(.21,.197,.184)*(.64+1.45*grain),outcrop*.84);
                    snow=lerp(snow,slush,worn*.67);
                    // Thin ice at water level and exposed earth only in excavations.
                    half3 shore=half3(.22,.29,.34)*(.75+grain);
                    albedo=lerp(lerp(shore,lerp(snow,slush,lane),shelf),half3(.09,.06,.045)*(.72+grain),dug);
                    wet=(1-shelf)*nearStreet;
                    if (reliefWeight>0)
                    {
                        // Wind ridges survive in undisturbed snow. Wheel
                        // grooves cut into the crown and push up a low berm.
                        float loose=(1-worn)*(1-lane)*(1-outcrop);
                        float crust=loose*(drift*.087+depth*.072)+grain*.023;
                        float relief=crust+berm*.056-rut*.033-lane*.041;
                        // Keep the ploughed lip at full strength. Use the road
                        // mask before grain breaks up its edge, so bright grains
                        // out in the open cannot bring the steep normals back.
                        half powder=loose*(1-saturate(road/lip));
                        half weight=reliefWeight*shelf*(1-dug)*lerp(1,_PowderWeight,powder);
                        n=ReliefNormal(n,xy,relief,weight);
                        wet=max(wet,.24*lane*rut*shelf*(1-dug));
                    }
                    if (_SnowArea.z>0 && distant<1)
                    {
                        float2 p=(xy-_SnowArea.xy)*_SnowArea.z-.5;
                        float4 bed=SnowBed(p);
                        // Shift the bottom of the print behind its nearer lip
                        // when looking across the ground. The 1 m terrain mesh
                        // stays in contact with feet and structure foundations.
                        if (unity_OrthoParams.y<32 && abs(bed.x)>.0001)
                        {
                            float3 eye=GetWorldSpaceNormalizeViewDir(i.world);
                            float2 ray=eye.xz/max(.5,eye.y);
                            float shift=(1-smoothstep(12,32,unity_OrthoParams.y))*_SnowArea.z;
                            bed=lerp(bed,SnowBed(p+ray*bed.x*shift*.75),.65);
                        }
                        half layer=shelf*(1-dug)*(1-distant);
                        half pressed=saturate(-bed.x/.099)*layer;
                        half bank=saturate(bed.x/.036)*layer;
                        half groove=1-smoothstep(18,68,unity_OrthoParams.y);
                        n=normalize(n-float3(bed.z,0,bed.w)*layer*groove);
                        albedo*=1+bank*.31-pressed*half3(.59,.49,.40);
                        wet=max(wet,pressed*.32);
                        // A dilute, pink fringe spreads farther than the dark
                        // centre. Individual crystals break up the wet edge.
                        half stain=saturate(bed.y*(1+(1-bed.y)*(grain-.24)*1.7));
                        half soaked=smoothstep(.13,.86,stain);
                        half3 dye=lerp(half3(.59,.084,.10),half3(.175,.004,.009),soaked);
                        albedo=lerp(albedo,dye*(.80+.85*grain),layer*saturate(stain*2.1));
                        wet=max(wet,layer*soaked*.54);
                    }
                }
                // The steep side of a fold stays legible at command-map scale.
                // Trace four-metre contours from the same surface used for sight,
                // fading them in only when individual landforms get hard to see.
                if (_Uplands>0)
                {
                    float height=i.world.y;
                    half high=smoothstep(2,18,height);
                    half relief=clamp(dot(i.normal.xz,normalize(_MainLightPosition.xz)),-.53,.53);
                    half3 valley=_Frostmill>0 ? half3(.67,.79,.9) : half3(.79,.91,.78);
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
                sun.color *= SampleMainLightCookie(i.world);
                half diffuse = saturate(dot(sun.direction, n)) * sun.shadowAttenuation;
                // Past real-time shadow range, sample the lower and upper
                // crowns up-sun. Limit the reach on slopes facing away from
                // a low sun, where the light is already grazing the ground.
                half canopy=0;
                if (canopyWeight>0)
                {
                    canopy=CrownShade(coverShade.r,xy)*canopyWeight;
                    float2 stepXZ=3.55*sun.direction.xz/max(.62,dot(i.normal,sun.direction));
                    float2 shift=stepXZ/_Vale.z;
                    half low=SAMPLE_TEXTURE2D_BIAS(_Canopy,sampler_Canopy,uv+shift,1.1).r;
                    half high=SAMPLE_TEXTURE2D_BIAS(_Canopy,sampler_Canopy,uv+shift*2,1.65).r;
                    half shade=.28h*canopy+canopyWeight*(.38h*CrownShade(low,xy+stepXZ)
                                                       +.59h*CrownShade(high,xy+stepXZ*2));
                    diffuse*=1-min(.77h,shade);
                }
                half3 indirect = SkyFill()*half3(.31,.389,.493)
                               *(.56h+.44h*saturate(i.normal.y)-.23h*canopy);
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
