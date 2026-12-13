"""Build a cached inline gallery from existing player captures, without running Unity.

.art-env/bin/python Tools/gallery.py
.art-env/bin/python Tools/gallery.py Builds/Materials/River.png Builds/Materials/Trees.png
"""
from html import escape
from pathlib import Path
import sys

from PIL import Image


def thumbnail(frames, output):
    if output.exists() and output.stat().st_mtime_ns >= max(
        src.stat().st_mtime_ns for src in [Path(__file__), *frames]
    ):
        return
    images = []
    for src in frames:
        with Image.open(src) as original:
            image = original.convert("RGB")
            image.thumbnail((800, 540) if len(frames) > 1 else (1152, 810))
            images.append(image)
    # Reverse the wind sequence for a smooth loop without a jump cut.
    images[0].save(output, quality=84, method=2, save_all=len(images) > 1,
                   append_images=images[1:] + images[-2:0:-1], duration=160, loop=0)


def gallery(scenes):
    folder = scenes[0][1][0].parent / "gallery"
    folder.mkdir(exist_ok=True)
    panels = []
    for i, (label, frames) in enumerate(scenes):
        output = folder / (frames[0].stem + ("-loop" if len(frames) > 1 else "") + ".webp")
        thumbnail(frames, output)
        title = escape(label)
        panels.append(f'<input type="radio" name="view" id="v{i}" {"checked" if not i else ""}>'
                      f'<label for="v{i}">{title}</label>'
                      f'<img alt="{title}" src="{escape(str(output))}">')
    page = folder / "index.html"
    page.write_text("""<!doctype html><meta charset="utf-8"><style>
main{display:flex;flex-wrap:wrap;gap:6px;justify-content:center}
input{position:absolute;opacity:0;width:1px}
label{cursor:pointer;color:var(--muted-foreground);font:500 13px/28px var(--font-sans,system-ui);
padding:0 8px;border-radius:var(--radius,6px)}
input:checked+label{background:var(--secondary);color:var(--foreground)}
input:focus-visible+label{outline:2px solid var(--ring)}
img{display:none;order:-1;width:100%;aspect-ratio:8/5;object-fit:contain;border-radius:var(--radius,6px)}
input:checked+label+img{display:block}
</style><main>""" + "".join(panels) + "</main>", encoding="utf-8")
    print(page)


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1] / "Builds" / "Materials"
    if sys.argv[1:]:
        gallery([(Path(arg).stem, [Path(arg).resolve()]) for arg in sys.argv[1:]])
    else:
        gallery([("River", [root / "River.png"]), ("Reeds", [root / "Reeds.png"]),
                 ("Wind ↔", sorted(root.glob("Wind[0-9][0-9].png"))),
                 ("Orchard", [root / "Trees.png"])])
