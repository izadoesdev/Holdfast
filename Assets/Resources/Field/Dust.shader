// The wall of dust and what the lens sees inside it, and morning fog. One picture-wide layer behind the player's own marks:
// it takes a share of what stands there and adds the light the dust itself gives back (DustView.cs).
Shader "Siltline/Dust"
{
    Properties
    {
        _Turbulence("Billows",3D)=""{}
        [HideInInspector] _Again("Drawn once more to weigh it, without a trace",Float)=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+9" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        ZTest Always
        Cull Off
        HLSLINCLUDE
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "ReflectedSky.hlsl"
            TEXTURE3D(_Turbulence);
            SAMPLER(sampler_Turbulence);
            TEXTURE2D(_DustNear); // metres from the nearest of the player's own, a moment ago and now
            TEXTURE2D(_DustGround); // how high the ground lies, in metres, and how thick the dust gets there beside the houses, 1 in the open
            float4 _DustAir; // extinction ahead of the front and behind it, where the front stands along the wind, its height
            float4 _DustWay; // the wind's way over the ground, how far the lens is down among the men, how far between both distances
            half _Again;
            half4 _DustTone; // what it gives back of the light on level ground, and the share of the sunlight that gets down here

            struct Varying { float4 clip:SV_POSITION; };
            Varying Vert(uint corner:SV_VertexID)
            {
                Varying o;
                o.clip=float4(corner==1 ? 3 : -1,corner==2 ? 3 : -1,UNITY_NEAR_CLIP_VALUE,1);
                return o;
            }

            // How thick it is there, from 0 to 1, and which way that falls off.
            half4 Air(float3 at)
            {
                // So large that its cells would show as creases, so each goes over into the next one smoothly.
                float3 cell=at*64+.5, within=frac(cell);
                half4 air=SAMPLE_TEXTURE3D_LOD(_Turbulence,sampler_Turbulence,(floor(cell)+within*within*(3-2*within)-.5)/64,0);
                return half4(saturate(1.15h*air.x+.07h),4*(air.yzw-.5h));
            }

            // A few huge billows, taller than wide, and ever smaller ones where those end: which way the face turns here,
            // and how many metres it lies behind its foremost point.
            static const float Deepest=90;
            static bool Barest=false; // asks for no more than the dust there surely is, whatever the billows are like
            float4 Heap(float3 at,float near)
            {
                if (Barest) return float4(0,0,0,Deepest);
                at.y*=.7;
                half4 a=Air(at/1900+.13), b=Air(at/700+.37), c=Air(at/260+.71), d=0;
                UNITY_BRANCH if (near>0) d=Air(at/90+.29);
                half edge=1-smoothstep(.45,.95,a.x), small=edge*(1-smoothstep(.55,1,b.x));
                float back=110*(1-a.x)+(40+50*edge)*(1-b.x)+(12+34*small)*(1-c.x)+near*(5+9*small)*(1-d.x);
                half3 turned=a.yzw+(.55h+.45h*edge)*b.yzw+(.25h+.45h*small+.3h*near)*c.yzw+near*(.2h+.25h*small)*d.yzw;
                return float4(turned*half3(1,.55,1),clamp(back-44,0,Deepest));
            }

            // What the wind drags along the ground lies in streaks down its way.
            half Streaks(float2 along,float wide,float longer)
            {
                float2x2 way=float2x2(_DustWay.xy/longer,-_DustWay.y,_DustWay.x)/wide;
                float2 at=mul(way,along);
                return .46h*Air(float3(at.x,.21,at.y)).x+.32h*Air(float3(2.3*at.x+.4*at.y,.63,2.1*at.y)).x+.22h*Air(float3(5*at.x-.6*at.y,.4,4.7*at.y)).x;
            }

            // What races over the ground seen from above: billows a little longer than wide. An eddy carries the smaller ones along,
            // so the largest bend the looks at the others and none of them runs straight. They roll over as they go.
            // The smallest are swept along right over the ground, slower than the wall. Gives how thick it is and where its slopes face.
            half3 Billows(float2 at,float2 moved,half near)
            {
                float2x2 way=float2x2(_DustWay.xy/1.7,-_DustWay.y,_DustWay.x);
                float rolled=_DustAir.z/1100;
                float2 p=mul(way,at-moved);
                half4 a=Air(float3(p.x/230,rolled+.21,p.y/230));
                p.y+=55*a.x;
                half4 b=Air(float3(p.x/95,2*rolled+.63,p.y/95)), c=half4(.6h,0,0,0);
                UNITY_BRANCH if (near>0)
                {
                    float2 q=mul(way,at-.8*moved)+float2(18*b.x,55*a.x+24*b.x);
                    c=lerp(c,Air(float3(q.x/38,3*rolled+.4,q.y/38)),near);
                }
                return half3(.40h*a.x+.34h*b.x+.26h*c.x,mul(.40h*a.yw+.34h*b.yw+.26h*c.yw,(half2x2)way));
            }

            // Light goes a long way into dust before it comes out again, so no side is quite dark and no edge hard. `turned` is
            // where the face looks and `bulging` how far out it lies. In a hollow it has gone from dust to dust and lost its blue.
            half3 Face(half3 turned,half bulging)
            {
                half3 kept=lerp(half3(.68,.52,.36),half3(.95,.88,.76),bulging);
                return _DustTone.rgb*(SampleSH(turned)*kept
                    +_MainLightColor.rgb*saturate(.42h+.58h*dot(turned,_MainLightPosition.xyz))*lerp(.15h,.45h,bulging));
            }

            // From above the lens stands where the player likes, and the air up to there counts as clear. What tells is how
            // far a place lies behind the ragged foot of the wall. Gives metres of dust, and its light.
            static const float Within=260; // metres behind the front from where its face no longer shows
            float Behind(float2 at,float2 carried,half3 light,out half3 shown,out half dim)
            {
                float sunk=_DustAir.z-dot(at,_DustWay.xy);
                shown=light;
                dim=0;
                UNITY_BRANCH if (sunk<-300) return 0;
                UNITY_BRANCH if (sunk>Within) return 1.6*sunk;
                float4 heap=Heap(float3(carried.x,0,carried.y),1);
                // Tongues run ahead of it over the ground, and thin streaks ahead of those. They creep, and the wall overruns them.
                float2 creeping=at-_DustAir.z*_DustWay.xy*.985;
                creeping+=.8*heap.w*float2(-_DustWay.y,_DustWay.x);
                half tongue=Streaks(creeping,330,2.2);
                sunk+=125*smoothstep(.34h,.84h,tongue)-.6*heap.w-22;
                float before=max(0,-sunk), deep=1.6*max(0,sunk);
                shown=lerp(light,Face(normalize(half3(_DustWay.x,1.2h,_DustWay.y)-heap.xyz*1.5h),1-smoothstep(0,Deepest,heap.w)),exp(-deep/200)*(1-smoothstep(.6*Within,Within,_DustAir.z-dot(at,_DustWay.xy))));
                // So near a wall that high half the sky is gone.
                dim=.42*exp(-before/85);
                float whole=deep*deep/(deep+48);
                return whole+11*smoothstep(.4h,.8h,Streaks(creeping,150,5))*exp(-before/45);
            }

            // From the ground the lens looks along the ray. The front is a rounded head, as cold air runs out over the ground: a
            // quarter of an ellipse up from its foot, and level behind that. Where the ray goes in and out again, in metres.
            // The third says how near it comes to the middle, from 0 at the rim to 1.
            // The fourth is where the billows are looked up: at the rim, where a ray only grazes it, in the middle of its way.
            float4 Head(float gap,float along,float eye,float rise,float back,float high)
            {
                float2 to=float2(along/back,rise/high), at=float2(gap/back+1,eye/high);
                float a=dot(to,to), b=dot(at,to), c=dot(at,at)-1, d=b*b-a*c;
                // Over its foremost part it leaves by the curve, further back by the level top.
                float level=(high-eye)/(rise>0 ? max(rise,1e-4) : -1e-4);
                if (d<=0) return float4(-b/a,-b/a,0,-b/a);
                float2 cut=(float2(-1,1)*sqrt(d)-b)/a;
                if (at.x+to.x*cut.y<0) cut.y=rise>0 ? level : 1e5;
                float near=1-sqrt(saturate(1-d/a));
                return float4(cut,at.x+to.x*cut.x<0 ? 0 : near,lerp(-b/a,cut.x,smoothstep(0,.5,near)));
            }

            // Over its crest a ray runs a long way through the front. The billows change less along that way, or they would be drawn out there.
            float3 Crosswise(float3 way)
            {
                way.xz-=.75*dot(way.xz,_DustWay.xy)*_DustWay.xy;
                return way;
            }

            // Metres of full dust on a way of so many metres, where it thins from its start by a factor of e in every 1/`thins`.
            float Thinning(float way,float thins)
            {
                float whole=way*thins;
                return abs(whole)<1e-3 ? way : way*(1-exp(-whole))/whole;
            }

            // The light of its face that high up, 0 at the foot and 1 at the crest. Down where the ground is swept up it is
            // thickest and lets the least out. Its crest is in the light.
            half3 FaceAt(float high,half3 slope,half bulge)
            {
                half3 face=normalize(half3(_DustWay.x*(1-high),.25h+high,_DustWay.y*(1-high))-slope*1.9h);
                return lerp(half3(.47,.40,.35),1.1h,smoothstep(-.05,.8,high))*Face(face,bulge*bulge*(3-2*bulge));
            }

            // `clear` is how far the ray goes before the wall begins.
            float Ahead(float3 eye,float3 ray,float away,half3 light,out half3 shown,out half dim,out float clear)
            {
                shown=light;
                clear=0;
                const float scale=.32, back=110; // the billows of a wall this high, and how far its rounded front reaches back, in metres
                const float rolling=9; // metres up to where the dust rolling out over the ground is thinner by a factor of e
                float gap=dot(eye.xz,_DustWay.xy)-_DustAir.z, along=dot(ray.xz,_DustWay.xy);
                float before=max(0,gap+along*away), path=0;
                dim=.42*exp(-before/85);
                float foot=along<-1e-4 ? max(0,-gap/along) : 1e5; // where the ray passes over the foot of the wall
                // Low dust rolls out over the ground ahead of the foot, here further and there less. It thickens all the way to
                // the foot and is as thick there as the wall.
                float from=gap<0 && along>1e-4 ? -gap/along : 0, till=min(away,foot), into=saturate((away-foot)/60);
                UNITY_BRANCH if (before<300 && till>from && (gap>0 || along>1e-4))
                {
                    float far=60;
                    UNITY_BRANCH if (into<1) far=lerp(20+80*smoothstep(.35,.8,Streaks((eye+ray*till).xz-_DustAir.z*_DustWay.xy,150,1.6)),far,into);
                    if (Barest) far=20;
                    path=exp(-max(0,eye.y+ray.y*from)/rolling-max(0,gap)/far)*Thinning(till-from,ray.y/rolling+along/far);
                    clear=max(0,till-path);
                }
                UNITY_BRANCH if (gap<-back)
                {
                    float ends=along>1e-4 ? -gap/along : 1e5;
                    if (ray.y>1e-4) ends=min(ends,(_DustAir.w-eye.y)/ray.y);
                    return min(away,ends);
                }
                // The nearer it is the more the lens is in it already, and the less there is to see of its face and its billows.
                half outside=1-exp(-max(0,gap)*.03);
                float ragged=scale*saturate(gap/70), height=eye.y+ray.y*till, stretch=0;
                half billowy=0; // things right behind the front stand in the same light as those right before it
                float4 cut=Head(gap,along,eye.y,ray.y,back,_DustAir.w), heap=0;
                UNITY_BRANCH if (gap<=0 || along<0 && cut.z>0 && cut.x<away)
                {
                    UNITY_BRANCH if (gap>0)
                    {
                        // The billows travel with the front and roll slowly up its face. The second look is taken where the first one, without the smallest, found it.
                        float close=saturate(1.6-cut.x/700);
                        float3 at=Crosswise(eye+ray*cut.w-float3(_DustWay.x,0,_DustWay.y)*_DustAir.z)/scale-float3(0,.5,0)*_DustAir.z;
                        heap=Heap(at,0);
                        float4 deeper=Head(gap+ragged*.8*heap.w,along,eye.y,ray.y,back,_DustAir.w-ragged*.8*heap.w);
                        heap=Heap(at+Crosswise(ray)*((deeper.w-cut.w)/scale),close);
                        cut=Head(gap+ragged*heap.w,along,eye.y,ray.y,back,_DustAir.w-ragged*heap.w);
                    }
                    float starts=max(0,cut.x);
                    stretch=max(0,min(cut.y,away)-starts);
                    // The hollows between its billows are full of what rolls over the ground.
                    if (!Barest) path+=exp(-max(0,height)/rolling)*Thinning(max(0,min(away,starts)-till),ray.y/rolling);
                    clear=max(0,min(away,starts)-path);
                    billowy=stretch/(stretch+18);
                    float high=eye.y+ray.y*starts;
                    height=lerp(height,high,billowy);
                    // Towards its rim it frays into the sky, and up its face it begins thinner.
                    float thin=25*outside*max(0,high)/(max(0,high)+rolling), rim=smoothstep(0,.4,cut.z);
                    path+=stretch*stretch/(stretch+.01+thin)*lerp(rim*rim,1,saturate(-gap/20));
                }
                UNITY_BRANCH if (gap>0) shown=lerp(light,FaceAt(saturate(height/_DustAir.w),heap.xyz*billowy,lerp(.6h,saturate(1-heap.w/Deepest),billowy)),outside*dim/.42h);
                // The way there lies through clear air.
                shown=lerp(unity_FogColor.rgb,shown,saturate(exp(.35*clear*unity_FogParams.z*(1-_AirCleared))));
                return path;
            }

            // What the wind lifts ahead of the wall lies low over the ground, so the wall and the sky stand clear above it.
            static const float Blown=4; // metres up to where it is thinner by a factor of e. Set by eye: just over the heads of men
            // As many metres of the air at the ground as a ray meets on its way.
            float Low(float way,float rise,float deep)
            {
                float climbs=max(0,rise)*way/deep;
                return climbs<1e-3 ? way : way*(1-exp(-climbs))/climbs;
            }

            struct Dust { float3 eye,ray; float raw,away,thick,kept; half3 shown; half dim; };

            // What stands there still shows by this share when it makes less than one step of a screen's 255.
            static const float Hidden=.003;

            // From above it races over the ground in a layer that thins out by a factor of e every `Roof` metres up. Walls come
            // out of it from their eaves down, and roofs stand clear of the thickest of it. Where the look goes in through that
            // layer says what is there, whatever it ends on: laid out by the place it ends on, gusts would climb the walls.
            static const float Roof=5;
            static const half Thickest=2.3h; // extinctions a look runs through at most in the layer, so that the field never goes blank
            half3 FromAbove(float3 world,float3 ray,float2 moved,float ahead,float behind,half3 light,inout Dust o)
            {
                float2 lies=SAMPLE_TEXTURE2D_LOD(_DustGround,sampler_LinearClamp,world.xz/_Vale.xy,0).rg;
                float high=max(0,world.y-lies.x);
                bool wall=behind>0;
                float2 at=world.xz+ray.xz*((Roof-high)/min(ray.y,-.2));
                // How far a man sees into it, the nearest of the player's own, from where he stands.
                float2 held=SAMPLE_TEXTURE2D_LOD(_DustNear,sampler_LinearClamp,world.xz/_Vale.xy,0).rg;
                float from=lerp(held.x,held.y,_DustWay.w), reach=sqrt(from*from+pow(.55/max(max(ahead,behind),1e-4),2)), path=0;
                half3 shown=light;
                half dim=0;
                UNITY_BRANCH if (wall) path=Behind(at,at-moved,light,shown,dim);
                if (path>0) o.thick=max(ahead,behind);
                float inside=min(path,reach), before=ahead*(reach-inside), all=before+behind*inside;
                // Gusts tear it open. It piles up before a house and is thin behind it, as far as the billows let it.
                half storm=saturate(2*behind*inside);
                half3 billow=Billows(at,moved,1-smoothstep(150,320,o.away));
                half swell=smoothstep(.37h,.80h,billow.x+.13h*storm*log2(clamp(lies.y,.25h,2.5h)));
                float thick=all*lerp(.55,1.45,swell);
                // A gust never swallows the men themselves.
                if (wall) thick=Thickest*(1-exp(-all/Thickest))*(lerp(.2,1.5,swell*lerp(.18h,1,smoothstep(5,30,from)))*exp(-high/Roof)+.12);
                o.kept=exp(-thick);
                o.dim=dim;
                light=lerp(light,shown,behind*inside/max(all,1e-4));
                // The light falls on the backs of the swells that race over the ground, and little of it gets down between them.
                half sunny=1+1.2h*dot(billow.yz,normalize(_MainLightPosition.xz+1e-4));
                return light*lerp(1,lerp(half3(.52,.45,.38),half3(1.3,1.28,1.24),swell)*clamp(sunny,.6h,1.4h),storm);
            }

            half3 FromBelow(float3 ray,float2 moved,float ahead,float behind,half3 light,inout Dust o)
            {
                half3 shown;
                float clear, path=Ahead(o.eye,ray,o.away,light,shown,o.dim,clear);
                float inside=min(path,o.away), begin=min(clear,max(0,o.away-inside)), deep=behind>0 ? Blown : _DustAir.w;
                float front=ahead*Low(begin,ray.y,deep), all=front+behind*inside+ahead*max(0,Low(o.away,ray.y,deep)-Low(begin+inside,ray.y,deep));
                if (path>0) o.thick=max(ahead,behind);
                o.kept=1;
                // Thicker and thinner streaks go by with the wind.
                UNITY_BRANCH if (!Barest || 1.45*all>-log(Hidden))
                {
                    float streaked=lerp(.55,1.45,smoothstep(.35h,.8h,Streaks((o.eye+ray*min(o.away,12)).xz-moved,130,3)));
                    o.kept=exp(-all*streaked);
                    // Air, wall and air again, one behind the other. Each shows its own light through what lies before it.
                    float first=exp(-front*streaked), second=first*exp(-behind*inside*streaked);
                    light=lerp(light,shown,(first-second)/max(1-o.kept,1e-4));
                }
                return light;
            }

            Dust Through(Varying i)
            {
                Dust o;
                float2 uv=GetNormalizedScreenSpaceUV(i.clip);
                o.raw=SampleSceneDepth(uv);
                o.eye=GetCameraPositionWS();
                float3 world=ComputeWorldSpacePosition(uv,o.raw,UNITY_MATRIX_I_VP), ray=world-o.eye;
                o.away=length(ray);
                ray/=o.away;
                o.ray=ray;
                if (o.raw==UNITY_RAW_FAR_CLIP_VALUE) o.away=20000;
                float ahead=_DustAir.x, behind=_DustAir.y, low=_DustWay.z;
                float2 moved=_DustAir.z*_DustWay.xy;
                half3 light=_DustTone.rgb*lerp(1,_DustTone.rgb/max(_DustTone.r,_DustTone.b),.4h)*(SampleSH(half3(0,1,0))+_MainLightColor.rgb*saturate(_MainLightPosition.y)*_DustTone.a);
                // Nothing is quite hidden from above.
                o.thick=ahead;
                o.kept=1;
                o.shown=0;
                o.dim=0;
                Dust up=o;
                UNITY_BRANCH if (low<1 && !Barest) up.shown=FromAbove(world,ray,moved,ahead,behind,light,up);
                // Deep inside, the light has gone from grain to grain and taken on their colour.
                UNITY_BRANCH if (low>0) o.shown=FromBelow(ray,moved,ahead,behind,behind>0 ? light*half3(.8,.74,.7) : light,o);
                o.thick=max(up.thick,o.thick);
                o.dim=lerp(up.dim,o.dim,low);
                // Both hold their own light, by the share of the picture they cover.
                half3 lit=lerp(up.shown*(1-up.kept),o.shown*(1-o.kept),low);
                o.kept=lerp(up.kept,o.kept,low);
                o.shown=lit/max(1-o.kept,1e-4);
                return o;
            }
        ENDHLSL
        Pass
        {
            Blend One SrcAlpha
            // What nobody could see has not been drawn, and whoever comes after the dust finds everything where it stands.
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varying i,out float raw:SV_Depth):SV_Target
            {
                Dust o=Through(i);
                raw=o.raw;
                // The light in a shot lights the dust all round it.
                float squared, candela, lux=0, hot=0;
                float3 to;
                bool white;
                [loop] for (int j=0;j<12;j+=2)
                {
                    if (!Flash(j,o.eye,to,squared,candela,white)) break;
                    float nearest=dot(to,o.ray), beside=sqrt(max(.6,dot(to,to)-nearest*nearest));
                    float seen=(atan((o.away-nearest)/beside)+atan(nearest/beside))/beside;
                    float lit=.25*_FieldFlashes[j].w*o.thick*seen*exp(-o.thick*2.2*beside);
                    if (white) hot+=lit; else lux+=lit;
                }
                float kept=o.kept<Hidden ? 0 : o.kept;
                half4 seen=half4(o.shown*(1-kept)+_DustTone.rgb*Kindled(hot,lux).rgb,kept*(1-o.dim));
                return _Again>0 ? half4(0,0,0,1) : seen;
            }
            ENDHLSL
        }
        // Before the field is painted: where the dust will hide everything something stands right before the lens, so nothing
        // behind it is painted at all.
        Pass
        {
            Name "Closed"
            Tags { "LightMode"="Closed" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragClosed

            half4 FragClosed(Varying i):SV_Target
            {
                Barest=true;
                clip(Hidden-Through(i).kept);
                return 0;
            }
            ENDHLSL
        }
    }
}
