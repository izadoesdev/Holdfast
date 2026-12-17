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

REPO = "izadoesdev/Siltline"


def release(*tag):
    return json.loads(subprocess.check_output([
        "gh", "release", "view", *tag, "--repo", REPO,
        "--json", "tagName,targetCommitish,isDraft,assets"
    ]))


def verify_asset(asset, path, digest):
    if (asset["state"] != "uploaded" or asset["size"] != path.stat().st_size
            or asset.get("digest") != "sha256:"+digest):
        raise build.Failure(f"{path.name} differs from GitHub. Inspect the draft before retrying.")


def previous_zip(live, archive):
    base = next((a for a in live["assets"] if a["name"] == archive.name), None)
    if (not base or base["state"] != "uploaded" or not re.fullmatch(r"v[0-9]+(?:\.[0-9]+){2}", live["tagName"])
            or not re.fullmatch("sha256:[0-9a-f]{64}", base.get("digest") or "")):
        raise build.Failure("Missing verified public Mac ZIP")
    # Older builds used several folder names. Only GitHub's exact bytes qualify.
    builds = archive.parent.parent
    for path in builds.glob("*/"+archive.name):
        if path.resolve() == archive.resolve() or not path.is_file() or path.stat().st_size != base["size"]:
            continue
        if "sha256:"+build.digest(path) == base["digest"]:
            return path

    cache = builds/("Base-"+base["digest"][7:23])
    cache.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=cache) as tmp:
        subprocess.run(["gh", "release", "download", live["tagName"], "--repo", REPO,
                        "--pattern", archive.name, "--dir", tmp], check=True)
        pending = Path(tmp)/archive.name
        verify_asset(base, pending, build.digest(pending))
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


def prepare():
    tag = "v"+build.player_setting("bundleVersion")
    revision = clean_revision()
    pinned_draft(tag, revision)
    build.PLATFORMS = build.ROOT/"Builds"/("Release-"+revision[:12])
    archive = build.PLATFORMS/"Siltline-mac.zip"
    if build.main(["build", "--platform", "mac", "--release", "--reuse", "--scenarios", "smoke,menus,free"]):
        raise build.Failure("Mac build or faction checks failed")
    if build.main(["package", "mac", "--reuse"]):
        raise build.Failure("Mac ZIP verification failed")

    with build.StageLock("Mac draft"):
        build.wait_until_not_playing()
        if clean_revision() != revision:
            raise build.Failure("Checkout changed during the build")
        existing = pinned_draft(tag, revision)
        previous = previous_zip(release(), archive)
        stamp = archive.parent/".mac.zip.sha256"
        record = archive.parent/".mac.build"
        source = build.digest(archive)
        if not build.matches(stamp, build.fingerprint([record.read_text(), source])):
            raise build.Failure("Release changed after packaging")

        def upload(path):
            if not path:
                return
            digest = source if path == archive else build.digest(path)
            if path.name in existing:
                verify_asset(existing[path.name], path, digest)
            else:
                subprocess.run(["gh", "release", "upload", tag, str(path), "--repo", REPO], check=True)
            print(f"{digest}  {path.name}", flush=True)
            return path, digest

        # The companions read only the verified ZIP. Start its transfer immediately.
        with ThreadPoolExecutor(max_workers=3) as pool:
            jobs = [pool.submit(upload, archive),
                    pool.submit(lambda: upload(build.desktop_download("mac", archive, reuse=True))),
                    pool.submit(lambda: upload(build.compact_update("mac", previous, archive, reuse=True)))]
            files = dict(result for job in jobs if (result := job.result()))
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
