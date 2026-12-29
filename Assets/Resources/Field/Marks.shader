Shader "Siltline/Marks"
{
    // Bullet holes, scorched walls and ground, blood, soot over burnt windows, and cloth on a line. The colour is what the mark reflects, so it stands in the
    // same sun, shade, moon and lamplight as the wall or the sand it lies on.
    Properties
    {
        [HideInInspector] _Again("Drawn once more to weigh it, without a trace",Float)=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1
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
            half _Again;

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half4 colour : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            // Soot and cloth end softly. They come with a blue below zero.
            Varyings Vert(float3 position : POSITION, half4 colour : COLOR)
            {
                Varyings o;
                o.world=TransformObjectToWorld(position);
                o.clip=TransformWorldToHClip(o.world);
                o.colour=colour;
                o.fog=saturate(ClearAir(o.world));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half cover=i.colour.a;
                float2 xy=i.world.xz, at=xy+i.world.y*float2(.73,.41);
                // Plaster chips and sand soaks grain by grain: it breaks the edge up and leaves the middle whole.
                // Grain finer than a pixel evens out to the same cover.
                float pixel=max(length(ddx(i.world)),length(ddy(i.world)));
                half grain=(Slow(at/.12)-.5h)*(1-smoothstep(.05,.12,pixel))+(Slow(at/.035)-.5h)*(1-smoothstep(.015,.035,pixel));
                cover=saturate(cover*(1+(i.colour.b<0 ? .6h : 2)*grain*(1-cover)))*BorderVisibility(xy);
                half3 n=normalize(cross(ddy(i.world),ddx(i.world)));
                n*=dot(n,GetWorldSpaceNormalizeViewDir(i.world))<0 ? -1 : 1;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                sun.shadowAttenuation=lerp(sun.shadowAttenuation,1,GetMainLightShadowFade(i.world));
                half3 light=sun.color*SampleMainLightCookie(i.world);
                // Sand lies in ripples and clods. A wall is flat, and so is the hole in it.
                half spread=LooseSlopes*smoothstep(.5,.8,n.y);
                half4 lamp=LampLight(i.world,n,spread);
                half3 lit=abs(i.colour.rgb)*(LandLight(n,light,Sunlit(n,sun.direction,spread)*sun.shadowAttenuation,Enclosed(i.clip))*lamp.a+lamp.rgb);
                return half4(ValleyMist(MixFog(GroundShade(lit,xy),i.fog),i.world),cover*(1-_Again));
            }
            ENDHLSL
        }
    }
}
