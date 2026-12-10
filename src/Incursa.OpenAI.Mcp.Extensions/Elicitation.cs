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
        if (requestedSchema["type"]?.GetValue<string>() != "object")
        {
            throw new ArgumentException("Form requestedSchema must be an object schema.", nameof(requestedSchema));
        }
    }
}

public static class OpenAiFormSchemaExtensions
{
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

    public static JsonObject WithOptions(this JsonObject schema, params OpenAiFormOption[] options)
    {
        ArgumentNullException.ThrowIfNull(schema);
        schema["oneOf"] = new JsonArray(options.Select(static option => option.ToJson()).ToArray());
        return schema;
    }
}

public sealed record OpenAiFormOption(string Value, string Title, Uri? Thumbnail = null)
{
    internal JsonObject ToJson()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Value);
        ArgumentException.ThrowIfNullOrWhiteSpace(Title);
        var result = new JsonObject { ["const"] = Value, ["title"] = Title };
        if (Thumbnail is not null)
        {
            result["x-openai-thumbnail"] = new JsonObject { ["src"] = Thumbnail.AbsoluteUri };
        }

        return result;
    }
}
