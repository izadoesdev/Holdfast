#ifndef SILTLINE_REFLECTED_SKY
#define SILTLINE_REFLECTED_SKY

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/AmbientProbe.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"

float4 _SiltlineGlassDrift;
half4 _FieldSky; // linear fill offset and sunset-to-night blend
half3 _FieldShade; // light on an upright face in the shade, against a clear noon's (Landscape.Skylight)
half _FieldOvercast;
half _FieldLead; // how far the stronger of sun and moon leads (Landscape.Skylight)
// What rods show looks blue, at luminance 1 (VideoSettings.rodBlue).
static const half3 RodBlue=half3(.706,.99,1.966);
// How much of that blue the fires in the picture take away, none without them (Lamps.Publish). An eye holds on to a flame
// with the colours as with the brightness, and beside it dim things are grey.
half _FireEye;
// Without the blue it keeps the faint cool of shade at noon.
half3 SkyFill() { return lerp(_FieldShade,dot(_FieldShade,half3(.185,.7295,.0866)),_FireEye); }

// Metres from centre to top at this surface. A parallel lens has one scale at every depth.
float FrameRadius(float depth)
{
    return IsPerspectiveProjection() ? max(depth,_ProjectionParams.y)/abs(UNITY_MATRIX_P._m11) : unity_OrthoParams.y;
}

// The four numbers at the corners of a cell, from a table that begins anew every 512 cells (Landscape.Numbers).
Texture2D<half4> _CellNumbers;
// Smooth value noise, about one feature per `p` unit.
half Slow(float2 p)
{
    float2 i=floor(p), f=frac(p);
    f=f*f*(3-2*f);
    half4 h=_CellNumbers.Load(int3(int2(i)&511,0));
    half2 blend=f;
    return lerp(lerp(h.x,h.y,blend.x),lerp(h.z,h.w,blend.x),blend.y);
}

// World-space gradient of anything drawn on this pixel's surface.
float2 Gradient(float2 xy, float value)
{
    float2 dx=ddx(xy), dz=ddy(xy);
    float det=dx.x*dz.y-dx.y*dz.x;
    return (ddx(value)*dz.yx-ddy(value)*dx.yx)*float2(1,-1)*sign(det)/max(abs(det),1e-8);
}

// The cliff and its loose blocks share the mineral, the soil tint and the light.
half3 Tone(half value)
{
    return pow(max(.05h,1+value),half3(.93,1.05,1.18));
}

// In a wet meadow lichen and dirt darken the rock to about one and a half times the grass around it.
half3 Sandstone(half3 ground,half urban)
{
    return lerp(ground,lerp(half3(.36,.245,.165),half3(.2,.192,.163),urban),.55h);
}

half3 LooseStone(half urban,half bank)
{
    // Mean linear soil and ledge value on sunlit faces with >95% bare rock.
    half3 ground=lerp(half3(.432,.297,.179),half3(.219,.209,.163),urban);
    return lerp(Sandstone(ground,urban)*Tone(lerp(.316h,.425h,urban)),ground,bank);
}

half3 LandTint(float height,half urban)
{
    half3 valley=lerp(half3(.99,.95,.89),half3(.94,.99,1.02),urban);
    return lerp(valley,half3(1.14,1.11,1.04),smoothstep(2,18,height));
}

// The scatter of slopes of sand, or earth with its pebbles, measured on the ground scans.
static const half LooseSlopes=.32h;
// The share of a beam that ground catches. Its clods, ripples and blades lean every way, and the sides turned to a
// low sun catch far more than level ground. `spread` is the scatter of their slopes. The shade they throw on
// each other is left out, so that evening ground turns gold.
half Sunlit(half3 n,half3 ray,half spread)
{
    half level=dot(n,ray), side=max(.001h,spread*sqrt(saturate(1-level*level))), z=clamp(level/side,-4,4);
    // The normal distribution, to three decimals.
    half above=.5h+.5h*tanh(z*(.7988h+.0353h*z*z));
    return saturate(level*above+.3989h*side*exp(-.5h*z*z));
}

// The share of the sky hidden by what stands within a few metres. A lens that doesn't measure it sees the whole sky.
half Enclosed(float4 clip)
{
    return _AmbientOcclusionParam.x*(1-SampleAmbientOcclusion(GetNormalizedScreenSpaceUV(clip)));
}

