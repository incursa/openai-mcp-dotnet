# Package consumption and private app installation

## Install the .NET packages

All three packages support `net8.0` and `net10.0` and use the Apache-2.0 license. Each package includes `LICENSE`, `NOTICE.md`, and its own `README.md`. For prerelease testing, use a local build, an accessible CI artifact, or an approved feed that carries the packages. After publication to NuGet.org, restore the approved release version directly from that feed. [License](../LICENSE) · [Notices](../NOTICE.md)

| Package | Direct packages on net8.0 | Direct packages on net10.0 | Framework reference on both |
| --- | --- | --- | --- |
| Incursa.Mcp.Extensions.Events | None | None | None |
| Incursa.Mcp.Extensions.Events.AspNetCore | Incursa.Mcp.Extensions.Events (build version), ModelContextProtocol 2.4.1, System.Text.Json 10.0.16 | Incursa.Mcp.Extensions.Events (build version), ModelContextProtocol 2.5.0 | Microsoft.AspNetCore.App |
| Incursa.OpenAI.Mcp.Extensions | ModelContextProtocol 2.4.1, System.Text.Json 10.0.16 | ModelContextProtocol 2.5.0 | None |

The .NET 8 HTTP transport requires exactly `ModelContextProtocol` 2.4.1. The .NET 10 sample uses the 2.5.0 transport. See the [SDK compatibility decision](upstream-references.md#c-sdk).

Package versions are minimums. External versions come from Directory.Packages.props. The base runtime is implicit. Transitive packages such as ModelContextProtocol.Core are resolved by NuGet and excluded from this table.

The sample's hosting dependencies are separate from the packaged libraries. See `dependencies.json` in the CI `pack-evidence` artifact for declared package and framework references, and `resolved-net8.0.json` and `resolved-net10.0.json` for the actual package versions restored by the CI consumers.

### Pin a build

All three packages share the `VersionPrefix` in `Directory.Build.props`, currently `1.0.0`. A GitHub Actions build appends `-ci.<run-id>.<run-attempt>`. A local pack uses the version prefix by default. Use a clean checkout at a known commit for a local build you intend to share.

Record the exact version, full checkout SHA from `pack-evidence/commit.txt`, and CI run ID and attempt. Keep the artifact or a verified copy if you need it after CI retention expires. For pull request CI, the checkout SHA can be the generated merge commit. Pin all packages you use from a build together. NuGet's brackets restrict each reference to one exact version. For example, after substituting your artifact's version, add these references to your project. [NuGet package version ranges](https://learn.microsoft.com/en-us/nuget/concepts/package-versioning#version-ranges).

```xml
<ItemGroup>
  <PackageReference Include="Incursa.Mcp.Extensions.Events" Version="[1.0.0-ci.123456789.1]" />
  <PackageReference Include="Incursa.Mcp.Extensions.Events.AspNetCore" Version="[1.0.0-ci.123456789.1]" />
  <PackageReference Include="Incursa.OpenAI.Mcp.Extensions" Version="[1.0.0-ci.123456789.1]" />
</ItemGroup>
```

With Central Package Management, place the exact versions in `PackageVersion` entries in `Directory.Packages.props` and omit `Version` from each `PackageReference`. An application can commit its `packages.lock.json` and use `dotnet restore --locked-mode` to pin transitive versions as well.

The SDK builds with deterministic compilation and enables CI path normalization when `CI=true`. It emits embedded debug symbols with SourceLink information and records the Git repository URL and commit in each package's nuspec. Access to private sources during debugging requires repository access. Use the archived packages and their SHA256 checksums when you need the exact bytes. A local rebuild can use a different SDK patch, version suffix, or working tree.

### Use the CI artifact as a local source

Authenticate GitHub CLI with repository read access. Choose a successful run and attempt and download into fresh directories at the root of your consumer project. Enter the matching run ID and attempt suffix before running these commands. The first attempt uses an empty suffix, and subsequent attempts use `-attempt-2`, `-attempt-3`, and so on. [GitHub CLI artifact download](https://cli.github.com/manual/gh_run_download).

```bash
run_id=123456789
artifact_suffix=
gh run download "$run_id" --repo incursa/openai-mcp-dotnet --name "nuget-packages${artifact_suffix}" --dir ./nupkgs
gh run download "$run_id" --repo incursa/openai-mcp-dotnet --name "pack-evidence${artifact_suffix}" --dir ./pack-evidence
(cd ./nupkgs && sha256sum --check ../pack-evidence/SHA256SUMS)
cat ./pack-evidence/commit.txt
```

Check the recorded SHA against the checkout commit you intended to use. Create this `NuGet.config` alongside the consumer project. The three exact package IDs map exclusively to the local source, and NuGet.org supplies their public dependencies. [NuGet package source mapping](https://learn.microsoft.com/en-us/nuget/consume-packages/package-source-mapping).

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="Incursa" value="./nupkgs" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="Incursa">
      <package pattern="Incursa.Mcp.Extensions.Events" />
      <package pattern="Incursa.Mcp.Extensions.Events.AspNetCore" />
      <package pattern="Incursa.OpenAI.Mcp.Extensions" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

Use an empty packages cache on first restore to exercise the mapping. Run these commands from the consumer project directory.

```bash
export NUGET_PACKAGES="$(mktemp -d)"
dotnet restore --configfile ./NuGet.config --verbosity minimal
dotnet build --no-restore --verbosity minimal
```

To pack and check both clean consumers from a local clone, install the SDK selected by `global.json` and the .NET 8 and 10 SDKs, then run `python3 eng/check-package-consumer.py` from the repository root. The script checks the license expression and packaged license, notice, and readme. It restores each consumer with an empty cache, using the local packages and NuGet.org for their public dependencies. It prints the package and evidence folders under `artifacts/package-consumer/`. To verify existing packages, add `--packages /path/to/nupkgs`.

### Restore offline

On a connected machine, restore the exact consumer project with the local-source config above. Install the same SDKs and targeting packs you will use offline. Include every target framework and runtime identifier the offline build needs in this restore. Populate a flat offline source from the fresh global-packages cache, which contains both the Incursa packages and their transitive dependencies.

```bash
export NUGET_PACKAGES="$(mktemp -d)"
dotnet restore --configfile ./NuGet.config --use-lock-file --verbosity minimal
mkdir -p ./offline-packages
find "$NUGET_PACKAGES" -type f -name '*.nupkg' -exec cp {} ./offline-packages/ \;
```

Transfer the project, `packages.lock.json`, and `offline-packages` to the offline machine. Create `NuGet.Offline.config` from the example above with `<clear />` and a single source named `Offline` pointing to `./offline-packages`. Replace the mapping with a single `Offline` entry with pattern `*`. Disable network-based NuGet audit for this offline restore only.

```bash
export NUGET_PACKAGES="$(mktemp -d)"
dotnet restore --configfile ./NuGet.Offline.config --locked-mode -p:NuGetAudit=false --verbosity minimal
dotnet build --no-restore --verbosity minimal
```

### Use an approved private feed

Replace the `Incursa` local source value in the example with the approved HTTPS NuGet V3 service index. Keep the exact source mappings and leave `NuGet.config` credential-free. Use the feed's credential provider where available, or inject the environment variable `NuGetPackageSourceCredentials_Incursa` from your secret manager. The name must match the source key, and NuGet expects the format `Username=<account>;Password=<read-token>`. Scope the token to package read access. [NuGet authenticated feeds](https://learn.microsoft.com/en-us/nuget/consume-packages/consuming-packages-authenticated-feeds).

In an authorized consumer CI job, store the full credential value as a masked CI secret and map it directly to the environment variable for the restore step. Keep shell tracing and detailed or diagnostic restore output disabled. Keep credential values out of commands, logs, and artifacts, and avoid printing the environment. This repository's CI needs only the local packages and NuGet.org. Its credential check scans added lines and repository NuGet configs before the build.

## Install a private MCP app

### Authenticated remote MCP server

Host the ASP.NET Core application on an HTTPS endpoint and map its streamable HTTP transport at `/mcp`. Configure OAuth 2.1 authorization-server and protected-resource discovery, PKCE, an audience scoped to the MCP server, and least-privilege per-tool scopes. Enforce authorization again in every tool and event operation.

In ChatGPT, create a private custom MCP server plugin, enter the HTTPS `/mcp` URL and authentication settings, install it in the intended workspace, then verify discovery, tool visibility, entrypoint metadata, and a read-only invocation. Refresh plugin metadata after deployment changes.

### Secure MCP Tunnel

Use the official OpenAI tunnel client for a local or privately routed server when public ingress is not appropriate. The tunnel is outbound HTTPS and requires the intended Platform organization and ChatGPT workspace association plus the appropriate tunnel roles. The OAuth authorization server is not automatically tunneled; it must remain reachable through its supported path.

Validate tunnel health, MCP discovery, authentication, and tool invocation before attempting UI extensions. Do not expose production credentials or customer data during qualification.

### Desktop-local marketplace

A complete Agent Plugins package can be installed from a repository-local or personal desktop marketplace. This supports local skills, assets, and MCP configuration, but does not make the plugin available to cloud or mobile clients. Refresh or reinstall after manifest and asset changes as required by the desktop client.

### Human verification checklist

- Confirm the target ChatGPT account exposes private plugin creation or tunnel installation.
- Complete interactive OAuth consent.
- Confirm global, thread, and inline rendering on each intended host.
- Confirm file and WebMCP behavior on desktop separately.
- Confirm event subscription challenge and signed delivery through a controlled callback.
- Record the client, build, protocol revision, feature, and result. Mark untested surfaces unverified.
