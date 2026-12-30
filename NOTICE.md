# Notices

Copyright (c) Incursa. This project is licensed under [Apache License 2.0](LICENSE). Third-party material retains its applicable licenses.

## Upstream notices

This repository implements upstream wire contracts and uses official SDK packages. The C# and JavaScript SDK implementations are maintained upstream.

- Model Context Protocol C# SDK and MCP Apps extension are transitioning to Apache-2.0. The pinned license files retain MIT for contributions that have yet to be relicensed and CC BY 4.0 for documentation other than specifications. The C# SDK NuGet packages declare Apache-2.0. Copyright (c) 2024–2026 Model Context Protocol a Series of LF Projects, LLC (C# SDK) and copyright (c) 2024–2025 Model Context Protocol a Series of LF Projects, LLC (MCP Apps). [C# SDK license](https://github.com/modelcontextprotocol/csharp-sdk/blob/5888357c9bcca0e23ecaea591cd11ac7be4a1bbe/LICENSE), [MCP Apps license](https://github.com/modelcontextprotocol/ext-apps/blob/28501ce9f6db6f3adf170915ebdbb2dac6915da3/LICENSE)
- MCP Events is copyright 2026 Model Context Protocol a Series of LF Projects, LLC. Code is licensed under Apache-2.0 and documentation under CC BY 4.0. [MCP Events license](https://github.com/modelcontextprotocol/ext-events/blob/537c03d0815f422ce2b347651185164d53abbd32/LICENSE)
- OpenAI MCP Extensions is licensed under Apache-2.0. [OpenAI MCP Extensions license](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/LICENSE)
- Agent Plugins licenses its software and schemas under Apache-2.0 and its specification, documentation, and examples under CC BY 4.0. [Agent Plugins licenses](https://github.com/agentplugins/agent-plugins-spec/blob/a22c4937fb463d79e4a9d361580aa56d2116a631/LICENSE.md)
- Standard Webhooks is licensed under Apache-2.0. [Standard Webhooks license](https://github.com/standard-webhooks/standard-webhooks/blob/20230288158cf2161550b5943c10311bff6cd06d/LICENSE)
- The community code of conduct adapts Contributor Covenant 2.1 under CC BY 4.0. The local change supplies project-specific reporting instructions. [Contributor Covenant 2.1 license](https://github.com/ContributorCovenant/contributor_covenant/blob/8a3be1350b07f38b53bbc7073f765a48c4c53ce1/LICENSE.md)

Additional pinned protocol references are recorded in [upstream references](docs/upstream-references.md).

### MCP Apps and Events test fixtures

- `mcp-app-entrypoints.json` adapts the [MCP Apps inbox example](https://github.com/modelcontextprotocol/ext-apps/blob/28501ce9f6db6f3adf170915ebdbb2dac6915da3/specification/draft/apps.mdx#entrypoints) with thread, app visibility and independent OpenAI metadata. `mcp-app-display-modes.json` adds picture-in-picture and a synthetic CSP to the [display mode example](https://github.com/modelcontextprotocol/ext-apps/blob/28501ce9f6db6f3adf170915ebdbb2dac6915da3/specification/draft/apps.mdx#display-modes).
- `events-list.json` in the reference app tests adapts the [MCP Events catalog](https://github.com/modelcontextprotocol/ext-events/blob/537c03d0815f422ce2b347651185164d53abbd32/specification/beta/events/events.mdx) with two synthetic webhook-only descriptors, simplified schemas and one omitted title. [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)

### OpenAI MCP Extensions test fixtures

The OpenAI JSON fixtures under `tests/Incursa.OpenAI.Mcp.Extensions.Tests/Fixtures/` reproduce or adapt OpenAI MCP Extensions specification examples under Apache-2.0. They retain the wire values needed by the assertions.

| Local fixture | Upstream example and local changes |
| --- | --- |
| `global-entrypoint.json` | Extracts the `_meta` object from the [global entrypoint example](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#global-entrypoint). |
| `settings-capability.json` | Extracts the `extensions` member from the [settings discovery example](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#L703-L728). |
| `modern-elicitation.json` | Extracts the request from the [multi-round-trip elicitation example](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#multi-round-trip-elicitation) and replaces the resource schema with a required synthetic project-code string. |
| `deep-link-initialize.json` | Reproduces the MCP App initialize result from the [deep-link examples](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#deep-links). |
| `deep-link-host-context-changed.json` | Retains the [0.2.1 host-context update example](https://github.com/openai/mcp-extensions/blob/node-v0.2.1/docs/spec.md#deep-links) for mobile and legacy desktop/web compatibility. |
| `deep-link-navigate.json` | [Desktop/web navigation notification](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#deep-links). |
| `deep-link-entrypoint.json` | [Tool `_meta` for a website URL pattern](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#deep-link-entrypoint). |
| `deep-link-association.json` | [Site association document](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#server-verification). |
| `deep-link-reuse.json` | [Reuse request parameters](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#tab-reuse). |
| `deep-link-notification.json` | [Full URL notification](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#tab-reuse). |
| `mentions-capability.json` | [Mention capability with a hint](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#composer-at-mentions). |
| `settings-read.json` | [Read tool `structuredContent`](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#read-settings-tool). |
| `sandbox-permissions.json` | [UI resource `_meta` with CSP](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#extended-sandbox-permissions). |
| `file-open.json` | [File open request parameters](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#opening-local-files). |
| `occluding-rects.json` | [Host rectangle array and key](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#occluding-rects). |
| `message-draft.json` | [New draft parameters](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#prompt-target-and-send-behavior) with the embedded resource example and a resource link replacing text. |
| `model-context.json` | [Embedded resource example with a grouped resource link and synthetic structured content](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#content-presentation). |
| `extended-form.json` | [Single resource picker combined with synthetic form steps, a note and a titled submit action with a thumbnail](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#resource-selection). |

### NuGet dependencies

The [publication readiness report](docs/open-source-release/publication-readiness-report.md) records the dependency licenses reviewed for the original release. The SDK 2.5.0 packages also declare Apache-2.0. NuGet package licenses and notices apply to their respective dependencies.
