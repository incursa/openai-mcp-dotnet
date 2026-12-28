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
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Scalar constraints shared by extended forms and native settings.</summary>
internal static class SchemaConstraints
{
    internal static Func<JsonNode?, bool> Scalar(JsonObject property, string type)
    {
        if ((type != "string" && HasAny(property, "minLength", "maxLength", "pattern", "enum")) ||
            (type is not ("number" or "integer") && HasAny(property, "minimum", "maximum", "multipleOf")))
        {
            throw new ArgumentException("Constraint does not apply to this property type.", nameof(property));
        }

        return type switch
        {
            "string" => StringValidator(property),
            "number" or "integer" => NumberValidator(property, type == "integer"),
            "boolean" => static node => node is JsonValue value && value.TryGetValue<bool>(out _),
            _ => throw new ArgumentException("Unsupported property type.", nameof(property)),
        };
    }

    internal static bool HasAny(JsonObject property, params string[] names) => names.Any(property.ContainsKey);

    internal static string ReadString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : throw new ArgumentException("Expected a string.");

    internal static (int Minimum, int Maximum) Bounds(JsonObject property, string lower, string upper)
    {
        var minimum = ReadBound(lower, 0);
        var maximum = ReadBound(upper, int.MaxValue);
        if (minimum > maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(property), $"{lower} cannot exceed {upper}.");
        }

        return (minimum, maximum);

        int ReadBound(string name, int fallback)
        {
            if (!property.TryGetPropertyValue(name, out var node))
            {
                return fallback;
            }

            return node is JsonValue value && value.TryGetValue<int>(out var bound) && bound >= 0
                ? bound
                : throw new ArgumentOutOfRangeException(nameof(property), $"{name} must be a nonnegative integer.");
        }
    }

    private static Func<JsonNode?, bool> StringValidator(JsonObject property)
    {
        var (minimum, maximum) = Bounds(property, "minLength", "maxLength");
        var pattern = property.TryGetPropertyValue("pattern", out var expression)
            ? new Regex(ReadString(expression), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250))
            : null;
        HashSet<string>? choices = null;
        if (property.TryGetPropertyValue("enum", out var options))
        {
            if (options is not JsonArray { Count: > 0 } array)
            {
                throw new ArgumentException("Expected a nonempty string enum.", nameof(property));
            }

            choices = array.Select(ReadString).ToHashSet(StringComparer.Ordinal);
            if (choices.Count != array.Count || choices.Any(choice => !Matches(choice)))
            {
                throw new ArgumentException("Expected distinct, valid enum values.", nameof(property));
            }
        }

        return node => node is JsonValue value && value.TryGetValue<string>(out var text) &&
            (choices is null ? Matches(text) : choices.Contains(text));

        bool Matches(string text)
        {
            var length = text.EnumerateRunes().Count();
            try
            {
                return length >= minimum && length <= maximum && (pattern is null || pattern.IsMatch(text));
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }
    }

    private static Func<JsonNode?, bool> NumberValidator(JsonObject property, bool integer)
    {
        var minimum = ReadConstraint(property, "minimum");
        var maximum = ReadConstraint(property, "maximum");
        if (minimum is { } lower && maximum is { } upper && lower.CompareTo(upper) > 0)
        {
            throw new ArgumentOutOfRangeException(nameof(property), "Numeric bounds are invalid.");
        }

        var step = ReadConstraint(property, "multipleOf");
        if (step is { Sign: <= 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(property), "multipleOf must be positive.");
        }

        return node =>
        {
            if (node is not JsonValue value || !IsSupportedNumber(value))
            {
                return false;
            }

            var number = ParseNumber(value, "value");
            return (!integer || number.Order >= number.Digits.Length) &&
                (minimum is null || number.CompareTo(minimum.Value) >= 0) &&
                (maximum is null || number.CompareTo(maximum.Value) <= 0) &&
                (step is null || number.IsMultipleOf(step.Value));
        };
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

    private static NumericConstraint? ReadConstraint(JsonObject property, string name)
    {
        if (!property.TryGetPropertyValue(name, out var node))
        {
            return null;
        }

        if (node is not JsonValue value || !IsSupportedNumber(value))
        {
            throw new ArgumentException($"{name} must be a finite JSON number.", nameof(property));
        }

        return ParseNumber(value, name);
    }

    private static NumericConstraint ParseNumber(JsonValue value, string name)
    {
        // Compare the wire digits. Converting to decimal or double can round distinct bounds to the same value.
        var text = value.ToJsonString();
        var sign = text[0] == '-' ? -1 : 1;
        var parts = text.TrimStart('-').Split(['e', 'E']);
        var exponent = 0;
        if (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
        {
            throw new ArgumentOutOfRangeException(nameof(value), $"{name} has an unsupported exponent.");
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
        public bool IsMultipleOf(NumericConstraint step)
        {
            if (Sign == 0)
            {
                return true;
            }

            // Both significands have no trailing zeroes. Avoid expanding large powers of ten.
            var power = (Order - Digits.Length) - (step.Order - step.Digits.Length);
            if (power < 0)
            {
                return false;
            }

            var divisor = BigInteger.Parse(step.Digits, CultureInfo.InvariantCulture);
            var dividend = BigInteger.Parse(Digits, CultureInfo.InvariantCulture);
            return (dividend * BigInteger.ModPow(10, power, divisor)) % divisor == 0;
        }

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
