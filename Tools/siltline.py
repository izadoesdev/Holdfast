#!/usr/bin/env python3
"""One command for Siltline's test loop: compile, check, build, scenario, play.

    python3 Tools/siltline.py compile              # C# errors in seconds, no Unity
    python3 Tools/siltline.py check [Battle,Soak]  # editor field checks (all by default)
    python3 Tools/siltline.py watch Art,SpatialAudio # repeat focused checks on C# saves
    python3 Tools/siltline.py build [--release]    # Mono check player, or the IL2CPP player Play opens
    python3 Tools/siltline.py build --check Art,Battle --scenarios smoke,dispatch
    python3 Tools/siltline.py scenario camera zoom # headless player scenarios on the check player
    python3 Tools/siltline.py play                 # open the release player

Every command prints one summary line and exits non-zero on failure. Logs go to
Logs/siltline/<command>.log. Unity and players run at nice 12, wait while a
game window is the frontmost app, and run under the play guard. A timeout
or Ctrl-C stops everything the command started and nothing else.

Unity holds an exclusive lock on an open project, so Unity work runs on a
staged copy of Assets, Packages and ProjectSettings in Library/AlderBuild.
Windows and Web builds keep separate stages in Library/WindowsBuild and
Library/WebBuild. Each costs disk and a first import per checkout, but switching
back keeps imports warm. Changed code still needs a new player build.
"""
from contextlib import contextmanager, nullcontext, ExitStack
from copy import copy
from datetime import datetime
from pathlib import Path
import argparse
import fcntl
import glob
import hashlib
import json
import os
import plistlib
import re
import select
import shutil
import signal
import stat
import struct
import subprocess
import sys
import tempfile
import time
import zipfile

ROOT = Path(__file__).resolve().parents[1]
STAGE = ROOT/"Library"/"AlderBuild"
LOGS = ROOT/"Logs"/"siltline"
CHECK_APP = ROOT/"Builds"/"Check"/"Holdfast.app"
RELEASE_APP = ROOT/"Builds"/"Local"/"Holdfast.app"
PLATFORMS = ROOT/"Builds"/os.environ.get("SILTLINE_RELEASE_FOLDER","Platforms")
TARGETS = {"mac": ("StandaloneOSX", "Mac/Siltline.app"),
           "windows": ("StandaloneWindows64", "Windows/Siltline.exe"),
           "web": ("WebGL", "Web")}
GUARD_DIR = Path.home()/"Library"/"Caches"/"game.siltline.playguard"
INPUTS = ("Assets", "Packages", "ProjectSettings")
NICE = ["nice", "-n", "12"]
STAMP = re.compile(r"^\S+Z\|0x[0-9a-f]+\|")

# Headless player scenarios: name -> player arguments. Some exist only on
# branches being merged (casualties, flank, fleet, load, units); a player whose
# code lacks a scenario's flag is refused rather than run, since today's player
# ignores an unknown -check-* flag and would report the plain smoke test passed.
SCENARIOS = {name: ["-batchmode", "-siltline-smoke", f"-check-{name}"] for name in (
    "updates", "lan", "adapt", "armour", "base", "battle", "battle-redsalt", "battle-fallujah", "masons", "buildings", "camera", "casualties", "closeup", "contacts", "convoy", "daylight", "depot", "docks", "enemy",
    "fortification", "fire", "destruction", "flank", "fleet", "free", "houses", "inside", "load", "load-redsalt", "frame-cost", "chip", "mixed", "drone", "landing", "mortar", "overview", "placement", "poses", "raid",
    "service", "session", "redsalt", "foundry", "soak", "shaders", "squad", "suppress", "cross", "entry", "storm", "cards", "plates", "trench", "terrain", "units", "views", "orders", "zoom", "menus", "training", "flow", "towns", "wreck", "distant", "radio", "dispatch", "broken")}
SCENARIOS["plates"].append("-capture-detail")
SCENARIOS["smoke"] = ["-batchmode", "-siltline-smoke"]
# Windowed: they need a real swap chain, so they open a window.
WINDOWED = {"bench": ["-siltline-bench"], "hitch": ["-siltline-hitch"]}
# Fresh process state is part of startup, persistence, input and timing checks.
ISOLATED = {"updates", "lan", "armour", "battle", "battle-redsalt", "battle-fallujah", "masons", "daylight", "views", "orders", "flow", "free", "towns", "menus", "training", "redsalt", "foundry", "session", "load", "load-redsalt", "frame-cost", "chip", "soak", "shaders", "suppress", "cross", "entry", "storm", "cards", "plates", "overview", "distant", "radio", "mortar", *WINDOWED}
BATCH_FLAG = "-siltline-scenarios"
SILENT_PLAYER = "Test audio output muted"
SCENARIO_TIMEOUT = 900
SCENARIO_LINES = re.compile(r"passed|FAILED|Exception|BENCH|Bench complete|hitch", re.I)


class Failure(Exception):
    """A step failed; the message says what and where to look."""


class RunTimeout(Failure):
    """The current check did not finish in time."""


def say(message):
    print(message, flush=True)


def seconds(span):
    if span < 1:
        return f"{span*1000:.0f}ms"
    return f"{span:.1f}s" if span < 60 else f"{int(span//60)}m{int(span % 60):02d}s"


# ---------------------------------------------------------------- play safety

def processes(pid=None):
    """One process or this user's process tree: pid -> (parent pid, command)."""
    scope = ["-p", pid, "-o"] if pid else ["-xo"]
    rows = subprocess.run(["ps", *scope, "pid=,ppid=,command="], capture_output=True, text=True, timeout=10).stdout
    return {fields[0]: (fields[1], fields[2]) for fields in (line.split(None, 2) for line in rows.splitlines())
            if len(fields) == 3}


def is_game(command):
    # The previous local build may still be in play during a Holdfast build.
    return "/Contents/MacOS/Holdfast" in command or "/Contents/MacOS/Siltline" in command


def games(table):
    """game windows: players that are not running headless."""
    return {pid for pid, (_, command) in table.items()
            if is_game(command) and "-batchmode" not in command}


def playing(table=None):
    """The pid of a game window that is the frontmost app, or None.

    Unity imports, builds and players take every core and the GPU the game
    needs, so work waits while someone is actually playing. A game left open in
    the background does not hold anything up.
    """
    try:
        # The guard already needs the full tree. A one-off check only needs
        # the front app's command line, including any -batchmode flag.
        windows = games(table) if table is not None else None
        if windows is not None and not windows:
            return None
        front = subprocess.run(["lsappinfo", "front"], capture_output=True, text=True, timeout=10).stdout.strip()
        info = subprocess.run(["lsappinfo", "info", "-only", "pid", front], capture_output=True, text=True, timeout=10).stdout
        pid = "".join(ch for ch in info.split("=")[-1] if ch.isdigit())
        if not pid:
            return None
        if windows is None:
            windows = games(processes(pid) or processes())
        return pid if pid in windows else None
    except (OSError, subprocess.SubprocessError):
        return None


def play_blocks_launch():
    return os.environ.get("SILTLINE_IGNORE_PLAY") != "1" and playing()


def wait_until_not_playing():
    if not play_blocks_launch():
        return
    say("The game is being played (its window is in front): waiting until it is closed or in the background. "
        "SILTLINE_IGNORE_PLAY=1 skips the wait.")
    while True:
        wait_for_focus_change()
        if not playing():
            return


def wait_for_focus_change():
    """A notification only wakes the guard. Always recheck the foreground app."""
    try:
        with subprocess.Popen(["lsappinfo", "listen", "+becameFrontmost", "front", "wait", "30"],
                              stdout=subprocess.PIPE, stderr=subprocess.DEVNULL) as listener:
            try:
                # Subscribe before rechecking focus to cover switches during
                # startup. The initial front app ASN acknowledges registration.
                pipe = listener.stdout
                if select.select([pipe], [], [], 1)[0] and pipe.read1().startswith(b"ASN:"):
                    if not playing():
                        return
                    if not select.select([pipe], [], [], 15)[0] or pipe.read1():
                        return
            finally:
                if listener.poll() is None:
                    listener.terminate()
    except OSError:
        pass
    # A missing listener or early EOF must not spin or release the guard.
    time.sleep(2)


def idle_seconds():
    """Seconds since the last keyboard, mouse or trackpad input on this Mac."""
    try:
        out = subprocess.run(["ioreg", "-c", "IOHIDSystem"], capture_output=True, text=True, timeout=10).stdout
        line = next(l for l in out.splitlines() if "HIDIdleTime" in l)
        return int(line.split()[-1]) / 1e9
    except (OSError, subprocess.SubprocessError, StopIteration, ValueError):
        return 0.0


def can_open_window():
    """A player takes focus and can hang on a sleeping display."""
    if os.environ.get("SILTLINE_ALLOW_WINDOW") == "1":
        return True
    front = subprocess.run(["lsappinfo", "info", "-only", "name", subprocess.run(
        ["lsappinfo", "front"], capture_output=True, text=True, timeout=10).stdout.strip()],
        capture_output=True, text=True, timeout=10).stdout
    return idle_seconds() >= 300 and "loginwindow" not in front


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
        (is_game(command) and "-batchmode" in command)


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


def unity_slots():
    return max(1, int(os.environ.get("SILTLINE_UNITY_SLOTS", "3")))


