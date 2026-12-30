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
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Incursa.Mcp.Extensions.Events;
using Incursa.Mcp.Extensions.Events.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Shouldly;
using Xunit;

namespace Incursa.OpenAI.Mcp.ReferenceApp.Tests;

public sealed class McpEventTests
{
    private const string EventName = "reference.signal";
    private const string Modern = "2026-07-28";
    private const string Legacy = "2025-11-25";
    private const string WriteScopes = "reference.read reference.write";
    private const string SubscriptionScopes = "reference.read reference.events";

    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Modern)]
    [InlineData(Legacy)]
    public async Task Catalog_includes_only_configured_event_titles(string version)
    {
        var schema = JsonSerializer.SerializeToElement(new { type = "object" });
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddMcpServer().WithHttpTransport().WithMcpEventWebhooks(
            [
                new("mail.sent", "A message was sent.", schema, schema, _ => true),
                new("mail.received", "A new message arrived.", schema, schema, _ => true) { Title = "Email received" },
            ],
            _ => "test");
        await using var app = builder.Build();
        app.MapMcp("/mcp");
        await app.StartAsync(TestCancellation);
        using var http = app.GetTestClient();
        await using var client = await ConnectAsync(http, version: version);
        var list = await SendAsync(client, EventProtocolConstants.ListMethod);
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "events-list.json");
        JsonNode.DeepEquals(list["events"], JsonNode.Parse(await File.ReadAllTextAsync(fixture, TestCancellation))).ShouldBeTrue();
        list["resultType"]?.GetValue<string>().ShouldBe(version == Modern ? "complete" : null);
    }

    [Theory]
    [InlineData(Modern)]
    [InlineData(Legacy)]
    public async Task Discovers_the_webhook_only_catalog_and_delivers_a_signed_event(string version)
    {
        await using var receiver = await Receiver.StartAsync();
        await using var factory = CreateReferenceServer(receiver);
        using var http = factory.CreateClient();
        await using var client = await ConnectAsync(http, version: version);

        JsonSerializer.SerializeToNode(client.ServerCapabilities.Extensions![EventProtocolConstants.ExtensionId])
            .ShouldBeOfType<JsonObject>().Count.ShouldBe(0);
        var list = await SendAsync(client, EventProtocolConstants.ListMethod);
        var definition = list["events"]!.AsArray().Single()!;
        definition["name"]!.GetValue<string>().ShouldBe(EventName);
        definition["delivery"]!.AsArray().Select(mode => mode!.GetValue<string>()).ShouldBe(["webhook"]);
        definition["inputSchema"]!["type"]!.GetValue<string>().ShouldBe("object");
        definition["payloadSchema"]!["properties"]!["synthetic"]!["const"]!.GetValue<bool>().ShouldBeTrue();
        list["resultType"]?.GetValue<string>().ShouldBe(version == Modern ? "complete" : null);
        foreach (var method in new[] { "events/poll", "events/stream" })
        {
            if (version == Modern)
            {
                var error = await Should.ThrowAsync<HttpRequestException>(() => SendAsync(client, method));
                error.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            }
            else
            {
                await ExpectErrorAsync(client, method, null, (int)McpErrorCode.MethodNotFound);
            }
        }

        var result = await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
        var id = result["id"]!.GetValue<string>();
        result["refreshBefore"]!.GetValue<DateTimeOffset>().ShouldBe(receiver.Clock.UtcNow.AddMinutes(5));
        result["cursor"].ShouldBeNull();
        var verified = receiver.Verifications.ShouldHaveSingleItem();
        verified.SubscriptionId.ShouldBe(id);
        verified.MessageId.ShouldStartWith("msg_verification_");
        verified.Body["challenge"]!.GetValue<string>().ShouldNotBeNullOrEmpty();

        receiver.Clock.Advance(TimeSpan.FromMinutes(1));
        var refresh = await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
        refresh["id"]!.GetValue<string>().ShouldBe(id);
        refresh["refreshBefore"]!.GetValue<DateTimeOffset>().ShouldBe(receiver.Clock.UtcNow.AddMinutes(5));
        receiver.Verifications.Count.ShouldBe(1);
        var store = factory.Services.GetRequiredService<IEventSubscriptionStore>();
        var subscription = await store.FindByIdAsync(id, TestCancellation);
        subscription!.ProtectedSecret.ShouldNotBe(receiver.SigningKey);

        await PublishDemoAsync(http);

        var delivery = receiver.Deliveries.ShouldHaveSingleItem();
        delivery.SubscriptionId.ShouldBe(id);
        delivery.Body["name"]!.GetValue<string>().ShouldBe(EventName);
        delivery.Body["timestamp"]!.GetValue<DateTimeOffset>().ShouldBe(receiver.Clock.UtcNow);
        delivery.Body["data"]!["synthetic"]!.GetValue<bool>().ShouldBeTrue();
        delivery.Body["eventId"]!.GetValue<string>().ShouldStartWith("evt_");
        delivery.MessageId.ShouldStartWith("msg_");
        receiver.Processed.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Retries_transient_failure_and_deduplicates_upstream_ids_per_subscription_at_the_receiver()
    {
        await using var receiver = await Receiver.StartAsync();
        receiver.FailFirstDelivery = true;
        await using var factory = CreateReferenceServer(receiver);
        using var http = factory.CreateClient();
        await using var client = await ConnectAsync(http);
        await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
        await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters("/second"));

        var publisher = factory.Services.GetRequiredService<EventWebhookPublisher>();
        var envelope = new EventEnvelope(
            "synthetic-upstream-id",
            EventName,
            receiver.Clock.UtcNow,
            JsonSerializer.SerializeToElement(new { synthetic = true }));
        await publisher.PublishAsync(envelope, _ => true, TestCancellation);

        var initial = receiver.Deliveries.ToArray();
        initial.Length.ShouldBe(3);
        initial.Select(attempt => attempt.Body["eventId"]!.GetValue<string>()).Distinct().ShouldBe([envelope.EventId]);
        var retried = initial.GroupBy(attempt => attempt.SubscriptionId).Single(group => group.Count() == 2).ToArray();
        retried[0].MessageId.ShouldBe(retried[1].MessageId);
        retried[0].RawBody.ShouldBe(retried[1].RawBody);
        retried[0].Timestamp.ShouldNotBe(retried[1].Timestamp);
        retried[0].Signature.ShouldNotBe(retried[1].Signature);

        await publisher.PublishAsync(envelope, _ => true, TestCancellation);

        receiver.Deliveries.Count.ShouldBe(5);
        receiver.Deliveries.Select(attempt => attempt.MessageId).Distinct().Count().ShouldBe(4);
        receiver.Processed.Count.ShouldBe(2);
        receiver.Processed.Keys.Select(key => key.SubscriptionId).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task Rejects_unauthorized_invalid_and_unverified_subscriptions()
    {
        await using var receiver = await Receiver.StartAsync();
        await using var factory = CreateReferenceServer(receiver);
        using var http = factory.CreateClient();
        await using var denied = await ConnectAsync(http, scopes: "reference.read");
        await ExpectErrorAsync(denied, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters(), -32024);
        receiver.Verifications.ShouldBeEmpty();

        await using var client = await ConnectAsync(http);
        var invalid = receiver.SubscribeParameters();
        invalid["arguments"] = new JsonObject { ["unknownFilter"] = true };
        await ExpectErrorAsync(client, EventProtocolConstants.SubscribeMethod, invalid, -32602);
        invalid = receiver.SubscribeParameters();
        invalid["delivery"]!["secret"] = MakeSigningKey(8);
        await ExpectErrorAsync(client, EventProtocolConstants.SubscribeMethod, invalid, -32602);
        invalid = receiver.SubscribeParameters();
        invalid["delivery"]!["url"] = "http://example.invalid/events";
        await ExpectErrorAsync(client, EventProtocolConstants.SubscribeMethod, invalid, -32602);
        invalid = receiver.SubscribeParameters();
        invalid["delivery"]!["mode"] = "poll";
        await ExpectErrorAsync(client, EventProtocolConstants.SubscribeMethod, invalid, -32026);
        invalid = receiver.SubscribeParameters();
        invalid["delivery"]!["url"] = "https://127.0.0.1/events";
        var rejected = await ExpectErrorAsync(client, EventProtocolConstants.SubscribeMethod, invalid, -32027);
        rejected.Data["reason"].ShouldBe("challenge_failed");
        receiver.Verifications.ShouldBeEmpty();

        var failedChallenge = await ExpectErrorAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters("/bad-echo"), -32027);
        failedChallenge.Data["reason"].ShouldBe("challenge_failed");
        receiver.Verifications.ShouldHaveSingleItem();
        await PublishDemoAsync(http);
        receiver.Deliveries.ShouldBeEmpty();
        var store = factory.Services.GetRequiredService<IEventSubscriptionStore>();
        (await store.FindByIdAsync(receiver.Verifications.Single().SubscriptionId, TestCancellation)).ShouldBeNull();
    }

    [Fact]
    public async Task Unsubscribe_is_owner_scoped_and_expiry_stops_delivery()
    {
        await using var receiver = await Receiver.StartAsync();
        await using var factory = CreateReferenceServer(receiver);
        using var http = factory.CreateClient();
        await using var owner = await ConnectAsync(http);
        await using var otherTenant = await ConnectAsync(http, tenant: "other");
        await SendAsync(owner, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
        var cancel = new JsonObject { ["name"] = EventName, ["delivery"] = new JsonObject { ["url"] = receiver.CallbackUrl() } };

        var notFound = await ExpectErrorAsync(otherTenant, EventProtocolConstants.UnsubscribeMethod, (JsonObject)cancel.DeepClone(), -32023);
        notFound.Data["kind"].ShouldBe("subscription");
        await PublishDemoAsync(http);
        receiver.Deliveries.Count.ShouldBe(1);

        await SendAsync(owner, EventProtocolConstants.UnsubscribeMethod, (JsonObject)cancel.DeepClone());
        await ExpectErrorAsync(owner, EventProtocolConstants.UnsubscribeMethod, (JsonObject)cancel.DeepClone(), -32023);
        await PublishDemoAsync(http);
        receiver.Deliveries.Count.ShouldBe(1);

        var expiring = await SendAsync(owner, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters(ttlMs: 1000));
        receiver.Clock.Advance(TimeSpan.FromSeconds(1));
        await PublishDemoAsync(http);
        receiver.Deliveries.Count.ShouldBe(1);
        var store = factory.Services.GetRequiredService<IEventSubscriptionStore>();
        (await store.FindByIdAsync(expiring["id"]!.GetValue<string>(), TestCancellation)).ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Replacement_stops_pending_retries_even_if_the_same_key_is_resubscribed(bool expire)
    {
        await using var receiver = await Receiver.StartAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        receiver.OnFirstDeliveryFailure = async () =>
        {
            failed.SetResult();
            await release.Task.WaitAsync(TestCancellation);
        };
        await using var factory = CreateReferenceServer(receiver);
        using var http = factory.CreateClient();
        await using var client = await ConnectAsync(http);
        var subscribed = await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
        var pending = PublishDemoAsync(http);

        try
        {
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestCancellation);
            if (expire)
            {
                receiver.Clock.Advance(TimeSpan.FromMinutes(5));
            }
            else
            {
                var cancel = new JsonObject { ["name"] = EventName, ["delivery"] = new JsonObject { ["url"] = receiver.CallbackUrl() } };
                await SendAsync(client, EventProtocolConstants.UnsubscribeMethod, cancel);
            }

            var replacement = await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
            replacement["id"]!.GetValue<string>().ShouldBe(subscribed["id"]!.GetValue<string>());
        }
        finally
        {
            release.SetResult();
            await pending;
        }

        receiver.Deliveries.Count.ShouldBe(1);
        await PublishDemoAsync(http);
        receiver.Deliveries.Count.ShouldBe(2);
        receiver.Processed.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Revoked_delivery_access_stops_an_active_subscription_from_receiving_events()
    {
        await using var receiver = await Receiver.StartAsync();
        var authorization = new DeliveryAuthorization();
        await using var factory = CreateReferenceServer(receiver, authorization);
        using var http = factory.CreateClient();
        await using var client = await ConnectAsync(http);
        await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
        await PublishDemoAsync(http);

        authorization.AllowDelivery = false;
        await PublishDemoAsync(http);

        receiver.Deliveries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Rotation_retires_only_the_previous_key_at_the_original_boundary()
    {
        await using var receiver = await Receiver.StartAsync();
        await using var factory = CreateReferenceServer(receiver);
        using var http = factory.CreateClient();
        await using var client = await ConnectAsync(http);
        var store = factory.Services.GetRequiredService<IEventSubscriptionStore>();
        var oldKey = receiver.SigningKey;
        var first = await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
        var id = first["id"]!.GetValue<string>();
        var original = (await store.FindByIdAsync(id, TestCancellation))!;
        receiver.SigningKey = MakeSigningKey(32);
        var rotated = await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters(ttlMs: 600_000));
        rotated["id"]!.GetValue<string>().ShouldBe(id);
        var active = (await store.FindByIdAsync(id, TestCancellation))!;
        active.WebhookActivationId.ShouldBe(original.WebhookActivationId);
        active.PreviousSecretExpiresAt.ShouldBe(receiver.Clock.UtcNow.AddMinutes(5));

        receiver.Clock.Advance(TimeSpan.FromMinutes(4));
        await SendAsync(client, EventProtocolConstants.SubscribeMethod, receiver.SubscribeParameters());
        await PublishDemoAsync(http);
        var before = receiver.Deliveries.ShouldHaveSingleItem();
        before.Signature.Split(' ').ShouldBe(new[] { Signature(before, receiver.SigningKey), Signature(before, oldKey) }, ignoreOrder: true);

        receiver.Clock.Advance(TimeSpan.FromMinutes(1));
        await PublishDemoAsync(http);
        var boundary = receiver.Deliveries.Last();
        receiver.Deliveries.Count.ShouldBe(2);
        boundary.Signature.ShouldBe(Signature(boundary, receiver.SigningKey));
    }

    private static string Signature(Attempt attempt, string key)
    {
        var signed = Encoding.UTF8.GetBytes($"{attempt.MessageId}.{attempt.Timestamp}.").Concat(attempt.RawBody).ToArray();
        return $"v1,{Convert.ToBase64String(HMACSHA256.HashData(Convert.FromBase64String(key[6..]), signed))}";
    }

    private static WebApplicationFactory<Program> CreateReferenceServer(Receiver receiver, IEventAuthorizationService? authorization = null)
    {
        var factory = new LoopbackFactory().WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IEventClock>(receiver.Clock));
            services.Replace(ServiceDescriptor.Singleton<ICallbackEndpointValidator>(new LocalCallbackValidator(receiver)));
            if (authorization is not null)
            {
                services.Replace(ServiceDescriptor.Singleton(authorization));
            }
        }));
        factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        return factory;
    }

    private static Task<McpClient> ConnectAsync(
        HttpClient http, string tenant = "demo", string scopes = SubscriptionScopes, string version = Modern) =>
        McpClient.CreateAsync(
            new HttpClientTransport(
                new HttpClientTransportOptions
                {
                    Endpoint = new Uri(http.BaseAddress!, "/mcp"),
                    TransportMode = HttpTransportMode.StreamableHttp,
                    EnableStandaloneGetStream = false,
                    AdditionalHeaders = DemoHeaders(tenant, scopes),
                },
                http),
            new McpClientOptions
            {
                ProtocolVersion = version,
                ClientInfo = new Implementation { Name = "webhook-test", Version = "1.0" },
            },
            cancellationToken: TestCancellation);

    private static Dictionary<string, string> DemoHeaders(string tenant, string scopes) => new()
    {
        ["X-Demo-User"] = "test-user",
        ["X-Demo-Tenant"] = tenant,
        ["X-Demo-Scopes"] = scopes,
    };

    private static async Task PublishDemoAsync(HttpClient http)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/events/demo");
        foreach (var header in DemoHeaders("demo", WriteScopes))
        {
            request.Headers.Add(header.Key, header.Value);
        }

        using var response = await http.SendAsync(request, TestCancellation);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static async Task<JsonObject> SendAsync(McpClient client, string method, JsonObject? parameters = null)
    {
#pragma warning disable MCPEXP002 // Public SDK routing header support for custom methods.
        var response = await client.SendRequestAsync(
            new JsonRpcRequest
            {
                Method = method,
                Params = parameters,
                Context = new JsonRpcMessageContext { RoutingName = parameters?["name"]?.GetValue<string>() },
            },
            TestCancellation);
#pragma warning restore MCPEXP002
        return response.Result.ShouldBeOfType<JsonObject>();
    }

    private static async Task<McpProtocolException> ExpectErrorAsync(McpClient client, string method, JsonObject? parameters, int code)
    {
        var error = await Should.ThrowAsync<McpProtocolException>(() => SendAsync(client, method, parameters));
        ((int)error.ErrorCode).ShouldBe(code);
        return error;
    }

    private static string MakeSigningKey(int bytes) => $"whsec_{Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes))}";

    private sealed class LocalCallbackValidator(Receiver receiver) : ICallbackEndpointValidator
    {
        private readonly CallbackEndpointValidator standardValidator = new();

        public ValueTask<ValidatedCallbackEndpoint> ValidateAsync(Uri callbackUrl, CancellationToken cancellationToken = default)
        {
            if (callbackUrl.Scheme == Uri.UriSchemeHttps && callbackUrl.Host == "receiver.test" &&
                callbackUrl.Port == receiver.Address.Port && callbackUrl.AbsolutePath is "/" or "/second" or "/bad-echo")
            {
                // Route only this fixture's synthetic callback to its loopback HTTP listener.
                return ValueTask.FromResult(new ValidatedCallbackEndpoint(new Uri(receiver.Address, callbackUrl.PathAndQuery), IPAddress.Loopback));
            }

            return standardValidator.ValidateAsync(callbackUrl, cancellationToken);
        }
    }

    private sealed class TestClock : IEventClock
    {
        private long ticks = DateTimeOffset.UtcNow.UtcTicks;

        public DateTimeOffset UtcNow => new(Interlocked.Read(ref ticks), TimeSpan.Zero);

        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref ticks, elapsed.Ticks);
    }

    private sealed class DeliveryAuthorization : IEventAuthorizationService
    {
        private volatile bool allowDelivery = true;

        public bool AllowDelivery
        {
            get => allowDelivery;
            set => allowDelivery = value;
        }

        public ValueTask<bool> CanSubscribeAsync(string principalId, string eventName, Uri callbackUrl, CancellationToken cancellationToken) =>
            ValueTask.FromResult(true);

        public ValueTask<bool> CanDeliverAsync(EventSubscription subscription, CancellationToken cancellationToken) =>
            ValueTask.FromResult(AllowDelivery);
    }

    private sealed record Attempt(string SubscriptionId, string MessageId, string Timestamp, string Signature, byte[] RawBody, JsonObject Body);

    private sealed class Receiver(WebApplication app) : IAsyncDisposable
    {
        private int eventAttempts;

        public string SigningKey { get; set; } = MakeSigningKey(32);
        public Uri Address => new(app.Urls.Single());
        public TestClock Clock { get; } = new();
        public ConcurrentQueue<Attempt> Verifications { get; } = new();
        public ConcurrentQueue<Attempt> Deliveries { get; } = new();
        public ConcurrentDictionary<(string SubscriptionId, string EventId), byte> Processed { get; } = new();
        public bool FailFirstDelivery { get; set; }
        public Func<Task>? OnFirstDeliveryFailure { get; set; }

        public static async Task<Receiver> StartAsync()
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
            var app = builder.Build();
            var receiver = new Receiver(app);
            app.MapPost("/{**callback}", (Delegate)receiver.ReceiveAsync);
            await app.StartAsync(TestCancellation);
            return receiver;
        }

        public string CallbackUrl(string path = "/") => new UriBuilder("https", "receiver.test", Address.Port, path).Uri.AbsoluteUri;

        public JsonObject SubscribeParameters(string path = "/", long ttlMs = 300_000) => new()
        {
            ["name"] = EventName,
            ["delivery"] = new JsonObject
            {
                ["mode"] = "webhook",
                ["url"] = CallbackUrl(path),
                ["secret"] = SigningKey,
            },
            ["ttlMs"] = ttlMs,
        };

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }

        private async Task<IResult> ReceiveAsync(HttpContext context)
        {
            using var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer, context.RequestAborted);
            var rawBody = buffer.ToArray();
            var headers = context.Request.Headers;
            var messageId = headers["webhook-id"].ToString();
            var timestamp = headers["webhook-timestamp"].ToString();
            var signature = headers["webhook-signature"].ToString();
            var subscriptionId = headers[EventProtocolConstants.SubscriptionIdHeader].ToString();
            var signed = Encoding.UTF8.GetBytes($"{messageId}.{timestamp}.").Concat(rawBody).ToArray();
            var expected = $"v1,{Convert.ToBase64String(HMACSHA256.HashData(Convert.FromBase64String(SigningKey[6..]), signed))}";
            if (string.IsNullOrEmpty(messageId) || string.IsNullOrEmpty(subscriptionId) ||
                !long.TryParse(timestamp, CultureInfo.InvariantCulture, out var seconds) ||
                Math.Abs(Clock.UtcNow.ToUnixTimeSeconds() - seconds) > 300 ||
                !signature.Split(' ').Any(value => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(expected))))
            {
                return Results.Unauthorized();
            }

            var body = JsonNode.Parse(rawBody)!.AsObject();
            var attempt = new Attempt(subscriptionId, messageId, timestamp, signature, rawBody, body);
            if (body["type"]?.GetValue<string>() == "verification")
            {
                Verifications.Enqueue(attempt);
                var response = context.Request.Path == "/bad-echo" ? "incorrect" : body["challenge"]!.GetValue<string>();
                return Results.Json(new { challenge = response });
            }

            Deliveries.Enqueue(attempt);
            if (Interlocked.Increment(ref eventAttempts) == 1 && (FailFirstDelivery || OnFirstDeliveryFailure is not null))
            {
                if (OnFirstDeliveryFailure is { } onFailure)
                {
                    await onFailure();
                }

                Clock.Advance(TimeSpan.FromSeconds(1));
                context.Response.Headers.RetryAfter = "1";
                return Results.StatusCode(503);
            }

            Processed.TryAdd((subscriptionId, body["eventId"]!.GetValue<string>()), 0);
            return Results.NoContent();
        }
    }
}
