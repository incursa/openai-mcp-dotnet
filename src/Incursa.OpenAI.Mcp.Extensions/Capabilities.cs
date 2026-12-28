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

using System.Globalization;
using System.Text.Json.Nodes;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Where extension capabilities must be advertised for a negotiated MCP revision.</summary>
public enum OpenAiCapabilityPlacement
{
    Extensions,
    Experimental,
}

/// <summary>Chooses version-dependent extension wire behavior.</summary>
public static class OpenAiProtocolProfile
{
    /// <summary>Returns whether the connection supports MCP 2026-07-28 discovery and MRTR.</summary>
    public static bool SupportsModernExtensions(string? negotiatedProtocolVersion)
    {
        if (!DateOnly.TryParseExact(
                negotiatedProtocolVersion,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var version))
        {
            return false;
        }

        return version >= new DateOnly(2026, 7, 28);
    }

    /// <summary>Returns the preferred initialize capability location for a negotiated revision.</summary>
    public static OpenAiCapabilityPlacement GetInitializePlacement(string? negotiatedProtocolVersion) =>
        negotiatedProtocolVersion == "2025-11-25" || SupportsModernExtensions(negotiatedProtocolVersion)
            ? OpenAiCapabilityPlacement.Extensions
            : OpenAiCapabilityPlacement.Experimental;
}

/// <summary>A validated collection of server capabilities implemented by an application.</summary>
public sealed class OpenAiServerCapabilities
{
    private readonly Dictionary<string, JsonNode?> extensions = new(StringComparer.Ordinal);

    /// <summary>Gets the capability names that will be advertised.</summary>
    public IReadOnlyCollection<string> Names => extensions.Keys;

    public OpenAiServerCapabilities AddSettings(string readTool, string updateTool)
    {
        if (string.Equals(readTool, updateTool, StringComparison.Ordinal))
        {
            throw new ArgumentException("Settings require distinct read and update tools.", nameof(updateTool));
        }

        extensions[OpenAiMcpConstants.SettingsCapability] = new JsonObject
        {
            ["readTool"] = RequireName(readTool, nameof(readTool)),
            ["updateTool"] = RequireName(updateTool, nameof(updateTool)),
        };
        return this;
    }

    public OpenAiServerCapabilities AddMentions(string searchTool) => AddMentions(searchTool, null);

    /// <summary>Advertises a registered resource search and optionally describes its results.</summary>
    public OpenAiServerCapabilities AddMentions(string searchTool, string? searchHint)
    {
        var mentions = new JsonObject
        {
            ["searchTool"] = RequireName(searchTool, nameof(searchTool)),
        };
        if (searchHint is not null)
        {
            mentions["searchHint"] = RequireName(searchHint, nameof(searchHint));
        }

        extensions[OpenAiMcpConstants.MentionsCapability] = mentions;
        return this;
    }

    /// <summary>Builds the client form declaration for compatibility. Servers should read this declaration from the client.</summary>
    public OpenAiServerCapabilities AddFormElicitation()
    {
        extensions[OpenAiMcpConstants.ElicitationCapability] = new JsonObject { ["form"] = new JsonObject() };
        return this;
    }

    /// <summary>Builds the messaging declaration for host metadata. Omit this from server discovery.</summary>
    public OpenAiServerCapabilities AddMessageSending()
    {
        extensions[OpenAiMcpConstants.MessageCapability] = new JsonObject();
        return this;
    }

    /// <summary>Builds the model context declaration for host metadata. Omit this from server discovery.</summary>
    public OpenAiServerCapabilities AddModelContext()
    {
        extensions[OpenAiMcpConstants.ModelContextCapability] = new JsonObject();
        return this;
    }

    /// <summary>Adds an extension only after its implementation has been registered by the caller.</summary>
    public OpenAiServerCapabilities Add(string name, JsonNode? value = null)
    {
        extensions[RequireName(name, nameof(name))] = value?.DeepClone() ?? new JsonObject();
        return this;
    }

    /// <summary>Builds the capability container for <c>server/discover</c> or <c>initialize</c>.</summary>
    public JsonObject ToCapabilities(OpenAiCapabilityPlacement placement = OpenAiCapabilityPlacement.Extensions)
    {
        var values = new JsonObject();
        foreach (var extension in extensions.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            values[extension.Key] = extension.Value?.DeepClone();
        }

        return new JsonObject
        {
            [placement == OpenAiCapabilityPlacement.Extensions ? "extensions" : "experimental"] = values,
        };
    }

    private static string RequireName(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return value;
    }
}

/// <summary>Reads OpenAI-specific client capabilities without treating absence as support.</summary>
public static class OpenAiClientCapabilityReader
{
    /// <summary>Returns true only when both core form elicitation and OpenAI form extensions are present.</summary>
    public static bool SupportsModernFormElicitation(JsonObject? clientCapabilities)
    {
        return clientCapabilities?["elicitation"] is JsonObject elicitation
            && elicitation["form"] is JsonObject
            && clientCapabilities["extensions"] is JsonObject extensions
            && HasExtendedForm(extensions[OpenAiMcpConstants.ElicitationCapability]);
    }

    internal static bool HasExtendedForm(JsonNode? extension) =>
        extension is JsonObject settings && settings["form"] is JsonObject;

    public static bool SupportsExtension(JsonObject? clientCapabilities, string extensionName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extensionName);
        return clientCapabilities?["extensions"] is JsonObject extensions
            && extensions[extensionName] is JsonObject;
    }
}
