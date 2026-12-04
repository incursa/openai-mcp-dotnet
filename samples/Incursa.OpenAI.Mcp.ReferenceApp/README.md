# Incursa MCP reference application

This application is a synthetic, privately installable MCP server and browser UI. It is not an ERP sample and contains no customer data.

Run it with `dotnet run --project samples/Incursa.OpenAI.Mcp.ReferenceApp`. The development authentication scheme expects `X-Demo-User`, `X-Demo-Tenant`, and `X-Demo-Scopes` headers. Production hosting must replace that scheme with an OAuth 2.1 resource-server handler, require PKCE at the authorization server, validate issuer/audience/scopes, and map the tenant from an authoritative membership.

The packaged `plugin` directory contains the portable Agent Plugins manifest, MCP server configuration, and skills. Change the MCP URL to the authenticated HTTPS or Secure MCP Tunnel endpoint before private installation.
