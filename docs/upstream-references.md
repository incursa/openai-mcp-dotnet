# Upstream references

These revisions define the implementation and conformance baseline. Release history and point-in-time verification belong here rather than in package usage guidance.

| Upstream | Reference | Purpose |
| --- | --- | --- |
| Model Context Protocol C# SDK | `197755ca397060faa5deb99af7997465c07dd487` | Reviewed source. Runtime pins by framework below |
| MCP Apps | `28501ce9f6db6f3adf170915ebdbb2dac6915da3` | Draft wire contract and official JavaScript bridge |
| OpenAI MCP Extensions | `node-v0.3.0` / `python-v0.3.0`, `8ffe0f651cf6118f666f6c3e76904b1d98a86ae9` | OpenAI wire contracts and reference fixtures |
| MCP Events | `537c03d0815f422ce2b347651185164d53abbd32` | SEP-3415 Beta normative Events contract |
| Standard Webhooks | `20230288158cf2161550b5943c10311bff6cd06d` | Webhook signing contract |
| apps-sdk-ui | `v0.2.2`, `5a30ccba75283dd826ee99dfc506d87fde420a9f` | Optional browser UI components |
| OpenAI Apps SDK examples | `18cc38e78a968712c357bacdc3c79fead5bfc6b4` | Reference application patterns |

The historical MCP Events design sketch is rationale only. SEP-3415 Beta is normative. OpenAI's documented ChatGPT profile remains a distinct webhook-only compatibility profile.

## 2026-12-31 synchronization

### C# SDK

