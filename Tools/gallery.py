"""Build a cached inline gallery from existing player captures, without running Unity.

.art-env/bin/python Tools/gallery.py
.art-env/bin/python Tools/gallery.py Builds/Detail/RedSaltOpening.png Builds/Detail/RedSaltCentre.png
.art-env/bin/python Tools/gallery.py --loop Builds/Detail/Flank[0-9].png
"""
import argparse
from collections import Counter
from hashlib import blake2s
from html import escape
from pathlib import Path
from tempfile import TemporaryDirectory

from PIL import Image


def thumbnail(frames, folder, scratch):
    # The whole ordered sequence identifies a loop, even if its first frame stays the same.
    key = blake2s(digest_size=12)
    for path in [Path(__file__), *frames]:
        key.update(f"{path}\0{path.stat().st_mtime_ns}\0".encode())
    output = folder / f"{key.hexdigest()}.webp"
    if output.is_file():
        return output.name
    images = []
    for src in frames:
        with Image.open(src) as original:
            image = original.convert("RGB")
            image.thumbnail((800, 540) if len(frames) > 1 else (1152, 810))
            images.append(image)
    # Reverse the sequence for a smooth loop without a jump cut.
    images[0].save(scratch/output.name, quality=84, method=2, save_all=len(images) > 1,
                   append_images=images[1:] + images[-2:0:-1], duration=160, loop=0)
    return output.name


def gallery(scenes):
    if not scenes or any(not frames for _, frames in scenes):
        raise ValueError("Each gallery scene needs at least one capture")
    folder = scenes[0][1][0].parent / "gallery"
    folder.mkdir(exist_ok=True)
    labels = Counter(label for label, _ in scenes)
    panels = []
    page = folder / "index.html"
    with TemporaryDirectory(dir=folder) as tmp:
        scratch = Path(tmp)
        for i, (label, frames) in enumerate(scenes):
            src = thumbnail(frames, folder, scratch)
            if labels[label] > 1:
                label = f"{label} ({frames[0].parent.name}, {i+1})"
            title = escape(label)
            panels.append(f'<input type="radio" name="view" id="v{i}" {"checked" if not i else ""}>'
                          f'<label for="v{i}">{title}</label>'
                          f'<img alt="{title}" src="{src}">')
        index = scratch / page.name
        index.write_text("""<!doctype html><meta charset="utf-8"><style>
main{display:flex;flex-wrap:wrap;gap:6px;justify-content:center}
input{position:absolute;opacity:0;width:1px}
label{cursor:pointer;color:var(--muted-foreground);font:500 13px/28px var(--font-sans,system-ui);
padding:0 8px;border-radius:var(--radius,6px)}
input:checked+label{background:var(--secondary,#172226);color:var(--foreground,#f4efe3)}
input:focus-visible+label{outline:2px solid var(--ring,currentColor)}
img{display:none;order:-1;width:100%;aspect-ratio:8/5;object-fit:contain;border-radius:var(--radius,6px)}
input:checked+label+img{display:block}
</style><main>""" + "".join(panels) + "</main>", encoding="utf-8")
        for image in scratch.glob("*.webp"):
            image.replace(folder/image.name)
        index.replace(page)
    print(page)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("captures", nargs="*", type=Path,
                        help="capture files or directories (default: Builds/Detail)")
    parser.add_argument("--loop", action="store_true", help="play the captures as one sequence")
    args = parser.parse_args()
    if args.loop and not args.captures:
        parser.error("--loop requires capture files or directories")
    frames = []
    for path in args.captures or [Path(__file__).resolve().parents[1] / "Builds" / "Detail"]:
        path = path.resolve()
        if path.is_dir():
            images = sorted(p for p in path.iterdir()
                            if p.is_file() and p.suffix.lower() in {".png", ".jpg", ".jpeg", ".webp"})
            if not images:
                parser.error(f"No player captures in {path}")
            frames.extend(images)
        elif path.is_file():
            frames.append(path)
        else:
            parser.error(f"Missing capture: {path}")
    if args.loop:
        scenes = [(frames[0].stem + " ↔", frames)]
    else:
        scenes = [(p.stem, [p]) for p in frames]
    try:
        gallery(scenes)
    except (OSError, ValueError) as error:
        parser.error(str(error))
