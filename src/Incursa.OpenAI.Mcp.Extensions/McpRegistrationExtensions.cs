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

using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Registers OpenAI extensions in the official MCP server catalog.</summary>
public static class McpRegistrationExtensions
{
    private static readonly JsonElement MentionOutputSchema = JsonSerializer.Deserialize<JsonElement>("""
        {
          "type": "object",
          "properties": {
            "items": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "type": {"const": "resource_link"},
                  "uri": {"type": "string", "format": "uri"},
                  "name": {"type": "string"}
                },
                "required": ["type", "uri", "name"]
              }
            }
          },
          "required": ["items"],
          "additionalProperties": false
        }
        """);

    /// <summary>Advertises capabilities implemented by the server through initialize and server/discover.</summary>
    public static IMcpServerBuilder WithOpenAiCapabilities(
        this IMcpServerBuilder builder,
        OpenAiServerCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(capabilities);

        var extensions = capabilities.ToCapabilities()["extensions"]!.AsObject();
        if (extensions.Count > 0)
        {
            builder.Services.Configure<McpServerOptions>(options =>
            {
                options.Capabilities ??= new ServerCapabilities();
                options.Capabilities.Extensions ??= new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var extension in extensions)
                {
                    options.Capabilities.Extensions[extension.Key] = extension.Value!.DeepClone();
                }
            });
        }

        return builder;
    }

    /// <summary>Registers a callable entrypoint tool and its fixed MCP Apps UI resource.</summary>
    public static IMcpServerBuilder WithOpenAiEntrypoints(
        this IMcpServerBuilder builder,
        McpServerTool tool,
        McpServerResource resource,
        params OpenAiEntryPoint[] entrypoints)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(resource);

        if (resource.ProtocolResource is not { } definition ||
            !Uri.TryCreate(definition.Uri, UriKind.Absolute, out var uri) || uri.Scheme != "ui")
        {
            throw new ArgumentException("An entrypoint requires a fixed ui:// resource.", nameof(resource));
        }

        if (definition.MimeType != "text/html;profile=mcp-app")
        {
            throw new ArgumentException("An entrypoint resource must use the text/html;profile=mcp-app MIME type.", nameof(resource));
        }

        tool.ProtocolTool.WithOpenAiEntrypoints(definition.Uri, entrypoints);
        return builder.WithTools([tool]).WithResources([resource]);
    }

    /// <summary>Registers a read-only app-visible mention search and advertises its actual tool name.</summary>
    public static IMcpServerBuilder WithOpenAiMentionSearch(
        this IMcpServerBuilder builder,
        string name,
        string description,
        Func<OpenAiMentionSearchParams, RequestContext<CallToolRequestParams>, CancellationToken, Task<OpenAiMentionSearchResult>> search) =>
        builder.WithOpenAiMentionSearch(name, description, search, null);

    /// <summary>Registers resource-link search with an optional nonblank composer hint before connecting.</summary>
    public static IMcpServerBuilder WithOpenAiMentionSearch(
        this IMcpServerBuilder builder,
        string name,
        string description,
        Func<OpenAiMentionSearchParams, RequestContext<CallToolRequestParams>, CancellationToken, Task<OpenAiMentionSearchResult>> search,
        string? searchHint)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(search);

        var tool = McpServerTool.Create(
            async (
                [Description("Search text, which may be empty.")] string query,
                RequestContext<CallToolRequestParams> context,
                CancellationToken cancellationToken) =>
            {
                if (query is null)
                {
                    throw new McpException("The query argument must be a string.");
                }

                var result = await search(new OpenAiMentionSearchParams(query), context, cancellationToken).ConfigureAwait(false);
                return new CallToolResult
                {
                    StructuredContent = JsonSerializer.SerializeToElement(result, OpenAiMcpJson.Default),
                };
            },
            new McpServerToolCreateOptions
            {
                Name = name,
                Description = description,
                UseStructuredContent = true,
                OutputSchema = MentionOutputSchema,
            });

        tool.ProtocolTool.AsOpenAiMentionSearch();
        var capabilities = new OpenAiServerCapabilities().AddMentions(tool.ProtocolTool.Name, searchHint);
        return builder.WithTools([tool]).WithOpenAiCapabilities(capabilities);
    }
}
