#ifndef SILTLINE_TERRITORY
#define SILTLINE_TERRITORY

TEXTURE2D(_TerritoryMap);
half4 _TerritoryOwn, _TerritoryRival, _TerritoryDisputed;
half _TerritoryWeight, _TerritoryBlend;

// Each channel crosses one half at that side's reported frontier. Derivatives
// keep the stroke fine at ground level and readable on the inset chart.
float2 ControlPresence(float2 uv)
{
    // Move the frontier before computing its stroke, so it stays a single line.
    float4 survey = SAMPLE_TEXTURE2D_LOD(_TerritoryMap, sampler_LinearClamp, uv, 0);
    return lerp(survey.ba, survey.rg, _TerritoryBlend) - .5;
}

float2 ControlFront(float2 presence)
{
    return presence / max(fwidth(presence), .00025);
}

half4 Territory(float2 uv)
{
    float2 presence = ControlPresence(uv);
    float2 pixels = ControlFront(presence);
    // Antialias into the claim so a near miss cannot draw a neutral or contested rim.
    float2 edge = max(0, float2(max(pixels.x,pixels.y), min(pixels.x,pixels.y)));
    half2 coverage = smoothstep(0,.65,edge);
    half overlap = coverage.y/max(coverage.x,.001h);
    half3 team = pixels.x > pixels.y ? _TerritoryOwn.rgb : _TerritoryRival.rgb;
    half3 rim = lerp(team,_TerritoryDisputed.rgb,overlap);
    half3 stain = rim * half3(.64,.61,.48);
    half2 core = 1-smoothstep(.36,1.42,edge);
    half2 glow = exp2(-.48*edge);
    half2 strokes = saturate(.8h*core+.33h*glow);
    half stroke = lerp(strokes.x,strokes.y,overlap);
    half fill = .25h+.1h*saturate(max(presence.x,presence.y)*6);
    half opacity = stroke + fill*(1-stroke);
    return half4(lerp(stain,rim,stroke/opacity),opacity*coverage.x);
}
#endif
