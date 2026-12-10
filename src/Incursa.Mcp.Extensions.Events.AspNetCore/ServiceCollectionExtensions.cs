// Copyright (c) Incursa
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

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
