"""Pack the field chart, Blender portraits, insignia and OFL type into one draw sheet."""
import io
import json
import sys
from pathlib import Path

from fontTools.ttLib import TTFont
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import distance_transform_edt

import marks

ROOT = Path(__file__).resolve().parents[1]
FIELD = ROOT/"Assets"/"Resources"/"Field"
FONTS = ROOT/".art-tools"/"node_modules"/"@fontsource"
# 2048 wide, 4096 tall: glyphs, role pictograms, icons and chart on top, portraits below, extra icons under them.
sheet = Image.new("RGBA",(2048,4096),(255,255,255,0))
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
marks.paint(sheet)
sheet.paste(Image.open(FIELD/"Icons.png"),(0,640))
sheet.paste(Image.open(FIELD/"Chart.png").convert("RGBA"),(1040,640))
sheet.paste(Image.open(FIELD/"SnowChart.png").convert("RGBA"),(1040,2732))
# The chart renderer restores the survey's 5:4 aspect at every zoom.
for filename,y in [("DryHollow",2732),("WhiteBasin",2960)]:
    sheet.paste(Image.open(ROOT/"Art"/(filename+".png")).resize((430,216),Image.Resampling.LANCZOS),(1612,y))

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


# Icons 32 and up live in their own block below the portraits (FieldHud.Icon).
def extra(index, strokes):
    x,y = ((index-32)%8)*128,2732+((index-32)//8)*128
    for stroke in strokes:
        points = [(x+a*5+4,y+b*5+4) for a,b in zip(stroke[::2],stroke[1::2])]
        draw.line(points,"white",10,joint="curve")


extra(32,[(2,20,12,5,22,20,2,20),(9,20,12,14,15,20),(12,5,12,1,17,2,12,3)])            # barracks tent
extra(33,[(2,21,2,9,12,3,22,9,22,21),(6,21,6,13,18,13,18,21),(6,17,18,17)])            # motor pool
extra(35,[(7,22,9,9),(17,22,15,9),(6,9,18,9,18,5,6,5,6,9),(5,5,12,1,19,5),(8,16,16,12)])   # watchtower
extra(36,[(2,19,5,12,12,8,19,12,22,19,2,19),(8,14,16,14)])                               # bunker
extra(37,[(3,19,5,13,12,10,19,13,21,19),(12,14,21,5),(12,14,9,20),(12,14,15,20)])         # MG nest
extra(38,[(3,19,21,19),(3,14,21,14),(6,9,18,9),(9,14,9,19),(15,14,15,19),(12,9,12,14)])  # sandbags
extra(39,[(2,16,5,9,8,16,11,9,14,16,17,9,20,16,22,12),(2,20,22,20)])                     # wire
extra(40,[(5,19,19,5),(5,5,19,19),(12,2,12,22)])                                          # tank traps
extra(41,[(2,9,22,9),(2,15,22,15),(6,9,6,15),(12,9,12,15),(18,9,18,15)])                 # trench
extra(42,[(12,2,21,6,20,15,12,22,4,15,3,6,12,2)])                                         # defence
extra(43,[(3,7,12,2,21,7,21,17,12,22,3,17,3,7),(3,7,21,7),(3,17,21,17),(8,7,8,17),(16,7,16,17)])
extra(45,[(3,4,21,4,21,20,3,20,3,4),(7,12,17,12),(12,7,12,17)])
extra(46,[(15,3,11,5,10,10,2,18,6,22,14,14,19,13,22,8,17,10,14,7,15,3)])
extra(47,[(2,13,22,13,19,19,5,19,2,13),(5,13,8,7,15,7,18,13),(15,8,23,6),(8,16,16,16)])
extra(48,[(2,7,14,7,22,13,19,19,5,19,2,13,2,7),(2,13,22,13),(7,7,7,4,13,4,13,7),(6,10,10,10)])
extra(49,[(2,16,2,9,6,5,14,5,17,10,22,12,22,16,20,16),(10,16,14,16),(11,5,11,10,17,10),
          (4,16,7,13,10,16,7,19,4,16),(14,16,17,13,20,16,17,19,14,16)])

extra(50,[(12,1,19,12,12,23,5,12,12,1),(12,2,12,22),(2,12,5,12),(19,12,22,12)])
extra(51,[(2,5,22,5),(6,5,6,19),(18,5,18,19),(2,19,22,19),(2,12,22,12),(12,2,12,22)])
extra(52,[(6,18,19,2),(17,1,21,4),(13,22,14,10,21,22),(2,22,3,19,10,19,11,22,2,22)])  # mortar

extra(53,[(5,5,19,19),(5,19,19,5),(9,9,15,9,15,15,9,15,9,9)]+
      [(x-3,y,x,y-3,x+3,y,x,y+3,x-3,y) for x in (5,19) for y in (5,19)])

# Two rows in Role order, one in people.LIVERY order, then CommandPanels.Art(Works).
models = ["Line","Scout","Medic","Engineer","Guard","Warden","Mole","Hauler",
          "Ambulance","Workshop","AntiArmor","Tank","IFV","AFV","Sniper","Specialist"]
infantry = models[:5]+["AntiArmor","Sniper","Specialist"]
PORTRAITS = models+["Bust"+key for key in infantry]+[
    "Cut","Command","Clinic","Frame","Barracks","MotorPool","Watchtower","Bunker",
    "MGNest","Sandbags","Wire","TankTraps","Depot","Relay","Bunkhouse","Stores",
    # Later roles go on the end, so no earlier slot moves.
    "Mortar","BustMortar","Drone","BustDrone",
    # Vehicle variants start at slot 44 in Profile.Orders order.
    "Bradley","Marten","Bowser","Highland"]
assert len(PORTRAITS)<=48, "portrait sheet overlaps icons"
# Dot, circular border and a soft mask for map labels and unobtrusive shadows.
draw.ellipse((1700,650,1828,778),fill="white")
draw.ellipse((1850,650,1978,778),outline="white",width=11)
for j in range(256):
    draw.line((1700,840+j,2020,840+j),fill=(255,255,255,round(255*(1-j/255)**1.67)))

# people.LIVERY roles × 12 individual portraits, 4 px of padding around each
# face, 16 to a row: 9 roles fill 7 rows, down to the bottom edge at 4096.
free_only = "--free-towns" in sys.argv
if free_only:
    # Preserve the current maps, icons and shared works on a faction-only bake.
    sheet = Image.open(FIELD/"Print.png").convert("RGBA")
for prefix in (("Free",) if free_only else ("","Free")):
    for i,name in enumerate(PORTRAITS):
        # No standalone motor pool order. The Free Towns use slot 29 for their bus.
        if prefix and name=="MotorPool":
            name="FieldBus"
        card = "Bust"+prefix+name[4:] if name.startswith("Bust") else prefix+name
        source = FIELD/"Portraits"/(card+".png")
        if prefix and name in ("Cut","Frame","Bunker","MGNest","Sandbags","Wire","TankTraps","Stores"):
            continue  # Shared works retain the first sheet's portraits.
        img = Image.open(source).convert("RGBA")
        sheet.paste(img.resize((236,236),Image.Resampling.LANCZOS),(8+i%8*254,1196+i//8*254))
    muster = Image.open(ROOT/"Art"/(prefix+"Muster.png"))
    assert 3200+muster.height <= sheet.height, muster.size
    sheet.paste(muster,(0,3200))
    if prefix:
        # Keep the common chart, type and portrait coordinates unchanged. Leave
        # the top of the extension empty, since Ink treats those rows as type.
        expanded=Image.new("RGBA",(2768,4096))
        expanded.paste(sheet)
        if "--aid" in sys.argv:
            root=ROOT/"Builds"/"FreeTowns"
            paths=[p for family in ("air","cars","civic","crews","industry","municipal",
                    "props","rail","reserve","river","rural") for p in (root/family).glob("Free*.png")
                   if p.stem!="FreeFieldBus"]
            paths.extend(root/"works"/f"Free{name}.png" for name in ("Barracks","MotorPool","Watchtower"))
            paths.sort(key=lambda p:p.stem)
            assert len(paths)==len({p.stem for p in paths})==169, "Run bake.py --free-towns before --aid"
            for i,path in enumerate(paths):
                img=Image.open(path).convert("RGBA")
                expanded.paste(img.resize((112,112),Image.Resampling.LANCZOS),(2052+i%6*120,596+i//6*120))
            (FIELD/"AidPortraits.txt").write_text("".join(p.stem[4:]+"\n" for p in paths))
        else:
            current=Image.open(FIELD/"Print_Free.png")
            assert current.size==expanded.size, "Repack the aid portraits with --aid"
            expanded.paste(current.crop((2048,0,2768,4096)),(2048,0))
        sheet=expanded
    sheet.save(FIELD/("Print_Free.png" if prefix else "Print.png"))
if not free_only and "--sheet-only" not in sys.argv:
    (FIELD/"Widths.json").write_text(json.dumps(metrics,indent=1))
    streaming = ROOT/"Assets"/"StreamingAssets"
    streaming.mkdir(parents=True,exist_ok=True)
    (streaming/"Typeface licenses.txt").write_text("\n\n".join(notices.values()),encoding="utf8")