@contextmanager
def unity_slot(count=1, *, windowed=False):
    """Reserve all seats together. Recheck focus and idle time on admission,
    releasing every lock before waiting for slots, the game or the user."""
    GUARD_DIR.mkdir(parents=True, exist_ok=True)
    slots = unity_slots()
    waiting = announced = False
    while True:
        needed = min(slots, count)
        with ExitStack() as locks:
            for i in range(slots):
                slot = locks.enter_context((GUARD_DIR/f"slot-{i}").open("a"))
                try:
                    fcntl.flock(slot, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    continue
                needed -= 1
                if not needed:
                    break
            if not needed:
                blocked = play_blocks_launch()
                if not blocked and (not windowed or can_open_window()):
                    start_guard()
                    yield
                    return
        if needed:
            if not waiting:
                say(f"Waiting for {min(slots, count)} of {slots} Unity slots")
                waiting = True
            time.sleep(.25)
        elif blocked:
            wait_until_not_playing()
        else:
            if not announced:
                say("A windowed scenario takes focus: waiting until the Mac has been idle for 5 minutes "
                    "(and the screen is unlocked). SILTLINE_ALLOW_WINDOW=1 skips the wait.")
                announced = True
            time.sleep(20)


def waiting_runs(runs, table, slots):
    """Keep a LAN check together when it reserved the entire pool."""
    waiting = runs[slots:]
    if not waiting:
        return waiting
    parent = table[runs[0]][0]

    def peer(pid):
        owner, command = table[pid]
        return owner == parent and "-check-lan" in command.split()

    # unity_slot grants an oversized lobby all slots exclusively. One slow
    # seat would hold up every peer, including those already using the slots.
    if parent not in ("0", "1") and all(peer(pid) for pid in runs[:slots]):
        return [pid for pid in waiting if not peer(pid)]
    return waiting


def guard():
    """Keep Unity work from starving the game and each other.

    While a game window is in front, every Unity editor and headless player
    runs at background priority. Otherwise the oldest SLOTS runs (default 3,
    env SILTLINE_UNITY_SLOTS when the guard starts) run at full speed and later
    ones wait at background priority, moving up as slots free: a dozen agents
    importing at once left each compiler a fraction of a core.

    Background priority keeps a process on the efficiency cores and throttles its
    disk use. Processes inherit it, so compilers and shader workers a build starts
    later follow their editor; ones already running are moved with it.
    """
    slots = unity_slots()
    GUARD_DIR.mkdir(parents=True, exist_ok=True)
    lock = open(GUARD_DIR/"lock", "w")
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
            # Integration runs (SILTLINE_PRIORITY=1) take a slot first: a
            # budget measured on the efficiency cores is not a measurement.
            runs.sort(key=lambda pid: ("-siltline-priority" not in table[pid][1], -ages.get(pid, 0)))
            waiting = waiting_runs(runs, table, slots)
            held = work if game else tree(waiting, table)
            moved = apply("-b", held-demoted)
            back = apply("-B", tree(demoted, table)-held)
            demoted = (demoted|moved)-back
            if moved or back:
                why = f"game {game} in front" if game else f"{len(runs)} Unity runs for {slots} slots"
                note(f"{why}: {len(moved)} processes to background priority, {len(back)} back to normal")
            time.sleep(2)
    finally:
        if demoted:
            apply("-B", tree(demoted, processes()))
        note("guard stopped")


def start_guard():
    """Start the play guard in its own session unless one is running."""
    try:
        GUARD_DIR.mkdir(parents=True, exist_ok=True)
        with open(GUARD_DIR/"lock", "w") as probe:
            fcntl.flock(probe, fcntl.LOCK_EX | fcntl.LOCK_NB)
        with open(GUARD_DIR/"guard.log", "a") as log:
            subprocess.Popen([sys.executable, str(Path(__file__).resolve()), "guard"], cwd=ROOT,
                             stdin=subprocess.DEVNULL, stdout=log, stderr=log, start_new_session=True)
    except OSError:
        pass  # a guard holds the lock, or this shell cannot write the cache folder


# ------------------------------------------------------------------- staging

def input_directories(root, folders=INPUTS):
    """Staging, release verification and watch follow the same saved files."""
    def unreadable(error):
        # An absent input root is normal in a fresh stage. A partial walk
        # would turn an unreadable subtree into a list of deletions.
        if not isinstance(error, FileNotFoundError) or error.filename != str(root/folder):
            raise Failure(f"cannot enumerate project inputs: {error}") from error

    for folder in folders:
        for directory, _, names in os.walk(root/folder, onerror=unreadable):
            yield directory, (name for name in names if not name.startswith("."))


def same_bytes(src, dst):
    # filecmp caches by size and mtime, which can both survive an edit.
    with open(src, "rb") as a, open(dst, "rb") as b:
        while chunk := a.read(256*1024):
            if chunk != b.read(len(chunk)):
                return False
        return not b.read(1)


def stage_file(src, dst, new, previous):
    try:
        old = os.stat(dst)
    except FileNotFoundError:
        old = None
    # On macOS ctime changes even when an editor restores the original mtime.
    if old and old.st_size == new.st_size:
        stamp = [new.st_ino, new.st_ctime_ns, old.st_ino, old.st_ctime_ns]
        if previous == stamp or same_bytes(src, dst):
            return stamp, 0
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    # Keep partial writes outside the Unity input tree, even on interruption.
    fd, pending = tempfile.mkstemp(dir=STAGE)
    os.close(fd)
    try:
        shutil.copy2(src, pending)
        current = os.stat(src)
        if (new.st_ino, new.st_ctime_ns) != (current.st_ino, current.st_ctime_ns):
            raise Failure(f"{src} changed while staging; retry the build")
        if old and old.st_mtime_ns == new.st_mtime_ns:
            os.utime(pending)  # A save can change bytes and restore the old import timestamp.
        os.replace(pending, dst)
    except BaseException:
        Path(pending).unlink(missing_ok=True)
        raise
    old = os.stat(dst)
    return [new.st_ino, new.st_ctime_ns, old.st_ino, old.st_ctime_ns], 1


def untracked_asset(rel):
    # Unity supplies materials and GUIDs. A renamed parent can retain the
    # old spelling in a case-insensitive stage while still naming a saved file.
    return rel.startswith("Assets/") and not rel.endswith((".mat", ".meta")) and not (ROOT/rel).is_file()


def preserve_untracked_assets(sources):
    # Older mirrors can contain retired Resources without a staged.txt entry.
    # Keep them recoverable outside Unity, together with their importer settings.
    spare = None
    for directory, names in input_directories(STAGE, ("Assets",)):
        prefix = os.path.relpath(directory, STAGE)
        for name in names:
            rel = os.path.join(prefix, name)
            if rel in sources or not untracked_asset(rel):
                continue
            if spare is None:
                spare = Path(tempfile.mkdtemp(prefix=STAGE.name+"-untracked-", dir=STAGE.parent))
                say(f"Preserving untracked staged assets at {spare}")
            (spare/rel).parent.mkdir(parents=True, exist_ok=True)
            meta = rel+".meta"
            if meta not in sources and (STAGE/meta).is_file():
                (STAGE/meta).rename(spare/meta)
            (STAGE/rel).rename(spare/rel)


def stage():
    """Mirror the saved Unity inputs into the staged project.

    Copies new and changed files. A file staged earlier whose source is gone is
    removed, so deletions and renames need no fresh staging copy. Files the
    windowless editor generated itself (baked materials, their .meta GUIDs) were
    never staged, so they stay.
    """
    record = STAGE/"staged.txt"
    before = set(record.read_text().splitlines()) if record.exists() else set()
    cache = STAGE/"staged-stats.json"
    try:
        previous = json.loads(cache.read_bytes())
    except (FileNotFoundError, ValueError):
        previous = {}
    sources = {}
    for directory, files in input_directories(ROOT):
        prefix = os.path.relpath(directory, ROOT)
        for name in files:
            src = os.path.join(directory, name)
            new = os.stat(src)
            if stat.S_ISREG(new.st_mode):
                sources[os.path.join(prefix, name)] = src, new

    # Claim additions before the first copy. After an interruption every
    # possible leftover is still ours, even if its source has since gone.
    if not before.issuperset(sources) or not record.exists():
        STAGE.mkdir(parents=True, exist_ok=True)
        save_key(record, "\n".join(sorted(before | sources.keys())))
    # On a case-insensitive volume a case-only rename aliases the old path.
    gone = before-sources.keys()
    for rel in gone:
        (STAGE/rel).unlink(missing_ok=True)
    preserve_untracked_assets(sources)
    now, copied = {}, 0
    for rel, (src, new) in sources.items():
        now[rel], changed = stage_file(src, os.path.join(STAGE, rel), new, previous.get(rel))
        copied += changed
    if gone:
        save_key(record, "\n".join(sorted(now)))
    if previous != now:
        cache.write_bytes(json.dumps(now).encode())
    return copied, len(gone)


def import_meta():
    """Keep GUIDs the windowless editor generated for newly baked assets.

    Never replace a local importer's settings or resurrect deleted assets.
    """
    for src in (STAGE/"Assets").rglob("*.meta"):
        dst = ROOT/src.relative_to(STAGE)
        if not dst.exists() and dst.with_suffix("").is_file():
            shutil.copy2(src, dst)
            say(f"Imported {dst.relative_to(ROOT)}")


def prepare():
    """Only reuse this checkout's own imports under its stage lock."""
    wait_until_not_playing()
    start_guard()
    require_closed_stage()
    clock = time.monotonic()
    copied, removed = stage()
    return f"staged {copied} changed, {removed} removed in {seconds(time.monotonic()-clock)}"


class StageLock:
    """One siltline command at a time per staged project (Unity locks it)."""

    def __init__(self, what):
        self.what = what

    def __enter__(self):
        STAGE.mkdir(parents=True, exist_ok=True)
        self.file = open(STAGE.parent/"siltline.lock", "a+")
        try:
            fcntl.flock(self.file, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            self.file.seek(0)
            owner = self.file.read().strip() or "unknown"
            if owner.startswith("watch,"):
                # Ask the watcher to yield after its current run. Never
                # signal a process by a potentially stale PID in the lock.
                os.utime(self.file.fileno())
            say(f"Waiting for another siltline command on this checkout ({owner})")
            fcntl.flock(self.file, fcntl.LOCK_EX)
        self.file.seek(0)
        self.file.truncate()
        self.file.write(f"{self.what}, pid {os.getpid()}")
        self.file.flush()
        self.started = os.fstat(self.file.fileno()).st_mtime_ns
        return self

    def requested(self):
        return self.started != os.fstat(self.file.fileno()).st_mtime_ns

    def __exit__(self, *_):
        self.file.close()


# --------------------------------------------------------------------- Unity

def editor():
    version = re.search(r"m_EditorVersion: (\S+)", (ROOT/"ProjectSettings"/"ProjectVersion.txt").read_text()).group(1)
    path = Path(f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    if not path.exists():
        raise Failure(f"Unity {version} is not installed at {path.parent.parent.parent}; install it with Unity Hub")
    return path


def require_closed_stage():
    """Fail on another editor before touching its files. A batch editor can
    exit just before its last import worker, particularly after a failed test."""
    deadline = time.monotonic()+5
    while True:
        editors = {pid: command for pid, (_, command) in processes().items()
                   if "/Unity.app/Contents/MacOS/Unity" in command and str(STAGE) in command}
        if not editors:
            return
        if time.monotonic() >= deadline or any("-name AssetImportWorker" not in cmd for cmd in editors.values()):
            raise Failure(f"another Unity editor has Library/{STAGE.name} open (pid "
                          + ", ".join(editors) + "); wait for it or quit it")
        time.sleep(.1)


FIELD_FAILURE = re.compile(r"^[ \t]*(?:(?!Licens(?:e|ing) )\w+ FAILED:|"
                           r"(?:[\w.]+Exception: )?(?:Field check failed:|No field check named |Siltline build refused)).*", re.M)
LICENSE_FAILURE = re.compile(r"No valid Unity Editor license|License is not active|"
                             r"[Ll]icense (activation|validation) failed")
DIAGNOSES = (
    (re.compile(r"another Unity instance is running|Multiple Unity instances cannot open the same project"),
     "another Unity editor has Library/AlderBuild open"),
    (re.compile(r"Scripts have compiler errors|error CS\d{4}"), "C# compile errors (listed above)"),
)


def diagnose(log_text):
    failure = FIELD_FAILURE.search(log_text)
    if failure:
        return failure.group().strip()[:300]
    for pattern, meaning in DIAGNOSES:
        if pattern.search(log_text):
            return meaning
    if LICENSE_FAILURE.search(log_text.rpartition("Initial Refresh End")[2]):
        return "Unity could not get a license: sign in to Unity Hub and check `unity license`"
    return None


def run_logged(command, *args, reserved=False, **kwargs):
    with nullcontext() if reserved else unity_slot(windowed="-batchmode" not in command):
        if "-check-flow" in command:
            command = [*command, "-flow-start-ms", str(time.time_ns()//1_000_000)]
        return _run_logged(command, *args, **kwargs)


def _run_logged(command, log, timeout, show, done=None, grace=60, progress=None, watch=None, env=None, cancel=None):
    """Run a command at nice 12, following its log, and return (exit code, log text).

    Prints the log lines `show` matches while it runs. Once a line matches
    `done` the work is over and only shutdown is left: after `grace` seconds
    the process is stopped and the exit code is None. (Unity 6000.7 can hang
    for minutes freeing memory at exit after a cold import.) On timeout or
    Ctrl-C everything it started is stopped.
    """
    log.parent.mkdir(parents=True, exist_ok=True)
    log.unlink(missing_ok=True)
    process = subprocess.Popen(NICE+command+WORKERS, stdin=subprocess.PIPE if watch else subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                               stderr=subprocess.DEVNULL, start_new_session=True, env=env)
    deadline, offset, partial, text = time.monotonic()+timeout, 0, "", []
    helpers = {}  # helpers: pid -> command, so a reused pid is never signalled
    finished = None

    def follow(final=False):
        nonlocal offset, partial, finished, deadline
        try:
            with open(log, errors="replace") as handle:
                handle.seek(offset)
                chunk = handle.read()
                offset = handle.tell()
        except FileNotFoundError:
            return
        lines = (partial+chunk).split("\n")
        partial = lines.pop()
        if final and partial:
            lines.append(partial)
        for line in lines:
            line = STAMP.sub("", line)
            text.append(line)
            if show.search(line):
                say("  "+line.strip()[:300])
            if done and finished is None and done.search(line):
                finished = time.monotonic()
            if progress and progress.fullmatch(line):
                deadline = time.monotonic()+timeout

    next_scan = 0
    try:
        while process.poll() is None:
            if cancel and cancel.is_set():
                raise Failure("LAN session cancelled")
            try:  # remember every helper it starts; some leave its process group
                if time.monotonic() >= next_scan:
                    next_scan = time.monotonic()+2
                    table = processes()
                    root = str(process.pid)
                    helpers.update({pid: table[pid][1] for pid in tree(set(helpers) | {root}, table) - {root}
                                    if pid not in helpers})
            except (OSError, subprocess.SubprocessError):
                pass
            follow()
            if finished and time.monotonic() > finished+grace:
                say(f"  (stopped after {grace:.0f} s stuck in shutdown; the work had finished)")
                stop(process, helpers)
                follow(final=True)
                return None, "\n".join(text)
            if time.monotonic() > deadline:
                raise RunTimeout(f"timed out after {seconds(timeout)}; see {log.relative_to(ROOT)}")
            if watch and not process.stdin.closed:
                watch.poll(process.stdin, log, text)
                continue
            # End short headless runs promptly while keeping the same log and
            # helper discovery cadence during a long build.
            try:
                process.wait(timeout=0.5)
            except subprocess.TimeoutExpired:
                pass
    except KeyboardInterrupt:
        stop(process, helpers)
        raise Failure("interrupted; everything it started was stopped")
    except Exception:
        stop(process, helpers)
        follow(final=True)
        raise
    finally:
        if watch and process.stdin:
            process.stdin.close()
    follow(final=True)
    stop(process, helpers)  # helpers that outlived it
    return process.returncode, "\n".join(text)


def stop(process, helpers):
    """Stop a process and every helper it started: TERM, then KILL.

    Only processes seen descending from it, still running the same command,
    are signalled; nothing else is touched.
    """
    def alive():
        table = processes()
        return [pid for pid, command in helpers.items() if pid in table and table[pid][1] == command]

    for sig, grace in ((signal.SIGTERM, 15), (signal.SIGKILL, 5)):
        if process.poll() is not None and not alive():
            return
        if process.poll() is None:
            process.send_signal(sig)
        for pid in alive():
            try:
                os.kill(int(pid), sig)
            except ProcessLookupError:
                pass
        limit = time.monotonic()+grace
        while time.monotonic() < limit and (process.poll() is None or alive()):
            time.sleep(0.5)


# The lead's integration runs pass a marker Unity ignores and the guard ranks first.
PRIORITY = ["-siltline-priority"] if os.environ.get("SILTLINE_PRIORITY") == "1" else []
# With the lid closed a Mac under full load overheats and goes to sleep. SILTLINE_WORKERS=6 keeps
# every editor and player below that.
WORKERS = ["-job-worker-count", os.environ["SILTLINE_WORKERS"]] if os.environ.get("SILTLINE_WORKERS") else []


def revision():
    try:
        return subprocess.check_output(
            ["git", "describe", "--always", "--dirty", "--abbrev=40", "--exclude=*"],
            cwd=ROOT, text=True, stderr=subprocess.DEVNULL).strip()
    except (OSError, subprocess.CalledProcessError):
        return "unknown"  # A source export can still run and replay offline.


def unity(method, args, log_name, timeout, show, watch=None):
    """Run a static editor method in a windowless editor on the staged project."""
    log = LOGS/f"{log_name}.log"
    code, text = run_logged([str(editor()), "-batchmode", "-quit", "-nographics", "-timestamps",
                             "-projectPath", str(STAGE), "-logFile", str(log), "-executeMethod", method]+args+PRIORITY,
                            log, timeout, show, done=re.compile(r"Batchmode quit successfully invoked"), watch=watch,
                            env=dict(os.environ, SILTLINE_REVISION=revision()))
    errors = dict.fromkeys(line.strip() for line in text.splitlines() if re.search(r"error CS\d{4}", line))
    if not watch:  # watch already reported each compiler error next to its save
        for line in list(errors)[:30]:
            say("  "+line.replace(str(STAGE)+"/", "")[:300])
    if code not in (0, None):  # None: stopped while hung in shutdown after the method returned
        raise Failure((diagnose(text) or f"Unity exited with {code}")+f"; see {log.relative_to(ROOT)}")
    return text, phases(log)


def phases(log):
    """Where a Unity run's time went, from its -timestamps log."""
    marks = {}
    for line in log.read_text(errors="replace").splitlines():
        stamp = re.match(r"(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d+)Z\|", line)
        if not stamp:
            continue
        at = datetime.fromisoformat(stamp.group(1)).timestamp()
        marks.setdefault("start", at)
        marks["end"] = at
        for key, marker in (("ready", "Initial Refresh End"), ("done", "Batchmode quit successfully invoked")):
            if marker in line:
                marks[key] = at
    if not {"ready", "done"} <= marks.keys():
        return ""
    return (f"editor ready in {seconds(marks['ready']-marks['start'])}, work {seconds(marks['done']-marks['ready'])}, "
            f"exit {seconds(marks['end']-marks['done'])}")


# ------------------------------------------------------------------ commands

def cmd_stage(_):
    with StageLock("stage"):  # never under a running check or build
        return f"{prepare()}: {STAGE}"


CHECK_LINES = re.compile(r"passed in \d+ s|Alder passed|Exception:|"+FIELD_FAILURE.pattern)


def check_names(value):
    names = [name.strip() for name in value.split(",")]
    if any(not name.isidentifier() for name in names) or ("all" in names and names != ["all"]):
        raise argparse.ArgumentTypeError("expected all or comma-separated field check names")
    return names


def verify_checks(names, text, log):
    # A single success in a truncated batch must never certify the other tests.
    passed = re.findall(r"^(\w+) passed in \d+ s:", text, re.M)
    complete = "Alder passed:" in text if names == ["all"] else passed == names
    if FIELD_FAILURE.search(text) or not complete:
        raise Failure(f"{diagnose(text) or 'incomplete field checks'}; see {(LOGS/(log+'.log')).relative_to(ROOT)}")


def run_checks(names, timeout, note):
    args = ["-buildTarget", "StandaloneOSX", "-check", ",".join(names)]
    text, timing = unity("Siltline.Editor.FieldChecks.Run", args, "check", timeout, CHECK_LINES)
    verify_checks(names, text, "check")
    return f"field checks passed ({', '.join(names)}); {timing}; {note}"


def cmd_check(options):
    with StageLock("check"):
        return run_checks(options.names, options.timeout, prepare())


def digest(path):
    result = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024*1024), b""):
            result.update(block)
    return result.hexdigest()


def fingerprint(entries):
    return hashlib.sha256(json.dumps(entries, sort_keys=True).encode()).hexdigest()


class ReleaseDigests:
    """Local to one locked command. File identity survives moving a player directory."""

    def __init__(self, path=None):
        self.path = path or STAGE/"release-digests.json"
        self.operation = "compile" if path else "release verification"
        self.seen = {}
        self.current = {}
        self.saved = {}
        try:
            checksum, data = self.path.read_bytes().split(b"\n", 1)
            if hashlib.sha256(data).hexdigest().encode() == checksum:
                values = json.loads(data)
                if isinstance(values, dict) and all(isinstance(v, str) and len(v) == 64 for v in values.values()):
                    self.saved = values
        except (FileNotFoundError, ValueError):
            pass

    def identity(self, path):
        try:
            s = path.stat()
        except FileNotFoundError:
            raise Failure(f"{path} disappeared during {self.operation}") from None
        return f"{s.st_dev}:{s.st_ino}:{s.st_ctime_ns}:{s.st_mtime_ns}:{s.st_size}:{s.st_mode}"

    def watch(self, path):
        self.seen[path] = self.identity(path)

    def __call__(self, path):
        key = self.identity(path)
        value = self.current.get(key) or self.saved.get(key)
        if not value:
            value = digest(path)
            if key != self.identity(path):
                raise Failure(f"{path} changed while hashing")
        self.seen[path] = key
        self.current[key] = value
        return value

    def verify(self):
        for path, key in self.seen.items():
            if key != self.identity(path):
                raise Failure(f"{path} changed during {self.operation}")

    def save(self):
        if not self.current.keys() <= self.saved.keys():
            data = json.dumps(self.current)
            save_key(self.path, hashlib.sha256(data.encode()).hexdigest()+"\n"+data)


def input_snapshot(platform, hash_file, *, staged=False, before_stage=False):
    """Hash saved inputs (including ProjectVersion), not Git state or timestamps."""
    def paths(root):
        for directory, names in input_directories(root):
            hash_file.watch(Path(directory))
            prefix = os.path.relpath(directory, root)
            for name in names:
                yield os.path.join(prefix, name)

    entries = {}
    for rel in paths(ROOT):
        entries[rel] = hash_file(ROOT/rel)
        if staged and hash_file(STAGE/rel) != entries[rel]:
            raise Failure(f"{rel} changed while staging")
    record = STAGE/"staged.txt"
    mirrored = set(record.read_text().splitlines()) if staged or (before_stage and record.is_file()) else set()
    if staged and entries.keys() != mirrored:
        raise Failure("inputs changed while staging; retry the build")
    # Before staging, a deleted checkout file can still be in the mirror.
    # stage() will remove it. Unity's own materials and GUIDs stay inputs.
    generated = {}
    for rel in paths(STAGE):
        if rel in entries or rel in mirrored:
            continue
        if staged and untracked_asset(rel):
            raise Failure(f"unexpected {rel} after staging; retry the build")
        generated[rel] = hash_file(STAGE/rel)
    if platform == "web":
        for name in ("serve_web.py", "Web-README.md"):
            entries[name] = hash_file(ROOT/"Tools"/name)
    return entries, hash_file(Path(__file__)), generated


def input_key(snapshot, args):
    entries, runner, generated = snapshot
    return fingerprint([entries, args, runner]), generated


def release_inputs(platform, hash_file, staged=False, args=None):
    args = args or build_args(platform, PLATFORMS/TARGETS[platform][1], True, True, False)
    return input_key(input_snapshot(platform, hash_file, staged=staged), args)


def staged_snapshot(platform, hashes):
    hashes.seen.clear()
    snapshot = input_snapshot(platform, hashes, staged=True)
    hashes.verify()
    hashes.seen.clear()  # Unity rewrites staged settings during import.
    return snapshot


def imported_snapshot(platform, hashes, before, *, building=False):
    after = input_snapshot(platform, hashes)
    saved, runner, generated = before
    current, tool, imported = after
    # FieldArt bakes materials and Unity supplies GUIDs during a fresh build.
    # A reused player predates even those additions.
    if saved != current or runner != tool or not generated.items() <= imported.items():
        raise Failure("inputs changed during build or checks; retry the build")
    for rel in imported.keys()-generated.keys():
        if not building or untracked_asset(rel):
            raise Failure(f"inputs changed during import: new {rel}; retry the build")
    # Importers rewrite settings, but a changed staged script could certify
    # checks or a player compiled against code that was never saved.
    for rel, expected in saved.items():
        if rel.endswith(".cs") and hashes(STAGE/rel) != expected:
            raise Failure(f"{rel} changed in staging; retry the build")
    return after


def release_folder(platform, app=None):
    app = app or PLATFORMS/TARGETS[platform][1]
    return app.parent if platform == "windows" else app


def player_setting(name, section=None):
    path = ROOT/"ProjectSettings"/"ProjectSettings.asset"
    try:
        settings = path.read_text()
    except (OSError, UnicodeError) as error:
        raise Failure(f"cannot read {path}") from error
    # Several Unity settings have a Standalone entry, including buildNumber.
    prefix = rf"  {section}:\n(?:    .*\n)*?    " if section else "  "
    match = re.search(rf"^{prefix}{name}: +([\w.-]+) *$", settings, re.M)
    if not match:
        raise Failure(f"missing or invalid {name} in {path}")
    return match[1]


def verify_player_version(version, path):
    # DesktopUpdate strips the leading v from the release tag. Before tagging,
    # the version Unity builds into both players is the source of truth.
    expected = player_setting("bundleVersion")
    if version != expected:
        raise Failure(f"{path}: expected version {expected}, found {version!r}")


def verify_windows_player(files):
    # InstallWindows checks the extracted tree. Symbols and empty directories
    # never reach the ZIP, so check the actual file list.
    version = "Siltline_Data/StreamingAssets/version.txt"
    for name in ("Siltline.exe", "UnityPlayer.dll", "Siltline_Data/Managed/Assembly-CSharp.dll", version):
        if name not in files:
            raise Failure(f"missing {name} in Windows release")
    if not any(name.startswith("MonoBleedingEdge/") for name in files):
        raise Failure("missing MonoBleedingEdge runtime files in Windows release")
    allowed = ("siltline.exe", "siltline_data", "monobleedingedge", "unitycrashhandler64.exe", "d3d12")
    for name in {path.partition("/")[0] for path in files}:
        if name.lower() not in allowed and not name.lower().endswith(".dll"):
            raise Failure(f"unexpected top-level Windows item: {name}")
    path = files[version]
    try:
        verify_player_version(path.read_text(encoding="utf-8-sig").strip(), path)
    except (OSError, UnicodeError) as error:
        raise Failure(f"cannot read {path}") from error


def release_files(platform, app=None, hashes=None):
    folder = release_folder(platform, app)
    if platform == "mac" and not Path(executable(folder)).is_file():
        raise Failure(f"missing executable in {folder}")
    if platform == "web":
        for item in ("index.html", "Build/", "serve_web.py", "README.md"):
            path = folder/item
            if not (path.is_dir() if item.endswith("/") else path.is_file()):
                raise Failure(f"missing {path}")
    entries = {}
    if hashes:
        hashes.watch(folder)
    for path in sorted(folder.rglob("*")):
        local = path.relative_to(folder)
        if platform != "mac":
            if any(part.startswith(".") or "DoNotShip" in part or "ButDontShip" in part or
                   part in ("__pycache__", "Temp", "SymbolMap") for part in local.parts):
                continue
            if path.suffix.lower() in (".pdb", ".mdb", ".map"):
                continue
            if path.is_symlink():
                raise Failure(f"unexpected release symlink: {path}")
        if hashes and not path.is_symlink() and path.is_dir():
            hashes.watch(path)
        if path.is_symlink() or path.is_file() or platform == "mac":
            entries[str(local)] = path
    if platform == "windows":
        verify_windows_player(entries)
    return entries


def output_key(files, hash_file=digest):
    entries = {}
    for name, path in files.items():
        mode = path.lstat().st_mode
        content = os.readlink(path) if stat.S_ISLNK(mode) else hash_file(path) if stat.S_ISREG(mode) else None
        entries[name] = (mode, content)
    return fingerprint(entries)


def matches(record, key):
    return record.is_file() and record.read_bytes() == key.encode()


def save_key(record, key):
    with tempfile.TemporaryDirectory(dir=record.parent) as tmp:
        pending = Path(tmp)/record.name
        pending.write_text(key)
        pending.replace(record)


def release_check_app():
    return CHECK_APP.with_name("ReleaseChecks.app")


def build_args(platform, app, release, fixed, dev, checks=False):
    args = ["-buildTarget", TARGETS[platform][0], "-buildOutput", str(app)]
    if release and platform == "mac":
        args.append("-il2cpp")
    if platform == "mac" and (fixed or release and checks):
        args.append("-universal")
    if platform == "mac" and (checks or not release or dev):
        args.append("-player-checks")
    if dev:
        args.append("-development")
    return args


def publish_player(folder, pending, tmp, hashes, record, *, bundle_key=None):
    """Only discard a previous tree known in its entirety to be our own output."""
    folder.parent.mkdir(parents=True, exist_ok=True)
    owner = record.with_suffix(".tree")

    def tree_key(root):
        return output_key({str(p.relative_to(root)): p for p in root.rglob("*")}, hashes)

    # The Mac output key covers the full tree, including symlinks and modes.
    new_key = tree_key(pending)
    if bundle_key is not None and new_key != bundle_key:
        raise Failure("verified player changed before publication")
    previous = None
    if folder.exists() or folder.is_symlink():
        if not folder.is_symlink() and folder.is_dir() and owner.exists() and matches(owner, tree_key(folder)):
            previous = tmp/"old"
        else:
            previous = Path(tempfile.mkdtemp(prefix=".previous-", dir=record.parent))/folder.name
            say(f"Previous output saved at {previous}")
    hashes.verify()
    try:
        if previous:
            folder.rename(previous)
        pending.rename(folder)
    except BaseException:
        if previous and os.path.lexists(previous) and not os.path.lexists(folder):
            previous.rename(folder)
        raise
    save_key(owner, new_key)


def build_player(options, platform, dest, log):
    args = build_args(platform, dest, options.release, options.platform, options.dev, options.player_checks)
    args += ["-guide", sys.executable, str(ROOT/"Tools"/"test_guide.py")]
    if options.check:
        args += ["-check", ",".join(options.check)]
    text, timing = unity("Siltline.Editor.FieldChecks.Build", args, log, options.timeout,
                         re.compile(r"Siltline build|Build Finished|"+CHECK_LINES.pattern))
    if options.check:
        verify_checks(options.check, text, log)
        timing += f"; field checks passed ({', '.join(options.check)})"
    built = re.search(r"Siltline build Succeeded (\S+) (\d+) MB", text)
    if not built or f"Siltline build target {TARGETS[platform][0]} ->" not in text:
        raise Failure(f"build failed; see {(LOGS/(log+'.log')).relative_to(ROOT)}")
    if platform == "web":
        finish_web(dest)
    return built.group(1), built.group(2), timing


def finish_web(dest):
    # Unity centers a fixed 960 x 600 desktop canvas, clipping Settings in
    # a narrow window. Leave room for its 38 px footer outside fullscreen.
    style = dest/"TemplateData"/"style.css"
    bounds = """
#unity-container.unity-desktop #unity-fullscreen-container:not(:fullscreen) {
  max-width: 100vw;
  max-height: calc(100dvh - 38px);
}
"""
    if bounds not in style.read_text():
        with style.open("a") as output:
            output.write(bounds)
    shutil.copy2(ROOT/"Tools"/"serve_web.py", dest/"serve_web.py")
    shutil.copy2(ROOT/"Tools"/"Web-README.md", dest/"README.md")


def shaders_not_prepared():
    """Field shaders the recorded warm-up list misses. Each one compiles during play and stalls that frame."""
    recorded = "Assets/StreamingAssets/Field.graphicsstate"
    try:
        states = json.loads((ROOT/recorded).read_text())["m_VariantInfoMap"]
        since = subprocess.check_output(["git", "log", "-1", "--format=%H", "--", recorded], cwd=ROOT, text=True).strip()
        # Compare with the files as they are, so uncommitted shader work counts too.
        changed = subprocess.check_output(["git", "diff", "--no-renames", "--name-only", since, "--", "Assets/Resources/Field"],
                                          cwd=ROOT, text=True).splitlines() if since else []
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError):
        return "could not read which shaders the warm-up list holds"
    listed = {state["second"]["shaderName"] for state in states}
    missing = []
    for path in sorted((ROOT/"Assets/Resources/Field").glob("*.shader")):
        name = re.search(r'^\s*Shader\s+"([^"]+)"', path.read_text(), re.M)
        if name and name[1] not in listed:
            missing.append(path.stem)
    edited = sorted({Path(path).stem for path in changed if path.endswith((".shader", ".hlsl"))}-set(missing))
    parts = [f"{label} {', '.join(names)}" for label, names in (("never recorded:", missing), ("changed since:", edited)) if names]
    return f"warm-up list is out of date, the first battle may stutter; {'; '.join(parts)}. Record it with the hitch scenario" if parts else ""


def cmd_build(options):
    platform = options.platform or "mac"
    relative = TARGETS[platform][1]
    if options.platform and (not options.release or options.dev or options.out):
        raise Failure("--platform requires --release and uses fixed outputs; omit --dev and --out")
    if options.check and platform != "mac":
        raise Failure("--check requires the Mac editor target")
    if options.scenarios and (platform != "mac" or any(n not in SCENARIOS for n in options.scenarios)):
        raise Failure("--scenarios requires a Mac build and comma-separated headless scenarios")
    if options.dev and options.reuse:
        raise Failure("development builds keep profiler and symbol outputs; omit --reuse")
    checks = options.player_checks or bool(options.scenarios)
    if checks and platform != "mac":
        raise Failure("--player-checks requires a Mac build")
    # Keep the signed package and Play's local release free of scenario entry points.
    options.player_checks = checks and not options.platform
    if options.platform:
        app = PLATFORMS/relative
    elif options.out:
        app = Path(options.out).resolve()
    elif options.release:
        app = release_check_app() if checks else RELEASE_APP
    else:
        app = CHECK_APP
    if platform == "mac" and app.suffix != ".app":
        raise Failure("Mac player output must end in .app")
    if platform == "mac" and (stale := shaders_not_prepared()):
        say(f"warning: {stale}")
    # Keep another build from replacing this app between scenario launches.
    with StageLock("build"):
        summary = build_output(options, platform, app)
        if options.platform and checks:
            say(summary)
            app = release_check_app()
            options.platform, options.player_checks, options.check = None, True, None
            summary = build_output(options, platform, app)
        if options.scenarios:
            say(summary)
            return cmd_scenario(argparse.Namespace(app=app, names=options.scenarios, isolated=False,
                                                  extra=options.extra, timeout=SCENARIO_TIMEOUT))
        return summary


def check_reused_player(options, snapshot, hashes, note):
    if not options.check:
        return ""
    summary = run_checks(options.check, options.timeout, note)
    imported_snapshot("mac", hashes, snapshot)
    return "; "+summary


def verify_mac_player(app):
    identifier = player_setting("Standalone", "applicationIdentifier")
    try:
        subprocess.run(["codesign", "--verify", "--deep", "--strict", f'-R=identifier "{identifier}"', app],
                       check=True, capture_output=True)
    except (OSError, subprocess.CalledProcessError) as error:
        raise Failure(f"could not verify signature of {app} with identifier {identifier}") from error
    plist = app/"Contents"/"Info.plist"
    try:
        version = subprocess.check_output(["plutil", "-extract", "CFBundleShortVersionString", "raw", "-o", "-", plist],
                                          text=True)
    except (OSError, subprocess.CalledProcessError) as error:
        raise Failure(f"missing or unreadable CFBundleShortVersionString in {plist}") from error
    verify_player_version(version.rstrip("\n"), plist)


def previous_mac_player(last, app):
    try:
        source = Path(last.read_text()).resolve()
        if (source.suffix == ".app" and source.is_relative_to(ROOT/"Builds")
                and source not in app.parents and source.is_dir()):
            return source
    except (OSError, ValueError, RuntimeError):
        pass  # A missing or stale pointer is a cache miss.
    return None


def clone_mac_player(source, app, record, settings, hashes, options, snapshot, note):
    """Reuse a signed build in a fresh folder without inheriting its check results."""
    try:
        previous = (source.parent.parent if options.platform else source.parent)/record.name
        source_args = build_args("mac", source, options.release, options.platform, False, options.player_checks)
        before = input_key(snapshot, source_args)
        output = output_key(release_files("mac", source, hashes), hashes)
        if not matches(previous, fingerprint([before, output])):
            return None
    except (Failure, OSError, ValueError):
        return None  # a removed or incomplete previous player is a cache miss

    checks = check_reused_player(options, snapshot, hashes, note)
    app.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=app.parent) as tmp:
        pending = Path(tmp)/app.name
        # Copy-on-write on APFS. Never hard-link files into a signed bundle.
        subprocess.run(["ditto", "--clone", source, pending], check=True)
        if output != output_key(release_files("mac", pending, hashes), hashes):
            raise Failure("copied player differs from the verified bundle")
        verify_mac_player(pending)
        # Check the source and certify the new path from the same saved files.
        after = input_snapshot("mac", hashes, before_stage=not options.check and not options.platform)
        if snapshot != after:
            raise Failure("inputs changed while copying the player")
        publish_player(app, pending, Path(tmp), hashes, record, bundle_key=output)
        save_key(record, fingerprint([input_key(after, settings), output]))
        hashes.save()
    backend = "universal IL2CPP" if options.platform else "Mono"
    return f"cloned verified {backend} player to {app}{checks}"


def verify_rebuilt_mac_player(source, pending, files, hashes):
    """Keep the fresh build available until the copy-on-write replacements pass codesign."""
    def restore(path, backup):
        backup.replace(path)
        hashes.watch(path)
        hashes.watch(path.parent)

    originals = {}
    for index, (name, path) in enumerate(files.items()):
        new = path.lstat()
        # Avoid a ditto process per small assembly. The large Unity data files dominate disk use.
        if not stat.S_ISREG(new.st_mode) or new.st_size < 8 * 1024 * 1024:
            continue
        old = source/name
        backup = pending.parent/f"original-{index}"
        try:
            prior = old.lstat()
            if prior.st_mode != new.st_mode or prior.st_size != new.st_size or old.resolve() != old:
                continue
            expected = hashes(path)
            with tempfile.TemporaryDirectory(dir=pending.parent) as tmp:
                clone = Path(tmp)/"clone"
                subprocess.run(["ditto", "--clone", "--norsrc", old, clone], check=True, capture_output=True)
                if clone.lstat().st_mode != new.st_mode:
                    continue
                path.rename(backup)
                clone.replace(path)
            if hashes(path) == expected:
                hashes.watch(path.parent)
                originals[path] = backup
                continue
        except (OSError, RuntimeError, subprocess.CalledProcessError):
            pass  # Sharing is optional, even if the previous build disappeared.
        if backup.exists():
            restore(path, backup)
    try:
        verify_mac_player(pending)
    except Failure:
        if not originals:
            raise
        for path, backup in originals.items():
            restore(path, backup)
        verify_mac_player(pending)


def build_output(options, platform, app):
    local_check = not options.release and (not options.out or app.is_relative_to(ROOT/"Builds"))
    reuse = not options.dev and (options.reuse or options.force or local_check)
    # The regular check player and custom apps own only their bundle. Screenshots,
    # other builds and saved data in the containing directory are independent.
    record = PLATFORMS/f".{platform}.build" if options.platform else app.with_name(f".{app.name}.build")
    settings = build_args(platform, app, options.release, options.platform, options.dev, options.player_checks)
    log = "build-"+platform if options.platform else "build"
    hashes = ReleaseDigests() if reuse else None
    last = STAGE/("last-universal-player" if options.platform else "last-mono-player")
    share = (local_check or options.platform == "mac") and app.resolve().is_relative_to(ROOT/"Builds")
    recovery = record.with_suffix(".previous-build")
    source = previous_mac_player(last, app) if share and reuse else None
    clone = source and source.name == app.name and source != app and not app.exists() and not record.exists()
    lookup = reuse and not options.force and (clone or record.is_file())
    checked_lookup = lookup and bool(options.check)
    if checked_lookup:
        # Both a hit and a rebuild must check the same verified stage.
        note = prepare()
        snapshot = staged_snapshot(platform, hashes)
    elif lookup:
        wait_until_not_playing()
        note = None
        snapshot = input_snapshot(platform, hashes, before_stage=local_check)
    if lookup and clone:
        cloned = clone_mac_player(source, app, record, settings, hashes, options, snapshot, note)
        if cloned:
            return cloned
    elif lookup:
        inputs = input_key(snapshot, settings)
        try:
            files = release_files(platform, app, hashes)
        except (Failure, FileNotFoundError):
            files = None
        key = fingerprint([inputs, output_key(files, hashes)]) if files else None
        restored = local_check and key and matches(record, "incomplete") and matches(recovery, key)
        if key and (restored or matches(record, key)):
            if restored:
                verify_mac_player(app)
            checks = check_reused_player(options, snapshot, hashes, note)
            hashes.verify()
            hashes.save()
            if restored:
                save_key(record, key)
                recovery.unlink(missing_ok=True)
            return f"reused {app}{checks}"
    if not checked_lookup:
        note = prepare()
    if options.platform or reuse:
        record.parent.mkdir(parents=True, exist_ok=True)
        # The old Mono bundle stays in place until publication succeeds.
        # Remember one proof so undoing a failed edit can reuse it. The key
        # binds the exact output path, settings, inputs and bundle contents.
        if local_check and reuse:
            if options.force:
                recovery.unlink(missing_ok=True)
            elif record.is_file():
                prior = record.read_bytes()
                if re.fullmatch(b"[0-9a-f]{64}", prior):
                    save_key(recovery, prior.decode("ascii"))
        save_key(record, "incomplete")
    if reuse:
        if not checked_lookup:
            snapshot = staged_snapshot(platform, hashes)
        hashes.seen.clear()  # Discard an unsuccessful lookup of the old bundle.
    with tempfile.TemporaryDirectory(dir=record.parent) if reuse else nullcontext() as tmp:
        dest = Path(tmp)/app.relative_to(record.parent) if tmp else app
        dest.parent.mkdir(parents=True, exist_ok=True)
        backend, size, timing = build_player(options, platform, dest, log)
        if reuse:
            files = release_files(platform, dest, hashes)
            output = output_key(files, hashes)
            # Cache only verified players. Unchanged hits already match the
            # complete signed bundle, project settings and this runner.
            if local_check and source:
                verify_rebuilt_mac_player(source, dest, files, hashes)
            elif platform == "mac":
                verify_mac_player(dest)
            after = imported_snapshot(platform, hashes, snapshot, building=True)
            publish_player(release_folder(platform, app), release_folder(platform, dest), Path(tmp), hashes, record,
                           bundle_key=output if platform == "mac" else None)
            save_key(record, fingerprint([input_key(after, settings), output]))
            hashes.save()
            if local_check:
                recovery.unlink(missing_ok=True)
            if share:
                save_key(last, str(app))
        elif options.platform:
            record.unlink()
    return f"built {backend} player {app.relative_to(ROOT) if app.is_relative_to(ROOT) else app} ({size} MB); {timing}; {note}"


def write_archive(platform, files, archive):
    if platform == "mac":
        subprocess.run(["ditto", "-c", "-k", "--keepParent", "--sequesterRsrc", "--zlibCompressionLevel", "1",
                        release_folder(platform), archive], check=True)
    else:
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=1) as output:
            for name, path in files.items():
                compressed = path.suffix.lower() in (".png", ".jpg", ".jpeg", ".ogg", ".mp3", ".zip", ".gz", ".br")
                output.write(path, name, compress_type=zipfile.ZIP_STORED if compressed else zipfile.ZIP_DEFLATED)
    with zipfile.ZipFile(archive) as packed:
        bad = packed.testzip()
        if bad:
            raise Failure(f"ZIP integrity failure: {bad}")


