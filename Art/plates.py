"""Map plates for the interface: both maps from straight above, and one grey layer for each kind of thing on them.

    python Art/plates.py WORK                                       every plate of both maps, into WORK/out
    python Art/plates.py WORK Foundry 270,480,60,50,0 wood          one view: x, z, height in metres, pitch, yaw

Nothing here redraws the maps. The ground runs the functions of AmberGround.shader, the buildings and plants are the
game's own models in the places of the survey, and a small program of the game's own rules sets their variants, their
floor heights and the boxes on their roofs.

Runs on Linux with OpenGL 4.3 (EGL). BLENDER names the Blender program. SIMULATION names the folder with build.sh and
run.sh, which compile a C# file with Assets/Scripts/Simulation and run it."""
import json
import math
import os
from pathlib import Path
import re
import subprocess
import sys
from time import strftime

import numpy as np

# Blender runs this file directly without adding Art to its module search path.
if __name__=="__main__" and "--" in sys.argv:
    sys.path.insert(0,str(Path(__file__).resolve().parent))
from paint import encoded, linear

ROOT = Path(__file__).resolve().parent.parent
FIELD = ROOT/"Assets"/"Resources"/"Field"
MODELS = FIELD/"Models"
MAPS = ("Foundry","RedSalt")


def battlefield():
    # Map bakes run without Unity. Accept only the literal rules we can read in full.
    source = (ROOT/"Assets/Scripts/Simulation/Battlefield.cs").read_text()
    def rule(label,pattern):
        matches = re.findall(pattern,source,re.M)
        if len(matches)!=1:
            raise ValueError(f"Expected one literal {label} rule in Battlefield.cs, found {len(matches)}")
        return matches[0]
    def size(name):
        return int(rule(name,rf"^\s*internal const int Standard{name}\s*=\s*(\d+)\s*;"))
    def family(name):
        test = r'Grows\(model,\s*"\w+"\)'
        body = rule(name,rf"^\s*internal static bool {name}\(string model\)\s*=>\s*({test}(?:\s*\|\|\s*{test})*)\s*;")
        return tuple(re.findall(r'"(\w+)"',body))
    return size("Width"),size("Height"),family("Tree"),family("Shrub")


W,H,TREES,SHRUBS = battlefield()
SPAN = W+64
# Four by four tiles of 2048 by 1664 pixels, 6.095 to the metre.
TILE = (2048,1664)
PIXELS = (4*TILE[0],4*TILE[1])
METRE = SPAN/PIXELS[0]
DEPTH = round(METRE*PIXELS[1])
WEST, NORTH = (W-SPAN)//2, (H+DEPTH)//2
TILES = [(row,column) for row in range(4) for column in range(4)]
# The heights the scene is built on reach this far past the border.
MARGIN = 64
PATCH = .04


def middle(row,column):
    return WEST+(column+.5)*TILE[0]*METRE, NORTH-(row+.5)*TILE[1]*METRE


def survey(name):
    return json.loads((FIELD/f"{name}.json").read_bytes())


def heights(name):
    """One sample a metre: the survey inside the border, the four-metre country beyond it."""
    from scipy.ndimage import map_coordinates
    inner=np.fromfile(FIELD/f"{name}Heights.bytes","<i2").reshape(H+1,W+1)*.01
    country=np.fromfile(FIELD/f"{name}BeyondHeights.bytes","<i2")*.01
    side=round(len(country)**.5)
    span=4*(side-1)
    z,x=np.mgrid[-MARGIN:H+MARGIN+1,-MARGIN:W+MARGIN+1].astype("f")
    land=map_coordinates(country.reshape(side,side),[(z-(H-span)/2)/4,(x-(W-span)/2)/4],order=1)
    land[MARGIN:MARGIN+H+1,MARGIN:MARGIN+W+1]=inner
    return land.astype("f4")


# What the rules decide: written in C#, around the roof functions of DistrictArchitecture.cs.

PROGRAM = """
using System; using System.IO; using System.Linq; using System.Text; using System.Collections.Generic;
using UnityEngine; using Siltline;
namespace Siltline { static class Plates
{
    %s
    // Stands in for the game's Blockwork, so the roofs below write down their boxes and need no mesh.
    sealed class Blockwork
    {
        readonly StringBuilder boxes=new();
        internal void Start() => boxes.Clear();
        internal string End() => $"[{boxes}]";
        internal void Box(Finish tile,float x,float y,float z,float w,float h,float d,Quaternion? turn=null)
        {
            var q=turn ?? Quaternion.identity;
            Vector3 a=q*Vector3.right, b=q*Vector3.up, c=q*Vector3.forward;
            if (boxes.Length>0) boxes.Append(',');
            boxes.Append(FormattableString.Invariant(
                $"[{(int)tile},{x},{y},{z},{w},{h},{d},{a.x},{a.y},{a.z},{b.x},{b.y},{b.z},{c.x},{c.y},{c.z}]"));
        }
    }
    static readonly Blockwork roof=new();

    static (string key,Func<string> draw) Top(Structure b)
    {
        if (!b.CanAdapt || b.Variant==0 && !b.HasTerrace) return ("",null);
        if (b.HasTerrace) return b.Shell==null || b.Plan!=null ? ("",null) :
            ($"terrace {b.Model} {b.Variant} {b.Desert}",() => Terrace(roof,b,Deck.Whole));
        // A mansard barn has no ridge to carry a lantern.
        bool lantern=b.Variant%%2==1;
        return b.Desert || b.Model=="Barn" && lantern && Styles[b.Id]==1 ? ("",null) :
            ($"ridge {b.Model} {lantern}",() => Ridge(roof,b,lantern));
    }

    // FieldView.cs spreads the looks: a house takes the style whose last neighbour stands furthest off.
    static readonly Dictionary<int,int> Styles=new();

    static void Spread(List<Structure> houses)
    {
        Styles.Clear();
        foreach (var b in houses)
        {
            int count=b.Model=="Slab" ? 2 : b.Model is "Farm" or "Mill" or "Barn" or "SaltArcade" or "MerchantHouse" ? 3 : 1;
            float Nearest(int style) => houses.TakeWhile(o => o!=b).Where(o => o.Model==b.Model && Styles[o.Id]==style)
                .Select(o => (o.Center-b.Center).sqrMagnitude).DefaultIfEmpty(float.PositiveInfinity).Min();
            Styles[b.Id]=Enumerable.Range(0,count).OrderByDescending(Nearest).First();
        }
    }

    static void Main(string[] args)
    {
        foreach (var district in new[]{District.RedSalt,District.Foundry})
        {
            var map=new Skirmish(Vale.Load(district)).Map;
            Spread(map.Structures);
            var tops=new Dictionary<string,string>();
            var houses=map.Structures.Select(b =>
            {
                var (key,draw)=Top(b);
                if (draw!=null && !tops.ContainsKey(key)) tops[key]=draw();
                return FormattableString.Invariant($"{{\\"id\\":{b.Id},\\"model\\":\\"{b.Model}\\",\\"desert\\":{(b.Desert ? 1 : 0)},")+
                    FormattableString.Invariant($"\\"x\\":{b.Center.x},\\"z\\":{b.Center.y},\\"y\\":{map.Natural(b.Center)},\\"yaw\\":{b.Yaw},")+
                    $"\\"style\\":{Styles[b.Id]},\\"fallen\\":{(b.Collapsed ? 1 : 0)},\\"terrace\\":{(b.HasTerrace ? 1 : 0)},\\"top\\":\\"{key}\\"}}";
            }).ToArray();
            var towns=map.Layout.towns.Select(t => FormattableString.Invariant($"[\\"{t.name}\\",{t.point.x},{t.point.y}]"));
            var bases=new[]{1,-1,2,-2}.Select(i => Skirmish.Home(map.Layout,i)).Select(p => FormattableString.Invariant($"[{p.x},{p.y}]"));
            File.WriteAllText(Path.Combine(args[0],district+".world.json"),"{\\"structures\\":["+string.Join(",",houses)+
                "],\\"tops\\":{"+string.Join(",",tops.Select(t => $"\\"{t.Key}\\":{t.Value}"))+"},\\"towns\\":["+
                string.Join(",",towns)+"],\\"bases\\":["+string.Join(",",bases)+"]}");
        }
    }
} }
"""


