"""python3 -B Tools/bench_stage.py — local staging only, no Unity or players."""
from pathlib import Path
import shutil
from statistics import median
import subprocess
import tempfile
from time import perf_counter
from types import ModuleType

import siltline


def measure(action, expected):
    start = perf_counter()
    result = action()
    elapsed = (perf_counter()-start)*1000
    if result != expected:
        raise RuntimeError(f"expected {expected}, got {result}")
    return elapsed


def stats(samples):
    return f"{median(samples):.2f}/{max(samples):.2f}"


def benchmark(tool, label, root, count):
    tool.ROOT, tool.STAGE = root, root/label
    cold = measure(tool.stage, (count, 0))
    warm = [measure(tool.stage, (0, 0)) for _ in range(20)]
    changed = []
    src = next((root/"Assets").rglob("*.cs"))
    initial = src.read_bytes()
    for i in range(10):
        src.write_bytes(initial + b"\n"*(i%2 == 0))
        changed.append(measure(tool.stage, (1, 0)))

    flags = [a for args in tool.SCENARIOS.values() for a in args if a != "-batchmode"]
    dll = root/"Contents/Resources/Data/Managed/Assembly-CSharp.dll"
    dll.parent.mkdir(parents=True, exist_ok=True)
    dll.write_bytes(" ".join(flags).encode("utf-16-le") + bytes(2**20))

    def lookup():
        if hasattr(tool, "player_knows"):
            return all(tool.player_knows(root, flag) for flag in flags)
        return not tool.missing_scenarios(root, tool.SCENARIOS)

    scenarios = [measure(lookup, True) for _ in range(10)]
    print(f"{label}: cold {cold:.2f}, warm {stats(warm)}, changed {stats(changed)}, "
          f"{len(flags)} flags {stats(scenarios)}")


if __name__ == "__main__":
    baseline = ModuleType("baseline")
    baseline.__file__ = siltline.__file__
    source = subprocess.check_output(["git", "show", "9fb7472:Tools/siltline.py"], cwd=siltline.ROOT)
    exec(compile(source, baseline.__file__, "exec"), vars(baseline))
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        for folder in siltline.INPUTS:
            shutil.copytree(siltline.ROOT/folder, root/folder)
        count = sum(p.is_file() and not p.name.startswith(".") for p in root.rglob("*"))
        print(f"{count} files; ms, empty stage x1 then median/max warm x20, changed x10, lookup x10")
        benchmark(baseline, "9fb7472", root, count)
        benchmark(siltline, "current", root, count)
