# Incursa.OpenAI.Mcp.Extensions

Server-side and shared .NET contracts for OpenAI MCP Extensions, implemented additively over the official Model Context Protocol C# SDK.

The package provides MCP server registration and typed contracts for entrypoints, display modes, mentions, deep links, settings, elicitation, files, messages, and model context.

## MCP server registration

Use these methods on the SDK's `IMcpServerBuilder` before starting the server.

- `WithOpenAiEntrypoints(tool, resource, entrypoints)` registers a callable `McpServerTool` and its fixed `ui://` resource with MIME type `text/html;profile=mcp-app`. The SDK includes both in the MCP catalog, with the resource URI and entrypoints in `tools/list` metadata. Use `WithOpenAiDisplayModes` on the `ResourceContents` returned by the resource reader. Global and thread tools must accept `{}`.
- `WithOpenAiMentionSearch(name, description, search)` registers an app-visible, read-only search tool and advertises its name under `openai/mentions`. The search callback accepts a required string `query`, which may be empty, and returns `OpenAiMentionSearchResult`. The tool returns resource links in `structuredContent.items` with an empty `content` array. The callback owns filtering and authorization for its resources.
- `WithOpenAiCapabilities(capabilities)` adds implemented capabilities to the SDK's existing `capabilities.extensions`. SDK 2.4.1 exposes them through `initialize` on `2025-11-25` and `server/discover` on `2026-07-28`. Register each capability's implementation before advertising it.

Use `OpenAiDeepLinks` to construct desktop and mobile links targeting a registered global tool. The host delivers `OpenAiDeepLinkState` in MCP Apps host context. The official JavaScript bridges handle browser-host communication.

Browser-host operations remain in the official `@modelcontextprotocol/ext-apps` and `@openai/mcp-extensions` JavaScript packages. Configure and advertise only the capabilities your server actually implements.

Live ChatGPT behavior is unverified. [Reference registration](../../samples/Incursa.OpenAI.Mcp.ReferenceApp/ReferenceMcpRegistration.cs) · [Local discovery evidence](../../docs/evidence/discovery.md)
