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
