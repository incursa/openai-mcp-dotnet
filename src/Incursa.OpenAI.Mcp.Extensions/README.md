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
- `WithOpenAiMentionSearch(name, description, search)` registers an app-visible, read-only search tool and advertises its name under `openai/mentions`. Supply a fourth argument such as `searchHint: "projects"` to describe the results in the composer. Omit the hint to send just the search tool name. The search callback accepts a required string `query`, which may be empty, and returns `OpenAiMentionSearchResult`. The tool returns only MCP `resource_link` blocks in `structuredContent.items` with an empty `content` array. The callback owns filtering and authorization for its resources.
- `WithOpenAiCapabilities(capabilities)` adds implemented capabilities to the SDK's existing `capabilities.extensions`. The SDK exposes them through `initialize` on `2025-11-25` and `server/discover` on `2026-07-28`. Register each capability's implementation before advertising it.

### Portable MCP Apps metadata

Use the SDK protocol objects to opt into `_meta.ui` before registering the tool and its fixed UI resource. These helpers leave `openai/ui` untouched.

```csharp
tool.ProtocolTool.WithMcpAppEntrypoints(
    "ui://projects/index.html", McpAppEntrypoint.Global, McpAppEntrypoint.Thread);
resource.ProtocolResource!.WithMcpAppDisplayModes(
    [McpAppDisplayMode.Inline, McpAppDisplayMode.Fullscreen], McpAppDisplayMode.Inline);
```

Both entrypoints must accept `{}` and return a renderable result. The helper checks top-level `required` and `minProperties`. The server owns the remaining schema and handler constraints. File and website entrypoints belong to the OpenAI contract.

Use `WithMcpAppDisplayModes` on a listing (`Resource`) or a read result (`ResourceContents`). Content metadata takes precedence. Supported values are `Inline`, `Fullscreen` and `Pip`. If both fields are present the preferred mode must be in the available list. Keep sending matching modes at view initialization for older hosts.

### OpenAI entrypoints and labels

The .NET builder accepts one to four entrypoints per tool and at most one of each type. The upstream wire array has no such multiplicity limit. Combine multiple website patterns in a single `OpenAiDeepLinkEntryPoint`.

Use the MCP tool title and icons for the app label. The host falls back to the server icon or hosted app logo. Desktop file tabs default to the filename. A document title or favicon can override the tab label on desktop and web. Display modes are `inline` and `fullscreen`. Set `preferredDisplayMode` on resource content. Quick actions, `preferredModelDisplayMode` and `pip` are outside the supported contract.

Use `WithOpenAiPermissions(localNetwork: true)` or `WithOpenAiPermissions(loopbackNetwork: true)` on UI resource content to request desktop network access under `openai/ui`. Both default off. Configure standard permissions and matching CSP domains separately under `ui`.

### Two kinds of deep link

- For a **global entrypoint**, use `CreateDesktopUri`, `CreateMobileUri` or `CreateWebUri`. The app-relative path starts with a single slash and may include a query. Fragments are invalid. `OpenAiDeepLinkState` represents the initial `openai/deepLink` value and subsequent `openai/notifications/navigate` parameters on desktop and web. Host-context updates continue on mobile and are deprecated on desktop and web.
- For a **website URL**, register `new OpenAiDeepLinkEntryPoint("https://docs.example.com/doc/*")` with a tool accepting a required string argument named `url`. `OpenAiDeepLinkInput` preserves the full HTTP(S) URL including query and fragment. It also represents `openai/notifications/deepLink` parameters. Patterns require a fully qualified hostname and may start the hostname with `*.`. The builder validates only the HTTP(S) scheme and authority. It preserves the path, query and fragment without checking their URLPattern syntax. The host handles full pattern parsing, matching and tab reuse.

To authorize a viewer, serve an `OpenAiDeepLinkAssociation` serialized with `OpenAiMcpJson.Default` at `OpenAiDeepLinkAssociation.Path` over HTTPS on the pattern host, dropping the leading `*.`. Each target has one `appId` or `mcpUrl`. An origin alone covers all endpoints. A case-sensitive path ending in a slash matches a prefix, and other paths match exactly. Publishing and verification are separate from tool registration.

