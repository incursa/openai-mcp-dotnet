using System.Text.Json;
using Shouldly;

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class EventProtocolTests
{
    [Theory]
    [InlineData(EventCompatibilityProfile.Sep3415Beta, -32027)]
    [InlineData(EventCompatibilityProfile.OpenAiWebhook, -32015)]
    public void Callback_error_is_profile_specific(EventCompatibilityProfile profile, int expected) =>
        EventProtocolConstants.CallbackEndpointError(profile).ShouldBe(expected);

    [Fact]
    public void Advertised_capability_is_webhook_only()
    {
        var json = JsonSerializer.Serialize(new EventCapability(new WebhookEventCapability()));

        json.ShouldContain("\"webhook\"");
        json.ShouldNotContain("poll", Case.Insensitive);
        json.ShouldNotContain("stream", Case.Insensitive);
    }

    [Fact]
    public void Event_envelope_uses_stable_wire_names()
    {
        using var data = JsonDocument.Parse("{\"id\":7}");
        var json = JsonSerializer.Serialize(new EventEnvelope("evt_1", "task.updated", DateTimeOffset.UnixEpoch, data.RootElement, "cursor-2"));

        json.ShouldContain("\"eventId\":\"evt_1\"");
        json.ShouldContain("\"event\":\"task.updated\"");
        json.ShouldContain("\"cursor\":\"cursor-2\"");
        json.ShouldNotContain("truncated");
    }
}
