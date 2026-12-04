using System.Text.Json.Nodes;
using Shouldly;

namespace Incursa.OpenAI.Mcp.Extensions.Tests;

public sealed class CapabilityNegotiationTests
{
    [Theory]
    [InlineData("2026-07-28", true)]
    [InlineData("2027-01-01", true)]
    [InlineData("2025-11-25", false)]
    [InlineData(null, false)]
    [InlineData("invalid", false)]
    public void ModernProfileIsSelectedConservatively(string? version, bool expected)
    {
        OpenAiProtocolProfile.SupportsModernExtensions(version).ShouldBe(expected);
    }

    [Fact]
    public void LegacyCapabilitiesUseExperimentalContainer()
    {
        var capabilities = new OpenAiServerCapabilities()
            .AddMentions("projects.mentions")
            .ToCapabilities(OpenAiCapabilityPlacement.Experimental);

        capabilities["extensions"].ShouldBeNull();
        capabilities["experimental"]![OpenAiMcpConstants.MentionsCapability]!["searchTool"]!
            .GetValue<string>().ShouldBe("projects.mentions");
    }

    [Fact]
    public void ModernFormsRequireBothCapabilities()
    {
        var client = JsonNode.Parse("""
            {
              "elicitation":{"form":{}},
              "extensions":{"openai/elicitation":{"form":{}}}
            }
            """)!.AsObject();

        OpenAiClientCapabilityReader.SupportsModernFormElicitation(client).ShouldBeTrue();
        client["elicitation"] = new JsonObject();
        OpenAiClientCapabilityReader.SupportsModernFormElicitation(client).ShouldBeFalse();
    }

    [Fact]
    public void ModernRequestRejectsClientWithoutOpenAiFormCapability()
    {
        var coreOnly = JsonNode.Parse("""{"elicitation":{"form":{}}}""")!.AsObject();
        var schema = JsonNode.Parse("""{"type":"object","properties":{}}""")!.AsObject();

        Should.Throw<NotSupportedException>(() =>
            OpenAiElicitation.CreateRequest("2026-07-28", coreOnly, "Review", schema));
    }

    [Fact]
    public void OlderConnectionUsesLegacyMethod()
    {
        var schema = JsonNode.Parse("""{"type":"object","properties":{}}""")!.AsObject();

        var request = OpenAiElicitation.CreateRequest("2025-11-25", null, "Review", schema);

        request["method"]!.GetValue<string>().ShouldBe(OpenAiMcpConstants.FormElicitationMethod);
        request["params"]!["_meta"].ShouldBeNull();
    }
}
