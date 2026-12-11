#!/usr/bin/env python3
"""Verify the CI package set and compare it with NuGet's repository-signed copies."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
from urllib.error import HTTPError
from urllib.request import urlopen
import zipfile

PACKAGE_IDS = (
    "Incursa.Mcp.Extensions.Events",
    "Incursa.Mcp.Extensions.Events.AspNetCore",
    "Incursa.OpenAI.Mcp.Extensions",
)
NUGET_ORG = "https://api.nuget.org/v3/index.json"
FLAT_CONTAINER = "https://api.nuget.org/v3-flatcontainer"


def payload(package):
    with zipfile.ZipFile(package) as archive:
        return {
            name: hashlib.sha256(archive.read(name)).hexdigest()
            for name in archive.namelist()
            if name not in {".signature.p7s", "_rels/.rels"}
            and not name.startswith("package/services/metadata/core-properties/")
            and not name.endswith("/")
        }


def fetch(url, path):
    try:
        with urlopen(url, timeout=30) as response, path.open("wb") as destination:
            shutil.copyfileobj(response, destination)
    except HTTPError as error:
        if error.code != 404:
            raise
        error.close()
        return False
    return True


def verify_published(paths, downloads, report, attempts):
    pending = list(paths)
    for attempt in range(attempts):
        for package_id in pending[:]:
            local = paths[package_id]
            record = report["packages"][package_id]
            downloaded = downloads / local.name
            if not fetch(record["url"], downloaded):
                record["availability"] = "missing"
                continue

            pending.remove(package_id)
            record["availability"] = "available"
            record["public_sha256"] = hashlib.sha256(downloaded.read_bytes()).hexdigest()
            record["signature"] = "failed"
            subprocess.run(["dotnet", "nuget", "verify", str(downloaded), "--all"], check=True)
            record["signature"] = "passed"
            record["payload"] = "failed"
            if payload(local) != payload(downloaded):
                raise ValueError(f"{local.name} already exists with a different payload.")
            record["payload"] = "passed"
            print(f"Verified NuGet signature and package contents for {local.name}.", flush=True)
        if not pending:
            break
        if attempt + 1 < attempts:
            time.sleep(10)
    return [paths[package_id] for package_id in pending]


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("check", "wait"))
    parser.add_argument("version")
    parser.add_argument("commit")
    parser.add_argument("--packages", type=Path, default=Path("nupkgs"))
    parser.add_argument("--pack-evidence", type=Path, default=Path("pack-evidence"))
    parser.add_argument("--release-evidence", type=Path, default=Path("artifacts/release-evidence"))
    args = parser.parse_args(argv)

    paths = {package_id: args.packages / f"{package_id}.{args.version}.nupkg" for package_id in PACKAGE_IDS}
    if {path.name for path in args.packages.iterdir()} != {path.name for path in paths.values()}:
        raise ValueError("The artifact must contain the three release packages at the requested version.")
    if (args.pack_evidence / "commit.txt").read_text().strip() != args.commit:
        raise ValueError("Package evidence does not match the release commit.")
    expected_hashes = {
        name: checksum
        for checksum, name in (
            line.split("  ", 1) for line in (args.pack_evidence / "SHA256SUMS").read_text().splitlines()
        )
    }
    actual_hashes = {path.name: hashlib.sha256(path.read_bytes()).hexdigest() for path in paths.values()}
    if expected_hashes != actual_hashes:
        raise ValueError("Package hashes do not match the CI evidence.")

    report = {
        "source_sha": args.commit,
        "version": args.version,
        "feed": NUGET_ORG,
        "outcome": "failed",
        "clean_consumers": "unchecked",
        "packages": {
            package_id: {
                "url": f"{FLAT_CONTAINER}/{package_id.lower()}/{args.version}/{path.name.lower()}",
                "ci_sha256": actual_hashes[path.name],
                "public_sha256": None,
                "availability": "unchecked",
                "signature": "unchecked",
                "payload": "unchecked",
            }
            for package_id, path in paths.items()
        },
    }

    with tempfile.TemporaryDirectory() as folder:
        downloads = Path(folder)
        if args.mode == "check":
            missing = verify_published(paths, downloads, report, attempts=1)
            destination = Path(os.environ["RUNNER_TEMP"]) / "nuget-packages-to-push"
            destination.write_text("".join(f"{package.as_posix()}\n" for package in missing), encoding="utf-8")
            with Path(os.environ["GITHUB_OUTPUT"]).open("a", encoding="utf-8") as output:
                print(f"publish={'true' if missing else 'false'}", file=output)
            return

        args.release_evidence.mkdir(parents=True, exist_ok=True)
        try:
            missing = verify_published(paths, downloads, report, attempts=60)
            if missing:
                raise ValueError(f"Packages have not appeared on nuget.org: {', '.join(path.name for path in missing)}")
            report["clean_consumers"] = "failed"
            subprocess.run(
                ["python3", str(Path(__file__).with_name("check-package-consumer.py")),
                 "--packages", str(downloads), "--evidence", str(args.release_evidence / "consumer"),
                 "--expected-commit", args.commit, "--public-feed"],
                check=True,
            )
            report["clean_consumers"] = "passed"
            report["outcome"] = "passed"
        finally:
            (args.release_evidence / "release.json").write_text(
                json.dumps(report, indent=2) + "\n", encoding="utf-8",
            )


if __name__ == "__main__":
    main()
