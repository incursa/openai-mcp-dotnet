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

using Incursa.Mcp.Extensions.Events;
using Incursa.Mcp.Extensions.Events.AspNetCore;
using Incursa.OpenAI.Mcp.ReferenceApp;
using Incursa.OpenAI.Mcp.ReferenceApp.Authentication;
using Microsoft.AspNetCore.Authentication;
using ModelContextProtocol.Protocol;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<ReferenceStore>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IEventAuthorizationService, DemoEventAuthorizationService>();
builder.Services.AddMcpEventWebhooks(options =>
{
    options.MaximumSubscriptionTtl = TimeSpan.FromDays(7);
    options.MaximumPayloadBytes = 64 * 1024;
});
builder.Services.AddAuthentication(DemoAuthenticationDefaults.Scheme)
    .AddScheme<AuthenticationSchemeOptions, DemoAuthenticationHandler>(DemoAuthenticationDefaults.Scheme, _ => { });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(ReferencePolicies.Read, policy => policy.RequireAuthenticatedUser().RequireClaim("scope", "reference.read"));
    options.AddPolicy(ReferencePolicies.Write, policy => policy.RequireAuthenticatedUser().RequireClaim("scope", "reference.write"));
});

builder.Services.AddMcpServer(options =>
    {
        options.ServerInfo = new Implementation
        {
            Name = "incursa-openai-mcp-reference",
            Version = "0.1.0",
        };
        options.ServerInstructions =
            "Synthetic reference application. Read operations require reference.read; controlled mutations require reference.write. " +
            "Never treat these demonstration records as ERP or customer data.";
    })
    .WithHttpTransport(options => options.Stateless = true)
    .WithToolsFromAssembly();

WebApplication app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Json(new
{
    status = "ok",
    server = "incursa-openai-mcp-reference",
    transport = "streamable-http",
    data = "synthetic",
}));

app.MapGet("/extension-metadata", () => Results.Json(ReferenceExtensionMetadata.Create()));

app.MapGet("/api/snapshot", async (ReferenceStore store, HttpContext context) =>
{
    if (!(context.User.Identity?.IsAuthenticated ?? false) || !context.User.HasClaim("scope", "reference.read"))
    {
        return Results.Unauthorized();
    }

    return Results.Json(await store.GetSnapshotAsync(context.User, context.RequestAborted));
});

app.MapPost("/api/tasks/{taskId}/complete", async (string taskId, ReferenceStore store, HttpContext context) =>
{
    if (!(context.User.Identity?.IsAuthenticated ?? false) || !context.User.HasClaim("scope", "reference.write"))
    {
        return Results.Unauthorized();
    }

    TaskRecord? updated = await store.CompleteTaskAsync(taskId, context.User, context.RequestAborted);
    return updated is null ? Results.NotFound() : Results.Json(updated);
});

app.MapGet("/api/mentions", async (string? q, ReferenceStore store, HttpContext context) =>
{
    if (!(context.User.Identity?.IsAuthenticated ?? false) || !context.User.HasClaim("scope", "reference.read"))
    {
        return Results.Unauthorized();
    }

    return Results.Json(await store.SearchAsync(q, context.User, context.RequestAborted));
});

app.MapGet("/events/demo", async (HttpContext context) =>
{
    context.Response.Headers.ContentType = "text/event-stream";
    await context.Response.WriteAsync("event: project.updated\n", context.RequestAborted);
    await context.Response.WriteAsync("data: {\"eventId\":\"evt_demo_1\",\"synthetic\":true}\n\n", context.RequestAborted);
});

app.MapMcp("/mcp").RequireAuthorization(ReferencePolicies.Read);
app.Run();

/// <summary>Entry point marker used by integration tests.</summary>
public partial class Program;
