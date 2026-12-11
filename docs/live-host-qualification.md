# Live-host qualification

The [reference app smoke check](../samples/Incursa.OpenAI.Mcp.ReferenceApp/README.md#run-the-checks) exercises released packages and loopback MCP. Host compatibility is a separate result.

## Manual release gate for a target host

Use this optional gate when a release intends to claim compatibility with a specific host surface. Use an existing authorized installation and a temporary instance with synthetic data. Choose an authenticated HTTPS or Secure MCP Tunnel setup already available for that host. Keep the demo header authentication on loopback. If authorized access is unavailable, record `NOT VERIFIED` for that surface. [Private installation guide](private-installation.md)

1. Run the local smoke check and record the deployed commit, package and SDK versions, host client version, platform, and surface. Refresh the host's catalog after installing the matching plugin manifest.
2. Verify the negotiated protocol and that the host discovers the tools and UI resource. Open the entrypoint on the intended surface, then search for `store` in the composer and select the result. Check whether the host consumes the same URI that `resources/read` resolves for the synthetic project.
3. If the intended surface supports extended elicitation, call `reference_collect_details` with empty arguments. Record the client form capabilities, whether the native form rendered, and whether submitting `ALPHA` and `2` completed the tool call. Verify the MRTR continuation on modern connections. Record a native resource picker separately if it was exercised, including which selection modes appeared and what URI was returned. The sample's label-and-count form verifies basic form behavior only.
4. With a client that omits the required form capabilities, verify `arguments_required` and a successful retry with direct tool arguments. Record the observed results for the release's intended surface. Keep raw traces, host URLs, account or tenant values, and credentials out of the repository. When several compatibility changes were tested together, record the combined result and leave individual causes open.

## PR #3 offline baseline

[PR #3](https://github.com/incursa/openai-mcp-dotnet/pull/3) recorded offline checks of the [PR #1](https://github.com/incursa/openai-mcp-dotnet/pull/1) reference app at `ad3b2c2`, including Agent Plugins manifest corrections. Live ChatGPT, Secure MCP Tunnel, and authorized private host access were unavailable. The historical checklist below preserves those results. See the integrated app's local evidence for [discovery](evidence/discovery.md), [elicitation](evidence/elicitation.md), and [events](evidence/events-webhooks.md).

## Run metadata

| Field | Value |
| --- | --- |
| Repository | `incursa/openai-mcp-dotnet` |
| Working branch | `users/samuelmcaravey/live-host-qualification` |
| Working tree base commit | `ad3b2c2d1ee724795d4eb6e2d6d1d780683a43d1`. The after-validation and local app run used the manifest edits in this working tree. |
| PR #1 head | `users/samuelmcaravey/initial-openai-mcp-extensions` at `ad3b2c2d1ee724795d4eb6e2d6d1d780683a43d1` |
| CI package repository commit | PR merge commit `dd8cba8b30cbb7f1c57361c7a82381d6e0c0bc59` with parents `528af5e689ad836c72561295910e19af2b5487af` and `ad3b2c2d1ee724795d4eb6e2d6d1d780683a43d1`. |
| CI run and artifact | [Run 47368215907](https://github.com/incursa/openai-mcp-dotnet/actions/runs/47368215907), [`nuget-packages` artifact 15859195502](https://github.com/incursa/openai-mcp-dotnet/actions/runs/47368215907/artifacts/15859195502) |
| Artifact hashes | ZIP SHA-256 `c8bf995c94220f600b7c6ef594902d497102cc28d0988909a74a084d9b33edd8`. See [individual NuGet SHA-256 hashes](#ci-package-restore). |
| Local host and client | ASP.NET Core 10.0.16 on Linux, .NET SDK 11.0.101, curl 8.14.1 |
| Live host and client name/version | NOT VERIFIED |
| Secure MCP Tunnel endpoint | |
| Date and time | 2026-12-09 22:07:42–22:08:45 MST (UTC−07:00, America/Denver) |

## Qualification checklist

| Item | Scope (offline/live) | Method | Result | Evidence link |
| --- | --- | --- | --- | --- |
| Manifest schema — `plugin.json` | Offline | Validate against Agent Plugins 1.0.0 before and after | FAIL → PASS | [Validator output](evidence/live-host-qualification/manifest-validation.txt) |
| Manifest schema — `mcp.json` | Offline | Validate against Agent Plugins 1.0.0 before and after | FAIL → PASS | [Validator output](evidence/live-host-qualification/manifest-validation.txt) |
| Package restore from CI artifacts | Offline | Restore three direct references in a scratch .NET 10 console project and compare with CI ZIP entries | PASS | [Restore and provenance](evidence/live-host-qualification/package-restore.txt) |
| Local `/health` | Offline | GET over loopback | PASS, HTTP 200 and `status: ok` | [HTTP transcript](evidence/live-host-qualification/local-http.txt) |
| Local `/extension-metadata` | Offline | GET over loopback | PASS, HTTP 200 with example extension metadata | [HTTP transcript](evidence/live-host-qualification/local-http.txt) |
| Local initialize | Offline | Send `initialize` and `notifications/initialized` with synthetic read identity | PASS, MCP `2025-11-25` and notification HTTP 202 | [HTTP transcript](evidence/live-host-qualification/local-http.txt) |
| Local `tools/list` | Offline | List tools and inspect annotations | PASS, three tools listed | [HTTP transcript](evidence/live-host-qualification/local-http.txt) |
| Local `resources/list` and `resources/read` | Offline | Send both RPCs, using the metadata UI URI for the read | No MCP resources registered. Both methods returned JSON-RPC `-32601`. | [HTTP transcript](evidence/live-host-qualification/local-http.txt) |
| Local read-only tool calls | Offline | Call `reference_list_projects` and `reference_search_mentions` | PASS, two demo projects and one matching mention | [HTTP transcript](evidence/live-host-qualification/local-http.txt) |
| Local unauthenticated `/mcp` | Offline | Send `initialize` without demo headers | HTTP 401 as expected | [HTTP transcript](evidence/live-host-qualification/local-http.txt) |
| Secure MCP Tunnel connectivity | Live | Confirm tunnel health and authenticated MCP traffic through the tunnel | NOT VERIFIED | |
| Discovery | Live | Inspect the tool and resource catalogs and negotiated capabilities from the host | NOT VERIFIED | |
| Private installation | Live | Install in the authorized workspace, complete OAuth consent, and invoke a read-only tool | NOT VERIFIED | |
| Global entrypoint | Live | Open the app from the global entrypoint and record the rendered view | NOT VERIFIED | |
| Thread entrypoint | Live | Open the app within a thread and record the rendered panel | NOT VERIFIED | |
| Mention search | Live | Search for and select a synthetic project in the host composer | NOT VERIFIED | |
| Model context behavior | Live | Apply two context updates and check whether the second replaces the first for the app instance | NOT VERIFIED | |
| Message initiation behavior | Live | Exercise send and editable draft with synthetic content | NOT VERIFIED | |
| Capability matrix live confirmation | Live | Check each capability on the intended host and record any unsupported surfaces | NOT VERIFIED | |
| Screenshots/logs from host | Live | Attach screenshots and host logs for the same run | NOT VERIFIED | |

## Manifest schema findings

| Manifest | Agent Plugins version | Schema SHA-256 | Source |
| --- | --- | --- | --- |
| `plugin.json` | 1.0.0 | `0a4aad95ce337878ad38802ebf0daa3fde76abe3f65400c86bcbb1ec0b3ab883` | [Published schema](https://agent-plugins.org/schemas/1.0.0/plugin.schema.json), [pinned upstream copy](https://github.com/agentplugins/agent-plugins-spec/blob/d92e6f443b8edcea42c039727a82afdc565779e2/schemas/1.0.0/plugin.schema.json) |
| `mcp.json` | 1.0.0 | `6539175bfcdf43085855183e86da40ea94b166547a72b47ae9a0a390516d3acb` | [Published schema](https://agent-plugins.org/schemas/1.0.0/mcp.schema.json), [pinned upstream copy](https://github.com/agentplugins/agent-plugins-spec/blob/d92e6f443b8edcea42c039727a82afdc565779e2/schemas/1.0.0/mcp.schema.json) |

Both published files matched the supplied files and upstream commit `d92e6f443b8edcea42c039727a82afdc565779e2` (2026-07-19) byte for byte. The validator was `check-jsonschema` 0.40.0, invoked with `uvx --from check-jsonschema check-jsonschema --verbose --schemafile <schema> <manifest>`. [Raw output](evidence/live-host-qualification/manifest-validation.txt)

- **`plugin.json` (exit 1 → 0).** The original manifest lacked `$schema` and had four unrecognized top-level fields. The corrected file uses `$schema` in place of `schemaVersion` and puts the existing display name under `extensions.com.openai.interface.displayName`. The onboarding path still resolves to the same skill and now begins with `./` as OpenAI documents. Sections 5.2 and 6.1 define the closed manifest and fixed discovery locations. The root `mcp.json` and both `skills/onboarding/SKILL.md` and `skills/reference-projects/SKILL.md` exist, so the manifest can omit the `mcpServers` and `skills` arrays. [Agent Plugins specification](https://agent-plugins.org/llms.txt), [OpenAI packaging guide](https://developers.openai.com/plugins/build/plugins#add-openai-specific-metadata)
- **`mcp.json` (exit 1 → 0).** The original manifest lacked `$schema` and the streamable HTTP server schema rejected its `authentication` object. The corrected file declares `$schema` and keeps the named server, transport, and existing loopback URL. Agent Plugins 1.0.0 leaves authorization discovery, user interaction, and credential storage to the client. [Agent Plugins specification](https://agent-plugins.org/llms.txt)

### Open question — OAuth configuration placement

The removed descriptor expressed `oauth2` intent. Confirm how the authorized private installation and Secure MCP Tunnel setup should configure OAuth, including the authorized endpoints and client registration mode. OpenAI documents server-level `extensions.com.openai.auth` for public submissions. The portable schema closes server entries, and a scratch validation of that placement rejected `extensions`. The authorized endpoints and client details are unknown. The local demo-header check exercises the reference app's read policy only. [OpenAI authentication guidance](https://developers.openai.com/plugins/build/plugins#configure-mcp-authentication), [scratch validation output](evidence/live-host-qualification/manifest-validation.txt)

## CI package restore

The scratch console project restored all three version `1.0.0` packages from `<scratch>/lhq-ci/pkgs` using an empty global-packages directory and a second local source for cached third-party dependencies. NuGet's source records and the restored archives' bytes matched the CI packages. [Restore log and archive inventories](evidence/live-host-qualification/package-restore.txt)

| Package ID | Version | SHA-256 | Nuspec repository commit |
| --- | --- | --- | --- |
| `Incursa.OpenAI.Mcp.Extensions` | 1.0.0 | `02944562cc260d20d45ffb73aba594db3c3e6f5180f2ab35beb1fe36bdc5dbb1` | `dd8cba8b30cbb7f1c57361c7a82381d6e0c0bc59` |
| `Incursa.Mcp.Extensions.Events` | 1.0.0 | `701de529954f81d026d6ab515495ddfbddd7cd042444ee5904609c0b995ee6fd` | `dd8cba8b30cbb7f1c57361c7a82381d6e0c0bc59` |
| `Incursa.Mcp.Extensions.Events.AspNetCore` | 1.0.0 | `5c97da86011fcb18e990f6912b0c4d30e3fba2aa3fb30e69cebf82eff0d44441` | `dd8cba8b30cbb7f1c57361c7a82381d6e0c0bc59` |

The artifact contains three library packages. It contains neither plugin manifests nor the reference app, whose project sets `IsPackable=false`. Manifest and app qualification therefore applies to the working tree only.

## Local MCP observations

The reference app ran on loopback with `dotnet run --project samples/Incursa.OpenAI.Mcp.ReferenceApp --no-launch-profile`. curl used Streamable HTTP and the synthetic `demo-user` / `demo` identity with the `reference.read` scope. The initialize result reported `incursa-openai-mcp-reference` version `0.1.0`, protocol `2025-11-25`, and capabilities `{"logging":{},"tools":{}}`. Both resource RPCs returned `-32601` inside HTTP 200 SSE responses, including the read for `ui://incursa-reference/index.html`. The app shut down cleanly. [HTTP transcript](evidence/live-host-qualification/local-http.txt), [app console output](evidence/live-host-qualification/app-console.txt)

| Tool | `readOnlyHint` | `destructiveHint` | Local invocation |
| --- | --- | --- | --- |
| `reference_list_projects` | `true` | Omitted | Returned `project_launch` and `project_refresh` |
| `reference_search_mentions` | `true` | Omitted | Query `launch` returned `project_launch` and its deep link |
| `reference_complete_task` | Omitted | `false` | Unexercised. `tools/list` also reported `idempotentHint: true`. |

## Capability matrix live status

The library status column mirrors the .NET server/shared column of the [capability matrix](capability-matrix.md). References to example metadata below come from the separate `/extension-metadata` response. The MCP `initialize` response carried only `logging` and `tools`, and `tools/list` omitted the example `reference_open_app` tool. [HTTP transcript](evidence/live-host-qualification/local-http.txt)

| Capability | Library status (from matrix) | Local evidence | Live host status |
| --- | --- | --- | --- |
| Global entrypoint | Supported metadata | Example global entrypoint metadata | NOT VERIFIED |
| Thread panel | Supported metadata | Example thread entrypoint metadata | NOT VERIFIED |
| File entrypoint | Supported metadata/contracts | Example file entrypoint metadata for `.json` and `.csv` | NOT VERIFIED |
| Inline/fullscreen display | Supported resource metadata | Example inline and fullscreen modes. MCP resource methods unavailable. | NOT VERIFIED |
| Deep links | Typed registration/context | Mention search returned `incursa-reference://project/project_launch` | NOT VERIFIED |
| Settings | Capability and typed tool contracts | Example capability names read and update tools. Both were absent from `tools/list`. | NOT VERIFIED |
| Onboarding | Manifest contract/example | Onboarding path and packaged skill verified on disk | NOT VERIFIED |
| Composer mentions | Capability/search contracts | Local read-only search returned a matching project. App visibility appears in example metadata. | NOT VERIFIED |
| Extended forms | MRTR and legacy helpers | Example `openai/elicitation` form capability | NOT VERIFIED |
| Model context | Shared DTO/example only | Example `openai/model-context` capability | NOT VERIFIED |
| Message initiation | Shared DTO/example only | Example `openai/message` capability | NOT VERIFIED |
| File resources/write | Metadata and safe URI contracts | MCP resource list and read methods unavailable. File writes unexercised. | NOT VERIFIED |
| WebMCP | Documentation/example only | No local probe | NOT VERIFIED |
| Events webhook | Supported | No webhook subscription or delivery exercised | NOT VERIFIED |
| Events poll/stream | Not advertised | Absent from MCP initialize capabilities | NOT VERIFIED |

## Evidence template for future live runs

Use synthetic data and leave real host URLs, tenant IDs, and credentials out of repository evidence. Record a result and an evidence link per checklist item and capability. Keep items without a live observation at `NOT VERIFIED`. [Private installation and tunnel setup](private-installation.md)

| Run field | Value |
| --- | --- |
| Date/time and time zone | |
| Operator | |
| Repository, branch and full deployed commit SHA | |
| Feature branch commits and compatibility profile | |
| CI run, artifact ID and hashes | |
| Host/client name, version, platform and surface | |
| Tunnel client version | |
| Tunnel endpoint (leave blank in repository) | |
| OAuth setup summary (no private values) | |
| MCP protocol version and negotiated capabilities | |

| Checklist item or capability | Steps and synthetic input | Expected outcome | Observed outcome | Result | Screenshot/log link | Blocker or unsupported surface |
| --- | --- | --- | --- | --- | --- | --- |
| | | | | | | |
