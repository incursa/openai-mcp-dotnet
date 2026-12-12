#!/usr/bin/env python3
"""Build the reference app against NuGet.org packages and check its loopback MCP endpoint."""

import argparse
from http.client import HTTPConnection
from itertools import count
import json
from pathlib import Path
import re
import subprocess
import tempfile
import time
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
APP = "Incursa.OpenAI.Mcp.ReferenceApp"
SAMPLE = ROOT / "samples" / APP
LEGACY = "2025-11-25"
MODERN = "2026-07-28"
UI_MIME_TYPE = "text/html;profile=mcp-app"


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def check_mcp(http, version):
    client = {"name": "reference-http-check", "version": "1.0.0"}
    headers = {
        "Accept": "application/json, text/event-stream",
        "Content-Type": "application/json",
        "MCP-Protocol-Version": version,
        "X-Demo-User": "test-user",
        "X-Demo-Tenant": "demo",
        "X-Demo-Scopes": "reference.read",
    }
    ids = count(1)

    def rpc(method, params, notification=False):
        payload = {"jsonrpc": "2.0", "method": method, "params": params}
        request_headers = headers.copy()
        if version == MODERN:
            request_headers["Mcp-Method"] = method
            target = params.get("name") or params.get("uri")
            if target:
                request_headers["Mcp-Name"] = target
            params["_meta"] = {
                "io.modelcontextprotocol/protocolVersion": version,
                "io.modelcontextprotocol/clientInfo": client,
                "io.modelcontextprotocol/clientCapabilities": {
                    "extensions": {"io.modelcontextprotocol/ui": {"mimeTypes": [UI_MIME_TYPE]}},
                },
            }
        if not notification:
            payload["id"] = next(ids)
        http.request("POST", "/mcp", json.dumps(payload), request_headers)
        with http.getresponse() as response:
            body = response.read().decode("utf-8")
            expected = 202 if notification else 200
            require(response.status == expected, f"{method} returned HTTP {response.status}: {body}")
            if notification:
                return
            if response.headers.get_content_type() == "text/event-stream":
                messages = (json.loads(line[5:]) for line in body.splitlines() if line.startswith("data:"))
                reply = next((message for message in messages if message.get("id") == payload["id"]), {})
            else:
                reply = json.loads(body)
            require(reply.get("jsonrpc") == "2.0" and reply.get("id") == payload["id"], f"Invalid {method} reply")
            require("result" in reply, f"{method} returned {reply}")
            return reply["result"]

    def call(name, arguments):
        result = rpc("tools/call", {"name": name, "arguments": arguments})
        require(not result.get("isError"), f"{name} returned {result}")
        return result["structuredContent"]

    if version == LEGACY:
        discovery = rpc("initialize", {"protocolVersion": version, "clientInfo": client, "capabilities": {}})
        require(discovery["protocolVersion"] == version, "Legacy initialize selected the wrong version")
        rpc("notifications/initialized", {}, notification=True)
    else:
        discovery = rpc("server/discover", {})
        require(version in discovery["supportedVersions"], "Modern discovery omitted its protocol version")

    mention_tool = discovery["capabilities"]["extensions"]["openai/mentions"]["searchTool"]
    tools = {tool["name"]: tool for tool in rpc("tools/list", {})["tools"]}
    require(tools[mention_tool]["annotations"]["readOnlyHint"], "Mention search must be read-only")
    ui_uri = tools["reference_open_app"]["_meta"]["ui"]["resourceUri"]
    resources = rpc("resources/list", {})["resources"]
    require(any(resource["uri"] == ui_uri for resource in resources), "UI resource missing from catalog")
    ui, = rpc("resources/read", {"uri": ui_uri})["contents"]
    require(ui["mimeType"] == UI_MIME_TYPE and "<title>Reference projects</title>" in ui["text"], "Unexpected UI resource")
    require(call("reference_open_app", {})["projects"], "Entrypoint returned no projects")
    mention, = call(mention_tool, {"query": "store"})["items"]
    require(mention["type"] == "resource_link", "Mention search must return a resource link")
    project, = rpc("resources/read", {"uri": mention["uri"]})["contents"]
    require(project["uri"] == mention["uri"] and project["mimeType"] == "application/json", "Unexpected mention resource")
    require(json.loads(project["text"])["id"] == "project_refresh", "Mention did not resolve to the synthetic project")
    require(call("reference_collect_details", {})["status"] == "arguments_required", "Unsupported form must fall back")
    values = {"label": "ALPHA", "copies": 2}
    accepted = call("reference_collect_details", values)
    require(accepted["status"] == "accepted" and accepted["values"] == values, "Direct form arguments failed")
    print(f"MCP {version} passed discovery, tools, UI and mention reads, and form fallback.")


def wait_for_port(server, log):
    deadline = time.monotonic() + 20
    while server.poll() is None and time.monotonic() < deadline:
        match = re.search(r"Now listening on: http://127\.0\.0\.1:(\d+)", log.read_text(encoding="utf-8"))
        if match:
            return int(match[1])
        time.sleep(0.1)
    raise RuntimeError(f"Reference app did not start.\n{log.read_text(encoding='utf-8')}")


