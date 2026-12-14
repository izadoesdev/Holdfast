"""python3 -m unittest discover -s Tools -p test_compile.py (no Unity needed)."""
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

if __package__:
    from . import siltline as cli
else:
    import siltline as cli


class CompileTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = Path(temp.name)
        stage = root/"stage"
        self.bee = stage/"Library/Bee/artifacts"
        self.bee.mkdir(parents=True)
        self.ref = stage/"required lib.dll"
        self.ref.write_bytes(b"first")
        self.game = root/"Assets/Game.cs"
        self.tools = root/"Assets/Editor/Tools.cs"
        self.tools.parent.mkdir(parents=True)
        for path in (self.game, self.tools):
            path.write_text("class A {}")
        self.calls = stage/"calls"
        self.csc = root/"compiler.py"
        self.csc.write_text('''
from pathlib import Path
import sys
rsp = Path(sys.argv[-1][1:])
name = "tools" if rsp.stem.endswith("-Editor") else rsp.parent.name
with open("calls", "a") as calls:
    print(name, file=calls)
if name == "editor" and Path("fail").exists():
    sys.exit(1)
if not Path("no-output").exists():
    rsp.with_suffix(".dll").write_bytes(b"compiled")
''')
        mock = patch.multiple(cli, ROOT=root, STAGE=stage, LOGS=root/"logs",
                              compiler=lambda: [sys.executable, str(self.csc)])
        mock.start()
        self.addCleanup(mock.stop)
        self.rsp = self.graph(1)

    def graph(self, age, game="", tools="", target="STANDALONE_OSX"):
        folder = self.bee/str(age)
        folder.mkdir()
        rsp = folder/"Assembly-CSharp.rsp"
        defines = f"-define:UNITY_EDITOR\n-define:UNITY_{target}\n"
        rsp.write_text(f'{defines}-define:AGE_{age}\n-r:"required lib.dll"\n'
                       f'-out:"old.dll"\n"gone.cs"\n{game}')
        os.utime(rsp, (age, age))
        (folder/"Assembly-CSharp-Editor.rsp").write_text(
            defines+'-r:"old/Assembly-CSharp.ref.dll"\n'+tools)
        return rsp

    def compile(self, *expected, fails=False):
        self.calls.unlink(missing_ok=True)
        if fails:
            with self.assertRaises(cli.Failure):
                cli.cmd_compile(None)
        else:
            cli.cmd_compile(None)
        calls = self.calls.read_text().splitlines() if self.calls.exists() else []
        self.assertCountEqual(calls, expected)

    def test_latest_complete_graph(self):
        self.graph(2)
        self.graph(3, tools='-reference:"missing.dll"')
        self.graph(4, game='-r:"missing.dll"')
        self.graph(5).write_text("-define:PLAYER")
        game, tools, use_reference = cli.unity_settings()
        self.assertFalse(use_reference)
        defines = ["-define:UNITY_EDITOR", "-define:UNITY_STANDALONE_OSX"]
        self.assertEqual(game, defines+["-define:AGE_2", '-r:"required lib.dll"'])
        self.assertEqual(tools, defines)
        self.ref.unlink()
        with self.assertRaisesRegex(cli.Failure, "required lib.dll"):
            cli.cmd_compile(None)
        self.assertFalse(self.calls.exists())

    def test_newer_legacy_graphs_cannot_change_the_mac_target(self):
        self.graph(2, target="WEBGL")
        self.graph(3, target="STANDALONE_WIN")
        mismatch = self.graph(4).with_name("Assembly-CSharp-Editor.rsp")
        mismatch.write_text(mismatch.read_text().replace("STANDALONE_OSX", "WEBGL"))
        game, tools, _ = cli.unity_settings()
        self.assertIn("-define:AGE_1", game)
        self.assertIn("-define:UNITY_STANDALONE_OSX", tools)
        self.rsp.unlink()
        with self.assertRaisesRegex(cli.Failure, "siltline.py check"):
            cli.cmd_compile(None)
        self.assertFalse(self.calls.exists())

    def test_reuse_and_transitive_invalidation(self):
        all_targets = ("player", "editor", "tools")
        self.compile(*all_targets)
        self.compile()
        self.tools.write_text("class B {}")
        self.compile("tools")
        self.game.write_text("class B {}")
        self.compile(*all_targets)
        self.ref.write_bytes(b"other")
        self.compile(*all_targets)
        self.rsp.write_text(self.rsp.read_text()+"-define:UNITY_EDITOR_OSX\n")
        self.compile("editor", "tools")
        self.csc.write_text(self.csc.read_text()+"\n")
        self.compile(*all_targets)
        (cli.LOGS/"compile/player/Assembly-CSharp.dll").write_bytes(b"tampered")
        self.compile("player")
        (cli.LOGS/"compile/editor/Assembly-CSharp-Editor.dll").unlink()
        self.compile("tools")

    def test_no_tools_after_failed_or_missing_editor(self):
        self.compile("player", "editor", "tools")
        self.game.write_text("changed")
        (cli.STAGE/"fail").touch()
        self.compile("player", "editor", fails=True)
        (cli.STAGE/"fail").unlink()
        (cli.STAGE/"no-output").touch()
        self.compile("editor", fails=True)
        (cli.STAGE/"no-output").unlink()
        self.compile("editor", "tools")

    def test_undo_restores_only_verified_outputs_and_keeps_one_previous_edit(self):
        all_targets = ("player", "editor", "tools")
        self.compile(*all_targets)
        self.game.write_text("class B {}")
        self.compile(*all_targets)
        self.game.write_text("class A {}")
        self.compile()
        self.game.write_text("class B {}")
        self.compile()
        archived = cli.LOGS/"compile/player/previous/Assembly-CSharp.dll"
        archived.write_bytes(b"corrupted")
        self.game.write_text("class A {}")
        self.compile("player")
        self.game.write_text("class C {}")
        self.compile(*all_targets)
        self.game.write_text("class B {}")
        self.compile(*all_targets)

    def test_repeated_failed_edits_keep_last_good_result(self):
        self.compile("player", "editor", "tools")
        (cli.STAGE/"fail").touch()
        self.game.write_text("class B {}")
        self.compile("player", "editor", fails=True)
        self.compile("editor", fails=True)
        (cli.STAGE/"fail").unlink()
        self.game.write_text("class A {}")
        self.compile()

    def test_unknown_inputs_disable_reuse(self):
        self.graph(2, game="@extra.rsp")
        for _ in range(2):
            self.compile("player", "editor", "tools")

    def test_unity_runtime_metadata_version_is_part_of_the_key(self):
        targets = ("player", "editor", "tools")
        option = "/RuntimeMetadataVersion:v4.0.30319"
        rsp = self.graph(2, game=option, tools=option)
        self.compile(*targets)
        self.compile()
        rsp.write_text(rsp.read_text().replace("v4.0.30319", "v2.0.50727"))
        self.compile(*targets)
        self.compile()
        # An extra compiler input on the same line must still prevent reuse.
        rsp.write_text(rsp.read_text().rstrip()+' /resource:"extra.bin"\n')
        for _ in range(2):
            self.compile(*targets)

    def test_digest_reuse_recovery_and_replacement(self):
        self.compile("player", "editor", "tools")
        cache = cli.LOGS/"compile/digests.json"
        self.assertFalse((cli.STAGE/"release-digests.json").exists())
        with patch.object(cli, "digest", side_effect=AssertionError("rehash on hit")):
            self.compile()
        cache.write_bytes(b"truncated")
        with patch.object(cli, "digest", wraps=cli.digest) as digest:
            self.compile()
            digest.assert_any_call(self.ref)
        before = self.ref.stat()
        replacement = self.ref.with_suffix(".tmp")
        replacement.write_bytes(b"other")
        os.utime(replacement, ns=(before.st_atime_ns, before.st_mtime_ns))
        replacement.replace(self.ref)
        self.compile("player", "editor", "tools")

    def test_race_while_hashing(self):
        original = cli.digest

        def edit(path):
            result = original(path)
            if path == self.ref:
                path.write_bytes(b"edited")
            return result

        with patch.object(cli, "digest", edit), self.assertRaisesRegex(cli.Failure, "changed while hashing"):
            cli.cmd_compile(None)
        self.assertFalse((cli.LOGS/"compile/digests.json").exists())
        self.compile("player", "editor", "tools")

    def test_shared_input_change_between_targets(self):
        self.compile("player", "editor", "tools")
        original = cli.dependencies

        def edit(settings):
            if settings.count("-define:UNITY_EDITOR") == 1 and "-define:AGE_1" in settings:
                self.ref.write_bytes(b"edited")
            yield from original(settings)

        with patch.object(cli, "dependencies", edit), self.assertRaisesRegex(cli.Failure, "changed during compile"):
            cli.cmd_compile(None)
        self.compile("player", "editor", "tools")

    def test_changed_inputs_never_cached(self):
        self.csc.write_text(self.csc.read_text()+'''
if name == "tools":
    Path("required lib.dll").write_bytes(b"changed")
''')
        self.compile("player", "editor", "tools", fails=True)
        self.assertFalse(list(cli.LOGS.rglob("*.sha256")))