def resource_blocks(source):
    # Anchor on nearby low nibbles so an insertion only shifts the surrounding blocks.
    # Match the edge of zero padding in Unity data, never the padding alone.
    low = bytes(i & 15 for i in range(256))
    carry = b""
    while True:
        chunk = source.read(4 << 20)
        data = carry+chunk
        keys = data.translate(low)
        start = 0
        while start < len(data) and (not chunk or start+(256 << 10) <= len(data)):
            limit = min(len(data), start+(256 << 10))
            end = keys.find(b"\x00\x09", start+512, limit)
            end = limit if end == -1 else end+2
            yield data[start:end]
            start = end
        if not chunk:
            return
        carry = data[start:]


def resource_update(old, new, item, out):
    name = item.filename
    prior = old.getinfo(name)
    if (prior.file_size, prior.CRC) == (item.file_size, item.CRC):
        checksum = hashlib.sha256()
        with new.open(item) as source, old.open(prior) as base:
            for block in iter(lambda: source.read(1 << 20), b""):
                if base.read(len(block)) != block:
                    break
                checksum.update(block)
            else:
                out.writestr(name+".reuse", checksum.hexdigest())
                return True
    if item.file_size < 256 << 10:
        return False

    # Each reference reads either the installed file or the unique bytes we ship.
    # Never copy from an output in progress. Adjacent reads share a single record.
    index = {}
    offset = 0
    with old.open(name) as source:
        for block in resource_blocks(source):
            index[hashlib.sha256(block).digest()] = (0, offset)
            offset += len(block)
    checksum = hashlib.sha256()
    plan = bytearray(struct.pack("<Q", item.file_size))
    kind = start = count = 0
    with new.open(item) as source, tempfile.TemporaryFile(dir=Path(out.filename).parent) as pieces:
        for block in resource_blocks(source):
            checksum.update(block)
            key = hashlib.sha256(block).digest()
            if key not in index:
                index[key] = (1, pieces.tell())
                pieces.write(block)
            origin, offset = index[key]
            if count and (kind != origin or start+count != offset or count+len(block) > 1 << 20):
                plan.extend(struct.pack("<BQI", kind, start, count))
                count = 0
            if not count:
                kind, start = origin, offset
            count += len(block)
        plan.extend(struct.pack("<BQI", kind, start, count))
        if pieces.tell()+len(plan) >= item.file_size:
            return False
        pieces.seek(0)
        with out.open(name+".pieces", "w", force_zip64=item.file_size >= 1 << 31) as stream:
            shutil.copyfileobj(pieces, stream, 1 << 20)
    out.writestr(name+".blocks", plan)
    out.writestr(name+".reuse", checksum.hexdigest())
    return True


