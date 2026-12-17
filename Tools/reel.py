"""Review native captures. Use --match Footage/Holdout.tsv for a full match and stereo mix."""
import argparse
from collections import deque
import csv
from functools import cache
from itertools import groupby
import io
from pathlib import Path
import re
import subprocess
from tempfile import TemporaryDirectory

from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
FONTS = ROOT / ".art-tools/node_modules/@fontsource"
PAPER, INK, ACCENT = "#f4efe3", "#172226", "#8ecdda"
# The featured moment for each vehicle, in sheet order.
ACTIONS = {
    "Warden": "Turn", "Tank": "Flash", "IFV": "Transfer", "AFV": "Flash",
    "Mole": "Sweep", "Hauler": "Empty", "Ambulance": "Impact", "Workshop": "Impact",
}
# Commander.Approach as shown in the replay chapter list.
APPROACHES = {
    "Stop": "Advance to waypoint", "Advance": "Direct advance", "Flank": "Flanking move",
    "Feint": "Diversion", "Probe": "Probe", "Contest": "Fight en route",
    "Wait": "Wait for reinforcements",
}


def models(rival_units, rival_fleet):
    """ModelChecks films Profile.Orders in roster order, including retired models."""
    source = (ROOT / "Assets/Scripts/Simulation/Company.cs").read_text()
    roles = re.search(r"enum\s+Role\s*\{([^}]+)\}", source)
    roster = source.partition("Profile[] Roster")[2].partition("};")[0]
    profiles = re.findall(r'new\s+Profile\s*\(\s*"([^"]+)"\s*,\s*\$?"[^"]*"\s*,\s*Travel\.(\w+)', roster)
    if not roles or not profiles:
        raise ValueError("Cannot read the Role and Profile tables in Company.cs")
    names = source.partition("string RivalName")[2].partition("};")[0]
    rivals = dict(re.findall(r'"(\w+)"\s*=>\s*"([^"]+)"', names))
    foot, fleet = [], {}
    ids = roles[1].strip().rstrip(",").split(",")
    for role, (name, travel) in zip(map(str.strip, ids), profiles, strict=True):
        if travel == "Foot":
            foot.append((role, name))
        elif rival_fleet:
            fleet[role] = "FleetRival"+role, rivals[role]
        else:
            fleet[role] = "Fleet"+role, name
    if fleet.keys() != ACTIONS.keys():
        raise ValueError("Update the featured fleet shots for the changed roster")
    prefix = "UnitsRival" if rival_units else "Units"
    infantry = []
    for start in range(0, len(foot), 3):
        batch, labels = zip(*foot[start:start+3])
        infantry.append((prefix+"".join(batch), "   /   ".join(labels)))
    return infantry, fleet, prefix+"Assistance"


@cache
def font(size, mono=False):
    name, weight = ("ibm-plex-mono", 500) if mono else ("barlow-semi-condensed", 700)
    path = FONTS / name / "files" / f"{name}-latin-{weight}-normal.woff2"
    face = TTFont(path if path.is_file() else ROOT / "Site/media/barlow-700.woff2")
    face.flavor = None
    stream = io.BytesIO()
    face.save(stream)
    stream.seek(0)
    return ImageFont.truetype(stream, size)


