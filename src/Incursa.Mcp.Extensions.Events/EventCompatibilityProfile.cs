namespace Incursa.Mcp.Extensions.Events;

/// <summary>Controls wire-level differences between SEP-3415 Beta and OpenAI's webhook profile.</summary>
public enum EventCompatibilityProfile
{
    /// <summary>SEP-3415 Beta under the <c>io.modelcontextprotocol/events</c> extension identifier.</summary>
    Sep3415Beta,

    /// <summary>OpenAI's webhook-only compatibility profile, including legacy initialization.</summary>
    OpenAiWebhook,
}
