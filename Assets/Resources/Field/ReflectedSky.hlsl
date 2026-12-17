#ifndef SILTLINE_REFLECTED_SKY
#define SILTLINE_REFLECTED_SKY

float4 _SiltlineGlassDrift;
half4 _FieldSky; // linear fill offset and sunset-to-night blend
half3 SkyFill() { return 1+_FieldSky.rgb; }
// FieldEffects publishes the strongest visible pulses in descending
// order. Squared range shrinks as each pulse cools. A zero normal is
// used for scattering in smoke, which has no single facing surface.
float4 _FieldFlashes[3];
half3 FlashLight(float3 world,half3 normal)
{
    if (_FieldFlashes[0].w<=0) return 0;
    half light=0;
    [unroll] for (int j=0;j<3;j++)
    {
        float3 delta=_FieldFlashes[j].xyz-world;
        float d2=dot(delta,delta)+.12;
        float energy=_FieldFlashes[j].w;
        half falloff=saturate((energy-d2)/(energy+3*d2));
        half facing=saturate(dot(normal,delta)*rsqrt(d2));
        light+=falloff*falloff*(.6h+4.5h*facing);
    }
    // The nearest plaster and sand blanch first, leaving amber spill farther out.
    return min(light,5.0h)*lerp(half3(1,.43,.1),half3(1,.75,.42),saturate(light*.24h));
}
TEXTURE2D(_LampSpill);
float4 _Vale; // playable width, height, ground atlas span and border in metres

// Red stores the footprint of warm light and green the ground height in
// quarter metres, biased by eight metres. Keep the moonlit roof above it.
half3 LampLight(float3 world)
{
    if (_FieldSky.w<=0 || _Vale.x<=0) return 0;
    half2 spill=SAMPLE_TEXTURE2D(_LampSpill,sampler_LinearClamp,world.xz/_Vale.xy).rg;
    half height=abs(world.y-(spill.g*63.75-8));
    half glow=spill.r*smoothstep(.18,.88,_FieldSky.w)*(1-smoothstep(1.4,3.9,height));
    return half3(1.7,.635,.135)*glow;
}

// Keep markings readable on the field. Fade transparent contact shadows,
// brake lamps and dust as their vehicle crosses the outer road.
half BorderVisibility(float2 at)
{
    float2 side=abs(at-.5*_Vale.xy)-.5*_Vale.xy;
    return _Vale.w>0 ? 1-smoothstep(0,max(1,_Vale.w),max(side.x,side.y)) : 1;
}

TEXTURE2D(_FieldWeather);
float4 _FieldWeatherUV;

// Sample before branching on puddle coverage so the pixel footprint
// spans continuous world coordinates even at a pool's edge.
half3 SurfaceWeather(float2 xy)
{
    float2 wind=_FieldWeatherUV.xy;
    if (all(wind==0)) return 0;
    float2 at=float2(dot(xy,wind)+_FieldWeatherUV.z,dot(xy,float2(-wind.y,wind.x)));
    half3 weather=SAMPLE_TEXTURE2D_LOD(_FieldWeather,sampler_LinearRepeat,at,0).rgb;
    // A crest is about 28 mm wide. Filter out unresolved drops on oblique
    // surfaces without fading the soil moisture or accumulated water.
    float pixel=max(length(ddx(xy)),length(ddy(xy)));
    weather.r*=(1-smoothstep(.012,.034,pixel))*(1-smoothstep(12,39,unity_OrthoParams.y));
    return weather;
}

// Each impact stays in world space for its full life, on the field clock.
float2 RainTilt(float2 xy,float seconds,half rain)
{
    if (rain<=0) return 0;
    float2 p=xy*1.7;
    float seed=frac(dot(floor(p),float2(.754878,.56984)));
    float age=frac(seconds*(1.63+.52*seed)+seed*17);
    float2 d=frac(p)-.5-.36*(frac(seed*float2(41,53))-.5);
    float r=length(d);
    float wave=(r-.28*age)*21;
    float strength=.37*rain*smoothstep(0,.1,age)*(1-age);
    return d/max(r,.001)*wave*saturate(1-abs(wave))*strength;
}