def block(source,start):
    """A member of a C# or HLSL file, from the line that opens it to its closing brace."""
    at=source.index(start)
    end=source.index("{",at)
    depth=0
    while True:
        depth+=(source[end]=="{")-(source[end]=="}")
        end+=1
        if depth==0: return source[at:end]


def world(work):
    source=(ROOT/"Assets/Scripts/View/DistrictArchitecture.cs").read_text()
    parts=[block(source,start) for start in ("internal enum Deck","static Rect RoofOpening","static void Stack(",
                                             "internal static Mesh Ridge(","internal static Mesh Terrace(")]
    text="\n".join(parts).replace("internal static Mesh","static string")
    text=text.replace(",Mesh reuse=null","")
    text=re.sub(r"kit\.Start\([^;]*\)","kit.Start()",re.sub(r"(?<!\w)Bake\([^;]*\)","kit.End()",text))
    program=work/"Plates.cs"
    program.write_text(PROGRAM.replace("%s",text,1).replace("%%","%"))
    tools=Path(os.environ["SIMULATION"])
    subprocess.run(["zsh",tools/"build.sh",ROOT,work/"rules",program],check=True,
                   env=os.environ|{"NOSTAGE":str(tools/"NoStage.cs")})
    subprocess.run(["zsh",tools/"run.sh",ROOT,work/"rules",work],check=True)


# The ground: AmberGround.shader's own functions, in GLSL.

VECTORS = ("vec2","vec3","vec4")
GLSL_HEAD = f"""#version 430
layout(location=0) out vec4 frag; layout(location=1) out vec4 lanes; in vec2 pos;
uniform vec2 centre, reach; uniform float footprint;
uniform sampler2D _BaseMap,_Streets,_Market,_Asphalt,_Rails,_Floor,_Crust,_Tracks,_Slabs,_Scree,_Ledges,_Grass,_Grit,_Till,_Cover;
uniform sampler2D _Heights,_Beyond; uniform sampler2DArray _SlabMarks,_SlabRelief;
const vec4 _Vale=vec4({W},{H},{SPAN},0), _BaseMap_TexelSize=vec4(1./4096,1./4096,4096,4096), _Market_TexelSize=_BaseMap_TexelSize,
    _Streets_TexelSize=vec4(1./{SPAN},1./{SPAN},{SPAN},{SPAN});"""+"""
const float PI=3.14159265;
// The bearing of nothing is not a number in the game either. Here it draws black, as it did there.
float bearing_of(float y,float x){float a=atan(min(abs(x),abs(y))/max(abs(x),abs(y)));
    if (abs(x)<abs(y)) a=.5*PI-a; if (x<0.) a=PI-a; return y<0. ? -a : a;}
const float _Urban=URBAN; vec4 unity_OrthoParams,_ScaledScreenParams;
float saturate(float a){return clamp(a,0.,1.);} float lerp(float a,float b,float t){return a+(b-a)*t;}
vec3 lerp(vec3 a,vec3 b,vec3 t){return a+(b-a)*t;} vec3 hpow(float a,vec3 b){return pow(vec3(a),b);}
vec4 Texel(sampler2D a,ivec2 at,int x,int y){return texelFetch(a,at+ivec2(x,y),0);}
float hmax(float a,float b){return max(a,b);} float hmin(float a,float b){return min(a,b);}
"""+"".join(f"""{v} saturate({v} a){{return clamp(a,0.,1.);}} {v} lerp({v} a,{v} b,float t){{return a+(b-a)*t;}}
{v} lerp(float a,{v} b,float t){{return a+(b-a)*t;}} {v} lerp({v} a,float b,float t){{return a+(b-a)*t;}}
float hdot({v} a,{v} b){{return dot(a,b);}} float hdot({v} a,float b){{return dot(a,{v}(b));}}
"""+"".join(f"""{v} h{f}({v} a,{v} b){{return {f}(a,b);}} {v} h{f}({v} a,float b){{return {f}(a,b);}}
{v} h{f}(float a,{v} b){{return {f}(b,a);}}
""" for f in ("max","min")) for v in VECTORS)
GLSL_MAIN = """
void main()
{
    // A zero footprint asks for the two linear swatches used by Grove.shader.
    if (footprint==0.) { frag=vec4(LooseStone(_Urban,step(0.,pos.x)),1.); return; }
    float radius=60.; unity_OrthoParams=vec4(radius,radius,0,0); _ScaledScreenParams=vec4(60./footprint,60./footprint,0,0);
    vec2 xy=centre+pos*reach, uv=saturate((xy-.5*_Vale.xy)/_Vale.z+.5);
    float distant=0., reliefWeight=1.-smoothstep(.04,.31,footprint); vec3 albedo=vec3(0);
    vec2 size=vec2(textureSize(_Heights,0)), hv=(xy+MARGIN+.5)/size, e=vec2(1./size.x,0.), q=vec2(0.,1./size.y);
    vec3 grade=normalize(vec3(texture(_Heights,hv-e).r-texture(_Heights,hv+e).r,2.,
        texture(_Heights,hv-q).r-texture(_Heights,hv+q).r)), n=grade;
    vec4 ground=textureLod(_BaseMap,uv,max(log2(footprint*4096./_Vale.z),1.6*(1.-_Urban)));
    // From straight above no kerb shows its face, and the plate has no shadows.
    vec3 kerb=vec3(0), riser=vec3(0,1,0), above=vec3(0,1,0); float hole=0., dug=0., shelled=0., bank=0., afar=0., spread=0.;
    vec2 middle=xy-.5*_Vale.xy; float past=length(max(abs(middle)-.5*_Vale.xy,vec2(0))), lane=-8., wild=smoothstep(1.,16.,past);
    if (past>0.)
    {
        vec4 land=textureLod(_Beyond,middle/2816.+.5,0.);
        lane=16.*land.a-8.;
        ground=lerp(ground,vec4(pow(land.rgb,vec3(2.2)),saturate(lane+.5)),wild);
    }
    BODY
    n=ReliefNormal(normalize(grade+vec3(soil.r,0,soil.g)*lerp(1.,1.9,smoothstep(.02,.2,footprint))),xy,relief,reliefWeight);
    albedo*=LandTint(texture(_Heights,hv).r,_Urban);
    // Blender lights the slopes. Only the grain of the ground is shaded here.
    vec3 sun=normalize(vec3(-.4494,.8660,.2192));
    float shade=(.35+.9*saturate(dot(n,sun)))/(.35+.9*saturate(dot(grade,sun)));
    frag=vec4(pow(saturate(albedo*shade),vec3(1./2.2)),1);
    lanes=vec4(saturate(.5+street.x/pixel),street.x+abs(street.y)>MAINROAD ? 1. : 0.,0,1);
}"""


