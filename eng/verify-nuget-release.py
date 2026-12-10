#!/usr/bin/env python3
"""Verify the CI package set and compare it with NuGet's repository-signed copies."""

import argparse
import hashlib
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
PACKAGES = Path("nupkgs")
EVIDENCE = Path("pack-evidence")


def payload(package):
    with zipfile.ZipFile(package) as archive:
        return {
            name: hashlib.sha256(archive.read(name)).hexdigest()
            for name in archive.namelist()
            if name not in {".signature.p7s", "_rels/.rels"}
            and not name.startswith("package/services/metadata/core-properties/")
            and not name.endswith("/")
        }


def verify_published(local, package_id, version, attempts):
    lower_id = package_id.lower()
    base = "https://api.nuget.org/v3-flatcontainer"
    url = f"{base}/{lower_id}/{version}/{lower_id}.{version}.nupkg"
    with tempfile.TemporaryDirectory() as folder:
        downloaded = Path(folder) / local.name
        for attempt in range(attempts):
            try:
                with urlopen(url, timeout=30) as response, downloaded.open("wb") as destination:
                    shutil.copyfileobj(response, destination)
                break
            except HTTPError as error:
                if error.code == 404 and attempt == attempts - 1:
                    return False
                if error.code != 404:
                    raise
                time.sleep(10)

        subprocess.run(["dotnet", "nuget", "verify", str(downloaded), "--all"], check=True)
        if payload(local) != payload(downloaded):
            raise ValueError(f"{package_id} {version} already exists with a different payload.")
        print(f"Verified NuGet signature and package contents for {package_id} {version}.", flush=True)
        return True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("check", "wait"))
    parser.add_argument("version")
    parser.add_argument("commit")
    args = parser.parse_args()

    names = [f"{package_id}.{args.version}.nupkg" for package_id in PACKAGE_IDS]
    if {path.name for path in PACKAGES.iterdir()} != set(names):
        raise ValueError("The artifact must contain the three release packages at the requested version.")
    if (EVIDENCE / "commit.txt").read_text().strip() != args.commit:
        raise ValueError("Package evidence does not match the release commit.")
    expected_hashes = {
        name: checksum
        for checksum, name in (line.split("  ", 1) for line in (EVIDENCE / "SHA256SUMS").read_text().splitlines())
    }
    actual_hashes = {name: hashlib.sha256((PACKAGES / name).read_bytes()).hexdigest() for name in names}
    if expected_hashes != actual_hashes:
        raise ValueError("Package hashes do not match the CI evidence.")

    missing = []
    for package_id, name in zip(PACKAGE_IDS, names):
        local = PACKAGES / name
        attempts = 60 if args.mode == "wait" else 1
        if not verify_published(local, package_id, args.version, attempts):
            missing.append(local.as_posix())

    if args.mode == "wait" and missing:
        raise ValueError(f"Packages have not appeared on nuget.org: {', '.join(missing)}")
    if args.mode == "check":
        destination = Path(os.environ["RUNNER_TEMP"]) / "nuget-packages-to-push"
        destination.write_text("".join(f"{package}\n" for package in missing), encoding="utf-8")
        with Path(os.environ["GITHUB_OUTPUT"]).open("a", encoding="utf-8") as output:
            print(f"publish={'true' if missing else 'false'}", file=output)


if __name__ == "__main__":
    main()
