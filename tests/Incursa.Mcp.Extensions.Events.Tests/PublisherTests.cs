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

using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class PublisherTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly EventEnvelope Envelope = new("event", "update", Now, JsonSerializer.SerializeToElement(new { }));

    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(4, true)]
    public async Task Concurrent_publications_share_the_attempt_limit(int limit, bool cancel)
    {
        var store = await SeedAsync(100);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var full = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var active = 0;
        var calls = 0;
        var exceeded = 0;
        var client = new Script(async (_, _, token) =>
        {
            Interlocked.Increment(ref calls);
            var current = Interlocked.Increment(ref active);
            if (current > limit)
            {
                Interlocked.Exchange(ref exceeded, 1);
            }

            if (current == limit)
            {
                full.TrySetResult();
            }

            try
            {
                await release.Task.WaitAsync(token);
                return EventDeliveryResult.Success;
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        });
        var publisher = new EventWebhookPublisher(store, client, new Clock(), Options.Create(new McpEventOptions { MaximumConcurrentDeliveries = limit }));
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var all = Task.WhenAll(publisher.PublishAsync(Envelope, _ => true, stop.Token), publisher.PublishAsync(Envelope, _ => true, stop.Token));
        await full.Task.WaitAsync(stop.Token);
        if (cancel)
        {
            stop.Cancel();
            await Should.ThrowAsync<OperationCanceledException>(() => all.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        else
        {
            release.SetResult();
            await all;
            calls.ShouldBe(200);
        }

        exceeded.ShouldBe(0);
        active.ShouldBe(0);
    }

    [Fact]
    public async Task Mixed_recipients_return_one_safe_terminal_outcome_each()
    {
        var store = await SeedAsync(5);
        var ids = new ConcurrentDictionary<string, string>();
        var client = new Script(async (subscription, message, token) =>
        {
            var first = ids.TryAdd(subscription.Id, message);
            message.ShouldBe(ids[subscription.Id]);
            if (subscription.Id == "sub_0" || (subscription.Id == "sub_1" && !first))
            {
                return EventDeliveryResult.Success;
            }

            if (subscription.Id == "sub_2")
            {
                return new EventDeliveryResult(false, false, EventDeliveryFailureKind.Http4xx, 400);
            }

            if (subscription.Id == "sub_3")
            {
                await store.DeleteAsync(subscription.Id, subscription.PrincipalId, token);
            }

            return new EventDeliveryResult(false, true, EventDeliveryFailureKind.Http5xx, 503) { RetryAfter = TimeSpan.FromMilliseconds(1) };
        });
        var options = Options.Create(new McpEventOptions { MaximumDeliveryAttempts = 2 });
        var publisher = new EventWebhookPublisher(store, client, new Clock(), options);
        var results = await publisher.PublishWithResultsAsync(Envelope, _ => true);
        results.Select(r => r.Status).ShouldBe(new[]
        {
            WebhookDeliveryStatus.Delivered, WebhookDeliveryStatus.Delivered, WebhookDeliveryStatus.PermanentFailure,
            WebhookDeliveryStatus.Removed, WebhookDeliveryStatus.AttemptsExhausted,
        });
        results.Select(r => r.Attempts).ShouldBe(new[] { 1, 2, 1, 1, 2 });
        results[2].LastAttempt!.StatusCode.ShouldBe(400);
        results[4].LastAttempt!.StatusCode.ShouldBe(503);
        results.ShouldAllBe(r => ids[r.SubscriptionId] == r.MessageId);
        JsonSerializer.Serialize(results).ShouldNotContain("secret");
    }

    private static async Task<InMemoryEventSubscriptionStore> SeedAsync(int count)
    {
        var store = new InMemoryEventSubscriptionStore();
        for (var index = 0; index < count; index++)
        {
            var id = $"sub_{index}";
            await store.UpsertAsync(new EventSubscription(id, id, "owner", new Uri("https://example.org/"), Envelope.EventName,
                Envelope.Data, Now, Now.AddHours(1), "secret") { WebhookActivationId = Guid.NewGuid() });
        }

        return store;
    }

    private sealed class Clock : IEventClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class Script(Func<EventSubscription, string, CancellationToken, ValueTask<EventDeliveryResult>> send) : IEventWebhookDeliveryClient
    {
        public ValueTask<EventDeliveryResult> DeliverAsync(EventSubscription subscription, EventEnvelope envelope, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask<EventDeliveryResult> DeliverAsync(EventSubscription subscription, EventEnvelope envelope, string messageId, CancellationToken cancellationToken) =>
            send(subscription, messageId, cancellationToken);
    }
}
