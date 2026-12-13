# Incursa OpenAI MCP Extensions for .NET

Reusable .NET libraries for OpenAI-specific MCP extensions, vendor-neutral MCP Events, and privately installable interactive MCP applications.

The libraries extend the official [Model Context Protocol C# SDK](https://github.com/modelcontextprotocol/csharp-sdk). They do not replace or fork it. Browser applications use the official MCP Apps and OpenAI JavaScript bridges; the .NET packages implement server responsibilities and shared wire contracts.

## Packages

- [`Incursa.OpenAI.Mcp.Extensions`](https://www.nuget.org/packages/Incursa.OpenAI.Mcp.Extensions) — OpenAI entrypoint metadata, capability negotiation, settings, mentions, extended forms, deep links, file integration, and shared extension contracts.
- [`Incursa.Mcp.Extensions.Events`](https://www.nuget.org/packages/Incursa.Mcp.Extensions.Events) — vendor-neutral event definitions, subscription contracts, profiles, identities, cursors, and storage abstractions.
- [`Incursa.Mcp.Extensions.Events.AspNetCore`](https://www.nuget.org/packages/Incursa.Mcp.Extensions.Events.AspNetCore) — ASP.NET Core registration, secure webhook subscription and delivery, authorization, retry policy, and observability.

The reference app exposes a callable global and thread entrypoint, its UI resource, read-only composer mentions, and a synthetic extended form tool through the authenticated `/mcp` catalog. The form tool supports MRTR on stateless HTTP and legacy forms on opt-in stateful sessions. Live ChatGPT behavior is unverified. [Reference app](samples/Incursa.OpenAI.Mcp.ReferenceApp/README.md) · [Capability matrix](docs/capability-matrix.md) · [Local discovery evidence](docs/evidence/discovery.md) · [Local elicitation evidence](docs/evidence/elicitation.md)

See [package consumption and private app installation](docs/private-installation.md) for package pinning, local builds, CI artifact downloads, and feed setup. [Package qualification and release controls](docs/release-process.md)

## Build and test

```powershell
dotnet restore Incursa.OpenAI.Mcp.slnx
dotnet build Incursa.OpenAI.Mcp.slnx -c Release --no-restore
dotnet test Incursa.OpenAI.Mcp.slnx -c Release --no-build
dotnet pack Incursa.OpenAI.Mcp.slnx -c Release --no-build -o nupkgs
```

With the .NET 8 and 10 SDKs installed alongside the repository SDK, run `python3 eng/check-package-consumer.py --packages nupkgs` to verify clean restores and builds of the packed packages on both frameworks.

## Design boundaries

- Vendor-neutral Events packages never depend on OpenAI extension packages.
- OpenAI packages expose only capabilities configured and implemented by the server.
- OpenAI's webhook-only Events profile is explicit and separate from SEP-3415 Beta.
- Polling and streaming are not advertised until implemented and tested.
- Browser-only host methods stay in the official JavaScript SDKs.
- Host qualification is recorded separately from protocol conformance.

Start with [architecture](docs/architecture.md) and [incremental adoption](docs/incremental-adoption.md).

## Status and limitations

Protocol conformance and integration tests cover the implemented wire contracts and the configured compatibility profiles. See the [capability matrix](docs/capability-matrix.md) for the supported subset.

Live ChatGPT and Secure MCP Tunnel qualification has yet to be recorded. The reference app is a demo with synthetic data and development-only authentication. It illustrates MCP integration and provides neither production authentication nor an ERP implementation.

Incursa licenses this repository under [Apache License 2.0](LICENSE). See the [upstream notices](NOTICE.md).
