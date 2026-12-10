# Incursa MCP reference application

This application is a synthetic, privately installable MCP server and browser UI. It is not an ERP sample and contains no customer data.

Run it with `dotnet run --project samples/Incursa.OpenAI.Mcp.ReferenceApp`. The development authentication scheme expects `X-Demo-User`, `X-Demo-Tenant`, and `X-Demo-Scopes` headers. Production hosting must replace that scheme with an OAuth 2.1 resource-server handler, require PKCE at the authorization server, validate issuer/audience/scopes, and map the tenant from an authoritative membership.

The packaged `plugin` directory contains the portable Agent Plugins manifest, MCP server configuration, and skills. Change the MCP URL to the authenticated HTTPS or Secure MCP Tunnel endpoint before private installation.

## MCP discovery

The authenticated `/mcp` endpoint uses the SDK's Streamable HTTP transport. `initialize` on MCP `2025-11-25` and `server/discover` on `2026-07-28` advertise `openai/mentions` in `capabilities.extensions`.

- `reference_open_app` accepts `{}` and returns the caller's synthetic projects. The same tool is registered as both a global and a thread entrypoint. The linked `ui://incursa-reference/index.html` resource supports inline and fullscreen rendering and prefers inline for ordinary tool calls. The app uses the pinned browser packages from `esm.sh`, declared in the UI resource's CSP.
- `reference_search_mentions` is an app-visible read-only tool. It takes `{"query":"store"}` or an empty search string and returns resource links in `structuredContent.items`. Those project URIs are available through `resources/read` with the same tenant restriction as search.
- A global deep link with app-relative path `/projects?q=store` filters the projects shown by the view. The browser bridge reads that path from the host's `openai/deepLink` context.

Live ChatGPT installation, entrypoint rendering, display selection, deep-link delivery, and the composer picker are unverified. [Local MCP response transcript and command](../../docs/evidence/discovery.md)

## Extended forms

Call `reference_collect_details` with `{}` to request a synthetic label and copy count. A valid submission returns `accepted` with both values. The tool returns `declined` or `cancelled` for those actions. Invalid submissions get one more prompt, then return `invalid` if the values still fail validation.

MCP `2026-07-28` uses MRTR over the default stateless `/mcp` endpoint when the client declares both core and extended form support. To try MCP `2025-11-25` legacy forms with a client that handles `openai/elicitation/create`, start the same endpoint with stateful sessions for legacy clients.

```bash
Mcp__EnableLegacyElicitation=true dotnet run --project samples/Incursa.OpenAI.Mcp.ReferenceApp
```

Stateful legacy HTTP requires session affinity. The client answers the request while the original tool call is open. A client without the required capabilities, or a legacy client on the default stateless endpoint, gets `arguments_required`. Call the same tool with `{"label":"ALPHA","copies":2}` to supply values directly.

Local SDK integration tests cover both paths. Native ChatGPT form rendering and continuation are unverified. [Local elicitation evidence](../../docs/evidence/elicitation.md)

## Event webhooks

The MCP catalog includes the synthetic `reference.signal` event. Use `reference.read reference.events` with `events/subscribe` and provide a public HTTPS callback that verifies Standard Webhooks signatures and echoes the signed verification challenge. With the same demo tenant and user, call `POST /api/events/demo` with `reference.write` to publish a synthetic occurrence to that principal's active subscriptions. Live host interoperability is unverified. [Local webhook evidence](../../docs/evidence/events-webhooks.md)
