"""Pack or verify the field HUD. With no region flags, rebuild the entire sheet."""
import argparse
import csv
import io
import json
import re
from xml.etree import ElementTree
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
FONTS = ROOT/".art-tools"/"node_modules"/"@fontsource"
PRINT = FIELD/"Print.png"
GLYPHS = FIELD/"Glyphs.png"
UNITS = FIELD/"UnitSigns.png"
UNIT_DIR = ROOT/"Art"/"UnitSigns"
SIGNS = ROOT/"Art"/"UnitKinds.svg", ROOT/"Art"/"Signals.svg"
MUSTER = ROOT/"Art"/"Muster.png"
SQUADS = ROOT/"Art"/"Squads.png"
TEAMS = FIELD/"Teams.png"
SCALES = ROOT/"Art"/"TileScales.csv"
SQUAD_ROLES = ("Line","Medic","Guard","AntiArmor","Mortar","Sniper","Drone","Engineer","Scout","Specialist","AirDefense",
               "Apache","BlackHawk","LinePair","GuardSingle")
KIT_TEAMS = {"LinePair":"Line","GuardSingle":"Guard"}
SQUAD_SIZE = (400,240)
# The helicopters stand on the sheet of the teams, under the names of their own models.
AIRCRAFT = dict(Apache=("Apache","Ka52","Gazelle","Z10"),BlackHawk=("BlackHawk","Mi8","Huey","Z8L"))
TEAM_COLUMNS = 10
SQUAD_SHEET = (len(SQUAD_ROLES)*SQUAD_SIZE[0],4*SQUAD_SIZE[1])
PORTRAIT_SIZE = (384,384)
SIZE = (2048,4096)
CREST_X = SIZE[0]-3*64
# In the order of FieldHud.Type: reading and emphasis.
FACES = [("book","ibm-plex-sans",400),("heavy","ibm-plex-sans",600)]
CLEAR = (255,255,255,0)

# Two rows in Role order, one of busts in InfantryIndex order, then CommandPanels.Art(Works).
models = ["Line","Scout","Medic","Engineer","Guard","FreeWarden","Mole","Hauler",
          "Ambulance","Workshop","AntiArmor","Tank","IFV","AFV","Sniper","Specialist"]
infantry = models[:5]+["AntiArmor","Sniper","Specialist"]
# Every soldier of an army wears one of the same twelve heads, whatever his job.
HEADS = 12
FACE_SIZE = (120,120)
MUSTER_SIZE = (2048,384)
MUSTER_TOP = 4288
CARD_FOOT = 3756
PORTRAITS = models+["Bust"+key for key in infantry]+[
    "Cut","Command","Clinic","Frame","Barracks","MotorPool","Watchtower","Bunker",
    "MGNest","Sandbags","Wire","TankTraps","Depot","Relay","Bunkhouse","Stores",
    # Later roles go on the end, so no earlier slot moves.
    "Mortar","BustMortar","Drone","BustDrone"]
BATTERIES = ("Badger","RivalSokol","FreeBranik","RivalKatyusha","Himars","RivalTOS1A","FreeSPG9","ChinaAFT10")
FIELD_CARDS = ("Roadblock","Lookout","Net","Mines","TankMines")
WALL_CARDS = ("Sandbags","Wire","TankTraps","Barrier",*FIELD_CARDS)
def national(prefix,name):
    """The name of an army's own version of a card. The first army's have no prefix."""
    plain = name.removeprefix("Bust")
    return ("Bust" if plain!=name else "")+prefix+plain.removeprefix("Rival")


