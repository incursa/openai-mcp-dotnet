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

using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Additive helpers for official C# MCP SDK protocol types.</summary>
public static class McpSdkExtensions
{
    /// <summary>Adds validated OpenAI entrypoint metadata to an official SDK tool definition.</summary>
    public static Tool WithOpenAiEntrypoints(this Tool tool, string resourceUri, params OpenAiEntryPoint[] entrypoints)
    {
        ArgumentNullException.ThrowIfNull(tool);
        var additions = OpenAiUiMetadata.ForTool(resourceUri, entrypoints);
        tool.Meta = Merge(tool.Meta, additions);
        return tool;
    }

    /// <summary>Adds OpenAI display hints to an official SDK UI resource content item.</summary>
    public static ResourceContents WithOpenAiDisplayModes(
        this ResourceContents resource,
        IEnumerable<OpenAiDisplayMode>? availableDisplayModes = null,
        OpenAiDisplayMode? preferredDisplayMode = null)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var additions = OpenAiUiMetadata.ForResource(availableDisplayModes, preferredDisplayMode);
        resource.Meta = Merge(resource.Meta, additions);
        return resource;
    }

    /// <summary>Marks a search tool as read-only and app-visible, as required by composer mentions.</summary>
    public static Tool AsOpenAiMentionSearch(this Tool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        tool.Annotations ??= new ToolAnnotations();
        tool.Annotations.ReadOnlyHint = true;
        tool.Meta = Merge(
            tool.Meta,
            new JsonObject
            {
                ["ui"] = new JsonObject { ["visibility"] = new JsonArray("app") },
            });
        return tool;
    }

    private static JsonObject Merge(JsonObject? target, JsonObject additions)
    {
        target ??= new JsonObject();
        foreach (var addition in additions)
        {
            if (target[addition.Key] is JsonObject current && addition.Value is JsonObject incoming)
            {
                foreach (var item in incoming)
                {
                    current[item.Key] = item.Value?.DeepClone();
                }
            }
            else
            {
                target[addition.Key] = addition.Value?.DeepClone();
            }
        }

        return target;
    }
}
