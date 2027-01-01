Shader "Siltline/Glazed atlas"
{
    Properties
    {
        [MainTexture] _BaseMap("Atlas", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _FinishMap("Occlusion, roughness, metal", 2D) = "white" {}
        _BumpScale("Relief", Float) = 1
        _Smoothness("Body smoothness", Range(0,1)) = .2
        _Metallic("Metallic", Range(0,1)) = 0
        _Cutoff("Cutout", Range(0,1)) = .5
        _OcclusionStrength("Power that darkens the folds, 1 as the sky does", Float) = 1
        // Worn sand paint (FieldView.Own). No paint here has a clear coat, and these two stand in the block every part shares.
        [HideInInspector] _ClearCoatMask("Repeats of the steel scan across the sheet, 0 for none", Float) = 0
        [HideInInspector] _ClearCoatSmoothness("Luminance of clean paint", Float) = 0
        [HideInInspector] _AlphaClip("Clip", Float) = 1
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("Depth", Float) = 1
        [HideInInspector] _Surface("Surface", Float) = 0
        // A figure that fades wears a see-through copy of its paint (FieldView.Thin).
        [HideInInspector] _SrcBlend("Own share", Float) = 1
        [HideInInspector] _DstBlend("Share of what is behind", Float) = 0
        [HideInInspector] _SrcBlendAlpha("Own share of the alpha", Float) = 1
        [HideInInspector] _DstBlendAlpha("Alpha behind", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        HLSLINCLUDE
        #include "FullPrecision.hlsl"
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex AtlasVertex
            #pragma fragment AtlasFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local _ _VILLAGE _BAZAAR _VEHICLES _ARMOUR
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #define _SCREEN_SPACE_OCCLUSION 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "ReflectedSky.hlsl"
            #include "Sight.hlsl"
            TEXTURE2D(_FinishMap);
            #if defined(_VILLAGE) || defined(_BAZAAR)
            UNITY_INSTANCING_BUFFER_START(Houses)
                UNITY_DEFINE_INSTANCED_PROP(float, _House)
            UNITY_INSTANCING_BUFFER_END(Houses)
            uint HouseValue()
            {
                uint value=asuint(UNITY_ACCESS_INSTANCED_PROP(Houses,_House));
                return value!=0u ? value : unity_RendererUserValue;
            }
            #endif
            SAMPLER(sampler_FinishMap);

            #if defined(_VEHICLES) || defined(_ARMOUR)
            void Weather(inout SurfaceData surface, half down, half3 normalWS, bool fabric, bool rubber)
            {
                // Coating.Layers in FieldWear.cs packs dust, dirt, clay,
                // ground moisture and panel exposure in five-bit bands.
                // Scenery keeps the state of a ruin in these bits.
                uint layers=unity_RendererUserValue&0x1ffffffu;
                if (layers==0u || (unity_RendererUserValue&0x40000000u)!=0u) return;
                half4 coat=half4(layers&31u,(layers>>5)&31u,(layers>>10)&31u,(layers>>15)&31u)/31.0h;
                half exposure=half((layers>>20)&31u)/31.0h;

                // The painted drips and cloth hems run down the swatch. Use
                // their own relief for trapped silt so it follows the folds.
                // Tyres also form part of the fixed, distant track silhouette.
                half seam=saturate(6*dot(surface.normalTS.xy,surface.normalTS.xy));
                half bottom=smoothstep(.28h,.96h,down);
                half reach=rubber ? 1 : exposure;
                half contact=reach*(reach>.99h ? 1 : .42h+.58h*bottom);
                // Wheel spray reaches the skirts, not the roof of the cab.
                // The bucket and running gear make direct contact instead.
                if (reach<.99h) contact*=1-.9h*smoothstep(.22h,.85h,normalWS.y);
                half grime=coat.y*contact*(.39h+.18h*seam);
                half clay=coat.z*contact*(.48h+.19h*seam);
                half wet=coat.w*contact;
                half powder=coat.x*(1-coat.w)*reach*(.28h+.08h*seam);

                // Thin dielectric deposits still show the underlying grain.
                // Tint the sediment with the same damage as the base paint.
                half3 tint=GetBaseColor().rgb;
                surface.albedo=lerp(surface.albedo,tint*half3(.105,.068,.037),grime);
                surface.albedo=lerp(surface.albedo,tint*half3(.24,.15,.076),clay);
                surface.albedo=lerp(surface.albedo,tint*half3(.46,.34,.21),powder);
                half bare=(1-grime)*(1-clay)*(1-powder);
                surface.metallic*=bare;
                surface.smoothness=lerp(.065h,surface.smoothness,bare);

                // Cloth absorbs water. On rubber and enamel it forms a film.
                surface.albedo*=1-wet*(fabric || rubber ? .48h : .26h);
                surface.smoothness=lerp(surface.smoothness,fabric ? .23h : rubber ? .62h : .68h,wet);
            }
            #endif

            float DyeLot(float3 origin) { return frac(dot(origin.xz,float2(.227,.319))); }

            #if (defined(_VILLAGE) || defined(_BAZAAR) || defined(_ARMOUR)) && defined(REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR)
            TEXTURE2D_ARRAY(_WallColour);
            TEXTURE2D_ARRAY(_WallNormal);
            TEXTURE2D_ARRAY(_WallFinish);
            SAMPLER(sampler_WallColour);
            #if defined(_ARMOUR)
            #define PLATE_SCAN
            #define PlateRepeats _ClearCoatMask
            #define PlateClean _ClearCoatSmoothness
            float _OldPlate;

            // Worn sand paint. The vehicle's sheet says how much dirt and bare steel there is, a scan of painted
            // steel at its true size draws the edges and the grain that the sheet is too coarse for.
            void PlateScan(float2 uv, half up, inout SurfaceData surface)
            {
                [branch] if (PlateRepeats<=0 || _OldPlate>0) return;
                // The same UVs ride with each moving plate. The ink strip and
                // hatch lining share a constant UV, so they cannot take grain.
                float2 dx=ddx(uv), dy=ddy(uv);
                float footprint=max(length(dx),length(dy))*2048;
                half weight=1-smoothstep(.25,.5,footprint), worn=1-smoothstep(.9,2,footprint);
                [branch] if (uv.y>=.984375 || worn<=0) return;
                // The enamel sits between polished optics and matt rubber.
                half enamel=smoothstep(.12h,.31h,surface.smoothness)*(1-smoothstep(.54h,.72h,surface.smoothness));
                weight*=enamel;
                float2 grain=uv*PlateRepeats;
                float2 gx=dx*PlateRepeats, gy=dy*PlateRepeats;
                half light=SAMPLE_TEXTURE2D_ARRAY_GRAD(_WallColour,sampler_WallColour,grain,7,gx,gy).r;
                half3 relief=SAMPLE_TEXTURE2D_ARRAY_GRAD(_WallNormal,sampler_WallColour,grain,7,gx,gy).xyz*2-1;
                half rough=SAMPLE_TEXTURE2D_ARRAY_GRAD(_WallFinish,sampler_WallColour,grain,7,gx,gy).g;
                float2x2 across=float2x2(.83,.31,-.31,.83)*.23;
                half coarse=SAMPLE_TEXTURE2D_ARRAY_GRAD(_WallColour,sampler_WallColour,mul(across,grain),7,
                    mul(across,gx),mul(across,gy)).r;
                half height=clamp(9*(light-.5h)+16*(coarse-.5h)+1.1h*(rough-.504h),-1,1);
                half3 local=SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,uv,1).rgb*GetBaseColor().rgb;
                surface.albedo=lerp(surface.albedo,local,weight);

                // Only sand paint wears like this. Steel, olive boxes, black panels and orange lamps keep what they have.
                half steel=SAMPLE_TEXTURE2D_LOD(_FinishMap,sampler_FinishMap,uv,3).b;
                half hue=local.r/max(local.g,.001h);
                half dirt=clamp(1-Luminance(local)/PlateClean,0,.96h);
                worn*=enamel*smoothstep(1.08h,1.22h,hue)*(1-smoothstep(1.7h,2.1h,hue))
                    *(1-smoothstep(.12h,.3h,steel))*(1-smoothstep(.76h,.88h,dirt));
                half edge=lerp(dirt,smoothstep(.34h,.66h,dirt+.45h*height),.7h);
                surface.albedo=lerp(surface.albedo,local*min((1-edge)/(1-dirt),3),worn);
                // Dry dust low on the sides and in the corners of ledges.
                half low=(1-abs(up))*smoothstep(.4h,.85h,dirt);
                half ledge=smoothstep(.6h,.95h,up)*(1-smoothstep(.6h,.97h,surface.occlusion));
                half dust=worn*smoothstep(.38h,.72h,max(.75h*low,ledge)+.4h*height);
                surface.albedo=lerp(surface.albedo,PlateClean*half3(1.25h,.9375h,.5833h),.62h*dust);
                surface.smoothness=lerp(surface.smoothness,.1h,dust);
                // Where hands and boots go: bare steel inside a rim of primer.
                half bare=step(.09h,surface.metallic), wear=surface.metallic+.3h*height;
                half rim=worn*bare*smoothstep(.17h,.27h,wear), chip=worn*bare*smoothstep(.3h,.42h,wear);
                surface.albedo=lerp(lerp(surface.albedo,half3(.052h,.035h,.025h),rim),half3(.2h,.19h,.17h),chip);
                surface.metallic=lerp(surface.metallic,.85h*chip,worn);
                surface.smoothness=lerp(surface.smoothness,.55h,chip);

                surface.albedo*=1+weight*(2*light-1);
                half gloss=TextureNormalFiltering(saturate(surface.smoothness+.504h-rough),length(relief),.16);
                surface.smoothness=lerp(surface.smoothness,gloss,weight);
                surface.normalTS=normalize(surface.normalTS+half3(weight*relief.xy,0));
            }
            #else
            #define WALL_SCANS
            TEXTURE2D_ARRAY(_WallWear);
            SAMPLER(sampler_WallWear);
            float4 _WallPlan; // half extents in metres, weather sheet, roof style
            float _OldWalls;

            // The swatch identifies the material, but its UVs stretch to fill each storey.
            // Use the same metre frame for all parts of the standing shell, including the breach.
            bool WallScan(int id, inout Varyings input, out SurfaceData surface)
            {
                surface=(SurfaceData)0;
                float3 p=TransformWorldToObject(input.positionWS), n=TransformWorldToObjectDir(input.normalWS);
                bool side=abs(n.x)>abs(n.z);
                float2 h=_WallPlan.xy;
                // Stay on the outer skin when the top leans into the thickness of the wall.
                bool outer=(side ? n.x*p.x-h.x : n.z*p.z-h.y)>-.22;
                bool wall=outer && max(abs(n.x),abs(n.z))>.999;
                bool exposed=outer || (n.y>.99 && (p.y>=5.75 || any(abs(p.xz)>h)));
                int layer=-1;
                #if defined(_VILLAGE)
                    if (id==3 && (wall || p.y>5.75)) layer=0;
                    if (id==10 && exposed) layer=2;
                    // The dormer caps run across the main pitch. Both use the roof swatch.
                    if (id==19 && n.y>.7) layer=_WallPlan.w==1 && !side ? 3 : 4;
                #else
                    if ((id==7 || id==24) && wall) layer=1;
                    if (id==8 && exposed) layer=2;
                    if (id==26 && exposed) layer=5;
                #endif
                [branch] if (layer<0) return false;

                float3 u=abs(n.y)>.999 ? float3(1,0,0) : normalize(float3(n.z,0,-n.x));
                if (layer==5) u=cross(n,u); // grain runs along the beam
                float2 metres=float2(dot(p,u),dot(p,cross(n,u)));
                // Unroll around the house, meeting at each corner. The weather sheet starts at the door wall.
                float around=side ? h.y+2*h.x : h.x;
                if (side ? n.x>0 : n.z>0) around+=2*(h.x+h.y);
                if (wall && layer<=1) metres.x+=around;
                float batch=DyeLot(TransformObjectToWorld(float3(0,0,0)));
                float size=layer==0 ? 1 : layer==3 ? 2.5 : 2;
                float2 uv=metres/size+float2(batch,frac(15*batch));
                // Restart two bricks along at a mortar bed. Keep the jump out of the mip gradients.
                float2 dx=ddx(uv), dy=ddy(uv);
                if (layer==0) uv.x+=.4*floor(uv.y+.01);
                half3 colour=SAMPLE_TEXTURE2D_ARRAY_GRAD(_WallColour,sampler_WallColour,uv,layer,dx,dy).rgb;
                half3 relief=SAMPLE_TEXTURE2D_ARRAY_GRAD(_WallNormal,sampler_WallColour,uv,layer,dx,dy).rgb*2-1;
                half2 finish=SAMPLE_TEXTURE2D_ARRAY_GRAD(_WallFinish,sampler_WallColour,uv,layer,dx,dy).rg;
                [branch] if (wall && layer<=1)
                {
                    float2 wear=float2(metres.x/(4*(h.x+h.y)),p.y/8);
                    #if defined(_BAZAAR)
                    // Only the extent of the damage comes from the survey. Rotate
                    // the second scan off the grid and its normals back into it.
                    half worn=SAMPLE_TEXTURE2D_ARRAY(_WallWear,sampler_WallWear,wear,2).r;
                    float2x2 turn=float2x2(.8,-.6,.6,.8);
                    float2 flake=mul(turn,metres)/1.8+batch;
                    half3 coat=SAMPLE_TEXTURE2D_ARRAY(_WallColour,sampler_WallColour,flake,6).rgb;
                    half3 chipped=SAMPLE_TEXTURE2D_ARRAY(_WallNormal,sampler_WallColour,flake,6).rgb*2-1;
                    half2 pores=SAMPLE_TEXTURE2D_ARRAY(_WallFinish,sampler_WallColour,flake,6).rg;
                    chipped.xy=mul(chipped.xy,turn);
                    colour=lerp(colour,coat,worn);
                    relief=lerp(relief,chipped,worn);
                    finish=lerp(finish,pores,worn);
                    #endif
                    colour*=2*SAMPLE_TEXTURE2D_ARRAY(_WallWear,sampler_WallWear,wear,_WallPlan.z).r;
                }
                input.tangentWS=half4(TransformObjectToWorldDir(u),1);
                surface.alpha=AlphaDiscard(GetBaseColor().a,GetCutoff());
                surface.albedo=colour*GetBaseColor().rgb;
                surface.normalTS=normalize(relief);
                surface.occlusion=finish.r;
                surface.smoothness=TextureNormalFiltering(1-finish.g,length(relief),.16);
                return true;
            }
            #endif
            #endif

            // Art/mesh.py pads each swatch. Classify before mip filtering so
            // small panes don't make neighbouring trim sparkle at map scale.
            int Swatch(float2 uv, out float2 p)
            {
                float2 grid=float2(uv.x,1-uv.y);
                #if defined(_VILLAGE)
                    grid*=float2(6,5);
                #elif defined(_BAZAAR)
                    grid*=float2(8,4);
                #else
                    grid*=8;
                #endif
                p=(frac(grid)-.068)/.864;
                return int(grid.y)*8+int(grid.x);
            }

            bool DrySurface(int id, inout Varyings input, out SurfaceData surface)
            {
                #if defined(WALL_SCANS)
                    [branch] if ((unity_RendererUserValue&0x70000000u)==0x50000000u && _OldWalls==0)
                        if (WallScan(id,input,surface)) return true;
                #endif
                InitializeStandardLitSurfaceData(input.uv,surface);
                #if defined(_VILLAGE) || defined(_VEHICLES) || defined(_ARMOUR) || defined(_BAZAAR)
                    half3 finish=SAMPLE_TEXTURE2D(_FinishMap,sampler_FinishMap,input.uv).rgb;
                    surface.occlusion=finish.r;
                    surface.smoothness=1-finish.g;
                    surface.metallic=finish.b;
                #endif
                #if defined(PLATE_SCAN)
                    PlateScan(input.uv,input.normalWS.y,surface);
                #endif
                return false;
            }

            bool Finish(int id, float2 p, float3 world, half3 normalWS, inout SurfaceData surface, out half tint)
            {
                #if defined(_VILLAGE)
                    // The same atlas is used by the intact and damaged shells.
                    // Vary the finish by lot, keeping every face of a roof
                    // and both levels of a house in the same colour family.
                    float3 lot=TransformObjectToWorld(float3(0,0,0));
                    float batch=DyeLot(lot);
                    // Different periods break up repeats along straight streets.
                    float brick=frac(15*batch+.15);
                    float roof=frac(20*batch+.35);
                    if (id==19 || id==33 || (id==10 && normalWS.y>.95h && world.y-lot.y>5.75))
                    {
                        if (id!=33) // slate, weathered sheet and flat roof decks
                            surface.albedo*=roof<.33 ? half3(.48,.57,.74) :
                                roof<.67 ? half3(.82,.81,.80) : half3(.79,.97,1.17);
                        else // fired clay
                            surface.albedo*=roof<.33 ? half3(.62,.66,.72) :
                                roof<.67 ? half3(.91,.77,.71) : half3(1.07,1.09,.95);
                    }
                    else if (id==3) // kiln brown, buff, red stock
                        surface.albedo*=brick<.33 ? half3(.62,.76,.84) :
                            brick<.67 ? half3(.89,1.38,1.49) : half3(1.06,.85,.79);
                    else if (id==32) // limewash
                        surface.albedo*=lerp(half3(.68,.8,.84),half3(1.16,1.01,.81),batch);
                    tint=1;
                    [branch] if (id==12 && _FieldLux<50) surface.emission+=LampHead(world);
                    return id==11;
                #elif defined(_ARMOUR) || defined(_BAZAAR)
                    tint=1;
                    #if defined(_BAZAAR)
                    // Use the building pivot for the dye lot and ground contact,
                    // including the detached roof and both sides of each awning.
                    float3 origin=TransformObjectToWorld(float3(0,0,0));
                    float lot=DyeLot(origin);
                    half up=saturate(normalWS.y);
                    half foot=1-smoothstep(.03,.94,world.y-origin.y);
                    if (id==9) return true; // glass
                    if (id==24 || id==7 || id==3) // plaster, cream, brick
                        surface.albedo*=lerp(half3(.81,.85,.85),half3(1.13,1.04,.93),lot);
                    // The flat roofs and copings of a desert town are sealed with mud and straw or with lime, each house in
                    // its own year. Some show their cement. The coat hides most of the flags and the tar between them.
                    if (id==8 || id==15 && up>.999h && world.y-origin.y>2.6)
                    {
                        float year=frac(13*lot);
                        half3 coat=year<.45h ? half3(.37,.26,.15) : year<.75h ? half3(.49,.41,.29) : half3(.31,.25,.165);
                        surface.albedo=coat*lerp(1,dot(surface.albedo,half3(.213h,.715h,.072h))/.185h,year<.75h ? .35h : .8h);
                    }
                    bool cloth=id==14 || id==18 || id==28 || id==29; // red, straw, fabric, rug
                    if (cloth)
                    {
                        // Dye by lot. Retain the brightness variation of the
                        // weave, seams and repairs when changing the pigment.
                        half value=dot(surface.albedo,half3(.213h,.715h,.072h));
                        if (id==14 && lot<.45h)
                            surface.albedo=value*half3(.52h,1.29h,1.98h);
                        if (id==18)
                        {
                            if (lot<.32h || lot>.95h) surface.albedo=value*half3(2.06h,1.86h,1.49h);
                            else if (lot<.72h) surface.albedo=value*half3(.25h,.57h,.42h);
                        }
                        half bleach=up*(.035h+.13h*frac(lot*4.73)+p.x*.035h);
                        surface.albedo=lerp(surface.albedo,half3(.44,.36,.25),bleach);
                    }
                    half dust=(.12h*up+.15h*foot)*(1-.68h*surface.metallic);
                    if (cloth) dust*=.45h;
                    surface.albedo=lerp(surface.albedo,GetBaseColor().rgb*half3(.46,.34,.21),dust);
                    surface.albedo*=1-.14h*foot;
                    surface.occlusion*=1-.27h*foot;
                    surface.smoothness*=1-dust;
                    return false;
                    #else
                    Weather(surface,1,normalWS,false,false);
                    return false;
                    #endif
                #elif defined(_VEHICLES)
                    // Fleet-only finishes occupy the spare atlas rows after
                    // the shared building swatches (Art/machines.py).
                    if (id>=62) id-=49;
                    else if (id>=53) id-=53;
                    else if (id==48) id=0;
                    else if (id==52) id=4;
                    // The bridge uses the olive steel swatch under faded green enamel.
                    if (id==31 && unity_RendererUserValue==0x40000001u) surface.albedo*=half3(.25h,.84h,1.45h);
                    bool fabric=id==4 || (id>=19 && id<=21) || id==41 || id==42 || id==45;
                    tint=id==8 ? .84 : .46;
                    if (id==8 || id==9) return true;
                    // Aid panels, lamps, warnings and serials.
                    bool marking=(id>=24 && id<=27) || id==38 || id==50;
                    // Both bits are set on a site without current (FieldView.Dead).
                    [branch] if (id==24 && _FieldLux<50 && (unity_RendererUserValue&0x60000000u)!=0x60000000u)
                        surface.emission+=LampHead(world);
                    if (!marking) Weather(surface,p.y,normalWS,fabric,id==12 || id==49);
                    return false;
                #else
                    bool metal=id>=4 && id<=6;
                    surface.metallic=metal ? .43h : 0;
                    surface.smoothness=saturate(surface.smoothness+(metal ? .23h : 0));
                    tint=id==22 ? .93 : .57;
                    bool glass=id==7 || id==22;
                    if (glass) surface.smoothness=.84h;
                    return glass;
                #endif
            }

            void Glaze(float2 p, half tint, InputData data, inout SurfaceData surface)
            {
                float3 n=data.normalWS, eye=data.viewDirectionWS;
                float3 ray=reflect(-eye,n);
                float2 border=min(p,1-p);
                half seal=smoothstep(0,.045,min(border.x,border.y));
                half away=1-saturate(dot(n,eye)), mirrored=.08h+.92h*Pow4(away)*away; // Schlick, both faces of the glass
                // Virtual landscape reflected in a slightly bowed pane. Keep the
                // horizon continuous across frames, even in orthographic views.
                float3 scene=data.positionWS+ray*11;
                float u=dot(scene.xz,float2(.72,.51))+.38*p.x;
                float h=.86+.49*ray.y-1.12*p.y+.12*p.x+.06*sin(u*.7);
                float ridge=.12*sin(u*1.7)+.065*sin(u*4.3)+.035*sin(u*8.2);
                half sky=smoothstep(-.09,.09,h-ridge);
                half cloud=SkyCloud(data.positionWS,ray);
                half3 light=lerp(half3(.41,.58,.63),half3(.105,.26,.38),saturate(h*.8));
                light+=cloud*half3(.29,.255,.21);
                // Below the ridge the pane shows the ground outside, in the colour and brightness this land gives back.
                half3 ground=SampleSH(float3(0,-1,0))*(1+.6*ridge)*(1-sky);
                half3 reflection=light*sky;
                // Fine bevel and a broad travelling highlight across angled panels.
                half shine=1-smoothstep(.015,.14,abs(p.x+.43*p.y+.54*ray.x-.67));
                reflection+=shine*half3(.084,.107,.12)+.078*(1-smoothstep(.018,.034,border.y));
                surface.albedo*=.29*tint;
                surface.smoothness=lerp(.34,surface.smoothness,seal);
                // The ground is lit already, by day and by night. Only the painted sky follows the light here.
                surface.emission=(SkyFill()*reflection+ground)*mirrored*tint*(.24+.76*seal);
                #if defined(_VEHICLES)
                    if (tint>.7)
                    {
                        // A recessed cab seen through smoked glass. The far
                        // window shifts against the near seal as the cab turns.
                        float2 view=float2(dot(eye,cross(n,float3(0,1,0))),eye.y);
                        float2 farPane=p+view*.21/max(.45,dot(n,eye));
                        float2 d=abs(farPane-.5);
                        half aperture=1-smoothstep(.36,.43,max(d.x,d.y*1.15));
                        half pillar=smoothstep(.016,.048,d.x);
                        half dash=smoothstep(.76,.84,p.y-.065*view.x);
                        surface.emission*=1-.32*dash;
                        surface.emission+=SkyFill()*half3(.037,.052,.052)*seal*aperture*pillar*(1-mirrored);
                    }
                #endif
            }

            #if defined(_VILLAGE) || defined(_BAZAAR)
            // A family keeps a lamp in one room on every floor of its house, and somebody in two of five rooms of a flat.
            // The house brings with it who that is (FieldView.Evening), in a flat it also depends on where the window is.
            half3 RoomLight(float2 pane,float blur,float3 world,float3 normalWS)
            {
                uint home=HouseValue();
                float3 at=TransformWorldToObject(world), n=abs(TransformWorldToObjectDir(normalWS));
                if (n.y>.7) return 0; // roof lights
                bool side=n.x>n.z;
                float seed=((home&1023u)+.5)/1024, storey=floor((at.y-.36)/2.84), luck;
                if (storey<2)
                {
                    // Four rooms to a floor, one in each corner. A middle window belongs to the room beside it.
                    uint room=(at.x>(side ? 0 : .45) ? 1u : 0u)+(at.z>(side ? .45 : 0) ? 2u : 0u), lit=home>>(storey<1 ? 10u : 19u);
                    if (seed>=_Awake || room!=(lit&3u)) return 0;
                    luck=(((lit>>2)&127u)+.5)/128;
                }
                else
                {
                    float2 wall=side ? at.zx : at.xz;
                    float chance=frac(7.31*seed+.618034*(round(wall.x/3.4)+5*(wall.y>0)+10*side+20*storey));
                    if (chance>=.4*_Awake) return 0;
                    luck=frac(13.7*chance);
                }
                // The first is switched on at sunset, the last at 33 lux.
                if (_FieldLux>800*pow(.041,frac(2*luck))) return 0;
                half2 edge=min(pane,1-pane);
                half open=smoothstep(.01,.18,min(edge.x,edge.y));
                // Half of them have drawn the curtains, which glow a little and leave a slit.
                if (luck>=.5) open*=max(.2,saturate(1.5-abs(pane.x-.5)/(.05+blur)));
                // A room at 150 lux shows 24 candela a square metre. The lens opens for it as daylight goes,
                // up to the brightness set by eye for the night, reached at 33 lux.
                return LampColour*(.6h*open*_LampLens.x);
            }
            #endif

            #if defined(_ARMOUR)
            #include "Melt.hlsl"
            float4 _Fouled; // the engine deck of a damaged hull in this part's own space, and how far its soot reaches. For a wreck the place it burns at, and 0, or below 0 how far from there its paint burns
            float4 _Blown; // the other opening of a hull that burns
            float4 _Warm; // the engine deck in this part's own space, and half the width of its hull
            float _Charred; // from 0 to 1, a wreck's own: where its rust, soot and ash lie and how much there is of each
            #endif

            #include "Tears.hlsl"

            #if defined(_ARMOUR)
            Varyings AtlasVertex(Attributes input, half4 colour : COLOR, float3 whole : TEXCOORD3, out half4 ash : COLOR0)
            {
                ash=colour;
                UNITY_SETUP_INSTANCE_ID(input);
                Melt(input.positionOS,colour.r,whole);
                return LitPassVertex(input);
            }

            // What burning leaves of a hull, once the soot has spread. It is black all over while it burns. As that soot burns off
            // (`aged`) come bare steel blued by the heat, rust, black where the fire came out, and pale ash on whatever faces up.
            // Nothing painted on it can be read any more.
            void Burnt(float2 uv, float3 local, half3 face, half up, half4 ash, half black, half aged, inout SurfaceData surface)
            {
                // Seen square on from the side that this face looks to. Rust and ash run down a wall, not across it.
                face=abs(face);
                float2 grain=(face.y>.6h ? local.xz : (face.x>face.z ? local.zy : local.xy+3.7)*float2(1,.62))+_Charred*float2(61,37);
                // Two of the same kind side by side differ: one all black, one with more bare metal and rust, one grey with ash.
                half3 own=frac(_Charred*float3(7.31,13.7,23.9));
                half broad=Soot(grain*.9+7.3)+.5h*Soot(grain.yx*2.3);
                half mid=Soot(grain*6)+.6h*Soot(grain.yx*15);
                half fine=Soot(grain*43)+.7h*Soot(grain.yx*110);
                // The stencilled numbers are as matt as rubber, and burn away with the paint. So is dried mud, but
                // the sheet has metal under it. Wear, weather and soot have already changed the surface's own.
                bool ink=uv.y>=.984375;
                half rubber=ink ? 0 : max(smoothstep(.09h,.05h,surface.smoothness)*step(SAMPLE_TEXTURE2D_LOD(_FinishMap,sampler_FinishMap,uv,2).b,.04h),step(ash.r,.006h)), heap=step(.4h,ash.r);
                half hollow=ink ? 0 : 1-surface.occlusion;
                half3 steel=lerp(half3(.052,.053,.058),half3(.125,.122,.124),saturate(.5h+.6h*mid+.3h*fine));
                half3 oxide=lerp(half3(.066,.031,.019),half3(.205,.094,.045),saturate(.5h+.7h*mid+.5h*fine));
                half rust=(.3h+.6h*own.x)*smoothstep(-.12h,.3h,broad+.4h*mid+.16h*fine+.3h*own.x-.25h);
                half3 bare=lerp(steel,oxide,rust);
                // Fresh soot lies over everything but some patches, where it flaked off with the paint.
                half sooted=saturate(black+(1-aged)*(1.05h+.5h*broad)+.1h+.45h*own.y+.45h*broad+.3h*mid+.5h*hollow);
                bare=lerp(bare,half3(.013,.012,.0115),.88h*sooted);
                // Burnt rubber is a black crust that turns grey where it burnt through.
                bare=lerp(bare,lerp(half3(.016,.015,.015),half3(.17,.163,.155),aged*smoothstep(-.1h,.5h,mid+.6h*fine+.25h*up)),rubber);
                half lies=smoothstep(.3h,.85h,up)*smoothstep(-.3h,.3h,broad+.5h*mid)+.45h*smoothstep(.3h,.62h,mid+.4h*broad+.2h*fine);
                lies=max(aged*saturate(lies)*(1-.55h*sooted)*(1-.5h*rubber),heap);
                surface.albedo=lerp(bare,half3(.33,.315,.292)*(.86h+.5h*fine+.3h*mid),max((.35h+.5h*own.z)*lies,.82h*heap));
                surface.smoothness=lerp(.24h,.08h,max(max(rust,sooted),max(lies,rubber)));
                surface.metallic=.35h*(1-rust)*(1-sooted)*(1-lies)*(1-rubber);
            }

            // Snow on what faces up. The first flakes lie between the last bare spots, and it falls off in patches too.
            // Steel sheds it where it is steep. Over the engine it melts, and leaves the paint wet.
            half SnowLies(float3 positionWS, half up, out half wet)
            {
                half cover=half((unity_RendererUserValue>>25)&31u)/31.0h;
                half lies=0;
                wet=0;
                // The two top bits mean a wreck and a piece of scenery, which keep something else there.
                [branch] if (cover>0 && (unity_RendererUserValue&0xc0000000u)==0u)
                {
                    float3 local=TransformWorldToObject(positionWS);
                    float2 grain=local.xz+local.y*float2(.67,-.81);
                    half broad=Soot(grain*2.3), fine=Soot(grain.yx*9.7)+.6h*Soot(grain*31);
                    half warm=1-smoothstep(.7h,1.05h,length((local-_Warm.xyz)*float3(.8,1,1))/_Warm.w+.35h*broad+.15h*fine);
                    half level=smoothstep(.7h,.92h,up+.12h*broad);
                    wet=.8h*warm*level*cover;
                    // As much of the steel is hidden as the flakes cover, and at the edges of the patches it shows through.
                    lies=level*(1-warm)*saturate(2.2h*cover-.6h+(broad+.7h*fine)*(1-abs(2*cover-1))*2);
                }
                return lies;
            }

            half4 AtlasFragment(Varyings input, half4 ash : COLOR0) : SV_Target
            #elif defined(_VILLAGE) || defined(_BAZAAR)
            Varyings AtlasVertex(Attributes input, out half dye : COLOR0)
            {
                dye=input.staticLightmapUV.x;
                return LitPassVertex(input);
            }
            half4 AtlasFragment(Varyings input, half dye : COLOR0) : SV_Target
            #else
            Varyings AtlasVertex(Attributes input) { return LitPassVertex(input); }
            half4 AtlasFragment(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            #endif
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData surface;
                float2 pane;
                int id=Swatch(input.uv,pane);
                #if defined(_VILLAGE) || defined(_BAZAAR)
                // Printed elevations keep their original plaster, brick or timber dye.
                if (HouseValue()==0x40000001u) id=(int)round(dye);
                #endif
                #if defined(_VEHICLES)
                half side=Tear(input.uv,input.positionWS,.96,IS_FRONT_VFACE(face,true,false));
                input.normalWS*=side;
                #endif
                bool scanned=DrySurface(id,input,surface);
                #if defined(_VEHICLES)
                // Two metres in, a hole of 1.44 m is a tenth of all there is to see, and the cloth lets another tenth through.
                if (side<0) surface.albedo*=.2h;
                #endif
                #if defined(_ARMOUR)
                // Rivets, treads and weld seams go under. What shows is the snow's own soft surface.
                half wet;
                half snow=SnowLies(input.positionWS,normalize(input.normalWS).y,wet);
                surface.normalTS=lerp(surface.normalTS,half3(0,0,1),.85h*snow);
                #endif
                InputData data;
                InitializeInputData(input,surface.normalTS,data);
                InitializeBakedGIData(input,data);
                half tint;
                float blur=9*fwidth(input.uv.x); // panes a pixel, one swatch to a pane
                [branch] if (Finish(id,pane,data.positionWS,input.normalWS,surface,tint))
                {
                    Glaze(pane,tint,data,surface);
                    #if defined(_VILLAGE) || defined(_BAZAAR)
                    [branch] if ((HouseValue()&0x20000000u)!=0u)
                        surface.emission+=RoomLight(pane,blur,data.positionWS,input.normalWS);
                    #if defined(_BAZAAR)
                    // Sand collects on sloping roof lights. Vertical sashes
                    // retain their view of the street.
                    half deposit=smoothstep(.08h,.65h,input.normalWS.y);
                    surface.smoothness=lerp(surface.smoothness,.26h,deposit);
                    surface.albedo=lerp(surface.albedo,half3(.15h,.135h,.109h),.56h*deposit);
                    surface.emission*=1-.76h*deposit;
                    #endif
                    #endif
                }
                #if defined(_ARMOUR)
                // The top bit marks wreck meshes. Live vehicles have no colour stream.
                [branch] if ((unity_RendererUserValue&0x80000000u)!=0u)
                {
                    half unburnt=max(0,_Unburnt);
                    float3 local=TransformWorldToObject(data.positionWS);
                    float2 grain=local.xz+local.y*float2(.67,-.81);
                    half soot=max(.13h,.82h+1.28h*Soot(grain*5)+.91h*Soot(grain.yx*18)+.68h*Soot(grain*47));
                    // A hull that only stopped has no soot colour. On one that burns, the hottest places blacken
                    // first. Then soot spreads from the opening that the fire stands in and runs down the sides in
                    // streaks. Four metres from there half of the dull paint still shows through it.
                    if (ash.r>0)
                    {
                        float2 streak=local.xz+local.y*float2(.13,-.16);
                        half ragged=Soot(streak*1.7);
                        // Paint blisters off in flakes. Each finer noise lies at an angle of its own, or its grid shows.
                        half flakes=.3h*Soot(mul(float2x2(3.44,2.58,-2.58,3.44),streak))+
                            .24h*Soot(mul(float2x2(5.2,-9.7,9.7,5.2),streak))+.2h*Soot(mul(float2x2(23.2,17.4,-17.4,23.2),streak));
                        half clean=unburnt*(.96h+.6h*ragged+flakes);
                        float reach=.36*min(length(local.xz-_Fouled.xz),length(local.xz-_Blown.xz))+(1-saturate(input.normalWS.y))*(.65h-.3h*local.y);
                        half spread=1.75h*(1-unburnt)-reach+.55h*ragged+.3h*Soot(streak*6);
                        half settled=max(.86h*saturate(2.6h*spread),.52h*(1-unburnt)*saturate(1.2h+spread));
                        ash.a=max(saturate((ash.a-clean)/max(1-clean,.16h)),settled);
                        surface.albedo*=lerp(half3(.58,.53,.49),1,unburnt);
                    }
                    surface.albedo=lerp(surface.albedo,ash.rgb*soot*GetBaseColor().rgb,ash.a);
                    surface.smoothness=lerp(surface.smoothness,.16h,ash.a);
                    surface.metallic=lerp(surface.metallic,.08h,ash.a);
                    [branch] if (ash.r>0 && _Unburnt<.55)
                    {
                        // The flames leave the far ends last.
                        float reach=min(length(local-_Fouled.xyz),length(local-_Blown.xyz)), up=input.normalWS.y;
                        half over=saturate(3.2h*(1-1.8h*unburnt)-.22h*reach*(1.8h*unburnt)+.8h*Soot(grain*1.7));
                        half black=saturate(1.15h-.62h*reach)-.35h*saturate(up);
                        [branch] if (_Fouled.w<0)
                        {
                            // The skin of an aircraft: black while the fire spreads, ash once it has eaten through, and
                            // beyond the reach of its heat the paint stays under the soot.
                            over*=1-smoothstep(.75h,1.15h,reach/-_Fouled.w+.25h*Soot(grain*1.7));
                            black=max(black,saturate(3.2h*unburnt));
                        }
                        SurfaceData left=surface;
                        Burnt(input.uv,local,TransformWorldToObjectDir(input.normalWS),up,ash,black,saturate(-_Unburnt),left);
                        surface.albedo=lerp(surface.albedo,left.albedo*GetBaseColor().rgb,over);
                        surface.smoothness=lerp(surface.smoothness,left.smoothness,over);
                        surface.metallic=lerp(surface.metallic,left.metallic,over);
                    }
                }
                [branch] if (_Fouled.w>0)
                {
                    float3 from=(TransformWorldToObject(data.positionWS)-_Fouled.xyz)*float3(1,1.8,.8);
                    half fouled=.9h*saturate(1.8h-1.8h*length(from)/_Fouled.w+.9h*Soot(from.xz*2.3+from.y)+.5h*Soot(from.xz*7));
                    surface.albedo=lerp(surface.albedo,half3(.02h,.018h,.016h),fouled);
                    surface.smoothness=lerp(surface.smoothness,.16h,fouled);
                    surface.metallic=lerp(surface.metallic,.08h,fouled);
                }
                surface.albedo=lerp(surface.albedo*(1-.3h*wet),half3(.77h,.83h,.87h),snow); // As the ground of Rimewater
                surface.smoothness=lerp(lerp(surface.smoothness,.6h,wet),.12h,snow);
                surface.metallic*=1-snow;
                #endif
                // What is left of a house or a field work (FieldView.Burnt): black ash around
                // the hit, grey dust on whatever faces up, and no lamp behind the glass.
                uint ruin=unity_RendererUserValue;
                half share=half((ruin>>22)&63u)/63.0h;
                [branch] if ((ruin&0x40000000u)!=0u && share>0)
                {
                    float2 middle=TransformObjectToWorld(float3(0,0,0)).xz;
                    float2 hit=middle+(float2(ruin&255u,(ruin>>8)&255u)-128)*.25;
                    float reach=max(1u,(ruin>>16)&63u)*.25;
                    float2 grain=data.positionWS.xz+data.positionWS.y*float2(.67,-.81);
                    half mottle=Soot(grain*1.1)+.6h*Soot(grain.yx*4.3)+.35h*Soot(grain*17);
                    half dust=share*smoothstep(.15h,.9h,input.normalWS.y)*saturate(.46h+.8h*mottle);
                    half burn=share*(1-smoothstep(.35h,1.1h,distance(data.positionWS.xz,hit)/reach-.5h*mottle));
                    // Ash stays in pockets around the break. Pale dust catches on the upper faces of the rubble.
                    half ash=burn*saturate(.5h-mottle);
                    surface.albedo=lerp(surface.albedo,.04h,ash);
                    surface.albedo=lerp(surface.albedo,half3(.33h,.315h,.29h),dust*(1-ash));
                    half cover=max(dust,burn);
                    surface.smoothness=lerp(surface.smoothness,.12h,cover);
                    surface.metallic*=1-cover;
                    surface.emission*=1-share;
                }
                #if defined(_VILLAGE) || defined(_BAZAAR) || defined(_ARMOUR) || defined(_VEHICLES)
                // Soot around the holes that bombs made in this roof, and where they hit a camp, a nest or a bunker.
                #if defined(_ARMOUR) || defined(_VEHICLES)
                const uint sooty=0x50000000u, flags=0xd0000000u;
                #else
                const uint sooty=0x80000000u, flags=sooty;
                #endif
                [branch] if ((ruin&flags)==sooty)
                {
                    float2 grain=data.positionWS.xz+data.positionWS.y*float2(.67,-.81);
                    half ragged=.7h*Soot(grain*1.7)+.5h*Soot(grain.yx*5.1)+.3h*Soot(grain*19), black=0;
                    uint first=ruin&0xffffu, count=(ruin>>16)&15u;
                    for (uint i=0;i<count;i++)
                    {
                        float4 hole=Hit(first+i);
                        float3 from=data.positionWS-hole.xyz;
                        // It settles thinly on what lies in the room below.
                        float away=max(length(from.xz),.7*abs(from.y))/abs(hole.w);
                        black=max(black,saturate(1.5h-away+ragged));
                    }
                    black*=.88h;
                    surface.albedo=lerp(surface.albedo,half3(.026h,.023h,.021h),black);
                    surface.smoothness=lerp(surface.smoothness,.12h,black);
                    surface.metallic*=1-black;
                }
                #endif
                #if defined(_VEHICLES) || defined(_ARMOUR) || defined(_BAZAAR) || defined(_VILLAGE)
                // Widen highlights only where the normals vary within a pixel.
                #if defined(_VILLAGE)
                if (scanned)
                #endif
                surface.smoothness=GeometricNormalFiltering(surface.smoothness,data.normalWS,.14,.16);
                #endif
                #if defined(_ARMOUR)
                bool mirrors=UseEnvironmentReflections() && _OcclusionStrength>1;
                #else
                bool mirrors=UseEnvironmentReflections();
                #endif
                half4 color=UniversalFragmentPBR(data,surface,IsSpecularSetup(),UseSpecularHighlights(),
                    UseAlphaPremultiply(),UseClearCoat() || UseClearCoatMap(),ReceiveShadows(),
                    IsSurfaceTypeTransparent(),mirrors);
                #if defined(_ARMOUR)
                [branch] if (_OcclusionStrength>1)
                    // By eye, so that men stand out against shaded ground: their folds and edges are darker than the sky makes
                    // them, to the power 3.5. That gives the contrast they had before the shade followed the law.
                    color.rgb*=pow(1-Enclosed(input.positionCS),_OcclusionStrength-1);
                else
                {
                    // Paint is rough, so it mirrors all of the sky and the ground that lies its way, as bright as they light it.
                    BRDFData finish;
                    InitializeBRDFData(surface,finish);
                    half facing=saturate(dot(data.normalWS,data.viewDirectionWS));
                    half3 mirrored=SampleSH(reflect(-data.viewDirectionWS,data.normalWS))*Mirrors(finish.specular,finish.perceptualRoughness,facing);
                    half3 dim=_GlossyEnvironmentColor.rgb*EnvironmentBRDFSpecular(finish,Pow4(1-facing));
                    color.rgb+=(mirrored-dim)*min(1-Enclosed(input.positionCS),surface.occlusion);
                }
                #endif
                // A window lights the ground in front of it, not the wall it sits in.
                #if !defined(_VILLAGE) && !defined(_BAZAAR)
                half4 lamp=LampLight(data.positionWS,data.normalWS);
                #else
                half4 lamp=FlashLight(data.positionWS,data.normalWS);
                #endif
                color.rgb=(color.rgb-surface.emission)*lamp.a+surface.emission+surface.albedo*lamp.rgb;
                #if defined(_VILLAGE) || defined(_BAZAAR)
                color.rgb=GroundShade(color.rgb,TransformObjectToWorld(float3(0,0,0)).xz);
                #elif defined(_VEHICLES)
                if ((unity_RendererUserValue&0x40000000u)!=0u)
                    color.rgb=GroundShade(color.rgb,(unity_RendererUserValue&0x80000000u)!=0u ?
                        data.positionWS.xz : TransformObjectToWorld(float3(0,0,0)).xz);
                #endif
                color.rgb=ClampExposed(data.preExposureMultiplier*BlendDistanceFog(color.rgb,input.positionCS));
                color.rgb=ValleyMist(color.rgb,data.positionWS);
                return color;
            }
            ENDHLSL
        }
        UsePass "Siltline/Grove/ShadowCaster"
        // As in Universal Render Pipeline/Lit, with the tyres of a burning wreck in the shape of the colour pass.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex AtlasDepthVertex
            #pragma fragment AtlasDepthFragment
            #pragma shader_feature_local_vertex _ _ARMOUR
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"

            #include "Tears.hlsl"
            #if defined(_ARMOUR)
            #include "Melt.hlsl"
            Varyings AtlasDepthVertex(Attributes input, half4 colour : COLOR, float3 whole : TEXCOORD3, out float3 at : TEXCOORD9)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Melt(input.position,colour.r,whole);
                at=1e6; // No canvas on these.
                return DepthOnlyVertex(input);
            }
            #else
            Varyings AtlasDepthVertex(Attributes input, out float3 at : TEXCOORD9)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                at=TransformObjectToWorld(input.position.xyz);
                return DepthOnlyVertex(input);
            }
            #endif
            half AtlasDepthFragment(Varyings input, float3 at : TEXCOORD9) : SV_Target
            {
                #if defined(_ALPHATEST_ON)
                Tear(input.uv,at,1,true);
                #endif
                return DepthOnlyFragment(input);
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
            #pragma target 3.5
            #pragma vertex AtlasNormalsVertex
            #pragma fragment AtlasNormalsFragment
            #pragma shader_feature_local_vertex _ _ARMOUR
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"

            #include "Tears.hlsl"
            #if defined(_ARMOUR)
            #include "Melt.hlsl"
            Varyings AtlasNormalsVertex(Attributes input, half4 colour : COLOR, float3 whole : TEXCOORD3, out float3 at : TEXCOORD9)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Melt(input.positionOS,colour.r,whole);
                at=1e6; // No canvas on these.
                return DepthNormalsVertex(input);
            }
            #else
            Varyings AtlasNormalsVertex(Attributes input, out float3 at : TEXCOORD9)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                at=TransformObjectToWorld(input.positionOS.xyz);
                return DepthNormalsVertex(input);
            }
            #endif
            void AtlasNormalsFragment(Varyings input, float3 at : TEXCOORD9, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC, out half4 normal : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint layers : SV_Target1
                #endif
                )
            {
                #if defined(_ALPHATEST_ON)
                input.normalWS*=Tear(input.uv,at,1,IS_FRONT_VFACE(face,true,false));
                #endif
                DepthNormalsFragment(input,normal
                #ifdef _WRITE_RENDERING_LAYERS
                    ,layers
                #endif
                );
            }
            ENDHLSL
        }
    }
}