def glsl(source):
    """The part of HLSL that AmberGround.shader uses. GLSL keeps the types strict, so numbers and mixed calls change."""
    vector=r"\b(?:half|float)([234])\b"
    source=source.replace("static const ","const ")
    # The kerb reads whole texels, whose numbers have to stay whole.
    source=re.sub(r"LOAD_TEXTURE2D\((\w+),\s*(\w+)\+int2\((\d),i\)\)",r"Texel(\1,\2,_\3_,i)",source)
    source=source.replace("GetWorldSpaceNormalizeViewDir(i.world),_MainLightPosition.xyz","above,above").replace("i.dirtFog.x","dug")
    for pattern,text in ((r"\bmix\b","mixx"),(r"\[(?:unroll|loop)\] ",""),(r"\bfloat4x4\b","mat4"),(r"\bint2\(low\)-1","ivec2(low)-ivec2(_1_)"),(r"\bint2\b","ivec2"),(r"(?<![\w])(\d*\.?\d+)h\b",r"\1"),(vector,r"vec\1"),(r"\bhalf\b","float"),
                         (r"TEXTURE2D\((\w+)\)",r"sampler2D \1"),
                         (r"SAMPLE_TEXTURE2D_ARRAY_LOD\((\w+),\s*\w+,([^,]+),([^,]+),",r"textureLod(\1,vec3(\2,\3),"),
                         (r"SAMPLE_TEXTURE2D_LOD\((\w+),\s*\w+,",r"textureLod(\1,"),(r"SAMPLE_TEXTURE2D_BIAS\((\w+),\s*\w+,",r"texture(\1,"),
                         (r", float coarser=0\)",", float coarser)"),
                         (r"SAMPLE_TEXTURE2D_GRAD\((\w+),\s*\w+,",r"textureGrad(\1,"),
                         (r"SAMPLE_TEXTURE2D\((\w+),\s*\w+,",r"texture(\1,"),(r"\b(dot|max|min)\(",r"h\1("),
                         (r"UNITY_BRANCH ",""),(r"frac\(","fract("),(r"dd([xy])\(",lambda m:f"dFd{m[1]}("),
                         (r"atan2\(","bearing_of("),(r"rsqrt\(","inversesqrt("),
                         (r"hmax\(1,length\((bearing\.\w\w)\)\)\.xx",r"vec2(max(1.,length(\1)))"),
                         (r"vec4 step\b","vec4 stride"),(r"\bstep\.(xy|zw)",r"stride.\1"),(r"\(xy,step,turn\)","(xy,stride,turn)"),
                         (r"return pow\(hmax\(\.05,1\+value\),","return hpow(max(.05,1+value),"),
                         (r"(?<![\w.\[])(?<!e-)(\d+)(?![\w.\]])",r"\1."),
                         (r"for \(int (\w)=(\d+)\.;\1<(\d+)\.;",r"for (int \1=\2;\1<\3;")):
        source=re.sub(pattern,text,source)
    source=re.sub(r"\b(vec[234]) [^;{]*;",lambda m:re.sub(r"\b(\w+)=(\d*\.\d*)(?=[,;])",rf"\1={m[1]}(\2)",m[0]),source)
    source=source.replace("return 0.;","return vec3(0);").replace("albedo=0.;","albedo=vec3(0);")
    return re.sub(r"\b_(\d)_",r"\1",source)


