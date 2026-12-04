# Architecture

## Layering

The official C# SDK owns MCP transport, lifecycle, tools, resources, elicitation, and MCP Apps integration. Incursa adds typed OpenAI wire contracts and vendor-neutral Events behavior through dependency injection, metadata builders, and supported request-handler extension points.

`Incursa.OpenAI.Mcp.Extensions` contains no business domain. It supplies server-side and shared contracts only. Host-to-iframe operations such as model-context updates, message initiation, file interception, resource writes, and WebMCP remain JavaScript responsibilities.

`Incursa.Mcp.Extensions.Events` models SEP-3415 independently of any vendor. A compatibility profile decides which discovery shape, methods, error codes, and delivery modes are advertised. `Incursa.Mcp.Extensions.Events.AspNetCore` provides the webhook transport and security boundary.

The reference application consumes both families and keeps synthetic application state local. Commercial products should replace its stores and authorization examples with their own durable and tenant-aware implementations.

## Compatibility profiles

The SEP-3415 Beta profile is the normative MCP Events model. OpenAI's current ChatGPT documentation uses a webhook-only subset with legacy initialization support, top-level discovery examples, and a different callback error code. These profiles are represented explicitly; they are not merged into an ambiguous contract.

Servers advertise only the configured delivery modes. The initial production profile supports webhooks. Poll and stream remain unsupported until the official SDK exposes stable transport integration and the implementations have conformance tests.

## Security boundary

Subscription creation is an outbound network authorization event. The ASP.NET Core package validates HTTPS destinations, resolves and classifies every address, rejects credentials, fragments, redirects, loopback, private, link-local, and special-purpose destinations, and verifies callback ownership before activation. Delivery repeats authorization checks and uses bounded retry, payload, and lifetime limits.

Signing secrets are returned only during successful subscription establishment and are represented through a secret-protection abstraction at rest. Logs and metrics identify subscriptions without exposing secrets, callback query strings, or payloads.

## Incursa integration

Products may adapt released Incursa Platform outbox, idempotency, access, correlation, provenance, audit, and observability abstractions. The packages do not use sibling repository project references and do not assume unpublished Platform storage providers are distributable.
