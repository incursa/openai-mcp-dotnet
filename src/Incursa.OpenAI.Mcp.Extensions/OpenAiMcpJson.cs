using System.Text.Json;
using System.Text.Json.Serialization;

namespace Incursa.OpenAI.Mcp.Extensions;

/// <summary>Canonical serializer settings for extension wire contracts.</summary>
public static class OpenAiMcpJson
{
    /// <summary>Gets serializer options that match the upstream JSON contracts.</summary>
    public static JsonSerializerOptions Default { get; } = CreateDefault();

    private static JsonSerializerOptions CreateDefault()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNameCaseInsensitive = false,
            WriteIndented = false,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