class Ground:
    def __init__(self,name):
        import moderngl
        from PIL import Image
        Image.MAX_IMAGE_PIXELS=None
        city=name=="Foundry"
        shader=(FIELD/"AmberGround.shader").read_text()
        library=shader[shader.index("            half4 Scan("):shader.index("            Varyings Vert(")]
        library=library.replace(block(library,"half CrownShade("),"")
        scan=block(library,"half4 Scan(")
        library=library.replace(scan,scan+"\nhalf4 Scan(TEXTURE2D(tile), float2 uv, half mix) { return Scan(tile,uv,mix,0); }")
        sky=(FIELD/"ReflectedSky.hlsl").read_text()
        library=re.search("const half LooseSlopes=.*",sky)[0]+"\n"+"\n".join(block(sky,key+"(") for key in ("half Slow","float2 Gradient","half3 Tone","half3 Sandstone","half3 LooseStone","half3 LandTint"))+library
        body=shader[shader.index("                    float4 street=Street(xy);"):
                    shader.index("                    // The grain breaks up only the close edge.")]
        text=GLSL_HEAD.replace("URBAN","1." if city else "0.")+glsl(library)+GLSL_MAIN.replace("MARGIN",f"{MARGIN}.").replace(
            "BODY",glsl(body)).replace("MAINROAD","2.9" if city else "2.4")
        gl=self.gl=moderngl.create_context(standalone=True,backend="egl",require=430)
        self.program=gl.program("#version 430\nin vec2 p; out vec2 pos; void main(){pos=p; gl_Position=vec4(p,0,1);}",
                                fragment_shader=text)
        self.quad=gl.vertex_array(self.program,gl.buffer(np.array([-1,-1,3,-1,-1,3],"f4").tobytes()),"p")
        smooth=(moderngl.LINEAR_MIPMAP_LINEAR,moderngl.LINEAR)
        sheets=dict(_BaseMap=name+"Ground",_Streets=name+"Streets",_Cover=name+"Cover",_Beyond=name+"Beyond")
        tiles=dict(_Floor="Steppe" if city else "Pan",_Crust="Crust",_Tracks="Tarmac" if city else "Tracks",_Scree="Scree",
                   _Ledges="Ledges")
        if city:
            sheets["_Rails"]="FoundryTracks"
            tiles.update(_Grass="Grass",_Grit="Grit",_Till="Till",_Asphalt="FoundryAsphalt")
        else: sheets["_Market"]="RedSaltMarket"
        self.textures=[]
        for slot,file in (sheets|tiles).items():
            if slot not in self.program: continue
            picture=np.asarray(Image.open(FIELD/f"{file}.png").convert("RGBA"))[::-1]
            if slot=="_BaseMap":
                # The game filters this one in linear light.
                value=np.arange(256)/255
                lookup=linear(value).astype("f2")
                picture=np.dstack([lookup[picture[...,:3]],(picture[...,3:]/255).astype("f2")])
            # The paving follows the slope of this survey, which a software filter rounds away in bytes.
            elif slot=="_Streets": picture=(picture/255).astype("f4")
            texture=gl.texture(picture.shape[1::-1],4,np.ascontiguousarray(picture).tobytes(),
                               dtype={"uint8":"f1","float16":"f2","float32":"f4"}[picture.dtype.name])
            if slot not in ("_Streets","_Rails"):
                texture.build_mipmaps()
                texture.filter=smooth
                texture.anisotropy=4
            texture.repeat_x=texture.repeat_y=slot in tiles
            self.bind(slot,texture)
        land=heights(name)
        texture=gl.texture(land.shape[::-1],1,land.tobytes(),dtype="f4")
        texture.repeat_x=texture.repeat_y=False
        self.bind("_Heights",texture)
        self.stone=np.asarray(self.draw(0,0,(2,1),1,0)[0])[0,:,:3].tolist()

    def bind(self,slot,texture):
        texture.use(len(self.textures))
        self.program[slot]=len(self.textures)
        self.textures.append(texture)

    def draw(self,x,z,size,metre,footprint):
        from PIL import Image
        double=(2*size[0],2*size[1])
        frame=self.gl.framebuffer([self.gl.texture(double,4) for _ in range(2)])
        frame.use()
        self.program["centre"]=x,z
        self.program["reach"]=size[0]*metre/2,size[1]*metre/2
        self.program["footprint"]=footprint
        self.quad.render()
        pictures=[Image.frombytes("RGBA",double,frame.read(components=4,attachment=i)).transpose(Image.FLIP_TOP_BOTTOM).reduce(2)
                  for i in range(2)]
        for texture in frame.color_attachments: texture.release()
        frame.release()
        return pictures


# The scene. Blender runs this file again with one job.

def kind(prop):
    model,look=prop["model"],prop.get("variety")
    if model.startswith(TREES): return "tree"
    if model.startswith(SHRUBS): return "bush"
    if model!="Landmark": return dict(Tuft="tuft",Stone="rock",Cistern="block",SplitRail="wall").get(model,"clutter")
    return dict(CourtWall="wall",YardWall="wall",ClockHall="block",Granary="block",BusShelter="block",KilnStack="block",
                PanelVan="car",Saloon="car").get(look,"clutter")


# White, or half grey for the second sort of thing in a layer.
LAYERS = dict(buildings=dict(house=1,block=.502,ruin=.502),roofheight=dict(house="height",block="height",ruin="height"),
              trees=dict(tree=1,bush=.502),walls=dict(wall=1),rocks=dict(rock=1),clutter=dict(clutter=1,car=.502))


def fraction(value):
    return value-math.floor(value)


def repaint(name,lot,stone):
    """Glazing.shader: each building takes its own roof, brick, plaster and cloth from its place on the map.
    Grove.shader: the desert dries the leaves. The ground supplies the rock and sand colours."""
    if name=="Grove":
        for tile in range(32):
            if tile<3 or 4<=tile<=10 and tile!=7 or tile>=28:
                # Landscape.cs sets the same _Drought.
                yield tile,lambda c: 2.7*(c*.2+np.array([1.02,1.05,.66],"f")*(c@np.array([.3,.55,.15],"f"))[...,None]*.8 if lot else c)
            elif tile==11 or 15<=tile<28: yield tile,1.8
            elif 12<=tile<=14: yield tile,np.array(stone[int(tile==14)])*(2/255)
        return
    if name=="Village":
        brick,roof,deck=lot
        slate=[(.48,.57,.74),(.82,.81,.80),(.79,.97,1.17)][roof]
        yield 15,slate
        yield 25,[(.62,.66,.72),(.91,.77,.71),(1.07,1.09,.95)][roof]
        yield 3,[(.62,.76,.84),(.89,1.38,1.49),(1.06,.85,.79)][brick]
        yield 24,[(.76,.85,.83),(.92,.9,.82),(1.08,.96,.82)][brick]
        if deck: yield 8,slate
        return
    share=lot/8+1/16
    grey=lambda c: (c@np.array([.213,.715,.072],"f"))[...,None]
    for tile in (24,7,3): yield tile,np.array([.81,.85,.85])*(1-share)+np.array([1.13,1.04,.93])*share
    year=fraction(13*share)
    coat,shown=((.37,.26,.15),.35) if year<.45 else ((.49,.41,.29),.35) if year<.75 else ((.31,.25,.165),.8)
    yield 8,lambda c: (1+shown*(grey(c)/.185-1))*np.array(coat)
    if share<.45: yield 14,lambda c: grey(c)*np.array([.52,1.29,1.98])
    if share<.32 or share>.95: yield 18,lambda c: grey(c)*np.array([2.06,1.86,1.49])
    elif share<.72: yield 18,lambda c: grey(c)*np.array([.25,.57,.42])


GRID = dict(Village=(6,5),Bazaar=(8,4),Grove=(4,8))