@unittest.skipUnless(os.getenv("SILTLINE_COMPILER_FIXTURE"), "requires Unity's Mac compiler and Bee settings")
class ReferenceAssemblyTests(unittest.TestCase):
    def test_real_method_edit_and_breaking_internal_change(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            game, tools = root/"Game.cs", root/"Tools.cs"
            reference = root/"editor"/"Assembly-CSharp.ref.dll"
            tools.write_text("class Consumer { int Read() => Game.Value(); }")

            def edit(value, method="Value"):
                game.write_text('[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]\n'
                                f'internal class Game {{ internal static int {method}() => {value}; }}')

            edit(1)
            with patch.object(cli, "assembly_sources", return_value=([game], [tools])):
                self.assertIn("0 reused", cli.compile_scripts(root))
                initial = reference.read_bytes()
                assembly = root/"editor"/"Assembly-CSharp.dll"
                first = assembly.read_bytes()
                edit(2)
                self.assertIn("1 reused", cli.compile_scripts(root))
                second = assembly.read_bytes()
                self.assertNotEqual(first, second)
                self.assertEqual(initial, reference.read_bytes())
                self.assertIn("3 reused", cli.compile_scripts(root))
                for value, expected in [(1, first), (2, second)]:
                    edit(value)
                    self.assertIn("3 reused", cli.compile_scripts(root))
                    self.assertEqual(expected, assembly.read_bytes())
                for damage in (lambda: reference.write_bytes(b"damaged"), reference.unlink):
                    damage()
                    self.assertIn("2 reused", cli.compile_scripts(root))
                    self.assertEqual(initial, reference.read_bytes())
                edit(3, "Renamed")
                with patch.object(cli, "say") as report, self.assertRaisesRegex(cli.Failure, "editor-tools"):
                    cli.compile_scripts(root)
                self.assertIn("CS0117", str(report.call_args))
                edit(2)
                self.assertIn("3 reused", cli.compile_scripts(root))
                self.assertEqual(second, assembly.read_bytes())
                self.assertEqual(initial, reference.read_bytes())
                edit(4)
                cli.compile_scripts(root)
                self.assertIn("3 reused", cli.compile_scripts(root))


class DiagnosticTests(unittest.TestCase):
    def test_license_noise(self):
        noise = "[Licensing] License validation failed\nInitial Refresh End\n"
        self.assertEqual(cli.diagnose(noise+"Load FAILED: tick budget"), "Load FAILED: tick budget")
        self.assertIn("compile errors", cli.diagnose(noise+"error CS0006"))
        self.assertIsNone(cli.diagnose(noise))
        self.assertIn("license", cli.diagnose("License validation failed"))
        self.assertFalse(cli.FIELD_FAILURE.search("[Licensing] FAILED: retrying"))
        self.assertFalse(cli.FIELD_FAILURE.search("License FAILED: retrying"))
        message = "InvalidOperationException: Field check failed: overflow"
        self.assertEqual(cli.diagnose(noise+message), message)
