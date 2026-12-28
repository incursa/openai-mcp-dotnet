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
using System.Text.Json.Serialization;

namespace Incursa.OpenAI.Mcp.Extensions;

public enum OpenAiDisplayMode
{
    Inline,
    Fullscreen,
}

/// <summary>Creates OpenAI UI metadata for MCP tools and UI resource content.</summary>
public static class OpenAiUiMetadata
{
    /// <summary>Builds metadata with one to four entrypoints, at most one of each type per tool.</summary>
    /// <remarks>This builder restriction is narrower than the upstream entrypoint array. Combine website patterns in one entrypoint.</remarks>
    public static JsonObject ForTool(string resourceUri, params OpenAiEntryPoint[] entrypoints)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceUri);
        ValidateEntrypoints(entrypoints);

        return new JsonObject
        {
            ["ui"] = new JsonObject { ["resourceUri"] = resourceUri },
            [OpenAiMcpConstants.UiMetadata] = new JsonObject
            {
                ["entrypoints"] = new JsonArray(entrypoints.Select(static value => value.ToJson()).ToArray()),
            },
        };
    }

    public static JsonObject ForResource(
        IEnumerable<OpenAiDisplayMode>? availableDisplayModes = null,
        OpenAiDisplayMode? preferredDisplayMode = null)
    {
        var metadata = new JsonObject();
        var modes = availableDisplayModes?.Distinct().ToArray();
        if (modes is { Length: > 0 })
        {
            metadata["availableDisplayModes"] = new JsonArray(
                modes.Select(static mode => JsonValue.Create(ToWireValue(mode))).ToArray());
        }

        if (preferredDisplayMode is not null)
        {
            if (modes is { Length: > 0 } && !modes.Contains(preferredDisplayMode.Value))
            {
                throw new ArgumentException("The preferred display mode must be included in available display modes.", nameof(preferredDisplayMode));
            }

            metadata["preferredDisplayMode"] = ToWireValue(preferredDisplayMode.Value);
        }

        return new JsonObject { [OpenAiMcpConstants.UiMetadata] = metadata };
    }

    internal static string ToWireValue(OpenAiDisplayMode value) => value switch
    {
        OpenAiDisplayMode.Inline => "inline",
        OpenAiDisplayMode.Fullscreen => "fullscreen",
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private static void ValidateEntrypoints(OpenAiEntryPoint[] entrypoints)
    {
        ArgumentNullException.ThrowIfNull(entrypoints);
        if (entrypoints.Length is < 1 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(entrypoints), "One to four entrypoints are allowed.");
        }

        if (entrypoints.Any(static entrypoint => entrypoint is null))
        {
            throw new ArgumentException("Entrypoints cannot contain null values.", nameof(entrypoints));
        }

        if (entrypoints.GroupBy(static value => value.Type, StringComparer.Ordinal).Any(static group => group.Count() > 1))
        {
            throw new ArgumentException("Entrypoint types must be unique.", nameof(entrypoints));
        }
    }
}

public abstract record OpenAiEntryPoint
{
    protected OpenAiEntryPoint(string type) => Type = type;

    public string Type { get; }

    internal virtual JsonObject ToJson() => new() { ["type"] = Type };
}

public sealed record OpenAiGlobalEntryPoint() : OpenAiEntryPoint("global");

public sealed record OpenAiThreadEntryPoint() : OpenAiEntryPoint("thread");

public sealed record OpenAiFileEntryPoint : OpenAiEntryPoint
{
    public OpenAiFileEntryPoint(params string[] extensions)
        : base("file")
    {
        ArgumentNullException.ThrowIfNull(extensions);
        if (extensions.Length == 0)
        {
            throw new ArgumentException("At least one file extension is required.", nameof(extensions));
        }

        var normalized = extensions.Select(static extension =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(extension);
            if (!extension.StartsWith(".", StringComparison.Ordinal) || extension.Length == 1)
            {
                throw new ArgumentException($"'{extension}' is not a dot-prefixed file extension.", nameof(extensions));
            }

            return extension;
        }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        Extensions = normalized;
    }

    public IReadOnlyList<string> Extensions { get; }

    internal override JsonObject ToJson() => new()
    {
        ["type"] = Type,
        ["extensions"] = new JsonArray(Extensions.Select(static value => (JsonNode?)JsonValue.Create(value)).ToArray()),
    };
}

/// <summary>App-relative URL in initial host context, mobile updates and navigate notification parameters.</summary>
public sealed record OpenAiDeepLinkState(string Url)
{
    [JsonPropertyName("url")]
    public string Url { get; } = Validate(Url);

    private static string Validate(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (!value.StartsWith("/", StringComparison.Ordinal) ||
            (value.Length > 1 && value[1] is '/' or '\\') ||
            value.Contains("#", StringComparison.Ordinal))
        {
            throw new ArgumentException("A deep-link path must start with a single slash and contain no authority or fragment.", nameof(value));
        }

        return value;
    }
}

public static class OpenAiDeepLinks
{
    public static Uri CreateDesktopUri(string pluginId, string? marketplace, string toolName, string appRelativeUrl = "/") =>
        Create("codex", pluginId, marketplace, toolName, appRelativeUrl);

    public static Uri CreateMobileUri(string pluginId, string? marketplace, string toolName, string appRelativeUrl = "/") =>
        Create("chatgpt", pluginId, marketplace, toolName, appRelativeUrl);

    /// <summary>Creates a web link to a global entrypoint published directly to ChatGPT.</summary>
    public static Uri CreateWebUri(string pluginId, string toolName, string appRelativeUrl = "/") =>
        Create("https", pluginId, null, toolName, appRelativeUrl);

    private static Uri Create(string scheme, string pluginId, string? marketplace, string toolName, string appRelativeUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);
        _ = new OpenAiDeepLinkState(appRelativeUrl);

        var encodedPlugin = Uri.EscapeDataString(pluginId);
        var authority = string.IsNullOrWhiteSpace(marketplace)
            ? encodedPlugin
            : $"{encodedPlugin}@{Uri.EscapeDataString(marketplace)}";
        var prefix = scheme == "https" ? "https://chatgpt.com/plugins" : $"{scheme}://plugins";
        return new Uri($"{prefix}/{authority}/app/{Uri.EscapeDataString(toolName)}?path={Uri.EscapeDataString(appRelativeUrl)}");
    }
}
