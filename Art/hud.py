"""Pack or verify the field HUD. With no region flags, rebuild the entire sheet."""
import argparse
import io
import json
import re
from contextlib import contextmanager
from pathlib import Path
from tempfile import TemporaryDirectory

from PIL import Image, ImageChops, ImageDraw

import marks

ROOT = Path(__file__).resolve().parents[1]
FIELD = ROOT/"Assets"/"Resources"/"Field"
# Only the packed sheets belong in the player.
EDITOR = ROOT/"Assets"/"Editor"
PORTRAIT_DIR = EDITOR/"Portraits"
CHART = EDITOR/"Chart.png"
SNOW_CHART = EDITOR/"SnowChart.png"
ICONS = EDITOR/"Icons.png"
FONTS = ROOT/".art-tools"/"node_modules"/"@fontsource"
PRINT = FIELD/"Print.png"
FREE_PRINT = FIELD/"Print_Free.png"
FREE_SIZE = (2768,4096)
MUSTER = ROOT/"Art"/"Muster.png"
FREE_MUSTER = ROOT/"Art"/"FreeMuster.png"
PORTRAIT_SIZE = (384,384)
SIZE = (2048,4096)
CLEAR = (255,255,255,0)

# Two rows in Role order, one of busts in InfantryIndex order, then CommandPanels.Art(Works).
models = ["Line","Scout","Medic","Engineer","Guard","Warden","Mole","Hauler",
          "Ambulance","Workshop","AntiArmor","Tank","IFV","AFV","Sniper","Specialist"]
infantry = models[:5]+["AntiArmor","Sniper","Specialist"]
PORTRAITS = models+["Bust"+key for key in infantry]+[
    "Cut","Command","Clinic","Frame","Barracks","MotorPool","Watchtower","Bunker",
    "MGNest","Sandbags","Wire","TankTraps","Depot","Relay","Bunkhouse","Stores",
    # Later roles go on the end, so no earlier slot moves.
    "Mortar","BustMortar","Drone","BustDrone"]
# Free Towns use the motor pool slot for the Branik bus. Shared works
# keep the ordinary portrait. The last four cells belong to the art collection.
SHARED = {"Cut","Frame","Bunker","MGNest","Sandbags","Wire","TankTraps","Stores"}
FREE_PORTRAITS = [
    name if name in SHARED else "FreeFieldBus" if name=="MotorPool" else
    "BustFree"+name[4:] if name.startswith("Bust") else "Free"+name
    for name in PORTRAITS
] + ["FreeBradley","FreeMarten","FreeBowser","FreeHighland"]
assert len(FREE_PORTRAITS)<=48, "portrait sheet overlaps icons"


def load(path, size=None):
    with Image.open(path) as image:
        if size is not None and image.size != size:
            raise SystemExit(f"{path.name}: expected {size}, got {image.size}")
        return image.convert("RGBA")


@contextmanager
def output(path):
    path.parent.mkdir(parents=True,exist_ok=True)
    with TemporaryDirectory(dir=path.parent, prefix=".") as tmp:
        # Staging ignores hidden filenames, even after an interrupted bake.
        ready = Path(tmp)/("."+path.name)
        yield ready
        ready.replace(path)


def save(image, path):
    try:
        with Image.open(path) as current:
            if (current.mode == image.mode and current.size == image.size and
                    not ImageChops.difference(image,current).getbbox(alpha_only=False)):
                return
    except FileNotFoundError:
        pass
    except OSError as error:
        # Pillow reports corrupt image data without a filesystem error number.
        if error.errno is not None:
            raise
    with output(path) as ready:
        image.save(ready)


def maps():
    yield "Alder Reach", (1040,640), load(CHART,(640,512))
    yield "Frostmill", (1040,2732), load(SNOW_CHART,(560,448))
    # FieldChart.Survey restores the 5:4 aspect at every zoom.
    for name,y in [("DryHollow",2732),("WhiteBasin",2960)]:
        image = load(ROOT/"Art"/(name+".png"))
        yield name, (1612,y), image.resize((430,216),Image.Resampling.LANCZOS)