### Shared app contracts

Use `OpenAiModelContextParams` and `OpenAiMessageParams.Create` with SDK text, image, embedded resource or resource-link blocks. Apply `WithOpenAiPresentation` to text, images or embedded resources for optional `openai/title` and `openai/description`. Use native title and description fields on resource links. `WithOpenAiGroup` groups context blocks. Use `WithOpenAiThumbnail` to attach an SDK `Icon` to a text block. Deserialize response `_meta` as `OpenAiModelContextMetadata` to read `ModelContext.UpdateId`. The host key is `openai/modelContext`. `OpenAiModelContextHostState` carries the update ID and optional content, with null indicating a cleared state. `OpenAiOccludingRect` describes a host-provided rectangle in CSS pixels.

Message and model-context support are MCP App host declarations. Keep them out of server discovery. The official JavaScript bridges perform browser operations and handle annotations.

## Extended form schemas

Build a JSON object schema with `properties`. Both `CreateModernRequest` and `CreateLegacyRequest` check the completed schema, including hand-authored JSON.

- `schema.WithGroups(["name", "email"], ["delivery"])` emits ordered `x-openai-groups` steps. List each field at most once. Remaining fields share a final step.
- `schema.WithAcceptOptionsProperty("mode")` sets `x-openai-accept-options-property`. Use a string field with a nonempty `enum` or titled `oneOf` and distinct values. Exclude it from groups. Required actions replace Accept and optional actions supplement it. A submitted empty string is a choice when declared. An omitted optional action stays absent.
- `field.WithResourceInput(options, userOptions, selection)` uses MCP resources and URI strings. Use a string for one selection or an array for several. Only arrays take a selection mode. Explicit defaults must reference supplied options. Implicit selection forbids defaults and allows user-added files by default. Desktop may return local file or directory URIs without uploading content. Supplied options may repeat a URI. Both defaults and submitted selections must satisfy the item schema, array bounds and any declared uniqueness constraint. Treat every returned URI as untrusted input.
- `WithOptions` writes `oneOf` for strings and `items.anyOf` for arrays. Replace `x-openai-input.type: "file"` with `"resource"` and option `x-openai-preview` with `x-openai-thumbnail`. The old forms are rejected. `OpenAiFormOption` accepts a description and an HTTPS or base64 image data URI thumbnail. Use `resource.WithOpenAiPreview(new OpenAiPreviewTarget("reports.open", arguments))` for a same-server tool, or pass an SDK `ResourceLinkBlock` to the target constructor. Resource options retain separate `_meta["openai/preview"]` and `_meta["openai/thumbnail"]` fields.

## Extended form execution

Call `OpenAiElicitationExecution.RequestFormAsync` from an SDK tool with its current `RequestContext<CallToolRequestParams>`, a prompt key, a message, and the extended schema. The adapter returns an SDK `ElicitResult` for a submitted, declined, or cancelled form, and returns `null` when the form is unavailable. Provide a tool-specific fallback in that case, such as direct arguments.

The adapter requires an explicit `accept`, `cancel` or `decline` action. For `accept`, it requires a content object and calls `OpenAiElicitation.ValidateSelections`. Invalid responses raise `McpProtocolException` with `InvalidParams` on either transport.

Protocol checks cover declared and required fields, JSON types, string choices, numeric and length bounds, patterns, string formats, array items, submit actions and resource membership. Request builders check defaults against these constraints. Validation leaves answers unchanged and never inserts defaults. Patterns use .NET regular expressions with a 250 ms match timeout. Use syntax supported by both .NET and the host.

Applications still check business rules, authorize access to selected resources and validate continuation state. Apply equivalent checks to direct tool arguments when using a fallback.

