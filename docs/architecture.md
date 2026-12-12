# Architecture

## Layering

The official C# SDK owns MCP transport, lifecycle, tools, resources, elicitation, and MCP Apps integration. Incursa adds typed OpenAI wire contracts and vendor-neutral Events behavior through dependency injection, metadata builders, and supported request-handler extension points.

`Incursa.OpenAI.Mcp.Extensions` contains no business domain. It supplies server-side and shared contracts only. Host-to-iframe operations such as model-context updates, message initiation, file interception, resource writes, and WebMCP remain JavaScript responsibilities.

`Incursa.Mcp.Extensions.Events` models SEP-3415 independently of any vendor. The integrated server implements the SEP-3415 Beta webhook profile. `Incursa.Mcp.Extensions.Events.AspNetCore` provides the webhook transport and security boundary.

The reference application consumes both families and keeps synthetic application state local. Commercial products should replace its stores and authorization examples with their own durable and tenant-aware implementations.

## Compatibility profiles

WithMcpEventWebhooks registers only SEP-3415 Beta webhooks. It advertises io.modelcontextprotocol/events in capabilities.extensions through initialize (2025-11-25) and server/discover (2026-07-28). Callback failures use -32027. The alternate EventCompatibilityProfile value provides contract helpers including -32015. No runtime option selects that profile or changes discovery. Poll and stream are unsupported.

## Security boundary

Subscription creation is an outbound network authorization event. The ASP.NET Core package validates HTTPS destinations, resolves and classifies every address, rejects credentials, fragments, redirects, loopback, private, link-local, and special-purpose destinations, and verifies callback ownership before activation. Delivery repeats authorization checks and uses bounded retry, payload, and lifetime limits.

Signing secrets are returned only during successful subscription establishment and are represented through a secret-protection abstraction at rest. Logs and metrics identify subscriptions without exposing secrets, callback query strings, or payloads.

## Incursa integration

Products may adapt released Incursa Platform outbox, idempotency, access, correlation, provenance, audit, and observability abstractions. The packages do not use sibling repository project references and do not assume unpublished Platform storage providers are distributable.
