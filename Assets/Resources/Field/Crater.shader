Shader "Siltline/Crater"
{
    // What a shell leaves round its hole: the earth it threw out, and on top of that broken paving, clods and
    // chips. Everything takes its colour from the ground where it lies, so a slab matches the court it came from.
    // And what a burning hull leaves round itself: soot, ash and singed ground.
    Properties
    {
        _BaseMap ("Ground", 2D) = "white" {}
        _Streets ("Street coordinates", 2D) = "black" {}
        _Crust ("Bare earth scan", 2D) = "linearGray" {}
        _Grass ("Turf scan", 2D) = "linearGray" {}
        _Urban ("Urban paving", Float) = 0
        [HideInInspector] _BaseColor ("Unused", Color) = (1,1,1,1)
        [HideInInspector] _Cutoff ("Unused", Float) = .5
        [HideInInspector] _From ("Source blend", Float) = 1
        [HideInInspector] _Onto ("Target blend", Float) = 0
        [HideInInspector] _Solid ("Writes depth", Float) = 1
        // The depth and shadow passes come from Lit, which asks for this. Without it they draw the backs too.
        [HideInInspector] _Cull ("Cull", Float) = 2
        [HideInInspector] _Again ("Drawn once more to weigh it, without a trace", Float) = 0
        [HideInInspector] _Lift ("Drawn over the ground it lies on", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Crater"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_From] [_Onto]
            ZWrite [_Solid]
            Cull [_Cull]
            Offset [_Lift], [_Lift]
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

            TEXTURE2D(_BaseMap);
            TEXTURE2D(_Streets);
            TEXTURE2D(_Crust);
            TEXTURE2D(_Grass);
            half _Urban, _Again;
            half4 _FreshEarth;
            float _Moment, _Radiated;
            float4 _CoverHalf; // half the width and length of a magazine's cover, in metres

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 colour : TEXCOORD2; // Alpha says whether the ground here breaks like stone.
                nointerpolation float3 hole : TEXCOORD3;
                half3 fogDugFar : TEXCOORD4;
                float3 cover : TEXCOORD5; // where on a cover, in metres from its middle, and 1 on its underside
            };

            // Asphalt within the kerbs, slabs where the ground's own picture is paved, turf or sand for the rest.
            half4 Surface(float2 at)
            {
                float2 uv=saturate((at-.5*_Vale.xy)/_Vale.z+.5);
                half4 ground=SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_LinearClamp,uv,1.8);
                half road=step(.34h,SAMPLE_TEXTURE2D_LOD(_Streets,sampler_LinearClamp,uv,0).r);
                return half4(lerp(ground.rgb,half3(.139,.14,.138),_Urban*road),_Urban*max(road,step(.5h,ground.a)));
            }

            // hole: the middle and radius of the crater, or where one piece lies and zero, or where a hull burns and
            // less than zero: the moment it caught fire, in seconds.
            // make: how bright a face is, how much of it is the ground's surface instead of the earth below, and
            // whether that takes stone. A half there is a sod, which has grass where the second one is high. Below a half, alpha marks the
            // colour of something else than ground. Torn plate has its thickness there, in eighths of a millimetre, and
            // less than zero in hole: the moment it was thrown, glowing. For what lies flat the second one is how deep the ground is dug,
            // as the ground's own shader gets it. A first one of 1 there is paving that has kept its place round the hole.
            // Something else than ground with more than zero in hole is the cover of a magazine: make is the place on it, from 0 to 1,
            // and its underside. The part of hole after the point tells covers apart, and from 1 on it has been thrown.
            // For burnt ground the first is how far out this is, from the hull to twice as far as its heat lights anything.
            Varyings Vert(float3 position : POSITION, half3 normal : NORMAL, half4 make : COLOR, float3 hole : TEXCOORD0)
            {
                Varyings o;
                o.world=TransformObjectToWorld(position);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(normal);
                bool own=make.a<.5h, piece=own || hole.z==0, cover=own && hole.z>0;
                half4 under=Surface(piece ? hole.xy : position.xz);
                o.colour=under;
                if (piece) o.colour.rgb=own ? make.rgb*make.rgb :
                    2*make.r*lerp(_FreshEarth.rgb,under.rgb,make.g*lerp(.55h-.55h*make.b,1,under.a));
                // Laws.Radiated: torn plate leaves the hull at a dull red 950 K. For a piece the colour's alpha is what is left, in thousands of kelvin.
                if (piece) o.colour.a=own && hole.z<0 ? pow(1.166+_Radiated*max(0,_Moment+hole.z)/max(.5,make.a*31.9),-1/3.0) : 0;
                if (piece && !own && abs(make.b-.5h)<.2h) o.colour=half4(under.rgb,-1);
                if (cover) o.colour.a=-.25h;
                o.cover=float3((2*make.rg-1)*_CoverHalf.xy,make.b);
                o.hole=cover ? float3(step(1,hole.z),64*frac(hole.z),0) : float3(hole.xy,piece ? 0 : hole.z);
                o.fogDugFar=half3(saturate(ClearAir(o.world)),make.gr);
                return o;
            }

            // Broken stone and clods of one size, at most one to a cell. Gives how much of this pixel one covers,
            // the shade it casts, and which way its side leans.
            half4 Chips(float2 p,half density,half rough,float2 sun,out half kind)
            {
                float2 cell=floor(p);
                float3 h=frac(cell.xyx*float3(.1031,.1030,.0973));
                h+=dot(h,h.yxz+33.33);
                h=frac((h.xxy+h.yzz)*h.zyx);
                kind=frac(h.x*7.31+h.z);
                float2 turn;
                sincos(h.y*TWO_PI,turn.x,turn.y);
                float2x2 spin=float2x2(turn.y,turn.x,-turn.x,turn.y);
                half size=lerp(.09h,.4h,h.z*h.z*h.z), wide=lerp(.62h,1,kind);
                float2 at=mul(spin,p-cell-.5-(h.zy-.5)*.42)/size, shaded=at-mul(spin,sun);
                half edge=max(max(abs(at.x)*wide,abs(at.y)),dot(abs(at),half2(.55,.78)))+rough;
                half cast=max(max(abs(shaded.x)*wide,abs(shaded.y)),dot(abs(shaded),half2(.55,.78)));
                half soft=max(.08h,fwidth(p.x)+fwidth(p.y))/size*.5h, there=step(h.x,density);
                half2 lean=edge<.5h ? 0 : abs(at.x)*wide>abs(at.y) ? half2(sign(at.x),0) : half2(0,sign(at.y));
                return half4(there*(1-smoothstep(1-soft,1+soft,edge)),there*(1-smoothstep(.8h,1.25h,cast)),mul(lean,(half2x2)spin));
            }

            // Smooth patches one unit across, from 0 to 1.
            half Patches(float2 p)
            {
                float2 cell=floor(p), f=p-cell;
                f*=f*(3-2*f);
                float4 x=frac((cell.x+float4(0,1,0,1))*.1031), y=frac((cell.y+float4(0,0,1,1))*.1031);
                float4 mix=x*(y+33.33)+y*(x+33.33)+x*(x+33.33);
                half4 h=frac((x+y+2*mix)*(x+mix));
                return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
            }

            // The cover of a magazine: painted steel with a row of bolts along its rim, and a welded grid of ribs underneath. at is the
            // place on it in metres, size half its width and length, pixel how wide a pixel is there. Fire has gone out round its rim and
            // scorched the paint from there inwards, further on one side, and covered the underside in soot, grey where the soot
            // itself burnt off and brown where the primer still shows. The last number is how high this place stands, in metres.
            half4 MagazineCover(float2 at,float2 size,bool under,half burnt,half seed,half pixel)
            {
                float2 rim=size-abs(at);
                half edge=min(rim.x,rim.y), blot=Patches(at/.23+seed)-.5h, fleck=Patches(at/.05-seed)-.5h, fine=Patches(at/.012+seed)-.5h;
                half dent=.012h*burnt*(Patches(at/.3-seed)+.3h*blot);
                if (under)
                {
                    float2 bay=size/float2(1,2), off=abs(at-bay*round(at/bay));
                    half rib=min(off.x,off.y), wall=max(.006h,pixel);
                    half stands=max(1-smoothstep(.014h,.014h+wall,rib),1-smoothstep(.03h,.03h+wall,edge));
                    half3 steel=lerp(half3(.026,.021,.017),half3(.07,.064,.057),saturate(1.2h*blot+.8h*fleck+.4h*fine));
                    steel=lerp(steel,half3(.062,.037,.025),saturate(.7h*fleck-1.2h*blot+.4h*fine-.1h));
                    steel*=lerp(.45h+.55h*smoothstep(0,.09h,min(rib,edge)),1.25h,stands);
                    return half4(steel*(1+.5h*fine),dent+.045h*stands);
                }
                float2 row=rim.x<rim.y ? float2(rim.x-.045,at.y) : float2(rim.y-.045,at.x);
                row.y=(frac(row.y/.145)-.5)*.145;
                half head=1-smoothstep(.013h-.5h*pixel,.013h+max(.004h,.5h*pixel),length(row));
                float2 lean;
                sincos(seed,lean.x,lean.y);
                half scorch=burnt*saturate(.62h-2.2h*edge+1.3h*blot+.7h*fleck+.3h*fine+.95h*dot(lean,at));
                half3 paint=half3(.24,.176,.106)*(1+.25h*blot+.2h*fine);
                paint=lerp(paint,half3(.105,.066,.042),.8h*smoothstep(.05h,.55h,scorch));
                paint=lerp(paint,half3(.028,.024,.021)*(1+.6h*fine),.92h*smoothstep(.3h,1,scorch));
                // Bare steel where it slid.
                paint=lerp(paint,half3(.2,.185,.17),.6h*burnt*smoothstep(.26h,.42h,fleck+.5h*fine)*smoothstep(.1h,.02h,edge)*smoothstep(0,.01h,edge));
                return half4(paint*(1-.35h*(1-smoothstep(0,.012h,abs(edge-.085h)))),dent+.007h*head);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 xy=i.world.xz;
                bool thrown=i.hole.z>0, burnt=i.hole.z<0, plate=thrown && i.fogDugFar.z>.9h;
                // The same scan of bare earth that lines the hole. Upright faces take it from the side.
                half3 facing=abs(i.normal);
                bool lying=i.hole.z!=0 || facing.y>.6h, east=facing.x>facing.z;
                half4 grain=SAMPLE_TEXTURE2D(_Crust,sampler_LinearRepeat,(lying ? xy : east ? i.world.zy : i.world.xy)/(i.hole.z!=0 ? 7 : 1.6))*2-1;
                half4 colour=half4(i.colour.rgb*max(.25h,1+.75h*grain.b),1);
                half3 n=normalize(i.normal);
                if (i.hole.z==0) n=normalize(n+.75h*(lying ? half3(grain.r,0,grain.g) : east ? half3(0,grain.g,grain.r) : half3(grain.r,grain.g,0)));
                UNITY_BRANCH if (i.colour.a<-.5h)
                {
                    // The same blades as on the ground beside it (AmberGround.shader). Where they end the earth is dark and
                    // full of roots, and further down it is what the shell dug up.
                    half4 blades=SAMPLE_TEXTURE2D(_Grass,sampler_LinearRepeat,xy/3)*2-1;
                    half grass=i.fogDugFar.y+.3h*(Patches(xy/.06)-.5h)+.25h*blades.a, turf=smoothstep(.36h,.56h,grass);
                    half3 earth=_FreshEarth.rgb*max(.25h,1+.75h*grain.b)*lerp(1,.6h,smoothstep(0,.3h,grass));
                    half3 sward=i.colour.rgb*lerp(half3(1.2,1.06,1),half3(.82,.96,.8),saturate(.5h+.7h*blades.a))*Tone(1.3h*blades.b);
                    colour.rgb=2*i.fogDugFar.z*lerp(earth,sward,turf);
                    n=normalize(lerp(n,normalize(i.normal)+1.5h*half3(blades.r,0,blades.g),turf));
                }
                else UNITY_BRANCH if (i.colour.a<-.1h)
                {
                    float2 wide=fwidth(i.cover.xy);
                    half4 made=MagazineCover(i.cover.xy,_CoverHalf.xy,i.cover.z>.5,i.hole.x,i.hole.y,max(wide.x,wide.y));
                    colour.rgb=made.rgb;
                    // Its rim stands between two faces that look away from each other. What stands up on it leans away from its top.
                    float3 right=ddx(i.world), up=ddy(i.world), flat=cross(up,right);
                    n=normalize(lerp(normalize(flat)*sign(dot(flat,GetWorldSpaceViewDir(i.world))),normalize(i.normal),smoothstep(.6h,.95h,length(i.normal))));
                    float3 a=cross(up,n), b=cross(n,right);
                    float area=dot(right,a);
                    n=normalize(abs(area)*n-sign(area)*(ddx(made.a)*a+ddy(made.a)*b));
                }
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                UNITY_BRANCH if (thrown)
                {
                    half stone=i.colour.a;
                    half3 earth=_FreshEarth.rgb;
                    // Thrown out in uneven rays: a thick collar, then tongues that thin out into dust and single clods.
                    float2 d=(xy-i.hole.xy)/i.hole.z;
                    float r=length(d);
                    float2 way=d/max(r,.001), seed=i.hole.xy*.037;
                    half fine=SAMPLE_TEXTURE2D_LOD(_Crust,sampler_LinearRepeat,seed.yx+way*.17+d*.06,3).a-.5h;
                    half streak=SAMPLE_TEXTURE2D_LOD(_Crust,sampler_LinearRepeat,seed+way*.42+d*.025,2).a;
                    half4 crumb=SAMPLE_TEXTURE2D(_Crust,sampler_LinearRepeat,xy/2.3+seed)*2-1;
                    // Rays of three widths, 33, 13 and 5 degrees, that bend round the clods.
                    float2 bent=way+.06*crumb.rg;
                    half ray=smoothstep(.35h,1.3h,.62h*Patches(way*1.7+seed)+.55h*Patches(bent*4.3-seed)+.3h*Patches(bent*12.7+seed.yx)+.7h*fine);
                    half ends=1-smoothstep(2,2.6,r);
                    // How thick it lies. It thins out with distance, slowest along the strongest rays, so few of them reach far.
                    half lies=(1.3h+4*ray*ray)*pow(max(r,.9),4*ray-6)*ends;
                    // Paving stays in sight between the rays, and the blast has swept what stands up over the hole.
                    lies*=lerp(1,.35h+.65h*ray,stone)*(plate ? .9h*smoothstep(.62,1.02,r) : 1);
                    // It lies highest round the lip, a sixth of the hole's radius, and falls off steeply into it.
                    half side=r<.98 ? .16h : .34h, k=(r-.98)/side, collar=plate ? 0 : exp(-k*k)*(.6h+.6h*ray)*(1-.5h*stone);
                    // The thinner it lies the more of the old ground shows between the crumbs, so no ray ends in an outline.
                    half cover=1-exp(-lies*max(.08h,1-.6h*grain.a-.8h*crumb.a));
                    // Pale dust settles further out, in streaks.
                    half dust=(plate ? .3h : .75h)*exp(-1.35*max(0,r-1))*(.3h+.7h*ray)*saturate(1.9h*streak-.25h)*ends;
                    half3 pale=lerp(earth*1.7h,half3(.34,.32,.28),.65h*stone);
                    colour.rgb=lerp(pale,earth*(1+.45h*grain.b+.35h*crumb.b)*lerp(1.3h,.8h,saturate(collar)),cover);
                    // The ground's own shader draws the inside of a hole, this one's or a neighbour's.
                    half dug=smoothstep(.5h,.68h,i.fogDugFar.y);
                    colour.a=max(cover,dust)*(1-dug);
                    n=normalize(n+(half3(crumb.r,0,crumb.g)*(.7h+.6h*collar)+half3(way.x,0,way.y)*(.34h*k/side*collar))*cover);
                    // Broken stone and clods lie thick by the hole and thin out over several metres.
                    half density=exp(-1.9*max(0,r-1))*(.4h+ray)*saturate(.8h+1.5h*grain.a)*ends*(1-.75h*dug);
                    float2 behind=-sun.direction.xz/max(.25,sun.direction.y)*.38;
                    half kind, big;
                    half4 chip=Chips(xy/.19+seed,density,.35h*crumb.a,behind,kind), block=Chips(xy/.5-seed,density,.35h*crumb.a,behind,big);
                    half cast=max(chip.y,block.y);
                    chip=lerp(chip,block,block.x);
                    kind=lerp(kind,big,block.x);
                    // The broken stone under a road (AmberGround.shader), and crumbs of what lay on it.
                    half3 broken=kind<lerp(.12h,.78h,stone) ?
                        lerp(i.colour.rgb,half3(.22,.198,.17),.3h+.5h*kind)*(.8h+.6h*kind) : earth*(.8h+.7h*kind);
                    colour=lerp(colour,half4(earth*.35h,1),.55h*cast*(1-chip.x)*sun.shadowAttenuation);
                    colour=lerp(colour,half4(broken*(1+.5h*crumb.b),1),chip.x);
                    n=normalize(n+half3(chip.z+.5h*crumb.r,0,chip.w+.5h*crumb.g)*.85h*chip.x);
                    if (plate) colour=half4(lerp(i.colour.rgb*(.92h+.3h*crumb.b+.24h*Patches(xy/.03)),colour.rgb,colour.a),1);
                }
                else UNITY_BRANCH if (burnt)
                {
                    // The fire eats its way out from under the hull, fast at first, in uneven tongues. It takes grass
                    // tuft by tuft, so the edge is ragged. Soot fades out over sand and stone.
                    float2 seed=i.hole.xy*.037;
                    float age=_Moment+i.hole.z;
                    half4 crumb=SAMPLE_TEXTURE2D(_Crust,sampler_LinearRepeat,xy/2.3+seed)*2-1;
                    half tongue=Patches(xy/2.6+seed)-.5h, lick=Patches(xy/.8-seed)-.5h, fleck=Patches(xy/.27+seed)-.5h;
                    // Tufts go before they are finer than a pixel.
                    half tuft=(Patches(xy/.11-seed)-.5h)*saturate(1.6h-10*(fwidth(xy.x)+fwidth(xy.y)));
                    half turf=_Urban*(1-i.colour.a), reach=1-.92h*exp2(-.28*age);
                    half far=2*i.fogDugFar.z/reach+(tongue+.5h*lick)*.6h+.24h*fleck+.12h*crumb.a+turf*(.45h*tuft-.12h*lick);
                    half soft=lerp(.48h,.3h,turf);
                    half black=1-smoothstep(.5h-soft,.5h+soft,far);
                    // What has burnt to the end within a minute or two lies on the black as ash, most of it near the hull.
                    half ash=black*smoothstep(20,100,age)*
                        smoothstep(.35h,.8h,Patches(xy/1.7+seed.yx)+.6h*lick+.7h*fleck+.5h*crumb.b-.4h*far);
                    // Beyond that the ground is singed, with drops of what splashed out.
                    half drops=smoothstep(lerp(.22h,.1h,turf),lerp(.34h,.55h,turf),fleck+.35h*lick)*(1-smoothstep(lerp(.7h,.45h,turf),1.2h,far))*(1-.6h*turf);
                    black=max(black,.85h*drops);
                    half singed=(1-smoothstep(.45h,lerp(1.2h,1,turf),far))*saturate(.7h+.7h*lick+.5h*crumb.b);
                    // What a grass fire leaves, by measurement (docs/FORMULAS.md): black ash, among it stalks that only charred,
                    // more of them towards the edge, and white ash.
                    half stalks=saturate(1.3h*far+1.2h*tuft+.3h*crumb.b-.05h);
                    half3 left=lerp(half3(.0135,.012,.0105)*(1+.7h*crumb.b),lerp(.04h,half3(.112,.083,.055),stalks)*(1+.6h*crumb.b),turf);
                    half3 pale=lerp(lerp(half3(.066,.05,.035),half3(.27,.215,.15),saturate(.4h+lick+fleck+.6h*crumb.b)),half3(.465,.445,.43),turf);
                    colour.rgb=lerp(i.colour.rgb*lerp(half3(.3,.26,.21),half3(.62,.42,.27),turf),left,black);
                    colour.rgb=lerp(colour.rgb,pale,ash*lerp(.8h,saturate(.6h*(lick+fleck)+.15h*crumb.b),turf));
                    colour.a=max(.95h*black,.8h*singed)*(1-smoothstep(.5h,.68h,i.fogDugFar.y));
                    n=normalize(n+half3(crumb.r,0,crumb.g)*.6h*black);
                }
                sun.shadowAttenuation=lerp(sun.shadowAttenuation,1,GetMainLightShadowFade(i.world));
                sun.color*=SampleMainLightCookie(i.world);
                half diffuse=Sunlit(n,sun.direction,LooseSlopes)*sun.shadowAttenuation;
                // The sky, and the sunlit ground beside a face that leans.
                half3 land=LandLight(n,sun.color,diffuse,Enclosed(i.clip))+
                    sun.color*sun.direction.y*half3(.19,.155,.115)*(1-.8h*n.y);
                half4 lamp=LampLight(i.world,n,LooseSlopes);
                half3 lit=colour.rgb*(land*lamp.a+lamp.rgb);
                lit=GroundShade(lit,xy);
                // Steel shines by its heat: 0.7 of a black body (docs/FORMULAS.md), drawn as flames are by its red, the colour that
                // fills the picture first. It was heated unevenly, and scale has flaked off it.
                UNITY_BRANCH if (!thrown && !burnt && i.colour.a>.75h)
                {
                    float hot=i.colour.a+.12*grain.a;
                    half3 glow=half3(1,.225h*max(0,hot-.87),0);
                    lit+=glow*Shining(exp2(35.03-34.09*rcp(max(.5,hot)))/dot(glow,half3(.2126,.7152,.0722)));
                }
                return half4(ValleyMist(MixFog(lit,i.fogDugFar.x),i.world),colour.a*(1-_Again));
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
