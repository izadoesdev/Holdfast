"""Stage only the committed-style Unity inputs for windowless CLI builds.

The editor holds an exclusive lock on an open project. Keep its Library, its
unsaved scene and its play state out of the test runner's hands.

While someone plays Siltline, Unity work must not take the cores and GPU the
game needs. Staging waits until the game is in the background, and staging
starts one guard per Mac (`stage.py --guard` runs it in the foreground) that
moves Unity editors and headless players already running, with everything they
start, to background priority while a Siltline window is in front, and back
when it is not. The guard logs to ~/Library/Caches/game.siltline.playguard.
"""
from pathlib import Path
import fcntl
import os
import shutil
import signal
import subprocess
import sys
import time

root = Path(__file__).resolve().parents[1]
stage = root/"Library"/"AlderBuild"
guard_dir = Path.home()/"Library"/"Caches"/"game.siltline.playguard"


def processes():
    """This user's processes: pid -> (parent pid, command)."""
    rows = subprocess.run(["ps", "-xo", "pid=,ppid=,command="], capture_output=True, text=True, timeout=10).stdout
    return {fields[0]: (fields[1], fields[2]) for fields in (line.split(None, 2) for line in rows.splitlines())
            if len(fields) == 3}


def games(table):
    """Siltline windows: players that are not running headless."""
    return {pid for pid, (_, command) in table.items()
            if "/Contents/MacOS/Siltline" in command and "-batchmode" not in command}


def playing(table=None):
    """The pid of a Siltline window in front of the player, or None.

    Unity imports, builds and replays take every CPU core and the GPU the game
    needs, so staging waits while someone is actually playing (the game is the
    frontmost app). A game left open in the background does not hold anything up.
    """
    try:
        windows = games(table or processes())
        if not windows:
            return None
        front = subprocess.run(["lsappinfo", "front"], capture_output=True, text=True, timeout=10).stdout.strip()
        info = subprocess.run(["lsappinfo", "info", "-only", "pid", front], capture_output=True, text=True, timeout=10).stdout
        pid = "".join(ch for ch in info.split("=")[-1] if ch.isdigit())
        return pid if pid in windows else None
    except (OSError, subprocess.SubprocessError):
        return None


def tree(roots, table):
    """The roots that are still running and all their descendants."""
    found = set(roots) & table.keys()
    while True:
        more = {pid for pid, (parent, _) in table.items() if parent in found} - found
        if not more:
            return found
        found |= more


def heavy(command):
    """Unity editors and headless players: the work that competes with the game."""
    return "/Unity.app/Contents/MacOS/Unity" in command or \
        ("/Contents/MacOS/Siltline" in command and "-batchmode" in command)


def started(pids):
    """Seconds each process has been running, from ps etime ([[dd-]hh:]mm:ss)."""
    if not pids:
        return {}
    rows = subprocess.run(["ps", "-o", "pid=,etime=", "-p", ",".join(pids)],
                          capture_output=True, text=True, timeout=10).stdout
    ages = {}
    for line in rows.splitlines():
        pid, etime = line.split()
        days, _, clock = etime.rpartition("-")
        seconds = 0
        for part in clock.split(":"):
            seconds = seconds*60+int(part)
        ages[pid] = seconds+int(days or 0)*86400
    return ages


