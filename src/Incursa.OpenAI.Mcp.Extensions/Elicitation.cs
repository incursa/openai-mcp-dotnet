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

/// <summary>Builds modern MRTR and legacy OpenAI form requests without hiding version negotiation.</summary>
public static class OpenAiElicitation
{
    public static JsonObject CreateModernRequest(string message, JsonObject requestedSchema)
    {
        Validate(message, requestedSchema);
        return new JsonObject
        {
            ["method"] = "elicitation/create",
            ["params"] = new JsonObject
            {
                ["mode"] = "form",
                ["message"] = message,
                ["requestedSchema"] = EmptyCoreSchema(),
                ["_meta"] = new JsonObject
                {
                    [OpenAiMcpConstants.ElicitationCapability] = new JsonObject
                    {
                        ["requestedSchema"] = requestedSchema.DeepClone(),
                    },
                },
            },
        };
    }

    public static JsonObject CreateLegacyRequest(string message, JsonObject requestedSchema)
    {
        Validate(message, requestedSchema);
        return new JsonObject
        {
            ["method"] = OpenAiMcpConstants.FormElicitationMethod,
            ["params"] = new JsonObject
            {
                ["mode"] = "form",
                ["message"] = message,
                ["requestedSchema"] = requestedSchema.DeepClone(),
            },
        };
    }

    public static JsonObject CreateRequest(
        string negotiatedProtocolVersion,
        JsonObject? clientCapabilities,
        string message,
        JsonObject requestedSchema)
    {
        if (!OpenAiProtocolProfile.SupportsModernExtensions(negotiatedProtocolVersion))
        {
            return CreateLegacyRequest(message, requestedSchema);
        }

        if (!OpenAiClientCapabilityReader.SupportsModernFormElicitation(clientCapabilities))
        {
            throw new NotSupportedException("The client must advertise core and OpenAI form capabilities for modern MRTR elicitation.");
        }

        return CreateModernRequest(message, requestedSchema);
    }

    private static JsonObject EmptyCoreSchema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject(),
    };

    private static void Validate(string message, JsonObject requestedSchema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(requestedSchema);
        FormValidation.Validate(requestedSchema);
    }

    /// <summary>Checks required fields, answer constraints, submit actions and resource selections without applying defaults or changing answers.</summary>
    /// <remarks>Callers remain responsible for application constraints and authorization.</remarks>
    public static void ValidateSelections(JsonObject requestedSchema, IDictionary<string, JsonElement> content)
    {
        ArgumentNullException.ThrowIfNull(requestedSchema);
        ArgumentNullException.ThrowIfNull(content);
        FormValidation.Validate(requestedSchema, content);
    }
}

public static class OpenAiFormSchemaExtensions
{
    /// <summary>Adds ordered form steps. Ungrouped properties appear in a final step.</summary>
    public static JsonObject WithGroups(this JsonObject schema, params string[][] groups)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(groups);
        schema[FormValidation.Groups] = new JsonArray(groups.Select(static names => new JsonObject
        {
            ["properties"] = JsonSerializer.SerializeToNode(names),
        }).ToArray());
        return schema;
    }

    /// <summary>Uses a named single-select field as submit actions. Mark the field required to replace the default action.</summary>
    public static JsonObject WithAcceptOptionsProperty(this JsonObject schema, string property)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(property);
        schema[FormValidation.AcceptProperty] = property;
        return schema;
    }

    /// <summary>Configures a URI string or array of URI strings as a resource picker.</summary>
    public static JsonObject WithResourceInput(
        this JsonObject field,
        IReadOnlyList<Resource> options,
        OpenAiUserResourceOptions? userOptions = null,
        OpenAiResourceSelection? selection = null)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(options);
        var input = new JsonObject
        {
            ["type"] = "resource",
            ["options"] = JsonSerializer.SerializeToNode(options, OpenAiMcpJson.Default),
        };
        if (userOptions is not null)
        {
            input["userOptions"] = JsonSerializer.SerializeToNode(userOptions, OpenAiMcpJson.Default);
        }

        if (selection is not null)
        {
            input["selection"] = JsonSerializer.SerializeToNode(selection, OpenAiMcpJson.Default);
        }

        var item = field["type"]?.GetValue<string>() == "array"
            ? field["items"] ??= new JsonObject { ["type"] = "string" }
            : field;
        item["format"] ??= "uri";
        field[FormValidation.Input] = input;
        FormValidation.ValidateField(field);
        return field;
    }

    public static JsonObject WithSuggestions(this JsonObject stringSchema, params OpenAiFormOption[] suggestions)
    {
        ArgumentNullException.ThrowIfNull(stringSchema);
        if (stringSchema["type"]?.GetValue<string>() != "string")
        {
            throw new ArgumentException("Suggestions can be added only to a string schema.", nameof(stringSchema));
        }

        stringSchema["x-openai-suggestions"] = new JsonArray(suggestions.Select(static option => option.ToJson()).ToArray());
        return stringSchema;
    }

    /// <summary>Sets titled choices on a single-select field or the items of a multi-select field.</summary>
    public static JsonObject WithOptions(this JsonObject schema, params OpenAiFormOption[] options)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(options);
        var choices = new JsonArray(options.Select(static option => option.ToJson()).ToArray());
        if (schema["type"]?.GetValue<string>() == "array")
        {
            var items = schema["items"] ??= new JsonObject();
            items["anyOf"] = choices;
        }
        else
        {
            schema["oneOf"] = choices;
        }

        return schema;
    }
}

public sealed record OpenAiFormOption(string Value, string Title, Uri? Thumbnail = null)
{
    /// <summary>Gets optional supporting text for the choice.</summary>
    public string? Description { get; init; }

    internal JsonObject ToJson()
    {
        ArgumentNullException.ThrowIfNull(Value);
        ArgumentException.ThrowIfNullOrWhiteSpace(Title);
        var result = new JsonObject { ["const"] = Value, ["title"] = Title };
        if (Description is not null)
        {
            result["description"] = Description;
        }

        if (Thumbnail is not null)
        {
            FormValidation.ValidateThumbnail(Thumbnail.OriginalString);
            result["x-openai-thumbnail"] = new JsonObject { ["src"] = Thumbnail.AbsoluteUri };
        }

        return result;
    }
}

/// <summary>Resource picker interaction for an array field.</summary>
public enum OpenAiResourceSelection
{
    Explicit,
    Implicit,
}

/// <summary>Kind of user-added resource allowed by a picker.</summary>
public enum OpenAiResourceKind
{
    File,
    Directory,
}

/// <summary>Options for adding local resources. The host defaults to files when kind is omitted.</summary>
public sealed record OpenAiUserResourceOptions(
    [property: JsonPropertyName("kind")] OpenAiResourceKind? Kind = null,
    [property: JsonPropertyName("accept")] IReadOnlyList<string>? Accept = null);
