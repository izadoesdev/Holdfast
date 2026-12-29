Shader "Siltline/Wire"
{
    SubShader
    {
        // Over the marks on the ground, under smoke and dust.
        Tags { "Queue"="Transparent-9" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                nointerpolation half3 colour : TEXCOORD1;
                noperspective float3 strip : TEXCOORD2; // off the middle and half the thickness in pixels, clear air
            };

            // StreetWires.cs: a point of the wire, which way it runs, then side, radius in metres and reflectance.
            Varyings Vert(float3 position : POSITION, float3 along : NORMAL, float3 wire : TEXCOORD0)
            {
                Varyings o;
                o.world=TransformObjectToWorld(position);
                float3 eye=GetWorldSpaceNormalizeViewDir(o.world), run=normalize(along);
                float3 across=normalize(cross(run,eye)+1e-5), toward=cross(across,run);
                // How many metres a pixel spans there. The strip reaches a pixel past the wire on either side.
                float pixel=2*TransformWorldToHClip(o.world).w/(abs(UNITY_MATRIX_P._m11)*_ScaledScreenParams.y);
                float reach=wire.y+pixel;
                o.world+=across*wire.x*reach;
                o.clip=TransformWorldToHClip(o.world);
                // A matt cylinder seen from the side, averaged over its width: the sun stands off the eye by `turn` round it.
                Light sun=GetMainLight();
                float3 beam=sun.direction-run*dot(sun.direction,run);
                float strong=length(beam), turn=acos(clamp(dot(beam,toward)/max(strong,1e-4),-1,1));
                float lit=.25*strong*((PI-turn)*cos(turn)+sin(turn));
                half3 sky=.5*(SampleSH(toward)+.5*(SampleSH(across)+SampleSH(-across)));
                o.colour=wire.z*(sun.color*lit+sky);
                o.strip=float3(wire.x*reach/pixel,wire.y/pixel,saturate(ClearAir(o.world)));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // The share of the pixel the wire really covers. A 9 mm wire is a fifth of a pixel from the height of play:
                // drawn that faint it stays whole and never flickers, where a mesh would break up into dashes.
                float cover=saturate(min(i.strip.x+.5,i.strip.y)-max(i.strip.x-.5,-i.strip.y));
                half3 colour=ValleyMist(MixFog(GroundShade(i.colour,i.world.xz),i.strip.z),i.world);
                return half4(colour,cover*BorderVisibility(i.world.xz));
            }
            ENDHLSL
        }
    }
}
