namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Security and reliability limits for webhook subscriptions and delivery.</summary>
public sealed class McpEventOptions
{
    public const string SectionName = "McpEvents";

    public TimeSpan MaximumSubscriptionTtl { get; set; } = TimeSpan.FromDays(30);
    public TimeSpan CallbackTimeout { get; set; } = TimeSpan.FromSeconds(15);
    public TimeSpan ChallengeTtl { get; set; } = TimeSpan.FromMinutes(2);
    public int MaximumPayloadBytes { get; set; } = 256 * 1024;
    public int MaximumDeliveryAttempts { get; set; } = 10;
    public TimeSpan MaximumDeliveryAge { get; set; } = TimeSpan.FromHours(24);
}
