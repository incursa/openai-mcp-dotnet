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

using System.Security.Claims;
using System.Text.Json;
using Incursa.Mcp.Extensions.Events;
using Incursa.Mcp.Extensions.Events.AspNetCore;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

internal static class ReferenceEvent
{
    public const string Name = "reference.signal";

    public static WebhookEventDefinition Definition { get; } = new(
        Name,
        "A synthetic signal emitted by the reference server.",
        JsonSerializer.Deserialize<JsonElement>("""{"type":"object","additionalProperties":false}"""),
        JsonSerializer.Deserialize<JsonElement>("""
            {"type":"object","properties":{"synthetic":{"const":true}},"required":["synthetic"],"additionalProperties":false}
            """),
        arguments => !arguments.EnumerateObject().Any());

    public static string? GetPrincipalId(ClaimsPrincipal user)
    {
        var subject = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var tenant = user.FindFirstValue("tenant_id");
        return subject is null || tenant is null ? null : JsonSerializer.Serialize(new[] { tenant, subject });
    }

    public static async Task<IResult> PublishAsync(
        EventWebhookPublisher publisher, IEventClock clock, HttpContext context)
    {
        var principalId = GetPrincipalId(context.User);
        var envelope = new EventEnvelope(
            $"evt_{Guid.NewGuid():N}",
            Name,
            clock.UtcNow,
            JsonSerializer.SerializeToElement(new { synthetic = true }));
        await publisher.PublishAsync(envelope, subscription => subscription.PrincipalId == principalId, context.RequestAborted);
        return Results.NoContent();
    }
}