def package_companion(platform, dest, inputs, write, hashes, reuse):
    stamp = dest.parent/f".{platform}{dest.suffix}.sha256"

    def verified_key(path):
        output = hashes(path) if reuse else None
        if any(hashes(source) != expected for source, expected in inputs.items()):
            raise Failure("a release ZIP changed during packaging")
        return fingerprint([*inputs.values(), output])

    if reuse and dest.is_file() and matches(stamp, verified_key(dest)):
        return dest
    with tempfile.TemporaryDirectory(dir=dest.parent) as tmp:
        pending = Path(tmp)/dest.name
        if not write(pending):
            return None
        verified = verified_key(pending)
        pending.replace(dest)
        if reuse:
            save_key(stamp, verified)
    return dest


def compact_update(platform, previous, archive, hashes=digest, reuse=False):
    """The desktop helpers can restore these large Unity files from an older install."""
    mac = platform == "mac"
    data = "Siltline.app/Contents/Resources/Data/" if mac else "Siltline_Data/"

    def version(z):
        if mac:
            return plistlib.loads(z.read("Siltline.app/Contents/Info.plist"))["CFBundleShortVersionString"]
        return z.read(data+"StreamingAssets/version.txt").decode("utf-8-sig").strip()

    inputs = {archive: hashes(archive)}
    if reuse:
        # Two builds of the same version can have different resource blocks.
        inputs[previous] = hashes(previous)
    with zipfile.ZipFile(previous) as old, zipfile.ZipFile(archive) as new:
        base, target = version(old), version(new)
        if not all(re.fullmatch(r"[0-9]+(?:\.[0-9]+){1,3}", v) for v in (base, target)) or \
                tuple(map(int, base.split("."))) >= tuple(map(int, target.split("."))):
            raise Failure("the update base must be an older desktop release")
        resources = {data+"resources.assets", data+"resources.assets.resS"}
        helper = data+"StreamingAssets/InstallMac.sh"
        if mac and helper in old.namelist():
            # The installed helper runs the update. Older copies only know the two resources above.
            paths = re.findall(rb"^restore_file ((?:\w+/)+[\w.-]+)$", old.read(helper), re.M)
            resources.update("Siltline.app/Contents/"+path.decode() for path in paths)
        resources.intersection_update(old.namelist(), new.namelist())
        if not resources:
            return None
        # A rebuilt full ZIP must never pick up a stale companion from an earlier build.
        dest = archive.with_name(f"{archive.stem}-from-{base}-{inputs[archive][:16]}.update")

        def write(pending):
            smaller = False
            with zipfile.ZipFile(pending, "w", zipfile.ZIP_DEFLATED, compresslevel=7) as out:
                for item in new.infolist():
                    if item.filename in resources and resource_update(old, new, item, out):
                        if mac:
                            out.getinfo(item.filename+".reuse").external_attr = item.external_attr
                        smaller = True
                        continue
                    # A copied ZipInfo keeps Unix modes but bypasses the archive's compression settings.
                    entry = copy(item)
                    if entry.file_size:
                        entry.compress_type = out.compression
                        entry._compresslevel = out.compresslevel  # Also works before Python 3.13.
                    with new.open(item) as source, out.open(entry, "w") as dest_file:
                        shutil.copyfileobj(source, dest_file, 1024*1024)
            if not smaller or pending.stat().st_size >= archive.stat().st_size:
                return False
            with zipfile.ZipFile(pending) as rebuilt:
                if rebuilt.testzip():
                    raise Failure("invalid compact update")
            return True

        return package_companion(platform, dest, inputs, write, hashes, reuse)


