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
        if (Schema["type"]?.GetValue<string>() != "object" || Schema["properties"] is not JsonObject properties)
        {
            throw new InvalidOperationException("The settings schema must be an object schema with properties.");
        }

        if (Schema.TryGetPropertyValue("required", out var required) &&
            (required is not JsonArray keys || keys.Any(key =>
                key is not JsonValue value || !value.TryGetValue<string>(out var name) || !properties.ContainsKey(name))))
        {
            throw new InvalidOperationException("Required settings must reference schema properties.");
        }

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

        var missing = properties.Select(static property => property.Key)
            .Where(property => !Values.ContainsKey(property))
            .ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidOperationException($"Every setting requires an effective value. Missing: {string.Join(", ", missing)}.");
        }
    }
}

public sealed record OpenAiSettingsUpdateArguments(
    [property: JsonPropertyName("set")] IReadOnlyDictionary<string, JsonNode?> Set)
{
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
                  IsSupportedNumber(jsonValue)))
            {
                throw new InvalidOperationException("Setting updates can contain only string, boolean, or numeric values.");
            }
        }
    }

    internal static bool IsSupportedNumber(JsonValue value)
    {
        // Parsed numbers support double extraction. Constructed values retain their original numeric type.
        if (value.TryGetValue<double>(out var number))
        {
            return double.IsFinite(number);
        }

        return value.TryGetValue<object>(out var scalar) && scalar switch
        {
            byte or sbyte or short or ushort or int or uint or long or ulong or Int128 or UInt128 or decimal => true,
            Half half => Half.IsFinite(half),
            float single => float.IsFinite(single),
            _ => false,
        };
    }
}

public sealed record OpenAiSettingsUpdateResult(
    [property: JsonPropertyName("values")] IReadOnlyDictionary<string, JsonNode?> Values);

public sealed record OpenAiSettingsGroup(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("items")] IReadOnlyList<OpenAiSettingsItem> Items)
{
    [JsonPropertyName("kind")]
    public string Kind => "group";
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(OpenAiSettingsPropertyItem), "property")]
[JsonDerivedType(typeof(OpenAiSettingsToolItem), "tool")]
public abstract record OpenAiSettingsItem;

public sealed record OpenAiSettingsPropertyItem(
    [property: JsonPropertyName("property")] string Property) : OpenAiSettingsItem;

/// <summary>A same-server action accepting empty arguments. Its MCP tool supplies the button title.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAiSettingsToolItem(
    [property: JsonPropertyName("tool")] string Tool,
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

    private static void ValidateProperty(JsonObject property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var type = property["type"]?.GetValue<string>();
        if (type is not ("boolean" or "string" or "number" or "integer"))
        {
            throw new ArgumentException("Settings support boolean, string, number, and integer properties only.", nameof(property));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(property["title"]?.GetValue<string>());

        var minLength = property["minLength"]?.GetValue<int>();
        var maxLength = property["maxLength"]?.GetValue<int>();
        if (minLength < 0 || maxLength < 0 || (minLength is not null && maxLength < minLength))
        {
            throw new ArgumentOutOfRangeException(nameof(property), "String length bounds are invalid.");
        }

        if (type is "number" or "integer")
        {
            var minimum = ReadConstraint(property, "minimum");
            var maximum = ReadConstraint(property, "maximum");
            if (minimum is { } lower && maximum is { } upper && lower.CompareTo(upper) > 0)
            {
                throw new ArgumentOutOfRangeException(nameof(property), "Numeric bounds are invalid.");
            }
        }

        if (ReadConstraint(property, "multipleOf") is { Sign: <= 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(property), "multipleOf must be positive.");
        }
    }

    private static NumericConstraint? ReadConstraint(JsonObject property, string name)
    {
        if (!property.TryGetPropertyValue(name, out var node))
        {
            return null;
        }

        if (node is not JsonValue value || !OpenAiSettingsUpdateArguments.IsSupportedNumber(value))
        {
            throw new ArgumentException($"{name} must be a finite JSON number.", nameof(property));
        }

        // Compare the wire digits. Converting to decimal or double can round distinct bounds to the same value.
        var text = value.ToJsonString();
        var sign = text[0] == '-' ? -1 : 1;
        var parts = text.TrimStart('-').Split(['e', 'E']);
        var exponent = 0;
        if (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
        {
            throw new ArgumentOutOfRangeException(nameof(property), $"{name} has an unsupported exponent.");
        }

        var point = parts[0].IndexOf('.');
        var fractionLength = point < 0 ? 0 : parts[0].Length - point - 1;
        var digits = parts[0].Replace(".", string.Empty, StringComparison.Ordinal).TrimStart('0');
        return digits.Length == 0
            ? new NumericConstraint(0, 0, string.Empty)
            : new NumericConstraint(sign, (long)exponent + digits.Length - fractionLength, digits.TrimEnd('0'));
    }

    private readonly record struct NumericConstraint(int Sign, long Order, string Digits)
    {
        public int CompareTo(NumericConstraint other)
        {
            if (Sign != other.Sign)
            {
                return Sign.CompareTo(other.Sign);
            }

            return Sign * (Order != other.Order ? Order.CompareTo(other.Order) : string.CompareOrdinal(Digits, other.Digits));
        }
    }
}
