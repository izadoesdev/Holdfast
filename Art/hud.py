"""Pack the field chart, Blender portraits, insignia and OFL type into one draw sheet."""
import io
import json
from pathlib import Path

from fontTools.ttLib import TTFont
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import distance_transform_edt

ROOT = Path(__file__).resolve().parents[1]
FIELD = ROOT/"Assets"/"Resources"/"Field"
FONTS = ROOT/".art-tools"/"node_modules"/"@fontsource"
sheet = Image.new("RGBA",(2048,2048),(255,255,255,0))
draw = ImageDraw.Draw(sheet)
metrics = {}
notices = {}
for n,(face,name,weight) in enumerate([("book","barlow-semi-condensed",500),
                                      ("heavy","barlow-semi-condensed",700),
                                      ("numbers","ibm-plex-mono",500)]):
    source = FONTS/name
    notices[name] = (source/"LICENSE").read_text(encoding="utf8")
    font = TTFont(source/"files"/f"{name}-latin-{weight}-normal.woff2")
    font.flavor = None
    raw = io.BytesIO()
    font.save(raw)
    raw.seek(0)
    family = ImageFont.truetype(raw,48)
    metrics[face] = []
    for code in range(32,127):
        i = code-32
        x,y = (i%32)*64,(n*3+i//32)*64
        draw.text((x+5,y+47),chr(code),anchor="ls",font=family,fill="white")
        metrics[face].append(round(family.getlength(chr(code)),3))

# Keep distance to the letter edge, rather than baking a particular screen
# resolution's antialiasing. The rest of the texture remains ordinary RGBA.
glyphs = sheet.crop((0,0,2048,576))
coverage = np.asarray(glyphs.getchannel("A"),dtype="f")/255
inside = coverage>.5
distance = distance_transform_edt(inside)-distance_transform_edt(~inside)
distance += coverage-inside.astype("f")-np.sign(distance)*.5
glyphs.putalpha(Image.fromarray(np.clip(127.5+distance*(255/12),0,255).astype("uint8")))
sheet.paste(glyphs,(0,0))

draw.rectangle((2,599,17,615),fill="white")
sheet.paste(Image.open(FIELD/"Icons.png"),(0,640))
sheet.paste(Image.open(FIELD/"Chart.png").convert("RGBA"),(1040,640))

# Small, unlabelled line glyphs for command verbs.
def icon(index, strokes):
    x,y = (index%8)*128,640+(index//8)*128
    for stroke in strokes:
        points = [(x+a*5+4,y+b*5+4) for a,b in zip(stroke[::2],stroke[1::2])]
        draw.line(points,"white",10,joint="curve")


icon(26,[(4,4,20,4,20,17,13,17,8,21,8,17,4,17,4,4),(7,8,17,8),(7,12,14,12)])
icon(27,[(2,8,8,4,16,4,22,8),(5,12,10,9,14,9,19,12),(8,16,12,14,16,16),(11,20,13,20)])
icon(28,[(3,5,9,3,15,5,21,3,21,19,15,21,9,19,3,21,3,5),(9,3,9,19),(15,5,15,21)])
icon(29,[(2,8,12,3,22,8,12,13,2,8),(3,12,12,17,21,12),(3,16,12,21,21,16)])
# A house: pitched roof, walls and the open door people walk through.
icon(30,[(2,11,12,3,22,11),(5,9,5,21,19,21,19,9),(10,21,10,15,14,15,14,21)])
icon(31,[(3,6,21,6),(3,12,21,12),(3,18,21,18),(8,3,8,9),(16,9,16,15),(7,15,7,21)])

models = ["Line","Scout","Medic","Engineer","Guard","Warden","Mole","Kite","Kestrel"]
for i,name in enumerate(models+["Bust"+key for key in models[:5]]+["Cut","Depot","Clinic","Hauler","Command"]):
    img = Image.open(FIELD/"Portraits"/(name+".png")).convert("RGBA")
    sheet.paste(img.resize((236,236),Image.Resampling.LANCZOS),(8+i%8*254,1196+i//8*254))

# Dot, circular border and a soft mask for map labels and unobtrusive shadows.
draw.ellipse((1700,650,1828,778),fill="white")
draw.ellipse((1850,650,1978,778),outline="white",width=11)
for j in range(256):
    draw.line((1700,840+j,2020,840+j),fill=(255,255,255,round(255*(1-j/255)**1.67)))

sheet.save(FIELD/"Print.png")
(FIELD/"Widths.json").write_text(json.dumps(metrics,indent=1))
streaming = ROOT/"Assets"/"StreamingAssets"
streaming.mkdir(parents=True,exist_ok=True)
(streaming/"Typeface licenses.txt").write_text("\n\n".join(notices.values()),encoding="utf8")
