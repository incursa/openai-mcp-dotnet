# Incursa.Mcp.Extensions.Events.AspNetCore

ASP.NET Core services for authenticated, signed MCP Events webhook delivery.

```csharp
services.AddMcpEventWebhooks(options =>
{
    options.MaximumSubscriptionTtl = TimeSpan.FromDays(30);
});
services.AddSingleton<IEventAuthorizationService, ApplicationEventAuthorization>();
services.AddSingleton<IEventSubscriptionStore, DurableEventSubscriptionStore>();
```

The default authorization service denies all subscription and delivery attempts. Production applications must register authorization and durable storage. Callback validation requires HTTPS, rejects special-purpose destinations, resolves again before every connection, pins the selected public address, disables redirects and proxies, and preserves the original host for TLS SNI.
