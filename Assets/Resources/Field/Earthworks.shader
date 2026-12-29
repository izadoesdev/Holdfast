Shader "Siltline/Earthworks"
{
    // Trench timber, sheet, stakes and sandbags. Colour comes from the vertices
    // (already in linear space, without any light in it); the pass adds a
    // fine grain along each piece so planks and bags don't read as flat plastic.
    // Loose earth takes its scan, tint and light from the ground it was dug from.
    Properties
    {
        _BaseMap ("Ground", 2D) = "white" {}
        _BaseColor ("Unused", Color) = (1,1,1,1)
        _Cutoff ("Unused", Float) = .5
        [HideInInspector] _Cull ("Cull, for the depth and shadow passes of Lit", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
            #pragma vertex Vert
            #include "FullPrecision.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"

            TEXTURE2D(_Crust);

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 color : COLOR; // Alpha on earth: how much of the ground it leaves bare.
                float2 grain : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vert(float3 position : POSITION, half3 normal : NORMAL, half4 color : COLOR, float2 grain : TEXCOORD0)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.color = color;
                o.grain = grain;
                o.fog = saturate(ClearAir(o.world));
                return o;
            }

            // The scan of bare earth, laid along the way this face looks. Thin earth ends in single crumbs, and between
            // them lies the ground itself. Every pass that draws earth has to ask this: depth is drawn first, and
            // nothing is painted where the colour pass has another shape.
            half4 Lies(Varyings i, out half3x2 lie)
            {
                half3 facing=abs(normalize(i.normal));
                lie=facing.y>.5h ? half3x2(1,0, 0,0, 0,1) : facing.x>facing.z ? half3x2(0,0, 0,1, 1,0) : half3x2(1,0, 0,1, 0,0);
                half4 crumb=SAMPLE_TEXTURE2D(_Crust,sampler_LinearRepeat,mul(i.world,lie)/15)*2-1;
                clip(.5h-i.color.a-.3h*crumb.a);
                return crumb;
            }

            void Thin(Varyings i)
            {
                half3x2 lie;
                UNITY_BRANCH if (i.grain.y>2.5) Lies(i,lie);
            }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma fragment Frag
            half Frag(Varyings i) : SV_Target
            {
                Thin(i);
                return i.clip.z;
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 Frag(Varyings i) : SV_Target
            {
                Thin(i);
                return half4(PackNormalWSToTexture(normalize(i.normal)),0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Earthworks"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            TEXTURE2D(_BaseMap);
            half _Urban;
            half4 _FreshEarth;

            half4 Frag(Varyings i) : SV_Target
            {
                // grain.x runs across a piece in metres; grain.y picks the pattern:
                // 0 or less wood, with the metres along it, 1 cloth, 2 metal, 3 earth, 4 whatever a spade turns up here. Fade it out once it would alias.
                float phase = i.grain.x;
                half resolved = 1-smoothstep(.12,.35,fwidth(phase*19));
                half cloth = (sin(phase*90)*sin(i.world.y*140))*.05;
                half kind = max(0,i.grain.y);
                half streak = kind > .5 && kind < 1.5 ? cloth : 0;
                UNITY_BRANCH if (kind<.5 && resolved>0)
                {
                    // Year rings that wander along the board, weathered fibres a hand to an arm long, and a few dark splits.
                    float ring = phase+.03*(Slow(float2(i.grain.y*.8,phase*5))-.5);
                    streak = (sin(ring*119+sin(ring*23)*2.1)*.5+.5)*.16h-.08h+.34h*(Slow(float2(i.grain.y*2.3,phase*70))-.5h)
                        -.45h*smoothstep(.86h,.95h,Slow(float2(i.grain.y*1.6+7,phase*110)));
                }
                half3 albedo = i.color.rgb*(1+streak*resolved);
                half3 n = normalize(i.normal);
                bool earth = kind > 2.5;
                UNITY_BRANCH if (earth)
                {
                    half3x2 lie;
                    half4 crumb=Lies(i,lie);
                    half3 surface=SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_LinearClamp,(i.world.xz-.5*_Vale.xy)/_Vale.z+.5,1.6).rgb;
                    // Under grass lies soil, under the desert's sand more of the same sand.
                    albedo=i.color.rgb*(kind>3.5 ? lerp(surface/_FreshEarth.rgb,1,_Urban) : 1)*Tone(crumb.b)*LandTint(i.world.y,_Urban);
                    n=normalize(n+mul(lie,crumb.rg));
                }
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                sun.shadowAttenuation = lerp(sun.shadowAttenuation,1,GetMainLightShadowFade(i.world));
                sun.color *= SampleMainLightCookie(i.world);
                half diffuse = (earth ? Sunlit(n,sun.direction,LooseSlopes) : saturate(dot(sun.direction,n)))*sun.shadowAttenuation;
                // Galvanised sheet catches a little of the sky.
                half sheen = kind > 1.5 && kind < 2.5 ? pow(saturate(dot(reflect(-sun.direction,n),half3(0,1,0))),6)*.2h : 0;
                half4 lamp = LampLight(i.world,n,earth ? LooseSlopes : 0);
                half3 color = (albedo*LandLight(n,sun.color,diffuse,Enclosed(i.clip))+sheen*sun.color*diffuse)*lamp.a+albedo*lamp.rgb;
                color=GroundShade(color,i.world.xz);
                return half4(ValleyMist(MixFog(color,i.fog),i.world),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
