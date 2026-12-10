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
        Func<OpenAiMentionSearchParams, RequestContext<CallToolRequestParams>, CancellationToken, Task<OpenAiMentionSearchResult>> search)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(search);

        var tool = McpServerTool.Create(
            async ([Description("Search text, which may be empty.")] string query,
                RequestContext<CallToolRequestParams> context, CancellationToken cancellationToken) =>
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
        return builder.WithTools([tool])
            .WithOpenAiCapabilities(new OpenAiServerCapabilities().AddMentions(tool.ProtocolTool.Name));
    }
}
