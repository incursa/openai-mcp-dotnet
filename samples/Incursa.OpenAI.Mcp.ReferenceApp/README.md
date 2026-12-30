# Incursa MCP reference application

This sample runs a synthetic MCP server and browser UI on loopback and targets `net10.0`. From the repository root, use the ASP.NET Core 10 runtime and the SDK selected by `global.json` (`11.0.100` with `latestFeature` roll-forward). [SDK configuration](../../global.json)

```bash
dotnet run --project samples/Incursa.OpenAI.Mcp.ReferenceApp \
  -p:UseReleasedMcpPackages=true --no-launch-profile -- --urls http://127.0.0.1:5080
```

`/health` is public on that listener. For `/mcp`, send `X-Demo-User: test-user`, `X-Demo-Tenant: demo`, and `X-Demo-Scopes: reference.read`. Keep this development authentication on loopback. The packaged `plugin` directory contains the portable Agent Plugins manifest, MCP configuration, and skills. [Authenticated host setup](../../docs/private-installation.md)

`UseReleasedMcpPackages=true` selects the NuGet.org releases of `Incursa.OpenAI.Mcp.Extensions`, `Incursa.Mcp.Extensions.Events.AspNetCore`, and `Incursa.Mcp.Extensions.Events`, all pinned to `1.0.0`. The MCP C# SDK packages resolve to `2.5.0`. Omit the property to develop against the source projects as the solution build and integration tests do. [Dependency versions](../../Directory.Packages.props) · [NuGet source](../../NuGet.config)

## Run the checks

From the repository root, run the standalone check with Python 3 and access to NuGet.org. It creates fresh build outputs and a fresh package cache under `artifacts/`, then starts Kestrel on a free loopback port and sends real Streamable HTTP requests. It checks health, both discovery paths, tool and resource catalogs, the entrypoint call and UI read, mention search and read-back, and the direct-argument form fallback. It stops the server and removes the scratch files when done.

```bash
python3 eng/check-reference-app.py
```

The full solution checks also need the .NET 8 runtime. [Contributing guide](../../CONTRIBUTING.md)

```bash
dotnet build Incursa.OpenAI.Mcp.slnx -c Release
dotnet test Incursa.OpenAI.Mcp.slnx -c Release --no-build
```

The clean package-backed build and HTTP check passed on Linux x86-64 with .NET SDK `11.0.101`, ASP.NET Core `10.0.16`, and Python `3.13.5`. The NuGet.org packages record repository commit `9bb146a17bfff0b0f3dff39229a5f140f58f2d43` in their manifests. The clean Release solution build had zero warnings and errors. All 140 solution test runs passed across .NET `8.0.34` and `10.0.16`, including discovery, scripted form continuations, and the local webhook fixtures. [Discovery evidence](../../docs/evidence/discovery.md) · [Elicitation evidence](../../docs/evidence/elicitation.md) · [Webhook evidence](../../docs/evidence/events-webhooks.md)

The reported event outcome was a macOS compile failure for the reference sample, successful library package restore, and a working separate UI showcase. The public PR #3 baseline records manifest schema corrections and a loopback server that listed tools but returned `-32601` for resource RPCs. The original macOS compiler diagnostic and the effects of individual host compatibility changes remain unknown. Current verification covers Linux. [PR #3 offline evidence](../../docs/live-host-qualification.md#pr-3-offline-baseline)

## MCP discovery

The authenticated `/mcp` endpoint uses the SDK's Streamable HTTP transport. The legacy MCP `2025-11-25` client sends `initialize` followed by `notifications/initialized`. The modern MCP `2026-07-28` client sends `server/discover` and request-scoped client metadata. Modern HTTP requests carry `Mcp-Method` and use `Mcp-Name` for named calls and resource reads. Both discovery responses advertise `openai/mentions` in `capabilities.extensions`.

- `reference_open_app` accepts `{}` and returns the caller's synthetic projects. The same tool is registered as both a global and a thread entrypoint. The source build also declares both in `_meta.ui.entrypoints` and sets portable display hints on the resource listing. The released 1.0.0 libraries supply only the original OpenAI entrypoints and display hints. The linked `ui://incursa-reference/index.html` resource supports inline and fullscreen rendering and prefers inline for ordinary tool calls. Its CSP permits `esm.sh` for `@modelcontextprotocol/ext-apps` `2.2.0` and `@openai/mcp-extensions` `0.2.1`. The smoke check reads the HTML over MCP.
- `reference_search_mentions` is an app-visible read-only tool. The sample omits the optional `searchHint` for compatibility with the released packages. It takes `{"query":"store"}` or an empty search string and returns resource links in `structuredContent.items`. Read the exact URI from a returned item using `resources/read`. The sample returns the synthetic project as JSON and applies the same tenant restriction as search.
- A global deep link with app-relative path `/projects?q=store` filters the projects shown by the view. The sample's pinned browser bridge reads `openai/deepLink` on initialization and host-context changes. Mobile continues to use these updates. For subsequent desktop/web links the current contract uses `openai/notifications/navigate`. Desktop/web host-context updates are deprecated and handling both events can cause duplicate navigation.

