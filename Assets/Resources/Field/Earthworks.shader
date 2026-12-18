Shader "Siltline/Earthworks"
{
    // Trench timber, sheet, stakes and sandbags. Colour comes from the vertices
    // (already in linear space, with depth shading baked in); the pass adds a
    // fine grain along each piece so planks and bags don't read as flat plastic.
    Properties
    {
        _BaseMap ("Unused", 2D) = "white" {}
        _BaseColor ("Unused", Color) = (1,1,1,1)
        _Cutoff ("Unused", Float) = .5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Earthworks"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 color : COLOR;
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
                o.fog = ComputeFogFactor(o.clip.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // grain.x runs across a piece in metres; grain.y picks the pattern:
                // 0 wood, 1 cloth, 2 metal, 3 earth. Fade it out once it would alias.
                float phase = i.grain.x;
                half resolved = 1-smoothstep(.12,.35,fwidth(phase*19));
                half wood = (sin(phase*119+sin(phase*23)*2.1)*.5+.5)*.16-.08;
                half cloth = (sin(phase*90)*sin(i.world.y*140))*.05;
                half kind = i.grain.y;
                half streak = kind < .5 ? wood : kind < 1.5 ? cloth : kind < 2.5 ? 0 : (sin(phase*61)*.5+.5)*.08-.04;
                half3 albedo = i.color.rgb*(1+streak*resolved);
                half3 n = normalize(i.normal);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                sun.shadowAttenuation = lerp(sun.shadowAttenuation,1,GetMainLightShadowFade(i.world));
                sun.color *= SampleMainLightCookie(i.world);
                half diffuse = saturate(dot(sun.direction,n))*sun.shadowAttenuation;
                half3 indirect = SkyFill()*half3(.33,.401,.48)*(.78h+.22h*n.y);
                // Galvanised sheet catches a little of the sky.
                half sheen = kind > 1.5 && kind < 2.5 ? pow(saturate(dot(reflect(-sun.direction,n),half3(0,1,0))),6)*.2h : 0;
                half3 color = albedo*(indirect+sun.color*diffuse*.59+FlashLight(i.world,n))+sheen*sun.color*diffuse;
                color=GroundShade(color,i.world.xz);
                return half4(ValleyMist(MixFog(color,i.fog),i.world),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