class Scene:
    def __init__(self,name,work,stone,near=None):
        import bpy
        from mathutils import Matrix
        self.bpy,self.Matrix=bpy,Matrix
        self.name,self.work,self.near=name,Path(work),near
        self.salt=name=="RedSalt"
        self.stone=stone
        bpy.ops.wm.read_factory_settings(use_empty=True)
        self.scene=bpy.context.scene
        self.land=np.load(self.work/f"{name}.heights.npy")
        self.models,self.materials,self.kinds={},{},{}

    def add(self,name,data):
        thing=self.bpy.data.objects.new(name,data)
        self.scene.collection.objects.link(thing)
        return thing

    def height(self,x,z):
        x=min(max(x+MARGIN,0),self.land.shape[1]-1.001)
        z=min(max(z+MARGIN,0),self.land.shape[0]-1.001)
        a,b=int(x),int(z)
        f,g=x-a,z-b
        (p,q),(r,s)=self.land[b:b+2,a:a+2]
        return (p*(1-f)+q*f)*(1-g)+(r*(1-f)+s*f)*g

    def paint(self,name,rough,picture,normal=None):
        """A plain surface with one picture on it. Returns its nodes, shader, and the picture's node."""
        m=self.bpy.data.materials.new(name)
        m.use_nodes=True
        nodes=m.node_tree.nodes
        shader=nodes["Principled BSDF"]
        shader.inputs["Roughness"].default_value=rough
        shader.inputs["Specular IOR Level"].default_value=.25
        sheet=nodes.new("ShaderNodeTexImage")
        sheet.image=picture
        sheet.extension="EXTEND" if name.startswith("ground") else "REPEAT"
        m.node_tree.links.new(sheet.outputs[0],shader.inputs["Base Color"])
        if normal and normal.exists():
            relief=nodes.new("ShaderNodeTexImage")
            relief.image=self.bpy.data.images.load(str(normal),check_existing=True)
            relief.image.colorspace_settings.name="Non-Color"
            bump=nodes.new("ShaderNodeNormalMap")
            m.node_tree.links.new(relief.outputs[0],bump.inputs[1])
            m.node_tree.links.new(bump.outputs[0],shader.inputs["Normal"])
        return m,shader,sheet

    def surface(self,x0,z0,columns,rows,step,tiles):
        """The ground as a grid of quads, with one picture to each tile: name, west, south, width, height."""
        bpy=self.bpy
        x,z=np.meshgrid(x0+step*np.arange(columns+1),z0+step*np.arange(rows+1))
        if step==1:
            y=self.land[z0+MARGIN:z0+MARGIN+rows+1,x0+MARGIN:x0+MARGIN+columns+1]
        else: y=np.vectorize(self.height)(x,z)
        points=np.stack([x,z,y],-1).astype("f4").reshape(-1,3)
        corner=(np.arange(rows)[:,None]*(columns+1)+np.arange(columns)).ravel()
        quads=np.stack([corner,corner+1,corner+columns+2,corner+columns+1],-1).astype("i4")
        centre=points[quads].mean(1)
        uv=np.zeros((len(quads),4,2),"f4")
        which=np.zeros(len(quads),"i4")
        mesh=bpy.data.meshes.new("ground")
        for i,(picture,west,south,width,depth) in enumerate(tiles):
            here=(centre[:,0]>west)&(centre[:,0]<west+width)&(centre[:,1]>south)&(centre[:,1]<south+depth)
            which[here]=i
            uv[here]=(points[quads[here]][:,:,:2]-(west,south))/(width,depth)
            mesh.materials.append(self.paint(f"ground{i}",.95,bpy.data.images.load(str(picture)))[0])
        mesh.vertices.add(len(points))
        mesh.vertices.foreach_set("co",points.ravel())
        mesh.loops.add(quads.size)
        mesh.loops.foreach_set("vertex_index",quads.ravel())
        mesh.polygons.add(len(quads))
        mesh.polygons.foreach_set("loop_start",np.arange(0,quads.size,4,dtype="i4"))
        mesh.polygons.foreach_set("loop_total",np.full(len(quads),4,"i4"))
        mesh.polygons.foreach_set("material_index",which)
        mesh.polygons.foreach_set("use_smooth",np.ones(len(quads),bool))
        mesh.uv_layers.new(name="uv").data.foreach_set("uv",uv.ravel())
        mesh.update(calc_edges=True)
        self.ground=self.add("ground",mesh)

    def material(self,sheet,x,z,deck):
        b=fraction(x*.227+z*.319)
        third=lambda v: min(2,int(fraction(v)*3))
        lot=dict(Village=(third(15*b+.15),third(20*b+.35),deck),Bazaar=int(b*8),Grove=self.salt).get(sheet)
        if (sheet,lot) in self.materials: return self.materials[sheet,lot]
        bpy=self.bpy
        picture=bpy.data.images.load(str(MODELS/f"{sheet}.png"),check_existing=True)
        if lot is not None:
            width,height=picture.size
            pixels=np.empty(width*height*4,"f4")
            picture.pixels.foreach_get(pixels)
            pixels=pixels.reshape(height,width,4)
            columns,rows=GRID[sheet]
            for tile,change in repaint(sheet,lot,self.stone):
                y,x=divmod(tile,columns)
                cell=pixels[height-round((y+1)*height/rows):height-round(y*height/rows),
                            round(x*width/columns):round((x+1)*width/columns),:3]
                colour=linear(cell)
                cell[:]=encoded(np.clip(change(colour) if callable(change) else colour*np.array(change,"f"),0,1))
            picture=bpy.data.images.new(f"{sheet}{lot}",width,height)
            picture.pixels.foreach_set(pixels.ravel())
            picture.pack()
        m,shader,image=self.paint(sheet,.85,picture,MODELS/f"{sheet}_Normal.png" if self.near and sheet in GRID else None)
        if sheet=="Grove": self.cut(m,shader,image)
        self.materials[sheet,lot]=m
        return m

    def cut(self,m,shader,image):
        """Leaves are cut out of their sheet, and Grove.shader lets a fifth of the sun past them."""
        nodes,link=m.node_tree.nodes,m.node_tree.links.new
        def sum(operation,a,b,c=0):
            node=nodes.new("ShaderNodeMath")
            node.operation=operation
            for slot,value in zip(node.inputs,(a,b,c)):
                if isinstance(value,(int,float)): slot.default_value=value
                else: link(value,slot)
            return node.outputs[0]
        past=sum("MULTIPLY_ADD",nodes.new("ShaderNodeLightPath").outputs["Is Shadow Ray"],-.21,1)
        link(sum("MULTIPLY",sum("GREATER_THAN",image.outputs[1],.5),past),shader.inputs["Alpha"])

    def model(self,file):
        """Near meshes of one model file by name, each with its sheet."""
        if file in self.models: return self.models[file]
        bpy=self.bpy
        before=set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=str(MODELS/f"{file}.fbx"))
        fresh=set(bpy.data.objects)-before
        found=self.models[file]={}
        for thing in fresh:
            name=re.sub(r"\.0\d+$","",thing.name)
            if thing.type!="MESH" or "LOD" in name: continue
            mesh=thing.data
            mesh.transform(self.Matrix.Rotation(math.pi,4,"Z")@thing.matrix_world)
            sheet=re.sub(r"\.0\d+$","",next((m.name for m in mesh.materials if m),"Village"))
            deck=np.zeros(len(mesh.polygons),"i4")
            if sheet=="Village" and mesh.uv_layers: deck[self.decks(mesh)]=1
            mesh.materials.clear()
            for _ in range(2): mesh.materials.append(None)
            mesh.polygons.foreach_set("material_index",deck)
            found[name]=mesh,sheet
        for thing in fresh: bpy.data.objects.remove(thing)
        return found

    @staticmethod
    def decks(mesh):
        """Flat roofs use the plank tile, which takes the colour of the slates up there."""
        def read(source,key,kind,width):
            values=np.empty(len(source)*width,kind)
            source.foreach_get(key,values)
            return values.reshape(-1,width)
        first=read(mesh.polygons,"loop_start","i4",1)[:,0]
        uv=read(mesh.uv_layers[0].data,"uv","f4",2)[first]
        up,high=read(mesh.polygons,"normal","f4",3)[:,2],read(mesh.polygons,"center","f4",3)[:,2]
        return (up>.95)&(high>5.75)&((uv[:,0]*6).astype(int)==2)&(((1-uv[:,1])*5).astype(int)==1)

    def boxes(self,rows,sheet):
        """Roof boxes from the rules: a tile, a centre, a size and three axes."""
        columns,lines=GRID[sheet]
        points,faces,uv=[],[],[]
        for tile,*row in rows:
            at=np.array(row[:3])
            axes=np.array(row[6:]).reshape(3,3)*np.array(row[3:6])[:,None]/2
            y,x=divmod(int(tile),columns)
            left,right=(x+.068)/columns,(x+.932)/columns
            low,high=1-(y+.932)/lines,1-(y+.068)/lines
            for a in range(3):
                b,c=(a+1)%3,(a+2)%3
                for side in (1,-1):
                    n=len(points)
                    for i,j in ((-1,-1),(1,-1),(1,1),(-1,1)):
                        p=at+side*axes[a]+side*i*axes[b]+j*axes[c]
                        points.append((p[0],p[2],p[1]))
                    faces.append((n+3,n+2,n+1,n))
                    uv+=[(left,high),(right,high),(right,low),(left,low)]
        mesh=self.bpy.data.meshes.new("top")
        mesh.from_pydata(points,[],faces)
        mesh.uv_layers.new(name="uv").data.foreach_set("uv",np.array(uv,"f").ravel())
        for _ in range(2): mesh.materials.append(None)
        return mesh,sheet

    def put(self,part,x,z,y,yaw,kind,size=1):
        if self.near and (abs(x-self.near[0])>90 or abs(z-self.near[1])>90): return
        mesh,sheet=part
        Matrix=self.Matrix
        thing=self.add(kind,mesh)
        thing.matrix_world=Matrix.Translation((x,z,y))@Matrix.Rotation(-math.radians(yaw),4,"Z")@Matrix.Scale(size,4)
        for deck,slot in enumerate(thing.material_slots):
            slot.link="OBJECT"
            slot.material=self.material(sheet,x,z,deck)
        self.kinds.setdefault(kind,[]).append(thing)

    def build(self):
        places=json.loads((self.work/f"{self.name}.world.json").read_bytes())
        self.houses(places)
        enterable={house["model"] for house in places["structures"]}
        for prop in survey(self.name)["props"]:
            model=prop["model"]
            if model in enterable: continue
            x,z=prop["x"],prop["z"]
            file="SaltStores" if self.salt and model=="Stores" else model
            parts=self.model(file)
            if model=="Landmark": look=self.landmark(parts,prop["variety"],x,z)
            else: look=f"{file}_{prop['variety']}" if prop.get("variety") else file
            for name in (look,look+"_Detail") if model=="Stores" else (look,):
                if name in parts: self.put(parts[name],x,z,self.height(x,z),prop["yaw"],kind(prop),prop["size"])

    def houses(self,places):
        for house in places["structures"]:
            model=house["model"]
            file=("Salt" if house["desert"] else "")+model
            parts=self.model(file)
            x,z=house["x"],house["z"]
            style=house["style"]
            look=f"_Style{style}" if style else ""
            roof=look+"_Roof" if f"{file}{look}_Roof" in parts else "_Roof"
            shown=["",look+"_Facade","_Detail","_Upper_Detail","_Yard_Detail"]
            if self.near: shown+=["_Glass","_Upper_Glass","_Rooms0","_Upper_Rooms0"]
            if not house["top"].startswith("terrace"): shown+=[roof,roof+"_Detail"]
            if house["fallen"]: shown=["_Fallen"]
            sort="ruin" if house["fallen"] else "house"
            for name in shown:
                if file+name in parts:
                    self.put(parts[file+name],x,z,house["y"],house["yaw"],"detail" if "Detail" in name else sort)
            if house["top"] and not house["fallen"]:
                sheet=parts[file][1]
                key=house["top"],sheet
                if key not in self.models: self.models[key]=self.boxes(places["tops"][house["top"]],sheet)
                self.put(self.models[key],x,z,house["y"],house["yaw"],sort)

    def landmark(self,parts,variety,x,z):
        """Landscape.cs: each map has its own version, and lettered copies take turns by place."""
        look=("Salt" if self.salt else "City")+variety
        if f"Landmark_{look}" not in parts: look=variety
        copies=[f"Landmark_{look}"]+[f"Landmark_{look}_{c}" for c in "BCDEFG" if f"Landmark_{look}_{c}" in parts]
        return copies[int(len(copies)*fraction(x*.754878+z*.56984))]

    def light(self,direction,shadows=True):
        from mathutils import Vector
        bpy,scene=self.bpy,self.scene
        scene.render.engine="CYCLES"
        scene.cycles.adaptive_threshold=.05
        scene.cycles.use_denoising=True
        scene.cycles.max_bounces=3
        scene.cycles.diffuse_bounces=2
        scene.cycles.transparent_max_bounces=12
        scene.view_settings.view_transform="AgX"
        scene.view_settings.look="AgX - Medium High Contrast"
        scene.view_settings.exposure=-.45
        sky=bpy.data.worlds.new("sky")
        sky.use_nodes=True
        scene.world=sky
        air=sky.node_tree.nodes["Background"].inputs
        air[0].default_value=(.6,.72,.9,1)
        air[1].default_value=.8
        sun=self.add("sun",bpy.data.lights.new("sun","SUN"))
        sun.data.energy=4
        sun.data.color=(1,.95,.86)
        sun.data.angle=.012
        sun.data.use_shadow=shadows
        sun.rotation_euler=Vector(direction).to_track_quat("Z","Y").to_euler()

    def camera(self,at,width,size):
        """An upright lens straight above, that shows the given metres across."""
        camera=self.add("lens",self.bpy.data.cameras.new("lens"))
        camera.data.type="ORTHO"
        camera.data.clip_end=500
        camera.data.ortho_scale=width
        camera.location=at
        self.scene.camera=camera
        render=self.scene.render
        render.resolution_x,render.resolution_y=size
        render.use_persistent_data=True
        render.image_settings.compression=15
        return camera

    def shoot(self,file):
        self.scene.render.filepath=str(self.work/file)
        self.bpy.ops.render.render(write_still=True)