def small_download(platform, archive, hashes=digest, reuse=False):
    """Bind both manual and automatic installs to the same verified ZIP."""
    source = hashes(archive)
    dest = archive.with_name(f"{archive.stem}-{source[:16]}.tar.xz")

    def write(pending):
        prefix = ["-s", ",^,Siltline/,"] if platform == "windows" else []
        # A 32 MiB dictionary can reuse geometry across the wardrobe's distant shape frames.
        subprocess.run(["/usr/bin/tar", "-cJf", pending, "--options", "xz:compression-level=8",
                        "--no-mac-metadata", "--exclude", "__MACOSX", *prefix, "@"+str(archive)], check=True)
        return True

    try:
        return package_companion(platform, dest, {archive: source}, write, hashes, reuse)
    except (OSError, subprocess.CalledProcessError) as error:
        raise Failure(f"cannot prepare smaller download: {error}") from error


def desktop_download(platform, archive, hashes=digest, reuse=False):
    """Produce the player-facing download without renaming assets expected by older games."""
    mac = platform == "mac"
    dest = archive.with_name("Holdfast-Mac.dmg" if mac else "Holdfast-Windows.exe")
    inputs = {archive: hashes(archive), Path(__file__): hashes(Path(__file__))}
    if not mac:
        script = ROOT/"Tools"/"Holdfast.nsi"
        icon = ROOT/"Assets"/"Editor"/"Holdfast.png"
        inputs.update({script: hashes(script), icon: hashes(icon)})

    def write(pending):
        tmp = pending.parent
        if mac:
            disk = tmp/"disk"
            subprocess.run(["ditto", "-x", "-k", archive, disk], check=True)
            app = (disk/"Siltline.app").rename(disk/"Holdfast.app")
            verify_mac_player(app)
            info = plistlib.loads((app/"Contents/Info.plist").read_bytes())
            if info.get("CFBundleName") != "Holdfast" or info.get("CFBundleIconFile") != "PlayerIcon.icns":
                raise Failure("the Mac download needs the Holdfast name and player icon")
            shutil.copyfile(app/"Contents/Resources/PlayerIcon.icns", disk/".VolumeIcon.icns")
            (disk/"Applications").symlink_to("/Applications")
            # Creating a volume copies its contents but drops the source folder's Finder flags.
            writable, mount = tmp/"writable.dmg", tmp/"mounted"
            subprocess.run(["hdiutil", "create", "-quiet", "-volname", "Holdfast", "-format", "UDRW",
                            "-fs", "HFS+", "-srcfolder", disk, writable], check=True)
            subprocess.run(["hdiutil", "attach", "-quiet", "-nobrowse", "-noautoopen",
                            "-mountpoint", mount, writable], check=True)
            try:
                subprocess.run(["SetFile", "-a", "C", mount], check=True)
            finally:
                subprocess.run(["hdiutil", "detach", "-quiet", mount], check=True)
            subprocess.run(["hdiutil", "convert", "-quiet", writable, "-format", "ULMO", "-o", pending], check=True)
            subprocess.run(["hdiutil", "verify", "-quiet", pending], check=True)
        else:
            game = tmp/"Holdfast"
            with zipfile.ZipFile(archive) as packed:
                packed.extractall(game)
            # Unity finds the data directory by the basename of its executable.
            for suffix in (".exe", "_Data"):
                (game/("Siltline"+suffix)).rename(game/("Holdfast"+suffix))
            version = player_setting("bundleVersion")
            if not re.fullmatch(r"\d+\.\d+\.\d+", version):
                raise Failure("Windows downloads require a three-part game version")
            subprocess.run(["sips", "-s", "format", "ico", "-Z", "256", icon, "--out", tmp/"Holdfast.ico"],
                           check=True, stdout=subprocess.DEVNULL)
            subprocess.run(["makensis", "-NOCD", "-V2", "-DVERSION="+version, script], cwd=tmp, check=True)
            subprocess.run(["7zz", "t", pending], check=True, stdout=subprocess.DEVNULL)
        return True

    try:
        return package_companion(platform, dest, inputs, write, hashes, reuse)
    except (OSError, subprocess.CalledProcessError, zipfile.BadZipFile, plistlib.InvalidFileException) as error:
        raise Failure(f"cannot prepare {dest.name}: {error}") from error