# Each army shows its own men on both of their cards. The mortar man is a
# rifleman in the field, so bake.py draws him with the tube on his back.
SOLDIERS = ("Line","Guard","Medic","AntiArmor","Drone","Sniper","Mortar")
# Special teams have a recruitment bust, but no full-length card.
TEAM = "Specialist"
BUSTS = (TEAM,"AirDefense")
NATIONAL_PORTRAITS = ("RivalTank","ChinaTank","FreeTank","RivalIFV","ChinaIFV","FreeIFV",
                      "RivalAFV","ChinaAFV","RivalHauler","ChinaHauler",
                      "RivalAmbulance","ChinaAmbulance","FreeAmbulance","ChinaBadger","ChinaSokol",
                      "RivalMole","ChinaMole",
                      *(national(prefix,bust+role) for prefix in ("Rival","Free","China")
                        for role in SOLDIERS for bust in ("","Bust")),
                      *(national(prefix,"Bust"+role) for prefix in ("","Rival","Free","China")
                        for role in BUSTS))
FREE_EDITOR = {"Free"+name for name in ("Branik","SPG9","Warden","Mole","Hauler","FieldBus",
                "Command","Clinic","Barracks","Watchtower","Depot","Relay","Bunkhouse")}
FREE_EDITOR.update(name for name in NATIONAL_PORTRAITS if name.removeprefix("Bust").startswith("Free"))
# Keep the editable render lists above intact. Only the live cells go into Print.
CARDS = {name:i for i,name in enumerate(PORTRAITS) if name!=TEAM and name.removeprefix("Bust") not in
         {"Scout","Engineer","Workshop","Barracks","MotorPool","Watchtower"}}
FREE_PORTRAITS = {}
for name,i in CARDS.items():
    if (free:=national("Free",name)) in FREE_EDITOR:
        FREE_PORTRAITS[free] = i
FREE_PORTRAITS["FreeFieldBus"] = PORTRAITS.index("MotorPool")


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


def require_cutout(image, name):
    low,high = image.getchannel("A").getextrema()
    if low or not high:
        raise SystemExit(f"{name}: expected a visible portrait on a transparent background")


def cutout(path, size=PORTRAIT_SIZE):
    image = load(path,size)
    require_cutout(image,path.name)
    return image


# Between the lettering and the cards, left of the flags.
SIGN_CELL,SIGN_COLUMNS,SIGN_TOP,SIGN_FOOT = 64,26,640,1152


def signs():
    """Every sign of the interface in the same square, so that a row of them has one height, one middle and one foot."""
    import resvg_py
    masks,faults = {},[]
    for source in SIGNS:
        for item in ElementTree.parse(source).getroot():
            name = item.attrib["id"]
            if name in masks:
                continue  # A unit and an order that mean the same thing share the unit's drawing.
            if item.attrib["viewBox"]!="0 0 128 128":
                raise SystemExit(f"{source.name}: oddly sized sign {name}")
            for key in ("x","y","width","height"):
                item.attrib.pop(key,None)
            item.attrib.update(width="128",height="128")
            data = resvg_py.svg_to_bytes(svg_string=ElementTree.tostring(item,encoding="unicode"),zoom=2,background="#000000")
            with Image.open(io.BytesIO(data)) as drawn:
                masks[name] = drawn.convert("L")
            if fault := sign_fault(masks[name]):
                faults.append(f"{name}: {fault}")
    if faults:
        raise SystemExit("Signs out of measure, in sixteenths of their cell\n"+"\n".join(faults))
    regions,boxes = [],[]
    for i,(name,mask) in enumerate(masks.items()):
        x,y = i%SIGN_COLUMNS*SIGN_CELL,SIGN_TOP+i//SIGN_COLUMNS*SIGN_CELL
        if y+SIGN_CELL>SIGN_FOOT:
            raise SystemExit(f"No room on the sheet for the sign {name}")
        art = Image.new("RGBA",(SIGN_CELL,SIGN_CELL),"white")
        art.putalpha(mask.resize(art.size,Image.Resampling.LANCZOS))
        regions.append((f"sign {name}",(x,y),art))
        boxes.append(dict(x=x,y=y,z=SIGN_CELL,w=SIGN_CELL))
    return regions,dict(signs=list(masks),signBoxes=boxes)


