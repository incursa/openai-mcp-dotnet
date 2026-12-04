# Private installation

## Authenticated remote MCP server

Host the ASP.NET Core application on an HTTPS endpoint and map its streamable HTTP transport at `/mcp`. Configure OAuth 2.1 authorization-server and protected-resource discovery, PKCE, an audience scoped to the MCP server, and least-privilege per-tool scopes. Enforce authorization again in every tool and event operation.

In ChatGPT, create a private custom MCP server plugin, enter the HTTPS `/mcp` URL and authentication settings, install it in the intended workspace, then verify discovery, tool visibility, entrypoint metadata, and a read-only invocation. Refresh plugin metadata after deployment changes.

## Secure MCP Tunnel

Use the official OpenAI tunnel client for a local or privately routed server when public ingress is not appropriate. The tunnel is outbound HTTPS and requires the intended Platform organization and ChatGPT workspace association plus the appropriate tunnel roles. The OAuth authorization server is not automatically tunneled; it must remain reachable through its supported path.

Validate tunnel health, MCP discovery, authentication, and tool invocation before attempting UI extensions. Do not expose production credentials or customer data during qualification.

## Desktop-local marketplace

A complete Agent Plugins package can be installed from a repository-local or personal desktop marketplace. This supports local skills, assets, and MCP configuration, but does not make the plugin available to cloud or mobile clients. Refresh or reinstall after manifest and asset changes as required by the desktop client.

## Human verification checklist

- Confirm the target ChatGPT account exposes private plugin creation or tunnel installation.
- Complete interactive OAuth consent.
- Confirm global, thread, and inline rendering on each intended host.
- Confirm file and WebMCP behavior on desktop separately.
- Confirm event subscription challenge and signed delivery through a controlled callback.
- Record the client, build, protocol revision, feature, and result. Mark untested surfaces unverified.
