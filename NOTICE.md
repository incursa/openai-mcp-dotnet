# Notices

Copyright (c) Incursa. This project is licensed under [Apache License 2.0](LICENSE). Third-party material retains its applicable licenses.

## Upstream notices

This repository implements upstream wire contracts and uses official SDK packages. The C# and JavaScript SDK implementations are maintained upstream.

- Model Context Protocol C# SDK and MCP Apps extension are transitioning to Apache-2.0. The pinned license files retain MIT for contributions that have yet to be relicensed and CC BY 4.0 for documentation other than specifications. The C# SDK NuGet packages declare Apache-2.0. Copyright (c) 2024–2026 Model Context Protocol a Series of LF Projects, LLC (C# SDK) and copyright (c) 2024–2025 Model Context Protocol a Series of LF Projects, LLC (MCP Apps). [C# SDK license](https://github.com/modelcontextprotocol/csharp-sdk/blob/668a3f817e379f3b74353328ea75b9ac476c56eb/LICENSE), [MCP Apps license](https://github.com/modelcontextprotocol/ext-apps/blob/7af9a75da720b8a81be0f9aff47b25f75e9530ad/LICENSE)
- OpenAI MCP Extensions is licensed under Apache-2.0. [OpenAI MCP Extensions license](https://github.com/openai/mcp-extensions/blob/36f8b38df179144b44d157133bbc5f7c6e353ace/LICENSE)
- Agent Plugins licenses its software and schemas under Apache-2.0 and its specification, documentation, and examples under CC BY 4.0. [Agent Plugins licenses](https://github.com/agentplugins/agent-plugins-spec/blob/a22c4937fb463d79e4a9d361580aa56d2116a631/LICENSE.md)
- Standard Webhooks is licensed under Apache-2.0. [Standard Webhooks license](https://github.com/standard-webhooks/standard-webhooks/blob/20230288158cf2161550b5943c10311bff6cd06d/LICENSE)
- The community code of conduct adapts Contributor Covenant 2.1 under CC BY 4.0. The local change supplies project-specific reporting instructions. [Contributor Covenant 2.1 license](https://github.com/ContributorCovenant/contributor_covenant/blob/8a3be1350b07f38b53bbc7073f765a48c4c53ce1/LICENSE.md)

Additional pinned protocol references are recorded in [upstream references](docs/upstream-references.md).

### OpenAI MCP Extensions test fixtures

The five JSON files under `tests/Incursa.OpenAI.Mcp.Extensions.Tests/Fixtures/` reproduce or adapt OpenAI MCP Extensions specification examples under Apache-2.0. They retain the wire values needed by the assertions.

| Local fixture | Upstream example and local changes |
| --- | --- |
| `global-entrypoint.json` | Extracts the `_meta` object from the [global entrypoint example](https://github.com/openai/mcp-extensions/blob/36f8b38df179144b44d157133bbc5f7c6e353ace/docs/spec.md#global-entrypoint). |
| `settings-capability.json` | Extracts the `extensions` member from the [settings discovery example](https://github.com/openai/mcp-extensions/blob/36f8b38df179144b44d157133bbc5f7c6e353ace/docs/spec.md#L557-L580). |
| `modern-elicitation.json` | Extracts the request from the [multi-round-trip elicitation example](https://github.com/openai/mcp-extensions/blob/36f8b38df179144b44d157133bbc5f7c6e353ace/docs/spec.md#multi-round-trip-elicitation) and replaces the resource schema with a required synthetic project-code string. |
| `deep-link-initialize.json` | Reproduces the MCP App initialize result from the [deep-link examples](https://github.com/openai/mcp-extensions/blob/36f8b38df179144b44d157133bbc5f7c6e353ace/docs/spec.md#deep-links). |
| `deep-link-host-context-changed.json` | Reproduces the host-context update notification from the [deep-link examples](https://github.com/openai/mcp-extensions/blob/36f8b38df179144b44d157133bbc5f7c6e353ace/docs/spec.md#deep-links). |

### NuGet dependencies

The [publication readiness report](docs/open-source-release/publication-readiness-report.md) records the license of every centrally pinned package. NuGet package licenses and notices apply to their respective dependencies.
