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
using Microsoft.Extensions.Options;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Publishes live events to active, verified webhook subscriptions with bounded retries.</summary>
public sealed class EventWebhookPublisher(
    IEventSubscriptionStore store,
    IEventWebhookDeliveryClient delivery,
    IEventClock clock,
    IOptions<McpEventOptions> options)
{
    private readonly SemaphoreSlim attempts = new(options.Value.MaximumConcurrentDeliveries);

    /// <summary>Delivers an event to matching subscriptions and waits for delivery attempts to finish.</summary>
    /// <param name="envelope">The event, including a stable upstream identifier.</param>
    /// <param name="matches">Applies application-level recipient scope and subscription filters.</param>
    /// <param name="cancellationToken">Cancels pending attempts.</param>
    public async Task PublishAsync(
        EventEnvelope envelope, Func<EventSubscription, bool> matches, CancellationToken cancellationToken = default)
    {
        await PublishWithResultsAsync(envelope, matches, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Waits for fan-out and returns one outcome per selected subscription in selection order.</summary>
    public async Task<IReadOnlyList<WebhookDeliveryOutcome>> PublishWithResultsAsync(
        EventEnvelope envelope, Func<EventSubscription, bool> matches, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentException.ThrowIfNullOrWhiteSpace(envelope.EventId);
        ArgumentException.ThrowIfNullOrWhiteSpace(envelope.EventName);
        if (envelope.Data.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Event data must be a JSON object.", nameof(envelope));
        }

        var now = clock.UtcNow;
        await store.DeleteExpiredAsync(now, cancellationToken).ConfigureAwait(false);
        var subscriptions = new List<(string Id, Guid ActivationId)>();
        await foreach (var subscription in store.ListActiveAsync(now, cancellationToken).ConfigureAwait(false))
        {
            if (subscription.WebhookActivationId is { } activationId && subscription.EventName == envelope.EventName && matches(subscription))
            {
                subscriptions.Add((subscription.Id, activationId));
            }
        }

        var deadline = now.Add(options.Value.MaximumDeliveryAge);
        var parallel = new ParallelOptions
        {
            MaxDegreeOfParallelism = options.Value.MaximumConcurrentDeliveries,
            CancellationToken = cancellationToken,
        };
        var outcomes = new WebhookDeliveryOutcome[subscriptions.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, subscriptions.Count), parallel, async (index, token) =>
        {
            var subscription = subscriptions[index];
            outcomes[index] = await DeliverWithRetryAsync(subscription.Id, subscription.ActivationId, envelope, deadline, token).ConfigureAwait(false);
        }).ConfigureAwait(false);
        return outcomes;
    }

    private async Task<WebhookDeliveryOutcome> DeliverWithRetryAsync(
        string subscriptionId, Guid activationId, EventEnvelope envelope, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        var messageId = $"msg_{Guid.NewGuid():N}";
        EventDeliveryResult? result = null;
        var count = 0;
        WebhookDeliveryOutcome Finish(WebhookDeliveryStatus status) => new(subscriptionId, messageId, status, count, result);

        while (true)
        {
            EventSubscription? subscription;
            await attempts.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                subscription = await store.FindByIdAsync(subscriptionId, cancellationToken).ConfigureAwait(false);
                var now = clock.UtcNow;
                if (subscription is null)
                {
                    return Finish(WebhookDeliveryStatus.Removed);
                }

                if (subscription.WebhookActivationId != activationId)
                {
                    return Finish(WebhookDeliveryStatus.Replaced);
                }

                if (subscription.Suspended)
                {
                    return Finish(WebhookDeliveryStatus.Suspended);
                }

                if (subscription.ExpiresAt <= now || deadline <= now)
                {
                    return Finish(subscription.ExpiresAt <= deadline ? WebhookDeliveryStatus.Expired : WebhookDeliveryStatus.DeliveryAgeExceeded);
                }

                count++;
                result = await delivery.DeliverAsync(subscription, envelope, messageId, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                attempts.Release();
            }

            if (result.Succeeded || !result.Retryable)
            {
                return Finish(result.Succeeded ? WebhookDeliveryStatus.Delivered : WebhookDeliveryStatus.PermanentFailure);
            }

            if (count >= options.Value.MaximumDeliveryAttempts)
            {
                return Finish(WebhookDeliveryStatus.AttemptsExhausted);
            }

            var delay = EventWebhookDeliveryClient.GetRetryDelay(count, result.RetryAfter);
            var nextAttempt = clock.UtcNow.Add(delay);
            if (nextAttempt >= deadline || nextAttempt >= subscription.ExpiresAt)
            {
                return Finish(subscription.ExpiresAt <= deadline ? WebhookDeliveryStatus.Expired : WebhookDeliveryStatus.DeliveryAgeExceeded);
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
    }
}
