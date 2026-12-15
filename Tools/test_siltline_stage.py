"""Run with python3 -m unittest discover -s Tools -p test_siltline_stage.py."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from threading import Event
import unittest
from unittest.mock import patch

import siltline as tool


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
             patch.dict(os.environ, SILTLINE_UNITY_SLOTS="1"), patch.object(tool, "start_guard"), \
             patch.object(tool, "wait_until_not_playing") as foreground, \
             patch.object(tool, "say", side_effect=lambda _: waiting.set()), ThreadPoolExecutor(1) as workers:
            with tool.unity_slot():
                job = workers.submit(contender)
                self.assertTrue(waiting.wait(2))
                self.assertFalse(job.done())
                foreground.assert_not_called()
            with self.assertRaisesRegex(ValueError, "job failure"):
                job.result(timeout=2)
            foreground.assert_called_once()
            with tool.unity_slot():
                foreground.assert_called_once()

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
        table = {"1": ("0", player), "2": ("0", player+" -batchmode"), "3": ("0", "Editor")}
        for front in table:
            def lookup(command, **kwargs):
                output = "ASN:0x1" if command[1] == "front" else f'"pid"={front}'
                return subprocess.CompletedProcess(command, 0, stdout=output)

            with self.subTest(front=front), patch("subprocess.run", side_effect=lookup), \
                 patch.object(tool, "processes", return_value={front: table[front]}) as processes:
                expected = "1" if front == "1" else None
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
                                    CHECK_APP=self.root/"Check.app", RELEASE_APP=self.root/"Release.app"),
                     patch.object(tool, "say"), patch.object(tool, "start_guard"), patch.object(tool, "processes", return_value={}),
                     patch.object(tool, "wait_until_not_playing"),
                     patch("subprocess.Popen", side_effect=AssertionError("unexpected process"))):
            mock.start()
            self.addCleanup(mock.stop)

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

    def test_incremental_inputs_preserve_imports(self):
        src = self.root/"Assets"/"input.cs"
        src.parent.mkdir()
        src.write_text("one")
        tool.prepare()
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

    def test_restored_mtime_rename_and_delete(self):
        src = self.root/"Assets"/"a.cs"
        src.parent.mkdir()
        src.write_bytes(b"old")
        self.assertEqual(tool.stage(), (1, 0))
        dst = self.default/"Assets"/"a.cs"
        for path, content in ((src, b"new"), (dst, b"bad")):
            stamp = path.stat().st_mtime_ns
            path.write_bytes(content)
            os.utime(path, ns=(stamp, stamp))
            self.assertEqual(tool.stage(), (1, 0))
            self.assertEqual(dst.read_bytes(), b"new")
        src = src.rename(src.with_name("b.cs"))
        self.assertEqual(tool.stage(), (1, 1))
        self.assertFalse(dst.exists())
        self.assertEqual(dst.with_name("b.cs").read_bytes(), b"new")
        src.unlink()
        self.assertEqual(tool.stage(), (0, 1))
        self.assertFalse(dst.with_name("b.cs").exists())

    def test_metadata_once_per_run(self):
        data = self.root/"Contents"/"Resources"/"Data"
        mono = data/"Managed"/"Assembly-CSharp.dll"
        il2cpp = data/"il2cpp_data"/"Metadata"/"global-metadata.dat"
        names = ["camera", "zoom", "bench"]
        self.assertEqual(tool.missing_scenarios(self.root, names), [])
        for path in (mono, il2cpp):
            path.parent.mkdir(parents=True)
        mono.write_bytes("-siltline-smoke -check-camera".encode("utf-16-le"))
        il2cpp.write_bytes(b"-check-zoom")
        with patch.object(Path, "read_bytes", autospec=True, side_effect=Path.read_bytes) as read:
            self.assertEqual(tool.missing_scenarios(self.root, names), ["bench"])
            self.assertEqual(read.call_count, 2)
        il2cpp.write_bytes(b"-siltline-bench")
        self.assertEqual(tool.missing_scenarios(self.root, names), ["zoom"])
        self.assertFalse(tool.scenario_support(self.root, names)[1])
        mono.write_bytes(tool.BATCH_FLAG.encode("utf-16-le"))
        self.assertTrue(tool.scenario_support(self.root, names)[1])

    def test_only_consecutive_compatible_checks_share_a_process(self):
        names = "research drone load smoke flow towns zoom camera".split()
        self.assertEqual(list(tool.scenario_groups(names, False)), [[n] for n in names])
        self.assertEqual(list(tool.scenario_groups(names, True)),
                         [["research","drone"],["load"],["smoke"],["flow"],["towns"],["zoom","camera"]])

    def test_lan_waits_for_every_player_and_reports_guest_failure(self):
        from threading import Barrier
        joined = Barrier(4, timeout=5)
        paths = set()

        def launch(command, path, *args, reserved=False):
            self.assertTrue(reserved)
            seat = command[command.index("-lan-seat")+1] if "-lan-guest" in command else "host"
            paths.add((seat, path))
            joined.wait()
            return (1, "") if seat == "2" else (0, "Headless check passed")

        with patch.object(tool, "LOGS", self.root), patch.object(tool, "executable", return_value="player"), \
             patch.object(tool, "GUARD_DIR", self.root), patch.dict(os.environ, SILTLINE_UNITY_SLOTS="3"), \
             patch.object(tool, "scenario_support", return_value=([], True)), patch.object(tool,"run_logged",side_effect=launch):
            command = ["scenario", "lan", "--", "-lan-players"]
            self.assertEqual(tool.main(command+["4"]), 1)
            self.assertEqual({s for s, _ in paths}, {"host","1","2","3"})
            self.assertEqual(len({p for _, p in paths}), 4)
            paths.clear()
            joined = Barrier(2, timeout=5)
            self.assertEqual(tool.main(command[:-1]+["-lan-versus"]), 0)
            self.assertEqual({s for s, _ in paths}, {"host","1"})
            paths.clear()
            for extra in ([], ["1"], ["5"], ["bad"]):
                self.assertEqual(tool.main(command+extra), 1)
            self.assertFalse(paths)

    def test_batch_failure_does_not_skip_unstarted_checks_or_reuse_old_logs(self):
        with patch.object(tool, "LOGS", self.root), patch.object(tool, "executable", return_value="player"), \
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
