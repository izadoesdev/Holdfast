"""Run with python3 -m unittest discover -s Tools -p test_siltline_stage.py."""
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import siltline as tool


class StageTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.default = self.root/"Library"/"AlderBuild"
        for mock in (patch.multiple(tool, ROOT=self.root, STAGE=self.default,
                                    CHECK_APP=self.root/"Check.app", RELEASE_APP=self.root/"Release.app"),
                     patch.object(tool, "say"), patch.object(tool, "start_guard"),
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