def cmd_package(options):
    platform = options.platform
    archive = PLATFORMS/f"Siltline-{platform}.zip"
    record = PLATFORMS/f".{platform}.build"
    stamp = PLATFORMS/f".{platform}.zip.sha256"

    def report(message):
        if options.installer:
            download = desktop_download(platform, archive, hashes or digest, options.reuse)
            message = f"verified {download} ({download.stat().st_size/1e6:.1f} MB), updater {archive}"
        if options.previous:
            try:
                update = compact_update(platform, options.previous, archive, hashes or digest, options.reuse)
            except (OSError, ValueError, KeyError, zipfile.BadZipFile, plistlib.InvalidFileException) as error:
                raise Failure(f"cannot prepare desktop update: {error}") from error
            message += f", {update} ({update.stat().st_size/1e6:.1f} MB)" if update else ", no smaller patch"
        if options.small:
            small = small_download(platform, archive, hashes or digest, options.reuse)
            message += f", {small} ({small.stat().st_size/1e6:.1f} MB)"
        if options.reuse:
            hashes.save()
        return message

    if (options.previous or options.small or options.installer) and platform == "web":
        raise Failure("--previous, --small and --installer are for desktop releases only")
    if options.previous and options.previous.resolve() == archive.resolve():
        raise Failure("keep the previous ZIP outside the new package's output path")
    with StageLock("package"):
        wait_until_not_playing()
        if matches(record, "incomplete"):
            raise Failure("last platform build did not finish; rebuild first")
        tracked = options.reuse or record.exists()
        hashes = ReleaseDigests() if tracked else None
        files = release_files(platform, hashes=hashes)
        if platform == "mac":
            verify_mac_player(release_folder(platform))
        if tracked:
            key = fingerprint([release_inputs(platform, hashes), output_key(files, hashes)])
            if not matches(record, key):
                raise Failure(f"stale or untracked release; run build --release --platform {platform} --reuse")
            if options.reuse and archive.is_file() and matches(stamp, fingerprint([key, hashes(archive)])):
                hashes.verify()
                return report(f"reused verified {archive}")
        with tempfile.TemporaryDirectory(dir=PLATFORMS) as tmp:
            pending = Path(tmp)/archive.name
            write_archive(platform, files, pending)
            if options.reuse:
                verified = fingerprint([key, hashes(pending)])
            if tracked:
                if key != fingerprint([release_inputs(platform, hashes), output_key(release_files(platform), hashes)]):
                    raise Failure("release changed during packaging; rebuild first")
                hashes.verify()
            pending.replace(archive)
        if options.reuse:
            save_key(stamp, verified)
        return report(f"verified {archive} ({archive.stat().st_size/1e6:.1f} MB)")


def executable(app):
    for path in (app/"Contents"/"MacOS").glob("*"):
        if not path.name.startswith(".") and path.is_file():
            return str(path)
    raise Failure(f"no player at {app}; run `python3 Tools/siltline.py build` first")


def scenario_support(app, names):
    """Check all requested flags against one snapshot of the player's scripts."""
    data = app/"Contents"/"Resources"/"Data"
    files = [*(data/"Managed"/f"{name}.dll" for name in assembly_sources()), data/"il2cpp_data"/"Metadata"/"global-metadata.dat"]
    found = [f.read_bytes() for f in files if f.exists()]

    def knows(flag):
        return any(flag.encode() in b or flag.encode("utf-16-le") in b for b in found)

    if not knows(SILENT_PLAYER):
        raise Failure(f"{app.name} cannot guarantee silent tests. Rebuild the check player before running scenarios.")
    missing = [n for n in names if not all(knows(a) for a in (SCENARIOS.get(n) or WINDOWED[n]) if a != "-batchmode")]
    return missing, knows(BATCH_FLAG)


def missing_scenarios(app, names):
    return scenario_support(app, names)[0]


def scenario_groups(names, batch):
    group = []
    for name in names:
        if batch and name not in ISOLATED:
            group.append(name)
        else:
            if group:
                yield group
                group = []
            yield [name]
    if group:
        yield group


def batch_results(names, text):
    """Only credit a contiguous sequence of complete, ordered fixtures."""
    chunks = re.split(r"^Siltline scenario begin (\w+)\s*$", text, flags=re.M)
    passed = 0
    for name, actual, body in zip(names, chunks[1::2], chunks[2::2]):
        if name != actual:
            break
        (LOGS/f"scenario-{name}.log").write_text(body.lstrip())
        markers = re.findall(r"^Siltline scenario passed (\w+)$", body, re.M)
        if markers != [name] or len(re.findall("^Headless check passed$", body, re.M)) != 1:
            break
        passed += 1
    if passed == len(names) and len(chunks) > 2*passed+1:
        return passed-1
    return passed


def run_batch(player, names, timeout):
    log = LOGS/"scenario-batch.log"
    for name in names:
        (LOGS/f"scenario-{name}.log").unlink(missing_ok=True)
    args = [player, *SCENARIOS["smoke"], BATCH_FLAG, ",".join(names), "-logFile", str(log), *PRIORITY]
    clock = time.monotonic()
    try:
        code, text = run_logged(args, log, timeout, SCENARIO_LINES,
                                progress=re.compile(r"Siltline scenario passed \w+"))
    except RunTimeout as failure:
        say(str(failure))
        code, text = 1, log.read_text(errors="replace") if log.exists() else ""
    passed = batch_results(names, text)
    if code != 0 or passed != len(names):
        # Attribute an exit failure after all markers to the last test. Any
        # unstarted fixtures still run in fresh players to collect all failures.
        passed = min(passed, len(names)-1)
        say(f"{names[passed]}: FAILED after {passed} passes; see {log.relative_to(ROOT)}")
    else:
        say(f"{', '.join(names)}: passed together in {seconds(time.monotonic()-clock)}")
    return passed


def scenario_complete(name, text, extra):
    if name == "bench":
        return bool(re.search(r"^Bench complete$", text, re.M))
    if name == "hitch":
        # The tour prints its total before attempting the optional trace save.
        return bool(re.search(r"^HITCH total \d+ frames: ", text, re.M) and
                    ("-hitch-trace" not in extra or re.search(r"^HITCH trace saved True to ", text, re.M)))
    return bool(re.search(r"^Headless check passed(?::|$)", text, re.M))


def run_lan(log, extra, launch):
    """Hold all seats until every guest finishes or the host fails."""
    from concurrent.futures import ThreadPoolExecutor
    from threading import Event
    players = 2
    if "-lan-players" in extra:
        i = extra.index("-lan-players")+1
        if extra[i:i+1] not in (["2"], ["3"], ["4"]):
            raise Failure("use -lan-players 2, 3 or 4, including the host")
        players = int(extra[i])
    with unity_slot(players), ThreadPoolExecutor(max_workers=players-1) as pool:
        cancelled = Event()
        try:
            guests = {}
            for seat in range(1, players):
                path = LOGS/("scenario-lan-guest.log" if seat == 1 else f"scenario-lan-guest{seat}.log")
                guests[path] = pool.submit(launch, path, ["-lan-guest","-lan-seat",str(seat)], cancel=cancelled)
            if not launch(log, ["-lan-host"]):
                return False
            ok = True
            for path, guest in guests.items():
                if not guest.result():
                    say(f"  guest failed: {path.relative_to(ROOT)}")
                    ok = False
            if ok and players == 4:
                # The recovery vote stops all seats at one tick before anyone reconnects.
                checkpoints = {}
                for seat, path in enumerate([log, *guests]):
                    role = f"Guest{seat}" if seat else "Host"
                    matches = re.findall(rf"LAN {role} confirmed recovery tick (\d+), hash ([0-9A-F]{{8}})\b",
                                         path.read_text(errors="replace"))
                    if len(matches) != 1:
                        raise Failure(f"expected one recovery checkpoint in {path.name}")
                    checkpoints[role] = matches[0]
                if len(set(checkpoints.values())) != 1:
                    raise Failure(f"LAN recovery mismatch: {checkpoints}")
            return ok
        finally:
            cancelled.set()  # before the executor joins any remaining guests


def run_scenario(player, name, options):
    log = LOGS/f"scenario-{name}.log"
    args = SCENARIOS.get(name) or WINDOWED[name]
    clock = time.monotonic()
    profile = None
    def launch(path, extra, **kwargs):
        command = [player, *args, "-logFile", str(path), *options.extra, *extra, *PRIORITY]
        if profile and "-lan-seat" in extra:
            # Unity truncates a capture on launch. Only the host keeps the requested name.
            seat = extra[extra.index("-lan-seat")+1]
            command[command.index("-profiler-log-file")+1] = str(
                profile.with_name(f"{profile.stem}-guest{seat}{profile.suffix}"))
        code, text = run_logged(command, path, options.timeout, SCENARIO_LINES, reserved=name=="lan", **kwargs)
        return code == 0 and scenario_complete(name, text, options.extra)

    try:
        if name == "updates":
            fixture = PLATFORMS/"Siltline-mac.zip"
            if not fixture.is_file():
                raise Failure("updates needs the published Mac ZIP in SILTLINE_RELEASE_FOLDER")
            ok = launch(log, ["-update-archive", str(fixture)])
        elif name == "lan":
            if "-profiler-log-file" in options.extra:
                i = options.extra.index("-profiler-log-file")+1
                if (i == len(options.extra) or options.extra[i].startswith("-") or
                        not Path(options.extra[i]).name or options.extra.count("-profiler-log-file") != 1):
                    raise Failure("LAN profiling needs one -profiler-log-file path")
                profile = Path(options.extra[i])
            ok = run_lan(log, options.extra, launch)
        elif name == "flow":
            with tempfile.TemporaryDirectory() as folder:
                env = dict(os.environ, SILTLINE_FLOW_DIR=folder)
                ok = launch(log, [], env=env)
                if ok:
                    log = LOGS/"scenario-flow-read.log"
                    ok = launch(log, ["-flow-read"], env=env)
        else:
            ok = launch(log, [])
    except Failure as failure:
        say(f"  {name}: {failure}")
        ok = False
    say(f"{name}: {'passed' if ok else 'FAILED'} in {seconds(time.monotonic()-clock)} ({log.relative_to(ROOT)})")
    return ok


