#!/usr/bin/env python3
"""Pack the solution or verify an existing nuget-packages artifact."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
from urllib.parse import urlsplit
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
SOLUTION = "Incursa.OpenAI.Mcp.slnx"
PACKAGE_IDS = {
    "Incursa.Mcp.Extensions.Events",
    "Incursa.Mcp.Extensions.Events.AspNetCore",
    "Incursa.OpenAI.Mcp.Extensions",
}
FRAMEWORKS = ("net8.0", "net10.0")
NUGET_ORG = "https://api.nuget.org/v3/index.json"
PROJECT_URL = "https://github.com/incursa/openai-mcp-dotnet"
ICON = "icon.png"


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2, sort_keys=True) + "\n", encoding="utf-8")


def check_direct_dependencies(package_id, package):
    events = "Incursa.Mcp.Extensions.Events"
    server = package_id == events + ".AspNetCore"
    versions = {node.get("Include"): node.get("Version")
                for node in ET.parse(ROOT / "Directory.Packages.props").iter("PackageVersion")}
    groups = package["packageDependencies"]
    if set(groups) != set(FRAMEWORKS):
        raise ValueError(f"{package_id} unexpected dependency groups: {sorted(groups)}")
    for framework, dependencies in groups.items():
        expected = []
        if package_id != events:
            expected.append(("ModelContextProtocol", versions["ModelContextProtocol"]))
            if framework == "net8.0":
                expected.append(("System.Text.Json", versions["System.Text.Json"]))
        if server:
            expected.append((events, package["version"]))
        actual = sorted((item["id"], item["version"]) for item in dependencies)
        if actual != sorted(expected):
            raise ValueError(f"{package_id} {framework} expected {expected}, found {actual}")
    references = {framework: ["Microsoft.AspNetCore.App"] for framework in FRAMEWORKS} if server else {}
    if package["frameworkReferences"] != references:
        raise ValueError(f"{package_id} unexpected framework references: {package['frameworkReferences']}")


def check_package_page(archive, metadata, package_id):
    repository = metadata.find("{*}repository")
    if (metadata.findtext("{*}projectUrl") != PROJECT_URL or repository is None
            or repository.get("url") != PROJECT_URL or repository.get("type") != "git"):
        raise ValueError(f"{package_id} must link to the public project and Git repository.")

    if (metadata.findtext("{*}icon") != ICON or archive.namelist().count(ICON) != 1
            or "package-icon.png" in archive.namelist()
            or archive.read(ICON) != (ROOT / "NuGet" / ICON).read_bytes()):
        raise ValueError(f"{package_id} must embed and declare the Incursa package icon.")

    readme = metadata.findtext("{*}readme")
    if (readme != "README.md" or archive.namelist().count(readme) != 1
            or not {"LICENSE", "NOTICE.md"}.issubset(archive.namelist())):
        raise ValueError(f"{package_id} must include LICENSE, NOTICE.md, and the declared README.md.")
    text = archive.read(readme).decode("utf-8-sig")
    lines = text.splitlines()
    if not lines or lines[0] != f"# {package_id}" or f"dotnet add package {package_id}" not in lines:
        raise ValueError(f"{package_id} README must identify the package and show its install command.")
    # NuGet.org has no source-tree base for relative Markdown links.
    for target in re.findall(r"\]\(([^)]*)\)", text):
        url = urlsplit(target)
        if url.scheme != "https" or not url.hostname:
            raise ValueError(f"{package_id} README needs an absolute HTTPS link: {target}")
        if target.startswith(PROJECT_URL + "/blob/main/"):
            path = url.path.removeprefix(urlsplit(PROJECT_URL).path + "/blob/main/")
            if not (ROOT / path).is_file():
                raise ValueError(f"{package_id} README links to a missing source file: {target}")


def inspect_packages(package_dir, evidence_dir, expected_commit):
    packages = {}
    checksums = []
    for nupkg in sorted(package_dir.glob("*.nupkg")):
        with zipfile.ZipFile(nupkg) as archive:
            nuspec, = (name for name in archive.namelist() if name.endswith(".nuspec"))
            metadata = ET.fromstring(archive.read(nuspec)).find("{*}metadata")
            license_metadata = metadata.find("{*}license")
            if (license_metadata is None or license_metadata.get("type") != "expression"
                    or license_metadata.text != "Apache-2.0"):
                raise ValueError(f"{nupkg.name} must declare the Apache-2.0 license expression.")
            package_id = metadata.findtext("{*}id")
            if package_id not in PACKAGE_IDS or package_id in packages:
                raise ValueError(f"Unexpected or duplicate package ID: {package_id}")
            check_package_page(archive, metadata, package_id)
        version = metadata.findtext("{*}version")
        if not version:
            raise ValueError(f"Missing package version: {package_id}")
        repository = metadata.find("{*}repository")
        packages[package_id] = {
            "version": version,
            "licenseExpression": license_metadata.text,
            "repository": repository.attrib if repository is not None else {},
            "packageDependencies": {
                group.attrib["targetFramework"]: [dependency.attrib for dependency in group]
                for group in metadata.findall("{*}dependencies/{*}group")
            },
            "frameworkReferences": {
                group.attrib["targetFramework"]: [reference.attrib["name"] for reference in group]
                for group in metadata.findall("{*}frameworkReferences/{*}group")
            },
        }
        check_direct_dependencies(package_id, packages[package_id])
        checksums.append(f"{hashlib.sha256(nupkg.read_bytes()).hexdigest()}  {nupkg.name}\n")

    if missing := PACKAGE_IDS - packages.keys():
        raise ValueError(f"Missing packages: {', '.join(sorted(missing))}")
    commits = {package["repository"].get("commit", "") for package in packages.values()}
    if len(commits) != 1 or not re.fullmatch(r"[0-9a-f]{40}", next(iter(commits))):
        raise ValueError("Packages must report the same repository commit in their nuspecs.")
    commit = next(iter(commits))
    if expected_commit and commit != expected_commit:
        raise ValueError("Package repository commit does not match the expected SHA.")

    evidence_dir.mkdir(parents=True, exist_ok=True)
    (evidence_dir / "SHA256SUMS").write_text("".join(checksums), encoding="utf-8")
    (evidence_dir / "commit.txt").write_text(commit + "\n", encoding="utf-8")
    write_json(evidence_dir / "dependencies.json", packages)
    return packages


def write_consumer(project_dir, package_dir, packages, framework, public_feed):
    write_json(project_dir / "global.json", {
        "sdk": {
            "version": framework.removeprefix("net") + ".100",
            "rollForward": "latestFeature",
            "allowPrerelease": False,
        },
    })

    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="nuget.org", value=NUGET_ORG)
    ET.SubElement(ET.SubElement(config, "fallbackPackageFolders"), "clear")
    if not public_feed:
        ET.SubElement(sources, "add", key="local", value=str(package_dir))
        mapping = ET.SubElement(config, "packageSourceMapping")
        local = ET.SubElement(mapping, "packageSource", key="local")
        for package_id in sorted(packages):
            ET.SubElement(local, "package", pattern=package_id)
        ET.SubElement(ET.SubElement(mapping, "packageSource", key="nuget.org"), "package", pattern="*")
    ET.ElementTree(config).write(project_dir / "NuGet.config", encoding="utf-8")

    project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    properties = ET.SubElement(project, "PropertyGroup")
    ET.SubElement(properties, "TargetFramework").text = framework
    ET.SubElement(properties, "TreatWarningsAsErrors").text = "true"
    references = ET.SubElement(project, "ItemGroup")
    for package_id, package in packages.items():
        ET.SubElement(references, "PackageReference", Include=package_id, Version=f"[{package['version']}]")
    ET.ElementTree(project).write(project_dir / "Consumer.csproj", encoding="utf-8")
    (project_dir / "PackageReferences.cs").write_text(
        """using System;
