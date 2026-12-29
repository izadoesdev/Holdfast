#ifndef SILTLINE_MELT
#define SILTLINE_MELT

float _Unburnt; // 1 as a hull catches fire, 0 once its soot has spread, and on to -1 as that burns off and leaves ash and rust

// Tyres and mud flaps of a wreck shrink from what they were as the fire goes on. The top bit marks wreck meshes.
// Every pass that draws a vehicle has to ask this. Depth is drawn first, and where the colour pass
// has another shape nothing is painted at all.
void Melt(inout float4 positionOS, half tone, float3 whole)
{
    if ((unity_RendererUserValue&0x80000000u)!=0u && tone>.002h && tone<.006h)
        positionOS.xyz+=whole*max(0,_Unburnt);
}
#endif
