using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

namespace Incursa.OpenAI.Mcp.Extensions;

public sealed record OpenAiMentionSearchParams(
    [property: JsonPropertyName("query")] string Query);

public sealed record OpenAiMentionSearchResult(
    [property: JsonPropertyName("items")] IReadOnlyList<ResourceLinkBlock> Items);
