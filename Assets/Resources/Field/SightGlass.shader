// The rear lens of a sight, for the one man whose eyes the player borrows. The world behind it is the
// picture that is already there. The aiming mark is drawn by direction, as a collimator throws it: it
// lies on the bore's line wherever the eye is, and is as sharp as the target.
Shader "Siltline/Sight glass"
{
    Properties
    {
        _Mark ("Which aiming mark", Float) = 0
        _Size ("Half width and height of the glass in metres, 1 for a window", Vector) = (.017,.017,0,0)
        _Light ("Radius of the exit pupil, its distance and the eye's pupil in metres", Vector) = (.0055,.077,.0015,0)
        _From ("Where the eye has settled, in the space of the glass", Vector) = (0,0,.077,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+100" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite Off
            // The colour comes ready, the alpha says how much of the world comes through.
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Size, _Light, _From;
                float _Mark;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 at : TEXCOORD0;
                nointerpolation float3 eye : TEXCOORD1;
            };

            float Over()
            {
                return _Size.z>.5 ? 1 : 1.08;
            }

            Varyings Vert(float3 at : POSITION)
            {
                Varyings o;
                // A round glass runs on under its ring, so that the lens' blur finds no edge.
                o.at=at*float3(_Size.xy*Over(),1);
                o.eye=TransformWorldToObject(GetCameraPositionWS());
                o.position=TransformObjectToHClip(o.at);
                return o;
            }

            static const float Minute=.000290888; // a minute of arc as a slope

            // One and a half pixels at least, or the thin lines of a true mark break up.
            float Stroke(float off,float wide,float pixel)
            {
                return saturate((max(wide*Minute,1.5*pixel)*.5-abs(off))/pixel+.5);
            }

            float Dot(float2 slope,float2 at,float radius,float pixel)
            {
                return saturate((max(radius*Minute,1.2*pixel)-length(slope-at*Minute))/pixel+.5);
            }

            // A straight stroke from a to b, all in minutes of arc.
            float Line(float2 slope,float2 a,float2 b,float wide,float pixel)
            {
                float2 along=(b-a)*Minute, p=slope-a*Minute;
                return Stroke(length(p-along*saturate(dot(p,along)/dot(along,along))),wide,pixel);
            }

            float Chevron(float2 slope,float low,float size,float pixel)
            {
                return max(Line(slope,float2(0,-low),float2(-size,-low-size*1.4),3,pixel),
                    Line(slope,float2(0,-low),float2(size,-low-size*1.4),3,pixel));
            }

            // The numbers are those of Art/sights.py. A telescope's mark has the size the eye sees, power included.
            float Mark(float2 slope,float pixel)
            {
                float2 side=float2(abs(slope.x),slope.y);
                int kind=(int)(_Mark+.5);
                // The picture spans 90 degrees on a screen that fills less of the player's own sight, so
                // the fine marks of the telescopes are drawn at twice their size.
                if (kind>2 && kind<7) { slope*=.5; side*=.5; pixel*=.5; }
                // M157: a bold circle round a point.
                if (kind==0) return max(Stroke(length(slope)-34*Minute,4,pixel),Dot(slope,0,2,pixel));
                // EOTech: a ring of 68 minutes round a point of one, with four short strokes outward.
                if (kind==1) return max(max(Stroke(length(slope)-34*Minute,2,pixel),Dot(slope,0,.5,pixel)),
                    max(Line(side,float2(34,0),float2(44,0),2,pixel),Line(float2(slope.x,abs(slope.y)),float2(0,34),float2(0,44),2,pixel)));
                // 1P87: a point between two level bars.
                if (kind==2) return max(Dot(slope,0,1,pixel),Line(side,float2(16,0),float2(40,0),3,pixel));
                // A fine cross, open in the middle, with heavy ends.
                if (kind==3) return max(max(Line(side,float2(6,0),float2(120,0),1,pixel),Line(float2(slope.x,abs(slope.y)),float2(0,6),float2(0,120),1,pixel)),
                    max(max(Line(side,float2(120,0),float2(420,0),14,pixel),Line(slope,float2(0,-120),float2(0,-420),14,pixel)),Dot(slope,0,1,pixel)));
                // PSO-1: four chevrons, one below the other, and the scale beside the first.
                if (kind==4)
                {
                    float mark=max(Chevron(slope,0,14,pixel),max(Chevron(slope,50,10,pixel),max(Chevron(slope,85,10,pixel),Chevron(slope,120,10,pixel))));
                    for (int i=2;i<=10;i++)
                        mark=max(mark,Line(side,float2(13.75*i,0),float2(13.75*i,i==5 || i==10 ? -26 : -14),2,pixel));
                    return mark;
                }
                // 1P78: a pointed post from below and one from either side.
                if (kind==6) return max(Line(slope,float2(0,0),float2(0,-420),9,pixel),Line(side,float2(60,0),float2(420,0),9,pixel));
                // A point alone.
                return kind==7 ? Dot(slope,0,2,pixel) : 0;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 from=abs(i.at.xy)/_Size.xy;
                float out01=_Size.z>.5 ? max(from.x,from.y) : length(from);
                clip(Over()-out01);
                float3 ray=i.at-i.eye;
                float2 slope=float2(ray.x,ray.y)/max(1e-4,-ray.z);
                float pixel=max(length(ddx(slope)),length(ddy(slope)));
                // Light leaves the sight through a small disc at the relief. Where a ray to this eye misses it, the glass is black.
                float3 settled=i.at-_From.xyz;
                float2 leaves=i.at.xy-settled.xy/max(1e-4,-settled.z)*_Light.y;
                float shown=1-smoothstep(_Light.x-_Light.z,_Light.x+_Light.z,length(leaves));
                float edge=smoothstep(.84,Over(),out01);
                float through=.92*shown*(1-.6*edge);
                half3 sky=SampleSH(TransformObjectToWorldDir(float3(0,.6,.8)));
                half3 light=sky*(.004+.05*edge*edge*saturate(.5+.7*i.at.y/_Size.y));
                float mark=Mark(slope,pixel)*shown;
                // Collimators glow red. A telescope's mark is etched, and black.
                bool lit=_Mark<2.5 || _Mark>6.5;
                return half4(light+mark*lit*half3(1.1,.075,.03),through*(1-.9*mark));
            }
            ENDHLSL
        }
    }
}
