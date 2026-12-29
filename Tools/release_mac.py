"""Build and check Holdfast on this Mac, then prepare its pinned GitHub draft."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
from pathlib import Path
import re
import subprocess
import tempfile
import time

import siltline as build

REPO = "izadoesdev/Holdfast"
SCENARIOS = ("smoke", "menus", "free")


def release(*tag):
    return json.loads(subprocess.check_output([
        "gh", "release", "view", *tag, "--repo", REPO,
        "--json", "tagName,targetCommitish,isDraft,assets"
    ]))


def verify_asset(asset, path, digest):
    if (asset["state"] != "uploaded" or asset["size"] != path.stat().st_size
            or asset.get("digest") != "sha256:"+digest):
        raise build.Failure(f"{path.name} differs from GitHub. Inspect the draft before retrying.")


def previous_zip(live, archive, hashes=build.digest):
    base = next((a for a in live["assets"] if a["name"] == archive.name), None)
    if (not base or base["state"] != "uploaded" or not re.fullmatch(r"v[0-9]+(?:\.[0-9]+){2}", live["tagName"])
            or not re.fullmatch("sha256:[0-9a-f]{64}", base.get("digest") or "")):
        raise build.Failure("Missing verified public Mac ZIP")
    # Older builds used several folder names. Only GitHub's exact bytes qualify.
    builds = archive.parent.parent
    for path in builds.glob("*/"+archive.name):
        if path.resolve() == archive.resolve() or not path.is_file() or path.stat().st_size != base["size"]:
            continue
        if "sha256:"+hashes(path) == base["digest"]:
            return path

    cache = builds/("Base-"+base["digest"][7:23])
    cache.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=cache) as tmp:
        subprocess.run(["gh", "release", "download", live["tagName"], "--repo", REPO,
                        "--pattern", archive.name, "--dir", tmp], check=True)
        pending = Path(tmp)/archive.name
        verify_asset(base, pending, hashes(pending))
        return pending.replace(cache/archive.name)


def clean_revision():
    if subprocess.check_output(["git", "status", "--porcelain"], cwd=build.ROOT):
        raise build.Failure("Release from a clean checkout")
    return subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=build.ROOT, text=True).strip()


def pinned_draft(tag, revision):
    draft = release(tag)
    if not draft["isDraft"] or draft["targetCommitish"] != revision or draft["tagName"] != tag:
        raise build.Failure(f"Expected a {tag} draft targeting {revision}")
    return {item["name"]: item for item in draft["assets"]}


def checked_player():
    if build.main(["build", "--platform", "mac", "--release", "--reuse", "--player-checks"]):
        raise build.Failure("Mac build failed")
    # The build record covers the inputs, compiler settings and every signed player file.
    with build.StageLock("Mac faction checks"):
        key = (build.PLATFORMS/".mac.build").read_text()
        passed = build.PLATFORMS/".mac.scenarios"
        app = build.release_check_app()
        checked = app.with_name(f".{app.name}.build").read_text()
        checks = build.fingerprint([key, checked, SCENARIOS])
        if build.matches(passed, checks):
            print("Reusing passed faction checks for this player.")
        else:
            if build.main(["scenario", "--app", str(app), *SCENARIOS]):
                raise build.Failure("Mac faction checks failed")
            build.save_key(passed, checks)
        return key


def prepare():
    tag = "v"+build.player_setting("bundleVersion")
    revision = clean_revision()
    pinned_draft(tag, revision)
    build.PLATFORMS = build.ROOT/"Builds"/("Release-"+tag)
    archive = build.PLATFORMS/"Siltline-mac.zip"
    key = checked_player()
    if build.main(["package", "mac", "--reuse"]):
        raise build.Failure("Mac ZIP verification failed")

    with build.StageLock("Mac draft"):
        build.wait_until_not_playing()
        if clean_revision() != revision:
            raise build.Failure("Checkout changed during the build")
        upload_packages(tag, revision, archive, key)


def upload_packages(tag, revision, archive, key):
    existing = pinned_draft(tag, revision)
    stamp = archive.parent/".mac.zip.sha256"
    hashes = build.ReleaseDigests()
    source = hashes(archive)
    if not build.matches(stamp, build.fingerprint([key, source])):
        raise build.Failure("Release changed after packaging")

    def upload(path):
        if not path:
            return
        digest = hashes(path)
        if path.name in existing:
            verify_asset(existing[path.name], path, digest)
        else:
            subprocess.run(["gh", "release", "upload", tag, str(path), "--repo", REPO], check=True)
        print(f"{digest}  {path.name}", flush=True)
        return path, digest

    def upload_patch():
        previous = previous_zip(release(), archive, hashes)
        return upload(build.compact_update("mac", previous, archive, hashes, reuse=True))

    # A missing base can be downloaded while the ZIP and disk image are in flight.
    with ThreadPoolExecutor(max_workers=3) as pool:
        jobs = [pool.submit(upload, archive),
                pool.submit(lambda: upload(build.desktop_download("mac", archive, hashes, reuse=True))),
                pool.submit(upload_patch)]
        files = dict(result for job in jobs if (result := job.result()))
    if files.get(archive) != source or any(hashes(p) != sha for p, sha in files.items()):
        raise build.Failure("Release files changed during upload")
    assets = pinned_draft(tag, revision)
    if set(assets) != {path.name for path in files}:
        raise build.Failure("Unexpected assets in Mac draft")
    for path, digest in files.items():
        verify_asset(assets[path.name], path, digest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.parse_args()
    start = time.monotonic()
    try:
        prepare()
    except (OSError, build.Failure, subprocess.CalledProcessError) as error:
        parser.exit(1, f"Mac draft failed: {error}\n")
    print("Verified Mac draft in "+build.seconds(time.monotonic()-start))