half3 ValleyMist(half3 colour, float3 world)
{
    float border=_Vale.w;
    if (border<=0) return colour;
    float2 side=abs(world.xz-.5*_Vale.xy)-.5*_Vale.xy;
    float rim=max(side.x,side.y);
    half3 sky=unity_FogColor.rgb;
    if (rim>=2*border) return sky;

    // Both layers drift together on the field clock.
    float2 p=(world.xz-_SiltlineGlassDrift.xy*.32)/border;
    float swell=sin(1.7*p.x-1.26*p.y)+.65*sin(3.8*p.y+2.1*p.x)+.3*cos(6.7*p.x-4.1*p.y);

    // Use the wet ground left by the passing front. The red channel is
    // for individual drop impacts and disappears as the lens pulls back.
    half damp=SurfaceWeather(world.xz).g;
    // The sun rises in +X. Only overcast has a positive red sky offset.
    half overcast=saturate(_FieldSky.r*3.5);
    half humidity=max(damp,overcast);
    half highSun=smoothstep(.27,.7,_MainLightPosition.y);
    half morning=(1-highSun)*smoothstep(0,.6,_MainLightPosition.x);
    half density=lerp(.006,.002,highSun)+.013*morning+.005*humidity;

    // Trace back from the visible surface to the top of the shallow bank.
    // Sample its finer streaks halfway up that ray so they cross the land
    // in front of a slope and part around roofs and treetops.
    float3 ray=GetViewForwardDir();
    float column=max(0,5.5+1.5*highSun+damp+swell-world.y);
    float path=column/max(.55,-ray.y);
    float2 mid=p-.5*path*ray.xz/border;
    half streak=sin(7.3*mid.x-14*mid.y+1.8*swell);
    half bank=path*smoothstep(0,1.8,column)*(.74+.1*swell+.14*streak);

    // Start separating distant ridges just before the lens's linear fog.
    // Ease off at close zoom where the whole view spans only a few metres.
    // The caller already applied URP fog, so leave fully fogged pixels alone.
    float eyeDepth=-TransformWorldToView(world).z-_ProjectionParams.y;
    float visibility=eyeDepth*unity_FogParams.z+unity_FogParams.w;
    half farAir=smoothstep(-.28,.12,1-visibility)*smoothstep(0,14,unity_OrthoParams.y);
    half opticalDepth=density*bank*lerp(.3,1,farAir)+farAir*(.01+.02*humidity+.016*morning);
    half mist=(1-exp2(-opticalDepth))*saturate(visibility)*(1-_FieldSky.w);
    mist*=1-.8*smoothstep(22,92,unity_OrthoParams.y);

    // Looking into the low sun lights drifting droplets from behind.
    half forward=Pow4(saturate(.5+.5*dot(ray,_MainLightPosition.xyz)));
    half3 air=lerp(SkyFill()*half3(.31,.38,.46),sky,.48h);
    air+=_MainLightColor.rgb*(.095*forward*(1-.8*humidity));
    colour=lerp(colour,air,mist);

    // Let the outer haze disappear into the camera's clear colour.
    if (rim<=-border) return colour;
    float wide=smoothstep(30,360,unity_OrthoParams.y);
    float roundness=border*lerp(.32,.8,wide);
    float distanceToEdge=min(rim,-roundness)+length(max(side+roundness,0));
    float reach=lerp(.27,.65,wide)+.16*swell;
    half fade=smoothstep(-reach*border,border,distanceToEdge);
    half light=fade*(1-smoothstep(.35*border,2*border,distanceToEdge));
    return lerp(colour,sky,fade)+light*(.65+.17*swell)*SkyFill()*half3(.055,.066,.075);
}

// Shared reflected cloud bank. Only clouds drift; the horizon and seals stay put.
half SkyCloud(float3 positionWS, float3 ray)
{
    float2 q=(positionWS.xz+ray.xz*13-_SiltlineGlassDrift.xy*.31)*.64;
    float bank=sin(q.x+.47*q.y)+.62*sin(q.y*1.53-.28*q.x);
    bank+=.28*sin(2.48*q.x+1.7*q.y)+.12*cos(5.12*q.y-3.7*q.x);
    return smoothstep(-.31,1.14,bank);
}
#endif