using Incursa.Mcp.Extensions.Events;
using Incursa.Mcp.Extensions.Events.AspNetCore;
using Incursa.OpenAI.Mcp.Extensions;

internal static class PackageReferences
{
    internal static readonly Type[] Types =
    {
        typeof(EventSubscriptionService),
        typeof(ServiceCollectionExtensions),
        typeof(OpenAiMcpConstants),
    };
}
""", encoding="utf-8")


def verify_consumer(package_dir, evidence_dir, packages, framework, public_feed):
    # Leave room for NuGet's generated HTTP cache names on Windows.
    with tempfile.TemporaryDirectory(prefix="mcp-") as folder:
        project_dir = Path(folder)
        write_consumer(project_dir, package_dir, packages, framework, public_feed)
        env = {
            **os.environ,
            "NUGET_PACKAGES": str(project_dir / "packages"),
            "NUGET_HTTP_CACHE_PATH": str(project_dir / "http-cache"),
        }
        print(f"Restoring and building the {framework} consumer.", flush=True)
        subprocess.run(
            ["dotnet", "restore", "Consumer.csproj", "--configfile", "NuGet.config", "--verbosity", "minimal"],
            cwd=project_dir, env=env, check=True,
        )
        for package_id, package in packages.items():
            version = package["version"]
            name = f"{package_id}.{version}.nupkg"
            restored = project_dir / "packages" / package_id.lower() / version.lower() / name.lower()
            if restored.read_bytes() != (package_dir / name).read_bytes():
                raise ValueError(f"The restored package differs from the supplied artifact: {name}")
        subprocess.run(
            ["dotnet", "build", "Consumer.csproj", "-c", "Release", "--no-restore", "--verbosity", "minimal"],
            cwd=project_dir, env=env, check=True,
        )
        assets = json.loads((project_dir / "obj/project.assets.json").read_text(encoding="utf-8"))
        write_json(evidence_dir / f"resolved-{framework}.json", sorted(assets["targets"][framework]))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--packages", type=Path, help="verify existing .nupkg files instead of packing")
    parser.add_argument("--evidence", type=Path, help="directory for the package verification evidence")
    parser.add_argument("--expected-commit", help="require this full Git SHA in package metadata")
    parser.add_argument("--public-feed", action="store_true",
                        help="restore from nuget.org and compare against the supplied signed packages")
    args = parser.parse_args()
    if args.public_feed and args.packages is None:
        parser.error("--public-feed requires --packages")

    output_root = ROOT / "artifacts/package-consumer"
    if args.packages is None or args.evidence is None:
        output_root.mkdir(parents=True, exist_ok=True)
        output_root = Path(tempfile.mkdtemp(prefix="run-", dir=output_root))
    package_dir = args.packages.resolve() if args.packages else output_root / "nupkgs"
    evidence_dir = args.evidence.resolve() if args.evidence else output_root / "pack-evidence"

    if args.packages is None:
        subprocess.run(
            ["dotnet", "restore", SOLUTION, "--configfile", "NuGet.config", "--verbosity", "minimal"],
            cwd=ROOT, check=True,
        )
        subprocess.run(
            ["dotnet", "pack", SOLUTION, "-c", "Release", "--no-restore", "-o", str(package_dir),
             "--verbosity", "minimal"],
            cwd=ROOT, check=True,
        )

    packages = inspect_packages(package_dir, evidence_dir, args.expected_commit)
    for framework in FRAMEWORKS:
        verify_consumer(package_dir, evidence_dir, packages, framework, args.public_feed)
    print(f"Verified packages in {package_dir}. Evidence: {evidence_dir}")


if __name__ == "__main__":
    main()
