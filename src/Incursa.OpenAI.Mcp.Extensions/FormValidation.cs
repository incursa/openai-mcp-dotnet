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

        foreach (var (key, node) in properties)
        {
            var field = node as JsonObject ?? throw new ArgumentException("Expected a field schema.", nameof(schema));
            ValidateOptions(field);
            if (field["items"] is JsonObject items)
            {
                if (items.ContainsKey(Input))
                {
                    throw new ArgumentException("Resource input belongs on the array field.", nameof(schema));
                }

                ValidateOptions(items);
            }

            var resource = field.ContainsKey(Input);
            if (!resource && key != action)
            {
                continue;
            }

            JsonNode? answer = null;
            if (answers is not null)
            {
                if (answers.TryGetValue(key, out var value))
                {
                    answer = JsonSerializer.SerializeToNode(value) ?? throw new ArgumentException("Selections cannot be null.", nameof(answers));
                }
                else if (required.Contains(key))
                {
                    throw new ArgumentException($"Missing required selection '{key}'.", nameof(answers));
                }
            }

            if (resource)
            {
                ValidateResource(field, field[Input] as JsonObject ?? throw new ArgumentException("Expected a resource input."), answer);
            }

            if (key == action)
            {
                ValidateActions(field, answer);
            }
        }
    }

    internal static void ValidateResource(JsonObject field, JsonObject input, JsonNode? answer = null)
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
            (selection == "implicit" || !ValidSelection(defaults, multiple, options)))
        {
            throw new ArgumentException("Defaults require explicit selection and supplied resource URIs.", nameof(field));
        }

        if (answer is not null && !ValidSelection(answer, multiple, allowUser || selection == "implicit" ? null : options))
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
            if (!seen.Add(token) || token.Contains(',') || token.Any(char.IsWhiteSpace) ||
                !((token.StartsWith('.') && token.Length > 1) || token.Split('/') is [{ Length: > 0 }, { Length: > 0 }]))
            {
                throw new ArgumentException("Expected distinct extensions or MIME types.", nameof(accept));
            }
        }
    }

    private static bool ValidSelection(JsonNode? value, bool multiple, HashSet<string>? allowed)
    {
        if (!multiple)
        {
            var uri = ReadUri(value);
            return allowed is null || allowed.Contains(uri);
        }

        return ReadArray(value).Select(ReadUri).All(uri => allowed is null || allowed.Contains(uri));
    }

    private static void ValidateActions(JsonObject field, JsonNode? answer)
    {
        if (ReadString(field["type"]) != "string" || field.ContainsKey(Input) || field.ContainsKey("anyOf") ||
            field.ContainsKey("oneOf") == field.ContainsKey("enum"))
        {
            throw new ArgumentException("Submit actions require a single-select string field.", nameof(field));
        }

        var titled = field.ContainsKey("oneOf");
        var values = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in ReadArray(field[titled ? "oneOf" : "enum"], nonempty: true))
        {
            if (!values.Add(ReadString(titled ? option!["const"] : option)))
            {
                throw new ArgumentException("Submit actions must have unique values.", nameof(field));
            }
        }

        if (answer is not null && !values.Contains(ReadString(answer)))
        {
            throw new ArgumentException("Unknown submit action.", nameof(answer));
        }
    }

    private static void ValidateOptions(JsonObject field)
    {
        foreach (var key in new[] { "oneOf", "anyOf", "x-openai-suggestions" })
        {
            if (!field.TryGetPropertyValue(key, out var options))
            {
                continue;
            }

            foreach (var node in ReadArray(options))
            {
                if (node is not JsonObject option || option.ContainsKey("x-openai-preview"))
                {
                    throw new ArgumentException("Expected an option with optional x-openai-thumbnail.", nameof(field));
                }

                _ = ReadString(option["const"]);
                _ = ReadString(option["title"]);
                if (option.TryGetPropertyValue("description", out var description))
                {
                    _ = ReadString(description);
                }

                if (option.TryGetPropertyValue("x-openai-thumbnail", out var icon))
                {
                    ValidateThumbnail(ReadString((icon as JsonObject)?["src"]));
                }
            }
        }
    }

    private static string ReadUri(JsonNode? node)
    {
        var value = ReadString(node);
        return Uri.IsWellFormedUriString(value, UriKind.Absolute) ? value : throw new ArgumentException("Expected a resource URI.");
    }

    private static JsonArray ReadArray(JsonNode? node, bool nonempty = false) =>
        node is JsonArray array && (!nonempty || array.Count > 0) ? array : throw new ArgumentException("Invalid form array.");

    private static string ReadString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : throw new ArgumentException("Expected a string.");
}
