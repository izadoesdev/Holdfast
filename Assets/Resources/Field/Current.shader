Shader "Siltline/Alder River"
{
    Properties
    {
        _MainTex ("Flow noise",2D)="white"{}
        _RiverTime ("Field time",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _RiverTime;
            float _RiverLength;
            float _Frostmill;
            float4 _NorthWake, _SouthWake;
            float4 _OuterRipple, _InnerRipple;

            half Wake(float2 xy,float4 boat,half wave)
            {
                float speed=length(boat.zw);
                float2 dir=boat.zw/max(.001,speed);
                float2 delta=xy-boat.xy;
                float trail=1.64-dot(delta,dir);
                float across=abs(dot(delta,dir.yx*float2(-1,1)));
                float edge=across-.18-.31*trail+(wave-.25)*.44;
                half bow=1-smoothstep(.035,.23,abs(edge));
                half crest=1-smoothstep(.01,.15,abs(edge+.46));
                half churn=(1-smoothstep(.12,.86,across))*smoothstep(3.1,3.8,trail);
                half fade=smoothstep(-.1,.91,trail)*(1-smoothstep(2,4+speed*6,trail));
                return (bow+.45*crest+.83*churn)*fade*speed*smoothstep(.07,.42,wave);
            }
            struct Varying { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float2 flow:TEXCOORD1; half fog:TEXCOORD2; half sunPath:TEXCOORD3; };
            Varying Vert(float3 pos:POSITION,float2 uv:TEXCOORD0)
            {
                Varying o;
                o.world = TransformObjectToWorld(pos);
                o.pos = TransformWorldToHClip(o.world);
                o.flow = uv;
                o.fog = ComputeFogFactor(o.pos.z);
                // Orthographic rays are parallel. The flat-water reflection is
                // shared across the reach; ripples below break it into flecks.
                float3 reflected=reflect(-GetMainLight().direction,float3(0,1,0));
                o.sunPath=smoothstep(.78,1.0,dot(reflected,GetWorldSpaceNormalizeViewDir(o.world)));
                return o;
            }
            half4 Frag(Varying v):SV_Target
            {
                float t=_RiverTime;
                float2 xy=v.world.xz;
                float2 p=float2(v.flow.x,xy.y);
                float2 drift = float2(sin(p.y*.44+t*.29)*.06,t*.072);
                half ripples=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,p/float2(8.2,19.3)+drift).r;
                half curl=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,(p.yx+xy.yx*.85)/float2(3.7,8.3)+float2(t*.044,0)).b;
                float depth=max(0,(v.flow.y-abs(p.x)-.24)/3.85);
                half bank=1-smoothstep(.02,.42,depth+(ripples-.23)*.15);
                half3 water=lerp(half3(.025,.109,.139),half3(.074,.24,.208),1-smoothstep(.12,1.7,depth));
                water=lerp(water,half3(.257,.254,.149),.72*bank);
                half nearWater=1-smoothstep(22,61,unity_OrthoParams.y);
                half wave=ripples*.54+curl*.46;
                // Crossed wave trains drift downstream. Keep phases in float:
                // a half loses the small ripples at the far end of the map.
                float2 tilt=0;
                half focus=0;
                if (nearWater>0)
                {
                    float3 phase=p.x*float3(3.8,-6.1,11.3)+p.y*float3(7.2,3.7,4.9)
                                +t*float3(4.2,2.6,5.1)+float3(curl,ripples,wave)*3.1;
                    float3 crest=cos(phase);
                    tilt=nearWater*float2(dot(crest,float3(.037,-.061,.048)),
                                         dot(crest,float3(.071,.037,.021)));
                    // Refracted bands concentrate around intersecting crests.
                    half bands=abs(crest.x+crest.y+.46*crest.z);
                    focus=nearWater*(1-smoothstep(.04,.31,bands))
                         *smoothstep(.04,.27,depth)*(1-smoothstep(.33,1.19,depth));
                }
                // Refract the bed, never the surface foam or the boat wakes.
                half bed=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,(xy+tilt*min(depth,1.2))/4.63).g;
                water+=half3(.094,.071,.033)*bank*smoothstep(.21,.4,bed);
                half reflection=(1-smoothstep(.1,1.05,depth+.32*(wave-.21)))*
                    smoothstep(-.4,.79,sin(xy.y*.94)+.65*sin(xy.y*2.38+wave*5));
                water=lerp(water,half3(.046,.105,.064),reflection*.51);
                half glint=smoothstep(.38,.61,wave);
                water+=half3(.055,.102,.145)*smoothstep(.06,.38,wave);
                // A short broken line of foam follows the sampled bed, not
                // a fixed distance from the centre of a bend.
                half shore=1-smoothstep(.01,.075,abs(depth-.072+(curl-.21)*.12));
                water+=half3(.51,.56,.47)*shore*smoothstep(.18,.39,ripples)*nearWater;
                float4 boat=xy.y>110 ? _NorthWake : _SouthWake;
                water+=half3(.58,.72,.72)*Wake(xy,boat,wave);
                if (xy.y>214 && xy.y<238)
                {
                    half ripple=Wake((xy-_OuterRipple.xy)*3.8,float4(0,0,_OuterRipple.zw),wave)
                               +Wake((xy-_InnerRipple.xy)*3.8,float4(0,0,_InnerRipple.zw),wave);
                    water+=half3(.31,.43,.44)*ripple;
                }
                // Turbulence trails behind each pair of bridge piers.
                float downstream=min(abs(xy.y-43),min(abs(xy.y-108),abs(xy.y-192)));
                downstream=min(downstream,min(abs(xy.y-270),abs(xy.y-348)));
                float stream=abs(abs(p.x)-5.6-.21*sin(xy.y*2.4+t*2.6));
                half riffle=(1-smoothstep(.14,.87,stream))*(1-smoothstep(3.1,7,downstream));
                water+=half3(.35,.44,.46)*riffle*smoothstep(.19,.43,wave);
                // A rising fish leaves two expanding rings. Keep their whole
                // lifespan inside each cell and fade before individual rings alias.
                if (nearWater>0)
                {
                    float2 cell=floor(xy/7);
                    float seed=frac(dot(cell,float2(.75487767,.56984029)));
                    float age=frac(t*.113+seed)*8.85;
                    float2 center=(cell+.5)*7+1.05*sin(float2(31,53)*seed);
                    float r=length(xy-center+float2(0,.26*age))-.48*age;
                    float width=max(.024,fwidth(r));
                    half rings=1-smoothstep(.004,width+.012,min(abs(r),abs(r+.18)));
                    water+=half3(.31,.39,.39)*rings*nearWater*smoothstep(0,.28,age)
                        *(1-smoothstep(.6,2.35,age))*smoothstep(.055,.29,depth);
                }
                Light l=GetMainLight(TransformWorldToShadowCoord(v.world));
                half3 light=SampleMainLightCookie(v.world)*l.shadowAttenuation;
                water*=.54+.54*light;
                if (nearWater>0)
                {
                    half3 normal=normalize(float3(tilt.x,1,tilt.y));
                    half3 eye=GetWorldSpaceNormalizeViewDir(v.world);
                    half horizon=1-saturate(dot(eye,normal));
                    half fresnel=.032h+.72h*horizon*horizon*horizon;
                    half3 sky=lerp(half3(.24,.46,.68),half3(.86,.88,.84),horizon);
                    water=lerp(water,sky,fresnel*nearWater*(1-.68*bank));
                    half shine=pow(saturate(dot(normal,SafeNormalize(eye+l.direction))),96);
                    water+=light*l.color*(half3(.12,.15,.095)*focus*(.5+bed)
                                         +shine*nearWater*(.07+.51*glint));
                }
                half sheen=nearWater*v.sunPath*(1-bank);
                water+=half3(.98,.84,.59)*light*(glint*glint*(.21+.24*nearWater+1.12*sheen)
                    +sheen*.13*smoothstep(.17,.5,wave));
                if (_Frostmill>0)
                {
                    // Still shelf ice hugs the shallow bed. Keep the water
                    // around the working quay and the deep channel open.
                    half grit=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,xy/2.81).b;
                    half edge=depth+.28*(bed-.24)+.11*(grit-.24);
                    half shelf=(1-smoothstep(.19,.235,edge))*smoothstep(1.3,3.1,abs(p.x));
                    float2 quay=abs(xy-float2(74,154))-float2(2,5);
                    shelf*=smoothstep(0,1.8,max(quay.x,quay.y));
                    half rim=smoothstep(.09,.2,edge);
                    half3 ice=lerp(half3(.56,.7,.82),half3(.21,.4,.54),rim);
                    ice*=.69+.47*grit+.25*bed;
                    water=lerp(water,ice*(.54+.54*light),shelf);
                }
                half outside=max(-xy.y,xy.y-_RiverLength);
                return half4(lerp(MixFog(water,v.fog),unity_FogColor.rgb,smoothstep(0,8,outside)),1);
            }
            ENDHLSL
        }
        // Depth priming draws every opaque surface into depth first, then
        // lights each pixel once. A surface without this pass would vanish.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float3 pos:POSITION):SV_POSITION { return TransformObjectToHClip(pos); }
            half Frag(float4 pos:SV_POSITION):SV_Target { return pos.z; }
            ENDHLSL
        }
    }
}