def guard():
    """Keep Unity work from starving the game and each other.

    While a Siltline window is in front, every Unity editor and headless player
    runs at background priority. Otherwise the oldest SLOTS runs (default 3,
    env SILTLINE_UNITY_SLOTS when the guard starts) run at full speed and later
    ones wait at background priority, moving up as slots free: a dozen agents
    importing at once left each compiler a fraction of a core.

    Background priority keeps a process on the efficiency cores and throttles its
    disk use. Processes inherit it, so compilers and shader workers a build starts
    later follow their editor; ones already running are moved with it.
    """
    slots = max(1, int(os.environ.get("SILTLINE_UNITY_SLOTS", "3")))
    guard_dir.mkdir(parents=True, exist_ok=True)
    lock = open(guard_dir/"lock", "w")
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except OSError:
        return  # another guard is running
    signal.signal(signal.SIGTERM, lambda *_: sys.exit(0))
    demoted, active = set(), time.monotonic()

    def note(message):
        print(time.strftime("%Y-%m-%d %H:%M:%S"), message, flush=True)

    def apply(flag, pids):
        return {pid for pid in pids
                if subprocess.run(["taskpolicy", flag, "-p", pid], capture_output=True).returncode == 0}

    note(f"guard started (pid {os.getpid()})")
    try:
        # Quit after half an hour without a game or any Unity work.
        while time.monotonic()-active < 1800:
            try:
                table = processes()
            except (OSError, subprocess.SubprocessError):
                time.sleep(5)
                continue
            demoted &= table.keys()
            heavies = {pid for pid, (_, command) in table.items() if heavy(command)}
            work = tree(heavies, table)
            game = playing(table)
            if work or games(table):
                active = time.monotonic()
            # A run is a heavy process with no heavy ancestor (an editor, not its shader workers).
            def ancestors(pid):
                while pid in table and table[pid][0] not in ("0", "1", pid):
                    pid = table[pid][0]
                    yield pid
            runs = [pid for pid in heavies if not any(a in heavies for a in ancestors(pid))]
            try:
                ages = started(runs)
            except (OSError, subprocess.SubprocessError, ValueError):
                ages = {}
            runs.sort(key=lambda pid: -ages.get(pid, 0))
            waiting = runs[slots:]
            held = work if game else tree(waiting, table)
            moved = apply("-b", held-demoted)
            back = apply("-B", tree(demoted, table)-held)
            demoted = (demoted|moved)-back
            if moved or back:
                why = f"Siltline {game} in front" if game else f"{len(runs)} Unity runs for {slots} slots"
                note(f"{why}: {len(moved)} processes to background priority, {len(back)} back to normal")
            time.sleep(2)
    finally:
        if demoted:
            apply("-B", tree(demoted, processes()))
        note("guard stopped")


def start_guard():
    """Start the play guard in its own session unless one is running."""
    try:
        guard_dir.mkdir(parents=True, exist_ok=True)
        with open(guard_dir/"lock", "w") as probe:
            fcntl.flock(probe, fcntl.LOCK_EX | fcntl.LOCK_NB)
        with open(guard_dir/"guard.log", "a") as log:
            subprocess.Popen([sys.executable, str(Path(__file__).resolve()), "--guard"], cwd=root,
                             stdin=subprocess.DEVNULL, stdout=log, stderr=log, start_new_session=True)
    except OSError:
        pass  # a guard holds the lock, or this shell cannot write the cache folder


def main():
    if "--guard" in sys.argv:
        guard()
        return
    if "--import-meta" in sys.argv:
        # Keep GUIDs generated by the windowless editor for newly baked assets.
        # Never replace a local importer's settings or resurrect deleted assets.
        for src in (stage/"Assets").rglob("*.meta"):
            dst = root/src.relative_to(stage)
            if not dst.exists() and dst.with_suffix("").is_file():
                shutil.copy2(src, dst)
                print("Imported", dst.relative_to(root))
        return
    if os.environ.get("SILTLINE_IGNORE_PLAY") != "1" and playing():
        print("Siltline is being played (its window is in front): waiting until it is closed or in the background "
              "before staging Unity work. SILTLINE_IGNORE_PLAY=1 skips the wait.", flush=True)
        while playing():
            time.sleep(15)
    start_guard()
    for folder in ("Assets", "Packages", "ProjectSettings"):
        source = root/folder
        dest = stage/folder
        for src in source.rglob("*"):
            if not src.is_file() or src.name.startswith("."):
                continue
            dst = dest/src.relative_to(source)
            if dst.exists() and dst.stat().st_mtime_ns == src.stat().st_mtime_ns and dst.stat().st_size == src.stat().st_size:
                continue
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src, dst)
    print(f"Unity build inputs: {stage}")


if __name__ == "__main__":
    main()
