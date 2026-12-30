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
using ModelContextProtocol.Protocol;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Portable MCP Apps entrypoints that open a tool with empty arguments.</summary>
public enum McpAppEntrypoint
{
    Global,
    Thread,
}

/// <summary>Display modes supported by the MCP Apps resource contract.</summary>
public enum McpAppDisplayMode
{
    Inline,
    Fullscreen,
    Pip,
}

/// <summary>Opt-in MCP Apps metadata under _meta.ui, independent of openai/ui.</summary>
public static class McpAppMetadataExtensions
{
    /// <summary>Declares how a user can open a tool's view. The tool must accept {}.</summary>
    public static Tool WithMcpAppEntrypoints(this Tool tool, string resourceUri, params McpAppEntrypoint[] entrypoints)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(entrypoints);
        if (entrypoints.Length == 0)
        {
            throw new ArgumentException("Specify at least one entrypoint.", nameof(entrypoints));
        }

        if (!Uri.TryCreate(resourceUri, UriKind.Absolute, out _) || !resourceUri.StartsWith("ui://", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("An entrypoint requires a ui:// resource.", nameof(resourceUri));
        }

        var schema = tool.InputSchema;
        if ((schema.TryGetProperty("required", out var required) &&
             (required.ValueKind != JsonValueKind.Array || required.GetArrayLength() != 0)) ||
            (schema.TryGetProperty("minProperties", out var minimum) &&
             (minimum.ValueKind != JsonValueKind.Number || minimum.GetDouble() > 0)))
        {
            throw new ArgumentException("An entrypoint tool must accept empty arguments.", nameof(tool));
        }

        var entries = new JsonArray();
        foreach (var entrypoint in entrypoints.Distinct())
        {
            var type = entrypoint switch
            {
                McpAppEntrypoint.Global => "global",
                McpAppEntrypoint.Thread => "thread",
                _ => throw new ArgumentOutOfRangeException(nameof(entrypoints)),
            };
            entries.Add(new JsonObject { ["type"] = type });
        }

        tool.Meta ??= new JsonObject();
        var ui = tool.Meta["ui"] ??= new JsonObject();
        ui["resourceUri"] = resourceUri;
        ui["entrypoints"] = entries;
        return tool;
    }

    /// <summary>Declares supported modes and a preferred initial mode on a UI resource listing.</summary>
    public static Resource WithMcpAppDisplayModes(
        this Resource resource,
        IEnumerable<McpAppDisplayMode>? availableDisplayModes = null,
        McpAppDisplayMode? preferredDisplayMode = null)
    {
        ArgumentNullException.ThrowIfNull(resource);
        resource.Meta = SetDisplayModes(resource.Meta, availableDisplayModes, preferredDisplayMode);
        return resource;
    }

    /// <summary>Declares display modes on a UI resource content item, which takes precedence over the listing.</summary>
    public static ResourceContents WithMcpAppDisplayModes(
        this ResourceContents resource,
        IEnumerable<McpAppDisplayMode>? availableDisplayModes = null,
        McpAppDisplayMode? preferredDisplayMode = null)
    {
        ArgumentNullException.ThrowIfNull(resource);
        resource.Meta = SetDisplayModes(resource.Meta, availableDisplayModes, preferredDisplayMode);
        return resource;
    }

    private static JsonObject? SetDisplayModes(JsonObject? meta, IEnumerable<McpAppDisplayMode>? available, McpAppDisplayMode? preferred)
    {
        if (available is null && preferred is null)
        {
            return meta;
        }

        var modes = available?.Distinct().Select(ToWireValue).ToArray();
        var preference = preferred.HasValue ? ToWireValue(preferred.Value) : meta?["ui"]?["preferredDisplayMode"]?.GetValue<string>();
        var supported = modes ?? meta?["ui"]?["availableDisplayModes"]?.AsArray().Select(mode => mode!.GetValue<string>()).ToArray();
        if (preference is not null && supported is not null && !supported.Contains(preference, StringComparer.Ordinal))
        {
            throw new ArgumentException("The preferred display mode must be included in available display modes.", nameof(preferred));
        }

        meta ??= new JsonObject();
        var ui = meta["ui"] ??= new JsonObject();
        if (modes is not null)
        {
            ui["availableDisplayModes"] = new JsonArray(modes.Select(static mode => JsonValue.Create(mode)).ToArray());
        }

        if (preferred.HasValue)
        {
            ui["preferredDisplayMode"] = preference;
        }

        return meta;
    }

    private static string ToWireValue(McpAppDisplayMode mode) => mode switch
    {
        McpAppDisplayMode.Inline => "inline",
        McpAppDisplayMode.Fullscreen => "fullscreen",
        McpAppDisplayMode.Pip => "pip",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };
}