def cmd_scenario(options):
    names = options.names or ["smoke"]
    unknown = [n for n in names if n not in SCENARIOS and n not in WINDOWED]
    if unknown:
        raise Failure(f"unknown scenario {', '.join(unknown)}; known: {', '.join(sorted({**SCENARIOS, **WINDOWED}))}")
    app = Path(options.app).resolve() if options.app else CHECK_APP
    player = executable(app)
    missing, supported = scenario_support(app, names)
    if missing:
        raise Failure(f"{app.name} has no {', '.join(missing)} scenario; build a player from a branch that has it")
    failed = []
    batch = supported and not options.isolated and not options.extra
    groups = list(scenario_groups(names, batch))
    LOGS.mkdir(parents=True, exist_ok=True)
    while groups:
        group = groups.pop(0)
        # Keep the public log paths stable for tools like flow.py. A batch
        # also writes each individual log, so lock overlapping sets in order.
        with ExitStack() as locks:
            logs = set(group)
            if len(group) > 1:
                logs.add("batch")
            for name in sorted(logs):
                lock = locks.enter_context((LOGS/f".scenario-{name}.lock").open("a"))
                try:
                    fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    say(f"Waiting for another run using scenario-{name}.log")
                    fcntl.flock(lock, fcntl.LOCK_EX)
            if len(group) == 1:
                if not run_scenario(player, group[0], options):
                    failed.append(group[0])
                continue
            passed = run_batch(player, group, options.timeout)
            if passed < len(group):
                failed.append(group[passed])
                groups[:0] = [[n] for n in group[passed+1:]]
    if failed:
        raise Failure(f"{len(failed)} of {len(names)} scenarios failed: {', '.join(failed)}")
    return f"{len(names)} scenario{'s'*(len(names)>1)} passed on {app.relative_to(ROOT) if app.is_relative_to(ROOT) else app}"


def cmd_play(options):
    app = Path(options.app).resolve() if options.app else RELEASE_APP
    executable(app)
    subprocess.run(["open", str(app)], check=True)
    return f"opened {app}"


def compiler():
    sdk = editor().parent.parent/"Resources"/"Scripting"/"DotNetSdk"
    csc = sorted(glob.glob(str(sdk/"sdk"/"*"/"Roslyn"/"bincore"/"csc.dll")))
    if not csc:
        raise Failure(f"Unity's bundled C# compiler is missing under {sdk}")
    return [str(sdk/"dotnet"), csc[-1]]


GAME, TOOLS = "Assembly-CSharp", "Assembly-CSharp-Editor"


def assembly_sources():
    """Sources by assembly, in the order they compile: each sees those before it.

    The .asmdef files are the only list, as in Unity: the nearest one above a
    script owns it, and the rest goes to the two assemblies Unity names.
    """
    assets = ROOT/"Assets"
    defined = {path.parent: json.loads(path.read_text(encoding="utf-8-sig")) for path in assets.rglob("*.asmdef")}
    waiting = {part["name"]: part.get("references", []) for part in defined.values()}
    sources = {}
    while waiting:
        ready = sorted(name for name, needs in waiting.items() if not waiting.keys() & set(needs))
        if not ready:
            raise Failure("these assemblies reference each other: "+", ".join(sorted(waiting)))
        for name in ready:
            del waiting[name]
            sources[name] = []
    sources |= {GAME: [], TOOLS: []}
    for path in sorted(assets.rglob("*.cs")):
        owner = next((defined[folder]["name"] for folder in path.parents if folder in defined), None)
        sources[owner or (TOOLS if "Editor" in path.relative_to(assets).parts[:-1] else GAME)].append(path)
    return sources


FILE_OPTION = re.compile(r"^[-/](r|reference|analyzer|a|additionalfile|analyzerconfig|ruleset):(.+)$", re.I)
# Unknown switches (including nested response files) may read other inputs.
VALUE_OPTION = re.compile(
    # Unity writes this version into the assembly metadata. Only accept a
    # numeric version here, since a response line can contain more switches.
    r"^[-/]runtimemetadataversion:v[0-9]+(?:\.[0-9]+)+$|"
    r"^[-/](?:define|d|target|t|debug|optimize|o|warn|w|nowarn|warnaserror|langversion|"
    r"deterministic|nostdlib|unsafe|nullable|nologo|noconfig|utf8output|preferreduilang|highentropyva|"
    r"filealign|skipanalyzers|checked|platform|pathmap|fullpaths|errorendlocation|"
    r'reportanalyzer|features|codepage|checksumalgorithm|parallel|refonly)[+-]?(?::(?:[^\s"]|"[^"]*")*)?$', re.I)


def dependencies(settings):
    for line in settings:
        match = FILE_OPTION.match(line)
        if match:
            yield STAGE/match[2].strip('"')


def response_options(path):
    lines = [s.strip() for s in path.read_text(encoding="utf-8-sig").splitlines()]
    options = [s for s in lines if s and not s.strip('"').endswith(".cs")
               and not s.startswith(("-out:", "-refout:", "/out:", "/refout:"))]
    return options, any(s.startswith(("-refout:", "/refout:")) for s in lines)


def unity_settings():
    """Use a complete Mac editor graph, even after a legacy cross-platform build."""
    artifacts = STAGE/"Library"/"Bee"/"artifacts"
    candidates = sorted(artifacts.glob("*/Assembly-CSharp.rsp"),
                        key=lambda p: p.stat().st_mtime_ns, reverse=True)
    # Bee may reuse an older .rsp unchanged when switching back from Web.
    required = {"-define:UNITY_EDITOR", "-define:UNITY_STANDALONE_OSX"}
    reason = "no Mac editor compiler settings yet"
    for rsp in candidates:
        try:
            game, emits_reference = response_options(rsp)
            if not required.issubset(game):
                continue
            tools, _ = response_options(rsp.with_name("Assembly-CSharp-Editor.rsp"))
            if not required.issubset(tools):
                continue
        except (OSError, UnicodeError) as error:
            reason = str(error)
            continue

        # Follow Bee's choice of reference assembly or full DLL. Both must
        # come from the current compile, never from a previous editor run.
        ours = "|".join(map(re.escape, assembly_sources()))
        own_ref = re.compile(rf'^[-/](?:r|reference):"?(?:.*/)?({ours})\.(ref\.)?dll"?$', re.I)
        references = [m[2] for s in tools if (m := own_ref.match(s)) and m[1] == GAME]
        game, tools = ([s for s in part if not own_ref.match(s)] for part in (game, tools))
        missing = next((p for p in dict.fromkeys(dependencies(game+tools)) if not p.is_file()), None)
        if missing is None:
            return game, tools, emits_reference and len(references) == 1 and bool(references[0])
        reason = f"{rsp.parent.name} references missing {missing}"
    raise Failure(f"{reason}: run `python3 Tools/siltline.py check` once in this checkout")


def watch_compiler(folder):
    """Build a process-local Roslyn helper with the same SDK as the editor."""
    dotnet, csc = compiler()
    roslyn = Path(csc).parent
    packs = Path(dotnet).parent/"packs"/"Microsoft.NETCore.App.Ref"
    refs = sorted(packs.glob("*/ref/net*"))
    if not refs:
        raise Failure(f"Missing .NET reference pack in {packs}")
    libraries = [*refs[-1].glob("*.dll"), roslyn/"Microsoft.CodeAnalysis.dll", roslyn/"Microsoft.CodeAnalysis.CSharp.dll"]
    result = subprocess.run(NICE+[dotnet, csc, "-nologo", "-optimize+", f"-out:{folder}/WatchCompiler.dll",
                                  *[f"-r:{lib}" for lib in libraries], str(ROOT/"Tools"/"WatchCompiler.cs")])
    if result.returncode:
        raise Failure("could not compile the watch helper")
    # The SDK normally uses a short-lived compiler with a GC heap per CPU.
    # Keep just a workstation heap for this long-lived local helper.
    config = json.loads((roslyn/"csc.runtimeconfig.json").read_bytes())
    config["runtimeOptions"].setdefault("configProperties", {})["System.GC.Server"] = False
    (folder/"WatchCompiler.runtimeconfig.json").write_text(json.dumps(config))
    # One piece holds the rules and the game here: it only has to load as a new copy after every save.
    *runtime, tools = assembly_sources().values()
    for name, flags, paths in zip(("game", "editor"), unity_settings()[:2], (sum(runtime, []), tools)):
        (folder/(name+".rsp")).write_text("\n".join(["-define:SILTLINE_WATCH"]+flags+[f'"{path}"' for path in paths]))
    return ["-watchCompiler", str(folder), dotnet, str(roslyn)]


def watch_inputs():
    """Only existing script contents can change without a Unity import."""
    files = {}
    for directory, names in input_directories(ROOT):
        files[directory] = None
        for item in names:
            path = os.path.join(directory, item)
            info = os.stat(path)
            files[path] = info.st_ino, info.st_ctime_ns
    return files


class WatchSession:
    """One guarded, foreground command. Sleep on file changes between runs."""
    def __init__(self, options, stack, lock):
        self.options = options
        self.stack = stack
        self.lock = lock
        self.events = select.kqueue()
        stack.callback(self.events.close)
        self.inputs = watch_inputs()
        self.handles = {}
        self.offset = self.count = 0
        self.ready = self.busy = self.passed = False
        self.changed = True
        stack.callback(self.close)
        self.subscribe()

    def subscribe(self):
        changes = []
        for path, stamp in self.inputs.items():
            # Subscribe to script files and their directories for atomic
            # replacements. Validate the entire input tree on each result.
            if stamp and not path.endswith(".cs"):
                continue
            if path in self.handles and self.handles[path][0] == stamp:
                continue
            if path in self.handles:
                os.close(self.handles.pop(path)[1])
            fd = os.open(path, os.O_EVTONLY)
            self.handles[path] = stamp, fd
            changes.append(self.event(fd))
        self.events.control(changes, 0, 0)

    def close(self):
        for _, fd in self.handles.values():
            os.close(fd)

    @staticmethod
    def event(fd):
        return select.kevent(fd, filter=select.KQ_FILTER_VNODE, flags=select.KQ_EV_ADD | select.KQ_EV_CLEAR,
                             fflags=select.KQ_NOTE_WRITE | select.KQ_NOTE_RENAME | select.KQ_NOTE_DELETE | select.KQ_NOTE_ATTRIB)

    def snapshot(self):
        current = watch_inputs()
        if current.keys() != self.inputs.keys():
            raise Failure("files added or removed. Restart watch to import them")
        for path, stamp in current.items():
            if stamp == self.inputs[path]:
                continue
            if not path.endswith(".cs") or path.endswith("/Editor/FieldArt.cs"):
                raise Failure(f"{os.path.relpath(path, ROOT)} changed. Restart watch to import it")
        return current

    def poll(self, pipe, log, lines):
        if not self.ready:
            if "Watch ready" not in lines:
                time.sleep(.1)
                return
            self.ready = True
            self.log_fd = self.stack.enter_context(log.open()).fileno()
            self.events.control([self.event(self.log_fd)], 0, 0)

        if self.busy:
            batch = lines[self.offset:]
            finish = next((line for line in batch if line.startswith(f"Watch finished {self.count} ")), None)
            if finish:
                self.busy = False
                self.last = time.monotonic()
                self.changed = self.snapshot() != self.inputs
                self.passed = not self.changed and finish.endswith(" ready")
                if self.changed:
                    say("Saved again during checks. Discarding the old result.")
                else:
                    if self.passed:
                        verify_checks(self.options.names, "\n".join(batch), "watch")
                    status = "passed" if self.passed else "FAILED"
                    say(f"watch {self.count} {status} in {seconds(self.last-self.start)}. Waiting for C# saves.")
        if not self.busy and self.changed:
            current = self.snapshot()
            self.changed = False
            if not self.count or current != self.inputs:
                self.inputs = current
                self.subscribe()
                wait_until_not_playing()
                self.start = time.monotonic()
                self.count += 1
                self.offset = len(lines)
                self.busy = True
                pipe.write(f"{self.count}\n".encode())
                pipe.flush()
        if not self.busy and (self.lock.requested() or time.monotonic()-self.last >= self.options.idle):
            if self.snapshot() != self.inputs:
                self.changed = True
                return
            pipe.close()
            return
        for event in self.events.control(None, 1024, .5):
            if event.ident != self.log_fd:
                self.changed = True


