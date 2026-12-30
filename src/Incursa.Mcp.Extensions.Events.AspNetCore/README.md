# Incursa.Mcp.Extensions.Events.AspNetCore

ASP.NET Core services for authenticated, signed MCP Events webhook delivery.

## Register webhooks

In a .NET 8 or .NET 10 ASP.NET Core application, install the webhook services and the official HTTP transport. The webhook package includes the Events contracts as a dependency. The commands below target .NET 10. For .NET 8 use transport version `2.4.1`, the last release with .NET 8 hosting assets.

```sh
dotnet add package Incursa.Mcp.Extensions.Events.AspNetCore
dotnet add package ModelContextProtocol.AspNetCore --version 2.5.0
```

Register a catalog with the official MCP builder. Each definition supplies the input and payload schemas and a predicate that validates subscription arguments. Set `WebhookEventDefinition.Title` to include a display name in `events/list`. When it is absent, clients should display `name`. Subscriptions always use `name`. Map the authenticated caller to a stable identity that includes the tenant or issuer when subject IDs can overlap.

Supply your own authorization service, subscription store, event definitions and principal mapping. Register services before building the app, then map the authenticated endpoint.

```csharp
using Incursa.Mcp.Extensions.Events;
using Incursa.Mcp.Extensions.Events.AspNetCore;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;
services.AddSingleton<IEventAuthorizationService, ApplicationEventAuthorization>();
services.AddSingleton<IEventSubscriptionStore, DurableEventSubscriptionStore>();

services.AddMcpServer()
    .WithHttpTransport()
    .WithMcpEventWebhooks(eventDefinitions, GetPrincipalId, options =>
    {
        options.MaximumSubscriptionTtl = TimeSpan.FromDays(1);
    });

var app = builder.Build();
// Apply the application's authentication and authorization middleware.
app.MapMcp("/mcp").RequireAuthorization();
app.Run();
```

## Delivery and retries

The extension advertises `io.modelcontextprotocol/events` in `capabilities.extensions`. The fixed `events/list` catalog declares `delivery: ["webhook"]` for every event. Clients subscribe with `name`, optional `arguments`, and `delivery` containing `mode`, HTTPS `url` and a client-generated Standard Webhooks signing key in `secret`. They refresh against the same key tuple before the returned `refreshBefore`, or call `events/unsubscribe` with `name`, the same arguments and `delivery.url`. Send `Mcp-Name` for subscribe and unsubscribe on modern Streamable HTTP. The emit-only catalog serves live occurrences. Poll, stream, replay and list-change notifications are unavailable. ChatGPT and other live hosts remain unverified. [Local integration evidence](https://github.com/incursa/openai-mcp-dotnet/blob/main/docs/evidence/events-webhooks.md)

For a new callback, the service verifies a signed challenge and persists the subscription after the receiver echoes it. Callback validation requires HTTPS, rejects special-purpose destinations, resolves again before each outbound connection, pins the selected address, disables redirects and proxies, and preserves the original hostname for TLS.

Inject `EventWebhookPublisher` where your application produces events. Pass an `EventEnvelope` with a stable upstream event ID and a predicate that applies your recipient scope and subscription filters. The call waits for fan-out and bounded retries. Each retry uses the same message ID and a fresh signing timestamp, and checks subscription expiry, removal and delivery authorization before sending. Receivers should verify signatures over the raw HTTP body and deduplicate retries by `webhook-id` or repeated upstream occurrences by the pair of subscription ID and `eventId`. For durable publication, invoke the publisher from your application's queue or outbox.

## Replacing defaults

Register service replacements as singletons before `WithMcpEventWebhooks`. To replace an existing registration, use `services.Replace(...)` from `Microsoft.Extensions.DependencyInjection.Extensions`. The builder registers the same defaults as `AddMcpEventWebhooks`, which can also be used by applications calling the services directly.

- `IEventSubscriptionStore` defaults to a single-process in-memory store. Use a [durable implementation](https://github.com/incursa/openai-mcp-dotnet/blob/main/src/Incursa.Mcp.Extensions.Events/README.md) when subscriptions must survive restarts or be shared among replicas. Publishing prunes expired records. Hosts that can be idle for long periods can schedule `DeleteExpiredAsync` with `IEventClock.UtcNow`.
- `IEventAuthorizationService` defaults to deny all. Implement subscription admission and delivery-time access checks. Override the request overload to authorize the supplied arguments as well as the principal, event and callback.
- `IEventSecretProtector` defaults to ASP.NET Core Data Protection. Persist and share its key ring with replicas that share a subscription store, or supply a protector backed by your key management system.
- `ICallbackEndpointValidator` defaults to public HTTPS destination validation. A replacement can enforce an application allowlist and should preserve DNS resolution and address pinning on every connection.
- `IEventClock` defaults to UTC wall-clock time. `IEventSecretGenerator` uses cryptographic randomness for direct lifecycle calls that generate keys. Protocol subscribers supply their own signing keys.
- `IEventWebhookDeliveryClient` defaults to signed HTTP POST. Both overloads reject direct and verified subscriptions before signing if they are suspended (`SubscriptionSuspended`) or have reached `ExpiresAt` (`SubscriptionExpired`). Expiry is checked again immediately before dispatch. If the subscription expires during signing, the request is discarded. An in-flight request can still complete after expiry. Neither failure is retryable. A replacement should preserve these checks, implement the overload that receives a message ID, retain that ID across retries, recheck delivery authorization, and report retryable failures to the publisher.

## Delivery limits

HTTP failures retain their status class. Redirects (Http3xx) are never followed. Only 425 and 429 among Http4xx, and all Http5xx responses, are retryable. Retry-After applies to those retries.

Both direct delivery overloads require an ordinal, case-sensitive match between subscription and envelope event names. EventNameMismatch is permanent and occurs before callback lookup or signing.

Both registration methods validate options on first resolution. MaximumPayloadBytes and MaximumDeliveryAttempts must be positive. MaximumSubscriptionTtl, MaximumDeliveryAge and ChallengeTtl must be positive durations that can be added to the current UTC time. CallbackTimeout accepts 1 through 2,147,483,647 milliseconds, inclusive.

CallbackTimeout covers endpoint validation and the HTTP request through response headers together. Validators must honor cancellation. Budget expiry returns a retryable Timeout, while caller cancellation propagates.

Rotating a verified signing key retains the previous key for five minutes. An unchanged refresh preserves the original deadline. At that instant only the active key signs new attempts.

MaximumConcurrentDeliveries is a positive integer (default 8). Each publication uses a bounded worker pool. Concurrent publications on the same publisher share the attempt limit. The publisher starts fresh recipients before waiting on delayed retries. Each retry keeps its message ID and rechecks the activation, expiry and authorization. An unexpected recipient exception propagates after the remaining recipients finish. Caller cancellation stops pending work.

PublishAsync waits for all selected subscriptions and discards individual results. PublishWithResultsAsync returns one terminal outcome per selected subscription in selection order, including attempt count, final response classification and skip or exhaustion reason. Expiry and delivery age also apply when the next retry would reach the limit. No matches produce an empty list. Cancellation and unexpected store or client exceptions propagate. Correlate the upstream event ID with SubscriptionId and MessageId in the outbox. Log only safe identifiers, status, counts and failure codes. Never log payloads, callback URLs or signing material.

`WithMcpEventWebhooks` serves SEP-3415 Beta only. Discovery uses capabilities.extensions on both supported revisions. Callback validation and challenge failures use -32027. The alternate error helper does not configure server behavior.
