using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Incursa.Mcp.Extensions.Events;

/// <summary>Computes idempotent subscription identities from canonical arguments.</summary>
public static class CanonicalSubscriptionIdentity
{
    /// <summary>Creates the SHA-256 identity for a principal, callback, event, and argument set.</summary>
    public static string Create(string principalId, Uri callbackUrl, string eventName, JsonElement arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(principalId);
        ArgumentNullException.ThrowIfNull(callbackUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

        var canonical = Canonicalize(arguments);
        var material = string.Join('\n', principalId, NormalizeUrl(callbackUrl), eventName, canonical);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material))).ToLowerInvariant();
    }

    /// <summary>Serializes JSON with ordinally sorted object properties and preserved array order.</summary>
    public static string Canonicalize(JsonElement value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteCanonical(writer, value);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string NormalizeUrl(Uri uri)
    {
        var builder = new UriBuilder(uri) { Host = uri.IdnHost.ToLowerInvariant() };
        if ((builder.Scheme == Uri.UriSchemeHttps && builder.Port == 443) ||
            (builder.Scheme == Uri.UriSchemeHttp && builder.Port == 80))
        {
            builder.Port = -1;
        }

        return builder.Uri.AbsoluteUri;
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(static item => item.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    WriteCanonical(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}