def cmd_watch(options):
    if options.names == ["all"]:
        raise Failure("name focused checks for watch. Use check for the full suite")
    with StageLock("watch") as lock, ExitStack() as stack:
        wait_until_not_playing()
        LOGS.mkdir(parents=True, exist_ok=True)
        folder = Path(stack.enter_context(tempfile.TemporaryDirectory(dir=LOGS)))
        try:
            session = WatchSession(options, stack, lock)
            prepare()
            args = ["-buildTarget", "StandaloneOSX", "-check", ",".join(options.names), *watch_compiler(folder)]
            say("Warming a headless editor for C# saves. Ctrl-C stops watch.")
            unity("Siltline.Editor.FieldChecks.Watch", args, "watch", options.timeout,
                  re.compile(CHECK_LINES.pattern+r"|Watch ready|Watch failed|error CS\d+"), watch=session)
        except OSError as error:
            raise Failure(f"watch stopped: {error}") from error
        if session.busy or not session.passed:
            raise Failure("last watch run failed or incomplete. See Logs/siltline/watch.log")
        reason = "for the next command" if lock.requested() else "after inactivity"
        return f"last run passed, {session.count} runs. Editor closed {reason}"


def cmd_compile(_):
    folder = LOGS/"compile"
    folder.mkdir(parents=True, exist_ok=True)
    # Serialize only writers of the same DLLs, never wait for a staged build.
    with open(folder/"lock", "a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        try:
            return compile_scripts(folder)
        except OSError as error:
            raise Failure(str(error)) from error


def compile_record(output, key):
    """Keep one previous successful result per target for undo and failed edits.

    Rotate files under the compiler lock. The caller still verifies every DLL
    against the selected record before accepting a hit.
    """
    stamp = output.with_suffix(".sha256")
    current = stamp.read_bytes() if stamp.is_file() else b""
    if current.startswith(key):
        return current
    previous = output.parent/"previous"
    saved = previous/stamp.name
    prior = saved.read_bytes() if saved.is_file() else b""

    def move(src, dst):
        dst.mkdir(exist_ok=True)
        for suffix in (".dll", ".ref.dll", ".pdb", ".rsp", ".sha256"):
            name = output.with_suffix(suffix).name
            if (src/name).is_file():
                (src/name).replace(dst/name)
            else:
                (dst/name).unlink(missing_ok=True)

    if prior.startswith(key):
        with tempfile.TemporaryDirectory(dir=output.parent) as tmp:
            move(previous, Path(tmp))
            if current:
                move(output.parent, previous)
            move(Path(tmp), output.parent)
        return prior
    if current:
        move(output.parent, previous)
    return b""


def compile_scripts(folder):
    """Compile the game's scripts as the player, the editor and the editor
    tools see them, with Unity's own compiler and settings: seconds, no editor.

    The player compile drops UNITY_EDITOR and the editor's assemblies, so it
    catches player-only code (PlayerCheck) and editor API used outside an
    #if UNITY_EDITOR, which the editor's own compile cannot.
    """
    settings, tools, use_reference = unity_settings()
    parts = assembly_sources()
    # Unity gives an assembly the switches in a csc.rsp beside its .asmdef.
    own = {json.loads(path.read_text(encoding="utf-8-sig"))["name"]: (path.parent/"csc.rsp").read_text().split()
           for path in (ROOT/"Assets").rglob("*.asmdef") if (path.parent/"csc.rsp").is_file()}
    editor_only = re.compile(r'^-define:UNITY_EDITOR|^[-/](?:r|reference):.*(UnityEditor|\.Editor)[^/]*\.dll"?$', re.I)
    clock, failed, csc = time.monotonic(), [], compiler()
    pending, reused = [], []
    cacheable = all(FILE_OPTION.match(s) or VALUE_OPTION.match(s) for s in sum(own.values(), settings+tools))
    hashes = ReleaseDigests(folder/"digests.json") if cacheable else None

    def fingerprint(path):
        # Pin the first observation across targets so verify catches mid-run edits.
        if path not in hashes.seen:
            hashes(path)
        return bytes.fromhex(hashes.current[hashes.seen[path]])

    compiler_key = hashlib.sha256(repr(csc).encode())
    if cacheable:
        for path in [*map(Path, csc), *sorted(Path(csc[-1]).parent.glob("Microsoft.CodeAnalysis*.dll"))]:
            compiler_key.update(fingerprint(path))

    # A reference assembly includes the internals visible to the next ones,
    # but doesn't change when just a method body changes.
    def reference(output):
        return output.with_suffix(".ref.dll") if use_reference else output

    def outputs(output):
        return (output, reference(output)) if use_reference and output.stem != TOOLS else (output,)

    def signatures(output):
        return b"".join(fingerprint(path) for path in outputs(output))

    def start(name, output, settings, sources, upstream=b""):
        output.parent.mkdir(parents=True, exist_ok=True)
        rsp = output.with_suffix(".rsp")
        flags = [f'-out:"{output}"']
        if len(outputs(output)) > 1:
            flags.append(f'-refout:"{reference(output)}"')
        content = "\n".join(settings+flags+[f'"{p}"' for p in sources])
        key = compiler_key.copy()
        key.update(upstream+content.encode())
        stamp = output.with_suffix(".sha256")
        if cacheable:
            for path in [*dependencies(settings), *sources]:
                key.update(fingerprint(path))
            saved = compile_record(output, key.digest())
            if saved and all(path.is_file() for path in outputs(output)):
                if saved == key.digest()+signatures(output):
                    reused.append(name)
                    return name, output, key.digest(), None
                for path in outputs(output):
                    del hashes.seen[path]  # hash replacements below
        stamp.unlink(missing_ok=True)
        for path in outputs(output):
            path.unlink(missing_ok=True)
        rsp.write_text(content)
        # A shared compiler client can spend 20 seconds waiting for its
        # server. Run Roslyn directly on misses. Hits skip it altogether.
        process = subprocess.Popen(csc+["-noconfig", f"@{rsp}"], cwd=STAGE,
                                   stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        return name, output, key.digest(), process

    def finish(name, output, digest, process):
        if process is None:
            return digest
        errors = [l for l in process.communicate()[0].splitlines() if re.search(r"error CS\d{4}", l)]
        for line in errors[:30]:
            say(f"  [{name}] "+line.replace(str(ROOT)+"/", ""))
        if process.returncode or errors or any(not p.is_file() or not p.stat().st_size for p in outputs(output)):
            detail = f"{len(errors)} errors" if errors else (
                f"exit {process.returncode}" if process.returncode else "missing output")
            failed.append(f"{name} ({detail})")
            return None
        if cacheable:
            pending.append((output.with_suffix(".sha256"), digest+signatures(output)))
        return digest

    player_settings = [l for l in settings if not editor_only.search(l)]
    # Two chains side by side. A broken assembly ends its own chain.
    chains = {"player": player_settings+["-define:SILTLINE_CHECKS"], "editor": settings}
    built = {target: [] for target in chains}
    for name, sources in parts.items():
        runs = []
        try:
            for target, flags in chains.items():
                before = built[target]
                if before is None or name == TOOLS and target == "player":
                    continue
                title = {GAME: target, TOOLS: "editor-tools"}.get(name, f"{target} {name}")
                # Assembly names stay Unity's, so InternalsVisibleTo still applies.
                runs.append((target, start(title, folder/target/f"{name}.dll",
                                           (tools if name == TOOLS else flags)+own.get(name, [])+[f'-r:"{reference(path)}"' for path, _ in before],
                                           sources, b"" if use_reference else b"".join(key for _, key in before))))
        finally:
            for target, run in runs:
                key = finish(*run)
                built[target] = [*built[target], (run[1], key)] if key else None
    if cacheable:
        hashes.verify()
        hashes.save()
    for stamp, record in pending:
        stamp.write_bytes(record)
    if failed:
        raise Failure("compile errors in "+", ".join(failed))
    return f"player, editor and editor tools compile ({seconds(time.monotonic()-clock)}, {len(reused)} reused)"


def main(argv=None):
    global STAGE
    parser = argparse.ArgumentParser(prog="siltline", description=__doc__.split("\n\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("compile", help="compile player and editor scripts with Unity's csc (seconds)")
    check = sub.add_parser("check", help="run the editor field checks")
    check.add_argument("names", nargs="?", type=check_names, default=["all"],
                       help="comma-separated checks, e.g. Battle,Soak (default: all)")
    check.add_argument("--timeout", type=float, default=1800)
    watch = sub.add_parser("watch", help="rerun focused checks in a warm editor on C# saves")
    watch.add_argument("names", type=check_names)
    watch.add_argument("--idle", type=float, default=120, help="seconds of inactivity before closing the editor")
    watch.add_argument("--timeout", type=float, default=1800, help="maximum session length in seconds")
    build = sub.add_parser("build", help="build the Mono check player (default) or the IL2CPP release player")
    build.add_argument("--release", action="store_true", help=f"IL2CPP into {RELEASE_APP.relative_to(ROOT)}")
    build.add_argument("--dev", action="store_true", help="development player (profiler markers, hitch traces)")
    build.add_argument("--player-checks", action="store_true",
                       help="include Mac scenarios (automatic for Mono, development and --scenarios, separate from packages)")
    build.add_argument("--out", help="output .app path")
    build.add_argument("--platform", choices=TARGETS, help="release to Builds/Platforms (Mac universal, Windows x64 Mono or Web)")
    package = sub.add_parser("package", help="archive and test a platform release")
    package.add_argument("platform", choices=TARGETS)
    package.add_argument("--installer", action="store_true", help="make a Holdfast disk image or self-extracting Windows download")
    package.add_argument("--small", action="store_true", help="also make a lossless .tar.xz desktop download")
    package.add_argument("--previous", type=Path, metavar="ZIP",
                         help="also package a smaller desktop update against a previous release ZIP")
    build.add_argument("--check", type=check_names, metavar="NAMES",
                       help="run Mac editor checks before building (all or comma-separated, even on reuse)")
    build.add_argument("--scenarios", type=check_names, metavar="NAMES",
                       help="run comma-separated headless scenarios on this Mac player, even on reuse")
    mode = build.add_mutually_exclusive_group()
    mode.add_argument("--reuse", action="store_true", help="reuse a verified player (default for local Mono checks under Builds)")
    mode.add_argument("--force", action="store_true", help="always run the build even if a verified player exists")
    package.add_argument("--reuse", action="store_true", help="require a current --reuse build and reuse verified archives and patches")
    build.add_argument("--timeout", type=float, default=2400)
    scenario = sub.add_parser("scenario", help="run player scenarios: "+", ".join(sorted({**SCENARIOS, **WINDOWED})))
    scenario.add_argument("names", nargs="*")
    scenario.add_argument("--isolated", action="store_true", help="start a fresh player for every scenario")
    scenario.add_argument("--app", help=f"player to run (default {CHECK_APP.relative_to(ROOT)})")
    scenario.add_argument("--timeout", type=float, default=SCENARIO_TIMEOUT, help="seconds per scenario")
    play = sub.add_parser("play", help="open the release player")
    play.add_argument("--app")
    sub.add_parser("stage", help="only stage the Unity inputs")
    sub.add_parser("import-meta", help="copy GUIDs Unity generated in staging back into Assets")
    sub.add_parser("guard", help="run the play guard in the foreground")
    argv, extra = list(sys.argv[1:] if argv is None else argv), []
    if "--" in argv:  # what follows goes to the player as is
        at = argv.index("--")
        argv, extra = argv[:at], argv[at+1:]
    options = parser.parse_args(argv)
    if extra and options.command in ("stage", "guard", "import-meta"):
        parser.error(f"{options.command} takes no player arguments")
    options.extra = extra
    if options.command == "guard":
        guard()
        return 0
    if options.command == "import-meta":
        import_meta()
        return 0
    clock = time.monotonic()
    commands = {"compile": cmd_compile, "check": cmd_check, "watch": cmd_watch, "build": cmd_build, "scenario": cmd_scenario,
                "play": cmd_play, "stage": cmd_stage, "package": cmd_package}
    default_stage = STAGE
    try:
        if options.command in ("build", "package") and options.platform in ("windows", "web"):
            STAGE = default_stage.with_name(options.platform.title()+"Build")
        summary = commands[options.command](options)
    except Failure as failure:
        say(f"siltline {options.command}: FAILED in {seconds(time.monotonic()-clock)}: {failure}")
        return 1
    finally:
        STAGE = default_stage
    say(f"siltline {options.command}: passed in {seconds(time.monotonic()-clock)}: {summary}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