The [default-branch comparison](https://github.com/modelcontextprotocol/csharp-sdk/compare/5888357c9bcca0e23ecaea591cd11ac7be4a1bbe...197755ca397060faa5deb99af7997465c07dd487) contains one [binary content fix](https://github.com/modelcontextprotocol/csharp-sdk/commit/197755ca397060faa5deb99af7997465c07dd487).

- **Reference implementation and wire behavior.** The SDK preserves base64 text when reading and writing `ImageContentBlock`, `AudioContentBlock` and `BlobResourceContents` as concrete types. This prevents double encoding on write and premature decoding on read. Messages and model context already use the SDK's `ContentBlock` and `ResourceContents` converters for images and embedded blobs. Both reject audio. Resource writes encode raw bytes once into a string.
- **Packaging.** The fix is unreleased. .NET 10 stays on [v2.5.0](https://github.com/modelcontextprotocol/csharp-sdk/releases/tag/v2.5.0) and .NET 8 stays on v2.4.1.

## 2026-12-30 synchronization

### C# SDK

The [default-branch comparison](https://github.com/modelcontextprotocol/csharp-sdk/compare/668a3f817e379f3b74353328ea75b9ac476c56eb...5888357c9bcca0e23ecaea591cd11ac7be4a1bbe) and [release comparison](https://github.com/modelcontextprotocol/csharp-sdk/compare/668a3f817e379f3b74353328ea75b9ac476c56eb...4e4544d127659e0966aeaa404c12932cc0e1572f) follow separate branches. NuGet dependencies use released builds.

- **Packaging.** .NET 10 uses [v2.5.0](https://github.com/modelcontextprotocol/csharp-sdk/releases/tag/v2.5.0) at `4e4544d127659e0966aeaa404c12932cc0e1572f`. It adds .NET 11, drops dedicated .NET 8/9 assets and raises the minimums for Microsoft.Extensions.AI.Abstractions to 11.1.0 and other Microsoft.Extensions and System dependencies to 11.0.1.
- **Compatibility.** .NET 8 keeps [v2.4.1](https://github.com/modelcontextprotocol/csharp-sdk/tree/668a3f817e379f3b74353328ea75b9ac476c56eb) at `668a3f817e379f3b74353328ea75b9ac476c56eb`. The base 2.5.0 package offers a .NET Standard fallback. The ASP.NET Core transport has none, and [transport 2.4.1](https://api.nuget.org/v3-flatcontainer/modelcontextprotocol.aspnetcore/2.4.1/modelcontextprotocol.aspnetcore.nuspec) requires exactly ModelContextProtocol 2.4.1. Both dependent libraries retain that minimum on .NET 8 so applications can share the same server. Upstream no longer services 2.4.x. Dropping this target requires a separate support decision.
- **Reference implementation and wire behavior.** The SDK handles unreadable peer JSON, initialization headers, session pruning, authentication parsing, function-result serialization and supplementary characters in reserved URI expansion. The [prefix truncation fix](https://github.com/modelcontextprotocol/csharp-sdk/commit/5888357c9bcca0e23ecaea591cd11ac7be4a1bbe) is in the reviewed source only. No local SDK patch or new protocol revision is required. Client result marshaling is host-only. Sample, CI and documentation changes include Streamable HTTP testing guidance.

### MCP Apps

The [range from v2.0.4](https://github.com/modelcontextprotocol/ext-apps/compare/7af9a75da720b8a81be0f9aff47b25f75e9530ad...28501ce9f6db6f3adf170915ebdbb2dac6915da3) includes [v2.1.0](https://github.com/modelcontextprotocol/ext-apps/releases/tag/v2.1.0) and [v2.2.0](https://github.com/modelcontextprotocol/ext-apps/releases/tag/v2.2.0) at `7ddbd2d16feb3ed9150b58e02dbc19bb36f069b0`. The sample imports 2.2.0.

- **Server wire contract.** Opt-in `_meta.ui.entrypoints` declares global and thread tools callable with `{}`. A resource listing or content item can declare `availableDisplayModes` and `preferredDisplayMode` under `_meta.ui`. Portable modes include `pip`. The OpenAI keys and supported types remain independent.
- **Host-only.** View state persistence, WebMCP interoperability, sandbox architecture and display selection belong to the JavaScript libraries and host. The sample disables the optional WebMCP bridge and retains the deprecated initialization modes for older hosts.
- **Reference implementation, packaging and documentation.** Bridge helpers, examples, bundling, dependencies and publishing changed. [Changes after v2.2.0](https://github.com/modelcontextprotocol/ext-apps/compare/7ddbd2d16feb3ed9150b58e02dbc19bb36f069b0...28501ce9f6db6f3adf170915ebdbb2dac6915da3) affect example dependencies, article links and video playback.

### MCP Events

The [unreleased Beta range](https://github.com/modelcontextprotocol/ext-events/compare/c77b84395eff0ae32f53b0516c2214fe276ed050...537c03d0815f422ce2b347651185164d53abbd32) adds optional `title` to `events/list` descriptors. Clients fall back to `name`. Titles do not change subscription identity. The fixed webhook catalog omits unset titles and keeps list-change notifications, poll and push disabled. The [TypeScript declarations](https://github.com/modelcontextprotocol/ext-events/blob/537c03d0815f422ce2b347651185164d53abbd32/schema/beta/schema.ts) and [JSON Schema](https://github.com/modelcontextprotocol/ext-events/blob/537c03d0815f422ce2b347651185164d53abbd32/schema/beta/schema.json) provide reference checks for the wire contract. Other changes cover schema generation, example checks, CI and documentation links.

## OpenAI MCP Extensions 0.3.0

The [comparison from 0.2.1](https://github.com/openai/mcp-extensions/compare/node-v0.2.1...8ffe0f651cf6118f666f6c3e76904b1d98a86ae9) includes 0.2.2 (2026-12-10) and 0.3.0 (2026-12-15). The release tags point to [Node 32e2453](https://github.com/openai/mcp-extensions/tree/32e2453065f74037db26a414005f0a86defe81c9) and [Python 3d86fe5](https://github.com/openai/mcp-extensions/tree/3d86fe54ae1ec8a8917b3b71a2d8d4ea549134d4). The table pins the subsequent changelog date correction and the same wire contracts.

- **Wire changes** include HTTP(S) entrypoints and site associations, navigation notifications, sandbox permissions, mention hints, attachment presentation, grouped forms, submit actions and URI resource selection.
- **Reference implementations** inform validation for patterns, settings layout references, resource-link results, form choices and thumbnails. Existing .NET APIs already use settings groups, tool-owned action titles, resource links, inline/fullscreen modes and separate legacy requests. Registration keeps the sample's read-only, app-visible search policy.
- **Host and packaging changes** cover viewer approvals, labels, annotations, mobile availability, tab routing, browser logging, sample assets and release tooling. The .NET package shares wire data where defined. Browser behavior stays in the official bridges. Onboarding remains a plugin manifest example independent of this specification.

## Discovery conformance

- The discovery and catalog tests follow the server capability, entrypoint, display mode, and mention-search sections of the [pinned OpenAI extension specification](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md).
- The portable entrypoints, display modes, UI resource URI, MIME type, CSP metadata and host context follow the [pinned MCP Apps specification](https://github.com/modelcontextprotocol/ext-apps/blob/28501ce9f6db6f3adf170915ebdbb2dac6915da3/specification/draft/apps.mdx).
- The `deep-link-initialize.json` and `deep-link-navigate.json` fixtures reproduce the initial context and desktop/web notification from the [pinned deep-link section](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#deep-links).
- The [HTTP(S) entrypoint](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#deep-link-entrypoint) uses full URLs, including fragments. The separate host-context update fixture retains the mobile and deprecated desktop/web shape. [Fixture provenance](../NOTICE.md#openai-mcp-extensions-test-fixtures)
- The integration test uses the official client and server transports from the [pinned C# SDK](https://github.com/modelcontextprotocol/csharp-sdk/tree/4e4544d127659e0966aeaa404c12932cc0e1572f). [Local discovery evidence](evidence/discovery.md)

## Extended form conformance

- The capability declarations, MRTR schema placement, and legacy request method follow the [pinned extended form specification](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#openai-form-elicitation).
- The MRTR and legacy execution tests use the pinned SDK's public APIs and Streamable HTTP transport. [Local elicitation evidence](evidence/elicitation.md)

## Event webhook conformance

- Discovery, subscription and webhook delivery follow the [pinned SEP-3415 Beta webhook contract](https://github.com/modelcontextprotocol/ext-events/blob/537c03d0815f422ce2b347651185164d53abbd32/specification/beta/events/events.mdx).
- Webhook verification uses the [pinned Standard Webhooks signing contract](https://github.com/standard-webhooks/standard-webhooks/blob/20230288158cf2161550b5943c10311bff6cd06d/spec/standard-webhooks.md). [Local webhook evidence](evidence/events-webhooks.md)
