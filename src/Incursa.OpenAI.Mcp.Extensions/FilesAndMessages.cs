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

public sealed record OpenAiFileInput(
    [property: JsonPropertyName("file")] OpenAiFileReference File);

public sealed record OpenAiFileReference
{
    public OpenAiFileReference(string name, string resourceUri)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceUri);
        Name = name;
        ResourceUri = resourceUri;
    }

    [JsonPropertyName("name")]
    public string Name { get; }

    [JsonPropertyName("resourceUri")]
    public string ResourceUri { get; }
}

public sealed record OpenAiResourceMetadata(
    [property: JsonPropertyName("writable")] bool? Writable = null,
    [property: JsonPropertyName("etag")] string? ETag = null);

public enum OpenAiResourceRepresentation
{
    Text,
    Blob,
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAiResourceWriteParams
{
    [JsonConstructor]
    private OpenAiResourceWriteParams(string uri, string? text, string? blob, string? ifMatch)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uri);
        if ((text is null) == (blob is null))
        {
            throw new ArgumentException("Exactly one of text or blob must be provided.");
        }

        if (blob is not null)
        {
            _ = Convert.FromBase64String(blob);
        }

        if (ifMatch is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ifMatch);
        }

        Uri = uri;
        Text = text;
        Blob = blob;
        IfMatch = ifMatch;
    }

    [JsonPropertyName("uri")]
    public string Uri { get; }

    [JsonPropertyName("text")]
    public string? Text { get; }

    [JsonPropertyName("blob")]
    public string? Blob { get; }

    [JsonPropertyName("ifMatch")]
    public string? IfMatch { get; }

    public static OpenAiResourceWriteParams FromText(string uri, string text, string? ifMatch = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new(uri, text, null, ifMatch);
    }

    public static OpenAiResourceWriteParams FromBytes(string uri, ReadOnlySpan<byte> bytes, string? ifMatch = null) =>
        new(uri, null, Convert.ToBase64String(bytes), ifMatch);
}

public sealed record OpenAiResourceWriteResult
{
    [JsonConstructor]
    private OpenAiResourceWriteResult(string outcome, string? etag, long? maxBytes)
    {
        var valid = outcome switch
        {
            "saved" or "conflict" => !string.IsNullOrWhiteSpace(etag) && maxBytes is null,
            "too-large" => etag is null && maxBytes is > 0,
            _ => false,
        };
        if (!valid)
        {
            throw new JsonException("Invalid resource write outcome or associated fields.");
        }

        Outcome = outcome;
        ETag = etag;
        MaxBytes = maxBytes;
    }

    [JsonPropertyName("outcome")]
    public string Outcome { get; }

    [JsonPropertyName("etag")]
    public string? ETag { get; }

    [JsonNumberHandling(JsonNumberHandling.Strict)]
    [JsonPropertyName("maxBytes")]
    public long? MaxBytes { get; }

    public static OpenAiResourceWriteResult Saved(string etag) => new("saved", RequireETag(etag), null);

    public static OpenAiResourceWriteResult Conflict(string etag) => new("conflict", RequireETag(etag), null);

    public static OpenAiResourceWriteResult TooLarge(long maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        return new("too-large", null, maxBytes);
    }

    private static string RequireETag(string etag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(etag);
        return etag;
    }
}

public enum OpenAiMessageTarget
{
    Active,
    New,
}

internal sealed class MessageTargetConverter : JsonConverter<OpenAiMessageTarget>
{
    public override OpenAiMessageTarget Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        (reader.TokenType == JsonTokenType.String ? reader.GetString() : null) switch
        {
            "active" => OpenAiMessageTarget.Active,
            "new" => OpenAiMessageTarget.New,
            _ => throw new JsonException("Expected active or new."),
        };

    public override void Write(Utf8JsonWriter writer, OpenAiMessageTarget value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value switch
        {
            OpenAiMessageTarget.Active => "active",
            OpenAiMessageTarget.New => "new",
            _ => throw new JsonException("Expected active or new."),
        });
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAiMessageOptions(
    [property: JsonPropertyName("target"), JsonConverter(typeof(MessageTargetConverter))] OpenAiMessageTarget Target = OpenAiMessageTarget.Active,
    [property: JsonPropertyName("send")] bool Send = true);

public sealed record OpenAiMessageParams(
    IReadOnlyList<ContentBlock> Content,
    [property: JsonPropertyName("_meta")] JsonObject? Meta = null) : IJsonOnDeserialized
{
    [JsonRequired]
    [JsonPropertyName("content")]
    public IReadOnlyList<ContentBlock> Content
    {
        get;
        init => field = OpenAiModelContextParams.ValidateContent(value);
    } = OpenAiModelContextParams.ValidateContent(Content);

    [JsonRequired]
    [JsonInclude]
    [JsonPropertyName("role")]
    public string Role
    {
        get;
        private init => field = value == "user" ? value : throw new JsonException("Messages require the user role.");
    } = "user";

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (Meta?.TryGetPropertyValue(OpenAiMcpConstants.MessageCapability, out var options) == true)
        {
            _ = options.Deserialize<OpenAiMessageOptions>(OpenAiMcpJson.Default) ?? throw new JsonException("Missing message options.");
        }
    }

    public static OpenAiMessageParams Create(IReadOnlyList<ContentBlock> content, OpenAiMessageOptions? options = null)
    {
        var selected = options ?? new OpenAiMessageOptions();
        return new OpenAiMessageParams(
            content,
            new JsonObject
            {
                [OpenAiMcpConstants.MessageCapability] = JsonSerializer.SerializeToNode(selected, OpenAiMcpJson.Default),
            });
    }
}