def sheet(folder, output, title, width, columns, rows, *, overview=False):
    height = width * 5 // 8
    left = max(170, 48 + round(max(font(24, True).getlength(row.upper()) for row, _ in rows)))
    top, gap = 134, 6
    pixels = left + (width + gap) * len(columns) + 18, top + (height + gap) * len(rows) + 18
    image = Image.new("RGB", pixels, INK)
    label = ImageDraw.Draw(image).text
    label((24, 39), f"SILTLINE   /   {title.upper()}", PAPER, font(42), anchor="lm")
    label((pixels[0]-24, 40), "ALDER RIVER   /   NATIVE REPLAY", ACCENT, font(24, True), anchor="rm")
    for j, column in enumerate(columns):
        label((left + j*(width+gap), 104), column.upper(), ACCENT, font(25), anchor="lm")
    for i, (row, files) in enumerate(rows):
        y = top + i*(height+gap)
        label((24, y+height//2), row.upper(), PAPER, font(24, True), anchor="lm")
        for j, name in enumerate(files):
            path, caption = (folder / (name + ".png"), "") if isinstance(name, str) else name
            x = left + j*(width+gap)
            if path is None:
                label((x+width//2, y+height//2), caption, PAPER, font(26), anchor="mm")
                continue
            with Image.open(path) as source:
                if overview:
                    # Keep the gameplay LOD. Enlarge its actual central pixels, never re-render closer.
                    cx, cy = source.width//2, source.height//2
                    source = source.crop((cx-width//4, cy-height//4, cx+width//4, cy+height//4))
                thumb = source.convert("RGB").resize((width, height), Image.Resampling.NEAREST if overview else Image.Resampling.LANCZOS)
                image.paste(thumb, (x, y))
            if caption:
                ImageDraw.Draw(image).rectangle((x, y+height-33, x+width-1, y+height-1), INK)
                label((x+8, y+height-16), caption, PAPER, font(20), anchor="lm")
    image.save(output, quality=93, subsampling=0)


def watch_frames(path):
    """Each available moment consumes one JPEG from DetailFilm."""
    with path.with_suffix(".tsv").open() as stream:
        rows = list(csv.reader(stream, delimiter="\t"))
    if len(rows) < 2 or rows.pop() != ["Complete"]:
        raise ValueError(f"Incomplete infantry watch: {path}")
    data = path.read_bytes()
    start = 0
    for take, tick, label, state, *details in rows:
        if len(details) != 7 or not re.fullmatch(r"[A-Za-z0-9 ]+", take):
            raise ValueError(f"Invalid infantry watch row: {path} / {take}")
        if state == "Unavailable":
            if tick or details != [take] + [""]*6:
                raise ValueError(f"Unexpected pose data for unavailable role: {path} / {take}")
            yield (take, label), (None, state), (tick, state, *details)
            continue
        end = data.find(b"\xff\xd9", start)
        if end < 0 or not data.startswith(b"\xff\xd8", start):
            raise ValueError(f"Missing frame: {path} / {take} / {label}")
        frame = io.BytesIO(data[start:end+2])
        if take == "Surrender" and label == "Flag":
            frame = path.with_name(path.stem.replace("Watch_surrender_", "WatchFlag_") + ".jpg")
        yield (take, label), (frame, f"+{tick} ticks    {state}"), (tick, state, *details)
        start = end+2
    if start != len(data):
        raise ValueError(f"Unindexed frames: {path}")


def infantry_watch(folder, selected):
    factions = ("Union", "Frontier", "FreeTowns")
    chapters = ("open", "cover", "rooms", "works", "care", "roles", "surrender")
    if selected != "all" and selected not in chapters:
        raise ValueError(f"Expected all or one of {', '.join(chapters)}")
    matrix = [("Chapter", "Scene", "Moment", "Faction", "View", "Tick", "State", "Role", "Duty",
               "Position", "Height", "Post", "Ammo", "Ticks to next round", "Sheet")]
    with TemporaryDirectory(dir=folder) as tmp:
        for chapter in chapters if selected == "all" else (selected,):
            close = []
            for view in ("Close", "Overview"):
                sequence = []
                streams = [watch_frames(folder/"Footage"/f"Watch_{chapter}_{faction}_{view}.mjpeg")
                           for faction in factions]
                for take, frames in groupby(zip(*streams, strict=True), key=lambda row: row[0][0][0]):
                    output = Path(tmp)/f"Watch-{chapter}-{take.replace(' ', '-')}-{view}.jpg"
                    rows = []
                    unavailable = None
                    for row in frames:
                        marks, images, details = zip(*row)
                        if len(set(marks)) != 1:
                            raise ValueError(f"Unmatched watch frames: {marks}")
                        missing = tuple(f for f, (frame, _) in zip(factions, images, strict=True) if frame is None)
                        if missing and (chapter != "roles" or missing != ("FreeTowns",)):
                            raise ValueError(f"Unexpected unavailable scene: {chapter} / {take} / {missing}")
                        if unavailable is not None and unavailable != missing:
                            raise ValueError(f"Partial scene: {chapter} / {take} / {view}")
                        unavailable = missing
                        sequence.append((marks[0], missing))
                        rows.append((marks[0][1], images))
                        for faction, detail in zip(factions, details, strict=True):
                            matrix.append((chapter, *marks[0], faction, view, *detail, output.name))
                    sheet(folder, output, f"{take} / {view}", 768, ["Union", "Frontier", "Free Towns"], rows,
                          overview=view == "Overview")
                if view == "Close":
                    close = sequence
                elif sequence != close:
                    raise ValueError(f"Close and overview moments differ in {chapter}")
        with (Path(tmp)/f"Watch-{selected}.tsv").open("w", newline="") as stream:
            csv.writer(stream, delimiter="\t").writerows(matrix)
        for output in Path(tmp).iterdir():
            output.replace(folder/output.name)


def cuts(infantry, fleet, assistance):
    def vehicle(role, start=0, detail=""):
        clip, name = fleet[role]
        return clip, start, name+detail

    # Frame count and one or four (clip, first frame, label) tuples.
    # Use the entire field care take. Keep the HUD on simulated encounters.
    return [
        (150, ("Squad", 0, "")),
        *((135, (clip, 13, label)) for clip, label in infantry),
        (132, ("Pose", 18, "Turn   /   Take cover   /   Rise")),
        (74, ("CasualtyInjured", 0, "Injured"), ("CasualtyDowned", 0, "Downed"),
             ("CasualtyProneHit", 0, "Already prone"), ("CasualtyRecovery", 0, "Recovery")),
        (None, (assistance, 0, "Field care")),
        (100, ("Rescue", 0, "")),
        (74, vehicle("Ambulance"), vehicle("Workshop"), vehicle("Hauler", 45), vehicle("Mole")),
        (114, vehicle("Mole", 59, "   /   Earthworks")),
        (202, vehicle("Tank"), vehicle("Warden"), vehicle("IFV"), vehicle("AFV")),
        (141, vehicle("Tank", 56, "   /   Recoil and damage")),
        (120, ("Enemy", 0, "")),
    ]


def caption(file, tiles):
    image = Image.new("RGBA", (1440, 900))
    draw = ImageDraw.Draw(image)
    quad = len(tiles) == 4
    if quad:
        draw.rectangle((718, 0, 721, 899), INK)
        draw.rectangle((0, 448, 1439, 451), INK)
    for i, (_, _, text) in enumerate(tiles):
        x, y = (18 + i%2*720, 18 + i//2*450) if quad else (36, 802)
        face, h = (font(24), 42) if quad else (font(34), 62)
        end = x + int(face.getlength(text.upper())) + 42
        draw.rectangle((x, y, end, y+h), (16, 25, 28, 213))
        draw.rectangle((x, y, x+4, y+h), ACCENT)
        draw.text((x+23, y+h//2), text.upper(), PAPER, face, anchor="lm")
    image.save(file)


def frame_count(path):
    # Raw MJPEG has no frame index. Each DetailFilm.Write appends one JPEG packet.
    raw = path.suffix == ".mjpeg"
    field = "nb_read_packets" if raw else "nb_frames"
    return int(subprocess.check_output([
        "ffprobe", "-v", "error", "-select_streams", "v:0", *(["-count_packets"] if raw else []),
        "-show_entries", f"stream={field}", "-of", "csv=p=0", path]))


def reel(folder, result, sequence):
    command = ["ffmpeg", "-v", "error", "-filter_complex_threads", "4"]
    filters, sources = [], []
    expected = 0
    for i, (length, *tiles) in enumerate(sequence):
        quad = len(tiles) == 4
        size = "720:450" if quad else "1440:900"
        views = ""
        for clip, start, _ in tiles:
            source = folder / "Footage" / (clip + ".mjpeg")
            if not source.is_file():
                raise FileNotFoundError(f"Missing native capture: {source}")
            if length is None:
                length = frame_count(source) - start
            command.extend(["-threads", "1", "-f", "mjpeg", "-framerate", "30", "-i", source])
            n = len(sources)
            sources.append(source)
            filters.append(f"[{n}:v]trim=start_frame={start}:end_frame={start+length},setpts=PTS-STARTPTS,"
                           f"scale={size}:flags=lanczos:in_range=full:out_range=tv,setsar=1,format=yuv420p[v{n}]")
            views += f"[v{n}]"
        expected += length
        if quad:
            filters.append(f"{views}xstack=inputs=4:layout=0_0|720_0|0_450|720_450:shortest=1[g{i}]")
            views = f"[g{i}]"
        if tiles[0][2]:
            image = result.parent / f"{i}.png"
            caption(image, tiles)
            command.extend(["-i", image])
            filters.append(f"{views}[{len(sources)}:v]overlay=0:0[cut{i}]")
            sources.append(image)
        else:
            filters.append(f"{views}null[cut{i}]")
    inputs = "".join(f"[cut{i}]" for i in range(len(sequence)))
    filters.append(f"{inputs}concat=n={len(sequence)}:v=1:a=0[out]")
    subprocess.run(command + ["-filter_complex", ";".join(filters), "-map", "[out]", "-an",
                              "-c:v", "libx264", "-crf", "18", "-preset", "fast", "-pix_fmt", "yuv420p",
                              "-movflags", "+faststart", result], check=True)
    frames = frame_count(result)
    if frames != expected:
        raise ValueError(f"Expected {expected} frames, encoded {frames}. Check the input takes.")
    return frames


def review(folder, requested, *, rival_units, rival_fleet):
    infantry, fleet, assistance = models(rival_units, rival_fleet)
    # Publish only after every requested sheet and the encoded frame count validate.
    with TemporaryDirectory(dir=folder) as tmp:
        scratch = Path(tmp)
        if requested != "fleet":
            rows = [
                (state, [name+state for name, _ in infantry])
                for state in ("Idle", "Walk", "Task", "Injury", "Limp", "Prone")
            ]
            sheet(folder, scratch/("RivalInfantry.jpg" if rival_units else "Infantry.jpg"),
                  "Rival infantry" if rival_units else "Infantry", 608, [label for _, label in infantry], rows)
        if requested != "infantry":
            rows = []
            for role, action in ACTIONS.items():
                stem, name = fleet[role]
                rows.append((name, [stem+state for state in ("Idle", "Moving", action, "Wreck")]))
            sheet(folder, scratch/("RivalFleet.jpg" if rival_fleet else "Fleet.jpg"),
                  "Rival fleet" if rival_fleet else "Fleet", 448, ["Ready", "Moving", "Action or impact", "Wreck"], rows)
        if not requested:
            if rival_units:
                suffix = "-rival-both" if rival_fleet else "-rival-units"
            else:
                suffix = "-rival" if rival_fleet else ""  # Keep the original fleet-only filename.
            movie = scratch/f"Siltline-in-motion{suffix}.mp4"
            frames = reel(folder, movie, cuts(infantry, fleet, assistance))
            movie.replace(folder/movie.name)
            print(f"{frames} frames at 30 fps in {folder/movie.name}")
        for image in scratch.glob("*.jpg"):
            image.replace(folder/image.name)


def yard_name(snapshot, destination):
    """RivalWatch records yards, objectives and orders at the same precision."""
    if destination == snapshot[13:15]:
        return "Red base"
    if destination == snapshot[15:17]:
        return "Blue base"
    return ""


def operation_title(snapshot, operation):
    action = APPROACHES[operation[3]]
    if operation[-1] == "True":
        action += " failed"
    yard = yard_name(snapshot, operation[4:6])
    if yard:
        action = f"{yard} — {action}"
    # The debrief keeps only recent operations. The game clock survives truncation.
    return f"{action} ({clock(operation[1])} game time)"


def match_chapters(source):
    """Use the recorded operations and changes of lead for chapter markers."""
    changes = {0: "Opening"}
    leader = 0
    result = None
    with source.open() as log:
        for row in csv.reader((line for line in log if not line.startswith("U\t")), delimiter="\t"):
            if row[0] == "M":
                ms = int(row[1])*50
                margin = int(row[10])-int(row[11])
                if margin and margin*leader <= 0:
                    leader = 1 if margin > 0 else -1
                    changes[ms] = ("Red" if leader > 0 else "Blue") + " takes the lead"
                if row[-1] != "None":
                    result = row
            elif row[0] == "O" and result is not None:
                ms = round(int(row[1])*1000/80)
                changes[ms] = operation_title(result, row)
    if result is None:
        raise ValueError("Incomplete match")
    final = int(result[1])*50
    changes[final] = "Result"
    starts = sorted(changes)
    tags = [";FFMETADATA1"]
    for start, end in zip(starts, starts[1:] + [final+4000]):
        tags.extend(("[CHAPTER]", "TIMEBASE=1/1000", f"START={start}", f"END={end}", f"title={changes[start]}"))
    return final//50, "\n".join(tags)+"\n"


def clock(ticks):
    seconds = int(ticks)//20
    return f"{seconds//60:02}:{seconds%60:02}"


def snapshots(log):
    """Read every issued order, even between the board's 5 fps position samples."""
    recent, orders = deque(maxlen=5), {}
    expected, final = 0, False
    for number, rows in groupby(csv.reader(log, delimiter="\t"), lambda r: None if r[0]=="O" else r[1]):
        if number is None:
            break
        m, *teams = rows
        if m[0] != "M" or int(number) != expected or final:
            raise ValueError(f"Expected match snapshot {expected}")
        expected += 1
        final = m[-1] != "None"
        for u in teams:
            if u[2] != "-1":
                continue
            # Issued is the desk's serial. LastOrder changes later, on delivery.
            uid, issued, task, x, z = u[3], u[9], u[11], u[12], u[13]
            order = issued, task, x, z
            previous = orders.get(uid)
            if task and previous != order:
                detail = yard_name(m, u[12:14])
                if not detail and previous and previous[:2] == order[:2]:
                    detail = "Destination updated"
                recent.appendleft((clock(m[2]), u[4], task, detail))
            orders[uid] = order
        if int(number)%4 == 0 or final:
            yield m, teams, tuple(recent)
    if not final:
        raise ValueError("Incomplete match")


def match(source):
    """Annotate a complete -observe-match take. Keep every player frame and the original mix."""
    for suffix in (".tsv", ".wav", ".mjpeg"):
        if not source.with_suffix(suffix).is_file():
            raise FileNotFoundError(f"Missing {source.with_suffix(suffix)}. Record with -capture-detail.")
    final, chapters = match_chapters(source)
    movie = source.with_suffix(".mp4")
    with TemporaryDirectory(dir=movie.parent) as tmp:
        out = Path(tmp) / movie.name
        metadata = Path(tmp) / "chapters.txt"
        metadata.write_text(chapters)
        # Shorten the preceding sample to the native result frame. Shift the
        # end timestamp with it so fps keeps the last board for the report.
        advance = -final % 4
        command = ["ffmpeg", "-v", "error", "-framerate", "20", "-i", source.with_suffix(".mjpeg"),
                   "-f", "rawvideo", "-pixel_format", "rgb24", "-video_size", "1920x1080", "-framerate", "5", "-i", "-",
                   "-i", source.with_suffix(".wav"), "-f", "ffmetadata", "-i", metadata, "-filter_complex",
                   f"[1:v]settb=1/20,setpts='PTS-gte(PTS,{final})*{advance}',fps=20,"
                   "format=yuv420p,tpad=stop_mode=clone:stop=-1[board];"
                   "[0:v]scale=in_range=full:out_range=tv,format=yuv420p[game];"
                   "[board][game]overlay=shortest=1[v]", "-map", "[v]", "-map", "2:a", "-map_chapters", "3",
                   "-c:v", "libx264", "-threads", "6", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p",
                   "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", out]
        with source.open() as log, subprocess.Popen(command, stdin=subprocess.PIPE) as encoder:
            for board in boards(source.stem, snapshots(log)):
                encoder.stdin.write(board.tobytes())
            encoder.stdin.close()
            if encoder.wait():
                raise ValueError("Incomplete match encode")
        frames = frame_count(out)
        if frames != final+80:
            raise ValueError(f"Encoded {frames} of {final+80} frames")
        out.replace(movie)
    print(movie)


def boards(take, samples):
    red, blue, dim, line = "#ff8662", "#83d5ff", "#a9bbbc", "#344648"
    chart = Image.open(ROOT/"Assets/Editor/Chart.png").convert("RGB").resize((430,344))
    chart = Image.blend(chart, Image.new("RGB",chart.size,INK), .36)
    paths = {}
    idle = take.endswith("Idle")
    mode = take.removesuffix("Idle")
    setup = "Blue given no orders" if idle else "Two AI commanders"

    def point(x, z):
        # World north is up on the 640 by 512 Alder chart.
        return round(1465 + float(x)*430/640), round(509 - float(z)*344/512)

    for m, teams, recent in samples:
        board = Image.new("RGB", (1920,1080), INK)
        draw = ImageDraw.Draw(board)

        def text(x, y, label, px=23, color=PAPER, mono=False, right=False):
            draw.text((x,y), str(label), font=font(px, mono), fill=color, anchor="rm" if right else "lm")

        draw.rectangle((1440,0,1919,9),fill=red)
        text(1465,50,"FOB Thorn",40)
        text(1894,51,"RIVAL AI",19,red,True,True)
        text(1465,100,"Live positions",25)
        for x,color,label in ((1465,red,"Red"),(1550,blue,"Blue")):
            draw.ellipse((x,131,x+10,141),fill=color)
            text(x+18,136,label,18,color)
        text(1894,136,"Last 60 game seconds",18,dim,right=True)
        board.paste(chart,(1465,165))
        for j,color in ((13,red),(15,blue)):
            x,y=point(m[j],m[j+1])
            draw.rectangle((x-9,y-9,x+9,y+9),fill=color,outline=INK,width=3)
        groups, subject = 0, None
        for u in teams:
            key = u[2], u[3]
            if int(u[6]) <= 0:
                # A section can regain mobility minutes later. Start a fresh trail.
                paths.pop(key, None)
                continue
            if u[2] == "-1":
                groups += 1
                if u[3] == m[12]:
                    subject = u
            x,y=point(u[7],u[8])
            if not (1466<x<1894 and 166<y<508):
                continue
            color=red if u[2]=="-1" else blue
            # Five samples per video second at 4x cover 60 game seconds in 75 intervals.
            if key not in paths:
                paths[key] = deque(maxlen=76)
            path = paths[key]
            path.append((x,y))
            if len(path)>1:
                draw.line(list(path),fill=color,width=2)
            draw.ellipse((x-5,y-5,x+5,y+5),fill=color,outline=INK,width=2)
            if u is subject:
                draw.ellipse((x-10,y-10,x+10,y+10),outline=PAPER,width=2)
        for x, label, value in ((1466,"Mobile groups",groups), (1600,"Queued",m[7]),
                                (1690,"Personnel",m[6]), (1800,"Supplies",m[5])):
            text(x,549,label,19,dim)
            text(x,586,value,32,PAPER,True)
        draw.line((1465,622,1894,622),fill=line,width=2)
        text(1465,656,"Latest orders",26)
        for i,(when,unit,task,detail) in enumerate(recent):
            y=706+i*75
            text(1465,y,when,18,dim,True)
            text(1550,y,unit,20,red)
            text(1894,y,detail,18,dim,right=True)
            text(1550,y+28,task,21 if len(task)<32 else 17)
        draw.line((0,900,1440,900),fill=line,width=2)
        text(35,954,clock(m[2]),46,PAPER,True)
        text(36,1013,"GAME TIME",17,dim,True)
        title = "Town Control" if mode == "TownControl" else mode
        text(275,952,f"{title}   /   Alder",34)
        if mode == "TownControl":
            text(721,952,m[11],30,blue,True,True)
            text(735,952,"/",25,dim)
            text(759,952,m[10],30,red,True)
        text(275,1013,f"{setup}    •    4× playback",22,dim)
        if m[-1] != "None":
            # The native report owns the outcome and the mode-specific explanation.
            text(898,981,"Final result",29,red)
        elif subject:
            text(898,951,subject[4],29,red)
            text(898,1013,subject[11] or "No task issued",25)
        yield board


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, nargs="?", default=ROOT / "Builds/Detail")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--match", action="store_true", help="read a recorded match TSV instead of a folder")
    mode.add_argument("--sheet", choices=("infantry", "fleet", "both"), help="build only the selected still sheets")
    mode.add_argument("--watch", metavar="CHAPTER", help="compare all factions from poses -- -capture-detail -infantry-watch CHAPTER (or all)")
    parser.add_argument("--rival-units", "-rival-units", action="store_true",
                        help="use Frontier infantry and field care (combine both flags for all Frontier models)")
    parser.add_argument("--rival-fleet", "-rival-fleet", action="store_true", help="use Frontier vehicles")
    args = parser.parse_args()
    if args.watch:
        if args.rival_units or args.rival_fleet:
            parser.error("--watch already includes all factions")
        infantry_watch(args.source.resolve(), args.watch)
    elif args.match:
        if args.rival_units or args.rival_fleet or args.source.suffix != ".tsv":
            parser.error("--match requires a match TSV and no model selection")
        match(args.source.resolve())
    else:
        review(args.source.resolve(), args.sheet, rival_units=args.rival_units, rival_fleet=args.rival_fleet)
