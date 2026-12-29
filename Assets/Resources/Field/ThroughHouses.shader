// What stands behind a house, laid over the finished picture. The first pass draws the bodies on their own, the second
// a thin line round them wherever the picture shows something well in front of them, the third the fire of their fight.
Shader "Siltline/Through houses"
{
    Properties
    {
        _Tint ("Tint",Vector)=(1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off
        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Tint, _Middle, _Across, _Rise, _Look, _Sheet;
        CBUFFER_END
        TEXTURE2D(_Shapes);
        TEXTURE2D_FLOAT(_ShapeDepth);
        TEXTURE2D_FLOAT(_SceneDepth);

        // Compare in metres. A raw perspective depth difference is not a distance.
        float Separation(float depth,float scene)
        {
            if (IsPerspectiveProjection())
                return LinearEyeDepth(depth,_ZBufferParams)-LinearEyeDepth(scene,_ZBufferParams);
            #if UNITY_REVERSED_Z
            return (scene-depth)*(_ProjectionParams.z-_ProjectionParams.y);
            #else
            return (depth-scene)*(_ProjectionParams.z-_ProjectionParams.y);
            #endif
        }
        float Ahead(float depth,int2 at) { return Separation(depth,LOAD_TEXTURE2D(_SceneDepth,at).r); }
        // A sandbag, a kerb or his own arm is nearer than this. A house never is.
        half Hidden(float ahead) { return (half)smoothstep(1.5,2.5,ahead); }
        ENDHLSL

        Pass
        {
            Name "Bodies"
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float3 at : POSITION) : SV_POSITION { return TransformObjectToHClip(at); }
            half4 Frag() : SV_Target { return half4(_Tint.rgb,1); }
            ENDHLSL
        }

        Pass
        {
            Name "Outlines"
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Corner { float4 pixel : SV_POSITION; float2 at : TEXCOORD0; };

            Corner Vert(uint id : SV_VertexID)
            {
                Corner corner;
                corner.at=float2(id==1 || id==2 || id==4,id==2 || id==4 || id==5)*2-1;
                corner.pixel=TransformWorldToHClip(_Middle.xyz+_Across.xyz*corner.at.x+_Rise.xyz*corner.at.y);
                return corner;
            }

            static const int2 around[9]={ int2(0,0),int2(1,0),int2(-1,0),int2(0,1),int2(0,-1),int2(1,1),int2(-1,1),int2(1,-1),int2(-1,-1) };
            static const half share[9]={ .25,.125,.125,.125,.125,.0625,.0625,.0625,.0625 };

            // Whoever is only coming or going, in metres from the middle, how far round him, and how much of his line is there.
            float4 _Faint[32], _Faints;
            half There(float2 at)
            {
                half there=1;
                float nearest=1;
                for (int i=0;i<(int)_Faints.z;i++)
                {
                    float far=length(at-_Faint[i].xy)/_Faint[i].z;
                    if (far<nearest) { nearest=far; there=(half)_Faint[i].w; }
                }
                return there;
            }

            half4 Frag(Corner corner) : SV_Target
            {
                // On a dense screen the line is as wide to the eye as on a coarse one.
                int apart=max(1,(int)round(_Sheet.y/1300));
                int2 last=(int2)_Sheet.xy-1;
                float mine=UNITY_RAW_FAR_CLIP_VALUE;
                half cover=0, hidden=0, crease=0;
                half3 tint=0;
                for (int i=0;i<9;i++)
                {
                    int2 at=clamp((int2)(corner.pixel.xy*_Sheet.z)+around[i]*apart,0,last);
                    float depth=LOAD_TEXTURE2D(_ShapeDepth,at).r;
                    if (depth==UNITY_RAW_FAR_CLIP_VALUE) continue;
                    half part=share[i];
                    cover+=part;
                    hidden+=part*Hidden(Ahead(depth,at));
                    tint+=part*LOAD_TEXTURE2D(_Shapes,at).rgb;
                    if (i==0) mine=depth;
                    // A turret against its hull. Half a metre further away is another part.
                    else if (i<5 && mine!=UNITY_RAW_FAR_CLIP_VALUE && abs(Separation(mine,depth))>.6+3*apart*_Look.w) crease=1;
                }
                clip(hidden-.004);
                tint/=cover;
                // Inside it the house stays as it is.
                half light=max(smoothstep(.1,.6,cover)*(1-smoothstep(.75,1,cover)),.5*crease*smoothstep(.9,1,cover))*_Look.x;
                half dark=smoothstep(0,.2,cover)*(1-smoothstep(.2,.6,cover))*_Look.y*(1-light);
                // The ink of the unit signs.
                return half4(tint*light+half3(.006,.012,.017)*dark,light+dark)*(hidden/cover*There(corner.at*_Faints.xy));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Fire"
            ZWrite Off
            ZTest Always
            Blend OneMinusDstColor One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct Spark { float4 at : SV_POSITION; float3 shape : TEXCOORD0; half4 heat : COLOR; };

            Spark Vert(float3 at : POSITION,float3 shape : TEXCOORD0,half4 heat : COLOR)
            {
                Spark spark;
                spark.at=TransformWorldToHClip(at);
                spark.shape=shape;
                spark.heat=heat;
                return spark;
            }

            half4 Frag(Spark spark) : SV_Target
            {
                float2 at=spark.shape.xy;
                // Round: a flash with its glow. Otherwise a line that is brightest at its head.
                float rest=saturate(1-dot(at,at));
                float bright=spark.shape.z>.5 ? exp(-10*dot(at,at))*rest+.14*rest*rest*rest :
                    1.4*exp(-3.5*at.x*at.x)*saturate(1.2*(1-abs(at.x)))*(.15+.85*saturate(.5+.5*at.y));
                half3 light=spark.heat.rgb*(half)bright;
                // The middle of a flash is nearly white.
                light+=(half)(spark.shape.z>.5 ? .8*exp(-22*dot(at,at)) : 0)*half3(1,.9,.7);
                return half4(saturate(light*spark.heat.a*Hidden(Ahead(spark.at.z,(int2)(spark.at.xy*_Sheet.z)))),0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Scout edge"
            ZTest Always
            ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Corner { float4 pixel : SV_POSITION; float radius : TEXCOORD0; };
            Corner Vert(uint id : SV_VertexID)
            {
                Corner corner;
                float2 xy=float2(id==1 || id==2 || id==4,id==2 || id==4 || id==5)*2-1;
                corner.pixel=TransformObjectToHClip(float3(xy,0));
                corner.pixel.xy+=xy*2*corner.pixel.w/_Sheet.xy;
                corner.radius=length(TransformObjectToWorldDir(float3(0,0,1),false));
                return corner;
            }

            // One depth sample either side of the visible silhouette. A nearer roof wins on both sides.
            half4 Frag(Corner corner) : SV_Target
            {
                int2 last=(int2)_Sheet.xy-1;
                int2 p=clamp((int2)(corner.pixel.xy*_Sheet.z),0,last);
                float z=corner.pixel.z, r=corner.radius;
                float gap=Ahead(z,p);
                if (gap>r) discard;
                float4 adjacent=float4(Ahead(z,clamp(p+int2(1,0),0,last)),Ahead(z,clamp(p-int2(1,0),0,last)),
                    Ahead(z,clamp(p+int2(0,1),0,last)),Ahead(z,clamp(p-int2(0,1),0,last)));
                if (gap>=-r) return half4(0,0,0,any(adjacent < -r) ? _Look.y : 0);
                half rim=any(abs(adjacent)<=r) ? _Look.x*_Look.y : 0;
                return rim.xxxx;
            }
            ENDHLSL
        }
    }
}
