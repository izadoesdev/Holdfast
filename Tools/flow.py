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
    results = [line.partition("FLOW passed ")[2] for line in text.splitlines() if "FLOW passed " in line]
    if len(results) != 1:
        raise ValueError(f"Expected one FLOW result in {log}, found {len(results)}")
    # FlowScenario.Start writes the entire phase name followed by an invariant F2 value.
    rest = results[0].strip()
    timings = {}
    while rest:
        pair = re.match(r"(\w+(?: \w+)*)=(\d+\.\d{2})(?: |$)", rest)
        if not pair or pair[1] in timings:
            raise ValueError(f"Invalid or duplicate FLOW timing in {log}: {rest}")
        timings[pair[1]] = float(pair[2])
        rest = rest[pair.end():]
    if not {"menu", "battle"} <= timings.keys():
        raise ValueError(f"Missing menu or battle timing in {log}")
    return timings


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pairs", type=int, default=5)
    args = parser.parse_args()
    if args.pairs < 1:
        parser.error("--pairs must be positive")
    output.mkdir(parents=True, exist_ok=True)
    samples = {"cold": [], "warm": []}
    for i in range(args.pairs):
        app = output / f"Siltline{i}.app"
        subprocess.run([*runner, "build", "--release", "--out", app], cwd=root, check=True)
        subprocess.run([*runner, "scenario", "--app", app, "flow"], cwd=root, check=True)
        for kind, rows in samples.items():
            sample = measure(kind, i)
            if samples["cold"] and sample.keys() != samples["cold"][0].keys():
                raise ValueError(f"FLOW phases changed in {kind} launch {i}")
            rows.append(sample)
    for kind, rows in samples.items():
        for key in rows[0]:
            values = [row[key] for row in rows]
            print(f"{kind} {key}: median {statistics.median(values):.2f} ms, max {max(values):.2f} ms")


if __name__ == "__main__":
    main()
