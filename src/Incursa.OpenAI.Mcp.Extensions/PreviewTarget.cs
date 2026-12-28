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
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Opens a same-server MCP App tool or reads a linked MCP resource.</summary>
[JsonConverter(typeof(PreviewTargetConverter))]
public sealed record OpenAiPreviewTarget
{
    public OpenAiPreviewTarget(string name, JsonObject? arguments = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Arguments = arguments;
    }

    public OpenAiPreviewTarget(ResourceLinkBlock link)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentException.ThrowIfNullOrWhiteSpace(link.Name);
        if (!Uri.IsWellFormedUriString(link.Uri, UriKind.Absolute))
        {
            throw new ArgumentException("Expected an absolute resource link URI.", nameof(link));
        }

        Link = link;
    }

    public string? Name { get; }

    public JsonObject? Arguments { get; }

    public ResourceLinkBlock? Link { get; }
}

internal sealed class PreviewTargetConverter : JsonConverter<OpenAiPreviewTarget>
{
    public override OpenAiPreviewTarget Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var target = JsonNode.Parse(ref reader) as JsonObject ?? throw new JsonException("Expected a preview target.");
        if (target["type"] is JsonValue discriminator && discriminator.TryGetValue<string>(out var type))
        {
            if (type == "resource_link" && target.Deserialize<ContentBlock>(options) is ResourceLinkBlock link &&
                !string.IsNullOrWhiteSpace(link.Name) && Uri.IsWellFormedUriString(link.Uri, UriKind.Absolute))
            {
                return new OpenAiPreviewTarget(link);
            }

            if (type == "mcp_app_tool" && target["name"] is JsonValue value && value.TryGetValue<string>(out var name) &&
                !string.IsNullOrWhiteSpace(name) && target.All(pair => pair.Key is "type" or "name" or "arguments") &&
                (!target.ContainsKey("arguments") || target["arguments"] is JsonObject))
            {
                return new OpenAiPreviewTarget(name, target["arguments"] as JsonObject);
            }
        }

        throw new JsonException("Expected a named MCP App tool or resource link.");
    }

    public override void Write(Utf8JsonWriter writer, OpenAiPreviewTarget value, JsonSerializerOptions options)
    {
        if (value.Link is { } link)
        {
            JsonSerializer.Serialize<ContentBlock>(writer, link, options);
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("type", "mcp_app_tool");
        writer.WriteString("name", value.Name);
        if (value.Arguments is { } arguments)
        {
            writer.WritePropertyName("arguments");
            arguments.WriteTo(writer, options);
        }

        writer.WriteEndObject();
    }
}
