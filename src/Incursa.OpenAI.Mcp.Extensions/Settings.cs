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

namespace Incursa.OpenAI.Mcp.Extensions;

public sealed record OpenAiSettingsReadResult(
    [property: JsonPropertyName("schema")] JsonObject Schema,
    [property: JsonPropertyName("values")] JsonObject Values,
    [property: JsonPropertyName("layout")] IReadOnlyList<OpenAiSettingsGroup>? Layout = null)
{
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Schema);
        ArgumentNullException.ThrowIfNull(Values);
        OpenAiSettingsSchema.ValidateValues(Schema, Values, complete: true);
        var properties = Schema["properties"]!.AsObject();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in Layout ?? [])
        {
            if (string.IsNullOrWhiteSpace(group?.Title) || group.Items is null)
            {
                throw new InvalidOperationException("Settings groups require a title and items.");
            }

            foreach (var item in group.Items)
            {
                if (item is OpenAiSettingsPropertyItem field && !string.IsNullOrEmpty(field.Property) &&
                    properties.ContainsKey(field.Property) && seen.Add(field.Property))
                {
                    continue;
                }

                if (item is not OpenAiSettingsToolItem tool || string.IsNullOrWhiteSpace(tool.Tool))
                {
                    throw new InvalidOperationException("Expected a named tool or a unique, known settings property.");
                }
            }
        }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAiSettingsUpdateArguments(
    [property: JsonPropertyName("set")] IReadOnlyDictionary<string, JsonNode?> Set)
{
    /// <summary>Checks a partial update against the declared settings schema.</summary>
    public void Validate(JsonObject schema)
    {
        Validate();
        OpenAiSettingsSchema.ValidateValues(schema, Set, complete: false);
    }

    /// <summary>Checks only the update envelope and scalar value types.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Set);
        if (Set.Count == 0)
        {
            throw new InvalidOperationException("At least one changed setting is required.");
        }

        foreach (var value in Set.Values)
        {
            if (value is not JsonValue jsonValue ||
                !(jsonValue.TryGetValue<string>(out _) ||
                  jsonValue.TryGetValue<bool>(out _) ||
                  SchemaConstraints.IsSupportedNumber(jsonValue)))
            {
                throw new InvalidOperationException("Setting updates can contain only string, boolean, or numeric values.");
            }
        }
    }
}

public sealed record OpenAiSettingsUpdateResult(
    [property: JsonPropertyName("values")] IReadOnlyDictionary<string, JsonNode?> Values)
{
    /// <summary>Checks the complete effective settings after persistence.</summary>
    public void Validate(JsonObject schema)
    {
        ArgumentNullException.ThrowIfNull(Values);
        OpenAiSettingsSchema.ValidateValues(schema, Values, complete: true);
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAiSettingsGroup(
    [property: JsonRequired, JsonPropertyName("title")] string Title,
    [property: JsonRequired, JsonPropertyName("items")] IReadOnlyList<OpenAiSettingsItem> Items) : IJsonOnDeserialized
{
    [JsonRequired]
    [JsonInclude]
    [JsonPropertyName("kind")]
    public string Kind
    {
        get;
        private init => field = value == "group" ? value : throw new JsonException("Expected a settings group.");
    } = "group";

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (string.IsNullOrWhiteSpace(Title) || Items is null || Items.Any(item => item is null))
        {
            throw new JsonException("Expected a titled group of settings items.");
        }
    }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(OpenAiSettingsPropertyItem), "property")]
[JsonDerivedType(typeof(OpenAiSettingsToolItem), "tool")]
public abstract record OpenAiSettingsItem : IJsonOnDeserialized
{
    void IJsonOnDeserialized.OnDeserialized()
    {
        if (this is OpenAiSettingsPropertyItem { Property: null } ||
            (this is OpenAiSettingsToolItem action && string.IsNullOrWhiteSpace(action.Tool)))
        {
            throw new JsonException("Expected a property name or a nonblank tool name.");
        }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAiSettingsPropertyItem(
    [property: JsonRequired, JsonPropertyName("property")] string Property) : OpenAiSettingsItem;

/// <summary>A same-server action accepting empty arguments. Its MCP tool supplies the button title.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAiSettingsToolItem(
    [property: JsonRequired, JsonPropertyName("tool")] string Tool,
    [property: JsonPropertyName("description")] string? Description = null) : OpenAiSettingsItem;

/// <summary>Creates the restricted JSON Schema subset supported by ChatGPT settings.</summary>
public static class OpenAiSettingsSchema
{
    public static JsonObject CreateObject(
        IEnumerable<KeyValuePair<string, JsonObject>> properties,
        IEnumerable<string>? required = null)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var propertyObject = new JsonObject();
        foreach (var property in properties)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(property.Key);
            ValidateProperty(property.Value);
            propertyObject[property.Key] = property.Value.DeepClone();
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = propertyObject,
        };
        if (required is not null)
        {
            schema["required"] = new JsonArray(required.Select(static value => (JsonNode?)JsonValue.Create(value)).ToArray());
        }

