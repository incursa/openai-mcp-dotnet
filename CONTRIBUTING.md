# Contributing

Use the [.NET SDK selected by `global.json`](global.json), with the ASP.NET Core runtimes for .NET 8 and .NET 10. From the repository root, run the checks below. Restore uses nuget.org.

```sh
dotnet restore Incursa.OpenAI.Mcp.slnx
dotnet build Incursa.OpenAI.Mcp.slnx -c Release --no-restore
dotnet test Incursa.OpenAI.Mcp.slnx -c Release --no-build
```

- Create a focused topic branch from `main` and open a pull request against `main`. For a stacked change, target its immediate base and explain the dependency in the description.
- Explain the behavior change, affected compatibility profile, and verification in the PR. For protocol changes, cite the pinned upstream revision and include focused tests. Record live-host results separately from protocol and integration test results.
- Extend the official C# MCP SDK through supported APIs, keep MCP Events independent of OpenAI-specific code, and keep browser-host behavior in the official JavaScript libraries. Use synthetic sample data.
- Add the Apache copyright header from [`stylecop.json`](stylecop.json) to each handwritten C# file. The Release build checks it.

Contributions intentionally submitted for inclusion in this project are accepted under [Apache License 2.0](LICENSE), as provided in section 5 of the license.

Follow the [Code of Conduct](CODE_OF_CONDUCT.md). For vulnerabilities, use the private channel described in the [Security Policy](SECURITY.md).
