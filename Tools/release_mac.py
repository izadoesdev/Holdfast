"""Prepare a pinned Mac release draft. Publishing stays a separate decision."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
from pathlib import Path
import subprocess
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


def prepare(previous):
    tag = "v"+build.player_setting("bundleVersion")
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=build.ROOT, text=True).strip()
    if subprocess.check_output(["git", "status", "--porcelain"], cwd=build.ROOT):
        raise build.Failure("Release from a clean checkout")
    draft = release(tag)
    if not draft["isDraft"] or draft["targetCommitish"] != revision or draft["tagName"] != tag:
        raise build.Failure(f"Expected a {tag} draft targeting {revision}")
    existing = {item["name"]: item for item in draft["assets"]}
    archive = build.PLATFORMS/"Siltline-mac.zip"
    # Check the public base before deriving a patch that will run on installed copies.
    base = next((item for item in release()["assets"] if item["name"] == archive.name), None)
    if base is None:
        raise build.Failure("Missing public Mac ZIP")
    verify_asset(base, previous, build.digest(previous))
    if build.main(["package", "mac", "--reuse"]):
        raise build.Failure("Mac ZIP verification failed")

    with build.StageLock("Mac draft"):
        build.wait_until_not_playing()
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
        uploaded = release(tag)
        if not uploaded["isDraft"] or uploaded["targetCommitish"] != revision:
            raise build.Failure("Release changed during upload")
        assets = {item["name"]: item for item in uploaded["assets"]}
        if set(assets) != {path.name for path in files}:
            raise build.Failure("Unexpected assets in Mac draft")
        for path, digest in files.items():
            verify_asset(assets[path.name], path, digest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--previous", type=Path, required=True, help="previous public Siltline-mac.zip")
    start = time.monotonic()
    try:
        prepare(parser.parse_args().previous.resolve())
    except (OSError, build.Failure, subprocess.CalledProcessError) as error:
        parser.exit(1, f"Mac draft failed: {error}\n")
    print("Verified Mac draft in "+build.seconds(time.monotonic()-start))
