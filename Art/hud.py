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
ICONS = EDITOR/"Icons.png"
FONTS = ROOT/".art-tools"/"node_modules"/"@fontsource"
PRINT = FIELD/"Print.png"
GLYPHS = FIELD/"Glyphs.png"
MUSTER = ROOT/"Art"/"Muster.png"
FREE_MUSTER = ROOT/"Art"/"FreeMuster.png"
SQUADS = ROOT/"Art"/"Squads.png"
SQUAD_ROLES = ("Line","Medic","Guard","AntiArmor","Mortar","Sniper","Drone")
SQUAD_SIZE = (160,96)
SQUAD_SHEET = (len(SQUAD_ROLES)*SQUAD_SIZE[0],3*SQUAD_SIZE[1])
FREE_PREVIEWS = ROOT/"Builds"/"FreeTowns"
PORTRAIT_SIZE = (384,384)
SIZE = (2048,4096)
CREST_X = SIZE[0]-3*64
CLEAR = (255,255,255,0)

# Two rows in Role order, one of busts in InfantryIndex order, then CommandPanels.Art(Works).
models = ["Line","Scout","Medic","Engineer","Guard","Warden","Mole","Hauler",
          "Ambulance","Workshop","AntiArmor","Tank","IFV","AFV","Sniper","Specialist"]
infantry = models[:5]+["AntiArmor","Sniper","Specialist"]
# Soldier uses this order even if a model family changes its generation order.
MUSTER_ROLES = infantry+["Mortar"]
FACES_PER_ROLE = 12
FACE_SIZE = (120,120)
MUSTER_SIZE = (2048,896)
MUSTER_TOP = 3520
ICON_TOP = 2988
PORTRAITS = models+["Bust"+key for key in infantry]+[
    "Cut","Command","Clinic","Frame","Barracks","MotorPool","Watchtower","Bunker",
    "MGNest","Sandbags","Wire","TankTraps","Depot","Relay","Bunkhouse","Stores",
    # Later roles go on the end, so no earlier slot moves.
    "Mortar","BustMortar","Drone","BustDrone"]
BATTERIES = ("Badger","Sokol","Branik","Katyusha")
FREE_INFANTRY = ("Line","Scout","Medic","Engineer","Guard","AntiArmor","Drone")
FREE_EDITOR = {"Free"+name for name in (*FREE_INFANTRY,"Warden","Mole","Hauler","FieldBus",
                "Command","Clinic","Barracks","Watchtower","Depot","Relay","Bunkhouse")}
FREE_EDITOR.update("BustFree"+name for name in FREE_INFANTRY)
# Keep the editable render lists above intact. Only the live cells go into Print.
CARDS = {name:i for i,name in enumerate(PORTRAITS) if name.removeprefix("Bust") not in
         {"Scout","Engineer","Workshop","Specialist","Barracks","MotorPool","Watchtower"}}
FREE_PORTRAITS = {}
for name,i in CARDS.items():
    free = "BustFree"+name[4:] if name.startswith("Bust") else "Free"+name
    if free in FREE_EDITOR:
        FREE_PORTRAITS[free] = i
FREE_PORTRAITS["FreeFieldBus"] = PORTRAITS.index("MotorPool")
# Drone crews and Free Towns marksmen use the original scout faces.
ROWS = {name:i for i,name in enumerate(MUSTER_ROLES) if name in CARDS or name=="Scout"}


def free_slots(shared, overrides, count):
    # Each Free Towns replacement occupies a hole or the next vacant cell.
    slots = list(range(max(shared)+1))
    available = iter(i for i in range(count) if i not in shared)
    for i in overrides:
        if (cell:=next(available,None)) is None:
            raise SystemExit("Free Towns artwork exceeds the shared atlas")
        slots[i] = cell
    return slots


BUS = FREE_PORTRAITS["FreeFieldBus"]
FREE_CARDS = free_slots({*CARDS.values(),BUS},
                        (i for i in FREE_PORTRAITS.values() if i!=BUS), 7*8-3)
FREE_HEADS = free_slots(set(ROWS.values()),
                        (i for name,i in ROWS.items() if name in FREE_INFANTRY), 12)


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
    chart = load(ROOT/"Art"/"RedSalt.png",(1280,1024))
    yield "RedSalt", (1040,640), chart.resize((640,512),Image.Resampling.LANCZOS)


