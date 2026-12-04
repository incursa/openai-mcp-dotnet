# Incremental adoption

An existing ASP.NET Core MCP server can adopt the packages without changing its tools or transport.

1. Reference `Incursa.OpenAI.Mcp.Extensions` and keep the official `ModelContextProtocol.AspNetCore` package.
2. Register an OpenAI extension profile and add metadata only to the tools and UI resources that implement the behavior.
3. Add settings, mentions, or form handlers independently. Do not advertise unused capabilities.
4. Add `Incursa.Mcp.Extensions.Events.AspNetCore` only when the product needs external event subscriptions.
5. Replace the reference stores with durable, tenant-aware stores before production deployment.
6. Exercise discovery and tool metadata in each target host; protocol tests do not prove host rendering.

Browser UI should import the official `@modelcontextprotocol/ext-apps` and `@openai/mcp-extensions` packages. Do not proxy browser-host calls through new C# methods unless a server operation is actually required.