// The share of even light round it that a surface of this roughness mirrors to an eye `facing` it by this cosine
// (Karis 2014). Rough paint seen edge on doesn't shine as glass does.
half3 Mirrors(half3 specular,half rough,half facing)
{
    half4 r=rough*half4(-1,-.0275h,-.572h,.022h)+half4(1,.0425h,1.04h,-.04h);
    half thin=min(r.x*r.x,exp2(-9.28h*facing))*r.x+r.y;
    return max(0,specular*(r.z-1.04h*thin)+1.04h*thin+r.w);
}

// What a rough surface mirrors of a beam to the eye, against what a white sheet facing the beam shows: slopes after Trowbridge
// and Reitz, `alpha` wide, their shade on each other after Smith, the skin's share after Schlick. `turn` widens the slopes by
// how far the normal turns within the pixel, or single pixels would sparkle (Tokuyoshi and Kaplanyan 2019).
half Glare(half3 n,half3 eye,half3 ray,half alpha,half turn)
{
    half fall=saturate(dot(n,ray)), seen=saturate(dot(n,eye));
    half3 mid=SafeNormalize(eye+ray);
    half facet=saturate(dot(n,mid)), graze=1-saturate(dot(eye,mid)), wide=min(1,alpha*alpha+turn);
    half peak=facet*facet*(wide-1)+1;
    half shade=.5h/max(.001h,fall*sqrt(seen*seen*(1-wide)+wide)+seen*sqrt(fall*fall*(1-wide)+wide));
    return wide/(peak*peak)*shade*(.04h+.96h*graze*graze*graze*graze*graze)*fall;
}

// Loose ground stands under the same sun and sky as houses, vehicles and men. Like them it
// spreads all the light but the 4 percent its surface mirrors. `hidden` is the share of the sky it does not see.
half3 LandLight(half3 n,half3 sun,half diffuse,half hidden)
{
    return .96h*(SampleSH(n)*(1.0h-hidden)+sun*diffuse);
}

TEXTURE2D_FLOAT(_LampRows);
TEXTURE2D(_LampCells);
float4 _Vale; // playable width, height, ground atlas span and border in metres
float _FieldLux; // daylight and moonlight on level ground
half2 _LampLens; // how far the lens is open for a lit window, and how bright ground is with as much lamplight as daylight (Landscape.Skylight)
// Light of luminance 1 as an eye sees it that goes part of the way with its colour, on a screen .5 for a lamp of 2700 K
// and .4 for flames. What those light is lit by their hottest soot, 1850 K (docs/FORMULAS.md).
static const half3 LampColour=half3(1.46,.904,.591);
static const half3 FlameColour=half3(1.994,.766,.39);
float _Awake; // the share of households with somebody at home and awake at this hour

// Lux on a surface. The cosine is taken after normalizing the ray, never clamped in metres.
// Smoke (no normal) catches light from any side, a sphere's projected area over its whole surface. Loose ground has a
// `spread` and catches it as it does the sun's: a fire stands low, and every ripple that leans away would be black.
float IncidentLux(float candela,float3 ray,half3 normal,float squared,half spread=0)
{
    float inverse=rsqrt(squared);
    float facing=dot(normal,normal)==0 ? .25 : spread>0 ? Sunlit(normal,ray*inverse,spread) : saturate(dot(normal,ray)*inverse);
    return candela*facing*inverse*inverse;
}