Qualify installation, entrypoint rendering, display selection, deep-link delivery, and the composer picker on the intended host before claiming compatibility for those surfaces. [Manual host gate](../../docs/live-host-qualification.md#manual-release-gate-for-a-target-host) · [Local MCP response transcript and command](../../docs/evidence/discovery.md)

## Extended forms

Call `reference_collect_details` with `{}` to request a synthetic label and copy count. A valid submission returns `accepted` with both values. The tool returns `declined` or `cancelled` for those actions. Invalid submissions get one more prompt, then return `invalid` if the values still fail validation.

MCP `2026-07-28` uses multi-round-trip requests (MRTR) over the default stateless `/mcp` endpoint. The client declares both `elicitation.form` and `extensions["openai/elicitation"].form` in request metadata. The server returns `input_required` with a keyed `elicitation/create` request. After an answer, the client repeats the tool call with the matching `inputResponses` and `requestState`. Keep the core schema empty and put the extended schema in `_meta["openai/elicitation"].requestedSchema`. The pinned contract treats missing or unsupported extended schemas as unsupported forms. It requires MRTR for OpenAI-registered servers and allows legacy forms on direct MCP connections. [Local elicitation transcript](../../docs/evidence/elicitation.md) · [Pinned form contract](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#openai-form-elicitation)

To try MCP `2025-11-25` legacy forms with a client that declares extended form support and handles `openai/elicitation/create`, enable sessions for legacy clients.

```bash
Mcp__EnableLegacyElicitation=true dotnet run --project samples/Incursa.OpenAI.Mcp.ReferenceApp \
  -p:UseReleasedMcpPackages=true --no-launch-profile -- --urls http://127.0.0.1:5080
```

Stateful legacy HTTP requires session affinity. The client answers the request while the original tool call is open. A client without the required capabilities, or a legacy client on the default stateless endpoint, gets `arguments_required`. Call the same tool with `{"label":"ALPHA","copies":2}` to supply values directly.

The sample form uses a label and a count. A native resource selector uses `x-openai-input` with `type: "resource"` and returns URI values. Desktop can return local file and folder URIs without uploading files. Hosted web app forms support explicit resource choices only. Web conversation forms exclude folder selection. The local tests use scripted answers. Native rendering, resource picking, and continuation in the event host or in ChatGPT remain unverified for this sample. [Pinned resource selection contract](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#resource-selection)

## Event webhooks

The MCP catalog includes the synthetic `reference.signal` event. Use `reference.read reference.events` with `events/subscribe` and provide a public HTTPS callback that verifies Standard Webhooks signatures and echoes the signed verification challenge. With the same demo tenant and user, call `POST /api/events/demo` with `reference.write` to publish a synthetic occurrence to that principal's active subscriptions. Live host interoperability is unverified. [Local webhook evidence](../../docs/evidence/events-webhooks.md)

Task completion is idempotent through both HTTP and MCP. Only the first transition to completed increments the version. Repeated requests still require write scope and the owning tenant.

Demo headers authenticate only known IPv4 or IPv6 loopback peers. The handler ignores forwarded headers. Keep the listener local and never forward external requests through a local proxy, which would appear as a loopback peer. Replace demo authentication before proxy hosting. In-memory tests set the connection address explicitly. Anonymous health checks remain available.

Copy the complete plugin directory from build or publish output. Both dependency modes preserve the manifest, MCP configuration and the onboarding and reference-projects skills at their declared relative paths.

The pull request and main CI smoke check requires all three exact central package pins in the released dependency manifest, rejects additional project references and exercises both MCP revisions on loopback. In separate output directories it compares the complete plugin tree from both build and publish against the source files in both dependency modes. It requires public NuGet access and no publishing credentials.

If a local build with the same version is already cached, NuGet may reuse it even when the configured source is public. For released-package qualification use the isolated smoke check above. For an interactive run, set NUGET_PACKAGES to a fresh directory under artifacts in the current shell before running the released command. Keep the shared cache intact.
