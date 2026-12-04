using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class ServiceRegistrationTests
{
    [Fact]
    public void Services_resolve_with_secure_defaults()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMcpEventWebhooks();
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<EventSubscriptionService>().ShouldNotBeNull();
        provider.GetRequiredService<IEventWebhookDeliveryClient>().ShouldNotBeNull();
        provider.GetRequiredService<ICallbackEndpointValidator>().ShouldNotBeNull();
    }

    [Fact]
    public void Retry_delay_honors_bounded_retry_after()
    {
        EventWebhookDeliveryClient.GetRetryDelay(1, TimeSpan.FromMinutes(3)).ShouldBe(TimeSpan.FromMinutes(3));
        EventWebhookDeliveryClient.GetRetryDelay(1, TimeSpan.FromDays(1)).ShouldBe(TimeSpan.FromHours(1));
    }
}
