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
using System.Net.Mail;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Incursa.OpenAI.Mcp.Extensions.SchemaConstraints;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Checks extension constraints on the completed schema, including hand-authored JSON.</summary>
internal static class FormValidation
{
    internal const string Groups = "x-openai-groups";
    internal const string AcceptProperty = "x-openai-accept-options-property";
    internal const string Input = "x-openai-input";

    internal static void Validate(JsonObject schema, IDictionary<string, JsonElement>? answers = null)
    {
        if (ReadString(schema["type"]) != "object" || schema["properties"] is not JsonObject properties)
        {
            throw new ArgumentException("Forms require an object schema with properties.", nameof(schema));
        }

        ValidateAnnotations(schema);
        if (schema.TryGetPropertyValue("$schema", out var schemaUri))
        {
            _ = ReadString(schemaUri);
        }

        var required = schema.TryGetPropertyValue("required", out var keys)
            ? ReadArray(keys).Select(ReadString).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        if (required.Any(key => !properties.ContainsKey(key)))
        {
            throw new ArgumentException("Required fields must exist in properties.", nameof(schema));
        }

        var action = schema.TryGetPropertyValue(AcceptProperty, out var name) ? ReadString(name) : null;
        if (action is not null && !properties.ContainsKey(action))
        {
            throw new ArgumentException("Unknown submit action property.", nameof(schema));
        }

        if (schema.TryGetPropertyValue(Groups, out var steps))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var step in ReadArray(steps, nonempty: true))
            {
                foreach (var key in ReadArray((step as JsonObject)?["properties"], nonempty: true).Select(ReadString))
                {
                    if (key == action || !properties.ContainsKey(key) || !seen.Add(key))
                    {
                        throw new ArgumentException("Steps must list unique input properties and exclude submit actions.", nameof(schema));
                    }
                }
            }
        }

        if (answers is not null && answers.Keys.Any(key => !properties.ContainsKey(key)))
        {
            throw new ArgumentException("Answers must reference declared form fields.", nameof(answers));
        }

        foreach (var (key, node) in properties)
        {
            var field = node as JsonObject ?? throw new ArgumentException("Expected a field schema.", nameof(schema));
            if (key == action && (ReadString(field["type"]) != "string" || !HasAny(field, "enum", "oneOf")))
            {
                throw new ArgumentException("Submit actions require a single-select string field.", nameof(schema));
            }

            JsonNode? answer = null;
            if (answers is not null)
            {
                if (answers.TryGetValue(key, out var value))
                {
                    if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                    {
                        throw new ArgumentException($"Expected a value for '{key}'.", nameof(answers));
                    }

                    answer = JsonSerializer.SerializeToNode(value);
                }
                else if (required.Contains(key))
                {
                    throw new ArgumentException($"Missing required field '{key}'.", nameof(answers));
                }
            }

            ValidateField(field, answer);
        }
    }

    internal static void ValidateField(JsonObject field, JsonNode? answer = null)
    {
        ValidateAnnotations(field);
        var type = ReadString(field["type"]);
        var validate = type == "array" ? ArrayValidator(field) : ScalarValidator(field, type, item: false);
        ValidateDefault(field, validate);
        if (answer is not null && !validate(answer))
        {
            throw new ArgumentException("Answer does not satisfy the field schema.", nameof(answer));
        }

        if (field.TryGetPropertyValue(Input, out var input))
        {
            ValidateResource(field, input as JsonObject ?? throw new ArgumentException("Expected a resource input."), answer);
        }
    }

    private static void ValidateAnnotations(JsonObject schema)
    {
        if (HasAny(schema, "$ref", "allOf"))
        {
            throw new ArgumentException("Forms do not support schema references or allOf.", nameof(schema));
        }

        if (schema.TryGetPropertyValue("title", out var title))
        {
            _ = ReadString(title);
        }

        if (schema.TryGetPropertyValue("description", out var description))
        {
            _ = ReadString(description);
        }
    }

    private static void ValidateDefault(JsonObject field, Func<JsonNode?, bool> validate)
    {
        if (field.TryGetPropertyValue("default", out var value) && !validate(value))
        {
            throw new ArgumentException("Invalid default value.", nameof(field));
        }
    }

    private static Func<JsonNode?, bool> ArrayValidator(JsonObject field)
    {
        if (field["items"] is not JsonObject items || items.ContainsKey(Input) ||
            HasAny(field, "minLength", "maxLength", "pattern", "format", "enum", "enumNames", "oneOf", "anyOf") ||
            HasAny(field, "x-openai-suggestions", "minimum", "maximum", "multipleOf"))
        {
            throw new ArgumentException("Arrays require a string item schema and array constraints.", nameof(field));
        }

        ValidateAnnotations(items);
        var choices = HasAny(items, "anyOf", "enum");
        if ((!choices || items.ContainsKey("type")) && ReadString(items["type"]) != "string")
        {
            throw new ArgumentException("Form arrays must contain strings.", nameof(field));
        }

        var validate = ScalarValidator(items, "string", item: true);
        ValidateDefault(items, validate);
        var (minimum, maximum) = Bounds(field, "minItems", "maxItems");
        var unique = choices;
        if (field.TryGetPropertyValue("uniqueItems", out var flag) &&
            (flag is not JsonValue value || !value.TryGetValue<bool>(out unique) || (choices && !unique)))
        {
            throw new ArgumentException("uniqueItems must be boolean and cannot be false for multi-select.", nameof(field));
        }

        return node => node is JsonArray array && array.Count >= minimum && array.Count <= maximum &&
            array.All(validate) && (!unique || array.Select(ReadString).Distinct(StringComparer.Ordinal).Count() == array.Count);
    }

    private static Func<JsonNode?, bool> ScalarValidator(JsonObject field, string type, bool item)
    {
        var optionKey = item ? "anyOf" : "oneOf";
        if (HasAny(field, "items", "uniqueItems", "minItems", "maxItems", item ? "oneOf" : "anyOf") ||
            (type != "string" && HasAny(field, "format", "enumNames", optionKey, "x-openai-suggestions")) ||
            (field.ContainsKey(optionKey) && field.ContainsKey("enum")))
        {
            throw new ArgumentException("Invalid field constraints or choice placement.", nameof(field));
        }

        var validate = Scalar(field, type);
        if (field.TryGetPropertyValue("enumNames", out var labels) &&
            (field["enum"] is not JsonArray values || labels is not JsonArray names || names.Count != values.Count ||
             names.Any(label => label is not JsonValue text || !text.TryGetValue<string>(out _))))
        {
            throw new ArgumentException("Enum labels must match the choices.", nameof(field));
        }

        if (field.TryGetPropertyValue("x-openai-suggestions", out var suggestions))
        {
            ReadOptions(ReadArray(suggestions));
        }

        var choices = field.TryGetPropertyValue(optionKey, out var options)
            ? ReadOptions(ReadArray(options, nonempty: true))
            : null;
        var format = field.TryGetPropertyValue("format", out var name) ? ReadString(name) : null;
        if (format is not (null or "uri" or "date" or "date-time" or "email"))
        {
            throw new ArgumentException("Unsupported string format.", nameof(field));
        }

        return node => validate(node) && (choices is null || choices.Contains(ReadString(node))) &&
            (format is null || MatchesFormat(format, ReadString(node)));
    }

    private static bool MatchesFormat(string format, string text) => format switch
    {
        "uri" => Uri.IsWellFormedUriString(text, UriKind.Absolute),
        "email" => MailAddress.TryCreate(text, out var address) && address.Address == text,
        "date" => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        "date-time" => Regex.IsMatch(text, @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}[Tt][0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?([Zz]|[+-][0-9]{2}:[0-9]{2})\z") &&
            DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        _ => false,
    };

    private static void ValidateResource(JsonObject field, JsonObject input, JsonNode? answer)
    {
        var multiple = ReadString(field["type"]) == "array";
        var item = multiple ? field["items"] as JsonObject : field;
        if (ReadString(input["type"]) != "resource" || item is null ||
            ReadString(item["type"]) != "string" || ReadString(item["format"]) != "uri" ||
            item.ContainsKey("oneOf") || item.ContainsKey("enum") || item.ContainsKey("anyOf"))
        {
            throw new ArgumentException("Resource pickers require URI strings or arrays of URI strings.", nameof(field));
        }

        var selection = input.TryGetPropertyValue("selection", out var mode) ? ReadString(mode) : null;
        if (selection is not null && (!multiple || selection is not ("explicit" or "implicit")))
        {
            throw new ArgumentException("Only arrays support explicit or implicit selection.", nameof(input));
        }

        var options = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in ReadArray(input["options"]))
        {
            if (option is not JsonObject resource || string.IsNullOrWhiteSpace(ReadString(resource["name"])))
            {
                throw new ArgumentException("Expected a named MCP resource.", nameof(input));
            }

            options.Add(ReadUri(resource["uri"]));
            if (resource["_meta"] is JsonObject meta && meta.TryGetPropertyValue(OpenAiMcpConstants.PreviewMetadata, out var preview))
            {
                try
                {
                    _ = (preview as JsonObject)?["target"]?.Deserialize<OpenAiPreviewTarget>(OpenAiMcpJson.Default)
                        ?? throw new JsonException("Missing preview target.");
                }
                catch (JsonException exception)
                {
                    throw new ArgumentException("Invalid resource preview.", nameof(input), exception);
                }
            }
        }

        var allowUser = input.TryGetPropertyValue("userOptions", out var user);
        if (allowUser)
        {
            if (user is not JsonObject settings ||
                (settings.TryGetPropertyValue("kind", out var kind) && ReadString(kind) is not ("file" or "directory")))
            {
                throw new ArgumentException("Expected file or directory options.", nameof(input));
            }

            if (settings.TryGetPropertyValue("accept", out var accept))
            {
                ValidateAccept(ReadArray(accept));
            }
        }

        if (field.TryGetPropertyValue("default", out var defaults) &&
            (selection == "implicit" || !UsesOnlyOptions(defaults, multiple, options)))
        {
            throw new ArgumentException("Defaults require explicit selection and supplied resource URIs.", nameof(field));
        }

        if (answer is not null && !allowUser && selection != "implicit" && !UsesOnlyOptions(answer, multiple, options))
        {
            throw new ArgumentException("The answer contains a resource outside the supplied options.", nameof(answer));
        }
    }

    internal static void ValidateThumbnail(string source)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.IsWellFormedOriginalString())
        {
            return;
        }

        var comma = source.IndexOf(',');
        if (source.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) && comma > "data:image/;base64".Length &&
            source.AsSpan(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase) &&
            System.Buffers.Text.Base64.IsValid(source.AsSpan(comma + 1), out var length) && length > 0)
        {
            return;
        }

        throw new ArgumentException("Thumbnails require HTTPS or a base64 image data URI.", nameof(source));
    }

    private static void ValidateAccept(JsonArray accept)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in accept.Select(ReadString))
        {
            const string MimeToken = "[!#$%&'*+.^_`|~0-9A-Za-z-]+";
            if (!seen.Add(token) || token.Contains(',') || token != token.Trim(' ', '\t', '\n', '\r', '\f') ||
                (!token.StartsWith('.') && !Regex.IsMatch(token, $@"\A{MimeToken}/{MimeToken}\z")))
            {
                throw new ArgumentException("Expected distinct extensions or MIME types.", nameof(accept));
            }
        }
    }

    private static bool UsesOnlyOptions(JsonNode? value, bool multiple, HashSet<string> options) =>
        multiple ? ReadArray(value).All(item => options.Contains(ReadString(item))) : options.Contains(ReadString(value));

    private static HashSet<string> ReadOptions(JsonArray options)
    {
        var choices = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in options)
        {
            if (node is not JsonObject option || option.ContainsKey("x-openai-preview") ||
                !choices.Add(ReadString(option["const"])))
            {
                throw new ArgumentException("Expected distinct choices with optional x-openai-thumbnail.", nameof(options));
            }

            ArgumentException.ThrowIfNullOrWhiteSpace(ReadString(option["title"]));
            if (option.TryGetPropertyValue("description", out var description))
            {
                _ = ReadString(description);
            }

            if (option.TryGetPropertyValue("x-openai-thumbnail", out var icon))
            {
                ValidateThumbnail(ReadString((icon as JsonObject)?["src"]));
            }
        }

        return choices;
    }

    private static string ReadUri(JsonNode? node)
    {
        var value = ReadString(node);
        return Uri.IsWellFormedUriString(value, UriKind.Absolute) ? value : throw new ArgumentException("Expected a resource URI.");
    }

    private static JsonArray ReadArray(JsonNode? node, bool nonempty = false) =>
        node is JsonArray array && (!nonempty || array.Count > 0) ? array : throw new ArgumentException("Invalid form array.");
}