def require_cutout(image, name):
    low,high = image.getchannel("A").getextrema()
    if low or not high:
        raise SystemExit(f"{name}: expected a visible portrait on a transparent background")


def cutout(path, size=PORTRAIT_SIZE):
    image = load(path,size)
    require_cutout(image,path.name)
    return image


def face_box(slot):
    x,y = 4+slot%16*128,4+slot//16*128
    return x,y,x+FACE_SIZE[0],y+FACE_SIZE[1]


def muster_portraits(path, names=(), sheet=None):
    if sheet is None:
        sheet = load(path,MUSTER_SIZE)
    roles = {name.removeprefix("Bust").removeprefix("Free") for name in names} & set(MUSTER_ROLES)
    for role,i in ROWS.items():
        if path==FREE_MUSTER and role not in FREE_INFANTRY:
            continue
        if names and role not in roles:
            continue
        row = FREE_HEADS[i] if path==FREE_MUSTER else i
        for face in range(FACES_PER_ROLE):
            box = face_box(i*FACES_PER_ROLE+face)
            head = sheet.crop(box)
            name = f"{path.stem} {role} {face}"
            require_cutout(head,name)
            x,y,_,_ = face_box(row*FACES_PER_ROLE+face)
            yield name,(x,MUSTER_TOP+y),head


def squads(sheet=None):
    if sheet is None:
        sheet = load(SQUADS,SQUAD_SHEET)
    w,h = SQUAD_SIZE
    # Spare grid beside the lower icons, indexed by Faction and InfantryIndex.
    for faction in range(3):
        for column,role in enumerate(SQUAD_ROLES):
            n = faction*len(MUSTER_ROLES)+MUSTER_ROLES.index("Scout" if role=="Drone" else role)
            cell = sheet.crop((column*w,faction*h,(column+1)*w,(faction+1)*h))
            name = f"{role} squad {faction}"
            require_cutout(cell,name)
            x,y = 1032+n%6*168,ICON_TOP+4+n//6*104
            if y+h>MUSTER_TOP:
                raise SystemExit(f"{name} overlaps the muster faces")
            yield name,(x,y),cell


def portraits(names, cards=CARDS, folder=PORTRAIT_DIR):
    for name,i in cards.items():
        if names and name not in names:
            continue
        if cards is FREE_PORTRAITS:
            i = FREE_CARDS[i]
        image = cutout(folder/(name+".png"))
        yield name, (8+i%8*254,1196+i//8*254), image.resize((236,236),Image.Resampling.LANCZOS)
    # Four 176px portraits share the three vacant cells at the end of row 7.
    if cards is CARDS:
        for i,name in enumerate(BATTERIES):
            if not names or name in names:
                image = cutout(folder/(name+".png"))
                yield name, (1278+i*190,2750), image.resize((176,176),Image.Resampling.LANCZOS)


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
    # Squad orders. Keep small apertures open at 20 px.
    54: [(4,20,4,11,12,11,12,21,4,21,4,20),(6,9,6,7,10,7,10,9),(4,15,12,15),
         (8,5,11,3,16,3,21,1),(14,8,19,7,22,4)],                             # smoke
    55: [(2,10,2,4,8,4),(16,20,22,20,22,14),(6,17,18,7),(5,12,10,8),
         (14,16,19,12)],                                                       # area fire
    56: [(2,12,6,8,10,6,14,6,18,8,22,12,18,16,14,18,10,18,6,16,2,12),
         (10,12,12,10,14,12,12,14,10,12),(4,21,20,3)],                         # stealth
    57: [(12,4,4,12,12,20),(21,4,13,12,21,20)],                               # fall back
    58: [(3,y,6,y) for y in (5,12,19)]+[(9,y,22,y) for y in (5,12,19)],         # orders
}


def icons():
    # FieldHud.Icon splits the grid below the portraits at slot 32.
    source = load(ICONS,(1024,512))
    for i in (*range(26), *STROKES):
        top,slot = (640,i) if i < 32 else (ICON_TOP,i-32)
        x,y = slot%8*128,slot//8*128
        cell = source.crop((x,y,x+128,y+128)) if i < 32 else Image.new("RGBA",(128,128),CLEAR)
        draw = ImageDraw.Draw(cell)
        for stroke in STROKES.get(i,()):
            points = [(a*5+4,b*5+4) for a,b in zip(stroke[::2],stroke[1::2])]
            draw.line(points,"white",10,joint="curve")
        yield f"icon {i}", (x,top+y), cell


