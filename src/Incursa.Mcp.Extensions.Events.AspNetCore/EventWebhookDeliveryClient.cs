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
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Delivers signed events after authorization and destination revalidation.</summary>
public sealed class EventWebhookDeliveryClient : IEventWebhookDeliveryClient
{
    private static readonly Meter Meter = new("Incursa.Mcp.Extensions.Events", "1.0.0");
    private static readonly Counter<long> AttemptCounter = Meter.CreateCounter<long>("mcp.events.webhook.attempts");
    private static readonly Histogram<double> Latency = Meter.CreateHistogram<double>("mcp.events.webhook.duration", "ms");
    private readonly ICallbackEndpointValidator endpointValidator;
    private readonly IEventAuthorizationService authorization;
    private readonly IEventSecretProtector secretProtector;
    private readonly IEventClock clock;
    private readonly StandardWebhookSigner signer;
    private readonly McpEventOptions options;
    private readonly ILogger<EventWebhookDeliveryClient> logger;

    public EventWebhookDeliveryClient(
        ICallbackEndpointValidator endpointValidator,
        IEventAuthorizationService authorization,
        IEventSecretProtector secretProtector,
        IEventClock clock,
        StandardWebhookSigner signer,
        IOptions<McpEventOptions> options,
        ILogger<EventWebhookDeliveryClient> logger)
    {
        this.endpointValidator = endpointValidator;
        this.authorization = authorization;
        this.secretProtector = secretProtector;
        this.clock = clock;
        this.signer = signer;
        this.options = options.Value;
        this.logger = logger;
    }

    public ValueTask<EventDeliveryResult> DeliverAsync(EventSubscription subscription, EventEnvelope envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(envelope);
        var messageId = subscription.WebhookActivationId is not null ? $"msg_{Guid.NewGuid():N}" : envelope.EventId;
        return DeliverAsync(subscription, envelope, messageId, cancellationToken);
    }

    public async ValueTask<EventDeliveryResult> DeliverAsync(
        EventSubscription subscription, EventEnvelope envelope, string messageId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(envelope);
        var started = Stopwatch.GetTimestamp();
        AttemptCounter.Add(1, new KeyValuePair<string, object?>("event.name", subscription.EventName));
        try
        {
            if (subscription.Suspended)
            {
                return new(false, false, EventDeliveryFailureKind.SubscriptionSuspended);
            }

            if (subscription.ExpiresAt <= clock.UtcNow)
            {
                return new(false, false, EventDeliveryFailureKind.SubscriptionExpired);
            }

            if (!StringComparer.Ordinal.Equals(subscription.EventName, envelope.EventName))
            {
                return new(false, false, EventDeliveryFailureKind.EventNameMismatch);
            }

            if (!await authorization.CanDeliverAsync(subscription, cancellationToken).ConfigureAwait(false))
            {
                return new(false, false, EventDeliveryFailureKind.AuthorizationRevoked);
            }

            var body = subscription.WebhookActivationId is not null
                ? JsonSerializer.SerializeToUtf8Bytes(new
                {
                    eventId = envelope.EventId,
                    name = envelope.EventName,
                    timestamp = envelope.CreatedAt,
                    data = envelope.Data,
                    cursor = (string?)null,
                })
                : JsonSerializer.SerializeToUtf8Bytes(envelope);
            if (body.Length > options.MaximumPayloadBytes)
            {
                return new(false, false, EventDeliveryFailureKind.PayloadTooLarge, (int)HttpStatusCode.RequestEntityTooLarge);
            }

            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var validationStarted = Stopwatch.GetTimestamp();
            budget.CancelAfter(options.CallbackTimeout);
            ValidatedCallbackEndpoint endpoint;
            try
            {
                endpoint = await endpointValidator.ValidateAsync(subscription.CallbackUrl, budget.Token).ConfigureAwait(false);
            }
            catch (CallbackEndpointException)
            {
                budget.Token.ThrowIfCancellationRequested();
                return new(false, false, EventDeliveryFailureKind.CallbackRejected);
            }

            // A synchronous validator may return before a delayed timer callback runs.
            budget.Token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(validationStarted) >= options.CallbackTimeout)
            {
                return new(false, true, EventDeliveryFailureKind.Timeout);
            }

            // Authorization and callback validation can outlast the subscription.
            var now = clock.UtcNow;
            if (subscription.ExpiresAt <= now)
            {
                return new(false, false, EventDeliveryFailureKind.SubscriptionExpired);
            }

            var current = secretProtector.Unprotect(subscription.ProtectedSecret);
            var previous = subscription.PreviousProtectedSecret is not null && subscription.PreviousSecretExpiresAt > clock.UtcNow
                ? secretProtector.Unprotect(subscription.PreviousProtectedSecret)
                : null;

            // A key provider can block. Use the signing instant for both lifetime checks.
            budget.Token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(validationStarted) >= options.CallbackTimeout)
            {
                return new(false, true, EventDeliveryFailureKind.Timeout);
            }