- On MCP `2026-07-28` and later, the request must declare both `elicitation.form` and `extensions["openai/elicitation"].form`. The adapter raises the SDK's `InputRequiredException` for the first call and reads the keyed `InputResponses` on continuation. Let the exception reach the SDK. Use a distinct prompt key for each validation retry. Validate any echoed `RequestState` as application input.
- On older MCP revisions, set `allowLegacyServerRequests` when the connected transport can issue server-to-client requests. A client that declares `extensions["openai/elicitation"].form` during `initialize` receives `openai/elicitation/create` on that session. Legacy form calls over stateless Streamable HTTP use the fallback.
- The extended form capability is a client declaration in the pinned contract. The execution adapter requires no server capability registration.

The reference app uses `HttpServerSessionMode.StatefulForInitializeClients` when legacy support is enabled. Modern requests remain stateless in this mode. [Reference form tool](https://github.com/incursa/openai-mcp-dotnet/blob/main/samples/Incursa.OpenAI.Mcp.ReferenceApp/ReferenceFormTool.cs) · [SDK surface and local evidence](https://github.com/incursa/openai-mcp-dotnet/blob/main/docs/evidence/elicitation.md)

Browser-host operations remain in the official `@modelcontextprotocol/ext-apps` and `@openai/mcp-extensions` JavaScript packages. Configure and advertise only the capabilities your server actually implements.

Live ChatGPT behavior is unverified. [Reference registration](https://github.com/incursa/openai-mcp-dotnet/blob/main/samples/Incursa.OpenAI.Mcp.ReferenceApp/ReferenceMcpRegistration.cs) · [Local discovery evidence](https://github.com/incursa/openai-mcp-dotnet/blob/main/docs/evidence/discovery.md)

## Structured settings

Register two distinct tools with the official MCP SDK. `AddSettings` advertises their names only. The application defines both tools and their schemas, checks authorization and persists changes. The read tool must accept `{}`, be read-only and declare an output schema. Return effective values for every property. `OpenAiSettingsReadResult.Validate` checks the schema, all effective values and unique property references across groups. Deserialize layouts with `OpenAiMcpJson.Default` to accept `kind` in any position. Groups contain property or tool items only. An `OpenAiSettingsToolItem` names a same-server tool accepting `{}`. Set the action title on that tool. The layout item accepts an optional description and rejects the former title field.

Use `OpenAiSettingsSchema.CreateObject` for native boolean, string, number and integer settings. String enums require distinct choices. Omit `$ref`, `oneOf`, `anyOf`, `allOf` and `default`. Return the effective server defaults in `values`.

Call `OpenAiSettingsUpdateArguments.Validate(schema)` before applying a partial update. It checks the supplied names and values against the read schema. Omitted settings stay unchanged. The parameterless overload checks only a nonempty set of scalar values. After persistence, call `OpenAiSettingsUpdateResult.Validate(schema)` with all effective values, including unchanged settings.

### Numeric settings

`OpenAiSettingsSchema.CreateObject` validates each supplied `minimum`, `maximum` and `multipleOf` on number and integer properties. Omit unused constraints. Explicit nulls, quoted numbers, nonnumeric values and non-finite numbers are invalid. Steps must be positive. Either bound can stand alone and equal bounds are valid.

Parsed and programmatically created numbers keep their JSON representation. Bounds are ordered by their decimal digits and exponent, so large values and closely spaced values cannot silently collapse to the same bound. Use finite numbers with a signed 32-bit exponent.

## Resource writes and compatibility

A file entrypoint receives `OpenAiFileInput` with an opaque resource URI. Use `OpenAiFileContext` for host-supplied tool path metadata. `OpenAiFileOpenParams` requires an absolute path. Only request writes for the opened URI when its read metadata has `writable: true`.

Resource writes round-trip through `OpenAiMcpJson.Default`. Specify a URI and exactly one of text or base64 blob. Saved and conflict results require a nonblank etag alone. A too-large result requires only a positive integer maxBytes.

`GetInitializePlacement` recommends extensions for `2025-11-25` and `2026-07-28`. Pass `OpenAiCapabilityPlacement.Experimental` to `ToCapabilities` only for an explicit compatibility override. This does not alter SDK registration or enable modern discovery on legacy connections.