def holdfast_crest(glyphs, hud):
    # Three tintable silhouettes in the unused end of the third lettering row.
    colors = {key:tuple(map(int,rgba.split(",")[:3])) for key,rgba in
              re.findall(r"\bColor32\s+(\w+)\s*=\s*new\(([\d,\s]+)\)",hud)}
    icon = Image.new("RGB",(1024,1024),colors["ground"])
    keep,sun,base = (Image.new("L",icon.size) for _ in range(3))
    # Mirrored bastions, joined by the crossbar of the H.
    def pair(mask,points):
        draw = ImageDraw.Draw(mask)
        draw.polygon(points,255)
        draw.polygon([(icon.width-1-x,y) for x,y in points],255)
    pair(keep,[(231,130),(292,130),(292,203),(347,203),(347,130),(408,130),(408,720),(231,632)])
    pair(sun,[(102,331),(187,289),(187,610),(102,568)])
    ImageDraw.Draw(keep).rectangle((408,370,615,511),255)
    ImageDraw.Draw(sun).ellipse((443,175,580,312),255)
    ImageDraw.Draw(base).polygon([(102,620),(512,823),(921,620),(921,714),(512,917),(102,714)],255)
    for i,(mask,color) in enumerate([(keep,"white"),(sun,"amber"),(base,"calm")]):
        icon.paste(colors[color],mask=mask)
        x = CREST_X+64*i
        glyphs.paste("white",(x,128,x+64,192),mask.resize((64,64),Image.Resampling.LANCZOS))
    data = io.BytesIO()
    icon.save(data,format="PNG")
    return data.getvalue()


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
    if len(set(chars)) != len(chars) or (len(chars)-columns*2)*stride > CREST_X:
        raise SystemExit("Duplicate glyph or lettering overlaps Holdfast crest")
    glyphs = Image.new("RGBA",(SIZE[0],marks.TOP),CLEAR)
    icon = holdfast_crest(glyphs,hud)
    draw = ImageDraw.Draw(glyphs)
    metrics = {}
    name = "barlow-semi-condensed"
    source = folder/name
    for n,(face,weight) in enumerate([("book",500),("heavy",800),("numbers",600)]):
        font = TTFont(source/"files"/f"{name}-latin-{weight}-normal.woff2")
        if face=="numbers":
            # Barlow's tabular figures, including on Pillow builds without text shaping.
            digits = {ord(c):font.getBestCmap()[ord(c)]+".tf" for c in "0123456789"}
            for table in font["cmap"].tables:
                if table.isUnicode():
                    table.cmap.update(digits)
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
                # Draw the missing arrow at the height of the minus sign.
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
    if len(set(metrics["numbers"][chars.index("0"):chars.index("9")+1])) != 1:
        raise SystemExit("Clock digits require equal advances")

    coverage = np.asarray(glyphs.getchannel("A"),dtype="f")/255
    inside = coverage>.5
    distance = distance_transform_edt(inside)-distance_transform_edt(~inside)
    distance += coverage-inside.astype("f")-np.sign(distance)*.5
    field = Image.fromarray(np.clip(127.5+distance*(255/12),0,255).astype("uint8"))
    metrics.update(freeCards=FREE_CARDS,freeHeads=FREE_HEADS,iconTop=ICON_TOP,musterTop=MUSTER_TOP)
    return field, {
        FIELD/"Widths.json": json.dumps(metrics,indent=1).encode(),
        ROOT/"Assets"/"StreamingAssets"/"Typeface licenses.txt": (source/"LICENSE").read_bytes(),
        EDITOR/"Holdfast.png": icon,
    }


def background():
    sheet = Image.new("RGBA",SIZE,CLEAR)
    draw = ImageDraw.Draw(sheet)
    draw.rectangle((2,599-marks.TOP,17,615-marks.TOP),fill="white")
    # Dot and circular border.
    draw.ellipse((1700,650-marks.TOP,1828,778-marks.TOP),fill="white")
    draw.ellipse((1850,650-marks.TOP,1978,778-marks.TOP),outline="white",width=11)
    return sheet


