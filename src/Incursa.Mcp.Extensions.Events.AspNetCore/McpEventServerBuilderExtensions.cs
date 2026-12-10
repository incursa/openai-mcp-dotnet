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
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Registers the SEP-3415 webhook delivery profile on the official MCP server.</summary>
public static class McpEventServerBuilderExtensions
{
    /// <summary>Registers a fixed catalog of emit-only events and enables authenticated webhook subscriptions.</summary>
    /// <param name="builder">The MCP server builder.</param>
    /// <param name="events">The events and their argument validators.</param>
    /// <param name="getPrincipalId">Maps an authenticated caller to a stable, tenant-scoped identity.</param>
    /// <param name="configure">Optional webhook service settings.</param>
    /// <returns>The same server builder.</returns>
    public static IMcpServerBuilder WithMcpEventWebhooks(
        this IMcpServerBuilder builder,
        IEnumerable<WebhookEventDefinition> events,
        Func<ClaimsPrincipal, string?> getPrincipalId,
        Action<McpEventOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(getPrincipalId);

        var catalog = events.ToDictionary(
            definition => definition.Name,
            definition => definition with { InputSchema = definition.InputSchema.Clone(), PayloadSchema = definition.PayloadSchema.Clone() },
            StringComparer.Ordinal);
        if (catalog.Count == 0 || catalog.Values.Any(definition =>
            string.IsNullOrWhiteSpace(definition.Name) || definition.ValidateArguments is null ||
            definition.InputSchema.ValueKind != JsonValueKind.Object || definition.PayloadSchema.ValueKind != JsonValueKind.Object))
        {
            throw new ArgumentException("Register at least one named event with object schemas and an argument validator.", nameof(events));
        }

        var handlers = new WebhookEventHandlers(catalog, getPrincipalId);
        builder.Services.AddMcpEventWebhooks(configure);
        builder.Services.Configure<McpServerOptions>(options =>
        {
            options.Capabilities ??= new ServerCapabilities();
            options.Capabilities.Extensions ??= new Dictionary<string, object>(StringComparer.Ordinal);
            options.Capabilities.Extensions.Add(EventProtocolConstants.ExtensionId, new JsonObject());

#pragma warning disable MCPEXP002 // Public SDK extension request handlers.
            options.RequestHandlers ??= [];
            options.RequestHandlers.Add(new() { Method = EventProtocolConstants.ListMethod, Handler = handlers.ListAsync });
            options.RequestHandlers.Add(new()
            {
                Method = EventProtocolConstants.SubscribeMethod, Handler = handlers.SubscribeAsync, RoutingNameParameter = "name",
            });
            options.RequestHandlers.Add(new()
            {
                Method = EventProtocolConstants.UnsubscribeMethod, Handler = handlers.UnsubscribeAsync, RoutingNameParameter = "name",
            });
#pragma warning restore MCPEXP002
        });
        return builder;
    }
}