// FieldEffects publishes pairs, position + cd then radius², reach², reciprocal reach² and the number of its map below.
// A negative number marks a white-hot core. At 2600 K it has the colour of a lamp, within 6 %.
float4 _FieldFlashes[12];
// A light that flew on while the picture was taken: its way back from there and candela for each metre of it, then its colour.
// Zero for one that stands.
float4 _FieldWays[12];
TEXTURE2D_ARRAY(_FireShade);
SAMPLER(sampler_FireShade);
// What stands between a light and this place, and what the house fronts round about give back of it (FireShade.cs).
// x is the share of the light that gets through, y so many lux for each candela.
float2 FireShade(int j,float3 ray)
{
    int map=int(abs(_FieldFlashes[j+1].w))-2;
    [branch] if (map<0) return float2(1,0);
    const float reach=64, rings=96;
    float away=max(.01,length(ray.xz));
    // A front stands one ring behind what it is asked for, or it would shade itself.
    float2 at=float2(atan2(-ray.z,-ray.x)*(.5/PI),sqrt(away/reach)-1/rings);
    float4 held=SAMPLE_TEXTURE2D_ARRAY_LOD(_FireShade,sampler_FireShade,at,map,0);
    [branch] if (held.x<=.002) return float2(1,held.w);
    // Slopes from straight down to straight up, bent to lie between 0 and 1.
    float steep=-ray.y/away, edge=held.y/held.x, soft=held.z/held.x;
    steep=.5+.5*steep/(1+abs(steep));
    return float2(1-held.x*(1-smoothstep(edge-soft,edge+soft,steep)),held.w);
}
// The light in row j as this place gets it: the way to it, its squared length, never less than the flame is wide, and how
// strong it is, fading out where its reach ends. False past the last one.
bool Flash(int j,float3 world,out float3 ray,out float squared,out float candela,out bool white)
{
    float4 source=_FieldFlashes[j], bounds=_FieldFlashes[j+1];
    ray=source.xyz-world;
    squared=max(dot(ray,ray),bounds.x);
    candela=source.w*(1-smoothstep(.5,1,squared*bounds.z));
    white=bounds.w<0;
    return source.w>0;
}

// Lux from an evenly shining line that begins at `ray` from here and runs on by `way`, metre for metre.
float LineLux(float3 ray,float4 way,half3 normal)
{
    float longer=length(way.xyz), from=dot(ray,way.xyz)/longer, to=from+longer;
    float3 along=way.xyz/longer, beside=ray-from*along;
    float squared=max(dot(beside,beside),.01), near=rsqrt(squared+from*from), far=rsqrt(squared+to*to);
    return way.w*max(0,dot(normal,beside)/squared*(to*far-from*near)+dot(normal,along)*(near-far));
}

float _FireLens; // how many stops the lens opens for the fires in the picture, none or less (Laws.FireLens)
// So many lux of lamplight and firelight on top of the day or the moon, and the share those two keep.
half4 Kindled(float lamps,float fire,float3 traced=0)
{
    // Add lux before applying Stevens' cube root.
    float trace=dot(traced,float3(.2126,.7152,.0722));
    [branch] if (lamps+fire+trace<=0 || _FieldLux<=0) return half4(0,0,0,exp2(_FireLens));
    float lux=lamps+fire+trace, times=log2(1+lux/_FieldLux), kept=exp2(_FireLens-2/3.0*times);
    // Ground at 20 lx keeps its place beside the flame. From there firelight falls off by its square root and not its cube root.
    fire*=exp2((times-log2(1+20/_FieldLux))/6);
    // In weak light the rods take over, for lamps and fires as for the moon (Laws.Rods on open ground).
    half cones=smoothstep(0,1,.353+.1158*log2(lux+_FieldLux));
    // Lux can exceed the half range before exposure.
    float3 colour=lerp(lerp(RodBlue,1,_FireEye)*lux,LampColour*lamps+FlameColour*fire+traced,cones);
    return half4(colour*(kept*_LampLens.y/_FieldLux),kept);
}

// How bright a thing is drawn that shines by itself with so many candela a square metre: as open ground with so much light on it.
float Shining(float luminance)
{
    const float given=.26; // Laws.GivenBack
    float lux=luminance*PI/given;
    return given*lux*exp2(_FireLens-2/3.0*log2(1+lux/_FieldLux))*_LampLens.y/_FieldLux;
}

half4 FlashLight(float3 world,half3 normal,float lamps=0,half spread=0)
{
    float fire=0, squared, candela;
    float3 ray, traced=0;
    bool white;
    [loop] for (int j=0;j<12;j+=2)
    {
        if (!Flash(j,world,ray,squared,candela,white)) break;
        [branch] if (candela<=0) continue;
        float2 shade=FireShade(j,ray);
        [branch] if (_FieldWays[j].w>0 && dot(normal,normal)>0)
        {
            // It fades towards its reach as a light that stands does.
            traced+=shade.x*LineLux(ray,_FieldWays[j],normal)*candela/_FieldFlashes[j].w*_FieldWays[j+1].rgb;
            continue;
        }
        float lux=shade.x*IncidentLux(candela,ray,normal,squared,spread)+shade.y*candela;
        if (white) lamps+=lux; else fire+=lux;
    }
    return Kindled(lamps,fire,traced);
}

