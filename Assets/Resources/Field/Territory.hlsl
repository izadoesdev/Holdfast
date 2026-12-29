#ifndef SILTLINE_TERRITORY
#define SILTLINE_TERRITORY

TEXTURE2D(_TerritoryLand);   // metres inside our land and theirs, four steps a metre, one half on the edge; ba: before the last change
TEXTURE2D(_TerritoryTeeth);  // place along the front as an angle, 96 m a turn, its length the room to the front's ends; ba: before
TEXTURE2D(_TerritoryBlocks); // which block of a town, and metres inside it
float4 _TerritoryTurns[25];  // by block: how old the report from it is, fought over, just taken
float4 _TerritoryView;       // map width and height in metres, pixels in one unit of the interface, pulse
half _TerritoryWeight, _TerritoryGlide;

// How far a place lies in ground that is ours alone. A house reads one value for all its walls,
// so it brightens over a few metres while the front goes by.
half HeldGround(float2 uv)
{
    float4 land = (SAMPLE_TEXTURE2D_LOD(_TerritoryLand, sampler_LinearClamp, uv, 0)-.5)*63.75;
    float2 inside = lerp(land.zw, land.xy, _TerritoryGlide);
    return smoothstep(-3,3,min(inside.x,-inside.y));
}

// Four bilinear taps make one cubic, so an edge never shows the corners of its 4 m cells.
float4 LandEdges(float2 at)
{
    float2 p = at*.25-.5, i = floor(p), f = p-i, g = 1-f;
    float2 a = g*g*g/6, b = 2./3-.5*f*f*(2-f), d = f*f*f/6, c = 1-a-b-d;
    float2 low = a+b, high = c+d;
    float4 uv = float4(i-.5+b/low, i+1.5+d/high)*4/_TerritoryView.xyxy;
    return (low.y*(low.x*SAMPLE_TEXTURE2D_LOD(_TerritoryLand, sampler_LinearClamp, uv.xy, 0)+
                   high.x*SAMPLE_TEXTURE2D_LOD(_TerritoryLand, sampler_LinearClamp, uv.zy, 0))+
            high.y*(low.x*SAMPLE_TEXTURE2D_LOD(_TerritoryLand, sampler_LinearClamp, uv.xw, 0)+
                    high.x*SAMPLE_TEXTURE2D_LOD(_TerritoryLand, sampler_LinearClamp, uv.zw, 0))-.5)*63.75;
}

struct Holding
{
    half ours, theirs;           // how much of the pixel lies in our land and in theirs
    half2 glow;                  // light along the inside of the two edges
    half2 edge, shade;           // an edge nobody contests, ours and theirs, and the dark it stands on
    half2 border;                // a heavier line along the inside of each edge, contested or not
    half front, frontShade;      // where both touch: one line, its teeth toward the enemy
    half block, rim;             // the ground of a town block and its outline, paler and broken when the report is old
    float4 turn;
};

half Band(float d, float width) { return saturate(width+.5-abs(d)); }

