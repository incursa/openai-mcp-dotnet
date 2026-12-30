# Incursa.Mcp.Extensions.Events

Define Model Context Protocol events and manage subscriptions without a dependency on a web host. This package targets .NET 8 and .NET 10.

```sh
dotnet add package Incursa.Mcp.Extensions.Events
```

## Define an event

```csharp
using System.Text.Json;
using Incursa.Mcp.Extensions.Events;

var updated = new EventDefinition(
    "project.updated",
    "A project was updated.",
    JsonSerializer.SerializeToElement(new { type = "object" })) { Title = "Project updated" };
var catalog = new EventDefinitionPage(new[] { updated });
```

The optional `Title` on `EventDefinition` and `WebhookEventDefinition` supplies a display label. Omit it to let clients display the stable event name.

The package models SEP-3415 Beta. The alternate webhook profile provides contract constants such as callback error `-32015`. The integrated server has no profile selector.

Use `WithMcpEventWebhooks` from the [ASP.NET Core package](https://github.com/incursa/openai-mcp-dotnet/blob/main/src/Incursa.Mcp.Extensions.Events.AspNetCore/README.md) to serve the SEP-3415 webhook methods. This package also exposes the subscription lifecycle for direct use.

## Subscription lifecycle

For both direct and verified subscriptions, the ASP.NET Core webhook delivery client returns `EventDeliveryFailureKind.SubscriptionSuspended` when `Suspended` is true and `EventDeliveryFailureKind.SubscriptionExpired` at or after `ExpiresAt`. Both failures are non-retryable. The client skips signing for inactive records and checks expiry again before handing the signed request to HTTP.

`InMemoryEventSubscriptionStore` holds subscriptions in a single process for development and tests. A durable `IEventSubscriptionStore` should enforce unique subscription IDs and canonical identities, atomically upsert each record and delete only a record owned by the caller. Within the write transaction, reject a direct upsert if the canonical identity already has a verified activation. This prevents a stale direct refresh from overwriting a concurrent verification. Persist `WebhookActivationId`, protected signing keys and expiration together. The activation ID marks verified subscriptions and prevents an old retry from reaching a replacement subscription. Return only unexpired, unsuspended subscriptions from `ListActiveAsync` and make `DeleteExpiredAsync` conditional on the current record's expiration so cleanup cannot remove a concurrent refresh.

Use `CreateVerifiedWebhookAsync` to refresh a verified identity. `CreateOrRefreshAsync` throws `InvalidOperationException` while that record exists, even if suspended or expired. Verification after expiry starts a new activation and discards pending retries for the old activation.
