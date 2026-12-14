"""Review native captures. Use --match Footage/Holdout.tsv for a full match and stereo mix."""
from collections import deque
import csv
from functools import cache
from itertools import groupby
import io
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory

from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
FONTS = ROOT / ".art-tools/node_modules/@fontsource"
PAPER, INK, ACCENT = "#f4efe3", "#172226", "#8ecdda"
INFANTRY = [
    ("UnitsLineScoutMedic", "Rifle squad   /   Scouts   /   Medics"),
    ("UnitsEngineerGuardAntiArmor", "Engineers   /   Machine Gunners   /   AT team"),
    ("UnitsSniperSpecialist", "Snipers   /   Specialists"),
]
FLEET = [
    ("Warden", "Turn"), ("Tank", "Flash"), ("IFV", "Transfer"), ("AFV", "Flash"),
    ("Bradley", "Transfer"), ("Marten", "Turn"), ("Mole", "Sweep"),
    ("Hauler", "Empty"), ("Bowser", "Empty"), ("Highland", "Empty"),
    ("Ambulance", "Impact"), ("Workshop", "Impact"),
]


@cache
def font(size, mono=False):
    name, weight = ("ibm-plex-mono", 500) if mono else ("barlow-semi-condensed", 700)
    face = TTFont(FONTS / name / "files" / f"{name}-latin-{weight}-normal.woff2")
    face.flavor = None
    stream = io.BytesIO()
    face.save(stream)
    stream.seek(0)
    return ImageFont.truetype(stream, size)


def sheet(folder, title, width, columns, rows):
    height = width * 5 // 8
    left, top, gap = 170, 134, 6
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
            with Image.open(folder / (name + ".png")) as source:
                thumb = source.convert("RGB").resize((width, height), Image.Resampling.LANCZOS)
                image.paste(thumb, (left + j*(width+gap), y))
    image.save(folder / f"{title}.jpg", quality=93, subsampling=0)


def sheets(folder):
    sheet(folder, "Infantry", 608, [label for _, label in INFANTRY], [
        (state, [name+state for name, _ in INFANTRY])
        for state in ("Idle", "Walk", "Task", "Injury", "Limp", "Prone")
    ])
    sheet(folder, "Fleet", 448, ["Ready", "Moving", "Action or impact", "Wreck"], [
        (name, ["Fleet"+name+state for state in ("Idle", "Moving", action, "Wreck")])
        for name, action in FLEET
    ])