// The lamps that may light this place, up to four and `more` after them. Rows start at 1 and 0 is none. The texels hold them
// as the bits of a half, 1023 up, past the numbers so small that a graphics card may take them for nothing (FieldView.ShareLamps).
int4 LampsNear(float3 world,int more=0)
{
    if (_Vale.x<=0 || any(world.xz<0 || world.xz>=_Vale.xy)) return 0;
    int2 cell=int2(world.xz*.25);
    return max(0,int4(f32tof16(float4(LOAD_TEXTURE2D(_LampCells,int2(2*cell.x+more,cell.y)))))-1023);
}

// The share of a disc of light `wide` across, centred at x, that passes an opening from -half to half.
float Through(float x, float opening, float wide)
{
    return saturate((min(x+.5*wide,opening)-max(x-.5*wide,-opening))/wide);
}

// A lamp in a room throws the shape of its window on whatever stands or lies outside, with the bars in it. The room it
// lights shines out as well, to every side.
float LampLux(float3 world,half3 normal,half spread=0)
{
    [branch] if (_FieldLux>2000) return 0;
    int4 near=LampsNear(world);
    // By eye, a globe of 30 cm hangs round the bulb. No edge is sharper than a pixel.
    const float bulb=.3;
    float pixel=max(.005,2*FrameRadius(-TransformWorldToView(world).z)/_ScaledScreenParams.y);
    float lux=0;
    [loop] for (int k=0;k<8;k++)
    {
        [branch] if (k==4) near=LampsNear(world,1);
        int row=near[k&3];
        if (row==0) break;
        float4 lamp=LOAD_TEXTURE2D(_LampRows,int2(0,row)), glass=LOAD_TEXTURE2D(_LampRows,int2(1,row));
        float3 to=world-lamp.xyz;
        float level=dot(to.xz,to.xz), far=level/glass.w, behind=dot(glass.xy,glass.xy);
        if (far>=1 || to.y>=0) continue;
        // Keep the moonlit roofs above it dark.
        float fade=(1-far*far)*(1-smoothstep(1.4,3.9,world.y-glass.z)), light=fade*IncidentLux(lamp.w,-to,normal,level+to.y*to.y,spread);
        // A lantern shines by Lambert's cosine law through its flat glass, a bare bulb alike to every side.
        if (behind==0) light*=-to.y*rsqrt(level+to.y*to.y);
        else
        {
            float4 opening=LOAD_TEXTURE2D(_LampRows,int2(2,row));
            float ahead=dot(to.xz,glass.xy);
            // Beyond the garden wall or the house over the way it is dark.
            float2 kept=LOAD_TEXTURE2D(_LampRows,int2(3,row)).xy;
            if (ahead<=behind || _FieldLux>opening.w || kept.x>=_Awake || ahead*rsqrt(behind)>kept.y) continue;
            // An upright in the middle and a rail two thirds up, 6 and 7 cm wide (Art/district.py).
            // Where the ray to this place passes the window, from its middle, and how wide the bulb and the pixel look there.
            float share=behind/ahead, wide=bulb*(1-share)+pixel*share;
            float x=dot(to.xz,float2(-glass.y,glass.x))*rsqrt(behind)*share, y=to.y*share-opening.x;
            light*=(Through(x,opening.y,wide)-Through(x,.03,wide))*(Through(y,opening.z,wide)-Through(y-.32*opening.z,.035,wide));
            // The pane shows 24 cd/m² (RoomLight in Glazing.shader) and shines by the cosine law.
            float3 pane=float3(lamp.x+glass.x,lamp.y+opening.x,lamp.z+glass.y)-world;
            float squared=max(.25,dot(pane,pane));
            light+=fade*IncidentLux(24*4*opening.y*opening.z*(ahead-behind)*rsqrt(behind*squared),pane,normal,squared,spread);
        }
        lux+=light;
    }
    return lux;
}

// rgb adds the local light. Alpha keeps its share of the day and moon beside it.
half4 LampLight(float3 world,half3 normal,half spread=0)
{
    return FlashLight(world,normal,LampLux(world,normal,spread),spread);
}

// The head of a lamp glows while its light lies on the ground, from 50 lux of dusk on.
half3 LampHead(float3 world)
{
    int4 near=LampsNear(world);
    [loop] for (int k=0;k<4 && near[k]>0;k++)
        if (distance(world,LOAD_TEXTURE2D(_LampRows,int2(0,near[k])).xyz)<1.2) return 1.43h*LampColour;
    return 0;
}

