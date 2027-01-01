"""Build a few versions of one shader alone, for -chip-paint of the check player.

    python3 Tools/paint.py AmberGround trials.py Builds/Check/paint

trials.py holds TRIALS = {"name": [(old text, new text), ...]}. Every version is the shader of the working tree, with its
includes, after its replacements. The check player draws each by turns with the one it was built with:

    python3 Tools/siltline.py scenario chip --app Builds/Check/ReleaseChecks.app -- -chip-paint $PWD/Builds/Check/paint
"""
import re
import runpy
import shutil
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import siltline


def main(source, trials, out):
    field = siltline.ROOT/"Assets"/"Resources"/"Field"
    trial = siltline.STAGE/"Assets"/"Trial"
    path = field/f"{source}.shader" if "/" not in source else Path(source)
    with siltline.StageLock("paint"):
        siltline.wait_until_not_playing()
        shutil.rmtree(trial, ignore_errors=True)
        try:
            for number, (name, changes) in enumerate(runpy.run_path(trials)["TRIALS"].items()):
                folder = trial/str(number)
                folder.mkdir(parents=True)
                texts = {item.name: item.read_text() for item in (path, *path.parent.glob("*.hlsl"))}
                for old, new in changes:
                    hits = [key for key, text in texts.items() if old in text]
                    if not hits:
                        raise siltline.Failure(f"{name}: not found: {old[:80]}")
                    for key in hits:
                        texts[key] = texts[key].replace(old, new)
                # Landscape.OneLit keeps these on in every picture, so the other variants need no compiling.
                for word, line in (("_LIGHT_COOKIES", r"multi_compile_fragment _ _LIGHT_COOKIES"), ("_MAIN_LIGHT_SHADOWS", r"multi_compile(?:_fragment)? _ _MAIN_LIGHT_SHADOWS[^\n]*"),
                                   ("_SHADOWS_SOFT", r"multi_compile_fragment _ _SHADOWS_SOFT[^\n]*")):
                    texts[path.name] = re.sub("#pragma "+line, f"#define {word} 1", texts[path.name])
                texts[path.name] = re.sub(r'Shader "([^"]+)"', lambda found: f'Shader "{found[1]}@{name}"', texts[path.name], count=1)
                for key, text in texts.items():
                    (folder/key).write_text(text)
            text, timing = siltline.unity("Siltline.Editor.PaintTrial.Build", ["-buildTarget", "StandaloneOSX", "-paint-out", str(Path(out).resolve())],
                                          "paint", 1200, re.compile(r"Shader error|Exception:|Paint trial passed"))
            if "Paint trial passed" not in text or "Shader error" in text:
                raise siltline.Failure("the trial shaders did not build, see Logs/siltline/paint.log")
            print(timing)
        finally:
            shutil.rmtree(trial, ignore_errors=True)
            (trial.parent/"Trial.meta").unlink(missing_ok=True)


if __name__ == "__main__":
    try:
        main(*sys.argv[1:])
    except siltline.Failure as failure:
        sys.exit(str(failure))