            now = clock.UtcNow;
            if (subscription.ExpiresAt <= now)
            {
                return new(false, false, EventDeliveryFailureKind.SubscriptionExpired);
            }

            var headers = previous is not null && subscription.PreviousSecretExpiresAt > now
                ? signer.Sign(messageId, now, body, current, previous)
                : signer.Sign(messageId, now, body, current);
            using var client = PinnedWebhookHttpClient.Create(endpoint, Timeout.InfiniteTimeSpan);
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Uri)
            {
                Content = new ByteArrayContent(body),
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.TryAddWithoutValidation("webhook-id", headers.Id);
            request.Headers.TryAddWithoutValidation("webhook-timestamp", headers.Timestamp);
            request.Headers.TryAddWithoutValidation("webhook-signature", headers.Signature);
            request.Headers.TryAddWithoutValidation(EventProtocolConstants.SubscriptionIdHeader, subscription.Id);

            // Signing and request construction can consume the last part of the subscription lifetime.
            budget.Token.ThrowIfCancellationRequested();
            if (subscription.ExpiresAt <= clock.UtcNow)
            {
                return new(false, false, EventDeliveryFailureKind.SubscriptionExpired);
            }

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            if (status is >= 200 and < 300)
            {
                return EventDeliveryResult.Success;
            }

            if (status is 425 or 429 or (>= 500 and < 600))
            {
                var retryAfter = response.Headers.RetryAfter;
                return new(false, true, status < 500 ? EventDeliveryFailureKind.Http4xx : EventDeliveryFailureKind.Http5xx, status)
                {
                    RetryAfter = retryAfter?.Delta ?? retryAfter?.Date - clock.UtcNow,
                };
            }

            var kind = status switch
            {
                >= 300 and < 400 => EventDeliveryFailureKind.Http3xx,
                >= 400 and < 500 => EventDeliveryFailureKind.Http4xx,
                _ => EventDeliveryFailureKind.Unknown,
            };
            return new(false, false, kind, status);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(false, true, EventDeliveryFailureKind.Timeout);
        }
        catch (HttpRequestException exception) when (exception.InnerException is AuthenticationException)
        {
            logger.LogWarning("MCP event webhook TLS negotiation failed for subscription {SubscriptionId}.", subscription.Id);
            return new(false, true, EventDeliveryFailureKind.TlsError);
        }
        catch (HttpRequestException exception) when (exception.InnerException is SocketException)
        {
            return new(false, true, EventDeliveryFailureKind.ConnectionRefused);
        }
        catch (HttpRequestException)
        {
            return new(false, true, EventDeliveryFailureKind.Unknown);
        }
        finally
        {
            Latency.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    public static TimeSpan GetRetryDelay(int attempt, TimeSpan? retryAfter = null)
    {
        if (retryAfter is { } explicitDelay && explicitDelay > TimeSpan.Zero)
        {
            return explicitDelay > TimeSpan.FromHours(1) ? TimeSpan.FromHours(1) : explicitDelay;
        }

        var cappedAttempt = Math.Clamp(attempt, 0, 12);
        var maximumSeconds = Math.Min(Math.Pow(2, cappedAttempt), 3600);
        return TimeSpan.FromMilliseconds(Random.Shared.NextDouble() * maximumSeconds * 1000);
    }
}
