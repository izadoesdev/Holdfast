Shader "Siltline/River"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-13" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "FullPrecision.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Territory.hlsl"
            #include "Sight.hlsl"

            float3 _RiverWind;
            float _Ice, _RiverTime, _CourseCount, _PierOffset, _PierWidth;
            TEXTURE2D_FLOAT(_Courses);
            TEXTURE2D(_RiverNoise);
            float4 _RiverNoise_TexelSize;
            struct Surface
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 flow : TEXCOORD1;
                half fog : TEXCOORD2;
            };
            Surface Vert(float3 position : POSITION, float4 flow : TEXCOORD0)
            {
                Surface o;
                o.world=TransformObjectToWorld(position);
                o.clip=TransformWorldToHClip(o.world);
                o.fog=ComputeFogFactor(o.clip.z);
                o.flow=flow;
                return o;
            }

            // Noise makes waves two to four times as long as its lattice. A few hundred metres of water in a breeze raise
            // waves of a third to two thirds of a metre with a third of the slopes. Finer ripples hold the rest.
            static const float2 WaveShare=float2(.02,.35);

            // Its shortest wave spans two lattice steps. Draw it until only two pixels are left of that wave.
            float2 Bands(float2 samples)
            {
                return sqrt(WaveShare)*(1-smoothstep(.5,1,samples));
            }

            // Same cubic weights as Slow, with both slope components in one fetch.
            float2 Drift(float2 p)
            {
                float2 uv=floor(p)+.5+smoothstep(0,1,frac(p));
                return SAMPLE_TEXTURE2D_LOD(_RiverNoise,sampler_LinearRepeat,uv*_RiverNoise_TexelSize.xy,0).rg;
            }

            float2x2 Ripples(float2 at,float2 bands)
            {
                float2 wave=0,chop=0;
                [branch] if (bands.x>0) wave=Drift(at+23)-.5;
                [branch] if (bands.y>0) chop=Drift(at*5+8.7)-.5;
                return float2x2(wave,chop);
            }

            half Silt(float2 p)
            {
                float2 bend=Drift(p/60)-.5;
                return .5*(Drift(float2((p.x+12*bend.x)/6,p.y/60)).x+bend.y+.5);
            }

            // CIE clear sky 12 and overcast sky, relative to horizontal sky irradiance / pi.
            float SkyRatio(float3 ray,float3 sun)
            {
                float y=saturate(ray.y);
                float c=clamp(dot(ray,sun),-1,1);
                float clear=(1-exp(-.32/max(.001,y)))*(1+10*(exp(-3*acos(c))-.00898329)+.45*c*c);
                float h=saturate(sun.y);
                float mean=.60+h*(.47-.11*h);
                return lerp(lerp(clear/mean,(1+2*y)*3/7,_FieldOvercast),1,_FieldSky.w);
            }

            // Average facet radiance over the pixel before compressing the highlight.
            float Glitter(float3 h,float3 n,float variance,float unresolved,float mirror,float facing)
            {
                float c=saturate(dot(h,n));
                float c2=max(.001,c*c);
                // The reflected ray turns twice as far as the facet. Even a flat
                // mirror has the half-angle footprint of the solar disc.
                float width=variance*unresolved+5.3e-6;
                float filtered=mirror/(4*max(.05,facing)*width);
                return filtered*exp((c2-1)/(width*c2))/(c2*c2);
            }

            // Work in metres along and across a straight reach. The same opening
            // lets through a reflected sky ray and the direct sun.
            half Deck(int row,float4 size,float2 p,float2 ray,float blur)
            {
                float2 hit=p+ray*size.z;
                if (hit.x<0 || hit.x>=size.x) return 0;
                // Reject rays that miss both the slab and the projected lattice.
                float edgeReach=size.w>0 ? .15+abs(ray.y)*size.y*.5 : 0;
                if (abs(hit.y)>size.y+blur+edgeReach) return 0;
                float4 span=LOAD_TEXTURE2D(_Courses,int2(2+(int)hit.x,row));
                float width=span.w>0 ? size.y : min(size.y,1.5);
                half slab=1-smoothstep(width-blur,width+blur,abs(hit.y));
                half frame=0;
                if (size.w*span.w>0)
                {
                    // Project the open lattice at half height. Its diagonal bays
                    // break up the silhouette beyond the solid deck.
                    float2 rail=hit+ray*size.y*.5;
                    float edge=abs(abs(rail.y)-width);
                    frame=(1-smoothstep(.15,.15+blur,edge))*saturate(.55+.45*cos(6.283185*(rail.x-span.x)/width));
                }
                return span.z*max(slab,frame);
            }

            half4 Frag(Surface i) : SV_Target
            {
                float2 at=i.world.xz;
                float pixel=max(length(ddx(at)),length(ddy(at)));
                float2 wind=at-_SiltlineGlassDrift.xy;
                float2 lane=float2(dot(wind,_RiverWind.xy),dot(wind,_RiverWind.yx*float2(-1,1)));
                float gust=Drift(lane/float2(60,7)+.45*Drift(wind/19).x).x;
                float variance=dot(i.flow.xy,i.flow.xy)>0 ? .003+.00512*_RiverWind.z*(.4+1.2*gust) : 0;
                // A slanted view stretches the pixel along the line of sight only. Its area says how much water it covers.
                float2 samples=sqrt(length(ddx(at))*length(ddy(at)))*float2(1,5);
                // A sun glint occupies only the angular width of a facet on a wave.
                // Average it sooner than the broad sky reflection or diffuse shading.
                float2 bands=Bands(samples);
                float2 specularBands=Bands(samples*rsqrt(1-WaveShare.x-WaveShare.y));
                float phase=frac(_RiverTime/4);
                float2x2 a=Ripples(at-i.flow.xy*(4*phase),bands);
                float2x2 b=Ripples(at+19-i.flow.xy*(4*frac(phase+.5)),bands);
                // Smooth value noise has variance (26/35)^2 / 12 per component.
                float mixWave=abs(2*phase-1);
                float power=dot(float2(1-mixWave,mixWave),float2(1-mixWave,mixWave));
                float2x2 waves=(a+(b-a)*mixWave)*sqrt(variance*6/power)*(35.0/26);
                float2 slope=mul(bands,waves);
                float3 n=normalize(float3(slope.x,1,slope.y));
                float3 eye=GetWorldSpaceNormalizeViewDir(i.world);
                float3 ray=reflect(-eye,n);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half shade=0,bridge=0,wake=0;
                float2 eddy=0;
                float2 flow=i.flow.xy;
                float2 downstream=flow/max(.001,length(flow));
                [loop] for (int row=0;row<(int)_CourseCount;row++)
                {
                    float4 course=LOAD_TEXTURE2D(_Courses,int2(0,row));
                    float4 size=LOAD_TEXTURE2D(_Courses,int2(1,row));
                    float2x2 local=float2x2(course.z,course.w,-course.w,course.z);
                    float2 p=mul(local,at-course.xy);
                    bridge=max(bridge,Deck(row,size,p,mul(local,ray.xz)/max(.06,ray.y),pixel+.12));
                    shade=max(shade,Deck(row,size,p,mul(local,sun.direction.xz)/max(.04,sun.direction.y),pixel+.05));
                    if (p.x<0 || p.x>=size.x || abs(p.y)>size.y+20*_PierWidth) continue;
                    float2 ends=LOAD_TEXTURE2D(_Courses,int2(2+(int)p.x,row)).xy;
                    float pier=p.x-ends.x<ends.y-p.x ? ends.x : ends.y;
                    float along=p.x-pier;
                    float2 stream=mul(local,downstream);
                    [unroll] for (int side=-1;side<=1;side+=2)
                    {
                        float2 delta=float2(along,p.y-side*_PierOffset*size.y)/_PierWidth;
                        float d=dot(delta,stream);
                        float across=dot(delta,float2(-stream.y,stream.x));
                        // Alternating vortices from the two edges of the pier.
                        float turn=1.257*(d-length(flow)*_RiverTime/_PierWidth)+pier/_PierWidth+side*PI*.5;
                        float spread=.55+.09*max(0,d);
                        float offset=(across-.55*sin(turn))/spread;
                        float trail=smoothstep(0,1,d)*exp(-offset*offset-.13*max(0,d));
                        wake=max(wake,trail);
                        eddy+=trail*(downstream*cos(turn)+float2(-downstream.y,downstream.x)*sin(turn));
                    }
                }
                float2 wakeSlope=sqrt(variance)*eddy;
                slope+=wakeSlope;
                n=normalize(float3(slope.x,1,slope.y));
                ray=reflect(-eye,n);
                float facing=saturate(dot(n,eye));
                half3 mirror=Mirrors(half3(.02h,.02h,.02h),sqrt(variance),facing);
                float3 h=SafeNormalize(eye+sun.direction);
                float2 sheen=mul(specularBands,waves)+wakeSlope;
                float3 facetNormal=normalize(float3(sheen.x,1,sheen.y));
                float facetFacing=saturate(dot(h,eye));
                float fresnel=Mirrors(half3(.02h,.02h,.02h),sqrt(variance),facetFacing).r;
                float glint=Glitter(h,facetNormal,variance,1-dot(specularBands,specularBands),fresnel,eye.y);
                half direct=min(sun.shadowAttenuation,1-shade);
                // Suspended silt receives light over the mean surface. Ripples steer the reflection.
                const float3 up=float3(0,1,0);
                half3 light=LandLight(up,sun.color,saturate(sun.direction.y)*direct,0);
                half4 lamp=LampLight(i.world,up);
                float tide=frac(_RiverTime/24);
                float2 pool=float2(i.flow.w,at.y)+eddy*_PierWidth;
                float2 travel=float2(0,24*flow.y);
                half grain=lerp(Silt(pool-travel*tide),
                    Silt(pool+47-travel*frac(tide+.5)),abs(2*tide-1));
                half sediment=saturate(grain+.28h*wake+.5*exp(-max(0,i.flow.z)));
                // Silty rivers send back 5 to 12 % of the light, most of it green to yellow. Any more and the sky no longer shows on the water.
                half3 silt=lerp(half3(.075,.11,.08),half3(.11,.13,.08),sediment);
                half3 color=silt*(light*lamp.a+lamp.rgb);
                half3 sky=SampleSH(up)*SkyRatio(ray,sun.direction);
                // Cloud banks vary mainly with reflection direction, barely with camera travel.
                sky*=1+(SkyCloud(i.world/60,ray)-.5)*(1-_FieldOvercast)*(1-_FieldSky.w);
                color+=mirror*lerp(sky,SampleSH(float3(0,-1,0)),bridge);
                // Expose for the whole slope distribution around the wake.
                // Individual crests can still flash white between darker troughs.
                float3 meanNormal=normalize(float3(wakeSlope.x,1,wakeSlope.y));
                float meanGlint=Glitter(h,meanNormal,variance,1,fresnel,eye.y);
                float3 beam=sun.color*direct;
                float3 gain=beam/max(1e-5,1-color);
                float peak=max(1,max(gain.r,max(gain.g,gain.b)));
                color+=beam*(glint/(1+peak*meanGlint));
                UNITY_BRANCH if (_Ice>0)
                {
                    // The shallow shelf freezes first. Fractures follow fixed ground
                    // coordinates, while glints and eddies move in the open channel.
                    float2 shelf=Drift(at/6);
                    // The current breaks its lip off in bites of every size, from a few metres to a hand's breadth. Each is turned
                    // against the last and bent by the one before it, so nothing repeats. Those finer than a pixel drop out.
                    // The bed falls a metre in three, so a bite reaches three times as far as its share of the depth.
                    float2 bites=Drift(mul(float2x2(.8,.6,-.6,.8),at)/1.9+1.7*shelf);
                    float2 grain=Drift(mul(float2x2(.38,-.92,.92,.38),at)/.52+1.3*bites);
                    float2 clear=1-smoothstep(.25,.6,samples.x/float2(1.9,.52));
                    float edge=i.flow.z-2*shelf.y+.8*(bites.x-.5)*clear.x+.24*(grain.y-.5)*clear.y+.4;
                    half ice=1-smoothstep(2.4,2.43+.33*samples.x,edge);
                    // A few long tension cracks under the snow.
                    float2 axis=float2(dot(at,float2(.8,.6)),dot(at,float2(-.6,.8)));
                    float fault=axis.y+1.7*abs(frac(axis.x/8)-.5)+.7*bites.y;
                    float split=abs(frac(fault/13)-.5)*13;
                    float pixel=max(.01,samples.x);
                    half cracks=(1-smoothstep(.012,.025+pixel,split))*saturate(.04/pixel)*smoothstep(.3,.65,shelf.x);
                    half snow=1-smoothstep(1.65,2.5,edge+.18*grain.x);
                    half3 crust=lerp(half3(.29,.38,.42),half3(.77,.83,.87),snow)*(.93+.08*shelf.x+.04*grain.y-.55*cracks);
                    color=lerp(.25*color+.18*dot(color,half3(.21,.72,.07)),crust*(light*lamp.a+lamp.rgb),ice);
                }
                color=GroundShade(color,at);
                if (_TerritoryWeight>0)
                {
                    half4 wash=Territory(at/_Vale.xy);
                    color=lerp(color,wash.rgb,wash.a*_TerritoryWeight);
                }
                float cosine=sqrt(1-(1-facing*facing)/(1.333*1.333));
                float depth=max(0,i.flow.z);
                float alpha=1-exp(-2.49*depth/cosine);
                return half4(ValleyMist(MixFog(color,i.fog),i.world),alpha);
            }
            ENDHLSL
        }
    }
}
