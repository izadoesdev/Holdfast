// The houses of a surveyed city and the walls round their yards (CityPicture.cs). A block of them is one mesh in world space.
Shader "Siltline/City"
{
    Properties
    {
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    HLSLINCLUDE
    #pragma target 3.5
    #include "FullPrecision.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    TEXTURE2D_ARRAY(_CityColour);
    SAMPLER(sampler_CityColour);
    TEXTURE2D_ARRAY(_CityRelief);
    SAMPLER(sampler_CityRelief);
    TEXTURE2D_FLOAT(_CityHomes); // a texel per house: its middle, whether it is drawn on its own or fell silent, a number between 0 and 1

    // HouseMesh.Skin
    #define BRICK 0
    #define PLASTER 2
    #define ROOF 5
    #define GLASS 9
    #define BARS 10
    #define CLOTH 13
    #define INSIDE 14
    #define LATTICE 16
    #define RUBBLE 17
    #define SKINS 18

    // The tile of Art/city_walls.py, how many of them go to the metre along and up, and how rough and how metallic it is.
    static const float4 Tiles[SKINS]={
        float4(0,.5,1/2.04,.9), float4(1,.3125,.3125,.9), float4(2,.25,.25,.9), float4(3,1/3.6,1/3.6,.9), float4(4,.5,.5,.9),
        float4(5,.25,.25,.9), float4(6,.5,.5,.6), float4(7,.5,1/2.1,.6), float4(15,1,1,.6), float4(15,1,1,.1),
        float4(12,1/1.1,1/1.1,.6), float4(8,1/1.5,1/1.5,.55), float4(9,.5,.5,.6), float4(10,1,1,1), float4(11,.25,.25,1),
        float4(15,1,1,1), float4(13,1/.9,1/.9,.9), float4(14,.25,.25,1)
    };

    struct Attributes
    {
        float3 at : POSITION;
        half4 normal : NORMAL; // w: how far behind its wall a pane really is that is laid on it, in 2 m
        half4 tint : COLOR; // alpha is how worn it is
        float2 along : TEXCOORD0; // metres along and up the surface, a 128th
        float2 rain : TEXCOORD1; // metres above the ground and below the top of the wall, a 16th
        float4 home : TEXCOORD2; // the number of its house in two bytes, HouseMesh.Skin, which wall of the house; the top bit is a yard's
    };

    struct Home
    {
        float2 middle;
        float seed;
        uint skin, wall;
        bool hidden, dark;
    };

    #if defined(_ALONE)
    // One house drawn on its own because somebody looks into it or because it is damaged.
    float4 _House; // its middle and the direction of its x axis, z lies a quarter turn clockwise from that
    float4 _Broken; // the height of its ground, how many holes, how many of its panes are out from 0 to 1, the height its walls end at
    float4 _Low[2]; // how high it is drawn in metres above its ground: all but the outer walls, then those facing -z, +z, -x and +x
    #define HOLES 32
    float4 _Holes[2*HOLES]; // middle and half the size, in the frame of the house
    #include "Tears.hlsl"
    #endif

    Home Read(Attributes input)
    {
        uint4 packed=uint4(input.home*255+.5);
        uint number=packed.x+256*(packed.y&127u);
        float4 kept=LOAD_TEXTURE2D_LOD(_CityHomes,int2(number&127u,number>>7),0);
        Home home;
        home.middle=kept.xy;
        home.seed=kept.w;
        home.skin=packed.z;
        home.wall=packed.w;
        uint state=uint(kept.z+.5);
        // A house that is drawn alone leaves the walls round its yard where they are.
        home.hidden=(state&1u)!=0u && packed.y<128u;
        home.dark=(state&2u)!=0u;
        #if defined(_ALONE)
        if (_House.z!=0 || _House.w!=0) home.hidden=false;
        #endif
        return home;
    }

    // No triangle comes of three corners at one point outside the picture.
    float4 Hide(float4 clip,bool hidden) { return hidden ? float4(2,2,2,1) : clip; }

    half3 Linear(half3 c) { return c*(c*(c*.305306011h+.682171111h)+.012522878h); }

    #if defined(_ALONE)
    float3 Local(float3 world)
    {
        float2 off=world.xz-_House.xy;
        return float3(dot(off,_House.zw),world.y-_Broken.x,dot(off,float2(_House.w,-_House.z)));
    }

    // Rounded corners: a shell takes no square out of a wall.
    float Outside(float3 at,int hole,bool deck)
    {
        float3 d=abs(at-_Holes[2*hole].xyz)-_Holes[2*hole+1].xyz;
        float2 side=deck ? d.xz : float2(max(d.x,d.z),d.y);
        return length(max(side+.3,0))-.3+min(max(side.x,side.y)+.3,0);
    }

    // How far outside the nearest hole, in metres, and how far whatever breaks as one there. The rules cut a box
    // (WallHit.Opening). A wall parts along its joints, brick by brick, and a deck of concrete in lumps.
    float2 Beside(float3 local)
    {
        float2 p=local.xy+local.z*float2(.83,.31);
        float ragged=.13*Soot(p*3.1)+.10*Soot(p.yx*float2(7.7,6.1))+.05*Soot(p*19);
        const float3 brick=float3(.25,.085,.25);
        float course=floor(local.y/brick.y), shift=.5*brick.x*frac(.5*course)*2;
        float3 laid=float3(local.x+shift,local.y,local.z+shift);
        laid=(floor(laid/brick)+.5)*brick-float3(shift,0,shift);
        const float size=.17;
        float2 turned=float2(.86*local.x+.51*local.z,.86*local.z-.51*local.x)/size+.9*float2(Soot(local.xz*4),Soot(local.zx*4+9));
        turned=(floor(turned)+.5)*size;
        float3 lump=float3(.86*turned.x-.51*turned.y,0,.86*turned.y+.51*turned.x);
        float2 away=9;
        for (int i=0;i<int(_Broken.y);i++)
        {
            bool deck=_Holes[2*i+1].w>0;
            float3 whole=deck ? lump : laid;
            float wave=.10*sin(dot(whole,float3(4.1,6.3,5.2)))+.07*sin(dot(whole,float3(-8.7,5.9,7.4))), luck=frac(43758.5*sin(dot(whole,float3(12.71,31.17,7.47))));
            float2 off=float2(Outside(local,i,deck)+ragged,Outside(whole,i,deck)+wave+.13*luck-.05);
            float3 d=abs(local-_Holes[2*i].xyz)-_Holes[2*i+1].xyz;
            if (deck ? d.y>0 : min(d.x,d.z)>.6) continue;
            away=min(away,off);
        }
        return away;
    }

    // `seen` leaves away what the player lifts off to look inside. That still casts its shadow.
    float Cut(float3 local,uint skin,uint wall,uint pane,bool seen)
    {
        if (skin==GLASS) clip(pane/255.0-_Broken.z);
        bool loose=wall==5u; // CityMasonry.Loose: bricks on the floor and steel in the hole
        float2 away=_Broken.y>0 && !loose ? Beside(local) : 9;
        float ends=_Broken.w+.35*Soot(local.xz*1.3+local.y*.2)+.2*Soot(local.zx*4.7);
        clip(min(away.y,ends-local.y));
        if (seen) clip((wall==0u || loose ? _Low[0].x : _Low[(wall+3u)>>2][(wall+3u)&3u])-local.y);
        return away.x;
    }
    #endif

    // Of a lattice and of bars only the solid part is there.
    void Pierce(uint skin,float2 uv,float layer)
    {
        if (skin==BARS || skin==LATTICE) clip(SAMPLE_TEXTURE2D_ARRAY(_CityRelief,sampler_CityRelief,uv,layer).a-.5);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _ALONE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #define _SCREEN_SPACE_OCCLUSION 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 tint : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float4 along : TEXCOORD4; // metres along and up, above the ground, below the top
                nointerpolation float3 home : TEXCOORD5; // middle, its number
                nointerpolation uint3 kind : TEXCOORD6; // skin, wall, dark
                nointerpolation float back : TEXCOORD7; // metres from the wall back to the pane that is laid on it
            };

            Varyings Vert(Attributes input)
            {
                Home home=Read(input);
                Varyings o;
                o.world=input.at;
                o.clip=Hide(TransformWorldToHClip(input.at),home.hidden);
                o.normal=input.normal.xyz;
                o.tint=half4(Linear(input.tint.rgb),input.tint.a);
                float2 along=input.along*128;
                o.uv=along*Tiles[home.skin].yz;
                o.along=float4(along,input.rain*16);
                o.home=float3(home.middle,home.seed);
                o.kind=uint3(home.skin,home.wall,home.dark);
                o.back=2*input.normal.w;
                return o;
            }

            // Stains and drifts, one to a unit of p.
            half Fine(float2 p) { return SAMPLE_TEXTURE2D_ARRAY(_CityRelief,sampler_CityRelief,p*.125,15).z; }

            // What years leave on a wall: rain that runs down from its top and earth that splashes up from its foot.
            half3 Weathered(half3 colour,half worn,float4 along,float2 place)
            {
                half run=saturate(4.5h*(Fine(along.xy*float2(1.7,.22))-.51h))*exp(-.55*along.w)*(.6h*worn+.05h);
                colour=lerp(colour,colour*half3(.112,.093,.069),run);
                half splash=saturate(1+.9h*Fine(place*1.6)-1.25*along.z);
                return lerp(colour,half3(.407,.323,.202),.62h*splash);
            }

            // Someone awake in two of five rooms, and the first lamp goes on at sunset, the last at 33 lux (Glazing.shader).
            half3 Lamp(float chance,half open)
            {
                if (chance>=.4*_Awake) return 0;
                float luck=frac(13.7*chance);
                if (_FieldLux>800*pow(.041,frac(2*luck))) return 0;
                return LampColour*(.6h*open*(luck<.5 ? 1 : .3h)*_LampLens.x);
            }

            half4 Frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                uint skin=i.kind.x;
                float layer=Tiles[skin].x;
                half3 n=normalize(i.normal), eye=GetWorldSpaceNormalizeViewDir(i.world);
                half deep=1; // the share of the sky that gets there
                bool inner=false;
                #if defined(_ALONE)
                float broken=9;
                Pierce(skin,i.uv,layer);
                if (_House.z!=0 || _House.w!=0)
                {
                    broken=Cut(Local(i.world),skin,i.kind.y,uint(i.tint.a*255+.5),true);
                    // Whoever sees a wall from behind looks at where it is cut or broken through.
                    inner=!IS_FRONT_VFACE(face,true,false) && skin!=BARS && skin!=LATTICE && skin!=CLOTH;
                }
                #endif

                // How a metre along and up this surface runs through the world.
                float3 dx=ddx(i.world), dy=ddy(i.world);
                float2 ux=ddx(i.along.xy), uy=ddy(i.along.xy);
                float det=ux.x*uy.y-ux.y*uy.x;
                float3 right=dx*uy.y-dy*ux.y, up=dy*ux.x-dx*uy.x;

                // Planks leave their marks on what is cast against them. The top of a slab is trowelled.
                bool slab=skin==4u && i.normal.y>.9h;
                if (slab) layer=15;
                half3 colour=2*SAMPLE_TEXTURE2D_ARRAY(_CityColour,sampler_CityColour,i.uv,layer).rgb*i.tint.rgb;
                half4 relief=SAMPLE_TEXTURE2D_ARRAY(_CityRelief,sampler_CityRelief,i.uv,layer);
                half2 slope=relief.xy*2-1;
                if (abs(det)>1e-12 && dot(slope,slope)>1e-4)
                    n=normalize(n*sqrt(saturate(1-dot(slope,slope)))+(slope.x*normalize(right)+slope.y*normalize(up))*sign(det));
                float2 place=i.world.xz+i.world.y*float2(.67,-.81);
                half rough=Tiles[skin].w, metal=skin==11u ? .35h : 0;
                bool wall=skin<=4u || skin==6u || skin==7u || skin==LATTICE;
                deep*=lerp(1,.72h+.28h*relief.z,wall || skin==RUBBLE);
                half3 emission=0;

                colour*=.72h+.56h*Fine(place*.22);
                if (wall) colour=Weathered(colour,i.tint.a,i.along,place);
                if (slab)
                {
                    // It was poured in bays, tarred at the joints, and each puddle dried to a rim.
                    float2 bay=abs(frac(i.along.xy/float2(3.6,4.4))-.5)*float2(3.6,4.4);
                    float pixel=max(1e-4,max(fwidth(i.along.x),fwidth(i.along.y)));
                    float joint=max(bay.x-1.8,bay.y-2.2)+.012;
                    colour*=1-.45h*half(saturate(.5+joint/pixel)*min(1,.024/pixel));
                    half pool=Fine(place*.31+3);
                    colour*=1-.13h*smoothstep(.5h,.56h,pool)*(1-.6h*smoothstep(.57h,.7h,pool));
                }
                if (skin==ROOF || skin==4u) // Sand lies on whatever is level.
                    colour=lerp(colour,half3(.40,.32,.215),saturate(i.normal.y)*(.16h+.5h*smoothstep(.45h,.8h,Fine(place*.61))));
                if (skin==INSIDE || skin==15u) deep*=.7h;

                if (skin==GLASS)
                {
                    // The sky and the houses over the way in a pane with last month's dust on it. Curtains hang behind most.
                    half pane=i.tint.a; // its own number (CityMasonry.Pane)
                    bool drawn=pane<.6h;
                    half folds=.75h+.25h*sin(i.along.x*41+3*Fine(i.along.xy*2));
                    half dust=.05h+.10h*Fine(i.along.xy*.9+pane*31);
                    colour=(drawn ? half3(.115,.098,.074)*folds : half3(.012,.012,.011))+dust*half3(.40,.32,.215);
                    half3 ray=reflect(-eye,n);
                    half facing=saturate(dot(n,eye)), mirrored=.08h+.92h*Pow4(1-facing)*(1-facing); // both faces of the glass
                    half over=smoothstep(-.10h,.16h,ray.y-.22h*Fine(i.world.xz*.13+ray.xz*2));
                    half3 sky=lerp(half3(.41,.58,.63),half3(.105,.26,.38),saturate(ray.y))+SkyCloud(i.world,ray)*half3(.29,.255,.21);
                    emission=SkyFill()*lerp(half3(.13,.108,.078),sky,over)*mirrored*(1-2*dust);
                    bool lived=i.kind.z==0u;
                    #if defined(_ALONE)
                    lived=lived && _Broken.z==0; // Nobody stays in a house that is hit.
                    #endif
                    if (lived) emission+=Lamp(frac(7.31*i.home.z+pane),drawn ? .45h*folds : 1);
                    #if defined(_ALONE)
                    if (_Broken.z>.99) emission=0;
                    #endif
                    rough=.1h+dust;
                }

                UNITY_BRANCH if (i.back>0)
                {
                    // From above, the look falls on the sill before it gets as far back as the pane, from below on the lintel.
                    // Heights in the opening are those above its sill and below its lintel here.
                    float drop=i.back*eye.y/max(.05,dot(eye,normalize(i.normal))), pixel=max(1e-4,fwidth(i.along.z));
                    half sill=saturate(.5-(i.along.z-drop)/pixel), lintel=saturate(.5-(i.along.w+drop)/pixel);
                    colour=lerp(colour,skin==GLASS ? i.tint.rgb : half3(.33,.305,.255),max(sill,lintel));
                    n=normalize(lerp(n,half3(0,1,0),sill-lintel));
                    emission*=1-max(sill,lintel);
                    rough=lerp(rough,.9h,max(sill,lintel));
                    deep*=1-.5h*lintel;
                }

                #if defined(_ALONE)
                // Bricks and mortar without render round a hole, bare and paler than what the sun has browned.
                half3 core=half3(.36,.285,.20)*(.75h+.5h*Fine(place*7))*lerp(1,.62h,step(.5h,frac(i.world.y*12.5)));
                if (inner)
                {
                    colour=broken<8 ? core : half3(.33,.29,.235)*(.85h+.3h*Fine(place*5));
                    n=broken<.4h ? -normalize(i.normal) : half3(0,1,0);
                    rough=1; metal=0; emission=0;
                }
                else if (skin!=GLASS)
                {
                    half bare=saturate(1.1h-6*broken+2.4h*(Fine(place*4.3)-.5h));
                    colour=lerp(colour,wall ? core : half3(.33,.305,.255)*(.7h+.6h*Fine(place*9)),bare);
                    // Smoke and dust of the hit.
                    half soot=saturate(1.1h-.75h*broken+1.2h*(Fine(place*1.7)-.5h));
                    colour=lerp(colour,half3(.045,.041,.037),.72h*soot*(1-bare));
                }
                #endif

                InputData data=(InputData)0;
                data.positionWS=i.world;
                #if defined(DEBUG_DISPLAY)
                data.positionCS=i.clip;
                #endif
                data.normalWS=n;
                data.viewDirectionWS=eye;
                data.shadowCoord=TransformWorldToShadowCoord(i.world);
                data.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clip);
                data.bakedGI=SampleSH(n);
                data.shadowMask=1;
                data.preExposureMultiplier=GetPreExposureMultiplier();

                SurfaceData surface=(SurfaceData)0;
                surface.albedo=colour;
                surface.metallic=metal;
                // Bricks that shrink below a pixel leave their slopes as roughness.
                surface.smoothness=GeometricNormalFiltering(1-rough,n,.14,.16);
                surface.occlusion=deep;
                surface.emission=emission;
                surface.normalTS=half3(0,0,1);
                surface.alpha=1;

                half4 color=UniversalFragmentPBR(data,surface);
                half4 lamp=FlashLight(i.world,n);
                color.rgb=(color.rgb-emission)*lamp.a+emission+colour*lamp.rgb;
                color.rgb=GroundShade(color.rgb,i.home.xy);
                color.rgb=ClampExposed(data.preExposureMultiplier*BlendDistanceFog(color.rgb,i.clip));
                color.rgb=ValleyMist(color.rgb,i.world);
                return half4(color.rgb,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _ALONE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            struct Varyings
            {
                float4 clip : SV_POSITION;
                #if defined(_ALONE)
                float3 world : TEXCOORD0;
                float2 uv : TEXCOORD1;
                nointerpolation uint3 kind : TEXCOORD2;
                #endif
            };

            Varyings Vert(Attributes input)
            {
                Home home=Read(input);
                Varyings o;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 light=normalize(_LightPosition-input.at);
                #else
                float3 light=_LightDirection;
                #endif
                float3 at=ApplyShadowBias(input.at,input.normal.xyz,light);
                // From high up a texel of the shadow map is metres wide, and faces sunk that far into a house would part. The whole
                // house moves along the light instead, which leaves its shadow on the ground where it was (TownShadows.Clearance).
                float rise=max(.1,light.y);
                if (home.wall==255u) at=input.at+light*(_ShadowBias.x+_ShadowBias.y*(1-rise)/rise);
                o.clip=Hide(ApplyShadowClamping(TransformWorldToHClip(at)),home.hidden);
                #if defined(_ALONE)
                o.world=input.at;
                o.uv=input.along*128*Tiles[home.skin].yz;
                o.kind=uint3(home.skin,home.wall,uint(input.tint.a*255+.5));
                #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                #if defined(_ALONE)
                Pierce(i.kind.x,i.uv,Tiles[i.kind.x].x);
                if (_House.z!=0 || _House.w!=0) Cut(Local(i.world),i.kind.x,i.kind.y,i.kind.z,false);
                #endif
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _ALONE

            struct Varyings
            {
                float4 clip : SV_POSITION;
                #if defined(_ALONE)
                float3 world : TEXCOORD0;
                float2 uv : TEXCOORD1;
                nointerpolation uint3 kind : TEXCOORD2;
                #endif
            };

            Varyings Vert(Attributes input)
            {
                Home home=Read(input);
                Varyings o;
                o.clip=Hide(TransformWorldToHClip(input.at),home.hidden);
                #if defined(_ALONE)
                o.world=input.at;
                o.uv=input.along*128*Tiles[home.skin].yz;
                o.kind=uint3(home.skin,home.wall,uint(input.tint.a*255+.5));
                #endif
                return o;
            }

            half Frag(Varyings i) : SV_Target
            {
                #if defined(_ALONE)
                Pierce(i.kind.x,i.uv,Tiles[i.kind.x].x);
                if (_House.z!=0 || _House.w!=0) Cut(Local(i.world),i.kind.x,i.kind.y,i.kind.z,true);
                #endif
                return i.clip.z;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _ALONE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Varyings
            {
                float4 clip : SV_POSITION;
                #if defined(_ALONE)
                float3 world : TEXCOORD0;
                float2 uv : TEXCOORD1;
                nointerpolation uint3 kind : TEXCOORD2;
                #endif
                half3 normal : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Home home=Read(input);
                Varyings o;
                o.clip=Hide(TransformWorldToHClip(input.at),home.hidden);
                #if defined(_ALONE)
                o.world=input.at;
                o.uv=input.along*128*Tiles[home.skin].yz;
                o.kind=uint3(home.skin,home.wall,uint(input.tint.a*255+.5));
                #endif
                o.normal=input.normal.xyz;
                return o;
            }

            void Frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC, out half4 normal : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint layers : SV_Target1
                #endif
                )
            {
                half3 n=normalize(i.normal);
                #if defined(_ALONE)
                Pierce(i.kind.x,i.uv,Tiles[i.kind.x].x);
                if (_House.z!=0 || _House.w!=0)
                {
                    Cut(Local(i.world),i.kind.x,i.kind.y,i.kind.z,true);
                    if (!IS_FRONT_VFACE(face,true,false)) n=half3(0,1,0);
                }
                #endif
                normal=half4(PackNormalWSToTexture(n),0);
                #ifdef _WRITE_RENDERING_LAYERS
                layers=EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
