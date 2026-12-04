# Incursa.Mcp.Extensions.Events

Vendor-neutral contracts and lifecycle abstractions for MCP Events. The package models SEP-3415 Beta and exposes OpenAI's webhook profile as an explicit compatibility choice.

The package does not advertise poll or stream transports. Register a durable `IEventSubscriptionStore`, an `IEventAuthorizationService`, and protected secret storage for production. `InMemoryEventSubscriptionStore` is intended for tests and single-process development only.
