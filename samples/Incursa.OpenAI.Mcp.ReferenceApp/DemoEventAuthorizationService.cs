using Incursa.Mcp.Extensions.Events;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

/// <summary>Restricts subscriptions to the synthetic event and callers with its scope.</summary>
internal sealed class DemoEventAuthorizationService(IHttpContextAccessor httpContextAccessor) : IEventAuthorizationService
{
    public ValueTask<bool> CanSubscribeAsync(
        string principalId,
        string eventName,
        Uri callbackUrl,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool allowed = !string.IsNullOrWhiteSpace(principalId)
            && eventName == ReferenceEvent.Name
            && httpContextAccessor.HttpContext?.User.HasClaim("scope", "reference.events") == true;
        return ValueTask.FromResult(allowed);
    }

    public ValueTask<bool> CanDeliverAsync(
        EventSubscription subscription,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool allowed = subscription.EventName == ReferenceEvent.Name;
        return ValueTask.FromResult(allowed);
    }
}
