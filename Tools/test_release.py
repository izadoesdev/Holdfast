"""Run with python3 -m unittest discover -s Tools -p test_release.py."""
import os
from functools import partial
from http.client import HTTPConnection
from http.server import ThreadingHTTPServer
from pathlib import Path
import random
import shutil
import subprocess
from tempfile import TemporaryDirectory
from threading import Thread
import time
import unittest
from unittest.mock import patch
import zipfile

import siltline as tool
from serve_web import WebFiles


class WebServing(unittest.TestCase):
    def test_local_transfer_preserves_content_headers_and_conditional_get(self):
        with TemporaryDirectory() as root, patch.object(WebFiles, "log_message"), \
             ThreadingHTTPServer(("127.0.0.1", 0), partial(WebFiles, directory=root)) as server:
            data = bytes(range(256))*4097
            Path(root, "test.wasm").write_bytes(data)
            worker = Thread(target=server.serve_forever, args=(.01,))
            worker.start()
            client = HTTPConnection(*server.server_address, timeout=5)
            try:
                client.request("GET", "/test.wasm")
                reply = client.getresponse()
                self.assertEqual(reply.getheader("Content-Type"), "application/wasm")
                self.assertEqual(reply.read(), data)
                client.request("GET", "/test.wasm", headers={"If-Modified-Since": reply.getheader("Last-Modified")})
                self.assertEqual(client.getresponse().status, 304)
                client.request("GET", "/")
                self.assertIn(b"test.wasm", client.getresponse().read())
            finally:
                client.close()
                server.shutdown()
                worker.join()


