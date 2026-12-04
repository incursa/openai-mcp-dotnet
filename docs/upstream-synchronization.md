# Upstream synchronization

Track the official C# SDK, MCP Apps, OpenAI MCP Extensions, MCP Events, Agent Plugins, and Standard Webhooks independently.

For each upstream release:

1. Compare the pinned revision with the new tag or commit.
2. Classify changes as wire-contract, reference-implementation, host-only, packaging, or documentation changes.
3. Update fixtures and conformance tests before changing public APIs.
4. Preserve negotiated compatibility for supported protocol revisions.
5. Add new capabilities disabled by default until implemented and tested.
6. Record host qualification separately after deployment.

The OpenAI TypeScript and Python implementations are implementation guidance. The formal specification controls the wire contract. SEP-3415 Beta controls vendor-neutral Events; OpenAI's documented webhook profile controls only that compatibility mode.