/// <summary>Safely extracts host-amended file paths without interpreting resource URIs as paths.</summary>
public static class OpenAiFileContext
{
    public static bool TryGetOpenedFilePath(JsonObject? requestMetadata, out string? path)
    {
        path = null;
        if (requestMetadata?[OpenAiMcpConstants.ResourceMetadata] is not JsonObject resource ||
            resource["path"] is not JsonValue pathValue ||
            !pathValue.TryGetValue<string>(out var candidate) ||
            string.IsNullOrWhiteSpace(candidate) ||
            !IsPortableFullyQualifiedPath(candidate))
        {
            return false;
        }

        path = candidate;
        return true;
    }

    internal static bool IsPortableFullyQualifiedPath(string candidate)
    {
        if (candidate.IndexOf('\0') >= 0)
        {
            return false;
        }

        if (candidate[0] == '/')
        {
            return true;
        }

        if (candidate.Length >= 3 &&
            char.IsAsciiLetter(candidate[0]) &&
            candidate[1] == ':' &&
            IsDirectorySeparator(candidate[2]))
        {
            return true;
        }

        if (candidate.Length >= 5 && candidate[0] == '\\' && candidate[1] == '\\')
        {
            int serverEnd = candidate.IndexOfAny(['\\', '/'], 2);
            return serverEnd > 2 &&
                serverEnd < candidate.Length - 1 &&
                candidate.IndexOfAny(['\\', '/'], serverEnd + 1) > serverEnd + 1;
        }

        return Path.IsPathFullyQualified(candidate);
    }

    private static bool IsDirectorySeparator(char value) => value is '\\' or '/';

    public static JsonObject CreateReadMetadata(OpenAiResourceRepresentation representation) => new()
    {
        [OpenAiMcpConstants.ResourceMetadata] = new JsonObject
        {
            ["representation"] = representation == OpenAiResourceRepresentation.Text ? "text" : "blob",
        },
    };
}

/// <summary>Parameters for opening an absolute path in the execution host's filesystem.</summary>
public sealed record OpenAiFileOpenParams(string Path)
{
    [JsonPropertyName("path")]
    public string Path { get; } = !string.IsNullOrWhiteSpace(Path) && OpenAiFileContext.IsPortableFullyQualifiedPath(Path)
        ? Path
        : throw new ArgumentException("An absolute file path is required.", nameof(Path));
}

/// <summary>Bounds in CSS pixels in the host context's occluding rectangle array.</summary>
public sealed record OpenAiOccludingRect(
    [property: JsonRequired, JsonNumberHandling(JsonNumberHandling.Strict), JsonPropertyName("x")] double X,
    [property: JsonRequired, JsonNumberHandling(JsonNumberHandling.Strict), JsonPropertyName("y")] double Y,
    [property: JsonRequired, JsonNumberHandling(JsonNumberHandling.Strict), JsonPropertyName("width")] double Width,
    [property: JsonRequired, JsonNumberHandling(JsonNumberHandling.Strict), JsonPropertyName("height")] double Height) : IJsonOnDeserialized
{
    void IJsonOnDeserialized.OnDeserialized()
    {
        if (!double.IsFinite(X) || !double.IsFinite(Y) || !double.IsFinite(Width) || !double.IsFinite(Height))
        {
            throw new JsonException("Rectangle coordinates and dimensions must be finite.");
        }
    }
}

/// <summary>Replacement content for a single app instance's ui/update-model-context request.</summary>
public sealed record OpenAiModelContextParams(
    IReadOnlyList<ContentBlock>? Content = null,
    [property: JsonPropertyName("structuredContent")] JsonObject? StructuredContent = null)
{
    [JsonPropertyName("content")]
    public IReadOnlyList<ContentBlock>? Content { get; } = Content is null ? null : ValidateContent(Content);

    internal static IReadOnlyList<ContentBlock> ValidateContent(IReadOnlyList<ContentBlock> content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Any(static block => block is not (TextContentBlock or ImageContentBlock or ResourceLinkBlock or EmbeddedResourceBlock)))
        {
            throw new NotSupportedException("Messages and model context support text, images, resource links and embedded resources.");
        }

        return content;
    }
}

/// <summary>Current openai/modelContext host state. A null state indicates cleared context.</summary>
public sealed record OpenAiModelContextHostState(
    string UpdateId,
    IReadOnlyList<ContentBlock>? Content = null,
    [property: JsonPropertyName("structuredContent")] JsonObject? StructuredContent = null)
{
    [JsonPropertyName("updateId")]
    public string UpdateId { get; } = !string.IsNullOrEmpty(UpdateId)
        ? UpdateId
        : throw new ArgumentException("A context update ID is required.", nameof(UpdateId));

    [JsonPropertyName("content")]
    public IReadOnlyList<ContentBlock>? Content { get; } = Content is null ? null : OpenAiModelContextParams.ValidateContent(Content);
}

/// <summary>Response metadata from ui/update-model-context.</summary>
public sealed record OpenAiModelContextMetadata(OpenAiModelContextUpdateResult ModelContext)
{
    [JsonPropertyName(OpenAiMcpConstants.ModelContextCapability)]
    public OpenAiModelContextUpdateResult ModelContext { get; } = ModelContext ?? throw new JsonException("Missing model context metadata.");
}

/// <summary>Identifies a model context update acknowledged by the host.</summary>
public sealed record OpenAiModelContextUpdateResult(string UpdateId)
{
    [JsonPropertyName("updateId")]
    public string UpdateId { get; } = !string.IsNullOrEmpty(UpdateId) ? UpdateId : throw new JsonException("Missing context update ID.");
}
