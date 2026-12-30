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
using System.Text.Json.Serialization;

namespace Incursa.Mcp.Extensions.Events;

/// <summary>Describes an event a server can emit.</summary>
public sealed record EventDefinition(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("schema")] JsonElement Schema)
{
    /// <summary>Gets the optional display title. Clients fall back to the event name when omitted.</summary>
    [JsonPropertyName("title")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; init; }
}

/// <summary>A cursor-paginated event definition page.</summary>
public sealed record EventDefinitionPage(
    [property: JsonPropertyName("events")] IReadOnlyList<EventDefinition> Events,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

/// <summary>Webhook transport capability advertised by this implementation.</summary>
public sealed record WebhookEventCapability(
    [property: JsonPropertyName("subscribe")] bool Subscribe = true,
    [property: JsonPropertyName("unsubscribe")] bool Unsubscribe = true,
    [property: JsonPropertyName("refresh")] bool Refresh = true);

/// <summary>Implemented Events capability. Poll and stream are intentionally absent.</summary>
public sealed record EventCapability(
    [property: JsonPropertyName("webhook")] WebhookEventCapability Webhook,
    [property: JsonPropertyName("listChanged")] bool ListChanged = false);

/// <summary>Creates or idempotently refreshes a webhook subscription.</summary>
public sealed record CreateEventSubscriptionRequest(
    string PrincipalId,
    Uri CallbackUrl,
    string EventName,
    JsonElement Arguments,
    TimeSpan RequestedTtl);

/// <summary>Cancels a subscription owned by a principal.</summary>
public sealed record CancelEventSubscriptionRequest(string PrincipalId, string SubscriptionId);

/// <summary>A durable webhook subscription.</summary>
public sealed record EventSubscription(
    string Id,
    string Identity,
    string PrincipalId,
    Uri CallbackUrl,
    string EventName,
    JsonElement Arguments,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string ProtectedSecret,
    string? PreviousProtectedSecret = null,
    DateTimeOffset? PreviousSecretExpiresAt = null,
    string? Cursor = null,
    bool Suspended = false)
{
    /// <summary>Gets or initializes the identifier for the lifetime of a verified webhook subscription across refreshes.</summary>
    public Guid? WebhookActivationId { get; init; }
}

/// <summary>Describes a webhook event and validates its application-defined subscription arguments.</summary>
public sealed record WebhookEventDefinition(
    string Name,
    string Description,
    JsonElement InputSchema,
    JsonElement PayloadSchema,
    Func<JsonElement, bool> ValidateArguments)
{
    /// <summary>Gets the optional display title. Clients fall back to the event name when omitted.</summary>
    [JsonPropertyName("title")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; init; }
}

/// <summary>An event instance delivered to a subscriber.</summary>
public sealed record EventEnvelope(
    [property: JsonPropertyName("eventId")] string EventId,
    [property: JsonPropertyName("event")] string EventName,
    [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("data")] JsonElement Data,
    [property: JsonPropertyName("cursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Cursor = null,
    [property: JsonPropertyName("truncated"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Truncated = false);
