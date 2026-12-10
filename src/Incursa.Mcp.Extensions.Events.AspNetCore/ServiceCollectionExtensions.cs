using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Registers MCP Events webhook services with secure defaults.</summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMcpEventWebhooks(this IServiceCollection services, Action<McpEventOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddDataProtection();
        services.AddOptions<McpEventOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddSingleton<IEventClock, SystemEventClock>();
        services.TryAddSingleton<IEventSecretGenerator, CryptographicEventSecretGenerator>();
        services.TryAddSingleton<IEventSecretProtector, DataProtectionEventSecretProtector>();
        services.TryAddSingleton<IEventSubscriptionStore, InMemoryEventSubscriptionStore>();
        services.TryAddSingleton<IEventAuthorizationService, DenyAllEventAuthorizationService>();
        services.TryAddSingleton<ICallbackEndpointValidator, CallbackEndpointValidator>();
        services.TryAddSingleton<StandardWebhookSigner>();
        services.TryAddSingleton<CallbackChallengeVerifier>();
        services.TryAddSingleton<IEventWebhookDeliveryClient, EventWebhookDeliveryClient>();
        services.TryAddSingleton<EventWebhookPublisher>();
        services.TryAddSingleton(provider => new EventSubscriptionService(
            provider.GetRequiredService<IEventSubscriptionStore>(),
            provider.GetRequiredService<IEventAuthorizationService>(),
            provider.GetRequiredService<IEventSecretProtector>(),
            provider.GetRequiredService<IEventSecretGenerator>(),
            provider.GetRequiredService<IEventClock>(),
            provider.GetRequiredService<IOptions<McpEventOptions>>().Value.MaximumSubscriptionTtl));
        return services;
    }
}
