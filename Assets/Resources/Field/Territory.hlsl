#ifndef SILTLINE_TERRITORY
#define SILTLINE_TERRITORY

TEXTURE2D(_TerritoryMap);
half4 _TerritoryOwn, _TerritoryRival, _TerritoryDisputed;
half _TerritoryWeight, _TerritoryBlend;

// Each channel crosses one half at that side's reported frontier. Derivatives
// keep the stroke fine at ground level and readable on the inset chart.
half4 Territory(float2 uv)
{
    // Move the frontier before computing its stroke, so it stays a single line.
    float4 survey = SAMPLE_TEXTURE2D_LOD(_TerritoryMap, sampler_LinearClamp, uv, 0);
    float2 presence = lerp(survey.ba, survey.rg, _TerritoryBlend) - .5;
    float2 pixels = presence / max(fwidth(presence), .00025);
    float outer = max(pixels.x, pixels.y);
    float inner = min(pixels.x, pixels.y);
    float edge = min(abs(outer),abs(inner));
    half overlap = smoothstep(-.65,.65,inner);
    half3 team = presence.x > presence.y ? _TerritoryOwn.rgb : _TerritoryRival.rgb;
    half3 rim = lerp(team,_TerritoryDisputed.rgb,saturate(overlap + 1-smoothstep(.5,1.8,abs(inner))));
    half3 stain = lerp(team,_TerritoryDisputed.rgb,overlap) * half3(.64,.61,.48);
    half core = 1-smoothstep(.36,1.42,edge);
    half glow = exp2(-.48*edge);
    half fill = smoothstep(-1.25,1.25,outer)*(.25h+.1h*saturate(max(presence.x,presence.y)*6));
    half stroke = saturate(.8h*core+.33h*glow);
    half opacity = stroke + fill*(1-stroke);
    return half4(lerp(stain,rim,stroke/max(opacity,.001h)),opacity);
}
#endif