def portraits(names, cards=PORTRAITS):
    for i,name in enumerate(cards):
        if names and name not in names:
            continue
        image = load(PORTRAIT_DIR/(name+".png"),PORTRAIT_SIZE)
        yield name, (8+i%8*254,1196+i//8*254), image.resize((236,236),Image.Resampling.LANCZOS)


# Small line glyphs for command verbs. The first 26 icons come from Icons.png.
STROKES = {
    26: [(4,4,20,4,20,17,13,17,8,21,8,17,4,17,4,4),(7,8,17,8),(7,12,14,12)],
    27: [(2,8,8,4,16,4,22,8),(5,12,10,9,14,9,19,12),(8,16,12,14,16,16),(11,20,13,20)],
    28: [(3,5,9,3,15,5,21,3,21,19,15,21,9,19,3,21,3,5),(9,3,9,19),(15,5,15,21)],
    29: [(2,8,12,3,22,8,12,13,2,8),(3,12,12,17,21,12),(3,16,12,21,21,16)],
    # A house: pitched roof, walls and the open door people walk through.
    30: [(2,11,12,3,22,11),(5,9,5,21,19,21,19,9),(10,21,10,15,14,15,14,21)],
    31: [(3,6,21,6),(3,12,21,12),(3,18,21,18),(8,3,8,9),(16,9,16,15),(7,15,7,21)],
    32: [(2,20,12,5,22,20,2,20),(9,20,12,14,15,20),(12,5,12,1,17,2,12,3)],            # barracks tent
    33: [(2,21,2,9,12,3,22,9,22,21),(6,21,6,13,18,13,18,21),(6,17,18,17)],            # motor pool
    35: [(7,22,9,9),(17,22,15,9),(6,9,18,9,18,5,6,5,6,9),(5,5,12,1,19,5),(8,16,16,12)],   # watchtower
    36: [(2,19,5,12,12,8,19,12,22,19,2,19),(8,14,16,14)],                               # bunker
    37: [(3,19,5,13,12,10,19,13,21,19),(12,14,21,5),(12,14,9,20),(12,14,15,20)],         # MG nest
    38: [(3,19,21,19),(3,14,21,14),(6,9,18,9),(9,14,9,19),(15,14,15,19),(12,9,12,14)],  # sandbags
    39: [(2,16,5,9,8,16,11,9,14,16,17,9,20,16,22,12),(2,20,22,20)],                     # wire
    40: [(5,19,19,5),(5,5,19,19),(12,2,12,22)],                                          # tank traps
    41: [(2,9,22,9),(2,15,22,15),(6,9,6,15),(12,9,12,15),(18,9,18,15)],                 # trench
    42: [(12,2,21,6,20,15,12,22,4,15,3,6,12,2)],                                         # defence
    43: [(3,7,12,2,21,7,21,17,12,22,3,17,3,7),(3,7,21,7),(3,17,21,17),(8,7,8,17),(16,7,16,17)],
    45: [(3,4,21,4,21,20,3,20,3,4),(7,12,17,12),(12,7,12,17)],
    46: [(15,3,11,5,10,10,2,18,6,22,14,14,19,13,22,8,17,10,14,7,15,3)],
    47: [(2,13,22,13,19,19,5,19,2,13),(5,13,8,7,15,7,18,13),(15,8,23,6),(8,16,16,16)],
    48: [(2,7,14,7,22,13,19,19,5,19,2,13,2,7),(2,13,22,13),(7,7,7,4,13,4,13,7),(6,10,10,10)],
    49: [(2,16,2,9,6,5,14,5,17,10,22,12,22,16,20,16),(10,16,14,16),(11,5,11,10,17,10),
              (4,16,7,13,10,16,7,19,4,16),(14,16,17,13,20,16,17,19,14,16)],

    50: [(12,1,19,12,12,23,5,12,12,1),(12,2,12,22),(2,12,5,12),(19,12,22,12)],
    51: [(2,5,22,5),(6,5,6,19),(18,5,18,19),(2,19,22,19),(2,12,22,12),(12,2,12,22)],
    52: [(6,18,19,2),(17,1,21,4),(13,22,14,10,21,22),(2,22,3,19,10,19,11,22,2,22)],  # mortar

    53: [(5,5,19,19),(5,19,19,5),(9,9,15,9,15,15,9,15,9,9)]+
          [(x-3,y,x,y-3,x+3,y,x,y+3,x-3,y) for x in (5,19) for y in (5,19)],
}


def icons():
    # FieldHud.Icon splits the grid below the portraits at slot 32.
    source = load(ICONS,(1024,512))
    for i in (*range(26), *STROKES):
        top,slot = (640,i) if i < 32 else (2732,i-32)
        x,y = slot%8*128,slot//8*128
        cell = source.crop((x,y,x+128,y+128)) if i < 32 else Image.new("RGBA",(128,128),CLEAR)
        draw = ImageDraw.Draw(cell)
        for stroke in STROKES.get(i,()):
            points = [(a*5+4,b*5+4) for a,b in zip(stroke[::2],stroke[1::2])]
            draw.line(points,"white",10,joint="curve")
        yield f"icon {i}", (x,top+y), cell


def lettering(folder):
    from fontTools.ttLib import TTFont
    import numpy as np
    from PIL import ImageFont
    from scipy.ndimage import distance_transform_edt

    # The runtime and the packer share the slot order, including editor previews.
    hud = (ROOT/"Assets"/"Scripts"/"View"/"FieldHud.cs").read_text(encoding="utf8")
    extra = re.search(r'\bconst\s+string\s+ExtraGlyphs\s*=\s*"([^"]+)"',hud)
    step = re.search(r'\bconst\s+int\s+GlyphStride\s*=\s*(\d+)',hud)
    if not extra or not step:
        raise SystemExit("Expected ExtraGlyphs and GlyphStride constants in FieldHud.cs")
    stride = int(step[1])
    columns = SIZE[0]//stride
    chars = "".join(map(chr,range(32,127)))+extra[1]
    if len(set(chars)) != len(chars) or len(chars) > columns*3:
        raise SystemExit("Duplicate glyph or lettering exceeds three rows per face")
    glyphs = Image.new("RGBA",(SIZE[0],marks.TOP),CLEAR)
    draw = ImageDraw.Draw(glyphs)
    metrics = {}
    notices = {}
    for n,(face,name,weight) in enumerate([("book","ibm-plex-sans",400),
                                          ("heavy","ibm-plex-sans",600),
                                          ("numbers","ibm-plex-mono",500)]):
        source = folder/name
        notices[name] = (source/"LICENSE").read_text(encoding="utf8")
        font = TTFont(source/"files"/f"{name}-latin-{weight}-normal.woff2")
        missing = set(chars)-{"→"}-set(map(chr,font.getBestCmap()))
        if missing:
            raise SystemExit(f"{face} missing {missing}")
        font.flavor = None
        raw = io.BytesIO()
        font.save(raw)
        raw.seek(0)
        family = ImageFont.truetype(raw,48)
        metrics[face] = []
        for i,char in enumerate(chars):
            x,y = (i%columns)*stride,(n*3+i//columns)*64
            if char == "→":
                # Neither Latin subset has an arrow. Match the minus stroke and
                # axis, keeping the mono advance on the numbers face.
                advance = family.getlength("−") if face=="numbers" else 34.0
                stroke = 5 if face == "heavy" else 4
                tip = x+5+advance-3
                mid = y+32
                draw.line((x+7,mid,tip-2,mid),"white",stroke)
                draw.line((tip-10,mid-10,tip,mid,tip-10,mid+10),"white",stroke+1,joint="curve")
            else:
                advance = family.getlength(char)
                draw.text((x+5,y+47),char,anchor="ls",font=family,fill="white")
            if advance+10 > stride:
                raise SystemExit(f"{face} {char} exceeds the glyph stride")
            metrics[face].append(round(advance,3))

    # Keep distance to the letter edge, rather than baking a particular screen
    # resolution's antialiasing. The rest of the texture remains ordinary RGBA.
    coverage = np.asarray(glyphs.getchannel("A"),dtype="f")/255
    inside = coverage>.5
    distance = distance_transform_edt(inside)-distance_transform_edt(~inside)
    distance += coverage-inside.astype("f")-np.sign(distance)*.5
    glyphs.putalpha(Image.fromarray(np.clip(127.5+distance*(255/12),0,255).astype("uint8")))
    return glyphs, {
        FIELD/"Widths.json": json.dumps(metrics,indent=1).encode(),
        ROOT/"Assets"/"StreamingAssets"/"Typeface licenses.txt": "\n\n".join(notices.values()).encode(),
    }


def background():
    sheet = Image.new("RGBA",SIZE,CLEAR)
    draw = ImageDraw.Draw(sheet)
    draw.rectangle((2,599,17,615),fill="white")
    # Dot, circular border and a soft mask for map labels and unobtrusive shadows.
    draw.ellipse((1700,650,1828,778),fill="white")
    draw.ellipse((1850,650,1978,778),outline="white",width=11)
    for j in range(256):
        draw.line((1700,840+j,2020,840+j),fill=(255,255,255,round(255*(1-j/255)**1.67)))
    return sheet


def aid_portraits(files):
    root = ROOT/"Builds"/"FreeTowns"
    families = ("air","cars","civic","crews","industry","municipal","props","rail","reserve","river","rural")
    paths = [p for family in families for p in (root/family).glob("Free*.png") if p.stem!="FreeFieldBus"]
    paths.extend(root/"works"/f"Free{name}.png" for name in ("Barracks","MotorPool","Watchtower"))
    paths.sort(key=lambda p:p.stem)
    if len(paths)!=169 or len({p.stem for p in paths})!=169:
        raise SystemExit("Run bake.py --free-towns before --aid")
    files[FIELD/"AidPortraits.txt"] = "".join(p.stem[4:]+"\n" for p in paths).encode()
    for i,path in enumerate(paths):
        yield path.stem, (2052+i%6*120,596+i//6*120), load(path).resize((112,112),Image.Resampling.LANCZOS)


def verify(sheet, regions, files, path):
    difference = ImageChops.difference(sheet,load(path,sheet.size))
    # Opaque maps can change entirely without a single alpha difference.
    stale = [name for name,(x,y),image in regions
             if difference.crop((x,y,x+image.width,y+image.height)).getbbox(alpha_only=False)]
    if not stale and difference.getbbox(alpha_only=False):
        stale.append("sheet background")
    stale.extend(path.name for path,data in files.items() if not path.exists() or path.read_bytes()!=data)
    if stale:
        raise SystemExit(f"{path.name} out of date: " + ", ".join(stale))


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--free-towns",action="store_true",help="Repack only Free Towns from the current Print.png")
    parser.add_argument("--aid",action="store_true",help="Refresh the aid strip from the Free Towns collection")
    parser.add_argument("--icons",action="store_true")
    parser.add_argument("--marks",action="store_true")
    parser.add_argument("--maps",action="store_true")
    parser.add_argument("--portraits",nargs="*",action="extend",choices=PORTRAITS,metavar="NAME",
                        help="Portrait file stems, or omit names for all portraits")
    parser.add_argument("--muster",action="store_true")
    parser.add_argument("--fonts",action="store_true")
    parser.add_argument("--font-root",type=Path,default=FONTS,help="Path to @fontsource")
    parser.add_argument("--sheet-only",action="store_true",help="Leave widths and licenses alone")
    parser.add_argument("--verify",action="store_true",help="Report drift without writing any files")
    args = parser.parse_args(argv)

    full = not (args.icons or args.marks or args.maps or args.portraits is not None or args.muster or args.fonts)
    if args.free_towns and not full:
        parser.error("--free-towns copies all shared regions from Print.png")
    full = full and not args.free_towns
    sheet = background() if full else load(PRINT,SIZE)
    regions = []
    files = {}
    if full or args.icons:
        regions.extend(icons())
    if full or args.marks:
        regions.extend(marks.cells())
    if full or args.maps:
        regions.extend(maps())
    if full or args.portraits is not None:
        regions.extend(portraits(args.portraits))
    if full or args.muster:
        regions.append(("Muster",(0,3200),load(MUSTER,(2048,896))))
    if full or args.fonts:
        glyphs,files = lettering(args.font_root)
        regions.append(("lettering",(0,0),glyphs))
        if args.sheet_only:
            files = {}

    for name,(x,y),image in regions:
        if x+image.width > sheet.width or y+image.height > sheet.height:
            raise SystemExit(f"{name} exceeds the sheet")
        sheet.paste(image,(x,y))
    # Start with the current shared sheet, retaining the separate aid strip.
    free = Image.new("RGBA",FREE_SIZE) if args.aid else load(FREE_PRINT,FREE_SIZE)
    if full or args.free_towns:
        free.paste(sheet)
        overrides = list(portraits(set(FREE_PORTRAITS)-SHARED,FREE_PORTRAITS))
        overrides.append(("FreeMuster",(0,3200),load(FREE_MUSTER,(2048,896))))
    else:
        overrides = [region for region in regions if region[0] not in PORTRAITS or region[0] in SHARED]
        overrides = [region for region in overrides if region[0]!="Muster"]
        if args.aid:
            free.paste(load(FREE_PRINT,FREE_SIZE).crop((0,0,*SIZE)))
    if args.aid:
        overrides.extend(aid_portraits(files))
    for _,at,image in overrides:
        free.paste(image,at)
    if args.verify:
        if not args.free_towns:
            verify(sheet,regions,files,PRINT)
        return verify(free,overrides,files,FREE_PRINT)

    if not args.free_towns:
        save(sheet,PRINT)
    if overrides:
        save(free,FREE_PRINT)
    for path,data in files.items():
        if not path.is_file() or path.read_bytes()!=data:
            with output(path) as ready:
                ready.write_bytes(data)


if __name__ == "__main__":
    try:
        main()
    except OSError as error:
        raise SystemExit(str(error)) from error
