"""Time staging fixtures by default. --loop and --mac launch guarded batch editors."""
import argparse
import os
from pathlib import Path
import shutil
from statistics import median
import subprocess
import sys
import tempfile
from time import perf_counter, time_ns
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


def stage_fixture():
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


def verify_staged_materials():
    """A warm check should not cause the next one to restage the same art."""
    for material in (siltline.ROOT/"Assets/Resources/Field").rglob("*.mat"):
        relative = material.relative_to(siltline.ROOT)
        if not siltline.same_bytes(material, siltline.STAGE/relative):
            raise RuntimeError(f"Editor rewrote {relative} during a repeated check")


def compile_probe(edit=False, undo=False):
    """Count actual Roslyn launches independently of the cache summary."""
    siltline.LOGS = Path(sys.argv[1])
    cold = not (siltline.LOGS/"compile").exists()
    if edit:
        # Exercise a real internal call from the editor with all project
        # scripts present, without writing to Assets or staging a change.
        game, tools = siltline.assembly_sources()
        source = siltline.LOGS/"Edit.cs"
        prior = siltline.LOGS/"Previous.cs"
        consumer = siltline.LOGS/"Consumer.cs"
        body = prior.read_text() if undo else f"internal class EditProbe {{ internal static long Read() => {time_ns()}L; }}"
        if source.exists():
            prior.write_bytes(source.read_bytes())
        source.write_text(body)
        consumer.write_text("class EditorProbe { long Run() => EditProbe.Read(); }")
        siltline.assembly_sources = lambda: (game+[source], tools+[consumer])
    launches = 0

    def observe(event, args):
        nonlocal launches
        if event == "subprocess.Popen" and any(str(a).endswith("/csc.dll") for a in args[1]):
            launches += 1

    sys.addaudithook(observe)
    if siltline.main(["compile"]):
        raise SystemExit(1)
    print(f"Roslyn launches {launches}")
    if cold and launches != 3:
        raise RuntimeError("Expected a fresh compiler invocation for each assembly")
    if undo and launches:
        raise RuntimeError("Undo unexpectedly launched a compiler")


def time_cli(args, repeats, hit, **kwargs):
    samples = []
    for i in range(repeats+1):
        start = perf_counter()
        result = subprocess.run([sys.executable, "-B", *args], stdout=subprocess.PIPE,
                                stderr=subprocess.STDOUT, text=True, **kwargs)
        elapsed = (perf_counter()-start)*1000
        print(f"{elapsed:.2f} ms  {result.stdout.strip()}", flush=True)
        result.check_returncode()
        if i and hit not in result.stdout.splitlines()[-1]:
            raise RuntimeError(f"Expected {hit!r} on repeat. Check inputs before timing again.")
        samples.append(elapsed)
    print(f"First {samples[0]:.2f} ms, repeat median/max {stats(samples[1:])} ms (n={repeats})", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--compile", action="store_true", help="use real editor settings and isolated DLLs")
    mode.add_argument("--edits", action="store_true", help="time method edits, undo and redo with real project scripts")
    mode.add_argument("--loop", action="store_true", help="run real checks, rebuild a Mono player and verify reuse")
    mode.add_argument("--mac", action="store_true", help="build and package only under Builds/ToolBenchmark")
    args = parser.parse_args()
    if args.compile or args.edits:
        logs = siltline.ROOT/"Logs"/"ToolBenchmark"
        logs.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=logs) as folder:
            time_cli(["-c", f"import bench_stage; bench_stage.compile_probe({args.edits})", folder],
                     4 if args.edits else 12, "Roslyn launches 2" if args.edits else "Roslyn launches 0",
                     cwd=Path(__file__).resolve().parent)
            if args.edits:
                print("Alternating undo and redo", flush=True)
                time_cli(["-c", "import bench_stage; bench_stage.compile_probe(edit=True, undo=True)", folder],
                         6, "Roslyn launches 0", cwd=Path(__file__).resolve().parent)
    elif args.loop:
        env = dict(os.environ, SILTLINE_PRIORITY="1")
        app = siltline.ROOT/"Builds"/"QuickChecks"/"Siltline.app"
        names = "SpatialAudio,Roster,Infantry"
        build = [siltline.__file__, "build", "--out", str(app)]
        checks = ["--check", "Art,"+names]
        time_cli([siltline.__file__, "check", names], 2, "field checks passed", env=env)
        verify_staged_materials()
        subprocess.run([sys.executable, "-B", *build, "--force", *checks], check=True, env=env)
        time_cli([*build, "--reuse"], 12, "reused ", env=env)
        time_cli([*build, "--reuse", *checks], 1, "reused ", env=env)
        subprocess.run(["codesign", "--verify", "--deep", "--strict", app], check=True)
    elif args.mac:
        env = dict(os.environ, SILTLINE_RELEASE_FOLDER="ToolBenchmark", SILTLINE_PRIORITY="1")
        for command in (["build", "--release", "--platform", "mac"], ["package", "mac"]):
            time_cli([siltline.__file__, *command, "--reuse"], 7, "reused ", env=env, cwd=siltline.ROOT)
    else:
        stage_fixture()