# Room around each tile for the denoiser, cut off again when they are joined.
PAD = 16


def blender_tiles(scene,what):
    """land, ground, or the layers."""
    lens=scene.camera((0,0,200),(TILE[0]+2*PAD)*METRE,(TILE[0]+2*PAD,TILE[1]+2*PAD))
    render=scene.scene.render
    render.image_settings.color_mode="RGB"
    def tiles(name):
        for row,column in TILES:
            lens.location[:2]=middle(row,column)
            scene.shoot(f"{scene.name}.{name}.{row}{column}.png")
    if what!="layers":
        scene.scene.cycles.samples=20 if what=="land" else 8
        return tiles(what)
    scene.ground.hide_render=True
    render.image_settings.color_mode="BW"
    scene.scene.cycles.samples=8
    scene.scene.cycles.use_adaptive_sampling=scene.scene.cycles.use_denoising=False
    scene.scene.cycles.max_bounces=0
    scene.scene.view_settings.view_transform="Raw"
    scene.scene.view_settings.look="None"
    scene.scene.view_settings.exposure=0
    scene.scene.world.node_tree.nodes["Background"].inputs[1].default_value=0
    greys={value:flat(scene.bpy,value) for layer in LAYERS.values() for value in layer.values()}
    for name,values in LAYERS.items():
        for sort,things in scene.kinds.items():
            for thing in things:
                thing.hide_render=sort not in values
                if sort in values:
                    for slot in thing.material_slots: slot.material=greys[values[sort]]
        tiles(name)


