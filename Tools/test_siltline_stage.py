"""Run with python3 -m unittest discover -s Tools -p test_siltline_stage.py."""
from contextlib import redirect_stderr, redirect_stdout
import fcntl
import io
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from threading import Event
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import flow
import siltline as tool


def finished(command, body, code=0):
    """A finished process with a real log for the runner to follow."""
    Path(command[command.index("-logFile")+1]).write_text(body)
    return SimpleNamespace(returncode=code, poll=lambda: code)


class PlayGuardTests(unittest.TestCase):
    def test_lan_reservation_includes_every_peer_only_when_exclusive(self):
        peers = {str(k): ("10", f"player -batchmode -check-lan -lan-seat {k}") for k in range(4)}
        other = {"4": ("11", "player -batchmode -check-lan -lan-host"),
                 "5": ("10", "player -batchmode -check-load")}
        table = {**peers, **other}
        self.assertEqual(tool.waiting_runs(list(table), table, 3), ["4", "5"])
        self.assertEqual(tool.waiting_runs(["5", *peers], table, 3), ["2", "3"])
        self.assertEqual(tool.waiting_runs(list(peers), table, 4), [])
        orphaned = {pid: ("1", cmd) for pid, (_, cmd) in peers.items()}
        self.assertEqual(tool.waiting_runs(list(peers), orphaned, 3), ["3"])

    def test_focus_notification_wakes_but_never_releases_a_foreground_game(self):
        # Use a real pipe. Send one event while still playing, then switch
        # focus during the next subscription, before an event is delivered.
        children = []
        popen = subprocess.Popen

        def subscribe(command, **kwargs):
            child = popen([sys.executable, "-u", "-c", 'print("ASN:1"); input(); print("changed"); input()'],
                          stdin=subprocess.PIPE, **kwargs)
            children.append(child)
            return child

        def foreground():
            if len(children) == 1 and children[0].poll() is None:
                children[0].stdin.write(b"\n")
                children[0].stdin.flush()
            return len(children) < 2

        with patch.dict(os.environ, SILTLINE_IGNORE_PLAY="0"), patch.object(tool, "say"), \
             patch.object(tool, "playing", side_effect=foreground), patch("subprocess.Popen", side_effect=subscribe), \
             patch("time.sleep", side_effect=AssertionError("unexpected polling")):
            tool.wait_until_not_playing()
        self.assertEqual(len(children), 2)
        self.assertTrue(all(child.returncode is not None for child in children))

    def test_unavailable_focus_listener_falls_back_to_checking_foreground(self):
        with patch.dict(os.environ, SILTLINE_IGNORE_PLAY="0"), patch.object(tool, "say"), \
             patch.object(tool, "playing", side_effect=[True, True, False]), \
             patch("subprocess.Popen", side_effect=OSError), patch("time.sleep") as wait:
            tool.wait_until_not_playing()
        self.assertEqual(wait.call_count, 2)

    def test_busy_slot_queues_then_rechecks_foreground_and_releases_on_failure(self):
        waiting = Event()
        def contender():
            with tool.unity_slot():
                raise ValueError("job failure")

        with tempfile.TemporaryDirectory() as folder, patch.object(tool, "GUARD_DIR", Path(folder)), \
             patch.dict(os.environ, SILTLINE_UNITY_SLOTS="1", SILTLINE_IGNORE_PLAY="0"), patch.object(tool, "start_guard"), \
             patch.object(tool, "playing", return_value=None) as foreground, \
             patch.object(tool, "say", side_effect=lambda _: waiting.set()), ThreadPoolExecutor(1) as workers:
            with tool.unity_slot():
                foreground.reset_mock()
                job = workers.submit(contender)
                self.assertTrue(waiting.wait(2))
                self.assertFalse(job.done())
                foreground.assert_not_called()
            with self.assertRaisesRegex(ValueError, "job failure"):
                job.result(timeout=2)
            foreground.assert_called_once()
            with tool.unity_slot():
                self.assertEqual(foreground.call_count, 2)

    def test_windowed_wait_releases_slot_and_rechecks_both_conditions(self):
        active = True
        idle = False

        def release_game():
            nonlocal active
            with (tool.GUARD_DIR/"slot-0").open("a") as slot:
                fcntl.flock(slot, fcntl.LOCK_EX | fcntl.LOCK_NB)
            active = False

        def leave_mac(_):
            nonlocal idle, active
            # A headless job can use the pool during the idle wait.
            with tool.unity_slot():
                idle = True
                active = True

        def launched(*args):
            self.assertTrue(idle)
            self.assertFalse(active)
            return 0, ""

        with tempfile.TemporaryDirectory() as folder, patch.object(tool, "GUARD_DIR", Path(folder)), \
             patch.dict(os.environ, SILTLINE_UNITY_SLOTS="1", SILTLINE_IGNORE_PLAY="0", SILTLINE_ALLOW_WINDOW="0"), \
             patch.object(tool, "playing", side_effect=lambda: active), patch.object(tool, "say"), \
             patch.object(tool, "start_guard"), patch.object(tool, "wait_for_focus_change", release_game), \
             patch.object(tool, "idle_seconds", side_effect=lambda: 300 if idle else 0), \
             patch("subprocess.run", return_value=subprocess.CompletedProcess([], 0, stdout="Finder")), \
             patch("time.sleep", side_effect=leave_mac), patch.object(tool, "_run_logged", launched):
            tool.run_logged(["fixture", "-siltline-bench"], Path(folder)/"log", 10, tool.SCENARIO_LINES)

    def test_wait_for_departing_worker_but_refuse_an_open_editor(self):
        editor = "/Applications/Unity Hub/Editor/Unity.app/Contents/MacOS/Unity -projectPath "+str(tool.STAGE)
        worker = editor+" -name AssetImportWorkerHW0 -parentPid 1"
        with patch.object(tool, "processes", side_effect=[{"2": ("1", worker)}, {}]), patch("time.sleep") as wait:
            tool.require_closed_stage()
            wait.assert_called_once()
        with patch.object(tool, "processes", return_value={"1": ("0", editor), "2": ("1", worker)}), \
             self.assertRaisesRegex(tool.Failure, "another Unity editor"):
            tool.require_closed_stage()

    def test_scoped_process_lookup(self):
        pid = str(os.getpid())
        self.assertEqual(list(tool.processes(pid)), [pid])

    def test_wait_checks_only_the_front_process_and_guard_reuses_its_table(self):
        player = "/Applications/Siltline.app/Contents/MacOS/Siltline 2027"
        current = "/Applications/Holdfast.app/Contents/MacOS/Holdfast"
        table = {"1": ("0", player), "2": ("0", current+" -batchmode"), "3": ("0", "Editor"), "4": ("0", current)}
        self.assertTrue(tool.heavy(table["2"][1]))
        for front in table:
            def lookup(command, **kwargs):
                output = "ASN:0x1" if command[1] == "front" else f'"pid"={front}'
                return subprocess.CompletedProcess(command, 0, stdout=output)

            with self.subTest(front=front), patch("subprocess.run", side_effect=lookup), \
                 patch.object(tool, "processes", return_value={front: table[front]}) as processes:
                expected = front if front in ("1", "4") else None
                self.assertEqual(tool.playing(table), expected)
                processes.assert_not_called()
                self.assertEqual(tool.playing(), expected)
                processes.assert_called_once_with(front)


class StageTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.default = self.root/"Library"/"AlderBuild"
        for mock in (patch.multiple(tool, ROOT=self.root, STAGE=self.default,
                                    LOGS=self.root, GUARD_DIR=self.root, playing=lambda: None,
                                    CHECK_APP=self.root/"Check.app", RELEASE_APP=self.root/"Release.app"),
                     patch.object(tool, "say"), patch.object(tool, "start_guard"), patch.object(tool, "processes", return_value={}),
                     patch("subprocess.Popen", side_effect=AssertionError("unexpected process"))):
            mock.start()
            self.addCleanup(mock.stop)

    def test_bad_flags_cannot_accidentally_stage(self):
        with redirect_stderr(io.StringIO()), redirect_stdout(io.StringIO()):
            for flags in (["--bad"], ["--guard", "extra"], ["--guard", "--import-meta"], ["--", "--bad"], ["--help"]):
                with self.subTest(flags=flags), self.assertRaises(SystemExit) as result:
                    tool.main(["stage", *flags])
                self.assertEqual(result.exception.code, 0 if flags == ["--help"] else 2)
        tool.start_guard.assert_not_called()
        for name, handler in (("import-meta", "import_meta"), ("guard", "guard")):
            with patch.object(tool, handler) as run:
                self.assertEqual(tool.main([name]), 0)
                run.assert_called_once_with()

    def test_dispatch_and_shared_lock(self):
        for command, stage in (("build --release --platform windows", "WindowsBuild"),
                               ("check", "AlderBuild"), ("build --release --platform web", "WebBuild"),
                               ("compile", "AlderBuild"), ("build --release --platform mac", "AlderBuild"),
                               ("build", "AlderBuild"), ("package windows", "WindowsBuild"),
                               ("package web", "WebBuild"), ("package mac", "AlderBuild")):
            def run(options):
                self.assertEqual(tool.STAGE, self.default.with_name(stage))
                with tool.StageLock(options.command) as lock:
                    self.assertEqual(Path(lock.file.name), self.default.parent/"siltline.lock")
                if stage == "WebBuild":
                    raise tool.Failure("fixture")

            with self.subTest(command=command), patch.object(tool, "cmd_"+command.split()[0], run):
                self.assertEqual(tool.main(command.split()), 1 if stage == "WebBuild" else 0)
                self.assertEqual(tool.STAGE, self.default)

    def test_stage_waits_for_game_starts_guard_and_preserves_imports(self):
        src = self.root/"Assets"/"input.cs"
        src.parent.mkdir()
        src.write_text("one")
        def wake():
            self.assertFalse((self.default/"Assets"/src.name).exists())
            tool.start_guard.assert_not_called()

        with patch.dict(os.environ, SILTLINE_IGNORE_PLAY="0"), \
             patch.object(tool, "playing", side_effect=["game", "game", None]), \
             patch.object(tool, "wait_for_focus_change", side_effect=wake) as wait:
            self.assertEqual(tool.main(["stage"]), 0)
        self.assertEqual(wait.call_count, 2)
        tool.start_guard.assert_called_once()
        cache = self.default/"Library"/"ArtifactDB"
        cache.parent.mkdir()
        cache.write_text("warm")
        with patch.object(Path, "write_bytes", side_effect=AssertionError("stats rewritten")), \
             patch.object(tool, "same_bytes", side_effect=AssertionError("warm content read")):
            self.assertEqual(tool.stage(), (0, 0))
        src.touch()
        with patch.object(Path, "write_text", side_effect=AssertionError("manifest rewritten")):
            self.assertEqual(tool.stage(), (0, 0))
            src.write_bytes(b"changed")
            self.assertEqual(tool.stage(), (1, 0))
        dst = self.default/"Assets"/src.name
        self.assertEqual(dst.read_text(), "changed")
        src.unlink()
        self.assertEqual(tool.stage(), (0, 1))
        self.assertFalse(dst.exists())
        self.assertEqual(cache.read_text(), "warm")

    def test_untracked_stage_assets_stay_recoverable_outside_unity(self):
        source = self.root/"Assets/current.cs"
        source.parent.mkdir()
        source.write_text("current")
        tool.stage()
        field = self.default/"Assets/Resources/Field"
        field.mkdir(parents=True)
        retired = field/"Portraits/retired.png"
        retired.parent.mkdir()
        meta = retired.with_suffix(".png.meta")
        retired.write_bytes(b"portrait")
        meta.write_text("retired guid")
        material = field/"kit.mat"
        material.write_text("generated")
        guid = self.default/"Assets/current.cs.meta"
        guid.write_text("current guid")

        with self.assertRaisesRegex(tool.Failure, "retired.png"):
            tool.staged_snapshot("mac", tool.ReleaseDigests())
        tool.stage()
        self.assertFalse(retired.exists())
        self.assertFalse(meta.exists())
        spare, = self.default.parent.glob("AlderBuild-untracked-*")
        self.assertEqual((spare/retired.relative_to(self.default)).read_bytes(), b"portrait")
        self.assertEqual((spare/meta.relative_to(self.default)).read_text(), "retired guid")
        self.assertEqual(material.read_text(), "generated")
        self.assertEqual(guid.read_text(), "current guid")
        self.assertEqual(tool.stage(), (0, 0))
        tool.staged_snapshot("mac", tool.ReleaseDigests())
        self.assertEqual(list(self.default.parent.glob("AlderBuild-untracked-*")), [spare])

    def test_restored_mtime_rename_and_delete(self):
        src = self.root/"Assets"/"a.cs"
        src.parent.mkdir()
        src.write_bytes(b"old")
        os.utime(src, (1, 1))
        self.assertEqual(tool.stage(), (1, 0))
        dst = self.default/"Assets"/"a.cs"
        for path, content in ((src, b"new"), (dst, b"bad")):
            stamp = path.stat().st_mtime_ns
            path.write_bytes(content)
            os.utime(path, ns=(stamp, stamp))
            self.assertEqual(tool.stage(), (1, 0))
            self.assertEqual(dst.read_bytes(), b"new")
            self.assertNotEqual(dst.stat().st_mtime_ns, stamp)
        src = src.rename(src.with_name("b.cs"))
        self.assertEqual(tool.stage(), (1, 1))
        self.assertFalse(dst.exists())
        self.assertEqual(dst.with_name("b.cs").read_bytes(), b"new")
        src = src.rename(src.with_name("B.cs"))
        self.assertEqual(tool.stage(), (1, 1))
        self.assertEqual([path.name for path in dst.parent.iterdir()], ["B.cs"])
        src.unlink()
        self.assertEqual(tool.stage(), (0, 1))
        self.assertFalse(dst.with_name("B.cs").exists())

    def test_partial_source_walk_does_not_remove_staged_inputs(self):
        source = self.root/"Assets"/"Models"/"model"
        source.parent.mkdir(parents=True)
        source.write_bytes(b"mesh")
        tool.stage()
        scan = os.scandir

        def blocked(path):
            if path == str(source.parent):
                raise PermissionError("unreadable models")
            return scan(path)

        with patch("os.scandir", blocked), self.assertRaisesRegex(tool.Failure, "unreadable models"):
            tool.stage()
        self.assertEqual((self.default/"Assets/Models/model").read_bytes(), b"mesh")
        self.assertEqual(tool.stage(), (0, 0))

    def test_interrupted_stage_recovers_only_checkout_files(self):
        added, changed, removed = (self.root/p for p in ("Assets/new.cs", "Packages/settings", "ProjectSettings/old"))
        for path in (added, changed, removed):
            path.parent.mkdir()

        def bake():
            assets = tool.STAGE/"Assets"
            assets.mkdir(exist_ok=True)
            (assets/"baked.mat").write_text("material")
            (assets/"baked.mat.meta").write_text("guid")

        copy, unlink = shutil.copy2, Path.unlink
        for stop in (added, changed, removed):
            stage = self.default/stop.name
            with self.subTest(after=stop.name), patch.object(tool, "STAGE", stage):
                changed.write_text("before")
                removed.write_text("old")
                tool.stage()
                bake()
                added.write_text("temporary script")
                changed.write_text("replacement")
                removed.unlink()

                def interrupt_copy(src, dst):
                    copy(src, dst)
                    if Path(src) == stop:
                        raise KeyboardInterrupt

                def interrupt_delete(path, **kwargs):
                    unlink(path, **kwargs)
                    if path == stage/stop.relative_to(self.root):
                        raise KeyboardInterrupt

                with patch.object(shutil, "copy2", interrupt_copy), patch.object(Path, "unlink", interrupt_delete), \
                     self.assertRaises(KeyboardInterrupt):
                    tool.stage()
                if stop == changed:
                    self.assertEqual((stage/"Packages/settings").read_text(), "before")
                if stop == added:
                    self.assertFalse((stage/"Assets/new.cs").exists())
                added.unlink()
                changed.write_text("final")
                tool.stage()
                self.assertFalse((stage/"Assets/new.cs").exists())
                self.assertEqual(tool.stage(), (0, 0))
                recovered = tool.release_inputs("mac", tool.ReleaseDigests(), staged=True)
                with patch.object(tool, "STAGE", stage/"clean"):
                    tool.stage()
                    bake()
                    self.assertEqual(recovered, tool.release_inputs("mac", tool.ReleaseDigests(), staged=True))

    def test_undo_staged_addition_recovers_checked_player_but_generated_changes_rebuild(self):
        added = self.root/"Assets"/"added.cs"
        added.parent.mkdir()
        generated = self.default/"Assets"/"generated.mat"
        staged = self.default/"Assets"/added.name
        executable = Path("Contents/MacOS/Siltline")
        player = tool.CHECK_APP/executable

        def editor(method, args, *_):
            if staged.exists():
                raise tool.Failure("script failed to compile")
            if method.endswith(".Run"):
                return "Art passed in 0 s: ok", ""
            dest = Path(args[args.index("-buildOutput")+1])
            binary = dest/executable
            binary.parent.mkdir(parents=True)
            binary.write_bytes(generated.read_bytes())
            return f"Siltline build target StandaloneOSX -> {dest}\nSiltline build Succeeded Mono 1 MB", ""

        scene = added.parent/"scene"
        scene.write_text("scene")
        tool.stage()
        generated.write_bytes(b"original")
        with patch.object(tool, "unity", side_effect=editor) as run, patch.object(tool, "verify_mac_player") as verify:
            self.assertEqual(tool.main(["build"]), 0)
            added.write_text("broken")
            self.assertEqual(tool.main(["build"]), 1)
            self.assertTrue(staged.exists())
            # Forcing a different destination cannot revoke this app's recovery.
            with patch.object(tool, "CHECK_APP", self.root/"Other.app"):
                self.assertEqual(tool.main(["build", "--force"]), 1)
            added.unlink()
            self.assertEqual(tool.main(["build"]), 0)
            self.assertTrue(staged.exists())  # Reuse without a check does not need to stage.
            verify.assert_called_with(tool.CHECK_APP)
            self.assertEqual(tool.main(["build", "--check", "Art"]), 0)
            self.assertFalse(staged.exists())
            self.assertEqual(player.read_bytes(), b"original")

            def save_and_undo():
                scene.write_text("other")
                tool.stage()
                scene.write_text("scene")
                return "saved and undone"

            with patch.object(tool, "prepare", side_effect=save_and_undo):
                self.assertEqual(tool.main(["build", "--check", "Art"]), 1)
            self.assertEqual(tool.main(["build", "--check", "Art"]), 0)
            self.assertEqual((self.default/"Assets/scene").read_text(), "scene")
            generated.write_bytes(b"modified")
            self.assertEqual(tool.main(["build"]), 0)
            self.assertEqual(player.read_bytes(), b"modified")
            self.assertEqual([call.args[0].split(".")[-1] for call in run.call_args_list],
                             ["Build", "Build", "Build", "Run", "Run", "Build"])

    def test_player_swap_rejects_late_edits_and_restores_interrupted_move(self):
        app = tool.CHECK_APP
        pending = self.root/"pending"/app.name
        record = app.with_name(".Check.app.build")
        binary = Path("Contents/MacOS/Siltline")
        for path, data in ((app, b"old"), (pending, b"new")):
            (path/binary).parent.mkdir(parents=True)
            (path/binary).write_bytes(data)
        tool.save_key(record.with_suffix(".tree"), tool.output_key(tool.release_files("mac", app)))

        def publish(edit=False):
            hashes = tool.ReleaseDigests()
            key = tool.output_key(tool.release_files("mac", pending, hashes), hashes)
            if edit:
                (pending/binary).write_bytes(b"edited after verification")
            tool.publish_player(app, pending, pending.parent, hashes, record, bundle_key=key)

        with self.assertRaises(tool.Failure):
            publish(edit=True)
        self.assertEqual((app/binary).read_bytes(), b"old")
        (pending/binary).write_bytes(b"new")
        rename = Path.rename

        def interrupt(path, target):
            rename(path, target)
            if path == app:
                raise KeyboardInterrupt

        with patch.object(Path, "rename", interrupt), self.assertRaises(KeyboardInterrupt):
            publish()
        self.assertEqual((app/binary).read_bytes(), b"old")
        publish()
        self.assertEqual((app/binary).read_bytes(), b"new")

    def test_checked_reuse_accepts_reimports_but_refuses_new_generated_inputs(self):
        source = self.root/"Assets/scene.cs"
        source.parent.mkdir()
        source.write_text("scene")
        tool.stage()
        generated = self.default/"Assets/generated.mat"
        generated.write_text("material")
        options = SimpleNamespace(check=["Art"], timeout=10)

        def check():
            hashes = tool.ReleaseDigests()
            note = tool.prepare()
            before = tool.staged_snapshot("mac", hashes)
            tool.check_reused_player(options, before, hashes, note)
            hashes.verify()

        def reimport(*args):
            replacement = generated.with_suffix(".tmp")
            replacement.write_bytes(generated.read_bytes())
            replacement.replace(generated)
            return "Art passed in 0 s: ok", ""

        def bake(*args):
            generated.with_suffix(".mat.meta").write_text("new guid")
            return reimport()

        def change_staged_code(*args):
            (generated.parent/source.name).write_text("stale")
            return reimport()

        with patch.object(tool, "unity", side_effect=bake), self.assertRaisesRegex(tool.Failure, "inputs changed"):
            check()
        with patch.object(tool, "unity", side_effect=change_staged_code), self.assertRaisesRegex(tool.Failure, "changed in staging"):
            check()
        with patch.object(tool, "unity", side_effect=reimport):
            check()
        self.assertEqual((generated.parent/source.name).read_text(), "scene")

        hashes = tool.ReleaseDigests()
        before = tool.staged_snapshot("mac", hashes)
        (generated.parent/"fresh.mat").write_text("new material")
        tool.imported_snapshot("mac", hashes, before, building=True)
        (generated.parent/"late.cs").write_text("new script")
        with self.assertRaisesRegex(tool.Failure, "late.cs"):
            tool.imported_snapshot("mac", hashes, before, building=True)

    def test_executable_uses_literal_bundle_path(self):
        def bundle(name):
            path = self.root/name/"Contents/MacOS/Siltline"
            path.parent.mkdir(parents=True)
            path.touch()
            return path

        bundle("CaptureA.app")
        app = self.root/"Capture[AB].app"
        with self.assertRaises(tool.Failure):
            tool.executable(app)
        player = bundle(app.name)
        self.assertEqual(Path(tool.executable(app)), player)

    def test_metadata_once_per_run(self):
        data = self.root/"Contents"/"Resources"/"Data"
        mono = data/"Managed"/"Assembly-CSharp.dll"
        il2cpp = data/"il2cpp_data"/"Metadata"/"global-metadata.dat"
        names = ["camera", "zoom", "bench"]
        with self.assertRaisesRegex(tool.Failure, "silent"):
            tool.scenario_support(self.root, names)
        for path in (mono, il2cpp):
            path.parent.mkdir(parents=True)
        mono.write_bytes("-siltline-smoke -check-camera".encode("utf-16-le"))
        il2cpp.write_bytes(b"-check-zoom")
        with self.assertRaisesRegex(tool.Failure, "silent"):
            tool.scenario_support(self.root, names)
        il2cpp.write_bytes((tool.SILENT_PLAYER+" -check-zoom").encode())
        with patch.object(Path, "read_bytes", autospec=True, side_effect=Path.read_bytes) as read:
            self.assertEqual(tool.missing_scenarios(self.root, names), ["bench"])
            self.assertEqual(read.call_count, 2)
        mono.write_bytes((tool.SILENT_PLAYER+" -siltline-smoke -check-camera").encode("utf-16-le"))
        il2cpp.write_bytes(b"-siltline-bench")
        self.assertEqual(tool.missing_scenarios(self.root, names), ["zoom"])
        self.assertFalse(tool.scenario_support(self.root, names)[1])
        mono.write_bytes((tool.SILENT_PLAYER+" "+tool.BATCH_FLAG).encode("utf-16-le"))
        self.assertTrue(tool.scenario_support(self.root, names)[1])
        # The scenarios may stand in any assembly the project defines.
        definition = self.root/"Assets"/"Scenarios"/"Scenarios.asmdef"
        definition.parent.mkdir(parents=True)
        definition.write_text('{"name": "Scenarios"}')
        mono.with_name("Scenarios.dll").write_bytes("-siltline-smoke -check-zoom".encode("utf-16-le"))
        self.assertNotIn("zoom", tool.missing_scenarios(self.root, names))

    def test_only_consecutive_compatible_checks_share_a_process(self):
        names = "dispatch drone load smoke flow towns zoom camera".split()
        self.assertEqual(list(tool.scenario_groups(names, False)), [[n] for n in names])
        self.assertEqual(list(tool.scenario_groups(names, True)),
                         [["dispatch","drone"],["load"],["smoke"],["flow"],["towns"],["zoom","camera"]])

    def test_windowed_completion_and_unterminated_log_lines(self):
        def finish(command, **kwargs):
            return finished(command, "2026-12-16T01:02:03.000Z|0x123|"+body, code)

        total = "HITCH total 123 frames: p50 12.0 ms"
        trace = ["--", "-hitch-trace", "out.graphicsstate"]
        with patch.object(tool, "scenario_support", return_value=([], False)), \
             patch.object(tool, "executable", return_value="fixture"), patch("subprocess.Popen", side_effect=finish), \
             patch.dict(os.environ, SILTLINE_ALLOW_WINDOW="1"):
            for name, extra, body, code, expected in (
                ("bench", [], "BENCH sim", 0, 1),
                ("bench", [], "Bench complete", 1, 1),
                ("bench", [], "Bench complete", 0, 0),
                ("hitch", [], "HITCH leg open", 0, 1),
                ("hitch", [], total, 0, 0),
                ("hitch", trace, total, 0, 1),
                ("hitch", trace, total+"\nHITCH trace saved False to out.graphicsstate", 0, 1),
                ("hitch", trace, total+"\nHITCH trace saved True to out.graphicsstate", 0, 0),
            ):
                with self.subTest(name=name, body=body, code=code):
                    self.assertEqual(tool.main(["scenario", name, *extra]), expected)

    def test_flow_times_each_launch_after_admission_and_reports_read_failure(self):
        clock = 0
        launches = []

        def admit():
            nonlocal clock
            clock += 1

        def finish(command, **kwargs):
            self.assertEqual(int(command[command.index("-flow-start-ms")+1]), clock)
            folder = Path(kwargs["env"]["SILTLINE_FLOW_DIR"])
            self.assertEqual(os.environ["SILTLINE_FLOW_DIR"], "original")
            launches.append(folder)
            if "-flow-read" in command:
                self.assertEqual((folder/"saved").read_text(), "settings")
                result = "read failed" if fail else "Headless check passed: FLOW passed"
            else:
                (folder/"saved").write_text("settings")
                result = "Headless check passed: FLOW passed"
            return finished(command, result+"\n")

        with patch.object(tool, "scenario_support", return_value=([], False)), \
             patch.object(tool, "executable", return_value="fixture"), patch("subprocess.Popen", side_effect=finish), \
             patch.object(tool, "start_guard", side_effect=admit), patch("time.time_ns", side_effect=lambda: clock*1_000_000), \
             patch.dict(os.environ, SILTLINE_FLOW_DIR="original"):
            for fail in (True, False):
                self.assertEqual(tool.main(["scenario", "flow"]), int(fail))
                self.assertFalse(launches[-1].exists())
                self.assertEqual(os.environ["SILTLINE_FLOW_DIR"], "original")
            self.assertTrue(any("flow: FAILED" in str(call) and "scenario-flow-read.log" in str(call)
                                for call in tool.say.call_args_list))

    def test_flow_keeps_full_phase_names_and_rejects_broken_samples(self):
        folder = self.root/"Logs"/"siltline"
        folder.mkdir(parents=True)
        log = folder/"scenario-flow-read.log"
        prefix = "Headless check passed: FLOW passed menu=2100.00 battle=352.41 "
        with patch.multiple(flow, root=self.root, output=self.root):
            for bad in ("local menu=", "battle=12.34", "navigation=2.00 navigation=3.00"):
                log.write_text(prefix+bad)
                with self.assertRaises(ValueError):
                    flow.measure("warm", 0)
            log.write_text(prefix+"local menu=5.67 new battle=1.08 radio navigation=9.99 navigation=3.45\n")
            sample = flow.measure("warm", 0)
            self.assertEqual(sample, {"menu": 2100, "battle": 352.41, "local menu": 5.67,
                                      "new battle": 1.08, "radio navigation": 9.99, "navigation": 3.45})

    def test_lan_waits_for_every_player_and_reports_guest_failure(self):
        from threading import Barrier
        joined = Barrier(4, timeout=5)
        paths = set()
        profiles = {}

        def launch(command, path, *args, reserved=False, cancel=None):
            self.assertTrue(reserved)
            seat = command[command.index("-lan-seat")+1] if "-lan-guest" in command else "host"
            paths.add((seat, path))
            if "-profiler-log-file" in command:
                profiles[seat] = command[command.index("-profiler-log-file")+1]
                self.assertEqual(command[command.index("-profiler-capture-frame-count")+1], "120")
            joined.wait()
            return (1, "") if seat == "2" else (0, "Headless check passed")

        with patch.object(tool, "executable", return_value="player"), patch.dict(os.environ, SILTLINE_UNITY_SLOTS="3"), \
             patch.object(tool, "scenario_support", return_value=([], True)), patch.object(tool,"run_logged",side_effect=launch):
            command = ["scenario", "lan", "--", "-lan-players"]
            profile = ["-profiler-log-file", "my captures/battle.v1.raw", "-profiler-capture-frame-count", "120"]
            self.assertEqual(tool.main(command+["4", *profile]), 1)
            self.assertEqual(profiles, {"host": profile[1], **{
                str(i): f"my captures/battle.v1-guest{i}.raw" for i in range(1, 4)}})
            self.assertEqual({s for s, _ in paths}, {"host","1","2","3"})
            self.assertEqual(len({p for _, p in paths}), 4)
            paths.clear()
            joined = Barrier(2, timeout=5)
            self.assertEqual(tool.main(command[:-1]+["-lan-versus"]), 0)
            self.assertEqual({s for s, _ in paths}, {"host","1"})
            paths.clear()
            for extra in ([], ["1"], ["5"], ["bad"]):
                self.assertEqual(tool.main(command+extra), 1)
            for extra in (profile[:1], profile[:1]+profile[2:], profile+profile):
                self.assertEqual(tool.main(command+["2", *extra]), 1)
            self.assertFalse(paths)

    def test_lan_recovery_requires_matching_state_at_the_same_tick(self):
        def launch(path, args, **kwargs):
            role = "Host" if "-lan-host" in args else "Guest"+args[-1]
            stamp = guest if role == "Guest2" else "310, hash ABCDEF07"
            path.write_text(f"LAN {role} confirmed recovery tick {stamp}\nHeadless check passed: LAN")
            return True

        for guest in ("", "309, hash ABCDEF07", "310, hash ABCDEF08"):
            with self.assertRaises(tool.Failure):
                tool.run_lan(self.root/"host.log", ["-lan-players", "4"], launch)
        guest = "310, hash ABCDEF07"
        self.assertTrue(tool.run_lan(self.root/"host.log", ["-lan-players", "4"], launch))

    def test_failed_lan_host_stops_its_waiting_guest_and_releases_the_pool(self):
        running, stopped = Event(), Event()

        def wait(timeout):
            running.set()
            if not stopped.wait(timeout):
                raise subprocess.TimeoutExpired("guest", timeout)

        def launch(command, **kwargs):
            if fail and "-lan-guest" in command:
                return SimpleNamespace(pid="guest", poll=lambda: -1 if stopped.is_set() else None,
                                       wait=wait, send_signal=lambda sig: stopped.set())
            if fail:
                self.assertTrue(running.wait(2))
                return finished(command, "host failed\n", 1)
            return finished(command, "Headless check passed: LAN\n")

        with patch.object(tool, "scenario_support", return_value=([], False)), \
             patch.object(tool, "executable", return_value="fixture"), patch("subprocess.Popen", side_effect=launch), \
             patch.dict(os.environ, SILTLINE_UNITY_SLOTS="1"), ThreadPoolExecutor(1) as pool:
            fail = True
            self.assertEqual(pool.submit(tool.main, ["scenario", "lan", "--timeout", "5"]).result(timeout=3), 1)
            self.assertTrue(stopped.is_set())
            fail = False
            self.assertEqual(tool.main(["scenario", "lan"]), 0)

    def test_overlapping_batch_and_single_runs_cannot_share_a_log(self):
        running, waiting, release = Event(), Event(), Event()

        def launch(command, path, *args, **kwargs):
            if tool.BATCH_FLAG in command:
                running.set()
                self.assertTrue(release.wait(5))
                return 1, "Siltline scenario begin smoke\nexception\n"
            path.write_text("Headless check passed")
            return 0, path.read_text()

        def report(message):
            if message.startswith("Waiting"):
                waiting.set()

        with patch.object(tool, "executable", return_value="fixture"), patch.object(tool, "say", report), \
             patch.object(tool, "scenario_support", return_value=([], True)), \
             patch.object(tool, "run_logged", side_effect=launch), ThreadPoolExecutor(2) as pool:
            batch = pool.submit(tool.main, ["scenario", "smoke", "camera"])
            try:
                self.assertTrue(running.wait(2))
                single = pool.submit(tool.main, ["scenario", "smoke"])
                self.assertTrue(waiting.wait(2))
                self.assertFalse(single.done())
                self.assertEqual(tool.main(["scenario", "zoom"]), 0)
            finally:
                release.set()
            self.assertEqual(batch.result(timeout=2), 1)
            self.assertEqual(single.result(timeout=2), 0)
            self.assertEqual((self.root/"scenario-smoke.log").read_text(), "Headless check passed")

    def test_batch_failure_does_not_skip_unstarted_checks_or_reuse_old_logs(self):
        with patch.object(tool, "executable", return_value="player"), \
             patch.object(tool, "scenario_support", return_value=([], True)):
            one = "Siltline scenario begin smoke\nHeadless check passed\nSiltline scenario passed smoke\n"
            two = one.replace("smoke", "camera")
            names = ["smoke", "camera"]
            for body, passed in [(one+two, 2), (one, 1), (two+one, 0), (one+one, 1),
                                 (one+two+two, 1), (one+two.replace("Headless check passed",""), 1)]:
                self.assertEqual(tool.batch_results(names, body), passed)
            old = self.root/"scenario-zoom.log"
            old.write_text("stale success")
            first = one+"Siltline scenario begin camera\nexception\n"
            with patch.object(tool, "run_logged", side_effect=[(1, first), (0, "Headless check passed")]) as run:
                self.assertEqual(tool.main(["scenario", *names, "zoom"]), 1)
                self.assertEqual(run.call_count, 2)
                self.assertIn("-check-zoom", run.call_args.args[0])
                self.assertFalse(old.exists())
                self.assertEqual((self.root/"scenario-camera.log").read_text(), "exception\n")
            for flags in (["--isolated"], ["--","-clip"]):
                with patch.object(tool, "run_logged", return_value=(0, "Headless check passed")) as run:
                    self.assertEqual(tool.main(["scenario", *names, *flags]), 0)
                    self.assertEqual(run.call_count, 2)
