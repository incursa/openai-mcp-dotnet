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

using System.Net.ServerSentEvents;
using System.Text.Json.Nodes;
using Incursa.OpenAI.Mcp.Extensions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Shouldly;
using Xunit;

namespace Incursa.OpenAI.Mcp.ReferenceApp.Tests;

public sealed class McpDiscoveryTests(LoopbackFactory factory, ITestOutputHelper output)
    : IClassFixture<LoopbackFactory>
{
    private const string UiUri = "ui://incursa-reference/index.html";
    private const string UiMimeType = "text/html;profile=mcp-app";
    private const string LegacyVersion = "2025-11-25";
    private const string ModernVersion = "2026-07-28";
    private const string AppsExtension = "io.modelcontextprotocol/ui";

    [Theory]
    [InlineData(LegacyVersion, "initialize")]
    [InlineData(ModernVersion, "server/discover")]
    public async Task Catalog_discovery_over_streamable_http(string version, string discoveryMethod)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var wire = new WireCapture(output);
        using var http = factory.CreateDefaultClient(wire);
        await using var client = await ConnectAsync(http, version, cancellationToken);

        client.NegotiatedProtocolVersion.ShouldBe(version);
        var discovery = wire.Last(discoveryMethod);
        var capabilities = discovery.Result["capabilities"]!;
        OpenAiProtocolProfile.GetInitializePlacement(version).ShouldBe(OpenAiCapabilityPlacement.Extensions);
        AssertJson(capabilities["extensions"], """
            {"io.modelcontextprotocol/events":{},"openai/mentions":{"searchTool":"reference_search_mentions"}}
            """);
        capabilities["experimental"].ShouldBeNull();
        AssertJson(capabilities["tools"], "{}");
        AssertJson(capabilities["resources"], "{}");
        if (version == ModernVersion)
        {
            discovery.ProtocolVersion.ShouldBe(version);
            var meta = discovery.Params["_meta"]!;
            meta["io.modelcontextprotocol/protocolVersion"]!.GetValue<string>().ShouldBe(version);
            AssertJson(meta["io.modelcontextprotocol/clientCapabilities"], """
                {"extensions":{"io.modelcontextprotocol/ui":{"mimeTypes":["text/html;profile=mcp-app"]}}}
                """);
            AssertJson(discovery.Result["supportedVersions"], """["2026-07-28"]""");
            discovery.Result["_meta"]!["io.modelcontextprotocol/serverInfo"]!["name"]!
                .GetValue<string>().ShouldBe("incursa-openai-mcp-reference");
        }
        else
        {
            AssertJson(discovery.Params["capabilities"], "{}");
            discovery.Result["protocolVersion"]!.GetValue<string>().ShouldBe(version);
        }

        await client.ListToolsAsync(cancellationToken: cancellationToken);
        var tools = wire.Last("tools/list").Result["tools"]!.AsArray();
        tools.Select(item => item!["name"]!.GetValue<string>()).ShouldBe(
            ["reference_collect_details", "reference_complete_task", "reference_list_projects", "reference_open_app", "reference_search_mentions"],
            ignoreOrder: true);
        var entrypoint = tools.Single(item => item!["name"]!.GetValue<string>() == "reference_open_app")!;
        AssertJson(entrypoint["inputSchema"]!["properties"], "{}");
        AssertJson(entrypoint["_meta"], """
            {
              "ui":{"resourceUri":"ui://incursa-reference/index.html","entrypoints":[{"type":"global"},{"type":"thread"}]},
              "openai/ui":{"entrypoints":[{"type":"global"},{"type":"thread"}]}
            }
            """);

        var mentions = tools.Single(item => item!["name"]!.GetValue<string>() ==
            capabilities["extensions"]!["openai/mentions"]!["searchTool"]!.GetValue<string>())!;
        mentions["annotations"]!["readOnlyHint"]!.GetValue<bool>().ShouldBeTrue();
        AssertJson(mentions["_meta"], """{"ui":{"visibility":["app"]}}""");
        AssertJson(mentions["inputSchema"]!["required"], """["query"]""");
        mentions["inputSchema"]!["properties"]!["query"]!["type"]!.GetValue<string>().ShouldBe("string");
        var itemSchema = mentions["outputSchema"]!["properties"]!["items"]!["items"]!;
        itemSchema["properties"]!["type"]!["const"]!.GetValue<string>().ShouldBe("resource_link");
        AssertJson(itemSchema["required"], """["type","uri","name"]""");

        await client.ListResourcesAsync(cancellationToken: cancellationToken);
        var resources = wire.Last("resources/list").Result["resources"]!.AsArray();
        var ui = resources.Single()!;
        ui["uri"]!.GetValue<string>().ShouldBe(UiUri);
        ui["mimeType"]!.GetValue<string>().ShouldBe(UiMimeType);
        AssertJson(ui["_meta"], """
            {"ui":{"csp":{"resourceDomains":["https://esm.sh"]},"availableDisplayModes":["inline","fullscreen"],"preferredDisplayMode":"inline"}}
            """);

        var linkedUri = entrypoint["_meta"]!["ui"]!["resourceUri"]!.GetValue<string>();
        await client.ReadResourceAsync(linkedUri, cancellationToken: cancellationToken);
        var content = wire.Last("resources/read").Result["contents"]!.AsArray().Single()!;
        content["uri"]!.GetValue<string>().ShouldBe(linkedUri);
        content["mimeType"]!.GetValue<string>().ShouldBe(UiMimeType);
        content["text"]!.GetValue<string>().ShouldContain("<title>Reference projects</title>");
        content["text"]!.GetValue<string>().ShouldContain("@modelcontextprotocol/ext-apps@2.2.0");
        content["text"]!.GetValue<string>().ShouldContain("webMcpBridge: false");
        AssertJson(content["_meta"], """
            {"openai/ui":{"availableDisplayModes":["inline","fullscreen"],"preferredDisplayMode":"inline"}}
            """);

        var toolName = entrypoint["name"]!.GetValue<string>();
        OpenAiDeepLinks.CreateDesktopUri("reference plugin", "local marketplace", toolName, "/projects?q=store&sort=asc")
            .AbsoluteUri.ShouldBe("codex://plugins/reference%20plugin@local%20marketplace/app/reference_open_app?path=%2Fprojects%3Fq%3Dstore%26sort%3Dasc");
        OpenAiDeepLinks.CreateMobileUri("reference plugin", null, toolName, "/projects?q=store&sort=asc")
            .AbsoluteUri.ShouldBe("chatgpt://plugins/reference%20plugin/app/reference_open_app?path=%2Fprojects%3Fq%3Dstore%26sort%3Dasc");
        await client.CallToolAsync(toolName, new Dictionary<string, object?>(), cancellationToken: cancellationToken);
        var call = wire.Last("tools/call");
        AssertJson(call.Params["arguments"], "{}");
        call.Result["isError"].ShouldBeNull();
        call.Result["structuredContent"]!["projects"]!.AsArray()
            .Select(project => project!["id"]!.GetValue<string>())
            .ShouldBe(["project_launch", "project_refresh"]);

        await client.CallToolAsync(
            "reference_search_mentions",
            new Dictionary<string, object?> { ["query"] = "STORE" },
            cancellationToken: cancellationToken);
        var search = wire.Last("tools/call").Result;
        AssertJson(search["content"], "[]");
        AssertJson(search["structuredContent"], """
            {"items":[{"type":"resource_link","uri":"incursa-reference://project/project_refresh","name":"Store refresh"}]}
            """);

        var projectUri = search["structuredContent"]!["items"]![0]!["uri"]!.GetValue<string>();
        await client.ReadResourceAsync(projectUri, cancellationToken: cancellationToken);
        var projectContent = wire.Last("resources/read").Result["contents"]!.AsArray().Single()!;
        projectContent["uri"]!.GetValue<string>().ShouldBe(projectUri);
        projectContent["mimeType"]!.GetValue<string>().ShouldBe("application/json");
        JsonNode.Parse(projectContent["text"]!.GetValue<string>())!["id"]!.GetValue<string>().ShouldBe("project_refresh");
    }

    [Fact]
    public async Task Unreadable_initialize_version_returns_invalid_request()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Headers.Add("X-Demo-User", "test-user");
        request.Headers.Add("X-Demo-Tenant", "demo");
        request.Headers.Add("X-Demo-Scopes", "reference.read");
        request.Headers.Add("Accept", "application/json, text/event-stream");
        request.Content = new StringContent(
            """{"jsonrpc":"2.0","method":"initialize","id":1,"params":{"protocolVersion":"\uD800","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""",
            System.Text.Encoding.UTF8,
            "application/json");

        using var response = await http.SendAsync(request, cancellationToken);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.BadRequest);
        var error = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken))!;
        error["error"]!["code"]!.GetValue<int>().ShouldBe((int)McpErrorCode.InvalidRequest);
    }

    [Fact]
    public async Task Registered_mention_search_advertises_the_supplied_hint()
    {
        var services = new ServiceCollection();
        services.AddMcpServer().WithOpenAiMentionSearch(
            "projects.search",
            "Search projects",
            static (_, _, _) => Task.FromResult(new OpenAiMentionSearchResult([])),
            searchHint: "projects");
        await using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<McpServerOptions>>().Value;
        var mentions = options.Capabilities!.Extensions![OpenAiMcpConstants.MentionsCapability];
        AssertJson((JsonNode)mentions, """{"searchTool":"projects.search","searchHint":"projects"}""");
    }

    [Fact]
    public async Task Mention_query_is_required_and_project_links_remain_tenant_scoped()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var wire = new WireCapture(output);
        using var http = factory.CreateDefaultClient(wire);
        await using var client = await ConnectAsync(http, ModernVersion, cancellationToken);

        await client.CallToolAsync(
            "reference_search_mentions",
            new Dictionary<string, object?>(),
            cancellationToken: cancellationToken);
        wire.Last("tools/call").Result["isError"]!.GetValue<bool>().ShouldBeTrue();

        await client.CallToolAsync(
            "reference_search_mentions",
            new Dictionary<string, object?> { ["query"] = string.Empty },
            cancellationToken: cancellationToken);
        wire.Last("tools/call").Result["structuredContent"]!["items"]!.AsArray()
            .Select(item => item!["uri"]!.GetValue<string>()).ShouldBe(
                ["incursa-reference://project/project_launch", "incursa-reference://project/project_refresh"]);

        await client.CallToolAsync(
            "reference_search_mentions",
            new Dictionary<string, object?> { ["query"] = "Other tenant" },
            cancellationToken: cancellationToken);
        AssertJson(wire.Last("tools/call").Result["structuredContent"], """{"items":[]}""");

        await Should.ThrowAsync<McpProtocolException>(() => client.ReadResourceAsync(
            "incursa-reference://project/project_private", cancellationToken: cancellationToken).AsTask());
        wire.Last("resources/read").Response["error"]!["code"]!.GetValue<int>().ShouldBe((int)McpErrorCode.InvalidParams);
    }

    [Fact]
    public async Task Repeated_tool_completion_returns_the_same_version()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var http = factory.CreateClient();
        await using var client = await ConnectAsync(http, ModernVersion, cancellationToken, "reference.read reference.write");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var response = await client.CallToolAsync("reference_complete_task", new Dictionary<string, object?> { ["taskId"] = "task_copy" }, cancellationToken: cancellationToken);
            var text = response.Content.OfType<TextContentBlock>().Single().Text!;
            var task = JsonNode.Parse(text)!;
            task["completed"]!.GetValue<bool>().ShouldBeTrue();
            task["version"]!.GetValue<int>().ShouldBe(2);
        }
    }

    private static Task<McpClient> ConnectAsync(HttpClient http, string version, CancellationToken cancellationToken, string scopes = "reference.read")
    {
        var transportOptions = new HttpClientTransportOptions
        {
            Endpoint = new Uri(http.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            EnableStandaloneGetStream = false,
            AdditionalHeaders = new Dictionary<string, string>
            {
                ["X-Demo-User"] = "test-user",
                ["X-Demo-Tenant"] = "demo",
                ["X-Demo-Scopes"] = scopes,
            },
        };
        var transport = new HttpClientTransport(transportOptions, http);

        var clientOptions = new McpClientOptions
        {
            ClientInfo = new Implementation { Name = "reference-catalog-test", Version = "1.0" },
            ProtocolVersion = version,
            Capabilities = version == ModernVersion
                ? new ClientCapabilities
                {
                    Extensions = new Dictionary<string, object>
                    {
                        [AppsExtension] = new JsonObject { ["mimeTypes"] = new JsonArray(UiMimeType) },
                    },
                }
                : new ClientCapabilities(),
        };
        return McpClient.CreateAsync(transport, clientOptions, cancellationToken: cancellationToken);
    }

    private static void AssertJson(JsonNode? actual, string expected) =>
        JsonNode.DeepEquals(actual, JsonNode.Parse(expected)).ShouldBeTrue($"Expected {expected}, received {actual}.");

    private sealed class WireCapture(ITestOutputHelper output) : DelegatingHandler
    {
        private readonly List<Exchange> exchanges = [];

        public Exchange Last(string method) => exchanges.Last(exchange => exchange.Method == method);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (request.Content is not null)
            {
                var requestBody = await request.Content.ReadAsStringAsync(cancellationToken);
                var requestJson = JsonNode.Parse(requestBody)!;
                if (requestJson["id"] is { } id)
                {
                    var method = requestJson["method"]!.GetValue<string>();
                    var body = await ReadResponseAsync(response.Content, id, cancellationToken);
                    output.WriteLine($"{method} request {requestBody}");
                    output.WriteLine($"{method} response {body}");
                    var responseJson = JsonNode.Parse(body)!;
                    responseJson["jsonrpc"]!.GetValue<string>().ShouldBe("2.0");
                    JsonNode.DeepEquals(responseJson["id"], requestJson["id"]).ShouldBeTrue();
                    var version = request.Headers.TryGetValues("MCP-Protocol-Version", out var values) ? values.Single() : null;
                    exchanges.Add(new Exchange(method, version, requestJson, responseJson));
                }
            }

            return response;
        }

        private static async Task<string> ReadResponseAsync(HttpContent content, JsonNode id, CancellationToken cancellationToken)
        {
            if (content.Headers.ContentType?.MediaType != "text/event-stream")
            {
                return await content.ReadAsStringAsync(cancellationToken);
            }

            using var copy = new MemoryStream(await content.ReadAsByteArrayAsync(cancellationToken));
            await foreach (var item in SseParser.Create(copy).EnumerateAsync(cancellationToken))
            {
                if (JsonNode.DeepEquals(JsonNode.Parse(item.Data)?["id"], id))
                {
                    return item.Data;
                }
            }

            throw new InvalidOperationException($"Missing JSON-RPC response for {id}.");
        }
    }

    private sealed record Exchange(string Method, string? ProtocolVersion, JsonNode Request, JsonNode Response)
    {
        public JsonNode Params => Request["params"]!;
        public JsonNode Result => Response["result"]!;
    }
}
