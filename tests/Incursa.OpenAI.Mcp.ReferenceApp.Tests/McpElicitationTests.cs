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

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Incursa.OpenAI.Mcp.Extensions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Shouldly;
using Xunit;

namespace Incursa.OpenAI.Mcp.ReferenceApp.Tests;

public sealed class McpElicitationTests(LoopbackFactory factory, ITestOutputHelper output)
    : IClassFixture<LoopbackFactory>
{
    private const string Tool = "reference_collect_details";
    private const string Modern = "2026-07-28";
    private const string Legacy = "2025-11-25";
    private const string Extended = OpenAiMcpConstants.ElicitationCapability;
    private const string LegacyMethod = OpenAiMcpConstants.FormElicitationMethod;
    private const string AcceptedValues = """{"label":"ALPHA","copies":2}""";
    private const string InvalidValues = """{"label":"alpha","copies":"2"}""";
    private const string CoreSchema = """{"type":"object","properties":{}}""";
    private const string ExtendedSchema = """
        {
          "type":"object",
          "properties":{
            "label":{
              "type":"string",
              "pattern":"^[A-Z]{2,12}$",
              "x-openai-suggestions":[{"const":"ALPHA","title":"Alpha"},{"const":"BETA","title":"Beta"}]
            },
            "copies":{"type":"integer","minimum":1,"maximum":5}
          },
          "required":["label","copies"]
        }
        """;

    [Theory]
    [InlineData("accept", null, "accepted")]
    [InlineData("decline", null, "declined")]
    [InlineData("cancel", null, "cancelled")]
    [InlineData("invalid", "accept", "accepted")]
    [InlineData("invalid", "invalid", "invalid")]
    public async Task Modern_forms_resume_over_stateless_http(string first, string? second, string expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var http = factory.CreateClient();
        var wire = new WireTransport(http, output);
        var answers = new Queue<string>(second is null ? [first] : [first, second]);
        await using var client = await ConnectAsync(wire, Modern, "both", cancellationToken, (request, _) =>
        {
            request.ShouldNotBeNull();
            request.Mode.ShouldBe("form");
            request.RequestedSchema!.Properties.ShouldBeEmpty();
            AssertJson(request.Meta?[Extended]?["requestedSchema"], ExtendedSchema);
            return ValueTask.FromResult(Answer(answers.Dequeue()));
        });

        client.SessionId.ShouldBeNull();
        await client.CallToolAsync(Tool, cancellationToken: cancellationToken);

        answers.ShouldBeEmpty();
        wire.ServerRequests.ShouldBeEmpty();
        var calls = wire.Requests(RequestMethods.ToolsCall);
        calls.Length.ShouldBe(second is null ? 2 : 3);
        calls.Select(call => call["id"]!.ToJsonString()).Distinct().Count().ShouldBe(calls.Length);
        calls[0]["params"]!["inputResponses"].ShouldBeNull();
        calls[0]["params"]!["requestState"].ShouldBeNull();

        for (var i = 0; i < calls.Length - 1; i++)
        {
            var state = i == 0 ? "details" : "details-retry";
            var result = wire.Result(calls[i]);
            result["resultType"]!.GetValue<string>().ShouldBe("input_required");
            result["requestState"]!.GetValue<string>().ShouldBe(state);
            var requests = result["inputRequests"]!.AsObject();
            requests.Count.ShouldBe(1);
            var input = requests[state]!;
            input["method"]!.GetValue<string>().ShouldBe("elicitation/create");
            var parameters = input["params"]!;
            AssertForm(parameters, i);
            AssertJson(parameters["requestedSchema"], CoreSchema);
            AssertJson(parameters["_meta"]?[Extended]?["requestedSchema"], ExtendedSchema);

            var continuation = calls[i + 1]["params"]!;
            continuation["name"]!.GetValue<string>().ShouldBe(Tool);
            continuation["requestState"]!.GetValue<string>().ShouldBe(state);
            var inputResponses = continuation["inputResponses"]!.AsObject();
            inputResponses.Count.ShouldBe(1);
            AssertJson(inputResponses[state], AnswerJson(i == 0 ? first : second!));
        }

        foreach (var call in calls)
        {
            var meta = call["params"]!["_meta"]!;
            meta[MetaKeys.ProtocolVersion]!.GetValue<string>().ShouldBe(Modern);
            AssertJson(meta[MetaKeys.ClientCapabilities], """
                {"elicitation":{"form":{}},"extensions":{"openai/elicitation":{"form":{}}}}
                """);
        }

        var finalResult = wire.Result(calls[^1]);
        finalResult["resultType"]!.GetValue<string>().ShouldBe("complete");
        AssertFinal(finalResult, expected);
    }

    [Theory]
    [InlineData("accept", null, "accepted")]
    [InlineData("decline", null, "declined")]
    [InlineData("cancel", null, "cancelled")]
    [InlineData("invalid", "accept", "accepted")]
    [InlineData("invalid", "invalid", "invalid")]
    public async Task Legacy_forms_use_server_requests_over_a_stateful_http_session(string first, string? second, string expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var stateful = EnableLegacy(factory);
        using var http = stateful.CreateClient();
        var answers = new Queue<string>(second is null ? [first] : [first, second]);
        var wire = new WireTransport(http, output, () => JsonNode.Parse(AnswerJson(answers.Dequeue()))!);
        await using var client = await ConnectAsync(wire, Legacy, "extended", cancellationToken);

        client.SessionId.ShouldNotBeNullOrEmpty();
        var initialize = wire.Requests(RequestMethods.Initialize).Single();
        AssertJson(initialize["params"]!["capabilities"], """{"extensions":{"openai/elicitation":{"form":{}}}}""");
        wire.Result(initialize)["capabilities"]!["extensions"]![Extended].ShouldBeNull();
        await client.CallToolAsync(Tool, cancellationToken: cancellationToken);

        answers.ShouldBeEmpty();
        var prompts = wire.ServerRequests;
        prompts.Length.ShouldBe(second is null ? 1 : 2);
        for (var i = 0; i < prompts.Length; i++)
        {
            var prompt = prompts[i];
            prompt["method"]!.GetValue<string>().ShouldBe("openai/elicitation/create");
            var parameters = prompt["params"]!;
            AssertForm(parameters, i);
            AssertJson(parameters["requestedSchema"], ExtendedSchema);
            parameters["_meta"].ShouldBeNull();
            AssertJson(wire.Result(prompt, fromClient: true), AnswerJson(i == 0 ? first : second!));
        }

        var call = wire.Requests(RequestMethods.ToolsCall).Single();
        call["params"]!["inputResponses"].ShouldBeNull();
        call["params"]!["requestState"].ShouldBeNull();
        AssertFinal(wire.Result(call), expected);
    }

    [Theory]
    [InlineData(Modern, false, "none")]
    [InlineData(Modern, false, "core")]
    [InlineData(Modern, false, "extended")]
    [InlineData(Modern, false, "url")]
    [InlineData(Legacy, false, "both")]
    [InlineData(Legacy, true, "none")]
    [InlineData(Legacy, true, "core")]
    public async Task Unsupported_forms_fall_back_to_direct_tool_arguments(string version, bool stateful, string capabilities)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var configured = stateful ? EnableLegacy(factory) : null;
        using var http = (configured ?? factory).CreateClient();
        var wire = new WireTransport(http, output);
        await using var client = await ConnectAsync(wire, version, capabilities, cancellationToken);

        await client.CallToolAsync(Tool, cancellationToken: cancellationToken);
        var call = wire.Requests(RequestMethods.ToolsCall).Single();
        var fallback = wire.Result(call);
        AssertFinal(fallback, "arguments_required");
        fallback["structuredContent"]!["message"]!.GetValue<string>().ShouldContain("Supply label and copies");

        await client.CallToolAsync(
            Tool,
            new Dictionary<string, object?> { ["label"] = "ALPHA", ["copies"] = 2 },
            cancellationToken: cancellationToken);
        AssertFinal(wire.Result(wire.Requests(RequestMethods.ToolsCall)[^1]), "accepted");
        await client.CallToolAsync(
            Tool,
            new Dictionary<string, object?> { ["label"] = "ALPHA" },
            cancellationToken: cancellationToken);
        AssertFinal(wire.Result(wire.Requests(RequestMethods.ToolsCall)[^1]), "invalid");
        wire.ServerRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Modern_forms_require_an_explicit_core_form_declaration()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var http = factory.CreateClient();
        var wire = new WireTransport(http, output);
        await using var client = await ConnectAsync(wire, Modern, "extended", cancellationToken);

        await client.SendRequestAsync(
            new JsonRpcRequest
            {
                Method = RequestMethods.ToolsCall,
                Params = new JsonObject
                {
                    ["name"] = Tool,
                    ["_meta"] = new JsonObject
                    {
                        [MetaKeys.ClientCapabilities] = new JsonObject { ["elicitation"] = new JsonObject() },
                    },
                },
            },
            cancellationToken);

        var call = wire.Requests(RequestMethods.ToolsCall).Single();
        AssertJson(call["params"]!["_meta"]![MetaKeys.ClientCapabilities], """
            {"elicitation":{},"extensions":{"openai/elicitation":{"form":{}}}}
            """);
        AssertFinal(wire.Result(call), "arguments_required");
        wire.ServerRequests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(Modern)]
    [InlineData(Legacy)]
    public async Task Grouped_forms_validate_wire_responses_and_isolate_continuations(string version)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var stateful = EnableLegacy(factory);
        using var configured = stateful.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton(McpServerTool.Create(ChooseAsync, new McpServerToolCreateOptions { Name = "choose" }))));
        using var http = configured.CreateClient();
        var replies = new Queue<JsonNode>();
        var wire = new WireTransport(http, output, replies.Dequeue);
        await using var client = await ConnectAsync(wire, version, "both", cancellationToken, (_, _) => ValueTask.FromResult(Answer("cancel")));

        if (version == Modern)
        {
            var cancelled = await SendAsync(new JsonObject { ["name"] = "choose" });
            AssertJson(cancelled["structuredContent"], AnswerJson("cancel"));
            var initial = wire.Result(wire.Requests(RequestMethods.ToolsCall)[0]);
            initial["requestState"]!.GetValue<string>().ShouldBe("round-one");
            var prompt = initial["inputRequests"]!["selection"]!["params"]!;
            AssertJson(prompt["_meta"]![Extended]!["requestedSchema"], ChoiceSchema().ToJsonString());

            var unrelated = await SendAsync(new JsonObject
            {
                ["name"] = "choose",
                ["requestState"] = "round-one",
                ["inputResponses"] = new JsonObject { ["previous"] = new JsonObject { ["action"] = "decline" } },
            });
            AssertJson(unrelated["structuredContent"], AnswerJson("cancel"));
            var calls = wire.Requests(RequestMethods.ToolsCall);
            calls.Length.ShouldBe(4);
            wire.Result(calls[2])["inputRequests"]!["selection"].ShouldNotBeNull();
            calls[3]["params"]!["inputResponses"]!["previous"].ShouldBeNull();
        }

        foreach (var malformed in new[]
        {
            "[]",
            "{}",
            """{"action":null}""",
            """{"action":1}""",
            """{"action":"unexpected"}""",
            """{"action":"Accept"}""",
            """{"action":"accept"}""",
            """{"action":"accept","content":null}""",
            """{"action":"accept","content":[]}""",
            """{"action":"accept","content":{"files":["reports://annual"]}}""",
            """{"action":"accept","content":{"mode":"unknown","files":["reports://annual"]}}""",
            """{"action":"accept","content":{"mode":"","files":["reports://unknown"]}}""",
            """{"action":"accept","content":{"mode":"","files":[]}}""",
            """{"action":"accept","content":{"mode":"","files":["reports://annual","reports://annual"]}}""",
            """{"action":"accept","content":{"mode":"","files":["reports://annual"],"count":0}}""",
        })
        {
            var error = await Should.ThrowAsync<McpProtocolException>(() => SubmitAsync(malformed));
            error.ErrorCode.ShouldBe(McpErrorCode.InvalidParams, malformed);
        }

        foreach (var valid in new[]
        {
            """{"action":"accept","content":{"mode":"","files":["reports://annual"]}}""",
            """{"action":"cancel"}""",
            """{"action":"decline"}""",
            """{"action":"accept","content":{"mode":"open","files":["reports://annual"],"count":1}}""",
        })
        {
            var result = await SubmitAsync(valid);
            AssertJson(result["structuredContent"], valid);
        }

        const string OmittedAction = """{"action":"accept","content":{"files":["file:///annual"]}}""";
        var implicitResult = await SubmitAsync(OmittedAction, implicitSelection: true);
        AssertJson(implicitResult["structuredContent"], OmittedAction);
        foreach (var invalid in new[]
        {
            """{"action":"accept","content":{"files":[]}}""",
            """{"action":"accept","content":{"files":["file:///a","file:///a"]}}""",
            """{"action":"accept","content":{"files":["file:///a","file:///b","file:///c"]}}""",
            """{"action":"accept","content":{"files":["other://annual"]}}""",
        })
        {
            var error = await Should.ThrowAsync<McpProtocolException>(() => SubmitAsync(invalid, implicitSelection: true));
            error.ErrorCode.ShouldBe(McpErrorCode.InvalidParams, invalid);
        }

        replies.ShouldBeEmpty();
        if (version == Legacy)
        {
            AssertJson(wire.ServerRequests.First()["params"]!["requestedSchema"], ChoiceSchema().ToJsonString());
            wire.Requests(RequestMethods.ToolsCall).All(call => call["params"]!["requestState"] is null).ShouldBeTrue();
        }
        else
        {
            wire.ServerRequests.ShouldBeEmpty();
        }

        Task<JsonNode> SubmitAsync(string json, bool implicitSelection = false)
        {
            var parameters = new JsonObject
            {
                ["name"] = "choose",
                ["arguments"] = new JsonObject { ["implicitSelection"] = implicitSelection },
            };
            var reply = JsonNode.Parse(json)!;
            if (version == Modern)
            {
                parameters["requestState"] = "round-one";
                parameters["inputResponses"] = new JsonObject { ["selection"] = reply };
            }
            else
            {
                replies.Enqueue(reply);
            }

            return SendAsync(parameters);
        }

        async Task<JsonNode> SendAsync(JsonObject parameters)
        {
            var result = await client.SendRequestAsync(new JsonRpcRequest { Method = RequestMethods.ToolsCall, Params = parameters }, cancellationToken);
            return result.Result!;
        }
    }

    private static JsonObject ChoiceSchema(bool implicitSelection = false)
    {
        var report = new Resource { Uri = "reports://annual", Name = "Annual" };
        var files = new JsonObject
        {
            ["type"] = "array",
            ["items"] = new JsonObject { ["type"] = "string", ["pattern"] = "^(reports|file):" },
            ["minItems"] = 1,
            ["maxItems"] = 2,
            ["uniqueItems"] = true,
        }.WithResourceInput([report, report], selection: implicitSelection ? OpenAiResourceSelection.Implicit : OpenAiResourceSelection.Explicit);
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["files"] = files,
                ["count"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1 },
                ["mode"] = new JsonObject { ["type"] = "string" }.WithOptions(
                    new OpenAiFormOption(string.Empty, "Use default"), new OpenAiFormOption("open", "Open")),
            },
            ["required"] = implicitSelection ? new JsonArray("files") : new JsonArray("files", "mode"),
        }.WithGroups(["files"], ["count"]).WithAcceptOptionsProperty("mode");
    }

    private static async Task<CallToolResult> ChooseAsync(
        RequestContext<CallToolRequestParams> context,
        CancellationToken cancellationToken,
        bool implicitSelection = false)
    {
        var result = await OpenAiElicitationExecution.RequestFormAsync(
            context,
            "selection",
            "Choose reports",
            ChoiceSchema(implicitSelection),
            requestState: "round-one",
            allowLegacyServerRequests: context.Server.SessionId is not null,
            cancellationToken: cancellationToken);
        return new CallToolResult
        {
            Content = [],
            StructuredContent = JsonSerializer.SerializeToElement(result!, InputResponse.ElicitResultJsonTypeInfo),
        };
    }

    private static WebApplicationFactory<Program> EnableLegacy(WebApplicationFactory<Program> host) =>
        host.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Mcp:EnableLegacyElicitation"] = "true" })));

    private static Task<McpClient> ConnectAsync(
        WireTransport transport,
        string version,
        string capabilities,
        CancellationToken token,
        Func<ElicitRequestParams?, CancellationToken, ValueTask<ElicitResult>>? handler = null) =>
        McpClient.CreateAsync(
            transport,
            new McpClientOptions
            {
                ClientInfo = new Implementation { Name = "reference-form-test", Version = "1.0" },
                ProtocolVersion = version,
                Capabilities = new ClientCapabilities
                {
                    Elicitation = capabilities switch
                    {
                        "core" or "both" => new() { Form = new() },
                        "url" => new() { Url = new() },
                        _ => null,
                    },
                    Extensions = capabilities is "both" or "extended" or "url"
                        ? new Dictionary<string, object> { [Extended] = JsonNode.Parse("""{"form":{}}""")! }
                        : null,
                },
                Handlers = new McpClientHandlers { ElicitationHandler = handler },
            },
            cancellationToken: token);

    private static string AnswerJson(string action) => action switch
    {
        "accept" => $$"""{"action":"accept","content":{{AcceptedValues}}}""",
        "invalid" => $$"""{"action":"accept","content":{{InvalidValues}}}""",
        "decline" => """{"action":"decline"}""",
        "cancel" => """{"action":"cancel"}""",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    private static ElicitResult Answer(string action) =>
        JsonSerializer.Deserialize(AnswerJson(action), InputResponse.ElicitResultJsonTypeInfo)!;

    private static void AssertForm(JsonNode parameters, int attempt)
    {
        parameters["mode"]!.GetValue<string>().ShouldBe("form");
        var message = parameters["message"]!.GetValue<string>();
        message.ShouldStartWith(attempt == 0 ? "Enter a synthetic label" : "Try again.");
    }

    private static void AssertFinal(JsonNode result, string status)
    {
        result["resultType"]?.GetValue<string>().ShouldNotBe("input_required");
        result["inputRequests"].ShouldBeNull();
        var contents = result["structuredContent"]!;
        contents["status"]!.GetValue<string>().ShouldBe(status);
        if (status == "accepted")
        {
            AssertJson(contents["values"], AcceptedValues);
        }
        else
        {
            contents["values"].ShouldBeNull();
        }
    }

    private static void AssertJson(JsonNode? actual, string expected) =>
        JsonNode.DeepEquals(actual, JsonNode.Parse(expected)).ShouldBeTrue($"Expected {expected}, received {actual}.");

    // The built-in client only dispatches core methods. Let this test client answer the namespaced
    // legacy request at the public transport boundary without rewriting either JSON-RPC message.
    private sealed class WireTransport(HttpClient http, ITestOutputHelper output, Func<JsonNode>? legacyAnswer = null)
        : IClientTransport
    {
        private readonly ConcurrentQueue<(bool FromClient, JsonObject Message)> trace = new();
        private readonly HttpClientTransport transport = new(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                EnableStandaloneGetStream = false,
                AdditionalHeaders = new Dictionary<string, string>
                {
                    ["X-Demo-User"] = "test-user",
                    ["X-Demo-Tenant"] = "demo",
                    ["X-Demo-Scopes"] = "reference.read",
                },
            },
            http);

        public string Name => transport.Name;

        public JsonObject[] ServerRequests => trace.Where(entry => !entry.FromClient && entry.Message["method"] is not null
                && entry.Message["id"] is not null).Select(entry => entry.Message).ToArray();

        public JsonObject[] Requests(string method) => trace.Where(entry => entry.FromClient
                && entry.Message["method"]?.GetValue<string>() == method).Select(entry => entry.Message).ToArray();

        public JsonNode Result(JsonObject request, bool fromClient = false)
        {
            var response = trace.Single(entry => entry.FromClient == fromClient && entry.Message["method"] is null
                && JsonNode.DeepEquals(entry.Message["id"], request["id"])).Message;
            request["jsonrpc"]!.GetValue<string>().ShouldBe("2.0");
            response["jsonrpc"]!.GetValue<string>().ShouldBe("2.0");
            return response["result"]!;
        }

        public async Task<ITransport> ConnectAsync(CancellationToken cancellationToken = default) =>
            new Session(await transport.ConnectAsync(cancellationToken), Record, legacyAnswer);

        private void Record(bool fromClient, JsonRpcMessage message)
        {
            var json = JsonSerializer.SerializeToNode(message, McpJsonUtilities.DefaultOptions)!.AsObject();
            output.WriteLine($"{(fromClient ? "client" : "server")} {json.ToJsonString()}");
            trace.Enqueue((fromClient, json));
        }

        private sealed class Session : ITransport
        {
            private readonly ITransport inner;
            private readonly Action<bool, JsonRpcMessage> record;
            private readonly Channel<JsonRpcMessage> messages = Channel.CreateUnbounded<JsonRpcMessage>();
            private readonly Task receiveTask;

            public Session(ITransport inner, Action<bool, JsonRpcMessage> record, Func<JsonNode>? legacyAnswer)
            {
                this.inner = inner;
                this.record = record;
                receiveTask = ReceiveAsync(legacyAnswer);
            }

            public string? SessionId => inner.SessionId;
            public ChannelReader<JsonRpcMessage> MessageReader => messages.Reader;

            public Task SendMessageAsync(JsonRpcMessage message, CancellationToken cancellationToken = default)
            {
                record(true, message);
                return inner.SendMessageAsync(message, cancellationToken);
            }

            public async ValueTask DisposeAsync()
            {
                await inner.DisposeAsync();
                await receiveTask;
            }

            private async Task ReceiveAsync(Func<JsonNode>? legacyAnswer)
            {
                try
                {
                    await foreach (var message in inner.MessageReader.ReadAllAsync())
                    {
                        record(false, message);
                        if (legacyAnswer is not null && message is JsonRpcRequest { Method: LegacyMethod } request)
                        {
                            await SendMessageAsync(new JsonRpcResponse { Id = request.Id, Result = legacyAnswer() });
                        }
                        else
                        {
                            await messages.Writer.WriteAsync(message);
                        }
                    }

                    messages.Writer.TryComplete();
                }
                catch (Exception exception)
                {
                    messages.Writer.TryComplete(exception);
                }
            }
        }
    }
}
