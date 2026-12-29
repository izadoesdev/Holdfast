#ifndef SILTLINE_SIGHT
#define SILTLINE_SIGHT

#include "Territory.hlsl"

TEXTURE2D(_SightMap);
float4 _SightState; // inverse field size, transition, mode (0 off, 1 ground, 2 air)

// What somebody sees at this moment (x) and saw before the last change (y).
half2 Observed(float2 uv)
{
    float2 light=SAMPLE_TEXTURE2D_LOD(_SightMap,sampler_LinearClamp,uv,0).rg;
    float2 edge=min(.22,.5*fwidth(light));
    return smoothstep(.045-edge,.88+edge,light);
}

half GroundObservation(float2 uv)
{
    if (_SightState.w==0) return 1;
    half2 observed=Observed(uv);
    // Held ground stays legible. Only a live observer lifts the remaining haze.
    if (_SightState.w==1) observed=max(observed,.5h*HeldGround(uv));
    // Fade between the finished pictures. Light still below the held level changes
    // nothing on screen, so fading that instead would clear the haze in a frame or two.
    return lerp(observed.y,observed.x,_SightState.z);
}

#if defined(SILTLINE_REFLECTED_SKY)
half3 GroundShade(half3 color,float2 at)
{
    if (_SightState.w==0) return color;
    half seen=GroundObservation(at*_SightState.xy)*BorderVisibility(at);
    half grey=dot(color,half3(.2126,.7152,.0722));
    // Keep the hue, so a view reads as light falling on the land rather than a stain.
    half3 shade=lerp(color,grey.xxx,.16h)*half3(.6,.635,.69);
    return lerp(shade,color,seen);
}
#endif
#endif