def flat(bpy,value):
    """One even grey, or eight steps to the metre above the thing's own ground."""
    m=bpy.data.materials.new(str(value))
    # A grey is only looked at. As a source of light every leaf would be a lamp of its own, too many for the memory.
    m.cycles.emission_sampling="NONE"
    m.use_nodes=True
    nodes,link=m.node_tree.nodes,m.node_tree.links.new
    nodes.clear()
    glow,out=nodes.new("ShaderNodeEmission"),nodes.new("ShaderNodeOutputMaterial")
    link(glow.outputs[0],out.inputs[0])
    if value!="height":
        glow.inputs[1].default_value=value
        return m
    point,thing=nodes.new("ShaderNodeNewGeometry"),nodes.new("ShaderNodeObjectInfo")
    above,split,scale=nodes.new("ShaderNodeVectorMath"),nodes.new("ShaderNodeSeparateXYZ"),nodes.new("ShaderNodeMath")
    above.operation,scale.operation="SUBTRACT","MULTIPLY"
    scale.inputs[1].default_value=8/255
    link(point.outputs["Position"],above.inputs[0])
    link(thing.outputs["Location"],above.inputs[1])
    link(above.outputs[0],split.inputs[0])
    link(split.outputs[2],scale.inputs[0])
    link(scale.outputs[0],glow.inputs[1])
    return m


def blender(job):
    if job["what"]=="view":
        from mathutils import Vector
        x,z,tall,pitch,yaw=job["view"]
        scene=Scene(job["map"],job["work"],job["stone"],near=(x,z))
        size=job["size"]
        side=job["side"]
        scene.surface(x-side/2,z-side/2,side*2,side*2,.5,[(Path(job["work"])/f"{job['file']}.patch.png",x-side/2,z-side/2,side,side)])
        scene.build()
        # The sun of the game, 32 degrees up.
        scene.light((-.7623,.3718,.5299))
        pitch,yaw=math.radians(pitch),math.radians(yaw)
        look=Vector((x,z,scene.height(x,z)+3))
        away=Vector((-math.sin(yaw)*math.cos(pitch),-math.cos(yaw)*math.cos(pitch),math.sin(pitch)))
        lens=scene.camera(look+away*150,tall*size[0]/size[1],size)
        lens.rotation_euler=(-away).to_track_quat("-Z","Y").to_euler()
        scene.scene.cycles.samples=24
        return scene.shoot(f"{job['file']}.png")
    scene=Scene(job["map"],job["work"],job["stone"])
    width,depth=TILE[0]*METRE,TILE[1]*METRE
    scene.surface(-48,-50,1376,1124,1,[
        (scene.work/f"{scene.name}.paint.{row}{column}.png",WEST+column*width,NORTH-(row+1)*depth,width,depth) for row,column in TILES])
    if job["what"]!="ground": scene.build()
    # The game's sun stands lower. At 60 degrees the shadows stay short enough to read the map.
    scene.light((-.4494,.2192,.8660),job["what"]=="land")
    blender_tiles(scene,job["what"])


# Joining and naming.

