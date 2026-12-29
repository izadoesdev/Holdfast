Shader "Siltline/Ink"
{
    Properties
    {
        [PerRendererData] _MainTex ("Print sheet", 2D) = "white" {}
        _Land ("Land, roofs above and roads below half alpha", 2D) = "black" {}
        _Beyond ("Land past the border", 2D) = "black" {}
        _Other ("Second land preview", 2D) = "black" {}
        _Fourth ("Fourth land preview", 2D) = "black" {}
        _Third ("Third land preview", 2D) = "black" {}
        _Picture ("What the lens saw last", 2D) = "black" {}
        _LandSize ("Land width, height and far country in metres", Vector) = (1280,1024,2816,0)
        _FriendlyMap ("Friendly map ink (sRGB)", Vector) = (1,1,1,1)
        _UnitSigns ("Equipment silhouettes", 2D) = "black" {}
        _Glyphs ("Lettering and crest", 2D) = "black" {}
        _Teams ("Posing teams", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Cull Off
            ZTest [unity_GUIZTestMode]
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Territory.hlsl"
            #include "Sight.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_Land);
            TEXTURE2D(_Beyond);
            TEXTURE2D(_Other);
            TEXTURE2D(_Third);
            TEXTURE2D(_Fourth);
            TEXTURE2D(_Picture);
            TEXTURE2D(_UnitSigns);
            TEXTURE2D(_Teams);
            TEXTURE2D(_Glyphs);
            SAMPLER(sampler_Glyphs);
            float4 _MainTex_TexelSize, _Glyphs_TexelSize, _Land_TexelSize, _LandSize;
            half4 _FriendlyMap;
            half _ControlMap; // 0 the land as it is, 1 the control map
            struct Print
            {
                float4 clip:SV_POSITION;
                float2 uv:TEXCOORD0;
                nointerpolation half sheet:TEXCOORD1; // 0 print, 1 bare land, 2 held land, 3 other land, 4 picture, 5 unit signs, 6 corner map, 7 third land, 8 posing teams, 9 fourth land, 10 print whose letters have a soft shadow
                half4 tint:COLOR;
            };
            Print Vert(float3 pos:POSITION,float2 uv:TEXCOORD0,half4 tint:COLOR)
            {
                Print o;
                o.clip = TransformObjectToHClip(pos);
                // Far to the left of the sheet lies the land, one across and north up: three sheets off
                // the other one, six the bare one, eight the third, twelve the fourth, sixteen the held one, at thirty-two the picture, at 256 the teams. Two to the right lies this sheet again, its letters with a shadow. Bring it
                // back here, so a pixel's own size is not lost in a large number.
                o.sheet = uv.x>1.5 ? 10 : uv.x<-192 ? 8 : uv.x<-96 ? 6 : uv.x<-48 ? 5 : uv.x<-24 ? 4 : uv.x<-13 ? 2 : uv.x<-9 ? 9 : uv.x<-6.5 ? 7 : uv.x<-4 ? 1 : uv.x<-1 ? 3 : 0;
                o.uv = uv+float2(uv.x>1.5 ? -2 : uv.x<-192 ? 256 : uv.x<-96 ? 128 : uv.x<-48 ? 64 : uv.x<-24 ? 32 : uv.x<-13 ? 16 : uv.x<-9 ? 12 : uv.x<-6.5 ? 8 : uv.x<-4 ? 6 : uv.x<-1 ? 3 : 0,0);
                o.tint = half4(SRGBToLinear(tint.rgb),tint.a);
                return o;
            }

            // Each smaller size of a land is painted for its own scale, so pick by the ground a pixel covers.
            float Size(float m)
            {
                float2 density=_Land_TexelSize.zw/_LandSize.xy;
                return max(0,log2(sqrt(density.x*density.y)*m)-.35);
            }

            // The colours of the land are mixed as they look on screen, then turned into light.
            half3 HeldLand(float2 uv,bool corner)
            {
                float2 at=uv*_LandSize.xy;
                float m=max(abs(ddx(at.x)),1e-4), unit=_TerritoryView.z, mu=m*unit;
                half4 land=SAMPLE_TEXTURE2D_LOD(_Land,sampler_TrilinearClamp,uv,Size(m));
                half3 col=land.rgb;
                half roof=saturate(land.a*2-1), way=saturate(1-land.a*2), lum=dot(col,half3(.3,.59,.11));
                Holding h=Hold(at,m);

                // No one's land lies in the shade. Ours lies in the light, and its roads carry it.
                half3 free=lerp(lum.xxx,col,.72h)*half3(.56,.565,.60);
                half3 friendly=_FriendlyMap.rgb;
                half3 landGrey=lerp(lum.xxx,col,.30h);
                half3 ours=lerp((.20h+.80h*landGrey)*friendly,friendly,way*.6h);
                // Theirs is shade with an ember in it. Bright things stay bright, so roads and roofs can be read.
                half3 theirs=saturate((landGrey*.62h+.28h*landGrey*landGrey)*half3(.95,.685,.61)+half3(.042,.008,0));
                // More territory fits in each pixel on the corner map. Keep its roads bright.
                theirs=lerp(theirs,theirs*half3(1.18,.78,.80),smoothstep(2.,4.,mu));
                theirs=lerp(theirs,half3(.98,.68,.57),way*.30h);
                half3 c=lerp(lerp(free,ours,h.ours),theirs,h.theirs);
                // Someone looking at it lifts the shade a little. Our own land is bright already.
                if (_SightState.w>0)
                {
                    half2 seen=Observed(uv);
                    c*=1+.20h*lerp(seen.y,seen.x,_SightState.z)*(1-h.ours);
                }
                const half3 ivory=half3(1,.965,.875), dust=half3(.812,.769,.671);
                c=lerp(c,friendly,h.glow.x*.16h*h.ours);
                c=lerp(c,half3(.90,.34,.24),h.glow.y*.22h*h.theirs);

                // The four blocks of a town take the colour of whoever stands in them.
                [branch] if (h.block+h.rim>0)
                {
                    half lit=min(1,h.block*(.67h*lerp(1,1.25h,smoothstep(2,5,mu))+.25h*h.turn.z));
                    half3 grey=lerp(lum.xxx,col,.35h);
                    half3 light=lerp(ours,friendly,lit);
                    light=lerp(light,friendly*clamp(lum*1.25h,.72h,1),roof*.62h);
                    light=lerp(light,friendly,way*.8h);
                    half3 fire=saturate((grey*.80h+.22h*grey*grey)*half3(1.12,.47,.37)+half3(.09,.015,0));
                    fire=lerp(fire,half3(1,.74,.66),roof*.42h);
                    fire=lerp(fire,half3(1,.80,.70),way*.55h);
                    c=lerp(c,light,lit*h.ours);
                    c=lerp(c,fire,lit*h.theirs);
                    c=lerp(c,friendly,h.rim*.76h*h.ours);
                    c=lerp(c,half3(1,.671,.576),h.rim*.76h*h.theirs);
                    c=lerp(c,dust,h.rim*lerp(.42h,.55h,h.turn.x)*saturate(1-h.ours-h.theirs));
                    c=lerp(c,ivory,h.rim*max(h.turn.y*_TerritoryView.w,h.turn.z*.8h));
                }

                const half3 dark=half3(.078,.051,.027);
                c=lerp(c,dark,h.shade.y);
                c=lerp(c,half3(1,.616,.518),h.edge.y);
                c=lerp(c,dark,h.shade.x);
                c=lerp(c,friendly,h.edge.x);
                c=lerp(c,half3(.078,.047,.024),h.frontShade);
                c=lerp(c,ivory,h.front);

                // The control map: grey land, each side's ground in its own colour behind its own line, fought streets hatched.
                [branch] if (_ControlMap>0 && !corner)
                {
                    half3 plain=lum*half3(.62,.64,.68)+.035h;
                    half2 held=half2(h.ours,h.theirs);
                    half2 cover=held*(.46h+.16h*h.glow+.20h*h.block*(1+h.turn.z));
                    half3 plan=lerp(plain,half3(.10,.43,.68),cover.x);
                    plan=lerp(plan,half3(.78,.27,.20),cover.y);
                    plan=lerp(plan,dot(held,1)*ivory*.7h+(1-dot(held,1))*dust,h.rim*.5h);
                    half stripe=step(frac((at.x+at.y)/(11*m*unit)),.36);
                    plan=lerp(plan,half3(1,.77,.42),h.block*h.turn.y*(.18h+.50h*stripe));
                    plan=lerp(plan,friendly,h.border.x);
                    plan=lerp(plan,half3(1,.588,.486),h.border.y);
                    c=lerp(c,plan,_ControlMap);
                }

                // The small map replaces the second bare-land pass. Keep control edges
                // and sight changes, but leave the brightest colours to the markers.
                if (corner)
                {
                    half3 survey=lerp(col,c,.35h);
                    half grey=dot(survey,half3(.3,.59,.11));
                    survey=.06h+lerp(grey.xxx,survey,.22h)*.40h;
                    survey=lerp(survey,friendly,.15h*h.ours);
                    survey=lerp(survey,half3(.890,.369,.322),.14h*h.theirs);
                    return FastSRGBToLinear(saturate(survey));
                }

                // Past the border the same country goes on, dark and out of play.
                float2 middle=.5*_LandSize.xy;
                float past=length(max(abs(at-middle)-middle,0));
                [branch] if (past>0)
                {
                    half3 country=FastLinearToSRGB(SAMPLE_TEXTURE2D_LOD(_Beyond,sampler_LinearClamp,(at-middle)/_LandSize.z+.5,0).rgb);
                    country=lerp(dot(country,half3(.3,.59,.11)).xxx,country,.45h)*half3(.30,.285,.265);
                    country*=(1-.45h*smoothstep(0,240,past))*(1-.6h*smoothstep(400,760,past));
                    c=lerp(c,country,smoothstep(0,1.2*m,past));
                }
                return FastSRGBToLinear(saturate(c));
            }

            half4 Frag(Print i):SV_Target
            {
                [branch] if (i.sheet==5) return half4(i.tint.rgb,i.tint.a*SAMPLE_TEXTURE2D_LOD(_UnitSigns,sampler_LinearClamp,i.uv,0).r);
                [branch] if (i.sheet==8) return SAMPLE_TEXTURE2D_GRAD(_Teams,sampler_TrilinearClamp,i.uv,ddx(i.uv),ddy(i.uv))*i.tint;
                [branch] if (i.sheet==4) return half4(SAMPLE_TEXTURE2D_LOD(_Picture,sampler_LinearClamp,i.uv,0).rgb,1)*i.tint;
                [branch] if (i.sheet==2 || i.sheet==6) return half4(HeldLand(i.uv,i.sheet==6),1)*i.tint;
                [branch] if (i.sheet>0 && i.sheet<10)
                {
                    float size=Size(abs(ddx(i.uv.x))*_LandSize.x);
                    half3 bare=i.sheet==9 ? SAMPLE_TEXTURE2D_LOD(_Fourth,sampler_TrilinearClamp,i.uv,size).rgb :
                        i.sheet==7 ? SAMPLE_TEXTURE2D_LOD(_Third,sampler_TrilinearClamp,i.uv,size).rgb :
                        i.sheet==3 ? SAMPLE_TEXTURE2D_LOD(_Other,sampler_TrilinearClamp,i.uv,size).rgb :
                        SAMPLE_TEXTURE2D_LOD(_Land,sampler_TrilinearClamp,i.uv,size).rgb;
                    return half4(FastSRGBToLinear(bare),1)*i.tint;
                }
                // Preserve the canvas pixel grid across the two texture formats.
                float texels = fwidth(i.uv.y)*_MainTex_TexelSize.w;
                float glyphHeight = _Glyphs_TexelSize.w*_MainTex_TexelSize.y;
                if (i.uv.y >= 1-glyphHeight)
                {
                    float2 uv = float2(i.uv.x,1-(1-i.uv.y)/glyphHeight);
                    float field = SAMPLE_TEXTURE2D_LOD(_Glyphs,sampler_Glyphs,uv,0).r;
                    float edge = clamp(.045*texels,.032,.31);
                    float threshold = .496-.007*saturate(texels-2);
                    half cover = smoothstep(threshold-edge,threshold+edge,field);
                    // Light adds up in linear space, where the edges of a dark letter on a light plate would vanish.
                    half light = saturate(8*dot(i.tint.rgb,half3(.2126,.7152,.0722)));
                    cover = lerp(1-(1-cover)*(1-cover),cover,light);
                    // The sheet knows its letters some five texels past their edge. The shadow fills that and fades out.
                    half under = i.sheet==10 ? .92h*(1-cover)*smoothstep(0,.34,field) : 0;
                    return half4(i.tint.rgb*cover/max(cover+under,1e-3),i.tint.a*(cover+under));
                }
                return SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv+float2(0,glyphHeight))*i.tint;
            }
            ENDHLSL
        }
    }
}
