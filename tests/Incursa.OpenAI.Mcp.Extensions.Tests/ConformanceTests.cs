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
        var tool = new Tool
        {
            Name = "cad.browse",
            Meta = JsonNode.Parse("""{"ui":{"visibility":["app"]}}""")!.AsObject(),
        }.WithOpenAiEntrypoints("ui://bits-and-bolts/global-v35", new OpenAiGlobalEntryPoint());

        AssertFixture("global-entrypoint.json", tool.Meta!);
    }

    [Fact]
    public void PortableEntrypointsPreserveVisibilityAndIndependentOpenAiEntries()
    {
        var tool = new Tool
        {
            Name = "inbox",
            Meta = JsonNode.Parse("""{"ui":{"visibility":["app"]}}""")!.AsObject(),
        };
        tool.WithMcpAppEntrypoints("ui://mail-server/inbox", McpAppEntrypoint.Global, McpAppEntrypoint.Thread, McpAppEntrypoint.Global);
        tool.Meta!.ContainsKey("openai/ui").ShouldBeFalse();
        tool.WithOpenAiEntrypoints("ui://mail-server/inbox", new OpenAiGlobalEntryPoint(), new OpenAiFileEntryPoint(".txt"));
        AssertFixture("mcp-app-entrypoints.json", tool.Meta);
    }

    [Fact]
    public void PortableEntrypointsRequireAUiResourceAndEmptyArguments()
    {
        var tool = new Tool { Name = "inbox" };
        Should.Throw<ArgumentException>(() => tool.WithMcpAppEntrypoints("https://example.org", McpAppEntrypoint.Global));
        Should.Throw<ArgumentException>(() => tool.WithMcpAppEntrypoints("ui://mail/inbox"));
        Should.Throw<ArgumentOutOfRangeException>(() => tool.WithMcpAppEntrypoints("ui://mail/inbox", (McpAppEntrypoint)9));
        tool.InputSchema = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","required":["folder"]}""");
        Should.Throw<ArgumentException>(() => tool.WithMcpAppEntrypoints("ui://mail/inbox", McpAppEntrypoint.Thread));
        tool.InputSchema = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","minProperties":1}""");
        Should.Throw<ArgumentException>(() => tool.WithMcpAppEntrypoints("ui://mail/inbox", McpAppEntrypoint.Global));
        tool.Meta.ShouldBeNull();
    }

    [Fact]
    public void PortableDisplayModesPreserveCspOnListingsAndContent()
    {
        var listing = new Resource { Name = "Inbox", Uri = "ui://mail/inbox" };
        var content = new TextResourceContents { Uri = listing.Uri, Text = "Inbox" };
        listing.Meta = JsonNode.Parse("""{"ui":{"csp":{"resourceDomains":["https://example.org"]}}}""")!.AsObject();
        content.Meta = listing.Meta.DeepClone().AsObject();
        McpAppDisplayMode[] modes = [McpAppDisplayMode.Inline, McpAppDisplayMode.Fullscreen, McpAppDisplayMode.Pip];
        listing.WithMcpAppDisplayModes(modes, McpAppDisplayMode.Fullscreen);
        content.WithMcpAppDisplayModes(modes, McpAppDisplayMode.Fullscreen);
        AssertFixture("mcp-app-display-modes.json", listing.Meta);
        AssertFixture("mcp-app-display-modes.json", content.Meta);
        Should.Throw<ArgumentException>(() => listing.WithMcpAppDisplayModes([McpAppDisplayMode.Inline], McpAppDisplayMode.Pip));
        Should.Throw<ArgumentOutOfRangeException>(() => content.WithMcpAppDisplayModes([(McpAppDisplayMode)99]));
    }

    [Fact]
    public void PortableAndOpenAiPreferencesCanBeDeclaredIndependently()
    {
        var content = new TextResourceContents { Uri = "ui://mail/inbox", Text = "Inbox" };
        content.WithMcpAppDisplayModes();
        content.Meta.ShouldBeNull();
        content.WithOpenAiDisplayModes([OpenAiDisplayMode.Inline]);
        content.Meta!.ContainsKey("ui").ShouldBeFalse();
        content.WithMcpAppDisplayModes(preferredDisplayMode: McpAppDisplayMode.Pip);
        JsonNode.DeepEquals(content.Meta, JsonNode.Parse("""
            {"ui":{"preferredDisplayMode":"pip"},"openai/ui":{"availableDisplayModes":["inline"]}}
            """)).ShouldBeTrue();
        Should.Throw<ArgumentException>(() => content.WithMcpAppDisplayModes([McpAppDisplayMode.Inline]));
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
    [InlineData("deep-link-initialize.json", "/parts/part_agent_dial")]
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

    [Fact]
    public void WebEntrypointAndSiteVerificationMatchSpecification()
    {
        AssertFixture("deep-link-entrypoint.json", OpenAiUiMetadata.ForTool(
            "ui://docs/viewer", new OpenAiDeepLinkEntryPoint("https://docs.example.com/doc/*")));
        var association = new OpenAiDeepLinkAssociation(
        [
            new OpenAiDeepLinkTarget(mcpUrl: "https://mcp.example.com/acme/mcp"),
            new OpenAiDeepLinkTarget(appId: "asdk_app_0123456789abcdef0123456789abcdef"),
        ]);
        AssertFixture("deep-link-association.json", Serialize(association));
        AssertFixture("deep-link-association.json", JsonSerializer.SerializeToNode(association)!);
        OpenAiDeepLinkAssociation.Path.ShouldBe("/.well-known/openai-deep-link-association.json");
        var url = "https://docs.example.com/doc/42?view=full#notes";
        Serialize(new OpenAiDeepLinkInput(url)).Deserialize<OpenAiDeepLinkInput>()!.Url.ShouldBe(url);
        AssertFixture("deep-link-notification.json", new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = OpenAiMcpConstants.DeepLinkNotificationMethod,
            ["params"] = Serialize(new OpenAiDeepLinkInput("https://docs.example.com/doc/42?view=full#comments")),
        });
        AssertFixture("deep-link-reuse.json", Serialize(new OpenAiDeepLinkSetReusePatternsParams(["https://docs.example.com/doc/42"])));
        OpenAiMcpConstants.SetReusePatternsMethod.ShouldBe("openai/deepLink/setReusePatterns");
        Serialize(new OpenAiDeepLinkSetReusePatternsParams([])).ToJsonString().ShouldBe("""{"preferred":[]}""");
    }

    [Fact]
    public void NavigationUsesAppRelativeUrlAndSeparateNotification()
    {
        AssertFixture("deep-link-navigate.json", new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = OpenAiMcpConstants.NavigateMethod,
            ["params"] = Serialize(new OpenAiDeepLinkState("/parts/part_joystick")),
        });
        OpenAiDeepLinks.CreateWebUri("my plugin", "open/view", "/parts?q=a&b=c").AbsoluteUri
            .ShouldBe("https://chatgpt.com/plugins/my%20plugin/app/open%2Fview?path=%2Fparts%3Fq%3Da%26b%3Dc");
    }

    [Fact]
    public void PermissionsAreOptInAndPreserveCsp()
    {
        var resource = new TextResourceContents
        {
            Uri = "ui://example/app",
            Text = "Example",
            Meta = JsonNode.Parse("""{"ui":{"csp":{"connectDomains":["http://localhost:3000"]}}}""")!.AsObject(),
        };
        resource.WithOpenAiPermissions(loopbackNetwork: true);
        AssertFixture("sandbox-permissions.json", resource.Meta!);
        resource.WithOpenAiDisplayModes([OpenAiDisplayMode.Inline]).WithOpenAiPermissions(localNetwork: true);
        var ui = resource.Meta!["openai/ui"]!;
        ui["permissions"]!.AsObject().Count.ShouldBe(2);
        ui["availableDisplayModes"]![0]!.GetValue<string>().ShouldBe("inline");
        OpenAiUiMetadata.ForResource()["openai/ui"]!["permissions"].ShouldBeNull();
    }

    [Fact]
    public void MentionsAndGroupedSettingsFollowDiscoveryAndReadExamples()
    {
        new OpenAiServerCapabilities().Names.ShouldBeEmpty();
        var capabilities = new OpenAiServerCapabilities().AddMentions("cad.mentions", "parts");
        AssertFixture("mentions-capability.json", capabilities.ToCapabilities());
        capabilities.AddMentions("other").ToCapabilities()["extensions"]!["openai/mentions"]!.AsObject()
            .ContainsKey("searchHint").ShouldBeFalse();
        Should.Throw<ArgumentException>(() => capabilities.AddMentions("other", " "));
        var settings = new OpenAiSettingsReadResult(
            OpenAiSettingsSchema.CreateObject(new Dictionary<string, JsonObject>
            {
                ["units"] = OpenAiSettingsSchema.String("Measurement units", values: ["mm", "in"]),
                ["showGrid"] = OpenAiSettingsSchema.Boolean("Show grid"),
            }),
            new JsonObject { ["units"] = "in", ["showGrid"] = false },
            [new OpenAiSettingsGroup("Display", [new OpenAiSettingsPropertyItem("units"), new OpenAiSettingsToolItem("cad.library")])]);
        settings.Validate();
        AssertFixture("settings-read.json", Serialize(settings));
        Serialize(settings).Deserialize<OpenAiSettingsReadResult>(OpenAiMcpJson.Default)!.Validate();
        var repeated = settings with { Layout = [settings.Layout![0], settings.Layout[0]] };
        Should.Throw<InvalidOperationException>(repeated.Validate);
    }

    [Fact]
    public void ModelContextAndMessagesSharePresentationAndResourceLinks()
    {
        var part = new EmbeddedResourceBlock
        {
            Resource = new TextResourceContents
            {
                Uri = "cad://parts/hex-bolt",
                MimeType = "application/json",
                Text = """{"thread":"M6","lengthMm":20}""",
            },
        }.WithOpenAiPresentation("M6 hex bolt", "20 mm long");
        var link = new ResourceLinkBlock { Name = "washer", Uri = "cad://parts/washer" };
        var message = OpenAiMessageParams.Create([part, link], new OpenAiMessageOptions(OpenAiMessageTarget.New, false));
        AssertFixture("message-draft.json", Serialize(message));

        var context = new OpenAiModelContextParams([part, link.WithOpenAiGroup("Parts")], new JsonObject { ["page"] = 1 });
        AssertFixture("model-context.json", Serialize(context));
        var state = new OpenAiModelContextHostState("update-1", context.Content, context.StructuredContent);
        Serialize(state).Deserialize<OpenAiModelContextHostState>(OpenAiMcpJson.Default)!.Content![1].ShouldBeOfType<ResourceLinkBlock>();
        OpenAiMcpConstants.ModelContextCapability.ShouldBe("openai/modelContext");
        Should.Throw<ArgumentException>(() => new OpenAiModelContextHostState(string.Empty));
        Should.Throw<ArgumentException>(() => part.WithOpenAiPresentation(description: string.Empty));
        Should.Throw<ArgumentException>(() => link.WithOpenAiPresentation("Invalid"));
    }

    [Fact]
    public void MessagesAndModelContextEncodeBinaryContentOnce()
    {
        byte[] bytes = [0xfb, 0xff];
        var image = ImageContentBlock.FromBytes(bytes, "image/png").WithOpenAiPresentation("Preview");
        var message = Serialize(OpenAiMessageParams.Create([image]));
        message["content"]![0]!["data"]!.GetValue<string>().ShouldBe("+/8=");
        var decoded = message.Deserialize<OpenAiMessageParams>(OpenAiMcpJson.Default)!;
        decoded.Content.Single().ShouldBeOfType<ImageContentBlock>().DecodedData.ToArray().ShouldBe(bytes);

        var attachment = new EmbeddedResourceBlock
        {
            Resource = BlobResourceContents.FromBytes(bytes, "cad://parts/bolt", "application/octet-stream"),
        };
        var context = Serialize(new OpenAiModelContextParams([attachment]));
        context["content"]![0]!["resource"]!["blob"]!.GetValue<string>().ShouldBe("+/8=");
        var update = context.Deserialize<OpenAiModelContextParams>(OpenAiMcpJson.Default)!;
        var embedded = update.Content!.Single().ShouldBeOfType<EmbeddedResourceBlock>();
        embedded.Resource.ShouldBeOfType<BlobResourceContents>().DecodedData.ToArray().ShouldBe(bytes);
    }

    [Fact]
    public void HostFileAndRectangleContractsMatchExamples()
    {
        AssertFixture("file-open.json", Serialize(new OpenAiFileOpenParams("/workspace/parts/hex-bolt.stl")));
        Should.Throw<ArgumentException>(() => new OpenAiFileOpenParams("relative.txt"));
        AssertFixture("occluding-rects.json", new JsonObject
        {
            [OpenAiMcpConstants.OccludingRectsContext] = new JsonArray(Serialize(new OpenAiOccludingRect(120, 520, 640, 96))),
        });
    }

    [Theory]
    [InlineData("x")]
    [InlineData("https://docs-.example.org/*")]
    [InlineData("ftp://example.org/*")]
    [InlineData("https://localhost/doc")]
    [InlineData("http://127.0.0.1/*")]
    [InlineData("https://*foo.example.com/*")]
    [InlineData("https://example.*.org/*")]
    [InlineData("https://example/*")]
    public void InvalidPatternsAreRejected(string pattern) =>
        Should.Throw<ArgumentException>(() => new OpenAiDeepLinkEntryPoint(pattern));

    [Fact]
    public void EntrypointMetadataCombinesAllTypesAndPreservesTheToolLabel()
    {
        var tool = new Tool { Name = "view", Title = "Viewer", Icons = [new Icon { Source = "https://example.org/icon.png" }] };
        tool.WithOpenAiEntrypoints(
            "ui://example/view",
            new OpenAiGlobalEntryPoint(),
            new OpenAiThreadEntryPoint(),
            new OpenAiFileEntryPoint(".txt"),
            new OpenAiDeepLinkEntryPoint("http://*.example.org/*"));
        tool.Meta!["openai/ui"]!["entrypoints"]!.AsArray().Count.ShouldBe(4);
        tool.Title.ShouldBe("Viewer");
        tool.Icons!.Count.ShouldBe(1);
        Should.Throw<ArgumentException>(() => new OpenAiDeepLinkState("//example.org"));
        Should.Throw<ArgumentException>(() => new OpenAiDeepLinkInput("/relative"));
        Should.Throw<ArgumentException>(() => new OpenAiDeepLinkTarget("id", "https://example.org"));
        Should.Throw<ArgumentException>(() => new OpenAiDeepLinkTarget(mcpUrl: "https://example.org/app?q=1"));
        Should.Throw<ArgumentException>(() => new OpenAiDeepLinkTarget(mcpUrl: "https://user@example.org"));
    }

    [Fact]
    public void DeserializationRejectsLegacyMentionItemsAndActionTitles()
    {
        var result = new OpenAiMentionSearchResult([new ResourceLinkBlock { Uri = "cad://parts/a", Name = "A" }]);
        Serialize(result).Deserialize<OpenAiMentionSearchResult>(OpenAiMcpJson.Default)!.Items.Single().Name.ShouldBe("A");
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<OpenAiMentionSearchResult>(
            """{"items":[{"type":"resource","name":"A","uri":"cad://parts/a"}]}""", OpenAiMcpJson.Default));
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<OpenAiSettingsItem>(
            """{"kind":"tool","tool":"open","title":"Old label"}""", OpenAiMcpJson.Default));
    }

    [Fact]
    public void PresentationPreservesMetadataOnImagesAndText()
    {
        var text = new TextContentBlock { Text = "A", Meta = new JsonObject { ["other"] = 1 } };
        text.WithOpenAiPresentation("Title").WithOpenAiPresentation(description: "Details");
        JsonNode.DeepEquals(text.Meta, JsonNode.Parse("""{"other":1,"openai/title":"Title","openai/description":"Details"}""")).ShouldBeTrue();
        var image = ImageContentBlock.FromBytes(new byte[] { 97 }, "image/png");
        image.WithOpenAiPresentation("Alt", "Description");
        image.Meta!["openai/description"]!.GetValue<string>().ShouldBe("Description");
        var audio = AudioContentBlock.FromBytes(new byte[] { 97 }, "audio/wav");
        Should.Throw<NotSupportedException>(() => new OpenAiModelContextParams([audio]));
        Should.Throw<NotSupportedException>(() => OpenAiMessageParams.Create([audio]));
    }

    private static JsonNode Serialize<T>(T value) => JsonSerializer.SerializeToNode(value, OpenAiMcpJson.Default)!;

    private static void AssertFixture(string name, JsonNode actual)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var expected = JsonNode.Parse(File.ReadAllText(path));
        JsonNode.DeepEquals(actual, expected).ShouldBeTrue();
    }
}