// One rule for every size: the corner, the district and the field itself.
// at: metres on the map. m: metres a pixel. Widths follow the interface, so a line keeps its weight on every screen.
Holding Hold(float2 at, float m)
{
    Holding h;
    float unit = _TerritoryView.z, mu = m*unit;
    float wide = smoothstep(2,5,mu);
    float thin = lerp(1.45,1,smoothstep(.1,.5,mu))*lerp(1,.66,wide), u = thin*unit;

    float4 edges = LandEdges(at);
    float2 inside = lerp(edges.zw, edges.xy, _TerritoryGlide);
    float front = (inside.x-inside.y)*.5;
    float3 along = float3(ddx(inside), ddx(front)), up = float3(ddy(inside), ddy(front));
    // Metres become pixels by the edge's own slope. Where two edges almost cancel out the slope says nothing.
    float3 d = float3(inside, front)/max(sqrt(along*along+up*up), .3*m);
    h.ours = smoothstep(-.75,.75,d.x);
    h.theirs = smoothstep(-.75,.75,d.y);
    h.glow = exp2(-1.4427*max(d.xy,0)/max(7/m,4*unit));

    half meet = smoothstep(-3,-1,inside.x+inside.y);
    h.edge = half2(Band(d.x,.68*u),Band(d.y,.68*u))*.92h*(1-meet);
    h.shade = half2(Band(d.x,1.6*u),Band(d.y,1.6*u))*.42h*(1-meet);

    h.border = half2(Band(d.x-1.5*u,1.5*u),Band(d.y-1.5*u,1.5*u));

    h.front = h.frontShade = 0;
    float ahead = -d.z;
    [branch] if (meet>0 && ahead>-5*u-2 && ahead<9*u+2)
    {
        float w = lerp(max(thin,1),.56,wide)*unit;
        float4 place = (SAMPLE_TEXTURE2D_LOD(_TerritoryTeeth, sampler_LinearClamp, at/_TerritoryView.xy, 0)-.5)*2;
        float2 turn = lerp(place.zw, place.xy, _TerritoryGlide);
        float size = length(turn), room = (max(size,.35)-.35)/.65;
        room *= room*128;
        float run = atan2(turn.y,turn.x)*(48/PI);
        // Every second tooth also stands on the next coarser grid. The others sink into the line while the view pulls back.
        float level = clamp(log2(mu*sqrt(thin)),-2,2.99), rung = floor(level), pitch = 12*exp2(rung);
        float tooth = round(run/pitch), beside = abs(run-tooth*pitch)/m, odd = frac(abs(tooth)*.5)*2;
        float gap = pitch*(1+smoothstep(.5,.8,level-rung));
        float tall = smoothstep(.7*gap,1.5*gap,room)*(1-odd*smoothstep(.25,.8,level-rung))*step(.25,size);
        // They lie down while the line crosses the ground and rise where it stops.
        tall *= 1-smoothstep(2.5,9,abs((edges.x-edges.y)*.5-front));
        float2 grow = float2(0,1.4*w);
        half2 teeth = saturate(2.6*u+grow-beside+.5)*saturate(6*u*tall+grow-ahead+.5)*saturate(ahead+1.5*w)*saturate(tall*8);
        h.front = max(Band(d.z,1.5*w),teeth.x)*meet;
        h.frontShade = max(1-smoothstep(2.2*w,4.4*w,abs(d.z)),teeth.y*.9)*.62h*meet;
    }

    h.block = h.rim = 0;
    h.turn = 0;
    float2 plan = at/_TerritoryView.xy;
    float lot = SAMPLE_TEXTURE2D_LOD(_TerritoryBlocks, sampler_LinearClamp, plan, 0).g*42.5-4;
    [branch] if (lot>-.5)
    {
        h.turn = _TerritoryTurns[(int)(LOAD_TEXTURE2D(_TerritoryBlocks,int2(plan*512)).r*255+.5)];
        float into = (lot-max(1.6,.55*mu))/m;
        h.block = smoothstep(-.75,.75,into)*(1-.5h*h.turn.x);
        h.rim = saturate(1.25-abs(into-.7*unit)/(.62*unit))*(1-smoothstep(2.2,4,mu));
        h.rim *= lerp(1,step(frac((at.x+at.y)/(6*max(mu,.5))),.55),h.turn.x);
    }
    return h;
}

void Lay(inout half4 wash, half3 color, half cover)
{
    wash = half4(lerp(wash.rgb,color,cover),1-(1-wash.a)*(1-cover));
}

// The same land over the lit field, light enough that the ground stays the ground.
half4 Territory(float2 uv)
{
    float2 at = uv*_TerritoryView.xy, x = ddx(at), y = ddy(at);
    Holding h = Hold(at,sqrt(max(abs(x.x*y.y-x.y*y.x),1e-6)));
    half4 wash = 0;
    Lay(wash,half3(.86,.80,.55),(.05h+.16h*h.glow.x)*h.ours);
    Lay(wash,half3(.17,.030,.018),(.30h+.20h*h.glow.y)*h.theirs);
    half lit = h.block*(1+.6h*h.turn.z);
    Lay(wash,half3(.62,.78,.36),.24h*lit*h.ours);
    Lay(wash,half3(.70,.115,.07),.26h*lit*h.theirs);
    half free = saturate(1-h.ours-h.theirs);
    Lay(wash,half3(.62,.55,.41),h.rim*lerp(.42h,.55h,h.turn.x)*free);
    Lay(wash,half3(.79,.92,.57),h.rim*.7h*h.ours);
    Lay(wash,half3(1,.41,.29),h.rim*.7h*h.theirs);
    Lay(wash,half3(1,.92,.74),h.rim*h.turn.y*_TerritoryView.w);
    Lay(wash,half3(.007,.004,.002),max(h.shade.x,h.shade.y));
    Lay(wash,half3(.81,.90,.55),h.edge.x);
    Lay(wash,half3(1,.34,.23),h.edge.y);
    Lay(wash,half3(.007,.004,.002),h.frontShade);
    Lay(wash,half3(1,.92,.74),h.front);
    return half4(wash.rgb/max(wash.a,.001h),wash.a);
}
#endif
