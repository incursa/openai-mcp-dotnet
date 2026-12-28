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

    /// <summary>Requests additional desktop sandbox permissions on UI resource content. Standard permissions and CSP remain separate.</summary>
    public static ResourceContents WithOpenAiPermissions(
        this ResourceContents resource,
        bool localNetwork = false,
        bool loopbackNetwork = false)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (!localNetwork && !loopbackNetwork)
        {
            return resource;
        }

        resource.Meta ??= new JsonObject();
        var ui = resource.Meta[OpenAiMcpConstants.UiMetadata] ??= new JsonObject();
        var permissions = ui["permissions"] ??= new JsonObject();
        if (localNetwork)
        {
            permissions["localNetwork"] = new JsonObject();
        }

        if (loopbackNetwork)
        {
            permissions["loopbackNetwork"] = new JsonObject();
        }

        return resource;
    }

    /// <summary>Adds a preview target to a resource picker option.</summary>
    public static Resource WithOpenAiPreview(this Resource resource, OpenAiPreviewTarget target)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(target);
        (resource.Meta ??= new JsonObject())[OpenAiMcpConstants.PreviewMetadata] = new JsonObject
        {
            ["target"] = JsonSerializer.SerializeToNode(target, OpenAiMcpJson.Default),
        };
        return resource;
    }

    /// <summary>Adds an MCP icon to a model context text block.</summary>
    public static TextContentBlock WithOpenAiThumbnail(this TextContentBlock block, Icon icon)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(icon);
        ArgumentException.ThrowIfNullOrWhiteSpace(icon.Source);
        (block.Meta ??= new JsonObject())[OpenAiMcpConstants.ThumbnailMetadata] = JsonSerializer.SerializeToNode(icon, OpenAiMcpJson.Default);
        return block;
    }

    /// <summary>Adds optional attachment labels to a text, image or embedded resource block.</summary>
    public static T WithOpenAiPresentation<T>(this T block, string? title = null, string? description = null)
        where T : ContentBlock
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block is not (TextContentBlock or ImageContentBlock or EmbeddedResourceBlock))
        {
            throw new ArgumentException("Only text, images and embedded resources support presentation metadata.", nameof(block));
        }

        if (title is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(title);
            (block.Meta ??= new JsonObject())["openai/title"] = title;
        }

        if (description is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(description);
            (block.Meta ??= new JsonObject())["openai/description"] = description;
        }

        return block;
    }

    /// <summary>Groups related model-context blocks by title, including resource links.</summary>
    public static T WithOpenAiGroup<T>(this T block, string title)
        where T : ContentBlock
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        (block.Meta ??= new JsonObject())["openai/group"] = new JsonObject { ["title"] = title };
        return block;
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
