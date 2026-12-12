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

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

public enum EventDeliveryFailureKind
{
    None,
    AuthorizationRevoked,
    PayloadTooLarge,
    CallbackRejected,
    ConnectionRefused,
    Timeout,
    TlsError,
    Http4xx,
    Http5xx,
    ChallengeFailed,
    Unknown,
    SubscriptionExpired,

    /// <summary>The subscription is suspended. Do not retry this delivery.</summary>
    SubscriptionSuspended,
    Http3xx,
    EventNameMismatch,
}

public sealed record EventDeliveryResult(bool Succeeded, bool Retryable, EventDeliveryFailureKind FailureKind, int? StatusCode = null)
{
    public static EventDeliveryResult Success { get; } = new(true, false, EventDeliveryFailureKind.None);
    public TimeSpan? RetryAfter { get; init; }
}

/// <summary>Reason a selected subscription stopped processing an event.</summary>
public enum WebhookDeliveryStatus
{
    Delivered,
    PermanentFailure,
    AttemptsExhausted,
    DeliveryAgeExceeded,
    Removed,
    Replaced,
    Suspended,
    Expired,
}

/// <summary>One terminal result. LastAttempt is null when no attempt was made.</summary>
public sealed record WebhookDeliveryOutcome(
    string SubscriptionId, string MessageId, WebhookDeliveryStatus Status, int Attempts, EventDeliveryResult? LastAttempt);

public interface IEventWebhookDeliveryClient
{
    ValueTask<EventDeliveryResult> DeliverAsync(EventSubscription subscription, EventEnvelope envelope, CancellationToken cancellationToken = default);

    /// <summary>Delivers one attempt with a message identifier shared across retries.</summary>
    ValueTask<EventDeliveryResult> DeliverAsync(
        EventSubscription subscription, EventEnvelope envelope, string messageId, CancellationToken cancellationToken) =>
        DeliverAsync(subscription, envelope, cancellationToken);
}
