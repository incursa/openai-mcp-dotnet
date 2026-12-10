namespace Incursa.Mcp.Extensions.Events;

/// <summary>Stable MCP Events protocol names and profile-specific error codes.</summary>
public static class EventProtocolConstants
{
    /// <summary>The SEP-3415 extension identifier.</summary>
    public const string ExtensionId = "io.modelcontextprotocol/events";
    /// <summary>The event catalog method.</summary>
    public const string ListMethod = "events/list";
    /// <summary>The subscription creation method.</summary>
    public const string SubscribeMethod = "events/subscribe";
    /// <summary>The subscription cancellation method.</summary>
    public const string UnsubscribeMethod = "events/unsubscribe";
    /// <summary>The webhook header carrying the server-issued subscription identifier.</summary>
    public const string SubscriptionIdHeader = "X-MCP-Subscription-Id";
    /// <summary>The catalog-change notification.</summary>
    public const string ListChangedNotification = "notifications/events/list_changed";

    /// <summary>Returns the callback error code for the selected profile.</summary>
    public static int CallbackEndpointError(EventCompatibilityProfile profile) =>
        profile == EventCompatibilityProfile.Sep3415Beta ? -32027 : -32015;
}
