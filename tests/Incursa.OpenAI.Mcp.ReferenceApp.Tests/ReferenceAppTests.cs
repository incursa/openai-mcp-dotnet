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

public sealed class ReferenceAppTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient client;

    public ReferenceAppTests(WebApplicationFactory<Program> factory) => client = factory.CreateClient();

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
    public async Task Extension_metadata_advertises_only_demonstrated_capabilities()
    {
        HttpResponseMessage response = await client.GetAsync("/extension-metadata", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.ShouldContain("openai/ui");
        body.ShouldContain("openai/settings");
        body.ShouldContain("openai/mentions");
        body.ShouldContain("ui://incursa-reference/index.html");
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
        task.Version.ShouldBeGreaterThan(1);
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