// Keep markings readable on the field. Fade transparent contact shadows,
// brake lamps and dust as their vehicle crosses the outer road.
half BorderVisibility(float2 at)
{
    float2 side=abs(at-.5*_Vale.xy)-.5*_Vale.xy;
    return _Vale.w>0 ? 1-smoothstep(0,max(1,_Vale.w),max(side.x,side.y)) : 1;
}

// The share of the haze's way that a view near the ground takes off its start (FieldCamera.Air). 1-_AirCleared turns
// what shows through now into what did before, for the mist and the dust wall.
float _AirCleared;

// How much of a thing still shows through the haze. More than one in front of the middle of the picture.
// Unity's own factor reads the depth from the clip position, and finds no haze under the battle's parallel lens.
float ClearAir(float3 world)
{
    float depth=-TransformWorldToView(world).z-_ProjectionParams.y;
    return depth*unity_FogParams.z+unity_FogParams.w;
}

half3 ValleyMist(half3 colour, float3 world)
{
    float border=_Vale.w;
    if (border<=0) return colour;
    float2 side=abs(world.xz-.5*_Vale.xy)-.5*_Vale.xy;
    float rim=max(side.x,side.y);
    half3 sky=unity_FogColor.rgb;
    float wide=_Vale.x/20; // the land runs on for 24 of these (Landscape.Country.Reach)
    if (rim>=24*wide) return sky;

    // Both layers drift together on the field clock.
    float2 p=(world.xz-_SiltlineGlassDrift.xy*.32)/border;
    float swell=sin(1.7*p.x-1.26*p.y)+.65*sin(3.8*p.y+2.1*p.x)+.3*cos(6.7*p.x-4.1*p.y);

    // The sun rises in +X.
    half humidity=_FieldOvercast;
    half highSun=smoothstep(.27,.7,_MainLightPosition.y);
    half morning=(1-highSun)*smoothstep(0,.6,_MainLightPosition.x);
    half density=lerp(.006h,.002h,highSun)+.013h*morning+.005h*humidity;

    // Trace back from the visible surface to the top of the shallow bank.
    // Sample its finer streaks halfway up that ray so they cross the land
    // in front of a slope and part around roofs and treetops.
    float3 ray=IsPerspectiveProjection() ? normalize(world-GetCameraPositionWS()) : GetViewForwardDir();
    float column=max(0,5.5+1.5*highSun+swell-world.y);
    float path=column/max(.55,-ray.y);
    float2 mid=p-.5*path*ray.xz/border;
    half streak=sin(7.3*mid.x-14*mid.y+1.8*swell);
    float bank=path*smoothstep(0,1.8,column)*(.74+.1*swell+.14*streak);

    // Start separating distant ridges just before the lens's linear fog.
    // Ease off at close zoom where the whole view spans only a few metres.
    // The caller already applied URP fog, so leave fully fogged pixels alone.
    float visibility=ClearAir(world)*(1-_AirCleared);
    float radius=FrameRadius(-TransformWorldToView(world).z);
    half farAir=smoothstep(-.28,.12,1-visibility)*smoothstep(0,14,radius);
    float opticalDepth=density*bank*lerp(.3,1,farAir)+farAir*(.01+.02*humidity+.016*morning);
    half mist=(1-exp2(-opticalDepth))*saturate(visibility)*(1-_FieldSky.w);
    mist*=1-.8*smoothstep(22,92,radius);

    // Looking into the low sun lights drifting droplets from behind.
    half forward=Pow4(saturate(.5+.5*dot(ray,_MainLightPosition.xyz)));
    half3 air=lerp(SkyFill()*half3(.31,.38,.46),sky,.48h);
    air+=_MainLightColor.rgb*(.095*forward*(1-.8*humidity));
    colour=lerp(colour,air,mist);

    // The country runs on past the border. A veil marks where the field of battle ends. From there every map loses the
    // same share of its land to the haze, for the lens opens as wide as the map asks.
    if (rim<=-.25*border) return colour;
    float past=rim>0 ? length(max(side,0)) : rim;
    half veil=.3*smoothstep(-.25*border,1.25*border,past+.12*border*swell);
    half clear=(1-veil)*exp2(-max(0,past-border)*(1+.05*swell)/(12*wide));
    return lerp(sky,colour,clear*(1-smoothstep(17*wide,23*wide,past)));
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
