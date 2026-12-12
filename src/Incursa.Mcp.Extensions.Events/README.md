# Incursa.Mcp.Extensions.Events

Vendor-neutral contracts and lifecycle abstractions for MCP Events. The package models SEP-3415 Beta. The alternate webhook profile supplies contract constants such as callback error -32015 only. The integrated server has no profile selector.

Use `WithMcpEventWebhooks` from the [ASP.NET Core package](../Incursa.Mcp.Extensions.Events.AspNetCore/README.md) to serve the SEP-3415 webhook methods. This package also exposes the subscription lifecycle for direct use.

For both direct and verified subscriptions, the ASP.NET Core webhook delivery client returns `EventDeliveryFailureKind.SubscriptionSuspended` when `Suspended` is true and `EventDeliveryFailureKind.SubscriptionExpired` at or after `ExpiresAt`. Both failures are non-retryable. The client skips signing and HTTP delivery in either case.

`InMemoryEventSubscriptionStore` holds subscriptions in a single process for development and tests. A durable `IEventSubscriptionStore` should enforce unique subscription IDs and canonical identities, atomically upsert each record and delete only a record owned by the caller. Within the write transaction, reject a direct upsert if the canonical identity already has a verified activation. This prevents a stale direct refresh from overwriting a concurrent verification. Persist `WebhookActivationId`, protected signing keys and expiration together. The activation ID marks verified subscriptions and prevents an old retry from reaching a replacement subscription. Return only unexpired, unsuspended subscriptions from `ListActiveAsync` and make `DeleteExpiredAsync` conditional on the current record's expiration so cleanup cannot remove a concurrent refresh.

Use CreateVerifiedWebhookAsync to refresh a verified identity. CreateOrRefreshAsync throws InvalidOperationException while that record exists, even if suspended or expired. Verification after expiry starts a new activation and discards pending retries for the old activation.