        ValidateRequired(schema, propertyObject);
        return schema;
    }

    public static JsonObject Boolean(string title, string? description = null) =>
        Property("boolean", title, description);

    public static JsonObject String(
        string title,
        string? description = null,
        IEnumerable<string>? values = null,
        int? minLength = null,
        int? maxLength = null,
        string? pattern = null)
    {
        var property = Property("string", title, description);
        if (values is not null)
        {
            property["enum"] = new JsonArray(values.Select(static value => (JsonNode?)JsonValue.Create(value)).ToArray());
        }

        AddIfPresent(property, "minLength", minLength);
        AddIfPresent(property, "maxLength", maxLength);
        AddIfPresent(property, "pattern", pattern);
        ValidateProperty(property);
        return property;
    }

    public static JsonObject Number(
        string title,
        bool integer = false,
        string? description = null,
        decimal? minimum = null,
        decimal? maximum = null,
        decimal? multipleOf = null)
    {
        var property = Property(integer ? "integer" : "number", title, description);
        AddIfPresent(property, "minimum", minimum);
        AddIfPresent(property, "maximum", maximum);
        AddIfPresent(property, "multipleOf", multipleOf);
        ValidateProperty(property);
        return property;
    }

    private static JsonObject Property(string type, string title, string? description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var property = new JsonObject { ["type"] = type, ["title"] = title };
        AddIfPresent(property, "description", description);
        return property;
    }

    private static void AddIfPresent(JsonObject property, string name, JsonNode? value)
    {
        if (value is not null)
        {
            property[name] = value;
        }
    }

    private static Func<JsonNode?, bool> ValidateProperty(JsonObject property)
    {
        ArgumentNullException.ThrowIfNull(property);
        RejectUnsupportedKeywords(property);
        ArgumentException.ThrowIfNullOrWhiteSpace(SchemaConstraints.ReadString(property["title"]));
        if (property.TryGetPropertyValue("description", out var description))
        {
            _ = SchemaConstraints.ReadString(description);
        }

        return SchemaConstraints.Scalar(property, SchemaConstraints.ReadString(property["type"]));
    }

    private static void RejectUnsupportedKeywords(JsonObject schema)
    {
        if (SchemaConstraints.HasAny(schema, "$ref", "oneOf", "anyOf", "allOf", "default"))
        {
            throw new ArgumentException("Settings do not support schema references, composition or defaults.", nameof(schema));
        }
    }

    internal static void ValidateValues(JsonObject schema, IEnumerable<KeyValuePair<string, JsonNode?>> values, bool complete)
    {
        ArgumentNullException.ThrowIfNull(schema);
        try
        {
            RejectUnsupportedKeywords(schema);
            if (SchemaConstraints.ReadString(schema["type"]) != "object" || schema["properties"] is not JsonObject properties)
            {
                throw new InvalidOperationException("The settings schema must be an object schema with properties.");
            }

            ValidateRequired(schema, properties);
            var validators = properties.ToDictionary(
                pair => pair.Key,
                pair => ValidateProperty(pair.Value as JsonObject ?? throw new ArgumentException("Expected a settings property.")),
                StringComparer.Ordinal);
            foreach (var (key, value) in values)
            {
                if (!validators.Remove(key, out var validate) || !validate(value))
                {
                    throw new InvalidOperationException($"Unknown setting or invalid value for '{key}'.");
                }
            }

            if (complete && validators.Count != 0)
            {
                throw new InvalidOperationException($"Missing effective settings for {string.Join(", ", validators.Keys)}.");
            }
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException("Invalid settings schema or value.", exception);
        }
    }

    private static void ValidateRequired(JsonObject schema, JsonObject properties)
    {
        if (schema.TryGetPropertyValue("required", out var required) &&
            (required is not JsonArray keys || keys.Any(key => !properties.ContainsKey(SchemaConstraints.ReadString(key)))))
        {
            throw new ArgumentException("Required settings must reference schema properties.", nameof(schema));
        }
    }
}
