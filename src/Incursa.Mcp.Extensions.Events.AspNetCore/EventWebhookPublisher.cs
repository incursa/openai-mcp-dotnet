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

using System.Diagnostics;
using System.Runtime.ExceptionServices;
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
        var retries = new PriorityQueue<Recipient, TimeSpan>();
        var elapsed = Stopwatch.StartNew();
        var next = 0;
        ExceptionDispatchInfo? failure = null;

        // Reserve workers for attempts, never for a particular recipient's entire retry lifetime.
        var workers = Math.Min(subscriptions.Count, parallel.MaxDegreeOfParallelism);
        await Parallel.ForAsync(0, workers, parallel, async (_, token) =>
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                Recipient recipient;
                TimeSpan due;
                lock (retries)
                {
                    if (next < subscriptions.Count)
                    {
                        recipient = new Recipient(next++, $"msg_{Guid.NewGuid():N}", 0, null);
                        due = TimeSpan.Zero;
                    }
                    else if (!retries.TryDequeue(out recipient, out due))
                    {
                        return;
                    }
                }

                var remaining = due - elapsed.Elapsed;
                if (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining, token).ConfigureAwait(false);
                }

                var subscription = subscriptions[recipient.Index];
                try
                {
                    var outcome = await AttemptAsync(subscription.Id, subscription.ActivationId, envelope, deadline, recipient, token).ConfigureAwait(false);
                    if (outcome.Status is { } status)
                    {
                        outcomes[recipient.Index] = new(subscription.Id, recipient.MessageId, status, outcome.Attempts, outcome.LastAttempt);
                    }
                    else
                    {
                        var retry = recipient with { Attempts = outcome.Attempts, LastAttempt = outcome.LastAttempt };
                        lock (retries)
                        {
                            retries.Enqueue(retry, elapsed.Elapsed + outcome.RetryDelay);
                        }
                    }
                }
                catch (Exception error) when (!token.IsCancellationRequested)
                {
                    // Preserve PublishAsync's wait-for-all behavior if a store or a custom client throws.
                    Interlocked.CompareExchange(ref failure, ExceptionDispatchInfo.Capture(error), null);
                }
            }
        }).ConfigureAwait(false);
        failure?.Throw();
        return outcomes;
    }

    private async Task<AttemptResult> AttemptAsync(
        string subscriptionId, Guid activationId, EventEnvelope envelope, DateTimeOffset deadline, Recipient recipient, CancellationToken cancellationToken)
    {
        var messageId = recipient.MessageId;
        var result = recipient.LastAttempt;
        var count = recipient.Attempts;
        AttemptResult Finish(WebhookDeliveryStatus status) => new(status, count, result);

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

        return new(null, count, result, delay);
    }

    private readonly record struct AttemptResult(WebhookDeliveryStatus? Status, int Attempts, EventDeliveryResult? LastAttempt, TimeSpan RetryDelay = default);

    private readonly record struct Recipient(int Index, string MessageId, int Attempts, EventDeliveryResult? LastAttempt);
}
