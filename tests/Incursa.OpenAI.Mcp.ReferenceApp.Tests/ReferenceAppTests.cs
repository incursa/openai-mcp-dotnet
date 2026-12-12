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

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using Xunit;

namespace Incursa.OpenAI.Mcp.ReferenceApp.Tests;

public sealed class ReferenceAppTests : IClassFixture<LoopbackFactory>
{
    private readonly HttpClient client;

    public ReferenceAppTests(LoopbackFactory factory) => client = factory.CreateClient();

    [Fact]
    public async Task Health_is_public_and_identifies_synthetic_server()
    {
        HttpResponseMessage response = await client.GetAsync("/health", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.ShouldContain("incursa-openai-mcp-reference");
        body.ShouldContain("synthetic");
    }

    [Fact]
    public async Task Snapshot_requires_authentication()
    {
        HttpResponseMessage response = await client.GetAsync("/api/snapshot", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Extension_metadata_is_served_through_mcp_only()
    {
        HttpResponseMessage response = await client.GetAsync("/extension-metadata", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Snapshot_is_tenant_scoped()
    {
        using HttpRequestMessage request = Authenticated(HttpMethod.Get, "/api/snapshot", "reference.read");
        HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        ReferenceSnapshot? snapshot = await response.Content.ReadFromJsonAsync<ReferenceSnapshot>(TestContext.Current.CancellationToken);
        snapshot.ShouldNotBeNull();
        snapshot.Customers.Count.ShouldBe(2);
        snapshot.Customers.ShouldAllBe(item => item.TenantId == "demo");
        snapshot.Tasks.ShouldNotContain(item => item.Id == "task_isolated");
    }

    [Fact]
    public async Task Controlled_write_requires_write_scope()
    {
        using HttpRequestMessage request = Authenticated(HttpMethod.Post, "/api/tasks/task_copy/complete", "reference.read");
        HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Controlled_write_updates_only_current_tenant()
    {
        using HttpRequestMessage request = Authenticated(HttpMethod.Post, "/api/tasks/task_copy/complete", "reference.read reference.write");
        HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        TaskRecord? task = await response.Content.ReadFromJsonAsync<TaskRecord>(TestContext.Current.CancellationToken);
        task.ShouldNotBeNull();
        task.Completed.ShouldBeTrue();
        task.Version.ShouldBe(2);
        using var repeated = Authenticated(HttpMethod.Post, "/api/tasks/task_copy/complete", "reference.read reference.write");
        using var retry = await client.SendAsync(repeated, TestContext.Current.CancellationToken);
        retry.EnsureSuccessStatusCode();
        (await retry.Content.ReadFromJsonAsync<TaskRecord>(TestContext.Current.CancellationToken)).ShouldBe(task);
    }

    [Fact]
    public async Task Concurrent_completions_transition_once_and_respect_tenant()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(async _ =>
        {
            using var request = Authenticated(HttpMethod.Post, "/api/tasks/task_layout/complete", "reference.write");
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<TaskRecord>(TestContext.Current.CancellationToken);
        }));
        results.ShouldAllBe(task => task != null && task.Completed && task.Version == 2);
        using var other = Authenticated(HttpMethod.Post, "/api/tasks/task_isolated/complete", "reference.write");
        using var missing = await client.SendAsync(other, TestContext.Current.CancellationToken);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("192.0.2.3", false)]
    [InlineData("::ffff:192.0.2.3", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    public async Task Demo_headers_require_a_known_local_peer(string? address, bool allowed)
    {
        await using var host = new LoopbackFactory { Peer = address is null ? null : IPAddress.Parse(address) };
        using var http = host.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var health = await http.GetAsync("/health", cancellationToken);
        health.StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var path in new[] { "/api/snapshot", "/api/tasks/task_copy/complete", "/api/events/demo", "/mcp" })
        {
            using var request = Authenticated(path == "/api/snapshot" ? HttpMethod.Get : HttpMethod.Post, path, "reference.read reference.write reference.events");
            request.Headers.Add("X-Forwarded-For", "127.0.0.1");
            using var response = await http.SendAsync(request, cancellationToken);
            if (!allowed)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            }
            else if (path != "/mcp")
            {
                response.EnsureSuccessStatusCode();
            }
            else
            {
                response.StatusCode.ShouldNotBe(HttpStatusCode.Unauthorized);
            }
        }
    }

    [Fact]
    public void Plugin_output_contains_the_declared_onboarding_and_project_skills()
    {
        var plugin = Path.Combine(AppContext.BaseDirectory, "plugin");
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(plugin, "plugin.json")));
        var onboarding = manifest.RootElement.GetProperty("extensions").GetProperty("com.openai").GetProperty("onboardingSkill").GetString();
        onboarding.ShouldBe("./skills/onboarding/SKILL.md");
        File.ReadAllText(Path.Combine(plugin, onboarding!)).ShouldNotBeNullOrWhiteSpace();
        File.ReadAllText(Path.Combine(plugin, "skills", "reference-projects", "SKILL.md")).ShouldNotBeNullOrWhiteSpace();
    }

    private static HttpRequestMessage Authenticated(HttpMethod method, string path, string scopes)
    {
        HttpRequestMessage request = new(method, path);
        request.Headers.Add("X-Demo-User", "test-user");
        request.Headers.Add("X-Demo-Tenant", "demo");
        request.Headers.Add("X-Demo-Scopes", scopes);
        return request;
    }
}
