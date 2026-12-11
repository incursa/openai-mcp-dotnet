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

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class EventWebhookDeliveryClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly EventEnvelope Envelope = new("evt_1", "task.updated", Now, JsonSerializer.SerializeToElement(new { }));

    [Theory]
    [InlineData(false, -1, false, EventDeliveryFailureKind.SubscriptionExpired)]
    [InlineData(true, -1, false, EventDeliveryFailureKind.SubscriptionExpired)]
    [InlineData(false, 0, false, EventDeliveryFailureKind.SubscriptionExpired)]
    [InlineData(true, 0, false, EventDeliveryFailureKind.SubscriptionExpired)]
    [InlineData(false, 1, true, EventDeliveryFailureKind.SubscriptionSuspended)]
    [InlineData(true, 1, true, EventDeliveryFailureKind.SubscriptionSuspended)]
    public async Task Both_overloads_reject_inactive_subscriptions_before_callback_validation(
        bool verified, int ticksUntilExpiry, bool suspended, EventDeliveryFailureKind failure)
    {
        var subscription = CreateSubscription(verified, Now.AddTicks(ticksUntilExpiry)) with { Suspended = suspended };
        var validator = new TestEndpointValidator();
        var client = CreateClient(new TestClock(), validator);
        var expected = new EventDeliveryResult(false, false, failure);

        (await client.DeliverAsync(subscription, Envelope)).ShouldBe(expected);
        (await client.DeliverAsync(subscription, Envelope, "msg_1", CancellationToken.None)).ShouldBe(expected);
        validator.Called.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expiry_during_callback_validation_stops_delivery_before_secret_access(bool verified)
    {
        var subscription = CreateSubscription(verified, Now.AddTicks(1));
        var clock = new TestClock();
        var client = CreateClient(clock, new TestEndpointValidator(() => clock.UtcNow = subscription.ExpiresAt));

        var result = await client.DeliverAsync(subscription, Envelope);

        result.ShouldBe(new EventDeliveryResult(false, false, EventDeliveryFailureKind.SubscriptionExpired));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Both_overloads_reach_secret_access_one_tick_before_expiry(bool verified)
    {
        var subscription = CreateSubscription(verified, Now.AddTicks(1));
        var client = CreateClient(new TestClock(), new TestEndpointValidator());

        await Should.ThrowAsync<SecretAccessException>(async () => await client.DeliverAsync(subscription, Envelope));
        await Should.ThrowAsync<SecretAccessException>(async () => await client.DeliverAsync(subscription, Envelope, "msg_1", CancellationToken.None));
    }

    private static EventSubscription CreateSubscription(bool verified, DateTimeOffset expiresAt) =>
        new(
            "sub_1",
            "identity",
            "owner",
            new Uri("https://hooks.example/events"),
            Envelope.EventName,
            Envelope.Data,
            Now.AddHours(-1),
            expiresAt,
            "protected")
        {
            WebhookActivationId = verified ? Guid.NewGuid() : null,
        };

    private static EventWebhookDeliveryClient CreateClient(IEventClock clock, ICallbackEndpointValidator validator) =>
        new(
            validator,
            new TestAuthorization(),
            new TestProtector(),
            clock,
            new StandardWebhookSigner(),
            Options.Create(new McpEventOptions()),
            NullLogger<EventWebhookDeliveryClient>.Instance);

    private sealed class TestClock : IEventClock
    {
        public DateTimeOffset UtcNow { get; set; } = Now;
    }

    private sealed class TestAuthorization : IEventAuthorizationService
    {
        public ValueTask<bool> CanSubscribeAsync(string principalId, string eventName, Uri callbackUrl, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(true);

        public ValueTask<bool> CanDeliverAsync(EventSubscription subscription, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(true);
    }

    private sealed class TestEndpointValidator(Action? onValidate = null) : ICallbackEndpointValidator
    {
        public bool Called { get; private set; }

        public ValueTask<ValidatedCallbackEndpoint> ValidateAsync(Uri callbackUrl, CancellationToken cancellationToken = default)
        {
            Called = true;
            onValidate?.Invoke();
            return ValueTask.FromResult(new ValidatedCallbackEndpoint(callbackUrl, IPAddress.Loopback));
        }
    }

    private sealed class TestProtector : IEventSecretProtector
    {
        public string Protect(string secret) => throw new NotSupportedException();

        public string Unprotect(string protectedSecret) => throw new SecretAccessException();
    }

    private sealed class SecretAccessException : Exception;
}
