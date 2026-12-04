using System.Text.Json;
using Shouldly;

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class EventSubscriptionServiceTests
{
    [Fact]
    public async Task Repeated_request_refreshes_same_subscription()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero));
        var store = new InMemoryEventSubscriptionStore();
        var service = CreateService(store, clock, authorized: true);
        using var document = JsonDocument.Parse("{\"b\":2,\"a\":1}");
        var request = new CreateEventSubscriptionRequest("principal", new Uri("https://hooks.example/events"), "task.updated", document.RootElement, TimeSpan.FromDays(90));

        var first = await service.CreateOrRefreshAsync(request);
        clock.UtcNow = clock.UtcNow.AddDays(1);
        var second = await service.CreateOrRefreshAsync(request);

        second.Id.ShouldBe(first.Id);
        second.ProtectedSecret.ShouldBe(first.ProtectedSecret);
        second.ExpiresAt.ShouldBe(clock.UtcNow.AddDays(30));
    }

    [Fact]
    public async Task Unauthorized_subscription_is_rejected()
    {
        var service = CreateService(new InMemoryEventSubscriptionStore(), new TestClock(DateTimeOffset.UtcNow), authorized: false);
        using var document = JsonDocument.Parse("{}");
        var request = new CreateEventSubscriptionRequest("principal", new Uri("https://hooks.example/events"), "task.updated", document.RootElement, TimeSpan.FromHours(1));

        await Should.ThrowAsync<UnauthorizedAccessException>(async () => await service.CreateOrRefreshAsync(request));
    }

    [Fact]
    public async Task Cancellation_requires_the_owning_principal()
    {
        var store = new InMemoryEventSubscriptionStore();
        var service = CreateService(store, new TestClock(DateTimeOffset.UtcNow), authorized: true);
        using var document = JsonDocument.Parse("{}");
        var created = await service.CreateOrRefreshAsync(new("owner", new Uri("https://hooks.example/events"), "event", document.RootElement, TimeSpan.FromHours(1)));

        (await service.CancelAsync(new("other", created.Id))).ShouldBeFalse();
        (await service.CancelAsync(new("owner", created.Id))).ShouldBeTrue();
    }

    private static EventSubscriptionService CreateService(InMemoryEventSubscriptionStore store, TestClock clock, bool authorized) =>
        new(store, new TestAuthorization(authorized), new PassThroughProtector(), new FixedSecretGenerator(), clock, TimeSpan.FromDays(30));

    private sealed class TestAuthorization(bool allowed) : IEventAuthorizationService
    {
        public ValueTask<bool> CanSubscribeAsync(string principalId, string eventName, Uri callbackUrl, CancellationToken cancellationToken = default) => ValueTask.FromResult(allowed);
        public ValueTask<bool> CanDeliverAsync(EventSubscription subscription, CancellationToken cancellationToken = default) => ValueTask.FromResult(allowed);
    }

    private sealed class PassThroughProtector : IEventSecretProtector
    {
        public string Protect(string secret) => $"protected:{secret}";
        public string Unprotect(string protectedSecret) => protectedSecret[10..];
    }

    private sealed class FixedSecretGenerator : IEventSecretGenerator
    {
        public string Generate() => "whsec_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
    }

    private sealed class TestClock(DateTimeOffset now) : IEventClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }
}
