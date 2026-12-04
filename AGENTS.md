# Repository guidance

This private repository is the authority for Incursa's reusable .NET MCP extension and OpenAI plugin infrastructure.

- Extend the official C# MCP SDK through supported APIs; do not fork it.
- Keep vendor-neutral MCP Events code independent from OpenAI-specific extension code.
- Do not add ERP domain dependencies or real customer data.
- Keep browser-host behavior in the official JavaScript libraries; C# owns server and shared wire contracts only.
- Advertise only capabilities implemented and tested by the configured compatibility profile.
- Treat live-host qualification separately from protocol and integration tests.
- Preserve upstream notices and pin conformance references.
- This repository is proprietary. Do not add an open-source license without explicit authorization.
