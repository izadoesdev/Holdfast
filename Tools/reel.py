"""Make review sheets and a silent, real-time reel from the native player's captures."""
from functools import cache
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


if __name__ == "__main__":
    output = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else ROOT / "Builds/Detail"
    sheets(output)
    with TemporaryDirectory(dir=output) as tmp:
        reel(output, Path(tmp))
