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

using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Shouldly;

namespace Incursa.OpenAI.Mcp.Extensions.Tests;

public sealed class ConformanceTests
{
    [Fact]
    public void GlobalEntrypointMatchesUpstreamFixture()
    {
        var actual = OpenAiUiMetadata.ForTool(
            "ui://bits-and-bolts/library",
            new OpenAiGlobalEntryPoint());

        AssertFixture("global-entrypoint.json", actual);
    }

    [Fact]
    public void SettingsCapabilityMatchesUpstreamFixture()
    {
        var actual = new OpenAiServerCapabilities()
            .AddSettings("settings.read", "settings.update")
            .ToCapabilities();

        AssertFixture("settings-capability.json", actual);
    }

    [Theory]
    [InlineData("deep-link-initialize.json", "/parts?tag=bolt&sort=asc")]
    [InlineData("deep-link-host-context-changed.json", "/parts/hex-bolt")]
    public void DeepLinkStateMatchesUpstreamHostMessages(string fixture, string url)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture);
        var message = JsonNode.Parse(File.ReadAllText(path))!;
        var hostContext = message["result"]?["hostContext"] ?? message["params"]!;
        var state = hostContext[OpenAiMcpConstants.DeepLinkContext];

        state.Deserialize<OpenAiDeepLinkState>()!.Url.ShouldBe(url);
        JsonNode.DeepEquals(state, JsonSerializer.SerializeToNode(new OpenAiDeepLinkState(url))).ShouldBeTrue();
    }

    [Fact]
    public void ModernElicitationMatchesUpstreamFixture()
    {
        var schema = JsonNode.Parse("""
            {
              "type":"object",
              "properties":{"projectCode":{"type":"string"}},
              "required":["projectCode"]
            }
            """)!.AsObject();

        var actual = OpenAiElicitation.CreateModernRequest("Enter a project code", schema);

        AssertFixture("modern-elicitation.json", actual);
    }

    [Fact]
    public void FileEntrypointRequiresDotPrefixedExtensions()
    {
        Should.Throw<ArgumentException>(() => new OpenAiFileEntryPoint("pdf"));

        var metadata = OpenAiUiMetadata.ForTool(
            "ui://example/viewer",
            new OpenAiFileEntryPoint(".pdf", ".PDF"));

        metadata[OpenAiMcpConstants.UiMetadata]!["entrypoints"]![0]!["extensions"]!.AsArray().Count.ShouldBe(1);
    }

    [Fact]
    public void ToolSdkHelperPreservesExistingMetadata()
    {
        var tool = new Tool
        {
            Name = "projects.open",
            Meta = new JsonObject { ["custom"] = "kept" },
        };

        tool.WithOpenAiEntrypoints("ui://projects/open", new OpenAiThreadEntryPoint());

        tool.Meta!["custom"]!.GetValue<string>().ShouldBe("kept");
        tool.Meta[OpenAiMcpConstants.UiMetadata]!["entrypoints"]![0]!["type"]!.GetValue<string>().ShouldBe("thread");
    }

    private static void AssertFixture(string name, JsonNode actual)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var expected = JsonNode.Parse(File.ReadAllText(path));
        JsonNode.DeepEquals(actual, expected).ShouldBeTrue();
    }
}
