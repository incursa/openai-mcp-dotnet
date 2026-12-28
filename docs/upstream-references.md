# Upstream references

These revisions define the implementation and conformance baseline. Release history and point-in-time verification belong here rather than in package usage guidance.

| Upstream | Reference | Purpose |
| --- | --- | --- |
| Model Context Protocol C# SDK | `v2.4.1`, `668a3f817e379f3b74353328ea75b9ac476c56eb` | Runtime, ASP.NET Core hosting, Apps, Skills, and Tasks packages |
| MCP Apps | `v2.0.4`, `7af9a75da720b8a81be0f9aff47b25f75e9530ad` | Browser bridge and portable app behavior |
| OpenAI MCP Extensions | `node-v0.3.0` / `python-v0.3.0`, `8ffe0f651cf6118f666f6c3e76904b1d98a86ae9` | OpenAI wire contracts and reference fixtures |
| MCP Events | `c77b84395eff0ae32f53b0516c2214fe276ed050` | SEP-3415 Beta normative Events contract |
| Standard Webhooks | `20230288158cf2161550b5943c10311bff6cd06d` | Webhook signing contract |
| apps-sdk-ui | `v0.2.2`, `5a30ccba75283dd826ee99dfc506d87fde420a9f` | Optional browser UI components |
| OpenAI Apps SDK examples | `18cc38e78a968712c357bacdc3c79fead5bfc6b4` | Reference application patterns |

The historical MCP Events design sketch is rationale only. SEP-3415 Beta is normative. OpenAI's documented ChatGPT profile remains a distinct webhook-only compatibility profile.

## OpenAI MCP Extensions 0.3.0

The [comparison from 0.2.1](https://github.com/openai/mcp-extensions/compare/node-v0.2.1...8ffe0f651cf6118f666f6c3e76904b1d98a86ae9) includes 0.2.2 (2026-12-10) and 0.3.0 (2026-12-15). The release tags point to [Node 32e2453](https://github.com/openai/mcp-extensions/tree/32e2453065f74037db26a414005f0a86defe81c9) and [Python 3d86fe5](https://github.com/openai/mcp-extensions/tree/3d86fe54ae1ec8a8917b3b71a2d8d4ea549134d4). The table pins the subsequent changelog date correction and the same wire contracts.

- **Wire changes** include HTTP(S) entrypoints and site associations, navigation notifications, sandbox permissions, mention hints, attachment presentation, grouped forms, submit actions and URI resource selection.
- **Reference implementations** inform validation for patterns, settings layout references, resource-link results, form choices and thumbnails. Existing .NET APIs already use settings groups, tool-owned action titles, resource links, inline/fullscreen modes and separate legacy requests. Registration keeps the sample's read-only, app-visible search policy.
- **Host and packaging changes** cover viewer approvals, labels, annotations, mobile availability, tab routing, browser logging, sample assets and release tooling. The .NET package shares wire data where defined. Browser behavior stays in the official bridges. Onboarding remains a plugin manifest example independent of this specification.

## Discovery conformance

- The discovery and catalog tests follow the server capability, entrypoint, display mode, and mention-search sections of the [pinned OpenAI extension specification](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md).
- The UI resource URI, MIME type, CSP metadata, and host context follow the [pinned MCP Apps specification](https://github.com/modelcontextprotocol/ext-apps/blob/7af9a75da720b8a81be0f9aff47b25f75e9530ad/specification/draft/apps.mdx).
- The `deep-link-initialize.json` and `deep-link-navigate.json` fixtures reproduce the initial context and desktop/web notification from the [pinned deep-link section](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#deep-links).
- The [HTTP(S) entrypoint](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#deep-link-entrypoint) uses full URLs, including fragments. The separate host-context update fixture retains the mobile and deprecated desktop/web shape. [Fixture provenance](../NOTICE.md#openai-mcp-extensions-test-fixtures)
- The integration test uses the official client and server transports from the [pinned C# SDK](https://github.com/modelcontextprotocol/csharp-sdk/tree/668a3f817e379f3b74353328ea75b9ac476c56eb). [Local discovery evidence](evidence/discovery.md)

## Extended form conformance

- The capability declarations, MRTR schema placement, and legacy request method follow the [pinned extended form specification](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#openai-form-elicitation).
- The MRTR and legacy execution tests use the pinned SDK's public APIs and Streamable HTTP transport. [Local elicitation evidence](evidence/elicitation.md)

## Event webhook conformance

- Discovery, subscription and webhook delivery follow the [pinned SEP-3415 Beta webhook contract](https://github.com/modelcontextprotocol/ext-events/blob/c77b84395eff0ae32f53b0516c2214fe276ed050/specification/beta/events/events.mdx).
- Webhook verification uses the [pinned Standard Webhooks signing contract](https://github.com/standard-webhooks/standard-webhooks/blob/20230288158cf2161550b5943c10311bff6cd06d/spec/standard-webhooks.md). [Local webhook evidence](evidence/events-webhooks.md)
