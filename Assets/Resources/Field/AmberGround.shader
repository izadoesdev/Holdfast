Shader "Siltline/Amber ground"
{
    Properties
    {
        _BaseMap ("Ground", 2D) = "white" {}
        _SnowSeen ("All of the snow cover is seen", Float) = 0
        _SnowTracks ("Packed snow", 2D) = "black" {}
        _SnowObservation ("Live observation", 2D) = "black" {}
        _Streets ("Street coordinates", 2D) = "black" {}
        _Market ("Market limestone and loose sand", 2D) = "gray" {}
        _Asphalt ("Road wear", 2D) = "gray" {}
        _Traffic ("How bare wheels keep the streets", 2D) = "black" {}
        _Rails ("Railway and field coordinates", 2D) = "black" {}
        _Floor ("Open ground scan", 2D) = "linearGray" {}
        _Crust ("Bare earth scan", 2D) = "linearGray" {}
        [HideInInspector] _WheelScan ("Sand wheel scan for the survey", 2D) = "gray" {}
        _Tracks ("Driven ground scan", 2D) = "linearGray" {}
        _Scree ("Loose stone scan", 2D) = "linearGray" {}
        _Ledges ("Sandstone scan", 2D) = "linearGray" {}
        _Grass ("Turf scan", 2D) = "linearGray" {}
        _Grit ("Stone chips", 2D) = "linearGray" {}
        _Till ("Tilled soil scan", 2D) = "linearGray" {}
        _Beyond ("Land past the border, road distance", 2D) = "gray" {}
        _Cover ("Gravel weight", 2D) = "gray" {}
        _Canopy ("Canopy", 2D) = "black" {}
        [HideInInspector] _ClearedCrowns ("Cleared trees", 2D) = "black" {}
        [HideInInspector] _Cull ("Cull, for the depth and shadow passes of Lit", Float) = 2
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
            // One program for each of the four lands (Landscape.Lands). Together in one they cost every pixel of the others up to 2 ms.
            // By day, and while nothing burns or flashes, no lamp is asked for. Landscape.Lit switches it.
            #pragma multi_compile_local_fragment _ UNLIT_BY_LAMPS
            #pragma multi_compile_local_fragment LAND_SAND LAND_TOWN LAND_DRYTOWN LAND_SNOWTOWN
            #include "FullPrecision.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Territory.hlsl"
            #include "Sight.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            float4 _BaseMap_TexelSize;
            TEXTURE2D(_Streets);
            TEXTURE2D(_Market);
            float4 _Market_TexelSize;
            float4 _Streets_TexelSize;
            TEXTURE2D(_Asphalt);
            TEXTURE2D(_Traffic);
            float2 _TrafficUV;
            TEXTURE2D(_Rails);
            SAMPLER(sampler_Floor);
            TEXTURE2D(_Floor);
            TEXTURE2D(_Crust);
            TEXTURE2D(_Tracks);
            TEXTURE2D(_WheelScan);
            TEXTURE2D(_Scree);
            float4 _Scree_TexelSize;
            TEXTURE2D(_Grit);
            TEXTURE2D(_Ledges);
            TEXTURE2D(_Grass);
            TEXTURE2D(_Till);
            TEXTURE2D(_Beyond);
            TEXTURE2D(_Cover);
            TEXTURE2D(_Canopy);
            TEXTURE2D(_ClearedCrowns);
            SAMPLER(sampler_Canopy);
            TEXTURE2D(_SnowTracks);
            TEXTURE2D(_SnowObservation);
            half _SnowSeen; // 1 while every track in the snow is shown
            // Urban has asphalt, slabs and lawns in place of packed earth, and a dry city has them on sand.
            #if defined(LAND_TOWN)
            static const half _Urban=1, _DryCity=0, _Snow=0;
            #elif defined(LAND_DRYTOWN)
            static const half _Urban=1, _DryCity=1, _Snow=0;
            #elif defined(LAND_SNOWTOWN)
            static const half _Urban=1, _DryCity=0, _Snow=1;
            #else
            static const half _Urban=0, _DryCity=0, _Snow=0;
            #endif
            float _Country; // metres across the picture of the land past the border
            half4 _CutBlend;
            float _WaterLevel; // height of the river, or far below the ground on a map without one (BridgeView.Water)
            half4 _FreshEarth; // what a shell digs up on this map
            half _ShadowsLeft; // the share of the real shadows that the height of the view leaves (VideoSettings.Fit)

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half3 dirtFog : TEXCOORD2;
            };

            float2 TurnScan(float2 uv)
            {
                return float2(uv.x*.799-uv.y*.602,uv.x*.602+uv.y*.799)*.83;
            }

            // Ground scans. Red and green tilt the surface, blue is its value
            // against the mean and alpha the height, all centred on zero here.
            // Each is read twice, the second time turned 37 degrees and scaled.
            // The higher grain shows where the two copies meet, so patches keep
            // whole stones and no feature repeats across a field. Where no grain of one copy is high enough to show between
            // those of the other, only that one is read. `apart` is how far two places of a scan differ in height, three
            // times the usual (measured on each picture).
            half4 Scan(TEXTURE2D(tile), float2 uv, float4 span, half mix, half apart)
            {
                half over=4*mix-1.5h, most=.7h*apart;
                half4 a=0, b;
                UNITY_BRANCH if (over<1+most) a=SAMPLE_TEXTURE2D_GRAD(tile,sampler_Floor,uv,span.xy,span.zw)*2-1;
                else over=2;
                UNITY_BRANCH if (over<=-most) return a;
                b=SAMPLE_TEXTURE2D_GRAD(tile,sampler_Floor,TurnScan(uv)+.37,TurnScan(span.xy),TurnScan(span.zw))*2-1;
                b.rg=half2(.799h*b.r+.602h*b.g,.799h*b.g-.602h*b.r);
                return lerp(a,b,saturate(over+.7h*(b.a-a.a)));
            }
            static const half TurfApart=2, PanApart=.6h, CrustApart=.83h, ScreeApart=.4h, GritApart=.19h, TracksApart=.95h, TarmacApart=.35h;

            // Fine grains affect the light, not the surface height used by wheels and water.
            void Grain(half weight, half3 scan, inout half4 soil, inout half3 albedo)
            {
                soil.rg+=.5h*weight*scan.rg;
                albedo*=1+.35h*weight*scan.b;
            }

            // Lay one soil over another. The taller grain covers the join.
            half4 Settle(half4 under, half4 over, half weight)
            {
                UNITY_BRANCH if (weight<=0) return under;
                return lerp(under,over,saturate(weight+weight*(1-weight)*(over.a-under.a)*3));
            }

            // Rock breaks through where the ground is too steep to hold its soil.
            // Alpha is how far the stone stands out of the sand between.
            half4 Outcrop(float2 xy, float4 step, half mix)
            {
                half4 a=SAMPLE_TEXTURE2D_GRAD(_Ledges,sampler_Floor,xy/60,step.xy/60,step.zw/60);
                half4 b=SAMPLE_TEXTURE2D_GRAD(_Ledges,sampler_Floor,float2(xy.x*.799-xy.y*.602,xy.x*.602+xy.y*.799)/47+.37,step.xy/47,step.zw/47);
                a.rgb=a.rgb*2-1;
                b.rgb=b.rgb*2-1;
                b.rg=half2(.799h*b.r+.602h*b.g,.799h*b.g-.602h*b.r);
                return lerp(a,b,smoothstep(.42h,.58h,mix));
            }

            // Soften steep texel boundaries without moving the surface.
            half3 ReliefNormal(half3 n, float2 xy, float relief, half weight)
            {
                float2 slope=Gradient(xy,relief);
                UNITY_BRANCH if (weight<=0 || all(slope==0)) return n;
                return normalize(n-float3(slope.x,0,slope.y)*weight*rsqrt(1+dot(slope,slope)*5));
            }

            half CrownShade(half density, float2 root)
            {
                half cut=SAMPLE_TEXTURE2D_LOD(_ClearedCrowns,sampler_LinearClamp,root/_Vale.xy,0).r;
                return saturate(density*1.56h)*(1-cut);
            }

            // Analytic coverage keeps paint and stone joints stable through a zoom.
            half Stripe(float offset, float radius, float pixel)
            {
                return min(saturate(.5+(radius-abs(offset))/pixel),2*radius/pixel);
            }

            float3 Dice(float2 cell)
            {
                return frac(sin(dot(cell,float2(127.1,311.7)))*float3(43758.55,22578.15,19642.35));
            }

            // Whatever is spilled, drawn or laid on a yard's concrete. Every mark has an edge of its
            // own: patches are cut square, oil dries to a rim and tyres leave pairs of lines.
            // Bays are `size` metres wide, `spot` is the place in one of them.
            void YardMarks(float2 at, float2 cell, float2 spot, float size, float3 luck, float pixel, half grain, half chip,
                           inout half3 slab, inout half weed, inout float height)
            {
                half blot=Slow(at*2.3), fray=Slow(at*7.1)-.5h;
                float3 more=Dice(cell+71.3);
                // One yard in three was opened once. Either a pipe trench runs across it from joint to joint, or
                // the corner of one bay was replaced. Asphalt fills most cuts, fresh concrete the others.
                float2 yard=floor(cell/4), bay=cell-4*yard;
                float3 job=Dice(yard+71.3);
                half dug=step(.67h,job.x);
                half fill=0;
                UNITY_BRANCH if (dug>0)
                {
                    float2 hit=floor(4*frac(job.yz*13)), turned=spot;
                    if (frac(job.x*31)>.5) { turned=turned.yx; bay=bay.yx; }
                    bool trench=job.z>.45h;
                    if (!trench && frac(job.y*7)>.5) turned.x=-turned.x;
                    float2 cut=float2(.6+1.5*frac(job.y*17),.45+1.1*frac(job.z*19))-.5*size;
                    float rim=trench ? abs(turned.x-(job.y-.5)*2.4)-.38 : max(turned.x-cut.x,turned.y-cut.y);
                    dug*=step(abs(bay.x-hit.x)+(trench ? 0 : abs(bay.y-hit.y)),.5);
                    fill=dug*saturate(.5-rim/pixel);
                    slab=lerp(slab,(frac(job.z*7)<.72h ? half3(.128,.127,.124)*(1+.9h*grain) : half3(.4,.386,.34)*(1+.3h*grain))*(1+.5h*chip+.25h*(blot-.5h)),fill);
                    half seal=dug*Stripe(rim+.03*fray,.022,pixel);
                    slab*=1-.55h*seal;
                    height+=.008*fill-.01*seal;
                }
                // One in five has cracked, from joint to joint.
                UNITY_BRANCH if (luck.y>=.8h)
                {
                    float2 lean=normalize(more.zx-.5);
                    float vein=dot(spot,lean)+(more.y-.5)*1.4+.5*(Slow(at*.9)-.5)+.11*fray;
                    half crack=(1-fill)*Stripe(vein,.008+.014*blot,pixel);
                    slab*=1-.72h*crack;
                    height-=.02*crack;
                    weed=max(weed,(1-fill)*Stripe(vein,.045,pixel)*smoothstep(.55h,.8h,blot));
                }
                // Vehicles cut across the yards and turn in them.
                half tyres=0;
                [loop] for (int k=0;k<2;k++)
                {
                    float2 field=at/19+k*float2(.43,.57), lot=floor(field);
                    float2 near=(field-lot-.5)*19;
                    float3 way=Dice(lot+13.7*k);
                    [branch] if (way.z<.34h || dot(near,near)>=81) continue;
                    float2 ahead=float2(cos(6.28*way.x),sin(6.28*way.x));
                    float bend=7+26*way.y;
                    float gauge=abs(length(near-ahead*bend)-bend)-.86;
                    half worn=(1-smoothstep(5,9,length(near)))*smoothstep(.3h,.62h,Slow(at*.8+31*k)+.35h*Slow(at/23+7));
                    tyres=max(tyres,Stripe(gauge,.105,pixel)*worn*(.72h+.28h*Stripe(frac(dot(near,ahead.yx*float2(-1,1))*5)-.5,.3,pixel*5)));
                }
                slab*=1-.34h*tyres*(1+chip);
                // Faded rows of parking bays.
                float2 row=floor((at+4.1)/28.32);
                float3 lines=Dice(row+3.9);
                float2 stall=at+4.1-28.32*(row+.5);
                if (lines.y>.5h) stall=stall.yx;
                stall.y-=4.72*floor(5*lines.z-2);
                half inside=step(.45h,lines.x)*step(abs(stall.x),11.86)*step(abs(stall.y),2.5);
                UNITY_BRANCH if (inside>0)
                {
                    half paint=max(Stripe((frac(stall.x/2.36+.5)-.5)*2.36,.052,pixel)*Stripe(stall.y,2.4,pixel),Stripe(stall.y-2.4,.052,pixel));
                    paint*=(1-fill)*saturate(1.5h*blot+1.6h*grain+1.1h*Slow(at/3.7)-.45h);
                    slab=lerp(slab,half3(.6,.59,.52),.8h*paint);
                }
                // Engines drip where vehicles stand, near the closed end of a bay, and a few drove off
                // and dragged it along. The open slabs stay clean but for a rare spill.
                bool parked=inside>0;
                float lot=parked ? 2.36 : 7.3;
                float2 from=parked ? stall : at;
                float2 place=parked ? float2(floor(from.x/lot),0) : floor(from/lot);
                float3 drop=Dice(place+row*(parked ? 17 : 0)+5.1);
                UNITY_BRANCH if (drop.z>=(parked ? .42h : .84h))
                {
                    float3 shape=Dice(place+row+61.7);
                    float2 drip=parked ? float2(from.x-(place.x+.5)*lot,stall.y-.9)+.5*(drop.xy-.5) : from-(place+.25+.5*drop.xy)*lot;
                    half drag=step(.62h,shape.x);
                    float2 heading=parked ? float2(0,1) : float2(cos(6.28*shape.y),sin(6.28*shape.y));
                    float2 pull=float2(dot(drip,heading),dot(drip,float2(-heading.y,heading.x)));
                    pull.x=pull.x<0 ? pull.x/(1+drag*(2+5*shape.z)) : pull.x;
                    float reach=.1+(parked ? .32 : .55)*drop.x*drop.x;
                    float brink=length(pull)+.35*reach*fray+1.1*reach*(Slow(at*1.6+5)-.5)-reach;
                    half pool=(1-.5h*fill)*saturate(.5-brink/max(pixel,.02+.14*reach));
                    slab*=1-pool*(.3h+.3h*smoothstep(-.25*reach,-.7*reach,brink)*(1-.6h*drag*saturate(-pull.x/reach)));
                }
                // Iron: round covers and square gullies.
                UNITY_BRANCH if (more.x<.9h) return;
                float2 iron=spot-(more.zy-.5)*2.4;
                float ring=length(iron), square=max(abs(iron.x),abs(iron.y)*1.6);
                bool gully=luck.z>.5h;
                half lid=saturate(.5-((gully ? square : ring)-.33)/pixel);
                half bars=gully ? Stripe(frac(iron.x*14)-.5,.27,pixel*14) : max(Stripe(ring-.25,.018,pixel),Stripe(frac(iron.x*9)-.5,.12,pixel*9)*Stripe(frac(iron.y*9)-.5,.38,pixel*9));
                half frame=Stripe((gully ? square : ring)-.35,.028,pixel);
                slab=lerp(slab,half3(.098,.088,.077)*(1+.7h*grain)*(gully ? 1-.75h*bars : 1+.5h*bars),lid);
                slab*=1-.5h*frame;
                height+=lid*(.006*bars-.008);
                weed*=1-lid;
            }

            // A field after the plough or the seed drill. Tilts the scan of loose soil and shades its colour.
            // A plough lays 40 cm slices against each other. The long face of each is its turned side, still
            // damp and dark at the foot. The short one has crumbled until it stands at 33 degrees, which leaves
            // a ridge of 10 cm. A drill presses a row every 12.5 cm, 2 cm deep. Both run whole in 16 m.
            half3 Tilth(float2 xy, float4 span, float2 dial, half plough, inout half4 till)
            {
                // Feel for the way across a metre away. Between two pixels the survey moves in steps.
                float2 uv=(xy-.5*_Vale.xy)/_Vale.z+.5;
                float2 east=SAMPLE_TEXTURE2D_LOD(_Rails,sampler_LinearClamp,uv+float2(1/_Vale.z,0),0).ba-.5;
                float2 north=SAMPLE_TEXTURE2D_LOD(_Rails,sampler_LinearClamp,uv+float2(0,1/_Vale.z),0).ba-.5;
                float2 across=float2(dial.x*east.y-dial.y*east.x,dial.x*north.y-dial.y*north.x);
                across/=max(1e-5,length(across));
                float row=lerp(.125,.4,plough);
                float pixel=(abs(dot(span.xy,across))+abs(dot(span.zw,across)))/row;
                half lump=Slow(xy/.37);
                // The tractor wavers and clods roll off the crest, so no edge is a ruled line.
                float run=atan2(dial.y,dial.x)*(8/3.14159)/row+.5*(Slow(xy/1.7)-.5)+plough*(.5*lump-.25)+.2*till.a;
                // Slices are a few centimetres wider here, narrower there.
                float bound=round(run);
                run+=.26*(Slow(float2(bound*7.3,bound*3.1)+xy/.9)-.5)*(1-2*abs(run-bound));
                float slice=floor(run), t=run-slice;
                half share=lerp(.5h,.38h,plough);
                float middle=1-.5*share, off=abs(frac(t-middle+.5)-.5), blur=pixel+.12;
                // Average the two faces over a pixel. Their tilts cancel out before the rows get too fine to see.
                half steep=lerp(saturate(.5+(.5*share-off)/blur),share,smoothstep(.45,1,pixel));
                half high=lerp(t<1-share ? t/(1-share) : (1-t)/share,.5h,smoothstep(.35,1,pixel));
                // No slice breaks quite like its neighbour.
                half body=lerp(.16h,.25h,plough)*(.4h+.7h*Slow(float2(slice*7.3,0)+xy/1.9)+.5h*lump);
                half tilt=body*lerp(1/(1-share),-1/share,steep);
                half3 shade=Tone(1.15h*till.b)*(1+lerp(.35h,1.05h,plough)*(high-.5h))*(1-.22h*plough*(steep-share))*(1+.4h*plough*(lump-.5h));
                // Every metre or three a slice has snapped. The next piece lies a little higher or lower.
                half piece=Slow(float2(slice*5.7,slice*2.9)+xy/1.2)-.5h, seen=plough*(1-smoothstep(.25,.8,pixel));
                half snap=seen*(1-smoothstep(.02h,.055h,abs(piece)));
                shade*=(1-.5h*snap)*(1+.16h*seen*sign(piece)*(1-snap));
                till.rg-=across*tilt*(1-.8h*snap);
                // Here and there a big clod has rolled on top.
                float2 nook=floor(xy/1.3);
                float3 luck=Dice(nook+17.3);
                float2 away=xy-(nook+.25+.5*luck.xy)*1.3;
                float size=.09+.1*frac(luck.x*7), brink=length(away)*(.7+.6*Slow(xy/.11+nook))-size;
                half clod=plough*step(.62h,luck.z)*saturate(.5-brink/max(.015,pixel*row));
                till.rg=lerp(till.rg,.85h*away/size,clod);
                shade=lerp(shade*(1-.4h*plough*step(.62h,luck.z)*saturate(1-brink/.07)),Tone(1.15h*till.b+.1h)*(.85h+.4h*luck.y),clod);
                till=half4(till.rg,0,max(high,clod));
                return shade;
            }

            float4 Street(float2 xy)
            {
                float2 uv=(xy-.5*_Vale.xy)/_Vale.z+.5;
                return SAMPLE_TEXTURE2D_LOD(_Streets,sampler_LinearClamp,uv,0)*float4(8,16,16,25)-float4(3,8,8,0);
            }

            // Metres into the road from its edge, and which way that grows, in metres a metre. The survey holds one value a metre
            // in steps of 3 cm, which wobbles between two of them, so weigh sixteen by a cubic B-spline. A straight edge stays
            // exactly where it was. The card's own filter counts in 256ths of a texel, which is 4 mm here, so add them up in full.
            float4x4 Survey(float2 xy, out float2 at)
            {
                float2 texel=(xy-.5*_Vale.xy)*(_Streets_TexelSize.z/_Vale.z)+.5*_Streets_TexelSize.z-.5, low=floor(texel);
                int2 corner=int2(low)-1;
                float4x4 rows;
                [unroll] for (int i=0;i<4;i++)
                    rows[i]=float4(LOAD_TEXTURE2D(_Streets,corner+int2(0,i)).r,LOAD_TEXTURE2D(_Streets,corner+int2(1,i)).r,
                        LOAD_TEXTURE2D(_Streets,corner+int2(2,i)).r,LOAD_TEXTURE2D(_Streets,corner+int2(3,i)).r);
                at=texel-low;
                return rows;
            }

            // The same sixteen serve a place this many metres on, up to half a metre: the curve bends evenly from square to square.
            float3 Kerbline(float4x4 rows, float2 at, float2 on)
            {
                float scale=_Streets_TexelSize.z/_Vale.z;
                float2 f=at+on*scale, g=1-f;
                float2 a=g*g*g/6, b=2./3-f*f+.5*f*f*f, d=f*f*f/6, da=-.5*g*g, db=1.5*f*f-2*f, dd=.5*f*f;
                float4 across=float4(a.x,b.x,1-a.x-b.x-d.x,d.x), grows=float4(da.x,db.x,-da.x-db.x-dd.x,dd.x);
                float4 down=float4(a.y,b.y,1-a.y-b.y-d.y,d.y), climbs=float4(da.y,db.y,-da.y-db.y-dd.y,dd.y);
                float3 sum=0;
                [unroll] for (int i=0;i<4;i++)
                {
                    float value=dot(rows[i],across);
                    sum+=float3(value*down[i],dot(rows[i],grows)*down[i],value*climbs[i]);
                }
                return float3(8*sum.x-3,8*scale*sum.yz);
            }

            float3 Kerbline(float2 xy)
            {
                float2 at;
                float4x4 rows=Survey(xy,at);
                return Kerbline(rows,at,float2(0,0));
            }

            // Which way the street lies. Always a direction: the bearing of nothing is not a number.
            float2 Kerbward(float2 grows) { float size=length(grows); return size>1e-4 ? grows/size : float2(1,0); }

            // One stone in a course that follows the kerb this many metres behind it. Its joints are where the course crosses
            // the lines of a grid over the whole map. Of three grids, 60 degrees apart, it takes the one that lies most nearly
            // along it, so a stone is up to a seventh longer than the pitch. They are turned so that the bearings where two serve
            // equally well are the ones fewest streets of Foundry have (43.5 degrees and 60 on). Nothing is measured along the street, which has
            // no such measure where it meets another. Returns the place in the stone in metres, a number for the stone,
            // half its length and the grid. Moves `xy` to the middle of the stone.
            float4 Stone(inout float2 xy, float edge, float2 kerbward, float behind, float pitch, float shift)
            {
                const float Turn=PI/3, Skew=.225; // 13.5 degrees
                xy-=(behind+edge)*kerbward;
                float2 run=float2(-kerbward.y,kerbward.x);
                float heading=atan2(run.y,run.x)/Turn-Skew, grid=round(heading), low=floor(heading);
                float place, stretch;
                [loop] for (int i=0;i<2;i++)
                {
                    // Where two grids serve equally well a whole stone goes with its middle, or the pixels would each choose.
                    bool unsure=i==0 && abs(heading-low-.5)<.08;
                    float bearing=unsure ? low : grid;
                    float2 way=float2(cos((bearing+Skew)*Turn),sin((bearing+Skew)*Turn));
                    stretch=pitch/max(.5,dot(run,way));
                    place=dot(xy,way)/pitch+shift;
                    if (!unsure) break;
                    float2 middle=xy+run*(floor(place)+.5-place)*stretch;
                    float2 there=Kerbward(Kerbline(middle).yz), between=float2(cos((low+.5+Skew)*Turn),sin((low+.5+Skew)*Turn));
                    // Its course runs to the left of the dividing line, or to the right.
                    grid=low+step(0,dot(there,between));
                }
                float number=floor(place), off=(place-number-.5)*stretch;
                xy-=run*off;
                return float4(off,number,.5*stretch,grid);
            }

            // The cast cement in the survey and its weathered, grey surface. Retain the
            // aggregate and the different pours underneath the traffic film.
            static const half3 Cement=half3(.36,.342,.28), PackedSnow=half3(.6,.64,.68);
            half3 Weathered(half3 poured, half grime)
            {
                return poured*lerp(half3(1,1,1),.18h/Cement,grime);
            }

            // City paving. Small flags are laid along the kerb and fill the civic square, and the yards are cast
            // in wide bays. A flag or a bay takes one
            // colour from the atlas, so courts and lawns end on a joint and no soft stain runs across a slab.
            half Paving(float2 xy, float4 survey, float edge, float2 kerbward, float pixel, half4 ground, half4 driven, half chip, half clods, half wild,
                        inout half4 soil, inout half3 colour, inout float height)
            {
                float2 at=xy-.5*_Vale.xy, lie=float2(1,0);
                bool laid=true, pavement=edge>-2.536;
                float pitch=8./14;
                float2 cell,local,rim,heart;
                if (pavement)
                {
                    float row=floor((-edge-.25)/pitch), behind=.25+(row+.5)*pitch;
                    heart=xy;
                    float4 stone=Stone(heart,edge,kerbward,behind,pitch,.5*row);
                    heart-=.5*_Vale.xy;
                    cell=float2(stone.y+37*stone.w,row);
                    local=float2(stone.x,-edge-behind)/pitch;
                    rim=float2(stone.z,.5*pitch)/pitch-abs(local);
                }
                else
                {
                    laid=max(abs(at.x),abs(at.y))<50.2;
                    pitch=laid ? 1.18 : 4.72;
                    if (!laid && survey.r==0)
                    {
                        // A yard is cast square to its house. The dial holds that bearing times four,
                        // in whole degrees, so every texel of one yard turns alike.
                        float texel=_Vale.z*.5;
                        float2 dial=SAMPLE_TEXTURE2D_LOD(_Rails,sampler_LinearClamp,(floor(saturate(at/_Vale.z+.5)*texel)+.5)/texel,0).ba-.5;
                        float yaw=radians(round(degrees(atan2(dial.y,dial.x)*.25)));
                        if (dot(dial,dial)>.1) lie=float2(cos(yaw),sin(yaw));
                        at=float2(dot(at,lie),dot(at,float2(-lie.y,lie.x)));
                    }
                    float2 grid=at/pitch;
                    float shift=laid ? .5*floor(grid.y) : 0;
                    grid.x+=shift;
                    cell=floor(grid);
                    local=grid-cell-.5;
                    rim=.5-abs(local);
                    heart=(cell+.5-float2(shift,0))*pitch;
                    heart=heart.x*lie+heart.y*float2(-lie.y,lie.x);
                }
                float3 luck=frac(sin(dot(cell,float2(127.1,311.7))+pitch)*float3(43758.55,22578.15,19642.35));
                // Read the atlas over a whole slab. One texel would pick up its grain
                // and painted joints, and turn the square into a quilt.
                half4 face=SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,saturate(heart/_Vale.z+.5),pavement ? 2.7 : laid ? 1.8 : 3.4);
                // Two rows of flags run along every kerb, 1.4 m with the kerb itself. Whether a town lays two more is settled
                // for ten metres of street at once, or single flags would drop out where the picture is unsure.
                half paved=face.a;
                if (pavement) paved=-edge-.25<2*pitch ? 1 : step(.5h,SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,saturate(heart/_Vale.z+.5),5).a);
                // Grass beside a court must not dye the slabs along its edge.
                face.rgb=lerp(Cement*(.7h+.6h*dot(face.rgb,1)),face.rgb,smoothstep(.62h,.95h,face.a));
                // On bays this wide the atlas's stains would read as a chequerboard.
                if (!laid) face.rgb=lerp(face.rgb,Cement,.45h);
                // Flags end on a joint. A bay's edge crumbles into the grass.
                half on=laid ? step(.5h+.16h*(luck.x-.5h),paved)*step(luck.z,.985h) :
                    smoothstep(.42h,.62h,ground.a+.42h*(clods-.5h)-.16h*soil.b);
                on*=1-wild;
                UNITY_BRANCH if (on<=0) return 0;
                float gap=min(rim.x,rim.y)*pitch;
                half joint=Stripe(gap+.03*chip,lerp(.007,.02,luck.y)*(laid ? 1 : 1.1),pixel);
                half grain=clamp(driven.b,-.7h,.7h);
                half age=Slow(xy/14+9);
                // Grime holds in the low grain and washes across several bays, collecting at joints.
                half deposit=1-smoothstep(.02,.3,gap+.14*chip);
                half grime=lerp(age,1,saturate(clods*(1-driven.a)+deposit*clods));
                half value=laid ? 1+.12h*(luck.x-.5h) : .84h+.27h*luck.z;
                half3 slab=Weathered(face.rgb,grime)*value*(1-.1h*deposit*(.5h+age));
                slab*=max(.2h,1+(laid ? .5h : .36h)*grain+.9h*chip);
                half weed=Stripe(gap,.055,pixel);
                height+=on*(.01*(luck.z-.5)*(laid ? 1 : .6)-.013*joint);
                float marks=0;
                UNITY_BRANCH if (!laid) YardMarks(at,cell,local*pitch,pitch,luck,pixel,grain,chip,slab,weed,marks);
                height+=on*marks;
                // Weeds and blown dirt settle in the joints and the cracks.
                weed*=saturate(2.6h*Slow(xy/5.3+2)-.95h+.35h*age);
                slab=lerp(slab*(1-.62h*joint),_Snow>0 ? PackedSnow : half3(.105,.112,.05)*(1+1.4h*soil.b),.8h*weed);
                // The wind sweeps last year's leaves against the kerb.
                float2 leaf=floor(xy/.17);
                float3 fall=Dice(leaf);
                half drift=smoothstep(-1.7,-.35,edge)*smoothstep(.42h,.8h,Slow(xy/2.9+17));
                half litter=step(1-.5h*drift,fall.z)*saturate(.5-(length((xy/.17-leaf-.5-.3*(fall.xy-.5))*float2(1,1+fall.x))-.3)*.17/pixel);
                slab=lerp(slab,lerp(half3(.21,.105,.035),half3(.32,.22,.075),fall.x)*(.7h+.6h*fall.y),.85h*litter);
                colour=lerp(colour,slab,on);
                half4 top=half4(.3h*driven.rg+(laid ? .07h : .012h)*(luck.xy-.5h),0,.5h);
                soil=lerp(soil,top,on);
                height+=on*.01*weed;
                return on;
            }

            // The same with this much of it under sand or snow.
            half Paving(half buried, float2 xy, float4 survey, float edge, float2 kerbward, float pixel, half4 ground, half4 driven, half chip, half clods, half wild,
                        inout half4 soil, inout half3 colour, inout float height)
            {
                UNITY_BRANCH if (buried>=1) return 0;
                half3 over=colour;
                half on=Paving(xy,survey,edge,kerbward,pixel,ground,driven,chip,clods,wild,soil,colour,height);
                colour=lerp(colour,over,buried);
                height*=1-buried;
                return on*(1-buried);
            }

            // One for a side street, none for a main road. Half the width of the street in metres tells which it is. Where two streets meet, their sides are counted from
            // different middles, so ask the four squares of the survey one by one and blend the answers, never the sides.
            half Quiet(float2 xy)
            {
                float2 middle=xy-.5*_Vale.xy;
                // Past the survey the far picture's tone tells: red over blue is 1.43 on a main road and 1.74 on a side street.
                UNITY_BRANCH if (max(abs(middle.x),abs(middle.y))>.5*_Vale.z-2)
                {
                    half3 tone=SAMPLE_TEXTURE2D_LOD(_Beyond,sampler_LinearClamp,middle/_Country+.5,0).rgb;
                    return smoothstep(1.48h,1.69h,tone.r/max(.01h,tone.b));
                }
                float2 texel=middle*(_Streets_TexelSize.z/_Vale.z)+.5*_Streets_TexelSize.z-.5, low=floor(texel), at=texel-low;
                float4 width;
                [unroll] for (int i=0;i<4;i++)
                {
                    float2 square=LOAD_TEXTURE2D(_Streets,int2(low)+int2(i&1,i>>1)).rg*float2(8,16)-float2(3,8);
                    width[i]=square.x+abs(square.y);
                }
                half4 quiet=1-smoothstep(3.2h,4.8h,width);
                return lerp(lerp(quiet.x,quiet.y,at.x),lerp(quiet.z,quiet.w,at.x),at.y);
            }

            // Where cars drive, lane by lane and turn by turn (`traffic` in Art/ground.py). Past the survey a street is as clean as
            // its kind is on average inside, this far from the kerb.
            half Swept(float2 xy, float edge, half quiet, float pixel)
            {
                half lanes=SAMPLE_TEXTURE2D_LOD(_Traffic,sampler_LinearClamp,xy*_TrafficUV,log2(max(1,2*pixel))).r;
                float2 past=max(-xy,xy-_Vale.xy);
                half foot=saturate(1-.5*edge);
                return lerp(lanes,lerp(.71h,.3h,quiet)*(1-.6h*foot*foot),saturate(max(past.x,past.y)/6));
            }

            // Dust on a street in dry country. Wheels blow it off the lanes they run in, so it lies thin between them and nearly
            // everywhere in a lane where a car comes by a few times an hour. What the wind brings lies thick along the kerb and
            // thins out from there. Cracks keep it longest. It fills the pores first: the heads of the stones stay bare.
            half StreetDust(float2 xy, float edge, half swept, half chip, half fault, half tongue, half ragged)
            {
                half lumps=.55h*Slow(xy/1.7+5)+.45h*Slow(xy/.4+3);
                half thin=pow(saturate(1.25h*(.93h-swept))+1e-4h,1.2h)*(.55h+.9h*lumps);
                half drift=(1-swept*swept)*saturate(1.1-edge/(.4+3.2*tongue*tongue));
                // Grains laid at random cover 1-exp(-n) of the ground when n of them lie on each spot, so the edge thins out.
                half thick=1-exp(-2.5h*max(0,drift+.1h-ragged*lumps));
                half filled=.6h*saturate(-2.2h*fault-.25h);
                return saturate(max(max(.8h*thin,.9h*thick),filled)-1.35h*chip*(1-.6h*thick));
            }

            // Where a street was dug up and closed again: holes cut square along it, and now and then a pipe trench right
            // across. How much of the pixel, how much of it is the sealed joint, and how pale the filling is.
            half3 Mended(float2 xy, float2 along, float pixel)
            {
                float2 cell=floor(xy/9), field=floor(xy/48);
                float3 luck=Dice(cell), more=Dice(cell+71), pipe=Dice(field+13);
                float2 at=xy-(cell+.5+.25*(luck.xy-.5))*9;
                at=abs(float2(dot(at,along),at.y*along.x-at.x*along.y))-float2(.4,.3)-float2(1.9,1)*more.xy*more.xy;
                float hole=luck.z<.5h ? max(at.x,at.y) : 9;
                at=xy-(field+.5+.3*(pipe.xy-.5))*48;
                at=abs(float2(dot(at,along),at.y*along.x-at.x*along.y))-float2(.32,15);
                float trench=pipe.z<.7h ? max(at.x,at.y) : 9;
                return half3(saturate(.5-min(hole,trench)/pixel),Stripe(min(hole,trench),.03,pixel),trench<hole ? pipe.x : more.z);
            }
            static const half3 StreetSand=half3(.5,.395,.27);

            half3 RoadPaint(float4 street, half quiet, float pixel, half wear, half3 tar)
            {
                float edge=street.x, side=street.y, phase=abs(street.z), approach=street.w;
                float halfWidth=edge+abs(side);
                half arterial=step(3.35,halfWidth);
                half lines=smoothstep(12.8,14,approach)*(1-smoothstep(21,23,approach));
                if (_DryCity>0) lines*=1-quiet; // nobody paints a side street
                half dash=Stripe(side,.087,pixel)*Stripe(phase-4,1.34,pixel)*lines;
                half white=arterial*Stripe(edge-.43,.071,pixel)*lines;
                // Crossing, stop bar and arrow on the approaching side of the road.
                float incoming=-side*sign(street.z);
                float u=abs(incoming-halfWidth*.5), v=approach-15;
                white+=Stripe(frac(side/.86)-.5,.248,pixel/.86)*Stripe(approach-9.4,1.42,pixel);
                white+=Stripe(approach-12.2,.176,pixel)*step(.25,incoming);
                white+=arterial*max(Stripe(u,.115,pixel)*Stripe(v-1.6,1.48,pixel),
                                Stripe(u-.53*v,.125,pixel)*Stripe(v-.6,.6,pixel));
                white=saturate(white)*smoothstep(.17,.3,edge)*(1-dash);
                half3 paint=lerp(half3(.66,.65,.53),half3(.76,.415,.066),arterial*dash);
                return lerp(tar,paint,saturate(white+dash)*wear);
            }

            // A kerb stands 12.5 cm above the gutter and drops to 6 mm at a crossing. The mesh is flat, so follow the line of
            // sight: it meets the raised pavement first, or passes in front of it and meets the upright face, or reaches the
            // road. Moves `xy` to the place seen. Returns how much of the pixel is face, its foot at one, and the kerb's shadow.
            half3 Kerb(inout float2 xy, inout float4 street, inout float2 kerbward, float pixel, float3 eye, float3 ray, half whole, inout half3 riser)
            {
                float2 at;
                float4x4 rows=Survey(xy,at);
                float3 near=Kerbline(rows,at,float2(0,0));
                float edge=street.x=near.x;
                kerbward=Kerbward(near.yz);
                half low=1-smoothstep(1.5h,2.2h,abs(street.w-9.4));
                float rise=.125*(1-.95h*low)*whole*smoothstep(-2.7,-1.4,edge);
                float2 lift=rise*eye.xz/max(.2,eye.y), beam=rise*ray.xz/max(.08,ray.y);
                float3 beyond=near;
                UNITY_BRANCH if (edge<length(lift)+pixel) beyond=Kerbline(rows,at,lift);
                float over=beyond.x;
                if (over<=0)
                {
                    xy+=lift;
                    street=Street(xy);
                    street.x=over;
                    kerbward=Kerbward(beyond.yz);
                    return 0;
                }
                half shadow=0;
                UNITY_BRANCH if (edge>0 && edge<length(beam)+pixel)
                {
                    // A low sun throws it further than that.
                    float lit;
                    UNITY_BRANCH if (dot(beam,beam)<.25) lit=Kerbline(rows,at,beam).x;
                    else lit=Kerbline(xy+beam).x;
                    shadow=saturate(.5-lit/(pixel+.012));
                }
                half face=saturate(.5-edge/pixel);
                if (face>0) riser=half3(kerbward.x,.001h,kerbward.y);
                return half3(face,saturate(over/max(.002,over-edge)),shadow);
            }

            void DrivenSand(float2 xy, float wheel, float edge, float pixel, half wash, half bed, half open,
                            half4 driven, half4 scree, half3 dust, inout half4 soil, inout half3 colour, inout float height)
            {
                half rut=Stripe(wheel,.23,pixel+.12)*bed*open*saturate(.35h+1.4h*Slow(xy/6.3+3));
                half lip=Stripe(wheel-.4,.13,pixel+.18)*bed*open;
                // The stones it throws aside pile up along both edges.
                half bank=Stripe(edge+.55+1.7*wash,.45,pixel+.5)*open*saturate(1.9h*Slow(xy/3.7+9)-.35h);
                soil=lerp(soil,driven,bed);
                soil=lerp(soil,scree*half4(1.5h,1.5h,1,1),.85h*bank);
                soil.rg*=1-.4h*rut;
                colour=lerp(colour,dust*1.05h*Tone(.7h*driven.b),.92h*bed);
                colour*=lerp(1,half3(.9,.87,.84)*Tone(1.8h*scree.b),bank);
                colour*=1+.09h*lip-half3(.3,.33,.36)*rut;
                height+=.05*lip+.1*bank-.085*rut;
            }

            void StreetSurface(float2 xy, float4 street, float4 bearing, float2 kerbward, float pixel, half chip, half wash,
                               half4 driven, half4 scree, half4 chips, half3 dust, inout half4 soil, inout half3 colour, inout float height, out half hollow, out half tarmac)
            {
                float edge=street.x, side=abs(street.y), along=abs(street.z);
                hollow=0;
                tarmac=0;
                float2 offset=xy-.5*_Vale.xy;
                float2 court=offset/120;
                half market=0;
                UNITY_BRANCH if (_Urban==0 && max(abs(court.x),abs(court.y))<.5)
                {
                    // The stone and sand meet where the two baked heights cross.
                    // Filter the coverage with the relief so the joints stay put.
                    half4 grit=SAMPLE_TEXTURE2D_LOD(_Market,sampler_LinearClamp,court+.5,log2(max(1,pixel*_Market_TexelSize.z/120)));
                    half3 dry=half3(.52,.38,.244), roadSand=half3(.35,.232,.142);
                    half3 sand=lerp(dry,roadSand,grit.b);
                    // How far the market's sand reaches and where slabs lie bare on it (red_salt.py).
                    market=saturate(2*grit.a);
                    half exposed=saturate(2*grit.a-1);
                    // Road dust settles in the low, worn faces of the limestone, leaving high edges bare.
                    half3 stone=lerp(roadSand,half3(.592,.437,.289),grit.g);
                    half3 bed=lerp(sand,stone,exposed);
                    half grain=1.27h*(grit.r-.5h)+.43h*chip+.088h*wash;
                    colour=lerp(colour,lerp(bed,colour,.23h)*max(.18h,1+grain),market);
                    height+=market*(.14*(grit.g-.5)+.013*chip);
                    soil.rg*=1-.75h*market;
                    hollow=market*(.53h-grit.g)*.79h;
                    if (market>=1) return;
                }
                UNITY_BRANCH if (edge<lerp(-2.7,-.85,_Urban)) return;
                if (_Urban>0)
                {
                    float2 uv=float2(.048*xy.x+.019*xy.y,.048*xy.y-.019*xy.x);
                    half2 worn=SAMPLE_TEXTURE2D_LOD(_Asphalt,sampler_LinearRepeat,uv,log2(max(1,53*pixel))).rg;
                    half fault=worn.r-.5h;
                    half aged=lerp(.10h,.15h,saturate(.5h+wash));
                    half quiet=.3h, sealed=0;
                    if (_DryCity>0) quiet=Quiet(xy);
                    half swept=Swept(xy,edge,quiet,pixel), wheel=(_DryCity>0 ? 1.75h : 1)*smoothstep(.55h,.85h,swept);
                    if (_DryCity>0)
                    {
                        driven.b=2*worn.g-1;
                        half3 mended=Mended(xy,bearing.zw*rsqrt(max(1e-6,dot(bearing.zw,bearing.zw))),pixel);
                        fault*=1-mended.x;
                        aged*=1+mended.x*(.75h*mended.z-.5h);
                        sealed=.5h*mended.y;
                    }
                    // Cracks, repairs and the polished wheel lanes show. The half-metre clouds of the photograph are mostly its light.
                    half3 tar=half3(aged,aged,aged)*(1+1.15h*fault)*(1+.4h*clamp(driven.b,-.8h,.8h))*(1+chips.b)*(1-.2h*wheel)*(1-sealed);
                    half wear=saturate(.77h+chip+1.85h*fault+.38h*wash);
                    tar=RoadPaint(street,quiet,pixel,wear,max(.015h,tar));
                    // Channels collect grime. The kerb casts its own shadow. Interrupt the cast kerb at each crossing.
                    half gutter=Stripe(edge-.095,.145,pixel);
                    half kerb=Stripe(edge+.138,.116,pixel)*(1-.5h*Stripe(street.w-9.4,1.6,pixel));
                    half gap=0, drain=0;
                    UNITY_BRANCH if (abs(edge)<.4)
                    {
                        // Kerb stones are a yard long. A gully comes every 16 to 18 m.
                        float2 at=xy, mouth=xy;
                        float4 stone=Stone(at,edge,kerbward,.138,.914,0);
                        gap=Stripe(stone.z-abs(stone.x),.019,pixel);
                        float reach=Stone(mouth,edge,kerbward,-.196,16,0).x;
                        drain=Stripe(edge-.196,.15,pixel)*Stripe(reach,.32,pixel)*smoothstep(.04h,.22h,wash);
                        drain*=.57h+.33h*Stripe(frac(reach*11)-.5,.24,pixel*11);
                    }
                    tar*=1-.2h*gutter;
                    tar=lerp(tar,Weathered(Cement,1)*(1+.64h*chip)*(1-.55h*gap),kerb);
                    tar*=1-drain;
                    half lies=0;
                    if (_DryCity>0 || _Snow>0)
                    {
                        // Snow lies like sand: thick along the kerb, pressed thin between the wheels, gone where they run. It sticks
                        // together, so its bank is less ragged.
                        lies=StreetDust(xy,edge,swept,chip,fault,wash+.5h,_Snow>0 ? .45h : .8h);
                        tar=lerp(tar,(_Snow>0 ? PackedSnow : StreetSand)*(1+.55h*chip)*(1+.3h*wash),lies*(1-.45h*kerb));
                        fault*=1-lies;
                    }
                    half mask=smoothstep(-.32-pixel,-.22+pixel,edge+.09*chip);
                    tarmac=mask*(1-lies); // what sand or snow covers doesn't shine
                    colour=lerp(colour,tar,mask);
                    soil.rg=lerp(soil.rg,.3h*driven.rg+chips.rg,mask);
                    height=lerp(height,.011*chip+.032*fault-.018*gutter-.008*wheel-.013*gap*kerb-.02*drain,mask);
                }
                else
                {
                    // Traffic presses the sand into a pale strip. Its colour comes from the ground
                    // picture, so it turns brown over the salt. Lay the driven scan along the road, so its tyre marks follow each bend. Where two roads meet
                    // their marks cross in every direction instead.
                    half open=saturate(street.w/25)*(1-market);
                    half4 rolled=SAMPLE_TEXTURE2D_LOD(_Tracks,sampler_Floor,float2(street.y,along)/15+float2(.53,.1),log2(max(1,137*pixel)))*2-1;
                    rolled.rg=bearing.xy*rolled.r+bearing.zw*(street.z<0 ? -rolled.g : rolled.g);
                    // The survey turns round every 16 m. The marks cross there too instead of smearing over the fold.
                    driven=lerp(driven,rolled,open*(1-smoothstep(6.4,7.4,along+.7*wash)));
                    half bed=smoothstep(-.9h,.5h,edge+1.7*wash)*(1-market);
                    bed=saturate(bed+bed*(1-bed)*(driven.a-soil.a)*3);
                    half stray=Slow(xy/21)-.5h;
                    float wheel=abs(abs(street.y+1.6*stray+.15*wash)-.93);
                    DrivenSand(xy,wheel,edge,pixel,wash,bed,open,driven,scree,dust,soil,colour,height);
                }
            }

            // An abandoned standard-gauge line. Its sleepers rot into the ballast and weeds
            // close over it. Where a road crosses, only the rail heads and their slots show.
            void Track(float2 xy, float4 survey, float road, float pixel, half4 stones, half clods, half keep,
                       inout half4 soil, inout half3 colour, inout float height, inout half2 paved)
            {
                // Metres inside the bed, metres across it, and a dial that turns once in sixteen metres.
                float4 rail=survey*float4(8,4,2,2)-float4(3+8.0/255,2,1,1);
                UNITY_BRANCH if (rail.x*keep<=-.4 || keep<=0) return;
                half open=keep*(1-smoothstep(-.5,.1,road));
                // Under snow the line is one long low ridge. Wind keeps its crown thin, so sleepers and ballast show through a little
                // all along it, more here and less there, and both rails run on without a break.
                half rough=Slow(xy/1.3), patch=Slow(xy/(_Snow>0 ? 9.3 : 2.7)+11);
                half growth=_Snow>0 ? .68h+.24h*smoothstep(.2h,.8h,patch)+.08h*rough : smoothstep(.45h,.75h,patch+.3h*(clods-.5h));
                half bed=open*smoothstep(-.35,.35,rail.x+.7*(rough-.5))*(1-(_Snow>0 ? 1 : .75h)*growth);
                colour=lerp(colour,half3(.19,.168,.146)*Tone(1.4h*stones.b),bed);
                soil=lerp(soil,half4(1.3h*stones.rg,0,stones.a),bed);
                height+=.06*bed;
                paved*=1-bed; // Loose ballast doesn't shine as the paving under it did.
                // Between two tracks the coordinates swing across. Only the bed itself is true.
                half bound=smoothstep(.3,.6,rail.x);
                float along=atan2(rail.w,rail.z)*2.54648;
                half sleeper=open*bound*Stripe((frac(along*1.625+.5)-.5)/1.625,.12,pixel)*Stripe(rail.y,1.28,pixel)*(1-growth);
                colour=lerp(colour,half3(.1,.078,.058)*(1+.8h*stones.r),sleeper);
                height+=.05*sleeper;
                float head=abs(rail.y)-.753;
                colour*=1-.45h*open*bound*Stripe(head,.12,pixel+.04);
                half steel=keep*bound*Stripe(head,.036,pixel);
                colour=lerp(colour,lerp(half3(.12,.07,.043),half3(.2,.172,.15),Stripe(head,.018,pixel))*(1+.5h*stones.b),steel);
                height+=.13*steel*open;
                half slot=(keep-open)*bound*Stripe(abs(rail.y)-.69,.028,pixel);
                colour*=1-.55h*slot;
                height-=.02*slot;
            }

            Varyings Vert(float3 position : POSITION, half3 normal : NORMAL, half4 mask : COLOR)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                // Refined edges carry the original triangle's interpolated normal.
                o.normal = TransformObjectToWorldNormal(normal,false);
                o.dirtFog = half3(mask.r, saturate(ClearAir(o.world)), mask.g);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 xy = i.world.xz;
                float2 uv = saturate((xy-.5*_Vale.xy)/_Vale.z+.5);
                // All four pixels must agree on the footprint even when only one samples a layer.
                float4 span=float4(ddx(xy),ddy(xy));
                float2 across=ddx(uv), along=ddy(uv);
                float stepSize=max(fwidth(i.world.y),.001);
                // Keep relief until a pixel spans the road ruts, and the street
                // survey until the map's own texels resolve the same detail.
                float radius=FrameRadius(-TransformWorldToView(i.world).z);
                float footprint=radius/_ScaledScreenParams.y;
                half distant = smoothstep(.16,.33,footprint);
                half reliefWeight = 1-smoothstep(.04,.31,footprint);
                half3 albedo = 0;
                half3 grade = normalize(i.normal);
                half3 n = grade;
                // Scatter of slope measured on the ground scans: sand or earth with its pebbles LooseSlopes, ploughed soil .48, asphalt .1.
                // Standing grass is steeper than its scan, set to .4.
                half afar=lerp(LooseSlopes,.4h,_Urban), spread=afar;
                half dug = smoothstep(_CutBlend.x,_CutBlend.y,i.dirtFog.x);
                // Close in, the atlas only tints the scans. Its painted grain would smear.
                float texel=log2(footprint*_BaseMap_TexelSize.z/_Vale.z);
                half4 ground = SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,uv,max(texel,1.6*(1-_Urban)*(1-distant)));
                // Past the border the land has its own picture. Alpha is the distance to
                // the road's edge, so a road stays sharp however coarse the picture is.
                float2 middle=xy-.5*_Vale.xy;
                float past=length(max(abs(middle)-.5*_Vale.xy,0)), lane=-8;
                half wild=smoothstep(1,16,past);
                UNITY_BRANCH if (past>0)
                {
                    float4 land=SAMPLE_TEXTURE2D_LOD(_Beyond,sampler_LinearClamp,middle/_Country+.5,0);
                    lane=16*land.a-8;
                    ground=lerp(ground,half4(land.rgb,saturate(lane+.5)),wild);
                }
                half3 kerb=0, riser=half3(0,1,0);
                half shelled=i.dirtFog.z, hole=smoothstep(.2h,.55h,shelled);
                // Nobody paves a bank. The steepest street there is climbs 35 cm a metre; past that the slope keeps its turf.
                half bank=0;
                UNITY_BRANCH if (_Urban*ground.a>0) bank=ground.a*smoothstep(.31,.39,length(i.normal.xz)/max(.1,i.normal.y))*(1-dug)*saturate(1-4*shelled);
                UNITY_BRANCH if (bank>0) ground=lerp(ground,half4(_Snow>0 ? half3(.77,.83,.87) : half3(.18,.174,.105),0),bank);
                // A river lays silt on the bank it floods: no bedrock, no pebbles, one brown mud that cracks as it dries.
                half shore=0;
                UNITY_BRANCH if (_Snow==0 && _WaterLevel!=0 && i.world.y<_WaterLevel+2.6)
                    shore=(1-smoothstep(1.2,2.1,i.world.y-_WaterLevel+.7*(Slow(xy/4.1)-.5)+.25*(Slow(xy/.7+9)-.5)))*(1-hole)*(1-dug)*(1-_Urban*ground.a);
                float relief=0;
                half2 paved=0; // shares of the pixel where tarmac and concrete lie open
                float4 street=0;
                if (distant<1) street=Street(xy);
                float4 bearing=float4(Gradient(xy,street.y),Gradient(xy,street.z));
                if (distant < 1)
                {
                    UNITY_BRANCH if (street.x>-2.7)
                    {
                        bearing/=float4(max(1,length(bearing.xy)).xx,max(1,length(bearing.zw)).xx);
                    }
                    else bearing=0;
                    float2 kerbward=float2(1,0);
                    float pixel=max(.001,.5*(length(span.xy)+length(span.zw)));
                    // The street survey ends here. The road itself runs on, unmarked.
                    if (past>29)
                        street=float4(lane,8,4,22.9*_Urban);
                    UNITY_BRANCH if (_Urban>0 && past<=29 && street.x>-2.7 && street.x<1)
                        kerb=Kerb(xy,street,kerbward,pixel,GetWorldSpaceNormalizeViewDir(i.world),_MainLightPosition.xyz,(1-hole)*(1-dug),riser);
                    half4 cover=SAMPLE_TEXTURE2D_GRAD(_Cover,sampler_BaseMap,uv,across,along);
                    half gravel=lerp(cover.r,.22h,wild);
                    half clods=Slow(xy/3.1), turn=Slow(xy/11);
                    float4 survey=0;
                    if (_Urban>0 && _DryCity==0) survey=SAMPLE_TEXTURE2D_LOD(_Rails,sampler_LinearClamp,uv,0);
                    // Stone chips of 8 to 16 mm show in tarmac and concrete, pebbles in the sand. Only streets with their
                    // pavements, the civic square and yards have chips, and where these lie whole no pebble shows. Tarmac
                    // hides all that lies below it. What can't be seen isn't read. Shells and rails open the paving again.
                    bool whole=_Urban>0 && past<=0 && shelled<=0 && i.dirtFog.x<=0 && survey.r<.3;
                    half poured=ground.a+.42h*clods; // Paving: a yard's concrete starts at .63 and is whole at .83, give or take .16 for the soil
                    bool civic=_Snow==0 && _DryCity==0 && max(abs(middle.x),abs(middle.y))<52;
                    bool tarred=whole && street.x>max(.1,pixel-.2);
                    half4 chips=0, bare=0;
                    UNITY_BRANCH if (_Urban>0 && (street.x>-2.7 || poured>.42h || civic)) chips=Scan(_Grit,xy/4,span/4,clods,GritApart);
                    // Up close the wide scans run out of detail before the lens does.
                    half close=1-smoothstep(9,34,radius), stones=close*(1-shore);
                    // A dug wall is soil, however steep.
                    half steep=smoothstep(.016h,.085h,1-grade.y+.035h*(turn-.5h))*(1-ground.a)*saturate(1-8*i.dirtFog.x);
                    // Pavements are laid over the rock, not round it.
                    if (_Urban>0 && street.x>-2.536) steep*=max(bank,wild);
                    half4 soil=0;
                    half turf=0, breaks=0;
                    bool green=_Urban>0 && _DryCity==0;
                    half3 sward=ground.rgb;
                    UNITY_BRANCH if (green && !tarred)
                    {
                        // Alpha is the share of turf. Its own bald patches show earth and gravel.
                        soil=Scan(_Floor,xy/15,span/15,turn,TurfApart);
                        turf=_Snow>0 ? 1 : saturate(.5h+.5h*soil.a-.6h*gravel+.3h*(clods-.5h));
                        if (_Snow>0)
                        {
                            // Low drifts with fine granular relief, never the colour of summer blades.
                            soil.rg*=.28h;
                            soil.b*=.35h;
                            UNITY_BRANCH if (close>0)
                                soil.rgb+=close*.36h*Scan(_Grit,xy/2,span/2,clods,GritApart).rgb;
                        }
                        else if (close>0)
                        {
                            // Single blades. They fray the edge of each bald patch, and
                            // living green stands among last year's straw.
                            half4 blades=close*Scan(_Grass,xy/3,span/3,clods,TurfApart);
                            turf=saturate(turf+1.6h*turf*(1-turf)*blades.a);
                            sward*=lerp(half3(1.2,1.06,1),half3(.82,.96,.8),saturate(.5h+.7h*blades.a));
                            soil.b=(1-.4h*close)*soil.b+1.3h*blades.b;
                            soil.rg=(1-.3h*close)*soil.rg+1.5h*blades.rg;
                        }
                    }
                    // Keep broad plates together. Only expose the streaked dirt in breaks.
                    else if (!tarred) breaks=(1-.75h*smoothstep(55,150,radius))*smoothstep(.58h,.81h,Slow(xy/17+7));
                    // Bare earth and loose stones lie under turf and unbroken sand and are read only where they come through.
                    bool opens=i.dirtFog.x>0 || shelled>0 || steep>0 || survey.r>.3;
                    bool gravelly=green ? gravel>.44h || turf<1 : gravel>.005h || stones>0 ||
                        _Urban==0 && (street.x>-2.7 || max(abs(middle.x),abs(middle.y))<60);
                    half4 scree=chips;
                    const float pebbleSpan=4;
                    UNITY_BRANCH if ((opens || gravelly) && (!whole || !(street.x>-2.5 || poured>.95h || civic))) scree=Scan(_Scree,xy/pebbleSpan,span/pebbleSpan,clods,ScreeApart);
                    UNITY_BRANCH if (!tarred && (opens || (green ? turf<1 : breaks>0 || ground.a>.02h))) bare=Scan(_Crust,xy/15,span/15,turn,CrustApart);
                    // Tarmac is photographed from above, 15 mm to a texel. Closer than that its speckle would swell to pale
                    // blots, so step down a level or two and leave the grain to the stone chips.
                    float swell=_Urban*max(0,-6.09-log2(pixel));
                    half4 worn=0;
                    // Only roads, trodden earth and paving show what was driven over them.
                    UNITY_BRANCH if (street.x>-2.7 || ground.a>0 || civic)
                    {
                        float pitch=lerp(15,30,_Urban);
                        float4 tread=span*(exp2(swell+min(2,swell))/pitch);
                        worn=Scan(_Tracks,xy/pitch,tread,turn,lerp(TracksApart,TarmacApart,_Urban));
                    }
                    half chip=.22h*(_Urban>0 ? chips.b : scree.b);
                    half concrete=0;
                    UNITY_BRANCH if (tarred) albedo=0;
                    else if (green)
                    {
                        // Nothing grows on a gravel path. The survey is .65 at its edge and falls .8 a metre.
                        half path=smoothstep(-.04h-.4h*pixel,.04h+.4h*pixel,gravel-.65h+.1h*(scree.a-.5h));
                        turf*=1-path;
                        albedo=sward*Tone(soil.b);
                        soil.a=0;
                        UNITY_BRANCH if (turf<1)
                        {
                            albedo=lerp(lerp(half3(.225,.19,.14)*Tone(.8h*bare.b),ground.rgb*Tone(scree.b),path),albedo,turf);
                            soil=lerp(lerp(bare,scree,path),soil,turf);
                        }
                        spread=lerp(LooseSlopes,.4h,turf);
                        stones*=(1-turf)*(1-smoothstep(.42h,.62h,ground.a));
                        UNITY_BRANCH if (survey.r==0 && abs(survey.g-.5)>.04)
                        {
                            // Off the rail bed, the dial turns once in sixteen metres across the strips.
                            half plough=step(.5,survey.g);
                            half worked=smoothstep(.04,.46,abs(survey.g-.5))*(1-wild);
                            float pitch=lerp(2,4.6,plough);
                            half4 till=Scan(_Till,xy/pitch,span/pitch,clods,TurfApart);
                            albedo=lerp(albedo,ground.rgb*Tilth(xy,span,survey.ba-.5,plough,till),worked);
                            soil=lerp(soil,till,worked);
                            spread=lerp(spread,.48h,worked);
                            gravel=max(gravel,worked*plough);
                        }
                        // Turf and dirt have no slab to lay: a yard's concrete starts at .63, give or take .16 for the soil.
                        else if (street.x<1 && (street.x>-2.536 || civic || poured>.47h))
                        {
                            // People tread a path along the kerb. Behind it the snow of the field lies over the flags, a metre from the kerb, more or less.
                            half buried=_Snow>0 && street.x>-2.536 ? smoothstep(-.2h,.3h,-street.x-1.05+1.1h*(Slow(xy/3.7+11)-.5h)+.25h*(Slow(xy/.9)-.5h)) : 0;
                            concrete=Paving(buried,xy,survey,street.x,kerbward,pixel,ground,worn,chip,clods,max(wild,bank),soil,albedo,relief);
                        }
                    }
                    else
                    {
                        // Cracked mud, stony pan and drifted sand take turns, so a wide
                        // view never settles into one repeating pattern.
                        half drift=smoothstep(.5h,.78h,Slow(xy/33+5)+.12h*(clods-.5h));
                        // On driven sand use the crossroads scan for the surface itself.
                        // Keep the pan's blend threshold and sample count at the boundary.
                        UNITY_BRANCH if (cover.b>.11h)
                            soil=Scan(_WheelScan,xy/15,span/15,turn,PanApart);
                        else soil=Scan(_Floor,xy/23+.31,span/23,turn,PanApart);
                        soil=Settle(soil,bare,breaks);
                        soil=Settle(soil,scree,.85h*gravel);
                        soil.rgb*=1-.6h*drift*(1-cover.g);
                        soil=Settle(soil,worn,.9h*ground.a);
                        albedo=ground.rgb*Tone(soil.b)*lerp(1,half3(1.13,1.12,1.09),drift);
                        // Fade the finer sand between pebbles as a pixel spans one to two scree texels.
                        half grain=stones*(1-smoothstep(1,2,2*footprint*_Scree_TexelSize.z/pebbleSpan));
                        UNITY_BRANCH if (grain>0)
                            Grain(grain,Scan(_Crust,xy/pebbleSpan,span/pebbleSpan,clods,CrustApart).rgb,soil,albedo);
                        // Resolve the crust lip from coverage. Only its colour changes:
                        // the filtered alpha still drives relief, tracks and rain.
                        UNITY_BRANCH if (ground.a>.02h || pixel>.3)
                        {
                            half lip=ground.a-(.16h*bare.a+.12h*soil.a)*reliefWeight;
                            half width=.075h+.55h*pixel;
                            half mud=smoothstep(.5h-width,.5h+width,lip);
                            half rim=saturate(1-5*abs(lip-.37h))*(1-mud);
                            half verge=smoothstep(.68h,1.85h,-street.x)*(1-wild);
                            albedo*=1+verge*(.25h*(ground.a-mud)+.025h*rim);
                        }
                        if (_DryCity>0 && street.x<1 && street.x>-2.536)
                        {
                            // Sand and builders' rubble bury most of a pavement, all but the kerb in a side street.
                            half buried=saturate(lerp(.55h,.95h,Quiet(xy))+1.3h*(Slow(xy/3.7+11)-.5h)-1.5h*chip);
                            concrete=Paving(buried,xy,survey,street.x,kerbward,pixel,ground,worn,chip,clods,wild,soil,albedo,relief);
                        }
                    }
                    UNITY_BRANCH if (steep>0)
                    {
                        half4 ledge=Outcrop(xy,span,turn);
                        // The slip face of a dune and a garden's bank are as steep as a ledge, but they are sand and turf.
                        // The survey knows where rock is bare.
                        steep*=max(wild,smoothstep(.25h,.55h,gravel+.3h*bare.a))*(1-shore);
                        // Sand fills the rock from below. The flatter the ground, the higher it stands.
                        half stand=ledge.a+.16h*scree.a+.1h*bare.a-lerp(1.15h,.1h,steep);
                        half rock=smoothstep(-.05h-pixel,.05h+pixel,stand);
                        // Rubble lies between the slabs, darker where it is tucked under one.
                        albedo*=1+steep*(.75h*scree.b-.3h*smoothstep(-.3h,0,stand))*(1-rock);
                        soil.rg+=.7h*steep*scree.rg;
                        half3 stone=Sandstone(ground.rgb,_Urban);
                        albedo=lerp(albedo,stone*Tone(ledge.b),rock);
                        soil=lerp(soil,half4(ledge.rgb,.8h),rock);
                    }
                    Grain(stones,scree.rgb,soil,albedo);
                    // Debris caught just above the flood line breaks up the dry bank.
                    UNITY_BRANCH if (_WaterLevel!=0 && i.world.y<_WaterLevel+3.5 && street.x<0)
                    {
                        half rise=i.world.y-_WaterLevel;
                        half ridge=saturate(1-abs(rise-2.45h+.8h*(turn-.5h)));
                        half drift=smoothstep(.35h,.83h,clods+.55h*scree.a+.22h*soil.b);
                        half loose=(2.0h/3.0h)*drift*ridge*(1-shore)*(1-ground.a)*smoothstep(0,2,-street.x);
                        albedo*=1-loose*(.48h-.7h*scree.b);
                        soil.rg+=loose*scree.rg;
                    }
                    // Keep the local soil. Pressure deepens its tone, beds down stones and
                    // scuffs a lighter path between the high points. The road takes over at its verge.
                    UNITY_BRANCH if (cover.g+cover.b>0 || cover.a<1)
                    {
                        half reach=smoothstep(-.25h,1.8h,-street.x);
                        half grain=soil.a+.5h*scree.a;
                        half yard=saturate(cover.g*(1+grain))*reach;
                        yard*=1-concrete*saturate(clods+2*chip+.5h*worn.b);
                        half dust=1-cover.a;
                        half path=smoothstep(.08h,.67h,dust-.65h*dust*grain)*reach;
                        albedo*=1-.4h*yard+(.39h-.13h*yard)*path;
                        soil.rg*=1-.4h*yard;
                        relief-=.025*path;
                        UNITY_BRANCH if (cover.b>0)
                        {
                            float wheel=max(0,(1-cover.b)*1.85+.22*grain);
                            float edge=1.22-wheel;
                            half bed=smoothstep(-.9h,.5h,edge+1.7*(clods-.5h))*reach;
                            // A tyre rubs dust into concrete without digging through slab joints.
                            if (concrete>.5h)
                                albedo*=1-Stripe(wheel,.23,pixel+.12)*bed*saturate(.25h+.6h*chip);
                            else
                            {
                                half4 driven=soil;
                                DrivenSand(xy,wheel,edge,pixel,clods-.5h,bed,reach*saturate(.8h+grain),driven,scree,ground.rgb*(1-.25h*yard),soil,albedo,relief);
                            }
                        }
                    }
                    half hollow, tarmac;
                    StreetSurface(xy,street,bearing,kerbward,pixel,chip,clods-.5h,worn,scree,chips,ground.rgb,soil,albedo,relief,hollow,tarmac);
                    half road=_Urban*smoothstep(-.32-pixel,-.22+pixel,street.x);
                    spread=lerp(spread,.1h,road);
                    paved=half2(tarmac,concrete*(1-road));
                    if (_Urban>0 && _DryCity==0) Track(xy,survey,street.x,pixel,scree,clods,1-smoothstep(18,30,past),soil,albedo,relief,paved);
                    // The grain breaks up only the close edge. The distant blend
                    // must reach the same brush mask when the scans drop out.
                    half opened=0;
                    UNITY_BRANCH if (i.dirtFog.x>0 || shelled>0)
                    {
                        half cut = smoothstep(_CutBlend.x,_CutBlend.y,i.dirtFog.x*(1+.14h*bare.b));
                        half3 fresh=_FreshEarth.rgb*Tone(bare.b);
                        albedo = lerp(albedo,fresh,cut);
                        // Shells dig in the soil of the fields. A road lies on 18 cm of broken stone, which shows as a
                        // paler band below its edge: 1.02 to 1.09 of the weight in Battlefield.Deformation.
                        half layer=shelled+.05h*(scree.b-.5h);
                        half bed=_Urban*smoothstep(-.32-pixel,-.22+pixel,street.x)*smoothstep(.66h,.73h,layer)*(1-smoothstep(.75h,.81h,layer));
                        albedo = lerp(albedo,lerp(fresh,half3(.175,.156,.134)*Tone(scree.b),bed),hole);
                        opened=max(cut,hole);
                        soil = lerp(soil,lerp(bare,scree,bed),opened);
                        spread=lerp(spread,LooseSlopes,opened);
                    }
                    spread=lerp(spread,afar,distant);
                    // Stones shrink below a pixel as the lens pulls back. Deepen what is
                    // left of their slope, so open ground never turns to a smooth sheet.
                    half lean=lerp(1,1.9,smoothstep(.02,.2,footprint));
                    n=normalize(grade+half3(soil.r,0,soil.g)*lean);
                    relief*=1-opened; // Digging removes paving and ruts with the turf.
                    paved*=1-opened;
                    // Tyres and rain darken the foot of a kerb.
                    UNITY_BRANCH if (kerb.x>0)
                    {
                        albedo=lerp(albedo,Weathered(Cement,1)*(1+chip)*(1-.45h*kerb.y*kerb.y),kerb.x);
                        spread=lerp(spread,.1h,kerb.x);
                    }
                }
                n=ReliefNormal(n,xy,relief,reliefWeight);
                UNITY_BRANCH if (kerb.x>0) n=normalize(lerp(n,riser,kerb.x));
                if (distant>0)
                {
                    // At map scale the paving mask includes asphalt. Only the lighter concrete takes the film.
                    half paving=_Urban*ground.a*smoothstep(.15h,Cement.g,ground.g);
                    half3 survey=Weathered(ground.rgb,paving);
                    if (_Snow>0) survey=lerp(survey,PackedSnow,.3h*ground.a); // as much of a road as StreetDust covers
                    albedo=lerp(albedo,lerp(survey,_FreshEarth.rgb,max(dug,hole)),distant);
                }
                UNITY_BRANCH if (_Snow>0 && past<=0)
                {
                    float2 site=xy/_Vale.xy;
                    half observed=SAMPLE_TEXTURE2D_LOD(_SnowObservation,sampler_LinearClamp,site,0).r;
                    half visible=_SnowSeen>0 ? 1 : smoothstep(.45h,.9h,observed);
                    half pressed=SAMPLE_TEXTURE2D_LOD(_SnowTracks,sampler_LinearClamp,site,0).r;
                    pressed*=visible*(1-max(dug,hole))*(1-ground.a)*(1-smoothstep(.18,.4,footprint));
                    albedo*=1-.42h*pressed;
                    spread=lerp(spread,.2h,pressed);
                }
                // The steep side of a fold stays legible at command-map scale.
                // Trace four-metre contours from the same surface used for sight,
                // fading them in only when individual landforms get hard to see.
                {
                    float height=i.world.y;
                    half relief=_FieldLead*clamp(dot(grade.xz,normalize(_MainLightPosition.xz)),-.53,.53);
                    albedo*=LandTint(height,_Urban)*(1+.4*smoothstep(80,320,radius)*relief);
                    if (radius>92)
                    {
                        float delta=abs(frac(height*.25+.5)-.5)*4;
                        half contour=1-smoothstep(.12,.9,delta/stepSize);
                        contour*=smoothstep(.025,.135,stepSize)*smoothstep(92,216,radius);
                        albedo*=1-.27*contour;
                    }
                }
                // Fine sand and silt draw water up half a metre and more above a river. Light that enters wet ground is thrown back
                // into it by the water's skin, so it comes out darker, and the skin mirrors the sky (docs/FORMULAS.md).
                UNITY_BRANCH if (shore>0)
                {
                    // Grey river silt. Where it has dried longest a pale crust of salt lies on it, and in the hollows by the water algae.
                    half4 crust=Scan(_Crust,xy/7,span/7,Slow(xy/11),CrustApart);
                    float up=i.world.y-_WaterLevel;
                    half patch=.6h*Slow(xy/8.3+4)+.4h*Slow(xy/2.1+13);
                    half3 silt=lerp(half3(.285,.247,.172),half3(.42,.375,.285),smoothstep(.42h,.68h,patch)*smoothstep(.3h,1.1h,up));
                    silt=lerp(silt,half3(.185,.19,.095),.6h*smoothstep(.55h,.36h,patch)*smoothstep(.75h,.1h,up));
                    albedo=lerp(albedo,silt*Tone(1.2h*crust.b*(1-distant)),shore);
                }
                half wet=0;
                UNITY_BRANCH if (_WaterLevel!=0 && i.world.y<_WaterLevel+1)
                {
                    wet=1-smoothstep(.15,.8,i.world.y-_WaterLevel+.2*(Slow(xy*1.3)-.5)+.12*(Slow(xy*5+17)-.5));
                    albedo=lerp(albedo,1-.98h*(1-albedo)/(1-.475h*albedo),wet);
                }
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                // Hand off to the baked canopy as the real shadows go: at their edge, and all together from high up.
                half gone=GetMainLightShadowFade(i.world);
                sun.shadowAttenuation = lerp(sun.shadowAttenuation,1,gone);
                half canopyWeight=(1-(1-gone)*_ShadowsLeft)*(1-wild);
                sun.color *= SampleMainLightCookie(i.world);
                half lit = sun.shadowAttenuation * (1-kerb.z*(1-kerb.x));
                half diffuse = Sunlit(n,sun.direction,spread) * lit;
                // Past real-time shadow range, look for crowns up-sun, 1.8 to 7.1 m above the ground. The lower the sun, the
                // further apart two heights land, so more of them join in before a crown's shadow falls into pieces.
                // Nothing casts a longer one than the glow of dusk, 8 degrees high (VideoSettings.Orbit).
                half canopy=0;
                if (canopyWeight>0)
                {
                    half density=SAMPLE_TEXTURE2D_GRAD(_Canopy,sampler_Canopy,uv,across,along).r;
                    canopy=CrownShade(density,xy)*canopyWeight;
                    float2 stepXZ=.44375*sun.direction.xz/max(.139,dot(grade,sun.direction));
                    float apart=8*length(stepXZ);
                    half3 between=smoothstep(half3(5,12,14),half3(8,15,19),apart);
                    int every=between.z>0 ? 1 : between.y>0 ? 2 : between.x>0 ? 4 : 8;
                    half shade=0;
                    [loop] for (int k=max(4,every);k<=16;k+=every)
                    {
                        half high=saturate(k*.125h-1), soft=exp2(1.1h+.55h*high);
                        half crown=SAMPLE_TEXTURE2D_GRAD(_Canopy,sampler_Canopy,uv+k*stepXZ/_Vale.z,soft*across,soft*along).r;
                        [branch] if (crown<=0) continue;
                        half joins=k%8==0 ? 1 : k%4==0 ? between.x : k%2==0 ? between.y : between.z;
                        shade+=lerp(.38h,.59h,high)*joins*CrownShade(crown,xy+k*stepXZ);
                    }
                    half leaves=1-min(.77h,.28h*canopy+canopyWeight*shade);
                    diffuse*=leaves;
                    lit*=leaves;
                }
                half hidden=max(.23h*canopy,Enclosed(i.clip));
                half3 light=LandLight(n,sun.color,diffuse,hidden);
                light+=.06h*smoothstep(.6h,.84h,shelled)*sun.color; // The sunlit side of a hole lights the other.
                #if UNLIT_BY_LAMPS
                    half4 lamp = Kindled(0,0);
                #else
                    half4 lamp = LampLight(i.world,n,spread);
                #endif
                half3 color = albedo * (light*lamp.a+lamp.rgb);
                // Open tarmac and concrete mirror the sky, and toward a low sun they shine (docs/FORMULAS.md, Road shine).
                // Far off the survey that says where they lie is gone, and the map's picture stays as it is.
                float3 turnX=ddx(n), turnY=ddy(n);
                half bared=(paved.x+paved.y)*(1-distant);
                UNITY_BRANCH if (bared>0)
                {
                    half3 eye=GetWorldSpaceNormalizeViewDir(i.world);
                    half rough=lerp(.73h,.92h,paved.y/(paved.x+paved.y));
                    half3 mirrored=Mirrors(half3(.04h,.04h,.04h),rough,saturate(dot(n,eye)));
                    half3 shine=mirrored*SampleSH(reflect(-eye,n))*(1-hidden)
                        +sun.color*lit*Glare(n,eye,sun.direction,rough*rough,min(.18h,.5h*(dot(turnX,turnX)+dot(turnY,turnY))));
                    // The measured albedos count what the surface mirrors, so it scatters that much less.
                    color+=(shine-min(albedo,mirrored)*light)*bared*lamp.a;
                }
                UNITY_BRANCH if (wet>0)
                {
                    half3 eye=GetWorldSpaceNormalizeViewDir(i.world);
                    color+=wet*wet*Mirrors(half3(.02h,.02h,.02h),.3h,saturate(dot(n,eye)))*SampleSH(reflect(-eye,n));
                }
                color=GroundShade(color,xy);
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
        // Draw only when the survey changes. The red channel keeps its original gravel.
        Pass
        {
            Name "Footing"
            Tags { "LightMode"="Footing" }
            // A blit of the R8 gravel survey starts at (gravel,0,0,1).
            Cull Off ZWrite Off ZTest Always ColorMask GBA
            Blend One One
            BlendOp Max, Min
            HLSLPROGRAM
            #pragma vertex Stamp
            #pragma fragment PrintWear
            #include "FullPrecision.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ReflectedSky.hlsl"
            struct Strip { float4 clip : SV_POSITION; float4 brush : TEXCOORD0; float2 ground : TEXCOORD1; float3 weight : TEXCOORD2; };
            Strip Stamp(float3 p : POSITION, float3 uv : TEXCOORD0, float3 weight : TEXCOORD1)
            {
                Strip o;
                o.clip=float4(p.xy,0,1);
                o.ground=p.xy*_Vale.z*.5+.5*_Vale.xy;
                #if UNITY_UV_STARTS_AT_TOP
                o.clip.y=-o.clip.y;
                #endif
                o.brush=float4(uv,p.z);
                o.weight=weight;
                return o;
            }
            half4 PrintWear(Strip i) : SV_Target
            {
                float2 d=float2(max(0,abs(i.brush.x)-i.brush.z),i.brush.y);
                // Closest tyre wins where lanes cross. The live
                // road material adds the crown, ruts and loose shoulders at screen resolution.
                float grain=Slow(i.ground*1.6)-.5;
                float wash=Slow(i.ground/3.1)-.5;
                float pack=smoothstep(0,.45,1-length(d)+.36*wash+.24*grain);
                float across=i.brush.y*i.brush.w+1.45*(Slow(i.ground/18)-.5)+.28*wash;
                float wheel=abs(abs(across)-.93)+d.x*i.brush.w;
                float run=i.brush.z-abs(i.brush.x);
                wheel+=.24*grain+.28*wash+.18*saturate(1-run);
                float width=.55+.5*(Slow(i.ground/3.8)-.5);
                float path=1-length(d)*i.brush.w/(width*2+max(0,i.brush.w-1.2));
                return half4(0,3.3*i.weight.x*pack,i.weight.y*saturate(1-wheel/1.85),1-i.weight.z*saturate(path+.35*grain));
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
