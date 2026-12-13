"""Stage only the committed-style Unity inputs for windowless CLI builds.

The editor holds an exclusive lock on an open project. Keep its Library, its
unsaved scene and its play state out of the test runner's hands.
"""
from pathlib import Path
import shutil

root = Path(__file__).resolve().parents[1]
stage = root/"Library"/"AlderBuild"
for folder in ("Assets","Packages","ProjectSettings"):
    source = root/folder
    dest = stage/folder
    for src in source.rglob("*"):
        if not src.is_file() or src.name.startswith("."):
            continue
        dst = dest/src.relative_to(source)
        if dst.exists() and dst.stat().st_mtime_ns == src.stat().st_mtime_ns and dst.stat().st_size == src.stat().st_size:
            continue
        dst.parent.mkdir(parents=True,exist_ok=True)
        shutil.copy2(src,dst)
print(f"Unity build inputs: {stage}")