# Each cut is a frame count and one or four (clip, first frame, label) tuples.
# Keep the player HUD intact on the three simulated encounters.
CUTS = [
    (150, ("Squad", 0, "")),
    *((135, (clip, 13, label)) for clip, label in INFANTRY),
    (132, ("Pose", 18, "Turn   /   Take cover   /   Rise")),
    (74, ("CasualtyInjured", 0, "Injured"), ("CasualtyDowned", 0, "Downed"),
         ("CasualtyProneHit", 0, "Already prone"), ("CasualtyRecovery", 0, "Recovery")),
    (60, ("UnitsAssistance", 0, "Field care")),
    (100, ("Rescue", 0, "")),
    (74, ("FleetAmbulance", 0, "Ambulance"), ("FleetWorkshop", 0, "Workshop"),
         ("FleetHauler", 45, "Hauler"), ("FleetMole", 0, "Mole")),
    (114, ("FleetMole", 59, "Mole   /   Earthworks")),
    (202, ("FleetTank", 0, "Heavy tank"), ("FleetWarden", 0, "Warden"),
          ("FleetIFV", 0, "Badger   /   IFV"), ("FleetAFV", 0, "Swift   /   AFV")),
    (132, ("FleetBradley", 190, "Bradley   /   IFV"), ("FleetMarten", 38, "Marten   /   Relay"),
          ("FleetBowser", 99, "Bowser   /   Tanker"), ("FleetHighland", 99, "Highland   /   Freight")),
    (141, ("FleetTank", 56, "Heavy tank   /   Recoil and damage")),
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


def reel(folder, scratch):
    command = ["ffmpeg", "-v", "error", "-filter_complex_threads", "4"]
    filters, sources = [], []
    for i, (length, *tiles) in enumerate(CUTS):
        quad = len(tiles) == 4
        size = "720:450" if quad else "1440:900"
        views = ""
        for clip, start, _ in tiles:
            source = folder / "Footage" / (clip + ".mjpeg")
            if not source.is_file():
                raise FileNotFoundError(f"Missing native capture: {source}")
            command.extend(["-threads", "1", "-f", "mjpeg", "-framerate", "30", "-i", source])
            n = len(sources)
            sources.append(source)
            filters.append(f"[{n}:v]trim=start_frame={start}:end_frame={start+length},setpts=PTS-STARTPTS,"
                           f"scale={size}:flags=lanczos:in_range=full:out_range=tv,setsar=1,format=yuv420p[v{n}]")
            views += f"[v{n}]"
        if quad:
            filters.append(f"{views}xstack=inputs=4:layout=0_0|720_0|0_450|720_450:shortest=1[g{i}]")
            views = f"[g{i}]"
        if tiles[0][2]:
            image = scratch / f"{i}.png"
            caption(image, tiles)
            command.extend(["-i", image])
            filters.append(f"{views}[{len(sources)}:v]overlay=0:0[cut{i}]")
            sources.append(image)
        else:
            filters.append(f"{views}null[cut{i}]")
    sequence = "".join(f"[cut{i}]" for i in range(len(CUTS)))
    filters.append(f"{sequence}concat=n={len(CUTS)}:v=1:a=0[out]")
    result = scratch / "Siltline-in-motion.mp4"
    subprocess.run(command + ["-filter_complex", ";".join(filters), "-map", "[out]", "-an",
                              "-c:v", "libx264", "-crf", "18", "-preset", "fast", "-pix_fmt", "yuv420p",
                              "-movflags", "+faststart", result], check=True)
    frames = subprocess.check_output(["ffprobe", "-v", "error", "-select_streams", "v:0",
                                      "-show_entries", "stream=nb_frames", "-of", "csv=p=0", result])
    expected = sum(cut[0] for cut in CUTS)
    if int(frames) != expected:
        raise ValueError(f"Expected {expected} frames, encoded {int(frames)}. Check the input takes.")
    result.replace(folder / result.name)
    print(f"{expected} frames at 30 fps in {folder / result.name}")


def finish_match(source, encoded, chapters):
    """Index the recording by actual decisions or changes of lead without recoding."""
    changes = {0: "Opening"}
    changes.update({int(seconds*1000): title for seconds, title in chapters})
    leader = 0
    waypoint = 1
    retry = False
    attempts = 0
    final = None
    with source.open() as log:
        for row in csv.reader(log, delimiter="\t"):
            if row[0] == "M":
                ms = int(row[1])*50
                home_x, home_y = row[15:17]
                margin = int(row[10])-int(row[11])
                if margin and margin*leader <= 0:
                    leader = 1 if margin > 0 else -1
                    changes[ms] = ("Red" if leader > 0 else "Blue") + " takes the lead"
                if row[-1] != "None":
                    final = ms
            elif row[0] == "O":
                ms = round(int(row[1])*1000/80)
                if row[3] == "Stop":
                    changes[ms] = f"Waypoint {waypoint}" + (" retry" if retry else "")
                    retry = row[-1] == "True"
                    if not retry:
                        waypoint += 1
                elif row[4:6] == [home_x, home_y]:
                    attempts += 1
                    changes[ms] = f"Base attempt {attempts}"
    if final is None:
        raise ValueError("Incomplete match")
    changes[final] = "Result"
    starts = sorted(changes)
    tags = [";FFMETADATA1"]
    for start, end in zip(starts, starts[1:] + [final+4000]):
        tags.extend(("[CHAPTER]", "TIMEBASE=1/1000", f"START={start}", f"END={end}", f"title={changes[start]}"))
    movie = source.with_suffix(".mp4")
    with TemporaryDirectory(dir=movie.parent) as tmp:
        indexed = Path(tmp) / movie.name
        subprocess.run(["ffmpeg", "-v", "error", "-i", encoded, "-f", "ffmetadata", "-i", "-",
                        "-map", "0:v:0", "-map", "0:a:0", "-map_chapters", "1", "-c", "copy",
                        "-movflags", "+faststart", indexed], input="\n".join(tags)+"\n", text=True, check=True)
        indexed.replace(movie)
    if encoded != movie:
        encoded.unlink()
    print(movie)


def match(source, town_names=None, chapters=()):
    """Annotate a complete -observe-match take. Keep every player frame and the original mix."""
    red, blue, dim, line = "#ff8662", "#83d5ff", "#a9bbbc", "#344648"
    chart = Image.open(ROOT/"Assets/Resources/Field/Chart.png").convert("RGB").resize((430,344))
    chart = Image.blend(chart, Image.new("RGB",chart.size,INK), .36)
    recent, paths, orders = deque(maxlen=5), {}, {}
    idle = source.stem.endswith("Idle")
    mode = source.stem.removesuffix("Idle")
    setup = "Blue given no orders" if idle else "Two AI commanders"
    final = False
    for suffix in (".tsv", ".wav", ".mjpeg"):
        if not source.with_suffix(suffix).is_file():
            raise FileNotFoundError(f"Missing {source.with_suffix(suffix)}. Record with -capture-detail.")
    out = source.with_suffix(".encoding.mp4")
    command = ["ffmpeg", "-v", "error", "-y", "-framerate", "20", "-i", source.with_suffix(".mjpeg"),
               "-f", "rawvideo", "-pixel_format", "rgb24", "-video_size", "1920x1080", "-framerate", "5", "-i", "-",
               "-i", source.with_suffix(".wav"), "-filter_complex",
               "[1:v]fps=20,format=yuv420p[board];[0:v]scale=in_range=full:out_range=tv,format=yuv420p[game];"
               "[board][game]overlay=shortest=1[v]", "-map", "[v]", "-map", "2:a",
               "-c:v", "libx264", "-threads", "6", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p",
               "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", out]

    def point(x, z):
        # World north is up on the 640 by 512 Alder chart.
        return round(1465 + float(x)*430/640), round(509 - float(z)*344/512)

    def clock(t):
        return f"{t//60:02}:{t%60:02}"

    with source.open() as log, subprocess.Popen(command, stdin=subprocess.PIPE) as encoder:
        # Each M snapshot precedes its U rows. O rows form the final operations log.
        expected = 0
        for number, rows in groupby(csv.reader(log, delimiter="\t"), lambda r: None if r[0]=="O" else r[1]):
            if number is None:
                break
            m, *teams = rows
            if m[0] != "M" or int(number) != expected or final:
                raise ValueError(f"Expected match snapshot {expected}")
            expected += 1
            frame, sec = int(number), int(m[2])//20
            final = m[-1] != "None"
            rival = [u for u in teams if u[2]=="-1"]
            for u in rival:
                uid, task = u[3], u[11]
                # A new destination can keep the same task. The editor can supply
                # the town names for this recording keyed by their exact flag positions.
                if town_names and task.endswith(" town"):
                    flag = town_names.get((float(u[12]), float(u[13])))
                    if flag:
                        task = task.removesuffix("town") + flag
                if task and orders.get(uid)!=task:
                    recent.appendleft((clock(sec),u[4],task))
                    orders[uid]=task
            if frame%4 and not final:
                continue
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
            for u in teams:
                if int(u[6])<=0:
                    continue
                x,y=point(u[7],u[8])
                if not (1466<x<1894 and 166<y<508):
                    continue
                color=red if u[2]=="-1" else blue
                # Five samples per video second at 4x cover 60 game seconds in 75 intervals.
                key = u[2], u[3]
                if key not in paths:
                    paths[key] = deque(maxlen=76)
                path = paths[key]
                path.append((x,y))
                if len(path)>1:
                    draw.line(list(path),fill=color,width=2)
                draw.ellipse((x-5,y-5,x+5,y+5),fill=color,outline=INK,width=2)
                if u[2]=="-1" and u[3]==m[12]:
                    draw.ellipse((x-10,y-10,x+10,y+10),outline=PAPER,width=2)
            for i,(label,value) in enumerate((("Groups",len(rival)),("Queued",m[7]),("Personnel",m[6]),("Supplies",m[5]))):
                x=1466+111*i
                text(x,549,label,19,dim)
                text(x,586,value,32,PAPER,True)
            draw.line((1465,622,1894,622),fill=line,width=2)
            text(1465,656,"Latest task changes",26)
            for i,(when,unit,task) in enumerate(recent):
                y=706+i*75
                text(1465,y,when,18,dim,True)
                text(1550,y,unit,20,red)
                text(1550,y+28,task,21 if len(task)<32 else 17)
            draw.line((0,900,1440,900),fill=line,width=2)
            text(35,954,clock(sec),46,PAPER,True)
            text(36,1013,"GAME TIME",17,dim,True)
            title = "Town Control" if mode == "TownControl" else mode
            text(275,952,f"{title}   /   Alder",34)
            if mode == "TownControl":
                text(721,952,m[11],30,blue,True,True)
                text(735,952,"/",25,dim)
                text(759,952,m[10],30,red,True)
            text(275,1013,f"{setup}    •    Veteran    •    4× playback",22,dim)
            unit=next((u for u in rival if u[3]==m[12]),None)
            text(898,951,"Final result" if final else unit[4] if unit else "Opening",29,red)
            status = m[-1] if final else ((unit[11] or "No task issued") if unit else "Both sides start with 100 supplies")
            if final:
                status={"Held":"Blue held FOB Alder for 15 minutes",
                        "BasesLost":"Red took the last blue base",
                        "BasesTaken":"Blue took the last red base",
                        "TownsWon":"Blue won Town Control",
                        "TownsLost":"Red won Town Control"}.get(m[-1],m[-1])
            text(898,1013,status,25)
            # Four seconds of the native results screen close each recording.
            pixels=board.tobytes()
            for _ in range(20 if final else 1):
                encoder.stdin.write(pixels)
        encoder.stdin.close()
        if encoder.wait() or not final:
            raise ValueError("Incomplete match or encode")
    frames = int(subprocess.check_output([
        "ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries",
        "stream=nb_frames", "-of", "csv=p=0", out]))
    if frames != frame+80:
        raise ValueError(f"Encoded {frames} of {frame+80} frames")
    finish_match(source, out, chapters)

if __name__ == "__main__":
    if sys.argv[1:2] == ["--match"]:
        match(Path(sys.argv[2]).resolve())
        sys.exit()
    output = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else ROOT / "Builds/Detail"
    sheets(output)
    with TemporaryDirectory(dir=output) as tmp:
        reel(output, Path(tmp))