def finish(name,work):
    from PIL import Image
    from scipy.ndimage import map_coordinates
    Image.MAX_IMAGE_PIXELS=None
    out=work/"out"
    out.mkdir(exist_ok=True)
    def save(picture,label): picture.save(out/f"{name}_{label}.png",compress_level=4)
    def joined(what,mode,pad=PAD):
        sheet=Image.new(mode,PIXELS)
        for row,column in TILES:
            tile=Image.open(work/f"{name}.{what}.{row}{column}.png").convert(mode)
            sheet.paste(tile.crop((pad,pad,pad+TILE[0],pad+TILE[1])),(column*TILE[0],row*TILE[1]))
        return sheet
    for what,label in (("land","1_land"),("ground","2_ground")):
        picture=joined(what,"RGB")
        save(picture,label)
        picture.resize((2048,1664),Image.Resampling.LANCZOS).save(out/f"{name}_{label}_small.jpg",quality=92)
    for what in LAYERS:
        grey=np.array(joined(what,"L"))
        grey[grey<4]=0
        grey[grey>252]=255
        save(Image.fromarray(grey),"layer_"+what)
    road,main=(np.asarray(band,dtype="f")/255 for band in joined("lanes","RGB",0).split()[:2])
    save(Image.fromarray(np.uint8(road*(160+95*(main>.5))+.5)),"layer_roads")
    save(Image.new("L",PIXELS),"layer_water")
    x=WEST+(np.arange(PIXELS[0])+.5)*METRE
    z=NORTH-(np.arange(PIXELS[1])+.5)*METRE
    def sample(field,x,z):
        return map_coordinates(field,np.meshgrid(z,x,indexing="ij"),order=1,mode="nearest",output="f")
    land=sample(np.load(work/f"{name}.heights.npy"),x+MARGIN,z+MARGIN)
    save(Image.fromarray(np.uint16(np.clip(land*1000,0,65535)+.5)),"layer_groundheight16")
    if name=="Foundry":
        # FoundryTracks.png holds the distance to the bed and the place across it, as AmberGround.shader reads them.
        tracks=np.asarray(Image.open(FIELD/"FoundryTracks.png"),dtype="f")[::-1]/255
        n=len(tracks)
        u,v=((x-W/2)/SPAN+.5)*n-.5,((z-H/2)/SPAN+.5)*n-.5
        bed=sample(tracks[...,0],u,v)*8-3
        across=abs(sample(tracks[...,1],u,v)*4-2)
        rail=np.clip(1-(abs(across-.753)-.09)/.12,0,1)*(bed>.45)
        save(Image.fromarray(np.uint8(np.maximum(np.clip((bed+.35)/.7,0,1)*110,rail*255))),"layer_rails")
    (out/f"{name}.txt").write_text(notes(name,json.loads((work/f"{name}.world.json").read_bytes())))


def notes(name,places):
    pixel=lambda x,z: f"{round((x-WEST)/METRE):6d}{round((NORTH-z)/METRE):6d}"
    towns="\n".join(f"  {town:<17}{x:>3g}{z:>6g}   {pixel(x,z)}" for town,x,z in places["towns"])
    bases="\n".join(f"  {army:<14}{x:>6g}{z:>6g}   {pixel(x,z)}" for army,(x,z) in zip(("first army","second army"),places["bases"]))
    others=" and ".join(f"{x:g},{z:g}" for x,z in places["bases"][2:])
    rails="  layer_rails        the old railway: bed 110, rails 255\n" if name=="Foundry" else ""
    return f"""{name}: map plates, {strftime("%-d %B %Y")}, from Art/plates.py

SIZE AND PLACE (every file of this map, same size and position)
{PIXELS[0]} x {PIXELS[1]} pixels, {METRE:.7f} metres per pixel ({1/METRE:.3f} pixels per metre), {SPAN} x {DEPTH} metres.
Straight down, no perspective. North (+z) is up, east (+x) is right.
World metres are the game's x and z.
  top left      x {WEST:<6} z {NORTH}
  bottom right  x {WEST+SPAN:<6} z {NORTH-DEPTH}
The playable area is x 0 to {W}, z 0 to {H}: pixels {round(-WEST/METRE)},{round((NORTH-H)/METRE)} to {round((W-WEST)/METRE)},{round(NORTH/METRE)}.
  pixel x = (x + {-WEST}) / {METRE:.7f}      pixel y = ({NORTH} - z) / {METRE:.7f}

TOWNS (name, world x, z, pixel x, y)
{towns}

BASES (two-player game)
{bases}
  In a game with four armies the other two start at {others}.

FILES
  1_land             the land with buildings, trees and short shadows
  2_ground           the same without buildings, trees, rocks and cast shadows
  layer_roads        main roads 255, side roads and lanes 160
  layer_buildings    houses that can be entered 255; ruins, tanks, granaries, clock halls and shelters 128
  layer_roofheight   height above the building's own ground: grey / 8 = metres (24 = 3 m, 160 = 20 m)
  layer_trees        tree crowns 255; young trees, bushes and hedges 128
  layer_walls        court walls, yard walls and field rails 255
  layer_rocks        loose boulders and rock ledges 255
  layer_clutter      stalls, stacks, lamps 255; parked cars 128
{rails}  layer_groundheight16   16-bit grey: value / 1000 = metres above the map's zero
  layer_water        empty: neither map has a river, a pond or a bridge

WORTH KNOWING
  Rendered in Blender from the game's models and the game's own ground shader. It is not a screenshot, so colours differ slightly from the game.
  The sun comes from the same side as in the game but stands at 60 degrees instead of 32, so shadows stay short.
  Not shown: headquarters, units, anything a player builds or destroys. The field grass that grows close to the camera is left out too.
"""


def run_blender(**job):
    threads=str(max(1,(os.cpu_count() or 4)//2-1))
    return subprocess.Popen([os.environ["BLENDER"],"-t",threads,"-b","--factory-startup","--python-exit-code","1",
                             "--python",__file__,"--",json.dumps(job,default=str)],stdout=subprocess.DEVNULL)


def main():
    work=Path(sys.argv[1]).resolve()
    work.mkdir(parents=True,exist_ok=True)
    world(work)
    if len(sys.argv)>2:
        name,view,file=sys.argv[2:5]
        x,z,tall,pitch,yaw=map(float,view.split(","))
        np.save(work/f"{name}.heights.npy",heights(name))
        # Enough ground for the wide and the slanted side of the picture.
        side=2*round(tall*1.1/min(1,math.sin(math.radians(pitch)))+8)
        n=min(4000,round(side/PATCH))
        ground=Ground(name)
        ground.draw(x,z,(n,n),side/n,PATCH)[0].convert("RGB").save(work/f"{file}.patch.png",compress_level=1)
        job=run_blender(map=name,work=work,what="view",view=(x,z,tall,pitch,yaw),side=side,file=file,size=(1600,1200),stone=ground.stone)
        sys.exit(job.wait())
    stones={}
    for name in MAPS:
        np.save(work/f"{name}.heights.npy",heights(name))
        ground=Ground(name)
        stones[name]=ground.stone
        for row,column in TILES:
            paint,lanes=ground.draw(*middle(row,column),TILE,METRE,METRE/2)
            paint.convert("RGB").save(work/f"{name}.paint.{row}{column}.png",compress_level=1)
            lanes.save(work/f"{name}.lanes.{row}{column}.png",compress_level=1)
    for what in ("land","ground","layers"):
        jobs=[run_blender(map=name,work=work,what=what,stone=stones[name]) for name in MAPS]
        if any([job.wait() for job in jobs]): sys.exit(f"Blender could not render {what}")
    for name in MAPS: finish(name,work)


if __name__=="__main__":
    if "--" in sys.argv: blender(json.loads(sys.argv[-1]))
    else: main()