RELEASED = {"Incursa.Mcp.Extensions.Events", "Incursa.Mcp.Extensions.Events.AspNetCore",
            "Incursa.OpenAI.Mcp.Extensions"}


def check_packages(libraries):
    pins = {node.get("Include"): node.get("Version")
            for node in ET.parse(ROOT / "Directory.Packages.props").iter("PackageVersion")}
    for package in sorted(RELEASED):
        pin = pins.get(package, "")
        require(re.fullmatch(r"\[[^,\]]+\]", pin), f"Expected exact version for {package}")
        expected = f"{package}/{pin[1:-1]}"
        matches = [name for name in libraries if name.partition("/")[0] == package]
        require(matches == [expected], f"Expected {expected}, found {matches}")
    for name, library in libraries.items():
        if library["type"] == "project":
            require(name.partition("/")[0] == APP, f"Unexpected project reference {name}")
        if name.startswith(("Incursa.", "ModelContextProtocol")) and name.partition("/")[0] != APP:
            require(library["type"] == "package", f"Expected a NuGet package for {name}")
            print(name, flush=True)


def check_plugin(output):
    plugin = output / "plugin"
    manifest = json.loads((plugin / "plugin.json").read_text(encoding="utf-8"))
    onboarding = manifest["extensions"]["com.openai"]["onboardingSkill"]
    require(onboarding == "./skills/onboarding/SKILL.md", "Unexpected onboarding path")
    for skill in (plugin / onboarding, plugin / "skills/reference-projects/SKILL.md"):
        require(skill.read_bytes().strip(), f"Empty skill at {skill}")
    source = SAMPLE / "plugin"
    expected = {path.relative_to(source) for path in source.rglob("*") if path.is_file()}
    actual = {path.relative_to(plugin) for path in plugin.rglob("*") if path.is_file()}
    require(expected == actual, f"Plugin file set differs at {expected ^ actual}")
    for relative in expected:
        require((plugin / relative).read_bytes() == (source / relative).read_bytes(), f"Plugin mismatch at {relative}")


def main():
    subprocess.run(["dotnet", "--version"], cwd=ROOT, check=True)
    artifacts = ROOT / "artifacts"
    artifacts.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="reference-app-", dir=artifacts) as scratch:
        work = Path(scratch)
        build_args = [str(SAMPLE / f"{APP}.csproj"), "--artifacts-path", scratch, "-p:UseReleasedMcpPackages=true"]
        subprocess.run(["dotnet", "restore", *build_args, "--configfile", "NuGet.config",
                        "--packages", str(work / "packages"), "--no-http-cache"], cwd=ROOT, check=True)
        subprocess.run(["dotnet", "build", *build_args, "-c", "Release", "--no-restore"], cwd=ROOT, check=True)
        output = work / "bin" / APP / "release_net10.0"
        libraries = json.loads((output / f"{APP}.deps.json").read_text(encoding="utf-8"))["libraries"]
        check_packages(libraries)
        check_plugin(output)
        published = work / "published"
        subprocess.run(["dotnet", "publish", *build_args, "-c", "Release", "-f", "net10.0", "--no-build", "-o", str(published)],
                       cwd=ROOT, check=True)
        check_plugin(published)
        print("Released plugin passed build and publish checks.", flush=True)

        log = work / "server.log"
        with log.open("w", encoding="utf-8") as output_log, subprocess.Popen(
            ["dotnet", str(output / f"{APP}.dll"), "--urls", "http://127.0.0.1:0",
             "--Mcp:EnableLegacyElicitation=false", "--Logging:LogLevel:Microsoft.Hosting.Lifetime=Information"],
            cwd=SAMPLE, stdout=output_log, stderr=subprocess.STDOUT,
        ) as server:
            try:
                http = HTTPConnection("127.0.0.1", wait_for_port(server, log), timeout=10)
                try:
                    http.request("GET", "/health")
                    with http.getresponse() as health:
                        require(health.status == 200 and json.load(health)["status"] == "ok", "Health check failed")
                    for version in (LEGACY, MODERN):
                        check_mcp(http, version)
                finally:
                    http.close()
            finally:
                server.terminate()
                try:
                    server.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    server.kill()


def check_source_plugin():
    with tempfile.TemporaryDirectory(prefix="source-", dir=ROOT / "artifacts") as scratch:
        work = Path(scratch)
        args = [str(SAMPLE / f"{APP}.csproj"), "--artifacts-path", scratch, "-p:UseReleasedMcpPackages=false"]
        subprocess.run(["dotnet", "restore", *args, "--configfile", "NuGet.config", "--packages", str(work / "packages"),
                        "--no-http-cache"], cwd=ROOT, check=True)
        published = work / "published"
        subprocess.run(["dotnet", "publish", *args, "-c", "Release", "-f", "net10.0", "--no-restore", "-o", str(published)],
                       cwd=ROOT, check=True)
        check_plugin(work / "bin" / APP / "release_net10.0")
        check_plugin(published)
        print("Source plugin passed build and publish checks.", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check-source-plugin", action="store_true", help="also verify source-backed build and publish outputs")
    args = parser.parse_args()
    main()
    if args.check_source_plugin:
        check_source_plugin()
