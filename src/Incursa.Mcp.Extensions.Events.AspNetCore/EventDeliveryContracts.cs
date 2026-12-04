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
}

public sealed record EventDeliveryResult(bool Succeeded, bool Retryable, EventDeliveryFailureKind FailureKind, int? StatusCode = null)
{
    public static EventDeliveryResult Success { get; } = new(true, false, EventDeliveryFailureKind.None);
}

public interface IEventWebhookDeliveryClient
{
    ValueTask<EventDeliveryResult> DeliverAsync(EventSubscription subscription, EventEnvelope envelope, CancellationToken cancellationToken = default);
}
