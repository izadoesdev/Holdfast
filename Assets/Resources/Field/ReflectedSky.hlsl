#ifndef SILTLINE_REFLECTED_SKY
#define SILTLINE_REFLECTED_SKY

float4 _SiltlineGlassDrift;

// Shared reflected cloud bank. Only clouds drift; the horizon and seals stay put.
half SkyCloud(float3 positionWS, float3 ray)
{
    float2 q=(positionWS.xz+ray.xz*13-_SiltlineGlassDrift.xy*.31)*.64;
    float bank=sin(q.x+.47*q.y)+.62*sin(q.y*1.53-.28*q.x);
    bank+=.28*sin(2.48*q.x+1.7*q.y)+.12*cos(5.12*q.y-3.7*q.x);
    return smoothstep(-.31,1.14,bank);
}
#endif