def sign_fault(mask):
    """In sixteenths: the longer side 14, the shorter at least 10, the foot at 15, and between 25 and 45 % filled."""
    unit = mask.width/16
    bounds = mask.point(lambda value: 255 if value>=128 else 0).getbbox()
    if not bounds:
        return "empty"
    left,top,right,bottom = (edge/unit for edge in bounds)
    wide,tall = right-left,bottom-top
    filled = sum(value*count for value,count in enumerate(mask.histogram()))/255/mask.width**2
    # Either edge of a drawing may miss the grid by half a unit.
    if abs(max(wide,tall)-14)<=1 and min(wide,tall)>=9 and abs(bottom-15)<=.5 and .25<=filled<=.45:
        return None
    return f"{wide:.1f} by {tall:.1f}, foot at {bottom:.1f}, {filled:.0%} filled"


def unit_signs():
    cell,margin,columns = 64,2,32
    side = cell-2*margin
    sources,portraits = {},{}
    # Drawn large as well: the weapon strip, aircraft, which have no photographic card, and the three vehicles that
    # stand for each army while a battle is set up.
    detailed = {"Apache","BlackHawk","Ka52","Mi8","Z10","Z8L","Gazelle","Huey",
                "Tank","IFV","Himars","RivalTank","RivalIFV","RivalKatyusha",
                "FreeTank","FreeIFV","FreeWarden","ChinaTank","ChinaIFV","ChinaSokol"}
    weapons = ("Line","Guard","GuardHeavy","GuardLight","Sniper","AntiArmor","Specialist","SpecialistHeavy",
               "MortarTube","AirDefense","AntiArmorLight","Missile","TankRound","AutocannonRound","SmokeGrenade","Charge")
    with (UNIT_DIR/"index.csv").open(newline="",encoding="utf8") as file:
        rows = csv.reader(file)
        if next(rows,None)!=["name","small","large"]:
            raise SystemExit("UnitSigns/index.csv: expected name,small,large")
        for row in rows:
            if len(row)!=3 or not all(row) or row[0] in sources or any(Path(stem).name!=stem for stem in row):
                raise SystemExit(f"UnitSigns/index.csv: invalid or duplicate sign on line {rows.line_num}")
            name,small,large = row
            # A whole vehicle on the field wears the sign of its job.
            if name in detailed or "_" in name or name.endswith(weapons):
                sources[name] = small
                portraits[name+"_Portrait"] = large
    if missing := detailed-sources.keys():
        raise SystemExit(f"Missing profiles: {sorted(missing)}")

    # The model bake aligns each family in a square. Keep all of that space,
    # and share cells even if two distinct originals become identical at HUD size.
    masks,boxes = {},{}
    for key in dict.fromkeys(sources.values()):
        image = cutout(UNIT_DIR/"small"/(key+".png"),(112,112))
        mask = image.getchannel("A").resize((side,side),Image.Resampling.LANCZOS)
        if not mask.getbbox():
            raise SystemExit(f"Empty unit sign: {key}")
        slot = len(masks)
        box = dict(x=slot%columns*cell+margin,y=slot//columns*cell+margin,z=side,w=side)
        boxes[key] = masks.setdefault(mask.tobytes(),box)
    height = (len(masks)+columns-1)//columns*cell
    width = columns*cell
    photo = 256
    per_row = width//photo
    large = list(dict.fromkeys(portraits.values()))
    total = height+photo*((len(large)+per_row-1)//per_row)
    if total>4096 or photo-2*margin<196:
        raise SystemExit("Weapon portraits must fit the unscaled game texture at twice the strip width")
    sheet = Image.new("L",(width,total))
    for pixels,box in masks.items():
        sheet.paste(Image.frombytes("L",(side,side),pixels),(box["x"],box["y"]))
    rects = [boxes[key] for key in sources.values()]
    photos,feet = {},{}
    size = photo-2*margin
    for i,key in enumerate(large):
        image = cutout(UNIT_DIR/"large"/(key+".png"),(640,640))
        x,y = i%per_row*photo+margin,height+i//per_row*photo+margin
        mask = image.getchannel("A").resize((size,size),Image.Resampling.LANCZOS)
        sheet.paste(mask,(x,y))
        # How far down its square a shape reaches, so that several can stand on one line.
        feet[key] = round(mask.point(lambda a: a>=128 and 255).getbbox()[3]/size,3)
        photos[key] = dict(x=x,y=y,z=size,w=size)
    rects.extend(photos[key] for key in portraits.values())
    return sheet,dict(units=[*sources,*portraits],unitBoxes=rects,unitFeet=[feet[key] for key in portraits.values()])



def face_box(slot):
    x,y = 4+slot%16*128,4+slot//16*128
    return x,y,x+FACE_SIZE[0],y+FACE_SIZE[1]


def muster_faces(sheet=None):
    if sheet is None:
        sheet = load(MUSTER,MUSTER_SIZE)
    # Twelve faces an army, in faction order.
    for i in range(len(marks.FACTIONS)*HEADS):
        head = sheet.crop(box:=face_box(i))
        name = f"face {i%HEADS} of army {i//HEADS}"
        require_cutout(head,name)
        yield name,(box[0],MUSTER_TOP+box[1]),head


# The posing men are the brightest thing on their tile, and the light bends over before it burns out.
MEN_LIGHT = 1.8


def lit(cell):
    *colour,alpha = cell.split()
    return Image.merge("RGBA",[band.point(lambda v: round(255*(1-(1-v/255)**MEN_LIGHT))) for band in colour]+[alpha])


def teams(sheet=None):
    """The posing team of every infantry card and each army's helicopters, on a sheet of their own."""
    if sheet is None:
        sheet = load(SQUADS,SQUAD_SHEET)
    w,h = SQUAD_SIZE
    armies = SQUAD_SHEET[1]//h
    rows = -(-armies*len(SQUAD_ROLES)//TEAM_COLUMNS)
    packed,boxes,spans = Image.new("RGBA",(TEAM_COLUMNS*w,rows*h),CLEAR),[],[]
    for faction in range(armies):
        for column,role in enumerate(SQUAD_ROLES):
            n = faction*len(SQUAD_ROLES)+column
            cell = sheet.crop((column*w,faction*h,(column+1)*w,(faction+1)*h))
            name = f"{role} squad {faction}"
            require_cutout(cell,name)
            packed.paste(cell if role in AIRCRAFT else lit(cell),(n%TEAM_COLUMNS*w,n//TEAM_COLUMNS*h))
            boxes.append(team_box(cell))
            role = KIT_TEAMS.get(role,role)
            own = AIRCRAFT[role][faction] if role in AIRCRAFT else national(marks.FACTIONS[faction].removeprefix("_"),role)
            spans.append(TILES[own][0])
    return packed,dict(teams=SQUAD_ROLES,teamColumns=TEAM_COLUMNS,teamRows=rows,teamBoxes=boxes,teamSpans=spans)


def team_box(cell):
    """Where the people of a cell stand, in shares of it, without the faint edge of their cutout."""
    left,top,right,bottom = cell.getchannel("A").point(lambda a:255*(a>40)).getbbox()
    w,h = cell.size
    return dict(x=left/w,y=top/h,z=(right-left)/w,w=(bottom-top)/h)


def tile_scales():
    """How wide each model stands on a tile and how many of its square's rows are empty, in shares. One scale to a tab."""
    with SCALES.open(newline="",encoding="utf8") as file:
        rows = list(csv.DictReader(file))
    # A rotor is wider than the machine under it: the tallest helicopter fills the tile and the blades run out at its sides.
    tallest = max(float(row["height62"]) for row in rows if row["scaleGroup"]=="Air")
    fill = {"Air": 62/tallest}
    return {row["name"]: (round(float(row["width92"])*fill.get(row["scaleGroup"],1)/92,4),
                          min(int(row["top"]),int(row["sourceHeight"])-int(row["bottom"]))/int(row["sourceHeight"]),
                          int(row["sourceWidth"])/(int(row["right"])-int(row["left"]))) for row in rows}


TILES = tile_scales()
# Cards that never stand on a tile keep the padding they were packed with.
MARGINS = dict(Stores=48,Frame=24)


def card_layout():
    # Keep the logical order used by orders, supply and selection. The packed
    # coordinates are shared by every army that uses the same source.
    base = {**CARDS,"FreeFieldBus":FREE_PORTRAITS["FreeFieldBus"]}
    tail = (*BATTERIES,"Barrier","BustAirDefense","Helipad",*FIELD_CARDS)
    base.update((name,len(PORTRAITS)+i) for i,name in enumerate(tail))
    sizes,slots = {},[]
    for suffix in marks.FACTIONS:
        prefix = suffix.removeprefix("_")
        row = [None]*(len(PORTRAITS)+len(tail))
        variants = {i:name for name,i in FREE_PORTRAITS.items()} if prefix=="Free" else {}
        for name,i in base.items():
            own = national(prefix,name)
            model = own if own in NATIONAL_PORTRAITS else variants.get(i,name)
            if model not in sizes and model!="Helipad":
                # The largest bust is 100 logical pixels in the unit details.
                small = name in (*BATTERIES,*SOLDIERS)
                size = 200 if name.startswith("Bust") else 176 if small else 236
                margin = 0 if name.startswith("Bust") else 4 if small else 6
                # The resampling reaches three pixels past an edge.
                spare = int(TILES[model][1]*size)-3 if model in TILES and margin and name not in SOLDIERS else MARGINS.get(model,MARGINS.get(name,margin))
                sizes[model] = size,size-2*spare
            row[i] = model
        slots.extend(row)
    sizes["Helipad"] = (176,96)
    # Pack rows by height. Busts use less width than the vehicles, so a
    # fixed column per portrait would run into the icon strip.
    cells = dict.fromkeys(sizes)
    x,y,pitch = 4,1168,0
    for model in sorted(sizes,key=lambda name: sizes[name][1],reverse=True):
        size,height = sizes[model]
        if x+size>SIZE[0]-4:
            x,y = 4,y+pitch
        if x==4:
            pitch = height+8
        if y+height>CARD_FOOT-8:
            raise SystemExit(f"{model} leaves the part of the sheet that belongs to the cards")
        cells[model] = (x,y,size,height)
        x += size+8
    missing = set(NATIONAL_PORTRAITS).difference(cells)
    if missing:
        raise SystemExit("Unmapped national portraits: "+", ".join(sorted(missing)))
    indices = {name:i for i,name in enumerate(cells)}
    return cells,[indices.get(name,-1) for name in slots]


CARD_RECTS,CARD_SLOTS = card_layout()
CARD_BOXES = [dict(x=x,y=y,z=w,w=h) for x,y,w,h in CARD_RECTS.values()]
# The whole square of a card, in widths of a tile's picture. Nought: it has no scale and fills the frame.
CARD_SPANS = [round(TILES[name][0]*TILES[name][2],4) if name in TILES and name not in SOLDIERS and not name.startswith("Bust") else 0
              for name in CARD_RECTS]
CARD_LAYOUT = dict(cards=CARD_SLOTS, portraits=CARD_BOXES, spans=CARD_SPANS, musterTop=MUSTER_TOP)


def portraits(names, free=False, folder=PORTRAIT_DIR):
    for name,(x,y,size,height) in CARD_RECTS.items():
        if names and name not in names:
            continue
        if not names and free!=(name in FREE_EDITOR):
            continue
        if name=="Helipad":
            # The model's flat landing mat is already a top view. Trim the swatches and tilt it like the site cards.
            deck = load(FIELD/"Models"/"FinishHelipad.png")
            edge = round(deck.width*.07)
            deck = deck.crop((edge,edge,deck.width-edge,deck.height-edge)).rotate(30,expand=True)
            yield name,(x,y),deck.resize((size,height),Image.Resampling.LANCZOS)
            continue
        image = cutout(folder/(name+".png")).resize((size,size),Image.Resampling.LANCZOS)
        margin = (size-height)//2
        _,top,_,bottom = image.getchannel("A").getbbox()
        if top<margin or bottom>size-margin:
            raise SystemExit(f"{name}: portrait crop would cut into the artwork")
        yield name, (x,y), image.crop((0,margin,size,size-margin))


def holdfast_crest(glyphs):
    # Three tintable silhouettes in the unused end of the third lettering row.
    # The application icon has colours of its own, whatever the panels wear.
    icon = Image.new("RGB",(1024,1024),(8,27,33))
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
    for i,(mask,color) in enumerate([(keep,(255,248,233)),(sun,(255,202,87)),(base,(98,225,205))]):
        icon.paste(color,mask=mask)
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
    if not extra:
        raise SystemExit("Expected ExtraGlyphs in FieldHud.cs")
    chars = "".join(map(chr,range(32,127)))+extra[1]
    if len(set(chars)) != len(chars):
        raise SystemExit("Duplicate glyph")
    glyphs = Image.new("RGBA",(SIZE[0],marks.TOP),CLEAR)
    icon = holdfast_crest(glyphs)
    draw = ImageDraw.Draw(glyphs)
    # Pack at the real advances. Each non-space quad has five pixels of ink margin per side.
    metrics = {"glyphs":[]}
    x = y = 0
    for face,name,weight in FACES:
        fonts = {}
        for subset in ("latin","latin-ext"):
            font = TTFont(folder/name/"files"/f"{name}-{subset}-{weight}-normal.woff2")
            font.flavor = None
            # Clocks and prices must not move as they count, so a face with both gives its even digits.
            names = set(font.getGlyphOrder())
            for table in font["cmap"].tables:
                table.cmap.update({code:glyph+".tf" for code,glyph in table.cmap.items()
                                   if 48<=code<58 and glyph+".tf" in names})
            raw = io.BytesIO()
            font.save(raw)
            raw.seek(0)
            family = ImageFont.truetype(raw,48,layout_engine=ImageFont.Layout.BASIC)
            for code in font.getBestCmap():
                fonts.setdefault(chr(code),family)
        fonts.setdefault("ẞ",None)  # drawn as its small letter where a face has no capital
        missing = set(chars)-{"→"}-fonts.keys()
        if missing:
            raise SystemExit(f"{face} missing {missing}")
        metrics[face] = []
        for char in chars:
            source = "−" if char=="→" else char if fonts[char] else "ß"
            family = fonts[source]
            advance = 34 if char=="→" else family.getlength(source)
            metrics[face].append(advance)
            width = int(advance)+10 if char!=" " else 0
            if x+width > (CREST_X if y==128 else SIZE[0]):
                x,y = 0,y+64
            if y+64>marks.TOP:
                raise SystemExit(f"{face} {char} exceeds the glyph sheet")
            metrics["glyphs"].append(y*SIZE[0]+x)
            if char=="→":
                # Draw the missing arrow at the height of the minus sign.
                stroke = 5 if face == "heavy" else 4
                tip = x+5+advance-3
                mid = y+32
                draw.line((x+7,mid,tip-2,mid),"white",stroke)
                draw.line((tip-10,mid-10,tip,mid,tip-10,mid+10),"white",stroke+1,joint="curve")
            elif width:
                left,top,right,bottom = family.getbbox(source,anchor="ls")
                baseline = max(47,2-top)  # allow tall capitals such as Å
                if left < -5 or right > width-5 or baseline+bottom > 64:
                    raise SystemExit(f"{face} {char} would clip")
                draw.text((x+5,y+baseline),source,anchor="ls",font=family,fill="white")
            x += width
        if len(set(metrics[face][chars.index("0"):chars.index("9")+1])) != 1:
            raise SystemExit(f"{face}: clock digits require equal advances")

    coverage = np.asarray(glyphs.getchannel("A"),dtype="f")/255
    inside = coverage>.5
    distance = distance_transform_edt(inside)-distance_transform_edt(~inside)
    distance += coverage-inside.astype("f")-np.sign(distance)*.5
    field = Image.fromarray(np.clip(127.5+distance*(255/12),0,255).astype("uint8"))
    metrics.update(CARD_LAYOUT)
    return field, metrics, {
        ROOT/"Assets"/"StreamingAssets"/"Typeface licenses.txt":
            b"\n\n".join((folder/name/"LICENSE").read_bytes() for name in dict.fromkeys(name for _,name,_ in FACES)),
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
    parser.add_argument("--free-towns",action="store_true",help="Refresh the Free Towns portraits only")
    parser.add_argument("--squads",action="store_true",help="Refresh recruitment teams for all factions")
    parser.add_argument("--marks",action="store_true")
    parser.add_argument("--signs",action="store_true",help="Measure and repack the signs of the interface with resvg-py")
    parser.add_argument("--units",action="store_true",help="Repack the silhouettes of weapons and aircraft and their lookup")
    parser.add_argument("--portraits",nargs="*",action="extend",metavar="NAME",
                        help="Editor file stems, e.g. --free-towns --portraits FreeHauler FreeFieldBus")
    parser.add_argument("--muster",action="store_true",help="Refresh the soldiers' faces, all armies on one sheet")
    parser.add_argument("--fonts",action="store_true",help="Refresh type, Holdfast crest and app icon")
    parser.add_argument("--font-root",type=Path,default=FONTS,help="Path to @fontsource")
    parser.add_argument("--sheet-only",action="store_true",help="Leave widths, licenses and app icon alone")
    parser.add_argument("--verify",action="store_true",help="Report drift without writing any files")
    args = parser.parse_args(argv)
    # A bake packs its freshly rendered inputs before replacing the previous set.
    folder = rendered or PORTRAIT_DIR
    pending = sheets if sheets is not None else {}

    shared = args.marks or args.signs or args.units or args.fonts or args.squads
    selected = args.portraits is not None or args.muster
    if args.free_towns and shared:
        parser.error("--free-towns cannot edit shared signs, units, marks, squads or fonts")
    if args.portraits:
        unknown = set(args.portraits).difference(FREE_EDITOR if args.free_towns else [*PORTRAITS,*BATTERIES,*NATIONAL_PORTRAITS,*WALL_CARDS,"Helipad"])
        if unknown:
            parser.error("Unknown portraits: " + ", ".join(sorted(unknown)))
    full = not (shared or selected or args.free_towns)
    # A different crop can move cards from *other* armies. A partial bake
    # cannot relocate their pixels, even when it also refreshes the fonts.
    widths = FIELD/"Widths.json"
    layout = {}
    if not full or args.sheet_only:
        layout=json.loads(widths.read_bytes()) if widths.exists() else {}
        if any(layout.get(k)!=value for k,value in CARD_LAYOUT.items()):
            raise SystemExit("Portrait layout changed. Run python3 Art/hud.py with no flags to repack the whole sheet.")
    regions = []
    files = {}
    if full or args.marks:
        regions.extend(marks.cells())
    if full or args.signs:
        drawn,metrics = signs()
        regions.extend(drawn)
        layout.update(metrics)
    for free in (False,True):
        if not full and (free!=args.free_towns or shared and not selected):
            continue
        if not selected or args.portraits is not None:
            regions.extend(portraits(args.portraits,free,folder))
    if full or args.muster:
        regions.extend(muster_faces(pending.get(MUSTER)))
    if full or args.fonts:
        glyphs,metrics,files = lettering(args.font_root)
        layout.update(metrics)
        if args.sheet_only:
            files = {}
        if args.verify:
            verify(glyphs,[],GLYPHS)
        else:
            pending[GLYPHS] = glyphs
    if full or args.units:
        units,metrics = unit_signs()
        layout.update(metrics)
        if args.verify:
            verify(units,[],UNITS)
        else:
            pending[UNITS] = units
    if full or args.squads:
        packed,metrics = teams(pending.get(SQUADS))
        layout.update(metrics)
        if args.verify:
            verify(packed,[],TEAMS)
        else:
            pending[TEAMS] = packed
    sheet = None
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
    if not args.sheet_only:
        files[widths] = json.dumps(layout,indent=1).encode()
    if args.verify:
        for path,data in files.items():
            if not path.exists() or path.read_bytes()!=data:
                raise SystemExit(f"{path.name} out of date")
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
