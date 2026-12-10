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
}

public sealed record EventDeliveryResult(bool Succeeded, bool Retryable, EventDeliveryFailureKind FailureKind, int? StatusCode = null)
{
    public static EventDeliveryResult Success { get; } = new(true, false, EventDeliveryFailureKind.None);
    public TimeSpan? RetryAfter { get; init; }
}

public interface IEventWebhookDeliveryClient
{
    ValueTask<EventDeliveryResult> DeliverAsync(EventSubscription subscription, EventEnvelope envelope, CancellationToken cancellationToken = default);

    /// <summary>Delivers one attempt with a message identifier shared across retries.</summary>
    ValueTask<EventDeliveryResult> DeliverAsync(
        EventSubscription subscription, EventEnvelope envelope, string messageId, CancellationToken cancellationToken) =>
        DeliverAsync(subscription, envelope, cancellationToken);
}
