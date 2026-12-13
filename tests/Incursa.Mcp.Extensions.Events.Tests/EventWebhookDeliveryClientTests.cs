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
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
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

    [Theory]
    [InlineData(204, EventDeliveryFailureKind.None, false)]
    [InlineData(307, EventDeliveryFailureKind.Http3xx, false)]
    [InlineData(400, EventDeliveryFailureKind.Http4xx, false)]
    [InlineData(425, EventDeliveryFailureKind.Http4xx, true)]
    [InlineData(429, EventDeliveryFailureKind.Http4xx, true)]
    [InlineData(500, EventDeliveryFailureKind.Http5xx, true)]
    [InlineData(503, EventDeliveryFailureKind.Http5xx, true)]
    public async Task Response_class_and_retry_policy_are_independent(int status, EventDeliveryFailureKind failure, bool retry)
    {
        var calls = 0;
        await using var app = await ListenAsync(context =>
        {
            Interlocked.Increment(ref calls);
            context.Response.Headers.Location = "/redirect";
            context.Response.Headers.RetryAfter = "3";
            context.Response.StatusCode = status;
            return Task.CompletedTask;
        });
        var subscription = CreateSubscription(true, Now.AddHours(1)) with { CallbackUrl = new Uri(app.Urls.Single()) };
        var client = CreateClient(new TestClock(), new TestEndpointValidator(), new SigningProtector());
        var result = await client.DeliverAsync(subscription, Envelope, TestContext.Current.CancellationToken);

        result.Succeeded.ShouldBe(status == 204);
        result.StatusCode.ShouldBe(status == 204 ? (int?)null : status);
        result.FailureKind.ShouldBe(failure);
        result.Retryable.ShouldBe(retry);
        result.RetryAfter.ShouldBe(retry ? TimeSpan.FromSeconds(3) : (TimeSpan?)null);
        calls.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_exact_event_names_reach_the_receiver(bool verified)
    {
        var calls = 0;
        await using var app = await ListenAsync(async context =>
        {
            using var body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            body.RootElement.GetProperty(verified ? "name" : "event").GetString().ShouldBe(Envelope.EventName);
            Interlocked.Increment(ref calls);
        });
        var subscription = CreateSubscription(verified, Now.AddHours(1)) with { CallbackUrl = new Uri(app.Urls.Single()) };
        var validator = new TestEndpointValidator();
        var client = CreateClient(new TestClock(), validator);
        var expected = new EventDeliveryResult(false, false, EventDeliveryFailureKind.EventNameMismatch);
        foreach (var name in new[] { "task.created", "Task.updated" })
        {
            var other = Envelope with { EventName = name };
            (await client.DeliverAsync(subscription, other)).ShouldBe(expected);
            (await client.DeliverAsync(subscription, other, "msg_1", CancellationToken.None)).ShouldBe(expected);
        }

        validator.Called.ShouldBeFalse();
        calls.ShouldBe(0);
        client = CreateClient(new TestClock(), validator, new SigningProtector());
        (await client.DeliverAsync(subscription, Envelope)).Succeeded.ShouldBeTrue();
        (await client.DeliverAsync(subscription, Envelope, "msg_1", CancellationToken.None)).Succeeded.ShouldBeTrue();
        calls.ShouldBe(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Validation_observes_attempt_timeout_and_caller_cancellation(bool cancel)
    {
        using var caller = new CancellationTokenSource();
        var validator = new SlowValidator(Timeout.InfiniteTimeSpan);
        var options = new McpEventOptions { CallbackTimeout = TimeSpan.FromMilliseconds(cancel ? 10000 : 100) };
        var client = CreateClient(new TestClock(), validator, options: options);
        var pending = client.DeliverAsync(CreateSubscription(true, Now.AddHours(1)), Envelope, caller.Token).AsTask();
        if (cancel)
        {
            caller.Cancel();
            await Should.ThrowAsync<OperationCanceledException>(() => pending);
        }
        else
        {
            (await pending.WaitAsync(TimeSpan.FromSeconds(5))).ShouldBe(new EventDeliveryResult(false, true, EventDeliveryFailureKind.Timeout));
        }

        validator.AttemptToken.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public async Task Response_wait_uses_the_remaining_validation_budget()
    {
        var received = false;
        await using var app = await ListenAsync(async context =>
        {
            received = true;
            await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
        });
        var subscription = CreateSubscription(true, Now.AddHours(1)) with { CallbackUrl = new Uri(app.Urls.Single()) };
        var validator = new SlowValidator(TimeSpan.FromMilliseconds(200));
        var options = new McpEventOptions { CallbackTimeout = TimeSpan.FromSeconds(2) };
        var client = CreateClient(new TestClock(), validator, new SigningProtector(), options);
        var result = await client.DeliverAsync(subscription, Envelope, TestContext.Current.CancellationToken);
        result.ShouldBe(new EventDeliveryResult(false, true, EventDeliveryFailureKind.Timeout));
        received.ShouldBeTrue();
        validator.AttemptToken.IsCancellationRequested.ShouldBeTrue();
    }

    private sealed class SlowValidator(TimeSpan delay) : ICallbackEndpointValidator
    {
        public CancellationToken AttemptToken { get; private set; }

        public async ValueTask<ValidatedCallbackEndpoint> ValidateAsync(Uri callbackUrl, CancellationToken cancellationToken = default)
        {
            AttemptToken = cancellationToken;
            await Task.Delay(delay, cancellationToken);
            return new ValidatedCallbackEndpoint(callbackUrl, IPAddress.Loopback);
        }
    }

    private static async Task<WebApplication> ListenAsync(RequestDelegate handler)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        app.Run(handler);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    [Fact]
    public async Task A_subscription_can_expire_while_reading_the_signing_key()
    {
        var clock = new TestClock();
        var subscription = CreateSubscription(true, Now.AddTicks(1));
        var protector = new SigningProtector(() => clock.UtcNow = subscription.ExpiresAt);
        var client = CreateClient(clock, new TestEndpointValidator(), protector);
        var result = await client.DeliverAsync(subscription, Envelope);
        result.ShouldBe(new EventDeliveryResult(false, false, EventDeliveryFailureKind.SubscriptionExpired));
    }

    [Fact]
    public async Task A_previous_key_that_expires_during_unprotection_is_not_used()
    {
        var clock = new TestClock();
        var signatures = 0;
        await using var app = await ListenAsync(context =>
        {
            signatures = context.Request.Headers["webhook-signature"].ToString().Split(' ').Length;
            return Task.CompletedTask;
        });
        var subscription = CreateSubscription(true, Now.AddHours(1)) with
        {
            CallbackUrl = new Uri(app.Urls.Single()),
            PreviousProtectedSecret = "previous",
            PreviousSecretExpiresAt = Now.AddTicks(2),
        };
        var client = CreateClient(clock, new TestEndpointValidator(), new SigningProtector(() => clock.UtcNow = clock.UtcNow.AddTicks(1)));
        (await client.DeliverAsync(subscription, Envelope)).Succeeded.ShouldBeTrue();
        clock.UtcNow.ShouldBe(Now.AddTicks(2));
        signatures.ShouldBe(1);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Expiry_after_signing_stops_the_http_request(bool verified, bool explicitId)
    {
        var requests = 0;
        await using var app = await ListenAsync(_ =>
        {
            Interlocked.Increment(ref requests);
            return Task.CompletedTask;
        });
        var subscription = CreateSubscription(verified, Now.AddTicks(1)) with { CallbackUrl = new Uri(app.Urls.Single()) };
        var clock = new SigningClock();
        var protector = new SigningProtector(() => clock.KeyRead = true);
        var client = CreateClient(clock, new TestEndpointValidator(), protector);
        var result = explicitId
            ? await client.DeliverAsync(subscription, Envelope, "msg_1", TestContext.Current.CancellationToken)
            : await client.DeliverAsync(subscription, Envelope, TestContext.Current.CancellationToken);

        result.ShouldBe(new EventDeliveryResult(false, false, EventDeliveryFailureKind.SubscriptionExpired));
        requests.ShouldBe(0);
    }

    private sealed class SigningClock : IEventClock
    {
        private bool timestampIssued;

        public bool KeyRead { get; set; }

        public DateTimeOffset UtcNow
        {
            get
            {
                var now = timestampIssued ? Now.AddTicks(1) : Now;
                timestampIssued = KeyRead;
                return now;
            }
        }
    }

    private sealed class SigningProtector(Action? onRead = null) : IEventSecretProtector
    {
        public string Protect(string secret) => throw new NotSupportedException();

        public string Unprotect(string protectedSecret)
        {
            onRead?.Invoke();
            var key = new byte[32];
            key[0] = protectedSecret == "previous" ? (byte)1 : (byte)2;
            return "whsec_" + Convert.ToBase64String(key);
        }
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

    private static EventWebhookDeliveryClient CreateClient(IEventClock clock, ICallbackEndpointValidator validator, IEventSecretProtector? protector = null, McpEventOptions? options = null) =>
        new(
            validator,
            new TestAuthorization(),
            protector ?? new TestProtector(),
            clock,
            new StandardWebhookSigner(),
            Options.Create(options ?? new McpEventOptions()),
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