class Release(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        root = Path(tmp.name).resolve()
        self.source = root/"Assets"/"scene"
        self.version = root/"ProjectSettings"/"ProjectVersion.txt"
        for path in (self.source, self.version, root/"Packages"/"manifest.json",
                     root/"Tools"/"serve_web.py", root/"Tools"/"Web-README.md"):
            path.parent.mkdir(exist_ok=True)
            path.write_text("one")
        self.outputs = root/"Builds"/"Platforms"
        self.archive = self.outputs/"Siltline-windows.zip"
        self.player = self.outputs/"Windows"/"Siltline.exe"
        self.payload = b"data"
        mocks = patch.multiple(tool, ROOT=root, STAGE=root/"Library"/"AlderBuild",
                               PLATFORMS=self.outputs, LOGS=root/"Logs",
                               RELEASE_APP=root/"Local.app", CHECK_APP=root/"Check.app",
                               wait_until_not_playing=lambda: None, start_guard=lambda: None,
                               prepare=tool.stage, say=lambda _: None)
        mocks.start()
        self.addCleanup(mocks.stop)
        unity = patch.object(tool, "unity", side_effect=self.fake_build)
        self.unity = unity.start()
        self.addCleanup(unity.stop)

    def fake_build(self, method, args, *rest):
        self.stage = tool.STAGE
        (self.stage/"Assets"/"generated.mat").touch()
        target, app = args[1], Path(args[3])
        if target == "StandaloneWindows64":
            app.write_bytes(b"exe")
            (app.parent/"UnityPlayer.dll").write_bytes(b"dll")
            (app.parent/"MonoBleedingEdge").mkdir(exist_ok=True)
            (app.parent/"Siltline_Data").mkdir(exist_ok=True)
            (app.parent/"Siltline_Data"/"data").write_bytes(self.payload)
        elif target == "WebGL":
            (app/"Build").mkdir(parents=True, exist_ok=True)
            (app/"index.html").write_text("game")
            (app/"TemplateData").mkdir(exist_ok=True)
            (app/"TemplateData"/"style.css").write_text("canvas { display: block }")
        else:
            (app/"Contents"/"MacOS").mkdir(parents=True, exist_ok=True)
            (app/"Contents"/"MacOS"/"Siltline 2027").write_bytes(b"exe")
        return f"Siltline build target {target} -> {app}\nSiltline build Succeeded Mono 10 MB", ""

    def build(self, platform="windows", expected=0):
        self.assertEqual(tool.main(["build", "--release", "--platform", platform, "--reuse"]), expected)

    def package(self, expected=0):
        self.assertEqual(tool.main(["package", "windows", "--reuse"]), expected)

    def test_web_finish_keeps_template_and_is_repeatable(self):
        self.build("web")
        web = self.outputs/"Web"
        style = web/"TemplateData"/"style.css"
        styled = style.read_text()
        self.assertTrue(styled.startswith("canvas { display: block }"))
        self.assertGreater(len(styled), len("canvas { display: block }"))
        tool.finish_web(web)
        self.assertEqual(style.read_text(), styled)

    def test_repeat_and_archive_integrity(self):
        self.build()
        (self.player.parent/"debug.pdb").write_bytes(b"symbols")
        self.package()
        with zipfile.ZipFile(self.archive) as packed:
            self.assertNotIn("debug.pdb", packed.namelist())
        with patch.object(tool, "write_archive", side_effect=AssertionError):
            self.build()
            self.package()
        self.unity.assert_called_once()
        self.archive.write_bytes(b"corrupt")
        self.package()
        self.assertTrue(zipfile.is_zipfile(self.archive))

    def test_shader_error_keeps_previous_player_and_retries(self):
        self.build()
        self.source.write_text("changed terrain")
        self.payload = b"new terrain"
        def failed_shader(*args):
            text, timing = self.fake_build(*args)
            return text+"\nShader error in 'Siltline/Amber ground': syntax error (on metal)", timing
        self.unity.side_effect = failed_shader
        self.build(expected=1)
        data = self.player.parent/"Siltline_Data"/"data"
        self.assertEqual(data.read_bytes(), b"data")
        self.unity.side_effect = self.fake_build
        self.build()
        self.assertEqual(data.read_bytes(), self.payload)

    def test_dirty_inputs_and_staging(self):
        self.build()
        times = self.source.stat()
        self.source.write_text("two")
        os.utime(self.source, ns=(times.st_atime_ns, times.st_mtime_ns))
        self.package(1)
        self.build()
        self.assertEqual((self.stage/"Assets"/"scene").read_text(), "two")
        self.source.unlink()
        self.build()
        self.version.write_text("new editor")
        self.build()
        (self.stage/"Assets"/"generated.mat").write_text("new")
        self.build()
        self.assertEqual(self.unity.call_count, 5)

    def test_cache_recovery_and_same_size_replacement(self):
        self.build()
        self.package()
        cache = self.stage/"release-digests.json"
        cache.write_bytes(b"truncated")
        self.package()
        with patch.object(tool, "digest", side_effect=AssertionError("warm hit read file contents")):
            self.build()
            self.package()
        times = self.player.stat()
        replacement = self.player.with_suffix(".new")
        replacement.write_bytes(b"new")
        os.utime(replacement, ns=(times.st_atime_ns, times.st_mtime_ns))
        replacement.replace(self.player)
        self.package(1)
        self.build()
        self.assertEqual(self.unity.call_count, 2)

    def test_changes_during_and_after_hash(self):
        hashes = tool.ReleaseDigests()
        digest = tool.digest

        def edit(path):
            result = digest(path)
            path.write_text("two")
            return result

        with patch.object(tool, "digest", side_effect=edit), self.assertRaises(tool.Failure):
            hashes(self.source)
        hashes(self.source)
        self.source.write_text("new")
        with self.assertRaises(tool.Failure):
            hashes.verify()

    def test_stale_outputs_are_not_carried_forward(self):
        self.build()
        extra = self.player.parent/"obsolete.dll"
        extra.write_bytes(b"old")
        self.package(1)
        self.build()
        self.assertFalse(extra.exists())
        self.assertTrue(list(self.outputs.glob(".previous-*/Windows/obsolete.dll")))
        self.player.write_bytes(b"bad")
        self.package(1)
        self.build()
        self.player.unlink()
        self.build()
        self.assertEqual(self.unity.call_count, 4)

    def test_failed_rebuild_and_midbuild_edit(self):
        self.build()
        self.source.write_text("different")
        self.unity.side_effect = tool.Failure("failed")
        self.build(expected=1)
        self.assertEqual(self.player.read_bytes(), b"exe")
        self.assertEqual(tool.main(["build", "--release", "--platform", "windows"]), 1)
        self.package(1)

        def changed(*args):
            self.source.write_text("edited")
            return self.fake_build(*args)

        self.unity.side_effect = changed
        self.build(expected=1)
        self.package(1)
        self.unity.side_effect = self.fake_build
        self.build()
        self.package()
        self.assertFalse(list(self.outputs.glob(".previous-*")))

    def test_failed_verification_preserves_zip(self):
        self.build()
        self.package()
        old = self.archive.read_bytes()
        with patch.object(zipfile.ZipFile, "testzip", return_value="broken"):
            self.assertEqual(tool.main(["package", "windows"]), 1)
        self.assertEqual(self.archive.read_bytes(), old)

        write = tool.write_archive

        def changed(*args):
            write(*args)
            self.player.write_bytes(b"changed")

        with patch.object(tool, "write_archive", side_effect=changed):
            self.assertEqual(tool.main(["package", "windows"]), 1)
        self.assertEqual(self.archive.read_bytes(), old)

    def test_opt_in_and_platform_settings(self):
        self.assertEqual(tool.main(["build", "--dev", "--reuse"]), 1)
        self.assertEqual(tool.main(["build", "--release", "--platform", "web", "--check", "Art"]), 1)
        for _ in range(2):
            self.assertEqual(tool.main(["build", "--release", "--platform", "windows"]), 0)
        self.package(1)
        self.build("mac")
        self.assertEqual(self.unity.call_args.args[1][-2:], ["-il2cpp", "-universal"])
        self.build("web")
        self.build("web")
        (tool.ROOT/"Tools"/"serve_web.py").write_text("changed")
        self.build("web")
        self.assertEqual(self.unity.call_count, 5)

    def test_check_player_reuses_only_its_own_verified_bundle(self):
        self.assertEqual(tool.main(["build"]), 0)
        self.assertEqual(tool.main(["build"]), 0)
        self.unity.assert_called_once()
        player = Path(tool.executable(tool.CHECK_APP))
        player.write_bytes(b"bad")
        self.assertEqual(tool.main(["build"]), 0)
        self.assertEqual(player.read_bytes(), b"exe")
        self.assertEqual(tool.main(["build", "--force"]), 0)
        self.assertEqual(tool.main(["build"]), 0)
        self.assertEqual(self.unity.call_count, 3)
        self.source.write_text("edit")
        self.unity.side_effect = tool.Failure("bad script")
        self.assertEqual(tool.main(["build"]), 1)
        self.assertEqual(player.read_bytes(), b"exe")
        self.unity.side_effect = self.fake_build
        self.assertEqual(tool.main(["build"]), 0)
        self.assertEqual(self.unity.call_count, 5)

    def test_undo_failed_local_build_rechecks_signature_and_requested_checks(self):
        args = ["build"]
        self.assertEqual(tool.main(args), 0)
        record = tool.CHECK_APP.with_name(".Check.app.build")
        verified = record.read_bytes()
        self.source.write_text("broken")
        self.unity.side_effect = tool.Failure("compile failed")
        for _ in range(2):
            self.assertEqual(tool.main(args), 1)
        self.assertTrue(tool.matches(record, "incomplete"))
        self.source.write_text("one")
        with patch("subprocess.run", side_effect=subprocess.CalledProcessError(1, "codesign")):
            self.assertEqual(tool.main(args), 1)
        self.assertTrue(tool.matches(record, "incomplete"))
        self.unity.side_effect = None
        checked = args+["--check", "Art"]
        with patch("subprocess.run") as verify:
            self.unity.return_value = ("Art FAILED: missing", "")
            self.assertEqual(tool.main(checked), 1)
            self.assertTrue(tool.matches(record, "incomplete"))
            self.unity.return_value = ("Art passed in 0 s: ok", "")
            self.assertEqual(tool.main(checked), 0)
            self.assertEqual(verify.call_count, 2)
            verify.assert_called_with(["codesign", "--verify", "--deep", "--strict", tool.CHECK_APP], check=True)
            self.assertEqual([c.args[0].split(".")[-1] for c in self.unity.call_args_list],
                             ["Build", "Build", "Build", "Run", "Run"])
        self.assertEqual(verified, record.read_bytes())

    def test_local_recovery_refuses_a_modified_bundle_or_failed_force(self):
        args = ["build"]
        self.assertEqual(tool.main(args), 0)
        self.source.write_text("broken")
        self.unity.side_effect = tool.Failure("compile failed")
        self.assertEqual(tool.main(args), 1)
        self.source.write_text("one")
        player = Path(tool.executable(tool.CHECK_APP))
        player.write_bytes(b"bad")
        self.unity.side_effect = self.fake_build
        with patch("subprocess.run", side_effect=AssertionError("attempted recovery")):
            self.assertEqual(tool.main(args), 0)
            self.assertEqual(player.read_bytes(), b"exe")
            self.unity.side_effect = tool.Failure("force failed")
            self.assertEqual(tool.main(args+["--force"]), 1)
            self.unity.side_effect = self.fake_build
            self.assertEqual(tool.main(args), 0)
            self.assertEqual(self.unity.call_count, 5)

    def test_custom_builds_include_output_and_backend(self):
        first = ["build", "--reuse", "--out", str(tool.ROOT/"First.app")]
        second = ["build", "--reuse", "--out", str(tool.ROOT/"Second.app")]
        for args in (first, second, first, first+["--release"], second, first+["--release"], first):
            self.assertEqual(tool.main(args), 0)
        self.assertEqual(self.unity.call_count, 4)

    def test_local_capture_copies_verified_player_and_never_shares_writes(self):
        root = tool.ROOT/"Builds"

        def build(name, *flags):
            app = root/name/"Siltline.app"
            self.assertEqual(tool.main(["build", "--out", str(app), *flags]), 0)
            return Path(tool.executable(app))

        def copy(command, check):
            if command[0] == "ditto":
                shutil.copytree(command[-2], command[-1])
            else:
                self.assertEqual(command[:-1], ["codesign","--verify","--deep","--strict"])
                self.assertTrue(Path(tool.executable(command[-1])).exists())
            return subprocess.CompletedProcess(command, 0)

        first = build("A")
        with patch("subprocess.run", side_effect=copy) as run:
            other = build("B")
            build("B")
            self.assertEqual(run.call_count, 2)
            self.unity.assert_called_once()
            self.unity.side_effect = None
            self.unity.return_value = ("Art passed in 0 s: assets\nSpatialAudio passed in 1 s: ok\n", "")
            checked = build("Checked", "--check", "Art,SpatialAudio")
            self.assertEqual(checked.read_bytes(), first.read_bytes())
            self.assertTrue(self.unity.call_args.args[0].endswith(".Run"))
            self.unity.side_effect = self.fake_build
            other.write_bytes(b"edit")
            self.assertEqual(first.read_bytes(), b"exe")
            first.write_bytes(b"damaged")
            self.assertEqual(build("C").read_bytes(), b"exe")
            self.source.write_text("changed")
            build("D")
            build("E", "--force")
            build("F", "--release", "--reuse")
            self.assertEqual(self.unity.call_count, 6)
            self.assertEqual(run.call_count, 4)

    def test_checked_copy_refuses_partial_checks_and_an_edit_during_checks(self):
        first = tool.ROOT/"Builds"/"First"/"Siltline.app"
        checked = first.parent.parent/"Checked"/first.name
        self.assertEqual(tool.main(["build", "--out", str(first)]), 0)
        args = ["build", "--out", str(checked), "--check", "Art,SpatialAudio"]

        def run(method, *rest):
            self.assertTrue(method.endswith(".Run"))
            if self.unity.call_count == 2:
                return "Art passed in 0 s: assets\n", ""
            self.source.write_text("changed while testing")
            return "Art passed in 0 s: assets\nSpatialAudio passed in 1 s: ok\n", ""

        self.unity.side_effect = run
        with patch("subprocess.run", side_effect=AssertionError("copied a stale player")):
            for _ in range(2):
                self.assertEqual(tool.main(args), 1)
                self.assertFalse(checked.exists())
        self.assertEqual(self.unity.call_count, 3)
        self.assertEqual(Path(tool.executable(first)).read_bytes(), b"exe")

    def test_scenarios_use_exact_built_player_and_rerun_on_hit(self):
        args = ["build", "--release", "--reuse", "--scenarios", "smoke,research"]
        with patch.object(tool, "cmd_scenario", return_value="passed") as run:
            self.assertEqual(tool.main(["build","--scenarios","bench"]), 1)
            self.assertEqual(tool.main(args+["--platform","windows"]), 1)
            self.unity.assert_not_called()
            self.assertEqual(tool.main(args), 0)
            run.side_effect = tool.Failure("scenario failed")
            self.assertEqual(tool.main(args), 1)
            self.unity.assert_called_once()
            self.assertEqual(run.call_count, 2)
            self.assertEqual(run.call_args.args[0].names, ["smoke","research"])
            self.assertEqual(run.call_args.args[0].app, tool.RELEASE_APP)

    def test_checks_share_editor_on_rebuild_and_always_run_on_hits(self):
        passed = "Art passed in 0 s: assets\nSpatialAudio passed in 1 s: ok\n"

        def session(method, args, *rest):
            self.assertEqual(args[-2:], ["-check", "Art,SpatialAudio"])
            if method.endswith(".Run"):
                return passed, ""
            log, timing = self.fake_build(method, args, *rest)
            return passed+log, timing

        self.unity.side_effect = session
        command = ["build", "--check", "Art,SpatialAudio"]
        self.assertEqual(tool.main(command), 0)
        self.assertEqual(tool.main(command), 0)
        self.assertEqual([c.args[0].split(".")[-1] for c in self.unity.call_args_list], ["Build", "Run"])
        passed = "Art passed in 0 s: assets\n"
        self.assertEqual(tool.main(command), 1)
        self.source.write_text("change")
        self.assertEqual(tool.main(command), 1)
        self.assertTrue(tool.matches(tool.ROOT/".Check.app.build", "incomplete"))
        passed += "SpatialAudio passed in 1 s: ok\n"
        self.assertEqual(tool.main(command), 0)
        self.assertTrue(self.unity.call_args.args[0].endswith(".Build"))

    def test_full_checks_require_full_result(self):
        self.unity.side_effect = None
        self.unity.return_value = ("Art passed in 1 s: results", "")
        self.assertEqual(tool.main(["check"]), 1)
        self.unity.return_value = ("Alder passed: complete", "")
        self.assertEqual(tool.main(["check"]), 0)
        self.unity.return_value = ("Art passed in 1 s: results\nArt FAILED: failure", "")
        self.assertEqual(tool.main(["check", "Art"]), 1)

    @unittest.skipUnless(os.getenv("SILTLINE_RELEASE_FIXTURE"), "optional timing fixture")
    def test_fixture(self):
        rng = random.Random(42)
        for i in range(256):
            (self.source.parent/str(i)).write_bytes(rng.randbytes(128*1024))
        self.payload = rng.randbytes(48*1024**2) + bytes(16*1024**2)
        for label in ("cold", "repeat"):
            start = time.perf_counter()
            self.build()
            middle = time.perf_counter()
            self.package()
            print(f"{label}: simulated build {middle-start:.3f}s, package {time.perf_counter()-middle:.3f}s")
        self.unity.assert_called_once()