def verify(sheet, regions, path):
    with Image.open(path) as current:
        if current.mode!=sheet.mode or current.size!=sheet.size:
            raise SystemExit(f"{path.name}: expected {sheet.mode} {sheet.size}")
        difference = ImageChops.difference(sheet,current)
    if difference.getbbox(alpha_only=False):
        stale = [name for name,(x,y),image in regions
                 if difference.crop((x,y-marks.TOP,x+image.width,y-marks.TOP+image.height)).getbbox(alpha_only=False)]
        raise SystemExit(f"{path.name} out of date: " + (", ".join(stale) or "background"))


def main(argv=None, *, rendered=None, sheets=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--free-towns",action="store_true",help="Refresh Free Towns only, optionally selecting portraits or muster")
    parser.add_argument("--icons",action="store_true")
    parser.add_argument("--squads",action="store_true",help="Refresh recruitment teams for all factions")
    parser.add_argument("--marks",action="store_true")
    parser.add_argument("--maps",action="store_true")
    parser.add_argument("--portraits",nargs="*",action="extend",metavar="NAME",
                        help="Editor file stems, e.g. --free-towns --portraits FreeHauler FreeFieldBus")
    parser.add_argument("--muster",action="store_true")
    parser.add_argument("--fonts",action="store_true",help="Refresh type, Holdfast crest and app icon")
    parser.add_argument("--font-root",type=Path,default=FONTS,help="Path to @fontsource")
    parser.add_argument("--sheet-only",action="store_true",help="Leave widths, licenses and app icon alone")
    parser.add_argument("--verify",action="store_true",help="Report drift without writing any files")
    args = parser.parse_args(argv)
    # A bake packs its freshly rendered inputs before replacing the previous set.
    folder = rendered or PORTRAIT_DIR
    pending = sheets if sheets is not None else {}

    shared = args.icons or args.marks or args.maps or args.fonts or args.squads
    selected = args.portraits is not None or args.muster
    if args.free_towns and shared:
        parser.error("--free-towns cannot edit shared maps, marks, icons, squads or fonts")
    if args.portraits:
        # Keep source names until the face rows have been selected, including Scout.
        unknown = set(args.portraits).difference(FREE_EDITOR if args.free_towns else [*PORTRAITS,*BATTERIES])
        if unknown:
            parser.error("Unknown portraits: " + ", ".join(sorted(unknown)))
    full = not (shared or selected or args.free_towns)
    regions = []
    files = {}
    if full or args.icons:
        regions.extend(icons())
    if full or args.squads:
        regions.extend(squads(pending.get(SQUADS)))
    if full or args.marks:
        regions.extend(marks.cells())
    if full or args.maps:
        regions.extend(maps())
    for free,cards,source in ((False,CARDS,MUSTER),(True,FREE_PORTRAITS,FREE_MUSTER)):
        if not full and (free!=args.free_towns or shared and not selected):
            continue
        if not selected or args.portraits is not None:
            regions.extend(portraits(args.portraits,cards,folder))
        if not selected or args.muster:
            regions.extend(muster_portraits(source,args.portraits or (),pending.get(source)))
    if full or args.fonts:
        glyphs,files = lettering(args.font_root)
        if args.sheet_only:
            files = {}
        if args.verify:
            verify(glyphs,[],GLYPHS)
            for path,data in files.items():
                if not path.exists() or path.read_bytes()!=data:
                    raise SystemExit(f"{path.name} out of date")
        else:
            pending[GLYPHS] = glyphs
    if regions:
        sheet = background() if full else pending.get(PRINT)
        if sheet is None:
            sheet = load(PRINT,SIZE)
        # The shader addresses the mask above the color atlas in one pixel grid.
        for name,(x,y),image in regions:
            y -= marks.TOP
            if min(x,y)<0 or x+image.width>sheet.width or y+image.height>sheet.height:
                raise SystemExit(f"{name} exceeds the sheet")
            sheet.paste(image,(x,y))
        if args.verify:
            verify(sheet,regions,PRINT)
        else:
            pending[PRINT] = sheet
    if args.verify:
        return
    if sheets is None:
        for path,image in pending.items():
            save(image,path)
    for path,data in files.items():
        if not path.is_file() or path.read_bytes()!=data:
            with output(path) as ready:
                ready.write_bytes(data)


if __name__ == "__main__":
    try:
        main()
    except OSError as error:
        raise SystemExit(str(error)) from error
