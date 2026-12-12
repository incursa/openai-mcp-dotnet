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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stale_direct_writes_cannot_overwrite_a_concurrent_verification(bool differentId)
    {
        var clock = new TestClock(DateTimeOffset.UtcNow);
        var store = new InMemoryEventSubscriptionStore();
        var service = CreateService(store, clock, authorized: true);
        var request = new CreateEventSubscriptionRequest("owner", new Uri("https://hooks.example/events"), "event", JsonSerializer.SerializeToElement(new { }), TimeSpan.FromHours(1));
        var direct = await service.CreateOrRefreshAsync(request);
        var verified = await service.CreateVerifiedWebhookAsync(request, "key", (_, _, _) => ValueTask.CompletedTask);

        var stale = direct with { Id = differentId ? "new-id" : direct.Id, ExpiresAt = direct.ExpiresAt.AddHours(1) };
        await Should.ThrowAsync<InvalidOperationException>(async () => await store.UpsertAsync(stale));
        (await store.FindByIdentityAsync(direct.Identity)).ShouldBe(verified);
        (await store.FindByIdAsync(verified.Id)).ShouldBe(verified);
    }

    [Fact]
    public async Task Denied_rotation_preserves_both_signing_keys()
    {
        var store = new InMemoryEventSubscriptionStore();
        var clock = new TestClock(DateTimeOffset.UtcNow);
        var allowed = CreateService(store, clock, authorized: true);
        var denied = CreateService(store, clock, authorized: false);
        using var document = JsonDocument.Parse("{}");
        var request = new CreateEventSubscriptionRequest("owner", new Uri("https://hooks.example/events"), "event", document.RootElement, TimeSpan.FromHours(1));
        await allowed.CreateVerifiedWebhookAsync(request, "first", (_, _, _) => ValueTask.CompletedTask);
        var rotated = await allowed.CreateVerifiedWebhookAsync(request, "second", (_, _, _) => ValueTask.CompletedTask);
        await Should.ThrowAsync<UnauthorizedAccessException>(async () =>
            await denied.CreateVerifiedWebhookAsync(request, "third", (_, _, _) => ValueTask.CompletedTask));
        (await store.FindByIdAsync(rotated.Id)).ShouldBe(rotated);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Direct_refresh_cannot_change_verified_records(bool suspended, bool expired)
    {
        var clock = new TestClock(DateTimeOffset.UtcNow);
        var store = new InMemoryEventSubscriptionStore();
        var service = CreateService(store, clock, authorized: true);
        using var document = JsonDocument.Parse("{}");
        var request = new CreateEventSubscriptionRequest("owner", new Uri("https://hooks.example/events"), "event", document.RootElement, TimeSpan.FromHours(1));
        var first = await service.CreateVerifiedWebhookAsync(request, "key", (_, _, _) => ValueTask.CompletedTask);
        var stored = await store.UpsertAsync(first with { Suspended = suspended });
        clock.UtcNow = expired ? first.ExpiresAt : clock.UtcNow.AddMinutes(1);

        await Should.ThrowAsync<InvalidOperationException>(async () => await service.CreateOrRefreshAsync(request));
        (await store.FindByIdentityAsync(first.Identity)).ShouldBe(stored);
        if (expired)
        {
            var replacement = await service.CreateVerifiedWebhookAsync(request, "key", (_, _, _) => ValueTask.CompletedTask);
            replacement.WebhookActivationId.ShouldNotBe(first.WebhookActivationId);
        }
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
