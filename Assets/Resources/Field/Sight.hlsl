#ifndef SILTLINE_SIGHT
#define SILTLINE_SIGHT

TEXTURE2D(_SightMap);
float4 _SightState; // inverse field size, transition, enabled

half GroundObservation(float2 uv)
{
    if (_SightState.w==0) return 1;
    float2 pair=SAMPLE_TEXTURE2D_LOD(_SightMap,sampler_LinearClamp,uv,0).rg;
    float light=lerp(pair.g,pair.r,_SightState.z);
    float edge=min(.22,.5*fwidth(light));
    return smoothstep(.045-edge,.88+edge,light);
}

#if defined(SILTLINE_REFLECTED_SKY)
half3 GroundShade(half3 color,float2 at)
{
    if (_SightState.w==0) return color;
    half seen=GroundObservation(at*_SightState.xy)*BorderVisibility(at);
    half grey=dot(color,half3(.2126,.7152,.0722));
    half3 shade=lerp(color,grey.xxx,.48h)*half3(.55,.62,.69)+half3(.003,.005,.007);
    return lerp(shade,color,seen);
}
#endif
#endif
