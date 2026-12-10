#!/usr/bin/env python3
"""Reject likely credentials in added lines and in repository NuGet configs."""

import argparse
from pathlib import Path
import re
import subprocess
import xml.etree.ElementTree as ET

PATTERNS = {
    "GitHub token": r"\b(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,})\b",
    "NuGet API key": r"\boy2[a-z0-9]{35,}\b",
    "URL with embedded credentials": r"https?://[^/\s:@?#]+:[^/\s@?#]+@",
    "URL with a secret query parameter": r"[?&](?:api[_-]?key|access[_-]?token|token|sig|password)=[^\s<>$%&\"']+",
    "private key": r"-----BEGIN [A-Z ]*PRIVATE KEY-----",
    "literal credential": (
        r"(?i)\b(?:[\w-]+[_-])?(?:cleartextpassword|password|passwd|client[_-]?secret|"
        r"api[_-]?key|access[_-]?token|token)[\"']?\s*[:=]\s*(?:"
        r"\"[^$\"%<>{}\s][^\"\r\n]{2,}\"|'[^$'%<>{}\s][^'\r\n]{2,}'|"
        r"[a-z0-9][^\s\"'`;,#<>{})\]]{7,}(?=[\s;\"'`,#)\]]|$))"
    ),
    "literal authorization header": r"(?i)\bAuthorization\s*:\s*(?:Basic|Bearer)\s+[A-Za-z0-9._+/=-]{12,}",
}


def git(*args):
    return subprocess.check_output(["git", *args]).decode("utf-8", errors="replace")


def matching_patterns(line):
    return [name for name, pattern in PATTERNS.items() if re.search(pattern, line)]


def display_path(path):
    return "<redacted filename>" if matching_patterns(path) else repr(path)


def scan_lines(path, lines):
    for number, line in lines:
        for name in matching_patterns(line):
            yield f"{display_path(path)} line {number}: {name}"


def added_lines(base):
    path = ""
    for line in git("diff", "--no-color", "--no-ext-diff", "--no-textconv",
                    "--no-renames", "--unified=0", base, "--").splitlines():
        if line.startswith("+++ "):
            path = line[4:]
        elif line.startswith("@@ "):
            number = int(re.search(r"\+(\d+)", line)[1])
        elif line.startswith("+"):
            yield from scan_lines(path, [(number, line[1:])])
            number += 1


def scan_config(path):
    location = display_path(str(path))
    try:
        config = ET.parse(path)
    except ET.ParseError:
        yield f"{location}: invalid NuGet XML"
        return
    for element in config.iter():
        tag = element.tag.rsplit("}", 1)[-1].lower()
        key = element.get("key", "").lower()
        if tag in {"packagesourcecredentials", "apikeys"} or key in {
            "username", "password", "cleartextpassword", "apikey", "token",
            "http_proxy.user", "http_proxy.password",
        }:
            yield f"{location}: NuGet credential settings are forbidden"
        for value in [element.text or "", *element.attrib.values()]:
            for name in matching_patterns(value):
                yield f"{location}: {name}"
            if re.search(r"https?://[^/\s:@?#]+@", value):
                yield f"{location}: URL with embedded user information"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", default="HEAD", help="compare the working tree against this commit")
    args = parser.parse_args()
    base = args.base
    if re.fullmatch(r"0{40}", base):
        base = git("hash-object", "-t", "tree", "/dev/null").strip()
    else:
        base = git("rev-parse", "--verify", "--end-of-options", f"{base}^{{commit}}").strip()

    findings = list(added_lines(base))
    tracked = set(git("ls-files", "--cached", "-z").split("\0"))
    untracked = set(git("ls-files", "--others", "--exclude-standard", "-z").split("\0"))
    for path in sorted(tracked | untracked):
        file = Path(path)
        if not file.is_file():
            continue
        if file.name.lower() == "nuget.config":
            findings.extend(scan_config(file))
        elif path in untracked:
            lines = file.read_text(encoding="utf-8", errors="replace").splitlines()
            findings.extend(scan_lines(path, enumerate(lines, start=1)))
    if findings:
        raise SystemExit("Potential credentials detected:\n" + "\n".join(sorted(set(findings))))
    print("Credential check passed for the repository diff and NuGet configs.")


if __name__ == "__main__":
    main()
