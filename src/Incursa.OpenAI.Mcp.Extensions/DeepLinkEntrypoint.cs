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

/// <summary>Registers HTTP(S) URL patterns on an MCP App tool that accepts <see cref="OpenAiDeepLinkInput"/>.</summary>
/// <remarks>Only the scheme and authority are validated here. The host parses and matches the full URLPattern.</remarks>
public sealed record OpenAiDeepLinkEntryPoint : OpenAiEntryPoint
{
    public OpenAiDeepLinkEntryPoint(params string[] patterns)
        : base("deepLink")
    {
        Patterns = ValidatePatterns(patterns);
        if (Patterns.Count == 0)
        {
            throw new ArgumentException("Supply at least one deep link pattern.", nameof(patterns));
        }
    }

    /// <summary>Gets the original URL patterns in declaration order.</summary>
    public IReadOnlyList<string> Patterns { get; }

    internal override JsonObject ToJson() => new()
    {
        ["type"] = Type,
        ["patterns"] = new JsonArray(Patterns.Select(static value => (JsonNode?)JsonValue.Create(value)).ToArray()),
    };

    internal static IReadOnlyList<string> ValidatePatterns(IReadOnlyList<string> patterns)
    {
        ArgumentNullException.ThrowIfNull(patterns);
        foreach (var pattern in patterns)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

            // Only the authority is a literal URL. The path can contain URLPattern syntax.
            if (!pattern.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                !pattern.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Deep link patterns must begin with HTTP or HTTPS.", nameof(patterns));
            }

            var start = pattern.IndexOf("://", StringComparison.Ordinal) + 3;
            var end = pattern.IndexOfAny(['/', '?', '#'], start);
            var authority = end < 0 ? pattern : pattern[..end];
            if (authority.AsSpan(start).StartsWith("*.", StringComparison.Ordinal))
            {
                authority = authority.Remove(start, 2);
            }

            if (!Uri.TryCreate(authority, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
                uri.HostNameType != UriHostNameType.Dns || !uri.Host.TrimEnd('.').Contains('.', StringComparison.Ordinal) ||
                authority.IndexOfAny(['@', '*', '\\']) >= 0 || uri.IdnHost.TrimEnd('.').Split('.').Any(static label =>
                    label.Length is 0 or > 63 || label.StartsWith('-') || label.EndsWith('-') || label.Contains('_')))
            {
                throw new ArgumentException("Use HTTP(S) and a fully qualified hostname with an optional leading '*.'.", nameof(patterns));
            }
        }

        return Array.AsReadOnly(patterns.ToArray());
    }

    internal static string ValidateUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !uri.IsWellFormedOriginalString())
        {
            throw new ArgumentException("Expected a full HTTP or HTTPS URL.", nameof(url));
        }

        return url;
    }
}

/// <summary>Full URL passed to the tool or sent in a deepLink notification, including query and fragment.</summary>
public sealed record OpenAiDeepLinkInput(string Url)
{
    [JsonPropertyName("url")]
    public string Url { get; } = OpenAiDeepLinkEntryPoint.ValidateUrl(Url);
}

/// <summary>Preferred URL patterns for a tab. An empty list clears the preference.</summary>
public sealed record OpenAiDeepLinkSetReusePatternsParams(IReadOnlyList<string> Preferred)
{
    [JsonPropertyName("preferred")]
    public IReadOnlyList<string> Preferred { get; } = OpenAiDeepLinkEntryPoint.ValidatePatterns(Preferred);
}

/// <summary>Site authorization document served over HTTPS from the pattern host without its wildcard prefix.</summary>
public sealed record OpenAiDeepLinkAssociation(IReadOnlyList<OpenAiDeepLinkTarget> Targets)
{
    /// <summary>The well-known site path for the association document.</summary>
    public const string Path = "/.well-known/openai-deep-link-association.json";

    [JsonPropertyName("targets")]
    public IReadOnlyList<OpenAiDeepLinkTarget> Targets { get; } = Targets ?? throw new ArgumentNullException(nameof(Targets));
}

/// <summary>Authorizes one hosted connector or direct server origin with an optional case-sensitive path.</summary>
public sealed record OpenAiDeepLinkTarget
{
    public OpenAiDeepLinkTarget(string? appId = null, string? mcpUrl = null)
    {
        if ((appId is null) == (mcpUrl is null))
        {
            throw new ArgumentException("Specify exactly one of appId or mcpUrl.");
        }

        if (mcpUrl is not null)
        {
            var endpoint = new Uri(OpenAiDeepLinkEntryPoint.ValidateUrl(mcpUrl));
            if (endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
            {
                throw new ArgumentException("Only the server origin and optional path are allowed.", nameof(mcpUrl));
            }
        }
        else
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(appId);
        }

        AppId = appId;
        McpUrl = mcpUrl;
    }

    /// <summary>Gets the hosted connector ID, when applicable.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonPropertyName("appId")]
    public string? AppId { get; }

    /// <summary>Gets the direct MCP server origin and optional path, when applicable.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonPropertyName("mcpUrl")]
    public string? McpUrl { get; }
}
