Shader "Siltline/Ruts"
{
    Properties
    {
        [MainTexture] _BaseMap ("Ground", 2D) = "gray" {}
        _Urban ("Moist soil", Float) = 0
        [HideInInspector] _Taken ("Stencil bit of the ground that has its print: 4 boots, 8 wheels", Float) = 4
    }
    SubShader
    {
        // A wheel's print lies in the ground it is pressed into, under every other mark.
        Tags { "Queue"="Transparent-11" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // What the rut leaves of the light on the ground, plus the floor it has pressed flat.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1
            // The ground keeps its last print. The newest is drawn first, and no older one adds its light and shade to it.
            Stencil { Ref [_Taken] ReadMask [_Taken] WriteMask [_Taken] Comp NotEqual Pass Replace }
            HLSLPROGRAM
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
            #include "Sight.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            half _Urban;
            CBUFFER_END

            // FieldEffects.WheelPrint: across the strip, depth against half a metre, along it.
            // FieldEffects.Bootprint, where alpha is 0: metres across the sole, depth against 10 cm, metres along it.
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 mark : TEXCOORD1;
                half2 fog : TEXCOORD2; // and whether it is a boot
            };

            Varyings Vert(float3 position : POSITION, float4 mark : COLOR)
            {
                Varyings o;
                o.world=TransformObjectToWorld(position);
                o.clip=TransformWorldToHClip(o.world);
                o.mark=mark.a>.5 ? float3((mark.r*2-1)*1.6,mark.g*.5,mark.b*3) : float3((mark.r*2-1)*.15,mark.g*.1,(mark.b*2-1)*.25);
                o.fog=half2(saturate(ClearAir(o.world)),1-mark.a);
                return o;
            }

            // The same for a boot: a wide ball, a narrow waist that touches less, a heel edge. Sand slumps back over its rim.
            float Sole(float2 xy, float2 at, float depth, half fine, half dry, out half floored)
            {
                half crumb=fine*(.6h*Slow(xy/.03)+.4h*Slow(xy/.012)-.5h);
                float front=smoothstep(-.05,.05,at.y), end=max(0,abs(at.y+.004)-.105);
                float wide=lerp(.036,.05,front)-.008*exp(-pow((at.y+.03)/.03,2));
                // The side is as steep as the soil stands, dry sand at its 28 degrees of friction (Laws.Sand): the deeper, the wider
                // it slumps, here more than there. It holds no lugs.
                float bank=max(.006,depth*lerp(.35,1.88,dry));
                float past=length(float2(max(0,abs(at.x)-wide+.03),end))-.03+.012*crumb+.3*dry*bank*(Slow(xy/.06)-.5);
                float wall=smoothstep(-.3*bank,.7*bank,past);
                float rim=smoothstep(.3*bank,bank,past)*(1-smoothstep(bank,bank+.024,past));
                half waist=exp(-pow((at.y+.03)/.022,2));
                half lugs=fine*(1-dry*smoothstep(.01,.03,depth))*(.5h+.5h*cos(6.2832*at.y/.026))*(1-waist);
                floored=(1-wall)*(1-.5h*waist);
                // The heel is 12 mm high, so the arch stays that much behind.
                return depth*(.25*rim*(1+crumb)-(1-wall)*(1-min(.4,.012/max(.001,depth))*waist-.25*lugs)+.12*(1-wall)*crumb);
            }

            // Height of a print over the ground around it, in metres. Sides are measured in half treads, `along` in bars.
            // The floor ends near 1 and the soil it squeezed out lies up to 1.6, in lumps, never as a ruled edge.
            float Profile(float2 xy, float2 mark, float depth, half boot, half fine, half dry, out half floored)
            {
                if (boot>.5h) return Sole(xy,mark,depth,fine,dry,floored);
                half crumb=fine*(.65h*Slow(xy/.13)+.35h*Slow(xy/.05)-.5h), lump=Slow(xy/.37);
                float a=abs(mark.x)+.2*(Slow(xy/.7)-.5)+.62*crumb;
                float wall=smoothstep(.78,1.1,a);
                float rim=smoothstep(.95,1.15,a)*(1-smoothstep(1.2,1.55,a))*smoothstep(.3,.6,lump)*(1+2.2*crumb);
                // Clods and sand fall back in from the walls.
                half fallen=smoothstep(.5h,.68h,Slow(xy/.24+7)+.5h*crumb)*smoothstep(.1,.8,a);
                // Shoes and lugs leave a bar every 20 cm all along, here crisp and there half filled.
                half crisp=lerp(.45h,1,smoothstep(.3h+.2h*dry,.65h+.2h*dry,Slow(xy/1.5+3)))*(1-fallen);
                // Damp soil drops crumbs of a few centimetres on the floor behind the wheel.
                half bits=fine*(1-dry)*smoothstep(.6h,.78h,Slow(xy/.075+21))*smoothstep(.3h,.6h,Slow(xy/.6+11));
                floored=(1-wall)*(1-fallen)*(1-.8h*bits);
                return depth*(lerp(.5,.85,smoothstep(.014,.045,depth))*rim-(1-wall)*(1-.7*fallen))+(1-wall)*(min(.016,.4*depth)*fine*crisp*cos(6.2832*mark.y)+min(.02,depth)*crumb+min(.022,.5*depth)*bits);
            }

            // The pressed ground keeps its own colour. All else is slope, shadow and sky. Returns the light
            // it adds and how much of the picture below stays.
            half4 Press(float2 xy, float3 mark, half boot, half3 ground, half damp, half3 up, half3 sun, float3 ray, half lit, half hidden, half4 lamp, out half over, out half floored)
            {
                float2 across=Gradient(xy,mark.x), ahead=Gradient(xy,mark.z);
                float pixel=max(length(ddx(xy)),length(ddy(xy))), reach=max(boot>.5h ? .004 : .012,pixel), depth=mark.y;
                half fine=1-(boot>.5h ? smoothstep(.006,.02,pixel) : smoothstep(.04,.12,pixel)), other;
                float2 at=mark.xz;
                float here=Profile(xy,at,depth,boot,fine,1-damp,floored);
                float2 east=float2(reach,0), north=float2(0,reach);
                float2 slope=float2(Profile(xy+east,at+float2(dot(across,east),dot(ahead,east)),depth,boot,fine,1-damp,other)-here,
                                    Profile(xy+north,at+float2(dot(across,north),dot(ahead,north)),depth,boot,fine,1-damp,other)-here)/reach;
                slope*=min(1,.85/max(.01,length(slope)));
                half3 n=normalize(up-half3(slope.x,0,slope.y));
                // A wall throws its shadow over the floor. Look up-sun once near it and once further off.
                float low=length(ray.xz), rise=ray.y/max(.05,low);
                float2 toward=ray.xz/max(.05,low)*depth/max(.25,rise);
                float2 close=.4*toward, full=.85*toward;
                float near=Profile(xy+close,at+float2(dot(across,close),dot(ahead,close)),depth,boot,fine,1-damp,other)-here-length(close)*rise;
                float far=Profile(xy+full,at+float2(dot(across,full),dot(ahead,full)),depth,boot,fine,1-damp,other)-here-length(full)*rise;
                half shaded=saturate(max(near,far)/(.2*depth+.002));

                // The sides hide some of the sky from the floor, as those of a long groove do from its middle, and give back what the
                // ground reflects of it. They hide none of the sun but where their shadow falls.
                const half3 eye=half3(.2126,.7152,.0722);
                float steep=max(0,-here)*(boot>.5h ? 22 : length(across));
                half open=1-(1-rsqrt(1+steep*steep))*(1-saturate(dot(ground,eye)));
                half3 level=LandLight(up,sun,Sunlit(up,ray,LooseSlopes)*lit,hidden)*lamp.a+lamp.rgb;
                half3 light=LandLight(n,sun,Sunlit(n,ray,LooseSlopes)*lit*(1-.85h*shaded),1-(1-hidden)*open)*lamp.a+lamp.rgb;
                half pressed=smoothstep(.002,.012,depth);
                // Moist soil comes up under the weight. On hard ground only the dirt of the tread stays.
                half deep=smoothstep(.014,.045,depth);
                half tone=1-floored*lerp(.07h+.16h*Slow(xy/.37),(.3h+.16h*Slow(xy/.37))*damp,deep);
                half share=tone*dot(light,eye)/max(1e-4,dot(level,eye));
                // What stood up is crushed flat, so the floor hides it. Beside it the ground only takes light and shade.
                // Dry sand runs back into a footprint and looks as it did.
                half crushed=lerp(.68h,.94h,deep)*pressed*floored*(boot>.5h ? damp : 1);
                over=crushed*tone+(1-crushed)*max(0,share-1);
                half3 colour=ground*lerp(level,light,crushed*tone/max(1e-4,over));
                return half4(colour,(1-crushed)*min(share,1));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 xy=i.world.xz, uv=(xy-.5*_Vale.xy)/_Vale.z+.5;
                half3 up=normalize(cross(ddy(i.world),ddx(i.world)));
                up*=up.y<0 ? -1 : 1;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 ground=SAMPLE_TEXTURE2D_BIAS(_BaseMap,sampler_BaseMap,uv,1).rgb*LandTint(i.world.y,_Urban);
                half over, floored, seen=BorderVisibility(xy);
                half4 print=Press(xy,i.mark,i.fog.y,ground,_Urban,up,sun.color*SampleMainLightCookie(i.world),sun.direction,sun.shadowAttenuation,Enclosed(i.clip),LampLight(i.world,up,LooseSlopes),over,floored);
                // Beside the print the ground is free for an older one.
                if (floored<=0 && max(over,1-print.a)<.008h) discard;
                half3 colour=ValleyMist(MixFog(GroundShade(print.rgb,xy),i.fog.x),i.world);
                return half4(colour*over*seen,1-lerp(1,print.a,seen));
            }
            ENDHLSL
        }
        // Top-down impressions for the snow history. No lighting or camera data.
        Pass
        {
            Name "PackSnow"
            Tags { "LightMode"="PackSnow" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One
            BlendOp Max
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Project
            #pragma fragment Press
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Vale;
            CBUFFER_START(UnityPerMaterial)
            half _Urban;
            CBUFFER_END
            struct Impression { float4 clip : SV_POSITION; float edge : TEXCOORD0; };
            Impression Project(float3 stamp : POSITION)
            {
                Impression o;
                o.clip=float4(2*stamp.xy/_Vale.xy-1,0,1);
                #if UNITY_UV_STARTS_AT_TOP
                    o.clip.y=-o.clip.y;
                #endif
                o.edge=stamp.z;
                return o;
            }
            half4 Press(Impression i) : SV_Target
            {
                return half4(1-.5*abs(i.edge),0,0,1);
            }
            ENDHLSL
        }
    }
}
