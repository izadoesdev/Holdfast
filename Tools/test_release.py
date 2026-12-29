"""Run with python3 -m unittest discover -s Tools -p test_release.py."""
import hashlib
import os
from functools import partial
from http.client import HTTPConnection
from http.server import ThreadingHTTPServer
from pathlib import Path
import plistlib
import random
import shutil
import subprocess
import sys
import tarfile
from tempfile import TemporaryDirectory
from threading import Thread
import time
import unittest
from unittest.mock import DEFAULT, patch
import zipfile

import release_mac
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


@unittest.skipUnless(sys.platform == "darwin", "uses the Mac signing and archive tools")
class MacInstaller(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory(prefix="Update test ")
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.stage = self.root/"stage"
        self.stage.mkdir()
        self.current = self.root/"Current.app"
        self.contents = self.current/"Contents"
        self.contents.mkdir(parents=True)
        self.original = self.contents.stat()

    def prepare(self, identifier="game.siltline.vale", version="2.0", corrupt=False, compact=False, changed=False,
                small=False, runtime=False):
        # The helper only ever swaps temporary bundles containing a signed dummy.
        with patch.object(tool, "PLATFORMS", self.root):
            app = tool.release_folder("mac")
            macos = app/"Contents"/"MacOS"
            macos.mkdir(parents=True)
            shutil.copy("/usr/bin/true", macos/"Dummy")
            (macos.parent/"Info.plist").write_bytes(plistlib.dumps(dict(
                CFBundleExecutable="Dummy", CFBundlePackageType="APPL",
                CFBundleIdentifier=identifier, CFBundleShortVersionString="2.0")))
            if compact or small:
                data = Path("Contents/Resources/Data/resources.assets")
                (app/data).parent.mkdir(parents=True)
            if small:
                self.expected = bytes(range(256))*4096
                (app/data).write_bytes(self.expected)
            if compact:
                (app/data).write_bytes(os.urandom(512 << 10 if changed else 16384))
                (self.current/data).parent.mkdir(parents=True)
                shutil.copyfile(app/data, self.current/data)
                old = self.root/"old.zip"
                with zipfile.ZipFile(old, "w") as base:
                    base.writestr("Siltline.app/Contents/Info.plist", plistlib.dumps(dict(CFBundleShortVersionString="1.0")))
                    base.write(app/data, "Siltline.app/"+str(data))
                    if runtime:
                        self.add_runtime(app, base)
                if changed:
                    extra = os.urandom(256 << 10)
                    self.expected = b"shift"+(app/data).read_bytes()+extra+extra
                    (app/data).write_bytes(self.expected)
            subprocess.run(["codesign", "--force", "--sign", "-", "--timestamp=none", app], check=True)
            archive = self.root/"Updates"/"Siltline-mac.zip"
            archive.parent.mkdir()
            tool.write_archive("mac", {}, archive)
            self.format = ["xz"] if small else []
            if small:
                tool.small_download("mac", archive).replace(archive)  # Same cache path as the ZIP.
            if compact:
                archive = tool.compact_update("mac", old, archive)
                if changed:
                    with zipfile.ZipFile(archive) as update:
                        self.assertLess(update.getinfo("Siltline.app/"+str(data)+".pieces").file_size, len(extra)*2)
                if corrupt:
                    damaged = "Contents/Frameworks/UnityPlayer.dylib" if runtime else data
                    (self.current/damaged).write_bytes(b"damaged")
        digest = tool.digest(archive)
        if corrupt and not compact:
            archive.write_bytes(b"interrupted download")
        self.game = subprocess.Popen(["/bin/sleep", "30"])
        self.addCleanup(self.game.wait)
        self.addCleanup(self.game.kill)
        self.download = (archive, digest, version)
        self.start_helper()

    def start_helper(self):
        # Exercise the real swap and rollback without launching an application.
        self.helper = subprocess.Popen(["/bin/sh", "-c", r'''
            open() {
                printf '%s\n' "$@" >> "$stage/../launch"
                [ ! -f "$stage/../reject-both" ] || return 1
                [ ! -f "$stage/../reject-launch" ] || [ "${3-}" = -siltline-update-restored ]
            }
            aa() {
                if [ "$1" = archive ]; then printf '%s\n' "$@" >> "$stage/../compressed"; fi
                /usr/bin/aa "$@"
            }
            . "$0"
        ''', tool.ROOT/"Assets/StreamingAssets/InstallMac.sh", self.stage, self.current,
            *self.download, str(self.game.pid), *self.format])
        self.addCleanup(self.helper.wait)
        self.addCleanup(self.helper.kill)

    def wait_ready(self):
        end = time.monotonic()+10
        while not (self.stage/"ready").exists():
            self.assertIsNone(self.helper.poll(), "helper exited before staging the game")
            self.assertLess(time.monotonic(), end, "helper did not offer the update")
            time.sleep(.01)
        self.assertEqual((self.stage/"progress").stat().st_size, 4)

    def check_exit(self, reason=None, recovery=None):
        self.assertEqual(self.helper.wait(timeout=10), 1)
        self.assertTrue(os.path.samestat(self.original, self.contents.stat()))
        if reason:
            self.assertEqual({p.name for p in self.stage.iterdir()}, {"finished", "failed"})
            message, *actions = (self.stage/"failed").read_text().splitlines()
            self.assertIn(reason, message.lower())
            self.assertEqual(actions, [recovery] if recovery else [])
        else:
            self.assertFalse(self.stage.exists())

    def test_corrupt_archive(self):
        self.prepare(corrupt=True)
        self.check_exit("verification", "check")

    def test_changed_local_data_rejects_compact_update_before_swap(self):
        self.prepare(compact=True, corrupt=True)
        self.check_exit("full update", "full")

    def add_runtime(self, app, base):
        base.write(tool.ROOT/"Assets/StreamingAssets/InstallMac.sh",
                   "Siltline.app/Contents/Resources/Data/StreamingAssets/InstallMac.sh")
        # Use signed Mach-O files for both the clone and block paths.
        self.runtime = {
            "Frameworks/UnityPlayer.dylib": (Path("/usr/bin/true").read_bytes(), 0o755, False),
            "Frameworks/GameAssembly.dylib": (Path("/usr/bin/openssl").read_bytes(), 0o751, True),
            "Resources/Data/resources.resource": (os.urandom(16384), 0o644, False),
            "Resources/Data/il2cpp_data/Metadata/global-metadata.dat": (os.urandom(512 << 10), 0o640, True),
        }
        for name, (content, mode, changed) in self.runtime.items():
            target, installed = app/"Contents"/name, self.contents/name
            target.parent.mkdir(parents=True, exist_ok=True)
            installed.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content)
            target.chmod(mode)
            installed.write_bytes(b"old"+content if changed else content)
            installed.chmod(0o600)
            base.write(installed, "Siltline.app/Contents/"+name)

    def test_runtime_reuse_preserves_signed_bytes_and_target_modes(self):
        self.prepare(compact=True, runtime=True)
        self.apply_and_exit()
        self.assertEqual(self.helper.wait(timeout=10), 0)
        with zipfile.ZipFile(self.download[0]) as update:
            for name, (content, mode, changed) in self.runtime.items():
                path = "Siltline.app/Contents/"+name
                self.assertNotIn(path, update.namelist())
                self.assertEqual(path+".blocks" in update.namelist(), changed)
                self.assertEqual((self.contents/name).read_bytes(), content)
                self.assertEqual((self.contents/name).stat().st_mode & 0o777, mode)

    def test_changed_or_missing_library_requests_full_update_before_swap(self):
        self.prepare(compact=True, runtime=True, corrupt=True)
        self.check_exit("full update", "full")
        (self.contents/"Frameworks/UnityPlayer.dylib").unlink()
        self.stage = self.root/"retry"
        self.stage.mkdir()
        self.start_helper()
        self.check_exit("full update", "full")

    def test_old_and_missing_installers_only_reuse_original_resources(self):
        previous, archive = self.root/"old.zip", self.root/"new.zip"
        data = "Siltline.app/Contents/Resources/Data/"
        helper = data+"StreamingAssets/InstallMac.sh"
        shared = os.urandom(16384)
        for old in (None, b"#!/bin/sh\nfor name in resources.assets resources.assets.resS; do :; done\n"):
            for path, version in ((previous, "1.0"), (archive, "2.0")):
                with zipfile.ZipFile(path, "w") as bundle:
                    bundle.writestr("Siltline.app/Contents/Info.plist", plistlib.dumps(dict(CFBundleShortVersionString=version)))
                    for name in ("resources.assets", "resources.assets.resS", "resources.resource"):
                        bundle.writestr(data+name, shared)
                    if path == archive:
                        bundle.write(tool.ROOT/"Assets/StreamingAssets/InstallMac.sh", helper)
                    elif old:
                        bundle.writestr(helper, old)
            with zipfile.ZipFile(tool.compact_update("mac", previous, archive)) as update:
                self.assertIn(data+"resources.assets.reuse", update.namelist())
                self.assertIn(data+"resources.assets.resS.reuse", update.namelist())
                self.assertEqual(update.read(data+"resources.resource"), shared)

    def test_shifted_and_repeated_data_rebuild_before_swap(self):
        self.prepare(compact=True, changed=True)
        self.wait_ready()
        data = self.stage/"new/Siltline.app/Contents/Resources/Data/resources.assets"
        self.assertEqual(data.read_bytes(), self.expected)
        if os.access("/usr/bin/aa", os.X_OK):
            self.assertIn(data.name, (self.root/"compressed").read_text().splitlines())
        (self.stage/"cancel").touch()
        self.check_exit()

    def test_missing_block_rejects_update_before_swap(self):
        self.prepare(compact=True, changed=True, corrupt=True)
        self.check_exit("full update", "full")

    def test_local_install_error_keeps_compact_download(self):
        app = self.root/"Original.app"
        self.current.rename(app)
        self.current.symlink_to(app, target_is_directory=True)
        self.prepare(compact=True)
        self.check_exit("writable folder")
        self.current.unlink()
        app.rename(self.current)
        self.stage = self.root/"retry"
        self.stage.mkdir()
        self.start_helper()
        self.wait_ready()
        self.assertFalse((self.root/"compressed").exists(), "unchanged game data should stay cloned")
        (self.stage/"cancel").touch()
        self.check_exit()

    def test_wrong_identifier(self):
        self.prepare(identifier="org.example.other")
        self.check_exit("signature")

    def test_wrong_version(self):
        self.prepare(version="2.1")
        self.check_exit("version")

    def test_wrong_small_version_offers_zip_without_swapping(self):
        self.prepare(version="2.1", small=True)
        self.check_exit("version", "full")

    def test_cancel_when_ready(self):
        self.prepare()
        self.wait_ready()
        (self.stage/"cancel").touch()
        self.check_exit()

    def test_withdrawn_invitation_stops_helper_while_game_is_running(self):
        self.prepare()
        self.wait_ready()
        (self.stage/"ready").unlink()
        self.check_exit("timed out")
        self.assertIsNone(self.game.poll())

    def test_cancel_during_shutdown_never_replaces_game(self):
        self.prepare()
        self.wait_ready()
        (self.stage/"ready").rename(self.stage/"closing")
        (self.stage/"closing").rename(self.stage/"cancel")
        self.check_exit()
        self.assertFalse((self.root/"launch").exists())

    def test_withdrawn_apply_while_waiting_for_exit_never_replaces_game(self):
        self.prepare()
        self.wait_ready()
        (self.stage/"ready").rename(self.stage/"closing")
        (self.stage/"closing").rename(self.stage/"apply")
        (self.stage/"apply").rename(self.stage/"cancel")
        self.check_exit()
        self.assertFalse((self.root/"launch").exists())

    def test_crash_after_quit_request_cannot_consent_for_the_game(self):
        self.prepare()
        self.wait_ready()
        (self.stage/"ready").rename(self.stage/"closing")
        self.game.kill()
        self.game.wait(timeout=5)
        self.check_exit("timed out")
        self.assertFalse((self.root/"launch").exists())

    def apply_and_exit(self):
        self.wait_ready()
        (self.stage/"ready").rename(self.stage/"closing")
        (self.stage/"closing").rename(self.stage/"apply")
        self.game.terminate()
        self.game.wait(timeout=5)

    def test_restart_keeps_original_bundle_and_opens_replacement(self):
        self.prepare()
        self.apply_and_exit()
        self.assertEqual(self.helper.wait(timeout=10), 0)
        self.assertEqual((self.root/"launch").read_text().splitlines(), [str(self.current)])
        self.assertTrue((self.contents/"MacOS/Dummy").is_file())
        self.assertTrue(os.path.samestat(self.original, (self.stage/"previous.app/Contents").stat()))
        self.assertEqual({p.name for p in self.stage.iterdir()}, {"previous.app"})
        self.assertEqual(tool.digest(self.download[0]), self.download[1],
                         "accepting a launch does not mean the new game reached the menu")

    def test_failed_launch_reopens_original_and_keeps_download(self):
        self.prepare()
        (self.root/"reject-launch").touch()
        self.apply_and_exit()
        self.check_exit("restored")
        self.assertEqual((self.root/"launch").read_text().splitlines(),
                         [str(self.current), str(self.current), "--args", "-siltline-update-restored"])
        self.assertEqual(tool.digest(self.download[0]), self.download[1])

    def test_failed_reopen_leaves_original_for_manual_start(self):
        self.prepare()
        (self.root/"reject-both").touch()
        self.apply_and_exit()
        self.check_exit("manually")
        self.assertEqual(tool.digest(self.download[0]), self.download[1])

    def test_existing_backup_is_neither_overwritten_nor_launched(self):
        backup = self.stage/"previous.app"
        backup.mkdir()
        self.prepare()
        self.apply_and_exit()
        self.assertEqual(self.helper.wait(timeout=10), 1)
        self.assertTrue(os.path.samestat(self.original, self.contents.stat()))
        self.assertEqual(list(backup.iterdir()), [])
        self.assertEqual((self.root/"launch").read_text().splitlines(),
                         [str(self.current), "--args", "-siltline-update-restored"])

    def test_another_install_replaced_the_running_bundle(self):
        self.prepare()
        self.wait_ready()
        self.current.rename(self.root/"Elsewhere.app")
        self.contents.mkdir(parents=True)
        other = self.contents.stat()
        self.apply_and_exit()
        self.assertEqual(self.helper.wait(timeout=10), 1)
        self.assertTrue(os.path.samestat(other, self.contents.stat()))
        self.assertFalse((self.stage/"previous.app").exists())
        self.assertFalse((self.root/"launch").exists())

    def test_exchanged_staged_bundle_is_never_launched(self):
        self.prepare()
        self.wait_ready()
        staged = self.stage/"new/Siltline.app"
        staged.rename(self.root/"Verified.app")
        (staged/"Contents").mkdir(parents=True)
        self.apply_and_exit()
        self.check_exit("replace")
        self.assertEqual((self.root/"launch").read_text().splitlines(),
                         [str(self.current), "--args", "-siltline-update-restored"])

    def test_small_full_game_stages_without_any_old_resources(self):
        self.prepare(small=True)
        self.wait_ready()
        data = self.stage/"new/Siltline.app/Contents/Resources/Data/resources.assets"
        self.assertEqual(data.read_bytes(), self.expected)
        binary = "Siltline.app/Contents/MacOS/Dummy"
        self.assertEqual((self.stage/"new"/binary).stat().st_mode & 0o111,
                         (self.root/"Mac"/binary).stat().st_mode & 0o111)
        (self.stage/"cancel").touch()
        self.check_exit()

    def test_game_exits_before_acknowledging(self):
        self.prepare()
        self.wait_ready()
        self.game.terminate()
        self.game.wait(timeout=5)
        self.check_exit("timed out")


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
        (self.version.parent/"ProjectSettings.asset").write_text("PlayerSettings:\n  bundleVersion: 2.3.4\n")
        self.outputs = root/"Builds"/"Platforms"
        self.archive = self.outputs/"Siltline-windows.zip"
        self.player = self.outputs/"Windows"/"Siltline.exe"
        self.payload = b"data"
        # These synthetic Mac executables are three bytes. SignedMacRelease
        # exercises the real verifier with a signed application.
        mocks = patch.multiple(tool, ROOT=root, STAGE=root/"Library"/"AlderBuild",
                               PLATFORMS=self.outputs, LOGS=root/"Logs",
                               RELEASE_APP=root/"Local.app", CHECK_APP=root/"Check.app",
                               wait_until_not_playing=lambda: None, start_guard=lambda: None,
                               prepare=tool.stage, say=lambda _: None, verify_mac_player=DEFAULT)
        self.verify_mac = mocks.start()["verify_mac_player"]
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
            data = app.parent/"Siltline_Data"
            for path, content in ((app.parent/"MonoBleedingEdge"/"EmbedRuntime"/"mono.dll", b"runtime"),
                                  (data/"Managed"/"Assembly-CSharp.dll", b"scripts"),
                                  (data/"StreamingAssets"/"version.txt", b" 2.3.4\r\n"),
                                  (data/"data", self.payload)):
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(content)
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

    @unittest.skipUnless(sys.platform == "darwin", "uses the Mac archive tools")
    def test_small_download_keeps_the_verified_zip_and_all_player_files(self):
        self.build()
        self.package()
        original = tool.digest(self.archive)
        command = ["package", "windows", "--reuse", "--small"]
        self.assertEqual(tool.main(command), 0)
        self.assertEqual(tool.digest(self.archive), original)
        path = self.outputs/f"Siltline-windows-{original[:16]}.tar.xz"
        first = path.stat()
        self.assertEqual(tool.main(command), 0)
        self.assertTrue(os.path.samestat(first, path.stat()))
        path.write_bytes(b"damaged")
        self.assertEqual(tool.main(command), 0)
        with tarfile.open(path) as small, zipfile.ZipFile(self.archive) as full:
            self.assertEqual({item.name: small.extractfile(item).read() for item in small if item.isfile()},
                             {"Siltline/"+name: full.read(name) for name in full.namelist()})

    def test_mac_draft_reuses_only_successful_checks_for_the_same_player(self):
        with patch.object(tool, "cmd_scenario", side_effect=tool.Failure("bad menu")) as launch:
            with self.assertRaises(tool.Failure):
                release_mac.checked_player()
            launch.side_effect = None
            first = release_mac.checked_player()
            self.assertEqual(launch.call_args.args[0].names, ["smoke", "menus", "free"])
            self.assertEqual(launch.call_args.args[0].app, str(tool.CHECK_APP.with_name("ReleaseChecks.app")))
            ordinary, checked = self.unity.call_args_list
            self.assertNotIn("-player-checks", ordinary.args[1])
            self.assertIn("-player-checks", checked.args[1])
            self.assertIn("-universal", checked.args[1])
            self.assertIn("-il2cpp", checked.args[1])
            (tool.ROOT/"README.md").write_text("guide edit")
            self.assertEqual(release_mac.checked_player(), first)
            self.assertEqual(self.unity.call_count, 2)
            self.assertEqual(launch.call_count, 2)
            self.source.write_text("different game")
            self.assertNotEqual(release_mac.checked_player(), first)
            self.assertEqual(launch.call_count, 3)
            with patch.object(release_mac, "SCENARIOS", ("free",)):
                release_mac.checked_player()
            self.assertEqual(launch.call_count, 4)
            self.assertEqual(self.unity.call_count, 4)

    def test_mac_patch_finds_only_the_published_base(self):
        archive = self.outputs/"Siltline-mac.zip"
        old = archive.parent.parent/"Earlier"/archive.name
        for path in (old, archive):
            path.parent.mkdir(parents=True)
            path.write_bytes(b"published")
        live = {"tagName": "v1.2.1", "assets": [{"name": old.name, "size": 9,
                "state": "uploaded", "digest": "sha256:"+tool.digest(old)}]}
        self.assertEqual(release_mac.previous_zip(live, archive), old)
        old.write_bytes(b"corrupted")
        # The destination ZIP is never a base, even if it still holds the old bytes.
        def download(args, **kwargs):
            (Path(args[args.index("--dir")+1])/old.name).write_bytes(old.read_bytes())

        with patch.object(subprocess, "run", side_effect=download), self.assertRaises(tool.Failure):
            release_mac.previous_zip(live, archive)
        self.assertEqual(archive.read_bytes(), b"published")
        self.assertEqual(old.read_bytes(), b"corrupted")

    def test_draft_refuses_a_same_size_replacement(self):
        self.outputs.mkdir(parents=True)
        dmg = self.outputs/"Holdfast-Mac.dmg"
        dmg.write_bytes(b"first")
        asset = {"state": "uploaded", "size": 5, "digest": "sha256:"+tool.digest(dmg)}
        release_mac.verify_asset(asset, dmg, tool.digest(dmg))
        dmg.write_bytes(b"other")
        with self.assertRaises(tool.Failure):
            release_mac.verify_asset(asset, dmg, tool.digest(dmg))

    def test_compact_update_omits_only_matching_resources(self):
        self.outputs.mkdir(parents=True)
        old = self.outputs/"old.zip"
        data = "Siltline_Data/resources.assets"
        shared = os.urandom(16384)
        for path, version in ((old, "2.3.3"), (self.archive, "2.3.4")):
            with zipfile.ZipFile(path, "w") as z:
                z.writestr("Siltline_Data/StreamingAssets/version.txt", version)
                z.writestr(data, shared)
                z.writestr(data+".resS", version)
        target = tool.digest(self.archive)
        self.assertEqual(tool.main(["package", "windows", "--previous", str(self.archive)]), 1)
        package = partial(tool.compact_update, "windows", old, self.archive, reuse=True)
        update = package()
        self.assertEqual(update.name, f"Siltline-windows-from-2.3.3-{target[:16]}.update")
        first = update.stat()
        self.assertTrue(os.path.samestat(first, package().stat()))
        update.write_bytes(b"damaged")
        self.assertEqual(package(), update)
        with zipfile.ZipFile(update) as z:
            self.assertNotIn(data, z.namelist())
            self.assertEqual(z.read(data+".reuse").decode(), hashlib.sha256(shared).hexdigest())
            self.assertEqual(z.read(data+".resS"), b"2.3.4")
        self.assertEqual(tool.digest(self.archive), target)
        with self.assertRaises(tool.Failure):
            tool.compact_update("windows", self.archive, old)
        with zipfile.ZipFile(old, "w") as z:
            z.writestr("Siltline_Data/StreamingAssets/version.txt", "2.3.3")
            z.writestr(data, b"different")
        self.assertIsNone(package(), "a different base with the same version reused a stale patch")

    def test_compact_update_rebuilds_shifted_and_repeated_blocks(self):
        import struct
        import zlib

        self.outputs.mkdir(parents=True)
        old = self.outputs/"old.zip"
        data = "Siltline_Data/resources.assets"
        rng = random.Random(42)
        base = rng.randbytes(3 << 20)
        added = b"".join(rng.randbytes(64)+bytes(960) for _ in range(1024))
        target = b"shift"+base+added+added
        exe = zipfile.ZipInfo("Siltline.exe")
        exe.external_attr = 0o100755 << 16
        for path, version, payload in ((old, "2.3.3", base), (self.archive, "2.3.4", target)):
            with zipfile.ZipFile(path, "w") as z:
                z.writestr("Siltline_Data/StreamingAssets/version.txt", version)
                z.writestr(data, payload)
                # Equal length and CRC-32 must not authorize reuse.
                z.writestr(data+".resS", b"plumless" if path == old else b"buckeroo")
                if path == self.archive:
                    z.writestr(exe, added)

        with zipfile.ZipFile(tool.compact_update("windows", old, self.archive)) as update:
            pieces = update.read(data+".pieces")
            plan = update.read(data+".blocks")
            self.assertEqual(int.from_bytes(plan[:8], "little"), len(target))
            rebuilt = bytearray()
            for kind, offset, length in struct.iter_unpack("<BQI", plan[8:]):
                self.assertTrue(0 < length <= 1 << 20)
                rebuilt.extend((base, pieces)[kind][offset:offset+length])
            self.assertEqual(rebuilt, target)
            self.assertEqual(update.read(data+".reuse").decode(), hashlib.sha256(target).hexdigest())
            self.assertLess(len(pieces), len(added)*3//2)
            self.assertEqual(update.read(data+".resS"), b"buckeroo")
            self.assertEqual(update.read(exe.filename), added)
            self.assertEqual(update.getinfo(exe.filename).external_attr, exe.external_attr)
            for name, content in ((exe.filename, added), (data+".pieces", pieces)):
                fast = zlib.compressobj(1, wbits=-15)
                self.assertLess(update.getinfo(name).compress_size, len(fast.compress(content)+fast.flush()))

    @unittest.skipUnless(shutil.which("makensis") and shutil.which("7zz") and shutil.which("sips"),
                         "uses the native Windows download tools on Mac")
    def test_windows_download_renames_only_the_player_and_data_folder(self):
        source = Path(__file__).resolve().parents[1]
        for path in ("Tools/Holdfast.nsi", "Assets/Editor/Holdfast.png"):
            (tool.ROOT/path).parent.mkdir(exist_ok=True, parents=True)
            shutil.copy(source/path, tool.ROOT/path)
        self.build()
        command = ["package", "windows", "--reuse", "--installer"]
        self.assertEqual(tool.main(command), 0)
        installer = self.outputs/"Holdfast-Windows.exe"
        original = installer.stat()
        embedded = subprocess.check_output(["7zz", "x", "-tPE", "-so", installer, ".rsrc/ICON/1"])
        self.assertTrue(embedded.startswith(b"\x89PNG\r\n\x1a\n"))
        self.assertEqual((int.from_bytes(embedded[16:20], "big"), int.from_bytes(embedded[20:24], "big")), (256, 256))
        self.assertEqual(tool.main(command), 0)
        self.assertTrue(os.path.samestat(original, installer.stat()))
        dest = tool.ROOT/"installed"
        subprocess.run(["7zz", "x", "-o"+str(dest), installer], check=True, stdout=subprocess.DEVNULL)
        with zipfile.ZipFile(self.archive) as z:
            self.assertIn("Siltline.exe", z.namelist())
            for name in z.namelist():
                renamed = name.replace("Siltline", "Holdfast", 1)
                self.assertEqual((dest/renamed).read_bytes(), z.read(name))
        self.assertFalse((dest/"Siltline.exe").exists())
        self.assertFalse((dest/"Siltline_Data").exists())
        installer.write_bytes(b"truncated")
        self.assertEqual(tool.main(command), 0)
        subprocess.run(["7zz", "t", installer], check=True, stdout=subprocess.DEVNULL)

    def test_windows_package_requires_complete_installable_payload(self):
        self.build()
        self.package()
        original = self.archive.read_bytes()
        for name, replacement, reason in (
                ("Siltline_Data/Managed/Assembly-CSharp.dll", None, "Assembly-CSharp.dll"),
                ("Siltline_Data/StreamingAssets/version.txt", None, "version.txt"),
                ("Siltline_Data/StreamingAssets/version.txt", b"2.3.3", "2.3.4"),
                ("MonoBleedingEdge/EmbedRuntime/mono.dll", None, "MonoBleedingEdge")):
            with self.subTest(name=name, replacement=replacement):
                path = self.player.parent/name
                saved = path.read_bytes()
                try:
                    if replacement is None:
                        path.unlink()
                    else:
                        path.write_bytes(replacement)
                    with patch.object(tool, "say") as report:
                        self.package(1)
                        self.assertIn(reason, report.call_args.args[0])
                    self.assertEqual(self.archive.read_bytes(), original)
                finally:
                    path.write_bytes(saved)
                self.package()

    def test_windows_untracked_package_accepts_only_game_files(self):
        self.assertEqual(tool.main(["build", "--release", "--platform", "windows"]), 0)
        root = self.player.parent
        (root/"D3D12").mkdir()
        (root/"D3D12"/"runtime.dll").touch()
        (root/"UnityCrashHandler64.exe").touch()
        (root/"plugin.DLL").touch()
        args = ["package", "windows"]
        self.assertEqual(tool.main(args), 0)
        for extra in (root/"notes.txt", root/"old"/"plugin.dll"):
            with self.subTest(extra=extra), patch.object(tool, "say") as report:
                extra.parent.mkdir(exist_ok=True)
                extra.touch()
                self.assertEqual(tool.main(args), 1)
                self.assertIn(extra.relative_to(root).parts[0], report.call_args.args[0])
                extra.unlink()
                self.assertEqual(tool.main(args), 0)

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
            self.fake_build(*args)
            raise tool.Failure("Siltline build refused, broken shaders: AmberGround.shader(12): syntax error")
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
        self.assertEqual(self.unity.call_args.args[1][4:], [
            "-il2cpp", "-universal", "-guide", sys.executable, str(tool.ROOT/"Tools"/"test_guide.py")
        ])
        self.build("web")
        self.build("web")
        (tool.ROOT/"Tools"/"serve_web.py").write_text("changed")
        self.build("web")
        self.assertEqual(self.unity.call_count, 5)

    def test_check_player_reuses_only_its_own_verified_bundle(self):
        self.assertEqual(tool.main(["build"]), 0)
        self.assertEqual(tool.main(["build"]), 0)
        self.unity.assert_called_once()
        self.assertIn("-player-checks", self.unity.call_args.args[1])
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

    def test_mac_build_verifies_before_reuse_and_leaves_development_alone(self):
        for args in (["build"], ["build", "--release", "--platform", "mac", "--reuse"]):
            with self.subTest(args=args):
                self.verify_mac.side_effect = tool.Failure("invalid signature")
                self.assertEqual(tool.main(args), 1)
                self.verify_mac.side_effect = None
                self.verify_mac.reset_mock()
                self.assertEqual(tool.main(args), 0)
                self.assertEqual(tool.main(args), 0)
                self.verify_mac.assert_called_once()
        self.verify_mac.reset_mock()
        self.assertEqual(tool.main(["build", "--dev"]), 0)
        self.assertIn("-player-checks", self.unity.call_args.args[1])
        self.verify_mac.assert_not_called()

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
        with patch.object(tool, "verify_mac_player", side_effect=tool.Failure("invalid signature")):
            self.assertEqual(tool.main(args), 1)
        self.assertTrue(tool.matches(record, "incomplete"))
        self.unity.side_effect = None
        checked = args+["--check", "Art"]
        with patch.object(tool, "verify_mac_player") as verify:
            self.unity.return_value = ("Art FAILED: missing", "")
            self.assertEqual(tool.main(checked), 1)
            self.assertTrue(tool.matches(record, "incomplete"))
            self.unity.return_value = ("Art passed in 0 s: ok", "")
            self.assertEqual(tool.main(checked), 0)
            self.assertEqual(verify.call_count, 2)
            verify.assert_called_with(tool.CHECK_APP)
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
        # Only newly built temporary bundles may reach verification.
        self.verify_mac.side_effect = lambda app: self.assertNotEqual(app, tool.CHECK_APP)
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

    @unittest.skipUnless(sys.platform == "darwin", "uses Mac copy-on-write and archive tools")
    def test_fresh_mac_draft_rechecks_the_cloned_universal_player(self):
        with patch.object(tool, "cmd_scenario") as launch:
            original = release_mac.checked_player()
            source = Path(tool.executable(tool.release_folder("mac")))
            with patch.object(tool, "PLATFORMS", self.outputs.parent/"Draft"):
                self.verify_mac.side_effect = tool.Failure("invalid signature")
                self.build("mac", expected=1)
                self.assertFalse(tool.release_folder("mac").exists())
                self.verify_mac.side_effect = None
                self.assertNotEqual(release_mac.checked_player(), original)
                self.assertEqual(launch.call_count, 2)
                self.assertEqual(self.unity.call_count, 2)
                self.assertEqual(tool.main(["package", "mac", "--reuse"]), 0)
                source.write_bytes(b"damaged")
                self.assertEqual(Path(tool.executable(tool.release_folder("mac"))).read_bytes(), b"exe")
        with patch.object(tool, "PLATFORMS", self.outputs.parent/"Next"):
            self.build("mac")
            self.assertEqual(self.unity.call_count, 3)
        with patch.object(tool, "PLATFORMS", self.outputs.parent/"Changed"):
            self.source.write_text("changed")
            self.build("mac")
            self.assertEqual(self.unity.call_count, 4)

    def test_local_capture_copies_verified_player_and_never_shares_writes(self):
        root = tool.ROOT/"Builds"

        def build(name, *flags):
            app = root/name/"Siltline.app"
            self.assertEqual(tool.main(["build", "--out", str(app), *flags]), 0)
            return Path(tool.executable(app))

        def copy(command, check):
            self.assertEqual(command[:2], ["ditto", "--clone"])
            shutil.copytree(command[-2], command[-1])

        first = build("A")
        self.verify_mac.reset_mock()
        with patch("subprocess.run", side_effect=copy) as run:
            other = build("B")
            build("B")
            self.assertEqual(run.call_count, 1)
            self.verify_mac.assert_called_once_with(run.call_args.args[0][-1])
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
            self.assertEqual(run.call_count, 2)

    def test_rebuilt_capture_shares_only_unchanged_files_and_rechecks_signature(self):
        runtime = Path("Contents/Frameworks/UnityPlayer.dylib")
        clones = []

        def build(method, args, *rest):
            result = self.fake_build(method, args, *rest)
            path = Path(args[3])/runtime
            path.parent.mkdir()
            with path.open("wb") as out:
                out.write(self.payload)
                out.truncate(8 * 1024 * 1024)
            path.chmod(0o755)
            return result

        def capture(name, player="Holdfast.app"):
            self.source.write_text(name)  # Force a fresh Unity build in each folder.
            app = tool.ROOT/"Builds"/name/player
            self.assertEqual(tool.main(["build", "--out", str(app)]), 0)
            return app/runtime

        def clone(command, **kwargs):
            old, copy = command[-2:]
            shutil.copy2(old, copy)
            clones.append(copy.stat().st_ino)

        self.unity.side_effect = build
        first = capture("A", "Siltline.app")
        with patch("subprocess.run", side_effect=clone) as run:
            second = capture("B")
            self.assertEqual(second.stat().st_ino, clones[-1])
            first.write_bytes(b"edit")
            self.assertEqual(second.stat().st_size, 8 * 1024 * 1024)
            self.payload = b"diff"
            changed = capture("C")
            self.assertNotEqual(changed.stat().st_ino, clones[-1])
            changed.chmod(0o644)
            self.assertEqual(capture("D").stat().st_mode & 0o777, 0o755)
            self.assertEqual(run.call_count, 2)
            self.verify_mac.side_effect = [tool.Failure("invalid clone"), None]
            restored = capture("E")
            self.assertNotEqual(restored.stat().st_ino, clones[-1])
            self.verify_mac.side_effect = None
            run.side_effect = OSError("clone unavailable")
            self.assertEqual(tool.digest(restored), tool.digest(capture("F")))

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
        args = ["build", "--release", "--reuse", "--scenarios", "smoke,dispatch"]
        with patch.object(tool, "cmd_scenario", return_value="passed") as run:
            self.assertEqual(tool.main(["build","--scenarios","bench"]), 1)
            self.assertEqual(tool.main(args+["--platform","windows"]), 1)
            self.unity.assert_not_called()
            self.assertEqual(tool.main(args), 0)
            run.side_effect = tool.Failure("scenario failed")
            self.assertEqual(tool.main(args), 1)
            self.unity.assert_called_once()
            self.assertEqual(run.call_count, 2)
            self.assertEqual(run.call_args.args[0].names, ["smoke","dispatch"])
            self.assertEqual(run.call_args.args[0].app, tool.CHECK_APP.with_name("ReleaseChecks.app"))
            self.assertIn("-player-checks", self.unity.call_args.args[1])

    def test_same_output_cannot_reuse_a_check_player_for_release(self):
        args = ["build", "--release", "--reuse", "--out", str(tool.ROOT/"Custom.app")]
        for flags in (["--player-checks"], [], []):
            self.assertEqual(tool.main(args+flags), 0)
        checked, ordinary = self.unity.call_args_list
        self.assertIn("-player-checks", checked.args[1])
        self.assertNotIn("-player-checks", ordinary.args[1])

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


@unittest.skipUnless(sys.platform == "darwin", "uses Mac code signing")
class SignedMacRelease(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        root = Path(tmp.name).resolve()
        settings = root/"ProjectSettings"/"ProjectSettings.asset"
        settings.parent.mkdir()
        settings.write_text("PlayerSettings:\n  bundleVersion: 2.3.4\n  applicationIdentifier:\n"
                            "    Android: org.example.android\n    Standalone: org.example.player\n"
                            "  buildNumber:\n    Standalone: 1\n")
        mocks = patch.multiple(tool, ROOT=root, STAGE=root/"Stage", PLATFORMS=root/"Platforms",
                               RELEASE_APP=root/"Local.app", CHECK_APP=root/"Check.app",
                               wait_until_not_playing=lambda: None, say=DEFAULT)
        self.report = mocks.start()["say"]
        self.addCleanup(mocks.stop)
        self.app = tool.release_folder("mac")
        macos = self.app/"Contents"/"MacOS"
        macos.mkdir(parents=True)
        shutil.copy("/usr/bin/true", macos/"Player")

    def sign(self, identifier="org.example.player", version="2.3.4", **fields):
        (self.app/"Contents"/"Info.plist").write_bytes(plistlib.dumps(dict(
            CFBundleExecutable="Player", CFBundlePackageType="APPL",
            CFBundleIdentifier="org.example.player", CFBundleShortVersionString=version, **fields)))
        subprocess.run(["codesign", "--force", "-s", "-", "-i", identifier, "--timestamp=none", self.app],
                       check=True, capture_output=True)

    def test_disk_image_contains_signed_holdfast_and_applications_link(self):
        icon = self.app/"Contents/Resources/PlayerIcon.icns"
        icon.parent.mkdir()
        source = Path(__file__).resolve().parents[1]/"Assets/Editor/Holdfast.png"
        iconset = tool.ROOT/"Holdfast.iconset"
        iconset.mkdir()
        shutil.copy(source, iconset/"icon_512x512@2x.png")
        subprocess.run(["iconutil", "-c", "icns", iconset, "-o", icon], check=True)
        self.sign(CFBundleName="Holdfast", CFBundleIconFile=icon.name)
        self.assertEqual(tool.main(["package", "mac", "--installer"]), 0)
        mount = tool.ROOT/"mounted"
        subprocess.run(["hdiutil", "attach", "-quiet", "-readonly", "-nobrowse", "-noautoopen",
                        "-mountpoint", mount, tool.PLATFORMS/"Holdfast-Mac.dmg"], check=True)
        try:
            tool.verify_mac_player(mount/"Holdfast.app")
            self.assertEqual((mount/".VolumeIcon.icns").read_bytes(), icon.read_bytes())
            self.assertEqual(subprocess.check_output(["GetFileInfo", "-aC", mount]).strip(), b"1")
            self.assertEqual(os.readlink(mount/"Applications"), "/Applications")
            self.assertFalse((mount/"Siltline.app").exists())
        finally:
            subprocess.run(["hdiutil", "detach", "-quiet", mount], check=True)
        self.sign(CFBundleName="Holdfast")
        self.assertEqual(tool.main(["package", "mac", "--installer"]), 1)
        self.assertIn("player icon", self.report.call_args.args[0])

    def test_mac_package_checks_signed_identity_even_with_matching_plist(self):
        self.sign(identifier="org.example.other")
        subprocess.run(["codesign", "--verify", "--deep", "--strict", self.app], check=True)
        self.assertEqual(tool.main(["package", "mac"]), 1)
        self.assertIn("org.example.player", self.report.call_args.args[0])
        self.sign()
        self.assertEqual(tool.main(["package", "mac"]), 0)

    def test_mac_package_checks_signed_short_version(self):
        self.sign(version="2.3.3")
        self.assertEqual(tool.main(["package", "mac"]), 1)
        self.assertIn("2.3.4", self.report.call_args.args[0])
        self.sign()
        self.assertEqual(tool.main(["package", "mac"]), 0)
