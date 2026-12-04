using Incursa.Mcp.Extensions.Events;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

/// <summary>Restricts the reference event catalog to its synthetic event names and HTTPS callbacks.</summary>
internal sealed class DemoEventAuthorizationService : IEventAuthorizationService
{
    private static readonly HashSet<string> AllowedEvents = new(StringComparer.Ordinal)
    {
        "project.updated",
        "task.completed",
    };

    public ValueTask<bool> CanSubscribeAsync(
        string principalId,
        string eventName,
        Uri callbackUrl,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool allowed = !string.IsNullOrWhiteSpace(principalId)
            && AllowedEvents.Contains(eventName)
            && callbackUrl.Scheme == Uri.UriSchemeHttps;
        return ValueTask.FromResult(allowed);
    }

    public ValueTask<bool> CanDeliverAsync(
        EventSubscription subscription,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool allowed = !subscription.Suspended && AllowedEvents.Contains(subscription.EventName);
        return ValueTask.FromResult(allowed);
    }
}
