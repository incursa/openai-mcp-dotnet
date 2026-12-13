# Incursa.OpenAI.Mcp.Extensions

Server-side and shared .NET contracts for OpenAI MCP Extensions, implemented additively over the official Model Context Protocol C# SDK.

The package provides MCP server registration and typed contracts for entrypoints, display modes, mentions, deep links, settings, elicitation, files, messages, and model context.

## Start with a deep link

Install the package in a .NET 8 or .NET 10 project.

```sh
dotnet add package Incursa.OpenAI.Mcp.Extensions
```

Use your plugin ID and the name of a registered global tool. The helper encodes the app-relative path and query string.

```csharp
using Incursa.OpenAI.Mcp.Extensions;

var link = OpenAiDeepLinks.CreateDesktopUri(
    "project-browser", null, "projects.open", "/projects?id=7");
```

## MCP server registration

Use these methods on the SDK's `IMcpServerBuilder` before starting the server.

- `WithOpenAiEntrypoints(tool, resource, entrypoints)` registers a callable `McpServerTool` and its fixed `ui://` resource with MIME type `text/html;profile=mcp-app`. The SDK includes both in the MCP catalog, with the resource URI and entrypoints in `tools/list` metadata. Use `WithOpenAiDisplayModes` on the `ResourceContents` returned by the resource reader. Global and thread tools must accept `{}`.
- `WithOpenAiMentionSearch(name, description, search)` registers an app-visible, read-only search tool and advertises its name under `openai/mentions`. The search callback accepts a required string `query`, which may be empty, and returns `OpenAiMentionSearchResult`. The tool returns resource links in `structuredContent.items` with an empty `content` array. The callback owns filtering and authorization for its resources.
- `WithOpenAiCapabilities(capabilities)` adds implemented capabilities to the SDK's existing `capabilities.extensions`. SDK 2.4.1 exposes them through `initialize` on `2025-11-25` and `server/discover` on `2026-07-28`. Register each capability's implementation before advertising it.

Use `OpenAiDeepLinks` to construct desktop and mobile links targeting a registered global tool. The host delivers `OpenAiDeepLinkState` in MCP Apps host context. The official JavaScript bridges handle browser-host communication.

## Extended form execution

Call `OpenAiElicitationExecution.RequestFormAsync` from an SDK tool with its current `RequestContext<CallToolRequestParams>`, a prompt key, a message, and the extended schema. The adapter returns an SDK `ElicitResult` for a submitted, declined, or cancelled form, and returns `null` when the form is unavailable. Provide a tool-specific fallback in that case, such as direct arguments. Inspect `Action` and validate accepted `Content` on the server before using it.

- On MCP `2026-07-28` and later, the request must declare both `elicitation.form` and `extensions["openai/elicitation"].form`. The adapter raises the SDK's `InputRequiredException` for the first call and reads the keyed `InputResponses` on continuation. Let the exception reach the SDK. Use a distinct prompt key for each validation retry. Validate any echoed `RequestState` as application input.
- On older MCP revisions, set `allowLegacyServerRequests` when the connected transport can issue server-to-client requests. A client that declares `extensions["openai/elicitation"].form` during `initialize` receives `openai/elicitation/create` on that session. Legacy form calls over stateless Streamable HTTP use the fallback.
- The extended form capability is a client declaration in the pinned contract. The execution adapter requires no server capability registration.

The reference app uses `HttpServerSessionMode.StatefulForInitializeClients` when legacy support is enabled. Modern requests remain stateless in this mode. [Reference form tool](https://github.com/incursa/openai-mcp-dotnet/blob/main/samples/Incursa.OpenAI.Mcp.ReferenceApp/ReferenceFormTool.cs) · [SDK surface and local evidence](https://github.com/incursa/openai-mcp-dotnet/blob/main/docs/evidence/elicitation.md)

Browser-host operations remain in the official `@modelcontextprotocol/ext-apps` and `@openai/mcp-extensions` JavaScript packages. Configure and advertise only the capabilities your server actually implements.

Live ChatGPT behavior is unverified. [Reference registration](https://github.com/incursa/openai-mcp-dotnet/blob/main/samples/Incursa.OpenAI.Mcp.ReferenceApp/ReferenceMcpRegistration.cs) · [Local discovery evidence](https://github.com/incursa/openai-mcp-dotnet/blob/main/docs/evidence/discovery.md)

## Numeric settings

`OpenAiSettingsSchema.CreateObject` validates each supplied `minimum`, `maximum` and `multipleOf` on number and integer properties. Omit unused constraints. Explicit nulls, quoted numbers, nonnumeric values and non-finite numbers are invalid. Steps must be positive. Either bound can stand alone and equal bounds are valid.

Parsed and programmatically created numbers keep their JSON representation. Bounds are ordered by their decimal digits and exponent, so large values and closely spaced values cannot silently collapse to the same bound. Use finite numbers with a signed 32-bit exponent.

## Resource writes and compatibility

Resource writes round-trip through `OpenAiMcpJson.Default`. Specify a URI and exactly one of text or base64 blob. Saved and conflict results require a nonblank etag alone. A too-large result requires only a positive integer maxBytes.

`GetInitializePlacement` recommends extensions for `2025-11-25` and `2026-07-28`. Pass `OpenAiCapabilityPlacement.Experimental` to `ToCapabilities` only for an explicit compatibility override. This does not alter SDK registration or enable modern discovery on legacy connections.
