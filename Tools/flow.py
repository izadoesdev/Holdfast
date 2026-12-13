"""Five fresh player builds, each followed by its first and second launch.

Cold means first launch of this build, not an erased OS/Metal cache.
Use --pairs 1 for a quick integration check. The project runner handles staging,
the foreground guard, temporary settings and both launches.
"""
import argparse
from pathlib import Path
import re
import statistics
import subprocess
import sys

root = Path(__file__).resolve().parents[1]
output = root / "Builds" / "Flow"
runner = [sys.executable, "Tools/siltline.py"]


def measure(kind, index):
    suffix = "-read" if kind == "warm" else ""
    log = root / "Logs" / "siltline" / f"scenario-flow{suffix}.log"
    text = log.read_text()
    (output / f"{kind}{index}.log").write_text(text)
    result = next(line for line in text.splitlines() if "FLOW passed " in line)
    return {k: float(v) for k, v in re.findall(r"(\w+)=([\d.]+)", result)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pairs", type=int, default=5)
    args = parser.parse_args()
    output.mkdir(parents=True, exist_ok=True)
    samples = {"cold": [], "warm": []}
    for i in range(args.pairs):
        app = output / f"Siltline{i}.app"
        subprocess.run([*runner, "build", "--release", "--out", app], cwd=root, check=True)
        subprocess.run([*runner, "scenario", "--app", app, "flow"], cwd=root, check=True)
        for kind, rows in samples.items():
            rows.append(measure(kind, i))
    for kind, rows in samples.items():
        for key in rows[0]:
            values = [row[key] for row in rows]
            print(f"{kind} {key}: median {statistics.median(values):.2f} ms, max {max(values):.2f} ms")


if __name__ == "__main__":
    main()
